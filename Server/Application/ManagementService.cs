using Server.Domain;
using Server.Infrastructure;
using Shared.Models;
using System.Text.Json;

namespace Server.Application
{
    public sealed class ManagementService : IManagementService
    {
        private readonly IServer _server;
        private readonly ILanDiscoveryResponder _discoveryResponder;
        private readonly IConnectionManager _connectionManager;
        private readonly CancellationTokenSource _cts = new();
        private readonly IHeartbeatService _heartbeatService;
        private readonly IClientManager _clientManager;
        private readonly IAuthenticationService _authenticationService;
        private readonly IScreenReceiver _screenReceiver;

        private readonly object _initialInfoLock = new();
        private readonly List<Task> _initialInfoTasks = new();

        private int _stopped;
        private bool _isStopping;
        private Task? _runTask;

        public event Action<ConnectedClient>? ClientConnected;
        public event Action<ConnectedClient>? ClientUpdated;
        public event Action<string>? ClientDisconnected;
        public event Action<string, Command>? CommandSent;
        public event Action<string, Response>? ResponseReceived;
        public event Action<string>? ErrorOccurred;
        public event Action? ServerStarted;
        public event Action<string>? ServerStartFailed;
        public event Action<string, byte[]>? ScreenFrameReceived;

        public ManagementService(
            IServer server,
            ILanDiscoveryResponder discoveryResponder,
            IConnectionManager connectionManager,
            IClientManager clientManager,
            IHeartbeatService heartbeatService,
            IAuthenticationService authenticationService,
            IScreenReceiver screenReceiver)
        {
            _server = server;
            _discoveryResponder = discoveryResponder;
            _connectionManager = connectionManager;
            _clientManager = clientManager;
            _heartbeatService = heartbeatService;
            _authenticationService = authenticationService;
            _screenReceiver = screenReceiver;

            _connectionManager.SessionAdded += session =>
            {
                var client = new ConnectedClient(
                    session.SessionId,
                    session.RemoteEndPoint);

                if (!_clientManager.AddClient(client))
                {
                    return;
                }

                ClientConnected?.Invoke(client);

                lock (_initialInfoLock)
                {
                    if (_isStopping) return;

                    _initialInfoTasks.RemoveAll(task => task.IsCompleted);
                    Task task = Task.Run(() => LoadInitialInfoAsync(session.SessionId));
                    _initialInfoTasks.Add(task);
                }
            };

            _connectionManager.SessionRemoved += sessionId =>
            {
                if (_clientManager.RemoveClient(sessionId))
                {
                    ClientDisconnected?.Invoke(sessionId);
                }
            };

            _server.CommandSent += (sessionId, command) =>
            {
                CommandSent?.Invoke(sessionId, command);
            };

            _server.ResponseReceived += (sessionId, response) =>
            {
                ResponseReceived?.Invoke(sessionId, response);
            };

            _clientManager.ClientUpdated += client =>
            {
                ClientUpdated?.Invoke(client);
            };

            _screenReceiver.FrameReceived += (sessionId, jpegBytes) =>
            {
                ScreenFrameReceived?.Invoke(sessionId, jpegBytes);
            };
        }

        public void Start()
        {
            if (_runTask != null) return;
            _runTask = Task.Run(RunAsync);
        }

        public void Stop()
        {
            if (Interlocked.Exchange(ref _stopped, 1) == 1) return;

            lock (_initialInfoLock) { _isStopping = true; }
            try { _cts.Cancel(); } catch (ObjectDisposedException) { }

            _discoveryResponder.Stop();
            _server.Stop();
            _screenReceiver.Stop();
        }

        public async Task StopAsync()
        {
            Stop();
            if (_runTask != null) await _runTask;
        }

        private async Task RunAsync()
        {
            Task? serverTask = null;
            Task? heartbeatTask = null;
            Task? timeoutTask = null;
            Task? screenReceiverTask = null;

            bool serverStarted = false;

            try
            {
                serverTask = _server.StartAsync(_cts.Token);
                if (serverTask.IsCompleted)
                {
                    await serverTask;
                    return;
                }

                _discoveryResponder.Start();
                serverStarted = true;
                ServerStarted?.Invoke();

                screenReceiverTask =
                    _screenReceiver.StartAsync(_cts.Token);

                heartbeatTask =
                    _heartbeatService.RunAsync(_cts.Token);

                timeoutTask =
                    CheckTimeoutsAsync(_cts.Token);

                Task completedTask = await Task.WhenAny(
                    serverTask,
                    heartbeatTask,
                    timeoutTask,
                    screenReceiverTask);

                await completedTask;
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                if (!serverStarted) ServerStartFailed?.Invoke(ex.Message);
                else ErrorOccurred?.Invoke(ex.Message);
            }
            finally
            {
                lock (_initialInfoLock) { _isStopping = true; }
                try { _cts.Cancel(); } catch (ObjectDisposedException) { }

                _discoveryResponder.Stop();
                _server.Stop();
                _screenReceiver.Stop();

                if (serverTask != null) { try { await serverTask; } catch { } }
                if (screenReceiverTask != null) { try { await screenReceiverTask; } catch { } }
                try { await _server.WaitForSessionsAsync(); } catch { }
                if (heartbeatTask != null) { try { await heartbeatTask; } catch { } }
                if (timeoutTask != null) { try { await timeoutTask; } catch { } }

                Task[] initialInfoTasks;
                lock (_initialInfoLock) { initialInfoTasks = _initialInfoTasks.ToArray(); }
                try { await Task.WhenAll(initialInfoTasks); } catch { }

                _cts.Dispose();
            }
        }

        public async Task<(bool Success, string Message, string? SessionId)> PairByCodeAsync(
            string pairingCode,
            CancellationToken cancellationToken = default)
        {
            string cleanCode = pairingCode?.Trim() ?? string.Empty;
            if (cleanCode.Length != 6 || !cleanCode.All(char.IsDigit))
            {
                return (false, "Mã ghép nối phải gồm đúng 6 chữ số.", null);
            }

            ConnectedClient? targetClient = _clientManager.GetClients()
                .FirstOrDefault(c => c.Status == ClientStatus.Connected && c.PairingCode == cleanCode);

            if (targetClient == null)
            {
                return (false, "Không tìm thấy máy nào đang chờ với mã này.", null);
            }

            IClientSession? session = _connectionManager.GetSession(targetClient.SessionId);
            if (session == null || !session.IsConnected)
            {
                return (false, "Máy trạm đã ngắt kết nối.", null);
            }

            if (session.AuthStatus != AuthenticationStatus.Authenticated)
            {
                session.MarkAuthenticated();
            }

            targetClient.MarkPaired();
            ClientUpdated?.Invoke(targetClient);

            await SendCommandAsync(
                targetClient.SessionId,
                CommandType.PAIR_APPROVED,
                cancellationToken);

            try
            {
                await SendCommandAsync(targetClient.SessionId, CommandType.GET_INFO, _cts.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"Không lấy được thông tin Client {targetClient.SessionId}: {ex.Message}");
            }

            return (
                true,
                $"Đã ghép nối thành công với {targetClient.MachineName}!",
                targetClient.SessionId);
        }

        public IReadOnlyList<ClientListEntry> GetClientList()
        {
            return _clientManager.GetClientList();
        }

        private async Task LoadInitialInfoAsync(string sessionId)
        {
            IClientSession? session = _connectionManager.GetSession(sessionId);
            ConnectedClient? client = _clientManager.GetClient(sessionId);
            if (session == null || client == null)
            {
                return;
            }

            try
            {
                string? pairingCode =
                    await _authenticationService.RequestPairingCodeAsync(
                        session,
                        _cts.Token);

                if (string.IsNullOrWhiteSpace(pairingCode))
                {
                    _connectionManager.RemoveSession(sessionId);
                    ErrorOccurred?.Invoke(
                        $"Client {sessionId} không cung cấp mã ghép nối hợp lệ.");
                    return;
                }

                _cts.Token.ThrowIfCancellationRequested();
                client.SetPairingCode(pairingCode);
                session.MarkPendingPairing();
                ClientUpdated?.Invoke(client);
            }
            catch (OperationCanceledException)
            {
                _connectionManager.RemoveSession(sessionId);
                return;
            }
            catch (Exception ex)
            {
                _connectionManager.RemoveSession(sessionId);
                ErrorOccurred?.Invoke(
                    $"Không nhận được mã từ Client {sessionId}: {ex.Message}");
                return;
            }

            try
            {
                await SendCommandAsync(
                    sessionId,
                    CommandType.GET_INFO,
                    _cts.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke(
                    $"Không lấy được thông tin Client {sessionId}: {ex.Message}");
            }
        }

        private void UpdateClientInfo(string sessionId, string json)
        {
            MachineInfoDto? info;
            try
            {
                info = JsonSerializer.Deserialize<MachineInfoDto>(
                    json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (JsonException ex)
            {
                ErrorOccurred?.Invoke($"GET_INFO trả về JSON không hợp lệ: {ex.Message}");
                return;
            }

            if (info == null || string.IsNullOrWhiteSpace(info.MachineName))
            {
                ErrorOccurred?.Invoke("GET_INFO thiếu tên máy hoặc dữ liệu không hợp lệ.");
                return;
            }

            bool updated = _clientManager.UpdateSystemInfo(
                sessionId,
                info.MachineName,
                info.UserName ?? string.Empty,
                info.IpAddress ?? string.Empty,
                info.OsDescription ?? string.Empty,
                info.CpuInfo ?? string.Empty,
                info.RamInfo ?? string.Empty,
                info.ClientId);

            if (!updated)
            {
                ErrorOccurred?.Invoke($"Không thể cập nhật thông tin Client có session {sessionId}.");
            }
        }

        public Task<Response> SendCommandAsync(
            string sessionId,
            CommandType commandType,
            CancellationToken cancellationToken = default)
        {
            return SendCommandAsync(sessionId, commandType, string.Empty, cancellationToken);
        }

        public async Task<Response> SendCommandAsync(
            string sessionId,
            CommandType commandType,
            string data,
            CancellationToken cancellationToken = default)
        {
            Command command = Command.Create(commandType, data);
            Response response = await _server.SendCommandAsync(sessionId, command, cancellationToken);

            if (commandType == CommandType.GET_INFO && response.Success)
            {
                UpdateClientInfo(sessionId, response.Data);
            }

            if (commandType == CommandType.PING && response.Success)
            {
                _clientManager.UpdateHeartbeat(sessionId, DateTime.UtcNow);
            }

            return response;
        }

        private async Task CheckTimeoutsAsync(CancellationToken cancellationToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            TimeSpan timeout = TimeSpan.FromSeconds(15);

            try
            {
                while (await timer.WaitForNextTickAsync(cancellationToken))
                {
                    var clients = _clientManager.GetTimedOutClients(timeout, DateTime.UtcNow);
                    foreach (ConnectedClient client in clients)
                    {
                        try
                        {
                            ErrorOccurred?.Invoke($"Client {client.SessionId} mất phản hồi heartbeat quá 15 giây.");
                        }
                        finally
                        {
                            _connectionManager.RemoveSession(client.SessionId);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
        }

    }
}

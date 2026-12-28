using System.Security.Cryptography;
using Client.Domain;
using Client.Infrastructure;
using Shared.Models;
using Shared.Protocol;

namespace Client.Application
{
    public sealed class ClientAgent : IClientAgent
    {
        private readonly ITcpClient _tcpClient;
        private readonly IServerDiscoverer _serverDiscoverer;
        private readonly IMachineInfoProvider _machineInfoProvider;
        private readonly IScreenCapture _screenCapture;
        private readonly IScreenStreamingService _streaming;
        private readonly IMouseController _mouseController;
        private readonly IKeyboardController _keyboardController;
        private readonly Guid _clientId;

        private string _currentPairingCode;

        public string CurrentPairingCode => _currentPairingCode;
        public event Action<string>? PairingCodeChanged;
        public event Action<ClientConnectionState, string>? StateChanged;
        public event Action<string>? Log;

        public ClientAgent(
            ITcpClient tcpClient,
            IServerDiscoverer serverDiscoverer,
            IMachineInfoProvider machineInfoProvider,
            IScreenCapture screenCapture,
            IScreenStreamingService streaming,
            IMouseController mouseController,
            IKeyboardController keyboardController,
            Guid clientId)
        {
            _tcpClient = tcpClient;
            _serverDiscoverer = serverDiscoverer;
            _machineInfoProvider = machineInfoProvider;
            _screenCapture = screenCapture;
            _streaming = streaming;
            _mouseController = mouseController;
            _keyboardController = keyboardController;
            _clientId = clientId;
            _currentPairingCode = GenerateCode();
        }

        public string RegeneratePairingCode()
        {
            _currentPairingCode = GenerateCode();
            PairingCodeChanged?.Invoke(_currentPairingCode);
            return _currentPairingCode;
        }

        public async Task RunWithAutoDiscoveryAsync(
            string? manualServerIp,
            int defaultPort,
            CancellationToken cancellationToken = default)
        {
            PairingCodeChanged?.Invoke(_currentPairingCode);

            while (!cancellationToken.IsCancellationRequested)
            {
                int disconnectedByServer = 0;

                try
                {
                    string targetIp = manualServerIp?.Trim() ?? string.Empty;
                    int targetPort = defaultPort;

                    if (string.IsNullOrEmpty(targetIp))
                    {
                        StateChanged?.Invoke(ClientConnectionState.Discovering, "Đang tìm máy chủ trong mạng LAN...");
                        var found = await _serverDiscoverer.DiscoverAsync(cancellationToken);
                        if (found != null)
                        {
                            targetIp = found.Value.Ip;
                            targetPort = found.Value.Port;
                        }
                        else
                        {
                            targetIp = "127.0.0.1";
                        }
                    }

                    _streaming.ConfigureServerEndpoint(targetIp);

                    StateChanged?.Invoke(ClientConnectionState.Connecting, $"Đang kết nối tới {targetIp}:{targetPort}...");

                    ProtocolSession? protocol = null;

                    var dispatcher = ClientDispatcherFactory.Create(
                        _machineInfoProvider,
                        () => _currentPairingCode,
                        () =>
                        {
                            if (protocol != null &&
                                protocol.AuthStatus != AuthenticationStatus.Authenticated)
                            {
                                protocol.MarkAuthenticated();
                            }

                            StateChanged?.Invoke(ClientConnectionState.Paired, "Đang được hỗ trợ điều khiển màn hình");
                        },
                        _screenCapture,
                        _streaming,
                        _mouseController,
                        _keyboardController,
                        ReleaseInputState,
                        cancellationToken,
                        _clientId,
                        () =>
                        {
                            if (protocol != null &&
                                protocol.AuthStatus == AuthenticationStatus.NotAuthenticated)
                            {
                                protocol.MarkPendingPairing();
                            }
                        });

                    bool connected = await _tcpClient.ConnectAsync(targetIp, targetPort, cancellationToken);
                    if (!connected)
                    {
                        StateChanged?.Invoke(ClientConnectionState.Disconnected, "Không tìm thấy máy chủ. Đang thử lại...");
                        await Task.Delay(3000, cancellationToken);
                        continue;
                    }

                    protocol = new ProtocolSession(_tcpClient, _tcpClient.Stream, dispatcher);
                    protocol.CommandReceived += command =>
                    {
                        if (command.Type == CommandType.DISCONNECT)
                        {
                            Interlocked.Exchange(ref disconnectedByServer, 1);
                        }
                    };
                    StateChanged?.Invoke(ClientConnectionState.WaitingForPairing, "Sẵn sàng! Gửi mã 6 số trên cho người hỗ trợ.");

                    await protocol.RunAsync(cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Log?.Invoke($"Lỗi phiên: {ex.Message}");
                }
                finally
                {
                    await CleanupSessionAsync();
                }

                if (Volatile.Read(ref disconnectedByServer) == 1)
                {
                    StateChanged?.Invoke(
                        ClientConnectionState.Disconnected,
                        "Máy chủ đã ngắt kết nối. Bấm Kết nối để kết nối lại.");
                    break;
                }

                if (!cancellationToken.IsCancellationRequested)
                {
                    StateChanged?.Invoke(ClientConnectionState.Disconnected, "Mất kết nối máy chủ. Đang kết nối lại...");
                    await Task.Delay(3000, cancellationToken);
                }
            }
        }

        private static string GenerateCode() =>
            RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        private async Task CleanupSessionAsync()
        {
            try { ReleaseInputState(); } catch { }
            try { await _streaming.StopAsync(); } catch { }
            _tcpClient.Disconnect();
        }

        private void ReleaseInputState()
        {
            _mouseController.ReleaseAll();
            _keyboardController.ReleaseAll();
        }
    }
}
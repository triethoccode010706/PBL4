using Server.Domain;
using Shared.Models;

namespace Server.Application
{
    public interface IManagementService
    {
        event Action<ConnectedClient>? ClientConnected;
        event Action<ConnectedClient>? ClientUpdated;
        event Action<string>? ClientDisconnected;
        event Action<string, Command>? CommandSent;
        event Action<string, Response>? ResponseReceived;
        event Action<string>? ErrorOccurred;
        event Action? ServerStarted;
        event Action<string>? ServerStartFailed;
        event Action<string, byte[]>? ScreenFrameReceived;
        IReadOnlyList<ClientListEntry> GetClientList();
```[cite: 5]
        Task StopAsync();
        void Start();
        void Stop();

        Task<(bool Success, string Message, string? SessionId)> PairByCodeAsync(
            string pairingCode,
            CancellationToken cancellationToken = default);

        Task<Response> SendCommandAsync(
            string sessionId,
            CommandType commandType,
            CancellationToken cancellationToken = default);

        Task<Response> SendCommandAsync(
            string sessionId,
            CommandType commandType,
            string data,
            CancellationToken cancellationToken = default);
    }
}
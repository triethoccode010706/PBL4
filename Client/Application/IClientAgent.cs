namespace Client.Application
{
    public enum ClientConnectionState
    {
        Discovering,
        Connecting,
        WaitingForPairing,
        Paired,
        Disconnected
    }

    public interface IClientAgent
    {
        string CurrentPairingCode { get; }
        event Action<string>? PairingCodeChanged;
        event Action<ClientConnectionState, string>? StateChanged;
        event Action<string>? Log;

        Task RunWithAutoDiscoveryAsync(
            string? manualServerIp,
            int defaultPort,
            CancellationToken cancellationToken = default);

        string RegeneratePairingCode();
    }
}
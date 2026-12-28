namespace Server.Infrastructure
{
    public interface IScreenReceiver
    {
        event Action<string, byte[]>? FrameReceived;

        Task StartAsync(CancellationToken cancellationToken = default);
        void Stop();
    }
}

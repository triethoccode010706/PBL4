using Shared.Models;
using Client.Domain;
using Shared.Protocol;
using System.Net.Sockets;
namespace Client.Application
{
    public sealed class ScreenStreamingService : IScreenStreamingService
    {
        private readonly IScreenCapture _capture;
        private string _serverIp;
        private readonly int _serverPort;

        private readonly SemaphoreSlim _lifecycleLock = new(1, 1);

        private CancellationTokenSource? _streamCts;
        private Task? _streamTask;
        private uint _nextFrameId;

        public ScreenStreamingService(
            IScreenCapture capture,
            string serverIp,
            int serverPort = 5002)
        {
            _capture = capture;
            _serverIp = string.IsNullOrWhiteSpace(serverIp)
                ? throw new ArgumentException(
                    "Địa chỉ Server không được rỗng.",
                    nameof(serverIp))
                : serverIp;
            _serverPort = serverPort;
        }

        public void ConfigureServerEndpoint(string serverIp)
        {
            if (string.IsNullOrWhiteSpace(serverIp))
            {
                throw new ArgumentException(
                    "Địa chỉ Server không được rỗng.",
                    nameof(serverIp));
            }

            _serverIp = serverIp.Trim();
        }

        public async Task StartAsync(CancellationToken sessionToken)
        {
            await _lifecycleLock.WaitAsync(sessionToken);

            try
            {
                // Đang chạy thì không tạo thêm vòng lặp.
                if (_streamTask != null &&
                    !_streamTask.IsCompleted)
                {
                    return;
                }

                _streamCts?.Dispose();

                _streamCts =
                    CancellationTokenSource.CreateLinkedTokenSource(
                        sessionToken);

                CancellationToken streamToken = _streamCts.Token;

                _streamTask = Task.Run( () => StreamAsync(streamToken, sessionToken));
            }
            finally
            {
                _lifecycleLock.Release();
            }
        }

        public async Task StopAsync()
        {
            await _lifecycleLock.WaitAsync();

            try
            {
                if (_streamCts == null)
                {
                    return;
                }

                _streamCts.Cancel();

                if (_streamTask != null)
                {
                    await _streamTask;
                }

                _streamCts.Dispose();

                _streamCts = null;
                _streamTask = null;
            }
            finally
            {
                _lifecycleLock.Release();
            }
        }

        private async Task StreamAsync(CancellationToken cancellationToken,CancellationToken sessionToken)
        {
            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    byte[] image = _capture.CaptureJpeg(40);

                    cancellationToken.ThrowIfCancellationRequested();

                    if (image.Length > 512 * 1024)
                    {
                        throw new InvalidOperationException(
                            "Ảnh vượt 512 KiB. Cần giảm kích thước "
                            + "hoặc chất lượng trước khi streaming.");
                    }

                    // Giới hạn thời gian chờ gửi một ảnh.
                    using var sendDeadline =
                        CancellationTokenSource.CreateLinkedTokenSource(
                            sessionToken,
                            cancellationToken);

                    sendDeadline.CancelAfter(
                        TimeSpan.FromSeconds(3));

                    uint frameId = unchecked(++_nextFrameId);
                    IReadOnlyList<byte[]> packets =
                        UdpScreenPacket.SplitFrame(frameId, image);

                    using var udp = new UdpClient();
                    foreach (byte[] packet in packets)
                    {
                        sendDeadline.Token.ThrowIfCancellationRequested();

                        await udp.SendAsync(
                                packet,
                                packet.Length,
                                _serverIp,
                                _serverPort)
                            .WaitAsync(sendDeadline.Token);
                    }

                    await Task.Delay(
                        500,
                        cancellationToken);
                }
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                // STOP_SCREEN hoặc phiên đang kết thúc.
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    "Streaming đã dừng do lỗi: " + ex.Message);
            }
        }
    }
}
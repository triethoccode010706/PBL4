using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Shared.Models;
using Shared.Protocol;

namespace Server.Infrastructure
{
    public sealed class UdpScreenReceiver : IScreenReceiver
    {
        private const int DefaultPort = 5002;
        private const int MaxFrameLength = 512 * 1024;
        private static readonly TimeSpan FrameTimeout = TimeSpan.FromMilliseconds(200);
        private static readonly TimeSpan CleanupInterval = TimeSpan.FromMilliseconds(50);

        private readonly int _port;
        private readonly IConnectionManager _connectionManager;
        private readonly ConcurrentDictionary<FrameKey, FrameAssembly> _frames = new();
        private readonly CancellationTokenSource _stopCts = new();

        public event Action<string, byte[]>? FrameReceived;

        public UdpScreenReceiver(
            IConnectionManager connectionManager,
            int port = DefaultPort)
        {
            _connectionManager = connectionManager
                ?? throw new ArgumentNullException(nameof(connectionManager));
            _port = port;
        }

        public async Task StartAsync(CancellationToken cancellationToken = default)
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                _stopCts.Token);
            CancellationToken runToken = linkedCts.Token;

            using var udp = new UdpClient(_port);
            Console.WriteLine($"[UdpScreenReceiver] Đang lắng nghe cổng {_port}.");

            Task cleanupTask = CleanupLoopAsync(runToken);

            try
            {
                while (!runToken.IsCancellationRequested)
                {
                    UdpReceiveResult received =
                        await udp.ReceiveAsync(runToken);

                    ProcessPacket(received.RemoteEndPoint, received.Buffer);
                }
            }
            catch (OperationCanceledException) when (runToken.IsCancellationRequested)
            {
            }
            catch (ObjectDisposedException) when (runToken.IsCancellationRequested)
            {
            }
            finally
            {
                linkedCts.Cancel();
                try
                {
                    await cleanupTask;
                }
                catch (OperationCanceledException) when (runToken.IsCancellationRequested)
                {
                }

                _frames.Clear();
                Console.WriteLine("[UdpScreenReceiver] Đã dừng.");
            }
        }

        public void Stop()
        {
            _stopCts.Cancel();
        }

        private void ProcessPacket(IPEndPoint remoteEndPoint, byte[] packet)
        {
            if (!UdpScreenPacket.TryParse(packet, out UdpScreenPacket.Header header) ||
                header.FrameLength > MaxFrameLength)
            {
                return;
            }

            string? sessionId = FindAuthenticatedSession(remoteEndPoint.Address);
            if (sessionId == null)
            {
                return;
            }

            var key = new FrameKey(remoteEndPoint.ToString(), header.FrameId);
            FrameAssembly assembly = _frames.GetOrAdd(
                key,
                _ => new FrameAssembly(header));

            byte[]? completedFrame = null;
            lock (assembly.SyncRoot)
            {
                if (!assembly.Matches(header) ||
                    assembly.IsExpired(DateTime.UtcNow) ||
                    assembly.Chunks[header.ChunkIndex] != null)
                {
                    if (assembly.IsExpired(DateTime.UtcNow))
                    {
                        _frames.TryRemove(key, out _);
                    }

                    return;
                }

                int payloadLength = packet.Length - UdpScreenPacket.HeaderSize;
                byte[] payload = new byte[payloadLength];
                Buffer.BlockCopy(
                    packet,
                    UdpScreenPacket.HeaderSize,
                    payload,
                    0,
                    payloadLength);

                assembly.Chunks[header.ChunkIndex] = payload;
                assembly.ReceivedChunks++;
                assembly.ReceivedBytes += payloadLength;

                if (assembly.ReceivedChunks == header.TotalChunks)
                {
                    if (assembly.ReceivedBytes != header.FrameLength)
                    {
                        _frames.TryRemove(key, out _);
                        return;
                    }

                    completedFrame = new byte[assembly.FrameLength];
                    int offset = 0;
                    foreach (byte[] chunk in assembly.Chunks)
                    {
                        Buffer.BlockCopy(
                            chunk,
                            0,
                            completedFrame,
                            offset,
                            chunk.Length);
                        offset += chunk.Length;
                    }

                    _frames.TryRemove(key, out _);
                }
            }

            if (completedFrame != null)
            {
                DropOlderIncompleteFrames(remoteEndPoint, header.FrameId);
                FrameReceived?.Invoke(sessionId, completedFrame);
            }
        }

        private string? FindAuthenticatedSession(IPAddress sourceAddress)
        {
            foreach (IClientSession session in _connectionManager.GetSessions())
            {
                if (session.AuthStatus != AuthenticationStatus.Authenticated ||
                    !session.IsConnected)
                {
                    continue;
                }

                if (TryGetAddress(session.RemoteEndPoint, out IPAddress? sessionAddress) &&
                    sessionAddress.Equals(sourceAddress))
                {
                    return session.SessionId;
                }
            }

            return null;
        }

        private async Task CleanupLoopAsync(CancellationToken cancellationToken)
        {
            using var timer = new PeriodicTimer(CleanupInterval);

            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                DateTime cutoff = DateTime.UtcNow - FrameTimeout;
                foreach (KeyValuePair<FrameKey, FrameAssembly> pair in _frames)
                {
                    if (pair.Value.CreatedAt < cutoff)
                    {
                        _frames.TryRemove(pair.Key, out _);
                    }
                }
            }
        }

        private void DropOlderIncompleteFrames(
            IPEndPoint remoteEndPoint,
            uint completedFrameId)
        {
            string endpoint = remoteEndPoint.ToString();
            foreach (KeyValuePair<FrameKey, FrameAssembly> pair in _frames)
            {
                if (pair.Key.RemoteEndPoint == endpoint &&
                    pair.Key.FrameId < completedFrameId)
                {
                    _frames.TryRemove(pair.Key, out _);
                }
            }
        }

        private static bool TryGetAddress(
            string remoteEndPoint,
            out IPAddress? address)
        {
            address = null;
            int separator = remoteEndPoint.LastIndexOf(':');
            string value = separator > 0
                ? remoteEndPoint[..separator]
                : remoteEndPoint;

            if (value.StartsWith('[') && value.EndsWith(']'))
            {
                value = value[1..^1];
            }

            return IPAddress.TryParse(value, out address);
        }

        private readonly record struct FrameKey(
            string RemoteEndPoint,
            uint FrameId);

        private sealed class FrameAssembly
        {
            public readonly object SyncRoot = new();
            public readonly byte[][] Chunks;
            public readonly DateTime CreatedAt = DateTime.UtcNow;
            public readonly int FrameLength;
            public readonly ushort TotalChunks;
            public int ReceivedChunks;
            public int ReceivedBytes;

            public FrameAssembly(UdpScreenPacket.Header header)
            {
                FrameLength = header.FrameLength;
                TotalChunks = header.TotalChunks;
                Chunks = new byte[TotalChunks][];
            }

            public bool Matches(UdpScreenPacket.Header header) =>
                FrameLength == header.FrameLength &&
                TotalChunks == header.TotalChunks;

            public bool IsExpired(DateTime now) =>
                now - CreatedAt > FrameTimeout;
        }
    }
}

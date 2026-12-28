using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;

namespace Server.Infrastructure
{
    public sealed class UdpLanDiscoveryResponder : ILanDiscoveryResponder
    {
        private readonly int _discoveryPort;
        private readonly int _tcpPort;
        private CancellationTokenSource? _cts;
        private UdpClient? _udpClient;

        public UdpLanDiscoveryResponder(int discoveryPort = 5001, int tcpPort = 5000)
        {
            _discoveryPort = discoveryPort;
            _tcpPort = tcpPort;
        }

        public void Start()
        {
            if (_udpClient != null) return;

            _cts = new CancellationTokenSource();
            _udpClient = new UdpClient(_discoveryPort)
            {
                EnableBroadcast = true
            };

            _ = Task.Run(() => ListenLoopAsync(_cts.Token));
        }

        private async Task ListenLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested && _udpClient != null)
            {
                try
                {
                    UdpReceiveResult result = await _udpClient.ReceiveAsync(token);
                    string msg = Encoding.UTF8.GetString(result.Buffer);

                    if (msg == "PBL4_DISCOVER_SERVER")
                    {
                        byte[] reply = Encoding.UTF8.GetBytes($"PBL4_SERVER_HERE:{_tcpPort}");
                        await _udpClient.SendAsync(reply, reply.Length, result.RemoteEndPoint);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                }
            }
        }

        public void Stop()
        {
            try { _cts?.Cancel(); } catch { }
            try { _udpClient?.Close(); _udpClient?.Dispose(); } catch { }
            try { _cts?.Dispose(); } catch { }

            _udpClient = null;
            _cts = null;
        }

        public void Dispose() => Stop();
    }
}
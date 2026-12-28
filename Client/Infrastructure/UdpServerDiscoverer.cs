using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System.Net;
using System.Net.Sockets;
using Client.Application;

namespace Client.Infrastructure
{
    public sealed class UdpServerDiscoverer : IServerDiscoverer
    {
        private readonly int _discoveryPort;
        private readonly int _timeoutMs;

        public UdpServerDiscoverer(int discoveryPort = 5001, int timeoutMs = 1500)
        {
            _discoveryPort = discoveryPort;
            _timeoutMs = timeoutMs;
        }

        public async Task<(string Ip, int Port)?> DiscoverAsync(CancellationToken cancellationToken = default)
        {
            using var udp = new UdpClient { EnableBroadcast = true };
            byte[] request = Encoding.UTF8.GetBytes("PBL4_DISCOVER_SERVER");

            await udp.SendAsync(request, request.Length, new IPEndPoint(IPAddress.Broadcast, _discoveryPort));

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_timeoutMs);

            try
            {
                UdpReceiveResult result = await udp.ReceiveAsync(timeoutCts.Token);
                string reply = Encoding.UTF8.GetString(result.Buffer);

                if (reply.StartsWith("PBL4_SERVER_HERE:") &&
                    int.TryParse(reply.Split(':')[1], out int port))
                {
                    return (result.RemoteEndPoint.Address.ToString(), port);
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
            }

            return null;
        }
    }
}
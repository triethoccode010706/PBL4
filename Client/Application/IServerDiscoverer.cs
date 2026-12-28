using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Client.Application
{
    public interface IServerDiscoverer
    {
        Task<(string Ip, int Port)?> DiscoverAsync(CancellationToken cancellationToken = default);
    }
}
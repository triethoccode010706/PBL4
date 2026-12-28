using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Client.Application
{
    public interface IScreenStreamingService
    {
        void ConfigureServerEndpoint(string serverIp);

        Task StartAsync(CancellationToken sessionToken);

        Task StopAsync();
    }
}

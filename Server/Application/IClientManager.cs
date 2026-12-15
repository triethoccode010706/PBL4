using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Server.Domain;

namespace Server.Application
{
    public interface IClientManager
    {
        bool AddClient(ConnectedClient client);

        bool RemoveClient(string sessionId);

        ConnectedClient? GetClient(string sessionId);

        IReadOnlyList<ConnectedClient> GetClients();
        bool UpdateMachineName(string sessionId, string machineName);
        bool UpdateHeartbeat(string sessionId, DateTime heartbeatAt);
        IReadOnlyList<ConnectedClient> GetTimedOutClients(TimeSpan timeout,DateTime now);
        IReadOnlyList<ClientListEntry> GetClientList();
        event Action<ConnectedClient>? ClientUpdated;


        bool UpdateSystemInfo(
            string sessionId,
            string machineName,
            string userName,
            string ipAddress,
            string osDescription,
            string cpuInfo,
            string ramInfo,
            Guid clientId);

    }
}
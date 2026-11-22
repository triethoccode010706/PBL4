using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Server.Domain;

namespace Server.Application
{
    public sealed class ClientManager : IClientManager
    {
        private readonly ConcurrentDictionary<string, ConnectedClient>
            _clients = new();
        private readonly object _clientRegistryLock = new();

        private readonly Dictionary<Guid, ConnectedClient> _knownClients = new();

        public event Action<ConnectedClient>? ClientUpdated;

        public bool AddClient(ConnectedClient client)
        {
            lock (_clientRegistryLock)
            {
                return _clients.TryAdd(client.SessionId, client);
            }
        }

        public bool RemoveClient(string sessionId)
        {
            lock (_clientRegistryLock)
            {
                if (!_clients.TryRemove(sessionId, out var client))
                {
                    return false;
                }

                client.MarkDisconnected();
                return true;
            }
        }

        public ConnectedClient? GetClient(string sessionId)
        {
            _clients.TryGetValue(sessionId, out var client);
            return client;
        }

        public IReadOnlyList<ConnectedClient> GetClients()
        {
            return _clients.Values.ToList();
        }

        public bool UpdateMachineName(
            string sessionId,
            string machineName)
        {
            if (string.IsNullOrWhiteSpace(machineName))
            {
                return false;
            }

            ConnectedClient? client = GetClient(sessionId);

            if (client == null)
            {
                return false;
            }

            client.UpdateMachineName(machineName);
            ClientUpdated?.Invoke(client);

            return true;
        }

        public bool UpdateSystemInfo(
            string sessionId,
            string machineName,
            string userName,
            string ipAddress,
            string osDescription,
            string cpuInfo,
            string ramInfo,
            Guid clientId)
        {
            ConnectedClient client;

            lock (_clientRegistryLock)
            {
                if (!_clients.TryGetValue(sessionId, out var current))
                {
                    return false;
                }

                client = current;

                if (clientId != Guid.Empty)
                {
                    if (client.ClientId != Guid.Empty &&
                        client.ClientId != clientId)
                    {
                        return false;
                    }

                    if (_knownClients.TryGetValue(clientId, out var previous) &&
                        previous.SessionId != sessionId &&
                        _clients.ContainsKey(previous.SessionId))
                    {
                        return false;
                    }

                    client.ClientId = clientId;
                }

                client.UpdateSystemInfo(
                    machineName,
                    userName,
                    ipAddress,
                    osDescription,
                    cpuInfo,
                    ramInfo);

                if (client.ClientId != Guid.Empty)
                {
                    _knownClients[client.ClientId] = client;
                }
            }

            ClientUpdated?.Invoke(client);
            return true;
        }

        public bool UpdateHeartbeat(
            string sessionId,
            DateTime heartbeatAt)
        {
            ConnectedClient? client = GetClient(sessionId);

            if (client == null)
            {
                return false;
            }

            bool updated = client.UpdateHeartbeat(heartbeatAt);

            if (!updated)
            {
                return false;
            }

            ClientUpdated?.Invoke(client);

            return true;
        }

        public IReadOnlyList<ConnectedClient> GetTimedOutClients(
            TimeSpan timeout,
            DateTime now)
        {
            var timedOutClients = new List<ConnectedClient>();

            foreach (ConnectedClient client in GetClients())
            {
                bool timedOut = client.TryMarkTimedOut(now, timeout);

                if (timedOut)
                {
                    timedOutClients.Add(client);
                }
            }

            return timedOutClients;
        }
        public IReadOnlyList<ClientListEntry> GetClientList()
        {
            lock (_clientRegistryLock)
            {
                var rows = new List<ClientListEntry>();

                foreach (var pair in _knownClients)
                {
                    ConnectedClient client = pair.Value;
                    bool isActive = _clients.ContainsKey(client.SessionId);

                    rows.Add(new ClientListEntry(
                        $"client:{pair.Key:D}",
                        isActive ? client.SessionId : null,
                        client.GetSystemInfoSnapshot()));
                }

                foreach (ConnectedClient client in _clients.Values)
                {
                    if (client.ClientId != Guid.Empty)
                    {
                        continue;
                    }

                    rows.Add(new ClientListEntry(
                        $"session:{client.SessionId}",
                        client.SessionId,
                        client.GetSystemInfoSnapshot()));
                }

                return rows;
            }
        }
    }
}

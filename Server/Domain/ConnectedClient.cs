
namespace Server.Domain
{
    public sealed class ConnectedClient
    {
        public string SessionId { get; }
        public string RemoteEndPoint { get; }
        public DateTime ConnectedAt { get; }

        public string MachineName { get; private set; }
        public string UserName { get; private set; } = string.Empty;
        public string IpAddress { get; private set; } = string.Empty;
        public string OsDescription { get; private set; } = string.Empty;
        public string CpuInfo { get; private set; } = string.Empty;
        public string RamInfo { get; private set; } = string.Empty;

        public string PairingCode { get; private set; } = string.Empty;
        public bool IsPaired { get; private set; }

        public ClientStatus Status { get; private set; }
        public DateTime? LastHeartbeatAt { get; private set; }
        public Guid ClientId { get; internal set; }

        private readonly object _stateLock = new();

        public ConnectedClient(string sessionId, string remoteEndPoint)
        {
            SessionId = sessionId;
            RemoteEndPoint = remoteEndPoint;
            ConnectedAt = DateTime.UtcNow;

            MachineName = "Chưa có tên";
            Status = ClientStatus.Connected;
            LastHeartbeatAt = null;
        }

        public void SetPairingCode(string code)
        {
            lock (_stateLock)
            {
                PairingCode = code ?? string.Empty;
            }
        }

        public void MarkPaired()
        {
            lock (_stateLock)
            {
                IsPaired = true;
            }
        }

        public void UpdateMachineName(string machineName)
        {
            if (string.IsNullOrWhiteSpace(machineName)) return;
            lock (_stateLock) { MachineName = machineName; }
        }

        public void UpdateSystemInfo(
            string machineName,
            string userName,
            string ipAddress,
            string osDescription,
            string cpuInfo,
            string ramInfo)
        {
            lock (_stateLock)
            {
                if (!string.IsNullOrWhiteSpace(machineName))
                    MachineName = machineName;

                UserName = userName ?? string.Empty;
                IpAddress = ipAddress ?? string.Empty;
                OsDescription = osDescription ?? string.Empty;
                CpuInfo = cpuInfo ?? string.Empty;
                RamInfo = ramInfo ?? string.Empty;
            }
        }

        public bool UpdateHeartbeat(DateTime heartbeatAt)
        {
            lock (_stateLock)
            {
                if (Status != ClientStatus.Connected) return false;
                LastHeartbeatAt = heartbeatAt;
                return true;
            }
        }

        public bool TryMarkTimedOut(DateTime now, TimeSpan timeout)
        {
            lock (_stateLock)
            {
                if (Status != ClientStatus.Connected) return false;
                DateTime lastSeen = LastHeartbeatAt ?? ConnectedAt;
                if (now - lastSeen < timeout) return false;
                Status = ClientStatus.TimedOut;
                return true;
            }
        }

        public ClientSystemInfo GetSystemInfoSnapshot()
        {
            lock (_stateLock)
            {
                return new ClientSystemInfo
                {
                    MachineName = MachineName,
                    UserName = UserName,
                    IpAddress = IpAddress,
                    OsDescription = OsDescription,
                    CpuInfo = CpuInfo,
                    RamInfo = RamInfo
                };
            }
        }

        public void MarkDisconnected()
        {
            lock (_stateLock)
            {
                if (Status == ClientStatus.Connected)
                {
                    Status = ClientStatus.Disconnected;
                }
            }
        }
    }
}
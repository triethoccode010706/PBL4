using System.Windows;
using Server.Application;
using Server.Infrastructure;
using Server.Presentation;
using Shared.Protocol;

namespace Server
{
    public partial class App : System.Windows.Application
    {
        private IManagementService? _management;

        private void OnStartup(object sender, StartupEventArgs e)
        {
            var connectionManager = new ConnectionManager();
            var server = new TcpServer(
                5000,
                connectionManager,
                dispatcherFactory: ProtocolServices.CreateServerDispatcher);

            ILanDiscoveryResponder discoveryResponder = new UdpLanDiscoveryResponder(
                discoveryPort: 5001,
                tcpPort: 5000);

            var clientManager = new ClientManager();
            IHeartbeatService heartbeatService = new HeartbeatService(connectionManager, clientManager);
            IAuthenticationService authenticationService = new AuthenticationService();
            IScreenReceiver screenReceiver = new UdpScreenReceiver(connectionManager);

            _management = new ManagementService(
                server,
                discoveryResponder,
                connectionManager,
                clientManager,
                heartbeatService,
                authenticationService,
                screenReceiver);

            var window = new MainWindow(_management);
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _management?.Stop();
            base.OnExit(e);
        }
    }
}
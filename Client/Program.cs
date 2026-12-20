using System.Windows.Forms;
using Client.Application;
using Client.Domain;
using Client.Infrastructure;
using Client.Presentation;
using Shared.Network;
using Shared.Protocol;

class Program
{
    [STAThread]
    static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        ITcpClient tcpClient = new TcpClientService();
        IServerDiscoverer discoverer = new UdpServerDiscoverer(discoveryPort: 5001);
        IScreenCapture screenCapture = new ScreenCaptureService();
        IScreenFrameSender frameSender = new ScreenFrameSender(tcpClient);
        IScreenStreamingService streaming = new ScreenStreamingService(screenCapture, frameSender);
        IMouseController mouseController = new MouseController();
        IKeyboardController keyboardController = new KeyboardController();
        Guid clientId = ClientIdentityStore.LoadOrCreate();

                screenCapture,
                frameSender);

        IClientAgent agent = new ClientAgent(
            tcpClient,
            discoverer,
            new MachineInfoProvider(),
            screenCapture,
            streaming,
            mouseController,
            keyboardController,
            clientId);

        Application.Run(new ClientMainForm(agent));
    }
}
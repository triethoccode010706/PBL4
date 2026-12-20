using System.Windows.Forms;
using Client.Application;
using Client.Domain;
using Client.Infrastructure;
using Client.Presentation;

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
        IScreenStreamingService streaming =
            new ScreenStreamingService(screenCapture, "127.0.0.1");
        IMouseController mouseController = new MouseController();
        IKeyboardController keyboardController = new KeyboardController();
        Guid clientId = ClientIdentityStore.LoadOrCreate();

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
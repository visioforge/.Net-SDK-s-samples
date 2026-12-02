namespace WebRTCVideoCallMB
{
    /// <summary>
    /// The application class.
    /// </summary>
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
        }

        protected override Window CreateWindow(IActivationState activationState)
        {
            return new Window(new AppShell()) { Title = "WebRTC Video Call" };
        }
    }
}

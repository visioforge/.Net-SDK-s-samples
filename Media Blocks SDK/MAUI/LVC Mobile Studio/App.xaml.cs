namespace LVC_Mobile_Studio
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
        }

        protected override Window CreateWindow(IActivationState activationState)
        {
            return new Window(new AppShell()) { Title = "LVC Mobile Studio" };
        }
    }
}

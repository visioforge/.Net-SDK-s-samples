using Microsoft.Maui.ApplicationModel;

namespace SemanticVideoSearchMB
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
            UserAppTheme = AppTheme.Dark;

            MainPage = new AppShell();
        }

        protected override Window CreateWindow(IActivationState activationState)
        {
            var window = base.CreateWindow(activationState);
            window.Title = "Semantic Video Search";
            return window;
        }
    }
}
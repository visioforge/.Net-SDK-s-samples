using Microsoft.Maui.ApplicationModel;

namespace Player_Semantic_Video_Search_X
{
    /// <summary>
    /// The app class.
    /// </summary>
    public partial class App : Application
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="App"/> class.
        /// </summary>
        public App()
        {
            InitializeComponent();
            UserAppTheme = AppTheme.Dark;

            MainPage = new AppShell();
        }

        /// <inheritdoc />
        protected override Window CreateWindow(IActivationState activationState)
        {
            var window = base.CreateWindow(activationState);
            window.Title = "Media Player SDK X .Net — Semantic Video Search";
            return window;
        }
    }
}
using System.Windows;

namespace Device_Diagnostics
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // The diagnostics tool sends nothing: no usage events and no trial events.
            VisioForge.Core.VisioForgeX.Debug_Telemetry = false;

            base.OnStartup(e);
        }
    }
}

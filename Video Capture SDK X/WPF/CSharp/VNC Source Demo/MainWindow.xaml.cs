using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.VideoCaptureX;

namespace VNC_Source_Demo
{
    /// <summary>
    /// Interaction logic for the VNC Source Demo WPF demo's MainWindow.
    /// Demonstrates how to connect to and capture from a VNC server using the X-engine.
    /// </summary>
    public partial class MainWindow : Window
    {

        // The teardown is running: the first close is cancelled and re-issued when it ends.
        private bool _closing;

        // The teardown is done and the window closes for real: let that close through.
        private bool _readyToClose;

        private VideoCaptureCoreX _videoCapture;

        private System.Timers.Timer tmRecording = new System.Timers.Timer(1000);

        private readonly Stopwatch _elapsed = new Stopwatch();

        public MainWindow()
        {
            InitializeComponent();

            
        }

        /// <summary>
        /// Handles the OnError event of the _videoCapture control.
        /// Outputs error messages to the debug console.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="ErrorsEventArgs"/> instance containing the error information.</param>
        private void VideoCapture_OnError(object sender, ErrorsEventArgs e)
        {
            Debug.WriteLine(e.Message);

            // The source connects after the start: a failed connection comes here
            if (e.IsFatal)
            {
                tmRecording.Stop();
            }
        }

        /// <summary>
        /// Creates a new instance of the video capture engine and subscribes to error events.
        /// </summary>
        private void CreateEngine()
        {
            _videoCapture = new VideoCaptureCoreX(VideoView1);
            _videoCapture.OnError += VideoCapture_OnError;
        }

        /// <summary>
        /// Asynchronously disposes of the video capture engine and unsubscribes from events.
        /// </summary>
        /// <returns>A task representing the asynchronous operation.</returns>
        private async Task DestroyEngineAsync()
        {
            tmRecording.Stop();

            if (_videoCapture != null)
            {
                _videoCapture.OnError -= VideoCapture_OnError;

                await _videoCapture.DisposeAsync();
                _videoCapture = null;
            }
        }

        /// <summary>
        /// Updates the recording duration in the UI.
        /// </summary>
        private void UpdateRecordingTime()
        {
            // Time since Start, not the pipeline position: a VNC server sends no frames while its screen is still.
            Dispatcher.BeginInvoke((Action)(() =>
            {
                lbTimestamp.Text = _elapsed.Elapsed.ToString(@"hh\:mm\:ss");
            }));
        }

        /// <summary>
        /// Handles the Click event of the btStart control.
        /// Configures the engine with VNC server settings and starts the stream.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            await DestroyEngineAsync();
            CreateEngine();

            //_pipeline.Debug_Mode = cbDebugMode.IsChecked == true;
            _videoCapture.Debug_Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

            var vncSettings = new VNCSourceSettings(); ;
            if (rbHost.IsChecked == true)
            {
                vncSettings.Host = edHost.Text;
                vncSettings.Port = Convert.ToInt32(edPort.Text);
            }
            else
            {
                vncSettings.Uri = edURL.Text;
            }

            
            vncSettings.Password = edPassword.Text;

            _videoCapture.Video_Source = vncSettings;

            _elapsed.Restart();
            tmRecording.Start();

            // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
            if (!await _videoCapture.StartAsync())
            {
                Debug.WriteLine("Failed to start the pipeline.");
                try { await _videoCapture.StopAsync(); } catch (Exception ex) { Debug.WriteLine(ex); }
                await DestroyEngineAsync();
                return;
            }
        }

        /// <summary>
        /// Handles the Click event of the btStop control.
        /// Stops the VNC stream and cleans up the engine.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            tmRecording.Stop();

            await _videoCapture.StopAsync();

            await DestroyEngineAsync();
        }

        /// <summary>
        /// Handles the Loaded event of the Window.
        /// Initializes the SDK and prepares the engine.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // We have to initialize the engine on start
            Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
            this.IsEnabled = false;
            await VisioForgeX.InitSDKAsync();
            this.IsEnabled = true;
            Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

            CreateEngine();

            Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

            tmRecording.Elapsed += (senderx, args) => { UpdateRecordingTime(); };
        }

        /// <summary>
        /// Handles the Closing event of the Window.
        /// Ensures the engine is stopped and resources are released.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="System.ComponentModel.CancelEventArgs"/> instance containing the event data.</param>
        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_readyToClose)
            {
                return; // our own Close() after the teardown: let it through
            }

            if (_closing)
            {
                // The teardown is still running: block the repeated close, or the window
                // vanishes before the SDK shutdown completes.
                e.Cancel = true;
                return;
            }

            // The teardown awaits: hold the window open until it ends, then close for real.
            e.Cancel = true;
            _closing = true;

            try
            {
                tmRecording.Stop();

                await DestroyEngineAsync();

                VisioForgeX.DestroySDK();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
            finally
            {
                // The teardown is done: close for real.
                _readyToClose = true;
                _ = Dispatcher.BeginInvoke(new Action(Close));
            }
        }
    }
}

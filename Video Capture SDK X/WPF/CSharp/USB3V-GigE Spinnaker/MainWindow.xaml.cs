using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.VideoCaptureX;

namespace USB3V_GigE_Spinnaker
{
    /// <summary>
    /// Interaction logic for the USB3V-GigE Spinnaker WPF demo's MainWindow.
    /// Demonstrates how to discover and capture from FLIR/Teledyne Spinnaker cameras using the X-engine.
    /// </summary>
    public partial class MainWindow : Window
    {
        private VideoCaptureCoreX _core;

        private System.Timers.Timer tmRecording = new System.Timers.Timer(1000);

        private bool _closing;

        public MainWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Handles the OnError event of the video capture engine.
        /// Outputs error messages to the debug console.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="ErrorsEventArgs"/> instance containing the error information.</param>
        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            Debug.WriteLine(e.Message);
        }

        /// <summary>
        /// Creates a new instance of the video capture engine and configures event handlers.
        /// </summary>
        private void CreateEngine()
        {
            _core = new VideoCaptureCoreX(VideoView1);
            _core.OnError += Pipeline_OnError;
            _core.Debug_Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");
        }

        /// <summary>
        /// Asynchronously stops and disposes of the video capture engine.
        /// </summary>
        /// <returns>A task representing the asynchronous operation.</returns>
        private async Task DestroyEngineAsync()
        {
            if (_core != null)
            {
                try
                {
                    await _core.StopAsync();
                }
                finally
                {
                    _core.OnError -= Pipeline_OnError;
                    await _core.DisposeAsync();
                    _core = null;
                }
            }
        }

        /// <summary>
        /// Asynchronously updates the recording duration displayed in the UI.
        /// </summary>
        private void UpdateRecordingTime()
        {
            var ts = _core.Duration();

            if (Math.Abs(ts.TotalMilliseconds) < 0.01)
            {
                return;
            }

            Dispatcher.BeginInvoke((Action)(() =>
            {
                lbTimestamp.Text = ts.ToString(@"hh\:mm\:ss");
            }));
        }

        /// <summary>
        /// Handles the Click event of the btStart control.
        /// Configures the engine for the selected Spinnaker camera with custom resolution and frame rate, then starts the stream.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(cbCamera.Text))
            {
                MessageBox.Show("Select a camera first.");
                return;
            }

            // Window_Loaded created the first engine; Stop disposes it.
            if (_core == null)
            {
                CreateEngine();
            }

            var sourceSettings = new SpinnakerSourceSettings(cbCamera.Text, new VisioForge.Core.Types.Rect(0, 0, Convert.ToInt32(edWidth.Text), Convert.ToInt32(edHeight.Text)), new VideoFrameRate(Convert.ToDouble(edFrameRate.Text.Replace(',', '.'), CultureInfo.InvariantCulture)));
            _core.Video_Source = sourceSettings;

            _core.Audio_Play = false;

            // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
            if (!await _core.StartAsync())
            {
                MessageBox.Show("Failed to start the pipeline.");
                try { await _core.StopAsync(); } catch (Exception ex) { Debug.WriteLine(ex); }
                await DestroyEngineAsync();
                return;
            }

            tmRecording.Start();
        }

        /// <summary>
        /// Handles the Click event of the btStop control.
        /// Stops the stream and cleans up engine resources.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            tmRecording.Stop();

            await DestroyEngineAsync();
        }

        /// <summary>
        /// Handles the Loaded event of the window.
        /// Initializes the SDK and enumerates available Spinnaker cameras.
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

            SpinnakerCameraInfo[] sources;
            try
            {
                sources = await DeviceEnumerator.Shared.SpinnakerSourcesAsync();
            }
            catch (Exception ex)
            {
                // For example, the Spinnaker SDK is not installed.
                MessageBox.Show(this, ex.Message);
                return;
            }

            foreach (var device in sources)
            {
                cbCamera.Items.Add(device.Name);
            }

            if (cbCamera.Items.Count > 0)
            {
                cbCamera.SelectedIndex = 0;
            }
        }

        /// <summary>
        /// Handles the Closing event of the window.
        /// Ensures SDK resources are released.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="System.ComponentModel.CancelEventArgs"/> instance containing the event data.</param>
        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_closing)
            {
                return;
            }

            // Closing does not await an async handler: keep the window open until teardown is done.
            _closing = true;
            e.Cancel = true;
            IsEnabled = false;

            tmRecording.Stop();

            try
            {
                await DestroyEngineAsync();
                VisioForgeX.DestroySDK();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }

            // Deferred: WPF throws if Close() runs while this Closing call is still on the stack.
            _ = Dispatcher.BeginInvoke(new Action(Close));
        }
    }
}
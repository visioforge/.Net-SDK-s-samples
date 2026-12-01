




namespace RTSP_Preview
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Timers;
    using System.Windows;
    using System.Windows.Input;

    using VisioForge.Core;
    using VisioForge.Core.ONVIFX;
    using VisioForge.Core.MediaBlocks;
    using VisioForge.Core.MediaBlocks.AudioRendering;
    using VisioForge.Core.MediaBlocks.Sources;
    using VisioForge.Core.MediaBlocks.VideoRendering;
    using VisioForge.Core.ONVIFDiscovery;
    using VisioForge.Core.ONVIFDiscovery.Models;
    using VisioForge.Core.Types.Events;
    using VisioForge.Core.Types.X.Sources;
    using VisioForge.Core.UI;
    using VisioForge.Core.VideoCaptureX;
    using Application = System.Windows.Forms.Application;
    using Task = System.Threading.Tasks.Task;
    using Uri = System.Uri;
    using System.Linq;

    /// <summary>
    /// Interaction logic for Window1.xaml.
    /// </summary>
    public partial class Window1 : IDisposable
    {
        // Window_Loaded is still starting the SDK: the init and the device enumeration after it.
        private bool _loading;

        private bool _closeAfterInit;

        // The teardown is running: the first close is cancelled and re-issued when it ends.
        private bool _closing;

        // The teardown is done and the window closes for real: let that close through.
        private bool _readyToClose;

        /// <summary>
        /// The recording timer.
        /// </summary>
        private Timer tmRecording = new Timer(1000);

        /// <summary>
        /// The ONVIF client.
        /// </summary>
        private ONVIFClientX onvifClient;

        /// <summary>
        /// The ONVIF discovery instance.
        /// </summary>
        private Discovery _onvifDiscovery = new Discovery();

        /// <summary>
        /// The cancellation token source.
        /// </summary>
        private System.Threading.CancellationTokenSource _cts;

        /// <summary>
        /// The pipeline.
        /// </summary>
        private MediaBlocksPipeline _pipeline;

        /// <summary>
        /// The RTSP source.
        /// </summary>
        private RTSPSourceBlock _rtspSource;

        /// <summary>
        /// The video renderer.
        /// </summary>
        private VideoRendererBlock _videoRenderer;

        /// <summary>
        /// The audio renderer.
        /// </summary>
        private AudioRendererBlock _audioRenderer;

        /// <summary>
        /// Value indicating whether the object is disposed.
        /// </summary>
        private bool disposedValue;

        /// <summary>
        /// Initializes a new instance of the <see cref="Window1"/> class.
        /// </summary>
        public Window1()
        {
            InitializeComponent();

            Application.EnableVisualStyles();
        }

        /// <summary>
        /// Create engine.
        /// </summary>
        private void CreateEngine()
        {
            _pipeline = new MediaBlocksPipeline();

            _pipeline.OnError += VideoCapture1_OnError;
            _pipeline.OnStop += Pipeline_OnStop;
        }

        /// <summary>
        /// Destroy engine async.
        /// </summary>
        private async Task DestroyEngineAsync()
        {
            if (_pipeline != null)
            {
                _pipeline.OnError -= VideoCapture1_OnError;
                _pipeline.OnStop -= Pipeline_OnStop;

                await _pipeline.StopAsync();

                await _pipeline.DisposeAsync();
                _pipeline = null;
            }
        }

        /// <summary>
        /// Form 1 load.
        /// </summary>
        private async void Form1_Load(object sender, RoutedEventArgs e)
        {
            _loading = true;
            try
            {
                // We have to initialize the engine on start
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                this.IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                Title += $" (SDK v{VideoCaptureCoreX.SDK_Version})";

                tmRecording.Elapsed += async (senderx, args) =>
                {
                    await UpdateRecordingTime();
                };
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);

                if (!_closeAfterInit)
                {
                    MessageBox.Show(this, $"Error during initialization: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                _loading = false;

                if (_closeAfterInit)
                {
                    Close();
                }
            }
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(cbIPURL.Text))
            {
                MessageBox.Show(this, "Enter the camera URL.");
                return;
            }

            // Starting takes a few seconds, so block the button - a second click would build
            // a second pipeline over the same VideoView and open a second session to the camera.
            btStart.IsEnabled = false;

            try
            {
                // Release the previous pipeline, if any - the stream may have ended on its own.
                await DestroyEngineAsync();

                CreateEngine();

                if (onvifClient != null)
                {
                    onvifClient.Dispose();
                    onvifClient = null;

                    btONVIFConnect.Content = "Connect";
                }

                mmLog.Clear();

                var audioEnabled = cbIPAudioCapture.IsChecked == true; 
                var lowLatencyMode = cbLowLatencyMode.IsChecked == true;
                _pipeline.Debug_Mode = cbDebugMode.IsChecked == true;
                _pipeline.Debug_Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

                // An ONVIF device-service URL is resolved to the profile selected for that camera, or to its best stream.
                var rtsp = await RTSPSourceSettings.CreateAsync(new Uri(cbIPURL.Text), edIPLogin.Text, edIPPassword.Password, audioEnabled, cbIPURL.Text == edONVIFURL.Text ? cbONVIFProfile.SelectedItem as string : null);
                edONVIFLiveVideoURL.Text = rtsp.Uri.ToString();

                // Enable low latency mode if checkbox is checked
                if (lowLatencyMode)
                {
                    rtsp.LowLatencyMode = true;
                    mmLog.Text += "Low latency mode enabled (latency=150ms, no buffering)" + Environment.NewLine;
                }

                if (cbTransport.SelectedIndex == 1)
                {
                    rtsp.AllowedProtocols = RTSPSourceProtocol.TCP;
                    mmLog.Text += "Transport: TCP" + Environment.NewLine;
                }
                else if (cbTransport.SelectedIndex == 2)
                {
                    rtsp.AllowedProtocols = RTSPSourceProtocol.UDP;
                    mmLog.Text += "Transport: UDP" + Environment.NewLine;
                }

                rtsp.ForceCustomKeepAlive = cbForceCustomKeepAlive.IsChecked == true;
                if (rtsp.ForceCustomKeepAlive)
                {
                    mmLog.Text += "Force custom keep-alive enabled" + Environment.NewLine;
                }

                var info = rtsp.GetInfo();

                if (info == null)
                {
                    MessageBox.Show(this, "Unable to get RTSP source info. Check the URL, the login and the password.");
                    await DestroyEngineAsync();
                    btStart.IsEnabled = true;
                    return;
                }

                _rtspSource = new RTSPSourceBlock(rtsp);

                _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1);

                // Disable sync for low latency mode to reduce display latency
                if (lowLatencyMode)
                {
                    _videoRenderer.IsSync = false;
                    mmLog.Text += "Video renderer sync disabled for low latency" + Environment.NewLine;
                }

                _pipeline.Connect(_rtspSource.VideoOutput, _videoRenderer.Input);

                if (audioEnabled && info.AudioStreams.Count > 0)
                {
                    _audioRenderer = new AudioRendererBlock();
                    _pipeline.Connect(_rtspSource.AudioOutput, _audioRenderer.Input);
                }

                if (!await _pipeline.StartAsync())
                {
                    await DestroyEngineAsync();
                    btStart.IsEnabled = true;
                    return;
                }

                tmRecording.Start();
            }
            catch (Exception ex)
            {
                await DestroyEngineAsync();
                btStart.IsEnabled = true;

                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                tmRecording.Stop();

                await DestroyEngineAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }

            btStart.IsEnabled = true;
        }

        /// <summary>
        /// Handles the pipeline stop event, including the stream being interrupted by the camera.
        /// </summary>
        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            Log(e.Successful ? "Playback stopped." : "Playback stopped: the stream was interrupted.");

            Dispatcher.Invoke(() =>
            {
                tmRecording.Stop();
                btStart.IsEnabled = true;
            });
        }

        /// <summary>
        /// Ll video tutorials link clicked.
        /// </summary>
        private void llVideoTutorials_LinkClicked(object sender, MouseButtonEventArgs e)
        {
            var startInfo = new ProcessStartInfo("explorer.exe", HelpLinks.VideoTutorials);
            Process.Start(startInfo);
        }

        /// <summary>
        /// Log.
        /// </summary>
        private void Log(string txt)
        {
            Dispatcher.Invoke(() => { mmLog.Text = mmLog.Text + txt + Environment.NewLine; });
        }

        /// <summary>
        /// Video capture 1 on error.
        /// </summary>
        private void VideoCapture1_OnError(object sender, ErrorsEventArgs e)
        {
            Log(e.Message);
        }

        /// <summary>
        /// Handles the bt onvif connect click event.
        /// </summary>
        private async void btONVIFConnect_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (btONVIFConnect.Content.ToString() == "Connect")
                {
                    try
                    {
                        btONVIFConnect.IsEnabled = false;
                        btONVIFConnect.Content = "Connecting";

                        if (onvifClient != null)
                        {
                            onvifClient.Dispose();
                            onvifClient = null;
                        }

                        onvifClient = new ONVIFClientX();
                        var result = await onvifClient.ConnectAsync(edONVIFURL.Text, edONVIFLogin.Text, edONVIFPassword.Password);
                        if (!result)
                        {
                            onvifClient.Dispose();
                            onvifClient = null;
                            btONVIFConnect.Content = "Connect";
                            MessageBox.Show(this, "Unable to connect to ONVIF camera. Please check credentials and URL.");
                            return;
                        }

                        lbONVIFCameraInfo.Content = $"Camera name {onvifClient.DeviceInformation?.Model}, serial number {onvifClient.DeviceInformation?.SerialNumber}";

                        cbONVIFProfile.Items.Clear();
                        var profiles = await onvifClient.GetProfilesAsync();
                        if (profiles != null && profiles.Length > 0)
                        {
                            foreach (var profile in profiles)
                            {
                                cbONVIFProfile.Items.Add($"{profile.Name}");
                            }
                        }

                        // Play the ONVIF URL itself: the SDK picks the best profile, or the one selected in the list.
                        cbIPURL.Text = edONVIFURL.Text;

                        edIPLogin.Text = edONVIFLogin.Text;
                        edIPPassword.Password = edONVIFPassword.Password;

                        btONVIFConnect.Content = "Disconnect";
                    }
                    catch (Exception ex)
                    {
                        onvifClient?.Dispose();
                        onvifClient = null;
                        Log($"ONVIF connection error: {ex.Message}");
                        btONVIFConnect.Content = "Connect";
                    }
                    finally
                    {
                        btONVIFConnect.IsEnabled = true;
                    }
                }
                else
                {
                    btONVIFConnect.Content = "Connect";

                    if (onvifClient != null)
                    {
                        onvifClient.Dispose();
                        onvifClient = null;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt resume click event.
        /// </summary>
        private async void btResume_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await _pipeline.ResumeAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt pause click event.
        /// </summary>
        private async void btPause_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await _pipeline.PauseAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Update recording time.
        /// </summary>
        private async Task UpdateRecordingTime()
        {
            if (_pipeline == null)
            {
                return;
            }

            var ts = await _pipeline.Position_GetAsync();

            if (Math.Abs(ts.TotalMilliseconds) < 0.01)
            {
                return;
            }

            Dispatcher.Invoke((Action)(() =>
            {
                lbTimestamp.Text = "Duration: " + ts.ToString(@"hh\:mm\:ss");
            }));
        }

        /// <summary>
        /// Handles the bt list onvif sources click event.
        /// </summary>
        private void btListONVIFSources_Click(object sender, RoutedEventArgs e)
        {
            cbIPURL.Items.Clear();

            _cts?.Cancel();
            _cts = new System.Threading.CancellationTokenSource();

            Task.Run(async () =>
            {
                try
                {
                    await _onvifDiscovery.Discover(5, (device) =>
                    {
                        if (device.XAdresses?.Any() == true)
                        {
                            Dispatcher.Invoke(() =>
                            {
                                var address = device.XAdresses.FirstOrDefault();
                                if (!string.IsNullOrEmpty(address))
                                {
                                    cbIPURL.Items.Add(address);

                                    if (cbIPURL.Items.Count == 1)
                                    {
                                        cbIPURL.SelectedIndex = 0;
                                    }
                                }
                            });
                        }
                    }, _cts.Token);
                }
                catch (OperationCanceledException)
                {
                    // Discovery cancelled
                }
            });
        }

        /// <summary>
        /// Window closing.
        /// </summary>
        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Closed while the SDK starts: close once it is up, the Loaded handler does it.
            if (_loading)
            {
                e.Cancel = true;
                _closeAfterInit = true;
                return;
            }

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
                await DestroyEngineAsync();

                VisioForgeX.DestroySDK();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
            finally
            {
                // The teardown is done: close for real.
                _readyToClose = true;
                _ = Dispatcher.BeginInvoke(new Action(Close));
            }
        }

        /// <summary>
        /// Dispose.
        /// </summary>
        protected virtual void Dispose(bool disposing)
        {
            if (!disposedValue)
            {
                if (disposing)
                {
                    if (onvifClient != null)
                    {
                        onvifClient.Dispose();
                        onvifClient = null;
                    }

                    tmRecording?.Dispose();
                    tmRecording = null;
                }

                disposedValue = true;
            }
        }

        ~Window1()
        {
            // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
            Dispose(disposing: false);
        }

        /// <summary>
        /// Dispose.
        /// </summary>
        public void Dispose()
        {
            // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }
}




namespace RTSP_Preview_WinForms
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using System.Windows.Forms;

    using VisioForge.Core;
    using VisioForge.Core.ONVIFX;
    using VisioForge.Core.MediaBlocks;
    using VisioForge.Core.MediaBlocks.AudioRendering;
    using VisioForge.Core.MediaBlocks.Sources;
    using VisioForge.Core.MediaBlocks.VideoRendering;
    using VisioForge.Core.ONVIFDiscovery;
    using VisioForge.Core.Types.Events;
    using VisioForge.Core.Types.X.Sources;
    using VisioForge.Core.UI;
    using VisioForge.Core.VideoCaptureX;

    /// <summary>
    /// The main form of the application.
    /// </summary>
    public partial class Form1 : Form
    {
        /// <summary>
        /// The recording timer.
        /// </summary>
        private System.Windows.Forms.Timer tmRecording = new System.Windows.Forms.Timer();

        /// <summary>
        /// The ONVIF client.
        /// </summary>
        private ONVIFClientX onvifClient;

        /// <summary>
        /// The ONVIF discovery.
        /// </summary>
        private Discovery _onvifDiscovery = new Discovery();
        
        /// <summary>
        /// The cancellation token source.
        /// </summary>
        private CancellationTokenSource _cts;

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
        /// The closing flag.
        /// </summary>
        private bool _isClosing = false;

        public Form1()
        {
            InitializeComponent();

            tmRecording.Interval = 1000;
            tmRecording.Tick += async (sender, args) =>
            {
                await UpdateRecordingTime();
            };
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
        /// Handles the form 1 load event.
        /// </summary>
        private async void Form1_Load(object sender, EventArgs e)
        {
#if NETCOREAPP
            // PlaceholderText is .NET 5+; the net472 project of this demo shares this file.
            edONVIFURL.PlaceholderText = "http://<camera-ip>/onvif/device_service";
#endif
            try
            {
                // We have to initialize the engine on start
                Text += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.Enabled = false;
                await VisioForgeX.InitSDKAsync();
                this.Enabled = true;
                Text = Text.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                Text += $" (SDK v{VideoCaptureCoreX.SDK_Version})";
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(cbIPURL.Text))
            {
                MessageBox.Show(this, "Enter the camera URL.");
                return;
            }

            // Starting takes a few seconds, so block the button - a second click would build
            // a second pipeline over the same VideoView and open a second session to the camera.
            btStart.Enabled = false;

            try
            {
                // Release the previous pipeline, if any - the stream may have ended on its own.
                await DestroyEngineAsync();

                CreateEngine();

                if (onvifClient != null)
                {
                    onvifClient.Dispose();
                    onvifClient = null;

                    btONVIFConnect.Text = "Connect";
                }

                mmLog.Clear();

                var audioEnabled = cbIPAudioCapture.Checked;
                var lowLatencyMode = cbLowLatencyMode.Checked;
                _pipeline.Debug_Mode = cbDebugMode.Checked;
                _pipeline.Debug_Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

                // An ONVIF device-service URL is resolved to the profile selected for that camera, or to its best stream.
                var rtsp = await RTSPSourceSettings.CreateAsync(new Uri(cbIPURL.Text), edIPLogin.Text, edIPPassword.Text, audioEnabled, cbIPURL.Text == edONVIFURL.Text ? cbONVIFProfile.SelectedItem as string : null);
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

                rtsp.ForceCustomKeepAlive = cbForceCustomKeepAlive.Checked;
                if (rtsp.ForceCustomKeepAlive)
                {
                    mmLog.Text += "Force custom keep-alive enabled" + Environment.NewLine;
                }

                var info = rtsp.GetInfo();

                if (info == null)
                {
                    MessageBox.Show(this, "Unable to get RTSP source info. Check the URL, the login and the password.");
                    await DestroyEngineAsync();
                    btStart.Enabled = true;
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
                    btStart.Enabled = true;
                    return;
                }

                tmRecording.Start();
            }
            catch (Exception ex)
            {
                await DestroyEngineAsync();
                btStart.Enabled = true;

                MessageBox.Show(this, ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, EventArgs e)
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

            btStart.Enabled = true;
        }

        /// <summary>
        /// Handles the pipeline stop event, including the stream being interrupted by the camera.
        /// </summary>
        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            Log(e.Successful ? "Playback stopped." : "Playback stopped: the stream was interrupted.");

            if (InvokeRequired)
            {
                Invoke((Action)(() => { tmRecording.Stop(); btStart.Enabled = true; }));
            }
            else
            {
                tmRecording.Stop();
                btStart.Enabled = true;
            }
        }

        /// <summary>
        /// Ll video tutorials link clicked.
        /// </summary>
        private void llVideoTutorials_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            var startInfo = new ProcessStartInfo("explorer.exe", HelpLinks.VideoTutorials);
            Process.Start(startInfo);
        }

        /// <summary>
        /// Log.
        /// </summary>
        private void Log(string txt)
        {
            if (InvokeRequired)
            {
                Invoke((Action)(() => { mmLog.Text = mmLog.Text + txt + Environment.NewLine; }));
            }
            else
            {
                mmLog.Text = mmLog.Text + txt + Environment.NewLine;
            }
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
        private async void btONVIFConnect_Click(object sender, EventArgs e)
        {
            try
            {
                if (btONVIFConnect.Text == "Connect")
                {
                    try
                    {
                        btONVIFConnect.Enabled = false;
                        btONVIFConnect.Text = "Connecting";

                        if (onvifClient != null)
                        {
                            onvifClient.Dispose();
                            onvifClient = null;
                        }

                        onvifClient = new ONVIFClientX();
                        var result = await onvifClient.ConnectAsync(edONVIFURL.Text, edONVIFLogin.Text, edONVIFPassword.Text);
                        if (!result)
                        {
                            onvifClient.Dispose();
                            onvifClient = null;
                            btONVIFConnect.Text = "Connect";
                            MessageBox.Show(this, "Unable to connect to ONVIF camera. Please check credentials and URL.");
                            return;
                        }

                        lbONVIFCameraInfo.Text = $"Camera name {onvifClient.DeviceInformation?.Model}, serial number {onvifClient.DeviceInformation?.SerialNumber}";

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
                        edIPPassword.Text = edONVIFPassword.Text;

                        btONVIFConnect.Text = "Disconnect";
                    }
                    catch (Exception ex)
                    {
                        onvifClient?.Dispose();
                        onvifClient = null;
                        Log($"ONVIF connection error: {ex.Message}");
                        btONVIFConnect.Text = "Connect";
                    }
                    finally
                    {
                        btONVIFConnect.Enabled = true;
                    }
                }
                else
                {
                    btONVIFConnect.Text = "Connect";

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
        private async void btResume_Click(object sender, EventArgs e)
        {
            try
            {
                if (_pipeline == null)
                {
                    return;
                }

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
        private async void btPause_Click(object sender, EventArgs e)
        {
            try
            {
                if (_pipeline == null)
                {
                    return;
                }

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

            if (InvokeRequired)
            {
                Invoke((Action)(() =>
                {
                    lbTimestamp.Text = "Duration: " + ts.ToString(@"hh\:mm\:ss");
                }));
            }
            else
            {
                lbTimestamp.Text = "Duration: " + ts.ToString(@"hh\:mm\:ss");
            }
        }

        /// <summary>
        /// Handles the bt list onvif sources click event.
        /// </summary>
        private void btListONVIFSources_Click(object sender, EventArgs e)
        {
            cbIPURL.Items.Clear();

            _cts?.Cancel();
            _cts = new CancellationTokenSource();

            Task.Run(async () =>
            {
                try
                {
                    await _onvifDiscovery.Discover(5, (device) =>
                    {
                        if (device.XAdresses?.Any() == true)
                        {
                            if (InvokeRequired)
                            {
                                Invoke((Action)(() =>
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
                                }));
                            }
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
        /// Form 1 form closing.
        /// </summary>
        private async void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            try
            {
                // If already processed closing, allow the form to close
                if (_isClosing)
                {
                    return;
                }

                // Prevent the form from closing until cleanup is complete
                e.Cancel = true;
                _isClosing = true;

                tmRecording.Stop();

                await DestroyEngineAsync();

                if (onvifClient != null)
                {
                    onvifClient.Dispose();
                    onvifClient = null;
                }

                VisioForgeX.DestroySDK();

                // Now allow the form to close
                BeginInvoke(new Action(Close));
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Dispose.
        /// </summary>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (components != null)
                {
                    components.Dispose();
                }

                if (onvifClient != null)
                {
                    onvifClient.Dispose();
                    onvifClient = null;
                }

                tmRecording?.Dispose();
                tmRecording = null;
            }

            base.Dispose(disposing);
        }
    }
}



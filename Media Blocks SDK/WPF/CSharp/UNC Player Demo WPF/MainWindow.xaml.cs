using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

using VisioForge.Core;
using VisioForge.Core.Helpers;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sources;

namespace MediaBlocks_UNC_Player_Demo_WPF
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK: the init and the device enumeration after it.
        private bool _loading;

        private bool _closeAfterInit;

        private System.Timers.Timer _timer;

        private volatile bool _timerFlag;

        /// <summary>
        /// The duration of the current file, shown in the time label after playback stops.
        /// </summary>
        private TimeSpan _duration;

        private MediaBlocksPipeline _pipeline;

        private VideoRendererBlock _videoRenderer;

        private AudioRendererBlock _audioRenderer;

        private UniversalSourceBlock _fileSource;

        private bool _smbConnected;

        private string _smbSharePath;

        public MainWindow()
        {
            InitializeComponent();
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _loading = true;
            try
            {
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                this.IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                _timer = new System.Timers.Timer(500);
                _timer.Elapsed += _timer_Elapsed;

                var audioOutputDevices = (await AudioRendererBlock.GetDevicesAsync(AudioOutputDeviceAPI.DirectSound)).ToArray();
                cbAudioOutput.Items.Clear();
                if (audioOutputDevices.Length > 0)
                {
                    foreach (var item in audioOutputDevices)
                    {
                        cbAudioOutput.Items.Add(item.DisplayName);
                    }

                    cbAudioOutput.SelectedIndex = 0;
                }

                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";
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

        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                edLog.Text = edLog.Text + e.Message + Environment.NewLine;
            }));
        }

        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                _timer.Stop();
                tbTimeline.Value = 0;
                lbTime.Text = "00:00:00 / " + _duration.ToString("hh\\:mm\\:ss");
            }));
        }

        private async Task CreateEngineAsync()
        {
            var uncPath = edFilename.Text;
            var username = edUsername.Text;
            var password = edPassword.Password;
            var domain = edDomain.Text;

            // Pre-authenticate to SMB share if credentials are provided
            if (!string.IsNullOrEmpty(username))
            {
                _smbConnected = SambaHelper.ConnectToShare(uncPath, username, password, domain);
                if (_smbConnected)
                {
                    _smbSharePath = uncPath;
                }
                else
                {
                    edLog.Text += "Failed to authenticate to SMB share. Check credentials." + Environment.NewLine;
                    return;
                }
            }

            var audioDevices = await DeviceEnumerator.Shared.AudioOutputsAsync(AudioOutputDeviceAPI.DirectSound);
            var selectedAudioDevice = audioDevices.FirstOrDefault(device => device.DisplayName == cbAudioOutput.Text);

            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += Pipeline_OnError;
            _pipeline.OnStop += Pipeline_OnStop;
            _pipeline.Debug_Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

            var settings = await UniversalSourceSettings.CreateAsync(new Uri(uncPath));
            settings.SambaUsername = username;
            settings.SambaPassword = password;
            settings.SambaDomain = domain;

            _fileSource = new UniversalSourceBlock(settings);

            _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1);
            _pipeline.Connect(_fileSource.VideoOutput, _videoRenderer.Input);

            // No audio output device: play the video only; the V2 source parks the unconnected audio pad.
            _audioRenderer = selectedAudioDevice != null ? new AudioRendererBlock(selectedAudioDevice) : null;
            if (_audioRenderer != null)
            {
                _pipeline.Connect(_fileSource.AudioOutput, _audioRenderer.Input);
            }
        }

        private async void _timer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            try
            {
                _timerFlag = true;

                var position = await _pipeline.Position_GetAsync();
                var duration = await _pipeline.DurationAsync();

                Dispatcher.Invoke((Action)(() =>
                {
                    // Playback has stopped: keep the reset label.
                    if (!_timer.Enabled)
                    {
                        return;
                    }

                    // At the end of the file the pipeline may already report 0: keep the last real duration.
                    if (duration > TimeSpan.Zero)
                    {
                        _duration = duration;
                    }

                    tbTimeline.Maximum = (int)duration.TotalSeconds;

                    lbTime.Text = position.ToString("hh\\:mm\\:ss") + " / " + duration.ToString("hh\\:mm\\:ss");

                    if (tbTimeline.Maximum >= position.TotalSeconds)
                    {
                        tbTimeline.Value = (int)position.TotalSeconds;
                    }
                }));

                _timerFlag = false;
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        private async Task StopEngineAsync()
        {
            if (_pipeline != null)
            {
                _pipeline.OnError -= Pipeline_OnError;
                _pipeline.OnStop -= Pipeline_OnStop;
                await _pipeline.StopAsync(true);
                await _pipeline.DisposeAsync();
                _pipeline = null;
            }

            if (_smbConnected)
            {
                try
                {
                    SambaHelper.DisconnectFromShare(_smbSharePath);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                }

                _smbConnected = false;
            }
        }

        private void DestroyEngine()
        {
            if (_pipeline != null)
            {
                _pipeline.OnError -= Pipeline_OnError;
                _pipeline.OnStop -= Pipeline_OnStop;
                _pipeline.Stop(true);
                _pipeline.Dispose();
                _pipeline = null;
            }

            if (_smbConnected)
            {
                try
                {
                    SambaHelper.DisconnectFromShare(_smbSharePath);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                }

                _smbConnected = false;
            }
        }

        private async void tbTimeline_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            try
            {
                if (!_timerFlag && _pipeline != null)
                {
                    await _pipeline.Position_SetAsync(TimeSpan.FromSeconds(tbTimeline.Value));
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(edFilename.Text))
                {
                    MessageBox.Show("Please select a file or enter a UNC path.");
                    return;
                }

                edLog.Clear();

                await CreateEngineAsync();

                if (_pipeline == null)
                {
                    return;
                }

                _pipeline.Debug_Mode = cbDebugMode.IsChecked == true;

                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipeline.StartAsync())
                {
                    edLog.Text += "Failed to start the pipeline." + Environment.NewLine;
                    try { await _pipeline.StopAsync(); _pipeline.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    await StopEngineAsync();
                    return;
                }

                _duration = TimeSpan.Zero;
                _timer.Start();
            }
            catch (Exception ex)
            {
                edLog.Text += ex.Message + Environment.NewLine;
                Debug.WriteLine(ex);
            }
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _timer.Stop();

                if (_pipeline != null)
                {
                    await StopEngineAsync();
                }

                tbTimeline.Value = 0;
                lbTime.Text = "00:00:00 / " + _duration.ToString("hh\\:mm\\:ss");
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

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

        private async void btResume_Click(object sender, RoutedEventArgs e)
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

        private void tbVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_audioRenderer != null)
            {
                _audioRenderer.Volume = tbVolume.Value / 100.0;
            }
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Closed while the SDK starts: close once it is up, the Loaded handler does it.
            if (_loading)
            {
                e.Cancel = true;
                _closeAfterInit = true;
                return;
            }

            _timer?.Stop();

            DestroyEngine();

            VisioForgeX.DestroySDK();
        }
    }
}

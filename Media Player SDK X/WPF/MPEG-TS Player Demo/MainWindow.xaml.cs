using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using VisioForge.Core;
using VisioForge.Core.MediaInfo;
using VisioForge.Core.MediaPlayerX;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.AudioRenderers;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;

namespace MPEG_TS_Player_Demo
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private bool _closeAfterInit;

        // The teardown is running: the first close is cancelled and re-issued when it ends.
        private bool _closing;

        // The teardown is done and the window closes for real: let that close through.
        private bool _readyToClose;

        // Window_Loaded is still starting the SDK: the init and the device enumeration after it.
        private bool _loading;

        /// <summary>
        /// The timer for UI updates.
        /// </summary>
        private System.Timers.Timer _timer;

        /// <summary>
        /// Flag to prevent re-entrant timer calls.
        /// </summary>
        private volatile bool _timerFlag;

        /// <summary>
        /// The duration of the current file, shown in the time label after playback stops.
        /// </summary>
        private TimeSpan _duration;

        /// <summary>
        /// The media player instance.
        /// </summary>
        private MediaPlayerCoreX _player;

        /// <summary>
        /// Flag to indicate if the window is closing.
        /// </summary>
        private volatile bool _isClosing;

        /// <summary>
        /// Initializes a new instance of the <see cref="MainWindow"/> class.
        /// </summary>
        public MainWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Window loaded.
        /// </summary>
        private async void Window_Loaded(object sender, RoutedEventArgs e)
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

                _timer = new System.Timers.Timer(500);
                _timer.Elapsed += _timer_Elapsed;

                Title += $" (SDK v{MediaPlayerCoreX.SDK_Version})";

                await VisioForgeX.InitSDKAsync();

                CreateEngine();

                foreach (var device in await _player.Audio_OutputDevicesAsync(AudioOutputDeviceAPI.DirectSound))
                {
                    cbAudioOutput.Items.Add(device.Name);
                }

                if (cbAudioOutput.Items.Count > 0)
                {
                    cbAudioOutput.SelectedIndex = 0;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Window_Loaded error: {ex.Message}");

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
        /// Player on error.
        /// </summary>
        private void Player_OnError(object sender, ErrorsEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                edLog.Text = edLog.Text + e.Message + Environment.NewLine;
            }));
        }

        /// <summary>
        /// Player on stop.
        /// </summary>
        private void Player_OnStop(object sender, StopEventArgs e)
        {
            if (_isClosing)
            {
                return;
            }

            Dispatcher.Invoke((Action)(() =>
            {
                _timer.Stop();
                tbTimeline.Value = 0;
                lbTime.Text = "00:00:00 | " + _duration.ToString("hh\\:mm\\:ss");
            }));
        }

        /// <summary>
        /// Create engine.
        /// </summary>
        private void CreateEngine()
        {
            _player = new MediaPlayerCoreX(VideoView1);
            _player.OnError += Player_OnError;
            _player.OnStop += Player_OnStop;

            _player.Debug_Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");
            _player.Debug_Mode = cbDebugMode.IsChecked == true;
        }

        /// <summary>
        /// Timer elapsed.
        /// </summary>
        private async void _timer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            try
            {
                _timerFlag = true;

                if (_player == null)
                {
                    return;
                }

                var position = await _player.Position_GetAsync();
                var duration = await _player.DurationAsync();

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

                    lbTime.Text = position.ToString("hh\\:mm\\:ss") + " | " + duration.ToString("hh\\:mm\\:ss");

                    if (tbTimeline.Maximum >= position.TotalSeconds)
                    {
                        tbTimeline.Value = (int)position.TotalSeconds;
                    }
                }));

                _timerFlag = false;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Timer error: {ex.Message}");
            }
        }

        /// <summary>
        /// Destroy engine async.
        /// </summary>
        private async Task DestroyEngineAsync()
        {
            if (_player != null)
            {
                _player.OnError -= Player_OnError;
                _player.OnStop -= Player_OnStop;
                await Task.Delay(500);
                await _player.DisposeAsync();
                _player = null;
            }
        }

        /// <summary>
        /// Handles the bt select file click event.
        /// </summary>
        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog();
            if (dialog.ShowDialog() == true)
            {
                edFilename.Text = dialog.FileName;
            }
        }

        /// <summary>
        /// Tb timeline value changed.
        /// </summary>
        private async void tbTimeline_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            try
            {
                if (!_timerFlag && _player != null)
                {
                    await _player.Position_SetAsync(TimeSpan.FromSeconds(tbTimeline.Value));
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Seek error: {ex.Message}");
            }
        }

        /// <summary>
        /// Restart playback.
        /// </summary>
        private async Task RestartPlayback()
        {
            edLog.Clear();

            if (_player != null)
            {
                await _player.StopAsync();

                await DestroyEngineAsync();
            }

            CreateEngine();

            var audioOutputDevice = (await _player.Audio_OutputDevicesAsync(AudioOutputDeviceAPI.DirectSound)).FirstOrDefault(x => x.Name == cbAudioOutput.Text);
            if (audioOutputDevice != null)
            {
                _player.Audio_OutputDevice = new AudioRendererSettings(audioOutputDevice);
            }
            else
            {
                // No audio output device: play the video only.
                _player.Audio_Play = false;
            }

            _player.OnStreamsInfoAvailable += _player_OnStreamsInfoAvailable;

            cbVideoStream.Items.Clear();
            cbAudioStream.Items.Clear();

            var source = await UniversalSourceSettings.CreateAsync(new Uri(edFilename.Text));
            //source.UseAdvancedEngine = false;
            source.MPEGTSProgramNumber = Convert.ToInt32(cbProgramStream.Text);
            await _player.OpenAsync(source);

            await _player.PlayAsync();
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!File.Exists(edFilename.Text))
                {
                    MessageBox.Show("Please select a video file.");
                    return;
                }

                cbProgramStream.Items.Clear();
                var programs = TSProgramEnumerator.EnumeratePrograms(edFilename.Text);
                if (programs.Any())
                {
                    foreach (var program in programs)
                    {
                        cbProgramStream.Items.Add(program);
                    }

                    cbProgramStream.Tag = true;
                    cbProgramStream.SelectedIndex = 0;
                    cbProgramStream.Tag = false;
                }

                await RestartPlayback();

                _duration = TimeSpan.Zero;
                _timer.Start();
            }
            catch (Exception ex)
            {
                edLog.Text += $"Start error: {ex.Message}{Environment.NewLine}";
            }
        }

        /// <summary>
        /// Handles the player on streams info available event.
        /// </summary>
        private void _player_OnStreamsInfoAvailable(object sender, EventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                var videoStreams = _player.Video_Streams;
                cbVideoStream.Items.Clear();

                for (int i = 0; i < videoStreams.Count; i++)
                {
                    cbVideoStream.Items.Add($"Video stream {i}");
                }

                if (cbVideoStream.Items.Count > 0)
                {
                    cbVideoStream.Tag = true;
                    cbVideoStream.SelectedIndex = 0;
                    cbVideoStream.Tag = false;
                }

                var audioStreams = _player.Audio_Streams;
                cbAudioStream.Items.Clear();

                for (int i = 0; i < audioStreams.Count; i++)
                {
                    cbAudioStream.Items.Add($"Audio stream {i}");
                }

                if (cbAudioStream.Items.Count > 0)
                {
                    cbAudioStream.Tag = true;
                    cbAudioStream.SelectedIndex = 0;
                    cbAudioStream.Tag = false;
                }
            }));
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _timer.Stop();

                if (_player != null)
                {
                    await _player.StopAsync();
                    await DestroyEngineAsync();
                    _player = null;
                }

                tbTimeline.Value = 0;
                lbTime.Text = "00:00:00 | " + _duration.ToString("hh\\:mm\\:ss");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Stop error: {ex.Message}");
            }
        }

        /// <summary>
        /// Handles the bt pause click event.
        /// </summary>
        private async void btPause_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_player != null)
                {
                    await _player.PauseAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Pause error: {ex.Message}");
            }
        }

        /// <summary>
        /// Handles the bt resume click event.
        /// </summary>
        private async void btResume_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_player != null)
                {
                    await _player.ResumeAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Resume error: {ex.Message}");
            }
        }

        /// <summary>
        /// Tb volume value changed.
        /// </summary>
        private void tbVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_player != null)
            {
                _player.Audio_OutputDevice_Volume = tbVolume.Value / 100.0;
            }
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
                _timer?.Stop();

                _isClosing = true;

                await DestroyEngineAsync();

                VisioForgeX.DestroySDK();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Window closing error: {ex.Message}");
            }
            finally
            {
                // The teardown is done: close for real.
                _readyToClose = true;
                _ = Dispatcher.BeginInvoke(new Action(Close));
            }
        }

        /// <summary>
        /// Cb video stream selection changed.
        /// </summary>
        private void cbVideoStream_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cbVideoStream.SelectedIndex != -1 && !(bool)cbVideoStream.Tag)
            {
                // MPEG-TS files play on the classic engine, which cannot switch tracks.
                if (!_player.Video_Stream_Select(_player.Video_Streams[cbVideoStream.SelectedIndex]))
                {
                    edLog.Text += $"This source cannot switch video tracks.{Environment.NewLine}";
                }
            }
        }

        /// <summary>
        /// Cb audio stream selection changed.
        /// </summary>
        private void cbAudioStream_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (cbAudioStream.SelectedIndex != -1 && !(bool)cbAudioStream.Tag)
            {
                if (!_player.Audio_Stream_Select(_player.Audio_Streams[cbAudioStream.SelectedIndex]))
                {
                    edLog.Text += $"This source cannot switch audio tracks.{Environment.NewLine}";
                }
            }
        }

        /// <summary>
        /// Cb program stream selection changed.
        /// </summary>
        private async void cbProgramStream_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            try
            {
                if (cbProgramStream.SelectedIndex == -1 || (bool)cbProgramStream.Tag)
                {
                    return;
                }

                await RestartPlayback();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Program stream change error: {ex.Message}");
            }
        }
    }
}

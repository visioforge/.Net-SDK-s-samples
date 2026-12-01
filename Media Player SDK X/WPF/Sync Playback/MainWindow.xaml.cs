using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using VisioForge.Core;
using VisioForge.Core.MediaPlayerX;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.AudioRenderers;
using VisioForge.Core.Types.X.Output;

namespace SyncPlayback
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
        /// The media player instance 1.
        /// </summary>
        private MediaPlayerCoreX _player1;

        /// <summary>
        /// The media player instance 2.
        /// </summary>
        private MediaPlayerCoreX _player2;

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
                // Start, Pause and Stop must not fire while _player1 is still null.
                this.IsEnabled = false;

                // Initialize the SDK
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                _timer = new System.Timers.Timer(500);
                _timer.Elapsed += _timer_Elapsed;

                Title += $" (SDK v{VisioForge.Core.MediaPlayerX.MediaPlayerCoreX.SDK_Version})";

                CreateEngines();

                var audioOutputs = await _player1.Audio_OutputDevicesAsync();
                foreach (var device in audioOutputs)
                {
                    cbAudioOutput.Items.Add(device);
                }

                if (cbAudioOutput.Items.Count > 0)
                {
                    cbAudioOutput.SelectedIndex = 0;
                }

                this.IsEnabled = true;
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
        /// Player 1 on stop.
        /// </summary>
        private void Player1_OnStop(object sender, StopEventArgs e)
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
        /// Create engines.
        /// </summary>
        private void CreateEngines()
        {
            _player1 = new MediaPlayerCoreX(VideoView1);
            _player1.OnError += Player_OnError;
            _player1.OnStop += Player1_OnStop;

            _player1.Debug_Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");
            _player1.Debug_Mode = cbDebugMode.IsChecked == true;

            _player2 = new MediaPlayerCoreX(VideoView2);
            _player2.OnError += Player_OnError;

            _player2.Debug_Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");
            _player2.Debug_Mode = cbDebugMode.IsChecked == true;

        }

        /// <summary>
        /// Timer elapsed.
        /// </summary>
        private async void _timer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            try
            {
                _timerFlag = true;

                if (_player1 == null)
                {
                    return;
                }

                var position = await _player1.Position_GetAsync();
                var duration = await _player1.DurationAsync();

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
            if (_player1 != null)
            {
                _player1.OnError -= Player_OnError;
                _player1.OnStop -= Player1_OnStop;
                await Task.Delay(500);
                await _player1.DisposeAsync();
                _player1 = null;
            }

            if (_player2 != null)
            {
                _player2.OnError -= Player_OnError;
                await Task.Delay(500);
                await _player2.DisposeAsync();
                _player2 = null;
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
                edFilename1.Text = dialog.FileName;
            }
        }

        /// <summary>
        /// Handles the bt select file 2 click event.
        /// </summary>
        private void btSelectFile2_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog();
            if (dialog.ShowDialog() == true)
            {
                edFilename2.Text = dialog.FileName;
            }
        }

        /// <summary>
        /// Tb timeline value changed.
        /// </summary>
        private async void tbTimeline_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            try
            {
                if (!_timerFlag && _player1 != null)
                {
                    await _player1.Position_SetAsync(TimeSpan.FromSeconds(tbTimeline.Value));
                }

                if (!_timerFlag && _player2 != null)
                {
                    await _player2.Position_SetAsync(TimeSpan.FromSeconds(tbTimeline.Value));
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Seek error: {ex.Message}");
            }
        }

        /// <summary>
        /// A source is set when it is an existing file or a URL the SDK source accepts.
        /// </summary>
        private static bool IsSource(string source)
        {
            return !string.IsNullOrWhiteSpace(source) && (source.Contains("://") || File.Exists(source));
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!IsSource(edFilename1.Text) || !IsSource(edFilename2.Text))
                {
                    MessageBox.Show("Please select both files or enter URLs.");
                    return;
                }

                edLog.Clear();

                await DestroyEngineAsync();

                CreateEngines();

                var audioOutputs = await _player1.Audio_OutputDevicesAsync();

                // Configure player 1
                var audioOutputDevice = audioOutputs.FirstOrDefault(x => x.DisplayName == cbAudioOutput.Text);
                if (audioOutputDevice != null)
                {
                    _player1.Audio_OutputDevice = new AudioRendererSettings(audioOutputDevice);
                }
                else
                {
                    // No audio output device: play the video only.
                    _player1.Audio_Play = false;
                    _player2.Audio_Play = false;
                }

                await _player1.OpenAsync(edFilename1.Text);

                // Configure player 2
                if (audioOutputDevice != null)
                {
                    _player2.Audio_OutputDevice = new AudioRendererSettings(audioOutputDevice);
                }

                await _player2.OpenAsync(edFilename2.Text);

                // Preload players
                await _player1.PlayAsync(onlyPreload: true);
                await _player2.PlayAsync(onlyPreload: true);

                await Task.Delay(500);

                // Start players
                await _player1.ResumeAsync();
                await _player2.ResumeAsync();

                // Start timer
                _duration = TimeSpan.Zero;
                _timer.Start();
            }
            catch (Exception ex)
            {
                edLog.Text += $"Start error: {ex.Message}{Environment.NewLine}";
            }
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _timer.Stop();

                // Stop both players first
                if (_player1 != null)
                {
                    await _player1.StopAsync();
                }

                if (_player2 != null)
                {
                    await _player2.StopAsync();
                }

                // DestroyEngineAsync disposes both players, so only call it once
                await DestroyEngineAsync();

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
                if (_player1 != null)
                {
                    await _player1.PauseAsync();
                }

                if (_player2 != null)
                {
                    await _player2.PauseAsync();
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
                if (_player1 != null)
                {
                    await _player1.ResumeAsync();
                }

                if (_player2 != null)
                {
                    await _player2.ResumeAsync();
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
            if (_player1 != null)
            {
                _player1.Audio_OutputDevice_Volume = tbVolume.Value / 100.0;
            }

            if (_player2 != null)
            {
                _player2.Audio_OutputDevice_Volume = tbVolume.Value / 100.0;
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
    }
}

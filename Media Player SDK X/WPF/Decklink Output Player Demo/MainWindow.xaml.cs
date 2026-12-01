using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using VisioForge.Core;
using VisioForge.Core.Helpers;
using VisioForge.Core.MediaBlocks.Decklink;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.MediaPlayerX;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.AudioRenderers;
using VisioForge.Core.Types.X.Decklink;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;

namespace Decklink_Player_Demo_X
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

                CreateEngine();

                // audio outputs
                foreach (var device in await _player.Audio_OutputDevicesAsync(AudioOutputDeviceAPI.DirectSound))
                {
                    cbAudioOutput.Items.Add(device.Name);
                }

                if (cbAudioOutput.Items.Count > 0)
                {
                    cbAudioOutput.SelectedIndex = 0;
                }

                // Decklink outputs
                foreach (var device in await DeviceEnumerator.Shared.DecklinkVideoSinksAsync())
                {
                    cbDecklinkVideoOutput.Items.Add(device.Name);
                }

                if (cbDecklinkVideoOutput.Items.Count > 0)
                {
                    cbDecklinkVideoOutput.SelectedIndex = 0;
                }

                foreach (var device in await DeviceEnumerator.Shared.DecklinkAudioSinksAsync())
                {
                    cbDecklinkAudioOutput.Items.Add(device.Name);
                }

                if (cbDecklinkAudioOutput.Items.Count > 0)
                {
                    cbDecklinkAudioOutput.SelectedIndex = 0;
                }

                foreach (var name in Enum.GetNames(typeof(DecklinkMode)))
                {
                    cbDecklinkVideoMode.Items.Add(name);
                }

                cbDecklinkVideoMode.SelectedIndex = 10;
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
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(edFilename.Text) || (!edFilename.Text.Contains("://") && !File.Exists(edFilename.Text)))
                {
                    MessageBox.Show("Please select a file or enter a URL.");
                    return;
                }

                edLog.Clear();

                await DestroyEngineAsync();

                CreateEngine();

                var audioOutputDevice = (await _player.Audio_OutputDevicesAsync(AudioOutputDeviceAPI.DirectSound)).FirstOrDefault(x => x.Name == cbAudioOutput.Text);
                // No audio output device: Audio_Play stays on so the DeckLink output still gets the sound.
                if (audioOutputDevice != null)
                {
                    _player.Audio_OutputDevice = new AudioRendererSettings(audioOutputDevice);
                }

                _player.Custom_Video_Outputs.Clear();
                _player.Custom_Audio_Outputs.Clear();
                if (cbDecklinkVideoOutput.Items.Count > 0)
                {
                    var device = (await DeviceEnumerator.Shared.DecklinkVideoSinksAsync()).First(x => x.Name == cbDecklinkVideoOutput.Text);
                    var mode = (DecklinkMode)Enum.Parse(typeof(DecklinkMode), cbDecklinkVideoMode.Text);
                    var videoSettings = new DecklinkVideoSinkSettings(device, mode);

                    if (cbDecklinkVideoOutputResize.IsChecked == true)
                    {
                        DecklinkHelper.GetVideoInfoFromMode(videoSettings.Mode, out var width, out var height, out var framerate);
                        videoSettings.CustomVideoSize = new ResizeVideoEffect(width, height);
                        videoSettings.CustomFrameRate = framerate;
                    }

                    var videoOutput = new DecklinkVideoSinkBlock(videoSettings);
                    _player.Custom_Video_Outputs.Add(videoOutput);
                }

                await _player.OpenAsync(await UniversalSourceSettings.CreateAsync(new Uri(edFilename.Text)));

                await _player.PlayAsync();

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

                if (_player != null)
                {
                    await _player.StopAsync();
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
    }
}

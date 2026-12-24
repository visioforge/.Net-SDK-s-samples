using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Sources;

namespace MediaBlocks_Playlist_Demo_WPF
{
    /// <summary>
    /// Plays a list of files without a gap between them. The list can be edited while it plays.
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };

        // Window_Loaded is still starting the SDK.
        private bool _loading;

        private bool _closeAfterInit;

        // The timer, not the user, moves the slider.
        private bool _updatingPosition;

        private MediaBlocksPipeline _pipeline;

        private PlaylistSourceBlock _playlist;

        public MainWindow()
        {
            InitializeComponent();

            _timer.Tick += Timer_Tick;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _loading = true;
            try
            {
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");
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

        private void UpdateUI(bool running)
        {
            btStart.IsEnabled = !running;
            btStop.IsEnabled = running;
            btPrevious.IsEnabled = running;
            btNext.IsEnabled = running;
            slPosition.IsEnabled = running;
            _timer.IsEnabled = running;

            if (!running)
            {
                ShowPosition(TimeSpan.Zero, TimeSpan.Zero);
            }
        }

        private void AddToLog(string text)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                edLog.AppendText(text + Environment.NewLine);
                edLog.ScrollToEnd();
            }));
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            if (lbItems.Items.Count == 0)
            {
                MessageBox.Show(this, "Add files to the playlist.");
                return;
            }

            UpdateUI(true);
            btStop.IsEnabled = false;
            edLog.Clear();
            await StopEngineAsync();

            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += Pipeline_OnError;
            _pipeline.OnStop += Pipeline_OnStop;

            // The first item sets the output format; the others are fitted to it.
            _playlist = new PlaylistSourceBlock(new PlaylistSourceSettings
            {
                Items = lbItems.Items.Cast<PlaylistItem>().ToList(),
                Loop = cbLoop.IsChecked == true,
            });
            _playlist.OnItemStarted += (s, args) => AddToLog($"Playing: {args.Item.Name}");
            _playlist.OnItemError += (s, args) => AddToLog($"Skipped: {args.Item.Name}. {args.Message}");
            _playlist.OnPlaylistCompleted += (s, args) => AddToLog("The playlist has ended.");

            _pipeline.Connect(_playlist.VideoOutput, new VideoRendererBlock(_pipeline, VideoView1).Input);
            _pipeline.Connect(_playlist.AudioOutput, new AudioRendererBlock().Input);

            btStop.IsEnabled = true;
            if (!await _pipeline.StartAsync())
            {
                AddToLog("The pipeline did not start.");
                await StopEngineAsync();
                UpdateUI(false);
            }
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await StopEngineAsync();
            UpdateUI(false);
        }

        // Each of these returns once the new item is ready; the current one plays until then.
        private async void btPrevious_Click(object sender, RoutedEventArgs e)
        {
            if (_playlist != null)
            {
                await _playlist.PreviousAsync();
            }
        }

        private async void btNext_Click(object sender, RoutedEventArgs e)
        {
            if (_playlist != null)
            {
                await _playlist.NextAsync();
            }
        }

        private async void lbItems_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (_playlist != null && lbItems.SelectedIndex >= 0)
            {
                await _playlist.GoToAsync(lbItems.SelectedIndex);
            }
        }

        private async void slPosition_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_updatingPosition && _playlist != null)
            {
                await _playlist.SeekAsync(TimeSpan.FromSeconds(e.NewValue));
            }
        }

        private void cbLoop_Click(object sender, RoutedEventArgs e)
        {
            if (_playlist != null)
            {
                _playlist.Loop = cbLoop.IsChecked == true;
            }
        }

        private void btAdd_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Multiselect = true, Filter = "Media files|*.mp4;*.mov;*.mkv;*.avi;*.ts;*.webm;*.mp3;*.m4a;*.wav|All files|*.*" };
            if (dlg.ShowDialog() == true)
            {
                foreach (var file in dlg.FileNames)
                {
                    var item = new PlaylistItem(file) { Name = Path.GetFileName(file) };
                    lbItems.Items.Add(item);
                    _playlist?.Add(item);
                }
            }
        }

        private void btRemove_Click(object sender, RoutedEventArgs e)
        {
            var index = lbItems.SelectedIndex;
            if (index >= 0)
            {
                lbItems.Items.RemoveAt(index);
                _playlist?.RemoveAt(index);
            }
        }

        private void btUp_Click(object sender, RoutedEventArgs e) => MoveSelected(-1);

        private void btDown_Click(object sender, RoutedEventArgs e) => MoveSelected(1);

        private void MoveSelected(int step)
        {
            var from = lbItems.SelectedIndex;
            var to = from + step;
            if (from < 0 || to < 0 || to >= lbItems.Items.Count)
            {
                return;
            }

            var item = lbItems.Items[from];
            lbItems.Items.RemoveAt(from);
            lbItems.Items.Insert(to, item);
            lbItems.SelectedIndex = to;
            _playlist?.Move(from, to);
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            if (_playlist != null && !slPosition.IsMouseCaptureWithin)
            {
                ShowPosition(_playlist.ItemPosition, _playlist.ItemDuration);
            }
        }

        private void ShowPosition(TimeSpan position, TimeSpan duration)
        {
            _updatingPosition = true;
            slPosition.Maximum = duration.TotalSeconds;
            slPosition.Value = position.TotalSeconds;
            _updatingPosition = false;
            lbPosition.Text = $"{position:hh\\:mm\\:ss} / {duration:hh\\:mm\\:ss}";
        }

        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            AddToLog($"Error: {e.Message}");
        }

        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(async () =>
            {
                await StopEngineAsync();
                UpdateUI(false);
            }));
        }

        private async Task StopEngineAsync()
        {
            if (_pipeline != null)
            {
                // Kept until it is gone: a window closed meanwhile has to wait for it.
                var pipeline = _pipeline;
                _playlist = null;

                pipeline.OnError -= Pipeline_OnError;
                pipeline.OnStop -= Pipeline_OnStop;
                await pipeline.StopAsync();
                await pipeline.DisposeAsync();
                if (_pipeline == pipeline)
                {
                    _pipeline = null;
                }
            }
        }

        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Closed while the SDK starts: close once it is up, the Loaded handler does it.
            if (_loading)
            {
                e.Cancel = true;
                _closeAfterInit = true;
                return;
            }

            if (_pipeline != null)
            {
                e.Cancel = true;
                await StopEngineAsync();
                _ = Dispatcher.BeginInvoke(new Action(Close));
                return;
            }

            _timer.Stop();
            VisioForgeX.DestroySDK();
        }
    }
}

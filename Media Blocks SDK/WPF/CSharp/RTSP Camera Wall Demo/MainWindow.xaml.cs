using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VisioForge.Core;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.UI.WPF;

namespace RTSP_Camera_Wall_Demo
{
    /// <summary>
    /// A 4x4 RTSP camera wall: one pipeline per camera, all started together.
    /// </summary>
    public partial class MainWindow : Window
    {
        private const int GridSize = 4;

        private readonly RTSPPlayEngine[] _engines = new RTSPPlayEngine[GridSize * GridSize];

        private readonly VideoView[] _views = new VideoView[GridSize * GridSize];

        private readonly TextBlock[] _status = new TextBlock[GridSize * GridSize];

        // A close that arrived while the window was busy; EndBusy carries it out.
        private bool _closePending;

        public MainWindow()
        {
            InitializeComponent();

            for (int i = 0; i < _views.Length; i++)
            {
                _views[i] = new VideoView { Background = Brushes.Black };
                _status[i] = new TextBlock { Foreground = Brushes.White, Margin = new Thickness(4, 2, 4, 2) };

                var tile = new DockPanel { Margin = new Thickness(1) };
                DockPanel.SetDock(_status[i], Dock.Bottom);
                tile.Children.Add(_status[i]);
                tile.Children.Add(_views[i]);
                wall.Children.Add(tile);

                SetStatus(i, "Idle");
            }
        }

        private void SetStatus(int idx, string text)
        {
            _status[idx].Text = $"CAM {idx + 1:00}: {text}";
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            IsEnabled = false;
            await VisioForgeX.InitSDKAsync();
            EndBusy();
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            // Disabled until the start or stop ends; a close meanwhile is carried out by EndBusy.
            IsEnabled = false;

            await DestroyAllAsync();

            var urls = edURLs.Text
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(u => u.Trim())
                .Where(u => u.Length > 0)
                .Take(_engines.Length)
                .ToArray();
            var login = edUserName.Text;
            var password = edPassword.Password;

            for (int i = 0; i < _engines.Length; i++)
            {
                SetStatus(i, i < urls.Length ? "Connecting" : "Idle");
            }

            // 1. Build sources and engines in parallel. A camera that fails here shows its error and is left out.
            var createTasks = new Task[urls.Length];
            for (int i = 0; i < urls.Length; i++)
            {
                int idx = i;
                createTasks[i] = Task.Run(async () =>
                {
                    try
                    {
                        var settings = await RTSPSourceSettings.CreateAsync(new Uri(urls[idx]), login, password, audioEnabled: false);

                        settings.LowLatencyMode = true;          // minimise jitter buffer
                        settings.UseGPUDecoder = true;           // offload H.264 to GPU

                        var engine = new RTSPPlayEngine(settings, _views[idx]);
                        engine.OnError += (s, err) => Dispatcher.Invoke(() => SetStatus(idx, "Error: " + err.Message));
                        _engines[idx] = engine;
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.Invoke(() => SetStatus(idx, "Error: " + ex.Message));
                    }
                });
            }

            await Task.WhenAll(createTasks);

            // 2. Preload every pipeline. The awaited result is true once that pipeline has reached Paused;
            // a false one has already reported its reason through OnError.
            var built = Enumerable.Range(0, urls.Length).Where(i => _engines[i] != null).ToArray();
            var preloaded = await Task.WhenAll(built.Select(i => _engines[i].PreloadAsync()));

            // 3. Resume all preloaded pipelines back to back, so the wall starts together.
            // A false resume leaves the tile as it is: OnError has the reason.
            for (int k = 0; k < built.Length; k++)
            {
                if (preloaded[k] && await _engines[built[k]].ResumeAsync())
                {
                    SetStatus(built[k], "Playing");
                }
            }

            EndBusy();
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            // Disabled until the start or stop ends; a close meanwhile is carried out by EndBusy.
            IsEnabled = false;

            await DestroyAllAsync();

            EndBusy();
        }

        private void EndBusy()
        {
            IsEnabled = true;
            if (_closePending)
            {
                Close();
            }
        }

        private async Task DestroyAllAsync()
        {
            for (int i = 0; i < _engines.Length; i++)
            {
                if (_engines[i] != null)
                {
                    await _engines[i].DisposeAsync();
                    _engines[i] = null;
                    SetStatus(i, "Stopped");
                }
            }
        }

        private async void Window_Closing(object sender, CancelEventArgs e)
        {
            // Hold the window until the pipelines and the SDK are torn down, then close for real.
            e.Cancel = true;
            if (!IsEnabled)
            {
                _closePending = true; // the SDK, a start, a stop or the teardown is still running
                return;
            }

            IsEnabled = false;
            await DestroyAllAsync();
            VisioForgeX.DestroySDK();

            // Posted: the teardown can finish before this close has returned, and WPF refuses Close() inside Closing.
            Closing -= Window_Closing;
            _ = Dispatcher.BeginInvoke(new Action(Close));
        }
    }
}

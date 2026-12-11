using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using SkiaSharp;
using VisioForge.Core;
using VisioForge.Core.LiveVideoCompositorV2;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;
using Rect = VisioForge.Core.Types.Rect;
using Size = VisioForge.Core.Types.Size;

namespace Chroma_Key_Demo
{
    public partial class MainWindow : Window
    {
        private const int OutputWidth = 1920;
        private const int OutputHeight = 1080;

        private static readonly Rect FullFrame = new Rect(0, 0, OutputWidth, OutputHeight);

        private LiveVideoCompositor _compositor;

        // The green screen clip, keyed on top of the background.
        private LVCVideoInput _keyed;

        private bool _closing;

        private Task _starting;

        public MainWindow()
        {
            InitializeComponent();
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            IsEnabled = false;
            await VisioForgeX.InitSDKAsync();
            IsEnabled = true;

            Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

            cbMixer.ItemsSource = Enum.GetValues(typeof(LVCMixerType));
            cbMixer.SelectedItem = new LiveVideoCompositorSettings(OutputWidth, OutputHeight, VideoFrameRate.FPS_25).MixerType;

            cbColor.ItemsSource = Enum.GetValues(typeof(ChromaKeyColor));
            cbColor.SelectedItem = ChromaKeyColor.Green;

            SetRunning(false);
        }

        private void btBrowseBackground_Click(object sender, RoutedEventArgs e)
        {
            BrowseVideo(edBackgroundFile);
            rbBackgroundFile.IsChecked = true;
        }

        private void btBrowseKeyed_Click(object sender, RoutedEventArgs e)
        {
            BrowseVideo(edKeyedFile);
        }

        private void BrowseVideo(System.Windows.Controls.TextBox target)
        {
            var dlg = new OpenFileDialog { Filter = "Video files|*.mp4;*.mov;*.mkv;*.avi;*.ts;*.webm|All files|*.*" };
            if (dlg.ShowDialog(this) == true)
            {
                target.Text = dlg.FileName;
            }
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            btStart.IsEnabled = false;

            // Kept so that closing the window waits for the start in flight.
            _starting = StartAsync();
            await _starting;
        }

        private async Task StartAsync()
        {
            var settings = new LiveVideoCompositorSettings(OutputWidth, OutputHeight, VideoFrameRate.FPS_25)
            {
                MixerType = (LVCMixerType)cbMixer.SelectedItem,
                AudioEnabled = false
            };

            _compositor = new LiveVideoCompositor(settings);
            _compositor.OnError += Compositor_OnError;

            await _compositor.Output_AddAsync(new LVCVideoViewOutput("Preview", _compositor, VideoView1, autostart: true));

            // The background: the screen or a looping video file, full frame, at the bottom.
            var background = rbScreen.IsChecked == true ? CreateScreenInput() : await CreateFileInputAsync("Background", edBackgroundFile.Text);
            if (background == null || !await _compositor.Input_AddAsync(background))
            {
                Log("The background was not added.");
                background?.Dispose();
                await StopAsync();
                return;
            }

            if (!await _compositor.StartAsync())
            {
                Log("The compositor did not start.");
                await StopAsync();
                return;
            }

            SetRunning(true);
        }

        private LVCVideoInput CreateScreenInput()
        {
            var settings = new ScreenCaptureD3D11SourceSettings
            {
                Rectangle = FullFrame,
                FrameRate = VideoFrameRate.FPS_25,
                CaptureCursor = false
            };

            var info = new VideoFrameInfoX(settings.Rectangle.Width, settings.Rectangle.Height, settings.FrameRate);
            return new LVCVideoInput("Screen", _compositor, new ScreenSourceBlock(settings), info, FullFrame, autostart: true)
            {
                ZOrder = 0
            };
        }

        private async Task<LVCVideoInput> CreateFileInputAsync(string name, string file)
        {
            if (!File.Exists(file))
            {
                Log($"{name}: select a video file.");
                return null;
            }

            UniversalSourceSettings source;
            try
            {
                source = await UniversalSourceSettings.CreateAsync(file, renderAudio: false);
            }
            catch (IOException ex)
            {
                Log(ex.Message);
                return null;
            }

            var info = source.GetInfo()?.GetVideoInfo();
            if (info == null)
            {
                Log($"{name}: the file has no video stream.");
                return null;
            }

            var input = new LVCVideoInput(name, _compositor, new UniversalSourceBlock(source), info, FullFrame, autostart: true);

            // Restart from the beginning at the end of the file.
            input.Pipeline.Loop = true;
            return input;
        }

        // Adds the green screen clip on top of the running background. ChromaKey is set before the add:
        // the compositor keys the input from its first frame.
        private async void btAddKeyed_Click(object sender, RoutedEventArgs e)
        {
            IsEnabled = false;

            var input = await CreateFileInputAsync("Green screen", edKeyedFile.Text);
            if (input != null)
            {
                input.ZOrder = 1;
                input.ChromaKey = CreateKeySettings(input.Info);

                if (await _compositor.Input_AddAsync(input))
                {
                    _keyed = input;
                    ApplyKey();
                }
                else
                {
                    Log("The green screen clip was not added.");
                    input.Dispose();
                }
            }

            IsEnabled = true;
            SetRunning(true);
        }

        private async void btRemoveKeyed_Click(object sender, RoutedEventArgs e)
        {
            IsEnabled = false;
            await _compositor.Input_RemoveAsync(_keyed.ID);
            _keyed = null;
            IsEnabled = true;
            SetRunning(true);
        }

        private ChromaKeySettingsX CreateKeySettings(VideoFrameInfoX info)
        {
            var settings = new ChromaKeySettingsX(new Size(info.Width, info.Height), (ChromaKeyColor)cbColor.SelectedItem,
                sensitivity: slSensitivity.Value, noiseLevel: slNoise.Value);

            if (SKColor.TryParse(edCustomColor.Text, out var custom))
            {
                settings.CustomColor = custom;
            }

            return settings;
        }

        // Every key control lands here. The key of a running input is tuned through its mixer stream:
        // get it, change it, push it back.
        private void Key_Changed(object sender, RoutedEventArgs e)
        {
            if (lbSensitivity == null || lbNoise == null)
            {
                // Still loading the window.
                return;
            }

            lbSensitivity.Text = $"Tolerance: {slSensitivity.Value:0}°";
            lbNoise.Text = $"Noise level: {slNoise.Value:0}";
            ApplyKey();
        }

        private void ApplyKey()
        {
            if (_compositor == null || _keyed == null)
            {
                return;
            }

            if (_compositor.Input_VideoStream_Get(_keyed) is VideoMixerStreamChromaKey stream)
            {
                stream.UpdateChromaKeySettings(CreateKeySettings(_keyed.Info));
                stream.ChromaKeyEnabled = cbKeyEnabled.IsChecked == true;
                _compositor.Input_VideoStream_Update(stream);
            }
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await StopAsync();
        }

        private async Task StopAsync()
        {
            // Nothing can be clicked while the compositor stops.
            IsEnabled = false;

            if (_compositor != null)
            {
                await _compositor.StopAsync();
                _compositor.OnError -= Compositor_OnError;
                await _compositor.DisposeAsync();
                _compositor = null;
            }

            _keyed = null;

            SetRunning(false);
            IsEnabled = !_closing;
        }

        private void Compositor_OnError(object sender, ErrorsEventArgs e)
        {
            Log(e.Message);
        }

        private void SetRunning(bool running)
        {
            btStart.IsEnabled = !running;
            btStop.IsEnabled = running;
            btBrowseBackground.IsEnabled = !running;
            rbScreen.IsEnabled = rbBackgroundFile.IsEnabled = !running;
            cbMixer.IsEnabled = !running;

            btAddKeyed.IsEnabled = running && _keyed == null;
            btRemoveKeyed.IsEnabled = running && _keyed != null;
        }

        private void Log(string message)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                edLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
                edLog.ScrollToEnd();
            }));
        }

        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_closing)
            {
                return;
            }

            // Stop and dispose everything before the window goes away, then close again.
            e.Cancel = true;
            _closing = true;
            IsEnabled = false;

            if (_starting != null)
            {
                await _starting;
            }

            await StopAsync();
            VisioForgeX.DestroySDK();

            _ = Dispatcher.BeginInvoke((Action)Close);
        }
    }
}

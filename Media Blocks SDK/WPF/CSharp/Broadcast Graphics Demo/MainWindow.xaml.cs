using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using SkiaSharp;
using VisioForge.Core;
using VisioForge.Core.LiveVideoCompositorV2;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.AudioEncoders;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;
using VisioForge.Core.Types.X.VideoEncoders;
using Rect = VisioForge.Core.Types.Rect;

namespace Broadcast_Graphics_Demo
{
    public partial class MainWindow : Window
    {
        private const int OutputWidth = 1920;
        private const int OutputHeight = 1080;

        private static readonly string AssetsFolder = Path.Combine(AppContext.BaseDirectory, "Assets");

        private LiveVideoCompositor _compositor;
        private LVCVideoAudioOutput _mp4;

        // Graphics. Coordinates are in the 1920x1080 program.
        private OverlayManagerRectangle _lowerThirdBar;
        private OverlayManagerText _lowerThirdName;
        private OverlayManagerText _lowerThirdTitle;
        private OverlayManagerScrollingText _ticker;
        private OverlayManagerImage _logo;
        private OverlayManagerDateTime _clock;
        private OverlayManagerGIF _live;

        // Animations that act on the whole frame.
        private OverlayManagerZoom _zoom;
        private OverlayManagerPan _pan;
        private OverlayManagerSqueezeback _squeezeback;
        private OverlayManagerFade _fade;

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

            SetRunning(false);
        }

        private void btBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Video files|*.mp4;*.mov;*.mkv;*.avi;*.ts;*.webm|All files|*.*" };
            if (dlg.ShowDialog() == true)
            {
                edFile.Text = dlg.FileName;
            }
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            if (!File.Exists(edFile.Text))
            {
                Log("Select a video file.");
                return;
            }

            btStart.IsEnabled = false;

            // Kept so that closing the window waits for the start in flight.
            _starting = StartProgramAsync();
            await _starting;
        }

        private async Task StartProgramAsync()
        {

            var settings = new LiveVideoCompositorSettings(OutputWidth, OutputHeight, VideoFrameRate.FPS_25)
            {
                MixerType = (LVCMixerType)cbMixer.SelectedItem,
                AudioEnabled = true
            };

            _compositor = new LiveVideoCompositor(settings);
            _compositor.OnError += Compositor_OnError;

            await _compositor.Output_AddAsync(new LVCVideoViewOutput("Preview", _compositor, VideoView1, autostart: true));
            await _compositor.Output_AddAsync(new LVCAudioOutput("Speakers", _compositor, new AudioRendererBlock(), autostart: true));

            // The program: one looping video file, full frame.
            UniversalSourceSettings source;
            try
            {
                source = await UniversalSourceSettings.CreateAsync(edFile.Text);
            }
            catch (IOException ex)
            {
                Log(ex.Message);
                await StopProgramAsync();
                return;
            }

            var info = source.GetInfo();

            var input = new LVCVideoAudioInput("File", _compositor, new UniversalSourceBlock(source), info.GetVideoInfo(), info.GetAudioInfo(),
                new Rect(0, 0, OutputWidth, OutputHeight), autostart: true, live: false);
            input.Pipeline.Loop = true;
            await _compositor.Input_AddAsync(input);

            CreateLowerThird();

            if (!await _compositor.StartAsync())
            {
                Log("The compositor did not start.");
                await StopProgramAsync();
                return;
            }

            SetRunning(true);
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await StopProgramAsync();
        }

        private async Task StopProgramAsync()
        {
            // Nothing can be clicked while the program stops.
            IsEnabled = false;

            if (_compositor != null)
            {
                await _compositor.StopAsync();
                _compositor.OnError -= Compositor_OnError;
                await _compositor.DisposeAsync();
                _compositor = null;
            }

            _mp4 = null;
            _logo = null;
            _ticker = null;
            _clock = null;
            _live = null;
            _zoom = null;
            _pan = null;
            _squeezeback = null;
            _fade = null;

            SetRunning(false);
            IsEnabled = !_closing;
        }

        // The compositor's timeline. Overlay start and end times, fades and moves are set on it.
        private Task<TimeSpan> NowAsync() => _compositor.DurationAsync();

        #region Lower third

        // A background bar and two lines of text; ZIndex keeps the text above the bar.
        private void CreateLowerThird()
        {
            _lowerThirdBar = new OverlayManagerRectangle(new SKRect(80, 840, 980, 1000))
            {
                Color = new SKColor(16, 40, 90, 220),
                ZIndex = 1
            };

            _lowerThirdName = new OverlayManagerText(edName.Text, 110, 852)
            {
                Font = new FontSettings("Segoe UI", "Bold", 48),
                Color = SKColors.White,
                ZIndex = 2
            };

            _lowerThirdTitle = new OverlayManagerText(edTitle.Text, 110, 924)
            {
                Font = new FontSettings("Segoe UI", "Regular", 32),
                Color = new SKColor(140, 198, 63),
                ZIndex = 2
            };
        }

        // On air for ten seconds from now; the overlay manager hides it at EndTime on its own.
        private async void btLowerThirdShow_Click(object sender, RoutedEventArgs e)
        {
            var now = await NowAsync();
            foreach (var element in new IOverlayManagerElement[] { _lowerThirdBar, _lowerThirdName, _lowerThirdTitle })
            {
                element.StartTime = now;
                element.EndTime = now + TimeSpan.FromSeconds(10);

                // Adds the element the first time, applies the new window after that.
                _compositor.Video_Overlay_Update(element);
            }

            btLowerThirdUpdate.IsEnabled = btLowerThirdHide.IsEnabled = true;
        }

        // New text on air, the time window is kept.
        private void btLowerThirdUpdate_Click(object sender, RoutedEventArgs e)
        {
            _lowerThirdName.Text = edName.Text;
            _lowerThirdTitle.Text = edTitle.Text;
            _compositor.Video_Overlay_Update(_lowerThirdName);
            _compositor.Video_Overlay_Update(_lowerThirdTitle);
        }

        private async void btLowerThirdHide_Click(object sender, RoutedEventArgs e)
        {
            var now = await NowAsync();
            foreach (var element in new IOverlayManagerElement[] { _lowerThirdBar, _lowerThirdName, _lowerThirdTitle })
            {
                element.EndTime = now;
                _compositor.Video_Overlay_Update(element);
            }
        }

        #endregion

        #region Ticker, logo, clock, badge

        private void cbTicker_Changed(object sender, RoutedEventArgs e)
        {
            if (_compositor == null)
            {
                return;
            }

            if (cbTicker.IsChecked == true)
            {
                // A red band across the bottom; the text scrolls right to left and starts again at the end.
                _ticker = new OverlayManagerScrollingText(edTicker.Text, 0, 1020, speed: 4)
                {
                    Font = new FontSettings("Segoe UI", "Bold", 32),
                    Color = SKColors.White,
                    BackgroundTransparent = false,
                    BackgroundColor = new SKColor(204, 0, 0),
                    Width = OutputWidth,
                    Height = 60,
                    Infinite = true
                };

                _compositor.Video_Overlay_Add(_ticker);
            }
            else
            {
                _compositor.Video_Overlay_Remove(_ticker);
                _ticker = null;
            }
        }

        // The ticker renders its text once; Update() makes it render the new text.
        private void btTickerUpdate_Click(object sender, RoutedEventArgs e)
        {
            if (_ticker == null)
            {
                return;
            }

            _ticker.Text = edTicker.Text;
            _ticker.Update();
        }

        private async void cbLogo_Changed(object sender, RoutedEventArgs e)
        {
            if (_compositor == null)
            {
                return;
            }

            var now = await NowAsync();
            if (cbLogo.IsChecked == true)
            {
                if (_logo == null)
                {
                    _logo = new OverlayManagerImage(Path.Combine(AssetsFolder, "logo.png"), 1540, 40);
                    _compositor.Video_Overlay_Add(_logo);
                }

                // Fade in over one second, and stay.
                _logo.EndTime = TimeSpan.Zero;
                _logo.StartFadeIn(now, TimeSpan.FromSeconds(1));
            }
            else
            {
                // Fade out over one second; the logo is not drawn after EndTime.
                _logo.StartFadeOut(now, TimeSpan.FromSeconds(1));
                _logo.EndTime = now + TimeSpan.FromSeconds(1);
            }

            _compositor.Video_Overlay_Update(_logo);
        }

        private void cbClock_Changed(object sender, RoutedEventArgs e)
        {
            if (_compositor == null)
            {
                return;
            }

            if (cbClock.IsChecked == true)
            {
                // The wall clock, redrawn on every frame, on a dark plate so it reads over a bright picture.
                _clock = new OverlayManagerDateTime(210, 48)
                {
                    Format = "HH:mm:ss",
                    Font = new FontSettings("Segoe UI", "Bold", 36),
                    Color = SKColors.White,
                    Background = new OverlayManagerBackgroundRectangle { Color = new SKColor(0, 0, 0, 150), Margin = new Rect(10, 2, 10, 2) }
                };

                _compositor.Video_Overlay_Add(_clock);
            }
            else
            {
                _compositor.Video_Overlay_Remove(_clock);
                _clock = null;
            }
        }

        private void cbLive_Changed(object sender, RoutedEventArgs e)
        {
            if (_compositor == null)
            {
                return;
            }

            if (cbLive.IsChecked == true)
            {
                // An animated GIF plays in a loop at its own frame rate.
                _live = new OverlayManagerGIF(Path.Combine(AssetsFolder, "live.gif"), new SKPoint(40, 40));
                _compositor.Video_Overlay_Add(_live);
            }
            else
            {
                // Removing an image or GIF overlay also disposes it.
                _compositor.Video_Overlay_Remove(_live);
                _live = null;
            }
        }

        #endregion

        #region Animations

        // Zoom, pan and squeezeback transform what is drawn before them, so a ZIndex below
        // the graphics moves the picture and leaves the graphics where they are.
        private const int PictureZIndex = -1;

        private void cbZoom_Changed(object sender, RoutedEventArgs e)
        {
            if (_compositor == null)
            {
                return;
            }

            if (cbZoom.IsChecked == true)
            {
                _zoom = new OverlayManagerZoom(1.5, 1.5) { ZIndex = PictureZIndex };
                _compositor.Video_Overlay_Add(_zoom);
            }
            else
            {
                _compositor.Video_Overlay_Remove(_zoom);
                _zoom = null;
            }
        }

        private async void cbPan_Changed(object sender, RoutedEventArgs e)
        {
            if (_compositor == null)
            {
                return;
            }

            if (cbPan.IsChecked == true)
            {
                // From the full frame to its centre quarter in five seconds; the last position holds after that.
                var now = await NowAsync();
                _pan = new OverlayManagerPan(
                    0, 0, OutputWidth, OutputHeight,
                    480, 270, 960, 540,
                    now, now + TimeSpan.FromSeconds(5))
                {
                    Easing = OverlayManagerPanEasing.EaseInOut,
                    ZIndex = PictureZIndex
                };

                _compositor.Video_Overlay_Add(_pan);
            }
            else
            {
                _compositor.Video_Overlay_Remove(_pan);
                _pan = null;
            }
        }

        private async void cbSqueezeback_Changed(object sender, RoutedEventArgs e)
        {
            if (_compositor == null)
            {
                return;
            }

            if (cbSqueezeback.IsChecked == true)
            {
                // The picture shrinks into the top-left corner in one second and the backdrop shows around it.
                var now = await NowAsync();
                _squeezeback = new OverlayManagerSqueezeback(Path.Combine(AssetsFolder, "squeezeback.png"), new Rect(0, 0, OutputWidth, OutputHeight))
                {
                    VideoOnTop = true,
                    ZIndex = PictureZIndex
                };

                _squeezeback.AnimateVideo(new Rect(40, 40, 1320, 760), now, TimeSpan.FromSeconds(1), OverlayManagerPanEasing.EaseInOut);
                _compositor.Video_Overlay_Add(_squeezeback);
            }
            else
            {
                _compositor.Video_Overlay_Remove(_squeezeback);
                _squeezeback = null;
            }
        }

        private async void btFadeOut_Click(object sender, RoutedEventArgs e)
        {
            await FadeAsync(OverlayManagerFadeType.FadeOut);
        }

        private async void btFadeIn_Click(object sender, RoutedEventArgs e)
        {
            await FadeAsync(OverlayManagerFadeType.FadeIn);
        }

        // A one-second fade of the whole program, graphics included; after a fade out the frame stays black.
        private async Task FadeAsync(OverlayManagerFadeType type)
        {
            if (_fade != null)
            {
                _compositor.Video_Overlay_Remove(_fade);
            }

            var now = await NowAsync();
            _fade = new OverlayManagerFade(type, now, now + TimeSpan.FromSeconds(1)) { ZIndex = 10 };
            _compositor.Video_Overlay_Add(_fade);
        }

        #endregion

        #region Recording

        private async void btMP4_Click(object sender, RoutedEventArgs e)
        {
            IsEnabled = false;

            if (_mp4 == null)
            {
                // The graphics are part of the program, so the file carries them.
                var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), $"graphics_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");
                var output = new LVCVideoAudioOutput("MP4", _compositor,
                    new MP4OutputBlock(new MP4SinkSettings(file), new OpenH264EncoderSettings(), new AVENCAACEncoderSettings()),
                    autostart: false);

                if (await _compositor.Output_AddAsync(output, start: true))
                {
                    _mp4 = output;
                    lbMP4.Text = Path.GetFileName(file);
                    btMP4.Content = "Stop";
                }
                else
                {
                    output.Dispose();
                    Log("MP4 recording did not start.");
                }
            }
            else
            {
                // Removing the output finalizes the file.
                await _compositor.Output_RemoveAsync(_mp4.ID);
                _mp4 = null;
                lbMP4.Text = "saved";
                btMP4.Content = "Record";
            }

            IsEnabled = true;
        }

        #endregion

        private void Compositor_OnError(object sender, ErrorsEventArgs e)
        {
            Log(e.Message);
        }

        private void SetRunning(bool running)
        {
            btStart.IsEnabled = !running;
            btStop.IsEnabled = running;
            btBrowse.IsEnabled = !running;
            cbMixer.IsEnabled = !running;

            foreach (var control in new FrameworkElement[]
            {
                btMP4, btLowerThirdShow, btTickerUpdate, btFadeOut, btFadeIn,
                cbTicker, cbLogo, cbClock, cbLive, cbZoom, cbPan, cbSqueezeback
            })
            {
                control.IsEnabled = running;
            }

            // Updating or hiding a lower third that was never shown would put it on air with no time window.
            btLowerThirdUpdate.IsEnabled = btLowerThirdHide.IsEnabled = false;

            if (!running)
            {
                // The compositor is gone, so the handlers return at once.
                cbTicker.IsChecked = cbLogo.IsChecked = cbClock.IsChecked = cbLive.IsChecked = false;
                cbZoom.IsChecked = cbPan.IsChecked = cbSqueezeback.IsChecked = false;
                btMP4.Content = "Record";
                lbMP4.Text = "off";
            }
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

            await StopProgramAsync();
            VisioForgeX.DestroySDK();

            _ = Dispatcher.BeginInvoke((Action)Close);
        }
    }
}

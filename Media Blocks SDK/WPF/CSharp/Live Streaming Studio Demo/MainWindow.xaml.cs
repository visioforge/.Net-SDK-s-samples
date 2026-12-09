using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using VisioForge.Core;
using VisioForge.Core.LiveVideoCompositorV2;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.AudioEncoders;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEncoders;
using Rect = VisioForge.Core.Types.Rect;

namespace Live_Streaming_Studio_Demo
{
    public partial class MainWindow : Window
    {
        private const int OutputWidth = 1920;
        private const int OutputHeight = 1080;

        private enum Scene { PictureInPicture, FullScreen, SideBySide, Grid }

        private LiveVideoCompositor _compositor;

        // Video inputs in the order they were added; a scene places them by this order.
        private readonly List<LVCInput> _videoInputs = new List<LVCInput>();
        private Scene _scene = Scene.PictureInPicture;

        private LVCVideoAudioOutput _mp4;
        private LVCVideoAudioOutput _youTube;
        private LVCVideoAudioOutput _facebook;

        private bool _closing;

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

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            btStart.IsEnabled = false;

            var settings = new LiveVideoCompositorSettings(OutputWidth, OutputHeight, VideoFrameRate.FPS_25)
            {
                MixerType = (LVCMixerType)cbMixer.SelectedItem,
                AudioEnabled = true
            };

            _compositor = new LiveVideoCompositor(settings);
            _compositor.OnError += Compositor_OnError;
            _compositor.OnAudioVUMeter += Compositor_OnAudioVUMeter;
            _compositor.OnRenderStatistics += Compositor_OnRenderStatistics;

            // The preview and the speakers are outputs like any other; they start with the compositor.
            await _compositor.Output_AddAsync(new LVCVideoViewOutput("Preview", _compositor, VideoView1, autostart: true));
            await _compositor.Output_AddAsync(new LVCAudioOutput("Speakers", _compositor, new AudioRendererBlock(), autostart: true));

            if (!await _compositor.StartAsync())
            {
                Log("The compositor did not start.");
                await StopStudioAsync();
                return;
            }

            volumeMeterL.Start();
            volumeMeterR.Start();
            SetRunning(true);
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await StopStudioAsync();
        }

        private async Task StopStudioAsync()
        {
            // Nothing can be clicked while the studio stops.
            SetRunning(false);
            btStart.IsEnabled = false;

            if (_compositor != null)
            {
                // Stops every input and output; the MP4 file is finalized here.
                await _compositor.StopAsync();

                _compositor.OnError -= Compositor_OnError;
                _compositor.OnAudioVUMeter -= Compositor_OnAudioVUMeter;
                _compositor.OnRenderStatistics -= Compositor_OnRenderStatistics;
                await _compositor.DisposeAsync();
                _compositor = null;
            }

            _videoInputs.Clear();
            _mp4 = _youTube = _facebook = null;
            lbSources.Items.Clear();

            volumeMeterL.Stop();
            volumeMeterL.Clear();
            volumeMeterR.Stop();
            volumeMeterR.Clear();
            lbFps.Text = "-- / --";

            SetRunning(false);
        }

        #region Sources

        private static Rect FullFrame => new Rect(0, 0, OutputWidth, OutputHeight);

        private async void btAddCamera_Click(object sender, RoutedEventArgs e)
        {
            var device = (await DeviceEnumerator.Shared.VideoSourcesAsync()).FirstOrDefault();
            if (device == null)
            {
                Log("No camera found.");
                return;
            }

            // Full HD at 25 fps or more if the camera has it, else HD, else any format from 640x480.
            var format = device.GetHDOrAnyVideoFormatAndFrameRate(out var frameRate);
            if (format == null)
            {
                Log($"{device.DisplayName} has no usable video format.");
                return;
            }

            var settings = new VideoCaptureDeviceSourceSettings(device) { Format = format.ToFormat() };
            settings.Format.FrameRate = frameRate;

            var info = new VideoFrameInfoX(settings.Format.Width, settings.Format.Height, frameRate);
            var input = new LVCVideoInput($"Camera [{device.DisplayName}]", _compositor, new SystemVideoSourceBlock(settings), info, FullFrame, autostart: true);
            await AddVideoInputAsync(input);
        }

        private async void btAddScreen_Click(object sender, RoutedEventArgs e)
        {
            var parts = edScreenArea.Text.Split(',').Select(p => int.TryParse(p.Trim(), out var v) ? v : -1).ToArray();
            if (parts.Length != 4 || parts.Any(v => v < 0) || parts[2] <= parts[0] || parts[3] <= parts[1])
            {
                Log("Screen area must be left,top,right,bottom.");
                return;
            }

            // The area is in physical pixels; the capture's size is the input's frame size.
            var settings = new ScreenCaptureD3D11SourceSettings
            {
                Rectangle = new Rect(parts[0], parts[1], parts[2], parts[3]),
                FrameRate = VideoFrameRate.FPS_25,
                CaptureCursor = false
            };

            var info = new VideoFrameInfoX(settings.Rectangle.Width, settings.Rectangle.Height, settings.FrameRate);
            var input = new LVCVideoInput("Screen", _compositor, new ScreenSourceBlock(settings), info, FullFrame, autostart: true);
            await AddVideoInputAsync(input);
        }

        private async void btAddFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Video files|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.ts|All files|*.*" };
            if (dlg.ShowDialog(this) != true)
            {
                return;
            }

            UniversalSourceSettings settings;
            try
            {
                settings = await UniversalSourceSettings.CreateAsync(dlg.FileName);
            }
            catch (Exception ex)
            {
                Log($"Cannot read {Path.GetFileName(dlg.FileName)}: {ex.Message}");
                return;
            }

            var mediaInfo = settings.GetInfo();

            // live: false - the file is decoded at its own pace and synchronized to the compositor clock.
            var input = new LVCVideoAudioInput($"File [{Path.GetFileName(dlg.FileName)}]", _compositor,
                new UniversalSourceBlock(settings), mediaInfo.GetVideoInfo(), mediaInfo.GetAudioInfo(),
                FullFrame, autostart: true, live: false);

            // Restart from the beginning at the end of the file.
            input.Pipeline.Loop = true;

            if (await _compositor.Input_AddAsync(input))
            {
                // An audio-only file takes no place in the scenes.
                if (mediaInfo.GetVideoInfo() != null)
                {
                    OnVideoInputAdded(input);
                }
                else
                {
                    lbSources.Items.Add(input.Name);
                }
            }
            else
            {
                Log($"{input.Name} was not added.");
                input.Dispose();
            }
        }

        private async void btAddLogo_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp" };
            if (dlg.ShowDialog(this) != true)
            {
                return;
            }

            ImageVideoSourceSettings settings;
            try
            {
                settings = new ImageVideoSourceSettings(dlg.FileName);
            }
            catch (Exception ex)
            {
                Log($"Cannot read {Path.GetFileName(dlg.FileName)}: {ex.Message}");
                return;
            }

            var info = new VideoFrameInfoX(settings.Width, settings.Height, settings.FrameRate);

            // Top-right corner, at most 240 pixels wide, above every scene. The logo is not part of the scenes.
            var width = Math.Min(240, settings.Width);
            var height = settings.Height * width / settings.Width;
            var rect = new Rect(OutputWidth - 40 - width, 40, OutputWidth - 40, 40 + height);

            var logo = new LVCVideoInput("Logo", _compositor, new ImageVideoSourceBlock(settings), info, rect, autostart: true)
            {
                ZOrder = 100
            };

            if (await _compositor.Input_AddAsync(logo))
            {
                lbSources.Items.Add(logo.Name);
            }
            else
            {
                Log($"{logo.Name} was not added.");
                logo.Dispose();
            }
        }

        private async void btAddMic_Click(object sender, RoutedEventArgs e)
        {
            // WASAPI2 also lists every output device as a loopback source: take a real input.
            var device = (await DeviceEnumerator.Shared.AudioSourcesAsync(AudioCaptureDeviceAPI.WASAPI2)).FirstOrDefault(d => !d.IsLoopback);
            var formatItem = device?.Formats.FirstOrDefault();
            if (formatItem == null)
            {
                Log("No microphone found.");
                return;
            }

            var format = formatItem.ToFormat();
            var info = new AudioInfoX(format.Format, format.SampleRate, format.Channels);
            var input = new LVCAudioInput($"Microphone [{device.DisplayName}]", _compositor,
                new SystemAudioSourceBlock(device.CreateSourceSettings(format)), info, autostart: true);

            if (await _compositor.Input_AddAsync(input))
            {
                lbSources.Items.Add(input.Name);
            }
            else
            {
                Log($"{input.Name} was not added.");
                input.Dispose();
            }
        }

        private async Task AddVideoInputAsync(LVCVideoInput input)
        {
            if (await _compositor.Input_AddAsync(input))
            {
                OnVideoInputAdded(input);
            }
            else
            {
                Log($"{input.Name} was not added.");
                input.Dispose();
            }
        }

        private void OnVideoInputAdded(LVCInput input)
        {
            _videoInputs.Add(input);
            lbSources.Items.Add(input.Name);

            // Lay the new source out with the others.
            ApplyScene(_scene);
        }

        #endregion

        #region Scenes

        private void Scene_Click(object sender, RoutedEventArgs e)
        {
            ApplyScene((Scene)Enum.Parse(typeof(Scene), (string)((Button)sender).Tag));
        }

        // A scene is only new positions, stacking and opacity for the running inputs:
        // nothing restarts, and the outputs keep recording and streaming.
        private void ApplyScene(Scene scene)
        {
            _scene = scene;

            for (var i = 0; i < _videoInputs.Count; i++)
            {
                var stream = _compositor.Input_VideoStream_Get(_videoInputs[i]);
                if (stream == null)
                {
                    continue;
                }

                var (rect, visible) = Layout(scene, i);
                stream.Rectangle = rect;
                stream.ZOrder = (uint)i;
                stream.Alpha = visible ? 1.0 : 0.0;
                _compositor.Input_VideoStream_Update(stream);
            }
        }

        private static (Rect Rect, bool Visible) Layout(Scene scene, int index)
        {
            const int W = OutputWidth;
            const int H = OutputHeight;

            switch (scene)
            {
                case Scene.FullScreen:
                    return (new Rect(0, 0, W, H), index == 0);

                case Scene.PictureInPicture:
                    // The first source fills the frame; the second sits in the bottom-right corner, a third of the size.
                    return index == 0
                        ? (new Rect(0, 0, W, H), true)
                        : (new Rect(W * 2 / 3 - 40, H * 2 / 3 - 40, W - 40, H - 40), index == 1);

                case Scene.SideBySide:
                    return (new Rect(index * W / 2, H / 4, (index + 1) * W / 2, H * 3 / 4), index < 2);

                default:
                    // 2x2 grid.
                    var column = index % 2;
                    var row = index / 2 % 2;
                    return (new Rect(column * W / 2, row * H / 2, (column + 1) * W / 2, (row + 1) * H / 2), index < 4);
            }
        }

        #endregion

        #region Outputs

        private async void btMP4_Click(object sender, RoutedEventArgs e)
        {
            if (_mp4 == null)
            {
                var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), $"studio_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");
                var output = new LVCVideoAudioOutput("MP4", _compositor,
                    new MP4OutputBlock(new MP4SinkSettings(file), new OpenH264EncoderSettings(), new AVENCAACEncoderSettings()),
                    autostart: false);

                if (await StartOutputAsync(output))
                {
                    _mp4 = output;
                    lbMP4.Text = Path.GetFileName(file);
                    btMP4.Content = "Stop";
                }
            }
            else
            {
                await StopOutputAsync(_mp4);
                _mp4 = null;
                lbMP4.Text = "saved";
                btMP4.Content = "Start";
            }
        }

        private async void btYouTube_Click(object sender, RoutedEventArgs e)
        {
            if (_youTube == null)
            {
                if (string.IsNullOrEmpty(edYouTube.Password))
                {
                    Log("Enter the YouTube stream key or an rtmp(s):// URL.");
                    return;
                }

                // A full rtmp(s):// URL in place of the key sends the stream to that server instead of YouTube.
                var output = new LVCVideoAudioOutput("YouTube Live", _compositor,
                    new YouTubeOutputBlock(new YouTubeSinkSettings(edYouTube.Password), new OpenH264EncoderSettings(), new AVENCAACEncoderSettings()),
                    autostart: false);

                if (await StartOutputAsync(output))
                {
                    _youTube = output;
                    btYouTube.Content = "Stop";
                }
            }
            else
            {
                await StopOutputAsync(_youTube);
                _youTube = null;
                btYouTube.Content = "Start";
            }
        }

        private async void btFacebook_Click(object sender, RoutedEventArgs e)
        {
            if (_facebook == null)
            {
                if (string.IsNullOrEmpty(edFacebook.Password))
                {
                    Log("Enter the Facebook stream key or an rtmp(s):// URL.");
                    return;
                }

                var output = new LVCVideoAudioOutput("Facebook Live", _compositor,
                    new FacebookLiveOutputBlock(new FacebookLiveSinkSettings(edFacebook.Password), new OpenH264EncoderSettings(), new AVENCAACEncoderSettings()),
                    autostart: false);

                if (await StartOutputAsync(output))
                {
                    _facebook = output;
                    btFacebook.Content = "Stop";
                }
            }
            else
            {
                await StopOutputAsync(_facebook);
                _facebook = null;
                btFacebook.Content = "Start";
            }
        }

        // An output added to a running compositor starts on its own pipeline; the others are not touched.
        private async Task<bool> StartOutputAsync(LVCVideoAudioOutput output)
        {
            var name = output.Name;

            // The window takes no clicks while the output starts: no second start, no studio stop.
            IsEnabled = false;
            var started = await _compositor.Output_AddAsync(output, start: true);
            IsEnabled = true;

            if (started)
            {
                Log($"{name} started.");
                return true;
            }

            output.Dispose();
            Log($"{name} did not start.");
            return false;
        }

        // Removing an output stops it, finalizes its file or stream and disposes it.
        private async Task StopOutputAsync(LVCOutput output)
        {
            var name = output.Name;
            IsEnabled = false;
            await _compositor.Output_RemoveAsync(output.ID);
            IsEnabled = true;
            Log($"{name} stopped.");
        }

        #endregion

        #region Events

        private void Compositor_OnError(object sender, ErrorsEventArgs e)
        {
            Log(e.Message);
        }

        private void Compositor_OnAudioVUMeter(object sender, VUMeterXEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                if (e.MeterData == null || e.MeterData.ChannelsCount == 0)
                {
                    return;
                }

                volumeMeterL.Amplitude = (float)e.MeterData.Peak[0];
                volumeMeterL.Update();

                if (e.MeterData.ChannelsCount > 1)
                {
                    volumeMeterR.Amplitude = (float)e.MeterData.Peak[1];
                    volumeMeterR.Update();
                }
            }));
        }

        private void Compositor_OnRenderStatistics(object sender, RenderStatisticsEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() => lbFps.Text = $"{e.ActualFps:F1} / {e.ConfiguredFps:F1}"));
        }

        #endregion

        private void SetRunning(bool running)
        {
            btStart.IsEnabled = !running;
            btStop.IsEnabled = running;
            cbMixer.IsEnabled = !running;

            foreach (var button in new[] { btAddCamera, btAddScreen, btAddFile, btAddLogo, btAddMic, btMP4, btYouTube, btFacebook })
            {
                button.IsEnabled = running;
            }

            btMP4.Content = btYouTube.Content = btFacebook.Content = "Start";
            if (!running)
            {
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

            await StopStudioAsync();
            VisioForgeX.DestroySDK();

            _ = Dispatcher.BeginInvoke((Action)Close);
        }
    }
}

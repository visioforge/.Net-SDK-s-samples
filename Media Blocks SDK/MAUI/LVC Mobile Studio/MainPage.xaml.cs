using System.Diagnostics;
using SkiaSharp;
using VisioForge.Core;
using VisioForge.Core.LiveVideoCompositorV2;
using VisioForge.Core.MediaBlocks.AudioEncoders;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;
using Rect = VisioForge.Core.Types.Rect;

namespace LVC_Mobile_Studio
{
    public partial class MainPage : ContentPage
    {
        private LiveVideoCompositor _compositor;

        private SystemVideoSourceBlock _camera;

        private LVCVideoAudioOutput _recording;

        private LVCVideoAudioOutput _live;

        private SKBitmap _logoBitmap;

        private OverlayManagerImage _logo;

        // The program frame: the camera's upright size, so a phone in portrait streams portrait video.
        private int _width;

        private int _height;

        public MainPage()
        {
            InitializeComponent();

            pkMixer.Items.Add(nameof(LVCMixerType.OpenGL));
            pkMixer.Items.Add(nameof(LVCMixerType.CPU));
#if WINDOWS
            pkMixer.Items.Add(nameof(LVCMixerType.D3D11));
#endif
#if IOS || MACCATALYST
            pkMixer.Items.Add(nameof(LVCMixerType.Metal));

            // On Apple the Metal mixer is the SDK's default and the fastest one.
            pkMixer.SelectedIndex = 2;
#else
            pkMixer.SelectedIndex = 0;
#endif
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();

            Window.Destroying -= Window_Destroying;
            Window.Destroying += Window_Destroying;
#if ANDROID
            Window.Deactivated -= Window_Deactivated;
            Window.Deactivated += Window_Deactivated;
            Window.Activated -= Window_Activated;
            Window.Activated += Window_Activated;
#endif

            // Android asks nothing on its own: the app requests the camera and the microphone at run time.
            // iOS and macOS ask on the first capture, from the usage strings in Info.plist.
            await Permissions.RequestAsync<Permissions.Camera>();
            await Permissions.RequestAsync<Permissions.Microphone>();
        }

        private async void btStart_Clicked(object sender, EventArgs e)
        {
            btStart.IsEnabled = false;
            try
            {
                if (_compositor == null)
                {
                    await StartAsync();
                }
                else
                {
                    await StopAsync();
                }
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("Error", ex.Message, "OK");
            }
            finally
            {
                btStart.IsEnabled = true;
            }
        }

        private async Task StartAsync()
        {
            // The back camera of a phone, the first camera anywhere else.
            var cameras = await DeviceEnumerator.Shared.VideoSourcesAsync();
            var camera = cameras.FirstOrDefault(d => d.Facing == VideoCaptureDeviceFacing.Back) ?? cameras.FirstOrDefault();
            if (camera == null)
            {
                await DisplayAlertAsync("Error", "No camera found.", "OK");
                return;
            }

            var format = camera.GetHDVideoFormatAndFrameRate(out var frameRate);
            if (format == null)
            {
                await DisplayAlertAsync("Error", $"{camera.DisplayName} has no HD or smaller video format.", "OK");
                return;
            }

            var cameraSettings = new VideoCaptureDeviceSourceSettings(camera) { Format = format.ToFormat() };
            cameraSettings.Format.FrameRate = frameRate;

            // A phone camera delivers its frames rotated to the screen: swap width and height in portrait.
            var rotation = camera.CalculateVideoRotation();
            var portrait = rotation == 90 || rotation == 270;
#if IOS && !MACCATALYST
            portrait = cameraSettings.Orientation == IOSVideoSourceOrientation.Portrait
                || cameraSettings.Orientation == IOSVideoSourceOrientation.PortratUpsideDown;
#endif
            _width = portrait ? cameraSettings.Format.Height : cameraSettings.Format.Width;
            _height = portrait ? cameraSettings.Format.Width : cameraSettings.Format.Height;

            var settings = new LiveVideoCompositorSettings(_width, _height, VideoFrameRate.FPS_30)
            {
                MixerType = Enum.Parse<LVCMixerType>((string)pkMixer.SelectedItem),
                AudioEnabled = true,
                VideoView = videoView.GetVideoView()
            };

            _compositor = new LiveVideoCompositor(settings);
            _compositor.OnError += Compositor_OnError;
            _compositor.OnRenderStatistics += Compositor_OnRenderStatistics;

            // The camera fills the program frame.
            var cameraInfo = new VideoFrameInfoX(_width, _height, frameRate);
            _camera = new SystemVideoSourceBlock(cameraSettings);
            var cameraInput = new LVCVideoInput($"Camera [{camera.DisplayName}]", _compositor,
                _camera, cameraInfo, new Rect(0, 0, _width, _height), autostart: true);
            if (!await _compositor.Input_AddAsync(cameraInput))
            {
                cameraInput.Dispose();
            }

            // The default microphone, in its own default format.
            var microphone = (await DeviceEnumerator.Shared.AudioSourcesAsync()).FirstOrDefault(d => !d.IsLoopback);
            if (microphone != null)
            {
                var audioFormat = microphone.GetDefaultFormat();
                var microphoneInput = new LVCAudioInput($"Microphone [{microphone.DisplayName}]", _compositor,
                    new SystemAudioSourceBlock(microphone.CreateSourceSettings(audioFormat)),
                    new AudioInfoX(audioFormat.Format, audioFormat.SampleRate, audioFormat.Channels), autostart: true);
                if (!await _compositor.Input_AddAsync(microphoneInput))
                {
                    microphoneInput.Dispose();
                }
            }

            // The logo is an overlay drawn on the program frame, above every input.
            using (var stream = await FileSystem.OpenAppPackageFileAsync("logo.png"))
            {
                _logoBitmap = SKBitmap.Decode(stream);
                _logo = new OverlayManagerImage(_logoBitmap, 24, 24);
            }

            _compositor.Video_Overlay_Add(_logo);

            if (!await _compositor.StartAsync())
            {
                await StopAsync();
                return;
            }

            btStart.Text = "Stop";
            btClip.IsEnabled = btRecord.IsEnabled = btLive.IsEnabled = true;
            pkMixer.IsEnabled = false;
            lbStatus.Text = $"Running {_width}x{_height}, {settings.MixerType} mixer";
        }

        private async void btClip_Clicked(object sender, EventArgs e)
        {
            try
            {
                var file = await FilePicker.PickAsync(new PickOptions { FileTypes = FilePickerFileType.Videos });
                if (file == null || _compositor == null)
                {
                    return;
                }

#if IOS && !MACCATALYST
                var clipSettings = await UniversalSourceSettings.CreateAsync(Foundation.NSUrl.FromFilename(file.FullPath));
#else
                var clipSettings = await UniversalSourceSettings.CreateAsync(file.FullPath);
#endif
                var info = clipSettings.GetInfo();
                var videoInfo = info?.GetVideoInfo();
                if (videoInfo == null)
                {
                    await DisplayAlertAsync("Error", $"{file.FileName} has no video stream.", "OK");
                    return;
                }

                // Picture-in-picture: a third of the program width in the bottom-right corner, the clip's own aspect.
                var width = _width / 3;
                var height = width * videoInfo.Height / videoInfo.Width;
                var rect = new Rect(_width - 24 - width, _height - 24 - height, _width - 24, _height - 24);

                // live: false lets the file decode at its own pace, synchronized to the compositor's clock.
                var clip = new LVCVideoAudioInput($"Clip [{file.FileName}]", _compositor,
                    new UniversalSourceBlock(clipSettings), videoInfo, info.GetAudioInfo(), rect,
                    autostart: true, live: false)
                {
                    ZOrder = 1
                };

                // Restart the clip at its end.
                clip.Pipeline.Loop = true;

                if (await _compositor.Input_AddAsync(clip))
                {
                    btClip.IsEnabled = false;
                }
                else
                {
                    clip.Dispose();
                }
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("Error", ex.Message, "OK");
            }
        }

        private async void btRecord_Clicked(object sender, EventArgs e)
        {
            btRecord.IsEnabled = false;
            try
            {
                if (_recording == null)
                {
                    var file = Path.Combine(GetRecordingsFolder(), $"lvc_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");

                    // The platform's H.264 and AAC encoders: MediaCodec on Android, VideoToolbox on iOS and macOS.
                    var output = new LVCVideoAudioOutput("MP4", _compositor,
                        new MP4OutputBlock(new MP4SinkSettings(file), H264EncoderBlock.GetDefaultSettings(), AACEncoderBlock.GetDefaultSettings()),
                        autostart: false);

                    // Set before the start, so an error reported while it starts replaces this text.
                    lbStatus.Text = $"Recording to {file}";
                    if (await _compositor.Output_AddAsync(output, start: true))
                    {
                        _recording = output;
                        btRecord.Text = "Stop recording";
                    }
                    else
                    {
                        output.Dispose();
                    }
                }
                else
                {
                    // Removing the output stops it and finalizes the MP4 file; the other outputs carry on.
                    await _compositor.Output_RemoveAsync(_recording.ID);
                    _recording = null;
                    btRecord.Text = "Record";
                    lbStatus.Text = "Recording saved";
                }
            }
            catch (Exception ex)
            {
                lbStatus.Text = ex.Message;
                await DisplayAlertAsync("Error", ex.Message, "OK");
            }
            finally
            {
                btRecord.IsEnabled = true;
            }
        }

        private async void btLive_Clicked(object sender, EventArgs e)
        {
            btLive.IsEnabled = false;
            try
            {
                if (_live == null)
                {
                    if (string.IsNullOrWhiteSpace(edUrl.Text))
                    {
                        await DisplayAlertAsync("Go live", "Enter an RTMP URL or a YouTube stream key.", "OK");
                        return;
                    }

                    // YouTubeSinkSettings takes a YouTube stream key or a full rtmp:// or rtmps:// URL of any server.
                    var output = new LVCVideoAudioOutput("Live", _compositor,
                        new YouTubeOutputBlock(new YouTubeSinkSettings(edUrl.Text.Trim()), H264EncoderBlock.GetDefaultSettings(), AACEncoderBlock.GetDefaultSettings()),
                        autostart: false);

                    lbStatus.Text = "Live";
                    if (await _compositor.Output_AddAsync(output, start: true))
                    {
                        _live = output;
                        btLive.Text = "End live";
                    }
                    else
                    {
                        output.Dispose();
                    }
                }
                else
                {
                    await _compositor.Output_RemoveAsync(_live.ID);
                    _live = null;
                    btLive.Text = "Go live";
                    lbStatus.Text = "Live ended";
                }
            }
            catch (Exception ex)
            {
                lbStatus.Text = ex.Message;
                await DisplayAlertAsync("Error", ex.Message, "OK");
            }
            finally
            {
                btLive.IsEnabled = true;
            }
        }

        private async Task StopAsync()
        {
            // Stops every input and output and finalizes a recording still running.
            await _compositor.StopAsync();
            _compositor.OnError -= Compositor_OnError;
            _compositor.OnRenderStatistics -= Compositor_OnRenderStatistics;
            await _compositor.DisposeAsync();
            _compositor = null;
            _camera = null;
            _recording = null;
            _live = null;

            _logo?.Dispose();
            _logo = null;
            _logoBitmap?.Dispose();
            _logoBitmap = null;

            btStart.Text = "Start";
            btRecord.Text = "Record";
            btLive.Text = "Go live";
            btClip.IsEnabled = btRecord.IsEnabled = btLive.IsEnabled = false;
            pkMixer.IsEnabled = true;
            lbStatus.Text = "Stopped";
        }

        // Android: the app's Movies folder, reachable over USB and from the Files app; iOS: Documents, shown in the
        // Files app; Windows and macOS: the user's Videos or Movies folder.
        private static string GetRecordingsFolder()
        {
#if ANDROID
            var folder = Android.App.Application.Context.GetExternalFilesDir(Android.OS.Environment.DirectoryMovies)?.AbsolutePath;
#elif IOS || MACCATALYST
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
#else
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
#endif
            if (string.IsNullOrEmpty(folder))
            {
                folder = FileSystem.AppDataDirectory;
            }

            Directory.CreateDirectory(folder);
            return folder;
        }

        private void Compositor_OnError(object sender, ErrorsEventArgs e)
        {
            Debug.WriteLine(e.Message);
            MainThread.BeginInvokeOnMainThread(() => lbStatus.Text = e.Message);
        }

        private void Compositor_OnRenderStatistics(object sender, RenderStatisticsEventArgs e)
        {
            MainThread.BeginInvokeOnMainThread(() => Title = $"LVC Mobile Studio - {e.ActualFps:F1} fps");
        }

#if ANDROID
        // Android takes the camera away from an app in the background, and the clip picker puts the app there:
        // release the camera on pause and open it again on resume. The compositor keeps running meanwhile.
        private void Window_Deactivated(object sender, EventArgs e) => _camera?.OnPause();

        // On the UI thread OnResume reopens the camera in the background and returns at once.
        private void Window_Activated(object sender, EventArgs e) => _camera?.OnResume();
#endif

        private async void Window_Destroying(object sender, EventArgs e)
        {
            if (_compositor != null)
            {
                await StopAsync();
            }

            VisioForgeX.DestroySDK();
        }
    }
}

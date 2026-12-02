#if __IOS__ && !__MACCATALYST__
using System.Net.NetworkInformation;
using System.Net.Sockets;
#endif

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioProcessing;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoProcessing;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types;
using VisioForge.Core.Types.X.AudioEffects;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;

namespace WebRTCVideoCallMB
{
    /// <summary>
    /// A two-way video call between this app and a web browser over WebRTC, with no media server.
    /// </summary>
    public partial class MainPage : ContentPage
    {
        // 8080 is often taken (IIS, HTTP.sys reservations): the call page is served on 8090.
        private const int WebPort = 8090;

        private const int SignallingPort = 8443;

        private MediaBlocksPipeline _pipeline;

        private VolumeBlock _microphoneVolume;

        private VideoBalanceBlock _cameraBalance;

        private VideoCaptureDeviceInfo[] _cameras = [];

        private AudioCaptureDeviceInfo[] _mics = [];

        private int _cameraIndex;

        private int _micIndex;

        private bool _muted;

        private bool _cameraOff;

        private string _callUrl;

        public MainPage()
        {
            InitializeComponent();

            Loaded += MainPage_Loaded;
        }

        // Also called from the GStreamer threads.
        private void Log(string text)
        {
            MainThread.BeginInvokeOnMainThread(() => edLog.Text += text + Environment.NewLine);
        }

        private async void MainPage_Loaded(object sender, EventArgs e)
        {
            try
            {
#if __IOS__
                await Permissions.RequestAsync<Permissions.Camera>();
                await Permissions.RequestAsync<Permissions.Microphone>();
#endif

                await VisioForgeX.InitSDKAsync();
                Window.Destroying -= Window_Destroying;
                Window.Destroying += Window_Destroying;

                if (!WebRTCSinkBlock.IsAvailable() || !WebRTCSourceBlock.IsAvailable() || !EchoCancellationBlock.IsAvailable())
                {
                    Log("WebRTC is not available: the SDK redist for this platform does not include the WebRTC plugins.");
                    return;
                }

                _cameras = await DeviceEnumerator.Shared.VideoSourcesAsync();
                _mics = await DeviceEnumerator.Shared.AudioSourcesAsync(null);
                btCamera.Text = _cameras.FirstOrDefault()?.DisplayName ?? "NO CAMERA";
                btMic.Text = _mics.FirstOrDefault()?.DisplayName ?? "NO MICROPHONE";
                btStart.IsEnabled = _cameras.Length > 0 && _mics.Length > 0;
            }
            catch (Exception ex)
            {
                Log($"Initialization failed: {ex.Message}");
            }
        }

        private void btCamera_Clicked(object sender, EventArgs e)
        {
            if (_cameras.Length > 0)
            {
                _cameraIndex = (_cameraIndex + 1) % _cameras.Length;
                btCamera.Text = _cameras[_cameraIndex].DisplayName;
            }
        }

        private void btMic_Clicked(object sender, EventArgs e)
        {
            if (_mics.Length > 0)
            {
                _micIndex = (_micIndex + 1) % _mics.Length;
                btMic.Text = _mics[_micIndex].DisplayName;
            }
        }

        private async void btStart_Clicked(object sender, EventArgs e)
        {
            btStart.IsEnabled = false;
            btCamera.IsEnabled = false;
            btMic.IsEnabled = false;
            edLog.Text = string.Empty;

            try
            {
                // The call page is an app asset; the sink serves it from a folder on disk.
                var webRoot = Path.Combine(FileSystem.CacheDirectory, "wwwroot");
                Directory.CreateDirectory(webRoot);
                using (var asset = await FileSystem.OpenAppPackageFileAsync("wwwroot/index.html"))
                using (var file = File.Create(Path.Combine(webRoot, "index.html")))
                {
                    await asset.CopyToAsync(file);
                }

#if __IOS__ && !__MACCATALYST__
                // The browser runs on another computer: listen on every interface and show the phone's address.
                var listenHost = "0.0.0.0";
                var callHost = WiFiAddress();
#else
                var listenHost = "127.0.0.1";
                var callHost = "127.0.0.1";
#endif

                _pipeline = new MediaBlocksPipeline();
                _pipeline.OnError += (s, args) => Log(args.Message);

                // WebRTC sink: sends this side of the call, runs the signalling server and serves the call page.
                var sink = new WebRTCSinkBlock(new WebRTCSinkSettings
                {
                    SignallingServerHost = listenHost,
                    SignallingServerPort = SignallingPort,
                    WebServerDirectory = webRoot,
                    WebServerAddress = $"http://{listenHost}:{WebPort}/",
                });

                sink.ConsumerAdded += (s, args) => Log("The browser joined the call.");
                sink.ConsumerRemoved += (s, args) => Log("The browser left the call.");

                // Camera: "Camera off" turns the picture black, then it goes to the local preview and to the browser.
                var device = _cameras[_cameraIndex];
                var videoSettings = new VideoCaptureDeviceSourceSettings(device);
                var format = device.GetVideoFormatAndFrameRate(1280, 720, out var frameRate);
                if (format != null)
                {
                    videoSettings.Format = format.ToFormat();
                    videoSettings.Format.FrameRate = frameRate;
                }

                var videoSource = new SystemVideoSourceBlock(videoSettings);
                _cameraBalance = new VideoBalanceBlock(new VideoBalanceVideoEffect());
                var videoTee = new TeeBlock(2, MediaBlockPadMediaType.Video);
                var localRenderer = new VideoRendererBlock(_pipeline, localView.GetVideoView()) { IsSync = false };

                _pipeline.Connect(videoSource.Output, _cameraBalance.Input);
                _pipeline.Connect(_cameraBalance.Output, videoTee.Input);
                _pipeline.Connect(videoTee.Outputs[0], localRenderer.Input);
                _pipeline.Connect(videoTee.Outputs[1], sink.CreateNewInput(MediaBlockPadMediaType.Video));

                // Microphone: mute, then echo cancellation, which removes the browser's voice the microphone picks up
                // from the speakers.
                var mic = _mics[_micIndex];
                var audioSource = new SystemAudioSourceBlock(mic.CreateSourceSettings(mic.GetDefaultFormat()));
                _microphoneVolume = new VolumeBlock();
                var echoCancellation = new EchoCancellationBlock(new EchoCancellationSettings());

                _pipeline.Connect(audioSource.Output, _microphoneVolume.Input);
                _pipeline.Connect(_microphoneVolume.Output, echoCancellation.Input);
                _pipeline.Connect(echoCancellation.Output, sink.CreateNewInput(MediaBlockPadMediaType.Audio));

                // The browser's picture and voice: the renderers wait for the call. The voice passes the echo
                // canceller on its way to the speakers, so it knows what to remove.
                var remoteRenderer = new VideoRendererBlock(_pipeline, remoteView.GetVideoView()) { IsSync = false };
                _pipeline.AddBlock(remoteRenderer);
                _pipeline.Connect(echoCancellation.PlaybackOutput, new AudioRendererBlock().Input);

                if (!await _pipeline.StartAsync())
                {
                    await StopAsync();
                    return;
                }

                // WebRTC source on the sink's signalling server, added once the server runs: it waits for the call page
                // to call it. Its outputs are connected after it is built.
                var source = new WebRTCSourceBlock(new WebRTCSourceSettings { SignallingServer = $"ws://127.0.0.1:{SignallingPort}" });
                source.VideoOutput.OnDemandConnect = true;
                source.AudioOutput.OnDemandConnect = true;

                if (!_pipeline.AddBlockLive(source) ||
                    !_pipeline.ConnectLive(source.VideoOutput, remoteRenderer.Input) ||
                    !_pipeline.ConnectLive(source.AudioOutput, echoCancellation.PlaybackInput) ||
                    !_pipeline.SyncBlockStateLive(source))
                {
                    Log("Unable to add the WebRTC source.");
                    await StopAsync();
                    return;
                }

                _callUrl = $"http://{callHost}:{WebPort}/?signalling={SignallingPort}";
                lbCallUrl.Text = $"Call page: {_callUrl}";
                btStop.IsEnabled = true;
                btMute.IsEnabled = true;
                btCameraOff.IsEnabled = true;
                btOpen.IsEnabled = !OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst();
                Log("Ready. Open the call page in a browser to call.");
            }
            catch (Exception ex)
            {
                Log(ex.Message);
                await StopAsync();
            }
        }

        private void btMute_Clicked(object sender, EventArgs e)
        {
            _muted = !_muted;
            _microphoneVolume.Mute = _muted;
            btMute.Text = _muted ? "UNMUTE" : "MUTE";
        }

        private void btCameraOff_Clicked(object sender, EventArgs e)
        {
            // Zero contrast and saturation, minimum brightness: a black picture, still sent, so the call keeps its video.
            _cameraOff = !_cameraOff;
            _cameraBalance.Settings.Contrast = _cameraOff ? 0 : 1;
            _cameraBalance.Settings.Saturation = _cameraOff ? 0 : 1;
            _cameraBalance.Settings.Brightness = _cameraOff ? -1 : 0;
            btCameraOff.Text = _cameraOff ? "CAMERA ON" : "CAMERA OFF";
        }

        private async void btOpen_Clicked(object sender, EventArgs e)
        {
            await Launcher.OpenAsync(_callUrl);
        }

        private async void btStop_Clicked(object sender, EventArgs e)
        {
            await StopAsync();
        }

        private async Task StopAsync()
        {
            btStop.IsEnabled = false;
            btMute.IsEnabled = false;
            btCameraOff.IsEnabled = false;
            btOpen.IsEnabled = false;
            _muted = false;
            _cameraOff = false;
            btMute.Text = "MUTE";
            btCameraOff.Text = "CAMERA OFF";
            lbCallUrl.Text = "Call page: press START first";

            if (_pipeline != null)
            {
                await _pipeline.StopAsync();
                await _pipeline.DisposeAsync();
                _pipeline = null;
            }

            btStart.IsEnabled = true;
            btCamera.IsEnabled = true;
            btMic.IsEnabled = true;
        }

        private async void Window_Destroying(object sender, EventArgs e)
        {
            try
            {
                if (_pipeline != null)
                {
                    try
                    {
                        await _pipeline.StopAsync();
                    }
                    finally
                    {
                        await _pipeline.DisposeAsync();
                        _pipeline = null;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
            finally
            {
                VisioForgeX.DestroySDK();
            }
        }

#if __IOS__ && !__MACCATALYST__
        // The phone's Wi-Fi (en0) IPv4 address, which the browser on another computer opens.
        private static string WiFiAddress()
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(x => x.OperationalStatus == OperationalStatus.Up && x.Name == "en0")
                .SelectMany(x => x.GetIPProperties().UnicastAddresses)
                .Select(x => x.Address)
                .FirstOrDefault(x => x.AddressFamily == AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(x))
                ?.ToString() ?? throw new InvalidOperationException("No Wi-Fi address: join the phone to the Wi-Fi network of the computer that will call it.");
        }
#endif
    }
}

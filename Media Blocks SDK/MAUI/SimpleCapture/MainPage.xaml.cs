#if (__IOS__ && !__MACCATALYST__) || __ANDROID__
#define MOBILE
#endif

using System;
using System.ComponentModel;
using System.Diagnostics;
using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioEncoders;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Helpers;
using VisioForge.Core.Types;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;

namespace SimpleCaptureMB
{
    /// <summary>
    /// The main page of the application.
    /// </summary>
    public partial class MainPage : ContentPage, INotifyPropertyChanged
    {
        /// <summary>
        /// The pipeline.
        /// </summary>
        private MediaBlocksPipeline _pipeline;

        /// <summary>
        /// The video source.
        /// </summary>
        private SystemVideoSourceBlock _videoSource;

        /// <summary>
        /// The audio source.
        /// </summary>
        private MediaBlock _audioSource;

#if !MOBILE
        /// <summary>
        /// The audio output.
        /// </summary>
        private AudioRendererBlock _audioOutput;
#endif

        /// <summary>
        /// The video renderer.
        /// </summary>
        private MediaBlock _videoRenderer;

        /// <summary>
        /// The video tee.
        /// </summary>
        private TeeBlock _videoTee;

        /// <summary>
        /// The audio tee.
        /// </summary>
        private TeeBlock _audioTee;

        /// <summary>
        /// The MP4 sink.
        /// </summary>
        private MP4SinkBlock _mp4Sink;

        /// <summary>
        /// The video encoder.
        /// </summary>
        private H264EncoderBlock _videoEncoder;

        /// <summary>
        /// The audio encoder.
        /// </summary>
        private AACEncoderBlock _audioEncoder;

        /// <summary>
        /// The cameras.
        /// </summary>
        private VideoCaptureDeviceInfo[] _cameras;

        /// <summary>
        /// The camera selected index.
        /// </summary>
        private int _cameraSelectedIndex = 0;

        /// <summary>
        /// The microphones.
        /// </summary>
        private AudioCaptureDeviceInfo[] _mics;

        /// <summary>
        /// The microphone selected index.
        /// </summary>
        private int _micSelectedIndex = 0;

        /// <summary>
        /// The speakers.
        /// </summary>
        private AudioOutputDeviceInfo[] _speakers;

        /// <summary>
        /// The speaker selected index.
        /// </summary>
        private int _speakerSelectedIndex = 0;

        public MainPage()
        {
            InitializeComponent();

            Loaded += MainPage_Loaded;
            Unloaded += MainPage_Unloaded;

            this.BindingContext = this;

            VisioForgeX.InitSDK();
        }

        /// <summary>
        /// Main page unloaded.
        /// </summary>
        private void MainPage_Unloaded(object? sender, EventArgs e)
        {
            _pipeline?.Dispose();
            _pipeline = null;

            VisioForgeX.DestroySDK();
        }

        /// <summary>
        /// Create engine.
        /// </summary>
        private void CreateEngine()
        {
            _pipeline = new MediaBlocksPipeline();

            IVideoView vv = videoView.GetVideoView();

            _videoRenderer = new VideoRendererBlock(_pipeline, vv) { IsSync = false };

            _pipeline.OnError += Core_OnError;
        }

        /// <summary>
        /// Main page loaded.
        /// </summary>
        private async void MainPage_Loaded(object? sender, EventArgs e)
        {
            try
            {
#if __ANDROID__ || __MACOS__ || __MACCATALYST__ || __IOS__
                await RequestCameraPermissionAsync();
                await RequestMicPermissionAsync();
#endif

#if __IOS__ && !__MACCATALYST__
                RequestPhotoPermission();
#endif

                // Unloaded destroys the SDK, so a re-attach starts from an uninitialized one.
                // InitSDK has an idempotent fast path, so calling it on every load is free.
                VisioForgeX.InitSDK();

                // Every list below is re-enumerated and every label goes back to entry 0, so the
                // indexes go back with them: Loaded fires again when the page is re-attached, and a
                // stale index would open a device the button does not name.
                _cameraSelectedIndex = 0;
                _micSelectedIndex = 0;
                _speakerSelectedIndex = 0;

                // cameras
                _cameras = await DeviceEnumerator.Shared.VideoSourcesAsync();
                if (_cameras.Length > 0)
                {
                    btCamera.Text = _cameras[0].DisplayName;
                }

                // mics
                _mics = await DeviceEnumerator.Shared.AudioSourcesAsync(null);
                if (_mics.Length > 0)
                {
                    btMic.Text = _mics[0].DisplayName;
                }

                // audio outputs
                _speakers = await DeviceEnumerator.Shared.AudioOutputsAsync(null);
                if (_speakers.Length > 0)
                {
                    btSpeakers.Text = _speakers[0].DisplayName;
                }

                // Loaded fires again when the page is re-attached; without the -= the teardown,
                // and DestroySDK with it, would run once per attach.
                Window.Destroying -= Window_Destroying;
                Window.Destroying += Window_Destroying;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading page: {ex.Message}");
                await DisplayAlertAsync("Error", $"Failed to initialize devices: {ex.Message}", "OK");
            }
        }

        /// <summary>
        /// Request camera permission async.
        /// </summary>
        private async Task RequestCameraPermissionAsync()
        {
            var result = await Permissions.RequestAsync<Permissions.Camera>();

            // Check result from permission request. If it is allowed by the user, connect to scanner
            if (result == PermissionStatus.Granted)
            {
            }
            else
            {
                if (Permissions.ShouldShowRationale<Permissions.Camera>())
                {
                    if (await DisplayAlertAsync(null, "You need to allow access to the Camera", "OK", "Cancel"))
                        await RequestCameraPermissionAsync();
                }
            }
        }

        /// <summary>
        /// Request mic permission async.
        /// </summary>
        private async Task RequestMicPermissionAsync()
        {
            var result = await Permissions.RequestAsync<Permissions.Microphone>();

            // Check result from permission request. If it is allowed by the user, connect to scanner
            if (result == PermissionStatus.Granted)
            {
            }
            else
            {
                if (Permissions.ShouldShowRationale<Permissions.Microphone>())
                {
                    if (await DisplayAlertAsync(null, "You need to allow access to the Microphone", "OK", "Cancel"))
                        await RequestMicPermissionAsync();
                }
            }
        }

#if __IOS__ && !__MACCATALYST__
        /// <summary>
        /// Request photo permission.
        /// </summary>
        private void RequestPhotoPermission()
        {
            Photos.PHPhotoLibrary.RequestAuthorization(status =>
            {
                if (status == Photos.PHAuthorizationStatus.Authorized)
                {
                    Debug.WriteLine("Photo library access granted.");
                }
            });
        }
#endif

        /// <summary>
        /// Window destroying.
        /// </summary>
        private async void Window_Destroying(object? sender, EventArgs e)
        {
            try
            {
                if (_pipeline != null)
                {
                    _pipeline.OnError -= Core_OnError;
                    await _pipeline.StopAsync();

                    _pipeline.Dispose();
                    _pipeline = null;
                }

                VisioForgeX.DestroySDK();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error during cleanup: {ex.Message}");
            }
        }

        /// <summary>
        /// Core on error.
        /// </summary>
        private void Core_OnError(object? sender, VisioForge.Core.Types.Events.ErrorsEventArgs e)
        {
            Debug.WriteLine(e.Message);
        }

        /// <summary>
        /// Stop all async.
        /// </summary>
        private async Task StopAllAsync()
        {
            if (_pipeline != null)
            {
                await _pipeline.StopAsync();
                await _pipeline.DisposeAsync();
                _pipeline = null;
            }

            _videoEncoder?.Dispose();
            _videoEncoder = null;

            _mp4Sink?.Dispose();
            _mp4Sink = null;

            _videoSource?.Dispose();
            _videoSource = null;

            _audioSource?.Dispose();
            _audioSource = null;

            _videoTee?.Dispose();
            _videoTee = null;

            _audioTee?.Dispose();
            _audioTee = null;

            _audioEncoder?.Dispose();
            _audioEncoder = null;

            _videoRenderer?.Dispose();
            _videoRenderer = null;

#if !MOBILE
            _audioOutput?.Dispose();
            _audioOutput = null;
#endif
        }

#if __IOS__ && !__MACCATALYST__
        /// <summary>
        /// Add video to photos library.
        /// </summary>
        private void AddVideoToPhotosLibrary(string filePath)
        {
            var fileUrl = Foundation.NSUrl.FromFilename(filePath);

            Photos.PHPhotoLibrary.RequestAuthorization(status =>
            {
                if (status == Photos.PHAuthorizationStatus.Authorized)
                {
                    Photos.PHPhotoLibrary.SharedPhotoLibrary.PerformChanges(() =>
                    {
                        // This line differs from the previous example
                        Photos.PHAssetChangeRequest.FromVideo(fileUrl);
                    }, (success, error) =>
                    {
                        if (success)
                        {
                            Debug.WriteLine("Video saved to Photos library.");
                        }
                        else
                        {
                            Debug.WriteLine($"Error saving video: {error?.LocalizedDescription}");
                        }
                    });
                }
            });
        }
#endif

        /// <summary>
        /// Handles the bt stop clicked event.
        /// </summary>
        private async void btStop_Clicked(object? sender, EventArgs e)
        {
            try
            {
                bool capture = _mp4Sink != null;
                string filename = null;
                if (capture)
                {
                    filename = _mp4Sink.GetFilenameOrURL();
                }

                await StopAllAsync();

                // save video to gallery
                if (capture && !string.IsNullOrEmpty(filename))
                {
#if __IOS__ && !__MACCATALYST__
                    AddVideoToPhotosLibrary(filename);
#elif __ANDROID__
                    try
                    {
                        await PhotoGalleryHelper.AddVideoToGalleryAsync(filename);
                    }
                    catch (Exception ex)
                    {
                        // The recording is already safe on disk; report the failed gallery copy and keep going.
                        Debug.WriteLine($"Error saving video: {ex}");
                        await DisplayAlertAsync("Error", $"Failed to save the video to the gallery: {ex.Message}", "OK");
                    }
#endif
                }

                btStartPreview.Text = "PREVIEW";
                btStartCapture.Text = "CAPTURE";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error stopping capture: {ex.Message}");
                await DisplayAlertAsync("Error", $"Failed to stop capture: {ex.Message}", "OK");
            }
        }

        /// <summary>
        /// Handles the bt camera clicked event.
        /// </summary>
        private void btCamera_Clicked(object? sender, System.EventArgs e)
        {
            if (_cameras == null || _cameras.Length == 0)
            {
                return;
            }

            _cameraSelectedIndex++;

            if (_cameraSelectedIndex >= _cameras.Length)
            {
                _cameraSelectedIndex = 0;
            }

            btCamera.Text = _cameras[_cameraSelectedIndex].DisplayName;
        }

        /// <summary>
        /// Handles the bt mic clicked event.
        /// </summary>
        private void btMic_Clicked(object? sender, System.EventArgs e)
        {
            if (_mics == null || _mics.Length == 0)
            {
                return;
            }

            _micSelectedIndex++;

            if (_micSelectedIndex >= _mics.Length)
            {
                _micSelectedIndex = 0;
            }

            btMic.Text = _mics[_micSelectedIndex].DisplayName;
        }

        /// <summary>
        /// Handles the bt speakers clicked event.
        /// </summary>
        private void btSpeakers_Clicked(object? sender, System.EventArgs e)
        {
            if (_speakers == null || _speakers.Length == 0)
            {
                return;
            }

            _speakerSelectedIndex++;

            if (_speakerSelectedIndex >= _speakers.Length)
            {
                _speakerSelectedIndex = 0;
            }

            btSpeakers.Text = _speakers[_speakerSelectedIndex].DisplayName;
        }

        /// <summary>
        /// Configure preview async.
        /// </summary>
        private async Task<bool> ConfigurePreviewAsync(bool connect)
        {
#if !MOBILE
            // audio output - absent when the machine enumerates none, so every use below is optional
            if (_speakers != null && _speakerSelectedIndex < _speakers.Length)
            {
                _audioOutput = new AudioRendererBlock(_speakers[_speakerSelectedIndex]) { IsSync = false };
            }
#endif

            // video source
            VideoCaptureDeviceSourceSettings videoSourceSettings = null;

            var deviceName = btCamera.Text;
            if (!string.IsNullOrEmpty(deviceName))
            {
                var device = _cameras.FirstOrDefault(x => x.DisplayName == deviceName);
                if (device != null)
                {
                    var formatItem = device.GetVideoFormatAndFrameRate(1280, 720, out var frameRate);
                    if (formatItem != null)
                    {
                        videoSourceSettings = new VideoCaptureDeviceSourceSettings(device)
                        {
                            Format = formatItem.ToFormat()
                        };

                        videoSourceSettings.Format.FrameRate = frameRate;
                    }
                }
            }

            if (videoSourceSettings == null)
            {
                await DisplayAlertAsync("Error", "Unable to configure camera settings", "OK");
                return false;
            }

            _videoSource = new SystemVideoSourceBlock(videoSourceSettings);

            // audio source
            IAudioCaptureDeviceSourceSettings audioSourceSettings = null;

            deviceName = btMic.Text;
            if (!string.IsNullOrEmpty(deviceName))
            {
                var device =
                    (await DeviceEnumerator.Shared.AudioSourcesAsync()).FirstOrDefault(x =>
                        x.DisplayName == deviceName);
                if (device != null)
                {
                    var formatItem = device.GetDefaultFormat();
                    audioSourceSettings = device.CreateSourceSettings(formatItem);
                }
            }

            //_audioSource = new VirtualAudioSourceBlock(new VirtualAudioSourceSettings());
            _audioSource = new SystemAudioSourceBlock(audioSourceSettings);

            if (connect)
            {
                _pipeline.Connect(_videoSource.Output, _videoRenderer.Input);

#if !MOBILE
                if (_audioOutput != null)
                {
                    _pipeline.Connect(_audioSource.Output, _audioOutput.Input);
                }
#endif
            }

            return true;
        }

        /// <summary>
        /// Generate filename.
        /// </summary>
        private string GenerateFilename()
        {
            DateTime now = DateTime.Now;
#if __ANDROID__
            // For Android 10+ (API 29+), we use app-specific external storage
            // which doesn't require special permissions and works with scoped storage
            string filename;
            
            if (Android.OS.Build.VERSION.SdkInt >= Android.OS.BuildVersionCodes.Q)
            {
                // Android 10+ - Use app's external files directory for videos
                // This will be accessible by the app and can be added to gallery
                var context = Android.App.Application.Context;
                var moviesDir = context.GetExternalFilesDir(Android.OS.Environment.DirectoryMovies);
                
                if (moviesDir != null && !moviesDir.Exists())
                {
                    moviesDir.Mkdirs();
                }
                
                filename = Path.Combine(moviesDir?.AbsolutePath ?? context.FilesDir.AbsolutePath, 
                    $"visioforge_{now.Hour}_{now.Minute}_{now.Second}.mp4");
            }
            else
            {
                // Android 9 and below - Try to use public DCIM directory
                var dcimDir = Android.OS.Environment.GetExternalStoragePublicDirectory(Android.OS.Environment.DirectoryDcim);
                var cameraDir = new Java.IO.File(dcimDir, "Camera");
                
                // Create the directory if it doesn't exist
                if (!cameraDir.Exists())
                {
                    cameraDir.Mkdirs();
                }
                
                filename = Path.Combine(cameraDir.AbsolutePath, $"visioforge_{now.Hour}_{now.Minute}_{now.Second}.mp4");
            }
#elif __IOS__ && !__MACCATALYST__
            var filename = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "..",
                "Library", $"{now.Hour}_{now.Minute}_{now.Second}.mp4");
#elif __MACCATALYST__
            var filename = Path.Combine("/tmp", $"{now.Hour}_{now.Minute}_{now.Second}.mp4");
#else
            var filename = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), $"{now.Hour}_{now.Minute}_{now.Second}.mp4");
#endif

            return filename;
        }

        /// <summary>
        /// Configure capture.
        /// </summary>
        private void ConfigureCapture()
        {
            // add tee and connect
            _videoTee = new TeeBlock(2, MediaBlockPadMediaType.Video);
            // One pad per consumer: TeeBlock builds a queue for every declared output, linked or
            // not, and the renderer is absent on mobile and on a machine with no audio output.
#if MOBILE
            var audioTeeOutputs = 1;
#else
            var audioTeeOutputs = _audioOutput != null ? 2 : 1;
#endif
            _audioTee = new TeeBlock(audioTeeOutputs, MediaBlockPadMediaType.Audio);

            _pipeline.Connect(_videoSource.Output, _videoTee.Input);
            _pipeline.Connect(_audioSource.Output, _audioTee.Input);

            // add preview
            _pipeline.Connect(_videoTee.Outputs[0], _videoRenderer.Input);

#if !MOBILE
            if (_audioOutput != null)
            {
                _pipeline.Connect(_audioTee.Outputs[0], _audioOutput.Input);
            }
#endif

            // add video encoder
            _videoEncoder = new H264EncoderBlock(H264EncoderBlock.GetDefaultSettings());
            _pipeline.Connect(_videoTee.Outputs[1], _videoEncoder.Input);

            // add audio encoder
            _audioEncoder = new AACEncoderBlock(AACEncoderBlock.GetDefaultSettings());
            _pipeline.Connect(_audioTee.Outputs[audioTeeOutputs - 1], _audioEncoder.Input);

            // add sink
            var filename = GenerateFilename();
            var sinkSettings = new MP4SinkSettings(filename);
            _mp4Sink = new MP4SinkBlock(sinkSettings);

            _pipeline.Connect(_videoEncoder.Output, _mp4Sink.CreateNewInput(MediaBlockPadMediaType.Video));
            _pipeline.Connect(_audioEncoder.Output, _mp4Sink.CreateNewInput(MediaBlockPadMediaType.Audio));
        }

        /// <summary>
        /// Handles the bt start preview clicked event.
        /// </summary>
        private async void btStartPreview_Clicked(object? sender, EventArgs e)
        {
            try
            {
                // While the preview runs, the button pauses and resumes it; a running capture is
                // another mode, so the button switches to preview as before.
                if (_pipeline != null && _mp4Sink == null)
                {
                    if (_pipeline.State == PlaybackState.Play)
                    {
                        await _pipeline.PauseAsync();

                        btStartPreview.Text = "PREVIEW";
                        return;
                    }

                    if (_pipeline.State == PlaybackState.Pause)
                    {
                        await _pipeline.ResumeAsync();

                        btStartPreview.Text = "PAUSE";
                        return;
                    }
                }

                await StopAllAsync();
                btStartPreview.Text = "PREVIEW";
                btStartCapture.Text = "CAPTURE";

                CreateEngine();

                if (!await ConfigurePreviewAsync(true))
                {
                    await StopAllAsync();
                    return;
                }

                // start; false when a device cannot be opened (for example, camera access denied)
                if (!await _pipeline.StartAsync())
                {
                    await StopAllAsync();
                    await DisplayAlertAsync("Error", "Unable to start the preview", "OK");
                    return;
                }

                btStartPreview.Text = "PAUSE";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error starting preview: {ex.Message}");
                await StopAllAsync();
                await DisplayAlertAsync("Error", $"Failed to start preview: {ex.Message}", "OK");
                btStartPreview.Text = "PREVIEW";
                btStartCapture.Text = "CAPTURE";
            }
        }

        /// <summary>
        /// Handles the bt start capture clicked event.
        /// </summary>
        private async void btStartCapture_Clicked(object? sender, EventArgs e)
        {
            try
            {
                // While the capture runs, the button pauses and resumes it; a running preview is
                // another mode, so the button switches to capture as before.
                if (_pipeline != null && _mp4Sink != null)
                {
                    if (_pipeline.State == PlaybackState.Play)
                    {
                        await _pipeline.PauseAsync();

                        btStartCapture.Text = "CAPTURE";
                        return;
                    }

                    if (_pipeline.State == PlaybackState.Pause)
                    {
                        await _pipeline.ResumeAsync();

                        btStartCapture.Text = "PAUSE";
                        return;
                    }
                }

                await StopAllAsync();
                btStartPreview.Text = "PREVIEW";
                btStartCapture.Text = "CAPTURE";

                CreateEngine();

                if (!await ConfigurePreviewAsync(false))
                {
                    await StopAllAsync();
                    return;
                }

                ConfigureCapture();

                // start; false when a device cannot be opened (for example, camera access denied)
                if (!await _pipeline.StartAsync())
                {
                    await StopAllAsync();
                    await DisplayAlertAsync("Error", "Unable to start the capture", "OK");
                    return;
                }

                btStartCapture.Text = "PAUSE";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error starting capture: {ex.Message}");
                await StopAllAsync();
                await DisplayAlertAsync("Error", $"Failed to start capture: {ex.Message}", "OK");
                btStartCapture.Text = "CAPTURE";
                btStartPreview.Text = "PREVIEW";
            }
        }
    }
}

#if __IOS__ || __ANDROID__
#define MOBILE
#endif

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.IO;
using SysDebug = System.Diagnostics.Debug;
using System.Linq;
using System.Threading.Tasks;
using VisioForge.Core;
using VisioForge.Core.Helpers;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.Types;
using VisioForge.Core.Types.X.AudioEncoders;
using VisioForge.Core.Types.X.AudioRenderers;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoCapture;
using VisioForge.Core.VideoCaptureX;

#if __IOS__
using AVFoundation;
#endif

#if __IOS__
using Foundation;
#endif

#if __ANDROID__
using Android.Widget;
using Android.Content.PM;
using AndroidX.Core.Content;
using AndroidX.Core.App;
#endif

#if WINDOWS
using Windows.Media.Capture;
#endif

namespace SimpleCaptureUno;

public sealed partial class MainPage : Page
{
    private VideoCaptureCoreX? _core;

    private VideoCaptureDeviceInfo[]? _cameras;

    private int _cameraSelectedIndex = 0;

    private AudioCaptureDeviceInfo[]? _mics;

    private int _micSelectedIndex = 0;

    private AudioOutputDeviceInfo[]? _speakers;

    private int _speakerSelectedIndex = 0;

    private SolidColorBrush? _defaultButtonBackground;

    private bool _errorShown;

    private bool _fatalError;

    private bool _errorOpen;

    private bool _startCancelled;

    /// <summary>
    /// Interaction logic for the Uno Platform Simple Capture demo's MainPage.
    /// Demonstrates how to handle video capture across different platforms (Windows, Android, iOS, macOS) using a unified codebase.
    /// </summary>
    public MainPage()
    {
        this.InitializeComponent();

        Loaded += MainPage_Loaded;
        Unloaded += MainPage_Unloaded;
    }

    /// <summary>
    /// Handles the Unloaded event of the MainPage.
    /// Safely disposes of the video capture core and destroys the SDK to release resources.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
    private async void MainPage_Unloaded(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_core != null)
            {
                _core.OnError -= Core_OnError;
                await _core.StopAsync();
                _core.Dispose();
                _core = null;
            }
        }
        catch (Exception ex)
        {
            SysDebug.WriteLine($"Error during unload: {ex.Message}");
        }
        finally
        {
            VisioForgeX.DestroySDK();
        }
    }

#if __IOS__
    /// <summary>
    /// Asynchronously requests video and audio permissions on iOS.
    /// </summary>
    /// <returns>True if permissions are granted; otherwise, false.</returns>
    private async Task<bool> EnsureApplePermissionsAsync()
    {
        var cameraStatus = AVCaptureDevice.GetAuthorizationStatus(AVAuthorizationMediaType.Video);
        if (cameraStatus != AVAuthorizationStatus.Authorized)
        {
            var granted = await AVCaptureDevice.RequestAccessForMediaTypeAsync(AVAuthorizationMediaType.Video);
            if (!granted)
            {
                return false;
            }
        }

        var micStatus = AVCaptureDevice.GetAuthorizationStatus(AVAuthorizationMediaType.Audio);
        if (micStatus != AVAuthorizationStatus.Authorized)
        {
            var granted = await AVCaptureDevice.RequestAccessForMediaTypeAsync(AVAuthorizationMediaType.Audio);
            if (!granted)
            {
                return false;
            }
        }

        return true;
    }
#endif

#if __ANDROID__
    /// <summary>
    /// Asynchronously requests camera and microphone permissions on Android.
    /// </summary>
    /// <returns>True if permissions are granted; otherwise, false.</returns>
    private async Task<bool> EnsureAndroidPermissionsAsync()
    {
        var activity = ContextHelper.Current as Android.App.Activity;
        if (activity == null)
        {
            return false;
        }

        var cameraPermission = ContextCompat.CheckSelfPermission(activity, Android.Manifest.Permission.Camera);
        var micPermission = ContextCompat.CheckSelfPermission(activity, Android.Manifest.Permission.RecordAudio);

        if (cameraPermission != Permission.Granted || micPermission != Permission.Granted)
        {
            var permissions = new[]
            {
                Android.Manifest.Permission.Camera,
                Android.Manifest.Permission.RecordAudio
            };

            ActivityCompat.RequestPermissions(activity, permissions, 1);

            // Wait a bit for the permission dialog
            await Task.Delay(1000);

            cameraPermission = ContextCompat.CheckSelfPermission(activity, Android.Manifest.Permission.Camera);
            micPermission = ContextCompat.CheckSelfPermission(activity, Android.Manifest.Permission.RecordAudio);

            return cameraPermission == Permission.Granted && micPermission == Permission.Granted;
        }

        return true;
    }
#endif

#if WINDOWS
    /// <summary>
    /// Asynchronously ensures camera and microphone permissions on Windows.
    /// </summary>
    /// <returns>False when access is denied; true otherwise.</returns>
    private async Task<bool> EnsureWindowsPermissionsAsync()
    {
        try
        {
            var settings = new MediaCaptureInitializationSettings
            {
                StreamingCaptureMode = StreamingCaptureMode.AudioAndVideo
            };

            var mediaCapture = new MediaCapture();
            await mediaCapture.InitializeAsync(settings);
            mediaCapture.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (Exception ex)
        {
            // A missing microphone or a busy camera fails to initialize too, but access is not denied.
            SysDebug.WriteLine($"Windows permission check failed: {ex.Message}");
            return true;
        }
    }
#endif

    /// <summary>
    /// Updates the status label on the UI thread with a specified message and color.
    /// </summary>
    /// <param name="message">The status message to display.</param>
    /// <param name="color">The hex color string for the text color (default is green).</param>
    private void ShowStatus(string message, string color = "#00FF00")
    {
        SysDebug.WriteLine($"ShowStatus: {message}");
        
        DispatcherQueue.TryEnqueue(() =>
        {
            lblStatus.Text = message;
            lblStatus.Foreground = new SolidColorBrush(GetColorFromHex(color));
        });
    }

    private static Windows.UI.Color GetColorFromHex(string hex)
    {
        hex = hex.Replace("#", string.Empty);
        byte a = 255;
        byte r = Convert.ToByte(hex.Substring(0, 2), 16);
        byte g = Convert.ToByte(hex.Substring(2, 2), 16);
        byte b = Convert.ToByte(hex.Substring(4, 2), 16);
        return Windows.UI.Color.FromArgb(a, r, g, b);
    }

    /// <summary>
    /// Clears the status label message on the UI thread.
    /// </summary>
    private void HideStatus()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            lblStatus.Text = "";
        });
    }

    /// <summary>
    /// Handles the Loaded event of the MainPage.
    /// Initializes SDK, checks permissions, constructs the video capture core, and populates device lists.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
    private async void MainPage_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            _defaultButtonBackground = btStartCapture.Background as SolidColorBrush;

#if __IOS__
            var permissionsOk = await EnsureApplePermissionsAsync();
#elif __ANDROID__
            var permissionsOk = await EnsureAndroidPermissionsAsync();
#elif WINDOWS
            var permissionsOk = await EnsureWindowsPermissionsAsync();
#else
            var permissionsOk = true;
#endif
            if (!permissionsOk)
            {
                ShowStatus("Permissions required", "#FF0000");
                return;
            }

            await VisioForgeX.InitSDKAsync();

            // Create core object with IVideoView interface (VideoView implements IVideoView directly)
            _core = new VideoCaptureCoreX(videoView);

            // Add event handlers
            _core.OnError += Core_OnError;

            // Enumerate cameras
            _cameras = await DeviceEnumerator.Shared.VideoSourcesAsync();
            if (_cameras.Length > 0)
            {
                // Reset the indices with the labels so a reused page can't keep a stale device selection.
                _cameraSelectedIndex = 0;
                btCamera.Content = _cameras[0].DisplayName;
            }

            // Enumerate microphones and other audio sources
            _mics = await DeviceEnumerator.Shared.AudioSourcesAsync(null);
            if (_mics.Length > 0)
            {
                _micSelectedIndex = 0;
                btMic.Content = _mics[0].DisplayName;
            }

            // Enumerate audio outputs
            _speakers = await DeviceEnumerator.Shared.AudioOutputsAsync(null);
            if (_speakers.Length > 0)
            {
                _speakerSelectedIndex = 0;
                btSpeakers.Content = _speakers[0].DisplayName;
            }

#if __ANDROID__ || __IOS__
            // Select second camera if available for mobile platforms
            if (_cameras.Length > 1)
            {
                btCamera.Content = _cameras[1].DisplayName;
                _cameraSelectedIndex = 1;
            }

            // Start preview
            EnableButtons(false);
            await StartPreview();
            EnableButtons(true);
#else
            ShowStatus(_cameras.Length > 0 ? "Ready" : "No camera found", _cameras.Length > 0 ? "#00FF00" : "#FF0000");
#endif
        }
        catch (Exception ex)
        {
            SysDebug.WriteLine($"Error during initialization: {ex.Message}");
            ShowStatus("Init failed", "#FF0000");
            EnableButtons(true);
        }
    }

    /// <summary>
    /// Handles the OnError event of the video capture core.
    /// Logs error messages to the debug output.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="VisioForge.Core.Types.Events.ErrorsEventArgs"/> instance containing the error information.</param>
    private void Core_OnError(object? sender, VisioForge.Core.Types.Events.ErrorsEventArgs e)
    {
        SysDebug.WriteLine(e.Message);

        DispatcherQueue.TryEnqueue(async () =>
        {
            // Show the first error of a run and its first fatal error
            var firstFatal = e.IsFatal && !_fatalError;
            if (!_errorShown || firstFatal)
            {
                ShowError(e.Message);
            }

            // A fatal error stops the capture, so a recording is finalized
            if (firstFatal)
            {
                _fatalError = true;
                EnableButtons(false);
                await StopAllAsync();
                EnableButtons(true);
            }
        });
    }

    /// <summary>
    /// Disables the buttons while an operation runs. CAPTURE needs a running preview.
    /// </summary>
    private void EnableButtons(bool enabled)
    {
        btCamera.IsEnabled = enabled;
        btStartPreview.IsEnabled = enabled;
        btStartCapture.IsEnabled = enabled && _core?.State == PlaybackState.Play;
    }

    /// <summary>
    /// Shows an error message box, or the error line when a box is already open.
    /// </summary>
    private async void ShowError(string message)
    {
        _errorShown = true;
        if (_errorOpen)
        {
            // Only one box can be open
            lblError.Text = message;
            lblError.Visibility = Visibility.Visible;
            return;
        }

        _errorOpen = true;
        await new ContentDialog
        {
            Title = "Error",
            Content = message,
            CloseButtonText = "OK",
            XamlRoot = XamlRoot
        }.ShowAsync();
        _errorOpen = false;
    }

    /// <summary>
    /// Asynchronously stops the current video capture session.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    private async Task StopAllAsync()
    {
        if (_core == null)
        {
            return;
        }

        // Finish a running recording first
        var recording = (string)btStartCapture.Content == "STOP";
        var filename = recording ? await StopCaptureAsync() : null;

        if (_core != null)
        {
            await _core.StopAsync();
        }

        btStartPreview.Content = "PREVIEW";
        if (recording)
        {
            await SaveRecordingAsync(filename);
        }
        else
        {
            ShowStatus("Stopped");
        }
    }

#if __IOS__
    /// <summary>
    /// Adds the recorded video file to the iOS Photos library.
    /// </summary>
    /// <param name="filePath">The path to the video file.</param>
    private void AddVideoToPhotosLibrary(string filePath)
    {
        var fileUrl = NSUrl.FromFilename(filePath);

        Photos.PHPhotoLibrary.RequestAuthorization(Photos.PHAccessLevel.AddOnly, status =>
        {
            if (status == Photos.PHAuthorizationStatus.Authorized)
            {
                Photos.PHPhotoLibrary.SharedPhotoLibrary.PerformChanges(() =>
                {
                    Photos.PHAssetChangeRequest.FromVideo(fileUrl);
                }, (success, error) =>
                {
                    if (success)
                    {
                        Console.WriteLine("Video saved to Photos library.");
                    }
                    else
                    {
                        Console.WriteLine($"Error saving video: {error?.LocalizedDescription}");
                    }
                });
            }
        });
    }
#endif

    /// <summary>
    /// Asynchronously stops the active recording.
    /// </summary>
    /// <returns>The path of the finished file, or null when the recording was not finished.</returns>
    private async Task<string?> StopCaptureAsync()
    {
        if (_core == null) return null;

        SysDebug.WriteLine("Stop capture");
        
        string? filename = null;
        var output = _core.Outputs_Get(0);
        filename = output?.GetFilename();
        
        btStartCapture.Background = _defaultButtonBackground;
        btStartCapture.Content = "CAPTURE";

        return await _core.StopCaptureAsync(0) ? filename : null;
    }

    /// <summary>
    /// Saves the finished recording to the photo library on mobile platforms and shows its path.
    /// </summary>
    /// <param name="filename">The path of the finished file, or null when the recording was not finished.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    private async Task SaveRecordingAsync(string? filename)
    {
        if (filename == null)
        {
            ShowStatus("The recording was not finished", "#FF0000");
            return;
        }

#if __ANDROID__ || __IOS__
        try
        {
            await PhotoGalleryHelper.AddVideoToGalleryAsync(filename);
        }
        catch (Exception ex)
        {
            // The recording is already safe on disk; report the failed gallery copy instead of a crash.
            SysDebug.WriteLine($"Error saving video: {ex}");
            ShowStatus("Failed to save video to the gallery", "#FF0000");
            return;
        }
#endif
        ShowStatus($"Saved: {filename}");
    }

    /// <summary>
    /// Handles the Click event of the Camera button.
    /// Cycles through available camera devices and restarts the preview.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
    private async void btCamera_Clicked(object sender, RoutedEventArgs e)
    {
        if (_cameras == null || _cameras.Length < 2)
        {
            return;
        }

        _cameraSelectedIndex++;

        if (_cameraSelectedIndex >= _cameras.Length)
        {
            _cameraSelectedIndex = 0;
        }

        btCamera.Content = _cameras[_cameraSelectedIndex].DisplayName;

#if __ANDROID__ || __IOS__
        EnableButtons(false);
        await StopAllAsync();
        await StartPreview();
        EnableButtons(true);
#endif
    }

    /// <summary>
    /// Handles the Click event of the Microphone button.
    /// Cycles through available audio input devices.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
    private void btMic_Clicked(object sender, RoutedEventArgs e)
    {
        if (_mics == null || _mics.Length < 2)
        {
            return;
        }

        _micSelectedIndex++;

        if (_micSelectedIndex >= _mics.Length)
        {
            _micSelectedIndex = 0;
        }

        btMic.Content = _mics[_micSelectedIndex].DisplayName;
    }

    /// <summary>
    /// Handles the Click event of the Speakers button.
    /// Cycles through available audio output devices.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
    private void btSpeakers_Clicked(object sender, RoutedEventArgs e)
    {
        if (_speakers == null || _speakers.Length < 2)
        {
            return;
        }

        _speakerSelectedIndex++;

        if (_speakerSelectedIndex >= _speakers.Length)
        {
            _speakerSelectedIndex = 0;
        }

        btSpeakers.Content = _speakers[_speakerSelectedIndex].DisplayName;
    }

    /// <summary>
    /// Configures and starts the camera preview with the selected devices.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    private async Task StartPreview()
    {
        if (_core == null) return;

        if (_core.State == PlaybackState.Play || _core.State == PlaybackState.Pause)
        {
            return;
        }

        // audio output
#if MOBILE
        _core.Audio_Play = false;
#else
        if (_speakers != null && _speakers.Length > 0)
        {
            _core.Audio_OutputDevice = new AudioRendererSettings(_speakers[_speakerSelectedIndex]);
            _core.Audio_Play = true;
        }
#endif

        // video source
        VideoCaptureDeviceSourceSettings? videoSourceSettings = null;

        var deviceName = btCamera.Content?.ToString();
        if (!string.IsNullOrEmpty(deviceName))
        {
            var device = (await DeviceEnumerator.Shared.VideoSourcesAsync()).FirstOrDefault(x => x.DisplayName == deviceName);
            if (device != null)
            {
                var formatItem = device.GetHDVideoFormatAndFrameRate(out var frameRate);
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

        _core.Video_Source = videoSourceSettings;

        if (videoSourceSettings == null)
        {
            ShowStatus("Camera error", "#FF0000");
            return;
        }

        // audio source
        IVideoCaptureBaseAudioSourceSettings? audioSourceSettings = null;

        var micName = btMic.Content?.ToString();
        if (!string.IsNullOrEmpty(micName))
        {
            var device = (await DeviceEnumerator.Shared.AudioSourcesAsync()).FirstOrDefault(x => x.DisplayName == micName);
            if (device != null)
            {
                var formatItem = device.GetDefaultFormat();
                if (formatItem != null)
                {
                    audioSourceSettings = device.CreateSourceSettingsVC(formatItem);
                }
            }
        }

        _core.Audio_Source = audioSourceSettings;

        // configure capture
        _core.Audio_Record = true;

        _core.Outputs_Clear();
        _core.Outputs_Add(new MP4Output(GenerateFilename(), H264EncoderBlock.GetDefaultSettings(), new MP3EncoderSettings()), false);

        // start
        _errorShown = false;
        _fatalError = false;
        _startCancelled = false;
        lblError.Visibility = Visibility.Collapsed;

        // The button stays on during the start and cancels it
        btStartPreview.Content = "STOP";
        btStartPreview.IsEnabled = true;
        if (!await _core.StartAsync() || _fatalError)
        {
            await StopAllAsync();
            if (!_errorShown && !_startCancelled)
            {
                ShowError("Unable to start the preview");
            }

            return;
        }

        ShowStatus("Preview");
    }

    /// <summary>
    /// Generates a unique filename for the recording based on the platform and current time.
    /// </summary>
    /// <returns>The full path to the generated filename.</returns>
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
            
            filename = Path.Combine(moviesDir?.AbsolutePath ?? context.FilesDir!.AbsolutePath, 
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
#elif __IOS__
        var filename = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "..",
            "Library", $"{now.Hour}_{now.Minute}_{now.Second}.mp4");
#else
        var filename = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), $"{now.Hour}_{now.Minute}_{now.Second}.mp4");
#endif

        return filename;
    }

    /// <summary>
    /// Handles the Click event of the Start/Stop Preview button.
    /// Toggles the camera preview state.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
    private async void btStartPreview_Clicked(object sender, RoutedEventArgs e)
    {
        if (_core == null)
        {
            return;
        }

        EnableButtons(false);

        if ((string)btStartPreview.Content == "STOP")
        {
            _startCancelled = true;
            await StopAllAsync();
        }
        else
        {
            await StartPreview();
        }

        EnableButtons(true);
    }

    /// <summary>
    /// Handles the Click event of the Start/Stop Capture button.
    /// Starts recording to a file or stops the current recording.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
    private async void btStartCapture_Clicked(object sender, RoutedEventArgs e)
    {
        if (_core == null || _core.State != PlaybackState.Play)
        {
            return;
        }

        EnableButtons(false);

        var currentBrush = btStartCapture.Background as SolidColorBrush;
        if (currentBrush == null || currentBrush.Color != Microsoft.UI.Colors.Red)
        {
            SysDebug.WriteLine("Start capture");
            _errorShown = false;
            if (!await _core.StartCaptureAsync(0, GenerateFilename()))
            {
                if (!_errorShown)
                {
                    ShowError("Unable to start the capture");
                }
            }
            else if (!_fatalError)
            {
                btStartCapture.Background = new SolidColorBrush(Microsoft.UI.Colors.Red);
                btStartCapture.Content = "STOP";
                ShowStatus("Recording", "#FF0000");
            }
        }
        else
        {
            await SaveRecordingAsync(await StopCaptureAsync());
        }

        EnableButtons(true);
    }
}

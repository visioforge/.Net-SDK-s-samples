using System.Diagnostics;
using AVFoundation;
using AVKit;
#if !__TVOS__
using Photos;
#endif
using VisioForge.Core;
using VisioForge.Core.GStreamer.OpenGL;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.OpenGL;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoProcessing;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.UI.Apple;
using Timer = System.Timers.Timer;

namespace MediaPlayer;

/// <summary>
/// The application delegate.
/// </summary>
[Register("AppDelegate")]
public class AppDelegate : UIApplicationDelegate
{
    /// <summary>
    /// The pipeline.
    /// </summary>
    private MediaBlocksPipeline _pipeline;

    /// <summary>
    /// The source.
    /// </summary>
    private UniversalSourceBlock _source;

    /// <summary>
    /// The video renderer.
    /// </summary>
    private VideoRendererBlock _videoRenderer;

    /// <summary>
    /// The audio renderer.
    /// </summary>
    private MediaBlock _audioRenderer;

    /// <summary>
    /// The video view.
    /// </summary>
    private VideoViewSampleBuffer _videoView;

    /// <summary>
    /// The Picture in Picture controller of the current pipeline; null where Picture in Picture is not supported.
    /// </summary>
    private AVPictureInPictureController _pip;

    /// <summary>
    /// The custom view controller.
    /// </summary>
    private CustomViewController _vc;

#if !__TVOS__
    /// <summary>
    /// The seeking flag.
    /// </summary>
    private volatile bool _isSeeking;
#endif

    /// <summary>
    /// The position timer.
    /// </summary>
    private System.Timers.Timer _tmPosition = new Timer(1000);

    public override UIWindow? Window { get; set; }

        /// <summary>
        /// Show message.
        /// </summary>
    private void ShowMessage(string message)
    {
        var alert = new UIAlertController
        {
            Title = "Error",
            Message = message
        };
        alert.AddAction(UIAlertAction.Create("OK", UIAlertActionStyle.Default, null));
        Window?.RootViewController?.PresentViewController(alert, true, null);
    }

    /// <summary>
    /// Builds the UI into the window of the connecting scene. Called from <c>SceneDelegate.WillConnect</c>.
    /// </summary>
    /// <param name="window">The window created for the scene.</param>
    public void SetupWindow(UIWindow window)
    {
        Window = window;

        _vc = new CustomViewController(Window);

        // Install the VC into the window first; its view hierarchy (and VideoView) is built in ViewDidLoad.
        Window.RootViewController = _vc;
        Window.MakeKeyAndVisible();

        // Make sure ViewDidLoad has run: it creates the buttons and the VideoView used below.
        _vc.LoadViewIfNeeded();

#if !__TVOS__
        _vc.SelectButton.TouchUpInside += (sender, args) => _vc.OpenFilePicker();
#endif

        // Picture in Picture keeps playing outside the app only with the Playback audio session category.
        AVAudioSession.SharedInstance().SetCategory(AVAudioSessionCategory.Playback);

        _vc.PipButton.Enabled = false;
        _vc.PipButton.TouchUpInside += (sender, args) =>
        {
            if (_pip == null)
            {
                return;
            }

            if (_pip.PictureInPictureActive)
            {
                _pip.StopPictureInPicture();
            }
            else
            {
                _pip.StartPictureInPicture();
            }
        };

        _vc.PlayButton.TouchUpInside += async (sender, args) =>
        {
            if (_pipeline != null)
            {
                await StopAllAsync();
                _vc.SetPlaying(false);
            }
            else
            {
                var uri = _vc.GetURL();
                if (uri == null)
                {
                    ShowMessage("Please select a file first.");
                    return;
                }

                await StopAllAsync();
                await CreateEngineAsync();

                // The view creates the controller for the layer it renders into; null where the device has no PiP.
                _pip = _videoView.CreatePictureInPictureController(_pipeline);
#if __IOS__ && !__MACCATALYST__
                if (_pip != null)
                {
                    _pip.CanStartPictureInPictureAutomaticallyFromInline = true;
                }
#endif
                _vc.PipButton.Enabled = _pip != null;

                await _pipeline.StartAsync();
                _tmPosition.Start();
                _vc.SetPlaying(true);
            }
        };
        
#if !__TVOS__
        _vc.PositionSlider.ValueChanged += async (sender, args) =>
        {
            if (_pipeline == null)
            {
                return;
            }

            if (_isSeeking)
            {
                return;
            }

            _isSeeking = true;
            await _pipeline.Position_SetAsync(TimeSpan.FromSeconds(_vc.PositionSlider.Value), seekToKeyframe: true);
            _isSeeking = false;
        };

        RequestPhotoLibraryPermissions((status) =>
        {
            if (status == PHAuthorizationStatus.Authorized)
            {
                // The app has permission to access the photo library
                // Proceed with saving the video or other tasks
            }
            else
            {
                // Handle the case where permission is denied
            }
        });
#endif

        // ViewDidLoad has already run (see above), so VideoView is set.
        _videoView = _vc.VideoView ?? throw new InvalidOperationException(
            "CustomViewController.VideoView is null after LoadViewIfNeeded — video view not configured in ViewDidLoad.");

        VisioForgeX.InitSDK();

#if !__TVOS__
        _tmPosition.Elapsed += async (sender, e) => await UpdatePositionAsync();
#endif
    }

#if !__TVOS__
        /// <summary>
        /// Update position async.
        /// </summary>
    private async Task UpdatePositionAsync()
    {
        if (_pipeline == null || _isSeeking)
        {
            return;
        }

        var position = await _pipeline.Position_GetAsync();
        UIApplication.SharedApplication.InvokeOnMainThread(() =>
        {
            _vc.PositionSlider.Value = (float)position.TotalSeconds;
        });
    }

        /// <summary>
        /// Request photo library permissions.
        /// </summary>
    private void RequestPhotoLibraryPermissions(Action<PHAuthorizationStatus> completionHandler)
    {
        PHPhotoLibrary.RequestAuthorization((status) => { completionHandler(status); });
    }
#endif

        /// <summary>
        /// Stop all async.
        /// </summary>
    private async Task StopAllAsync()
    {
        if (_pipeline == null || _pipeline.State == PlaybackState.Free)
        {
            return;
        }

        _tmPosition.Stop();

        // The controller plays through this pipeline: close the floating window before the pipeline goes.
        // OnStop calls this from a pipeline thread, and UIKit is main-thread only.
        var pip = _pip;
        _pip = null;
        UIApplication.SharedApplication.InvokeOnMainThread(() =>
        {
            pip?.StopPictureInPicture();
            _vc.PipButton.Enabled = false;
        });

        if (_pipeline != null)
        {
            await _pipeline.StopAsync(force: true);
            await _pipeline.DisposeAsync();
            _pipeline = null;
        }
    }

        /// <summary>
        /// Create engine async.
        /// </summary>
    private async Task CreateEngineAsync()
    {
        if (_pipeline != null)
        {
            await _pipeline.StopAsync();
            await _pipeline.DisposeAsync();
        }

        _pipeline = new MediaBlocksPipeline();

        _pipeline.OnError += pipeline_OnError;
#if !__TVOS__
        _pipeline.OnStart += pipeline_OnStart;
#endif
        _pipeline.OnStop += pipeline_OnStop;

        var sourceSettings = await UniversalSourceSettings.CreateAsync(_vc.GetURL());
        _source = new UniversalSourceBlock(sourceSettings);

        bool isVideo = sourceSettings.GetInfo().VideoStreams.Count > 0;
        bool isAudio = sourceSettings.GetInfo().AudioStreams.Count > 0;

        if (isVideo)
        {
            _videoRenderer = new VideoRendererBlock(_pipeline, _videoView) { IsSync = true };

            _pipeline.Connect(_source.VideoOutput, _videoRenderer.Input);
        }

        if (isAudio)
        {
            _audioRenderer = new AudioRendererBlock() { IsSync = true };
            _pipeline.Connect(_source.AudioOutput, _audioRenderer.Input);
        }
    }

        /// <summary>
        /// Pipeline on stop.
        /// </summary>
    private async void pipeline_OnStop(object sender, StopEventArgs e)
    {
        try
        {
            await StopAllAsync();

            // run in UI thread
            UIApplication.SharedApplication.InvokeOnMainThread(() =>
            {
#if !__TVOS__
                _vc.PositionSlider.Value = 0;
#endif
                _vc.SetPlaying(false);
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

        /// <summary>
        /// Pipeline on error.
        /// </summary>
    private void pipeline_OnError(object sender, VisioForge.Core.Types.Events.ErrorsEventArgs e)
    {
        Debug.WriteLine(e.Message);
    }

#if !__TVOS__
        /// <summary>
        /// Handles the pipeline on start event.
        /// </summary>
    private async void pipeline_OnStart(object sender, EventArgs e)
    {
        // Snapshot _pipeline so a concurrent teardown that nulls the field after our
        // check doesn't NRE at the await. We deliberately await DurationAsync OUTSIDE
        // InvokeOnMainThread: passing an async lambda there was async-void — if the
        // pipeline was disposed between the null-check and the await, the resulting
        // ObjectDisposedException escaped the outer try/catch (which only wrapped
        // scheduling) and crashed the app. Here the try/catch around the await catches
        // ODE, and only the synchronous UI assignment is marshalled to the main thread.
        var pipeline = _pipeline;
        if (pipeline == null)
        {
            return;
        }

        try
        {
            var duration = (float)(await pipeline.DurationAsync()).TotalSeconds;
            UIApplication.SharedApplication.InvokeOnMainThread(() =>
            {
                if (_vc != null && _vc.PositionSlider != null)
                {
                    _vc.PositionSlider.MaxValue = duration;
                }
            });
        }
        catch (ObjectDisposedException)
        {
            // Pipeline was disposed between the snapshot and DurationAsync — nothing to do.
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }
#endif
}
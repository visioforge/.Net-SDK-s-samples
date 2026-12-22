using System.Diagnostics;
using ObjCRuntime;
using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.UI.Apple;

namespace SimpleMediaPlayerMBMac;

/// <summary>
/// The view controller.
/// </summary>
public partial class ViewController : NSViewController
{
    /// <summary>
    /// The audio renderer.
    /// </summary>
    private AudioRendererBlock _audioRenderer;

    /// <summary>
    /// The pipeline.
    /// </summary>
    private MediaBlocksPipeline _pipeline;

    /// <summary>
    /// The universal source.
    /// </summary>
    private UniversalSourceBlock _source;

    /// <summary>
    /// The position timer.
    /// </summary>
    private Timer _timer;

    /// <summary>
    /// Indicates whether the timer is currently processing an update.
    /// </summary>
    private bool _timerFlag;

    /// <summary>
    /// The video renderer.
    /// </summary>
    private VideoRendererBlock _videoRenderer;

    /// <summary>
    /// The video view.
    /// </summary>
    private VideoView _videoView;

    protected ViewController(NativeHandle handle) : base(handle)
    {
        // This constructor is required if the view controller is loaded from a xib or a storyboard.
        // Do not put any initialization here, use ViewDidLoad instead.
    }

    public override NSObject RepresentedObject
    {
        get => base.RepresentedObject;
        set => base.RepresentedObject = value;
        // Update the view, if already loaded.
    }

        /// <summary>
        /// View did load.
        /// </summary>
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();

        _videoView = new VideoView(new CGRect(0, 0, videoViewHost.Bounds.Width, videoViewHost.Bounds.Height));
        videoViewHost.AddSubview(_videoView);

        VisioForgeX.InitSDK();

        edFilename.StringValue = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "video.mp4");

        _timer = new Timer(OnTimer);
    }

        /// <summary>
        /// On timer.
        /// </summary>
    public async void OnTimer(object stateInfo)
    {
        try
        {
            if (_pipeline == null) return;

            _timerFlag = true;

            var position = await _pipeline.Position_GetAsync();
            var duration = await _pipeline.DurationAsync();

            InvokeOnMainThread(() =>
            {
                slPosition.MaxValue = duration.TotalSeconds;


                if (slPosition.MaxValue >= position.TotalSeconds) slPosition.DoubleValue = position.TotalSeconds;
            });

            _timerFlag = false;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

        /// <summary>
        /// Show message.
        /// </summary>
    private void ShowMessage(string text)
    {
        InvokeOnMainThread(async () =>
        {
            var alert = new NSAlert
            {
                AlertStyle = NSAlertStyle.Informational,
                InformativeText = text,
                MessageText = "Message"
            };
            alert.RunModal();
        });
    }

        /// <summary>
        /// Start async.
        /// </summary>
    private async Task StartAsync()
    {
        if (View.Window.Delegate == null)
        {
            View.Window.Delegate = new CustomWindowDelegate();
        }

        if (!File.Exists(edFilename.StringValue))
        {
            Debug.WriteLine("Input file is not found!");
            return;
        }

        var sourceSettings = await UniversalSourceSettings.CreateAsync(edFilename.StringValue);
        if (sourceSettings == null)
        {
            Debug.WriteLine("Unable to create source!");
            return;
        }

        await StopAsync();

        _pipeline = new MediaBlocksPipeline();

        _source = new UniversalSourceBlock(sourceSettings);

        if (sourceSettings.RenderVideo)
        {
            _videoRenderer = new VideoRendererBlock(_pipeline, _videoView);
            _pipeline.Connect(_source.VideoOutput, _videoRenderer.Input);
        }

        if (sourceSettings.RenderAudio && _source.AudioOutput != null)
        {
            _audioRenderer = new AudioRendererBlock();
            _pipeline.Connect(_source.AudioOutput, _audioRenderer.Input);
        }

        await _pipeline.StartAsync();

        _timer.Change(0, 1000);
    }

        /// <summary>
        /// Stop async.
        /// </summary>
    private async Task StopAsync()
    {
        _timer.Change(Timeout.Infinite, Timeout.Infinite);

        if (_pipeline == null) return;

        await _pipeline.StopAsync();
        await _pipeline.DisposeAsync();

        _pipeline = null;
    }

    /// <summary>
    /// Handles the Click event of the btStart button.
    /// </summary>
    partial void btStart_Click(NSObject sender)
    {
        InvokeOnMainThread(async () =>
        {
            var button = (NSButton)sender;
            button.Enabled = false;
            try
            {
                await StartAsync();
            }
            finally
            {
                button.Enabled = true;
            }
        });
    }

    /// <summary>
    /// Handles the Click event of the btStop button.
    /// </summary>
    partial void btStop_Click(NSObject sender)
    {
        InvokeOnMainThread(async () => { await StopAsync(); });
    }

    /// <summary>
    /// Handles the Click event of the btOpen button.
    /// </summary>
    partial void btOpen_Click(NSObject sender)
    {
        var dlg = NSOpenPanel.OpenPanel;
        dlg.CanChooseFiles = true;
        dlg.CanChooseDirectories = false;
        dlg.AllowedFileTypes = new[] { "mp4", "mov", "webm", "mkv", "mp3", "m4a", "ogg", "wav" };

        if (dlg.RunModal() == 1)
        {
            // Nab the first file
            var url = dlg.Urls[0].Path;

            if (url != null) edFilename.StringValue = url;
        }
    }

    /// <summary>
    /// Handles the change event of the slPosition slider.
    /// </summary>
    partial void slPositionChanged(NSObject sender)
    {
        var value = (sender as NSSlider).FloatValue;

        InvokeOnMainThread(async () =>
        {
            if (!_timerFlag && _pipeline != null) await _pipeline.Position_SetAsync(TimeSpan.FromSeconds(value));
        });
    }
}

/// <summary>
/// Custom Window delegate to close the SDK
/// </summary>
public class CustomWindowDelegate : NSWindowDelegate
{
        /// <summary>
        /// Window should close.
        /// </summary>
    public override bool WindowShouldClose(NSObject sender)
    {
        // Pipeline teardown happens in ViewController.StopAllAsync/Dispose — this
        // delegate only tears down the SDK itself because it has no reference to
        // the owning ViewController.
        VisioForgeX.DestroySDK();

        // Return true to allow the window to close, false to cancel.
        return true;
    }
}

using System.ComponentModel;
using System.Windows;
using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.Decklink;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.X.Decklink;

namespace DecklinkCaptureWpf;

public partial class MainWindow : Window
{
    private MediaBlocksPipeline _pipeline;

    private DecklinkVideoSourceInfo[] _inputs;

    public MainWindow()
    {
        InitializeComponent();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await VisioForgeX.InitSDKAsync();

        // One entry per input: a card with several connectors lists each of them
        _inputs = await DecklinkVideoSourceBlock.GetDevicesAsync();
        foreach (var input in _inputs)
            cbInput.Items.Add(input.Name);

        if (cbInput.Items.Count > 0) cbInput.SelectedIndex = 0;

        IsEnabled = true;
    }

    private async void btStart_Click(object sender, RoutedEventArgs e)
    {
        if (cbInput.SelectedIndex < 0)
        {
            Title = "No DeckLink input";
            return;
        }

        Title = "DeckLink Capture";
        IsEnabled = false; // no clicks until it has started; Window_Closing waits too

        _pipeline = new MediaBlocksPipeline();

        // Show SDK errors in the title bar
        _pipeline.OnError += (_, args) => Dispatcher.InvokeAsync(() => Title = args.Message);

        // Video and the audio embedded in the same signal, from one input
        var input = _inputs[cbInput.SelectedIndex];
        // No mode set: the card detects the format of the signal. The SDK drops its no-signal
        // frames until then; DropNoSignalFrames also drops them after a later signal loss
        var videoSettings = new DecklinkVideoSourceSettings(input)
        {
            DropNoSignalFrames = true
        };
        // The same card as the video: with several cards the device number alone can open another one
        var audioSettings = new DecklinkAudioSourceSettings(input.DeviceNumber)
        {
            PersistentID = videoSettings.PersistentID
        };
        var source = new DecklinkVideoAudioSourceBlock(videoSettings, audioSettings);

        // The video goes to the preview and to the file through a tee
        var tee = new TeeBlock(2, MediaBlockPadMediaType.Video);
        var preview = new VideoRendererBlock(_pipeline, VideoView1);

        // H.264 video and AAC audio with the default settings
        var mp4 = new MP4OutputBlock(edFilename.Text);

        _pipeline.Connect(source.VideoOutput, tee.Input);
        _pipeline.Connect(tee.Outputs[0], preview.Input);
        _pipeline.Connect(tee.Outputs[1], mp4.CreateNewInput(MediaBlockPadMediaType.Video));
        _pipeline.Connect(source.AudioOutput, mp4.CreateNewInput(MediaBlockPadMediaType.Audio));

        var started = await _pipeline.StartAsync();
        if (!started) await StopAsync();

        btStart.IsEnabled = !started;
        btStop.IsEnabled = started;
        IsEnabled = true;
    }

    private async Task StopAsync()
    {
        // Stopping finishes the MP4 file
        await _pipeline.StopAsync();
        await _pipeline.DisposeAsync();
        _pipeline = null;
    }

    private async void btStop_Click(object sender, RoutedEventArgs e)
    {
        IsEnabled = false;
        await StopAsync();
        btStop.IsEnabled = false;
        btStart.IsEnabled = true;
        IsEnabled = true;
    }

    private async void Window_Closing(object sender, CancelEventArgs e)
    {
        if (IsEnabled && _pipeline == null)
        {
            VisioForgeX.DestroySDK();
            return;
        }

        e.Cancel = true; // busy, or still recording: stop first
        if (!IsEnabled) return; // loading, starting or stopping: close again after
        IsEnabled = false;

        await StopAsync();

        IsEnabled = true;
        await Dispatcher.InvokeAsync(Close); // not Close(): WPF throws inside Closing
    }
}

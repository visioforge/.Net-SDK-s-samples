using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SkiaSharp;
using VisioForge.Core;
using VisioForge.Core.MediaInfoReaderX;

namespace ExtractFramesWpf;

public class Frame
{
    public TimeSpan Position { get; init; }

    public string Time => Position.ToString(@"hh\:mm\:ss\.fff");

    public byte[] Png { get; init; }

    public BitmapImage Thumbnail { get; init; }
}

public partial class MainWindow : Window
{
    private readonly ObservableCollection<Frame> _frames = new();

    private readonly CancellationTokenSource _cts = new();

    public MainWindow()
    {
        InitializeComponent();
        lbFrames.ItemsSource = _frames;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await VisioForgeX.InitSDKAsync();
        btExtract.IsEnabled = true;

        // The window was closed while the SDK loaded
        if (_cts.IsCancellationRequested)
        {
            Close();
        }
    }

    private void btBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Video files|*.mp4;*.mkv;*.mov;*.avi;*.webm|All files|*.*" };
        if (dialog.ShowDialog() == true)
        {
            edFile.Text = dialog.FileName;
        }
    }

    private async void btExtract_Click(object sender, RoutedEventArgs e)
    {
        btExtract.IsEnabled = false;
        btSaveAll.IsEnabled = false;
        btSave.IsEnabled = false;
        _frames.Clear();
        imgPreview.Source = null;

        await ExtractAsync(edFile.Text, (int)slCount.Value, _cts.Token);

        btExtract.IsEnabled = true;
        btSaveAll.IsEnabled = _frames.Count > 0;

        // The window was closed during the extraction
        if (_cts.IsCancellationRequested)
        {
            Close();
        }
    }

    private async Task ExtractAsync(string file, int count, CancellationToken token)
    {
        if (!File.Exists(file))
        {
            lbStatus.Text = "Pick a video file first.";
            return;
        }

        // The file's length, to spread the frames evenly over it
        var reader = new MediaInfoReaderX();
        if (!await reader.OpenAsync(file) || reader.Info.VideoStreams.Count == 0)
        {
            lbStatus.Text = "No video stream in this file.";
            return;
        }

        var duration = reader.Info.VideoStreams[0].Duration;
        if (duration == TimeSpan.Zero)
        {
            lbStatus.Text = "The file does not say how long it is.";
            return;
        }

        for (var i = 0; i < count && !token.IsCancellationRequested; i++)
        {
            // The middle of each of the count equal parts of the video
            var position = duration * (i + 0.5) / count;
            lbStatus.Text = $"Extracting frame {i + 1} of {count}...";

            // Decoding takes a moment: keep it off the UI thread
            var png = await Task.Run(() =>
            {
                using var bitmap = MediaInfoReaderX.GetFileSnapshotSKBitmap(file, position, cancellationToken: token);
                if (bitmap == null)
                {
                    return null;
                }

                using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
                return data.ToArray();
            });

            if (png != null)
            {
                _frames.Add(new Frame { Position = position, Png = png, Thumbnail = LoadImage(png, 320) });
            }
        }

        lbStatus.Text = $"{_frames.Count} frames extracted.";
    }

    // decodeWidth 0 decodes the full frame
    private static BitmapImage LoadImage(byte[] png, int decodeWidth = 0)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = decodeWidth;
        image.StreamSource = new MemoryStream(png);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private void lbFrames_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var frame = lbFrames.SelectedItem as Frame;
        imgPreview.Source = frame == null ? null : LoadImage(frame.Png);
        btSave.IsEnabled = frame != null;
    }

    private void btSave_Click(object sender, RoutedEventArgs e)
    {
        var frame = (Frame)lbFrames.SelectedItem;
        var dialog = new SaveFileDialog { Filter = "PNG image|*.png", FileName = FileName(frame) };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            File.WriteAllBytes(dialog.FileName, frame.Png);
            lbStatus.Text = $"Saved {dialog.FileName}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lbStatus.Text = ex.Message;
        }
    }

    private void btSaveAll_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            foreach (var frame in _frames)
            {
                File.WriteAllBytes(Path.Combine(dialog.FolderName, FileName(frame)), frame.Png);
            }

            lbStatus.Text = $"{_frames.Count} frames saved to {dialog.FolderName}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lbStatus.Text = ex.Message;
        }
    }

    private static string FileName(Frame frame) => $"frame-{frame.Position:hh\\-mm\\-ss\\-fff}.png";

    private void Window_Closing(object sender, CancelEventArgs e)
    {
        // Extract is disabled while the SDK loads and while frames are extracted:
        // stop the extraction, and the window closes once it has finished
        if (!btExtract.IsEnabled)
        {
            _cts.Cancel();
            e.Cancel = true;
            return;
        }

        VisioForgeX.DestroySDK();
    }
}

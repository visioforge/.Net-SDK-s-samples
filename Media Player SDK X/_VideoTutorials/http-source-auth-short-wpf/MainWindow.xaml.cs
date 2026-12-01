using System.ComponentModel;
using System.Windows;
using VisioForge.Core;
using VisioForge.Core.MediaPlayerX;
using VisioForge.Core.Types.X.Sources;

namespace HttpSourceAuthShort;

public partial class MainWindow : Window
{
    private MediaPlayerCoreX _player;

    private bool _ready;

    public MainWindow()
    {
        InitializeComponent();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await VisioForgeX.InitSDKAsync();

        // Answers 401 Unauthorized without the token
        var http = new HTTPSourceSettings(
            new Uri("http://localhost:8080/live.ts"));
        http.ExtraHeaders["Authorization"] =
            "Bearer demo-token";

        _player = new(VideoView1);
        _player.OnError += (_, e) =>
            Dispatcher.InvokeAsync(() =>
                MessageBox.Show(e.Message));

        if (await _player.OpenAsync(http))
            await _player.PlayAsync();

        _ready = true;
    }

    private void Window_Closing(object sender, CancelEventArgs e)
    {
        if (!_ready)
        {
            e.Cancel = true; // still opening
            return;
        }

        _player?.Dispose();
        VisioForgeX.DestroySDK();
    }
}

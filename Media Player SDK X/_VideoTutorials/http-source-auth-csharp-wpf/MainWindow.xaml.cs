using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using VisioForge.Core;
using VisioForge.Core.MediaPlayerX;
using VisioForge.Core.Types;
using VisioForge.Core.Types.X.Sources;

namespace HttpSourceAuthWpf;

public partial class MainWindow : Window
{
    private MediaPlayerCoreX _player;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    // The source opened as a live stream: the label shows "live" instead of a duration
    private bool _live;

    public MainWindow()
    {
        InitializeComponent();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await VisioForgeX.InitSDKAsync();

        _player = new MediaPlayerCoreX(VideoView1);

        // A refused request (401 Unauthorized, 403, 404) or a server that does not answer arrives here;
        // the player keeps the stream open for a retry, so Stop stays enabled
        _player.OnError += (_, args) => Dispatcher.InvokeAsync(() => edLog.AppendText(args.Message + Environment.NewLine));

        // Raised by StopAsync and at the end of a file
        _player.OnStop += (_, _) => Dispatcher.InvokeAsync(() =>
        {
            if (btStop.IsEnabled && _player.State == PlaybackState.Free) Stopped();
        });

        _timer.Tick += Timer_Tick;
        btPlay.IsEnabled = true;
    }

    private async void btPlay_Click(object sender, RoutedEventArgs e)
    {
        btPlay.IsEnabled = false;
        edLog.Clear();

        if (!Uri.TryCreate(edUrl.Text.Trim(), UriKind.Absolute, out var url)
            || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
        {
            edLog.AppendText("Enter an http:// or https:// URL." + Environment.NewLine);
            btPlay.IsEnabled = true;
            return;
        }

        // isLive: true for a live stream (no duration, no seeking), false for a file on a web server
        _live = cbLive.IsChecked == true;
        var source = new HTTPSourceSettings(url, isLive: _live)
        {
            Timeout = TimeSpan.FromSeconds(10)
        };

        // Basic or Digest login, sent when the server asks for it
        var user = edUser.Text.Trim();
        if (user.Length > 0)
        {
            source.UserID = user;
            source.UserPassword = edPassword.Password;
        }

        // Any header the server expects: Authorization with a bearer token, Referer, an API key
        var headerName = edHeaderName.Text.Split(':')[0].Trim(); // a colon typed after the name is dropped
        if (headerName.Length > 0)
        {
            source.ExtraHeaders[headerName] = edHeaderValue.Text.Trim();
        }

        if (await _player.OpenAsync(source)) await _player.PlayAsync();

        // Free: the stream did not open or play (the reason is in the log)
        if (_player.State == PlaybackState.Free)
        {
            Stopped();
            return;
        }

        btStop.IsEnabled = true;
        _timer.Start();
    }

    private async void btStop_Click(object sender, RoutedEventArgs e)
    {
        _timer.Stop();
        btStop.IsEnabled = false;
        await _player.StopAsync();
        Stopped();
    }

    private async void Timer_Tick(object sender, EventArgs e)
    {
        var position = await _player.Position_GetAsync();
        var duration = await _player.DurationAsync();
        if (!_timer.IsEnabled) return; // stopped meanwhile

        // A live stream has no duration
        lbTime.Text = _live
            ? $"{position:hh\\:mm\\:ss} / live"
            : $"{position:hh\\:mm\\:ss} / {duration:hh\\:mm\\:ss}";
    }

    private void Stopped()
    {
        _timer.Stop();
        btStop.IsEnabled = false;
        btPlay.IsEnabled = true;
        lbTime.Text = "00:00:00 / 00:00:00";
    }

    private void Window_Closing(object sender, CancelEventArgs e)
    {
        if (!btPlay.IsEnabled && !btStop.IsEnabled)
        {
            e.Cancel = true; // still loading the SDK, opening the stream or stopping
            return;
        }

        _timer.Stop();
        _player.Dispose(); // stops playback first
        VisioForgeX.DestroySDK();
    }
}

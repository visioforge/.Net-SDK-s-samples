await VisioForgeX.InitSDKAsync();
await using var cap = new VideoCaptureCoreX();
cap.OnError += (_, e) =>
    Console.WriteLine(e.Message);
var fps = new VideoFrameRate(30);
var mix = new VideoMixerSourceSettings(
    1920, 1080, fps);
mix.Add(new ScreenCaptureD3D11SourceSettings
    { FrameRate = fps },
    new Rect(0, 0, 1920, 1080));
var cams = await DeviceEnumerator.Shared
    .VideoSourcesAsync();
mix.Add(new VideoCaptureDeviceSourceSettings(
    cams[0]), new Rect(1408, 778, 1888, 1048));
cap.Video_Source = mix;
var mics = await DeviceEnumerator.Shared
    .AudioSourcesAsync();
cap.Audio_Source =
    mics[0].CreateSourceSettingsVC();
cap.Audio_Record = true;
cap.Audio_Play = false;
cap.Outputs_Add(new MP4Output("webinar.mp4"));
if (!await cap.StartAsync()) return;
Console.ReadLine();
await cap.StopAsync();

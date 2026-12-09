# Media Blocks SDK .Net - Live Streaming Studio Demo (C#/WPF)

A small live streaming studio built on the Live Video Compositor: a camera, the screen, a looping video file, a logo
and a microphone are mixed into one 1920x1080 program. Scenes (picture-in-picture, full screen, side by side, grid)
switch while live. The program is previewed, recorded to MP4 and streamed to YouTube Live and Facebook Live; each
output starts and stops on its own. A VU meter shows the mixed audio and a label the compositor's frame rate.

The companion guide: [Live Streaming Studio in C# .NET](https://www.visioforge.com/help/docs/dotnet/mediablocks/Guides/live-streaming-studio-csharp/).

## Used media blocks

* `LiveVideoCompositor` - the mixer, with `LVCVideoInput`, `LVCVideoAudioInput`, `LVCAudioInput` and `LVC*Output`
* `SystemVideoSourceBlock` - camera
* `ScreenSourceBlock` - screen area (Direct3D 11 capture)
* `UniversalSourceBlock` - looping video file
* `ImageVideoSourceBlock` - logo
* `SystemAudioSourceBlock` - microphone
* `MP4OutputBlock`, `YouTubeOutputBlock`, `FacebookLiveOutputBlock` - outputs
* `AudioRendererBlock` - speakers

## Pipeline

```mermaid
graph LR
    Camera --> LiveVideoCompositor
    Screen --> LiveVideoCompositor
    File["Looping file"] --> LiveVideoCompositor
    Logo --> LiveVideoCompositor
    Microphone --> LiveVideoCompositor
    LiveVideoCompositor --> Preview
    LiveVideoCompositor --> Speakers
    LiveVideoCompositor --> MP4
    LiveVideoCompositor --> YouTube["YouTube Live"]
    LiveVideoCompositor --> Facebook["Facebook Live"]
```

## Supported frameworks

* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)

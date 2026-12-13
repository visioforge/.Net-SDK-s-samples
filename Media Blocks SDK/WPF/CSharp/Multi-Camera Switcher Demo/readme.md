# Media Blocks SDK .Net - Multi-Camera Switcher Demo (C#/WPF)

A live multi-camera switcher built on the Live Video Compositor. Up to four cameras - NDI senders, RTSP cameras and
DeckLink inputs - each show in their own multiview tile, and one of them is on program. Click a tile or press 1-4 to
cut: the chosen camera's mixer stream goes opaque, the others transparent, and only its audio is heard
(`Input_AudioMute_Set`, audio follows video). The program goes to a DeckLink SDI output and the speakers, and can be
recorded to MP4 at the same time. A camera that stops sending holds its last frame for 30 seconds
(`InputFrameHoldTimeout`) before it turns black.

The companion guide: [Multi-Camera Switcher in C# .NET](https://www.visioforge.com/help/docs/dotnet/mediablocks/Guides/multi-camera-switcher-csharp/).

## Used media blocks and types

* `LiveVideoCompositor` - the switcher; `Input_VideoStream_Get` / `Input_VideoStream_Update` cut, `Input_AudioMute_Set` makes the audio follow
* `LVCVideoInput.VideoView` / `LVCVideoAudioInput.VideoView` - the multiview tiles
* `NDISourceBlock`, `RTSPSourceBlock`, `DecklinkVideoAudioSourceBlock` - the cameras
* `DecklinkVideoAudioSinkBlock` - program on SDI
* `MP4OutputBlock` - program recording
* `AudioRendererBlock` - program audio on the speakers

## Pipeline

```mermaid
graph LR
    NDI["NDI cameras"] --> LiveVideoCompositor
    RTSP["RTSP cameras"] --> LiveVideoCompositor
    DeckLinkIn["DeckLink input"] --> LiveVideoCompositor
    NDI --> Multiview
    RTSP --> Multiview
    DeckLinkIn --> Multiview
    LiveVideoCompositor --> Program["Program view"]
    LiveVideoCompositor --> SDI["DeckLink SDI out"]
    LiveVideoCompositor --> MP4["MP4 recording"]
    LiveVideoCompositor --> Speakers
```

## Supported frameworks

* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)

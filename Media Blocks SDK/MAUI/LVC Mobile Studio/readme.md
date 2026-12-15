# Media Blocks SDK .Net - LVC Mobile Studio (C#/.NET MAUI)

A small live studio on the Live Video Compositor in one .NET MAUI app for Android, iOS, macOS (Mac Catalyst) and
Windows. The device camera fills the program frame, a video clip plays picture-in-picture in the corner, a logo is
drawn on top, and the microphone is mixed in. Record starts and stops an MP4 recording, Go live starts and stops an
RTMP stream (a YouTube stream key or a full `rtmp://` URL of any server), and both run at the same time without
stopping the preview.

The companion guide: [Live Video Compositor in .NET MAUI](https://www.visioforge.com/help/docs/dotnet/mediablocks/Guides/live-video-compositor-maui-csharp/).

## Used media blocks and types

* `LiveVideoCompositor` - the mixer; `MixerType` OpenGL or CPU (and D3D11 on Windows)
* `SystemVideoSourceBlock` - the camera (Camera2 on Android, AVFoundation on iOS and macOS, Media Foundation or Kernel Streaming on Windows)
* `SystemAudioSourceBlock` - the microphone
* `UniversalSourceBlock` - the picture-in-picture clip
* `OverlayManagerImage` - the logo, through `Video_Overlay_Add`
* `MP4OutputBlock`, `YouTubeOutputBlock` - recording and live streaming, with `H264EncoderBlock.GetDefaultSettings()` and `AACEncoderBlock.GetDefaultSettings()`

## Pipeline

```mermaid
graph LR
    Camera --> LiveVideoCompositor
    Clip["Video clip"] --> LiveVideoCompositor
    Microphone --> LiveVideoCompositor
    LiveVideoCompositor --> Logo["Logo overlay"]
    Logo --> Preview
    Logo --> MP4["MP4 recording"]
    Logo --> RTMP["RTMP stream"]
```

## Supported frameworks

* .Net 10: Android, iOS, Mac Catalyst, Windows

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)

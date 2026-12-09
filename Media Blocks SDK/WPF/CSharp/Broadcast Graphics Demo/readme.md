# Media Blocks SDK .Net - Broadcast Graphics Demo (C#/WPF)

Broadcast graphics on a live mix built on the Live Video Compositor: a looping video file is the program, and the
compositor's overlay manager draws a lower third, a scrolling ticker, a logo that fades in and out, a clock and an
animated GIF badge on it. The graphics are updated and removed while the program runs. Zoom, pan, squeezeback and
fade to black animate the whole picture. Everything is burned into the program, so the preview and the MP4
recording carry the same graphics.

The companion guide: [Broadcast Graphics and Live Video Overlays in C# .NET](https://www.visioforge.com/help/docs/dotnet/mediablocks/Guides/live-video-overlays-csharp/).

## Used media blocks and types

* `LiveVideoCompositor` - the mixer and its overlay manager (`Video_Overlay_Add`, `Video_Overlay_Update`, `Video_Overlay_Remove`)
* `OverlayManagerRectangle`, `OverlayManagerText` - lower third
* `OverlayManagerScrollingText` - ticker
* `OverlayManagerImage` - logo with fade in and fade out
* `OverlayManagerDateTime` - clock
* `OverlayManagerGIF` - animated LIVE badge
* `OverlayManagerZoom`, `OverlayManagerPan`, `OverlayManagerSqueezeback`, `OverlayManagerFade` - animations
* `UniversalSourceBlock` - looping video file
* `MP4OutputBlock` - recording
* `AudioRendererBlock` - speakers

The files in `Assets` (logo, LIVE badge, squeezeback backdrop) are copied next to the executable.

## Pipeline

```mermaid
graph LR
    File["Looping file"] --> LiveVideoCompositor
    LiveVideoCompositor --> Overlays["Overlay manager"]
    Overlays --> Preview
    Overlays --> MP4
    LiveVideoCompositor --> Speakers
```

## Supported frameworks

* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)

# Media Blocks SDK .Net - Chroma Key Demo (C#/WPF)

A virtual set built on the Live Video Compositor: the screen or a looping video file is the background, and a green
screen clip added on top of it while the compositor runs is keyed with `LVCVideoInput.ChromaKey`, so the background
shows through the keyed colour. The key colour (green, blue or a custom one), the tolerance and the noise level are
tuned live through the input's `VideoMixerStreamChromaKey`, and the key can be switched off and on.

The companion guide: [Chroma Key and a Virtual Set in C# .NET](https://www.visioforge.com/help/docs/dotnet/mediablocks/Guides/chroma-key-virtual-set-csharp/).

## Used media blocks and types

* `LiveVideoCompositor` - the mixer; `Input_VideoStream_Get` / `Input_VideoStream_Update` tune the key live
* `LVCVideoInput.ChromaKey`, `ChromaKeySettingsX`, `VideoMixerStreamChromaKey` - the chroma key
* `ScreenSourceBlock` - screen background
* `UniversalSourceBlock` - looping background file and the green screen clip

## Pipeline

```mermaid
graph LR
    Background["Screen or file"] --> LiveVideoCompositor
    Clip["Green screen clip"] --> Key["Chroma key"] --> LiveVideoCompositor
    LiveVideoCompositor --> Preview
```

## Supported frameworks

* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)

# Media Blocks SDK .Net - HLS Player (C#/MAUI)

Esta aplicación reproduce archivos multimedia usando el decodificador universal.

## Bloques de medios utilizados

* `UniversalSourceBlockMini` - Universal media file playback
* `VideoRendererBlock` - Real-time video display
* `AudioRendererBlock` - Real-time audio playback

## Pipeline

```mermaid
graph LR
    UniversalSourceBlockMini -- video --> VideoRendererBlock
    UniversalSourceBlockMini -- audio --> AudioRendererBlock
```

## Frameworks soportados

* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)

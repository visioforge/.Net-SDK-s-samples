# Media Blocks SDK .Net - VR360 Player (C#/MAUI)

This application plays media files using the universal source decoder.

## Used media blocks

* `UniversalSourceBlock` - Universal media file playback
* `VideoRendererBlock` - Real-time video display
* `AudioRendererBlock` - Real-time audio playback

## Pipeline

```mermaid
graph LR
    UniversalSourceBlock -- video --> GLUploadBlock
    GLUploadBlock -- video --> GLEquirectangularViewBlock
    GLEquirectangularViewBlock -- video --> GLDownloadBlock
    GLDownloadBlock -- video --> VideoRendererBlock
    UniversalSourceBlock -- audio --> AudioRendererBlock
```

## Supported frameworks

* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)

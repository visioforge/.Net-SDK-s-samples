# Media Blocks SDK .Net - RTSPViewer (C#/MAUI)

This application connects to RTSP/IP cameras for live video streaming, supports ONVIF camera discovery and control, supports ultra-low latency streaming.

## Used media blocks

* `RTSPSourceBlock` - RTSP stream input
* `VideoRendererBlock` - Real-time video display
* `AudioRendererBlock` - Real-time audio playback

## Pipeline

```mermaid
graph LR
    RTSPSourceBlock -- video --> VideoRendererBlock
    RTSPSourceBlock -- audio --> AudioRendererBlock
```

## Supported frameworks

* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)

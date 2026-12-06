# Media Blocks SDK .Net - RTSP Camera Wall Demo (C#/WPF)

A 4x4 NVR-style wall: up to 16 RTSP/IP cameras, one pipeline per camera, started together and shown side by side with a status line under each tile. Enter one RTSP URL per line, then press "Start all".

The code follows the [Multi-Camera RTSP Grid guide](https://www.visioforge.com/help/docs/dotnet/mediablocks/Guides/multi-camera-rtsp-grid/).

## Used media blocks

* `RTSPSourceBlock` - RTSP stream input
* `VideoRendererBlock` - Real-time video display

## Pipeline

One pipeline per camera, 16 in total:

```mermaid
graph LR
    RTSPSourceBlock1[RTSPSourceBlock 1] -- video --> VideoRendererBlock1[VideoRendererBlock 1]
    RTSPSourceBlock2[RTSPSourceBlock 2] -- video --> VideoRendererBlock2[VideoRendererBlock 2]
    RTSPSourceBlock16[RTSPSourceBlock 16] -- video --> VideoRendererBlock16[VideoRendererBlock 16]
```

## Supported frameworks

* .Net 4.7.2
* .Net 5
* .Net 6
* .Net 7
* .Net 8
* .Net 9
* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)

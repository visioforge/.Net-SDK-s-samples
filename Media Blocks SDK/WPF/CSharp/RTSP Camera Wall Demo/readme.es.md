# Media Blocks SDK .Net - RTSP Camera Wall Demo (C#/WPF)

Un muro de 4x4 al estilo NVR: hasta 16 cámaras RTSP/IP, un pipeline por cámara, iniciadas a la vez y mostradas una junto a otra con una línea de estado bajo cada mosaico. Introduzca una URL RTSP por línea y pulse "Start all".

El código sigue la [guía Multi-Camera RTSP Grid](https://www.visioforge.com/help/es/docs/dotnet/mediablocks/Guides/multi-camera-rtsp-grid/).

## Bloques de medios utilizados

* `RTSPSourceBlock` - entrada de flujo RTSP
* `VideoRendererBlock` - visualización de video en tiempo real

## Pipeline

Un pipeline por cámara, 16 en total:

```mermaid
graph LR
    RTSPSourceBlock1[RTSPSourceBlock 1] -- video --> VideoRendererBlock1[VideoRendererBlock 1]
    RTSPSourceBlock2[RTSPSourceBlock 2] -- video --> VideoRendererBlock2[VideoRendererBlock 2]
    RTSPSourceBlock16[RTSPSourceBlock 16] -- video --> VideoRendererBlock16[VideoRendererBlock 16]
```

## Frameworks soportados

* .Net 4.7.2
* .Net 5
* .Net 6
* .Net 7
* .Net 8
* .Net 9
* .Net 10

---

[Visite la página del producto.](https://www.visioforge.com/media-blocks-sdk)

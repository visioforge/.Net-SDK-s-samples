# Media Blocks SDK .Net - RTSPViewer (C#/MAUI)

Esta aplicación se conecta a cámaras RTSP/IP para transmisión de video en vivo, soporta descubrimiento y control de cámaras ONVIF, soporta transmisión de ultra baja latencia.

## Bloques de medios utilizados

* `RTSPSourceBlock` - RTSP stream input
* `VideoRendererBlock` - Real-time video display
* `AudioRendererBlock` - Real-time audio playback

## Pipeline

```mermaid
graph LR
    RTSPSourceBlock -- video --> VideoRendererBlock
    RTSPSourceBlock -- audio --> AudioRendererBlock
```

## Frameworks soportados

* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)

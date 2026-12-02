# Media Blocks SDK .Net - WebRTC Video Call (C#/MAUI)

Esta aplicación mantiene una videollamada bidireccional con un navegador web por WebRTC, sin servidor de medios. Envía su cámara y su micrófono al navegador y muestra y reproduce lo que el navegador le envía. El micrófono pasa por la cancelación de eco, así la voz del navegador que suena por los altavoces no vuelve a quien llama. El bloque sink ejecuta el servidor de señalización y sirve la página de llamada desde `Resources/Raw/wwwroot`: pulse **START**, abra la página de llamada en un navegador y pulse **Call**. **MUTE** y **CAMERA OFF** funcionan durante la llamada; cuelgue en el navegador y vuelva a llamar tantas veces como quiera.

## Plataformas

* **Windows, macOS (Mac Catalyst)** - el navegador se ejecuta en el mismo ordenador: **OPEN CALL PAGE** abre `http://127.0.0.1:8090/?signalling=8443`. Los plugins de WebRTC vienen en `VisioForge.CrossPlatform.Core.Windows.Adds.x64` y `VisioForge.CrossPlatform.Core.macOS.Adds`.
* **iOS** - el navegador se ejecuta en otro ordenador de la misma red Wi-Fi: la aplicación escucha en todas las interfaces y muestra la dirección del teléfono. Los navegadores dan la cámara y el micrófono a una página solo en `https://` o en `localhost`, así que para una prueba inicie Chrome con `--unsafely-treat-insecure-origin-as-secure=http://<dirección del teléfono>:8090`. Para un despliegue real, aloje la página de llamada en su propio sitio `https://` y dé al sink un certificado (`SignallingServerCertificate`, `SignallingServerKey`), como describe el readme de la demo WPF.
* **Android** - todavía no: el redist de Android no incluye los plugins de WebRTC.

## Bloques de medios utilizados

* `SystemVideoSourceBlock` - Captura de vídeo de la cámara
* `SystemAudioSourceBlock` - Captura de audio del micrófono
* `VideoBalanceBlock` - Cámara apagada (imagen negra)
* `VolumeBlock` - Silencio del micrófono
* `EchoCancellationBlock` - Cancelación de eco, supresión de ruido y control de ganancia
* `TeeBlock` - Divide la cámara entre la vista previa y el navegador
* `VideoRendererBlock` - Vista previa local y el vídeo del navegador
* `AudioRendererBlock` - El audio del navegador
* `WebRTCSinkBlock` - WebRTC hacia el navegador, con servidor de señalización y servidor web integrados
* `WebRTCSourceBlock` - WebRTC desde el navegador, espera a que la página de llamada lo llame

## Pipeline

```mermaid
graph LR
    SystemVideoSourceBlock -- video --> VideoBalanceBlock
    VideoBalanceBlock -- video --> TeeBlock
    TeeBlock -- video --> VideoRendererBlock
    TeeBlock -- video --> WebRTCSinkBlock
    SystemAudioSourceBlock -- audio --> VolumeBlock
    VolumeBlock -- audio --> EchoCancellationBlock
    EchoCancellationBlock -- audio --> WebRTCSinkBlock
    WebRTCSourceBlock -- video --> VideoRendererBlock2[VideoRendererBlock]
    WebRTCSourceBlock -- audio --> EchoCancellationBlock
    EchoCancellationBlock -- audio --> AudioRendererBlock
```

## Vídeo de prueba de quien llama

Las capturas de la guía usan un clip de archivo como cámara del navegador: [Woman Talking In Front of Camera](https://www.pexels.com/video/woman-talking-in-front-of-camera-8048249/) de Pexels, bajo la [licencia de Pexels](https://www.pexels.com/license/) (uso gratuito, sin atribución obligatoria). Conviértalo a `.y4m` e inicie Chrome con `--use-fake-device-for-media-stream --use-file-for-fake-video-capture=<clip>.y4m`. El micrófono falso de Chrome es un pitido corto dos veces por segundo, y eso es lo que reproduce la aplicación; añada `--use-file-for-fake-audio-capture=<voz>.wav` para oír una voz.

## Frameworks compatibles

* .Net 10

---

[Visite la página del producto.](https://www.visioforge.com/media-blocks-sdk)

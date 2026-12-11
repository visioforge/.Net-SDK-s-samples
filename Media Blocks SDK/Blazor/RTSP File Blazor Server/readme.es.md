# Media Blocks SDK .Net - RTSP File Blazor Server (C#/Blazor)

Esta aplicación reproduce archivos multimedia usando el decodificador universal.

## Bloques de medios utilizados

* `UniversalSourceBlock` - Universal media file playback
* `H264EncoderBlock` - H.264/AVC video encoding

## Pipeline

```mermaid
graph LR
    UniversalSourceBlock -- video --> RTSPServerBlock
```

## Compilación en macOS

La compilación Release y `dotnet publish -c Release` generan el app bundle para la CPU del equipo; publicar escribe además un instalador `.pkg` en su carpeta de publicación. Para indicar la arquitectura de forma explícita, publique con `-r osx-arm64` (Apple Silicon; los Mac Intel no son compatibles).

## Frameworks soportados

* .Net 4.7.2
* .Net Core 3.1
* .Net 5
* .Net 6
* .Net 7
* .Net 8
* .Net 9
* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)

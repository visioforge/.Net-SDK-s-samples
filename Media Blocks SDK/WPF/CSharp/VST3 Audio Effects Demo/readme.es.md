# Media Blocks SDK .Net - VST® 3 Audio Effects Demo (C#/WPF)

![VST Compatible logo](vst-compatible-logo.png)

Esta aplicación reproduce un micrófono o un archivo de audio a través de una cadena de hasta cuatro plug-ins de efectos de audio VST 3 hacia los altavoces, y puede grabar el resultado en MP3. Elija un plug-in instalado (de `C:\Program Files\Common Files\VST3`) o la carpeta de un paquete `.vst3` con **...**, y pulse **Add**. Seleccione un efecto de la lista para ajustar sus parámetros con los controles deslizantes, pulse **Editor** para abrir su propia ventana, o marque **Bypass** para oír el audio sin él. Bypass, los parámetros y el editor funcionan durante la reproducción; los efectos se añaden y se quitan con la reproducción detenida, y conservan sus ajustes de una reproducción a la siguiente.

El SDK no incluye ningún plug-in. Algunos gratuitos para probar, cada uno de su propio autor (versión VST3 de 64 bits):

* [RNNoise](https://github.com/werman/noise-suppression-for-voice/releases) - supresión de ruido
* [ZL Equalizer 2](https://github.com/ZL-Audio/ZLEqualizer/releases) - ecualizador dinámico, de-esser
* [ZL Compressor](https://github.com/ZL-Audio/ZLCompressor/releases) - compresor
* [Dragonfly Reverb](https://github.com/michaelwillis/dragonfly-reverb/releases) - reverberación
* [Airwindows Consolidated](https://github.com/baconpaul/airwin2rack/releases/tag/DAWPlugin) - limitador, masterización, de-esser

## Bloques de medios utilizados

* `SystemAudioSourceBlock` - Captura del micrófono
* `UniversalSourceBlock` - Reproducción de un archivo de audio
* `VST3AudioBlock` - Un plug-in de efectos de audio VST 3, uno por efecto
* `TeeBlock` - Divide el audio entre los altavoces y la grabación
* `AudioRendererBlock` - Reproducción por los altavoces
* `MP3OutputBlock` - Grabación en MP3

## Pipeline

```mermaid
graph LR
    Source[SystemAudioSourceBlock o UniversalSourceBlock] -- audio --> VST1[VST3AudioBlock]
    VST1 -- audio --> VST2[VST3AudioBlock ...]
    VST2 -- audio --> TeeBlock
    TeeBlock -- audio --> AudioRendererBlock
    TeeBlock -- audio --> MP3OutputBlock
```

## Frameworks soportados

* .Net 10

VST es una marca registrada de Steinberg Media Technologies GmbH.

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)

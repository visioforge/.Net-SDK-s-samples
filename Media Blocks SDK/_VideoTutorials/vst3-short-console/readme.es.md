# Media Blocks SDK .Net - vst3-short-console (C#/Console)

El ejemplo del vídeo corto "Denoise a Microphone with VST® 3 in a Few Lines of C#": una aplicación de consola que graba un micrófono a través del plug-in VST® 3 gratuito RNNoise en `clean.mp3` hasta que se pulsa Enter. `SystemAudioSourceBlock` abre el micrófono indicado en la línea de comandos (`dotnet run -- BRIO` toma el primero cuyo nombre contiene "BRIO"), o el micrófono predeterminado, o en su defecto el primero que no sea de loopback. `VST3AudioBlock` ejecuta el plug-in desde su paquete `.vst3` y `MP3OutputBlock` escribe el resultado. Instale la versión VST3 de 64 bits de [RNNoise](https://github.com/werman/noise-suppression-for-voice/releases) para que `rnnoise.vst3` quede en `C:\Program Files\Common Files\VST3`; el SDK no incluye ningún plug-in. La [guía del host de plug-ins VST® 3](https://www.visioforge.com/help/es/docs/dotnet/mediablocks/AudioProcessing/#host-de-plug-ins-vst-3) trata los parámetros, los presets y la ventana del editor del plug-in, y la demo WPF VST3 Audio Effects Demo encadena hasta cuatro plug-ins.

VST es una marca registrada de Steinberg Media Technologies GmbH.

## Frameworks compatibles

* .Net 10

---

[Visite la página del producto.](https://www.visioforge.com/media-blocks-sdk-net)

# Media Blocks SDK .Net - udp-mpegts-winforms (C#/WinForms)

El ejemplo del tutorial en vídeo "Stream a Webcam over UDP MPEG-TS in C#": una aplicación WinForms que envía una cámara y un micrófono como un flujo MPEG-TS por UDP. Elija la cámara y el micrófono, escriba la dirección y el puerto del receptor (`127.0.0.1:5004` es este PC; también sirven la dirección IP de otro PC o un grupo multicast como `239.0.0.1` en la misma red) y haga clic en Start. `TeeBlock` divide la cámara entre la vista previa de la ventana y `H264EncoderBlock`; el micrófono pasa por `AACEncoderBlock`; `UDPMPEGTSSinkBlock` multiplexa ambos en MPEG-TS y envía los paquetes. Reproduzca el flujo en el PC receptor con `ffplay udp://127.0.0.1:5004`, usando la dirección que muestra la ventana. La [guía](https://www.visioforge.com/help/es/docs/dotnet/general/network-streaming/udp/) explica cada ajuste.

## Frameworks compatibles

* .Net 10

---

[Visite la página del producto.](https://www.visioforge.com/media-blocks-sdk-net)

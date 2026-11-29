# Media Blocks SDK .Net - udp-mpegts-winforms (C#/WinForms)

The sample of the video tutorial "Stream a Webcam over UDP MPEG-TS in C#": a WinForms app that sends a camera and a microphone as an MPEG-TS stream over UDP. Pick the camera and the microphone, enter the receiver's address and port (`127.0.0.1:5004` is this PC; another PC's IP address or a multicast group such as `239.0.0.1` on the same network work too) and click Start. `TeeBlock` splits the camera between the preview in the window and `H264EncoderBlock`; the microphone goes through `AACEncoderBlock`; `UDPMPEGTSSinkBlock` multiplexes both into MPEG-TS and sends the packets. Play the stream on the receiving PC with `ffplay udp://127.0.0.1:5004`, using the address the window shows. The [guide](https://www.visioforge.com/help/docs/dotnet/general/network-streaming/udp/) explains each setting.

## Supported frameworks

* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk-net)

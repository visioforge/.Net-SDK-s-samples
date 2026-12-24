# Media Blocks SDK .Net - Closed Captions Demo (WPF)

This sample plays a video file with CEA-608 closed captions and lists the text of one caption channel with its start and end times. It can also draw the captions on the video and save them to an SRT file.

It also writes a copy of the video with new captions: from an SCC file, or from the text of an SRT file. The copy is an MP4 with H.264 video next to the source file, named `<name>_captioned.mp4`; captions the source already had are replaced. After the copy is written, press Start to play it.

A caption is added to the list when it leaves the screen, because its end time is known only then.

## Features

- Choice of the CEA-608 channel, CC1 to CC4
- Captions drawn on the video, on or off
- SRT file with the captions
- A captioned copy of the video, from an SCC or SRT file

Text comes from CEA-608 captions. Most files with CEA-708 captions carry the CEA-608 ones too; a file with CEA-708 only gives no text.

## Used blocks

- [UniversalSourceBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/Sources/UniversalSourceBlock/) - decodes media files
- [CCExtractorBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/ClosedCaptions/) - takes the captions off the decoded video
- [ClosedCaptionDecoderBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/ClosedCaptions/) - turns the captions into text and an SRT file
- [ClosedCaptionOverlayBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/ClosedCaptions/) - draws the captions on the video
- [SCCSourceBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/ClosedCaptions/) - reads an SCC caption file
- [SubtitleSourceBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/Sources/) and [TextToCaptionBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/ClosedCaptions/) - turn the text of an SRT file into CEA-608 captions
- [CCCombinerBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/ClosedCaptions/) and [H264CCInserterBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/ClosedCaptions/) - attach the captions to the encoded video and write them into it
- [H264EncoderBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/VideoEncoders/), [AACEncoderBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/AudioEncoders/) and [MP4SinkBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/Sinks/) - write the copy
- [VideoRendererBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/VideoRendering/) - renders video

## Supported frameworks

- .Net 10 (Windows x64)

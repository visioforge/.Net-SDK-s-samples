# Media Blocks SDK .Net - Playlist Demo (WPF)

This sample plays a list of files without a gap between them. You can add, remove and move files while the list plays.

The first file sets the size, the frame rate and the audio format of the output. Files of another shape get black bars, a file without audio plays silence. A file that cannot be opened is written to the log and skipped.

## Features

- Previous and Next; double-click an item to play it
- Seek inside the current file
- Loop, which can be switched during playback

## Used blocks

- [PlaylistSourceBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/Sources/#playlist-source-block) - decodes the files into one stream
- [VideoRendererBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/VideoRendering/) - renders video
- [AudioRendererBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/AudioRendering/) - renders audio

## Supported frameworks

- .Net 10 (Windows x64)

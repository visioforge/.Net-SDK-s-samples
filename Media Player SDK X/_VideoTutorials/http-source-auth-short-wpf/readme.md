# Media Player SDK .Net - http-source-auth-short-wpf (C#/WPF)

The code of the short video "Play a Protected HTTP Stream in a Few Lines of C#": a WPF window with a `VideoView` that plays the live stream `http://localhost:8080/live.ts` with `MediaPlayerCoreX` and `HTTPSourceSettings`, sending the header `Authorization: Bearer demo-token` the server asks for. Put your own stream URL and token in `MainWindow.xaml.cs`; for a server that asks for a user name and password instead, set `UserID` and `UserPassword`. An error, such as `Unauthorized (401)` for a wrong token, is shown in a message box. The full walkthrough, with a login, a file on a web server and a live stream, is the [http-source-auth-csharp-wpf](../http-source-auth-csharp-wpf) sample; the written guide is the [Media Player SDK .NET page](https://www.visioforge.com/help/docs/dotnet/mediaplayer/).

## Supported frameworks

* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-player-sdk-net)

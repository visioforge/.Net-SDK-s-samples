# Media Player SDK .Net - http-source-auth-short-wpf (C#/WPF)

El código del vídeo corto "Reproducir un stream HTTP protegido con unas pocas líneas de C#": una ventana WPF con un `VideoView` que reproduce el stream en directo `http://localhost:8080/live.ts` con `MediaPlayerCoreX` y `HTTPSourceSettings`, enviando el encabezado `Authorization: Bearer demo-token` que pide el servidor. Ponga la URL y el token de su propio stream en `MainWindow.xaml.cs`; para un servidor que pide usuario y contraseña, asigne `UserID` y `UserPassword`. Un error, como `Unauthorized (401)` por un token incorrecto, se muestra en un cuadro de mensaje. El recorrido completo, con inicio de sesión, un archivo en un servidor web y un stream en directo, es el ejemplo [http-source-auth-csharp-wpf](../http-source-auth-csharp-wpf); la guía escrita es la [página de Media Player SDK .NET](https://www.visioforge.com/help/es/docs/dotnet/mediaplayer/).

## Marcos compatibles

* .Net 10

---

[Visite la página del producto.](https://www.visioforge.com/media-player-sdk-net)

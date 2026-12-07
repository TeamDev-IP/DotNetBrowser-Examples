# Screen sharing

This example shows how to handle WebRTC screen sharing requests in a WPF
application. When the page calls `navigator.mediaDevices.getDisplayMedia()`,
the application shows its own source picker with the screens and application
windows that the page can share, and the DotNetBrowser browsers in the same
profile (here, the example's own page). The picker lets the user share audio,
if the page asked for it, and hide the sharing notification. The application
then shows the active session and lets the user stop it.

The page only shows the captured video. A real application would send the
stream to another peer over WebRTC. That part works as in any browser, so the
example leaves it out.

The [Media guide](https://teamdev.com/dotnetbrowser/docs/guides/gs/media/#screen-sharing)
describes the API.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Windows
- A DotNetBrowser [license key](https://teamdev.com/dotnetbrowser/docs/guides/installation/license.html)

## Project structure

- `ScreenSharing/share.html` is the page. Its **Share screen** button calls
  `getDisplayMedia()` and shows the stream in a `<video>` element.
- `ScreenSharing/MainWindow.xaml.cs` handles the request in
  `ICapture.StartSessionHandler`, listens to `ICapture.SessionStarted` and
  `ISession.Stopped`, and stops the session with `ISession.Stop()`.
- `ScreenSharing/SourcePicker.xaml.cs` lists the sources from
  `StartSessionParameters.Sources` with their thumbnails and builds the
  `StartSessionResponse`.

## Set the license key

Put your license key into the `dotnetbrowser.license` file in the root
directory of this repository. The build copies it to the output directory.

## Run the example

From this directory:

```bash
dotnet run --project ScreenSharing
```

Or open `ScreenSharing.sln` in your IDE and run the project.

In the window, click **Share screen**, choose a source in the picker, and
click **Share**. The page shows the captured video. Click **Stop sharing** at
the bottom of the window to stop the session. If you hide the sharing
notification in the picker, this button is the only way to stop sharing. The
example shares one source at a time.

To share audio, select **With audio** in the page before you click
**Share screen**. Otherwise, **Share audio** in the picker is unavailable,
because the page didn't ask for audio.

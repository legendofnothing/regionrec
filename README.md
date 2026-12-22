# RegionRec

Basically ShareX, using the old UI style with only screen recording and region recording.

![RegionRec's main window, listing recordings grouped by date](docs/screenshot.png)

## Requirements

- 64-bit Windows 10 (version 2004 or newer) or Windows 11
- FFmpeg. Optional auto-install upon opening the program for the first time.
- [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0). Portable release should have it packaged.

## Building it yourself

You'll need the .NET 10 SDK. Then use one of these:

- `build.bat` makes a tiny exe in `dist`. Whoever runs it needs the .NET runtime.
- `build_portable.bat` makes a bigger one in `dist_portable` that runs on its own.

## License

[MIT](LICENSE). Use it, change it and share it, just keep the license notice. FFmpeg is a separate program with its own license.

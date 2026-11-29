# Artist Reference Studio

> **Source available for review only.** This code is published for transparency and security review. All rights reserved: no license is granted to use, copy, modify or redistribute it. Download the app from [Artist-Reference-Studio-download](https://github.com/Lgnzzz/Artist-Reference-Studio-download).

Offline reference boards for painting studies, for Windows 11 x64, with an Adobe Photoshop panel that receives the sampled color.

- **Desktop app** (`App`, `Core`): WPF on .NET 10. Reference boards, study filters (values, notan, masses, grid, crop), eyedropper with tonal value, palettes exported as `.ase`, always-on-top painting mode.
- **Photoshop plugin** (`Plugin`): UXP panel that sets the sampled color as the foreground color, linked with a pairing code (local, `localhost`) or through a local file.

The detailed documentation is in Italian: user guide in [LEGGIMI.md](LEGGIMI.md), architecture in [ARCHITETTURA.md](ARCHITETTURA.md), test plan in [VERIFICA.md](VERIFICA.md).

## Security and privacy

- **No network access beyond the computer itself.** The app makes no internet connections and collects no data.
- **Local bridge** (`Core/SyncBridge.cs`): listens only on the loopback addresses `127.0.0.1` and `::1`, so it can't be reached from other machines. Every request must carry the 128-bit pairing code. Requests from web pages (an `http`/`https` `Origin`) and requests addressed to any host other than `localhost`, `127.0.0.1` or `[::1]` (DNS rebinding) are refused without CORS headers.
- **Pairing code**: stored in `Settings.json` encrypted with Windows DPAPI for the current user (`App/PairingCode.cs`). The Photoshop panel keeps its copy in the plugin's own data, since UXP offers no equivalent encryption.
- **Portable mode**: with `portable.flag` next to the EXE, everything (settings, boards, recovery, the Photoshop link file) is written to the `Data` folder beside it. Native libraries ship next to the EXE instead of being extracted to `%TEMP%`.
- **Plugin permissions** (`Plugin/manifest.json`): network access only to `localhost` and `127.0.0.1` on the app's three ports; file access only to the file the user picks.

## Building

1. Install the [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) (x64). [NSIS](https://nsis.sourceforge.io/Download) is optional, for the installer.
2. Double-click `Compila.cmd`.

Output goes to `out`: `out\release` holds the portable zip and the Photoshop plugin to publish, `out\portable` a copy to run on this PC, plus the installer when NSIS is available. The build log is in `out\build.log`.

## Checks

```
dotnet run --project Checks -c Release
node Checks/PluginContract.cjs dotnet Checks/bin/Release/net10.0/Checks.dll
```

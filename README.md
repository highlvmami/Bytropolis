<p align="center"><img src="assets/logo.png" width="112" alt="Bytropolis logo: a skyline made of eight blocks" /></p>
<h1 align="center">Bytropolis</h1>
<p align="center">Your disk, as a living 3D city. Folders are neighbourhoods and files are buildings.</p>
<p align="center"><a href="README.tr.md">Türkçe</a></p>

<p align="center"><img src="assets/tanitim/city.gif" width="720" alt="The sample city turning from day to night" /></p>

> [!NOTE]
> 0.1.0 is the first release. The [manual test list](docs/ELLE-TEST.md) (Turkish) says what has not been tried yet. All images here show the built-in sample city, not a real disk.

## Features

**See where the space went**
- Scans a drive or a folder without administrator rights. The city rises while the scan is still running
- Ground area is the space a file takes on disk, and each file type has its own kind of building
- Colour by type, age, size or removability, with a colour-blind friendly palette
- Search, filters, lists of the largest files and folders, bookmarks, mini map, 2D plan, and a street-level walk

**Clean up without fear**
- Pick buildings into a basket, review them, then send them to the Recycle Bin. Bytropolis cannot delete permanently
- Windows, program folders, drive roots and the places you add are off limits
- Undo and a history of every operation
- Cleanup wizard: say how much space you need and it suggests the least risky items first
- Similar photos, empty folders and programs you have not started for months
- Duplicate finder that compares whole file contents (SHA-256), not names or dates, and always keeps at least one copy

**A city that lives**
- New files go up as construction, deleted ones come down, moved ones fly to their new neighbourhood
- Time machine: replay how the disk changed, see what grew, and estimate when it will be full
- Day and night, weather that follows how full the disk is, eight city themes, an island with seasons, photo mode and a shareable city card
- Drive a car through the streets, or let a drone tour the city and save it as a video

**Works for you**
- Previews of photos, videos and text, a right-click menu and gamepad support
- A warning before the disk fills up, a weekly summary, and a report as PDF or Excel
- Full keyboard use, names for screen readers, reduced motion, 100–200% scaling
- Turkish and English, light and dark

| | |
|---|---|
| ![A selected building and its card](assets/tanitim/city-en.png) | ![Growth view: what grew is red, the rest is grey](assets/tanitim/growth-en.png) |
| ![The city at night](assets/tanitim/night-en.png) | ![The medieval theme](assets/tanitim/theme-en.png) |

## Download

Take `Bytropolis-Setup.exe` from [Releases](https://github.com/highlvmami/Bytropolis/releases). It installs for the current user only and never asks for administrator rights. You need 64-bit Windows 10 22H2 or later. If the WebView2 runtime is missing, the installer gets it from Microsoft.

### "Windows protected your PC"

The installer is not code signed, because a certificate costs money every year. Windows SmartScreen may therefore say that the publisher is unknown. This warning means that Windows does not recognise the file. It does not say the file is harmful, and it does not say the file is safe either.

Before you continue, check that the file came from this repository's Releases page and that its SHA-256 matches the one written there:

```powershell
Get-FileHash .\Bytropolis-Setup.exe -Algorithm SHA256
```

If they match and you want to go on, choose **More info**, then **Run anyway**. If they differ, delete the file. You can also build it yourself.

## Build from source

You need Windows 10 22H2 or later, the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Node.js 24](https://nodejs.org).

```powershell
git clone https://github.com/highlvmami/Bytropolis
cd Bytropolis
dotnet build
dotnet run --project src/Bytropolis.App -- --demo
```

`--demo` opens a sample city without looking at your disk. Leave it out to scan your own.

Tests:

```powershell
dotnet run --project tests/Bytropolis.Tests
npm test --prefix src/city-web
```

`tools/paketle.ps1` produces the installer.

## Privacy

File names, paths and disk data never leave your computer. There is no telemetry, no account and no remote error reporting. The app goes online only to check for and download updates, and the installer only to fetch WebView2 or a newer version of itself. Paths are masked in log files.

## Security model

Deleting is decided in one place, by the C# core. The 3D view can only say "this building"; it cannot send paths or touch files. Before anything moves, the core opens the file, resolves its real location through links and short names, checks it against the forbidden zones, and checks that it is still the same file you saw. When in doubt, it refuses. Details, including what this does not protect against, are in the [security model](docs/GUVENLIK-MODELI.md) (Turkish).

## Architecture

A WPF window hosts a Three.js scene in WebView2. Scanning, protection, file operations and history live in separate C# projects. If an update fails to start twice, the previous version comes back by itself.

[Architecture](docs/MIMARI.md), [decisions](docs/KARARLAR.md), [performance](docs/PERFORMANS.md), [feature tracking](docs/OZELLIKLER.md) and the [manual test list](docs/ELLE-TEST.md) are in Turkish. The last two say plainly what has not been tested yet.

## Roadmap

- 1.0, after installing on a clean Windows and updating from GitHub have both been tried
- Code signing, if the project can afford a certificate
- Optional fast NTFS scan. The [feasibility report](docs/HIZLI-TARAMA-T17.md) (Turkish) currently advises against it

## Contributing

Issues and pull requests are welcome. Please keep the tests passing and use [Conventional Commits](https://www.conventionalcommits.org).

## License

[MIT](LICENSE). Third-party components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

If you like the idea, a star helps other people find it.

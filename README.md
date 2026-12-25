<p align="center"><img src="assets/logo.png" width="112" alt="Bytropolis logo: a skyline made of eight blocks" /></p>
<h1 align="center">Bytropolis</h1>
<p align="center">Your disk, as a living 3D city. Folders are neighbourhoods and files are buildings.</p>
<p align="center"><a href="README.tr.md">Türkçe</a></p>

> [!NOTE]
> Bytropolis is under development and there is no release yet. This page lists only what already runs from source. See the [roadmap](#roadmap) for the rest.

## What works today

- Scans a drive or a folder without administrator rights and builds the city while the scan is still running
- Ground area shows how much space a file takes on disk, and each file type has its own kind of building
- Colour by type, age, size or removability, with a colour-blind friendly palette
- 2D plan view, mini map, lists of the largest files and folders, search and filters
- Turkish and English, light and dark

## Build from source

You need Windows 10 22H2 or later, the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Node.js 24](https://nodejs.org).

```powershell
git clone https://github.com/highlvmami/Bytropolis
cd Bytropolis
dotnet build
dotnet run --project src/Bytropolis.App -- --demo
```

`--demo` opens a sample city without looking at your disk.

Tests:

```powershell
dotnet run --project tests/Bytropolis.Tests
npm test --prefix src/city-web
```

## Privacy

File names, paths and disk data never leave your computer. There is no telemetry, no account and no remote error reporting. Paths are masked in log files.

## Design documents

[Architecture](docs/MIMARI.md), [decisions](docs/KARARLAR.md) and [feature tracking](docs/OZELLIKLER.md) are in Turkish.

## Roadmap

1. Installer and automatic updates
2. Safe cleaning: everything goes to the Recycle Bin, system folders are off limits
3. Duplicate finder
4. Live city: construction, demolition and traffic as files change
5. Time machine: see what grew since last month

## Contributing

Issues and pull requests are welcome. Please keep the tests passing and use [Conventional Commits](https://www.conventionalcommits.org).

## License

[MIT](LICENSE). Third-party components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

If you like the idea, a star helps other people find it.

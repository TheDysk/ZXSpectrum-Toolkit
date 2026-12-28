# ZX Spectrum Development & Preservation Suite 0.9.0

This is a pre-release. More changes and testing are planned before 1.0.

Five Windows programs for the 16K, 48K, 128K, +2, +2A, +2B and +3, built on one shared library.

| Program | What it does |
|---|---|
| `ZXSpec-C.exe` | Command-line compiler: Sinclair BASIC to Z80 machine code |
| `ZXSpec-C-win.exe` | The same compiler with an editor, sprite and map designers, memory view and preview |
| `ZXSpec-DC.exe` | Command-line disassembler and BASIC extractor |
| `ZXSpec-DC-win.exe` | Disassembly workbench with links, region marking, graphics scanner and call graph |
| `ZXSpecToolkit-win.exe` | Tapes, disks, snapshots, screens, audio, cheats and batch conversion |

## Running

The programs need 64-bit Windows and the [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0). Keep all the files of the release folder together.

    ZXSpec-C samples\catch.bas -o catch.tap
    ZXSpec-DC game.z80 --html -o out

[The user guide](docs/USER-GUIDE.md) covers every program. In the release folder it is `USER-GUIDE.md`.

## ROMs

No Spectrum ROM is included, and compiling, converting and disassembling work without one. Your own ROM files add the built-in preview, loading of tapes with custom loaders, and RZX replay. Choose their folder in the ROM Manager of any of the Windows programs. Files are recognised by their SHA-256.

## Building

Needs the .NET 8 SDK on Windows.

    dotnet build ZXSpecSuite.sln
    dotnet test
    powershell -ExecutionPolicy Bypass -File publish.ps1

`publish.ps1` (or `build-release.bat`) tests, writes the five programs to `release\`, and fails if a ROM is found there. Options: `-SelfContained` includes .NET, `-SkipTests`, and `-VerifyOnly` repeats only the ROM check.

Tests that need ROMs are skipped unless you put the files in `_dev_roms\`. Git ignores that folder. Never publish it.

## Layout

    src/ZXSpec-Core        the shared library, with no dependencies
    src/ZXSpec-C, -DC      command-line programs
    src/*-win              Windows programs
    src/Shared.Wpf         controls the Windows programs share
    tests/                 automated tests
    docs/TRACEABILITY.md   each requirement, where it is, and how it was checked

## Licence

MIT, see `LICENSE.txt`. The one library used is also MIT, see `THIRD-PARTY-NOTICES.txt`. The licence does not cover Spectrum ROMs, which are not included.

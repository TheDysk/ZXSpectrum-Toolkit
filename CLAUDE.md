# Notes for working on this repository

## Rules that must not be broken
- **Never ship or commit a ROM.** `_dev_roms/`, `*.rom` and `*.zip` are ignored by git. Only hashes and entry-point tables belong in the source (`Roms/RomCatalog.cs`, `Roms/RomSymbols.cs`). `publish.ps1` must keep failing when a ROM is in the output.
- **Clean room.** Do not copy or adapt code from Fuse, SkoolKit, Boriel ZX Basic, BasinC or any other Spectrum tool. Work from hardware and format documentation.
- **Everything targets .NET Framework 4.8**, so that users install nothing. No project in `src` may use a NuGet package.
- The code is C# 12. The types and methods that 4.8 lacks are in `src/ZXSpec-Core/Compat`: spans, `a[1..3]`, JSON, zlib, the option parser. Add to that folder when something newer is needed.
- Logic goes in `ZXSpec-Core`. The five programs only present it.
- The Media Toolkit is GUI only. Do not add a command line for it.

## Commands
    dotnet build ZXSpecSuite.sln
    dotnet test
    dotnet test --filter FullyQualifiedName~CompilerTests
    powershell -File publish.ps1 -SkipTests
    powershell -File publish.ps1 -VerifyOnly

## Where things are
| Area | Folder in `src/ZXSpec-Core` |
|---|---|
| Models, paging, contention | `Models/HardwareProfile.cs`, `Machine/` |
| Z80 decoder, assembler, emulator | `Cpu/` |
| Tokens, 5-byte numbers, listings | `Basic/` |
| File formats | `Formats/`. `MediaIO` is the entry point, `ArchiveModel` is the editable form used by the toolkit |
| Compiler | `Compiler/`: parser, `TypeInference`, `CodeGenerator` (emits text), then the suite's own assembler. Runtime routines are in `RuntimeLibrary.cs`, one `;;name` section each, linked only when used |
| Disassembler | `Decompiler/`: `Analyzer` (tracing), `Listing` (output), `ControlFile` |

`src/Shared.Wpf` is linked into the three Windows programs, not a project.

## Version
Set once, in `Directory.Build.props`. The programs read it from there. The heading of `README.md` also shows it.

## Testing notes
- `[RomFact]` tests need the developer's ROM files in `_dev_roms/` and are skipped without them.
- `MatchesInterpreter` runs each BASIC program twice, once compiled and once in the real ROM's interpreter, and compares the screens. Add a program there for every compiler change.
- Disassembly must assemble back to identical bytes. `WholeRomReassemblesExactly` and `RandomDataAlwaysReassembles` check this.

## Things that are easy to get wrong
- Compiled code that calls the ROM must keep IY at 23610 and restore HL' before returning to BASIC.
- `RUN` clears the screen, and `IF` skips the rest of the whole line.
- `RomManagerView` binds to read-only properties, so those bindings need `Mode=OneWay`. WPF throws only when the view is shown.
- `{x:X2}}}` in an interpolated string prints rubbish on .NET Framework. Write `{x.ToString("X2")}}}`.
- Removing items from a `Dictionary` or `HashSet` while looping over it throws on .NET Framework. Loop over `ToList()`.

# Notes for working on this repository

## Rules that must not be broken
- **Never ship or commit a ROM.** `_dev_roms/`, `*.rom` and `*.zip` are ignored by git. Only hashes and entry-point tables belong in the source (`Roms/RomCatalog.cs`, `Roms/RomSymbols.cs`). `publish.ps1` must keep failing when a ROM is in the output.
- **Clean room.** Do not copy or adapt code from Fuse, SkoolKit, Boriel ZX Basic, BasinC or any other Spectrum tool. Work from hardware and format documentation.
- **Everything targets .NET Framework 4.8**, so that users install nothing. No project in `src` may use a NuGet package.
- The code is C# 12. The types and methods that 4.8 lacks are in `src/ZXSpec-Core/Compat`: spans, `a[1..3]`, JSON, zlib, the option parser. Add to that folder when something newer is needed.
- Logic goes in `ZXSpec-Core`. The five programs only present it.
- The Media Toolkit is GUI only. Do not add a command line for it.
- **Spectrum only.** ZX81 support belongs to the sister project, [ZX81-Toolkit](https://github.com/TheDysk/ZX81-Toolkit). When a feature is added there, consider it here too, but leave out what only makes sense on a ZX81 (FAST and SLOW, the display file, `.p` files, 1K limits).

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
| Tokens, 5-byte numbers, listings | `Basic/`. `ListingTools` renumbers and resolves labels, `ProgramInspector` edits stored programs and decodes variables |
| System variables, memory map, character sets, dumps | `Machine/MemoryInspector.cs` |
| Drawing on screens | `Graphics/ScreenPainter.cs` |
| File formats | `Formats/`. `MediaIO` is the entry point, `ArchiveModel` is the editable form used by the toolkit |
| Compiler | `Compiler/`: parser, `TypeInference`, `CodeGenerator` (emits text), then the suite's own assembler. Runtime routines are in `RuntimeLibrary.cs`, one `;;name` section each, linked only when used. `BasicOnly` writes ordinary BASIC, `BasicWriter` turns parsed statements back into text |
| Disassembler | `Decompiler/`: `Analyzer` (tracing), `Listing` (output and assembler dialects), `ControlFile`, `ControlMaker` (finds code by running), `Explainer` (words and reports), `RuntimeMatcher` and `BasicRebuilder` (BASIC from compiled code) |

`src/Shared.Wpf` is linked into the three Windows programs, not a project. `Popups` has the help, About and question windows. The Toolkit's inspector is `InspectorWindow` and `InspectorViewModel`.

## Existing machine code
`EmbeddedCode` finds the machine code in a program and the memory it needs. `ProgramImage` builds the BASIC part of the output around it. `docs/MACHINE-CODE.md` says what must happen in each case, and `MachineCodeTests` checks it.
- BASIC starts at 23755, and the text of the first line's `REM` at **23760**, not 23759. There are 6 bytes between the texts of two `REM` lines that follow each other.
- `REM` code stays in place by default (`RemMode.KeepAddress`). The code generator's own output must never overlap an `Obstacle`: a `CLEAR` limit, a `CODE` block or `#RESERVE`. The compiler tries other start addresses, then gives an error.
- Compiled programs must not use 23296 to 23551 or the UDG area for themselves.
- The ROM's tape routines change `$5C74`, which the loader's own `RANDOMIZE USR` still needs. Save and restore it.
- A new sample in `samples/machine-code` is tested automatically. Change the count in `ThereIsASampleForEachWay`.

## The BASIC rebuilder
`BasicRebuilder` follows compiled code one instruction pattern at a time and turns each back into the expression or statement that made it. The patterns mirror `CodeGenerator`. So:
- **Any change to the code generator, the runtime library or the peephole rules needs the same change in `BasicRebuilder`.** `RebuildTests` fails if it is forgotten.
- Runtime routines are found by `RuntimeMatcher`, which assembles each one twice and ignores the bytes that depend on the address. New routines need nothing extra there.
- The result counts as verified only when compiling it again gives identical bytes. Never weaken that check.
- What isn't recognised becomes an `ASM` block with a note. It must not be guessed.

## Copyright notice
- The notice is `Copyright (C) 2026 Simon Round`. It is in `Directory.Build.props`, which the About windows, the command-line help and the file properties read, and in `LICENSE.txt` and the end of `README.md`. Change all three together.
- The author's email address appears only in the About windows. `Popups.Contact()` builds it from pieces, with the `@` written as `\u0040`. Never put the address in plain text in any file. Some editing tools turn `\u0040` into a literal `@`, so check it after changing that file.

## Version
Set once, in `Directory.Build.props`. The programs read it from there. `README.md` and `KNOWN_ISSUES.md` also mention it, and so does `COMMAND_COVERAGE.md`. A release tag must match it. Add an entry to `VERSION_HISTORY.md` for each version.

## Documentation
- `README.md` is the user guide. It has one section for each Windows program, which comes first. The command-line programs are described in their own section at the end of the Windows program they belong to. Keep new text in that order.
- What happens to existing machine code goes in `docs/MACHINE-CODE.md`, with a short version in the README. Limits go in `KNOWN_ISSUES.md`. Differences from Spectrum BASIC go in `COMMAND_COVERAGE.md`, every feature in one line in `FEATURE_LIST.md`, ideas in `ROADMAP.md`, checks that have to be made by hand in `TEST_PLAN.md`, and where each feature is and how it was checked in `docs/TRACEABILITY.md`.
- Each Windows program has its own help text (`HelpText` in its view model). Update it with the README.
- `CodeEditor` must not ask its text box where lines are while it draws (`LineCount`, `GetRectFromCharacterIndex`). During a layout the box has no answer, and the text vanishes while typing.
- Use `UiHelper.AcceptFiles` for dropped files. A plain `Drop` handler never sees a file that lands on a text box.
- Settings that change the compiled program belong on the compiler's toolbar. Its Build menu is for actions only.
- Every command-line option has a row in the README saying where it is in the Windows program.

## Testing notes
- `[RomFact]` tests need the developer's ROM files in `_dev_roms/` and are skipped without them.
- `MatchesInterpreter` runs each BASIC program twice, once compiled and once in the real ROM's interpreter, and compares the screens. Add a program there for every compiler change. `RebuildTests` uses the same programs.
- Disassembly must assemble back to identical bytes. `WholeRomReassemblesExactly` and `RandomDataAlwaysReassembles` check this. The `ED`, `DD` and `FD` forms that assemblers write differently are given as `DEFB`.
- GUI checks have only been done under Wine. Its .NET Framework replacement has a faulty text box (an error naming `characterHit`), which is not a fault in the suite.

## Things that are easy to get wrong
- Compiled code that calls the ROM must keep IY at 23610 and restore HL' before returning to BASIC.
- `RUN` clears the screen, and `IF` skips the rest of the whole line.
- `RomManagerView` binds to read-only properties, so those bindings need `Mode=OneWay`. WPF throws only when the view is shown.
- `{x:X2}}}` in an interpolated string prints rubbish on .NET Framework. Write `{x.ToString("X2")}}}`.
- A `CliOption` value can be `string`, `int`, `int?`, `bool`, `string[]`, `FileInfo` or `DirectoryInfo`. Other types throw when the option is used.
- `M()` in `BasicRebuilder` overwrites the captured values and length each time it is called. Copy them before testing another pattern.
- Removing items from a `Dictionary` or `HashSet` while looping over it throws on .NET Framework. Loop over `ToList()`.

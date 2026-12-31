# Traceability

Every item of the v1.0 specification and the feature list, where it is, and how it was checked.

**Checked** column: *Test* = automated test, *GUI* = operated by hand in the Windows program (under Wine on Linux, not on a real Windows PC), *Run* = command run and output inspected, *Built* = compiles but was not exercised. Core paths are inside `src/ZXSpec-Core`.

## Specification

### 1 and 3. Deliverables and architecture
| Requirement | Where | Checked |
|---|---|---|
| Shared core with no dependencies | `ZXSpec-Core` | Project file has no packages. Newer library features are in `Compat/`. Test: CompatTests |
| Target framework | .NET Framework 4.8 instead of the .NET 8 in the brief, at the owner's request, so that nothing has to be installed | All tests also pass on Mono, a .NET Framework compatible runtime |
| Five programs | `src/ZXSpec-C`, `-C-win`, `-DC`, `-DC-win`, `ZXSpecToolkit-win` | Run, GUI |
| Clean-room code | All of `src` | Written from documentation, see `CLAUDE.md` |
| SpectrumMachineState | `Machine/SpectrumMachineState.cs` | Test: HardwareTests |
| MediaContainer | `Formats/MediaContainer.cs` | Test: FilesMoveBetweenFormats |
| Shared `.zxproj` and `.ctl` | `Projects/ZxProject.cs`, `Decompiler/ControlFile.cs` | Test: ProjectFilesRoundTrip, ControlFileOverridesAndRoundTrips |

### 2. Hardware models and ROMs
| Requirement | Where | Checked |
|---|---|---|
| 16K, 48K, 128K, +2, +2A, +2B, +3 | `Models/HardwareProfile.cs` | Test: AllSevenModelsExist, EveryModelRunsCompiledCode |
| 16K default origin and memory ceiling | `HardwareProfile`, `Compiler/BasicCompiler.cs` | Test: Spectrum16KHasNoUpperRam, MapReportAndMemoryLimit |
| Port $7FFD and $1FFD paging, all-RAM modes, four ROMs | `SpectrumMachineState` | Test: Port7FFDPagesRamAndRom, Port1FFDAllRamModes, Plus3SelectsFourRoms |
| Contended memory and warning for code placed there | `HardwareProfile`, `BasicCompiler` | Test: ContendedBanksFollowTheHardware, Warnings |
| System variable warning, IY and HL' kept | `CodeGenerator`, `BasicCompiler` | Test: Warnings, MatchesInterpreter |
| Second screen (double buffering) | `FLIP`, `SpectrumMachineState.ScreenBank` | Test: BankedAssetsAndCode, ShadowScreen |
| No ROMs shipped, features work without them | `Roms/RomCatalog.cs`, `Roms/RomSymbols.cs` | Test: RomCatalogueHoldsOnlyHashes; `publish.ps1` |
| ROM folder, SHA-256 and CRC32, mapping to models | `Roms/RomRepository.cs`, `--rom-dir`, ROM Manager | Test: RepositoryRecognisesEveryDevelopmentRom; GUI |

### 4. Self-starting output
| Requirement | Where | Checked |
|---|---|---|
| BASIC loader, CLEAR, colours, USR | `Compiler/BasicCompiler.cs` | Test: MatchesInterpreter loads each program this way |
| Loading screen | same | Test: SplashScreenIsShownWhileLoading |
| Bank blocks with paging stubs | same | Test: BankedAssetsAndCode |
| +3 disk | `Formats/DiskFormats.cs` | Test: Plus3DosReadsOurDisk (real +3 ROM), OtherFormatsRun |

### 5. Compiler
| Requirement | Where | Checked |
|---|---|---|
| 48K, 128K and +3 BASIC | `BasicParser`, `CodeGenerator`, `PlayCompiler` | Test: MatchesInterpreter, PlayDrivesTheAyChip, Plus3DiskCommands. **Partial**: see *Known gaps* |
| Whole numbers and 5-byte numbers | `TypeInference`, `CodeGenerator` | Test: IntegerInference, MatchesInterpreterWithFloatsAndChecks |
| REM machine code: kept in place, or moved | `EmbeddedCode`, `RemRelocator` | Test: MachineCodeTests, RemCodeIsRelocated, RemCodeCanStayAtItsAddress |
| DATA tables, UDG block copies | `CodeGenerator` | Test: UdgDirectiveAndLoops, MatchesInterpreter |
| `#SPRITE`, `#UDG`, `#MAP` with RLE, `#BANK` | `BasicParser` | Test: SpritesAndMapsDraw, BankRulesAreChecked |
| Only used routines linked | `RuntimeLibrary` | Test: OnlyUsedRoutinesAreLinked |
| Every command-line option | `src/ZXSpec-C/Program.cs` | Run; `--run` Built only |
| Editor with highlighting and keyboard | `ZXSpec-C-win` | GUI. Typing was checked with the editor file built against the WPF of .NET 8, because Wine's .NET Framework replacement has a faulty text box |
| UDG, sprite and map designers | `ZXSpec-C-win/Designers.cs` | GUI; Test: DesignerBlocksUpdateTheSource |
| Live memory and bank view | `ZXSpec-C-win/MemoryMapView.cs` | GUI |
| Assembly beside the source, jump to errors | `ZXSpec-C-win` | GUI |
| Start in an emulator | `SuiteSettings.LaunchEmulator` | Built only. No external emulator was available |

### 6. Decompiler
| Requirement | Where | Checked |
|---|---|---|
| Code and data split across banks | `Decompiler/Analyzer.cs` | Test: SeparatesCodeTextWordsAndSpace, TracesAcrossRamBanks |
| BASIC listings, exact numbers kept | `Basic/BasicProgram.cs`, `Decompiler/BasicExtractor.cs` | Test: ListingRoundTrips, HiddenNumbersAreRevealed |
| ROM, port and system variable comments | `Roms/RomSymbols.cs`, `Analyzer` | Test: AnnotatesHardwareRomAndSystemVariables |
| Cross references, self-modifying code | `Analyzer`, `Listing` | Test: CallGraphFindsDependencies, SeparatesCodeTextWordsAndSpace |
| Every command-line option | `src/ZXSpec-DC/Program.cs` | Run |
| Trace maps and RZX | `ControlFile.cs` (TraceMap), `Formats/SnapshotFormats.cs` | Test: TraceMapsForceCode, RzxRoundTrip. Only tested with files made here |
| Links, history, bookmarks | `ZXSpec-DC-win` | GUI; bookmarks Built only |
| Marking regions, saving the control file | same | GUI |
| Graphics scanner, width 1 to 32 | same | GUI; Test: SpriteScannerFindsGraphics |
| Call graph, bank switcher | same | GUI |

### 7.1 Formats
| Format | Where (`Formats/`) | Checked |
|---|---|---|
| TAP | `TapeFormats.cs` | Test: TapDetectsAndRepairsChecksums, TapSurvivesUneditedIncludingBadChecksums; GUI |
| TZX $10 to $15, $20, $32 and others, loader audit | `TapeFormats.cs` | Test: TzxKeepsTurboBlocksWhenOtherEntriesChange, StandardBlockPulsesMatchTheRomTimings; GUI |
| SNA 48K and 128K | `SnapshotFormats.cs` | Test: SnaSizesAreExact |
| Z80 v1, v2, v3 | `SnapshotFormats.cs` | Test: Z80Versions, Z80CompressionEdgeCases |
| SZX | `SnapshotFormats.cs` | Test: FormatTests snapshot round trips |
| TRD, SCL | `DiskFormats.cs` | Test: TrdLayout, SclChecksumIsVerified. Not tried with a real TR-DOS ROM |
| DSK | `DiskFormats.cs` | Test: Plus3DosReadsOurDisk, DskHoldsLargeFilesAndFillsUp |
| MDR | `DiskFormats.cs` | Test: MdrChecksums. Not tried with a real Interface 1 ROM |
| ROM, IF2 | `DiskFormats.cs` | Test: RomCartridgeIsPaddedTo16K, CartridgeRunsWithoutTheBasicRom |
| HDF | `HdfImage.cs` | Test: HdfFat16, HdfArchivesAddReplaceAndDelete. **Partial**: root folder writes, 8.3 names |
| SCR 6912, 6913, 6976 | `Graphics/ScreenImage.cs` | Test: ScreenVariants |
| RZX snapshot and inputs | `SnapshotFormats.cs` | Test: RzxRoundTrip |
| WAV, VOC | `Audio/TapeAudio.cs` | Test: AudioDecodesAtEverySpeed, AudioDecodesWithNoiseHumAndLowVolume. Not tried with a real cassette |
| POK | `PokFile.cs` | Test: PokParsesAppliesAndWrites; GUI |

### 7.2 Media Toolkit
| Requirement | Where (`src/ZXSpecToolkit-win`) | Checked |
|---|---|---|
| Side-by-side panes with tabs, drag between them | `ArchivePaneView`, `ArchiveViews.cs` | GUI |
| Drag to and from Explorer | same | Built only |
| Reorder, headers, checksum repair, loader | same; Core `ArchiveModel`, `LoaderGenerator` | Test: ToolkitTests, GeneratedLoaderStartsTheProgramOnTheRealRom; GUI for the loader |
| Screen studio with live dithering and clash control | `ScreenStudio` | GUI; Test: ScreenConversionReproducesASpectrumScreen |
| Registers, ports, banks, hex editing, export | `SnapshotStudio` | GUI for registers, ports and banks; exports Built only |
| POKE patcher | `TrainerStudio` | GUI: patched snapshot differed only at the two addresses |
| Pulse view, playback, WAV export at 1x, 2x, 3x | `TapeDeck`, `WaveView` | GUI (no speaker was attached); Test for the audio itself |
| ROM Manager | `Shared.Wpf/RomManagerView` | GUI |
| Batch conversion, screens from a folder | `BatchStudio`; Core `BatchConverter` | Test: BatchConversion; GUI |

## Feature list
| Item | Where |
|---|---|
| Text or tokenised input | `BasicCompiler.LoadSource`. Test: SourceCanComeFromATape |
| BYTE and INTEGER types | `#BYTE`, `#INT` |
| `ASM ... END ASM`, `#ORG` | `BasicParser`. Test: AsmBlocksAndLabels |
| ROM calls for PRINT, PLOT, DRAW, BEEP, INKEY$ | `CodeGenerator` |
| Labels in output that can be assembled again | Test: CompiledProgramsCanBeDisassembledAndRebuilt, WholeRomReassemblesExactly |
| BASIC loaders that POKE machine code | Test: PokedMachineCodeIsRecovered |
| Tape inspector, split, merge, delete, reorder | Media Toolkit, Archives |
| Header and loader generator | *Insert loader* |
| PNG or BMP to screen and back | Screen studio |
| tap2sna, sna2tap, memory ranges to tape | *Save as loading tape*, *Range to .bin or .tap*, batch conversion. Test: SnapshotTapeReloadsOnTheRealRom |

The feature list describes a command-line tape tool (`zxtap`). The later specification replaces it with the Windows-only Media Toolkit, so there is no command line for it.

## Added in 0.9.2, after the ZX81 BASIC Toolkit
| Feature | Where | Checked |
|---|---|---|
| BASIC only output | `Compiler/BasicOnly.cs` | Test: ListingToolTests, run by the real ROMs; GUI |
| Renumber, labels to numbers | `Basic/ListingTools.cs` | Test: RenumberChangesEveryReference, RenumberedProgramsRunTheSame; GUI for Renumber |
| Build as, start by itself, sizes | `ZXSpec-C-win`, `CompileResult.Summary` | Test: SummaryTellsTheSizes, AutoRunCanBeTurnedOff; Build as Built only |
| BASIC rebuilt from machine code | `Decompiler/BasicRebuilder.cs`, `RuntimeMatcher.cs` | Test: RebuildTests, every test program in five settings, all identical; Run on tape, disk and snapshot files |
| Explanations and report | `Decompiler/Explainer.cs` | Test: EveryInstructionHasWords, RoutinesAndReport; GUI |
| pasmo, sjasmplus and z88dk source | `Decompiler/Listing.cs` | Run: every instruction and a sample assembled with pasmo 0.5.3 and sjasmplus to the same bytes. z88dk not tried |
| Finding code by running | `Decompiler/ControlMaker.cs` | Test: RunningFindsCodeBehindCalculatedJumps; GUI |
| Control file used by itself | `ControlMaker.Beside` | Test: SidecarControlFile |
| Editable BASIC tab, tape from it | `ZXSpec-DC-win` | GUI: the tape made from a rebuilt listing was identical to the original |
| Recording settings and times | `Audio/TapeAudio.cs` | Test: AudioOptionTests; GUI in the Toolkit |
| Extract files | `Formats/FileExtractor.cs` | Test: Extraction; Run |
| Inspector: BASIC, hidden numbers, REM | `Basic/ProgramInspector.cs`, `InspectorWindow` | Test: InspectorTests; GUI |
| Inspector: system variables, map, fonts | `Machine/MemoryInspector.cs` | Test: InspectorTests; GUI |
| Inspector: drawing | `Graphics/ScreenPainter.cs`, `ScreenCanvas` | Test: ScreenPainter; GUI for pixels |
| Run from the Toolkit | `ArchiveViews.cs`, `StudioViewModels.cs` | Built only. No emulator was available |
| Release workflow | `.github/workflows/release.yml` | Not run |

Left out because they belong to the ZX81: FAST and SLOW, the ZX81 display file and character set, `.p` and `.81` files, 1K and 2K limits, and ZX80 programs.

## Added in 0.9.3: existing machine code
The tests are in `MachineCodeTests`. Each makes a tape, runs it with the real ROM as BASIC, compiles it, runs that too, and compares the screens. The first eight are the ones in the machine code specification.

| Case | Where | Checked |
|---|---|---|
| 1. `CALL` a `REM` and use the result | `Compiler/EmbeddedCode.cs`, `ProgramImage` | Test01_CallAndReturnValue, UsrReturnsBc |
| 2. Absolute jumps in a `REM` | the same | Test02_AbsoluteJumpAndCall, AddressTablesInARem |
| 3. Several and calculated entry points | the same | Test03_SeveralAndCalculatedEntryPoints, AddressesInVariablesAndFromProg |
| 4. Data across `REM` lines | the same | Test04_DataAcrossRemLines, EveryByteOfARemSurvives |
| 5. Hidden and unusual line numbers | `BasicParser`, `BasicProgram.Split` | Test05_HiddenLines, RepeatedAndHighLineNumbers |
| 6. `CLEAR` and a `DATA` loader | `BasicCompiler.Blocked` | Test06_ClearAndDataLoader, LowClearMovesTheProgram, StringsStopAtClear, NoRoomBelowClearIsAnError |
| 7. Code in a string | `CodeGenerator.PeekVars` | Test07_CodeInAString, StringsFoundInOtherWays |
| 8. Printer buffer and UDGs | `BasicCompiler` | Test08_PrinterBufferAndUdgs |
| `CODE` blocks | `#BLOCK`, `#BLOCKS` | CodeBlocksStayOnTheTape, BlocksAndReservedMemoryAreKeptClear |
| Samples | `samples/machine-code` | SamplesRunTheSameCompiledAndNot |

The specification gives 23759 for the start of the `REM` text. That is the address of the `REM` keyword. The text starts at 23760, so the tests use that, and the addresses inside the code of test 2 follow from it. Line 32768 in test 5 is last in the program, because a Spectrum stops reading there. The loop in test 6 ends where its data does.

## Known gaps
| Gap | Reason |
|---|---|
| `VAL` and `INPUT` do not see the program's variable names | Compiled variables have no names at run time |
| `PLAY` needs fixed strings | Music is prepared while compiling |
| No LOAD or SAVE of BASIC programs, no `MERGE`, `CONTINUE`, `FORMAT` or Microdrive commands in compiled programs | They act on the BASIC interpreter's own program. The compiler reports an error |
| Snapshot to tape overwrites 256 bytes of the screen picture | The restart code has to live somewhere |
| Never run on a real Windows PC, a real Spectrum or a third-party emulator | None was available |

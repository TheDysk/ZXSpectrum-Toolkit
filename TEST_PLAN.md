# Test plan

What still has to be tried by hand before version 1.0. The automatic tests can't cover these, because they need a real Windows PC, a real Spectrum or other people's software.

Tick an item when it passes. If it fails, add it to [KNOWN_ISSUES.md](KNOWN_ISSUES.md) or open an [issue](../../issues), and say which version you used. What the automatic tests cover is in [docs/TRACEABILITY.md](docs/TRACEABILITY.md).

| Part | Needs |
|---|---|
| [1. Windows](#1-windows) | A Windows 10 or 11 PC. Some steps need your own ROMs |
| [2. Emulators](#2-emulators) | One or more Spectrum emulators |
| [3. A real Spectrum](#3-a-real-spectrum) | A Spectrum, and a way to load tapes |
| [4. Real cassettes](#4-real-cassettes) | Old cassettes and a player |
| [5. TR-DOS and Microdrive](#5-tr-dos-and-microdrive) | The original TR-DOS and Interface 1 ROMs |
| [6. Other tools](#6-other-tools) | z88dk |

Do part 1 first. Parts 2 to 6 can be done in any order.

**To check a compiled program**, build it twice: once as **Machine code** and once as **BASIC only**. Both should show the same results. The compiled one is faster.

## 1. Windows

So far the programs have only been run under Wine on Linux.

### All three programs

- [ ] Each starts on a PC with nothing extra installed.
- [ ] Windows SmartScreen or antivirus warnings, if any, are noted.
- [ ] Text and buttons are sharp and not cut off at 100%, 150% and 200% display scaling.
- [ ] Files can be dragged from Explorer onto any part of the window, including text boxes.
- [ ] **About** and the help open and can be read.
- [ ] The ROM Manager finds your ROM folder and shows "SHA-256 verified". The choice is still there after a restart.

### Compiler

- [ ] Type a short program. The text stays in view, and the assembly and any problems update as you type.
- [ ] Press F5 with `samples\catch.bas` open. A tape is made next to it.
- [ ] Press F7. The preview runs at the right speed and takes key presses.
- [ ] Each setting on both toolbar rows can be changed, and its tooltip shows.
- [ ] Choose a loading screen with the file window, build, then remove it.
- [ ] Save a project, close the program and open the project. Every setting comes back.
- [ ] Open an old tape that has machine code in it, build it and preview it.
- [ ] Draw a sprite, a tile and a map, and use them in a program.

### Decompiler

- [ ] Open a snapshot and a tape. The code, graphics and BASIC are shown.
- [ ] Mark some memory as data, save the control file and open it again.
- [ ] Save the assembly and a report.
- [ ] Rebuild the BASIC of a program made by the compiler.

### Media Toolkit

- [ ] Drag files between the two archive panes, in from Windows Explorer and out to it.
- [ ] Right-click a file in an archive, and try each item on the menu.
- [ ] Change a BASIC program in the inspector, save the archive and open it again.
- [ ] Turn a photo into a screen and save it as a tape.
- [ ] Play a tape through the PC's sound output.
- [ ] Convert a folder of files to another format.

### Command line

- [ ] `ZXSpec-C` and `ZXSpec-DC` work in Command Prompt and in PowerShell, with a file name that has a space in it.

## 2. Emulators

So far the output has only been run in the suite's own emulator.

- [ ] **Run in emulator** (F6) starts your emulator with the program.
- [ ] `samples\catch.bas` runs from each format the emulator opens: `.tap`, `.tzx`, `.wav`, `.dsk`, `.sna`, `.z80` and `.szx`.
- [ ] `samples\music-128k.bas` and `samples\banked-sprites-128k.bas` run on a 128K.
- [ ] Each program in `samples\machine-code` gives the same results compiled as it does in BASIC only.
- [ ] A `.rom` file made by the compiler starts as a cartridge.
- [ ] Snapshots and tapes saved by the Media Toolkit open and run.

Note the name and version of each emulator.

## 3. A real Spectrum

- [ ] Play `samples\catch.bas` from the Tape deck into the EAR socket. It loads and runs.
- [ ] A tape with a loading screen loads and runs.
- [ ] The keyboard, the colours and `BEEP` are right.
- [ ] `samples\machine-code\1-one-rem-line.bas` and `8-printer-buffer-and-udg.bas` give the right results.
- [ ] If you have a 128K or +2, `samples\music-128k.bas` plays.
- [ ] If you have a +3, or a drive emulator for one, a `.dsk` file starts by itself.

Note the model and how the program was loaded.

## 4. Real cassettes

So far only recordings with made-up noise have been read.

- [ ] Record a cassette that still loads on a Spectrum, as a `.wav` file. Open it in the Tape deck. Every block reads without errors.
- [ ] Save the result as a tape file and run it in an emulator.
- [ ] Try a worn or noisy cassette, with **Reading options** set to try them all.
- [ ] Try a cassette with a turbo loader.

Keep recordings that fail. They are the most useful ones for improving the reader, but don't publish recordings of commercial games.

## 5. TR-DOS and Microdrive

These files have never been tried with the original ROMs. Use an emulator that supports them, or the real hardware.

- [ ] A `.trd` and an `.scl` file made by the compiler list their files and start with `RUN`.
- [ ] An `.mdr` file made by the compiler lists its files with `CAT 1` and starts with `RUN`.
- [ ] Files added to a disk or cartridge in the Media Toolkit load.
- [ ] A disk and a cartridge written by the original system open in the Media Toolkit, with every file listed.

## 6. Other tools

- [ ] Source that the decompiler writes for z88dk assembles with z88dk and gives the same bytes. Source for pasmo and sjasmplus has already passed.
- [ ] The GitHub release workflow builds the Windows zip.

## Results

| Date | Version | Part | Tested with | Result |
|---|---|---|---|---|
| | | | | |

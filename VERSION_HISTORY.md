# Version history

The changes in each version, newest first. Known problems are listed in [KNOWN_ISSUES.md](KNOWN_ISSUES.md).

All five programs have the same version number.

---

## 0.9.7 (1 January 2027)

### Added

- Media Toolkit: right-click a file in an archive for a menu with Inspect, Copy across, Extract, Move up, Move down, Delete and Add files.

### Changed

- A file dragged from one archive to the other is selected when it arrives, so you can change or delete it straight away.

### Fixed

- The Delete key did nothing in the list of files in an archive.

Compiled programs are the same as those from 0.9.6.

---

## 0.9.6 (1 January 2027)

### Fixed

- The text in the compiler's editor disappeared while you typed, and came back when you stopped. It now stays in view. The assembly view had the same fault.

### Changed

- The editor redraws much faster in long listings, because it only works out the lines that changed.

Compiled programs are the same as those from 0.9.5.

---

## 0.9.5 (1 January 2027)

### Fixed

- Dropping a file on the compiler's editor did nothing. Files can now be dropped anywhere on the compiler and decompiler windows, and on any part of the Media Toolkit's Archives, Screen studio, Snapshots, Trainers, Tape deck and Batch convert tabs.

Compiled programs are the same as those from 0.9.4.

---

## 0.9.4 (31 December 2026)

### Changed

- The settings in the compiler's **Build** menu are now on a second row of the toolbar, where you can see them: Auto-start, Debug checks, Allow BREAK, Keep REM code and the loading screen. The menu keeps the actions.
- Allow BREAK shows as on while Debug checks is on, because Debug checks always lets BREAK work.
- Settings that have no effect on **BASIC only** are greyed out.
- The README explains each setting.
- Every feature is listed in [FEATURE_LIST.md](FEATURE_LIST.md).
- New ideas in [ROADMAP.md](ROADMAP.md). What still has to be tested by hand is now in [TEST_PLAN.md](TEST_PLAN.md).

Compiled programs are the same as those from 0.9.3.

---

## 0.9.3 (31 December 2026)

Machine code that is already in a BASIC program now keeps working, wherever it is. [docs/MACHINE-CODE.md](docs/MACHINE-CODE.md) covers every case.

### Added

- Machine code in any `REM` line stays at its original address: several lines together, line 0, hidden lines numbered 10000 and above, and lines further down the program.
- `CLEAR` is obeyed. The program, its variables and its strings stay below the address, and `CLEAR` sets RAMTOP. A program that can't fit is an error.
- `PEEK 23627` and `PEEK 23628` find machine code kept in a string.
- `CODE` blocks that follow a program on its tape are copied to the new tape. New directives: `#BLOCK`, `#BLOCKS`, `#RESERVE`, `#ADDRESS` and `#STORED_ORDER`.
- Warnings when a program `POKE`s or calls memory that it uses itself, or a 128K model's paging area.
- Nine samples in `samples/machine-code`.
- The README explains every box on the toolbar, and the help window explains **Origin**.

### Changed

- `REM` code is kept in place by default. Before, it was moved, which broke calculated addresses and address tables. Use `--preserve-rem relocate` or the **Build** menu for the old way.
- Saving `REM` code to `.trd`, `.scl` or `.mdr` without moving it is an error, because those systems move BASIC.
- A line numbered 16384 or more ends the program, as on a Spectrum.

### Fixed

- A compiled program that used `LOAD`, `SAVE` or `VERIFY` could crash when it finished.
- After a loop such as `FOR a=60000 TO 60063: READ b: POKE a,b: NEXT a`, the loop variable was negative.
- Snapshots no longer use the printer buffer when they start.

---

## 0.9.2 (31 December 2026)

Adds what the ZX81 BASIC Toolkit could do and this suite could not, leaving out what only makes sense on a ZX81.

### Added: compiler

- **BASIC only** output: saves a listing as ordinary Spectrum BASIC, with every line checked. Also `--basic-only` and `#BASIC_ONLY`.
- **Renumber lines** and **Labels to line numbers**, in the Tools menu and as `--renumber` and `--line-numbers`.
- **Build as**, and a choice not to start by itself (`--no-autorun`).
- The size of the program, its variables and the file after each build.

### Added: decompiler

- **Rebuilds BASIC** from programs made by `ZXSpec-C`, and proves it by compiling it again and comparing every byte.
- **Explain in words**: each instruction in plain English, and a summary of each routine with the nearest BASIC. Also `--explain`.
- **Report** on the whole program (`--report`).
- **Find code by running the program** with your ROM (`--make-ctl`).
- Source for **pasmo**, **sjasmplus** and **z88dk** (`--syntax`).
- The BASIC tab can be edited, saved and made into a tape.
- A control file next to the program is used by itself, on the command line as well.
- **Extract files** (`--extract`).
- Choices for reading difficult recordings, and the time of each block and error.
- Web pages show pictures of graphics in the listing.

### Added: Media Toolkit

- **Inspector** for files and snapshots: BASIC with hidden numbers and saved variables, memory with explained instructions, graphics with a character set finder, drawing on screens, system variables and a memory map.
- Machine code can be put into a `REM` line.
- **Run** in your emulator from Archives and Snapshots.
- **Reading options** for recordings.

### Added: all three

- **How it works** and **About** in the Help menu.
- [COMMAND_COVERAGE.md](COMMAND_COVERAGE.md) and [ROADMAP.md](ROADMAP.md).
- A GitHub workflow that tests, builds and publishes a release.

### Changed

- The copyright notice names Simon Round, and is in the About windows, the command-line help, the README and the licence.

### Fixed

- Two rare Z80 instruction forms (`ED 63` and `ED 6B`) were read as 2 bytes instead of 4, which put the disassembly after them out of step.
- 128K tapes made by `ZXSpec-C` were disassembled with their bank data in bank 0.

Compiled programs are the same as those from 0.9.1, byte for byte.

---

## 0.9.1 (29 December 2026)

### Changed

- **Nothing to install.** All five programs now use .NET Framework 4.8, which is already part of Windows 11, and of Windows 10 from version 1903. Version 0.9.0 needed the .NET 8 Desktop Runtime.
- The release is smaller and contains no third-party libraries.
- Wrong command-line options now give exit code 2, as documented.
- The documentation starts with the Windows programs. The command-line programs have their own sections after them.

Projects and settings from 0.9.0 still open.

---

## 0.9.0 (28 December 2026)

First version: the compiler and the decompiler, each as a Windows program and a command-line program, and the Media Toolkit.

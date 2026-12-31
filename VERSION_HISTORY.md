# Version history

The changes in each version, newest first. Known problems are listed in [KNOWN_ISSUES.md](KNOWN_ISSUES.md).

All five programs have the same version number.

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

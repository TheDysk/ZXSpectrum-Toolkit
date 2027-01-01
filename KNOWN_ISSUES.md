# Known issues

Problems and limits in the current version (0.9.7), with ways round them where there are any.

## Reporting a problem

Please open an [issue on GitHub](../../issues) with:

- the file or listing, and which program and version you used;
- the options you chose, such as the model and output format;
- what you expected, and what happened.

## Not tested yet

The steps for testing these are in [TEST_PLAN.md](TEST_PLAN.md).

- The programs have been tested under Wine on Linux, but not on a real Windows PC.
- Output has been tested in the suite's own emulator with real ROMs, but not on a real Spectrum or in other emulators.
- `.trd`, `.scl` and `.mdr` files have not been tried with the original TR-DOS and Interface 1 ROMs.
- **Run in emulator** has not been tried with a real emulator.
- Source for pasmo and sjasmplus was assembled with those programs and gave the same bytes. The z88dk version was not tried with z88dk itself.
- Tape recordings have been tested with made-up noise, but not with a real cassette.

## All the Windows programs

- Windows doesn't let you drag files from Explorer onto a program that is running as administrator. Start the programs normally, or use **Open**.

## Compiler

- `VAL` and `INPUT` accept numbers and expressions, but not the names of the program's variables.
- `PLAY` needs strings that never change, because the music is prepared when the program is compiled. Only three channels are played, without MIDI.
- `LOAD` and `SAVE` work with CODE, SCREEN$ and arrays, but not with BASIC programs.
- `MERGE`, `CONTINUE`, `FORMAT` and the Microdrive commands give an error.
- `LIST` and `LLIST` are ignored, because a compiled program has no listing.
- Machine code in a string only works if that string is the first variable the program makes, and keeps its length.
- Machine code that reads or changes the BASIC program, or finds BASIC variables by name, doesn't work in a compiled program. Use **BASIC only**.
- `LOAD` in a compiled program always reads the tape. `CODE` blocks copied to a disk or cartridge aren't found, and snapshots leave them out.
- Machine code in `REM` lines can't stay at its address in `.trd`, `.scl` and `.mdr` files, which move BASIC. In `.bin` files it is always moved.
- Projects saved by version 0.9.2 or earlier still move `REM` code. Turn on **Keep REM code** on the toolbar and save them again.
- `INPUT` can delete characters, but the cursor can't be moved.
- `.rom` cartridges can't use the Spectrum's ROM, so only part of BASIC compiles to them. The compiler names the statement that doesn't.

## Decompiler

- Code that is only reached through calculated jumps may be shown as data. Use **Find code by running the program**, mark it as code, add an entry point, or import an execution trace.
- Finding code by running only finds what runs. Give the keys that start the game to reach more of it.
- Games with their own tape loader don't open in the Windows decompiler. Open them on the Media Toolkit's **Snapshots** tab and save a snapshot, or use `--run-tape` on the command line.
- BASIC can only be rebuilt from programs made by the same version of `ZXSpec-C`. `PLAY` tunes, comments and variable names can't be recovered.
- Compiled BASIC with hand-written assembly that isn't reached with `USR @label` may not be rebuilt completely. The report says so.
- Other assemblers have no way to write RAM banks that share addresses, so each bank gets its own file.

## Media Toolkit

- In a snapshot, a changed BASIC program must keep its length. To make bigger changes, save the listing and make a tape from it.
- **Find character sets** looks for all 96 characters in the usual order. Games that keep only part of a set, or in another order, need finding by eye.
- A snapshot saved as a tape loses 256 bytes of its picture. The code that restarts the program needs the space.
- Hard disk images: files can only be written to the root folder, with short names (8 letters and a 3-letter extension).
- Cheats for tapes and disks only reach plain CODE blocks. For packed or protected games, patch a snapshot instead.
- Audio at 2x and 3x speed needs a turbo loader on the Spectrum.

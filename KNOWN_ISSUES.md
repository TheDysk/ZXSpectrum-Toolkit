# Known issues

Problems and limits in the current version (0.9.1), with ways round them where there are any.

## Reporting a problem

Please open an [issue on GitHub](../../issues) with:

- the file or listing, and which program and version you used;
- the options you chose, such as the model and output format;
- what you expected, and what happened.

## Not tested yet

- The programs have been tested under Wine on Linux, but not on a real Windows PC.
- Output has been tested in the suite's own emulator with real ROMs, but not on a real Spectrum or in other emulators.
- `.trd`, `.scl` and `.mdr` files have not been tried with the original TR-DOS and Interface 1 ROMs.
- Tape recordings have been tested with made-up noise, but not with a real cassette.

## Compiler

- `VAL` and `INPUT` accept numbers and expressions, but not the names of the program's variables.
- `PLAY` needs strings that never change, because the music is prepared when the program is compiled. Only three channels are played, without MIDI.
- `LOAD` and `SAVE` work with CODE, SCREEN$ and arrays, but not with BASIC programs.
- `MERGE`, `CONTINUE`, `FORMAT` and the Microdrive commands give an error.
- `LIST` and `LLIST` are ignored, because a compiled program has no listing.
- The address in `CLEAR` is ignored. The compiler sets the memory limit itself.
- `INPUT` can delete characters, but the cursor can't be moved.
- `.rom` cartridges can't use the Spectrum's ROM, so only part of BASIC compiles to them. The compiler names the statement that doesn't.

## Decompiler

- Code that is only reached through calculated jumps may be shown as data. Mark it as code, add an entry point, or import an execution trace.
- Games with their own tape loader need `--run-tape` on the command line, or a snapshot taken after loading.

## Media Toolkit

- A snapshot saved as a tape loses 256 bytes of its picture. The code that restarts the program needs the space.
- Hard disk images: files can only be written to the root folder, with short names (8 letters and a 3-letter extension).
- Cheats for tapes and disks only reach plain CODE blocks. For packed or protected games, patch a snapshot instead.
- Audio at 2x and 3x speed needs a turbo loader on the Spectrum.

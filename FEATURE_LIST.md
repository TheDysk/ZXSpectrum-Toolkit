# Feature list

Every feature of version 0.9.7, program by program. The [README](README.md) explains how to use them, and ideas for later versions are in [ROADMAP.md](ROADMAP.md).

- [Compiler for Windows (ZXSpec-C-win)](#compiler-for-windows-zxspec-c-win)
- [Compiler command line (ZXSpec-C)](#compiler-command-line-zxspec-c)
- [Decompiler for Windows (ZXSpec-DC-win)](#decompiler-for-windows-zxspec-dc-win)
- [Decompiler command line (ZXSpec-DC)](#decompiler-command-line-zxspec-dc)
- [Media Toolkit for Windows (ZXSpecToolkit-win)](#media-toolkit-for-windows-zxspectoolkit-win)
- [Shared by all the programs](#shared-by-all-the-programs)

Features marked **(ROM)** need your own copy of the Spectrum's ROM.

## Compiler for Windows (ZXSpec-C-win)

### Editor

- **Syntax colours:** BASIC keywords, numbers, strings and directives are shown in different colours.
- **Live checking:** the program is checked and compiled as you type.
- **Problems list:** shows errors and warnings. Double-click one to go to its line.
- **Error markers:** lines with a problem are marked in the editor.
- **Open and save listings:** plain text `.bas` and `.txt` files.
- **Open old programs:** takes the BASIC out of `.tap`, `.tzx`, `.trd`, `.scl`, `.dsk`, `.mdr`, `.sna`, `.z80` and `.szx` files.
- **Projects:** saves the listing with all its build settings as a `.zxproj` file.
- **Drag and drop:** drop a file on the window to open it.
- **Renumber lines:** gives every line a new number and changes every `GO TO` and `GO SUB` to match.
- **Labels to line numbers:** turns a listing with labels into one a real Spectrum accepts.

### Building

- **Build (F5):** makes the program next to your listing.
- **Build as (Shift+F5):** the same, but asks where to put it.
- **Run in emulator (F6):** builds the program and opens it in your own emulator.
- **Preview (F7):** runs the program inside the window, with the keyboard, pause and restart **(ROM)**.
- **Export assembly:** saves the generated Z80 source with comments.

### Build settings

- **Model:** 16K, 48K, 128K, +2, +2A, +2B or +3.
- **Tape output:** `.tap`, `.tzx` and `.wav`.
- **Disk and Microdrive output:** `.dsk`, `.trd`, `.scl` and `.mdr`.
- **Snapshot output:** `.sna`, `.z80` and `.szx`.
- **Cartridge and raw output:** `.rom` and `.bin`.
- **Machine code or BASIC only:** compiles the listing, or saves it as ordinary Spectrum BASIC.
- **Number handling:** automatic, always 5-byte, or prefer 16-bit.
- **Origin:** sets the address where the compiled code starts.
- **Auto-start:** the program runs as soon as it has loaded.
- **Debug checks:** stops on overflow or a full stack, and reports the line number.
- **Allow BREAK:** lets the BREAK key stop the program.
- **Keep REM code:** leaves machine code in `REM` lines at its original address, or moves it.
- **Loading screen:** shows a `.scr`, `.png`, `.bmp` or `.jpg` picture while the program loads.

### Tabs

- **Assembly:** shows the generated Z80 code, and follows the line you are on.
- **Memory:** shows the program's size, the memory map, bank use, free memory and how each variable is stored.
- **Keyboard:** a Spectrum keyboard. Click any word or symbol on a key to type it.
- **Keyboard extras:** buttons for UDGs, block graphics, colour codes and compiler directives.
- **Sprites:** draw a sprite from 8x8 to 48x32 pixels, or import a picture.
- **Sprite tools:** clear, invert, flip, rotate and move the drawing.
- **Tiles:** draw 8x8 tiles or UDGs with their INK, PAPER and BRIGHT colours.
- **Maps:** paint a map with your tiles, fill or clear it, and pack it to save memory.
- **Update and read from source:** keeps the drawings in step with the listing.

### BASIC language

- **Spectrum BASIC:** compiles nearly all of 48K and 128K BASIC. See [COMMAND_COVERAGE.md](COMMAND_COVERAGE.md).
- **Optional line numbers:** lines without a number are allowed.
- **Labels:** write `@name` on a line and use `GO TO @name`.
- **Comments:** lines that start with `'` are ignored.
- **Long string names:** names such as `score$` are allowed.
- **Fast whole numbers:** used automatically wherever the result stays the same.
- **Tape commands:** `LOAD`, `SAVE` and `VERIFY` for `CODE`, `SCREEN$` and arrays.
- **Disk commands:** `CAT`, `ERASE` and `MOVE` on the +3.
- **Music:** `PLAY` with three channels on 128K models.
- **`SPRITE`:** draws a sprite at any pixel, by reversing, merging with or replacing the background.
- **`MAP`:** draws a map of tiles.
- **`FLIP`:** swaps between the two screens of a 128K model.
- **`BANK`:** pages a 128K memory bank.
- **Inline assembly:** Z80 code between `ASM` and `END ASM`, which can use BASIC variables.

### Directives

- **`#MODEL`:** sets the Spectrum model.
- **`#ORG`:** sets the start address.
- **`#SCREEN`:** sets the loading screen.
- **`#INT`, `#BYTE`, `#FLOAT`:** choose how a variable is stored.
- **`#BREAK`:** lets BREAK stop the program.
- **`#BASIC_ONLY`:** saves ordinary BASIC.
- **`#BANK`:** puts code or graphics in a 128K memory bank.
- **`#INCBIN`:** includes a binary file.
- **`#SPRITE`, `#UDG`, `#MAP`:** define graphics as text, or a sprite from a picture.
- **`#BLOCK`, `#BLOCKS`:** put `CODE` files on the tape after the program.
- **`#RESERVE`:** keeps the program out of an area of memory.
- **`#ADDRESS`, `#STORED_ORDER`:** keep the lines of an old program where they were.

### Existing machine code

- **`REM` lines:** code stays at its address, in one line or several, and in hidden lines.
- **`CLEAR`:** the program stays below the address, or you get an error if it can't.
- **Strings:** `PEEK 23627` and `PEEK 23628` find code kept in the first string.
- **Printer buffer and UDG area:** left alone.
- **`CODE` blocks:** copied from the old tape to the new one.
- **Warnings:** tells you when a program changes or calls memory that it uses itself.

## Compiler command line (ZXSpec-C)

It compiles the same language and makes the same files as the Windows compiler. Its options are:

- **Input:** a listing, a project, or a tape, disk or snapshot with a BASIC program in it.
- **`--model`:** sets the Spectrum model.
- **`--org`:** sets the start address.
- **`--format`:** sets the output format.
- **`-o`, `--output`:** names the output file. Its extension sets the format.
- **`--screen`:** adds a loading screen.
- **`--preserve-rem`:** keeps or moves machine code in `REM` lines.
- **`--math`:** sets how numbers are handled.
- **`--basic-only`:** saves ordinary BASIC.
- **`--no-autorun`:** makes a program that waits for `RUN`.
- **`--renumber`:** writes the listing with new line numbers.
- **`--line-numbers`:** writes the listing with labels turned into line numbers.
- **`--emit-asm`:** also saves the assembly source.
- **`--map`:** prints the memory map and how each variable is stored.
- **`--debug-checks`:** adds the checks for testing.
- **`--break`:** lets BREAK stop the program.
- **`--loader-border`, `--loader-paper`, `--loader-ink`:** set the colours shown while loading.
- **`--name`:** sets the program's name on the tape.
- **`--run`:** opens the result in your emulator.
- **`--emulator`:** chooses the emulator, and remembers it.
- **`--rom-dir`:** checks a folder of ROM files and says which are recognised.
- **`--version`, `--help`:** show the version or the options.
- **Exit codes:** 0, 1 or 2, for use in scripts.

## Decompiler for Windows (ZXSpec-DC-win)

### Opening files

- **Snapshots:** `.sna`, `.z80` and `.szx`.
- **Recordings of play:** `.rzx`.
- **Tapes:** `.tap`, `.tzx` and `.wav`.
- **Disks and Microdrive cartridges:** `.trd`, `.scl`, `.dsk` and `.mdr`.
- **ROMs and cartridges:** `.rom` and `.if2`.
- **Raw binary:** `.bin`, loaded at any address.
- **Projects:** opens and saves `.zxproj` files.
- **Drag and drop:** drop a file on the window to open it.
- **Read the recording again:** tries other settings for a `.wav` that has errors.

### Finding code and data

- **Code and data separation:** follows every jump and call, and sorts the rest into text, tables, graphics and bytes.
- **128K banks:** follows code across the memory banks.
- **Self-modifying code:** finds instructions that the program changes while it runs.
- **Find code by running the program:** runs it in the built-in emulator and marks what was executed **(ROM)**.
- **Import execution trace:** reads a list or bitmap of addresses from an emulator.
- **Replay a recording:** plays an `.rzx` file to find the code it runs **(ROM)**.

### Reading the code

- **Disassembly:** Z80 code with names for ROM routines, system variables and ports.
- **Links:** click a blue instruction to go to the address it uses.
- **Back and Forward:** go through the places you have visited.
- **Go to or find:** takes an address, a bank and address, a label or some text.
- **Explain in words:** says what each instruction does, and sums up each routine with the nearest BASIC.
- **Call graph:** lists every routine and the routines it calls.
- **Show references:** lists every place that uses an address.
- **Bookmarks:** mark places to come back to.
- **Memory selector:** switches between main memory, each bank and the ROMs.
- **Hex view:** shows the bytes and their characters, in step with the code.
- **Graphics view:** shows memory as a picture, with adjustable width and zoom.
- **Report:** describes the whole program: its files, memory, text and routines.

### Correcting the result

- **Mark selection:** sets lines or bytes as code, bytes, words, text, sprites or unused space.
- **Automatic:** goes back to the decompiler's own choice.
- **Labels:** give an address a name.
- **Comments and titles:** add notes to an instruction or a block.
- **Entry points:** add a place to start following code.
- **Control files:** save and load all your marks as plain text. A file with the program's name loads by itself.

### BASIC

- **BASIC listings:** shows the BASIC programs in the file.
- **Hidden numbers:** shows numbers that differ from the ones in the listing.
- **Rebuild BASIC:** turns programs made by ZXSpec-C back into BASIC, and compiles them again to prove it.
- **Edit and save:** change a listing and save it as text.
- **Make tape:** saves a listing as a tape, snapshot or `.wav`.

### Saving

- **Assembly source:** for ZXSpec-C, pasmo, sjasmplus or z88dk. It assembles back to the same bytes.
- **Web pages:** linked pages with the code, call graph, graphics and BASIC.
- **Graphics:** saves the pictures it finds, or the one on show, as `.png`.
- **Report:** saves the report as text.
- **Extract files:** saves every file on a tape or disk.

## Decompiler command line (ZXSpec-DC)

It opens the same files as the Windows decompiler, and writes its results to a folder. Its options are:

- **Normal output:** the Z80 source, any BASIC listings, and BASIC rebuilt from compiled programs.
- **`-o`, `--output`:** sets the output folder.
- **`--model`:** sets the Spectrum model.
- **`--org`:** sets the load address of a raw binary file.
- **`--ctl`:** uses a control file.
- **`--save-ctl`:** writes a control file.
- **`--make-ctl`:** runs the program to find its code, and writes a control file **(ROM)**.
- **`--frames`, `--keys`, `--no-random-keys`:** set how long to run it and which keys to press.
- **`--trace-map`:** uses an execution trace, or replays an `.rzx` recording **(ROM)**.
- **`--entry`:** adds a place to start following code.
- **`--basic-only`:** writes only the BASIC.
- **`--no-rebuild`:** leaves compiled BASIC as machine code.
- **`--explain`:** explains the code in words.
- **`--report`:** also writes the report.
- **`--html`:** also writes web pages.
- **`--dump-sprites`:** also saves the graphics it finds.
- **`--syntax`:** writes for the suite's own assembler, pasmo, sjasmplus or z88dk.
- **`--extract`:** writes out every file on a tape or disk, and stops.
- **`--run-tape`:** really loads a tape first, for programs with their own loader **(ROM)**.
- **`--wav-level`, `--wav-noise`, `--wav-invert`, `--wav-auto`:** set how a recording is read.
- **`--rom-dir`:** sets the folder with your ROM files.
- **`--version`, `--help`:** show the version or the options.

## Media Toolkit for Windows (ZXSpecToolkit-win)

### Archives

- **Two panes:** open any number of tapes and disks side by side.
- **Formats:** `.tap`, `.tzx`, `.trd`, `.scl`, `.dsk`, `.mdr`, `.hdf`, `.wav`, `.voc`, `.rom` and `.if2`.
- **New:** makes an empty tape or disk.
- **Save as:** converts a whole archive to another format.
- **Drag files:** between the panes, in from Windows Explorer, or out to it.
- **Copy across:** copies the selected file to the other pane.
- **Add files:** puts files from the PC on the tape or disk. Pictures and listings are converted.
- **Extract:** saves files to the PC.
- **New BASIC:** adds a BASIC program and opens it for editing.
- **Inspect:** opens a file in the [inspector](#inspector).
- **Run:** starts the archive in your emulator.
- **Up, Down and Delete:** change the order and remove files. The Delete key works too.
- **Right-click menu:** inspect, copy, extract, move or delete the files you clicked.
- **Merge:** joins archives together.
- **Split:** writes each file to its own tape.
- **Insert loader:** writes a BASIC loader for the `CODE` blocks, with your choice of colours.
- **Repair checksums:** corrects the checksums of damaged blocks.
- **Loader audit:** names the loading scheme of each `.tzx` block.
- **File details:** change a file's name, address or auto-run line.
- **File preview:** shows what the selected file holds.
- **Exact copies:** `.tzx` blocks you don't change keep their original timings.

### Inspector

- **Edit BASIC:** change a program and its auto-run line.
- **Show hidden numbers:** see and change numbers that differ from the ones in the listing.
- **Saved variables:** lists the variables saved with a program, with their values.
- **Import and save listings:** as text files.
- **Put file in REM:** stores machine code or data in a `REM` line.
- **Add REM line:** makes an empty `REM` line with room for code.
- **Memory editor:** type over any byte.
- **Explained disassembly:** each instruction in words. Double-click to follow a jump.
- **Save selection:** as a hex dump, disassembly or binary.
- **Find character sets:** looks for fonts in memory.
- **Graphics editor:** redraw 8x8 pictures, with invert, flip, rotate and move.
- **Save graphics:** as a picture, binary, assembly or `DATA` lines.
- **Load graphics:** puts a binary file or font in memory.
- **Screen drawing:** pixels, lines, fills, colours, text and pictures from memory.
- **Screen colours:** INK, PAPER, BRIGHT and FLASH, or leave the colours alone.
- **Undo and redo:** for screen drawing.
- **Save the screen:** as a picture, or its text as a text file.
- **System variables:** every one with its value and what it is for. Snapshots only.
- **Memory map:** what each part of memory is used for. Snapshots only.

### Screen studio

- **Convert pictures:** turns `.png`, `.jpg`, `.bmp`, `.gif` and `.tif` files into Spectrum screens.
- **Live preview:** shows the exact result beside the original.
- **Dithering:** five patterns, or none, with adjustable strength.
- **Picture controls:** brightness, contrast, saturation, and how much to prefer BRIGHT colours.
- **Attribute clash smoothing:** keeps neighbouring cells on the same colours.
- **Two colours only:** makes a screen from one INK and one PAPER.
- **Keep proportions:** adds borders instead of stretching.
- **Show attributes:** shows the colour cells.
- **Open screens:** `.scr` files, including those with a border or ULAplus colours.
- **Save:** as a `.scr`, a tape with its own loader, or a `.png` or `.bmp`.
- **Add to archive:** puts the screen on the tape or disk in the left pane.

### Snapshots

- **Open and save:** `.sna`, `.z80` and `.szx`, and change one into another.
- **Load tapes and disks:** makes a snapshot from one. Tapes with their own loader are really loaded **(ROM)**.
- **Z80 registers:** see and change them.
- **Paging and border:** see and change the 128K paging ports and the border colour.
- **Memory:** see and change any byte in any bank.
- **Inspect:** opens the snapshot in the [inspector](#inspector).
- **Run:** starts a copy in your emulator.
- **Save as loading tape:** makes a tape that loads and carries on from the same point.
- **Save screen:** as a `.scr` or `.png`.
- **Export memory:** saves a range or a whole bank as a binary or a tape.
- **Save input log:** writes the key presses in an `.rzx` recording to a file.

### Trainers

- **Use `.pok` files:** tick the cheats you want.
- **Patch a game:** saves a new copy of a snapshot, tape or disk with the cheats in it.
- **Add your own POKEs:** give each one a name, an address and a value.
- **Save `.pok` files:** keeps your cheats to use again.

### Tape deck

- **Play:** sends a tape's sound to a real Spectrum, from the start or from the selected block.
- **Export audio:** saves a `.wav` or `.voc` at 1x, 2x or 3x speed.
- **Read recordings:** turns a `.wav` or `.voc` back into a tape.
- **Error report:** gives the time in the recording of each block with an error.
- **Reading options:** tries other settings, or all of them, on a poor recording.
- **Block list:** shows each block's contents, loading scheme and length.
- **Pulse view:** draws the signal of a block, with zoom and scroll.

### Batch convert

- **Add files or folders:** with or without their subfolders.
- **Convert:** to any tape, disk or snapshot format, or `.wav`.
- **Collect screens:** saves the loading screens as `.scr` or `.png`.
- **Collect BASIC:** saves the listings as `.bas`.
- **Results:** lists each file, with the reason if it couldn't be converted.
- **Cancel:** stops part of the way through.

## Shared by all the programs

- **Nothing to install:** uses the .NET Framework that is already part of Windows 10 and 11.
- **No ROMs included:** compiling, converting and disassembling work without one.
- **ROM Manager:** finds your ROM files and recognises them by SHA-256. It is in all three Windows programs.
- **ROM for each model:** chosen automatically, or by you.
- **Emulator choice:** use any emulator that opens a file named on its command line.
- **Shared settings:** all five programs use the same ROM folder and emulator.
- **Built-in help:** press F1 in any of the Windows programs.

# ZX Spectrum Development & Preservation Suite

Three Windows tools for **Sinclair ZX Spectrum** programs, tapes, disks and snapshots, for every model from the 16K to the +3:

| Tool | What it does |
|---|---|
| **Compiler** | An editor that compiles Sinclair BASIC into fast **Z80 machine code** and saves a tape, disk or snapshot that starts by itself. It can also save the listing as ordinary BASIC. Includes sprite, tile and map designers, a memory view and a built-in preview. |
| **Decompiler** | Opens a snapshot, tape, disk or ROM and turns it back into Z80 source and BASIC, with each instruction explained in words if you like. Follow links through the code, mark regions, name routines, find graphics and look inside the 128K memory banks. |
| **Media Toolkit** | Works on the files themselves: copies between tapes and disks, looks inside programs and changes them, converts pictures to Spectrum screens, edits snapshots, applies POKEs, plays tapes to a real Spectrum and converts whole folders. |

The compiler and the decompiler also come as [command-line](#compiler-command-line-zxspec-c) [programs](#decompiler-command-line-zxspec-dc) for scripts and batch files. They do the same work with the same results.

This is version 0.9.7, a pre-release. More changes and testing are planned before 1.0. See [Version history and known issues](#version-history-and-known-issues).

## Download and run

Download the Windows zip from a release and unzip it, or [build the tools yourself](#building-from-source). Keep all the files together: the programs share `ZXSpec-Core.dll`.

There is nothing to install on Windows 11, or on Windows 10 from version 1903 (May 2019). The programs use .NET Framework 4.8, which is already part of Windows. On older versions, install [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48) first.

| File | What it is |
|---|---|
| `ZXSpec-C-win.exe` | Compiler, Windows program |
| `ZXSpec-DC-win.exe` | Decompiler, Windows program |
| `ZXSpecToolkit-win.exe` | Media Toolkit, Windows program |
| `ZXSpec-C.exe` | Compiler, command line |
| `ZXSpec-DC.exe` | Decompiler, command line |

All three Windows programs accept files dragged onto their windows.

**To try it:** open `samples\catch.bas` in `ZXSpec-C-win.exe` and press **F5** to build it.

### Your ROMs

No Spectrum ROM is included. Compiling, decompiling and converting all work without one. With your own ROM files you also get:

- the compiler's **Preview**;
- opening tapes that have their own loader, by really loading them;
- replaying `.rzx` recordings;
- finding code in a program by running it.

Choose the folder with your ROM files in the **ROM Manager**: **Tools → ROM Manager** in the compiler and the decompiler, or the **ROM Manager** tab in the Media Toolkit. ROMs are recognised by their SHA-256 and shown as "SHA-256 verified". Another ROM of the right size can be chosen for a model by hand.

### Emulator set-up

**Run in emulator** (F6) in the compiler starts your own emulator with the program. **Run** in the Media Toolkit does the same for a tape, disk or snapshot. Choose the emulator's `.exe` once in the ROM Manager. In its arguments, `{file}` stands for the file to open and `{model}` for the Spectrum model. The default is `"{file}"`.

All five programs share these settings. They are saved in `%APPDATA%\ZXSpecSuite\settings.json`. The environment variable `ZXSPEC_HOME` can point at another folder.

## The compiler

### Features

- Editor with syntax colours, automatic line numbers and clickable error messages. It rebuilds as you type.
- Compiles 48K, 128K and +3 BASIC for the 16K, 48K, 128K, +2, +2A, +2B and +3.
- Saves `.tap`, `.tzx`, `.dsk`, `.trd`, `.scl`, `.mdr`, `.sna`, `.z80`, `.szx`, `.wav`, `.rom` and `.bin` files.
- The output starts itself, with a loading screen if you want one.
- [BASIC only](#basic-only): saves the listing as ordinary Spectrum BASIC instead of compiling it.
- Renumbers lines, and turns labels into line numbers.
- Whole-number arithmetic where it is safe, and the Spectrum's own 5-byte numbers everywhere else (see [Numbers](#numbers)).
- [Labels](#labels-instead-of-line-numbers) instead of line numbers, and [Z80 assembly](#assembly) inside the listing.
- [Sprites, tiles and maps](#sprites-tiles-and-maps), drawn in the program or loaded from pictures.
- Code and graphics in the [128K memory banks](#directives).
- [Existing machine code](#existing-machine-code) in `REM` lines, `DATA`, strings, the printer buffer or `CODE` blocks still works after compiling.

### Using the compiler

1. Open a listing (`.bas` or `.txt`) with **Ctrl+O**, drag one onto the window, or type one in.
2. Choose the Spectrum model and the output format on the toolbar.
3. Press **F5** to build. The result goes next to the listing. **Build as** (Shift+F5) asks where to put it.

The status line shows the size of the program, and the **Memory** tab gives the details.

You can also open a tape, disk or snapshot. The BASIC program in it is shown as a listing, and any files that follow it on a tape are kept for the new one.

The listing is on the left. The result is on the right, in these tabs:

| Tab | Contents |
|---|---|
| Assembly | The Z80 code the compiler generated |
| Memory | What is where in memory, how big each part is, which memory the screen slows down, and what each 128K bank holds |
| Keyboard | A Spectrum keyboard. Click a keyword, symbol or block graphic to type it into the listing |
| Sprites | Draw a sprite or import a picture, then **Update source** puts it in the listing |
| Tiles and maps | Draw tiles and lay them out as a map. A tile set named with one letter defines UDG characters |
| Preview | The program running in the built-in emulator. Needs your ROM |

**Read from source** in the designers loads a sprite, tile set or map back from the listing to change it.

Mistakes are listed under **Problems**. Double-click one to go to its line.

| Key | What it does |
|---|---|
| Ctrl+N, Ctrl+O, Ctrl+S | New, open, save |
| F5 | Build |
| Shift+F5 | Build as: choose the file |
| F6 | Build and run in your emulator |
| F7 | Preview in the built-in emulator |
| F1 | How it works |

#### The toolbar

The boxes on the first row, from left to right:

| Box | What it sets |
|---|---|
| Model | The Spectrum the program is for. A `#MODEL` line in the listing is used instead of this box |
| Format | The kind of file to make (see [File formats](#file-formats)) |
| Output | **Machine code**, or **BASIC only** to save the listing without compiling it (see [BASIC only](#basic-only)) |
| Numbers | How numbers are stored (see [Numbers](#numbers)) |
| Origin | The memory address where the compiled code starts |

The second row has the other settings for the build:

| Setting | Normally | What it does |
|---|---|---|
| Auto-start | On | The program runs as soon as it has loaded from a tape or disk. When off, type `RUN` to start it. Snapshots always run |
| Debug checks | Off | Stops with an error report when something goes wrong (see below) |
| Allow BREAK | Off | BREAK stops the program. Games that use SPACE usually leave this off |
| Keep REM code | On | Machine code in `REM` lines stays at its address. When off, it is moved into the compiled program (see [Existing machine code](#existing-machine-code)) |
| Loading screen | None | A `.scr`, `.png`, `.bmp` or `.jpg` to show while the program loads. Click the name to choose one |

For **BASIC only**, the boxes and settings that affect only compiled programs are greyed out.

**Debug checks** is for testing. Compiled programs normally leave out safety checks, to be small and fast. With it on:

- a 16-bit whole number that goes past 32767 stops the program with *B Integer out of range*, instead of turning negative;
- too many `GO SUB`s inside each other give *4 Out of memory*, instead of a crash;
- error reports show the line of your listing;
- BREAK works, whatever the BREAK setting says.

The program is bigger and slower, so turn it off for the final build.

**Leave Origin empty unless you have a reason to change it.** The compiler then starts at 32768, or at 24576 on a 16K Spectrum. If a `CLEAR` address, a `CODE` block or a long `REM` line is in the way, it looks for another address. Reasons to choose one yourself:

- **More room.** 24576 gives a large program 8K more than 32768. Code below 32768 runs more slowly, because that memory is shared with the screen.
- **Keeping memory free.** Start higher up to leave the space below for your own data or machine code.
- **Fitting in with another program.** A `.bin` file only works at the address it was built for.

Type the address as `32768` or `$8000`. The lowest you can use is 24064. The compiler never moves an address you chose: if something is in the way it gives an error, or a warning if the address is above the one in `CLEAR`. `#ORG 32768` in the listing does the same, and the box is used if both are there.

**File → Save project** keeps the listing's settings in a `.zxproj` file, which the decompiler and the command-line programs can also open. **File → Export assembly** saves the Z80 source.

The **Tools** menu has:

- **Renumber lines**: gives every line a new number, and changes `GO TO`, `GO SUB`, `RESTORE`, `RUN` and `LINE` to match.
- **Labels to line numbers**: gives a listing that a real Spectrum accepts.

Ctrl+Z takes either of them back.

### BASIC only

Choose **BASIC only** in the box on the toolbar, or put `#BASIC_ONLY` in the listing, to save the listing as ordinary Spectrum BASIC, as if you had typed it in. You can still use labels and leave out line numbers, `LET` and the `GO TO` after `THEN`; they are filled in.

Every line is checked first. Things that only a compiled program can have, such as `SPRITE`, assembly and names like `score$`, are reported with their line.

### Listing format

A listing is ordinary Sinclair BASIC as plain text, with a few additions. Lines starting with `'` are comments.

```basic
10 BORDER 0: PAPER 0: INK 7: CLS
20 PRINT AT 10,8; INK 6;"HELLO"
30 GO TO 20
```

Special characters inside strings:

| Write | Meaning |
|---|---|
| `\a` to `\u` | User defined graphics A to U |
| `{INK 2}`, `{PAPER 6}`, `{AT 5,3}` ... | Colour and position codes |

The **Keyboard** tab types these for you.

### Labels instead of line numbers

A listing can use labels and leave out its line numbers:

```basic
LET n=0
@loop
LET n=n+1
PRINT n
IF n<5 THEN GO TO @loop
```

### Supported BASIC

**Statements:** `BEEP`, `BORDER`, `BRIGHT`, `CIRCLE`, `CLOSE #`, `CLS`, `COPY`, `DATA`, `DEF FN`, `DIM`, `DRAW`, `FLASH`, `FOR`, `GO SUB`, `GO TO`, `IF`, `INK`, `INPUT`, `INVERSE`, `LET`, `LOAD`, `LPRINT`, `NEW`, `NEXT`, `OPEN #`, `OUT`, `OVER`, `PAPER`, `PAUSE`, `PLOT`, `POKE`, `PRINT`, `RANDOMIZE`, `READ`, `REM`, `RESTORE`, `RETURN`, `RUN`, `SAVE`, `STOP`, `VERIFY`. `PLAY` needs a 128K model. The disk commands `CAT`, `ERASE` and `MOVE` need the +3.

**Functions:** `ABS ACS ASN ATN ATTR BIN CHR$ CODE COS EXP FN IN INKEY$ INT LEN LN PEEK PI POINT RND SCREEN$ SGN SIN SQR STR$ TAB TAN USR VAL VAL$`, and `AND OR NOT`.

**Added by the compiler:** `SPRITE`, `MAP`, and on 128K models `FLIP`, which swaps between the two screens, and `BANK n`, which pages memory.

Every keyword, and what works differently from the Spectrum's own BASIC, is in [COMMAND_COVERAGE.md](COMMAND_COVERAGE.md).

### Numbers

Spectrum BASIC does all its arithmetic with 5-byte floating-point numbers, which is accurate but slow. The box on the toolbar chooses what the compiler does:

| Setting | What it does |
|---|---|
| **Automatic numbers** (default) | Uses fast 16-bit whole numbers for a variable when it can prove that is safe, and 5-byte numbers otherwise. Results are the same as on a Spectrum. |
| **Always 5-byte** | Every number is a 5-byte number, as on a Spectrum. |
| **Prefer 16-bit** | Uses whole numbers wherever possible. The fastest, for games that never need fractions. |

You can also choose for each variable, with `#INT`, `#BYTE` and `#FLOAT` in the listing.

### Directives

These go on their own line in the listing.

| Directive | Meaning |
|---|---|
| `#MODEL 128k` | The Spectrum model: `16k`, `48k`, `128k`, `plus2`, `plus2a`, `plus2b` or `plus3` |
| `#ORG 32768` | Start address of the machine code (see [The toolbar](#the-toolbar)) |
| `#SCREEN "title.png"` | Loading screen |
| `#INT a,b` | 16-bit whole-number variables. `#INT ALL` covers every variable |
| `#BYTE a` | 8-bit variables, 0 to 255 |
| `#FLOAT a` | Spectrum 5-byte numbers |
| `#BREAK` | BREAK stops loops |
| `#BASIC_ONLY` | Save as ordinary BASIC, not compiled |
| `#BANK 3` ... `#BANK MAIN` | Puts what follows in a 128K memory bank: 0, 1, 3, 4, 6 or 7 |
| `#INCBIN name,"file"` | Includes a file |
| `#BLOCK name,address,"file"` | Puts a `CODE` file on the tape after the program. Without a file, hex bytes follow, up to `#END` |
| `#BLOCKS "game.tap"` | Puts every file that follows the program on that tape on the new one |
| `#RESERVE 50000,1000` | Keeps the compiled program out of that memory |
| `#ADDRESS`, `#STORED_ORDER` | Where the lines of an old program were. Written for you when you open one |
| `#SPRITE`, `#UDG`, `#MAP` | Graphics, see below |

### Sprites, tiles and maps

The **Sprites** and **Tiles and maps** tabs write these blocks for you. They are plain text, so you can also type them.

```basic
#SPRITE ship,16,2
.......##.......
......####......
#END

#UDG tiles
0,0,0,0,0,0,0,0
255,129,129,129,129,129,129,255
attr 66
#END

#MAP level1,8,3,RLE
11111111
1......1
11111111
#END

MAP level1,@tiles,5,2
SPRITE ship,100,100
```

- `#SPRITE name,width,height` is followed by the picture. `#SPRITE logo,"logo.png"` takes it from a file.
- `#UDG` with a longer name makes a tile set. Each tile is eight numbers, or eight rows drawn with `.` and `#`. `attr` sets the colours of the tile above it.
- `#UDG a`, with a single letter, defines UDG characters from that letter on.
- Maps use one digit or letter for each tile, and `.` for tile 0. `RLE` packs repeated tiles.
- `MAP map,@tiles,column,row` draws a map.
- `SPRITE name,x,y` draws a sprite. Drawing it twice in the same place removes it. A third number changes that: 1 merges the sprite with the background and 2 replaces the background.

### Assembly

Z80 code goes between `ASM` and `END ASM`. Call it with `USR @label`. A BASIC variable is reached by putting `v_` before its name.

```basic
#INT count
LET count=21
LET r=USR @double
PRINT r
STOP
ASM
double: LD HL,(v_count)
        ADD HL,HL
        LD B,H
        LD C,L
        RET
END ASM
```

### Existing machine code

Many BASIC programs have machine code in them. The compiler leaves it at the address it was written for, and keeps the compiled program out of its way.

| Where the machine code is | What happens | Sample |
|---|---|---|
| One `REM` line at the start | Stays at its address, normally 23760. Plain, calculated and `PEEK`ed `USR` addresses all work | `1-one-rem-line` |
| A `REM` with its own `CALL`s, jumps and address tables | The same. Nothing inside it is changed | `2-rem-with-addresses` |
| Several `REM` lines | All stay in place, with the 6 bytes between them | `3-several-rem-lines` |
| Hidden lines: line 0, or 10000 and above | Read, and kept where they were | `4-hidden-lines` |
| `DATA` or hex text `POKE`d above `CLEAR` | The compiled program, its variables and its strings stay below the `CLEAR` address | `5-data-loader`, `6-hex-loader` |
| A string found through `PEEK 23627` | The same sum finds the compiled string. It must be the first variable | `7-string` |
| The printer buffer or the UDG area | Left alone. On 128K models the printer buffer belongs to the ROM, so you get a warning | `8-printer-buffer-and-udg` |
| `CODE` blocks that the program loads | Copied to the new tape. The compiled program keeps out of their memory | `9-code-block` |

`USR` gives the number in BC, from 0 to 65535, as in BASIC.

- **Open the tape or snapshot itself**, not a typed listing. Bytes that a listing can't show are then kept, written as `{0x01D204C9}`.
- **Add `CLEAR`** if the program `POKE`s code into memory without one. The compiler warns you and suggests the address.
- **If there isn't room** below the `CLEAR` address, you get an error, not a program that crashes.
- **Save a tape or a snapshot.** TR-DOS and Microdrive output can't keep `REM` code in place, because they move BASIC. A snapshot has no `CODE` blocks to load.

The samples are in `samples\machine-code`. **[docs/MACHINE-CODE.md](docs/MACHINE-CODE.md)** explains each case in full, with the messages and what to do about them.

### Compiler command line (ZXSpec-C)

`ZXSpec-C.exe` is the same compiler without the window, for scripts and batch files:

```
ZXSpec-C listing.bas [options]
```

```
ZXSpec-C samples\catch.bas -o catch.tap
ZXSpec-C game.bas --model 128k --screen title.png --map -o game.tzx
```

The input can also be a `.zxproj` project, or a tape, disk or snapshot with a BASIC program in it.

| Option | Meaning | In the Windows program |
|---|---|---|
| `-o`, `--output` | Output file | Build → Build as |
| `--model` | `16k`, `48k`, `128k`, `plus2`, `plus2a`, `plus2b` or `plus3` | Model box |
| `--format` | `tap`, `tzx`, `sna`, `z80`, `szx`, `dsk`, `trd`, `scl`, `mdr`, `wav`, `rom` or `bin`. Normally taken from the output name | Format box |
| `--math` | `auto`, `float` or `integer` (see [Numbers](#numbers)) | Numbers box |
| `--org` | Start address, decimal or `$hex`. Default 24576 on the 16K, otherwise 32768 (see [The toolbar](#the-toolbar)) | Origin box |
| `--screen` | Loading screen: `.scr`, `.png` or `.bmp` | Loading screen, on the toolbar |
| `--debug-checks` | Stop on overflow or a full stack and report line numbers | Debug checks, on the toolbar |
| `--break` | Let BREAK stop loops | Allow BREAK, on the toolbar |
| `--preserve-rem` | Machine code in `REM` lines: `keep-addr` leaves it where it was, and is the default. `relocate` moves it | Keep REM code, on the toolbar |
| `--basic-only` | Save as ordinary Spectrum BASIC (see [BASIC only](#basic-only)) | Output box |
| `--no-autorun` | Load without starting | Auto-start, on the toolbar |
| `--renumber 10,10` | Only write the listing with new line numbers: first, step | Tools → Renumber lines |
| `--line-numbers` | Only write the listing with labels changed to line numbers | Tools → Labels to line numbers |
| `--emit-asm` | Also write the Z80 source | File → Export assembly |
| `--map` | Print memory use, banks and the size of each part | Memory tab |
| `--name` | Program name on the tape | |
| `--loader-border`, `--loader-paper`, `--loader-ink` | Colours while loading, 0 to 7 | |
| `--run` | Open the result in your emulator | F6 |
| `--emulator` | Emulator to use with `--run`. Saved for next time | ROM Manager |
| `--rom-dir` | Check a folder of ROM files | ROM Manager |
| `--version`, `--help` | Show the version, or the options | |

The exit code is 0 for success, 1 for errors in the program and 2 for a wrong option or file.

## The decompiler

### Features

- Opens `.sna`, `.z80`, `.szx`, `.rzx`, `.tap`, `.tzx`, `.trd`, `.scl`, `.dsk`, `.mdr`, `.wav`, `.rom`, `.if2` and raw `.bin` files.
- Separates code from data by following every jump and call, across the 128K memory banks too.
- Writes Z80 source that assembles back to the same bytes.
- Names ROM routines, system variables and hardware ports in the comments.
- Finds instructions the program changes while it runs.
- Lists BASIC programs, including hidden numbers that differ from the ones shown.
- Finds graphics and saves them as pictures.
- [Explains the code in words](#explanations), with the nearest BASIC, and writes a report on the whole program.
- [Rebuilds the BASIC](#getting-the-basic-back) of programs made by this compiler, and proves it is right.
- [Finds code by running the program](#marking-code-and-data) with your ROM.
- Writes source for pasmo, sjasmplus and z88dk as well as its own assembler.

### Using the decompiler

Open a file with **Ctrl+O** or drag it onto the window. The parts of the window:

| Part | What it is for |
|---|---|
| Call graph (left) | Every routine and the routines it calls. Click one to go to it |
| Bookmarks (left) | Places you marked with **Ctrl+B** |
| Disassembly tab | The code. Blue text is a link: click it to go there |
| BASIC tab | The BASIC listings in the file, or [rebuilt from the code](#getting-the-basic-back). You can change one and save it or make a tape from it |
| Report tab | What the program holds, and what each routine does |
| Graphics (right) | Memory shown as a picture. Change the width, from 1 to 32 bytes, until a shape appears. **Save PNG** keeps it |
| Hex view (right) | The bytes and their characters, in step with the code |

- **Back** and **Forward** (Alt+Left, Alt+Right) work as in a web browser.
- **Go to or find** takes an address, `bank:address` such as `3:49152`, a label or some text.
- **Memory** switches between main memory, banks 0 to 7 and the ROMs.

### Explanations

Tick **Explain in words** on the toolbar. Each instruction then says what it does, and each routine starts with a summary:

```
; LABEL_82F0: 6 instructions, called by 2 routines, returns to its caller
; In BASIC terms: PRINT CHR$ a;
LABEL_82F0:
    PUSH AF        ; save AF on the stack
    LD A,C         ; A = C
    RST $10        ; call ROM routine PRINT_A_1: print the character in A (BASIC: PRINT CHR$ a;)
```

The explanations are also in the assembly source and web pages you save while the box is ticked.

### Getting the BASIC back

A program made by `ZXSpec-C` can be turned back into BASIC. The decompiler rebuilds the listing and compiles it again. If every byte is the same, the **BASIC** tab says it is proved.

The names of variables, the comments and the original line numbers are not in a compiled program, so new ones are made up. Hand-written assembly comes back as an `ASM` block. `PLAY` tunes can't be rebuilt.

This works for programs compiled by the same version. Programs from other compilers are shown as machine code.

### Marking code and data

No program can always tell code from data, so you can put it right:

1. Select lines in the disassembly, or bytes in the hex view.
2. Press **Code**, **Bytes**, **Words**, **Text** or **Sprite**. The listing updates at once. **Auto** goes back to the decompiler's own choice.
3. Right-click a line to add a label, comment or title, make it an extra starting point, or show what refers to it.
4. Save your work as a control file with **Ctrl+S**.

Some code is only reached by calculated jumps, which can't be followed. There are two ways to find it:

- **Tools → Find code by running the program** runs it in the built-in emulator with your ROM, pressing the keys you give and random ones, and marks what was executed.
- **File → Import execution trace** reads a list of the addresses an emulator ran, or replays an `.rzx` recording with your ROM.

The **File** menu also saves the Z80 source for a choice of assemblers, a set of linked web pages, the graphics as `.png`, the report, every file on a tape or disk, and a project.

If a `.wav` recording has errors, several ways of reading it are tried and the best is kept. The report gives the time of each block and error. **Tools → Read the recording again** lets you choose the settings.

For a tape with its own loader, open it on the **Snapshots** tab of the Media Toolkit and save a snapshot, then open that here.

### Control files (.ctl)

A control file is plain text, one entry on each line: a letter, an address and an optional title.

| Entry | Meaning |
|---|---|
| `c 32768 Main loop` | Code |
| `b 33000` | Bytes |
| `w 33100` | 16-bit words |
| `t 33297` | Text |
| `s 33400` | Unused space |
| `i 40000` | Ignore from here |
| `@ 32768 label=start` | Name an address |
| `@ 3:49152 sprite=2,16` | Graphics 2 bytes wide and 16 pixels high, in bank 3 |

A control file with the same name as the program, such as `game.ctl` for `game.tap`, is used by itself.

Each entry lasts until the next one. Addresses can be decimal or `$hex`.

### Decompiler command line (ZXSpec-DC)

`ZXSpec-DC.exe` is the same decompiler without the window:

```
ZXSpec-DC input [options]
```

```
ZXSpec-DC game.z80 --html -o out
ZXSpec-DC game.tap --basic-only
```

It writes the Z80 source and any BASIC listing to a folder. BASIC rebuilt from machine code is in the file ending `-rebuilt.bas`. Without `-o`, the folder is named after the input.

| Option | Meaning | In the Windows program |
|---|---|---|
| `-o`, `--output` | Output folder | Asked when you save |
| `--explain` | Explain each instruction and routine in words | Explain in words |
| `--report` | Also write a report on the program | Report tab |
| `--syntax` | Assembler to write for: `native`, `pasmo`, `sjasmplus` or `z88dk` | File → Export assembly source |
| `--html` | Also write linked web pages | File → Export HTML |
| `--dump-sprites` | Also save the graphics it finds as `.png` | File → Export graphics |
| `--extract` | Only write out every file on the tape or disk | File → Extract files |
| `--basic-only` | Only the BASIC listing | BASIC tab |
| `--no-rebuild` | Don't rebuild compiled BASIC | |
| `--ctl` | Use a control file | File → Open control file |
| `--save-ctl` | Write a control file | File → Save control file |
| `--make-ctl` | Run the program to find its code, and write a control file (needs your ROM) | Tools → Find code by running |
| `--frames`, `--keys`, `--no-random-keys` | For `--make-ctl`: how long to run in 1/50 seconds, keys to press, and no others | same |
| `--entry` | Extra starting point. Repeat as needed; `3:49152` means bank 3 | Right-click → Add as entry point |
| `--trace-map` | List or bitmap of the addresses that ran, or an `.rzx` recording to replay (needs your ROM) | File → Import execution trace |
| `--run-tape` | Really load a tape first, for games with their own loader (needs your ROM) | |
| `--wav-noise`, `--wav-level`, `--wav-invert`, `--wav-auto` | How to read a recording: percentage to ignore, fixed middle level, turn the wave over, or try everything | Tools → Read the recording again |
| `--org` | Load address of a raw binary | |
| `--model` | The Spectrum model | |
| `--rom-dir` | Folder with your ROM files | ROM Manager |
| `--version`, `--help` | Show the version, or the options | |

## The Media Toolkit

The Media Toolkit is a Windows program only. For work on many files at once it has [Batch convert](#batch-convert).

### Archives

Two panes, side by side, each hold any number of tapes and disks. Drag files from one to the other, in from Windows Explorer, or out to it.

- **Inspect**, or a double-click, looks [inside a file](#the-inspector).
- **Run** starts the archive in your emulator. Unsaved changes go to a temporary copy.
- **New BASIC** adds a program and opens it for editing.
- **Save as** converts the whole tape or disk to another format.
- **Add files** and **Extract** move files between the PC and the archive. Pictures of type `.scr` and BASIC listings are converted on the way.
- **Up**, **Down** and **Delete** change the order and remove files. The Delete key works too.
- **Right-click** a file for a menu of what you can do with it.
- **Merge** joins archives and **Split** writes each file to its own tape.
- **Insert loader** writes a BASIC program that loads and starts the CODE blocks, with your choice of colours.
- **Repair checksums** corrects the checksums of damaged blocks. It can't bring back damaged data.
- **Loader audit** names the loading scheme of each `.tzx` block.
- Change a file's name, address or auto-run line below the list, next to a preview of its contents.

Blocks of a `.tzx` tape that you don't change are saved exactly as they were, timings included.

### The inspector

**Inspect** opens a file from an archive, or a snapshot, in a window of its own. Which tabs it has depends on what is in it:

| Tab | What it is for |
|---|---|
| BASIC | Read and change the listing and the auto-run line, and see the variables saved with the program. Import a listing, put a file of machine code into a `REM` line, or add an empty `REM` line for one |
| Memory and code | The bytes, which you can type over, beside the instructions with an explanation of each. Save a selection as a hex dump, disassembly or binary |
| Graphics | Finds character sets, and shows memory as 8x8 pictures to redraw. Save them as a picture, binary, assembly or `DATA` lines |
| Screen | Draw on the screen with pixels, lines, fills, colours, text and pictures from the Graphics tab. Save the text on it |
| System variables | Every system variable with its value and what it is for. Snapshots only |
| Memory map | What each part of memory is used for. Snapshots only |

A Spectrum program can show one number and use another, a common trick to hide what it does. The BASIC tab shows both: `GO TO 20{=9000}` shows 20 and goes to 9000. You can change either.

Changes to a file go into the archive, and are kept when you save it. Lines of BASIC that you don't change keep their exact bytes.

### Screen studio

Turns a picture into a Spectrum screen. Drop one on the window and move the sliders: the preview is the exact result.

- Choose the dithering, brightness, contrast, saturation, and how much to prefer BRIGHT colours.
- Raise **Attribute clash smoothing** if neighbouring cells jump between colours.
- Save as a `.scr`, a tape with its own loader, or a `.png` or `.bmp`. It opens `.scr` files too, to save them as pictures.

### Snapshots

Shows the inside of a snapshot. You can change the Z80 registers, the paging ports, the border and any byte of memory.

- **Inspect** opens the [inspector](#the-inspector), with system variables, a memory map, BASIC, graphics and drawing.
- **Run** starts it in your emulator.
- Look at each 128K bank, and see which are paged in.
- Save a bank or a range of memory as a `.bin` or a tape block.
- Save as another snapshot format, or with **Save as loading tape** as a tape that loads and carries on from the same point.
- Tapes open here too. With your 48K ROM they are really loaded.
- For an `.rzx` recording, **Save input log** writes the key presses to a file.

### Trainers

Open a game and a `.pok` file, tick the cheats you want, and save a patched copy. You can add your own POKEs and save them as a `.pok`.

### Tape deck

- **Play** sends a tape's sound to the PC's sound output. Connect it to the Spectrum's EAR socket and type `LOAD ""`.
- **Export audio** saves a `.wav` or `.voc` at 1x, 2x or 3x speed. Only 1x loads with the Spectrum's own `LOAD`. The faster ones need a turbo loader.
- Open a `.wav` or `.voc` recording to turn it back into a tape. Blocks with errors are given with their time in the recording. **Reading options** tries other settings, or all of them.
- The pulse view draws the signal of the selected block, with every pulse's length in T-states. Turn the wheel to zoom and drag to scroll.

### Batch convert

Add a folder or files, choose a format and an output folder, and press **Convert**. Choose `scr` or `png` to collect the loading screens, or `bas` for the BASIC listings. Files that can't be converted are listed with the reason.

### ROM Manager

See [Your ROMs](#your-roms).

## File formats

| Format | Notes |
|---|---|
| `.tap`, `.tzx` | Tapes. Turbo and other custom blocks in `.tzx` are kept |
| `.wav`, `.voc` | Tape sound, both read and written |
| `.trd`, `.scl` | TR-DOS (Beta Disk) disks |
| `.dsk` | +3 disks |
| `.mdr` | Microdrive cartridges |
| `.hdf` | Hard disk images, FAT16 and FAT32. Media Toolkit only |
| `.sna`, `.z80`, `.szx` | Snapshots, 48K and 128K |
| `.rzx` | Recordings: the snapshot inside, and the key presses |
| `.rom`, `.if2` | Cartridges |
| `.scr` | Screens, including those with a border or ULAplus colours |
| `.pok` | Cheats |

## Building from source

You need Windows and the .NET SDK, version 8 or later. The SDK is only for building; the programs run on .NET Framework 4.8.

```
build-release.bat
```

This runs the tests and writes the programs to `release\`. It fails if a Spectrum ROM is found there. The same from PowerShell, or step by step:

```
powershell -ExecutionPolicy Bypass -File publish.ps1
dotnet build ZXSpecSuite.sln
dotnet test
```

To publish a release on GitHub, push a tag such as `v0.9.7`. The workflow in `.github/workflows/release.yml` tests, builds and checks for ROMs, and attaches the zip.

The two command-line programs also run on Linux and macOS with [Mono](https://www.mono-project.com/): `mono ZXSpec-C.exe game.bas`.

`publish.ps1 -SkipTests` leaves out the tests, and `publish.ps1 -VerifyOnly` repeats only the ROM check.

## Testing

The tests compile BASIC programs, run them in an emulator, and compare the screen with the same program run by the Spectrum's own ROM. They also assemble decompiled code again and check that every byte is the same, rebuild the BASIC of each compiled program and compile it again, and read back every file format.

Tests that need ROMs are skipped unless you put your own in `_dev_roms\`. Git ignores that folder. Never publish it.

[docs/TRACEABILITY.md](docs/TRACEABILITY.md) lists each feature, where it is in the code and how it was checked. [TEST_PLAN.md](TEST_PLAN.md) lists what still has to be tried by hand, on a Windows PC and a real Spectrum.

## Project layout

```
src/ZXSpec-C-win        compiler, Windows program
src/ZXSpec-DC-win       decompiler, Windows program
src/ZXSpecToolkit-win   Media Toolkit, Windows program
src/ZXSpec-C            compiler, command line
src/ZXSpec-DC           decompiler, command line
src/ZXSpec-Core         everything the five programs share
src/Shared.Wpf          window parts the three Windows programs share
tests/                  automated tests
samples/                example listings
samples/machine-code/   one example for each place machine code is kept
publish.ps1             tests, builds and checks a release
build-release.bat       runs publish.ps1
VERSION_HISTORY.md      what changed in each version
KNOWN_ISSUES.md         known problems and limits
COMMAND_COVERAGE.md     every BASIC keyword and how it is handled
FEATURE_LIST.md         every feature, program by program
ROADMAP.md              ideas for later versions
TEST_PLAN.md            what still has to be tested by hand
docs/MACHINE-CODE.md    what happens to existing machine code
docs/TRACEABILITY.md    each feature, where it is and how it was checked
```

## Version history and known issues

Every feature is in [FEATURE_LIST.md](FEATURE_LIST.md). What changed in each version is in [VERSION_HISTORY.md](VERSION_HISTORY.md). Known problems and limits are in [KNOWN_ISSUES.md](KNOWN_ISSUES.md). Ideas for later are in [ROADMAP.md](ROADMAP.md).

## Acknowledgements and trademarks

All of the code in this repository was written for this project. It contains no part of any Spectrum ROM, and no code from other Spectrum programs. ROMs are recognised by their checksums only. The programs call ROM routines at their documented addresses, on your own Spectrum or emulator.

The release contains no third-party libraries. The tests use xunit (Apache License 2.0) and Microsoft.NET.Test.Sdk (MIT), which are downloaded when you build and are not included.

ZX Spectrum and Sinclair are trademarks of their respective owners. This project is independent: it is not affiliated with, endorsed by or sponsored by any owner of these names. They are used only to say which computers the tools work with.

## Licence

Copyright (C) 2026 Simon Round.

Released under the [MIT License](LICENSE.txt). The licence does not cover Spectrum ROMs, which are not included.

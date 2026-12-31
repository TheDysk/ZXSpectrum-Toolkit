# User guide

1. [The compiler](#the-compiler)
2. [The BASIC it accepts](#the-basic-it-accepts)
3. [The compiler's Windows program](#the-compilers-windows-program)
4. [The disassembler](#the-disassembler)
5. [The workbench](#the-workbench)
6. [The Media Toolkit](#the-media-toolkit)
7. [ROMs and emulators](#roms-and-emulators)
8. [Limits](#limits)

## The compiler

    ZXSpec-C game.bas --model 128k --screen title.png --map -o game.tap

The input can be a text listing, a `.zxproj` project, or a tape, disk or snapshot that holds a BASIC program. The output starts itself: `LOAD ""` on a tape, the Loader option on a +3 disk.

| Option | Meaning |
|---|---|
| `--model` | `16k`, `48k`, `128k`, `plus2`, `plus2a`, `plus2b` or `plus3` |
| `--org` | Start address, decimal or `$hex`. Default 24576 on the 16K, otherwise 32768 |
| `--format` | `tap`, `tzx`, `sna`, `z80`, `szx`, `dsk`, `trd`, `scl`, `mdr`, `wav`, `rom` or `bin`. Normally taken from the output name |
| `--screen` | Loading screen: `.scr`, `.png` or `.bmp` |
| `--preserve-rem` | Machine code in the REM of line 0 or 1: `relocate` moves it into the program, `keep-addr` leaves it where it was |
| `--math` | `auto` uses 16-bit whole numbers where that is safe, `float` always uses Spectrum numbers, `integer` prefers whole numbers |
| `--emit-asm` | Also writes the Z80 source |
| `--map` | Prints memory, banks and the size of each part |
| `--debug-checks` | Stops on overflow or a full stack and reports BASIC line numbers |
| `--break` | Lets BREAK stop loops |
| `--loader-border`, `--loader-paper`, `--loader-ink` | Colours while loading |
| `--name` | Name on tape |
| `--run`, `--emulator` | Opens the result in your emulator |
| `--rom-dir` | Checks a folder of ROM files |

The exit code is 0 on success, 1 for errors in the program and 2 for a wrong option or file.

## The BASIC it accepts

Ordinary numbered Sinclair BASIC, including 128K and +3 commands. Several things are added:

**Labels** replace line numbers if you like.

    @loop
    PRINT "Hello"
    GO TO @loop

**Comments** start with `'`.

**Special characters in strings**: `\a` to `\u` are UDGs, and `{INK 2}`, `{PAPER 6}`, `{AT 5,3}` and so on insert colour and position codes. The keyboard panel in the Windows program types them for you.

**Directives** go on their own line.

| Directive | Meaning |
|---|---|
| `#MODEL 128k`, `#ORG 32768`, `#SCREEN "title.png"` | Same as the options |
| `#INT a,b` | 16-bit whole-number variables. `#INT ALL` covers every variable |
| `#BYTE a` | 8-bit variables (0 to 255) |
| `#FLOAT a` | Spectrum 5-byte numbers |
| `#BREAK` | BREAK stops loops |
| `#BANK 3` ... `#BANK MAIN` | Puts what follows in a RAM bank (0, 1, 3, 4, 6 or 7) |
| `#INCBIN name,"file"` | Includes a file |

**Assets**

    #SPRITE ship,16,2
    .......##.......
    ......####......
    #END
    #SPRITE logo,"logo.png"

    #UDG a
    ...##...
    ..####..
    .######.
    ########
    ########
    .######.
    ..####..
    ...##...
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

A `#UDG` with a single letter defines UDG characters from that letter on, eight rows each. A longer name makes a tile set, where `attr` sets the colours of the tile above it. Maps use one digit or letter per tile, with `.` for tile 0.

Draw them with `SPRITE ship,x,y` (exclusive-or, so drawing twice removes it; a third number of 1 merges the sprite with the background and 2 replaces it) and `MAP level1,@tiles,column,row`. On 128K models `FLIP` swaps between the two screens and `BANK n` pages memory.

**Assembly**

    LET r=USR @double
    ASM
    double: LD HL,(v_count)   ; v_ is the BASIC variable count
            ADD HL,HL
            LD B,H
            LD C,L
            RET
    END ASM

## The compiler's Windows program

The left side is the listing, the right side shows the result. It rebuilds as you type. Click a problem to go to its line.

- **Assembly**: the generated Z80.
- **Memory**: what is where, which memory is slowed by the screen, and what each bank holds.
- **Keyboard**: a Spectrum keyboard. Click a keyword or symbol to insert it.
- **Sprites**, **Tiles and maps**: draw, then insert. Editing an existing name updates it in the listing.
- **Preview** (F7): runs the program in the built-in emulator. Needs your ROM.
- **Run in emulator** (F6): opens your own emulator.

## The disassembler

    ZXSpec-DC game.z80 --html --dump-sprites -o out

It writes `.asm` source that assembles back to the same bytes, plus any BASIC listing it finds.

| Option | Meaning |
|---|---|
| `--ctl` | Control file with your own regions and labels |
| `--entry` | Extra start address. Repeat as needed; `3:49152` means bank 3 |
| `--trace-map` | List or bitmap of executed addresses, or an `.rzx` to replay (needs your ROM) |
| `--run-tape` | Loads the tape first, for games with their own loader (needs your ROM) |
| `--org` | Load address of a raw binary |
| `--basic-only`, `--dump-sprites`, `--html`, `--save-ctl` | Extra or reduced output |

Control files are plain text: `c` code, `b` bytes, `w` words, `t` text, `s` space, `i` ignore, each followed by an address, for example `t 33297`. `@ 3:49152 sprite=2,16` marks graphics 2 bytes wide and 16 pixels high.

## The workbench

- Blue text is a link. **Back** and **Forward** work as in a browser.
- Select lines, or bytes in the hex view, then press **Code**, **Bytes**, **Words**, **Text** or **Sprite**. The listing updates at once. Save the control file to keep the changes.
- **Go to or find** takes an address, `bank:address`, a label or text.
- The graphics panel shows memory as a picture. Change the width until a shape appears.
- **Memory** switches between main memory, banks 0 to 7 and ROMs.
- Import an execution trace from the File menu for the most reliable split between code and data.

## The Media Toolkit

**Archives.** Two panes hold any number of tapes and disks. Drag files between them, from Windows Explorer, or out to Explorer. *Save as* converts the whole archive to another format.
- *Insert loader* writes a BASIC program that loads and starts the CODE blocks.
- *Loader audit* names the loading scheme of each TZX block.
- *Repair checksums* corrects damaged blocks' checksums. It cannot restore damaged data.
- Edit the name and address under the list.
- `.TZX` blocks you do not touch are saved exactly as they were, timings included.

**Screen studio.** Drop a picture, choose the dithering and move the sliders. The preview is the exact Spectrum result. Raise *Attribute clash smoothing* if neighbouring cells jump between colours.

**Snapshots.** Edit registers, ports and memory, look at each bank, export memory, or save as another format or a loading tape. Tapes open here too: with your ROM they are really loaded.

**Trainers.** Open a game and a `.POK` file, tick the cheats and save a patched copy.

**Tape deck.** Plays a tape through the PC's sound output, or exports audio at 1x, 2x or 3x. Opening a `.WAV` or `.VOC` decodes it to a tape. Only 1x loads with the Spectrum's own `LOAD ""`.

**Batch convert.** Add a folder, choose a format, press Convert. `scr` and `png` pull the loading screens out of every file.

**ROM Manager.** See below.

## ROMs and emulators

Choose the folder with your ROM files in the ROM Manager. All five programs share the setting, stored in `%APPDATA%\ZXSpecSuite\settings.json`. Known ROMs show "SHA-256 verified". Another ROM of the right size can be assigned to a model by hand.

Set your emulator in the same place. `{file}` in the arguments is replaced by the file to open and `{model}` by the model.

## Limits

Compiler
- `VAL` and numeric `INPUT` accept numbers and expressions, but not the program's variable names.
- The strings of `PLAY` must be fixed text.
- `LOAD` and `SAVE` handle CODE, SCREEN$ and arrays, not BASIC programs. `MERGE`, `CONTINUE`, `FORMAT` and Microdrive commands are refused with an error. `LIST` is ignored.
- `INPUT` can delete, but has no cursor movement.
- `.rom` cartridges cannot use ROM routines, so only a subset of BASIC compiles to them. The compiler says which statement is the problem.

Media
- A snapshot turned into a tape loses 256 bytes of the picture, which hold the restart code.
- Hard disk images: files in the root folder can be written, with short 8.3 names. FAT16 and FAT32 are read.
- Cheats for tapes only reach plain CODE blocks. For packed games, patch a snapshot.
- 2x and 3x audio needs a turbo loader on the Spectrum.

# Existing machine code

Many Spectrum programs are BASIC with some machine code hidden in them. This guide says what the compiler does with that machine code, wherever it is kept.

The short answer: **machine code stays at the address it was written for, and the compiled program keeps out of its way.** Most programs need no changes.

| Where the machine code is | What the compiler does | Sample |
|---|---|---|
| [One `REM` line at the start](#one-rem-line) | Keeps it at its address, normally 23760 | `1-one-rem-line.bas` |
| [A `REM` whose code holds its own addresses](#code-that-holds-its-own-addresses) | The same. Nothing inside it is changed | `2-rem-with-addresses.bas` |
| [Several `REM` lines](#several-rem-lines) | Keeps them all, with the 6 bytes between them | `3-several-rem-lines.bas` |
| [Lines numbered 0, or 10000 and more](#hidden-lines) | Reads them and keeps them where they were | `4-hidden-lines.bas` |
| [`DATA`, `POKE`d into memory](#data-poked-into-memory) | Stays below the address in `CLEAR` | `5-data-loader.bas` |
| [Hex text, `POKE`d into memory](#data-poked-into-memory) | The same | `6-hex-loader.bas` |
| [A string](#strings) | Makes the usual `PEEK 23627` sum find the string | `7-string.bas` |
| [The printer buffer or the UDG area](#the-printer-buffer-and-the-udg-area) | Never uses either itself | `8-printer-buffer-and-udg.bas` |
| [A `CODE` block on the tape](#code-blocks-on-the-tape) | Copies the block to the new tape and keeps its memory free | `9-code-block.bas` |

The samples are in `samples\machine-code`. Open one in the compiler and press **F5**, or build it on the command line:

```
ZXSpec-C samples\machine-code\1-one-rem-line.bas -o one.tap
```

Each sample also works as ordinary BASIC. Choose **BASIC only** to compare the two.

## Opening an old program

Open the tape, disk or snapshot itself, not a typed listing. The compiler then sees every byte, including those a listing can't show. In the listing it makes:

- machine code in a `REM` is written as hex, such as `1 REM {0x01D204C9}`;
- `#ADDRESS` gives the original address of a `REM` that isn't at the start;
- `#BLOCKS "game.tap"` brings along the other files that follow the program on a tape.

To type machine code yourself, write it in the same way: `1 REM {0x01D204C9}`.

## REM lines

### One REM line

BASIC programs start at 23755. The line number, the line length and the `REM` keyword take 5 bytes, so the text of the first line starts at **23760**.

The compiled program puts a small BASIC program in the same place, with the same `REM` line at the start. The code is therefore exactly where it was, and every way of calling it works:

```
10 RANDOMIZE USR 23760
20 LET start=23760: LET x=USR (start+16)
30 PRINT USR (PEEK 23635+256*PEEK 23636+5)
```

A `REM` counts as machine code if it has bytes that a comment wouldn't have, or if a `USR`, `PEEK` or `POKE` uses its address. Ordinary comments are left out.

### Code that holds its own addresses

`CALL`, `JP` and `LD HL,(address)` inside the `REM`, and tables of addresses, need the code to be at one fixed place. It is, so they work.

### Several REM lines

Between the text of one `REM` line and the text of the next there are always 6 bytes: ENTER, the line number (2 bytes), the line length (2 bytes) and `REM`. The compiler keeps them, so code in one line can read data in the next. If the code writes over those bytes, that works too.

`REM` lines further down the program are also kept at their original addresses. The compiler fills the gap before them with empty `REM` lines. If there is no room for one that nothing seems to use, it is left out, with a warning.

### Hidden lines

Programmers `POKE`d odd line numbers into a program so that a line couldn't be edited or listed.

- **Line 0**, even several of them, is kept.
- **Lines 10000 to 16383** are kept, and run as usual.
- **Lines 16384 and above**: a Spectrum takes such a line as the end of the program. The compiler does the same, with a warning, but keeps the machine code in it.

Lines whose numbers are out of order stay in the order they were in. The listing then starts with `#STORED_ORDER`.

## DATA POKEd into memory

```
10 CLEAR 59999
20 FOR a=60000 TO 60063: READ b: POKE a,b: NEXT a
30 PRINT USR 60000
```

`CLEAR` tells BASIC to stay below an address. The compiler obeys the lowest `CLEAR` address in the program: its code, variables, arrays and strings all stay below it. If the program doesn't fit under it at the usual start address, the compiler tries lower ones. If it doesn't fit at all, that is an error, not a crash later.

- **No `CLEAR`**: you get a warning if the program `POKE`s or calls an address that it uses itself, or that its strings could grow into. The warning gives the `CLEAR` to add.
- **`CLEAR` with a calculated address**: the compiler can't know the address, and says so. Use `#RESERVE` instead (see [Directives](#directives)).
- **You chose the start address yourself**: it is kept, with a warning if it is above the `CLEAR` address.

## Strings

```
10 LET m$=CHR$ 1+CHR$ 42+CHR$ 0+CHR$ 201
20 PRINT USR (PEEK 23627+256*PEEK 23628+3)
```

On a Spectrum, 23627 and 23628 hold the address of the first variable, and a string's text starts 3 bytes after that. Compiled programs store variables differently. The compiler therefore answers those two `PEEK`s so that the sum comes out at the text of the string. It also works when done in steps, or with a character array such as `DIM m$(40)`, where the text starts 6 bytes further on.

The string or array must be the **first variable the program makes**. If a number comes first and the address is used with `USR`, the compiler gives an error. Move the string's `LET` or `DIM` to the start.

The string must not change length later, because strings move when they do. That is also true on a Spectrum.

## The printer buffer and the UDG area

Compiled programs don't use 23296 to 23551, or the UDG characters from 65368 (32600 on a 16K), for anything of their own. Code that you put there stays.

- On **128K models** the ROM uses the first area for paging. Code there breaks the machine, in BASIC as well, and the compiler warns you.
- `LPRINT`, `LLIST` and `COPY` use the printer buffer on a 48K, just as they do in BASIC.
- `POKE`ing UDG graphics over code in the UDG area replaces it, as in BASIC.

## CODE blocks on the tape

If a program loads its own machine code with `LOAD ""CODE`, that block has to be on the new tape. There are three ways to put it there:

| Directive | Use |
|---|---|
| `#BLOCKS "game.tap"` | Every file that follows the program on that tape. Added for you when you open a tape |
| `#BLOCK mcode,50000,"mcode.bin"` | One file, loading at 50000 |
| `#BLOCK mcode,50000` | Hex bytes on the lines that follow, up to `#END`. A `;` starts a comment |

The blocks come after the compiled program, in their original order. The compiler keeps the program out of the memory they load into, even if there is no `CLEAR`.

A compiled `LOAD` always reads the **tape**. On a disk or Microdrive cartridge the files are copied, but the program looks for them on a tape, and the compiler warns you. A snapshot has no tape, so the blocks are left out with a warning. The compiler's own **Preview** does have them.

## What USR gives back

`USR` gives the number in the BC register, from 0 to 65535, exactly as in BASIC. `LET`, `PRINT`, `RANDOMIZE`, sums and `IF` all work with it.

The machine code itself follows the same rules as when BASIC calls it: end with `RET`, and keep IY (or put 23610 back in it) if interrupts are on or the ROM is used.

## Slow memory

Memory from 16384 to 32767 is shared with the screen, so code there runs more slowly. Code in a `REM` always was there. If `CLEAR` pushes the compiled program below 32768, it is slower too. The compiler says when that happens.

## Output formats

| Format | `REM` code at its address | `CODE` blocks |
|---|---|---|
| `.tap`, `.tzx`, `.wav` | Yes | On the tape, after the program |
| `.dsk` | Yes | On the disk, but `LOAD` reads the tape |
| `.sna`, `.z80`, `.szx` | Yes | Left out, with a warning |
| `.trd`, `.scl`, `.mdr` | **No.** TR-DOS and the Microdrive move BASIC to another address, so the original code wouldn't work either. This is an error | On the disk or cartridge, but `LOAD` reads the tape |
| `.bin`, `.rom` | No. There is no BASIC program in them, so the code is moved | Left out |

## Moving the code instead

You can have `REM` code moved into the compiled program, to save memory or for the formats above. Turn off **Build → Keep machine code in REM lines at its address**, or use `--preserve-rem relocate`.

The compiler then follows the code from each `USR`, and changes the `CALL`s, jumps and addresses it finds. It can't recognise tables of addresses, or addresses worked out while the program runs, so test the result. A calculated `USR` address can't be changed: the compiler warns about it, or gives an error if there are no plain addresses at all.

This was the normal setting up to version 0.9.2. Projects saved by those versions still have it.

## Directives

| Directive | Meaning |
|---|---|
| `#ADDRESS 24100` | The next line is a `REM` that must be at this address in memory |
| `#STORED_ORDER` | Keep the lines in the order they are written, not in number order |
| `#RESERVE 50000,1000` | Keep the compiled program out of 1000 bytes from 50000 |
| `#BLOCK name,address,"file"` | Put a `CODE` file on the tape after the program |
| `#BLOCK name,address` ... `#END` | The same, with hex bytes in the listing |
| `#BLOCKS "file"` | Put every file that follows the program in this tape or disk on the new tape |

## Messages

| Message | What to do |
|---|---|
| *The program starts at ... to stay clear of...* | Nothing. The program was moved to make room |
| *...they do not fit clear of...* | Raise the `CLEAR` address if the machine code allows, make arrays smaller, or choose **Prefer 16-bit** numbers |
| *Address ... is inside the compiled program* | Add the `CLEAR` it suggests |
| *Strings can grow up to address...* | Add the `CLEAR` it suggests |
| *The address in this CLEAR is only known when the program runs* | Use a plain number in `CLEAR`, or add `#RESERVE` |
| *...moves the start of BASIC...* | Save a tape, or let the compiler move the code |
| *...part of the ROM's paging area...* | Compile for the 48K, or move the code |
| *A calculated USR address cannot be changed...* | Keep the code at its address |

## What can't work

- Machine code that changes the BASIC program itself, or reads BASIC variables by their names. The compiled program has neither.
- Machine code that calls the BASIC interpreter to run a line of the old program.
- Machine code that expects BASIC's own `GO SUB` stack.

Such programs can still be saved with **BASIC only**.

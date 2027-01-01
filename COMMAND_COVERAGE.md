# Spectrum BASIC command coverage

How the compiler (version 0.9.7) handles every keyword of 48K, 128K and +3 BASIC, and how a compiled program differs from the same program run by the Spectrum itself.

**BASIC only** output is ordinary BASIC, so every keyword works there exactly as on a Spectrum. This page is about programs compiled to machine code.

| Coverage | Keywords |
|---|---|
| Works as on a Spectrum | Statements: `BEEP` `BORDER` `BRIGHT` `CIRCLE` `CLOSE #` `CLS` `COPY` `DATA` `DEF FN` `DIM` `DRAW` `FLASH` `FOR` `GO SUB` `GO TO` `IF` `INK` `INVERSE` `LET` `LPRINT` `NEW` `NEXT` `OPEN #` `OUT` `OVER` `PAPER` `PAUSE` `PLOT` `POKE` `PRINT` `RANDOMIZE` `READ` `REM` `RESTORE` `RUN` `STOP`. Functions: `ABS` `ACS` `ASN` `ATN` `ATTR` `BIN` `CHR$` `CODE` `COS` `EXP` `FN` `IN` `INKEY$` `INT` `LEN` `LN` `PEEK` `PI` `POINT` `RND` `SCREEN$` `SGN` `SIN` `SQR` `STR$` `TAN` `USR`. Also `AND` `OR` `NOT` `AT` `TAB` `LINE` `STEP` `THEN` `TO` `<=` `>=` `<>` |
| Works, with exceptions | `CLEAR` `INPUT` `LOAD` `PLAY` `RETURN` `SAVE` `VAL` `VAL$` `VERIFY` |
| Needs a 128K model | `PLAY` `SPECTRUM` |
| Needs the +3 | `CAT` `ERASE` `MOVE` |
| Accepted, does nothing | `LIST` `LLIST`, with a warning |
| Not possible in a compiled program | `CONTINUE` `MERGE` `FORMAT`, with an error |

## Exceptions

| Keyword | Difference |
|---|---|
| `CLEAR` | Clears the variables and the screen, and empties the `GO SUB` stack. The program stays below the lowest `CLEAR` address in the listing from the start, not only from the moment `CLEAR` runs. A calculated address gives a warning |
| `INPUT` | Takes numbers and expressions, but not the names of the program's variables. The cursor can't be moved |
| `LOAD`, `SAVE`, `VERIFY` | Work with `CODE`, `SCREEN$` and `DATA`. A BASIC program can't be loaded or saved. They always use the tape |
| `PLAY` | The strings must be constant. Three channels, no MIDI |
| `RETURN` | Without a `GO SUB` it does not give report 7 |
| `VAL`, `VAL$` | Can't use the program's variables: `VAL "a+1"` stops with report 2 |
| `CAT`, `ERASE`, `MOVE` | +3 disk only. The Microdrive forms give an error |

## In every compiled program

- A variable that was never given a value is 0 or empty. A Spectrum stops with report 2, Variable not found.
- Error reports are the Spectrum's own, but name the loader's line. Turn on **Debug checks** to see the real line number.
- BREAK does not stop the program, unless it stops at `scroll?` or you turn on **Allow BREAK**.
- **Prefer 16-bit** numbers wrap round past 32767. **Automatic** and **Always 5-byte** numbers give the Spectrum's results.

## How this was checked

- Each keyword was compiled for the 48K and the +3, and as BASIC only.
- More than 40 programs in the test suite are run twice, once compiled and once by the Spectrum's own ROM, and the two screens are compared.
- The error reports for 20 mistakes, such as a bad subscript, division by zero and running out of `DATA`, were compared with the ROM's in the same way. The exceptions found are listed above.

## Rebuilding BASIC

The decompiler rebuilds the BASIC of programs made by this compiler. It handles every statement above except `PLAY`, whose strings are not in the compiled program.

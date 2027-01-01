# Ideas for later versions

Nothing here is promised, and the order may change. Suggestions are welcome as [issues](../../issues).

What still has to be tested before version 1.0 is in [TEST_PLAN.md](TEST_PLAN.md). That work comes first.

## First choices

- **Sound and a joystick in the preview.** The preview is silent and has no joystick, so a game can't be tried properly in it. The music and sound effects below need this first.
- **Music that plays while the program runs.** `PLAY` stops the program until the tune ends. A player that runs on interrupts would give games background music, including tunes from AY music trackers.
- **Sound effects.** Short effects for the 48K beeper and the AY chip, with a small editor to make them.
- **Packed screens and data.** Only maps can be packed now. A full screen takes 6,912 bytes, so this would help most on a 48K.
- **Turbo loading tapes.** The Tape deck can save sound at 2x and 3x speed, but nothing makes the loader that reads it.

## Compiler

### Spectrum features

- Sprites without flicker, with masks, animation and collision checks.
- Commands for Kempston, Sinclair and Cursor joysticks, and the Kempston mouse.
- Text in 42 and 64 columns, and your own character sets.
- Interrupt routines written in BASIC, for a timer or a striped border, for example.
- `LOAD` and `SAVE` on +3, TR-DOS and Microdrive. They only use the tape now.
- `PLAY` with strings worked out while the program runs.

### Writing and testing programs

- Step through a program line by line in the preview, with breakpoints and the values of variables.
- Show which lines use fast whole numbers and which use the slower 5-byte ones.
- Keyword completion in the editor.
- Assemble a complete `.asm` file, such as one from the decompiler, straight to a tape.

## Decompiler

- Recognise well-known tape protection and packing schemes, and unpack the data.
- Find music and sound effects in a game, as it finds graphics now.
- Recognise programs made by other BASIC compilers.
- Step through a program in the workbench and see registers and memory change.

## Media Toolkit

- More picture modes in Screen studio: ULAplus, Timex hi-colour and multicolour. ULAplus screens can already be opened, but pictures can't be turned into them.
- `.pzx` tapes.
- Record from a microphone or line input, without a separate recording program.
- Compare two files, byte by byte and line by line.
- Long file names and folders on hard disk images.
- Edit a program inside a snapshot when its length changes.

## After 1.0

- ZX Spectrum Next: `.nex` files, the extra Z80 instructions, hardware sprites and Layer 2.
- Other machines: Timex TC2048 and TS2068, Pentagon and Scorpion.

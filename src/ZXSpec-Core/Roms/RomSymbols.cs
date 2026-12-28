using ZXSpec.Core.Models;
namespace ZXSpec.Core.Roms;

/// <summary>Entry points of the Spectrum ROMs: names from the published ROM documentation, with our own descriptions. No ROM code is included.</summary>
public static class RomSymbols
{
    const string Rom48 = """
0000 START|reset the machine
0008 ERROR_1|error restart: report code follows
0010 PRINT_A_1|print the character in A
0018 GET_CHAR|fetch current BASIC character
0020 NEXT_CHAR|fetch next BASIC character
0028 FP_CALC|floating-point calculator: literals follow
0030 BC_SPACES|make BC bytes of workspace
0038 MASK_INT|50 Hz interrupt: frame counter and keyboard
0066 RESET|NMI handler
028E KEY_SCAN|scan the keyboard matrix
02BF KEYBOARD|read and decode the keyboard
031E K_TEST|test for a valid key
0333 K_DECODE|decode key value to character
03B5 BEEPER|sound the beeper: DE cycles, HL period
03F8 BEEP|BEEP command
04C2 SA_BYTES|save a block to tape
0556 LD_BYTES|load or verify a block from tape
05E7 LD_EDGE_2|time two tape edges
05E3 LD_EDGE_1|time one tape edge
0605 SAVE_ETC|SAVE, LOAD, VERIFY and MERGE commands
075A SA_ALL|SAVE/LOAD control with a prepared header
07CB VR_CONTRL|load or verify data block
0970 SA_CONTRL|save header and data
09F4 PRINT_OUT|output a character to screen or printer
0AD9 PO_ABLE|print a printable character
0B24 PO_ANY|print any character
0B7F PR_ALL|draw a character on screen
0BDB PO_ATTR|set attribute byte
0C0A PO_MSG|print message number A from table DE
0C55 PO_SCR|test for scroll
0D4D TEMPS|copy permanent colours to temporary
0D6B CLS|clear the screen
0D6E CLS_LOWER|clear the lower screen
0DAF CL_ALL|clear whole display
0DD9 CL_SET|set print position
0DFE CL_SC_ALL|scroll the whole screen
0E00 CL_SCROLL|scroll B+1 lines
0E44 CL_LINE|clear B lines from the bottom
0E88 CL_ATTR|find attribute address
0E9B CL_ADDR|display address of line
0EAC COPY|copy screen to ZX Printer
0F2C EDITOR|line editor
10A8 KEY_INPUT|get key from keyboard
11B7 NEW|NEW command
11CB START_NEW|initialise the system
12A2 MAIN_EXEC|main execution loop
1303 MAIN_4|report handling
15D4 WAIT_KEY|wait for a key press
15DE WAIT_KEY1|wait for input
15EF OUT_CODE|print digit
15F2 PRINT_A_2|print character through current channel
1601 CHAN_OPEN|open channel A
1615 CHAN_FLAG|set channel flags
1642 CHAN_S|select upper screen
1655 MAKE_ROOM|make BC bytes of room at HL
1664 POINTERS|adjust system pointers
16B0 SET_MIN|clear editing area, workspace and calculator stack
16BF SET_WORK|clear workspace and calculator stack
16C5 SET_STK|clear calculator stack
16DB INDEXER|search a table
16E5 CLOSE|CLOSE # command
1736 OPEN|OPEN # command
196E LINE_ADDR|find BASIC line HL
19B8 NEXT_ONE|find next line or variable
19DD DIFFER|find length between addresses
19E5 RECLAIM_1|reclaim space DE to HL
19E8 RECLAIM_2|reclaim BC bytes at HL
1A1B OUT_NUM_1|print integer in BC
1A28 OUT_NUM_2|print line number at HL
1B17 LINE_SCAN|check syntax of a line
1B8A LINE_RUN|run a BASIC line
1BB0 REPORT_0|report 0 OK
1BF4 STMT_NEXT|go to next statement
1C8A REPORT_C|report C Nonsense in BASIC
1CDE FETCH_NUM|fetch optional number
1CEE STOP|STOP command
1CF0 IF|IF command
1D03 FOR|FOR command
1DAB NEXT|NEXT command
1DED READ_3|READ command
1E27 DATA|DATA command
1E42 RESTORE|RESTORE command
1E4F RANDOMIZE|RANDOMIZE command
1E5F CONTINUE|CONTINUE command
1E67 GO_TO|GO TO command
1E7A OUT|OUT command
1E80 POKE|POKE command
1E94 FIND_INT1|get byte from calculator stack
1E99 FIND_INT2|get word from calculator stack
1E9F REPORT_B|report B Integer out of range
1EA1 RUN|RUN command
1EAC CLEAR|CLEAR command
1EED GO_SUB|GO SUB command
1F05 TEST_ROOM|check for BC bytes of free memory
1F15 REPORT_4|report 4 Out of memory
1F23 RETURN|RETURN command
1F3A PAUSE|PAUSE command
1F3D PAUSE_1|wait BC frames
1F54 BREAK_KEY|test for BREAK: carry clear if pressed
1FC9 LPRINT|LPRINT command
1FCD PRINT|PRINT command
203C PR_STRING|print BC characters from DE
2070 STR_ALTER|change stream
2089 INPUT|INPUT command
2294 BORDER|BORDER command
229B BORDER_1|set border colour A
22AA PIXEL_ADD|address of pixel B,C
22CB POINT_SUB|POINT function
22DC PLOT|PLOT command
22E5 PLOT_SUB|plot point B,C
2307 STK_TO_BC|fetch two values into B and C
2314 STK_TO_A|fetch value into A
2320 CIRCLE|CIRCLE command
232D CIRCLE_1|draw circle from calculator stack
2382 DRAW|DRAW command
2394 DRAW_ARC|draw arc from calculator stack
2477 LINE_DRAW|draw line from calculator stack
24B7 DRAW_LINE|draw line, operands on stack
24BA DRAW_LINE1|draw line B,C with signs D,E
24F9 REPORT_BC|report B Integer out of range
24FB SCANNING|evaluate an expression
2530 SYNTAX_Z|test for syntax checking
2535 S_SCRN_S|SCREEN$ function
2580 S_ATTR_S|ATTR function
28B2 LOOK_VARS|find a variable
2AB1 STK_ST_0|stack string address DE length BC
2AB2 STK_STO|store string parameters
2AB6 STK_STORE|store 5 bytes on calculator stack
2AFF LET|LET command
2BF1 STK_FETCH|fetch 5 bytes from calculator stack
2C02 DIM|DIM command
2C88 ALPHANUM|test for letter or digit
2C8D ALPHA|test for letter
2C9B DEC_TO_FP|decimal text to number
2D1B NUMERIC|test for digit
2D22 STK_DIGIT|stack a digit
2D28 STACK_A|stack A as a number
2D2B STACK_BC|stack BC as a number
2D3B INT_TO_FP|integer text to number
2D4F E_TO_FP|apply exponent
2D7F INT_FETCH|fetch small integer
2D8E INT_STORE|store small integer
2DA2 FP_TO_BC|number to BC
2DD5 FP_TO_A|number to A
2DE3 PRINT_FP|print number from calculator stack
300F SUBTRACT|subtract
3014 ADDITION|add
30A9 HL_HLDE|HL = HL * DE
30CA MULTIPLY|multiply
31AF DIVISION|divide
3297 RE_STACK|convert to full floating point
335B CALCULATE|calculator main loop
33A9 TEST_5_SP|check for 5 bytes of space
33B4 STACK_NUM|push number at HL
33C0 MOVE_FP|copy 5 bytes
34BC USR_STR|USR string
34B3 USR_NO|USR number
35BF STK_PNTRS|calculator stack pointers
35DE VAL|VAL and VAL$
361F STR|STR$
3D00 CHARSET|character set, 96 characters of 8 bytes
""";
    const string Dos = """
0100 DOS_INITIALISE|initialise +3DOS
0103 DOS_VERSION|get version
0106 DOS_OPEN|open file
0109 DOS_CLOSE|close file
010C DOS_ABANDON|abandon file
010F DOS_REF_HEAD|point IX at header data
0112 DOS_READ|read bytes
0115 DOS_WRITE|write bytes
0118 DOS_BYTE_READ|read a byte
011B DOS_BYTE_WRITE|write a byte
011E DOS_CATALOG|catalogue disk
0121 DOS_FREE_SPACE|free space on disk
0124 DOS_DELETE|delete file
0127 DOS_RENAME|rename file
012A DOS_BOOT|boot an operating system
012D DOS_SET_DRIVE|set default drive
0130 DOS_SET_USER|set default user
0133 DOS_GET_POSITION|get file position
0136 DOS_SET_POSITION|set file position
0139 DOS_GET_EOF|get end of file position
013C DOS_GET_1346|get memory use
013F DOS_SET_1346|set memory use
0142 DOS_FLUSH|write pending data
0145 DOS_SET_ACCESS|change open file access
0148 DOS_SET_ATTRIBUTES|set file attributes
014B DOS_OPEN_DRIVE|open drive as a file
014E DOS_SET_MESSAGE|enable error messages
""";
    static Dictionary<int, (string, string)> P(string s) => s.Replace("\r", "").Split('\n').Select(l => { var b = l[5..].Split('|'); return (Convert.ToInt32(l[..4], 16), (b[0], b[1])); }).ToDictionary(x => x.Item1, x => x.Item2);
    static readonly Dictionary<int, (string Name, string Text)> A48 = P(Rom48), ADos = P(Dos);
    static readonly Dictionary<int, (string Name, string Text)> A128 = new() { [0x5B00] = ("SWAP", "swap ROMs"), [0x0000] = ("RESET_128", "reset, 128K editor ROM") };
    /// <summary>Finds a named routine. rom is the paged ROM number; the last ROM of every model is 48K BASIC, and ROM 2 on +2A/+3 is +3DOS.</summary>
    public static (string Name, string Text)? Find(int address, HardwareProfile p, int? rom = null)
    { int r = rom ?? p.BasicRom; (string, string) v; if (r == p.BasicRom) return A48.TryGetValue(address, out v) ? v : null; if (r == 2 && p.HasPort1FFD) return ADos.TryGetValue(address, out v) ? v : null; return A128.TryGetValue(address, out v) ? v : null; }
    public static IReadOnlyDictionary<int, (string Name, string Text)> Basic48 => A48;
    /// <summary>Comment for a port access, given what is known of the port number.</summary>
    public static string? Port(int port, bool full, bool write, HardwareProfile p)
    {
        if ((port & 0xFF) == 0xFE) return write ? "ULA: border, beeper and MIC" : "ULA: keyboard and EAR"; if ((port & 0xFF) == 0x1F && !write) return "Kempston joystick"; if ((port & 0xFF) == 0xFB) return "ZX Printer"; if (!full) return null;
        return port switch { 0xFFFD => write ? "AY-3-8912: select register" : "AY-3-8912: read register", 0xBFFD => "AY-3-8912: write data", 0x7FFD => "memory paging: RAM bank, screen and ROM", 0x1FFD => "+2A/+3 paging, disk motor and printer strobe", 0x2FFD => "floppy controller status", 0x3FFD => "floppy controller data", 0x0FFD => "printer port", 0xBF3B => "ULAplus register", 0xFF3B => "ULAplus data", _ => null };
    }
}

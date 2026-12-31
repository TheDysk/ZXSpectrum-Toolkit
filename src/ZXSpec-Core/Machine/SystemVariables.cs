namespace ZXSpec.Core.Machine;

/// <summary>Names, sizes and power-on values of the 48K BASIC system variables ($5C00-$5CB5).</summary>
public static class SystemVariables
{
    public const int Start = 0x5C00, End = 0x5CB5;
    public static readonly IReadOnlyList<(int Address, int Size, string Name, string Description)> All = new (int, int, string, string)[]
    {
        (23552,8,"KSTATE","keyboard scanning state"),(23560,1,"LAST_K","last key pressed"),(23561,1,"REPDEL","delay before key repeat"),(23562,1,"REPPER","key repeat interval"),(23563,2,"DEFADD","DEF FN argument address"),(23565,1,"K_DATA","second byte of keyed colour control"),(23566,2,"TVDATA","colour and AT/TAB control bytes"),(23568,38,"STRMS","stream offsets"),
        (23606,2,"CHARS","character set address minus 256"),(23608,1,"RASP","warning buzz length"),(23609,1,"PIP","keyboard click length"),(23610,1,"ERR_NR","report code minus 1"),(23611,1,"FLAGS","BASIC control flags"),(23612,1,"TV_FLAG","television flags"),(23613,2,"ERR_SP","error return stack pointer"),(23615,2,"LIST_SP","automatic list return address"),(23617,1,"MODE","K, L, C, E or G cursor"),
        (23618,2,"NEWPPC","line to jump to"),(23620,1,"NSPPC","statement to jump to"),(23621,2,"PPC","current line number"),(23623,1,"SUBPPC","current statement number"),(23624,1,"BORDCR","border and lower screen colours"),(23625,2,"E_PPC","line with edit cursor"),(23627,2,"VARS","variables area"),(23629,2,"DEST","variable being assigned"),(23631,2,"CHANS","channel data"),(23633,2,"CURCHL","current channel"),
        (23635,2,"PROG","BASIC program"),(23637,2,"NXTLIN","next program line"),(23639,2,"DATADD","last DATA item terminator"),(23641,2,"E_LINE","line being typed"),(23643,2,"K_CUR","edit cursor address"),(23645,2,"CH_ADD","next character to interpret"),(23647,2,"X_PTR","syntax error marker"),(23649,2,"WORKSP","temporary workspace"),(23651,2,"STKBOT","calculator stack bottom"),(23653,2,"STKEND","calculator stack end"),
        (23655,1,"BREG","calculator B register"),(23656,2,"MEM","calculator memory address"),(23658,1,"FLAGS2","more flags (bit 3 = CAPS LOCK)"),(23659,1,"DF_SZ","lines in lower screen"),(23660,2,"S_TOP","top line of automatic listing"),(23662,2,"OLDPPC","line for CONTINUE"),(23664,1,"OSPCC","statement for CONTINUE"),(23665,1,"FLAGX","INPUT and assignment flags"),(23666,2,"STRLEN","string length in assignment"),
        (23668,2,"T_ADDR","syntax table address"),(23670,2,"SEED","random number seed"),(23672,3,"FRAMES","50 Hz frame counter"),(23675,2,"UDG","user defined graphics address"),(23677,2,"COORDS","last point plotted"),(23679,1,"P_POSN","printer column"),(23680,2,"PR_CC","printer buffer position"),(23682,2,"ECHO_E","input buffer end position"),(23684,2,"DF_CC","print position in display file"),
        (23686,2,"DF_CCL","lower screen print position"),(23688,2,"S_POSN","print column and row"),(23690,2,"SPOSNL","lower screen column and row"),(23692,1,"SCR_CT","lines until 'scroll?'"),(23693,1,"ATTR_P","permanent colours"),(23694,1,"MASK_P","permanent colour mask"),(23695,1,"ATTR_T","temporary colours"),(23696,1,"MASK_T","temporary colour mask"),(23697,1,"P_FLAG","OVER, INVERSE and colour 9 flags"),(23698,30,"MEMBOT","calculator memories"),(23728,2,"NMIADD","NMI address (unused)"),(23730,2,"RAMTOP","last byte available to BASIC"),(23732,2,"P_RAMT","last byte of RAM")
    };
    public static readonly IReadOnlyList<(int Address, int Size, string Name, string Description)> Extra128 = new (int, int, string, string)[]
    { (23296,20,"SWAP","ROM paging routine"),(23388,1,"BANKM","copy of last OUT to port $7FFD"),(23389,1,"RAMRST","RST 8 instruction"),(23399,1,"BANK678","copy of last OUT to port $1FFD (+3)") };
    /// <summary>Looks up the variable covering an address.</summary>
    public static (string Name, string Description, int Offset)? Find(int a, bool is128 = false) { foreach (var v in is128 ? All.Concat(Extra128) : All) if (a >= v.Address && a < v.Address + v.Size) return (v.Name, v.Description, a - v.Address); return null; }

    /// <summary>
    /// Builds the RAM state BASIC would have just after power-on, without needing a ROM image, so generated snapshots can call ROM routines.
    /// </summary>
    public static void Initialise(SpectrumMachineState m, int ramTop, byte[]? program = null, byte border = 7, byte attr = 0x38)
    {
        void B(int a, int v) => m.Write(a, (byte)v); void W(int a, int v) => m.WriteWord(a, v); for (int a = 0x5800; a < 0x5B00; a++) B(a, attr); for (int a = 0x5B00; a < 0x5CB6; a++) B(a, 0);
        for (int i = 0; i < 8; i += 4) B(23552 + i, 0xFF); B(23561, 35); B(23562, 5); int[] st = { 1, 6, 11, 1, 1, 6, 16 }; for (int i = 0; i < 7; i++) W(23568 + i * 2, st[i]); W(23606, 0x3C00); B(23608, 64); B(23610, 0xFF); B(23611, 0xCC); B(23620, 0xFF); B(23624, border << 3 | (border < 4 ? 7 : 0));
        int chans = 23734; W(23631, chans); byte[] ch = { 0xF4, 0x09, 0xA8, 0x10, 0x4B, 0xF4, 0x09, 0xC4, 0x15, 0x53, 0x81, 0x0F, 0xC4, 0x15, 0x52, 0xF4, 0x09, 0xC4, 0x15, 0x50, 0x80 }; m.WriteRange(chans, ch); W(23633, chans + 5);
        int prog = chans + ch.Length; W(23635, prog); W(23639, prog - 1); int vars = prog; if (program != null) { m.WriteRange(prog, program); vars += program.Length; } W(23627, vars); B(vars, 0x80); int el = vars + 1; W(23641, el); B(el, 13); B(el + 1, 0x80); int ws = el + 2; W(23643, el); W(23645, el); W(23649, ws); W(23651, ws); W(23653, ws); W(23656, 23698);
        B(23659, 2); B(23665, 0); W(23675, m.Profile.UdgBase); B(23679, 33); W(23680, 0x5B00); W(23682, 0x1721); W(23684, 0x4000); W(23686, 0x50E0); W(23688, 0x1821); W(23690, 0x1721); B(23692, 1); B(23693, attr); B(23695, attr); W(23730, ramTop); W(23732, m.Profile.Model == Models.SpectrumModel.Spectrum16K ? 0x7FFF : 0xFFFF);
        B(ramTop, 0x3E); W(ramTop - 2, 0x1303); W(23613, ramTop - 2); m.Regs.SP = (ushort)(ramTop - 2); m.Regs.IY = 0x5C3A; m.Regs.IM = 1; m.Regs.IFF1 = m.Regs.IFF2 = true; m.Regs.I = 0x3F; m.Regs.HLx = 0x2758; m.Border = border;
        if (m.Profile.HasPort7FFD) { m.Port7FFD = 0x10; B(23388, 0x10); if (m.Profile.HasPort1FFD) { m.Port1FFD = 0x04; B(23399, 0x04); } }
    }
}

using System.Text;
using ZXSpec.Core.Cpu;
using ZXSpec.Core.Decompiler;
using ZXSpec.Core.Graphics;
namespace ZXSpec.Core.Machine;

public sealed record SystemVariableRow(int Address, int Size, string Name, string Value, string Description);
public sealed record MemoryArea(int Start, int End, string Name, string Note) { public int Length => End - Start; public string Range => $"{Start}-{End - 1}"; }
/// <summary>A run of 8x8 pictures that looks like a character set.</summary>
public sealed record FoundFont(int Address, int Characters, double Score) { public override string ToString() => $"{Address} (${Address:X4}), {Characters} characters"; }

/// <summary>Explains and changes what is in a Spectrum's memory.</summary>
public static class MemoryInspector
{
    /// <summary>Every system variable with its value in words.</summary>
    public static List<SystemVariableRow> SystemVariables(SpectrumMachineState s)
    {
        var r = new List<SystemVariableRow>(); foreach (var v in s.Profile.HasPort7FFD ? Machine.SystemVariables.Extra128.Concat(Machine.SystemVariables.All) : Machine.SystemVariables.All) r.Add(new(v.Address, v.Size, v.Name, Value(s, v.Address, v.Size, v.Name), v.Description)); return r;
    }
    static string Value(SpectrumMachineState s, int a, int n, string name)
    {
        byte b = s.Read(a); if (n > 4) return string.Join(" ", s.ReadRange(a, Math.Min(n, 10)).Select(x => x.ToString("X2"))) + (n > 10 ? " ..." : ""); int v = n == 1 ? b : s.ReadWord(a); if (n == 3) v |= s.Read(a + 2) << 16; string Key() => b is >= 32 and < 127 ? $"{b} (\"{(char)b}\")" : b == 13 ? "13 (ENTER)" : b.ToString();
        return name switch
        {
            "LAST_K" => Key(), "ERR_NR" => b == 255 ? "255 (0 OK)" : $"{b} (report {(b < 9 ? (b + 1).ToString() : b < 27 ? ((char)('A' + b - 9)).ToString() : "?")})", "ATTR_P" or "ATTR_T" or "BORDCR" => $"{b} ({Attr(b)})", "FRAMES" => $"{v} ({TimeSpan.FromSeconds(v / 50.0):h\\:mm\\:ss} since switched on)", "CHARS" => $"{v} (characters at {(v + 256) & 0xFFFF})", "COORDS" => $"{b},{s.Read(a + 1)}", "REPDEL" or "REPPER" => $"{b} ({b / 50.0:0.0#} seconds)", "FLAGS2" => $"{b} (CAPS LOCK {((b & 8) != 0 ? "on" : "off")})", "SEED" => v.ToString(),
            "S_POSN" or "SPOSNL" => $"{v} (line {24 - s.Read(a + 1)}, column {33 - b})", _ when n == 2 => $"{v} (${v:X4})", _ => v.ToString()
        };
    }
    /// <summary>An attribute byte in BASIC's words.</summary>
    public static string Attr(byte b) => $"INK {b & 7}, PAPER {b >> 3 & 7}{((b & 64) != 0 ? ", BRIGHT" : "")}{((b & 128) != 0 ? ", FLASH" : "")}";
    /// <summary>Changes a system variable of one, two or three bytes.</summary>
    public static void SetSystemVariable(SpectrumMachineState s, SystemVariableRow v, int value) { if (v.Size > 3) throw new ArgumentException($"{v.Name} is a table. Change its bytes in the memory view."); if (value < 0 || value >= 1 << 8 * v.Size) throw new ArgumentException($"{v.Name} holds a number from 0 to {(1 << 8 * v.Size) - 1}."); for (int i = 0; i < v.Size; i++) s.Write(v.Address + i, (byte)(value >> 8 * i)); }

    /// <summary>What each part of memory is for, worked out from the system variables.</summary>
    public static List<MemoryArea> Map(SpectrumMachineState s)
    {
        var r = new List<MemoryArea>(); void A(int a, int b, string n, string note) { if (b > a) r.Add(new(a, b, n, note)); } int W(string n) => s.ReadWord(Machine.SystemVariables.All.First(v => v.Name == n).Address); int top = s.Profile.RamKb == 16 ? 0x8000 : 0x10000;
        A(0, 0x4000, "ROM", "BASIC and its routines; cannot be changed"); A(0x4000, 0x5800, "Screen picture", "256x192 pixels, one bit each"); A(0x5800, 0x5B00, "Screen colours", "32x24 cells"); A(0x5B00, 0x5C00, s.Profile.HasPort7FFD ? "128K system variables" : "Printer buffer", s.Profile.HasPort7FFD ? "paging routines and spare space" : "free if the ZX Printer is not used"); A(0x5C00, 0x5CB6, "System variables", "how BASIC keeps track of itself");
        int chans = W("CHANS"), prog = W("PROG"), vars = W("VARS"), eline = W("E_LINE"), works = W("WORKSP"), bot = W("STKBOT"), end = W("STKEND"), ramtop = W("RAMTOP"), udg = W("UDG"), sp = s.Regs.SP; bool ok = chans >= 0x5CB6 && prog > chans && vars >= prog && eline > vars && works >= eline && bot >= works && end >= bot && ramtop > end && ramtop < top;
        if (!ok) { A(0x5CB6, top, "Program", "the program has replaced BASIC's pointers, so the rest cannot be divided up"); return r; }
        A(0x5CB6, chans, "Microdrive maps", "only with Interface 1"); A(chans, prog, "Channel information", "keyboard, screen and printer"); A(prog, vars, "BASIC program", $"{Basic.BasicTokenizer.Split(s.ReadRange(prog, vars - prog)).Count} lines"); A(vars, eline, "Variables", $"{Basic.ProgramInspector.Variables(s.ReadRange(vars, eline - vars)).Count} variables"); A(eline, works, "Line being typed", ""); A(works, bot, "Workspace", ""); A(bot, end, "Calculator stack", ""); bool inside = sp > end && sp <= ramtop; A(end, inside ? sp : ramtop, "Free memory", inside ? "between the calculator and machine stacks" : ""); if (inside) A(sp, ramtop + 1, "Machine stack", "return addresses and GO SUB"); else r[^1] = r[^1] with { End = ramtop + 1 }; if (udg > ramtop && udg <= top - 168) { A(ramtop + 1, udg, "Above RAMTOP", "safe for machine code: NEW and CLEAR leave it alone"); A(udg, udg + 168, "User defined graphics", "21 characters, A to U"); A(udg + 168, top, "Above the UDGs", ""); } else A(ramtop + 1, top, "Above RAMTOP", "safe for machine code: NEW and CLEAR leave it alone"); return r;
    }

    /// <summary>
    /// Looks for character sets: 96 pictures of 8 bytes in the Spectrum's order, recognised by their shapes (a blank space, an
    /// underline at the bottom, a full stop low down, and so on), so no ROM data is needed.
    /// </summary>
    public static List<FoundFont> FindFonts(Func<int, byte> read, int start, int end)
    {
        var all = new List<FoundFont>(); for (int a = start; a + 768 <= end; a++) { if (read(a) != 0 || read(a + 7) != 0) continue; double sc = Score(read, a); if (sc >= .72) all.Add(new(a, 96, sc)); }
        var r = new List<FoundFont>(); foreach (var f in all.OrderByDescending(f => f.Score)) if (r.All(x => Math.Abs(x.Address - f.Address) >= 768)) r.Add(f); return r.OrderBy(f => f.Address).ToList();
    }
    static double Score(Func<int, byte> read, int a)
    {
        for (int i = 0; i < 8; i++) if (read(a + i) != 0) return 0; int Bits(byte b) { int n = 0; while (b != 0) { n += b & 1; b >>= 1; } return n; } int Ink(int c, int from = 0, int to = 8) { int n = 0; for (int y = from; y < to; y++) n += Bits(read(a + (c - 32) * 8 + y)); return n; } var seen = new HashSet<string>(); int good = 0; for (int c = 33; c < 128; c++) { int n = Ink(c); if (n is > 0 and < 48) good++; if (c < 127) seen.Add(string.Join(",", Enumerable.Range(0, 8).Select(y => read(a + (c - 32) * 8 + y)))); } if (good < 88 || seen.Count < 80) return 0;
        double p = 0, t = 0; void Test(bool ok, double w = 1) { t += w; if (ok) p += w; } int Rows(int c) { int n = 0; for (int y = 0; y < 8; y++) if (read(a + (c - 32) * 8 + y) != 0) n++; return n; }
        Test(Ink('.', 0, 4) == 0, 2); Test(Ink(',', 0, 3) == 0, 2); Test(Rows('-') <= 2, 2); Test(Rows('_') <= 2 && Ink('_', 0, 5) == 0, 2); Test(Ink('\'', 5, 8) == 0); Test(Ink('"', 5, 8) == 0); Test(Rows('=') is >= 2 and <= 5); Test(Rows('A') >= 5); Test(Rows('I') >= 5); Test(Ink('M') > Ink('I')); Test(Ink('W') > Ink('i')); Test(Ink('8') > Ink('1')); Test(Ink('B') > Ink('C')); Test(Ink('a', 0, 1) == 0); Test(Ink('e', 0, 1) == 0); Test(Ink('l') < Ink('m')); Test(Ink('.') < Ink(':')); Test(Rows('g') >= 4); Test(Ink('Q') >= Ink('O')); Test(Ink('|') < Ink('#')); return p / t;
    }

    /// <summary>Reads the text on a screen by comparing each cell with a character set. Cells that match nothing give "?".</summary>
    public static string ScreenText(byte[] screen, ReadOnlySpan<byte> font)
    {
        var known = new Dictionary<ulong, char>(); ulong Key(Func<int, byte> f) { ulong k = 0; for (int y = 0; y < 8; y++) k = k << 8 | f(y); return k; } var fo = font.ToArray(); for (int g = 0; g < 96; g++) { int c = g; ulong k = Key(y => fo[c * 8 + y]); char ch = g == 95 ? '©' : g == 64 ? '£' : (char)(32 + g); if (!known.ContainsKey(k)) known[k] = ch; if (!known.ContainsKey(~k)) known[~k] = ch; }
        var s = new StringBuilder(); for (int row = 0; row < 24; row++) { var l = new StringBuilder(); for (int col = 0; col < 32; col++) { int r = row, c = col; l.Append(known.TryGetValue(Key(y => screen[ScreenImage.Offset(c * 8, r * 8 + y)]), out char ch) ? ch : '?'); } s.Append(l.ToString().TrimEnd()).Append('\n'); } return s.ToString().TrimEnd('\n') + "\n";
    }
    /// <summary>A plain hex dump with addresses and characters.</summary>
    public static string HexDump(Func<int, byte> read, int start, int length) { var s = new StringBuilder(); for (int i = 0; i < length; i += 16) { var l = Enumerable.Range(0, Math.Min(16, length - i)).Select(k => read(start + i + k)).ToArray(); s.Append($"{start + i:X4}  {string.Join(" ", l.Select(b => b.ToString("X2"))),-47}  {string.Concat(l.Select(b => b is >= 32 and < 127 ? (char)b : '.'))}\n"); } return s.ToString(); }
    /// <summary>Instructions from an address, one after another, with their explanations.</summary>
    public static List<(Z80Instruction Code, string Words)> Disassemble(Func<int, byte> read, int start, int end, int count, Models.HardwareProfile profile) { var r = new List<(Z80Instruction, string)>(); var info = new Explainer.HardwareProfileInfo(profile, false); while (r.Count < count && start < end) { var i = Z80Decoder.Decode(a => a < end ? read(a) : (byte)0, start); r.Add((i, Explainer.Line(i, null, info))); start += i.Length; } return r; }

    /// <summary>Graphics as assembler or BASIC source.</summary>
    public static string TilesToSource(IEnumerable<byte[]> tiles, bool basic) { var s = new StringBuilder(); int n = 0; foreach (var t in tiles) { if (basic) s.Append($"{9000 + n} DATA {string.Join(",", t)}\n"); else s.Append($"    DEFB {string.Join(",", t.Select(b => "$" + b.ToString("X2")))} ; {n}\n"); n++; } return s.ToString(); }
}

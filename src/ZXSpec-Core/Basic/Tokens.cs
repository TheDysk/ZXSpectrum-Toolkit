using System.Text;
namespace ZXSpec.Core.Basic;

/// <summary>Sinclair keyword tokens $A3-$FF.</summary>
public static class Tokens
{
    public static readonly string[] Names = ("SPECTRUM|PLAY|RND|INKEY$|PI|FN|POINT|SCREEN$|ATTR|AT|TAB|VAL$|CODE|VAL|LEN|SIN|COS|TAN|ASN|ACS|ATN|LN|EXP|INT|SQR|SGN|ABS|PEEK|IN|USR|STR$|CHR$|NOT|BIN|OR|AND|<=|>=|<>|LINE|THEN|TO|STEP|DEF FN|CAT|FORMAT|MOVE|ERASE|OPEN #|CLOSE #|MERGE|VERIFY|BEEP|CIRCLE|INK|PAPER|FLASH|BRIGHT|INVERSE|OVER|OUT|LPRINT|LLIST|STOP|READ|DATA|RESTORE|NEW|BORDER|CONTINUE|DIM|REM|FOR|GO TO|GO SUB|INPUT|LOAD|LIST|LET|PAUSE|NEXT|POKE|PRINT|PLOT|RUN|SAVE|RANDOMIZE|IF|CLS|DRAW|CLEAR|RETURN|COPY").Split('|');
    public const int First = 0xA3;
    public static string Name(byte t) => Names[t - First];
    public static byte Code(string n) { int i = Array.IndexOf(Names, n); return i < 0 ? throw new ArgumentException(n) : (byte)(First + i); }
    /// <summary>Tokens that begin a statement.</summary>
    public static bool IsCommand(byte t) => t >= 0xCE || t is 0xA3 or 0xA4;

    /// <summary>Accepted spellings, longest first.</summary>
    public static readonly (string Text, byte Code)[] Spellings = Names.Select((n, i) => (n, (byte)(First + i)))
        .Concat(new (string, byte)[] { ("GOTO", 0xEC), ("GOSUB", 0xED), ("DEFFN", 0xCE), ("OPEN#", 0xD3), ("CLOSE#", 0xD4), ("RAND", 0xF9), ("CONT", 0xE8), ("INKEY $", 0xA6) })
        .OrderByDescending(x => x.Item1.Length).ToArray();
}

/// <summary>Maps Spectrum character codes to readable text and back.</summary>
public static class ZxCharset
{
    // Block mosaics $80-$8F as Unicode quadrants. Bit 0 = top right, 1 = top left, 2 = bottom right, 3 = bottom left.
    public const string Blocks = "\u00A0▝▘▀▗▐▚▜▖▞▌▛▄▟▙█";
    static readonly string[] CtrlNames = { "INK", "PAPER", "FLASH", "BRIGHT", "INVERSE", "OVER", "AT", "TAB" };
    public const string EscapeHelp = @"\a-\u = UDG, \:: \'. etc = block graphics, {INK 2} {PAPER 6} {BRIGHT 1} {FLASH 1} {INVERSE 1} {OVER 1} {AT 1,2} {TAB 5}, {0xNN} = any byte, \\ = backslash, © and £ direct";

    /// <summary>Renders one character code. Tokens are only produced by the detokenizer.</summary>
    public static string ToText(byte c, bool is128 = false)
    {
        if (c == 0x5E) return "^"; if (c == 0x60) return "£"; if (c == 0x7F) return "©"; if (c == '\\') return @"\\"; if (c == '{') return "{0x7B}"; if (c >= 32 && c < 127) return ((char)c).ToString(); if (c == 0x80) return @"\  "; if (c is > 0x80 and < 0x90) return Blocks[c - 0x80].ToString(); if (c >= 0x90 && c <= (is128 ? 0xA2 : 0xA4)) return @"\" + (char)('a' + c - 0x90); return $"{{0x{c.ToString("X2")}}}";
    }
    /// <summary>Reads one text element at i and appends its byte(s).</summary>
    public static void Encode(string s, ref int i, List<byte> o)
    {
        char c = s[i];
        if (c == '\\' && i + 1 < s.Length)
        {
            char n = s[i + 1]; if (n == '\\') { o.Add((byte)'\\'); i += 2; return; } char l = char.ToLowerInvariant(n); if (l is >= 'a' and <= 'u') { o.Add((byte)(0x90 + l - 'a')); i += 2; return; } if (n is '*') { o.Add(0x7F); i += 2; return; }
            if (i + 2 < s.Length && " '.:".Contains(n) && " '.:".Contains(s[i + 2])) { int L = " '.:".IndexOf(n), R = " '.:".IndexOf(s[i + 2]); int v = ((L & 1) != 0 ? 2 : 0) | ((L & 2) != 0 ? 8 : 0) | ((R & 1) != 0 ? 1 : 0) | ((R & 2) != 0 ? 4 : 0); o.Add((byte)(0x80 + v)); i += 3; return; } throw new FormatException($"Unknown escape '\\{n}'");
        }
        if (c == '{')
        {
            int e = s.IndexOf('}', i); if (e < 0) { o.Add((byte)'{'); i++; return; } var b = s[(i + 1)..e].Trim(); int save = i; i = e + 1;
            if (b.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) { foreach (var h in b[2..].Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)) { var hh = h.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? h[2..] : h; if (hh.Length % 2 != 0) throw new FormatException($"Bad hex in {{{b}}}"); for (int k = 0; k < hh.Length; k += 2) o.Add(System.Convert.ToByte(hh.Substring(k, 2), 16)); } return; }
            var w = b.Split(' ', 2); int id = Array.IndexOf(CtrlNames, w[0].ToUpperInvariant()); if (id >= 0 && w.Length == 2) { var a = w[1].Split(',').Select(x => int.TryParse(x.Trim(), out int q) && q is >= 0 and < 256 ? q : throw new FormatException($"Bad value in {{{b}}}")).ToArray(); o.Add((byte)(16 + id)); o.Add((byte)a[0]); if (id >= 6) o.Add((byte)(a.Length > 1 ? a[1] : 0)); return; }
            i = save + 1; o.Add((byte)'{'); return;
        }
        i++; if (c == '£') o.Add(0x60); else if (c == '©') o.Add(0x7F); else if (c is '↑') o.Add(0x5E); else if (Blocks.IndexOf(c) is var q2 && q2 >= 0) o.Add((byte)(0x80 + q2)); else if (c is '“' or '”') o.Add((byte)'"'); else if (c >= 32 && c < 127) o.Add((byte)c); else if (c == '\t') o.Add(32); else throw new FormatException($"Character '{c}' has no Spectrum equivalent");
    }
    /// <summary>Describes embedded colour controls, consuming their parameters.</summary>
    public static string? ControlText(ReadOnlySpan<byte> d, ref int i) { byte c = d[i]; if (c < 16 || c > 23) return null; int n = c >= 22 ? 2 : 1; if (i + n >= d.Length) return null; if (n == 1 && d[i + 1] > 9) return null; var s = $"{{{CtrlNames[c - 16]} {d[i + 1]}{(n == 2 ? "," + d[i + 2] : "")}}}"; i += n; return s; }
}

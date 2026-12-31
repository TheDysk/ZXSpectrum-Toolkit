using System.Globalization;
using System.Text;
namespace ZXSpec.Core.Basic;

/// <summary>One stored BASIC line: number and tokenised bytes, without the ENTER marker.</summary>
public sealed record BasicLine(int Number, byte[] Body);

/// <summary>Converts between ASCII listings and the ROM's tokenised format.</summary>
public static class BasicTokenizer
{
    public static byte[] Join(IEnumerable<BasicLine> lines) { var o = new List<byte>(); foreach (var l in lines) { o.Add((byte)(l.Number >> 8)); o.Add((byte)l.Number); int n = l.Body.Length + 1; o.Add((byte)n); o.Add((byte)(n >> 8)); o.AddRange(l.Body); o.Add(13); } return o.ToArray(); }
    /// <summary>Splits a stored program into lines. The ROM stops at a line number of 16384 or more; with hidden, such lines are read too.</summary>
    public static List<BasicLine> Split(ReadOnlySpan<byte> d, bool hidden = false) { var r = new List<BasicLine>(); int p = 0; while (p + 4 <= d.Length) { int no = d[p] << 8 | d[p + 1], n = d[p + 2] | d[p + 3] << 8; if (n == 0 || d[p] >= 0x40 && !(hidden && p + 4 + n <= d.Length && d[p + 3 + n] == 13)) break; int e = Math.Min(p + 4 + n, d.Length); int b = e - p - 4; if (b > 0 && d[e - 1] == 13) b--; r.Add(new BasicLine(no, d.Slice(p + 4, b).ToArray())); p = e; } return r; }

    /// <summary>Tokenises a whole numbered listing.</summary>
    public static byte[] Tokenize(string listing)
    {
        var ls = new List<BasicLine>(); int k = 0; foreach (var raw in listing.Replace("\r", "").Split('\n')) { k++; var t = raw.TrimStart(); if (t.Length == 0) continue; int i = 0; while (i < t.Length && char.IsDigit(t[i])) i++; if (i == 0) throw new FormatException($"Listing line {k} has no line number"); int no = int.Parse(t[..i]); if (no > 9999) throw new FormatException($"Line number {no} is too big"); try { ls.Add(new BasicLine(no, TokenizeLine(t[i..].TrimStart()))); } catch (FormatException e) { throw new FormatException($"Line {no}: {e.Message}"); } }
        return Join(ls.GroupBy(l => l.Number).Select(g => g.Last()).OrderBy(l => l.Number));
    }
    static bool Word(char c) => char.IsLetterOrDigit(c) || c == '_';

    /// <summary>Tokenises the text of one line (after the number).</summary>
    public static byte[] TokenizeLine(string s)
    {
        var o = new List<byte>(); int i = 0; bool bin = false; int defFn = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '"') { o.Add(34); i++; while (i < s.Length && s[i] != '"') ZxCharset.Encode(s, ref i, o); o.Add(34); if (i < s.Length) i++; continue; }
            if (Match(s, i) is { } m)
            {
                while (o.Count > 0 && o[^1] == 32) o.RemoveAt(o.Count - 1);
                o.Add(m.Code); i += m.Len; bin = m.Code == 0xC4; if (m.Code == 0xCE) defFn = 1; if (i < s.Length && s[i] == ' ') i++; if (m.Code == 0xEA) { while (i < s.Length) ZxCharset.Encode(s, ref i, o); break; } continue;
            }
            if (char.IsDigit(c) || c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1]))
            {
                int st = i; double v; if (bin) { while (i < s.Length && s[i] is '0' or '1') i++; v = 0; foreach (char ch in s[st..i]) v = v * 2 + ch - '0'; bin = false; }
                else { while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++; if (i < s.Length && s[i] is 'e' or 'E') { int j = i + 1; if (j < s.Length && s[j] is '+' or '-') j++; if (j < s.Length && char.IsDigit(s[j])) { while (j < s.Length && char.IsDigit(s[j])) j++; i = j; } } if (!SpectrumFloat.TryParse(s[st..i], out v)) throw new FormatException($"Bad number '{s[st..i]}'"); }
                foreach (char ch in s[st..i]) o.Add((byte)ch); if (i + 1 < s.Length && s[i] == '{' && s[i + 1] == '=') { int e = s.IndexOf('}', i); if (e < 0 || !double.TryParse(s.Substring(i + 2, e - i - 2), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) throw new FormatException("A hidden value is written {=number}"); i = e + 1; } o.Add(14); o.AddRange(SpectrumFloat.Encode(v)); continue;
            }
            if (bin && c != ' ') bin = false;
            if (char.IsLetter(c) || c == '_') { while (i < s.Length && Word(s[i])) o.Add((byte)s[i++]); if (i < s.Length && s[i] == '$') { o.Add(36); i++; } if (defFn == 2) { o.Add(14); o.AddRange(new byte[5]); } continue; }
            // DEF FN parameters each reserve a hidden 5-byte slot that the ROM fills in when the function is called.
            if (c == '(' && defFn == 1) defFn = 2; else if (c == ')' && defFn == 2) defFn = 0; ZxCharset.Encode(s, ref i, o);
        }
        while (o.Count > 0 && o[^1] == 32 && (o.Count < 2 || !o.Contains(0xEA))) o.RemoveAt(o.Count - 1); return o.ToArray();
    }
    /// <summary>Finds a keyword at i. Keywords must not be glued to other letters.</summary>
    public static (byte Code, int Len)? Match(string s, int i)
    {
        if (i > 0 && Word(s[i - 1]) && Word(s[i]) && !char.IsDigit(s[i - 1])) return null;
        foreach (var (t, code) in Tokens.Spellings) { if (i + t.Length > s.Length || string.Compare(s, i, t, 0, t.Length, StringComparison.OrdinalIgnoreCase) != 0) continue; int e = i + t.Length; if (Word(t[^1]) && e < s.Length && (char.IsLetter(s[e]) || s[e] is '_' or '$')) continue; return (code, t.Length); } return null;
    }
}

/// <summary>Options for turning tokenised BASIC back into text.</summary>
public sealed record DetokenizeOptions { public bool Is128 { get; init; } /// <summary>Report numbers whose hidden value differs from the visible digits (a common protection trick).</summary>
    public bool FlagHiddenValues { get; init; } = true; /// <summary>Keep the visible digits and write the hidden value after them as {=value}, which the tokenizer reads back.</summary>
    public bool ShowHiddenValues { get; init; } }
public static class BasicDetokenizer
{
    public static string Detokenize(ReadOnlySpan<byte> program, DetokenizeOptions? opt = null) { var sb = new StringBuilder(); foreach (var l in BasicTokenizer.Split(program)) sb.Append(l.Number).Append(' ').Append(Line(l.Body, opt)).Append('\n'); return sb.ToString(); }
    public static string Line(ReadOnlySpan<byte> b, DetokenizeOptions? opt = null)
    {
        opt ??= new(); var sb = new StringBuilder(); bool q = false, rem = false; int numStart = -1; int defFn = 0;
        for (int i = 0; i < b.Length; i++)
        {
            byte c = b[i];
            if (rem || q)
            {
                if (q && c == 34) { q = false; sb.Append('"'); continue; } if (c == 14 && !rem && i + 5 < b.Length) { i += 5; continue; }
                if (ZxCharset.ControlText(b, ref i) is { } t) { sb.Append(t); continue; } sb.Append(ZxCharset.ToText(c, opt.Is128)); continue;
            }
            if (c == 34) { q = true; sb.Append('"'); numStart = -1; continue; }
            if (c == 14 && i + 5 < b.Length)
            {
                if (opt.FlagHiddenValues && defFn == 0 && numStart >= 0) { var vis = sb.ToString(numStart, sb.Length - numStart).Trim(); double hv = SpectrumFloat.Decode(b.Slice(i + 1, 5)); double vv; bool ok = SpectrumFloat.TryParse(vis, out vv); if (sb.ToString().TrimEnd().EndsWith("BIN " + vis)) { vv = 0; foreach (char ch in vis) vv = vv * 2 + ch - '0'; ok = true; } if (ok && Math.Abs(hv - vv) > Math.Abs(vv) * 1e-6 + 1e-9) { if (opt.ShowHiddenValues) sb.Append("{=").Append(hv.ToString("R", CultureInfo.InvariantCulture)).Append('}'); else { sb.Length = numStart; sb.Append(hv.ToString("R", CultureInfo.InvariantCulture)); } } } i += 5; numStart = -1; continue;
            }
            if (c >= (opt.Is128 ? 0xA3 : 0xA5)) { Token(sb, c); numStart = -1; if (c == 0xEA) rem = true; if (c == 0xCE) defFn = 1; continue; }
            if (c is >= 48 and <= 57 or 46) { if (numStart < 0 && !(sb.Length > 0 && char.IsLetter(sb[^1]))) numStart = sb.Length; } else if (c != 32 && !(numStart >= 0 && (c is 69 or 101 or 43 or 45))) numStart = -1;
            if (c == ')') defFn = 0; if (ZxCharset.ControlText(b, ref i) is { } t2) { sb.Append(t2); continue; } sb.Append(ZxCharset.ToText(c, opt.Is128));
        }
        return sb.ToString().TrimEnd();
    }
    static void Token(StringBuilder sb, byte c)
    {
        string n = Tokens.Name(c); if (sb.Length > 0 && sb[^1] == ':') sb.Append(' '); bool sym = c is >= 0xC7 and <= 0xC9; if (sb.Length > 0 && sb[^1] != ' ' && !(sym) && (char.IsLetterOrDigit(sb[^1]) || sb[^1] is '"' or ')' or '$' || c >= 0xCA && c <= 0xCD || c is 0xC5 or 0xC6)) sb.Append(' '); sb.Append(n); if (!sym && c is not (0xA5 or 0xA6 or 0xA7) || c is 0xC5 or 0xC6) sb.Append(' ');
    }
}

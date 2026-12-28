namespace ZXSpec.Core.Basic;

public enum SpanKind { Plain, Keyword, Number, String, Comment, Label, Directive, Escape, Register, Operator }
public readonly record struct TextSpan(int Start, int Length, SpanKind Kind);
/// <summary>Splits source lines into coloured spans for the editors.</summary>
public static class SyntaxHighlighter
{
    static readonly HashSet<string> Extra = new(StringComparer.OrdinalIgnoreCase) { "SPRITE", "MAP", "FLIP", "BANK" };
    static readonly HashSet<string> Regs = new(StringComparer.OrdinalIgnoreCase) { "A", "B", "C", "D", "E", "H", "L", "AF", "BC", "DE", "HL", "IX", "IY", "SP", "I", "R", "NZ", "Z", "NC", "PO", "PE", "P", "M", "IXH", "IXL", "IYH", "IYL" };
    public static List<TextSpan> Basic(string s, bool inAsm = false)
    {
        if (inAsm) return Asm(s); var r = new List<TextSpan>(); int i = 0; while (i < s.Length && char.IsWhiteSpace(s[i])) i++; if (i >= s.Length) return r;
        if (s[i] == '#') { int e = i + 1; while (e < s.Length && char.IsLetter(s[e])) e++; r.Add(new(i, e - i, e - i > 1 ? SpanKind.Directive : SpanKind.Comment)); if (e - i == 1) r.Add(new(e, s.Length - e, SpanKind.Comment)); return r; } if (s[i] == '\'' || string.CompareOrdinal(s, i, "//", 0, 2) == 0) { r.Add(new(i, s.Length - i, SpanKind.Comment)); return r; }
        int d = i; while (d < s.Length && char.IsDigit(s[d])) d++; if (d > i) { r.Add(new(i, d - i, SpanKind.Label)); i = d; } var t = s[i..].Trim(); if (t.Equals("ASM", StringComparison.OrdinalIgnoreCase) || t.Equals("END ASM", StringComparison.OrdinalIgnoreCase)) { r.Add(new(i, s.Length - i, SpanKind.Directive)); return r; }
        while (i < s.Length)
        {
            char c = s[i]; if (c == '"') { int st = i++; while (i < s.Length && s[i] != '"') { if (s[i] is '\\' or '{') { if (i > st) r.Add(new(st, i - st, SpanKind.String)); int e = s[i] == '{' ? s.IndexOf('}', i) + 1 : Math.Min(s.Length, i + 2); if (e <= i) e = i + 1; r.Add(new(i, e - i, SpanKind.Escape)); i = st = e; } else i++; } if (i < s.Length) i++; if (i > st) r.Add(new(st, Math.Min(i, s.Length) - st, SpanKind.String)); continue; }
            if (c == '@') { int e = i + 1; while (e < s.Length && (char.IsLetterOrDigit(s[e]) || s[e] == '_')) e++; r.Add(new(i, e - i, SpanKind.Label)); i = e; continue; }
            if (BasicTokenizer.Match(s, i) is { } m) { r.Add(new(i, m.Len, SpanKind.Keyword)); i += m.Len; if (m.Code == 0xEA) { r.Add(new(i, s.Length - i, SpanKind.Comment)); return r; } continue; }
            if (char.IsDigit(c) || c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])) { int e = i; while (e < s.Length && (char.IsDigit(s[e]) || s[e] == '.')) e++; r.Add(new(i, e - i, SpanKind.Number)); i = e; continue; } if (char.IsLetter(c) || c == '_') { int e = i; while (e < s.Length && (char.IsLetterOrDigit(s[e]) || s[e] is '_' or '$' or '%')) e++; if (Extra.Contains(s[i..e])) r.Add(new(i, e - i, SpanKind.Keyword)); i = e; continue; } i++;
        }
        return r;
    }
    public static List<TextSpan> Asm(string s)
    {
        var r = new List<TextSpan>(); int i = 0; bool op = false; if (s.Length > 0 && !char.IsWhiteSpace(s[0]) && s[0] != ';') { int e = 0; while (e < s.Length && s[e] is not (':' or ' ' or ';')) e++; r.Add(new(0, e, SpanKind.Label)); i = e; }
        while (i < s.Length) { char c = s[i]; if (c == ';') { r.Add(new(i, s.Length - i, SpanKind.Comment)); break; } if (c is '"' or '\'') { int e = s.IndexOf(c, i + 1); if (e < 0 || c == '\'' && e - i != 2) { i++; continue; } r.Add(new(i, e + 1 - i, SpanKind.String)); i = e + 1; continue; } if (c is '$' or '%' or '#' || char.IsDigit(c)) { int e = i + 1; while (e < s.Length && Uri.IsHexDigit(s[e])) e++; r.Add(new(i, e - i, SpanKind.Number)); i = e; continue; } if (char.IsLetter(c) || c is '_' or '.') { int e = i; while (e < s.Length && (char.IsLetterOrDigit(s[e]) || s[e] is '_' or '.' or '\'')) e++; var w = s[i..e]; if (e < s.Length && s[e] == ':') r.Add(new(i, e - i, SpanKind.Label)); else if (!op) { op = true; r.Add(new(i, e - i, SpanKind.Keyword)); } else if (Regs.Contains(w.TrimEnd('\''))) r.Add(new(i, e - i, SpanKind.Register)); i = e; continue; } i++; } return r;
    }
}

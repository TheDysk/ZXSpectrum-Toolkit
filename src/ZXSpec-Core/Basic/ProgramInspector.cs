using System.Globalization;
using System.Text;
using ZXSpec.Core.Machine;
namespace ZXSpec.Core.Basic;

/// <summary>A variable saved with a program, or found in a snapshot.</summary>
public sealed record SavedVariable(string Name, string Kind, string Value, int Offset, int Size);
public sealed record EditResult(byte[]? Program, List<ListingProblem> Problems) { public bool Success => Program != null; }

/// <summary>Reads and changes a BASIC program as stored on tape or in memory.</summary>
public static class ProgramInspector
{
    static readonly DetokenizeOptions Hidden = new() { ShowHiddenValues = true };
    /// <summary>Listing with the numbers a program hides: "10 GO TO 20{=9000}" shows 20 and goes to 9000.</summary>
    public static string Listing(byte[] program, bool showHidden = true) => BasicDetokenizer.Detokenize(program, showHidden ? Hidden : new() { FlagHiddenValues = false });
    /// <summary>How many numbers have a hidden value that differs from what is shown.</summary>
    public static int HiddenCount(byte[] program) => BasicTokenizer.Split(program).Sum(l => { int rem = Array.IndexOf(l.Body, (byte)0xEA); return System.Text.RegularExpressions.Regex.Matches(BasicDetokenizer.Line(rem < 0 ? l.Body : l.Body[..rem], Hidden), @"\{=[-+0-9.eE]+\}").Count; });

    /// <summary>
    /// Turns an edited listing back into a program. Lines that were not changed keep their exact bytes, so machine code in REM lines
    /// and colour codes survive. showsHidden says which kind of listing was edited.
    /// </summary>
    public static EditResult Edit(string text, byte[] original, bool showsHidden = true)
    {
        var problems = new List<ListingProblem>(); var old = BasicTokenizer.Split(original).GroupBy(l => l.Number).ToDictionary(g => g.Key, g => g.ToList()); var lines = new List<BasicLine>(); int k = 0, last = -1;
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            k++; var t = raw.TrimStart(); if (t.Trim().Length == 0) continue; int i = 0; while (i < t.Length && char.IsDigit(t[i])) i++; if (i == 0) { problems.Add(new(true, k, "Every line needs a line number")); continue; } if (!int.TryParse(t[..i], out int no) || no > 9999) { problems.Add(new(true, k, "Line numbers go up to 9999")); continue; }
            if (no == last) problems.Add(new(false, k, $"Line {no} appears twice")); else if (no < last) problems.Add(new(false, k, $"Line {no} comes after line {last}")); last = no; var body = t[i..]; if (body.StartsWith(" ")) body = body[1..]; if (old.TryGetValue(no, out var o) && o.FirstOrDefault(l => BasicDetokenizer.Line(l.Body, showsHidden ? Hidden : new() { FlagHiddenValues = false }) == body.TrimEnd()) is { } same) { lines.Add(same); continue; }
            try { lines.Add(new(no, BasicTokenizer.TokenizeLine(body.TrimEnd()))); } catch (FormatException e) { problems.Add(new(true, k, e.Message)); }
        }
        return new(problems.Any(p => p.IsError) ? null : BasicTokenizer.Join(lines), problems);
    }

    /// <summary>Puts bytes into a REM line, making the line if needed. Returns the program and the address where the bytes will be.</summary>
    public static (byte[] Program, int Address) PutInRem(byte[] program, int line, byte[] data, int programAddress = 23755)
    {
        if (line is < 0 or > 9999) throw new ArgumentException("Line numbers go from 0 to 9999."); if (data.Length == 0) throw new ArgumentException("There is nothing to put in the REM line."); if (data.Length > 40000) throw new ArgumentException("That is too big for a REM line.");
        var l = BasicTokenizer.Split(program); var body = new[] { (byte)0xEA }.Concat(data).ToArray(); int i = l.FindIndex(x => x.Number == line); if (i >= 0) { if (l[i].Body.Length > 0 && l[i].Body.SkipWhile(b => b == 32).FirstOrDefault() != 0xEA) throw new ArgumentException($"Line {line} is not a REM line. Choose another number."); l[i] = new(line, body); } else { i = l.FindIndex(x => x.Number > line); if (i < 0) i = l.Count; l.Insert(i, new(line, body)); }
        return (BasicTokenizer.Join(l), programAddress + BasicTokenizer.Join(l.Take(i)).Length + 5);
    }
    /// <summary>Adds a REM line with room for machine code, filled with a character (0 to 255).</summary>
    public static (byte[] Program, int Address) AddRem(byte[] program, int line, int size, byte fill = 32) { if (BasicTokenizer.Split(program).Any(l => l.Number == line)) throw new ArgumentException($"There is already a line {line}."); return PutInRem(program, line, Enumerable.Repeat(fill, size).ToArray()); }

    /// <summary>Decodes a variables area: numbers, strings, arrays and FOR variables.</summary>
    public static List<SavedVariable> Variables(ReadOnlySpan<byte> d)
    {
        var r = new List<SavedVariable>(); int p = 0;
        while (p < d.Length && d[p] != 0x80)
        {
            int s = p; byte b = d[p]; char c = (char)((b & 0x1F) + 96); int kind = b >> 5; string N(int at) => SpectrumFloat.Decode(new[] { D(d, at), D(d, at + 1), D(d, at + 2), D(d, at + 3), D(d, at + 4) }).ToString("R", CultureInfo.InvariantCulture); int W(int at) => D(d, at) | D(d, at + 1) << 8;
            switch (kind)
            {
                case 3: r.Add(new(c.ToString(), "Number", N(p + 1), s, 6)); p += 6; break;
                case 5: { var n = new StringBuilder(c.ToString()); p++; while (p < d.Length && (d[p] & 0x80) == 0) n.Append((char)d[p++]); if (p >= d.Length) return r; n.Append((char)(d[p++] & 0x7F)); r.Add(new(n.ToString(), "Number", N(p), s, p + 5 - s)); p += 5; break; }
                case 7: r.Add(new(c.ToString(), "FOR variable", $"{N(p + 1)}, to {N(p + 6)} step {N(p + 11)}, loops to line {W(p + 16)} statement {D(d, p + 18)}", s, 19)); p += 19; break;
                case 2: { int n = W(p + 1); r.Add(new(c + "$", "String", $"\"{Show(d, p + 3, n)}\"", s, 3 + n)); p += 3 + n; break; }
                case 4: case 6:
                    {
                        int n = W(p + 1), dims = D(d, p + 3), q = p + 4, total = 1; var size = new List<int>(); for (int i = 0; i < dims; i++) { size.Add(W(q)); total *= Math.Max(1, W(q)); q += 2; } string dim = $"({string.Join(",", size)})"; var v = new StringBuilder(); if (kind == 4) { for (int i = 0; i < Math.Min(total, 8) && q + i * 5 + 5 <= d.Length; i++) v.Append(i > 0 ? ", " : "").Append(N(q + i * 5)); if (total > 8) v.Append(", ..."); } else { int len = size.Count > 0 ? size[^1] : 0; for (int i = 0; i < Math.Min(8, len == 0 ? 0 : total / len); i++) v.Append(i > 0 ? ", " : "").Append($"\"{Show(d, q + i * len, len).TrimEnd()}\""); if (len > 0 && total / len > 8) v.Append(", ..."); }
                        r.Add(new(c + (kind == 6 ? "$" : "") + dim, kind == 4 ? "Number array" : "String array", v.ToString(), s, 3 + n)); p += 3 + n; break;
                    }
                default: return r;
            }
        }
        return r;
    }
    static byte D(ReadOnlySpan<byte> d, int i) => i >= 0 && i < d.Length ? d[i] : (byte)0;
    static string Show(ReadOnlySpan<byte> d, int at, int n) { var s = new StringBuilder(); for (int i = 0; i < Math.Min(n, 60); i++) { byte b = D(d, at + i); s.Append(b is >= 32 and < 127 ? (char)b : '?'); } return n > 60 ? s + "..." : s.ToString(); }

    /// <summary>The BASIC program and variables inside a snapshot, or null when its pointers do not make sense.</summary>
    public static (byte[] Program, byte[] Variables, int Address)? FromMemory(SpectrumMachineState s) { int p = s.ReadWord(23635), v = s.ReadWord(23627), e = s.ReadWord(23641); if (p < 0x5CB6 || v < p || e < v || e > 0xFF58 || v - p > 0xA000) return null; var prog = s.ReadRange(p, v - p); if (prog.Length > 0 && BasicTokenizer.Join(BasicTokenizer.Split(prog)).Length != prog.Length) return null; return (prog, s.ReadRange(v, Math.Max(0, e - v)), p); }
}

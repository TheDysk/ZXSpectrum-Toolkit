using System.Text;
using System.Text.RegularExpressions;
namespace ZXSpec.Core.Basic;

/// <summary>A listing after a tool has changed it, with anything the user should check.</summary>
public sealed record ListingResult(string Text, List<ListingProblem> Problems) { public bool Success => !Problems.Any(p => p.IsError); }
public sealed record ListingProblem(bool IsError, int SourceLine, string Message);

/// <summary>
/// Editor tools for text listings: numbers lines that have no number, turns @labels into line numbers and renumbers.
/// Comments, # directives, graphics blocks and ASM blocks are left as they are.
/// </summary>
public static class ListingTools
{
    /// <summary>One line of the source. Only lines of BASIC have IsCode set.</summary>
    public sealed class Line { public int Src; public string Raw = ""; public bool IsCode; public int? Number; public string? Label; public string Body = ""; public int NewNumber; public bool IsAsm; }

    static readonly string[] BlockDirectives = { "#SPRITE", "#UDG", "#MAP" };
    /// <summary>Splits a listing into BASIC lines and everything else.</summary>
    public static List<Line> Split(string text)
    {
        var src = text.Replace("\r", "").Split('\n'); var r = new List<Line>(); bool block = false, asm = false;
        for (int i = 0; i < src.Length; i++)
        {
            var ln = new Line { Src = i + 1, Raw = src[i] }; r.Add(ln); var s = src[i].Trim();
            if (block) { if (s.Equals("#END", StringComparison.OrdinalIgnoreCase)) block = false; continue; }
            if (asm) { ln.IsAsm = true; if (Regex.IsMatch(s, @"^\d*\s*END ASM$", RegexOptions.IgnoreCase)) asm = false; continue; }
            if (s.Length == 0 || s[0] == '\'' || s.StartsWith("//")) continue;
            if (s[0] == '#') { block = BlockDirectives.Any(b => s.StartsWith(b, StringComparison.OrdinalIgnoreCase)) && !s.Contains('"') || Regex.IsMatch(s, @"^#BLOCK\s+[^,]+,[^,]+$", RegexOptions.IgnoreCase); continue; }
            var m = Regex.Match(s, @"^(\d*)\s*(?:@([A-Za-z0-9_]+)\s*:?\s*)?(.*)$"); ln.IsCode = true; if (m.Groups[1].Length > 0) ln.Number = m.Groups[1].Length > 5 ? 99999 : int.Parse(m.Groups[1].Value); if (m.Groups[2].Success) ln.Label = m.Groups[2].Value.ToLowerInvariant(); ln.Body = m.Groups[3].Value;
            if (ln.Body.Equals("ASM", StringComparison.OrdinalIgnoreCase)) { asm = true; ln.IsAsm = true; }
        }
        return r;
    }

    /// <summary>A REM line with a number that cannot be typed, used to hide machine code.</summary>
    static bool Hidden(Line l) => l.Number > 9999 && l.Body.StartsWith("REM", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gives every line a number and replaces @labels with the numbers. Lines that already have a number keep it.</summary>
    public static ListingResult ToLineNumbers(string text) { var p = new List<ListingProblem>(); var l = Number(text, p); return new(p.Any(x => x.IsError) ? text : Join(l), p); }
    internal static List<Line> Number(string text, List<ListingProblem> problems)
    {
        var all = Split(text); var code = all.Where(l => l.IsCode).ToList(); void Bad(Line l, string m) => problems.Add(new(true, l.Src, m));
        // A label alone on a line names the line after it, so it needs no number of its own.
        var owner = new Dictionary<string, Line>(); var waiting = new List<(string, Line)>(); var labels = new Dictionary<string, Line>();
        foreach (var l in code.ToList())
        {
            if (l.Label != null) { if (labels.TryGetValue(l.Label, out var first)) Bad(l, $"Label @{l.Label} is used twice (first on source line {first.Src})"); else labels[l.Label] = l; }
            if (l.Label != null && l.Body.Length == 0 && l.Number == null) { waiting.Add((l.Label, l)); continue; }
            foreach (var (n, _) in waiting) owner[n] = l; waiting.Clear(); if (l.Label != null) owner[l.Label] = l;
        }
        if (waiting.Count > 0) { var end = waiting[0].Item2; end.Body = "REM end"; foreach (var (n, _) in waiting) owner[n] = end; foreach (var (n, w) in waiting) labels[n] = w; }
        var lines = code.Where(l => !(l.Label != null && l.Body.Length == 0 && l.Number == null)).ToList();
        // Explicit numbers are fixed points. Lines between two of them go up in tens, or evenly when tens do not fit.
        bool stored = all.Any(l => l.Raw.Trim().Equals("#STORED_ORDER", StringComparison.OrdinalIgnoreCase)); int prev = 0; for (int i = 0; i < lines.Count;)
        {
            if (lines[i].Number is int n) { if (n > 65535 || n > 9999 && !Hidden(lines[i])) Bad(lines[i], "Line numbers go up to 9999, apart from hidden REM lines"); else if (n <= prev && i > 0 && !stored) Bad(lines[i], $"Line {n} is out of order"); lines[i].NewNumber = prev = n; i++; continue; }
            int e = i; while (e < lines.Count && lines[e].Number == null) e++; int count = e - i, limit = e < lines.Count ? lines[e].Number!.Value : 10000, step = 10; if (prev + count * 10 >= limit) step = (limit - prev) / (count + 1);
            if (step < 1) { Bad(lines[i], $"There is no room to number {count} line(s) between {prev} and {limit}"); step = 1; } for (; i < e; i++) lines[i].NewNumber = prev += step;
        }
        foreach (var l in lines)
        {
            if (l.IsAsm) continue; l.Body = Scan(l.Body, (b, i) =>
            {
                if (b[i] != '@') return null; int e = i + 1; while (e < b.Length && (char.IsLetterOrDigit(b[e]) || b[e] == '_')) e++; var n = b.Substring(i + 1, e - i - 1).ToLowerInvariant(); if (owner.TryGetValue(n, out var t)) return (t.NewNumber.ToString(), e - i);
                if (Regex.IsMatch(b.Substring(0, i), @"(GO ?TO|GO ?SUB|RESTORE|RUN|LIST)\s*$", RegexOptions.IgnoreCase)) Bad(l, $"Label @{n} is not defined"); return null;
            });
        }
        foreach (var l in code.Except(lines)) l.IsCode = false; foreach (var l in code.Except(lines)) l.Raw = "\0"; foreach (var l in lines) { l.Number = l.NewNumber; l.Label = null; } return all;
    }

    /// <summary>Renumbers the whole listing and changes GO TO, GO SUB, RUN, RESTORE, LIST and LINE to match.</summary>
    public static ListingResult Renumber(string text, int first = 10, int step = 10)
    {
        if (first is < 1 or > 9999 || step is < 1 or > 9999) throw new ArgumentException("The first line and the step must be from 1 to 9999."); var p = new List<ListingProblem>(); var all = Number(text, p); if (p.Any(x => x.IsError)) return new(text, p);
        var code = all.Where(l => l.IsCode && !Hidden(l)).ToList(); if (first + (code.Count - 1L) * step > 9999) throw new ArgumentException($"{code.Count} lines do not fit below 9999 with a step of {step}. Use a smaller step."); var map = new SortedDictionary<int, int>(); for (int i = 0; i < code.Count; i++) map[code[i].Number!.Value] = first + i * step; int end = Math.Min(9999, first + code.Count * step);
        foreach (var l in code)
        {
            int at = l.Number!.Value; if (!l.IsAsm) l.Body = Scan(l.Body, (b, i) =>
            {
                var m = Regex.Match(b.Substring(i), @"^(GO ?TO|GO ?SUB|RUN|RESTORE|L?LIST|LINE)(\s*)", RegexOptions.IgnoreCase); if (!m.Success || i > 0 && char.IsLetterOrDigit(b[i - 1])) return null; int e = i + m.Length, s = e; while (e < b.Length && char.IsDigit(b[e])) e++; var rest = b.Substring(e).TrimStart(); bool alone = rest.Length == 0 || rest[0] == ':';
                if (e > s && alone) { int n = int.Parse(b.Substring(s, Math.Min(5, e - s))); int to = map.TryGetValue(n, out int q) ? q : map.Where(k => k.Key >= n).Select(k => k.Value).DefaultIfEmpty(end).First(); return (b.Substring(i, s - i) + to, e - i); }
                if (!m.Groups[1].Value.Equals("LINE", StringComparison.OrdinalIgnoreCase) && b.Substring(s).TrimStart() is { Length: > 0 } t && t[0] != ':') p.Add(new(false, l.Src, $"Line {map[at]}: {m.Groups[1].Value.ToUpperInvariant()} has a calculated line number, so check it")); return (m.Value, m.Length);
            });
        }
        foreach (var l in code) l.Number = map[l.Number!.Value]; return new(Join(all), p);
    }
    static string Join(List<Line> all) => string.Join("\n", all.Where(l => l.Raw != "\0").Select(l => l.IsCode ? $"{l.Number} {l.Body}".TrimEnd() : l.Raw));

    /// <summary>Walks the parts of a line outside strings and REM text, letting a rule replace what it recognises.</summary>
    internal static string Scan(string b, Func<string, int, (string Text, int Length)?> rule)
    {
        var o = new StringBuilder(); bool q = false; for (int i = 0; i < b.Length;)
        {
            if (b[i] == '"') { q = !q; o.Append(b[i++]); continue; } if (q) { o.Append(b[i++]); continue; }
            if (BasicTokenizer.Match(b, i) is { Code: 0xEA }) { o.Append(b, i, b.Length - i); break; }
            if (rule(b, i) is { } r) { o.Append(r.Text); i += r.Length; } else o.Append(b[i++]);
        }
        return o.ToString();
    }
}

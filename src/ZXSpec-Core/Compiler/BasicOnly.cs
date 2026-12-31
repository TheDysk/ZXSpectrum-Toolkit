using System.Text.RegularExpressions;
using ZXSpec.Core.Basic;
using ZXSpec.Core.Formats;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Compiler;

/// <summary>
/// Puts a listing into a tape, disk or snapshot as ordinary Spectrum BASIC, not compiled. Labels and missing line numbers are
/// filled in, every line is checked, and small things the compiler allows but a Spectrum does not are put right.
/// </summary>
public static class BasicOnly
{
    public const string Directive = "#BASIC_ONLY";
    public static bool IsRequested(string source) => source.Split('\n').Any(l => l.Trim().Equals(Directive, StringComparison.OrdinalIgnoreCase));
    // Directives that mean something here, or nothing worth a warning.
    static readonly string[] Quiet = { "#MODEL", "#ORG", "#SCREEN", "#BASIC_ONLY", "#INT", "#BYTE", "#FLOAT", "#BREAK", "#END", "#ADDRESS", "#STORED_ORDER", "#BLOCK", "#RESERVE" };

    /// <summary>The files that #BLOCK and #BLOCKS put after the program.</summary>
    public static List<MediaFile> Blocks(string source, Func<string, byte[]>? files, List<Diagnostic> diag)
    {
        var o = new List<string>(); bool body = false; foreach (var raw in source.Replace("\r", "").Split('\n')) { var t = raw.Trim(); if (body) { o.Add(t); body = !t.Equals("#END", StringComparison.OrdinalIgnoreCase); continue; } bool b = t.StartsWith("#BLOCK", StringComparison.OrdinalIgnoreCase); o.Add(b ? t : ""); body = b && Regex.IsMatch(t, @"^#BLOCK\s+[^,]+,[^,]+$", RegexOptions.IgnoreCase); }
        var p = new BasicParser(files).Parse(string.Join("\n", o)); diag.AddRange(p.Diagnostics); return p.Blocks;
    }

    /// <summary>Checks and tokenises a listing. Returns null, with errors in the list, when it cannot be used.</summary>
    public static MediaFile? Build(string source, string name, bool autoRun, HardwareProfile hw, List<Diagnostic> diag)
    {
        var problems = new List<ListingProblem>(); var all = ListingTools.Number(source, problems); foreach (var p in problems) diag.Add(new(p.IsError, p.SourceLine, -1, p.Message)); if (problems.Any(p => p.IsError)) return null;
        foreach (var l in all.Where(l => !l.IsCode)) { var t = l.Raw.Trim(); if (t.StartsWith("#") && t.Length > 1 && char.IsLetter(t[1]) && !Quiet.Any(q => t.StartsWith(q, StringComparison.OrdinalIgnoreCase))) diag.Add(new(false, l.Src, -1, $"{t.Split(' ')[0].ToUpperInvariant()} is only for compiled programs, so it is left out")); }
        var lines = new List<BasicLine>(); int first = -1;
        foreach (var l in all.Where(l => l.IsCode))
        {
            int no = l.Number!.Value; void Err(string m) => diag.Add(new(true, l.Src, no, m)); void Warn(string m) => diag.Add(new(false, l.Src, no, m)); if (l.IsAsm) { Err("Assembly needs a compiled program"); continue; } if (first < 0) first = no;
            var body = ListingTools.Scan(l.Body, (b, i) => b[i] == '$' && (i == 0 || !char.IsLetterOrDigit(b[i - 1])) && Regex.Match(b.Substring(i + 1), "^[0-9A-Fa-f]{1,4}(?![0-9A-Za-z])") is { Success: true } m && !BasicBefore(b, i) ? (Convert.ToInt32(m.Value, 16).ToString(), m.Length + 1) : null);
            var fixedUp = FixUp(body, Warn); var parsed = new BasicParser().Parse($"{no} {Regex.Replace(fixedUp, @"\{=[^}]*\}", "")}"); var bad = parsed.Diagnostics.Where(d => d.IsError).ToList(); if (bad.Count > 0)
            {
                // Microdrive and disk commands have forms that the compiler does not know, but a Spectrum with the hardware does.
                if (!Regex.IsMatch(Regex.Replace(fixedUp, "\"[^\"]*\"", "\"\""), @"\b(FORMAT|CAT|ERASE|MOVE|OPEN\s*#|CLOSE\s*#)|\b(LOAD|SAVE|VERIFY|MERGE)\s*\*", RegexOptions.IgnoreCase)) { Err(bad[0].Message); continue; }
                Warn("Not checked, because it has a disk or Microdrive command"); try { lines.Add(new(no, BasicTokenizer.TokenizeLine(fixedUp))); } catch (FormatException e) { Err(e.Message); } continue;
            }
            Check(parsed, hw, Err); try { lines.Add(new(no, BasicTokenizer.TokenizeLine(fixedUp))); } catch (FormatException e) { Err(e.Message); }
        }
        if (diag.Any(d => d.IsError)) return null; if (lines.Count == 0) { diag.Add(new(true, 0, -1, "There is no program here")); return null; }
        var prog = BasicTokenizer.Join(lines); int room = (hw.RamKb == 16 ? 0x7FFF : 0xFFFF) - 168 - 23755 - 400; if (prog.Length > room) { diag.Add(new(true, 0, -1, $"The program is {prog.Length:N0} bytes, but {hw.DisplayName} has room for about {room:N0}")); return null; } if (prog.Length > room * 9 / 10) diag.Add(new(false, 0, -1, $"Only about {room - prog.Length:N0} bytes are left for variables"));
        return MediaFile.Basic(name.Length > 10 ? name[..10] : name, prog, autoRun ? first : -1);
    }
    static bool BasicBefore(string b, int i) => i > 0 && b[i - 1] == '$';

    /// <summary>Adds the LET and GO TO that the compiler lets you leave out.</summary>
    static string FixUp(string body, Action<string> warn)
    {
        var o = new System.Text.StringBuilder(); bool start = true, q = false;
        for (int i = 0; i < body.Length;)
        {
            char c = body[i]; if (c == '"') q = !q; if (q || c == '"') { o.Append(c); i++; start = false; continue; } if (c == ' ') { o.Append(c); i++; continue; } if (c == ':') { o.Append(c); i++; start = true; continue; }
            if (BasicTokenizer.Match(body, i) is { } m) { if (m.Code == 0xEA) { o.Append(body, i, body.Length - i); break; } o.Append(body, i, m.Len); i += m.Len; start = m.Code == Tokens.Code("THEN"); if (start) { int k = i; while (k < body.Length && body[k] == ' ') k++; if (k < body.Length && char.IsDigit(body[k])) { o.Append(" GO TO "); i = k; start = false; warn("GO TO was added after THEN"); } } continue; }
            if (start && char.IsLetter(c) && !Regex.IsMatch(body.Substring(i), @"^(SPRITE|MAP|FLIP|BANK)\b(?!\s*=)", RegexOptions.IgnoreCase)) { o.Append("LET "); warn("LET was added"); } start = false; if (char.IsLetter(c)) { while (i < body.Length && (char.IsLetterOrDigit(body[i]) || body[i] is '_' or '$' or '%')) o.Append(body[i++]); continue; } o.Append(c); i++;
        }
        return o.ToString();
    }
    /// <summary>Rules of the Spectrum's own BASIC that the compiler relaxes.</summary>
    static void Check(ParsedProgram p, HardwareProfile hw, Action<string> err)
    {
        var said = new HashSet<string>(); void Once(string m) { if (said.Add(m)) err(m); } bool One(string n) => n.TrimEnd('$').Length == 1;
        void Name(string n) { if (n.EndsWith('%')) Once($"{n}: names ending in % only work in compiled programs"); else if (n.Contains('_')) Once($"{n}: a Spectrum does not allow _ in names"); else if (n.EndsWith('$') && !One(n)) Once($"{n}: a Spectrum only allows one letter in the name of a string"); }
        foreach (var s in p.Lines.SelectMany(l => l.Stmts))
        {
            switch (s)
            {
                case AssetStmt a: Once($"{a.Kind} needs a compiled program"); break; case SimpleStmt { Name: "FLIP" or "BANK" } x: Once($"{x.Name} needs a compiled program"); break; case SimpleStmt { Name: "PLAY" or "SPECTRUM" } x when !hw.HasPort7FFD: Once($"{x.Name} needs a 128K model"); break;
                case ForStmt f when !One(f.Var): Once($"{f.Var}: a Spectrum only allows one letter in the name of a FOR variable"); break; case DimStmt d when !One(d.Name): Once($"{d.Name}: a Spectrum only allows one letter in the name of an array"); break; case LetStmt { Target: IndexExpr x } when !One(x.Name): Once($"{x.Name}: a Spectrum only allows one letter in the name of an array"); break; case DefFnStmt d when !One(d.Name): Once($"FN {d.Name}: a Spectrum only allows one letter in the name of a function"); break;
            }
            foreach (var e in TypeInference.Exprs(s)) TypeInference.Walk(e, x => { if (x is VarExpr v) Name(v.Name); else if (x is AddressExpr a) Once($"@{a.Name} needs a compiled program"); else if (x is IndexExpr i && !One(i.Name)) Once($"{i.Name}: a Spectrum only allows one letter in the name of an array"); });
        }
    }

    /// <summary>A snapshot that starts running the program, using the ROM's own line runner.</summary>
    public static SpectrumMachineState Snapshot(MediaFile f, HardwareProfile hw, byte[]? screen = null)
    {
        var m = new SpectrumMachineState(hw); SystemVariables.Initialise(m, hw.UdgBase - 1, f.Data); if (screen != null) m.WriteRange(0x4000, screen); int line = f.AutoStart >= 0 ? f.AutoStart : 0; m.WriteWord(23618, line); m.Write(23620, 0); m.Regs.HL = (ushort)line; m.Regs.PC = 0x1B9E;
        // Copy the letters for user defined graphics from the ROM first: the file itself must not contain ROM data.
        var stub = Cpu.Z80Assembler.Assemble($" ORG $5B00\n PUSH HL\n LD HL,$3E08\n LD DE,{hw.UdgBase}\n LD BC,168\n LDIR\n LD A,2\n CALL $1601\n POP HL\n JP $1B9E").Flatten().Data; m.WriteRange(0x5B00, stub); m.Regs.PC = 0x5B00; if (f.AutoStart < 0) { m.Regs.PC = 0x1303; } return m;
    }
}

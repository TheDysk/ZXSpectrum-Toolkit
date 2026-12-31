using ZXSpec.Core.Basic;
using ZXSpec.Core.Cpu;
using ZXSpec.Core.Formats;
namespace ZXSpec.Core.Compiler;

/// <summary>A REM line and the address its text has when the BASIC program is in memory. Leading ones start the program with no other line between.</summary>
public sealed record RemLine(int Line, int Address, byte[] Bytes, bool Leading, int Src)
{
    /// <summary>Bytes that cannot be typed as ordinary text, so probably machine code or graphics.</summary>
    public bool IsBinary => Bytes.Any(b => b < 32 || b >= 127); public int End => Address + Bytes.Length; public bool Holds(int a) => a >= Address && a < End;
    /// <summary>Address of the line itself: number, length and REM come before the text.</summary>
    public int LineStart => Address - 5;
    public byte[] ToLine() => BasicTokenizer.Join(new[] { new BasicLine(Line, Bytes.Prepend(Tokens.Code("REM")).ToArray()) });
}

/// <summary>Memory the compiled program must keep away from.</summary>
public sealed record Obstacle(int Start, int End, string What, bool IsClear = false);

/// <summary>
/// Finds the machine code that a BASIC program brings with it, and how the program reaches it: REM lines, memory above CLEAR, CODE
/// blocks and the usual look-ups of PROG and VARS. docs/MACHINE-CODE.md describes the rules for users.
/// </summary>
public sealed class EmbeddedCode
{
    public const int Prog = 23755, FirstRem = 23760, PrinterBuffer = 23296, PrinterBufferEnd = 23552;
    /// <summary>The ROM takes a line number from here up as the end of the program.</summary>
    public const int EndOfProgram = 16384;

    readonly ParsedProgram _p; public List<(int Address, Stmt From)> Usr { get; } = new(); public List<(int Address, Stmt From)> Poke { get; } = new(); readonly List<int> _peek = new();
    /// <summary>A USR whose address is worked out while the program runs.</summary>
    public Stmt? Calculated { get; private set; } public bool ReadsProg { get; private set; } public bool ReadsVars { get; private set; } public Stmt? ReadsWorkspace { get; private set; } public List<(int Address, Stmt From)> Clear { get; } = new(); public Stmt? UnknownClear { get; private set; } public List<Obstacle> Obstacles { get; } = new();

    public EmbeddedCode(ParsedProgram p)
    {
        _p = p; var starts = new Dictionary<string, List<(int, Stmt)>>();
        foreach (var s in p.Lines.SelectMany(l => l.Stmts))
        {
            foreach (var e in TypeInference.Exprs(s)) TypeInference.Walk(e, x =>
            {
                if (x is FuncExpr { Name: "USR" } u) { if (u.A is AddressExpr) return; if (Constant(u.A) is int a) Usr.Add((a, s)); else Calculated ??= s; } else if (x is FuncExpr { Name: "PEEK" } k && Constant(k.A) is int q) { _peek.Add(q); if (q is 23635 or 23636) ReadsProg = true; if (q is 23627 or 23628) ReadsVars = true; if (q is 23641 or 23642 or (>= 23649 and <= 23654)) ReadsWorkspace ??= s; }
            });
            switch (s)
            {
                case ForStmt f when Constant(f.From) is int a: if (!starts.TryGetValue(f.Var, out var l)) starts[f.Var] = l = new(); l.Add((a, s)); break;
                case SimpleStmt { Name: "CLEAR", Args.Count: > 0 } c: if (Constant(c.Args[0]) is int limit) Clear.Add((limit, s)); else UnknownClear ??= s; break;
            }
        }
        // A POKE to a fixed address, or in a loop that starts at one.
        foreach (var s in p.Lines.SelectMany(l => l.Stmts).OfType<SimpleStmt>().Where(s => s.Name == "POKE")) { if (Constant(s.Args[0]) is int a) { Poke.Add((a, s)); continue; } double add = 0; var v = s.Args[0]; if (v is BinExpr { Op: "+" } b) { if (Constant(b.A) is int k) { add = k; v = b.B; } else if (Constant(b.B) is int k2) { add = k2; v = b.A; } } if (v is VarExpr n && starts.TryGetValue(n.Name, out var from)) foreach (var (a2, _) in from) if (a2 + add is >= 0 and <= 65535) Poke.Add(((int)(a2 + add), s)); }
        if (Clear.Count > 0) { var (l, s) = Clear.OrderBy(c => c.Address).First(); if (l < 65535) Obstacles.Add(new(l + 1, 65536, $"the memory above CLEAR {l}", true)); }
        foreach (var b in p.Blocks.Where(b => b.Type == MediaFileType.Bytes && b.Start >= 0x5B00 && b.Data.Length > 0)) Obstacles.Add(new(b.Start, Math.Min(65536, b.Start + b.Data.Length), $"the CODE block \"{b.Name.Trim()}\" at {b.Start}-{Math.Min(65535, b.Start + b.Data.Length - 1)}"));
        foreach (var t in p.Lines.SelectMany(l => l.Stmts).OfType<TapeStmt>().Where(t => t is { Command: "LOAD", Kind: "CODE", Args.Count: > 0 })) if (Constant(t.Args[0]) is int a && a >= 0x5B00) { string? nm = t.Name is StrExpr q ? Compat.Latin1.GetString(q.Bytes).Trim() : null; int len = t.Args.Count > 1 && Constant(t.Args[1]) is int n ? n : p.Blocks.Where(b => b.Type == MediaFileType.Bytes && (string.IsNullOrEmpty(nm) || b.Name.Trim() == nm)).Select(b => b.Data.Length).DefaultIfEmpty(1).Max(); Obstacles.Add(new(a, Math.Min(65536, a + Math.Max(1, len)), $"LOAD ... CODE {a}")); }
        Obstacles.AddRange(p.Reserved);
    }

    /// <summary>Works out an address that is fixed when compiling, including PEEK 23635+256*PEEK 23636, which is the start of BASIC.</summary>
    public static int? Constant(Expr e) { double? V(Expr x) => x switch { NumExpr n => n.Value, NegExpr n => -V(n.A), FuncExpr { Name: "PEEK" } f => V(f.A) switch { 23635 => Prog & 255, 23636 => Prog >> 8, _ => null }, FuncExpr { Name: "INT" } f => V(f.A) is double q ? Math.Floor(q) : null, FuncExpr { Name: "USRUDG", A: StrExpr { Bytes.Length: 1 } u } when (u.Bytes[0] | 32) is >= 'a' and <= 'u' => 65368 + ((u.Bytes[0] | 32) - 'a') * 8, BinExpr b => V(b.A) is double p && V(b.B) is double r ? b.Op switch { "+" => p + r, "-" => p - r, "*" => p * r, "/" => r == 0 ? null : p / r, _ => null } : null, _ => null }; return V(e) is double v && v >= -.5 && v < 65535.5 ? (int)Math.Round(v) : null; }
    /// <summary>True if working out the address needs a PEEK, so it can be done while the program runs.</summary>
    public static bool Peeks(Expr e) { bool r = false; TypeInference.Walk(e, x => r |= x is FuncExpr { Name: "PEEK" }); return r; }

    /// <summary>Does the program use what is in this REM line? Any calculated USR might.</summary>
    public bool Needs(RemLine r) => Calculated != null && (r.IsBinary || r.Leading) || Usr.Concat(Poke).Any(u => r.Holds(u.Address)) || _peek.Any(r.Holds);
    /// <summary>REM lines worth keeping. The ones that start the program stay together, so that addresses across lines are right.</summary>
    public List<RemLine> Wanted() { var lead = _p.Rems.Where(r => r.Leading).ToList(); bool keep = lead.Any(r => r.IsBinary || Needs(r)) || lead.Count > 0 && ReadsProg; return _p.Rems.Where(r => r.Leading ? keep : r.IsBinary || Needs(r)).ToList(); }

    /// <summary>Statement that creates the first variable: the one VARS points at.</summary>
    public Stmt? FirstVariable() => _p.Lines.SelectMany(l => l.Stmts).FirstOrDefault(s => s is LetStmt { Target: VarExpr } or ForStmt or DimStmt or ReadStmt or InputStmt);
}

/// <summary>Lays out the BASIC program area: REM lines at their original addresses, with the loader in the first space that fits.</summary>
public static class ProgramImage
{
    /// <summary>Builds the program. Dropped receives lines that nothing needs and that could not be placed.</summary>
    public static (byte[] Bytes, int AutoLine) Build(IEnumerable<RemLine> rems, IReadOnlyList<string>? loader, Func<RemLine, bool> needed, List<RemLine> dropped)
    {
        var items = rems.OrderBy(r => r.LineStart).ToList(); while (true) { var bad = Try(items, loader, out var bytes, out int auto, out string why); if (bad == null) return (bytes, auto); if (needed(bad)) throw new CompileException($"The machine code in the REM at line {bad.Line} cannot stay at address {bad.Address}: {why}", bad.Src); dropped.Add(bad); items.Remove(bad); }
    }
    static RemLine? Try(List<RemLine> items, IReadOnlyList<string>? loader, out byte[] bytes, out int auto, out string why)
    {
        var o = new List<byte>(); int at = EmbeddedCode.Prog, high = 0; bool placed = loader == null; auto = -1; bytes = Array.Empty<byte>(); why = "";
        foreach (var r in items)
        {
            int gap = r.LineStart - at; if (gap < 0) { why = "it overlaps the line before it"; return r; }
            if (!placed) { var l = Loader(loader!, high, 0, out int first); int rest = gap - l.Length; if (rest is > 0 and < 6) { l = Loader(loader!, high, rest, out first); rest = 0; } if (rest >= 0) { o.AddRange(l); auto = first; gap = rest; placed = true; } else if (r.Line >= EmbeddedCode.EndOfProgram) { why = $"the loader needs {l.Length} bytes before it, and there are only {gap}"; return r; } }
            if (gap is > 0 and < 6) { why = "there is no room for a line in front of it"; return r; } if (gap > 0) o.AddRange(BasicTokenizer.Join(new[] { new BasicLine(0, Enumerable.Repeat((byte)32, gap - 6).Prepend(Tokens.Code("REM")).ToArray()) }));
            o.AddRange(r.ToLine()); at = EmbeddedCode.Prog + o.Count; if (r.Line < EmbeddedCode.EndOfProgram) high = Math.Max(high, r.Line);
        }
        if (!placed) { o.AddRange(Loader(loader!, high, 0, out auto)); } bytes = o.ToArray(); return null;
    }
    static byte[] Loader(IReadOnlyList<string> lines, int after, int spaces, out int first) { int step = 10; first = after < 10 ? 10 : (after / 10 + 1) * 10; if (first + lines.Count * step > 9999) { step = 1; first = 9999 - lines.Count; } int f = first; return BasicTokenizer.Join(lines.Select((l, i) => { var b = BasicTokenizer.TokenizeLine(l); if (i == lines.Count - 1 && spaces > 0) b = b.Concat(Enumerable.Repeat((byte)32, spaces)).ToArray(); return new BasicLine(f + i * step, b); })); }
}

using System.Globalization;
using System.Text;
using ZXSpec.Core.Basic;
namespace ZXSpec.Core.Compiler;

/// <summary>Writes the compiler's syntax tree as BASIC text, with brackets only where the Spectrum's priorities need them.</summary>
public sealed class BasicWriter
{
    /// <summary>Turns an internal variable name into the one to print.</summary>
    public Func<string, string> Name { get; init; } = n => n;
    // Priorities of Sinclair BASIC: a higher number binds tighter.
    static int Priority(Expr e) => e switch { BinExpr { Op: "OR" } => 2, BinExpr { Op: "AND" } => 3, NotExpr => 4, BinExpr { Op: "=" or "<" or ">" or "<=" or ">=" or "<>" } => 5, BinExpr { Op: "+" or "-" } => 6, BinExpr { Op: "*" or "/" } => 8, NegExpr => 9, NumExpr { Value: < 0 } => 9, BinExpr { Op: "^" } => 10, _ => 20 };
    string At(Expr e, int least) { var s = Text(e); return Priority(e) < least ? $"({s})" : s; }

    public static string Number(double v)
    {
        if (v == Math.Floor(v) && Math.Abs(v) < 1e8) return ((long)v).ToString(CultureInfo.InvariantCulture);
        // The shortest text that gives the same five bytes.
        byte[] want = SpectrumFloat.Encode(v); for (int d = 1; d <= 12; d++) { var s = v.ToString("G" + d, CultureInfo.InvariantCulture).Replace("E-0", "E-").Replace("E+0", "E").Replace("E+", "E").ToLowerInvariant(); if (s.StartsWith("0.")) s = s.Substring(1); if (s.StartsWith("-0.")) s = "-" + s.Substring(2); if (SpectrumFloat.TryParse(s.TrimStart('-'), out var q) && SpectrumFloat.Encode(s[0] == '-' ? -q : q).SequenceEqual(want)) return s; } return v.ToString("R", CultureInfo.InvariantCulture);
    }
    public static string Quote(byte[] b) { var s = new StringBuilder("\""); for (int i = 0; i < b.Length; i++) { if (b[i] == 34) { s.Append("\"\""); continue; } if (ZxCharset.ControlText(b, ref i) is { } c) { s.Append(c); continue; } s.Append(b[i] >= 0xA5 ? $"{{0x{b[i].ToString("X2")}}}" : ZxCharset.ToText(b[i])); } return s.Append('"').ToString(); }

    public string Text(Expr e)
    {
        switch (e)
        {
            case NumExpr n: return n.Value == Math.PI ? "PI" : Number(n.Value); case StrExpr s: return Quote(s.Bytes); case VarExpr v: return Name(v.Name); case AddressExpr a: return "@" + Name(a.Name);
            case IndexExpr x: return $"{Name(x.Name)}({List(x.Args)})"; case StrIndexExpr x: { var i = x.Args.Select(Text).ToList(); if (x.HasSlice) i.Add($"{(x.From == null ? "" : Text(x.From))} TO {(x.To == null ? "" : Text(x.To))}"); return Name(x.Name) + (i.Count > 0 ? $"({string.Join(",", i)})" : ""); }
            case SliceExpr s: { var src = s.Source is VarExpr or StrExpr or StrIndexExpr or SliceExpr ? Text(s.Source) : $"({Text(s.Source)})"; return s.Single ? $"{src}({Text(s.From!)})" : $"{src}({(s.From == null ? "" : Text(s.From))} TO {(s.To == null ? "" : Text(s.To))})"; }
            case NegExpr n: return "-" + At(n.A, 9); case NotExpr n: return "NOT " + At(n.A, 4);
            case BinExpr b: { int p = Priority(b); var o = b.Op is "AND" or "OR" ? $" {b.Op} " : b.Op; return At(b.A, p) + o + At(b.B, p + 1); }
            case FuncExpr f: return $"{(f.Name == "USRUDG" ? "USR" : f.Name)} {At(f.A, 12)}"; case RndExpr: return "RND"; case InkeyExpr k: return k.Stream == null ? "INKEY$" : $"INKEY$ #{At(k.Stream, 12)}";
            case PairExpr p: return $"{p.Name} ({Text(p.A)},{Text(p.B)})"; case FnExpr f: return $"FN {Name(f.Name)}({List(f.Args)})";
        }
        throw new NotSupportedException(e.GetType().Name);
    }
    string List(IEnumerable<Expr> l) => string.Join(",", l.Select(Text));
    string Items(List<PrintItem> items)
    {
        // Items next to each other need a separator; ; , and ' are separators themselves.
        var s = new StringBuilder(); bool need = false; foreach (var i in items) { if (i.Kind is ";" or "," or "'") { s.Append(i.Kind); need = false; continue; } if (need) s.Append("; "); s.Append(i.Kind switch { "#" => "#" + Text(i.A!), "AT" => $"AT {Text(i.A!)},{Text(i.B!)}", "EXPR" or "VAR" => Text(i.A!), "LINE" => "LINE " + Text(i.A!), _ => $"{i.Kind} {Text(i.A!)}" }); need = true; } return s.ToString();
    }
    static string Join(string word, string rest) => rest.Length > 0 ? word + " " + rest : word;
    public string Target(JumpTarget t) => t.Label != null ? "@" + Name(t.Label) : Text(t.Number!);

    /// <summary>One statement, without its line number. IF ends with THEN.</summary>
    public string Text(Stmt s) => s switch
    {
        LetStmt l => $"LET {Text(l.Target)}={Text(l.Value)}", PrintStmt p => Join(p.Stream == 3 ? "LPRINT" : "PRINT", Items(p.Items)), InputStmt i => Join("INPUT", Items(i.Items)), GotoStmt g => "GO TO " + Target(g.Target), GosubStmt g => "GO SUB " + Target(g.Target),
        RestoreStmt r => r.Target == null ? "RESTORE" : "RESTORE " + Target(r.Target), RunStmt r => r.Target == null ? "RUN" : "RUN " + Target(r.Target), IfStmt i => $"IF {Text(i.Cond)} THEN", ForStmt f => $"FOR {Name(f.Var)}={Text(f.From)} TO {Text(f.To)}{(f.Step == null ? "" : " STEP " + Text(f.Step))}", NextStmt n => "NEXT " + Name(n.Var),
        DimStmt d => $"DIM {Name(d.Name)}({List(d.Dims)})", ReadStmt r => "READ " + List(r.Targets), DataStmt d => "DATA " + List(d.Items), DefFnStmt d => $"DEF FN {Name(d.Name)}({string.Join(",", d.Params.Select(Name))})={Text(d.Body)}", ColourStmt c => $"{c.Name} {Text(c.Value)}",
        GraphicsStmt g => $"{g.Name} {string.Concat(g.Colours.Select(c => $"{c.Kind} {Text(c.A!)}; "))}{List(g.Args)}", SimpleStmt { Name: "MOVE" } x => $"MOVE {Text(x.Args[0])} TO {Text(x.Args[1])}", SimpleStmt x => Join(x.Name, List(x.Args)), RemStmt r => "REM " + Quote(r.Bytes).Trim('"'), AssetStmt { Kind: "SPRITE" } a => $"SPRITE {Name(a.Name)},{List(a.Args)}", AssetStmt a => $"{a.Kind} {Name(a.Name)},@{Name(a.Ref)},{List(a.Args)}",
        TapeStmt t => $"{t.Command} {Text(t.Name)}{t.Kind switch { "SCREEN$" => "SCREEN$ ", "DATA" => $"DATA {Name(t.Array!)}()", "PROGRAM" => t.Args.Count > 0 ? " LINE " + Text(t.Args[0]) : "", _ => Join("CODE", List(t.Args)) }}".TrimEnd(),
        _ => throw new NotSupportedException(s.GetType().Name)
    };
}

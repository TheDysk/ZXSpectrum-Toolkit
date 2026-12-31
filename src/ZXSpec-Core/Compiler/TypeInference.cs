using ZXSpec.Core.Basic;
namespace ZXSpec.Core.Compiler;

public enum NumType { Float, Int, Byte }
public enum MathMode { Auto, Float, Integer }
/// <summary>Value range of an expression. Int means it can only be a whole number.</summary>
public readonly record struct Rng(double Lo, double Hi, bool Int)
{
    public static readonly Rng Any = new(-1e38, 1e38, false); public static readonly Rng Zero = new(0, 0, true);
    public Rng Join(Rng o) => new(Math.Min(Lo, o.Lo), Math.Max(Hi, o.Hi), Int && o.Int);
    public bool Signed => Int && Lo >= -32768 && Hi <= 32767; public bool Word => Int && Lo >= 0 && Hi <= 65535; public bool Fits => Signed || Word; public bool Within(int a, int b) => Lo >= a && Hi <= b;
}

/// <summary>Works out which variables can safely be 16-bit integers by propagating value ranges until nothing changes.</summary>
public sealed class TypeInference
{
    public Dictionary<string, Rng> Ranges { get; } = new(); public Dictionary<string, NumType> Types { get; } = new(); readonly ParsedProgram _p; readonly MathMode _mode; readonly Dictionary<string, DefFnStmt> _fns; string? _fn;
    public TypeInference(ParsedProgram p, MathMode mode, Dictionary<string, DefFnStmt> fns) { _p = p; _mode = mode; _fns = fns; }
    /// <summary>Scope used to resolve DEF FN parameters while evaluating a function body.</summary>
    public string? CurrentFn { get => _fn; set => _fn = value; }
    public string Key(string v) => _fn != null && _fns[_fn].Params.Contains(v) ? $"fn {_fn} {v}" : v;
    Rng Get(string k) => Ranges.TryGetValue(k, out var r) ? r : Rng.Zero;
    static Rng Cap(string t) => t == "BYTE" ? new(0, 255, true) : t == "INT" ? new(-32768, 32767, true) : Rng.Any;
    string? Declared(string k) { if (k.StartsWith("fn ")) return null; var n = k.TrimEnd('(', ')'); if (n.EndsWith('%')) return "INT"; return _p.Types.TryGetValue(n, out var t) ? t : _p.AllType; }

    public void Run()
    {
        var all = _p.Lines.SelectMany(l => l.Stmts).ToList(); var data = Rng.Zero; bool readable = true;
        foreach (var d in all.OfType<DataStmt>().SelectMany(d => d.Items)) { if (d.IsString) continue; if (d is not NumExpr) readable = false; data = data.Join(R(d)); }
        for (int pass = 0; pass < 200; pass++)
        {
            bool changed = false;
            void Def(string k, Rng r)
            {
                if (k.EndsWith('$')) return; var dt = Declared(k); if (dt != null) r = Cap(dt); else if (_mode == MathMode.Float) r = Rng.Any; var o = Get(k); var n = o.Join(r); if (n == o && Ranges.ContainsKey(k)) return; if (Ranges.ContainsKey(k) && n == o) return; if (pass > 12 && n != o && dt == null) n = _mode == MathMode.Integer && n.Int ? new(-32768, 32767, true) : Rng.Any; if (dt == null && !n.Signed && n != o) n = _mode == MathMode.Integer && n.Int ? new(-32768, 32767, true) : Rng.Any; if (n != o || !Ranges.ContainsKey(k)) { Ranges[k] = n; changed = true; }
            }
            void Target(Expr t, Rng r) { if (t is VarExpr v) Def(Key(v.Name), r); else if (t is IndexExpr x) Def(x.Name + "()", r); }
            void Calls(Expr? e) { Walk(e, x => { if (x is FnExpr f && _fns.TryGetValue(f.Name, out var d)) for (int i = 0; i < Math.Min(d.Params.Count, f.Args.Count); i++) if (!f.Args[i].IsString) Def($"fn {f.Name} {d.Params[i]}", R(f.Args[i])); }); }
            foreach (var s in all)
            {
                foreach (var e in Exprs(s)) { if (s is DefFnStmt df) _fn = df.Name; Calls(e); _fn = null; }
                switch (s)
                {
                    case LetStmt l when !l.Target.IsString: Target(l.Target, R(l.Value)); break;
                    case ForStmt f: { var a = R(f.From); var b = R(f.To); var c = f.Step == null ? new Rng(1, 1, true) : R(f.Step); Def(f.Var, new Rng(Math.Min(a.Lo, b.Lo + Math.Min(0, c.Lo)), Math.Max(a.Hi, b.Hi + Math.Max(0, c.Hi)), a.Int && b.Int && c.Int && b.Signed && c.Signed)); break; }
                    case ReadStmt r: foreach (var t in r.Targets) if (!t.IsString) Target(t, readable ? data : Rng.Any); break;
                    case InputStmt i: foreach (var t in i.Items.Where(x => x.Kind == "VAR")) if (!t.A!.IsString) Target(t.A, Rng.Any); break;
                    case TapeStmt { Array: { } n } when !n.EndsWith('$'): Def(n + "()", Rng.Any); break;
                    case DimStmt d when !d.Name.EndsWith('$'): Def(d.Name + "()", Rng.Zero); break;
                }
            }
            if (!changed) break;
        }
        foreach (var (k, r) in Ranges) Types[k] = Declared(k) is { } t ? t == "BYTE" ? NumType.Byte : t == "INT" ? NumType.Int : NumType.Float : r.Signed ? NumType.Int : NumType.Float;
    }
    public NumType TypeOf(string key) => Types.TryGetValue(key, out var t) ? t : Declared(key) is { } d ? d == "BYTE" ? NumType.Byte : d == "INT" ? NumType.Int : NumType.Float : NumType.Int;

    public Rng R(Expr e)
    {
        switch (e)
        {
            case NumExpr n: return new(n.Value, n.Value, n.Value == Math.Floor(n.Value)); case VarExpr v: return Get(Key(v.Name)); case IndexExpr x: return Get(x.Name + "()"); case RndExpr: return new(0, 65535 / 65536.0, false); case AddressExpr: return new(0, 65535, true); case NotExpr: return new(0, 1, true);
            case NegExpr g: { var r = R(g.A); return new(-r.Hi, -r.Lo, r.Int); }
            case PairExpr p: return p.Name == "ATTR" ? new(0, 255, true) : new(0, 1, true);
            case FnExpr f: { if (!_fns.TryGetValue(f.Name, out var d) || _fn == f.Name) return Rng.Any; var sv = _fn; _fn = f.Name; var r = R(d.Body); _fn = sv; return r; }
            case FuncExpr f:
                {
                    if (f.Name is "CODE") return new(0, 255, true); if (f.Name is "LEN" or "USR" or "USRUDG") return new(0, 65535, true); if (f.Name is "PEEK" or "IN") return new(0, 255, true); if (f.A.IsString) return Rng.Any; var a = R(f.A);
                    return f.Name switch { "INT" => new(Math.Floor(a.Lo), Math.Floor(a.Hi), true), "SGN" => new(a.Lo < 0 ? -1 : a.Lo > 0 ? 1 : 0, a.Hi > 0 ? 1 : a.Hi < 0 ? -1 : 0, true), "ABS" => new(a.Lo > 0 ? a.Lo : a.Hi < 0 ? -a.Hi : 0, Math.Max(Math.Abs(a.Lo), Math.Abs(a.Hi)), a.Int), "SIN" or "COS" => new(-1, 1, false), "ATN" => new(-1.58, 1.58, false), "SQR" => new(0, Math.Sqrt(Math.Max(0, a.Hi)), false), _ => Rng.Any };
                }
            case BinExpr b:
                {
                    if (b.Op is "=" or "<" or ">" or "<=" or ">=" or "<>") return new(0, 1, true); if (b.IsString) return Rng.Any; var x = R(b.A); var y = R(b.B);
                    static Rng Lim(double lo, double hi, bool i) => lo < -1e37 || hi > 1e37 || double.IsNaN(lo) || double.IsNaN(hi) ? new(-1e38, 1e38, i) : new(lo, hi, i);
                    switch (b.Op)
                    {
                        case "+": return Lim(x.Lo + y.Lo, x.Hi + y.Hi, x.Int && y.Int); case "-": return Lim(x.Lo - y.Hi, x.Hi - y.Lo, x.Int && y.Int);
                        case "*": { var c = new[] { x.Lo * y.Lo, x.Lo * y.Hi, x.Hi * y.Lo, x.Hi * y.Hi }; return Lim(c.Min(), c.Max(), x.Int && y.Int); }
                        case "/": if (y.Lo > 0 || y.Hi < 0) { var c = new[] { x.Lo / y.Lo, x.Lo / y.Hi, x.Hi / y.Lo, x.Hi / y.Hi }; return Lim(c.Min(), c.Max(), false); } return Rng.Any;
                        case "AND": return x.Join(Rng.Zero); case "OR": return x.Join(new(1, 1, true));
                    }
                    return Rng.Any;
                }
        }
        return Rng.Any;
    }

    public static void Walk(Expr? e, Action<Expr> f)
    {
        if (e == null) return; f(e);
        switch (e) { case NegExpr n: Walk(n.A, f); break; case NotExpr n: Walk(n.A, f); break; case BinExpr b: Walk(b.A, f); Walk(b.B, f); break; case FuncExpr n: Walk(n.A, f); break; case InkeyExpr n: Walk(n.Stream, f); break; case PairExpr p: Walk(p.A, f); Walk(p.B, f); break; case FnExpr n: foreach (var a in n.Args) Walk(a, f); break; case IndexExpr n: foreach (var a in n.Args) Walk(a, f); break; case StrIndexExpr n: foreach (var a in n.Args) Walk(a, f); Walk(n.From, f); Walk(n.To, f); break; case SliceExpr n: Walk(n.Source, f); Walk(n.From, f); Walk(n.To, f); break; }
    }
    public static IEnumerable<Expr> Exprs(Stmt s)
    {
        IEnumerable<Expr?> l = s switch { LetStmt a => new[] { a.Target, a.Value }, PrintStmt a => a.Items.SelectMany(i => new[] { i.A, i.B }), InputStmt a => a.Items.SelectMany(i => new[] { i.A, i.B }), GotoStmt a => new[] { a.Target.Number }, GosubStmt a => new[] { a.Target.Number }, RestoreStmt a => new[] { a.Target?.Number }, RunStmt a => new[] { a.Target?.Number }, IfStmt a => new[] { a.Cond }, ForStmt a => new[] { a.From, a.To, a.Step }, DimStmt a => a.Dims, ReadStmt a => a.Targets, DataStmt a => a.Items, DefFnStmt a => new[] { a.Body }, ColourStmt a => new[] { a.Value }, GraphicsStmt a => a.Colours.Select(c => c.A).Concat(a.Args), SimpleStmt a => a.Args, TapeStmt a => a.Args.Prepend(a.Name), AssetStmt a => a.Args, _ => Array.Empty<Expr>() }; return l.Where(e => e != null).Select(e => e!);
    }
}

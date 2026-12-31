using System.Globalization;
using System.Text;
using ZXSpec.Core.Basic;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Compiler;

/// <summary>Turns the AST into commented Z80 assembly source.</summary>
public sealed class CodeGenerator
{
    sealed class ArrayInfo { public string Label = "", Name = ""; public List<int>? Dims; public int Rank; public NumType Type; public bool IsString, Saved; public int ElemSize => IsString ? 1 : Type == NumType.Float ? 5 : Type == NumType.Int ? 2 : 1; public bool Dynamic => Dims == null; }
    readonly ParsedProgram _p; readonly CompileOptions _o; readonly HardwareProfile _hw; readonly List<Diagnostic> _diag; TypeInference _ti = null!;
    readonly List<string> _code = new(), _tail = new(), _data = new(); readonly List<(string Label, int Size)> _bss = new(); readonly Dictionary<string, string> _strings = new(), _floats = new(); readonly Dictionary<string, ArrayInfo> _arrays = new(); readonly Dictionary<string, DefFnStmt> _fns = new(); readonly HashSet<string> _vars = new();
    readonly List<(int Addr, int Len, string Label)> _rems = new(); List<string> _out; int _lbl, _src, _bas; bool _workspace, _general, _bytes, _usesData, _lineTab, _dataTab; List<(int Line, string? Label, DataStmt D, SourceLine L)> _dataLines = new(); readonly Dictionary<string, byte[]> _constStr = new();
    public List<string> Optimisations { get; } = new();
    public int HeapEnd { get; private set; } /// <summary>The user chose a start address above CLEAR.</summary>
    public bool IgnoreClear { get; init; }

    public CodeGenerator(ParsedProgram p, CompileOptions o, HardwareProfile hw, List<Diagnostic> diag) { _p = p; _o = o; _hw = hw; _diag = diag; _out = _code; _embed = new(p); }
    void E(string s) => _out.Add(" " + s); void L(string s) => _out.Add(s + ":"); string New(string p = "z") => $"{p}{++_lbl}"; CompileException Err(string m) => new(m, _src); void Warn(string m) => _diag.Add(new(false, _src, _bas, m));
    bool Safe => _o.DebugChecks;

    static string Clean(string n) => n.Replace("$", "_s").Replace("%", "_i"); string Var(string n) { var k = _ti.Key(n); if (_vars.Add(k)) { int sz = n.EndsWith('$') ? 4 : _ti.TypeOf(k) switch { NumType.Float => 5, NumType.Int => 2, _ => 1 }; _bss.Add((VName(k), sz)); } return VName(k); }
    static string VName(string k) => k.StartsWith("fn ") ? "p_" + Clean(k[3..]).Replace(' ', '_') : "v_" + Clean(k); NumType TypeOf(string n) => _ti.TypeOf(_ti.Key(n)); Rng R(Expr e) => _ti.R(e);
    string StrLabel(byte[] b) { var k = Compat.ToHex(b); if (!_strings.TryGetValue(k, out var l)) _strings[k] = l = New("s"); return l; }
    string FloatLabel(double v) { byte[] f; try { f = SpectrumFloat.Encode(v); } catch (OverflowException) { throw Err("Number too big"); } var k = Compat.ToHex(f); if (!_floats.TryGetValue(k, out var l)) _floats[k] = l = New("f"); return l; }
    static string Bytes(IEnumerable<byte> b) => "DEFB " + string.Join(",", b.Select(x => "$" + x.ToString("X2")));

    // ------------------------------------------------------------------ program
    public string Generate(int org, MathMode mode)
    {
        foreach (var l in _p.Lines) foreach (var s in l.Stmts) if (s is DefFnStmt d) _fns.TryAdd(d.Name, d);
        _ti = new TypeInference(_p, mode, _fns); _ti.Run(); CollectArrays(); CollectData(); CollectConstStrings(); HeapEnd = _p.Assets.Any(a => a.Bank >= 0) || _p.BankAsm.Count > 0 || UsesPaging() ? 0xC000 : _hw.UdgBase; var labels = new Dictionary<string, int>(); for (int i = 0; i < _p.Lines.Count; i++) if (_p.Lines[i].Label is { } lb && !labels.TryAdd(lb, i)) { _src = _p.Lines[i].Src; throw Err($"Label @{lb} is used twice"); } _labels = labels;
        PlaceRems(); foreach (var ob in _embed.Obstacles) if (ob.End > org && !(IgnoreClear && ob.IsClear)) HeapEnd = Math.Min(HeapEnd, Math.Max(ob.Start, org));
        for (int i = 0; i < _p.Lines.Count; i++)
        {
            var ln = _p.Lines[i]; _src = ln.Src; _bas = ln.Numbered ? ln.Number : -1; _line = i; L($"L{i}"); if (Safe && ln.Numbered && ln.Stmts.Count > 0 && ln.Stmts[0] is not (DataStmt or RemStmt or DefFnStmt)) { E($"LD HL,{ln.Number}"); E("LD ($5C45),HL"); }
            try { for (int k = 0; k < ln.Stmts.Count; k++) { _stmt = k; Emit(ln.Stmts[k], ln); } } catch (CompileException e) { _diag.Add(new(true, e.SourceLine == 0 ? _src : e.SourceLine, _bas, e.Message)); } catch (FormatException e) { _diag.Add(new(true, _src, _bas, e.Message)); }
        }
        L($"L{_p.Lines.Count}"); Functions(); Tables(); return Assemble(org);
    }
    Dictionary<string, int> _labels = new(); int _line, _stmt;
    bool UsesPaging() => _p.Lines.SelectMany(l => l.Stmts).Any(s => s is SimpleStmt { Name: "BANK" or "FLIP" });

    void CollectArrays()
    {
        void Add(string n, List<int>? dims, int rank, bool saved) { var k = n; bool str = n.EndsWith('$'); if (!_arrays.TryGetValue(k, out var a)) { _arrays[k] = new ArrayInfo { Name = n, Label = "a_" + Clean(n), Dims = dims, Rank = rank, IsString = str, Saved = saved, Type = str ? NumType.Byte : _ti.TypeOf(n + "()") }; return; } a.Saved |= saved; if (rank > 0) { if (a.Rank > 0 && a.Rank != rank) a.Dims = null; else if (a.Rank == 0) a.Dims = dims; else if (a.Dims != null && (dims == null || !dims.SequenceEqual(a.Dims))) a.Dims = null; a.Rank = Math.Max(a.Rank, rank); } }
        foreach (var l in _p.Lines) foreach (var s in l.Stmts) { _src = s.Src; _bas = s.Line; if (s is DimStmt d) { var c = d.Dims.Select(ConstInt).ToList(); if (c.Any(x => x is < 1 or > 65535)) throw Err("Array sizes must be 1 or more"); Add(d.Name, c.All(x => x != null) ? c.Select(x => x!.Value).ToList() : null, d.Dims.Count, false); } }
        foreach (var l in _p.Lines) foreach (var s in l.Stmts) if (s is TapeStmt { Array: { } n }) { if (!_arrays.TryGetValue(n, out var a)) { _src = s.Src; _bas = s.Line; throw Err($"{n}() needs a DIM statement"); } a.Saved = true; if (a.Dynamic) { _src = s.Src; throw Err($"{n}() must have fixed dimensions to be saved or loaded"); } }
        foreach (var a in _arrays.Values) { if (a.Dynamic) { _bss.Add((a.Label, 4)); for (int i = 0; i < a.Rank; i++) _bss.Add(($"{a.Label}_d{i}", 2)); } else { long n = a.Dims!.Aggregate(1L, (x, y) => x * y) * a.ElemSize; if (n > 48000) throw Err($"Array {a.Name}() is too big"); if (a.Saved) _bss.Add((a.Label + "_h", 1 + 2 * a.Rank)); _bss.Add((a.Label, (int)n)); } }
    }
    void CollectData()
    {
        foreach (var l in _p.Lines) foreach (var d in l.Stmts.OfType<DataStmt>()) _dataLines.Add((l.Number, l.Label, d, l)); var items = _dataLines.SelectMany(d => d.D.Items).ToList(); var reads = _p.Lines.SelectMany(l => l.Stmts).OfType<ReadStmt>().SelectMany(r => r.Targets).ToList(); _usesData = reads.Count > 0; if (!_usesData) return;
        bool ints = items.All(i => Fold(i) is NumExpr n && n.Value == Math.Floor(n.Value) && n.Value is >= -32768 and <= 32767) && reads.All(t => !t.IsString); _bytes = ints && items.All(i => ((NumExpr)Fold(i)).Value is >= 0 and <= 255); _general = !ints; if (ints && items.Count > 0) Optimisations.Add($"{items.Count} DATA items folded into a {(_bytes ? "byte" : "word")} table");
    }
    void CollectConstStrings()
    {
        var bad = new HashSet<string>(); foreach (var s in _p.Lines.SelectMany(l => l.Stmts)) { if (s is LetStmt { Target: VarExpr { IsString: true } v } a) { if (a.Value is StrExpr c && !_constStr.ContainsKey(v.Name)) _constStr[v.Name] = c.Bytes; else bad.Add(v.Name); } else if (s is LetStmt { Target: StrIndexExpr x }) bad.Add(x.Name); else if (s is ReadStmt r) foreach (var t in r.Targets.OfType<VarExpr>()) bad.Add(t.Name); else if (s is InputStmt i) foreach (var t in i.Items.Where(q => q.Kind is "VAR" or "LINE")) if (t.A is VarExpr q2) bad.Add(q2.Name); } foreach (var b in bad) _constStr.Remove(b);
    }

    // ------------------------------------------------------------------ embedded REM machine code
    readonly List<RemLine> _kept = new(); readonly EmbeddedCode _embed; public IReadOnlyList<RemLine> KeptRems => _kept; public EmbeddedCode Embedded => _embed; bool Keeping => _o.PreserveRem == RemMode.KeepAddress && _o.Format is not ("bin" or "rom");
    void PlaceRems()
    {
        var want = _embed.Wanted(); if (want.Count == 0) return; string At(RemLine r) => $"Line {r.Line} REM";
        if (Keeping)
        {
            if (_o.Format is "trd" or "scl" or "mdr" && want.FirstOrDefault(_embed.Needs) is { } moved) throw new CompileException($"{(_o.Format == "mdr" ? "A Microdrive" : "TR-DOS")} moves the start of BASIC, so machine code in a REM cannot stay at {moved.Address}. Save a tape instead, or choose to move the code (--preserve-rem relocate)", moved.Src);
            _kept.AddRange(want); return;
        }
        // Moved: the lines that start the program go together, with the 6 bytes between them, because code can read across.
        var groups = new List<List<RemLine>>(); foreach (var r in want) if (r.Leading && groups.Count > 0 && groups[0][0].Leading) groups[0].Add(r); else groups.Add(new() { r }); bool any = false;
        foreach (var g in groups)
        {
            int addr = g[0].Address; var bytes = g.SelectMany(r => r.ToLine()).Skip(5).ToArray(); bytes = bytes[..^1]; var entry = _embed.Usr.Select(u => u.Address).Where(u => u >= addr && u < addr + bytes.Length).Distinct().ToList(); if (entry.Count == 0) continue; string lab = $"rem{g[0].Line}"; _rems.Add((addr, bytes.Length, lab)); any = true;
            var m = RemRelocator.Relocate(bytes, addr, entry, lab); _tail.Add($"; ---- machine code relocated from line {g[0].Line} REM ({bytes.Length} bytes at {addr}) ----"); _tail.AddRange(m.Asm); Optimisations.Add($"{At(g[0])}{(g.Count > 1 ? $" and {g.Count - 1} more" : "")}: {bytes.Length} bytes relocated, {m.Fixed} address(es) adjusted"); foreach (var w in m.Warnings) _diag.Add(new(false, 0, g[0].Line, w));
        }
        if (_embed.Calculated is { } c && want.Any(r => r.IsBinary)) { var t = "A calculated USR address cannot be changed to match machine code that has been moved out of a REM"; if (!any) throw new CompileException($"{t}. {(_o.Format is "bin" or "rom" ? $"A .{_o.Format} file cannot keep it in place, so save a tape or snapshot" : "Keep the code at its address instead")}", c.Src); _diag.Add(new(false, c.Src, c.Line, t)); }
    }
    static int? StaticAddress(Expr e) => EmbeddedCode.Constant(e);

    // ------------------------------------------------------------------ expression analysis
    static Expr Fold(Expr e)
    {
        switch (e)
        {
            case NegExpr { A: var a } when Fold(a) is NumExpr n: return new NumExpr(-n.Value);
            case BinExpr b when !b.A.IsString: { var x = Fold(b.A); var y = Fold(b.B); if (x is NumExpr p && y is NumExpr q) { double? v = b.Op switch { "+" => p.Value + q.Value, "-" => p.Value - q.Value, "*" => p.Value * q.Value, "/" when q.Value != 0 && p.Value % q.Value == 0 => p.Value / q.Value, "^" when p.Value == 2 && q.Value is >= 0 and <= 15 && q.Value == Math.Floor(q.Value) => Math.Pow(2, q.Value), _ => null }; if (v is double r && Math.Abs(r) < 65536 && r == Math.Floor(r)) return new NumExpr(r); } return x == b.A && y == b.B ? b : new BinExpr(b.Op, x, y); }
            case FuncExpr { Name: "INT" } f when Fold(f.A) is NumExpr n: return new NumExpr(Math.Floor(n.Value)); case FuncExpr { Name: "CODE", A: StrExpr s }: return new NumExpr(s.Bytes.Length == 0 ? 0 : s.Bytes[0]); case FuncExpr { Name: "LEN", A: StrExpr s }: return new NumExpr(s.Bytes.Length);
            case FuncExpr { Name: "VAL", A: StrExpr s } when SpectrumFloat.TryParse(Compat.Latin1.GetString(s.Bytes), out double v): return new NumExpr(v); case FuncExpr { Name: "CHR$" } f when Fold(f.A) is NumExpr { Value: >= 0 and <= 255 } n && n.Value == Math.Floor(n.Value): return new StrExpr(new[] { (byte)n.Value }); case FuncExpr f when !f.A.IsString: { var a = Fold(f.A); return a == f.A ? f : new FuncExpr(f.Name, a); }
        }
        return e;
    }
    static int? ConstInt(Expr e) => Fold(e) is NumExpr n && n.Value == Math.Floor(n.Value) && Math.Abs(n.Value) < 65536 ? (int)n.Value : null;
    /// <summary>True if GenInt can produce the exact value modulo 65536 without the floating-point calculator.</summary>
    bool Cap(Expr e)
    {
        switch (e)
        {
            case NumExpr n: return n.Value == Math.Floor(n.Value) && Math.Abs(n.Value) < 65536; case VarExpr v: return !v.IsString && TypeOf(v.Name) != NumType.Float; case IndexExpr x: return Arr(x.Name).Type != NumType.Float; case AddressExpr or PairExpr or NotExpr: return true; case NegExpr n: return CanInt(n.A);
            case FnExpr f: return !f.IsString && FnType(f.Name) != NumType.Float;
            case BinExpr b: return b.Op switch { "+" or "-" or "*" => CanInt(b.A) && CanInt(b.B), "=" or "<" or ">" or "<=" or ">=" or "<>" => true, "AND" or "OR" => CanInt(b.A), _ => false };
            case FuncExpr f: switch (f.Name) { case "PEEK": case "IN": case "CODE": case "LEN": case "USR": return true; case "ABS": case "SGN": return CanInt(f.A) && R(f.A).Signed; case "INT": return CanInt(f.A) || IntDiv(f.A) != null || IntRnd(f.A) != null; } return false;
        }
        return false;
    }
    bool CanInt(Expr e) => Cap(e) && (R(e).Fits || R(e).Within(-65535, 65535)) || R(e).Fits; (Expr A, Expr B)? IntDiv(Expr e) => e is BinExpr { Op: "/" } b && CanInt(b.A) && CanInt(b.B) && R(b.A).Signed && R(b.B).Signed ? (b.A, b.B) : null; static (int N, int C)? IntRnd(Expr e) { int c = 0; if (e is BinExpr { Op: "+" } p) { if (ConstInt(p.B) is int k) { c = k; e = p.A; } else if (ConstInt(p.A) is int k2) { c = k2; e = p.B; } } if (e is BinExpr { Op: "*" } b) { if (b.A is RndExpr && ConstInt(b.B) is int n and > 0) return (n, c); if (b.B is RndExpr && ConstInt(b.A) is int m and > 0) return (m, c); } return null; }
    NumType FnType(string n) { if (!_fns.TryGetValue(n, out var d)) throw Err($"FN {n} is not defined"); if (d.Name.EndsWith('$')) return NumType.Byte; var s = _ti.CurrentFn; if (s == n) throw Err($"FN {n} calls itself"); _ti.CurrentFn = n; bool i = R(d.Body).Signed; _ti.CurrentFn = s; return i ? NumType.Int : NumType.Float; }
    static bool Pure(Expr e) { bool ok = true; TypeInference.Walk(e, x => { if (x is RndExpr or FnExpr or InkeyExpr { Stream: not null } or FuncExpr { Name: "USR" }) ok = false; }); return ok; }
    ArrayInfo Arr(string n) => _arrays.TryGetValue(n, out var a) ? a : throw Err($"{n}() needs a DIM statement");

    // ------------------------------------------------------------------ integer expressions (result in HL)
    void GenInt(Expr e)
    {
        e = Fold(e); if (!Cap(e)) { GenFloat(e); E(R(e).Word && !R(e).Signed ? "CALL rt_popw" : "CALL rt_popi"); return; }
        switch (e)
        {
            case NumExpr n: E($"LD HL,{(int)n.Value & 0xFFFF}"); return;
            case VarExpr v: if (TypeOf(v.Name) == NumType.Byte) { E($"LD A,({Var(v.Name)})"); E("LD L,A"); E("LD H,0"); } else E($"LD HL,({Var(v.Name)})"); return;
            case AddressExpr a: E($"LD HL,{AssetLabel(a.Name)}"); return;
            case IndexExpr x: { var a = ElementAddress(x.Name, x.Args); if (a.Type == NumType.Byte) { E("LD L,(HL)"); E("LD H,0"); } else { E("LD E,(HL)"); E("INC HL"); E("LD D,(HL)"); E("EX DE,HL"); } return; }
            case NegExpr n: GenInt(n.A); E("XOR A"); E("SUB L"); E("LD L,A"); E("SBC A,A"); E("SUB H"); E("LD H,A"); return;
            case PairExpr p: Pair(p); return; case FnExpr f: CallFn(f); return;
            case FuncExpr f: IntFunc(f); return;
            case NotExpr or BinExpr { Op: "=" or "<" or ">" or "<=" or ">=" or "<>" }: { var t = New(); var d = New(); GenJump(e, false, t); E("LD HL,1"); E($"JR {d}"); L(t); E("LD HL,0"); L(d); return; }
            case BinExpr { Op: "AND" } b: { var d = New(); if (Pure(b.B) || Pure(b.A)) { var t = New(); GenJump(b.B, false, t); GenInt(b.A); E($"JP {d}"); L(t); E("LD HL,0"); L(d); } else { GenInt(b.A); E("PUSH HL"); GenJump(b.B, true, d); E("POP HL"); E("LD HL,0"); E("PUSH HL"); L(d); E("POP HL"); } return; }
            case BinExpr { Op: "OR" } b: { var d = New(); var t = New(); GenJump(b.B, false, t); E("LD HL,1"); E($"JP {d}"); L(t); GenInt(b.A); L(d); return; }
            case BinExpr b: Arith(b); return;
        }
        throw new InvalidOperationException(e.ToString());
    }
    string AssetLabel(string n) { n = n.ToLowerInvariant(); if (_p.Assets.Any(a => a.Name == n && a.Kind != "FONT")) return "as_" + n; if (_asmLabels.Contains(n)) return n; if (_labels.ContainsKey(n)) return $"L{_labels[n]}"; throw Err($"@{n} is not a known asset or label"); }
    readonly HashSet<string> _asmLabels = new(StringComparer.OrdinalIgnoreCase); public void AddAsmLabels(IEnumerable<string> l) { foreach (var x in l) _asmLabels.Add(x); }
    readonly Dictionary<string, int> _asmBanks = new(StringComparer.OrdinalIgnoreCase); public void AddBankLabel(string l, int b) { _asmLabels.Add(l); _asmBanks[l] = b; }

    void Arith(BinExpr b)
    {
        int? c = ConstInt(b.B); if (b.Op != "-" && c == null && ConstInt(b.A) is int k) { c = k; b = new BinExpr(b.Op, b.B, b.A); } bool chk = Safe && !R(b).Fits;
        if (c is int n && !chk)
        {
            if (b.Op == "-") n = -n; if (b.Op is "+" or "-") { GenInt(b.A); if (n == 0) return; if (Math.Abs(n) <= 3) for (int i = 0; i < Math.Abs(n); i++) E(n > 0 ? "INC HL" : "DEC HL"); else { E($"LD DE,{n & 0xFFFF}"); E("ADD HL,DE"); } return; }
            if (n == 0 && Pure(b.A)) { E("LD HL,0"); return; } if (n > 0 && n <= 1024 && Compat.PopCount((uint)n) <= 3) { GenInt(b.A); var bits = Convert.ToString(n, 2); if (bits.Count(ch => ch == '1') > 1) { E("LD D,H"); E("LD E,L"); } foreach (char ch in bits.Skip(1)) { E("ADD HL,HL"); if (ch == '1') E("ADD HL,DE"); } return; }
        }
        GenPair(b.A, b.B); switch (b.Op) { case "+": if (chk) { E("OR A"); E("ADC HL,DE"); E("JP PE,rt_ovf"); } else E("ADD HL,DE"); break; case "-": E("OR A"); E("SBC HL,DE"); if (chk) E("JP PE,rt_ovf"); break; case "*": E(chk ? "CALL rt_mulc" : "CALL rt_mul"); break; }
    }
    /// <summary>Evaluates a into HL and b into DE.</summary>
    void GenPair(Expr a, Expr b)
    {
        b = Fold(b); if (b is NumExpr n && Cap(b)) { GenInt(a); E($"LD DE,{(int)n.Value & 0xFFFF}"); return; } if (b is VarExpr v && Cap(b)) { GenInt(a); if (TypeOf(v.Name) == NumType.Byte) { E($"LD A,({Var(v.Name)})"); E("LD E,A"); E("LD D,0"); } else E($"LD DE,({Var(v.Name)})"); return; }
        if (Fold(a) is NumExpr m && Cap(m)) { GenInt(b); E("EX DE,HL"); E($"LD HL,{(int)m.Value & 0xFFFF}"); return; } GenInt(a); E("PUSH HL"); GenInt(b); E("EX DE,HL"); E("POP HL");
    }
    void IntFunc(FuncExpr f)
    {
        switch (f.Name)
        {
            case "PEEK": if (ConstInt(f.A) is int ps && PeekVars(ps & 0xFFFF)) return; if (ConstInt(f.A) is int pa) { E($"LD A,({pa & 0xFFFF})"); E("LD L,A"); } else { GenWord(f.A); E("LD L,(HL)"); } E("LD H,0"); return;
            case "IN": GenWord(f.A); E("LD B,H"); E("LD C,L"); E("IN L,(C)"); E("LD H,0"); return;
            case "USR": Usr(f.A); return; case "ABS": GenInt(f.A); E("CALL rt_abs"); return; case "SGN": GenInt(f.A); E("CALL rt_sgn"); return;
            case "LEN": if (f.A is VarExpr v && !_arrays.ContainsKey(v.Name)) { E($"LD HL,({Var(v.Name)}+2)"); return; } GenStr(f.A); E("CALL $2BF1"); E("LD H,B"); E("LD L,C"); return;
            case "CODE":
                {
                    if (f.A is InkeyExpr { Stream: null }) { E("CALL rt_ink1"); return; } var z = New(); if (f.A is VarExpr v2 && !_arrays.ContainsKey(v2.Name)) { E($"LD HL,({Var(v2.Name)}+2)"); E("LD A,H"); E("OR L"); E($"JR Z,{z}"); E($"LD HL,({Var(v2.Name)})"); E("LD L,(HL)"); E("LD H,0"); L(z); return; } GenStr(f.A); E("CALL $2BF1"); E("LD HL,0"); E("LD A,B"); E("OR C"); E($"JR Z,{z}"); E("LD A,(DE)"); E("LD L,A"); L(z); return;
                }
            case "INT": { if (CanInt(f.A)) { GenInt(f.A); return; } if (IntDiv(f.A) is { } d) { GenPair(d.A, d.B); E("CALL rt_div"); return; } var r = IntRnd(f.A)!.Value; E("CALL rt_seed"); if (r.N == 256) { E("LD L,H"); E("LD H,0"); } else { E($"LD DE,{r.N}"); E("CALL rt_mulh"); } if (r.C != 0) { E($"LD DE,{r.C & 0xFFFF}"); E("ADD HL,DE"); } return; }
        }
        throw new InvalidOperationException(f.Name);
    }
    void Usr(Expr a)
    {
        if (a is AddressExpr ad) { var n = AssetLabel(ad.Name); if (_asmBanks.TryGetValue(ad.Name, out int bk)) { E($"LD HL,{n}"); E($"LD A,{bk}"); E("CALL rt_busr"); return; } E($"LD BC,{n}"); E($"CALL {n}"); E("LD IY,$5C3A"); E("LD H,B"); E("LD L,C"); return; }
        if (StaticAddress(a) is int s)
        {
            bool kept = _kept.Any(r => r.Holds(s)); string? t = kept && !EmbeddedCode.Peeks(a) ? s.ToString() : null; foreach (var (ra, len, lab) in _rems) if (s >= ra && s < ra + len) t = s == ra ? lab : $"{lab}+{s - ra}";
            if (t != null) { E($"LD BC,{t}"); E($"CALL {t}"); E("LD IY,$5C3A"); E("LD H,B"); E("LD L,C"); return; }
            if (s >= EmbeddedCode.Prog && s < 24000 && !kept) Warn($"USR {s} points into the BASIC program area, which holds the loader when compiled"); if (s >= 0x4000 && _hw.IsAddressContended(s) && !kept) Warn($"USR {s} runs machine code in contended memory, where the ULA slows it down");
        }
        GenWord(a); E("CALL rt_usr");
    }
    /// <summary>
    /// PEEK 23627 or 23628 asks where variables start, to find machine code in a string. Compiled variables live elsewhere, so the
    /// answer is an address that puts the text of the first variable where BASIC would have it.
    /// </summary>
    bool PeekVars(int address)
    {
        if (address is not (23627 or 23628)) return false;
        switch (_embed.FirstVariable())
        {
            case LetStmt { Target: VarExpr { IsString: true } v } when !_arrays.ContainsKey(v.Name): E($"LD HL,({Var(v.Name)})"); E("DEC HL"); E("DEC HL"); E("DEC HL"); break;
            case DimStmt d when d.Name.EndsWith('$') && !_arrays[d.Name].Dynamic: E($"LD HL,{_arrays[d.Name].Label}-{4 + 2 * d.Dims.Count}"); break;
            default: { var why = "PEEK 23627 (VARS) only finds machine code in a string when that string is the first variable the program makes"; if (_embed.Calculated != null) throw Err(why); Warn(why + ". It gives the end of the loader here"); return false; }
        }
        if (address == 23628) E("LD L,H"); E("LD H,0"); return true;
    }
    /// <summary>16-bit address or port operand in HL.</summary>
    void GenWord(Expr e) { if (CanInt(e)) { GenInt(e); return; } GenFloat(e); E("CALL rt_popw"); }
    /// <summary>Byte operand in A, with the ROM's range check when it might be needed.</summary>
    void GenByte(Expr e) { if (ConstInt(e) is int c) { if (c is < 0 or > 255) throw Err($"{c} is out of range (0 to 255)"); E(c == 0 ? "XOR A" : $"LD A,{c}"); return; } if (CanInt(e)) { GenInt(e); if (R(e).Within(0, 255)) E("LD A,L"); else E("CALL rt_byte"); return; } GenFloat(e); E("CALL $1E94"); }
    void Pair(PairExpr p)
    {
        if (CanInt(p.A) && CanInt(p.B)) { GenInt(p.A); if (!R(p.A).Within(0, 255)) E("CALL rt_byte"); E("PUSH HL"); GenInt(p.B); if (!R(p.B).Within(0, 255)) E("CALL rt_byte"); E("POP DE"); if (p.Name == "ATTR") { E("LD D,E"); E("LD E,L"); E("CALL rt_attr"); } else { E("LD B,L"); E("LD C,E"); E("CALL rt_point"); } return; }
        GenFloat(p.A); GenFloat(p.B); E(p.Name == "ATTR" ? "CALL $2580" : "CALL $22CB"); E("CALL rt_popi");
    }

    // ------------------------------------------------------------------ conditions
    /// <summary>Jumps to a label when the condition's truth equals 'when'.</summary>
    void GenJump(Expr e, bool when, string label)
    {
        e = Fold(e); switch (e)
        {
            case NumExpr n: if (n.Value != 0 == when) E($"JP {label}"); return; case NotExpr n: GenJump(n.A, !when, label); return;
            case BinExpr { Op: "AND" } b when Pure(b.B) && Pure(b.A): if (when) { var s = New(); GenJump(b.A, false, s); GenJump(b.B, true, label); L(s); } else { GenJump(b.A, false, label); GenJump(b.B, false, label); } return;
            case BinExpr { Op: "OR" } b when Pure(b.B) && Pure(b.A): if (when) { GenJump(b.A, true, label); GenJump(b.B, true, label); } else { var s = New(); GenJump(b.A, true, s); GenJump(b.B, false, label); L(s); } return;
            case BinExpr { Op: "=" or "<" or ">" or "<=" or ">=" or "<>" } b: Compare(b, when, label); return;
        }
        if (Cap(e) || CanInt(e)) { GenInt(e); E("LD A,H"); E("OR L"); } else { GenFloat(e); E("CALL rt_popb"); } E($"JP {(when ? "NZ" : "Z")},{label}");
    }
    static readonly Dictionary<string, int> NumOp = new() { ["<="] = 9, [">="] = 10, ["<>"] = 11, [">"] = 12, ["<"] = 13, ["="] = 14 };
    void Compare(BinExpr b, bool when, string label)
    {
        if (b.A.IsString)
        {
            if (b.Op is "=" or "<>") { if (b.B is InkeyExpr) b = new BinExpr(b.Op, b.B, b.A); if (b.A is InkeyExpr { Stream: null } && b.B is StrExpr { Bytes.Length: <= 1 } s) { E("CALL rt_ink1"); E("LD A,L"); if (s.Bytes.Length == 0) E("OR A"); else E($"CP {s.Bytes[0]}"); E($"JP {(b.Op == "=" == when ? "Z" : "NZ")},{label}"); return; } if (b.B is StrExpr { Bytes.Length: 0 }) { GenInt(new FuncExpr("LEN", b.A)); E("LD A,H"); E("OR L"); E($"JP {(b.Op == "=" == when ? "Z" : "NZ")},{label}"); return; } }
            GenStr(b.A); GenStr(b.B); Calc(NumOp[b.Op] + 8); E("CALL rt_popb"); E($"JP {(when ? "NZ" : "Z")},{label}"); return;
        }
        var ra = R(b.A); var rb = R(b.B); if (CanInt(b.A) && CanInt(b.B) && (ra.Signed && rb.Signed || ra.Word && rb.Word))
        {
            string op = b.Op; if (op is "=" or "<>") { if (ConstInt(b.B) == 0) { GenInt(b.A); E("LD A,H"); E("OR L"); } else if (ra.Within(0, 255) && ConstInt(b.B) is int k and >= 0 and < 256) { GenInt(b.A); E("LD A,L"); E($"CP {k}"); } else { GenPair(b.A, b.B); E("OR A"); E("SBC HL,DE"); } E($"JP {(op == "=" == when ? "Z" : "NZ")},{label}"); return; }
            // Everything reduces to "first < second", possibly swapped and/or negated.
            var x = b.A; var y = b.B; bool neg = op is ">=" or "<="; if (op is ">" or "<=") { GenPair(x, y); E("EX DE,HL"); } else GenPair(x, y); if (ra.Lo >= 0 && rb.Lo >= 0) { E("OR A"); E("SBC HL,DE"); } else E("CALL rt_lts"); E($"JP {(neg != when ? "C" : "NC")},{label}"); return;
        }
        GenFloat(b.A); GenFloat(b.B); Calc(NumOp[b.Op]); E("CALL rt_popb"); E($"JP {(when ? "NZ" : "Z")},{label}");
    }
    void Calc(int op) { if (op is >= 9 and <= 14 or >= 17 and <= 22 or 0x18 or 0x1D) E($"LD B,${op:X2}"); E("RST $28"); E($"DEFB ${op:X2},$38"); }

    // ------------------------------------------------------------------ floating point (result on calculator stack)
    static readonly Dictionary<string, int> Fun = new() { ["SIN"] = 0x1F, ["COS"] = 0x20, ["TAN"] = 0x21, ["ASN"] = 0x22, ["ACS"] = 0x23, ["ATN"] = 0x24, ["LN"] = 0x25, ["EXP"] = 0x26, ["INT"] = 0x27, ["SQR"] = 0x28, ["SGN"] = 0x29, ["ABS"] = 0x2A };
    void GenFloat(Expr e)
    {
        e = Fold(e); if (e is NumExpr n) { if (n.Value == Math.PI) { E("RST $28"); E("DEFB $A3,$31,$0F,$38"); return; } if (n.Value == Math.Floor(n.Value) && n.Value is >= -32768 and <= 32767) { E($"LD HL,{(int)n.Value & 0xFFFF}"); E("CALL rt_pushi"); return; } E($"LD HL,{FloatLabel(n.Value)}"); E("CALL $33B4"); return; }
        if (Cap(e)) { var r = R(e); if (r.Signed) { GenInt(e); E("CALL rt_pushi"); return; } if (r.Word) { GenInt(e); E("LD B,H"); E("LD C,L"); E("CALL $2D2B"); return; } }
        switch (e)
        {
            case VarExpr v: E($"LD HL,{Var(v.Name)}"); E("CALL $33B4"); return; case IndexExpr x: ElementAddress(x.Name, x.Args); E("CALL $33B4"); return; case RndExpr: E("CALL rt_rnd"); return; case NegExpr g: GenFloat(g.A); E("RST $28"); E("DEFB $1B,$38"); return; case FnExpr f: CallFn(f); return;
            case BinExpr b: { if (b.Op is "AND" or "OR") { GenFloat(b.A); GenFloat(b.B); Calc(b.Op == "AND" ? 8 : 7); return; } GenFloat(b.A); GenFloat(b.B); E("RST $28"); E($"DEFB {b.Op switch { "+" => "$0F", "-" => "$03", "*" => "$04", "/" => "$05", _ => "$06" }},$38"); return; }
            case FuncExpr { Name: "VAL" } f: GenStr(f.A); _workspace = true; Calc(0x1D); return; case FuncExpr { Name: "USRUDG" } f: GenStr(f.A); Calc(0x19); return; case FuncExpr f: GenFloat(f.A); E("RST $28"); E($"DEFB ${Fun[f.Name]:X2},$38"); return;
        }
        throw new InvalidOperationException(e.ToString());
    }

    // ------------------------------------------------------------------ strings (descriptor on calculator stack)
    void GenStr(Expr e)
    {
        e = Fold(e); switch (e)
        {
            case StrExpr s: if (s.Bytes.Length > 0) E($"LD DE,{StrLabel(s.Bytes)}"); E($"LD BC,{s.Bytes.Length}"); E("CALL $2AB2"); return;
            case VarExpr v: if (_arrays.TryGetValue(v.Name, out var a) && !_ti.Key(v.Name).StartsWith("fn ")) { StringElement(v.Name, new(), null, null, false); return; } E($"LD HL,{Var(v.Name)}"); E("CALL rt_pushs"); return;
            case StrIndexExpr x: if (!_arrays.ContainsKey(x.Name) || _ti.Key(x.Name).StartsWith("fn ")) { if (x.Args.Count > 1 || x.Args.Count == 1 && x.HasSlice) throw Err($"{x.Name}() needs a DIM statement"); Slice(new SliceExpr(new VarExpr(x.Name), x.HasSlice ? x.From : x.Args[0], x.To, !x.HasSlice)); return; } StringElement(x.Name, x.Args, x.From, x.To, x.HasSlice); return;
            case SliceExpr s: Slice(s); return; case InkeyExpr k: _workspace = true; if (k.Stream != null) { GenFloat(k.Stream); Calc(0x1A); } else E("CALL rt_inkey"); return;
            case BinExpr { Op: "+" } b: GenStr(b.A); GenStr(b.B); _workspace = true; Calc(0x17); return; case BinExpr { Op: "AND" } b: GenStr(b.A); GenFloat(b.B); Calc(0x10); return;
            case PairExpr p: GenFloat(p.A); GenFloat(p.B); _workspace = true; E("CALL $2535"); return; case FnExpr f: CallFn(f); return;
            case FuncExpr f: _workspace = true; if (f.Name == "VAL$") { GenStr(f.A); Calc(0x18); } else { GenFloat(f.A); Calc(f.Name == "STR$" ? 0x2E : 0x2F); } return;
        }
        throw new InvalidOperationException(e.ToString());
    }
    void Slice(SliceExpr s)
    {
        GenStr(s.Source); if (s.From == null && s.To == null && !s.Single) return; if (s.Single) { GenIdx(s.From!); E("LD D,H"); E("LD E,L"); E("CALL rt_slice"); return; }
        if (s.To == null) { GenIdx(s.From!); E("PUSH HL"); E("CALL rt_slen"); E("POP DE"); } else if (s.From == null) { GenIdx(s.To); E("LD DE,1"); } else { GenIdx(s.From); E("PUSH HL"); GenIdx(s.To); E("POP DE"); } E("CALL rt_slice");
    }
    void GenIdx(Expr e) { if (CanInt(e)) GenInt(e); else { GenFloat(e); E("CALL rt_popw"); } }

    // ------------------------------------------------------------------ arrays
    ArrayInfo ElementAddress(string n, List<Expr> idx)
    {
        var a = Arr(n); if (idx.Count != a.Rank) throw Err($"{n}() has {a.Rank} dimension(s), not {idx.Count}"); Offset(a, idx, a.Rank); Scale(a); return a;
    }
    /// <summary>Leaves the zero-based element number of the first k subscripts in HL.</summary>
    void Offset(ArrayInfo a, List<Expr> idx, int k)
    {
        if (a.Dims != null && idx.Take(k).All(x => ConstInt(x) is int)) { int o = 0; for (int i = 0; i < k; i++) { int c = ConstInt(idx[i])!.Value; if (c < 1 || c > a.Dims[i]) throw Err($"Subscript {c} is outside {a.Name}({string.Join(",", a.Dims)})"); o = o * a.Dims[i] + c - 1; } E($"LD HL,{o}"); return; }
        for (int i = 0; i < k; i++)
        {
            if (i > 0) { E($"LD DE,{(a.Dims != null ? a.Dims[i] : $"({a.Label}_d{i})")}"); E("CALL rt_mul"); E("PUSH HL"); } GenIdx(idx[i]); if (a.Dims != null && R(idx[i]).Int && R(idx[i]).Within(1, a.Dims[i])) E("DEC HL"); else { E($"LD DE,{(a.Dims != null ? a.Dims[i] : $"({a.Label}_d{i})")}"); E("CALL rt_idx"); } if (i > 0) { E("POP DE"); E("ADD HL,DE"); }
        }
        if (k == 0) E("LD HL,0");
    }
    void Scale(ArrayInfo a) { if (a.ElemSize == 2) E("ADD HL,HL"); else if (a.ElemSize == 5) { E("LD D,H"); E("LD E,L"); E("ADD HL,HL"); E("ADD HL,HL"); E("ADD HL,DE"); } E(a.Dynamic ? $"LD DE,({a.Label})" : $"LD DE,{a.Label}"); E("ADD HL,DE"); }
    /// <summary>Pushes a string array element, or part of one, as a string.</summary>
    void StringElement(string n, List<Expr> idx, Expr? from, Expr? to, bool slice)
    {
        var a = Arr(n); int r = a.Rank; if (idx.Count == r) { if (slice) throw Err($"Too many subscripts for {n}()"); ElementAddress(n, idx); E("EX DE,HL"); E("LD BC,1"); E("CALL $2AB2"); return; } if (idx.Count != r - 1) throw Err($"{n}() needs {r - 1} or {r} subscript(s)"); string len = a.Dims != null ? a.Dims[r - 1].ToString() : $"({a.Label}_d{r - 1})";
        if (r == 1) E($"LD DE,{(a.Dynamic ? $"({a.Label})" : a.Label)}"); else { Offset(a, idx, r - 1); E($"LD DE,{len}"); E("CALL rt_mul"); E($"LD DE,{(a.Dynamic ? $"({a.Label})" : a.Label)}"); E("ADD HL,DE"); E("EX DE,HL"); } E($"LD BC,{len}"); E("CALL $2AB2");
        if (slice && (from != null || to != null)) { if (to == null) { GenIdx(from!); E("PUSH HL"); E($"LD HL,{len}"); E("POP DE"); } else if (from == null) { GenIdx(to); E("LD DE,1"); } else { GenIdx(from); E("PUSH HL"); GenIdx(to); E("POP DE"); } E("CALL rt_slice"); }
    }

    // ------------------------------------------------------------------ DEF FN
    void CallFn(FnExpr f)
    {
        if (!_fns.TryGetValue(f.Name, out var d)) throw Err($"FN {f.Name} is not defined"); if (d.Params.Count != f.Args.Count) throw Err($"FN {f.Name} needs {d.Params.Count} argument(s)"); var types = d.Params.Select(p => p.EndsWith('$') ? NumType.Byte : _ti.TypeOf($"fn {f.Name} {p}")).ToList();
        for (int i = 0; i < f.Args.Count; i++) { if (f.Args[i].IsString != d.Params[i].EndsWith('$')) throw Err($"FN {f.Name} argument {i + 1} has the wrong type"); if (f.Args[i].IsString) GenStr(f.Args[i]); else if (types[i] == NumType.Float) GenFloat(f.Args[i]); else { GenInt(f.Args[i]); E("PUSH HL"); } }
        var sv = _ti.CurrentFn; _ti.CurrentFn = f.Name; for (int i = f.Args.Count - 1; i >= 0; i--) { var v = Var(d.Params[i]); if (d.Params[i].EndsWith('$')) { E($"LD HL,{v}"); E("CALL rt_pops"); } else if (types[i] == NumType.Float) { E($"LD HL,{v}"); E("CALL rt_popf"); } else { E("POP HL"); E($"LD ({v}),HL"); } } _ti.CurrentFn = sv; E($"CALL fn_{Clean(f.Name)}"); _usedFns.Add(f.Name);
    }
    readonly HashSet<string> _usedFns = new();
    void Functions()
    {
        var done = new HashSet<string>(); _out = _tail; while (_usedFns.Except(done).FirstOrDefault() is { } n) { done.Add(n); var d = _fns[n]; _src = d.Src; _bas = d.Line; _tail.Add($"; DEF FN {n}"); L($"fn_{Clean(n)}"); var t = d.Body.IsString ? NumType.Byte : FnType(n); _ti.CurrentFn = n; try { if (d.Body.IsString) GenStr(d.Body); else if (t == NumType.Float) GenFloat(d.Body); else GenInt(d.Body); } catch (CompileException e) { _diag.Add(new(true, e.SourceLine, _bas, e.Message)); } _ti.CurrentFn = null; E("RET"); } _out = _code;
    }

    // ------------------------------------------------------------------ assignment
    /// <summary>Stores a number produced by a generator into a variable or array element.</summary>
    void Store(Expr target, Action<bool> gen)
    {
        if (target is VarExpr v) { var t = TypeOf(v.Name); var l = Var(v.Name); gen(t == NumType.Float); if (t == NumType.Float) { E($"LD HL,{l}"); E("CALL rt_popf"); } else if (t == NumType.Int) E($"LD ({l}),HL"); else { E("LD A,L"); E($"LD ({l}),A"); } return; }
        var x = (IndexExpr)target; var a = ElementAddress(x.Name, x.Args); E("PUSH HL"); gen(a.Type == NumType.Float); if (a.Type == NumType.Float) { E("POP HL"); E("CALL rt_popf"); } else if (a.Type == NumType.Int) { E("POP DE"); E("EX DE,HL"); E("LD (HL),E"); E("INC HL"); E("LD (HL),D"); } else { E("POP DE"); E("LD A,L"); E("LD (DE),A"); }
    }
    /// <summary>Stores a string left on the calculator stack by a generator.</summary>
    void StoreStr(Expr target, Action gen)
    {
        if (target is VarExpr v && !_arrays.ContainsKey(v.Name)) { gen(); E($"LD HL,{Var(v.Name)}"); E("CALL rt_lets"); return; }
        if (target is VarExpr va) target = new StrIndexExpr(va.Name, new(), null, null, false); if (target is SliceExpr { Source: VarExpr sv }) target = _arrays.ContainsKey(sv.Name) ? new StrIndexExpr(sv.Name, new(), null, null, false) : target; if (target is SliceExpr) { gen(); E($"LD HL,{Var(((VarExpr)((SliceExpr)target).Source).Name)}"); E("CALL rt_lets"); return; } GenStr(target); E("CALL $2BF1"); E("PUSH DE"); E("PUSH BC"); gen(); E("POP BC"); E("POP HL"); E("CALL rt_put");
    }

    // ------------------------------------------------------------------ statements
    string LineRef(JumpTarget t) { if (t.Label != null) return _labels.TryGetValue(t.Label, out int i) ? $"L{i}" : _asmLabels.Contains(t.Label) ? t.Label : throw Err($"Label @{t.Label} is not defined"); if (ConstInt(t.Number!) is int n) { int k = _p.Lines.FindIndex(l => l.Numbered && l.Number >= n); if (k < 0) return $"L{_p.Lines.Count}"; if (_p.Lines[k].Number != n) Warn($"Line {n} does not exist, so line {_p.Lines[k].Number} is used, as on a Spectrum"); return $"L{k}"; } return ""; }
    void Emit(Stmt s, SourceLine ln)
    {
        _src = s.Src; _workspace = false; _code.Add($"; {(_bas >= 0 ? _bas + ": " : "")}{Describe(s)}");
        switch (s)
        {
            case RemStmt or DataStmt or DefFnStmt: return;
            case LetStmt a: if (a.Target.IsString) StoreStr(a.Target, () => GenStr(a.Value)); else Store(a.Target, f => { if (f) GenFloat(a.Value); else GenAssignInt(a.Value); }); break;
            case PrintStmt p: Print(p); break; case InputStmt i: Input(i); break;
            case GotoStmt g: { var l = LineRef(g.Target); if (l.Length == 0) { GenWord(g.Target.Number!); if (_o.BreakChecks) { E("PUSH HL"); E("CALL rt_brk"); E("POP HL"); } _lineTab = true; E("JP rt_goto"); } else { if (_o.BreakChecks && l[0] == 'L' && int.TryParse(l[1..], out int li) && li <= _line) E("CALL rt_brk"); E($"JP {l}"); } break; }
            case GosubStmt g: { if (Safe) E("CALL rt_stk"); var l = LineRef(g.Target); if (l.Length == 0) { GenWord(g.Target.Number!); _lineTab = true; E("CALL rt_goto"); } else E($"CALL {l}"); break; }
            case RunStmt r: { E("LD SP,(bs_sp)"); if (_o.Format != "rom") E("CALL $0D6B"); if (r.Target == null) E("JP restart"); else { var l = LineRef(r.Target); if (l.Length == 0) throw Err("RUN needs a fixed line number"); E($"LD HL,{l}"); E("JP restart1"); _runAt = true; } break; }
            case RestoreStmt r: if (!_usesData) return; if (r.Target == null) { E("LD HL,data_start"); E("LD (bs_data),HL"); } else if (r.Target.Label != null || ConstInt(r.Target.Number!) != null) { int idx = r.Target.Label != null ? _labels.TryGetValue(r.Target.Label, out int q) ? q : throw Err($"Label @{r.Target.Label} is not defined") : _p.Lines.FindIndex(l => l.Numbered && l.Number >= ConstInt(r.Target.Number!)); int k = idx < 0 ? -1 : _dataLines.FindIndex(d => _p.Lines.IndexOf(d.L) >= idx); E($"LD HL,{(k < 0 ? "data_end" : $"dat{k}")}"); E("LD (bs_data),HL"); } else { GenWord(r.Target.Number!); _dataTab = true; E("CALL rt_rest"); } break;
            case IfStmt i: GenJump(i.Cond, false, $"L{_line + 1}"); if (_workspace) E("CALL $16BF"); return;
            case ForStmt f: For(f, ln); break; case NextStmt n: Next(n); break; case DimStmt d: Dim(d); break;
            case ReadStmt r: foreach (var t in r.Targets) Read(t); break;
            case ColourStmt c: if (c.Name == "BORDER") { GenByte(c.Value); E("CALL $2297"); } else { GenByte(c.Value); E($"LD C,{16 + Array.IndexOf(ColourNames, c.Name)}"); E("CALL rt_perm"); } break;
            case GraphicsStmt g: Graphics(g); break; case SimpleStmt x: Simple(x); break; case TapeStmt t: Tape(t); break; case AssetStmt a: DrawAsset(a); break;
            case AsmStmt a: foreach (var l in a.Lines) _out.Add(l.TrimEnd()); CheckAsm(a); break;
        }
        if (_workspace) E("CALL $16BF");
    }
    bool _runAt; static readonly string[] ColourNames = { "INK", "PAPER", "FLASH", "BRIGHT", "INVERSE", "OVER" };
    void GenAssignInt(Expr v) { var f = Fold(v); if (Cap(f)) GenInt(f); else { GenFloat(f); E("CALL rt_popi"); } }
    void CheckAsm(AsmStmt a) { for (int i = 0; i < a.Lines.Count; i++) { var m = System.Text.RegularExpressions.Regex.Match(a.Lines[i], @"^\s*(?:\w+:)?\s*LD\s*\(\s*(\$[0-9A-F]+|\d+)\s*\)\s*,", System.Text.RegularExpressions.RegexOptions.IgnoreCase); if (!m.Success) continue; var t = m.Groups[1].Value; int v = t[0] == '$' ? Convert.ToInt32(t[1..], 16) : int.Parse(t); if (v is >= 0x5C00 and <= 0x5CB5) _diag.Add(new(false, a.FirstSrc + i, _bas, $"Machine code writes to system variable {Machine.SystemVariables.Find(v)?.Name} at {v}")); } }
    static string Describe(Stmt s) => s switch { LetStmt => "LET", PrintStmt p => p.Stream == 3 ? "LPRINT" : "PRINT", InputStmt => "INPUT", GotoStmt => "GO TO", GosubStmt => "GO SUB", IfStmt => "IF", ForStmt f => "FOR " + f.Var, NextStmt n => "NEXT " + n.Var, DimStmt d => "DIM " + d.Name, ReadStmt => "READ", ColourStmt c => c.Name, GraphicsStmt g => g.Name, SimpleStmt x => x.Name, TapeStmt t => t.Command, AsmStmt => "ASM", AssetStmt a => $"{a.Kind} {a.Name}", RestoreStmt => "RESTORE", RunStmt => "RUN", RemStmt => "REM", DataStmt => "DATA (folded)", _ => "DEF FN" };

    void Print(PrintStmt p)
    {
        var items = p.Items; int i = 0; if (items.Count > 0 && items[0].Kind == "#") { GenByte(items[0].A!); E("CALL rt_prt"); i = 1; if (i < items.Count && items[i].Kind is ";" or ",") i++; } else { E($"LD A,{p.Stream}"); E("CALL rt_prt"); } bool nl = true;
        for (; i < items.Count; i++) { nl = items[i].Kind is not (";" or "," or "'"); PrintItem(items[i]); } if (nl) { E("LD A,13"); E("RST $10"); }
    }
    void PrintItem(PrintItem it)
    {
        switch (it.Kind)
        {
            case ";": return; case ",": E("LD A,6"); E("RST $10"); return; case "'": E("LD A,13"); E("RST $10"); return; case "#": GenByte(it.A!); E("CALL $1601"); return;
            case "AT": GenByte(it.A!); E("PUSH AF"); GenByte(it.B!); E("POP DE"); E("LD E,A"); E("CALL rt_at"); return; case "TAB": GenWord(it.A!); E("CALL rt_tab"); return;
            case "EXPR":
                {
                    var e = Fold(it.A!); if (e is StrExpr s) { if (s.Bytes.Length == 0) return; if (s.Bytes.Length <= 2) { foreach (var b in s.Bytes) { E($"LD A,{b}"); E("RST $10"); } return; } E($"LD DE,{StrLabel(s.Bytes)}"); E($"LD BC,{s.Bytes.Length}"); E("CALL $203C"); return; }
                    if (e is FuncExpr { Name: "CHR$" } c) { GenByte(c.A); E("RST $10"); return; } if (e.IsString) { GenStr(e); E("CALL rt_prs"); } else { GenFloat(e); E("CALL $2DE3"); } return;
                }
            default: GenByte(it.A!); E($"LD C,{16 + Array.IndexOf(ColourNames, it.Kind)}"); E("CALL rt_ctrl"); return;
        }
    }
    void Input(InputStmt s)
    {
        E("CALL rt_ibeg"); foreach (var it in s.Items)
        {
            if (it.Kind == "#") continue; if (it.Kind is not ("VAR" or "LINE")) { PrintItem(it); continue; }
            _workspace = true; if (it.A!.IsString) { bool q = it.Kind == "VAR"; if (q) { E("LD A,34"); E("RST $10"); } StoreStr(it.A, () => E("CALL rt_input")); if (q) { E("LD A,34"); E("RST $10"); } }
            else Store(it.A, f => { E("CALL rt_input"); Calc(0x1D); if (!f) E("CALL rt_popi"); });
        }
        E("CALL rt_iend");
    }

    readonly Dictionary<string, List<(int Line, int Stmt, string Label, ForStmt F)>> _loops = new(); readonly Dictionary<string, bool> _loopInt = new();
    bool LoopInt(string v) { if (_loopInt.TryGetValue(v, out var b)) return b; b = TypeOf(v) != NumType.Float && _p.Lines.SelectMany(l => l.Stmts).OfType<ForStmt>().Where(f => f.Var == v).All(f => R(f.To).Signed && (f.Step == null || R(f.Step).Signed) || _p.Types.ContainsKey(v) || v.EndsWith('%') || _p.AllType is "INT" or "BYTE"); return _loopInt[v] = b; }
    int ForCount(string v) => _p.Lines.SelectMany(l => l.Stmts).OfType<ForStmt>().Count(f => f.Var == v);
    /// <summary>Same limit and step in every FOR using this variable: they can be compiled in as constants.</summary>
    (int? To, int? Step) LoopConst(string v) { var fs = _p.Lines.SelectMany(l => l.Stmts).OfType<ForStmt>().Where(f => f.Var == v).ToList(); int? Same(Func<ForStmt, int?> g) { var a = g(fs[0]); return a != null && fs.All(f => g(f) == a) ? a : null; } return (Same(f => ConstInt(f.To)), Same(f => f.Step == null ? 1 : ConstInt(f.Step))); }
    void Slots(string v, bool isInt) { if (_vars.Add("for " + v)) { string c = Clean(v); if (isInt) { _bss.Add(($"t_{c}", 2)); _bss.Add(($"i_{c}", 2)); } else _bss.Add(($"l_{c}", 15)); if (ForCount(v) > 1) _bss.Add(($"j_{c}", 2)); } }
    void For(ForStmt f, SourceLine ln)
    {
        if (f.Var.EndsWith('$')) throw Err("FOR needs a numeric variable"); if (UdgBlock(f)) return; bool li = LoopInt(f.Var); Slots(f.Var, li); string c = Clean(f.Var), v = Var(f.Var), body = New("fb"), skip = SkipLabel(f.Var); var (kt, ks) = LoopConst(f.Var); if (!li && TypeOf(f.Var) != NumType.Float) throw Err($"FOR {f.Var} has a fractional limit or step but {f.Var} is declared as an integer");
        if (li)
        {
            Store(new VarExpr(f.Var), _ => GenAssignInt(f.From)); if (kt == null) { GenAssignInt(f.To); E($"LD (t_{c}),HL"); } if (ks == null) { if (f.Step == null) E("LD HL,1"); else GenAssignInt(f.Step); E($"LD (i_{c}),HL"); }
            int? cf = ConstInt(f.From), ct = ConstInt(f.To), cs = f.Step == null ? 1 : ConstInt(f.Step); if (!(cf is int a && ct is int b && cs is int st && (st >= 0 ? a <= b : a >= b))) LoopTest(f.Var, kt, ks, skip, false);
        }
        else { string l = $"l_{c}"; GenFloat(f.From); GenFloat(f.To); if (f.Step == null) GenFloat(new NumExpr(1)); else GenFloat(f.Step); E($"LD HL,{l}+10"); E("CALL rt_popf"); E($"LD HL,{l}+5"); E("CALL rt_popf"); E($"LD HL,{l}"); E("CALL rt_popf"); CopyLoop(l, v); E($"LD HL,{l}"); E("CALL rt_forf"); E($"JP C,{skip}"); }
        if (ForCount(f.Var) > 1) { E($"LD HL,{body}"); E($"LD (j_{c}),HL"); } L(body); if (!_loops.TryGetValue(f.Var, out var ls)) _loops[f.Var] = ls = new(); ls.Add((_line, _stmt, body, f));
    }
    void CopyLoop(string from, string to) { E($"LD HL,{from}"); E($"LD DE,{to}"); E("LD BC,5"); E("LDIR"); }
    void LoopTest(string v, int? to, int? step, string label, bool whenRunning)
    {
        // Leaves the loop when value > limit (or < limit for a negative step).
        string c = Clean(v); void Limit(string r) => E(to is int t ? $"LD {r},{t & 0xFFFF}" : $"LD {r},(t_{c})"); void Val(string r) { if (TypeOf(v) == NumType.Byte) { E($"LD A,({Var(v)})"); E($"LD {r[1]},A"); E($"LD {r[0]},0"); } else E($"LD {r},({Var(v)})"); }
        void Test(bool up) { if (up) { Limit("HL"); Val("DE"); } else { Val("HL"); Limit("DE"); } bool pos = R(new VarExpr(v)).Lo >= 0 && (to is >= 0 || false); if (pos) { E("OR A"); E("SBC HL,DE"); } else E("CALL rt_lts"); E($"JP {(whenRunning ? "NC" : "C")},{label}"); }
        if (step is int s) { Test(s >= 0); return; } string dn = New(), end = New(); E($"LD A,(i_{c}+1)"); E("RLA"); E($"JR C,{dn}"); Test(true); E($"JR {end}"); L(dn); Test(false); L(end);
    }
    string SkipLabel(string v)
    {
        for (int i = _line; i < _p.Lines.Count; i++) { var st = _p.Lines[i].Stmts; for (int k = i == _line ? _stmt + 1 : 0; k < st.Count; k++) if (st[k] is NextStmt n && n.Var == v) return $"nx{i}_{k}"; } E("; no matching NEXT"); var l = New(); var o = New(); E($"JR {o}"); L(l); E("RST $08"); E("DEFB $11"); L(o); return l;
    }
    void Next(NextStmt n)
    {
        if (!_loops.TryGetValue(n.Var, out var ls)) { if (ForCount(n.Var) == 0) throw Err($"NEXT {n.Var} without FOR"); throw Err($"NEXT {n.Var} comes before its FOR statement"); } bool li = LoopInt(n.Var); string c = Clean(n.Var), v = Var(n.Var); var (kt, ks) = LoopConst(n.Var); bool multi = ForCount(n.Var) > 1; if (_o.BreakChecks) E("CALL rt_brk"); string done = $"nx{_line}_{_stmt}";
        if (li)
        {
            GenInt(new VarExpr(n.Var)); if (ks is int s) { if (Math.Abs(s) <= 3) for (int i = 0; i < Math.Abs(s); i++) E(s > 0 ? "INC HL" : "DEC HL"); else { E($"LD DE,{s & 0xFFFF}"); E("ADD HL,DE"); } } else { E($"LD DE,(i_{c})"); E("ADD HL,DE"); }
            if (TypeOf(n.Var) == NumType.Byte) { E("LD A,L"); E($"LD ({v}),A"); } else E($"LD ({v}),HL"); if (!multi) LoopTest(n.Var, kt, ks, ls[0].Label, true); else { LoopTest(n.Var, kt, ks, done, false); E($"LD HL,(j_{c})"); E("JP (HL)"); }
        }
        else { string l = $"l_{c}"; CopyLoop(v, l); E($"LD HL,{l}"); E("CALL rt_nxtf"); E("PUSH AF"); CopyLoop(l, v); E("POP AF"); if (!multi) E($"JP NC,{ls[0].Label}"); else { E($"JR C,{done}"); E($"LD HL,(j_{c})"); E("JP (HL)"); } }
        L(done);
    }
    /// <summary>Recognises FOR i=a TO b: READ x: POKE address+i,x: NEXT i with byte DATA and copies the block with LDIR.</summary>
    bool UdgBlock(ForStmt f)
    {
        if (!_bytes || ForCount(f.Var) == 0 || f.Step != null && ConstInt(f.Step) != 1 || ConstInt(f.From) is not int a || ConstInt(f.To) is not int b || b < a || b - a > 4096 || a < 0) return false; var seq = new List<(int L, int S, Stmt St)>(); for (int i = _line; i < _p.Lines.Count && seq.Count < 3; i++) { if (i > _line && _p.Lines[i].Label != null) return false; for (int k = i == _line ? _stmt + 1 : 0; k < _p.Lines[i].Stmts.Count && seq.Count < 3; k++) if (_p.Lines[i].Stmts[k] is not RemStmt) seq.Add((i, k, _p.Lines[i].Stmts[k])); }
        if (seq.Count < 3 || seq[0].St is not ReadStmt { Targets: { Count: 1 } t } || t[0] is not VarExpr x || seq[1].St is not SimpleStmt { Name: "POKE" } pk || seq[2].St is not NextStmt nx || nx.Var != f.Var || pk.Args[1] is not VarExpr y || y.Name != x.Name || x.Name == f.Var) return false; if (JumpsInto(seq[0].L, seq[2].L)) return false;
        Expr? bas = pk.Args[0] switch { BinExpr { Op: "+" } p when p.B is VarExpr v && v.Name == f.Var => p.A, BinExpr { Op: "+" } p when p.A is VarExpr v && v.Name == f.Var => p.B, VarExpr v when v.Name == f.Var => new NumExpr(0), _ => null }; if (bas == null) return false; bool uses = false; TypeInference.Walk(bas, e => { if (e is VarExpr v && (v.Name == f.Var || v.Name == x.Name)) uses = true; }); if (uses || !Pure(bas)) return false;
        int n = b - a + 1; GenWord(bas); if (a != 0) { E($"LD DE,{a}"); E("ADD HL,DE"); } E($"LD BC,{n}"); E("CALL rt_blk"); E("LD L,A"); E("LD H,0"); Store(x, fl => { if (fl) E("CALL rt_pushi"); }); Store(new VarExpr(f.Var), fl => { if (fl) GenFloat(new NumExpr(b + 1)); else E($"LD HL,{b + 1}"); }); Optimisations.Add($"Line {_bas}: READ/POKE loop replaced by a {n}-byte block copy"); foreach (var q in seq) _p.Lines[q.L].Stmts[q.S] = new RemStmt(Array.Empty<byte>()) { Src = q.St.Src, Line = q.St.Line }; return true;
    }
    bool JumpsInto(int first, int last) { if (first > _line || last > _line) { var hit = false; foreach (var s in _p.Lines.SelectMany(l => l.Stmts)) { var t = s switch { GotoStmt g => g.Target, GosubStmt g => g.Target, RunStmt r => r.Target, _ => null }; if (t == null || t.Label != null) continue; if (ConstInt(t.Number!) is not int n) return true; int k = _p.Lines.FindIndex(l => l.Numbered && l.Number >= n); if (k > _line && k <= last) hit = true; } return hit; } return false; }

    void Dim(DimStmt d)
    {
        var a = Arr(d.Name); int fill = a.IsString ? 32 : 0; if (a.Dims != null) { int n = a.Dims.Aggregate(1, (x, y) => x * y) * a.ElemSize; if (a.Saved) { E($"LD HL,{a.Label}_h"); E($"LD (HL),{a.Rank}"); foreach (int k in a.Dims) { E("INC HL"); E($"LD (HL),{k & 255}"); E("INC HL"); E($"LD (HL),{k >> 8}"); } } E($"LD HL,{a.Label}"); E($"LD (HL),{fill}"); if (n > 1) { E($"LD DE,{a.Label}+1"); E($"LD BC,{n - 1}"); E("LDIR"); } return; }
        for (int i = 0; i < d.Dims.Count; i++) { GenIdx(d.Dims[i]); E($"LD ({a.Label}_d{i}),HL"); if (i > 0) { E("POP DE"); E("CALL rt_mul"); } E("PUSH HL"); } E("POP HL"); if (a.ElemSize == 2) E("ADD HL,HL"); else if (a.ElemSize == 5) { E("LD D,H"); E("LD E,L"); E("ADD HL,HL"); E("ADD HL,HL"); E("ADD HL,DE"); }
        E("LD B,H"); E("LD C,L"); var nz = New(); E($"LD HL,({a.Label})"); E("LD A,H"); E("OR L"); E($"JR Z,{nz}"); for (int i = 0; i < 3; i++) E("DEC HL"); E("LD (HL),0"); E("DEC HL"); E("LD (HL),0"); L(nz); E($"LD HL,{a.Label}"); E("PUSH BC"); E("LD DE,0"); E("CALL rt_alloc"); E($"LD ({a.Label}),HL"); E("POP BC"); var lp = New(); L(lp); E($"LD (HL),{fill}"); E("INC HL"); E("DEC BC"); E("LD A,B"); E("OR C"); E($"JR NZ,{lp}");
    }
    void Read(Expr t)
    {
        if (!_general) { if (t.IsString) throw Err("There is no string DATA to read"); string r = _bytes ? "CALL rt_rdb" : "CALL rt_rdw"; if (t is IndexExpr) Store(t, f => { E(r); if (f) E("CALL rt_pushi"); }); else { E(r); Store(t, f => { if (f) E("CALL rt_pushi"); }); } return; }
        if (t.IsString) StoreStr(t, () => E("CALL rt_read")); else Store(t, f => { E("CALL rt_read"); if (!f) E("CALL rt_popi"); });
    }
    void Graphics(GraphicsStmt g)
    {
        E("CALL rt_tmps"); if (g.Colours.Count > 0) { E("LD A,2"); E("CALL $1601"); foreach (var c in g.Colours) PrintItem(c); } bool ints = g.Args.All(CanInt);
        switch (g.Name)
        {
            case "PLOT": if (ints) { GenByte(g.Args[0]); E("PUSH AF"); GenByte(g.Args[1]); E("POP BC"); E("LD C,B"); E("LD B,A"); E("CALL $22E5"); } else { GenFloat(g.Args[0]); GenFloat(g.Args[1]); E("CALL $2307"); E("CALL $22E5"); } break;
            case "DRAW": if (g.Args.Count == 3) { foreach (var a in g.Args) GenFloat(a); E("CALL $2394"); } else if (ints) { GenPair(g.Args[0], g.Args[1]); E("CALL rt_draw"); } else { GenFloat(g.Args[0]); GenFloat(g.Args[1]); E("CALL $24B7"); } break;
            case "CIRCLE": foreach (var a in g.Args) GenFloat(a); E("CALL $232D"); break;
        }
        if (g.Colours.Count > 0) E("CALL $0D4D");
    }
    void Need128(string what) { if (!_hw.HasPort7FFD) throw Err($"{what} needs a 128K model (128k, plus2, plus2a, plus2b or plus3)"); }
    void Simple(SimpleStmt s)
    {
        var a = s.Args; switch (s.Name)
        {
            case "POKE": if (ConstInt(a[0]) is int pa) { PokeByte(a[1]); E($"LD ({pa & 0xFFFF}),A"); } else if (ConstInt(a[1]) is int pv) { GenWord(a[0]); E($"LD (HL),{pv & 255}"); } else { GenWord(a[0]); E("PUSH HL"); PokeByte(a[1]); E("POP HL"); E("LD (HL),A"); } return;
            case "OUT": GenWord(a[0]); E("PUSH HL"); GenByte(a[1]); E("POP BC"); E("OUT (C),A"); return;
            case "BEEP": GenFloat(a[0]); GenFloat(a[1]); E("CALL $03F8"); return; case "PAUSE": GenWord(a[0]); E("LD B,H"); E("LD C,L"); E("CALL $1F3D"); return;
            case "CLS": E("CALL $0D6B"); return; case "COPY": E("CALL $0EAC"); return; case "NEW": E("JP $11B7"); return; case "STOP": E("RST $08"); E("DEFB $08"); return; case "RETURN": E("RET"); return;
            case "RANDOMIZE": if (a.Count == 0) { E("LD HL,($5C78)"); E("LD ($5C76),HL"); return; } GenWord(a[0]); { var z = New(); E("LD A,H"); E("OR L"); E($"JR NZ,{z}"); E("LD HL,($5C78)"); L(z); E("LD ($5C76),HL"); } return;
            case "CLEAR": if (a.Count > 0) { GenWord(a[0]); E("LD ($5CB2),HL"); } E("LD SP,(bs_sp)"); { var r = New(); E($"LD HL,{r}"); E("JP restart1"); _runAt = true; L(r); E("CALL $0D6B"); } return;
            case "OPEN #": GenFloat(a[0]); GenStr(a[1]); E("CALL $1736"); return; case "CLOSE #": GenFloat(a[0]); E("CALL $16E5"); return;
            case "SPECTRUM": Need128("SPECTRUM"); E("LD A,$30"); E("LD ($5B5C),A"); E("LD BC,$7FFD"); E("OUT (C),A"); return;
            case "BANK": Need128("BANK"); if (ConstInt(a[0]) is int bk && bk is < 0 or > 7) throw Err("BANK must be 0 to 7"); GenByte(a[0]); E("CALL rt_page"); return;
            case "FLIP": Need128("FLIP"); if (a.Count == 0) { E("CALL rt_flip"); return; } GenByte(a[0]); { var z = New(); E("OR A"); E($"JR Z,{z}"); E("LD A,8"); L(z); } E("CALL rt_flip0"); return;
            case "PLAY": Play(a); return;
            case "ERASE": Disk(s.Name); GenStr(a[0]); E("CALL rt_dosnm"); E("CALL rt_erase"); return; case "MOVE": Disk(s.Name); GenStr(a[1]); GenStr(a[0]); E("CALL rt_move"); return; case "CAT": Disk(s.Name); if (a.Count == 0) GenStr(new StrExpr("*.*"u8.ToArray())); else if (a[0].IsString) GenStr(a[0]); else throw Err("Microdrive CAT is not supported"); E("CALL rt_dosnm"); E("CALL rt_cat"); return;
            case "FORMAT": throw Err("FORMAT cannot be compiled: format disks from BASIC or with the Media Toolkit"); case "CONTINUE": throw Err("CONTINUE only makes sense at the keyboard and cannot be compiled"); case "LIST": case "LLIST": Warn($"{s.Name} is ignored: a compiled program has no listing"); return;
        }
        throw Err($"{s.Name} is not supported");
    }
    void PokeByte(Expr e) { if (ConstInt(e) is int c) { if (c is < -255 or > 255) throw Err($"{c} is out of range"); E($"LD A,{c & 255}"); return; } if (CanInt(e)) { GenInt(e); E(R(e).Within(-255, 255) ? "LD A,L" : "CALL rt_poki"); return; } GenFloat(e); E("CALL rt_pokb"); }
    void Disk(string w) { if (!_hw.HasFloppy) throw Err($"{w} needs +3DOS, so compile for plus3 (Microdrive commands are not supported)"); }
    void Play(List<Expr> a)
    {
        Need128("PLAY"); if (a.Count > 3) Warn("Only the first three PLAY channels are used (MIDI is not supported)"); var ch = new List<string>(); foreach (var e in a.Take(3)) { byte[]? b = Konst(e); if (b == null) throw Err("PLAY needs strings whose contents never change, because tunes are compiled ahead of time"); ch.Add(Compat.Latin1.GetString(b)); } string l = New("tune"); byte[] t; try { t = PlayCompiler.Compile(ch, _hw.CpuHz); } catch (FormatException x) { throw Err("PLAY: " + x.Message); } _data.Add($"{l}:"); for (int i = 0; i < t.Length; i += 16) _data.Add(" " + Bytes(t.Skip(i).Take(16))); E($"LD HL,{l}"); E("CALL rt_play"); Optimisations.Add($"Line {_bas}: tune compiled to {t.Length} bytes");
    }
    byte[]? Konst(Expr e) => Fold(e) switch { StrExpr s => s.Bytes, VarExpr v when _constStr.TryGetValue(v.Name, out var b) => b, BinExpr { Op: "+" } b when Konst(b.A) is { } x && Konst(b.B) is { } y => x.Concat(y).ToArray(), _ => null };

    void Tape(TapeStmt t)
    {
        if (t.Kind == "PROGRAM") throw Err(t.Command == "LOAD" ? "LOAD of a BASIC program cannot be compiled: use LOAD ... CODE" : $"{t.Command} of the program itself cannot be compiled"); if (t.Command == "MERGE") throw Err("MERGE cannot be compiled"); bool save = t.Command == "SAVE"; bool disk = _hw.HasFloppy && !(t.Name is StrExpr s && s.Bytes.Length > 1 && (s.Bytes[0] | 32) == 't' && s.Bytes[1] == ':');
        if (disk && t.Command == "VERIFY") { Warn("VERIFY does nothing with disk files"); return; } /* The ROM keeps its place in the loader's own statement here, and needs it when the program ends. */ if (!disk) { E("LD HL,($5C74)"); E("PUSH HL"); E($"LD A,{(save ? 0 : t.Command == "LOAD" ? 1 : 2)}"); E("LD ($5C74),A"); } var nm = t.Name is StrExpr z && z.Bytes.Length > 1 && z.Bytes[1] == ':' && (z.Bytes[0] | 32) == 't' ? new StrExpr(z.Bytes[2..]) : t.Name;
        int type = 3; string len, st, p2 = "$8000"; var pre = new List<Expr>();
        if (t.Kind == "SCREEN$") { len = "6912"; st = "16384"; } else if (t.Kind == "DATA") { var a = Arr(t.Array!); type = a.IsString ? 2 : 1; len = (1 + 2 * a.Rank + a.Dims!.Aggregate(1, (x, y) => x * y) * a.ElemSize).ToString(); st = a.Label + "_h"; } else { if (save && t.Args.Count < 2) throw Err("SAVE ... CODE needs a start address and a length"); len = st = ""; pre = t.Args; }
        foreach (var e in pre) { GenWord(e); E("PUSH HL"); } GenStr(nm);
        if (disk) { E("CALL rt_dosnm"); if (save) { E($"LD A,{type}"); E("LD (bs_hdr),A"); } }
        if (pre.Count == 2) { E("POP HL"); E("POP DE"); } else if (pre.Count == 1) { E("LD HL,0"); E("POP DE"); } else if (t.Kind == "CODE") { E("LD HL,0"); E("LD DE,0"); } else { E($"LD HL,{len}"); E($"LD DE,{st}"); }
        E("PUSH DE"); if (type != 3) { int letter = t.Array![0] - 'a' + 1; E($"LD DE,{(type == 1 ? 0x80 | letter : 0xC0 | letter) << 8}"); } E($"LD BC,{p2}");
        if (!disk) { E($"LD A,{type}"); E("CALL rt_hdr"); E("POP HL"); E(type == 3 || save ? "CALL rt_tape" : "CALL rt_loada"); E("POP HL"); E("LD ($5C74),HL"); } else if (save) { E("LD (bs_hdr+11),HL"); E("LD (bs_hdr+13),DE"); E("LD (bs_hdr+15),BC"); E("POP HL"); E("CALL rt_dsave"); } else { E("POP HL"); E("CALL rt_dload"); }
    }
    void DrawAsset(AssetStmt a)
    {
        Asset Get(string n, string kind) => _p.Assets.FirstOrDefault(x => x.Name == n && x.Kind == kind) ?? throw Err($"No {(kind == "TILES" ? "#UDG tile set" : "#" + kind)} called '{n}'"); var x = Get(a.Name, a.Kind); void Paged(int b, Action f) { if (b < 0) { f(); return; } E("LD A,($5B5C)"); E("PUSH AF"); E($"LD A,{b}"); E("CALL rt_page"); f(); E("POP AF"); E("CALL rt_page"); }
        if (a.Kind == "SPRITE") { GenByte(a.Args[0]); E("PUSH AF"); GenByte(a.Args[1]); E("POP DE"); E("LD E,D"); E("LD D,A"); int m = a.Args.Count > 2 ? ConstInt(a.Args[2]) is int k and >= 0 and <= 2 ? k : throw Err("SPRITE mode must be 0 (XOR), 1 (OR) or 2 (copy)") : 0; Paged(x.Bank, () => { E($"LD HL,as_{x.Name}"); E($"LD A,{(m == 0 ? "$AE" : m == 1 ? "$B6" : "0")}"); E("CALL rt_sprite"); }); return; }
        var t = Get(a.Ref, "TILES"); if (t.Bank != x.Bank && t.Bank >= 0 && x.Bank >= 0) throw Err("The map and its tiles must be in the same bank"); GenByte(a.Args[0]); E("PUSH AF"); GenByte(a.Args[1]); E("POP BC"); E("LD C,B"); E("LD B,A"); Paged(Math.Max(x.Bank, t.Bank), () => { E($"LD HL,as_{x.Name}"); E($"LD DE,as_{t.Name}"); E("CALL rt_map"); });
    }

    // ------------------------------------------------------------------ tables and final layout
    void Tables()
    {
        if (_usesData)
        {
            _out = _tail; var thunk = new List<(string, Expr)>(); _data.Add("data_start:"); int k = 0; foreach (var (_, _, d, _) in _dataLines) { _data.Add($"dat{k++}:"); if (!_general) { var v = d.Items.Select(i => (int)((NumExpr)Fold(i)).Value).ToList(); for (int i = 0; i < v.Count; i += 16) _data.Add((_bytes ? " DEFB " : " DEFW ") + string.Join(",", v.Skip(i).Take(16).Select(x => x & 0xFFFF))); continue; } foreach (var it in d.Items) switch (Fold(it)) { case NumExpr n when n.Value == Math.Floor(n.Value) && n.Value is >= 0 and <= 255: _data.Add($" DEFB 4,{(int)n.Value}"); break; case NumExpr n when n.Value == Math.Floor(n.Value) && n.Value is >= -32768 and <= 32767: _data.Add($" DEFB 1\n DEFW {(int)n.Value & 0xFFFF}"); break; case NumExpr n: _data.Add(" " + Bytes(SpectrumFloat.Encode(n.Value).Prepend((byte)0))); break; case StrExpr s: _data.Add($" DEFB 2\n DEFW {s.Bytes.Length}"); if (s.Bytes.Length > 0) _data.Add(" " + Bytes(s.Bytes)); break; case var e: { var l = New("th"); _data.Add($" DEFB 3\n DEFW {l}"); _src = d.Src; _bas = d.Line; L(l); if (e.IsString) GenStr(e); else GenFloat(e); E("RET"); break; } } }
            _data.Add("data_end:"); if (_general) _data.Add(" DEFB 255"); _out = _code; if (_dataTab) { _data.Add("datatab:"); k = 0; foreach (var (n, _, _, l) in _dataLines) { if (l.Numbered) _data.Add($" DEFW {n},dat{k}"); k++; } _data.Add(" DEFW $FFFF,data_end"); }
        }
        if (_lineTab) { _data.Add("linetab:"); for (int i = 0; i < _p.Lines.Count; i++) if (_p.Lines[i].Numbered) _data.Add($" DEFW {_p.Lines[i].Number},L{i}"); _data.Add($" DEFW $FFFF,L{_p.Lines.Count}"); }
    }
    string Assemble(int org)
    {
        var o = new List<string> { "; Generated by ZXSpec-C", $"; Target: {_hw.DisplayName}", $" ORG {org}", "start:" }; var fonts = _p.Assets.Where(a => a.Kind == "FONT").ToList(); bool standalone = _o.Format == "rom";
        if (!standalone) o.AddRange(new[] { " EXX", " PUSH HL", " EXX" }); o.Add(" LD (bs_sp),SP"); foreach (var f in fonts) { o.Add($" LD HL,as_udg_{f.Name}"); if (standalone) o.Add($" LD DE,{_hw.UdgBase + f.Width * 8}"); else { o.Add(" LD DE,($5C7B)"); if (f.Width > 0) { o.Add($" LD HL,{f.Width * 8}"); o.Add(" ADD HL,DE"); o.Add(" EX DE,HL"); o.Add($" LD HL,as_udg_{f.Name}"); } } o.Add($" LD BC,{f.Data.Length}"); o.Add(" LDIR"); }
        o.Add("restart:"); if (_runAt) { o.Add(" LD HL,main"); o.Add("restart1:"); o.Add(" PUSH HL"); } int body = o.Count; o.Add("main:"); o.AddRange(Peephole(_code)); o.Add("; end of program"); if (standalone) { o.Add("halt_end:"); o.Add(" JR halt_end"); } else o.AddRange(new[] { " LD SP,(bs_sp)", " EXX", " POP HL", " EXX", " LD IY,$5C3A", " EI", " LD BC,0", " RET" }); o.AddRange(Peephole(_tail));
        var (lib, vars) = RuntimeLibrary.Link(o.Concat(_data)); if (_usesData && !vars.Contains("bs_data")) vars.Add("bs_data"); bool heap = vars.Contains("bs_heap"); var bss = new List<(string, int)> { }; if (!vars.Contains("bs_sp")) vars.Insert(0, "bs_sp"); vars.Remove("bs_sp"); bss.Add(("bs_sp", 2)); bss.AddRange(vars.Select(v => (v, RuntimeLibrary.Variables[v]))); bss.AddRange(_bss); int total = bss.Sum(b => b.Item2);
        var init = new List<string>(); if (total > 2) { init.Add(" LD HL,bss_start+2"); if (total > 3) { init.Add(" LD DE,bss_start+3"); init.Add($" LD BC,{total - 3}"); init.Add(" LD (HL),0"); init.Add(" LDIR"); } else init.Add(" LD (HL),0"); } if (heap) { init.Add(" LD HL,heap_start"); init.Add(" LD (bs_heap),HL"); } if (_usesData) { init.Add(" LD HL,data_start"); init.Add(" LD (bs_data),HL"); } if (_runAt) init.Add(" RET"); o.InsertRange(body, init);
        if (lib.Count > 0) { o.Add("; ---- runtime library ----"); foreach (var l in lib) o.AddRange((standalone ? NoRomErrors(l) : l).Split('\n')); } if (_strings.Count + _floats.Count > 0) o.Add("; ---- constants ----"); foreach (var (h, l) in _strings) { var b = Compat.FromHex(h); if (b.Length == 0) continue; o.Add($"{l}: ; \"{new string(b.Select(c => c is >= 32 and < 127 ? (char)c : '.').ToArray())}\""); for (int i = 0; i < b.Length; i += 24) o.Add(" " + Bytes(b.Skip(i).Take(24))); } foreach (var (h, l) in _floats) { o.Add($"{l}: ; {SpectrumFloat.Decode(Compat.FromHex(h)).ToString("G9", CultureInfo.InvariantCulture)}"); o.Add(" " + Bytes(Compat.FromHex(h))); } if (_data.Count > 0) { o.Add("; ---- tables ----"); o.AddRange(_data); }
        void Blob(string l, byte[] d) { o.Add($"{l}:"); for (int i = 0; i < d.Length; i += 16) o.Add(" " + Bytes(d.Skip(i).Take(16))); } foreach (var a in _p.Assets.Where(a => a.Bank < 0)) { o.Add($"; #{a.Kind} {a.Name} {a.Info}"); Blob(a.Kind == "FONT" ? "as_udg_" + a.Name : "as_" + a.Name, a.Data); }
        o.Add("prog_end:"); o.Add("; ---- variables (not saved in the file) ----"); o.Add("bss_start EQU prog_end"); int off = 0; foreach (var (l, n) in bss) { o.Add($"{l} EQU bss_start+{off} ; {n}"); off += n; } o.Add($"heap_start EQU bss_start+{off}"); o.Add($"heap_end EQU {HeapEnd}");
        foreach (int bk in _p.Assets.Where(a => a.Bank >= 0).Select(a => a.Bank).Concat(_p.BankAsm.Select(b => b.Bank)).Distinct().OrderBy(x => x)) { o.Add($"; ==== RAM bank {bk} ===="); o.Add($" BANK {bk}"); o.Add(" ORG $C000"); foreach (var b in _p.BankAsm.Where(b => b.Bank == bk)) o.AddRange(b.Lines.Select(l => l.TrimEnd())); foreach (var a in _p.Assets.Where(a => a.Bank == bk)) { if (a.Kind == "FONT") { _src = a.Src; throw Err("UDG characters must be in main memory: put them before #BANK"); } o.Add($"; #{a.Kind} {a.Name} {a.Info}"); Blob("as_" + a.Name, a.Data); } } if (_p.Assets.Any(a => a.Bank >= 0) || _p.BankAsm.Count > 0) o.Add(" BANK 255"); return string.Join("\n", o.SelectMany(l => l.Split('\n')));
    }
    /// <summary>In a cartridge there is no ROM to report errors, so error exits stop the program instead.</summary>
    static string NoRomErrors(string l) => System.Text.RegularExpressions.Regex.Replace(l, @" RST \$08\n DEFB \$[0-9A-F]+", " JP halt_end").Replace("$1E9F", "halt_end");
    /// <summary>Removes loads that immediately follow a store of the same value, and jumps to the next line.</summary>
    static List<string> Peephole(List<string> c)
    {
        var o = new List<string>(); foreach (var l in c) { int p = o.Count - 1; while (p >= 0 && o[p].StartsWith(';')) p--; if (p >= 0) { var a = o[p]; if (a.StartsWith(" LD (v_") && a.EndsWith("),HL") && l == " LD HL," + a[4..^3]) continue; if (l == " POP HL" && a == " PUSH HL") { o.RemoveAt(p); continue; } } if (l.EndsWith(':') && p >= 0 && (o[p] == " JP " + l[..^1] || o[p] == " JR " + l[..^1])) o.RemoveAt(p); o.Add(l); } return o;
    }
}

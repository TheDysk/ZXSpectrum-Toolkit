using System.Text;
using ZXSpec.Core.Basic;
using ZXSpec.Core.Compiler;
using ZXSpec.Core.Cpu;
using ZXSpec.Core.Formats;
using ZXSpec.Core.Graphics;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Decompiler;

/// <summary>BASIC rebuilt from a compiled program. Verified means that compiling it again gives exactly the same code.</summary>
public sealed record RebuiltBasic(string Text, bool Verified, int Statements, int Unknown, List<string> Notes, CompileOptions Options);

/// <summary>
/// Rebuilds the BASIC of programs made by this compiler. The machine code is followed instruction pattern by pattern, keeping
/// track of what each register and stack holds as an expression, so that a store, a print or a jump turns back into a statement.
/// The patterns mirror CodeGenerator.cs: when that changes, change this too. The result is compiled again to check it.
/// Names of variables, comments and the original line breaks are not in the machine code, so new ones are made up.
/// </summary>
public sealed class BasicRebuilder
{
    // ---- values that only exist while rebuilding ----
    /// <summary>A constant multiple, built up by ADD HL,HL and ADD HL,DE.</summary>
    sealed record Times(Expr E, int K) : Expr { public override bool IsString => false; }
    /// <summary>A checked array subscript: E is the subscript as written, Dim the size it was checked against.</summary>
    sealed record Sub(Expr E, Expr Dim) : Expr { public override bool IsString => false; }
    /// <summary>Marks a value that comes from READ, INPUT or a block copy rather than an expression.</summary>
    sealed record Mark(string Kind, bool Str = false) : Expr { public override bool IsString => Str; }
    /// <summary>Element number inside an array with constant subscripts, worked out once the sizes are known.</summary>
    sealed record Fixed(int Offset, bool Row) : Expr { public override bool IsString => false; }
    /// <summary>A value that has just been swapped by EX DE,HL, which tells ">" from "&lt;".</summary>
    sealed class Unknown : Exception { public Unknown(string m) : base(m) { } }

    // ---- the program as recovered so far ----
    abstract record Ir(int Pc); sealed record IrStmt(int Pc, Stmt S) : Ir(Pc); sealed record IrIf(int Pc, Expr Cond, int Target) : Ir(Pc);
    sealed record IrJump(int Pc, string Kind, int Target) : Ir(Pc); sealed record IrStore(int Pc, int Addr, char Type, Expr Value) : Ir(Pc);
    /// <summary>End of a whole-number loop. Body is where it jumps back to, or -1 when the address comes from Slot.</summary>
    sealed record IrNext(int Pc, int Var, Expr Limit, Expr Step, int Body, int Slot, int End) : Ir(Pc);
    sealed record IrFor(int Pc, string Var, Expr From, Expr To, Expr? Step) : Ir(Pc); sealed record IrNextF(int Pc, string Var) : Ir(Pc);
    sealed record IrBlock(int Pc, Expr Base, int Count) : Ir(Pc); sealed record IrAsm(int Pc, int End, string? Why) : Ir(Pc); sealed record IrFill(int Pc, int Addr, List<Expr>? Sizes = null) : Ir(Pc);
    sealed record Test(Expr Cond, bool When, int Target, int Start, int Next, int Begin);

    readonly byte[] _c; readonly int _org, _end; readonly IReadOnlyDictionary<int, byte[]> _banks; readonly Dictionary<string, int> _rt; readonly List<Ir> _ir = new(); readonly List<string> _notes = new();
    int _pc, _bss, _heap, _dataStart = -1, _dataPtr = -1, _main, _bodyEnd, _restart = -1, _restart1 = -1, _start; bool _break, _debug;
    Expr? _hl, _de, _bc, _a; bool _deImm, _swap; readonly Stack<object> _st = new(); readonly Stack<Expr> _f = new(); readonly List<Test> _tests = new(); List<PrintItem>? _print; bool _printEnd, _input;
    readonly SortedDictionary<int, char> _vars = new(); readonly SortedDictionary<int, Arr> _arr = new(); readonly HashSet<int> _pointers = new(), _targets = new(), _asmTargets = new(), _slots = new(); readonly SortedDictionary<int, (string Kind, int Bank, int Mate)> _assets = new(); readonly Dictionary<int, Fn> _fns = new(); readonly HashSet<int> _dataRefs = new(); readonly Dictionary<int, int> _lineNumbers = new(); readonly List<string> _fonts = new();
    sealed class Arr { public int Total, Size = 1, Rank; public bool Str, Dynamic; public Dictionary<int, int> Dims = new(); }
    sealed class Fn { public string Name = ""; public List<int> Params = new(); public Expr? Body; }

    BasicRebuilder(byte[] code, int org, IReadOnlyDictionary<int, byte[]>? banks) { _c = code; _org = org; _end = org + code.Length; _banks = banks ?? new Dictionary<int, byte[]>(); _rt = RuntimeMatcher.Find(code, org); }

    /// <summary>True if the code starts the way every program from this compiler does.</summary>
    public static bool IsOurs(byte[] c, int org) => c.Length > 20 && c[0] == 0xD9 && c[1] == 0xE5 && c[2] == 0xD9 && c[3] == 0xED && c[4] == 0x73 && (c[5] | c[6] << 8) is var s && s >= org + 20 && s <= org + c.Length + 2;

    /// <summary>Looks for a compiled program in a file and rebuilds it. Returns null when there is none.</summary>
    public static RebuiltBasic? FromDocument(MediaDocument d, HardwareProfile? model = null)
    {
        if (d.Container is { } c)
        {
            foreach (var f in c.Files.Where(f => f.Type == MediaFileType.Bytes && IsOurs(f.Data, f.Start)))
            {
                var banks = new Dictionary<int, byte[]>(); var img = MemoryImage.From(d, HardwareProfile.Get(SpectrumModel.Spectrum128K)); foreach (var (s, n) in img.Loaded.Where(l => l.Start.Bank >= 0)) banks[s.Bank] = img.State.Banks[s.Bank][..n];
                if (f.Start >= 0xC000) banks.Clear(); var notes = new List<string>(); var pr = c.Files.FirstOrDefault(x => x.Type == MediaFileType.Program); string extra = (pr == null ? "" : Rems(pr.Data)) + Blocks(c.Files.Skip(c.Files.IndexOf(f) + 1 + banks.Count), notes); var rb = Run(f.Data, f.Start, banks.Count > 0 ? banks : null, model, f.Name, extra); rb.Notes.AddRange(notes); return rb;
            }
            return null;
        }
        if (d.Snapshot is { } st)
        {
            // A snapshot does not say where the code ends, so take everything up to the variables it names.
            for (int a = 0x5E00; a < 0xFF00; a++) { if (st.Read(a) != 0xD9 || st.Read(a + 1) != 0xE5) continue; int s = st.ReadWord(a + 5); if (s <= a || s > 0xFFF0) continue; var code = st.ReadRange(a, s - a); if (!IsOurs(code, a)) continue; Dictionary<int, byte[]>? banks = null; if (st.Profile.HasPort7FFD) { banks = new(); for (int b = 0; b < 8; b++) if (b is not (2 or 5) && st.Banks[b].Any(x => x != 0)) { int n = 0x4000; while (n > 0 && st.Banks[b][n - 1] == 0) n--; banks[b] = st.Banks[b][..n]; } } return Run(code, a, banks, model ?? st.Profile, "", Rems(BasicCompiler.BasicFromSnapshot(st))); }
        }
        return null;
    }

    /// <summary>REM lines that the compiler kept beside its loader. They come first and are numbered 0, so that no GO TO can land on them.</summary>
    static string Rems(byte[] program)
    {
        var s = new StringBuilder(); int at = EmbeddedCode.Prog, n = 0; bool lead = true; foreach (var l in BasicTokenizer.Split(program, true)) { bool rem = l.Body.Length > 1 && l.Body[0] == 0xEA; if (!rem) lead = false; else if (l.Body.Skip(1).Any(b => b != 32)) { if (!lead) s.Append($"#ADDRESS {at + 5}\n"); s.Append($"0 REM {{0x{Compat.ToHex(l.Body[1..])}}}\n"); n++; } else lead = false; at += l.Body.Length + 5; } return n > 1 ? "#STORED_ORDER\n" + s : s.ToString();
    }
    /// <summary>Files after the program, which it loads when it runs.</summary>
    static string Blocks(IEnumerable<MediaFile> files, List<string> notes)
    {
        var s = new StringBuilder(); foreach (var f in files) { if (f.Type != MediaFileType.Bytes) { notes.Add($"The tape also holds \"{f.Name.Trim()}\" ({f.TypeName}), which is not in this listing"); continue; } if (f.Data.Length <= 2048) { s.Append($"#BLOCK {f.Name.Trim().Replace(",", "")},{f.Start}\n"); for (int i = 0; i < f.Data.Length; i += 32) s.Append(Compat.ToHex(f.Data.Skip(i).Take(32).ToArray())).Append('\n'); s.Append("#END\n"); } else { s.Append($"#RESERVE {f.Start},{Math.Min(f.Data.Length, 65536 - f.Start)}\n"); notes.Add($"The program loads \"{f.Name.Trim()}\" ({f.Data.Length:N0} bytes at {f.Start}). Extract it and put it back with #BLOCK name,{f.Start},\"file\""); } } return s.ToString();
    }

    public static RebuiltBasic Run(byte[] code, int org, IReadOnlyDictionary<int, byte[]>? banks = null, HardwareProfile? model = null, string name = "", string extra = "")
    {
        var r = new BasicRebuilder(code, org, banks); r.Header(); r.Body(); var (text, count, bad) = r.Write(); text = extra + text; var opt = new CompileOptions { Org = org, Format = "tap", Name = name.Length > 0 ? name : "program", ModelIsExplicit = true, DebugChecks = r._debug, BreakChecks = r._break };
        // Compile it again with each way of handling numbers until the code matches.
        var models = (model != null ? new[] { model } : Array.Empty<HardwareProfile>()).Concat(HardwareProfile.All.Where(h => h.Id is "48k" or "128k" or "plus3" or "16k")).Where(h => r._banks.Count == 0 || h.HasPort7FFD).Select(h => h.Id).Distinct().ToList(); CompileOptions? best = null; string final = text; var notes = r._notes;
        bool Same(string t, CompileOptions o) { var x = BasicCompiler.Compile(t, o); return x.Success && x.Code.SequenceEqual(code) && x.Banks.All(b => r._banks.TryGetValue(b.Key, out var d) && b.Value.Take(d.Length).SequenceEqual(d) && b.Value.Skip(d.Length).All(z => z == 0)); }
        foreach (var m in models)
        {
            foreach (var math in new[] { MathMode.Auto, MathMode.Integer, MathMode.Float }) { var o = opt with { Model = m, Math = math }; if (Same(text, o)) { best = o; break; } }
            if (best != null) break; var types = r.TypeLines(); var typed = types + text; var o2 = opt with { Model = m }; if (types.Length > 0 && Same(typed, o2)) { best = o2; final = typed; break; }
        }
        if (best == null) { notes.Add(bad > 0 ? $"{bad} part(s) could not be turned back into BASIC and are given as assembly" : "Compiling this BASIC does not give exactly the same code, so check it"); }
        else { string how = (best.Math switch { MathMode.Integer => "\"Prefer 16-bit\" numbers (--math integer)", MathMode.Float => "\"Always 5-byte\" numbers (--math float)", _ => "" }); if (how.Length > 0) notes.Add("Compile it with " + how); if (r._debug) notes.Add("Compiled with debug checks"); }
        string id = (best ?? opt with { Model = models[0] }).Model; var head = new StringBuilder(); head.Append("' BASIC rebuilt from machine code. Variable names and comments are not in the program, so names are made up.\n"); if (id != "48k") head.Append($"#MODEL {id}\n"); if (org != HardwareProfile.Parse(id).DefaultOrg) head.Append($"#ORG {org}\n"); if (r._break && !r._debug) head.Append("#BREAK\n");
        return new(head + final, best != null, count, bad, notes, best ?? opt with { Model = models[0] });
    }

    // ------------------------------------------------------------------ reading bytes and matching patterns
    int B(int a) => a >= _org && a < _end ? _c[a - _org] : -1; int W(int a) => B(a) | B(a + 1) << 8; readonly List<int> _w = new();
    static readonly Dictionary<string, string[]> Tokens = new();
    /// <summary>
    /// Compares the code at an address with a pattern of hex bytes. "ww" captures a word, "bb" a byte, "+b" a relative jump target,
    /// and {name} is the address of a runtime routine. Captures go to _w.
    /// </summary>
    bool M(string pattern, int? at = null)
    {
        if (!Tokens.TryGetValue(pattern, out var t)) Tokens[pattern] = t = pattern.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); int p = at ?? _pc; _w.Clear();
        foreach (var x in t)
        {
            if (x == "ww") { if (p + 1 >= _end) return false; _w.Add(W(p)); p += 2; } else if (x == "bb") { if (p >= _end) return false; _w.Add(B(p++)); } else if (x == "+b") { if (p >= _end) return false; _w.Add(p + 1 + (sbyte)B(p)); p++; }
            else if (x[0] == '{') { if (!_rt.TryGetValue("rt_" + x.Substring(1, x.Length - 2), out int r) || W(p) != r) return false; p += 2; }
            else for (int i = 0; i < x.Length; i += 2) if (B(p++) != Convert.ToInt32(x.Substring(i, 2), 16)) return false;
        }
        _len = p - (at ?? _pc); return true;
    }
    int _len;
    /// <summary>Matches at the current position and moves past it.</summary>
    bool Eat(string pattern) { if (!M(pattern)) return false; _pc += _len; return true; }

    // ------------------------------------------------------------------ start-up code
    void Header()
    {
        _pc = _org; if (!Eat("D9 E5 D9 ED73 ww")) throw new MediaFormatException("This program was not made by ZXSpec-C."); _bss = _w[0]; if (_bss > _end) throw new MediaFormatException("The program is incomplete.");
        // User defined graphics are copied to the UDG area before anything else.
        while (true)
        {
            int save = _pc; if (!Eat("21 ww")) break; int src = _w[0], skip = 0; if (Eat("ED5B 7B5C 21 ww 19 EB 21 ww")) skip = _w[0]; else if (!Eat("ED5B 7B5C")) { _pc = save; break; } if (!Eat("01 ww EDB0")) { _pc = save; break; }
            var art = new List<(PixelArt, byte)>(); for (int i = 0; i < _w[0]; i += 8) art.Add((PixelArt.FromBytes(Slice(src + i, 8), 8, 8), 255)); _fonts.Add(AssetBlocks.Tiles(((char)('a' + skip / 8)).ToString(), art)); _assets[src] = ("FONT", -1, 0);
        }
        _restart = _pc; bool runAt = false; if (M("21 ww E5")) { runAt = true; _main = _w[0]; _pc += 3; _restart1 = _pc; _pc++; } _heap = _bss + 2;
        if (Eat("21 ww 11 ww 01 ww 3600 EDB0")) _heap = _w[0] + _w[2] + 1; else if (Eat("21 ww 3600")) _heap = _w[0] + 1;
        var once = new HashSet<int>(); while (M("21 ww 22 ww") && !once.Contains(_w[1]) && _w[1] >= _bss && _w[1] < _heap && !(runAt == false && _w[0] != _heap && !Reads(_w[1]))) { if (_w[0] != _heap) { _dataStart = _w[0]; _dataPtr = _w[1]; } once.Add(_w[1]); _pc += 6; }
        if (runAt) Eat("C9"); _main = _pc; _start = _pc;
        // The end of the program restores the registers and returns to BASIC.
        for (int a = _main; a < _end; a++) if (M("ED7B ww D9 E1 D9 FD21 3A5C FB 010000 C9", a) && _w[0] == _bss) { _bodyEnd = a; break; } if (_bodyEnd == 0) throw new MediaFormatException("The end of the program was not found."); _tailStart = _bodyEnd + 15;
        Scan();
    }
    int _tailStart; bool Reads(int ptr) => new[] { "rt_rdb", "rt_rdw", "rt_read", "rt_blk" }.Any(n => _rt.TryGetValue(n, out int r) && Enumerable.Range(r, 12).Any(a => W(a) == ptr)); byte[] Slice(int a, int n) { var r = new byte[n]; for (int i = 0; i < n; i++) r[i] = (byte)Math.Max(0, B(a + i)); return r; }

    /// <summary>First look through the code for things that later patterns need to know about: strings, arrays, line numbers.</summary>
    void Scan()
    {
        for (int a = _main; a < _end; a++)
        {
            foreach (var p in new[] { "21 ww CD {pushs}", "21 ww CD {lets}", "21 ww CD {pops}" }) if (M(p, a) && InBss(_w[0])) _vars[_w[0]] = '$';
            if (M("21 ww C5 110000 CD {alloc} 22 ww", a) && _w[0] == _w[1]) { _pointers.Add(_w[0]); _arr[_w[0]] = new Arr { Dynamic = true }; }
            if (M("21 ww 36 bb 11 ww 01 ww EDB0", a) && InBss(_w[0]) && _w[2] == _w[0] + 1) { var x = _arr[_w[0]] = new Arr { Total = _w[3] + 1, Str = _w[1] == 32 }; int h = a; _ = h; }
        }
        // GO TO with a calculated number leaves a table of the original line numbers.
        if (_rt.TryGetValue("rt_goto", out int g)) for (int t = W(g + 2); t + 3 < _end; t += 4) { int n = W(t), l = W(t + 2); if (n == 0xFFFF) break; if (!_lineNumbers.ContainsKey(l)) _lineNumbers[l] = n; else if (_lineNumbers[l] < n) _lineNumbers[l] = n; }
    }
    bool InBss(int a) => a >= _bss + 2 && a < _heap; bool InCode(int a) => a >= _org && a < _end;

    // ------------------------------------------------------------------ expressions
    static NumExpr N(int v) => new(v); static Expr Signed(Expr e) => e is NumExpr { Value: > 32767 and <= 65535 } n ? N((int)n.Value - 65536) : e; static Expr Word(Expr e) => e is NumExpr { Value: < 0 and >= -32768 } n ? N((int)n.Value + 65536) : e;
    static bool Is(Expr? e, int v) => e is NumExpr n && n.Value == v; static BinExpr Bin(string op, Expr a, Expr b) => new(op, a, b);
    Expr Need(Expr? e, string what = "a value") => e ?? throw new Unknown($"{what} was expected"); Expr PopF() => _f.Count > 0 ? _f.Pop() : throw new Unknown("the calculator stack is empty"); object Pop() => _st.Count > 0 ? _st.Pop() : throw new Unknown("the stack is empty"); Expr PopE() => Pop() as Expr ?? throw new Unknown("a number was expected on the stack");
    Expr Var(int a, char type) { if (_fnParams.TryGetValue(a, out var p)) return new VarExpr(p); if (!InBss(a)) throw new Unknown($"{a} is not a variable"); if (!_vars.ContainsKey(a)) _vars[a] = type; return new VarExpr(V(a, type == '$')); }
    static string V(int a, bool str = false) => $"v{a}{(str ? "$" : "")}"; readonly Dictionary<int, string> _fnParams = new();
    /// <summary>Address stored under a name made by V.</summary>
    static int Addr(string n) => int.Parse(n.TrimStart('v', 'a').TrimEnd('$'));

    /// <summary>Splits HL = base of array + offset, or returns null.</summary>
    (int Base, Expr Off)? Element(Expr? e)
    {
        if (e is not BinExpr { Op: "+" } b) return null; if (b.B is NumExpr n && InBss((int)n.Value) && ArrayAt((int)n.Value)) return ((int)n.Value, b.A); if (b.B is VarExpr v && v.Name[0] == 'v' && _pointers.Contains(Addr(v.Name))) return (Addr(v.Name), b.A); return null;
    }
    bool ArrayAt(int a) { if (_arr.ContainsKey(a)) return true; if (_vars.ContainsKey(a)) return false; _arr[a] = new Arr(); return true; }
    /// <summary>Turns an element address back into a(i,j). Size is the bytes per element.</summary>
    IndexExpr Index((int Base, Expr Off) e, int size)
    {
        var a = _arr[e.Base]; a.Size = size; var off = e.Off; if (size > 1) { if (off is Times t && t.K % size == 0) off = t.K == size ? t.E : new Times(t.E, t.K / size); else if (off is NumExpr) { } else throw new Unknown("array element size"); } return new IndexExpr($"a{e.Base}", Subscripts(a, off, false));
    }
    List<Expr> Subscripts(Arr a, Expr off, bool row)
    {
        if (off is NumExpr n) { a.Rank = Math.Max(a.Rank, row ? 2 : 1); return new() { new Fixed((int)n.Value, row) }; } var l = new List<Expr>(); while (true) { if (off is BinExpr { Op: "+", B: BinExpr { Op: "*" } m } p && p.A is var last && Subscript(last) is { } s) { l.Insert(0, s.E); if (m.B is NumExpr d) l.Insert(0, new Mark("DIM" + (int)d.Value)); else l.Insert(0, new Mark("DIM0")); if (s.Dim is NumExpr sd) Note(a, l, (int)sd.Value); off = m.A; if (off is NumExpr k) { l.Insert(0, new Fixed((int)k.Value, true)); break; } continue; } var f = Subscript(off) ?? throw new Unknown("array subscript"); l.Insert(0, f.E); if (f.Dim is NumExpr fd) a.Dims[0] = (int)fd.Value; break; }
        // Sizes were slipped in between the subscripts: element k's size belongs to dimension k+1.
        var r = new List<Expr>(); int dim = 0; foreach (var x in l) { if (x is Mark { Kind: var k2 } && k2.StartsWith("DIM")) { dim++; int v = int.Parse(k2[3..]); if (v > 0) a.Dims[dim] = v; } else r.Add(x); } a.Rank = Math.Max(a.Rank, dim + 1 + (row ? 1 : 0)); return r;
        static void Note(Arr a, List<Expr> l, int v) { _ = a; _ = l; _ = v; }
    }
    static (Expr E, Expr? Dim)? Subscript(Expr e) => e switch { Sub s => (s.E, s.Dim), BinExpr { Op: "-", B: NumExpr { Value: >= 1 and <= 3 } n } b => (n.Value == 1 ? b.A : Bin("-", b.A, N((int)n.Value - 1)), null), BinExpr { Op: "+", B: NumExpr { Value: 1 or 2 } n } b => (Bin("+", b.A, N((int)n.Value + 1)), null), NumExpr n => (N((int)n.Value + 1), null), VarExpr or FuncExpr or IndexExpr or BinExpr => (Bin("+", e, N(1)), null), _ => null };

    static Expr Step(Expr e, int d)
    {
        // INC HL and DEC HL come in runs of up to three for small constants.
        if (e is BinExpr { Op: "+" or "-", B: NumExpr { Value: >= 1 and <= 2 } n } b && b.Op == (d > 0 ? "+" : "-")) return Bin(b.Op, b.A, N((int)n.Value + 1)); if (d < 0 && e is BinExpr { Op: "+", B: NumExpr { Value: 1 } } c) return c.A; if (d < 0 && e is BinExpr { Op: "+", B: NumExpr { Value: 2 or 3 } k } c2) return Bin("+", c2.A, N((int)k.Value - 1)); return Bin(d > 0 ? "+" : "-", e, N(1));
    }
    static Expr Clean(Expr e) => e is Times t ? Bin("*", t.E, N(t.K)) : e;
    Expr Plus(Expr a, Expr b)
    {
        if (b is NumExpr { Value: > 0 } bs && InBss((int)bs.Value) && ArrayAt((int)bs.Value)) return Bin("+", a, b);
        if (a is Times t && ReferenceEquals(t.E, b)) return new Times(t.E, t.K + 1); if (b is NumExpr n) { int v = (int)n.Value > 32767 ? (int)n.Value - 65536 : (int)n.Value; if (Math.Abs(v) <= 3 && a is FuncExpr { Name: "INT", A: BinExpr { Op: "*", A: RndExpr } r }) return new FuncExpr("INT", v < 0 ? Bin("-", r, N(-v)) : Bin("+", r, N(v))); if (v < 0) return Bin("-", Clean(a), N(-v)); return Bin("+", a, b); } return Bin("+", a, b);
    }
    static readonly Dictionary<int, string> Fun = new() { [0x1F] = "SIN", [0x20] = "COS", [0x21] = "TAN", [0x22] = "ASN", [0x23] = "ACS", [0x24] = "ATN", [0x25] = "LN", [0x26] = "EXP", [0x27] = "INT", [0x28] = "SQR", [0x29] = "SGN", [0x2A] = "ABS", [0x1D] = "VAL", [0x18] = "VAL$", [0x2E] = "STR$", [0x2F] = "CHR$", [0x19] = "USRUDG" };
    static readonly string[] Rel = { "<=", ">=", "<>", ">", "<", "=" };

    Expr Tidy(Expr e) => e switch { Times t => Bin("*", Tidy(t.E), N(t.K)), BinExpr b => Bin(b.Op, Tidy(b.A), Tidy(b.B)), NegExpr n => new NegExpr(Tidy(n.A)), NotExpr n => new NotExpr(Tidy(n.A)), FuncExpr f => new FuncExpr(f.Name, Tidy(f.A)), IndexExpr x => new IndexExpr(x.Name, x.Args.Select(Tidy).ToList()), StrIndexExpr s => s with { Args = s.Args.Select(Tidy).ToList(), From = s.From == null ? null : Tidy(s.From), To = s.To == null ? null : Tidy(s.To) }, SliceExpr s => s with { Source = Tidy(s.Source), From = s.From == null ? null : Tidy(s.From), To = s.To == null ? null : Tidy(s.To) }, PairExpr p => new PairExpr(p.Name, Tidy(p.A), Tidy(p.B)), FnExpr f => new FnExpr(f.Name, f.Args.Select(Tidy).ToList()), Sub s => Step(Tidy(s.E), -1), _ => e };

    /// <summary>One pattern of an expression. Returns false if the code here is not part of one.</summary>
    bool Expression()
    {
        bool swap = _swap; _swap = false; int at = _pc;
        // ---- numbers in HL ----
        if (M("21 0100 18 +b 21 0000") && _tests.Count > 0 && _w[0] == _pc + 8) { int t = _pc + 5; _hl = Combine(t); _pc += 8; return true; }
        if (M("21 0100 C3 ww") && _tests.Count > 0 && _w[0] > _pc + 6 && _tests[^1].Target == _pc + 6) { int d = _w[0]; var c = Combine(_pc + 6); _pc += 6; int depth = _st.Count; while (_pc < d) if (!Expression()) throw new Unknown("OR"); if (_pc != d || _st.Count != depth) throw new Unknown("OR"); _hl = Bin("OR", Clean(Need(_hl)), c); return true; }
        if (M("C3 ww 21 0100 C3 ww") && _w[0] == _pc + 9 && _st.Count + _f.Count >= 0 && _w[1] > _pc + 9) { int d = _w[1]; _pc += 9; while (_pc < d) if (!Expression()) throw new Unknown("OR"); _hl = Bin("OR", Clean(Need(_hl)), N(0)); return true; }
        if (NeverAnd(out int nv)) { _pc += 3; while (_pc < nv - 3) if (!Expression()) throw new Unknown("AND"); _hl = Bin("AND", Clean(Need(_hl)), N(0)); _pc = nv + 3; return true; }
        if (AlwaysAnd()) { _hl = Bin("AND", Clean(Need(_hl)), N(1)); _pc += 6; return true; }
        if (M("C3 ww 21 0000") && _tests.Count > 0 && _w[0] == _pc + 6 && _tests.Any(t => t.Target == _pc + 3)) { var c = Combine(_pc + 3); _hl = Bin("AND", Clean(Need(_hl)), c); _pc += 6; return true; }
        // Looking up VARS, which the compiler answers with the address of the first string.
        foreach (var (lo, hi) in new[] { ("2A ww 2B 2B 2B 2600", "2A ww 2B 2B 2B 6C 2600"), ("21 ww 2600", "21 ww 6C 2600") }) { if (Eat(lo)) { _hl = new FuncExpr("PEEK", N(23627)); return true; } if (Eat(hi)) { _hl = new FuncExpr("PEEK", N(23628)); return true; } }
        if (Eat("2A ww 7C B5 2806 2A ww 6E 2600")) { _hl = new FuncExpr("CODE", Var(_w[1], '$')); return true; }
        if (M("3A ww 6F 2600")) { int a = _w[0]; _pc += _len; _hl = InBss(a) ? Var(a, 'b') : new FuncExpr("PEEK", N(a)); return true; }
        if (M("3A ww 5F 1600") && InBss(_w[0])) { _de = Var(_w[0], 'b'); _deImm = false; _pc += _len; return true; }
        if (M("2A ww")) { int a = _w[0]; if (InBss(a - 2) && _vars.TryGetValue(a - 2, out char k) && k == '$') { _hl = new FuncExpr("LEN", Var(a - 2, '$')); _pc += 3; return true; } if (!InBss(a) || a == _dataPtr || M("2A 785C 22 765C")) return false; _hl = Var(a, 'i'); _pc += 3; return true; }
        if (M("ED5B ww") && InBss(_w[0])) { _de = Var(_w[0], 'i'); _deImm = false; _pc += 4; return true; } if (M("ED4B ww") && InBss(_w[0])) { _bc = Var(_w[0], 'i'); _pc += 4; return true; }
        if (M("21 ww CD {pushs}") ) { _f.Push(Var(_w[0], '$')); _pc += _len; return true; }
        if (M("21 ww CD B433")) { int a = _w[0]; _pc += _len; if (InBss(a)) _f.Push(Var(a, 'f')); else if (InCode(a)) _f.Push(new NumExpr(SpectrumFloat.Decode(Slice(a, 5)))); else throw new Unknown("number"); return true; }
        if (M("AF 95 6F 9F 94 67")) { _hl = new NegExpr(Clean(Need(_hl))); _pc += 6; return true; }
        if (M("7D FE bb CA ww") || M("7D FE bb C2 ww")) { int k = _w[0]; bool z = B(_pc + 3) == 0xCA; var l = Need(_hl); var c = l is FuncExpr { Name: "CODE", A: InkeyExpr i } ? Bin("=", i, new StrExpr(new[] { (byte)k })) : Bin("=", Clean(l), N(k)); AddTest(c, z, _w[1], 6); return true; }
        if ((M("7D B7 CA ww") || M("7D B7 C2 ww")) && _hl is FuncExpr { Name: "CODE", A: InkeyExpr ik }) { AddTest(Bin("=", ik, new StrExpr(Array.Empty<byte>())), B(_pc + 2) == 0xCA, _w[0], 5); return true; }
        if (M("7C B5 CA ww") || M("7C B5 C2 ww")) { var l = Clean(Signed(Need(_hl))); if (Is(l, 0)) AddTest(Bin("=", new StrExpr(Array.Empty<byte>()), new StrExpr(Array.Empty<byte>())), B(_pc + 2) == 0xCA, _w[0], 5); else if (l is FuncExpr { Name: "LEN" } le) AddTest(Bin("=", le.A, new StrExpr(Array.Empty<byte>())), B(_pc + 2) == 0xCA, _w[0], 5); else AddTest(l, B(_pc + 2) == 0xC2, _w[0], 5); return true; }
        if (M("B7 ED52 CA ww") || M("B7 ED52 C2 ww")) { AddTest(Compare("=", Need(_hl), Need(_de)), B(_pc + 3) == 0xCA, _w[0], 6); return true; }
        if (M("B7 ED52 DA ww") || M("B7 ED52 D2 ww") || M("CD {lts} DA ww") || M("CD {lts} D2 ww")) { bool c = B(_pc + 3) == 0xDA; AddTest(swap ? Compare(">", Need(_de), Need(_hl)) : Compare("<", Need(_hl), Need(_de)), c, _w[0], 6); return true; }
        if (M("CD {popb} CA ww") || M("CD {popb} C2 ww")) { var pc = PopF(); _rom.Add(Tidy(pc)); AddTest(pc, B(_pc + 3) == 0xC2, _w[0], 6); return true; }
        if (_debug && Eat("B7 ED5A EA {ovf}") || Eat("B7 ED5A EA {ovf}")) { _debug = true; _hl = Bin("+", Clean(Need(_hl)), Clean(Signed(Need(_de)))); return true; }
        if (Eat("B7 ED52 EA {ovf}")) { _debug = true; _hl = Bin("-", Clean(Signed(Need(_hl))), Clean(Signed(Need(_de)))); return true; }
        if (Eat("B7 ED52")) { _hl = Bin("-", Clean(Signed(Need(_hl))), Clean(Signed(Need(_de)))); return true; }
        if (Eat("54 5D CD {slice}")) { var s = PopF(); _f.Push(Slice(s, Clean(Need(_hl)), null, true)); return true; }
        if (Eat("CD {slice}")) { var s = PopF(); var to = Need(_hl); var from = Need(_de); bool end = to is Mark { Kind: "END" }; _f.Push(Slice(s, _deImm ? null : Clean(from), end ? null : Clean(to), false)); return true; }
        if (Eat("CD {slen}")) { _hl = new Mark("END"); return true; }
        if (Eat("54 5D")) { _de = _hl; _deImm = false; return true; }
        if (Eat("29")) { var h = Need(_hl); _hl = h is Times t && (ReferenceEquals(_de, t.E) || _de == null || true) && !(h is Times { K: 1 }) ? new Times(t.E, t.K * 2) : new Times(h, 2); return true; }
        if (Eat("19")) { _hl = Plus(Need(_hl), Need(_de)); return true; } if (Eat("23")) { _hl = Step(Clean(Need(_hl)), 1); return true; } if (M("2B") && !M("2B 2B 2B")) { _hl = Step(Clean(Need(_hl)), -1); _pc++; return true; } if (M("2B 2B 2B") && !M("2B 2B 2B 3600")) { _hl = Step(Clean(Need(_hl)), -1); _pc++; return true; }
        if (Eat("CD {idx}")) { _hl = new Sub(Clean(Need(_hl)), Need(_de)); return true; }
        if (Eat("CD {mul}")) { _hl = Bin("*", Signed(Need(_hl)), Signed(Need(_de))); return true; } if (Eat("CD {mulc}")) { _debug = true; _hl = Bin("*", Clean(Need(_hl)), Clean(Signed(Need(_de)))); return true; } if (Eat("CD {div}")) { _hl = new FuncExpr("INT", Bin("/", Clean(Signed(Need(_hl))), Clean(Signed(Need(_de))))); return true; }
        if (Eat("CD {seed} 6C 2600")) { _hl = new FuncExpr("INT", Bin("*", new RndExpr(), N(256))); return true; } if (Eat("CD {seed} 11 ww CD {mulh}")) { _hl = new FuncExpr("INT", Bin("*", new RndExpr(), N(_w[0]))); return true; }
        if (Eat("CD {abs}")) { _hl = new FuncExpr("ABS", Clean(Signed(Need(_hl)))); return true; } if (Eat("CD {sgn}")) { _hl = new FuncExpr("SGN", Clean(Signed(Need(_hl)))); return true; } if (Eat("CD {ink1}")) { _hl = new FuncExpr("CODE", new InkeyExpr(null)); return true; }
        if (Eat("44 4D ED68 2600")) { _hl = new FuncExpr("IN", Clean(Word(Need(_hl)))); return true; } if (Eat("CD {usr}")) { _hl = new FuncExpr("USR", Clean(Word(Need(_hl)))); return true; }
        if (M("01 ww CD ww FD21 3A5C 60 69") && _w[0] == _w[1]) { _hl = new FuncExpr("USR", UserCode(_w[0])); _pc += _len; return true; }
        if (M("21 ww 3E bb CD {busr}")) { _hl = new FuncExpr("USR", N(_w[0])); throw new Unknown("USR in a bank"); }
        if (Eat("CD F12B 60 69")) { _hl = new FuncExpr("LEN", PopF()); return true; } if (Eat("CD F12B 21 0000 78 B1 2802 1A 6F")) { _hl = new FuncExpr("CODE", PopF()); return true; }
        if (Eat("6E 2600")) { var h = Need(_hl); _hl = Element(h) is { } e ? Index(e, 1) : new FuncExpr("PEEK", Clean(Word(h))); return true; }
        if (M("5E 23 56 EB") && Element(_hl) is { } ie) { _hl = Index(ie, 2); _pc += 4; return true; }
        if (M("CD B433") && Element(_hl) is { } fe) { _f.Push(Index(fe, 5)); _pc += 3; return true; }
        if (Eat("53 5D CD {attr}")) { _hl = new PairExpr("ATTR", Clean(PoppedDe()), Clean(Need(_hl))); return true; } if (Eat("45 4B CD {point}")) { _hl = new PairExpr("POINT", Clean(PoppedDe()), Clean(Need(_hl))); return true; }
        if (M("11 ww") ) { _de = N(_w[0]); _deImm = true; _pc += 3; return true; } if (M("01 0000 CD B22A")) { _f.Push(new StrExpr(Array.Empty<byte>())); _pc += _len; return true; }
        if (M("01 ww CD B22A") || M("CD B22A")) { bool imm = _w.Count > 0; int n = imm ? _w[0] : 0; _pc += _len; _f.Push(StringAt(Need(_de), imm ? n : null)); return true; }
        if (M("21 ww") && !M("21 ww CD {popf}") && !M("21 ww CD {lets}") && !M("21 ww 36") && (!M("21 ww 22 ww") || M("21 ww 22 B25C")) && !M("21 ww C5") && !M("21 ww 11 ww 01 ww EDB0") && !M("21 ww 11 ww CD {map}") && !M("21 ww 3E bb CD {sprite}") && !M("21 ww CD {play}") || M("21 ww 22 ww") && InBss(_w[1]) && _w[1] != _dataPtr) { _hl = N(_w[0]); _pc += 3; return true; }
        // ---- the calculator ----
        if (Eat("CD {pushi}")) { _f.Push(Clean(Signed(Need(_hl)))); return true; } if (Eat("44 4D CD 2B2D")) { _f.Push(Clean(Word(Need(_hl)))); return true; } if (Eat("CD {rnd}")) { _f.Push(new RndExpr()); return true; } if (Eat("CD {inkey}")) { _f.Push(new InkeyExpr(null)); return true; }
        if (Eat("CD {popi}") || Eat("CD {popw}")) { _hl = PopF(); return true; } if (Eat("CD 8025")) { var b = PopF(); _f.Push(new PairExpr("ATTR", PopF(), b)); return true; } if (Eat("CD CB22")) { var b = PopF(); _f.Push(new PairExpr("POINT", PopF(), b)); return true; } if (Eat("CD 3525")) { var b = PopF(); _f.Push(new PairExpr("SCREEN$", PopF(), b)); return true; }
        if (Eat("EF A3310F38")) { _f.Push(new NumExpr(Math.PI)); return true; } if (M("06 bb EF bb 38") && _w[0] == _w[1]) { Calculate(_w[0]); _pc += 5; return true; } if (M("EF bb 38")) { Calculate(_w[0]); _pc += 3; return true; }
        // ---- bytes in A, and the machine stack ----
        if (Eat("CD {byte}")) { _a = Clean(Need(_hl)); return true; } if (Eat("CD {poki}")) { _a = Clean(Signed(Need(_hl))); return true; } if (Eat("CD {pokb}") || Eat("CD 941E")) { _a = PopF(); return true; } if (Eat("7D")) { _a = Clean(Need(_hl)); return true; } if (M("3E bb") && !M("3E bb 32 745C")) { _a = N(_w[0]); _pc += 2; return true; } if (Eat("AF")) { _a = N(0); return true; }
        if (Eat("E5")) { _st.Push(Need(_hl)); return true; } if (M("E1") && !M("E1 77") && !M("E1 CD {popf}") && _st.Count > 0) { _hl = PopE(); _pc++; return true; } if (M("D1") && !M("D1 5F") && !M("D1 5A 57") && !M("D1 EB 73") && !M("D1 7D 12") && _st.Count > 0) { _de = PopE(); _deImm = false; _pc++; return true; }
        if (Eat("F5")) { _st.Push(Need(_a)); return true; } if (Eat("EB")) { (_hl, _de) = (_de, _hl); _deImm = false; _swap = true; return true; }
        // ---- FN ----
        if (M("CD ww") && _w[0] >= _tailStart && InCode(_w[0]) && !_rt.ContainsValue(_w[0]) && _fns.TryGetValue(_w[0], out var fn)) { _pc += 3; var args = new List<Expr>(_fnArgs); _fnArgs.Clear(); var x = new FnExpr(fn.Name, args); if (fn.Name.EndsWith('$')) _f.Push(x); else if (_fnInt.Contains(_w[0])) _hl = x; else _f.Push(x); return true; }
        if (at == _pc && FunctionCall()) return true; return false;
    }
    /// <summary>"x AND 0": the test was decided when compiling, so the code jumps over x.</summary>
    bool NeverAnd(out int t) { t = 0; if (!M("C3 ww")) return false; int a = t = _w[0]; return a > _pc + 3 && a < _end && M("21 0000", a) && M("C3 ww", a - 3) && _w[0] == a + 3; }
    bool AlwaysAnd() => M("C3 ww 21 0000") && _w[0] == _pc + 6 && !_tests.Any(t => t.Target == _pc + 3);
    Expr PoppedDe() => Need(_de); Expr Compare(string op, Expr a, Expr b) => Bin(op, Clean(Signed(a)), Clean(Signed(b)));
    void Calculate(int op)
    {
        if (op == 0x1B) { _f.Push(new NegExpr(PopF())); return; } if (op == 0x1A) { _f.Push(new InkeyExpr(PopF())); return; } if (Fun.TryGetValue(op, out var f)) { _f.Push(new FuncExpr(f, PopF())); return; } var b = PopF(); var a = PopF();
        _f.Push(Bin(op switch { 0x0F or 0x17 => "+", 3 => "-", 4 => "*", 5 => "/", 6 => "^", 7 => "OR", 8 or 0x10 => "AND", >= 9 and <= 14 => Rel[op - 9], >= 17 and <= 22 => Rel[op - 17], _ => throw new Unknown($"calculator operation {op}") }, a, b));
    }
    static Expr Slice(Expr s, Expr? from, Expr? to, bool single) => s is StrIndexExpr { HasSlice: false } x && !single && !(x.Args.Count > 0 && x.Args[0] is Mark { Kind: "CHAR" }) ? x with { From = from, To = to, HasSlice = true } : new SliceExpr(s, from, to, single);
    /// <summary>A string pushed by address and length: a constant, a string array element or one character of it.</summary>
    Expr StringAt(Expr de, int? len)
    {
        if (de is NumExpr n) { int a = (int)n.Value; if (InBss(a) && len != null) { ArrayAt(a); var x = _arr[a]; x.Str = true; x.Rank = Math.Max(x.Rank, 1); if (x.Total == 0) x.Total = len.Value; return new StrIndexExpr($"a{a}$", new(), null, null, false); } if (InCode(a) && len != null) return new StrExpr(Slice(a, len.Value)); throw new Unknown("string"); }
        if (de is VarExpr v && _pointers.Contains(Addr(v.Name))) { _arr[Addr(v.Name)].Str = true; return new StrIndexExpr($"a{Addr(v.Name)}$", new(), null, null, false); }
        if (Element(de) is { } e) { var x = _arr[e.Base]; x.Str = true; if (len == 1 && !(e.Off is BinExpr { Op: "*" })) return new StrIndexExpr($"a{e.Base}$", Subscripts(x, e.Off, false), null, null, false); if (e.Off is BinExpr { Op: "*" } m) { var s = Subscripts(x, m.A, true); if (m.B is NumExpr l) x.Dims[x.Rank - 1] = (int)l.Value; return new StrIndexExpr($"a{e.Base}$", s, null, null, false); } } throw new Unknown("string array");
    }
    Expr UserCode(int a) { if (InCode(a)) { _asmTargets.Add(a); return new AddressExpr($"l{a}"); } return N(a); }

    // ---- conditions ----
    void AddTest(Expr c, bool when, int target, int len) { int s = _pc; _pc += len; _tests.Add(new(Tidy(c), when, target, s, _pc, _begin)); if (_st.Count == 0 && _f.Count == 0) _fresh = true; }
    /// <summary>Comparisons made by the ROM calculator. "NOT a=b" and "a&lt;>b" differ there, so they are not simplified.</summary>
    readonly HashSet<Expr> _rom = new();
    Expr Not(Expr e) => e switch { BinExpr { Op: not ("AND" or "OR") } r when _rom.Contains(r) => new NotExpr(e), NotExpr n => n.A, BinExpr { Op: "=" } b => b with { Op = "<>" }, BinExpr { Op: "<>" } b => b with { Op = "=" }, BinExpr { Op: "<" } b => b with { Op = ">=" }, BinExpr { Op: ">" } b => b with { Op = "<=" }, BinExpr { Op: ">=" } b => b with { Op = "<" }, BinExpr { Op: "<=" } b => b with { Op = ">" }, BinExpr { Op: "AND" } b => Bin("OR", Not(b.A), Not(b.B)), BinExpr { Op: "OR" } b => Bin("AND", Not(b.A), Not(b.B)), _ => new NotExpr(e) };
    /// <summary>Joins the pending tests that lead to one place into a condition that is true when none of them jumps there.</summary>
    Expr Combine(int target, int? from = null)
    {
        int first = _tests.FindIndex(t => t.Target == target && t.Start >= (from ?? 0)); if (first < 0) throw new Unknown("condition"); while (first > 0 && _tests[first - 1].Target > _tests[first - 1].Start && _tests[first - 1].Target <= _tests[^1].Next && _tests[first - 1].Start >= (from ?? 0)) first--;
        var l = _tests.Skip(first).Select(t => (Jump: t.When ? t.Cond : Not(t.Cond), t.Target, t.Next)).ToList(); int began = _tests[first].Begin; _tests.RemoveRange(first, _tests.Count - first); if (from == null && began < _begin) _begin = began;
        for (bool change = true; change && l.Count > 1;) { change = false; for (int i = l.Count - 2; i >= 0; i--) { var a = l[i]; var b = l[i + 1]; if (l.Take(i).Any(x => x.Target == a.Next)) continue; if (a.Target == b.Target) { l[i] = (Bin("OR", a.Jump, b.Jump), b.Target, b.Next); l.RemoveAt(i + 1); change = true; break; } if (a.Target == b.Next) { l[i] = (Bin("AND", Not(a.Jump), b.Jump), b.Target, b.Next); l.RemoveAt(i + 1); change = true; break; } } }
        if (l.Count != 1) throw new Unknown("condition"); return Not(l[0].Jump);
    }

    // ---- FN: arguments are stored straight into the parameters before the call ----
    readonly List<Expr> _fnArgs = new(); readonly HashSet<int> _fnInt = new();
    bool FunctionCall()
    {
        // Look ahead over the parameter stores: "LD HL,p / CALL rt_popf|rt_pops" or "POP HL / LD (p),HL", then CALL fn.
        int p = _pc; var pars = new List<(int A, char T)>(); bool held = M("22 ww") && InBss(_w[0]); if (held) { pars.Add((_w[0], 'i')); p += 3; } while (true) { if (M("21 ww CD {popf}", p) && InBss(_w[0])) pars.Add((_w[0], 'f')); else if (M("21 ww CD {pops}", p)) pars.Add((_w[0], '$')); else if (M("E1 22 ww", p) && InBss(_w[0])) pars.Add((_w[0], 'i')); else break; p += _len; }
        if (!M("CD ww", p) || _w[0] < _tailStart || !InCode(_w[0]) || _rt.ContainsValue(_w[0])) return false; int f = _w[0]; if (!Plausible(f)) return false; p += 3; if (held) _st.Push(Need(_hl));
        var args = new List<Expr>(); foreach (var (_, t) in pars) args.Insert(0, t == 'i' ? Clean(Signed(PopE())) : PopF()); pars.Reverse();
        if (!_fns.TryGetValue(f, out var fn))
        {
            _fns[f] = fn = new Fn { Name = "f" + _fns.Count, Params = pars.Select(x => x.A).ToList() }; string[] names = pars.Select((x, i) => $"p{x.A}" + (x.T == '$' ? "$" : "")).ToArray(); for (int i = 0; i < pars.Count; i++) { _fnParams[pars[i].A] = names[i]; _vars.Remove(pars[i].A); }
            var save = (_pc, _hl, _de, _a, _swap, _st.ToArray(), _f.ToArray(), _tests.ToList()); _st.Clear(); _f.Clear(); _tests.Clear(); _hl = null; _pc = f; while (B(_pc) != 0xC9 || _tests.Count > 0) if (!Expression()) throw new Unknown("DEF FN"); bool isF = _f.Count > 0; var body = isF ? PopF() : Clean(Need(_hl)); fn.Body = body; if (body.IsString) { _vars.Remove(f); fn.Name += "$"; } else if (!isF) _fnInt.Add(f); _bodies.Add((f, _pc + 1));
            (_pc, _hl, _de, _a, _swap, _, _, _) = save; foreach (var x in save.Item6.Reverse()) _st.Push(x); foreach (var x in save.Item7.Reverse()) _f.Push(x); _tests.AddRange(save.Item8);
        }
        _pc = p; var e = new FnExpr(fn.Name, args); if (_fnInt.Contains(f)) _hl = e; else _f.Push(e); return true;
    }
    readonly List<(int, int)> _bodies = new(); bool Plausible(int f) => _fns.ContainsKey(f) || !_targets.Contains(f);

    // ------------------------------------------------------------------ statements
    /// <summary>
    /// Adds a statement. If its value was still in HL from the store just before, the compiler left out a load, which it only does
    /// for statements on the same line.
    /// </summary>
    void Track(Ir i)
    {
        if (_carry != null) { bool used = false; void Look(Expr? e) => TypeInference.Walk(e, x => used |= ReferenceEquals(x, _carry)); switch (i) { case IrIf f: Look(f.Cond); break; case IrStore s: Look(s.Value); break; case IrFor f: Look(f.From); break; case IrBlock b: Look(b.Base); break; case IrStmt s: foreach (var e in TypeInference.Exprs(s.S)) Look(e); break; } if (used) _joined.Add(i.Pc); if (i is not IrStmt { S: PrintStmt or InputStmt }) _carry = null; }
        _ir.Add(i); _added++;
    }
    Expr? _carry; readonly HashSet<int> _joined = new();
    void Add(Ir i) { Flush(); ClosePrint(); Track(i); } void Add(int pc, Stmt s) => Add(new IrStmt(pc, s));
    /// <summary>Tests still waiting when a statement starts belong to an IF in front of it.</summary>
    void Flush() { while (_tests.Count > 0) { ClosePrint(); int pc = _tests[0].Begin; int target = _tests.Max(t => t.Target); var c = Combine(target, 0); Track(new IrIf(pc, c, target)); _targets.Add(target); } }
    void ClosePrint() { if (_print == null) return; if (_input) { _input = false; _print = null; return; } if (!_printEnd && (_print.Count == 0 || _print[^1].Kind is not (";" or "," or "'"))) _print.Add(new(";")); _print = null; }
    void Item(PrintItem i) { if (_print == null) throw new Unknown("PRINT"); if (_tests.Count > 0) throw new Unknown("PRINT"); if (_printEnd) { _print.Add(new("'")); _printEnd = false; }
        // Strings of one or two characters are printed one at a time: put pairs back together.
        if (i.A is StrExpr { Bytes.Length: 1 } two && _print.Count > 0 && _print[^1].A is StrExpr { Bytes.Length: 1 } one && _print[^1].Kind == "EXPR") { _print[^1] = new("EXPR", new StrExpr(new[] { one.Bytes[0], two.Bytes[0] })); return; }
        _print.Add(i); }
    void Reset() { _hl = _de = _bc = _a = null; _st.Clear(); _f.Clear(); _tests.Clear(); _swap = false; _fnArgs.Clear(); }

    void Body()
    {
        _pc = _main; foreach (var l in _lineNumbers.Keys) _targets.Add(l);
        while (_pc < _bodyEnd)
        {
            int n = _added; if (_asmTargets.Contains(_pc) && _st.Count == 0 && _f.Count == 0) { UserAsm(null); _fresh = true; continue; }
            try { if (Statement()) { if (!_before && _st.Count == 0 && _f.Count == 0 && (_added != n || _print != null || _ended)) _fresh = true; _ended = _before = false; continue; } if (Expression()) continue; throw new Unknown($"{Z80Decoder.Decode(a => (byte)Math.Max(0, B(a)), _pc).ToText(_ => null)} at {_pc}"); }
            catch (Exception e) when (e is Unknown or InvalidOperationException or IndexOutOfRangeException or ArgumentException) { var why = e.Message; int from = _begin; _fresh = true; ClosePrint(); Reset(); _pc = Math.Max(_pc, from + 1); UserAsm(why, from); }
        }
        if (_tests.Count > 0) LoopEnd(_tests[^1]); Flush(); ClosePrint();
    }
    /// <summary>
    /// Machine code that did not come from BASIC, or was not understood: kept as an ASM block. It runs to the next place that BASIC
    /// jumps to, or to the end of the routine.
    /// </summary>
    void UserAsm(string? why, int? from = null)
    {
        int s = from ?? _pc, e = s; if (why == null) { var seen = new HashSet<int>(); var q = new Stack<int>(); q.Push(s); while (q.Count > 0) { int p = q.Pop(); while (p >= s && p < _bodyEnd && seen.Add(p)) { var i = Z80Decoder.Decode(a => (byte)Math.Max(0, B(a)), p); e = Math.Max(e, p + i.Length); if (i.Word is int d && i.Target == null && d > p && d < _bodyEnd && i.WordIsAddress) e = Math.Max(e, d + 1); if (i.Target is int t && t >= s && t < _bodyEnd) q.Push(t); if (i.Flow is FlowKind.Jump or FlowKind.Return or FlowKind.IndirectJump) break; p += i.Length; } } }
        else { e = Math.Max(_pc, s + 1); while (e < _bodyEnd && !_targets.Contains(e) && !M("3E 02 CD {prt}", e) && !M("CD {ibeg}", e) && !M("CD BF16", e - 3)) e += Math.Max(1, Z80Decoder.Decode(a => (byte)Math.Max(0, B(a)), e).Length); }
        e = Math.Min(e, _bodyEnd); Track(new IrAsm(s, e, why)); if (why != null) _notes.Add($"Not understood at {s}: {why}"); _pc = e; Reset();
    }

    bool Statement()
    {
        int at = _pc; bool idle = _st.Count == 0 && _f.Count == 0; int s0 = _begin; if (_fresh) { _begin = _pc; _fresh = false; } s0 = _begin;
        if (_tests.Count > 0 && LoopEnd(_tests[^1])) return true; if (M("22 ww") && FunctionCall()) return true;
        if (Eat("CD BF16")) { _ended = true; if (_tests.Count > 0) { Flush(); return true; } ClosePrint(); return true; }
        if (M("E5 CD {brk} E1")) { _break = _before = true; _pc += _len; return true; } if (Eat("CD {brk}")) { _break = _before = true; return true; } if (Eat("CD {stk}")) { _debug = _before = true; return true; }
        if (Eat("2A 745C E5")) { _before = true; return true; } if (Eat("E1 22 745C")) return true; if (M("22 B25C ED7B ww 21 ww C3 ww CD 6B0D")) { _clear = Clean(Word(Need(_hl))); _pc += 3; _before = true; return true; }
        if (M("21 ww 22 455C")) { _debug = _before = true; _pc += 6; at = s0; _lineNumbers[at] = _w[0]; _targets.Add(at); return true; }
        // ---- PRINT, LPRINT and INPUT ----
        if (Eat("CD {prt}")) { var st = Need(_a); bool std = Is(st, 2) || Is(st, 3); Flush(); ClosePrint(); _print = new(); _printEnd = false; if (!std) { _print.Add(new("#", st)); _print.Add(new(";")); } Track(new IrStmt(s0, new PrintStmt(Is(st, 3) ? 3 : 2, _print))); return true; }
        if (Eat("CD {ibeg}")) { Flush(); ClosePrint(); _print = new(); _input = true; Track(new IrStmt(s0, new InputStmt(_print))); return true; } if (Eat("CD {iend}")) { ClosePrint(); return true; }
        if (_print != null && idle)
        {
            if (_input && M("3E 22 D7") && InputString()) return true; if (_input && M("CD {input}")) { return InputVar(false); }
            if (_input && (M("21 ww") || M("2A ww")) && InputElement()) return true;
            if (M("3E bb D7")) { int c = _w[0]; _pc += 3; if (c == 13) { if (_printEnd) _print.Add(new("'")); _printEnd = true; if (_input) { _print.Add(new("'")); _printEnd = false; } } else if (c == 6) Item(new(",")); else Item(new("EXPR", new StrExpr(new[] { (byte)c }))); return true; }
            if (M("11 ww 01 ww CD 3C20")) { Item(new("EXPR", new StrExpr(Slice(_w[0], _w[1])))); _pc += _len; return true; }
        }
        if (_print != null && Eat("D7")) { Item(new("EXPR", new FuncExpr("CHR$", Need(_a)))); return true; } if (Eat("CD {prs}")) { Item(new("EXPR", PopF())); return true; } if (Eat("CD E32D")) { Item(new("EXPR", PopF())); return true; }
        if (Eat("D1 5F CD {at}")) { Item(new("AT", PopE(), Need(_a))); return true; } if (Eat("CD {tab}")) { Item(new("TAB", Clean(Need(_hl)))); return true; } if (M("0E bb CD {ctrl}")) { Item(new(Colours[_w[0] - 16], Need(_a))); _pc += _len; return true; } if (_print != null && Eat("CD 0116")) { Item(new("#", Need(_a))); return true; }
        // ---- assignment ----
        if (M("21 ww CD {lets}")) { int a = _w[0]; _pc += _len; Store(s0, Var(a, '$'), PopF()); return true; }
        if (Eat("CD F12B D5 C5")) { _st.Push(PopF()); return true; } if (Eat("C1 E1 CD {put}")) { var v = PopF(); Store(s0, PopE(), v); return true; }
        if (Eat("E1 CD {popf}")) { var v = PopF(); Store(s0, Index(Element(PopE()) ?? throw new Unknown("array"), 5), v); return true; } if (Eat("D1 EB 73 23 72")) { var v = Clean(Signed(Need(_hl))); Store(s0, Index(Element(PopE()) ?? throw new Unknown("array"), 2), v); return true; } if (Eat("D1 7D 12")) { var v = Clean(Signed(Need(_hl))); Store(s0, Index(Element(PopE()) ?? throw new Unknown("array"), 1), v); return true; }
        if (M("22 ww") && InBss(_w[0]) && !M("22 ww 21 ww C3")) { int a = _w[0]; var v = Clean(Signed(Need(_hl))); _pc += 3; Flush(); ClosePrint(); if (!idle) { _slots.Add(a); Track(new IrStore(s0, a, 'i', v)); return true; } Track(new IrStore(s0, a, 'i', v)); if (!M("2A ww") || _w[0] != a) _carry = _hl = new VarExpr(V(a)); return true; }
        if (M("32 ww") && _w[0] != _dataPtr) { int a = _w[0]; _pc += 3; if (InBss(a)) { Flush(); ClosePrint(); Track(new IrStore(s0, a, 'b', Need(_a))); } else Add(s0, new SimpleStmt("POKE", new() { N(a), Need(_a) })); return true; }
        // ---- loops with 5-byte numbers ----
        if (M("21 ww CD {popf} 21 ww CD {popf} 21 ww CD {popf} 21 ww 11 ww 01 0500 EDB0 21 ww CD {forf} DA ww") && _w[0] == _w[2] + 10) { int v = _w[4]; _pc += _len; var step = PopF(); var to = PopF(); var from = PopF(); Var(v, 'f'); Add(new IrFor(s0, V(v), from, to, Is(step, 1) ? null : step)); return true; }
        if (M("21 ww 11 ww 01 0500 EDB0 21 ww CD {nxtf} F5 21 ww 11 ww 01 0500 EDB0 F1")) { int v = _w[0]; _pc += _len; if (!Eat("D2 ww") && !Eat("38 +b 2A ww E9")) throw new Unknown("NEXT"); Var(v, 'f'); Add(new IrNextF(s0, V(v))); return true; }
        if (M("21 ww CD {popf}")) { int a = _w[0], len = _len; if (!FnAhead()) { _pc += len; Store(s0, Var(a, 'f'), PopF()); return true; } }
        // ---- arrays ----
        if (M("21 ww 36 bb 23 36 bb 23 36 bb") && InBss(_w[0]) && !_vars.ContainsKey(_w[0])) { int r = _w[1], h = _w[0]; _pc += 5; var dims = new List<int>(); for (int i = 0; i < r; i++) { if (!Eat("23 36 bb 23 36 bb")) throw new Unknown("DIM"); dims.Add(_w[0] | _w[1] << 8); } int b = h + 1 + 2 * r; if (_arr.TryGetValue(b, out var x)) { x.Rank = r; for (int i = 0; i < r; i++) x.Dims[i] = dims[i]; x.Total = 0; } return true; }
        if (M("21 ww 36 bb 11 ww 01 ww EDB0") && InBss(_w[0]) || M("21 ww 36 bb") && InBss(_w[0])) { int a = _w[0]; bool one = _w.Count < 4; if (one) { ArrayAt(a); _arr[a].Total = 1; _arr[a].Str = _w[1] == 32; } _pc += _len; Add(new IrFill(s0, a)); return true; }
        if (M("44 4D 2A ww 7C B5 28 08 2B 2B 2B 36 00 2B 36 00 21 ww C5 11 0000 CD {alloc} 22 ww C1 36 bb 23 0B 78 B1 20 +b")) { int a = _w[0]; bool str = _w[3] == 32; int size = str ? 1 : _hl is Times t ? t.K : 1; _pc += _len; var x = _arr[a]; x.Dynamic = true; x.Str = str; x.Size = size; var sizes = new SortedDictionary<int, Expr>(); while (_ir.Count > 0 && _ir[^1] is IrStore d && Slot(a, d.Addr) is int n && (sizes.Count == 0 || sizes.ContainsKey(n + 1) && !sizes.ContainsKey(n)) && !sizes.ContainsKey(0)) { sizes[n] = d.Value; s0 = d.Pc; _ir.RemoveAt(_ir.Count - 1); _vars.Remove(d.Addr); } x.Rank = sizes.Count; _st.Clear(); _hl = null; Add(new IrFill(s0, a, sizes.Values.ToList())); return true; }
        if (M("44 4D 2A ww 7C B5 28 08")) return false;
        // ---- jumps ----
        if (M("CA ww") || M("DA ww")) return false; if (M("ED7B ww CD 6B0D C3 ww") && _w[0] == _bss && _w[1] == _restart) { _pc += _len; Add(s0, new RunStmt((JumpTarget?)null)); return true; } if (M("ED7B ww CD 6B0D 21 ww C3 ww") && _w[2] == _restart1) { int t = _w[1]; _pc += _len; Add(new IrJump(s0, "RUN", t)); _targets.Add(t); return true; }
        if (M("ED7B ww 21 ww C3 ww CD 6B0D") && _w[2] == _restart1) { _pc += _len; Add(s0, new SimpleStmt("CLEAR", _clear == null ? new() : new() { _clear })); _clear = null; return true; }
        if (Eat("C3 {goto}")) { Add(s0, new GotoStmt(new(Clean(Need(_hl)), null))); return true; } if (Eat("CD {goto}")) { Add(s0, new GosubStmt(new(Clean(Need(_hl)), null))); return true; }
        if (Eat("C3 B711")) { Add(s0, new SimpleStmt("NEW", new())); return true; } if (idle && !NeverAnd(out _) && !AlwaysAnd() && M("C3 ww") && InCode(_w[0]) && !(M("C3 ww 21 0100 C3 ww") && _w[0] == _pc + 9) && !(M("C3 ww 21 0000") && _w[0] == _pc + 6 && _tests.Any(t => t.Target == _pc + 3))) { int t = _w[0]; if (!InCode(t)) return false; _pc += 3; Add(new IrJump(s0, "GO TO", t)); _targets.Add(t); return true; }
        if (idle && M("CD ww") && _w[0] >= _main && _w[0] <= _bodyEnd) { int t = _w[0]; _pc += 3; Add(new IrJump(s0, "GO SUB", t)); _targets.Add(t); return true; } if (idle && Eat("C9")) { Add(s0, new SimpleStmt("RETURN", new())); return true; }
        if (M("3A ww 17 38 +b") && InBss(_w[0] - 1)) return VariableStep();
        // ---- DATA ----
        if (idle && M("CD {rdb}") || M("CD {rdw}")) { _pc += 3; _hl = new Mark("READ"); return true; } if (Eat("CD {read}")) { _f.Push(new Mark("READ", StringNext())); return true; } if (M("21 ww 22 ww") && _w[1] == _dataPtr && _dataPtr > 0) { int a = _w[0]; _pc += 6; _dataRefs.Add(a); Add(new IrJump(s0, "RESTORE", a)); return true; } if (Eat("CD {rest}")) { Add(s0, new RestoreStmt(new(Clean(Need(_hl)), null))); return true; }
        if (M("01 ww CD {blk} 6F 2600")) { int n = _w[0]; _pc += _len; Add(new IrBlock(s0, Clean(Word(Need(_hl))), n)); _hl = new Mark("BLOCK"); return true; }
        // ---- colours and graphics ----
        if (Eat("CD 9722")) { Add(s0, new ColourStmt("BORDER", Need(_a))); return true; } if (M("0E bb CD {perm}")) { int c = _w[0]; _pc += _len; Add(s0, new ColourStmt(Colours[c - 16], Need(_a))); return true; }
        if (Eat("CD {tmps}")) { Flush(); ClosePrint(); _gfx = new(); _gfxPc = s0; if (Eat("3E 02 CD 0116")) { _print = _gfx; _printEnd = false; } return true; }
        if (Eat("C1 48 47 CD E522")) { var y = Need(_a); Gfx("PLOT", PopE(), y); return true; } if (Eat("CD 0723 CD E522")) { var y = PopF(); Gfx("PLOT", PopF(), y); return true; } if (Eat("CD {draw}")) { Gfx("DRAW", Clean(Signed(Need(_hl))), Clean(Signed(Need(_de)))); return true; } if (Eat("CD B724")) { var y = PopF(); Gfx("DRAW", PopF(), y); return true; } if (Eat("CD 9423")) { var z = PopF(); var y = PopF(); Gfx("DRAW", PopF(), y, z); return true; } if (Eat("CD 2D23")) { var z = PopF(); var y = PopF(); Gfx("CIRCLE", PopF(), y, z); return true; }
        // ---- everything with simple operands ----
        if (M("36 bb") && _hl != null) { int v = _w[0]; _pc += 2; Add(s0, new SimpleStmt("POKE", new() { Clean(Word(_hl)), N(v) })); return true; } if (Eat("E1 77")) { var a = PopE(); Add(s0, new SimpleStmt("POKE", new() { Clean(Word(a)), Need(_a) })); return true; } if (Eat("C1 ED79")) { var a = PopE(); Add(s0, new SimpleStmt("OUT", new() { Clean(Word(a)), Need(_a) })); return true; }
        if (Eat("CD F803")) { var p = PopF(); Add(s0, new SimpleStmt("BEEP", new() { PopF(), p })); return true; } if (Eat("44 4D CD 3D1F")) { Add(s0, new SimpleStmt("PAUSE", new() { Clean(Word(Need(_hl))) })); return true; } if (Eat("CD 6B0D")) { Add(s0, new SimpleStmt("CLS", new())); return true; } if (Eat("CD AC0E")) { Add(s0, new SimpleStmt("COPY", new())); return true; } if (Eat("CF 08")) { Add(s0, new SimpleStmt("STOP", new())); return true; }
        if (idle && Eat("2A 785C 22 765C")) { Add(s0, new SimpleStmt("RANDOMIZE", new())); return true; } if (Eat("7C B5 20 03 2A 785C 22 765C")) { Add(s0, new SimpleStmt("RANDOMIZE", new() { Clean(Word(Need(_hl))) })); return true; }
        if (Eat("CD 3617")) { var x = PopF(); Add(s0, new SimpleStmt("OPEN #", new() { PopF(), x })); return true; } if (Eat("CD E516")) { Add(s0, new SimpleStmt("CLOSE #", new() { PopF() })); return true; } if (Eat("3E 30 32 5C5B 01 FD7F ED79")) { Add(s0, new SimpleStmt("SPECTRUM", new())); return true; }
        if (M("3A 5C5B F5 3E bb CD {page}")) { _bank = _w[0]; _pc += _len; return true; } if (Eat("F1 CD {page}")) { _bank = -1; return true; } if (Eat("CD {page}")) { Add(s0, new SimpleStmt("BANK", new() { Need(_a) })); return true; } if (Eat("CD {flip}")) { Add(s0, new SimpleStmt("FLIP", new())); return true; } if (Eat("B7 28 02 3E 08 CD {flip0}")) { Add(s0, new SimpleStmt("FLIP", new() { Need(_a) })); return true; }
        if (Eat("CD {dosnm} CD {erase}")) { Add(s0, new SimpleStmt("ERASE", new() { PopF() })); return true; } if (Eat("CD {move}")) { var a = PopF(); Add(s0, new SimpleStmt("MOVE", new() { a, PopF() })); return true; } if (Eat("CD {dosnm} CD {cat}")) { var n = PopF(); Add(s0, new SimpleStmt("CAT", n is StrExpr { Bytes: var nb } && nb.SequenceEqual(new[] { (byte)'*', (byte)'.', (byte)'*' }) ? new() : new() { n })); return true; }
        if (Eat("D1 5A 57")) { _pairX = PopE(); _pairY = Need(_a); return true; } if (Eat("C1 48 47")) { _pairX = PopE(); _pairY = Need(_a); return true; }
        if (M("21 ww 3E bb CD {sprite}")) { int a = _w[0], m = _w[1]; _pc += _len; _assets[Key(a)] = ("SPRITE", _bank, 0); var l = new List<Expr> { Need(_pairX), Need(_pairY) }; if (m != 0xAE) l.Add(N(m == 0xB6 ? 1 : 2)); Add(s0, new AssetStmt("SPRITE", $"s{Key(a)}", "", l)); return true; }
        if (M("21 ww 11 ww CD {map}")) { int a = _w[0], t = _w[1]; _pc += _len; _assets[Key(a)] = ("MAP", _bank, 0); _assets[Key(t)] = ("TILES", _bank, 0); Add(s0, new AssetStmt("MAP", $"m{Key(a)}", $"t{Key(t)}", new() { Need(_pairX), Need(_pairY) })); return true; }
        if (M("3E bb 32 745C")) { _tape = _w[0]; _pc += 5; return true; } if (Tape(s0)) return true;
        if (M("21 ww CD {play}")) throw new Unknown("PLAY: the tune was compiled to sound data");
        if (M("18 02 CF 11")) { _pc += 4; return true; }
        return false;
    }
    bool _fresh = true, _ended, _before; Expr? _clear; int _added, _begin, _bank = -1, _tape = -1; Expr? _pairX, _pairY; List<PrintItem>? _gfx; int _gfxPc; static readonly string[] Colours = { "INK", "PAPER", "FLASH", "BRIGHT", "INVERSE", "OVER" }; int Key(int a) => _bank >= 0 && a >= 0xC000 ? a | _bank + 1 << 16 : a;
    bool FnAhead() { int p = _pc; while (M("21 ww CD {popf}", p) || M("21 ww CD {pops}", p) || M("E1 22 ww", p)) p += _len; return M("CD ww", p) && _w[0] >= _tailStart && InCode(_w[0]) && !_rt.ContainsValue(_w[0]) && !(_f.Count + _st.Count == 0) && p > _pc; }
    /// <summary>Is the value being READ a string? The store that follows tells.</summary>
    bool StringNext() => M("21 ww CD {lets}") || M("C1 E1 CD {put}");
    void Gfx(string n, params Expr[] a) { var col = _gfx ?? new(); _print = null; Eat("CD 4D0D"); Flush(); Track(new IrStmt(_gfxPc, new GraphicsStmt(n, col, a.ToList()))); _gfx = null; }
    void Store(int pc, Expr target, Expr value)
    {
        if (value is Mark { Kind: "READ" }) { Add(pc, new ReadStmt(new() { target })); return; } if (value is Mark { Kind: "BLOCK" }) { Add(pc, new LetStmt(target, value)); return; } if (target is VarExpr v && v.Name[0] == 'v' && _vars.TryGetValue(Addr(v.Name), out char t) && t == 'f') { Flush(); ClosePrint(); Track(new IrStore(pc, Addr(v.Name), 'f', value)); return; } Add(pc, new LetStmt(target, value));
    }

    /// <summary>An array sized at run time is a pointer, two spare bytes and then its sizes. Which size is stored here?</summary>
    static int? Slot(int array, int a) => a >= array + 4 && a < array + 20 && (a & 1) == (array & 1) ? (a - array - 4) / 2 : null;

    // ---- INPUT ----
    bool InputString()
    {
        int p = _pc; if (M("3E 22 D7 CD {input} 21 ww CD {lets} 3E 22 D7")) { _print!.Add(new("VAR", Var(_w[0], '$'))); _pc += _len; return true; } _pc += 3; if (!InputPut("VAR")) { _pc = p; return false; } if (!Eat("3E 22 D7")) throw new Unknown("INPUT"); return true;
    }
    bool InputVar(bool _) { if (M("CD {input} 21 ww CD {lets}")) { _print!.Add(new("LINE", Var(_w[0], '$'))); _pc += _len; return true; } if (M("CD {input} 06 1D EF 1D 38 21 ww CD {popf}")) { _print!.Add(new("VAR", Var(_w[0], 'f'))); _pc += _len; return true; } if (M("CD {input} 06 1D EF 1D 38 CD {popi} 22 ww")) { _print!.Add(new("VAR", Var(_w[0], 'i'))); _pc += _len; return true; } if (M("CD {input} 06 1D EF 1D 38 CD {popi} 7D 32 ww")) { _print!.Add(new("VAR", Var(_w[0], 'b'))); _pc += _len; return true; } return false; }
    /// <summary>INPUT into part of a string or a string array element.</summary>
    bool InputPut(string kind) { int d = _f.Count; int guard = 0; while (!M("CD F12B D5 C5")) { if (guard++ > 60 || !Expression()) return false; } _pc += 5; var t = PopF(); if (_f.Count != d || !Eat("CD {input} C1 E1 CD {put}")) return false; _print!.Add(new(kind, t)); return true; }
    /// <summary>INPUT into an array element: the address is worked out first.</summary>
    bool InputElement() { int p = _pc; var save = (_hl, _de); int guard = 0; try { while (!M("CD {input}")) { if (guard++ > 60 || M("CD {prs}") || M("CD E32D") || M("D7") || !Expression()) { _pc = p; (_hl, _de) = save; _st.Clear(); _f.Clear(); return false; } } } catch (Unknown) { _pc = p; (_hl, _de) = save; _st.Clear(); _f.Clear(); return false; } if (_st.Count != 1) { _pc = p; _st.Clear(); _f.Clear(); return false; } var el = Element(PopE()) ?? throw new Unknown("INPUT"); if (Eat("CD {input} 06 1D EF 1D 38 E1 CD {popf}")) _print!.Add(new("VAR", Index(el, 5))); else if (Eat("CD {input} 06 1D EF 1D 38 CD {popi} D1 EB 73 23 72")) _print!.Add(new("VAR", Index(el, 2))); else if (Eat("CD {input} 06 1D EF 1D 38 CD {popi} D1 7D 12")) _print!.Add(new("VAR", Index(el, 1))); else throw new Unknown("INPUT"); return true; }

    // ---- SAVE, LOAD and VERIFY ----
    bool Tape(int pc)
    {
        bool disk = M("CD {dosnm}"); if (disk && (M("CD {dosnm} CD {erase}") || M("CD {dosnm} CD {cat}"))) return false; if (!disk && _tape < 0 || _f.Count == 0) return false; int p = _pc; int save = _tape == 0 ? 1 : 0, type = 3; if (disk) { _pc += 3; if (M("3E bb 32 ww")) { save = 1; type = _w[0]; _pc += 5; } }
        List<Expr> args = new(); string kind = "CODE"; int len = 0, st = 0; if (Eat("E1 D1")) { var b = Clean(Word(PopE())); args.Add(Clean(Word(PopE()))); args.Add(b); } else if (Eat("21 0000 D1")) args.Add(Clean(Word(PopE()))); else if (Eat("21 0000 11 0000")) { } else if (M("21 ww 11 ww D5")) { len = _w[0]; st = _w[1]; _pc += 6; kind = len == 6912 && st == 16384 ? "SCREEN$" : "DATA"; } else { _pc = p; return false; }
        if (!Eat("D5")) { _pc = p; return false; } int letter = 0; if (M("11 00 bb 01 ww")) { letter = _w[0] & 0x1F; _pc += 3; } if (!Eat("01 ww")) throw new Unknown("tape command"); if (!disk) { if (!Eat("3E bb CD {hdr} E1")) throw new Unknown("tape command"); type = _w[0]; if (!Eat("CD {tape}") && !Eat("CD {loada}")) throw new Unknown("tape command"); } else if (save == 1) { if (!Eat("22 ww ED53 ww ED43 ww E1 CD {dsave}")) throw new Unknown("disk command"); } else if (!Eat("E1 CD {dload}")) throw new Unknown("disk command");
        string? arr = null; if (kind == "DATA") { int b = _arr.Keys.FirstOrDefault(k => k > st && k <= st + 20); if (b == 0) throw new Unknown("array"); arr = $"a{b}{(_arr[b].Str ? "$" : "")}"; string own = (char)(96 + letter) + (_arr[b].Str ? "$" : ""); if (letter is > 0 and <= 26 && !_names.ContainsKey(arr) && !_names.ContainsValue(own)) _names[arr] = own; } var name = PopF(); if (!disk && _disk && name is StrExpr s) name = new StrExpr(new[] { (byte)'t', (byte)':' }.Concat(s.Bytes).ToArray()); Add(pc, new TapeStmt(disk ? save == 1 ? "SAVE" : "LOAD" : _tape switch { 0 => "SAVE", 1 => "LOAD", _ => "VERIFY" }, name, kind, args, arr)); _tape = -1; return true;
    }
    bool _disk => _rt.ContainsKey("rt_dos");

    // ---- loops ----
    bool IsVar(Expr e, out int a) { a = 0; if (e is VarExpr v && v.Name[0] == 'v' && !v.Name.EndsWith('$')) { a = Addr(v.Name); return true; } return false; }
    /// <summary>A test that jumps back, just after "LET v=v+step", is NEXT.</summary>
    bool LoopEnd(Test t)
    {
        bool multi = M("2A ww E9") && t.Target == _pc + 4; if (!multi && t.Target > t.Start) return false; var last = _ir.Count > 0 ? _ir[^1] as IrStore : null; if (last == null || last.Value is not BinExpr { Op: "+" or "-" } inc || !IsVar(inc.A, out int v) || v != last.Addr) return false;
        if (t.Cond is not BinExpr { Op: "<" or ">" } c) return false; Expr step = inc.Op == "-" ? Not2(inc.B) : inc.B; var (x, y) = c.Op == "<" ? (c.A, c.B) : (c.B, c.A); Expr limit; if (IsVar(y, out int a) && a == v) limit = x; else if (IsVar(x, out a) && a == v) limit = y; else return false; _ir.RemoveAt(_ir.Count - 1); _tests.RemoveAt(_tests.Count - 1); int slot = -1; if (multi) { slot = _w[0]; _pc += 4; } ClosePrint(); Track(new IrNext(last.Pc, v, limit, step, multi ? -1 : t.Target, slot, _pc)); return true;
    }
    static Expr Not2(Expr e) => e is NumExpr n ? new NumExpr(-n.Value) : new NegExpr(e);
    /// <summary>Loop whose step is not known until it runs: it tests both ways.</summary>
    bool VariableStep()
    {
        int s = _pc, stepVar = _w[0] - 1, down = _w[1]; _pc += 6; var saved = _hl; int n = _tests.Count; while (_pc < down) { if (M("18 +b")) { _pc += 2; break; } if (!Expression()) throw new Unknown("STEP"); } if (_pc != down) throw new Unknown("STEP"); var up = _tests[^1]; _tests.RemoveRange(n, _tests.Count - n); _hl = saved; while (_tests.Count == n) if (!Expression()) throw new Unknown("STEP"); _tests.RemoveRange(n, _tests.Count - n);
        if (up.Cond is not BinExpr c) throw new Unknown("STEP"); var (lim, v) = c.Op == "<" ? (c.A, c.B) : (c.B, c.A); if (!IsVar(v, out int a)) throw new Unknown("STEP"); if (up.Target > s && !M("2A ww E9")) { _tests.Add(new(Bin("<", lim, v), true, up.Target, s, _pc, _begin)); return true; }
        var last = _ir.Count > 0 ? _ir[^1] as IrStore : null; if (last == null || last.Addr != a) throw new Unknown("NEXT"); _ir.RemoveAt(_ir.Count - 1); int slot = -1; if (M("2A ww E9")) { slot = _w[0]; _pc += 4; } Track(new IrNext(last.Pc, a, lim, new VarExpr(V(stepVar)), slot < 0 ? up.Target : -1, slot, _pc)); return true;
    }
    /// <summary>Turns "LET v=from", its limit and step into FOR, now that the matching NEXT is known.</summary>
    void Loops()
    {
        foreach (var nx in _ir.OfType<IrNext>().ToList())
        {
            var bodies = nx.Body >= 0 ? new List<int> { _ir.FindIndex(i => i.Pc >= nx.Body) } : _ir.Select((i, k) => (i, k)).Where(x => x.i is IrStore { Value: NumExpr } s && s.Addr == nx.Slot).Select(x => x.k).ToList(); _vars.Remove(nx.Slot); int shift = 0;
            foreach (int raw in bodies)
            {
                int k = raw - shift; if (nx.Slot >= 0) { _ir.RemoveAt(k); shift++; } int i = k - 1; if (i >= 0 && _ir[i] is IrIf f && f.Target >= nx.End - 1 && Mentions(f.Cond, nx.Var)) { _ir.RemoveAt(i--); shift++; } Expr? step = null, to = null;
                if (IsVar(nx.Step, out int sa) && i >= 0 && _ir[i] is IrStore ss && ss.Addr == sa) { step = ss.Value; _ir.RemoveAt(i--); shift++; _vars.Remove(sa); } else if (nx.Step is NumExpr) step = nx.Step; if (IsVar(nx.Limit, out int la) && i >= 0 && _ir[i] is IrStore ls && ls.Addr == la) { to = ls.Value; _ir.RemoveAt(i--); shift++; _vars.Remove(la); } else if (nx.Limit is NumExpr) to = nx.Limit;
                if (i < 0 || _ir[i] is not IrStore fs || fs.Addr != nx.Var || to == null || step == null) { _notes.Add($"The FOR of the loop ending at {nx.Pc} was not found"); continue; } _ir[i] = new IrFor(fs.Pc, V(nx.Var), fs.Value, to, Is(step, 1) ? null : step);
            }
            int at = _ir.IndexOf(nx); _ir[at] = new IrStmt(nx.Pc, new NextStmt(V(nx.Var)));
        }
        // Jump slots of float loops, and READ/POKE loops that became block copies.
        for (int i = 0; i < _ir.Count; i++)
        {
            if (_ir[i] is IrStore { Value: NumExpr n } s && i + 1 < _ir.Count && i > 0 && _ir[i - 1] is IrFor && ((int)n.Value & 0xFFFF) == s.Pc + 6) { _ir.RemoveAt(i--); _vars.Remove(s.Addr); continue; }
            if (_ir[i] is IrBlock b && i + 2 < _ir.Count) { var x = _ir[i + 1] switch { IrStore a => a.Addr, IrStmt { S: LetStmt { Target: VarExpr v } } => Addr(v.Name), _ => 0 }; if (x == 0 || _ir[i + 2] is not IrStore { Value: NumExpr last } it) continue; int end = (int)last.Value - 1, from = end - b.Count + 1; var bas = b.Base; if (from != 0 && bas is BinExpr { Op: "+" or "-", B: NumExpr k } p && (((p.Op == "-" ? -(int)k.Value : (int)k.Value) ^ from) & 0xFFFF) == 0) bas = p.A; else if (from != 0 && bas is NumExpr bn) bas = N((short)((int)bn.Value - from)); var v2 = new VarExpr(V(it.Addr)); var y = new VarExpr(V(x)); _ir.RemoveRange(i, 3); _ir.InsertRange(i, new Ir[] { new IrFor(b.Pc, v2.Name, N(from), N(end), null), new IrStmt(b.Pc + 1, new ReadStmt(new() { y })), new IrStmt(b.Pc + 2, new SimpleStmt("POKE", new() { Is(bas, 0) ? v2 : Bin("+", bas, v2), y })), new IrStmt(b.Pc + 3, new NextStmt(v2.Name)) }); i += 3; }
        }
    }
    static bool Mentions(Expr e, int v) { bool hit = false; TypeInference.Walk(e, x => { if (x is VarExpr q && q.Name == V(v)) hit = true; }); return hit; }

    // ------------------------------------------------------------------ writing the listing
    readonly Dictionary<string, string> _names = new(); int _num, _str;
    static string Letters(int n) => n < 26 ? ((char)('a' + n)).ToString() : $"{(char)('a' + n % 26)}{n / 26}";
    string Name(string n) { if (_names.TryGetValue(n, out var r)) return r; bool s = n.EndsWith('$'); r = n[0] switch { 'f' => "" + (char)('a' + int.Parse(n.TrimEnd('$')[1..]) % 26) + (int.Parse(n.TrimEnd('$')[1..]) > 25 ? "2" : "") + (s ? "$" : ""), 's' => "sprite" + Order("SPRITE", n), 'm' => "map" + Order("MAP", n), 't' => "tiles" + Order("TILES", n), 'l' => "routine" + _asmTargets.OrderBy(x => x).ToList().IndexOf(int.Parse(n[1..])), _ => s ? Free(() => Letters(_str++) + "$") : Free(() => Letters(_num++)) }; return _names[n] = r; }
    /// <summary>The next name not in use. Arrays that are saved keep their name, because it is in the tape header.</summary>
    string Free(Func<string> next) { string n; do n = next(); while (_names.ContainsValue(n)); return n; }
    int Order(string kind, string n) => _assets.Where(a => a.Value.Kind == kind).Select(a => a.Key).ToList().IndexOf(int.Parse(n[1..])) + 1;

    /// <summary>Works out the sizes of an array from how it was used and how much memory it takes.</summary>
    List<Expr> Dims(int a)
    {
        var x = _arr[a]; int rank = Math.Max(1, x.Rank), total = x.Total == 0 ? 0 : x.Total / x.Size; var d = new int[rank]; for (int i = 0; i < rank; i++) d[i] = x.Dims.GetValueOrDefault(i); if (total > 0) { int known = 1; int missing = -1; for (int i = 0; i < rank; i++) if (d[i] == 0 && missing < 0) missing = i; else known *= Math.Max(1, d[i]); if (missing >= 0) d[missing] = total / Math.Max(1, known); } return d.Select(v => (Expr)N(Math.Max(1, v))).ToList();
    }
    /// <summary>Replaces constant element numbers by the subscripts they stand for.</summary>
    Expr Resolve(Expr e)
    {
        List<Expr> Args(string n, List<Expr> l, bool str) { if (l.Count == 0 || l[0] is not Fixed f) return l.Select(Resolve).ToList(); var d = Dims(Addr(n)).Select(v => v is NumExpr q ? (int)q.Value : 1).ToList(); int keep = d.Count - (f.Row && str ? 1 : 0) - (l.Count - 1); keep = Math.Max(1, keep); int o = f.Offset; var r = new List<Expr>(); for (int i = keep - 1; i >= 0; i--) { r.Insert(0, N(o % d[i] + 1)); o /= d[i]; } r.AddRange(l.Skip(1).Select(Resolve)); return r; }
        return e switch { IndexExpr x => new IndexExpr(x.Name, Args(x.Name, x.Args, false)), StrIndexExpr s => s with { Args = Args(s.Name, s.Args, true), From = s.From == null ? null : Resolve(s.From), To = s.To == null ? null : Resolve(s.To) }, BinExpr b => new BinExpr(b.Op, Resolve(b.A), Resolve(b.B)), NegExpr n => new NegExpr(Resolve(n.A)), NotExpr n => new NotExpr(Resolve(n.A)), FuncExpr f => new FuncExpr(f.Name, Resolve(f.A)), SliceExpr s => s with { Source = Resolve(s.Source), From = s.From == null ? null : Resolve(s.From), To = s.To == null ? null : Resolve(s.To) }, PairExpr p => new PairExpr(p.Name, Resolve(p.A), Resolve(p.B)), FnExpr f => new FnExpr(f.Name, f.Args.Select(Resolve).ToList()), InkeyExpr { Stream: { } st } => new InkeyExpr(Resolve(st)), _ => e };
    }
    Expr X(Expr e) => Resolve(Tidy(e)); List<Expr> X(List<Expr> l) => l.Select(X).ToList(); JumpTarget? X(JumpTarget? t) => t?.Number == null ? t : new(X(t.Number), null); List<PrintItem> X(List<PrintItem> l) => l.Select(i => i with { A = i.A == null ? null : X(i.A), B = i.B == null ? null : X(i.B) }).ToList();
    Stmt X(Stmt s) => s switch { LetStmt l => new LetStmt(X(l.Target), X(l.Value)), PrintStmt p => new PrintStmt(p.Stream, X(p.Items)), InputStmt i => new InputStmt(X(i.Items)), GotoStmt g => new GotoStmt(X(g.Target)!), GosubStmt g => new GosubStmt(X(g.Target)!), RestoreStmt r => new RestoreStmt(X(r.Target)), ForStmt f => new ForStmt(f.Var, X(f.From), X(f.To), f.Step == null ? null : X(f.Step)), ReadStmt r => new ReadStmt(X(r.Targets)), ColourStmt c => new ColourStmt(c.Name, X(c.Value)), GraphicsStmt g => new GraphicsStmt(g.Name, X(g.Colours), X(g.Args)), SimpleStmt x => new SimpleStmt(x.Name, X(x.Args)), TapeStmt t => t with { Name = X(t.Name), Args = X(t.Args) }, AssetStmt a => a with { Args = X(a.Args) }, _ => s };

    (string Text, int Count, int Bad) Write()
    {
        Loops(); foreach (var (a, x) in _arr) if (x.Dynamic) for (int i = 0; i < x.Rank; i++) _vars.Remove(a + 4 + 2 * i); var w = new BasicWriter { Name = Name }; var data = Data(w); var o = new StringBuilder(); foreach (var f in _fonts) o.Append(f).Append('\n'); o.Append(Assets());
        // Every place that something jumps to starts a line. Everything else that the code shows to be on one line stays together.
        var lines = new List<(int Pc, List<string> Parts, string? Asm)>(); int until = -1; Ir? prev = null; int bad = 0, count = 0;
        foreach (var (name, fn) in _fns.Values.Select(f => (f.Name, f))) lines.Add((-1, new() { w.Text(new DefFnStmt(name, fn.Params.Select(p => _fnParams[p]).ToList(), X(fn.Body!))) }, null));
        foreach (var i in _ir)
        {
            string text; bool join = _lineNumbers.Count > 0 ? lines.Count > 0 && lines[^1].Pc >= 0 && !_lineNumbers.ContainsKey(i.Pc) : i.Pc < until && until <= _bodyEnd && !_targets.Contains(i.Pc) || prev is IrIf || _joined.Contains(i.Pc) && !_targets.Contains(i.Pc);
            switch (i)
            {
                case IrAsm a: { if (a.Why != null) bad++; lines.Add((a.Pc, new(), AsmText(a))); prev = i; continue; }
                case IrIf f: text = w.Text(new IfStmt(X(f.Cond))); until = Math.Max(until, f.Target); break; case IrJump { Kind: "RESTORE" } r: text = r.Target == _dataStart ? "RESTORE" : $"RESTORE \u0001{r.Target}\u0002"; break; case IrJump j: text = $"{j.Kind} \u0001{j.Target}\u0002"; break;
                case IrStore s: { var v = new VarExpr(V(s.Addr, s.Type == '$')); if (!_vars.ContainsKey(s.Addr)) _vars[s.Addr] = s.Type; text = s.Value is Mark { Kind: "READ" } ? w.Text(new ReadStmt(new() { v })) : w.Text(X(new LetStmt(v, s.Value))); break; }
                case IrFor f: text = w.Text(X(new ForStmt(f.Var, f.From, f.To, f.Step))); break; case IrNextF n: text = w.Text(new NextStmt(n.Var)); break; case IrFill f: text = $"DIM {Name(ArrName(f.Addr))}({string.Join(",", (f.Sizes ?? Dims(f.Addr)).Select(d => w.Text(X(d))))})"; break;
                case IrStmt s: text = w.Text(X(s.S)); break; default: throw new InvalidOperationException();
            }
            count++; if (join && lines.Count > 0 && lines[^1].Asm == null && lines[^1].Pc >= 0) lines[^1].Parts.Add(text); else lines.Add((i.Pc, new() { text }, null)); prev = i;
        }
        // Numbers: the original ones when the program kept them, otherwise tens.
        int no = 0; var num = new Dictionary<int, int>(); var numbered = new List<int>(); bool original = _lineNumbers.Count > 0; foreach (var l in lines) { if (original && l.Pc >= 0 && (_lineNumbers.TryGetValue(l.Pc, out int n) || l.Asm != null && _lineNumbers.TryGetValue(l.Pc - 6, out n)) && n > no) no = n; else { no = original ? no + 1 : no + 10; while (data.Any(d => d.Line == no)) no++; } numbered.Add(no); if (l.Pc >= 0 && !num.ContainsKey(l.Pc)) num[l.Pc] = no; }
        int After(int pc) => num.TryGetValue(pc, out int n) ? n : lines.Select((l, i) => (l.Pc, numbered[i])).Where(x => x.Pc >= pc).Select(x => x.Item2).DefaultIfEmpty(-1).First(); int endLine = no + 10; bool needEnd = false; var dataLine = new Dictionary<int, int>(); int dn = endLine + (original ? 1 : 0); if (dn < 9000 && !original) dn = Math.Max(dn, 9000 > no ? 9000 : dn); foreach (var (a, txt, nn) in data) { int k = nn > 0 ? nn : dn; dataLine[a] = k; if (nn <= 0) dn += data.Count > 90 ? 1 : 10; }
        string Fix(string t) => System.Text.RegularExpressions.Regex.Replace(t, "\u0001(\\d+)\u0002", m => { int a = int.Parse(m.Groups[1].Value); if (dataLine.TryGetValue(a, out int d)) return d.ToString(); int n = After(a); if (n < 0) { needEnd = true; return endLine.ToString(); } return n.ToString(); });
        var all = new List<(int, string)>(); for (int i = 0; i < lines.Count; i++) all.Add((numbered[i], lines[i].Asm is { } asm ? $"{numbered[i]} ASM\n{asm}END ASM" : $"{numbered[i]} {Fix(Lines(lines[i].Parts))}")); if (needEnd) all.Add((endLine, $"{endLine} REM end")); foreach (var (a, txt, _) in data) all.Add((dataLine[a], $"{dataLine[a]} {txt}")); foreach (var (_, t) in all.OrderBy(x => x.Item1)) o.Append(t).Append('\n'); return (o.ToString(), count, bad);
    }
    /// <summary>IF is followed by its statement without a colon.</summary>
    static string Lines(List<string> p) { var s = new StringBuilder(); foreach (var t in p) { if (s.Length > 0) s.Append(s.ToString().EndsWith(" THEN") ? " " : ": "); s.Append(t); } return s.ToString().EndsWith(" THEN") ? s + " REM" : s.ToString(); }
    string ArrName(int a) => $"a{a}{(_arr[a].Str ? "$" : "")}";

    string AsmText(IrAsm a)
    {
        var s = new StringBuilder(); if (a.Why != null) s.Append($"; {a.Why.Replace('\n', ' ')}\n"); var inner = new HashSet<int>(); var code = new List<Z80Instruction>(); for (int p = a.Pc; p < a.End;) { var i = Z80Decoder.Decode(x => (byte)Math.Max(0, B(x)), p); code.Add(i); if (i.Target is int t && t >= a.Pc && t < a.End) inner.Add(t); if (i.Word is int d && d >= a.Pc && d < a.End) inner.Add(d); p += i.Length; } var starts = code.Select(i => i.Address).ToHashSet();
        string? L(int x) => _asmTargets.Contains(x) ? Name($"l{x}") : inner.Contains(x) && starts.Contains(x) ? $"m{x}" : _vars.TryGetValue(x, out char t) && t != '$' && _names.ContainsKey(V(x)) ? "v_" + Name(V(x)) : null; foreach (var i in code) { if (_asmTargets.Contains(i.Address)) s.Append(Name($"l{i.Address}")).Append(":\n"); else if (inner.Contains(i.Address)) s.Append($"m{i.Address}:\n"); s.Append("        ").Append(i.Address + i.Length > a.End ? "DEFB " + string.Join(",", i.Bytes.Take(a.End - i.Address)) : i.ToText(L)).Append('\n'); } return s.ToString();
    }

    /// <summary>DATA is folded into tables. It goes at the end of the listing, split wherever a RESTORE points.</summary>
    List<(int Address, string Text, int Line)> Data(BasicWriter w)
    {
        var r = new List<(int, string, int)>(); if (_dataStart < 0) return r; var lineAt = new Dictionary<int, int>(); if (_rt.TryGetValue("rt_rest", out int rr)) for (int t = W(rr + 2); t + 3 < _end; t += 4) { if (W(t) == 0xFFFF) break; lineAt[W(t + 2)] = W(t); _dataRefs.Add(W(t + 2)); }
        bool general = _rt.ContainsKey("rt_read"), bytes = _rt.ContainsKey("rt_rdb") || !general && !_rt.ContainsKey("rt_rdw"); int end = _bss; if (general) { } else { var user = new[] { "rt_rdb", "rt_rdw", "rt_blk" }.Where(_rt.ContainsKey).Select(n => (n, a: _rt[n])).First(); for (int p = user.a; p < user.a + 14; p++) if (B(p) == 0x11 && W(p + 1) > _dataStart) { end = W(p + 1) - (user.n == "rt_blk" ? 1 : 0); break; } }
        var items = new List<Expr>(); int start = _dataStart, a = _dataStart; void Cut(int at) { if (items.Count > 0) r.Add((start, w.Text(new DataStmt(items.ToList())), lineAt.GetValueOrDefault(start))); items.Clear(); start = at; }
        while (a < end)
        {
            if (a > start && (_dataRefs.Contains(a) || items.Count >= 40 && false)) Cut(a); if (!general) { if (bytes) items.Add(N(B(a++))); else { items.Add(Signed(N(W(a)))); a += 2; } continue; }
            int k = B(a++); if (k == 255) { a--; break; } switch (k) { case 0: items.Add(new NumExpr(SpectrumFloat.Decode(Slice(a, 5)))); a += 5; break; case 1: items.Add(Signed(N(W(a)))); a += 2; break; case 2: { int n = W(a); items.Add(new StrExpr(Slice(a + 2, n))); a += 2 + n; break; } case 3: { int t = W(a); a += 2; Reset(); int pc = _pc; _pc = t; bool ok = true; try { while (B(_pc) != 0xC9 || _tests.Count > 0) if (!Expression()) { ok = false; break; } } catch (Unknown) { ok = false; } items.Add(ok && _f.Count > 0 ? X(PopF()) : N(0)); if (!ok) _notes.Add("One DATA expression could not be rebuilt"); _pc = pc; Reset(); break; } case 4: items.Add(N(B(a++))); break; default: _notes.Add("The DATA table could not be read completely"); a = end; break; }
        }
        Cut(a); return r;
    }

    string Assets()
    {
        var s = new StringBuilder(); int bank = -1; byte At(int key, int i) { int b = (key >> 16) - 1, ad = key & 0xFFFF; return b >= 0 ? _banks.TryGetValue(b, out var d) && ad - 0xC000 + i < d.Length ? d[ad - 0xC000 + i] : (byte)0 : (byte)Math.Max(0, B(ad + i)); } byte[] Get(int k, int o, int n) => Enumerable.Range(o, n).Select(i => At(k, i)).ToArray();
        foreach (var (key, (kind, _, _)) in _assets.OrderBy(a => a.Key))
        {
            if (kind == "FONT") continue; int b = (key >> 16) - 1; if (b != bank) { s.Append(b < 0 ? "#BANK MAIN\n" : $"#BANK {b}\n"); bank = b; }
            if (kind == "SPRITE") { int w = At(key, 0), h = At(key, 1); s.Append(PixelArt.FromBytes(Get(key, 2, w * h), w * 8, h).ToSprite(Name($"s{key}"))).Append('\n'); }
            else if (kind == "TILES") { int n = At(key, 0); s.Append(AssetBlocks.Tiles(Name($"t{key}"), Enumerable.Range(0, n).Select(i => (PixelArt.FromBytes(Get(key, 1 + n + i * 8, 8), 8, 8), At(key, 1 + i))))).Append('\n'); }
            else { int w = At(key, 0), h = At(key, 1); bool rle = At(key, 2) != 0; byte[] cells; if (rle) { var raw = Get(key, 3, 4 + w * h * 2); cells = Rle.Unpack(raw); if (cells.Length > w * h) cells = cells[..(w * h)]; } else cells = Get(key, 3, w * h); s.Append(AssetBlocks.Map(Name($"m{key}"), w, h, cells, rle)).Append('\n'); }
        }
        if (bank >= 0) s.Append("#BANK MAIN\n"); return s.ToString();
    }
    /// <summary>Directives that fix every variable to the type seen in the machine code.</summary>
    string TypeLines()
    {
        var g = _vars.Where(v => v.Value != '$' && _names.ContainsKey(V(v.Key))).GroupBy(v => v.Value).ToDictionary(x => x.Key, x => string.Join(",", x.Select(v => Name(V(v.Key))))); foreach (var (a, x) in _arr) if (!x.Str && _names.TryGetValue(ArrName(a), out var n)) { char t = x.Size == 5 ? 'f' : x.Size == 2 ? 'i' : 'b'; g[t] = g.TryGetValue(t, out var old) ? old + "," + n : n; }
        var s = new StringBuilder(); foreach (var (k, word) in new[] { ('i', "INT"), ('b', "BYTE"), ('f', "FLOAT") }) if (g.TryGetValue(k, out var l)) s.Append($"#{word} {l}\n"); return s.ToString();
    }
}

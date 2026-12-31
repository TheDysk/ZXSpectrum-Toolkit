using ZXSpec.Core.Formats;
using System.Text;
using ZXSpec.Core.Basic;
using ZXSpec.Core.Graphics;
namespace ZXSpec.Core.Compiler;

/// <summary>Parses Sinclair BASIC text (numbered or label based) with the suite's # directives into an AST.</summary>
public sealed class BasicParser
{
    enum T { End, Kw, Id, Num, Str, Sym }
    readonly record struct Tok(T Type, string Text, double Num, byte[]? Bytes, bool SpaceBefore);
    List<Tok> _t = new(); int _p, _src, _line; readonly ParsedProgram _prog = new(); readonly Func<string, byte[]>? _files; int _bank = -1;
    public BasicParser(Func<string, byte[]>? files = null) => _files = files;
    CompileException Err(string m) => new(m, _src);

    // ---- lexer ----
    static readonly HashSet<string> Ext = new(StringComparer.OrdinalIgnoreCase) { "SPRITE", "MAP", "FLIP", "BANK" };
    List<Tok> Lex(string s, out byte[]? rem)
    {
        var r = new List<Tok>(); rem = null; int i = 0; bool sp = false, bin = false;
        while (i < s.Length)
        {
            char c = s[i]; if (c is ' ' or '\t') { i++; sp = true; continue; }
            if (c == '"') { var b = new List<byte>(); i++; while (true) { if (i >= s.Length) throw Err("Missing closing quote"); if (s[i] == '"') { if (i + 1 < s.Length && s[i + 1] == '"') { b.Add(34); i += 2; continue; } i++; break; } ZxCharset.Encode(s, ref i, b); } r.Add(new(T.Str, "", 0, b.ToArray(), sp)); sp = false; continue; }
            if (BasicTokenizer.Match(s, i) is { } m)
            { string n = Tokens.Name(m.Code); i += m.Len; r.Add(new(T.Kw, n, 0, null, sp)); sp = false; bin = n == "BIN"; if (n == "REM") { if (i < s.Length && s[i] == ' ') i++; var b = new List<byte>(); while (i < s.Length) ZxCharset.Encode(s, ref i, b); rem = b.ToArray(); break; } continue; }
            if (char.IsDigit(c) || c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1]))
            {
                int st = i; double v = 0; if (bin) { while (i < s.Length && s[i] is '0' or '1') v = v * 2 + s[i++] - '0'; r.RemoveAt(r.Count - 1); bin = false; }
                else { while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++; if (i < s.Length && s[i] is 'e' or 'E') { int j = i + 1; if (j < s.Length && s[j] is '+' or '-') j++; if (j < s.Length && char.IsDigit(s[j])) { while (j < s.Length && char.IsDigit(s[j])) j++; i = j; } } if (!SpectrumFloat.TryParse(s[st..i], out v)) throw Err($"Bad number '{s[st..i]}'"); }
                r.Add(new(T.Num, s[st..i], v, null, sp)); sp = false; continue;
            }
            if (c == '$' && i + 1 < s.Length && Uri.IsHexDigit(s[i + 1])) { int st = ++i; while (i < s.Length && Uri.IsHexDigit(s[i])) i++; r.Add(new(T.Num, "", Convert.ToInt32(s[st..i], 16), null, sp)); sp = false; continue; }
            if (char.IsLetter(c) || c == '_') { int st = i; while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++; if (i < s.Length && s[i] is '$' or '%') i++; r.Add(new(T.Id, s[st..i].ToLowerInvariant(), 0, null, sp)); sp = false; continue; }
            if ("+-*/^=<>(),;:'#@".Contains(c) || c == '↑') { r.Add(new(T.Sym, c == '↑' ? "^" : c.ToString(), 0, null, sp)); i++; sp = false; continue; }
            throw Err($"Unexpected character '{c}'");
        }
        r.Add(new(T.End, "", 0, null, false)); return r;
    }
    Tok Cur => _t[_p]; bool IsSym(string s) => Cur.Type == T.Sym && Cur.Text == s; bool IsKw(string s) => Cur.Type == T.Kw && Cur.Text == s; bool AtEnd => Cur.Type == T.End || IsSym(":");
    bool Sym(string s) { if (IsSym(s)) { _p++; return true; } return false; } bool Kw(string s) { if (IsKw(s)) { _p++; return true; } return false; } void Need(string s) { if (!Sym(s)) throw Err($"Expected '{s}'"); }
    string Id() { if (Cur.Type != T.Id) throw Err("Expected a name"); var n = _t[_p++].Text; while (!n.EndsWith('$') && !n.EndsWith('%') && Cur.Type == T.Id) n += _t[_p++].Text; return n; }

    // ---- program structure ----
    public ParsedProgram Parse(string text)
    {
        var src = text.Replace("\r", "").Split('\n'); int last = 0; bool numbered = false, ended = false; int addr = EmbeddedCode.Prog; bool lead = true;
        for (int i = 0; i < src.Length; i++)
        {
            _src = i + 1; _line = -1; var s = src[i].Trim(); if (s.Length == 0) continue;
            try
            {
                if (s[0] == '#') { Directive(s, src, ref i); if (_address is int fixedAt) { addr = fixedAt - 5; lead = false; _address = null; } continue; }
                if (s.StartsWith("//") || s[0] == '\'') continue;
                int k = 0; while (k < s.Length && char.IsDigit(s[k])) k++; var ln = new SourceLine { Src = _src };
                if (k > 0) { ln.Number = int.Parse(s[..Math.Min(k, 6)]); ln.Numbered = true; if (ln.Number > 65535) throw Err($"Line number {s[..k]} is too big"); if (numbered && ln.Number <= last && !_stored) throw Err($"Line {ln.Number} is out of order"); last = ln.Number; numbered = true; s = s[k..].Trim(); } else ln.Number = last;
                _line = ln.Numbered ? ln.Number : -1;
                if (s.StartsWith('@')) { int e = 1; while (e < s.Length && (char.IsLetterOrDigit(s[e]) || s[e] == '_')) e++; ln.Label = s[1..e].ToLowerInvariant(); if (ln.Label.Length == 0) throw Err("Empty label name"); s = s[e..].TrimStart(':', ' '); }
                if (s.Equals("ASM", StringComparison.OrdinalIgnoreCase)) { var al = new List<string>(); int first = i + 2; while (true) { if (++i >= src.Length) throw Err("ASM without END ASM"); var e = src[i].Trim(); int q = 0; while (q < e.Length && char.IsDigit(e[q])) q++; if (e[q..].Trim().Equals("END ASM", StringComparison.OrdinalIgnoreCase)) break; al.Add(src[i]); } if (_bank >= 0) _prog.BankAsm.Add((_bank, al, first)); else { ln.Stmts.Add(new AsmStmt(al, first) { Src = _src, Line = _line }); _prog.Lines.Add(ln); } lead = false; continue; }
                if (s.Length > 0)
                {
                    _t = Lex(s, out var rem); _p = 0; bool only = rem != null && ln.Numbered && _t.Count == 2; if (!only) lead = false; if (only) _prog.Rems.Add(new(ln.Number, addr + 5, rem!, lead, _src));
                    // The ROM stops at a line number of 16384 or more, so what follows is never run.
                    if (ln.Number >= EmbeddedCode.EndOfProgram && !ended) { ended = true; _prog.Diagnostics.Add(new(false, _src, _line, $"A Spectrum takes line {ln.Number} as the end of the program, so nothing from here on is run")); }
                    if (only) addr += 6 + rem!.Length; else try { addr += 5 + BasicTokenizer.TokenizeLine(s).Length; } catch (FormatException) { } if (ended) continue; if (ln.Number > 9999 && !only) _prog.Diagnostics.Add(new(false, _src, _line, $"Line {ln.Number} cannot be edited or listed properly on a Spectrum")); Statements(ln, rem);
                }
                _prog.Lines.Add(ln);
            }
            catch (CompileException e) { _prog.Diagnostics.Add(new(true, e.SourceLine, _line, e.Message)); }
            catch (FormatException e) { _prog.Diagnostics.Add(new(true, _src, _line, e.Message)); }
        }
        return _prog;
    }
    void Statements(SourceLine ln, byte[]? rem)
    {
        while (Cur.Type != T.End)
        {
            if (Sym(":")) continue; int before = ln.Stmts.Count; var st = Statement(rem); st.Src = _src; st.Line = _line; ln.Stmts.Add(st); if (st is IfStmt) continue; if (st is RemStmt) break; if (Cur.Type != T.End && !Sym(":")) throw Err($"Unexpected '{(Cur.Type == T.Str ? "\"" : Cur.Text)}'");
        }
    }
    JumpTarget Target() { if (Sym("@")) return new(null, Id()); return new(Num(), null); }
    Expr Num() { var e = Expression(); if (e.IsString) throw Err("A number is needed here, not a string"); return e; }
    Expr Str() { var e = Expression(); if (!e.IsString) throw Err("A string is needed here, not a number"); return e; }
    List<Expr> Nums(int n) { var l = new List<Expr>(); for (int i = 0; i < n; i++) { if (i > 0) Need(","); l.Add(Num()); } return l; }
    static readonly string[] Colours = { "INK", "PAPER", "FLASH", "BRIGHT", "INVERSE", "OVER" };

    Stmt Statement(byte[]? rem)
    {
        if (Cur.Type == T.Id)
        {
            if (Ext.Contains(Cur.Text) && _t[_p + 1] is var nx && !(nx.Type == T.Sym && nx.Text is "=" or "(")) return Extension();
            if (_t.Skip(_p).TakeWhile(t => !(t.Type == T.Sym && t.Text == ":")).Any(t => t.Type == T.Sym && t.Text == "=")) return Let(); throw Err($"Unknown command '{Cur.Text}'");
        }
        if (Cur.Type != T.Kw) throw Err($"Expected a command, found '{Cur.Text}'"); string k = _t[_p++].Text;
        switch (k)
        {
            case "REM": return new RemStmt(rem ?? Array.Empty<byte>());
            case "LET": return Let();
            case "PRINT": return new PrintStmt(2, PrintItems(false)); case "LPRINT": return new PrintStmt(3, PrintItems(false)); case "INPUT": return new InputStmt(PrintItems(true));
            case "GO TO": return new GotoStmt(Target()); case "GO SUB": return new GosubStmt(Target()); case "RESTORE": return new RestoreStmt(AtEnd ? null : Target()); case "RUN": return new RunStmt(AtEnd ? null : Target());
            case "IF": { var c = Num(); if (!Kw("THEN")) throw Err("Expected THEN"); return new IfStmt(c); }
            case "FOR": { var v = Id(); if (v.EndsWith('$')) throw Err("FOR needs a numeric variable"); Need("="); var a = Num(); if (!Kw("TO")) throw Err("Expected TO"); var b = Num(); return new ForStmt(v, a, b, Kw("STEP") ? Num() : null); }
            case "NEXT": return new NextStmt(Id());
            case "DIM": { var n = Id(); Need("("); var d = new List<Expr> { Num() }; while (Sym(",")) d.Add(Num()); Need(")"); return new DimStmt(n, d); }
            case "READ": { var l = new List<Expr> { LValue() }; while (Sym(",")) l.Add(LValue()); return new ReadStmt(l); }
            case "DATA": { var l = new List<Expr> { Expression() }; while (Sym(",")) l.Add(Expression()); return new DataStmt(l); }
            case "DEF FN": { var n = Id(); Need("("); var ps = new List<string>(); if (!Sym(")")) { do ps.Add(Id()); while (Sym(",")); Need(")"); } Need("="); var b = Expression(); if (b.IsString != n.EndsWith('$')) throw Err($"FN {n} returns the wrong type"); return new DefFnStmt(n, ps, b); }
            case "INK": case "PAPER": case "FLASH": case "BRIGHT": case "INVERSE": case "OVER": case "BORDER": return new ColourStmt(k, Num());
            case "PLOT": case "DRAW": case "CIRCLE":
                { var col = new List<PrintItem>(); while (Cur.Type == T.Kw && Colours.Contains(Cur.Text)) { var n = _t[_p++].Text; col.Add(new(n, Num())); if (!Sym(";")) Need(","); } var a = Nums(k == "CIRCLE" ? 3 : 2); if (k == "DRAW" && Sym(",")) a.Add(Num()); return new GraphicsStmt(k, col, a); }
            case "POKE": case "OUT": case "BEEP": return new SimpleStmt(k, Nums(2));
            case "PAUSE": return new SimpleStmt(k, Nums(1));
            case "RANDOMIZE": case "CLEAR": case "LIST": case "LLIST": if (Sym("#")) { Num(); Sym(","); } return new SimpleStmt(k, AtEnd ? new() : Nums(1));
            case "CLS": case "NEW": case "STOP": case "RETURN": case "CONTINUE": case "COPY": case "SPECTRUM": return new SimpleStmt(k, new());
            case "CAT": return new SimpleStmt(k, AtEnd ? new() : new() { Expression() });
            case "OPEN #": { var n = Num(); if (!Sym(";")) Need(","); return new SimpleStmt(k, new() { n, Str() }); }
            case "CLOSE #": return new SimpleStmt(k, Nums(1));
            case "ERASE": case "FORMAT": return new SimpleStmt(k, new() { Str() });
            case "MOVE": { var a = Str(); if (!Kw("TO")) throw Err("Expected TO"); return new SimpleStmt(k, new() { a, Str() }); }
            case "PLAY": { var l = new List<Expr> { Str() }; while (Sym(",")) l.Add(Str()); return new SimpleStmt(k, l); }
            case "SAVE": case "LOAD": case "VERIFY": case "MERGE":
                {
                    var n = Str(); if (AtEnd) return new TapeStmt(k, n, "PROGRAM", new(), null); if (Kw("SCREEN$")) return new TapeStmt(k, n, "SCREEN$", new(), null); if (Kw("LINE")) return new TapeStmt(k, n, "PROGRAM", Nums(1), null);
                    if (Kw("CODE")) { var a = new List<Expr>(); if (!AtEnd) { a.Add(Num()); if (Sym(",")) a.Add(Num()); } return new TapeStmt(k, n, "CODE", a, null); } if (Kw("DATA")) { var v = Id(); Need("("); Need(")"); return new TapeStmt(k, n, "DATA", new(), v); } throw Err("Expected CODE, SCREEN$, LINE or DATA");
                }
        }
        throw Err($"'{k}' cannot start a statement");
    }
    Stmt Extension()
    {
        string k = _t[_p++].Text.ToUpperInvariant(); if (k == "BANK") return new SimpleStmt("BANK", Nums(1)); if (k == "FLIP") return new SimpleStmt("FLIP", AtEnd ? new() : Nums(1)); Sym("@"); var n = Id(); Need(",");
        if (k == "SPRITE") { var a = Nums(2); if (Sym(",")) a.Add(Num()); return new AssetStmt(k, n, "", a); } Sym("@"); var tiles = Id(); Need(","); return new AssetStmt(k, n, tiles, Nums(2));
    }
    Stmt Let() { var l = LValue(); Need("="); var v = Expression(); if (v.IsString != l.IsString) throw Err(l.IsString ? "A string is needed after =" : "A number is needed after ="); return new LetStmt(l, v); }
    Expr LValue()
    {
        var n = Id(); if (!IsSym("(")) return new VarExpr(n); if (n.EndsWith('$')) return StringSubscript(n); _p++; var a = new List<Expr> { Num() }; while (Sym(",")) a.Add(Num()); Need(")"); return new IndexExpr(n, a);
    }
    List<PrintItem> PrintItems(bool input)
    {
        var l = new List<PrintItem>(); if (Sym("#")) { l.Add(new("#", Num())); }
        while (!AtEnd)
        {
            if (Cur.Type == T.Sym && Cur.Text is ";" or "," or "'") { l.Add(new(_t[_p++].Text)); continue; } if (Sym("#")) { l.Add(new("#", Num())); continue; } if (Kw("AT")) { var a = Num(); Need(","); l.Add(new("AT", a, Num())); continue; } if (Kw("TAB")) { l.Add(new("TAB", Num())); continue; } if (Cur.Type == T.Kw && Colours.Contains(Cur.Text)) { var n = _t[_p++].Text; l.Add(new(n, Num())); continue; }
            if (input) { if (Kw("LINE")) { var v = LValue(); if (!v.IsString) throw Err("INPUT LINE needs a string variable"); l.Add(new("LINE", v)); continue; } if (Cur.Type == T.Id) { l.Add(new("VAR", LValue())); continue; } if (Sym("(")) { var e = Expression(); Need(")"); l.Add(new("EXPR", e)); continue; } if (Cur.Type != T.Str) throw Err("INPUT needs a variable or a prompt"); l.Add(new("EXPR", new StrExpr(_t[_p++].Bytes!))); continue; }
            l.Add(new("EXPR", Expression()));
        }
        return l;
    }

    // ---- expressions: Sinclair priorities ----
    static int Prec(string o) => o switch { "OR" => 2, "AND" => 3, "=" or "<" or ">" or "<=" or ">=" or "<>" => 5, "+" or "-" => 6, "*" or "/" => 8, "^" => 10, _ => 0 };
    public Expr Expression(int min = 2)
    {
        var a = Primary();
        while (true)
        {
            string? op = Cur.Type == T.Sym && Cur.Text is "+" or "-" or "*" or "/" or "^" or "=" or "<" or ">" ? Cur.Text : Cur.Type == T.Kw && Cur.Text is "AND" or "OR" or "<=" or ">=" or "<>" ? Cur.Text : null; if (op == null || Prec(op) < min) return a; _p++; var b = Expression(Prec(op) + 1);
            if (op == "AND") { if (b.IsString) throw Err("AND needs a number on the right"); } else if (Prec(op) == 5 || op == "+") { if (a.IsString != b.IsString) throw Err($"Cannot mix a string and a number with '{op}'"); } else if (a.IsString || b.IsString) throw Err($"'{op}' needs numbers"); a = new BinExpr(op, a, b);
        }
    }
    Expr StringSubscript(string n)
    {
        Need("("); var a = new List<Expr>(); if (Sym(")")) return new SliceExpr(new VarExpr(n), null, null, false);
        while (true)
        {
            Expr? f = IsKw("TO") ? null : Num(); if (Kw("TO")) { Expr? t = IsSym(")") ? null : Num(); Need(")"); return new StrIndexExpr(n, a, f, t, true); } a.Add(f!); if (Sym(")")) return new StrIndexExpr(n, a, null, null, false); Need(",");
        }
    }
    Expr Primary()
    {
        if (Sym("-")) { var e = Expression(10); if (e.IsString) throw Err("A number is needed after -"); return e is NumExpr c ? new NumExpr(-c.Value) : new NegExpr(e); }
        if (Sym("+")) return Expression(10); if (Kw("NOT")) { var e = Expression(5); if (e.IsString) throw Err("NOT needs a number"); return new NotExpr(e); }
        var p = Atom(); while (p.IsString && IsSym("(") && p is not StrIndexExpr { HasSlice: false }) p = Slice(p); if (p is StrIndexExpr && IsSym("(")) p = Slice(p); return p;
    }
    Expr Slice(Expr s) { Need("("); if (Sym(")")) return s; Expr? f = IsKw("TO") ? null : Num(); if (Kw("TO")) { Expr? t = IsSym(")") ? null : Num(); Need(")"); return new SliceExpr(s, f, t, false); } Need(")"); return new SliceExpr(s, f, null, true); }
    Expr Arg(bool str) { var e = Primary(); if (e.IsString != str) throw Err(str ? "This function needs a string" : "This function needs a number"); return e; }
    Expr Atom()
    {
        var t = Cur;
        switch (t.Type)
        {
            case T.Num: _p++; return new NumExpr(t.Num); case T.Str: _p++; return new StrExpr(t.Bytes!);
            case T.Sym when t.Text == "(": { _p++; var e = Expression(); Need(")"); return e; }
            case T.Sym when t.Text == "@": _p++; return new AddressExpr(Id());
            case T.Id: { var n = Id(); if (!IsSym("(")) return new VarExpr(n); if (n.EndsWith('$')) return StringSubscript(n); _p++; var a = new List<Expr> { Num() }; while (Sym(",")) a.Add(Num()); Need(")"); return new IndexExpr(n, a); }
            case T.Kw:
                _p++;
                switch (t.Text)
                {
                    case "PI": return new NumExpr(Math.PI); case "RND": return new RndExpr(); case "INKEY$": return new InkeyExpr(Sym("#") ? Arg(false) : null); case "BIN": return new NumExpr(0);
                    case "FN": { var n = Id(); Need("("); var a = new List<Expr>(); if (!Sym(")")) { do a.Add(Expression()); while (Sym(",")); Need(")"); } return new FnExpr(n, a); }
                    case "POINT": case "ATTR": case "SCREEN$": { Need("("); var a = Num(); Need(","); var b = Num(); Need(")"); return new PairExpr(t.Text, a, b); }
                    case "CODE": case "LEN": case "VAL": case "VAL$": return new FuncExpr(t.Text, Arg(true));
                    case "USR": { var a = Primary(); return new FuncExpr(a.IsString ? "USRUDG" : "USR", a); }
                    case "SIN": case "COS": case "TAN": case "ASN": case "ACS": case "ATN": case "LN": case "EXP": case "INT": case "SQR": case "SGN": case "ABS": case "PEEK": case "IN": case "STR$": case "CHR$": return new FuncExpr(t.Text, Arg(false));
                }
                throw Err($"'{t.Text}' cannot be used in an expression");
        }
        throw Err(t.Type == T.End ? "Something is missing at the end of this statement" : $"Unexpected '{t.Text}' in an expression");
    }

    // ---- directives ----
    int IntArg(string s) { s = s.Trim(); if (s.StartsWith('$')) return Convert.ToInt32(s[1..], 16); return int.TryParse(s, out int v) ? v : throw Err($"'{s}' is not a whole number"); }
    byte[] Load(string f) => _files == null ? throw Err("Files cannot be included here") : _files(f.Trim().Trim('"'));
    static List<string> Args(string s) { var l = new List<string>(); int st = 0; bool q = false; for (int i = 0; i <= s.Length; i++) { if (i < s.Length && s[i] == '"') q = !q; if (i == s.Length || s[i] == ',' && !q) { var a = s[st..i].Trim(); if (a.Length > 0) l.Add(a); st = i + 1; } } return l; }
    int? _address; bool _stored;
    static byte[] Hex(IEnumerable<string> l) { var t = string.Concat(l.Select(x => { int c = x.IndexOf(';'); return c < 0 ? x : x[..c]; })).Replace(" ", "").Replace(",", "").Replace("$", ""); if (t.Length % 2 != 0 || t.Any(c => !Uri.IsHexDigit(c))) throw new FormatException("#BLOCK needs pairs of hex digits, such as 01 D2 04 C9"); return Compat.FromHex(t); }
    int AddressArg(string t) { int v = IntArg(t); return v is >= 0 and <= 65535 ? v : throw Err($"{v} is not an address"); }
    void Directive(string s, string[] src, ref int i)
    {
        int e = 1; while (e < s.Length && (char.IsLetter(s[e]) || s[e] == '_')) e++; string d = s[1..e].ToUpperInvariant(), rest = s[e..].Trim(); if (d.Length == 0) return; var a = Args(rest);
        List<string> Body(ref int k) { var l = new List<string>(); while (true) { if (++k >= src.Length) throw Err($"#{d} without #END"); var t = src[k].Trim(); if (t.StartsWith("#END", StringComparison.OrdinalIgnoreCase) || t.Equals("END " + d, StringComparison.OrdinalIgnoreCase)) return l; if (t.Length > 0 && !t.StartsWith("//")) l.Add(t); } }
        string Name() => a.Count > 0 ? a[0].TrimStart('@').ToLowerInvariant() : throw Err($"#{d} needs a name"); void Add(Asset x) { x.Bank = _bank; x.Src = _src; if (_prog.Assets.Any(y => y.Name == x.Name && y.Kind != "FONT")) throw Err($"'{x.Name}' is already defined"); _prog.Assets.Add(x); }
        switch (d)
        {
            case "ORG": _prog.Org = IntArg(rest); return; case "MODEL": _prog.Model = rest; return; case "BASIC_ONLY": return; case "STORED_ORDER": _stored = true; return; case "ADDRESS": _address = AddressArg(rest); return;
            case "RESERVE": { if (a.Count != 2) throw Err("Use #RESERVE address,length"); int at = AddressArg(a[0]), n = IntArg(a[1]); if (n < 1) throw Err("The length must be 1 or more"); _prog.Reserved.Add(new(at, Math.Min(65536, at + n), $"#RESERVE {at},{n}")); return; }
            case "BLOCKS": { var f = rest.Trim('"'); var m = MediaIO.Parse(Load(rest), MediaIO.ExtensionOf(f), f); if (m.Container == null) throw Err("#BLOCKS needs a tape or disk"); _prog.Blocks.AddRange(BasicCompiler.Following(m.Container)); return; }
            case "BLOCK": { if (a.Count < 2) throw Err("Use #BLOCK name,address"); var nm = a[0].Trim('"'); if (nm.Length > 10) throw Err("Tape names have up to 10 characters"); int at = AddressArg(a[1]); var d2 = a.Count > 2 ? Load(a[2]) : Hex(Body(ref i)); if (d2.Length == 0) throw Err("#BLOCK is empty"); if (at + d2.Length > 65536) throw Err($"{d2.Length} bytes at {at} run past the end of memory"); _prog.Blocks.Add(MediaFile.Code(nm, at, d2)); return; }
             case "BREAK": _prog.Break = !rest.Equals("OFF", StringComparison.OrdinalIgnoreCase); return; case "SCREEN": _prog.Screen = ToScreen(Load(rest)); return;
            case "INT": case "INTEGER": case "BYTE": case "FLOAT": { var ty = d == "INTEGER" ? "INT" : d; foreach (var v in a) if (v.Equals("ALL", StringComparison.OrdinalIgnoreCase)) _prog.AllType = ty; else _prog.Types[v.TrimEnd('(', ')').ToLowerInvariant()] = ty; return; }
            case "BANK": _bank = rest.Equals("MAIN", StringComparison.OrdinalIgnoreCase) || rest.Length == 0 ? -1 : IntArg(rest); if (_bank > 7 || _bank is 2 or 5) throw Err("Use banks 0, 1, 3, 4, 6 or 7: banks 2 and 5 are always in main memory"); return;
            case "INCBIN": if (a.Count < 2) throw Err("Use #INCBIN name,\"file\""); Add(new Asset { Kind = "BIN", Name = Name(), Data = Load(a[1]) }); return;
            case "SPRITE":
                {
                    if (a.Count == 2 && a[1].StartsWith('"')) { var b = Bitmap.Load(Load(a[1])); Add(MakeSprite(Name(), Rows(b), b.Width, b.Height)); return; } if (a.Count < 3) throw Err("Use #SPRITE name,width,height"); int w = IntArg(a[1]), h = IntArg(a[2]); if (w is < 1 or > 256 || h is < 1 or > 192) throw Err("Sprite size is out of range");
                    if (a.Count == 4) { var b = Bitmap.Load(Load(a[3])); Add(MakeSprite(Name(), Rows(b), w, h)); return; } Add(MakeSprite(Name(), Body(ref i), w, h)); return;
                }
            case "UDG":
                {
                    var tiles = new List<byte>(); var at = new List<byte>(); var rows = new List<string>(); foreach (var l0 in Body(ref i)) { var l = l0; if (l.StartsWith("attr", StringComparison.OrdinalIgnoreCase)) { if (tiles.Count / 8 != at.Count + 1) throw Err("attr must follow a complete 8-row tile"); at.Add((byte)IntArg(l[4..].Trim(' ', '='))); continue; } if (l.Contains(',')) { var v = l.Split(',').Select(IntArg).ToArray(); if (v.Length != 8) throw Err("A tile needs 8 values"); Sync(); tiles.AddRange(v.Select(x => (byte)x)); continue; } rows.Add(l); if (rows.Count == 8) { Sync(); foreach (var r in rows) tiles.Add(Bits(r, 8)[0]); rows.Clear(); } }
                    if (rows.Count > 0) throw Err("Tiles need 8 rows each"); Sync(); if (tiles.Count == 0) throw Err("#UDG has no tiles"); int n = tiles.Count / 8; var nm = Name(); void Sync() { while (at.Count < tiles.Count / 8) at.Add(255); }
                    if (nm.Length == 1 && nm[0] is >= 'a' and <= 'u') { if (nm[0] - 'a' + n > 21) throw Err("Too many UDGs: letters stop at U"); Add(new Asset { Kind = "FONT", Name = nm, Data = tiles.ToArray(), Width = nm[0] - 'a', Info = $"{n} UDG characters" }); }
                    else { if (n > 255) throw Err("A tile set can hold 255 tiles"); Add(new Asset { Kind = "TILES", Name = nm, Data = new[] { (byte)n }.Concat(at).Concat(tiles).ToArray(), Info = $"{n} tiles" }); } return;
                }
            case "MAP":
                {
                    if (a.Count < 3) throw Err("Use #MAP name,width,height[,RLE]"); int w = IntArg(a[1]), h = IntArg(a[2]); if (w is < 1 or > 32 || h is < 1 or > 24) throw Err("Maps can be up to 32 by 24 tiles"); var cells = new List<byte>();
                    foreach (var l in Body(ref i)) { var row = l.Contains(',') ? l.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => (byte)IntArg(x)).ToList() : l.Select(c => c is '.' or ' ' ? (byte)0 : char.IsDigit(c) ? (byte)(c - '0') : char.IsLetter(c) ? (byte)(char.ToUpperInvariant(c) - 'A' + 10) : throw Err($"'{c}' is not a tile number")).ToList(); if (row.Count > w) throw Err($"Map row is wider than {w}"); while (row.Count < w) row.Add(0); cells.AddRange(row); }
                    if (cells.Count > w * h) throw Err($"Map has more than {h} rows"); while (cells.Count < w * h) cells.Add(0); bool rle = a.Count > 3 && a[3].Equals("RLE", StringComparison.OrdinalIgnoreCase); var body = rle ? Rle.Pack(cells.ToArray()) : cells.ToArray(); Add(new Asset { Kind = "MAP", Name = Name(), Width = w, Height = h, Data = new[] { (byte)w, (byte)h, (byte)(rle ? 1 : 0) }.Concat(body).ToArray(), Info = $"{w}x{h}{(rle ? $" RLE {body.Length}/{w * h}" : "")}" }); return;
                }
        }
        throw Err($"Unknown directive #{d}");
    }
    static List<string> Rows(Bitmap b) { var l = new List<string>(); for (int y = 0; y < b.Height; y++) { var s = new StringBuilder(); for (int x = 0; x < b.Width; x++) { uint c = b.Get(x, y); s.Append((c >> 16 & 255) * 299 + (c >> 8 & 255) * 587 + (c & 255) * 114 < 128000 ? '#' : '.'); } l.Add(s.ToString()); } return l; }
    static byte[] Bits(string r, int w) { var b = new byte[(w + 7) / 8]; for (int x = 0; x < w && x < r.Length; x++) if (!(r[x] is '.' or '0' or ' ' or '-')) b[x >> 3] |= (byte)(0x80 >> (x & 7)); return b; }
    Asset MakeSprite(string n, List<string> rows, int w, int h) { if (rows.Count > h) throw Err($"Sprite has more than {h} rows"); int wb = (w + 7) / 8; var d = new List<byte> { (byte)wb, (byte)h }; for (int y = 0; y < h; y++) d.AddRange(y < rows.Count ? Bits(rows[y], w) : new byte[wb]); return new Asset { Kind = "SPRITE", Name = n, Width = w, Height = h, Data = d.ToArray(), Info = $"{w}x{h}" }; }
    /// <summary>Accepts a .SCR file or a PNG/BMP picture.</summary>
    public static byte[] ToScreen(byte[] d) => d.Length is 6912 or 6913 or 6976 ? d[..6912] : ScreenConverter.Convert(Bitmap.Load(d)).ToBytes()[..6912];
}

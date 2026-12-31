using ZXSpec.Core.Basic;
using ZXSpec.Core.Compiler;
using ZXSpec.Core.Formats;
namespace ZXSpec.Core.Decompiler;

/// <summary>Recovers BASIC listings, and machine code that a BASIC loader POKEs into memory from DATA statements.</summary>
public static class BasicExtractor
{
    public sealed record Listing(string Name, string Text, int AutoStart, List<(int Address, byte[] Data)> Poked, List<string> Notes);
    public static List<Listing> Extract(MediaDocument d)
    {
        var l = new List<Listing>(); if (d.Snapshot is { } s) { var p = BasicCompiler.BasicFromSnapshot(s); if (p.Length > 0) l.Add(Make("snapshot", p, -1, s.Profile.HasPort7FFD)); } else if (d.Container is { } c) foreach (var f in c.Files.Where(f => f.Type == MediaFileType.Program)) l.Add(Make(f.Name, f.Data[..(f.ProgramLength > 0 ? Math.Min(f.ProgramLength, f.Data.Length) : f.Data.Length)], f.AutoStart, true)); return l;
    }
    static Listing Make(string name, byte[] prog, int auto, bool is128)
    {
        var text = BasicDetokenizer.Detokenize(prog, new() { Is128 = is128 && prog.Contains((byte)0xA4) }); var notes = new List<string>(); foreach (var ln in BasicTokenizer.Split(prog)) if (ln.Body.Length > 0 && ln.Body[0] == 0xEA && ln.Body.Count(b => b < 32 || b > 127) > ln.Body.Length / 3 && ln.Body.Length > 8) notes.Add($"Line {ln.Number} REM looks like machine code"); List<(int, byte[])> poked = new(); try { poked = Trace(text); } catch (Exception e) when (e is CompileException or FormatException or InvalidOperationException) { } if (poked.Count > 0) notes.Add($"{poked.Sum(p => p.Item2.Length)} bytes of machine code are POKEd into memory at {string.Join(", ", poked.Select(p => p.Item1))}"); return new(name, text, auto, poked, notes);
    }

    /// <summary>Runs the program's arithmetic, loops, READ and POKE statements in a small interpreter and collects the POKEs.</summary>
    static List<(int, byte[])> Trace(string text)
    {
        var p = new BasicParser().Parse(text); var st = p.Lines.SelectMany((l, i) => l.Stmts.Select((s, k) => (S: s, L: i))).ToList(); var data = st.Select(x => x.S).OfType<DataStmt>().SelectMany(d => d.Items.Select(i => (d.Line, i))).ToList(); int dp = 0; var v = new Dictionary<string, double>(); var mem = new SortedDictionary<int, byte>(); var loops = new Dictionary<string, (int Pc, double To, double Step)>(); var gos = new Stack<int>();
        if (!st.Any(x => x.S is SimpleStmt { Name: "POKE" }) || data.Count < 8) return new();
        double Ev(Expr e) => e switch { NumExpr n => n.Value, VarExpr { IsString: false } x => v.TryGetValue(x.Name, out var q) ? q : throw new InvalidOperationException(), NegExpr n => -Ev(n.A), NotExpr n => Ev(n.A) == 0 ? 1 : 0, FuncExpr { Name: "INT" } f => Math.Floor(Ev(f.A)), FuncExpr { Name: "ABS" } f => Math.Abs(Ev(f.A)), FuncExpr { Name: "USRUDG", A: StrExpr { Bytes.Length: 1 } u } => 65368 + ((u.Bytes[0] | 32) - 'a') * 8, FuncExpr { Name: "PEEK" } f => mem.TryGetValue((int)Ev(f.A), out var b) ? b : 0, BinExpr b when !b.A.IsString => Op(b.Op, Ev(b.A), Ev(b.B)), _ => throw new InvalidOperationException() }; static double Op(string o, double a, double b) => o switch { "+" => a + b, "-" => a - b, "*" => a * b, "/" => a / b, "=" => a == b ? 1 : 0, "<" => a < b ? 1 : 0, ">" => a > b ? 1 : 0, "<=" => a <= b ? 1 : 0, ">=" => a >= b ? 1 : 0, "<>" => a != b ? 1 : 0, "AND" => b != 0 ? a : 0, "OR" => b != 0 ? 1 : a, "^" => Math.Pow(a, b), _ => throw new InvalidOperationException() };
        int Line(JumpTarget t) { int n = (int)Ev(t.Number!); int k = st.FindIndex(x => p.Lines[x.L].Number >= n); return k < 0 ? st.Count : k; } int pc = 0, guard = 0;
        while (pc < st.Count && guard++ < 400000)
        {
            var (s, line) = st[pc++]; try
            {
                switch (s)
                {
                    case LetStmt { Target: VarExpr { IsString: false } t } l: v[t.Name] = Ev(l.Value); break; case ForStmt f: { double a = Ev(f.From), b = Ev(f.To), c = f.Step == null ? 1 : Ev(f.Step); v[f.Var] = a; loops[f.Var] = (pc, b, c); if (c >= 0 ? a > b : a < b) { int k = st.FindIndex(pc, x => x.S is NextStmt n && n.Var == f.Var); pc = k < 0 ? st.Count : k + 1; } break; }
                    case NextStmt n: { if (!loops.TryGetValue(n.Var, out var q)) break; v[n.Var] += q.Step; if (q.Step >= 0 ? v[n.Var] <= q.To : v[n.Var] >= q.To) pc = q.Pc; break; } case ReadStmt r: foreach (var t in r.Targets) { if (dp >= data.Count) { pc = st.Count; break; } var it = data[dp++].i; if (t is VarExpr { IsString: false } x && !it.IsString) v[x.Name] = Ev(it); } break;
                    case RestoreStmt r: dp = r.Target == null ? 0 : data.FindIndex(d => d.Line >= Ev(r.Target.Number!)) is var di && di < 0 ? data.Count : di; break; case SimpleStmt { Name: "POKE" } k: mem[(int)Ev(k.Args[0]) & 0xFFFF] = (byte)(int)Ev(k.Args[1]); break; case IfStmt ifs: if (Ev(ifs.Cond) == 0) while (pc < st.Count && st[pc].L == line) pc++; break;
                    case GotoStmt g: { int to = Line(g.Target); if (to <= pc - 1 && guard > 200000) pc = st.Count; else pc = to; break; } case GosubStmt g: gos.Push(pc); pc = Line(g.Target); break; case SimpleStmt { Name: "RETURN" }: if (gos.Count == 0) pc = st.Count; else pc = gos.Pop(); break; case SimpleStmt { Name: "STOP" or "NEW" }: pc = st.Count; break;
                }
            }
            catch (InvalidOperationException) { if (s is IfStmt) while (pc < st.Count && st[pc].L == line) pc++; }
        }
        var r2 = new List<(int, byte[])>(); var cur = new List<byte>(); int start = 0, last = -2; void Flush() { if (cur.Count >= 8) r2.Add((start, cur.ToArray())); cur.Clear(); } foreach (var (a, b) in mem) { if (a != last + 1) { Flush(); start = a; } cur.Add(b); last = a; } Flush(); return r2;
    }
}

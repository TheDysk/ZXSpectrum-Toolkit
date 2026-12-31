using ZXSpec.Core.Cpu;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Roms;
namespace ZXSpec.Core.Decompiler;

/// <summary>What one routine uses, gathered by following it.</summary>
public sealed class RoutineSummary
{
    public Loc Start { get; init; } public string Name { get; init; } = ""; public List<string> Lines { get; } = new(); public List<string> Basic { get; } = new();
}

/// <summary>Puts machine code into words, for people who do not read assembler: each instruction, and each routine as a whole.</summary>
public static class Explainer
{
    /// <summary>The nearest BASIC for ROM routines that have one.</summary>
    static readonly Dictionary<int, string> RomBasic = new()
    {
        [0x0010] = "PRINT CHR$ a;", [0x0D6B] = "CLS", [0x0DAF] = "CLS", [0x0EAC] = "COPY", [0x03B5] = "BEEP", [0x03F8] = "BEEP x,y", [0x1F3D] = "PAUSE", [0x2294] = "BORDER", [0x2297] = "BORDER", [0x229B] = "BORDER a", [0x22DC] = "PLOT", [0x22E5] = "PLOT c,b", [0x22DF] = "PLOT", [0x2320] = "CIRCLE", [0x232D] = "CIRCLE x,y,z", [0x2382] = "DRAW", [0x2394] = "DRAW x,y,z", [0x24B7] = "DRAW x,y", [0x24BA] = "DRAW c,b", [0x203C] = "PRINT a$;", [0x2DE3] = "PRINT x;", [0x0556] = "LOAD", [0x04C2] = "SAVE", [0x028E] = "INKEY$", [0x22CB] = "POINT", [0x2580] = "ATTR", [0x2535] = "SCREEN$", [0x11B7] = "NEW", [0x1601] = "PRINT #a;", [0x02BF] = "INKEY$", [0x1A1B] = "PRINT bc;"
    };
    static readonly Dictionary<string, (string Zero, string Not)> Conditions = new() { ["Z"] = ("zero (equal)", "Z"), ["NZ"] = ("not zero (not equal)", ""), ["C"] = ("carry (less than)", ""), ["NC"] = ("no carry (not less than)", ""), ["PE"] = ("parity even or overflow", ""), ["PO"] = ("parity odd or no overflow", ""), ["P"] = ("positive", ""), ["M"] = ("negative", "") };
    static string When(string c) => Conditions.TryGetValue(c, out var t) ? "if " + t.Zero : ""; static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>Says what an operand is: "(HL)" becomes "the byte at HL".</summary>
    static string Operand(string o, Z80Instruction i, Func<int, string?> name)
    {
        string W() { int w = i.Word!.Value; return name(w) ?? $"${w:X4} ({w})"; } if (o == "{n}") return $"{i.Immediate}"; if (o == "{w}") return i.WordIsAddress ? W() : name(i.Word!.Value) ?? i.Word.ToString()!; if (o == "({w})") return "the memory at " + W(); if (o == "({n})") return $"port {i.Immediate}";
        if (o.StartsWith("(I") && o.Contains("{d}")) { if (o.StartsWith("(IY") && SystemVariables.Find((0x5C3A + i.Displacement!.Value) & 0xFFFF) is { } v) return $"system variable {v.Name}"; return $"the byte at {o.Substring(1, 2)}{(i.Displacement < 0 ? "-" : "+")}{Math.Abs(i.Displacement!.Value)}"; }
        if (o == "(C)") return "port BC"; if (o == "(SP)") return "the value on top of the stack"; if (o.StartsWith("(")) return "the byte at " + o.Trim('(', ')'); return o;
    }

    /// <summary>One instruction in words.</summary>
    public static string Line(Z80Instruction i, Func<int, string?>? names = null, HardwareProfileInfo? info = null)
    {
        Func<int, string?> name = names ?? (_ => null); string t = i.Template; int sp = t.IndexOf(' '); string op = sp < 0 ? t : t[..sp]; var a = sp < 0 ? Array.Empty<string>() : t[(sp + 1)..].Split(','); string O(int k) => Operand(a[k], i, name); string To() { int x = i.Target!.Value; if (Rom(x, info) is { } r) return r; return name(x) ?? $"${x:X4} ({x})"; } string Store(string what, string where) => where.StartsWith("the ") || where.StartsWith("system") ? $"put {what} in {where}" : $"{where} = {what}"; bool wide = a.Length > 0 && a[0].Length == 2 && a[0] is not "AF" || a.Length > 1 && a[1] is "HL" or "DE" or "BC" or "IX" or "IY" or "SP";
        switch (op)
        {
            case "NOP": return "do nothing"; case "HALT": return "wait for the next interrupt (1/50 second)"; case "DI": return "switch interrupts off"; case "EI": return "switch interrupts on"; case "IM": return $"interrupt mode {a[0]}";
            case "LD": { string from = a[1] == "({w})" && wide ? "the 2-byte number at " + Operand(a[1], i, name)["the memory at ".Length..] : a[1] == "({w})" ? "the byte at " + Operand(a[1], i, name)["the memory at ".Length..] : O(1); if (a[1] == "{w}" && !(name(i.Word!.Value) is { }) && SystemVariables.Find(i.Word.Value) is { } sv) from = $"the address of system variable {sv.Name}"; return Store(from, O(0)); }
            case "PUSH": return $"save {a[0]} on the stack"; case "POP": return $"get {a[0]} back from the stack"; case "EX": return a[0] == "AF" ? "swap AF with its spare copy" : $"swap {O(0)} with {O(1)}"; case "EXX": return "swap BC, DE and HL with their spare copies";
            case "INC": return a[0].StartsWith("(") ? $"add 1 to {O(0)}" : $"{a[0]} = {a[0]} + 1"; case "DEC": return a[0].StartsWith("(") ? $"take 1 from {O(0)}" : $"{a[0]} = {a[0]} - 1";
            case "ADD": return $"{a[0]} = {a[0]} + {O(1)}"; case "ADC": return $"{a[0]} = {a[0]} + {O(1)} + carry"; case "SBC": return a[0] == "A" && a[1] == "A" ? "A = 255 if carry, otherwise 0" : $"{a[0]} = {a[0]} - {O(1)} - carry"; case "SUB": { int k = a.Length - 1; return a[k] == "A" ? "A = 0" : $"A = A - {O(k)}"; }
            case "AND": { int k = a.Length - 1; return a[k] == "A" ? "test A (is it 0?), and clear carry" : a[k] == "{n}" ? $"keep only the bits of A in {Convert.ToString(i.Immediate!.Value, 2).PadLeft(8, '0')}" : $"A = A AND {O(k)} (bit by bit)"; } case "OR": { int k = a.Length - 1; return a[k] == "A" ? "test A (is it 0?), and clear carry" : a[k] == "{n}" ? $"set the bits of A in {Convert.ToString(i.Immediate!.Value, 2).PadLeft(8, '0')}" : $"A = A OR {O(k)} (bit by bit)"; } case "XOR": { int k = a.Length - 1; return a[k] == "A" ? "A = 0" : a[k] == "{n}" ? $"flip the bits of A in {Convert.ToString(i.Immediate!.Value, 2).PadLeft(8, '0')}" : $"A = A XOR {O(k)} (bit by bit)"; }
            case "CP": { int k = a.Length - 1; return $"compare A with {O(k)}{(a[k] == "{n}" && i.Immediate is >= 33 and < 127 ? $" (\"{(char)i.Immediate}\")" : "")}"; }
            case "JP": case "JR": if (i.Flow == FlowKind.IndirectJump) return $"jump to the address in {a[0].Trim('(', ')')}"; return a.Length > 1 ? $"jump to {To()} {When(a[0])}" : $"jump to {To()}"; case "DJNZ": return $"B = B - 1, and jump to {To()} unless B is 0"; case "CALL": return a.Length > 1 ? $"call {To()} {When(a[0])}" : $"call {To()}"; case "RET": return a.Length > 0 ? $"return {When(a[0])}" : "return"; case "RETI": case "RETN": return "return from an interrupt"; case "RST": return "call " + To();
            case "LDI": return "copy a byte from HL to DE, and move both on"; case "LDD": return "copy a byte from HL to DE, and move both back"; case "LDIR": return "copy BC bytes from HL to DE"; case "LDDR": return "copy BC bytes from HL to DE, working backwards"; case "CPI": return "compare A with the byte at HL, and move on"; case "CPD": return "compare A with the byte at HL, and move back"; case "CPIR": return "search BC bytes from HL for A"; case "CPDR": return "search BC bytes backwards from HL for A";
            case "IN": return a.Length > 1 ? $"{a[0]} = what {(a[1] == "({n})" ? $"port A*256+{i.Immediate}" : "port BC")} reads" : "read port BC (flags only)"; case "OUT": return $"send {(a[1] == "0" ? "0" : a[1])} to {(a[0] == "({n})" ? $"port {i.Immediate}" : "port BC")}"; case "INI": case "IND": return "read port BC into the byte at HL"; case "INIR": case "INDR": return "read port BC into B bytes at HL"; case "OUTI": case "OUTD": return "send the byte at HL to port BC"; case "OTIR": case "OTDR": return "send B bytes at HL to port BC";
            case "BIT": return $"test bit {a[0]} of {O(1)}"; case "SET": return $"set bit {a[0]} of {O(1)} to 1"; case "RES": return $"set bit {a[0]} of {O(1)} to 0";
            case "RLCA": return "rotate A left"; case "RRCA": return "rotate A right"; case "RLA": return "rotate A left through carry"; case "RRA": return "rotate A right through carry"; case "RLC": return $"rotate {O(0)} left"; case "RRC": return $"rotate {O(0)} right"; case "RL": return $"rotate {O(0)} left through carry"; case "RR": return $"rotate {O(0)} right through carry"; case "SLA": return $"shift {O(0)} left (times 2)"; case "SRL": return $"shift {O(0)} right (divide by 2)"; case "SRA": return $"shift {O(0)} right, keeping its sign (divide by 2)"; case "SLL": return $"shift {O(0)} left and add 1"; case "RLD": return "rotate three 4-bit digits left between A and the byte at HL"; case "RRD": return "rotate three 4-bit digits right between A and the byte at HL";
            case "DEFB": { var b = i.Bytes; if (b.Length == 4 && b[0] == 0xED) return b[1] == 0x63 ? $"put HL in the memory at {name(i.Word!.Value) ?? $"${i.Word:X4} ({i.Word})"} (longer form of LD (nn),HL)" : $"HL = the 2-byte number at {name(i.Word!.Value) ?? $"${i.Word:X4} ({i.Word})"} (longer form of LD HL,(nn))"; return i.Flow == FlowKind.Return ? "return from an interrupt (another form of RETN)" : "an unused instruction code: does nothing useful"; }
            case "CPL": return "flip every bit of A"; case "NEG": return "A = -A"; case "SCF": return "set carry"; case "CCF": return "flip carry"; case "DAA": return "correct A after decimal (BCD) arithmetic"; default: return "";
        }
    }
    /// <summary>Which ROM an address belongs to, so that routines can be named.</summary>
    public sealed record HardwareProfileInfo(Models.HardwareProfile Profile, bool IsRom);
    static string? Rom(int x, HardwareProfileInfo? info) { if (x >= 0x4000 || info is not { IsRom: false }) return null; if (RomSymbols.Find(x, info.Profile) is not { } s) return $"the ROM at ${x:X4}"; return $"ROM routine {s.Name}: {s.Text}{(RomBasic.TryGetValue(x, out var b) ? $" (BASIC: {b})" : "")}"; }

    /// <summary>One line of an analysed program in words, using its labels.</summary>
    public static string Line(Analysis a, Loc l, Z80Instruction i) => Line(i, w => { var t = a.Target(l, w); return a.Image.IsLoaded(t) && a.IsLabelled(t) ? a.LabelFor(t) : null; }, new(a.Image.Profile, a.Image.IsRom));

    /// <summary>Summaries of every routine: what it uses, what it calls, and the nearest BASIC.</summary>
    public static Dictionary<Loc, RoutineSummary> Routines(Analysis a)
    {
        var g = CallGraph.Build(a); var r = new Dictionary<Loc, RoutineSummary>(); var info = new HardwareProfileInfo(a.Image.Profile, a.Image.IsRom);
        foreach (var n in g.Nodes.Values)
        {
            var s = new RoutineSummary { Start = n.Start, Name = n.Name }; var seen = new HashSet<Loc>(); var q = new Stack<Loc>(); q.Push(n.Start); int count = 0, loops = 0; bool copies = false, screen = false, attrs = false, calc = false, report = false, returns = false, keyboard = false, sound = false, im = false, selfmod = false; var rom = new List<string>(); var read = new SortedSet<string>(); var written = new SortedSet<string>(); var ports = new SortedSet<string>(); var jumps = new SortedSet<string>();
            while (q.Count > 0)
            {
                var l = q.Pop(); int? A = null; while (a.Code.TryGetValue(l, out var i) && seen.Add(l))
                {
                    count++; byte b = i.Bytes[0]; if (b == 0x3E) A = i.Immediate; if (a.SelfModifying.ContainsKey(l)) selfmod = true;
                    if (i.Target is int t)
                    {
                        var to = a.Target(l, t); bool call = i.Flow is FlowKind.Call or FlowKind.ConditionalCall or FlowKind.Restart; if (!a.Image.IsRom && t < 0x4000) { if (t == 0x28) calc = true; else if (t == 0x08) report = true; else if (RomSymbols.Find(t, a.Image.Profile) is { } y) { string x = $"{y.Name}: {y.Text}"; if (!rom.Contains(x)) rom.Add(x); if (RomBasic.TryGetValue(t, out var bas)) { if (t == 0x229B && A is int c) bas = "BORDER " + (c & 7); if (!s.Basic.Contains(bas)) s.Basic.Add(bas); } } }
                        else if (!call) { if (t <= l.Address && t >= n.Start.Address) loops++; if (a.Subroutines.Contains(to) && to != n.Start) jumps.Add(a.LabelFor(to)); else q.Push(to); }
                    }
                    else if (i.Word is int w)
                    {
                        if (w is >= 0x4000 and < 0x5800) screen = true; else if (w is >= 0x5800 and < 0x5B00) attrs = true; if (!a.Image.IsLoaded(a.Target(l, w)) || w < 0x5D00) if (SystemVariables.Find(w, a.Image.Profile.HasPort7FFD) is { } v) (i.WritesMemoryAtWord ? written : read).Add($"{v.Name} ({v.Description})");
                    }
                    if (i.Displacement is int k && i.Template.Contains("(IY") && !a.Image.IsRom && SystemVariables.Find((0x5C3A + k) & 0xFFFF) is { } iv) (i.Template.StartsWith("LD (IY") || i.Template.StartsWith("SET") || i.Template.StartsWith("RES") || i.Template.StartsWith("INC") || i.Template.StartsWith("DEC") ? written : read).Add($"{iv.Name} ({iv.Description})");
                    if (b == 0xED && i.Bytes[1] is 0xB0 or 0xB8) copies = true; if (b == 0xED && i.Bytes[1] is 0x46 or 0x56 or 0x5E) im = true; if (b == 0xDB && i.Immediate == 0xFE) keyboard = true; if (b == 0xD3 && i.Immediate == 0xFE) sound = true; if (a.Notes.TryGetValue(l, out var note) && (b is 0xDB or 0xD3 || b == 0xED && (i.Bytes[1] & 0xC6) == 0x40)) ports.Add(note); if (i.Flow is FlowKind.Return or FlowKind.ConditionalReturn) returns = true;
                    if (i.Flow is FlowKind.Jump or FlowKind.Return or FlowKind.IndirectJump) break; l = l.Add(i.Length); if (a.Inline.TryGetValue(l, out int skip)) l = l.Add(skip);
                }
            }
            string how = a.Image.Entries.Contains(n.Start) ? "the program starts here" : n.CalledBy.Count == 0 ? "" : $"called by {n.CalledBy.Count} routine{(n.CalledBy.Count == 1 ? "" : "s")}"; string end = returns ? "returns to its caller" : jumps.Count > 0 ? "jumps on to " + string.Join(", ", jumps) : loops > 0 ? "runs for ever" : ""; s.Lines.Add($"{n.Name}: {count} instruction{(count == 1 ? "" : "s")}{(how.Length > 0 ? ", " + how : "")}{(end.Length > 0 ? ", " + end : "")}");
            if (copies) s.Lines.Add(screen ? "Copies bytes, working on the screen" : "Copies a block of memory"); else if (screen) s.Lines.Add("Works on the screen picture"); if (attrs) s.Lines.Add("Works on the screen colours"); if (keyboard) s.Lines.Add("Reads the keyboard"); if (sound) s.Lines.Add("Sets the border or makes a sound"); foreach (var p in ports.Where(p => !p.StartsWith("ULA"))) s.Lines.Add("Hardware: " + p); if (im) s.Lines.Add("Sets the interrupt mode");
            if (s.Basic.Count > 0) s.Lines.Add("In BASIC terms: " + string.Join(", ", s.Basic)); foreach (var x in rom.Take(12)) s.Lines.Add("Uses ROM " + x); if (rom.Count > 12) s.Lines.Add($"and {rom.Count - 12} more ROM routines"); if (calc) s.Lines.Add("Uses the ROM calculator for arithmetic"); if (read.Count > 0) s.Lines.Add("Reads " + string.Join(", ", read.Take(8))); if (written.Count > 0) s.Lines.Add("Changes " + string.Join(", ", written.Take(8))); if (loops > 0) s.Lines.Add($"Has {loops} loop{(loops == 1 ? "" : "s")}"); if (n.Calls.Count > 0) s.Lines.Add("Calls " + string.Join(", ", n.Calls.Take(12).Select(a.LabelFor)) + (n.Calls.Count > 12 ? $" and {n.Calls.Count - 12} more" : "")); if (report) s.Lines.Add("Can stop with an error report"); if (selfmod) s.Lines.Add("Has instructions that the program changes while it runs"); r[n.Start] = s;
        }
        return r;
    }

    /// <summary>A plain account of a whole program.</summary>
    public static string Report(Analysis a, RebuiltBasic? basic = null, Formats.MediaDocument? doc = null)
    {
        var s = new System.Text.StringBuilder(); void P(string t = "") => s.AppendLine(t); string name = Path.GetFileName(a.Image.Source); P(name.Length > 0 ? name : "Program"); P(new string('=', Math.Max(7, name.Length))); P(); P("Machine: " + a.Image.Profile.DisplayName); P("Starts at: " + string.Join(", ", a.Image.Entries.Select(e => $"{(e.Bank >= 0 ? $"bank {e.Bank}, " : "")}{e.Address}"))); foreach (var n in a.Image.Notes) P(n);
        if (doc?.Container is { } c) { P(); P("Files"); foreach (var f in c.Files) P($"  {f.Name.Trim(),-12} {f.Type,-10} {f.Data.Length,6} bytes{(f.Type == Formats.MediaFileType.Bytes ? $" at {f.Start}" : "")}"); }
        P(); P("What the memory holds"); foreach (var g in a.Regions.GroupBy(r => r.Type).OrderByDescending(g => g.Sum(r => r.Length))) P($"  {g.Key switch { RegionType.Code => "Machine code", RegionType.Text => "Text", RegionType.Word => "Address tables", RegionType.Space => "Empty space", RegionType.Sprite => "Graphics", RegionType.Ignore => "Ignored", _ => "Data" },-15} {g.Sum(r => r.Length),6} bytes in {g.Count()} place{(g.Count() == 1 ? "" : "s")}"); if (a.SelfModifying.Count > 0) P($"  {a.SelfModifying.Count} instruction{(a.SelfModifying.Count == 1 ? " is" : "s are")} changed by the program while it runs");
        if (basic != null) { P(); P("Compiled BASIC"); P(basic.Verified ? "  This program was made by ZXSpec-C. Its BASIC was rebuilt, and compiling it again gives exactly the same code." : "  This program was made by ZXSpec-C. Its BASIC was rebuilt, but it could not be proved to be the same."); foreach (var n in basic.Notes) P("  " + n); }
        var text = a.Regions.Where(r => r.Type == RegionType.Text).Take(40).Select(r => { var b = new byte[r.Length]; for (int i = 0; i < b.Length; i++) b[i] = (byte)(a.Image.Read(r.Start.Add(i)) & 0x7F); return (r.Start, T: Compat.Latin1.GetString(b).Trim()); }).Where(x => x.T.Length > 0).ToList(); if (text.Count > 0) { P(); P("Text found"); foreach (var (l, t) in text) P($"  {l.Address,5}  {(t.Length > 90 ? t[..90] + "..." : t)}"); }
        P(); P("Routines"); foreach (var x in Routines(a).Values.OrderBy(x => x.Start)) { P($"  {x.Start.Address,5}  {x.Lines[0]}"); foreach (var l in x.Lines.Skip(1)) P("           " + l); } return s.ToString();
    }
}

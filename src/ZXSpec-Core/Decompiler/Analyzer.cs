using ZXSpec.Core.Cpu;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
using ZXSpec.Core.Roms;
namespace ZXSpec.Core.Decompiler;

public enum XrefKind { Call, Jump, Read, Write, Pointer }
public sealed record Xref(Loc From, XrefKind Kind);
/// <summary>Everything the decompiler works on: machine contents, which parts were loaded, and where execution starts.</summary>
public sealed class MemoryImage
{
    public SpectrumMachineState State { get; init; } = null!; public List<(Loc Start, int Length)> Loaded { get; } = new(); public List<Loc> Entries { get; } = new(); public string Source { get; init; } = ""; public bool IsRom { get; init; } public List<string> Notes { get; } = new();
    /// <summary>RST $08 and RST $28 carry inline data, as in every Sinclair BASIC ROM. False for unknown cartridges.</summary>
    public bool SinclairRestarts { get; init; } = true;
    /// <summary>The image is a known copy of the 48K BASIC ROM, so published names can be used as labels.</summary>
    public bool IsBasicRom { get; init; }
    public HardwareProfile Profile => State.Profile; public bool Banked => Profile.HasPort7FFD && !IsRom; public int PagedBank => State.Port7FFD & 7;
    public Loc At(int a, int bank) => Banked && a >= 0xC000 ? new(bank, a) : new(-1, a); public Loc At(int a) => At(a, PagedBank);
    public byte Read(Loc l) => l.Bank >= 0 ? State.Banks[l.Bank][l.Address & 0x3FFF] : l.Address < 0x4000 ? State.Read(l.Address) : State.Banks[l.Address < 0x8000 ? 5 : l.Address < 0xC000 ? 2 : 0][l.Address & 0x3FFF];
    public bool IsLoaded(Loc l) => Loaded.Any(r => r.Start.Bank == l.Bank && l.Address >= r.Start.Address && l.Address < r.Start.Address + r.Length);

    /// <summary>Builds an image from any loaded document.</summary>
    public static MemoryImage From(Formats.MediaDocument d, HardwareProfile? model = null)
    {
        if (d.Snapshot is { } s) { if (model != null && model.RamKb >= s.Profile.RamKb) s.Profile = model; var m = new MemoryImage { State = s, Source = d.Path }; int lo = 0x5B00; if (m.Banked) { m.Loaded.Add((new(-1, lo), 0xC000 - lo)); for (int b = 0; b < 8; b++) if (b is not (2 or 5) && s.Banks[b].Any(x => x != 0)) m.Loaded.Add((new(b, 0xC000), 0x4000)); } else m.Loaded.Add((new(-1, lo), (s.Profile.RamKb == 16 ? 0x8000 : 0x10000) - lo)); m.Entries.Add(m.At(s.Regs.PC)); if (s.Regs.PC < 0x4000) { m.Entries.Clear(); int sp = s.Regs.SP; for (int i = 0; i < 24; i += 2) { int a = s.ReadWord(sp + i); if (a >= 0x5B00 && LooksLikeReturn(s, a)) m.Entries.Add(m.At(a)); } } if (s.Regs.IM == 2) { int v = s.ReadWord(s.Regs.I << 8 | 0xFF); if (v >= 0x4000) m.Entries.Add(m.At(v)); } return m; }
        if (d.Kind == Formats.MediaKind.Rom) { var st = new SpectrumMachineState(model ?? HardwareProfile.Get(d.Raw.Length >= 0x10000 ? SpectrumModel.Plus3 : d.Raw.Length >= 0x8000 ? SpectrumModel.Spectrum128K : SpectrumModel.Spectrum48K)); for (int i = 0; i * 0x4000 < d.Raw.Length && i < 4; i++) d.Raw.AsSpan(i * 0x4000, Math.Min(0x4000, d.Raw.Length - i * 0x4000)).CopyTo(st.Roms[i]); var kb = RomCatalog.FindBank(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(d.Raw.AsSpan(0, Math.Min(0x4000, d.Raw.Length)))).ToLowerInvariant()); var m = new MemoryImage { State = st, Source = d.Path, IsRom = true, SinclairRestarts = kb != null, IsBasicRom = kb is { } k && k.Bank == k.Rom.BankSha256.Length - 1 }; m.Loaded.Add((new(-1, 0), Math.Min(0x4000, d.Raw.Length))); foreach (int e in new[] { 0, 8, 16, 24, 32, 40, 48, 56, 102 }) m.Entries.Add(new(-1, e)); if (m.IsBasicRom) foreach (int e in RomSymbols.Basic48.Keys.Where(k => k > 102 && k < 0x3D00)) m.Entries.Add(new(-1, e)); return m; }
        if (d.Container is { } c)
        {
            var st = new SpectrumMachineState(model ?? HardwareProfile.Get(SpectrumModel.Spectrum48K)); var m = new MemoryImage { State = st, Source = d.Path }; int bank = 0; var banks = BankLoads(c);
            foreach (var f in c.Files) { if (f.Type != Formats.MediaFileType.Bytes || f.IsScreen && f.Start == 16384) continue; int b = -1; if (st.Profile.HasPort7FFD && f.Start >= 0xC000) { b = bank < banks.Count ? banks[bank++] : 0; } for (int i = 0; i < f.Data.Length && f.Start + i < 0x10000; i++) { int a = f.Start + i; if (b >= 0) st.Banks[b][a & 0x3FFF] = f.Data[i]; else st.Banks[a < 0x4000 ? 7 : a < 0x8000 ? 5 : a < 0xC000 ? 2 : 0][a & 0x3FFF] = f.Data[i]; } m.Loaded.Add((new(b, f.Start), Math.Min(f.Data.Length, 0x10000 - f.Start))); }
            foreach (var p in c.Files.Where(f => f.Type == Formats.MediaFileType.Program)) { foreach (int u in Usrs(p.Data)) { if (u >= 23755 && u < 23755 + p.Data.Length) { for (int i = 0; i < p.Data.Length; i++) st.Write(23755 + i, p.Data[i]); m.Loaded.Add((new(-1, u), 23755 + p.Data.Length - u)); m.Notes.Add($"Machine code found inside the BASIC program at {u}"); } var l = m.At(u, 0); if (m.IsLoaded(l) && !m.Entries.Contains(l)) m.Entries.Add(l); } } if (m.Loaded.Count == 0) throw new Formats.MediaFormatException("This file holds no machine code to disassemble."); if (m.Entries.Count == 0) { var f = m.Loaded[^1].Start; m.Entries.Add(f); m.Notes.Add($"No USR call was found, so disassembly starts at {f.Address}"); } return m;
        }
        throw new Formats.MediaFormatException($"A {d.Format} file holds no machine code.");
    }
    public static MemoryImage FromBinary(byte[] d, int org, HardwareProfile p, string name = "") { var st = new SpectrumMachineState(p); st.WriteRange(org, d); var m = new MemoryImage { State = st, Source = name }; m.Loaded.Add((m.At(org, 0), d.Length)); m.Entries.Add(m.At(org, 0)); return m; }
    static bool LooksLikeReturn(SpectrumMachineState s, int a) => s.Read(a - 3) == 0xCD || (s.Read(a - 3) & 0xC7) == 0xC4 || (s.Read(a - 1) & 0xC7) == 0xC7;
    static List<int> Usrs(byte[] p) { var l = new List<int>(); foreach (var ln in Basic.BasicTokenizer.Split(p)) { var one = Basic.BasicTokenizer.Join(new[] { ln }); if (Formats.SnapshotConverter.FindUsr(one) is int u) l.Add(u); } return l; }
    static List<int> BankLoads(Formats.MediaContainer c) { var l = new List<int>(); foreach (var p in c.Files.Where(f => f.Type == Formats.MediaFileType.Program)) foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(Basic.BasicDetokenizer.Detokenize(p.Data), @"OUT 32765,(\d+): ?(?:[^\n]*\n)?[^\n]*LOAD")) l.Add(int.Parse(m.Groups[1].Value) & 7); return l; }
}

/// <summary>Result of tracing an image: instructions, regions, cross references and self-modifying writes.</summary>
public sealed class Analysis
{
    public MemoryImage Image { get; init; } = null!; public ControlFile Control { get; init; } = new(); public SortedDictionary<Loc, Z80Instruction> Code { get; } = new(); public Dictionary<Loc, List<Xref>> Xrefs { get; } = new(); public Dictionary<Loc, Loc> SelfModifying { get; } = new(); public Dictionary<Loc, string> Notes { get; } = new(); public List<Region> Regions { get; } = new(); public Dictionary<Loc, int> CodeBank { get; } = new(); readonly Dictionary<Loc, Loc> _inside = new();
    /// <summary>Bytes following RST $08 and RST $28.</summary>
    public SortedDictionary<Loc, int> Inline { get; } = new();
    public HashSet<Loc> Subroutines { get; } = new();
    public Loc? Owner(Loc l) => Code.ContainsKey(l) ? l : _inside.TryGetValue(l, out var o) ? o : null;
    internal void Cover(Loc l, int n) { for (int i = 1; i < n; i++) _inside[l.Add(i)] = l; }
    /// <summary>Resolves the target of an instruction to a location in the right bank.</summary>
    public Loc Target(Loc from, int address) => Image.At(address, from.Bank >= 0 ? from.Bank : CodeBank.GetValueOrDefault(from, Image.PagedBank));
    public string LabelFor(Loc l) => Control.Labels.TryGetValue(l, out var n) ? n : Image.IsBasicRom && RomSymbols.Basic48.TryGetValue(l.Address, out var rs) ? rs.Name : (Code.ContainsKey(l) ? "LABEL_" : "DATA_") + (l.Bank >= 0 ? $"{l.Bank}_" : "") + l.Address.ToString("X4");
    public bool IsLabelled(Loc l) => Control.Labels.ContainsKey(l) || Xrefs.ContainsKey(l) || Image.Entries.Contains(l);
}

/// <summary>Follows every execution path from the entry points, tracking paging writes, then classifies what is left as data.</summary>
public static class FlowAnalyzer
{
    public static Analysis Run(MemoryImage img, ControlFile? ctl = null, HashSet<int>? trace = null, IEnumerable<Loc>? extra = null)
    {
        ctl ??= new(); var a = new Analysis { Image = img, Control = ctl }; var q = new Stack<(Loc L, int Bank, int? A, int? Bc)>(); var seen = new HashSet<(Loc, int)>(); void Go(Loc l, int bank, int? A = null, int? bc = null) => q.Push((l, bank, A, bc)); bool Blocked(Loc l) { var r = ctl.Find(l); return r != null && r.Type != RegionType.Code; }
        foreach (var e in img.Entries.Concat(extra ?? Array.Empty<Loc>())) Go(e, e.Bank >= 0 ? e.Bank : img.PagedBank); foreach (var r in ctl.Regions.Where(r => r.Type == RegionType.Code)) Go(r.Start, r.Start.Bank >= 0 ? r.Start.Bank : img.PagedBank); if (trace != null) foreach (int t in trace.OrderByDescending(x => x)) { var l = img.At(t); if (img.IsLoaded(l)) Go(l, img.PagedBank); }
        void Ref(Loc to, Loc from, XrefKind k) { if (!a.Xrefs.TryGetValue(to, out var l)) a.Xrefs[to] = l = new(); if (!l.Any(x => x.From == from && x.Kind == k)) l.Add(new(from, k)); }
        while (q.Count > 0)
        {
            var (l, bank, A, bc) = q.Pop();
            while (img.IsLoaded(l) && !Blocked(l) && seen.Add((l, img.Banked ? bank : 0)))
            {
                var at = l; if (!a.Code.TryGetValue(l, out var i)) { if (a.Owner(l) != null && a.Owner(l) != l) { if (!a.Notes.ContainsKey(l)) a.Notes[a.Owner(l)!.Value] = "another path jumps into the middle of this instruction"; break; } i = Z80Decoder.Decode(x => img.Read(at.Add(x - at.Address)), l.Address); if (Enumerable.Range(1, i.Length - 1).Any(k => a.Code.ContainsKey(at.Add(k)))) { a.Notes[at] = "overlaps the next instruction"; break; } a.Code[l] = i; a.Cover(l, i.Length); } a.CodeBank[l] = bank;
                if (i.Target is int t && i.Flow != FlowKind.Restart || i.Flow == FlowKind.Restart) { var to = img.At(i.Target!.Value, l.Bank >= 0 ? l.Bank : bank); bool call = i.Flow is FlowKind.Call or FlowKind.ConditionalCall or FlowKind.Restart; if (img.IsLoaded(to)) { Ref(to, l, call ? XrefKind.Call : XrefKind.Jump); if (call) a.Subroutines.Add(to); if (!Blocked(to)) Go(to, bank, call ? null : A, call ? null : bc); } }
                else if (i.Word is int w && i.Target == null && !(i.Bytes[0] == 0x01 && RomSymbols.Port(w, true, true, img.Profile) != null)) { var to = img.At(w, l.Bank >= 0 ? l.Bank : bank); if (img.IsLoaded(to)) Ref(to, l, !i.WordIsAddress ? XrefKind.Pointer : i.WritesMemoryAtWord ? XrefKind.Write : XrefKind.Read); }
                // Constant tracking, just enough to see "LD A,n / LD BC,port / OUT (C),A" and AY register writes.
                var b = i.Bytes; if (b[0] == 0x3E) A = i.Immediate; else if (b[0] == 0xAF) A = 0; else if (b[0] == 0x01) bc = i.Word; else if (b[0] == 0x06 && bc != null) bc = i.Immediate << 8 | bc & 255; else if (b[0] == 0x0E && bc != null) bc = bc & 0xFF00 | i.Immediate; else if (b[0] == 0xED && (b[1] & 0xC7) == 0x41) { if (bc is int port) { a.Notes[l] = RomSymbols.Port(port, true, true, img.Profile) ?? $"port ${port:X4}"; if (b[1] == 0x79 && A is int v && PagingRules.Is7FFD(img.Profile, port)) { bank = v & 7; a.Notes[l] = $"page RAM bank {bank}, ROM {v >> 4 & 1}, screen in bank {((v & 8) != 0 ? 7 : 5)}"; } else if (b[1] == 0x79 && A is int v2 && port == 0xFFFD) a.Notes[l] = "AY: select register " + (v2 & 15); else if (b[1] == 0x79 && A is int v3 && PagingRules.Is1FFD(img.Profile, port)) a.Notes[l] = (v3 & 1) != 0 ? $"+2A/+3 all-RAM mode {v3 >> 1 & 3}" : $"+2A/+3 paging: ROM high bit {v3 >> 2 & 1}, motor {((v3 & 8) != 0 ? "on" : "off")}"; } } else if (b[0] == 0xED && (b[1] & 0xC7) == 0x40) { if (bc is int port) a.Notes[l] = RomSymbols.Port(port, true, false, img.Profile) ?? $"port ${port:X4}"; } else if (b[0] is 0xD3 or 0xDB) { if (RomSymbols.Port(i.Immediate!.Value, false, b[0] == 0xD3, img.Profile) is { } pn) a.Notes[l] = pn; } else if (i.Template.StartsWith("LD A,") || i.Template is "POP AF" or "INC A" or "DEC A" || i.Template.StartsWith("ADD A") || i.Template.StartsWith("SUB") || i.Template.StartsWith("AND") || i.Template.StartsWith("OR ") || i.Template.StartsWith("XOR") || i.Template.StartsWith("IN A")) A = null; else if (i.Template is "POP BC" or "INC BC" or "DEC BC" or "INC B" or "DEC B" or "LD B,H" or "LD C,L" || i.Template.StartsWith("LD B,") || i.Template.StartsWith("LD C,") || i.Template.StartsWith("LDI") || i.Template.StartsWith("DJNZ")) bc = null;
                var next = l.Add(i.Length); if (next.Address == 0) break;
                if (i.Flow == FlowKind.Restart) { if (i.Target == 0x08 && img.SinclairRestarts) { a.Inline[next] = 1; a.Notes[l] = $"error report {ReportName(img.Read(next))}"; break; } if (i.Target == 0x28 && img.SinclairRestarts) { int n = CalcLength(img, next); a.Inline[next] = n; next = next.Add(n); } A = null; bc = null; }
                if (i.Flow is FlowKind.Call or FlowKind.ConditionalCall) { A = null; bc = null; } if (i.Flow is FlowKind.Jump or FlowKind.Return or FlowKind.IndirectJump) break; if (i.Flow == FlowKind.IndirectJump && !a.Notes.ContainsKey(l)) a.Notes[l] = "jump to a calculated address"; l = next;
            }
        }
        foreach (var (to, refs) in a.Xrefs) foreach (var x in refs.Where(x => x.Kind == XrefKind.Write)) if (a.Owner(to) is { } o) a.SelfModifying[o] = x.From; Classify(a); return a;
    }
    static string ReportName(byte b) { string[] n = { "0 OK", "1 NEXT without FOR", "2 Variable not found", "3 Subscript wrong", "4 Out of memory", "5 Out of screen", "6 Number too big", "7 RETURN without GO SUB", "8 End of file", "9 STOP statement", "A Invalid argument", "B Integer out of range", "C Nonsense in BASIC", "D BREAK - CONT repeats", "E Out of DATA", "F Invalid file name", "G No room for line", "H STOP in INPUT", "I FOR without NEXT", "J Invalid I/O device", "K Invalid colour", "L BREAK into program", "M RAMTOP no good", "N Statement lost", "O Invalid stream", "P FN without DEF", "Q Parameter error", "R Tape loading error" }; int i = (b + 1) & 255; return i < n.Length ? n[i] : $"code {b}"; }
    /// <summary>Length of calculator literals up to and including end-calc, stepping over jump offsets and packed constants.</summary>
    static int CalcLength(MemoryImage m, Loc s) { int n = 0; while (n < 200) { byte b = m.Read(s.Add(n++)); if (b == 0x38) return n; if (b is 0x00 or 0x33 or 0x35) n++; else if (b == 0x34) { byte e = m.Read(s.Add(n)); int k = (e >> 6) + 1; n += (e & 0x3F) == 0 ? 2 + k : 1 + k; } else if (b is >= 0x80 and < 0xA0) { int c = b & 0x1F; while (c-- > 0) { byte e = m.Read(s.Add(n)); int k = (e >> 6) + 1; n += (e & 0x3F) == 0 ? 2 + k : 1 + k; } } } return n; }

    static void Classify(Analysis a)
    {
        var img = a.Image; var ctl = a.Control;
        foreach (var (start, len) in img.Loaded.OrderBy(x => x.Start))
        {
            int p = start.Address, end = start.Address + len; void Add(int s, int e, RegionType t, Region? src = null) { if (e <= s) return; var last = a.Regions.LastOrDefault(); if (last != null && src == null && last.Start.Bank == start.Bank && last.End.Address == s && last.Type == t && !last.Explicit && t is RegionType.Code or RegionType.Byte && last?.Type == t && !last.Explicit && last.End.Address == s && last.Start.Bank == start.Bank) { last.Length = e - last.Start.Address; return; } a.Regions.Add(new Region { Start = new(start.Bank, s), Length = e - s, Type = t, Width = src?.Width ?? 1, Height = src?.Height ?? 8, Title = src?.Title ?? "", Explicit = src != null }); }
            while (p < end)
            {
                var l = new Loc(start.Bank, p); var cr = ctl.Find(l); if (cr != null && cr.Type is not (RegionType.Code or RegionType.Unknown)) { int e = Math.Min(end, cr.End.Address); Add(p, e, cr.Type, cr); p = e; continue; }
                if (a.Owner(l) is { } o) { int e = p; while (e < end && a.Owner(new(start.Bank, e)) != null) e++; Add(p, e, RegionType.Code); p = e; continue; }
                if (a.Inline.TryGetValue(l, out int n)) { Add(p, Math.Min(end, p + n), RegionType.Byte); p += n; continue; }
                int g = p; while (g < end && a.Owner(new(start.Bank, g)) == null && !a.Inline.ContainsKey(new(start.Bank, g)) && ctl.Find(new(start.Bank, g)) is null or { Type: RegionType.Code or RegionType.Unknown }) g++; if (g == p) g = p + 1; Split(a, start.Bank, p, g, Add); p = g;
            }
        }
    }
    static void Split(Analysis a, int bank, int s, int e, Action<int, int, RegionType, Region?> add)
    {
        byte R(int x) => a.Image.Read(new(bank, x)); int p = s, d = s; void Flush(int to) { if (to > d) add(d, to, RegionType.Byte, null); }
        while (p < e)
        {
            int z = p; while (z < e && R(z) == R(p)) z++; if (z - p >= 16) { Flush(p); add(p, z, RegionType.Space, null); p = d = z; continue; }
            int t = p; int letters = 0; while (t < e && R(t) is >= 32 and < 127) { if (char.IsLetter((char)R(t)) || R(t) == 32) letters++; t++; } bool hi = t < e && (R(t) & 0x7F) is >= 32 and < 127 && R(t) >= 0xA0; int len = t - p + (hi ? 1 : 0); if (len >= 6 && letters * 10 >= len * 7 && Distinct(p, t) >= 3) { Flush(p); add(p, p + len, RegionType.Text, null); p = d = p + len; continue; }
            int w = p; while (w + 1 < e && a.Code.ContainsKey(a.Image.At(R(w) | R(w + 1) << 8, bank >= 0 ? bank : a.Image.PagedBank)) && (R(w) | R(w + 1) << 8) > 0x4000) w += 2; if (w - p >= 8) { Flush(p); add(p, w, RegionType.Word, null); p = d = w; continue; } p++;
        }
        Flush(e); int Distinct(int x, int y) { var h = new HashSet<byte>(); for (; x < y; x++) h.Add(R(x)); return h.Count; }
    }
}

/// <summary>Subroutine dependency tree.</summary>
public sealed class CallGraph
{
    public sealed record Node(Loc Start, string Name, List<Loc> Calls, List<Loc> CalledBy, List<string> RomCalls, int Size); public SortedDictionary<Loc, Node> Nodes { get; } = new();
    public static CallGraph Build(Analysis a)
    {
        var g = new CallGraph(); var roots = a.Subroutines.Concat(a.Image.Entries).Where(a.Code.ContainsKey).Distinct().ToList();
        foreach (var r in roots) { var n = new Node(r, a.LabelFor(r), new(), new(), new(), 0); var seen = new HashSet<Loc>(); var q = new Stack<Loc>(); q.Push(r); int size = 0; while (q.Count > 0) { var l = q.Pop(); while (a.Code.TryGetValue(l, out var i) && seen.Add(l)) { size += i.Length; if (i.Target is int t) { var to = a.Target(l, t); if (i.Flow is FlowKind.Call or FlowKind.ConditionalCall or FlowKind.Restart) { if (a.Code.ContainsKey(to)) { if (!n.Calls.Contains(to)) n.Calls.Add(to); } else if (RomSymbols.Find(t, a.Image.Profile) is { } s && !n.RomCalls.Contains(s.Name)) n.RomCalls.Add(s.Name); } else if (a.Subroutines.Contains(to) && to != r) { if (!n.Calls.Contains(to)) n.Calls.Add(to); } else q.Push(to); } if (i.Flow is FlowKind.Jump or FlowKind.Return or FlowKind.IndirectJump) break; l = l.Add(i.Length); if (a.Inline.TryGetValue(l, out int k)) l = l.Add(k); } } g.Nodes[r] = n with { Size = size }; }
        foreach (var n in g.Nodes.Values) foreach (var c in n.Calls) if (g.Nodes.TryGetValue(c, out var m)) m.CalledBy.Add(n.Start); return g;
    }
}

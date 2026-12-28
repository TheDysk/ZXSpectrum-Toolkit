using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
namespace ZXSpec.Core.Decompiler;

public enum RegionType { Unknown, Code, Byte, Word, Text, Sprite, Space, Ignore }
/// <summary>An address, plus the RAM bank for $C000-$FFFF on 128K machines (-1 when not banked).</summary>
public readonly record struct Loc(int Bank, int Address) : IComparable<Loc> { public int CompareTo(Loc o) => Bank != o.Bank ? Bank.CompareTo(o.Bank) : Address.CompareTo(o.Address); public Loc Add(int n) => new(Bank, (Address + n) & 0xFFFF); public override string ToString() => Bank >= 0 ? $"{Bank}:{Address:X4}" : $"{Address:X4}"; }
public sealed class Region { public Loc Start; public int Length; public RegionType Type; public string Title = ""; public int Width = 1, Height = 8; public bool Explicit; public Loc End => new(Start.Bank, Start.Address + Length); }

/// <summary>
/// Reads and writes SkoolKit-style control files: block directives (b c g s t u w i), sub-block directives (B C S T W), titles,
/// comments and @ label lines. Sprites use "@ addr sprite=w,h" and 128K banks use "bank:address".
/// </summary>
public sealed class ControlFile
{
    public List<Region> Regions { get; } = new(); public SortedDictionary<Loc, string> Labels { get; } = new(); public SortedDictionary<Loc, string> Comments { get; } = new(); public SortedDictionary<Loc, string> Titles { get; } = new(); readonly List<string> _other = new();
    static RegionType TypeOf(char c) => char.ToLowerInvariant(c) switch { 'c' => RegionType.Code, 'b' or 'g' => RegionType.Byte, 'w' => RegionType.Word, 't' => RegionType.Text, 's' or 'u' => RegionType.Space, 'i' => RegionType.Ignore, _ => RegionType.Unknown };
    static int Num(string s) => s.StartsWith('$') ? int.Parse(s[1..], NumberStyles.HexNumber) : s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? int.Parse(s[2..], NumberStyles.HexNumber) : int.Parse(s);
    static Loc Place(string s) { int i = s.IndexOf(':'); return i < 0 ? new(-1, Num(s)) : new(int.Parse(s[..i]), Num(s[(i + 1)..])); }
    public static ControlFile Parse(string text)
    {
        var c = new ControlFile(); var blocks = new List<(char D, Loc L, string T)>(); var subs = new List<Region>(); int n = 0; var sprites = new Dictionary<Loc, (int, int)>();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            n++; var l = raw.TrimEnd(); if (l.Length == 0 || l[0] is '#' or ';') continue; var m = Regex.Match(l, @"^(\S)\s*([0-9$xA-Fa-f:]+)(?:,([^\s]*))?(?:\s+(.*))?$"); if (l[0] == ' ') m = Regex.Match("C" + l.TrimStart(), @"^(\S)\s*([0-9$xA-Fa-f:]+)(?:,([^\s]*))?(?:\s+(.*))?$"); if (!m.Success) throw new FormatException($"Control file line {n} is not valid: {l}");
            char d = m.Groups[1].Value[0]; Loc a; try { a = Place(m.Groups[2].Value); } catch (Exception e) when (e is FormatException or OverflowException) { throw new FormatException($"Control file line {n}: bad address"); } string rest = m.Groups[4].Value, prm = m.Groups[3].Value;
            if (d == '@') { if (rest.StartsWith("label=")) c.Labels[a] = rest[6..].TrimStart('*'); else if (rest.StartsWith("sprite=")) { var p = rest[7..].Split(','); sprites[a] = (int.Parse(p[0]), int.Parse(p[1])); } else c._other.Add(l); continue; }
            if (d is 'D' or 'N' or 'E' or 'R' or 'M' or 'L') { if (d is 'D' or 'N' && rest.Length > 0) c.Comments[a] = c.Comments.TryGetValue(a, out var o) ? o + " " + rest : rest; else c._other.Add(l); continue; }
            var t = TypeOf(d); if (t == RegionType.Unknown) { c._other.Add(l); continue; }
            if (char.IsLower(d)) { blocks.Add((d, a, rest)); if (rest.Length > 0) c.Titles[a] = rest; } else { int len = prm.Length > 0 && int.TryParse(prm.Split(',')[0].TrimStart('$'), out int q) ? prm[0] == '$' ? Num(prm.Split(',')[0]) : q : 0; subs.Add(new Region { Start = a, Length = len, Type = t, Explicit = true }); if (rest.Length > 0) c.Comments[a] = rest; }
        }
        blocks.Sort((x, y) => x.L.CompareTo(y.L)); for (int i = 0; i < blocks.Count; i++) { var (d, a, t) = blocks[i]; int end = i + 1 < blocks.Count && blocks[i + 1].L.Bank == a.Bank ? blocks[i + 1].L.Address : 0x10000; c.Regions.Add(new Region { Start = a, Length = end - a.Address, Type = TypeOf(d), Title = t, Explicit = true }); }
        subs.Sort((x, y) => x.Start.CompareTo(y.Start)); for (int i = 0; i < subs.Count; i++) { if (subs[i].Length == 0) { int e = i + 1 < subs.Count && subs[i + 1].Start.Bank == subs[i].Start.Bank ? subs[i + 1].Start.Address : 0x10000; var bl = c.Regions.LastOrDefault(r => r.Start.Bank == subs[i].Start.Bank && r.Start.Address <= subs[i].Start.Address); if (bl != null) e = Math.Min(e, bl.End.Address); subs[i].Length = e - subs[i].Start.Address; } c.Mark(subs[i].Start, subs[i].Length, subs[i].Type); }
        foreach (var (a, (w, h)) in sprites) { var r = c.Regions.FirstOrDefault(r => r.Start == a); if (r != null) { r.Type = RegionType.Sprite; r.Width = w; r.Height = h; } } return c;
    }
    /// <summary>Marks a range as a type, splitting whatever regions it overlaps.</summary>
    public void Mark(Loc start, int length, RegionType type, int w = 1, int h = 8)
    {
        int s = start.Address, e = Math.Min(0x10000, s + length); if (e <= s) return; var add = new List<Region>();
        foreach (var r in Regions.Where(r => r.Start.Bank == start.Bank && r.Start.Address < e && r.Start.Address + r.Length > s).ToList()) { Regions.Remove(r); int rs = r.Start.Address, re = rs + r.Length; if (rs < s) add.Add(new Region { Start = r.Start, Length = s - rs, Type = r.Type, Title = r.Title, Width = r.Width, Height = r.Height, Explicit = r.Explicit }); if (re > e) add.Add(new Region { Start = new(start.Bank, e), Length = re - e, Type = r.Type, Width = r.Width, Height = r.Height, Explicit = r.Explicit }); }
        if (type != RegionType.Unknown) add.Add(new Region { Start = start, Length = e - s, Type = type, Width = w, Height = h, Explicit = true, Title = Titles.GetValueOrDefault(start, "") }); Regions.AddRange(add); Regions.Sort((a, b) => a.Start.CompareTo(b.Start));
    }
    public Region? Find(Loc l) => Regions.FirstOrDefault(r => r.Start.Bank == l.Bank && l.Address >= r.Start.Address && l.Address < r.Start.Address + r.Length);
    public override string ToString()
    {
        var s = new StringBuilder(); var it = new SortedDictionary<Loc, List<string>>(); void Add(Loc l, string t) { if (!it.TryGetValue(l, out var x)) it[l] = x = new(); x.Add(t); } static string A(Loc l) => l.Bank >= 0 ? $"{l.Bank}:{l.Address}" : l.Address.ToString();
        foreach (var (l, t) in Labels) Add(l, $"@ {A(l)} label={t}"); Region? prev = null;
        foreach (var r in Regions) { if (prev != null && (prev.Start.Bank != r.Start.Bank || prev.End.Address != r.Start.Address) && prev.End.Address < 0x10000) Add(prev.End, $"i {A(prev.End)}"); char d = r.Type switch { RegionType.Code => 'c', RegionType.Word => 'w', RegionType.Text => 't', RegionType.Space => 's', RegionType.Ignore => 'i', _ => 'b' }; Add(r.Start, $"{d} {A(r.Start)}{((Titles.GetValueOrDefault(r.Start) ?? r.Title) is { Length: > 0 } t ? " " + t : "")}"); if (r.Type == RegionType.Sprite) Add(r.Start, $"@ {A(r.Start)} sprite={r.Width},{r.Height}"); prev = r; } if (prev != null && prev.End.Address < 0x10000) Add(prev.End, $"i {A(prev.End)}");
        foreach (var (l, t) in Comments) Add(l, $"N {A(l)} {t}"); foreach (var x in it.Values) foreach (var l in x) s.AppendLine(l); foreach (var l in _other) s.AppendLine(l); return s.ToString();
    }
}

/// <summary>Reads execution traces from emulators.</summary>
public static class TraceMap
{
    /// <summary>
    /// Accepts 8K bitmaps (one bit per address), 64K byte maps, and text files listing addresses or "address,count" (hex with 0x
    /// or $, otherwise decimal; four-digit values containing A-F are read as hex).
    /// </summary>
    public static HashSet<int> Parse(byte[] d)
    {
        var s = new HashSet<int>(); if (d.Length == 8192) { for (int i = 0; i < 65536; i++) if ((d[i >> 3] & 1 << (i & 7)) != 0) s.Add(i); return s; } if (d.Length == 65536) { for (int i = 0; i < 65536; i++) if (d[i] != 0) s.Add(i); return s; } var t = Encoding.Latin1.GetString(d); bool hex = Regex.IsMatch(t, @"(?m)^\s*(?:PC\s*=?\s*)?[0-9]*[A-Fa-f][0-9A-Fa-f]*\b") && !Regex.IsMatch(t, @"(?m)^\s*(0x|\$)");
        foreach (Match m in Regex.Matches(t, @"(?m)^\s*(?:PC\s*=?\s*)?(0x[0-9A-Fa-f]+|\$[0-9A-Fa-f]+|[0-9A-Fa-f]+)\b")) { var v = m.Groups[1].Value; int a; if (v.StartsWith("0x")) a = Convert.ToInt32(v[2..], 16); else if (v[0] == '$') a = Convert.ToInt32(v[1..], 16); else if (!int.TryParse(v, hex ? NumberStyles.HexNumber : NumberStyles.Integer, CultureInfo.InvariantCulture, out a)) continue; if (a is >= 0 and <= 0xFFFF) s.Add(a); } if (s.Count == 0) throw new FormatException("No addresses were found in this trace map."); return s;
    }
    /// <summary>Replays an RZX recording in the built-in emulator and records which addresses execute. Needs the user's ROM.</summary>
    public static HashSet<int> FromRzx(Formats.RzxFile z, Roms.RomRepository roms, int maxFrames = 15000)
    {
        var st = z.LoadSnapshot() ?? throw new Formats.MediaFormatException("This RZX has no embedded snapshot."); if (!roms.TryLoad(st)) throw new Formats.MediaFormatException($"Replaying an RZX needs the {st.Profile.DisplayName} ROM. Add it in the ROM Manager."); var m = new Machine.SpectrumMachine(st) { ExecutionMap = new bool[65536], ModelContention = false };
        foreach (var f in z.Frames.Take(maxFrames)) { int p = 0; m.InputOverride = _ => p < f.Inputs.Length ? f.Inputs[p++] : (byte)0xFF; int left = f.FetchCount; while (left > 0) { int pc = st.Regs.PC; byte op = st.Read(pc); if (!st.Regs.Halted) m.ExecutionMap[pc] = true; m.Cpu.Step(); left -= op is 0xCB or 0xED or 0xDD or 0xFD ? 2 : 1; } m.Cpu.Interrupt(); } return m.ExecutionMap.Select((b, i) => (b, i)).Where(x => x.b).Select(x => x.i).ToHashSet();
    }
}

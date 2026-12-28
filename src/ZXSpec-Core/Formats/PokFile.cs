using System.Text;
using ZXSpec.Core.Machine;
namespace ZXSpec.Core.Formats;

public sealed record Poke(int Bank, int Address, int Value, int Original) { public bool AsksUser => Value > 255; }
public sealed class Trainer { public string Name { get; set; } = ""; public List<Poke> Pokes { get; } = new(); public bool Enabled { get; set; } public int UserValue { get; set; } }

/// <summary>.POK trainer files: parse, write and apply to snapshots or tapes.</summary>
public sealed class PokFile
{
    public List<Trainer> Trainers { get; } = new();
    public static PokFile Parse(string text)
    {
        var p = new PokFile(); Trainer? t = null; int line = 0;
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            line++; if (raw.Trim().Length == 0) continue; char k = char.ToUpperInvariant(raw[0]); if (k == 'Y') break; if (k == 'N') { p.Trainers.Add(t = new Trainer { Name = raw[1..].Trim() }); continue; } if (k is not ('M' or 'Z')) continue;
            var n = raw[1..].Split(' ', StringSplitOptions.RemoveEmptyEntries); if (n.Length < 3 || t == null || !int.TryParse(n[0], out int b) || !int.TryParse(n[1], out int a) || !int.TryParse(n[2], out int v)) throw new MediaFormatException($"POK line {line} is not valid: {raw}"); int o = 0; if (n.Length > 3) int.TryParse(n[3], out o); t.Pokes.Add(new Poke(b, a & 0xFFFF, v, o));
        }
        if (p.Trainers.Count == 0) throw new MediaFormatException("No trainers were found in this POK file."); return p;
    }
    public override string ToString() { var s = new StringBuilder(); foreach (var t in Trainers) { s.Append('N').Append(t.Name).Append("\r\n"); for (int i = 0; i < t.Pokes.Count; i++) { var p = t.Pokes[i]; s.Append(i == t.Pokes.Count - 1 ? 'Z' : 'M').Append($"{p.Bank,3} {p.Address,5} {p.Value,3} {p.Original,3}\r\n"); } } return s.Append("Y\r\n").ToString(); }
    static byte Val(Trainer t, Poke p) => (byte)(p.AsksUser ? t.UserValue : p.Value);
    /// <summary>Applies enabled trainers. Bank bit 3 set means "whatever is paged in", as in the published format.</summary>
    public int Apply(SpectrumMachineState m) { int n = 0; foreach (var t in Trainers.Where(t => t.Enabled)) foreach (var p in t.Pokes) { if ((p.Bank & 8) != 0 || !m.Profile.HasPort7FFD || p.Address < 0xC000) m.Write(p.Address, Val(t, p)); else m.Banks[p.Bank & 7][p.Address & 0x3FFF] = Val(t, p); n++; } return n; }
    /// <summary>Patches any CODE block on a tape or disk that covers a poked address. Returns pokes applied and those that no block covers.</summary>
    public (int Applied, List<Poke> Missed) Apply(MediaContainer c) { int n = 0; var miss = new List<Poke>(); foreach (var t in Trainers.Where(t => t.Enabled)) foreach (var p in t.Pokes) { var f = c.Files.LastOrDefault(f => f.Type == MediaFileType.Bytes && p.Address >= f.Start && p.Address < f.Start + f.Data.Length); if (f == null) { miss.Add(p); continue; } f.Data[p.Address - f.Start] = Val(t, p); n++; } return (n, miss); }
}

using System.Text;
using System.Text.RegularExpressions;
namespace ZXSpec.Core.Graphics;

/// <summary>1-bit picture edited in the sprite and tile designers.</summary>
public sealed class PixelArt
{
    public int Width { get; private set; } public int Height { get; private set; } bool[] _p; public PixelArt(int w, int h) { Width = w; Height = h; _p = new bool[w * h]; }
    public bool this[int x, int y] { get => _p[y * Width + x]; set => _p[y * Width + x] = value; }
    public PixelArt Clone() { var c = new PixelArt(Width, Height); _p.CopyTo(c._p, 0); return c; } void Map(Func<int, int, bool> f) { var n = new bool[_p.Length]; for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) n[y * Width + x] = f(x, y); _p = n; }
    public void Clear() => Map((_, _) => false); public void Invert() => Map((x, y) => !this[x, y]); public void FlipX() => Map((x, y) => this[Width - 1 - x, y]); public void FlipY() => Map((x, y) => this[x, Height - 1 - y]); public void Shift(int dx, int dy) => Map((x, y) => this[(x - dx + Width) % Width, (y - dy + Height) % Height]);
    public void Rotate() { if (Width == Height) Map((x, y) => this[y, Width - 1 - x]); } public void Resize(int w, int h) { var o = Clone(); Width = w; Height = h; _p = new bool[w * h]; for (int y = 0; y < Math.Min(h, o.Height); y++) for (int x = 0; x < Math.Min(w, o.Width); x++) this[x, y] = o[x, y]; }
    public byte[] ToBytes() { int wb = (Width + 7) / 8; var b = new byte[wb * Height]; for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) if (this[x, y]) b[y * wb + x / 8] |= (byte)(0x80 >> (x & 7)); return b; }
    public static PixelArt FromBytes(ReadOnlySpan<byte> d, int w, int h) { var p = new PixelArt(w, h); int wb = (w + 7) / 8; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) p[x, y] = y * wb + x / 8 < d.Length && (d[y * wb + x / 8] & 0x80 >> (x & 7)) != 0; return p; }
    public Bitmap Render(byte attr = 0x38, int scale = 1) { int br = (attr & 0x40) != 0 ? 8 : 0; var b = new Bitmap(Width, Height); for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) b.Set(x, y, SpectrumPalette.Rgb[br + (this[x, y] ? attr & 7 : attr >> 3 & 7)]); return scale == 1 ? b : b.Scale(scale); }
    public string ToSprite(string name) { var s = new StringBuilder($"#SPRITE {name},{Width},{Height}\n"); for (int y = 0; y < Height; y++) { for (int x = 0; x < Width; x++) s.Append(this[x, y] ? '#' : '.'); s.Append('\n'); } return s.Append("#END").ToString(); }
}
/// <summary>Generates directive blocks and keeps them up to date inside a source file.</summary>
public static class AssetBlocks
{
    public static string Tiles(string name, IEnumerable<(PixelArt Art, byte Attr)> tiles) { var s = new StringBuilder($"#UDG {name}\n"); bool font = name.Length == 1; foreach (var (a, at) in tiles) { s.Append(string.Join(",", a.ToBytes())).Append('\n'); if (!font && at != 255) s.Append($"attr {at}\n"); } return s.Append("#END").ToString(); }
    public static string Map(string name, int w, int h, byte[] cells, bool rle) { var s = new StringBuilder($"#MAP {name},{w},{h}{(rle ? ",RLE" : "")}\n"); bool wide = cells.Any(c => c > 35); for (int y = 0; y < h; y++) { s.Append(wide ? string.Join(",", cells.Skip(y * w).Take(w)) : string.Concat(cells.Skip(y * w).Take(w).Select(c => c == 0 ? '.' : c < 10 ? (char)('0' + c) : (char)('A' + c - 10)))); s.Append('\n'); } return s.Append("#END").ToString(); }
    /// <summary>Replaces the block that defines a name, or inserts it before the first program line.</summary>
    public static string Update(string source, string kind, string name, string block)
    {
        var l = source.Replace("\r", "").Split('\n').ToList(); int s = l.FindIndex(x => Regex.IsMatch(x, $@"^\s*#{kind}\s+@?{Regex.Escape(name)}\s*(,|$)", RegexOptions.IgnoreCase)); if (s >= 0) { int e = s; if (!l[s].Contains('"')) while (e + 1 < l.Count && !l[e].Trim().StartsWith("#END", StringComparison.OrdinalIgnoreCase)) e++; l.RemoveRange(s, e - s + 1); l.InsertRange(s, block.Split('\n')); return string.Join("\n", l); }
        int at = 0; int i = 0; while (i < l.Count) { var t = l[i].Trim(); if (t.StartsWith("#SPRITE", StringComparison.OrdinalIgnoreCase) && !t.Contains('"') || t.StartsWith("#UDG", StringComparison.OrdinalIgnoreCase) || t.StartsWith("#MAP", StringComparison.OrdinalIgnoreCase)) { while (i < l.Count && !l[i].Trim().StartsWith("#END", StringComparison.OrdinalIgnoreCase)) i++; at = ++i; continue; } if (t.Length == 0 || t[0] == '#' || t[0] == '\'' || t.StartsWith("//")) { i++; if (t.Length > 0) at = i; continue; } break; } l.InsertRange(Math.Min(at, l.Count), block.Split('\n')); return string.Join("\n", l);
    }
}

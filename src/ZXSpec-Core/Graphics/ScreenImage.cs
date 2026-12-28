using ZXSpec.Core.Formats;
namespace ZXSpec.Core.Graphics;

public static class SpectrumPalette
{
    /// <summary>RGB values for colours 0-7 (normal) and 8-15 (bright).</summary>
    public static readonly uint[] Rgb = { 0, 0x0000D7, 0xD70000, 0xD700D7, 0x00D700, 0x00D7D7, 0xD7D700, 0xD7D7D7, 0, 0x0000FF, 0xFF0000, 0xFF00FF, 0x00FF00, 0x00FFFF, 0xFFFF00, 0xFFFFFF };
    public static readonly string[] Names = { "Black", "Blue", "Red", "Magenta", "Green", "Cyan", "Yellow", "White" };
    /// <summary>ULAplus palette byte (GGGRRRBB) to RGB.</summary>
    public static uint UlaPlus(byte v) { int g = v >> 5, r = v >> 2 & 7, b = v & 3; b = b << 1 | (b != 0 ? 1 : 0); return (uint)(r * 255 / 7 << 16 | g * 255 / 7 << 8 | b * 255 / 7); }
}

/// <summary>A 256x192 Spectrum screen: 6912 bytes, optionally with a border byte (6913) or ULAplus palette (6976).</summary>
public sealed class ScreenImage
{
    public byte[] Data { get; } = new byte[6912]; public byte? Border { get; set; } public byte[]? UlaPlus { get; set; }
    public static int Offset(int x, int y) => (y & 0xC0) << 5 | (y & 7) << 8 | (y & 0x38) << 2 | x >> 3;
    public static ScreenImage Parse(byte[] d) { if (d.Length is not (6912 or 6913 or 6976 or 6144)) throw new MediaFormatException($"Not a Spectrum screen (size {d.Length})."); var s = new ScreenImage(); Array.Copy(d, s.Data, Math.Min(6912, d.Length)); if (d.Length == 6144) Array.Fill(s.Data, (byte)0x38, 6144, 768); if (d.Length == 6913) s.Border = d[6912]; if (d.Length == 6976) s.UlaPlus = d[6912..]; return s; }
    public byte[] ToBytes() => UlaPlus != null ? Data.Concat(UlaPlus).ToArray() : Border is byte b ? Data.Append(b).ToArray() : (byte[])Data.Clone();
    public bool GetPixel(int x, int y) => (Data[Offset(x, y)] & 0x80 >> (x & 7)) != 0;
    public byte Attr(int col, int row) => Data[6144 + row * 32 + col];
    public Bitmap Render(bool flashPhase = false, bool attributes = true)
    {
        var b = new Bitmap(256, 192);
        for (int y = 0; y < 192; y++) for (int x = 0; x < 256; x++)
            {
                byte a = attributes ? Attr(x >> 3, y >> 3) : (byte)0x38; bool on = GetPixel(x, y); if (UlaPlus != null) { int cl = (a >> 6) * 16; b.Set(x, y, SpectrumPalette.UlaPlus(UlaPlus[cl + (on ? a & 7 : 8 + (a >> 3 & 7))])); continue; } if (flashPhase && (a & 0x80) != 0) on = !on; int br = (a & 0x40) != 0 ? 8 : 0; b.Set(x, y, SpectrumPalette.Rgb[br + (on ? a & 7 : a >> 3 & 7)]);
            }
        return b;
    }
}

public enum DitherMode { None, FloydSteinberg, Bayer2, Bayer4, Bayer8, Atkinson }
/// <summary>Settings for the picture to .SCR converter.</summary>
public sealed record ConvertOptions
{
    public DitherMode Dither { get; init; } = DitherMode.FloydSteinberg;
    public double Brightness { get; init; } public double Contrast { get; init; } = 1; public double Saturation { get; init; } = 1;
    /// <summary>0-1: how strongly the error is spread.</summary>
    public double DitherStrength { get; init; } = 1;
    /// <summary>-1 favours normal colours, +1 favours BRIGHT.</summary>
    public double BrightBias { get; init; }
    /// <summary>0-1: attribute clash priority. Higher values keep neighbouring cells on the same colours.</summary>
    public double ClashSmoothing { get; init; }
    public bool Monochrome { get; init; } public int MonoInk { get; init; } public int MonoPaper { get; init; } = 7;
    public byte? Border { get; init; }
}

/// <summary>Converts any picture to a Spectrum screen, choosing the best INK/PAPER pair for every 8x8 cell.</summary>
public static class ScreenConverter
{
    static readonly int[] B2 = { 0, 2, 3, 1 }; static readonly int[] B4 = Expand(B2, 2), B8 = Expand(B4, 4);
    static int[] Expand(int[] m, int n) { var o = new int[4 * n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { int v = m[y * n + x] * 4; o[y * 2 * n + x] = v; o[y * 2 * n + x + n] = v + 2; o[(y + n) * 2 * n + x] = v + 3; o[(y + n) * 2 * n + x + n] = v + 1; } return o; }

    public static ScreenImage Convert(Bitmap src, ConvertOptions? options = null)
    {
        var o = options ?? new ConvertOptions(); var im = src.Resize(256, 192); var px = new float[192 * 256 * 3];
        for (int i = 0; i < 192 * 256; i++)
        {
            double r = im.Pixels[i * 4], g = im.Pixels[i * 4 + 1], b = im.Pixels[i * 4 + 2], l = .299 * r + .587 * g + .114 * b; r = l + (r - l) * o.Saturation; g = l + (g - l) * o.Saturation; b = l + (b - l) * o.Saturation; if (o.Monochrome) r = g = b = l;
            px[i * 3] = Adj(r, o); px[i * 3 + 1] = Adj(g, o); px[i * 3 + 2] = Adj(b, o);
        }
        var attr = new byte[768]; var s = new ScreenImage { Border = o.Border };
        for (int cy = 0; cy < 24; cy++) for (int cx = 0; cx < 32; cx++) attr[cy * 32 + cx] = o.Monochrome ? (byte)(o.MonoInk & 7 | (o.MonoPaper & 7) << 3) : BestAttr(px, cx, cy, o, attr);
        attr.CopyTo(s.Data, 6144); float k = (float)o.DitherStrength;
        for (int y = 0; y < 192; y++) for (int x = 0; x < 256; x++)
            {
                byte a = attr[(y >> 3) * 32 + (x >> 3)]; int br = (a & 0x40) != 0 ? 8 : 0; uint ci = SpectrumPalette.Rgb[br + (a & 7)], cp = SpectrumPalette.Rgb[br + (a >> 3 & 7)]; int i = (y * 256 + x) * 3; float r = px[i], g = px[i + 1], b = px[i + 2]; bool ink;
                if (o.Dither is DitherMode.Bayer2 or DitherMode.Bayer4 or DitherMode.Bayer8)
                {
                    int n = o.Dither == DitherMode.Bayer2 ? 2 : o.Dither == DitherMode.Bayer4 ? 4 : 8; var m = n == 2 ? B2 : n == 4 ? B4 : B8; float th = (m[(y % n) * n + x % n] + .5f) / (n * n); float dr = R(ci) - R(cp), dg = G(ci) - G(cp), db = B(ci) - B(cp), len = dr * dr + dg * dg + db * db; float t = len == 0 ? 0 : ((r - R(cp)) * dr + (g - G(cp)) * dg + (b - B(cp)) * db) / len; ink = t > .5f + (th - .5f) * k;
                }
                else
                {
                    ink = Dist(r, g, b, ci) < Dist(r, g, b, cp); uint c = ink ? ci : cp; float er = Clamp(r - R(c)) * k, eg = Clamp(g - G(c)) * k, eb = Clamp(b - B(c)) * k;
                    void Sp(int dx, int dy, float w) { int xx = x + dx, yy = y + dy; if (xx < 0 || xx > 255 || yy > 191) return; int j = (yy * 256 + xx) * 3; px[j] += er * w; px[j + 1] += eg * w; px[j + 2] += eb * w; }
                    if (o.Dither == DitherMode.FloydSteinberg) { Sp(1, 0, 7 / 16f); Sp(-1, 1, 3 / 16f); Sp(0, 1, 5 / 16f); Sp(1, 1, 1 / 16f); } else if (o.Dither == DitherMode.Atkinson) { Sp(1, 0, .125f); Sp(2, 0, .125f); Sp(-1, 1, .125f); Sp(0, 1, .125f); Sp(1, 1, .125f); Sp(0, 2, .125f); }
                }
                if (ink) s.Data[ScreenImage.Offset(x, y)] |= (byte)(0x80 >> (x & 7));
            }
        return s;
    }
    static float Clamp(float v) => Math.Clamp(v, -128, 128); static float Adj(double v, ConvertOptions o) => (float)Math.Clamp((v - 128) * o.Contrast + 128 + o.Brightness * 128, 0, 255);
    static float R(uint c) => c >> 16 & 255; static float G(uint c) => c >> 8 & 255; static float B(uint c) => c & 255;
    static float Dist(float r, float g, float b, uint c) { float x = r - R(c), y = g - G(c), z = b - B(c); return x * x * .3f + y * y * .59f + z * z * .11f; }
    static byte BestAttr(float[] px, int cx, int cy, ConvertOptions o, byte[] done)
    {
        // Score each pair by how well mixtures of the two colours can represent the cell (dithered) or by nearest colour (undithered).
        double best = double.MaxValue; byte ba = 0x38; bool dith = o.Dither != DitherMode.None; int left = cx > 0 ? done[cy * 32 + cx - 1] : -1, up = cy > 0 ? done[(cy - 1) * 32 + cx] : -1; Span<double> d1 = stackalloc double[8];
        for (int br = 0; br < 16; br += 8) for (int i = 0; i < 8; i++) for (int p = i; p < 8; p++)
                {
                    uint ci = SpectrumPalette.Rgb[br + i], cp = SpectrumPalette.Rgb[br + p]; double e = 0; float dr = R(ci) - R(cp), dg = G(ci) - G(cp), db = B(ci) - B(cp), len = dr * dr * .3f + dg * dg * .59f + db * db * .11f;
                    for (int y = 0; y < 8 && e < best; y++) for (int x = 0; x < 8; x++) { int q = ((cy * 8 + y) * 256 + cx * 8 + x) * 3; float r = px[q], g = px[q + 1], b = px[q + 2]; double n = Math.Min(Dist(r, g, b, ci), Dist(r, g, b, cp)); if (dith && len > 0) { float t = Math.Clamp(((r - R(cp)) * dr * .3f + (g - G(cp)) * dg * .59f + (b - B(cp)) * db * .11f) / len, 0, 1); float mr = R(cp) + dr * t, mg = G(cp) + dg * t, mb = B(cp) + db * t; float X = r - mr, Y = g - mg, Z = b - mb; n = n * .12 + (X * X * .3 + Y * Y * .59 + Z * Z * .11); } e += n; }
                    e *= 1 - o.BrightBias * .35 * (br == 8 ? 1 : -1); byte a = (byte)(i | p << 3 | (br == 8 ? 0x40 : 0)); if (o.ClashSmoothing > 0) { e += 1; if (a == left) e *= 1 - .3 * o.ClashSmoothing; if (a == up) e *= 1 - .3 * o.ClashSmoothing; } if (e < best) { best = e; ba = a; }
                }
        return ba;
    }
    /// <summary>Counts cells whose source needed more than two colours, as a clash indicator (0-768).</summary>
    public static int CountClashes(Bitmap src) { var im = src.Resize(256, 192); int n = 0; for (int cy = 0; cy < 24; cy++) for (int cx = 0; cx < 32; cx++) { var set = new HashSet<int>(); for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) { uint c = im.Get(cx * 8 + x, cy * 8 + y); int bi = 0; float bd = float.MaxValue; for (int i = 0; i < 8; i++) { float dd = Dist(R(c), G(c), B(c), SpectrumPalette.Rgb[i]); if (dd < bd) { bd = dd; bi = i; } } set.Add(bi); } if (set.Count > 2) n++; } return n; }
}

/// <summary>Renders raw memory as graphics and finds likely sprites and fonts.</summary>
public static class SpriteRipper
{
    /// <summary>Draws memory as a 1-bit picture, widthBytes per row.</summary>
    public static Bitmap Render(ReadOnlySpan<byte> d, int widthBytes, uint ink = 0, uint paper = 0xFFFFFF) { int h = Math.Max(1, (d.Length + widthBytes - 1) / widthBytes); var b = new Bitmap(widthBytes * 8, h); for (int y = 0; y < h; y++) for (int x = 0; x < widthBytes * 8; x++) { int i = y * widthBytes + (x >> 3); b.Set(x, y, i < d.Length && (d[i] & 0x80 >> (x & 7)) != 0 ? ink : paper); } return b; }
    /// <summary>Lays out consecutive sprites as a sheet.</summary>
    public static Bitmap Sheet(ReadOnlySpan<byte> d, int wBytes, int h, int columns = 16) { int sz = wBytes * h, n = Math.Max(1, d.Length / sz), rows = (n + columns - 1) / columns, cw = wBytes * 8 + 1, ch = h + 1; var b = new Bitmap(columns * cw + 1, rows * ch + 1); for (int i = 0; i < b.Pixels.Length; i += 4) { b.Pixels[i] = 70; b.Pixels[i + 1] = 80; b.Pixels[i + 2] = 110; } for (int s = 0; s < n && (s + 1) * sz <= d.Length; s++) for (int y = 0; y < h; y++) for (int x = 0; x < wBytes * 8; x++) b.Set(s % columns * cw + 1 + x, s / columns * ch + 1 + y, (d[s * sz + y * wBytes + (x >> 3)] & 0x80 >> (x & 7)) != 0 ? 0xFFFFFFu : 0); return b; }

    public sealed record Region(int Start, int Length, int WidthBytes, int Height, double Score);
    /// <summary>Scans data regions for graphics: rows that resemble the row one stride away, with moderate ink density.</summary>
    public static List<Region> Detect(Func<int, byte> read, IEnumerable<(int Start, int End)> dataRegions)
    {
        var r = new List<Region>();
        foreach (var (st, end) in dataRegions)
            for (int p = st; p + 64 <= end;)
            {
                double b8 = Score(read, p, 1), b16 = Score(read, p, 2); double best = Math.Max(b8, b16); int w = b16 > b8 + .03 ? 2 : 1; if (best < .66) { p += 32; continue; }
                int e = p + 64; while (e + 32 <= end && Score(read, e - 32, w) > .62) e += 32; int h = w == 1 ? 8 : 16, sz = w * h, len = (e - p) / sz * sz; if (len >= 64) r.Add(new Region(p, len, w, h, best)); p = Math.Max(e, p + 32);
            }
        return r;
    }
    static double Score(Func<int, byte> rd, int p, int w)
    {
        int same = 0, tot = 0, ink = 0, zero = 0, ff = 0; for (int i = 0; i < 64; i++) { byte a = rd(p + i); ink += System.Numerics.BitOperations.PopCount((uint)a); if (a == 0) zero++; if (a == 255) ff++; if (i + w < 64) { same += 8 - System.Numerics.BitOperations.PopCount((uint)(a ^ rd(p + i + w))); tot += 8; } } double d = ink / 512.0; if (zero > 44 || ff > 44 || d < .12 || d > .85) return 0; int distinct = Enumerable.Range(0, 64).Select(i => rd(p + i)).Distinct().Count(); if (distinct < 8) return 0; return (double)same / tot;
    }
}

/// <summary>Run-length coding used by #MAP ... RLE: count (1-255), value pairs ended by a zero count.</summary>
public static class Rle
{
    public static byte[] Pack(ReadOnlySpan<byte> d) { var o = new List<byte>(); for (int i = 0; i < d.Length;) { int n = 1; while (n < 255 && i + n < d.Length && d[i + n] == d[i]) n++; o.Add((byte)n); o.Add(d[i]); i += n; } o.Add(0); return o.ToArray(); }
    public static byte[] Unpack(ReadOnlySpan<byte> d) { var o = new List<byte>(); for (int i = 0; i + 1 < d.Length && d[i] != 0; i += 2) for (int k = 0; k < d[i]; k++) o.Add(d[i + 1]); return o.ToArray(); }
}

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using ZXSpec.Core.Formats;
namespace ZXSpec.Core.Graphics;

/// <summary>Simple 32-bit RGBA bitmap with pure C# PNG and BMP codecs.</summary>
public sealed class Bitmap
{
    public int Width { get; } public int Height { get; } /// <summary>RGBA, 4 bytes per pixel.</summary>
    public byte[] Pixels { get; }
    public Bitmap(int w, int h) { Width = w; Height = h; Pixels = new byte[w * h * 4]; for (int i = 3; i < Pixels.Length; i += 4) Pixels[i] = 255; }
    public void Set(int x, int y, uint rgb) { int p = (y * Width + x) * 4; Pixels[p] = (byte)(rgb >> 16); Pixels[p + 1] = (byte)(rgb >> 8); Pixels[p + 2] = (byte)rgb; Pixels[p + 3] = 255; }
    public uint Get(int x, int y) { int p = (y * Width + x) * 4; return (uint)(Pixels[p] << 16 | Pixels[p + 1] << 8 | Pixels[p + 2]); }
    /// <summary>Area-averaging resize.</summary>
    public Bitmap Resize(int w, int h)
    {
        if (w == Width && h == Height) return this; var o = new Bitmap(w, h);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                double x0 = (double)x * Width / w, x1 = (double)(x + 1) * Width / w, y0 = (double)y * Height / h, y1 = (double)(y + 1) * Height / h, r = 0, g = 0, b = 0, t = 0;
                for (int yy = (int)y0; yy < Math.Ceiling(y1) && yy < Height; yy++) for (int xx = (int)x0; xx < Math.Ceiling(x1) && xx < Width; xx++)
                    { double a = (Math.Min(xx + 1, x1) - Math.Max(xx, x0)) * (Math.Min(yy + 1, y1) - Math.Max(yy, y0)); int p = (yy * Width + xx) * 4; r += Pixels[p] * a; g += Pixels[p + 1] * a; b += Pixels[p + 2] * a; t += a; }
                o.Set(x, y, (uint)((int)(r / t + .5) << 16 | (int)(g / t + .5) << 8 | (int)(b / t + .5)));
            }
        return o;
    }
    public Bitmap Scale(int n) { var o = new Bitmap(Width * n, Height * n); for (int y = 0; y < o.Height; y++) for (int x = 0; x < o.Width; x++) o.Set(x, y, Get(x / n, y / n)); return o; }

    public byte[] ToPng()
    {
        var raw = new byte[(Width * 3 + 1) * Height]; int q = 0; for (int y = 0; y < Height; y++) { raw[q++] = 0; for (int x = 0; x < Width; x++) { int p = (y * Width + x) * 4; raw[q++] = Pixels[p]; raw[q++] = Pixels[p + 1]; raw[q++] = Pixels[p + 2]; } }
        using var o = new MemoryStream(); o.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 13, 10, 26, 10 }); var h = new byte[13]; BinaryPrimitives.WriteInt32BigEndian(h, Width); BinaryPrimitives.WriteInt32BigEndian(h.AsSpan(4), Height); h[8] = 8; h[9] = 2;
        void Chunk(string t, byte[] d) { var b = new byte[4 + d.Length]; Encoding.ASCII.GetBytes(t).CopyTo(b, 0); d.CopyTo(b, 4); var l = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(l, d.Length); o.Write(l); o.Write(b); BinaryPrimitives.WriteUInt32BigEndian(l, Roms.Crc32.Compute(b)); o.Write(l); }
        Chunk("IHDR", h); Chunk("IDAT", SzxFormat.Deflate(raw)); Chunk("IEND", Array.Empty<byte>()); return o.ToArray();
    }
    public byte[] ToBmp()
    {
        int st = (Width * 3 + 3) & ~3; var o = new List<byte>(); o.Ascii("BM"); o.I32(54 + st * Height); o.I32(0); o.I32(54); o.I32(40); o.I32(Width); o.I32(Height); o.U16(1); o.U16(24); o.I32(0); o.I32(st * Height); o.I32(2835); o.I32(2835); o.I32(0); o.I32(0);
        for (int y = Height - 1; y >= 0; y--) { int n = 0; for (int x = 0; x < Width; x++) { uint c = Get(x, y); o.Add((byte)c); o.Add((byte)(c >> 8)); o.Add((byte)(c >> 16)); n += 3; } while (n++ < st) o.Add(0); } return o.ToArray();
    }
    public static Bitmap Load(byte[] d) => d.Length > 8 && d[0] == 0x89 && d[1] == 'P' ? Png(d) : d.Length > 54 && d[0] == 'B' && d[1] == 'M' ? Bmp(d) : throw new MediaFormatException("Only PNG and BMP pictures can be read here.");
    static Bitmap Bmp(byte[] d)
    {
        var r = new ByteReader(d, 10); int off = r.I32(); int hs = r.I32(), w = r.I32(), h = r.I32(); r.U16(); int bpp = r.U16(), cmp = r.I32(); r.Pos += 12; int nc = r.I32(); if (cmp is not (0 or 3) || w <= 0) throw new MediaFormatException("Compressed BMP files are not supported."); bool td = h < 0; h = Math.Abs(h); var b = new Bitmap(w, h); int st = (w * bpp + 31) / 32 * 4, pal = 14 + hs;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int p = off + (td ? y : h - 1 - y) * st; uint c; switch (bpp) { case 24: p += x * 3; c = (uint)(d[p + 2] << 16 | d[p + 1] << 8 | d[p]); break; case 32: p += x * 4; c = (uint)(d[p + 2] << 16 | d[p + 1] << 8 | d[p]); break; case 8: case 4: case 1: { int i = d[p + x * bpp / 8] >> 8 - bpp - x * bpp % 8 & (1 << bpp) - 1; int q = pal + i * 4; c = (uint)(d[q + 2] << 16 | d[q + 1] << 8 | d[q]); break; } default: throw new MediaFormatException($"{bpp}-bit BMP files are not supported."); } b.Set(x, y, c); }
        return b;
    }
    static Bitmap Png(byte[] d)
    {
        int p = 8, w = 0, h = 0, bits = 8, ct = 2, il = 0; byte[] pal = Array.Empty<byte>(), tr = Array.Empty<byte>(); var idat = new MemoryStream();
        while (p + 8 <= d.Length)
        {
            int n = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(p)); string t = Encoding.ASCII.GetString(d, p + 4, 4); p += 8; if (n < 0 || p + n > d.Length) throw new MediaFormatException("PNG file is truncated."); if (t == "IHDR") { w = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(p)); h = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(p + 4)); bits = d[p + 8]; ct = d[p + 9]; il = d[p + 12]; } else if (t == "PLTE") pal = d[p..(p + n)]; else if (t == "tRNS") tr = d[p..(p + n)]; else if (t == "IDAT") idat.Write(d, p, n); else if (t == "IEND") break; p += n + 4;
        }
        if (il != 0) throw new MediaFormatException("Interlaced PNG files are not supported."); int ch = ct switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new MediaFormatException("Unknown PNG colour type.") }; int bpp = Math.Max(1, ch * bits / 8), st = (w * ch * bits + 7) / 8; var raw = SzxFormat.Inflate(idat.ToArray()); if (raw.Length < (st + 1) * h) throw new MediaFormatException("PNG data is too short."); var img = new Bitmap(w, h); var prev = new byte[st];
        for (int y = 0; y < h; y++)
        {
            int f = raw[y * (st + 1)]; var c = raw.AsSpan(y * (st + 1) + 1, st).ToArray();
            for (int i = 0; i < st; i++) { int a = i >= bpp ? c[i - bpp] : 0, b = prev[i], e = i >= bpp ? prev[i - bpp] : 0; int add = f switch { 1 => a, 2 => b, 3 => (a + b) / 2, 4 => Paeth(a, b, e), _ => 0 }; c[i] += (byte)add; } prev = c;
            for (int x = 0; x < w; x++)
            {
                int S(int k) => bits == 16 ? c[(x * ch + k) * 2] : bits == 8 ? c[x * ch + k] : c[x * bits / 8] >> 8 - bits - x * bits % 8 & (1 << bits) - 1; int r, g, b, al = 255;
                if (ct == 3) { int i = S(0); r = pal[i * 3]; g = pal[i * 3 + 1]; b = pal[i * 3 + 2]; if (i < tr.Length) al = tr[i]; } else if (ch <= 2) { r = g = b = bits < 8 ? S(0) * 255 / ((1 << bits) - 1) : S(0); if (ch == 2) al = S(1); } else { r = S(0); g = S(1); b = S(2); if (ch == 4) al = S(3); }
                img.Set(x, y, (uint)(r * al / 255 << 16 | g * al / 255 << 8 | b * al / 255));
            }
        }
        return img;
    }
    static int Paeth(int a, int b, int c) { int p = a + b - c, x = Math.Abs(p - a), y = Math.Abs(p - b), z = Math.Abs(p - c); return x <= y && x <= z ? a : y <= z ? b : c; }
}

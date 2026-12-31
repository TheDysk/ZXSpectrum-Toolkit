namespace ZXSpec.Core.Graphics;

/// <summary>Draws on a Spectrum screen the way the machine does: pixels in one place, two colours for each 8x8 cell in another.</summary>
public sealed class ScreenPainter
{
    readonly ScreenImage _s; readonly Stack<byte[]> _undo = new(), _redo = new(); public ScreenPainter(ScreenImage s) => _s = s; public ScreenImage Screen => _s;
    public int Ink { get; set; } public int Paper { get; set; } = 7; public bool Bright { get; set; } public bool Flash { get; set; } /// <summary>Leave the colours alone and only change pixels.</summary>
    public bool KeepColours { get; set; } public byte Attribute => (byte)(Ink & 7 | (Paper & 7) << 3 | (Bright ? 64 : 0) | (Flash ? 128 : 0)); public bool CanUndo => _undo.Count > 0; public bool CanRedo => _redo.Count > 0;
    /// <summary>Call before each stroke, so that Undo takes back the whole of it.</summary>
    public void Begin() { _undo.Push((byte[])_s.Data.Clone()); _redo.Clear(); if (_undo.Count > 200) { var k = _undo.Take(150).Reverse().ToList(); _undo.Clear(); foreach (var x in k) _undo.Push(x); } }
    public void Undo() { if (_undo.Count == 0) return; _redo.Push((byte[])_s.Data.Clone()); _undo.Pop().CopyTo(_s.Data, 0); } public void Redo() { if (_redo.Count == 0) return; _undo.Push((byte[])_s.Data.Clone()); _redo.Pop().CopyTo(_s.Data, 0); }
    static bool In(int x, int y) => x is >= 0 and < 256 && y is >= 0 and < 192;
    public void Pixel(int x, int y, bool on) { if (!In(x, y)) return; int o = ScreenImage.Offset(x, y); byte m = (byte)(0x80 >> (x & 7)); if (on) _s.Data[o] |= m; else _s.Data[o] &= (byte)~m; if (!KeepColours) Colour(x / 8, y / 8); }
    public void Colour(int col, int row) { if (col is >= 0 and < 32 && row is >= 0 and < 24) _s.Data[6144 + row * 32 + col] = Attribute; }
    public void Line(int x0, int y0, int x1, int y1, bool on) { int n = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)); for (int i = 0; i <= n; i++) Pixel(n == 0 ? x0 : (int)Math.Round(x0 + (double)(x1 - x0) * i / n), n == 0 ? y0 : (int)Math.Round(y0 + (double)(y1 - y0) * i / n), on); }
    /// <summary>Fills an area of pixels that are all on or all off.</summary>
    public void Fill(int x, int y) { if (!In(x, y)) return; bool was = _s.GetPixel(x, y); var q = new Stack<(int, int)>(); q.Push((x, y)); var seen = new bool[256 * 192]; while (q.Count > 0) { var (a, b) = q.Pop(); if (!In(a, b) || seen[b * 256 + a] || _s.GetPixel(a, b) != was) continue; seen[b * 256 + a] = true; q.Push((a + 1, b)); q.Push((a - 1, b)); q.Push((a, b + 1)); q.Push((a, b - 1)); } for (int i = 0; i < seen.Length; i++) if (seen[i]) Pixel(i & 255, i >> 8, !was); }
    /// <summary>Puts an 8x8 picture into a character cell.</summary>
    public void Cell(int col, int row, ReadOnlySpan<byte> art) { if (col is < 0 or > 31 || row is < 0 or > 23) return; for (int y = 0; y < 8; y++) _s.Data[ScreenImage.Offset(col * 8, row * 8 + y)] = art[y]; if (!KeepColours) Colour(col, row); }
    /// <summary>Writes text from a character set of 96 characters.</summary>
    public void Text(int col, int row, string text, ReadOnlySpan<byte> font) { foreach (char c in text) { int g = c == '£' ? 64 : c == '©' ? 95 : c - 32; if (g is < 0 or > 95) g = 31; Cell(col, row, font.Slice(g * 8, 8)); if (++col > 31) { col = 0; row++; } } }
    public void Clear() { Array.Clear(_s.Data, 0, 6144); for (int i = 6144; i < 6912; i++) _s.Data[i] = Attribute; }
}

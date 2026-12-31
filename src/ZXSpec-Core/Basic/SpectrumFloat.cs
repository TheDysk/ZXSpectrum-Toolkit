using System.Globalization;
namespace ZXSpec.Core.Basic;

/// <summary>The ROM's 5-byte number format: small integers, or exponent plus 32-bit mantissa.</summary>
public static class SpectrumFloat
{
    public static byte[] Encode(double v)
    {
        if (v == Math.Floor(v) && Math.Abs(v) <= 65535) { int i = (int)Math.Abs(v); if (v < 0) i = 65536 - i; return new byte[] { 0, (byte)(v < 0 ? 0xFF : 0), (byte)i, (byte)(i >> 8), 0 }; }
        double a = Math.Abs(v); int e = 0; while (a >= 1) { a /= 2; e++; } while (a < .5) { a *= 2; e--; } double m = Math.Floor(a * 4294967296.0 + .5); if (m >= 4294967296.0) { m /= 2; e++; } e += 128; if (e > 255) throw new OverflowException("Number too big"); if (e < 1) return new byte[5]; uint u = (uint)m; return new[] { (byte)e, (byte)(u >> 24 & 0x7F | (v < 0 ? 0x80u : 0)), (byte)(u >> 16), (byte)(u >> 8), (byte)u };
    }
    public static double Decode(ReadOnlySpan<byte> b) { if (b[0] == 0) { int i = b[2] | b[3] << 8; return b[1] == 0xFF ? i - 65536 : i; } uint m = (uint)((b[1] | 0x80) << 24 | b[2] << 16 | b[3] << 8 | b[4]); double v = m / 4294967296.0 * Math.Pow(2, b[0] - 128); return (b[1] & 0x80) != 0 ? -v : v; }
    /// <summary>Parses a decimal, E-notation or BIN literal.</summary>
    public static bool TryParse(string s, out double v) => double.TryParse(s.Replace(" ", ""), NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out v);
}

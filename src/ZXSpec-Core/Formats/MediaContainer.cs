using System.Buffers.Binary;
using System.Text;
namespace ZXSpec.Core.Formats;

public enum MediaFileType { Program = 0, NumberArray = 1, CharArray = 2, Bytes = 3, Headerless = 100, Other = 101 }

/// <summary>A logical Spectrum file, independent of the tape or disk format it came from.</summary>
public sealed class MediaFile
{
    public MediaFileType Type { get; set; } = MediaFileType.Bytes;
    public string Name { get; set; } = "";
    public byte[] Data { get; set; } = Array.Empty<byte>();
    /// <summary>Load address for Bytes; variable name byte for arrays.</summary>
    public int Start { get; set; } = 0x8000;
    /// <summary>Auto-run line for programs, or -1.</summary>
    public int AutoStart { get; set; } = -1;
    /// <summary>Length of the BASIC text without variables.</summary>
    public int ProgramLength { get; set; }
    /// <summary>Tape flag byte (255 for data blocks).</summary>
    public byte Flag { get; set; } = 0xFF;
    public bool ChecksumOk { get; set; } = true;
    public string TypeName => Type switch { MediaFileType.Program => "Program", MediaFileType.NumberArray => "Number array", MediaFileType.CharArray => "Character array", MediaFileType.Bytes => IsScreen ? "SCREEN$" : "Bytes", MediaFileType.Headerless => "Headerless", _ => "Data" };
    public bool IsScreen => Type == MediaFileType.Bytes && Data.Length == 6912;
    public string Details => Type switch
    {
        MediaFileType.Program => AutoStart >= 0 ? $"LINE {AutoStart}" : "no auto-run",
        MediaFileType.Bytes => $"CODE {Start},{Data.Length}",
        MediaFileType.NumberArray => $"DATA {(char)((Start & 31) + 96)}()",
        MediaFileType.CharArray => $"DATA {(char)((Start & 31) + 96)}$()",
        MediaFileType.Headerless => $"flag {Flag}",
        _ => ""
    };
    public MediaFile Clone() => new() { Type = Type, Name = Name, Data = (byte[])Data.Clone(), Start = Start, AutoStart = AutoStart, ProgramLength = ProgramLength, Flag = Flag, ChecksumOk = ChecksumOk };

    public static MediaFile Code(string name, int start, byte[] data) => new() { Name = name, Start = start, Data = data };
    public static MediaFile Basic(string name, byte[] program, int autoStart = -1, int programLength = -1) => new() { Type = MediaFileType.Program, Name = name, Data = program, AutoStart = autoStart, ProgramLength = programLength < 0 ? program.Length : programLength, Start = 0 };

    /// <summary>Builds the 17-byte ROM header for this file.</summary>
    public byte[] ToHeader()
    {
        var h = new byte[17]; h[0] = (byte)(Type >= MediaFileType.Headerless ? MediaFileType.Bytes : Type); ZxText.PadName(Name, 10).CopyTo(h, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(11), (ushort)Data.Length);
        int p1 = Type == MediaFileType.Program ? (AutoStart >= 0 ? AutoStart : 0x8000) : Type is MediaFileType.NumberArray or MediaFileType.CharArray ? (Start & 0xFF) << 8 : Start;
        int p2 = Type == MediaFileType.Program ? ProgramLength : 0x8000;
        BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(13), (ushort)p1); BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(15), (ushort)p2);
        return h;
    }
    public static MediaFile FromHeader(ReadOnlySpan<byte> h, byte[] data)
    {
        int p1 = h[13] | h[14] << 8, p2 = h[15] | h[16] << 8; var t = h[0] <= 3 ? (MediaFileType)h[0] : MediaFileType.Other;
        return new MediaFile
        {
            Type = t, Name = ZxText.GetName(h.Slice(1, 10)), Data = data,
            Start = t == MediaFileType.Program ? 0 : t is MediaFileType.NumberArray or MediaFileType.CharArray ? h[14] : p1,
            AutoStart = t == MediaFileType.Program && p1 < 10000 ? p1 : -1, ProgramLength = t == MediaFileType.Program ? Math.Min(p2, data.Length) : 0
        };
    }
}

/// <summary>Ordered collection of files. Common currency between tape and disk formats.</summary>
public sealed class MediaContainer
{
    public string Format { get; set; } = "";
    public string Label { get; set; } = "";
    public List<MediaFile> Files { get; } = new();
    public MediaContainer() { }
    public MediaContainer(string format, IEnumerable<MediaFile> files) { Format = format; Files.AddRange(files); }
}

public static class ZxText
{
    public static byte[] PadName(string s, int n) { var b = new byte[n]; for (int i = 0; i < n; i++) b[i] = i < s.Length ? s[i] is >= ' ' and < (char)127 ? (byte)s[i] : s[i] == '£' ? (byte)96 : s[i] == '©' ? (byte)127 : (byte)'_' : (byte)' '; return b; }
    public static string GetName(ReadOnlySpan<byte> b) { var s = new StringBuilder(); foreach (var c in b) s.Append(c is >= 32 and < 127 ? (char)c : c == 127 ? '©' : '?'); return s.ToString().TrimEnd(); }
}

/// <summary>Raised when a file does not match its format.</summary>
public sealed class MediaFormatException : Exception { public MediaFormatException(string m) : base(m) { } }

/// <summary>Little-endian reader that reports truncation as a format error.</summary>
public ref struct ByteReader
{
    readonly ReadOnlySpan<byte> _d; public int Pos;
    public ByteReader(ReadOnlySpan<byte> d, int pos = 0) { _d = d; Pos = pos; }
    public readonly int Length => _d.Length;
    public readonly bool End => Pos >= _d.Length;
    readonly void Need(int n) { if (n < 0 || Pos + n > _d.Length) throw new MediaFormatException($"File is truncated at offset {Pos}."); }
    public int U8() { Need(1); return _d[Pos++]; }
    public int U16() { Need(2); int v = _d[Pos] | _d[Pos + 1] << 8; Pos += 2; return v; }
    public int U24() { int l = U16(); return l | U8() << 16; }
    public int I32() { Need(4); int v = BinaryPrimitives.ReadInt32LittleEndian(_d[Pos..]); Pos += 4; return v; }
    public byte[] Bytes(int n) { Need(n); var r = _d.Slice(Pos, n).ToArray(); Pos += n; return r; }
    public string Ascii(int n) => Encoding.Latin1.GetString(Bytes(n));
}
public static class ByteWriterExtensions
{
    public static void U16(this List<byte> l, int v) { l.Add((byte)v); l.Add((byte)(v >> 8)); }
    public static void U24(this List<byte> l, int v) { l.U16(v); l.Add((byte)(v >> 16)); }
    public static void I32(this List<byte> l, int v) { l.U16(v); l.U16(v >> 16); }
    public static void Ascii(this List<byte> l, string s) => l.AddRange(Encoding.Latin1.GetBytes(s));
}

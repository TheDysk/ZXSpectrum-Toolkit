using System.IO.Compression;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Formats;

/// <summary>.SNA snapshots: 48K (49,179 bytes) and 128K (131,103 / 147,487 bytes).</summary>
public static class SnaFormat
{
    public static SpectrumMachineState Parse(byte[] d)
    {
        if (d.Length is not (49179 or 131103 or 147487)) throw new MediaFormatException($"Not an SNA snapshot (size {d.Length}).");
        bool is128 = d.Length > 49179; var m = new SpectrumMachineState(is128 ? SpectrumModel.Spectrum128K : SpectrumModel.Spectrum48K); var r = m.Regs; var b = new ByteReader(d);
        r.I = (byte)b.U8(); r.HLx = (ushort)b.U16(); r.DEx = (ushort)b.U16(); r.BCx = (ushort)b.U16(); r.AFx = (ushort)b.U16();
        r.HL = (ushort)b.U16(); r.DE = (ushort)b.U16(); r.BC = (ushort)b.U16(); r.IY = (ushort)b.U16(); r.IX = (ushort)b.U16();
        r.IFF2 = r.IFF1 = (b.U8() & 4) != 0; r.R = (byte)b.U8(); r.AF = (ushort)b.U16(); r.SP = (ushort)b.U16(); r.IM = (byte)(b.U8() % 3); m.Border = (byte)(b.U8() & 7);
        b.Bytes(0x4000).CopyTo(m.Banks[5], 0); b.Bytes(0x4000).CopyTo(m.Banks[2], 0); var top = b.Bytes(0x4000);
        if (!is128) { top.CopyTo(m.Banks[0], 0); r.PC = (ushort)m.ReadWord(r.SP); r.SP += 2; return m; }
        r.PC = (ushort)b.U16(); m.Port7FFD = (byte)b.U8(); b.U8(); int cur = m.Port7FFD & 7; top.CopyTo(m.Banks[cur], 0);
        for (int i = 0; i < 8; i++) if (i != 2 && i != 5 && i != cur && !b.End) b.Bytes(0x4000).CopyTo(m.Banks[i], 0);
        return m;
    }
    public static byte[] Write(SpectrumMachineState s)
    {
        bool is128 = s.Profile.HasPort7FFD; if (!is128) s = s.Clone(); var r = s.Regs; int sp = r.SP;
        // A 48K SNA has nowhere to store PC, so it is pushed on the stack as the format requires.
        if (!is128) { sp = (sp - 2) & 0xFFFF; if (sp < 0x4000) throw new MediaFormatException("SP must point to RAM to save a 48K SNA."); s.WriteWord(sp, r.PC); }
        var o = new List<byte>(147487) { r.I }; foreach (var v in new[] { r.HLx, r.DEx, r.BCx, r.AFx, r.HL, r.DE, r.BC, r.IY, r.IX }) o.U16(v);
        o.Add((byte)(r.IFF2 ? 4 : 0)); o.Add(r.R); o.U16(r.AF); o.U16(sp); o.Add(r.IM); o.Add(s.Border);
        int cur = is128 ? s.Port7FFD & 7 : 0; o.AddRange(s.Banks[5]); o.AddRange(s.Banks[2]); o.AddRange(s.Banks[cur]);
        if (is128) { o.U16(r.PC); o.Add(s.Port7FFD); o.Add(0); for (int i = 0; i < 8; i++) if (i != 2 && i != 5 && i != cur) o.AddRange(s.Banks[i]); }
        return o.ToArray();
    }
}

/// <summary>.Z80 snapshots, versions 1, 2 and 3.</summary>
public static class Z80Format
{
    public static byte[] Compress(ReadOnlySpan<byte> d)
    {
        var o = new List<byte>();
        for (int i = 0; i < d.Length;)
        {
            byte b = d[i]; int n = 1; while (n < 255 && i + n < d.Length && d[i + n] == b) n++;
            if (n >= 5 || b == 0xED && n >= 2) { o.Add(0xED); o.Add(0xED); o.Add((byte)n); o.Add(b); i += n; }
            else if (b == 0xED) { o.Add(b); i++; if (i < d.Length) o.Add(d[i++]); } // the byte after a lone ED is never the start of a run
            else { for (int k = 0; k < n; k++) o.Add(b); i += n; }
        }
        return o.ToArray();
    }
    public static byte[] Decompress(ReadOnlySpan<byte> d, int size)
    {
        var o = new byte[size]; int p = 0;
        for (int i = 0; i < d.Length && p < size;)
            if (i + 3 < d.Length && d[i] == 0xED && d[i + 1] == 0xED) { int n = d[i + 2]; byte v = d[i + 3]; while (n-- > 0 && p < size) o[p++] = v; i += 4; }
            else o[p++] = d[i++];
        if (p < size) throw new MediaFormatException("Z80 snapshot: compressed page is too short."); return o;
    }

    public static SpectrumMachineState Parse(byte[] d) => Parse(d, out _);
    public static SpectrumMachineState Parse(byte[] d, out int version)
    {
        if (d.Length < 30) throw new MediaFormatException("Not a Z80 snapshot."); var b = new ByteReader(d); var r = new Z80Registers();
        r.A = (byte)b.U8(); r.F = (byte)b.U8(); r.BC = (ushort)b.U16(); r.HL = (ushort)b.U16(); r.PC = (ushort)b.U16(); r.SP = (ushort)b.U16(); r.I = (byte)b.U8(); r.R = (byte)(b.U8() & 0x7F);
        int f = b.U8(); if (f == 255) f = 1; r.R |= (byte)((f & 1) << 7); byte border = (byte)(f >> 1 & 7);
        r.DE = (ushort)b.U16(); r.BCx = (ushort)b.U16(); r.DEx = (ushort)b.U16(); r.HLx = (ushort)b.U16(); r.A_ = (byte)b.U8(); r.F_ = (byte)b.U8(); r.IY = (ushort)b.U16(); r.IX = (ushort)b.U16();
        r.IFF1 = b.U8() != 0; r.IFF2 = b.U8() != 0; r.IM = (byte)((b.U8() & 3) % 3);
        SpectrumMachineState m;
        if (r.PC != 0)
        {
            version = 1; m = new(SpectrumModel.Spectrum48K) { Regs = r, Border = border }; var rest = d.AsSpan(30);
            var ram = (f & 32) != 0 ? Decompress(rest.Length >= 4 && rest[^4] == 0 && rest[^3] == 0xED && rest[^2] == 0xED && rest[^1] == 0 ? rest[..^4] : rest, 0xC000) : b.Bytes(0xC000);
            m.WriteRange(0x4000, ram); return m;
        }
        int hl = b.U16(), hs = b.Pos; version = hl == 23 ? 2 : 3; r.PC = (ushort)b.U16(); int hw = b.U8(), p7 = b.U8(); b.U8(); int mod = b.U8() >> 7;
        var model = version == 2
            ? hw switch { 0 or 1 => SpectrumModel.Spectrum48K, 3 or 4 => SpectrumModel.Spectrum128K, 7 or 8 => SpectrumModel.Plus3, 12 => SpectrumModel.Plus2, 13 => SpectrumModel.Plus2A, 9 => SpectrumModel.Spectrum128K, _ => throw new MediaFormatException($"Unsupported Z80 hardware type {hw}.") }
            : hw switch { 0 or 1 or 3 => SpectrumModel.Spectrum48K, 4 or 5 or 6 or 9 => SpectrumModel.Spectrum128K, 7 or 8 => SpectrumModel.Plus3, 12 => SpectrumModel.Plus2, 13 => SpectrumModel.Plus2A, _ => throw new MediaFormatException($"Unsupported Z80 hardware type {hw}.") };
        if (mod == 1) model = model switch { SpectrumModel.Spectrum48K => SpectrumModel.Spectrum16K, SpectrumModel.Spectrum128K => SpectrumModel.Plus2, SpectrumModel.Plus3 => SpectrumModel.Plus2A, var x => x };
        m = new(model) { Regs = r, Border = border }; m.AySelected = (byte)b.U8(); b.Bytes(16).CopyTo(m.AyRegisters, 0);
        if (m.Profile.HasPort7FFD) m.Port7FFD = (byte)p7;
        if (hl >= 55 && m.Profile.HasPort1FFD) m.Port1FFD = d[hs + 54];
        b.Pos = hs + hl; bool banked = m.Profile.HasPort7FFD;
        while (!b.End)
        {
            int len = b.U16(), page = b.U8(); var data = len == 0xFFFF ? b.Bytes(0x4000) : Decompress(b.Bytes(len), 0x4000);
            int bank = banked ? page - 3 : page switch { 4 => 2, 5 => 0, 8 => 5, _ => -1 }; if (bank is >= 0 and < 8) data.CopyTo(m.Banks[bank], 0);
        }
        return m;
    }

    /// <summary>Writes a snapshot. Version 1 only supports 48K machines.</summary>
    public static byte[] Write(SpectrumMachineState s, int version = 3, bool compress = true)
    {
        var r = s.Regs; bool banked = s.Profile.HasPort7FFD; if (version == 1 && (banked || r.PC == 0)) throw new MediaFormatException("Z80 version 1 can only hold a 48K snapshot.");
        var o = new List<byte>(); o.Add(r.A); o.Add(r.F); o.U16(r.BC); o.U16(r.HL); o.U16(version == 1 ? r.PC : 0); o.U16(r.SP); o.Add(r.I); o.Add((byte)(r.R & 0x7F));
        o.Add((byte)(r.R >> 7 | s.Border << 1 | (version == 1 && compress ? 32 : 0))); o.U16(r.DE); o.U16(r.BCx); o.U16(r.DEx); o.U16(r.HLx); o.Add(r.A_); o.Add(r.F_); o.U16(r.IY); o.U16(r.IX);
        o.Add((byte)(r.IFF1 ? 1 : 0)); o.Add((byte)(r.IFF2 ? 1 : 0)); o.Add(r.IM);
        if (version == 1) { if (compress) { o.AddRange(Compress(s.Get48KRam())); o.AddRange(new byte[] { 0, 0xED, 0xED, 0 }); } else o.AddRange(s.Get48KRam()); return o.ToArray(); }
        int hl = version == 2 ? 23 : 55; o.U16(hl); int hs = o.Count; o.U16(r.PC); var mdl = s.Profile.Model;
        int hw = mdl switch { SpectrumModel.Spectrum16K or SpectrumModel.Spectrum48K => 0, SpectrumModel.Spectrum128K => version == 2 ? 3 : 4, SpectrumModel.Plus2 => 12, SpectrumModel.Plus2A or SpectrumModel.Plus2B => 13, _ => 7 };
        o.Add((byte)hw); o.Add(s.Port7FFD); o.Add(0); o.Add((byte)(mdl == SpectrumModel.Spectrum16K ? 0x83 : 3)); o.Add(s.AySelected); o.AddRange(s.AyRegisters);
        while (o.Count < hs + hl) o.Add(0); if (hl == 55) o[hs + 54] = s.Port1FFD;
        void Page(int bank, int page) { var c = compress ? Compress(s.Banks[bank]) : s.Banks[bank]; if (!compress || c.Length >= 0x4000) { o.U16(0xFFFF); c = s.Banks[bank]; } else o.U16(c.Length); o.Add((byte)page); o.AddRange(c); }
        if (banked) for (int i = 0; i < 8; i++) Page(i, i + 3); else { Page(5, 8); if (mdl != SpectrumModel.Spectrum16K) { Page(2, 4); Page(0, 5); } }
        return o.ToArray();
    }
}

/// <summary>.SZX (zx-state) snapshots with zlib-compressed RAM pages.</summary>
public static class SzxFormat
{
    static readonly SpectrumModel[] Ids = { SpectrumModel.Spectrum16K, SpectrumModel.Spectrum48K, SpectrumModel.Spectrum128K, SpectrumModel.Plus2, SpectrumModel.Plus2A, SpectrumModel.Plus3, SpectrumModel.Plus3, SpectrumModel.Spectrum128K };
    public static byte[] Inflate(byte[] d) { using var i = new ZLibStream(new MemoryStream(d), CompressionMode.Decompress); using var o = new MemoryStream(); try { i.CopyTo(o); } catch (InvalidDataException e) { throw new MediaFormatException("Damaged zlib data: " + e.Message); } return o.ToArray(); }
    public static byte[] Deflate(byte[] d) { using var o = new MemoryStream(); using (var z = new ZLibStream(o, CompressionLevel.SmallestSize, true)) z.Write(d); return o.ToArray(); }
    public static SpectrumMachineState Parse(byte[] d)
    {
        var b = new ByteReader(d); if (d.Length < 8 || b.Ascii(4) != "ZXST") throw new MediaFormatException("Not an SZX snapshot."); b.U16(); int id = b.U8(); b.U8();
        if (id >= Ids.Length) throw new MediaFormatException($"Unsupported SZX machine id {id}."); var m = new SpectrumMachineState(Ids[id]); var r = m.Regs;
        while (!b.End)
        {
            string tag = b.Ascii(4); int len = b.I32(); var x = new ByteReader(b.Bytes(len));
            switch (tag)
            {
                case "Z80R":
                    r.AF = (ushort)x.U16(); r.BC = (ushort)x.U16(); r.DE = (ushort)x.U16(); r.HL = (ushort)x.U16(); r.AFx = (ushort)x.U16(); r.BCx = (ushort)x.U16(); r.DEx = (ushort)x.U16(); r.HLx = (ushort)x.U16();
                    r.IX = (ushort)x.U16(); r.IY = (ushort)x.U16(); r.SP = (ushort)x.U16(); r.PC = (ushort)x.U16(); r.I = (byte)x.U8(); r.R = (byte)x.U8(); r.IFF1 = x.U8() != 0; r.IFF2 = x.U8() != 0; r.IM = (byte)(x.U8() % 3); m.TStates = x.I32(); x.U8(); int fl = x.U8(); r.Halted = (fl & 2) != 0; if (len >= 37) r.WZ = (ushort)x.U16(); break;
                case "SPCR": m.Border = (byte)(x.U8() & 7); { byte a = (byte)x.U8(), c = (byte)x.U8(); if (m.Profile.HasPort7FFD) m.Port7FFD = a; if (m.Profile.HasPort1FFD) m.Port1FFD = c; } break;
                case "AY\0\0": x.U8(); m.AySelected = (byte)x.U8(); x.Bytes(16).CopyTo(m.AyRegisters, 0); break;
                case "RAMP": { int f = x.U16(), pg = x.U8(); var data = x.Bytes(len - 3); if ((f & 1) != 0) data = Inflate(data); if (pg < 8 && data.Length == 0x4000) data.CopyTo(m.Banks[pg], 0); break; }
                case "PLTT": { int f = x.U8(); x.U8(); var pal = x.Bytes(64); if ((f & 1) != 0) m.UlaPlusPalette = pal; break; }
            }
        }
        return m;
    }
    public static byte[] Write(SpectrumMachineState s, bool compress = true)
    {
        var o = new List<byte>(); o.Ascii("ZXST"); o.Add(1); o.Add(4);
        o.Add((byte)(s.Profile.Model switch { SpectrumModel.Spectrum16K => 0, SpectrumModel.Spectrum48K => 1, SpectrumModel.Spectrum128K => 2, SpectrumModel.Plus2 => 3, SpectrumModel.Plus3 => 5, _ => 4 })); o.Add(0);
        void Block(string tag, List<byte> c) { o.Ascii(tag); o.I32(c.Count); o.AddRange(c); }
        var n = new List<byte>(); n.Ascii("ZXSpec Suite".PadRight(32, '\0')); n.U16(1); n.U16(0); Block("CRTR", n);
        var r = s.Regs; var z = new List<byte>(); foreach (var v in new[] { r.AF, r.BC, r.DE, r.HL, r.AFx, r.BCx, r.DEx, r.HLx, r.IX, r.IY, r.SP, r.PC }) z.U16(v);
        z.Add(r.I); z.Add(r.R); z.Add((byte)(r.IFF1 ? 1 : 0)); z.Add((byte)(r.IFF2 ? 1 : 0)); z.Add(r.IM); z.I32(s.TStates); z.Add(0); z.Add((byte)(r.Halted ? 2 : 0)); z.U16(r.WZ); Block("Z80R", z);
        Block("SPCR", new List<byte> { s.Border, s.Port7FFD, s.Port1FFD, s.Border, 0, 0, 0, 0 });
        if (s.Profile.HasAy) { var a = new List<byte> { 0, s.AySelected }; a.AddRange(s.AyRegisters); Block("AY\0\0", a); }
        foreach (int bank in s.Profile.RamKb == 16 ? new[] { 5 } : s.Profile.RamKb == 48 ? new[] { 0, 2, 5 } : Enumerable.Range(0, 8))
        { var p = new List<byte>(); p.U16(compress ? 1 : 0); p.Add((byte)bank); p.AddRange(compress ? Deflate(s.Banks[bank]) : s.Banks[bank]); Block("RAMP", p); }
        if (s.UlaPlusPalette is { Length: 64 } pal) { var p = new List<byte> { 1, 0 }; p.AddRange(pal); Block("PLTT", p); }
        return o.ToArray();
    }
}

/// <summary>.RZX input recordings: embedded snapshot plus the port reads for each frame.</summary>
public sealed class RzxFile
{
    public sealed record Frame(int FetchCount, byte[] Inputs);
    public string Creator { get; set; } = "";
    public string SnapshotExtension { get; set; } = "";
    public byte[]? Snapshot { get; set; }
    public int StartTStates { get; set; }
    public List<Frame> Frames { get; } = new();
    public static RzxFile Parse(byte[] d)
    {
        var b = new ByteReader(d); if (d.Length < 10 || b.Ascii(4) != "RZX!") throw new MediaFormatException("Not an RZX file."); b.U16(); b.I32(); var z = new RzxFile();
        while (!b.End)
        {
            int id = b.U8(), len = b.I32(); var x = new ByteReader(b.Bytes(len - 5));
            if (id == 0x10) z.Creator = x.Ascii(Math.Min(20, len - 5)).TrimEnd('\0', ' ');
            else if (id == 0x30 && z.Snapshot == null)
            { int f = x.I32(); z.SnapshotExtension = x.Ascii(4).TrimEnd('\0', ' ').ToLowerInvariant(); int ul = x.I32(); if ((f & 1) != 0) continue; var data = x.Bytes(len - 17); z.Snapshot = (f & 2) != 0 ? SzxFormat.Inflate(data) : data; if (z.Snapshot.Length != ul && (f & 2) != 0) throw new MediaFormatException("RZX snapshot has the wrong length."); }
            else if (id == 0x80)
            {
                int n = x.I32(); x.U8(); int ts = x.I32(); if (z.Frames.Count == 0) z.StartTStates = ts; int f = x.I32(); if ((f & 1) != 0) throw new MediaFormatException("Protected RZX recordings are not supported."); var data = x.Bytes(len - 18); if ((f & 2) != 0) data = SzxFormat.Inflate(data);
                var y = new ByteReader(data); byte[] last = Array.Empty<byte>();
                for (int i = 0; i < n; i++) { int fc = y.U16(), ic = y.U16(); if (ic != 65535) last = y.Bytes(ic); z.Frames.Add(new Frame(fc, last)); }
            }
        }
        return z;
    }
    public byte[] ToBytes()
    {
        var o = new List<byte>(); o.Ascii("RZX!"); o.Add(0); o.Add(13); o.I32(0); o.Add(0x10); o.I32(29); o.Ascii((Creator.Length > 20 ? Creator[..20] : Creator).PadRight(20, '\0')); o.U16(1); o.U16(0);
        if (Snapshot != null) { var c = SzxFormat.Deflate(Snapshot); o.Add(0x30); o.I32(17 + c.Length); o.I32(2); o.Ascii(SnapshotExtension.PadRight(4, '\0')); o.I32(Snapshot.Length); o.AddRange(c); }
        var f = new List<byte>(); byte[]? prev = null; foreach (var x in Frames) { f.U16(x.FetchCount); if (prev != null && prev.AsSpan().SequenceEqual(x.Inputs)) f.U16(65535); else { f.U16(x.Inputs.Length); f.AddRange(x.Inputs); } prev = x.Inputs; }
        var fc = SzxFormat.Deflate(f.ToArray()); o.Add(0x80); o.I32(18 + fc.Length); o.I32(Frames.Count); o.Add(0); o.I32(StartTStates); o.I32(2); o.AddRange(fc); return o.ToArray();
    }
    public SpectrumMachineState? LoadSnapshot() => Snapshot == null ? null : MediaIO.ParseSnapshot(Snapshot, SnapshotExtension);
}

namespace ZXSpec.Core.Formats;

/// <summary>One raw tape block: flag, payload and stored checksum.</summary>
public sealed class TapBlock
{
    public byte Flag { get; set; }
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public byte Checksum { get; set; }
    public byte ComputedChecksum { get { byte x = Flag; foreach (var b in Data) x ^= b; return x; } }
    public bool ChecksumOk => Checksum == ComputedChecksum;
    public bool IsHeader => Flag == 0 && Data.Length == 17;
    public void RepairChecksum() => Checksum = ComputedChecksum;
    public TapBlock() { }
    public TapBlock(byte flag, byte[] data) { Flag = flag; Data = data; RepairChecksum(); }
    public static TapBlock FromRaw(byte[] raw) => raw.Length == 0 ? new TapBlock() : new TapBlock { Flag = raw[0], Data = raw.Length > 2 ? raw[1..^1] : Array.Empty<byte>(), Checksum = raw.Length > 1 ? raw[^1] : raw[0] };
    public byte[] ToRaw() { var r = new byte[Data.Length + 2]; r[0] = Flag; Data.CopyTo(r, 1); r[^1] = Checksum; return r; }
}

/// <summary>.TAP tape image.</summary>
public sealed class TapImage
{
    public List<TapBlock> Blocks { get; } = new();
    public static TapImage Parse(byte[] d)
    {
        var t = new TapImage(); var r = new ByteReader(d);
        while (!r.End) { int n = r.U16(); if (n == 0) continue; t.Blocks.Add(TapBlock.FromRaw(r.Bytes(n))); }
        return t;
    }
    public byte[] ToBytes() { var o = new List<byte>(); foreach (var b in Blocks) { o.U16(b.Data.Length + 2); o.AddRange(b.ToRaw()); } return o.ToArray(); }

    /// <summary>Pairs headers with their data blocks.</summary>
    public MediaContainer ToContainer() => new("TAP", PairBlocks(Blocks));
    public static IEnumerable<MediaFile> PairBlocks(IReadOnlyList<TapBlock> bl)
    {
        for (int i = 0; i < bl.Count; i++)
        {
            var b = bl[i];
            if (b.IsHeader && i + 1 < bl.Count && bl[i + 1].Flag == 0xFF)
            {
                var f = MediaFile.FromHeader(b.Data, bl[i + 1].Data); f.ChecksumOk = b.ChecksumOk && bl[i + 1].ChecksumOk; i++; yield return f;
            }
            else yield return new MediaFile { Type = MediaFileType.Headerless, Name = "", Data = b.Data, Flag = b.Flag, ChecksumOk = b.ChecksumOk, Start = 0 };
        }
    }
    public static TapImage FromContainer(MediaContainer c) { var t = new TapImage(); foreach (var f in c.Files) t.Blocks.AddRange(ToBlocks(f)); return t; }
    public static IEnumerable<TapBlock> ToBlocks(MediaFile f)
    {
        if (f.Type == MediaFileType.Headerless) { yield return new TapBlock(f.Flag, f.Data); yield break; }
        yield return new TapBlock(0, f.ToHeader()); yield return new TapBlock(0xFF, f.Data);
    }
}

/// <summary>One .TZX block. The body is kept verbatim so unknown or rarely used blocks survive a round trip.</summary>
public sealed class TzxBlock
{
    public byte Id { get; set; }
    public byte[] Body { get; set; } = Array.Empty<byte>();
    int W(int o) => Body[o] | Body[o + 1] << 8;
    int W3(int o) => W(o) | Body[o + 2] << 16;

    /// <summary>Raw data bytes including flag and checksum, for blocks that carry data.</summary>
    public byte[]? Data => Id switch { 0x10 => Body[4..], 0x11 => Body[18..], 0x14 => Body[10..], 0x15 => Body[8..], _ => null };
    public TapBlock? AsTapBlock() => Id is 0x10 or 0x11 && Data!.Length > 0 ? TapBlock.FromRaw(Data!) : null;
    public int PauseMs => Id switch { 0x10 => W(0), 0x11 => W(13), 0x14 => W(5), 0x15 => W(2), 0x20 => W(0), _ => 0 };
    /// <summary>Turbo timings: pilot, sync1, sync2, zero, one, pilot count, used bits.</summary>
    public (int Pilot, int Sync1, int Sync2, int Zero, int One, int PilotCount, int LastBits)? Timing => Id switch
    {
        0x10 => (2168, 667, 735, 855, 1710, Data!.Length > 0 && Data[0] < 128 ? 8063 : 3223, 8),
        0x11 => (W(0), W(2), W(4), W(6), W(8), W(10), Body[12]),
        _ => null
    };

    public string Name => Id switch
    {
        0x10 => "Standard speed data", 0x11 => "Turbo speed data", 0x12 => "Pure tone", 0x13 => "Pulse sequence", 0x14 => "Pure data", 0x15 => "Direct recording", 0x16 => "C64 ROM data", 0x17 => "C64 turbo data",
        0x18 => "CSW recording", 0x19 => "Generalized data", 0x20 => PauseMs == 0 ? "Stop the tape" : "Pause", 0x21 => "Group start", 0x22 => "Group end", 0x23 => "Jump to block", 0x24 => "Loop start", 0x25 => "Loop end",
        0x26 => "Call sequence", 0x27 => "Return from sequence", 0x28 => "Select block", 0x2A => "Stop tape if 48K", 0x2B => "Set signal level", 0x30 => "Text description", 0x31 => "Message", 0x32 => "Archive info",
        0x33 => "Hardware type", 0x35 => "Custom info", 0x5A => "Glue", _ => $"Unknown block ${Id:X2}"
    };
    public string Describe()
    {
        try
        {
            switch (Id)
            {
                case 0x10: case 0x11:
                    { var b = AsTapBlock(); if (b == null) return "empty"; var s = b.IsHeader ? "Header: " + MediaFile.FromHeader(b.Data, new byte[b.Data[11] | b.Data[12] << 8]) is var _ ? HeaderText(b) : "" : $"flag {b.Flag}, {b.Data.Length} bytes"; return s + (b.ChecksumOk ? "" : " [bad checksum]") + (Id == 0x11 ? "; " + Scheme() : ""); }
                case 0x12: return $"{W(2)} pulses of {W(0)} T";
                case 0x13: return string.Join(", ", Enumerable.Range(0, Math.Min(12, (int)Body[0])).Select(i => W(1 + i * 2))) + " T";
                case 0x14: return $"{Data!.Length} bytes, 0={W(0)} T, 1={W(2)} T";
                case 0x15: return $"{Data!.Length} bytes at {W(0)} T per sample";
                case 0x20: return $"{PauseMs} ms";
                case 0x21: case 0x30: return System.Text.Encoding.Latin1.GetString(Body, 1, Body[0]);
                case 0x24: return $"{W(0)} times";
                case 0x31: return System.Text.Encoding.Latin1.GetString(Body, 2, Body[1]);
                case 0x32: return string.Join("; ", ArchiveInfo().Select(x => $"{x.Label}: {x.Text}"));
                default: return $"{Body.Length} bytes";
            }
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException) { return "damaged block"; }
    }
    static string HeaderText(TapBlock b) { var f = MediaFile.FromHeader(b.Data, new byte[b.Data[11] | b.Data[12] << 8]); return $"{f.TypeName}: {f.Name} ({f.Details})"; }

    /// <summary>Audits turbo timings and names the family of loader they match.</summary>
    public string Scheme()
    {
        if (Timing is not { } t) return "";
        string baud = $"~{3500000.0 / (t.Zero + t.One):0} baud";
        if (Near(t.Pilot, 2168) && Near(t.Zero, 855) && Near(t.One, 1710)) return $"ROM-compatible timing, {baud}";
        if (Near(t.Pilot, 2168) && Near(t.Zero, 555) && Near(t.One, 1110)) return $"Speedlock-style bit timing, {baud}";
        if (Near(t.Zero * 2, t.One)) return $"custom turbo loader (1:2 bits, {baud})";
        return $"custom loader (bits {t.Zero}/{t.One} T, {baud})";
    }
    static bool Near(int a, int b) => Math.Abs(a - b) <= b / 12;

    static readonly string[] InfoIds = { "Title", "Publisher", "Author", "Year", "Language", "Type", "Price", "Protection", "Origin" };
    public List<(byte Id, string Label, string Text)> ArchiveInfo()
    {
        var l = new List<(byte, string, string)>(); if (Id != 0x32) return l;
        int n = Body[2], p = 3; for (int i = 0; i < n; i++) { byte id = Body[p]; int len = Body[p + 1]; l.Add((id, id < InfoIds.Length ? InfoIds[id] : "Comment", System.Text.Encoding.Latin1.GetString(Body, p + 2, len))); p += 2 + len; }
        return l;
    }

    // ---- factories ----
    public static TzxBlock Standard(TapBlock b, int pause = 1000) { var o = new List<byte>(); o.U16(pause); o.U16(b.Data.Length + 2); o.AddRange(b.ToRaw()); return new() { Id = 0x10, Body = o.ToArray() }; }
    public static TzxBlock Turbo(byte[] raw, int pilot, int s1, int s2, int zero, int one, int pilots, int pause = 1000, int lastBits = 8)
    { var o = new List<byte>(); foreach (var v in new[] { pilot, s1, s2, zero, one, pilots }) o.U16(v); o.Add((byte)lastBits); o.U16(pause); o.U24(raw.Length); o.AddRange(raw); return new() { Id = 0x11, Body = o.ToArray() }; }
    public static TzxBlock Tone(int pulse, int count) { var o = new List<byte>(); o.U16(pulse); o.U16(count); return new() { Id = 0x12, Body = o.ToArray() }; }
    public static TzxBlock Pulses(params int[] p) { var o = new List<byte> { (byte)p.Length }; foreach (var v in p) o.U16(v); return new() { Id = 0x13, Body = o.ToArray() }; }
    public static TzxBlock PureData(byte[] raw, int zero, int one, int pause = 0, int lastBits = 8) { var o = new List<byte>(); o.U16(zero); o.U16(one); o.Add((byte)lastBits); o.U16(pause); o.U24(raw.Length); o.AddRange(raw); return new() { Id = 0x14, Body = o.ToArray() }; }
    public static TzxBlock DirectRecording(byte[] bits, int tPerSample, int pause = 0, int lastBits = 8) { var o = new List<byte>(); o.U16(tPerSample); o.U16(pause); o.Add((byte)lastBits); o.U24(bits.Length); o.AddRange(bits); return new() { Id = 0x15, Body = o.ToArray() }; }
    public static TzxBlock Pause(int ms) => new() { Id = 0x20, Body = new[] { (byte)ms, (byte)(ms >> 8) } };
    public static TzxBlock Text(string s) { var o = new List<byte> { (byte)Math.Min(255, s.Length) }; o.Ascii(s[..Math.Min(255, s.Length)]); return new() { Id = 0x30, Body = o.ToArray() }; }
    public static TzxBlock Archive(params (byte Id, string Text)[] items)
    { var o = new List<byte> { (byte)items.Length }; foreach (var (i, t) in items) { o.Add(i); o.Add((byte)t.Length); o.Ascii(t); } var b = new List<byte>(); b.U16(o.Count); b.AddRange(o); return new() { Id = 0x32, Body = b.ToArray() }; }
}

/// <summary>.TZX tape image (format revision 1.20).</summary>
public sealed class TzxImage
{
    public byte Major { get; set; } = 1; public byte Minor { get; set; } = 20;
    public List<TzxBlock> Blocks { get; } = new();
    public static TzxImage Parse(byte[] d)
    {
        var r = new ByteReader(d); if (d.Length < 10 || r.Ascii(7) != "ZXTape!" || r.U8() != 0x1A) throw new MediaFormatException("Not a TZX file.");
        var t = new TzxImage { Major = (byte)r.U8(), Minor = (byte)r.U8() };
        while (!r.End)
        {
            byte id = (byte)r.U8(); int s = r.Pos, len;
            int B(int o, ReadOnlySpan<byte> x) => s + o < x.Length ? x[s + o] : throw new MediaFormatException("TZX block is truncated.");
            int W(int o, ReadOnlySpan<byte> x) => B(o, x) | B(o + 1, x) << 8;
            len = id switch
            {
                0x10 => 4 + W(2, d), 0x11 => 18 + (W(15, d) | B(17, d) << 16), 0x12 => 4, 0x13 => 1 + 2 * B(0, d), 0x14 => 10 + (W(7, d) | B(9, d) << 16), 0x15 => 8 + (W(5, d) | B(7, d) << 16),
                0x20 or 0x23 or 0x24 => 2, 0x21 or 0x30 => 1 + B(0, d), 0x22 or 0x25 or 0x27 => 0, 0x26 => 2 + 2 * W(0, d), 0x28 or 0x32 => 2 + W(0, d), 0x31 => 2 + B(1, d), 0x33 => 1 + 3 * B(0, d),
                0x34 => 8, 0x35 => 20 + (W(16, d) | W(18, d) << 16), 0x40 => 4 + (W(1, d) | B(3, d) << 16), 0x5A => 9,
                _ => 4 + (W(0, d) | W(2, d) << 16)
            };
            t.Blocks.Add(new TzxBlock { Id = id, Body = r.Bytes(len) });
        }
        return t;
    }
    public byte[] ToBytes() { var o = new List<byte>(); o.Ascii("ZXTape!"); o.Add(0x1A); o.Add(Major); o.Add(Minor); foreach (var b in Blocks) { o.Add(b.Id); o.AddRange(b.Body); } return o.ToArray(); }
    public MediaContainer ToContainer()
    {
        var c = new MediaContainer("TZX", TapImage.PairBlocks(Blocks.Select(b => b.AsTapBlock()).Where(b => b != null).Select(b => b!).ToList()));
        c.Label = Blocks.Where(b => b.Id == 0x32).SelectMany(b => b.ArchiveInfo()).FirstOrDefault(x => x.Id == 0).Text ?? ""; return c;
    }
    public static TzxImage FromContainer(MediaContainer c)
    {
        var t = new TzxImage(); if (c.Label.Length > 0) t.Blocks.Add(TzxBlock.Archive((0, c.Label)));
        foreach (var b in TapImage.FromContainer(c).Blocks) t.Blocks.Add(TzxBlock.Standard(b)); return t;
    }
    public static TzxImage FromTap(TapImage tap) { var t = new TzxImage(); foreach (var b in tap.Blocks) t.Blocks.Add(TzxBlock.Standard(b)); return t; }

    /// <summary>Summary of loader schemes used on the tape.</summary>
    public IEnumerable<string> AuditLoaders() => Blocks.Select((b, i) => (b, i)).Where(x => x.b.Id is 0x11 or 0x12 or 0x13 or 0x14 or 0x15 or 0x19).Select(x => $"Block {x.i + 1}: {x.b.Name}, {(x.b.Id == 0x11 ? x.b.Scheme() : x.b.Describe())}");
}

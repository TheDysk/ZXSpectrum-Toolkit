using System.Text;
namespace ZXSpec.Core.Formats;

/// <summary>TR-DOS disk (.TRD, 640 KB) and its compact .SCL archive form.</summary>
public sealed class TrdImage
{
    public const int Size = 655360;
    public byte[] Raw { get; private set; } = new byte[Size];
    public string Label { get => ZxText.GetName(Raw.AsSpan(0x8F5, 8)); set => ZxText.PadName(value, 8).CopyTo(Raw, 0x8F5); }
    public int FileCount => Raw[0x8E4];
    public int FreeSectors => Raw[0x8E5] | Raw[0x8E6] << 8;

    public static TrdImage CreateBlank(string label = "ZXSPEC")
    {
        var t = new TrdImage(); t.Raw[0x8E1] = 0; t.Raw[0x8E2] = 1; t.Raw[0x8E3] = 0x16; t.Raw[0x8E5] = 2544 & 255; t.Raw[0x8E6] = 2544 >> 8; t.Raw[0x8E7] = 0x10; for (int i = 0x8EA; i < 0x8F3; i++) t.Raw[i] = 32; t.Label = label; return t;
    }
    public static TrdImage Parse(byte[] d)
    {
        if (d.Length < 0x900 || d.Length > Size || d[0x8E7] != 0x10) throw new MediaFormatException("Not a TR-DOS disk image."); var t = new TrdImage(); d.CopyTo(t.Raw, 0); return t;
    }
    public byte[] ToBytes() => (byte[])Raw.Clone();

    public MediaContainer ToContainer()
    {
        var c = new MediaContainer { Format = "TRD", Label = Label };
        for (int i = 0; i < 128; i++)
        {
            int e = i * 16; if (Raw[e] == 0) break; if (Raw[e] == 1) continue; int off = (Raw[e + 15] * 16 + Raw[e + 14]) * 256, n = Raw[e + 13] * 256; if (off + n > Size) continue;
            c.Files.Add(Decode(Raw.AsSpan(e, 14), Raw.AsSpan(off, n)));
        }
        return c;
    }
    static MediaFile Decode(ReadOnlySpan<byte> e, ReadOnlySpan<byte> sectors)
    {
        string name = ZxText.GetName(e[..8]); char ext = (char)e[8]; int p1 = e[9] | e[10] << 8, p2 = e[11] | e[12] << 8;
        if (ext == 'B')
        { int len = Math.Min(p1, sectors.Length), auto = -1; if (len + 3 < sectors.Length && sectors[len] == 0x80 && sectors[len + 1] == 0xAA) { auto = sectors[len + 2] | sectors[len + 3] << 8; if (auto > 9999) auto = -1; } return MediaFile.Basic(name, sectors[..len].ToArray(), auto, Math.Min(p2, len)); }
        int n = Math.Min(p2 == 0 ? sectors.Length : p2, sectors.Length); var d = sectors[..n].ToArray();
        if (ext == 'D') return new MediaFile { Type = MediaFileType.NumberArray, Name = name, Data = d, Start = 0x81 };
        return new MediaFile { Type = MediaFileType.Bytes, Name = ext == 'C' ? name : name.PadRight(8) + "." + ext, Data = d, Start = p1 };
    }
    static (byte[] Entry, byte[] Data) Encode(MediaFile f)
    {
        var e = new byte[14]; char ext = f.Type switch { MediaFileType.Program => 'B', MediaFileType.NumberArray or MediaFileType.CharArray => 'D', _ => 'C' }; string name = f.Name;
        if (ext == 'C' && name.Length == 10 && name[8] == '.') { ext = name[9]; name = name[..8]; }
        if (name.Length == 0) name = "nameless"; ZxText.PadName(name, 8).CopyTo(e, 0); e[8] = (byte)ext; var d = new List<byte>(f.Data); int p1 = ext == 'B' ? f.Data.Length : f.Start, p2 = ext == 'B' ? f.ProgramLength : f.Data.Length;
        if (ext == 'B') { d.Add(0x80); d.Add(0xAA); d.U16(f.AutoStart >= 0 ? f.AutoStart : 0x8000); }
        e[9] = (byte)p1; e[10] = (byte)(p1 >> 8); e[11] = (byte)p2; e[12] = (byte)(p2 >> 8); while (d.Count % 256 != 0) d.Add(0);
        if (d.Count > 255 * 256) throw new MediaFormatException($"'{f.Name}' is too long for TR-DOS."); e[13] = (byte)(d.Count / 256); return (e, d.ToArray());
    }
    public void Add(MediaFile f) { var (e, d) = Encode(f); AddRaw(e, d); }
    void AddRaw(byte[] e, byte[] d)
    {
        int n = FileCount + 0, slot = 0; while (slot < 128 && Raw[slot * 16] != 0) slot++; if (slot >= 128) throw new MediaFormatException("The TR-DOS catalogue is full (128 files)."); int secs = d.Length / 256; if (secs > FreeSectors) throw new MediaFormatException("The TR-DOS disk is full.");
        int fs = Raw[0x8E1], ft = Raw[0x8E2], pos = ft * 16 + fs; e.CopyTo(Raw, slot * 16); Raw[slot * 16 + 14] = (byte)fs; Raw[slot * 16 + 15] = (byte)ft; d.CopyTo(Raw, pos * 256); pos += secs;
        Raw[0x8E1] = (byte)(pos % 16); Raw[0x8E2] = (byte)(pos / 16); Raw[0x8E4] = (byte)(n + 1); int free = FreeSectors - secs; Raw[0x8E5] = (byte)free; Raw[0x8E6] = (byte)(free >> 8);
    }
    public static TrdImage FromContainer(MediaContainer c) { var t = CreateBlank(c.Label.Length > 0 ? c.Label : "ZXSPEC"); foreach (var f in c.Files) t.Add(f); return t; }

    // ---- SCL ----
    public static TrdImage ParseScl(byte[] d)
    {
        var r = new ByteReader(d); if (d.Length < 9 || r.Ascii(8) != "SINCLAIR") throw new MediaFormatException("Not an SCL archive."); int n = r.U8(); var es = new List<byte[]>(); for (int i = 0; i < n; i++) es.Add(r.Bytes(14));
        var t = CreateBlank(); foreach (var e in es) t.AddRaw(e, r.Bytes(e[13] * 256));
        if (d.Length - r.Pos >= 4) { uint sum = 0; for (int i = 0; i < r.Pos; i++) sum += d[i]; if (sum != (uint)r.I32()) throw new MediaFormatException("SCL checksum does not match."); }
        return t;
    }
    public byte[] ToScl()
    {
        var es = new List<int>(); for (int i = 0; i < 128 && Raw[i * 16] != 0; i++) if (Raw[i * 16] != 1) es.Add(i * 16); var o = new List<byte>(); o.Ascii("SINCLAIR"); o.Add((byte)es.Count); foreach (int e in es) o.AddRange(Raw[e..(e + 14)]);
        foreach (int e in es) { int off = (Raw[e + 15] * 16 + Raw[e + 14]) * 256; o.AddRange(Raw[off..(off + Raw[e + 13] * 256)]); }
        uint s = 0; foreach (var b in o) s += b; o.I32((int)s); return o.ToArray();
    }
}

public sealed class DskSector { public byte C, H, R, N, St1, St2; public byte[] Data = Array.Empty<byte>(); }
public sealed class DskTrack { public int Cylinder, Side; public byte SectorSize = 2, Gap = 0x4E, Filler = 0xE5; public List<DskSector> Sectors { get; } = new(); }

/// <summary>Standard and extended CPC/+3 .DSK images with the +3DOS (CP/M) file system.</summary>
public sealed class DskImage
{
    public int Cylinders { get; set; } = 40; public int Sides { get; set; } = 1; readonly Dictionary<(int, int), DskTrack> _t = new();
    public DskTrack? GetTrack(int c, int s) => _t.GetValueOrDefault((c, s));
    public void SetTrack(DskTrack t) { _t[(t.Cylinder, t.Side)] = t; Cylinders = Math.Max(Cylinders, t.Cylinder + 1); Sides = Math.Max(Sides, t.Side + 1); }

    public static DskImage Parse(byte[] d)
    {
        if (d.Length < 256) throw new MediaFormatException("Not a DSK image."); string sig = Compat.Latin1.GetString(d, 0, 34); bool ext = sig.StartsWith("EXTENDED"); if (!ext && !sig.StartsWith("MV - CPC")) throw new MediaFormatException("Not a DSK image.");
        var k = new DskImage { Cylinders = d[0x30], Sides = Math.Max(1, (int)d[0x31]) }; int std = d[0x32] | d[0x33] << 8, pos = 256;
        for (int i = 0; i < k.Cylinders * k.Sides; i++)
        {
            int size = ext ? d[0x34 + i] * 256 : std; if (size == 0) continue; if (pos + 256 > d.Length) break; if (Compat.Latin1.GetString(d, pos, 10) != "Track-Info") throw new MediaFormatException("DSK track header is missing.");
            var t = new DskTrack { Cylinder = d[pos + 0x10], Side = d[pos + 0x11], SectorSize = d[pos + 0x14], Gap = d[pos + 0x16], Filler = d[pos + 0x17] }; int n = d[pos + 0x15], p = pos + 256;
            for (int s = 0; s < n; s++)
            { int h = pos + 0x18 + s * 8; int len = ext ? d[h + 6] | d[h + 7] << 8 : 128 << (d[h + 3] & 7); if (len == 0) len = 128 << (d[h + 3] & 7); var data = new byte[len]; if (p < d.Length) Array.Copy(d, p, data, 0, Math.Min(len, d.Length - p)); p += len; t.Sectors.Add(new DskSector { C = d[h], H = d[h + 1], R = d[h + 2], N = d[h + 3], St1 = d[h + 4], St2 = d[h + 5], Data = data }); }
            k._t[(t.Cylinder, t.Side)] = t; pos += size;
        }
        return k;
    }
    public byte[] ToBytes()
    {
        var o = new List<byte>(); o.Ascii("EXTENDED CPC DSK File\r\nDisk-Info\r\n"); o.Ascii("ZXSpec Suite".PadRight(14, '\0')); o.Add((byte)Cylinders); o.Add((byte)Sides); o.U16(0); var body = new List<byte>();
        for (int c = 0; c < Cylinders; c++) for (int s = 0; s < Sides; s++)
            {
                if (!_t.TryGetValue((c, s), out var t)) { o.Add(0); continue; } int st = body.Count; body.Ascii("Track-Info\r\n\0\0\0\0"); body.Add((byte)c); body.Add((byte)s); body.U16(0); body.Add(t.SectorSize); body.Add((byte)t.Sectors.Count); body.Add(t.Gap); body.Add(t.Filler);
                foreach (var x in t.Sectors) { body.AddRange(new[] { x.C, x.H, x.R, x.N, x.St1, x.St2 }); body.U16(x.Data.Length); } while (body.Count - st < 256) body.Add(0); foreach (var x in t.Sectors) body.AddRange(x.Data); while ((body.Count - st) % 256 != 0) body.Add(0); o.Add((byte)((body.Count - st) / 256));
            }
        while (o.Count < 256) o.Add(0); o.AddRange(body); return o.ToArray();
    }

    // ---- +3DOS file system: 40 tracks, 9 x 512 byte sectors, one reserved track, 1K blocks, 64 directory entries ----
    public static DskImage CreatePlus3()
    {
        var k = new DskImage { Cylinders = 40, Sides = 1 };
        for (int c = 0; c < 40; c++) { var t = new DskTrack { Cylinder = c, Gap = 0x2A }; for (int s = 1; s <= 9; s++) { var d = new byte[512]; Compat.Fill(d, (byte)0xE5); t.Sectors.Add(new DskSector { C = (byte)c, R = (byte)s, N = 2, Data = d }); } k._t[(c, 0)] = t; }
        var spec = k._t[(0, 0)].Sectors[0].Data; Array.Clear(spec, 0, spec.Length); new byte[] { 0, 0, 40, 9, 2, 1, 3, 2, 0x2A, 0x52 }.CopyTo(spec, 0); return k;
    }
    (int Off, int Dir, int BlockSize, int Spt, int Sides, int Tracks, int SecBase) Geometry()
    {
        var t0 = GetTrack(0, 0) ?? throw new MediaFormatException("The disk has no track 0."); int lo = t0.Sectors.Count == 0 ? 1 : t0.Sectors.Min(s => s.R); var s1 = t0.Sectors.FirstOrDefault(s => s.R == lo)?.Data; int spt = t0.Sectors.Count;
        if (lo == 0x41) return (2, 2, 1024, 9, 1, Cylinders, 0x41); if (lo == 0xC1) return (0, 2, 1024, 9, 1, Cylinders, 0xC1);
        if (s1 != null && s1[0] <= 3 && s1[2] is >= 40 and <= 84 && s1[3] is >= 8 and <= 10 && s1[6] is >= 2 and <= 6) return (s1[5], s1[7], 128 << s1[6], s1[3], (s1[1] & 3) == 0 ? 1 : 2, s1[2], 1);
        return (1, 2, 1024, spt == 0 ? 9 : spt, 1, Cylinders, 1);
    }
    byte[]? Sector(int logical, (int Off, int Dir, int BlockSize, int Spt, int Sides, int Tracks, int SecBase) g)
    { int tr = logical / g.Spt + g.Off, cyl = tr / g.Sides, side = tr % g.Sides; return GetTrack(cyl, side)?.Sectors.FirstOrDefault(s => s.R == g.SecBase + logical % g.Spt)?.Data; }
    byte[] Block(int b, (int Off, int Dir, int BlockSize, int Spt, int Sides, int Tracks, int SecBase) g) { var o = new byte[g.BlockSize]; for (int i = 0; i < g.BlockSize / 512; i++) Sector(b * (g.BlockSize / 512) + i, g)?.AsSpan(0, 512).CopyTo(o.AsSpan(i * 512)); return o; }
    void PutBlock(int b, byte[] d, int off, (int Off, int Dir, int BlockSize, int Spt, int Sides, int Tracks, int SecBase) g) { for (int i = 0; i < g.BlockSize / 512; i++) { var s = Sector(b * (g.BlockSize / 512) + i, g) ?? throw new MediaFormatException("The +3 disk is full."); int n = Math.Min(512, d.Length - off - i * 512); if (n > 0) Array.Copy(d, off + i * 512, s, 0, n); } }
    int BlockCount((int Off, int Dir, int BlockSize, int Spt, int Sides, int Tracks, int SecBase) g) => (g.Tracks * g.Sides - g.Off) * g.Spt * 512 / g.BlockSize;
    byte[] Directory((int Off, int Dir, int BlockSize, int Spt, int Sides, int Tracks, int SecBase) g) => Enumerable.Range(0, g.Dir).SelectMany(b => Block(b, g)).ToArray();

    public List<(string Name, byte[] Data)> ReadRawFiles()
    {
        var g = Geometry(); var dir = Directory(g); bool wide = BlockCount(g) > 256; var map = new SortedDictionary<string, SortedDictionary<int, (int Rec, int[] Blocks)>>(StringComparer.Ordinal); var order = new List<string>();
        for (int e = 0; e + 32 <= dir.Length; e += 32)
        {
            if (dir[e] > 15) continue; string n = new(Enumerable.Range(1, 8).Select(i => (char)(dir[e + i] & 127)).ToArray()), x = new(Enumerable.Range(9, 3).Select(i => (char)(dir[e + i] & 127)).ToArray()); string name = n.TrimEnd() + (x.Trim().Length > 0 ? "." + x.TrimEnd() : ""); if (name.Any(c => c < 32)) continue;
            int ext = (dir[e + 12] & 31) + 32 * dir[e + 14]; var bl = wide ? Enumerable.Range(0, 8).Select(i => dir[e + 16 + i * 2] | dir[e + 17 + i * 2] << 8).ToArray() : Enumerable.Range(0, 16).Select(i => (int)dir[e + 16 + i]).ToArray();
            if (!map.TryGetValue(name, out var m)) { map[name] = m = new(); order.Add(name); } m[ext] = (dir[e + 15], bl);
        }
        var r = new List<(string, byte[])>();
        foreach (var n in order)
        {
            var o = new List<byte>(); foreach (var (ext, (rec, bl)) in map[n]) { int per = (map[n][ext].Blocks.Length * g.BlockSize) / 16384; int total = (per > 1 ? (ext % per) * 128 : 0) + rec; int want = Math.Min(total * 128, bl.Length * g.BlockSize); int st = o.Count; foreach (int b in bl) { if (b == 0 || o.Count - st >= want) break; o.AddRange(Block(b, g)); } if (o.Count - st > want) o.RemoveRange(st + want, o.Count - st - want); }
            r.Add((n, o.ToArray()));
        }
        return r;
    }
    public MediaContainer ToContainer()
    {
        var c = new MediaContainer { Format = "DSK" };
        foreach (var (name, d) in ReadRawFiles())
        {
            if (d.Length >= 128 && Compat.Latin1.GetString(d, 0, 8) == "PLUS3DOS" && d[8] == 0x1A)
            {
                int total = d[11] | d[12] << 8 | d[13] << 16; int type = d[15], len = d[16] | d[17] << 8, p1 = d[18] | d[19] << 8, p2 = d[20] | d[21] << 8; len = Math.Min(len, Math.Max(0, Math.Min(total, d.Length) - 128)); var data = d.AsSpan(128, len).ToArray(); byte cs = 0; for (int i = 0; i < 127; i++) cs += d[i];
                var f = type switch { 0 => MediaFile.Basic(name, data, p1 < 10000 ? p1 : -1, Math.Min(p2, len)), 1 => new MediaFile { Type = MediaFileType.NumberArray, Start = p1 >> 8 }, 2 => new MediaFile { Type = MediaFileType.CharArray, Start = p1 >> 8 }, _ => new MediaFile { Start = p1 } }; f.Name = name; f.Data = data; f.ChecksumOk = cs == d[127]; c.Files.Add(f); continue;
            }
            if (d.Length >= 128) { int sum = 0; for (int i = 0; i < 67; i++) sum += d[i]; if (sum != 0 && sum == (d[67] | d[68] << 8)) { int len = Math.Min(d[64] | d[65] << 8 | d[66] << 16, d.Length - 128); c.Files.Add(new MediaFile { Name = name, Start = d[21] | d[22] << 8, Data = d.AsSpan(128, len).ToArray() }); continue; } }
            c.Files.Add(new MediaFile { Type = MediaFileType.Headerless, Name = name, Data = d, Start = 0 });
        }
        return c;
    }
    public static byte[] Plus3Header(MediaFile f)
    {
        var h = new byte[128]; Encoding.ASCII.GetBytes("PLUS3DOS").CopyTo(h, 0); h[8] = 0x1A; h[9] = 1; int t = f.Data.Length + 128; h[11] = (byte)t; h[12] = (byte)(t >> 8); h[13] = (byte)(t >> 16); var z = f.ToHeader(); h[15] = z[0]; Array.Copy(z, 11, h, 16, 6); byte s = 0; for (int i = 0; i < 127; i++) s += h[i]; h[127] = s; return h;
    }
    public static string SafeName(string n) { n = n.ToUpperInvariant(); int dot = n.LastIndexOf('.'); string b = dot > 0 ? n[..dot] : n, e = dot > 0 ? n[(dot + 1)..] : ""; string Clean(string s, int m) { var r = new string(s.Where(c => c < 127 && (char.IsLetterOrDigit(c) || "#$'@^_{}~`".Contains(c))).ToArray()); return r.Length > m ? r[..m] : r; } b = Clean(b, 8); e = Clean(e, 3); return (b.Length == 0 ? "FILE" : b) + (e.Length > 0 ? "." + e : ""); }
    public void Add(MediaFile f) => AddRaw(SafeName(f.Name), f.Type == MediaFileType.Headerless ? f.Data : Plus3Header(f).Concat(f.Data).ToArray());
    public void AddRaw(string name, byte[] data)
    {
        var g = Geometry(); var dir = Directory(g); int total = BlockCount(g); bool wide = total > 256; var used = new HashSet<int>(Enumerable.Range(0, g.Dir)); var free = new Queue<int>(); int dot = name.IndexOf('.'); var key = ZxText.PadName(dot < 0 ? name : name[..dot], 8).Concat(ZxText.PadName(dot < 0 ? "" : name[(dot + 1)..], 3)).ToArray();
        for (int e = 0; e < dir.Length; e += 32) { if (dir[e] > 15) continue; if (dir.AsSpan(e + 1, 11).ToArray().Select(b => (byte)(b & 127)).SequenceEqual(key)) { dir[e] = 0xE5; continue; } for (int i = 16; i < 32; i += wide ? 2 : 1) used.Add(wide ? dir[e + i] | dir[e + i + 1] << 8 : dir[e + i]); }
        for (int e = 0; e < dir.Length; e += 32) if (dir[e] > 15) free.Enqueue(e); var fb = new Queue<int>(Enumerable.Range(0, total).Where(b => !used.Contains(b))); int slots = wide ? 8 : 16, cap = slots * g.BlockSize, per = cap / 16384, pos = 0, x = 0;
        do
        {
            if (free.Count == 0) throw new MediaFormatException("The +3 directory is full."); int e = free.Dequeue(); Array.Clear(dir, e, 32); key.CopyTo(dir, e + 1); int n = Math.Min(cap, data.Length - pos), recs = (n + 127) / 128; int last = per > 1 ? Math.Max(0, (recs - 1) / 128) : 0; int ext = x * per + last; dir[e + 12] = (byte)(ext & 31); dir[e + 14] = (byte)(ext >> 5); dir[e + 15] = (byte)(recs - last * 128);
            for (int i = 0; i * g.BlockSize < n; i++) { if (fb.Count == 0) throw new MediaFormatException("The +3 disk is full."); int b = fb.Dequeue(); if (wide) { dir[e + 16 + i * 2] = (byte)b; dir[e + 17 + i * 2] = (byte)(b >> 8); } else dir[e + 16 + i] = (byte)b; PutBlock(b, data, pos + i * g.BlockSize, g); }
            pos += Math.Max(n, 1); x++;
        } while (pos < data.Length);
        for (int b = 0; b < g.Dir; b++) PutBlock(b, dir, b * g.BlockSize, g);
    }
    /// <summary>Unused space in bytes.</summary>
    public int FreeBytes { get { var g = Geometry(); var dir = Directory(g); int total = BlockCount(g); bool wide = total > 256; var u = new HashSet<int>(Enumerable.Range(0, g.Dir)); for (int e = 0; e < dir.Length; e += 32) if (dir[e] <= 15) for (int i = 16; i < 32; i += wide ? 2 : 1) u.Add(wide ? dir[e + i] | dir[e + i + 1] << 8 : dir[e + i]); u.Add(0); return (total - u.Count) * g.BlockSize; } }
    public static DskImage FromContainer(MediaContainer c) { var k = CreatePlus3(); var seen = new HashSet<string>(); foreach (var f in c.Files) { var g = f.Clone(); string n = SafeName(g.Name.Length == 0 ? "BLOCK" : g.Name); for (int i = 1; !seen.Add(n); i++) n = SafeName((g.Name + "______")[..6].Trim() + i); g.Name = n; k.Add(g); } return k; }
}

/// <summary>Sinclair Microdrive cartridge (.MDR): 254 sectors of 543 bytes and a write-protect flag.</summary>
public sealed class MdrImage
{
    public const int Sectors = 254, SectorSize = 543; public byte[] Raw { get; private set; } = new byte[Sectors * SectorSize + 1];
    public string Label => ZxText.GetName(Raw.AsSpan(4, 10)); public bool WriteProtected { get => Raw[^1] != 0; set => Raw[^1] = (byte)(value ? 1 : 0); }
    static byte Sum(ReadOnlySpan<byte> d) { int s = 0; foreach (var b in d) s = (s + b) % 255; return (byte)s; }
    public static MdrImage Parse(byte[] d) { if (d.Length is not (Sectors * SectorSize or Sectors * SectorSize + 1)) throw new MediaFormatException("Not a Microdrive cartridge image."); var m = new MdrImage(); d.CopyTo(m.Raw, 0); return m; }
    public byte[] ToBytes() => (byte[])Raw.Clone();
    public static MdrImage CreateBlank(string label = "ZXSPEC")
    { var m = new MdrImage(); for (int i = 0; i < Sectors; i++) { var s = m.Raw.AsSpan(i * SectorSize, SectorSize); s[0] = 1; s[1] = (byte)(Sectors - i); ZxText.PadName(label, 10).CopyTo(s[4..]); s[14] = Sum(s[..14]); s[29] = Sum(s.Slice(15, 14)); s[542] = Sum(s.Slice(30, 512)); } return m; }
    /// <summary>Lists sectors whose header, descriptor or data checksum is wrong.</summary>
    public List<int> BadSectors() { var l = new List<int>(); for (int i = 0; i < Sectors; i++) { var s = Raw.AsSpan(i * SectorSize, SectorSize); if (s[14] != Sum(s[..14]) || s[29] != Sum(s.Slice(15, 14)) || s[542] != Sum(s.Slice(30, 512))) l.Add(s[1]); } return l; }
    int RecLen(int o) => Raw[o + 17] | Raw[o + 18] << 8; bool Free(int o) => (Raw[o + 15] & 2) == 0 && RecLen(o) == 0;
    public int FreeSectors => Enumerable.Range(0, Sectors).Count(i => Free(i * SectorSize));
    public MediaContainer ToContainer()
    {
        var c = new MediaContainer { Format = "MDR", Label = Label }; var bad = BadSectors().ToHashSet(); var g = new Dictionary<string, SortedDictionary<int, (byte[] D, bool Ok, bool Print)>>(); var order = new List<string>();
        for (int i = 0; i < Sectors; i++) { int o = i * SectorSize; if (Free(o)) continue; string n = ZxText.GetName(Raw.AsSpan(o + 19, 10)); if (!g.TryGetValue(n, out var m)) { g[n] = m = new(); order.Add(n); } m[Raw[o + 16]] = (Raw.AsSpan(o + 30, Math.Min(512, RecLen(o))).ToArray(), !bad.Contains(Raw[o + 1]), (Raw[o + 15] & 4) == 0); }
        foreach (var n in order)
        {
            var d = g[n].Values.SelectMany(x => x.D).ToArray(); bool ok = g[n].Values.All(x => x.Ok); if (g[n].Values.First().Print || d.Length < 9) { c.Files.Add(new MediaFile { Type = MediaFileType.Headerless, Name = n, Data = d, ChecksumOk = ok }); continue; }
            int len = Math.Min(d[1] | d[2] << 8, d.Length - 9), st = d[3] | d[4] << 8, pl = d[5] | d[6] << 8, au = d[7] | d[8] << 8; var data = d.AsSpan(9, len).ToArray();
            var f = d[0] == 0 ? MediaFile.Basic(n, data, au < 10000 ? au : -1, Math.Min(pl, len)) : new MediaFile { Type = (MediaFileType)Math.Min((int)d[0], 3), Name = n, Data = data, Start = d[0] is 1 or 2 ? d[5] : st }; f.ChecksumOk = ok; c.Files.Add(f);
        }
        return c;
    }
    public void Add(MediaFile f)
    {
        var d = new List<byte>(); bool print = f.Type == MediaFileType.Headerless;
        if (!print) { d.Add((byte)f.Type); d.U16(f.Data.Length); d.U16(f.Type == MediaFileType.Program ? 23813 : f.Start); if (f.Type == MediaFileType.Program) { d.U16(f.ProgramLength); d.U16(f.AutoStart >= 0 ? f.AutoStart : 0xFFFF); } else { d.U16(f.Type is MediaFileType.NumberArray or MediaFileType.CharArray ? f.Start : 0xFFFF); d.U16(0xFFFF); } }
        d.AddRange(f.Data); int recs = Math.Max(1, (d.Count + 511) / 512); if (recs > FreeSectors) throw new MediaFormatException("The Microdrive cartridge is full."); int i = 0;
        for (int r = 0; r < recs; r++) { while (!Free(i * SectorSize)) i++; var s = Raw.AsSpan(i * SectorSize, SectorSize); int n = Math.Min(512, d.Count - r * 512); s[15] = (byte)((r == recs - 1 ? 2 : 0) | (print ? 0 : 4)); s[16] = (byte)r; s[17] = (byte)n; s[18] = (byte)(n >> 8); ZxText.PadName(f.Name.Length == 0 ? "nameless" : f.Name, 10).CopyTo(s[19..]); s[29] = Sum(s.Slice(15, 14)); s.Slice(30, 512).Clear(); d.GetRange(r * 512, n).ToArray().CopyTo(s[30..]); s[542] = Sum(s.Slice(30, 512)); }
    }
    public static MdrImage FromContainer(MediaContainer c) { var m = CreateBlank(c.Label.Length > 0 ? c.Label : "ZXSPEC"); foreach (var f in c.Files) m.Add(f); return m; }
}

/// <summary>Interface 2 cartridge: a 16 KB ROM image.</summary>
public static class RomCartridge { public static byte[] Parse(byte[] d) => d.Length == 0x4000 ? (byte[])d.Clone() : throw new MediaFormatException("An Interface 2 cartridge must be exactly 16,384 bytes."); public static byte[] Write(byte[] d) { if (d.Length > 0x4000) throw new MediaFormatException("The program is too big for a 16 KB cartridge."); var r = new byte[0x4000]; Compat.Fill(r, (byte)0xFF); d.CopyTo(r, 0); return r; } }

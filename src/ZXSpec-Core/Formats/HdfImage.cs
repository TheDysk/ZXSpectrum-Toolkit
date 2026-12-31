using System.Text;
namespace ZXSpec.Core.Formats;

/// <summary>
/// Hard disk image (.HDF "RS-IDE") as used with DivIDE, DivMMC and NextZXOS. Gives raw sector access, reads MBR and
/// FAT16/FAT32 volumes, writes files to the root directory, and can create a new FAT16 formatted disk.
/// </summary>
public sealed class HdfImage
{
    public sealed record Entry(string Name, long Size, bool IsDirectory, uint Cluster);
    public byte Version { get; private set; } = 0x11; public bool HalfSectors { get; private set; } byte[] _head = Array.Empty<byte>(); byte[] _d = Array.Empty<byte>();
    public long SectorCount => _d.Length / 512; public string Model => _head.Length >= 0x16 + 94 ? Swap(_head.AsSpan(0x16 + 54, 40)) : "";
    static string Swap(ReadOnlySpan<byte> b) { var c = new char[b.Length]; for (int i = 0; i + 1 < b.Length; i += 2) { c[i] = (char)b[i + 1]; c[i + 1] = (char)b[i]; } return new string(c).Trim('\0', ' '); }

    public static HdfImage Parse(byte[] d)
    {
        if (d.Length < 0x80 || Encoding.ASCII.GetString(d, 0, 6) != "RS-IDE" || d[6] != 0x1A) throw new MediaFormatException("Not an HDF hard disk image."); int off = d[9] | d[10] << 8; if (off < 0x16 || off > d.Length) throw new MediaFormatException("HDF data offset is invalid."); var h = new HdfImage { Version = d[7], HalfSectors = (d[8] & 1) != 0, _head = d[..off] };
        if (h.HalfSectors) { var s = d[off..]; h._d = new byte[s.Length * 2]; for (int i = 0; i < s.Length; i++) h._d[i * 2] = s[i]; } else h._d = d[off..]; h.Mount(); return h;
    }
    public byte[] ToBytes() { if (!HalfSectors) return _head.Concat(_d).ToArray(); var s = new byte[_d.Length / 2]; for (int i = 0; i < s.Length; i++) s[i] = _d[i * 2]; return _head.Concat(s).ToArray(); }
    public byte[] ReadSector(long lba) { if (lba < 0 || lba >= SectorCount) throw new MediaFormatException("Sector is outside the disk."); return _d.AsSpan((int)(lba * 512), 512).ToArray(); }
    public void WriteSector(long lba, ReadOnlySpan<byte> s) { if (lba < 0 || lba >= SectorCount || s.Length != 512) throw new MediaFormatException("Sector is outside the disk."); s.CopyTo(_d.AsSpan((int)(lba * 512), 512)); }

    int U16(long o) => _d[o] | _d[o + 1] << 8; uint U32(long o) => (uint)(U16(o) | U16(o + 2) << 16); void P16(long o, int v) { _d[o] = (byte)v; _d[o + 1] = (byte)(v >> 8); } void P32(long o, uint v) { P16(o, (int)(v & 0xFFFF)); P16(o + 2, (int)(v >> 16)); }

    /// <summary>Creates a disk with one FAT16 partition. Size is in megabytes (8 to 512).</summary>
    public static HdfImage CreateFat16(int megabytes, string label = "ZXSPEC")
    {
        if (megabytes is < 8 or > 512) throw new ArgumentOutOfRangeException(nameof(megabytes), "Choose 8 to 512 MB."); int heads = 16, spt = 63, cyl = megabytes * 2048 / (heads * spt); int total = cyl * heads * spt; var h = new HdfImage { _head = new byte[0x216], _d = new byte[total * 512L] }; var hd = h._head;
        Encoding.ASCII.GetBytes("RS-IDE").CopyTo(hd, 0); hd[6] = 0x1A; hd[7] = 0x11; hd[9] = 0x16; hd[10] = 2; void Id(int w, int v) { hd[0x16 + w * 2] = (byte)v; hd[0x17 + w * 2] = (byte)(v >> 8); } Id(0, 0x045A); Id(1, cyl); Id(3, heads); Id(6, spt); Id(49, 0x200); Id(60, total & 0xFFFF); Id(61, total >> 16);
        void Str(int w, string s, int n) { s = s.PadRight(n); for (int i = 0; i < n; i += 2) { hd[0x16 + w * 2 + i] = (byte)s[i + 1]; hd[0x17 + w * 2 + i] = (byte)s[i]; } } Str(10, "ZXSPEC000001", 20); Str(23, "1.0", 8); Str(27, "ZXSpec virtual disk", 40);
        int start = spt, size = total - start; long m = 0x1BE; h._d[m] = 0x80; h._d[m + 1] = 1; h._d[m + 2] = 1; h._d[m + 4] = size >= 65536 ? (byte)6 : (byte)4; h._d[m + 5] = (byte)(heads - 1); h._d[m + 6] = (byte)(spt | (cyl - 1) >> 2 & 0xC0); h._d[m + 7] = (byte)(cyl - 1); h.P32(m + 8, (uint)start); h.P32(m + 12, (uint)size); h.P16(510, 0xAA55);
        int spc = 1; while (size / spc > 65000) spc *= 2; int fat = 1; while (true) { int cl = (size - 1 - 2 * fat - 32) / spc; int need = (cl + 2) * 2 / 512 + 1; if (need <= fat) break; fat = need; } long b = start * 512L; new byte[] { 0xEB, 0x3C, 0x90 }.CopyTo(h._d, b); Encoding.ASCII.GetBytes("ZXSPEC10").CopyTo(h._d, b + 3); h.P16(b + 11, 512); h._d[b + 13] = (byte)spc; h.P16(b + 14, 1); h._d[b + 16] = 2; h.P16(b + 17, 512); h.P16(b + 19, size < 65536 ? size : 0); h._d[b + 21] = 0xF8; h.P16(b + 22, fat); h.P16(b + 24, spt); h.P16(b + 26, heads); h.P32(b + 28, (uint)start); h.P32(b + 32, size >= 65536 ? (uint)size : 0); h._d[b + 36] = 0x80; h._d[b + 38] = 0x29; h.P32(b + 39, 0x5A585350); Encoding.ASCII.GetBytes(label.ToUpperInvariant().PadRight(11)[..11]).CopyTo(h._d, b + 43); Encoding.ASCII.GetBytes("FAT16   ").CopyTo(h._d, b + 54); h.P16(b + 510, 0xAA55);
        for (int f = 0; f < 2; f++) { long o = b + (1 + f * fat) * 512L; h.P16(o, 0xFFF8); h.P16(o + 2, 0xFFFF); } h.Mount(); return h;
    }
    long _part = -1; int _spc, _res, _nfat, _root, _fatSec; bool _f32; uint _rootCl; long _rootOff, _dataOff; int _clusters;
    public bool HasFat => _part >= 0; public string FileSystem => !HasFat ? "none" : _f32 ? "FAT32" : "FAT16";
    void Mount()
    {
        _part = -1; if (_d.Length < 1024) return; var cands = new List<long> { 0 }; if (U16(510) == 0xAA55) for (int i = 0; i < 4; i++) if (_d[0x1C2 + i * 16] is 1 or 4 or 6 or 0x0B or 0x0C or 0x0E) cands.Insert(0, U32(0x1C6 + i * 16) * 512L);
        foreach (long b in cands)
        {
            if (b + 512 > _d.Length || U16(b + 11) != 512 || _d[b + 13] == 0 || _d[b + 16] == 0) continue; _spc = _d[b + 13]; _res = U16(b + 14); _nfat = _d[b + 16]; _root = U16(b + 17); _fatSec = U16(b + 22); _f32 = _fatSec == 0; if (_f32) { _fatSec = (int)U32(b + 36); _rootCl = U32(b + 44); }
            long tot = U16(b + 19); if (tot == 0) tot = U32(b + 32); _rootOff = b + (_res + (long)_nfat * _fatSec) * 512; _dataOff = _rootOff + (_root * 32 + 511) / 512 * 512; _clusters = (int)((tot - (_dataOff - b) / 512) / _spc); if (!_f32 && _clusters < 4085) continue; _part = b; return;
        }
    }
    void NeedFat() { if (!HasFat) throw new MediaFormatException("No FAT16 or FAT32 partition was found on this disk."); }
    uint NextCl(uint c) { long o = _part + _res * 512L; return _f32 ? U32(o + c * 4) & 0x0FFFFFFF : (uint)U16(o + c * 2) is var v && v >= 0xFFF8 ? 0x0FFFFFFF : v; }
    void SetCl(uint c, uint v) { for (int f = 0; f < _nfat; f++) { long o = _part + (_res + (long)f * _fatSec) * 512; if (_f32) P32(o + c * 4, v & 0x0FFFFFFF); else P16(o + c * 2, (int)(v & 0xFFFF)); } }
    long ClOff(uint c) => _dataOff + (c - 2L) * _spc * 512;
    IEnumerable<uint> Chain(uint c) { int guard = 0; while (c >= 2 && c < 0x0FFFFFF8 && guard++ <= _clusters) { yield return c; c = NextCl(c); } }
    IEnumerable<long> DirSlots(uint cluster) { if (cluster == 0 && !_f32) for (int i = 0; i < _root; i++) yield return _rootOff + i * 32; else foreach (var c in Chain(cluster == 0 ? _rootCl : cluster)) for (int i = 0; i < _spc * 16; i++) yield return ClOff(c) + i * 32; }
    public List<Entry> List(string path = "")
    {
        NeedFat(); uint cl = 0; foreach (var part in path.Split('/', '\\').Where(p => p.Length > 0)) cl = (Dir(cl).FirstOrDefault(e => e.IsDirectory && e.Name.Equals(part, StringComparison.OrdinalIgnoreCase)) ?? throw new MediaFormatException($"Folder '{part}' was not found.")).Cluster; return Dir(cl);
    }
    List<Entry> Dir(uint cl)
    {
        var r = new List<Entry>(); string lfn = "";
        foreach (long o in DirSlots(cl))
        {
            byte f = _d[o]; if (f == 0) break; if (f == 0xE5) { lfn = ""; continue; } byte at = _d[o + 11]; if (at == 0x0F) { var sb = new StringBuilder(); foreach (int k in new[] { 1, 3, 5, 7, 9, 14, 16, 18, 20, 22, 24, 28, 30 }) { int ch = U16(o + k); if (ch is 0 or 0xFFFF) break; sb.Append((char)ch); } lfn = sb + lfn; continue; } if ((at & 8) != 0) { lfn = ""; continue; }
            string n = Encoding.ASCII.GetString(_d, (int)o, 8).TrimEnd(), x = Encoding.ASCII.GetString(_d, (int)o + 8, 3).TrimEnd(); string name = lfn.Length > 0 ? lfn : n + (x.Length > 0 ? "." + x : ""); lfn = ""; if (name is "." or "..") continue; r.Add(new Entry(name, U32(o + 28), (at & 16) != 0, (uint)(U16(o + 26) | (_f32 ? U16(o + 20) << 16 : 0))));
        }
        return r;
    }
    public byte[] ReadFile(Entry e) { NeedFat(); var o = new MemoryStream(); foreach (var c in Chain(e.Cluster)) { long off = ClOff(c); if (off + _spc * 512 > _d.Length) break; o.Write(_d, (int)off, _spc * 512); if (o.Length >= e.Size) break; } var a = o.ToArray(); return a.Length > e.Size ? a[..(int)e.Size] : a; }
    public byte[] ReadFile(string path) { int s = path.LastIndexOfAny(new[] { '/', '\\' }); string dir = s < 0 ? "" : path[..s], n = path[(s + 1)..]; return ReadFile(List(dir).FirstOrDefault(e => !e.IsDirectory && e.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) ?? throw new MediaFormatException($"'{path}' was not found.")); }
    static byte[] Short(string name) { var s = DskImage.SafeName(name); int d = s.IndexOf('.'); return ZxText.PadName(d < 0 ? s : s[..d], 8).Concat(ZxText.PadName(d < 0 ? "" : s[(d + 1)..], 3)).ToArray(); }
    /// <summary>Adds or replaces a file in the root directory (names are shortened to 8.3).</summary>
    public void WriteFile(string name, byte[] data)
    {
        NeedFat(); var key = Short(name); DeleteShort(key); long slot = -1; foreach (long o in DirSlots(0)) if (_d[o] is 0 or 0xE5) { slot = o; break; } if (slot < 0) throw new MediaFormatException("The root directory is full."); int cs = _spc * 512, need = (data.Length + cs - 1) / cs; var free = new List<uint>(); for (uint c = 2; c < _clusters + 2 && free.Count < need; c++) if (NextCl(c) == 0) free.Add(c); if (free.Count < need) throw new MediaFormatException("The hard disk image is full.");
        for (int i = 0; i < need; i++) { SetCl(free[i], i + 1 < need ? free[i + 1] : 0x0FFFFFFF); long off = ClOff(free[i]); int n = Math.Min(cs, data.Length - i * cs); Array.Clear(_d, (int)off, cs); Array.Copy(data, i * cs, _d, off, n); } Array.Clear(_d, (int)slot, 32); key.CopyTo(_d, slot); _d[slot + 11] = 0x20; uint fc = need > 0 ? free[0] : 0; P16(slot + 26, (int)(fc & 0xFFFF)); if (_f32) P16(slot + 20, (int)(fc >> 16)); P16(slot + 24, 0x21); P32(slot + 28, (uint)data.Length);
    }
    void DeleteShort(byte[] key) { foreach (long o in DirSlots(0).ToList()) { if (_d[o] == 0) return; if (_d[o] != 0xE5 && _d.AsSpan((int)o, 11).SequenceEqual(key) && (_d[o + 11] & 0x18) == 0) { foreach (var c in Chain((uint)(U16(o + 26) | (_f32 ? U16(o + 20) << 16 : 0))).ToList()) SetCl(c, 0); _d[o] = 0xE5; } } }
    public void Delete(string name) { NeedFat(); DeleteShort(Short(name)); }
    public MediaContainer ToContainer() { var c = new MediaContainer { Format = "HDF", Label = Model }; if (HasFat) foreach (var e in List().Where(e => !e.IsDirectory && e.Size < 1 << 20)) c.Files.Add(new MediaFile { Type = MediaFileType.Headerless, Name = e.Name, Data = ReadFile(e) }); return c; }
}

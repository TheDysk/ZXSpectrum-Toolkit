using ZXSpec.Core.Basic;
namespace ZXSpec.Core.Formats;

/// <summary>One row in an archive: a Spectrum file, or a tape block that is not a standard file.</summary>
public sealed class ArchiveEntry
{
    public MediaFile File { get; init; } = new(); /// <summary>Original TZX blocks, kept so timings survive a save.</summary>
    public List<TzxBlock> Blocks { get; init; } = new(); List<TapBlock>? _raw; internal List<TapBlock>? Raw { get => _raw; init => _raw = value; }
    /// <summary>True for blocks with no file content, such as pauses and archive info.</summary>
    public bool IsControl { get; init; } public string Type => IsControl ? Blocks[0].Name : File.TypeName + (Blocks.Any(b => b.Id == 0x11) ? " (turbo)" : ""); public string Name { get => IsControl ? "" : File.Name; set { File.Name = value; Changed(); } } public int Size => IsControl ? Blocks[0].Body.Length : File.Data.Length; public string Details => IsControl ? Blocks[0].Describe() : File.Details + (Blocks.Count > 0 && Blocks[^1].Id == 0x11 ? "; " + Blocks[^1].Scheme() : "");
    public string Status => IsControl ? "" : File.ChecksumOk ? "OK" : "Bad checksum";
    /// <summary>Drops cached original blocks after an edit, so the file is written from its current contents.</summary>
    public void Changed() { File.ChecksumOk = true; _raw = null; if (Blocks.Count > 0 && Blocks.All(b => b.Id == 0x10)) Blocks.Clear(); }
    public ArchiveEntry Clone() => new() { File = File.Clone(), IsControl = IsControl, Blocks = Blocks.Select(b => new TzxBlock { Id = b.Id, Body = (byte[])b.Body.Clone() }).ToList(), Raw = _raw };
    internal IEnumerable<TapBlock> ToTap() => _raw ?? TapImage.ToBlocks(File);
}

/// <summary>Editable archive behind the Media Toolkit's file panes. Any format can be opened, edited and saved as any other.</summary>
public sealed class ArchiveModel
{
    public string Format { get; set; } = "tap"; public string Label { get; set; } = ""; public List<ArchiveEntry> Entries { get; } = new(); HdfImage? _hdf;
    public static readonly string[] Creatable = { "tap", "tzx", "trd", "scl", "dsk", "mdr", "hdf", "rom" };
    public static ArchiveModel Create(string format) { if (!Creatable.Contains(format)) throw new MediaFormatException($"Cannot create a .{format} archive."); return new() { Format = format, _hdf = format == "hdf" ? HdfImage.CreateFat16(32) : null }; }
    public static ArchiveModel From(MediaDocument d)
    {
        var m = new ArchiveModel { Format = d.Format, Label = d.Container?.Label ?? "" };
        if (d.Image is TzxImage z)
        {
            for (int i = 0; i < z.Blocks.Count; i++) { var b = z.Blocks[i]; var t = b.AsTapBlock(); if (t == null) { m.Entries.Add(b.Data is { Length: > 0 } raw ? new ArchiveEntry { File = new MediaFile { Type = MediaFileType.Headerless, Name = "", Data = raw, Flag = raw[0], Start = 0 }, Blocks = { b }, IsControl = b.Id is not 0x14 } : new ArchiveEntry { IsControl = true, Blocks = { b } }); continue; } var n = i + 1 < z.Blocks.Count ? z.Blocks[i + 1].AsTapBlock() : null; if (t.IsHeader && n is { Flag: 0xFF }) { m.Entries.Add(new ArchiveEntry { File = TapImage.PairBlocks(new[] { t, n }).First(), Blocks = { b, z.Blocks[++i] } }); } else m.Entries.Add(new ArchiveEntry { File = TapImage.PairBlocks(new[] { t }).First(), Blocks = { b } }); } if (d.Format is "wav" or "voc") m.Format = "tzx"; return m;
        }
        if (d.Image is TapImage p) { for (int i = 0; i < p.Blocks.Count; i++) { var b = p.Blocks[i]; bool pair = b.IsHeader && i + 1 < p.Blocks.Count && p.Blocks[i + 1].Flag == 0xFF; var r = pair ? new List<TapBlock> { b, p.Blocks[++i] } : new List<TapBlock> { b }; m.Entries.Add(new ArchiveEntry { File = TapImage.PairBlocks(r).First(), Raw = r }); } return m; }
        if (d.Kind == MediaKind.Rom) { m.Format = "rom"; m.Entries.Add(new ArchiveEntry { File = new MediaFile { Type = MediaFileType.Headerless, Name = Path.GetFileNameWithoutExtension(d.Path), Data = d.Raw } }); return m; } if (d.Kind == MediaKind.Screen) { m.Format = "tap"; m.Entries.Add(new ArchiveEntry { File = MediaFile.Code(Path.GetFileNameWithoutExtension(d.Path), 16384, d.Raw[..6912]) }); return m; } if (d.Container == null) throw new MediaFormatException($"A .{d.Format} file is not an archive."); m._hdf = d.Image as HdfImage; m.Entries.AddRange(d.Container.Files.Select(f => new ArchiveEntry { File = f })); return m;
    }
    public MediaContainer ToContainer() { var c = new MediaContainer(Format, Entries.Where(e => !e.IsControl).Select(e => e.File)); c.Label = Label; return c; }
    /// <summary>Writes the archive. Tape formats keep original blocks (including bad checksums and turbo timings) unless the entry was edited.</summary>
    public byte[] Save(string? format = null, double audioSpeed = 1)
    {
        format ??= Format; switch (format)
        {
            case "tzx": case "wav": case "voc": { var z = new TzxImage(); if (Label.Length > 0 && !Entries.Any(e => e.Blocks.Any(b => b.Id == 0x32))) z.Blocks.Add(TzxBlock.Archive((0, Label))); foreach (var e in Entries) if (e.Blocks.Count > 0) z.Blocks.AddRange(e.Blocks); else z.Blocks.AddRange(e.ToTap().Select(b => TzxBlock.Standard(b))); return format == "tzx" ? z.ToBytes() : format == "wav" ? Audio.TapeEncoder.ToAudio(z, audioSpeed).ToWav() : Audio.TapeEncoder.ToAudio(z, audioSpeed).ToVoc(); }
            case "tap": { var t = new TapImage(); foreach (var e in Entries.Where(e => !e.IsControl)) t.Blocks.AddRange(e.ToTap()); return t.ToBytes(); }
            case "rom": case "if2": { var f = Entries.Where(e => !e.IsControl).ToList(); if (f.Count != 1) throw new MediaFormatException("A cartridge holds exactly one 16 KB image."); return f[0].File.Data.Length is 0x4000 or 0x8000 or 0x10000 ? f[0].File.Data : RomCartridge.Write(f[0].File.Data); }
            case "hdf": { var h = _hdf != null ? HdfImage.Parse(_hdf.ToBytes()) : HdfImage.CreateFat16(32); var have = h.List().Where(e => !e.IsDirectory).ToList(); var want = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase); foreach (var e in Entries.Where(e => !e.IsControl)) { var f = e.File; string n = f.Name.Length == 0 ? "BLOCK" : f.Name; byte[] d = f.Data; if (f.Type != MediaFileType.Headerless) { if (f.IsScreen) n = Path.ChangeExtension(n, "scr"); else { n = Path.ChangeExtension(n, "tap"); d = TapImage.FromContainer(new MediaContainer("", new[] { f })).ToBytes(); } } n = have.Any(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) ? n : DiskImage(n); want[n] = d; } foreach (var o in have) if (!want.ContainsKey(o.Name)) h.Delete(o.Name); foreach (var (n, d) in want) if (have.FirstOrDefault(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) is not { } o || !h.ReadFile(o).SequenceEqual(d)) h.WriteFile(n, d); return h.ToBytes(); static string DiskImage(string s) => Formats.DskImage.SafeName(s); }
            default: return MediaIO.WriteArchive(ToContainer(), format, audioSpeed);
        }
    }
    public int RepairChecksums() { int n = 0; foreach (var e in Entries.Where(e => !e.IsControl && !e.File.ChecksumOk)) { if (e.Blocks.Count > 0) { foreach (var b in e.Blocks) if (b.AsTapBlock() is { } t) { t.RepairChecksum(); b.Body[^1] = t.Checksum; } e.File.ChecksumOk = true; } else e.Changed(); n++; } return n; }
    /// <summary>Reads files from the PC: Spectrum archives are merged, screens and binaries become CODE blocks, listings become programs.</summary>
    public int Import(string path, int insertAt = -1)
    {
        var ext = MediaIO.ExtensionOf(path); var d = System.IO.File.ReadAllBytes(path); var add = new List<ArchiveEntry>(); string name = Path.GetFileNameWithoutExtension(path); if (Format == "hdf") add.Add(new ArchiveEntry { File = new MediaFile { Type = MediaFileType.Headerless, Name = Path.GetFileName(path), Data = d } }); else if (ext is "bas" or "txt") add.Add(new ArchiveEntry { File = MediaFile.Basic(name, BasicTokenizer.Tokenize(System.Text.Encoding.UTF8.GetString(d).TrimStart('\uFEFF'))) }); else if (ext is "scr") add.Add(new ArchiveEntry { File = MediaFile.Code(name, 16384, Graphics.ScreenImage.Parse(d).ToBytes()[..6912]) }); else if (MediaIO.AllExtensions.Contains(ext) && ext is not ("pok" or "sna" or "z80" or "szx" or "rzx" or "rom" or "if2" or "hdf")) add.AddRange(From(MediaIO.Parse(d, ext, path)).Entries); else if (d.Length <= 0xFFFF) add.Add(new ArchiveEntry { File = MediaFile.Code(name, 32768, d) }); else throw new MediaFormatException($"{Path.GetFileName(path)} is too big for a Spectrum file."); Entries.InsertRange(insertAt < 0 || insertAt > Entries.Count ? Entries.Count : insertAt, add); return add.Count;
    }
    /// <summary>Default PC file name and contents when an entry is extracted.</summary>
    public static (string Name, byte[] Data) Extract(ArchiveEntry e, int index) { var f = e.File; string n = string.Concat((f.Name.Trim().Length == 0 ? $"block{index + 1}" : f.Name.Trim()).Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '"' or '<' or '>' or '|' or ':' or '*' or '?' or '\\' or '/' ? '_' : c)); return f.Type switch { MediaFileType.Program => (n + ".bas", System.Text.Encoding.UTF8.GetBytes(BasicDetokenizer.Detokenize(f.Data.AsSpan(0, f.ProgramLength > 0 ? Math.Min(f.ProgramLength, f.Data.Length) : f.Data.Length)))), MediaFileType.Bytes when f.IsScreen => (n + ".scr", f.Data), _ => (Path.HasExtension(n) ? n : n + ".bin", f.Data) }; }
}

/// <summary>Options for a generated BASIC loader.</summary>
public sealed record LoaderOptions { public int Border { get; init; } public int Paper { get; init; } public int Ink { get; init; } public int? Clear { get; init; } public int? Start { get; init; } public bool HideMessages { get; init; } = true; public string Name { get; init; } = "loader"; }
/// <summary>Writes the BASIC program that loads and starts a set of CODE blocks.</summary>
public static class LoaderGenerator
{
    public static MediaFile Build(IEnumerable<MediaFile> files, LoaderOptions o, bool disk = false)
    {
        var code = files.Where(f => f.Type == MediaFileType.Bytes).ToList(); if (code.Count == 0) throw new MediaFormatException("Add at least one CODE block first."); var main = code.Where(f => !f.IsScreen).ToList(); int start = o.Start ?? main.LastOrDefault()?.Start ?? 0, clear = o.Clear ?? Compat.Clamp(main.Select(f => f.Start).DefaultIfEmpty(32768).Min() - 1, 24000, 65535); var l = new List<string> { $"BORDER {o.Border}: PAPER {o.Paper}: INK {o.Ink}: CLEAR {clear}: CLS" }; bool hide = o.HideMessages && !disk; if (hide) l.Add("POKE 23739,111"); foreach (var f in code) l.Add($"LOAD \"{(disk ? f.Name : "")}\"{(f.IsScreen && f.Start == 16384 ? "SCREEN$" : "CODE " + f.Start)}"); if (hide) l.Add("POKE 23739,244"); if (main.Count > 0) l.Add($"RANDOMIZE USR {start}"); return MediaFile.Basic(o.Name, BasicTokenizer.Join(l.Select((s, i) => new BasicLine(10 + i * 10, BasicTokenizer.TokenizeLine(s)))), 10);
    }
}

public sealed record BatchResult(string File, bool Ok, string Message);
/// <summary>Unattended conversion of many files.</summary>
public static class BatchConverter
{
    public static IEnumerable<string> Find(string folder, bool recurse, IEnumerable<string>? extensions = null) { var e = (extensions ?? MediaIO.AllExtensions).ToHashSet(StringComparer.OrdinalIgnoreCase); return Directory.EnumerateFiles(folder, "*", recurse ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly).Where(f => e.Contains(MediaIO.ExtensionOf(f))).OrderBy(f => f, StringComparer.OrdinalIgnoreCase); }
    /// <summary>Converts one file. Target "scr" extracts every loading screen, "bas" every listing; anything else is a file format.</summary>
    public static BatchResult Convert(string file, string target, string outFolder, double audioSpeed = 1)
    {
        try
        {
            var d = MediaIO.Load(file); string stem = Path.GetFileNameWithoutExtension(file); Directory.CreateDirectory(outFolder); string Out(string n) { var p = Path.Combine(outFolder, n); if (Path.GetFullPath(p).Equals(Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase)) throw new IOException("the output would replace the source file"); return p; }
            if (target is "scr" or "png") { var s = d.Snapshot != null ? new List<byte[]> { d.Snapshot.GetScreen() } : d.Container?.Files.Where(f => f.Data.Length is 6912 && f.Type is MediaFileType.Bytes or MediaFileType.Headerless && f.Data.Length == 6912).Select(f => f.Data).ToList() ?? (d.Image is Graphics.ScreenImage si ? new() { si.ToBytes()[..6912] } : new()); for (int i = 0; i < s.Count; i++) { string n = stem + (s.Count > 1 ? $"-{i + 1}" : "") + "." + target; File.WriteAllBytes(Out(n), target == "scr" ? s[i] : Graphics.ScreenImage.Parse(s[i]).Render().ToPng()); } return new(file, s.Count > 0, s.Count > 0 ? $"{s.Count} screen(s)" : "no loading screen found"); }
            if (target == "bas") { var l = Decompiler.BasicExtractor.Extract(d); for (int i = 0; i < l.Count; i++) File.WriteAllText(Out(stem + (l.Count > 1 ? $"-{i + 1}" : "") + ".bas"), l[i].Text); return new(file, l.Count > 0, l.Count > 0 ? $"{l.Count} listing(s)" : "no BASIC found"); }
            if (d.Kind == MediaKind.Rom) throw new MediaFormatException("ROM files cannot be converted"); byte[] b = d.Container != null && !MediaIO.SnapshotFormats.Contains(target) ? ArchiveModel.From(d).Save(target, audioSpeed) : MediaIO.Convert(d, target, audioSpeed); File.WriteAllBytes(Out(stem + "." + target), b); return new(file, true, $"{b.Length:N0} bytes");
        }
        catch (Exception e) when (e is MediaFormatException or IOException or UnauthorizedAccessException or FormatException or ArgumentException or InvalidOperationException) { return new(file, false, e.Message); }
    }
}

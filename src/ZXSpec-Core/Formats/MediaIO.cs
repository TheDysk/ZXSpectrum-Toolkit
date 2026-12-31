using ZXSpec.Core.Machine;
namespace ZXSpec.Core.Formats;

public enum MediaKind { Archive, Snapshot, Screen, Rom, Replay, Audio, Trainer, HardDisk }
/// <summary>A loaded file of any supported type.</summary>
public sealed class MediaDocument
{
    public string Path { get; init; } = ""; public string Format { get; init; } = ""; public MediaKind Kind { get; init; }
    public MediaContainer? Container { get; init; } public SpectrumMachineState? Snapshot { get; init; } public object? Image { get; init; } public byte[] Raw { get; init; } = Array.Empty<byte>();
}

/// <summary>Single entry point for loading, saving and converting every supported format.</summary>
public static class MediaIO
{
    public static readonly string[] ArchiveFormats = { "tap", "tzx", "trd", "scl", "dsk", "mdr" }; public static readonly string[] SnapshotFormats = { "sna", "z80", "szx" };
    public static readonly string[] AllExtensions = { "tap", "tzx", "sna", "z80", "szx", "trd", "scl", "dsk", "mdr", "rom", "if2", "hdf", "scr", "rzx", "wav", "voc", "pok" };
    public static string ExtensionOf(string path) => System.IO.Path.GetExtension(path).TrimStart('.').ToLowerInvariant();

    /// <summary>Loads a recording with settings of the caller's choice.</summary>
    public static (MediaDocument Document, Audio.AudioRead Read) LoadAudio(string path, Audio.AudioOptions? options) { var d = File.ReadAllBytes(path); var a = Audio.AudioFile.Parse(d); var r = options == null ? Audio.TapeDecoder.Best(a) : Audio.TapeDecoder.Read(a, options); return (FromAudio(r, ExtensionOf(path), path, d), r); }
    static MediaDocument FromAudio(Audio.AudioRead r, string ext, string path, byte[] d) { var c = r.Image.ToContainer(); c.Format = ext.ToUpperInvariant(); return new() { Path = path, Format = ext, Kind = MediaKind.Audio, Container = c, Image = r.Image, Raw = d }; }
    public static MediaDocument Load(string path) => Parse(File.ReadAllBytes(path), ExtensionOf(path), path);
    public static MediaDocument Parse(byte[] d, string ext, string path = "")
    {
        ext = ext.TrimStart('.').ToLowerInvariant(); if (d.Length >= 8) { if (Starts(d, "ZXTape!")) ext = "tzx"; else if (Starts(d, "ZXST")) ext = "szx"; else if (Starts(d, "SINCLAIR")) ext = "scl"; else if (Starts(d, "RZX!")) ext = "rzx"; else if (Starts(d, "RS-IDE")) ext = "hdf"; else if (Starts(d, "EXTENDED CPC") || Starts(d, "MV - CPC")) ext = "dsk"; }
        MediaDocument A(MediaContainer c, object i) => new() { Path = path, Format = ext, Kind = MediaKind.Archive, Container = c, Image = i, Raw = d };
        switch (ext)
        {
            case "tap": { var i = TapImage.Parse(d); return A(i.ToContainer(), i); } case "tzx": { var i = TzxImage.Parse(d); return A(i.ToContainer(), i); } case "trd": { var i = TrdImage.Parse(d); return A(i.ToContainer(), i); }
            case "scl": { var i = TrdImage.ParseScl(d); var c = i.ToContainer(); c.Format = "SCL"; return A(c, i); } case "dsk": { var i = DskImage.Parse(d); return A(i.ToContainer(), i); } case "mdr": { var i = MdrImage.Parse(d); return A(i.ToContainer(), i); }
            case "hdf": { var i = HdfImage.Parse(d); return new() { Path = path, Format = ext, Kind = MediaKind.HardDisk, Container = i.ToContainer(), Image = i, Raw = d }; }
            case "sna": case "z80": case "szx": return new() { Path = path, Format = ext, Kind = MediaKind.Snapshot, Snapshot = ParseSnapshot(d, ext), Raw = d };
            case "scr": return new() { Path = path, Format = ext, Kind = MediaKind.Screen, Image = Graphics.ScreenImage.Parse(d), Raw = d };
            case "rzx": { var i = RzxFile.Parse(d); return new() { Path = path, Format = ext, Kind = MediaKind.Replay, Image = i, Snapshot = i.LoadSnapshot(), Raw = d }; }
            case "rom": case "if2": return new() { Path = path, Format = ext, Kind = MediaKind.Rom, Image = d, Raw = d };
            case "wav": case "voc": return FromAudio(Audio.TapeDecoder.Read(Audio.AudioFile.Parse(d)), ext, path, d);
            case "pok": return new() { Path = path, Format = ext, Kind = MediaKind.Trainer, Image = PokFile.Parse(Compat.Latin1.GetString(d)), Raw = d };
        }
        throw new MediaFormatException($"'.{ext}' is not a supported format.");
    }
    static bool Starts(byte[] d, string s) { if (d.Length < s.Length) return false; for (int i = 0; i < s.Length; i++) if (d[i] != s[i]) return false; return true; }
    public static SpectrumMachineState ParseSnapshot(byte[] d, string ext) => ext switch { "sna" => SnaFormat.Parse(d), "z80" => Z80Format.Parse(d), "szx" => SzxFormat.Parse(d), _ => throw new MediaFormatException($"'{ext}' is not a snapshot format.") };
    public static byte[] WriteSnapshot(SpectrumMachineState s, string ext) => ext switch { "sna" => SnaFormat.Write(s), "z80" => Z80Format.Write(s), "szx" => SzxFormat.Write(s), _ => throw new MediaFormatException($"'{ext}' is not a snapshot format.") };
    public static byte[] WriteArchive(MediaContainer c, string ext, double audioSpeed = 1) => ext switch
    {
        "tap" => TapImage.FromContainer(c).ToBytes(), "tzx" => TzxImage.FromContainer(c).ToBytes(), "trd" => TrdImage.FromContainer(c).ToBytes(), "scl" => TrdImage.FromContainer(c).ToScl(), "dsk" => DskImage.FromContainer(c).ToBytes(), "mdr" => MdrImage.FromContainer(c).ToBytes(),
        "wav" => Audio.TapeEncoder.ToAudio(TzxImage.FromContainer(c), audioSpeed).ToWav(), "voc" => Audio.TapeEncoder.ToAudio(TzxImage.FromContainer(c), audioSpeed).ToVoc(), _ => throw new MediaFormatException($"Cannot write a file archive as '.{ext}'.")
    };

    /// <summary>
    /// Converts one document to another format. Snapshots become a self-loading set of CODE blocks when written to tape or
    /// disk; a tape or disk becomes a snapshot when it holds a CODE block (the last RANDOMIZE USR address is used as PC).
    /// </summary>
    public static byte[] Convert(MediaDocument doc, string ext, double audioSpeed = 1)
    {
        ext = ext.TrimStart('.').ToLowerInvariant(); bool toSnap = SnapshotFormats.Contains(ext);
        if (ext == "scr") { var s = doc.Snapshot?.GetScreen() ?? doc.Container?.Files.FirstOrDefault(f => f.IsScreen || f.Type == MediaFileType.Headerless && f.Data.Length == 6912)?.Data ?? (doc.Image as Graphics.ScreenImage)?.ToBytes(); return s ?? throw new MediaFormatException("No loading screen was found in this file."); }
        if (doc.Snapshot != null) return toSnap ? WriteSnapshot(doc.Snapshot, ext) : WriteArchive(SnapshotConverter.ToTape(doc.Snapshot, System.IO.Path.GetFileNameWithoutExtension(doc.Path)), ext, audioSpeed);
        if (doc.Container != null) return toSnap ? WriteSnapshot(SnapshotConverter.FromTape(doc.Container), ext) : doc.Image is TapImage t && ext == "tzx" ? TzxImage.FromTap(t).ToBytes() : doc.Image is TzxImage z && ext is "wav" ? Audio.TapeEncoder.ToAudio(z, audioSpeed).ToWav() : WriteArchive(doc.Container, ext, audioSpeed);
        if (doc.Image is Graphics.ScreenImage si) return WriteArchive(new MediaContainer("", new[] { MediaFile.Code(System.IO.Path.GetFileNameWithoutExtension(doc.Path), 16384, si.ToBytes()[..6912]) }), ext, audioSpeed);
        throw new MediaFormatException($"A {doc.Format} file cannot be converted to {ext}.");
    }
}

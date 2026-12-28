using System.Security.Cryptography;
using System.Text.Json;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Roms;

public enum RomStatus { Verified, UnknownHash, WrongSize, Missing }
/// <summary>One file found in the user's ROM folder.</summary>
public sealed record RomEntry(string Path, long Size, string Sha256, uint Crc32, KnownRom? Known, RomStatus Status)
{
    public string FileName => System.IO.Path.GetFileName(Path);
    public string Description => Known?.Name ?? (Status == RomStatus.WrongSize ? "Not a 16K/32K/64K ROM image" : "Unrecognised ROM (usable, but not verified)");
}

/// <summary>Finds, verifies and loads user supplied ROM files. Shared by all five programs.</summary>
public sealed class RomRepository
{
    readonly List<RomEntry> _entries = new();
    readonly Dictionary<SpectrumModel, string> _overrides = new();
    public string Directory { get; }
    public IReadOnlyList<RomEntry> Entries => _entries;

    public RomRepository(string directory, IDictionary<SpectrumModel, string>? overrides = null)
    {
        Directory = directory;
        if (overrides != null) foreach (var (k, v) in overrides) _overrides[k] = v;
        Rescan();
    }

    public void Rescan()
    {
        _entries.Clear();
        if (!System.IO.Directory.Exists(Directory)) return;
        foreach (var f in System.IO.Directory.EnumerateFiles(Directory).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            var len = new FileInfo(f).Length;
            if (len is 16384 or 32768 or 65536) _entries.Add(Inspect(f));
        }
    }
    public static RomEntry Inspect(string path)
    {
        if (!File.Exists(path)) return new RomEntry(path, 0, "", 0, null, RomStatus.Missing);
        var data = File.ReadAllBytes(path); var sha = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(); var known = RomCatalog.FindBySha256(sha);
        var st = known != null ? RomStatus.Verified : data.Length is 16384 or 32768 or 65536 ? RomStatus.UnknownHash : RomStatus.WrongSize;
        return new RomEntry(path, data.Length, sha, Crc32.Compute(data), known, st);
    }
    public void SetOverride(SpectrumModel m, string? path) { if (path == null) _overrides.Remove(m); else _overrides[m] = path; }

    /// <summary>Best ROM for a model: explicit choice, then verified file, then any file of the right size whose name mentions the model.</summary>
    public RomEntry? Find(SpectrumModel model)
    {
        if (_overrides.TryGetValue(model, out var o) && File.Exists(o)) return Inspect(o);
        var v = _entries.Where(e => e.Known != null && e.Known.Models.Contains(model)).OrderBy(e => Array.IndexOf(e.Known!.Models, model) + (e.Known.Official ? 0 : 10)).FirstOrDefault();
        if (v != null) return v;
        var p = HardwareProfile.Get(model);
        return _entries.FirstOrDefault(e => e.Status == RomStatus.UnknownHash && e.Size == p.RomKb * 1024 && e.FileName.Contains(p.Id.TrimEnd('k'), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Loads the ROM banks for a model into a machine. Returns false if no suitable ROM is available.</summary>
    public bool TryLoad(Machine.SpectrumMachineState machine)
    {
        var e = Find(machine.Profile.Model); if (e == null) return false;
        var d = File.ReadAllBytes(e.Path);
        for (int i = 0; i < 4 && (i + 1) * 0x4000 <= d.Length; i++) Array.Copy(d, i * 0x4000, machine.Roms[i], 0, 0x4000);
        return true;
    }
}

/// <summary>Standard CRC-32 (IEEE 802.3).</summary>
public static class Crc32
{
    static readonly uint[] T = Enumerable.Range(0, 256).Select(i => { uint c = (uint)i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; return c; }).ToArray();
    public static uint Compute(ReadOnlySpan<byte> d) { uint c = ~0u; foreach (var b in d) c = T[(c ^ b) & 255] ^ c >> 8; return ~c; }
}

/// <summary>Settings file shared by every program in the suite (%APPDATA%\ZXSpecSuite\settings.json).</summary>
public sealed class SuiteSettings
{
    public string RomDirectory { get; set; } = "";
    public Dictionary<string, string> RomOverrides { get; set; } = new();
    public string EmulatorPath { get; set; } = "";
    /// <summary>Command line for the emulator. {file} is replaced with the built file and {model} with the model id.</summary>
    public string EmulatorArguments { get; set; } = "\"{file}\"";
    public string DefaultModel { get; set; } = "48k";
    public List<string> RecentFiles { get; set; } = new();

    public static string DefaultFolder => Environment.GetEnvironmentVariable("ZXSPEC_HOME") is { Length: > 0 } h ? h
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZXSpecSuite");
    public static string FilePath => Path.Combine(DefaultFolder, "settings.json");
    public string EffectiveRomDirectory => RomDirectory.Length > 0 ? RomDirectory : Path.Combine(DefaultFolder, "roms");

    public static SuiteSettings Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<SuiteSettings>(File.ReadAllText(FilePath)) ?? new(); } catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
        return new();
    }
    public void Save() { System.IO.Directory.CreateDirectory(DefaultFolder); File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
    public RomRepository OpenRepository(string? overrideDirectory = null)
    {
        var o = new Dictionary<SpectrumModel, string>();
        foreach (var (k, v) in RomOverrides) if (Enum.TryParse<SpectrumModel>(k, out var m)) o[m] = v;
        return new RomRepository(overrideDirectory ?? EffectiveRomDirectory, o);
    }

    /// <summary>Starts the configured emulator (Fuse, SpecEmu, ZXSpin, ZEsarUX ...) with a file.</summary>
    public void LaunchEmulator(string file, string modelId)
    {
        if (EmulatorPath.Length == 0 || !File.Exists(EmulatorPath)) throw new FileNotFoundException("No emulator is configured. Set one in Settings, or with --emulator on the command line.");
        var args = EmulatorArguments.Replace("{file}", Path.GetFullPath(file)).Replace("{model}", modelId);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(EmulatorPath, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(EmulatorPath)! });
    }
}

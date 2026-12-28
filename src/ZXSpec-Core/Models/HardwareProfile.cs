namespace ZXSpec.Core.Models;

/// <summary>The seven official Sinclair/Amstrad Spectrum models.</summary>
public enum SpectrumModel { Spectrum16K, Spectrum48K, Spectrum128K, Plus2, Plus2A, Plus2B, Plus3 }

/// <summary>Immutable description of one Spectrum model: memory, paging, timing and peripherals.</summary>
public sealed record HardwareProfile
{
    public required SpectrumModel Model { get; init; }
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required int RamKb { get; init; }
    public required int RomKb { get; init; }
    public required int DefaultOrg { get; init; }
    public required int RamTop { get; init; }
    public required int TStatesPerLine { get; init; }
    public required int TStatesPerFrame { get; init; }
    public required int FirstContendedTState { get; init; }
    public required int CpuHz { get; init; }
    public required int[] ContentionPattern { get; init; }
    public required int[] ContendedBanks { get; init; }
    public bool HasPort7FFD { get; init; }
    public bool HasPort1FFD { get; init; }
    public bool HasAy { get; init; }
    public bool HasFloppy { get; init; }
    public bool AmstradAsic => HasPort1FFD;
    public int RomCount => RomKb / 16;
    /// <summary>ROM number holding 48K BASIC on this model.</summary>
    public int BasicRom => RomCount - 1;
    /// <summary>First free byte above the user defined graphics area start (UDG 'A').</summary>
    public int UdgBase => Model == SpectrumModel.Spectrum16K ? 32600 : 65368;

    static readonly int[] UlaPattern = { 6, 5, 4, 3, 2, 1, 0, 0 };
    static readonly int[] AsicPattern = { 1, 0, 7, 6, 5, 4, 3, 2 };

    static HardwareProfile Make48(SpectrumModel m, string id, string name, int ram, int org, int top) => new()
    {
        Model = m, Id = id, DisplayName = name, RamKb = ram, RomKb = 16, DefaultOrg = org, RamTop = top,
        TStatesPerLine = 224, TStatesPerFrame = 69888, FirstContendedTState = 14335, CpuHz = 3500000,
        ContentionPattern = UlaPattern, ContendedBanks = new[] { 5 }
    };
    static HardwareProfile Make128(SpectrumModel m, string id, string name) => new()
    {
        Model = m, Id = id, DisplayName = name, RamKb = 128, RomKb = 32, DefaultOrg = 0x8000, RamTop = 0xFFFF,
        TStatesPerLine = 228, TStatesPerFrame = 70908, FirstContendedTState = 14361, CpuHz = 3546900,
        ContentionPattern = UlaPattern, ContendedBanks = new[] { 1, 3, 5, 7 }, HasPort7FFD = true, HasAy = true
    };
    static HardwareProfile MakePlus(SpectrumModel m, string id, string name, bool disk) => new()
    {
        Model = m, Id = id, DisplayName = name, RamKb = 128, RomKb = 64, DefaultOrg = 0x8000, RamTop = 0xFFFF,
        TStatesPerLine = 228, TStatesPerFrame = 70908, FirstContendedTState = 14365, CpuHz = 3546900,
        ContentionPattern = AsicPattern, ContendedBanks = new[] { 4, 5, 6, 7 },
        HasPort7FFD = true, HasPort1FFD = true, HasAy = true, HasFloppy = disk
    };

    public static IReadOnlyList<HardwareProfile> All { get; } = new[]
    {
        Make48(SpectrumModel.Spectrum16K, "16k", "ZX Spectrum 16K", 16, 0x6000, 0x7FFF),
        Make48(SpectrumModel.Spectrum48K, "48k", "ZX Spectrum 48K / 48K+", 48, 0x8000, 0xFFFF),
        Make128(SpectrumModel.Spectrum128K, "128k", "ZX Spectrum 128K (Toastrack)"),
        Make128(SpectrumModel.Plus2, "plus2", "ZX Spectrum +2 (grey)"),
        MakePlus(SpectrumModel.Plus2A, "plus2a", "ZX Spectrum +2A (black)", false),
        MakePlus(SpectrumModel.Plus2B, "plus2b", "ZX Spectrum +2B (black)", false),
        MakePlus(SpectrumModel.Plus3, "plus3", "ZX Spectrum +3 (disk)", true)
    };

    public static HardwareProfile Get(SpectrumModel m) => All.First(p => p.Model == m);

    /// <summary>Finds a profile from a command line style id such as 48k, 128k, plus2, +2a or +3.</summary>
    public static HardwareProfile Parse(string id)
    {
        var k = id.Trim().ToLowerInvariant().Replace("+", "plus");
        if (k is "16" or "48" or "128") k += "k";
        return All.FirstOrDefault(p => p.Id == k)
            ?? throw new ArgumentException($"Unknown model '{id}'. Use 16k, 48k, 128k, plus2, plus2a, plus2b or plus3.");
    }

    public bool IsBankContended(int bank) => Array.IndexOf(ContendedBanks, bank) >= 0;

    /// <summary>True if an address is ULA contended with the given bank paged at $C000.</summary>
    public bool IsAddressContended(int address, int bankAtC000 = 0) => (address >> 14) switch
    {
        0 => false,
        1 => IsBankContended(5),
        2 => HasPort7FFD && IsBankContended(2),
        _ => HasPort7FFD && IsBankContended(bankAtC000)
    };

    /// <summary>Wait states the ULA/ASIC inserts for a contended access at a given T-state in the frame.</summary>
    public int ContentionDelay(int tstate)
    {
        int t = tstate - FirstContendedTState;
        if (t < 0) return 0;
        int line = t / TStatesPerLine;
        if (line >= 192) return 0;
        int col = t % TStatesPerLine;
        return col < 128 ? ContentionPattern[col & 7] : 0;
    }
}

/// <summary>Port $7FFD / $1FFD paging rules.</summary>
public static class PagingRules
{
    static readonly int[][] AllRam = { new[] { 0, 1, 2, 3 }, new[] { 4, 5, 6, 7 }, new[] { 4, 5, 6, 3 }, new[] { 4, 7, 6, 3 } };

    /// <summary>Result: for each 16K slot, a RAM bank number (0-7) or ROM number + 8.</summary>
    public static int[] Resolve(HardwareProfile p, byte port7FFD, byte port1FFD)
    {
        if (!p.HasPort7FFD) return new[] { 8, 5, 2, 0 };
        if (p.HasPort1FFD && (port1FFD & 1) != 0) return (int[])AllRam[(port1FFD >> 1) & 3].Clone();
        int rom = (port7FFD >> 4) & 1;
        if (p.HasPort1FFD) rom |= (port1FFD >> 1) & 2;
        return new[] { 8 + rom, 5, 2, port7FFD & 7 };
    }
    public static bool Is7FFD(HardwareProfile p, int port) =>
        p.HasPort7FFD && (p.HasPort1FFD ? (port & 0xC002) == 0x4000 : (port & 0x8002) == 0);
    public static bool Is1FFD(HardwareProfile p, int port) => p.HasPort1FFD && (port & 0xF002) == 0x1000;
}

using System.Runtime.CompilerServices;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
using ZXSpec.Core.Roms;
namespace ZXSpec.Core.Tests;

/// <summary>A test that needs the developer's own ROM files. It is reported as skipped when they are absent.</summary>
public sealed class RomFactAttribute : Xunit.FactAttribute { public RomFactAttribute() { if (!Support.HaveRoms) Skip = "Needs ROM files in _dev_roms (not distributed)."; } }
public sealed class RomTheoryAttribute : Xunit.TheoryAttribute { public RomTheoryAttribute() { if (!Support.HaveRoms) Skip = "Needs ROM files in _dev_roms (not distributed)."; } }

public static class Support
{
    public static string Root([CallerFilePath] string p = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(p)!, "..", ".."));
    public static readonly RomRepository Roms = new(Path.Combine(Root(), "_dev_roms"));
    public static bool HaveRoms => Roms.Entries.Count(e => e.Status == RomStatus.Verified) >= 4;
    public static SpectrumMachine Boot(SpectrumModel m) { var s = new SpectrumMachineState(m); Roms.TryLoad(s); var k = new SpectrumMachine(s); k.Reset(); return k; }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<SpectrumModel, SpectrumMachineState> Booted = new();
    /// <summary>A machine that has already reached its start-up prompt or menu (booted once, then cloned).</summary>
    public static SpectrumMachine Ready(SpectrumModel m) => new(Booted.GetOrAdd(m, x => { var k = Boot(x); k.RunFrames(k.Profile.HasPort1FFD ? 220 : k.Profile.HasPort7FFD ? 150 : 100); return k.State; }).Clone()) { ModelContention = false };
    public static byte[] Noise(int n, int seed = 1) { var b = new byte[n]; new Random(seed).NextBytes(b); return b; }
    public static DirectoryInfo TempFolder() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "zxspec-" + Guid.NewGuid().ToString("N")));
    /// <summary>A machine with recognisable content everywhere.</summary>
    public static SpectrumMachineState Filled(SpectrumModel m)
    {
        var s = new SpectrumMachineState(m); for (int i = 0; i < 8; i++) Noise(0x4000, i + 1).CopyTo(s.Banks[i], 0); Array.Clear(s.Banks[2], 100, 3000); Compat.Fill(s.Banks[5], (byte)0xED, 7000, 9);
        var r = s.Regs; r.AF = 0x1234; r.BC = 0x5678; r.DE = 0x9ABC; r.HL = 0xDEF0; r.AFx = 0x1122; r.BCx = 0x3344; r.DEx = 0x5566; r.HLx = 0x7788; r.IX = 0x99AA; r.IY = 0x5C3A; r.SP = 0x9000; r.PC = 0x8123; r.I = 0x3F; r.R = 0x85; r.IM = 1; r.IFF1 = r.IFF2 = true; s.Border = 3; if (s.Profile.HasPort7FFD) s.Port7FFD = 0x14; if (s.Profile.HasPort1FFD) s.Port1FFD = 4; for (int i = 0; i < 16; i++) s.AyRegisters[i] = (byte)(i * 3); return s;
    }
}

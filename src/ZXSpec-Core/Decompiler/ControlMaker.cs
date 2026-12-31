using ZXSpec.Core.Formats;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
using ZXSpec.Core.Roms;
namespace ZXSpec.Core.Decompiler;

/// <summary>How to run a program while learning which of its bytes are code.</summary>
public sealed record RunOptions { public int Frames { get; init; } = 3000; /// <summary>Keys to press in turn, as typed, for example "s1 ".</summary>
    public string Keys { get; init; } = ""; public bool RandomKeys { get; init; } = true; public int Seed { get; init; } = 1; public Func<int, bool>? Progress { get; init; } }
public sealed record RunResult(HashSet<int> Executed, SpectrumMachineState State, int Frames, List<string> Notes);

/// <summary>
/// Runs a program in the built-in emulator with the user's ROM and records every address that was executed, which finds code that
/// is only reached through calculated jumps. The result can be used as a trace, or written as a control file.
/// </summary>
public static class ControlMaker
{
    /// <summary>Loads the document and runs it. Tapes load through the ROM; snapshots carry on from where they were taken.</summary>
    public static RunResult Run(MediaDocument d, RomRepository roms, HardwareProfile? model, RunOptions o)
    {
        var notes = new List<string>(); SpectrumMachineState st;
        if (d.Snapshot is { } s) { st = s.Clone(); if (!roms.TryLoad(st)) throw new MediaFormatException($"Running the program needs the {st.Profile.DisplayName} ROM. Add it in the ROM Manager."); }
        else if (d.Container is { } c) { st = SnapshotConverter.RunTape(c, roms, (model ?? HardwareProfile.Get(SpectrumModel.Spectrum48K)).Model, 2, d.Image is TapImage t ? t.Blocks : null); notes.Add("Loaded from tape by the ROM"); }
        else throw new MediaFormatException("Only snapshots, tapes and disks can be run.");
        return Run(st, o, notes);
    }
    public static RunResult Run(SpectrumMachineState st, RunOptions o, List<string>? notes = null)
    {
        notes ??= new(); var m = new SpectrumMachine(st) { ExecutionMap = new bool[65536], ModelContention = false }; var rnd = new Random(o.Seed); const string pool = "qwertyuiopasdfghjklzxcvbnm0123456789 \r"; int f = 0, quiet = 0, last = 0, k = 0;
        for (; f < o.Frames; f++)
        {
            // A key is held for 6 frames out of every 12: the user's own keys first, then random ones if wanted.
            int phase = f % 12; if (phase == 0) { m.ReleaseKeys(); if (k < o.Keys.Length) m.PressKey(o.Keys[k++]); else if (o.RandomKeys) { m.PressKey(pool[rnd.Next(pool.Length)]); m.Kempston = (byte)(1 << rnd.Next(5)); } } else if (phase == 6) { m.ReleaseKeys(); m.Kempston = 0; }
            m.RunFrame(); if (o.Progress != null && f % 50 == 0 && !o.Progress(f)) { notes.Add("Stopped early"); break; }
            // Stop when nothing new has run for a while.
            if (f % 250 == 249) { int n = m.ExecutionMap.Count(x => x); quiet = n == last ? quiet + 1 : 0; last = n; if (quiet >= 8 && k >= o.Keys.Length) { notes.Add("Stopped when nothing new was being run"); break; } }
        }
        var set = new HashSet<int>(); for (int a = 0x4000; a < 65536; a++) if (m.ExecutionMap[a]) set.Add(a); notes.Add($"Ran for {f / 50.0:0} seconds of Spectrum time; {set.Count} addresses above the ROM were executed"); return new(set, st, f, notes);
    }
    /// <summary>Turns an analysis into a control file that keeps everything found out about it.</summary>
    public static ControlFile FromAnalysis(Analysis a)
    {
        var c = new ControlFile(); foreach (var r in a.Regions) c.Mark(r.Start, r.Length, r.Type, r.Width, r.Height); foreach (var (k, v) in a.Control.Labels) c.Labels[k] = v; foreach (var (k, v) in a.Control.Titles) c.Titles[k] = v; foreach (var (k, v) in a.Control.Comments) c.Comments[k] = v; return c;
    }
    /// <summary>The control file that sits beside a program: game.ctl or game.tap.ctl for game.tap.</summary>
    public static string? Beside(string path) { if (path.Length == 0) return null; foreach (var p in new[] { Path.ChangeExtension(path, ".ctl"), path + ".ctl" }) if (File.Exists(p)) return p; return null; }
}

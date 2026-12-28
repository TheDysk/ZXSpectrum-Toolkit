using System.CommandLine;
using System.CommandLine.Invocation;
using ZXSpec.Core.Decompiler;
using ZXSpec.Core.Formats;
using ZXSpec.Core.Models;
using ZXSpec.Core.Projects;
using ZXSpec.Core.Roms;

// ZXSpec-DC: command-line Z80 disassembler and BASIC detokenizer. Exit codes: 0 = done, 2 = bad usage or file problem.
var input = new Argument<FileInfo>("input", "Snapshot, tape, disk, ROM, RZX, raw binary (with --org) or .zxproj project");
var model = new Option<string?>("--model", "Hardware profile: 16k, 48k, 128k, plus2, plus2a, plus2b or plus3");
var ctl = new Option<FileInfo?>("--ctl", "Control file marking code, byte, text, word and sprite regions"); var trace = new Option<FileInfo?>("--trace-map", "Execution trace (bitmap or address list), or an .rzx recording to replay (needs your ROM)");
var basicOnly = new Option<bool>("--basic-only", "Only extract BASIC programs"); var sprites = new Option<bool>("--dump-sprites", "Export detected graphics as PNG sheets"); var html = new Option<bool>("--html", "Also write a hyperlinked HTML disassembly"); var saveCtl = new Option<bool>("--save-ctl", "Write the resulting control file");
var entry = new Option<string[]>("--entry", "Extra entry point, decimal or $hex, optionally bank:address (repeatable)"); var org = new Option<string?>("--org", "Load address for raw binary files"); var run = new Option<bool>("--run-tape", "Load tapes in the built-in emulator first, for programs with custom loaders (needs your ROM)");
var output = new Option<DirectoryInfo?>(new[] { "-o", "--output" }, "Output folder (default: a folder named after the input)"); var romDir = new Option<DirectoryInfo?>("--rom-dir", "Folder with your own ROM files");
var root = new RootCommand($"ZXSpec-DC {typeof(ZXSpec.Core.Models.HardwareProfile).Assembly.GetName().Version!.ToString(3)} - turns Spectrum programs back into Z80 source and BASIC listings.") { input }; foreach (var o in new Option[] { model, org, ctl, trace, entry, basicOnly, sprites, html, saveCtl, run, output, romDir }) root.AddOption(o); entry.AllowMultipleArgumentsPerToken = false;
root.SetHandler((InvocationContext c) => c.ExitCode = Run(c.ParseResult)); return await root.InvokeAsync(args);

int Run(System.CommandLine.Parsing.ParseResult p)
{
    T Get<T>(Option<T> o) => p.GetValueForOption(o)!;
    try
    {
        var file = p.GetValueForArgument(input); if (!file.Exists) return Fail($"File not found: {file.FullName}"); var settings = SuiteSettings.Load(); var roms = settings.OpenRepository(Get(romDir)?.FullName); string path = file.FullName; var proj = new ZxProject(); if (file.Extension.Equals(".zxproj", StringComparison.OrdinalIgnoreCase)) { proj = ZxProject.Load(path); if (proj.Binary.Length == 0) return Fail("This project has no binary file to disassemble."); path = Path.Combine(file.DirectoryName!, proj.Binary); }
        string? ctlPath = Get(ctl)?.FullName ?? (proj.ControlFile.Length > 0 ? Path.Combine(file.DirectoryName!, proj.ControlFile) : null), tracePath = Get(trace)?.FullName ?? (proj.TraceMap.Length > 0 ? Path.Combine(file.DirectoryName!, proj.TraceMap) : null); HardwareProfile? hw = Get(model) is { } mm ? HardwareProfile.Parse(mm) : null; string name = Path.GetFileNameWithoutExtension(path); var dir = Get(output)?.FullName ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, name + "-src"); Directory.CreateDirectory(dir); void Save(string n, byte[] d) { File.WriteAllBytes(Path.Combine(dir, n), d); Console.WriteLine($"  {n} ({d.Length} bytes)"); } void Text(string n, string t) => Save(n, new System.Text.UTF8Encoding(false).GetBytes(t));
        Console.WriteLine($"{Path.GetFileName(path)} -> {dir}"); MemoryImage img; string? basic = null;
        if (Get(org) is { } os || !MediaIO.AllExtensions.Contains(MediaIO.ExtensionOf(path))) { if (Get(org) == null) return Fail("Raw binary files need --org."); if (Get(basicOnly)) return Fail("--basic-only needs a tape, disk or snapshot."); img = MemoryImage.FromBinary(File.ReadAllBytes(path), Addr(Get(org)!), hw ?? HardwareProfile.Get(SpectrumModel.Spectrum48K), path); }
        else
        {
            var doc = MediaIO.Load(path); var lists = BasicExtractor.Extract(doc); foreach (var (b, i) in lists.Select((b, i) => (b, i))) { string bn = lists.Count == 1 ? $"{name}.bas" : $"{name}-{i + 1}.bas"; Text(bn, b.Text); foreach (var n in b.Notes) Console.WriteLine($"    note: {n}"); foreach (var (a, d) in b.Poked) Save($"{Path.GetFileNameWithoutExtension(bn)}-poked-{a}.bin", d); basic = (basic == null ? "" : basic + "\n") + b.Text; }
            if (Get(basicOnly)) { if (lists.Count == 0) Console.WriteLine("  No BASIC program was found."); return 0; }
            if (Get(run) && doc.Container != null) { var m = hw ?? HardwareProfile.Get(SpectrumModel.Spectrum48K); var st = SnapshotConverter.RunTape(doc.Container, roms, m.Model, 50, doc.Image is TapImage t ? t.Blocks : null); doc = new MediaDocument { Path = path, Format = doc.Format, Kind = MediaKind.Snapshot, Snapshot = st }; } img = lists.Count == 1 && lists[0].Poked.Count > 0 && (doc.Container?.Files.All(f => f.Type != MediaFileType.Bytes) ?? false) ? FromPoked(lists[0].Poked, hw, path) : MemoryImage.From(doc, hw);
        }
        foreach (var e in (Get(entry) ?? Array.Empty<string>()).Select(Place).Concat(proj.EntryPoints.Select(e => img.At(e)))) img.Entries.Add(e.Bank < 0 ? img.At(e.Address) : e); var control = ctlPath != null ? ControlFile.Parse(File.ReadAllText(ctlPath)) : new ControlFile(); HashSet<int>? map = null; if (tracePath != null) map = Path.GetExtension(tracePath).Equals(".rzx", StringComparison.OrdinalIgnoreCase) ? TraceMap.FromRzx(RzxFile.Parse(File.ReadAllBytes(tracePath)), roms) : TraceMap.Parse(File.ReadAllBytes(tracePath));
        foreach (var n in img.Notes) Console.WriteLine("    note: " + n); var a2 = FlowAnalyzer.Run(img, control, map); var lines = ListingWriter.Build(a2); Text(name + ".asm", ListingWriter.ToAsm(a2, lines));
        if (Get(html)) { Directory.CreateDirectory(Path.Combine(dir, "html")); foreach (var (n, t) in ListingWriter.ToHtml(a2, lines, basic)) Text(Path.Combine("html", n), t); } if (Get(sprites)) { Directory.CreateDirectory(Path.Combine(dir, "sprites")); var sp = ListingWriter.Sprites(a2); foreach (var (r, png) in sp) Save(Path.Combine("sprites", $"{(r.Start.Bank >= 0 ? $"bank{r.Start.Bank}-" : "")}{r.Start.Address:X4}-{r.Width * 8}x{r.Height}.png"), png); if (sp.Count == 0) Console.WriteLine("  No graphics were detected."); }
        if (Get(saveCtl)) { var c = new ControlFile(); foreach (var r in a2.Regions) c.Mark(r.Start, r.Length, r.Type, r.Width, r.Height); foreach (var (k, v) in control.Labels) c.Labels[k] = v; foreach (var (k, v) in control.Titles) c.Titles[k] = v; foreach (var (k, v) in control.Comments) c.Comments[k] = v; Text(name + ".ctl", c.ToString()); }
        Console.WriteLine($"{a2.Code.Count} instructions, {a2.Subroutines.Count} subroutines, {a2.Regions.Where(r => r.Type != RegionType.Code).Sum(r => r.Length)} data bytes, {a2.SelfModifying.Count} self-modified instruction(s)"); return 0;
    }
    catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or MediaFormatException or FormatException or System.Text.Json.JsonException) { return Fail(e.Message); }
}
static MemoryImage FromPoked(List<(int Address, byte[] Data)> p, HardwareProfile? hw, string path) { var m = MemoryImage.FromBinary(p[0].Data, p[0].Address, hw ?? HardwareProfile.Get(SpectrumModel.Spectrum48K), path); foreach (var (a, d) in p.Skip(1)) { m.State.WriteRange(a, d); m.Loaded.Add((m.At(a, 0), d.Length)); m.Entries.Add(m.At(a, 0)); } m.Notes.Add("Machine code recovered from the program's DATA statements"); return m; }
static int Addr(string s) { s = s.Trim(); int v = s.StartsWith('$') ? Convert.ToInt32(s[1..], 16) : s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? Convert.ToInt32(s[2..], 16) : int.TryParse(s, out int d) ? d : -1; return v is >= 0 and <= 65535 ? v : throw new ArgumentException($"'{s}' is not an address"); }
static Loc Place(string s) { int i = s.IndexOf(':'); return i < 0 ? new(-1, Addr(s)) : new(int.Parse(s[..i]), Addr(s[(i + 1)..])); }
static int Fail(string m) { Console.Error.WriteLine("ZXSpec-DC: " + m); return 2; }

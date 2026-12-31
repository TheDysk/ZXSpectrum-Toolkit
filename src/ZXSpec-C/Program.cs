using ZXSpec.Core;
using ZXSpec.Core.Basic;
using ZXSpec.Core.Compiler;
using ZXSpec.Core.Formats;
using ZXSpec.Core.Models;
using ZXSpec.Core.Projects;
using ZXSpec.Core.Roms;

// ZXSpec-C: command-line BASIC to Z80 compiler. Exit codes: 0 = built, 1 = errors in the program, 2 = bad usage or file problem.
var model = new CliOption<string>("--model", "Target hardware: 16k, 48k, 128k, plus2, plus2a, plus2b or plus3");
var org = new CliOption<string>("--org", "Z80 origin address, decimal or $hex");
var format = new CliOption<string>("--format", "Output format: tap, tzx, sna, z80, szx, dsk, trd, scl, mdr, wav, rom or bin (default: from the -o extension, else tap)");
var output = new CliOption<FileInfo>(new[] { "-o", "--output" }, "Output file");
var screen = new CliOption<FileInfo>("--screen", "Loading screen: .scr, .png or .bmp");
var rem = new CliOption<string>("--preserve-rem", "Machine code in REM lines: keep-addr leaves it at its address (default), relocate moves it into the program");
var math = new CliOption<string>("--math", "Number handling: auto, float (always 5-byte) or integer (prefer 16-bit)");
var emitAsm = new CliOption<bool>("--emit-asm", "Also write the commented Z80 assembly source (.asm)");
var map = new CliOption<bool>("--map", "Print memory use, bank allocation and heap report");
var debug = new CliOption<bool>("--debug-checks", "Trap integer overflow and stack exhaustion, allow BREAK and report line numbers");
var brk = new CliOption<bool>("--break", "Allow the BREAK key to stop loops");
var basicOnly = new CliOption<bool>("--basic-only", "Do not compile: write the listing as ordinary Spectrum BASIC"); var noAuto = new CliOption<bool>("--no-autorun", "Do not start by itself after loading: type RUN instead");
var renumber = new CliOption<string>("--renumber", "Do not build: write the listing with new line numbers, given as first,step (for example 10,10)"); var numbers = new CliOption<bool>("--line-numbers", "Do not build: write the listing with labels changed to line numbers");
var border = new CliOption<int?>("--loader-border", "Loader BORDER colour (0-7)"); var paper = new CliOption<int?>("--loader-paper", "Loader PAPER colour (0-7)"); var ink = new CliOption<int?>("--loader-ink", "Loader INK colour (0-7)");
var name = new CliOption<string>("--name", "Program name used on tape (10 characters)");
var run = new CliOption<bool>("--run", "Open the result in the configured emulator"); var emu = new CliOption<FileInfo>("--emulator", "Emulator to use with --run (saved for next time)");
var romDir = new CliOption<DirectoryInfo>("--rom-dir", "Folder with your own ROM files. Compiling never needs them; this checks which are recognised");
var cli = new CommandLine("ZXSpec-C", "compiles Sinclair BASIC to Z80 machine code for every ZX Spectrum model.", "BASIC source (.bas/.txt), a .zxproj project, or a tape, disk or snapshot containing a BASIC program",
    model, org, format, output, screen, rem, math, basicOnly, noAuto, renumber, numbers, emitAsm, map, debug, brk, border, paper, ink, name, run, emu, romDir);
return cli.Parse(args, Console.Out, Console.Error) ?? Run();

int Run()
{
    static T Get<T>(CliOption<T> o) => o.Value!;
    try
    {
        var file = new FileInfo(cli.Input); if (!file.Exists) return Fail($"File not found: {file.FullName}"); var settings = SuiteSettings.Load();
        if (Get(romDir) is { } rd) foreach (var h in HardwareProfile.All) { var e = new RomRepository(rd.FullName).Find(h.Model); Console.WriteLine($"ROM {h.Id,-7} {(e == null ? "not found" : $"{e.FileName}: {e.Description}, {e.Status}")}"); }
        var proj = file.Extension.Equals(".zxproj", StringComparison.OrdinalIgnoreCase) ? ZxProject.Load(file.FullName) : new ZxProject(); var srcPath = proj.Source.Length > 0 ? Path.Combine(file.DirectoryName!, proj.Source) : file.FullName; var dir = Path.GetDirectoryName(Path.GetFullPath(srcPath))!;
        if (Get(renumber) != null || Get(numbers))
        {
            int first = 10, step = 10; if (Get(renumber) is { } rn) { var p = rn.Split(','); if (p.Length != 2 || !int.TryParse(p[0], out first) || !int.TryParse(p[1], out step)) return Fail("--renumber needs two numbers, such as 10,10"); } var text = BasicCompiler.LoadSource(File.ReadAllBytes(srcPath), srcPath); var l = Get(numbers) ? ListingTools.ToLineNumbers(text) : null; if (l is not { Success: false } && Get(renumber) != null) l = ListingTools.Renumber(l?.Text ?? text, first, step);
            foreach (var p in l!.Problems) Console.Error.WriteLine($"{Path.GetFileName(srcPath)}: {(p.IsError ? "error" : "warning")}: line {p.SourceLine}: {p.Message}"); if (!l.Success) return 1; var to = Get(output)?.FullName ?? Path.Combine(dir, Path.GetFileNameWithoutExtension(srcPath) + "-numbered.bas"); if (Path.GetFullPath(to).Equals(Path.GetFullPath(srcPath), StringComparison.OrdinalIgnoreCase)) return Fail("The output would overwrite the source. Use -o to choose another name."); File.WriteAllText(to, l.Text.Replace("\n", Environment.NewLine)); Console.WriteLine($"{Path.GetFileName(to)}: listing"); return 0;
        }
        string fmt = (Get(format) ?? (Get(output) is { } of && of.Extension.Length > 1 ? of.Extension[1..] : proj.Format)).ToLowerInvariant(); if (fmt is "if2") fmt = "rom"; if (fmt is not ("tap" or "tzx" or "sna" or "z80" or "szx" or "dsk" or "trd" or "scl" or "mdr" or "wav" or "rom" or "bin")) return Fail($"Unknown output format '{fmt}'"); string m = Get(model) ?? proj.Model; if (Get(model) == null && proj.Source.Length == 0 && fmt == "dsk") m = "plus3"; HardwareProfile.Parse(m);
        foreach (var (o, v) in new[] { ("--loader-border", Get(border)), ("--loader-paper", Get(paper)), ("--loader-ink", Get(ink)) }) if (v is < 0 or > 7) return Fail($"{o} must be 0 to 7"); byte[]? scr = Get(screen) is { } sf ? BasicParser.ToScreen(File.ReadAllBytes(sf.FullName)) : proj.Screen.Length > 0 ? BasicParser.ToScreen(File.ReadAllBytes(Path.Combine(file.DirectoryName!, proj.Screen))) : null;
        var opt = new CompileOptions
        {
            Model = m, ModelIsExplicit = Get(model) != null, Org = Get(org) is { } os ? ParseAddress(os) : proj.Org, Format = fmt, Screen = scr, DebugChecks = Get(debug) || proj.DebugChecks, BreakChecks = Get(brk) || proj.BreakChecks, Name = Get(name) ?? (proj.Name.Length > 0 ? proj.Name : Path.GetFileNameWithoutExtension(srcPath)),
            PreserveRem = (Get(rem) ?? proj.PreserveRem) switch { "relocate" => RemMode.Relocate, "keep-addr" => RemMode.KeepAddress, var x => throw new ArgumentException($"--preserve-rem must be relocate or keep-addr, not '{x}'") }, Math = (Get(math) ?? proj.Math) switch { "auto" => MathMode.Auto, "float" => MathMode.Float, "integer" or "int" => MathMode.Integer, var x => throw new ArgumentException($"--math must be auto, float or integer, not '{x}'") },
            BasicOnly = Get(basicOnly) || proj.BasicOnly, AutoRun = !Get(noAuto) && !proj.NoAutoRun, LoaderBorder = Get(border) ?? proj.LoaderBorder, LoaderPaper = Get(paper) ?? proj.LoaderPaper, LoaderInk = Get(ink) ?? proj.LoaderInk, Files = f => File.ReadAllBytes(Path.Combine(dir, f))
        };
        var r = BasicCompiler.Compile(BasicCompiler.LoadSource(File.ReadAllBytes(srcPath), srcPath), opt); foreach (var d in r.Diagnostics) { Console.ForegroundColor = d.IsError ? ConsoleColor.Red : ConsoleColor.Yellow; Console.Error.WriteLine($"{Path.GetFileName(srcPath)}: {d}"); Console.ResetColor(); }
        if (!r.Success) { Console.Error.WriteLine($"Not compiled: {r.Diagnostics.Count(d => d.IsError)} error(s)."); return 1; }
        var outPath = Get(output)?.FullName ?? Path.Combine(dir, (proj.Output.Length > 0 ? Path.GetFileNameWithoutExtension(proj.Output) : Path.GetFileNameWithoutExtension(srcPath)) + "." + fmt); if (Path.GetFullPath(outPath).Equals(Path.GetFullPath(srcPath), StringComparison.OrdinalIgnoreCase)) return Fail("The output would overwrite the source. Use -o to choose another name."); File.WriteAllBytes(outPath, r.Output!); Console.WriteLine($"{Path.GetFileName(outPath)}:"); foreach (var l in r.Summary()) Console.WriteLine("  " + l);
        if (Get(emitAsm) && !r.IsBasic) { var a = Path.ChangeExtension(outPath, ".asm"); File.WriteAllText(a, r.Asm); Console.WriteLine($"{Path.GetFileName(a)}: assembly source"); } if (Get(map) && !r.IsBasic) Console.Write(r.MapReport());
        if (Get(emu) is { } ex) { settings.EmulatorPath = ex.FullName; settings.Save(); } if (Get(run)) { settings.LaunchEmulator(outPath, r.Profile.Id); Console.WriteLine($"Started {Path.GetFileName(settings.EmulatorPath)}"); } return 0;
    }
    catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or MediaFormatException or FormatException or System.ComponentModel.Win32Exception) { return Fail(e.Message); }
}
static int ParseAddress(string s) { s = s.Trim(); int v = s.StartsWith('$') ? Convert.ToInt32(s[1..], 16) : s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? Convert.ToInt32(s[2..], 16) : int.TryParse(s, out int d) ? d : -1; return v is >= 0 and <= 65535 ? v : throw new ArgumentException($"'{s}' is not an address"); }
static int Fail(string m) { Console.Error.WriteLine("ZXSpec-C: " + m); return 2; }

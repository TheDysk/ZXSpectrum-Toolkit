using System.CommandLine;
using System.CommandLine.Invocation;
using ZXSpec.Core.Compiler;
using ZXSpec.Core.Formats;
using ZXSpec.Core.Models;
using ZXSpec.Core.Projects;
using ZXSpec.Core.Roms;

// ZXSpec-C: command-line BASIC to Z80 compiler. Exit codes: 0 = built, 1 = errors in the program, 2 = bad usage or file problem.
var input = new Argument<FileInfo>("input", "BASIC source (.bas/.txt), a .zxproj project, or a tape, disk or snapshot containing a BASIC program");
var model = new Option<string?>("--model", "Target hardware: 16k, 48k, 128k, plus2, plus2a, plus2b or plus3");
var org = new Option<string?>("--org", "Z80 origin address, decimal or $hex");
var format = new Option<string?>("--format", "Output format: tap, tzx, sna, z80, szx, dsk, trd, scl, mdr, wav, rom or bin (default: from the -o extension, else tap)");
var output = new Option<FileInfo?>(new[] { "-o", "--output" }, "Output file");
var screen = new Option<FileInfo?>("--screen", "Loading screen: .scr, .png or .bmp");
var rem = new Option<string?>("--preserve-rem", "Machine code in line 0/1 REM: relocate or keep-addr");
var math = new Option<string?>("--math", "Number handling: auto, float (always 5-byte) or integer (prefer 16-bit)");
var emitAsm = new Option<bool>("--emit-asm", "Also write the commented Z80 assembly source (.asm)");
var map = new Option<bool>("--map", "Print memory use, bank allocation and heap report");
var debug = new Option<bool>("--debug-checks", "Trap integer overflow and stack exhaustion, allow BREAK and report line numbers");
var brk = new Option<bool>("--break", "Allow the BREAK key to stop loops");
var border = new Option<int?>("--loader-border", "Loader BORDER colour (0-7)"); var paper = new Option<int?>("--loader-paper", "Loader PAPER colour (0-7)"); var ink = new Option<int?>("--loader-ink", "Loader INK colour (0-7)");
var name = new Option<string?>("--name", "Program name used on tape (10 characters)");
var run = new Option<bool>("--run", "Open the result in the configured emulator"); var emu = new Option<FileInfo?>("--emulator", "Emulator to use with --run (saved for next time)");
var romDir = new Option<DirectoryInfo?>("--rom-dir", "Folder with your own ROM files. Compiling never needs them; this checks which are recognised");
var root = new RootCommand($"ZXSpec-C {typeof(ZXSpec.Core.Models.HardwareProfile).Assembly.GetName().Version!.ToString(3)} - compiles Sinclair BASIC to Z80 machine code for every ZX Spectrum model.") { input };
foreach (var o in new Option[] { model, org, format, output, screen, rem, math, emitAsm, map, debug, brk, border, paper, ink, name, run, emu, romDir }) root.AddOption(o);
root.SetHandler((InvocationContext c) => c.ExitCode = Run(c.ParseResult));
return await root.InvokeAsync(args);

int Run(System.CommandLine.Parsing.ParseResult p)
{
    T Get<T>(Option<T> o) => p.GetValueForOption(o)!;
    try
    {
        var file = p.GetValueForArgument(input); if (!file.Exists) return Fail($"File not found: {file.FullName}"); var settings = SuiteSettings.Load();
        if (Get(romDir) is { } rd) foreach (var h in HardwareProfile.All) { var e = new RomRepository(rd.FullName).Find(h.Model); Console.WriteLine($"ROM {h.Id,-7} {(e == null ? "not found" : $"{e.FileName}: {e.Description}, {e.Status}")}"); }
        var proj = file.Extension.Equals(".zxproj", StringComparison.OrdinalIgnoreCase) ? ZxProject.Load(file.FullName) : new ZxProject(); var srcPath = proj.Source.Length > 0 ? Path.Combine(file.DirectoryName!, proj.Source) : file.FullName; var dir = Path.GetDirectoryName(Path.GetFullPath(srcPath))!;
        string fmt = (Get(format) ?? (Get(output) is { } of && of.Extension.Length > 1 ? of.Extension[1..] : proj.Format)).ToLowerInvariant(); if (fmt is "if2") fmt = "rom"; if (fmt is not ("tap" or "tzx" or "sna" or "z80" or "szx" or "dsk" or "trd" or "scl" or "mdr" or "wav" or "rom" or "bin")) return Fail($"Unknown output format '{fmt}'"); string m = Get(model) ?? proj.Model; if (Get(model) == null && proj.Source.Length == 0 && fmt == "dsk") m = "plus3"; HardwareProfile.Parse(m);
        foreach (var (o, v) in new[] { ("--loader-border", Get(border)), ("--loader-paper", Get(paper)), ("--loader-ink", Get(ink)) }) if (v is < 0 or > 7) return Fail($"{o} must be 0 to 7"); byte[]? scr = Get(screen) is { } sf ? BasicParser.ToScreen(File.ReadAllBytes(sf.FullName)) : proj.Screen.Length > 0 ? BasicParser.ToScreen(File.ReadAllBytes(Path.Combine(file.DirectoryName!, proj.Screen))) : null;
        var opt = new CompileOptions
        {
            Model = m, ModelIsExplicit = Get(model) != null, Org = Get(org) is { } os ? ParseAddress(os) : proj.Org, Format = fmt, Screen = scr, DebugChecks = Get(debug) || proj.DebugChecks, BreakChecks = Get(brk) || proj.BreakChecks, Name = Get(name) ?? (proj.Name.Length > 0 ? proj.Name : Path.GetFileNameWithoutExtension(srcPath)),
            PreserveRem = (Get(rem) ?? proj.PreserveRem) switch { "relocate" => RemMode.Relocate, "keep-addr" => RemMode.KeepAddress, var x => throw new ArgumentException($"--preserve-rem must be relocate or keep-addr, not '{x}'") }, Math = (Get(math) ?? proj.Math) switch { "auto" => MathMode.Auto, "float" => MathMode.Float, "integer" or "int" => MathMode.Integer, var x => throw new ArgumentException($"--math must be auto, float or integer, not '{x}'") },
            LoaderBorder = Get(border) ?? proj.LoaderBorder, LoaderPaper = Get(paper) ?? proj.LoaderPaper, LoaderInk = Get(ink) ?? proj.LoaderInk, Files = f => File.ReadAllBytes(Path.Combine(dir, f))
        };
        var r = BasicCompiler.Compile(BasicCompiler.LoadSource(File.ReadAllBytes(srcPath), srcPath), opt); foreach (var d in r.Diagnostics) { Console.ForegroundColor = d.IsError ? ConsoleColor.Red : ConsoleColor.Yellow; Console.Error.WriteLine($"{Path.GetFileName(srcPath)}: {d}"); Console.ResetColor(); }
        if (!r.Success) { Console.Error.WriteLine($"Not compiled: {r.Diagnostics.Count(d => d.IsError)} error(s)."); return 1; }
        var outPath = Get(output)?.FullName ?? Path.Combine(dir, (proj.Output.Length > 0 ? Path.GetFileNameWithoutExtension(proj.Output) : Path.GetFileNameWithoutExtension(srcPath)) + "." + fmt); if (Path.GetFullPath(outPath).Equals(Path.GetFullPath(srcPath), StringComparison.OrdinalIgnoreCase)) return Fail("The output would overwrite the source. Use -o to choose another name."); File.WriteAllBytes(outPath, r.Output!); Console.WriteLine($"{Path.GetFileName(outPath)}: {r.Code.Length} bytes of code at {r.Org} (${r.Org:X4}) for {r.Profile.DisplayName}");
        if (Get(emitAsm)) { var a = Path.ChangeExtension(outPath, ".asm"); File.WriteAllText(a, r.Asm); Console.WriteLine($"{Path.GetFileName(a)}: assembly source"); } if (Get(map)) Console.Write(r.MapReport());
        if (Get(emu) is { } ex) { settings.EmulatorPath = ex.FullName; settings.Save(); } if (Get(run)) { settings.LaunchEmulator(outPath, r.Profile.Id); Console.WriteLine($"Started {Path.GetFileName(settings.EmulatorPath)}"); } return 0;
    }
    catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or MediaFormatException or FormatException or System.Text.Json.JsonException or System.ComponentModel.Win32Exception) { return Fail(e.Message); }
}
static int ParseAddress(string s) { s = s.Trim(); int v = s.StartsWith('$') ? Convert.ToInt32(s[1..], 16) : s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? Convert.ToInt32(s[2..], 16) : int.TryParse(s, out int d) ? d : -1; return v is >= 0 and <= 65535 ? v : throw new ArgumentException($"'{s}' is not an address"); }
static int Fail(string m) { Console.Error.WriteLine("ZXSpec-C: " + m); return 2; }

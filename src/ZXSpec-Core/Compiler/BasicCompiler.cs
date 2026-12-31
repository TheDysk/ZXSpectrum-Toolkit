using System.Text;
using System.Text.RegularExpressions;
using ZXSpec.Core.Basic;
using ZXSpec.Core.Cpu;
using ZXSpec.Core.Formats;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Compiler;

public enum RemMode { Relocate, KeepAddress }
public sealed record CompileOptions
{
    public string Model { get; init; } = "48k"; public int? Org { get; init; } /// <summary>tap, tzx, sna, z80, szx, dsk, trd, scl, mdr, wav, rom or bin.</summary>
    public string Format { get; init; } = "tap"; public byte[]? Screen { get; init; } /// <summary>Machine code in REM lines: left at its original address, or moved into the compiled program.</summary>
    public RemMode PreserveRem { get; init; } = RemMode.KeepAddress; public bool DebugChecks { get; init; } public bool BreakChecks { get; init; } public MathMode Math { get; init; }
    public string Name { get; init; } = "program"; public int LoaderBorder { get; init; } public int LoaderPaper { get; init; } public int LoaderInk { get; init; } public Func<string, byte[]>? Files { get; init; }
    /// <summary>True when the model was given explicitly and must override #MODEL.</summary>
    public bool ModelIsExplicit { get; init; }
    /// <summary>Do not compile: write the listing as ordinary Spectrum BASIC. Also chosen by a #BASIC_ONLY line.</summary>
    public bool BasicOnly { get; init; }
    /// <summary>The built-in emulator will supply the tape, so a snapshot without one needs no warning.</summary>
    public bool ForPreview { get; init; }
    /// <summary>Start by itself after loading. When false, type RUN.</summary>
    public bool AutoRun { get; init; } = true;
}
public sealed record MemoryUse(string Name, int Bank, int Start, int Length, bool Contended);
public sealed class CompileResult
{
    public bool Success => Output != null; public List<Diagnostic> Diagnostics { get; } = new(); public byte[]? Output { get; set; } public string Extension { get; set; } = ""; public string Asm { get; set; } = ""; public byte[] Code { get; set; } = Array.Empty<byte>(); public int Org { get; set; } public SortedDictionary<int, byte[]> Banks { get; } = new(); public HardwareProfile Profile { get; set; } = HardwareProfile.All[1];
    public Dictionary<string, int> Symbols { get; set; } = new(); public List<MemoryUse> Memory { get; } = new(); public List<string> Optimisations { get; set; } = new(); public MediaContainer? Media { get; set; } public Dictionary<int, int> AsmLineForSource { get; } = new(); public Dictionary<string, string> VariableTypes { get; } = new(); public List<string> RuntimeRoutines { get; } = new(); public int HeapStart, HeapEnd;
    /// <summary>The BASIC in the output: REM lines that were kept, and the loader.</summary>
    /// <summary>CODE files that belong on the tape after the program.</summary>
    public List<MediaFile> Blocks { get; } = new();
    /// <summary>Starts the program from its .szx output, with its CODE files in the tape deck.</summary>
    public SpectrumMachine Preview(Roms.RomRepository roms)
    {
        var st = SzxFormat.Parse(Output!); st.Profile = Profile; if (!roms.TryLoad(st)) throw new MediaFormatException($"The preview needs your {Profile.DisplayName} ROM. Add your ROM folder under Tools, ROM Manager."); var m = new SpectrumMachine(st);
        if (Blocks.Count > 0) { var c = new MediaContainer(); c.Files.AddRange(Blocks.Select(b => b.Clone())); foreach (var b in TapImage.FromContainer(c).Blocks) m.Tape.Add(b.ToRaw()); } return m;
    }
    public byte[] BasicImage { get; set; } = Array.Empty<byte>(); internal int AutoLine = 10; internal string? Conflict; internal bool Tight; internal string Blocker = "";
    /// <summary>True when the output is ordinary BASIC rather than machine code.</summary>
    public bool IsBasic { get; set; } public int BasicLines { get; set; }
    static string Size(long n) => $"{n:N0} bytes ({(n / 1024.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}K)";
    /// <summary>The result in a few plain lines: what was made, how big it is and how much memory is left.</summary>
    public List<string> Summary()
    {
        var l = new List<string>(); if (IsBasic) { l.Add($"{BasicLines} lines of BASIC, not compiled, for {Profile.DisplayName}"); l.Add($"Program: {Size(Code.Length)} at 23755"); }
        else { l.Add($"Compiled {BasicLines} lines for {Profile.DisplayName}"); l.Add($"Machine code: {Size(Code.Length)} at {Org}-{Org + Code.Length - 1}"); l.Add($"Variables: {Size(HeapStart - Org - Code.Length)}, made when the program runs"); foreach (var (b, d) in Banks) l.Add($"Bank {b}: {Size(d.Length)}"); l.Add($"Free for strings and arrays: {Size(HeapEnd - HeapStart)}"); }
        if (Output != null) l.Add($"File: {Size(Output.Length)}"); return l;
    }
    /// <summary>Printable report for --map and the IDE.</summary>
    public string MapReport()
    {
        var s = new StringBuilder(); s.AppendLine($"Memory map for {Profile.DisplayName}"); foreach (var m in Memory) s.AppendLine($"  {(m.Bank >= 0 ? $"bank {m.Bank}" : "main  ")}  ${m.Start:X4}-${m.Start + Math.Max(1, m.Length) - 1:X4}  {m.Length,6} bytes  {m.Name}{(m.Contended ? "  [contended]" : "")}"); s.AppendLine("Bank use:"); foreach (var (b, d) in Banks) s.AppendLine($"  bank {b}: {d.Length} of 16384 bytes"); if (Banks.Count == 0) s.AppendLine("  no paged banks used"); s.AppendLine("Runtime routines linked: " + (RuntimeRoutines.Count == 0 ? "none" : string.Join(", ", RuntimeRoutines))); if (VariableTypes.Count > 0) s.AppendLine("Variables: " + string.Join(", ", VariableTypes.Select(v => $"{v.Key}={v.Value}"))); foreach (var o in Optimisations) s.AppendLine("Optimised: " + o); return s.ToString();
    }
}

/// <summary>Front door of the compiler: source text or tokenised BASIC in, ready-to-run Spectrum file out.</summary>
public static class BasicCompiler
{
    /// <summary>Turns an input file (text, or a tape/disk/snapshot containing BASIC) into source text.</summary>
    public static string LoadSource(byte[] data, string path)
    {
        var ext = MediaIO.ExtensionOf(path); if (!MediaIO.AllExtensions.Contains(ext)) return Encoding.UTF8.GetString(data).TrimStart('\uFEFF');
        var d = MediaIO.Parse(data, ext, path); var p = d.Container?.Files.FirstOrDefault(f => f.Type == MediaFileType.Program); byte[]? prog = p?.Data[..Math.Min(p.Data.Length, p.ProgramLength == 0 ? p.Data.Length : p.ProgramLength)]; if (d.Snapshot != null) prog = BasicFromSnapshot(d.Snapshot); if (prog == null || prog.Length == 0) throw new MediaFormatException("No BASIC program was found in this file.");
        return (d.Container != null && Following(d.Container).Count > 0 ? $"#BLOCKS \"{path}\"\n" : "") + ToSource(prog, d.Snapshot?.Profile.HasPort7FFD ?? false);
    }
    /// <summary>The files that a program loads: those after it on a tape or disk.</summary>
    internal static List<MediaFile> Following(MediaContainer c) { int i = c.Files.FindIndex(f => f.Type == MediaFileType.Program); return i < 0 ? c.Files.ToList() : c.Files.Skip(i + 1).ToList(); }
    /// <summary>
    /// Text for a stored program. Machine code in REM lines is written as {0x...}, so that no byte is lost, and #ADDRESS gives the
    /// address of any that does not start the program.
    /// </summary>
    public static string ToSource(byte[] program, bool is128 = false)
    {
        var s = new StringBuilder(); var lines = BasicTokenizer.Split(program, true); var o = new DetokenizeOptions { Is128 = is128 }; int at = EmbeddedCode.Prog; bool lead = true; for (int i = 1; i < lines.Count; i++) if (lines[i].Number <= lines[i - 1].Number) { s.Append("#STORED_ORDER\n"); break; }
        foreach (var l in lines)
        {
            var b = l.Body; bool rem = b.Length > 0 && b[0] == 0xEA; if (!rem) lead = false; bool code = rem && b.Length > 1 && (b.Skip(1).Any(x => x < 32 || x is >= 127 and < 165) || lead && b.Skip(1).Any(x => x >= 165) || b[1] == 32 || b[^1] == 32);
            if (code) { if (!lead) s.Append($"#ADDRESS {at + 5}\n"); s.Append($"{l.Number} REM {{0x{Compat.ToHex(b[1..])}}}\n"); } else s.Append(l.Number).Append(' ').Append(BasicDetokenizer.Line(b, o)).Append('\n'); at += b.Length + 5;
        }
        return s.ToString();
    }
    public static byte[] BasicFromSnapshot(SpectrumMachineState s) { int prog = s.ReadWord(23635), vars = s.ReadWord(23627); return prog >= 23755 && vars > prog && vars - prog < 42000 ? s.ReadRange(prog, vars - prog) : Array.Empty<byte>(); }

    public static CompileResult Compile(string source, CompileOptions o)
    {
        var first = Once(source, o); if (first.Conflict == null && !first.Tight) return first; CompileResult? best = first.Conflict == null ? first : null;
        // CLEAR, a CODE block or a long REM is in the way of the usual address, so look for another.
        int above = (EmbeddedCode.Prog + first.BasicImage.Length + 400 + 15) & ~15; foreach (int org in new[] { above > first.Org ? above : 0, 24576, above }.Distinct().Where(a => a >= Math.Max(0x5E00, above) && a != first.Org))
        {
            var r = Once(source, o, org); if (r.Success && !r.Tight) { best = r; break; } if (r.Success && (best == null || r.HeapEnd - r.HeapStart > best.HeapEnd - best.HeapStart)) best = r;
        }
        if (best == null) { first.Diagnostics.Add(new(true, 0, -1, first.Conflict!)); return first; } if (best != first) best.Diagnostics.Add(new(false, 0, -1, $"The program starts at {best.Org} instead of {first.Org}, to stay clear of {first.Blocker}")); return best;
    }
    static CompileResult Once(string source, CompileOptions o, int? org = null)
    {
        var res = new CompileResult(); try { Run(source, o, res, org); } catch (CompileException e) { res.Diagnostics.Add(new(true, e.SourceLine, -1, e.Message)); } catch (Exception e) when (e is MediaFormatException or FormatException or IOException or UnauthorizedAccessException or ArgumentException or OverflowException) { res.Diagnostics.Add(new(true, 0, -1, e.Message)); } if (res.Diagnostics.Any(d => d.IsError)) { res.Output = null; res.Conflict = null; res.Tight = false; } return res;
    }
    static void Run(string source, CompileOptions o, CompileResult res, int? move)
    {
        if (o.BasicOnly || BasicOnly.IsRequested(source)) { Uncompiled(source, o, res); return; }
        var p = new BasicParser(o.Files).Parse(source); res.Diagnostics.AddRange(p.Diagnostics); if (p.Diagnostics.Any(d => d.IsError)) return; if (p.Lines.Count == 0) throw new CompileException("There is no program to compile"); res.BasicLines = p.Lines.Count(l => l.Stmts.Count > 0); if (p.Break is bool bk) o = o with { BreakChecks = bk }; if (o.DebugChecks) o = o with { BreakChecks = true }; var hw = HardwareProfile.Parse(p.Model != null && !o.ModelIsExplicit ? p.Model : o.Model); res.Profile = hw; bool chosen = (o.Org ?? p.Org) != null; int org = move ?? o.Org ?? p.Org ?? hw.DefaultOrg; if (org is < 0x5E00 or > 0xFF00) throw new CompileException($"Origin {org} is not usable: choose 24064 or higher");
        var fmt = o.Format.ToLowerInvariant(); if (p.BankAsm.Count > 0 || p.Assets.Any(a => a.Bank >= 0)) { if (!hw.HasPort7FFD) throw new CompileException("#BANK needs a 128K model"); if (fmt is "bin" or "rom") throw new CompileException($"The {fmt} format cannot hold paged banks"); }
        var embed = new EmbeddedCode(p); bool above = chosen && embed.Clear.Any(c => c.Address < org); var gen = new CodeGenerator(p, o with { Format = fmt }, hw, res.Diagnostics) { IgnoreClear = above }; foreach (var (l, b) in AsmLabels(p)) if (b < 0) gen.AddAsmLabels(new[] { l }); else gen.AddBankLabel(l, b); string asm = gen.Generate(org, o.Math); res.Asm = asm; res.Optimisations = gen.Optimisations; if (res.Diagnostics.Any(d => d.IsError)) return;
        var a = Z80Assembler.Assemble(asm, null, org, o.Files); var asmLines = asm.Split('\n'); foreach (var e in a.Errors.Take(20)) res.Diagnostics.Add(new(true, UserAsmLine(p, asmLines, e.Line), -1, $"assembly: {e.Message} in '{asmLines[e.Line - 1].Trim()}'")); if (!a.Success) return;
        var (start, code) = a.Flatten(); if (start != org) throw new CompileException("ASM blocks must not change ORG below the program"); res.Org = org; res.Code = code; res.Symbols = a.Symbols; res.HeapStart = a.Symbols["heap_start"]; res.HeapEnd = gen.HeapEnd; int top = hw.Model == SpectrumModel.Spectrum16K ? 0x7FFF : 0xFFFF; for (int b = 0; b < 8; b++) { var d = a.Flatten(b); if (d.Data.Length == 0) continue; if (d.Data.Length > 0x4000) throw new CompileException($"Bank {b} is over-full: {d.Data.Length} bytes"); res.Banks[b] = d.Data; } int need = res.HeapStart; var screen = o.Screen ?? p.Screen; Layout(res, o with { Format = fmt }, gen, hw, screen); if (Blocked(res, gen, embed, above, chosen, hw)) return; if (need > gen.HeapEnd) throw new CompileException($"The program needs memory up to {need}, but only {gen.HeapEnd - 1} is available on {hw.DisplayName}{(gen.HeapEnd == 0xC000 ? " when banks are paged at 49152" : "")}{(hw.RamKb == 16 && need < 65368 ? ". It would fit on a 48K Spectrum" : "")}");
        foreach (Match m in Regex.Matches(asm, @"^rt_\w+(?=:)", RegexOptions.Multiline)) res.RuntimeRoutines.Add(m.Value); Map(res, hw, code.Length, a.Symbols, top); foreach (Match m in Regex.Matches(asm, @"^v_(\w+) EQU \S+ ; (\d+)", RegexOptions.Multiline)) if (!m.Groups[1].Value.EndsWith("_s")) res.VariableTypes[m.Groups[1].Value.Replace("_i", "%")] = m.Groups[2].Value switch { "5" => "FLOAT", "2" => "INTEGER", _ => "BYTE" };
        for (int i = 0; i < asmLines.Length; i++) { var m = Regex.Match(asmLines[i], @"^L(\d+):$"); if (m.Success && int.Parse(m.Groups[1].Value) is var li && li < p.Lines.Count) res.AsmLineForSource.TryAdd(p.Lines[li].Src, i + 1); }
        if (hw.IsAddressContended(org) && hw.RamKb > 16) res.Diagnostics.Add(new(false, 0, -1, $"The program starts at {org} in contended memory and will run slower than at 32768")); foreach (var b in p.BankAsm.Select(b => b.Bank).Distinct()) if (hw.IsBankContended(b)) res.Diagnostics.Add(new(false, p.BankAsm.First(x => x.Bank == b).Src, -1, $"Machine code in bank {b} is contended on {hw.DisplayName}")); foreach (var s in p.Lines.SelectMany(l => l.Stmts).OfType<AsmStmt>()) if (s.Lines.Any(l => Regex.IsMatch(l, @"\bIM\s+2\b", RegexOptions.IgnoreCase)) && hw.IsAddressContended(org) && hw.RamKb > 16) res.Diagnostics.Add(new(false, s.Src, -1, "The interrupt routine is in contended memory, so its timing will vary"));
        Package(res, p, o with { Format = fmt }, hw, asmLines, screen); res.Extension = fmt;
    }
    /// <summary>BASIC-only output: the same options and formats, without compiling.</summary>
    static void Uncompiled(string source, CompileOptions o, CompileResult res)
    {
        var model = source.Replace("\r", "").Split('\n').Select(l => Regex.Match(l.Trim(), @"^#MODEL\s+(\S+)$", RegexOptions.IgnoreCase)).LastOrDefault(m => m.Success)?.Groups[1].Value; var hw = HardwareProfile.Parse(model != null && !o.ModelIsExplicit ? model : o.Model); res.Profile = hw; res.IsBasic = true; var fmt = o.Format.ToLowerInvariant(); if (fmt is "rom" or "bin") throw new CompileException($"A .{fmt} file cannot hold BASIC that is not compiled");
        var f = BasicOnly.Build(source, o.Name, o.AutoRun, hw, res.Diagnostics); if (f == null) return; var blocks = BasicOnly.Blocks(source, o.Files, res.Diagnostics); if (res.Diagnostics.Any(d => d.IsError)) return; res.Blocks.AddRange(blocks); var scr = o.Screen; if (scr == null && Regex.Match(source, @"^\s*#SCREEN\s+(.+?)\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline) is { Success: true } sm) scr = new BasicParser(o.Files).Parse("#SCREEN " + sm.Groups[1].Value).Screen;
        res.Code = f.Data; res.Org = 23755; res.BasicLines = BasicTokenizer.Split(f.Data).Count; res.Extension = fmt; if (fmt is "sna" or "z80" or "szx") { NoTape(res, o); res.Output = MediaIO.WriteSnapshot(BasicOnly.Snapshot(f, hw, scr), fmt); return; }
        var c = new MediaContainer { Label = f.Name }; bool disk = fmt is "dsk" or "trd" or "scl" or "mdr"; if (disk && o.AutoRun) f.Name = fmt switch { "dsk" => "DISK", "mdr" => "run", _ => "boot" }; if (scr != null) { if (disk) res.Diagnostics.Add(new(false, 0, -1, "A loading screen is only added to tapes when the program is not compiled")); else { c.Files.Add(MediaFile.Basic(f.Name, BasicTokenizer.Tokenize("10 BORDER 0: PAPER 0: INK 0: CLS: LOAD \"\"SCREEN$ : LOAD \"\""), 10)); c.Files.Add(MediaFile.Code("screen", 16384, scr)); } } c.Files.Add(f); c.Files.AddRange(blocks); res.Media = c; res.Output = MediaIO.WriteArchive(c, fmt);
    }
    static IEnumerable<(string, int)> AsmLabels(ParsedProgram p) { IEnumerable<string> Of(IEnumerable<string> l) => l.Select(x => Regex.Match(x, @"^\s*(\w+)\s*:")).Where(m => m.Success).Select(m => m.Groups[1].Value.ToLowerInvariant()); foreach (var s in p.Lines.SelectMany(l => l.Stmts).OfType<AsmStmt>()) foreach (var l in Of(s.Lines)) yield return (l, -1); foreach (var b in p.BankAsm) foreach (var l in Of(b.Lines)) yield return (l, b.Bank); }
    static int UserAsmLine(ParsedProgram p, string[] asm, int line) { var t = asm[line - 1].TrimEnd(); foreach (var s in p.Lines.SelectMany(l => l.Stmts).OfType<AsmStmt>()) { int i = s.Lines.FindIndex(l => l.TrimEnd() == t); if (i >= 0) return s.FirstSrc + i; } foreach (var b in p.BankAsm) { int i = b.Lines.FindIndex(l => l.TrimEnd() == t); if (i >= 0) return b.Src + i; } return 0; }
    static void Map(CompileResult r, HardwareProfile hw, int len, Dictionary<string, int> s, int top)
    {
        void Add(string n, int st, int l, int b = -1) { if (l > 0) r.Memory.Add(new(n, b, st, l, b >= 0 ? hw.IsBankContended(b) : hw.IsAddressContended(st))); } Add("Screen", 0x4000, 6912); Add("System variables, loader, workspace and stack", 0x5B00, r.Org - 0x5B00); Add("Program code and tables", r.Org, len); int bss = r.Org + len; Add("Variables", bss, r.HeapStart - bss); Add("Heap (strings and dynamic arrays)", r.HeapStart, r.HeapEnd - r.HeapStart); if (r.HeapEnd == hw.UdgBase) Add("User defined graphics", hw.UdgBase, top + 1 - hw.UdgBase); foreach (var (b, d) in r.Banks) Add($"Paged bank {b}", 0xC000, d.Length, b);
    }

    // ------------------------------------------------------------------ output packaging
    static int ClearAt(CompileResult r, HardwareProfile hw) => Math.Min(r.Org - 1, hw.HasPort7FFD ? 0xBFFF : 0xFFFF);
    /// <summary>Works out what goes in the BASIC program area: the loader, and REM lines that keep their addresses.</summary>
    static void Layout(CompileResult r, CompileOptions o, CodeGenerator gen, HardwareProfile hw, byte[]? screen)
    {
        if (o.Format is "bin" or "rom") return; var dropped = new List<RemLine>(); var loader = o.Format is "sna" or "z80" or "szx" ? null : Loader(r, screen, o, ClearAt(r, hw)); (r.BasicImage, r.AutoLine) = ProgramImage.Build(gen.KeptRems, loader, gen.Embedded.Needs, dropped); foreach (var k in gen.KeptRems.Except(dropped)) gen.Optimisations.Add($"Line {k.Line} REM: {k.Bytes.Length} bytes kept at address {k.Address}");
        foreach (var d in dropped) r.Diagnostics.Add(new(false, d.Src, d.Line, $"The REM at line {d.Line} is left out: there is no room to keep it at address {d.Address}, and nothing seems to use it"));
    }
    /// <summary>Checks the program against memory it must not touch. Returns true, with the reason, when it cannot go here.</summary>
    static bool Blocked(CompileResult r, CodeGenerator gen, EmbeddedCode e, bool above, bool chosen, HardwareProfile hw)
    {
        int size = r.HeapStart - r.Org, floor = EmbeddedCode.Prog + r.BasicImage.Length; void Warn(string m, Stmt? s = null) => r.Diagnostics.Add(new(false, s?.Src ?? 0, s?.Line ?? -1, m));
        bool Stop(string what, string why) { if (chosen) throw new CompileException(why + ". Choose another start address"); r.Conflict = why; r.Blocker = what; return true; }
        if (gen.KeptRems.Count > 0 && floor + 200 > r.Org) return Stop("the REM lines", $"The REM lines and loader reach {floor}, so the program cannot start at {r.Org}");
        foreach (var b in e.Obstacles.Where(b => !(above && b.IsClear)).OrderBy(b => b.Start)) if (b.Start < r.HeapStart && b.End > r.Org - 128) return Stop(b.What, $"The program needs {size:N0} bytes for code and variables, and they do not fit clear of {b.What}: the BASIC part of memory ends at {floor + 400}. Make the program smaller, or give a start address in free memory with #ORG");
        r.Tight = !chosen && r.Symbols.ContainsKey("bs_heap") && r.HeapEnd - r.HeapStart < 1024 && e.Obstacles.Any(b => b.Start == r.HeapEnd); if (r.Tight) r.Blocker = e.Obstacles.First(b => b.Start == r.HeapEnd).What;
        if (above) Warn($"The program starts at {r.Org}, above the address in CLEAR, because you chose it. Check that no machine code is loaded there", e.Clear[0].From); if (e.UnknownClear is { } u) Warn("The address in this CLEAR is only known when the program runs, so the compiler cannot keep below it", u);
        foreach (var (a, s) in e.Poke.Concat(e.Usr).GroupBy(x => x.Address).Select(g => g.First())) { if (a >= r.Org && a < r.HeapStart) Warn($"Address {a} is inside the compiled program ({r.Org}-{r.HeapStart - 1}). Add CLEAR {a - 1} at the start, or move the program with #ORG", s); else if (a >= r.HeapStart && a < r.HeapEnd && r.Symbols.ContainsKey("bs_heap") && e.Clear.Count == 0) Warn($"Strings can grow up to address {a}. Add CLEAR {a - 1} at the start to keep it safe", s); else if (hw.HasPort7FFD && a is >= EmbeddedCode.PrinterBuffer and < EmbeddedCode.PrinterBufferEnd) Warn($"On {hw.DisplayName} address {a} is part of the ROM's paging area, not a free printer buffer", s); }
        if (e.ReadsWorkspace is { } w && e.Calculated != null) Warn("This looks up E_LINE, WORKSP, STKBOT or STKEND. A compiled program does not keep variables there, so machine code cannot be found that way", w); return false;
    }
    static List<string> Loader(CompileResult r, byte[]? screen, CompileOptions o, int clear)
    {
        bool disk = o.Format is "dsk" or "trd" or "scl" or "mdr"; string pre = o.Format is "trd" or "scl" ? "RANDOMIZE USR 15619: REM : " : o.Format == "mdr" ? "*\"m\";1;" : ""; string Load(string n, string kind) => o.Format switch { "trd" or "scl" => $"{pre}LOAD \"{n}\"{kind}", "mdr" => $"LOAD {pre}\"{n}\"{kind}", _ => $"LOAD \"{(disk ? n : "")}\"{kind}" };
        var lines = new List<string>(); bool quiet = screen != null && !disk; lines.Add($"BORDER {o.LoaderBorder}: PAPER {o.LoaderPaper}: INK {o.LoaderInk}: CLEAR {clear}: CLS"); if (quiet) lines.Add("POKE 23739,111"); if (screen != null) lines.Add(Load("screen", "SCREEN$")); lines.Add(Load("code", $"CODE {r.Org}")); if (r.Banks.Count > 0) { foreach (var b in r.Banks.Keys) { lines.Add($"POKE 23388,{16 + b}: OUT 32765,{16 + b}"); lines.Add(Load("bank" + b, "CODE 49152")); } lines.Add("POKE 23388,16: OUT 32765,16"); } if (quiet) lines.Add("POKE 23739,244"); lines.Add("BORDER 7: PAPER 7: INK 0" + /* PRINT ; selects the upper screen, as it is when a BASIC program starts itself. */ (screen == null ? ": CLS : PRINT ;" : "")); lines.Add($"RANDOMIZE USR {r.Org}"); return lines;
    }
    static void Package(CompileResult r, ParsedProgram p, CompileOptions o, HardwareProfile hw, string[] asm, byte[]? screen)
    {
        if (o.Format == "bin") { r.Output = r.Code; return; } if (o.Format == "rom") { r.Output = Cartridge(r, asm); return; } int clear = ClearAt(r, hw); r.Blocks.AddRange(p.Blocks);
        if (o.Format is "sna" or "z80" or "szx")
        {
            NoTape(r, o);
            var m = new SpectrumMachineState(hw); SystemVariables.Initialise(m, clear, r.BasicImage.Length > 0 ? r.BasicImage : null); if (screen != null) m.WriteRange(0x4000, screen); m.WriteRange(r.Org, r.Code); foreach (var (b, d) in r.Banks) d.CopyTo(m.Banks[b], 0);
            // A finished program returns to the ROM's "0 OK" report. The UDG letters are copied from the ROM font by a stub, because the file must not
            // contain ROM data. It goes in the memory for strings, which the program sets up itself, so the printer buffer is left empty.
            m.Regs.SP -= 2; m.WriteWord(m.Regs.SP, 0x1BB0); int stub = r.HeapEnd - r.HeapStart >= 16 ? r.HeapStart : 0x5B00; var z = Z80Assembler.Assemble($" ORG {stub}\n LD HL,$3E08\n LD DE,{hw.UdgBase}\n LD BC,168\n LDIR\n JP {r.Org}").Flatten().Data; m.WriteRange(stub, z); m.Regs.PC = (ushort)stub; r.Output = MediaIO.WriteSnapshot(m, o.Format); return;
        }
        r.Media = BuildMedia(r, p, screen, o); r.Output = MediaIO.WriteArchive(r.Media, o.Format);
    }
    static void NoTape(CompileResult r, CompileOptions o) { if (r.Blocks.Count > 0 && !o.ForPreview) r.Diagnostics.Add(new(false, 0, -1, $"A snapshot has no tape, so the {r.Blocks.Count} file(s) that the program loads are left out. Put them on a tape for it to find")); }
    static MediaContainer BuildMedia(CompileResult r, ParsedProgram p, byte[]? screen, CompileOptions o)
    {
        bool disk = o.Format is "dsk" or "trd" or "scl" or "mdr"; var c = new MediaContainer(); string nm = o.Name.Length > 10 ? o.Name[..10] : o.Name; c.Label = nm; c.Files.Add(MediaFile.Basic(o.Format == "dsk" ? "DISK" : o.Format is "trd" or "scl" ? "boot" : o.Format == "mdr" ? "run" : nm, r.BasicImage, o.AutoRun ? r.AutoLine : -1)); if (screen != null) c.Files.Add(MediaFile.Code(disk ? "screen" : nm, 16384, screen)); c.Files.Add(MediaFile.Code(disk ? "code" : nm, r.Org, r.Code)); foreach (var (b, d) in r.Banks) c.Files.Add(MediaFile.Code(disk ? "bank" + b : nm, 0xC000, d)); foreach (var f in p.Blocks) c.Files.Add(f.Clone()); if (disk && p.Blocks.Count > 0) r.Diagnostics.Add(new(false, 0, -1, $"LOAD in a compiled program reads the tape, so it will not find the {p.Blocks.Count} file(s) copied to this {(o.Format == "mdr" ? "cartridge" : "disk")}. Save a tape instead")); return c;
    }
    static byte[] Cartridge(CompileResult r, string[] asm)
    {
        // An Interface 2 cartridge replaces the BASIC ROM, so nothing in the program may call it.
        for (int i = 0; i < asm.Length; i++) { int c = asm[i].IndexOf(';'); var t = c < 0 ? asm[i] : asm[i][..c]; var m = Regex.Match(t, @"\b(?:CALL|JP)\s+(?:\w+,)?\$([0-3][0-9A-F]{3})\b|\bRST\b|\bLD\s+(?:HL|DE|IX),\$(3[D-F][0-9A-F]{2})\b"); if (!m.Success) continue; int k = i; while (k > 0 && !asm[k].StartsWith("; ")) k--; throw new CompileException($"A cartridge cannot use the BASIC ROM, but this program does ({asm[k].TrimStart(';', ' ')}: {t.Trim()}). Cartridges can use integer maths, PEEK, POKE, IN, OUT, IF, FOR, GO TO, GO SUB, SPRITE, MAP and ASM."); }
        int stub = 24; if (r.Code.Length + 0x100 > 0x4000) throw new CompileException($"The program is {r.Code.Length} bytes, too big for a 16 KB cartridge"); int src = 0x80; var z = Z80Assembler.Assemble($" ORG 0\n DI\n XOR A\n OUT ($FE),A\n LD SP,{r.Org - 1}\n LD HL,{src}\n LD DE,{r.Org}\n LD BC,{r.Code.Length}\n LDIR\n IM 1\n EI\n JP {r.Org}\n DEFS $38-$\n EI\n RETI"); if (!z.Success) throw new CompileException(z.Errors[0].Message); _ = stub; var d = new byte[src + r.Code.Length]; z.Flatten().Data.CopyTo(d, 0); r.Code.CopyTo(d, src); return RomCartridge.Write(d);
    }
}

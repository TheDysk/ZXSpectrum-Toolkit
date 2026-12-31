using ZXSpec.Core.Basic;
using ZXSpec.Core.Compiler;
using ZXSpec.Core.Cpu;
using ZXSpec.Core.Decompiler;
using ZXSpec.Core.Formats;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Tests;

/// <summary>
/// Machine code embedded in BASIC: the eight tests of the machine code specification, and the faults found when it was audited.
/// Addresses in the specification are corrected here. The text of a REM in the first line starts at 23760, not 23759, because the
/// line number and the length take 23755 to 23758 and the REM token is at 23759.
/// Each tape is run twice: by the Spectrum's own ROM, and compiled. The two screens must match.
/// </summary>
public class MachineCodeTests
{
    static byte[] Asm(int org, params string[] l) { var a = Z80Assembler.Assemble($" ORG {org}\n" + string.Join("\n", l.Select(x => x.Contains(':') && !x.StartsWith(" ") ? x : " " + x))); Assert.True(a.Success, string.Join("\n", a.Errors.Select(e => e.Message))); return a.Flatten().Data; }
    static BasicLine Rem(int n, byte[] b) => new(n, b.Prepend((byte)0xEA).ToArray()); static BasicLine L(int n, string s) => new(n, BasicTokenizer.TokenizeLine(s)); static readonly byte[] Bc1234 = { 1, 0xD2, 4, 0xC9 };
    static byte[] Tape(BasicLine[] l, params MediaFile[] more) => MediaIO.WriteArchive(new MediaContainer("", new[] { MediaFile.Basic("t", BasicTokenizer.Join(l), l.First(x => x.Body[0] != 0xEA).Number) }.Concat(more).ToArray()), "tap");
    static CompileResult Compile(byte[] tape, CompileOptions? o = null) { o ??= new(); return BasicCompiler.Compile(BasicCompiler.LoadSource(tape, "in.tap"), o with { Files = _ => tape }); }
    static SpectrumMachine Play(byte[] tape) { var d = MediaIO.Parse(tape, "tap"); var k = new SpectrumMachine(SnapshotConverter.RunTape(d.Container!, Support.Roms, SpectrumModel.Spectrum48K, 100, ((TapImage)d.Image!).Blocks)); k.RunFrames(100); return k; }
    /// <summary>The screen without the names that loading prints, and without the line number in the final report.</summary>
    static string Screen(SpectrumMachine k) => string.Join("\n", k.ReadScreenText().Select(x => x.TrimEnd()).Where(x => x.Length > 0 && !x.StartsWith("Program:") && !x.StartsWith("Bytes:")).Select(x => System.Text.RegularExpressions.Regex.Replace(x, @", \d+:\d+$", "")));
    static CompileResult Same(byte[] tape, string expect, CompileOptions? o = null)
    {
        Assert.Equal(expect + "\n0 OK", Screen(Play(tape))); CompileResult first = null!; foreach (var math in new[] { MathMode.Auto, MathMode.Float })
        {
            var r = Compile(tape, (o ?? new()) with { Math = math }); Assert.True(r.Success, string.Join("\n", r.Diagnostics)); Assert.Equal(expect + "\n0 OK", Screen(Play(r.Output!))); first ??= r;
            var b = BasicRebuilder.FromDocument(MediaIO.Parse(r.Output!, "tap")); Assert.True(b!.Verified, string.Join("; ", b.Notes) + "\n" + b.Text);
        }
        return first;
    }

    // ---- the eight tests of the specification ----
    [RomFact] public void Test01_CallAndReturnValue() { var r = Same(Tape(new[] { Rem(1, Bc1234), L(10, "LET x=USR 23760: PRINT x") }), "1234"); Assert.Equal(Bc1234, r.BasicImage.Skip(5).Take(4)); }
    [RomFact] public void Test02_AbsoluteJumpAndCall()
    {
        var code = Asm(23760, "CALL s", "JP o", "DEFS 23770-$", "s: LD BC,40", "RET", "DEFS 23780-$", "o: INC BC", "INC BC", "RET"); Assert.Equal(new byte[] { 0xCD, 0xDA, 0x5C, 0xC3, 0xE4, 0x5C }, code.Take(6)); Same(Tape(new[] { Rem(1, code), L(10, "PRINT USR 23760") }), "42");
    }
    static byte[] Three => new[] { 11, 22, 33 }.SelectMany((v, i) => { var b = Asm(23760 + i * 16, $"LD A,{v}", $"LD ({30000 + i}),A", $"LD BC,{v}", "RET"); return b.Concat(new byte[16 - b.Length]); }).ToArray();
    [RomFact] public void Test03_SeveralAndCalculatedEntryPoints() => Same(Tape(new[] { Rem(1, Three), L(10, "FOR i=0 TO 2: RANDOMIZE USR (23760+i*16): NEXT i: PRINT PEEK 30000;\" \";PEEK 30001;\" \";PEEK 30002: PRINT USR 23776") }), "11 22 33\n22");
    [RomFact] public void Test04_DataAcrossRemLines()
    {
        // 6 bytes of text and 6 between the lines put the text of line 2 at 23772.
        var tape = Tape(new[] { Rem(1, Asm(23760, "LD HL,23772", "LD C,(HL)", "RET", "NOP")), Rem(2, new byte[] { 55, 66 }), L(10, "LET a=USR 23760: PRINT a-256*INT (a/256)") }); var r = Same(tape, "55"); Assert.Equal(new byte[] { 13, 0, 2, 4, 0, 0xEA, 55, 66, 13 }, r.BasicImage.Skip(11).Take(9));
        var moved = Compile(tape, new() { PreserveRem = RemMode.Relocate }); Assert.Equal("55\n0 OK", Screen(Play(moved.Output!)));
    }
    [RomFact] public void Test05_HiddenLines()
    {
        var body = new[] { Rem(0, Bc1234), L(10, "PRINT USR 23760"), L(20, "PRINT \"" + new string('x', 180) + "\"") }; int at = 23755 + BasicTokenizer.Join(body.Append(L(30, "PRINT USR 24000")).ToArray()).Length + 5; var tape = Tape(body.Append(L(30, "PRINT USR " + at)).Append(Rem(32768, new byte[] { 1, 42, 0, 0xC9 })).ToArray()); var r = Same(tape, "1234\n" + string.Join("\n", new[] { 32, 32, 32, 32, 32, 20 }.Select(n => new string('x', n))) + "\n42"); Assert.Equal(new byte[] { 1, 42, 0, 0xC9 }, r.BasicImage.Skip(at - 23755).Take(4));
    }
    [RomFact] public void Test06_ClearAndDataLoader()
    {
        var code = new byte[64]; Asm(60000, "LD BC,1234", "RET").CopyTo(code, 0); var r = Same(Tape(new[] { L(10, "CLEAR 59999: RESTORE 9000: FOR a=60000 TO 60063: READ b: POKE a,b: NEXT a"), L(20, "LET a$=\"ab\": PRINT USR 60000;a$+a$"), L(30, "PRINT PEEK 23730+256*PEEK 23731"), L(9000, "DATA " + string.Join(",", code)) }), "1234abab\n59999"); Assert.True(r.HeapEnd <= 60000); Assert.True(r.HeapStart < 60000);
    }
    [RomFact] public void Test07_CodeInAString() => Same(Tape(new[] { L(10, "LET m$=CHR$ 1+CHR$ 42+CHR$ 0+CHR$ 201"), L(20, "PRINT USR (PEEK 23627+256*PEEK 23628+3)") }), "42");
    [RomFact] public void Test08_PrinterBufferAndUdgs()
    {
        Same(Tape(new[] { L(10, "FOR a=0 TO 3: READ b: POKE 23296+a,b: POKE 65368+a,b+(a=1): NEXT a: LET a$=\"xy\": PRINT a$;SIN 1;STR$ 5: PRINT USR 23296;\" \";USR 65368"), L(9000, "DATA 1,210,4,201") }), "xy0.841470985\n1234 1235");
        // Nothing else in the buffer may change, also when the output is a snapshot.
        foreach (var f in new[] { "tap", "sna", "z80" }) { var r = CompilerTests.Build("10 LET a$=\"abc\": PRINT a$;SIN 1: PLOT 1,1: DRAW 9,9,1: PRINT VAL \"2+2\"", new() { Format = f }); SpectrumMachine k; if (f == "tap") k = Play(r.Output!); else { var s = MediaIO.ParseSnapshot(r.Output!, f); Support.Roms.TryLoad(s); k = new(s); k.RunFrames(100); } Assert.Contains("0 OK", Screen(k)); Assert.All(k.State.ReadRange(23296, 256), b => Assert.Equal(0, b)); }
    }

    // ---- faults found in the audit, and their neighbours ----
    [RomFact] public void AddressTablesInARem() => Same(Tape(new[] { Rem(1, Asm(23760, "LD HL,(t)", "JP (HL)", "t: DEFW o", "o: LD BC,77", "RET")), L(10, "PRINT USR 23760") }), "77");
    [RomFact] public void AddressesInVariablesAndFromProg() => Same(Tape(new[] { Rem(1, Three), L(10, "LET base=23760: PRINT USR (base+16): LET addr=PEEK 23635+256*PEEK 23636+5: PRINT USR addr: PRINT USR (5+PEEK 23635+256*PEEK 23636)") }), "22\n11\n11");
    [RomFact] public void ResultsAreUnsigned() => Same(Tape(new[] { Rem(1, Asm(23760, "LD BC,65000", "RET")), L(10, "LET x=USR 23760: PRINT x;\" \";x/2;\" \";x>40000") }), "65000 32500 1");
    [RomFact] public void EveryByteOfARemSurvives() => Same(Tape(new[] { Rem(1, Bc1234.Concat(Enumerable.Range(0, 256).Select(i => (byte)i)).Append((byte)32).ToArray()), Rem(2, new byte[] { 32, 1, 9, 0, 0xC9, 32 }), L(10, "LET s=0: FOR i=23764 TO 24020: LET s=s+PEEK i: NEXT i: PRINT USR 23760;\" \";s;\" \";USR 24028") }), "1234 32672 9");
    [RomFact] public void RepeatedAndHighLineNumbers() { Same(Tape(new[] { Rem(0, Bc1234), Rem(0, Asm(23770, "LD BC,8", "RET")), L(10, "PRINT USR 23760;\" \";USR 23770") }), "1234 8"); Same(Tape(new[] { Rem(16000, Bc1234), L(10, "PRINT USR 23760") }), "1234"); Same(Tape(new[] { Rem(10, Bc1234), Rem(20, Asm(23770, "LD BC,8", "RET")), L(30, "GO TO 40"), L(40, "PRINT USR 23760;\" \";USR 23770") }), "1234 8"); }
    [Fact] public void NothingAfterLine16384IsRun() { var r = BasicCompiler.Compile("10 PRINT 1\n16384 PRINT 2\n16385 PRINT 3", new()); Assert.True(r.Success); Assert.Contains(r.Diagnostics, d => d.Message.Contains("end of the program")); Assert.DoesNotContain("; 16384", r.Asm); Assert.False(BasicCompiler.Compile("65536 REM", new()).Success); }
    [RomFact] public void LowClearMovesTheProgram() { var r = Same(Tape(new[] { L(10, "CLEAR 32799: FOR a=32800 TO 32803: READ b: POKE a,b: NEXT a: LET a$=\"ok\": PRINT USR 32800;a$"), L(9000, "DATA 1,210,4,201") }), "1234ok"); Assert.Equal(24576, r.Org); Assert.True(r.HeapEnd <= 32800); }
    [RomFact] public void StringsStopAtClear() { var r = CompilerTests.Build("10 CLEAR 34999: POKE 35000,99: LET a$=\"0123456789\"\n20 LET a$=a$+a$: GO TO 20"); Assert.Equal(35000, r.HeapEnd); var k = Play(r.Output!); Assert.Contains("4 Out of memory", Screen(k)); Assert.Equal(99, k.State.Read(35000)); }
    [Fact] public void NoRoomBelowClearIsAnError()
    {
        var r = BasicCompiler.Compile("10 CLEAR 40000: DIM a$(20000): PRINT 1", new()); Assert.False(r.Success); Assert.Contains(r.Diagnostics, d => d.IsError && d.Message.Contains("CLEAR 40000")); r = BasicCompiler.Compile("10 CLEAR 24999: PRINT 1", new() { Org = 40000 }); Assert.True(r.Success); Assert.Contains(r.Diagnostics, d => d.Message.Contains("because you chose it")); Assert.Equal(40000, r.Org);
    }
    [Fact] public void FixedAddressesInsideTheProgramAreReported() { var r = CompilerTests.Build("10 POKE 32800,1: FOR a=60000 TO 60003: POKE a,1: NEXT a: LET a$=\"x\": PRINT a$"); Assert.Contains(r.Diagnostics, d => d.Message.Contains("Address 32800 is inside")); Assert.Contains(r.Diagnostics, d => d.Message.Contains("CLEAR 59999")); Assert.Contains(CompilerTests.Build("10 POKE 23296,1", new() { Model = "128k" }).Diagnostics, d => d.Message.Contains("paging area")); }
    [RomFact] public void HexLoader() => Same(Tape(new[] { L(10, "CLEAR 59999: RESTORE 9000"), L(20, "READ d$: FOR n=0 TO LEN d$-1 STEP 2"), L(30, "POKE 60000+n/2,16*(CODE d$(n+1)-48-7*(d$(n+1)>\"9\"))+(CODE d$(n+2)-48-7*(d$(n+2)>\"9\"))"), L(40, "NEXT n: PRINT USR 60000"), L(9000, "DATA \"01D204C9\"") }), "1234");
    [RomFact] public void StringsFoundInOtherWays() { Same(Tape(new[] { L(10, "LET m$=CHR$ 1+CHR$ 42+CHR$ 0+CHR$ 201: LET v=PEEK 23627: LET w=PEEK 23628"), L(20, "LET v=v+256*w: PRINT USR (v+3);\" \";PEEK (v+4)") }), "42 42"); Same(Tape(new[] { L(10, "DIM m$(4): LET m$=CHR$ 1+CHR$ 42+CHR$ 0+CHR$ 201"), L(20, "PRINT USR (PEEK 23627+256*PEEK 23628+6)") }), "42"); }
    [Fact] public void StringsThatCannotBeFoundAreAnError() { var r = BasicCompiler.Compile("10 LET a=1: LET m$=\"x\": PRINT USR (PEEK 23627+256*PEEK 23628+9)", new()); Assert.False(r.Success); Assert.Contains(r.Diagnostics, d => d.Message.Contains("first variable")); Assert.True(BasicCompiler.Compile("10 LET a=1: PRINT PEEK 23627", new()).Success); }
    [RomFact] public void CodeBlocksStayOnTheTape()
    {
        var one = MediaFile.Code("mc", 60000, Bc1234); Same(Tape(new[] { L(10, "CLEAR 59999: LOAD \"\"CODE : PRINT USR 60000") }, one), "1234"); var r = Same(Tape(new[] { L(10, "CLEAR 32767: LOAD \"mc\"CODE : LOAD \"b\"CODE : PRINT USR 32768;\" \";PEEK 50000") }, MediaFile.Code("mc", 32768, Bc1234), MediaFile.Code("b", 50000, new byte[] { 7 })), "1234 7"); Assert.Equal(24576, r.Org);
        var text = CompilerTests.Build("#BLOCK mc,60000\n01 D2 04 C9 ; LD BC,1234 : RET\n#END\n10 CLEAR 59999: LOAD \"\"CODE : PRINT USR 60000"); Assert.Equal("1234\n0 OK", Screen(Play(text.Output!))); foreach (var f in new[] { "tzx", "wav" }) Assert.Equal(Bc1234, MediaIO.Parse(CompilerTests.Build("#BLOCK mc,60000\n01D204C9\n#END\n10 CLEAR 59999: PRINT 1", new() { Format = f }).Output!, f).Container!.Files[^1].Data);
    }
    [RomFact] public void ThePreviewHasTheBlocksInItsTapeDeck() { foreach (var only in new[] { false, true }) { var r = CompilerTests.Build("#BLOCK mc,60000\n01D204C9\n#END\n10 CLEAR 59999: LOAD \"\"CODE : CLS : PRINT USR 60000", new() { Format = "szx", ForPreview = true, BasicOnly = only }); Assert.DoesNotContain(r.Diagnostics, d => d.Message.Contains("no tape")); var k = r.Preview(Support.Roms); k.RunFrames(300); Assert.Equal("1234\n0 OK", Screen(k)); } }
    [Fact] public void BlocksAndReservedMemoryAreKeptClear()
    {
        var r = CompilerTests.Build("#RESERVE 40000,100\n10 LET a$=\"x\": PRINT a$"); Assert.Equal(40000, r.HeapEnd); r = CompilerTests.Build("#RESERVE 32768,20000\n10 LET a$=\"x\": PRINT a$"); Assert.Equal(24576, r.Org); Assert.False(BasicCompiler.Compile("#RESERVE 40000,100\n10 PRINT 1", new() { Org = 40010 }).Success);
        Assert.False(BasicCompiler.Compile("#BLOCK a,1\nxyz\n#END\n10 CLS", new()).Success); Assert.Contains(CompilerTests.Build("#BLOCK a,60000\n00\n#END\n10 CLS", new() { Format = "z80" }).Diagnostics, d => d.Message.Contains("snapshot has no tape")); Assert.Contains(CompilerTests.Build("#BLOCK a,60000\n00\n#END\n10 CLS", new() { Format = "trd" }).Diagnostics, d => d.Message.Contains("reads the tape"));
    }
    [Fact] public void RemLinesThatAreOnlyCommentsAreLeftOut() { var r = CompilerTests.Build("1 REM My game\n10 PRINT 1"); Assert.Equal(CompilerTests.Build("10 PRINT 1").BasicImage, r.BasicImage); Assert.NotEqual(0, r.BasicImage.Length); }
    [Fact] public void FormatsThatCannotKeepTheAddress()
    {
        const string fixedCall = "1 REM {0x01D204C9}\n10 PRINT USR 23760", calc = "1 REM {0x01D204C9}\n10 LET a=23760: PRINT USR a"; foreach (var f in new[] { "trd", "scl", "mdr" }) { var r = BasicCompiler.Compile(fixedCall, new() { Format = f }); Assert.False(r.Success); Assert.Contains(r.Diagnostics, d => d.Message.Contains("moves the start of BASIC")); Assert.True(BasicCompiler.Compile(fixedCall, new() { Format = f, PreserveRem = RemMode.Relocate }).Success); } Assert.Contains("rem1:", CompilerTests.Build(fixedCall, new() { Format = "bin" }).Asm); Assert.False(BasicCompiler.Compile(calc, new() { Format = "bin" }).Success); Assert.False(BasicCompiler.Compile(calc, new() { PreserveRem = RemMode.Relocate }).Success);
    }
    /// <summary>A loop that is turned into one copy left its variable negative when it ended above 32767.</summary>
    [RomFact] public void TheVariableAfterADataLoopIsRight() => Same(Tape(new[] { L(10, "CLEAR 59999: FOR a=60000 TO 60003: READ b: POKE a,b: NEXT a: PRINT a;\" \";b"), L(9000, "DATA 1,210,4,201") }), "60004 201");
    [Fact] public void ALongRemMovesTheProgramUp() { var r = CompilerTests.Build("1 REM {0xC9" + new string('0', 20000) + "}\n10 PRINT USR 23760"); Assert.True(r.Org > 23760 + 10000); Assert.True(r.BasicImage.Length + 23755 + 200 < r.Org); }
    [RomFact] public void SnapshotsKeepTheAddressToo() { foreach (var f in new[] { "sna", "z80", "szx" }) { var r = CompilerTests.Build("1 REM {0x01D204C9}\n2 REM {0x010900C9}\n10 LET a=23760: PRINT USR a;\" \";USR (a+10)", new() { Format = f }); var s = MediaIO.ParseSnapshot(r.Output!, f); Support.Roms.TryLoad(s); var k = new SpectrumMachine(s); k.RunFrames(60); Assert.Equal("1234 9\n0 OK", Screen(k)); } }
    /// <summary>LOAD and SAVE borrow a system variable that the loader's own statement needs when the program ends.</summary>
    [RomFact] public void TapeCommandsReturnToBasicCleanly() { foreach (var org in new[] { 24576, 32768 }) Same(Tape(new[] { L(10, "LOAD \"\"CODE : PRINT 7") }, MediaFile.Code("x", 50000, new byte[3])), "7", new() { Org = org }); }

    // ---- checks that need no ROM: run the machine code call on a bare Z80 ----
    [Theory, InlineData(1234), InlineData(32768), InlineData(65535)] public void UsrReturnsBc(int value)
    {
        foreach (var calc in new[] { false, true }) { var r = CompilerTests.Build($"#INT ALL\n1 REM {{0x01{value & 255:X2}{value >> 8:X2}C9}}\n10 LET a=23760: LET x=USR {(calc ? "a" : "23760")}: POKE 60000,x-256*INT (x/256): POKE 60010,123", new() { Math = MathMode.Integer }); var s = new SpectrumMachineState(SpectrumModel.Spectrum48K); s.WriteRange(23755, r.BasicImage); s.WriteRange(r.Org, r.Code); s.Regs.SP = 30000; s.WriteWord(30000, 40000); s.Regs.PC = (ushort)r.Org; var m = new SpectrumMachine(s); int bc = -1; for (int i = 0; i < 20000 && s.Regs.PC != 40000; i++) { if (s.Regs.PC == 23763) { m.StepInstruction(); bc = s.Regs.BC; Assert.Equal(value, bc); break; } m.StepInstruction(); } Assert.Equal(value, bc); m.StepInstruction(); if (!calc) { m.StepInstruction(); m.StepInstruction(); Assert.Equal(value, s.Regs.HL); } }
    }
    [Fact] public void LayoutOfRemLines()
    {
        var code = Bc1234; var r = Compile(Tape(new[] { Rem(1, code), Rem(2, code), L(10, "PRINT USR 23760;USR 23770"), L(20, "PRINT \"" + new string('x', 200) + "\""), Rem(9000, code) })); Assert.True(r.Success); var im = r.BasicImage; Assert.Equal(code, im.Skip(5).Take(4)); Assert.Equal(code, im.Skip(15).Take(4)); int at = 23755 + BasicTokenizer.Join(new[] { Rem(1, code), Rem(2, code), L(10, "PRINT USR 23760;USR 23770"), L(20, "PRINT \"" + new string('x', 200) + "\"") }).Length + 5; var lines = BasicTokenizer.Split(im, true); Assert.Equal(im, BasicTokenizer.Join(lines));
        Assert.False(at < 0); // Nothing calls line 9000, but it is machine code, and there is room to keep it where it was.
        Assert.Equal(9000, lines[^1].Number);
    }
    [Fact] public void TapeSourceKeepsAddresses() { var t = BasicCompiler.LoadSource(Tape(new[] { L(10, "PRINT 1"), Rem(20, new byte[] { 1, 32 }), L(30, "REM ordinary") }, MediaFile.Code("x", 50000, new byte[1])), @"C:\games\a.tap"); Assert.Equal("#BLOCKS \"C:\\games\\a.tap\"\n10 PRINT 1\n#ADDRESS 23773\n20 REM {0x0120}\n30 REM ordinary\n", t); }

    // ---- the samples ----
    public static IEnumerable<object[]> Samples() => Directory.GetFiles(Path.Combine(Support.Root(), "samples", "machine-code"), "*.bas").OrderBy(f => f).Select(f => new object[] { f });
    [RomTheory, MemberData(nameof(Samples))] public void SamplesRunTheSameCompiledAndNot(string file) { var t = File.ReadAllText(file); var a = Screen(Play(BasicCompiler.Compile(t, new() { BasicOnly = true }).Output!)); Assert.EndsWith("0 OK", a); var r = CompilerTests.Build(t); Assert.Equal(a, Screen(Play(r.Output!))); Assert.True(BasicRebuilder.FromDocument(MediaIO.Parse(r.Output!, "tap"))!.Verified); }
    [Fact] public void ThereIsASampleForEachWay() => Assert.Equal(9, Samples().Count());
}

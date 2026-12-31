using ZXSpec.Core.Audio;
using ZXSpec.Core.Compiler;
using ZXSpec.Core.Cpu;
using ZXSpec.Core.Decompiler;
using ZXSpec.Core.Formats;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Tests;

public class ExplainTests
{
    static string Say(params byte[] b) => Explainer.Line(Z80Decoder.Decode(b, 0, 0x8000), null, new(HardwareProfile.Get(SpectrumModel.Spectrum48K), false));
    [Fact] public void EveryInstructionHasWords()
    {
        var bad = new List<string>(); foreach (var p in new[] { Array.Empty<byte>(), new byte[] { 0xCB }, new byte[] { 0xED }, new byte[] { 0xDD }, new byte[] { 0xFD }, new byte[] { 0xDD, 0xCB, 5 } }) for (int o = 0; o < 256; o++) { if (p.Length == 0 && o is 0xCB or 0xED or 0xDD or 0xFD) continue; var i = Z80Decoder.Decode(p.Concat(new byte[] { (byte)o, 5, 0x91, 1, 1 }).ToArray(), 0, 0x8000); var t = Explainer.Line(i, null, new(HardwareProfile.Get(SpectrumModel.Spectrum48K), false)); if ((t.Length == 0 || t.Contains("{"))) bad.Add($"{i.ToText()} -> '{t}'"); } Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
    [Fact] public void Wording()
    {
        Assert.Equal("A = 5", Say(0x3E, 5)); Assert.Equal("A = the byte at HL", Say(0x7E)); Assert.Equal("put A in the byte at HL", Say(0x77)); Assert.Contains("CLS: clear the screen (BASIC: CLS)", Say(0xCD, 0x6B, 0x0D)); Assert.Equal("jump to $9000 (36864) if not zero (not equal)", Say(0xC2, 0, 0x90)); Assert.Equal("compare A with 65 (\"A\")", Say(0xFE, 65)); Assert.Equal("A = 0", Say(0xAF)); Assert.Equal("copy BC bytes from HL to DE", Say(0xED, 0xB0));
    }
    static Analysis Sample(string src, HardwareProfile? p = null) { var r = CompilerTests.Build(src); return FlowAnalyzer.Run(MemoryImage.FromBinary(r.Code, r.Org, p ?? HardwareProfile.Get(SpectrumModel.Spectrum48K), "sample.bin")); }
    [Fact] public void RoutinesAndReport()
    {
        var a = Sample("10 CLS : BORDER 2: PRINT \"HELLO THERE\": BEEP .1,3: PAUSE 5: GO TO 10"); var all = Explainer.Routines(a); var main = all[a.Image.Entries[0]]; Assert.Contains("CLS", main.Basic); Assert.Contains("BEEP x,y", main.Basic); Assert.Contains(main.Lines, l => l.StartsWith("Has 1 loop")); var rep = Explainer.Report(a); Assert.Contains("HELLO THERE", rep); Assert.Contains("Machine code", rep);
        var lines = ListingWriter.Build(a, true); Assert.Contains(lines, l => l.Comment.Contains("clear the screen")); Assert.All(lines.Where(l => l.Type == RegionType.Code && !l.IsHeader), l => Assert.NotEqual("", l.Comment)); var again = Z80Assembler.Assemble(ListingWriter.ToAsm(a, lines)); Assert.True(again.Success);
    }
    [Theory, InlineData(AsmSyntax.Pasmo), InlineData(AsmSyntax.Sjasmplus), InlineData(AsmSyntax.Z88dk)] public void OtherAssemblers(AsmSyntax syntax)
    {
        // SLL, LD A,IXH and the long form of LD (nn),HL would come out differently elsewhere, so they are written as bytes.
        var code = new byte[] { 0xCB, 0x37, 0xDD, 0x7C, 0xED, 0x63, 0, 0x90, 0x21, 1, 0, 0xC9 }; var a = FlowAnalyzer.Run(MemoryImage.FromBinary(code, 0x8000, HardwareProfile.Get(SpectrumModel.Spectrum48K), "x.bin")); var t = ListingWriter.ToAsm(a, ListingWriter.Build(a), syntax, "x")["x.asm"]; Assert.True(t.Contains("DEFB $ED,$63,$00,$90"), t); Assert.Contains("DEFB $CB,$37", t); Assert.Contains("DEFB $DD,$7C", t); Assert.Contains("DEFB $ED,$63,$00,$90", t); Assert.Contains("LD HL,$0001", t); Assert.DoesNotContain("BANK", t); var r = Z80Assembler.Assemble(t); Assert.True(r.Success); Assert.Equal(code, r.Flatten().Data);
    }
    [RomFact] public void RunningFindsCodeBehindCalculatedJumps()
    {
        // The jump at $8003 is calculated, so following the code cannot see $8010.
        var st = new SpectrumMachineState(SpectrumModel.Spectrum48K); SystemVariables.Initialise(st, 30000, null); st.WriteRange(0x8000, new byte[] { 0x21, 0x10, 0x80, 0xE9 }); st.WriteRange(0x8010, new byte[] { 0x3E, 2, 0xD3, 0xFE, 0x18, 0xFA }); st.Regs.PC = 0x8000; var d = MediaIO.Parse(MediaIO.WriteSnapshot(st, "z80"), "z80"); var img = MemoryImage.From(d); Assert.False(FlowAnalyzer.Run(img).Code.ContainsKey(new(-1, 0x8010)));
        var ran = ControlMaker.Run(d, Support.Roms, null, new() { Frames = 60, Keys = "a" }); Assert.Contains(0x8010, ran.Executed); var a = FlowAnalyzer.Run(img, null, ran.Executed); Assert.True(a.Code.ContainsKey(new(-1, 0x8010))); var ctl = ControlFile.Parse(ControlMaker.FromAnalysis(a).ToString()); Assert.True(FlowAnalyzer.Run(img, ctl).Code.ContainsKey(new(-1, 0x8010)));
    }
    [Fact] public void SidecarControlFile() { var dir = Path.Combine(Path.GetTempPath(), "zxctl" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); try { var f = Path.Combine(dir, "game.tap"); Assert.Null(ControlMaker.Beside(f)); File.WriteAllText(f + ".ctl", "c 32768"); Assert.EndsWith("game.tap.ctl", ControlMaker.Beside(f)); File.WriteAllText(Path.Combine(dir, "game.ctl"), "c 32768"); Assert.EndsWith("game.ctl", ControlMaker.Beside(f)); } finally { Directory.Delete(dir, true); } }
}

public class AudioOptionTests
{
    static AudioFile Tape(int size = 300) => TapeEncoder.ToAudio(TzxImage.FromContainer(new MediaContainer("", new[] { MediaFile.Code("DATA", 40000, Enumerable.Range(0, size).Select(i => (byte)(i * 7)).ToArray()) })), 1);
    [Fact] public void BlocksAreStamped() { var r = TapeDecoder.Read(Tape()); Assert.Equal(2, r.Blocks.Count); Assert.Equal(0, r.Errors); Assert.Contains("Header: DATA", r.Blocks[0].Text); Assert.Matches(@"^\[00:0\d\.\d{3}\]$", r.Blocks[1].Stamp); Assert.True(r.Blocks[1].Seconds > 3); }
    [Theory, InlineData(true, null), InlineData(false, 128), InlineData(true, 128)] public void OtherSettingsRead(bool invert, int? level) => Assert.Equal(0, TapeDecoder.Read(Tape(), new() { Invert = invert, Level = level, Hysteresis = .2 }).Errors);
    [Fact] public void DamageIsReported() { var a = Tape(); int at = (int)((TapeDecoder.Read(a).Blocks[1].Seconds + 3) * a.SampleRate); for (int i = 0; i < 40; i++) a.Samples[at + i] = 128; var r = TapeDecoder.Read(a); Assert.Contains(r.Blocks, b => !b.Ok); Assert.Contains(r.Blocks, b => b.Text.Contains("loading error at [00:0")); }
    [Fact] public void BestCopesWithHum() { var a = Tape(); var rnd = new Random(3); for (int i = 0; i < a.Samples.Length; i++) a.Samples[i] = (byte)Compat.Clamp(128 + (a.Samples[i] - 128) * .35 + 30 * Math.Sin(i / 180.0) + rnd.Next(-9, 10), 0, 255); Assert.Equal(0, TapeDecoder.Best(a).Errors); }
    [Fact] public void Extraction() { var c = new MediaContainer("", new[] { MediaFile.Code("pic", 16384, new byte[6912]), MediaFile.Code("a/b", 30000, new byte[] { 1, 2 }), MediaFile.Code("a/b", 30000, new byte[] { 3 }), MediaFile.Basic("prog", ZXSpec.Core.Basic.BasicTokenizer.Tokenize("10 PRINT 1")) }); var n = FileExtractor.All(c).Select(x => x.Name).ToList(); Assert.Equal(new[] { "pic.scr", "pic.png", "a_b-30000.bin", "a_b-2-30000.bin", "prog.bas", "prog.prog" }, n); }
}

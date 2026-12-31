using ZXSpec.Core.Basic;
using ZXSpec.Core.Compiler;
using ZXSpec.Core.Graphics;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Tests;

public class InspectorTests
{
    static byte[] Hide(byte[] p, int shown, int real) { var o = (byte[])p.Clone(); var a = SpectrumFloat.Encode(shown); for (int i = 0; i + 6 <= o.Length; i++) if (o[i] == 14 && o.Skip(i + 1).Take(5).SequenceEqual(a)) { SpectrumFloat.Encode(real).CopyTo(o, i + 1); break; } return o; }
    [Fact] public void HiddenNumbersAreShownAndKept()
    {
        var p = Hide(BasicTokenizer.Tokenize("10 PRINT 5\n20 GO TO 30: REM {=1}\n30 STOP"), 30, 9000); var t = ProgramInspector.Listing(p); Assert.Contains("GO TO 30{=9000}", t); Assert.Equal(1, ProgramInspector.HiddenCount(p)); var e = ProgramInspector.Edit(t, p); Assert.True(e.Success); Assert.Equal(p, e.Program); var f = ProgramInspector.Edit(t.Replace("{=9000}", "{=50}"), p); Assert.Contains("GO TO 30{=50}", ProgramInspector.Listing(f.Program!)); var g = ProgramInspector.Edit(t.Replace("{=9000}", ""), p); Assert.Equal(0, ProgramInspector.HiddenCount(g.Program!));
        Assert.Contains("GO TO 30", ProgramInspector.Listing(p, false)); Assert.True(ProgramInspector.Edit(ProgramInspector.Listing(p, false), p, false).Program!.SequenceEqual(p));
    }
    [Fact] public void MistakesInEditsAreReported() { var p = BasicTokenizer.Tokenize("10 CLS"); Assert.False(ProgramInspector.Edit("PRINT 1", p).Success); var r = ProgramInspector.Edit("20 CLS\n10 CLS", p); Assert.True(r.Success); Assert.Contains(r.Problems, x => x.Message.Contains("after line 20")); Assert.False(ProgramInspector.Edit("10 PRINT 5{=x}", p).Success); }
    [Fact] public void BinaryInRemSurvivesEditing()
    {
        var code = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(); var (p, at) = ProgramInspector.PutInRem(BasicTokenizer.Tokenize("10 PRINT 1"), 1, code); Assert.Equal(23760, at); Assert.Equal(code, p.Skip(at - 23755).Take(256)); var t = ProgramInspector.Listing(p).Replace("PRINT 1", "PRINT 2"); var e = ProgramInspector.Edit(t, p); Assert.True(e.Success); Assert.Equal(code, e.Program!.Skip(5).Take(256)); Assert.Contains("10 PRINT 2", ProgramInspector.Listing(e.Program!));
        var (q, at2) = ProgramInspector.PutInRem(p, 1, new byte[] { 1, 2, 3 }); Assert.Equal(at, at2); Assert.Equal(new byte[] { 1, 2, 3, 13 }, q.Skip(5).Take(4)); Assert.Throws<ArgumentException>(() => ProgramInspector.PutInRem(p, 10, code)); Assert.Throws<ArgumentException>(() => ProgramInspector.AddRem(p, 1, 5)); var (s, at3) = ProgramInspector.AddRem(p, 20, 50); Assert.Equal(Enumerable.Repeat((byte)32, 50), s.Skip(at3 - 23755).Take(50));
    }
    [RomFact] public void VariablesOfARealProgram()
    {
        var k = CompilerTests.Interpret("10 LET a=5: LET total=-1.5: LET a$=\"HELLO\": DIM b(2,3): LET b(1,2)=7: DIM c$(2,4): LET c$(2)=\"YES\"\n20 FOR i=1 TO 3: NEXT i"); var m = ProgramInspector.FromMemory(k.State); Assert.NotNull(m); var v = ProgramInspector.Variables(m!.Value.Variables); string S(string n) => v.First(x => x.Name == n).Value; Assert.Equal("5", S("a")); Assert.Equal("-1.5", S("total")); Assert.Equal("\"HELLO\"", S("a$")); Assert.Equal("0, 7, 0, 0, 0, 0", S("b(2,3)")); Assert.Equal("\"\", \"YES\"", S("c$(2,4)")); Assert.StartsWith("4, to 3 step 1, loops to line 20", S("i")); Assert.Contains("DIM b(2,3)", ProgramInspector.Listing(m.Value.Program));
        var map = MemoryInspector.Map(k.State); Assert.Contains(map, a => a.Name == "BASIC program" && a.Note.EndsWith(" lines")); Assert.Equal("6 variables", map.First(a => a.Name == "Variables").Note); for (int i = 1; i < map.Count; i++) Assert.Equal(map[i - 1].End, map[i].Start); Assert.Equal(0x10000, map[^1].End);
    }
    [Theory, InlineData(SpectrumModel.Spectrum16K), InlineData(SpectrumModel.Spectrum48K), InlineData(SpectrumModel.Plus3)] public void MemoryMapCoversEverything(SpectrumModel m) { var s = new SpectrumMachineState(m); SystemVariables.Initialise(s, m == SpectrumModel.Spectrum16K ? 32599 : 40000, null); var map = MemoryInspector.Map(s); for (int i = 1; i < map.Count; i++) Assert.Equal(map[i - 1].End, map[i].Start); Assert.Equal(m == SpectrumModel.Spectrum16K ? 0x8000 : 0x10000, map[^1].End); Assert.Single(MemoryInspector.Map(new SpectrumMachineState(m)).Where(a => a.Name == "Program")); }
    [Fact] public void SystemVariablesInWords()
    {
        var s = new SpectrumMachineState(SpectrumModel.Spectrum48K); SystemVariables.Initialise(s, 30000, null); var r = MemoryInspector.SystemVariables(s); string V(string n) => r.First(x => x.Name == n).Value; Assert.Equal("56 (INK 0, PAPER 7)", V("ATTR_P")); Assert.Equal("30000 ($7530)", V("RAMTOP")); Assert.Equal("15360 (characters at 15616)", V("CHARS")); MemoryInspector.SetSystemVariable(s, r.First(x => x.Name == "RAMTOP"), 32000); Assert.Equal(32000, s.ReadWord(23730)); Assert.Throws<ArgumentException>(() => MemoryInspector.SetSystemVariable(s, r.First(x => x.Name == "ATTR_P"), 256)); Assert.Throws<ArgumentException>(() => MemoryInspector.SetSystemVariable(s, r.First(x => x.Name == "STRMS"), 1));
    }
    [RomFact] public void FindsCharacterSets()
    {
        var rom = Support.Boot(SpectrumModel.Spectrum48K).State.Roms[0]; var mem = Support.Noise(20000, 5); Array.Copy(rom, 0x3D00, mem, 5001, 768); for (int i = 0; i < 768; i++) { byte b = rom[0x3D00 + i]; mem[12000 + i] = (byte)(b | b >> 1); } var f = MemoryInspector.FindFonts(a => mem[a], 0, mem.Length); Assert.Equal(new[] { 5001, 12000 }, f.Select(x => x.Address)); var hit = MemoryInspector.FindFonts(a => rom[a], 0, 0x4000); Assert.Contains(hit, x => x.Address == 0x3D00);
        var k = CompilerTests.Interpret("10 PRINT \"HELLO THERE\": PRINT INVERSE 1;\"INVERSE\""); var t = MemoryInspector.ScreenText(k.State.GetScreen(), rom.AsSpan(0x3D00, 768)); Assert.StartsWith("HELLO THERE\nINVERSE\n", t);
    }
    [Fact] public void NoFalseCharacterSets() { var m = Support.Noise(30000, 9); Assert.Empty(MemoryInspector.FindFonts(a => m[a], 0, m.Length)); Assert.Empty(MemoryInspector.FindFonts(_ => 0, 0, 3000)); }
    [Fact] public void DumpsAndSource() { Assert.Equal("8000  41 42 00                                         AB.\n", MemoryInspector.HexDump(a => new byte[] { 65, 66, 0 }[a - 0x8000], 0x8000, 3)); Assert.Equal("9000 DATA 1,2,3,4,5,6,7,8\n", MemoryInspector.TilesToSource(new[] { new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 } }, true)); Assert.Contains("DEFB $01,$02", MemoryInspector.TilesToSource(new[] { new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 } }, false)); var d = MemoryInspector.Disassemble(a => new byte[] { 0x3E, 1, 0xC9 }[a - 0x8000], 0x8000, 0x8003, 99, HardwareProfile.Get(SpectrumModel.Spectrum48K)); Assert.Equal(new[] { "A = 1", "return" }, d.Select(x => x.Words)); }
    [Fact] public void ScreenPainter()
    {
        var s = ScreenImage.Parse(new byte[6912]); var p = new ScreenPainter(s) { Ink = 2, Paper = 6, Bright = true }; p.Begin(); p.Line(0, 0, 255, 191, true); Assert.True(s.GetPixel(0, 0)); Assert.True(s.GetPixel(255, 191)); Assert.Equal(0x40 | 6 << 3 | 2, s.Attr(0, 0)); Assert.True(p.CanUndo); p.Undo(); Assert.All(s.ToBytes(), b => Assert.Equal(0, b)); p.Redo(); Assert.True(s.GetPixel(0, 0)); p.Begin(); p.Fill(10, 100); Assert.True(s.GetPixel(0, 191)); Assert.False(s.GetPixel(200, 10)); p.Begin(); p.Cell(3, 2, new byte[] { 255, 0, 0, 0, 0, 0, 0, 1 }); Assert.True(s.GetPixel(24, 16)); Assert.True(s.GetPixel(31, 23)); p.Begin(); p.Colour(31, 0); Assert.Equal(0x72, s.Attr(31, 0));
    }
}

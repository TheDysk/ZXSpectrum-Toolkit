using ZXSpec.Core.Basic;
using ZXSpec.Core.Compiler;
using ZXSpec.Core.Cpu;
using ZXSpec.Core.Decompiler;
using ZXSpec.Core.Formats;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
using ZXSpec.Core.Projects;
using ZXSpec.Core.Roms;
namespace ZXSpec.Core.Tests;

public class DecompilerTests
{
    static byte[] Asm(string s) { var a = Z80Assembler.Assemble(s); Assert.True(a.Success, string.Join("\n", a.Errors)); return a.Flatten().Data; }
    const string Sample = " ORG $8000\nstart: LD HL,msg\n CALL print\n LD A,2\n OUT ($FE),A\n CALL $0D6B\n LD (smc+1),A\nsmc: LD B,5\nlp: DJNZ lp\n LD IX,table\n LD HL,(23606)\n BIT 5,(IY+1)\n RST $28\n DEFB $A1,$34,$40,$B0,$00,$02,$0F,$38\n JP start\nprint: LD A,(HL)\n OR A\n RET Z\n INC HL\n RST $10\n JR print\nmsg: DEFM \"HELLO SPECTRUM WORLD\",0\ntable: DEFW start,print,smc,lp\n DEFS 40\n DEFB 1,2,3,$FF";
    static Analysis Go(byte[] d, int org = 0x8000, ControlFile? c = null, string model = "48k") => FlowAnalyzer.Run(MemoryImage.FromBinary(d, org, HardwareProfile.Parse(model), "t.bin"), c);
    static void RoundTrip(Analysis a) { var src = ListingWriter.ToAsm(a); var r = Z80Assembler.Assemble(src); Assert.True(r.Success, r.Errors.FirstOrDefault() + "\n" + (r.Errors.Count > 0 ? src.Split('\n')[r.Errors[0].Line - 1] : "")); foreach (var s in r.Segments) for (int i = 0; i < s.Data.Count; i++) { var l = a.Image.At(s.Start + i, Math.Max(0, s.Bank)); byte e = a.Image.Read(l); Assert.True(e == s.Data[i], $"{l}: {e:X2} became {s.Data[i]:X2}"); } Assert.Equal(a.Image.Loaded.Sum(x => x.Length), r.Segments.Sum(s => s.Data.Count)); }

    [Fact] public void SeparatesCodeTextWordsAndSpace() { var a = Go(Asm(Sample)); var t = a.Regions.Select(r => r.Type).ToList(); Assert.Contains(RegionType.Text, t); Assert.Contains(RegionType.Word, t); Assert.Contains(RegionType.Space, t); Assert.Contains(RegionType.Byte, t); RoundTrip(a); }
    [Fact] public void AnnotatesHardwareRomAndSystemVariables() { var s = ListingWriter.ToAsm(Go(Asm(Sample))); Assert.Contains("ROM: CLS", s); Assert.Contains("border, beeper", s); Assert.Contains("CHARS", s); Assert.Contains("FLAGS", s); Assert.Contains("SELF-MODIFIED", s); Assert.Contains("Called by", s); Assert.Contains("ROM: PRINT_A_1", s); Assert.Contains("LABEL_80", s); Assert.Contains("DEFM \"HELLO SPECTRUM WORLD\"", s); }
    [Fact] public void ControlFileOverridesAndRoundTrips()
    {
        const string t = "@ 32768 label=MAIN\nc 32768 Start of the game\nN 32768 Runs first\nb 32800 Some data\nT 32804,4 Four letters\n@ 32810 sprite=2,8\nb 32810\nw 32842\nt $8060\ni 32900\n"; var c = ControlFile.Parse(t); Assert.Equal(RegionType.Text, c.Find(new(-1, 32805))!.Type); Assert.Equal(RegionType.Byte, c.Find(new(-1, 32809))!.Type); Assert.Equal((RegionType.Sprite, 2), (c.Find(new(-1, 32811))!.Type, c.Find(new(-1, 32811))!.Width)); Assert.Equal("MAIN", c.Labels[new(-1, 32768)]); var d = ControlFile.Parse(c.ToString()); Assert.Equal(c.ToString(), d.ToString()); for (int i = 32768; i < 32900; i++) Assert.Equal(c.Find(new(-1, i))?.Type, d.Find(new(-1, i))?.Type);
        var a = Go(Support.Noise(200, 5), 0x8000, c); RoundTrip(a); Assert.Contains("MAIN:", ListingWriter.ToAsm(a)); Assert.Throws<FormatException>(() => ControlFile.Parse("c zz"));
    }
    [Fact] public void MarkingRegionsSplitsThem() { var c = new ControlFile(); c.Mark(new(-1, 100), 100, RegionType.Code); c.Mark(new(-1, 140), 10, RegionType.Sprite, 1, 8); Assert.Equal(3, c.Regions.Count); Assert.Equal(new[] { 40, 10, 50 }, c.Regions.Select(r => r.Length)); }
    [Fact] public void RandomDataAlwaysReassembles() { for (int s = 0; s < 40; s++) RoundTrip(Go(Support.Noise(3000, s))); }
    [Fact] public void TracesAcrossRamBanks()
    {
        var st = new SpectrumMachineState(SpectrumModel.Spectrum128K); st.WriteRange(0x8000, Asm(" ORG $8000\n LD BC,$7FFD\n LD A,$13\n OUT (C),A\n CALL $C000\n LD A,$14\n LD BC,$7FFD\n OUT (C),A\n CALL $C000\n LD BC,$FFFD\n LD A,7\n OUT (C),A\n RET")); Asm(" ORG $C000\n LD A,(v)\n RET\nv: DEFB 1,2,3").CopyTo(st.Banks[3], 0); Asm(" ORG $C000\n INC A\n JP $C100").CopyTo(st.Banks[4], 0); Asm(" ORG $C100\n RET").CopyTo(st.Banks[4], 0x100); st.Regs.PC = 0x8000; st.Port7FFD = 0x10;
        var a = FlowAnalyzer.Run(MemoryImage.From(new MediaDocument { Snapshot = st })); Assert.Equal("LD A,({w})", a.Code[new(3, 0xC000)].Template); Assert.Equal("INC A", a.Code[new(4, 0xC000)].Template); Assert.True(a.Code.ContainsKey(new(4, 0xC100))); var t = ListingWriter.ToAsm(a); Assert.Contains("page RAM bank 3", t); Assert.Contains("AY: select register 7", t); Assert.Contains("LABEL_3_C000", t); RoundTrip(a);
    }
    [Fact] public void TraceMapsForceCode() { var d = Asm(" ORG $8000\n RET\n LD A,5\n INC A\n RET"); Assert.False(Go(d).Code.ContainsKey(new(-1, 0x8001))); foreach (var f in new[] { "0x8001,3\n0x8003,1", "$8001\n", "32769\n32771\n", "PC=80AB\n8001\n8003" }) Assert.Contains(0x8001, TraceMap.Parse(System.Text.Encoding.ASCII.GetBytes(f))); var bits = new byte[8192]; bits[0x8001 >> 3] = 2; var a = FlowAnalyzer.Run(MemoryImage.FromBinary(d, 0x8000, HardwareProfile.All[1]), null, TraceMap.Parse(bits)); Assert.True(a.Code.ContainsKey(new(-1, 0x8001))); }
    [Fact] public void CompiledProgramsCanBeDisassembledAndRebuilt() { var r = CompilerTests.Build("10 LET a$=\"HI\": FOR i=1 TO 3: PRINT a$;SIN i: NEXT i\n20 DATA 1,2\n30 READ q"); var doc = MediaIO.Parse(r.Output!, "tap"); var a = FlowAnalyzer.Run(MemoryImage.From(doc)); Assert.Equal(r.Org, a.Image.Entries[0].Address); RoundTrip(a); Assert.Contains("FP_CALC", ListingWriter.ToAsm(a)); }
    [Fact] public void HtmlIsLinked() { var h = ListingWriter.ToHtml(Go(Asm(Sample)), null, "10 PRINT"); Assert.Equal(5, h.Count); Assert.Contains("href=\"#x8000\"", h["asm.html"]); Assert.Contains("id=\"x8000\"", h["asm.html"]); foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(h["asm.html"], "href=\"#(\\w+)\"")) Assert.Contains($"id=\"{m.Groups[1].Value}\"", h["asm.html"]); }
    [Fact] public void CallGraphFindsDependencies() { var a = Go(Asm(Sample)); var g = CallGraph.Build(a); var main = g.Nodes[new(-1, 0x8000)]; Assert.Single(main.Calls); Assert.Contains("CLS", main.RomCalls); Assert.Contains(main.Start, g.Nodes[main.Calls[0]].CalledBy); }
    [Fact] public void SpriteScannerFindsGraphics() { var face = new byte[] { 0x18, 0x3C, 0x7E, 0xFF, 0xFF, 0x7E, 0x3C, 0x18 }; var box = new byte[] { 0x10, 0x10, 0x38, 0x7C, 0xFE, 0x7C, 0x38, 0x10 }; var d = Asm(" ORG $8000\n RET").Concat(Enumerable.Range(0, 16).SelectMany(i => (i % 2 == 0 ? face : box).Select(b => (byte)(b ^ (i / 4))))).ToArray(); Assert.NotEmpty(ListingWriter.Sprites(Go(d))); }
    [Fact] public void PokedMachineCodeIsRecovered() { var code = Enumerable.Range(0, 12).Select(i => (byte)(i * 7 + 1)).ToArray(); var p = BasicTokenizer.Tokenize($"10 CLEAR 49999: LET a=50000\n20 FOR i=0 TO 11: READ b: POKE a+i,b: NEXT i\n30 RANDOMIZE USR 50000\n40 DATA {string.Join(",", code)}"); var l = Assert.Single(BasicExtractor.Extract(MediaIO.Parse(TapImage.FromContainer(new("", new[] { MediaFile.Basic("x", p) })).ToBytes(), "tap"))); Assert.Equal((50000, Convert.ToHexString(code)), (l.Poked[0].Address, Convert.ToHexString(l.Poked[0].Data))); }
    [Fact] public void BasicIsExtractedFromSnapshots() { var s = new SpectrumMachineState(SpectrumModel.Spectrum48K); SystemVariables.Initialise(s, 65000, BasicTokenizer.Tokenize("10 PRINT \"SNAP\"")); s.Regs.PC = 0x8000; Assert.Equal("10 PRINT \"SNAP\"\n", BasicExtractor.Extract(MediaIO.Parse(SnaFormat.Write(s), "sna"))[0].Text); }
    [Fact] public void ProjectFilesRoundTrip() { var p = new ZxProject { Name = "g", Source = "a.bas", Model = "128k", Org = 30000, Binary = "a.z80", EntryPoints = { 5, 6 }, Bookmarks = { new() { Address = 9, Name = "n" } } }; var q = ZxProject.Parse(p.ToJson()); Assert.Equal(p.ToJson(), q.ToJson()); Assert.Contains("\"entryPoints\"", p.ToJson()); }

    [RomFact] public void WholeRomReassemblesExactly() { foreach (var e in Support.Roms.Entries) { var d = MediaIO.Parse(File.ReadAllBytes(e.Path), "rom", e.Path); var a = FlowAnalyzer.Run(MemoryImage.From(d)); RoundTrip(a); if (e.FileName == "48.rom") { Assert.True(a.Code.Count > 5000, $"{a.Code.Count}"); Assert.Contains("PRINT_A_2:", ListingWriter.ToAsm(a)); } } }
    [RomFact]
    public void RzxReplayBuildsATraceMap()
    {
        var s = new SpectrumMachineState(SpectrumModel.Spectrum48K); SystemVariables.Initialise(s, 0x7FFF); s.WriteRange(0x8000, Asm(" ORG $8000\n DI\nw: LD BC,$DFFE\n IN A,(C)\n BIT 0,A\n JR NZ,w\n LD HL,$9000\n JP (HL)\n ORG $9000\nhh: NOP\n JR hh")); s.Regs.PC = 0x8000; s.Regs.IFF1 = s.Regs.IFF2 = false; var z = new RzxFile { SnapshotExtension = "z80", Snapshot = Z80Format.Write(s) }; z.Frames.Add(new(60, Enumerable.Repeat((byte)0xFF, 20).ToArray())); z.Frames.Add(new(60, Enumerable.Repeat((byte)0xFE, 20).ToArray()));
        var t = TraceMap.FromRzx(RzxFile.Parse(z.ToBytes()), Support.Roms); Assert.Contains(0x9000, t); var a = FlowAnalyzer.Run(MemoryImage.From(MediaIO.Parse(z.ToBytes(), "rzx")), null, t); Assert.True(a.Code.ContainsKey(new(-1, 0x9000)));
    }
}

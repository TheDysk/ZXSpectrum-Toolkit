using ZXSpec.Core.Basic;
using ZXSpec.Core.Compiler;
using ZXSpec.Core.Formats;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Tests;

/// <summary>Labels, renumbering and BASIC-only output.</summary>
public class ListingToolTests
{
    [Fact] public void LabelsBecomeNumbers()
    {
        var r = ListingTools.ToLineNumbers("' note\n@start\nCLS\nLET n=0\n@loop: LET n=n+1\nPRINT \"@loop\";n\nIF n<5 THEN GO TO @loop\nGO SUB @beep\nGO TO @start\n9000 @beep: PRINT \"BEEP\": REM @loop\nRETURN"); Assert.True(r.Success);
        Assert.Equal("' note\n10 CLS\n20 LET n=0\n30 LET n=n+1\n40 PRINT \"@loop\";n\n50 IF n<5 THEN GO TO 30\n60 GO SUB 9000\n70 GO TO 10\n9000 PRINT \"BEEP\": REM @loop\n9010 RETURN", r.Text);
    }
    [Fact] public void CrowdedLinesAreSpacedEvenly() { var r = ListingTools.ToLineNumbers("10 CLS\nPRINT 1\nPRINT 2\nPRINT 3\n20 STOP"); Assert.Equal(new[] { "10", "12", "14", "16", "20" }, r.Text.Split('\n').Select(l => l.Split(' ')[0])); Assert.False(ListingTools.ToLineNumbers("10 CLS\nPRINT\nPRINT\n12 STOP").Success); }
    [Theory, InlineData("@a\nCLS\n@a\nCLS", "twice"), InlineData("GO TO @x", "not defined"), InlineData("20 CLS\n10 CLS", "out of order"), InlineData("12345 CLS", "9999")] public void LabelMistakes(string s, string m) { var r = ListingTools.ToLineNumbers(s); Assert.False(r.Success); Assert.Contains(r.Problems, p => p.Message.Contains(m)); Assert.Equal(s, r.Text); }
    [Fact] public void GraphicsAndAssemblyAreLeftAlone() { var s = "#SPRITE s,8,1\n10000000\n#END\nLET r=USR @go\nSPRITE s,1,1\nSTOP\nASM\ngo: RET\nEND ASM\n@last"; var r = ListingTools.ToLineNumbers(s); Assert.True(r.Success); Assert.Equal("#SPRITE s,8,1\n10000000\n#END\n10 LET r=USR @go\n20 SPRITE s,1,1\n30 STOP\n40 ASM\ngo: RET\nEND ASM\n50 REM end", r.Text); Assert.True(BasicCompiler.Compile(r.Text, new()).Success); }
    [Fact] public void RenumberChangesEveryReference()
    {
        var r = ListingTools.Renumber("5 GO TO 7: GO SUB 100\n7 RESTORE 8: RUN 7\n9 LIST 1: LET a=7: PRINT \"GO TO 7\": GO TO 100+a\n100 RETURN\n110 SAVE \"x\" LINE 5: GO TO 900", 100, 5);
        Assert.Equal("100 GO TO 105: GO SUB 115\n105 RESTORE 110: RUN 105\n110 LIST 100: LET a=7: PRINT \"GO TO 7\": GO TO 100+a\n115 RETURN\n120 SAVE \"x\" LINE 100: GO TO 125", r.Text); Assert.Contains("calculated", Assert.Single(r.Problems).Message); Assert.Throws<ArgumentException>(() => ListingTools.Renumber("10 CLS\n20 CLS", 9990, 10));
    }
    [RomFact] public void RenumberedProgramsRunTheSame() { var src = "10 LET n=0\n20 LET n=n+1: PRINT n: IF n<4 THEN GO TO 20\n35 GO SUB 70: STOP\n70 PRINT \"sub\": RETURN"; var a = CompilerTests.Interpret(src); a.RunFrames(60); var b = CompilerTests.Interpret(ListingTools.Renumber(src, 500, 3).Text); b.RunFrames(60); Assert.Equal(CompilerTests.Text(a).Split('\n')[5], CompilerTests.Text(b).Split('\n')[5]); Assert.Contains("sub", CompilerTests.Text(b)); }

    static CompileResult Basic(string s, string fmt = "tap", string model = "48k", bool auto = true) => BasicCompiler.Compile(s, new() { BasicOnly = true, Format = fmt, Model = model, AutoRun = auto, Name = "test" });
    static string Listing(CompileResult r) => BasicDetokenizer.Detokenize(r.Code);
    [Fact] public void BasicOnlyFillsInWhatIsMissing() { var r = Basic("' c\n@top\nx=1: IF x=1 THEN 30\nPOKE $8000,1\n30 GO TO @top\n#INT x"); Assert.True(r.Success, string.Join("\n", r.Diagnostics)); Assert.Equal("10 LET x=1: IF x=1 THEN GO TO 30\n20 POKE 32768,1\n30 GO TO 10\n", Listing(r)); Assert.Equal(2, r.Diagnostics.Count); var f = MediaIO.Parse(r.Output!, "tap").Container!.Files.Single(); Assert.Equal(10, f.AutoStart); Assert.Equal(-1, MediaIO.Parse(Basic("10 CLS", auto: false).Output!, "tap").Container!.Files[0].AutoStart); }
    [Theory, InlineData("10 PRINT \"a", "quote"), InlineData("10 LET name$=\"a\"", "one letter"), InlineData("10 FOR ab=1 TO 2", "one letter"), InlineData("10 SPRITE a,1,2", "compiled"), InlineData("10 PLAY \"a\"", "128K"), InlineData("10 LET a%=1", "%"), InlineData("ASM\n RET\nEND ASM", "Assembly"), InlineData("", "no program"), InlineData("10 PRINT LEN 5", "string")] public void BasicOnlyChecksEveryLine(string s, string m) { var r = Basic(s); Assert.False(r.Success); Assert.Contains(r.Diagnostics, d => d.Message.Contains(m)); }
    [Fact] public void DirectiveChoosesBasicOnly() { var r = BasicCompiler.Compile("#BASIC_ONLY\n#MODEL 128k\n10 PLAY \"c\"", new()); Assert.True(r.Success); Assert.True(r.IsBasic); Assert.Equal(SpectrumModel.Spectrum128K, r.Profile.Model); }
    [Theory, InlineData("tzx"), InlineData("dsk"), InlineData("trd"), InlineData("scl"), InlineData("mdr")] public void BasicOnlyArchives(string f) { var r = Basic("10 PRINT 1", f); Assert.True(r.Success); Assert.Equal(r.Code, MediaIO.Parse(r.Output!, f).Container!.Files[0].Data); }
    [RomTheory, InlineData("sna", "48k"), InlineData("z80", "48k"), InlineData("szx", "128k"), InlineData("szx", "plus3"), InlineData("szx", "16k")] public void BasicOnlySnapshotsRun(string f, string model) { var r = Basic("10 PRINT \"RUNNING\";CHR$ 144\n20 LET a=1/4: PRINT a\n30 POKE 30000,77", f, model); var st = MediaIO.ParseSnapshot(r.Output!, f); st.Profile = r.Profile; Assert.True(Support.Roms.TryLoad(st)); var m = new SpectrumMachine(st); m.RunFrames(80); var t = m.ReadScreenText(); Assert.Equal("RUNNINGA", t[0]); Assert.Equal("0.25", t[1]); Assert.Equal(77, st.Read(30000)); Assert.StartsWith("0 OK, 30:1", t[23]); }
    [RomFact] public void TapeWithScreenLoadsAndRuns() { var r = BasicCompiler.Compile("10 LET z=5: POKE 40000,z", new() { BasicOnly = true, Screen = Support.Noise(6912) }); var c = MediaIO.Parse(r.Output!, "tap").Container!; var s = SnapshotConverter.RunTape(c, Support.Roms, SpectrumModel.Spectrum48K); Assert.Equal(5, s.Read(40000)); }
    [Fact] public void AutoRunCanBeTurnedOff() { var r = BasicCompiler.Compile("10 CLS", new() { AutoRun = false }); Assert.Equal(-1, MediaIO.Parse(r.Output!, "tap").Container!.Files[0].AutoStart); }
    [Fact] public void SummaryTellsTheSizes() { var s = string.Join("\n", CompilerTests.Build("10 LET a$=\"x\": PRINT a$").Summary()); Assert.Contains("Machine code: ", s); Assert.Contains("K) at 32768-", s); Assert.Contains("Free for strings", s); }
    [Theory, InlineData("10 FORMAT \"m\";1;\"tapes\""), InlineData("10 SAVE *\"m\";1;\"a\""), InlineData("10 MOVE \"m\";1;\"a\" TO \"m\";2;\"b\"")] public void MicrodriveCommandsPassThrough(string s) { var r = Basic(s); Assert.True(r.Success); Assert.Contains(r.Diagnostics, d => d.Message.Contains("Not checked")); Assert.Equal(s, Listing(r).Trim()); }
}

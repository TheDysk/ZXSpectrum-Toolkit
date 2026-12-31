using ZXSpec.Core.Compiler;
using ZXSpec.Core.Decompiler;
using ZXSpec.Core.Formats;
namespace ZXSpec.Core.Tests;

/// <summary>Compiled programs turned back into BASIC. "Verified" means the rebuilt BASIC compiles to the same bytes.</summary>
public class RebuildTests
{
    static string Check(string src, CompileOptions? o = null)
    {
        var r = CompilerTests.Build(src, o); var b = BasicRebuilder.Run(r.Code, r.Org, r.Banks.Count > 0 ? r.Banks : null, r.Profile); Assert.True(b.Verified, $"not verified: {string.Join("; ", b.Notes)}\n--- original ---\n{src}\n--- rebuilt ---\n{b.Text}\n--- errors ---\n{string.Join("\n", BasicCompiler.Compile(b.Text, b.Options).Diagnostics.Take(5))}\n--- first difference ---\n{Bytes(r, BasicCompiler.Compile(b.Text, b.Options with { Math = o?.Math ?? MathMode.Auto }))}\n{Diff(r, BasicCompiler.Compile(b.Text, b.Options with { Math = o?.Math ?? MathMode.Auto }))}"); return b.Text;
    }
    internal static string Bytes(CompileResult a, CompileResult b) { if (!b.Success) return ""; int i = 0; while (i < a.Code.Length && i < b.Code.Length && a.Code[i] == b.Code[i]) i++; return $"at {a.Org + i}: {BitConverter.ToString(a.Code.Skip(i - 3).Take(12).ToArray())} / {BitConverter.ToString(b.Code.Skip(i - 3).Take(12).ToArray())}, lengths {a.Code.Length} {b.Code.Length}"; }
    internal static string Diff(CompileResult a, CompileResult b)
    {
        if (!b.Success) return "does not compile"; static List<string> L(string s) => s.Split('\n').Where(l => !l.StartsWith(";") && !l.EndsWith(":")).Select(l => System.Text.RegularExpressions.Regex.Replace(l, @"\b(v|a|p|fn|t|i|j|l)_\w+|\b(L|z|s|f|fb|nx|th)\d+(_\d+)?\b", "~")).ToList(); var x = L(a.Asm); var y = L(b.Asm); int i = 0; while (i < x.Count && i < y.Count && x[i] == y[i]) i++; return string.Join("\n", x.Skip(Math.Max(0, i - 4)).Take(12)) + "\n<<<>>>\n" + string.Join("\n", y.Skip(Math.Max(0, i - 4)).Take(12));
    }
    public static IEnumerable<object[]> Listings() => CompilerTests.Programs().SelectMany(p => new[] { "auto", "float" }.Select(m => new object[] { p[0], p[1], m }));
    [Theory, MemberData(nameof(Listings))] public void RebuiltBasicCompilesToTheSameCode(string name, string src, string math) { _ = name; Check(src, new() { Math = math == "float" ? MathMode.Float : MathMode.Auto }); }
}
public class RebuildMoreTests
{
    static void Check(string src, CompileOptions? o = null, bool verified = true) { var r = CompilerTests.Build(src, o); var b = BasicRebuilder.Run(r.Code, r.Org, r.Banks.Count > 0 ? r.Banks : null, r.Profile); Assert.True(b.Verified == verified, $"{string.Join("; ", b.Notes)}\n--- original ---\n{src}\n--- rebuilt ---\n{b.Text}\n{string.Join("\n", BasicCompiler.Compile(b.Text, b.Options).Diagnostics.Take(5))}\n{RebuildTests.Bytes(r, BasicCompiler.Compile(b.Text, b.Options with { Math = o?.Math ?? MathMode.Auto }))}\n{RebuildTests.Diff(r, BasicCompiler.Compile(b.Text, b.Options with { Math = o?.Math ?? MathMode.Auto }))}"); }
    [Theory]
    [InlineData("10 INPUT \"Name? \";a$: INPUT \"Age \";n,b: INPUT LINE c$: PRINT a$;n;b;c$")]
    [InlineData("10 DIM a(3): DIM b$(2,4): INPUT a(2);b$(1): PRINT a(2);b$(1)")]
    [InlineData("10 PLOT 10,10: DRAW 20,30: DRAW 5,5,1: CIRCLE 100,80,30: PLOT INK 2; PAPER 6;50,50: LET x=5: PLOT x,x*2: DRAW x,-x")]
    [InlineData("10 BORDER 1: PAPER 0: INK 7: BRIGHT 1: FLASH 0: OVER 0: INVERSE 0: CLS : PRINT INK 2; PAPER 6;\"hi\"; FLASH 1;\"there\"")]
    [InlineData("10 BEEP .1,5: PAUSE 50: RANDOMIZE : RANDOMIZE 5: LET a=INT (RND*6)+1: OUT 254,a: PRINT IN 65278: PRINT a")]
    [InlineData("10 IF INKEY$=\"\" THEN GO TO 10\n20 IF INKEY$=\"q\" THEN STOP\n30 LET k$=INKEY$: PRINT k$: GO TO 10")]
    [InlineData("10 SAVE \"x\" CODE 30000,100: LOAD \"\" CODE : LOAD \"s\" SCREEN$ : SAVE \"s\" SCREEN$ : VERIFY \"x\" CODE 30000,100")]
    [InlineData("10 DIM a(5): DIM b$(4): SAVE \"d\" DATA a(): LOAD \"d\" DATA a(): SAVE \"e\" DATA b$(): PRINT a(1);b$(2)")]
    [InlineData("10 CLEAR : LET a=1: PRINT a: IF a=2 THEN RUN\n20 NEW")]
    [InlineData("10 LET a=1: PRINT a\n20 IF a=2 THEN RUN 10")]
    [InlineData("10 FOR i=0 TO 7: READ a: POKE USR \"a\"+i,a: NEXT i: PRINT \"\\a\"\n20 DATA 1,2,4,8,16,32,64,128")]
    [InlineData("10 PRINT ATTR (1,2);POINT (3,4);SCREEN$ (5,6): LPRINT \"x\": PRINT #1;\"y\": COPY")]
    [InlineData("10 LET a=PEEK 23672+256*PEEK 23673: PRINT a: POKE 30000+a,5: POKE 23658,8: PRINT USR 0")]
    [InlineData("10 PRINT VAL \"1+2\";VAL$ \"\"\"a\"\"\";STR$ 12;CHR$ 65;CODE \"A\";LEN \"abc\";PI")]
    [InlineData("10 LET t=0\n20 FOR i=1 TO 10\n30 IF i=5 THEN LET t=t+1: IF t>3 AND i<9 OR t=2 THEN PRINT t: GO TO 50\n40 LET t=t+i\n50 NEXT i\n60 PRINT t")]
    [InlineData("10 LET x=100: LET y=80\n20 LET x=x+(INKEY$=\"p\")-(INKEY$=\"o\"): LET y=y+(INKEY$=\"q\" AND y<175)-(INKEY$=\"a\" AND y>0)\n30 PLOT x,y: GO TO 20")]
    [InlineData("10 LET a=USR @go: PRINT a: STOP\n20 ASM\ngo: LD BC,5\nl1: DEC BC\n LD A,B\n OR C\n JR NZ,l1\n RET\nEND ASM")]
    public void Statements(string src) { Check(src); Check(src, new() { Math = MathMode.Float }); Check(src, new() { DebugChecks = true, BreakChecks = true }); Check(src, new() { BreakChecks = true, Org = 40000 }); }
    [Fact] public void PlayIsReportedNotGuessed() { var r = CompilerTests.Build("#MODEL 128\n10 PLAY \"cde\"\n20 PRINT \"x\""); var b = BasicRebuilder.Run(r.Code, r.Org, null, r.Profile); Assert.False(b.Verified); Assert.Contains("PLAY", string.Join(" ", b.Notes)); Assert.Contains("PRINT \"x\"", b.Text); }
    public static IEnumerable<object[]> Samples() { return Directory.GetFiles(Path.Combine(Support.Root(), "samples"), "*.bas").Select(f => new object[] { f }); }
    [Theory, MemberData(nameof(Samples))] public void SamplePrograms(string file) { var src = File.ReadAllText(file); Check(src, new(), !src.Contains("PLAY")); }
    public static IEnumerable<object[]> Corpus() => CompilerTests.Programs();
    [Theory, MemberData(nameof(Corpus))] public void WithDebugChecks(string name, string src) { _ = name; Check(src, new() { DebugChecks = true, BreakChecks = true }); }
    [Theory, MemberData(nameof(Corpus))] public void WithIntegerMath(string name, string src) { var o = new CompileOptions { Math = MathMode.Integer }; if (BasicCompiler.Compile(src, o).Success) { _ = name; Check(src, o); } }
    [Fact] public void ReadsTapesAndSnapshots() { foreach (var f in new[] { "tap", "tzx", "z80", "sna" }) { var r = CompilerTests.Build("10 LET a=2: PRINT a*3", new() { Format = f }); var d = MediaIO.Parse(r.Output!, f); var b = BasicRebuilder.FromDocument(d); Assert.NotNull(b); Assert.True(b!.Verified, f); } }
    [Fact] public void OtherProgramsAreLeftAlone() { var t = MediaIO.WriteArchive(new MediaContainer("", new[] { MediaFile.Code("x", 32768, new byte[100]) }), "tap"); Assert.Null(BasicRebuilder.FromDocument(MediaIO.Parse(t, "tap"))); }
}

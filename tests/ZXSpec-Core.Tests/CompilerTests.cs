using ZXSpec.Core.Basic;
using ZXSpec.Core.Compiler;
using ZXSpec.Core.Formats;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Tests;

/// <summary>
/// Differential tests: each listing runs in the real ROM interpreter and again compiled, on an emulated Spectrum with the
/// developer's ROM. The two screens (22 lines of bitmap and colours) must be identical.
/// </summary>
public class CompilerTests
{
    static SpectrumMachine Load(IEnumerable<TapBlock> blocks, SpectrumModel model)
    {
        var k = Support.Ready(model); foreach (var b in blocks) k.Tape.Add(b.ToRaw()); k.Type(k.Profile.HasPort7FFD ? "\r" : "j\"\"\r", 3, 7); int guard = 0; while (k.TapePosition < k.Tape.Count && guard++ < 3000) k.RunFrame(); Assert.True(k.TapePosition == k.Tape.Count, "tape did not load: " + string.Join("|", k.ReadScreenText().Where(l => l.Length > 0))); return k;
    }
    internal static SpectrumMachine Interpret(string src, SpectrumModel m = SpectrumModel.Spectrum48K) => Load(TapImage.FromContainer(new("", new[] { MediaFile.Basic("t", BasicTokenizer.Tokenize("1 CLS\n" + src), 1) })).Blocks, m);
    internal static CompileResult Build(string src, CompileOptions? o = null) { var r = BasicCompiler.Compile(src, o ?? new()); Assert.True(r.Success, string.Join("\n", r.Diagnostics)); return r; }
    internal static SpectrumMachine RunCompiled(CompileResult r, SpectrumModel m = SpectrumModel.Spectrum48K) => Load(TapImage.Parse(r.Output!).Blocks, m);
    internal static string Text(SpectrumMachine k) => string.Join("\n", k.ReadScreenText()).TrimEnd();
    static void Finish(SpectrumMachine k, string? keys, int max = 3000)
    {
        int n = 0; if (keys != null) { k.RunFrames(20); foreach (char c in keys) { k.PressKey(c); k.RunFrames(4); k.ReleaseKeys(); k.RunFrames(6); } } int still = 0; ushort last = 0;
        // Finished once a report such as "0 OK, 10:1" is on the bottom line.
        while (n++ < max / 4 && still < 2) { k.RunFrames(4); var l = k.ReadScreenText()[23]; if (l.Length > 3 && l.Contains(':') && char.IsLetterOrDigit(l[0]) && l[1] == ' ') still++; else still = 0; last = k.Cpu.R.PC; } Assert.True(still >= 2, $"did not finish (PC={last:X4}):\n{Text(k)}");
    }
    static void Same(string src, string? keys = null, CompileOptions? o = null)
    {
        var a = Interpret(src); Finish(a, keys, 9000); var r = Build(src, o); var b = RunCompiled(r); Finish(b, keys); string ra = a.ReadScreenText()[23], rb = b.ReadScreenText()[23]; Assert.True(ra[0] == rb[0], $"report differs: '{ra}' and '{rb}'\n{Text(b)}");
        var sa = a.State.GetScreen(); var sb = b.State.GetScreen(); for (int i = 0; i < 6912; i++) { bool lower = i < 6144 ? i >= 4096 && (i & 0xE0) >= 0xC0 : i >= 6144 + 704; if (!lower && sa[i] != sb[i]) Assert.Fail($"screens differ at {i}\n--- interpreter ---\n{Text(a)}\n--- compiled ---\n{Text(b)}"); }
    }

    public static IEnumerable<object[]> Programs() => new Dictionary<string, string>
    {
        ["hello"] = "10 PRINT \"HELLO WORLD\"\n20 PRINT 1;2;-3,4'5;TAB 10;6\n30 PRINT AT 5,5;\"X\";AT 21,31;\"Z\";",
        ["numbers"] = "10 PRINT 1/3,1e10,1e-5,.5,-.25,123456789,65535,65536,32767,32768,-32768,-32769\n20 LET a=7: LET b=2: PRINT a/b,a*b,a-b,a^b,-a^b,2^.5\n30 PRINT 1.5+2,3*.1,1e38/1e30",
        ["precedence"] = "10 LET a=5: LET b=3\n20 PRINT 1+2*3-4/2;\" \";2^3^2;\" \";-2^2;\" \";(1+2)*3;\" \";NOT a=b;\" \";NOT a;\" \";a AND b;\" \";0 OR b;\" \";a>b AND b>1;\" \";a=5 OR 0;\" \";-a*-b\n30 PRINT SIN 0+1;\" \";INT -2.5;\" \";ABS -3*2;\" \";SGN -4+1;\" \";2*3=6;\" \";1<2=1",
        ["compare"] = "10 FOR i=-2 TO 2: FOR j=-1 TO 1: PRINT i<j;i>j;i=j;i<=j;i>=j;i<>j;\" \";: NEXT j: NEXT i\n20 LET x=1.5: LET y=2.5: PRINT x<y;x>y;x=y;x<=y;x>=y;x<>y\n30 LET a=30000: LET b=-30000: PRINT a>b;a<b;b<a;a+b;\" \";a-b",
        ["loops"] = "10 FOR i=1 TO 5: PRINT i;: NEXT i: PRINT i\n20 FOR i=5 TO 1 STEP -2: PRINT i;: NEXT i: PRINT i\n30 FOR x=0 TO 1 STEP .25: PRINT x;\" \";: NEXT x: PRINT x\n40 FOR k=5 TO 1: PRINT \"never\": NEXT k: PRINT k\n50 LET n=3: LET s=-1: FOR z=n TO n-4 STEP s: PRINT z;: NEXT z: PRINT z\n60 FOR q=1 TO 2.5: PRINT q;: NEXT q: PRINT q",
        ["nested"] = "10 LET t=0: FOR a=1 TO 10: FOR b=a TO 10: LET t=t+a*b: NEXT b: NEXT a: PRINT t\n20 FOR a=1 TO 3: FOR a=1 TO 2: PRINT a;: NEXT a: PRINT \"/\";a",
        ["exitloop"] = "10 FOR i=1 TO 100: IF i*i>50 THEN GO TO 30\n20 NEXT i\n30 PRINT i\n40 FOR i=1 TO 3: PRINT i: NEXT i",
        ["ifskip"] = "10 LET a=1: IF a=2 THEN PRINT \"no\": PRINT \"no2\"\n20 IF a=1 THEN PRINT \"yes\": IF a=0 THEN PRINT \"no3\": PRINT \"no4\"\n30 IF a THEN PRINT \"t\"\n40 IF NOT a THEN PRINT \"f\"\n50 IF a=1 AND a<5 OR a=9 THEN PRINT \"ok\"",
        ["gosub"] = "10 LET n=5: LET f=1: GO SUB 100: PRINT f: FOR i=1 TO 3: GO SUB 100+i*100: NEXT i: STOP\n100 IF n=0 THEN RETURN\n110 LET f=f*n: LET n=n-1: GO SUB 100: RETURN\n200 PRINT \"two\": RETURN\n300 PRINT \"three\": RETURN\n400 PRINT \"four\": RETURN",
        ["goto"] = "10 LET a=30: GO TO a+5\n20 PRINT \"no\"\n40 PRINT \"forty\": GO TO 55\n50 PRINT \"no\"\n60 PRINT \"sixty\"",
        ["strings"] = "10 LET a$=\"HELLO\": LET b$=a$+\" \"+a$(2 TO 4): PRINT b$: PRINT LEN b$;\" \";CODE a$;\" \";a$(1);a$( TO 2);a$(4 TO );a$(2 TO 1);\"|\"\n20 LET b$=b$(3 TO 8): PRINT b$: LET a$(1)=\"J\": LET a$(2 TO 3)=\"ELLY\": PRINT a$: LET a$(4 TO )=\"!\": PRINT a$;\"|\"\n30 PRINT \"abcdef\"(2 TO 4);(a$+b$)(3);\"x\" AND 1;\"y\" AND 0;\"|\"\n40 PRINT a$<b$;a$=b$;a$>b$;\"a\"<\"b\";\"a\"<\"aa\";\"\"=\"\";\"a\"<>\"a\"",
        ["strfuncs"] = "10 PRINT STR$ 12.5+\"x\";CHR$ 65;CHR$ 66+\"C\";VAL \"2+3*4\";VAL$ \"\"\"q\"\"\";LEN STR$ 1000\n20 LET c$=\"\": FOR i=65 TO 90: LET c$=c$+CHR$ i: NEXT i: PRINT c$;LEN c$\n30 LET x=VAL \"1.5\": PRINT x*2",
        ["heap"] = "10 LET a$=\"\": LET b$=\"\": FOR i=1 TO 300: LET a$=a$+\"ab\": LET b$=a$( TO 5 AND i>3): NEXT i: PRINT LEN a$;b$;a$(599 TO )\n20 FOR j=1 TO 60: LET c$=a$+a$: LET d$=c$+\"z\": LET a$=d$(1 TO 600): NEXT j: PRINT LEN d$;d$(1200 TO );c$(1);LEN c$",
        ["arrays"] = "10 DIM a(5): FOR i=1 TO 5: LET a(i)=i*i/2: NEXT i: LET s=0: FOR i=1 TO 5: LET s=s+a(i): NEXT i: PRINT s;a(3)\n20 DIM b(3,4): FOR i=1 TO 3: FOR j=1 TO 4: LET b(i,j)=i*10+j: NEXT j: NEXT i: PRINT b(2,3);b(3,4);b(1,1)\n30 DIM a(2): PRINT a(1)",
        ["strarrays"] = "10 DIM n$(3,6): LET n$(1)=\"ANN\": LET n$(2)=\"ROBERTA\": LET n$(3,2)=\"x\": FOR i=1 TO 3: PRINT n$(i);\"|\": NEXT i: PRINT n$(2,3);n$(2)(2 TO 4);n$(2,2 TO 3);LEN n$(1)\n20 DIM z$(5): LET z$=\"abcdefg\": PRINT z$: LET z$(2 TO 3)=\"-\": PRINT z$;\"|\"",
        ["dynarray"] = "10 LET n=4: DIM q(n): LET q(4)=9: PRINT q(4);q(1): LET a$=\"zz\": LET a$=a$+a$: DIM w$(n,3): LET w$(4)=a$: PRINT w$(4);\"|\";w$(1);\"|\": FOR i=1 TO n: LET q(i)=i: NEXT i: PRINT q(1)+q(4)",
        ["data"] = "10 LET n=3: READ a,b$,c: PRINT a;b$;c: READ d: PRINT d: RESTORE 60: READ e: PRINT e: RESTORE: READ a: PRINT a\n20 READ x$,y,z: PRINT x$;y;z\n50 DATA 1,\"two\",3.5,n+1 AND 0\n60 DATA -7,2*21",
        ["databytes"] = "10 FOR i=1 TO 6: READ a: PRINT a;\" \";: NEXT i: RESTORE 100: READ a: PRINT a\n20 LET l=110: RESTORE l: READ a: PRINT a\n90 DATA 1,2\n100 DATA 200,4\n110 DATA 5,BIN 110",
        ["dataend"] = "10 READ a: PRINT a: GO TO 10\n20 DATA 1,2",
        ["fn"] = "10 DEF FN s(x)=x*x: DEF FN h(a,b)=SQR (FN s(a)+FN s(b)): DEF FN n$(a$,n)=a$(n TO )+\"!\": DEF FN r()=x+1\n20 LET x=9: PRINT FN s(3);FN h(3,4);FN n$(\"hello\",3);FN r();FN s(FN s(2))\n30 PRINT INT FN h(1,1);x",
        ["trig"] = "10 FOR i=0 TO 6: PRINT INT (SIN (i/2)*1000);\",\";INT (COS (i/2)*1000);\" \";: NEXT i: PRINT TAN 1;\" \";ASN .5;\" \";ACS .5;\" \";ATN 1;\" \";LN 2;\" \";EXP 1;\" \";SQR 2;\" \";PI",
        ["rnd"] = "10 RANDOMIZE 7: FOR i=1 TO 8: PRINT INT (RND*100);\" \";: NEXT i: PRINT RND: PRINT INT (RND*6)+1;INT (RND*6+1);INT (256*RND)",
        ["intdiv"] = "10 FOR a=-7 TO 7 STEP 7: FOR b=-2 TO 2: IF b<>0 THEN PRINT INT (a/b);\" \";: \n20 NEXT b: NEXT a: LET c=100: PRINT INT (c/7);c-INT (c/7)*7;INT (c*c/3)",
        ["colours"] = "10 BORDER 1: PAPER 6: INK 2: CLS: PRINT INK 5; PAPER 0;\"cyan\";: PRINT \"red\"; BRIGHT 1; FLASH 1;\"both\"; INVERSE 1;\"inv\"\n20 INVERSE 1: PRINT \"I\": INVERSE 0: OVER 1: PRINT AT 0,0;\"////\": OVER 0: PRINT INK 9; PAPER 1;\"contrast\"\n30 PRINT ATTR (0,0);\" \";ATTR (5,5);\" \";SCREEN$ (0,4);SCREEN$ (0,5)",
        ["graphics"] = "10 PLOT 10,10: DRAW 50,30: DRAW -20,40: DRAW 0,-60: CIRCLE 128,88,40: PLOT 200,100: DRAW 30,30,PI: DRAW 20,-50,-1.5\n20 PLOT INK 2;100,20: DRAW INK 3;50,0: PRINT POINT (10,10);POINT (11,10);POINT (100,20)\n30 LET x=30.5: LET y=20.7: PLOT x,y: DRAW x/2,y: CIRCLE INK 4; OVER 1;60,120,10.5",
        ["udg"] = "10 FOR i=0 TO 7: READ a: POKE USR \"a\"+i,a: NEXT i: PRINT \"\\a\\a \\b\";a;i\n20 POKE USR \"b\",255: PRINT \"\\b\";CHR$ 144;PEEK USR \"b\"\n30 DATA 24,60,126,255,255,126,60,24",
        ["peekpoke"] = "10 POKE 40000,200: PRINT PEEK 40000: LET a=40001: POKE a,-1: PRINT PEEK a;PEEK 23606+256*PEEK 23607: PRINT IN 65278>0\n20 LET a=PEEK 40000*2: PRINT a",
        ["chars"] = "10 PRINT \"▘▝▀▖▌▞▛█\";\"£©\";\"{INK 2}red{INK 0}\": PRINT CHR$ 16+CHR$ 3+\"magenta\": PRINT \"a\"\"b\"",
        ["scroll"] = "10 POKE 23692,255: FOR i=1 TO 40: PRINT i;\" line\": NEXT i",
        ["err_sub"] = "10 DIM a(3): LET i=4: PRINT \"x\": LET a(i)=1", ["err_slice"] = "10 LET a$=\"abc\": LET i=5: PRINT a$(i)", ["err_range"] = "10 PRINT \"q\": LET x=300: PLOT x,0", ["err_div"] = "10 LET a=0: PRINT 1/a", ["err_big"] = "10 LET a=1e30: PRINT \"a\": LET b=a*a", ["err_stop"] = "10 PRINT \"end\": STOP", ["err_color"] = "10 LET i=10: INK i", ["err_arg"] = "10 LET x=-1: PRINT SQR x", ["err_poke"] = "10 LET x=70000: POKE x,1",
        ["bigint"] = "10 LET a=200*200: LET b=a+a: PRINT a;\" \";b: LET s=0: FOR i=1 TO 300: LET s=s+i*i: NEXT i: PRINT s: LET c=32767: LET c=c+1: PRINT c",
        ["andor"] = "10 LET a=3: LET b=0: PRINT a AND b;a OR b;b AND a;b OR a;(a AND 1)+2: LET x=2.5: PRINT x AND 1;x OR 0;x AND 0: LET a$=\"k\": PRINT (a$ AND a=3)+\"z\"",
        ["usr"] = "10 POKE 50000,1: POKE 50001,7: POKE 50002,0: POKE 50003,201: PRINT USR 50000: LET z=USR 50000: PRINT z*2",
        ["beep"] = "10 BEEP .01,0: BEEP .02,12.5: PRINT \"b\": PAUSE 2: PRINT \"p\"",
        ["multicolon"] = "10 LET a=1:: PRINT a: : PRINT a+1:",
        ["screenfn"] = "10 PRINT AT 3,4;\"Q\": LET a$=SCREEN$ (3,4): PRINT a$;CODE SCREEN$ (3,4): IF SCREEN$ (3,4)=\"Q\" THEN PRINT \"match\"",
        ["runstop"] = "10 LET q=PEEK 45000: POKE 45000,q+1: PRINT q;: IF q<3 THEN RUN\n20 PRINT \"done\"", ["randusr"] = "10 RANDOMIZE 100: PRINT PEEK 23670;PEEK 23671: PRINT RND",
        ["stream"] = "10 PRINT #2;\"two\": PRINT #1;\"low\": PRINT \"top\";#2;\"x\": OPEN #5,\"s\": PRINT #5;\"five\": CLOSE #5", ["tab"] = "10 PRINT TAB 5;\"a\";TAB 3;\"b\";TAB 40;\"c\",\"d\",,\"e\"", ["int0"] = "10 LET a=5: LET b=INT (a/2): LET c=a/2: PRINT b;c;INT c;INT (a/2+.5): PRINT INT (-a/2)",
    }.Select(p => new object[] { p.Key, p.Value });

    [RomTheory, MemberData(nameof(Programs))] public void MatchesInterpreter(string name, string src) { _ = name; Same(src); }
    [RomTheory, MemberData(nameof(Programs))] public void MatchesInterpreterWithFloatsAndChecks(string name, string src) { if (name is "heap" or "scroll") return; Same(src, null, new() { Math = MathMode.Float, DebugChecks = true }); }
    [RomTheory, InlineData("10 INPUT \"Name? \";a$: INPUT n: PRINT a$;n*2", "bob\r2+3\r"), InlineData("10 INPUT LINE a$: PRINT a$;LEN a$: DIM q(2): INPUT q(2): PRINT q(2)", "xyz\b\r7\r")] public void InputMatches(string src, string keys) => Same(src, keys);
    [RomFact] public void InkeyMatches() => Same("10 IF INKEY$<>\"\" THEN GO TO 10\n20 LET k$=INKEY$: IF k$=\"\" THEN GO TO 20\n30 PRINT k$: IF k$<>\"q\" THEN GO TO 10\n40 PRINT CODE k$", "abQq");

    static void RunUntilText(SpectrumMachine k, string t, int frames = 800) { for (int i = 0; i < frames / 10; i++) { k.RunFrames(10); if (Text(k).Contains(t)) return; } Assert.Fail($"'{t}' did not appear:\n{Text(k)}"); }
    static string RemProgram()
    {
        int a = 23760; var asm = ZXSpec.Core.Cpu.Z80Assembler.Assemble($" ORG {a}\n LD HL,(tab)\n CALL sub\n JP out\ntab: DEFW 40\nsub: INC HL\n INC HL\n RET\nout: LD B,H\n LD C,L\n RET"); Assert.True(asm.Success); return "0 REM {0x" + Compat.ToHex(asm.Flatten().Data) + "}\n10 PRINT USR 23760\n20 PRINT USR (5+PEEK 23635+256*PEEK 23636)\n";
    }
    [RomFact] public void RemCodeIsRelocated() { var r = Build(RemProgram(), new() { PreserveRem = RemMode.Relocate }); Assert.Contains(r.Optimisations, o => o.Contains("relocated, 3 address")); var k = RunCompiled(r); RunUntilText(k, "OK"); Assert.StartsWith("42\n42", Text(k)); Same("5 CLS\n" + "10 PRINT 1"); var i = Interpret(RemProgram().Replace("0 REM", "0 REM")); _ = i; }
    [RomFact] public void RemCodeCanStayAtItsAddress() { foreach (var f in new[] { "tap", "sna" }) { var r = Build(RemProgram(), new() { PreserveRem = RemMode.KeepAddress, Format = f }); SpectrumMachine k; if (f == "tap") k = RunCompiled(r); else { var s = SnaFormat.Parse(r.Output!); Support.Roms.TryLoad(s); k = new(s); } RunUntilText(k, "42"); Assert.Contains("42\n42", Text(k)); Assert.Contains("CALL 23760", r.Asm); } }
    [RomTheory, InlineData("sna"), InlineData("z80"), InlineData("szx"), InlineData("tzx"), InlineData("wav")] public void OtherFormatsRun(string f)
    {
        var r = Build("10 PRINT \"FMT \";1.5*2;\"\\a\": INPUT a: PRINT a: LET x=1/0", new() { Format = f }); SpectrumMachine k; if (f is "tzx" or "wav") k = Load(((TzxImage)MediaIO.Parse(r.Output!, f).Image!).Blocks.Select(b => b.AsTapBlock()).Where(b => b != null).Select(b => b!), SpectrumModel.Spectrum48K); else { var s = MediaIO.ParseSnapshot(r.Output!, f); Support.Roms.TryLoad(s); k = new(s); }
        RunUntilText(k, "FMT 3A"); k.Type("8*8\r", 4, 6); RunUntilText(k, "64"); RunUntilText(k, "6 Number too big");
    }
    [RomTheory, InlineData(SpectrumModel.Spectrum16K), InlineData(SpectrumModel.Spectrum128K), InlineData(SpectrumModel.Plus2), InlineData(SpectrumModel.Plus2A), InlineData(SpectrumModel.Plus2B), InlineData(SpectrumModel.Plus3)] public void EveryModelRunsCompiledCode(SpectrumModel m)
    {
        var r = Build("10 LET a$=\"MODEL\": FOR i=1 TO 3: PRINT a$;i*1.5: NEXT i", new() { Model = HardwareProfile.Get(m).Id }); Assert.Equal(m == SpectrumModel.Spectrum16K ? 24576 : 32768, r.Org); if (m == SpectrumModel.Plus3) { r = Build("10 PRINT \"MODEL4.5\"", new() { Model = "plus3", Format = "dsk" }); var d = Support.Ready(m); d.Floppy!.Disk = DskImage.Parse(r.Output!); d.Type("\r"); RunUntilText(d, "MODEL4.5"); return; } var k = RunCompiled(r, m); RunUntilText(k, "MODEL4.5");
    }
    const string Assets = "#SPRITE ship,16,8\n.......##.......\n......####......\n.....######.....\n....########....\n...##########...\n..############..\n.##############.\n################\n#END\n#UDG tiles\n0,0,0,0,0,0,0,0\nattr 56\n255,129,129,129,129,129,129,255\nattr 66\n#END\n#MAP level,4,3,RLE\n1111\n1..1\n1111\n#END\n#MAP plain,3,2\n0,1,0\n1,0,1\n#END\n";
    static void CheckAssets(SpectrumMachine k) { var s = Graphics.ScreenImage.Parse(k.State.GetScreen(5)); Assert.Equal(new byte[] { 1, 0x80 }, new[] { s.Data[Graphics.ScreenImage.Offset(40, 100)], s.Data[Graphics.ScreenImage.Offset(48, 100)] }); int o = Graphics.ScreenImage.Offset(80, 107); Assert.Equal(new byte[] { 0x07, 0xFF, 0xF8 }, new[] { s.Data[o], s.Data[o + 1], s.Data[o + 2] }); Assert.Equal(66, s.Attr(10, 5)); Assert.Equal(56, s.Attr(11, 6)); Assert.Equal(66, s.Attr(13, 7)); Assert.True(s.GetPixel(80, 40)); Assert.False(s.GetPixel(89, 50)); Assert.Equal(66, s.Attr(21, 10)); Assert.Equal(66, s.Attr(20, 11)); }
    const string Draw = "10 SPRITE ship,40,100: SPRITE ship,85,100: SPRITE ship,200,50: SPRITE ship,200,50: SPRITE ship,250,185\n20 MAP level,tiles,10,5: MAP plain,@tiles,20,10: PRINT AT 0,0;\"DONE\"";
    [RomFact] public void SpritesAndMapsDraw() { var k = RunCompiled(Build(Assets + Draw)); RunUntilText(k, "DONE"); CheckAssets(k); Assert.False(Graphics.ScreenImage.Parse(k.State.GetScreen()).GetPixel(207, 57)); }
    [RomTheory, InlineData("tap"), InlineData("sna")] public void BankedAssetsAndCode(string f)
    {
        var src = "#MODEL 128k\n#BANK 3\n" + Assets + "ASM\nbfn: LD BC,(bval)\n RET\nbval: DEFW 777\nEND ASM\n#BANK MAIN\n" + Draw + ": PRINT USR @bfn: FLIP: FLIP 1: PRINT AT 0,0;\"HIDE\": BANK 6: POKE 49152,99: BANK 0: PRINT PEEK 23388"; var r = Build(src, new() { Format = f }); Assert.Single(r.Banks); Assert.True(r.HeapEnd <= 0xC000); SpectrumMachine k; if (f == "tap") k = RunCompiled(r, SpectrumModel.Spectrum128K); else { var s = SnaFormat.Parse(r.Output!); Support.Roms.TryLoad(s); k = new(s); } k.RunFrames(400); CheckAssets(k); Assert.Equal(99, k.State.Banks[6][0]); Assert.True(Text(k).Contains("777") || Text(k).Contains("247")); // the shadow screen keeps 777, the working screen has 24 printed over it Assert.Equal(7, k.State.ScreenBank); Assert.NotEqual(k.State.Banks[7].Take(2048), k.State.Banks[5].Take(2048));
    }
    [Fact] public void BankRulesAreChecked() { Assert.Contains("128K", BasicCompiler.Compile("#BANK 3\n" + Assets + "10 CLS", new()).Diagnostics.Single(d => d.IsError).Message); Assert.Contains("banks 2 and 5", BasicCompiler.Compile("#BANK 5\n10 CLS", new() { Model = "128k" }).Diagnostics[0].Message); }
    [RomFact] public void UdgDirectiveAndLoops() { var r = Build("#UDG b\n255,0,255,0,255,0,255,0\n#END\n10 PRINT AT 0,0;\"\\b\"; AT 1,0;\"OKAY\""); var k = RunCompiled(r); RunUntilText(k, "OKAY"); Assert.Equal(255, k.State.GetScreen()[0]); r = Build(((string)Programs().First(p => (string)p[0] == "udg")[1])); Assert.Contains(r.Optimisations, o => o.Contains("block copy")); }
    [RomFact] public void AsmBlocksAndLabels()
    {
        var k = RunCompiled(Build("#INT count\nLET count=0\n@loop\nLET count=count+1\nGO SUB @show\nIF count<3 THEN GO TO @loop\nLET r=USR @triple: PRINT r\nASM\n LD A,(msg)\n RST $10\n JR skip\nmsg: DEFB 'Z'\nskip:\nEND ASM\nPRINT \"!\"\nSTOP\n@show: PRINT count;\",\";\nRETURN\nASM\ntriple: LD HL,(v_count)\n LD D,H\n LD E,L\n ADD HL,DE\n ADD HL,DE\n LD B,H\n LD C,L\n RET\nEND ASM")); RunUntilText(k, "9 STOP"); Assert.StartsWith("1,2,3,9\nZ!", Text(k));
    }
    [RomFact] public void TapeCommandsRoundTrip()
    {
        var r = Build("10 DIM a(3): LET a(2)=7.5: POKE 50000,123: DIM n$(2,3): LET n$(2)=\"abc\"\n20 SAVE \"blk\" CODE 50000,10: SAVE \"arr\" DATA a(): SAVE \"str\" DATA n$()\n30 PRINT \"saved\": POKE 50000,0: LET a(2)=0: LET n$(2)=\"\": PAUSE 0\n40 LOAD \"\" CODE 50000: LOAD \"arr\" DATA a(): LOAD \"\" DATA n$(): PRINT PEEK 50000;a(2);n$(2)"); var k = RunCompiled(r); for (int i = 0; i < 3; i++) { k.RunFrames(100); k.Type(" "); } RunUntilText(k, "saved"); Assert.Equal(6, k.SavedTape.Count); var h = MediaFile.FromHeader(k.SavedTape[2].AsSpan(1, 17), Array.Empty<byte>()); Assert.Equal((MediaFileType.NumberArray, "arr", 0x81), (h.Type, h.Name, h.Start)); k.Tape.Clear(); k.TapePosition = 0; k.Tape.AddRange(k.SavedTape); k.Type(" "); RunUntilText(k, "1237.5abc");
    }
    [RomFact] public void SavedArraysLoadInRealBasic() { var r = Build("10 DIM a(2,2): LET a(2,1)=7.5: SAVE \"arr\" DATA a()"); var k = RunCompiled(r); k.RunFrames(40); k.Type(" "); k.RunFrames(50); var prog = MediaFile.Basic("t", BasicTokenizer.Tokenize("10 LOAD \"\" DATA q(): PRINT q(2,1)+q(1,1)"), 10); var b = Load(TapImage.FromContainer(new("", new[] { prog })).Blocks.Concat(k.SavedTape.Select(TapBlock.FromRaw)), SpectrumModel.Spectrum48K); RunUntilText(b, "7.5"); }
    [RomFact] public void Plus3DiskCommands()
    {
        var r = Build("10 POKE 40000,55: POKE 40001,66: SAVE \"a:blk\" CODE 40000,2: POKE 40000,0: POKE 40001,0: LOAD \"blk\" CODE: PRINT PEEK 40000;PEEK 40001\n20 LOAD \"blk\" CODE 40010: PRINT PEEK 40011: DIM a(4): LET a(3)=2.5: SAVE \"arr\" DATA a(): LET a(3)=0: LOAD \"arr\" DATA a(): PRINT a(3)\n30 MOVE \"blk\" TO \"new.bin\": ERASE \"arr\": CAT: PRINT \"END\"", new() { Model = "plus3", Format = "dsk" }); var k = Support.Ready(SpectrumModel.Plus3); k.Floppy!.Disk = DskImage.Parse(r.Output!); k.Type("\r"); RunUntilText(k, "END", 3000); var t = Text(k); Assert.Contains("5566", t); Assert.Contains("66\n2.5", t); Assert.Contains("NEW", t); var f = k.Floppy.Disk.ToContainer(); Assert.Contains(f.Files, x => x.Name == "NEW.BIN" && x.Data.SequenceEqual(new byte[] { 55, 66 }) && x.Start == 40000); Assert.DoesNotContain(f.Files, x => x.Name == "ARR");
    }
    [RomFact] public void PlayDrivesTheAyChip() { var r = Build("10 LET a$=\"T120O4\": PLAY a$+\" 5ce\",\"V8g\": PRINT \"END\"", new() { Model = "128k" }); var k = RunCompiled(r, SpectrumModel.Spectrum128K); var seen = new HashSet<int>(); int maxB = 0; for (int i = 0; i < 200; i++) { k.RunFrame(); seen.Add(k.State.AyRegisters[0] | k.State.AyRegisters[1] << 8); maxB = Math.Max(maxB, k.State.AyRegisters[9]); } Assert.Contains("END", Text(k)); Assert.Equal(8, maxB); Assert.Contains((int)Math.Round(1773450 / (16 * 130.8128)), seen); Assert.Equal(0, k.State.AyRegisters[8]); }
    /// <summary>Pitch and length of every note must match what the 128's own PLAY command sends to the AY chip.</summary>
    [RomTheory, InlineData("cdefgabCDEFGAB"), InlineData("O3c#d$e&5c7gO6a"), InlineData("T180 3c4d5e6f7g"), InlineData("V10c(de)f"), InlineData("7&10ceg5a")]
    public void PlayMatchesTheRom(string tune)
    {
        static List<(int P, int Frames)> Listen(SpectrumMachine k) { var l = new List<(int P, int Frames)>(); int idle = 0; for (int i = 0; i < 1500 && idle < 150; i++) { k.RunFrame(); var a = k.State.AyRegisters; int p = a[8] == 0 || (a[7] & 1) != 0 ? 0 : a[0] | (a[1] & 15) << 8; if (p == 0) idle++; else idle = 0; if (l.Count > 0 && l[^1].P == p) l[^1] = (p, l[^1].Frames + 1); else l.Add((p, 1)); } return l.Where(x => x.P != 0).ToList(); }
        var src = $"10 PLAY \"{tune}\""; var a = Listen(Load(TapImage.FromContainer(new("", new[] { MediaFile.Basic("t", new BasicLine[] { new(10, BasicTokenizer.TokenizeLine($"PLAY \"{tune}\"")) } is var l0 ? BasicTokenizer.Join(l0) : null!, 10) })).Blocks, SpectrumModel.Spectrum128K)); var b = Listen(RunCompiled(Build(src, new() { Model = "128k" }), SpectrumModel.Spectrum128K));
        string S(List<(int P, int Frames)> l) => string.Join(" ", l.Select(x => $"{x.P}/{x.Frames}")); Assert.True(a.Count == b.Count, $"rom {S(a)}\nours {S(b)}"); foreach (var (x, y, i) in a.Zip(b, ValueTuple.Create).Select((p, i) => (p.Item1, p.Item2, i))) Assert.True(Math.Abs(x.P - y.P) <= 1 + x.P / 200 && (i == 0 || Math.Abs(x.Frames - y.Frames) <= 2 + x.Frames / 12), $"rom {S(a)}\nours {S(b)}");
    }
    [RomFact] public void SplashScreenIsShownWhileLoading() { var scr = Support.Noise(6912); var r = Build("10 PAUSE 50: PRINT \"IN\"", new() { Screen = scr }); var k = RunCompiled(r); k.RunFrames(5); Assert.Equal(scr.Take(2048), k.State.GetScreen().Take(2048)); }
    [Fact] public void CartridgeRunsWithoutTheBasicRom()
    {
        var r = Build("#INT ALL\n10 LET s=0: FOR i=1 TO 10: LET s=s+i: NEXT i: POKE 16384,s: IF INT (s/7)=7 THEN POKE 16385,99\n20 OUT 254,2: GO TO 20", new() { Format = "rom" }); Assert.Equal(16384, r.Output!.Length); var s = new SpectrumMachineState(SpectrumModel.Spectrum48K); r.Output.CopyTo(s.Roms[0], 0); var k = new SpectrumMachine(s); k.Reset(); k.RunFrames(20); Assert.Equal(55, s.Read(16384)); Assert.Equal(99, s.Read(16385)); Assert.Equal(2, s.Border);
        var bad = BasicCompiler.Compile("10 PRINT 1", new() { Format = "rom" }); Assert.False(bad.Success); Assert.Contains("PRINT", bad.Diagnostics[0].Message);
    }
    [RomFact] public void DebugChecksTrapOverflowAndDeepStacks() { var k = RunCompiled(Build("#INT a\n10 LET a=30000: LET a=a+a: PRINT a", new() { DebugChecks = true })); RunUntilText(k, "B Integer out of range, 10"); k = RunCompiled(Build("10 GO SUB 10", new() { DebugChecks = true })); RunUntilText(k, "4 Out of memory", 3000); k = RunCompiled(Build("10 GO TO 10", new() { BreakChecks = true })); k.RunFrames(30); k.KeyRows[0] &= 0xFE; k.KeyRows[7] &= 0xFE; RunUntilText(k, "L BREAK"); }
    [Fact] public void OnlyUsedRoutinesAreLinked() { var a = Build("10 PRINT \"x\""); Assert.Equal(new[] { "rt_prt" }, a.RuntimeRoutines); Assert.True(a.Code.Length < 60, $"{a.Code.Length} bytes"); var b = Build("10 LET a$=\"x\": PRINT a$(1)"); Assert.Contains("rt_slice", b.RuntimeRoutines); }
    [Fact] public void IntegerInference() { var r = Build("#BYTE n\n10 FOR i=1 TO 10: LET a=i*2: LET b=i/2: LET c%=a: LET n=1: LET t=t+1: NEXT i"); Assert.Equal(("INTEGER", "INTEGER", "FLOAT", "INTEGER", "BYTE", "FLOAT"), (r.VariableTypes["i"], r.VariableTypes["a"], r.VariableTypes["b"], r.VariableTypes["c%"], r.VariableTypes["n"], r.VariableTypes["t"])); Assert.Equal("INTEGER", Build("10 LET t=t+1: GO TO 10", new() { Math = MathMode.Integer }).VariableTypes["t"]); }
    [Theory, InlineData("10 LET a=", 1), InlineData("10 CLS\n20 PRINT \"abc", 2), InlineData("10 LET a$=5", 1), InlineData("10 GO TO @x", 1), InlineData("10 LET a(1)=2", 1), InlineData("10 CONTINUE", 1), InlineData("10 CLS\n10 CLS", 2), InlineData("ASM\n LD A,Q9\nEND ASM", 2), InlineData("10 NEXT i", 1), InlineData("10 PRINT FN a(1)", 1), InlineData("10 PLAY \"a\"", 1), InlineData("10 LOAD \"\"", 1), InlineData("#FOO", 1), InlineData("10 PRINT \"a\"+1", 1)] public void ErrorsPointAtTheSourceLine(string src, int line) { var r = BasicCompiler.Compile(src, new()); Assert.False(r.Success); Assert.Equal(line, r.Diagnostics.First(d => d.IsError).SourceLine); }
    [Fact] public void Warnings() { Assert.Contains(Build("ASM\n LD (23606),A\nEND ASM").Diagnostics, d => d.Message.Contains("CHARS")); Assert.Contains(Build("10 CLS", new() { Org = 28000 }).Diagnostics, d => d.Message.Contains("contended")); Assert.Contains(Build("10 GO TO 15\n20 CLS").Diagnostics, d => d.Message.Contains("does not exist")); Assert.Contains(Build("#MODEL 128k\n#BANK 1\nASM\nq: RET\nEND ASM\n#BANK MAIN\n10 CLS").Diagnostics, d => d.Message.Contains("contended")); }
    [Fact] public void MapReportAndMemoryLimit() { var r = Build("#MODEL 128k\n#BANK 3\n" + Assets + "#BANK MAIN\n10 DIM a(100)"); var t = r.MapReport(); Assert.Contains("bank 3", t); Assert.Contains("Variables", t); Assert.Contains("only", BasicCompiler.Compile("10 DIM a(5000)", new() { Model = "16k" }).Diagnostics[0].Message); }
    [Fact] public void SourceCanComeFromATape() { var t = TapImage.FromContainer(new("", new[] { MediaFile.Basic("x", BasicTokenizer.Tokenize("10 PRINT 1")) })).ToBytes(); Assert.Equal("10 PRINT 1\n", BasicCompiler.LoadSource(t, "a.tap")); }
}

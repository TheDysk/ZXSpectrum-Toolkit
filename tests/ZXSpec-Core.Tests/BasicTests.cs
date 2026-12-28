using ZXSpec.Core.Basic;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Tests;

public class BasicTests
{
    [Theory, InlineData(0, "0000000000"), InlineData(1, "0000010000"), InlineData(-1, "00FFFFFF00"), InlineData(65535, "0000FFFF00"), InlineData(65536, "9100000000"), InlineData(0.5, "8000000000"), InlineData(-0.25, "7F80000000"), InlineData(0.1, "7D4CCCCCCD"), InlineData(1e30, "E449F2C9CD")] public void FloatEncoding(double v, string hex) { Assert.Equal(hex, Convert.ToHexString(SpectrumFloat.Encode(v))); Assert.Equal(v, SpectrumFloat.Decode(Convert.FromHexString(hex)), Math.Abs(v) * 1e-9 + 1e-12); }
    public static readonly string Listing = string.Join("\n", "1 REM Hello \"world\" \\a\\b", "10 LET a=1.5e3: LET b$=\"x\"\"y\"", "20 IF a>=2 AND b$<>\"\" THEN GO TO 40", "30 PRINT AT 1,2; INK 3;\"Hi\";TAB 5;a,b$'", "35 DEF FN f(x,y)=x*y+INT (RND*6)", "40 DATA 1,BIN 1010,-3,\"s\"", "50 PLOT 10,20: DRAW 5,5,PI", "60 LET x=FN f(3,4): LET k$=INKEY$", "70 PRINT \"{INK 2}red{PAPER 6}▘▟█\\  end\"", "80 OPEN #4,\"s\": PRINT #1;\"£©\": SAVE \"a\" CODE 1,2", "90 LET t=NOT a: LET c=SIN PI/2: GO SUB 100+a", "100 RETURN") + "\n";
    [Fact] public void ListingRoundTrips() { var b = BasicTokenizer.Tokenize(Listing); var t = BasicDetokenizer.Detokenize(b); Assert.Equal(b, BasicTokenizer.Tokenize(t)); Assert.Equal(t, BasicDetokenizer.Detokenize(BasicTokenizer.Tokenize(t))); }
    [Theory, InlineData("GOTO 10", "GO TO 10"), InlineData("print\"a\"", "PRINT \"a\""), InlineData("LET total=1", "LET total=1"), InlineData("IF x<=1THEN STOP", "IF x<=1 THEN STOP"), InlineData("LET forest=toad", "LET forest=toad"), InlineData("PRINT 5AND 3", "PRINT 5 AND 3")] public void KeywordSpellings(string s, string r) => Assert.Equal(r, BasicDetokenizer.Line(BasicTokenizer.TokenizeLine(s)));
    [Fact] public void ColourControlsAreReadable() { Assert.Equal("PRINT \"{AT 3,4}x{0x01}\"", BasicDetokenizer.Line(BasicTokenizer.TokenizeLine("PRINT \"{AT 3,4}x{0x01}\""))); }
    [Fact] public void HiddenNumbersAreRevealed() { var l = BasicTokenizer.TokenizeLine("LET a=1"); SpectrumFloat.Encode(24).CopyTo(l, l.Length - 5); Assert.Equal("LET a=24", BasicDetokenizer.Line(l)); }
    [Fact] public void Tokens128() { Assert.Equal("PLAY \"abc\"", BasicDetokenizer.Line(BasicTokenizer.TokenizeLine("PLAY \"abc\""), new() { Is128 = true })); Assert.Equal(0xA4, BasicTokenizer.TokenizeLine("PLAY \"a\"")[0]); }
    [Fact] public void AsciiMosaics() { var b = BasicTokenizer.TokenizeLine("PRINT \"\\' \\ '\\..\\::\""); Assert.Equal(new byte[] { 0x82, 0x81, 0x8C, 0x8F }, b[2..6]); }

    /// <summary>The real ROM's own tokeniser is the reference for ours.</summary>
    [RomFact]
    public void TokenisedProgramMatchesWhatTheRomRuns()
    {
        var k = Support.Boot(SpectrumModel.Spectrum48K); k.RunFrames(110); var prog = BasicTokenizer.Tokenize("10 DEF FN f(x)=x*x+BIN 101\n20 LET s=0: FOR i=1 TO 4: LET s=s+FN f(i): NEXT i\n30 PRINT s;\" \";1.5e2;\" \";.25");
        k.Tape.AddRange(Formats.TapImage.FromContainer(new("", new[] { Formats.MediaFile.Basic("t", prog, 10) })).Blocks.Select(b => b.ToRaw())); k.Type("j\"\"\r"); k.RunFrames(60); Assert.Contains("50 150 0.25", string.Join("\n", k.ReadScreenText()));
    }
}

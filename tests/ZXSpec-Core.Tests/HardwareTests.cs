using ZXSpec.Core.Cpu;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
using ZXSpec.Core.Roms;
namespace ZXSpec.Core.Tests;

public class HardwareTests
{
    [Fact] public void AllSevenModelsExist() => Assert.Equal(new[] { "16k", "48k", "128k", "plus2", "plus2a", "plus2b", "plus3" }, HardwareProfile.All.Select(p => p.Id));
    [Theory, InlineData("48", "48k"), InlineData("+3", "plus3"), InlineData("+2A", "plus2a"), InlineData("PLUS2", "plus2")] public void ParsesModelNames(string s, string id) => Assert.Equal(id, HardwareProfile.Parse(s).Id);
    [Fact] public void ContendedBanksFollowTheHardware() { Assert.Equal(new[] { 1, 3, 5, 7 }, HardwareProfile.Get(SpectrumModel.Plus2).ContendedBanks); Assert.Equal(new[] { 4, 5, 6, 7 }, HardwareProfile.Get(SpectrumModel.Plus3).ContendedBanks); var p = HardwareProfile.Get(SpectrumModel.Spectrum48K); Assert.True(p.IsAddressContended(0x4000)); Assert.False(p.IsAddressContended(0x8000)); }
    [Fact] public void ContentionPatternStartsAtFirstPixel() { var p = HardwareProfile.Get(SpectrumModel.Spectrum48K); Assert.Equal(0, p.ContentionDelay(14334)); Assert.Equal(new[] { 6, 5, 4, 3, 2, 1, 0, 0, 6 }, Enumerable.Range(14335, 9).Select(p.ContentionDelay)); Assert.Equal(0, p.ContentionDelay(14335 + 128)); Assert.Equal(6, p.ContentionDelay(14335 + 224)); Assert.Equal(0, p.ContentionDelay(14335 + 224 * 192)); }
    [Fact] public void Port7FFDPagesRamAndRom() { var s = new SpectrumMachineState(SpectrumModel.Spectrum128K); Assert.True(s.WritePagingPort(0x7FFD, 0x13)); Assert.Equal(9, s.SlotContents(0)); Assert.Equal(3, s.SlotContents(3)); s.WritePagingPort(0x7FFD, 0x20); s.WritePagingPort(0x7FFD, 7); Assert.Equal(0, s.SlotContents(3)); }
    [Theory, InlineData(1, 0, 1, 2, 3), InlineData(3, 4, 5, 6, 7), InlineData(5, 4, 5, 6, 3), InlineData(7, 4, 7, 6, 3)] public void Port1FFDAllRamModes(int v, int a, int b, int c, int d) { var s = new SpectrumMachineState(SpectrumModel.Plus3); s.WritePagingPort(0x1FFD, (byte)v); Assert.Equal(new[] { a, b, c, d }, Enumerable.Range(0, 4).Select(s.SlotContents)); }
    [Fact] public void Plus3SelectsFourRoms() { var s = new SpectrumMachineState(SpectrumModel.Plus3); for (int r = 0; r < 4; r++) { s.Port7FFD = (byte)((r & 1) << 4); s.Port1FFD = (byte)((r & 2) << 1); Assert.Equal(8 + r, s.SlotContents(0)); } }
    [Fact] public void Spectrum16KHasNoUpperRam() { var s = new SpectrumMachineState(SpectrumModel.Spectrum16K); s.Write(0x9000, 5); Assert.Equal(0, s.Read(0x9000)); s.Write(0x7000, 5); Assert.Equal(5, s.Read(0x7000)); }
    [Fact] public void ShadowScreen() { var s = new SpectrumMachineState(SpectrumModel.Spectrum128K); s.Banks[7][0] = 0xAA; Assert.Equal(0, s.GetScreen()[0]); s.Port7FFD = 8; Assert.Equal(0xAA, s.GetScreen()[0]); }

    [Fact] public void RomCatalogueHoldsOnlyHashes() { Assert.Equal(7, RomCatalog.All.Count); Assert.All(RomCatalog.All, r => { Assert.Equal(64, r.Sha256.Length); Assert.Equal(r.Size / 16384, r.BankSha256.Length); }); }
    [RomFact] public void RepositoryRecognisesEveryDevelopmentRom() { Assert.All(Support.Roms.Entries, e => Assert.Equal(RomStatus.Verified, e.Status)); foreach (var p in HardwareProfile.All) Assert.NotNull(Support.Roms.Find(p.Model)); }
    [Fact] public void UnknownRomIsReported() { var d = Directory.CreateTempSubdirectory(); try { File.WriteAllBytes(Path.Combine(d.FullName, "my48.rom"), new byte[16384]); File.WriteAllBytes(Path.Combine(d.FullName, "odd.rom"), new byte[100]); var r = new RomRepository(d.FullName); Assert.Equal(RomStatus.UnknownHash, Assert.Single(r.Entries).Status); Assert.NotNull(r.Find(SpectrumModel.Spectrum48K)); Assert.Null(r.Find(SpectrumModel.Plus3)); } finally { d.Delete(true); } }
    [Fact] public void Crc32KnownValue() => Assert.Equal(0xCBF43926u, Crc32.Compute("123456789"u8));

    [RomTheory, InlineData(SpectrumModel.Spectrum16K, "1982"), InlineData(SpectrumModel.Spectrum48K, "1982"), InlineData(SpectrumModel.Spectrum128K, "128 BASIC"), InlineData(SpectrumModel.Plus2, "128 BASIC"), InlineData(SpectrumModel.Plus2A, "+3 BASIC"), InlineData(SpectrumModel.Plus2B, "+3 BASIC"), InlineData(SpectrumModel.Plus3, "+3 BASIC")]
    public void EveryModelBoots(SpectrumModel m, string expect) { var k = Support.Boot(m); k.RunFrames(260); var t = string.Join("\n", k.ReadScreenText()); if (m <= SpectrumModel.Spectrum48K) Assert.Contains(expect, t); else { var img = Graphics.ScreenImage.Parse(k.State.GetScreen()); Assert.True(img.Data.Take(6144).Count(b => b != 0) > 300); Assert.Contains((byte)0x68, img.Data.Skip(6144)); } }
    [RomTheory, InlineData(SpectrumModel.Spectrum16K, 0x7FFF - 168), InlineData(SpectrumModel.Spectrum48K, 0xFFFF - 168)]
    public void SynthesisedSystemVariablesMatchTheRealRom(SpectrumModel m, int ramTop)
    {
        var k = Support.Boot(m); k.RunFrames(150); var s = new SpectrumMachineState(m); SystemVariables.Initialise(s, ramTop);
        // Values that legitimately change while the ROM sits waiting for a key, or are left over from printing the copyright message.
        var skip = new HashSet<string> { "KSTATE", "LAST_K", "FRAMES", "MEMBOT", "TVDATA", "K_DATA", "DEST", "NMIADD", "BREG", "MODE", "FLAGS", "TV_FLAG", "T_ADDR", "STRLEN", "X_PTR", "PPC", "SUBPPC", "NSPPC", "S_TOP", "ERR_SP", "CURCHL", "K_CUR", "CH_ADD", "DF_CC", "S_POSN", "OLDPPC", "OSPCC", "E_PPC", "SEED", "COORDS", "LIST_SP", "NEWPPC", "NXTLIN", "ERR_NR", "DF_CCL", "SPOSNL", "ECHO_E", "PR_CC", "SCR_CT", "FLAGX", "FLAGS2", "RASP" };
        foreach (var v in SystemVariables.All.Where(v => !skip.Contains(v.Name))) Assert.True(k.State.ReadRange(v.Address, v.Size).SequenceEqual(s.ReadRange(v.Address, v.Size)), $"{v.Name}: rom {Convert.ToHexString(k.State.ReadRange(v.Address, v.Size))} ours {Convert.ToHexString(s.ReadRange(v.Address, v.Size))}"); Assert.Equal(k.State.ReadRange(23734, 21), s.ReadRange(23734, 21));
    }
}

public class CpuTests
{
    /// <summary>Every opcode must survive bytes -> text -> bytes.</summary>
    [Fact]
    public void EveryOpcodeReassemblesToTheSameBytes()
    {
        var pre = new List<byte[]> { Array.Empty<byte>(), new byte[] { 0xCB }, new byte[] { 0xED }, new byte[] { 0xDD }, new byte[] { 0xFD }, new byte[] { 0xDD, 0xCB, 0x85 }, new byte[] { 0xFD, 0xCB, 0x05 } }; int n = 0;
        foreach (var p in pre) for (int op = 0; op < 256; op++)
            {
                var b = p.Concat(new byte[] { (byte)op, 0x12, 0x34, 0x56 }).ToArray(); var i = Z80Decoder.Decode(b, 0, 0x8000); var text = i.ToText(); var r = Z80Assembler.Assemble(" ORG $8000\n " + text); Assert.True(r.Success, $"{Convert.ToHexString(b)} '{text}': {r.Errors.FirstOrDefault()}"); var got = r.Flatten().Data;
                Assert.Equal(Convert.ToHexString(b[..i.Length]), Convert.ToHexString(got)); n++;
            }
        Assert.Equal(1792, n);
    }
    [Theory, InlineData("LD A,(IX-5)", "DD7EFB"), InlineData("JR $", "18FE"), InlineData("SET 7,(IY+3),B", "FDCB03F8"), InlineData("EX AF,AF'", "08"), InlineData("ADD 5", "C605"), InlineData("SUB A,B", "90"), InlineData("LD BC,1+2*3", "010700"), InlineData("LD A,'A'", "3E41"), InlineData("JP HL", "E9"), InlineData("LD (HL),%101", "3605"), InlineData("DEFB \"Hi\",0,>$1234", "48690012"), InlineData("CP A,3", "FE03"), InlineData("IM 2", "ED5E"), InlineData("OUT (C),0", "ED71"), InlineData("RST 16", "D7")]
    public void AssemblesSyntaxVariants(string s, string hex) { var r = Z80Assembler.Assemble(" " + s); Assert.Empty(r.Errors); Assert.Equal(hex, Convert.ToHexString(r.Flatten().Data)); }
    [Fact] public void LabelsEquAndLocalLabels() { var r = Z80Assembler.Assemble("start: LD B,n\n.l DJNZ .l\nnext LD HL,start\n.l JR .l\nn EQU 7"); Assert.Empty(r.Errors); Assert.Equal("060710FE21008018FE", Convert.ToHexString(r.Flatten().Data)); }
    [Fact] public void ReportsErrorsWithLineNumbers() { var r = Z80Assembler.Assemble(" NOP\n LD A,nowhere\n FOO 3\n JR $9000\n LD A,300"); Assert.Equal(new[] { 2, 3, 4, 5 }, r.Errors.Select(e => e.Line)); }
    [Fact] public void BanksProduceSeparateSegments() { var r = Z80Assembler.Assemble(" ORG $8000\n NOP\n BANK 3\n ORG $C000\nx: DEFB 1,2\n BANK 255\n ORG $8001\n LD HL,x"); Assert.Equal("0021" + "00C0", Convert.ToHexString(r.Flatten().Data)); Assert.Equal("0102", Convert.ToHexString(r.Flatten(3).Data)); Assert.Equal(3, r.SymbolBanks["x"]); }
    [Theory, InlineData("DAA", 0x9A, 0, 0x00, 0x55)] public void DaaFlags(string op, int a, int f, int ra, int rf) { var s = new SpectrumMachineState(SpectrumModel.Spectrum48K); s.WriteRange(0x8000, Z80Assembler.Assemble(" " + op).Flatten().Data); var m = new SpectrumMachine(s); s.Regs.PC = 0x8000; s.Regs.A = (byte)a; s.Regs.F = (byte)f; m.Cpu.Step(); Assert.Equal(ra, s.Regs.A); Assert.Equal(rf, s.Regs.F); }
    [Fact] public void ContentionSlowsLowRamOnly()
    {
        long Run(int org)
        {
            var s = new SpectrumMachineState(SpectrumModel.Spectrum48K); s.WriteRange(org, Z80Assembler.Assemble("l: LD A,(HL)\n INC C\n JR l", null, org).Flatten().Data);
            s.Regs.PC = (ushort)org; s.Regs.HL = (ushort)(org + 100); var m = new SpectrumMachine(s); long n = 0; while (m.Cpu.T < 69888) { m.Cpu.Step(); n++; }
            return n;
        }
        Assert.True(Run(0x6000) < Run(0x9000) * 0.95);
    }
}

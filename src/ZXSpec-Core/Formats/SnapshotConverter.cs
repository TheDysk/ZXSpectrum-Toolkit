using ZXSpec.Core.Basic;
using ZXSpec.Core.Cpu;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Formats;

/// <summary>Moves programs between tapes and snapshots.</summary>
public static class SnapshotConverter
{
    const int StubAddress = 0x5700; // last 256 bytes of the bitmap: the only RAM the reloader has to sacrifice
    /// <summary>
    /// Builds a self-loading tape from a snapshot. A stub in the bottom of the screen reloads all RAM with the ROM loader and
    /// then restores every register, so 256 bytes of screen bitmap (one pixel row in the bottom eight lines) are lost.
    /// </summary>
    public static MediaContainer ToTape(SpectrumMachineState s, string name)
    {
        if (name.Length == 0) name = "snapshot"; var r = s.Regs; bool b128 = s.Profile.HasPort7FFD; var asm = new List<string> { $" ORG {StubAddress}", " DI", " LD SP,$57F8", " LD IY,$5C3A" }; var blocks = new List<byte[]>(); int lbl = 0;
        void Load(int a, byte[] d) { blocks.Add(d); asm.Add($" LD IX,{a}"); asm.Add($" LD DE,{d.Length}"); asm.Add(" CALL ld"); lbl++; }
        if (b128) for (int k = 0; k < 8; k++) if (k != 5 && k != 2) { asm.Add($" LD A,{0x10 | k}"); asm.Add(" LD BC,$7FFD"); asm.Add(" OUT (C),A"); Load(0xC000, s.Banks[k]); }
        Load(0x5800, s.Banks[5].AsSpan(0x1800).ToArray()); if (b128) Load(0x8000, s.Banks[2]); else if (s.Profile.RamKb > 16) Load(0x8000, s.Banks[2].Concat(s.Banks[0]).ToArray()); Load(0x4000, s.Banks[5].AsSpan(0, 0x1700).ToArray());
        if (b128) { asm.Add(" LD BC,$7FFD"); asm.Add($" LD A,{s.Port7FFD}"); if (s.Profile.HasPort1FFD) { asm.Add($" LD A,{s.Port1FFD}"); asm.Add(" LD BC,$1FFD"); asm.Add(" OUT (C),A"); asm.Add(" LD BC,$7FFD"); asm.Add($" LD A,{s.Port7FFD}"); } asm.Add(" OUT (C),A"); }
        asm.AddRange(new[] { $" LD A,{s.Border}", " OUT ($FE),A", " LD SP,regs", " POP BC", " POP DE", " POP HL", " POP AF", " EX AF,AF'", " EXX", " POP IX", " POP IY", " POP AF", " LD R,A", " LD A,I", $" LD A,{r.I}", " LD I,A", $" IM {r.IM}", " POP AF", " POP BC", " POP DE", " POP HL", $" LD SP,{r.SP}", r.IFF1 ? " EI" : " NOP", $" JP {r.PC}",
            "ld: LD A,$FF", " SCF", " CALL $0556", " DI", " RET C", " RST 0", $"regs: DEFW {r.BCx},{r.DEx},{r.HLx},{r.AFx},{r.IX},{r.IY},{((r.R - 13) & 0x7F | r.R & 0x80) << 8},{r.AF},{r.BC},{r.DE},{r.HL}" });
        var a = Z80Assembler.Assemble(string.Join("\n", asm)); if (!a.Success) throw new InvalidOperationException("Snapshot stub: " + a.Errors[0]); var stub = a.Flatten().Data; if (stub.Length > 0xE8) throw new InvalidOperationException("Snapshot stub is too long.");
        var c = new MediaContainer("TAP", Array.Empty<MediaFile>()); var body = new List<byte> { Tokens.Code("REM") }; var boot = Z80Assembler.Assemble($" ORG 23760\n LD HL,stub\n LD DE,{StubAddress}\n LD BC,{stub.Length}\n LDIR\n JP {StubAddress}\nstub:").Flatten().Data; body.AddRange(boot); body.AddRange(stub);
        var prog = BasicTokenizer.Join(new[] { new BasicLine(0, body.ToArray()), new BasicLine(10, BasicTokenizer.TokenizeLine("BORDER 0: PAPER 0: INK 0: CLEAR " + (s.Profile.RamKb == 16 ? 32767 : 65535) + ": RANDOMIZE USR 23760")) });
        c.Files.Add(MediaFile.Basic(name, prog, 10)); foreach (var b in blocks) c.Files.Add(new MediaFile { Type = MediaFileType.Headerless, Flag = 0xFF, Data = b }); return c;
    }

    /// <summary>Saves a memory range as a loadable CODE block.</summary>
    public static MediaFile ExtractRange(SpectrumMachineState s, int start, int length, string name) => MediaFile.Code(name, start, s.ReadRange(start, length));

    /// <summary>Address passed to the last USR in a BASIC program, whether written as a number or VAL "n".</summary>
    public static int? FindUsr(byte[] program)
    {
        int? r = null; foreach (var l in BasicTokenizer.Split(program)) for (int i = 0; i < l.Body.Length; i++) if (l.Body[i] == Tokens.Code("USR") && NumberAfter(l.Body, i + 1) is double v and >= 16384 and < 65536) r = (int)v; return r;
    }
    public static int? FindClear(byte[] program) { foreach (var l in BasicTokenizer.Split(program)) for (int i = 0; i < l.Body.Length; i++) if (l.Body[i] == Tokens.Code("CLEAR") && NumberAfter(l.Body, i + 1) is double v and > 16384 and < 65536) return (int)v; return null; }
    static double? NumberAfter(byte[] b, int i)
    {
        while (i < b.Length && b[i] is 32 or 40) i++; if (i < b.Length && b[i] == Tokens.Code("VAL")) { int q = Array.IndexOf(b, (byte)34, i), e = q < 0 ? -1 : Array.IndexOf(b, (byte)34, q + 1); if (e > 0 && SpectrumFloat.TryParse(System.Text.Encoding.ASCII.GetString(b, q + 1, e - q - 1), out var v)) return v; return null; } while (i < b.Length && b[i] is >= 48 and <= 57 or 46 or 32) i++; return i + 5 < b.Length && b[i] == 14 ? SpectrumFloat.Decode(b.AsSpan(i + 1, 5)) : null;
    }

    /// <summary>Builds a snapshot from standard-speed files: places every CODE block and starts at the USR address.</summary>
    public static SpectrumMachineState FromTape(MediaContainer c, SpectrumModel model = SpectrumModel.Spectrum48K)
    {
        var prog = c.Files.FirstOrDefault(f => f.Type == MediaFileType.Program); var code = c.Files.Where(f => f.Type == MediaFileType.Bytes).ToList(); if (prog == null && code.Count == 0) throw new MediaFormatException("There is nothing to start in this file."); int? usr = prog != null ? FindUsr(prog.Data) : null; int clear = prog != null ? FindClear(prog.Data) ?? 0 : 0;
        int pc = usr ?? (code.LastOrDefault(f => !f.IsScreen)?.Start ?? throw new MediaFormatException("No machine code start address was found. Use the ROM-based conversion for BASIC programs.")); if (clear == 0) clear = Compat.Clamp(code.Where(f => !f.IsScreen).Select(f => f.Start).DefaultIfEmpty(65368).Min() - 1, 24000, 65367);
        var m = new SpectrumMachineState(model); SystemVariables.Initialise(m, clear, prog?.Data); foreach (var f in code) m.WriteRange(f.Start, f.Data); m.Regs.SP -= 2; m.WriteWord(m.Regs.SP, 0x1BB0); m.Regs.PC = (ushort)pc; m.Regs.BC = (ushort)pc; return m;
    }

    /// <summary>Loads a tape in the emulator using the user's own ROM and returns the machine once loading has finished.</summary>
    public static SpectrumMachineState RunTape(MediaContainer c, Roms.RomRepository roms, SpectrumModel model, int settleFrames = 50, IReadOnlyList<TapBlock>? blocks = null)
    {
        var st = new SpectrumMachineState(model); if (!roms.TryLoad(st)) throw new MediaFormatException($"No ROM for {st.Profile.DisplayName} is installed. Add one in the ROM Manager."); var m = new SpectrumMachine(st); foreach (var b in blocks ?? TapImage.FromContainer(c).Blocks) m.Tape.Add(b.ToRaw()); BootLoader(m); int idle = 0, last = -1; for (int i = 0; i < 6000 && idle < settleFrames; i++) { m.RunFrame(); if (m.TapePosition == last) idle++; else { idle = 0; last = m.TapePosition; } } if (m.TapePosition == 0) throw new MediaFormatException("The tape did not load."); return st;
    }
    /// <summary>Boots a machine and starts LOAD "" (48K) or the Tape Loader menu entry (128K models).</summary>
    public static void BootLoader(SpectrumMachine m) { m.Reset(); if (!m.Profile.HasPort7FFD) { m.RunFrames(110); m.Type("j\"\"\r"); } else { m.RunFrames(m.Profile.HasPort1FFD ? 220 : 150); m.Type("\r"); } }
}

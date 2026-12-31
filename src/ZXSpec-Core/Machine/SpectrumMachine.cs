using ZXSpec.Core.Cpu;
using ZXSpec.Core.Models;
namespace ZXSpec.Core.Machine;

/// <summary>
/// Headless Spectrum: CPU, paging, contention, keyboard, tape traps and (on the +3) a floppy controller.
/// Used for automated tests, the built-in preview and RZX tracing. ROM images must be supplied by the user.
/// </summary>
public sealed class SpectrumMachine : IZ80Bus
{
    public SpectrumMachineState State { get; }
    public Z80Cpu Cpu { get; }
    public HardwareProfile Profile => State.Profile;
    /// <summary>Keyboard half rows, active low. Row 0 = CAPS SHIFT..V, row 7 = SPACE..B.</summary>
    public byte[] KeyRows { get; } = { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF };
    public byte Kempston { get; set; }
    /// <summary>Optional record of executed addresses (one flag per address, any bank).</summary>
    public bool[]? ExecutionMap { get; set; }
    /// <summary>Overrides port reads, for RZX playback.</summary>
    public Func<int, byte>? InputOverride { get; set; }
    public Upd765? Floppy { get; }
    /// <summary>Tape blocks served instantly through the ROM loader trap.</summary>
    public List<byte[]> Tape { get; } = new();
    public int TapePosition { get; set; }
    /// <summary>Blocks written through the ROM saver trap.</summary>
    public List<byte[]> SavedTape { get; } = new();
    public long Frames { get; private set; }
    public List<(long T, bool Level)>? BeeperLog { get; set; }
    public bool ModelContention { get; set; } = true;
    long _frameStart; bool _beeper;

    public SpectrumMachine(SpectrumMachineState state)
    {
        State = state; Cpu = new Z80Cpu(this, state.Regs);
        if (state.Profile.HasFloppy) Floppy = new Upd765();
    }
    public void Reset()
    {
        State.Regs = new Z80Registers { AF = 0xFFFF, SP = 0xFFFF }; Cpu.R = State.Regs;
        State.Port7FFD = 0; State.Port1FFD = 0;
    }

    int FrameT => (int)(Cpu.T - _frameStart);
    void Contend(int address)
    {
        if (!ModelContention) return;
        int s = State.SlotContents((address >> 14) & 3);
        if (s < 8 && Profile.IsBankContended(s)) Cpu.T += Profile.ContentionDelay(FrameT);
    }
    public byte Read(int a) { Contend(a); return State.Read(a); }
    public void Write(int a, byte v) { Contend(a); State.Write(a, v); }
    public byte In(int port)
    {
        if (InputOverride != null) return InputOverride(port);
        if ((port & 1) == 0)
        {
            int v = 0xFF; for (int i = 0; i < 8; i++) if ((port >> 8 & 1 << i) == 0) v &= KeyRows[i];
            return (byte)(v & 0x1F | 0xA0);
        }
        if (Floppy != null)
        {
            if ((port & 0xF002) == 0x2000) return Floppy.ReadStatus();
            if ((port & 0xF002) == 0x3000) return Floppy.ReadData();
        }
        if (Profile.HasAy && (port & 0xC002) == 0xC000) return State.AyRegisters[State.AySelected & 15];
        if ((port & 0xE0) == 0 && (port & 0x1F) == 0x1F) return Kempston;
        return 0xFF;
    }
    public void Out(int port, byte v)
    {
        if ((port & 1) == 0)
        {
            State.Border = (byte)(v & 7); bool b = (v & 16) != 0;
            if (b != _beeper) { _beeper = b; BeeperLog?.Add((Cpu.T, b)); }
        }
        if (State.WritePagingPort(port, v) && Floppy != null && PagingRules.Is1FFD(Profile, port)) Floppy.Motor = (v & 8) != 0;
        if (Floppy != null && (port & 0xF002) == 0x3000) Floppy.WriteData(v);
        if (Profile.HasAy)
        {
            if ((port & 0xC002) == 0xC000) State.AySelected = v;
            else if ((port & 0xC002) == 0x8000) State.AyRegisters[State.AySelected & 15] = v;
        }
    }

    bool BasicRomPaged => State.SlotContents(0) == 8 + Profile.BasicRom;

    /// <summary>Runs one instruction, applying tape traps.</summary>
    public void StepInstruction()
    {
        int pc = Cpu.R.PC;
        if (pc < 0x4000 && BasicRomPaged)
        {
            if (pc == 0x0556 && TapePosition < Tape.Count) { TrapLoad(); return; }
            if (pc == 0x04C2) { TrapSave(); return; }
        }
        if (ExecutionMap != null) ExecutionMap[pc] = true;
        Cpu.Step();
    }
    /// <summary>Runs until the end of the current video frame, then raises the interrupt.</summary>
    public void RunFrame()
    {
        while (FrameT < Profile.TStatesPerFrame)
        {
            StepInstruction();
            if (FrameT < 32) Cpu.Interrupt();
        }
        _frameStart += Profile.TStatesPerFrame; Frames++;
        Cpu.Interrupt();
    }
    public void RunFrames(int n) { while (n-- > 0) RunFrame(); }
    /// <summary>Runs until PC reaches an address or a frame budget runs out.</summary>
    public bool RunUntil(int address, int maxFrames)
    {
        long end = Frames + maxFrames;
        while (Frames < end)
        {
            while (FrameT < Profile.TStatesPerFrame) { if (Cpu.R.PC == address) return true; StepInstruction(); }
            _frameStart += Profile.TStatesPerFrame; Frames++; Cpu.Interrupt();
        }
        return Cpu.R.PC == address;
    }

    void Ret() { Cpu.R.PC = (ushort)State.ReadWord(Cpu.R.SP); Cpu.R.SP += 2; }
    void TrapLoad()
    {
        var r = Cpu.R; var block = Tape[TapePosition++]; bool ok = false; bool load = (r.F & 1) != 0; int len = r.DE;
        if (block.Length >= 2 && block[0] == r.A)
        {
            int n = Math.Min(len, block.Length - 2); byte parity = block[0]; ok = true;
            for (int i = 0; i < n; i++)
            {
                byte b = block[i + 1]; parity ^= b;
                if (load) State.Write((ushort)(r.IX + i), b); else if (State.Read((ushort)(r.IX + i)) != b) { ok = false; break; }
            }
            r.IX = (ushort)(r.IX + n); r.DE = (ushort)(len - n); if (n < len) ok = false;
            else if (ok && len + 1 < block.Length) { parity ^= block[len + 1]; ok = parity == 0; }
        }
        r.F = (byte)(ok ? r.F | 1 : r.F & ~1); r.IFF1 = r.IFF2 = true; Cpu.T += 1000; Ret();
    }
    void TrapSave()
    {
        var r = Cpu.R; int len = r.DE; var b = new byte[len + 2]; b[0] = r.A; byte p = r.A;
        for (int i = 0; i < len; i++) { b[i + 1] = State.Read((ushort)(r.IX + i)); p ^= b[i + 1]; }
        b[len + 1] = p; SavedTape.Add(b); r.IX = (ushort)(r.IX + len); r.DE = 0; r.F |= 1; Cpu.T += 1000; Ret();
    }

    // ---- keyboard helpers ----
    static readonly string[] Rows = { "\x01zxcv", "asdfg", "qwert", "12345", "09876", "poiuy", "\x0dlkjh", " \x02mnb" };
    static readonly Dictionary<char, char> Sym = new()
    {
        ['!'] = '1', ['@'] = '2', ['#'] = '3', ['$'] = '4', ['%'] = '5', ['&'] = '6', ['\''] = '7', ['('] = '8', [')'] = '9', ['_'] = '0', ['<'] = 'r', ['>'] = 't', [';'] = 'o', ['"'] = 'p',
        ['-'] = 'j', ['+'] = 'k', ['='] = 'l', [':'] = 'z', ['?'] = 'c', ['/'] = 'v', ['*'] = 'b', [','] = 'n', ['.'] = 'm', ['^'] = 'h'
    };
    public void ReleaseKeys() => Compat.Fill(KeyRows, (byte)0xFF);
    void Down(char c) { for (int i = 0; i < 8; i++) { int k = Rows[i].IndexOf(c); if (k >= 0) KeyRows[i] &= (byte)~(1 << k); } }
    /// <summary>Holds the matrix keys for a character. \r is ENTER, \b is DELETE.</summary>
    public void PressKey(char c)
    {
        if (c == '\n') c = '\r';
        if (c == '\b') { Down('\x01'); Down('0'); }
        else if (Sym.TryGetValue(c, out var s)) { Down('\x02'); Down(s); }
        else if (char.IsUpper(c)) { Down('\x01'); Down(char.ToLowerInvariant(c)); }
        else Down(c);
    }
    /// <summary>Types text one key at a time.</summary>
    public void Type(string text, int hold = 4, int gap = 4)
    {
        foreach (char c in text) { PressKey(c); RunFrames(hold); ReleaseKeys(); RunFrames(gap); }
    }

    /// <summary>Reads the text on screen by matching character cells against the ROM (or custom) font.</summary>
    public string[] ReadScreenText()
    {
        int chars = State.ReadWord(23606) + 256; var scr = State.GetScreen(); var font = chars == 0x3D00 ? State.Roms[Profile.BasicRom].AsSpan(0x3D00, 768).ToArray() : State.ReadRange(chars & 0xFFFF, 768); var lines = new string[24];
        for (int row = 0; row < 24; row++)
        {
            var l = new char[32];
            for (int col = 0; col < 32; col++)
            {
                char ch = '?';
                for (int g = 0; g < 96 && ch == '?'; g++)
                {
                    bool eq = true, inv = true;
                    for (int y = 0; y < 8 && (eq || inv); y++)
                    {
                        byte v = scr[(row & 0x18) << 8 | y << 8 | (row & 7) << 5 | col], f = font[g * 8 + y];
                        if (v != f) eq = false; if (v != (byte)~f) inv = false;
                    }
                    if (eq || inv) ch = g == 95 ? '©' : g == 64 ? '£' : (char)(32 + g);
                }
                l[col] = ch;
            }
            lines[row] = new string(l).TrimEnd();
        }
        return lines;
    }
}

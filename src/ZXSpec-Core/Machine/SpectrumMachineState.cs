using ZXSpec.Core.Models;
namespace ZXSpec.Core.Machine;

/// <summary>Z80 register file.</summary>
public sealed class Z80Registers
{
    public byte A, F, B, C, D, E, H, L, A_, F_, B_, C_, D_, E_, H_, L_, I, R;
    public ushort IX, IY, SP, PC, WZ;
    public bool IFF1, IFF2, Halted;
    public byte IM;
    public ushort AF { get => (ushort)(A << 8 | F); set { A = (byte)(value >> 8); F = (byte)value; } }
    public ushort BC { get => (ushort)(B << 8 | C); set { B = (byte)(value >> 8); C = (byte)value; } }
    public ushort DE { get => (ushort)(D << 8 | E); set { D = (byte)(value >> 8); E = (byte)value; } }
    public ushort HL { get => (ushort)(H << 8 | L); set { H = (byte)(value >> 8); L = (byte)value; } }
    public ushort AFx { get => (ushort)(A_ << 8 | F_); set { A_ = (byte)(value >> 8); F_ = (byte)value; } }
    public ushort BCx { get => (ushort)(B_ << 8 | C_); set { B_ = (byte)(value >> 8); C_ = (byte)value; } }
    public ushort DEx { get => (ushort)(D_ << 8 | E_); set { D_ = (byte)(value >> 8); E_ = (byte)value; } }
    public ushort HLx { get => (ushort)(H_ << 8 | L_); set { H_ = (byte)(value >> 8); L_ = (byte)value; } }
    public Z80Registers Clone() => (Z80Registers)MemberwiseClone();

    public static readonly string[] Names = { "AF", "BC", "DE", "HL", "AF'", "BC'", "DE'", "HL'", "IX", "IY", "SP", "PC", "I", "R", "IM", "IFF1", "IFF2" };
    /// <summary>Reads or writes a register by display name (used by the inspectors).</summary>
    public int this[string name]
    {
        get => name switch
        {
            "AF" => AF, "BC" => BC, "DE" => DE, "HL" => HL, "AF'" => AFx, "BC'" => BCx, "DE'" => DEx, "HL'" => HLx,
            "IX" => IX, "IY" => IY, "SP" => SP, "PC" => PC, "I" => I, "R" => R, "IM" => IM,
            "IFF1" => IFF1 ? 1 : 0, "IFF2" => IFF2 ? 1 : 0, _ => throw new ArgumentException(name)
        };
        set
        {
            var w = (ushort)value; var b = (byte)value;
            switch (name)
            {
                case "AF": AF = w; break; case "BC": BC = w; break; case "DE": DE = w; break; case "HL": HL = w; break;
                case "AF'": AFx = w; break; case "BC'": BCx = w; break; case "DE'": DEx = w; break; case "HL'": HLx = w; break;
                case "IX": IX = w; break; case "IY": IY = w; break; case "SP": SP = w; break; case "PC": PC = w; break;
                case "I": I = b; break; case "R": R = b; break; case "IM": IM = (byte)(b % 3); break;
                case "IFF1": IFF1 = value != 0; break; case "IFF2": IFF2 = value != 0; break;
                default: throw new ArgumentException(name);
            }
        }
    }
}

/// <summary>Complete machine snapshot: 8 RAM banks, up to 4 ROMs, registers, paging latches, ULA and AY state.</summary>
public sealed class SpectrumMachineState
{
    public const int BankSize = 0x4000;
    HardwareProfile _profile;
    readonly int[] _slots = new int[4];
    byte _p7ffd, _p1ffd;

    public SpectrumMachineState(HardwareProfile profile)
    {
        _profile = profile;
        for (int i = 0; i < 8; i++) Banks[i] = new byte[BankSize];
        for (int i = 0; i < 4; i++) Roms[i] = new byte[BankSize];
        UpdatePaging();
    }
    public SpectrumMachineState(SpectrumModel model) : this(HardwareProfile.Get(model)) { }

    public HardwareProfile Profile { get => _profile; set { _profile = value; UpdatePaging(); } }
    public byte[][] Banks { get; } = new byte[8][];
    public byte[][] Roms { get; } = new byte[4][];
    public Z80Registers Regs { get; set; } = new();
    public byte Port7FFD { get => _p7ffd; set { _p7ffd = value; UpdatePaging(); } }
    public byte Port1FFD { get => _p1ffd; set { _p1ffd = value; UpdatePaging(); } }
    public byte Border { get; set; } = 7;
    public byte[] AyRegisters { get; } = new byte[16];
    public byte AySelected { get; set; }
    public int TStates { get; set; }
    public byte[]? UlaPlusPalette { get; set; }
    public bool PagingLocked => (_p7ffd & 0x20) != 0;
    public int ScreenBank => _profile.HasPort7FFD && (_p7ffd & 8) != 0 ? 7 : 5;

    void UpdatePaging() { var s = PagingRules.Resolve(_profile, _p7ffd, _p1ffd); for (int i = 0; i < 4; i++) _slots[i] = s[i]; }

    /// <summary>What is paged into a slot: 0-7 = RAM bank, 8-11 = ROM 0-3.</summary>
    public int SlotContents(int slot) => _slots[slot];

    public byte Read(int address)
    {
        int s = _slots[(address >> 14) & 3];
        return s >= 8 ? Roms[s - 8][address & 0x3FFF] : Banks[s][address & 0x3FFF];
    }
    public void Write(int address, byte value)
    {
        int s = _slots[(address >> 14) & 3];
        if (s < 8 && (_profile.RamKb > 16 || s == 5)) Banks[s][address & 0x3FFF] = value;
    }
    public int ReadWord(int address) => Read(address) | Read(address + 1) << 8;
    public void WriteWord(int address, int value) { Write(address, (byte)value); Write(address + 1, (byte)(value >> 8)); }
    public byte[] ReadRange(int address, int length) { var r = new byte[length]; for (int i = 0; i < length; i++) r[i] = Read(address + i); return r; }
    public void WriteRange(int address, ReadOnlySpan<byte> data) { for (int i = 0; i < data.Length; i++) Write(address + i, data[i]); }

    /// <summary>Applies an OUT to the paging ports, honouring the lock bit. Returns true if it was a paging port.</summary>
    public bool WritePagingPort(int port, byte value)
    {
        bool hit = false;
        if (PagingRules.Is7FFD(_profile, port)) { if (!PagingLocked) Port7FFD = value; hit = true; }
        if (PagingRules.Is1FFD(_profile, port)) { if (!PagingLocked) Port1FFD = value; hit = true; }
        return hit;
    }

    /// <summary>The 48K view of RAM, $4000-$FFFF, as currently paged.</summary>
    public byte[] Get48KRam() => ReadRange(0x4000, 0xC000);
    public byte[] GetScreen(int? bank = null) => Banks[bank ?? ScreenBank].AsSpan(0, 6912).ToArray();

    public SpectrumMachineState Clone()
    {
        var c = new SpectrumMachineState(_profile) { Regs = Regs.Clone(), Border = Border, AySelected = AySelected, TStates = TStates, UlaPlusPalette = (byte[]?)UlaPlusPalette?.Clone() };
        for (int i = 0; i < 8; i++) Banks[i].CopyTo(c.Banks[i], 0);
        for (int i = 0; i < 4; i++) Roms[i].CopyTo(c.Roms[i], 0);
        AyRegisters.CopyTo(c.AyRegisters, 0);
        c.Port7FFD = Port7FFD; c.Port1FFD = Port1FFD;
        return c;
    }
}

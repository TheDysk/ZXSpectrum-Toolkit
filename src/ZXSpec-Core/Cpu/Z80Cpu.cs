using ZXSpec.Core.Machine;
namespace ZXSpec.Core.Cpu;

/// <summary>Memory and I/O seen by the emulated CPU.</summary>
public interface IZ80Bus
{
    byte Read(int address);
    void Write(int address, byte value);
    byte In(int port);
    void Out(int port, byte value);
}

/// <summary>Interpreting Z80 core used by the headless test runner, the built-in preview machine and the RZX tracer.</summary>
public sealed class Z80Cpu
{
    const int CF = 1, NF = 2, PF = 4, XF = 8, HF = 16, YF = 32, ZF = 64, SF = 128;
    static readonly byte[] Szxy = new byte[256], Szp = new byte[256];
    static readonly byte[] T0 = new byte[256];
    static Z80Cpu()
    {
        for (int i = 0; i < 256; i++)
        {
            int f = i & (SF | XF | YF); if (i == 0) f |= ZF;
            Szxy[i] = (byte)f; Szp[i] = (byte)(f | (System.Numerics.BitOperations.PopCount((uint)i) % 2 == 0 ? PF : 0));
            var ins = Z80Decoder.Decode(new[] { (byte)i, (byte)0, (byte)0, (byte)0 }, 0, 0);
            T0[i] = (byte)ins.TStates;
        }
    }

    readonly IZ80Bus _bus;
    public Z80Registers R;
    /// <summary>Running T-state counter.</summary>
    public long T;
    bool _eiPending; int _q, _lastQ;
    public Z80Cpu(IZ80Bus bus, Z80Registers regs) { _bus = bus; R = regs; }

    byte Fetch() { R.R = (byte)(R.R & 0x80 | (R.R + 1) & 0x7F); return _bus.Read(R.PC++); }
    byte Imm() => _bus.Read(R.PC++);
    int Imm16() { int l = Imm(); return l | Imm() << 8; }
    int Rd16(int a) => _bus.Read(a & 0xFFFF) | _bus.Read((a + 1) & 0xFFFF) << 8;
    void Wr16(int a, int v) { _bus.Write(a & 0xFFFF, (byte)v); _bus.Write((a + 1) & 0xFFFF, (byte)(v >> 8)); }
    void Push(int v) { _bus.Write(--R.SP, (byte)(v >> 8)); _bus.Write(--R.SP, (byte)v); }
    int Pop() { int l = _bus.Read(R.SP++); return l | _bus.Read(R.SP++) << 8; }
    void SetF(int f) { R.F = (byte)f; _q = f; }

    /// <summary>Requests a maskable interrupt. Returns true if accepted.</summary>
    public bool Interrupt()
    {
        if (!R.IFF1 || _eiPending) return false;
        R.Halted = false; R.IFF1 = R.IFF2 = false;
        R.R = (byte)(R.R & 0x80 | (R.R + 1) & 0x7F);
        Push(R.PC);
        if (R.IM == 2) { R.PC = (ushort)Rd16(R.I << 8 | 0xFF); T += 19; } else { R.PC = 0x38; T += 13; }
        R.WZ = R.PC; return true;
    }

    /// <summary>Executes one instruction.</summary>
    public void Step()
    {
        _eiPending = false; _lastQ = _q; _q = 0;
        if (R.Halted) { R.R = (byte)(R.R & 0x80 | (R.R + 1) & 0x7F); T += 4; return; }
        int op = Fetch();
        int ix = 0;
        while (op is 0xDD or 0xFD) { ix = op == 0xDD ? 1 : 2; T += 4; op = Fetch(); }
        if (op == 0xCB) { if (ix != 0) IndexedCb(ix); else Cb(Fetch()); }
        else if (op == 0xED) Ed(Fetch());
        else Main(op, ix);
    }

    int HLx(int ix) => ix == 0 ? R.HL : ix == 1 ? R.IX : R.IY;
    void SetHLx(int ix, int v) { if (ix == 0) R.HL = (ushort)v; else if (ix == 1) R.IX = (ushort)v; else R.IY = (ushort)v; }
    int Ea(int ix, int extra = 8) { if (ix == 0) return R.HL; int a = (HLx(ix) + (sbyte)Imm()) & 0xFFFF; R.WZ = (ushort)a; T += extra; return a; }
    byte Get(int r, int ix = 0) => r switch
    {
        0 => R.B, 1 => R.C, 2 => R.D, 3 => R.E, 7 => R.A,
        4 => ix == 0 ? R.H : (byte)(HLx(ix) >> 8), 5 => ix == 0 ? R.L : (byte)HLx(ix),
        _ => _bus.Read(R.HL)
    };
    void Set(int r, int v, int ix = 0)
    {
        byte b = (byte)v;
        switch (r)
        {
            case 0: R.B = b; break; case 1: R.C = b; break; case 2: R.D = b; break; case 3: R.E = b; break; case 7: R.A = b; break;
            case 4: if (ix == 0) R.H = b; else SetHLx(ix, b << 8 | HLx(ix) & 0xFF); break;
            case 5: if (ix == 0) R.L = b; else SetHLx(ix, HLx(ix) & 0xFF00 | b); break;
            default: _bus.Write(R.HL, b); break;
        }
    }
    int GetRp(int p, int ix) => p switch { 0 => R.BC, 1 => R.DE, 2 => HLx(ix), _ => R.SP };
    void SetRp(int p, int v, int ix) { switch (p) { case 0: R.BC = (ushort)v; break; case 1: R.DE = (ushort)v; break; case 2: SetHLx(ix, v); break; default: R.SP = (ushort)v; break; } }
    bool Cond(int c) => c switch
    {
        0 => (R.F & ZF) == 0, 1 => (R.F & ZF) != 0, 2 => (R.F & CF) == 0, 3 => (R.F & CF) != 0,
        4 => (R.F & PF) == 0, 5 => (R.F & PF) != 0, 6 => (R.F & SF) == 0, _ => (R.F & SF) != 0
    };

    void AluOp(int op, int v)
    {
        int a = R.A, r;
        switch (op)
        {
            case 0: case 1:
                { int c = op == 1 ? R.F & CF : 0; r = a + v + c; SetF(Szxy[r & 255] | (r > 255 ? CF : 0) | (a ^ v ^ r) & HF | ((a ^ r) & (v ^ r) & 0x80) >> 5); R.A = (byte)r; break; }
            case 2: case 3: case 7:
                {
                    int c = op == 3 ? R.F & CF : 0; r = a - v - c;
                    int f = NF | (r < 0 ? CF : 0) | (a ^ v ^ r) & HF | ((a ^ v) & (a ^ r) & 0x80) >> 5;
                    if (op == 7) SetF(f | Szxy[r & 255] & (SF | ZF) | v & (XF | YF)); else { SetF(f | Szxy[r & 255]); R.A = (byte)r; }
                    break;
                }
            case 4: R.A &= (byte)v; SetF(Szp[R.A] | HF); break;
            case 5: R.A ^= (byte)v; SetF(Szp[R.A]); break;
            case 6: R.A |= (byte)v; SetF(Szp[R.A]); break;
        }
    }
    int Inc(int v) { int r = (v + 1) & 255; SetF(R.F & CF | Szxy[r] | (r == 0x80 ? PF : 0) | ((r & 15) == 0 ? HF : 0)); return r; }
    int Dec(int v) { int r = (v - 1) & 255; SetF(R.F & CF | NF | Szxy[r] | (r == 0x7F ? PF : 0) | ((r & 15) == 15 ? HF : 0)); return r; }
    void AddHl(int ix, int v) { int h = HLx(ix), r = h + v; R.WZ = (ushort)(h + 1); SetF(R.F & (SF | ZF | PF) | (r > 0xFFFF ? CF : 0) | (h ^ v ^ r) >> 8 & HF | r >> 8 & (XF | YF)); SetHLx(ix, r); }
    int Rot(int op, int v)
    {
        int c, r;
        switch (op)
        {
            case 0: c = v >> 7; r = v << 1 | c; break;
            case 1: c = v & 1; r = v >> 1 | c << 7; break;
            case 2: c = v >> 7; r = v << 1 | R.F & CF; break;
            case 3: c = v & 1; r = v >> 1 | (R.F & CF) << 7; break;
            case 4: c = v >> 7; r = v << 1; break;
            case 5: c = v & 1; r = v >> 1 | v & 0x80; break;
            case 6: c = v >> 7; r = v << 1 | 1; break;
            default: c = v & 1; r = v >> 1; break;
        }
        r &= 255; SetF(Szp[r] | c); return r;
    }

    void Main(int op, int ix)
    {
        int x = op >> 6, y = (op >> 3) & 7, z = op & 7, p = y >> 1, q = y & 1;
        T += T0[op];
        if (x == 1)
        {
            if (op == 0x76) { R.Halted = true; return; }
            if (z == 6) Set(y, _bus.Read(Ea(ix)));
            else if (y == 6) { int a = Ea(ix); _bus.Write(a, Get(z)); }
            else Set(y, Get(z, ix), ix);
            return;
        }
        if (x == 2) { AluOp(y, z == 6 ? _bus.Read(Ea(ix)) : Get(z, ix)); return; }
        if (x == 0)
        {
            switch (z)
            {
                case 0:
                    if (y == 0) return;
                    if (y == 1) { (R.AF, R.AFx) = (R.AFx, R.AF); return; }
                    { int e = (sbyte)Imm(); bool take = y == 3 || (y == 2 ? --R.B != 0 : Cond(y - 4)); if (take) { R.PC = (ushort)(R.PC + e); R.WZ = R.PC; if (y != 3) T += 5; } }
                    return;
                case 1: if (q == 0) SetRp(p, Imm16(), ix); else AddHl(ix, GetRp(p, ix)); return;
                case 2:
                    switch (y)
                    {
                        case 0: _bus.Write(R.BC, R.A); R.WZ = (ushort)(R.A << 8 | (R.C + 1) & 255); return;
                        case 1: R.A = _bus.Read(R.BC); R.WZ = (ushort)(R.BC + 1); return;
                        case 2: _bus.Write(R.DE, R.A); R.WZ = (ushort)(R.A << 8 | (R.E + 1) & 255); return;
                        case 3: R.A = _bus.Read(R.DE); R.WZ = (ushort)(R.DE + 1); return;
                        case 4: { int a = Imm16(); Wr16(a, HLx(ix)); R.WZ = (ushort)(a + 1); return; }
                        case 5: { int a = Imm16(); SetHLx(ix, Rd16(a)); R.WZ = (ushort)(a + 1); return; }
                        case 6: { int a = Imm16(); _bus.Write(a, R.A); R.WZ = (ushort)(R.A << 8 | (a + 1) & 255); return; }
                        default: { int a = Imm16(); R.A = _bus.Read(a); R.WZ = (ushort)(a + 1); return; }
                    }
                case 3: SetRp(p, GetRp(p, ix) + (q == 0 ? 1 : -1), ix); return;
                case 4: case 5:
                    if (y == 6) { int a = Ea(ix); int v = _bus.Read(a); _bus.Write(a, (byte)(z == 4 ? Inc(v) : Dec(v))); }
                    else Set(y, z == 4 ? Inc(Get(y, ix)) : Dec(Get(y, ix)), ix);
                    return;
                case 6: if (y == 6) { int a = Ea(ix, 5); _bus.Write(a, Imm()); } else Set(y, Imm(), ix); return;
                default: AccOp(y); return;
            }
        }
        switch (z)
        {
            case 0: if (Cond(y)) { R.PC = (ushort)Pop(); R.WZ = R.PC; T += 6; } return;
            case 1:
                if (q == 0) { int v = Pop(); if (p == 3) R.AF = (ushort)v; else SetRp(p, v, ix); return; }
                if (p == 0) { R.PC = (ushort)Pop(); R.WZ = R.PC; }
                else if (p == 1) { (R.BC, R.BCx) = (R.BCx, R.BC); (R.DE, R.DEx) = (R.DEx, R.DE); (R.HL, R.HLx) = (R.HLx, R.HL); }
                else if (p == 2) R.PC = (ushort)HLx(ix);
                else R.SP = (ushort)HLx(ix);
                return;
            case 2: { int a = Imm16(); R.WZ = (ushort)a; if (Cond(y)) R.PC = (ushort)a; return; }
            case 3:
                switch (y)
                {
                    case 0: R.PC = (ushort)Imm16(); R.WZ = R.PC; return;
                    case 2: { int n = Imm(); R.WZ = (ushort)(R.A << 8 | (n + 1) & 255); _bus.Out(R.A << 8 | n, R.A); return; }
                    case 3: { int a = R.A << 8 | Imm(); R.WZ = (ushort)(a + 1); R.A = _bus.In(a); return; }
                    case 4: { int v = Rd16(R.SP); Wr16(R.SP, HLx(ix)); SetHLx(ix, v); R.WZ = (ushort)v; return; }
                    case 5: (R.DE, R.HL) = (R.HL, R.DE); return;
                    case 6: R.IFF1 = R.IFF2 = false; return;
                    default: R.IFF1 = R.IFF2 = true; _eiPending = true; return;
                }
            case 4: { int a = Imm16(); R.WZ = (ushort)a; if (Cond(y)) { Push(R.PC); R.PC = (ushort)a; T += 7; } return; }
            case 5:
                if (q == 0) { Push(p == 3 ? R.AF : GetRp(p, ix)); return; }
                { int a = Imm16(); R.WZ = (ushort)a; Push(R.PC); R.PC = (ushort)a; return; }
            case 6: AluOp(y, Imm()); return;
            default: Push(R.PC); R.PC = (ushort)(y * 8); R.WZ = R.PC; return;
        }
    }
    void AccOp(int y)
    {
        int a = R.A, keep = R.F & (SF | ZF | PF);
        switch (y)
        {
            case 0: R.A = (byte)(a << 1 | a >> 7); SetF(keep | R.A & (XF | YF | CF)); break;
            case 1: R.A = (byte)(a >> 1 | a << 7); SetF(keep | R.A & (XF | YF) | a & 1); break;
            case 2: R.A = (byte)(a << 1 | R.F & CF); SetF(keep | R.A & (XF | YF) | a >> 7); break;
            case 3: R.A = (byte)(a >> 1 | (R.F & CF) << 7); SetF(keep | R.A & (XF | YF) | a & 1); break;
            case 4:
                {
                    int f = R.F, adj = 0, c = f & CF;
                    if ((f & HF) != 0 || (a & 15) > 9) adj = 6;
                    if (c != 0 || a > 0x99) { adj |= 0x60; c = CF; }
                    int r = (f & NF) != 0 ? a - adj : a + adj;
                    R.A = (byte)r; SetF(Szp[R.A] | c | f & NF | (a ^ r) & HF); break;
                }
            case 5: R.A = (byte)~a; SetF(R.F & (SF | ZF | PF | CF) | HF | NF | R.A & (XF | YF)); break;
            case 6: SetF(keep | CF | ((_lastQ ^ R.F) | a) & (XF | YF)); break;
            default: SetF(keep | ((R.F & CF) != 0 ? HF : CF) | ((_lastQ ^ R.F) | a) & (XF | YF)); break;
        }
    }
    void Cb(int op)
    {
        int x = op >> 6, y = (op >> 3) & 7, z = op & 7; int v = Get(z);
        T += z == 6 ? (x == 1 ? 12 : 15) : 8;
        if (x == 1) { BitTest(y, v, z == 6 ? R.WZ >> 8 : v); return; }
        Set(z, x == 0 ? Rot(y, v) : x == 2 ? v & ~(1 << y) : v | 1 << y);
    }
    void BitTest(int b, int v, int xy) { int r = v & 1 << b; SetF(R.F & CF | HF | xy & (XF | YF) | (r == 0 ? ZF | PF : 0) | r & SF); }
    void IndexedCb(int ix)
    {
        int a = (HLx(ix) + (sbyte)Imm()) & 0xFFFF; R.WZ = (ushort)a; int op = Imm(), x = op >> 6, y = (op >> 3) & 7, z = op & 7; int v = _bus.Read(a);
        T += x == 1 ? 16 : 19;
        if (x == 1) { BitTest(y, v, a >> 8); return; }
        int r = x == 0 ? Rot(y, v) : x == 2 ? v & ~(1 << y) : v | 1 << y;
        _bus.Write(a, (byte)r); if (z != 6) Set(z, r);
    }
    void Ed(int op)
    {
        int x = op >> 6, y = (op >> 3) & 7, z = op & 7, p = y >> 1, q = y & 1;
        if (x == 1)
        {
            switch (z)
            {
                case 0: { int v = _bus.In(R.BC); R.WZ = (ushort)(R.BC + 1); if (y != 6) Set(y, v); SetF(R.F & CF | Szp[v]); T += 12; return; }
                case 1: R.WZ = (ushort)(R.BC + 1); _bus.Out(R.BC, y == 6 ? (byte)0 : Get(y)); T += 12; return;
                case 2:
                    {
                        int h = R.HL, v = GetRp(p, 0), c = R.F & CF; R.WZ = (ushort)(h + 1); T += 15;
                        int r = q == 0 ? h - v - c : h + v + c;
                        int ov = q == 0 ? (h ^ v) & (h ^ r) : (h ^ r) & (v ^ r);
                        SetF((r & 0x10000) >> 16 | (q == 0 ? NF : 0) | r >> 8 & (SF | XF | YF) | ((r & 0xFFFF) == 0 ? ZF : 0) | (h ^ v ^ r) >> 8 & HF | (ov & 0x8000) >> 13);
                        R.HL = (ushort)r; return;
                    }
                case 3: { int a = Imm16(); if (q == 0) Wr16(a, GetRp(p, 0)); else SetRp(p, Rd16(a), 0); R.WZ = (ushort)(a + 1); T += 20; return; }
                case 4: { int a = R.A; R.A = 0; AluOp(2, a); T += 8; return; }
                case 5: R.PC = (ushort)Pop(); R.WZ = R.PC; R.IFF1 = R.IFF2; T += 14; return;
                case 6: R.IM = (byte)((y & 3) switch { 2 => 1, 3 => 2, _ => 0 }); T += 8; return;
                default:
                    switch (y)
                    {
                        case 0: R.I = R.A; T += 9; return;
                        case 1: R.R = R.A; T += 9; return;
                        case 2: case 3: R.A = y == 2 ? R.I : R.R; SetF(R.F & CF | Szxy[R.A] | (R.IFF2 ? PF : 0)); T += 9; return;
                        case 4: { int m = _bus.Read(R.HL); _bus.Write(R.HL, (byte)(R.A << 4 | m >> 4)); R.A = (byte)(R.A & 0xF0 | m & 15); SetF(R.F & CF | Szp[R.A]); R.WZ = (ushort)(R.HL + 1); T += 18; return; }
                        case 5: { int m = _bus.Read(R.HL); _bus.Write(R.HL, (byte)(m << 4 | R.A & 15)); R.A = (byte)(R.A & 0xF0 | m >> 4); SetF(R.F & CF | Szp[R.A]); R.WZ = (ushort)(R.HL + 1); T += 18; return; }
                        default: T += 8; return;
                    }
            }
        }
        if (x == 2 && y >= 4 && z <= 3) { BlockOp(y, z); return; }
        T += 8;
    }
    void BlockOp(int y, int z)
    {
        int dir = (y & 1) == 0 ? 1 : -1; bool rep = y >= 6; T += 16; bool again;
        switch (z)
        {
            case 0:
                {
                    int v = _bus.Read(R.HL); _bus.Write(R.DE, (byte)v); R.HL = (ushort)(R.HL + dir); R.DE = (ushort)(R.DE + dir); R.BC--;
                    int n = v + R.A; SetF(R.F & (SF | ZF | CF) | (R.BC != 0 ? PF : 0) | n & XF | n << 4 & YF); again = R.BC != 0; break;
                }
            case 1:
                {
                    int v = _bus.Read(R.HL), r = (R.A - v) & 255; R.HL = (ushort)(R.HL + dir); R.BC--; R.WZ = (ushort)(R.WZ + dir);
                    int h = (R.A ^ v ^ r) & HF, n = r - (h >> 4);
                    SetF(R.F & CF | NF | Szxy[r] & (SF | ZF) | h | (R.BC != 0 ? PF : 0) | n & XF | n << 4 & YF); again = R.BC != 0 && r != 0; break;
                }
            case 2:
                {
                    int v = _bus.In(R.BC); R.WZ = (ushort)(R.BC + dir); _bus.Write(R.HL, (byte)v); R.HL = (ushort)(R.HL + dir); R.B--;
                    int k = v + ((R.C + dir) & 255); SetF(Szxy[R.B] | v >> 6 & NF | (k > 255 ? HF | CF : 0) | Szp[k & 7 ^ R.B] & PF); again = R.B != 0; break;
                }
            default:
                {
                    int v = _bus.Read(R.HL); R.B--; R.WZ = (ushort)(R.BC + dir); _bus.Out(R.BC, (byte)v); R.HL = (ushort)(R.HL + dir);
                    int k = v + R.L; SetF(Szxy[R.B] | v >> 6 & NF | (k > 255 ? HF | CF : 0) | Szp[k & 7 ^ R.B] & PF); again = R.B != 0; break;
                }
        }
        if (rep && again) { R.PC -= 2; if (z < 2) R.WZ = (ushort)(R.PC + 1); T += 5; }
    }
}

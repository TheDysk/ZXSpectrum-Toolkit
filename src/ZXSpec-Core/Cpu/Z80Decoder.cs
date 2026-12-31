namespace ZXSpec.Core.Cpu;

/// <summary>How an instruction affects control flow.</summary>
public enum FlowKind { Next, Jump, ConditionalJump, Call, ConditionalCall, Return, ConditionalReturn, IndirectJump, Restart, Halt }

/// <summary>One decoded Z80 instruction. Operand placeholders in the template are {n} {w} {d} {r}.</summary>
public sealed class Z80Instruction
{
    public int Address { get; init; }
    public int Length { get; init; }
    public byte[] Bytes { get; init; } = Array.Empty<byte>();
    public string Template { get; init; } = "";
    public FlowKind Flow { get; init; }
    /// <summary>Destination of a direct jump, call or RST.</summary>
    public int? Target { get; init; }
    /// <summary>16-bit immediate or address operand, if any.</summary>
    public int? Word { get; init; }
    public int? Immediate { get; init; }
    public int? Displacement { get; init; }
    public bool WordIsAddress { get; init; }
    public bool WritesMemoryAtWord { get; init; }
    public int TStates { get; init; }
    public int TStatesTaken { get; init; }
    public bool Undocumented { get; init; }

    /// <summary>Renders the instruction. The resolver may turn an address into a label.</summary>
    public string ToText(Func<int, string?>? resolve = null, bool hex = true)
    {
        var s = Template;
        if (s.Contains("{n}")) s = s.Replace("{n}", hex ? $"${Immediate:X2}" : $"{Immediate}");
        if (s.Contains("{w}")) s = s.Replace("{w}", resolve?.Invoke(Word!.Value) ?? (hex ? $"${Word:X4}" : $"{Word}"));
        if (s.Contains("{r}")) s = s.Replace("{r}", resolve?.Invoke(Target!.Value) ?? (hex ? $"${Target:X4}" : $"{Target}"));
        if (s.Contains("{d}")) s = s.Replace("{d}", Displacement < 0 ? $"-${-Displacement:X2}" : $"+${Displacement:X2}");
        return s;
    }
    public override string ToString() => ToText();
}

/// <summary>Table-free Z80 decoder built from the regular x/y/z/p/q structure of the opcode map (Zilog Z80 CPU User Manual).</summary>
public static class Z80Decoder
{
    static readonly string[] R8 = { "B", "C", "D", "E", "H", "L", "(HL)", "A" };
    static readonly string[] Rp = { "BC", "DE", "HL", "SP" };
    static readonly string[] Rp2 = { "BC", "DE", "HL", "AF" };
    static readonly string[] Cc = { "NZ", "Z", "NC", "C", "PO", "PE", "P", "M" };
    static readonly string[] Alu = { "ADD A,", "ADC A,", "SUB ", "SBC A,", "AND ", "XOR ", "OR ", "CP " };
    static readonly string[] Rot = { "RLC", "RRC", "RL", "RR", "SLA", "SRA", "SLL", "SRL" };
    static readonly string[] Acc = { "RLCA", "RRCA", "RLA", "RRA", "DAA", "CPL", "SCF", "CCF" };
    static readonly string[,] Block = { { "LDI", "CPI", "INI", "OUTI" }, { "LDD", "CPD", "IND", "OUTD" }, { "LDIR", "CPIR", "INIR", "OTIR" }, { "LDDR", "CPDR", "INDR", "OTDR" } };

    public static Z80Instruction Decode(byte[] memory, int offset, int address) =>
        Decode(a => { int i = offset + (a - address); return i >= 0 && i < memory.Length ? memory[i] : (byte)0; }, address);

    public static Z80Instruction Decode(Func<int, byte> read, int address)
    {
        var d = new State(read, address);
        d.Run();
        return d.Build();
    }

    sealed class State
    {
        readonly Func<int, byte> _read; readonly int _start; int _pc;
        string _t = ""; FlowKind _flow; int? _target, _word, _imm, _disp; bool _wa, _ww, _undoc; int _ts, _tt;
        string? _ix; bool _ixUsed;
        public State(Func<int, byte> r, int a) { _read = r; _start = _pc = a; }
        byte Next() => _read(_pc++ & 0xFFFF);
        string N() { _imm = Next(); return "{n}"; }
        string W(bool addr = false, bool write = false) { int l = Next(); _word = l | Next() << 8; _wa = addr; _ww = write; return "{w}"; }
        string Rel() { int e = (sbyte)Next(); _target = (_pc + e) & 0xFFFF; return "{r}"; }
        void T(int t, int? taken = null) { _ts = t; _tt = taken ?? t; }

        string Reg(int i, bool memoryForm = false)
        {
            if (_ix == null) return R8[i];
            if (i == 6) return Mem();
            if (memoryForm) return R8[i];
            if (i == 4) { _ixUsed = _undoc = true; return _ix + "H"; }
            if (i == 5) { _ixUsed = _undoc = true; return _ix + "L"; }
            return R8[i];
        }
        string Mem()
        {
            if (_ix == null) return "(HL)";
            _ixUsed = true; _disp ??= (sbyte)Next();
            return "(" + _ix + "{d})";
        }
        string HLx() { if (_ix != null) { _ixUsed = true; return _ix; } return "HL"; }
        string RpX(int p) => p == 2 ? HLx() : Rp[p];

        public void Run()
        {
            byte op = Next();
            if (op is 0xDD or 0xFD)
            {
                _ix = op == 0xDD ? "IX" : "IY";
                byte nx = _read(_pc & 0xFFFF);
                if (nx is 0xDD or 0xFD or 0xED) { Junk(op); return; }
                op = Next();
                if (op == 0xCB) { IndexedBit(); return; }
                Main(op);
                if (!_ixUsed) { _pc = _start + 1; Junk(_ix == "IX" ? (byte)0xDD : (byte)0xFD); return; }
                bool mem = _disp != null;
                int add = !mem ? 4 : op == 0x36 ? 9 : 12;
                T(_ts + add);
                return;
            }
            if (op == 0xCB) { Bit(Next()); return; }
            if (op == 0xED) { Ext(Next()); return; }
            Main(op);
        }
        void Junk(byte b) { _t = $"DEFB ${b:X2}"; _imm = _disp = _word = _target = null; _wa = _ww = false; _flow = FlowKind.Next; _undoc = true; T(4); }

        void Main(int op)
        {
            int x = op >> 6, y = (op >> 3) & 7, z = op & 7, p = y >> 1, q = y & 1;
            if (x == 1)
            {
                if (op == 0x76) { _t = "HALT"; _flow = FlowKind.Halt; T(4); return; }
                bool mem = y == 6 || z == 6;
                _t = $"LD {Reg(y, mem)},{Reg(z, mem)}"; T(mem ? 7 : 4); return;
            }
            if (x == 2) { _t = Alu[y] + Reg(z); T(z == 6 ? 7 : 4); return; }
            if (x == 0)
            {
                switch (z)
                {
                    case 0:
                        if (y == 0) { _t = "NOP"; T(4); }
                        else if (y == 1) { _t = "EX AF,AF'"; T(4); }
                        else if (y == 2) { _t = "DJNZ " + Rel(); _flow = FlowKind.ConditionalJump; T(8, 13); }
                        else if (y == 3) { _t = "JR " + Rel(); _flow = FlowKind.Jump; T(12); }
                        else { _t = $"JR {Cc[y - 4]}," + Rel(); _flow = FlowKind.ConditionalJump; T(7, 12); }
                        break;
                    case 1:
                        if (q == 0) { _t = $"LD {RpX(p)}," + W(); T(10); } else { _t = $"ADD {HLx()},{RpX(p)}"; T(11); }
                        break;
                    case 2:
                        switch (y)
                        {
                            case 0: _t = "LD (BC),A"; T(7); break; case 1: _t = "LD A,(BC)"; T(7); break;
                            case 2: _t = "LD (DE),A"; T(7); break; case 3: _t = "LD A,(DE)"; T(7); break;
                            case 4: { var h = HLx(); _t = $"LD ({W(true, true)}),{h}"; T(16); break; }
                            case 5: { var h = HLx(); _t = $"LD {h},({W(true)})"; T(16); break; }
                            case 6: _t = $"LD ({W(true, true)}),A"; T(13); break;
                            case 7: _t = $"LD A,({W(true)})"; T(13); break;
                        }
                        break;
                    case 3: _t = (q == 0 ? "INC " : "DEC ") + RpX(p); T(6); break;
                    case 4: _t = "INC " + Reg(y); T(y == 6 ? 11 : 4); break;
                    case 5: _t = "DEC " + Reg(y); T(y == 6 ? 11 : 4); break;
                    case 6: _t = $"LD {Reg(y)}," + N(); T(y == 6 ? 10 : 7); break;
                    case 7: _t = Acc[y]; T(4); break;
                }
                return;
            }
            switch (z)
            {
                case 0: _t = "RET " + Cc[y]; _flow = FlowKind.ConditionalReturn; T(5, 11); break;
                case 1:
                    if (q == 0) { _t = "POP " + (p == 2 ? HLx() : Rp2[p]); T(10); }
                    else if (p == 0) { _t = "RET"; _flow = FlowKind.Return; T(10); }
                    else if (p == 1) { _t = "EXX"; T(4); }
                    else if (p == 2) { _t = $"JP ({HLx()})"; _flow = FlowKind.IndirectJump; T(4); }
                    else { _t = "LD SP," + HLx(); T(6); }
                    break;
                case 2: _t = $"JP {Cc[y]}," + W(); _target = _word; _flow = FlowKind.ConditionalJump; T(10); break;
                case 3:
                    switch (y)
                    {
                        case 0: _t = "JP " + W(); _target = _word; _flow = FlowKind.Jump; T(10); break;
                        case 2: _t = $"OUT ({N()}),A"; T(11); break;
                        case 3: _t = $"IN A,({N()})"; T(11); break;
                        case 4: _t = "EX (SP)," + HLx(); T(19); break;
                        case 5: _t = "EX DE,HL"; T(4); break;
                        case 6: _t = "DI"; T(4); break;
                        case 7: _t = "EI"; T(4); break;
                    }
                    break;
                case 4: _t = $"CALL {Cc[y]}," + W(); _target = _word; _flow = FlowKind.ConditionalCall; T(10, 17); break;
                case 5:
                    if (q == 0) { _t = "PUSH " + (p == 2 ? HLx() : Rp2[p]); T(11); }
                    else if (p == 0) { _t = "CALL " + W(); _target = _word; _flow = FlowKind.Call; T(17); }
                    break;
                case 6: _t = Alu[y] + N(); T(7); break;
                case 7: _t = $"RST ${y * 8:X2}"; _target = y * 8; _flow = FlowKind.Restart; T(11); break;
            }
        }
        void Bit(int op)
        {
            int x = op >> 6, y = (op >> 3) & 7, z = op & 7;
            _t = x switch { 0 => Rot[y] + " ", 1 => $"BIT {y},", 2 => $"RES {y},", _ => $"SET {y}," } + R8[z];
            _undoc = x == 0 && y == 6; T(z == 6 ? (x == 1 ? 12 : 15) : 8);
        }
        void IndexedBit()
        {
            _disp = (sbyte)Next(); _ixUsed = true;
            int op = Next(), x = op >> 6, y = (op >> 3) & 7, z = op & 7;
            _t = x switch { 0 => Rot[y] + " ", 1 => $"BIT {y},", 2 => $"RES {y},", _ => $"SET {y}," } + $"({_ix}{{d}})";
            if (z != 6)
            {
                _undoc = true;
                if (x == 1) { _pc = _start; int b = Next(); Junk((byte)b); return; }
                _t += "," + R8[z];
            }
            if (x == 0 && y == 6) _undoc = true;
            T(x == 1 ? 20 : 23);
        }
        void Ext(int op)
        {
            int x = op >> 6, y = (op >> 3) & 7, z = op & 7, p = y >> 1, q = y & 1;
            if (x == 1)
            {
                switch (z)
                {
                    case 0: _t = y == 6 ? "IN F,(C)" : $"IN {R8[y]},(C)"; _undoc = y == 6; T(12); return;
                    case 1: _t = y == 6 ? "OUT (C),0" : $"OUT (C),{R8[y]}"; _undoc = y == 6; T(12); return;
                    case 2: _t = (q == 0 ? "SBC HL," : "ADC HL,") + Rp[p]; T(15); return;
                    case 3:
                        if (p == 2) { _ = q == 0 ? W(true, true) : W(true); Raw(op); _t += $",${_word & 0xFF:X2},${_word >> 8:X2}"; T(20); return; }
                        _t = q == 0 ? $"LD ({W(true, true)}),{Rp[p]}" : $"LD {Rp[p]},({W(true)})"; T(20); return;
                    case 4: if (y == 0) { _t = "NEG"; T(8); return; } break;
                    case 5: if (y == 0) { _t = "RETN"; _flow = FlowKind.Return; T(14); return; } if (y == 1) { _t = "RETI"; _flow = FlowKind.Return; T(14); return; } Raw(op); _flow = FlowKind.Return; T(14); return;
                    case 6: if (y == 0) { _t = "IM 0"; T(8); return; } if (y == 2) { _t = "IM 1"; T(8); return; } if (y == 3) { _t = "IM 2"; T(8); return; } break;
                    case 7:
                        string[] m = { "LD I,A", "LD R,A", "LD A,I", "LD A,R", "RRD", "RLD" };
                        if (y < 6) { _t = m[y]; T(y < 4 ? 9 : 18); return; }
                        break;
                }
            }
            else if (x == 2 && z <= 3 && y >= 4) { _t = Block[y - 4, z]; if (y >= 6) T(16, 21); else T(16); return; }
            Raw(op);
        }
        // Undefined or duplicate ED opcodes are kept as data so output always re-assembles to identical bytes.
        void Raw(int op) { _t = $"DEFB $ED,${op:X2}"; _undoc = true; T(8); }

        public Z80Instruction Build()
        {
            int len = _pc - _start; var b = new byte[len];
            for (int i = 0; i < len; i++) b[i] = _read((_start + i) & 0xFFFF);
            return new Z80Instruction
            {
                Address = _start, Length = len, Bytes = b, Template = _t, Flow = _flow, Target = _target, Word = _word, Immediate = _imm,
                Displacement = _disp, WordIsAddress = _wa, WritesMemoryAtWord = _ww, TStates = _ts, TStatesTaken = _tt, Undocumented = _undoc
            };
        }
    }
}

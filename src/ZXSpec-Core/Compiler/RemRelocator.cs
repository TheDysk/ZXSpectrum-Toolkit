using ZXSpec.Core.Cpu;
namespace ZXSpec.Core.Compiler;

/// <summary>
/// Moves machine code hidden in a REM statement: finds the reachable instructions, rewrites every absolute JP, CALL and LD
/// address that points inside the block, and leaves everything else as data.
/// </summary>
public static class RemRelocator
{
    public sealed record Result(List<string> Asm, int Fixed, List<string> Warnings, int CodeBytes);
    public static Result Relocate(byte[] b, int addr, IEnumerable<int> entries, string label)
    {
        int end = addr + b.Length; bool In(int a) => a >= addr && a < end; var ins = new Dictionary<int, Z80Instruction>(); var q = new Stack<int>(entries); var warn = new List<string>(); byte Rd(int a) => In(a) ? b[a - addr] : (byte)0;
        while (q.Count > 0)
        {
            int a = q.Pop(); while (In(a) && !ins.ContainsKey(a))
            {
                var i = Z80Decoder.Decode(Rd, a); if (a + i.Length > end) { warn.Add($"Machine code runs past the end of the REM at {a}"); break; } ins[a] = i; if (i.Target is int t && i.Flow != FlowKind.Restart && In(t)) q.Push(t); if (i.Flow == FlowKind.IndirectJump) warn.Add($"{i} at {a} jumps to a calculated address, which cannot be adjusted automatically");
                a += i.Length; if (i.Flow is FlowKind.Jump or FlowKind.Return or FlowKind.IndirectJump) break;
                if (i.Flow == FlowKind.Restart && i.Target == 0x28) { int s = a; while (In(a) && Rd(a) != 0x38) a++; a++; for (int k = s; k < a; k++) skip.Add(k); } else if (i.Flow == FlowKind.Restart && i.Target == 8) break;
            }
        }
        var o = new List<string> { $"{label}:" }; int fix = 0, p = addr, code = 0; string? Res(int a) { if (!In(a)) return null; fix++; return a == addr ? label : $"{label}+{a - addr}"; }
        while (p < end)
        {
            if (ins.TryGetValue(p, out var i)) { bool rel = i.Template.Contains("{r}"); int f0 = fix; var t = i.ToText(Res); if (rel) fix = f0; o.Add(i.Template.StartsWith("DEFB") ? " DEFB " + string.Join(",", i.Bytes.Select(x => $"${x:X2}")) : " " + t); p += i.Length; code += i.Length; while (Enumerable.Range(p - i.Length + 1, i.Length - 1).Any(ins.ContainsKey)) { warn.Add($"Overlapping instructions at {p - i.Length}"); break; } }
            else { var d = new List<string>(); while (p < end && !ins.ContainsKey(p) && d.Count < 16) d.Add($"${b[p++ - addr]:X2}"); o.Add(" DEFB " + string.Join(",", d)); }
        }
        skip.Clear(); if (code < b.Length) warn.Add($"{b.Length - code} byte(s) of the REM are data or unreachable; any address table inside them was not adjusted"); return new(o, fix, warn, code);
    }
    [ThreadStatic] static HashSet<int>? _skip; static HashSet<int> skip => _skip ??= new();
}

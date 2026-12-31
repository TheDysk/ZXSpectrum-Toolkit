using System.Text.RegularExpressions;
using ZXSpec.Core.Compiler;
using ZXSpec.Core.Cpu;
namespace ZXSpec.Core.Decompiler;

/// <summary>
/// Finds the compiler's own runtime routines in a program. Each routine is assembled twice at different addresses; bytes that
/// differ depend on the address and become wildcards, and the rest is a pattern to search for.
/// </summary>
public static class RuntimeMatcher
{
    public sealed record Pattern(string Name, byte[] Bytes, bool[] Fixed);
    static readonly Lazy<List<Pattern>> All = new(Build);

    static List<Pattern> Build()
    {
        var r = new List<Pattern>(); foreach (var (name, text) in RuntimeLibrary.Routines)
        {
            // Everything the routine mentions but does not define gets an address of its own, different in the two versions.
            // Relative jumps to a neighbouring routine need one close by.
            byte[] Make(int org, int other) { var own = Regex.Matches(text, @"^(\w+):", RegexOptions.Multiline).Cast<Match>().Select(m => m.Groups[1].Value).ToHashSet(); var ext = Regex.Matches(text, @"\b(rt_\w+|bs_\w+|heap_\w+|data_\w+|datatab|linetab|halt_end)\b").Cast<Match>().Select(m => m.Value).Distinct().Where(x => !own.Contains(x)).ToList(); int k = 0; var src = $" ORG {org}\n{text}\n" + string.Join("\n", ext.Select(e => $"{e} EQU {(Regex.IsMatch(text, $@"\b(JR|DJNZ)\b.*\b{e}\b") ? org + (org & 1) * 40 - 30 : other + k++ * 0x111)}")); var a = Z80Assembler.Assemble(src); if (!a.Success) throw new InvalidOperationException($"{name}: {a.Errors[0]}"); return a.Flatten().Data; }
            var x = Make(0x8123, 0x9135); var y = Make(0xB456, 0xD79A); r.Add(new(name, x, x.Zip(y, (p, q) => p == q).ToArray()));
        }
        return r;
    }
    /// <summary>Addresses of the runtime routines present, by name.</summary>
    public static Dictionary<string, int> Find(byte[] code, int org)
    {
        // Short routines could match by chance inside others, so the longest are placed first and never overlap.
        var used = new bool[code.Length]; var found = new Dictionary<string, int>();
        foreach (var p in All.Value.OrderByDescending(p => p.Fixed.Count(f => f)))
            for (int i = 0; i + p.Bytes.Length <= code.Length; i++) { int k = 0; while (k < p.Bytes.Length && (!p.Fixed[k] || code[i + k] == p.Bytes[k]) && !used[i + k]) k++; if (k < p.Bytes.Length) continue; found[p.Name] = org + i; for (k = 0; k < p.Bytes.Length; k++) used[i + k] = true; break; }
        return found;
    }
}

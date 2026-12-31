namespace ZXSpec.Core.Compiler;

/// <summary>Compiles 128K PLAY strings into a stream of AY register frames (50 per second).</summary>
public static class PlayCompiler
{
    sealed record Ev(double Start, double Len, int Semitone, int Vol, bool Env, int EnvShape, int EnvPeriod, int Noise, bool Tone, bool NoiseOn, bool Tie);
    static readonly double[] Lengths = { 0, 6, 9, 12, 18, 24, 36, 48, 72, 96, 4, 8, 16 }; // in 1/96ths of a semibreve; 10-12 are triplets
    public static byte[] Compile(IReadOnlyList<string> ch, int cpuHz)
    {
        double tempo = 120; var evs = new List<List<Ev>>(); for (int c = 0; c < ch.Count; c++) evs.Add(Parse(ch[c], c, ref tempo)); double unit = 60.0 / tempo / 24; int frames = (int)Math.Round(evs.Select(e => e.Count == 0 ? 0 : e[^1].Start + e[^1].Len).DefaultIfEmpty(0).Max() * unit * 50); var o = new List<byte>(); byte[]? prev = null; int run = 0; int clock = cpuHz / 2;
        void Flush() { while (run > 0) { int n = Math.Min(255, run); o.Add((byte)n); o.AddRange(prev!); run -= n; } }
        for (int f = 0; f < frames; f++)
        {
            double t = (f + .01) / 50 / unit; var r = new byte[11]; int mix = 0x3F; for (int c = 0; c < evs.Count; c++)
            {
                var e = evs[c].FirstOrDefault(x => t >= x.Start && t < x.Start + x.Len); if (e == null || e.Semitone < 0 && !e.NoiseOn) continue; if (!e.Tie && (e.Start + e.Len - t) * unit * 50 <= 1 && e.Len * unit * 50 > 3) continue; // short gap between notes
                if (e.Tone && e.Semitone >= 0) { double hz = 440 * Math.Pow(2, (e.Semitone - 57) / 12.0); int p = Compat.Clamp((int)Math.Round(clock / (16 * hz)), 1, 4095); r[c * 2] = (byte)p; r[c * 2 + 1] = (byte)(p >> 8); mix &= ~(1 << c); } if (e.NoiseOn) { mix &= ~(8 << c); r[6] = (byte)Compat.Clamp(e.Noise, 0, 31); } int v = e.Vol; if (e.Env) { double age = (t - e.Start) * unit * cpuHz / 2 / 256 / Math.Max(1, e.EnvPeriod) / 16; v = Envelope(e.EnvShape, age); } r[8 + c] = (byte)v;
            }
            r[7] = (byte)mix; if (prev != null && prev.SequenceEqual(r)) run++; else { Flush(); prev = r; run = 1; }
        }
        Flush(); o.Add(0); return o.ToArray();
    }
    // The hardware envelope is shared by all channels, so its shape is computed here and written as ordinary volumes.
    static int Envelope(int shape, double age) { double c = age - Math.Floor(age); int k = (int)Math.Floor(age); int up = (int)(c * 16), dn = 15 - up; return shape switch { 0 => k == 0 ? dn : 0, 1 => k == 0 ? up : 0, 2 => k == 0 ? dn : 15, 3 => k == 0 ? up : 15, 4 => dn, 5 => up, 6 => k % 2 == 0 ? up : dn, _ => k % 2 == 0 ? dn : up }; }
    static List<Ev> Parse(string s, int chan, ref double tempo)
    {
        var l = new List<Ev>(); double pos = 0, len = 24; int oct = 5, vol = 15, shape = 0, period = 1000, noise = 0; bool env = false; int mask = 0b000111; var loops = new Stack<int>(); var done = new HashSet<int>(); int acc = 0; double tie = 0; int guard = 0; int lastOpen = 0; double[]? trip = null; int tripLeft = 0;
        int Num(ref int i) { int st = i; while (i < s.Length && char.IsDigit(s[i])) i++; if (st == i) throw new FormatException("number missing after a command letter"); return int.Parse(s[st..i]); }
        for (int i = 0; i < s.Length;)
        {
            if (++guard > 20000) throw new FormatException("the tune repeats forever"); char c = s[i++]; switch (c)
            {
                case ' ': continue; case '!': { int e = s.IndexOf('!', i); i = e < 0 ? s.Length : e + 1; continue; } case '#': acc++; continue; case '$': acc--; continue; case 'O': oct = Num(ref i); if (oct > 8) throw new FormatException("octave must be 0 to 8"); continue; case 'N': continue; case 'V': vol = Num(ref i); if (vol > 15) throw new FormatException("volume must be 0 to 15"); env = false; continue; case 'U': env = true; continue; case 'W': shape = Num(ref i) & 7; continue; case 'X': period = Num(ref i); continue;
                case 'T': { int t = Num(ref i); if (t is < 60 or > 240) throw new FormatException("tempo must be 60 to 240"); if (chan == 0) tempo = t; continue; } case 'M': mask = Num(ref i) & 63; continue; case 'H': i = s.Length; continue; case 'Y': case 'Z': Num(ref i); continue; case '_': tie += 0; pending = true; continue;
                case '(': loops.Push(i); lastOpen = i; continue; case ')': { int st = loops.Count > 0 ? loops.Pop() : 0; if (done.Add(i)) { i = st; if (st > 0) loops.Push(st); foreach (int d in done.Where(d => d > st && d < i).ToList()) done.Remove(d); } else if (i < s.Length && s[i] == ')') return l.Count > 0 ? l : l; continue; }
            }
            if (char.IsDigit(c)) { i--; int n = Num(ref i); if (n is < 1 or > 12) throw new FormatException("note length must be 1 to 12"); if (pending) { len += Lengths[n]; pending = false; } else if (n >= 10) { trip = new[] { len }; len = Lengths[n]; tripLeft = 3; } else { len = Lengths[n]; trip = null; } continue; }
            int note; if (c == '&') note = -1; else { int k = "cdefgab".IndexOf(char.ToLowerInvariant(c)); if (k < 0) throw new FormatException($"'{c}' is not a PLAY command"); note = new[] { 0, 2, 4, 5, 7, 9, 11 }[k] + oct * 12 + (char.IsUpper(c) ? 12 : 0) + acc - 12; } acc = 0; pending = false; bool ton = (mask & 1 << chan) != 0, noi = (mask & 8 << chan) != 0; if (noi && note >= 0) noise = 31 - note % 32; l.Add(new Ev(pos, len, note, vol, env, shape, period, noise, ton, noi && note >= 0, false)); pos += len; if (trip != null && --tripLeft == 0) { len = trip[0]; trip = null; }
        }
        _ = tie; _ = lastOpen; return l;
    }
    [ThreadStatic] static bool pending;
}

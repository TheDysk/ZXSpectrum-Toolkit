using System.Text;
using ZXSpec.Core.Formats;
namespace ZXSpec.Core.Audio;

/// <summary>Mono 8-bit PCM audio. Reads WAV (8/16-bit, any channels) and Creative VOC.</summary>
public sealed class AudioFile
{
    public int SampleRate { get; init; } = 44100; public byte[] Samples { get; init; } = Array.Empty<byte>();
    public double Seconds => (double)Samples.Length / SampleRate;
    public static AudioFile Parse(byte[] d)
    {
        if (d.Length > 12 && Encoding.ASCII.GetString(d, 0, 4) == "RIFF" && Encoding.ASCII.GetString(d, 8, 4) == "WAVE")
        {
            var r = new ByteReader(d, 12); int fmt = 0, ch = 1, rate = 0, bits = 8;
            while (r.Pos + 8 <= d.Length)
            {
                string t = r.Ascii(4); int n = r.I32(); if (t == "fmt ") { int p = r.Pos; fmt = r.U16(); ch = r.U16(); rate = r.I32(); r.I32(); r.U16(); bits = r.U16(); r.Pos = p + n + (n & 1); }
                else if (t == "data")
                {
                    if (fmt is not (1 or 0xFFFE) || bits is not (8 or 16) || ch < 1 || rate < 4000) throw new MediaFormatException("Only 8 or 16-bit PCM WAV files are supported."); n = Math.Min(n < 0 ? int.MaxValue : n, d.Length - r.Pos); int f = ch * bits / 8, c = n / f, o = r.Pos; var s = new byte[c];
                    for (int i = 0; i < c; i++) { int v = 0; for (int k = 0; k < ch; k++) v += bits == 8 ? d[o + i * f + k] : ((short)(d[o + i * f + k * 2] | d[o + i * f + k * 2 + 1] << 8) >> 8) + 128; s[i] = (byte)(v / ch); } return new AudioFile { SampleRate = rate, Samples = s };
                }
                else r.Pos += n + (n & 1);
            }
            throw new MediaFormatException("The WAV file has no audio data.");
        }
        if (d.Length > 26 && Encoding.ASCII.GetString(d, 0, 19) == "Creative Voice File")
        {
            var r = new ByteReader(d, d[20] | d[21] << 8); var o = new List<byte>(); int rate = 0;
            while (!r.End) { int t = r.U8(); if (t == 0) break; int n = r.U24(); int p = r.Pos; if (t == 1) { int k = r.U8(), c = r.U8(); if (c != 0) throw new MediaFormatException("Compressed VOC files are not supported."); rate = 1000000 / (256 - k); o.AddRange(r.Bytes(n - 2)); } else if (t == 2) o.AddRange(r.Bytes(n)); else if (t == 3) { int s = r.U16() + 1; r.U8(); o.AddRange(Enumerable.Repeat((byte)128, s)); } else if (t == 9) { rate = r.I32(); int bits = r.U8(), ch = r.U8(); r.Pos += 6; if (bits != 8 || ch != 1) throw new MediaFormatException("Only 8-bit mono VOC files are supported."); o.AddRange(r.Bytes(n - 12)); } r.Pos = p + n; }
            return new AudioFile { SampleRate = rate == 0 ? 22050 : rate, Samples = o.ToArray() };
        }
        throw new MediaFormatException("Not a WAV or VOC file.");
    }
    public byte[] ToWav() { var o = new List<byte>(Samples.Length + 44); o.Ascii("RIFF"); o.I32(36 + Samples.Length + (Samples.Length & 1)); o.Ascii("WAVEfmt "); o.I32(16); o.U16(1); o.U16(1); o.I32(SampleRate); o.I32(SampleRate); o.U16(1); o.U16(8); o.Ascii("data"); o.I32(Samples.Length); o.AddRange(Samples); if ((Samples.Length & 1) != 0) o.Add(128); return o.ToArray(); }
    public byte[] ToVoc()
    {
        var o = new List<byte>(); o.Ascii("Creative Voice File\u001a"); o.U16(26); o.U16(0x0114); o.U16(~0x0114 + 0x1234 & 0xFFFF); int p = 0; while (p < Samples.Length) { int n = Math.Min(Samples.Length - p, 0xFFFFF0); o.Add(9); o.U24(n + 12); o.I32(SampleRate); o.Add(8); o.Add(1); o.U16(0); o.I32(0); o.AddRange(new ArraySegment<byte>(Samples, p, n)); p += n; } o.Add(0); return o.ToArray();
    }
}

/// <summary>One signal pulse: length in T-states (3.5 MHz) and level.</summary>
public readonly record struct Pulse(int Length, bool Level);

/// <summary>Turns tape blocks into pulses and audio.</summary>
public static class TapeEncoder
{
    const int Ms = 3500;
    /// <summary>Generates the pulse stream of a tape, following loops, jumps and calls. Speed 2 or 3 shortens every data pulse.</summary>
    public static IEnumerable<Pulse> Pulses(TzxImage t, double speed = 1)
    {
        bool lvl = false; int loopStart = -1, loopLeft = 0, guard = 0; int S(int v) => Math.Max(1, (int)Math.Round(v / speed));
        for (int i = 0; i < t.Blocks.Count && guard++ < 100000; i++)
        {
            var b = t.Blocks[i]; int W(int o) => b.Body[o] | b.Body[o + 1] << 8; bool dataBlock = b.Id is 0x10 or 0x11 or 0x14;
            switch (b.Id)
            {
                case 0x10: case 0x11:
                    { var tm = b.Timing!.Value; for (int k = 0; k < tm.PilotCount; k++) { lvl = !lvl; yield return new(S(tm.Pilot), lvl); } lvl = !lvl; yield return new(S(tm.Sync1), lvl); lvl = !lvl; yield return new(S(tm.Sync2), lvl); foreach (var p in Bits(b.Data!, tm.Zero, tm.One, tm.LastBits)) { lvl = !lvl; yield return new(S(p), lvl); } break; }
                case 0x12: for (int k = 0; k < W(2); k++) { lvl = !lvl; yield return new(S(W(0)), lvl); } break;
                case 0x13: for (int k = 0; k < b.Body[0]; k++) { lvl = !lvl; yield return new(S(W(1 + k * 2)), lvl); } break;
                case 0x14: foreach (var p in Bits(b.Data!, W(0), W(2), b.Body[4])) { lvl = !lvl; yield return new(S(p), lvl); } break;
                case 0x15: { var d = b.Data!; int per = W(0), n = d.Length * 8 - (8 - b.Body[4]), run = 0; for (int k = 0; k < n; k++) { bool v = (d[k >> 3] & 0x80 >> (k & 7)) != 0; if (v == lvl) run += per; else { if (run > 0) yield return new(run, lvl); lvl = v; run = per; } } if (run > 0) yield return new(run, lvl); break; }
                case 0x19: { foreach (var p in Generalized(b.Body)) { lvl = p.Flip ? !lvl : lvl; if (p.Len > 0) yield return new(S(p.Len), lvl); } int pg = b.Body[4] | b.Body[5] << 8; if (pg > 0) { lvl = !lvl; yield return new(Ms, lvl); lvl = false; yield return new(pg * Ms, false); } break; }
                case 0x20: if (b.PauseMs > 0) { lvl = false; yield return new(b.PauseMs * Ms, false); } break;
                case 0x23: { int j = (short)W(0); if (j != 0) i += j - 1; break; }
                case 0x24: loopStart = i; loopLeft = W(0); break; case 0x25: if (--loopLeft > 0 && loopStart >= 0) i = loopStart; break;
                case 0x2B: lvl = b.Body.Length > 4 && b.Body[4] == 0; break;
            }
            if ((dataBlock || b.Id == 0x15) && b.PauseMs > 0) { lvl = !lvl; yield return new(Ms, lvl); lvl = false; yield return new(b.PauseMs * Ms, false); }
        }
    }
    static IEnumerable<int> Bits(byte[] d, int zero, int one, int last) { for (int i = 0; i < d.Length; i++) { int n = i == d.Length - 1 ? last : 8; for (int k = 0; k < n; k++) { int p = (d[i] & 0x80 >> k) != 0 ? one : zero; yield return p; yield return p; } } }
    static IEnumerable<(int Len, bool Flip)> Generalized(byte[] b)
    {
        int W(int o) => b[o] | b[o + 1] << 8; int D(int o) => W(o) | W(o + 2) << 16; int totp = D(6), npp = b[10], asp = b[11] == 0 ? 256 : b[11], totd = D(12), npd = b[16], asd = b[17] == 0 ? 256 : b[17], p = 18;
        if (totp > 0) { int tab = p; p += asp * (1 + 2 * npp); for (int i = 0; i < totp; i++) { int s = b[p], rep = W(p + 1); p += 3; for (int r = 0; r < rep; r++) foreach (var x in Sym(tab, npp, s)) yield return x; } }
        if (totd > 0) { int tab = p; p += asd * (1 + 2 * npd); int nb = 0; while (1 << nb < asd) nb++; int bit = 0; for (int i = 0; i < totd; i++) { int s = 0; for (int k = 0; k < nb; k++, bit++) s = s << 1 | b[p + (bit >> 3)] >> 7 - (bit & 7) & 1; foreach (var x in Sym(tab, npd, s)) yield return x; } }
        IEnumerable<(int, bool)> Sym(int tab, int np, int s) { int o = tab + s * (1 + 2 * np); for (int k = 0; k < np; k++) { int l = W(o + 1 + k * 2); if (l == 0) yield break; yield return (l, k > 0 || (b[o] & 3) == 0); } }
    }
    public static AudioFile ToAudio(TzxImage t, double speed = 1, int rate = 44100, byte amplitude = 96)
    {
        var o = new List<byte>(); double tpos = 0, per = 3500000.0 / rate; byte hi = (byte)(128 + amplitude), lo = (byte)(128 - amplitude); long n = 0; foreach (var p in Pulses(t, speed)) { tpos += p.Length; long e = (long)(tpos / per); byte v = p.Length >= 100 * Ms ? (byte)128 : p.Level ? hi : lo; for (; n < e; n++) o.Add(v); } return new AudioFile { SampleRate = rate, Samples = o.ToArray() };
    }
}

/// <summary>Recovers tape blocks from audio with a Schmitt trigger and adaptive timing, so 1x, 2x and 3x recordings all decode.</summary>
/// <summary>
/// How to read a recording. Hysteresis is how far the sound must cross the middle to count, as a share of its height: raise it for
/// hiss, lower it for faint recordings. Level fixes the middle (1-254) instead of following the sound. Invert turns the wave over.
/// </summary>
public sealed record AudioOptions { public double Hysteresis { get; init; } = .12; public int? Level { get; init; } public bool Invert { get; init; } public override string ToString() => $"noise {Hysteresis * 100:0}%, level {(Level is int l ? l.ToString() : "automatic")}{(Invert ? ", inverted" : "")}"; }
/// <summary>One block found in a recording, with the place it starts.</summary>
public sealed record AudioBlock(double Seconds, string Text, bool Ok) { public string Stamp => $"[{(int)Seconds / 60:00}:{Seconds % 60:00.000}]".Replace(',', '.'); public override string ToString() => $"{Stamp} {Text}"; }
public sealed record AudioRead(TzxImage Image, List<AudioBlock> Blocks, AudioOptions Options) { public int Errors => Blocks.Count(b => !b.Ok); }

public static class TapeDecoder
{
    /// <summary>Reads a recording and says where each block is and whether its checksum is right.</summary>
    public static AudioRead Read(AudioFile a, AudioOptions? o = null) { o ??= new(); var log = new List<AudioBlock>(); return new(Decode(a, o, log), log, o); }
    /// <summary>Tries several ways of reading a difficult recording and returns the one with the most good blocks.</summary>
    public static AudioRead Best(AudioFile a)
    {
        AudioRead? best = null; int Score(AudioRead r) => r.Blocks.Count(b => b.Ok) * 1000 - r.Errors; foreach (var o in new[] { .12, .25, .05, .4 }.SelectMany(h => new int?[] { null, 128 }.SelectMany(l => new[] { false, true }.Select(i => new AudioOptions { Hysteresis = h, Level = l, Invert = i })))) { var r = Read(a, o); if (best == null || Score(r) > Score(best)) best = r; if (r.Errors == 0 && r.Blocks.Count > 0 && o == new AudioOptions()) break; } return best!;
    }
    /// <summary>Edge detector with hysteresis around a slowly tracking mid level. Returns pulse widths in samples, with sub-sample edges.</summary>
    public static List<double> DetectPulses(AudioFile a, double hysteresis = .12) => DetectPulses(a, new AudioOptions { Hysteresis = hysteresis });
    public static List<double> DetectPulses(AudioFile a, AudioOptions o)
    {
        double hysteresis = o.Hysteresis;
        var r = new List<double>(); var s = a.Samples; if (s.Length == 0) return r; if (o.Invert) s = s.Select(x => (byte)(255 - x)).ToArray(); double mid = 128, hi = 128, lo = 128, decay = Math.Exp(-1.0 / (a.SampleRate * .02)); bool state = s[0] > 128; double last = 0;
        for (int i = 1; i < s.Length; i++)
        {
            double v = s[i]; hi = v > hi ? v : mid + (hi - mid) * decay; lo = v < lo ? v : mid + (lo - mid) * decay; mid = o.Level ?? (hi + lo) / 2 * .02 + mid * .98; double h = Math.Max(3, (hi - lo) * hysteresis); bool n = state ? v > mid - h : v > mid + h;
            if (n != state) { double th = n ? mid + h : mid - h, d = v - s[i - 1]; double at = i - (Math.Abs(d) < 1e-6 ? 0 : Compat.Clamp((v - th) / d, 0, 1)); r.Add(at - last); last = at; state = n; }
        }
        r.Add(s.Length - last); return r;
    }
    public static TzxImage Decode(AudioFile a) => Decode(a, new(), null);
    static TzxImage Decode(AudioFile a, AudioOptions opt, List<AudioBlock>? log)
    {
        var tz = new TzxImage(); var p = DetectPulses(a, opt); var at = new double[p.Count + 1]; for (int q = 0; q < p.Count; q++) at[q + 1] = at[q] + p[q]; double toT = 3500000.0 / a.SampleRate; int i = 0;
        while (i < p.Count)
        {
            int st = i; double sum = 0; int n = 0; while (i < p.Count) { double v = p[i] * toT; if (v is < 400 or > 3200) break; if (n > 8 && Math.Abs(v - sum / n) > sum / n * .3) break; if (n is > 0 and <= 8 && Math.Abs(v - sum / n) > sum / n * .4) break; sum += v; n++; i++; }
            if (n < 200) { i = st + 1; continue; } double pilot = sum / n, k = pilot / 2168; if (i + 2 >= p.Count) break; double s1 = p[i] * toT, s2 = p[i + 1] * toT; if (s1 > pilot * .75 || s2 > pilot * .75) continue; i += 2; double th = (855 + 1710) * k; var d = new List<byte>(); int cur = 0, bits = 0; double z = 0, o = 0; int zn = 0, on = 0;
            while (i + 1 < p.Count) { double w = (p[i] + p[i + 1]) * toT; if (p[i] * toT > 2600 * k || w > 5200 * k || w < 500 * k) break; bool one = w > th; if (one) { o += w; on++; } else { z += w; zn++; } cur = cur << 1 | (one ? 1 : 0); if (++bits == 8) { d.Add((byte)cur); cur = bits = 0; } i += 2; }
            // The final half pulse merges into the silence, so accept one missing edge on the last bit.
            if (bits == 7 && i < p.Count && p[i] * toT < 2600 * k) { d.Add((byte)(cur << 1 | (p[i] * toT * 2 > th ? 1 : 0))); bits = 0; i++; }
            if (d.Count < 2) { log?.Add(new(at[st] / a.SampleRate, "Leader tone with nothing readable after it", false)); continue; } var raw = d.ToArray(); if (log != null) { var tb = TapBlock.FromRaw(raw); string what = tb.IsHeader ? $"Header: {new string(tb.Data.Skip(1).Take(10).Select(x => x is >= 32 and < 127 ? (char)x : (char)63).ToArray()).Trim()}" : tb.Flag == 0 && raw.Length < 19 ? "Header, cut short" : $"Data, {tb.Data.Length} bytes"; log.Add(new(at[st] / a.SampleRate, what + (tb.ChecksumOk ? "" : $": loading error at [{(int)(at[Math.Min(i, p.Count)] / a.SampleRate) / 60:00}:{at[Math.Min(i, p.Count)] / a.SampleRate % 60:00.000}] (checksum is wrong{(bits > 0 ? $", stopped inside byte {raw.Length + 1}" : "")})"), tb.ChecksumOk)); } bool std = Math.Abs(k - 1) < .08; if (std) tz.Blocks.Add(TzxBlock.Standard(TapBlock.FromRaw(raw))); else tz.Blocks.Add(TzxBlock.Turbo(raw, (int)pilot, (int)s1, (int)s2, (int)(zn > 0 ? z / zn / 2 : 855 * k), (int)(on > 0 ? o / on / 2 : 1710 * k), n));
        }
        return tz;
    }
}

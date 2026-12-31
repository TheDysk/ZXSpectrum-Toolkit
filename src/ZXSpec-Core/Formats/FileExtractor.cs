namespace ZXSpec.Core.Formats;

/// <summary>Writes the files on a tape or disk as ordinary files: BASIC as text and as bytes, screens as .scr and .png, code as .bin.</summary>
public static class FileExtractor
{
    public static List<(string Name, byte[] Data)> All(MediaContainer c)
    {
        var r = new List<(string, byte[])>(); var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var utf = new System.Text.UTF8Encoding(false);
        string Free(string n) { string s = new(n.Trim().Select(ch => char.IsLetterOrDigit(ch) && ch < 128 || ch is '-' or '_' or '.' ? ch : '_').ToArray()); s = s.Trim('.'); if (s.Length == 0) s = "file"; string t = s; int k = 2; while (!used.Add(t)) t = $"{s}-{k++}"; return t; }
        foreach (var f in c.Files)
        {
            string n = Free(f.Name); switch (f.Type)
            {
                case MediaFileType.Program: r.Add((n + ".bas", utf.GetBytes(Basic.BasicDetokenizer.Detokenize(f.Data.AsSpan(0, Math.Min(f.Data.Length, f.ProgramLength > 0 ? f.ProgramLength : f.Data.Length)).ToArray())))); r.Add((n + ".prog", f.Data)); break;
                case MediaFileType.Bytes when f.IsScreen: r.Add((n + ".scr", f.Data)); r.Add((n + ".png", Graphics.ScreenImage.Parse(f.Data).Render().ToPng())); break; case MediaFileType.Bytes: r.Add(($"{n}-{f.Start}.bin", f.Data)); break; default: r.Add((n + ".bin", f.Data)); break;
            }
        }
        return r;
    }
}

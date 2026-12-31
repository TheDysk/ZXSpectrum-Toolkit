using System.Net;
using System.Text;
using ZXSpec.Core.Cpu;
using ZXSpec.Core.Machine;
using ZXSpec.Core.Roms;
namespace ZXSpec.Core.Decompiler;

/// <summary>One display line of a disassembly, used for the .asm file, the HTML pages and the workbench.</summary>
public sealed class ListingLine
{
    public Loc Location { get; init; } public string Label { get; init; } = ""; public string Text { get; init; } = ""; public string Comment { get; init; } = ""; public byte[] Bytes { get; init; } = Array.Empty<byte>(); public RegionType Type { get; init; } public Loc? Target { get; init; } public bool IsHeader { get; init; } public bool IsUndocumented { get; init; } public string BytesHex => string.Join(" ", Bytes.Take(4).Select(b => b.ToString("X2"))) + (Bytes.Length > 4 ? ".." : ""); public string AddressText => Location.ToString();
}

/// <summary>Which assembler the source is written for. Native is the assembler inside ZXSpec-C.</summary>
public enum AsmSyntax { Native, Pasmo, Sjasmplus, Z88dk }

/// <summary>Formats an analysis as re-assemblable Z80 source or hyperlinked HTML.</summary>
public static class ListingWriter
{
    static string? Resolve(Analysis a, Loc from, int addr, bool dataToo)
    {
        var l = a.Target(from, addr); if (!a.Image.IsLoaded(l)) return null; if (!a.IsLabelled(l)) return null; if (Emitted(a, l)) return a.LabelFor(l); var o = a.Owner(l); if (o is { } w && Emitted(a, w)) return $"{Start(a, w)}+{l.Address - w.Address}"; var r = a.Regions.LastOrDefault(r => r.Start.Bank == l.Bank && r.Start.Address <= l.Address && r.End.Address > l.Address); return r == null || r.Type is RegionType.Code or RegionType.Ignore ? null : a.LabelFor(l);
    }
    static string Start(Analysis a, Loc l) => a.IsLabelled(l) ? a.LabelFor(l) : $"${l.Address:X4}"; static bool Emitted(Analysis a, Loc l) => a.Code.ContainsKey(l);
    static string Comment(Analysis a, Loc l, Z80Instruction i)
    {
        var c = new List<string>(); if (a.Control.Comments.TryGetValue(l, out var u)) c.Add(u); if (a.Notes.TryGetValue(l, out var n)) c.Add(n);
        if (i.Target is int t) { if (t < 0x4000 && !a.Image.IsRom && RomSymbols.Find(t, a.Image.Profile) is { } s) c.Add($"ROM: {s.Name}, {s.Text}"); else if (t < 0x4000 && a.Image.Profile.HasPort1FFD && RomSymbols.Find(t, a.Image.Profile, 2) is { } d) c.Add($"+3DOS: {d.Name}, {d.Text}"); }
        else if (i.Word is int w) { if (SystemVariables.Find(w, a.Image.Profile.HasPort7FFD) is { } v) c.Add($"{v.Name}{(v.Offset > 0 ? $"+{v.Offset}" : "")}: {v.Description}"); else if (w is >= 0x4000 and < 0x5800) c.Add("display file"); else if (w is >= 0x5800 and < 0x5B00) c.Add($"attribute file, row {(w - 0x5800) / 32}, column {w % 32}"); else if (!i.WordIsAddress && w is 0x7FFD or 0x1FFD or 0xFFFD or 0xBFFD && RomSymbols.Port(w, true, true, a.Image.Profile) is { } pn) c.Add(pn); }
        if (i.Displacement is int k && i.Template.Contains("(IY") && SystemVariables.Find(0x5C3A + k) is { } sv) c.Add(sv.Name + (sv.Offset > 0 ? $"+{sv.Offset}" : "")); if (a.SelfModifying.TryGetValue(l, out var by)) c.Add($"SELF-MODIFIED by {a.LabelFor2(by)}"); if (a.Xrefs.Count > 0 && i.WritesMemoryAtWord && a.Owner(a.Target(l, i.Word!.Value)) != null) c.Add("writes into code"); return string.Join("; ", c);
    }
    static string LabelFor2(this Analysis a, Loc l) => a.IsLabelled(l) ? a.LabelFor(l) : "$" + l.Address.ToString("X4");

    /// <summary>Builds the listing. With explain, every instruction also says what it does in words, and routines start with a summary.</summary>
    public static List<ListingLine> Build(Analysis a, bool explain = false)
    {
        var sums = explain ? Explainer.Routines(a) : null; string Say(Loc l, Z80Instruction i) { var c = Comment(a, l, i); if (!explain) return c; var w = Explainer.Line(a, l, i); if (c.StartsWith("ROM: ")) c = ""; return c.Length == 0 ? w : w.Length == 0 ? c : w + "; " + c; }
        var o = new List<ListingLine>(a.Code.Count + 1000); void Head(Loc l, string t) => o.Add(new ListingLine { Location = l, IsHeader = true, Text = t });
        void Titles(Loc l) { if (sums != null && sums.TryGetValue(l, out var sm)) foreach (var line in sm.Lines) Head(l, line); if (a.Control.Titles.TryGetValue(l, out var t)) Head(l, t); if (a.Control.Comments.TryGetValue(l, out var c) && !a.Code.ContainsKey(l)) Head(l, c); if (a.Xrefs.TryGetValue(l, out var x) && (a.Subroutines.Contains(l) || !a.Code.ContainsKey(l) || x.Count > 1)) { foreach (var g in x.GroupBy(r => r.Kind).OrderBy(g => g.Key)) { string k = g.Key switch { XrefKind.Call => "Called by", XrefKind.Jump => "Jumped to from", XrefKind.Read => "Read by", XrefKind.Write => "Written by", _ => "Pointed to by" }; Head(l, $"{k}: {string.Join(", ", g.Take(8).Select(r => a.LabelFor2(r.From)))}{(g.Count() > 8 ? $" and {g.Count() - 8} more" : "")}"); } } }
        foreach (var r in a.Regions)
        {
            int p = r.Start.Address, e = r.End.Address; Loc L(int x) => new(r.Start.Bank, x); byte B(int x) => a.Image.Read(L(x)); int Stop(int from, int max) { int k = from + 1; while (k < e && k < from + max && !a.IsLabelled(L(k))) k++; return Math.Min(k, e); } string Lab(Loc l) => a.IsLabelled(l) ? a.LabelFor(l) : ""; byte[] Raw(int x, int y) { var b = new byte[y - x]; for (int i = 0; i < b.Length; i++) b[i] = B(x + i); return b; }
            if (r.Type == RegionType.Sprite && r.Title.Length == 0) Head(r.Start, $"Graphics, {r.Width * 8}x{r.Height} pixels");
            while (p < e)
            {
                var l = L(p); Titles(l);
                switch (r.Type)
                {
                    case RegionType.Code: { if (!a.Code.TryGetValue(l, out var i)) { o.Add(new() { Location = l, Label = Lab(l), Text = $"DEFB ${B(p):X2}", Bytes = Raw(p, p + 1), Type = RegionType.Byte }); p++; break; } Loc? tg = i.Target is int t ? a.Target(l, t) : i.Word is int w ? a.Target(l, w) : null; o.Add(new() { Location = l, Label = Lab(l), Text = i.ToText(x => Resolve(a, l, x, true)), Comment = Say(l, i), Bytes = i.Bytes, Type = RegionType.Code, IsUndocumented = i.Undocumented, Target = tg is { } z && a.Image.IsLoaded(z) ? z : null }); p += i.Length; break; }
                    case RegionType.Space: case RegionType.Ignore: { int k = Stop(p, 65536); bool same = Enumerable.Range(p, k - p).All(x => B(x) == B(p)); if (!same) { k = Stop(p, 8); o.Add(new() { Location = l, Label = Lab(l), Text = Defb(Raw(p, k)), Bytes = Raw(p, k), Type = r.Type }); } else o.Add(new() { Location = l, Label = Lab(l), Text = B(p) == 0 ? $"DEFS {k - p}" : $"DEFS {k - p},${B(p):X2}", Bytes = Raw(p, k), Type = r.Type }); p = k; break; }
                    case RegionType.Text: { int k = Stop(p, 48); o.Add(new() { Location = l, Label = Lab(l), Text = Defm(Raw(p, k)), Bytes = Raw(p, k), Type = r.Type }); p = k; break; }
                    case RegionType.Word: { int k = Stop(p, 2); if (k - p < 2) { o.Add(new() { Location = l, Label = Lab(l), Text = Defb(Raw(p, k)), Bytes = Raw(p, k), Type = r.Type }); p = k; break; } int v = B(p) | B(p + 1) << 8; var tl = a.Image.At(v, r.Start.Bank >= 0 ? r.Start.Bank : a.Image.PagedBank); o.Add(new() { Location = l, Label = Lab(l), Text = "DEFW " + (Resolve(a, l, v, true) ?? $"${v:X4}"), Bytes = Raw(p, k), Type = r.Type, Target = a.Image.IsLoaded(tl) ? tl : null }); p = k; break; }
                    case RegionType.Sprite: { int k = Stop(p, r.Width); var b = Raw(p, k); o.Add(new() { Location = l, Label = Lab(l), Text = "DEFB " + string.Join(",", b.Select(x => "%" + Convert.ToString(x, 2).PadLeft(8, '0'))), Comment = string.Concat(b.Select(x => Convert.ToString(x, 2).PadLeft(8, '0'))).Replace('0', '.').Replace('1', '#'), Bytes = b, Type = r.Type }); p = k; break; }
                    default: { int k = Stop(p, 8); o.Add(new() { Location = l, Label = Lab(l), Text = Defb(Raw(p, k)), Bytes = Raw(p, k), Type = RegionType.Byte }); p = k; break; }
                }
            }
        }
        return o;
    }
    static string Defb(byte[] b) => "DEFB " + string.Join(",", b.Select(x => $"${x:X2}"));
    static string Defm(byte[] b) { var s = new List<string>(); var t = new StringBuilder(); void F() { if (t.Length > 0) { s.Add($"\"{t}\""); t.Clear(); } } foreach (var c in b) if (c is >= 32 and < 127 and not 34) t.Append((char)c); else { F(); s.Add($"${c:X2}"); } F(); return "DEFM " + string.Join(",", s); }

    /// <summary>Source text that assembles back to identical bytes with the suite's assembler.</summary>
    public static string ToAsm(Analysis a, IReadOnlyList<ListingLine>? lines = null)
    {
        lines ??= Build(a); var s = new StringBuilder(); Top(s, a); int bank = -1; Loc? expect = null;
        foreach (var l in lines)
        {
            if (l.Location != expect && !l.IsHeader) { if (l.Location.Bank != bank) { s.AppendLine(); s.AppendLine($"; ==== RAM bank {l.Location.Bank} ===="); s.AppendLine($"    BANK {(l.Location.Bank < 0 ? 255 : l.Location.Bank)}"); bank = l.Location.Bank; } s.AppendLine($"    ORG ${l.Location.Address:X4}"); }
            One(s, l, l.Text); if (!l.IsHeader) { expect = l.Location.Add(l.Bytes.Length); if (expect.Value.Address == 0) expect = null; }
        }
        return s.ToString();
    }
    static void Top(StringBuilder s, Analysis a) { s.AppendLine($"; Disassembly of {Path.GetFileName(a.Image.Source)} by ZXSpec-DC"); s.AppendLine($"; {a.Image.Profile.DisplayName}"); foreach (var n in a.Image.Notes) s.AppendLine("; " + n); }
    static void One(StringBuilder s, ListingLine l, string text) { if (l.IsHeader) { s.AppendLine("; " + l.Text); return; } if (l.Label.Length > 0) s.AppendLine(l.Label + ":"); s.Append("    ").Append(text); if (l.Comment.Length > 0) s.Append(' ', Math.Max(1, 36 - text.Length)).Append("; ").Append(l.Comment); s.AppendLine(); }

    /// <summary>
    /// Source for other assemblers. They have no word for RAM banks that share addresses, so each bank gets a file of its own, and
    /// labels from elsewhere are given as EQU. Instructions that the assembler would not turn back into the same bytes are written as DEFB.
    /// </summary>
    public static Dictionary<string, string> ToAsm(Analysis a, IReadOnlyList<ListingLine> lines, AsmSyntax syntax, string name)
    {
        var r = new Dictionary<string, string>(); if (syntax == AsmSyntax.Native) { r[name + ".asm"] = ToAsm(a, lines); return r; }
        foreach (var part in lines.GroupBy(l => l.Location.Bank))
        {
            var s = new StringBuilder(); Top(s, a); s.AppendLine($"; Written for {syntax switch { AsmSyntax.Pasmo => "pasmo", AsmSyntax.Sjasmplus => "sjasmplus", _ => "z88dk z80asm" }}{(part.Key >= 0 ? $", RAM bank {part.Key}" : "")}"); var own = part.Where(l => l.Label.Length > 0).Select(l => l.Label).ToHashSet(); var ext = new SortedDictionary<string, int>(StringComparer.Ordinal); Loc? expect = null; bool first = true; var body = new StringBuilder();
            foreach (var l in part)
            {
                if (l.IsHeader) { One(body, l, l.Text); continue; } if (l.Location != expect) { if (!first && expect is { } e && syntax == AsmSyntax.Z88dk && l.Location.Address > e.Address) body.AppendLine($"    DEFS {l.Location.Address - e.Address}"); else body.AppendLine($"    ORG ${l.Location.Address:X4}"); first = false; }
                string t = l.Text; if (l.Type == RegionType.Code) { if (!Same(l)) t = Defb(l.Bytes) + (l.Comment.Contains(l.Text) ? "" : "    ; " + l.Text); } else if (t.StartsWith("DEFM")) t = "DEFB" + t[4..];
                if (l.Target is { } to && a.LabelFor(to) is var lab && t.Contains(lab) && !own.Contains(lab)) ext[lab] = to.Address; One(body, l, t); expect = l.Location.Add(l.Bytes.Length); if (expect.Value.Address == 0) expect = null;
            }
            foreach (var (k, v) in ext) s.AppendLine($"{k} EQU ${v:X4}"); s.Append(body); r[part.Key < 0 ? name + ".asm" : $"{name}-bank{part.Key}.asm"] = s.ToString();
        }
        return r;
    }
    /// <summary>Would this assembler give the same bytes? Undocumented instructions differ in name and in encoding between assemblers.</summary>
    static bool Same(ListingLine l) => !l.IsUndocumented && !(l.Bytes[0] == 0xED && l.Bytes[1] is 0x63 or 0x6B);

    const string Css = "body{font:14px/1.45 Consolas,'Courier New',monospace;background:#fbfbf8;color:#222;margin:0}header{background:#111;color:#fff;padding:14px 22px;border-bottom:5px solid;border-image:linear-gradient(90deg,#d00,#dd0,#0c0,#0cc) 1}h1{font:600 19px 'Segoe UI',Arial,sans-serif;margin:0}main{padding:16px 22px}nav a{color:#7cf;margin-right:16px;font-family:'Segoe UI',Arial,sans-serif}table{border-collapse:collapse}td{padding:0 14px 0 0;vertical-align:top;white-space:pre}tr:target,tr:hover{background:#fff3c4}.a{color:#888}.b{color:#aaa}.l{color:#803;font-weight:600}.h{color:#567}.c{color:#287a3c;white-space:pre-wrap}.t-Text{color:#7a4b00}.t-Byte,.t-Word,.t-Sprite,.t-Space{color:#555}a{color:#0645ad;text-decoration:none}a:hover{text-decoration:underline}img{image-rendering:pixelated;background:#111;margin:4px 0 12px}";
    static string Id(Loc l) => l.Bank >= 0 ? $"b{l.Bank}_{l.Address:X4}" : $"x{l.Address:X4}";
    static string Page(string title, string body, string nav) => $"<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>{WebUtility.HtmlEncode(title)}</title><style>{Css}</style></head><body><header><h1>{WebUtility.HtmlEncode(title)}</h1><nav>{nav}</nav></header><main>{body}</main></body></html>";
    /// <summary>Writes a small linked web site: disassembly, call graph, graphics and BASIC listing.</summary>
    public static Dictionary<string, string> ToHtml(Analysis a, IReadOnlyList<ListingLine>? lines = null, string? basic = null)
    {
        lines ??= Build(a); string name = Path.GetFileName(a.Image.Source); if (name.Length == 0) name = "Disassembly"; var f = new Dictionary<string, string>(); string nav = "<a href=\"index.html\">Overview</a><a href=\"asm.html\">Disassembly</a><a href=\"calls.html\">Call graph</a><a href=\"graphics.html\">Graphics</a>" + (basic != null ? "<a href=\"basic.html\">BASIC</a>" : ""); string H(string s) => WebUtility.HtmlEncode(s); var s = new StringBuilder("<table>"); var ids = new HashSet<Loc>(); var pics = new Dictionary<Loc, (Region Region, byte[] Png)>(); foreach (var p in Sprites(a)) pics[p.Region.Start] = p; string Img((Region Region, byte[] Png) p) => $"<img alt=\"graphics at {p.Region.Start}\" src=\"data:image/png;base64,{Convert.ToBase64String(p.Png)}\">";
        foreach (var l in lines)
        {
            if (l.IsHeader) { s.Append($"<tr class=\"h\"><td></td><td></td><td colspan=\"3\">; {H(l.Text)}</td></tr>\n"); continue; } if (pics.TryGetValue(l.Location, out var pic)) s.Append($"<tr class=\"h\"><td></td><td></td><td colspan=\"3\">; {pic.Region.Length} bytes that look like graphics, {pic.Region.Width * 8}x{pic.Region.Height}<br>{Img(pic)}</td></tr>\n"); string t = H(l.Text); if (l.Target is { } to) { var lab = a.LabelFor(to); string link = $"<a href=\"#{Id(to)}\">"; t = t.Contains(lab) ? t.Replace(lab, link + lab + "</a>") : t.Contains($"${to.Address:X4}") ? t.Replace($"${to.Address:X4}", $"{link}${to.Address:X4}</a>") : t; } if (l.Label.Length > 0) s.Append($"<tr><td></td><td></td><td class=\"l\" colspan=\"3\">{H(l.Label)}:</td></tr>\n"); ids.Add(l.Location); s.Append($"<tr id=\"{Id(l.Location)}\"><td class=\"a\">{l.AddressText}</td><td class=\"b\">{l.BytesHex}</td><td class=\"t-{l.Type}\">    {t}</td><td class=\"c\">{(l.Comment.Length > 0 ? "; " + H(l.Comment) : "")}</td></tr>\n");
        }
        s.Append("</table>"); f["asm.html"] = Page(name + ": disassembly", s.ToString(), nav); var g = CallGraph.Build(a); s.Clear(); s.Append("<table>"); foreach (var n in g.Nodes.Values) s.Append($"<tr><td class=\"l\"><a href=\"asm.html#{Id(n.Start)}\">{H(n.Name)}</a></td><td class=\"a\">{n.Size} bytes</td><td>{string.Join(" ", n.Calls.Select(c => $"<a href=\"asm.html#{Id(c)}\">{H(a.LabelFor(c))}</a>"))}</td><td class=\"c\">{H(string.Join(" ", n.RomCalls))}</td></tr>\n"); s.Append("</table>"); f["calls.html"] = Page(name + ": call graph", "<p>Subroutine, size, routines it calls, and ROM routines it uses.</p>" + s, nav);
        s.Clear(); foreach (var p in pics.OrderBy(p => p.Key).Select(p => p.Value)) s.Append($"<p><a href=\"asm.html#{Id(p.Region.Start)}\">{p.Region.Start}</a>: {p.Region.Length} bytes, {p.Region.Width * 8}x{p.Region.Height}</p>{Img(p)}\n"); f["graphics.html"] = Page(name + ": graphics", s.Length == 0 ? "<p>No graphics were detected.</p>" : s.ToString(), nav); if (basic != null) f["basic.html"] = Page(name + ": BASIC", $"<pre>{H(basic)}</pre>", nav);
        var reg = a.Regions.GroupBy(r => r.Type).Select(x => $"<tr><td>{x.Key}</td><td>{x.Sum(r => r.Length)} bytes</td><td>{x.Count()} regions</td></tr>"); f["index.html"] = Page(name, $"<p>{H(a.Image.Profile.DisplayName)}. Starts at {string.Join(", ", a.Image.Entries.Select(e => $"<a href=\"asm.html#{Id(e)}\">{e}</a>"))}.</p><table>{string.Concat(reg)}</table><p>{a.Subroutines.Count} subroutines, {a.SelfModifying.Count} self-modified instructions.</p>", nav); return f;
    }
    /// <summary>Graphics: explicit sprite regions plus anything the scanner finds in data areas.</summary>
    public static List<(Region Region, byte[] Png)> Sprites(Analysis a)
    {
        var l = a.Regions.Where(r => r.Type == RegionType.Sprite).ToList(); foreach (var g in a.Regions.Where(r => r.Type == RegionType.Byte && r.Length >= 64).GroupBy(r => r.Start.Bank)) foreach (var d in Graphics.SpriteRipper.Detect(x => a.Image.Read(new(g.Key, x)), g.Select(r => (r.Start.Address, r.End.Address)))) l.Add(new Region { Start = new(g.Key, d.Start), Length = d.Length, Type = RegionType.Sprite, Width = d.WidthBytes, Height = d.Height }); return l.Select(r => { var b = new byte[r.Length]; for (int i = 0; i < b.Length; i++) b[i] = a.Image.Read(r.Start.Add(i)); return (r, Graphics.SpriteRipper.Sheet(b, r.Width, r.Height).Scale(2).ToPng()); }).ToList();
    }
}

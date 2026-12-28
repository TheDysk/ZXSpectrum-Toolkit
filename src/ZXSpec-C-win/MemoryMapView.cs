using System.Globalization;
using System.Windows;
using System.Windows.Media;
using ZXSpec.Core.Compiler;
using ZXSpec.Core.Models;
using ZXSpec.Wpf;
namespace ZXSpec.CWin;

/// <summary>Draws RAM use: contended and uncontended areas, program, variables, heap, and 128K bank occupancy.</summary>
public sealed class MemoryMapView : FrameworkElement
{
    public static readonly DependencyProperty ResultProperty = DependencyProperty.Register(nameof(Result), typeof(CompileResult), typeof(MemoryMapView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure)); public CompileResult? Result { get => (CompileResult?)GetValue(ResultProperty); set => SetValue(ResultProperty, value); }
    static readonly Brush Ink = UiHelper.Brush("#1B1D22"), Muted = UiHelper.Brush("#5F6672"), Free = UiHelper.Brush("#E9EBEF"), Cont = UiHelper.Brush("#F6D9A8"); static readonly Brush[] Pal = { UiHelper.Brush("#5B8DD9"), UiHelper.Brush("#A9B2C0"), UiHelper.Brush("#C2413A"), UiHelper.Brush("#E0912F"), UiHelper.Brush("#5FA777"), UiHelper.Brush("#8C6BB8") }; static readonly Typeface Face = new("Segoe UI"); static readonly Pen Edge = new(UiHelper.Brush("#FFFFFF"), 1);
    protected override Size MeasureOverride(Size a) => new(double.IsInfinity(a.Width) ? 400 : a.Width, Result?.Profile.HasPort7FFD == true ? 440 : 270);
    protected override void OnRender(DrawingContext dc)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip, w = ActualWidth; void T(string s, double x, double y, Brush b, double sz = 12, bool bold = false, double max = 0) { var f = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, bold ? new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal) : Face, sz, b, dpi); if (max > 0) { f.MaxTextWidth = max; f.MaxLineCount = 1; f.Trimming = TextTrimming.CharacterEllipsis; } dc.DrawText(f, new Point(x, y)); } dc.DrawRectangle(Brushes.White, null, new Rect(RenderSize)); if (Result is not { } r || w < 60) { T("Build the program to see its memory map.", 8, 8, Muted); return; }
        var hw = r.Profile; T($"Main memory, {hw.DisplayName}", 8, 6, Ink, 13, true); int lo = 0x4000, hi = hw.RamKb == 16 ? 0x8000 : 0x10000; double x0 = 8, bw = w - 16; double X(int a) => x0 + (double)(a - lo) / (hi - lo) * bw; for (int a = lo; a < hi; a += 0x4000) { bool c = hw.IsAddressContended(a); dc.DrawRectangle(c ? Cont : Free, null, new Rect(X(a), 28, X(a + 0x4000) - X(a), 14)); T(c ? "contended" : "full speed", X(a) + 4, 26, Muted, 11, false, X(a + 0x4000) - X(a) - 6); } dc.DrawRectangle(Free, null, new Rect(x0, 44, bw, 40)); int k = 0; var main = r.Memory.Where(m => m.Bank < 0).ToList(); foreach (var m in main) { var b = Pal[k++ % Pal.Length]; double a = X(m.Start), z = X(Math.Min(hi, m.Start + m.Length)); dc.DrawRectangle(b, Edge, new Rect(a, 44, Math.Max(2, z - a), 40)); } for (int a = lo; a <= hi; a += 0x4000) T(a == 0x10000 ? "65536" : a.ToString(), Math.Min(X(a), w - 40), 86, Muted, 11);
        double y = 110; k = 0; foreach (var m in main) { dc.DrawRectangle(Pal[k++ % Pal.Length], null, new Rect(8, y + 3, 11, 11)); T(m.Name, 26, y, Ink, 12, false, w - 190); T($"{m.Start}-{m.Start + Math.Max(1, m.Length) - 1}", w - 158, y, Muted); T($"{m.Length:N0}", w - 54, y, Ink); y += 20; }
        y += 8; if (!hw.HasPort7FFD) { T("Paged RAM banks: only on 128K models", 8, y, Muted); return; } T("RAM banks (16 KB each)", 8, y, Ink, 13, true); y += 24; for (int b = 0; b < 8; b++) { int used = r.Banks.TryGetValue(b, out var d) ? d.Length : 0; string note = b == 5 ? "screen and system" : b == 2 ? "main program" : b == 7 ? "shadow screen, +3DOS" : b == 0 && used == 0 ? "default at 49152" : ""; if (b == 2) used = main.Where(m => m.Start < 0xC000 && m.Start + m.Length > 0x8000 && !m.Name.StartsWith("Heap")).Sum(m => Math.Min(0xC000, m.Start + m.Length) - Math.Max(0x8000, m.Start)); T($"Bank {b}", 8, y, Ink); bool c = hw.IsBankContended(b); dc.DrawRectangle(c ? Cont : Free, null, new Rect(58, y + 2, Math.Max(10, w - 260), 13)); if (used > 0) dc.DrawRectangle(Pal[2], null, new Rect(58, y + 2, Math.Max(2, Math.Max(10, w - 260) * used / 16384), 13)); T(b == 5 ? note : $"{used:N0} used{(note.Length > 0 ? ", " + note : "")}", w - 195, y, Muted, 11, false, 190); y += 19; }
    }
}

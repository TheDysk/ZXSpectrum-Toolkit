using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ZXSpec.Core.Audio;
using ZXSpec.Wpf;
namespace ZXSpec.Toolkit;

/// <summary>Square-wave view of a tape block with T-state lengths. Wheel zooms, dragging scrolls.</summary>
public sealed class WaveView : FrameworkElement
{
    List<Pulse> _p = new(); long[] _at = Array.Empty<long>(); double _scale = .05, _off; Point? _drag; Point _mouse; bool _in; static readonly Typeface Face = new("Segoe UI"); static readonly Brush Bg = UiHelper.Brush("#14161B"), Fg = UiHelper.Brush("#5BE07B"), Txt = UiHelper.Brush("#C7CBD3"), Dim = UiHelper.Brush("#3A3F49"); public WaveView() { ClipToBounds = true; Cursor = Cursors.SizeWE; System.Windows.Automation.AutomationProperties.SetName(this, "Pulse view"); }
    /// <summary>Shown when there are no pulses to draw.</summary>
    public string Empty { get; set; } = "Open a tape to see its pulses.";
    public void Load(List<Pulse> p) { _p = p; Empty = "This block makes no sound."; _at = new long[p.Count + 1]; for (int i = 0; i < p.Count; i++) _at[i + 1] = _at[i] + p[i].Length; _off = 0; _scale = .05; int d = p.FindIndex(x => x.Length is > 500 and < 800); if (d > 0) _off = Math.Max(0, _at[d] - 8000); InvalidateVisual(); }
    int Index(double t) { int i = Array.BinarySearch(_at, (long)t); return Compat.Clamp(i < 0 ? ~i - 1 : i, 0, Math.Max(0, _p.Count - 1)); }
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Bg, null, new Rect(RenderSize)); double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; void T(string s, double x, double y, Brush b, double z = 11) => dc.DrawText(new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, z, b, dpi), new Point(x, y)); if (_p.Count == 0) { T(Empty, 10, 10, Txt, 12); return; } double h = ActualHeight, hi = h * .32, lo = h * .72; int i = Index(_off); var pen = new Pen(Fg, 1.4); double lastX = -1; var g = new StreamGeometry(); using (var c = g.Open()) { bool first = true; for (; i < _p.Count; i++) { double x = (_at[i] - _off) * _scale; if (x > ActualWidth) break; double x2 = (_at[i + 1] - _off) * _scale, y = _p[i].Level ? hi : lo; if (first) { c.BeginFigure(new Point(Math.Max(-5, x), y), false, false); first = false; } else if (x2 - lastX < .4) continue; else c.LineTo(new Point(x, y), true, false); c.LineTo(new Point(Math.Min(ActualWidth + 5, x2), y), true, false); lastX = x2; double w = x2 - x; if (w > 34) T(_p[i].Length.ToString(), x + w / 2 - 12, _p[i].Level ? hi - 17 : lo + 3, Txt); } } dc.DrawGeometry(null, pen, g); double unit = 3500 * Math.Pow(10, Math.Ceiling(Math.Log10(80 / _scale / 3500))); for (double t = Math.Ceiling(_off / unit) * unit; (t - _off) * _scale < ActualWidth; t += unit) { double x = (t - _off) * _scale; dc.DrawLine(new Pen(Dim, 1), new Point(x, 0), new Point(x, h)); T($"{t / 3500:0.###} ms", x + 3, h - 16, Txt, 10); }
        if (_in) { int k = Index(_off + _mouse.X / _scale); T($"pulse {k + 1} of {_p.Count}: {_p[k].Length} T-states, {_p[k].Length / 3.5:0.0} us, {(_p[k].Level ? "high" : "low")}", 8, 4, Brushes.White, 12); }
    }
    void Clamp() { double max = _at.Length == 0 ? 0 : _at[^1] - ActualWidth / _scale; _off = Math.Max(0, Math.Min(_off, max)); InvalidateVisual(); } protected override void OnMouseWheel(MouseWheelEventArgs e) { double x = e.GetPosition(this).X, t = _off + x / _scale; _scale = Compat.Clamp(_scale * (e.Delta > 0 ? 1.4 : 1 / 1.4), 1e-5, 1); _off = t - x / _scale; Clamp(); e.Handled = true; } protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { _drag = e.GetPosition(this); CaptureMouse(); } protected override void OnMouseMove(MouseEventArgs e) { var p = e.GetPosition(this); if (_drag is { } d) { _off -= (p.X - d.X) / _scale; _drag = p; } _mouse = p; _in = true; Clamp(); } protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { _drag = null; ReleaseMouseCapture(); } protected override void OnMouseLeave(MouseEventArgs e) { _in = false; InvalidateVisual(); }
}

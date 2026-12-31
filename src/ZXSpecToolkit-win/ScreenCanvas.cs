using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ZXSpec.Core.Machine;
using ZXSpec.Wpf;
namespace ZXSpec.Toolkit;

/// <summary>The screen being drawn on. Left button draws, right button erases.</summary>
public sealed class ScreenCanvas : FrameworkElement
{
    InspectorViewModel? _m; (int X, int Y)? _from, _last; bool _on; public event Action<string>? Moved; public ScreenCanvas() { Cursor = Cursors.Cross; Focusable = true; System.Windows.Automation.AutomationProperties.SetName(this, "Screen"); }
    public void Attach(InspectorViewModel m) { _m = m; m.ScreenChanged += InvalidateVisual; } double Z => Math.Max(1, Math.Floor(Math.Min(ActualWidth / 256, ActualHeight / 192)));
    protected override void OnRender(DrawingContext dc) { dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); if (_m?.Painter is not { } p) return; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor); double z = Z; dc.DrawImage(UiHelper.ToSource(p.Screen.Render()), new Rect(0, 0, 256 * z, 192 * z)); if (_m.Tool == "Lines" && _from is { } a && _last is { } b) dc.DrawLine(new Pen(Brushes.OrangeRed, 2), new Point((a.X + .5) * z, (a.Y + .5) * z), new Point((b.X + .5) * z, (b.Y + .5) * z)); }
    (int X, int Y) At(MouseEventArgs e) { var p = e.GetPosition(this); return ((int)Math.Floor(p.X / Z), (int)Math.Floor(p.Y / Z)); }
    protected override void OnMouseDown(MouseButtonEventArgs e) { if (_m?.Painter == null) return; var p = At(e); if (p.X > 255 || p.Y > 191) return; CaptureMouse(); _on = e.ChangedButton == MouseButton.Left; _from = _last = p; try { if (_m.Tool != "Lines") _m.Stroke(p.X, p.Y, p.X, p.Y, _on, true); } catch (InvalidOperationException x) { ReleaseMouseCapture(); _from = null; UiHelper.Error(x.Message); } }
    protected override void OnMouseMove(MouseEventArgs e) { var p = At(e); if (p.X is >= 0 and < 256 && p.Y is >= 0 and < 192) Moved?.Invoke($"x {p.X}, y {p.Y} (PLOT {p.X},{175 - p.Y}), row {p.Y / 8}, column {p.X / 8}: {MemoryInspector.Attr(_m!.Painter!.Screen.Attr(p.X / 8, p.Y / 8))}"); if (_from == null || _last == null || _m == null) return; if (_m.Tool == "Lines") { _last = p; InvalidateVisual(); return; } _m.Stroke(_last.Value.X, _last.Value.Y, p.X, p.Y, _on, false); _last = p; }
    protected override void OnMouseUp(MouseButtonEventArgs e) { if (_from is not { } a || _m == null) return; ReleaseMouseCapture(); var p = At(e); _from = _last = null; _m.EndStroke(a.X, a.Y, p.X, p.Y, _on); }
}
/// <summary>Draws the memory map to scale.</summary>
public sealed class MapBar : FrameworkElement
{
    static readonly string[] Palette = { "#7A7F87", "#0B62C4", "#C0392B", "#8E44AD", "#D68910", "#1E8449", "#117A65", "#2E86C1", "#A04000", "#5D6D7E", "#CB4335", "#4A6FA5", "#6C3483", "#239B56", "#B7950B", "#34495E" }; IReadOnlyList<MemoryArea> _a = Array.Empty<MemoryArea>(); public void Show(IReadOnlyList<MemoryArea> a) { _a = a; InvalidateVisual(); }
    protected override void OnRender(DrawingContext dc) { if (_a.Count == 0) return; double h = ActualHeight, w = ActualWidth; int top = _a[_a.Count - 1].End, i = 0; foreach (var a in _a) { double y0 = h - h * a.End / top, y1 = h - h * a.Start / top; dc.DrawRectangle(UiHelper.Brush(Palette[i++ % Palette.Length]), null, new Rect(0, y0, w, Math.Max(1, y1 - y0))); if (y1 - y0 > 15) dc.DrawText(new FormattedText(a.Name, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.White, 1), new Point(8, (y0 + y1) / 2 - 8)); } }
}

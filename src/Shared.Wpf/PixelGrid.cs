using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ZXSpec.Core.Graphics;
namespace ZXSpec.Wpf;

public static class Strokes
{
    /// <summary>Cells between two mouse positions, so fast drags leave no gaps.</summary>
    public static IEnumerable<(int X, int Y)> Line((int X, int Y) a, (int X, int Y) b) { int n = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)); for (int i = 0; i <= n; i++) yield return n == 0 ? b : ((int)Math.Round(a.X + (double)(b.X - a.X) * i / n), (int)Math.Round(a.Y + (double)(b.Y - a.Y) * i / n)); }
}
/// <summary>Zoomed pixel grid. Left button draws, right button erases.</summary>
public sealed class PixelGrid : FrameworkElement
{
    public static readonly DependencyProperty ArtProperty = DependencyProperty.Register(nameof(Art), typeof(PixelArt), typeof(PixelGrid), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender)); public PixelArt? Art { get => (PixelArt?)GetValue(ArtProperty); set => SetValue(ArtProperty, value); }
    public static readonly DependencyProperty AttrProperty = DependencyProperty.Register(nameof(Attr), typeof(byte), typeof(PixelGrid), new FrameworkPropertyMetadata((byte)0x38, FrameworkPropertyMetadataOptions.AffectsRender)); public byte Attr { get => (byte)GetValue(AttrProperty); set => SetValue(AttrProperty, value); }
    public event Action? Painted; public PixelGrid() { Cursor = Cursors.Cross; System.Windows.Automation.AutomationProperties.SetName(this, "Pixel editor"); } double Cell => Art == null ? 1 : Math.Floor(Math.Min(ActualWidth / Art.Width, ActualHeight / Art.Height));
    protected override void OnRender(DrawingContext dc) { dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); if (Art is not { } a) return; double c = Cell; int br = (Attr & 0x40) != 0 ? 8 : 0; SolidColorBrush B(uint v) => new(Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v)); var ink = B(SpectrumPalette.Rgb[br + (Attr & 7)]); var pap = B(SpectrumPalette.Rgb[br + (Attr >> 3 & 7)]); dc.DrawRectangle(pap, null, new Rect(0, 0, c * a.Width, c * a.Height)); for (int y = 0; y < a.Height; y++) for (int x = 0; x < a.Width; x++) if (a[x, y]) dc.DrawRectangle(ink, null, new Rect(x * c, y * c, c, c)); var thin = new Pen(new SolidColorBrush(Color.FromArgb(70, 128, 128, 128)), 1); var bold = new Pen(new SolidColorBrush(Color.FromArgb(200, 90, 130, 200)), 1); for (int x = 0; x <= a.Width; x++) dc.DrawLine(x % 8 == 0 ? bold : thin, new Point(x * c, 0), new Point(x * c, a.Height * c)); for (int y = 0; y <= a.Height; y++) dc.DrawLine(y % 8 == 0 ? bold : thin, new Point(0, y * c), new Point(a.Width * c, y * c)); }
    void Paint(MouseEventArgs e) { if (Art is not { } a) return; bool on = e.LeftButton == MouseButtonState.Pressed, off = e.RightButton == MouseButtonState.Pressed; if (!on && !off) return; var p = e.GetPosition(this); int x = (int)Math.Floor(p.X / Cell), y = (int)Math.Floor(p.Y / Cell); bool hit = false; foreach (var (u, v) in Strokes.Line(_last ?? (x, y), (x, y))) if (u >= 0 && v >= 0 && u < a.Width && v < a.Height && a[u, v] != on) { a[u, v] = on; hit = true; } _last = (x, y); if (!hit) return; InvalidateVisual(); Painted?.Invoke(); } (int X, int Y)? _last; protected override void OnMouseDown(MouseButtonEventArgs e) { CaptureMouse(); _last = null; Paint(e); } protected override void OnMouseMove(MouseEventArgs e) => Paint(e); protected override void OnMouseUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
}

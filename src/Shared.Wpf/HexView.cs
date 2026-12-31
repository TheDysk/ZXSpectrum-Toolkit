using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
namespace ZXSpec.Wpf;

/// <summary>Scrolling hex and ASCII viewer. Click or drag to select; type hex digits to edit when allowed.</summary>
public sealed class HexView : Grid
{
    readonly ScrollBar _bar; readonly Face _face; Func<int, byte> _read = _ => 0; Action<int, byte>? _write; int _start, _length, _selA, _selB; bool _low; Func<int, string>? _addr;
    public event Action? SelectionChanged; public event Action? Edited; public HexView() { ColumnDefinitions.Add(new()); ColumnDefinitions.Add(new() { Width = GridLength.Auto }); Background = Brushes.White; _face = new Face(this); _bar = new ScrollBar { Orientation = Orientation.Vertical }; SetColumn(_bar, 1); Children.Add(_face); Children.Add(_bar); _bar.ValueChanged += (_, _) => _face.InvalidateVisual(); SizeChanged += (_, _) => Metrics(); MouseWheel += (_, e) => { _bar.Value -= e.Delta / 40; e.Handled = true; }; }
    public int SelectionStart => Math.Min(_selA, _selB); public int SelectionLength => Math.Abs(_selA - _selB) + 1; int Rows => (_length + 15) / 16; int Visible => Math.Max(1, (int)(_face.ActualHeight / Face.H));
    public void Load(int start, int length, Func<int, byte> read, Action<int, byte>? write = null, Func<int, string>? address = null) { bool same = start == _start && length == _length; _start = start; _length = length; _read = read; _write = write; _addr = address; if (!same) { _selA = _selB = start; _bar.Value = 0; } Metrics(); }
    void Metrics() { _bar.ViewportSize = Visible; _bar.LargeChange = Visible; _bar.SmallChange = 1; _bar.Maximum = Math.Max(0, Rows - Visible); _face.InvalidateVisual(); }
    public void Select(int address, int length = 1) { if (address < _start || address >= _start + _length) return; _selA = address; _selB = Math.Min(_start + _length - 1, address + Math.Max(1, length) - 1); int row = (address - _start) / 16; if (row < _bar.Value || row >= _bar.Value + Visible) _bar.Value = Math.Max(0, row - Visible / 3); _low = false; _face.InvalidateVisual(); }
    public void Refresh() => _face.InvalidateVisual();
    sealed class Face : FrameworkElement
    {
        public const double H = 18, W = 7.7; readonly HexView _v; static readonly Typeface Font = new("Consolas, Courier New"); static readonly Brush A = UiHelper.Brush("#7A7F87"), Ink = UiHelper.Brush("#1B1D22"), Sel = UiHelper.Brush("#CFE3FA"), Zero = UiHelper.Brush("#B4B8BF"), Txt = UiHelper.Brush("#1E7B34"); bool _drag; public Face(HexView v) { _v = v; Focusable = true; ClipToBounds = true; FocusVisualStyle = null; Cursor = Cursors.IBeam; System.Windows.Automation.AutomationProperties.SetName(this, "Hex viewer"); }
        const double X0 = 46, C = 2.7 * W, Xt = X0 + 16 * C + 8;
        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(RenderSize)); double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; int top = (int)_v._bar.Value, s = _v.SelectionStart, e = s + _v.SelectionLength; void T(string t, double x, double y, Brush b) => dc.DrawText(new FormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 13, b, dpi), new Point(x, y));
            for (int r = 0; r <= _v.Visible && top + r < _v.Rows; r++) { int a = _v._start + (top + r) * 16; double y = r * H; T(_v._addr?.Invoke(a) ?? a.ToString("X4"), 6, y, A); for (int i = 0; i < 16 && a + i < _v._start + _v._length; i++) { byte b = _v._read(a + i); if (a + i >= s && a + i < e) { dc.DrawRectangle(Sel, null, new Rect(X0 + i * C - 3, y, C, H)); dc.DrawRectangle(Sel, null, new Rect(Xt + i * W, y, W, H)); } T(b.ToString("X2"), X0 + i * C, y, b == 0 ? Zero : Ink); T(b is >= 32 and < 127 ? ((char)b).ToString() : "·", Xt + i * W, y, b is >= 32 and < 127 ? Txt : Zero); } }
        }
        int? Hit(Point p) { int r = (int)(p.Y / H) + (int)_v._bar.Value; int c = p.X >= Xt ? (int)((p.X - Xt) / W) : (int)((p.X - X0 + 3) / C); if (r < 0 || c < 0 || c > 15) return null; int a = _v._start + r * 16 + c; return a < _v._start + _v._length ? a : null; }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); if (Hit(e.GetPosition(this)) is int a) { if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0) _v._selA = a; _v._selB = a; _v._low = false; _drag = CaptureMouse(); InvalidateVisual(); _v.SelectionChanged?.Invoke(); } }
        protected override void OnMouseMove(MouseEventArgs e) { if (_drag && Hit(e.GetPosition(this)) is int a && a != _v._selB) { _v._selB = a; InvalidateVisual(); _v.SelectionChanged?.Invoke(); } } protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { _drag = false; ReleaseMouseCapture(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int d = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Up => -16, Key.Down => 16, Key.PageUp => -16 * _v.Visible, Key.PageDown => 16 * _v.Visible, _ => 0 }; if (d != 0) { int a = Compat.Clamp(_v._selB + d, _v._start, _v._start + _v._length - 1); if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0) { _v.Select(a); } else { _v._selB = a; InvalidateVisual(); } _v.SelectionChanged?.Invoke(); e.Handled = true; return; }
            int h = e.Key is >= Key.D0 and <= Key.D9 ? e.Key - Key.D0 : e.Key is >= Key.NumPad0 and <= Key.NumPad9 ? e.Key - Key.NumPad0 : e.Key is >= Key.A and <= Key.F ? e.Key - Key.A + 10 : -1; if (h < 0 || _v._write == null || Keyboard.Modifiers != ModifierKeys.None) return; int at = _v._selB; byte b = _v._read(at); _v._write(at, (byte)(_v._low ? b & 0xF0 | h : b & 0x0F | h << 4)); if (_v._low && at + 1 < _v._start + _v._length) { _v.Select(at + 1); } else _v._low = !_v._low; _v.Edited?.Invoke(); InvalidateVisual(); e.Handled = true;
        }
    }
}

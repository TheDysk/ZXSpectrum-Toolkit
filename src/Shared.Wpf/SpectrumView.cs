using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ZXSpec.Core.Graphics;
using ZXSpec.Core.Machine;
namespace ZXSpec.Wpf;

/// <summary>Live picture and keyboard for the built-in emulator (needs the user's own ROM).</summary>
public sealed class SpectrumView : Border
{
    readonly Image _img = new() { Stretch = Stretch.Uniform }; readonly DispatcherTimer _t = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(20) }; readonly WriteableBitmap _bmp = new(320, 256, 96, 96, PixelFormats.Bgr32, null); readonly int[] _px = new int[320 * 256]; readonly HashSet<char> _down = new(); DateTime _last; double _owed; public SpectrumMachine? Machine { get; private set; }
    /// <summary>Raised after the machine is stopped by an error.</summary>
    public event Action<string>? Stopped; public bool Running => _t.IsEnabled;
    public SpectrumView() { Focusable = true; Background = Brushes.Black; RenderOptions.SetBitmapScalingMode(_img, BitmapScalingMode.NearestNeighbor); _img.Source = _bmp; Child = _img; _t.Tick += (_, _) => Tick(); Unloaded += (_, _) => _t.Stop(); FocusVisualStyle = null; System.Windows.Automation.AutomationProperties.SetName(this, "Spectrum screen. Click, then type to use the Spectrum keyboard"); }
    public void Start(SpectrumMachine m) { Machine = m; _down.Clear(); _last = DateTime.UtcNow; _owed = 0; _t.Start(); Focus(); } public void Stop() => _t.Stop(); public void Resume() { if (Machine != null) { _last = DateTime.UtcNow; _t.Start(); } }
    void Tick()
    {
        if (Machine == null) return; var now = DateTime.UtcNow; _owed = Math.Min(5, _owed + (now - _last).TotalMilliseconds / 20); _last = now; try { while (_owed >= 1) { Machine.RunFrame(); _owed--; } } catch (Exception e) when (e is IndexOutOfRangeException or InvalidOperationException) { _t.Stop(); Stopped?.Invoke(e.Message); return; } Draw();
    }
    void Draw() { var st = Machine!.State; var scr = ScreenImage.Parse(st.GetScreen()).Render(Machine.Frames / 16 % 2 == 1); int b = (int)SpectrumPalette.Rgb[st.Border]; for (int y = 0; y < 256; y++) for (int x = 0; x < 320; x++) _px[y * 320 + x] = x is >= 32 and < 288 && y is >= 32 and < 224 ? (int)scr.Get(x - 32, y - 32) : b; _bmp.WritePixels(new Int32Rect(0, 0, 320, 256), _px, 1280, 0); }
    static char? Map(Key k) => k switch { >= Key.A and <= Key.Z => (char)('a' + (k - Key.A)), >= Key.D0 and <= Key.D9 => (char)('0' + (k - Key.D0)), >= Key.NumPad0 and <= Key.NumPad9 => (char)('0' + (k - Key.NumPad0)), Key.Return => '\r', Key.Space => ' ', Key.Back => '\b', Key.LeftShift => '\x01', Key.LeftCtrl or Key.RightCtrl or Key.RightShift => '\x02', Key.OemComma => ',', Key.OemPeriod => '.', Key.OemSemicolon => ';', Key.OemQuotes => '"', Key.OemMinus => '-', Key.OemPlus => '=', Key.OemQuestion => '/', _ => null };
    void Apply() { if (Machine == null) return; Machine.ReleaseKeys(); foreach (char c in _down) if (c == '\x01') Machine.KeyRows[0] &= 0xFE; else if (c == '\x02') Machine.KeyRows[7] &= 0xFD; else Machine.PressKey(c); if (Keyboard.IsKeyDown(Key.Left)) Arrow('5'); if (Keyboard.IsKeyDown(Key.Down)) Arrow('6'); if (Keyboard.IsKeyDown(Key.Up)) Arrow('7'); if (Keyboard.IsKeyDown(Key.Right)) Arrow('8'); void Arrow(char d) { Machine.KeyRows[0] &= 0xFE; Machine.PressKey(d); } }
    protected override void OnMouseDown(MouseButtonEventArgs e) { Focus(); e.Handled = true; } protected override void OnKeyDown(KeyEventArgs e) { if (e.Key is Key.F5 or Key.F6 or Key.F7 or Key.Tab) return; if (Map(e.Key) is char c) _down.Add(c); Apply(); e.Handled = true; } protected override void OnKeyUp(KeyEventArgs e) { if (Map(e.Key) is char c) _down.Remove(c); Apply(); e.Handled = true; } protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { _down.Clear(); Machine?.ReleaseKeys(); }
}

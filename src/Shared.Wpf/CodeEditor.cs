using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ZXSpec.Core.Basic;
namespace ZXSpec.Wpf;

/// <summary>Text editor with line numbers, syntax colouring and error markers. A transparent TextBox does the editing; a layer beneath draws the text.</summary>
public sealed class CodeEditor : Border
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(CodeEditor), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => { var c = (CodeEditor)d; if (c.Box.Text != (string)e.NewValue) c.Box.Text = (string)e.NewValue ?? ""; }));
    public static readonly DependencyProperty IsAsmProperty = DependencyProperty.Register(nameof(IsAsm), typeof(bool), typeof(CodeEditor), new PropertyMetadata(false, (d, _) => ((CodeEditor)d)._layer.InvalidateVisual()));
    public static readonly DependencyProperty IsReadOnlyProperty = DependencyProperty.Register(nameof(IsReadOnly), typeof(bool), typeof(CodeEditor), new PropertyMetadata(false, (d, e) => ((CodeEditor)d).Box.IsReadOnly = (bool)e.NewValue));
    public static readonly DependencyProperty MarkedLinesProperty = DependencyProperty.Register(nameof(MarkedLines), typeof(IReadOnlyCollection<int>), typeof(CodeEditor), new PropertyMetadata(null, (d, _) => ((CodeEditor)d)._layer.InvalidateVisual()));
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public bool IsAsm { get => (bool)GetValue(IsAsmProperty); set => SetValue(IsAsmProperty, value); }
    public bool IsReadOnly { get => (bool)GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    /// <summary>1-based lines shown with a red marker.</summary>
    public IReadOnlyCollection<int>? MarkedLines { get => (IReadOnlyCollection<int>?)GetValue(MarkedLinesProperty); set => SetValue(MarkedLinesProperty, value); }
    public TextBox Box { get; } readonly Layer _layer; const double Gutter = 52;
    /// <summary>Raised with the 1-based line when the caret moves.</summary>
    public event Action<int>? CaretLineChanged;

    // Lines are worked out here rather than asked of the TextBox: nothing wraps, so they are simply the lines of the text.
    int[] _starts = { 0 }; string _for = "";
    int[] Starts { get { var t = Box.Text; if (!ReferenceEquals(t, _for)) { var l = new List<int> { 0 }; for (int i = 0; i < t.Length; i++) if (t[i] == '\n' || t[i] == '\r' && (i + 1 == t.Length || t[i + 1] != '\n')) l.Add(i + 1); _starts = l.ToArray(); _for = t; } return _starts; } }
    int LineCount => Starts.Length; int LineStart(int line) => Starts[line]; int LineAt(int position) { int i = Array.BinarySearch(Starts, position); return i < 0 ? ~i - 1 : i; }
    string LineText(int line) { var s = Starts; int a = s[line], b = line + 1 < s.Length ? s[line + 1] : _for.Length; return _for.Substring(a, b - a).TrimEnd('\r', '\n'); }

    // Where the text box puts its first line, and how far apart its lines are. They are measured once a layout is complete and then remembered,
    // because a text box can't say where anything is while it is being laid out, which is just when a change has to be drawn.
    double _top = 2, _left = 4, _height; bool _measuring; double LineHeight => _height > 0 ? _height : Box.FontFamily.LineSpacing * Box.FontSize;
    void Measure()
    {
        if (_measuring || !Box.IsLoaded || !Box.IsVisible || !Box.IsMeasureValid || !Box.IsArrangeValid) return; _measuring = true;
        try
        {
            var r = Box.GetRectFromCharacterIndex(0); if (r.IsEmpty || r.Height <= 0) return; double h = r.Height; if (LineCount > 1) { var n = Box.GetRectFromCharacterIndex(LineStart(1)); if (!n.IsEmpty && n.Top > r.Top) h = n.Top - r.Top; }
            double top = r.Top + Box.VerticalOffset, left = r.Left + Box.HorizontalOffset; if (Math.Abs(top - _top) + Math.Abs(left - _left) + Math.Abs(h - _height) < .01) return; _top = top; _left = left; _height = h; _layer.InvalidateVisual();
        }
        finally { _measuring = false; }
    }

    public CodeEditor()
    {
        BorderBrush = UiHelper.Brush("#D5D8DE"); BorderThickness = new Thickness(1); Background = Brushes.White; SnapsToDevicePixels = true; Focusable = false;
        Box = new TextBox { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas, Courier New"), FontSize = 14, Background = Brushes.Transparent, Foreground = Brushes.Transparent, CaretBrush = Brushes.Black, BorderThickness = new Thickness(0), Margin = new Thickness(Gutter, 0, 0, 0), Padding = new Thickness(2), VerticalContentAlignment = VerticalAlignment.Top, SelectionBrush = UiHelper.Brush("#3B82D6"), SelectionOpacity = .35, UndoLimit = 500 }; System.Windows.Automation.AutomationProperties.SetName(Box, "Source editor");
        _layer = new Layer(this) { IsHitTestVisible = false, ClipToBounds = true }; var g = new Grid(); g.Children.Add(_layer); g.Children.Add(Box); Child = g;
        Box.TextChanged += (_, _) => { if (Text != Box.Text) SetCurrentValue(TextProperty, Box.Text); _layer.InvalidateVisual(); }; Box.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => _layer.InvalidateVisual())); Box.SizeChanged += (_, _) => _layer.InvalidateVisual(); int last = -1; Box.SelectionChanged += (_, _) => { int l = LineAt(Box.CaretIndex) + 1; if (l != last) { last = l; _layer.InvalidateVisual(); CaretLineChanged?.Invoke(l); } };
        Box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Return && !IsReadOnly && !IsAsm && Keyboard.Modifiers == ModifierKeys.None) AutoNumber(e); }; Loaded += (_, _) => _layer.InvalidateVisual(); Box.LayoutUpdated += (_, _) => Measure();
    }
    /// <summary>Pressing Enter at the end of a numbered line starts the next one ten higher.</summary>
    void AutoNumber(KeyEventArgs e)
    {
        int i = LineAt(Box.CaretIndex); if (i < 0 || Box.SelectionLength > 0) return; var t = LineText(i); int st = LineStart(i); if (Box.CaretIndex != st + t.Length) return; int k = 0; while (k < t.Length && char.IsDigit(t[k])) k++; if (k == 0 || k == t.Length || !int.TryParse(t[..k], out int n) || n > 9980) return; int nx = n + 10; if (i + 1 < LineCount) { var u = LineText(i + 1); int q = 0; while (q < u.Length && char.IsDigit(u[q])) q++; if (q > 0 && int.TryParse(u[..q], out int m) && m <= nx) nx = m - n > 1 ? n + (m - n) / 2 : 0; } if (nx == 0) return; Insert($"\r\n{nx} "); e.Handled = true;
    }
    public void Insert(string s) { int p = Box.SelectionStart; Box.SelectedText = s; Box.SelectionLength = 0; Box.CaretIndex = p + s.Length; Box.Focus(); }
    public void GoToLine(int line) { if (line < 1 || line > LineCount) return; int s = LineStart(line - 1); Box.Focus(); Box.Select(s, LineText(line - 1).Length); Box.ScrollToLine(line - 1); }
    public void Reveal(int line) { if (line < 1 || line > LineCount) return; Box.ScrollToLine(Math.Min(LineCount - 1, line + 10)); Box.ScrollToLine(line - 1); Box.CaretIndex = LineStart(line - 1); }

    static readonly Dictionary<SpanKind, Brush> Colours = new() { [SpanKind.Keyword] = UiHelper.Brush("#0B4FA8"), [SpanKind.Number] = UiHelper.Brush("#9A3E00"), [SpanKind.String] = UiHelper.Brush("#1E7B34"), [SpanKind.Comment] = UiHelper.Brush("#7A7F87"), [SpanKind.Label] = UiHelper.Brush("#8A1F63"), [SpanKind.Directive] = UiHelper.Brush("#7B2FB5"), [SpanKind.Escape] = UiHelper.Brush("#B3261E"), [SpanKind.Register] = UiHelper.Brush("#1B6B7A") };
    sealed class Layer : FrameworkElement
    {
        readonly CodeEditor _e; static readonly Brush GutterBg = UiHelper.Brush("#F4F5F7"), GutterFg = UiHelper.Brush("#7A7F87"), Now = UiHelper.Brush("#EEF4FC"), Mark = UiHelper.Brush("#B3261E"), MarkBg = UiHelper.Brush("#FBE9E7"), Ink = UiHelper.Brush("#1B1D22"); public Layer(CodeEditor e) => _e = e;
        // Laying out a line of text is slow, so the finished drawing of each line is kept from one redraw to the next.
        readonly Dictionary<(string Text, int Kind), (Drawing Art, double Width)> _done = new(); double _dpi;
        (Drawing Art, double Width) Line(string text, int kind, double dpi, Func<FormattedText> make)
        {
            if (dpi != _dpi || _done.Count > 2000) { _done.Clear(); _dpi = dpi; } if (_done.TryGetValue((text, kind), out var d)) return d;
            var f = make(); var g = new DrawingGroup(); using (var dc = g.Open()) dc.DrawText(f, new Point()); g.Freeze(); return _done[(text, kind)] = (g, f.Width);
        }
        static void Put(DrawingContext dc, Drawing art, double x, double y) { dc.PushTransform(new TranslateTransform(x, y)); dc.DrawDrawing(art); dc.Pop(); }
        protected override void OnRender(DrawingContext dc)
        {
            var b = _e.Box; dc.DrawRectangle(GutterBg, null, new Rect(0, 0, Gutter, ActualHeight)); if (!b.IsLoaded) return; double h = _e.LineHeight, top = _e._top - b.VerticalOffset, left = _e._left - b.HorizontalOffset; int first = Math.Max(0, (int)Math.Floor(-top / h)), last = Math.Min(_e.LineCount - 1, (int)Math.Floor((ActualHeight - top) / h)); double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; var face = new Typeface(b.FontFamily, b.FontStyle, b.FontWeight, b.FontStretch); int caret = _e.LineAt(b.CaretIndex); bool asm = false; if (!_e.IsAsm) for (int i = 0; i < first && i < _e.LineCount; i++) asm = InAsm(_e.LineText(i), asm);
            var clip = new RectangleGeometry(new Rect(Gutter, 0, Math.Max(0, ActualWidth - Gutter), ActualHeight));
            for (int i = first; i <= last; i++)
            {
                double y = top + i * h; bool bad = _e.MarkedLines?.Contains(i + 1) == true; if (bad) dc.DrawRectangle(MarkBg, null, new Rect(Gutter, y, Math.Max(0, ActualWidth - Gutter), h)); else if (i == caret) dc.DrawRectangle(Now, null, new Rect(Gutter, y, Math.Max(0, ActualWidth - Gutter), h));
                var label = (i + 1).ToString(); var no = Line(label, bad ? 3 : 2, dpi, () => new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 12, bad ? Mark : GutterFg, dpi)); Put(dc, no.Art, Gutter - 8 - no.Width, y + 1); if (bad) dc.DrawEllipse(Mark, null, new Point(8, y + h / 2), 3.5, 3.5);
                var t = _e.LineText(i); bool now = asm; if (!_e.IsAsm) { asm = InAsm(t, asm); if (!asm) now = false; } if (t.Length == 0) continue; var f = Line(t, now ? 1 : 0, dpi, () => { var x = new FormattedText(t.Replace("\t", "    "), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, b.FontSize, Ink, dpi); if (!t.Contains('\t')) foreach (var sp in _e.IsAsm ? SyntaxHighlighter.Asm(t) : SyntaxHighlighter.Basic(t, now)) if (sp.Length > 0 && Colours.TryGetValue(sp.Kind, out var c)) x.SetForegroundBrush(c, sp.Start, Math.Min(sp.Length, t.Length - sp.Start)); return x; }); dc.PushClip(clip); Put(dc, f.Art, Gutter + left, y); dc.Pop();
            }
        }
        static bool InAsm(string l, bool now) { var t = l.Trim().TrimStart("0123456789".ToCharArray()).Trim(); return t.Equals("ASM", StringComparison.OrdinalIgnoreCase) || now && !t.Equals("END ASM", StringComparison.OrdinalIgnoreCase); }
    }
}

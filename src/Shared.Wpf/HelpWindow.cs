using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
namespace ZXSpec.Wpf;

/// <summary>Small windows shared by the three programs: help, About, and asking for a few values.</summary>
public static class Popups
{
    static Window Make(string title, double w, double h) { var o = Application.Current?.MainWindow; var win = new Window { Title = title, Width = w, Height = h, MinWidth = 320, MinHeight = 160, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, Background = (Brush)Application.Current!.FindResource("Paper") }; if (o != null && o.IsLoaded) win.Owner = o; win.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) win.Close(); }; return win; }
    static Button Btn(string text, Action click, bool primary = false) { var b = new Button { Content = text, MinWidth = 84, Margin = new Thickness(8, 0, 0, 0), IsDefault = primary }; if (primary) b.Style = (Style)Application.Current.FindResource("Primary"); b.Click += (_, _) => click(); return b; }

    /// <summary>Shows help. Lines starting with "# " are headings and lines starting with "- " are list items.</summary>
    public static void Help(string title, string text)
    {
        var w = Make(title, 680, 640); var p = new StackPanel { Margin = new Thickness(20, 14, 20, 14) };
        foreach (var raw in text.Replace("\r", "").Split('\n')) { if (raw.Length == 0) continue; bool head = raw.StartsWith("# "), item = raw.StartsWith("- "); string s = head || item ? raw[2..] : raw; var t = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(item ? 14 : 0, head ? 12 : 2, 0, head ? 4 : 4), FontSize = head ? 16 : 13, FontWeight = head ? FontWeights.SemiBold : FontWeights.Normal }; int k = item ? s.IndexOf(": ", StringComparison.Ordinal) : -1; if (k > 0) { t.Inlines.Add(new Run(s[..(k + 1)]) { FontWeight = FontWeights.SemiBold }); t.Inlines.Add(new Run(s[(k + 1)..])); } else t.Text = s; p.Children.Add(t); }
        var d = new DockPanel(); var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12) }; bar.Children.Add(Btn("Close", w.Close, true)); DockPanel.SetDock(bar, Dock.Bottom); d.Children.Add(bar); d.Children.Add(new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); w.Content = d; w.ShowDialog();
    }
    /// <summary>The author's address, put together here so that it is not in the source or the documents as plain text.</summary>
    static string Contact() => string.Join("\u0040", "thedysk", string.Join(".", "gmail", "com"));
    public static void About(string name, string what)
    {
        var a = Assembly.GetEntryAssembly()!; string v = a.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? a.GetName().Version!.ToString(3), c = a.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? ""; var w = Make("About " + name, 440, 360); w.ResizeMode = ResizeMode.NoResize;
        var p = new StackPanel { Margin = new Thickness(22, 18, 22, 10) }; void T(string s, double size = 13, bool bold = false) => p.Children.Add(new TextBlock { Text = s, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 7) }); T(name, 21, true); p.Children.Add(new System.Windows.Shapes.Rectangle { Height = 3, Fill = (Brush)Application.Current.FindResource("Stripes"), Margin = new Thickness(0, 0, 0, 10) }); T("Version " + v); T(what); if (c.Length > 0) T(c + " - " + Contact()); T("Free software under the MIT licence."); T("No Sinclair ROM is included. Features that need one use your own copy.");
        var d = new DockPanel(); var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12) }; bar.Children.Add(Btn("Close", w.Close, true)); DockPanel.SetDock(bar, Dock.Bottom); d.Children.Add(bar); d.Children.Add(p); w.Content = d; w.ShowDialog();
    }
    /// <summary>Asks for a few values. "[x]" and "[ ]" become tick boxes that return "yes" or "no". Returns null if the user cancels.</summary>
    public static string[]? Ask(string title, string intro, params (string Label, string Value)[] fields)
    {
        var w = Make(title, 430, 0); w.SizeToContent = SizeToContent.Height; w.ResizeMode = ResizeMode.NoResize; var p = new StackPanel { Margin = new Thickness(18) }; if (intro.Length > 0) p.Children.Add(new TextBlock { Text = intro, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) }); var boxes = new List<Func<string>>(); TextBox? first = null;
        foreach (var (l, v) in fields) { if (v is "[x]" or "[ ]") { var c = new CheckBox { Content = l, IsChecked = v == "[x]", Margin = new Thickness(0, 8, 0, 2) }; boxes.Add(() => c.IsChecked == true ? "yes" : "no"); p.Children.Add(c); continue; } p.Children.Add(new TextBlock { Text = l, Margin = new Thickness(0, 4, 0, 3) }); var b = new TextBox { Text = v }; System.Windows.Automation.AutomationProperties.SetName(b, l); boxes.Add(() => b.Text); first ??= b; p.Children.Add(b); } string[]? r = null; var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) }; bar.Children.Add(Btn("OK", () => { r = boxes.Select(b => b()).ToArray(); w.Close(); }, true)); bar.Children.Add(Btn("Cancel", w.Close)); p.Children.Add(bar); w.Content = p; w.Loaded += (_, _) => { if (first != null) { first.Focus(); first.SelectAll(); } }; w.ShowDialog(); return r;
    }
}

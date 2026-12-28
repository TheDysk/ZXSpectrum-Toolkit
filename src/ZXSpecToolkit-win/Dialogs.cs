using System.Windows;
using System.Windows.Controls;
using ZXSpec.Core.Formats;
using ZXSpec.Core.Graphics;
using ZXSpec.Wpf;
namespace ZXSpec.Toolkit;

/// <summary>Read-only text in its own window.</summary>
public sealed class TextWindow : Window { public TextWindow(string title, string text) { Title = title; Owner = Application.Current.MainWindow; Width = 720; Height = 460; WindowStartupLocation = WindowStartupLocation.CenterOwner; Content = new TextBox { Text = text, IsReadOnly = true, FontFamily = new("Consolas"), FontSize = 13, BorderThickness = new(0), Padding = new(12), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top }; } }
/// <summary>Collects loader options and inserts the generated BASIC program at the top of the archive.</summary>
public static class LoaderDialog
{
    public static void Show(ArchivePane pane, MainViewModel vm)
    {
        var files = pane.Current!.Entries.Where(e => !e.IsControl).Select(e => e.File).ToList(); var first = LoaderGenerator.Build(files, new()); var g = new Grid { Margin = new(16) }; g.ColumnDefinitions.Add(new() { Width = new(170) }); g.ColumnDefinitions.Add(new()); int row = 0; T Add<T>(string label, T c) where T : FrameworkElement { g.RowDefinitions.Add(new() { Height = GridLength.Auto }); var t = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }; Grid.SetRow(t, row); Grid.SetRow(c, row++); Grid.SetColumn(c, 1); c.Margin = new(0, 0, 0, 8); System.Windows.Automation.AutomationProperties.SetName(c, label); g.Children.Add(t); g.Children.Add(c); return c; } ComboBox Col(int i) => new() { ItemsSource = SpectrumPalette.Names, SelectedIndex = i };
        var name = Add("Program name", new TextBox { Text = "loader" }); var border = Add("BORDER", Col(0)); var paper = Add("PAPER", Col(0)); var ink = Add("INK", Col(0)); var clear = Add("CLEAR address", new TextBox { Text = (SnapshotConverter.FindClear(first.Data) ?? 32767).ToString() }); var usr = Add("Start (USR) address", new TextBox { Text = (SnapshotConverter.FindUsr(first.Data) ?? 32768).ToString() }); var hide = Add("Hide tape messages", new CheckBox { IsChecked = true }); var ok = new Button { Content = "Insert loader", IsDefault = true, Style = (Style)Application.Current.Resources["Primary"] }; var no = new Button { Content = "Cancel", IsCancel = true }; Add("", new StackPanel { Orientation = Orientation.Horizontal, Children = { ok, no } }); var w = new Window { Title = "Insert BASIC loader", Owner = Application.Current.MainWindow, Width = 420, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = g, FontSize = 13 };
        ok.Click += (_, _) => { if (!int.TryParse(clear.Text, out int c) || !int.TryParse(usr.Text, out int u) || c is < 16384 or > 65535 || u is < 0 or > 65535) { UiHelper.Error("CLEAR and USR must be addresses."); return; } var f = LoaderGenerator.Build(files, new() { Name = name.Text, Border = border.SelectedIndex, Paper = paper.SelectedIndex, Ink = ink.SelectedIndex, Clear = c, Start = u, HideMessages = hide.IsChecked == true }, pane.Current.Model.Format is "dsk" or "mdr"); int at = pane.Current.Model.Entries.TakeWhile(e => e.IsControl).Count(); pane.Current.Model.Entries.Insert(at, new ArchiveEntry { File = f }); pane.Current.Reload(); pane.Current.Dirty = true; vm.Status = "Loader inserted"; w.DialogResult = true; }; w.ShowDialog();
    }
}

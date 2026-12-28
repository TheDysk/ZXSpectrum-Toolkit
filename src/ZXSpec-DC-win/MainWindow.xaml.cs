using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ZXSpec.Core.Decompiler;
using ZXSpec.Wpf;
namespace ZXSpec.DCWin;

public partial class MainWindow : Window
{
    static System.Windows.Controls.ScrollViewer? Scroller(DependencyObject d) { if (d is System.Windows.Controls.ScrollViewer s) return s; for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(d); i++) if (Scroller(System.Windows.Media.VisualTreeHelper.GetChild(d, i)) is { } r) return r; return null; }
    readonly WorkbenchViewModel _vm = new();
    public MainWindow()
    {
        InitializeComponent(); DataContext = _vm; ((ContextMenu)Resources["MarkMenu"]).DataContext = _vm; Hex.ContextMenu = new ContextMenu { DataContext = _vm }; foreach (var (h, k) in new[] { ("Mark as code", "Code"), ("Mark as byte data", "Byte"), ("Mark as 16-bit word table", "Word"), ("Mark as ASCII text", "Text"), ("Mark as sprite graphics...", "Sprite"), ("Classify automatically", "Unknown") }) Hex.ContextMenu.Items.Add(new MenuItem { Header = h, Command = _vm.MarkCommand, CommandParameter = k });
        _vm.ScrollTo += i => { if (i < Listing.Items.Count) { Listing.SelectedItems.Clear(); Listing.SelectedIndex = i; Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => { if (Scroller(Listing) is { } v) v.ScrollToVerticalOffset(Math.Max(0, i - 5)); }); } }; _vm.HexChanged += () => { if (_vm.Bank is { } b) Hex.Load(b.Start, b.Length, _vm.ReadBank); }; _vm.HexSelect += (l, n) => Hex.Select(l.Address, n); Hex.SelectionChanged += () => { _vm.UseHexSelection = true; _vm.HexSelection = (Hex.SelectionStart, Hex.SelectionLength); _vm.GraphicsStart = Hex.SelectionStart; }; Hex.PreviewMouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) _vm.Go(_vm.LocationInBank(Hex.SelectionStart)); };
        Loaded += (_, _) => { var a = Environment.GetCommandLineArgs(); if (a.Length > 1 && System.IO.File.Exists(a[1])) Try(() => _vm.OpenFile(a[1])); };
    }
    static void Try(Action a) { try { a(); } catch (Exception e) when (UiHelper.IsUserError(e)) { UiHelper.Error(e.Message); } } void OnSelect(object s, SelectionChangedEventArgs e) { _vm.UseHexSelection = false; _vm.SelectedLines = Listing.SelectedItems.Cast<ListingLine>().ToList(); if (_vm.SelectedLines.Count == 1 && !_vm.SelectedLines[0].IsHeader) { _vm.Selected = _vm.SelectedLines[0]; _vm.ShowInGraphics(); } } void OnLink(object s, MouseButtonEventArgs e) { if (((FrameworkElement)s).DataContext is ListingLine { Target: not null } l && Keyboard.Modifiers == ModifierKeys.None) { _vm.Selected = l; _vm.Follow(l); e.Handled = true; } } void OnFollow(object s, MouseButtonEventArgs e) => _vm.Follow(_vm.Selected); void OnListKey(object s, KeyEventArgs e) { if (e.Key == Key.Return) { _vm.Follow(_vm.Selected); e.Handled = true; } else if (e.Key == Key.Back) _vm.BackCommand.Execute(null); }
    void OnCall(object s, RoutedPropertyChangedEventArgs<object> e) { if (e.NewValue is CallItem c) _vm.Go(c.Start); } void OnBookmark(object s, MouseButtonEventArgs e) { if (_vm.SelectedBookmark is { } b) _vm.Go(b.Location); } void OnGoKey(object s, KeyEventArgs e) { if (e.Key == Key.Return) _vm.GoToCommand.Execute(null); } void OnCommitKey(object s, KeyEventArgs e) { if (e.Key == Key.Return) Try(() => ((TextBox)s).GetBindingExpression(TextBox.TextProperty)!.UpdateSource()); } void OnStep(object s, RoutedEventArgs e) => _vm.GraphicsStart += int.Parse((string)((Button)s).Tag); void OnWheel(object s, MouseWheelEventArgs e) { _vm.GraphicsStart -= Math.Sign(e.Delta) * 8 * _vm.GraphicsWidth; e.Handled = true; } void OnDrop(object s, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f) Try(() => _vm.OpenFile(f[0])); } protected override void OnClosing(CancelEventArgs e) { e.Cancel = _vm.Dirty && !UiHelper.Ask("The control file has unsaved changes. Close without saving?"); base.OnClosing(e); }
}

using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using ZXSpec.Core.Compiler;
namespace ZXSpec.CWin;

public partial class MainWindow : Window
{
    readonly IdeViewModel _vm = new(); readonly DesignerViewModel _design;
    public MainWindow()
    {
        InitializeComponent(); DataContext = _vm; _design = new(_vm); SpriteTab.DataContext = _design; MapTab.DataContext = _design; Map.DataContext = _design; _vm.GoToLine += l => Editor.GoToLine(l); _vm.InsertText += t => Editor.Insert(t); _vm.ReplaceText += t => { Editor.Box.SelectAll(); Editor.Box.SelectedText = t; Editor.Box.CaretIndex = 0; }; Keys.Insert += t => Editor.Insert(t); SpriteGrid.Painted += _design.PreviewSprite; TileGrid.Painted += _design.Touch; _vm.PreviewReady += m => { Tabs.SelectedItem = PreviewTab; PauseButton.Content = "Pause"; Dispatcher.BeginInvoke(() => Spectrum.Start(m), System.Windows.Threading.DispatcherPriority.Background); }; Spectrum.Stopped += m => _vm.Status = "Preview stopped: " + m;
        // Moving the caret shows the matching assembly, so the two panes stay side by side.
        Editor.CaretLineChanged += l => { CaretText.Text = $"Line {l}"; if (Tabs.SelectedIndex == 0 && _vm.Last is { } r && r.AsmLineForSource.TryGetValue(l, out int a)) AsmView.Reveal(a); }; Loaded += (_, _) => { var a = Environment.GetCommandLineArgs(); if (a.Length > 1 && System.IO.File.Exists(a[1])) try { _vm.OpenFile(a[1]); } catch (Exception e) when (Wpf.UiHelper.IsUserError(e)) { Wpf.UiHelper.Error(e.Message); } Editor.Box.Focus(); };
    }
    protected override void OnClosing(CancelEventArgs e) { e.Cancel = !_vm.Discard(); base.OnClosing(e); } void OnProblem(object s, MouseButtonEventArgs e) => Jump(); void OnProblemKey(object s, KeyEventArgs e) { if (e.Key == Key.Return) Jump(); } void Jump() { if (ProblemList.SelectedItem is Diagnostic d) _vm.OpenProblem(d); } void OnPause(object s, RoutedEventArgs e) { if (Spectrum.Running) { Spectrum.Stop(); PauseButton.Content = "Continue"; } else { Spectrum.Resume(); PauseButton.Content = "Pause"; } }
    void OnDrop(object s, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f && _vm.Discard()) _vm.OpenFile(f[0]); }
}

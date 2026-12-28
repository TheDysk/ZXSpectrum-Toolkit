using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ZXSpec.Core.Formats;
using ZXSpec.Wpf;
namespace ZXSpec.Toolkit;

public partial class MainWindow : Window
{
    readonly MainViewModel _vm = new();
    public MainWindow()
    {
        InitializeComponent(); DataContext = _vm; _vm.Snapshot.HexChanged += () => { var s = _vm.Snapshot.State; if (s == null) return; int b = _vm.Snapshot.Bank; int org = b == 5 ? 0x4000 : b == 2 ? 0x8000 : 0xC000; BankHex.Load(org, 0x4000, a => s.Banks[b][a & 0x3FFF], (a, v) => s.Banks[b][a & 0x3FFF] = v); }; BankHex.Edited += _vm.Snapshot.Refresh; _vm.Deck.PulsesChanged += () => Wave.Load(_vm.Deck.Pulses);
        Loaded += (_, _) => { foreach (var f in Environment.GetCommandLineArgs().Skip(1).Where(System.IO.File.Exists)) Try(() => Route(f)); };
    }
    /// <summary>Opens a file in the tab that suits it.</summary>
    void Route(string f) { switch (MediaIO.ExtensionOf(f)) { case "sna": case "z80": case "szx": case "rzx": Tabs.SelectedIndex = 2; _vm.Snapshot.Open(f); break; case "pok": Tabs.SelectedIndex = 3; _vm.Trainer.OpenPok(f); break; case "png": case "jpg": case "bmp": case "gif": case "scr": Tabs.SelectedIndex = 1; _vm.Screen.Open(f); break; default: (_vm.Left.HasTab && !_vm.Right.HasTab ? _vm.Right : _vm.Left).Open(f); break; } }
    static void Try(Action a) { try { a(); } catch (Exception e) when (UiHelper.IsUserError(e)) { UiHelper.Error(e.Message); } } static string[] Dropped(DragEventArgs e) { e.Handled = true; return e.Data.GetData(DataFormats.FileDrop) as string[] ?? Array.Empty<string>(); }
    void OnScreenDrop(object s, DragEventArgs e) { if (Dropped(e) is { Length: > 0 } f) Try(() => _vm.Screen.Open(f[0])); } void OnSnapDrop(object s, DragEventArgs e) { if (Dropped(e) is { Length: > 0 } f) Try(() => _vm.Snapshot.Open(f[0])); } void OnTrainerDrop(object s, DragEventArgs e) { foreach (var f in Dropped(e)) Try(() => { if (MediaIO.ExtensionOf(f) == "pok") _vm.Trainer.OpenPok(f); else _vm.Trainer.OpenGame(f); }); } void OnDeckDrop(object s, DragEventArgs e) { if (Dropped(e) is { Length: > 0 } f) Try(() => _vm.Deck.Open(f[0])); } void OnBatchDrop(object s, DragEventArgs e) => Try(() => _vm.Batch.Add(Dropped(e))); void OnCommit(object s, KeyEventArgs e) { if (e.Key == Key.Return) ((TextBox)s).GetBindingExpression(TextBox.TextProperty)!.UpdateSource(); }
    protected override void OnClosing(CancelEventArgs e) { _vm.Deck.Stop(); int n = _vm.Left.Tabs.Concat(_vm.Right.Tabs).Count(t => t.Dirty); e.Cancel = n > 0 && !UiHelper.Ask($"{n} archive(s) have unsaved changes. Close anyway?"); base.OnClosing(e); }
}

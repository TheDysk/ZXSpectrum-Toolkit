using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ZXSpec.Wpf;
namespace ZXSpec.Toolkit;

public partial class InspectorWindow : Window
{
    readonly InspectorViewModel _vm;
    public InspectorWindow(InspectorViewModel vm)
    {
        InitializeComponent(); DataContext = _vm = vm; Owner = Application.Current.MainWindow; Canvas.Attach(vm); Canvas.Moved += t => Where.Text = t; TileGrid.Painted += vm.StoreTile; Load(); vm.MemoryChanged += Load; vm.Reveal += a => Hex.Select(a, 1); Hex.Edited += vm.Edited;
        Hex.SelectionChanged += () => { _all = false; vm.SelStart = Hex.SelectionStart; vm.SelLength = Math.Max(1, Hex.SelectionLength); SelText.Text = vm.SelLength == 1 ? "Drag over bytes to select them. Type hex digits to change them." : $"{vm.SelLength} bytes from {vm.SelStart}"; }; void Hide(TabItem t, bool show) { if (!show) Tabs.Items.Remove(t); } Hide(BasicTab, vm.HasBasic); Hide(ScreenTab, vm.HasScreen); Hide(SysTab, vm.IsSnapshot); Hide(MapTab, vm.IsSnapshot); if (vm.HasScreen && !vm.IsSnapshot) Tabs.SelectedItem = ScreenTab; else Tabs.SelectedIndex = 0; void Map() => Bar.Show(vm.Areas.ToList()); Map(); vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.Areas)) Map(); }; SelText.Text = "Everything, until you select some bytes";
    }
    bool _all = true; void Load() { if (_all) { _vm.SelStart = _vm.Start; _vm.SelLength = _vm.End - _vm.Start; } int keep = Hex.SelectionStart; Hex.Load(_vm.Start, _vm.End - _vm.Start, _vm.Read, _vm.WriteByte); if (keep >= _vm.Start && keep < _vm.End) Hex.Select(keep, 1); }
    void OnGoKey(object s, KeyEventArgs e) { if (e.Key == Key.Return) _vm.GoCommand.Execute(null); } void OnFollow(object s, MouseButtonEventArgs e) { if (CodeGrid.SelectedItem is CodeRow r) _vm.Follow(r); } void OnCommit(object s, KeyEventArgs e) { if (e.Key == Key.Return) ((TextBox)s).GetBindingExpression(TextBox.TextProperty)!.UpdateSource(); }
}

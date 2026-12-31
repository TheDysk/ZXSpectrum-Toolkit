using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ZXSpec.Core.Formats;
using ZXSpec.Wpf;
namespace ZXSpec.Toolkit;

public partial class ArchivePaneView : UserControl
{
    Point _from; bool _armed; static DragPayload? _payload; public ArchivePaneView() => InitializeComponent(); ArchivePane Pane => (ArchivePane)DataContext; void OnSelection(object s, SelectionChangedEventArgs e) => Pane.Selection = Files.SelectedItems.OfType<ArchiveEntry>().ToList();
    static T? Up<T>(object? o) where T : DependencyObject { var d = o as DependencyObject; while (d != null && d is not T) d = VisualTreeHelper.GetParent(d); return d as T; }
    void OnDown(object s, MouseButtonEventArgs e) { _from = e.GetPosition(null); var row = Up<DataGridRow>(e.OriginalSource); _armed = row != null; if (row is { IsSelected: true } && Files.SelectedItems.Count > 1 && Keyboard.Modifiers == ModifierKeys.None) e.Handled = true; }
    void OnMove(object s, MouseEventArgs e) { if (!_armed || e.LeftButton != MouseButtonState.Pressed) return; var d = e.GetPosition(null) - _from; if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return; _armed = false; var items = Pane.Current?.Entries.Where(x => Pane.Selection.Contains(x)).ToList(); if (items is not { Count: > 0 }) return; _payload = new(Pane, items); var o = new DataObject(); o.SetData("ZXSpec.Entries", "1"); try { var f = Pane.TempFiles(); if (f.Length > 0) o.SetData(DataFormats.FileDrop, f); } catch (Exception x) when (UiHelper.IsUserError(x)) { } try { DragDrop.DoDragDrop(Files, o, DragDropEffects.Copy | DragDropEffects.Move); } finally { _payload = null; } }
    void OnDragOver(object s, DragEventArgs e) { e.Effects = _payload?.From == Pane ? DragDropEffects.Move : _payload != null || e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
    void OnDrop(object s, DragEventArgs e) { e.Handled = true; var row = Up<DataGridRow>(e.OriginalSource); int i = row?.GetIndex() ?? -1; if (row != null && e.GetPosition(row).Y > row.ActualHeight / 2) i++; try { if (_payload != null) Pane.Drop(_payload, null, i < 0 && _payload.From == Pane ? int.MaxValue : i, true); else Pane.Drop(null, e.Data.GetData(DataFormats.FileDrop) as string[], i, Keyboard.Modifiers.HasFlag(ModifierKeys.Control)); } catch (Exception x) when (UiHelper.IsUserError(x)) { UiHelper.Error(x.Message); } }
    void OnOpen(object s, MouseButtonEventArgs e) { if (Up<DataGridRow>(e.OriginalSource) != null && Pane.InspectCommand.CanExecute(null)) { _armed = false; Pane.InspectCommand.Execute(null); } }
    void OnKey(object s, KeyEventArgs e) { if (e.Key == Key.Delete && Pane.DeleteCommand.CanExecute(null)) { Pane.DeleteCommand.Execute(null); e.Handled = true; } } void OnCommit(object s, KeyEventArgs e) { if (e.Key == Key.Return) ((TextBox)s).GetBindingExpression(TextBox.TextProperty)!.UpdateSource(); }
}

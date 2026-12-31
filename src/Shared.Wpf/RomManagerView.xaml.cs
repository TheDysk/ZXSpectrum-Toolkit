using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using ZXSpec.Core.Models;
using ZXSpec.Core.Roms;
namespace ZXSpec.Wpf;

public partial class RomManagerView : UserControl { public RomManagerView() => InitializeComponent(); }
public sealed record ModelRom(SpectrumModel Id, string Model, string File, string Description, string Status);
/// <summary>Settings and ROM checks shared by every program in the suite.</summary>
public sealed class RomManagerViewModel : ObservableObject
{
    readonly SuiteSettings _s; RomRepository _r; ModelRom? _sel; public RomManagerViewModel(SuiteSettings s) { _s = s; _r = s.OpenRepository(); RescanCommand = new(Rescan); ChooseFolderCommand = new(() => { if (UiHelper.Folder("Folder with your ROM files") is { } f) { _s.RomDirectory = f; _s.Save(); Rescan(); } }); OverrideCommand = new(() => { if (SelectedModel is { } m && UiHelper.Open("ROM images|*.rom;*.bin|All files|*.*", "ROM for " + m.Model) is { } f) { var e = RomRepository.Inspect(f); if (e.Status == RomStatus.WrongSize || e.Size != HardwareProfile.Get(m.Id).RomKb * 1024) throw new Core.Formats.MediaFormatException($"{m.Model} needs a {HardwareProfile.Get(m.Id).RomKb} KB ROM image."); _s.RomOverrides[m.Id.ToString()] = f; _s.Save(); Rescan(); } }, () => SelectedModel != null); ClearOverrideCommand = new(() => { _s.RomOverrides.Remove(SelectedModel!.Id.ToString()); _s.Save(); Rescan(); }, () => SelectedModel != null && _s.RomOverrides.ContainsKey(SelectedModel.Id.ToString())); ChooseEmulatorCommand = new(() => { if (UiHelper.Open("Programs|*.exe|All files|*.*", "Choose an emulator") is { } f) Emulator = f; }); Fill(); }
    public RelayCommand RescanCommand { get; } public RelayCommand ChooseFolderCommand { get; } public RelayCommand OverrideCommand { get; } public RelayCommand ClearOverrideCommand { get; } public RelayCommand ChooseEmulatorCommand { get; } public ObservableCollection<ModelRom> Models { get; } = new(); public ObservableCollection<RomEntry> Files { get; } = new(); public ModelRom? SelectedModel { get => _sel; set => Set(ref _sel, value); } public RomRepository Repository => _r; public string Folder => _s.EffectiveRomDirectory;
    public string Emulator { get => _s.EmulatorPath; set { _s.EmulatorPath = value; _s.Save(); Raise(); } } public string EmulatorArguments { get => _s.EmulatorArguments; set { _s.EmulatorArguments = value; _s.Save(); Raise(); } }
    void Rescan() { _r = _s.OpenRepository(); Fill(); Raise(nameof(Folder)); } void Fill() { Models.Clear(); foreach (var p in HardwareProfile.All) { var e = _r.Find(p.Model); Models.Add(new(p.Model, p.DisplayName, e?.FileName ?? "", e?.Description ?? "Not found", e == null ? "Missing" : e.Status == RomStatus.Verified ? "SHA-256 verified" : "Not verified")); } Files.Clear(); foreach (var e in _r.Entries) Files.Add(e); }
    /// <summary>Shows the manager in its own window.</summary>
    public static void ShowDialog(Window owner, SuiteSettings s) { new Window { Title = "ROM Manager and settings", Owner = owner, Width = 860, Height = 680, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new RomManagerView { DataContext = new RomManagerViewModel(s) }, Background = System.Windows.Media.Brushes.White, FontSize = 13 }.ShowDialog(); }
}
/// <summary>Small single-value prompt.</summary>
public static class Prompt
{
    public static string? Ask(string title, string label, string value = "") { var t = new TextBox { Text = value, Margin = new Thickness(0, 6, 0, 12) }; var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80, Style = (Style)Application.Current.Resources["Primary"] }; var no = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 }; var w = new Window { Title = title, Owner = Application.Current.MainWindow, SizeToContent = SizeToContent.Height, Width = 420, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, FontSize = 13, Content = new StackPanel { Margin = new Thickness(16), Children = { new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, t, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, no } } } } }; ok.Click += (_, _) => w.DialogResult = true; w.Loaded += (_, _) => { t.Focus(); t.SelectAll(); }; return w.ShowDialog() == true ? t.Text : null; }
}

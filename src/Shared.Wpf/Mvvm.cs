using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXSpec.Core.Formats;
namespace ZXSpec.Wpf;

/// <summary>Base class for view models.</summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null) { if (EqualityComparer<T>.Default.Equals(field, value)) return false; field = value; Raise(name); return true; }
    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    protected void RaiseAll() => Raise("");
}
public sealed class RelayCommand : ICommand
{
    readonly Action<object?> _run; readonly Func<bool>? _can;
    public RelayCommand(Action run, Func<bool>? can = null) { _run = _ => run(); _can = can; }
    public RelayCommand(Action<object?> run, Func<bool>? can = null) { _run = run; _can = can; }
    public event EventHandler? CanExecuteChanged { add => CommandManager.RequerySuggested += value; remove => CommandManager.RequerySuggested -= value; }
    public bool CanExecute(object? p) => _can?.Invoke() ?? true;
    public void Execute(object? p) { try { _run(p); } catch (Exception e) when (UiHelper.IsUserError(e)) { UiHelper.Error(e.Message); } }
}

public static class UiHelper
{
    /// <summary>Problems caused by a file or a setting, which are shown as a message instead of crashing.</summary>
    public static bool IsUserError(Exception e) => e is MediaFormatException or IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or InvalidOperationException or System.ComponentModel.Win32Exception or OverflowException;
    /// <summary>Lets files be dropped anywhere on an element. The Preview events are needed because text boxes take the ordinary ones and refuse files.
    /// The files are opened after the drop has ended, so that a question or an error doesn't freeze the window they came from.</summary>
    public static void AcceptFiles(UIElement target, Action<string[]> open)
    {
        void Over(object s, DragEventArgs e) { if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return; e.Effects = DragDropEffects.Copy; e.Handled = true; }
        target.AllowDrop = true; target.PreviewDragEnter += Over; target.PreviewDragOver += Over;
        target.PreviewDrop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files) return; e.Effects = DragDropEffects.Copy; e.Handled = true; target.Dispatcher.BeginInvoke(new Action(() => { Window.GetWindow(target)?.Activate(); try { open(files); } catch (Exception x) when (IsUserError(x)) { Error(x.Message); } })); };
    }
    public static string AppName = "ZX Spectrum Suite";
    public static void Error(string m) => MessageBox.Show(Application.Current?.MainWindow!, m, AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
    public static bool Ask(string m) => MessageBox.Show(Application.Current?.MainWindow!, m, AppName, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    public static string? Open(string filter, string title = "Open") { var d = new Microsoft.Win32.OpenFileDialog { Filter = filter, Title = title }; return d.ShowDialog() == true ? d.FileName : null; }
    public static string[] OpenMany(string filter, string title = "Open") { var d = new Microsoft.Win32.OpenFileDialog { Filter = filter, Title = title, Multiselect = true }; return d.ShowDialog() == true ? d.FileNames : Array.Empty<string>(); }
    public static string? Save(string filter, string name = "", string title = "Save as") { var d = new Microsoft.Win32.SaveFileDialog { Filter = filter, FileName = name, Title = title, AddExtension = true }; return d.ShowDialog() == true ? d.FileName : null; }
    public static string? Folder(string title) => FolderPicker.Show(title);
    public static void Browse(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    public static BitmapSource ToSource(Core.Graphics.Bitmap b) { var bgr = new byte[b.Pixels.Length]; for (int i = 0; i < bgr.Length; i += 4) { bgr[i] = b.Pixels[i + 2]; bgr[i + 1] = b.Pixels[i + 1]; bgr[i + 2] = b.Pixels[i]; bgr[i + 3] = 255; } var s = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Bgr32, null, bgr, b.Width * 4); s.Freeze(); return s; }
    /// <summary>Loads any picture Windows can decode (PNG, JPG, BMP, GIF ...).</summary>
    public static Core.Graphics.Bitmap LoadPicture(string path)
    {
        using var f = File.OpenRead(path); BitmapFrame fr; try { fr = BitmapDecoder.Create(f, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0]; } catch (Exception e) when (e is NotSupportedException or FileFormatException) { throw new MediaFormatException("This picture format is not supported."); } var c = new FormatConvertedBitmap(fr, PixelFormats.Bgra32, null, 0); var px = new byte[c.PixelWidth * c.PixelHeight * 4]; c.CopyPixels(px, c.PixelWidth * 4, 0); var b = new Core.Graphics.Bitmap(c.PixelWidth, c.PixelHeight); for (int i = 0; i < px.Length; i += 4) { int a = px[i + 3]; b.Pixels[i] = (byte)(px[i + 2] * a / 255); b.Pixels[i + 1] = (byte)(px[i + 1] * a / 255); b.Pixels[i + 2] = (byte)(px[i] * a / 255); } return b;
    }
    public static SolidColorBrush Brush(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }
    public static void HookErrors(Application app) => app.DispatcherUnhandledException += (_, e) => { if (IsUserError(e.Exception)) { Error(e.Exception.Message); e.Handled = true; } else { try { Directory.CreateDirectory(Core.Roms.SuiteSettings.DefaultFolder); File.AppendAllText(Path.Combine(Core.Roms.SuiteSettings.DefaultFolder, "error.log"), $"{DateTime.Now:s} {AppName}\n{e.Exception}\n\n"); } catch (IOException) { } Error("Something went wrong: " + e.Exception.Message + "\n\nDetails are in error.log in the settings folder."); e.Handled = true; } };
}

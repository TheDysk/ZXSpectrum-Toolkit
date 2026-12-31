using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
namespace ZXSpec.Wpf;

/// <summary>The standard Windows "Select Folder" window. .NET Framework only offers the old tree view, so this asks Windows directly.</summary>
public static class FolderPicker
{
    public static string? Show(string title)
    {
        var d = (IFileOpenDialog)new FileOpenDialogClass();
        try { d.GetOptions(out uint o); d.SetOptions(o | 0x20 /* folders */ | 0x40 /* real folders only */); d.SetTitle(title); var w = Application.Current?.MainWindow; int hr = d.Show(w == null ? IntPtr.Zero : new WindowInteropHelper(w).Handle); if (hr == unchecked((int)0x800704C7)) return null; Marshal.ThrowExceptionForHR(hr); d.GetResult(out var item); item.GetDisplayName(0x80058000, out var p); try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); } }
        finally { Marshal.ReleaseComObject(d); }
    }
    [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")] class FileOpenDialogClass { }
    // Methods must stay in this order: it is the order Windows calls them by.
    [ComImport, Guid("D57C7288-D4AD-4768-BE02-9D969532D960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOpenDialog
    {
        [PreserveSig] int Show(IntPtr owner); void SetFileTypes(uint n, IntPtr types); void SetFileTypeIndex(uint i); void GetFileTypeIndex(out uint i); void Advise(IntPtr events, out uint cookie); void Unadvise(uint cookie); void SetOptions(uint o); void GetOptions(out uint o); void SetDefaultFolder(IShellItem i); void SetFolder(IShellItem i); void GetFolder(out IShellItem i); void GetCurrentSelection(out IShellItem i); void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string n); void GetFileName(out IntPtr n); void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t); void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string t); void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string t); void GetResult(out IShellItem i);
    }
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { void BindToHandler(IntPtr bc, ref Guid h, ref Guid r, out IntPtr v); void GetParent(out IShellItem i); void GetDisplayName(uint form, out IntPtr name); }
}

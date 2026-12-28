using System.Windows;
using ZXSpec.Wpf;
namespace ZXSpec.CWin;
public partial class App : Application { protected override void OnStartup(StartupEventArgs e) { UiHelper.AppName = "ZXSpec-C"; UiHelper.HookErrors(this); base.OnStartup(e); } }

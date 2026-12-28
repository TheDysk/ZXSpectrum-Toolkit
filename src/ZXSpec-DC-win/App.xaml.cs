using System.Windows;
using ZXSpec.Wpf;
namespace ZXSpec.DCWin;
public partial class App : Application { protected override void OnStartup(StartupEventArgs e) { UiHelper.AppName = "ZXSpec-DC"; UiHelper.HookErrors(this); base.OnStartup(e); } }

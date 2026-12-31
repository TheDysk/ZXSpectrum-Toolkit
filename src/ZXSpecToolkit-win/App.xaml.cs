using System.Windows;
using ZXSpec.Wpf;
namespace ZXSpec.Toolkit;
public partial class App : Application { protected override void OnStartup(StartupEventArgs e) { UiHelper.AppName = "ZXSpec Toolkit"; UiHelper.HookErrors(this); base.OnStartup(e); } }

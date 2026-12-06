using System.Security.Principal;
using System.Windows;

namespace RegService;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 双保险：清单已声明 requireAdministrator，若因策略未提权则明确提示。
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        if (!principal.IsInRole(WindowsBuiltInRole.Administrator))
        {
            MessageBox.Show(
                "本工具需要管理员权限才能注册、删除和管理 Windows 服务。\n\n" +
                "请右键以“以管理员身份运行”重新启动。",
                "权限不足",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
            return;
        }

        var window = new MainWindow();
        window.Show();
    }
}

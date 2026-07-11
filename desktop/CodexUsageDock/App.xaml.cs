using System.Windows;
using CodexUsageDock.Services;

namespace CodexUsageDock;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        GlassTheme.Initialize(Resources);
        LocalizationService.Initialize(Resources);
        var demoMode = e.Args.Any(arg => arg.Equals("--demo", StringComparison.OrdinalIgnoreCase));
        var window = new MainWindow(demoMode);
        MainWindow = window;
        window.Show();
    }
}

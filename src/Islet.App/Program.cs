using Islet.Platform.Startup;
using Velopack;

namespace Islet.App;

/// <summary>
/// The entry point. Velopack runs first: when the installer or updater starts Islet for a hook
/// (install, update, uninstall) it handles it and exits before any window or mutex exists.
/// </summary>
public static class Program
{
    [STAThread]
    public static void Main()
    {
        VelopackApp.Build()
            // PLT-12: uninstalling removes the Start with Windows entry too. The data folder stays
            // unless the owner wiped it (Settings > Diagnostics), so a reinstall keeps settings.
            .OnBeforeUninstallFastCallback(_ => new RunKeyStartupRegistration().Remove())
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}

using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Islet.App.Hosting;
using Islet.Core;
using Islet.Core.Diagnostics;
using Serilog;

namespace Islet.App.Diagnostics;

/// <summary>
/// PLT-09: Dispatcher, AppDomain and TaskScheduler handlers write a crash file with the last
/// 200 log lines, record the crash for the safe-mode rule and offer a restart.
/// </summary>
internal sealed class CrashHandler(IsletPaths paths, CrashPolicy policy, RecentLog recentLog, AppInfo info)
{
    private static int _handling;

    /// <summary>True once a crash is being handled; the app then ignores commands and menus.</summary>
    public static bool IsCrashing => Volatile.Read(ref _handling) == 1;

    /// <summary>Set when Islet is shutting down: a failure then is logged, and Islet exits without a prompt.</summary>
    public static bool IsQuitting { get; set; }

    public void Install(Application app)
    {
        app.DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        Handle(e.Exception, "Dispatcher");
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e) =>
        Handle(e.ExceptionObject as Exception ?? new InvalidOperationException(Convert.ToString(e.ExceptionObject, CultureInfo.InvariantCulture)), "AppDomain");

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        Handle(e.Exception, "TaskScheduler");
    }

    private void Handle(Exception exception, string source)
    {
        if (Interlocked.Exchange(ref _handling, 1) == 1)
        {
            return;
        }

        string? file = null;
        try
        {
            Log.Fatal(exception, "Unhandled exception from {Source}", source);
            var crash = new CrashInfo(source, exception, AppInfo.Version, AppInfo.OsDescription, info.Uptime, info.SafeMode, recentLog.Lines);
            file = CrashReport.Write(paths, crash, TimeProvider.System);
            policy.RecordCrash(info.Uptime);
            Log.Information("Crash report written to {File}", file);
        }
        catch (Exception writeError) when (writeError is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Crash report could not be written: {writeError}");
        }
        finally
        {
            Log.CloseAndFlush();
        }

        if (IsQuitting)
        {
            Environment.Exit(0);
        }

        var where = file is null ? "A crash report couldn't be saved." : $"A crash report is saved in:\n{file}";
        var answer = MessageBox.Show(
            $"{Branding.AppName} hit an error and has to close.\n\n{where}\n\nRestart {Branding.AppName} now?",
            Branding.AppName,
            MessageBoxButton.YesNo,
            MessageBoxImage.Error,
            MessageBoxResult.Yes,
            MessageBoxOptions.DefaultDesktopOnly);

        if (answer == MessageBoxResult.Yes && Environment.ProcessPath is { } exe)
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false };
            start.ArgumentList.Add(StartupOptions.WaitForPidSwitch);
            start.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            Process.Start(start)?.Dispose();
        }

        Environment.Exit(1);
    }
}

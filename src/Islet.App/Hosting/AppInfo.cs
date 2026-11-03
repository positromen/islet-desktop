using System.Reflection;
using System.Runtime.InteropServices;
using Islet.Core;

namespace Islet.App.Hosting;

/// <summary>Facts about this run, fixed at startup.</summary>
public sealed record AppInfo(StartupOptions Options, bool SafeMode, string SafeModeReason, DateTimeOffset StartedAt)
{
    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.0.0";

    public static string RuntimeVersion => RuntimeInformation.FrameworkDescription;

    public static string OsDescription => $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})";

#if DEBUG
    public const bool IsDebugBuild = true;
#else
    public const bool IsDebugBuild = false;
#endif

    public TimeSpan Uptime => DateTimeOffset.UtcNow - StartedAt;
}

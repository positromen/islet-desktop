using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Islet.SensorHelper;

internal static partial class Native
{
    /// <summary>The process that created the pipe's server end.</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out int processId);
}

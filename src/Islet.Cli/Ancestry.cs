using System.Runtime.InteropServices;
using Islet.Core.Ipc;

namespace Islet.Cli;

/// <summary>
/// AGT-15: this process's parent chain (Claude Code → shell → terminal or VS Code), with start
/// times so Islet can reject a PID that was reused by another process.
/// </summary>
internal static partial class Ancestry
{
    private const int MaxDepth = 12;
    private const uint Th32csSnapProcess = 0x2;

    public static IReadOnlyList<AncestorProcess> Current()
    {
        var parents = Snapshot();
        var chain = new List<AncestorProcess>();
        var pid = Environment.ProcessId;
        for (var i = 0; i < MaxDepth && parents.TryGetValue(pid, out var entry); i++)
        {
            var parent = entry.Parent;
            if (parent == 0 || !parents.TryGetValue(parent, out var p))
            {
                break;
            }

            chain.Add(new AncestorProcess(parent, StartTicks(parent), p.Name));
            pid = parent;
        }

        return chain;
    }

    private static Dictionary<int, (int Parent, string Name)> Snapshot()
    {
        var map = new Dictionary<int, (int, string)>();
        var snapshot = CreateToolhelp32Snapshot(Th32csSnapProcess, 0);
        if (snapshot == -1)
        {
            return map;
        }

        try
        {
            var entry = new ProcessEntry32 { Size = (uint)Marshal.SizeOf<ProcessEntry32>() };
            if (Process32FirstW(snapshot, ref entry))
            {
                do
                {
                    map[(int)entry.ProcessId] = ((int)entry.ParentProcessId, entry.ExeFile);
                }
                while (Process32NextW(snapshot, ref entry));
            }
        }
        finally
        {
            CloseHandle(snapshot);
        }

        return map;
    }

    private static long StartTicks(int pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            return process.StartTime.ToUniversalTime().Ticks;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return 0;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry32
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public nint DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriorityClassBase;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(nint snapshot, ref ProcessEntry32 entry);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(nint snapshot, ref ProcessEntry32 entry);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);
}

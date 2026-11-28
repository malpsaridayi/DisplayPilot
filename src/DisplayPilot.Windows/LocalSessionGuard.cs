using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DisplayPilot.Windows;

public static class LocalSessionGuard
{
    public static void Check()
    {
        if (!Environment.UserInteractive || GetSystemMetrics(0x1000) != 0)
            throw new InvalidOperationException("Display switching requires a local interactive Windows session.");
        if (!ProcessIdToSessionId((uint)Environment.ProcessId, out uint processSession))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        uint consoleSession = WTSGetActiveConsoleSessionId();
        if (consoleSession == uint.MaxValue || processSession != consoleSession)
            throw new InvalidOperationException("Process is not in the active console session.");
    }

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);
    [DllImport("kernel32.dll")] private static extern uint WTSGetActiveConsoleSessionId();
}

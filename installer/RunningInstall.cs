using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

internal static class RunningInstall
{
    internal static void Close(string executable, Action<int, string> progress)
    {
        if (!File.Exists(executable)) return;
        int sessionId;
        using (var current = Process.GetCurrentProcess()) sessionId = current.SessionId;
        var matching = new List<Process>();
        var candidates = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable));
        try
        {
            foreach (var process in candidates)
            {
                try
                {
                    if (process.SessionId == sessionId && String.Equals(process.MainModule.FileName, executable,
                        StringComparison.OrdinalIgnoreCase))
                        matching.Add(process);
                }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
            if (matching.Count == 0) return;

            progress(2, "Closing the running NullGlyph app");
            var applications = new List<RestartProcess>();
            foreach (var process in matching)
            {
                try
                {
                    applications.Add(new RestartProcess(process.Id, process.StartTime.ToFileTimeUtc()));
                }
                catch (InvalidOperationException) { }
                catch (Win32Exception)
                {
                    if (!process.HasExited)
                        throw new InvalidOperationException("Setup couldn't identify the running NullGlyph process. Exit it from the tray, then select Retry.");
                }
            }
            if (applications.Count == 0) return;

            uint session;
            int result = RmStartSession(out session, 0, new StringBuilder(33));
            if (result == 0)
            {
                try
                {
                    result = RmRegisterResources(session, 0, IntPtr.Zero, (uint)applications.Count,
                        applications.ToArray(), 0, IntPtr.Zero);
                    // Pass zero flags so the app can close gracefully and save its state.
                    if (result == 0) result = RmShutdown(session, 0, IntPtr.Zero);
                }
                finally { RmEndSession(session); }
            }

            int wait = result == 0 ? 5000 : 500;
            if (matching.Any(process => !process.WaitForExit(wait)))
                throw new InvalidOperationException("Windows couldn't close NullGlyph automatically. Exit it from the tray, then select Retry." +
                    (result == 0 ? "" : " Windows error " + result + "."));
        }
        finally
        {
            foreach (var process in candidates) process.Dispose();
        }
    }

    // The start time distinguishes the registered process from any later reuse of its ID.
    [StructLayout(LayoutKind.Sequential)]
    private struct RestartProcess
    {
        private readonly int id;
        private readonly uint timeLow;
        private readonly uint timeHigh;

        internal RestartProcess(int id, long startTime)
        {
            this.id = id;
            timeLow = (uint)startTime;
            timeHigh = (uint)(startTime >> 32);
        }
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint session, uint flags, StringBuilder key);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmRegisterResources(uint session, uint fileCount, IntPtr files,
        uint appCount, [In] RestartProcess[] apps, uint serviceCount, IntPtr services);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmShutdown(uint session, uint flags, IntPtr callback);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint session);
}

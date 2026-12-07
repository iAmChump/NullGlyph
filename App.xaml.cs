using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace NullGlyph;

public partial class App : Application
{
    private Mutex? instance;
    private EventWaitHandle? activate;
    private RegisteredWaitHandle? listener;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // The Windows notification area and profile are both scoped to the current user session.
        string name = @"Local\NullGlyph-" + System.Environment.UserName;
        activate = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-activate");
        instance = new Mutex(false, name, out bool first);
        if (!first)
        {
            // A fresh launch from the taskbar can hand foreground activation to the existing window.
            nint existing = FindWindow(null, "NullGlyph");
            if (existing != 0)
            {
                GetWindowThreadProcessId(existing, out uint processId);
                if (processId != 0) AllowSetForegroundWindow(processId);
            }
            activate.Set();
            Shutdown();
            return;
        }

        var window = new MainWindow();
        MainWindow = window;
        listener = ThreadPool.RegisterWaitForSingleObject(activate, (_, _) =>
        {
            if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
                Dispatcher.BeginInvoke(window.RestoreFromTray);
        }, null, Timeout.Infinite, false);
        window.Show();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string? className, string windowName);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);

    protected override void OnExit(ExitEventArgs e)
    {
        listener?.Unregister(null);
        activate?.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}

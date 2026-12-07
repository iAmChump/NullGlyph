using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Threading;

namespace NullGlyph;

internal sealed class OneShotPaste : IDisposable
{
    private const int LowLevelMouse = 14;
    private const int LeftButtonUp = 0x0202;
    private const uint RootWindow = 2;
    private const int KeyControl = 0x11;
    private const int KeyV = 0x56;
    private const uint Keyboard = 1;
    private const uint KeyUp = 2;

    private readonly Dispatcher dispatcher;
    private readonly Action<string> report;
    private readonly DispatcherTimer expiration;
    private readonly MouseCallback callback;
    private nint hook;
    private nint sourceWindow;
    private nint targetWindow;
    private uint clipboardVersion;
    private int clickVersion;
    private long deadline;
    private Task<bool>? pendingCheck;

    public OneShotPaste(Dispatcher owner, Action<string> status)
    {
        dispatcher = owner;
        report = status;
        callback = OnMouse;
        expiration = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background,
            (_, _) => CheckExpiration(), owner);
        expiration.Stop();
    }

    public bool Arm(nint owner)
    {
        Cancel();
        if (owner == 0) return false;

        sourceWindow = owner;
        clipboardVersion = GetClipboardSequenceNumber();
        if (clipboardVersion == 0) return false;
        hook = SetWindowsHookEx(LowLevelMouse, callback, GetModuleHandle(null), 0);
        if (hook == 0) return false;

        deadline = Environment.TickCount64 + 20_000;
        expiration.Start();
        return true;
    }

    public void Cancel()
    {
        clickVersion++;
        expiration.Stop();
        targetWindow = 0;
        deadline = 0;
        if (hook == 0) return;
        var registered = hook;
        hook = 0;
        UnhookWindowsHookEx(registered);
    }

    private void CheckExpiration()
    {
        if (hook != 0 && !IsArmed())
        {
            Cancel();
            report("Auto-paste ended. Use Ctrl+V to paste manually.");
        }
    }

    private bool IsArmed() =>
        hook != 0 && Environment.TickCount64 < deadline && GetClipboardSequenceNumber() == clipboardVersion;

    private nint OnMouse(int code, nint message, nint data)
    {
        if (code >= 0 && message == LeftButtonUp && hook != 0)
        {
            var point = Marshal.PtrToStructure<ScreenPoint>(data);
            // The hook returns immediately. All interaction and UI Automation happens after delivery.
            dispatcher.BeginInvoke(DispatcherPriority.Input, () => RecordClick(point));
        }
        return CallNextHookEx(0, code, message, data);
    }

    private void RecordClick(ScreenPoint point)
    {
        if (!IsArmed())
        {
            CheckExpiration();
            return;
        }
        var window = GetAncestor(WindowFromPoint(point), RootWindow);
        if (window == 0 || window == sourceWindow) return;
        int version = ++clickVersion;

        if (targetWindow != window)
        {
            targetWindow = window;
            return;
        }

        _ = PasteIfEditableAsync(window, point, version);
    }

    private async Task PasteIfEditableAsync(nint window, ScreenPoint point, int version)
    {
        // Let the click set the caret before inspecting the focused control.
        await Task.Delay(75);
        if (!IsCurrent(window, version) || pendingCheck is { IsCompleted: false }) return;

        var check = Task.Run(() => IsEditableAt(point));
        pendingCheck = check;
        bool editable;
        try
        {
            editable = await check.WaitAsync(TimeSpan.FromMilliseconds(450));
        }
        catch (TimeoutException)
        {
            return;
        }
        finally
        {
            if (check.IsCompleted) pendingCheck = null;
        }
        if (!editable || !IsCurrent(window, version) || ModifierIsHeld()) return;

        var expectedClipboard = clipboardVersion;
        Cancel();
        if (GetForegroundWindow() != window || GetClipboardSequenceNumber() != expectedClipboard) return;

        NativeInput[] keys = [Key(KeyControl, false), Key(KeyV, false), Key(KeyV, true), Key(KeyControl, true)];
        var sent = SendInput((uint)keys.Length, keys, Marshal.SizeOf<NativeInput>());
        if (sent > 0 && sent < (uint)keys.Length)
        {
            NativeInput[] release = [Key(KeyV, true), Key(KeyControl, true)];
            SendInput((uint)release.Length, release, Marshal.SizeOf<NativeInput>());
        }
        report(sent == (uint)keys.Length ? "Paste shortcut sent." : "Auto-paste was unavailable. Use Ctrl+V.");
    }

    private bool IsCurrent(nint window, int version) =>
        version == clickVersion && IsArmed() && GetForegroundWindow() == window;

    private static bool IsEditableAt(ScreenPoint point)
    {
        try
        {
            var element = AutomationElement.FocusedElement;
            if (element is null) return false;
            var control = element.Current;
            if (!control.IsEnabled || control.IsPassword || !control.HasKeyboardFocus ||
                !control.BoundingRectangle.Contains(point.X, point.Y)) return false;
            if (control.ControlType != ControlType.Edit && control.ControlType != ControlType.Document) return false;

            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var value))
                return !((ValuePattern)value).Current.IsReadOnly;

            if (element.TryGetCurrentPattern(TextPattern.Pattern, out var text))
                return ((TextPattern)text).DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is false;

            return false;
        }
        catch (Exception error) when (error is ElementNotAvailableException or InvalidOperationException or COMException)
        {
            return false;
        }
    }

    private static bool ModifierIsHeld() =>
        Down(0x10) || Down(KeyControl) || Down(0x12) || Down(0x5B) || Down(0x5C);

    private static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    private static NativeInput Key(int key, bool released) =>
        new() { Type = Keyboard, Value = new InputValue { Key = new KeyInput { VirtualKey = (ushort)key, Flags = released ? KeyUp : 0 } } };

    public void Dispose() => Cancel();

    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenPoint { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyInput { public ushort VirtualKey, Scan; public uint Flags, Time; public nuint Extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public nuint Extra; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputValue
    {
        [FieldOffset(0)] public KeyInput Key;
        [FieldOffset(0)] public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInput { public uint Type; public InputValue Value; }

    private delegate nint MouseCallback(int code, nint message, nint data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint SetWindowsHookEx(int type, MouseCallback callback, nint module, uint thread);

    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(ScreenPoint point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, NativeInput[] inputs, int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);
}

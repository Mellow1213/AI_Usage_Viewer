using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace UsageWidget;

public partial class MainWindow
{
    private const uint RawInputData = 0x10000003; // RID_INPUT
    private const uint InputSink = 0x00000100;
    private const uint RemoveInput = 0x00000001;
    private const ushort MouseActionFlags = 0x0D55; // Button presses and vertical/horizontal wheel
    private static readonly uint MouseInputSize = (uint)Marshal.SizeOf<RawMouseInput>();
    private static readonly uint InputHeaderSize = (uint)Marshal.SizeOf<RawInputHeader>();

    private bool _watchingTrayInput;
    private bool _trayMouseRegistered;
    private int _trayInputRevision;
    private IntPtr _lastNonTrayForeground;

    private bool CanWatchTrayInput => _trayMode && _ready && !_closed && !_stowedInTray && IsVisible;

    private bool UpdateTrayDismissal(IntPtr foreground)
    {
        // Focus on the taskbar is transient. Keep the app that was active underneath it.
        var previous = _lastNonTrayForeground;
        if (foreground != IntPtr.Zero && foreground != previous && !IsTrayShellWindow(foreground))
            _lastNonTrayForeground = foreground;

        if (!CanWatchTrayInput)
        {
            StopWatchingTrayInput();
            return false;
        }
        var handle = new WindowInteropHelper(this).Handle;
        if (!_watchingTrayInput)
        {
            _watchingTrayInput = true;
            if (!_testMode)
            {
                _trayMouseRegistered = ChangeMouseRegistration(handle, InputSink);
                if (!_trayMouseRegistered) WidgetStorage.Log($"Tray mouse registration failed (Win32 {Marshal.GetLastWin32Error()})");
            }
            return false;
        }

        if (_lastNonTrayForeground == previous || !IsWindowEnabled(handle)
            || IsPresenceOrTrayWindow(_lastNonTrayForeground)) return false;

        StowInTray();
        return true;
    }

    private void ReadTrayMouseInput(IntPtr handle, IntPtr message)
    {
        if (!_trayMouseRegistered || !CanWatchTrayInput || !IsWindowEnabled(handle)) return;
        var size = MouseInputSize;
        if (GetRawInputData(message, RawInputData, out var input, ref size, InputHeaderSize) != MouseInputSize
            || input.Header.Type != 0 || (input.Mouse.ButtonFlags & MouseActionFlags) == 0
            || !GetCursorPos(out var point)) return;

        var target = WindowFromPoint(point);
        var root = GetAncestor(target, 2); // GA_ROOT
        var rootOwner = GetAncestor(target, 3); // GA_ROOTOWNER
        if (IsPresenceOrTrayWindow(root) || IsPresenceOrTrayWindow(rootOwner)) return;

        // Let Windows deliver the original input normally, then fold only this opening of the widget.
        var revision = _trayInputRevision;
        Dispatcher.BeginInvoke(() =>
        {
            if (revision == _trayInputRevision && CanWatchTrayInput && IsWindowEnabled(handle)) StowInTray();
        }, DispatcherPriority.Input);
    }

    private void StopWatchingTrayInput()
    {
        if (!_watchingTrayInput) return;
        _watchingTrayInput = false;
        _trayInputRevision++;
        if (_trayMouseRegistered)
        {
            ChangeMouseRegistration(IntPtr.Zero, RemoveInput);
            _trayMouseRegistered = false;
        }
    }

    private static bool ChangeMouseRegistration(IntPtr handle, uint flags)
    {
        var mouse = new RawInputDevice { UsagePage = 1, Usage = 2, Flags = flags, Target = handle };
        return RegisterRawInputDevices(ref mouse, 1, (uint)Marshal.SizeOf<RawInputDevice>());
    }

    private void OpenWindowsTraySettings()
    {
        if (_testMode) return;
        try { Process.Start(new ProcessStartInfo("ms-settings:taskbar") { UseShellExecute = true }); }
        catch (Win32Exception ex) { WidgetStorage.Log("Windows taskbar settings could not be opened", ex); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage, Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader
    {
        public uint Type, Size;
        public IntPtr Device, Parameter;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct RawMouse
    {
        [FieldOffset(4)] public ushort ButtonFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawMouseInput
    {
        public RawInputHeader Header;
        public RawMouse Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorPoint { public int X, Y; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(ref RawInputDevice devices, uint count, uint size);

    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(IntPtr input, uint command, out RawMouseInput data, ref uint size, uint headerSize);

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out CursorPoint point);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(CursorPoint point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
}

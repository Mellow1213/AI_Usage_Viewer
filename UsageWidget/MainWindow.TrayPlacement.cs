using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;

namespace UsageWidget;

public partial class MainWindow
{
    private const int TrayGap = 8;
    private bool _trayMode;
    private (int Left, int Top)? _floatingPosition;
    private TrayPlacement? _trayPlacement;

    private void ToggleTrayMode()
    {
        if (_stowedInTray) RestoreFromTray();
        FinishTrayFold(hide: false);
        if (IsResizing)
        {
            StopResize();
            ApplyResize(1);
            CompleteViewTransition();
        }
        var handle = new WindowInteropHelper(this).Handle;
        if (!_trayMode && GetWindowRect(handle, out var current))
            _floatingPosition = (current.Left, current.Top);
        _trayMode = !_trayMode;
        ShowInTaskbar = !_trayMode;
        ApplyPresencePolicy();

        if (_trayMode) RefreshTrayPlacement();
        else
        {
            _trayPlacement = null;
            if (_floatingPosition is { } floating)
                MoveToFloatingPosition(floating.Left, floating.Top, ActualWidth, ActualHeight);
            _floatingPosition = null;
        }
        UpdatePresence();
        SavePosition();
        Publish();
    }

    private void RefreshTrayPlacement()
    {
        if (!_trayMode || _closed) return;
        var handle = new WindowInteropHelper(this).Handle;
        var appBar = new AppBarData { Size = Marshal.SizeOf<AppBarData>() };
        var hasTaskbar = SHAppBarMessage(5, ref appBar) != UIntPtr.Zero; // ABM_GETTASKBARPOS
        var monitor = hasTaskbar ? MonitorFromRect(ref appBar.Bounds, 2) : MonitorFromWindow(handle, 1);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info)) return;
        static Rectangle ToRectangle(NativeRect rect) => Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        _trayPlacement = TrayPlacement.FromTaskbar(ToRectangle(info.Monitor), ToRectangle(info.Work),
            hasTaskbar ? ToRectangle(appBar.Bounds) : Rectangle.Empty);
        if (!IsResizing && _trayFoldBounds is null) MoveAgainstTray();
        Publish();
    }

    private void MoveAgainstTray()
    {
        if (!_trayMode || _trayPlacement is not { } placement) return;
        var handle = new WindowInteropHelper(this).Handle;
        if (!GetWindowRect(handle, out var bounds)) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        var point = placement.Position(bounds.Right - bounds.Left, bounds.Bottom - bounds.Top,
            (int)Math.Round(TrayGap * dpi.DpiScaleX), (int)Math.Round(TrayGap * dpi.DpiScaleY));
        if (point.X != bounds.Left || point.Y != bounds.Top)
            SetWindowPos(handle, IntPtr.Zero, point.X, point.Y, 0, 0, 0x15);
    }

    private void MoveToFloatingPosition(int left, int top, double width, double height)
    {
        var requested = new NativeRect { Left = left, Top = top, Right = left + 304, Bottom = top + 600 };
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromRect(ref requested, 2), ref info)) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        var x = Math.Clamp(left, info.Work.Left, Math.Max(info.Work.Left, info.Work.Right - (int)(width * dpi.DpiScaleX)));
        var y = Math.Clamp(top, info.Work.Top, Math.Max(info.Work.Top, info.Work.Bottom - (int)(height * dpi.DpiScaleY)));
        SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, x, y, 0, 0, 0x15);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public int Size;
        public IntPtr Window;
        public uint CallbackMessage, Edge;
        public NativeRect Bounds;
        public IntPtr Parameter;
    }

    [DllImport("shell32.dll")] private static extern UIntPtr SHAppBarMessage(uint message, ref AppBarData data);
}

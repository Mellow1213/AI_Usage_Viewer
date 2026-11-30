using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using PixelPoint = System.Drawing.Point;

namespace UsageWidget;

public partial class MainWindow
{
    private Rectangle? _trayFoldBounds;
    private Rectangle _trayFoldCard;
    private Rectangle _lastTrayFoldFrame;
    private WidgetAnchorCorner _trayFoldCorner;
    private double _trayFoldFrom, _trayFoldTo, _trayFoldProgress;
    private long _trayFoldStarted;
    private int _trayFoldRevision;
    private PixelPoint? _trayIconPoint;
    private BitmapSource? _trayGenieSnapshot;
    private TrayGenieWindow? _trayGenieOverlay;

    private bool TryStartTrayFold(bool hide)
    {
        if (!_trayMode || !_ready || (hide && !IsVisible && _trayGenieOverlay is null) || !_animateTransitions || _reducedMotion
            || !SystemParameters.ClientAreaAnimation || _transitionPhase != "settled") return false;

        var target = hide ? 1d : 0d;
        var from = _trayFoldBounds is null ? 1 - target : _trayFoldProgress;
        if (from == target) return false;
        _trayFoldProgress = _trayFoldFrom = from;
        _trayFoldTo = target;
        if (_trayFoldBounds is not null)
        {
            _trayFoldStarted = Stopwatch.GetTimestamp();
            return true;
        }

        var handle = new WindowInteropHelper(this).Handle;
        if (!GetWindowRect(handle, out var bounds) || bounds.Right <= bounds.Left || bounds.Bottom <= bounds.Top) return false;
        StopResize();
        _trayFoldCard = Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        _lastTrayFoldFrame = new Rectangle(0, 0, _trayFoldCard.Width, _trayFoldCard.Height);
        _trayFoldBounds = _lastTrayFoldFrame;
        _trayFoldCorner = _trayPlacement?.Corner ?? WidgetAnchorCorner.BottomRight;
        var revision = ++_trayFoldRevision;
        if (hide)
        {
            _trayGenieSnapshot = null;
            if (WebView is { } web)
            {
                _ = StartTrayFoldWithSnapshotAsync(web, revision);
                return true;
            }
        }
        // Start a hidden window at its closed shape even when snapshot capture was unavailable.
        else if (!TryShowTrayGenie() && !ApplyTrayFoldFrame(TrayPlacement.FoldRegion(_lastTrayFoldFrame, _trayFoldCorner, from)))
        {
            FinishTrayFold(hide: false);
            return false;
        }
        StartTrayFoldRendering();
        return true;
    }

    private void StartTrayFoldRendering()
    {
        _trayFoldStarted = Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += AnimateTrayFold;
    }

    private async Task StartTrayFoldWithSnapshotAsync(CoreWebView2 web, int revision)
    {
        var capture = CaptureTraySnapshotAsync(web);
        var completed = await Task.WhenAny(capture, Task.Delay(120));
        if (_closed || revision != _trayFoldRevision) return;
        if (completed == capture)
        {
            _trayGenieSnapshot = await capture;
            if (!TryShowTrayGenie()) _trayGenieSnapshot = null;
        }
        StartTrayFoldRendering();
    }

    private static async Task<BitmapSource?> CaptureTraySnapshotAsync(CoreWebView2 web)
    {
        try
        {
            using var stream = new MemoryStream();
            await web.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
            if (stream.Length == 0) return null;
            stream.Position = 0;
            var bitmap = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var bounds = new Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight);
            var radius = bitmap.PixelWidth * .065;
            var visual = new DrawingVisual();
            using (var drawing = visual.RenderOpen())
            {
                drawing.PushClip(new RectangleGeometry(bounds, radius, radius));
                drawing.DrawImage(bitmap, bounds);
                drawing.Pop();
            }
            var rounded = new RenderTargetBitmap(bitmap.PixelWidth, bitmap.PixelHeight, 96, 96, PixelFormats.Pbgra32);
            rounded.Render(visual);
            rounded.Freeze();
            return rounded;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or NotSupportedException or IOException or FormatException)
        {
            WidgetStorage.Log("Tray animation snapshot unavailable", ex);
            return null;
        }
    }

    private bool TryShowTrayGenie()
    {
        if (_trayGenieSnapshot is not { } snapshot) return false;
        var dpi = VisualTreeHelper.GetDpi(this);
        var bottom = _trayFoldCorner is WidgetAnchorCorner.BottomLeft or WidgetAnchorCorner.BottomRight;
        var edge = bottom ? _trayFoldCard.Bottom : _trayFoldCard.Top;
        var reach = Math.Max(1, (int)Math.Round(64 * dpi.DpiScaleY));
        var target = new PixelPoint(_trayFoldCard.Left + _trayFoldCard.Width / 2,
            edge + (bottom ? 1 : -1) * Math.Max(1, (int)Math.Round(24 * dpi.DpiScaleY)));
        if (_trayIconPoint is { } point)
        {
            var distance = bottom ? point.Y - edge : edge - point.Y;
            if (distance > 0 && distance <= reach && point.X >= _trayFoldCard.Left - reach && point.X <= _trayFoldCard.Right + reach)
                target = point;
        }

        TrayGenieWindow? overlay = null;
        try
        {
            overlay = new(snapshot, _trayFoldCard, target, dpi, _trayFoldProgress);
            _trayGenieOverlay = overlay;
            overlay.Show();
            if (IsVisible) Hide();
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _trayGenieOverlay = null;
            overlay?.Close();
            WidgetStorage.Log("Tray animation overlay unavailable", ex);
            return false;
        }
    }

    private bool RenderTrayFoldFrame(Rectangle bounds)
    {
        if (_trayGenieOverlay is not { } overlay)
            return ApplyTrayFoldFrame(TrayPlacement.FoldRegion(bounds, _trayFoldCorner, _trayFoldProgress));
        overlay.DrawFrame(_trayFoldProgress);
        return true;
    }

    private void AnimateTrayFold(object? sender, EventArgs e)
    {
        if (_applyingResize || _trayFoldBounds is not { } bounds) return;
        _applyingResize = true;
        try
        {
            _trayFoldProgress = TrayPlacement.FoldProgress(_trayFoldFrom, _trayFoldTo,
                Stopwatch.GetElapsedTime(_trayFoldStarted).TotalMilliseconds);
            if (_trayFoldProgress != _trayFoldTo && _animateTransitions && SystemParameters.ClientAreaAnimation
                && RenderTrayFoldFrame(bounds)) return;

            var hide = _trayFoldTo == 1;
            FinishTrayFold(hide);
            if (!hide)
            {
                MoveAgainstTray();
                ResizeTo(304, TargetHeight());
                UpdateTrayDismissal(_foregroundWindow());
                TryShowLogoLocator();
            }
        }
        finally { _applyingResize = false; }
    }

    private bool ApplyTrayFoldFrame(Rectangle frame)
    {
        if (frame == _lastTrayFoldFrame) return true;
        var region = CreateRectRgn(frame.Left, frame.Top, frame.Right, frame.Bottom);
        if (region == IntPtr.Zero) return false;

        // Windows owns the new region on success. The HWND and WebView keep their original size.
        if (SetWindowRgn(new WindowInteropHelper(this).Handle, region, IsVisible) == 0)
        {
            DeleteObject(region);
            return false;
        }
        _lastTrayFoldFrame = frame;
        return true;
    }

    private void FinishTrayFold(bool hide)
    {
        if (_trayFoldBounds is not { } bounds) return;
        _trayFoldBounds = null;
        _trayFoldRevision++;
        CompositionTarget.Rendering -= AnimateTrayFold;
        var overlay = _trayGenieOverlay;
        _trayGenieOverlay = null;
        if (!_closed)
        {
            if (hide) SetPresenceHidden(true);
            if (_lastTrayFoldFrame != bounds)
                SetWindowRgn(new WindowInteropHelper(this).Handle, IntPtr.Zero, IsVisible);
            if (!hide && overlay is not null)
            {
                SetPresenceHidden(false);
                if (!IsVisible) Show();
            }
        }
        if (!hide || _closed) _trayGenieSnapshot = null;
        overlay?.Close();
    }

    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);
}

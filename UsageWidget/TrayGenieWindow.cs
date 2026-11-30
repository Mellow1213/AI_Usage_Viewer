using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PixelPoint = System.Drawing.Point;
using PixelRect = System.Drawing.Rectangle;

namespace UsageWidget;

internal sealed class TrayGenieWindow : Window
{
    private readonly WarpVisual _visual;

    internal TrayGenieWindow(BitmapSource snapshot, PixelRect card, PixelPoint target, DpiScale dpi, double progress)
    {
        var viewport = PixelRect.Union(card, new(target, new System.Drawing.Size(1, 1)));
        Title = "AI Usage · 트레이 전환";
        Width = viewport.Width / dpi.DpiScaleX;
        Height = viewport.Height / dpi.DpiScaleY;
        WindowStartupLocation = WindowStartupLocation.Manual;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        Content = _visual = new(snapshot, card, target, viewport, progress);
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            var style = GetWindowLongPtr(handle, -20).ToInt64();
            SetWindowLongPtr(handle, -20, new(style | 0x080000A0)); // NOACTIVATE | TOOLWINDOW | TRANSPARENT
            SetWindowPos(handle, IntPtr.Zero, viewport.X, viewport.Y, viewport.Width, viewport.Height, 0x14);
        };
    }

    internal void DrawFrame(double progress) => _visual.DrawFrame(progress);

    private sealed class WarpVisual : FrameworkElement
    {
        private const int SliceCount = 80;
        private readonly BitmapSource _snapshot;
        private readonly (CroppedBitmap Image, double End)[] _slices;
        private readonly PixelRect _card, _viewport;
        private readonly PixelPoint _target;
        private double _progress;

        internal WarpVisual(BitmapSource snapshot, PixelRect card, PixelPoint target, PixelRect viewport, double progress)
        {
            _snapshot = snapshot;
            _card = card;
            _target = target;
            _viewport = viewport;
            _progress = progress;
            var count = Math.Min(SliceCount, snapshot.PixelHeight);
            _slices = new (CroppedBitmap, double)[count];
            for (var i = 0; i < count; i++)
            {
                var top = i * snapshot.PixelHeight / count;
                var bottom = (i + 1) * snapshot.PixelHeight / count;
                var crop = new CroppedBitmap(snapshot, new Int32Rect(0, top, snapshot.PixelWidth, bottom - top));
                crop.Freeze();
                _slices[i] = (crop, bottom / (double)snapshot.PixelHeight);
            }
        }

        internal void DrawFrame(double progress)
        {
            _progress = progress;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            if (_progress >= 1 || ActualWidth <= 0 || ActualHeight <= 0) return;
            var sx = ActualWidth / _viewport.Width;
            var sy = ActualHeight / _viewport.Height;
            if (_progress == 0)
            {
                drawing.DrawImage(_snapshot, new Rect((_card.Left - _viewport.Left) * sx,
                    (_card.Top - _viewport.Top) * sy, _card.Width * sx, _card.Height * sy));
                return;
            }
            drawing.PushOpacity(TrayPlacement.GenieOpacity(_progress));
            var last = TrayPlacement.GenieRow(_card, _target, 0, _progress);
            foreach (var slice in _slices)
            {
                var next = TrayPlacement.GenieRow(_card, _target, slice.End, _progress);
                var width = (last.Width + next.Width) / 2;
                var center = (last.Center + next.Center) / 2;
                var height = (next.Y - last.Y) * sy;
                if (height > 0)
                    drawing.DrawImage(slice.Image, new Rect((center - width / 2 - _viewport.Left) * sx,
                        (last.Y - _viewport.Top) * sy, width * sx, height + .25));
                last = next;
            }
            drawing.Pop();
        }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}

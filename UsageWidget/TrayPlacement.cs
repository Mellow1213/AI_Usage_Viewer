using System.Drawing;

namespace UsageWidget;

internal readonly record struct TrayPlacement(Rectangle Area, WidgetAnchorCorner Corner)
{
    internal static TrayPlacement FromTaskbar(Rectangle monitor, Rectangle work, Rectangle taskbar)
    {
        if (taskbar.Width <= 0 || taskbar.Height <= 0) return new(work, WidgetAnchorCorner.BottomRight);
        if (taskbar.Width >= taskbar.Height)
        {
            return taskbar.Top + taskbar.Bottom >= monitor.Top + monitor.Bottom
                ? new(Rectangle.FromLTRB(work.Left, work.Top, work.Right, Math.Clamp(taskbar.Top, work.Top, work.Bottom)), WidgetAnchorCorner.BottomRight)
                : new(Rectangle.FromLTRB(work.Left, Math.Clamp(taskbar.Bottom, work.Top, work.Bottom), work.Right, work.Bottom), WidgetAnchorCorner.TopRight);
        }
        return taskbar.Left + taskbar.Right >= monitor.Left + monitor.Right
            ? new(Rectangle.FromLTRB(work.Left, work.Top, Math.Clamp(taskbar.Left, work.Left, work.Right), work.Bottom), WidgetAnchorCorner.BottomRight)
            : new(Rectangle.FromLTRB(Math.Clamp(taskbar.Right, work.Left, work.Right), work.Top, work.Right, work.Bottom), WidgetAnchorCorner.BottomLeft);
    }

    internal Point Position(int width, int height, int gapX, int gapY)
    {
        var right = Corner is WidgetAnchorCorner.TopRight or WidgetAnchorCorner.BottomRight;
        var bottom = Corner is WidgetAnchorCorner.BottomLeft or WidgetAnchorCorner.BottomRight;
        return new(
            Math.Clamp(right ? Area.Right - width - gapX : Area.Left + gapX, Area.Left, Math.Max(Area.Left, Area.Right - width)),
            Math.Clamp(bottom ? Area.Bottom - height - gapY : Area.Top + gapY, Area.Top, Math.Max(Area.Top, Area.Bottom - height)));
    }
}

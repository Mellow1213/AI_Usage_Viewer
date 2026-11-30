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

    internal static double FoldProgress(double from, double target, double elapsedMs)
    {
        var distance = target - from;
        var travelled = elapsedMs / 680;
        return travelled >= Math.Abs(distance) ? target : from + Math.CopySign(travelled, distance);
    }

    internal static Rectangle FoldRegion(Rectangle bounds, WidgetAnchorCorner corner, double progress)
    {
        var cover = Smoothstep(progress);
        var center = Smoothstep(Math.Clamp((progress - .84) / .16, 0, 1));
        var width = Math.Max(1, (int)Math.Round(bounds.Width * (1 - center)));
        var height = Math.Max(1, (int)Math.Round(bounds.Height * (1 - cover)));
        var x = bounds.Left + (bounds.Width - width) / 2;
        var y = corner is WidgetAnchorCorner.BottomLeft or WidgetAnchorCorner.BottomRight ? bounds.Bottom - height : bounds.Top;
        return new(x, y, width, height);
    }

    private static double Smoothstep(double progress) => progress * progress * (3 - 2 * progress);

    internal static (double Y, double Center, double Width) GenieRow(Rectangle card, Point target, double row, double progress)
    {
        var near = target.Y >= card.Bottom ? row : 1 - row;
        var delay = .33 * (1 - near);
        var travel = Smoothstep(Math.Clamp((progress - delay) / (1 - delay), 0, 1));
        var y = card.Top + card.Height * row;
        var center = card.Left + card.Width / 2d;
        return (y + (target.Y - y) * travel, center + (target.X - center) * travel,
            1 + (card.Width - 1) * Math.Pow(1 - travel, 1 + 1.35 * near));
    }

    internal static double GenieOpacity(double progress) => 1 - Smoothstep(Math.Clamp((progress - .93) / .07, 0, 1));

    internal Point Position(int width, int height, int gapX, int gapY)
    {
        var right = Corner is WidgetAnchorCorner.TopRight or WidgetAnchorCorner.BottomRight;
        var bottom = Corner is WidgetAnchorCorner.BottomLeft or WidgetAnchorCorner.BottomRight;
        return new(
            Math.Clamp(right ? Area.Right - width - gapX : Area.Left + gapX, Area.Left, Math.Max(Area.Left, Area.Right - width)),
            Math.Clamp(bottom ? Area.Bottom - height - gapY : Area.Top + gapY, Area.Top, Math.Max(Area.Top, Area.Bottom - height)));
    }
}

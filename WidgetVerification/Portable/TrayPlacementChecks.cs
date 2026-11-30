using System.Drawing;
using UsageWidget;

internal static class TrayPlacementChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const int gap = 8;
        var monitor = new Rectangle(-1920, -100, 1920, 1080);
        var bottom = TrayPlacement.FromTaskbar(monitor, monitor, new Rectangle(-1920, 940, 1920, 40));
        var compact = bottom.Position(304, 160, gap, gap);
        var detailed = bottom.Position(304, 600, gap, gap);
        check(compact == new Point(-312, 772) && detailed == new Point(-312, 332),
            "Both tray views share the same bottom and right edge, even on a monitor with negative coordinates");

        var top = TrayPlacement.FromTaskbar(monitor, monitor, new Rectangle(-1920, -100, 1920, 40));
        var left = TrayPlacement.FromTaskbar(monitor, monitor, new Rectangle(-1920, -100, 48, 1080));
        var right = TrayPlacement.FromTaskbar(monitor, monitor, new Rectangle(-48, -100, 48, 1080));
        check(top.Position(304, 160, gap, gap) == new Point(-312, -52)
            && left.Position(304, 160, gap, gap) == new Point(-1864, 812)
            && right.Position(304, 160, gap, gap) == new Point(-360, 812),
            "Tray views open inward from top, left and right taskbars");

        var work = Rectangle.FromLTRB(-1900, -100, -40, 900);
        var fallback = TrayPlacement.FromTaskbar(monitor, work, Rectangle.Empty);
        check(fallback.Position(304, 160, gap, gap) == new Point(-352, 732)
            && bottom.Position(2500, 1400, gap, gap) == monitor.Location,
            "Unavailable taskbar geometry uses the monitor work area and oversized bounds retain a visible origin");
    }
}

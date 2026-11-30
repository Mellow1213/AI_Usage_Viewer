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

        var open = new Rectangle(0, 0, 304, 600);
        var halfway = TrayPlacement.FoldRegion(open, bottom.Corner, .5);
        check(TrayPlacement.FoldProgress(0, 1, 340) == .5
            && TrayPlacement.FoldProgress(1, 0, 340) == .5
            && TrayPlacement.FoldProgress(.5, 0, 0) == .5
            && TrayPlacement.FoldProgress(.5, 0, 340) == 0
            && TrayPlacement.FoldProgress(0, 1, 680) == 1,
            "Both tray directions take 680ms and reversals continue from the current frame");
        var lastStrip = TrayPlacement.FoldRegion(open, bottom.Corner, .92);
        var stowed = TrayPlacement.FoldRegion(open, bottom.Corner, 1);
        check(TrayPlacement.FoldRegion(open, bottom.Corner, 0) == open
            && halfway == new Rectangle(0, 300, 304, 300)
            && lastStrip.Bottom == open.Bottom && lastStrip.Left == open.Right - lastStrip.Right
            && stowed == new Rectangle(151, 599, 1, 1),
            "The tray blind stays full-width until its bottom strip disappears into the center");

        var topFrame = TrayPlacement.FoldRegion(open, top.Corner, .5);
        var leftFrame = TrayPlacement.FoldRegion(open, left.Corner, .5);
        check(topFrame == new Rectangle(0, 0, 304, 300) && leftFrame == halfway,
            "The tray blind closes toward the top edge for a top taskbar and the bottom edge for a side taskbar");

        var target = new Point(216, 640);
        check(TrayPlacement.GenieRow(open, target, 0, 0) == (0d, 152d, 304d)
            && TrayPlacement.GenieRow(open, target, 1, 0) == (600d, 152d, 304d)
            && TrayPlacement.GenieRow(open, target, .5, 1) == (640d, 216d, 1d)
            && TrayPlacement.GenieOpacity(1) == 0,
            "The warped card matches the open window and converges on the notification icon");

        var upper = TrayPlacement.GenieRow(open, target, .2, .5);
        var lower = TrayPlacement.GenieRow(open, target, .8, .5);
        var topTarget = new Point(216, -40);
        check(upper.Width > lower.Width && upper.Y < lower.Y && lower.Width < open.Width
            && TrayPlacement.GenieRow(open, topTarget, .2, .5).Width < TrayPlacement.GenieRow(open, topTarget, .8, .5).Width,
            "The edge nearest the taskbar narrows first, including with a top taskbar");
    }
}

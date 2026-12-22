using System.Windows;
using System.Windows.Media.Imaging;

namespace Stanex;

/// <summary>A text in a window, with where it is on the screen.</summary>
sealed record Part(Rect Box, string Text);

/// <summary>
/// A window as the agents build it: its own picture (taken even where other windows cover it), its large panes (sidebar, toolbar, editor…),
/// its texts and its small icons. All in pixels of the screen.
/// </summary>
sealed record DeskWindow(nint Handle, Rect Box, string Title, BitmapSource? Picture, IReadOnlyList<Rect> Panes, IReadOnlyList<Part> Texts, IReadOnlyList<Rect> Icons);

sealed record DeskIcon(Rect Box, string Name);

/// <summary>The desktop as it is, read behind the black, windows from the top one down. Pictures only in memory.</summary>
sealed record Desk(Rect Screen, BitmapSource Picture, BitmapSource? Wallpaper, Rect? Taskbar, IReadOnlyList<Rect> Buttons, IReadOnlyList<DeskIcon> Icons, IReadOnlyList<DeskWindow> Windows, double Scale);

/// <summary>Decisions about shapes, kept apart so that they can be tested.</summary>
static class Shapes
{
    /// <summary>
    /// The panes to build a window from: large parts (at least 3% of it, at most 85%), the largest first, each overlapping those already taken by
    /// less than a fifth of itself; at most six.
    /// </summary>
    public static List<Rect> Panes(Rect window, IEnumerable<Rect> candidates)
    {
        double area = window.Width * window.Height;
        var taken = new List<Rect>();
        foreach (var pane in candidates.Select(c => Rect.Intersect(c, window)).Where(c => !c.IsEmpty && c.Width * c.Height is var a && a >= area * .03 && a <= area * .85).OrderByDescending(c => c.Width * c.Height))
        {
            if (taken.Count == 6) break;
            if (taken.All(t => Overlap(t, pane) < pane.Width * pane.Height * .2)) taken.Add(pane);
        }
        return taken;
    }

    static double Overlap(Rect a, Rect b) => Rect.Intersect(a, b) is { IsEmpty: false } both ? both.Width * both.Height : 0;

    /// <summary>How much of a box is under those above it, from 0 to 1, sampled on a grid.</summary>
    public static double Covered(Rect box, IReadOnlyList<Rect> above)
    {
        if (box.IsEmpty || above.Count == 0) return 0;
        int under = 0;
        for (int i = 0; i < 16; i++)
            for (int j = 0; j < 16; j++)
            {
                var point = new Point(box.X + box.Width * (i + .5) / 16, box.Y + box.Height * (j + .5) / 16);
                if (above.Any(a => a.Contains(point))) under++;
            }
        return under / 256.0;
    }

    /// <summary>The background comes once half of the windows are built (rounded up), or at once without windows.</summary>
    public static bool BackgroundDue(int windowsBuilt, int windows) => windowsBuilt * 2 >= windows;
}

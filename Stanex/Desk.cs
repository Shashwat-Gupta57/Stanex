using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Stanex;

/// <summary>A piece of writing or an icon in a window: where it is, and the colour behind it (until it is typed or pops in, that is all there is).</summary>
sealed record Part(Rect Box, Color Background);

/// <summary>
/// A window as the agents build it: its own picture (taken even where other windows cover it), its large panes (sidebar, toolbar, editor…),
/// its texts and its small icons. All in pixels of the screen.
/// </summary>
sealed record DeskWindow(nint Handle, Rect Box, string Title, BitmapSource? Picture, IReadOnlyList<Rect> Panes, IReadOnlyList<Part> Texts, IReadOnlyList<Part> Icons);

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

    /// <summary>
    /// Every piece of writing and every icon in a window's picture, found from its pixels, not from what the program tells: so also the code in
    /// an editor. Each region (the panes, then the whole window) has a main colour; what differs clearly from it is ink. Ink close together on a
    /// line joins up, and touching ink becomes one piece. Pieces as tall as a line of text are writing, or icons when about square; smaller ones
    /// are specks and taller ones pictures, left to the panes. In the picture's own pixels; at most 600 pieces of writing and 150 icons.
    /// </summary>
    public static (List<Part> Texts, List<Part> Icons) Ink(byte[] bgra, int width, int height, IReadOnlyList<Rect> panes, double scale)
    {
        var regions = panes.Append(new Rect(0, 0, width, height)).Select(r => Rect.Intersect(r, new Rect(0, 0, width, height))).Where(r => !r.IsEmpty).ToList();
        var main = regions.Select(r => MainColour(bgra, width, r)).ToArray();
        int RegionAt(int x, int y)
        {
            for (int i = 0; i < regions.Count - 1; i++)
                if (x >= regions[i].X && x < regions[i].Right && y >= regions[i].Y && y < regions[i].Bottom) return i;
            return regions.Count - 1;
        }
        // Runs of ink on each row, gaps of a few pixels bridged (between letters and words).
        int gap = (int)Math.Ceiling(6 * scale);
        var runs = new List<(int Y, int X0, int X1, int Region)>();
        var rowStart = new int[height + 1];
        for (int y = 0; y < height; y++)
        {
            rowStart[y] = runs.Count;
            int start = -1, last = -1, region = -1;
            for (int x = 0; x < width; x++)
            {
                int at = RegionAt(x, y), p = (y * width + x) * 4;
                var bg = main[at];
                bool ink = Math.Abs(bgra[p + 2] - bg.R) + Math.Abs(bgra[p + 1] - bg.G) + Math.Abs(bgra[p] - bg.B) > 60;
                if (!ink) continue;
                if (start >= 0 && (x - last > gap || at != region)) { runs.Add((y, start, last, region)); start = -1; }
                if (start < 0) (start, region) = (x, at);
                last = x;
            }
            if (start >= 0) runs.Add((y, start, last, region));
        }
        rowStart[height] = runs.Count;
        // Runs touching runs on the row above belong together.
        var parent = Enumerable.Range(0, runs.Count).ToArray();
        int Root(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        for (int y = 1; y < height; y++)
        {
            int a = rowStart[y - 1], b = rowStart[y];
            while (a < rowStart[y] && b < rowStart[y + 1])
            {
                if (runs[a].X1 < runs[b].X0) a++;
                else if (runs[b].X1 < runs[a].X0) b++;
                else
                {
                    if (runs[a].Region == runs[b].Region) parent[Root(a)] = Root(b);
                    if (runs[a].X1 < runs[b].X1) a++; else b++;
                }
            }
        }
        var pieces = new Dictionary<int, (int X0, int Y0, int X1, int Y1, int Region)>();
        for (int i = 0; i < runs.Count; i++)
        {
            int r = Root(i);
            var run = runs[i];
            pieces[r] = pieces.TryGetValue(r, out var p) ? (Math.Min(p.X0, run.X0), p.Y0, Math.Max(p.X1, run.X1), run.Y, p.Region) : (run.X0, run.Y, run.X1, run.Y, run.Region);
        }
        var texts = new List<Part>();
        var icons = new List<Part>();
        foreach (var p in pieces.Values.OrderBy(p => p.Y0).ThenBy(p => p.X0))
        {
            int w = p.X1 - p.X0 + 1, h = p.Y1 - p.Y0 + 1;
            if (h < 5 * scale || w < 3 * scale || h > 40 * scale) continue; // specks, lines, pictures
            var part = new Part(new Rect(p.X0, p.Y0, w, h), main[p.Region]);
            if (h >= 12 * scale && w <= h * 1.6) { if (icons.Count < 150) icons.Add(part); }
            else if (texts.Count < 600) texts.Add(part);
        }
        return (texts, icons);
    }

    /// <summary>The colour most of a region is, sampled.</summary>
    static Color MainColour(byte[] bgra, int width, Rect r)
    {
        var counts = new Dictionary<int, (int Count, int P)>();
        int step = Math.Max(1, (int)Math.Sqrt(r.Width * r.Height / 4000));
        for (int y = (int)r.Y; y < (int)r.Bottom; y += step)
            for (int x = (int)r.X; x < (int)r.Right; x += step)
            {
                int p = (y * width + x) * 4, key = bgra[p + 2] >> 3 << 10 | bgra[p + 1] >> 3 << 5 | bgra[p] >> 3;
                counts[key] = counts.TryGetValue(key, out var c) ? (c.Count + 1, c.P) : (1, p);
            }
        int at = counts.Count == 0 ? 0 : counts.Values.MaxBy(c => c.Count).P;
        return Color.FromRgb(bgra[at + 2], bgra[at + 1], bgra[at]);
    }

    /// <summary>
    /// The largest empty part of the screen, where nothing covers the wallpaper, on a grid of 32 × 20; null if none can be seen. Where the
    /// background is added, so that it is seen.
    /// </summary>
    public static Rect? Empty(Rect screen, IReadOnlyList<Rect> covered)
    {
        const int columns = 32, rows = 20;
        double cw = screen.Width / columns, ch = screen.Height / rows;
        var heights = new int[columns];
        (int Area, int X, int Y, int W, int H) best = default;
        for (int row = 0; row < rows; row++)
        {
            for (int c = 0; c < columns; c++)
            {
                var middle = new Point(screen.X + (c + .5) * cw, screen.Y + (row + .5) * ch);
                heights[c] = covered.Any(r => r.Contains(middle)) ? 0 : heights[c] + 1;
            }
            // The largest rectangle under this row's heights.
            for (int c = 0; c < columns; c++)
            {
                if (heights[c] == 0) continue;
                int h = heights[c], left = c, right = c;
                while (left > 0 && heights[left - 1] >= h) left--;
                while (right < columns - 1 && heights[right + 1] >= h) right++;
                int area = h * (right - left + 1);
                if (area > best.Area) best = (area, left, row - h + 1, right - left + 1, h);
            }
        }
        return best.Area == 0 ? null : new Rect(screen.X + best.X * cw, screen.Y + best.Y * ch, best.W * cw, best.H * ch);
    }

    /// <summary>The background comes once half of the windows are built (rounded up), or at once without windows.</summary>
    public static bool BackgroundDue(int windowsBuilt, int windows) => windowsBuilt * 2 >= windows;
}

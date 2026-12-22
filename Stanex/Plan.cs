using System.Windows;
using System.Windows.Media;

namespace Stanex;

enum LayerKind { Background, Taskbar, TaskButton, Icon, Window, Title, Text }

/// <summary>
/// One part of the desktop the agents build. Box is where its selection rectangle is dragged; Shows is the part of the screen it reveals:
/// only what can be seen of it, so that nothing above it appears before its time. All in pixels of the screen.
/// </summary>
/// <param name="Phase">0 the wallpaper, 1 the large parts, 2 what is on them.</param>
/// <param name="Count">How many parts it is: several icons of one column, or several taskbar buttons, are pasted at once.</param>
/// <param name="Parts">Their own boxes, when it is several: each expands on its own.</param>
sealed record Layer(LayerKind Kind, Rect Box, string Text, int Phase, Geometry Shows, int Count = 1, IReadOnlyList<Rect>? Parts = null);

/// <summary>A desktop as it is: everything in pixels of the screen, windows from the top one down, and texts that can be read in them.</summary>
/// <param name="Texts">Each with the number of its window in <see cref="Windows"/>.</param>
sealed record Desk(Rect Screen, Rect? Taskbar, IReadOnlyList<Rect> Buttons, IReadOnlyList<(Rect Box, string Name)> Icons, IReadOnlyList<(Rect Box, string Title)> Windows, double TitleHeight)
{
    public IReadOnlyList<(Rect Box, string Text, int Window)> Texts { get; init; } = [];
}

static class Plan
{
    /// <summary>
    /// The layers, in the order they are built. What they show never overlaps, and together it is the whole screen: the taskbar lies over
    /// everything, each window over those below it and over the icons, and the wallpaper is what is left.
    /// </summary>
    public static List<Layer> Of(Desk desk)
    {
        var layers = new List<Layer>();
        var screen = new RectangleGeometry(desk.Screen);
        Geometry Union(IEnumerable<Rect> boxes)
        {
            var all = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var box in boxes) all.Children.Add(new RectangleGeometry(box));
            return all;
        }
        Geometry Minus(Geometry from, Geometry away) => Geometry.Combine(from, away, GeometryCombineMode.Exclude, null);
        Geometry Within(Geometry a, Geometry b) => Geometry.Combine(a, b, GeometryCombineMode.Intersect, null);

        var taskbar = desk.Taskbar is { } bar ? Within(new RectangleGeometry(bar), screen) : Geometry.Empty;
        var windows = desk.Windows.Where(w => w.Box.IntersectsWith(desk.Screen)).ToList();
        var everyWindow = Union(windows.Select(w => w.Box));
        var icons = desk.Icons.Where(i => i.Box.IntersectsWith(desk.Screen)).ToList();

        layers.Add(new(LayerKind.Background, desk.Screen, "", 0, Minus(Minus(Minus(screen, everyWindow), taskbar), Union(icons.Select(i => i.Box)))));
        if (desk.Taskbar is { } taskbarBox)
        {
            var buttons = desk.Buttons.Where(b => b.IntersectsWith(taskbarBox)).OrderBy(b => b.X).ThenBy(b => b.Y).ToList();
            layers.Add(new(LayerKind.Taskbar, taskbarBox, "", 1, Minus(taskbar, Union(buttons))));
            // Four at a time, side by side, so that a full taskbar doesn't take long.
            foreach (var four in buttons.Chunk(4))
                layers.Add(new(LayerKind.TaskButton, Around(four), "", 2, Within(Union(four), taskbar), four.Length, four));
        }
        // From the bottom window up, so that a cursor works on what is uncovered first.
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            var (box, title) = windows[i];
            var seen = Minus(Minus(Within(new RectangleGeometry(box), screen), Union(windows.Take(i).Select(w => w.Box))), taskbar);
            var strip = new RectangleGeometry(new Rect(box.X, box.Y, box.Width, Math.Min(desk.TitleHeight, box.Height)));
            // Its texts are written in by the agents; the window's own layer leaves their places for them. A text never overlaps another.
            var texts = new List<(Rect Box, string Text)>();
            foreach (var text in desk.Texts.Where(x => x.Window == i && !x.Box.IntersectsWith(strip.Rect)))
                if (!texts.Any(other => other.Box.IntersectsWith(text.Box))) texts.Add((Rect.Intersect(text.Box, box), text.Text));
            var body = Minus(seen, strip);
            layers.Add(new(LayerKind.Window, box, title, 1, Minus(body, Union(texts.Select(x => x.Box)))));
            layers.Add(new(LayerKind.Title, strip.Rect, title, 2, Within(seen, strip)));
            foreach (var (place, text) in texts) layers.Add(new(LayerKind.Text, place, text, 2, Within(body, new RectangleGeometry(place))));
        }
        // The first icon is built on its own; the others are pasted a column at a time, so that a full desktop doesn't take long.
        Geometry Seen(IEnumerable<Rect> boxes) => Minus(Minus(Within(Union(boxes), screen), everyWindow), taskbar);
        if (icons.Count > 0) layers.Add(new(LayerKind.Icon, icons[0].Box, icons[0].Name, 1, Seen([icons[0].Box])));
        foreach (var column in icons.Skip(1).GroupBy(i => Math.Round(i.Box.X / Math.Max(1, icons[0].Box.Width))).OrderBy(c => c.Key))
        {
            var boxes = column.Select(i => i.Box).ToList();
            layers.Add(new(LayerKind.Icon, Around(boxes), string.Join(", ", column.Select(i => i.Name)), 1, Seen(boxes), boxes.Count, boxes));
        }
        foreach (var layer in layers) layer.Shows.Freeze();
        return layers;
    }

    static Rect Around(IEnumerable<Rect> boxes) => boxes.Aggregate(Rect.Union);
}

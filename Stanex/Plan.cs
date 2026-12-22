using System.Windows;
using System.Windows.Media;

namespace Stanex;

enum LayerKind { Background, Taskbar, TaskButton, Icon, Window, Title }

/// <summary>
/// One part of the desktop the agents build. Box is where its selection rectangle is dragged; Shows is the part of the screen it reveals:
/// only what can be seen of it, so that nothing above it appears before its time. All in pixels of the screen.
/// </summary>
/// <param name="Phase">0 the wallpaper, 1 the large parts, 2 what is on them.</param>
sealed record Layer(LayerKind Kind, Rect Box, string Text, int Phase, Geometry Shows);

/// <summary>A desktop as it is: everything in pixels of the screen, windows from the top one down.</summary>
sealed record Desk(Rect Screen, Rect? Taskbar, IReadOnlyList<Rect> Buttons, IReadOnlyList<(Rect Box, string Name)> Icons, IReadOnlyList<(Rect Box, string Title)> Windows, double TitleHeight);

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
            var buttons = desk.Buttons.Where(b => b.IntersectsWith(taskbarBox)).ToList();
            layers.Add(new(LayerKind.Taskbar, taskbarBox, "", 1, Minus(taskbar, Union(buttons))));
            foreach (var button in buttons) layers.Add(new(LayerKind.TaskButton, button, "", 2, Within(new RectangleGeometry(button), taskbar)));
        }
        // From the bottom window up, so that a cursor works on what is uncovered first.
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            var (box, title) = windows[i];
            var seen = Minus(Minus(Within(new RectangleGeometry(box), screen), Union(windows.Take(i).Select(w => w.Box))), taskbar);
            var strip = new RectangleGeometry(new Rect(box.X, box.Y, box.Width, Math.Min(desk.TitleHeight, box.Height)));
            layers.Add(new(LayerKind.Window, box, title, 1, Minus(seen, strip)));
            layers.Add(new(LayerKind.Title, strip.Rect, title, 2, Within(seen, strip)));
        }
        foreach (var (box, name) in icons) layers.Add(new(LayerKind.Icon, box, name, 1, Minus(Minus(Within(new RectangleGeometry(box), screen), everyWindow), taskbar)));
        foreach (var layer in layers) layer.Shows.Freeze();
        return layers;
    }
}

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Stanex;

/// <summary>
/// The desktop builds itself in front of you, put together by eight cursors, each in its own colour, as on dev.talken.in: boxes are dragged
/// out with a selection rectangle and a size label, the real picture is wiped in, titles are typed, repeated icons are pasted. The picture is
/// the screen as it was a moment ago, only in memory. Esc skips. Works in pixels of the screen; the scene is scaled to the window.
/// </summary>
sealed class Tour : Window
{
    static readonly Color[] colours = [.. new[] { "#9b8cff", "#5b9bff", "#ff6a3d", "#3ddc84", "#ffc247", "#f472b6", "#22d3ee", "#ef4444" }.Select(c => (Color)ColorConverter.ConvertFromString(c))];
    readonly Canvas scene = new();
    readonly GeometryGroup shown = new() { FillRule = FillRule.Nonzero };
    readonly Rect screen;
    readonly double scale;
    List<Layer> layers = [];
    readonly Image picture = new();
    readonly TaskCompletionSource done = new();
    bool ending;

    sealed class Agent(Path arrow, Color colour)
    {
        public readonly Path Arrow = arrow;
        public readonly Color Colour = colour;
        public Point At;

        public void MoveTo(Point at)
        {
            At = at;
            Canvas.SetLeft(Arrow, at.X);
            Canvas.SetTop(Arrow, at.Y);
        }
    }

    readonly List<Agent> agents = [];

    public Task Finished => done.Task;
    public bool WasSkipped => skipped;

    /// <summary>Black over the screen at once, and left out of pictures of the screen, so that what is under it can be pictured. <see cref="Play"/> builds.</summary>
    /// <param name="place">Where its window goes, in pixels: the screen itself, or somewhere else in tests.</param>
    public Tour(Rect screen, double scale, Point? place = null)
    {
        var at = place ?? screen.TopLeft;
        (this.screen, this.scale) = (screen, scale);
        (WindowStyle, ResizeMode, ShowInTaskbar, Topmost, AllowsTransparency, Background, Cursor, Title) = (WindowStyle.None, ResizeMode.NoResize, false, true, true, Brushes.Black, Cursors.None, "Stanex");
        (Left, Top, Width, Height) = (at.X / scale, at.Y / scale, screen.Width / scale, screen.Height / scale);
        (scene.Width, scene.Height, scene.LayoutTransform, scene.Background) = (screen.Width, screen.Height, new ScaleTransform(1 / scale, 1 / scale), Brushes.Black);
        (picture.Width, picture.Height, picture.Clip) = (screen.Width, screen.Height, shown);
        scene.Children.Add(picture);
        Content = scene;
        for (int i = 0; i < colours.Length; i++)
        {
            var arrow = new Path
            {
                Data = Geometry.Parse("M0,0 L0,17 L4.6,12.6 L7.6,19.2 L10.2,18.1 L7.3,11.6 L13.2,11.6 Z"), Fill = new SolidColorBrush(colours[i]), Stroke = Brushes.White, StrokeThickness = 1.1,
                RenderTransform = new ScaleTransform(scale * 1.15, scale * 1.15), IsHitTestVisible = false,
            };
            Panel.SetZIndex(arrow, 100);
            var agent = new Agent(arrow, colours[i]);
            // They come in from all around the edges.
            double angle = i * Math.Tau / colours.Length;
            agent.MoveTo(new(screen.Width / 2 + Math.Cos(angle) * screen.Width * .7, screen.Height / 2 + Math.Sin(angle) * screen.Height * .7));
            scene.Children.Add(arrow);
            agents.Add(agent);
        }
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Skip(); };
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowDisplayAffinity(handle, 0x11 /* left out of pictures of the screen */);
            SetWindowPos(handle, -1 /* topmost */, (int)at.X, (int)at.Y, (int)screen.Width, (int)screen.Height, 0x0040 /* show */);
        };
    }

    /// <summary>The screen as it was just under the black, built layer by layer.</summary>
    public async Task Play(BitmapSource screenshot, List<Layer> plan)
    {
        (picture.Source, layers) = (screenshot, plan);
        await Build();
    }

    // ---- time

    /// <summary>Runs a step every frame for so long, eased; at once to the end when skipped.</summary>
    Task Run(double ms, Action<double> step)
    {
        var finished = new TaskCompletionSource();
        var clock = Stopwatch.StartNew();
        EventHandler? each = null;
        each = (_, _) =>
        {
            double t = ending ? 1 : Math.Min(1, clock.Elapsed.TotalMilliseconds / ms);
            step(t < .5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2);
            if (t < 1) return;
            CompositionTarget.Rendering -= each;
            finished.TrySetResult();
        };
        CompositionTarget.Rendering += each;
        return finished.Task;
    }

    Task Pause(double ms) => ending ? Task.CompletedTask : Task.Delay((int)ms);

    static Point Between(Point a, Point b, double e) => new(a.X + (b.X - a.X) * e, a.Y + (b.Y - a.Y) * e);

    // ---- what an agent does

    Task Fly(Agent a, Point to)
    {
        var from = a.At;
        double far = (to - from).Length / scale;
        return Run(Math.Clamp(220 + far * .35, 220, 600), e => a.MoveTo(Between(from, to, e)));
    }

    /// <summary>A selection rectangle dragged from the top left corner, with its size below it.</summary>
    async Task<UIElement[]> Drag(Agent a, Rect box, double ms = 420)
    {
        var brush = new SolidColorBrush(a.Colour);
        var frame = new Rectangle { Stroke = brush, StrokeThickness = 1.5 * scale, Fill = new SolidColorBrush(Color.FromArgb(0x1C, a.Colour.R, a.Colour.G, a.Colour.B)), IsHitTestVisible = false };
        var size = new TextBlock { Foreground = Brushes.White, FontSize = 11 * scale, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontWeight = FontWeights.SemiBold };
        var label = new Border { Background = brush, CornerRadius = new(4 * scale), Padding = new(6 * scale, 1 * scale, 6 * scale, 2 * scale), Child = size, IsHitTestVisible = false };
        Panel.SetZIndex(frame, 50);
        Panel.SetZIndex(label, 51);
        scene.Children.Add(frame);
        scene.Children.Add(label);
        await Run(ms, e =>
        {
            var end = Between(box.TopLeft, box.BottomRight, e);
            var now = new Rect(box.TopLeft, end);
            Canvas.SetLeft(frame, now.X);
            Canvas.SetTop(frame, now.Y);
            (frame.Width, frame.Height) = (now.Width, now.Height);
            size.Text = $"{Math.Round(now.Width)} × {Math.Round(now.Height)}";
            Canvas.SetLeft(label, now.X + now.Width / 2 - 34 * scale);
            Canvas.SetTop(label, now.Bottom + 6 * scale);
            a.MoveTo(end);
        });
        return [frame, label];
    }

    /// <summary>Several boxes expand out of their corners, one shortly after the other, with their sizes: icons of a column, or taskbar buttons.</summary>
    async Task<UIElement[]> Expand(Agent a, IReadOnlyList<Rect> boxes, double each)
    {
        var parts = new List<UIElement>();
        var growing = new List<Task>();
        foreach (var box in boxes)
        {
            var brush = new SolidColorBrush(a.Colour);
            var frame = new Rectangle { Stroke = brush, StrokeThickness = 1.3 * scale, Fill = new SolidColorBrush(Color.FromArgb(0x1C, a.Colour.R, a.Colour.G, a.Colour.B)), IsHitTestVisible = false };
            Panel.SetZIndex(frame, 50);
            scene.Children.Add(frame);
            parts.Add(frame);
            growing.Add(Run(each, e =>
            {
                var now = new Rect(box.TopLeft, Between(box.TopLeft, box.BottomRight, e));
                Canvas.SetLeft(frame, now.X);
                Canvas.SetTop(frame, now.Y);
                (frame.Width, frame.Height) = (now.Width, now.Height);
            }));
            a.MoveTo(box.BottomRight);
            await Pause(50);
        }
        await Task.WhenAll(growing);
        return [.. parts];
    }

    /// <summary>The real picture of a part comes in from the left, but only what can be seen of it.</summary>
    async Task Wipe(Geometry shows, Rect box, double ms)
    {
        if (shows.IsEmpty() || shows.GetArea() < 1) return;
        var edge = new RectangleGeometry(new Rect(box.X, box.Y, 0, box.Height));
        var coming = new CombinedGeometry(GeometryCombineMode.Intersect, shows, edge);
        shown.Children.Add(coming);
        await Run(ms, e => edge.Rect = new Rect(box.X, box.Y, box.Width * e, box.Height));
        shown.Children.Remove(coming);
        shown.Children.Add(shows);
    }

    /// <summary>Text typed into a dark field, with the cursor at its end; a small one sits right on the text it writes.</summary>
    async Task<UIElement> Type(Agent a, string text, Rect strip, bool small = false)
    {
        text = text.Length > 48 ? text[..47] + "…" : text;
        double size = small ? Math.Clamp(strip.Height * .62, 9 * scale, 13 * scale) : 12.5 * scale;
        var typed = new TextBlock { Foreground = Brushes.White, FontSize = size, FontFamily = new FontFamily("Cascadia Mono, Consolas") };
        var field = new Border { Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x16, 0x16, 0x1A)), BorderBrush = new SolidColorBrush(a.Colour), BorderThickness = new(1.2 * scale), CornerRadius = new((small ? 3 : 6) * scale), Padding = small ? new(3 * scale, 0, 3 * scale, 1 * scale) : new(8 * scale, 3 * scale, 8 * scale, 4 * scale), Child = typed, IsHitTestVisible = false };
        Panel.SetZIndex(field, 60);
        Canvas.SetLeft(field, small ? strip.X : strip.X + 10 * scale);
        Canvas.SetTop(field, small ? strip.Y + Math.Max(0, (strip.Height - size * 1.45) / 2) : strip.Y + Math.Max(0, (strip.Height - 26 * scale) / 2));
        scene.Children.Add(field);
        double perSecond = small ? Random.Shared.Next(60, 110) : Random.Shared.Next(30, 70);
        await Run(Math.Max(250, text.Length / perSecond * 1000), e =>
        {
            typed.Text = text[..(int)Math.Round(text.Length * e)] + "▏";
            a.MoveTo(new(strip.X + 18 * scale + typed.ActualWidth, strip.Y + strip.Height / 2));
        });
        typed.Text = text;
        return field;
    }

    /// <summary>A right-click menu, and the agent's choice in it.</summary>
    async Task Menu(Agent a, string pick, params string[] items)
    {
        var list = new StackPanel { MinWidth = 190 * scale };
        foreach (var item in items)
            list.Children.Add(item == "-" ? new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), Margin = new(0, 4 * scale, 0, 4 * scale) }
                : new Border { CornerRadius = new(5 * scale), Padding = new(10 * scale, 5 * scale, 10 * scale, 6 * scale), Tag = item, Child = new TextBlock { Text = item, Foreground = Brushes.White, FontSize = 12.5 * scale } });
        var menu = new Border { Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x1C, 0x1C, 0x22)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), BorderThickness = new(1), CornerRadius = new(8 * scale), Padding = new(4 * scale), Child = list, IsHitTestVisible = false, Opacity = 0 };
        Panel.SetZIndex(menu, 90);
        Canvas.SetLeft(menu, a.At.X + 6 * scale);
        Canvas.SetTop(menu, a.At.Y + 6 * scale);
        scene.Children.Add(menu);
        await Run(120, e => menu.Opacity = e);
        await Pause(140);
        if (list.Children.OfType<Border>().FirstOrDefault(b => (string?)b.Tag == pick) is { } chosen)
        {
            chosen.Background = new SolidColorBrush(Color.FromArgb(0x55, a.Colour.R, a.Colour.G, a.Colour.B));
            var to = chosen.TranslatePoint(new(30 * scale, 10 * scale), scene);
            await Run(200, e => a.MoveTo(Between(a.At, to, e)));
        }
        await Pause(120);
        scene.Children.Remove(menu);
    }

    void Remove(params UIElement[] parts)
    {
        foreach (var part in parts) scene.Children.Remove(part);
    }

    // ---- the build

    async Task Build()
    {
        var first = agents[0];
        var wallpaper = layers.First(l => l.Kind == LayerKind.Background);
        // While one puts the wallpaper in, the others come in from the edges.
        var arriving = agents.Skip(1).Select(a => Fly(a, new(screen.Width * (.2 + Random.Shared.NextDouble() * .6), screen.Height * (.2 + Random.Shared.NextDouble() * .5))));
        await Fly(first, new(screen.Width * .46, screen.Height * .4));
        await Menu(first, "Add background", "Copy", "Paste", "-", "Add background", "Add shadow", "Add animation", "-", "Write code…");
        await Wipe(wallpaper.Shows, wallpaper.Box, 700);
        await Task.WhenAll(arriving);
        for (int phase = 1; phase <= 2 && !ending; phase++)
        {
            var work = new Queue<Layer>(layers.Where(l => l.Phase == phase && l.Shows.GetArea() >= 1)); // hidden ones have nothing to show
            await Task.WhenAll(agents.Select(a => Work(a, work)));
        }
        await Finish();
    }

    bool pastedFirstIcon;

    async Task Work(Agent a, Queue<Layer> work)
    {
        while (!ending && work.TryDequeue(out var layer))
        {
            switch (layer.Kind)
            {
                case LayerKind.Title:
                    // Typed where the title bar can be seen, not under the window above it.
                    var seen = layer.Shows.Bounds;
                    await Fly(a, new(seen.X + 14 * scale, seen.Y + seen.Height / 2));
                    var field = await Type(a, layer.Text, seen);
                    await Wipe(layer.Shows, layer.Box, 260);
                    Remove(field);
                    break;
                case LayerKind.Icon when pastedFirstIcon:
                    // Repeated ones are pasted: the first was built, the others are copies of it, a column at a time.
                    await Fly(a, layer.Box.TopLeft);
                    await Menu(a, layer.Count > 1 ? $"Paste ×{layer.Count}" : "Paste", "Copy", layer.Count > 1 ? $"Paste ×{layer.Count}" : "Paste", "-", "Add hover effect");
                    var pasted = layer.Parts is { Count: > 1 } icons ? await Expand(a, icons, 260) : await Drag(a, layer.Box, 320);
                    await Wipe(layer.Shows, layer.Box, 360);
                    Remove(pasted);
                    break;
                case LayerKind.Text:
                    // Written in by the agent where it is in the window, then the real one comes.
                    await Fly(a, new(layer.Box.X, layer.Box.Y + layer.Box.Height / 2));
                    var written = await Type(a, layer.Text.Length > 40 ? layer.Text[..39] + "…" : layer.Text, layer.Box, small: true);
                    await Wipe(layer.Shows, layer.Box, 160);
                    Remove(written);
                    break;
                case LayerKind.TaskButton when layer.Parts is { Count: > 1 } buttons:
                    await Fly(a, layer.Box.TopLeft);
                    var expanded = await Expand(a, buttons, 220);
                    await Wipe(layer.Shows, layer.Box, 260);
                    Remove(expanded);
                    break;
                default:
                    if (layer.Kind == LayerKind.Icon) pastedFirstIcon = true;
                    bool small = layer.Kind == LayerKind.TaskButton;
                    await Fly(a, layer.Box.TopLeft);
                    var selection = await Drag(a, layer.Box, small ? 220 : 420);
                    await Wipe(layer.Shows, layer.Box, small ? 220 : 460);
                    Remove(selection);
                    break;
            }
        }
    }

    async Task Finish()
    {
        shown.Children.Add(new RectangleGeometry(screen)); // whatever is left, such as shadows between windows
        if (!ending)
        {
            await Task.WhenAll(agents.Select((a, i) => Fly(a, new(i % 2 == 0 ? -60 * scale : screen.Width + 60 * scale, a.At.Y))));
            await Pause(250);
        }
        ending = false; // the fade itself always runs
        await Run(skipped ? 150 : 450, e => Opacity = 1 - e);
        Close();
        done.TrySetResult();
    }

    bool skipped;

    void Skip()
    {
        if (skipped) return;
        (skipped, ending) = (true, true);
    }

    [DllImport("user32")] static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}

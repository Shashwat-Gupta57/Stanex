using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Stanex;

/// <summary>
/// The desktop builds itself, put together by eight cursors as on dev.talken.in: on a black canvas each window is dragged out flat, its panes
/// are dragged in, its texts typed (its own pixels come back behind the caret), its icons pop in, and a right-click adds its shadow and round
/// corners. When half the windows are done, the wallpaper is tossed in behind them; then the desktop icons are pasted one by one, and the
/// taskbar gets its buttons. Pictures only in memory. Esc skips. Works in pixels of the screen; the scene is scaled to the window.
/// </summary>
sealed class Tour : Window
{
    static readonly string[] colours = ["#9b8cff", "#5b9bff", "#ff6a3d", "#3ddc84", "#ffc247", "#f472b6", "#22d3ee", "#ef4444"];
    readonly Canvas scene = new(), above = new();
    readonly Rect screen;
    readonly double scale;
    readonly TaskCompletionSource done = new();
    readonly List<Agent> agents = [];
    readonly List<Job> jobs = [];
    readonly List<Action> finals = []; // each part as it is at the end, for skipping
    readonly Stopwatch clock = new();
    bool ending, skipped;
    double speed = 1;
    int frames, slowFrames;
    long lastFrame;

    public Task Finished => done.Task;
    public bool WasSkipped => skipped;
    /// <summary>For the notes: frames a second while building, and how many took longer than 25 ms.</summary>
    public string Smoothness => clock.Elapsed.TotalSeconds < .1 ? "-" : $"{frames / clock.Elapsed.TotalSeconds:0} frames a second, {slowFrames} slow, {clock.Elapsed.TotalSeconds:0.0} s";

    /// <summary>Black over the screen at once, and left out of pictures of the screen, so that what is under it can be pictured. <see cref="Play"/> builds.</summary>
    /// <param name="place">Where its window goes, in pixels: the screen itself, or somewhere else in tests.</param>
    public Tour(Rect screen, double scale, Point? place = null)
    {
        var at = place ?? screen.TopLeft;
        (this.screen, this.scale) = (screen, scale);
        (WindowStyle, ResizeMode, ShowInTaskbar, Topmost, AllowsTransparency, Background, Cursor, Title) = (WindowStyle.None, ResizeMode.NoResize, false, true, true, Brushes.Black, Cursors.None, "");
        (Left, Top, Width, Height) = (at.X / scale, at.Y / scale, screen.Width / scale, screen.Height / scale);
        (scene.Width, scene.Height, scene.LayoutTransform, scene.Background, scene.ClipToBounds) = (screen.Width, screen.Height, new ScaleTransform(1 / scale, 1 / scale), Brushes.Black, true);
        Panel.SetZIndex(above, 1000);
        scene.Children.Add(above);
        Content = scene;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Skip(); };
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowDisplayAffinity(handle, 0x11 /* left out of pictures of the screen */);
            SetWindowPos(handle, -1 /* topmost */, (int)at.X, (int)at.Y, (int)screen.Width, (int)screen.Height, 0x0040 /* show */);
            HwndSource.FromHwnd(handle).AddHook(OnMessage);
            TakeEscape(handle);
        };
    }

    void Skip()
    {
        (skipped, ending) = (true, true);
        Hide(); // at once; what is still moving ends by itself, and in any case soon
        _ = Task.Delay(1500).ContinueWith(_ => Environment.Exit(0));
    }

    /// <summary>Esc also when another program has the keyboard, such as Explorer as it starts. StanexStart has it as long as its black is up.</summary>
    async void TakeEscape(nint handle)
    {
        while (!ending && !RegisterHotKey(handle, 1, 0x4000 /* once */, 0x1B)) await Task.Delay(50);
    }

    nint OnMessage(nint window, int message, nint a, nint b, ref bool handled)
    {
        if (message == 0x0312 /* hot key */) Skip();
        return 0;
    }

    // ---- time

    /// <summary>Runs a step every frame for so long (shorter once it has taken long), eased; at once to the end when skipped.</summary>
    Task Run(double ms, Action<double> step, bool steady = false)
    {
        var finished = new TaskCompletionSource();
        var timer = Stopwatch.StartNew();
        double length = ms / speed;
        EventHandler? each = null;
        each = (_, _) =>
        {
            double t = ending ? 1 : Math.Min(1, timer.Elapsed.TotalMilliseconds / length);
            step(steady ? t : t < .5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2);
            if (t < 1) return;
            CompositionTarget.Rendering -= each;
            finished.TrySetResult();
        };
        CompositionTarget.Rendering += each;
        return finished.Task;
    }

    Task Pause(double ms) => ending ? Task.CompletedTask : Task.Delay((int)(ms / speed));

    static Point Between(Point a, Point b, double e) => new(a.X + (b.X - a.X) * e, a.Y + (b.Y - a.Y) * e);

    static Brush Paint(string colour, byte alpha = 255)
    {
        var c = (Color)ColorConverter.ConvertFromString(colour);
        var brush = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        brush.Freeze();
        return brush;
    }

    // ---- the agents: cursors as on the site

    sealed class Agent
    {
        public required string Colour;
        public required Canvas Look; // the arrow, the text cursor and a small pill
        public required Path Arrow;
        public required Canvas Beam;
        public required Border Pill;
        public Point At;

        public void MoveTo(Point at)
        {
            At = at;
            Canvas.SetLeft(Look, at.X);
            Canvas.SetTop(Look, at.Y);
        }

        public bool Typing { set { Arrow.Visibility = value ? Visibility.Collapsed : Visibility.Visible; Beam.Visibility = value ? Visibility.Visible : Visibility.Collapsed; } }
    }

    Agent MakeAgent(string colour, Point start)
    {
        var arrow = new Path
        {
            Data = Geometry.Parse("M0,0 L15,6 L7.5,8 L5.5,15.5 Z"), Fill = Paint(colour), Stroke = Brushes.White, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round,
            Effect = new DropShadowEffect { Color = Colors.Black, Opacity = .45, BlurRadius = 6, ShadowDepth = 2, Direction = 270 },
        };
        var beamShape = Geometry.Parse("M0,-8 L0,8 M-4,-9 L4,-9 M-4,9 L4,9");
        var beam = new Canvas
        {
            Visibility = Visibility.Collapsed,
            Children =
            {
                new Path { Data = beamShape, Stroke = Brushes.White, StrokeThickness = 3.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round },
                new Path { Data = beamShape, Stroke = Paint(colour), StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round },
            },
        };
        var pill = MakePill("", "#ffffff", "#0c0c0e");
        pill.Visibility = Visibility.Collapsed;
        Canvas.SetLeft(pill, 14);
        Canvas.SetTop(pill, 16);
        var look = new Canvas { RenderTransform = new ScaleTransform(scale, scale), IsHitTestVisible = false, Children = { arrow, beam, pill } };
        above.Children.Add(look);
        var agent = new Agent { Colour = colour, Look = look, Arrow = arrow, Beam = beam, Pill = pill };
        agent.MoveTo(start);
        return agent;
    }

    /// <summary>A small rounded label in the site's monospace font.</summary>
    static Border MakePill(string text, string background, string ink) => new()
    {
        Background = Paint(background), CornerRadius = new(4), Padding = new(6, 1, 6, 2), IsHitTestVisible = false,
        Child = new TextBlock { Text = text, Foreground = Paint(ink), FontSize = 11, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("JetBrains Mono, Cascadia Mono, Consolas") },
    };

    /// <summary>Dark letters on light colours, white on dark ones.</summary>
    static string InkFor(string colour)
    {
        var c = (Color)ColorConverter.ConvertFromString(colour);
        return (c.R * .299 + c.G * .587 + c.B * .114) / 255 > .6 ? "#0c0c0e" : "#ffffff";
    }

    async Task Say(Agent a, string what, double ms)
    {
        ((TextBlock)a.Pill.Child).Text = what;
        a.Pill.Visibility = Visibility.Visible;
        await Pause(ms);
        a.Pill.Visibility = Visibility.Collapsed;
    }

    Task Fly(Agent a, Point to)
    {
        var from = a.At;
        double far = (to - from).Length / scale;
        return Run(Math.Clamp(180 + far * .3, 180, 480), e => a.MoveTo(Between(from, to, e)));
    }

    // ---- what agents draw with

    /// <summary>A selection as on the site: a tinted frame, four handles, and its size below while it is being dragged.</summary>
    sealed class Selection
    {
        public required Canvas Look;
        public required Rectangle Frame;
        public required Rectangle[] Handles;
        public required Border Size;
    }

    Selection MakeSelection(string colour, bool sized)
    {
        var frame = new Rectangle { Stroke = Paint(colour), StrokeThickness = 1.5 * scale, Fill = Paint(colour, 18) };
        var handles = Enumerable.Range(0, 4).Select(_ => new Rectangle { Width = 7 * scale, Height = 7 * scale, Fill = Brushes.White, Stroke = Paint(colour), StrokeThickness = 1.2 * scale }).ToArray();
        var size = MakePill("", colour, InkFor(colour));
        size.LayoutTransform = new ScaleTransform(scale, scale);
        size.Visibility = sized ? Visibility.Visible : Visibility.Collapsed;
        var look = new Canvas { IsHitTestVisible = false, Children = { frame } };
        foreach (var handle in handles) look.Children.Add(handle);
        look.Children.Add(size);
        above.Children.Add(look);
        return new() { Look = look, Frame = frame, Handles = handles, Size = size };
    }

    void Show(Selection s, Rect r)
    {
        Canvas.SetLeft(s.Frame, r.X);
        Canvas.SetTop(s.Frame, r.Y);
        (s.Frame.Width, s.Frame.Height) = (Math.Max(0, r.Width), Math.Max(0, r.Height));
        Point[] corners = [r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight];
        for (int i = 0; i < 4; i++)
        {
            Canvas.SetLeft(s.Handles[i], corners[i].X - 3.5 * scale);
            Canvas.SetTop(s.Handles[i], corners[i].Y - 3.5 * scale);
        }
        ((TextBlock)s.Size.Child).Text = $"{Math.Round(r.Width)} × {Math.Round(r.Height)}";
        Canvas.SetLeft(s.Size, r.X + r.Width / 2 - 30 * scale);
        Canvas.SetTop(s.Size, r.Bottom + 7 * scale);
    }

    /// <summary>Done selections fade away, as on the site.</summary>
    async void FadeAway(Selection s)
    {
        double from = s.Look.Opacity;
        await Run(520, e => s.Look.Opacity = from * (1 - e));
        above.Children.Remove(s.Look);
    }

    /// <summary>Dragged from the top left corner to the bottom right, while something grows with it.</summary>
    async Task Drag(Agent a, Rect box, double ms, Action<Rect>? grow = null)
    {
        await Fly(a, box.TopLeft);
        var s = MakeSelection(a.Colour, sized: true);
        await Run(ms, e =>
        {
            var now = new Rect(box.TopLeft, Between(box.TopLeft, box.BottomRight, e));
            Show(s, now);
            grow?.Invoke(now);
            a.MoveTo(now.BottomRight);
        });
        FadeAway(s);
    }

    /// <summary>A right-click: a ripple, the pill, a menu as on the site, and the choice in it.</summary>
    async Task Menu(Agent a, string pick, string[] items, double size = 1)
    {
        var ripple = new Ellipse { Stroke = Paint(a.Colour), StrokeThickness = 2 * scale, IsHitTestVisible = false };
        above.Children.Add(ripple);
        var at = a.At;
        Ripple();
        async void Ripple()
        {
            await Run(380, e =>
            {
                double r = (4 + e * 14) * scale;
                (ripple.Width, ripple.Height, ripple.Opacity) = (r * 2, r * 2, 1 - e);
                Canvas.SetLeft(ripple, at.X - r);
                Canvas.SetTop(ripple, at.Y - r);
            });
            above.Children.Remove(ripple);
        }
        _ = Say(a, "Right-click", 500);
        var list = new StackPanel { MinWidth = 180 };
        foreach (var item in items)
            list.Children.Add(item == "-" ? new Border { Height = 1, Background = Paint("#ffffff", 0x26), Margin = new(4) }
                : new Border { CornerRadius = new(5), Padding = new(10, 5, 10, 6), Tag = item, Child = new TextBlock { Text = item, Foreground = Brushes.White, FontSize = 12.5, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI") } });
        var menu = new Border
        {
            Background = Paint("#1c1c22", 0xF2), BorderBrush = Paint("#ffffff", 0x2A), BorderThickness = new(1), CornerRadius = new(8), Padding = new(4), Child = list, Opacity = 0,
            LayoutTransform = new ScaleTransform(scale * size, scale * size), IsHitTestVisible = false, Effect = new DropShadowEffect { Color = Colors.Black, Opacity = .5, BlurRadius = 18, ShadowDepth = 4, Direction = 270 },
        };
        // Where it fits on the screen: to the left or above the cursor at the edges.
        menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var (mw, mh) = (menu.DesiredSize.Width, menu.DesiredSize.Height);
        Canvas.SetLeft(menu, at.X + 6 * scale + mw > screen.Right ? at.X - 6 * scale - mw : at.X + 6 * scale);
        Canvas.SetTop(menu, at.Y + 6 * scale + mh > screen.Bottom ? at.Y - 6 * scale - mh : at.Y + 6 * scale);
        above.Children.Add(menu);
        await Run(120, e => menu.Opacity = e);
        await Pause(100);
        if (list.Children.OfType<Border>().FirstOrDefault(b => (string?)b.Tag == pick) is { } chosen)
        {
            chosen.Background = Paint(a.Colour, 0x55);
            var to = chosen.TranslatePoint(new(30, 10), above);
            var from = a.At;
            await Run(180, e => a.MoveTo(Between(from, to, e)));
        }
        await Pause(100);
        above.Children.Remove(menu);
    }

    /// <summary>A ring around a part with what was done to it, fading out, as on the site.</summary>
    async void Flash(Agent a, Rect r, string label)
    {
        var ring = new Rectangle { Stroke = Paint(a.Colour), StrokeThickness = 2 * scale, RadiusX = 10 * scale, RadiusY = 10 * scale, IsHitTestVisible = false };
        var pill = MakePill(label, a.Colour, InkFor(a.Colour));
        pill.LayoutTransform = new ScaleTransform(scale, scale);
        Canvas.SetLeft(pill, r.X);
        Canvas.SetTop(pill, Math.Max(0, r.Y - 26 * scale));
        above.Children.Add(ring);
        above.Children.Add(pill);
        await Run(900, e =>
        {
            double grow = e * 6 * scale;
            Canvas.SetLeft(ring, r.X - 4 * scale - grow);
            Canvas.SetTop(ring, r.Y - 4 * scale - grow);
            (ring.Width, ring.Height, ring.Opacity, pill.Opacity) = (r.Width + 8 * scale + grow * 2, r.Height + 8 * scale + grow * 2, 1 - e, 1 - e);
        });
        above.Children.Remove(ring);
        above.Children.Remove(pill);
    }

    /// <summary>
    /// Typed: the real pixels of the text come back behind a blinking caret, letter by letter, with the text cursor, in a faint selection as on
    /// the site. The revealed part is added to <paramref name="shown"/>, whose coordinates start at <paramref name="origin"/>.
    /// </summary>
    async Task Type(Agent a, Rect box, int letters, GeometryGroup shown, Point origin)
    {
        await Fly(a, new(box.X, box.Y + box.Height / 2));
        a.Typing = true;
        var s = MakeSelection(a.Colour, sized: false);
        s.Look.Opacity = .55;
        Show(s, new(box.X - 3 * scale, box.Y - 2 * scale, box.Width + 6 * scale, box.Height + 4 * scale));
        var caret = new Rectangle { Width = 2 * scale, Height = box.Height, Fill = Paint(a.Colour), IsHitTestVisible = false };
        above.Children.Add(caret);
        Canvas.SetTop(caret, box.Y);
        var growing = new RectangleGeometry(new Rect(box.X - origin.X, box.Y - origin.Y, 0, box.Height));
        shown.Children.Add(growing);
        await Run(Math.Clamp(letters * 22, 160, 800), e =>
        {
            double typed = Math.Round(e * letters) / Math.Max(1, letters); // whole letters, as typing is
            growing.Rect = new Rect(box.X - origin.X, box.Y - origin.Y, box.Width * typed, box.Height);
            double x = box.X + box.Width * typed;
            Canvas.SetLeft(caret, x);
            caret.Opacity = Environment.TickCount64 / 420 % 2 == 0 ? 1 : .25;
            a.MoveTo(new(x, box.Y + box.Height / 2));
        }, steady: true);
        above.Children.Remove(caret);
        a.Typing = false;
        FadeAway(s);
    }

    /// <summary>A small picture popping in, a little too far and back.</summary>
    Task Pop(FrameworkElement part, double ms = 260)
    {
        var grow = new ScaleTransform(0, 0, part.Width / 2, part.Height / 2);
        part.RenderTransform = grow;
        part.Visibility = Visibility.Visible;
        return Run(ms, e =>
        {
            double k = e < .7 ? e / .7 * 1.12 : 1.12 - (e - .7) / .3 * .12;
            (grow.ScaleX, grow.ScaleY) = (k, k);
        }, steady: true);
    }

    // ---- the parts of the desktop

    static Image Piece(BitmapSource picture, Rect from, Rect at)
    {
        var bounds = Rect.Intersect(from, new Rect(0, 0, picture.PixelWidth, picture.PixelHeight));
        var image = new Image { Width = at.Width, Height = at.Height, Stretch = Stretch.Fill, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        if (!bounds.IsEmpty && bounds.Width >= 1 && bounds.Height >= 1)
            image.Source = new CroppedBitmap(picture, new Int32Rect((int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height));
        Canvas.SetLeft(image, at.X);
        Canvas.SetTop(image, at.Y);
        return image;
    }

    /// <summary>The colour most of a picture is: for the flat surface a window first is.</summary>
    static Color FlatColour(BitmapSource picture)
    {
        var bgra = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        var seen = new List<Color>();
        var pixel = new byte[4];
        for (int i = 1; i < 6; i++)
            for (int j = 1; j < 6; j++)
            {
                bgra.CopyPixels(new Int32Rect(bgra.PixelWidth * i / 6, bgra.PixelHeight * j / 6, 1, 1), pixel, 4, 0);
                seen.Add(Color.FromRgb(pixel[2], pixel[1], pixel[0]));
            }
        return seen.GroupBy(c => (c.R / 16, c.G / 16, c.B / 16)).OrderByDescending(g => g.Count()).First().First();
    }

    sealed class Job(int order, Func<bool> ready, Func<Agent, Task> work)
    {
        public readonly int Order = order;
        public readonly Func<bool> Ready = ready;
        public readonly Func<Agent, Task> Work = work;
        public bool Done, Taken;
    }

    Job Add(int order, Func<bool> ready, Func<Agent, Task> work)
    {
        var job = new Job(order, ready, work);
        jobs.Add(job);
        return job;
    }

    void Put(UIElement part) => scene.Children.Insert(scene.Children.IndexOf(above), part);

    /// <summary>
    /// A window: dragged out as a flat surface, then what isn't in a pane wipes in, then each pane. Writing and icons are hidden under patches
    /// of the colour behind them, shown with the panes: writing is typed (the patch draws back behind the caret), icons pop in, a few at a time
    /// for each agent. Then its shadow and round corners.
    /// </summary>
    void PlanWindow(DeskWindow w, int order, Desk desk, Action built)
    {
        var box = w.Box;
        var picture = w.Picture ?? Piece(desk.Picture, box, box).Source as BitmapSource;
        if (picture is null || box.Width < 2 || box.Height < 2) { built(); return; }
        double r = 8 * scale;
        var shadow = new Rectangle { Width = box.Width, Height = box.Height, RadiusX = r, RadiusY = r, Fill = Brushes.Black, Opacity = 0, Effect = new BlurEffect { Radius = 28 * scale }, IsHitTestVisible = false, CacheMode = new BitmapCache() }; // blurred once, not every frame
        Canvas.SetLeft(shadow, box.X);
        Canvas.SetTop(shadow, box.Y + 8 * scale);
        var corners = new RectangleGeometry(new Rect(0, 0, box.Width, box.Height), 0, 0);
        var root = new Canvas { Width = box.Width, Height = box.Height, Clip = corners, IsHitTestVisible = false };
        Canvas.SetLeft(root, box.X);
        Canvas.SetTop(root, box.Y);
        var flat = new Rectangle { Fill = new SolidColorBrush(FlatColour(picture)), Width = 0, Height = 0 };
        var shown = new GeometryGroup { FillRule = FillRule.Nonzero };
        var content = new Image { Source = picture, Width = box.Width, Height = box.Height, Stretch = Stretch.Fill, Clip = shown };
        var patches = new Canvas { Clip = shown }; // seen only where the window is
        var pops = new Canvas();
        root.Children.Add(flat);
        root.Children.Add(content);
        root.Children.Add(patches);
        root.Children.Add(pops);
        Put(shadow);
        Put(root);
        var origin = box.TopLeft;
        Rect Local(Rect s) => new(s.X - origin.X, s.Y - origin.Y, s.Width, s.Height);
        finals.Add(() =>
        {
            (flat.Width, flat.Height) = (box.Width, box.Height);
            shown.Children.Add(new RectangleGeometry(new Rect(0, 0, box.Width, box.Height)));
            patches.Visibility = Visibility.Collapsed;
            foreach (UIElement p in pops.Children) (p.Visibility, p.RenderTransform) = (Visibility.Visible, Transform.Identity);
            (shadow.Opacity, corners.RadiusX, corners.RadiusY) = (.5, r, r);
        });
        var brushes = new Dictionary<Color, Brush>();
        Rectangle Patch(Part part)
        {
            if (!brushes.TryGetValue(part.Background, out var brush)) { brush = new SolidColorBrush(part.Background); brush.Freeze(); brushes[part.Background] = brush; }
            var local = Local(part.Box);
            var patch = new Rectangle { Fill = brush, Width = local.Width + 2, Height = local.Height + 2 };
            Canvas.SetLeft(patch, local.X - 1);
            Canvas.SetTop(patch, local.Y - 1);
            patches.Children.Add(patch);
            return patch;
        }

        var paneGeometry = new GeometryGroup();
        foreach (var p in w.Panes) paneGeometry.Children.Add(new RectangleGeometry(Local(p)));
        var frame = Add(10 + order, () => true, async a =>
        {
            await Drag(a, box, 420, now => (flat.Width, flat.Height) = (now.Width, now.Height));
            var edge = new RectangleGeometry(new Rect(0, 0, 0, box.Height));
            shown.Children.Add(new CombinedGeometry(GeometryCombineMode.Intersect, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, box.Width, box.Height)), paneGeometry), edge));
            await Run(260, e => edge.Rect = new Rect(0, 0, box.Width * e, box.Height));
        });
        var panes = w.Panes.Select(p => Add(20 + order, () => frame.Done, async a =>
        {
            var local = Local(p);
            var edge = new RectangleGeometry(new Rect(local.X, local.Y, 0, local.Height));
            shown.Children.Add(edge);
            await Drag(a, p, 300, now => edge.Rect = new Rect(local.X, local.Y, now.Width, local.Height));
        })).ToList();
        int PaneOf(Rect part)
        {
            for (int i = 0; i < w.Panes.Count; i++) if (w.Panes[i].Contains(part.TopLeft)) return i;
            return -1;
        }
        Func<bool> After(int pane) => () => frame.Done && (pane < 0 || panes[pane].Done);
        var work = new List<Job>();

        // Writing, a few lines at a time for each agent, from the top down.
        foreach (var group in w.Texts.GroupBy(t => PaneOf(t.Box)))
        {
            var lines = group.OrderBy(t => t.Box.Y).ThenBy(t => t.Box.X).Select(t => (t.Box, Patch: Patch(t))).ToList();
            int size = Math.Max(4, (int)Math.Ceiling(lines.Count / 6.0));
            foreach (var chunk in lines.Chunk(size))
                work.Add(Add(30 + order, After(group.Key), async a =>
                {
                    await Fly(a, new(chunk[0].Box.X, chunk[0].Box.Y + chunk[0].Box.Height / 2));
                    a.Typing = true;
                    foreach (var (part, patch) in chunk)
                    {
                        var local = Local(part);
                        var start = a.At;
                        var to = new Point(part.X, part.Y + part.Height / 2);
                        if ((to - start).Length > 2) await Run(70, e => a.MoveTo(Between(start, to, e)));
                        await Run(Math.Clamp(part.Width / scale * .35, 50, 200), e =>
                        {
                            double typed = local.Width * e;
                            Canvas.SetLeft(patch, local.X + typed);
                            patch.Width = Math.Max(0, local.Width + 1 - typed);
                            a.MoveTo(new(part.X + typed, part.Y + part.Height / 2));
                        }, steady: true);
                        patch.Visibility = Visibility.Collapsed;
                    }
                    a.Typing = false;
                }));
        }
        // Icons, eight at a time for each agent.
        foreach (var group in w.Icons.GroupBy(i => PaneOf(i.Box)))
        {
            var icons = group.OrderBy(i => i.Box.Y).ThenBy(i => i.Box.X).Select(i =>
            {
                var local = Local(i.Box);
                var piece = Piece(picture, local, local);
                pops.Children.Add(piece);
                return (i.Box, Patch: Patch(i), Piece: piece);
            }).ToList();
            foreach (var chunk in icons.Chunk(8))
                work.Add(Add(30 + order, After(group.Key), async a =>
                {
                    foreach (var (part, patch, piece) in chunk)
                    {
                        var start = a.At;
                        var to = new Point(part.X + part.Width / 2, part.Y + part.Height / 2);
                        await Run(chunk.Length > 1 ? 110 : 220, e => a.MoveTo(Between(start, to, e)));
                        patch.Visibility = Visibility.Collapsed;
                        _ = Pop(piece, 220);
                    }
                    await Pause(150);
                }));
        }
        Add(40 + order, () => frame.Done && panes.All(p => p.Done) && work.All(j => j.Done), async a =>
        {
            await Fly(a, new(box.X + box.Width * .5, box.Y + Math.Min(box.Height * .4, 200 * scale)));
            await Menu(a, "Add shadow", ["Copy", "Paste", "-", "Add shadow", "Round corners", "Add animation", "-", "Write code…"]);
            Flash(a, box, "shadow · corners");
            await Run(420, e => (shadow.Opacity, corners.RadiusX, corners.RadiusY) = (e * .5, e * r, e * r));
            built();
        });
    }

    /// <summary>
    /// The wallpaper, added where it will be seen: in the largest empty part of the screen, the rest dimmed for a moment, a selection over it, a
    /// large menu, and the wallpaper spreads out from the click. Null when no wallpaper can be seen at all.
    /// </summary>
    Job? PlanBackground(Desk desk, Func<bool> due)
    {
        var wallpaper = new Image { Source = desk.Wallpaper ?? desk.Picture, Width = screen.Width, Height = screen.Height, Stretch = Stretch.Fill, Opacity = 0, IsHitTestVisible = false };
        var zoom = new ScaleTransform(1.06, 1.06, screen.Width / 2, screen.Height / 2);
        wallpaper.RenderTransform = zoom;
        scene.Children.Insert(0, wallpaper);
        finals.Add(() => (wallpaper.Opacity, zoom.ScaleX, zoom.ScaleY, wallpaper.Clip) = (1, 1, 1, null));
        if (Shapes.Empty(screen, [.. desk.Windows.Select(w => w.Box), .. desk.Taskbar is { } bar ? new[] { bar } : []]) is not { } empty) return null;
        return Add(15, due, async a =>
        {
            var spot = new Rect(empty.X + empty.Width * .08, empty.Y + empty.Height * .08, empty.Width * .84, empty.Height * .84);
            // The rest of the screen dims, so that this is what is seen.
            var dim = new Path { Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(screen), new RectangleGeometry(spot, 12 * scale, 12 * scale)), Fill = Paint("#000000", 0x8C), Opacity = 0, IsHitTestVisible = false };
            above.Children.Insert(0, dim);
            _ = Run(300, e => dim.Opacity = e);
            await Drag(a, spot, 480);
            var click = new Point(spot.X + spot.Width / 2, spot.Y + spot.Height / 2);
            await Fly(a, click);
            await Menu(a, "Add background", ["Copy", "Paste", "-", "Add background", "Add shadow", "Add animation", "-", "Write code…"], size: 1.3);
            Flash(a, spot, "background");
            // Spreads out from where it was clicked, to the farthest corner.
            double far = new[] { screen.TopLeft, screen.TopRight, screen.BottomLeft, screen.BottomRight }.Max(c => (c - click).Length);
            var spread = new EllipseGeometry(click, 0, 0);
            wallpaper.Clip = spread;
            await Run(820, e => (spread.RadiusX, spread.RadiusY, wallpaper.Opacity, zoom.ScaleX, zoom.ScaleY, dim.Opacity) = (far * e, far * e, Math.Min(1, e * 2), 1.06 - .06 * e, 1.06 - .06 * e, 1 - e));
            (wallpaper.Clip, wallpaper.Opacity) = (null, 1);
            above.Children.Remove(dim);
        });
    }

    void PlanTaskbar(Desk desk)
    {
        if (desk.Taskbar is not { } bar) return;
        var image = Piece(desk.Picture, bar, bar);
        var shown = new GeometryGroup();
        var flat = new Rectangle { Fill = new SolidColorBrush(image.Source is BitmapSource b ? FlatColour(b) : Colors.Black), Width = 0, Height = bar.Height };
        Canvas.SetLeft(flat, bar.X);
        Canvas.SetTop(flat, bar.Y);
        (image.Clip, image.Visibility) = (shown, Visibility.Visible);
        Put(flat);
        Put(image);
        var buttons = new GeometryGroup();
        foreach (var button in desk.Buttons) buttons.Children.Add(new RectangleGeometry(new Rect(button.X - bar.X, button.Y - bar.Y, button.Width, button.Height)));
        finals.Add(() => { flat.Width = bar.Width; shown.Children.Add(new RectangleGeometry(new Rect(0, 0, bar.Width, bar.Height))); });
        var frame = Add(5, () => true, async a =>
        {
            var edge = new RectangleGeometry(new Rect(0, 0, 0, bar.Height));
            shown.Children.Add(new CombinedGeometry(GeometryCombineMode.Exclude, edge, buttons));
            await Drag(a, bar, 420, now => { flat.Width = now.Width; edge.Rect = new Rect(0, 0, now.Width, bar.Height); });
        });
        foreach (var button in desk.Buttons)
        {
            var piece = Piece(desk.Picture, button, button);
            Put(piece);
            finals.Add(() => (piece.Visibility, piece.RenderTransform) = (Visibility.Visible, Transform.Identity));
            Add(25, () => frame.Done, async a =>
            {
                await Fly(a, new(button.X + button.Width / 2, button.Y + button.Height / 2));
                await Pop(piece, 220);
            });
        }
    }

    /// <summary>Desktop icons, on the wallpaper: the first is copied, the others pasted, each popping in with its name typed.</summary>
    void PlanIcons(Desk desk, Job? background)
    {
        Job? first = null;
        foreach (var icon in desk.Icons)
        {
            var b = icon.Box;
            double split = Math.Round(b.Height * .62);
            var picture = Piece(desk.Picture, new Rect(b.X, b.Y, b.Width, split), new Rect(b.X, b.Y, b.Width, split));
            var name = new Rect(b.X, b.Y + split, b.Width, b.Height - split);
            var label = Piece(desk.Picture, name, name);
            var shown = new GeometryGroup();
            (label.Clip, label.Visibility) = (shown, Visibility.Visible);
            Put(picture);
            Put(label);
            finals.Add(() => { (picture.Visibility, picture.RenderTransform) = (Visibility.Visible, Transform.Identity); shown.Children.Add(new RectangleGeometry(new Rect(0, 0, b.Width, b.Height))); });
            bool isFirst = first is null;
            var copied = first;
            var job = Add(50, () => (background?.Done ?? true) && (copied?.Done ?? true), async a =>
            {
                await Fly(a, new(b.X + b.Width / 2, b.Y + split / 2));
                _ = Say(a, isFirst ? "Ctrl+C" : "Ctrl+V", 320);
                await Pop(picture, 240);
                await Type(a, name, Math.Max(3, icon.Name.Length), shown, name.TopLeft);
            });
            first ??= job;
        }
    }

    // ---- the build

    /// <summary>The screen as it was just under the black, built part by part.</summary>
    public async Task Play(Desk desk)
    {
        int built = 0;
        var windows = desk.Windows.Reverse().ToList(); // from the bottom one up, so that those underneath are there first
        // Added from the back to the front: wallpaper, desktop icons, windows, taskbar.
        var background = PlanBackground(desk, () => Shapes.BackgroundDue(built, windows.Count));
        PlanIcons(desk, background);
        for (int i = 0; i < windows.Count; i++) PlanWindow(windows[i], i, desk, () => built++);
        PlanTaskbar(desk);

        for (int i = 0; i < colours.Length; i++)
        {
            double angle = i * Math.Tau / colours.Length;
            agents.Add(MakeAgent(colours[i], new(screen.Width / 2 + Math.Cos(angle) * screen.Width * .7, screen.Height / 2 + Math.Sin(angle) * screen.Height * .7)));
        }
        clock.Start();
        lastFrame = 0;
        CompositionTarget.Rendering += Count;
        await Task.WhenAll(agents.Select(Work));
        await Finish();
    }

    void Count(object? sender, EventArgs e)
    {
        long now = clock.ElapsedMilliseconds;
        frames++;
        if (now - lastFrame > 25) slowFrames++;
        lastFrame = now;
        speed = now > 9000 ? 2.6 : 1; // it must not take long: after 9 seconds, what is left goes faster
    }

    /// <summary>An agent takes the next job that can be done now, as long as there are any.</summary>
    async Task Work(Agent a)
    {
        while (!ending)
        {
            var job = jobs.Where(j => !j.Taken).OrderBy(j => j.Order).FirstOrDefault(j => j.Ready());
            if (job is null)
            {
                if (jobs.All(j => j.Done)) return;
                // Waiting for a part to be done: drift a little, as a hand on a mouse does.
                var from = a.At;
                var to = new Point(Math.Clamp(from.X + Random.Shared.Next(-40, 41) * scale, 0, screen.Width), Math.Clamp(from.Y + Random.Shared.Next(-30, 31) * scale, 0, screen.Height));
                await Run(500, e => a.MoveTo(Between(from, to, e)));
                continue;
            }
            job.Taken = true;
            await job.Work(a);
            job.Done = true;
        }
    }

    async Task Finish()
    {
        CompositionTarget.Rendering -= Count;
        clock.Stop();
        foreach (var final in finals) final();
        if (!skipped)
        {
            await Task.WhenAll(agents.Select((a, i) => Fly(a, new(i % 2 == 0 ? -60 * scale : screen.Width + 60 * scale, a.At.Y))));
            await Task.Delay(150);
        }
        ending = false; // the fade itself always runs
        await Run(skipped ? 150 : 420, e => Opacity = 1 - e);
        Close();
        done.TrySetResult();
    }

    [DllImport("user32")] static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32")] static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}

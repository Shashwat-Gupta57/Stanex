using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Stanex;

int failed = 0;
void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")}  {what}");
    if (!ok) failed++;
}

// A window's panes: big enough to see, not the whole window, largest first, never mostly on top of one already taken, at most six.
var window = new Rect(0, 0, 1000, 1000);
var panes = Shapes.Panes(window, [window, new Rect(0, 0, 50, 50), new Rect(0, 100, 300, 900), new Rect(300, 100, 700, 900), new Rect(310, 110, 600, 800)]);
Check(panes.SequenceEqual([new Rect(300, 100, 700, 900), new Rect(0, 100, 300, 900)]), "a window's panes are its big parts, the largest first, never one inside another");
Check(Shapes.Panes(window, Enumerable.Range(0, 10).Select(i => new Rect(i * 100, 0, 100, 400))).Count == 6, "at most six panes");
Check(Math.Abs(Shapes.Covered(new Rect(0, 0, 100, 100), [new Rect(50, 0, 100, 100)]) - .5) < .05 && Shapes.Covered(new Rect(0, 0, 100, 100), []) == 0 && Shapes.Covered(new Rect(10, 10, 10, 10), [new Rect(0, 0, 100, 100)]) == 1, "how much of a window those above it cover");
// Writing and icons found in pixels: a line of two words, a square icon, a picture and a speck on white.
var page = new byte[200 * 100 * 4];
Array.Fill(page, (byte)255);
void Ink(int x, int y, int w, int h) { for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) { int p = (j * 200 + i) * 4; page[p] = page[p + 1] = page[p + 2] = 20; } }
Ink(10, 10, 80, 10); Ink(120, 10, 20, 20); Ink(10, 40, 60, 50); Ink(150, 60, 2, 2); Ink(100, 70, 20, 8); Ink(125, 70, 20, 8);
var (inkTexts, inkIcons) = Shapes.Ink(page, 200, 100, [], 1);
Check(inkTexts.Select(t => t.Box).SequenceEqual([new Rect(10, 10, 80, 10), new Rect(100, 70, 45, 8)]) && inkIcons.Single().Box == new Rect(120, 10, 20, 20) && inkTexts[0].Background == System.Windows.Media.Colors.White, "writing and icons are found in a window's pixels; words close together are one line; pictures and specks are left to the panes");
Check(Shapes.Empty(new Rect(0, 0, 320, 200), [new Rect(0, 0, 160, 200)]) == new Rect(160, 0, 160, 200) && Shapes.Empty(new Rect(0, 0, 320, 200), [new Rect(0, 0, 320, 200)]) is null, "the background is added in the largest empty part, and not at all when none can be seen");
Check(!Shapes.BackgroundDue(0, 4) && !Shapes.BackgroundDue(1, 4) && Shapes.BackgroundDue(2, 4) && Shapes.BackgroundDue(2, 3) && Shapes.BackgroundDue(0, 0), "the wallpaper comes once half the windows are built");

var now = new DateTime(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
Check(Boot.Choose((500, now.AddMinutes(-2)), 400, now) == 500 && Boot.Choose((500, now.AddMinutes(-2)), 500, now) is null && Boot.Choose((500, now.AddHours(-2)), 400, now) == 500 && Boot.Choose((500, now.AddHours(-4)), 400, now) is null && Boot.Choose(null, 0, now) is null, "plays a new start once, also after a slow sign-in, but not hours later");
Scan.Look L(int icons, byte light) => new(icons, 10, 2, Enumerable.Repeat(light, 640).ToArray());
var blink = L(5, 100) with { Grid = [.. Enumerable.Repeat((byte)100, 630), .. Enumerable.Repeat((byte)200, 10)] };
Check(Scan.Settled([L(5, 100), L(5, 100), L(5, 103)]) && Scan.Settled([L(5, 100), L(5, 100), blink]) && !Scan.Settled([L(3, 100), L(5, 100), L(5, 100)]) && !Scan.Settled([L(5, 100), L(5, 100), L(5, 140)]) && !Scan.Settled([L(5, 100), L(5, 100)]), "the desktop has settled when its parts stay the same and its picture hardly changes, a blinking spot aside");
var task = System.Xml.Linq.XDocument.Parse(Installer.TaskXml(@"PC\Ann & Bo", @"C:\Users\Ann\Stanex.exe"));
var ns = task.Root!.Name.Namespace;
Check(task.Descendants(ns + "LogonTrigger").Any() && task.Descendants(ns + "Subscription").Single().Value.Contains("EventID=27") && task.Descendants(ns + "Arguments").Single().Value == "--start" && task.Descendants(ns + "UserId").First().Value == @"PC\Ann & Bo", "its task starts it at sign-in and at each new start, with --start");

if (args.Contains("real"))
{
    // This PC's desktop, read as the agents will build it: only how many parts, never their names.
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var real = Stanex.Screen.Read(Stanex.Screen.Picture(), 1.25);
    Console.WriteLine($"this desktop: taskbar {(real.Taskbar is null ? "none" : "found")}, {real.Buttons.Count} taskbar buttons, {real.Icons.Count} icons, {real.Windows.Count} windows ({real.Windows.Count(w => w.Picture is not null)} pictured, {real.Windows.Sum(w => w.Panes.Count)} panes, {real.Windows.Sum(w => w.Texts.Count)} texts, {real.Windows.Sum(w => w.Icons.Count)} icons), wallpaper {(real.Wallpaper is null ? "not found" : "found")}; read in {clock.ElapsedMilliseconds} ms");
}
if (args.Contains("exclude")) Exclusion.Check();
if (args is ["frames", var folder]) Frames.Take(folder);
if (args is ["escape"]) Frames.Escape();
Console.WriteLine(failed == 0 ? "All passed" : $"{failed} failed");
return failed == 0 ? 0 : 1;

// Pictures of the tour on a painted desktop, in a window far off the screen: dotnet run --project Stanex.Tests -- frames <folder>
static class Frames
{
    /// <summary>Esc in the middle, as Windows tells of it, whoever has the keyboard: the tour is gone at once, and Stanex ends.</summary>
    public static void Escape()
    {
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += async (_, _) =>
            {
                var desk = Painted();
                var tour = new Tour(desk.Screen, 1.25, new Point(-9000, 0)) { ShowActivated = false };
                tour.Show();
                var playing = tour.Play(desk);
                await Task.Delay(1500);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                SendMessageW(new System.Windows.Interop.WindowInteropHelper(tour).Handle, 0x0312, 1, 0);
                Console.WriteLine($"{(!tour.IsVisible ? "ok  " : "FAIL")}  gone {clock.ElapsedMilliseconds} ms after Esc");
                await Task.WhenAny(playing, Task.Delay(1400));
                Console.WriteLine($"{(playing.IsCompletedSuccessfully ? "ok  " : "late")}  all of it ended after {clock.ElapsedMilliseconds} ms");
                app.Shutdown();
            };
            app.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    [System.Runtime.InteropServices.DllImport("user32")] static extern nint SendMessageW(nint window, int message, nint a, nint b);

    public static void Take(string folder)
    {
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += async (_, _) =>
            {
                var desk = Painted();
                var tour = new Tour(desk.Screen, 1.25, new Point(-9000, 0)) { ShowActivated = false };
                tour.Show();
                var playing = tour.Play(desk);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (double at = 0.5; !playing.IsCompleted && at < 20; at += 0.5)
                {
                    while (clock.Elapsed.TotalSeconds < at && !playing.IsCompleted) await Task.Delay(10);
                    if (playing.IsCompleted) break;
                    var shot = new RenderTargetBitmap((int)(desk.Screen.Width / 2.5), (int)(desk.Screen.Height / 2.5), 96 / 2.0, 96 / 2.0, PixelFormats.Pbgra32);
                    shot.Render((FrameworkElement)tour.Content);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(shot));
                    using var file = System.IO.File.Create(System.IO.Path.Combine(folder, $"tour-{at:00.0}.png"));
                    encoder.Save(file);
                }
                await playing;
                Console.WriteLine($"tour: {tour.Smoothness}");
                app.Shutdown();
            };
            app.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    record Words(Rect Box, string Text);
    record Painting(Rect Box, string Title, bool Dark, Rect[] Panes, Words[] Texts, Rect[] Icons);

    /// <summary>A desktop painted from boxes, with the same parts a real one is read into: wallpaper, icons, two windows, the taskbar.</summary>
    static Desk Painted()
    {
        var screen = new Rect(0, 0, 1920, 1200);
        var bar = new Rect(0, 1140, 1920, 60);
        Rect[] buttons = [.. Enumerable.Range(0, 6).Select(i => new Rect(800 + i * 54, 1146, 48, 48))];
        DeskIcon[] icons = [.. new[] { "Recycle Bin", "Docs", "Music", "Games" }.Select((name, i) => new DeskIcon(new Rect(20, 20 + i * 100, 80, 90), name))];
        Painting[] windows =
        [
            new(new Rect(250, 90, 820, 620), "Editor", true, [new Rect(250, 130, 190, 580), new Rect(440, 130, 630, 580)],
                [new(new Rect(264, 100, 60, 20), "Editor"), new(new Rect(460, 150, 300, 22), "Welcome to the editor"), new(new Rect(460, 186, 420, 22), "Open a file to begin writing"), new(new Rect(460, 222, 360, 22), "or press Ctrl+N for a new one"), new(new Rect(264, 190, 150, 20), "src"), new(new Rect(264, 220, 150, 20), "Program.cs"),
                 .. new[] { "static class App", "{", "    static int Main(string[] args)", "    {", "        var desk = Screen.Read();", "        Console.WriteLine(desk);", "        return 0;", "    }", "}" }.Select((line, i) => new Words(new Rect(460, 290 + i * 26, 500, 20), line))],
                [new Rect(262, 144, 28, 28), new Rect(298, 144, 28, 28), new Rect(334, 144, 28, 28)]),
            new(new Rect(760, 330, 1040, 720), "Browser", false, [new Rect(760, 370, 1040, 50), new Rect(760, 420, 1040, 630)],
                [new(new Rect(776, 340, 90, 20), "New tab"), new(new Rect(880, 382, 220, 24), "dev.talken.in"), new(new Rect(820, 470, 460, 34), "Build something lovely"), new(new Rect(820, 520, 560, 22), "Eight cursors put your desktop together"), new(new Rect(820, 552, 440, 22), "each time your PC starts.")],
                [new Rect(772, 382, 26, 26), new Rect(806, 382, 26, 26), new Rect(840, 382, 26, 26), new Rect(1760, 382, 26, 26)]),
        ];
        var wallpaper = Render(screen, g => g.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x1d, 0x4e, 0x89), Color.FromRgb(0x8a, 0x3f, 0x9e), 30), null, screen));
        var picture = Render(screen, g =>
        {
            g.DrawImage(wallpaper, screen);
            foreach (var icon in icons) { g.DrawRoundedRectangle(Brushes.Gold, null, new Rect(icon.Box.X + 20, icon.Box.Y + 6, 40, 40), 6, 6); Label(g, icon.Name, new Rect(icon.Box.X + 4, icon.Box.Y + 60, 72, 20), Brushes.White, 12); }
            foreach (var w in windows) Window(g, w);
            g.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x1c, 0x1c, 0x22)), null, bar);
            foreach (var button in buttons) g.DrawRoundedRectangle(Brushes.SteelBlue, null, new Rect(button.X + 8, button.Y + 8, button.Width - 16, button.Height - 16), 6, 6);
        });
        // Each window pictured on its own, as PrintWindow gives it; the list goes from the top one down.
        // Writing and icons are found in each window's picture, as on a real desktop.
        var deskWindows = windows.Reverse().Select(w =>
        {
            var own = Render(w.Box, g => Window(g, w), w.Box.TopLeft);
            var pixels = new byte[own.PixelWidth * own.PixelHeight * 4];
            new FormatConvertedBitmap(own, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, own.PixelWidth * 4, 0);
            var (texts, found) = Shapes.Ink(pixels, own.PixelWidth, own.PixelHeight, [.. w.Panes.Select(p => new Rect(p.X - w.Box.X, p.Y - w.Box.Y, p.Width, p.Height))], 1.25);
            Part OnScreen(Part p) => p with { Box = new(p.Box.X + w.Box.X, p.Box.Y + w.Box.Y, p.Box.Width, p.Box.Height) };
            return new DeskWindow(0, w.Box, w.Title, own, w.Panes, [.. texts.Select(OnScreen)], [.. found.Select(OnScreen)]);
        }).ToList();
        return new Desk(screen, picture, wallpaper, bar, buttons, icons, deskWindows, 1.25);

        static void Window(DrawingContext g, Painting w)
        {
            var ink = w.Dark ? Brushes.Gainsboro : Brushes.Black;
            g.DrawRectangle(new SolidColorBrush(w.Dark ? Color.FromRgb(0x1e, 0x1e, 0x24) : Color.FromRgb(0xf6, 0xf6, 0xf8)), null, w.Box);
            g.DrawRectangle(new SolidColorBrush(w.Dark ? Color.FromRgb(0x2a, 0x2a, 0x32) : Color.FromRgb(0xe4, 0xe6, 0xec)), null, w.Panes[0]);
            foreach (var t in w.Texts) Label(g, t.Text, t.Box, ink, t.Box.Height * .7);
            foreach (var (i, n) in w.Icons.Select((i, n) => (i, n))) g.DrawRoundedRectangle(new SolidColorBrush((Color)ColorConverter.ConvertFromString(new[] { "#5b9bff", "#3ddc84", "#ffc247", "#f472b6" }[n % 4])), null, i, 6, 6);
        }
    }

    static BitmapSource Render(Rect box, Action<DrawingContext> paint, Point? from = null)
    {
        var visual = new DrawingVisual();
        using (var g = visual.RenderOpen())
        {
            if (from is { } at) g.PushTransform(new TranslateTransform(-at.X, -at.Y));
            paint(g);
        }
        var picture = new RenderTargetBitmap((int)box.Width, (int)box.Height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        return picture;
    }

    static void Label(DrawingContext g, string text, Rect box, Brush ink, double size) =>
        g.DrawText(new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, ink, 1) { MaxTextWidth = box.Width + 200 }, new Point(box.X, box.Y));
}

// Whether a window marked like Stanex's cover is left out of the picture of the screen: dotnet run --project Stanex.Tests -- exclude
static class Exclusion
{
    [System.Runtime.InteropServices.DllImport("user32")] static extern bool SetWindowDisplayAffinity(nint window, uint affinity);

    public static void Check()
    {
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += async (_, _) =>
            {
                var red = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Left = 0, Top = 0, Width = 64, Height = 64, Topmost = true, ShowInTaskbar = false, ShowActivated = false, Background = System.Windows.Media.Brushes.Red };
                red.SourceInitialized += (_, _) => SetWindowDisplayAffinity(new System.Windows.Interop.WindowInteropHelper(red).Handle, 0x11);
                red.Show();
                await Task.Delay(400);
                var picture = Stanex.Screen.Picture();
                red.Close();
                var pixel = new byte[4];
                picture.CopyPixels(new Int32Rect(30, 30, 1, 1), pixel, 4, 0);
                Console.WriteLine($"under the marked window: R{pixel[2]} G{pixel[1]} B{pixel[0]} — {(pixel[2] > 200 && pixel[1] < 40 && pixel[0] < 40 ? "the window is in the picture" : "the window is left out")}");
                app.Shutdown();
            };
            app.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }
}

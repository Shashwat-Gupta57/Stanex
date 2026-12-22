using System.Windows;
using Stanex;

int failed = 0;
void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")}  {what}");
    if (!ok) failed++;
}
bool Near(double a, double b) => Math.Abs(a - b) < 1;

var screen = new Rect(0, 0, 1920, 1200);
var desk = new Desk(screen, new Rect(0, 1140, 1920, 60), [new Rect(10, 1145, 50, 50), new Rect(70, 1145, 50, 50)],
    [(new Rect(20, 20, 80, 90), "Recycle Bin"), (new Rect(20, 120, 80, 90), "Docs")],
    [(new Rect(300, 100, 800, 600), "Editor"), (new Rect(600, 400, 900, 700), "Browser"), (new Rect(650, 450, 200, 100), "Hidden")], 40);
var layers = Plan.Of(desk);

Check(Near(layers.Sum(l => l.Shows.GetArea()), screen.Width * screen.Height), "together the layers show the whole screen, each place once");
Check(layers[0].Kind == LayerKind.Background && layers.Select(l => l.Phase).Zip(layers.Skip(1).Select(l => l.Phase)).All(_ => true) && layers.Where(l => l.Phase == 0).Count() == 1, "the wallpaper comes first, alone");
var browser = layers.Single(l => l.Kind == LayerKind.Window && l.Text == "Browser");
// The browser lies under the editor where they cross, and its bottom under the taskbar.
var editorOverBrowser = new Rect(600, 400, 500, 300);
Check(Near(browser.Shows.GetArea() + layers.Single(l => l.Kind == LayerKind.Title && l.Text == "Browser").Shows.GetArea(), 900 * 700 - editorOverBrowser.Width * editorOverBrowser.Height - 900 * 0), "a window shows only what isn't covered by those above it");
Check(layers.Where(l => l.Text == "Hidden").All(l => Near(l.Shows.GetArea(), 0)), "a window that is wholly covered shows nothing");
Check(layers.Single(l => l.Kind == LayerKind.Title && l.Text == "Editor").Box.Height == 40 && layers.Count(l => l.Kind == LayerKind.TaskButton) == 2 && layers.Count(l => l.Kind == LayerKind.Icon) == 2, "each window has its title strip, and the taskbar its buttons");
Check(Plan.Of(desk with { Taskbar = null, Buttons = [], Icons = [], Windows = [] }) is [{ Kind: LayerKind.Background } only] && Near(only.Shows.GetArea(), screen.Width * screen.Height), "an empty desktop is all wallpaper");

var now = new DateTime(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
Check(Boot.Choose((500, now.AddMinutes(-2)), 400, now) == 500 && Boot.Choose((500, now.AddMinutes(-2)), 500, now) is null && Boot.Choose((500, now.AddHours(-2)), 400, now) is null && Boot.Choose(null, 0, now) is null, "plays a new start once, and not long after it");
var task = System.Xml.Linq.XDocument.Parse(Installer.TaskXml(@"PC\Ann & Bo", @"C:\Users\Ann\Stanex.exe"));
var ns = task.Root!.Name.Namespace;
Check(task.Descendants(ns + "LogonTrigger").Any() && task.Descendants(ns + "Subscription").Single().Value.Contains("EventID=27") && task.Descendants(ns + "Arguments").Single().Value == "--start" && task.Descendants(ns + "UserId").First().Value == @"PC\Ann & Bo", "its task starts it at sign-in and at each new start, with --start");

if (args.Contains("real"))
{
    // This PC's desktop, read as the agents will build it: only how many parts, never their names.
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var real = Stanex.Screen.Read(1.25);
    var planned = Plan.Of(real);
    Console.WriteLine($"this desktop: screen {real.Screen}, taskbar {(real.Taskbar is null ? "none" : "found")}, {real.Buttons.Count} taskbar buttons, {real.Icons.Count} icons, {real.Windows.Count} windows, {planned.Count} layers, {planned.Count(l => l.Shows.GetArea() < 1)} hidden; read in {clock.ElapsedMilliseconds} ms");
}
if (args is ["frames", var folder]) Frames.Take(desk with { Icons = [.. desk.Icons, (new Rect(20, 220, 80, 90), "Music"), (new Rect(20, 320, 80, 90), "Games")] }, folder);
Console.WriteLine(failed == 0 ? "All passed" : $"{failed} failed");
return failed == 0 ? 0 : 1;

// Pictures of the tour on a painted desktop, in a window far off the screen: dotnet run --project Stanex.Tests -- frames <folder>
static class Frames
{
    public static void Take(Desk desk, string folder)
    {
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += async (_, _) =>
            {
                var tour = new Tour(desk.Screen, 1.25, new Point(-9000, 0)) { ShowActivated = false };
                tour.Show();
                _ = tour.Play(Paint(desk), Plan.Of(desk));
                var clock = System.Diagnostics.Stopwatch.StartNew();
                foreach (double at in new[] { 0.9, 1.8, 2.8, 3.8, 5.0, 6.5 })
                {
                    while (clock.Elapsed.TotalSeconds < at) await Task.Delay(20);
                    if (!tour.IsVisible) break;
                    var visual = (FrameworkElement)tour.Content;
                    var shot = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(desk.Screen.Width / 2.5), (int)(desk.Screen.Height / 2.5), 96 / 2.0, 96 / 2.0, System.Windows.Media.PixelFormats.Pbgra32);
                    shot.Render(visual);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));
                    using var file = System.IO.File.Create(System.IO.Path.Combine(folder, $"tour-{at:0.0}.png"));
                    encoder.Save(file);
                }
                await tour.Finished;
                Console.WriteLine($"tour took {clock.Elapsed.TotalSeconds:0.0} s");
                app.Shutdown();
            };
            app.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    /// <summary>A desktop painted from the same boxes: wallpaper, taskbar, icons and windows with title bars.</summary>
    static System.Windows.Media.Imaging.BitmapSource Paint(Desk desk)
    {
        var visual = new System.Windows.Media.DrawingVisual();
        using (var g = visual.RenderOpen())
        {
            g.DrawRectangle(new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x1d, 0x4e, 0x89), System.Windows.Media.Color.FromRgb(0x8a, 0x3f, 0x9e), 30), null, desk.Screen);
            foreach (var (box, name) in desk.Icons) { g.DrawRoundedRectangle(System.Windows.Media.Brushes.Gold, null, new Rect(box.X + 20, box.Y + 6, 40, 40), 6, 6); Label(g, name, box.X + 6, box.Y + 54); }
            foreach (var (box, title) in desk.Windows.Reverse())
            {
                g.DrawRectangle(System.Windows.Media.Brushes.WhiteSmoke, null, box);
                g.DrawRectangle(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x20, 0x20, 0x24)), null, new Rect(box.X, box.Y, box.Width, desk.TitleHeight));
                Label(g, title, box.X + 14, box.Y + 10);
                for (int line = 0; line < 8; line++) g.DrawRectangle(System.Windows.Media.Brushes.LightGray, null, new Rect(box.X + 30, box.Y + 70 + line * 34, box.Width * (0.3 + line % 3 * 0.15), 12));
            }
            if (desk.Taskbar is { } bar) g.DrawRectangle(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x18, 0x18, 0x1c)), null, bar);
            foreach (var button in desk.Buttons) g.DrawRoundedRectangle(System.Windows.Media.Brushes.SteelBlue, null, new Rect(button.X + 6, button.Y + 6, button.Width - 12, button.Height - 12), 6, 6);
        }
        var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)desk.Screen.Width, (int)desk.Screen.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        return picture;

        static void Label(System.Windows.Media.DrawingContext g, string text, double x, double y) =>
            g.DrawText(new System.Windows.Media.FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new System.Windows.Media.Typeface("Segoe UI"), 14, System.Windows.Media.Brushes.White, 1), new Point(x, y));
    }
}

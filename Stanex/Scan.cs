using System.Diagnostics;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Stanex;

/// <summary>
/// Looks at the desktop until it has settled, behind the black. After a start from shutdown, Explorer puts the desktop together over a few
/// seconds (the wallpaper, the icons, the taskbar's buttons) and startup apps open their windows; after waking from hibernation it is all
/// there at once. What is seen goes into the run's notes as numbers only, never names or pictures.
/// </summary>
static class Scan
{
    /// <summary>One look: how many parts, and the picture made coarse (the brightness of a grid of 32 by 20 cells).</summary>
    internal sealed record Look(int Icons, int Buttons, int Windows, byte[] Grid, int Texts = 0);

    /// <summary>
    /// The same parts three looks in a row, and a picture that hardly changed between the last two: a few busy places, such as a blinking
    /// cursor, a clock or a video, don't count (at most 16 of the 640 cells may change).
    /// </summary>
    internal static bool Settled(IReadOnlyList<Look> looks)
    {
        if (looks.Count < 3) return false;
        var (a, b, c) = (looks[^3], looks[^2], looks[^1]);
        return (a.Icons, a.Buttons, a.Windows) == (b.Icons, b.Buttons, b.Windows) && (b.Icons, b.Buttons, b.Windows) == (c.Icons, c.Buttons, c.Windows) && Busy(b, c) <= 16;
    }

    /// <summary>How many cells changed noticeably.</summary>
    internal static int Busy(Look a, Look b) => a.Grid.Length != b.Grid.Length ? int.MaxValue : a.Grid.Zip(b.Grid).Count(p => Math.Abs(p.First - p.Second) > 10);

    /// <summary>The largest change of one cell's brightness, 0 to 255.</summary>
    internal static int Change(Look a, Look b) => a.Grid.Zip(b.Grid).Select(p => Math.Abs(p.First - p.Second)).DefaultIfEmpty(255).Max();

    internal static byte[] GridOf(BitmapSource picture)
    {
        var bgra = picture.Format == PixelFormats.Bgra32 || picture.Format == PixelFormats.Bgr32 || picture.Format == PixelFormats.Pbgra32 ? picture : new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        int width = bgra.PixelWidth, height = bgra.PixelHeight;
        var pixels = new byte[width * height * 4];
        bgra.CopyPixels(pixels, width * 4, 0);
        var grid = new byte[32 * 20];
        for (int cell = 0; cell < grid.Length; cell++)
        {
            int x0 = cell % 32 * width / 32, y0 = cell / 32 * height / 20, x1 = (cell % 32 + 1) * width / 32, y1 = (cell / 32 + 1) * height / 20;
            long sum = 0, count = 0;
            for (int y = y0; y < y1; y += 4)
                for (int x = x0; x < x1; x += 4)
                {
                    int i = (y * width + x) * 4;
                    sum += (pixels[i] * 29 + pixels[i + 1] * 150 + pixels[i + 2] * 77) >> 8;
                    count++;
                }
            grid[cell] = (byte)(count == 0 ? 0 : sum / count);
        }
        return grid;
    }

    /// <summary>Looks every 0.25 s until it has settled, or for so long at most. The last picture and parts are the ones built.</summary>
    public static async Task<Desk> UntilSettled(double scale, TimeSpan most, StringBuilder notes)
    {
        var looks = new List<Look>();
        var clock = Stopwatch.StartNew();
        for (; ; )
        {
            // Off the window's thread: asked from there, UI Automation found none of the taskbar's buttons (seen on 2026-12-22).
            var picture = await Task.Run(Screen.Picture);
            var (icons, buttons, windows) = await Task.Run(Screen.Count);
            var look = new Look(icons, buttons, windows, GridOf(picture));
            notes.AppendLine($"  look at {clock.ElapsedMilliseconds} ms: {look.Icons} icons, {look.Buttons} taskbar buttons, {look.Windows} windows, {(looks.Count == 0 ? "first picture" : $"{Busy(looks[^1], look)} of 640 places changed")}");
            looks.Add(look);
            if (Settled(looks) || clock.Elapsed >= most)
            {
                notes.AppendLine(Settled(looks) ? $"  settled after {clock.ElapsedMilliseconds} ms" : $"  built without settling, after {clock.ElapsedMilliseconds} ms");
                // Now each window's own picture and its parts, once.
                var desk = await Task.Run(() => Screen.Read(picture, scale));
                notes.AppendLine($"  read at {clock.ElapsedMilliseconds} ms: {desk.Windows.Count} windows to build ({desk.Windows.Count(w => w.Picture is not null)} pictured), {desk.Windows.Sum(w => w.Panes.Count)} panes, {desk.Windows.Sum(w => w.Texts.Count)} texts, {desk.Windows.Sum(w => w.Icons.Count)} icons in them; {desk.Icons.Count} desktop icons seen, {desk.Buttons.Count} taskbar buttons, wallpaper {(desk.Wallpaper is null ? "not found" : "found")}");
                return desk;
            }
            await Task.Delay(250);
        }
    }
}

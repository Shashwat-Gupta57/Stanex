using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Stanex;

/// <summary>What is on the main screen now: its pictures (only in memory, never saved) and its parts.</summary>
static class Screen
{
    public static Rect Main => new(0, 0, GetSystemMetrics(0 /* width */), GetSystemMetrics(1 /* height */));

    /// <summary>The main screen as it is, without Stanex's own cover, which is left out of pictures.</summary>
    public static BitmapSource Picture()
    {
        var main = Main;
        int width = (int)main.Width, height = (int)main.Height;
        nint screen = GetDC(0), memory = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, width, height);
        try
        {
            nint old = SelectObject(memory, bitmap);
            BitBlt(memory, 0, 0, width, height, screen, 0, 0, 0x00CC0020 /* copy */ | 0x40000000 /* with layered windows */);
            SelectObject(memory, old);
            return Frozen(Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()));
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    /// <summary>How many parts there are, quickly: for looking until the desktop has settled.</summary>
    public static (int Icons, int Buttons, int Windows) Count()
    {
        nint bar = FindWindowW("Shell_TrayWnd", null);
        return (DesktopIcons().Count, bar == 0 ? 0 : TaskbarButtons(bar).Count, Windows(bar).Count);
    }

    /// <summary>Everything the agents build, once the desktop has settled. Takes about a second: windows are pictured and read all at once.</summary>
    public static Desk Read(BitmapSource picture, double scale)
    {
        var main = Main;
        nint bar = FindWindowW("Shell_TrayWnd", null);
        Rect? taskbar = bar != 0 && GetWindowRect(bar, out var r) ? new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : null;
        var buttons = bar == 0 ? [] : TaskbarButtons(bar);
        var listed = Windows(bar);
        // One that can hardly be seen isn't built: nobody would see it being built.
        var shown = listed.Where((w, i) => Shapes.Covered(w.Box, [.. listed.Take(i).Select(a => a.Box), .. taskbar is { } t ? new[] { t } : []]) < .9).ToList();
        // Each window: its panes as UI Automation tells, its picture, then its writing and icons found in that picture.
        var reading = shown.Select(w => Task.Run(() =>
        {
            var panes = Inside(w.Handle, w.Box);
            var own = PictureOf(w.Handle, w.Box);
            var source = own ?? Cut(picture, w.Box);
            if (source is null) return (panes, own, new List<Part>(), new List<Part>());
            var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
            bgra.CopyPixels(pixels, bgra.PixelWidth * 4, 0);
            Rect Local(Rect r) => new(r.X - w.Box.X, r.Y - w.Box.Y, r.Width, r.Height);
            Part OnScreen(Part p) => p with { Box = new(p.Box.X + w.Box.X, p.Box.Y + w.Box.Y, p.Box.Width, p.Box.Height) };
            var (texts, icons) = Shapes.Ink(pixels, bgra.PixelWidth, bgra.PixelHeight, [.. panes.Select(Local)], scale);
            return (panes, own, texts.Select(OnScreen).ToList(), icons.Select(OnScreen).ToList());
        })).ToArray();
        Task.WaitAll(reading, 2500);
        var windows = shown.Select((w, i) => reading[i].IsCompletedSuccessfully && reading[i].Result is var (panes, own, texts, icons)
            ? new DeskWindow(w.Handle, w.Box, w.Title, own, panes, texts, icons)
            : new DeskWindow(w.Handle, w.Box, w.Title, null, [], [], [])).ToList();
        // Icons that are seen; those under windows stay under them.
        var above = listed.Select(w => w.Box).Concat(taskbar is { } bar2 ? [bar2] : []).ToList();
        var icons = DesktopIcons().Where(i => Shapes.Covered(i.Box, above) < .5).ToList();
        return new(main, picture, Wallpaper(main), taskbar, buttons, icons, windows, scale);
    }

    // ---- the taskbar and the desktop

    static List<Rect> TaskbarButtons(nint bar)
    {
        // Windows 11's taskbar shares its buttons only some of the time (seen on 2026-12-22, also to PowerShell); without them it is built as one piece.
        return Ask(() => AutomationElement.FromHandle(bar).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
            .Cast<AutomationElement>().Select(b => b.Current.BoundingRectangle).Where(b => !b.IsEmpty && b.Width >= 16 && b.Height >= 16).Distinct().Take(40).ToList()) ?? [];
    }

    /// <summary>The icons on the desktop, which is a list in Explorer's window behind everything.</summary>
    static List<DeskIcon> DesktopIcons()
    {
        nint list = 0;
        for (nint top = 0; list == 0 && (top = FindWindowExW(0, top, null, null)) != 0;)
        {
            nint view = FindWindowExW(top, 0, "SHELLDLL_DefView", null);
            if (view != 0) list = FindWindowExW(view, 0, "SysListView32", null);
        }
        if (list == 0) return [];
        return Ask(() => AutomationElement.FromHandle(list).FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem))
            .Cast<AutomationElement>().Select(i => new DeskIcon(i.Current.BoundingRectangle, i.Current.Name)).Where(i => !i.Box.IsEmpty).Take(500).ToList()) ?? []; // all of them: 80 left out a full desktop's last column (seen on 2026-12-23)
    }

    /// <summary>Windows' own copy of the wallpaper, made to fill the screen as "Fill" does. Null when there is none.</summary>
    static BitmapSource? Wallpaper(Rect main)
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(File.ReadAllBytes(file));
            image.EndInit();
            double fill = Math.Max(main.Width / image.PixelWidth, main.Height / image.PixelHeight);
            var visual = new DrawingVisual();
            using (var g = visual.RenderOpen())
                g.DrawImage(image, new Rect((main.Width - image.PixelWidth * fill) / 2, (main.Height - image.PixelHeight * fill) / 2, image.PixelWidth * fill, image.PixelHeight * fill));
            var filled = new RenderTargetBitmap((int)main.Width, (int)main.Height, 96, 96, PixelFormats.Pbgra32);
            filled.Render(visual);
            return Frozen(filled);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException) { return null; }
    }

    // ---- windows

    /// <summary>Windows that can be seen, from the top one down, as the window manager draws them (without their shadow); never Stanex's own.</summary>
    [DllImport("user32")] static extern bool GetWindowDisplayAffinity(nint window, out uint affinity);

    static List<(nint Handle, Rect Box, string Title)> Windows(nint taskbar)
    {
        var found = new List<(nint, Rect, string)>();
        int self = Environment.ProcessId;
        EnumWindows((window, _) =>
        {
            if (window == taskbar || !IsWindowVisible(window) || IsIconic(window)) return true;
            GetWindowThreadProcessId(window, out int owner);
            if (owner == self) return true; // its own black cover would hide everything (seen on 2026-12-22)
            if (GetWindowDisplayAffinity(window, out uint affinity) && affinity != 0) return true; // not in pictures of the screen, such as Dyna's covers
            if (DwmGetWindowAttribute(window, 14 /* cloaked */, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            if ((GetWindowLongW(window, -20) & 0x80 /* tool window */) != 0) return true;
            var title = new StringBuilder(256);
            if (GetWindowTextW(window, title, title.Capacity) == 0) return true;
            if (DwmGetWindowAttribute(window, 9 /* frame bounds */, out RECT r, Marshal.SizeOf<RECT>()) != 0 || r.Right - r.Left < 60 || r.Bottom - r.Top < 40) return true;
            if (title.ToString() is "Program Manager") return true; // the desktop itself
            found.Add((window, new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top), title.ToString()));
            return true;
        }, 0);
        return found;
    }

    /// <summary>A window's own picture, also where others cover it, as it is drawn (the window manager draws it for us). Only in memory.</summary>
    static BitmapSource? PictureOf(nint window, Rect frame)
    {
        if (!GetWindowRect(window, out var whole)) return null;
        int width = whole.Right - whole.Left, height = whole.Bottom - whole.Top;
        if (width <= 0 || height <= 0) return null;
        nint screen = GetDC(0), memory = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, width, height);
        try
        {
            nint old = SelectObject(memory, bitmap);
            bool drawn = PrintWindow(window, memory, 2 /* also what the graphics card draws */);
            SelectObject(memory, old);
            if (!drawn) return null;
            var all = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            // Without the invisible edges Windows keeps around a window for resizing.
            var inner = new Int32Rect((int)frame.X - whole.Left, (int)frame.Y - whole.Top, (int)frame.Width, (int)frame.Height);
            if (inner.X < 0 || inner.Y < 0 || inner.X + inner.Width > width || inner.Y + inner.Height > height) return null;
            var cut = new CroppedBitmap(all, inner);
            return IsBlank(cut) ? null : Frozen(cut);
        }
        catch (Exception e) when (e is ArgumentException or COMException or OutOfMemoryException) { return null; }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    /// <summary>Part of the screen's picture, for a window that doesn't draw for others.</summary>
    static BitmapSource? Cut(BitmapSource picture, Rect box)
    {
        var inside = Rect.Intersect(box, new Rect(0, 0, picture.PixelWidth, picture.PixelHeight));
        return inside.IsEmpty || inside.Width < 1 || inside.Height < 1 ? null : Frozen(new CroppedBitmap(picture, new Int32Rect((int)inside.X, (int)inside.Y, (int)inside.Width, (int)inside.Height)));
    }

    /// <summary>Some windows don't draw for others: all one colour.</summary>
    static bool IsBlank(BitmapSource picture)
    {
        var grid = Scan.GridOf(picture);
        return grid.Max() - grid.Min() < 3;
    }

    static readonly System.Windows.Automation.Condition parts = new OrCondition([.. new[] { ControlType.Pane, ControlType.Group, ControlType.ToolBar, ControlType.List, ControlType.Tree, ControlType.Document, ControlType.Tab, ControlType.StatusBar, ControlType.MenuBar, ControlType.Edit }
        .Select(t => new PropertyCondition(AutomationElement.ControlTypeProperty, t))]);

    /// <summary>A window's large panes, as UI Automation tells (its writing and icons are found in its picture).</summary>
    static List<Rect> Inside(nint window, Rect box)
    {
        var all = Ask(() =>
        {
            var cache = new CacheRequest();
            foreach (var property in new[] { AutomationElement.BoundingRectangleProperty, AutomationElement.IsOffscreenProperty }) cache.Add(property);
            using (cache.Activate())
                return AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, parts).Cast<AutomationElement>()
                    .Select(e => (Box: e.Cached.BoundingRectangle, e.Cached.IsOffscreen))
                    .Where(e => !e.IsOffscreen && !e.Box.IsEmpty && box.Contains(e.Box)).Take(1500).Select(e => e.Box).ToList();
        });
        return all is null ? [] : Shapes.Panes(box, all);
    }

    static BitmapSource Frozen(BitmapSource picture)
    {
        picture.Freeze();
        return picture;
    }

    /// <summary>A program may be busy or closing: then there is nothing of it to build.</summary>
    static T? Ask<T>(Func<T> ask) where T : class
    {
        try { return ask(); }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException) { return null; }
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    delegate bool EachWindow(nint window, nint data);
    [DllImport("user32")] static extern bool EnumWindows(EachWindow each, nint data);
    [DllImport("user32")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] static extern bool IsIconic(nint window);
    [DllImport("user32")] static extern int GetWindowLongW(nint window, int index);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32")] static extern bool GetWindowRect(nint window, out RECT r);
    [DllImport("user32")] static extern bool PrintWindow(nint window, nint dc, uint flags);
    [DllImport("user32")] static extern int GetSystemMetrics(int index);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint window, StringBuilder text, int length);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string? type, string? title);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string? type, string? title);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint window, int attribute, out RECT value, int size);
    [DllImport("user32")] static extern nint GetDC(nint window);
    [DllImport("user32")] static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32")] static extern nint SelectObject(nint dc, nint thing);
    [DllImport("gdi32")] static extern bool BitBlt(nint to, int x, int y, int width, int height, nint from, int fromX, int fromY, uint how);
    [DllImport("gdi32")] static extern bool DeleteObject(nint thing);
    [DllImport("gdi32")] static extern bool DeleteDC(nint dc);
}

using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Stanex;

/// <summary>What is on the main screen now: its picture (only in memory, never saved) and its parts.</summary>
static class Screen
{
    public static Rect Main => new(0, 0, GetSystemMetrics(0 /* width */), GetSystemMetrics(1 /* height */));

    /// <summary>The main screen as it is, before Stanex covers it.</summary>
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
            var picture = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            picture.Freeze();
            return picture;
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    /// <summary>The parts of the desktop, as the agents will build them.</summary>
    public static Desk Read(double scale)
    {
        var main = Main;
        nint bar = FindWindowW("Shell_TrayWnd", null);
        Rect? taskbar = bar != 0 && GetWindowRect(bar, out var r) ? new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : null;
        List<Rect> Buttons() => taskbar is null ? [] : Ask(() => AutomationElement.FromHandle(bar).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
            .Cast<AutomationElement>().Select(b => b.Current.BoundingRectangle).Where(b => !b.IsEmpty && b.Width >= 16 && b.Height >= 16).Distinct().Take(40).ToList()) ?? [];
        var buttons = Buttons();
        // The taskbar's parts are made by Windows on the first question, and may come back empty then (seen on 2026-12-22).
        if (buttons.Count == 0) { Thread.Sleep(150); buttons = Buttons(); }
        return new(main, taskbar, buttons, Icons(), Windows(bar), Math.Round(32 * scale));
    }

    /// <summary>The icons on the desktop, which is a list in Explorer's window behind everything.</summary>
    static List<(Rect, string)> Icons()
    {
        nint list = 0;
        for (nint top = 0; list == 0 && (top = FindWindowExW(0, top, null, null)) != 0;)
        {
            nint view = FindWindowExW(top, 0, "SHELLDLL_DefView", null);
            if (view != 0) list = FindWindowExW(view, 0, "SysListView32", null);
        }
        if (list == 0) return [];
        return Ask(() => AutomationElement.FromHandle(list).FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem))
            .Cast<AutomationElement>().Select(i => (i.Current.BoundingRectangle, i.Current.Name)).Where(i => !i.BoundingRectangle.IsEmpty).Take(60).ToList()) ?? [];
    }

    /// <summary>Windows that can be seen, from the top one down, as the window manager draws them (without their shadow).</summary>
    static List<(Rect, string)> Windows(nint taskbar)
    {
        var found = new List<(Rect, string)>();
        EnumWindows((window, _) =>
        {
            if (window == taskbar || !IsWindowVisible(window) || IsIconic(window)) return true;
            if (DwmGetWindowAttribute(window, 14 /* cloaked */, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            if ((GetWindowLongW(window, -20) & 0x80 /* tool window */) != 0) return true;
            var title = new StringBuilder(256);
            if (GetWindowTextW(window, title, title.Capacity) == 0) return true;
            if (DwmGetWindowAttribute(window, 9 /* frame bounds */, out RECT r, Marshal.SizeOf<RECT>()) != 0 || r.Right - r.Left < 60 || r.Bottom - r.Top < 40) return true;
            if (title.ToString() is "Program Manager") return true; // the desktop itself
            found.Add((new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top), title.ToString()));
            return true;
        }, 0);
        return found;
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
    [DllImport("user32")] static extern bool GetWindowRect(nint window, out RECT r);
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

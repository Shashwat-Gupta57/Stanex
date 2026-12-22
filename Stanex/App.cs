using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace Stanex;

/// <summary>
/// Stanex, the startup animations executor. --start (from its task): plays once after a real power-on. --try, or opening it: plays now
/// (and installs it first, if it isn't). --install / --quiet-install, --uninstall.
/// </summary>
static class App
{
    [STAThread]
    static int Main(string[] arguments)
    {
        string mode = arguments.FirstOrDefault() ?? "";
        try
        {
            switch (mode)
            {
                case "--install" or "--quiet-install":
                    Installer.Install();
                    return 0;
                case "--uninstall":
                    Installer.Uninstall();
                    return 0;
                case "--start":
                    if (Boot.ToPlay() is not { } start) return 0; // not a power-on, or played already
                    Boot.Played(start);
                    Play(waitForDesktop: true);
                    return 0;
                default:
                    if (mode != "--try" && !Installer.IsInstalled) Installer.Install();
                    Play(waitForDesktop: false);
                    return 0;
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.IO.IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine(e.Message); // for whoever installs it, such as Dyna
            if (mode is not ("--quiet-install" or "--start" or "--uninstall")) MessageBox.Show($"Stanex: {e.Message}", "Stanex", MessageBoxButton.OK, MessageBoxImage.Warning);
            return 1;
        }
    }

    static void Play(bool waitForDesktop)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            double scale = GetDpiForSystem() / 96.0;
            var screen = Screen.Main;
            // Black at once, so the desktop isn't seen before it is built; it is left out of the picture taken under it.
            var tour = new Tour(screen, scale);
            tour.Show();
            tour.Activate(); // for Esc
            await Task.Delay(150);
            if (waitForDesktop) await Ready();
            await tour.Play(Screen.Picture(), Plan.Of(Screen.Read(scale)));
            app.Shutdown();
        };
        app.Run();
    }

    /// <summary>Signed in (waking from hibernation shows the lock screen first) and Explorer has its taskbar and desktop, then a moment more.</summary>
    static async Task Ready()
    {
        var until = DateTime.UtcNow.AddMinutes(30);
        while (DateTime.UtcNow < until && !(IsUnlocked() && FindWindowW("Shell_TrayWnd", null) != 0 && FindWindowW("Progman", null) != 0)) await Task.Delay(250);
        await Task.Delay(1200); // the wallpaper and the icons come a little after the taskbar
    }

    /// <summary>The keyboard goes to this user's desktop, not to the sign-in screen.</summary>
    static bool IsUnlocked()
    {
        nint desktop = OpenInputDesktop(0, false, 0x0100 /* switch */);
        if (desktop == 0) return false;
        try
        {
            var name = new StringBuilder(64);
            return GetUserObjectInformationW(desktop, 2 /* name */, name, name.Capacity * 2, out _) && name.ToString() == "Default";
        }
        finally { CloseDesktop(desktop); }
    }

    [DllImport("user32")] static extern uint GetDpiForSystem();
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string? type, string? title);
    [DllImport("user32")] static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32")] static extern bool CloseDesktop(nint desktop);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformationW(nint thing, int index, StringBuilder info, int length, out int needed);
}

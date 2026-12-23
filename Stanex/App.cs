using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace Stanex;

/// <summary>
/// Stanex, the startup animations executor. --start (from its task): plays once after a real power-on. --try, or opening it: plays now
/// (and installs it first, if it isn't). --install / --quiet-install, --uninstall. --shell-on / --shell-off: Stanex starts in place of
/// Explorer at sign-in (--shell), shows its black, and starts Explorer; for a start from shutdown without the desktop seen first. --diagnose: looks at the desktop as a start would, and
/// writes what it saw. Each run leaves its notes in %LOCALAPPDATA%\Stanex\last-run.txt: numbers only, never names or pictures.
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
                    if (ToPlay() is not { } start) return 0;
                    Play(waitForDesktop: true, $"start {start}");
                    return 0;
                case "--shell":
                    // Windows started Stanex in place of Explorer: Explorer starts whatever happens, once the black is up if it plays.
                    try
                    {
                        if (ToPlay() is { } first) Play(waitForDesktop: true, $"start {first}, as the shell", whenCovered: StartExplorer);
                    }
                    finally { StartExplorer(); }
                    return 0;
                case "--shell-on":
                    Installer.ShellOn();
                    Console.WriteLine("Stanex now starts before Explorer at your sign-in. Undo with --shell-off.");
                    return 0;
                case "--shell-off":
                    Installer.TurnShellOff();
                    Console.WriteLine("Explorer starts by itself again at your sign-in.");
                    return 0;
                case "--diagnose":
                    Diagnose();
                    return 0;
                default:
                    if (mode != "--try" && !Installer.IsInstalled) Installer.Install();
                    Play(waitForDesktop: false, "try");
                    return 0;
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.IO.IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine(e.Message); // for whoever installs it, such as Dyna
            if (mode is not ("--quiet-install" or "--start" or "--uninstall" or "--shell")) MessageBox.Show($"Stanex: {e.Message}", "Stanex", MessageBoxButton.OK, MessageBoxImage.Warning);
            return 1;
        }
    }

    static Mutex? playing;
    static EventWaitHandle? covering;
    static bool explorerStarted;

    /// <summary>The start to play now, marked as played; one Stanex at a time, as both the shell and the task can start it at sign-in.</summary>
    static long? ToPlay()
    {
        if (!SystemParameters.ClientAreaAnimation) return null; // Windows' animation effects are off
        playing = new Mutex(true, @"Local\Stanex.Playing", out bool mine);
        if (!mine) return null;
        if (Boot.ToPlay() is not { } start) return null; // not a power-on, or played already
        Boot.Played(start);
        return start;
    }

    static void StartExplorer()
    {
        if (explorerStarted || FindWindowW("Shell_TrayWnd", null) != 0) return;
        explorerStarted = true;
        Installer.StartExplorer(() => FindWindowW("Shell_TrayWnd", null) != 0);
    }

    static readonly string Notes = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Boot.State)!, "last-run.txt");

    static void Play(bool waitForDesktop, string why, Action? whenCovered = null)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            var notes = new StringBuilder($"Stanex {typeof(App).Assembly.GetName().Version?.ToString(3)}, {why}, {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double scale = GetDpiForSystem() / 96.0;
            var screen = Screen.Main;
            // Black at once, so the desktop isn't seen before it is built; it is left out of the pictures taken under it.
            var tour = new Tour(screen, scale);
            tour.Show();
            tour.Activate(); // for Esc
            await Task.Delay(150);
            // Dyna keeps the screen black after waking from hibernation until this is set, so that the desktop isn't seen in between.
            covering = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\Stanex.Covering");
            covering.Set();
            if (whenCovered is not null) await Task.Run(whenCovered);
            if (waitForDesktop)
            {
                await Ready(notes, clock);
                if (!IsUnlocked())
                {
                    // Nobody signed in for half an hour: there would only be the sign-in screen to picture.
                    notes.AppendLine("  nobody signed in, so nothing was built");
                    Write(notes);
                    tour.Close();
                    app.Shutdown();
                    return;
                }
                tour.Activate(); // made while the sign-in screen had the keyboard
            }
            var desk = await Scan.UntilSettled(scale, waitForDesktop ? TimeSpan.FromSeconds(12) : TimeSpan.Zero, notes);
            Write(notes);
            long building = clock.ElapsedMilliseconds;
            await tour.Play(desk);
            notes.AppendLine($"built in {(clock.ElapsedMilliseconds - building) / 1000.0:0.0} s{(tour.WasSkipped ? ", skipped" : "")} ({tour.Smoothness}); {clock.ElapsedMilliseconds / 1000.0:0.0} s in all");
            Write(notes);
            app.Shutdown();
        };
        app.Run();
    }

    /// <summary>Looks at the desktop as a start would, without showing anything, and writes what it saw (also to the console).</summary>
    static void Diagnose()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            var notes = new StringBuilder($"Stanex {typeof(App).Assembly.GetName().Version?.ToString(3)}, diagnose, {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
            notes.AppendLine($"  newest start of Windows: {(Boot.Newest() is { } start ? $"record {start.Record} at {start.At.ToLocalTime():yyyy-MM-dd HH:mm:ss}" : "none in the log")}; to be played now: {(Boot.ToPlay() is { } record ? record : "no")}");
            notes.AppendLine($"  installed: {Installer.IsInstalled}; before Explorer (--shell-on): {Installer.IsShell}; signed in and unlocked: {IsUnlocked()}; scale {GetDpiForSystem() / 96.0:0.00}");
            await Scan.UntilSettled(GetDpiForSystem() / 96.0, TimeSpan.FromSeconds(4), notes);
            var file = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Notes)!, "diagnose.txt");
            Write(notes, file);
            Console.Write(notes);
            Console.WriteLine($"written to {file}");
            app.Shutdown();
        };
        app.Run();
    }

    static void Write(StringBuilder notes, string? file = null)
    {
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Notes)!);
            System.IO.File.WriteAllText(file ?? Notes, notes.ToString());
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Signed in (waking from hibernation shows the lock screen first) and Explorer has its taskbar and desktop. Then the scan waits until it has settled.</summary>
    static async Task Ready(StringBuilder notes, System.Diagnostics.Stopwatch clock)
    {
        var until = DateTime.UtcNow.AddMinutes(30);
        while (DateTime.UtcNow < until && !IsUnlocked()) await Task.Delay(250);
        notes.AppendLine($"  signed in after {clock.ElapsedMilliseconds / 1000.0:0.0} s");
        while (DateTime.UtcNow < until && !(FindWindowW("Shell_TrayWnd", null) != 0 && FindWindowW("Progman", null) != 0)) await Task.Delay(250);
        notes.AppendLine($"  taskbar and desktop there after {clock.ElapsedMilliseconds / 1000.0:0.0} s");
    }

    /// <summary>
    /// Signed in and unlocked: Windows says the session isn't locked, and the keyboard goes to this user's desktop. The desktop alone isn't
    /// enough: the lock screen's picture is shown on it too, so Stanex once built while it was still up (seen on 2026-12-23).
    /// </summary>
    static bool IsUnlocked() => !Locked() && InputOnDefault();

    /// <summary>The session's lock state, as Windows keeps it (WTSSessionInfoEx; its flags: 0 locked, 1 unlocked). Unknown counts as locked.</summary>
    static bool Locked()
    {
        if (!WTSQuerySessionInformationW(0, -1 /* this session */, 25 /* WTSSessionInfoEx */, out nint info, out int bytes)) return true;
        try { return bytes < 20 || Marshal.ReadInt32(info, 16 /* Level, then 8-aligned: SessionId, SessionState, SessionFlags */) != 1; }
        finally { WTSFreeMemory(info); }
    }

    static bool InputOnDefault()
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
    [DllImport("wtsapi32", CharSet = CharSet.Unicode)] static extern bool WTSQuerySessionInformationW(nint server, int session, int what, out nint info, out int bytes);
    [DllImport("wtsapi32")] static extern void WTSFreeMemory(nint memory);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string? type, string? title);
    [DllImport("user32")] static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32")] static extern bool CloseDesktop(nint desktop);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformationW(nint thing, int index, StringBuilder info, int length, out int needed);
}

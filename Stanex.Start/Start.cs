using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Stanex;

/// <summary>
/// Black over the screen at once, and then everything else behind it. --shell: Windows starts this in place of Explorer at sign-in, so it also starts
/// Explorer, whatever happens. --start: after waking from hibernation, from Dyna or the task. Stanex.exe is started if there is a power-on to play,
/// and says when it draws; then this ends. Stays above all that opens meanwhile, such as Explorer's taskbar.
/// </summary>
static unsafe class Start
{
    const string Winlogon = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon";
    const uint Quit = 0x0400 /* WM_USER */;
    static nint cover;
    static readonly ManualResetEvent escape = new(false);

    static int Main(string[] arguments)
    {
        bool shell = arguments is ["--shell", ..];
        SetPriorityClass(-1, 0x80 /* high: for a moment, while all of Windows starts */);
        var unthrottled = (Version: 1, Mask: 1, State: 0);
        SetProcessInformation(-1, 4 /* power throttling */, &unthrottled, 12);
        using var playing = new Mutex(true, @"Local\Stanex.Playing", out bool mine);
        // At a sign-in there is nothing to be seen yet, so black comes before looking. Otherwise somebody may be working.
        long? found = null;
        if (mine && !shell && (found = ToPlay()) is null || !mine && !shell) return 0;
        if (mine) Cover();
        double covered = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
        Exception? problem = null;
        var explorer = new Thread(() => { if (shell) StartExplorer(); });
        explorer.Start();
        var work = new Thread(() =>
        {
            try { if (mine && (found ?? ToPlay()) is { } play) Play(play, shell, covered); }
            catch (Exception e) { problem = e; } // whatever it is, the desktop is given back
            finally { if (cover != 0) PostMessageW(cover, Quit, 0, 0); }
        });
        work.Start();
        if (cover != 0) while (GetMessageW(out var message, 0, 0, 0) > 0) DispatchMessageW(&message);
        work.Join();
        explorer.Join();
        return problem is null ? 0 : 1;
    }

    static long? ToPlay()
    {
        int moves = 1;
        SystemParametersInfoW(0x1042 /* animations in windows */, 0, &moves, 0);
        return moves == 0 ? null : Boot.ToPlay();
    }

    static void Play(long start, bool shell, double covered)
    {
        // Dyna keeps its own black after hibernation until this is set.
        using var covering = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\Stanex.Covering");
        covering.Set();
        using var draws = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\Stanex.Draws");
        Boot.Played(start);
        using var stanex = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Stanex.exe"), $"--play {start} {(shell ? "shell" : "task")} {covered:0}") { UseShellExecute = false })!;
        using var ended = new ManualResetEvent(false) { SafeWaitHandle = new(stanex.Handle, ownsHandle: false) };
        // After hibernation it waits until somebody signs in, half an hour at most. At a sign-in somebody has, so if nothing comes, something is wrong.
        if (WaitHandle.WaitAny([draws, ended, escape], shell ? TimeSpan.FromSeconds(45) : TimeSpan.FromMinutes(31)) is WaitHandle.WaitTimeout or 2) stanex.Kill();
    }

    /// <summary>
    /// Explorer starts as the shell only when it is the shell Windows names, so the value is set aside while it starts, and put back once the
    /// taskbar is there. Should this fail in between, the next sign-in simply starts Explorer.
    /// </summary>
    static void StartExplorer()
    {
        if (IsTaskbarThere()) return;
        using var key = Registry.CurrentUser.OpenSubKey(Winlogon, writable: true);
        var own = key?.GetValue("Shell") as string;
        if (own?.Contains("Stanex", StringComparison.OrdinalIgnoreCase) != true) own = null;
        if (own is not null) key!.DeleteValue("Shell");
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false })?.Dispose();
        if (own is null) return;
        for (int i = 0; i < 300 && !IsTaskbarThere(); i++) Thread.Sleep(100);
        key!.SetValue("Shell", own);
    }

    static bool IsTaskbarThere() => FindWindowW("Shell_TrayWnd", null) != 0;

    /// <summary>A plain window that Windows itself paints black. Returns when it is on the screen.</summary>
    static void Cover()
    {
        fixed (char* name = "StanexCover")
        {
            var type = new WindowClass { Size = (uint)sizeof(WindowClass), Handle = &OnMessage, Background = GetStockObject(4 /* black */), Name = name };
            RegisterClassExW(&type);
            cover = CreateWindowExW(0x08000088 /* never active, tool window, topmost */, name, null, 0x80000000 /* popup */, 0, 0, GetSystemMetrics(0), GetSystemMetrics(1), 0, 0, 0, 0);
        }
        if (cover == 0) return;
        int none = 1;
        DwmSetWindowAttribute(cover, 3 /* no transitions */, &none, 4);
        SetWindowDisplayAffinity(cover, 0x11 /* left out of pictures of the screen, so that Stanex can picture what is under it */);
        ShowWindow(cover, 8 /* without activating */);
        UpdateWindow(cover);
        SetWinEventHook(0x8002 /* shown */, 0x8004 /* order */, 0, &OnOther, 0, 0, 2 /* not its own */);
        SetTimer(cover, 1, 50, 0);
        RegisterHotKey(cover, 1, 0x4000 /* once */, 0x1B /* Esc, whoever has the keyboard */);
        DwmFlush();
    }

    [UnmanagedCallersOnly]
    static nint OnMessage(nint window, uint message, nint a, nint b)
    {
        switch (message)
        {
            case Quit: DestroyWindow(window); return 0;
            case 0x0002 /* destroyed */: PostQuitMessage(0); return 0;
            case 0x0010 /* close */: return 0; // Alt+F4
            case 0x0312 /* hot key */:
                ShowWindow(window, 0); // at once; the rest follows
                escape.Set();
                return 0;
            case 0x0020 /* cursor */: SetCursor(0); return 1;
            case 0x0113 /* timer */: Raise(); return 0;
            case 0x007E /* resolution */: SetWindowPos(window, -1, 0, 0, GetSystemMetrics(0), GetSystemMetrics(1), 0x0010); return 0;
            default: return DefWindowProcW(window, message, a, b);
        }
    }

    [UnmanagedCallersOnly]
    static void OnOther(nint hook, uint what, nint window, int part, int child, uint thread, uint time) => Raise();

    /// <summary>Another topmost window opens above this one.</summary>
    static void Raise()
    {
        if (GetWindow(cover, 3 /* above */) != 0) SetWindowPos(cover, -1, 0, 0, 0, 0, 0x0013 /* no move, no size, no activate */);
    }

    struct WindowClass { public uint Size, Style; public delegate* unmanaged<nint, uint, nint, nint, nint> Handle; public int ClassExtra, WindowExtra; public nint Instance, Icon, Cursor, Background; public char* Menu, Name; public nint SmallIcon; }
    struct Message { public nint Window; public uint What; public nint A, B; public uint Time; public int X, Y; }

    [DllImport("user32")] static extern ushort RegisterClassExW(WindowClass* type);
    [DllImport("user32")] static extern nint CreateWindowExW(uint extended, char* type, char* title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint any);
    [DllImport("user32")] static extern nint DefWindowProcW(nint window, uint message, nint a, nint b);
    [DllImport("user32")] static extern int GetMessageW(out Message message, nint window, uint from, uint to);
    [DllImport("user32")] static extern nint DispatchMessageW(Message* message);
    [DllImport("user32")] static extern bool PostMessageW(nint window, uint message, nint a, nint b);
    [DllImport("user32")] static extern void PostQuitMessage(int code);
    [DllImport("user32")] static extern bool DestroyWindow(nint window);
    [DllImport("user32")] static extern bool ShowWindow(nint window, int how);
    [DllImport("user32")] static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32")] static extern bool UpdateWindow(nint window);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32")] static extern nint GetWindow(nint window, uint which);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string type, string? title);
    [DllImport("user32")] static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    [DllImport("user32")] static extern nint SetWinEventHook(uint from, uint to, nint module, delegate* unmanaged<nint, uint, nint, int, int, uint, uint, void> called, uint process, uint thread, uint flags);
    [DllImport("user32")] static extern nint SetTimer(nint window, nint id, uint ms, nint called);
    [DllImport("user32")] static extern nint SetCursor(nint cursor);
    [DllImport("user32")] static extern int GetSystemMetrics(int which);
    [DllImport("user32")] static extern bool SystemParametersInfoW(uint what, uint number, int* value, uint flags);
    [DllImport("gdi32")] static extern nint GetStockObject(int which);
    [DllImport("dwmapi")] static extern int DwmFlush();
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint window, int attribute, int* value, int size);
    [DllImport("kernel32")] static extern bool SetPriorityClass(nint process, uint priority);
    [DllImport("kernel32")] static extern bool SetProcessInformation(nint process, int kind, void* value, int size);
}

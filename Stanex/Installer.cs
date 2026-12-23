using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace Stanex;

/// <summary>
/// Installs Stanex for this user only, without administrator rights: its exe in %LOCALAPPDATA%\Programs\Stanex, a task in Task Scheduler that
/// starts it when you sign in and when Windows writes a new start (waking from hibernation signs nobody in), and an entry in Apps.
/// </summary>
static class Installer
{
    const string Task = "Stanex", Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Stanex";
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Stanex");
    public static readonly string Exe = Path.Combine(Folder, "Stanex.exe");

    public static bool IsInstalled => File.Exists(Exe);

    // ---- shell mode: Stanex starts before Explorer at sign-in, so a start from shutdown is black before the desktop is seen

    const string Winlogon = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon";
    static string ShellCommand => $"\"{Exe}\" --shell";

    /// <summary>Whether this user's shell is Stanex (which starts Explorer at once).</summary>
    public static bool IsShell => Registry.CurrentUser.OpenSubKey(Winlogon)?.GetValue("Shell") is string shell && shell.Contains("Stanex", StringComparison.OrdinalIgnoreCase);

    /// <summary>Only for this user, and only if it is installed. Windows asks for no rights for it.</summary>
    public static void ShellOn()
    {
        File.Delete(ShellOffMark);
        if (!IsInstalled) Install();
        SetShell();
    }

    /// <summary>Explorer is this user's shell again, as Windows has it, also after updates.</summary>
    public static void TurnShellOff()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ShellOffMark)!);
        File.WriteAllText(ShellOffMark, "");
        ShellOff();
    }

    static void ShellOff()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Winlogon, writable: true);
        if (key?.GetValue("Shell") is string shell && shell.Contains("Stanex", StringComparison.OrdinalIgnoreCase)) key.DeleteValue("Shell");
    }

    /// <summary>
    /// Explorer starts as the shell only when it is the shell Windows names, so the value is set aside while it starts, and put back once the
    /// taskbar is there. Should Stanex fail in between, the next sign-in simply starts Explorer.
    /// </summary>
    public static void StartExplorer(Func<bool> taskbarThere)
    {
        bool wasShell = IsShell;
        if (wasShell) ShellOff();
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false })?.Dispose();
        if (!wasShell) return;
        var until = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < until && !taskbarThere()) Thread.Sleep(100);
        SetShell();
    }

    public static void Install()
    {
        Directory.CreateDirectory(Folder);
        if (!string.Equals(Environment.ProcessPath, Exe, StringComparison.OrdinalIgnoreCase)) File.Copy(Environment.ProcessPath!, Exe, overwrite: true);
        var xml = Path.Combine(Path.GetTempPath(), $"stanex-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(xml, TaskXml($@"{Environment.UserDomainName}\{Environment.UserName}", Exe), Encoding.Unicode);
            Run("schtasks.exe", $"/Create /TN {Task} /XML \"{xml}\" /F");
        }
        finally { File.Delete(xml); }
        using var entry = Registry.CurrentUser.CreateSubKey(Key);
        entry.SetValue("DisplayName", "Stanex");
        entry.SetValue("DisplayVersion", typeof(Installer).Assembly.GetName().Version?.ToString(3) ?? "");
        entry.SetValue("Publisher", "Shashwat Gupta");
        entry.SetValue("DisplayIcon", Exe);
        entry.SetValue("InstallLocation", Folder);
        entry.SetValue("UninstallString", $"\"{Exe}\" --uninstall");
        entry.SetValue("QuietUninstallString", $"\"{Exe}\" --uninstall");
        entry.SetValue("NoModify", 1);
        entry.SetValue("NoRepair", 1);
        entry.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024));
        // Before Explorer by default, or a start from shutdown shows the desktop for seconds before Task Scheduler starts Stanex; unless turned off.
        if (!File.Exists(ShellOffMark)) SetShell();
    }

    /// <summary>Remembers --shell-off, so that updates don't turn it on again.</summary>
    static string ShellOffMark => Path.Combine(Path.GetDirectoryName(Boot.State)!, "shell-off");

    static void SetShell()
    {
        using var key = Registry.CurrentUser.CreateSubKey(Winlogon);
        key.SetValue("Shell", ShellCommand);
    }

    /// <summary>Everything goes: the task, the entry, what it remembers, and its folder once it has ended.</summary>
    public static void Uninstall()
    {
        ShellOff(); // first: a shell that isn't there would leave the next sign-in black
        try { Run("schtasks.exe", $"/Delete /TN {Task} /F"); }
        catch (InvalidOperationException) { } // there was none
        Registry.CurrentUser.DeleteSubKeyTree(Key, throwOnMissingSubKey: false);
        try { Directory.Delete(Path.GetDirectoryName(Boot.State)!, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (Directory.Exists(Folder))
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"{Folder}\"") { CreateNoWindow = true, UseShellExecute = false })?.Dispose();
    }

    /// <summary>At sign-in, and at each new start in the log; only while you are signed in, never with more rights than yours.</summary>
    internal static string TaskXml(string user, string exe) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>Stanex: your desktop builds itself after a power-on.</Description></RegistrationInfo>
          <Triggers>
            <LogonTrigger><Enabled>true</Enabled><UserId>{SecurityElement.Escape(user)}</UserId></LogonTrigger>
            <EventTrigger><Enabled>true</Enabled><Subscription>{SecurityElement.Escape("<QueryList><Query Id=\"0\" Path=\"System\"><Select Path=\"System\">*[System[Provider[@Name='Microsoft-Windows-Kernel-Boot'] and EventID=27]]</Select></Query></QueryList>")}</Subscription></EventTrigger>
          </Triggers>
          <Principals><Principal id="Author"><UserId>{SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <StartWhenAvailable>false</StartWhenAvailable>
            <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
            <AllowStartOnDemand>true</AllowStartOnDemand>
            <Enabled>true</Enabled>
            <ExecutionTimeLimit>PT1H</ExecutionTimeLimit>
            <Priority>4</Priority>
          </Settings>
          <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>--start</Arguments></Exec></Actions>
        </Task>
        """;

    static void Run(string program, string arguments)
    {
        using var run = Process.Start(new ProcessStartInfo(program, arguments) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true })!;
        string problem = run.StandardError.ReadToEnd();
        run.WaitForExit();
        if (run.ExitCode != 0) throw new InvalidOperationException(problem.Trim().Length > 0 ? problem.Trim() : $"{program} failed ({run.ExitCode})");
    }
}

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
    }

    /// <summary>Everything goes: the task, the entry, what it remembers, and its folder once it has ended.</summary>
    public static void Uninstall()
    {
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

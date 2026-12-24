# stanex mind map. for AI, not people. at-sign after a name: line in its own file, or File:line. filled by ../Dyna/tools/CodeMap.cs (GONE => fix name)
legend: !=trap learnt the hard way. text: FEATURES.md. symbols: CODEMAP.md. run from this repo: dotnet run --file ../Dyna/tools/CodeMap.cs
modes App.Main@15 --start(task) --shell(winlogon) --try --diagnose --install/--quiet-install --uninstall --shell-on/off
flow App.Play@90 : Tour cover black -> App.Ready@163 -> Scan.UntilSettled@59 -> Screen.Read@47 -> Tour.Play@631 ; notes last-run.txt counts only
when Boot.Newest@17 Boot.Choose@32 Kernel-Boot 27 (0 cold 1 fast startup 2 hibernate), <3h, once per record Boot.Played@35 ; one at a time App.ToPlay@71 mutex
 !unlocked = WTS flag offset 16 (8-aligned) && input desktop Default, App.Locked@179 App.IsUnlocked@176. desktop alone true on lock screen => pictured lock screen as icons
black before desktop: hibernate = Dyna holds covers until event Local\Stanex.Covering ; fresh start = shell mode Installer.StartExplorer@55 Installer.SetShell@95 Installer.TurnShellOff@38 (task starts up to 10s late)
 !explorer is full shell only if winlogon Shell names it => value set aside while it starts. !uninstall must clear Shell first or next sign-in is black
read Screen.Windows@131 skips own process + capture-excluded windows (!own cover was built as a window). Screen.PictureOf@154 PrintWindow 2. Screen.DesktopIcons@91 (!cap 80 lost a column). taskbar buttons via UIA only sometimes
shapes Shapes.Ink@Desk:62 writing+icons from pixels, Shapes.Panes@Desk:28 Shapes.Covered@Desk:43 Shapes.Empty@Desk:149 Shapes.BackgroundDue@Desk:177
draw Tour@20 jobs+8 agents Tour.Work@663 Tour.PlanWindow@400 (patches over ink shrink = typing) Tour.PlanBackground@536 (none if no wallpaper visible) Tour.PlanIcons@600 Tour.PlanTaskbar@566 Tour.Finish@683 ; speed x2.6 after 9s Tour.Count@653
test exe directly with args: real | frames <dir> | exclude (!dotnet run drops args). release: bump csproj Version, tag vX.Y.Z ; Dyna updates it hourly

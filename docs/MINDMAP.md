# stanex mind map. for AI, not people. at-sign after a name: line in its own file, or File:line. filled by ../Dyna/tools/CodeMap.cs (GONE => fix name)
legend: !=trap learnt the hard way. text: FEATURES.md. symbols: CODEMAP.md. run from this repo: dotnet run --file ../Dyna/tools/CodeMap.cs
modes StanexStart.exe = Stanex.Start/Start.cs (AOT, black in 30 ms) --start(task, Dyna) --shell(winlogon) -> App.Main@15 --play ; App.Main --try --diagnose --install/--quiet-install --uninstall --shell-on/off
flow App.Play@63 : Tour cover black -> App.Ready@137 -> Scan.UntilSettled@59 -> Screen.Read@47 -> Tour.Play@631 ; notes last-run.txt counts only
when Boot.Newest@17 Boot.Choose@32 Kernel-Boot 27 (0 cold 1 fast startup 2 hibernate), <3h, once per record Boot.Played@35 ; one at a time: mutex in Start.Main@18
 !unlocked = WTS flag offset 16 (8-aligned) && input desktop Default, App.Locked@153 App.IsUnlocked@150. desktop alone true on lock screen => pictured lock screen as icons
black before desktop: Start.Cover@86 Start.Raise@124 (!explorer taskbar is topmost too, came above) until event Local\Stanex.Draws from App.Play. hibernate = Dyna holds covers until event Local\Stanex.Covering, Dyna 5.9.1 starts StanexStart itself (task 3s late). !Stanex.exe itself needs 0.5s to first pixel, seconds on battery: never let it be the first black
 !explorer is full shell only if winlogon Shell names it => value set aside while it starts. !uninstall must clear Shell first or next sign-in is black
read Screen.Windows@131 skips own process + capture-excluded windows (!own cover was built as a window). Screen.PictureOf@154 PrintWindow 2. Screen.DesktopIcons@91 (!cap 80 lost a column). taskbar buttons via UIA only sometimes
shapes Shapes.Ink@Desk:62 writing+icons from pixels, Shapes.Panes@Desk:28 Shapes.Covered@Desk:43 Shapes.Empty@Desk:149 Shapes.BackgroundDue@Desk:177
draw Tour@20 jobs+8 agents Tour.Work@663 Tour.PlanWindow@400 (patches over ink shrink = typing) Tour.PlanBackground@536 (none if no wallpaper visible) Tour.PlanIcons@600 Tour.PlanTaskbar@566 Tour.Finish@683 ; speed x2.6 after 9s Tour.Count@653
test exe directly with args: real | frames <dir> | exclude (!dotnet run drops args). publish needs MSVC (vswhere on PATH) for AOT, and only publish carries StanexStart. release: bump csproj Version, tag vX.Y.Z ; Dyna updates it hourly

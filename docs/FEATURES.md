# Stanex: how it works

Read with the code: `Stanex/` (the app), `Stanex.Tests/` (tests, and pictures of the tour on a painted desktop).

## The plan (`Plan.cs`)

- `Desk`: the main screen, the taskbar and its buttons, the desktop icons with names, and the windows from the top one down with
  titles, all in pixels; `TitleHeight` is 32 px at 100%.
- `Plan.Of(desk)` makes the `Layer`s, in the order they are built: phase 0 the wallpaper alone; phase 1 the taskbar, the windows from
  the bottom one up, the icons; phase 2 the taskbar's buttons and the windows' title bars.
- Each layer has a `Box` (where its selection rectangle is dragged) and `Shows` (the part of the screen it reveals): only what can be
  seen of it. The taskbar lies over everything, each window over those below it and over the icons, the wallpaper is what is left. So
  nothing appears before its time, a window that is wholly covered shows nothing, and together they show the whole screen once
  (tested).

## Reading the desktop (`Screen.cs`)

- `Picture()`: the main screen into memory (GDI, with layered windows), before Stanex covers it. Never saved.
- `Read(scale)`: windows by `EnumWindows` (visible, not minimised, not cloaked, not tool windows, with a title, not "Program
  Manager"), their outlines from DWM without shadows; the taskbar `Shell_TrayWnd` and its buttons by UI Automation (asked again after
  150 ms if empty: Windows 11's taskbar answers empty the first time, seen on 2026-12-22); the icons as list items of the
  `SysListView32` in `SHELLDLL_DefView`. About 100 ms on this PC.

## The tour (`Tour.cs`)

- A topmost black window over the main screen; the scene works in screen pixels, scaled to the window. The picture is shown through a
  clip (`shown`) that grows as layers are built.
- Eight agents (cursors in the colours of dev.talken.in's build) come in from the edges. One opens a right-click menu and picks
  "Add background", and the wallpaper wipes in. Then all of them take layers from a queue, phase by phase: fly there, drag out the
  selection rectangle with its size label, wipe the real picture in from the left (only what `Shows`). Icons after the first are
  pasted from a menu. Titles are typed into a field where the title bar can be seen, then wiped in. At the end they leave, and the
  window fades out over the live desktop.
- About 6–7 s on a desktop with two windows and four icons. No bar: it is a short animation. Esc skips.

## When it plays (`Boot.cs`, `Installer.cs`, `App.cs`)

- A real power-on is a start through Windows' boot manager: Kernel-Boot event 27 in the System log, type 0 (from shutdown), 1 (Fast
  Startup) or 2 (waking from hibernation). Waking from sleep writes none. `Boot.Choose`: the newest start, if it is newer than the one
  played last (`%LOCALAPPDATA%\Stanex\played.txt`) and less than 30 minutes old. It is marked as played before playing.
- `--install` (also when it is just opened): the exe goes to `%LOCALAPPDATA%\Programs\Stanex`, a task "Stanex" in Task Scheduler runs
  `--start` at this user's sign-in and at each new event 27 (waking from hibernation signs nobody in), only while signed in, with this
  user's rights; and an entry in Apps (`--uninstall` removes all, also what it remembers). No administrator rights.
- `--start`: if a start is to be played, black over the screen at once (left out of screen pictures, `SetWindowDisplayAffinity`), then
  wait until signed in (the input desktop is "Default") and Explorer has its taskbar and desktop, 1.2 s more, picture what is under the
  black, and build.

## Testing

- `dotnet run --project Stanex.Tests`: the plan's tests.
- `... -- real`: reads this PC's desktop and says only how many parts it has.
- `... -- frames <folder>`: plays the tour on a painted desktop in a window off the screen and saves pictures of it.

## Not yet

- Settings, other animations (Blueprint, Compile, Assemble), several monitors, an
  installer and updates, Dyna offering it.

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

## Testing

- `dotnet run --project Stanex.Tests`: the plan's tests.
- `... -- real`: reads this PC's desktop and says only how many parts it has.
- `... -- frames <folder>`: plays the tour on a painted desktop in a window off the screen and saves pictures of it.

## Not yet

- Playing by itself after a power-on (Task Scheduler at sign-in, reading the kind of start from the event log; staying in the
  background to notice a wake from hibernation), settings, other animations (Blueprint, Compile, Assemble), several monitors, an
  installer and updates, Dyna offering it.

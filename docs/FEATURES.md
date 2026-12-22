# Stanex: how it works

Read with the code: `Stanex/` (the app), `Stanex.Tests/` (tests, and pictures of the tour on a painted desktop).

## The plan (`Plan.cs`)

- `Desk`: the main screen, the taskbar and its buttons, the desktop icons with names, and the windows from the top one down with
  titles, all in pixels; `TitleHeight` is 32 px at 100%.
- `Plan.Of(desk)` makes the `Layer`s, in the order they are built: phase 0 the wallpaper alone; phase 1 the taskbar, the windows from
  the bottom one up, the icons; phase 2 the taskbar's buttons, the windows' title bars and the texts in the windows.
- Quick also on a full desktop: the first icon alone, the others a column at a time (each expands on its own, `Parts`), taskbar buttons
  four at a time (`Count`). 60 icons are 7 layers.
- Texts in a window (`Desk.Texts`): each becomes a `Text` layer the agents type in place; never two in one place, never in the title
  bar (the title is typed anyway); the window's own layer leaves their places.
- Each layer has a `Box` (where its selection rectangle is dragged) and `Shows` (the part of the screen it reveals): only what can be
  seen of it. The taskbar lies over everything, each window over those below it and over the icons, the wallpaper is what is left. So
  nothing appears before its time, a window that is wholly covered shows nothing, and together they show the whole screen once
  (tested).

## Reading the desktop (`Screen.cs`)

- `Picture()`: the main screen into memory (GDI, with layered windows), before Stanex covers it. Never saved.
- `Read(scale)`: windows by `EnumWindows` (visible, not minimised, not cloaked, not tool windows, with a title, not "Program
  Manager"), their outlines from DWM without shadows; the taskbar `Shell_TrayWnd` and its buttons by UI Automation (asked again after
  150 ms if empty: Windows 11's taskbar answers empty the first time, seen on 2026-12-22); the icons as list items of the
  `SysListView32` in `SHELLDLL_DefView`. About 100 ms on this PC. Windows 11's taskbar shares its buttons only some of the time (also to
  PowerShell); without them it is built as one piece.
- Texts (`withTexts`): labels, buttons, tabs, menu items, links and headers that are seen in each window, by UI Automation, all windows at
  once within 0.6 s together; at most 15 a window and 40 in all, from the top down. Only in memory; the notes count them, never their words.

## Scanning until settled (`Scan.cs`)

- Behind the black, every 0.4 s: a picture (made coarse: brightness of 32 × 20 cells) and the parts. Settled when the parts are the same three
  looks in a row and at most 16 of the 640 cells changed noticeably between the last two (a blinking cursor, a clock or a video don't count);
  at most 12 s after a power-on, at once for --try. Then the texts are read once. About 2.5 s on this PC with five windows open, as after
  waking from hibernation; after a start from shutdown it waits for Explorer to put the desktop together.
- Picture and parts are read off the window's thread.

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

## Notes of each run

- `%LOCALAPPDATA%\Stanex\last-run.txt`: version, why (start record or try), when it was signed in, when the taskbar and desktop were there,
  each look (counts only), when it settled, the layers by kind, how long the build took and whether it was skipped. Never names, words or
  pictures. `--diagnose` looks at the desktop now as a start would, without showing anything, and writes `diagnose.txt` (and to the console).
- After a power-on, it stays away when Windows' animation effects are off, and ends without building if nobody signs in within 30 minutes.

## Testing

- `dotnet run --project Stanex.Tests`: the plan's tests.
- `... -- real`: reads this PC's desktop and says only how many parts it has.
- `... -- frames <folder>`: plays the tour on a painted desktop in a window off the screen and saves pictures of it.
- `... -- exclude`: shows a small red square marked like the cover, for 0.4 s at the top left, and checks it is left out of the screen
  picture (it is: the cover never ends up in what is built).

## Not yet

- Settings, other animations (Blueprint, Compile, Assemble), several monitors, an
  installer and updates, Dyna offering it.

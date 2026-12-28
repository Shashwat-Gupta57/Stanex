# Stanex: how it works

Read with the code: `Stanex/` (the app), `Stanex.Tests/` (tests, and pictures of the tour on a painted desktop).

## What is built (`Desk.cs`)

- `Desk`: the main screen's picture, the wallpaper (if found), the taskbar and its buttons, the desktop icons, and the windows from the
  top one down, all in pixels. Each `DeskWindow` has its own picture, its panes, its writing and its icons (`Part`: box and the colour behind it).
- `Shapes.Ink`: writing and icons found in a window's own pixels, so every one is built, also the code in an editor (programs tell little
  of it). Each region (panes, then the window) has a main colour; what differs clearly is ink; ink on a row with gaps up to 6 px (scaled)
  joins, touching ink is one piece. 5 to 40 px tall (scaled): writing, or an icon when about square and at least 12 px; specks and pictures
  are left to the panes. At most 600 pieces of writing and 150 icons a window. `Shapes.Empty`: the largest part of the screen no window or
  the taskbar covers (grid of 32 × 20), for the background. Both tested.
- `Shapes.Panes`: of the parts UI Automation gives, the big ones (3% to 85% of the window), largest first, none mostly on top of one
  already taken, at most six. `Shapes.Covered`: how much of a box those above it cover (windows 90% covered are left out, desktop
  icons half covered too; all desktop icons are read, up to 500). `Shapes.BackgroundDue`: the wallpaper comes once half the windows are built. All tested.

## Reading the desktop (`Screen.cs`)

- `Picture()`: the main screen into memory (GDI), from under Stanex's black cover, which is left out of screen pictures. Never saved.
- `Count()`: how many icons, taskbar buttons and windows, quickly, for looking until settled.
- `Read(picture, scale)`: windows by `EnumWindows` (visible, not minimised, not cloaked, not tool windows, with a title, not "Program
  Manager", never Stanex's own), their outlines from DWM without shadows; then for all windows at once, within 1.5 s: each one's own picture
  by `PrintWindow` (so a window partly under another is still whole), its panes by UI Automation, and its writing and icons from that picture. The taskbar `Shell_TrayWnd` and its buttons (Windows 11 shares them only some of the time; without
  them the taskbar is built as one piece); the desktop icons from `SysListView32`; the wallpaper from Windows' own copy
  (`TranscodedWallpaper`, filled to the screen), or the picture itself if there is none. About 1.1 s on this PC with three windows.
  Only in memory; the notes count them, never their words or pictures.

## Scanning until settled (`Scan.cs`)

- Behind the black, every 0.25 s: a picture (made coarse: brightness of 32 × 20 cells) and the counts. Settled when the counts are the same
  three looks in a row and at most 16 of the 640 cells changed noticeably between the last two (a blinking cursor, a clock or a video don't
  count); at most 12 s after a power-on, at once for --try. Then everything is read once (`Screen.Read`).

## The tour (`Tour.cs`)

- A topmost black window over the main screen; the scene works in screen pixels, scaled to the window. No text of its own anywhere.
- Eight agents drawn as on dev.talken.in: an arrow in its colour with a white edge and a soft shadow, a text cursor while typing,
  selections with corner handles and a "W × H" label that fade when done, a ripple and a "Right-click" label, Ctrl+C / Ctrl+V labels,
  and a ring with a label around what was just done.
- Everything is a job in one queue; each agent takes the next one that can be done. Per window, from the bottom one up: the window is
  dragged out as a flat surface in its main colour, and what isn't in a pane wipes in; its panes are dragged in. Writing and icons wait under
  patches of the colour behind them: each agent types a few lines at a time (the patch draws back behind the text cursor, revealing the real
  pixels), or pops in up to eight icons; then a right-click "Add shadow"
  rounds its corners and gives it its shadow. The taskbar is dragged and its buttons pop in.
- The canvas is black until half the windows are built. Then, in the largest empty part of the screen (none: no background), the rest
  dims, an agent drags a selection over it, right-clicks, and picks "Add background" from a large menu; the wallpaper spreads out from
  the click behind the windows. The
  desktop icons come after it: the first copied, the others pasted, each popping in with its name typed.
- Idle agents drift a little. After 9 s what is left goes 2.6 times as fast. At the end they leave, and the window fades over the live
  desktop. About 8–9 s on a painted desktop with two windows and four icons, 120+ frames a second off the screen. Esc quits.

## When it plays (`Boot.cs`, `Installer.cs`, `App.cs`)

- A real power-on is a start through Windows' boot manager: Kernel-Boot event 27 in the System log, type 0 (from shutdown), 1 (Fast
  Startup) or 2 (waking from hibernation). Waking from sleep writes none. `Boot.Choose`: the newest start, if it is newer than the one
  played last (`%LOCALAPPDATA%\Stanex\played.txt`) and less than 3 hours old. It is marked as played before playing.
- `--install` (also when it is just opened): the exe goes to `%LOCALAPPDATA%\Programs\Stanex`, a task "Stanex" in Task Scheduler runs
  `--start` at this user's sign-in and at each new event 27 (waking from hibernation signs nobody in), only while signed in, with this
  user's rights; and an entry in Apps (`--uninstall` removes all, also what it remembers). No administrator rights.
- `StanexStart.exe --start` (the task, or Dyna): if a start is to be played, black at once, and then `Stanex.exe --play` behind it. That waits until
  signed in (Windows says the session is unlocked, WTSSessionInfoEx, and the input desktop is "Default"; the desktop alone isn't enough, as the lock
  screen shows on it too), Explorer has its taskbar and desktop, and it has settled; then it pictures what is under the black, and builds.

## No desktop seen before it is built

- `StanexStart.exe` (`Stanex.Start`, compiled to machine code, 2 MB, carried inside `Stanex.exe`) is black on the screen about 30 ms after it is
  started. Stanex itself takes 0.5 s for that with everything in memory, 1.2 s when throttled, and more from the disk on battery (measured
  2026-12-26); up to 1.3.0 that long the screen was seen. Its window is painted by Windows, without WPF or a graphics driver.
- It stays above whatever opens meanwhile (`Raise`): Explorer's taskbar is topmost too and came above the black before.
- It ends when Stanex draws (the event `Local\Stanex.Draws`), when Stanex has ended, or after 45 s at a sign-in, should Stanex hang.
- Waking from hibernation: Dyna (5.9.1 and later) keeps its black covers up as the screen comes back and starts `StanexStart --start` itself; Task
  Scheduler does it about 3 s after the PC is back. The covers go once StanexStart is black (the event `Local\Stanex.Covering`), at most 8 s.
  Windows hidden from screen pictures, such as those covers, are never built.
- Starting from shutdown (also Fast Startup): Task Scheduler starts Stanex up to 10 s after sign-in (seen on 2026-12-23), so installing makes StanexStart
  this user's shell by default (`--shell-off` turns it off and is remembered in `%LOCALAPPDATA%\Stanex\shell-off`, so updates keep it off;
  `--shell-on` turns it on again). As the shell (`HKCU\...\Winlogon\Shell` = `"StanexStart.exe" --shell`, no rights
  needed). At sign-in Windows starts it in place of Explorer: it is black, then starts Explorer and Stanex at the same time behind it.
  Explorer is started whatever happens, on a thread of its own. While Explorer starts, the value
  is set aside (Explorer starts as the shell only when it is the one Windows names), and put back once the taskbar is there: should it
  fail in between, the next sign-in is simply Explorer's. `--shell-off` and uninstalling remove it. If the screen is ever black with no
  taskbar: Ctrl+Shift+Esc, Run new task, `explorer`, then `Stanex.exe --shell-off`.
- One Stanex plays at a time (`Local\Stanex.Playing`), as the shell and the task can both start it at sign-in.

- Esc quits at any time, whoever has the keyboard (Explorer takes it as it starts): it is a hot key, of StanexStart while its black is up (then it ends Stanex too), and then of
  the tour. The screen is there at once; early on, Explorer may still be putting the desktop together.

## Notes of each run

- `%LOCALAPPDATA%\Stanex\last-run.txt`: version, why (start record or try), when it was signed in, when the taskbar and desktop were there,
  each look (counts only), when it settled, what was read (counts only), how long the build took, how smooth it was, and whether it was skipped. Never names, words or
  pictures. `--diagnose` looks at the desktop now as a start would, without showing anything, and writes `diagnose.txt` (and to the console).
- After a power-on, it stays away when Windows' animation effects are off, and ends without building if nobody signs in within 30 minutes.

## Testing

- `dotnet run --project Stanex.Tests`: the tests. With arguments, run the built `Stanex.Tests.exe` itself (`dotnet run` here drops them):
- `Stanex.Tests.exe real`: reads this PC's desktop and says only how many parts it has.
- `Stanex.Tests.exe frames <folder>`: plays the tour on a painted desktop in a window off the screen and saves pictures of it.
- `Stanex.Tests.exe exclude`: shows a small red square marked like the cover, for 0.4 s at the top left, and checks it is left out of the screen
  picture (it is: the cover never ends up in what is built).

## Not yet

- Sound, several monitors, settings.

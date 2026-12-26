# Stanex

**Sta**rtup a**n**imations **ex**ecutor: when your PC powers on, your desktop builds itself in front of you.

Eight cursors, each in its own colour, put your desktop together on a black canvas: they drag out each of your open windows, drag in
its panes, type its texts letter by letter, pop in its icons, and right-click to give it its shadow and round corners. Halfway, they toss
in your wallpaper; then they copy and paste your desktop icons and build the taskbar. Then it is your desktop, as it was.

It plays only after a real power-on: starting from shutdown, or waking from hibernation. Not after sleep, not after unlocking.

## Install and try

Download `Stanex.exe` from the [releases](https://github.com/Shashwat-Gupta57/Stanex/releases) and open it: it installs itself for you only (no
administrator rights) and plays once. From then on it plays by itself after each power-on. Dyna offers it too, in its setup and under
Settings > Extensions. Remove it in Windows' Apps like any other app.

- `Stanex.exe --try` plays now. Esc skips.
- After a start from shutdown, black comes before the desktop: a tiny program of Stanex starts before Explorer at your sign-in, makes the screen black, and starts Explorer and Stanex behind it.
  `Stanex.exe --shell-off` turns that off (the desktop is then seen for a few seconds first), `--shell-on` back on. If you ever sign in to a
  black screen without a taskbar: Ctrl+Shift+Esc, Run new task, `explorer`. After hibernation, Dyna keeps the screen black for Stanex.
- `Stanex.exe --diagnose` shows what it would build, as numbers, without showing anything.
- What each run saw is in `%LOCALAPPDATA%\Stanex\last-run.txt` (numbers only).

## Privacy

The picture of your screen is taken into memory for the animation and never saved. Nothing goes anywhere.

## Status

It plays by itself after each power-on, installs itself, and Dyna offers it and keeps it up to date. Only the main monitor, without sound and
settings so far. How it works: [docs/FEATURES.md](docs/FEATURES.md).

## Why not before the lock screen?

Windows lets no app draw before or over its sign-in screen. The only ways in are replacing the firmware's boot logo (HackBGRT,
blocked by Secure Boot unless signed) or the boot files (`bootres.dll`, undone by updates), or a credential provider, which can lock
you out if it fails. Stanex plays right after you sign in instead.

# Stanex

**Sta**rtup a**n**imations **ex**ecutor: when your PC powers on, your desktop builds itself in front of you.

Eight cursors, each in its own colour, put your desktop together the way a person would build it in a design tool: they drag out
the wallpaper, the taskbar and its buttons, your desktop icons and your open windows with a selection rectangle and a size label,
wipe each part in, type the window titles, and paste repeated icons from a right-click menu. Then it is your desktop, as it was.

It plays only after a real power-on: starting from shutdown, or waking from hibernation. Not after sleep, not after unlocking.

## Try it

Run `Stanex.exe`. It plays once on your main screen. Esc skips.

## Privacy

The picture of your screen is taken into memory for the animation and never saved. Nothing goes anywhere.

## Status

Prototype: the build of the desktop, played by hand. To come: playing by itself after a power-on, settings, more animations, an
installer, and Dyna offering it in its setup. See [docs/FEATURES.md](docs/FEATURES.md).

## Why not before the lock screen?

Windows lets no app draw before or over its sign-in screen. The only ways in are replacing the firmware's boot logo (HackBGRT,
blocked by Secure Boot unless signed) or the boot files (`bootres.dll`, undone by updates), or a credential provider, which can lock
you out if it fails. Stanex plays right after you sign in instead.

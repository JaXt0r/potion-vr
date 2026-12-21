# Changelog

What changed for players, newest first. Details and open checks are in [TODO.md](TODO.md).

## 0.2.0 (2026-12-21)

Comfort and readability: a vignette while walking, an easier pour with the belt, a HUD you can place within view,
and game menus that fit the headset.

### Changed (updated download, 2026-12-21)

- **Laser dot in the lab**, like the menu laser's: each laser ends in a clear dot where it hits, drawn over what it
  lands on and the same size at any distance, up to 8 m. On a game target (grab, shelve, pour) the aiming hand's
  dot grows and gets a gold ring. Before, a faint sphere sank into surfaces and was hard to see. Its size is in the
  VR menu (`LaserDot`: off / subtle / normal / bold).

### Added

- **Comfort vignette** while walking, stronger while running (`Vignette`: off / small / medium / high, in the VR menu).
- **Pour where it stands with the belt:** the bottle in the aiming hand stays raised, so a shelved bottle at its laser
  lights up as a pour target before any tilt; the trigger or a tilt pours (`RaiseWhileAiming`).
- **HUD settings** in the VR menu: width, height, vertical position, size and distance (`HudWidth`, `HudHeight`,
  `HudOffset`, `HudScale`, `HudDistance`). Height grows and shrinks around the vertical position.
- The **menu button closes the VR window** and leaves the pause menu open.

### Fixed

- **HUD out of sight:** the XP bar, "Level up", control hints and pour prompts sat at the edges of the view. They are
  now laid out in 60° x 45° around a point 5° below its centre. In a low HUD the button prompts move down, away
  from the XP bar.
- **Game menus unreadable in the headset:** menu panels took the eye's nearly square shape, so the Settings window's
  navigation bar, labels and toggles ran into each other. Panels keep the game's 16:9 layout now; `MenuWidth`
  defaults to 2.8 m for it (was 1.9).
- **Laser hidden behind game windows:** once a window opened from a menu entry, it covered the laser and its dot, so
  its close (X) button could not be aimed at.
- **First laser click lost** after pressing A, B or the menu button (the game took it as a gamepad press).
- **A bottle fell out of the hand** after pouring from it.

## 0.1.0 (2026-12-18)

First version, tested on a Quest over WiVRn.

- **VR for the whole game** through Unity's OpenXR plugin: stereo rendering, head tracking, smooth and snap turning,
  recentering, the desktop window mirrors the left eye.
- **Menus** world-locked in front of you, clicked with a laser from either hand.
- **Hands:** a belt of bottles at the waist; take one with either hand and hang it back. Grab bottles from shelves,
  tables and the floor, pull one from afar with the laser, set it down or shelve it with the trigger, or throw it.
- **Pouring:** tilt a bottle over the other hand's bottle, a vat or a shelved bottle.
- **Controls** for the whole game ([CONTROLS.md](CONTROLS.md)): bottle selection, undo, skills board, duck to reach the
  floor; left-handed mode; haptics.
- **VR settings** in the game's main and pause menu; every setting also live-tunable in `MelonPreferences.cfg`.
- Fixes from the first real-headset sessions: menu clicks, aim and laser offsets, grip pose, belt position, frozen
  desktop window under Proton, post-processing rendering black.

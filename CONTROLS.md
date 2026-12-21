# Controls

Every game action, its keyboard, gamepad and VR binding, and what each controller button does. The layout is
right-handed; with `LeftHanded = true` in the settings, left and right swap (the "main hand" is then the left one).
The controllers drive a virtual gamepad, so the game's own gamepad bindings do the work.

This file has three parts:

1. [Game actions](#game-actions): the complete list of what the game can do, with the VR control for each.
2. [Layout](#layout): the buttons of each controller, with a controller map, and the decisions behind them.
3. [Hands and gestures](#hands-and-gestures): what the hands do with bottles, and some details.

## Game actions

All actions of the game's input asset (`MainInputConfig`), with their keyboard/mouse and gamepad bindings as the game
ships them, and the VR control the mod gives each.

### Lab (gameplay)

| Action | Keyboard / mouse | Gamepad | VR (right-handed) |
|---|---|---|---|
| Move | WASD, arrow keys | Left stick, d-pad | Left stick |
| Look | Mouse | Right stick | Head; right stick left/right snap-turns (or smooth turn) |
| Sprint | Left Shift | Left stick press | Left stick click |
| Jump | Space | South (A) | A |
| Interact: grab a bottle into the inventory, shelve, vats, pet the cat | Left mouse, E | West (X) | **Either trigger**, at that hand's laser |
| Grab into the hand | – | – | **Either grip**: the bottle the hand touches, else the one its laser points at comes to the hand |
| Drop the selected bottle | R | East (B) | Let go of it with the hand; or trigger at a table / floor; see [Decisions](#decisions) |
| Undo | Z | North (Y) | Right stick down |
| Previous / next bottle | Scroll wheel, `[` / `]` | Left / right shoulder | X / Y |
| Select hand slot 1 to 10 | 1 … 9, 0 (also numpad) | – | Grab the bottle off the belt with the grip |
| Raise / pour (PotionConfirm) | Middle mouse, F | Right trigger | Tilt the bottle in the hand |
| Skills board | Tab | Select (View) | Right stick click (tap) |
| Zoom | Right mouse | Left trigger | – (disabled in VR, it narrows the view) |
| Crouch / duck | – (not a game action) | – | B, toggle (VR only) |
| Recenter | – | – | Right stick click held 1 s, stick centred (VR only) |
| Pause | Esc (as Cancel) | Start (Menu) | Menu button (left controller) |

### Menus and skills board

| Action | Keyboard / mouse | Gamepad | VR |
|---|---|---|---|
| Point / click | Mouse | – | Either hand's laser, either trigger |
| Navigate | WASD, arrow keys | Sticks, d-pad | Either stick |
| Submit | Enter | South (A) | A |
| Cancel / back | Esc, Backspace | East (B) | B |
| Pause / resume | Esc | Start | Menu button (with the VR window open: closes that window, the pause menu stays) |
| Skills board zoom in / out | – (no binding in the asset) | Right / left trigger | Right stick up / down while the board is open |

### Debug (developer keys, not mapped in VR)

| Action | Keyboard |
|---|---|
| ToggleTime | T |
| ToggleOverlay | F12 |

## Layout

![Quest 2 controllers with the button layout](docs/controls-quest2.svg)

Left-handed mode mirrors it, except the menu button (it exists on the left Quest controller only).

**Left controller**

| Button | In the lab | In menus |
|---|---|---|
| Stick | Move | Navigate |
| Stick click | Sprint | – |
| Trigger | Interact at the left laser: grab into the inventory, shelve, vats, cat | Click with the left laser |
| Grip | Grab into the left hand (touched bottle, else the one the laser points at) | – |
| X | Previous bottle | – |
| Y | Next bottle | – |
| Menu (≡) | Pause | Pause / resume |

**Right controller**

| Button | In the lab | In menus |
|---|---|---|
| Stick left / right | Snap turn (or smooth turn) | Navigate |
| Stick down | Undo | Navigate (skills board: zoom out) |
| Stick up | Free | Navigate (skills board: zoom in) |
| Stick click, tap | Skills board | – |
| Stick click, held 1 s with the stick centred | Recenter | Recenter |
| Trigger | Interact at the right laser | Click with the right laser |
| Grip | Grab into the right hand | – |
| A | Jump | Submit |
| B | Duck (toggle) | Cancel / back |

Both hands have a laser. The hand whose trigger moved last aims: its laser is the bright one and the game targets
along it; the other hand's laser stays faint until its trigger is touched. So either hand can grab into the inventory
(the belt) with its trigger or, with its grip, into the hand. A bottle in a hand is in the game's inventory too: it is
the selected bottle, shown in the hand instead of on the belt.

The Meta button opens the headset's own menu; it is not passed to the game.

### Decisions

- **Undo: right stick down**, one step per push and re-armed at the centre, like snap turn. Right stick up stays free.
- **Drop: no trigger-into-nothing drop**, because a missed aim would drop the selected bottle. Instead:
  - let go of the bottle in the hand (it falls, or floats onto the table or floor right below);
  - a trigger aimed at a table or the floor, with a bottle in that hand, sets it down there;
  - a trigger aimed at nothing does nothing.
- **Bottle selection: X = previous, Y = next** (left-handed: A / B).
- **Trigger on a free slot**: shelves the bottle in that hand if it holds one, otherwise the game's selected bottle.
- **Pour where it stands without a button**: the game only offers a bottle in a slot as a pour target while the
  selected bottle is raised. The bottle in the hand whose laser is the bright one is kept raised, so the target lights
  up before any tilt; the trigger or a tilt pours. Once the other hand aims, the bottle goes down again, so that hand's
  trigger grabs as usual. The catch: with a bottle in the hand, its trigger on a slotted bottle pours instead of
  pulling that bottle onto the belt (use the empty hand for that). `RaiseWhileAiming = false` turns it off.
- **Right stick click**: a tap (released within 0.5 s) opens the skills board, so it fires on release. Held 1 s with
  the stick centred, it recenters and the skills board does not open.
- **Skills board zoom**: right stick up / down while the board is open (the triggers click there).
- **Row mode** (`HandMode = row`) keeps the grip for raise and pour (analog); everything else is the same layout. It
  is a fallback until belt mode is confirmed on a headset.
- **No Drop button** in the lab: B ducks. Test scripts press the game's Drop directly (`padtap East`).

## Other controllers

Runtimes that only offer the Khronos simple controller give a trigger (select), a menu button and the poses: the laser
pointer and menus work, gameplay buttons don't.

## Hands and gestures

These work with any controller.

**Belt mode** (default, `HandMode = belt`):

| Gesture | Effect |
|---|---|
| Close the grip on a belt bottle | That hand holds it (it becomes the game's selected bottle). |
| Open the grip near the belt (within 25 cm) | The bottle hangs back on the belt. |
| Open the grip next to a free shelf slot | The bottle is shelved there (also apron bottles). |
| Open the grip during a fast swing (> 1.8 m/s) | The bottle is thrown with the hand's velocity. |
| Open the grip slowly, bottle upright, just above a table or the floor | The bottle floats down onto that spot (like the game's drop). |
| Open the grip anywhere else | The bottle falls from your hand. (`LetGo = belt`: it goes back to the belt instead.) |
| Tilt a held bottle (> 100°) over the other hand's bottle | Pour into it (also beakers and apron bottles); straighten to stop. |
| Tilt a held bottle towards a vat or a shelved bottle | Pour there (aimed with that hand). |
| Point the laser of the hand holding a bottle at a bottle in a slot | The bottle in the hand is held raised, so the slotted bottle lights up when it can take the pour ("Pour where it stands" skill). Tilt or pull that trigger to pour. (`RaiseWhileAiming`) |
| Close an empty hand on a bottle in the world (shelf, table, floor, pile) | Grab it: whatever the hand is on, no aiming needed. Into the hand row, or the apron when the hand row is full. |
| Close an empty hand on nothing, its laser on a bottle | The bottle comes to the hand (up to 3.5 m, nothing in between; a bottle within 5 cm or 2.5° of the laser counts). |
| Trigger with a bottle in that hand, laser on a table or the floor | The bottle is set down there (the game's drop at the laser). |
| Trigger with a bottle in that hand, laser on a free slot | That bottle is shelved there. |
| Trigger with a bottle in that hand, laser on a lit bottle in a slot | Pour into it. The bottle flies over, pours and comes back into the hand. |
| B | Duck to reach the floor without bending (press again to stand up). |

Each laser ends in a dot where it hits, like the menu laser's, drawn over what it lands on and the same size at
any distance. When the game has a target there (a bottle to grab, a slot, a pour), the aiming hand's dot grows and
gets a gold ring (`LaserDot`: off / subtle / normal / bold, in the VR menu). A small dot shows where each empty hand grabs; it lights up, with a light buzz, when a bottle is in reach
(`HandMarkers`). Each empty hand also outlines the bottle its grip would take now, both hands at once
(`HandHighlight`): close that hand's grip and that bottle comes to it.

The **VR** entry next to Settings in the main menu and the pause menu opens the VR settings (belt, bottles, turning,
duck, vibration...): point at an arrow and pull the trigger.

The belt follows your body, not your gaze: it turns with you once your head turns more than 30° away. Apron rows
(once unlocked in the game) hang below the hand row; apron bottles can be taken out and looked at, but pouring and
shelving work with the hand row only.

**Row mode** (`HandMode = row`): the game's bottle row follows the left hand. Tilt the left hand to pour, swing it
with the grip closed and let go to throw.

## Details

- Sticks have a radial deadzone of 0.15.
- Snap turn and undo fire once per push and re-arm when the stick returns near the centre.
- Triggers count as pressed above 60 % and released below 35 %, so a resting finger never clicks. A trigger past 15 %
  takes the aim; if a hand is pulled fast enough that the aim changes hands in the same frame, its click waits two
  frames so the game sees the new aim first.
- The right stick click opens the skills board on release, and only if it was let go within 0.5 s with the stick
  centred. A stick pushed hard enough to click never recenters or opens the board: a recenter needs the click held
  1 s with the stick centred.
- Aiming (grab, shelve, pour at a distance) follows the aiming hand's laser, or the hand tilting a bottle; walking
  follows your head.

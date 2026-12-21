# TODO

What's still to do in the VR mod, roughly by priority, and what's done. The [README](README.md) describes what the
mod does and how to use it. The technical reference (installation details, settings, debugging, building and tests)
is at the end of this file. Items are tested headless (Monado simulator, `tools/vrtest.sh`) unless they say
otherwise.

## Open

### Needs a headset check

These are fixed in the simulator but not yet confirmed on a real headset:

- [ ] Physical grabbing: grab what the hand is on, let go anywhere, hand dots and reach buzz

- [ ] Trigger clicks in menus
- [ ] Controller aim matches the laser
- [ ] Laser and bottles in the hand in the right place when looking down (the hand camera now follows the headset)
- [ ] Bottles in the hand stand along the fist (`GripPitch = 90`); tilting to pour feels right
- [ ] Bottles in the hand and the laser hidden behind shelves and walls (depth-tested now)
- [ ] Belt position: 0.40 m below and 0.42 m ahead of the eyes, bottles 0.14 m apart (tunable in the VR menu)
- [ ] Both hands outline the bottle their grip would take (floor, shelves, at the laser); the grip takes that one
- [ ] The VR entry and window in the main and pause menu, clicked with the laser
- [ ] Pouring into a beaker held in the other hand (the pour-over now uses the game's neck point, 0.27 m above the
      pivot, instead of 0.13 m)
- [ ] Pouring with an apron bottle (the game's bottle-to-bottle pour; the test save has no apron yet)
- [ ] Pour where it stands: the bottle in the aiming hand stays raised, a bottle in a slot at its laser lights up;
      trigger or tilt pours, and the bottle comes back into the hand (`RaiseWhileAiming`; headless: `belt_pourslot`)
- [ ] HUD within reach of the eyes: XP bar, "Level up", control hints and pour prompts laid out in 60° x 45° around the
      centre of view instead of the eye's full field of view (`HudWidth` / `HudHeight` / `HudScale`, in the VR menu;
      headless: `hud`)
- [ ] The VR window: the laser stays in front of it (it was drawn behind the game's windows), so its X can be aimed
      at; the menu button closes it too and leaves the pause menu open (headless: `vrmenu_close`)
- [ ] The game's menus readable: the panel keeps the game's 16:9 layout (it took the eye's nearly square shape, so the
      Settings window's navigation bar, labels and toggles ran into each other); 2.8 m wide at 1.6 m (headless: `menus`)
- [ ] The first laser click after A, B or the menu button is not lost any more (the game was still on gamepad
      controls and took it as a press on the selected button)
- [ ] A stick pushed down hard enough to click neither ducks nor recenters
- [ ] The controls rework ([CONTROLS.md](CONTROLS.md#layout)): both lasers, the aim following the trigger hand
      (bright and faint laser), X / Y, undo on the stick, the skills board tap, duck on B, the laser pull into the
      hand (aim assist), set down and shelve with the trigger

### Controls rework: open

- [ ] Skills board zoom on the right stick up / down: the stick sends the game's zoom triggers on the board, but the
      test could not show a zoom change (its first screenshot is taken while the board fades in)
- [ ] A bottle pulled in with the laser appears in the hand at once; a short flight to the hand would read better
- [ ] `pointer_lab.txt` clicks "Resume" at a fixed angle; with the co-op mod's button at the top of the pause menu it
      hits that button instead. Aim it at the button by name, or start the test without the co-op mod

### Bugs and limits

- [ ] **Desktop spectator view** (`DesktopView = spectator`) renders only the background. Use `mirror` (the default).
- [ ] **Text too low to read:** with the floor height as it is (the game's eye at 1.82 m), text near the ground is
      out of view. Ducking and reaching floor bottles work fine.
- [ ] **Apron bottles** pour hand to hand only through the game's bottle-to-bottle pour (untested: the test save has no
      apron); tilting an apron bottle towards a vat or a shelved bottle does nothing.
- [ ] **Undo (right stick down) after hand grabs and let-goes is untested**: they call the game's grab and release directly, which
      may not record an undo step the way the aimed Interact does.
- [ ] **The pause panel is small.** Tune `MenuWidth` / `MenuDistance` (the panel is 16:9 now and `MenuWidth` 2.8 m).
- [ ] **Button prompts flip:** while pointing, the game's prompts show keyboard/mouse symbols.

### Co-op

- [ ] The co-op mod's status bar and name labels (IMGUI) are not visible in the headset.
- [ ] Co-op text boxes can't be left with B (keyboard needed).

### Future ideas

- [ ] Pushing and knocking bottles with the hands (the game has `PotionFacade.Knock`; needs a co-op sync check).
- [ ] Room-scale pushing (walking in the room moves the hero and collides).
- [ ] Co-op VR overlays: the co-op status and the other player's name in the headset; send leaning and hand poses.

## Decisions

- **No post-processing in VR**, kept off for performance. (URP post-processing also renders black under OpenXR
  multi-pass in this build.) The scene is darker than on a monitor, with no bloom or colour grading.

## Done

### Tier 1: playable in VR

- [x] Stereo rendering through OpenXR (Unity OpenXR plugin injected by `tools/install-openxr.sh`, not bundled)
- [x] 6DoF head tracking; the headset drives the hero's look
- [x] Smooth locomotion, snap turn (default) or smooth turn
- [x] All game actions on the controllers through a virtual gamepad
- [x] Menus world-locked in 3D, HUD in view
- [x] No head bob, landing bounce or zoom
- [x] Recenter (hold the centred right stick click 1 s, or the runtime's recenter)
- [x] Unit tests for the control mapping; in-game test scripts and the headless Monado runner

### Tier 2: hands

- [x] Laser pointer for menus (trigger clicks)
- [x] Aiming with the right controller (walking still follows the head)
- [x] Tilt to pour (raise with Confirm, pour with Interact on a pour target)
- [x] Throwing by letting go during a fast swing
- [x] Haptics
- [x] Potion belt: take bottles out with either hand, pour hand to hand, into vats and shelved bottles
- [x] Grab from the world and shelve into a free slot by hand
- [x] Duck (hold the right stick down)
- [x] `HandMode = row` keeps the bottle row at the left hand

### Fixed after the first real-headset session (Quest via WiVRn)

- [x] Menu trigger only selected: the game's Input System also saw the XR controllers; its view of them is now disabled
- [x] Aim looked ~90° off: the game's centre crosshair followed the head; it is hidden (`GameCrosshair`)
- [x] Belt was too low
- [x] Ducking recentered (a hard-pushed stick clicks); recenter now needs a centred click held 1 s
- [x] Desktop window black or frozen under Proton: the mod copies the left eye to the window itself (`DesktopView`)
- [x] All tuning values are settings that apply live when the cfg is saved
- [x] `DebugInput` log for bug reports

### Fixed after the second real-headset session

- [x] Laser in the lab far too high: the game's hand overlay camera (which draws the laser, the belt and the bottles
      in the hands) followed the hero's look instead of the headset. It now gets the head pose every frame and is
      depth-tested against the scene, so hand objects no longer draw over everything.
- [x] Bottles in the hand were turned ~55° back: OpenXR's grip pose points along the fist, the mod took its up axis.
      Now converted once when reading the controller (`GripPitch`).
- [x] Belt bottles too close together, too low and too near: 0.14 m apart, 0.28 m below and 0.42 m ahead of the eyes
- [x] Duck moved from holding the right stick down to a left-trigger toggle (`DuckToggle`); the right stick down
      selects the previous bottle again
- [x] Button mapping documented in [CONTROLS.md](CONTROLS.md)
- [x] One log line per controller shows whether the runtime gives an aim pose and how it sits against the hand

### Fixed after the third real-headset session

- [x] A bottle fell out of the hand after a pour from it (seen with a shelved bottle; hand-to-hand pours looked the
      same in a real session): the game takes it out of the hand row while it pours and puts it back as a new managed
      wrapper, which `List.IndexOf` did not match. The belt compares bottles by native pointer now.

- [x] Only one hand's laser highlighted a bottle (the game's own focus follows the aiming hand): each empty hand now
      outlines its grab target with the game's focus outline
- [x] Hand-to-hand pours missed: the mouth was taken 0.13 m above the bottle's pivot, the game's neck is at 0.27 m
- [x] Apron bottles could not be poured hand to hand (the game's hand-slot pour only knows the hand row)
- [x] Belt too high: 0.40 m below the eyes (was 0.28)
- [x] VR settings in the game: a VR entry in the main and pause menu (modelled on the co-op mod's menu entry)
- [x] Comfort vignette while walking, stronger while running (`Vignette`: off / small / medium / high, in the VR
      menu). "Hand dots" and "Input debug log" left the VR menu to make room; both are still in the settings file
- [x] Live desktop window (left-eye mirror): the laptop screen shows what the headset shows (confirmed on Quest)

### Controls rework

- [x] Every game action documented with its keyboard, gamepad and VR control, and a Quest 2 controller map
      ([CONTROLS.md](CONTROLS.md))
- [x] A laser on both hands; the hand whose trigger moved last aims, its trigger interacts or clicks menus there (the
      click waits two frames when the aim just changed hands)
- [x] An empty grip on nothing pulls the bottle its laser points at into that hand (up to 3.5 m, aim assist 5 cm or
      2.5°, the player's own body ignored)
- [x] A trigger with a bottle in that hand acts with that bottle: set down at a table or the floor (the game's Drop
      at the laser), shelved at a free slot; a trigger at nothing does nothing
- [x] X / Y: previous / next bottle; right stick down: undo; tap the right stick click: skills board (on release, not
      when held or pushed); B: duck (Cancel in menus)
- [x] Test script `controls.txt`; harness `pointat`, `padtap`, `expect aimhand=` / `selected=`

### Physical grabbing

- [x] A closing hand takes the bottle it is on with the game's own grab (`HeroPotionPicker.Grab`), no aim: other
      bottles in between and the hero's reach no longer matter. Into the apron when the hand row is full.
- [x] Letting go next to a free slot shelves with the game's `ShelveInto`, also apron bottles
- [x] Letting go away from the belt (`BeltReturnRadius`) drops the bottle where the hand is, like the game's drop
      (out of the row, recorded as dropped, the same parent); slowly above a surface it floats onto it (`LetGo`)
- [x] Hand dots (`HandMarkers`) and a light buzz when a bottle comes into reach
- [x] `persist:` log of the game's bottle records (what the co-op mod syncs), with `DebugInput` and in tests
- [x] Test script `physical.txt`

## Technical reference

### Installation details

1. **Install MelonLoader 0.7.x** into the game folder: download `MelonLoader.Installer.exe` from the
   [MelonLoader releases](https://github.com/LavaGang/MelonLoader/releases), select
   `A Place for Every Potion.exe`, pick version 0.7.3 (or newer 0.7.x). Start the game once and let MelonLoader set
   itself up, then close it. (On Linux, see the Proton notes below first.)

2. **Install Unity's OpenXR plugin into the game.** The game ships without it, and it is not bundled with this mod
   (Unity Companion License). Either run

   ```sh
   tools/install-openxr.sh "/path/to/A Place for Every Potion"
   ```

   (it downloads `com.unity.xr.openxr` 1.18.1 from Unity's public package registry and copies the files), or do it
   by hand: download `https://download.packages.unity.com/com.unity.xr.openxr/-/com.unity.xr.openxr-1.18.1.tgz`,
   unpack it, and copy, inside the game folder (`<game>` = the folder with `A Place for Every Potion.exe`):

   | From the package | To |
   |---|---|
   | `package/Runtime/windows/x64/UnityOpenXR.dll` | `<game>/A Place for Every Potion_Data/Plugins/x86_64/` |
   | `package/RuntimeLoaders/windows/x64/openxr_loader.dll` | `<game>/A Place for Every Potion_Data/Plugins/x86_64/` |
   | `package/Runtime/UnitySubsystemsManifest.json` | `<game>/A Place for Every Potion_Data/UnitySubsystems/UnityOpenXR/` |
   | `package/Runtime/MockRuntime/windows/x64/*.dll` (optional, for testing) | `<game>/PotionVR/MockRuntime/` |

   Without these files the mod logs `OpenXR plugin not installed (...) missing` and the game runs flat.

3. **Install the mod:** put `PotionVR.dll` into `<game>/Mods/`.

4. Start your OpenXR runtime, then the game.

#### Linux / Proton notes

- Set the game's Steam launch options to

  ```
  WINEDLLOVERRIDES="version=n,b" %command% -force-d3d11
  ```

  `version=n,b` lets MelonLoader's proxy DLL load under Wine; `-force-d3d11` selects the renderer that the OpenXR
  path is tested with.
- Proton bridges OpenXR to the native Linux runtime. Runtimes that talk over a socket (WiVRn, Monado) need that
  socket visible inside Steam's runtime container, e.g. add
  `PRESSURE_VESSEL_FILESYSTEMS_RW=$XDG_RUNTIME_DIR/wivrn/comp_ipc` (WiVRn) or
  `PRESSURE_VESSEL_FILESYSTEMS_RW=$XDG_RUNTIME_DIR/monado_comp_ipc` (Monado) in front of the launch options. The
  exact socket path depends on your runtime version.

### Settings

All settings live in `<game>/UserData/MelonPreferences.cfg`, section `[PotionVR]` (written on first start, with a
comment per key). The most used ones can also be changed in the game: **VR** in the main menu or the pause menu. **The file is re-read while the game runs:** edit and save it, and within about a second the log
shows `settings reloaded: <key>=<value>, ...` and the new values apply. No restart is needed, except for `Enabled` and
`Runtime`. Values out of range are clamped.

| Key | Default | Meaning |
|---|---|---|
| **General** | | |
| `Enabled` | `true` | Start the game in VR (restart needed). |
| `Runtime` | `"default"` | `default`: the system's OpenXR runtime. `mock`: Unity's mock runtime (no headset; needs the mock DLLs from step 2). Restart needed. |
| `TestScript` | `""` | Developer testing: path of a test script to run (relative to the game folder). Empty: none. |
| `HandMode` | `"belt"` | `belt`: bottles at the waist, taken out with either hand. `row`: the game's bottle row follows the left hand. Command line: `--vr-hands belt\|row`. |
| `LeftHanded` | `false` | Swap the controller roles. |
| `DebugInput` | `false` | Log the input state once per second, plus every click, turn, duck, recenter and vibration (see [Debugging](#debugging)). |
| `GameCrosshair` | `false` | Show the game's centre crosshair. It sits where the head looks, while aiming follows the controller, so it is hidden by default. |
| `DesktopView` | `"mirror"` | What the monitor shows: `mirror` (the left eye), `spectator` (experimental, not working yet: meant as a steadier camera with a wider view for people watching, but it currently shows only the background), `off`. |
| `Vignette` | `"off"` | Comfort vignette: the edges of the view fade to black while walking, and further while running (sprint). `off`, `small`, `medium`, `high`. Gone again when standing still. |
| `LaserDot` | `"normal"` | The dot where each laser hits in the lab: `off`, `subtle`, `normal`, `bold`. On a game target the aiming hand's dot grows and gets a gold ring. In the VR menu. |
| **Turning** | | |
| `SnapTurn` | `true` | Turn in steps (`true`) or smoothly (`false`). |
| `SnapTurnDegrees` | `30` | Degrees per snap turn. |
| `SmoothTurnDegreesPerSecond` | `120` | Smooth turn speed at full stick. |
| **Menus** | | |
| `MenuDistance` | `1.6` | Distance of the menu panels in metres (applies the next time a menu opens). |
| `MenuWidth` | `2.8` | Width of the menu panels in metres (applies the next time a menu opens). The panel always has the game's 16:9 layout, whatever shape the headset's eye texture has; before, it took that shape (Quest 2 over WiVRn: about 1:1.1) and menus ran into each other. Was 1.9 for the narrower panel. |
| `HudWidth` / `HudHeight` | `60` / `45` | The gameplay HUD (XP bar, "Level up", control hints, pour prompts) is laid out in this many degrees around the centre of view, instead of the eye's full field of view, whose edges are hard to see. Smaller: closer to the centre. Tune them to your headset's field of view. In the VR menu. |
| `HudScale` | `1` | Size of the HUD's text and icons. In the VR menu. |
| `HudDistance` | `2` | Stereo depth of the HUD in metres (its size in view stays the same). In the VR menu. |
| **Belt** | | |
| `BeltBelowHead` | `0.40` | Belt height below the eyes in metres, measured from the headset, so it stays at your waist when you crouch or duck. Smaller: higher. |
| `BeltForward` | `0.42` | Belt distance in front of the body in metres. |
| `BeltSpacing` | `0.14` | Distance between bottles on the belt in metres. |
| `BeltCurve` | `0.8` | How much the belt curves around the body (0: straight). |
| `BeltFollowDegrees` | `30` | The belt turns with the body once the head looks more than this far away. |
| `BeltTakeRadius` | `0.12` | A closing hand takes a belt bottle within this distance (m). |
| `BeltReturnRadius` | `0.25` | Letting go of a bottle within this distance of the belt (m) hangs it back on the belt. |
| `LetGo` | `"drop"` | Letting go away from the belt and any free shelf slot: `drop` (it falls, or floats onto the surface right below), `belt` (back to the belt). |
| `HandMarkers` | `true` | Show a dot where each empty hand grabs; it lights up when a bottle is in reach. |
| `HandHighlight` | `true` | Outline the bottle each empty hand would grab (under the hand, else at its laser). |
| `RaiseWhileAiming` | `true` | The bottle in the aiming hand is held raised, so a bottle in a slot at its laser lights up as a pour target ("Pour where it stands"); tilt or pull the trigger to pour. `false`: raised only while tilted. |
| **Bottles in the hand** | | |
| `BottleScale` | `1` | Size of bottles on the belt and in the hands (1: as on the shelves). |
| `BottleOffsetX` / `Y` / `Z` | `0` / `-0.06` / `0` | Bottle position relative to the grip in metres (right, up along the fist, forward). |
| `GripPitch` | `90` | Angle between the controller's grip pose and a bottle held in the fist. 90: the bottle runs along the fist, as OpenXR defines the grip. Smaller: the bottle leans back towards you. Also turns what counts as tilting. |
| **Pouring, grabbing, throwing** | | |
| `TiltPourDegrees` | `100` | Tilting a held bottle this far from upright starts pouring. |
| `TiltStopDegrees` | `60` | Straightening below this stops pouring. |
| `PourOverRadius` | `0.15` | Pouring into the other hand's bottle works within this distance (m). |
| `GrabRadius` | `0.1` | An empty hand grabs a bottle in the world within this distance (m), no aiming needed. |
| `ShelveRadius` | `0.15` | Letting go next to a free shelf slot within this distance shelves the bottle (m). |
| `ThrowSpeed` | `1.8` | Letting go while the hand moves faster than this (m/s) throws. |
| **Ducking, feedback, spectator** | | |
| `DuckHeight` | `0.7` | How far the view goes down while ducking (B), in metres. |
| `DuckToggle` | `true` | `true`: press B to duck, press again to stand up. `false`: duck while it is held. |
| `DuckSeconds` | `0.15` | Time to duck down or stand up. |
| `HapticStrength` | `1` | Vibration strength (0: off, up to 2). |
| `SpectatorFov` | `75` | `DesktopView = spectator`: field of view in degrees. |
| `SpectatorSmoothing` | `0.9` | `DesktopView = spectator`: how calm the camera is (0: follows the head exactly, 0.99: very slow). |

**Desktop view.** Under Proton, Unity's own mirror view (the left eye copied to the game window) never reaches the
window: the window is presented only about 20 times a second, on frames without that copy, so it stays black or
frozen on the last loading screen. The mod therefore copies a picture into the window itself at the end of every
frame:
- `mirror`: the left eye, cropped to the window's shape.
- `spectator`: a separate camera that renders into its own texture. Experimental: it currently draws only the
  background, not the scene.
- `off`: a black window.

The log confirms it a few seconds after the start and after every change, for example
`desktop view: mirror, ... copied to the window in 290/290 frames (source left eye 1680x1760)`.
The window updates at about 20 fps, which is what Unity gives it while the headset runs.

Command-line flags (Steam launch options, after `%command%`) override the file: `--no-vr`,
`--vr-runtime`, `--vr-hands` and `--vr-test`. See [Debugging](#debugging).

### Debugging

#### Turning debug output on and off

1. Open `<game>/UserData/MelonPreferences.cfg` in a text editor (`<game>` is the game folder, also under Proton:
   Steam → the game → Manage → Browse local files). If the file has no `[PotionVR]` section yet, start the game
   once with the mod installed.
2. In the `[PotionVR]` section, set

   ```toml
   DebugInput = true
   ```

3. Save the file. The game can keep running: within about a second the log shows
   `settings reloaded: DebugInput=true`. Set it back to `false` the same way to stop the extra output.

All other settings can be changed the same way while playing, so you can tune a value (e.g. `BeltBelowHead`) and
watch the effect without a restart. Only `Enabled` and `Runtime` need a restart.

#### Where the log is

`<game>/MelonLoader/Latest.log`, rewritten on every start (older runs are kept in `<game>/MelonLoader/Logs/`). The
mod's lines start with `[PotionVR]`. To follow it live on Linux:

```sh
tail -f "$HOME/.local/share/Steam/steamapps/common/A Place for Every Potion/MelonLoader/Latest.log"
```

#### What DebugInput logs

Once a second, an `input:` block with:
- the head pose and both controllers' grip and aim poses in tracking space
- trigger, grip, stick and button values
- the game state and control scheme
- the drawn aim ray next to the ray the game's aim sensor really used (with the angle between them)
- the game's target and how far it is from the ray
- the belt height and the duck offset

Plus one line for every pointer press and release (with the selected menu entry), turn, duck, recenter (with its
cause, such as button or runtime) and vibration, and a `persist:` line for every bottle the game records (into the
hand or apron row, shelved, dropped): the co-op mod syncs through these same records.

**For a bug report:** turn `DebugInput` on, play the moment that goes wrong, note the time, and send `Latest.log`.

#### Output that is always on

Without `DebugInput` the log still shows:
- `input: right controller: aim pose from the runtime, aim ray N deg from the fist axis ...` once per controller
  when it is first tracked: whether the runtime gives an aim pose, and how the laser sits against the hand
- `hand camera: ... follows the headset` when the lab loads (the camera that draws bottles in hand and the laser)
- `settings reloaded: <key>=<value>, ...` after every save of the cfg (or `settings reload failed: ...` if the file
  doesn't parse)
- `desktop view: <mode>, ... copied to the window in N/N frames (source left eye WxH)` a few seconds after the start
  and after every `DesktopView` change; if the count is 0, the window gets no picture
- `OpenXR plugin not installed (...) missing` if step 2 of the installation was skipped
- `VR is disabled (PotionVR.Enabled = false or --no-vr)` when the mod stays idle

#### Command-line flags

Add them to the Steam launch options after `%command%`. They override the cfg for that run only and are not saved.

| Flag | Effect |
|---|---|
| `--no-vr` | Start flat; the mod stays idle. |
| `--vr-runtime mock` | Use Unity's mock OpenXR runtime (no headset; needs the mock DLLs from installation step 2). |
| `--vr-hands belt\|row` | Choose the hand mode. |
| `--vr-test <script>` | Run a test script (see [Testing without a headset](#testing-without-a-headset)). |

#### Checking what the game window really shows (Linux / Proton)

Desktop screenshot tools often capture the game window as black, and the game's own screenshots don't show what is
presented. To check the desktop view, add `DXVK_HUD=fps` in front of the launch options (an FPS counter appears in
the window when it is presented) and take a Steam screenshot with F12: it captures the frame the window really
shows.

### Building from source

Needs the .NET SDK (6 or newer) and the game with MelonLoader installed and started once (the build references
MelonLoader's generated `Il2CppAssemblies`).

```sh
dotnet build -c Release
```

The game folder defaults to the standard Steam library location (`~/.local/share/Steam/steamapps/common/...` on
Linux, `C:\Program Files (x86)\Steam\steamapps\common\...` on Windows). Point elsewhere with
`-p:GameDir="/path/to/A Place for Every Potion"` or a `Directory.Build.props.user` next to `PotionVR.csproj`.
After building, `PotionVR.dll` is copied into `<game>/Mods`; add `-p:NoDeploy=true` to skip that.

### Testing without a headset

**Unit tests** cover the controller mapping (`src/Input/ControlMapper.cs`: deadzone, snap/smooth turn, trigger
hysteresis, button mapping in gameplay and menus, recenter hold and its centred-stick rule, left-handed swap) and the
belt, pouring and gesture maths. They need no game files:

```sh
dotnet test tests/PotionVR.Tests
```

**In-game test scripts** replace the headset and controllers with scripted values and drive the real game. Run with
`--vr-test <script>` (usually with `--vr-runtime mock`), or set `TestScript`. Results go to
`MelonLoader/Latest.log` (lines prefixed `[test]`), screenshots (desktop and each eye) to an `out` folder next to
the script. `tools/deploy-tests.sh` copies `tests/scripts/*.txt` into `<game>/PotionVR/tests/`.

On Linux, `tools/vrtest.sh <name> [timeout]` runs `tests/scripts/<name>.txt` end to end against a headless Monado
(simulated headset, null compositor). It needs `monado-service`, an OpenVR runtime for Proton's OpenXR bridge
(xrizer), and the Monado socket exposed to the Steam container (see the comments in the script). It restarts
Steam.

Script commands (one per line, `#` starts a comment; angles in degrees):

| Command | Effect |
|---|---|
| `wait SECONDS` | Pause the script. |
| `waitstate STATE [TIMEOUT]` | Wait for a game state (e.g. `Playing`), default timeout 60 s. |
| `log TEXT` | Write a line to the log. |
| `head X Y Z PITCH YAW ROLL` | Set the headset pose (tracking space). |
| `hand left\|right X Y Z PITCH YAW ROLL` | Set a controller pose (marks it tracked). |
| `stick left\|right X Y` | Set a thumbstick. |
| `trigger left\|right VALUE`, `grip left\|right VALUE` | Set an analog value (0..1). |
| `button left\|right primary\|secondary\|stick\|menu 0\|1` | Press or release a button. |
| `tap left\|right primary\|secondary\|stick\|menu\|trigger\|grip [SECONDS]` | Press, wait (default 0.2 s), release. |
| `screenshot NAME` | Save `NAME_desktop.png` and `NAME_eye0/1.png`. |
| `state` | Log game state, XR state, camera, hero and look values. |
| `expect state=STATE \| xr=STATE \| inlevel=true\|false \| gamepad=true\|false` | Check a value; a mismatch counts as a failure. |
| `cameras` | Log the scene's cameras. |
| `cam NAME post\|xr\|enabled\|mask\|clear\|unstack\|stereo VALUE` | Experiment on a camera (debugging). |
| `handmode belt\|row` | Switch the hand mode for this run. |
| `belt` | Log what the belt and each hand hold, and the belt bottle positions. |
| `handbelt left\|right I [DX DY DZ]` | Put a hand on belt bottle I. |
| `handat left\|right potion\|shelved\|pourable\|freeslot\|slot\|vat\|uidN [N] [DY]` | Put a hand on a world target. |
| `pointat left\|right potion\|shelved\|pourable\|freeslot\|slot\|vat\|uidN [N]` | Turn that hand's laser onto a world target (the hand stays put). `pourable`: a bottle in a slot the raised bottle can pour into (the game's own check). |
| `uipoint left\|right NAME` | Turn that hand's laser onto the active menu element called NAME (e.g. `SettingsButton`). |
| `uishot NAME` | A sharp 1920x1080 render of the menu panel (`NAME_ui.png`); the simulated eyes are tiny. |
| `hishot NAME [FOV] [handonly]` | A sharp 1600x1200 mono render of the head's view in gameplay (`NAME_hi.png`), FOV vertical (90); `handonly`: just the hand layer (aim rays, dots, held bottles). |
| `menuwidth UNITS` | World-lock menu canvases this many units wide before widening (0: normal), to simulate another eye shape (Quest 2 over WiVRn: 982). |
| `padtap BUTTON [SECONDS]` | Press a game gamepad button directly (`East` = Drop, which has no VR button). |
| `pourover left\|right` | Hold that hand's bottle tilted over the other hand's bottle. |
| `tilt left\|right DEGREES` | Roll a hand about its aim direction. |
| `expect lefthand=\|righthand=empty\|full`, `held=N`, `raised=`, `thrown=`, `aim=` | More checks. |
| `noise 0..1` | Add sensor noise like a real controller (trigger/grip rest values, stick drift, tremble). |
| `quest DEGREES` | Derive the grip pose from the scripted (aim) pose like a real controller: grip pitched against the aim ray (0: same pose). |
| `handrot left\|right PITCH YAW ROLL` | Turn a controller, keeping its position. |
| `aimcheck [MAXDEG]` | Log the drawn ray, the game's aim ray and target; with MAXDEG, fail if the game's ray or its focused target is off the drawn ray. |
| `debuginput 0\|1`, `desktopview mirror\|spectator\|off` | Switch these settings for the run. |
| `setpref KEY VALUE` | Edit `MelonPreferences.cfg` like a player would (exercises the hot reload). |
| `uidump` | Log the UI under the pointer, the Input System devices and the control scheme. |
| `expect aimhand=left\|right`, `selected=N` | The aiming hand; the game's selected bottle index. |
| `expect dot=off\|on\|ringed` | The aiming hand's dot: none, at the hit, or with the gold ring of a game target. |
| `expect window=NAME`, `vrwindow=open\|closed`, `duck=down\|up`, `recenters=N`, `xrdevices=disabled`, `beltdrop=M`, `setting:KEY=VALUE` | More checks. |
| `quit` | Log the failure count and quit the game. |

Example scripts: `tests/scripts/smoke.txt` (XR starts, menu renders in both eyes), `lab.txt` (continue the save,
look, turn, walk, pause), `move.txt`, `menu_real.txt` and `lab_real.txt` (real-controller conventions: noise, grip
and aim poses apart, trigger click in the main menu, aim straight down, duck with a clicking stick, belt at 45°, hot
reload, desktop views), `controls.txt` (the button layout: undo, skills board tap and zoom, duck on B, the left
trigger's laser, laser pull into the hand, X / Y, set down and shelve with the trigger, pause), `aimdot.txt` (the
gameplay laser dot on the floor and on a target bottle, with `hishot` pictures), `laserdot.txt` (the Laser dot row
of the VR menu, each size).

### Co-op mod compatibility

The [co-op mod](https://github.com/csermet/A-Place-for-Every-Potion-Coop-Mod) and this mod can be installed
together. Both patch `GameStateMachine.Enter` (postfixes) and `BaseButton.UpImpl` (prefixes that only act on each
mod's own menu buttons: the co-op entry and the VR entry sit side by side), and the co-op mod reads nothing this mod
overrides in a harmful way. Known limits:

- **Your pose is shared correctly.** The co-op mod sends the hero position and `HeroLook` yaw/pitch; this mod
  sets those from the headset, so the other player sees where you look. Leaning (room-scale head movement) and
  tracked hands are not sent.
- **Its on-screen text is not visible in the headset.** The co-op status bar and the other player's name label
  are drawn with Unity's IMGUI, which only reaches the desktop window. The other player's body is a normal 3D
  object and is visible. The co-op window itself (from the main or pause menu) is a regular game window and
  shows up in VR.
- **Text boxes need the keyboard.** Typing a name or an IP address in the co-op window uses the physical
  keyboard, and while a text box is focused only Enter/Escape on the keyboard (or a mouse click) leaves it;
  the controller's Cancel button is blocked there. Host/join from the list works with controllers.
- **Undo (right stick down) does nothing while connected:** the co-op mod disables undo in co-op.

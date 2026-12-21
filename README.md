# A Place for Every Potion VR

> Vibe-coded with Claude in one cozy afternoon. The features were tested on a Quest 2 and went through a few rounds
> of fixes. If players are interested, I'm happy to keep updating it.

![A glowing bottle held in the hand, with the belt and shelves around it](docs/Screenshot.jpg)

An unofficial VR mod for [A Place for Every Potion](https://store.steampowered.com/app/5189500/). Play the game in a
PC VR headset (OpenXR) with motion controllers: carry bottles on your belt, grab them by hand and pour by tilting.
Work in progress, see [TODO.md](TODO.md). What changed: [CHANGELOG.md](CHANGELOG.md).

![Quest 2 controller layout](docs/controls-quest2.svg)

Full button mapping: [CONTROLS.md](CONTROLS.md).

## Installation

Needs the Steam version of the game (Windows, or Linux with Proton) and an OpenXR runtime (SteamVR, WiVRn, Monado,
Virtual Desktop, Meta, ...).

1. Install [MelonLoader](https://github.com/LavaGang/MelonLoader/releases) 0.7.x into the game, start the game once,
   close it.
2. Install Unity's OpenXR plugin (not bundled for license reasons):
   `tools/install-openxr.sh "/path/to/A Place for Every Potion"`
   ([manual steps](TODO.md#installation-details)).
3. Put `PotionVR.dll` into `<game>/Mods/`.
4. Start your OpenXR runtime, then the game.

On Linux / Proton, set the launch options to `WINEDLLOVERRIDES="version=n,b" %command% -force-d3d11`
([more](TODO.md#linux--proton-notes)).

Settings are in the game under **VR** in the main and pause menu.

![The VR settings window in the game](docs/Settings.jpg)

## Co-op mod

Works together with the [co-op mod](https://github.com/csermet/A-Place-for-Every-Potion-Coop-Mod). The co-op status
text isn't visible in the headset, and its text boxes need the keyboard. [Details](TODO.md#co-op-mod-compatibility).

## License

[MIT](LICENSE).

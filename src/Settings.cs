using System;
using System.Collections.Generic;
using System.IO;
using MelonLoader;
using PotionVR.Input;

namespace PotionVR
{
    /// <summary>
    /// Stored in UserData/MelonPreferences.cfg, section [PotionVR]. The file is watched while the game runs: save it and
    /// the new values apply within a second (the log says "settings reloaded: ..."). Command-line flags override some
    /// values for test runs. Everything that reads a setting reads it live, never a copy taken at startup.
    /// </summary>
    internal static class Settings
    {
        static MelonPreferences_Category _cat;
        static readonly List<MelonPreferences_Entry> _all = new();

        // General
        static MelonPreferences_Entry<bool> _enabled, _leftHanded, _debugInput, _gameCrosshair;
        static MelonPreferences_Entry<string> _runtime, _testScript, _handMode, _desktopView, _vignette, _laserDot;
        // Turning
        static MelonPreferences_Entry<bool> _snapTurn, _duckToggle, _handMarkers, _handHighlight, _raiseWhileAiming;
        static MelonPreferences_Entry<double> _snapDegrees, _smoothSpeed;
        // Menus
        static MelonPreferences_Entry<double> _menuDistance, _menuWidth, _hudDistance, _hudWidth, _hudHeight, _hudScale, _hudOffset;
        // Belt and bottles
        static MelonPreferences_Entry<string> _letGo;
        static MelonPreferences_Entry<double> _beltReturnRadius;
        static MelonPreferences_Entry<double> _beltBelowHead, _beltForward, _beltSpacing, _beltCurve, _beltFollow, _takeRadius;
        static MelonPreferences_Entry<double> _bottleScale, _bottleX, _bottleY, _bottleZ, _gripPitch;
        // Pouring, world
        static MelonPreferences_Entry<double> _tiltPour, _tiltStop, _pourOverRadius, _grabRadius, _shelveRadius, _throwSpeed;
        // Duck, haptics, spectator
        static MelonPreferences_Entry<double> _duckHeight, _duckSeconds, _hapticStrength, _spectatorFov, _spectatorSmoothing;

        public static bool Enabled => _enabled.Value && !HasFlag("--no-vr");
        /// <summary>"default": the system's OpenXR runtime. "mock": Unity's mock runtime (no headset needed).</summary>
        public static string Runtime => Arg("--vr-runtime") ?? _runtime.Value;
        /// <summary>Path of a test script to run (see TestHarness).</summary>
        public static string TestScript => Arg("--vr-test") ?? (string.IsNullOrWhiteSpace(_testScript.Value) ? null : _testScript.Value);
        /// <summary>"belt": bottles at the waist, taken out with either hand. "row": the game's bottle row in the off hand.</summary>
        public static string HandMode => (HandModeOverride ?? Arg("--vr-hands") ?? _handMode.Value ?? "belt").Trim().ToLowerInvariant();
        /// <summary>Test scripts switch the hand mode for one run (not saved).</summary>
        public static string HandModeOverride;
        public static readonly MapperSettings Mapper = new();

        public static bool DebugInput => _debugInput.Value || DebugInputOverride;
        /// <summary>Test scripts switch input logging on for one run (not saved).</summary>
        public static bool DebugInputOverride;
        public static bool GameCrosshair => _gameCrosshair.Value;
        /// <summary>"mirror", "spectator" or "off": what the game window on the monitor shows.</summary>
        public static string DesktopView => (DesktopViewOverride ?? _desktopView.Value ?? "mirror").Trim().ToLowerInvariant();
        /// <summary>Test scripts switch the desktop view for one run (not saved).</summary>
        public static string DesktopViewOverride;

        /// <summary>"off", "small", "medium" or "high": how far a vignette narrows the view while walking (more while running).</summary>
        public static string Vignette => (_vignette.Value ?? "off").Trim().ToLowerInvariant();
        /// <summary>"off", "subtle", "normal" or "bold": the dot at the end of each laser in gameplay.</summary>
        public static string LaserDot => (_laserDot.Value ?? "normal").Trim().ToLowerInvariant();

        public static float MenuDistance => Math.Max(0.4f, F(_menuDistance));
        public static float MenuWidth => Math.Max(0.3f, F(_menuWidth));
        public static float HudDistance => Math.Max(0.3f, F(_hudDistance));
        public static float HudWidth => Math.Clamp(F(_hudWidth), 10f, 170f);
        public static float HudHeight => Math.Clamp(F(_hudHeight), 10f, 170f);
        public static float HudScale => Math.Clamp(F(_hudScale), 0.2f, 5f);
        public static float HudOffset => Math.Clamp(F(_hudOffset), -40f, 40f);

        public static float BottleScale => Math.Max(0.05f, F(_bottleScale));
        public static UnityEngine.Vector3 BottleOffset => new(F(_bottleX), F(_bottleY), F(_bottleZ));
        /// <summary>"drop": letting go away from the belt sets the bottle down or lets it fall. "belt": it goes back to the belt.</summary>
        public static string LetGo => (_letGo.Value ?? "drop").Trim().ToLowerInvariant();
        public static bool HandMarkers => _handMarkers.Value;
        public static bool HandHighlight => _handHighlight.Value;
        public static bool RaiseWhileAiming => _raiseWhileAiming.Value;
        public static float BeltReturnRadius => Math.Max(0.05f, F(_beltReturnRadius));
        public static float GripPitch => F(_gripPitch);
        public static float TiltPourDegrees => F(_tiltPour);
        public static float TiltStopDegrees => F(_tiltStop);
        public static float PourOverRadius => Math.Max(0.02f, F(_pourOverRadius));
        public static float GrabRadius => Math.Max(0.02f, F(_grabRadius));
        public static float ShelveRadius => Math.Max(0.02f, F(_shelveRadius));
        public static float ThrowSpeed => Math.Max(0.3f, F(_throwSpeed));
        public static float DuckHeight => Math.Max(0f, F(_duckHeight));
        public static bool DuckToggle => _duckToggle.Value;
        public static float DuckSeconds => Math.Max(0f, F(_duckSeconds));
        public static float HapticStrength => Math.Clamp(F(_hapticStrength), 0f, 2f);
        public static float SpectatorFov => Math.Clamp(F(_spectatorFov), 40f, 120f);
        public static float SpectatorSmoothing => Math.Clamp(F(_spectatorSmoothing), 0f, 0.99f);

        public static void Init()
        {
            _cat = MelonPreferences.CreateCategory("PotionVR", "Potion VR");

            _enabled = E("Enabled", true, "Start the game in VR (false: play on the monitor as usual)");
            _runtime = E("Runtime", "default", "OpenXR runtime: default, or mock (testing without a headset)");
            _testScript = E("TestScript", "", "Developer testing: path of a test script to run (empty: none)");
            _handMode = E("HandMode", "belt", "belt: bottles hang at the waist, take them out with either hand. row: the game's bottle row follows the off hand");
            _leftHanded = E("LeftHanded", false, "Swap the controller roles");
            _debugInput = E("DebugInput", false, "Log headset/controller values, aim and belt state once per second, and every click, turn, duck and recenter (for bug reports)");
            _gameCrosshair = E("GameCrosshair", false, "Show the game's centre crosshair (it follows the head, while aiming follows the controller: off by default)");
            _desktopView = E("DesktopView", "mirror", "What the monitor shows: mirror (the left eye), spectator (experimental: a steadier, wider camera; currently shows only the background), off");

            _vignette = E("Vignette", "off", "Comfort vignette while walking, narrower while running: off, small, medium, high");
            _laserDot = E("LaserDot", "normal", "The dot where each laser hits in the lab: off, subtle, normal, bold (bigger, with a gold ring, on a game target)");

            _snapTurn = E("SnapTurn", true, "Turn in steps (true) or smoothly (false)");
            _snapDegrees = E("SnapTurnDegrees", 30.0, "Degrees per snap turn");
            _smoothSpeed = E("SmoothTurnDegreesPerSecond", 120.0, "Smooth turning speed");

            _menuDistance = E("MenuDistance", 1.6, "Distance of menu panels in metres (applies the next time a menu opens)");
            _menuWidth = E("MenuWidth", 2.8, "Width of menu panels in metres, for the game's full 16:9 layout (applies the next time a menu opens)");
            _hudDistance = E("HudDistance", 2.0, "Distance of the gameplay HUD (XP bar, hints) in front of the eyes, metres");
            _hudWidth = E("HudWidth", 60.0, "Width of the area the HUD is laid out in, degrees of view (smaller: the left and right elements come closer to the centre)");
            _hudHeight = E("HudHeight", 45.0, "Height of the area the HUD is laid out in, degrees of view (smaller: the top and bottom elements come closer to the centre)");
            _hudOffset = E("HudOffset", -5.0, "Vertical position of the HUD's centre, degrees above (+) or below (-) straight ahead; HudHeight grows and shrinks around it");
            _hudScale = E("HudScale", 1.0, "Size of HUD text and icons (1: the game's layout fitted into HudWidth x HudHeight)");

            _beltBelowHead = E("BeltBelowHead", 0.40, "Belt height below the eyes in metres (smaller: higher)");
            _beltForward = E("BeltForward", 0.42, "Belt distance in front of the body in metres");
            _beltSpacing = E("BeltSpacing", 0.14, "Distance between bottles on the belt in metres");
            _beltCurve = E("BeltCurve", 0.8, "How much the belt curves around the body (0: straight)");
            _beltFollow = E("BeltFollowDegrees", 30.0, "The belt turns with the body once the head looks more than this many degrees away");
            _beltReturnRadius = E("BeltReturnRadius", 0.25, "Letting go of a bottle within this distance of the belt (metres) hangs it back on the belt");
            _handMarkers = E("HandMarkers", true, "Show a small dot where each empty hand grabs; it lights up when a bottle is in reach");
            _handHighlight = E("HandHighlight", true, "Outline the bottle each empty hand would grab (the one under the hand, else the one its laser points at)");
            _raiseWhileAiming = E("RaiseWhileAiming", true, "A bottle in the aiming hand is held raised, so a bottle in a slot at its laser lights up as a pour target (Pour where it stands): tilt or pull the trigger to pour. false: it is raised only when tilted");
            _letGo = E("LetGo", "drop", "Letting go of a bottle away from the belt and any free shelf slot: drop (set down on the surface below, or it falls), belt (back to the belt)");
            _takeRadius = E("BeltTakeRadius", 0.12, "A closing hand takes a belt bottle within this distance (metres)");

            _bottleScale = E("BottleScale", 1.0, "Size of bottles on the belt and in the hands (1: as on the shelves)");
            _bottleX = E("BottleOffsetX", 0.0, "Bottle position in the hand: right (+) / left (-) of the grip, metres");
            _bottleY = E("BottleOffsetY", -0.06, "Bottle position in the hand: up (+) / down (-) along the controller, metres");
            _bottleZ = E("BottleOffsetZ", 0.0, "Bottle position in the hand: forward (+) / back (-), metres");

            _gripPitch = E("GripPitch", 90.0, "Angle between the controller's grip pose and a bottle held in the fist (90: along the fist, as OpenXR defines the grip). Smaller: the bottle leans back towards you");
            _tiltPour = E("TiltPourDegrees", 100.0, "Tilting a bottle this far (degrees from upright) starts pouring");
            _tiltStop = E("TiltStopDegrees", 60.0, "Straightening below this stops pouring and lowers the bottle");
            _pourOverRadius = E("PourOverRadius", 0.15, "Pouring into the other hand's bottle works within this distance (metres)");
            _grabRadius = E("GrabRadius", 0.1, "An empty hand closing grabs a bottle in the world within this distance (metres)");
            _shelveRadius = E("ShelveRadius", 0.15, "Letting go next to a free shelf slot within this distance shelves the bottle (metres)");
            _throwSpeed = E("ThrowSpeed", 1.8, "Letting go while the hand moves faster than this (m/s) throws the bottle");

            _duckHeight = E("DuckHeight", 0.7, "How far the view goes down while ducking (B), metres");
            _duckToggle = E("DuckToggle", true, "true: press B to duck, press again to stand up. false: duck while B is held");
            _duckSeconds = E("DuckSeconds", 0.15, "Time to duck down or stand up, seconds");
            _hapticStrength = E("HapticStrength", 1.0, "Vibration strength (0: off, 1: normal, up to 2)");
            _spectatorFov = E("SpectatorFov", 75.0, "DesktopView = spectator: field of view in degrees");
            _spectatorSmoothing = E("SpectatorSmoothing", 0.9, "DesktopView = spectator: how much head motion is smoothed (0: none, 0.99: very calm)");

            Apply();
            _cat.SaveToFile(false);
            _mtime = MTime();
            _snapshot = Snapshot();
        }

        /// <summary>Tuning values are stored as doubles so the file shows 1.9, not 1.899999976158142.</summary>
        static float F(MelonPreferences_Entry<double> e) => (float)e.Value;

        static MelonPreferences_Entry<T> E<T>(string id, T value, string description)
        {
            var e = _cat.CreateEntry(id, value, description: description);
            _all.Add(e);
            return e;
        }

        /// <summary>Copies values into the objects that hold them for the pure logic (control mapper, belt, gestures).</summary>
        static void Apply()
        {
            Mapper.SnapTurn = _snapTurn.Value;
            Mapper.SnapDegrees = F(_snapDegrees);
            Mapper.SmoothDegreesPerSecond = F(_smoothSpeed);
            Mapper.LeftHanded = _leftHanded.Value;

            var b = Hands.PotionBelt.S;
            b.Drop = F(_beltBelowHead);
            b.Forward = F(_beltForward);
            b.Spacing = Math.Max(0.03f, F(_beltSpacing));
            b.Curve = F(_beltCurve);
            b.YawDeadband = Math.Max(0f, F(_beltFollow));
            b.TakeRadius = Math.Max(0.02f, F(_takeRadius));

            Hands.HandGestures.ApplySettings();
        }

        // Hot reload: the file's modification time is checked once a second on the game thread.
        static DateTime _mtime;
        static float _nextCheck;
        static Dictionary<string, string> _snapshot;

        static string FilePath => Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "MelonPreferences.cfg");

        static DateTime MTime()
        {
            try { return File.GetLastWriteTimeUtc(FilePath); }
            catch { return default; }
        }

        static Dictionary<string, string> Snapshot()
        {
            var d = new Dictionary<string, string>();
            foreach (var e in _all)
                d[e.Identifier] = e.BoxedValue?.ToString() ?? "";
            return d;
        }

        /// <summary>Per frame: reload the file if it changed since the last look.</summary>
        public static void Tick(float now)
        {
            if (_cat == null || now < _nextCheck)
                return;
            _nextCheck = now + 1f;
            var m = MTime();
            if (m == _mtime)
                return;
            _mtime = m;
            try
            {
                _cat.LoadFromFile(false);
                Apply();
                var current = Snapshot();
                var changed = new List<string>();
                foreach (var kv in current)
                    if (!_snapshot.TryGetValue(kv.Key, out var old) || old != kv.Value)
                        changed.Add($"{kv.Key}={kv.Value}");
                _snapshot = current;
                Log.Msg(changed.Count > 0 ? $"settings reloaded: {string.Join(", ", changed)}" : "settings file saved, nothing changed");
                if (changed.Count > 0)
                    Changed?.Invoke();
            }
            catch (Exception e) { Log.Warn($"settings reload failed: {e.Message}"); }
        }

        /// <summary>A setting's current value as text (tests).</summary>
        public static string Get(string id)
        {
            foreach (var e in _all)
                if (string.Equals(e.Identifier, id, StringComparison.OrdinalIgnoreCase))
                    return Convert.ToString(e.BoxedValue, System.Globalization.CultureInfo.InvariantCulture);
            return "?";
        }

        /// <summary>
        /// Change a setting from inside the game (the VR settings panel): applies at once and is saved to the file. The
        /// hot reload does not report it again.
        /// </summary>
        public static void Set(string id, object value)
        {
            foreach (var e in _all)
            {
                if (!string.Equals(e.Identifier, id, StringComparison.OrdinalIgnoreCase))
                    continue;
                e.BoxedValue = value;
                Apply();
                try { _cat.SaveToFile(false); }
                catch (Exception ex) { Log.Warn($"settings: saving failed: {ex.Message}"); }
                _mtime = MTime();
                _snapshot = Snapshot();
                Log.Msg($"settings: {e.Identifier} = {Get(e.Identifier)} (VR settings panel)");
                Changed?.Invoke();
                return;
            }
            Log.Warn($"settings: no setting {id}");
        }

        /// <summary>A setting's current value (the VR settings panel).</summary>
        public static object Value(string id)
        {
            foreach (var e in _all)
                if (string.Equals(e.Identifier, id, StringComparison.OrdinalIgnoreCase))
                    return e.BoxedValue;
            return null;
        }

        /// <summary>Tests: edit the settings file like a player would (the hot reload then picks it up).</summary>
        public static void EditFile(string id, string value)
        {
            var lines = new List<string>(File.ReadAllLines(FilePath));
            var inSection = false;
            for (var i = 0; i < lines.Count; i++)
            {
                var t = lines[i].Trim();
                if (t.StartsWith("["))
                    inSection = t == "[PotionVR]";
                else if (inSection && t.StartsWith(id + " ", StringComparison.Ordinal))
                {
                    lines[i] = $"{id} = {value}";
                    File.WriteAllLines(FilePath, lines);
                    return;
                }
            }
            throw new ArgumentException($"setting {id} not found in {FilePath}");
        }

        /// <summary>After a reload that changed something (menus re-place their panels, the desktop view switches).</summary>
        public static event Action Changed;

        static bool HasFlag(string flag) => Array.IndexOf(Environment.GetCommandLineArgs(), flag) >= 0;

        static string Arg(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, flag);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}

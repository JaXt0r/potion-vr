using System;
using System.IO;
using MelonLoader;
using PotionVR.Input;
using PotionVR.Rig;
using PotionVR.Test;
using PotionVR.UI;
using PotionVR.XR;
using UnityEngine;

[assembly: MelonInfo(typeof(PotionVR.VRMod), "PotionVR", "0.2.0", "JaXt0r")]
[assembly: MelonGame("CubeQuad", "A Place for Every Potion")]

namespace PotionVR
{
    /// <summary>
    /// Entry point. Starts OpenXR on the first frame, then every frame: read headset and controllers, feed the
    /// virtual gamepad, keep menus visible, and put the head pose on the camera.
    /// </summary>
    public class VRMod : MelonMod
    {
        /// <summary>OpenXR is running and the mod drives the view.</summary>
        public static bool Active => XRSession.Current == XRSession.State.Running;

        bool _started;
        ControlMapper _mapper;
        static readonly Duck _duck = new();

        public override void OnInitializeMelon()
        {
            Log.Instance = LoggerInstance;
            Settings.Init();
            _mapper = new ControlMapper(Settings.Mapper);
            if (!Settings.Enabled)
                Log.Msg("VR is disabled (PotionVR.Enabled = false or --no-vr)");
        }

        public override void OnUpdate()
        {
            Settings.Tick(Time.unscaledTime);
            if (!Settings.Enabled)
                return;
            try
            {
                if (!_started)
                    Start();

                TestHarness.Tick();
                VRInput.Update();
                if (Active)
                {
                    XRDeviceGuard.Tick(Time.unscaledTime);
                    VRRig.Resolve();
                    VRHud.Tick();
                    VRMenus.Tick();
                    VRSettingsPanel.Tick();
                    MapControls();
                    Vignette.Tick(Time.unscaledDeltaTime);
                    VRPointer.Tick();
                    VRCanvases.Tick();
                    Hands.Crosshair.Tick(Time.unscaledTime);
                    DesktopView.Tick();
                    InputDebug.Tick(Time.unscaledTime);
                }
            }
            catch (Exception e) { Log.Error($"update: {e}"); }
        }

        static bool _beforeRenderSeen;

        public override void OnLateUpdate()
        {
            // Fallback until the before-render hook is seen firing: keep OpenXR's event pump going.
            if (!_beforeRenderSeen && XRSession.Current != XRSession.State.Idle)
                XRSession.Pump();
            if (!Active)
                return;
            try
            {
                Hands.AimTracker.Tick();
                VRRig.Apply();
            }
            catch (Exception e) { Log.Error($"late update: {e}"); }
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            Log.Msg($"scene loaded: {sceneName}");
            HandCamera.Forget();
            Hands.HandView.Forget();
            Hands.PotionBelt.Forget();
            VRSettingsPanel.ForgetScene();
            _duck.Reset();
            VRRig.DuckOffset = 0f;
            VRRig.Forget();
        }

        public override void OnApplicationQuit() => XRSession.Shutdown();

        void Start()
        {
            _started = true;
            if (Settings.TestScript != null)
                TestHarness.Load(Path.IsPathRooted(Settings.TestScript)
                    ? Settings.TestScript
                    : Path.Combine(MelonLoader.Utils.MelonEnvironment.GameRootDirectory, Settings.TestScript));

            if (!XRSession.FilesPresent(out var missing))
            {
                Log.Error($"OpenXR plugin not installed ({missing} missing). Run tools/install-openxr.sh. VR stays off.");
                return;
            }

            var loader = Path.Combine(XRSession.PluginDir, "openxr_loader.dll");
            if (string.Equals(Settings.Runtime, "mock", StringComparison.OrdinalIgnoreCase))
                UseMockRuntime();

            XRDevices.Resolve();
            if (!XRSession.Initialize(loader))
                return;

        }

        /// <summary>
        /// Unity's mock OpenXR runtime: the real Khronos loader, pointed at the mock through a runtime manifest
        /// (as the OpenXR package does in the editor). No headset or VR software needed.
        /// </summary>
        static void UseMockRuntime()
        {
            var dir = Path.Combine(MelonLoader.Utils.MelonEnvironment.GameRootDirectory, "PotionVR", "MockRuntime");
            var manifest = Path.Combine(dir, "unity-mock-runtime.json");
            File.WriteAllText(manifest, "{ \"file_format_version\": \"1.0.0\", \"runtime\": { \"api_version\": \"1.0\", " +
                                        "\"name\": \"Unity Mock Runtime\", \"library_path\": \".\\\\mock_runtime.dll\" } }");
            Environment.SetEnvironmentVariable("XR_RUNTIME_JSON", manifest);
            Log.Msg($"using the mock OpenXR runtime ({manifest})");
        }

        /// <summary>After all LateUpdates, right before rendering: pump OpenXR, then the freshest head pose.</summary>
        internal static void OnBeforeRender()
        {
            _beforeRenderSeen = true;
            try
            {
                XRSession.Pump();
                if (!Active)
                    return;
                if (!VirtualGamepad.Exists)
                    VirtualGamepad.Create();
                if (XRSession.SpaceChanged)
                {
                    XRSession.SpaceChanged = false;
                    VRRig.RequestRecenter("runtime (reference space changed, e.g. the headset's own recenter)");
                }
                VRInput.Update();
                VRRig.Apply();
                HandCamera.BeforeRender();
                Vignette.Draw();
                Hands.HandView.BeforeRender();
                Hands.PotionBelt.BeforeRender();
                Hands.AimRay.Draw();
                Hands.HandMarkers.Draw();
                VRPointer.Draw();
                DesktopView.BeforeRender();
            }
            catch (Exception e) { Log.Error($"before render: {e}"); }
        }

        bool _interactWas, _dropInstead, _menuWas, _menuEaten;

        /// <summary>Game gamepad buttons the test harness holds down (actions without a VR button, like Drop).</summary>
        internal static PadButton TestButtons;

        void MapControls()
        {
            var mainRight = !Settings.Mapper.LeftHanded;
            var main = mainRight ? VRInput.Right : VRInput.Left;
            var off = mainRight ? VRInput.Left : VRInput.Right;
            var mainPad = ToPad(main);
            var gameplay = GameState.InGameplay && VRRig.InLevel;
            var context = gameplay ? PadContext.Gameplay
                : GameState.Current == Il2Cpp.eGameState.Skills ? PadContext.SkillsBoard : PadContext.Menu;

            // B ducks in the lab (toggle or hold, setting DuckToggle); in menus it is Cancel (the mapper).
            var duckable = gameplay && VRRig.DrivesHero;
            _duck.Height = Settings.DuckHeight;
            _duck.Seconds = Settings.DuckSeconds;
            _duck.Toggle = Settings.DuckToggle;
            var duckWas = _duck.Held;
            VRRig.DuckOffset = _duck.Update(main.Secondary ? 1f : 0f, duckable, Time.unscaledDeltaTime);
            if (_duck.Held != duckWas && Settings.DebugInput)
                Log.Msg($"input: duck {(_duck.Held ? "down" : "up")} (B, {(_duck.Toggle ? "toggle" : "hold")}, {Settings.DuckHeight:F2} m)");

            if (gameplay && Hands.PotionBelt.Enabled)
                mainPad.Grip = 0f; // belt: the grips hold bottles; raising is the tilt's job
            var pad = _mapper.Map(mainPad, ToPad(off), context, Time.unscaledDeltaTime);

            // The hand whose trigger moved last aims: its laser is the live one, in the lab and in menus.
            var aimRight = pad.AimMain == mainRight;
            Hands.ControllerAim.TriggerAimRight = aimRight;
            VRPointer.SetHand(aimRight, pad.Interact);
            if (VRPointer.Active)
                pad.Buttons &= ~PadButton.West; // the trigger clicks with the laser pointer in menus
            else if (pad.Interact)
            {
                // Belt: the trigger acts with the bottle in that hand (selected first); aimed at a table or the
                // floor it sets that bottle down there (the game's Drop at the aim point).
                if (!_interactWas)
                    _dropInstead = gameplay && Hands.PotionBelt.TriggerPress(aimRight);
                if (_dropInstead)
                    pad.Buttons = (pad.Buttons & ~PadButton.West) | PadButton.East;
            }
            _interactWas = pad.Interact;

            Hands.PotionBelt.Tick(ref pad, Time.unscaledDeltaTime);
            Hands.HandGestures.Apply(ref pad, Time.unscaledDeltaTime);
            if (pad.Turn != 0f)
            {
                VRRig.Turn(pad.Turn);
                if (Settings.DebugInput)
                    Log.Msg($"input: turn {pad.Turn:F1} deg");
            }
            if (pad.Recenter)
                VRRig.RequestRecenter("button");
            // The menu button closes the VR window (instead of acting on the menu below it); held, it stays eaten.
            var menuDown = main.Menu || off.Menu;
            if (menuDown && !_menuWas && VRSettingsPanel.IsOpen)
            {
                _menuEaten = true;
                VRSettingsPanel.Toggle();
            }
            if (!menuDown)
                _menuEaten = false;
            _menuWas = menuDown;
            if (_menuEaten)
                pad.Buttons &= ~PadButton.Start;
            if (Settings.DebugInput && (pad.Buttons & (PadButton.North | PadButton.Select | PadButton.LeftShoulder | PadButton.RightShoulder)) != 0)
                Log.Msg($"input: buttons {pad.Buttons} ({context})");
            pad.Buttons |= TestButtons;
            VirtualGamepad.Send(pad);
        }

        static PadIn ToPad(in HandState h) => new()
        {
            StickX = h.Stick.x, StickY = h.Stick.y, Trigger = h.Trigger, Grip = h.Grip,
            Primary = h.Primary, Secondary = h.Secondary, StickClick = h.StickClick, Menu = h.Menu,
        };
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Il2Cpp;
using PotionVR.Input;
using PotionVR.Rig;
using PotionVR.XR;
using UnityEngine;

namespace PotionVR.Test
{
    /// <summary>
    /// Runs a test script that replaces the headset and controllers with scripted values, so the mod can be exercised
    /// end to end without anyone wearing a headset. Start the game with: --vr-test path/to/script.txt
    /// (usually with --vr-runtime mock). Results go to the MelonLoader log, lines prefixed "[test]", and screenshots to
    /// the folder next to the script.
    ///
    /// Commands (one per line, # comments):
    ///   wait SECONDS                      waitstate STATE [TIMEOUT]      log TEXT
    ///   head X Y Z PITCH YAW ROLL         hand left|right X Y Z PITCH YAW ROLL
    ///   stick left|right X Y              trigger|grip left|right VALUE
    ///   button left|right primary|secondary|stick|menu 0|1
    ///   tap left|right primary|secondary|stick|menu|trigger|grip [SECONDS]
    ///   screenshot NAME                   state                          expect EXPRESSION   quit
    /// expect: state=Playing | xr=Running | inlevel=true | gamepad=true
    /// </summary>
    internal static class TestHarness
    {
        static int _heldBase;

        static readonly Queue<string> Lines = new();
        static string _dir;
        static float _waitUntil;
        static eGameState? _waitState;
        static float _waitStateUntil;
        static Action _afterWait;
        static int _failures;

        public static bool Running { get; private set; }

        public static void Load(string path)
        {
            if (!File.Exists(path))
            {
                Log.Error($"[test] script not found: {path}");
                return;
            }
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length > 0 && !line.StartsWith("#"))
                    Lines.Enqueue(line);
            }
            _dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".", "out");
            Directory.CreateDirectory(_dir);
            Running = true;
            // "realinput" anywhere in the script: keep the real headset and controllers (screenshots while playing)
            VRInput.Simulated = !Lines.Contains("realinput");
            Log.Msg($"[test] running {path} ({Lines.Count} commands), output in {_dir}");
        }

        // swing: move a simulated hand linearly over time (throws need real hand speed)
        static bool _swingRight, _swingRelease;
        static Vector3 _swingFrom, _swingTo;
        static float _swingStart, _swingEnd;

        static void TickSwing()
        {
            if (_swingEnd <= 0f)
                return;
            var t = Mathf.Clamp01((Time.unscaledTime - _swingStart) / Mathf.Max(_swingEnd - _swingStart, 1e-3f));
            var p = Vector3.Lerp(_swingFrom, _swingTo, t);
            Hand(_swingRight ? "right" : "left", (ref HandState h) =>
            {
                h.Position = h.AimPosition = p;
                if (_swingRelease && t >= 0.85f)
                    h.Grip = 0f;
            });
            if (t >= 1f)
                _swingEnd = 0f;
        }

        public static void Tick()
        {
            if (!Running)
                return;
            TickSwing();
            TickWalk();
            if (_walking)
                return;

            if (_waitState.HasValue)
            {
                if (GameState.Current == _waitState.Value)
                {
                    Log.Msg($"[test] reached state {_waitState.Value}");
                    _waitState = null;
                }
                else if (Time.unscaledTime > _waitStateUntil)
                {
                    Fail($"timeout waiting for state {_waitState.Value} (now {GameState.Current})");
                    _waitState = null;
                }
                else
                    return;
            }

            if (Time.unscaledTime < _waitUntil)
                return;
            if (_afterWait != null)
            {
                var a = _afterWait;
                _afterWait = null;
                a();
            }

            while (Lines.Count > 0 && Time.unscaledTime >= _waitUntil && !_waitState.HasValue && !_walking)
            {
                var line = Lines.Dequeue();
                try { Run(line); }
                catch (Exception e) { Fail($"'{line}': {e.Message}"); }
            }

            if (Lines.Count == 0 && Time.unscaledTime >= _waitUntil && !_waitState.HasValue && _afterWait == null && !_walking)
            {
                Log.Msg($"[test] finished, {_failures} failure(s)");
                Running = false;
            }
        }

        static void Run(string line)
        {
            var a = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            switch (a[0].ToLowerInvariant())
            {
                case "wait":
                    _waitUntil = Time.unscaledTime + F(a[1]);
                    break;
                case "waitstate":
                    _waitState = Enum.Parse<eGameState>(a[1], true);
                    _waitStateUntil = Time.unscaledTime + (a.Length > 2 ? F(a[2]) : 60f);
                    break;
                case "log":
                    Log.Msg("[test] " + line.Substring(4));
                    break;
                case "head":
                    VRInput.SimHeadPosition = V(a, 1);
                    VRInput.SimHeadRotation = Quaternion.Euler(V(a, 4));
                    break;
                case "hand":
                    Hand(a[1], (ref HandState h) =>
                    {
                        h.Tracked = true;
                        h.Position = h.AimPosition = V(a, 2);
                        h.Rotation = h.AimRotation = Quaternion.Euler(V(a, 5));
                    });
                    break;
                case "stick":
                    Hand(a[1], (ref HandState h) => h.Stick = new Vector2(F(a[2]), F(a[3])));
                    break;
                case "trigger":
                    Hand(a[1], (ref HandState h) => h.Trigger = F(a[2]));
                    break;
                case "grip":
                    Hand(a[1], (ref HandState h) => h.Grip = F(a[2]));
                    break;
                case "button":
                    SetButton(a[1], a[2], a[3] == "1");
                    break;
                case "tap":
                    SetButton(a[1], a[2], true);
                    _waitUntil = Time.unscaledTime + (a.Length > 3 ? F(a[3]) : 0.2f);
                    _afterWait = () => SetButton(a[1], a[2], false);
                    break;
                case "screenshot":
                    Screenshot(a[1]);
                    break;
                case "cam":
                    CamSet(a[1], a[2], a.Length > 3 ? a[3] : "");
                    break;
                case "uidump":
                    UiDump();
                    break;
                case "realinput":
                    break;
                case "huddump":
                    // huddump [depth]: the HUD element's descendants, their anchors and where they land on the screen
                    HudDump(a.Length > 1 ? int.Parse(a[1]) : 3);
                    break;
                case "swing":
                {
                    // swing <hand> <dx> <dy> <dz> <seconds> [release]
                    _swingRight = a[1] == "right";
                    _swingFrom = (_swingRight ? VRInput.SimRight : VRInput.SimLeft).Position;
                    _swingTo = _swingFrom + V(a, 2);
                    _swingStart = Time.unscaledTime;
                    _swingEnd = _swingStart + F(a[5]);
                    _swingRelease = a.Length > 6 && a[6] == "release";
                    _waitUntil = _swingEnd + 0.05f;
                    break;
                }
                case "tilt":
                    // tilt <left|right> <degrees>: roll the hand about its aim direction (bottle mouth sideways)
                    Hand(a[1], (ref HandState h) => { h.Rotation = h.AimRotation = h.AimRotation * Quaternion.Euler(0f, 0f, F(a[2])); });
                    break;
                case "handmode":
                    // handmode belt|row: switch the hand mode for this run (not saved)
                    Settings.HandModeOverride = a[1];
                    Log.Msg($"[test] hand mode {Settings.HandMode}");
                    break;
                case "belt":
                {
                    // belt: what the belt and each hand hold, and where the belt bottles are
                    var sb = new System.Text.StringBuilder("[test] belt " + PotionVR.Hands.PotionBelt.Describe());
                    for (var i = 0; PotionVR.Hands.PotionBelt.TryGetSlotWorld(i, out var w); i++)
                    {
                        PotionVR.Hands.PotionBelt.TryGetSlotTracking(i, out var tr);
                        sb.Append($"\n  slot {i} world {w} tracking {tr}");
                    }
                    sb.Append($"\n  duck {VRRig.DuckOffset:F2} m, head tracking {VRInput.HeadPosition}");
                    Log.Msg(sb.ToString());
                    break;
                }
                case "handbelt":
                {
                    // handbelt <left|right> <i> [dx dy dz]: put the hand on belt bottle i (tracking space offset)
                    if (!PotionVR.Hands.PotionBelt.TryGetSlotTracking(int.Parse(a[2]), out var tr)) { Fail($"handbelt: no belt slot {a[2]}"); break; }
                    var off = a.Length > 5 ? V(a, 3) : Vector3.zero;
                    Hand(a[1], (ref HandState h) => { h.Tracked = true; h.Position = h.AimPosition = tr + off; });
                    Log.Msg($"[test] handbelt {a[1]} {a[2]} at tracking {tr + off}");
                    break;
                }
                case "handat":
                {
                    // handat <left|right> <kind> [n] [dy]: put the hand on a world target (see FindTarget), dy above it
                    var n = a.Length > 3 ? int.Parse(a[3]) : 0;
                    if (!FindTarget(a[2], n, out var p, out var name, out var dist))
                        break;
                    if (a.Length > 4) p += Vector3.up * F(a[4]);
                    var tr = VRRig.WorldToTracking(p);
                    Hand(a[1], (ref HandState h) => { h.Tracked = true; h.Position = h.AimPosition = tr; });
                    Log.Msg($"[test] handat {a[1]} {a[2]} #{n}: {name} world {p} tracking {tr} ({dist:F2} m from the eye)");
                    break;
                }
                case "setpref":
                    // setpref <Key> <value as written in the cfg>: edit MelonPreferences.cfg (hot reload test)
                    Settings.EditFile(a[1], string.Join(" ", a, 2, a.Length - 2));
                    Log.Msg($"[test] edited {a[1]} in the settings file");
                    break;
                case "debuginput":
                    Settings.DebugInputOverride = a[1] == "1";
                    break;
                case "hishot":
                    // hishot <name> [fov] [handonly]: the head's view in mono at 1600x1200 (the test headsets render
                    // 320x240); handonly: just the hand layer (the main camera draws nothing)
                    HiShot(a[1], a.Length > 2 ? F(a[2]) : 90f, a.Length > 3 && a[3] == "handonly");
                    break;
                case "desktopview":
                    Settings.DesktopViewOverride = a[1];
                    break;
                case "heldbase":
                    _heldBase = PotionVR.Hands.AimTracker.Held;
                    Log.Msg($"[test] held base {_heldBase}");
                    break;
                case "quest":
                    // quest <grip pitch degrees>: grip pose derived from the aim pose like a real controller (0: off)
                    VRInput.SimGripPitch = F(a[1]);
                    break;
                case "noise":
                    // noise <0..1>: real-controller sensor noise on the simulated hands (see VRInput.SimNoise)
                    VRInput.SimNoise = F(a[1]);
                    break;
                case "handrot":
                    // handrot <left|right> <pitch> <yaw> <roll>: rotate the hand in tracking space, keep its position
                    Hand(a[1], (ref HandState h) => { h.Rotation = h.AimRotation = Quaternion.Euler(F(a[2]), F(a[3]), F(a[4])); });
                    break;
                case "pourover":
                {
                    // pourover <src left|right>: hold the source hand's bottle tilted over the other hand's bottle
                    var srcRight = a[1] == "right";
                    var other = srcRight ? VRInput.SimLeft : VRInput.SimRight;
                    var top = other.Position + other.Rotation * new Vector3(0f, 0.21f, 0f);
                    var rot = Quaternion.Euler(-10f, 0f, srcRight ? 120f : -120f);
                    var grip = top + new Vector3(0f, 0.05f, 0f) - rot * new Vector3(0f, 0.21f, 0f);
                    Hand(a[1], (ref HandState h) => { h.Tracked = true; h.Position = h.AimPosition = grip; h.Rotation = h.AimRotation = rot; });
                    Log.Msg($"[test] pourover {a[1]}: grip {grip} over {top}");
                    break;
                }
                case "haptic":
                {
                    // haptic <left|right>: real OpenXR haptic on the runtime's controller (not the simulated input)
                    var id = PotionVR.XR.XRDevices.Hand(a[1] == "right");
                    PotionVR.XR.XRDevices.Haptic(id, 0.5f, 0.1f);
                    Log.Msg($"[test] haptic sent to {a[1]} device {id}");
                    break;
                }
                case "pointat":
                {
                    // pointat <left|right> <kind> [n]: turn that hand's laser onto a world target (the hand stays put)
                    var n = a.Length > 3 ? int.Parse(a[3]) : 0;
                    if (!FindTarget(a[2], n, out var p, out var name, out _))
                        break;
                    var from = VRRig.TrackingToWorld((a[1] == "left" ? VRInput.SimLeft : VRInput.SimRight).AimPosition);
                    var rot = Quaternion.LookRotation(Quaternion.Inverse(VRRig.TrackingToWorldRotation) * (p - from).normalized, Vector3.up);
                    Hand(a[1], (ref HandState h) => { h.Tracked = true; h.AimRotation = rot; });
                    Log.Msg($"[test] pointat {a[1]} {a[2]} #{n}: {name} at {p} ({(p - from).magnitude:F2} m from the hand)");
                    break;
                }
                case "padtap":
                {
                    // padtap <PadButton> [seconds]: press a game gamepad button directly (actions without a VR button)
                    var b = (PotionVR.Input.PadButton)System.Enum.Parse(typeof(PotionVR.Input.PadButton), a[1]);
                    VRMod.TestButtons |= b;
                    _waitUntil = Time.unscaledTime + (a.Length > 2 ? F(a[2]) : 0.2f);
                    _afterWait = () => VRMod.TestButtons &= ~b;
                    break;
                }
                case "aimat":
                    AimAt(a[1], a.Length > 2 ? int.Parse(a[2]) : 0);
                    break;
                case "walkto":
                    WalkTo(a[1], int.Parse(a[2]), F(a[3]), a.Length > 4 ? F(a[4]) : 15f);
                    break;
                case "raycast":
                {
                    if (!PotionVR.Hands.ControllerAim.TryGetRay(out var o, out var r)) { Log.Msg("[test] raycast: no ray"); break; }
                    var hits = Physics.RaycastAll(o, r * Vector3.forward, 6f, ~0, QueryTriggerInteraction.Collide);
                    var sb = new System.Text.StringBuilder($"[test] raycast from {o} dir {r * Vector3.forward}:");
                    var list = new System.Collections.Generic.List<RaycastHit>();
                    foreach (var h in hits) list.Add(h);
                    list.Sort((x, y) => x.distance.CompareTo(y.distance));
                    foreach (var h in list)
                        sb.Append($"\n  {h.distance:F2} m {Diagnostics.Path(h.collider.transform)} layer={h.collider.gameObject.layer} trigger={h.collider.isTrigger}");
                    Log.Msg(sb.ToString());
                    break;
                }
                case "aimcheck":
                    Log.Msg("[test] " + PotionVR.Hands.AimDiagnostics.Report());
                    if (a.Length > 1)
                    {
                        var max = F(a[1]);
                        // 1) the ray the game's aim sensor really used must be the drawn one
                        var gameOff = PotionVR.Hands.AimDiagnostics.GameRayAngle();
                        if (!(gameOff <= 2f))
                            Fail($"aimcheck: the game's aim ray is {gameOff:F1} deg off the drawn ray");
                        // 2) a focused target must lie on it (with a full hand the game targets surfaces: nothing focused)
                        var ang = PotionVR.Hands.AimDiagnostics.FocusAngle();
                        if (float.IsNaN(ang))
                            Log.Msg($"[test] ok game ray {gameOff:F1} deg off the drawn ray; nothing focused");
                        else if (!(ang <= max))
                            Fail($"aimcheck: focused target is {ang:F1} deg off the ray (max {a[1]})");
                        else
                            Log.Msg($"[test] ok game ray {gameOff:F1} deg off the drawn ray, focused target within {ang:F1} deg");
                    }
                    break;
                case "aimdebug":
                    PotionVR.Hands.ControllerAim.Debug = a[1] == "1";
                    PotionVR.Hands.HandGestures.Debug = a[1] == "1";
                    break;
                case "handslot":
                {
                    // handslot <i>: the game's number-key hand slot action (HeroHandSlotResolver), called directly
                    var hero = VRRig.Hero;
                    var resolver = hero != null ? hero.GetComponentInChildren<Il2CppCodeBase.Components.Hero.HeroHandSlotResolver>() : null;
                    if (resolver == null) { Fail("handslot: no resolver"); break; }
                    Log.Msg($"[test] handslot {a[1]} (can resolve {resolver.CanResolve()})");
                    resolver.HandSlot_Performed(int.Parse(a[1]));
                    break;
                }
                case "fillapron":
                {
                    // fillapron <n>: take the n nearest loose bottles with the game's grab (hand row first, then the apron)
                    var hero = VRRig.Hero;
                    var picker = hero._picker;
                    var list = new List<Il2CppCodeBase.Components.Potions.PotionFacade>();
                    foreach (var potion in UnityEngine.Object.FindObjectsByType<Il2CppCodeBase.Components.Potions.PotionFacade>(FindObjectsSortMode.None))
                        if (potion != null && !potion.IsViewModel && !potion.transform.IsChildOf(hero.transform) && potion.GetComponentInParent<Il2CppCodeBase.Components.Slots.SlotFacade>() == null)
                            list.Add(potion);
                    list.Sort((x, y) => (x.transform.position - hero.transform.position).sqrMagnitude.CompareTo((y.transform.position - hero.transform.position).sqrMagnitude));
                    var taken = 0;
                    foreach (var potion in list)
                    {
                        if (taken >= int.Parse(a[1])) break;
                        var ok = picker.HasHandRoom ? picker.Grab(potion, null) : picker.HasApronRoom && picker.GrabIntoApron(potion, null);
                        if (ok) taken++;
                        Log.Msg($"[test] fillapron: {potion.name}#{potion.Uid} -> {ok} ({(picker.HasHandRoom ? "hand room" : picker.HasApronRoom ? "apron room" : "full")})");
                    }
                    break;
                }
                case "grabuid":
                {
                    // grabuid <uid>: HeroPotionPicker.Grab called directly (physical-grab research)
                    var hero = VRRig.Hero;
                    foreach (var potion in UnityEngine.Object.FindObjectsByType<Il2CppCodeBase.Components.Potions.PotionFacade>(FindObjectsSortMode.None))
                    {
                        if (potion.Uid != int.Parse(a[1])) continue;
                        var slot = potion.GetComponentInParent<Il2CppCodeBase.Components.Slots.SlotFacade>();
                        var dist = (potion.transform.position - hero.transform.position).magnitude;
                        var ok = hero._picker.Grab(potion, slot);
                        Log.Msg($"[test] grabuid {a[1]}: Grab -> {ok} (slot {(slot != null ? slot.name : "-")}, {dist:F1} m away)");
                    }
                    break;
                }
                case "overlap":
                {
                    // overlap <uid> <radius>: what a sphere at the potion finds (physical-grab research)
                    foreach (var potion in UnityEngine.Object.FindObjectsByType<Il2CppCodeBase.Components.Potions.PotionFacade>(FindObjectsSortMode.None))
                    {
                        if (potion.Uid != int.Parse(a[1])) continue;
                        var hits = Physics.OverlapSphere(potion.transform.position + Vector3.up * 0.08f, F(a[2]), ~0, QueryTriggerInteraction.Collide);
                        var sb = new System.Text.StringBuilder($"[test] overlap at {a[1]}:");
                        foreach (var h in hits)
                        {
                            var pf = h.GetComponentInParent<Il2CppCodeBase.Components.Potions.PotionFacade>();
                            sb.Append($"\n  {Diagnostics.Path(h.transform)} layer={h.gameObject.layer} trigger={h.isTrigger} potion={(pf != null ? pf.Uid.ToString() : "-")}");
                        }
                        Log.Msg(sb.ToString());
                    }
                    break;
                }
                case "liquid":
                    PotionVR.Test.Mechanics.Of(int.Parse(a[1]));
                    break;
                case "mech":
                    PotionVR.Test.Mechanics.Dump(a.Length > 1 ? int.Parse(a[1]) : 8);
                    break;
                case "tree":
                {
                    var go = GameObject.Find(a[1]);
                    if (go == null) Log.Msg($"[test] tree: {a[1]} not found");
                    else Diagnostics.DumpTree(go.transform, a.Length > 2 ? int.Parse(a[2]) : 4);
                    break;
                }
                case "cameras":
                    Diagnostics.DumpCameras();
                    break;
                case "uishot":
                    UiShot(a[1]);
                    break;
                case "menuwidth":
                    // menuwidth UNITS: world-lock menu canvases this many units wide (0: as the mod does); simulates a
                    // headset whose eye texture gives the canvas another shape (Quest 2 over WiVRn: 982 x 1080)
                    PotionVR.UI.VRMenus.TestWidth = F(a[1]);
                    Log.Msg($"[test] menu canvas width {(PotionVR.UI.VRMenus.TestWidth > 0 ? a[1] : "as the mod does")} (next time a menu opens)");
                    break;
                case "uipoint":
                {
                    // uipoint <left|right> NAME: point that hand's laser at the active UI element called NAME
                    var ui = PotionVR.UI.VRMenus.UiCamera;
                    RectTransform found = null;
                    foreach (var panel in PotionVR.UI.VRMenus.Panels)
                        foreach (var rt in panel.GetComponentsInChildren<RectTransform>(false))
                            if (rt.name == a[2])
                                found = rt;
                    if (ui == null || found == null) { Fail($"uipoint: {a[2]} not shown"); break; }
                    var target = found.TransformPoint(found.rect.center);
                    var hs = a[1] == "left" ? VRInput.SimLeft : VRInput.SimRight;
                    var from = ui.ToWorld(hs.AimPosition);
                    var rot = Quaternion.Inverse(ui.ToWorld(Quaternion.identity)) * Quaternion.LookRotation((target - from).normalized, Vector3.up);
                    Hand(a[1], (ref HandState h) => { h.Tracked = true; h.AimRotation = rot; });
                    Log.Msg($"[test] uipoint {a[1]} {a[2]}: {Diagnostics.Path(found)}");
                    break;
                }
                case "vrsettings":
                    // vrsettings: the VR settings panel and its values
                    Log.Msg("[test] vrsettings " + PotionVR.UI.VRSettingsPanel.Describe());
                    {
                        var sbl = new System.Text.StringBuilder("[test] sorting layers:");
                        foreach (var l in SortingLayer.layers)
                            sbl.Append($" {l.name}({l.id}, value {l.value})");
                        Log.Msg(sbl.ToString());
                    }
                    break;
                case "vrpoint":
                {
                    // vrpoint <left|right> <entry|setting id> [-1|1]: point that hand's laser at the VR settings entry or a row's arrow
                    var dir = a.Length > 3 ? int.Parse(a[3]) : 1;
                    var ui = PotionVR.UI.VRMenus.UiCamera;
                    if (ui == null || !PotionVR.UI.VRSettingsPanel.TryGetButton(a[2], dir, out var target)) { Fail($"vrpoint: {a[2]} not shown"); break; }
                    var hs = a[1] == "left" ? VRInput.SimLeft : VRInput.SimRight;
                    var from = ui.ToWorld(hs.AimPosition);
                    var rot = Quaternion.Inverse(ui.ToWorld(Quaternion.identity)) * Quaternion.LookRotation((target - from).normalized, Vector3.up);
                    Hand(a[1], (ref HandState h) => { h.Tracked = true; h.AimRotation = rot; });
                    Log.Msg($"[test] vrpoint {a[1]} {a[2]} {dir}: {target} ({(target - from).magnitude:F2} m)");
                    break;
                }
                case "vessels":
                {
                    // vessels: neck point and mesh top of the nearest loose bottle and beaker (pour-over geometry)
                    var sb = new System.Text.StringBuilder("[test] vessels");
                    var seen = new HashSet<string>();
                    foreach (var p in UnityEngine.Object.FindObjectsByType<Il2CppCodeBase.Components.Potions.PotionFacade>(FindObjectsSortMode.None))
                    {
                        if (p == null || p.IsViewModel || !seen.Add(p.name))
                            continue;
                        var top = float.MinValue;
                        foreach (var mf in p.GetComponentsInChildren<MeshFilter>(true))
                        {
                            if (mf.sharedMesh == null) continue;
                            var b = mf.sharedMesh.bounds;
                            for (var k = 0; k < 8; k++)
                            {
                                var c = new Vector3((k & 1) != 0 ? b.max.x : b.min.x, (k & 2) != 0 ? b.max.y : b.min.y, (k & 4) != 0 ? b.max.z : b.min.z);
                                top = Mathf.Max(top, p.transform.InverseTransformPoint(mf.transform.TransformPoint(c)).y);
                            }
                        }
                        sb.Append($"\n  {p.name}#{p.Uid}: neck {p.NeckLocalOffset} mesh top {top:F3} (local), lossy scale {p.transform.lossyScale.x:F3}, neck transform {(p.Neck != null ? p.transform.InverseTransformPoint(p.Neck.position).ToString() : "-")}");
                    }
                    Log.Msg(sb.ToString());
                    break;
                }
                case "highlight":
                    // highlight: the outline requests (per context) on the bottles the game or the hands highlight
                    Log.Msg("[test] highlight " + PotionVR.Hands.HandHighlight.Describe());
                    break;
                case "state":
                    State();
                    break;
                case "expect":
                    Expect(a[1]);
                    break;
                case "quit":
                    Log.Msg($"[test] quit, {_failures} failure(s)");
                    Running = false;
                    Application.Quit();
                    break;
                default:
                    Fail($"unknown command: {line}");
                    break;
            }
        }

        delegate void HandEdit(ref HandState h);

        static void Hand(string which, HandEdit edit)
        {
            if (which == "left") edit(ref VRInput.SimLeft);
            else edit(ref VRInput.SimRight);
        }

        static void SetButton(string hand, string button, bool down)
        {
            Hand(hand, (ref HandState h) =>
            {
                switch (button)
                {
                    case "primary": h.Primary = down; break;
                    case "secondary": h.Secondary = down; break;
                    case "stick": h.StickClick = down; break;
                    case "menu": h.Menu = down; break;
                    case "trigger": h.Trigger = down ? 1f : 0f; break;
                    case "grip": h.Grip = down ? 1f : 0f; break;
                    default: throw new ArgumentException("unknown button " + button);
                }
            });
        }

        /// <summary>Experiment on a camera: cam &lt;name&gt; post|xr|enabled|mask|clear|unstack|stereo &lt;value&gt;</summary>
        static void CamSet(string name, string prop, string value)
        {
            foreach (var c in Camera.allCameras)
            {
                if (c.name != name)
                    continue;
                var urp = c.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                switch (prop)
                {
                    case "post": urp.renderPostProcessing = value == "1"; break;
                    case "xr": urp.allowXRRendering = value == "1"; break;
                    case "enabled": c.enabled = value == "1"; break;
                    case "mask": c.cullingMask = System.Convert.ToInt32(value, 16); break;
                    case "clear": c.clearFlags = value == "color" ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox; c.backgroundColor = Color.magenta; break;
                    case "unstack": urp.cameraStack.Clear(); break;
                    case "stereo": c.stereoTargetEye = value == "none" ? StereoTargetEyeMask.None : StereoTargetEyeMask.Both; break;
                }
                Log.Msg($"[test] cam {name} {prop} {value}");
            }
        }

        static void HudDump(int depth)
        {
            var sb = new System.Text.StringBuilder("[test] huddump");
            foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!c.isRootCanvas || c.renderMode == RenderMode.WorldSpace)
                    continue;
                sb.Append($"\n  canvas {Diagnostics.Path(c.transform)} mode={c.renderMode} on={c.isActiveAndEnabled}");
                for (var i = 0; i < c.transform.childCount; i++)
                    HudDumpRt(sb, c, c.transform.GetChild(i), 1, depth);
            }
            Log.Msg(sb.ToString());
        }

        static void HudDumpRt(System.Text.StringBuilder sb, Canvas c, Transform t, int level, int depth)
        {
            var rt = t.GetComponent<RectTransform>();
            if (rt == null || !t.gameObject.activeInHierarchy)
                return;
            var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
            rt.GetWorldCorners(corners);
            var cam = c.renderMode == RenderMode.ScreenSpaceCamera ? c.worldCamera : null;
            // Degrees right of / above the camera's forward axis (screen-space overlay: fraction of the screen).
            Vector2 Vp(Vector3 w)
            {
                if (cam == null)
                    return new Vector2(w.x / Screen.width, w.y / Screen.height);
                var l = cam.transform.InverseTransformPoint(w);
                return new Vector2(Mathf.Atan2(l.x, l.z), Mathf.Atan2(l.y, l.z)) * Mathf.Rad2Deg;
            }
            var lo = Vp(corners[0]); var hi = Vp(corners[2]);
            sb.Append($"\n  {new string(' ', level * 2)}{t.name} amin={rt.anchorMin} amax={rt.anchorMax} pivot={rt.pivot} pos={rt.anchoredPosition} size={rt.sizeDelta} deg x {lo.x:F1}..{hi.x:F1} y {lo.y:F1}..{hi.y:F1}");
            if (level < depth)
                for (var i = 0; i < t.childCount; i++)
                    HudDumpRt(sb, c, t.GetChild(i), level + 1, depth);
        }

        static void UiDump()
        {
            var sb = new System.Text.StringBuilder("[test] uidump");
            foreach (var c in Camera.allCameras)
            {
                if (c.stereoEnabled)
                {
                    // Where the left eye's view puts a point 2 m in front of this camera (overlay cameras under XR).
                    var probe = c.transform.position + c.transform.forward * 2f;
                    sb.Append($"\n  view {c.name}: probe -> {c.GetStereoViewMatrix(Camera.StereoscopicEye.Left).MultiplyPoint(probe)} (mono {c.worldToCameraMatrix.MultiplyPoint(probe)})");
                }
                sb.Append($"\n  cam {Diagnostics.Path(c.transform)} pos={c.transform.position} rot={c.transform.eulerAngles} fov={c.fieldOfView} clip={c.nearClipPlane}-{c.farClipPlane} mask={c.cullingMask:X} eye={c.stereoTargetEye} px={c.pixelWidth}x{c.pixelHeight} stereo={c.stereoEnabled}");
            }
            foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!c.isRootCanvas)
                    continue;
                var rt = c.GetComponent<RectTransform>();
                sb.Append($"\n  canvas {Diagnostics.Path(c.transform)} on={c.isActiveAndEnabled} mode={c.renderMode} cam={(c.worldCamera != null ? c.worldCamera.name : "-")} layer={c.gameObject.layer} order={c.sortingOrder} pos={c.transform.position} rot={c.transform.eulerAngles} scale={c.transform.lossyScale.x:F5} size={rt.sizeDelta} sf={c.scaleFactor} plane={c.planeDistance}");
                var gr = c.GetComponent<UnityEngine.UI.GraphicRaycaster>();
                sb.Append(gr != null ? $" raycaster(block={gr.blockingObjects} rev={gr.ignoreReversedGraphics})" : " no-raycaster");
            }
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es != null)
            {
                sb.Append($"\n  eventsystem {Diagnostics.Path(es.transform)} selected={(es.currentSelectedGameObject != null ? es.currentSelectedGameObject.name : "-")}");
                var m = es.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
                if (m != null)
                    sb.Append($" module point={(m.point != null ? m.point.action?.bindings.Count.ToString() : "-")} click={(m.leftClick != null && m.leftClick.action != null ? m.leftClick.action.name : "-")} behavior={m.pointerBehavior} actions={(m.actionsAsset != null ? m.actionsAsset.name : "-")}");
                if (m != null && m.point != null && m.point.action != null)
                    foreach (var b in m.point.action.bindings)
                        sb.Append($"\n    point binding {b.effectivePath}");
                if (m != null && m.leftClick != null && m.leftClick.action != null)
                    foreach (var b in m.leftClick.action.bindings)
                        sb.Append($"\n    click binding {b.effectivePath}");
            }
            foreach (var d in UnityEngine.InputSystem.InputSystem.devices)
                sb.Append($"\n  device #{d.deviceId} {d.name} layout={d.layout} enabled={d.enabled} updated={d.lastUpdateTime:F1}");
            sb.Append($"\n  scheme {Diagnostics.ControlScheme()}");
            sb.Append($"\n  cursor lock={Cursor.lockState} visible={Cursor.visible} mouse={(UnityEngine.InputSystem.Mouse.current != null ? UnityEngine.InputSystem.Mouse.current.name : "-")}");
            Log.Msg(sb.ToString());
        }

        /// <summary>
        /// aimat slot|potion [n]: point the right hand (from the head) and the head at the n-th nearest slot holding a
        /// potion, or the n-th nearest loose potion, and log it.
        /// </summary>
        static bool FindTarget(string kind, int n, out Vector3 point, out string name, out float distance)
        {
            point = default; name = null; distance = 0f;
            var hero = VRRig.Hero;
            if (hero == null) { Fail($"{kind}: no hero"); return false; }
            var eye = VRRig.Camera != null ? VRRig.Camera.transform.position : hero.transform.position;
            var feet = hero.transform.position.y;
            var targets = new System.Collections.Generic.List<(float d, Vector3 p, string name)>();
            if (kind.StartsWith("uid"))
            {
                // uid<n>: one potion or vat by its uid (n is ignored)
                var uid = int.Parse(kind.Substring(3));
                foreach (var potion in UnityEngine.Object.FindObjectsByType<Il2CppCodeBase.Components.Potions.PotionFacade>(FindObjectsSortMode.None))
                    if (potion.Uid == uid)
                    {
                        var p = potion.transform.position + Vector3.up * 0.06f;
                        targets.Add(((p - eye).magnitude, p, Diagnostics.Path(potion.transform)));
                    }
                foreach (var vat in UnityEngine.Object.FindObjectsByType<Il2CppCodeBase.Components.Vats.VatFacade>(FindObjectsSortMode.None))
                    if (vat.Uid == uid)
                    {
                        var p = vat.transform.position + Vector3.up * 0.5f;
                        targets.Add(((p - eye).magnitude, p, Diagnostics.Path(vat.transform)));
                    }
                n = 0;
            }
            else if (kind == "pourable")
            {
                // shelved bottles within reach height that the raised bottle can pour into now (the game's own check)
                var d = PotionVR.Hands.AimTracker.Data;
                var source = d != null ? d.RaisedPotion.Value : null;
                var pourer = hero.GetComponentInChildren<Il2CppCodeBase.Components.Hero.HeroShelvedPotionPourer>();
                if (source == null || pourer == null) { Fail($"pourable: raised {(source != null ? source.name : "-")}, pourer {(pourer != null)}"); return false; }
                foreach (var slot in UnityEngine.Object.FindObjectsByType<Il2CppCodeBase.Components.Slots.SlotFacade>(FindObjectsSortMode.None))
                {
                    var potion = slot._potion;
                    if (potion == null)
                        continue;
                    var p = potion.transform.position + Vector3.up * 0.06f;
                    if (p.y < feet + 0.4f || p.y > feet + 1.8f || !pourer.CanPourIn(source, slot))
                        continue;
                    targets.Add(((p - eye).magnitude, p, Diagnostics.Path(potion.transform) + " uid " + potion.Uid));
                }
            }
            else if (kind == "freeslot")
            {
                // empty shelf slots within reach height
                foreach (var slot in UnityEngine.Object.FindObjectsByType<Il2CppCodeBase.Components.Slots.SlotFacade>(FindObjectsSortMode.None))
                {
                    var p = slot.transform.position;
                    if (slot._potion != null || p.y < feet + 0.4f || p.y > feet + 2.0f)
                        continue;
                    targets.Add(((p - eye).magnitude, p, Diagnostics.Path(slot.transform)));
                }
            }
            else if (kind.StartsWith("slot"))
            {
                foreach (var slot in UnityEngine.Object.FindObjectsByType<Il2CppCodeBase.Components.Slots.SlotFacade>(FindObjectsSortMode.None))
                {
                    var p = slot.transform.position;
                    if (kind == "slotlow" && (p.y < feet + 0.4f || p.y > feet + 2.2f))
                        continue;
                    targets.Add(((p - eye).magnitude, p, Diagnostics.Path(slot.transform)));
                }
            }
            else if (kind == "vat")
            {
                foreach (var vat in UnityEngine.Object.FindObjectsByType<Il2CppCodeBase.Components.Vats.VatFacade>(FindObjectsSortMode.None))
                {
                    var p = vat.transform.position + Vector3.up * 0.5f;
                    targets.Add(((p - eye).magnitude, p, Diagnostics.Path(vat.transform)));
                }
            }
            else
            {
                foreach (var potion in UnityEngine.Object.FindObjectsByType<Il2CppCodeBase.Components.Potions.PotionFacade>(FindObjectsSortMode.None))
                {
                    if (potion.transform.IsChildOf(hero.transform))
                        continue;
                    var p = potion.transform.position + Vector3.up * 0.06f;
                    if (kind == "shelved" && potion.transform.parent != null && !Diagnostics.Path(potion.transform).Contains("Slot"))
                        continue;
                    targets.Add(((p - eye).magnitude, p, Diagnostics.Path(potion.transform)));
                }
            }
            targets.Sort((x, y) => x.d.CompareTo(y.d));
            if (n >= targets.Count) { Fail($"{kind}: only {targets.Count} found"); return false; }
            (distance, point, name) = targets[n];
            return true;
        }

        /// <summary>
        /// aimat slot|slotlow|potion|shelved [n]: point the right hand (from the head) and the head at the n-th nearest
        /// slot (slotlow: within reach height), loose potion, or potion on a shelf.
        /// </summary>
        static void AimAt(string kind, int n)
        {
            if (!FindTarget(kind, n, out var p, out var name, out var d))
                return;
            var eye = VRRig.Camera.transform.position;
            var dirTracking = Quaternion.Inverse(VRRig.TrackingToWorldRotation) * (p - eye).normalized;
            var rot = Quaternion.LookRotation(dirTracking, Vector3.up);
            VRInput.SimHeadRotation = rot;
            VRInput.SimRight.Tracked = true;
            VRInput.SimRight.Position = VRInput.SimRight.AimPosition = VRInput.SimHeadPosition;
            VRInput.SimRight.Rotation = VRInput.SimRight.AimRotation = rot;
            Log.Msg($"[test] aimat {kind} #{n}: {name} at {p} ({d:F2} m)");
        }

        // walkto <kind> <n> <stop distance> [timeout]: face the target and walk until close enough (flat distance)
        static Vector3 _walkTarget;
        static float _walkStop, _walkUntil;
        static bool _walking;

        static void WalkTo(string kind, int n, float stop, float timeout)
        {
            if (!FindTarget(kind, n, out _walkTarget, out var name, out var d))
                return;
            _walkStop = stop;
            _walkUntil = Time.unscaledTime + timeout;
            _walking = true;
            Log.Msg($"[test] walkto {kind} #{n}: {name} at {_walkTarget} ({d:F2} m)");
        }

        static void TickWalk()
        {
            if (!_walking)
                return;
            var hero = VRRig.Hero;
            var flat = hero != null ? _walkTarget - hero.transform.position : Vector3.zero;
            flat.y = 0f;
            if (hero == null || flat.magnitude <= _walkStop || Time.unscaledTime > _walkUntil)
            {
                _walking = false;
                VRInput.SimLeft.Stick = Vector2.zero;
                Log.Msg($"[test] walkto done, {flat.magnitude:F2} m left");
                return;
            }
            var yawWorld = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            VRInput.SimHeadRotation = Quaternion.Euler(0f, yawWorld - VRRig.TrackingToWorldRotation.eulerAngles.y, 0f);
            VRInput.SimLeft.Stick = new Vector2(0f, flat.magnitude > _walkStop + 1f ? 1f : 0.4f);
        }

        static void Screenshot(string name)
        {
            var desktop = Path.Combine(_dir, name + "_desktop.png");
            ScreenCapture.CaptureScreenshot(desktop);
            Log.Msg($"[test] screenshot {desktop}");
            var spec = PotionVR.Rig.DesktopView.SpectatorTexture;
            if (spec != null)
            {
                SaveTexture(spec, Path.Combine(_dir, name + "_spectator.png"));
                Log.Msg($"[test] spectator {PotionVR.Rig.DesktopView.SpectatorInfo}");
            }
            var display = XRSession.Display;
            if (display == null || !display.running)
                return;
            for (var pass = 0; pass < display.GetRenderPassCount() && pass < 2; pass++)
            {
                try
                {
                    var rt = display.GetRenderTextureForRenderPass(pass);
                    if (rt == null)
                        continue;
                    var previous = RenderTexture.active;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    tex.Apply();
                    RenderTexture.active = previous;
                    var file = Path.Combine(_dir, $"{name}_eye{pass}.png");
                    File.WriteAllBytes(file, ImageConversion.EncodeToPNG(tex));
                    UnityEngine.Object.Destroy(tex);
                    Log.Msg($"[test] screenshot {file} ({rt.width}x{rt.height})");
                }
                catch (Exception e) { Log.Warn($"[test] eye screenshot {pass}: {e.Message}"); }
            }
        }

        /// <summary>A sharp picture of the world-locked menu panel (the eye textures of the simulated headset are tiny).</summary>
        static void UiShot(string name)
        {
            Canvas canvas = null;
            foreach (var c in PotionVR.UI.VRMenus.Panels)
                canvas = c;
            if (canvas == null) { Fail("uishot: no menu panel"); return; }
            var rt = canvas.GetComponent<RectTransform>();
            var size = Vector2.Scale(rt.rect.size, canvas.transform.lossyScale);
            const float fov = 40f, aspect = 16f / 9f;
            var tan = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            var dist = Mathf.Max(size.y * 0.5f / tan, size.x * 0.5f / (tan * aspect)) * 1.05f;
            var go = new GameObject("PotionVR UiShot");
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.fieldOfView = fov;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = ~0;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = dist * 2f;
            var center = rt.TransformPoint(rt.rect.center);
            go.transform.SetPositionAndRotation(center - canvas.transform.forward * dist, canvas.transform.rotation);
            var target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var eventCam = canvas.worldCamera;
            try
            {
                cam.targetTexture = target;
                cam.Render();
                SaveTexture(target, Path.Combine(_dir, name + "_ui.png"));
            }
            catch (Exception e) { Fail($"uishot: {e.Message}"); }
            finally
            {
                canvas.worldCamera = eventCam;
                cam.targetTexture = null;
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(go);
            }
        }

        static void HiShot(string name, float fov, bool handOnly)
        {
            var cam = VRRig.Camera;
            if (cam == null) { Fail("hishot: no camera"); return; }
            var urp = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            var stack = urp != null ? urp.cameraStack : null;
            var overlays = new System.Collections.Generic.List<(Camera c, Vector3 p, Quaternion r, float fov)>();
            if (stack != null)
                for (var i = 0; i < stack.Count; i++)
                    if (stack[i] != null && stack[i].name == "HandOverlayCamera")
                        overlays.Add((stack[i], stack[i].transform.position, stack[i].transform.rotation, stack[i].fieldOfView));
            var target = new RenderTexture(1600, 1200, 24, RenderTextureFormat.ARGB32);
            var xr = urp != null && urp.allowXRRendering;
            var camFov = cam.fieldOfView;
            var mask = cam.cullingMask;
            try
            {
                if (handOnly) cam.cullingMask = 0;
                if (urp != null) urp.allowXRRendering = false;
                cam.fieldOfView = fov;
                foreach (var o in overlays)
                {
                    o.c.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
                    o.c.fieldOfView = fov;
                }
                cam.targetTexture = target;
                cam.Render();
                SaveTexture(target, Path.Combine(_dir, name + "_hi.png"));
            }
            catch (Exception e) { Fail($"hishot: {e.Message}"); }
            finally
            {
                cam.targetTexture = null;
                cam.fieldOfView = camFov;
                cam.cullingMask = mask;
                if (urp != null) urp.allowXRRendering = xr;
                foreach (var o in overlays)
                {
                    o.c.transform.SetPositionAndRotation(o.p, o.r);
                    o.c.fieldOfView = o.fov;
                }
                UnityEngine.Object.Destroy(target);
            }
        }

        static void SaveTexture(RenderTexture rt, string file)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(file, ImageConversion.EncodeToPNG(tex));
            UnityEngine.Object.Destroy(tex);
            Log.Msg($"[test] screenshot {file}");
        }

        static void State()
        {
            var cam = VRRig.Camera;
            var hero = VRRig.Hero;
            var look = VRRig.Look;
            Log.Msg($"[test] state game={GameState.Current} xr={XRSession.Current} inLevel={VRRig.InLevel} gamepad={VirtualGamepad.Exists}" +
                    $" cam={(cam != null ? $"{cam.transform.position} {cam.transform.eulerAngles}" : "-")}" +
                    $" hero={(hero != null ? hero.transform.position.ToString() : "-")}" +
                    $" look={(look != null ? $"yaw {look._yaw:F1} pitch {look._pitch:F1}" : "-")} rigYaw={VRRig.Yaw:F1}" +
                    (hero != null ? $" heroRot={hero.transform.eulerAngles} camFwd={hero.GetCameraForward()} eye={(look._eye != null ? look._eye.eulerAngles.ToString() : "-")} moveDir={hero._mover.CalculateMoveDirection()}" : "") +
                    $" vignette={Vignette.Degrees:F0}{(hero != null ? $" speed={new Vector2(hero.Mover.Velocity.x, hero.Mover.Velocity.z).magnitude:F2} sprint={hero.Mover.IsSprinting}" : "")}" +
                    $" held={PotionVR.Hands.AimTracker.Held} raised={PotionVR.Hands.AimTracker.Raised} pour={PotionVR.Hands.AimTracker.PourMode}" +
                    $" tilt={PotionVR.Hands.HandGestures.TiltDegrees:F0} vel={PotionVR.Hands.HandGestures.Velocity.magnitude:F1} thrown={PotionVR.Hands.HandGestures.LastThrow}" +
                    $" aim={PotionVR.Hands.AimTracker.Target}/{PotionVR.Hands.AimTracker.Confirm} on {PotionVR.Hands.AimTracker.Focused} {PotionVR.Hands.AimRay.Describe()}");
        }

        /// <summary>kv: the wanted window name part; returns it when an open window matches, else the open windows.</summary>
        static string OpenWindows(string want)
        {
            var root = GameObject.Find("UISetup(Clone)/WindowsContainerCanvas");
            if (root == null)
                return "no window canvas";
            var names = new System.Collections.Generic.List<string>();
            for (var i = 0; i < root.transform.childCount; i++)
            {
                var c = root.transform.GetChild(i);
                if (!c.gameObject.activeInHierarchy)
                    continue;
                if (c.name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0)
                    return want;
                names.Add(c.name);
            }
            return string.Join(",", names);
        }

        static void Expect(string expression)
        {
            var kv = expression.Split('=');
            var actual = kv[0].StartsWith("setting:") ? Settings.Get(kv[0].Substring(8)) : kv[0] switch
            {
                "state" => GameState.Current.ToString(),
                "xr" => XRSession.Current.ToString(),
                "inlevel" => VRRig.InLevel.ToString().ToLowerInvariant(),
                "vrwindow" => PotionVR.UI.VRSettingsPanel.IsOpen ? "open" : "closed",
                "gamepad" => VirtualGamepad.Exists.ToString().ToLowerInvariant(),
                "aim" => PotionVR.Hands.AimTracker.Target.ToString(),
                "raised" => (PotionVR.Hands.AimTracker.Raised != "-").ToString().ToLowerInvariant(),
                // held=N absolute; held=+N / -N relative to the count at "heldbase" (independent of the save)
                "held" => kv[1].StartsWith("+") || kv[1].StartsWith("-")
                    ? (PotionVR.Hands.AimTracker.Held - _heldBase).ToString("+0;-0;+0")
                    : PotionVR.Hands.AimTracker.Held.ToString(),
                "lefthand" => PotionVR.Hands.PotionBelt.Describe().Contains("left=-") ? "empty" : "full",
                "righthand" => PotionVR.Hands.PotionBelt.Describe().Contains("right=-") ? "empty" : "full",
                "thrown" => (PotionVR.Hands.HandGestures.LastThrow != "-").ToString().ToLowerInvariant(),
                "window" => OpenWindows(kv[1]),
                "beltdrop" => PotionVR.Hands.PotionBelt.S.Drop.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
                "xrdevices" => PotionVR.Input.XRDeviceGuard.EnabledCount() == 0 ? "disabled" : "enabled",
                "duck" => VRRig.DuckOffset > 0.3f ? "down" : "up",
                "dot" => PotionVR.Hands.AimRay.DotState,
                "aimhand" => PotionVR.Hands.ControllerAim.AimRight ? "right" : "left",
                "selected" => PotionVR.Hands.AimTracker.Data != null ? PotionVR.Hands.AimTracker.Data.SelectedIndex.Value.ToString() : "?",
                "recenters" => VRRig.RecenterCount.ToString(),
                // vignette=<clear half-angle in whole degrees>: 70 is open (none)
                "vignette" => Mathf.RoundToInt(Vignette.Degrees).ToString(),
                _ => "?",
            };
            if (string.Equals(actual, kv[1], StringComparison.OrdinalIgnoreCase))
                Log.Msg($"[test] ok {expression}");
            else
                Fail($"expected {expression}, got {actual}");
        }

        static void Fail(string message)
        {
            _failures++;
            Log.Error("[test] FAIL " + message);
        }

        static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        static Vector3 V(string[] a, int i) => new(F(a[i]), F(a[i + 1]), F(a[i + 2]));
    }
}

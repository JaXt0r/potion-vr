using System.Collections.Generic;
using PotionVR.Input;
using PotionVR.Rig;
using UnityEngine;

namespace PotionVR.UI
{
    /// <summary>
    /// World-locked menus. The game draws its windows (main menu, pause, settings, skills, letters) on screen-space
    /// canvases of its UI camera, an overlay camera far away from the level (y = 500). A screen-space canvas always
    /// sits in front of its camera, so in a headset it would stick to the face. While a menu is open the UI canvases
    /// become world-space panels at the spot the player faced when the menu opened, the UI camera follows the head
    /// around them, and their event camera is the laser pointer (<see cref="VRPointer"/>). When the menu closes all of
    /// it goes back, so the gameplay HUD is untouched.
    /// </summary>
    internal static class VRMenus
    {
        /// <summary>Panel distance and width in meters (settings MenuDistance, MenuWidth).</summary>
        static float Distance => Settings.MenuDistance;
        static float Width => Settings.MenuWidth;

        sealed class Converted
        {
            public Canvas Canvas;
            public Camera Camera;
            public float PlaneDistance;
        }

        static readonly List<Converted> _converted = new();
        static TrackedCamera _ui;
        static float _yaw, _nextScan;
        static Vector3 _origin;

        public static bool IsOpen { get; private set; }

        /// <summary>Tests: world-lock canvases this many units wide (0: as normal), to simulate another eye shape.</summary>
        public static float TestWidth;

        /// <summary>The camera the menus are drawn by, tracking the head while a menu is open.</summary>
        public static TrackedCamera UiCamera => _ui != null && _ui.Alive ? _ui : null;

        public static IEnumerable<Canvas> Panels
        {
            get
            {
                foreach (var c in _converted)
                    if (c.Canvas != null && c.Canvas.isActiveAndEnabled)
                        yield return c.Canvas;
            }
        }

        public static void Tick()
        {
            var want = VRRig.MenuOpen && VRInput.HeadTracked && VRRig.Camera != null;
            if (want && !IsOpen)
                Open();
            else if (!want && IsOpen)
                Close();
            if (IsOpen && Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + 0.25f;
                Scan();
            }
        }

        static void Open()
        {
            IsOpen = true;
            _nextScan = 0f;
            // Face the menu: the player's current head pose looks straight at it.
            _origin = VRInput.HeadPosition;
            _yaw = -VRRig.Flat(VRInput.HeadRotation);
        }

        static void Close()
        {
            IsOpen = false;
            foreach (var c in _converted)
            {
                if (c.Canvas == null)
                    continue;
                c.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
                c.Canvas.worldCamera = c.Camera;
                c.Canvas.planeDistance = c.PlaneDistance;
            }
            _converted.Clear();
            UiCamera?.Restore();
        }

        public static void Forget()
        {
            if (IsOpen)
                Close();
            _ui = null;
        }

        static void Scan()
        {
            _converted.RemoveAll(c => c.Canvas == null);
            var main = VRRig.Camera;
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (canvas == null || !canvas.isRootCanvas || canvas.renderMode != RenderMode.ScreenSpaceCamera)
                    continue;
                var cam = canvas.worldCamera;
                // Canvases on the main camera are the mod's own conversions of overlay canvases (loading screens):
                // those stay in front of the eyes.
                if (cam == null || main == null || cam.Pointer == main.Pointer)
                    continue;
                if (_ui == null || !_ui.Alive || _ui.Camera.Pointer != cam.Pointer)
                {
                    _ui?.Restore();
                    _ui = new TrackedCamera(cam);
                    Log.Msg($"menus: UI camera \"{Diagnostics.Path(cam.transform)}\"");
                }
                Convert(canvas, cam);
            }
        }

        static void Convert(Canvas canvas, Camera cam)
        {
            var rt = canvas.GetComponent<RectTransform>();
            var size = rt.sizeDelta;
            if (size.x <= 0f)
                return;
            _converted.Add(new Converted { Canvas = canvas, Camera = cam, PlaneDistance = canvas.planeDistance });

            canvas.renderMode = RenderMode.WorldSpace;
            if (TestWidth > 0f)
                size.x = TestWidth;
            // The canvas took the eye texture's shape, nearly square or even portrait in a headset (Quest 2 over
            // WiVRn: 982 x 1080 units). The game lays its menus out for its reference shape (16:9): narrower, rows and
            // the navigation bar run into each other. Give the panel at least that width.
            var refAspect = ReferenceAspect(canvas);
            var original = size;
            if (size.x < size.y * refAspect)
                size.x = size.y * refAspect;
            rt.sizeDelta = size;
            var rot = Quaternion.Euler(0f, VRRig.Flat(_ui.GameRotation), 0f);
            canvas.transform.SetPositionAndRotation(_ui.GamePosition + rot * new Vector3(0f, 0f, Distance), rot);
            var parentScale = canvas.transform.parent != null ? canvas.transform.parent.lossyScale.x : 1f;
            canvas.transform.localScale = Vector3.one * (Width / size.x / parentScale);
            canvas.worldCamera = VRPointer.EventCamera;
            Log.Msg($"menus: \"{canvas.name}\" world-locked ({size.x:F0}x{size.y:F0} units{(size.x != original.x ? $", widened from {original.x:F0}" : "")}, {Width} m wide at {Distance} m)");
        }

        /// <summary>Width / height of the layout the game designed its UI for (CanvasScaler reference, else 16:9).</summary>
        static float ReferenceAspect(Canvas canvas)
        {
            var scaler = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
            var r = scaler != null ? scaler.referenceResolution : Vector2.zero;
            return r.x > 0f && r.y > 0f ? r.x / r.y : 16f / 9f;
        }

        /// <summary>Head pose onto the UI camera. Called with the rig's camera writes.</summary>
        public static void Apply()
        {
            var ui = UiCamera;
            if (!IsOpen || ui == null)
                return;
            ui.Sample();
            ui.Track(VRRig.Flat(ui.GameRotation) + _yaw, _origin);
        }
    }
}

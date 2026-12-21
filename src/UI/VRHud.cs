using System.Collections.Generic;
using PotionVR.Input;
using PotionVR.Rig;
using UnityEngine;

namespace PotionVR.UI
{
    /// <summary>
    /// The gameplay HUD (XP bar and "Level up" on top, hints at the bottom) is the HUD(Clone) element of the UI
    /// camera's screen-space canvas, stretched over the whole screen. In a headset the canvas spans the eye's whole
    /// field of view, so the HUD's edges sit in the far periphery. During gameplay the HUD element is shrunk to
    /// <see cref="Settings.HudWidth"/> x <see cref="Settings.HudHeight"/> degrees around the centre of the view:
    /// its elements are anchored to its edges and corners, so they move inwards without being stretched.
    /// <see cref="Settings.HudScale"/> sizes the elements, <see cref="Settings.HudDistance"/> is the canvas's plane
    /// distance (stereo depth; the angular size does not change with it).
    ///
    /// The canvas stays screen-space: under XR the UI overlay camera did not draw it as a world-space panel during
    /// gameplay (tried in front of the UI camera and in front of the main camera).
    /// While a menu is open everything goes back (<see cref="VRMenus"/> owns the canvas then).
    /// </summary>
    internal static class VRHud
    {
        sealed class Shrunk
        {
            public RectTransform Hud;
            public Canvas Canvas;
            public Vector2 AnchorMin, AnchorMax, SizeDelta, AnchoredPosition, Pivot;
            public Vector3 Scale;
            public float PlaneDistance;
        }

        static readonly List<Shrunk> _shrunk = new();
        static float _nextScan;
        static string _logged;

        public static void Tick()
        {
            var want = !VRRig.MenuOpen && !VRMenus.IsOpen && VRInput.HeadTracked && VRRig.Camera != null;
            if (!want)
            {
                if (_shrunk.Count > 0)
                    Restore();
                return;
            }
            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + 0.5f;
                Scan();
            }
            foreach (var s in _shrunk)
                Fit(s);
        }

        static void Restore()
        {
            foreach (var s in _shrunk)
            {
                if (s.Hud != null)
                {
                    s.Hud.anchorMin = s.AnchorMin;
                    s.Hud.anchorMax = s.AnchorMax;
                    s.Hud.pivot = s.Pivot;
                    s.Hud.sizeDelta = s.SizeDelta;
                    s.Hud.anchoredPosition = s.AnchoredPosition;
                    s.Hud.localScale = s.Scale;
                }
                if (s.Canvas != null)
                    s.Canvas.planeDistance = s.PlaneDistance;
            }
            _shrunk.Clear();
            _logged = null;
        }

        static void Scan()
        {
            _shrunk.RemoveAll(s => s.Hud == null || s.Canvas == null);
            var main = VRRig.Camera;
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (canvas == null || !canvas.isRootCanvas || canvas.renderMode != RenderMode.ScreenSpaceCamera)
                    continue;
                // Canvases on the main camera are the mod's own conversions of overlay canvases (loading screens).
                var cam = canvas.worldCamera;
                if (cam == null || main == null || cam.Pointer == main.Pointer)
                    continue;
                for (var i = 0; i < canvas.transform.childCount; i++)
                {
                    var rt = canvas.transform.GetChild(i).GetComponent<RectTransform>();
                    if (rt == null || !rt.name.StartsWith("HUD") || _shrunk.Exists(s => s.Hud == rt))
                        continue;
                    _shrunk.Add(new Shrunk
                    {
                        Hud = rt, Canvas = canvas, AnchorMin = rt.anchorMin, AnchorMax = rt.anchorMax, Pivot = rt.pivot,
                        SizeDelta = rt.sizeDelta, AnchoredPosition = rt.anchoredPosition, Scale = rt.localScale,
                        PlaneDistance = canvas.planeDistance,
                    });
                }
            }
        }

        /// <summary>Share of the canvas (the eye's field of view) the HUD may use, per axis.</summary>
        public static Vector2 Fraction(Camera cam)
        {
            var tanY = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var tanX = tanY * cam.aspect;
            return new Vector2(Mathf.Min(1f, Mathf.Tan(Settings.HudWidth * 0.5f * Mathf.Deg2Rad) / tanX),
                               Mathf.Min(1f, Mathf.Tan(Settings.HudHeight * 0.5f * Mathf.Deg2Rad) / tanY));
        }

        static void Fit(Shrunk s)
        {
            if (s.Hud == null || s.Canvas == null || s.Canvas.worldCamera == null)
                return;
            var canvasRt = s.Canvas.GetComponent<RectTransform>();
            var f = Fraction(s.Canvas.worldCamera);
            var k = Settings.HudScale;
            s.Hud.anchorMin = s.Hud.anchorMax = s.Hud.pivot = new Vector2(0.5f, 0.5f);
            s.Hud.anchoredPosition = Vector2.zero;
            // Elements keep their size times HudScale; the HUD's rect (in its own units) covers the allowed area.
            s.Hud.sizeDelta = Vector2.Scale(canvasRt.rect.size, f) / k;
            s.Hud.localScale = Vector3.one * k;
            s.Canvas.planeDistance = Settings.HudDistance;
            var info = $"{s.Hud.name}: {Settings.HudWidth:F0}x{Settings.HudHeight:F0} deg = {f.x:P0} x {f.y:P0} of the view, scale {k}, at {Settings.HudDistance} m";
            if (info != _logged)
            {
                _logged = info;
                Log.Msg($"hud: {info}");
            }
        }
    }
}

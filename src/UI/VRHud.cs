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
    /// <see cref="Settings.HudWidth"/> x <see cref="Settings.HudHeight"/> degrees around a point
    /// <see cref="Settings.HudOffset"/> degrees above or below the centre of the view: its elements are anchored to its
    /// edges and corners, so they move inwards without being stretched. The button prompts are kept below its middle.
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
            public readonly List<(RectTransform Rt, Vector2 Pos)> Prompts = new();
            public readonly Dictionary<System.IntPtr, Vector2> PromptsSet = new();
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
                foreach (var (rt, p) in s.Prompts)
                    if (rt != null)
                        rt.anchoredPosition = p;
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

        /// <summary>
        /// The HUD's area on the canvas as shares of the canvas (the eye's field of view): x is the width, y the
        /// height, and <paramref name="centre"/> where its middle sits (-0.5 bottom edge, 0.5 top edge).
        /// </summary>
        public static Vector2 Fraction(Camera cam, out float centre)
        {
            var tanY = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var tanX = tanY * cam.aspect;
            // Top and bottom edge at HudOffset +- HudHeight / 2 degrees, kept within the view.
            float Edge(float deg) => Mathf.Clamp(Mathf.Tan(Mathf.Clamp(deg, -89f, 89f) * Mathf.Deg2Rad) / tanY * 0.5f, -0.5f, 0.5f);
            var top = Edge(Settings.HudOffset + Settings.HudHeight * 0.5f);
            var bottom = Edge(Settings.HudOffset - Settings.HudHeight * 0.5f);
            centre = (top + bottom) * 0.5f;
            return new Vector2(Mathf.Min(1f, Mathf.Tan(Settings.HudWidth * 0.5f * Mathf.Deg2Rad) / tanX), top - bottom);
        }

        /// <summary>The camera's vertical field of view and the left eye's real up/down extent, for the log.</summary>
        static string EyeFov(Camera cam)
        {
            var text = $"camera fov {cam.fieldOfView:F0}";
            if (!cam.stereoEnabled)
                return text;
            var p = cam.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left);
            var up = Mathf.Atan((1f + p.m12) / p.m11) * Mathf.Rad2Deg;
            var down = Mathf.Atan((1f - p.m12) / p.m11) * Mathf.Rad2Deg;
            var left = Mathf.Atan((1f - p.m02) / p.m00) * Mathf.Rad2Deg;
            var right = Mathf.Atan((1f + p.m02) / p.m00) * Mathf.Rad2Deg;
            return $"{text}, left eye up {up:F0} down {down:F0} left {left:F0} right {right:F0} deg";
        }

        /// <summary>Where the HUD and its XP bar land, in degrees above (+) or below (-) the view axis, for the log.</summary>
        static string Placement(Shrunk s)
        {
            var cam = s.Canvas.worldCamera.transform;
            var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
            string Range(RectTransform rt)
            {
                rt.GetWorldCorners(corners);
                float Deg(Vector3 w) { var l = cam.InverseTransformPoint(w); return Mathf.Atan2(l.y, l.z) * Mathf.Rad2Deg; }
                return $"{Deg(corners[0]):F1}..{Deg(corners[1]):F1}";
            }
            Canvas.ForceUpdateCanvases();
            var text = $"HUD at {Range(s.Hud)} deg";
            var xp = s.Hud.Find("ProgressColumn");
            if (xp != null && xp.gameObject.activeInHierarchy)
                text += $", XP bar at {Range(xp.GetComponent<RectTransform>())} deg";
            var prompt = s.Hud.Find("InputPrompt");
            if (prompt != null)
                text += $", prompt at {Range(prompt.GetComponent<RectTransform>())} deg";
            return text;
        }

        const float PromptMargin = 8f, PromptGap = 6f;

        /// <summary>
        /// The button prompts (InputPrompt, InputPromptConfirm) sit a fixed distance above the HUD's bottom edge: in a
        /// low HUD they would climb past its middle into the XP bar. Shift them down together so the upper one stays
        /// below the middle, but not into the aimed potion's name below them. Returns the shift in HUD units.
        /// </summary>
        static float KeepPromptsLow(Shrunk s)
        {
            float maxTop = float.MinValue, minBottom = float.MaxValue, floor = float.MinValue;
            for (var i = 0; i < s.Hud.childCount; i++)
            {
                var rt = s.Hud.GetChild(i).GetComponent<RectTransform>();
                if (rt == null || rt.anchorMin.y != 0f || rt.anchorMax.y != 0f)
                    continue;
                if (rt.name.StartsWith("InputPrompt"))
                {
                    var p = Original(s, rt);
                    maxTop = Mathf.Max(maxTop, p.y + rt.rect.height * (1f - rt.pivot.y));
                    minBottom = Mathf.Min(minBottom, p.y - rt.rect.height * rt.pivot.y);
                }
                else if (rt.name == "AimedPotionInfo")
                    floor = rt.anchoredPosition.y + rt.rect.height * (1f - rt.pivot.y) + PromptGap;
            }
            if (maxTop == float.MinValue)
                return 0f;
            var limit = s.Hud.sizeDelta.y * 0.5f - PromptMargin;
            var shift = Mathf.Clamp(maxTop - limit, 0f, Mathf.Max(0f, minBottom - floor));
            foreach (var (rt, p) in s.Prompts)
            {
                if (rt == null)
                    continue;
                var to = new Vector2(p.x, p.y - shift);
                rt.anchoredPosition = to;
                s.PromptsSet[rt.Pointer] = to;
            }
            return shift;
        }

        /// <summary>A prompt's own position: the game's, or what the game set since the HUD last moved it.</summary>
        static Vector2 Original(Shrunk s, RectTransform rt)
        {
            var i = s.Prompts.FindIndex(e => e.Rt == rt);
            var now = rt.anchoredPosition;
            if (i < 0)
            {
                s.Prompts.Add((rt, now));
                return now;
            }
            if (s.PromptsSet.TryGetValue(rt.Pointer, out var set) && (set - now).sqrMagnitude > 0.01f)
                s.Prompts[i] = (rt, now);
            return s.Prompts[i].Pos;
        }

        static void Fit(Shrunk s)
        {
            if (s.Hud == null || s.Canvas == null || s.Canvas.worldCamera == null)
                return;
            var canvasRt = s.Canvas.GetComponent<RectTransform>();
            var f = Fraction(s.Canvas.worldCamera, out var centre);
            var k = Settings.HudScale;
            s.Hud.anchorMin = s.Hud.anchorMax = s.Hud.pivot = new Vector2(0.5f, 0.5f);
            s.Hud.anchoredPosition = new Vector2(0f, canvasRt.rect.height * centre);
            // Elements keep their size times HudScale; the HUD's rect (in its own units) covers the allowed area.
            s.Hud.sizeDelta = Vector2.Scale(canvasRt.rect.size, f) / k;
            s.Hud.localScale = Vector3.one * k;
            s.Canvas.planeDistance = Settings.HudDistance;
            var shift = KeepPromptsLow(s);
            var info = $"{s.Hud.name}: {Settings.HudWidth:F0}x{Settings.HudHeight:F0} deg at {Settings.HudOffset:+0;-0;0} = {f.x:P0} x {f.y:P0} of the view, prompts down {shift:F0}, scale {k}, at {Settings.HudDistance} m; {EyeFov(s.Canvas.worldCamera)}";
            if (info != _logged)
            {
                _logged = info;
                Log.Msg($"hud: {info}; {Placement(s)}");
            }
        }
    }
}

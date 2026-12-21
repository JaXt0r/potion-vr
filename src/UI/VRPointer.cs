using PotionVR.Input;
using UnityEngine;

namespace PotionVR.UI
{
    /// <summary>
    /// Laser pointer for menus. Both hands show a laser; the live one is the hand whose trigger moved last (the
    /// control mapping decides, see ControlMapper). A hidden, non-rendering camera sits on that controller's aim pose and is the event
    /// camera of every menu panel (<see cref="VRMenus"/>); a virtual mouse parked in the middle of that camera's
    /// screen makes the game's own UI input module raycast straight along the controller. Hover, click (trigger),
    /// scroll views and sliders then behave exactly as with a desktop mouse. A line and a dot show where it points.
    /// </summary>
    internal static class VRPointer
    {
        const float MaxLength = 4f;
        const int UiLayer = 5; // drawn by the UI camera, over the scene
        static readonly Color LaserColor = new(1f, 0.85f, 0.45f, 0.9f);

        static Camera _eventCamera;
        static LineRenderer _line, _otherLine;
        static Transform _dot;
        static bool _right = true, _pressed;
        static bool _down, _visible;
        static Quaternion _lastSentRotation = Quaternion.identity;
        static bool _nudge, _pressedWas;
        static int _pressDelay;

        /// <summary>Event camera of the menu panels (created on first use).</summary>
        public static Camera EventCamera
        {
            get
            {
                if (_eventCamera == null)
                    Create();
                return _eventCamera;
            }
        }

        static HandState Hand => _right ? VRInput.Right : VRInput.Left;
        static HandState Other => _right ? VRInput.Left : VRInput.Right;

        /// <summary>The pointing hand and whether its trigger clicks (per frame, from the control mapping).</summary>
        public static void SetHand(bool right, bool pressed)
        {
            _right = right;
            _pressed = pressed;
        }

        /// <summary>Whether the pointer is in use (a menu is open and the pointing hand is tracked).</summary>
        public static bool Active => VRMenus.IsOpen && VRMenus.UiCamera != null && Hand.Tracked;

        static void Create()
        {
            var go = new GameObject("PotionVR Pointer");
            Object.DontDestroyOnLoad(go);
            _eventCamera = go.AddComponent<Camera>();
            _eventCamera.enabled = false; // never renders: only turns the mouse position into a ray
            _eventCamera.stereoTargetEye = StereoTargetEyeMask.None;
            _eventCamera.cullingMask = 0;
            _eventCamera.fieldOfView = 20f;
            _eventCamera.nearClipPlane = 0.01f;
            _eventCamera.farClipPlane = 100f;

            var material = new Material(Shader.Find("UI/Default")) { renderQueue = 4000 };

            var lineGo = new GameObject("PotionVR Laser") { layer = UiLayer };
            Object.DontDestroyOnLoad(lineGo);
            _line = lineGo.AddComponent<LineRenderer>();
            _line.sharedMaterial = material;
            _line.useWorldSpace = true;
            _line.positionCount = 2;
            _line.startWidth = 0.004f;
            _line.endWidth = 0.002f;
            _line.startColor = LaserColor;
            _line.endColor = new Color(LaserColor.r, LaserColor.g, LaserColor.b, 0.3f);
            _line.sortingOrder = short.MaxValue;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;

            var otherGo = new GameObject("PotionVR Laser (other hand)") { layer = UiLayer };
            Object.DontDestroyOnLoad(otherGo);
            _otherLine = otherGo.AddComponent<LineRenderer>();
            _otherLine.sharedMaterial = material;
            _otherLine.useWorldSpace = true;
            _otherLine.positionCount = 2;
            _otherLine.startWidth = 0.003f;
            _otherLine.endWidth = 0.0015f;
            _otherLine.startColor = new Color(LaserColor.r, LaserColor.g, LaserColor.b, 0.35f);
            _otherLine.endColor = new Color(LaserColor.r, LaserColor.g, LaserColor.b, 0.05f);
            _otherLine.sortingOrder = short.MaxValue - 1;
            _otherLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _otherLine.receiveShadows = false;

            var dot = GameObject.CreatePrimitive(PrimitiveType.Quad);
            dot.name = "PotionVR Laser Dot";
            dot.layer = UiLayer;
            Object.Destroy(dot.GetComponent<Collider>());
            Object.DontDestroyOnLoad(dot);
            var dotRenderer = dot.GetComponent<MeshRenderer>();
            dotRenderer.sharedMaterial = new Material(material) { color = Color.white };
            dotRenderer.sortingOrder = short.MaxValue;
            dotRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _dot = dot.transform;
            _dot.localScale = Vector3.one * 0.012f;

            // The game's windows (opened from a menu entry) have their own canvas on the "UI" sorting layer, which is
            // drawn after everything on "Default" whatever the order: on the topmost layer the laser stays in front.
            var layers = SortingLayer.layers;
            var top = layers.Length > 0 ? layers[layers.Length - 1].id : 0;
            _line.sortingLayerID = _otherLine.sortingLayerID = dotRenderer.sortingLayerID = top;

            Show(false);
            Log.Msg($"laser pointer created (shader {(material.shader != null ? material.shader.name : "none")}, sorting layer {SortingLayer.IDToName(top)})");
        }

        static void Show(bool on)
        {
            if (_visible == on && _line != null)
                return;
            _visible = on;
            if (_line != null) _line.enabled = on;
            if (_otherLine != null) _otherLine.enabled = on;
            if (_dot != null) _dot.gameObject.SetActive(on);
        }

        /// <summary>Per frame (Update): aim the event camera and feed the virtual mouse.</summary>
        public static void Tick()
        {
            if (!Active)
            {
                if (_eventCamera != null)
                    Show(false);
                if (_down)
                {
                    _down = false;
                    VirtualMouse.Send(new Vector2(-1f, -1f), false);
                }
                return;
            }
            if (!VirtualMouse.Exists)
                VirtualMouse.Create();
            var cam = EventCamera;
            var ui = VRMenus.UiCamera;
            var hand = Hand;
            var rotation = ui.ToWorld(hand.AimRotation);
            cam.transform.SetPositionAndRotation(ui.ToWorld(hand.AimPosition), rotation);

            // A press while the game is on gamepad controls (after A, B or the menu button) would reach it as a gamepad
            // press on the selected button: move the mouse first and hold the press back for two frames.
            if (_pressed && !_pressedWas)
            {
                _pressDelay = 2;
                _nudge = !_nudge;
            }
            _pressedWas = _pressed;
            var wasDown = _down;
            _down = _pressed && (_down || --_pressDelay < 0);
            if (_down && !wasDown)
                VRInput.Haptic(_right, 0.3f, 0.03f); // click
            if (_down != wasDown && Settings.DebugInput)
            {
                var es = UnityEngine.EventSystems.EventSystem.current;
                var sel = es != null && es.currentSelectedGameObject != null ? es.currentSelectedGameObject.name : "-";
                Log.Msg($"input: pointer {(_down ? "press" : "release")} ({(_right ? "right" : "left")} trigger {hand.Trigger:F2}, selected {sel}, scheme {Diagnostics.ControlScheme()})");
            }

            // The game switches between gamepad and mouse controls on the last device used; moving the mouse a
            // fraction of a pixel whenever the controller turns counts as using it, so pointing takes over from
            // the sticks (and the A button hands control back).
            if (Quaternion.Angle(rotation, _lastSentRotation) > 0.5f)
            {
                _lastSentRotation = rotation;
                _nudge = !_nudge;
            }
            var center = new Vector2(cam.pixelWidth * 0.5f + (_nudge ? 0.25f : 0f), cam.pixelHeight * 0.5f);
            VirtualMouse.Send(center, _down);
            Draw();
        }

        /// <summary>Place the laser along the current aim (also right before rendering, with the freshest pose).</summary>
        public static void Draw()
        {
            if (!Active || _line == null)
                return;
            var ui = VRMenus.UiCamera;
            var hand = Hand;
            var origin = ui.ToWorld(hand.AimPosition);
            var dir = ui.ToWorld(hand.AimRotation) * Vector3.forward;
            var length = PanelHit(origin, dir, out var hitCanvas);

            var end = origin + dir * length;
            _line.SetPosition(0, origin);
            _line.SetPosition(1, end);
            if (hitCanvas != null)
            {
                var normal = hitCanvas.transform.forward;
                _dot.SetPositionAndRotation(end - normal * 0.003f, hitCanvas.transform.rotation);
                _dot.localScale = Vector3.one * (_down ? 0.009f : 0.012f);
            }
            _dot.gameObject.SetActive(hitCanvas != null);
            _line.enabled = true;
            _visible = true;

            // The other hand: a dim laser, so either hand can be seen and picked up by pulling its trigger.
            var other = Other;
            _otherLine.enabled = other.Tracked;
            if (other.Tracked)
            {
                var o2 = ui.ToWorld(other.AimPosition);
                var d2 = ui.ToWorld(other.AimRotation) * Vector3.forward;
                _otherLine.SetPosition(0, o2);
                _otherLine.SetPosition(1, o2 + d2 * PanelHit(o2, d2, out _));
            }
        }

        /// <summary>Distance along the ray to the nearest menu panel it hits (MaxLength if none).</summary>
        static float PanelHit(Vector3 origin, Vector3 dir, out Canvas hitCanvas)
        {
            var length = MaxLength;
            hitCanvas = null;
            foreach (var canvas in VRMenus.Panels)
            {
                var t = canvas.transform;
                var normal = t.forward;
                var denom = Vector3.Dot(dir, normal);
                if (Mathf.Abs(denom) < 1e-4f)
                    continue;
                var d = Vector3.Dot(t.position - origin, normal) / denom;
                if (d <= 0f || d >= length)
                    continue;
                var local = t.InverseTransformPoint(origin + dir * d);
                if (!canvas.GetComponent<RectTransform>().rect.Contains(new Vector2(local.x, local.y)))
                    continue;
                length = d;
                hitCanvas = canvas;
            }
            return length;
        }
    }
}

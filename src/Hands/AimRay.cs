using Il2Cpp;
using PotionVR.Input;
using PotionVR.Rig;
using UnityEngine;

namespace PotionVR.Hands
{
    /// <summary>
    /// A short, faint ray from each controller in gameplay, ending in a dot where it hits, so the player sees what the
    /// game will target now that aiming follows the hand rather than the head. The aiming hand's ray (the hand whose
    /// trigger moved last) is brighter when the game has a target there (grab, place, pour); the other hand's stays
    /// faint. Drawn on the hand view layer, so the hand overlay camera renders it in both eyes.
    /// The dot is like the menu laser's: a flat disc facing the eye, drawn over the surface it sits on (not sunk into
    /// it), with a dark rim so it reads on bright and dark surfaces, and the same apparent size at any distance. It
    /// reaches further than the line, so it shows where the hand points across the room. On a game target it grows and
    /// gets a gold ring.
    /// </summary>
    internal static class AimRay
    {
        const int HandLayer = 9;
        const float MaxLength = 3.5f;
        const float DotReach = 8f;
        const int Segments = 24;
        static readonly Color Idle = new(1f, 0.92f, 0.7f, 0.25f);
        static readonly Color Live = new(1f, 0.85f, 0.45f, 0.75f);
        static readonly Color Other = new(1f, 0.92f, 0.7f, 0.12f);
        static readonly Color DotIdle = new(1f, 1f, 1f, 0.9f);
        static readonly Color DotLive = Color.white;
        static readonly Color Gold = new(1f, 0.78f, 0.25f, 1f);
        static readonly Color DotOther = new(1f, 1f, 1f, 0.45f);
        static Mesh _plain, _ringed;

        sealed class Ray
        {
            public LineRenderer Line;
            public Transform Dot;
            public Material DotMaterial;
            public MeshFilter DotFilter;
            public bool Shown = true;

            public void Show(bool on)
            {
                if (Shown == on)
                    return;
                Shown = on;
                Line.enabled = on;
                Dot.gameObject.SetActive(on);
            }
        }

        static Ray _aim, _other;

        static Ray Create(string name)
        {
            var r = new Ray();
            var material = new Material(Shader.Find("UI/Default")) { renderQueue = 4000 };
            var go = new GameObject($"PotionVR Aim Ray ({name})") { layer = HandLayer };
            Object.DontDestroyOnLoad(go);
            r.Line = go.AddComponent<LineRenderer>();
            r.Line.sharedMaterial = material;
            r.Line.useWorldSpace = true;
            r.Line.positionCount = 2;
            r.Line.startWidth = 0.003f;
            r.Line.endWidth = 0.0015f;
            r.Line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.Line.receiveShadows = false;

            var dot = new GameObject($"PotionVR Aim Dot ({name})") { layer = HandLayer };
            Object.DontDestroyOnLoad(dot);
            if (_plain == null) _plain = Disc(false);
            if (_ringed == null) _ringed = Disc(true);
            r.DotFilter = dot.AddComponent<MeshFilter>();
            r.DotFilter.sharedMesh = _plain;
            var mr = dot.AddComponent<MeshRenderer>();
            r.DotMaterial = DotMaterial();
            mr.sharedMaterial = r.DotMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            r.Dot = dot.transform;
            r.Show(false);
            return r;
        }

        /// <summary>Right before rendering, with the freshest pose.</summary>
        public static void Draw()
        {
            if (_aim == null)
            {
                _aim = Create("aim");
                _other = Create("other hand");
            }
            if (!GameState.InGameplay || !ControllerAim.TryGetRay(out var origin, out var rotation))
            {
                _aim.Show(false);
                _other.Show(false);
                return;
            }
            var live = AimTracker.Target is not (eAimTarget.None or eAimTarget.DropSurface);
            var size = DotScale(Settings.LaserDot);
            Place(_aim, origin, rotation, live ? Live : Idle, live ? DotLive : DotIdle, (live ? 0.024f : 0.013f) * size, live);

            var otherHand = ControllerAim.AimRight ? VRInput.Left : VRInput.Right;
            if (otherHand.Tracked && VRRig.DrivesHero)
                Place(_other, VRRig.TrackingToWorld(otherHand.AimPosition), VRRig.TrackingToWorld(otherHand.AimRotation), Other, DotOther, 0.008f * size, false);
            else
                _other.Show(false);
        }

        /// <summary>Tests: where the aiming hand's dot is.</summary>
        public static string Describe() => _aim == null ? "dot=-" :
            $"dot={DotState} at {_aim.Dot.position} size {_aim.Dot.localScale.x:F3} on {_lastHit}";

        /// <summary>Tests: the aiming hand's dot: off, on or ringed (a game target).</summary>
        public static string DotState => _aim == null || !_aim.Dot.gameObject.activeSelf ? "off"
            : _aim.DotFilter.sharedMesh == _ringed ? "ringed" : "on";

        static string _lastHit = "-";

        /// <summary>The nearest hit along a ray that is not the hero's own body (the hands start inside or near it).</summary>
        public static bool RaycastWorld(Vector3 origin, Vector3 dir, float max, int mask, out RaycastHit nearest)
        {
            nearest = default;
            var found = false;
            var hero = VRRig.Hero != null ? VRRig.Hero.transform : null;
            foreach (var h in Physics.RaycastAll(origin, dir, max, mask, QueryTriggerInteraction.Ignore))
            {
                if (h.collider == null || (hero != null && h.collider.transform.IsChildOf(hero)))
                    continue;
                if (!found || h.distance < nearest.distance)
                {
                    nearest = h;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>Setting LaserDot: the dot's size against normal (0: no dot).</summary>
        static float DotScale(string setting) => setting switch
        {
            "off" => 0f,
            "subtle" => 0.7f,
            "bold" => 1.5f,
            _ => 1f,
        };

        /// <param name="dotSize">The dot's diameter per metre from the eye (0.01 is about half a degree), 0: none.</param>
        static void Place(Ray r, Vector3 origin, Quaternion rotation, Color line, Color dot, float dotSize, bool live)
        {
            var dir = rotation * Vector3.forward;
            var hit = RaycastWorld(origin, dir, DotReach, ~0, out var info);
            var length = hit ? Mathf.Min(info.distance, MaxLength) : MaxLength;
            r.Line.SetPosition(0, origin);
            r.Line.SetPosition(1, origin + dir * length);
            r.Line.startColor = line;
            r.Line.endColor = new Color(line.r, line.g, line.b, line.a * 0.4f);
            r.Show(true);
            var eye = VRRig.Camera != null ? VRRig.Camera.transform : null;
            if (!hit || eye == null || dotSize <= 0f)
            {
                r.Dot.gameObject.SetActive(false);
                return;
            }
            if (r == _aim)
                _lastHit = $"{Diagnostics.Path(info.collider.transform)} {info.distance:F2} m";
            var toEye = eye.position - info.point;
            var distance = toEye.magnitude;
            r.Dot.SetPositionAndRotation(info.point, Quaternion.LookRotation(-toEye, eye.up));
            r.Dot.localScale = Vector3.one * Mathf.Max(0.5f * dotSize, distance * dotSize);
            r.DotFilter.sharedMesh = live ? _ringed : _plain;
            r.DotMaterial.SetColor("_Color", dot);
            r.Dot.gameObject.SetActive(true);
        }

        /// <summary>Unlit, alpha-blended, drawn over the scene (the hit point is what the hand sees first).</summary>
        static Material DotMaterial()
        {
            var shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null)
                return new Material(Shader.Find("UI/Default")) { renderQueue = 4001 };
            var m = new Material(shader) { renderQueue = 4001 };
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            m.SetInt("_ZWrite", 0);
            m.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            return m;
        }

        /// <summary>
        /// A disc of diameter 1: a light core (tinted by the material) inside a dark rim that fades out; ringed: a gold
        /// ring between them (a game target: gold alone looked like part of a bottle's label).
        /// </summary>
        static Mesh Disc(bool ringed)
        {
            var dark = new Color(0.08f, 0.05f, 0.02f, 0.85f);
            var radii = ringed ? new[] { 0.24f, 0.27f, 0.4f, 0.44f, 0.5f } : new[] { 0.38f, 0.38f, 0.38f, 0.44f, 0.5f };
            var ring = ringed ? Gold : Color.white;
            var colors = new[] { Color.white, ring, ring, dark, new Color(dark.r, dark.g, dark.b, 0f) };
            const int Rings = 5;
            var vertices = new Vector3[1 + Segments * Rings];
            var vc = new Color[vertices.Length];
            vc[0] = Color.white;
            for (var r = 0; r < Rings; r++)
                for (var i = 0; i < Segments; i++)
                {
                    var a = i * Mathf.PI * 2f / Segments;
                    vertices[1 + r * Segments + i] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radii[r];
                    vc[1 + r * Segments + i] = colors[r];
                }
            var triangles = new int[Segments * 3 + Segments * (Rings - 1) * 6];
            var k = 0;
            for (var i = 0; i < Segments; i++)
            {
                triangles[k++] = 0; triangles[k++] = 1 + (i + 1) % Segments; triangles[k++] = 1 + i;
            }
            for (var r = 0; r < Rings - 1; r++)
                for (var i = 0; i < Segments; i++)
                {
                    int a = 1 + r * Segments + i, b = 1 + r * Segments + (i + 1) % Segments;
                    int c = a + Segments, d = b + Segments;
                    triangles[k++] = a; triangles[k++] = c; triangles[k++] = b;
                    triangles[k++] = b; triangles[k++] = c; triangles[k++] = d;
                }
            // Kept: the ringed one is unused until there is a target, and a scene load would unload it.
            var mesh = new Mesh { name = "PotionVR Aim Dot", vertices = vertices, colors = vc, triangles = triangles, hideFlags = HideFlags.DontUnloadUnusedAsset };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

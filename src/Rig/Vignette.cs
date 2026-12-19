using UnityEngine;

namespace PotionVR.Rig
{
    /// <summary>
    /// Comfort vignette: while the hero walks, the edges of the view fade to black; while running (sprint) the clear
    /// area gets smaller. Standing still, it opens up and goes away. Setting Vignette: off (default), small, medium,
    /// high.
    ///
    /// A black ring in front of the eyes, its hole clear and its inner edge soft (vertex alpha). It follows the main
    /// camera, on the hand layer, so the hand overlay camera draws it after the scene and the bottles in the hands.
    /// Depth testing is off, so nothing near the face shows through.
    /// </summary>
    internal static class Vignette
    {
        const int HandLayer = 9;
        /// <summary>Distance of the ring in front of the eyes (depth testing is off, this only keeps the eyes' views alike).</summary>
        const float Distance = 1f;
        /// <summary>Clear half-angle while standing still: outside the headset's view, so the ring is hidden.</summary>
        const float OpenDegrees = 70f;
        /// <summary>Horizontal speed (m/s) above which the hero counts as moving.</summary>
        const float MovingSpeed = 0.3f;
        /// <summary>How fast the clear area follows (1/s): closes in about a quarter second, opens again a bit slower.</summary>
        const float CloseRate = 8f, OpenRate = 4f;
        /// <summary>The ring's clear inner edge, where it is fully black, and its outer edge (scaled: inner radius 1 is the clear angle).</summary>
        const float Inner = 1f, Fade = 1.5f, Outer = 40f;
        const int Segments = 64;

        static GameObject _go;
        static float _degrees = OpenDegrees;

        /// <summary>The current clear half-angle in degrees (tests and diagnostics).</summary>
        public static float Degrees => _degrees;

        /// <summary>Clear half-angle for walking and for running at each strength.</summary>
        static bool Target(string strength, out float walk, out float run)
        {
            switch (strength)
            {
                case "small": walk = 48f; run = 40f; return true;
                case "medium": walk = 40f; run = 32f; return true;
                case "high": walk = 32f; run = 24f; return true;
                default: walk = run = OpenDegrees; return false;
            }
        }

        /// <summary>Per frame while VR runs: where the clear edge should be, eased.</summary>
        public static void Tick(float deltaTime)
        {
            var target = OpenDegrees;
            var hero = VRRig.Hero;
            if (Target(Settings.Vignette, out var walk, out var run) && GameState.InGameplay && VRRig.DrivesHero && hero != null)
            {
                var mover = hero.Mover;
                if (mover != null)
                {
                    var v = mover.Velocity;
                    var speed = new Vector2(v.x, v.z).magnitude;
                    if (speed > MovingSpeed)
                        target = mover.IsSprinting ? run : walk;
                }
            }
            var rate = target < _degrees ? CloseRate : OpenRate;
            _degrees = Mathf.Lerp(_degrees, target, 1f - Mathf.Exp(-rate * deltaTime));
            if (Mathf.Abs(_degrees - target) < 0.05f)
                _degrees = target;
        }

        /// <summary>Right before rendering, after the main camera got the head pose.</summary>
        public static void Draw()
        {
            var cam = VRRig.Camera;
            var show = cam != null && _degrees < OpenDegrees - 0.5f;
            if (!show)
            {
                if (_go != null && _go.activeSelf)
                    _go.SetActive(false);
                return;
            }
            if (_go == null)
                _go = Create();
            if (!_go.activeSelf)
                _go.SetActive(true);
            var t = cam.transform;
            _go.transform.SetPositionAndRotation(t.position + t.forward * Distance, t.rotation);
            // The mesh's inner radius 1 is a 45° half-angle at distance 1; scale it to the clear angle.
            var scale = Distance * Mathf.Tan(_degrees * Mathf.Deg2Rad);
            _go.transform.localScale = new Vector3(scale, scale, 1f);
        }

        static GameObject Create()
        {
            var go = new GameObject("PotionVR Vignette") { layer = HandLayer };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<MeshFilter>().sharedMesh = Ring();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Material();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            Log.Msg($"vignette: created ({r.sharedMaterial.shader.name})");
            return go;
        }

        static Material Material()
        {
            var shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null)
                return new Material(Shader.Find("UI/Default")) { renderQueue = 5000, color = Color.white };
            var m = new Material(shader) { renderQueue = 5000 };
            m.SetColor("_Color", Color.white);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            m.SetInt("_ZWrite", 0);
            m.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            return m;
        }

        /// <summary>Three rings of vertices: clear at the inner edge, black from the fade radius to far outside the view.</summary>
        static Mesh Ring()
        {
            var radii = new[] { Inner, Fade, Outer };
            var alphas = new[] { 0f, 1f, 1f };
            var vertices = new Vector3[Segments * 3];
            var colors = new Color[vertices.Length];
            for (var ring = 0; ring < 3; ring++)
                for (var i = 0; i < Segments; i++)
                {
                    var a = i * Mathf.PI * 2f / Segments;
                    vertices[ring * Segments + i] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radii[ring];
                    colors[ring * Segments + i] = new Color(0f, 0f, 0f, alphas[ring]);
                }
            var triangles = new int[Segments * 2 * 6];
            var k = 0;
            for (var ring = 0; ring < 2; ring++)
                for (var i = 0; i < Segments; i++)
                {
                    int a = ring * Segments + i, b = ring * Segments + (i + 1) % Segments;
                    int c = a + Segments, d = b + Segments;
                    triangles[k++] = a; triangles[k++] = c; triangles[k++] = b;
                    triangles[k++] = b; triangles[k++] = c; triangles[k++] = d;
                }
            var mesh = new Mesh { name = "PotionVR Vignette" };
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.triangles = triangles;
            // Always drawn: the bounds cover the whole ring at any scale.
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * Outer * 2f);
            return mesh;
        }
    }
}

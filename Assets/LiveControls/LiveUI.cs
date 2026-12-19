using System.Collections.Generic;
using UnityEngine;

namespace LiveControls
{
    /// <summary>
    /// Something drawn over the Game view that can take the mouse: scene handles, a panel, a popup.
    /// </summary>
    public interface ILiveSurface
    {
        /// <summary>0 = scene handles, 1 = panels, 2 = popups. Higher layers draw on top and get the mouse first.</summary>
        int Layer { get; }
        bool Visible { get; }
        /// <summary>Called before every event, so hit tests and drawing use the same rects.</summary>
        void Layout();
        bool HitTest(Vector2 guiPoint);
        /// <summary>Return true to consume the event. A consumed MouseDown captures the mouse until MouseUp.</summary>
        bool HandleEvent(Event e);
        void Draw();
        void OnCaptureLost();
    }

    /// <summary>
    /// Owns the overlay: routes mouse and keys to live surfaces and draws them every frame.
    /// Created on demand by the first surface that registers. Press H in play mode to hide or show everything.
    /// </summary>
    [AddComponentMenu("")]
    public class LiveUI : MonoBehaviour
    {
        public const float ReferenceHeight = 1440f;

        public static KeyCode ToggleKey = KeyCode.H;
        public static float UserScale = 1f;
        public static bool Hidden;

        /// <summary>GUI units to screen pixels.</summary>
        public static float Scale { get; private set; } = 1f;
        public static Vector2 Mouse { get; private set; }
        public static Vector2 ScreenSize => new Vector2(Screen.width, Screen.height) / Scale;
        public static ILiveSurface Captured { get; private set; }
        public static ILiveSurface Hovered { get; private set; }

        static LiveUI _instance;
        static readonly List<ILiveSurface> Surfaces = new List<ILiveSurface>();
        static readonly List<ILiveSurface> Ordered = new List<ILiveSurface>();

        // Static state survives play mode when domain reload is turned off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Surfaces.Clear();
            Captured = null;
            Hovered = null;
            Hidden = false;
            _instance = null;
        }

        public static void Register(ILiveSurface surface)
        {
            if (_instance == null)
            {
                var go = new GameObject("[Live Controls]");
                _instance = go.AddComponent<LiveUI>();
            }
            if (!Surfaces.Contains(surface)) Surfaces.Add(surface);
        }

        public static void Unregister(ILiveSurface surface)
        {
            Surfaces.Remove(surface);
            if (Captured == surface) Captured = null;
            if (Hovered == surface) Hovered = null;
        }

        /// <summary>True when this surface should show hover feedback: it holds the mouse, or it is topmost under it.</summary>
        public static bool IsHot(ILiveSurface surface) =>
            Captured == surface || (Captured == null && Hovered == surface);

        public static Camera Camera => Camera.main;

        public static Vector2 WorldToGui(Vector3 world, out bool inFront)
        {
            var cam = Camera;
            if (cam == null) { inFront = false; return Vector2.zero; }
            Vector3 sp = cam.WorldToScreenPoint(world);
            inFront = sp.z > cam.nearClipPlane;
            return new Vector2(sp.x, Screen.height - sp.y) / Scale;
        }

        public static Ray GuiToRay(Vector2 gui)
        {
            var cam = Camera;
            return cam.ScreenPointToRay(new Vector3(gui.x * Scale, Screen.height - gui.y * Scale, 0f));
        }

        /// <summary>Bounding rect of a RectTransform (or a point for a plain Transform) in GUI units.</summary>
        public static Rect GuiRect(Transform t, out bool inFront)
        {
            if (t is RectTransform rt)
            {
                var corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
                inFront = true;
                foreach (var c in corners)
                {
                    var g = WorldToGui(c, out bool f);
                    inFront &= f;
                    min = Vector2.Min(min, g);
                    max = Vector2.Max(max, g);
                }
                return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }
            var p = WorldToGui(t.position, out inFront);
            return new Rect(p.x, p.y, 0, 0);
        }

        /// <summary>
        /// The page a scene object sits on: its ancestor that is a direct child of the root canvas.
        /// PresentationManager slides pages sideways, so live controls follow their page on and off screen.
        /// </summary>
        public static RectTransform FindPage(Transform t)
        {
            if (t == null) return null;
            var canvas = t.GetComponentInParent<Canvas>();
            if (canvas == null) return null;
            var root = canvas.rootCanvas.transform;
            for (var p = t; p != null; p = p.parent)
                if (p.parent == root) return p as RectTransform;
            return null;
        }

        /// <summary>How far a page is from the centre of the screen, in GUI units. Zero when it is the current page.</summary>
        public static Vector2 PageOffset(RectTransform page)
        {
            if (page == null) return Vector2.zero;
            var canvas = page.GetComponentInParent<Canvas>();
            var root = canvas != null ? canvas.rootCanvas.transform : page.parent;
            var a = WorldToGui(page.position, out _);
            var b = WorldToGui(root.position, out _);
            return a - b;
        }

        public static bool PageOnScreen(RectTransform page)
        {
            if (page == null) return true;
            return Mathf.Abs(PageOffset(page).x) < ScreenSize.x;
        }

        void Update()
        {
            if (Input.GetKeyDown(ToggleKey))
            {
                Hidden = !Hidden;
                ReleaseCapture();
            }
            // A button released outside the Game view never sends MouseUp.
            if (Captured != null && !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2))
                ReleaseCapture();
        }

        static void ReleaseCapture()
        {
            var c = Captured;
            Captured = null;
            c?.OnCaptureLost();
        }

        void OnDisable() => ReleaseCapture();

        void OnGUI()
        {
            var e = Event.current;
            if (e.type == EventType.Layout || Hidden || Camera == null) return;

            GUI.depth = -100;
            Scale = Mathf.Max(0.35f, Screen.height / ReferenceHeight * UserScale);
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            Mouse = e.mousePosition;

            Ordered.Clear();
            foreach (var s in Surfaces)
                if (s != null && s.Visible) Ordered.Add(s);
            // Stable sort by layer: lower layers first.
            for (int i = 1; i < Ordered.Count; i++)
            {
                var s = Ordered[i];
                int j = i - 1;
                while (j >= 0 && Ordered[j].Layer > s.Layer) { Ordered[j + 1] = Ordered[j]; j--; }
                Ordered[j + 1] = s;
            }
            foreach (var s in Ordered) s.Layout();

            Hovered = null;
            for (int i = Ordered.Count - 1; i >= 0; i--)
                if (Ordered[i].HitTest(Mouse)) { Hovered = Ordered[i]; break; }

            switch (e.type)
            {
                case EventType.Repaint:
                    foreach (var s in Ordered) s.Draw();
                    Draw2D.Flush();
                    break;

                case EventType.MouseDrag:
                case EventType.MouseUp:
                    if (Captured != null)
                    {
                        Captured.HandleEvent(e);
                        if (e.type == EventType.MouseUp) Captured = null;
                        e.Use();
                    }
                    break;

                case EventType.MouseDown:
                case EventType.ScrollWheel:
                case EventType.KeyDown:
                    if (Captured != null && e.type != EventType.KeyDown) { e.Use(); break; }
                    for (int i = Ordered.Count - 1; i >= 0; i--)
                    {
                        var s = Ordered[i];
                        if (!s.HandleEvent(e)) continue;
                        if (e.type == EventType.MouseDown) Captured = s;
                        e.Use();
                        break;
                    }
                    break;
            }
        }
    }

    /// <summary>Colours and sizes shared by every live control.</summary>
    public static class Theme
    {
        public static readonly Color PanelBg = new Color(0.075f, 0.082f, 0.11f, 0.9f);
        public static readonly Color PanelBorder = new Color(1f, 1f, 1f, 0.09f);
        public static readonly Color Text = new Color(0.93f, 0.94f, 0.97f, 1f);
        public static readonly Color TextDim = new Color(0.6f, 0.63f, 0.7f, 1f);
        public static readonly Color Accent = new Color(0.33f, 0.68f, 1f, 1f);
        public static readonly Color Track = new Color(1f, 1f, 1f, 0.13f);
        public static readonly Color HoverFill = new Color(1f, 1f, 1f, 0.06f);
        public static readonly Color Highlight = new Color(1f, 0.89f, 0.1f, 1f);
        public static readonly Color AxisX = new Color(0.93f, 0.27f, 0.2f, 1f);
        public static readonly Color AxisY = new Color(0.55f, 0.86f, 0.12f, 1f);
        public static readonly Color AxisZ = new Color(0.26f, 0.54f, 1f, 1f);

        public const float Radius = 10f;
        public const float Pad = 14f;

        static Font _font;
        public static Font Font
        {
            get
            {
                if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return _font;
            }
        }

        static readonly Dictionary<int, GUIStyle> Styles = new Dictionary<int, GUIStyle>();

        public static void Label(Rect r, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false)
        {
            Draw2D.Flush();
            // Draw text at the real pixel size, not scaled up or down afterwards, so it stays sharp at any resolution.
            float s = LiveUI.Scale;
            var saved = GUI.matrix;
            GUI.matrix = Matrix4x4.identity;
            r = new Rect(r.x * s, r.y * s, r.width * s, r.height * s);
            size = Mathf.Max(8, Mathf.RoundToInt(size * s));

            int key = size * 100 + (int)align * 2 + (bold ? 1 : 0);
            if (!Styles.TryGetValue(key, out var style) || style == null)
            {
                style = new GUIStyle
                {
                    font = Font,
                    fontSize = size,
                    alignment = align,
                    fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
                    clipping = TextClipping.Overflow,
                    wordWrap = false,
                    richText = false,
                };
                Styles[key] = style;
            }
            style.normal.textColor = color;
            GUI.Label(r, text, style);
            GUI.matrix = saved;
        }

        public static Color AxisColor(int axis) => axis == 0 ? AxisX : axis == 1 ? AxisY : AxisZ;

        public static string Nicify(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            if (name.StartsWith("m_")) name = name.Substring(2);
            name = name.TrimStart('_');
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '_') { sb.Append(' '); continue; }
                bool boundary = i > 0 && char.IsUpper(c) && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]) && char.IsUpper(name[i - 1])));
                if (boundary || (i > 0 && char.IsDigit(c) && !char.IsDigit(name[i - 1]))) sb.Append(' ');
                sb.Append(i == 0 ? char.ToUpperInvariant(c) : c);
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Anti-aliased 2D shapes drawn with GL in GUI units, inside OnGUI repaint.
    /// Shapes batch together until text is drawn or the frame ends.
    /// </summary>
    public static class Draw2D
    {
        static Material _mat;
        static bool _open;
        static readonly List<Vector2> Pts = new List<Vector2>(64);

        static Material Mat
        {
            get
            {
                if (_mat != null) return _mat;
                var shader = Shader.Find("Hidden/Internal-Colored");
                _mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                _mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                _mat.SetInt("_ZWrite", 0);
                _mat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                return _mat;
            }
        }

        /// <summary>One screen pixel in GUI units: the width of the soft edge.</summary>
        static float Feather => 1f / LiveUI.Scale;

        static void Open()
        {
            if (_open) return;
            Mat.SetPass(0);
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
            GL.MultMatrix(GUI.matrix);
            GL.Begin(GL.TRIANGLES);
            _open = true;
        }

        public static void Flush()
        {
            if (!_open) return;
            GL.End();
            GL.PopMatrix();
            _open = false;
        }

        static Color ToGL(Color c) =>
            QualitySettings.activeColorSpace == ColorSpace.Linear ? new Color(Mathf.GammaToLinearSpace(c.r), Mathf.GammaToLinearSpace(c.g), Mathf.GammaToLinearSpace(c.b), c.a) : c;

        static void V(Vector2 p, Color c)
        {
            GL.Color(c);
            GL.Vertex3(p.x, p.y, 0f);
        }

        /// <summary>Fills a convex polygon, with a one-pixel soft edge.</summary>
        public static void Convex(List<Vector2> pts, Color color)
        {
            int n = pts.Count;
            if (n < 3 || color.a <= 0f) return;
            Open();
            var c = ToGL(color);
            var c0 = c; c0.a = 0f;

            float area = 0f;
            for (int i = 0; i < n; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % n];
                area += a.x * b.y - b.x * a.y;
            }
            float side = area > 0 ? 1f : -1f;
            float f = Feather;

            for (int i = 1; i < n - 1; i++)
            {
                V(pts[0], c); V(pts[i], c); V(pts[i + 1], c);
            }

            for (int i = 0; i < n; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % n];
                var oa = a + Outward(pts, i, side) * f;
                var ob = b + Outward(pts, (i + 1) % n, side) * f;
                V(a, c); V(b, c); V(ob, c0);
                V(a, c); V(ob, c0); V(oa, c0);
            }
        }

        static Vector2 Outward(List<Vector2> pts, int i, float side)
        {
            int n = pts.Count;
            var prev = pts[(i - 1 + n) % n]; var cur = pts[i]; var next = pts[(i + 1) % n];
            var e1 = (cur - prev).normalized; var e2 = (next - cur).normalized;
            var n1 = new Vector2(e1.y, -e1.x) * side;
            var n2 = new Vector2(e2.y, -e2.x) * side;
            var m = (n1 + n2);
            if (m.sqrMagnitude < 1e-6f) return n1;
            m.Normalize();
            float d = Vector2.Dot(m, n1);
            return m / Mathf.Max(d, 0.35f);
        }

        public static void Line(Vector2 a, Vector2 b, float width, Color color)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            var n = new Vector2(-d.y, d.x).normalized * (width * 0.5f);
            Pts.Clear();
            Pts.Add(a + n); Pts.Add(b + n); Pts.Add(b - n); Pts.Add(a - n);
            Convex(Pts, color);
        }

        public static void Triangle(Vector2 a, Vector2 b, Vector2 c, Color color)
        {
            Pts.Clear();
            Pts.Add(a); Pts.Add(b); Pts.Add(c);
            Convex(Pts, color);
        }

        public static void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            Pts.Clear();
            Pts.Add(a); Pts.Add(b); Pts.Add(c); Pts.Add(d);
            Convex(Pts, color);
        }

        public static void Disc(Vector2 center, float radius, Color color)
        {
            int seg = Mathf.Clamp((int)(radius * LiveUI.Scale * 0.8f), 14, 64);
            Pts.Clear();
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                Pts.Add(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
            }
            Convex(Pts, color);
        }

        public static void Ring(Vector2 center, float radius, float width, Color color)
        {
            if (color.a <= 0f) return;
            Open();
            int seg = Mathf.Clamp((int)(radius * LiveUI.Scale * 0.8f), 16, 72);
            var c = ToGL(color);
            var c0 = c; c0.a = 0f;
            float f = Feather;
            float r0 = radius - width * 0.5f, r1 = radius + width * 0.5f;
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
                var d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                var d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                Band(center, d0, d1, r0, r1, c, c);
                Band(center, d0, d1, r1, r1 + f, c, c0);
                Band(center, d0, d1, Mathf.Max(0, r0 - f), r0, c0, c);
            }
        }

        static void Band(Vector2 o, Vector2 d0, Vector2 d1, float ra, float rb, Color ca, Color cb)
        {
            V(o + d0 * ra, ca); V(o + d1 * ra, ca); V(o + d1 * rb, cb);
            V(o + d0 * ra, ca); V(o + d1 * rb, cb); V(o + d0 * rb, cb);
        }

        public static void RoundRect(Rect r, float radius, Color color)
        {
            radius = Mathf.Min(radius, r.width * 0.5f, r.height * 0.5f);
            Pts.Clear();
            if (radius <= 0.5f)
            {
                Pts.Add(new Vector2(r.xMin, r.yMin)); Pts.Add(new Vector2(r.xMax, r.yMin));
                Pts.Add(new Vector2(r.xMax, r.yMax)); Pts.Add(new Vector2(r.xMin, r.yMax));
                Convex(Pts, color);
                return;
            }
            int seg = Mathf.Clamp((int)(radius * LiveUI.Scale * 0.5f), 3, 12);
            Corner(new Vector2(r.xMax - radius, r.yMin + radius), radius, -90f, seg);
            Corner(new Vector2(r.xMax - radius, r.yMax - radius), radius, 0f, seg);
            Corner(new Vector2(r.xMin + radius, r.yMax - radius), radius, 90f, seg);
            Corner(new Vector2(r.xMin + radius, r.yMin + radius), radius, 180f, seg);
            Convex(Pts, color);
        }

        static void Corner(Vector2 c, float radius, float startDeg, int seg)
        {
            for (int i = 0; i <= seg; i++)
            {
                float a = (startDeg + 90f * i / seg) * Mathf.Deg2Rad;
                Pts.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
            }
        }

        /// <summary>A rectangle whose four corners have their own colours (no soft edge).</summary>
        public static void GradientRect(Rect r, Color topLeft, Color topRight, Color bottomRight, Color bottomLeft)
        {
            Open();
            var tl = ToGL(topLeft); var tr = ToGL(topRight); var br = ToGL(bottomRight); var bl = ToGL(bottomLeft);
            var a = new Vector2(r.xMin, r.yMin); var b = new Vector2(r.xMax, r.yMin);
            var c = new Vector2(r.xMax, r.yMax); var d = new Vector2(r.xMin, r.yMax);
            V(a, tl); V(b, tr); V(c, br);
            V(a, tl); V(c, br); V(d, bl);
        }

        /// <summary>Grey checks, drawn behind colours that have alpha.</summary>
        public static void Checker(Rect r, float cell)
        {
            var light = new Color(0.8f, 0.8f, 0.8f, 1f);
            var dark = new Color(0.55f, 0.55f, 0.55f, 1f);
            GradientRect(r, light, light, light, light);
            int nx = Mathf.CeilToInt(r.width / cell), ny = Mathf.CeilToInt(r.height / cell);
            for (int y = 0; y < ny; y++)
                for (int x = (y & 1); x < nx; x += 2)
                {
                    var c = new Rect(r.x + x * cell, r.y + y * cell, cell, cell);
                    c.xMax = Mathf.Min(c.xMax, r.xMax); c.yMax = Mathf.Min(c.yMax, r.yMax);
                    GradientRect(c, dark, dark, dark, dark);
                }
        }

        public static void Swatch(Rect r, Color color, float radius)
        {
            if (color.a < 0.999f)
            {
                Checker(r, Mathf.Max(4f, r.height / 3f));
                var opaque = color; opaque.a = 1f;
                // Left half opaque, right half with real alpha, like Unity's colour field.
                GradientRect(new Rect(r.x, r.y, r.width * 0.5f, r.height), opaque, opaque, opaque, opaque);
                GradientRect(new Rect(r.center.x, r.y, r.width * 0.5f, r.height), color, color, color, color);
                RoundRectOutline(r, radius, 1.5f, new Color(0, 0, 0, 0.35f));
                return;
            }
            RoundRect(r, radius, color);
        }

        public static void RoundRectOutline(Rect r, float radius, float width, Color color)
        {
            // Four bars; enough for the small swatches and panels this is used for.
            Line(new Vector2(r.xMin + radius, r.yMin), new Vector2(r.xMax - radius, r.yMin), width, color);
            Line(new Vector2(r.xMin + radius, r.yMax), new Vector2(r.xMax - radius, r.yMax), width, color);
            Line(new Vector2(r.xMin, r.yMin + radius), new Vector2(r.xMin, r.yMax - radius), width, color);
            Line(new Vector2(r.xMax, r.yMin + radius), new Vector2(r.xMax, r.yMax - radius), width, color);
        }
    }
}

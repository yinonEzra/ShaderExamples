using System;
using UnityEngine;

namespace LiveControls
{
    /// <summary>
    /// Popup colour picker: saturation/value square, hue bar, and R G B A sliders that show the numbers.
    /// Opens next to the swatch that was clicked; click outside it or press Esc to close.
    /// </summary>
    public class LiveColorPicker : ILiveSurface
    {
        static LiveColorPicker _instance;

        Func<Color> _get;
        Action<Color> _set;
        string _title;
        bool _alpha;
        Rect _anchor;
        Rect _rect;
        Color _original;
        float _h, _s, _v;
        int _drag; // 0 none, 1 SV square, 2 hue bar, 3+ channel sliders
        int _idBase;

        const float Width = 300f;
        const float Inner = Width - Theme.Pad * 2f;

        public int Layer => 2;
        public bool Visible => _get != null;

        /// <summary>The colour being edited right now, or null.</summary>
        public static object Target { get; private set; }

        public static void Open(Rect anchorGui, string title, Func<Color> get, Action<Color> set, bool showAlpha = true, object target = null)
        {
            if (_instance == null)
            {
                _instance = new LiveColorPicker();
                _instance._idBase = 900000;
            }
            var p = _instance;
            p._get = get; p._set = set; p._title = title; p._alpha = showAlpha; p._anchor = anchorGui;
            p._original = get();
            Color.RGBToHSV(p._original, out p._h, out p._s, out p._v);
            Target = target;
            LiveUI.Register(p);
        }

        public static void Close()
        {
            if (_instance == null) return;
            _instance._get = null;
            Target = null;
            LiveUI.Unregister(_instance);
        }

        public static bool IsOpenFor(object target) => _instance != null && _instance._get != null && Equals(Target, target);

        float Height => 42f + 170f + 12f + 16f + 14f + (_alpha ? 4 : 3) * 44f + 8f + 30f + Theme.Pad;

        Rect SV => new Rect(_rect.x + Theme.Pad, _rect.y + 42f, Inner, 170f);
        Rect Hue => new Rect(_rect.x + Theme.Pad, SV.yMax + 12f, Inner, 16f);
        Rect Channel(int i) => new Rect(_rect.x + Theme.Pad, Hue.yMax + 14f + i * 44f, Inner, 40f);
        Rect Footer => new Rect(_rect.x + Theme.Pad, _rect.yMax - Theme.Pad - 30f, Inner, 30f);

        public void Layout()
        {
            var screen = LiveUI.ScreenSize;
            float h = Height;
            // Prefer the right side of the swatch, then the left; keep on screen.
            float x = _anchor.xMax + 14f;
            if (x + Width > screen.x - 8f) x = _anchor.xMin - 14f - Width;
            x = Mathf.Clamp(x, 8f, Mathf.Max(8f, screen.x - Width - 8f));
            float y = Mathf.Clamp(_anchor.center.y - h * 0.5f, 8f, Mathf.Max(8f, screen.y - h - 8f));
            _rect = new Rect(x, y, Width, h);
        }

        public bool HitTest(Vector2 p) => _rect.Contains(p);

        public void OnCaptureLost()
        {
            _drag = 0;
            LiveWidgets.Active = 0;
        }

        public bool HandleEvent(Event e)
        {
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                Close();
                return true;
            }
            if (e.type == EventType.MouseDown && !_rect.Contains(e.mousePosition))
            {
                // Let the click through, so a second swatch opens straight away.
                Close();
                return false;
            }
            if (e.type == EventType.KeyDown) return false;

            LiveWidgets.Begin(this);
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (SV.Contains(e.mousePosition)) _drag = 1;
                else if (Hue.Expand(4f).Contains(e.mousePosition)) _drag = 2;
                if (_drag != 0) { DragHSV(e.mousePosition); return true; }
                if (Footer.Contains(e.mousePosition) && e.mousePosition.x < Footer.x + 44f)
                {
                    // Click the "before" half of the preview to go back to the original colour.
                    Apply(_original, true);
                    return true;
                }
            }
            if (e.type == EventType.MouseDrag && _drag != 0)
            {
                DragHSV(e.mousePosition);
                return true;
            }
            if (e.type == EventType.MouseUp && _drag != 0)
            {
                _drag = 0;
                return true;
            }

            Channels();
            return LiveWidgets.Used || _rect.Contains(e.mousePosition);
        }

        void DragHSV(Vector2 m)
        {
            if (_drag == 1)
            {
                _s = Mathf.Clamp01((m.x - SV.x) / SV.width);
                _v = 1f - Mathf.Clamp01((m.y - SV.y) / SV.height);
            }
            else if (_drag == 2)
            {
                _h = Mathf.Clamp01((m.x - Hue.x) / Hue.width);
                if (_h >= 1f) _h = 0.9999f;
            }
            var c = Color.HSVToRGB(_h, _s, _v);
            c.a = _get().a;
            Apply(c, false);
        }

        void Apply(Color c, bool updateHsv)
        {
            _set(c);
            if (updateHsv)
            {
                Color.RGBToHSV(c, out float h, out float s, out float v);
                // Keep hue and saturation when they become undefined, so dragging back restores them.
                if (v > 0.001f && s > 0.001f) _h = h;
                if (v > 0.001f) _s = s;
                _v = v;
            }
        }

        void Channels()
        {
            var c = _get();
            string[] names = { "R", "G", "B", "A" };
            int count = _alpha ? 4 : 3;
            for (int i = 0; i < count; i++)
            {
                float v = c[i];
                var r = Channel(i);
                if (LiveWidgets.Slider(_idBase + i, r, names[i], ref v, 0f, 1f, _original[i]))
                {
                    c[i] = v;
                    Apply(c, true);
                }
            }
        }

        public void Draw()
        {
            if (_get == null) return;
            LiveWidgets.Begin(this);
            var c = _get();

            // Shadow, body, title.
            Draw2D.RoundRect(new Rect(_rect.x + 2f, _rect.y + 6f, _rect.width, _rect.height), Theme.Radius + 2f, new Color(0, 0, 0, 0.35f));
            Draw2D.RoundRect(_rect.Expand(1f), Theme.Radius + 1f, Theme.PanelBorder);
            Draw2D.RoundRect(_rect, Theme.Radius, new Color(Theme.PanelBg.r, Theme.PanelBg.g, Theme.PanelBg.b, 0.97f));
            Theme.Label(new Rect(_rect.x + Theme.Pad, _rect.y + 8f, Inner, 26f), _title, 18, Theme.Text, TextAnchor.MiddleLeft, true);

            // Saturation / value square, built from small cells so the gradient is right.
            var sv = SV;
            const int cells = 12;
            for (int y = 0; y < cells; y++)
                for (int x = 0; x < cells; x++)
                {
                    float s0 = (float)x / cells, s1 = (float)(x + 1) / cells;
                    float v0 = 1f - (float)y / cells, v1 = 1f - (float)(y + 1) / cells;
                    var cell = new Rect(sv.x + sv.width * s0, sv.y + sv.height * (1f - v0), sv.width / cells, sv.height / cells);
                    Draw2D.GradientRect(cell, Color.HSVToRGB(_h, s0, v0), Color.HSVToRGB(_h, s1, v0), Color.HSVToRGB(_h, s1, v1), Color.HSVToRGB(_h, s0, v1));
                }
            var svKnob = new Vector2(sv.x + _s * sv.width, sv.y + (1f - _v) * sv.height);
            Draw2D.Ring(svKnob, 8f, 3f, Color.white);
            Draw2D.Ring(svKnob, 10.5f, 1.5f, new Color(0, 0, 0, 0.5f));

            // Hue bar.
            var hue = Hue;
            const int hs = 24;
            for (int i = 0; i < hs; i++)
            {
                float a = (float)i / hs, b = (float)(i + 1) / hs;
                var ca = Color.HSVToRGB(a, 1f, 1f); var cb = Color.HSVToRGB(b >= 1f ? 0f : b, 1f, 1f);
                Draw2D.GradientRect(new Rect(hue.x + hue.width * a, hue.y, hue.width / hs + 0.5f, hue.height), ca, cb, cb, ca);
            }
            float hx = hue.x + _h * hue.width;
            Draw2D.RoundRect(new Rect(hx - 4f, hue.y - 4f, 8f, hue.height + 8f), 3f, new Color(0, 0, 0, 0.5f));
            Draw2D.RoundRect(new Rect(hx - 2.5f, hue.y - 2.5f, 5f, hue.height + 5f), 2f, Color.white);

            // R G B A sliders: colour is just numbers.
            Channels();

            // Before / after preview and hex.
            var f = Footer;
            Draw2D.Swatch(new Rect(f.x, f.y, 44f, f.height), _original, 0f);
            Draw2D.Swatch(new Rect(f.x + 44f, f.y, 44f, f.height), c, 0f);
            Theme.Label(new Rect(f.x + 100f, f.y, f.width - 100f, f.height), LiveWidgets.Hex(c) + (_alpha ? "   a " + c.a.ToString("0.00") : ""), 16, Theme.TextDim, TextAnchor.MiddleRight);
        }
    }
}

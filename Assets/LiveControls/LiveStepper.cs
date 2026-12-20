using UnityEngine;

namespace LiveControls
{
    /// <summary>Something that can be stepped through one item at a time, such as the polygons of a mesh.</summary>
    public interface ILiveSteppable
    {
        int StepCount { get; }
        /// <summary>The item shown now, 0-based, or -1 when none is.</summary>
        int StepIndex { get; }
        /// <summary>Show the item <paramref name="delta"/> places away, wrapping around at the ends.</summary>
        void Step(int delta);
    }

    /// <summary>
    /// "◀  Polygon 3 / 8  ▶" buttons in the Game view that step a script through its items.
    /// It sits under a scene object (pinTo), or at the bottom of the page.
    /// Comma and period step back and forward while the page is on screen.
    /// </summary>
    [AddComponentMenu("Live Controls/Live Stepper")]
    public class LiveStepper : MonoBehaviour, ILiveSurface
    {
        [Tooltip("Script to step through. It must implement ILiveSteppable.")]
        public MonoBehaviour target;

        [Tooltip("What one item is called, for example Polygon.")]
        public string label = "Item";

        [Tooltip("Show the buttons centred under this object. Empty: at the bottom of the page.")]
        public Transform pinTo;

        [Tooltip("Gap under the pinned object, or above the bottom of the page, in pixels at 1440p.")]
        public float gap = 28f;

        public KeyCode previousKey = KeyCode.Comma;
        public KeyCode nextKey = KeyCode.Period;

        const float Height = 44f;
        const float ButtonWidth = 56f;
        const float MiddleWidth = 190f;

        RectTransform _page;
        ILiveSteppable _steps;
        Rect _rect, _prev, _next, _middle;
        bool _shown;
        float _flashPrev, _flashNext;

        public int Layer => 1;
        public bool Visible => isActiveAndEnabled && _steps != null && _steps.StepCount > 0 && LiveUI.PageOnScreen(_page);

        void Start()
        {
            _page = LiveUI.FindPage(transform);
            _steps = target as ILiveSteppable;
            if (target != null && _steps == null)
                Debug.LogWarning($"{name}: {target.GetType().Name} can't be stepped through (it doesn't implement ILiveSteppable).", this);
        }

        void OnEnable() => LiveUI.Register(this);
        void OnDisable() => LiveUI.Unregister(this);

        public void Layout()
        {
            float width = ButtonWidth * 2f + MiddleWidth;
            Vector2 anchor;
            _shown = true;
            if (pinTo != null)
            {
                var r = ScreenRect(pinTo, out bool inFront);
                _shown = inFront && pinTo.gameObject.activeInHierarchy;
                anchor = new Vector2(r.center.x, r.yMax + gap);
            }
            else
            {
                var screen = LiveUI.ScreenSize;
                anchor = new Vector2(screen.x * 0.5f + LiveUI.PageOffset(_page).x, screen.y - gap - Height);
            }
            _rect = new Rect(anchor.x - width * 0.5f, anchor.y, width, Height);
            _prev = new Rect(_rect.x, _rect.y, ButtonWidth, Height);
            _next = new Rect(_rect.xMax - ButtonWidth, _rect.y, ButtonWidth, Height);
            _middle = new Rect(_prev.xMax, _rect.y, MiddleWidth, Height);
        }

        /// <summary>Screen rect of a renderer's bounds, or of the transform's position.</summary>
        static Rect ScreenRect(Transform t, out bool inFront)
        {
            var rend = t.GetComponent<Renderer>();
            if (rend == null) return LiveUI.GuiRect(t, out inFront);
            var b = rend.bounds;
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = -min;
            inFront = true;
            for (int i = 0; i < 8; i++)
            {
                var p = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                var g = LiveUI.WorldToGui(p, out bool f);
                inFront &= f;
                min = Vector2.Min(min, g);
                max = Vector2.Max(max, g);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        public bool HitTest(Vector2 p) => _shown && _rect.Contains(p);

        public void OnCaptureLost() { }

        public bool HandleEvent(Event e)
        {
            if (_steps == null) return false;
            if (e.type == EventType.MouseDown && e.button == 0 && _shown)
            {
                if (_prev.Contains(e.mousePosition)) { Step(-1); return true; }
                if (_next.Contains(e.mousePosition)) { Step(1); return true; }
                return _rect.Contains(e.mousePosition); // clicks on the label stop here
            }
            if (e.type == EventType.KeyDown && !e.control && !e.command && !e.alt)
            {
                if (e.keyCode == previousKey && previousKey != KeyCode.None) { Step(-1); return true; }
                if (e.keyCode == nextKey && nextKey != KeyCode.None) { Step(1); return true; }
            }
            return false;
        }

        void Step(int delta)
        {
            _steps.Step(delta);
            if (delta < 0) _flashPrev = Time.unscaledTime + 0.25f;
            else _flashNext = Time.unscaledTime + 0.25f;
        }

        public void Draw()
        {
            if (!_shown || _steps == null) return;
            var m = LiveUI.Mouse;
            bool hot = LiveUI.IsHot(this);
            float r = Height * 0.5f;

            Draw2D.RoundRect(new Rect(_rect.x + 2f, _rect.y + 5f, _rect.width, _rect.height), r + 1f, new Color(0f, 0f, 0f, 0.25f));
            Draw2D.RoundRect(_rect.Expand(1f), r + 1f, hot && _rect.Contains(m) ? new Color(1f, 1f, 1f, 0.25f) : Theme.PanelBorder);
            Draw2D.RoundRect(_rect, r, Theme.PanelBg);

            DrawButton(_prev, -1, hot && _prev.Contains(m), Time.unscaledTime < _flashPrev);
            DrawButton(_next, 1, hot && _next.Contains(m), Time.unscaledTime < _flashNext);

            int i = _steps.StepIndex;
            string text = $"{label} {(i >= 0 ? (i + 1).ToString() : "–")} / {_steps.StepCount}";
            Theme.Label(_middle, text, 18, Theme.Text, TextAnchor.MiddleCenter, true);
        }

        static void DrawButton(Rect r, int dir, bool hover, bool flash)
        {
            var c = r.center;
            if (hover || flash) Draw2D.Disc(c, Height * 0.5f - 5f, flash ? Theme.Accent : Theme.HoverFill);
            var ink = hover || flash ? Theme.Text : Theme.TextDim;
            float s = 7f;
            if (dir < 0) Draw2D.Triangle(c + new Vector2(-s, 0f), c + new Vector2(s * 0.7f, -s), c + new Vector2(s * 0.7f, s), ink);
            else Draw2D.Triangle(c + new Vector2(s, 0f), c + new Vector2(-s * 0.7f, s), c + new Vector2(-s * 0.7f, -s), ink);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace LiveControls
{
    /// <summary>Something on a page that can go back to how it was when play mode started.</summary>
    public interface ILiveResettable
    {
        void ResetToStart();
    }

    /// <summary>
    /// A "Reset page" button in a corner of the page. It puts every live control on the page
    /// (dragged handles, rotations, panel values, material values) back to how they were when
    /// play mode started. Shift+R does the same for the page on screen.
    /// </summary>
    [AddComponentMenu("Live Controls/Live Page Reset")]
    public class LivePageReset : MonoBehaviour, ILiveSurface
    {
        public LiveInspector.Corner corner = LiveInspector.Corner.TopLeft;

        [Tooltip("Distance from the page's corner, in pixels at 1440p.")]
        public Vector2 margin = new Vector2(48f, 48f);

        public string label = "Reset page";

        const float Height = 40f;
        const float FlashTime = 0.6f;

        readonly List<ILiveResettable> _targets = new List<ILiveResettable>();
        RectTransform _page;
        Rect _rect;
        float _flashUntil;

        public int Layer => 1;
        public bool Visible => isActiveAndEnabled && LiveUI.PageOnScreen(_page);

        void Start() => _page = LiveUI.FindPage(transform);
        void OnEnable() => LiveUI.Register(this);
        void OnDisable() => LiveUI.Unregister(this);

        /// <summary>Resets every live control on this page.</summary>
        public void ResetPage()
        {
            _targets.Clear();
            var root = _page != null ? (Transform)_page : transform;
            foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb is ILiveResettable r) _targets.Add(r);
            foreach (var r in _targets) r.ResetToStart();
            _flashUntil = Time.unscaledTime + FlashTime;
        }

        public void Layout()
        {
            var screen = LiveUI.ScreenSize;
            var offset = LiveUI.PageOffset(_page);
            float width = 58f + label.Length * 9.5f;
            bool left = corner == LiveInspector.Corner.TopLeft || corner == LiveInspector.Corner.BottomLeft;
            bool top = corner == LiveInspector.Corner.TopLeft || corner == LiveInspector.Corner.TopRight;
            float x = left ? margin.x : screen.x - width - margin.x;
            float y = top ? margin.y : screen.y - Height - margin.y;
            _rect = new Rect(x + offset.x, y, width, Height);
        }

        public bool HitTest(Vector2 p) => _rect.Contains(p);

        public void OnCaptureLost() { }

        public bool HandleEvent(Event e)
        {
            if (e.type == EventType.MouseDown && e.button == 0 && _rect.Contains(e.mousePosition))
            {
                ResetPage();
                return true;
            }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.R && e.shift)
            {
                ResetPage();
                return true;
            }
            return false;
        }

        public void Draw()
        {
            bool hot = LiveUI.IsHot(this) && _rect.Contains(LiveUI.Mouse);
            float flash = Mathf.Clamp01((_flashUntil - Time.unscaledTime) / FlashTime);

            Draw2D.RoundRect(new Rect(_rect.x + 2f, _rect.y + 5f, _rect.width, _rect.height), Height * 0.5f + 1f, new Color(0f, 0f, 0f, 0.25f));
            Draw2D.RoundRect(_rect.Expand(1f), Height * 0.5f + 1f, hot ? new Color(1f, 1f, 1f, 0.25f) : Theme.PanelBorder);
            var bg = Color.Lerp(Theme.PanelBg, Theme.Accent, flash * 0.8f);
            if (hot) bg = Color.Lerp(bg, Color.white, 0.06f);
            Draw2D.RoundRect(_rect, Height * 0.5f, bg);

            var ink = hot || flash > 0f ? Theme.Text : Theme.TextDim;
            DrawIcon(new Vector2(_rect.x + 24f, _rect.center.y), 8.5f, ink);
            Theme.Label(new Rect(_rect.x + 42f, _rect.y, _rect.width - 50f, Height), label, 17, ink, TextAnchor.MiddleLeft, true);
        }

        /// <summary>An anticlockwise arrow: "back to the start".</summary>
        static void DrawIcon(Vector2 c, float r, Color color)
        {
            const int n = 16;
            const float a0 = 130f * Mathf.Deg2Rad, a1 = 420f * Mathf.Deg2Rad;
            Vector2 At(float a) => c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            var prev = At(a0);
            for (int i = 1; i <= n; i++)
            {
                var p = At(Mathf.Lerp(a0, a1, i / (float)n));
                Draw2D.Line(prev, p, 2.25f, color);
                prev = p;
            }
            // Arrowhead at the start of the arc, pointing back along it (anticlockwise on screen).
            var tip = At(a0);
            var along = -new Vector2(-Mathf.Sin(a0), Mathf.Cos(a0));
            var side = new Vector2(-along.y, along.x);
            Draw2D.Triangle(tip + along * 4.5f, tip - along * 2.5f + side * 4.5f, tip - along * 2.5f - side * 4.5f, color);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace LiveControls
{
    /// <summary>
    /// A "Perspective | Ortho" switch on a page that changes the main camera's projection.
    /// The orthographic view is sized so the canvas keeps its size, so the page's text and
    /// diagrams stay put and only the 3D objects change. With orthoOnArrive the camera goes
    /// Ortho as soon as you move to the page. Moving to another page puts it back to
    /// perspective, so the other pages are never affected. O switches it while the page is on screen.
    /// </summary>
    [AddComponentMenu("Live Controls/Live Camera Projection Toggle")]
    public class LiveCameraProjectionToggle : MonoBehaviour, ILiveSurface, ILiveResettable
    {
        [Tooltip("Camera to switch. Empty: the main camera.")]
        public Camera targetCamera;

        [Tooltip("Switch to Ortho as soon as you move to this page. Moving to another page always goes back to perspective.")]
        public bool orthoOnArrive = true;

        [Tooltip("Orthographic size. 0: match the canvas, so the page looks the same size in both modes.")]
        public float orthographicSize;

        [Tooltip("Objects attached to the camera and sized to fill the perspective view, such as the deck background. " +
                 "In Ortho they shrink so they still fill the view the same way. Empty: the camera's children that have a renderer.")]
        public List<Transform> keepFramed = new List<Transform>();

        public LiveInspector.Corner corner = LiveInspector.Corner.TopRight;

        [Tooltip("Distance from the page's corner, in pixels at 1440p.")]
        public Vector2 margin = new Vector2(48f, 48f);

        public KeyCode shortcut = KeyCode.O;

        const float Width = 290f;
        const float Height = 40f;

        RectTransform _page;
        Camera _cam;
        PresentationManager _deck;
        bool _wasTarget;
        bool _ortho;
        bool _startOrtho;
        float _startSize;
        Rect _rect, _left, _right;

        struct Framed { public Transform T; public Vector3 Position, Scale; }
        readonly List<Framed> _framed = new List<Framed>();

        public int Layer => 1;
        public bool Visible => isActiveAndEnabled && LiveUI.PageOnScreen(_page);
        public bool Ortho => _ortho;

        void Start()
        {
            _page = LiveUI.FindPage(transform);
            _deck = FindFirstObjectByType<PresentationManager>();
            _cam = targetCamera != null ? targetCamera : Camera.main;
            if (_cam != null)
            {
                _startOrtho = _cam.orthographic;
                _startSize = _cam.orthographicSize;
                if (keepFramed.Count == 0)
                    foreach (Transform child in _cam.transform)
                        if (child.GetComponent<Renderer>() != null) keepFramed.Add(child);
                foreach (var t in keepFramed)
                    if (t != null) _framed.Add(new Framed { T = t, Position = t.localPosition, Scale = t.localScale });
            }
        }

        void OnEnable() => LiveUI.Register(this);

        void OnDisable()
        {
            LiveUI.Unregister(this);
            SetOrtho(false);
        }

        void Update()
        {
            bool target = IsTarget();
            if (target != _wasTarget)
            {
                _wasTarget = target;
                // Moving to this page: Ortho right away. Moving to another: back to perspective.
                SetOrtho(target && orthoOnArrive);
            }
            else if (!target && _ortho) SetOrtho(false);
        }

        /// <summary>Whether this is the page being moved to, or the one on screen.</summary>
        bool IsTarget()
        {
            if (_deck != null && _deck.TargetPage != null) return _deck.TargetPage == _page;
            return Mathf.Abs(LiveUI.PageOffset(_page).x) <= 4f;
        }

        public void ResetToStart() => SetOrtho(orthoOnArrive && IsTarget());

        public void SetOrtho(bool on)
        {
            if (_cam == null) return;
            _ortho = on;
            if (on)
            {
                _cam.orthographic = true;
                _cam.orthographicSize = orthographicSize > 0f ? orthographicSize : MatchingSize();
            }
            else
            {
                _cam.orthographic = _startOrtho;
                _cam.orthographicSize = _startSize;
            }
            Reframe(on);
        }

        /// <summary>
        /// A perspective camera sees more of a far object than an orthographic one does, so the
        /// background would look zoomed in. Shrink it toward the view centre by the ratio of the two views.
        /// </summary>
        void Reframe(bool ortho)
        {
            float tanHalf = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            foreach (var f in _framed)
            {
                if (f.T == null) continue;
                f.T.localPosition = f.Position;
                f.T.localScale = f.Scale;
                if (!ortho || _startOrtho) continue;

                var local = _cam.transform.InverseTransformPoint(f.T.position);
                if (local.z <= 0.0001f) continue;
                float k = _cam.orthographicSize / (local.z * tanHalf);
                f.T.position = _cam.transform.TransformPoint(new Vector3(local.x * k, local.y * k, local.z));
                f.T.localScale = f.Scale * k;
            }
        }

        /// <summary>The size at which the camera canvas is as big as it is in perspective.</summary>
        float MatchingSize()
        {
            var canvas = _page != null ? _page.GetComponentInParent<Canvas>() : null;
            if (canvas != null) canvas = canvas.rootCanvas;
            float distance = canvas != null && canvas.renderMode == RenderMode.ScreenSpaceCamera ? canvas.planeDistance : 10f;
            return distance * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        }

        public void Layout()
        {
            var screen = LiveUI.ScreenSize;
            var offset = LiveUI.PageOffset(_page);
            bool left = corner == LiveInspector.Corner.TopLeft || corner == LiveInspector.Corner.BottomLeft;
            bool top = corner == LiveInspector.Corner.TopLeft || corner == LiveInspector.Corner.TopRight;
            float x = left ? margin.x : screen.x - Width - margin.x;
            float y = top ? margin.y : screen.y - Height - margin.y;
            _rect = new Rect(x + offset.x, y, Width, Height);
            _left = new Rect(_rect.x, _rect.y, _rect.width * 0.55f, _rect.height);
            _right = new Rect(_left.xMax, _rect.y, _rect.width - _left.width, _rect.height);
        }

        public bool HitTest(Vector2 p) => _rect.Contains(p);

        public void OnCaptureLost() { }

        public bool HandleEvent(Event e)
        {
            if (e.type == EventType.MouseDown && e.button == 0 && _rect.Contains(e.mousePosition))
            {
                SetOrtho(_right.Contains(e.mousePosition));
                return true;
            }
            if (e.type == EventType.KeyDown && e.keyCode == shortcut && shortcut != KeyCode.None && !e.shift && !e.control && !e.command && !e.alt)
            {
                SetOrtho(!_ortho);
                return true;
            }
            return false;
        }

        public void Draw()
        {
            var m = LiveUI.Mouse;
            bool hot = LiveUI.IsHot(this);
            float r = Height * 0.5f;

            Draw2D.RoundRect(new Rect(_rect.x + 2f, _rect.y + 5f, _rect.width, _rect.height), r + 1f, new Color(0f, 0f, 0f, 0.25f));
            Draw2D.RoundRect(_rect.Expand(1f), r + 1f, hot && _rect.Contains(m) ? new Color(1f, 1f, 1f, 0.25f) : Theme.PanelBorder);
            Draw2D.RoundRect(_rect, r, Theme.PanelBg);

            var on = _ortho ? _right : _left;
            Draw2D.RoundRect(on.Expand(-4f), r - 4f, Theme.Accent);
            var off = _ortho ? _left : _right;
            if (hot && off.Contains(m)) Draw2D.RoundRect(off.Expand(-4f), r - 4f, Theme.HoverFill);

            Theme.Label(_left, "Perspective", 16, !_ortho || (hot && _left.Contains(m)) ? Theme.Text : Theme.TextDim, TextAnchor.MiddleCenter, true);
            Theme.Label(_right, "Ortho", 16, _ortho || (hot && _right.Contains(m)) ? Theme.Text : Theme.TextDim, TextAnchor.MiddleCenter, true);
        }
    }
}

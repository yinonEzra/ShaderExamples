using System.Collections.Generic;
using UnityEngine;

namespace LiveControls
{
    /// <summary>
    /// Lets you drag transforms (for example mesh vertices) with the mouse in the Game view.
    /// Each target shows as a dot. Click a dot to select it and get a move gizmo; drag the dot to move it freely.
    /// Hold Ctrl or Cmd to snap, scroll over the selected handle to move it toward or away from the camera,
    /// press R to reset the selected target (Shift+R resets all), Esc to deselect.
    /// </summary>
    [AddComponentMenu("Live Controls/Live Transform Handles")]
    public class LiveTransformHandles : MonoBehaviour, ILiveSurface, ILiveResettable
    {
        public enum AxisSpace { World, Parent }

        [Tooltip("Transforms you can drag. Empty: this object's children.")]
        public List<Transform> targets = new List<Transform>();

        [Tooltip("World: gizmo arrows follow the world axes. Parent: they follow each target's parent, so dragging an arrow changes one local position value.")]
        public AxisSpace axisSpace = AxisSpace.Parent;

        [Tooltip("Show the parent's Z axis as the green Y arrow and its Y axis as the blue Z arrow, to match the (x, z, y) order VertexPositionsToText prints.")]
        public bool swapYZ;

        [Tooltip("Move only in the parent's X/Y plane, for flat diagrams: no Z arrow, and the centre square slides along the plane.")]
        public bool flat;

        [Tooltip("Snap step in local units while Ctrl or Cmd is held, and the step for the scroll wheel.")]
        public float snapStep = 0.1f;

        [Tooltip("Gizmo arrow length, in pixels at 1440p.")]
        public float gizmoSize = 125f;

        [Tooltip("Dot radius, in pixels at 1440p.")]
        public float dotRadius = 9f;

        public Color dotColor = new Color(1f, 1f, 1f, 0.95f);

        [Tooltip("How visible the dots are while the mouse is far away. They become solid as the mouse gets close.")]
        [Range(0f, 1f)]
        public float idleDotOpacity = 0.6f;

        readonly TranslateGizmo _gizmo = new TranslateGizmo();
        readonly List<Vector3> _start = new List<Vector3>();
        readonly List<Vector2> _dots = new List<Vector2>();
        readonly List<bool> _dotShown = new List<bool>();
        RectTransform _page;
        int _selected = -1;
        int _hotDot = -1;
        int _hotPart = TranslateGizmo.None;
        Vector3 _dragStartLocal;

        public int Layer => 0;
        public bool Visible => isActiveAndEnabled && targets.Count > 0 && LiveUI.PageOnScreen(_page);

        void Start()
        {
            if (targets.Count == 0)
                foreach (Transform child in transform) targets.Add(child);
            targets.RemoveAll(t => t == null);
            foreach (var t in targets) _start.Add(t.localPosition);
            _page = LiveUI.FindPage(transform);
        }

        void OnEnable() => LiveUI.Register(this);
        void OnDisable() => LiveUI.Unregister(this);

        /// <summary>Puts every target back where it was when play mode started.</summary>
        public void ResetAll()
        {
            for (int i = 0; i < targets.Count && i < _start.Count; i++) targets[i].localPosition = _start[i];
        }

        public void ResetToStart()
        {
            _selected = -1;
            ResetAll();
        }

        // ---------- Axes ----------

        /// <summary>Local component shown on handle axis i (red, green, blue).</summary>
        int Component(int axis) => swapYZ && axis > 0 ? 3 - axis : axis;

        Vector3 LocalAxis(int axis)
        {
            var v = Vector3.zero;
            v[Component(axis)] = 1f;
            return v;
        }

        void SetGizmoAxes(Transform t)
        {
            for (int i = 0; i < 3; i++)
            {
                var local = LocalAxis(i);
                _gizmo.Axes[i] = axisSpace == AxisSpace.Parent && t.parent != null
                    ? t.parent.TransformDirection(local).normalized
                    : local;
            }
            _gizmo.LockedAxis = TranslateGizmo.None;
            if (flat)
                for (int i = 0; i < 3; i++)
                    if (Component(i) == 2) _gizmo.LockedAxis = i;
        }

        Vector3 WorldToLocal(Transform t, Vector3 world) =>
            t.parent != null ? t.parent.InverseTransformPoint(world) : world;

        // ---------- Surface ----------

        public void Layout()
        {
            _dots.Clear();
            _dotShown.Clear();
            foreach (var t in targets)
            {
                var g = LiveUI.WorldToGui(t.position, out bool inFront);
                _dots.Add(g);
                _dotShown.Add(inFront && t.gameObject.activeInHierarchy);
            }
            // Another set of handles (a rotate gizmo, say) took the mouse: let go of this selection.
            if (LiveUI.Captured != null && LiveUI.Captured != (ILiveSurface)this && LiveUI.Captured.Layer == Layer)
                _selected = -1;
            if (_selected >= targets.Count) _selected = -1;
            if (_selected >= 0)
            {
                var t = targets[_selected];
                _gizmo.Size = gizmoSize;
                _gizmo.Position = t.position;
                SetGizmoAxes(t);
                _gizmo.Layout();
            }

            var m = LiveUI.Mouse;
            _hotPart = _selected >= 0 ? _gizmo.Pick(m) : TranslateGizmo.None;
            _hotDot = _hotPart == TranslateGizmo.None ? DotAt(m) : -1;
        }

        int DotAt(Vector2 m)
        {
            int best = -1;
            float bestDist = dotRadius + 6f;
            for (int i = 0; i < _dots.Count; i++)
            {
                if (!_dotShown[i] || i == _selected) continue;
                float d = (_dots[i] - m).magnitude;
                if (d < bestDist) { bestDist = d; best = i; }
            }
            return best;
        }

        public bool HitTest(Vector2 p) => _hotPart != TranslateGizmo.None || _hotDot >= 0;

        public void OnCaptureLost() => _gizmo.EndDrag();

        public bool HandleEvent(Event e)
        {
            switch (e.type)
            {
                case EventType.MouseDown:
                    if (e.button != 0) return false;
                    if (_hotPart != TranslateGizmo.None)
                    {
                        BeginDrag(_hotPart, e.mousePosition);
                        return true;
                    }
                    if (_hotDot >= 0)
                    {
                        // Select and start moving straight away, in the camera plane.
                        _selected = _hotDot;
                        Layout();
                        BeginDrag(TranslateGizmo.Center, e.mousePosition);
                        return true;
                    }
                    // Clicking empty space deselects, but lets the click through.
                    _selected = -1;
                    return false;

                case EventType.MouseDrag:
                    if (!_gizmo.Dragging || _selected < 0) return false;
                    Drag(e.mousePosition, e.control || e.command);
                    return true;

                case EventType.MouseUp:
                    if (!_gizmo.Dragging) return false;
                    _gizmo.EndDrag();
                    return true;

                case EventType.ScrollWheel:
                    if (flat || _selected < 0 || (_hotPart == TranslateGizmo.None && _hotDot != _selected)) return false;
                    Nudge(e.delta.y < 0f ? 1f : -1f);
                    return true;

                case EventType.KeyDown:
                    if (e.keyCode == KeyCode.Escape)
                    {
                        if (_gizmo.Dragging && _selected >= 0)
                        {
                            targets[_selected].localPosition = _dragStartLocal;
                            _gizmo.EndDrag();
                            return true;
                        }
                        if (_selected >= 0) { _selected = -1; return true; }
                        return false;
                    }
                    if (e.keyCode == KeyCode.R)
                    {
                        if (e.shift) { ResetAll(); return true; }
                        if (_selected >= 0) { targets[_selected].localPosition = _start[_selected]; return true; }
                    }
                    return false;
            }
            return false;
        }

        void BeginDrag(int part, Vector2 mouse)
        {
            _dragStartLocal = targets[_selected].localPosition;
            _gizmo.BeginDrag(part, mouse);
        }

        void Drag(Vector2 mouse, bool snap)
        {
            var t = targets[_selected];
            var world = t.parent != null ? t.parent.TransformPoint(_dragStartLocal) : _dragStartLocal;
            var local = WorldToLocal(t, world + _gizmo.DragDelta(mouse));

            int part = _gizmo.DragPart;
            for (int axis = 0; axis < 3; axis++)
            {
                int c = Component(axis);
                if ((axisSpace == AxisSpace.Parent || flat) && (!TranslateGizmo.Moves(part, axis) || (flat && c == 2)))
                {
                    local[c] = _dragStartLocal[c]; // keep untouched values exact
                    continue;
                }
                if (snap && snapStep > 0f) local[c] = Mathf.Round(local[c] / snapStep) * snapStep;
            }
            t.localPosition = local;
        }

        /// <summary>Moves the selected target one step along the handle that points most toward the camera.</summary>
        void Nudge(float towardCamera)
        {
            var t = targets[_selected];
            var cam = LiveUI.Camera;
            var view = (t.position - cam.transform.position).normalized;
            int axis = 0;
            float best = -1f;
            for (int i = 0; i < 3; i++)
            {
                float d = Mathf.Abs(Vector3.Dot(_gizmo.Axes[i], view));
                if (d > best) { best = d; axis = i; }
            }
            // Positive along the axis moves away from the camera when the axis points away.
            float sign = Vector3.Dot(_gizmo.Axes[axis], view) > 0f ? -1f : 1f;
            float step = snapStep > 0f ? snapStep : 0.1f;
            if (axisSpace == AxisSpace.Parent)
            {
                var local = t.localPosition;
                int c = Component(axis);
                local[c] = Mathf.Round((local[c] + towardCamera * sign * step) / step) * step;
                t.localPosition = local;
            }
            else
            {
                t.position += _gizmo.Axes[axis] * (towardCamera * sign * step);
            }
        }

        public void Draw()
        {
            bool hot = LiveUI.IsHot(this);
            for (int i = 0; i < _dots.Count; i++)
            {
                if (!_dotShown[i] || i == _selected) continue;
                bool h = hot && i == _hotDot;
                var p = _dots[i];
                // Far from the mouse a dot is a thin ring, so it hides little of the labels; close by it fills in.
                float near = h ? 1f : Mathf.InverseLerp(dotRadius * 12f, dotRadius * 3f, (p - LiveUI.Mouse).magnitude);
                float alpha = Mathf.Lerp(idleDotOpacity, 1f, near);
                float r = h ? dotRadius * 1.25f : Mathf.Lerp(dotRadius * 0.75f, dotRadius, near);
                var c = h ? Theme.Highlight : dotColor;
                Draw2D.Ring(p, r, 4.5f, new Color(0f, 0f, 0f, 0.35f * alpha));
                Draw2D.Disc(p, r, new Color(c.r, c.g, c.b, c.a * near));
                Draw2D.Ring(p, r - 1.25f, 2.5f, new Color(c.r, c.g, c.b, c.a * alpha));
            }
            if (_selected >= 0 && _dotShown[_selected])
                _gizmo.Draw(hot ? _hotPart : TranslateGizmo.None);
        }
    }
}

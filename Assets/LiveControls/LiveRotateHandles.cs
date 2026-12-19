using System.Reflection;
using UnityEngine;

namespace LiveControls
{
    /// <summary>
    /// Rotate an object in the Game view with a Unity-style rotate gizmo: click the round
    /// handle (at the pivot, or off to the side with handleOffset) to show it, then drag a ring,
    /// the outer ring, or inside the sphere. Click the handle again, empty space, or Esc to hide it.
    /// In flat mode it shows one ring around the parent's Z axis instead, always visible,
    /// and it can turn a float field (an angle in degrees) instead of the transform.
    /// </summary>
    [AddComponentMenu("Live Controls/Live Rotate Handles")]
    public class LiveRotateHandles : MonoBehaviour, ILiveSurface, ILiveResettable
    {
        public enum AxisSpace { Local, Parent }

        [Tooltip("What to rotate. Empty: this object. It turns around its own pivot.")]
        public Transform target;

        [Tooltip("Local: the rings turn with the object. Parent: they stay lined up with its parent.")]
        public AxisSpace axisSpace = AxisSpace.Parent;

        [Tooltip("Turn only around the parent's Z axis, for flat diagrams: a single ring, always shown.")]
        public bool flat;

        [Header("Turn a value instead of the transform")]
        [Tooltip("Optional: a script with a float field, in degrees, that the ring turns. The transform then stays as it is.")]
        public MonoBehaviour angleTarget;
        public string angleField;

        [Tooltip("Snap step in degrees while Ctrl or Cmd is held.")]
        public float snapDegrees = 15f;

        [Tooltip("Ring radius, in pixels at 1440p.")]
        public float gizmoSize = 120f;

        [Tooltip("Radius of the round handle you click to show the gizmo, in pixels at 1440p.")]
        public float handleRadius = 14f;

        [Tooltip("Where the handle sits, relative to the pivot, in pixels at 1440p (y down). Move it off the pivot when something else sits there.")]
        public Vector2 handleOffset;

        [Tooltip("How visible a flat ring is while the mouse is elsewhere.")]
        [Range(0f, 1f)]
        public float idleRingOpacity = 0.55f;

        readonly RotateGizmo _gizmo = new RotateGizmo();
        RectTransform _page;
        FieldInfo _field;
        Quaternion _startRotation;
        float _startValue;
        Quaternion _dragStartRotation;
        float _dragStartValue;
        bool _selected;
        Vector2 _pivot;
        Vector2 _handle;
        bool _handleShown;
        bool _hotHandle;
        int _hotPart = RotateGizmo.None;

        Transform Target => target != null ? target : transform;
        bool GizmoShown => flat || _selected;

        public int Layer => 0;
        public bool Visible => isActiveAndEnabled && LiveUI.PageOnScreen(_page);

        void Start()
        {
            _page = LiveUI.FindPage(transform);
            _startRotation = Target.localRotation;
            if (angleTarget != null && !string.IsNullOrEmpty(angleField))
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                for (var t = angleTarget.GetType(); t != null && _field == null; t = t.BaseType)
                    _field = t.GetField(angleField, flags);
                if (_field != null && _field.FieldType == typeof(float))
                    _startValue = (float)_field.GetValue(angleTarget);
                else
                {
                    Debug.LogWarning($"{name}: {angleTarget.GetType().Name} has no float field '{angleField}'.", this);
                    _field = null;
                }
            }
        }

        void OnEnable() => LiveUI.Register(this);
        void OnDisable() => LiveUI.Unregister(this);

        /// <summary>Puts the rotation (or the angle value) back to where it was when play mode started.</summary>
        public void ResetRotation()
        {
            if (_field != null) _field.SetValue(angleTarget, _startValue);
            else Target.localRotation = _startRotation;
        }

        public void ResetToStart()
        {
            _gizmo.EndDrag();
            _selected = false;
            ResetRotation();
        }

        void SetAxes()
        {
            var t = Target;
            var basis = axisSpace == AxisSpace.Local ? t : t.parent;
            for (int i = 0; i < 3; i++)
            {
                var local = Vector3.zero;
                local[i] = 1f;
                _gizmo.Axes[i] = basis != null ? basis.TransformDirection(local).normalized : local;
            }
            _gizmo.OnlyAxis = flat ? 2 : RotateGizmo.None;
            _gizmo.IdleAlpha = flat ? idleRingOpacity : 1f;
        }

        // ---------- Surface ----------

        public void Layout()
        {
            var t = Target;
            _pivot = LiveUI.WorldToGui(t.position, out bool inFront);
            _handle = _pivot + handleOffset;
            _handleShown = inFront && t.gameObject.activeInHierarchy;

            // Another set of handles took the mouse: let go of this selection.
            if (LiveUI.Captured != null && LiveUI.Captured != (ILiveSurface)this && LiveUI.Captured.Layer == Layer)
                _selected = false;

            if (!_gizmo.Dragging) SetAxes(); // keep the axes still while dragging
            _gizmo.Size = gizmoSize;
            _gizmo.Position = t.position;
            if (GizmoShown) _gizmo.Layout();

            var m = LiveUI.Mouse;
            _hotPart = GizmoShown && _handleShown ? _gizmo.Pick(m) : RotateGizmo.None;
            _hotHandle = !flat && _handleShown && _hotPart == RotateGizmo.None && (m - _handle).magnitude <= handleRadius + 5f;
        }

        public bool HitTest(Vector2 p) => _hotPart != RotateGizmo.None || _hotHandle;

        public void OnCaptureLost() => _gizmo.EndDrag();

        public bool HandleEvent(Event e)
        {
            switch (e.type)
            {
                case EventType.MouseDown:
                    if (e.button != 0) return false;
                    if (_hotPart != RotateGizmo.None)
                    {
                        _dragStartRotation = Target.rotation;
                        _dragStartValue = _field != null ? (float)_field.GetValue(angleTarget) : 0f;
                        _gizmo.BeginDrag(_hotPart, e.mousePosition);
                        return true;
                    }
                    if (_hotHandle)
                    {
                        _selected = !_selected;
                        return true;
                    }
                    // Clicking empty space deselects, but lets the click through.
                    _selected = false;
                    return false;

                case EventType.MouseDrag:
                    if (!_gizmo.Dragging) return false;
                    _gizmo.DragTo(e.mousePosition);
                    Apply(e.control || e.command);
                    return true;

                case EventType.MouseUp:
                    if (!_gizmo.Dragging) return false;
                    _gizmo.EndDrag();
                    return true;

                case EventType.KeyDown:
                    if (e.keyCode == KeyCode.Escape)
                    {
                        if (_gizmo.Dragging)
                        {
                            if (_field != null) _field.SetValue(angleTarget, _dragStartValue);
                            else Target.rotation = _dragStartRotation;
                            _gizmo.EndDrag();
                            return true;
                        }
                        if (_selected) { _selected = false; return true; }
                        return false;
                    }
                    if (e.keyCode == KeyCode.R && (_selected || (flat && _hotPart != RotateGizmo.None)))
                    {
                        ResetRotation();
                        return true;
                    }
                    return false;
            }
            return false;
        }

        void Apply(bool snap)
        {
            bool snapAngle = snap && snapDegrees > 0f;
            if (_field != null)
            {
                float v = _dragStartValue + _gizmo.DragAngle;
                if (snapAngle) v = Mathf.Round(v / snapDegrees) * snapDegrees;
                _field.SetValue(angleTarget, Mathf.Repeat(v, 360f));
                return;
            }

            var q = _gizmo.DragRotation;
            if (snapAngle && _gizmo.DragPart != RotateGizmo.Free)
                q = Quaternion.AngleAxis(Mathf.Round(_gizmo.DragAngle / snapDegrees) * snapDegrees, _gizmo.DragAxis);
            Target.rotation = q * _dragStartRotation;
        }

        public void Draw()
        {
            if (!_handleShown) return;
            bool hot = LiveUI.IsHot(this);
            if (GizmoShown) _gizmo.Draw(hot ? _hotPart : RotateGizmo.None);
            if (flat) return;
            if (handleOffset != Vector2.zero && hot && _hotHandle && !_selected)
            {
                // On hover, show what the handle turns around.
                var d = (_pivot - _handle).normalized;
                float len = (_pivot - _handle).magnitude - handleRadius - 6f;
                for (float a = 0f; a < len - 4f; a += 12f)
                    Draw2D.Line(_handle + d * (handleRadius + 6f + a), _handle + d * (handleRadius + 6f + Mathf.Min(a + 6f, len)), 1.5f, new Color(1f, 1f, 1f, 0.45f));
                Draw2D.Disc(_pivot, 4f, new Color(1f, 1f, 1f, 0.7f));
            }
            DrawHandle(hot && _hotHandle, _selected);
        }

        /// <summary>A round "rotate" icon: an open circle with an arrowhead.</summary>
        void DrawHandle(bool hot, bool on)
        {
            var c = hot ? Theme.Highlight : on ? Theme.Accent : Color.white;
            float near = hot || on ? 1f : Mathf.InverseLerp(handleRadius * 10f, handleRadius * 2.5f, (_handle - LiveUI.Mouse).magnitude);
            float alpha = Mathf.Lerp(0.65f, 1f, near);
            float r = handleRadius;
            Draw2D.Disc(_handle, r + 4f, new Color(0f, 0f, 0f, 0.4f * alpha));
            const int n = 18;
            const float a0 = 50f * Mathf.Deg2Rad, a1 = 340f * Mathf.Deg2Rad;
            Vector2 prev = _handle + new Vector2(Mathf.Cos(a0), -Mathf.Sin(a0)) * r;
            for (int i = 1; i <= n; i++)
            {
                float a = Mathf.Lerp(a0, a1, i / (float)n);
                var p = _handle + new Vector2(Mathf.Cos(a), -Mathf.Sin(a)) * r;
                Draw2D.Line(prev, p, 3f, new Color(c.r, c.g, c.b, alpha));
                prev = p;
            }
            // Arrowhead at the end of the arc, pointing along it.
            var tip = prev;
            var along = new Vector2(-Mathf.Sin(a1), -Mathf.Cos(a1));
            var side = new Vector2(-along.y, along.x);
            Draw2D.Triangle(tip + along * 6f, tip - along * 3f + side * 6f, tip - along * 3f - side * 6f, new Color(c.r, c.g, c.b, alpha));
            Draw2D.Disc(_handle, 3f, new Color(c.r, c.g, c.b, alpha));
        }
    }
}

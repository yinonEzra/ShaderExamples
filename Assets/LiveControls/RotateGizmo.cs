using System.Collections.Generic;
using UnityEngine;

namespace LiveControls
{
    /// <summary>
    /// A rotate gizmo for the Game view, drawn and picked in screen space like Unity's own:
    /// a ring around each axis (front half only), an outer ring that turns around the view
    /// direction, and free trackball rotation inside the sphere.
    /// </summary>
    public class RotateGizmo
    {
        public const int None = -1;
        public const int View = 3;
        public const int Free = 4;
        // Parts 0..2: the rings around the X, Y and Z axes.

        /// <summary>Ring radius in GUI units.</summary>
        public float Size = 110f;
        public Vector3 Position;
        /// <summary>World directions of the X, Y and Z axes (red, green, blue), normalized.</summary>
        public readonly Vector3[] Axes = { Vector3.right, Vector3.up, Vector3.forward };
        /// <summary>Show only this ring (0..2), whole, with no view ring and no free rotation. None: everything.</summary>
        public int OnlyAxis = None;
        /// <summary>Opacity of the rings while the mouse is elsewhere.</summary>
        public float IdleAlpha = 1f;

        const int Segments = 72;
        readonly Vector2[][] _ring = { new Vector2[Segments + 1], new Vector2[Segments + 1], new Vector2[Segments + 1] };
        readonly bool[][] _front = { new bool[Segments + 1], new bool[Segments + 1], new bool[Segments + 1] };
        readonly List<Vector2> _sweep = new List<Vector2>();
        Vector2 _o;
        float _worldRadius;
        bool _shown;

        // Drag state.
        int _part = None;
        Vector2 _prevMouse;
        Vector3 _axis;
        Vector3 _prevHit;
        Vector3 _grabDir;
        bool _usePlane;
        Vector2 _tangent;
        float _pxPerRadian;
        float _angle;
        Quaternion _total = Quaternion.identity;

        public bool Dragging => _part != None;
        public int DragPart => _part;
        /// <summary>Degrees turned around <see cref="DragAxis"/> since the drag started (ring and view parts).</summary>
        public float DragAngle => _angle;
        public Vector3 DragAxis => _axis;
        /// <summary>World rotation since the drag started.</summary>
        public Quaternion DragRotation => _total;

        float ViewRingRadius => Size * 1.15f;

        public void Layout()
        {
            var cam = LiveUI.Camera;
            _shown = false;
            if (cam == null) return;
            _o = LiveUI.WorldToGui(Position, out bool inFront);
            if (!inFront) return;
            _shown = true;

            float depth = Vector3.Dot(Position - cam.transform.position, cam.transform.forward);
            float pxPerUnit = cam.orthographic
                ? Screen.height / (2f * cam.orthographicSize)
                : Screen.height / (2f * Mathf.Max(depth, 1e-4f) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
            _worldRadius = Size * LiveUI.Scale / pxPerUnit;

            Vector3 toCam = cam.orthographic ? -cam.transform.forward : (cam.transform.position - Position).normalized;
            for (int i = 0; i < 3; i++)
            {
                if (OnlyAxis != None && i != OnlyAxis) continue;
                Basis(Axes[i], out var u, out var v);
                // A ring seen (nearly) face-on is shown whole; the others only on the half facing the camera.
                bool whole = OnlyAxis != None || Mathf.Abs(Vector3.Dot(Axes[i], toCam)) > 0.8f;
                for (int s = 0; s <= Segments; s++)
                {
                    float a = s * Mathf.PI * 2f / Segments;
                    var dir = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                    _ring[i][s] = LiveUI.WorldToGui(Position + dir * _worldRadius, out _);
                    _front[i][s] = whole || Vector3.Dot(dir, toCam) >= -0.05f;
                }
            }
        }

        static void Basis(Vector3 axis, out Vector3 u, out Vector3 v)
        {
            u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.99f ? Vector3.up : Vector3.right).normalized;
            v = Vector3.Cross(axis, u);
        }

        public int Pick(Vector2 m)
        {
            if (!_shown) return None;
            int best = None;
            float bestDist = 8f;
            for (int i = 0; i < 3; i++)
            {
                if (OnlyAxis != None && i != OnlyAxis) continue;
                for (int s = 0; s < Segments; s++)
                {
                    if (!_front[i][s] || !_front[i][s + 1]) continue;
                    float d = DistanceToSegment(m, _ring[i][s], _ring[i][s + 1]);
                    if (d < bestDist) { bestDist = d; best = i; }
                }
            }
            if (best != None || OnlyAxis != None) return best;

            float r = (m - _o).magnitude;
            if (Mathf.Abs(r - ViewRingRadius) < 7f) return View;
            if (r < Size) return Free;
            return None;
        }

        public void BeginDrag(int part, Vector2 mouse)
        {
            _part = part;
            _prevMouse = mouse;
            _angle = 0f;
            _total = Quaternion.identity;
            if (part == Free) return;

            var cam = LiveUI.Camera;
            _axis = part == View
                ? (cam.orthographic ? cam.transform.forward : (Position - cam.transform.position).normalized)
                : Axes[part];
            var ray = LiveUI.GuiToRay(mouse);

            // A ring seen face-on: follow the mouse around it exactly. Seen edge-on: move along its tangent.
            _usePlane = Mathf.Abs(Vector3.Dot(ray.direction, _axis)) > 0.25f;
            if (_usePlane)
            {
                _prevHit = PlaneHit(ray, _axis);
                _grabDir = Vector3.ProjectOnPlane(_prevHit - Position, _axis).normalized;
                return;
            }

            // Nearest point of the ring to the mouse, and the screen direction it moves in when turning.
            Basis(_axis, out var u, out var v);
            float bestDist = float.MaxValue;
            _grabDir = u;
            for (int s = 0; s < Segments; s++)
            {
                float a = s * Mathf.PI * 2f / Segments;
                var dir = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                float d = (LiveUI.WorldToGui(Position + dir * _worldRadius, out _) - mouse).sqrMagnitude;
                if (d < bestDist) { bestDist = d; _grabDir = dir; }
            }
            var p = Position + _grabDir * _worldRadius;
            const float step = 0.05f;
            var moved = LiveUI.WorldToGui(Position + Quaternion.AngleAxis(step * Mathf.Rad2Deg, _axis) * _grabDir * _worldRadius, out _)
                        - LiveUI.WorldToGui(p, out _);
            _pxPerRadian = Mathf.Max(moved.magnitude / step, Size * 0.3f);
            _tangent = moved.sqrMagnitude > 1e-8f ? moved.normalized : Vector2.right;
        }

        public void DragTo(Vector2 mouse)
        {
            if (_part == None) return;
            if (_part == Free)
            {
                // Virtual trackball: the point of the sphere under the mouse follows it.
                _total = Quaternion.FromToRotation(OnSphere(_prevMouse), OnSphere(mouse)) * _total;
            }
            else
            {
                float delta;
                if (_usePlane)
                {
                    var hit = PlaneHit(LiveUI.GuiToRay(mouse), _axis);
                    delta = Vector3.SignedAngle(_prevHit - Position, hit - Position, _axis);
                    _prevHit = hit;
                }
                else
                {
                    delta = Vector2.Dot(mouse - _prevMouse, _tangent) / _pxPerRadian * Mathf.Rad2Deg;
                }
                _angle += delta;
                _total = Quaternion.AngleAxis(_angle, _axis);
            }
            _prevMouse = mouse;
        }

        public void EndDrag() => _part = None;

        Vector3 OnSphere(Vector2 m)
        {
            var cam = LiveUI.Camera.transform;
            var d = (m - _o) / Size;
            d.y = -d.y;
            float r2 = d.sqrMagnitude;
            // Sphere in the middle, a hyperbola outside it, so dragging past the edge keeps turning smoothly.
            float z = r2 <= 0.5f ? Mathf.Sqrt(1f - r2) : 0.5f / Mathf.Sqrt(r2);
            return (cam.right * d.x + cam.up * d.y - cam.forward * z).normalized;
        }

        Vector3 PlaneHit(Ray ray, Vector3 normal)
        {
            float dn = Vector3.Dot(ray.direction, normal);
            if (Mathf.Abs(dn) < 1e-4f) return Position + _grabDir;
            float s = Vector3.Dot(Position - ray.origin, normal) / dn;
            return ray.origin + ray.direction * s;
        }

        public void Draw(int hot)
        {
            if (!_shown) return;
            int active = _part != None ? _part : hot;
            float idle = active == None ? IdleAlpha : 1f;

            if (OnlyAxis == None)
            {
                Draw2D.Disc(_o, Size, new Color(1f, 1f, 1f, active == Free ? 0.12f : 0.04f));
                Draw2D.Ring(_o, Size, 1.5f, new Color(1f, 1f, 1f, 0.3f * idle));
                var vc = active == View ? Theme.Highlight : new Color(1f, 1f, 1f, 0.8f * idle);
                Draw2D.Ring(_o, ViewRingRadius, active == View ? 3.5f : 2.5f, vc);
            }

            // Swept angle, like Unity's pie.
            if (_part != None && _part != Free && Mathf.Abs(_angle) > 0.01f)
            {
                float sweep = Mathf.Clamp(_angle, -360f, 360f);
                int n = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(sweep) / 5f));
                float r = _part == View ? _worldRadius * 1.15f : _worldRadius;
                var c = Theme.Highlight;
                c.a = 0.22f;
                _sweep.Clear();
                for (int k = 0; k <= n; k++)
                {
                    var dir = Quaternion.AngleAxis(sweep * k / n, _axis) * _grabDir;
                    _sweep.Add(LiveUI.WorldToGui(Position + dir * r, out _));
                }
                for (int k = 0; k < n; k++) Draw2D.Triangle(_o, _sweep[k], _sweep[k + 1], c);
                Draw2D.Line(_o, _sweep[0], 1.5f, new Color(1f, 1f, 1f, 0.6f));
                Draw2D.Line(_o, _sweep[n], 1.5f, Theme.Highlight);
            }

            for (int i = 0; i < 3; i++)
            {
                if (OnlyAxis != None && i != OnlyAxis) continue;
                bool h = active == i;
                var c = h ? Theme.Highlight : Theme.AxisColor(i);
                c.a *= h ? 1f : idle;
                float w = h ? 4f : 2.75f;
                for (int s = 0; s < Segments; s++)
                {
                    if (!_front[i][s] || !_front[i][s + 1]) continue;
                    // Overlap the pieces a little so the joins don't show gaps.
                    var a = _ring[i][s];
                    var b = _ring[i][s + 1];
                    var d = (b - a).normalized * (w * 0.4f);
                    Draw2D.Line(a - d, b + d, w, c);
                }
            }

            if (_part != None && _part != Free)
            {
                string text = $"{_angle:0.#}\u00B0";
                Theme.Label(new Rect(_o.x + Size * 0.8f, _o.y - Size - 30f, 120f, 24f), text, 16, Theme.Text, TextAnchor.MiddleLeft, true);
            }
        }

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (a + ab * t - p).magnitude;
        }
    }
}

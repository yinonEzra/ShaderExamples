using UnityEngine;

namespace LiveControls
{
    /// <summary>
    /// A move gizmo for the Game view, drawn and picked in screen space like Unity's own:
    /// three axis arrows, three plane squares and a centre square for moving in the camera plane.
    /// </summary>
    public class TranslateGizmo
    {
        public const int None = -1;
        public const int Center = 6;
        // Parts 0..2: axis arrows. Parts 3..5: plane squares; 3 + k is the plane whose normal is axis k.

        /// <summary>Arrow length in GUI units.</summary>
        public float Size = 110f;
        public Vector3 Position;
        /// <summary>World directions of the X, Y and Z handles (red, green, blue), normalized.</summary>
        public readonly Vector3[] Axes = { Vector3.right, Vector3.up, Vector3.forward };
        /// <summary>An axis (0..2) that can't be moved along, or None. The centre square then moves in the plane of the other two.</summary>
        public int LockedAxis = None;

        Vector2 _o;
        readonly Vector2[] _tip = new Vector2[3];
        readonly float[] _alpha = new float[3];
        readonly Vector2[][] _plane = { new Vector2[4], new Vector2[4], new Vector2[4] };
        readonly bool[] _planeShown = new bool[3];
        float _worldLen;
        bool _shown;

        // Drag state.
        int _part = None;
        Vector3 _startPos;
        Vector3 _startHit;
        float _startT;
        Vector2 _startMouse;

        public bool Dragging => _part != None;
        public int DragPart => _part;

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
            _worldLen = Size * LiveUI.Scale / pxPerUnit;

            Vector3 view = cam.orthographic ? cam.transform.forward : (Position - cam.transform.position).normalized;
            for (int i = 0; i < 3; i++)
            {
                _tip[i] = LiveUI.WorldToGui(Position + Axes[i] * _worldLen, out _);
                // Fade out arrows that point at the camera; they can't be dragged sensibly.
                float len = (_tip[i] - _o).magnitude;
                _alpha[i] = i == LockedAxis ? 0f : Mathf.InverseLerp(Size * 0.1f, Size * 0.22f, len);
            }

            for (int k = 0; k < 3; k++)
            {
                int a = (k + 1) % 3, b = (k + 2) % 3;
                _planeShown[k] = Mathf.Abs(Vector3.Dot(Axes[k], view)) > 0.2f && (LockedAxis == None || LockedAxis == k);
                // Put each square in the quadrant that faces the camera, as Unity does.
                float sa = Vector3.Dot(Axes[a], view) > 0f ? -1f : 1f;
                float sb = Vector3.Dot(Axes[b], view) > 0f ? -1f : 1f;
                Vector3 da = Axes[a] * (_worldLen * sa), db = Axes[b] * (_worldLen * sb);
                const float f0 = 0.18f, f1 = 0.42f;
                _plane[k][0] = LiveUI.WorldToGui(Position + da * f0 + db * f0, out _);
                _plane[k][1] = LiveUI.WorldToGui(Position + da * f1 + db * f0, out _);
                _plane[k][2] = LiveUI.WorldToGui(Position + da * f1 + db * f1, out _);
                _plane[k][3] = LiveUI.WorldToGui(Position + da * f0 + db * f1, out _);
            }
        }

        public int Pick(Vector2 m)
        {
            if (!_shown) return None;
            if ((m - _o).magnitude <= 11f) return Center;

            int best = None;
            float bestDist = 9f;
            for (int i = 0; i < 3; i++)
            {
                if (_alpha[i] < 0.3f) continue;
                float d = DistanceToSegment(m, _o, _tip[i]);
                if (d < bestDist) { bestDist = d; best = i; }
            }
            if (best != None) return best;

            for (int k = 0; k < 3; k++)
                if (_planeShown[k] && InsideQuad(m, _plane[k])) return 3 + k;
            return None;
        }

        public bool Contains(Vector2 m) => Pick(m) != None;

        public void BeginDrag(int part, Vector2 mouse)
        {
            _part = part;
            _startPos = Position;
            _startMouse = mouse;
            var ray = LiveUI.GuiToRay(mouse);
            if (part < 3) _startT = AxisT(ray, part);
            else if (part < 6) _startHit = PlaneHit(ray, Axes[part - 3]);
            else _startHit = PlaneHit(ray, CenterPlaneNormal);
        }

        Vector3 CenterPlaneNormal => LockedAxis != None ? Axes[LockedAxis] : LiveUI.Camera.transform.forward;

        /// <summary>World offset from where the drag started.</summary>
        public Vector3 DragDelta(Vector2 mouse)
        {
            if (_part == None) return Vector3.zero;
            var ray = LiveUI.GuiToRay(mouse);
            if (_part < 3)
            {
                // An arrow seen almost end-on gives no stable ray hit; fall back to screen distance.
                if (Mathf.Abs(Vector3.Dot(ray.direction, Axes[_part])) > 0.97f)
                {
                    var dir = _tip[_part] - _o;
                    float len = Mathf.Max(dir.magnitude, Size * 0.3f);
                    float t = Vector2.Dot(mouse - _startMouse, dir.normalized) / len * _worldLen;
                    return Axes[_part] * t;
                }
                return Axes[_part] * (AxisT(ray, _part) - _startT);
            }
            Vector3 n = _part < 6 ? Axes[_part - 3] : CenterPlaneNormal;
            return PlaneHit(ray, n) - _startHit;
        }

        public void EndDrag() => _part = None;

        /// <summary>Which X/Y/Z handles a part moves along.</summary>
        public static bool Moves(int part, int axis) =>
            part == Center || part == axis || (part >= 3 && part < 6 && part - 3 != axis);

        float AxisT(Ray ray, int axis)
        {
            Vector3 a = Axes[axis];
            Vector3 w = _startPos - ray.origin;
            float b = Vector3.Dot(a, ray.direction);
            float d = Vector3.Dot(a, w);
            float e = Vector3.Dot(ray.direction, w);
            float denom = 1f - b * b;
            if (denom < 1e-5f) return 0f;
            return (b * e - d) / denom;
        }

        Vector3 PlaneHit(Ray ray, Vector3 normal)
        {
            float dn = Vector3.Dot(ray.direction, normal);
            if (Mathf.Abs(dn) < 1e-4f) return _startPos;
            float s = Vector3.Dot(_startPos - ray.origin, normal) / dn;
            return ray.origin + ray.direction * s;
        }

        public void Draw(int hot)
        {
            if (!_shown) return;
            int active = _part != None ? _part : hot;

            // Planes first, under the arrows.
            for (int k = 0; k < 3; k++)
            {
                if (!_planeShown[k]) continue;
                bool h = active == 3 + k;
                var c = h ? Theme.Highlight : Theme.AxisColor(k);
                var q = _plane[k];
                Draw2D.Quad(q[0], q[1], q[2], q[3], new Color(c.r, c.g, c.b, h ? 0.55f : 0.28f));
                for (int i = 0; i < 4; i++) Draw2D.Line(q[i], q[(i + 1) % 4], 1.5f, new Color(c.r, c.g, c.b, 0.9f));
            }

            // Draw the arrows furthest from the camera first.
            int[] order = { 0, 1, 2 };
            var cam = LiveUI.Camera;
            System.Array.Sort(order, (x, y) => Vector3.Dot(Axes[y], cam.transform.forward).CompareTo(Vector3.Dot(Axes[x], cam.transform.forward)));
            foreach (int i in order)
            {
                if (_alpha[i] <= 0f) continue;
                bool h = active == i || (active >= 3 && active < 6 && active - 3 != i && _part != None);
                var c = active == i ? Theme.Highlight : Theme.AxisColor(i);
                if (h && active != i) c = Color.Lerp(c, Color.white, 0.25f);
                c.a *= _alpha[i];
                var dir = _tip[i] - _o;
                float len = dir.magnitude;
                if (len < 0.01f) continue;
                dir /= len;
                var side = new Vector2(-dir.y, dir.x);
                float head = Mathf.Min(22f, len * 0.4f);
                var baseP = _tip[i] - dir * head;
                Draw2D.Line(_o, baseP, active == i ? 4f : 3f, c);
                Draw2D.Triangle(_tip[i] + dir * 2f, baseP + side * (head * 0.38f), baseP - side * (head * 0.38f), c);
            }

            bool hc = active == Center;
            var cc = hc ? Theme.Highlight : Color.white;
            var sq = new Rect(_o.x - 7f, _o.y - 7f, 14f, 14f);
            Draw2D.RoundRect(sq.Expand(1.5f), 3f, new Color(0, 0, 0, 0.45f));
            Draw2D.RoundRect(sq, 2.5f, new Color(cc.r, cc.g, cc.b, hc ? 0.95f : 0.8f));
        }

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (a + ab * t - p).magnitude;
        }

        static bool InsideQuad(Vector2 p, Vector2[] q)
        {
            bool? sign = null;
            for (int i = 0; i < 4; i++)
            {
                var a = q[i]; var b = q[(i + 1) % 4];
                float cross = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                bool s = cross >= 0f;
                if (sign == null) sign = s;
                else if (sign != s) return false;
            }
            return true;
        }
    }
}

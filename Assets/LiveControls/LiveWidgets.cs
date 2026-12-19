using UnityEngine;

namespace LiveControls
{
    /// <summary>
    /// Immediate-mode widgets for live surfaces. Call the same code from HandleEvent and Draw:
    /// each widget reacts to the current event, or draws itself on Repaint.
    /// </summary>
    public static class LiveWidgets
    {
        /// <summary>The widget being dragged, if any.</summary>
        public static int Active;
        /// <summary>Set when a widget consumed the current event.</summary>
        public static bool Used;
        /// <summary>Whether the surface running the widgets may show hover feedback.</summary>
        public static bool SurfaceHot;

        public static void Begin(ILiveSurface surface)
        {
            Used = false;
            SurfaceHot = LiveUI.IsHot(surface);
        }

        static bool Hover(Rect r) => SurfaceHot && r.Contains(LiveUI.Mouse);

        static bool IsRepaint => Event.current.type == EventType.Repaint;

        /// <summary>Clickable area. Returns true on click (mouse down inside).</summary>
        public static bool Button(Rect r, out bool hovered)
        {
            var e = Event.current;
            hovered = Hover(r);
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                Used = true;
                return true;
            }
            return false;
        }

        /// <summary>A labelled slider: name and value on one line, the track below.</summary>
        public static bool Slider(int id, Rect r, string label, ref float value, float min, float max, float resetValue, bool whole = false)
        {
            var e = Event.current;
            var track = new Rect(r.x, r.y + 24f, r.width, 14f);
            var hit = new Rect(r.x - 6f, r.y, r.width + 12f, r.height);
            bool changed = false;

            switch (e.type)
            {
                case EventType.MouseDown:
                    if (e.button == 0 && hit.Contains(e.mousePosition))
                    {
                        Used = true;
                        if (e.clickCount == 2) { value = resetValue; changed = true; break; }
                        Active = id;
                        changed = SetFromMouse(track, ref value, min, max, whole, e.mousePosition.x);
                    }
                    break;
                case EventType.MouseDrag:
                    if (Active == id)
                    {
                        Used = true;
                        changed = SetFromMouse(track, ref value, min, max, whole, e.mousePosition.x);
                    }
                    break;
                case EventType.MouseUp:
                    if (Active == id) { Active = 0; Used = true; }
                    break;
                case EventType.ScrollWheel:
                    if (hit.Contains(e.mousePosition))
                    {
                        Used = true;
                        float step = whole ? 1f : (max - min) / 100f;
                        value = Mathf.Clamp(value - Mathf.Sign(e.delta.y) * step, min, max);
                        if (whole) value = Mathf.Round(value);
                        changed = true;
                    }
                    break;
                case EventType.Repaint:
                    bool hot = Active == id || Hover(hit);
                    Theme.Label(new Rect(r.x, r.y, r.width, 20f), label, 17, hot ? Theme.Text : Theme.TextDim);
                    Theme.Label(new Rect(r.x, r.y, r.width, 20f), whole ? value.ToString("0") : value.ToString("0.00"), 17, Theme.Text, TextAnchor.MiddleRight, true);
                    float t = max > min ? Mathf.InverseLerp(min, max, value) : 0f;
                    var bar = new Rect(track.x, track.center.y - 3f, track.width, 6f);
                    Draw2D.RoundRect(bar, 3f, Theme.Track);
                    Draw2D.RoundRect(new Rect(bar.x, bar.y, Mathf.Max(6f, bar.width * t), bar.height), 3f, Theme.Accent);
                    var knob = new Vector2(bar.x + bar.width * t, bar.center.y);
                    if (hot) Draw2D.Disc(knob, 12f, new Color(Theme.Accent.r, Theme.Accent.g, Theme.Accent.b, 0.25f));
                    Draw2D.Disc(knob, 8f, Color.white);
                    break;
            }
            return changed;
        }

        static bool SetFromMouse(Rect track, ref float value, float min, float max, bool whole, float x)
        {
            float t = Mathf.Clamp01((x - track.x) / track.width);
            float v = Mathf.Lerp(min, max, t);
            if (whole) v = Mathf.Round(v);
            if (Mathf.Approximately(v, value)) return false;
            value = v;
            return true;
        }

        /// <summary>A labelled on/off switch.</summary>
        public static bool Toggle(Rect r, string label, ref bool value)
        {
            var e = Event.current;
            bool changed = false;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                value = !value;
                changed = true;
                Used = true;
            }
            else if (IsRepaint)
            {
                bool hot = Hover(r);
                Theme.Label(new Rect(r.x, r.y, r.width - 60f, r.height), label, 17, hot ? Theme.Text : Theme.TextDim);
                var pill = new Rect(r.xMax - 48f, r.center.y - 12f, 48f, 24f);
                Draw2D.RoundRect(pill, 12f, value ? Theme.Accent : Theme.Track);
                float kx = value ? pill.xMax - 12f : pill.x + 12f;
                Draw2D.Disc(new Vector2(kx, pill.center.y), hot ? 10f : 9f, Color.white);
            }
            return changed;
        }

        /// <summary>A labelled colour swatch. Returns true when clicked; open a picker on the swatch rect.</summary>
        public static bool ColorField(Rect r, string label, Color value, out Rect swatch)
        {
            swatch = new Rect(r.xMax - 64f, r.center.y - 13f, 64f, 26f);
            bool clicked = Button(r, out bool hot);
            if (IsRepaint)
            {
                Theme.Label(new Rect(r.x, r.y, r.width - 76f, r.height), label, 17, hot ? Theme.Text : Theme.TextDim);
                Theme.Label(new Rect(r.x, r.y, r.width - 76f, r.height), Hex(value), 15, Theme.TextDim, TextAnchor.MiddleRight);
                if (hot) Draw2D.RoundRect(swatch.Expand(3f), 7f, new Color(1f, 1f, 1f, 0.5f));
                Draw2D.Swatch(swatch, value, 5f);
            }
            return clicked;
        }

        public static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        public static Rect Expand(this Rect r, float by) =>
            new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);
    }
}

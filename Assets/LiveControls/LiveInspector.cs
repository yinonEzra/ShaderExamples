using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace LiveControls
{
    /// <summary>
    /// Shows a script's inspector fields (and optionally a material's properties) as a panel in the Game view,
    /// so they can be changed during the presentation without the Inspector.
    /// The panel sits in a corner of the page it belongs to and slides with it.
    /// Colour fields can also be pinned next to a scene object, such as the text that prints the colour.
    /// </summary>
    [AddComponentMenu("Live Controls/Live Inspector")]
    public class LiveInspector : MonoBehaviour, ILiveSurface, ILiveResettable
    {
        public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }

        [Serializable]
        public class Pin
        {
            [Tooltip("Colour field to pin, for example colors.")]
            public string field;
            [Tooltip("Element to pin when the field is an array.")]
            public int index;
            [Tooltip("Scene object the swatch sits next to, for example the text that prints this colour.")]
            public Transform anchor;
            [Tooltip("Put the swatch on the right of the anchor instead of the left.")]
            public bool right;
        }

        [Tooltip("Panel title. Empty: the target's name.")]
        public string title;

        [Tooltip("Script whose fields you change live. Float, int, bool and Color fields, and Color arrays, are shown.")]
        public MonoBehaviour target;

        [Tooltip("Fields to show, in this order. Empty: every supported field.")]
        public string[] fields = new string[0];

        [Header("Material")]
        [Tooltip("Also show this renderer's material properties: sliders, toggles and colours.")]
        public Renderer materialRenderer;

        [Tooltip("Other renderers that get the same material changes, for example several objects sharing one shader.")]
        public List<Renderer> alsoApplyTo = new List<Renderer>();

        [Tooltip("Shader properties to show, for example _Strength. Empty: every float, range and colour.")]
        public string[] materialProperties = new string[0];

        [Tooltip("Edit the material asset itself. Off: edit a copy, so play mode changes are not saved into the asset.")]
        public bool editSharedMaterial;

        [Header("Pinned to the scene")]
        [Tooltip("Colour fields shown as a swatch next to a scene object instead of in the panel.")]
        public List<Pin> pins = new List<Pin>();

        [Header("Placement")]
        public Corner corner = Corner.BottomRight;

        [Tooltip("Distance from the page's corner, in pixels at 1440p.")]
        public Vector2 margin = new Vector2(48f, 48f);

        public float width = 400f;
        public bool startCollapsed;

        abstract class Row
        {
            public string Label;
            public abstract float Height { get; }
            public abstract void OnGUI(int id, Rect r);
            /// <summary>Remembers the current value and returns what puts it back.</summary>
            public abstract Action Snapshot();
        }

        class FloatRow : Row
        {
            public Func<float> Get; public Action<float> Set;
            public float Min, Max, Reset; public bool Whole;
            public override float Height => 44f;
            public override void OnGUI(int id, Rect r)
            {
                float v = Get();
                if (LiveWidgets.Slider(id, r, Label, ref v, Min, Max, Reset, Whole)) Set(v);
            }
            public override Action Snapshot() { float v = Get(); return () => Set(v); }
        }

        class BoolRow : Row
        {
            public Func<bool> Get; public Action<bool> Set;
            public override float Height => 34f;
            public override void OnGUI(int id, Rect r)
            {
                bool v = Get();
                if (LiveWidgets.Toggle(r, Label, ref v)) Set(v);
            }
            public override Action Snapshot() { bool v = Get(); return () => Set(v); }
        }

        class ColorRow : Row
        {
            public Func<Color> Get; public Action<Color> Set;
            public override float Height => 34f;
            public override void OnGUI(int id, Rect r)
            {
                if (LiveWidgets.ColorField(r, Label, Get(), out var swatch))
                    LiveColorPicker.Open(swatch, Label, Get, Set, true, this);
                else if (Event.current.type == EventType.Repaint && LiveColorPicker.IsOpenFor(this))
                    Draw2D.RoundRectOutline(swatch.Expand(3f), 6f, 2f, Theme.Accent);
            }
            public override Action Snapshot() { Color v = Get(); return () => Set(v); }
        }

        class PinState
        {
            public Pin Pin;
            public ColorRow Row;
            public Rect Swatch, Hit;
            public bool Shown;
        }

        readonly List<Row> _rows = new List<Row>();
        readonly List<PinState> _pins = new List<PinState>();
        RectTransform _page;
        Rect _rect, _header;
        bool _collapsed;
        readonly List<Material> _materials = new List<Material>();
        readonly List<Action> _restore = new List<Action>();
        int _idBase;

        const float HeaderHeight = 46f;
        const float Gap = 8f;

        public int Layer => 1;

        public bool Visible => isActiveAndEnabled && (_rows.Count > 0 || _pins.Count > 0) && LiveUI.PageOnScreen(_page);

        void Start()
        {
            _idBase = (GetInstanceID() & 0xFFFF) * 1000;
            _collapsed = startCollapsed;
            _page = LiveUI.FindPage(target != null ? target.transform : transform);
            if (_page == null) _page = LiveUI.FindPage(transform);
            Build();
        }

        void OnEnable()
        {
            LiveUI.Register(this);
        }

        void OnDisable()
        {
            LiveUI.Unregister(this);
            foreach (var row in _rows)
                if (LiveColorPicker.IsOpenFor(row)) LiveColorPicker.Close();
            foreach (var p in _pins)
                if (LiveColorPicker.IsOpenFor(p.Row)) LiveColorPicker.Close();
        }

        void OnDestroy()
        {
            if (editSharedMaterial) return;
            foreach (var m in _materials)
                if (m != null) Destroy(m);
        }

        // ---------- Building rows ----------

        void Build()
        {
            _rows.Clear();
            _pins.Clear();

            if (target != null)
            {
                var pinned = new HashSet<string>();
                foreach (var pin in pins)
                {
                    if (pin == null || string.IsNullOrEmpty(pin.field)) continue;
                    var row = ColorRowFor(pin.field, pin.index);
                    if (row == null)
                    {
                        Debug.LogWarning($"Live Inspector on {name}: {target.GetType().Name} has no colour field '{pin.field}' (element {pin.index}).", this);
                        continue;
                    }
                    _pins.Add(new PinState { Pin = pin, Row = row });
                    pinned.Add(pin.field + "#" + pin.index);
                }

                var type = target.GetType();
                if (fields != null && fields.Length > 0)
                {
                    foreach (var f in fields)
                    {
                        var fi = FindField(type, f);
                        if (fi == null)
                        {
                            Debug.LogWarning($"Live Inspector on {name}: {type.Name} has no field '{f}'.", this);
                            continue;
                        }
                        AddFieldRows(fi, pinned);
                    }
                }
                else
                {
                    foreach (var fi in SerializedFields(type))
                        AddFieldRows(fi, pinned);
                }
            }

            if (materialRenderer != null)
            {
                _materials.Clear();
                AddMaterial(materialRenderer);
                foreach (var r in alsoApplyTo) AddMaterial(r);
                if (_materials.Count > 0) AddMaterialRows(_materials[0], _materials.ToArray());
            }

            _restore.Clear();
            foreach (var row in _rows) _restore.Add(row.Snapshot());
            foreach (var p in _pins) _restore.Add(p.Row.Snapshot());
        }

        /// <summary>Puts every value this panel shows back to what it was when play mode started.</summary>
        public void ResetToStart()
        {
            foreach (var row in _rows)
                if (LiveColorPicker.IsOpenFor(row)) LiveColorPicker.Close();
            foreach (var p in _pins)
                if (LiveColorPicker.IsOpenFor(p.Row)) LiveColorPicker.Close();
            foreach (var restore in _restore) restore();
        }

        void AddMaterial(Renderer r)
        {
            if (r == null) return;
            var m = editSharedMaterial ? r.sharedMaterial : r.material;
            if (m != null && !_materials.Contains(m)) _materials.Add(m);
        }

        static FieldInfo FindField(Type type, string fieldName)
        {
            for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                var fi = t.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (fi != null) return fi;
            }
            return null;
        }

        static IEnumerable<FieldInfo> SerializedFields(Type type)
        {
            var chain = new List<Type>();
            for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType) chain.Insert(0, t);
            foreach (var t in chain)
                foreach (var fi in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (fi.IsDefined(typeof(HideInInspector), true) || fi.IsDefined(typeof(NonSerializedAttribute), true)) continue;
                    if (!fi.IsPublic && !fi.IsDefined(typeof(SerializeField), true)) continue;
                    yield return fi;
                }
        }

        void AddFieldRows(FieldInfo fi, HashSet<string> pinned)
        {
            var t = target;
            string label = Theme.Nicify(fi.Name);
            var range = fi.GetCustomAttribute<RangeAttribute>(true);

            if (fi.FieldType == typeof(float))
            {
                float v = (float)fi.GetValue(t);
                GuessRange(v, range, out float min, out float max);
                _rows.Add(new FloatRow
                {
                    Label = label, Min = min, Max = max, Reset = v,
                    Get = () => (float)fi.GetValue(t),
                    Set = x => fi.SetValue(t, x),
                });
            }
            else if (fi.FieldType == typeof(int))
            {
                int v = (int)fi.GetValue(t);
                GuessRange(v, range, out float min, out float max);
                _rows.Add(new FloatRow
                {
                    Label = label, Min = Mathf.Round(min), Max = Mathf.Round(max), Reset = v, Whole = true,
                    Get = () => (int)fi.GetValue(t),
                    Set = x => fi.SetValue(t, Mathf.RoundToInt(x)),
                });
            }
            else if (fi.FieldType == typeof(bool))
            {
                _rows.Add(new BoolRow
                {
                    Label = label,
                    Get = () => (bool)fi.GetValue(t),
                    Set = x => fi.SetValue(t, x),
                });
            }
            else if (fi.FieldType == typeof(Color))
            {
                if (pinned.Contains(fi.Name + "#0")) return;
                _rows.Add(ColorRowFor(fi.Name, 0));
            }
            else if (fi.FieldType == typeof(Color[]))
            {
                var arr = (Color[])fi.GetValue(t);
                if (arr == null) return;
                for (int i = 0; i < arr.Length; i++)
                {
                    if (pinned.Contains(fi.Name + "#" + i)) continue;
                    _rows.Add(ColorRowFor(fi.Name, i));
                }
            }
        }

        ColorRow ColorRowFor(string fieldName, int index)
        {
            var t = target;
            var fi = FindField(t.GetType(), fieldName);
            if (fi == null) return null;
            if (fi.FieldType == typeof(Color))
            {
                return new ColorRow
                {
                    Label = Theme.Nicify(fi.Name),
                    Get = () => (Color)fi.GetValue(t),
                    Set = c => fi.SetValue(t, c),
                };
            }
            if (fi.FieldType == typeof(Color[]))
            {
                var arr = (Color[])fi.GetValue(t);
                if (arr == null || index < 0 || index >= arr.Length) return null;
                return new ColorRow
                {
                    Label = Theme.Nicify(fi.Name) + " " + (index + 1),
                    Get = () => ((Color[])fi.GetValue(t))[index],
                    Set = c => ((Color[])fi.GetValue(t))[index] = c,
                };
            }
            return null;
        }

        static void GuessRange(float v, RangeAttribute range, out float min, out float max)
        {
            if (range != null) { min = range.min; max = range.max; return; }
            if (v >= 0f && v <= 1f) { min = 0f; max = 1f; return; }
            float m = Mathf.Max(1f, Mathf.Abs(v) * 2f);
            min = v < 0f ? -m : 0f;
            max = m;
        }

        /// <summary>Rows read from the first material and write to all of them.</summary>
        void AddMaterialRows(Material m, Material[] all)
        {
            var shader = m.shader;
            int count = shader.GetPropertyCount();
            var wanted = materialProperties != null && materialProperties.Length > 0 ? new List<string>(materialProperties) : null;
            var indices = new List<int>();

            if (wanted != null)
            {
                foreach (var w in wanted)
                {
                    int i = shader.FindPropertyIndex(w);
                    if (i < 0) Debug.LogWarning($"Live Inspector on {name}: shader {shader.name} has no property '{w}'.", this);
                    else indices.Add(i);
                }
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    var pn = shader.GetPropertyName(i);
                    if (pn.StartsWith("unity_") || pn == "_QueueControl" || pn == "_QueueOffset") continue;
                    var flags = shader.GetPropertyFlags(i);
                    if ((flags & (ShaderPropertyFlags.HideInInspector | ShaderPropertyFlags.PerRendererData | ShaderPropertyFlags.NonModifiableTextureData)) != 0) continue;
                    indices.Add(i);
                }
            }

            foreach (int i in indices)
            {
                string pn = shader.GetPropertyName(i);
                int id = Shader.PropertyToID(pn);
                string desc = shader.GetPropertyDescription(i);
                string label = string.IsNullOrEmpty(desc) || desc == pn ? Theme.Nicify(pn) : (desc.Contains(" ") ? desc : Theme.Nicify(desc));
                var type = shader.GetPropertyType(i);
                string keyword = ToggleKeyword(shader, i, pn, out bool isToggle);

                switch (type)
                {
                    case ShaderPropertyType.Color:
                        _rows.Add(new ColorRow { Label = label, Get = () => m.GetColor(id), Set = c => { foreach (var x in all) x.SetColor(id, c); } });
                        break;

                    case ShaderPropertyType.Range:
                    case ShaderPropertyType.Float:
                    case ShaderPropertyType.Int:
                        if (isToggle)
                        {
                            _rows.Add(new BoolRow
                            {
                                Label = label,
                                Get = () => m.GetFloat(id) > 0.5f,
                                Set = b =>
                                {
                                    foreach (var x in all)
                                    {
                                        x.SetFloat(id, b ? 1f : 0f);
                                        if (keyword != null) { if (b) x.EnableKeyword(keyword); else x.DisableKeyword(keyword); }
                                    }
                                },
                            });
                            break;
                        }
                        float v = m.GetFloat(id);
                        float min, max;
                        if (type == ShaderPropertyType.Range)
                        {
                            var lim = shader.GetPropertyRangeLimits(i);
                            min = lim.x; max = lim.y;
                        }
                        else GuessRange(v, null, out min, out max);
                        bool whole = type == ShaderPropertyType.Int;
                        _rows.Add(new FloatRow
                        {
                            Label = label, Min = min, Max = max, Reset = v, Whole = whole,
                            Get = () => m.GetFloat(id),
                            Set = v2 => { foreach (var x in all) x.SetFloat(id, v2); },
                        });
                        break;
                }
            }
        }

        static string ToggleKeyword(Shader shader, int i, string propertyName, out bool isToggle)
        {
            isToggle = false;
            foreach (var a in shader.GetPropertyAttributes(i))
            {
                if (a == "ToggleUI" || a == "MaterialToggleUI") { isToggle = true; return null; }
                if (a.StartsWith("Toggle") || a.StartsWith("MaterialToggle"))
                {
                    isToggle = true;
                    int open = a.IndexOf('('), close = a.IndexOf(')');
                    if (open > 0 && close > open + 1) return a.Substring(open + 1, close - open - 1).Trim();
                    return propertyName.ToUpperInvariant() + "_ON";
                }
            }
            return null;
        }

        // ---------- Layout, events, drawing ----------

        float PanelHeight()
        {
            float h = HeaderHeight;
            if (_collapsed) return h;
            foreach (var row in _rows) h += row.Height + Gap;
            return h + Theme.Pad - Gap + 4f;
        }

        public void Layout()
        {
            var screen = LiveUI.ScreenSize;
            var offset = LiveUI.PageOffset(_page);
            float h = PanelHeight();
            float x = corner == Corner.TopLeft || corner == Corner.BottomLeft ? margin.x : screen.x - width - margin.x;
            float y = corner == Corner.TopLeft || corner == Corner.TopRight ? margin.y : screen.y - h - margin.y;
            _rect = _rows.Count > 0 ? new Rect(x + offset.x, y, width, h) : Rect.zero;
            _header = new Rect(_rect.x, _rect.y, _rect.width, HeaderHeight);

            foreach (var p in _pins)
            {
                p.Shown = p.Pin.anchor != null && p.Pin.anchor.gameObject.activeInHierarchy;
                if (!p.Shown) continue;
                var ar = AnchorRect(p.Pin.anchor, out bool inFront);
                p.Shown = inFront;
                const float s = 30f;
                float sx = p.Pin.right ? ar.xMax + 14f : ar.xMin - 14f - s;
                p.Swatch = new Rect(sx, ar.center.y - s * 0.5f, s, s);
                p.Hit = Rect.MinMaxRect(Mathf.Min(ar.xMin, p.Swatch.xMin) - 4f, Mathf.Min(ar.yMin, p.Swatch.yMin) - 4f,
                                        Mathf.Max(ar.xMax, p.Swatch.xMax) + 4f, Mathf.Max(ar.yMax, p.Swatch.yMax) + 4f);
            }
        }

        /// <summary>The text's visible bounds when the anchor is a TextMeshPro text, else its rect.</summary>
        static Rect AnchorRect(Transform anchor, out bool inFront)
        {
            var tmp = anchor.GetComponent<TMP_Text>();
            if (tmp != null && !string.IsNullOrEmpty(tmp.text))
            {
                var b = tmp.textBounds;
                if (b.size.sqrMagnitude > 0f)
                {
                    var min = new Vector2(float.MaxValue, float.MaxValue); var max = -min;
                    inFront = true;
                    for (int i = 0; i < 4; i++)
                    {
                        var local = new Vector3(i % 2 == 0 ? b.min.x : b.max.x, i < 2 ? b.min.y : b.max.y, 0f);
                        var g = LiveUI.WorldToGui(anchor.TransformPoint(local), out bool f);
                        inFront &= f;
                        min = Vector2.Min(min, g); max = Vector2.Max(max, g);
                    }
                    return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                }
            }
            return LiveUI.GuiRect(anchor, out inFront);
        }

        public bool HitTest(Vector2 p)
        {
            if (_rows.Count > 0 && _rect.Contains(p)) return true;
            foreach (var pin in _pins)
                if (pin.Shown && pin.Hit.Contains(p)) return true;
            return false;
        }

        public void OnCaptureLost() => LiveWidgets.Active = 0;

        public bool HandleEvent(Event e)
        {
            if (e.type == EventType.KeyDown) return false;
            LiveWidgets.Begin(this);
            DoGUI();
            if (LiveWidgets.Used) return true;
            // Clicks and scrolls on the panel's background stop here, so nothing under the panel reacts.
            return (e.type == EventType.MouseDown || e.type == EventType.ScrollWheel) && HitTest(e.mousePosition);
        }

        public void Draw()
        {
            LiveWidgets.Begin(this);
            DoGUI();
        }

        void DoGUI()
        {
            var e = Event.current;
            bool repaint = e.type == EventType.Repaint;

            if (_rows.Count > 0)
            {
                if (repaint)
                {
                    Draw2D.RoundRect(new Rect(_rect.x + 2f, _rect.y + 6f, _rect.width, _rect.height), Theme.Radius + 2f, new Color(0, 0, 0, 0.3f));
                    Draw2D.RoundRect(_rect.Expand(1f), Theme.Radius + 1f, Theme.PanelBorder);
                    Draw2D.RoundRect(_rect, Theme.Radius, Theme.PanelBg);
                }

                if (LiveWidgets.Button(_header, out bool headerHot)) _collapsed = !_collapsed;
                if (repaint)
                {
                    string t = string.IsNullOrEmpty(title) ? (target != null ? target.name : materialRenderer != null ? materialRenderer.name : name) : title;
                    Theme.Label(new Rect(_rect.x + Theme.Pad, _rect.y, _rect.width - Theme.Pad * 2f - 24f, HeaderHeight), t, 19, Theme.Text, TextAnchor.MiddleLeft, true);
                    var c = new Vector2(_rect.xMax - Theme.Pad - 8f, _rect.y + HeaderHeight * 0.5f);
                    var col = headerHot ? Theme.Text : Theme.TextDim;
                    if (_collapsed) Draw2D.Triangle(c + new Vector2(-4f, -6f), c + new Vector2(4f, 0f), c + new Vector2(-4f, 6f), col);
                    else Draw2D.Triangle(c + new Vector2(-6f, -3f), c + new Vector2(6f, -3f), c + new Vector2(0f, 5f), col);
                    if (!_collapsed)
                        Draw2D.Line(new Vector2(_rect.x + Theme.Pad, _rect.y + HeaderHeight - 1f), new Vector2(_rect.xMax - Theme.Pad, _rect.y + HeaderHeight - 1f), 1f, Theme.PanelBorder);
                }

                if (!_collapsed)
                {
                    float y = _rect.y + HeaderHeight + 6f;
                    for (int i = 0; i < _rows.Count; i++)
                    {
                        var row = _rows[i];
                        row.OnGUI(_idBase + i + 1, new Rect(_rect.x + Theme.Pad, y, _rect.width - Theme.Pad * 2f, row.Height));
                        y += row.Height + Gap;
                    }
                }
            }

            foreach (var p in _pins)
            {
                if (!p.Shown) continue;
                if (LiveWidgets.Button(p.Hit, out bool hot))
                    LiveColorPicker.Open(p.Swatch, p.Row.Label, p.Row.Get, p.Row.Set, true, p.Row);
                if (!repaint) continue;
                bool open = LiveColorPicker.IsOpenFor(p.Row);
                Draw2D.RoundRect(p.Swatch.Expand(open ? 4f : 3f), 8f, open ? Theme.Accent : new Color(1f, 1f, 1f, hot ? 0.9f : 0.55f));
                Draw2D.Swatch(p.Swatch, p.Row.Get(), 5f);
            }
        }
    }
}

using TMPro;
using UnityEngine;

/// <summary>
/// Draws a polar grid out of LineRenderers on the local XY plane: one or more
/// concentric circles plus straight spokes radiating from the object origin.
/// (0,0) always sits at the object origin.
/// </summary>
[ExecuteAlways]
public class RadialGridDrawer : MonoBehaviour
{
    [Header("Circles")]
    [Tooltip("Radius of the outermost circle.")]
    [Min(0.0001f)]
    [SerializeField] private float radius = 5f;
    [Tooltip("How many concentric circles to draw (evenly spaced out to the radius).")]
    [Min(1)]
    [SerializeField] private int ringCount = 1;
    [Tooltip("Line segments per circle. Higher = smoother.")]
    [Range(8, 256)]
    [SerializeField] private int circleSegments = 64;
    [SerializeField] private float circleThickness = 0.02f;
    [SerializeField] private Color circleColor = Color.white;

    [Header("Spokes")]
    [Tooltip("How many rays shoot outward from the circle's edge.")]
    [Range(0, 72)]
    [SerializeField] private int spokeCount = 12;
    [Tooltip("How far each ray extends past the circle's edge. X = min, Y = max; each ray picks a random length in this range.")]
    [SerializeField] private Vector2 rayLengthRange = new Vector2(1f, 1f);
    [Tooltip("Seed for the random ray lengths, so results stay stable in the editor.")]
    [SerializeField] private int rayLengthSeed = 0;
    [Tooltip("Degrees to offset the first ray from the X axis.")]
    [Range(0f, 360f)]
    [SerializeField] private float spokeAngleOffset = 0f;
    [SerializeField] private float spokeThickness = 0.01f;
    [SerializeField] private Color spokeColor = new Color(1f, 1f, 1f, 0.5f);

    [Header("Occluder")]
    [Tooltip("Draw a line that blocks rays. Any ray that hits it stops at the hit point.")]
    [SerializeField] private bool useOccluder = true;
    [Tooltip("Local-space center of the occluder line.")]
    [SerializeField] private Vector2 occluderPosition = new Vector2(-4f, -4f);
    [Tooltip("Rotation of the occluder line in degrees.")]
    [SerializeField] private float occluderRotation = 45f;
    [Min(0f)]
    [SerializeField] private float occluderLength = 6f;
    [SerializeField] private float occluderThickness = 0.03f;
    [SerializeField] private Color occluderColor = new Color(1f, 0.4f, 0.2f, 1f);
    [Tooltip("Optional: two transforms that mark the occluder's ends. When both are set they drive its position, rotation and length, so the line can be dragged.")]
    [SerializeField] private Transform occluderStart;
    [SerializeField] private Transform occluderEnd;

    [Header("Hit Labels (dot product)")]
    [Tooltip("Show the dot of the occluder normal and the ray direction at each hit point.")]
    [SerializeField] private bool showDotLabels = true;
    [Tooltip("TextMeshPro font asset for the dot-product labels.")]
    [SerializeField] private TMP_FontAsset labelFont;
    [SerializeField] private float labelFontSize = 4f;
    [SerializeField] private Color labelColor = Color.yellow;
    [Tooltip("How far the label sits from the hit point, measured along the occluder's normal. Negative flips it to the other side of the line.")]
    [SerializeField] private float labelDistance = 0.5f;
    [Tooltip("Decimal places shown in the dot-product value.")]
    [Range(0, 4)]
    [SerializeField] private int labelDecimals = 2;

    [Header("Render")]
    [Tooltip("Sorting order for all generated LineRenderers.")]
    [SerializeField] private int sortingOrder = 0;

    private const string ContainerName = "__RadialLines";

    private Material _lineMaterial;
    private bool _dirty;
    private int _builtSignature;

    private void OnEnable() => _dirty = true;

    private void OnValidate() => _dirty = true;

    private void Update()
    {
        ReadOccluderEnds();

        // Rebuild outside OnValidate so we never destroy/create objects mid-callback,
        // which Unity disallows in the editor. Also rebuild when a value changed at
        // runtime (a dragged occluder end, the light moved, a slider).
        int signature = Signature();
        if (_dirty || signature != _builtSignature)
        {
            _dirty = false;
            _builtSignature = signature;
            Rebuild();
        }
    }

    /// <summary>Takes the occluder's position, rotation and length from its end transforms.</summary>
    private void ReadOccluderEnds()
    {
        if (occluderStart == null || occluderEnd == null) return;
        Vector2 a = transform.InverseTransformPoint(occluderStart.position);
        Vector2 b = transform.InverseTransformPoint(occluderEnd.position);
        occluderPosition = (a + b) * 0.5f;
        occluderLength = Vector2.Distance(a, b);
        occluderRotation = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
    }

    private int Signature()
    {
        var h = new System.HashCode();
        h.Add(radius); h.Add(ringCount); h.Add(circleSegments); h.Add(circleThickness); h.Add(circleColor);
        h.Add(spokeCount); h.Add(rayLengthRange); h.Add(rayLengthSeed); h.Add(spokeAngleOffset); h.Add(spokeThickness); h.Add(spokeColor);
        h.Add(useOccluder); h.Add(occluderPosition); h.Add(occluderRotation); h.Add(occluderLength); h.Add(occluderThickness); h.Add(occluderColor);
        h.Add(showDotLabels); h.Add(labelFont); h.Add(labelFontSize); h.Add(labelColor); h.Add(labelDistance); h.Add(labelDecimals);
        h.Add(sortingOrder);
        return h.ToHashCode();
    }

    [ContextMenu("Rebuild Radial Grid")]
    private void Rebuild()
    {
        Transform container = PrepareContainer();
        EnsureMaterials();

        // Occluder line endpoints (local space) and its surface normal, if enabled.
        Vector2 oA = Vector2.zero, oB = Vector2.zero, oNormal = Vector2.zero;
        if (useOccluder)
        {
            float oRad = occluderRotation * Mathf.Deg2Rad;
            var oDir = new Vector2(Mathf.Cos(oRad), Mathf.Sin(oRad));
            oA = occluderPosition - oDir * (occluderLength * 0.5f);
            oB = occluderPosition + oDir * (occluderLength * 0.5f);
            oNormal = new Vector2(-oDir.y, oDir.x); // perpendicular to the line
            CreateSpoke(container, "Occluder", oA, oB, occluderThickness, occluderColor);
        }

        // Rays start at the circle's edge and shoot outward, evenly around 360 degrees.
        // Seeded RNG keeps the random lengths stable across rebuilds.
        var rng = new System.Random(rayLengthSeed);
        for (int s = 0; s < spokeCount; s++)
        {
            float angle = (spokeAngleOffset + s * 360f / spokeCount) * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            float length = Mathf.Lerp(rayLengthRange.x, rayLengthRange.y, (float)rng.NextDouble());

            Vector2 start = (Vector2)dir * radius;
            Vector2 end = (Vector2)dir * (radius + length);

            // If the ray crosses the occluder, stop it at the hit point and label
            // the dot of the occluder normal with the ray direction there.
            if (useOccluder && TrySegmentIntersection(start, end, oA, oB, out Vector2 hit))
            {
                end = hit;
                if (showDotLabels)
                {
                    float dot = Vector2.Dot(oNormal, dir);
                    Vector2 labelPos = hit + oNormal * labelDistance;
                    CreateLabel(container, $"Dot{s}", labelPos, dot.ToString("F" + labelDecimals));
                }
            }

            CreateSpoke(container, $"Ray{s}", start, end, spokeThickness, spokeColor);
        }

        // Concentric circles, evenly spaced from the innermost out to the radius.
        for (int r = 1; r <= ringCount; r++)
        {
            float ringRadius = radius * r / ringCount;
            CreateCircle(container, $"Ring{r}", ringRadius);
        }
    }

    private void CreateSpoke(Transform parent, string name, Vector3 a, Vector3 b, float width, Color color)
    {
        LineRenderer lr = NewLine(parent, name, width, color);
        lr.loop = false;
        lr.positionCount = 2;
        lr.SetPosition(0, a);
        lr.SetPosition(1, b);
    }

    /// <summary>
    /// 2D segment-vs-segment intersection. Returns the hit point closest to p1 if the
    /// segments p1->p2 and q1->q2 cross.
    /// </summary>
    private static bool TrySegmentIntersection(Vector2 p1, Vector2 p2, Vector2 q1, Vector2 q2, out Vector2 hit)
    {
        hit = Vector2.zero;
        Vector2 r = p2 - p1;
        Vector2 s = q2 - q1;
        float denom = r.x * s.y - r.y * s.x;
        if (Mathf.Abs(denom) < 1e-6f) return false; // parallel or degenerate

        Vector2 qp = q1 - p1;
        float t = (qp.x * s.y - qp.y * s.x) / denom; // along p1->p2
        float u = (qp.x * r.y - qp.y * r.x) / denom; // along q1->q2
        if (t < 0f || t > 1f || u < 0f || u > 1f) return false;

        hit = p1 + t * r;
        return true;
    }

    private void CreateLabel(Transform parent, string name, Vector3 position, string text)
    {
        var go = new GameObject(name);
        go.hideFlags = HideFlags.DontSave;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;

        var tmp = go.AddComponent<TextMeshPro>();
        if (labelFont != null) tmp.font = labelFont;
        tmp.fontSize = labelFontSize;
        tmp.color = labelColor;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.text = text;

        // Keep the label compact so the rect doesn't clip or wrap the value.
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.rectTransform.sizeDelta = Vector2.zero;
        tmp.sortingOrder = sortingOrder + 2;
    }

    private void CreateCircle(Transform parent, string name, float r)
    {
        LineRenderer lr = NewLine(parent, name, circleThickness, circleColor);
        lr.loop = true;
        lr.positionCount = circleSegments;
        for (int i = 0; i < circleSegments; i++)
        {
            float angle = i * 2f * Mathf.PI / circleSegments;
            lr.SetPosition(i, new Vector3(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r, 0f));
        }
    }

    private LineRenderer NewLine(Transform parent, string name, float width, Color color)
    {
        var go = new GameObject(name);
        go.hideFlags = HideFlags.DontSave;
        go.transform.SetParent(parent, false);

        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.alignment = LineAlignment.View;
        lr.numCornerVertices = 0;
        lr.numCapVertices = 0;
        lr.widthMultiplier = width;
        lr.startColor = color;
        lr.endColor = color;
        lr.sortingOrder = sortingOrder;
        lr.sharedMaterial = _lineMaterial;
        lr.textureMode = LineTextureMode.Stretch;
        return lr;
    }

    private Transform PrepareContainer()
    {
        Transform existing = transform.Find(ContainerName);
        if (existing != null)
        {
            DestroyImmediateSafe(existing.gameObject);
        }

        var go = new GameObject(ContainerName);
        go.hideFlags = HideFlags.DontSave;
        go.transform.SetParent(transform, false);
        return go.transform;
    }

    private void EnsureMaterials()
    {
        if (_lineMaterial == null)
        {
            _lineMaterial = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.DontSave };
        }
    }

    private static void DestroyImmediateSafe(Object obj)
    {
        if (obj == null) return;
        if (Application.isPlaying)
        {
            Destroy(obj);
        }
        else
        {
            DestroyImmediate(obj);
        }
    }
}

using UnityEngine;

/// <summary>
/// Draws a Cartesian grid out of LineRenderers on the local XY plane.
/// The X and Y axes (through the object origin) are thick; every other grid
/// line is thin. (0,0) always sits at the object origin.
/// </summary>
[ExecuteAlways]
public class GridDrawer : MonoBehaviour
{
    [Header("Layout")]
    [Tooltip("World-space distance between adjacent grid lines.")]
    [Min(0.0001f)]
    [SerializeField] private float spacing = 1f;
    [Tooltip("How many lines to draw on each side of the Y axis (horizontal extent).")]
    [Min(0)]
    [SerializeField] private int linesPerSideX = 16;
    [Tooltip("How many lines to draw on each side of the X axis (vertical extent). Make this smaller than X for a landscape rectangle.")]
    [Min(0)]
    [SerializeField] private int linesPerSideY = 10;

    [Header("Axes (X / Y)")]
    [SerializeField] private float axisThickness = 0.05f;
    [SerializeField] private Color axisColor = Color.white;

    [Header("Grid Lines")]
    [SerializeField] private float lineThickness = 0.01f;
    [SerializeField] private Color lineColor = new Color(1f, 1f, 1f, 0.35f);

    [Header("Render")]
    [Tooltip("Sorting order for all generated LineRenderers.")]
    [SerializeField] private int sortingOrder = 0;

    private const string ContainerName = "__GridLines";

    private Material _lineMaterial;
    private bool _dirty;

    private void OnEnable() => _dirty = true;

    private void OnValidate() => _dirty = true;

    private void Update()
    {
        // Rebuild outside OnValidate so we never destroy/create objects mid-callback,
        // which Unity disallows in the editor.
        if (_dirty)
        {
            _dirty = false;
            Rebuild();
        }
    }

    [ContextMenu("Rebuild Grid")]
    private void Rebuild()
    {
        Transform container = PrepareContainer();
        EnsureMaterials();

        float extentX = spacing * linesPerSideX;
        float extentY = spacing * linesPerSideY;

        // Vertical grid lines (constant x), skipping the Y axis itself.
        for (int n = -linesPerSideX; n <= linesPerSideX; n++)
        {
            if (n == 0) continue;
            float x = n * spacing;
            CreateLine(container, $"V{n}", new Vector3(x, -extentY, 0f), new Vector3(x, extentY, 0f), false);
        }

        // Horizontal grid lines (constant y), skipping the X axis itself.
        for (int n = -linesPerSideY; n <= linesPerSideY; n++)
        {
            if (n == 0) continue;
            float y = n * spacing;
            CreateLine(container, $"H{n}", new Vector3(-extentX, y, 0f), new Vector3(extentX, y, 0f), false);
        }

        // Axes last so they render on top of the thin grid lines.
        CreateLine(container, "AxisX", new Vector3(-extentX, 0f, 0f), new Vector3(extentX, 0f, 0f), true);
        CreateLine(container, "AxisY", new Vector3(0f, -extentY, 0f), new Vector3(0f, extentY, 0f), true);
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

    private void CreateLine(Transform parent, string name, Vector3 a, Vector3 b, bool isAxis)
    {
        var go = new GameObject(name);
        go.hideFlags = HideFlags.DontSave;
        go.transform.SetParent(parent, false);

        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.alignment = LineAlignment.View;
        lr.numCornerVertices = 0;
        lr.numCapVertices = 0;
        lr.positionCount = 2;
        lr.SetPosition(0, a);
        lr.SetPosition(1, b);

        float width = isAxis ? axisThickness : lineThickness;
        lr.widthMultiplier = width;

        Color color = isAxis ? axisColor : lineColor;
        lr.startColor = color;
        lr.endColor = color;

        lr.sortingOrder = isAxis ? sortingOrder + 1 : sortingOrder;

        lr.sharedMaterial = _lineMaterial;
        lr.textureMode = LineTextureMode.Stretch;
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

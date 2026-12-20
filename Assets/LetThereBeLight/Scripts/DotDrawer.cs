using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class DotDrawer : MonoBehaviour, LiveControls.ILiveSteppable
{
    [SerializeField] Renderer renderer;
    [SerializeField] private Transform currentPolygonMarker;
    [SerializeField] int polygonIndex = 0;
    [SerializeField] private Vector3[] polygonsPositions;
    [SerializeField] private Vector3[] polygonsNormals;

    [Header("Visualization")] 
    [SerializeField] private LineRenderer viewLine;
    [SerializeField] private LineRenderer polygonNormalLine;
    [SerializeField] private LineRenderer halfLine;
    [SerializeField] private LineRenderer lightLine;
    [SerializeField] private Transform viewPos;
    [SerializeField] private Transform lightPos;
    [SerializeField] private float normalLineLength = 0.5f;
    [SerializeField] private Vector2 labelOffset = new Vector2(0f, 20f);
    [SerializeField] private float labelMinDistance = 30f;
    [SerializeField] private float labelSeparationMultiplier = 1f;
    [SerializeField] private Material lightDemonstration;
    [SerializeField] private Material specularDemonstration;

    [Header("Live")]
    [Tooltip("Redraw every frame, so the light, the view and the marker can be dragged during the talk. Dragging the marker snaps it to the nearest polygon.")]
    [SerializeField] private bool updateEveryFrame = true;

    private Vector3 _lastMarkerPosition = new Vector3(float.NaN, 0f, 0f);
    private int _current = -1;

    public int StepCount => polygonsPositions != null && polygonsNormals != null ? Mathf.Min(polygonsPositions.Length, polygonsNormals.Length) : 0;
    public int StepIndex => _current;

    /// <summary>Moves the marker to the polygon <paramref name="delta"/> places along, wrapping around at the ends.</summary>
    public void Step(int delta)
    {
        int n = StepCount;
        if (n == 0 || renderer == null || currentPolygonMarker == null) return;
        int from = _current >= 0 ? _current : NearestPolygon(currentPolygonMarker.position);
        ShowPolygon(((from + delta) % n + n) % n);
    }

    public void NextPolygon() => Step(1);
    public void PreviousPolygon() => Step(-1);

    [Header("UI Text")] 
    [SerializeField] private TMP_Text lightDir;
    [SerializeField] private TMP_Text viewDir;
    [SerializeField] private TMP_Text normalDir;
    [SerializeField] private TMP_Text halfDir;
    [SerializeField] private TMP_Text nDotL;
    [SerializeField] private TMP_Text nDotH;
    
    private void Awake()
    {
        if (!Application.isPlaying) return;
        // Work on copies so play mode doesn't write N·L and N·H into the material assets.
        lightDemonstration = InstanceFor(lightDemonstration);
        specularDemonstration = InstanceFor(specularDemonstration);
    }

    private Material InstanceFor(Material shared)
    {
        if (shared == null) return null;
        var copy = new Material(shared);
        foreach (var r in GetComponentsInChildren<Renderer>(true))
            if (r.sharedMaterial == shared) r.sharedMaterial = copy;
        return copy;
    }

    private void LateUpdate()
    {
        if (!updateEveryFrame || !Application.isPlaying || currentPolygonMarker == null) return;
        if (currentPolygonMarker.position != _lastMarkerPosition)
        {
            SnapMarkerToNearestPolygon();
            _lastMarkerPosition = currentPolygonMarker.position;
        }
        UpdateVisualization();
    }

    /// <summary>Moves the marker onto the polygon closest to where it was dragged.</summary>
    private void SnapMarkerToNearestPolygon()
    {
        if (renderer == null || StepCount == 0) return;
        PlaceMarker(NearestPolygon(currentPolygonMarker.position));
    }

    private int NearestPolygon(Vector3 worldPosition)
    {
        int best = 0;
        float bestDist = float.MaxValue;
        for (int i = 0; i < StepCount; i++)
        {
            float d = (renderer.transform.TransformPoint(polygonsPositions[i]) - worldPosition).sqrMagnitude;
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    private void PlaceMarker(int index)
    {
        _current = index;
        polygonIndex = index;
        currentPolygonMarker.position = renderer.transform.TransformPoint(polygonsPositions[index]);
        currentPolygonMarker.rotation = Quaternion.LookRotation(renderer.transform.TransformDirection(polygonsNormals[index]));
        _lastMarkerPosition = currentPolygonMarker.position;
    }

    private void ShowPolygon(int index)
    {
        PlaceMarker(index);
        UpdateVisualization();
    }

    [Button ("Get Polygons")]
    private void GetAllPolygons()
    {
        var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
        var vertices = mesh.vertices;
        var normals = mesh.normals;
        var triangles = mesh.triangles;

        int triangleCount = triangles.Length / 3;
        int polygonCount = triangleCount / 2;
        polygonsPositions = new Vector3[polygonCount];
        polygonsNormals = new Vector3[polygonCount];

        for (int i = 0; i < polygonCount; i++)
        {
            int i0 = triangles[i * 6];
            int i1 = triangles[i * 6 + 1];
            int i2 = triangles[i * 6 + 2];
            int i3 = triangles[i * 6 + 3];
            int i4 = triangles[i * 6 + 4];
            int i5 = triangles[i * 6 + 5];

            polygonsPositions[i] = (vertices[i0] + vertices[i1] + vertices[i2] +
                                    vertices[i3] + vertices[i4] + vertices[i5]) / 6f;
            polygonsNormals[i] = ((normals[i0] + normals[i1] + normals[i2] +
                                   normals[i3] + normals[i4] + normals[i5]) / 6f).normalized;
        }

        // Sort by local X position (ascending)
        System.Array.Sort(polygonsPositions, polygonsNormals,
            Comparer<Vector3>.Create((a, b) => a.x.CompareTo(b.x)));
    }
    
    
    [Button ("Next Polygon")]
    private void SetMarkerPosition() => Step(1);
    
    private void UpdateVisualization()
    {
        if (currentPolygonMarker == null) return;

        Vector3 polygonPos = currentPolygonMarker.position;
        Vector3 polygonNormalDir = currentPolygonMarker.forward;

        // Light -> Polygon
        if (lightLine != null && lightPos != null)
        {
            SetLine(lightLine, lightPos.position, polygonPos);
        }

        // View -> Polygon
        if (viewLine != null && viewPos != null)
        {
            SetLine(viewLine, viewPos.position, polygonPos);
        }

        // Polygon -> Normal direction
        if (polygonNormalLine != null)
        {
            SetLine(polygonNormalLine, polygonPos, polygonPos + polygonNormalDir * normalLineLength);
        }

        // Half vector: normalize(viewDir + lightDir)
        if (halfLine != null && viewPos != null && lightPos != null)
        {
            Vector3 viewDir = (viewPos.position - polygonPos).normalized;
            Vector3 lightDir = (lightPos.position - polygonPos).normalized;
            Vector3 halfDir = (viewDir + lightDir).normalized;

            SetLine(halfLine, polygonPos, polygonPos + halfDir * normalLineLength);
        }

        CalculateLight();
        CalculateSpecular();
        UpdateUI();
    }

    // Draws a line between two world-space points using the line's local space.
    private void SetLine(LineRenderer line, Vector3 worldStart, Vector3 worldEnd)
    {
        line.useWorldSpace = false;
        line.positionCount = 2;
        line.SetPosition(0, line.transform.InverseTransformPoint(worldStart));
        line.SetPosition(1, line.transform.InverseTransformPoint(worldEnd));
    }

    private void CalculateLight()
    {
        Vector3 lightDir = (lightPos.position - currentPolygonMarker.position).normalized;
        Vector3 viewDir = (viewPos.position - currentPolygonMarker.position).normalized;
        Vector3 normalDir = currentPolygonMarker.forward;
        float distanceToLight = Vector3.Distance(lightPos.position, currentPolygonMarker.position);
        distanceToLight = distanceToLight * distanceToLight; // Square the distance for attenuation
        
        float NdotL = Vector3.Dot(normalDir, lightDir);
        NdotL = Mathf.Clamp01(NdotL);
        
        lightDemonstration.SetColor("_BaseColor", Vector4 .one * NdotL);
    }
    private void CalculateSpecular()
    {
        Vector3 lightDir = (lightPos.position - currentPolygonMarker.position).normalized;
        Vector3 viewDir = (viewPos.position - currentPolygonMarker.position).normalized;
        Vector3 normalDir = currentPolygonMarker.forward;

        Vector3 halfDir = (viewDir + lightDir).normalized;
        float NdotH = Mathf.Clamp01(Vector3.Dot(normalDir, halfDir));
        specularDemonstration.SetColor("_BaseColor", Vector4.one * NdotH);
    }

    private void UpdateUI()
    {
        Vector3 polygonPos = currentPolygonMarker.position;
        Vector3 lightDirV = (lightPos.position - polygonPos).normalized;
        Vector3 viewDirV = (viewPos.position - polygonPos).normalized;
        Vector3 normalDirV = currentPolygonMarker.forward;
        Vector3 halfDirV = (viewDirV + lightDirV).normalized;

        // Show the vectors in this diagram's own axes, so a tilted canvas doesn't add a stray z.
        lightDir.text = $"L Dir: {Local(lightDirV):F1}";
        viewDir.text = $"V Dir: {Local(viewDirV):F1}";
        normalDir.text = $"N Dir:\n{Local(normalDirV):F1}";
        halfDir.text = $"H Dir:\n{Local(halfDirV):F1}";

        float NdotL = Mathf.Clamp01(Vector3.Dot(normalDirV, lightDirV));
        float NdotH = Mathf.Clamp01(Vector3.Dot(normalDirV, halfDirV));

        nDotL.text = $"N·L: {NdotL:F1}";
        nDotH.text = $"N·H: {NdotH:F1}";

        // Offsets are in pixels at 1440p; scale them to the current screen.
        float px = Screen.height / 1440f;
        var cam = Camera.main;
        Vector2 polygonScreen = cam.WorldToScreenPoint(polygonPos);

        // Position normalDir label above the tip of the normal line
        Vector2 normalLabel = Vector2.zero;
        if (normalDir != null)
        {
            Vector2 normalTipScreen = cam.WorldToScreenPoint(polygonPos + normalDirV * normalLineLength);
            Vector2 normalScreenDir = (normalTipScreen - polygonScreen).normalized;
            normalLabel = normalTipScreen + normalScreenDir * (labelOffset.magnitude * px);
            PlaceLabel(normalDir, normalLabel);
        }

        // Position halfDir label above the tip of the half vector line
        if (halfDir != null)
        {
            Vector2 halfTipScreen = cam.WorldToScreenPoint(polygonPos + halfDirV * normalLineLength);
            Vector2 halfLineDir = (halfTipScreen - polygonScreen).normalized;
            Vector2 halfLabel = halfTipScreen + halfLineDir * (labelOffset.magnitude * px);

            // If the two labels are too close, push the half label along its own line
            float minDist = labelMinDistance * px;
            float dist = Vector2.Distance(normalLabel, halfLabel);
            if (normalDir != null && dist < minDist)
                halfLabel += halfLineDir * ((minDist - dist) * labelSeparationMultiplier);

            PlaceLabel(halfDir, halfLabel);
        }
    }

    private Vector3 Local(Vector3 worldDir) => transform.InverseTransformDirection(worldDir).normalized;

    // Puts a label at a screen point. Works for overlay canvases and for camera or world canvases.
    private static void PlaceLabel(TMP_Text label, Vector2 screenPoint)
    {
        var rect = label.rectTransform;
        var canvas = label.canvas;
        if (canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay)
        {
            rect.position = screenPoint;
            return;
        }
        var parent = rect.parent as RectTransform;
        var cam = canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
        if (parent != null && RectTransformUtility.ScreenPointToWorldPointInRectangle(parent, screenPoint, cam, out var world))
        {
            // Keep the label's own depth in front of the page.
            float z = rect.localPosition.z;
            rect.position = world;
            var local = rect.localPosition;
            local.z = z;
            rect.localPosition = local;
        }
    }
}

using System.Collections.Generic;
using LiveControls;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Live Controls > Set Up Presentation Scene: adds in-game controls to the presentation's pages.
/// Run it with the Presentation scene open. It can be run again: pages that already have controls are left alone.
/// </summary>
public static class LiveControlsSetup
{
    const string HeightMapShader = "SimpleVertexHeightMap";

    [MenuItem("Tools/Live Controls/Set Up Presentation Scene")]
    public static void SetUp()
    {
        var log = new List<string>();

        // Page 3: drag the plane's vertices.
        foreach (var vpt in Object.FindObjectsByType<VertexPositionsToText>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = vpt.gameObject;
            if (go.GetComponent<LiveTransformHandles>() == null)
            {
                var handles = Undo.AddComponent<LiveTransformHandles>(go);
                var so = new SerializedObject(vpt);
                var vertices = so.FindProperty("vertexTransforms");
                for (int i = 0; i < vertices.arraySize; i++)
                {
                    var t = vertices.GetArrayElementAtIndex(i).objectReferenceValue as Transform;
                    if (t != null) handles.targets.Add(t);
                }
                handles.axisSpace = LiveTransformHandles.AxisSpace.Parent;
                handles.swapYZ = true; // the labels print (x, z, y)
                handles.snapStep = 0.1f;
                log.Add($"{Path(go)}: vertex handles ({handles.targets.Count} vertices)");
            }
            if (go.GetComponent<LiveInspector>() == null)
            {
                var panel = Undo.AddComponent<LiveInspector>(go);
                panel.title = "Vertex labels";
                panel.target = vpt;
                panel.fields = new[] { "worldPos" };
                log.Add($"{Path(go)}: panel for worldPos");
            }
        }

        // Page 2: a colour swatch next to each printed colour.
        foreach (var ttc in Object.FindObjectsByType<TextToColor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = ttc.gameObject;
            if (go.GetComponent<LiveInspector>() != null) continue;
            var panel = Undo.AddComponent<LiveInspector>(go);
            panel.title = "Colors";
            panel.target = ttc;
            panel.fields = new[] { "colors" };
            var so = new SerializedObject(ttc);
            var texts = so.FindProperty("text");
            var page = LiveUI.FindPage(go.transform);
            for (int i = 0; i < texts.arraySize; i++)
            {
                var text = texts.GetArrayElementAtIndex(i).objectReferenceValue as Component;
                if (text == null) continue;
                bool right = page != null && page.InverseTransformPoint(text.transform.position).x > 0f;
                panel.pins.Add(new LiveInspector.Pin { field = "colors", index = i, anchor = text.transform, right = right });
            }
            log.Add($"{Path(go)}: {panel.pins.Count} colour swatches next to the colour texts");
        }

        // Page 6: height/depth switch, the two colours, texture power and the smoothstep edges.
        foreach (var vpc in Object.FindObjectsByType<VertexPositionToColor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = vpc.gameObject;
            if (go.GetComponent<LiveInspector>() != null) continue;
            var panel = Undo.AddComponent<LiveInspector>(go);
            panel.title = "Vertex position to color";
            panel.target = vpc;
            panel.fields = new[] { "heightOrDepth", "colorA", "colorB", "_texturePower", "_smoothstepEdge1", "_smoothstepEdge2" };
            log.Add($"{Path(go)}: panel for heightOrDepth, colorA, colorB, texture power, smoothstep edges");
        }

        // Page 5: the height map shader's sliders.
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var m = r.sharedMaterial;
            if (m == null || m.shader == null || !m.shader.name.Contains(HeightMapShader)) continue;
            if (r.GetComponent<LiveInspector>() != null) continue;
            var panel = Undo.AddComponent<LiveInspector>(r.gameObject);
            panel.title = "Vertex height map";
            panel.materialRenderer = r;
            panel.materialProperties = new[] { "_Strength", "_Speed", "_moveTexture", "_ShowHeightValue", "_HeightOrTexture" };
            log.Add($"{Path(r.gameObject)}: panel for the height map material");
        }

        // Dot product page: drag the light (the rays' centre) and the two ends of the surface they hit.
        foreach (var radial in Object.FindObjectsByType<RadialGridDrawer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = radial.gameObject;
            var so = new SerializedObject(radial);
            var start = so.FindProperty("occluderStart").objectReferenceValue as Transform;
            var end = so.FindProperty("occluderEnd").objectReferenceValue as Transform;
            if (go.GetComponent<LiveTransformHandles>() == null)
            {
                var handles = Undo.AddComponent<LiveTransformHandles>(go);
                handles.targets.Add(go.transform);
                if (start != null) handles.targets.Add(start);
                if (end != null) handles.targets.Add(end);
                handles.flat = true;
                handles.snapStep = 10f;
                log.Add($"{Path(go)}: drag handles for the light and the surface ends");
            }
            if (go.GetComponent<LiveRotateHandles>() == null)
            {
                var turn = Undo.AddComponent<LiveRotateHandles>(go);
                turn.flat = true;
                turn.angleTarget = radial;
                turn.angleField = "spokeAngleOffset";
                turn.gizmoSize = 130f;
                turn.snapDegrees = 5f;
                log.Add($"{Path(go)}: ring to turn the sun");
            }
            if (go.GetComponent<LiveInspector>() == null)
            {
                var panel = Undo.AddComponent<LiveInspector>(go);
                panel.title = "Rays";
                panel.target = radial;
                panel.fields = new[] { "spokeCount", "spokeAngleOffset", "showDotLabels" };
                log.Add($"{Path(go)}: panel for the rays");
            }
        }

        // Vertices page: turn the whole shape around its pivot.
        foreach (var shape in Object.FindObjectsByType<VertexPositionsToText>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var mesh = new SerializedObject(shape).FindProperty("rend").objectReferenceValue as MeshFilter;
            var go = mesh != null ? mesh.gameObject : shape.gameObject;
            if (go.GetComponent<LiveRotateHandles>() != null) continue;
            var turn = Undo.AddComponent<LiveRotateHandles>(go);
            turn.target = go.transform;
            turn.gizmoSize = 150f;
            // A vertex sits on the pivot, so the handle goes beside the shape.
            turn.handleOffset = new Vector2(520f, 0f);
            log.Add($"{Path(go)}: rotate handle for the whole shape");
        }

        // Blinn-Phong page: drag the light, the eye and the point on the surface; move the real lights.
        foreach (var dots in Object.FindObjectsByType<DotDrawer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = dots.gameObject;
            if (go.GetComponent<LiveTransformHandles>() != null) continue;
            var so = new SerializedObject(dots);
            var handles = Undo.AddComponent<LiveTransformHandles>(go);
            foreach (var name in new[] { "lightPos", "viewPos", "currentPolygonMarker" })
                if (so.FindProperty(name).objectReferenceValue is Transform t) handles.targets.Add(t);
            handles.flat = true;
            log.Add($"{Path(go)}: drag handles for the light, the eye and the surface point");
        }
        foreach (var dots in Object.FindObjectsByType<DotDrawer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = dots.gameObject;
            if (go.GetComponent<LiveStepper>() != null) continue;
            var stepper = Undo.AddComponent<LiveStepper>(go);
            stepper.target = dots;
            stepper.label = "Polygon";
            if (new SerializedObject(dots).FindProperty("renderer").objectReferenceValue is Renderer surface)
                stepper.pinTo = surface.transform;
            log.Add($"{Path(go)}: previous / next polygon buttons");
        }
        foreach (var lights in Object.FindObjectsByType<LightHandler>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = lights.gameObject;
            if (go.GetComponent<LiveTransformHandles>() != null) continue;
            var handles = Undo.AddComponent<LiveTransformHandles>(go);
            foreach (var l in go.GetComponentsInChildren<Light>(true)) handles.targets.Add(l.transform);
            log.Add($"{Path(go)}: drag handles for the point lights");
        }
        foreach (var spin in Object.FindObjectsByType<EndlessRotate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var r = spin.GetComponent<Renderer>();
            if (r == null || r.sharedMaterial == null || !r.sharedMaterial.shader.name.Contains("BlinnPhong")) continue;
            if (spin.GetComponent<LiveInspector>() != null) continue;
            var panel = Undo.AddComponent<LiveInspector>(spin.gameObject);
            panel.title = "Blinn-Phong";
            panel.target = spin;
            panel.fields = new[] { "degreesPerSecond" };
            panel.materialRenderer = r;
            panel.materialProperties = new[] { "_LitColor", "_MidColor", "_ShadeColor", "_SpecularColor", "_SpecularHardness", "_SpecularAmount" };
            log.Add($"{Path(spin.gameObject)}: panel for the Blinn-Phong material and spin speed");
        }
        foreach (var spin in Object.FindObjectsByType<EndlessRotate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var r = spin.GetComponent<Renderer>();
            if (r == null || r.sharedMaterial == null || !r.sharedMaterial.shader.name.Contains("BlinnPhong")) continue;
            var page = LiveUI.FindPage(spin.transform);
            if (page == null || page.GetComponent<LiveCameraProjectionToggle>() != null) continue;
            Undo.AddComponent<LiveCameraProjectionToggle>(page.gameObject);
            log.Add($"{Path(page.gameObject)}: Perspective / Ortho camera switch");
        }

        // Lighting page: drag the light; change the fake-light shader on every object it lights.
        foreach (var ls in Object.FindObjectsByType<LightSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = ls.gameObject;
            var lit = new List<Renderer>();
            var objects = new SerializedObject(ls).FindProperty("effectedObject");
            for (int i = 0; i < objects.arraySize; i++)
                if (objects.GetArrayElementAtIndex(i).objectReferenceValue is Renderer r) lit.Add(r);

            if (go.GetComponent<LiveTransformHandles>() == null)
            {
                var handles = Undo.AddComponent<LiveTransformHandles>(go);
                handles.targets.Add(go.transform);
                handles.axisSpace = LiveTransformHandles.AxisSpace.Parent;
                log.Add($"{Path(go)}: drag handle for the light");
            }
            if (go.GetComponent<LiveInspector>() == null && lit.Count > 0)
            {
                var panel = Undo.AddComponent<LiveInspector>(go);
                panel.title = "Fake light";
                panel.target = ls;
                panel.fields = new[] { "lightIntensity" };
                panel.materialRenderer = lit[0];
                panel.alsoApplyTo.AddRange(lit.GetRange(1, lit.Count - 1));
                panel.materialProperties = new[] { "_Color", "_AmbientLight", "_Step" };
                log.Add($"{Path(go)}: panel for light intensity, colour, ambient light and step");
            }
        }

        // Every page with live controls gets a button that puts them all back.
        var pages = new HashSet<RectTransform>();
        foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (mb is ILiveResettable && LiveUI.FindPage(mb.transform) is RectTransform page) pages.Add(page);
        foreach (var page in pages)
        {
            if (page.GetComponent<LivePageReset>() != null) continue;
            Undo.AddComponent<LivePageReset>(page.gameObject);
            log.Add($"{Path(page.gameObject)}: Reset page button");
        }

        if (log.Count == 0)
        {
            Debug.Log("Live Controls: nothing to add. The open scene already has its live controls, or it isn't the presentation scene.");
            return;
        }
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("Live Controls added. Save the scene to keep them.\n" + string.Join("\n", log));
    }

    static string Path(GameObject go)
    {
        var p = go.name;
        for (var t = go.transform.parent; t != null; t = t.parent) p = t.name + "/" + p;
        return p;
    }
}

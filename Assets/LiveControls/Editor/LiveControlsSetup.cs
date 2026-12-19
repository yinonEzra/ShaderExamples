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

        // Page 6: height/depth switch, the two colours and texture power.
        foreach (var vpc in Object.FindObjectsByType<VertexPositionToColor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = vpc.gameObject;
            if (go.GetComponent<LiveInspector>() != null) continue;
            var panel = Undo.AddComponent<LiveInspector>(go);
            panel.title = "Vertex position to color";
            panel.target = vpc;
            panel.fields = new[] { "heightOrDepth", "colorA", "colorB", "_texturePower" };
            log.Add($"{Path(go)}: panel for heightOrDepth, colorA, colorB, texture power");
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

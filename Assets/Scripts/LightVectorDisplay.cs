using TMPro;
using UnityEngine;

/// <summary>
/// Shows the light vector each object's shader gets: a line from the object toward the light,
/// and a label with the numbers (the value LightSource writes into _LightDir).
/// </summary>
public class LightVectorDisplay : MonoBehaviour
{
    [SerializeField] Transform lightSource;
    [SerializeField] Renderer[] objects;
    [Tooltip("One label per object, showing the vector its shader receives.")]
    [SerializeField] TMP_Text[] labels;
    [Tooltip("Optional: one line per object, drawn from its surface toward the light.")]
    [SerializeField] LineRenderer[] lines;
    [SerializeField] string vectorProperty = "_LightDir";
    [Tooltip("Gap between the end of a line and the light, in world units.")]
    [SerializeField] float lineGap = 0.6f;

    int _id;

    void Awake() => _id = Shader.PropertyToID(vectorProperty);

    void LateUpdate()
    {
        if (lightSource == null) return;
        for (int i = 0; i < objects.Length; i++)
        {
            var r = objects[i];
            if (r == null) continue;

            if (labels != null && i < labels.Length && labels[i] != null)
            {
                // sharedMaterial is the per-object copy once LightSource has touched .material.
                var m = r.sharedMaterial;
                if (m != null && m.HasProperty(_id))
                {
                    Vector3 v = m.GetVector(_id);
                    labels[i].text = v.ToString("N1");
                }
            }

            if (lines != null && i < lines.Length && lines[i] != null)
            {
                var center = r.bounds.center;
                var toLight = lightSource.position - center;
                float dist = toLight.magnitude;
                if (dist < 1e-4f) continue;
                var dir = toLight / dist;
                float radius = r.bounds.extents.x;
                lines[i].positionCount = 2;
                lines[i].SetPosition(0, center + dir * radius);
                lines[i].SetPosition(1, center + dir * Mathf.Max(radius, dist - lineGap));
            }
        }
    }
}

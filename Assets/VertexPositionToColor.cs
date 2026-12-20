using UnityEngine;

public class VertexPositionToColor : MonoBehaviour
{
    [SerializeField] Renderer[] rend;
    [SerializeField] bool heightOrDepth;
    [SerializeField] private Color colorA;
    [SerializeField] private Color colorB;
    [Range(0,1)]
    [SerializeField] private float _texturePower;
    [Tooltip("Smoothstep's first edge: below it the surface is all Color A.")]
    [Range(0,1)]
    [SerializeField] private float _smoothstepEdge1 = 0f;
    [Tooltip("Smoothstep's second edge: above it the surface is all Color B. Set it below Edge 1 to swap the colours.")]
    [Range(0,1)]
    [SerializeField] private float _smoothstepEdge2 = 1f;
    void Update()
    {
        int heightOrDepthInt = heightOrDepth ? 1 : 0;
        // Equal edges would divide by zero inside smoothstep; a tiny gap gives a hard step instead.
        float edge2 = Mathf.Abs(_smoothstepEdge2 - _smoothstepEdge1) < 0.0001f ? _smoothstepEdge1 + 0.0001f : _smoothstepEdge2;
        for(int i =0; i < rend.Length; i++) rend[i].sharedMaterial.SetFloat("_HeightOrDepth", heightOrDepthInt);
        for(int i =0; i < rend.Length; i++) rend[i].sharedMaterial.SetColor("_ColorA", colorA);
        for(int i =0; i < rend.Length; i++) rend[i].sharedMaterial.SetColor("_ColorB", colorB);
        for(int i =0; i < rend.Length; i++) rend[i].sharedMaterial.SetFloat("_TexturePower", _texturePower);
        for(int i =0; i < rend.Length; i++) rend[i].sharedMaterial.SetFloat("_SmoothstepEdge1", _smoothstepEdge1);
        for(int i =0; i < rend.Length; i++) rend[i].sharedMaterial.SetFloat("_SmoothstepEdge2", edge2);
    }
}

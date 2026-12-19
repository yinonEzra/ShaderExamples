using System;
using UnityEngine;

public class LightHandler : MonoBehaviour
{
    [SerializeField] private float lightIntensity = 1f;
    [SerializeField] private Color lightColor = Color.white;
    
    private static readonly int LightPower = Shader.PropertyToID("_LightPower");
    private static readonly int LightColor = Shader.PropertyToID("_LightColor");
    private static readonly int LightPos = Shader.PropertyToID("_LightPos");

    private void Update()
    {
        UpdateShaderProperties();
    }

    [Button("Set Light Intensity")]
    private void UpdateShaderProperties()
    {
        Shader.SetGlobalFloat(LightPower, lightIntensity);
        Shader.SetGlobalVector(LightColor, lightColor.linear);
        Shader.SetGlobalVector(LightPos, transform.position);
    }
}

#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// Custom inspector for Shader "Custom/BlinnPhongDirectional".
// Shows the custom directional / point-light fields only while their toggle is enabled.
public class BlinnPhongDirectionalGUI : ShaderGUI
{
    public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
    {
        DrawIfFound(materialEditor, properties, "_MainTex");

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Toon Colors", EditorStyles.boldLabel);
        DrawIfFound(materialEditor, properties, "_ShadeColor");
        DrawIfFound(materialEditor, properties, "_MidColor");
        DrawIfFound(materialEditor, properties, "_LitColor");
        DrawIfFound(materialEditor, properties, "_SpecularColor");

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Diffuse Bands", EditorStyles.boldLabel);
        DrawIfFound(materialEditor, properties, "_StepA");
        DrawIfFound(materialEditor, properties, "_StepB");
        DrawIfFound(materialEditor, properties, "_StepBHigh");
        DrawIfFound(materialEditor, properties, "_StepC");

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Specular", EditorStyles.boldLabel);
        DrawIfFound(materialEditor, properties, "_SpecularHardness");
        DrawIfFound(materialEditor, properties, "_SpecularAmount");
        DrawIfFound(materialEditor, properties, "_SpecularStepA");
        DrawIfFound(materialEditor, properties, "_SpecularStepB");

        EditorGUILayout.Space();
        DrawIfFound(materialEditor, properties, "_Cutoff");

        // Directional environment colors (only present on the *EnvColor variant).
        MaterialProperty envUp = FindProperty("_EnvUpColor", properties, false);
        if (envUp != null)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Environment Colors", EditorStyles.boldLabel);
            DrawIfFound(materialEditor, properties, "_EnvUpColor");
            DrawIfFound(materialEditor, properties, "_EnvBottomColor");
            DrawIfFound(materialEditor, properties, "_EnvRightColor");
            DrawIfFound(materialEditor, properties, "_EnvLeftColor");
            DrawIfFound(materialEditor, properties, "_EnvColorStrength");
            DrawIfFound(materialEditor, properties, "_EnvColorBoost");
            DrawIfFound(materialEditor, properties, "_EnvColorSaturation");
        }

        // Noise lerp (only present on the *Noise variant of the shader).
        MaterialProperty useNoise = FindProperty("_NoiseEnable", properties, false);
        if (useNoise != null)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Noise", EditorStyles.boldLabel);
            materialEditor.ShaderProperty(useNoise, useNoise.displayName);
            if (useNoise.floatValue > 0.5f)
            {
                EditorGUI.indentLevel++;
                DrawIfFound(materialEditor, properties, "_NoiseIntensity");
                DrawIfFound(materialEditor, properties, "_NoiseScale");
                DrawIfFound(materialEditor, properties, "_NoiseSpeed");
                DrawIfFound(materialEditor, properties, "_NoiseRemapMin");
                DrawIfFound(materialEditor, properties, "_NoiseRemapMax");
                EditorGUI.indentLevel--;
            }
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Custom Lights", EditorStyles.boldLabel);

        // Directional: toggle, then the value only when enabled.
        MaterialProperty useDir = FindProperty("_UseCustomDirectional", properties);
        materialEditor.ShaderProperty(useDir, useDir.displayName);
        if (useDir.floatValue > 0.5f)
        {
            EditorGUI.indentLevel++;
            DrawIfFound(materialEditor, properties, "_CustomDirLight");
            EditorGUI.indentLevel--;
        }

        // Point lights: toggle, then the values only when enabled.
        MaterialProperty usePts = FindProperty("_UseCustomPointLights", properties);
        materialEditor.ShaderProperty(usePts, usePts.displayName);
        if (usePts.floatValue > 0.5f)
        {
            EditorGUI.indentLevel++;
            DrawIfFound(materialEditor, properties, "_CustomPointLight0");
            DrawIfFound(materialEditor, properties, "_CustomPointLight1");
            DrawIfFound(materialEditor, properties, "_CalculateInObjectSpace");
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space();
        materialEditor.RenderQueueField();
        materialEditor.EnableInstancingField();
    }

    static void DrawIfFound(MaterialEditor editor, MaterialProperty[] props, string name)
    {
        MaterialProperty p = FindProperty(name, props, false);
        if (p != null)
            editor.ShaderProperty(p, p.displayName);
    }
}
#endif

Shader "Custom/BlinnPhongDirectional"
{
    // Hand-written URP equivalent of BlinnPhongWithDirectional.shadergraph.
    // Lighting math lives in CustomBlinnPhong.hlsl (shared with the graph).
    Properties
    {
        [MainTexture] _MainTex ("Main Tex", 2D) = "white" {}

        _ShadeColor    ("Shade Color", Color)    = (0, 0.0784, 0.1882, 1)
        _MidColor      ("Mid Color", Color)      = (0.1282, 0.2040, 0.6320, 1)
        _LitColor      ("Lit Color", Color)      = (1, 1, 1, 1)
        _SpecularColor ("Specular Color", Color) = (1, 0.9046, 0, 1)

        _StepA ("Shade -> Mid Start", Range(0,1)) = 0.0
        _StepB ("Shade -> Mid End", Range(0,1)) = 0.5
        _StepBHigh ("Mid -> Lit Start", Range(0,1)) = 0.5
        _StepC ("Mid -> Lit End", Range(0,1)) = 1.0

        _SpecularHardness ("Specular Hardness", Float) = 10.0
        _SpecularAmount   ("Specular Amount (additional lights)", Float) = 1.0

        _SpecularStepA ("Specular Ramp Start", Range(0,1)) = 0.0
        _SpecularStepB ("Specular Ramp End", Range(0,1)) = 1.0

        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5

        // Custom light overrides (shown/hidden by BlinnPhongDirectionalGUI)
        [Toggle(_USE_CUSTOM_DIRECTIONAL)] _UseCustomDirectional ("Use Custom Directional Light", Float) = 0
        _CustomDirLight ("Custom Directional Light (xyz = dir to light, w = intensity)", Vector) = (0, 1, 0, 1)

        [Toggle(_USE_CUSTOM_POINTLIGHTS)] _UseCustomPointLights ("Use Custom Point Lights", Float) = 0
        _CustomPointLight0 ("Custom Point Light 0 (xyz = pos, w = intensity)", Vector) = (0, 0, 0, 1)
        _CustomPointLight1 ("Custom Point Light 1 (xyz = pos, w = intensity)", Vector) = (0, 0, 0, 1)
        [Toggle(_OBJECT_SPACE_LIGHTS)] _CalculateInObjectSpace ("Point Lights in Object Space", Float) = 0

        // Surface control (kept for material/inspector parity with the graph)
        [HideInInspector] _Cull   ("__cull", Float) = 2
        [HideInInspector] _ZWrite ("__zw",   Float) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderType"        = "TransparentCutout"
            "RenderPipeline"    = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
            "Queue"             = "AlphaTest"
        }

        // -------------------------------------------------------------
        // Forward lighting pass
        // -------------------------------------------------------------
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull [_Cull]
            ZWrite [_ZWrite]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #define _ALPHATEST_ON

            // Custom light overrides (driven by the toggles in the inspector)
            #pragma shader_feature_local _USE_CUSTOM_DIRECTIONAL
            #pragma shader_feature_local _USE_CUSTOM_POINTLIGHTS
            #pragma shader_feature_local _OBJECT_SPACE_LIGHTS

            // URP lighting keywords (needed by GetMainLight / GetAdditionalLight)
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "CustomBlinnPhong.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _ShadeColor;
                float4 _MidColor;
                float4 _LitColor;
                float4 _SpecularColor;
                float  _StepA;
                float  _StepB;
                float  _StepBHigh;
                float  _StepC;
                float  _SpecularHardness;
                float  _SpecularAmount;
                float  _SpecularStepA;
                float  _SpecularStepB;
                float  _Cutoff;
                float4 _CustomDirLight;
                float4 _CustomPointLight0;
                float4 _CustomPointLight1;
                float  _UseCustomDirectional;
                float  _UseCustomPointLights;
                float  _CalculateInObjectSpace;
            CBUFFER_END

            // Blinn-Phong contribution of a custom point light (xyz = world position,
            // w = intensity). Inverse-square distance falloff, mirroring the additional
            // light path in CustomBlinnPhong.hlsl.
            void CustomPointBlinnPhong(float4 posIntensity, float3 N, float3 V, float3 posWS,
                                       float hardness, float specAmount, out float d, out float s)
            {
                float3 toLight = posIntensity.xyz - posWS;
                float dist = length(toLight);

                Light light = (Light)0;
                light.direction = toLight / max(dist, 1e-4);
                light.color = posIntensity.w.xxx;
                light.distanceAttenuation = 1.0 / max(dist * dist, 1e-4);
                light.shadowAttenuation = 1.0;

                ComputeBlinnPhong(light, N, V, hardness, d, s);
                s *= specAmount / max(dist * dist, 1e-4);
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float2 uv          : TEXCOORD2;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs   nrmInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS  = posInputs.positionWS;
                OUT.normalWS    = nrmInputs.normalWS;
                OUT.uv          = TRANSFORM_TEX(IN.uv, _MainTex);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 N      = normalize(IN.normalWS);
                float3 V      = normalize(GetWorldSpaceViewDir(IN.positionWS)); // toward camera
                float3 posWS  = IN.positionWS;

                // ---- Directional light (scene main light, or custom override) ----
                float dDir, sDir;
            #ifdef _USE_CUSTOM_DIRECTIONAL
                Light dir = (Light)0;
                dir.direction = normalize(_CustomDirLight.xyz);
                dir.color = _CustomDirLight.w.xxx;
                dir.distanceAttenuation = 1.0;
                dir.shadowAttenuation = 1.0;
                ComputeBlinnPhong(dir, N, V, _SpecularHardness, dDir, sDir);
                dDir = saturate(dDir);
                sDir = saturate(sDir);
            #else
                BlinnPhongDirectional_float(N, V, posWS, _SpecularHardness, dDir, sDir);
            #endif

                // ---- Point / additional lights (URP additional lights, or custom override) ----
                float dAdd, sAdd;
            #ifdef _USE_CUSTOM_POINTLIGHTS
                // Light positions are world-space by default. In object-space mode they are
                // fixed relative to the mesh, so push them through the model matrix -> the
                // lighting moves/rotates rigidly with the object.
                float4 light0 = _CustomPointLight0;
                float4 light1 = _CustomPointLight1;
            #ifdef _OBJECT_SPACE_LIGHTS
                light0.xyz = TransformObjectToWorld(light0.xyz);
                light1.xyz = TransformObjectToWorld(light1.xyz);
            #endif
                float d0, s0, d1, s1;
                CustomPointBlinnPhong(light0, N, V, posWS, _SpecularHardness, _SpecularAmount, d0, s0);
                CustomPointBlinnPhong(light1, N, V, posWS, _SpecularHardness, _SpecularAmount, d1, s1);
                dAdd = saturate(d0 + d1);
                sAdd = saturate(s0 + s1);
            #else
                BlinnPhongAdditionalScreen_float(N, V, posWS, GetNormalizedScreenSpaceUV(IN.positionHCS), _SpecularHardness, _SpecularAmount, dAdd, sAdd);
            #endif

                float diffuse  = dDir + dAdd;
                float specular = saturate(sDir + sAdd);

                // Two-band toon diffuse: Shade -> Mid -> Lit
                float lowT  = smoothstep(_StepA, _StepB, diffuse);
                half3 band  = lerp(_ShadeColor.rgb, _MidColor.rgb, lowT);
                float highT = smoothstep(_StepBHigh, _StepC, diffuse);
                half3 toneColor = lerp(band, _LitColor.rgb, highT);

                // Specular highlight overlaid on top
                float specT = smoothstep(_SpecularStepA, _SpecularStepB, specular);
                half3 litColor = lerp(toneColor, _SpecularColor.rgb, specT);

                half4 tex   = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                half3 rgb   = tex.rgb * litColor;
                half  alpha = tex.a;

                clip(alpha - _Cutoff);

                return half4(rgb, alpha);
            }
            ENDHLSL
        }

        // -------------------------------------------------------------
        // Shadow caster (so this surface casts shadows)
        // -------------------------------------------------------------
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _ShadeColor;
                float4 _MidColor;
                float4 _LitColor;
                float4 _SpecularColor;
                float  _StepA;
                float  _StepB;
                float  _StepBHigh;
                float  _StepC;
                float  _SpecularHardness;
                float  _SpecularAmount;
                float  _SpecularStepA;
                float  _SpecularStepB;
                float  _Cutoff;
                float4 _CustomDirLight;
                float4 _CustomPointLight0;
                float4 _CustomPointLight1;
                float  _UseCustomDirectional;
                float  _UseCustomPointLights;
                float  _CalculateInObjectSpace;
            CBUFFER_END

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            float4 GetShadowPositionHClip(Attributes input)
            {
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS   = TransformObjectToWorldNormal(input.normalOS);

            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return positionCS;
            }

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = GetShadowPositionHClip(input);
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }

        // -------------------------------------------------------------
        // Depth only (for depth prepass / depth texture)
        // -------------------------------------------------------------
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _ShadeColor;
                float4 _MidColor;
                float4 _LitColor;
                float4 _SpecularColor;
                float  _StepA;
                float  _StepB;
                float  _StepBHigh;
                float  _StepC;
                float  _SpecularHardness;
                float  _SpecularAmount;
                float  _SpecularStepA;
                float  _SpecularStepB;
                float  _Cutoff;
                float4 _CustomDirLight;
                float4 _CustomPointLight0;
                float4 _CustomPointLight1;
                float  _UseCustomDirectional;
                float  _UseCustomPointLights;
                float  _CalculateInObjectSpace;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings   { float4 positionCS : SV_POSITION; };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
    CustomEditor "BlinnPhongDirectionalGUI"
}

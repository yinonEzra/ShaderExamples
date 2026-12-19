#ifndef CUSTOM_BLINN_PHONG_INCLUDED
#define CUSTOM_BLINN_PHONG_INCLUDED

// ---------------------------------------------------------------------------
// Blinn-Phong light-power helpers for URP, exposed as Shader Graph Custom Functions.
// These return scalar 0-1 factors only (no color, no albedo):
//   Diffuse  = how lit the surface is        (N.L * attenuation)
//   Specular = how strong the highlight is   (pow(N.H, hardness) * N.L * attenuation)
// Multiply them by your own albedo / light color / specular tint downstream.
//
//   BlinnPhongAdditional_float  -> all additional lights (point & spot), summed then saturated.
//   BlinnPhongDirectional_float -> the scene's main directional light.
//
// Note: URP treats point and spot lights identically as "additional lights" and
// GetAdditionalLight() handles both (spot cone falloff is baked into its
// distanceAttenuation; point lights get cone = 1). The Light struct doesn't expose
// the light type, so a single loop covers point + spot — there's no separate path.
// ---------------------------------------------------------------------------

#ifndef SHADERGRAPH_PREVIEW

// Per-light Blinn-Phong scalar contribution for ONE light. `light` carries direction
// (toward the light) and combined distance/spot/shadow attenuation.
void ComputeBlinnPhong(
    Light light, float3 N, float3 V, float specularHardness,
    out float diffuse, out float specular)
{
    float3 L = normalize(light.direction);
    float3 H = normalize(L + V);                              // Blinn half-vector

    float atten = light.distanceAttenuation * light.shadowAttenuation; // spot cone lives here

    // Light intensity is premultiplied into light.color; take its luminance so the
    // scalar output reacts to the intensity slider. Can exceed 1 for bright lights
    // (the caller's final saturate() clamps it).
    float intensity = dot(light.color, float3(0.2126, 0.7152, 0.0722));

    float NdotL = saturate(dot(N, L));
    diffuse = NdotL * atten * intensity;

    float NdotH = saturate(dot(N, H));
    specular = pow(NdotH, max(specularHardness, 1e-4)) * NdotL * atten * intensity;
}

// World-space distance from an additional light to the shaded point. Mirrors URP's
// own GetAdditionalLight() position lookup so it works on both light-data paths.
float GetAdditionalLightDistance(uint lightIndex, float3 positionWS)
{
#if USE_CLUSTER_LIGHT_LOOP
    int perObjectLightIndex = lightIndex; // Forward+: the cluster loop already gives the global index
#else
    int perObjectLightIndex = GetPerObjectLightIndex(lightIndex);
#endif
#if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
    float4 lightPositionWS = _AdditionalLightsBuffer[perObjectLightIndex].position;
#else
    float4 lightPositionWS = _AdditionalLightsPosition[perObjectLightIndex];
#endif
    // w = 1 for point/spot lights; the additional-light list never holds directionals.
    return length(lightPositionWS.xyz - positionWS);
}

#endif

// ---------------------------------------------------------------------------
// Point + spot lights (URP "additional lights"). Sums every additional light
// affecting this fragment, so both light types are supported together.
// ---------------------------------------------------------------------------
// ScreenUV (0..1) is only needed with Forward+, where lights are looked up per screen cluster.
void BlinnPhongAdditionalScreen_float(
    float3 WorldNormal, float3 WorldView, float3 WorldPos, float2 ScreenUV, float SpecularHardness, float SpecularAmount,
    out float Diffuse, out float Specular)
{
#ifdef SHADERGRAPH_PREVIEW
    Diffuse  = 1;
    Specular = 0;
#else
    float3 N = normalize(WorldNormal);
    float3 V = normalize(WorldView);

    Diffuse  = 0;
    Specular = 0;

    uint count = GetAdditionalLightsCount();
#if USE_CLUSTER_LIGHT_LOOP
    // LIGHT_LOOP_BEGIN reads these two fields to walk the Forward+ light clusters.
    InputData inputData = (InputData)0;
    inputData.normalizedScreenSpaceUV = ScreenUV;
    inputData.positionWS = WorldPos;
#endif
    LIGHT_LOOP_BEGIN(count)
        Light light = GetAdditionalLight(lightIndex, WorldPos);

        float d, s;
        ComputeBlinnPhong(light, N, V, SpecularHardness, d, s);

        // Specular amount falls off with the square of distance to this light, then
        // scales the light's specular term. max() guards against divide-by-zero up close.
        float dist = GetAdditionalLightDistance(lightIndex, WorldPos);
        s *= SpecularAmount / max(dist * dist, 1e-4);

        Diffuse  += d;
        Specular += s;
    LIGHT_LOOP_END

    Diffuse  = saturate(Diffuse);
    Specular = saturate(Specular);
#endif
}

// Same, working out the screen position from the world position (for callers without one).
void BlinnPhongAdditional_float(
    float3 WorldNormal, float3 WorldView, float3 WorldPos, float SpecularHardness, float SpecularAmount,
    out float Diffuse, out float Specular)
{
    float2 screenUV = 0;
#if !defined(SHADERGRAPH_PREVIEW)
    screenUV = ComputeNormalizedDeviceCoordinates(WorldPos, GetWorldToHClipMatrix());
#endif
    BlinnPhongAdditionalScreen_float(WorldNormal, WorldView, WorldPos, screenUV, SpecularHardness, SpecularAmount, Diffuse, Specular);
}

// ---------------------------------------------------------------------------
// Directional light (the scene's main light). No position / distance falloff.
// ---------------------------------------------------------------------------
void BlinnPhongDirectional_float(
    float3 WorldNormal, float3 WorldView, float3 WorldPos, float SpecularHardness,
    out float Diffuse, out float Specular)
{
#ifdef SHADERGRAPH_PREVIEW
    Diffuse  = 1;
    Specular = 0;
#else
    float3 N = normalize(WorldNormal);
    float3 V = normalize(WorldView);

    Diffuse  = 0;
    Specular = 0;

    float4 shadowCoord = TransformWorldToShadowCoord(WorldPos);
    Light light = GetMainLight(shadowCoord);

    ComputeBlinnPhong(light, N, V, SpecularHardness, Diffuse, Specular);

    Diffuse  = saturate(Diffuse);
    Specular = saturate(Specular);
#endif
}

#endif // CUSTOM_BLINN_PHONG_INCLUDED

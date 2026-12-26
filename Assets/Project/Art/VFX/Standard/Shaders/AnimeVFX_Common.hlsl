#ifndef FIGHTING_ALLSTAR_ANIME_VFX_COMMON_INCLUDED
#define FIGHTING_ALLSTAR_ANIME_VFX_COMMON_INCLUDED

// ============================================================================
// Fighting Allstar — Standard Anime / Toon VFX HLSL Library (Unity 6.7+ / URP 17.7+)
// Shared by:
//   - Shader Graph Custom Function nodes (SG_AnimeVFX_Uber, SG_AnimeVFX_CelSmoke)
//   - URP HLSL VFX shaders (FightingAllstar/VFX/AnimeUber, AnimeCelSmoke)
//   - VFX Graph Custom HLSL Operators / Blocks
// ============================================================================

#ifndef ANIME_VFX_TWO_PI
#define ANIME_VFX_TWO_PI 6.28318530718
#endif

// Compute standard or polar log-spiral scrolling UV with per-instance seed offset.
void AnimeVFX_ComputeFlowUV_float(
    float2 uv,
    float2 tiling,
    float2 scroll,
    float time,
    float polarAmount,
    float spiralTwist,
    float seed,
    out float2 outUV)
{
    float2 centered = uv * 2.0 - 1.0;
    float radius = length(centered);
    float angle = atan2(centered.y, centered.x) * (1.0 / ANIME_VFX_TWO_PI) + 0.5;
    float2 polarUV = float2(angle + radius * spiralTwist, radius);

    float2 baseUV = lerp(uv, polarUV, saturate(polarAmount));
    outUV = baseUV * tiling + scroll * time + float2(seed * 0.731, seed * 0.419);
}

// Half precision overload for Shader Graph half-precision mode
void AnimeVFX_ComputeFlowUV_half(
    half2 uv,
    half2 tiling,
    half2 scroll,
    half time,
    half polarAmount,
    half spiralTwist,
    half seed,
    out half2 outUV)
{
    float2 res;
    AnimeVFX_ComputeFlowUV_float(
        (float2)uv, (float2)tiling, (float2)scroll, (float)time,
        (float)polarAmount, (float)spiralTwist, (float)seed, res);
    outUV = (half2)res;
}

// Core Anime / Toon Stepped Erosion + 3-Stop HDR Ramp + Dark Ink Contrast + Premultiplied Output
void AnimeVFX_Evaluate_float(
    float shapeMask,
    float noiseVal,
    float erosion,
    float erosionSoftness,
    float4 rampThresholds, // x: Rim->Mid, y: Mid->Core, z: CoreBoost, w: BandSoftness
    float3 coreColor,
    float3 midColor,
    float3 rimColor,
    float3 inkColor,
    float inkWeight,
    float fresnelRim,
    float opticalGlow,
    float coreAdditiveFactor,
    float4 vertexColor,
    out float3 outColor,
    out float outAlpha)
{
    float soft = max(0.004, erosionSoftness);
    float bandSoft = max(0.008, rampThresholds.w);

    // 1. Hard-edged stepped anime silhouette field
    float field = shapeMask * lerp(0.55, 1.35, noiseVal);
    float alphaCut = smoothstep(erosion, erosion + soft, field);

    // 2. Stepped 3-stop cel color ramp (Rim -> Mid -> HDR Core)
    float heat = saturate(field - erosion * 0.65);
    float midBand = smoothstep(rampThresholds.x, rampThresholds.x + bandSoft, heat);
    float coreBand = smoothstep(rampThresholds.y, rampThresholds.y + bandSoft, heat);

    float3 col = lerp(rimColor, midColor, midBand);
    col = lerp(col, coreColor * max(0.25, rampThresholds.z), coreBand);

    // 3. Dark Ink Contrast rim (outer silhouette & Fresnel edge) for bright daylight stages
    float outerEdge = saturate(1.0 - smoothstep(erosion + soft, erosion + soft + 0.16, field));
    float inkMask = saturate(max(outerEdge, fresnelRim) * inkWeight * (1.0 - coreBand));
    col = lerp(col, inkColor, inkMask);

    // 4. Bloom-independent optical glow halo (crucial when daylight Bloom intensity is subtle)
    float halo = saturate(shapeMask * (1.0 - coreBand) * opticalGlow);
    col += midColor * halo * 0.45;

    // 5. Premultiplied Alpha output:
    //    Dark ink & saturated outer rims keep strong alpha (0.85..0.95) on bright maps,
    //    while hot HDR cores drop alpha so they glow additively in the same draw call.
    float vis = alphaCut * vertexColor.a;
    outColor = col * vertexColor.rgb * vis;
    outAlpha = saturate(vis * (1.0 - coreBand * saturate(coreAdditiveFactor) * (1.0 - inkMask)));
}

void AnimeVFX_Evaluate_half(
    half shapeMask,
    half noiseVal,
    half erosion,
    half erosionSoftness,
    half4 rampThresholds,
    half3 coreColor,
    half3 midColor,
    half3 rimColor,
    half3 inkColor,
    half inkWeight,
    half fresnelRim,
    half opticalGlow,
    half coreAdditiveFactor,
    half4 vertexColor,
    out half3 outColor,
    out half outAlpha)
{
    float3 c;
    float a;
    AnimeVFX_Evaluate_float(
        shapeMask, noiseVal, erosion, erosionSoftness, rampThresholds,
        coreColor, midColor, rimColor, inkColor, inkWeight, fresnelRim,
        opticalGlow, coreAdditiveFactor, vertexColor, c, a);
    outColor = (half3)c;
    outAlpha = (half)a;
}

// Cel-Shaded Anime Explosion Smoke / Fireball Puff with Offset C-Crescent Erosion
void AnimeVFX_CelSmoke_float(
    float2 uv,
    float cloudSdf,
    float noiseVal,
    float lifeAge,       // 0..1 normalized particle age
    float heatAmount,    // 0..1 inner fire glow intensity
    float ndotl,         // -1..1 directional light dot product
    float seed,
    float3 litSmokeColor,
    float3 shadowSmokeColor,
    float3 coreFireColor,
    float3 midFireColor,
    float3 rimFireColor,
    out float3 outColor,
    out float outAlpha)
{
    float2 p = uv * 2.0 - 1.0;
    float life = saturate(lifeAge);

    // Warped crisp cel-cloud outer silhouette
    float outerVal = cloudSdf + (noiseVal - 0.5) * 0.34 - life * 0.24;
    float outerMask = smoothstep(0.16, 0.22, outerVal);

    // Offset interior carve -> iconic graphic anime C-crescent ring mid-to-late life
    float angle = seed * ANIME_VFX_TWO_PI;
    float2 holeOffset = float2(cos(angle), sin(angle)) * 0.22;
    float holeDist = length(p - holeOffset) + (noiseVal - 0.5) * 0.26;
    float holeRadius = smoothstep(0.18, 0.96, life) * 1.05;
    float holeCut = smoothstep(holeRadius - 0.04, holeRadius + 0.04, holeDist);

    float shape = outerMask * holeCut;

    // 2-band stepped cel lighting on smoke body
    float litStep = smoothstep(0.38, 0.46, ndotl * 0.5 + 0.5);
    float3 smokeCol = lerp(shadowSmokeColor, litSmokeColor, litStep);

    // Inner blazing fire core that cools from center outward into dark soot mantle
    float fireField = saturate(outerVal * 1.15 - life * 0.65) * saturate(heatAmount);
    float3 fireCol = lerp(rimFireColor, midFireColor, smoothstep(0.20, 0.42, fireField));
    fireCol = lerp(fireCol, coreFireColor, smoothstep(0.55, 0.78, fireField));
    float fireMix = smoothstep(0.14, 0.34, fireField);

    float3 col = lerp(smokeCol, fireCol, fireMix);
    float fadeOut = 1.0 - smoothstep(0.82, 1.0, life);
    float vis = shape * fadeOut;

    outColor = col * vis;
    outAlpha = saturate(vis * (1.0 - fireMix * 0.35));
}

void AnimeVFX_CelSmoke_half(
    half2 uv,
    half cloudSdf,
    half noiseVal,
    half lifeAge,
    half heatAmount,
    half ndotl,
    half seed,
    half3 litSmokeColor,
    half3 shadowSmokeColor,
    half3 coreFireColor,
    half3 midFireColor,
    half3 rimFireColor,
    out half3 outColor,
    out half outAlpha)
{
    float3 c;
    float a;
    AnimeVFX_CelSmoke_float(
        uv, cloudSdf, noiseVal, lifeAge, heatAmount, ndotl, seed,
        litSmokeColor, shadowSmokeColor, coreFireColor, midFireColor, rimFireColor,
        c, a);
    outColor = (half3)c;
    outAlpha = (half)a;
}

// Sakuga non-linear EaseOutExpo timing curve
void AnimeVFX_EaseOutExpo_float(float t, out float result)
{
    t = saturate(t);
    result = t >= 1.0 ? 1.0 : 1.0 - pow(2.0, -10.0 * t);
}

// Sakuga Anticipation -> 1-Frame Snap -> Hitstop Hold -> Fast Pinch-Out envelope
void AnimeVFX_HitstopEnvelope_float(float t, float holdEnd, out float result)
{
    t = saturate(t);
    float snapIn = smoothstep(0.0, 0.08, t);
    float hold = 1.0 - smoothstep(max(0.12, holdEnd), 1.0, t);
    result = snapIn * pow(hold, 1.6);
}

#endif

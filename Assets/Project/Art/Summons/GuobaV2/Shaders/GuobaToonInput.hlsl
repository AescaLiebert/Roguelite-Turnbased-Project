#ifndef GUOBA_V2_TOON_INPUT_INCLUDED
#define GUOBA_V2_TOON_INPUT_INCLUDED

// URP 17.3 / Unity 6000.3. Authored palette shader, not Genshin source code.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
TEXTURE2D(_ShadowMap);  SAMPLER(sampler_ShadowMap);
TEXTURE2D(_ControlMap); SAMPLER(sampler_ControlMap);

// Keep this complete block identical across every pass for the SRP batcher.
CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST;
    half4 _BaseColor;
    half4 _ShadowColor;
    half4 _SpecularColor;
    half _ToonThreshold;
    half _ToonSoftness;
    half _LightingScale;
    half _ReceiveShadowStrength;
    half _OcclusionStrength;
    half _ScreenSpaceAOStrength;
    half _LightColorInfluence;
    half _RimStrength;
    half _RimPower;
    half _RimThreshold;
    half _RimSoftness;
    half _SpecularStrength;
    half _SpecularExponent;
    half _SpecularThreshold;
    half _SpecularSoftness;
    half _DebugView;
    half _Visibility;
CBUFFER_END

struct GuobaAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct GuobaVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    half3 normalWS : TEXCOORD1;
    float2 uv : TEXCOORD2;
    half fogFactor : TEXCOORD3;
    float3 positionOS : TEXCOORD4;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

GuobaVaryings GuobaVertex(GuobaAttributes input)
{
    GuobaVaryings output = (GuobaVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
    output.positionCS = positions.positionCS;
    output.positionWS = positions.positionWS;
    output.positionOS = input.positionOS.xyz;
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
    output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
    output.fogFactor = ComputeFogFactor(positions.positionCS.z);
    return output;
}

half GuobaSoftBand(half value, half threshold, half width)
{
    // Full width is material-authored; derivatives prevent single-pixel steps.
    half halfWidth = max(max(width * 0.5h, fwidth(value)), 0.0001h);
    return smoothstep(threshold - halfWidth, threshold + halfWidth, value);
}

half3 GuobaDisplayOutput(half3 linearColor)
{
    #if defined(UNITY_COLORSPACE_GAMMA)
        return LinearToSRGB(linearColor);
    #else
        return linearColor;
    #endif
}

void GuobaClipVisibility(float3 positionOS)
{
    // Use the same deformed local cells in color, shadow, depth and normals.
    // At full visibility the authored palette and silhouette are unchanged.
    if (_Visibility < 0.9999h)
    {
        float3 cell = fmod(floor(positionOS * 100.0), 4096.0);
        float threshold = frac(sin(dot(cell, float3(12.9898, 78.233, 37.719))) * 43758.5453);
        clip(saturate(_Visibility) - threshold - 0.0001);
    }
}

half4 GuobaFragment(GuobaVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    GuobaClipVisibility(input.positionOS);
    half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
    half3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
    half3 baseColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
    half3 shadowColor = SAMPLE_TEXTURE2D(_ShadowMap, sampler_ShadowMap, input.uv).rgb * _ShadowColor.rgb;
    half4 control = saturate(SAMPLE_TEXTURE2D(_ControlMap, sampler_ControlMap, input.uv));
    #if defined(UNITY_COLORSPACE_GAMMA)
        baseColor = SRGBToLinear(baseColor);
        shadowColor = SRGBToLinear(shadowColor);
    #endif

    // Screen-space shadows need normalized screen coordinates. World->shadow is
    // evaluated per fragment for cascades, preventing interpolated cascade seams.
    float4 shadowCoord;
    #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
        shadowCoord = ComputeScreenPos(TransformWorldToHClip(input.positionWS));
    #else
        shadowCoord = TransformWorldToShadowCoord(input.positionWS);
    #endif
    Light mainLight = GetMainLight(shadowCoord, input.positionWS, half4(1, 1, 1, 1));
    half normalLight = dot(normalWS, mainLight.direction);
    half visibility = lerp(1.0h, mainLight.shadowAttenuation, _ReceiveShadowStrength);
    half response = saturate(normalLight) * mainLight.distanceAttenuation * visibility * _LightingScale;
    // A missing/black key light selects the authored shadow palette.
    half keyPresent = step(0.0001h, max(mainLight.color.r, max(mainLight.color.g, mainLight.color.b)));
    // R is painted occlusion, not roughness. Exactly as in the paired Blender
    // graph it affects the lighting response before band selection, never the
    // authored palette endpoints themselves.
    half ao = lerp(1.0h, control.r, _OcclusionStrength);
    #if defined(_SCREEN_SPACE_OCCLUSION)
        AmbientOcclusionFactor screenAO = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(input.positionCS));
        ao *= lerp(1.0h, screenAO.indirectAmbientOcclusion, _ScreenSpaceAOStrength);
    #endif
    half band = GuobaSoftBand(response * keyPresent * ao, _ToonThreshold, _ToonSoftness);
    half3 color = lerp(shadowColor, baseColor, band);

    // Chromatic response is optional and independent of band selection. White
    // light leaves both palettes unchanged, avoiding accidental PBR relighting.
    half lightPeak = max(mainLight.color.r, max(mainLight.color.g, mainLight.color.b));
    half3 lightHue = mainLight.color / max(lightPeak, 0.0001h);
    color *= lerp(half3(1, 1, 1), lightHue, _LightColorInfluence * keyPresent);

    // G: rim participation. Blend toward the current texel's own lit color;
    // do not place a white highlight across cocoa mask or nose markings.
    half rimValue = pow(saturate(1.0h - abs(dot(normalWS, viewWS))), max(_RimPower, 0.01h));
    half rim = GuobaSoftBand(rimValue, _RimThreshold, _RimSoftness);
    rim *= control.g * _RimStrength * band;
    color = lerp(color, baseColor, saturate(rim));

    // B: specular participation. Default maps suppress it on broad fur regions;
    // a small amount is appropriate for the pepper, stem and coral nose.
    half3 halfDirection = SafeNormalize(mainLight.direction + viewWS);
    half specValue = pow(saturate(dot(normalWS, halfDirection)), max(_SpecularExponent, 1.0h));
    half spec = GuobaSoftBand(specValue, _SpecularThreshold, _SpecularSoftness);
    spec *= control.b * _SpecularStrength * band * visibility;
    color = lerp(color, _SpecularColor.rgb, saturate(spec));

    // Diagnostics bypass fog so the sampled atlas/controls can be inspected.
    if (_DebugView > 0.5h && _DebugView < 1.5h) return half4(GuobaDisplayOutput(baseColor), 1);
    if (_DebugView > 1.5h && _DebugView < 2.5h) return half4(GuobaDisplayOutput(shadowColor), 1);
    if (_DebugView > 2.5h && _DebugView < 3.5h) return half4(control.rgb, 1);
    if (_DebugView > 3.5h) return half4(band, band, band, 1);
    return half4(MixFog(GuobaDisplayOutput(color), input.fogFactor), 1);
}

half4 GuobaDepthFragment(GuobaVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    GuobaClipVisibility(input.positionOS);
    return input.positionCS.z;
}

half4 GuobaNormalsFragment(GuobaVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    GuobaClipVisibility(input.positionOS);
    float3 normalWS = normalize(input.normalWS);
    #if defined(_GBUFFER_NORMALS_OCT)
        float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
        half3 packed = PackFloat2To888(saturate(octNormalWS * 0.5 + 0.5));
        return half4(packed, 0);
    #else
        return half4(normalWS, 0);
    #endif
}

// Mirror the local URP 17.3 ShadowCasterPass bias and reversed-Z clamping API.
float3 _LightDirection;
float3 _LightPosition;
GuobaVaryings GuobaShadowVertex(GuobaAttributes input)
{
    GuobaVaryings output = (GuobaVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
    output.positionOS = input.positionOS.xyz;
    float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
    #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
        float3 lightDirectionWS = normalize(_LightPosition - positionWS);
    #else
        float3 lightDirectionWS = _LightDirection;
    #endif
    output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS)));
    return output;
}

#endif

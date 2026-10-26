Shader "GuobaV2/AuthoredPaletteToon"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Color (sRGB)", 2D) = "white" {}
        [MainColor] _BaseColor("Base Tint", Color) = (1,1,1,1)
        _Visibility("Battle presentation visibility", Range(0,1)) = 1
        [NoScaleOffset] _ShadowMap("Authored Shadow Color (sRGB)", 2D) = "white" {}
        _ShadowColor("Shadow Tint", Color) = (1,1,1,1)
        [NoScaleOffset] _ControlMap("Control (Linear): AO / Rim / Spec / Outline", 2D) = "white" {}
        _ToonThreshold("Toon Threshold", Range(0.01,0.99)) = 0.43
        _ToonSoftness("Toon Transition Width", Range(0.001,0.5)) = 0.14
        _LightingScale("Band Lighting Scale", Range(0.1,3)) = 1
        _ReceiveShadowStrength("Receive Main Light Shadows", Range(0,1)) = 1
        _OcclusionStrength("Painted AO Strength", Range(0,1)) = 0.25
        _ScreenSpaceAOStrength("Screen Space AO Strength", Range(0,1)) = 0
        _LightColorInfluence("Key Light Hue Influence", Range(0,1)) = 0
        _RimStrength("Rim Strength", Range(0,1)) = 0.06
        _RimPower("Rim Power", Range(0.1,8)) = 1
        _RimThreshold("Rim Threshold", Range(0.01,0.99)) = 0.78
        _RimSoftness("Rim Transition Width", Range(0.001,0.5)) = 0.36
        _SpecularColor("Specular Color", Color) = (1,0.96,0.88,1)
        _SpecularStrength("Specular Strength", Range(0,1)) = 0
        _SpecularExponent("Specular Exponent", Range(1,256)) = 64
        _SpecularThreshold("Specular Threshold", Range(0.01,0.99)) = 0.55
        _SpecularSoftness("Specular Transition Width", Range(0.001,0.5)) = 0.18
        [Enum(Shaded,0,BaseColor,1,ShadowColor,2,ControlRGB,3,LightingBand,4)] _DebugView("Diagnostic", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "UniversalMaterialType"="Lit" "Queue"="Geometry" }
        LOD 250
        Cull Back
        ZWrite On
        Pass
        {
            Name "ForwardToon"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GuobaVertex
            #pragma fragment GuobaFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "GuobaToonInput.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            ZTest LEqual
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GuobaShadowVertex
            #pragma fragment GuobaDepthFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include "GuobaToonInput.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GuobaVertex
            #pragma fragment GuobaDepthFragment
            #pragma multi_compile_instancing
            #include "GuobaToonInput.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GuobaVertex
            #pragma fragment GuobaNormalsFragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing
            #include "GuobaToonInput.hlsl"
            ENDHLSL
        }
    }
    FallBack Off
}

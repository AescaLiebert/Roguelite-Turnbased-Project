Shader "FightingAllstar/JadeScreenVeil"
{
    Properties
    {
        [NoScaleOffset] _VeilMask("RGBA: artwork, border, dividers, coverage", 2D) = "white" {}
        [MainColor] _BaseColor("Instance tint", Color) = (1,1,1,1)
        [HideInInspector] _Color("Legacy instance tint", Color) = (1,1,1,1)
        _VeilColor("Veil tint", Color) = (.56,.61,.68,1)
        _BaseOpacity("Base veil opacity", Range(0,1)) = .055
        _GraphicColor("Flowing emblem / cloud color and opacity", Color) = (.87,.89,.86,.48)
        _BorderColor("Border color and opacity", Color) = (.91,.89,.81,.62)
        _DividerColor("Panel divider color and opacity", Color) = (.12,.09,.10,.32)
        _EmissionStrength("Restrained graphic emission", Range(0,1)) = .12
        _Visibility("Instance visibility", Range(0,1)) = 1
        _Reveal("Bottom-up reveal", Range(0,1)) = 1
        _RevealFeather("Reveal feather", Range(.001,.2)) = .045
        _Breakup("Deterministic breakup amount", Range(0,1)) = 0
        _BreakupScale("Breakup cells per meter", Range(.1,30)) = 6
        _HitPosition("Hit position UV; Z/W unused", Vector) = (.5,.5,0,0)
        _HitStrength("Localized hit strength", Range(0,1)) = 0
        _HitRadius("Hit ring radius in meters", Range(0,4)) = .75
        _HitPosition1("Second hit position UV", Vector) = (.5,.5,0,0)
        _HitStrength1("Second hit strength", Range(0,1)) = 0
        _HitRadius1("Second hit radius in meters", Range(0,4)) = 0
        _HitPosition2("Third hit position UV", Vector) = (.5,.5,0,0)
        _HitStrength2("Third hit strength", Range(0,1)) = 0
        _HitRadius2("Third hit radius in meters", Range(0,4)) = 0
        _EntryGlow("Construction wave glow", Range(0,1)) = 0
        _Pulse("Presenter absorb pulse", Range(0,1)) = 0
        _UvWorldSize("World width / height (for hit proportions)", Vector) = (14,2.8965517,0,0)
        [Toggle] _UseObjectSpaceUV("Use local XY mapping fallback", Float) = 0
        _ObjectUvRect("Fallback local XY: minX minY width height", Vector) = (-7,.3182266,14,2.8965517)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Veil"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZTest LEqual
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_VeilMask); SAMPLER(sampler_VeilMask);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _Color, _VeilColor, _GraphicColor, _BorderColor, _DividerColor;
                float4 _HitPosition, _HitPosition1, _HitPosition2, _UvWorldSize, _ObjectUvRect;
                float _BaseOpacity, _EmissionStrength, _Visibility, _Reveal, _RevealFeather;
                float _Breakup, _BreakupScale, _HitStrength, _HitRadius, _Pulse, _UseObjectSpaceUV;
                float _HitStrength1, _HitRadius1, _HitStrength2, _HitRadius2, _EntryGlow;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float2 localUV = (input.positionOS.xy - _ObjectUvRect.xy) / max(_ObjectUvRect.zw, .0001);
                output.uv = lerp(input.uv, localUV, saturate(_UseObjectSpaceUV));
                return output;
            }
            void Over(inout half3 premultiplied, inout half alpha, half3 color, half layerAlpha)
            {
                layerAlpha = saturate(layerAlpha);
                premultiplied = color * layerAlpha + premultiplied * (1 - layerAlpha);
                alpha = layerAlpha + alpha * (1 - layerAlpha);
            }
            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float2 uv = input.uv;
                half4 masks = SAMPLE_TEXTURE2D(_VeilMask, sampler_VeilMask, uv);
                half3 color = _VeilColor.rgb * saturate(_BaseOpacity) * masks.a;
                half alpha = saturate(_BaseOpacity) * masks.a;
                Over(color, alpha, _DividerColor.rgb, masks.b * _DividerColor.a);
                Over(color, alpha, _GraphicColor.rgb, masks.r * _GraphicColor.a);
                Over(color, alpha, _BorderColor.rgb, masks.g * _BorderColor.a);

                // No time dependency or vertex motion: callers control later VFX envelopes.
                float reveal = _Reveal >= .9999 ? 1 : (_Reveal <= .0001 ? 0 :
                    1 - smoothstep(_Reveal - max(.001, _RevealFeather), _Reveal, uv.y));
                float2 meters = uv * _UvWorldSize.xy;
                float cell = frac(sin(dot(floor(meters * _BreakupScale), float2(12.9898,78.233))) * 43758.5453);
                float intact = _Breakup <= .0001 ? 1 : (_Breakup >= .9999 ? 0 :
                    smoothstep(_Breakup - .045, _Breakup + .045, cell));
                float hitDistance = length((uv - _HitPosition.xy) * _UvWorldSize.xy);
                float hit = exp2(-pow((hitDistance - _HitRadius) / .075, 2)) * saturate(_HitStrength);
                float distance1 = length((uv - _HitPosition1.xy) * _UvWorldSize.xy);
                float distance2 = length((uv - _HitPosition2.xy) * _UvWorldSize.xy);
                hit = saturate(hit + exp2(-pow((distance1 - _HitRadius1) / .075, 2)) * saturate(_HitStrength1)
                    + exp2(-pow((distance2 - _HitRadius2) / .075, 2)) * saturate(_HitStrength2));
                half pulse = saturate(_Pulse) * .055;
                half lineMask = saturate(masks.r + masks.g);
                half emittingAlpha = saturate(masks.r * _GraphicColor.a + masks.g * _BorderColor.a);
                color += emittingAlpha * _GraphicColor.rgb * _EmissionStrength * .22;
                Over(color, alpha, half3(1,.80,.40), (hit * .22 + pulse * lineMask) * masks.a);
                float wave = exp2(-pow((uv.y - _Reveal) / .045, 2)) * saturate(_EntryGlow);
                Over(color, alpha, half3(1,.86,.48), (wave * .2 + saturate(_EntryGlow) * lineMask * .16) * masks.a);
                half4 tint = _BaseColor * _Color;
                // Return straight alpha for SrcAlpha/OneMinusSrcAlpha blending.
                half3 straight = color / max(alpha, .0001);
                return half4(straight * tint.rgb,
                    saturate(alpha * masks.a * reveal * intact * _Visibility * tint.a));
            }
            ENDHLSL
        }
    }
    Fallback Off
}

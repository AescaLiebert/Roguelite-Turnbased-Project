Shader "FightingAllstar/VFX/ModelStatusSoftGlow"
{
    Properties
    {
        [HDR] _BaseColor ("Glow Color", Color) = (1, 0.98, 0.90, 1)
        _Alpha ("Master Alpha", Range(0, 1)) = 0.40
        _FresnelPower ("Fresnel Power", Range(0.5, 6.0)) = 2.6
        _RimStrength ("Rim Strength", Range(0, 2)) = 0.85
        _CoreStrength ("Core Sheen", Range(0, 0.35)) = 0.05
        _NormalPush ("Normal Push", Range(0, 0.03)) = 0.004
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+15"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SoftModelRimGlow"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Back

            // Prevent multi-mesh anime character rigs (body + shirt + coat + hair)
            // from stacking additive shells on top of each other and whiting out the model!
            Stencil
            {
                Ref 47
                Comp NotEqual
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Alpha;
                half _FresnelPower;
                half _RimStrength;
                half _CoreStrength;
                float _NormalPush;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float3 viewDirWS  : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 pushedOS = IN.positionOS.xyz + normalize(IN.normalOS) * _NormalPush;
                VertexPositionInputs posInputs = GetVertexPositionInputs(pushedOS);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.normalWS = normInputs.normalWS;
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half3 N = normalize(IN.normalWS);
                half3 V = normalize(IN.viewDirWS);
                half ndotv = saturate(abs(dot(N, V)));
                half fresnel = pow(1.0h - ndotv, _FresnelPower);
                half glow = saturate(fresnel * _RimStrength + _CoreStrength) * _Alpha * _BaseColor.a;
                return half4(_BaseColor.rgb, glow);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

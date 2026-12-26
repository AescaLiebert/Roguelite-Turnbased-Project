Shader "FightingAllstar/VFX/AnimeDistortion"
{
    Properties
    {
        _NoisePack ("Noise Pack (Linear A:Distort)", 2D) = "white" {}
        _DistortStrength ("Screen Distortion Strength", Range(0, 0.12)) = 0.035
        _FresnelPower ("Shockwave Edge Fresnel Power", Range(0.5, 8)) = 2.4
        _ScrollSpeed ("Distortion Scroll Speed", Float) = 1.2
        _Visibility ("Visibility", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-20"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "AnimeVFXDistortion"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_NoisePack); SAMPLER(sampler_NoisePack);

            CBUFFER_START(UnityPerMaterial)
                float _DistortStrength;
                float _FresnelPower;
                float _ScrollSpeed;
                float _Visibility;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                VertexPositionInputs vpi = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = vpi.positionCS;
                o.worldPos = vpi.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.screenPos = ComputeScreenPos(vpi.positionCS);
                o.uv = input.uv;
                o.color = input.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float alpha = _Visibility * i.color.a;
                if (alpha <= 0.001 || _DistortStrength <= 0.0001) discard;

                float3 n = normalize(i.normalWS);
                float3 view = normalize(GetWorldSpaceViewDir(i.worldPos));
                float fresnel = pow(saturate(1.0 - abs(dot(n, view))), _FresnelPower);

                float2 screenUV = i.screenPos.xy / max(0.0001, i.screenPos.w);
                float nSample = SAMPLE_TEXTURE2D(_NoisePack, sampler_NoisePack, i.uv * 2.0 - float2(0, _Time.y * _ScrollSpeed)).a;

                float3 viewNormal = TransformWorldToViewNormal(n, true);
                float2 offset = viewNormal.xy * (_DistortStrength * fresnel * alpha * (0.65 + 0.7 * nSample));
                float3 refracted = SampleSceneColor(saturate(screenUV + offset));

                return half4((half3)refracted, (half)saturate(fresnel * alpha));
            }
            ENDHLSL
        }
    }
    Fallback Off
}

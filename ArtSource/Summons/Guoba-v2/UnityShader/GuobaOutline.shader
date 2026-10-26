Shader "GuobaV2/OptionalInvertedHullOutline"
{
    Properties
    {
        [NoScaleOffset] _ControlMap("Control Map (Linear), A = Outline Weight", 2D) = "white" {}
        _OutlineColor("Outline Color", Color) = (0.16,0.09,0.045,1)
        _OutlinePixels("Outline Width In Render Pixels", Range(0,5)) = 0
    }
    SubShader
    {
        // Assign ONLY to a second renderer sharing the visible skin mesh.
        // Width zero is deliberately disabled by default. Disable shadow casting
        // on that renderer. No feature-dependent second-pass scheduling is used.
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+1" }
        Pass
        {
            Name "OptionalOutline"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Front
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex OutlineVertex
            #pragma fragment OutlineFragment
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_ControlMap); SAMPLER(sampler_ControlMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlinePixels;
            CBUFFER_END
            struct OutlineAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct OutlineVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half fogFactor : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };
            OutlineVaryings OutlineVertex(OutlineAttributes input)
            {
                OutlineVaryings output = (OutlineVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float4 positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float4 normalCS = mul(UNITY_MATRIX_VP, float4(normalWS, 0));
                // Homogeneous derivative handles perspective and orthographic cameras.
                float2 derivativeNDC = normalCS.xy * positionCS.w - positionCS.xy * normalCS.w;
                float2 pixelDirection = derivativeNDC * _ScaledScreenParams.xy;
                pixelDirection *= rsqrt(max(dot(pixelDirection, pixelDirection), 1e-12));
                half weight = SAMPLE_TEXTURE2D_LOD(_ControlMap, sampler_ControlMap, input.uv, 0).a;
                positionCS.xy += pixelDirection * (2.0 * _OutlinePixels * weight / _ScaledScreenParams.xy) * positionCS.w;
                output.positionCS = positionCS;
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(positionCS.z);
                return output;
            }
            half4 OutlineFragment(OutlineVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(_OutlinePixels - 0.001);
                clip(SAMPLE_TEXTURE2D(_ControlMap, sampler_ControlMap, input.uv).a - 0.001h);
                return half4(MixFog(_OutlineColor.rgb, input.fogFactor), 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

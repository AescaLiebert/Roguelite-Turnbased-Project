// Simple authored review effect. This is a socket/timing proof, not an extracted
// Genshin fire effect. Pure particle data and shader; no runtime C# required.
Shader "GuobaV2/FireTimingPreview"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float3 positionOS:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            Varyings vert(Attributes input)
            {
                Varyings output; output.positionCS=TransformObjectToHClip(input.positionOS);
                output.uv=input.uv; output.color=input.color; return output;
            }
            half4 frag(Varyings input):SV_Target
            {
                half radius=length(input.uv-.5h)*2;
                half alpha=(1-smoothstep(.18h,1,radius))*input.color.a;
                half3 color=lerp(input.color.rgb,half3(1,.94h,.42h),saturate(1-radius)*.3h);
                return half4(color,alpha);
            }
            ENDHLSL
        }
    }
}

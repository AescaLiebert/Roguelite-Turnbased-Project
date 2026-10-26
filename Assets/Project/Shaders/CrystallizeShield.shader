Shader "FightingAllstar/Shield/FacetedGold"
{
    Properties
    {
        [HDR] _Tint("Gold", Color) = (1,.64,.13,1)
        [HDR] _EdgeTint("Edge glow", Color) = (1.5,1.04,.33,1)
        _FaceOpacity("Surface opacity", Range(0,1)) = .045
        _EdgeOpacity("Edge opacity", Range(0,1)) = .56
        _Opacity("Animation opacity", Range(0,1)) = 1
        _Reveal("Formation", Range(0,1)) = 1
        _Flash("Impact / refresh", Float) = 0
        _Clock("Animation time", Float) = 0
        _Phase("Facet phase", Float) = 0
        _WireWidth("Edge pixels", Range(.2,3)) = .75
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" "RenderType"="Transparent" }
        Pass
        {
            Name "Shield"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint, _EdgeTint;
                float4 _ShieldCenter, _ImpactDirection;
                float _FaceOpacity, _EdgeOpacity, _Opacity, _Reveal, _Flash, _Clock, _Phase, _WireWidth;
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
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float3 local : TEXCOORD3;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.local = input.positionOS.xyz;
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }
            half4 frag(Varyings input) : SV_Target
            {
                float3 bary = float3(input.uv, 1 - input.uv.x - input.uv.y);
                float3 widths = max(fwidth(bary) * _WireWidth, .0001);
                float3 inside = smoothstep(0, widths, bary);
                float edge = 1 - min(min(inside.x, inside.y), inside.z);
                float3 view = normalize(GetWorldSpaceViewDir(input.positionWS));
                float rim = pow(1 - abs(dot(normalize(input.normalWS), view)), 3);
                float h = saturate(input.local.y * .5 + .5);
                float mask = saturate((_Reveal - h * .67 - _Phase * .12) * 7);
                float shimmer = .87 + .13 * sin(_Clock * 1.7 + input.positionWS.y * 5 + _Phase * 6.28);
                float sweep = pow(saturate(.5 + .5 * sin(h * 9 - _Clock * 2.1 + _Phase)), 22);
                float directional = pow(saturate(dot(normalize(input.positionWS - _ShieldCenter.xyz), _ImpactDirection.xyz)), 4);
                float flash = _Flash * lerp(1, .15 + directional * .85, _ImpactDirection.w);
                float alpha = (_FaceOpacity + edge * _EdgeOpacity + rim * .12 + sweep * .025 + flash * .1);
                alpha = saturate(alpha * _Opacity * mask * input.color.a);
                half3 color = lerp(_Tint.rgb, _EdgeTint.rgb, saturate(edge * .8 + rim * .5));
                color *= shimmer + flash * .75 + sweep * .15;
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}

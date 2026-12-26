Shader "Fighting Allstar/Rage Art/Rim"
{
    Properties
    {
        _RageAge ("Loop and entrance clocks", Vector) = (0,0,0,0)
        _Height ("Height", Float) = 3
    }
    SubShader
    {
        Tags { "Queue"="Transparent+2" "RenderType"="Transparent" "DisableBatching"="True" }
        ZWrite Off
        Cull Front
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma editor_sync_compilation
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _RageAge;
                float _Height;
            CBUFFER_END

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 local : TEXCOORD0;
            };
            Varyings vert(float3 v : POSITION, float3 normal : NORMAL)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(v);
                float3 offset = (world - TransformObjectToWorld(float3(0,0,0))) / _Height;
                float wave = sin(offset.y * 41 - _RageAge.x * 9 + offset.x * 19);
                float pulse = 1-smoothstep(.05,.49,_RageAge.y);
                // Radial expansion keeps the rim continuous across the hard edges of proxy meshes.
                float3 extrude = TransformObjectToWorldNormal(normal)*.002 + offset*.032;
                world += extrude * _Height * (1 + .23*wave + .68*pulse);
                o.pos = TransformWorldToHClip(world);
                o.local = offset;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.local;
                float a = 37*p.y - _RageAge.x*8;
                float heat = .5 + .28*sin(a + 11*p.x) + .22*sin(a*1.63 + 25*p.z);
                float3 color = lerp(float3(.094,.0005,.012), float3(1,.001,.052), smoothstep(.13,.83,heat));
                return half4(color,.72+.26*heat);
            }
            ENDHLSL
        }
    }
}

Shader "FightingAllstar/VFX/AnimeCelSmoke"
{
    Properties
    {
        _NoisePack ("Noise Pack (Linear A:Distort)", 2D) = "white" {}
        _ShapeMask ("Shape Mask (Linear B:CelCloudSDF)", 2D) = "white" {}
        _LitSmokeColor ("Lit Cel Smoke Color", Color) = (0.28, 0.24, 0.26, 1)
        _ShadowSmokeColor ("Shadow Soot Color", Color) = (0.06, 0.04, 0.06, 1)
        [HDR] _CoreColor ("Inner Fire Core HDR", Color) = (2.40, 2.05, 0.85, 1)
        [HDR] _MidColor ("Inner Fire Mid HDR", Color) = (1.55, 0.52, 0.06, 1)
        [HDR] _RimColor ("Inner Fire Rim HDR", Color) = (0.95, 0.09, 0.02, 1)
        _LifeAge ("Normalized Life Age (0..1)", Range(0, 1)) = 0.25
        _HeatAmount ("Fire Core Heat (0..1)", Range(0, 1)) = 0.85
        _ScrollSpeed ("Noise Scroll Speed", Float) = 0.45
        _Seed ("Instance Seed", Float) = 0
        _Visibility ("Visibility", Range(0, 1)) = 1
        _SoftParticleDist ("Soft Particle Fade", Range(0, 3)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+2"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "AnimeCelSmoke"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "AnimeVFX_Common.hlsl"

            TEXTURE2D(_NoisePack); SAMPLER(sampler_NoisePack);
            TEXTURE2D(_ShapeMask); SAMPLER(sampler_ShapeMask);

            CBUFFER_START(UnityPerMaterial)
                half4 _LitSmokeColor;
                half4 _ShadowSmokeColor;
                half4 _CoreColor;
                half4 _MidColor;
                half4 _RimColor;
                float _LifeAge;
                float _HeatAmount;
                float _ScrollSpeed;
                float _Seed;
                float _Visibility;
                float _SoftParticleDist;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 uv0 : TEXCOORD0; // xy: UV, z: LifeAge override (>0), w: Seed add
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 customData : TEXCOORD1;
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
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.screenPos = ComputeScreenPos(vpi.positionCS);
                o.uv = input.uv0.xy;
                o.customData = input.uv0.zw;
                o.color = input.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                if (_Visibility <= 0.001) discard;

                float seed = _Seed + i.customData.y;
                float life = i.customData.x > 0.0001 ? i.customData.x : _LifeAge;

                float2 warpUV = i.uv * 1.15 + float2(seed * 0.73, -_Time.y * _ScrollSpeed);
                float noiseVal = SAMPLE_TEXTURE2D(_NoisePack, sampler_NoisePack, warpUV).a;
                float cloudSdf = SAMPLE_TEXTURE2D(_ShapeMask, sampler_ShapeMask, i.uv).b;

                Light mainLight = GetMainLight();
                float3 n = normalize(i.normalWS);
                float ndotl = dot(n, normalize(mainLight.direction));

                float depthFade = 1.0;
                if (_SoftParticleDist > 0.001)
                {
                    float2 screenUV = i.screenPos.xy / max(0.0001, i.screenPos.w);
                    float sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                    float partEye = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                    depthFade = saturate((sceneEye - partEye) / _SoftParticleDist);
                }

                float3 outCol;
                float outAlpha;
                AnimeVFX_CelSmoke_float(
                    i.uv, cloudSdf, noiseVal, life, _HeatAmount * i.color.a, ndotl, seed,
                    _LitSmokeColor.rgb, _ShadowSmokeColor.rgb,
                    _CoreColor.rgb, _MidColor.rgb, _RimColor.rgb,
                    outCol, outAlpha);

                float master = _Visibility * depthFade;
                return half4((half3)(outCol * i.color.rgb * master), (half)(outAlpha * master));
            }
            ENDHLSL
        }
    }
    Fallback Off
}

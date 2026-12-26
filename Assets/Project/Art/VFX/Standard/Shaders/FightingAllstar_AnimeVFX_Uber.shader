Shader "FightingAllstar/VFX/AnimeUber"
{
    Properties
    {
        [Header(Channel Packed Linear Masks)]
        _NoisePack ("Noise Pack (Linear R:Tongues G:Filaments B:Voronoi A:Distort)", 2D) = "white" {}
        _ShapeMask ("Shape Mask (Linear R:Star G:Needle B:CelCloud A:Ring)", 2D) = "white" {}
        _NoiseChannel ("Noise Channel Selector (RGBA)", Vector) = (1, 0, 0, 0)
        _MaskChannel ("Shape Channel Selector (RGBA)", Vector) = (1, 0, 0, 0)

        [Header(UV Flow and Distortion)]
        _UVTilingScroll ("Noise Tiling (XY) & Scroll (ZW)", Vector) = (1, 1, 0, -1.6)
        _MaskTilingScroll ("Mask Tiling (XY) & Scroll (ZW)", Vector) = (1, 1, 0, 0)
        _PolarTwist ("Polar Toggle (X) & Log Spiral Twist (Y)", Vector) = (0, 0, 0, 0)
        _DistortStrength ("UV Distort Strength", Range(0, 0.6)) = 0.14
        _CustomTime ("Custom Time Override (0 = _Time.y)", Float) = 0
        _Seed ("Instance Seed", Float) = 0
        _UVClipWipe ("UV Wipe (X:Min Y:Max Z:Axis 0=U 1=V W:Soft)", Vector) = (0, 1, 1, 0.06)
        _VertexFlutter ("Vertex Flutter (X:Amp Y:Freq Z:Speed W:VPower)", Vector) = (0, 0, 0, 1)

        [Header(Anime 3 Stop HDR Ramp and Dark Ink Contrast)]
        [HDR] _CoreColor ("Core HDR Color", Color) = (2.40, 2.05, 0.85, 1)
        [HDR] _MidColor ("Mid HDR Color", Color) = (1.55, 0.52, 0.06, 1)
        [HDR] _RimColor ("Rim Deep Color", Color) = (0.95, 0.09, 0.02, 1)
        _InkColor ("Dark Ink Contrast Color", Color) = (0.07, 0.015, 0.01, 1)
        _RampThresholds ("Thresholds (X:Mid Y:Core Z:CoreBoost W:BandSoft)", Vector) = (0.22, 0.60, 1.0, 0.04)

        [Header(Stepped Cel Erosion and Contrast)]
        _Erosion ("Erosion Amount", Range(0, 1)) = 0.08
        _ErosionSoftness ("Erosion Edge Softness (0.02-0.06 Cel)", Range(0.004, 0.5)) = 0.035
        _InkWeight ("Dark Ink Rim Weight", Range(0, 1)) = 0.45
        _FresnelPower ("Fresnel Rim Power (0=Off)", Range(0, 8)) = 0.0
        _OpticalGlow ("Optical Glow Halo (Bloom Independent)", Range(0, 1)) = 0.25
        _CoreAdditiveFactor ("Premult Core Additive Drop", Range(0, 1)) = 0.65
        _Visibility ("Master Visibility", Range(0, 1)) = 1.0

        [Header(Depth Soft Particles and Render State)]
        _SoftParticleDist ("Soft Particle Depth Fade (0=Off)", Range(0, 3)) = 0.25
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend (Premult=1, Alpha=5)", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend (Premult/Alpha=10, Add=1)", Float) = 10
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode ("Cull Mode (0=Off, 2=Back)", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "AnimeVFXUber"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            ZTest LEqual
            Cull [_CullMode]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "AnimeVFX_Common.hlsl"

            TEXTURE2D(_NoisePack); SAMPLER(sampler_NoisePack);
            TEXTURE2D(_ShapeMask); SAMPLER(sampler_ShapeMask);

            CBUFFER_START(UnityPerMaterial)
                float4 _NoiseChannel;
                float4 _MaskChannel;
                float4 _UVTilingScroll;
                float4 _MaskTilingScroll;
                float4 _PolarTwist;
                float _DistortStrength;
                float _CustomTime;
                float _Seed;
                float4 _UVClipWipe;
                float4 _VertexFlutter;
                half4 _CoreColor;
                half4 _MidColor;
                half4 _RimColor;
                half4 _InkColor;
                float4 _RampThresholds;
                float _Erosion;
                float _ErosionSoftness;
                float _InkWeight;
                float _FresnelPower;
                float _OpticalGlow;
                float _CoreAdditiveFactor;
                float _Visibility;
                float _SoftParticleDist;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 uv0 : TEXCOORD0;     // xy: UV, z: Custom1.x (Erosion add), w: Custom1.y (Seed add)
                float4 custom2 : TEXCOORD1; // x: CoreBoost mult, y: Distort add
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 customData : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                float3 normalWS : TEXCOORD3;
                float4 screenPos : TEXCOORD4;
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

                float3 posOS = input.positionOS.xyz;
                if (_VertexFlutter.x > 0.0001)
                {
                    float tVert = _CustomTime > 0.0001 ? _CustomTime : _Time.y;
                    float wave = sin(input.uv0.x * 6.2831853 * max(1.0, _VertexFlutter.y) + input.uv0.y * 8.0 - tVert * _VertexFlutter.z + _Seed * 6.2831853);
                    float vWeight = pow(saturate(input.uv0.y), max(0.1, _VertexFlutter.w));
                    posOS += input.normalOS * (wave * _VertexFlutter.x * vWeight);
                }

                VertexPositionInputs vpi = GetVertexPositionInputs(posOS);
                o.positionCS = vpi.positionCS;
                o.worldPos = vpi.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.screenPos = ComputeScreenPos(vpi.positionCS);
                o.uv = input.uv0.xy;
                o.customData = float4(input.uv0.z, input.uv0.w, input.custom2.x, input.custom2.y);
                o.color = input.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                if (_Visibility <= 0.001) discard;

                float t = _CustomTime > 0.0001 ? _CustomTime : _Time.y;
                float seed = _Seed + i.customData.y;

                // 1. Primary scrolling/polar noise UV
                float2 noiseUV;
                AnimeVFX_ComputeFlowUV_float(
                    i.uv, _UVTilingScroll.xy, _UVTilingScroll.zw, t,
                    _PolarTwist.x, _PolarTwist.y, seed, noiseUV);

                half4 noiseSample = SAMPLE_TEXTURE2D(_NoisePack, sampler_NoisePack, noiseUV);
                float noiseVal = dot((float4)noiseSample, _NoiseChannel);

                // 2. Distort shape UV using NoisePack.A (smooth distortion channel)
                //    When _MaskChannel sum is 0, use seamless 1.0 mask (ideal for closed 360 cones/rings).
                float maskChannelSum = dot(abs(_MaskChannel), float4(1, 1, 1, 1));
                float shapeMask = 1.0;
                if (maskChannelSum > 0.01)
                {
                    float distortAmt = _DistortStrength + i.customData.w;
                    float2 warp = (float2(noiseSample.a, noiseSample.g) - 0.5) * distortAmt;
                    float2 maskUV = i.uv * _MaskTilingScroll.xy + _MaskTilingScroll.zw * t + warp;
                    half4 maskSample = SAMPLE_TEXTURE2D(_ShapeMask, sampler_ShapeMask, maskUV);
                    shapeMask = dot((float4)maskSample, _MaskChannel);
                }

                // 2b. Optional UV longitudinal wipe with noise-warped cel edge (for breath cones, slashes & wind rings)
                if (_UVClipWipe.x > 0.001 || _UVClipWipe.y < 0.999)
                {
                    float axisCoord = _UVClipWipe.z > 0.5 ? i.uv.y : i.uv.x;
                    float noiseWarp = (noiseVal - 0.5) * _DistortStrength * 1.45;
                    float wSoft = max(0.005, _UVClipWipe.w);
                    float minMask = _UVClipWipe.x > 0.001
                        ? smoothstep(_UVClipWipe.x, _UVClipWipe.x + wSoft, axisCoord + noiseWarp)
                        : 1.0;
                    float maxMask = _UVClipWipe.y < 0.999
                        ? (1.0 - smoothstep(_UVClipWipe.y - wSoft, _UVClipWipe.y, axisCoord - noiseWarp))
                        : 1.0;
                    shapeMask *= minMask * maxMask;
                }

                // 3. Optional Fresnel contrast rim for 3D shells (vortices, domes, cones)
                float fresnel = 0.0;
                if (_FresnelPower > 0.001)
                {
                    float3 n = normalize(i.normalWS);
                    float3 v = normalize(GetWorldSpaceViewDir(i.worldPos));
                    fresnel = pow(saturate(1.0 - abs(dot(n, v))), _FresnelPower);
                }

                // 4. Optional URP Scene Depth soft-particle fade
                float depthFade = 1.0;
                if (_SoftParticleDist > 0.001)
                {
                    float2 screenUV = i.screenPos.xy / max(0.0001, i.screenPos.w);
                    float rawDepth = SampleSceneDepth(screenUV);
                    float sceneEye = LinearEyeDepth(rawDepth, _ZBufferParams);
                    float partEye = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                    depthFade = saturate((sceneEye - partEye) / _SoftParticleDist);
                }

                // 5. Evaluate unified anime stepped erosion + 3-stop HDR ramp + ink contrast
                float erosion = saturate(_Erosion + i.customData.x);
                float4 rampParams = _RampThresholds;
                if (i.customData.z > 0.001) rampParams.z *= i.customData.z;

                float3 outCol;
                float outAlpha;
                float4 vertCol = float4(i.color.rgb, i.color.a * _Visibility * depthFade);

                AnimeVFX_Evaluate_float(
                    shapeMask, noiseVal, erosion, _ErosionSoftness, rampParams,
                    _CoreColor.rgb, _MidColor.rgb, _RimColor.rgb, _InkColor.rgb,
                    _InkWeight, fresnel, _OpticalGlow, _CoreAdditiveFactor, vertCol,
                    outCol, outAlpha);

                return half4((half3)outCol, (half)outAlpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

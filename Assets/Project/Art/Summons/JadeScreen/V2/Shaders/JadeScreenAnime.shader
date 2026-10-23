// Stylized painted architecture. This is an artistic approximation, not a
// reproduction of any proprietary game shader. URP 17.3 / Unity 6000.3.
Shader "FightingAllstar/JadeScreenAnime"
{
    Properties
    {
        [MainTexture] _BaseMap("Light palette paint (sRGB)", 2D) = "white" {}
        [NoScaleOffset] _ShadowMap("Warm shadow palette paint (sRGB)", 2D) = "white" {}
        [Normal][NoScaleOffset] _BumpMap("Tangent normal", 2D) = "bump" {}
        [NoScaleOffset] _SurfaceMap("Linear R reserved G AO B relief A roughness", 2D) = "white" {}
        [MainColor] _BaseColor("Paint tint", Color) = (1,1,1,1)
        [HideInInspector] _Color("Legacy instance tint", Color) = (1,1,1,1)
        _ShadowTint("Warm shadow tint", Color) = (1,.9,.76,1)
        _HighlightColor("Soft cream highlight", Color) = (1,.93,.79,1)
        _BumpScale("Normal strength", Range(0,1)) = .22
        _OcclusionStrength("Restrained painted occlusion", Range(0,.6)) = .2
        _BandThreshold("Shadow to middle threshold", Range(.05,.8)) = .48
        _BandSoftness("Broad band softness", Range(.02,.4)) = .18
        _LightWrap("Soft light wrap", Range(0,.8)) = .35
        _UseMidBand("Three bands (0 = two)", Range(0,1)) = 1
        _MidToneMix("Middle palette blend", Range(0,1)) = .58
        _UpperBandThreshold("Middle to light threshold", Range(.35,.98)) = .78
        _ShadowStrength("Receive main light shadow", Range(0,1)) = 1
        _LightColorInfluence("Restrained scene light color", Range(0,1)) = .3
        _SpecStrength("Subdued broad highlight", Range(0,.08)) = .018
        _Visibility("Instance dither visibility", Range(0,1)) = 1
        _Pulse("Presenter absorb pulse", Range(0,1)) = 0
        _EntryGlow("Localized construction glow", Range(0,1)) = 0
        _Cutoff("Paint alpha cutout", Range(0,1)) = .01
        _FadeCellSize("Object-space fade cell size", Range(.001,.1)) = .012
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="Unlit" }
        LOD 300
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_ShadowMap); SAMPLER(sampler_ShadowMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_SurfaceMap); SAMPLER(sampler_SurfaceMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor, _Color, _ShadowTint, _HighlightColor;
            float _BumpScale, _OcclusionStrength, _BandThreshold, _BandSoftness;
            float _LightWrap, _UseMidBand, _MidToneMix, _UpperBandThreshold;
            float _ShadowStrength, _LightColorInfluence, _SpecStrength;
            float _Visibility, _Pulse, _EntryGlow, _Cutoff, _FadeCellSize, _Cull;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            float3 normalWS : TEXCOORD2;
            float4 tangentWS : TEXCOORD3;
            float3 positionOS : TEXCOORD4;
            half fogFactor : TEXCOORD5;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };
        Varyings AnimeVertex(Attributes input)
        {
            Varyings output = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
            VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS, input.tangentOS);
            output.positionCS = position.positionCS;
            output.positionWS = position.positionWS;
            output.positionOS = input.positionOS.xyz;
            output.normalWS = normal.normalWS;
            // Tangent handedness includes FBX UV mirroring and negative transforms.
            float tangentSign = abs(input.tangentOS.w) > .5 ? input.tangentOS.w : 1;
            output.tangentWS = float4(normal.tangentWS, tangentSign * GetOddNegativeScale());
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            output.fogFactor = ComputeFogFactor(position.positionCS.z);
            return output;
        }
        void ClipPaintAndVisibility(float2 uv, float3 positionOS)
        {
            half paintAlpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * _BaseColor.a * _Color.a;
            clip(paintAlpha - _Cutoff);
            // Bounded local cells prevent time/camera/light dependencies. All four
            // passes call this same function, including shadow/depth-only draws.
            float3 cell = fmod(floor(positionOS / max(_FadeCellSize, .001)), 4096.0);
            float threshold = frac(sin(dot(cell, float3(12.9898,78.233,37.719))) * 43758.5453);
            if (_Visibility < .9999) clip(saturate(_Visibility) - threshold - .0001);
        }
        half3 AnimeNormal(Varyings input, half relief)
        {
            half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv),
                                              _BumpScale * saturate(relief));
            half3 normalWS = normalize(input.normalWS);
            half3 tangentWS = input.tangentWS.xyz;
            if (dot(tangentWS, tangentWS) < .00001)
                tangentWS = cross(abs(normalWS.y) < .99 ? half3(0,1,0) : half3(1,0,0), normalWS);
            tangentWS = normalize(tangentWS);
            // Orthogonalize after interpolation to preserve a correct TBN at bevels.
            tangentWS = normalize(tangentWS - normalWS * dot(tangentWS, normalWS));
            half3 bitangentWS = cross(normalWS, tangentWS) * input.tangentWS.w;
            return normalize(tangentWS * normalTS.x + bitangentWS * normalTS.y + normalWS * normalTS.z);
        }
        half3 SoftPalette(half3 shadowPaint, half3 lightPaint, half amount)
        {
            half softness = max(.02, _BandSoftness);
            half first = smoothstep(_BandThreshold - softness, _BandThreshold + softness, amount);
            half secondThreshold = max(_UpperBandThreshold, _BandThreshold + .02);
            half second = smoothstep(secondThreshold - softness, secondThreshold + softness, amount);
            half3 twoBands = lerp(shadowPaint, lightPaint, first);
            half3 threeBands = lerp(shadowPaint, lerp(shadowPaint, lightPaint, _MidToneMix), first);
            threeBands = lerp(threeBands, lightPaint, second);
            return lerp(twoBands, threeBands, saturate(_UseMidBand));
        }
        ENDHLSL

        Pass
        {
            Name "AnimeForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            ZTest LEqual
            ZWrite On
            Blend One Zero
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex AnimeVertex
            #pragma fragment AnimeFragment
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            half4 AnimeFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                ClipPaintAndVisibility(input.uv, input.positionOS);
                half4 surface = SAMPLE_TEXTURE2D(_SurfaceMap, sampler_SurfaceMap, input.uv);
                half3 normalWS = AnimeNormal(input, surface.b);
                float4 shadowCoord;
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    shadowCoord = ComputeScreenPos(TransformWorldToHClip(input.positionWS));
                #else
                    shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #endif
                // Position-aware overload includes URP shadow distance fading.
                Light mainLight = GetMainLight(shadowCoord, input.positionWS, half4(1,1,1,1));
                half ndl = dot(normalWS, mainLight.direction);
                half wrapped = saturate((ndl + _LightWrap) / (1 + _LightWrap));
                half attenuation = lerp(1, mainLight.shadowAttenuation, _ShadowStrength)
                                   * saturate(mainLight.distanceAttenuation);
                half3 tint = _BaseColor.rgb * _Color.rgb;
                half3 lightPaint = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * tint;
                half3 shadowPaint = SAMPLE_TEXTURE2D(_ShadowMap, sampler_ShadowMap, input.uv).rgb * _ShadowTint.rgb * tint;
                half3 color = SoftPalette(shadowPaint, lightPaint, wrapped * attenuation);
                // Never multiply the painted shadow palette by black scene light.
                half3 sceneLight = lerp(half3(1,1,1), clamp(mainLight.color, .65, 1.35), _LightColorInfluence);
                color *= sceneLight * lerp(1, saturate(surface.g), _OcclusionStrength);
                half3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half3 halfDirection = SafeNormalize(viewWS + mainLight.direction);
                half broadSpec = pow(saturate(dot(normalWS, halfDirection)), lerp(24, 5, saturate(surface.a)));
                color += _HighlightColor.rgb * broadSpec * _SpecStrength * attenuation * saturate(ndl);
                color += _HighlightColor.rgb * saturate(_Pulse) * .035;
                color += half3(1,.68,.20) * saturate(_EntryGlow) * .22;
                color = MixFog(color, input.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            Cull [_Cull]
            ZWrite On
            ZTest LEqual
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex AnimeShadowVertex
            #pragma fragment AnimeShadowFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;
            Varyings AnimeShadowVertex(Attributes input)
            {
                Varyings output = AnimeVertex(input);
                UNITY_SETUP_INSTANCE_ID(input);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 directionWS = normalize(_LightPosition - output.positionWS);
                #else
                    float3 directionWS = _LightDirection;
                #endif
                output.positionCS = TransformWorldToHClip(ApplyShadowBias(output.positionWS, normalWS, directionWS));
                output.positionCS = ApplyShadowClamping(output.positionCS);
                return output;
            }
            half4 AnimeShadowFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ClipPaintAndVisibility(input.uv, input.positionOS);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            Cull [_Cull]
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex AnimeVertex
            #pragma fragment AnimeDepthFragment
            #pragma multi_compile_instancing
            half AnimeDepthFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                ClipPaintAndVisibility(input.uv, input.positionOS);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            Cull [_Cull]
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex AnimeVertex
            #pragma fragment AnimeDepthNormalsFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            void AnimeDepthNormalsFragment(Varyings input, out half4 normalOutput : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                    , out uint renderingLayers : SV_Target1
                #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                ClipPaintAndVisibility(input.uv, input.positionOS);
                half relief = SAMPLE_TEXTURE2D(_SurfaceMap, sampler_SurfaceMap, input.uv).b;
                float3 normalWS = AnimeNormal(input, relief);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(normalWS);
                    normalOutput = half4(PackFloat2To888(saturate(oct * .5 + .5)), 0);
                #else
                    normalOutput = half4(normalWS, 0);
                #endif
                #ifdef _WRITE_RENDERING_LAYERS
                    renderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
    Fallback Off
}

Shader "FightingAllstar/VFX/Pyronado"
{
    Properties
    {
        _FlameMask ("Flame Mask (R:Tongues G:Filaments B:PuffLobe A:Noise)", 2D) = "white" {}
        _GlowRamp ("Glow Ramp (R:Radial G:Ember B:Gust A:CloudSDF)", 2D) = "white" {}
        [HDR] _CoreColor ("Core Hot Gold", Color) = (2.15, 1.85, 0.78, 1)
        [HDR] _MidColor ("Mid Vivid Orange", Color) = (1.38, 0.50, 0.05, 1)
        [HDR] _RimColor ("Outer Deep Crimson", Color) = (0.88, 0.085, 0.018, 1)
        _ContrastColor ("Dark Contrast Soot", Color) = (0.06, 0.01, 0.008, 1)
        _Mode ("Mode (0:Vortex 1:Slash 2:CelPuff 3:GroundPool 4:TrailEmber)", Float) = 0
        _SubMode ("SubMode", Float) = 0
        _SpinSpeed ("Spin Speed", Float) = 2.6
        _SpiralTwist ("Spiral Twist", Float) = 1.65
        _Age ("Age Seconds", Float) = 0
        _Reveal ("Enter Reveal", Range(0, 1)) = 1
        _Dissolve ("Exit Dissolve", Range(0, 1)) = 0
        _Surge ("Combat Surge", Range(0, 2)) = 0
        _Visibility ("Visibility", Range(0, 1)) = 1
        _Seed ("Instance Seed", Float) = 0
        _PuffAge ("Puff Normalized Age", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+5"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "PyronadoVFX"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_FlameMask); SAMPLER(sampler_FlameMask);
            TEXTURE2D(_GlowRamp); SAMPLER(sampler_GlowRamp);

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _MidColor;
                half4 _RimColor;
                half4 _ContrastColor;
                float _Mode;
                float _SubMode;
                float _SpinSpeed;
                float _SpiralTwist;
                float _Age;
                float _Reveal;
                float _Dissolve;
                float _Surge;
                float _Visibility;
                float _Seed;
                float _PuffAge;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                half4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;

                float3 posOS = input.positionOS.xyz;
                // Subtle animated flame flutter on vortex & outer whip meshes
                if (_Mode < 0.5)
                {
                    float flutter = sin(input.uv.x * TWO_PI * 4.0 - _Age * 11.0 + _Seed * 6.28318);
                    posOS.y += flutter * 0.028 * input.uv.y * (1.0 + _Surge * 0.5);
                }
                else if (_Mode > 0.5 && _Mode < 1.5)
                {
                    float wave = sin(input.uv.x * 16.0 - _Age * 18.0 + _Seed * 9.0);
                    posOS.y += wave * 0.02 * (1.0 - abs(input.uv.y * 2.0 - 1.0));
                }

                VertexPositionInputs vpi = GetVertexPositionInputs(posOS);
                o.positionCS = vpi.positionCS;
                o.worldPos = vpi.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = input.uv;
                o.color = input.color;
                return o;
            }

            float Band(float d, float width)
            {
                return saturate(1.0 - abs(d) / max(0.0001, width));
            }

            half4 EvaluateVortexDisc(Varyings i)
            {
                // uv.x = normalized angle [0..1], uv.y = radial [0..1] (0 inner hole, 1 outer rim)
                float u = i.uv.x;
                float r = i.uv.y;
                float t = _Age;

                // Log-spiral twist so flame tongues whip tangentially backward
                float swirlU = u * 2.0 + r * _SpiralTwist - t * _SpinSpeed + _Seed;
                float2 uvA = float2(swirlU, r * 0.85 - t * 0.55);
                float2 uvB = float2(u * 3.0 - r * (_SpiralTwist * 0.55) - t * (_SpinSpeed * 1.45), r * 1.35 - t * 0.95);

                half4 mA = SAMPLE_TEXTURE2D(_FlameMask, sampler_FlameMask, uvA);
                half4 mB = SAMPLE_TEXTURE2D(_FlameMask, sampler_FlameMask, uvB);
                float tongues = mA.r * 0.65 + mB.r * 0.35;
                float filaments = max(mA.g, mB.g * 0.85);
                float noise = mA.a * 0.6 + mB.a * 0.4;

                // Warped radial coordinate so jagged sweeping flame tongues lick outward organically!
                float rWarped = r - (tongues - 0.5) * 0.24 - (mB.r - 0.5) * 0.12;
                float innerSoft = smoothstep(0.06, 0.36, rWarped);
                float outerSoft = 1.0 - smoothstep(0.68, 0.96, rWarped);
                float ringBody = innerSoft * outerSoft;

                // Crisp high-contrast concentric fiery whip threads (razor gold core + crimson sheath)
                float whip1 = Band(r - (0.76 + (noise - 0.5) * 0.10), 0.055) * smoothstep(0.28, 0.68, tongues + 0.14);
                float whip2 = Band(r - (0.52 + (mB.a - 0.5) * 0.11), 0.065) * smoothstep(0.36, 0.78, filaments);
                float outerRimEdge = Band(rWarped - 0.78, 0.11) * smoothstep(0.18, 0.58, tongues + 0.22);

                // Enter angular unwrap: sweeps from 0..1 around the ring smoothly
                float revealAngle = frac(u + _Seed * 0.25);
                float enterMask = smoothstep(0.0, 0.18, _Reveal * 1.18 - revealAngle * (1.0 - _Reveal * 0.12));

                // Exit dissolve: hollow interior erodes first, crisp crimson outer rim snaps out last
                float dissolveField = noise * 0.55 + r * 0.45;
                float exitMask = smoothstep(_Dissolve * 0.92, _Dissolve * 0.92 + 0.14, dissolveField);

                float subBoost = _SubMode > 0.5 ? 1.15 : 1.0;
                float heat = saturate((ringBody * (0.22 + tongues * 0.72) + whip1 * 0.95 + whip2 * 0.55 + filaments * ringBody * 0.36) * subBoost);
                heat = saturate(heat * (1.0 + _Surge * 0.35));

                float mask = saturate(smoothstep(0.14, 0.40, heat + outerRimEdge * 0.50)) * enterMask * exitMask;

                // 3-stop Pyro color ramp: Rich Deep Crimson rim -> Vivid Orange body -> Razor White-Gold whip core
                half3 col = lerp(_RimColor.rgb, _MidColor.rgb, smoothstep(0.16, 0.58, heat));
                float coreZone = smoothstep(0.70, 0.96, whip1 * 0.85 + whip2 * 0.45 + heat * 0.42 + _Surge * 0.22);
                col = lerp(col, _CoreColor.rgb, coreZone);

                // Soft warm orange optical glow halo across the vortex band (bloom-independent!)
                float opticalHalo = innerSoft * (1.0 - smoothstep(0.45, 0.98, r)) * (0.18 + 0.16 * tongues);
                col += _MidColor.rgb * opticalHalo * (0.55 + _Surge * 0.35);
                col *= i.color.rgb * mask * _Visibility;

                // Premultiplied alpha: crimson/orange fire stays vividly opaque on bright maps,
                // only razor white-gold whips drop alpha for additive brilliance
                float edgeOpacity = saturate(mask * (0.90 - coreZone * 0.58));
                return half4(col, edgeOpacity * _Visibility * i.color.a);
            }

            half4 EvaluateSlashArc(Varyings i)
            {
                // uv.x = along arc [0..1] (0 tail -> 1 leading tip), uv.y = across width [0..1] (0 inner -> 1 outer)
                float u = i.uv.x;
                float v = i.uv.y;
                float t = _Age;

                float2 noiseUV = float2(u * 2.4 - t * 3.8 + _Seed, v * 1.1);
                half4 m = SAMPLE_TEXTURE2D(_FlameMask, sampler_FlameMask, noiseUV);

                // Sharp tapered leading tip & feathered trailing tail
                float headTaper = 1.0 - smoothstep(0.84, 1.0, u);
                float tailReveal = smoothstep(0.0, 0.22, u);
                // Clean progressive sweep wipe along crescent
                float wipe = smoothstep(0.0, 0.18, _Reveal * 1.20 - (1.0 - u) * 0.88) *
                             (1.0 - smoothstep(0.0, 0.22, _Dissolve * 1.22 - u * 0.95));

                float widthWarp = v + (m.a - 0.5) * 0.16 * (1.0 - u * 0.35);
                float body = smoothstep(0.04, 0.22, widthWarp) * (1.0 - smoothstep(0.76, 0.99, widthWarp));

                // Signature Genshin dark-contrast inner stroke (visible in Enter Beat 1 & Beat 2)
                float darkEdge = Band(widthWarp - 0.18, 0.12) * smoothstep(0.12, 0.72, u) * (1.0 - smoothstep(0.86, 1.0, u));
                // Blazing white-gold leading core spine
                float hotSpine = Band(widthWarp - 0.54, 0.22) * (0.7 + 0.55 * m.g) * smoothstep(0.12, 0.86, u);
                // Fiery crimson outer sheath
                float outerFire = Band(widthWarp - 0.78, 0.24) * (0.65 + 0.55 * m.r);

                float env = headTaper * tailReveal * wipe * _Visibility * i.color.a;
                float energy = saturate((body * (0.55 + m.r * 0.75) + hotSpine * 1.15 + outerFire * 0.80) * (1.0 + _Surge * 0.45));

                half3 col = lerp(_RimColor.rgb * 1.2, _MidColor.rgb, smoothstep(0.18, 0.58, energy));
                float coreHot = smoothstep(0.62, 0.94, hotSpine + _Surge * 0.25);
                col = lerp(col, _CoreColor.rgb, coreHot);
                // Blend dark contrast ink onto inner blade edge
                float darkMix = saturate(darkEdge * 0.78 * (1.0 - hotSpine * 0.75));
                col = lerp(col, _ContrastColor.rgb, darkMix);

                float alpha = saturate((body * 0.88 + darkEdge * 0.88 + outerFire * 0.72 - coreHot * 0.45) * env);
                return half4(col * saturate(energy * 1.15 + darkMix * 0.5) * env, alpha);
            }

            half4 EvaluateCelPuff(Varyings i)
            {
                // Graphic stylized Genshin fireball puff that erodes from an offset core into a C-shaped orange-red crescent!
                float2 p = i.uv * 2.0 - 1.0;
                float life = saturate(_PuffAge);

                float2 warpUV = i.uv * 1.15 + float2(_Seed * 0.73, -_Age * 0.45);
                half4 m = SAMPLE_TEXTURE2D(_FlameMask, sampler_FlameMask, warpUV);
                half cloudSdf = SAMPLE_TEXTURE2D(_GlowRamp, sampler_GlowRamp, i.uv).a;

                // Warped fluffy cel-cloud outer boundary
                float outerVal = cloudSdf + (m.b - 0.5) * 0.34 - life * 0.24;
                float outerMask = smoothstep(0.16, 0.24, outerVal);

                // Offset interior carve -> creates the iconic C-crescent hollow ring mid-to-late lifetime
                float2 holeOffset = float2(0.22 * cos(_Seed * 6.28318), 0.22 * sin(_Seed * 6.28318));
                float holeDist = length(p - holeOffset) + (m.a - 0.5) * 0.28;
                float holeRadius = smoothstep(0.18, 0.96, life) * 1.05;
                float holeCut = smoothstep(holeRadius - 0.06, holeRadius + 0.05, holeDist);

                float celShape = outerMask * holeCut;

                // Crisp 2-band cel shading: Bright Yellow-Gold interior -> Vivid Orange-Red eroding rim
                float rimBand = saturate(1.0 - smoothstep(0.18, 0.42, outerVal)) +
                                saturate(1.0 - smoothstep(holeRadius + 0.02, holeRadius + 0.24, holeDist)) * smoothstep(0.15, 0.4, life);
                half3 freshCol = lerp(_MidColor.rgb * 1.15, _CoreColor.rgb * 0.92, smoothstep(0.1, 0.55, outerVal));
                half3 erodeCol = lerp(_MidColor.rgb, _RimColor.rgb * 1.25, saturate(life * 0.9 + rimBand * 0.6));
                half3 col = lerp(freshCol, erodeCol, saturate(life * 0.65 + rimBand * 0.55));

                float fadeOut = 1.0 - smoothstep(0.80, 1.0, life);
                float alpha = celShape * fadeOut * _Visibility * i.color.a;
                // Output premultiplied or standard alpha cleanly
                return half4(col * alpha, alpha);
            }

            half4 EvaluateGroundPool(Varyings i)
            {
                float2 p = i.uv * 2.0 - 1.0;
                float r = length(p);
                if (r > 1.0) discard;

                half glow = SAMPLE_TEXTURE2D(_GlowRamp, sampler_GlowRamp, i.uv).r;
                float angle = atan2(p.y, p.x) / TWO_PI + 0.5;
                half n = SAMPLE_TEXTURE2D(_FlameMask, sampler_FlameMask, float2(angle * 2.0 - _Age * 0.65, r * 0.8 - _Age * 0.35)).a;

                float ringPulse = Band(r - 0.62, 0.28) * (0.45 + 0.55 * n);
                float pool = (glow * 0.85 + ringPulse * 0.38) * (1.0 - smoothstep(0.75, 1.0, r));
                float strength = pool * (0.58 + _Surge * 0.55) * _Visibility * (1.0 - _Dissolve) * i.color.a;

                half3 col = lerp(_RimColor.rgb * 1.25, _MidColor.rgb, saturate(glow * 0.75 + _Surge * 0.35));
                col += _CoreColor.rgb * pow(saturate(1.0 - r * 1.5), 3.0) * (0.28 + _Surge * 0.4);
                return half4(col * strength, strength);
            }

            half4 EvaluateTrailAndEmber(Varyings i)
            {
                // _SubMode: 0 = Pale Gold Enter Wind Gust, 1 = Curved Orbital Wake Ribbon, 2 = Glowing Diamond Ember
                if (_SubMode < 0.5)
                {
                    float2 uv = float2(i.uv.x - _Age * 1.8 + _Seed, i.uv.y);
                    half gust = SAMPLE_TEXTURE2D(_GlowRamp, sampler_GlowRamp, i.uv).b;
                    half n = SAMPLE_TEXTURE2D(_FlameMask, sampler_FlameMask, uv * float2(1.5, 1.0)).r;
                    float mask = gust * (0.45 + 0.65 * n) * _Visibility * i.color.a;
                    // Pale warm gold-ivory swirling air trail (Enter Beat 1)
                    half3 col = half3(1.15, 0.96, 0.62) * mask;
                    return half4(col, mask * 0.58);
                }
                else if (_SubMode < 1.5)
                {
                    // Curved orbital wake ribbon trailing behind wheel (u: 0 tail -> 1 head)
                    float u = i.uv.x;
                    float v = i.uv.y;
                    half n = SAMPLE_TEXTURE2D(_FlameMask, sampler_FlameMask, float2(u * 2.0 - _Age * 3.5, v)).r;
                    float across = pow(saturate(sin(v * PI)), 1.5);
                    float along = pow(saturate(u), 1.35) * (1.0 - smoothstep(0.90, 1.0, u));
                    float heat = across * along * (0.55 + 0.65 * n) * (1.0 + _Surge * 0.45);
                    half3 col = lerp(_RimColor.rgb, _CoreColor.rgb, smoothstep(0.25, 0.85, heat * u));
                    float mask = heat * _Visibility * (1.0 - _Dissolve) * i.color.a;
                    return half4(col * mask, saturate(mask * 0.42));
                }
                else
                {
                    // Diamond glowing ember spark + soft red-orange optical halo
                    half ember = SAMPLE_TEXTURE2D(_GlowRamp, sampler_GlowRamp, i.uv).g;
                    half halo = SAMPLE_TEXTURE2D(_GlowRamp, sampler_GlowRamp, i.uv).r;
                    float intensity = (ember * 1.35 + halo * 0.48) * _Visibility * i.color.a;
                    half3 col = lerp(_MidColor.rgb, _CoreColor.rgb * 1.2, smoothstep(0.22, 0.72, ember));
                    return half4(col * intensity, saturate(ember * 0.35 * _Visibility * i.color.a));
                }
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (_Visibility <= 0.001) discard;
                if (_Mode < 0.5) return EvaluateVortexDisc(i);
                if (_Mode < 1.5) return EvaluateSlashArc(i);
                if (_Mode < 2.5) return EvaluateCelPuff(i);
                if (_Mode < 3.5) return EvaluateGroundPool(i);
                return EvaluateTrailAndEmber(i);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

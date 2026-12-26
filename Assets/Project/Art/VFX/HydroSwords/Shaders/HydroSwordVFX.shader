Shader "FightingAllstar/VFX/HydroSword"
{
    Properties
    {
        _CausticMask ("Caustic Mask (R:BladeFlow G:VeilRipple B:BubbleDissolve A:Shimmer)", 2D) = "white" {}
        _FlareMask ("Flare Mask (R:HaloSheath G:MedallionStar B:Droplet A:RippleRing)", 2D) = "white" {}
        [HDR] _CoreColor ("Core White-Cyan HDR", Color) = (1.75, 2.22, 2.45, 1)
        [HDR] _MidColor ("Electric Hydro Cyan", Color) = (0.14, 0.92, 1.48, 1)
        [HDR] _RimColor ("Deep Sapphire Contrast", Color) = (0.025, 0.16, 0.68, 1)
        _Mode ("Mode (0:Sword 1:Halo 2:Medallion 3:VeilRing 4:RippleWakeDroplet)", Float) = 0
        _SubMode ("SubMode (Mode4: 0:Wake 1:Ripple 2:Droplet 3:VolleyBolt)", Float) = 0
        _FlowSpeed ("Flow Speed", Float) = 1.25
        _Phase ("Animation Phase", Float) = 0
        _Reveal ("Enter Liquid Wipe", Range(0, 1)) = 1
        _Dissolve ("Exit Bubble Dissolve", Range(0, 1)) = 0
        _Flash ("Combat / Volley Flash", Range(0, 2)) = 0
        _Intensity ("Mode Intensity Scale", Range(0.2, 2.0)) = 1.0
        _Visibility ("Visibility", Range(0, 1)) = 1
        _Seed ("Instance Seed", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+10"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "HydroSwordVFX"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_CausticMask); SAMPLER(sampler_CausticMask);
            TEXTURE2D(_FlareMask); SAMPLER(sampler_FlareMask);

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _MidColor;
                half4 _RimColor;
                float _Mode;
                float _SubMode;
                float _FlowSpeed;
                float _Phase;
                float _Reveal;
                float _Dissolve;
                float _Flash;
                float _Intensity;
                float _Visibility;
                float _Seed;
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
                // Gentle living water ripple on horizontal Water-Veil ring
                if (_Mode > 2.5 && _Mode < 3.5)
                {
                    float sway = sin(input.uv.x * TWO_PI * 3.0 - _Phase * 2.8) * 0.018;
                    posOS.y += sway;
                }

                VertexPositionInputs vpi = GetVertexPositionInputs(posOS);
                o.positionCS = vpi.positionCS;
                o.worldPos = vpi.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = input.uv;
                o.color = input.color;
                return o;
            }

            half4 EvaluateHydroSword(Varyings i)
            {
                // uv.y: 0 = bottom needle tip, 0.72 = ornate Guhua guard medallion, 1.0 = top spire finial
                // uv.x: 0.5 = central blade spine ridge, 0 & 1 = outer blade bevel edge
                float u = i.uv.x;
                float v = i.uv.y;
                float t = _Phase;

                // Pressurized downward-flowing Hydro caustics (moves down toward tip v=0!)
                float2 flowA = float2(u * 1.4 + _Seed, v * 1.85 + t * _FlowSpeed);
                float2 flowB = float2(u * 2.3 - _Seed * 0.7, v * 2.75 + t * (_FlowSpeed * 1.55));
                half4 cA = SAMPLE_TEXTURE2D(_CausticMask, sampler_CausticMask, flowA);
                half4 cB = SAMPLE_TEXTURE2D(_CausticMask, sampler_CausticMask, flowB);

                float caustic = cA.r * 0.62 + cB.r * 0.38;
                float bubbles = cA.b * 0.65 + cB.a * 0.35;

                // Inverted-core spine + Fresnel deep sapphire contrast outline for bright-grass readability
                float3 n = normalize(i.normalWS);
                float3 view = normalize(GetWorldSpaceViewDir(i.worldPos));
                float ndv = saturate(abs(dot(n, view)));
                float rim = pow(1.0 - ndv, 2.0);

                // Central razor-thin luminous filament down blade spine + ornate guard medallion knot (v = 0.72)
                float spine = pow(saturate(1.0 - abs(u - 0.5) * 2.55), 3.0);
                float guardKnot = exp(-pow((v - 0.72) * 8.2, 2.0)) * (0.84 + 0.16 * sin(t * 3.8 + _Seed * 6.28318));
                float tipDarken = saturate(smoothstep(0.0, 0.16, v) * smoothstep(1.0, 0.86, v));

                // Enter: top-to-bottom liquid condensation wipe with glowing white-cyan meniscus edge
                float wipeCoord = (1.0 - v) * 0.86 + (1.0 - caustic) * 0.08;
                float enterEdge = _Reveal * 1.08 - wipeCoord;
                float enterMask = smoothstep(0.0, 0.12, enterEdge);
                float enterMeniscus = exp(-pow(enterEdge / 0.055, 2.0)) * step(0.005, _Reveal) * step(_Reveal, 0.995);

                // Exit: upward cellular bubble erosion with sparkling cyan dissolve frontier
                float dissolveField = bubbles * 0.66 + (1.0 - v) * 0.34;
                float exitEdge = dissolveField - _Dissolve * 1.04;
                float exitMask = smoothstep(0.0, 0.10, exitEdge);
                float exitFoam = exp(-pow(exitEdge / 0.06, 2.0)) * step(0.005, _Dissolve);

                float visMask = enterMask * exitMask * _Visibility * i.color.a;
                if (visMask <= 0.001) discard;

                // 3-tier Hydro ramp: Deep Sapphire silhouette -> Vivid Electric Hydro Cyan body -> Tight White-Cyan spine & medallion
                float midMix = saturate((ndv * 0.72 + caustic * 0.40) * tipDarken + guardKnot * 0.38);
                half3 col = lerp(_RimColor.rgb, _MidColor.rgb, midMix);

                float coreMix = saturate(spine * (0.48 + caustic * 0.35) * tipDarken + guardKnot * 0.72 + enterMeniscus * 1.1 + exitFoam * 0.9 + _Flash * 0.75);
                col = lerp(col, _CoreColor.rgb, coreMix);
                col *= _Intensity * (0.92 + _Flash * 0.45);

                // Premultiplied alpha: sapphire silhouette & tips carry strong alpha (0.90) over bright grass/sky,
                // while white-cyan spine & guard knot drop alpha so they bloom cleanly in one draw call!
                float silhouetteAlpha = saturate(0.92 * rim + 0.80 * (1.0 - tipDarken) + 0.56 * (1.0 - coreMix) + 0.22);
                return half4(col * visMask, silhouetteAlpha * visMask);
            }

            half4 EvaluateSwordHalo(Varyings i)
            {
                half halo = SAMPLE_TEXTURE2D(_FlareMask, sampler_FlareMask, i.uv).r;
                half flow = SAMPLE_TEXTURE2D(_CausticMask, sampler_CausticMask, float2(i.uv.x, i.uv.y * 1.5 + _Phase * 0.85)).r;

                // Match sword enter/exit wipe cleanly
                float enterMask = smoothstep(0.0, 0.18, _Reveal * 1.15 - (1.0 - i.uv.y));
                float exitMask = 1.0 - smoothstep(0.0, 0.85, _Dissolve);

                float pulse = 0.86 + 0.14 * sin(_Phase * 3.4 + _Seed * 6.28318);
                float energy = halo * (0.78 + 0.32 * flow) * pulse * enterMask * exitMask * _Visibility * _Intensity * i.color.a;
                half3 col = lerp(_MidColor.rgb, _CoreColor.rgb, saturate(halo * 0.55 + _Flash * 0.65));
                return half4(col * energy * (0.58 + _Flash * 0.45), energy * 0.25);
            }

            half4 EvaluateMedallionFlare(Varyings i)
            {
                half star = SAMPLE_TEXTURE2D(_FlareMask, sampler_FlareMask, i.uv).g;
                float enterPop = smoothstep(0.08, 0.42, _Reveal);
                float exitFade = 1.0 - smoothstep(0.0, 0.65, _Dissolve);
                float pulse = 0.80 + 0.20 * sin(_Phase * 4.2 + _Seed * 6.28318);
                float energy = star * enterPop * exitFade * pulse * _Visibility * _Intensity * (0.85 + _Flash * 0.95) * i.color.a;
                half3 col = lerp(_MidColor.rgb, _CoreColor.rgb * 1.1, saturate(star * 0.85 + _Flash * 0.5));
                return half4(col * energy, energy * 0.2);
            }

            half4 EvaluateWaterVeilRing(Varyings i)
            {
                // Translucent horizontal flowing Hydro band connecting orbiting swords across chest/waist
                float u = i.uv.x;
                float v = i.uv.y;
                float t = _Phase;

                half rA = SAMPLE_TEXTURE2D(_CausticMask, sampler_CausticMask, float2(u * 3.0 - t * 0.42, v * 1.15)).g;
                half rB = SAMPLE_TEXTURE2D(_CausticMask, sampler_CausticMask, float2(u * 5.0 + t * 0.26, v * 1.65 + 0.35)).g;
                float flow = rA * 0.60 + rB * 0.40;

                // Soft feathered top/bottom edges + subtle horizontal current lines
                float vertMask = pow(saturate(sin(v * PI)), 1.55);
                float centerStream = exp(-pow((v - 0.52) * 5.2, 2.0)) * (0.45 + 0.65 * flow);

                // Gently thin out directly over center torso so Xingqiu's outfit stays crisp & readable
                float3 n = normalize(i.normalWS);
                float3 view = normalize(GetWorldSpaceViewDir(i.worldPos));
                float rim = pow(1.0 - saturate(abs(dot(n, view))), 1.35);
                float torsoClear = lerp(0.52, 1.15, rim);

                float dissolveMask = 1.0 - smoothstep(0.0, 0.85, _Dissolve);
                float energy = (vertMask * (0.22 + flow * 0.48) + centerStream * 0.52) * torsoClear * _Reveal * dissolveMask * _Visibility * _Intensity * i.color.a;

                half3 col = lerp(_RimColor.rgb * 1.4, _MidColor.rgb, saturate(0.35 + flow * 0.65));
                col = lerp(col, _CoreColor.rgb, saturate(centerStream * 0.55 + _Flash * 0.45));
                float alpha = saturate(energy * 0.48);
                return half4(col * energy * 0.82, alpha);
            }

            half4 EvaluateRippleWakeDroplet(Varyings i)
            {
                // _SubMode: 0 = Sword Orbital Wake Arc, 1 = Expanding Hydro Ripple Ring, 2 = Water Droplet, 3 = Volley Sword-Bolt
                if (_SubMode < 0.5)
                {
                    // Short tapering cyan wake trailing behind each sword (u: 0 tail -> 1 sword head)
                    float u = i.uv.x;
                    float v = i.uv.y;
                    half n = SAMPLE_TEXTURE2D(_CausticMask, sampler_CausticMask, float2(u * 2.0 - _Phase * 1.8, v)).g;
                    float along = pow(saturate(u), 1.5) * (1.0 - smoothstep(0.92, 1.0, u));
                    float across = pow(saturate(sin(v * PI)), 1.65);
                    float energy = along * across * (0.45 + 0.75 * n) * _Visibility * _Intensity * i.color.a;
                    half3 col = lerp(_MidColor.rgb, _CoreColor.rgb, saturate(u * 0.7 + _Flash * 0.5));
                    return half4(col * energy * 0.75, saturate(energy * 0.38));
                }
                else if (_SubMode < 1.5)
                {
                    // Expanding Hydro Ripple Ring (Enter burst & Volley impact splash)
                    half ring = SAMPLE_TEXTURE2D(_FlareMask, sampler_FlareMask, i.uv).a;
                    half n = SAMPLE_TEXTURE2D(_CausticMask, sampler_CausticMask, i.uv * 2.0 + float2(_Phase * 0.6, -_Phase * 0.4)).g;
                    float energy = ring * (0.68 + 0.48 * n) * _Visibility * _Intensity * i.color.a;
                    half3 col = lerp(_MidColor.rgb, _CoreColor.rgb, saturate(ring * 0.72 + _Flash * 0.4));
                    return half4(col * energy, saturate(energy * 0.42));
                }
                else if (_SubMode < 2.5)
                {
                    // Specular Water Droplet sparkle
                    half bead = SAMPLE_TEXTURE2D(_FlareMask, sampler_FlareMask, i.uv).b;
                    float energy = bead * _Visibility * _Intensity * i.color.a;
                    half3 col = lerp(_MidColor.rgb, _CoreColor.rgb * 1.1, smoothstep(0.28, 0.78, bead));
                    return half4(col * energy, saturate(bead * 0.58 * _Visibility * i.color.a));
                }
                else
                {
                    // High-speed Hydro Volley Sword-Bolt flying into enemy target (u: 0 tail -> 1 sharp tip)
                    float u = i.uv.x;
                    float v = i.uv.y;
                    float distFromSpine = abs(v - 0.5) * 2.0;
                    // Sleek needle silhouette: sharp tip at u=1, long fading hydro streak tail to u=0
                    float taper = lerp(0.18, 1.0, smoothstep(0.0, 0.72, u)) * (1.0 - smoothstep(0.74, 1.0, u));
                    float blade = 1.0 - smoothstep(taper * 0.45, max(0.02, taper), distFromSpine);
                    float spine = 1.0 - smoothstep(0.02, max(0.04, taper * 0.42), distFromSpine);
                    half flow = SAMPLE_TEXTURE2D(_CausticMask, sampler_CausticMask, float2(u * 2.2 - _Phase * 4.5, v)).r;
                    float energy = (blade * (0.65 + 0.55 * flow) + spine * 1.15) * smoothstep(0.0, 0.16, u) * _Visibility * i.color.a;
                    half3 col = lerp(_RimColor.rgb, _MidColor.rgb, saturate(blade * 0.85));
                    col = lerp(col, _CoreColor.rgb * 1.18, saturate(spine * 0.92 + 0.25));
                    return half4(col * energy, saturate(blade * 0.72 * _Visibility * i.color.a));
                }
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (_Visibility <= 0.001) discard;
                if (_Mode < 0.5) return EvaluateHydroSword(i);
                if (_Mode < 1.5) return EvaluateSwordHalo(i);
                if (_Mode < 2.5) return EvaluateMedallionFlare(i);
                if (_Mode < 3.5) return EvaluateWaterVeilRing(i);
                return EvaluateRippleWakeDroplet(i);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

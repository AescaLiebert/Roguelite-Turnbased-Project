Shader "Fighting Allstar/Artifact Aura"
{
    Properties
    {
        _Tint ("Artifact color", Color) = (1,1,1,1)
        _Set ("Artifact set", Float) = 0
        _Height ("Actor height", Float) = 2
        _Radius ("Actor radius", Float) = 0.5
        _AgeAndPulse ("Age and activation pulse", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        ZWrite Off
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma editor_sync_compilation
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint, _AgeAndPulse;
                float _Set, _Height, _Radius;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float opacity : TEXCOORD1;
                float kind : TEXCOORD2;
            };

            Varyings vert(float3 corner : POSITION)
            {
                Varyings o;
                float id = corner.z;
                float age = _AgeAndPulse.x;
                float pulse = _AgeAndPulse.y;
                float side = frac(id * .5) * 4 - 1;
                float seed = frac(id * .618034);
                float phase = frac(seed + age * (.54 + .22 * frac(id * .37)));
                float swing = sin(phase * 5 + id * 2);
                float2 size;
                float x, y, tilt;
                if (id < 2)
                {
                    // Soft tapered wisps follow the outer edges of the lower body.
                    o.kind = -1;
                    o.opacity = .35 + .34 * pulse + .055 * sin(age * 3 + id * 2);
                    x = 1.01 + .055 * sin(age * 3 + id);
                    y = .24 + .055 * pulse;
                    size = float2(.105, .23 + .055 * pulse);
                    tilt = -.07;
                }
                else
                {
                    // Stagger the colored motifs and fine four-point glints on either side.
                    o.kind = id < 8 ? _Set : 3;
                    o.opacity = saturate(sin(phase * PI) * 1.25) * (.78 + .22 * pulse);
                    x = .93 + .37 * frac(id * .293) + .105 * swing + pulse * .12;
                    y = .055 + phase * (.44 + .16 * seed) + pulse * .06;
                    size = id >= 8 ? float2(.024,.041) :
                           _Set < .5 ? float2(.028,.085) :
                           _Set < 1.5 ? float2(.045,.057) : float2(.037,.062);
                    size *= (.75 + .36 * seed + .36 * pulse) * (.6 + .4 * o.opacity);
                    tilt = id >= 8 ? 0 : _Set < .5 ? .24 + .16 * swing :
                           _Set < 1.5 ? 0 : .58 * swing;
                }

                float3 center = TransformObjectToWorld(float3(0,0,0)) + float3(0, y * _Height, 0);
                float3 view = TransformWorldToView(center);
                float2 delta = corner.xy * size * _Height;
                delta.x += tilt * delta.y;
                view.xy += float2(side * (x * _Radius + delta.x), delta.y);
                view.z += 1.12 * _Radius;
                o.positionCS = mul(UNITY_MATRIX_P, float4(view, 1));
                o.uv = corner.xy;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv;
                float2 a = abs(p);
                float halo = saturate(1 - dot(p,p));
                halo *= halo;
                if (i.kind < 0)
                {
                    float bend = p.x - .24 * sin(4 * p.y - _AgeAndPulse.x * 3);
                    float wisp = exp2(-12 * bend * bend) * (1 - a.y);
                    return half4(_Tint.rgb, _Tint.a * i.opacity * (.4 * halo + .68 * wisp));
                }

                // Crimson sliver, hollow gold lozenge, folded leaf, or pinprick glint.
                float d;
                if (i.kind < .5)
                    d = abs(p.x + .19 * p.y * p.y) * 1.65 + a.y * .93 - .74;
                else if (i.kind < 1.5)
                    d = abs(a.x + a.y - .51) - .13;
                else if (i.kind < 2.5)
                    d = abs(p.x - .24 * p.y * p.y) * 1.55 + p.y * p.y - .65;
                else
                    d = a.x + a.y + 5 * a.x * a.y - .76;

                float aa = max(fwidth(d) * .55, .025);
                float core = 1 - smoothstep(-aa, aa, d);
                float gleam = i.kind > 2.5 ? .85 : .5 * saturate(1 - 4 * a.x - a.y);
                float3 color = lerp(_Tint.rgb, 1, gleam * core);
                return half4(color, _Tint.a * i.opacity * saturate(core + halo * .47));
            }
            ENDHLSL
        }
    }
}

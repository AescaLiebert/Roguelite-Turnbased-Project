Shader "Fighting Allstar/Rage Art/Flame"
{
    Properties
    {
        _RageAge ("Loop and entrance clocks", Vector) = (0,0,0,0)
        _Height ("Height", Float) = 3
        _Width ("Half width relative to height", Float) = .25
    }
    SubShader
    {
        Tags { "Queue"="Transparent+4" "RenderType"="Transparent" "DisableBatching"="True" }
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
                float4 _RageAge;
                float _Height, _Width;
            CBUFFER_END

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 data : TEXCOORD1;
            };

            // Smooth value noise advected up the silhouette and along the expanding strokes.
            float hash(float2 p)
            {
                float3 q = frac(p.xyx * .1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }
            float noise2(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(hash(cell), hash(cell+float2(1,0)), f.x),
                            lerp(hash(cell+float2(0,1)), hash(cell+1), f.x), f.y);
            }

            Varyings vert(float3 v : POSITION)
            {
                Varyings o;
                float id = v.z;
                float time = _RageAge.x;
                float entry = _RageAge.y;
                float3 view = TransformWorldToView(TransformObjectToWorld(float3(0,0,0)));
                float2 xy;
                float opacity;
                if (id < 4)
                {
                    // Successive torn rings start at the sternum, skew apart, then race past the body.
                    float t = saturate((entry - id*.041) / .54);
                    float angle = v.x * (5.85 - .33 * id) + id*2.26 + t*(id < 2 ? 2.7 : -2.2);
                    float2 ray = float2(cos(angle), sin(angle));
                    float radius = .15 + .94*t + .68*t*t*t;
                    radius *= 1 + .052*sin(angle*3 + id*3.4) + .013*sin(angle*7 - 2*t);
                    float taper = saturate(sin(v.x*PI)*2);
                    float width = (.021 + .012*sin(3*angle+id)) * taper;
                    xy = ray * (radius + width*v.y);
                    xy.x += xy.y * (.18 * sin(id*2.7)) - .06 * t;
                    xy.y += .055 - .07 * id * t;
                    opacity = smoothstep(0,.064,t) * (1-smoothstep(.57,1,t)) * taper;
                    if (t >= 1 || t <= 0) xy = 0;
                    o.uv = v.xy;
                    // Let the leading arc curl across the torso before breaking free.
                    view.z += _Height * (id < 1 ? _Width + .065 : .08);
                }
                else
                {
                    float side = frac(id*.5)*4 - 1;
                    float seed = frac(id*.618034);
                    float phase = frac(seed + time*(.68+.52*frac(id*.39)));
                    float pulse = 1 - smoothstep(.04,.52,entry);
                    float drift = sin(phase*6 + id*2.3 + time*2);
                    float2 uv = float2(v.x*2-1,v.y);
                    float ember = step(17.5,id);
                    float2 dims = lerp(float2(.073,.132),float2(.014,.029),ember);
                    dims *= (.73+.49*frac(id*.47)) * (1+.5*pulse);
                    float2 delta = uv*dims;
                    delta.x += delta.y * (.28 + .33*drift);
                    float spread = -.014 + phase * .071 + pulse*(.014+.09*phase*phase);
                    xy.x = side*(_Width + spread + .026*drift + delta.x);
                    xy.y = -.60 + .8*frac(id*.319) + .42*phase + delta.y;
                    opacity = sin(phase*PI) * (.72+.28*pulse);
                    o.uv = uv;
                    view.z += _Height * (_Width + .035);
                }
                view.xy += xy * _Height;
                o.pos = mul(UNITY_MATRIX_P,float4(view,1));
                o.data = float3(id,opacity,time);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv;
                float id = i.data.x;
                float t = i.data.z;
                float opacity = i.data.y;
                float3 ink = float3(.036,.0004,.008);
                float3 ruby = float3(.87,.001,.059);
                float3 hot = float3(1,.094,.22);
                if (id < 4)
                {
                    float flow = p.x*22 + 8*id - t*4;
                    float n = noise2(float2(flow,p.y*1.4));
                    float grain = noise2(float2(flow*1.75,p.y*4));
                    float y = p.y + (n-.5)*.53;
                    float edge = 1-smoothstep(.45,.97,abs(y));
                    float cut = smoothstep(.28,.63,n*.74 + grain*.43);
                    float filament = 1-smoothstep(.02,.15,abs(y+.53));
                    float3 color = lerp(ink,ruby,smoothstep(-.47,.33,y+grain-.5));
                    color = lerp(color,hot,filament * (.35+.65*n));
                    return half4(color,opacity * saturate(edge * cut + filament*.55));
                }

                if (id >= 18)
                {
                    float d = abs(p.x)*1.8 + abs(p.y);
                    return half4(lerp(hot,ruby,saturate(d)), opacity * (1-smoothstep(.1,.87,d)));
                }
                float2 q = p*float2(1.7,2.5) + float2(id*4,-t*3.7);
                float n = noise2(q);
                float detail = noise2(q*2.36 + n*1.7);
                p.x += (n-.5)*.64;
                float r = dot(p,p) + (detail-.52)*.52;
                float plume = (1-smoothstep(.08,.92,r)) * (1-smoothstep(.58,1,abs(i.uv.x)));
                float flicker = smoothstep(.29,.8,detail*.55+n*.45);
                float3 color = lerp(ink, ruby, flicker*flicker);
                return half4(color, opacity * plume * (.38+.62*flicker));
            }
            ENDHLSL
        }
    }
}

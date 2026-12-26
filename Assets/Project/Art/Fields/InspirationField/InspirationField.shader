Shader "FightingAllstar/Inspiration Field"
{
    Properties
    {
        _Glove("Glove • line, fill, halo", 2D) = "black" {}
        _Fire("Flame • layers and noise", 2D) = "black" {}
        _Age("Seconds from impact", Float) = 1
        _Exit("Extinguish", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Glove); SAMPLER(sampler_Glove);
            TEXTURE2D(_Fire); SAMPLER(sampler_Fire);
            CBUFFER_START(UnityPerMaterial)
                float _Age, _Exit;
            CBUFFER_END

            // A single mesh contains the floor followed by polar anchors for each family of quads.
            struct Vertex
            {
                float3 pos : POSITION;
                float2 uv : TEXCOORD0;
                float2 familySeed : TEXCOORD1;
            };
            struct Pixel
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 familySeed : TEXCOORD1;
                float2 life : TEXCOORD2;
            };

            Pixel vert(Vertex v)
            {
                Pixel o = (Pixel)0;
                o.uv = v.uv;
                o.familySeed = v.familySeed;
                float kind = v.familySeed.x;
                if (kind < .5)
                {
                    o.pos = TransformObjectToHClip(v.pos);
                    // The turn camera orbits 180 degrees. Keep the thumb up from either side.
                    float3 right = UNITY_MATRIX_I_V._m00_m10_m20;
                    o.life = normalize(float2(dot(right,TransformObjectToWorldDir(float3(1,0,0))),
                                              dot(right,TransformObjectToWorldDir(float3(0,0,1)))));
                    return o;
                }

                float seed = v.familySeed.y;
                float b = frac(seed * 73.17);
                float c = frac(seed * 37.41);
                float2 q = v.uv - .5;
                float3 anchor = v.pos;
                float t = _Age;
                float2 offset;
                float intensity;
                float age;
                if (kind < 2.5) // Billowing impact crown and individual rekindling flames
                {
                    bool burst = kind < 1.5;
                    age = burst ? saturate((t - .085 * b) / (.39 + .2 * seed)) :
                        frac(t * (.32 + .24 * b) + seed * 7.0);
                    float grow = smoothstep(0, .32, age);
                    float wane = smoothstep(.37, 1, age);
                    intensity = grow * (1 - wane);
                    float radius = lerp(.09, .62 + .34*c, 1 - (1-age)*(1-age));
                    if (!burst)
                    {
                        intensity *= smoothstep(.4, .8, t) * (1 - smoothstep(.65, 1, b));
                        radius = .86 + .115 * c;
                    }
                    anchor *= radius;
                    float size = (burst ? 2.55 : .79) * (.48 + .68 * seed);
                    offset = float2(q.x * ((burst ? 1.23 : .76) - .41 * wane), (v.uv.y - .1) * (.61 + .68*c - .24*wane));
                    offset.x += v.uv.y * v.uv.y * (.23 * sin(t * 9 + b * 24) + (burst ? .72 : .18) * anchor.x);
                    offset *= size * grow * (1 - .63 * wane) * (1 - _Exit);
                    anchor.y += size * wane * .38;
                    o.uv.x = c < .5 ? 1 - v.uv.x : v.uv.x;
                }
                else // Sparks, a first volley of long gold streaks and tumbling cinders
                {
                    bool spark = kind < 3.5;
                    bool streak = kind > 3.5 && kind < 4.5;
                    age = spark ? frac(t * (.42 + .53 * c) + seed * 5) :
                        saturate((t - .05 - .1 * b) / (streak ? .24 : .39 + c * .23));
                    intensity = smoothstep(0, .14, age) * (1 - smoothstep(.48, 1, age));
                    if (spark)
                    {
                        anchor *= .19 + .8 * b;
                        anchor.x += .038 * sin(t * 2 + seed * 42);
                        anchor.y = age * (.42 + 1.55 * seed + _Exit);
                        intensity *= smoothstep(.1, .42, t) * (.72 + .28 * sin(t*12 + seed*50));
                        offset = q * float2(.084, .15) * (.31 + c);
                        offset.x += offset.y * sin(t * 3 + 24*b) * .63;
                    }
                    else
                    {
                        anchor *= .15 + (.56 + .43 * seed) * age;
                        anchor.y = (streak ? .05 : .85 + seed) * (4 * age * (1 - age));
                        if (streak)
                        {
                            anchor += v.pos * q.y * .41 * intensity;
                            anchor.xz += float2(-v.pos.z, v.pos.x) * q.x * .035;
                            offset = 0;
                        }
                        else
                        {
                            float angle = seed * 30 + age * 11;
                            offset = mul(float2x2(cos(angle), -sin(angle), sin(angle), cos(angle)), q)
                                * (.08 + .32 * b) * intensity;
                        }
                    }
                }
                o.life = float2(age, intensity * (1 - _Exit));
                float3 ws = TransformObjectToWorld(anchor);
                ws += UNITY_MATRIX_I_V._m00_m10_m20 * offset.x + UNITY_MATRIX_I_V._m01_m11_m21 * offset.y;
                o.pos = TransformWorldToHClip(ws);
                return o;
            }

            float band(float d, float width)
            {
                return saturate(1 - abs(d) / width);
            }

            half4 floorLight(float2 p, float2 right)
            {
                float r = length(p);
                float a = atan2(p.y, p.x + .00001);
                float t = _Age;
                float pulse = .5 + .5 * sin(t*3.8 - r*5);
                float2 drift = float2(.14, -.1) * t;
                float n = SAMPLE_TEXTURE2D(_Fire, sampler_Fire, p*.69 + drift).a;
                float grain = SAMPLE_TEXTURE2D(_Fire, sampler_Fire, p*2.2 - drift).a;
                float heat = .69*n + .31*grain;
                float wave = 1.1 * (1 - pow(1 - saturate(t / .43), 2));
                float reveal = smoothstep(-.15, .04, wave - r + heat*.09);
                float burn = saturate((1.23 - r - 1.62*_Exit + .48*(heat-.5)) * 5);
                float flash = (1 - smoothstep(.045, .245, t)) * saturate(1 - r*1.65);
                float front = r - wave + (heat - .5)*.14;
                float surge = (band(front,.042) + .53*band(front,.17)) * (1-smoothstep(.24,.46,t));
                float blast = (1 - smoothstep(.18,.62,t)) * reveal;
                float rays = pow(saturate(.5+.5*sin(24*a + sin(11*a)*5)), 10);
                blast *= .57 + .6 * heat + rays * .6;

                float2 uv = .5 + float2(dot(p,right), dot(p,float2(-right.y,right.x)))*float2(.89,.68);
                float3 mark = SAMPLE_TEXTURE2D(_Glove,sampler_Glove,uv).rgb;
                float engraving = mark.r * (.68 + .22*pulse + .25*grain);
                float glow = mark.b * (.74 + .23*pulse);
                float center = saturate(1 - r);
                float wash = (.16 + .37*center + .16*n) * (1-smoothstep(.87,1.015,r));
                float opacity = wash + mark.g*.16 + engraving*.62;
                float3 color = float3(.57,.041,.035)*wash + float3(.39,.061,.011)*mark.g*.48;
                color += float3(.34,.066,.01)*glow + float3(.96,.51,.087)*engraving;
                color += float3(.32,.053,.008)*center*center*(.7 + pulse*.3);
                // Split gold perimeter with tapered, hooked points and a drifting red flame bed.
                float u = frac(a * (8 / TWO_PI) + .5);
                float hook = abs(u-.5);
                float tip = .097 * saturate(1 - hook*14);
                float edge = r - .969;
                float outerD = edge - tip;
                float innerD = edge + .058 - tip*1.57 + hook*.24;
                float outer = band(outerD, max(.009 + .005*sin(a*19+t*3), 1.18*fwidth(outerD)));
                float inner = band(innerD, max(.008, 1.1*fwidth(innerD))) * saturate(1-hook*4);
                float dash = smoothstep(.34,.62,heat + .14*sin(a*17 - 2*t));
                float rim = band(edge + .035 - (heat-.5)*.23, .093) * dash;
                float gild = (outer * (.47 + .53*dash) + inner) * (1 - smoothstep(.35,.5,hook));
                float halo = band(edge, .14) * (.09 + .27*dash);
                color += float3(1,.24,.065)*(rim*.72 + halo) + float3(1,.52,.049)*gild;
                opacity += rim*.46 + gild*.78;
                float strength = reveal * burn;
                color = (color + float3(.61,.24,.035)*blast) * strength;
                color += (float3(1,.7,.08)*surge + float3(2,1.64,.72)*flash) * (1-_Exit);
                return half4(color, saturate((opacity + blast*.36)*strength + surge*.45*(1-_Exit)));
            }

            half4 frag(Pixel i) : SV_Target
            {
                float kind = i.familySeed.x;
                if (kind < .5) return floorLight((i.uv - .5)*2.4, i.life);
                float seed = i.familySeed.y;
                float2 q = abs(i.uv*2-1);
                float visibility = i.life.y;
                if (kind < 2.5)
                {
                    float2 uv = i.uv;
                    float n = SAMPLE_TEXTURE2D(_Fire,sampler_Fire,uv*.43 + float2(seed,-_Age*.84)).a;
                    float burst = 1 - step(1.5,kind);
                    float erosion = smoothstep(.36,.93,i.life.x);
                    uv.x += (n-.5)*(.22 + .49*burst)*uv.y;
                    uv.y += (n-.5)*.55*burst*uv.y;
                    float inside = step(.002,min(uv.x,uv.y)) * step(max(uv.x,uv.y),.998);
                    float3 mask = SAMPLE_TEXTURE2D(_Fire,sampler_Fire,uv).rgb;
                    mask *= inside * smoothstep(erosion*.59,erosion*.59+.12,n);
                    float heat = mask.g + mask.b*.8;
                    float3 fire = mask.r * float3(1,.19,.02) + heat*float3(.3,.56,.09) + mask.b*float3(.1,.2,.36);
                    fire += burst * mask.r * float3(.3,.51,.023) * (1-erosion);
                    float halo = saturate(1 - dot(q,q));
                    fire += float3(.64,.14,.025)*halo*halo;
                    return half4(fire,mask.r*.94)*visibility;
                }
                if (kind < 4.5)
                {
                    float core = saturate((1 - q.x - q.y) * 2.8);
                    float haze = saturate(1 - length(q)) * .49;
                    return half4(float3(1,.57 + seed*.31,.23)*core + float3(1,.24,.01)*haze,core*.7)*visibility;
                }
                float rock = 1 - smoothstep(.86,.96, max(q.x+.37*q.y, q.y+.38*q.x));
                return half4(lerp(float3(.29,.047,.015),float3(1,.31,.018),smoothstep(.5,.9,i.uv.y)),1)*rock*visibility;
            }
            ENDHLSL
        }
    }
}

Shader "Hidden/FightingAllstar/MainMenuMultiplyToAlpha"
{
    Properties
    {
        _MainTex ("Source Texture", 2D) = "white" {}
        _Tint ("Speckle Tint", Color) = (0.04, 0.04, 0.06, 0.55)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            fixed4 _Tint;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
                // Convert Figma mix-blend-multiply (white = transparent, dark = visible) into straight alpha.
                fixed lum = dot(c.rgb, fixed3(0.299, 0.587, 0.114));
                fixed darkness = saturate((1.0 - lum) * 2.2) * c.a;
                return fixed4(_Tint.rgb, darkness * _Tint.a);
            }
            ENDCG
        }
    }
}

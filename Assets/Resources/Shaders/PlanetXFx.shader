// Unlit transparent effects: steam, glows, engine flame, selection rings.
Shader "PlanetX/Fx"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Soft ("Soft disc (0 = solid)", Float) = 1
        _Dst ("Destination blend (1 = additive, 10 = alpha)", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend SrcAlpha [_Dst]
            ZWrite Off
            Cull Off
            Offset -2, -2

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Soft;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float d = saturate(1 - length(i.uv - 0.5) * 2);
                fixed4 c = i.color;
                c.a *= lerp(1, d * d, _Soft);
                return c;
            }
            ENDCG
        }
    }
}

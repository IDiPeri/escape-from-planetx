// The night sky. Only reflections see it: the camera looks down and clears to a plain colour.
Shader "PlanetX/Sky"
{
    Properties
    {
        _Zenith ("Overhead", Color) = (0.10,0.14,0.24,1)
        _Horizon ("Horizon", Color) = (0.42,0.52,0.64,1)
        _Below ("Below", Color) = (0.10,0.12,0.15,1)
        _SunColor ("Glow around the sun", Color) = (0.88,0.92,1,1)
        _SunDirection ("Towards the sun", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Zenith, _Horizon, _Below, _SunColor;
            float4 _SunDirection;

            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            v2f vert (float4 vertex : POSITION)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(vertex);
                o.dir = vertex.xyz;
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 c = lerp(_Horizon.rgb, _Zenith.rgb, pow(saturate(d.y), 0.45));
                c = lerp(c, _Below.rgb, smoothstep(0.02, -0.15, d.y));
                float sun = saturate(dot(d, normalize(_SunDirection.xyz)));
                c += _SunColor.rgb * (pow(sun, 24) * 0.5 + pow(sun, 400) * 3);
                return half4(c, 1);
            }
            ENDCG
        }
    }
}

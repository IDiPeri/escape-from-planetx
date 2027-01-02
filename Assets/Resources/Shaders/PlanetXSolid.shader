// Vertex-coloured, flat-shaded surfaces for structures, units and plants.
// Vertex alpha 1 = normal, 0 = fully self-lit. Self-lit parts are brighter than white, which makes them bloom.
Shader "PlanetX/Solid"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Glow ("Glow", Float) = 1
        _Brightness ("Brightness of self-lit parts", Float) = 2.2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Lambert fullforwardshadows addshadow
        #pragma target 3.0
        #include "PlanetXExplored.cginc"

        fixed4 _Color;
        float _Glow, _Brightness;

        struct Input
        {
            float4 color : COLOR;
            float3 worldPos;
        };

        void surf (Input IN, inout SurfaceOutput o)
        {
            float3 c = GammaToLinearSpace(IN.color.rgb) * _Color.rgb * ExploredLight(IN.worldPos);
            o.Albedo = c * IN.color.a;
            o.Emission = c * (1 - IN.color.a) * _Glow * _Brightness;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

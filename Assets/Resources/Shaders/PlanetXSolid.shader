// Vertex-coloured, flat-shaded surfaces for everything solid.
// Vertex alpha 1 = normal, 0 = fully self-lit. Ground that has not been explored yet is darkened.
Shader "PlanetX/Solid"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Glow ("Glow", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Lambert addshadow
        #pragma target 3.0

        sampler2D _PXFog;   // set globally by WorldView
        float _PXExtent;
        fixed4 _Color;
        float _Glow;

        struct Input
        {
            float4 color : COLOR;
            float3 worldPos;
        };

        void surf (Input IN, inout SurfaceOutput o)
        {
            float explored = tex2D(_PXFog, IN.worldPos.xz / max(_PXExtent, 1)).r;
            float light = lerp(0.16, 1, explored);
            float3 c = IN.color.rgb * _Color.rgb * light;
            o.Albedo = c * IN.color.a;
            o.Emission = c * (1 - IN.color.a) * _Glow;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

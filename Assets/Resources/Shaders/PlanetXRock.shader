// Rocks, cliffs, vents and ore. Textured from world space, so the meshes need no UVs. Drawn with GPU instancing.
// Vertex colour = tint, vertex alpha = baked ambient occlusion. Dust settles on faces that look up.
Shader "PlanetX/Rock"
{
    Properties
    {
        _SurfaceAlbedo ("Colour and height", 2DArray) = "" {}
        _SurfaceDetail ("Normal, occlusion, roughness", 2DArray) = "" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _DustColor ("Dust", Color) = (0.32,0.39,0.47,1)
        _Dust ("Dust on top", Range(0,1)) = 0.55
        _Scale ("Texture scale", Range(0.2,5)) = 1.6
        _Bump ("Normal map strength", Range(0,3)) = 1.2
        _Gloss ("Extra smoothness", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Planet vertex:vert fullforwardshadows addshadow exclude_path:deferred nolightmap nodynlightmap nometa nofog
        #pragma multi_compile_instancing
        #pragma target 3.5
        #pragma require 2darray
        #include "PlanetXSurface.cginc"

        fixed4 _Color, _DustColor;
        float _Dust, _Scale, _Bump, _Gloss;

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
            float4 tint : COLOR;
            float tone;
        };

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            // No two rocks have quite the same shade.
            float3 at = unity_ObjectToWorld._m03_m13_m23;
            o.tone = 0.84 + 0.32 * frac(sin(dot(at.xz, float2(12.9898, 78.233))) * 43758.5453);
        }

        void surf (Input IN, inout SurfaceOutputPlanet o)
        {
            float3 pos = IN.worldPos, normal = normalize(IN.worldNormal);
            SurfaceLayer s = SampleTriplanar(pos * _Scale / METRES_PER_TILE, normal, LAYER_ROCK);
            s.colour *= _Color.rgb * GammaToLinearSpace(IN.tint.rgb) * IN.tone;
            float up = normalize(normal + s.bend * _Bump).y;
            float dust = smoothstep(0.62, 0.92, up + (s.height - 0.5) * 0.25) * _Dust;
            s.colour = lerp(s.colour, _DustColor.rgb, dust);
            float smoothness = saturate((1 - s.roughness) * (1 - dust * 0.6) + _Gloss * (1 - dust));
            Finish(o, s, s.colour, normal, _Bump * (1 - dust * 0.5), smoothness, IN.tint.a, pos);
        }
        ENDCG
    }
    Fallback "Diffuse"
}

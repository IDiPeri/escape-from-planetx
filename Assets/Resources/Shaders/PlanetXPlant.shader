// Trees and shrubs from Tools/Blender/plant_assets.py. Light shines through the leaves, and the wind moves them a little.
// Vertex colour: R = leaf or bark, G = a random number per leaf, B = how far the wind moves it, A = ambient occlusion.
Shader "PlanetX/Plant"
{
    Properties
    {
        _SurfaceAlbedo ("Colour and height", 2DArray) = "" {}
        _SurfaceDetail ("Normal, occlusion, roughness", 2DArray) = "" {}
        _LeafColor ("Leaf", Color) = (0.36,0.09,0.15,1)
        _LeafDark ("Dark leaf", Color) = (0.25,0.06,0.11,1)
        _BarkColor ("Bark", Color) = (0.17,0.10,0.12,1)
        _Bump ("Normal map strength", Range(0,3)) = 1
        _Through ("Light shining through leaves", Range(0,2)) = 0.9
        _Wind ("Wind (m)", Range(0,0.3)) = 0.05
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Plant vertex:vert fullforwardshadows addshadow exclude_path:deferred nolightmap nodynlightmap nometa nofog
        #pragma multi_compile_instancing
        #pragma target 3.5
        #pragma require 2darray
        #include "PlanetXSurface.cginc"

        fixed4 _LeafColor, _LeafDark, _BarkColor;
        float _Bump, _Through, _Wind;

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
            float4 tint : COLOR;
            float2 leafUv;
            float plant;
        };

        // Alpha carries how much light the surface lets through.
        half4 LightingPlant(SurfaceOutputPlanet s, float3 viewDir, UnityGI gi)
        {
            half4 c = LightingPlanet(s, viewDir, gi);
            float behind = saturate(dot(-s.Bumped, gi.light.dir) * 0.6 + 0.4);
            float towards = pow(saturate(dot(viewDir, -gi.light.dir)), 3);
            c.rgb += s.Albedo * gi.light.color * (s.Alpha * behind * (0.35 + towards));
            return c;
        }

        void LightingPlant_GI(SurfaceOutputPlanet s, UnityGIInput data, inout UnityGI gi)
        {
            LightingPlanet_GI(s, data, gi);
        }

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            float3 root = unity_ObjectToWorld._m03_m13_m23, at = mul(unity_ObjectToWorld, v.vertex).xyz;
            float gust = sin(_Time.y * 0.9 + root.x * 0.11 + root.z * 0.07);
            float3 move = float3(gust + 0.5 * sin(_Time.y * 2.3 + at.x * 1.7), 0.4 * sin(_Time.y * 3.1 + v.color.g * 40), 0.6 * sin(_Time.y * 1.7 + at.z * 1.3 + root.x));
            at += move * (_Wind * v.color.b);
            v.vertex = mul(unity_WorldToObject, float4(at, 1));
            o.leafUv = v.texcoord.xy;
            o.plant = frac(sin(dot(root.xz, float2(12.9898, 78.233))) * 43758.5453);
        }

        void surf (Input IN, inout SurfaceOutputPlanet o)
        {
            float3 normal = normalize(IN.worldNormal);
            float isLeaf = step(0.5, IN.tint.r);
            // Directions on the surface in which the texture coordinates grow; the meshes carry no tangents.
            float3 px = ddx(IN.worldPos), py = ddy(IN.worldPos);
            float2 ux = ddx(IN.leafUv), uy = ddy(IN.leafUv);
            float turn = ux.x * uy.y - uy.x * ux.y < 0 ? -1 : 1;
            float3 u = (px * uy.y - py * ux.y) * turn, v = (py * ux.x - px * uy.x) * turn;
            u /= max(length(u), 1e-7);
            v /= max(length(v), 1e-7);
            float2 uv = isLeaf > 0.5 ? IN.leafUv : IN.leafUv * float2(1, 1.3);
            SurfaceLayer s = SampleLayer(uv, isLeaf, u, v);

            float3 leaf = lerp(_LeafDark.rgb, _LeafColor.rgb, saturate(IN.tint.g * 0.8 + IN.plant * 0.5 - 0.1));
            leaf *= 0.8 + 0.5 * frac(IN.tint.g * 7.3);
            leaf = lerp(leaf, leaf.rrg * float3(1.1, 0.55, 0.8), 0.35 * step(0.86, IN.tint.g)); // a few withered ones
            float3 colour = (isLeaf > 0.5 ? leaf : _BarkColor.rgb) * s.colour;

            float seen = ExploredLight(IN.worldPos);
            o.Albedo = saturate(colour) * seen;
            o.Specular = unity_ColorSpaceDielectricSpec.rgb * seen;
            o.Bumped = normalize(normal + s.bend * (_Bump * lerp(1, 0.5, isLeaf)));
            o.Smoothness = (1 - s.roughness) * lerp(1, 0.62, isLeaf) * seen;
            o.Occlusion = IN.tint.a * s.occlusion * seen;
            o.Albedo *= lerp(0.45, 1, IN.tint.a); // little light reaches the inside of a crown
            o.Alpha = isLeaf * _Through * IN.tint.a;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

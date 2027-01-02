// Ship, rover, generator, battery and pilot: painted panels, bare metal, rubber, cloth, glass and lamps.
// MachineArt.cs fills the meshes. Vertex colour = tint, alpha = baked ambient occlusion.
// UV = metallic, smoothness, texture layer (-1 for none), light given off. UV2 = how exposed an edge is,
// and how high the part is above the ground (m).
Shader "PlanetX/Machine"
{
    Properties
    {
        _SurfaceAlbedo ("Colour and scratches", 2DArray) = "" {}
        _SurfaceDetail ("Normal, occlusion, roughness", 2DArray) = "" {}
        _SteelColor ("Metal under the paint", Color) = (0.62,0.64,0.66,1)
        _DustColor ("Dust", Color) = (0.38,0.45,0.54,1)
        _Bump ("Normal map strength", Range(0,3)) = 1
        _Wear ("Worn paint", Range(0,1)) = 0.5
        _DustHeight ("Dust reaches up to (m)", Float) = 1.1
        _SootHeight ("Soot reaches up to (m)", Float) = 0
        _Brightness ("Brightness of lamps", Float) = 2.6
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

        #define MACHINE_TILE 2.0 // TILE in Tools/Blender/machine_assets.py

        fixed4 _SteelColor, _DustColor;
        float _Bump, _Wear, _DustHeight, _SootHeight, _Brightness;

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
            float4 tint : COLOR;
            float4 look;
            float4 local;       // xyz position on the model, w exposed edge
            float4 localNormal; // w height of the part above the ground
        };

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.look = v.texcoord;
            o.local = float4(v.vertex.xyz, v.texcoord1.x);
            o.localNormal = float4(v.normal, v.texcoord1.y);
        }

        void surf (Input IN, inout SurfaceOutputPlanet o)
        {
            float3 at = IN.local.xyz, side = normalize(IN.localNormal.xyz), normal = normalize(IN.worldNormal);
            float metallic = IN.look.x, smoothness = IN.look.y, textured = step(-0.5, IN.look.z);
            // The pattern sits on the model, not in the world, so it moves along.
            SurfaceLayer s = SampleTriplanar(at / MACHINE_TILE + 0.13, side, max(0, round(IN.look.z)));
            float scratch = s.height * textured;
            float3 colour = GammaToLinearSpace(IN.tint.rgb) * lerp(1, s.colour, textured);
            smoothness = saturate(smoothness + (0.45 - s.roughness) * 0.9 * textured * step(IN.look.z, 1.5));

            // Paint (layer 0) chips off along edges and scratches, down to the metal.
            float painted = textured * step(IN.look.z, 0.5);
            float chipped = painted * smoothstep(0.55, 0.8, _Wear * (IN.local.w * 0.75 + scratch * 0.9 + (s.roughness - 0.42) * 2));
            colour = lerp(colour, _SteelColor.rgb * s.colour, chipped);
            metallic = lerp(metallic, 1, chipped);
            smoothness = lerp(smoothness, 0.6, chipped);

            // Soot from the engine.
            float patchy = (s.roughness - 0.45) * 2.5;
            float soot = _SootHeight > 0 ? saturate((1 - at.y / _SootHeight) * 1.1 + patchy * 0.5) * 0.75 * textured : 0;
            colour *= 1 - soot * 0.85;
            smoothness *= 1 - soot * 0.6;

            // Dust clings to the lower parts and lies on top of everything.
            float low = saturate(1 - (at.y + IN.localNormal.w) / _DustHeight) * 0.6;
            float lying = smoothstep(0.75, 1, normal.y) * 0.22;
            float dust = saturate(low + lying + patchy * 0.35 * (low + lying)) * (0.25 + 0.75 * textured);
            colour = lerp(colour, _DustColor.rgb, dust);
            metallic *= 1 - dust;
            smoothness *= 1 - dust * 0.75;

            float seen = ExploredLight(IN.worldPos);
            float3 bend = mul((float3x3)unity_ObjectToWorld, s.bend);
            bend /= max(length(unity_ObjectToWorld._m00_m10_m20), 1e-4);
            o.Bumped = normalize(normal + bend * (_Bump * textured));
            o.Specular = lerp(unity_ColorSpaceDielectricSpec.rgb, saturate(colour), metallic) * seen;
            o.Albedo = saturate(colour) * (1 - metallic) * (1 - IN.look.w) * seen;
            o.Smoothness = smoothness * seen;
            o.Occlusion = IN.tint.a * lerp(1, s.occlusion, textured) * seen;
            o.Emission = GammaToLinearSpace(IN.tint.rgb) * (IN.look.w * _Brightness * seen);
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

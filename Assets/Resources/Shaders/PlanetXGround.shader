// The planet's ground. Blends dust, gravel and rock; low ground carries patches of ice that reflect the sky.
// Vertex colour = tint of the dust. UV = weights of cliff, rough ground, gravel and ice.
Shader "PlanetX/Ground"
{
    Properties
    {
        _SurfaceAlbedo ("Colour and height", 2DArray) = "" {}
        _SurfaceDetail ("Normal, occlusion, roughness", 2DArray) = "" {}
        _CliffColor ("Cliff", Color) = (0.27,0.31,0.39,1)
        _RoughColor ("Rough ground", Color) = (0.30,0.34,0.41,1)
        _GravelColor ("Gravel", Color) = (0.58,0.60,0.62,1)
        _IceColor ("Ice", Color) = (0.20,0.29,0.38,1)
        _Bump ("Normal map strength", Range(0,3)) = 1.0
        _IceSmoothness ("Ice smoothness", Range(0,1)) = 0.93
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Planet vertex:vert fullforwardshadows addshadow exclude_path:deferred nolightmap nodynlightmap nometa nofog
        #pragma target 3.5
        #pragma require 2darray
        #include "PlanetXSurface.cginc"

        fixed4 _CliffColor, _RoughColor, _GravelColor, _IceColor;
        float _Bump, _IceSmoothness;

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
            float4 tint : COLOR;
            float4 weights;
        };

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.weights = v.texcoord;
        }

        void surf (Input IN, inout SurfaceOutputPlanet o)
        {
            float3 pos = IN.worldPos, normal = normalize(IN.worldNormal);
            float2 uv = pos.xz / METRES_PER_TILE;
            const float3 x = float3(1, 0, 0), z = float3(0, 0, 1);

            // A second, larger and turned copy hides that the texture repeats.
            SurfaceLayer dust = SampleLayer(uv, LAYER_DUST, x, z);
            float2 turned = float2(uv.x * 0.8 - uv.y * 0.6, uv.x * 0.6 + uv.y * 0.8) * 0.23;
            SurfaceLayer wide = SampleLayer(turned, LAYER_DUST, x * 0.8 + z * 0.6, z * 0.8 - x * 0.6);
            dust.colour *= lerp(1, wide.colour, 0.75);
            dust.bend += wide.bend * 0.6;

            SurfaceLayer gravel = SampleLayer(uv * 0.9, LAYER_GRAVEL, x, z);
            SurfaceLayer rock = SampleTriplanar(pos / METRES_PER_TILE, normal, LAYER_ROCK);

            float wander = (wide.height - 0.5) * 0.7;
            float gravelHere = HeightBlend(saturate(IN.weights.z + wander * 0.5), dust.height, gravel.height);
            float cliffHere = HeightBlend(saturate(IN.weights.x * 1.25 + wander * 0.35), dust.height, rock.height);
            // Rubble: the gravel again, as much larger stones.
            SurfaceLayer rubble = SampleLayer(turned * 1.7, LAYER_GRAVEL, x * 0.8 + z * 0.6, z * 0.8 - x * 0.6);
            float roughHere = HeightBlend(saturate(IN.weights.y * 0.72 + wander * 0.4), dust.height, rubble.height);

            float3 tint = GammaToLinearSpace(IN.tint.rgb);
            dust.colour *= tint;
            gravel.colour *= _GravelColor.rgb * lerp(1, wide.colour, 0.5);
            SurfaceLayer s = BlendLayers(dust, gravel, gravelHere);
            rubble.colour *= _RoughColor.rgb * lerp(1, wide.colour, 0.6);
            s = BlendLayers(s, rubble, roughHere);
            rock.colour *= _CliffColor.rgb * lerp(1, wide.colour, 0.6);
            s = BlendLayers(s, rock, cliffHere);

            // Ice fills the hollows of low ground.
            float ice = smoothstep(0.30, 0.42, IN.weights.w + (0.5 - wide.height) * 0.3 - (dust.height - 0.4) * 0.45) * (1 - gravelHere) * (1 - cliffHere);
            // Fractures run through it, and frost whitens its edge.
            float fracture = 1 - smoothstep(0.45, 0.9, rock.occlusion);
            float3 iceColour = _IceColor.rgb * (0.7 + 0.3 * wide.colour) * (1 + fracture * 1.2) + tint * ice * (1 - ice) * 1.6;
            s.colour = lerp(s.colour, iceColour, ice * 0.85);
            s.bend = lerp(s.bend, rock.bend * 0.07, ice);
            s.occlusion = lerp(s.occlusion, 1, ice);
            float smoothness = lerp((1 - s.roughness) * 0.9, _IceSmoothness, ice);

            Finish(o, s, s.colour, normal, _Bump, smoothness * (1 - ice * fracture * 0.5), IN.tint.a, pos);
            o.Specular *= 1 + ice * 3;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

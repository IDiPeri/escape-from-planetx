// Shared by the ground and rock shaders: PBR lighting, texture layers and the darkness of unexplored ground.
#ifndef PLANETX_SURFACE_INCLUDED
#define PLANETX_SURFACE_INCLUDED

#include "UnityPBSLighting.cginc"
#include "PlanetXExplored.cginc"

// Layers of both texture arrays, in the order Tools/Blender/surface_assets.py stacks them.
#define LAYER_DUST 0
#define LAYER_GRAVEL 1
#define LAYER_ROCK 2
#define METRES_PER_TILE 8.0

UNITY_DECLARE_TEX2DARRAY(_SurfaceAlbedo); // RGB colour around mid grey, A height
UNITY_DECLARE_TEX2DARRAY(_SurfaceDetail); // RG normal, B ambient occlusion, A roughness

struct SurfaceLayer
{
    float3 colour;    // multiply with a tint
    float height;
    float3 bend;      // add to the world normal, then normalise
    float occlusion;
    float roughness;
};

/// One texture layer projected onto the plane spanned by the world directions u and v.
SurfaceLayer SampleLayer(float2 uv, float layer, float3 u, float3 v)
{
    float4 a = UNITY_SAMPLE_TEX2DARRAY(_SurfaceAlbedo, float3(uv, layer));
    float4 d = UNITY_SAMPLE_TEX2DARRAY(_SurfaceDetail, float3(uv, layer));
    float2 n = d.rg * 2 - 1;
    n /= sqrt(max(0.05, 1 - dot(n, n)));
    SurfaceLayer s;
    // The texture averages 0.5 in linear light.
    s.colour = a.rgb * 2;
    s.height = a.a;
    s.bend = n.x * u + n.y * v;
    s.occlusion = d.b;
    s.roughness = d.a;
    return s;
}

SurfaceLayer BlendLayers(SurfaceLayer a, SurfaceLayer b, float t)
{
    a.colour = lerp(a.colour, b.colour, t);
    a.height = lerp(a.height, b.height, t);
    a.bend = lerp(a.bend, b.bend, t);
    a.occlusion = lerp(a.occlusion, b.occlusion, t);
    a.roughness = lerp(a.roughness, b.roughness, t);
    return a;
}

/// Projects a layer from three sides, so steep faces are not stretched.
SurfaceLayer SampleTriplanar(float3 pos, float3 normal, float layer)
{
    float3 w = pow(abs(normal), 5);
    w /= w.x + w.y + w.z;
    SurfaceLayer top = SampleLayer(pos.xz, layer, float3(1, 0, 0), float3(0, 0, 1));
    SurfaceLayer side = SampleLayer(pos.zy, layer, float3(0, 0, 1), float3(0, 1, 0));
    SurfaceLayer front = SampleLayer(pos.xy + 0.37, layer, float3(1, 0, 0), float3(0, 1, 0));
    SurfaceLayer s;
    s.colour = top.colour * w.y + side.colour * w.x + front.colour * w.z;
    s.height = top.height * w.y + side.height * w.x + front.height * w.z;
    s.bend = top.bend * w.y + side.bend * w.x + front.bend * w.z;
    s.occlusion = top.occlusion * w.y + side.occlusion * w.x + front.occlusion * w.z;
    s.roughness = top.roughness * w.y + side.roughness * w.x + front.roughness * w.z;
    return s;
}

/// How much of layer b shows where it has this weight. High spots win first, which gives ragged, natural borders.
float HeightBlend(float weight, float heightA, float heightB)
{
    float a = heightA + (1 - weight) * 2, b = heightB + weight * 2;
    return smoothstep(-0.25, 0.25, b - a);
}

// Writing a bent normal into the usual output needs mesh tangents. This output carries it in world space instead.
struct SurfaceOutputPlanet
{
    fixed3 Albedo;
    float3 Normal;
    half3 Emission;
    half Alpha;
    half3 Specular;
    half Smoothness;
    half Occlusion;
    float3 Bumped;
};

SurfaceOutputStandardSpecular ToStandard(SurfaceOutputPlanet s)
{
    SurfaceOutputStandardSpecular o;
    o.Albedo = s.Albedo;
    o.Specular = s.Specular;
    o.Normal = s.Bumped;
    o.Emission = s.Emission;
    o.Smoothness = s.Smoothness;
    o.Occlusion = s.Occlusion;
    o.Alpha = 1;
    return o;
}

half4 LightingPlanet(SurfaceOutputPlanet s, float3 viewDir, UnityGI gi)
{
    half4 c = LightingStandardSpecular(ToStandard(s), viewDir, gi);
    // Ice would mirror the sun hundreds of times brighter than white and flood the view with bloom.
    return min(c, 1.6);
}

void LightingPlanet_GI(SurfaceOutputPlanet s, UnityGIInput data, inout UnityGI gi)
{
    LightingStandardSpecular_GI(ToStandard(s), data, gi);
}

void Finish(inout SurfaceOutputPlanet o, SurfaceLayer s, float3 colour, float3 normal, float bump, float smoothness, float occlusion, float3 pos)
{
    float seen = ExploredLight(pos);
    o.Albedo = saturate(colour) * seen;
    o.Specular = unity_ColorSpaceDielectricSpec.rgb * seen;
    o.Bumped = normalize(normal + s.bend * bump);
    o.Smoothness = smoothness * seen;
    o.Occlusion = lerp(1, s.occlusion, 0.9) * occlusion * seen;
    o.Alpha = 1;
}
#endif

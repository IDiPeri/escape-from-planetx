// Ground that has not been explored yet is darkened. WorldView sets these globally.
#ifndef PLANETX_EXPLORED_INCLUDED
#define PLANETX_EXPLORED_INCLUDED

sampler2D _PXFog;
float _PXExtent;

float ExploredLight(float3 pos)
{
    return lerp(0.04, 1, tex2Dlod(_PXFog, float4(pos.xz / max(_PXExtent, 1), 0, 0)).r);
}
#endif

// Full-screen effects of SurfaceFx.cs: bloom, volumetric light, and the final mix.
Shader "Hidden/PlanetX/Post"
{
    Properties { _MainTex ("", 2D) = "black" {} }

    CGINCLUDE
    #include "UnityCG.cginc"

    sampler2D _MainTex;
    float4 _MainTex_TexelSize;
    UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

    v2f vert (appdata_img v)
    {
        v2f o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.uv = v.texcoord;
        return o;
    }

    // ---- Bloom ----------------------------------------------------------------------------------------------

    float _Threshold, _Spread;

    /// Keeps what is brighter than the threshold, with a soft start.
    half3 Bright(half3 c)
    {
        float peak = max(c.r, max(c.g, c.b));
        float soft = clamp(peak - _Threshold * 0.5, 0, _Threshold);
        soft = soft * soft / (2 * _Threshold + 1e-4);
        return c * max(soft, peak - _Threshold) / max(peak, 1e-4);
    }

    half3 Box(float2 uv, float2 d)
    {
        return (tex2D(_MainTex, uv + d * float2(-1, -1)).rgb + tex2D(_MainTex, uv + d * float2(1, -1)).rgb
              + tex2D(_MainTex, uv + d * float2(-1, 1)).rgb + tex2D(_MainTex, uv + d).rgb) * 0.25;
    }

    half4 fragBright (v2f i) : SV_Target
    {
        // Weighting by brightness stops single hot pixels from flickering.
        half4 sum = 0;
        for (int n = 0; n < 4; n++)
        {
            float2 o = float2(n & 1 ? 1 : -1, n & 2 ? 1 : -1) * _MainTex_TexelSize.xy;
            half3 c = min(tex2D(_MainTex, i.uv + o).rgb, 30);
            sum += half4(Bright(c), 1) / (1 + max(c.r, max(c.g, c.b)));
        }
        return half4(sum.rgb / sum.a, 1);
    }

    half4 fragDown (v2f i) : SV_Target
    {
        float2 t = _MainTex_TexelSize.xy;
        return half4(Box(i.uv, t * 0.5) * 0.5 + Box(i.uv, t * 1.5) * 0.5, 1);
    }

    half4 fragUp (v2f i) : SV_Target
    {
        float2 t = _MainTex_TexelSize.xy;
        half3 c = tex2D(_MainTex, i.uv).rgb * 0.25 + Box(i.uv, t) * 0.25;
        c += (tex2D(_MainTex, i.uv + t * float2(1, 0)).rgb + tex2D(_MainTex, i.uv - t * float2(1, 0)).rgb
            + tex2D(_MainTex, i.uv + t * float2(0, 1)).rgb + tex2D(_MainTex, i.uv - t * float2(0, 1)).rgb) * 0.125;
        return half4(c * _Spread, 1);
    }

    // ---- Volumetric light -----------------------------------------------------------------------------------

    #define MAX_LIGHTS 8
    #define STEPS 20
    static const float DustTop = 15; // no dust above this height

    float4x4 _ViewCorners;   // rows: world vectors to the far plane, bottom left, bottom right, top left, top right
    sampler2D _PXFog;        // explored ground
    sampler2D _PXSunShade;   // R = height of the terrain's shadow, G = height of the ground
    float _PXExtent, _DustDensity;
    float4 _SunDirection, _SunLight, _SkyLight;
    int _LightCount;
    float4 _LightPos[MAX_LIGHTS];   // xyz position, w range
    float4 _LightColor[MAX_LIGHTS]; // rgb colour
    float4 _LightAim[MAX_LIGHTS];   // xyz direction, w cosine of half the cone, or -2 for a point light

    float Noise(float3 p)
    {
        p.xz += p.y * 0.7;
        float2 c = floor(p.xz), f = p.xz - c;
        f = f * f * (3 - 2 * f);
        float4 h = frac(sin(float4(c.x, c.x + 1, c.x, c.x + 1) * 12.9898 + float4(c.y, c.y, c.y + 1, c.y + 1) * 78.233) * 43758.5453);
        return lerp(lerp(h.x, h.y, f.x), lerp(h.z, h.w, f.x), f.y);
    }

    float3 LocalLight(float3 p)
    {
        float3 sum = 0;
        for (int n = 0; n < _LightCount; n++)
        {
            float3 to = p - _LightPos[n].xyz;
            float d2 = dot(to, to);
            float fade = saturate(1 - d2 / (_LightPos[n].w * _LightPos[n].w));
            float cone = _LightAim[n].w < -1 ? 1 : smoothstep(_LightAim[n].w, lerp(_LightAim[n].w, 1, 0.5), dot(to, _LightAim[n].xyz) / sqrt(max(d2, 1e-4)));
            sum += _LightColor[n].rgb * (fade * fade * cone / (0.6 + d2));
        }
        return sum;
    }

    half4 fragVolume (v2f i) : SV_Target
    {
        float depth = Linear01Depth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, i.uv));
        float3 far = lerp(lerp(_ViewCorners[0].xyz, _ViewCorners[1].xyz, i.uv.x), lerp(_ViewCorners[2].xyz, _ViewCorners[3].xyz, i.uv.x), i.uv.y);
        float reach = length(far) * depth;
        float3 dir = normalize(far), eye = _WorldSpaceCameraPos;

        // Only march through the layer that holds dust.
        float start = 0;
        if (eye.y > DustTop)
        {
            if (dir.y > -0.01) return half4(0, 0, 0, 1);
            start = (eye.y - DustTop) / -dir.y;
        }
        if (reach <= start) return half4(0, 0, 0, 1);
        float stride = min(reach - start, 90) / STEPS;
        float t = start + stride * frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715))));

        // Dust scatters most light forwards, so it glows more when looking towards the sun.
        float cosine = dot(dir, _SunDirection.xyz);
        float phase = 0.55 + 0.9 * pow(saturate(cosine * 0.5 + 0.5), 4);
        float3 scattered = 0;
        float clear = 1;
        for (int n = 0; n < STEPS; n++, t += stride)
        {
            float3 p = eye + dir * t;
            float4 uv = float4(p.xz / _PXExtent, 0, 0);
            float2 terrain = tex2Dlod(_PXSunShade, uv).rg;
            float explored = tex2Dlod(_PXFog, uv).r;
            float above = max(0, p.y - terrain.g);
            // Dust collects in the basins.
            float density = _DustDensity * exp(-above / 2.4) * lerp(0.35, 1.5, saturate((1 - terrain.g) / 5));
            density *= 0.45 + 1.1 * Noise(p * 0.16 + float3(_Time.y * 0.10, 0, _Time.y * 0.06));
            float sun = smoothstep(-0.5, 0.7, p.y - terrain.r);
            float3 light = (_SunLight.rgb * (phase * sun) + _SkyLight.rgb) * explored;
            // Lamps are close to the ground, where the air is thick enough to show their beams.
            light += LocalLight(p) * (0.35 + 0.65 * explored);
            scattered += light * (density * stride * clear);
            clear *= exp(-density * stride * 0.6);
        }
        return half4(scattered, clear);
    }

    // ---- Final mix ------------------------------------------------------------------------------------------

    sampler2D _Bloom, _Volume;
    float4 _Volume_TexelSize;
    float _BloomStrength;

    /// The half-size volume, blurred a little but never across the outline of something in front.
    half4 VolumeAt(float2 uv)
    {
        float here = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv));
        half4 sum = 0;
        float total = 0;
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                float2 at = uv + float2(x, y) * _Volume_TexelSize.xy;
                float there = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, at));
                float w = 1 / (0.15 + abs(here - there));
                sum += tex2D(_Volume, at) * w;
                total += w;
            }
        return sum / total;
    }

    half4 fragMix (v2f i) : SV_Target
    {
        half3 c = tex2D(_MainTex, i.uv).rgb;
        half4 v = VolumeAt(i.uv);
        c = c * v.a + v.rgb;
        c += tex2D(_Bloom, i.uv).rgb * _BloomStrength;
        // Leaves dark and middle tones alone and rolls off highlights instead of clipping them.
        const float knee = 0.6;
        half3 over = max(c - knee, 0) / (1 - knee);
        c = min(c, knee) + (1 - knee) * over / (1 + over);
        // A little noise hides steps in dark gradients.
        float n = frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715)))) - 0.5;
        return half4(max(0, c + n * 0.0012), 1);
    }
    ENDCG

    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragBright
            #pragma target 3.5
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragDown
            #pragma target 3.5
            ENDCG }
        Pass { Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUp
            #pragma target 3.5
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragVolume
            #pragma target 3.5
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragMix
            #pragma target 3.5
            ENDCG }
    }
}

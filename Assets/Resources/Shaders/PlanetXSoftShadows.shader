// Replaces Unity's filter for the sun's shadows (Project Settings > Graphics > Screen Space Shadows).
// Shadows are sharp where an object touches the ground and get softer with distance from it, as in reality.
Shader "Hidden/PlanetX/SoftShadows"
{
    Properties
    {
        _ShadowMapTexture ("", any) = "" {}
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    #define CASCADES 4
    static const float SunWidth = 0.085;    // metres of blur per metre between object and ground
    static const float SearchRadius = 0.55; // metres
    static const float MinBlur = 0.035, MaxBlur = 0.55;

    UNITY_DECLARE_SHADOWMAP(_ShadowMapTexture);
    SamplerState px_point_clamp_sampler;
    float4 _ShadowMapTexture_TexelSize;
    UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

    struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float3 ray : TEXCOORD1; };
    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 ray : TEXCOORD1; };

    v2f vert (appdata v)
    {
        v2f o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.uv = v.uv;
        o.ray = v.ray;
        return o;
    }

    int CascadeAt(float3 pos)
    {
        for (int i = 0; i < CASCADES; i++)
        {
            float3 d = pos - unity_ShadowSplitSpheres[i].xyz;
            if (dot(d, d) < unity_ShadowSplitSqRadii[i]) return i;
        }
        return -1;
    }

    /// The n-th of count points spread evenly over a disc.
    float2 Spiral(int n, int count, float turn)
    {
        float a = n * 2.39996 + turn;
        return float2(cos(a), sin(a)) * sqrt((n + 0.5) / count);
    }

    #if defined(UNITY_REVERSED_Z)
    #define TOWARDS_SUN 1
    #else
    #define TOWARDS_SUN -1
    #endif

    half4 frag (v2f i) : SV_Target
    {
        float depth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, i.uv);
        float3 pos = mul(unity_CameraToWorld, float4(i.ray * Linear01Depth(depth), 1)).xyz;
        int cascade = CascadeAt(pos);
        if (cascade < 0) return 1;

        float4x4 toShadow = unity_WorldToShadow[cascade];
        float3 at = mul(toShadow, float4(pos, 1)).xyz;
        float2 perMetre = float2(length(toShadow[0].xyz), length(toShadow[1].xyz));
        float depthPerMetre = length(toShadow[2].xyz);
        // Every cascade has a quarter of the shadow map. Samples must not stray into the next one.
        float2 low = floor(at.xy * 2) * 0.5 + _ShadowMapTexture_TexelSize.xy * 1.5;
        float2 high = low + 0.5 - _ShadowMapTexture_TexelSize.xy * 3;
        float turn = frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715)))) * 6.2831853;

        // How far away is whatever blocks the sun?
        float total = 0, found = 0;
        [loop] for (int b = 0; b < 12; b++)
        {
            float2 o = Spiral(b, 12, turn) * SearchRadius;
            float z = _ShadowMapTexture.SampleLevel(px_point_clamp_sampler, clamp(at.xy + o * perMetre, low, high), 0).r;
            float metres = (z - at.z) * TOWARDS_SUN / depthPerMetre;
            // Sloping ground next to this point is not a blocker, hence the allowance that grows with the distance.
            if (metres > 0.06 + length(o) * 1.1)
            {
                total += metres;
                found += 1;
            }
        }
        float blur = clamp(found > 0 ? total / found * SunWidth : 0, MinBlur, MaxBlur);

        float lit = 0;
        [loop] for (int s = 0; s < 20; s++)
        {
            float2 o = Spiral(s, 20, turn) * blur;
            float z = at.z + TOWARDS_SUN * (0.01 + length(o) * 1.0) * depthPerMetre;
            lit += UNITY_SAMPLE_SHADOW(_ShadowMapTexture, float3(clamp(at.xy + o * perMetre, low, high), z));
        }
        return lerp(_LightShadowData.r, 1, lit / 20);
    }
    ENDCG

    // Unity picks one of these by tag. All of them are soft here.
    SubShader
    {
        Tags { "ShadowmapFilter" = "PCF_SOFT" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            ENDCG
        }
    }
    SubShader
    {
        Tags { "ShadowmapFilter" = "HardShadow" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            ENDCG
        }
    }
    Fallback Off
}

// Shared by every lit Embervale shader. Colours arrive as LINEAR vectors (no automatic gamma conversion).
#ifndef EMBERVALE_LIT_INCLUDED
#define EMBERVALE_LIT_INCLUDED

sampler2D _MainTex;
sampler2D _EmissiveMap;
float4 _Color;      // linear rgb, a = opacity
float4 _Emissive;   // linear rgb, already multiplied by its intensity
float _UseEmissiveMap;
float _Metallic;
float _Smoothness;
float _EnvAmb;
// soft "room" light of the web game's environment map, set once per frame for everything
float _EvEnvSky;
float _EvEnvSide;
float _EvEnvGround;

struct Input
{
    float2 uv_MainTex;
    float4 color : COLOR;
    float3 worldNormal;
    float3 worldPos;
    float4 screenPos;
};

void ev_surf(Input IN, inout SurfaceOutputStandard o)
{
    float4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color * IN.color;
    o.Albedo = c.rgb;
    o.Metallic = _Metallic;
    o.Smoothness = _Smoothness;
    float3 em = _Emissive.rgb;
    if (_UseEmissiveMap > 0.5) em *= tex2D(_EmissiveMap, IN.uv_MainTex).rgb;
    float up = IN.worldNormal.y;
    float env = up > 0.0 ? lerp(_EvEnvSide, _EvEnvSky, up) : lerp(_EvEnvSide, _EvEnvGround, -up);
    em += c.rgb * (1.0 - _Metallic) * env * _EnvAmb;
    o.Emission = em;
    o.Alpha = c.a;
}

// 4x4 ordered dither value in 0..1 for a pixel position
float ev_bayer2(float2 a) { a = floor(a); return frac(a.x * 0.5 + a.y * a.y * 0.75); }
float ev_bayer4(float2 a) { return ev_bayer2(0.5 * a) * 0.25 + ev_bayer2(a); }

#endif

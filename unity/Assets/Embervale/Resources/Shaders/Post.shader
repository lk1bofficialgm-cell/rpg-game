// Full-screen finish, in the same order as the web game:
//   glow (bloom) for anything brighter than white -> filmic (ACES) tone mapping -> colour grade and vignette
//   -> optional "rust" look: chunky 3x3 pixels, faded cold shadows, warm highlights, 5-bit dithered colour.
// Web version: UnrealBloomPass + OutputPass + the `grade` ShaderPass in main.ts.
Shader "Hidden/Embervale/Post"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex;
        float4 _MainTex_TexelSize;
        sampler2D _Bloom0;
        sampler2D _Bloom1;
        sampler2D _Bloom2;
        sampler2D _Bloom3;
        float _Threshold;
        float _BloomStrength;
        float _Exposure;
        float _uVig;
        float _uSat;
        float _uRust;
        float4 _Dir;
        float4 _Cells;
        struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
        v2f vert(appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; return o; }
        float bayer2(float2 a) { a = floor(a); return frac(a.x * 0.5 + a.y * a.y * 0.75); }
        float bayer4(float2 a) { return bayer2(0.5 * a) * 0.25 + bayer2(a); }
        float3 rrtOdt(float3 v) { float3 a = v * (v + 0.0245786) - 0.000090537; float3 b = v * (0.983729 * v + 0.4329510) + 0.238081; return a / b; }
        float3 aces(float3 c)
        {
            c *= _Exposure / 0.6;
            c = float3(0.59719, 0.07600, 0.02840) * c.r + float3(0.35458, 0.90834, 0.13383) * c.g + float3(0.04823, 0.01566, 0.83777) * c.b;
            c = rrtOdt(c);
            c = float3(1.60475, -0.10208, -0.00327) * c.r + float3(-0.53108, 1.10813, -0.07276) * c.g + float3(-0.07367, -0.00605, 1.07602) * c.b;
            return saturate(c);
        }
        ENDCG

        Pass // 0: keep only what is brighter than the threshold
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                float3 c = tex2D(_MainTex, i.uv).rgb;
            #ifdef UNITY_COLORSPACE_GAMMA
                c = GammaToLinearSpace(c);
            #endif
                float l = dot(c, float3(0.299, 0.587, 0.114));
                return float4(min(c, 16.0) * smoothstep(_Threshold, _Threshold + 0.01, l), 1.0);
            }
            ENDCG
        }
        Pass // 1: blur along _Dir
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                float2 d = _Dir.xy;
                float3 c = tex2D(_MainTex, i.uv).rgb * 0.227027;
                c += (tex2D(_MainTex, i.uv + d * 1.3846).rgb + tex2D(_MainTex, i.uv - d * 1.3846).rgb) * 0.316216;
                c += (tex2D(_MainTex, i.uv + d * 3.2308).rgb + tex2D(_MainTex, i.uv - d * 3.2308).rgb) * 0.070270;
                return float4(c, 1.0);
            }
            ENDCG
        }
        Pass // 2: put it together
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv;
                float2 cell = _Cells.xy;
                if (_uRust > 0.5) uv = (floor(i.uv * cell) + 0.5) / cell;
                float3 c = tex2D(_MainTex, uv).rgb;
            #ifdef UNITY_COLORSPACE_GAMMA
                c = GammaToLinearSpace(c);
            #endif
                float2 buv = uv;
            #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0.0) buv.y = 1.0 - buv.y;
            #endif
                c += (tex2D(_Bloom0, buv).rgb + tex2D(_Bloom1, buv).rgb + tex2D(_Bloom2, buv).rgb + tex2D(_Bloom3, buv).rgb) * _BloomStrength;
                c = aces(c);
                c = LinearToGammaSpace(c); // the grade works on display colours, like the web version
                float l = dot(c, float3(0.2126, 0.7152, 0.0722));
                c = lerp(float3(l, l, l), c, _uSat);
                c = (c - 0.5) * 1.12 + 0.5;
                c *= float3(1.03, 1.0, 0.95);
                float dist = distance(i.uv, float2(0.5, 0.5));
                c *= 1.0 - _uVig * smoothstep(0.3, 0.85, dist);
                if (_uRust > 0.5)
                {
                    float l2 = dot(c, float3(0.2126, 0.7152, 0.0722));
                    c = lerp(float3(l2, l2, l2), c, 0.62);
                    c = lerp(c * float3(0.66, 0.76, 1.0) + float3(0.004, 0.008, 0.02), c * float3(1.04, 0.96, 0.86), smoothstep(0.05, 0.55, l2));
                    c = pow(max(c, 0.0), 1.06);
                    c = floor(c * 31.0 + 0.5 + (bayer4(floor(i.uv * cell)) - 0.5)) / 31.0;
                }
                c = saturate(c);
            #ifndef UNITY_COLORSPACE_GAMMA
                c = GammaToLinearSpace(c);
            #endif
                return float4(c, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}

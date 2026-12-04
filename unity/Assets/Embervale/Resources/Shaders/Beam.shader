// The golden beam that marks your goal. Web version: beamMat in main.ts.
Shader "Embervale/Beam"
{
    Properties
    {
        _Color ("Color (linear)", Vector) = (1,1,1,1)
        _MainTex ("Map", 2D) = "white" {}
        _Cutoff ("Alpha cutoff", Float) = 0
        _Cull ("Cull (0 off, 1 front, 2 back)", Float) = 2
        _ZWrite ("ZWrite", Float) = 1
        _ZTest ("ZTest", Float) = 4
        _SrcBlend ("Src blend", Float) = 1
        _DstBlend ("Dst blend", Float) = 0
        _Fog ("Fog", Float) = 1
        _uTime ("Time", Float) = 0
        _uFade ("Fade", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            ZTest [_ZTest]
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _uTime;
            float _uFade;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o; }
            float4 frag(v2f i) : SV_Target
            {
                float a = pow(max(1.0 - i.uv.y, 0.0), 1.5) * (0.6 + 0.25 * sin(i.uv.y * 30.0 - _uTime * 4.0));
                return float4(float3(1.0, 0.72, 0.22) * 1.6, a * _uFade * 0.42);
            }
            ENDCG
        }
    }
}

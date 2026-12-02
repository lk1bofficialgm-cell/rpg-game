// Dots of a fixed size in screen pixels (the stars). Stands in for three.js PointsMaterial with sizeAttenuation off.
// Each point is a quad: all four corners sit on the point, uv holds the corner (-1..1) and the quad is opened up here.
Shader "Embervale/Points"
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
        _Size ("Size in pixels", Float) = 1.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "IgnoreProjector"="True" }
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
            float4 _Color;
            float _Size;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.pos.xy += v.uv * _Size / _ScreenParams.xy * o.pos.w;
                return o;
            }
            float4 frag(v2f i) : SV_Target { return _Color; }
            ENDCG
        }
    }
}

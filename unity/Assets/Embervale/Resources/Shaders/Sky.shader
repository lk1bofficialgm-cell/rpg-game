// Gradient sky dome with a sun. Web version: skyMat in main.ts.
Shader "Embervale/Sky"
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
        _top ("Top colour (linear)", Vector) = (0.05,0.24,0.69,1)
        _horizon ("Horizon colour (linear)", Vector) = (0.52,0.77,0.93,1)
        _sunDir ("Sun direction (three.js space)", Vector) = (0,1,0,0)
        _sunColor ("Sun colour (linear)", Vector) = (1,0.89,0.63,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "IgnoreProjector"="True" }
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
            float4 _top;
            float4 _horizon;
            float4 _sunDir;
            float4 _sunColor;
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = float3(-v.vertex.x, v.vertex.y, v.vertex.z); // back to three.js space
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = max(d.y, 0.0);
                float3 col = lerp(_horizon.rgb, _top.rgb, pow(h, 0.55));
                if (d.y < 0.0) col = _horizon.rgb * 0.9;
                float s = max(dot(d, normalize(_sunDir.xyz)), 0.0);
                col += _sunColor.rgb * (pow(s, 900.0) * 3.0 + pow(s, 12.0) * 0.25);
                return float4(col, 1.0);
            }
            ENDCG
        }
    }
}

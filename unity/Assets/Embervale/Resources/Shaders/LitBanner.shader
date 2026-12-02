// Village banners waving in the wind. Web version: bannerMat in world.ts.
Shader "Embervale/LitBanner"
{
    Properties
    {
        _Color ("Color (linear)", Vector) = (1,1,1,1)
        _MainTex ("Map", 2D) = "white" {}
        _Emissive ("Emissive (linear)", Vector) = (0,0,0,1)
        _EmissiveMap ("Emissive map", 2D) = "white" {}
        _UseEmissiveMap ("Use emissive map", Float) = 0
        _Metallic ("Metallic", Range(0,1)) = 0
        _Smoothness ("Smoothness", Range(0,1)) = 0.2
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0
        _EnvAmb ("Environment light", Float) = 1
        _Cull ("Cull (0 off, 1 front, 2 back)", Float) = 2
        _ZWrite ("ZWrite", Float) = 1
        _ZTest ("ZTest", Float) = 4
        _Fog ("Fog", Float) = 1
        _uTime ("Time", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull [_Cull]
        CGPROGRAM
        #pragma surface surf Standard addshadow alphatest:_Cutoff vertex:vert
        #pragma target 3.0
        #include "EmbervaleLit.cginc"
        float _uTime;
        void vert(inout appdata_full v)
        {
            float x = -v.vertex.x, y = v.vertex.y;
            float k = (1.2 - y) * 0.5;
            v.vertex.z += sin(_uTime * 3.0 + y * 3.0 + x * 2.0) * 0.12 * k;
        }
        void surf(Input IN, inout SurfaceOutputStandard o) { ev_surf(IN, o); }
        ENDCG
    }
    FallBack "Diffuse"
}

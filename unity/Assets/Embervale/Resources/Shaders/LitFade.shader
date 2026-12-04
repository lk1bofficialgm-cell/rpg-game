// Embervale lit shader (LitFade). Stands in for three.js MeshStandardMaterial with transparent: true.
Shader "Embervale/LitFade"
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
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        Cull [_Cull]
        CGPROGRAM
        #pragma surface surf Standard alpha:fade
        #pragma target 3.0
        #include "EmbervaleLit.cginc"
        void surf(Input IN, inout SurfaceOutputStandard o) { ev_surf(IN, o); }
        ENDCG
    }
    FallBack "Diffuse"
}

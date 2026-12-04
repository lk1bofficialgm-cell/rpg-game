// Trees, grass and leaves: sway in the wind, and turn see-through (dithered) where they hide the hero from the camera. Web version: windy() in world.ts.
Shader "Embervale/LitWind"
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
        _Amount ("Sway amount", Float) = 0.05
        _uSeeP ("Hero position (three.js space)", Vector) = (0,-1000,0,0)
        _uSeeC ("Camera position (three.js space)", Vector) = (0,-1000,0,0)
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
        float _Amount;
        float4 _uSeeP;
        float4 _uSeeC;
        void vert(inout appdata_full v)
        {
            // texcoord1 (written when instances are baked): xy = where the plant stands (three.js x, z),
            // z = the vertex height inside the plant, w = the plant height scale
            float4 d = v.texcoord1;
            float k = max(d.z, 0.0) * max(d.w, 0.0001);
            float sx = sin(_uTime * 1.8 + d.x * 0.4 + d.y * 0.3) * _Amount * k;
            float sz = cos(_uTime * 1.5 + d.y * 0.4) * _Amount * 0.6 * k;
            v.vertex.x -= sx; // three.js +x is Unity -x
            v.vertex.z += sz;
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 w = float3(-IN.worldPos.x, IN.worldPos.y, IN.worldPos.z);
            float3 seg = _uSeeP.xyz - _uSeeC.xyz;
            float t = saturate(dot(w - _uSeeC.xyz, seg) / max(dot(seg, seg), 0.001));
            float dist = length(w - (_uSeeC.xyz + seg * t));
            if (t < 0.985 && dist < 3.4)
            {
                float2 px = floor(IN.screenPos.xy / max(IN.screenPos.w, 0.0001) * _ScreenParams.xy);
                float keep = smoothstep(2.3, 3.4, dist) * 0.85 + 0.12;
                clip(keep - (ev_bayer4(px) + 0.03));
            }
            ev_surf(IN, o);
        }
        ENDCG
    }
    FallBack "Diffuse"
}

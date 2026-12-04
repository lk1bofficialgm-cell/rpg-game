// Creatures without a skeleton (wolf, spider, slime, imp): the mesh is bent here. Web version: BEND in aimodels.ts.
Shader "Embervale/LitBeast"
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
        _uT ("Time", Float) = 0
        _uMove ("Moving 0..1", Float) = 0
        _uAtk ("Attack -1..1", Float) = 0
        _uH ("Model height", Float) = 1
        _uL ("Model length", Float) = 1
        _Kind ("0 wolf, 1 spider, 2 slime, 3 imp", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull [_Cull]
        CGPROGRAM
        #pragma surface surf Standard addshadow alphatest:_Cutoff vertex:vert
        #pragma target 3.0
        #include "EmbervaleLit.cginc"
        float _uT;
        float _uMove;
        float _uAtk;
        float _uH;
        float _uL;
        float _Kind;
        void vert(inout appdata_full v)
        {
            float3 p = float3(-v.vertex.x, v.vertex.y, v.vertex.z); // three.js model space: z = nose, y = up
            float uT = _uT, uMove = _uMove, uAtk = _uAtk, uH = _uH, uL = _uL;
            if (_Kind < 0.5)
            {
                // wolf: everything below the belly swings fore and aft, front and back pairs in opposite phase
                float leg = smoothstep(uH * 0.52, uH * 0.05, p.y);
                float fore = step(0.0, p.z), side = step(0.0, p.x);
                float ph = uT * 9.0 + fore * 3.14159 + side * 3.14159;
                p.z += sin(ph) * leg * uH * 0.26 * uMove;
                p.y += max(0.0, cos(ph)) * leg * uH * 0.10 * uMove;
                p.y += sin(uT * 18.0) * uH * 0.015 * uMove + sin(uT * 2.0) * uH * 0.008;
                float head = smoothstep(uL * 0.15, uL * 0.5, p.z);
                p.y += head * (sin(uT * 2.2) * 0.02 - uAtk * 0.18) * uH;
                p.z += uAtk * (0.25 + head * 0.35) * uL * 0.5;
            }
            else if (_Kind < 1.5)
            {
                // spider: the further from the body, the more a leg lifts and sweeps, neighbours alternate
                float r = length(p.xz);
                float leg = smoothstep(uL * 0.2, uL * 0.5, r);
                float ang = atan2(p.x, p.z);
                float ph = uT * 14.0 + floor(ang * 1.2732 + 4.0) * 3.14159;
                p.y += max(0.0, sin(ph)) * leg * uH * 0.35 * uMove;
                p.z += cos(ph) * leg * uL * 0.07 * uMove;
                p.y += (1.0 - leg) * (sin(uT * 3.0) * 0.03 - uAtk * 0.25) * uH;
                p.z += (1.0 - leg) * uAtk * uL * 0.22;
            }
            else if (_Kind < 2.5)
            {
                // slime: squash and stretch around the base, a slow wobble that travels up the body
                float up = p.y / uH;
                float sq = sin(uT * 5.0) * (0.06 + 0.10 * uMove) - uAtk * 0.28;
                p.y *= 1.0 + sq;
                p.xz *= 1.0 - sq * 0.55;
                p.x += sin(uT * 3.0 + p.y * 3.0) * up * uH * 0.05;
                p.z += uAtk * up * uH * 0.5;
            }
            else
            {
                // hovering imp: wings flap, the body bobs and leans into a cast
                float wing = smoothstep(uH * 0.16, uH * 0.42, abs(p.x)) * smoothstep(uH * 0.35, uH * 0.6, p.y);
                p.z += sin(uT * 16.0) * wing * uH * 0.22;
                p.y += cos(uT * 16.0) * wing * uH * 0.10;
                p.y += sin(uT * 3.0) * uH * 0.05 + uH * 0.28;
                float up = p.y / uH;
                p.z += uAtk * up * uH * 0.3 + uMove * up * uH * 0.12;
            }
            v.vertex.xyz = float3(-p.x, p.y, p.z);
        }
        void surf(Input IN, inout SurfaceOutputStandard o) { ev_surf(IN, o); }
        ENDCG
    }
    FallBack "Diffuse"
}

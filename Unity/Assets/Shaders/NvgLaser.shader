// A laser as the tubes are given it (EyepieceLasers.cs): drawn by DrawProcedural into a picture of its own, against the
// camera's depth. Its width is asked for in pixels, not in the world: the game's beam, a few millimetres wide, was a solid
// line with the gun near the eye and a broken hair with it farther off.
// 0: the beam, six corners from _LaserFrom to _LaserTo. 1: the point where it falls, six corners about _LaserTo, facing the eye.
// Both fall off smoothly to nothing (e^-2 at the half width), so what a tube makes white of them has an end.
Shader "Justachae/NVG/Laser" {
 SubShader {
  Cull Off ZWrite Off ZTest LEqual Blend One One
  CGINCLUDE
  #include "UnityCG.cginc"
  float4 _LaserFrom, _LaserTo;   // xyz in the world; To's w: how bright
  float4 _LaserShape;            // half widths: x in the world (m), y the least and z the most in pixels
  float4 _LaserFrame;            // xy the picture's size in pixels, z the projection's m11
  float4 _LaserEye;              // xyz the camera
  static const float2 corners[6] = { float2(0, -1), float2(0, 1), float2(1, 1), float2(0, -1), float2(1, 1), float2(1, -1) };
  static const float reach = 2;  // the corners, in half widths
  float halfWidth (float w) {
   return clamp(_LaserShape.x * _LaserFrame.z * _LaserFrame.y * 0.5 / max(w, 0.01), _LaserShape.y, _LaserShape.z);
  }
  ENDCG
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 4.0
   struct v2f { float4 pos : SV_POSITION; noperspective float across : TEXCOORD0; };
   v2f vert (uint id : SV_VertexID) {
    v2f o;
    float4 a = mul(UNITY_MATRIX_VP, float4(_LaserFrom.xyz, 1)), b = mul(UNITY_MATRIX_VP, float4(_LaserTo.xyz, 1));
    const float near = 0.06;
    o.across = 0;
    o.pos = float4(0, 0, -1, 1);
    if (a.w < near && b.w < near)
     return o;
    // (The part behind the eye cut off: it has no place in the picture.)
    float4 from = a.w < near ? lerp(a, b, (near - a.w) / (b.w - a.w)) : a;
    float4 to = b.w < near ? lerp(b, a, (near - b.w) / (a.w - b.w)) : b;
    float2 along = (to.xy / to.w - from.xy / from.w) * _LaserFrame.xy;
    float far = length(along);
    along = far > 0.001 ? along / far : float2(1, 0);
    float2 corner = corners[id];
    o.pos = corner.x > 0.5 ? to : from;
    o.across = corner.y * reach;
    o.pos.xy += float2(-along.y, along.x) * (o.across * halfWidth(o.pos.w) * 2 / _LaserFrame.xy * o.pos.w);
    return o;
   }
   float4 frag (v2f i) : SV_Target { return float4((_LaserTo.w * exp(-2 * i.across * i.across)).xxx, 0); }
   ENDCG
  }
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 4.0
   struct v2f { float4 pos : SV_POSITION; float2 at : TEXCOORD0; };
   v2f vert (uint id : SV_VertexID) {
    v2f o;
    // (A little before the surface, so that it does not cut the disc.)
    float3 to = _LaserEye.xyz - _LaserTo.xyz;
    float away = length(to);
    float3 place = _LaserTo.xyz + to / max(away, 0.001) * min(0.05, away * 0.1);
    o.pos = mul(UNITY_MATRIX_VP, float4(place, 1));
    float2 corner = corners[id];
    o.at = float2(corner.x * 2 - 1, corner.y) * reach;
    o.pos.xy += o.at * (halfWidth(o.pos.w) * 2 / _LaserFrame.xy * o.pos.w);
    return o;
   }
   float4 frag (v2f i) : SV_Target { return float4((_LaserTo.w * exp(-2 * dot(i.at, i.at))).xxx, 0); }
   ENDCG
  }
 }
}

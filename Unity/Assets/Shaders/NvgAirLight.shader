// The eyepieces' light in the air between the lens and the face (EyepieceFaceLight.cs): the lens's light throughout a small
// volume, cut into slices that face whichever camera draws it. Each slice adds the light its share of the way through sends to
// the side, and is hidden by whatever stands before it, so that the face, the nose and the housings cut the beam where they
// are, with no depth texture needed: the cameras of the player's models shown apart have none to rely on.
Shader "Justachae/NVG/AirLight" {
 SubShader {
  Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
  Pass {
   Cull Off ZWrite Off ZTest LEqual Blend One One, Zero One
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   float4 _Air;       // the lens's place along the light's axis, its radius, the tangent of half the field, how far out the beam goes (m, the light's frame)
   float4 _AirLight;  // rgb the light a way across the whole beam sends
   float _Slices;
   struct v2f { float4 pos : SV_POSITION; float3 at : TEXCOORD0; };
   v2f vert (float4 v : POSITION) {   // xy the slice's corner, z its number
    v2f o;
    float widest = _Air.y + _Air.w * _Air.z, around = length(float2(widest, _Air.w * 0.5));
    float scale = length(unity_ObjectToWorld._m00_m10_m20);
    float3 centre = mul(UNITY_MATRIX_V, mul(unity_ObjectToWorld, float4(0, 0, _Air.x + _Air.w * 0.5, 1))).xyz;
    float3 at = centre + float3(v.xy, (v.z + 0.5) / _Slices * 2 - 1) * around * scale;
    o.pos = mul(UNITY_MATRIX_P, float4(at, 1));
    o.at = mul(unity_WorldToObject, mul(UNITY_MATRIX_I_V, float4(at, 1))).xyz;
    return o;
   }
   float4 frag (v2f i) : SV_Target {
    float out_ = i.at.z - _Air.x;
    if (out_ <= 0 || out_ >= _Air.w)
     return 0;
    float spread = out_ * _Air.z, r = length(i.at.xy);
    // Every point of the lens sends its light over the field: whole within where all of them reach (or the lens is seen
    // whole), none beyond the furthest's reach; weaker once the field is wider than the lens.
    float wide = _Air.y + spread, within = abs(_Air.y - spread);
    float light = 1 - smoothstep(within, wide + 1e-5, r);
    float weaker = _Air.y / max(spread, 1e-5);
    light *= min(1, weaker * weaker);
    light *= smoothstep(0, 0.0015, out_) * (1 - smoothstep(0.6, 1, out_ / _Air.w));
    float around = length(float2(_Air.y + _Air.w * _Air.z, _Air.w * 0.5));
    return float4(_AirLight.rgb * light * (2 * around / _Slices) / (2 * _Air.y), 0);
   }
   ENDCG
  }
 }
}

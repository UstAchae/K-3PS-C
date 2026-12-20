// The T-7's screens (NightVisionThermalScreen.cs): what the goggles' own picture (the game's heat, its two passes
// done, untouched) looks like on the display behind the eyepieces. The display alone: no heat is worked out here.
// 0: the picture's brightness and its square, over the part of it the screen shows, into a small square with mips.
// 1: their mean and their spread (its last mip) eased into the ones kept over frames.
// 2: the picture as the screen shows it: its mean brought to the screen's middle, its spread widened by at most
//    _Screen.y, pressed softly into black and white; white hot or black hot; the screen's own cool white.
// 3, 4, 5: the motion of the band the game's thermal draws about what is near (NightVisionEyepieces.ThermalEdgeMotion):
//    3 the nearest depth along the row and how far off, 4 the nearest over the rows of those and the motion there, 5 put back.
Shader "Justachae/NVG/ThermalScreen" {
 Properties { _MainTex ("picture", 2D) = "black" {} }
 CGINCLUDE
 #include "UnityCG.cginc"
 sampler2D _MainTex, _ScreenLevel;
 float4 _ScreenArea;   // xy half the part of the picture the screen shows (uv, about its middle)
 float4 _Screen;       // x the middle its mean is brought to, y the most its contrast is widened, z the spread aimed for, w 1 black hot
 float4 _ScreenTint;   // rgb the screen's white (as seen), w 1 with the game in linear colour
 float _ScreenEase;
 float3 seen (float3 c) { c = saturate(c); return _ScreenTint.w > 0.5 ? LinearToGammaSpace(c) : c; }
 float bright (float2 uv) { return dot(seen(tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb), float3(0.299, 0.587, 0.114)); }
 ENDCG
 SubShader {
  Cull Off ZWrite Off ZTest Always
  Pass {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.0
   float4 frag (v2f_img i) : SV_Target {
    float2 at = 0.5 + (i.uv * 2 - 1) * _ScreenArea.xy, o = _ScreenArea.xy / 128;
    float a = bright(at + float2(-o.x, -o.y)), b = bright(at + float2(o.x, -o.y)), c = bright(at + float2(-o.x, o.y)), d = bright(at + o);
    return float4((a + b + c + d) * 0.25, (a * a + b * b + c * c + d * d) * 0.25, 0, 1);
   }
   ENDCG
  }
  Pass {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.0
   float4 frag (v2f_img i) : SV_Target {
    float4 now = tex2Dlod(_MainTex, float4(0.5, 0.5, 0, 6));
    now.g = sqrt(max(now.g - now.r * now.r, 1e-6));   // (the spread itself: eased as its square it took twice as long to come down)
    if (_ScreenEase >= 1) return now;
    return lerp(tex2Dlod(_ScreenLevel, float4(0.5, 0.5, 0, 0)), now, _ScreenEase);
   }
   ENDCG
  }
  Pass {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.0
   float4 frag (v2f_img i) : SV_Target {
    float2 level = tex2Dlod(_ScreenLevel, float4(0.5, 0.5, 0, 0)).rg;
    float l = _Screen.x + (bright(i.uv) - level.r) * clamp(_Screen.z / max(level.g, 1e-3), 1, _Screen.y);
    l = saturate(0.5 + 0.5 * tanh((l - 0.5) * 2) / tanh(1.0));
    if (_Screen.w > 0.5) l = 1 - l;
    float3 c = l * lerp(_ScreenTint.rgb, 1, l * l * 0.6);
    return float4(_ScreenTint.w > 0.5 ? GammaToLinearSpace(c) : c, 1);
   }
   ENDCG
  }
  Pass {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 4.5
   Texture2D<float> _CameraDepthTexture;
   #define REACH 5
   float2 frag (v2f_img i) : SV_Target {
    int2 at = i.pos.xy, size;
    _CameraDepthTexture.GetDimensions(size.x, size.y);
    float own = _CameraDepthTexture.Load(int3(at, 0)), best = own, off = 0;
    [unroll] for (int x = -REACH; x <= REACH; x++) {
     float d = _CameraDepthTexture.Load(int3(clamp(at.x + x, 0, size.x - 1), at.y, 0));
     if (d > best) { best = d; off = x; }
    }
    return float2(best, off);
   }
   ENDCG
  }
  Pass {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 4.5
   Texture2D<float> _CameraDepthTexture;
   Texture2D<float2> _ThermalNearRow, _CameraMotionVectorsTexture;
   #define REACH 5
   #define NEARER 1.5   // (the depth runs the other way about: so many times as near)
   float2 frag (v2f_img i) : SV_Target {
    int2 at = i.pos.xy, size, to = 0;
    _CameraDepthTexture.GetDimensions(size.x, size.y);
    float own = _CameraDepthTexture.Load(int3(at, 0)), best = own;
    [unroll] for (int y = -REACH; y <= REACH; y++) {
     float2 d = _ThermalNearRow.Load(int3(at.x, clamp(at.y + y, 0, size.y - 1), 0));
     if (d.x > best) { best = d.x; to = int2(round(d.y), y); }
    }
    if (best < own * NEARER) to = 0;
    return _CameraMotionVectorsTexture.Load(int3(clamp(at + to, 0, size - 1), 0));
   }
   ENDCG
  }
  Pass {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 4.5
   Texture2D<float2> _ThermalNearMotion;
   float4 frag (v2f_img i) : SV_Target { return float4(_ThermalNearMotion.Load(int3(i.pos.xy, 0)), 0, 1); }
   ENDCG
  }
 }
}

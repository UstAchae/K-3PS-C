// The T-7's screens (NightVisionThermalScreen.cs): what the goggles' own picture (the game's heat, its two passes
// done, untouched) looks like on the display behind the eyepieces. The display alone: no heat is worked out here.
// 0: the picture's brightness and its square, over the part of it the screen shows, into a small square with mips.
// 1: their mean (its last mip) eased into the one kept over frames.
// 2: the picture as the screen shows it: its mean brought to the screen's middle, its spread widened by at most
//    _Screen.y, pressed softly into black and white; white hot or black hot; the screen's own cool white.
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
    float spread = sqrt(max(level.g - level.r * level.r, 1e-6));
    float l = _Screen.x + (bright(i.uv) - level.r) * clamp(_Screen.z / spread, 1, _Screen.y);
    l = saturate(0.5 + 0.5 * tanh((l - 0.5) * 2) / tanh(1.0));
    if (_Screen.w > 0.5) l = 1 - l;
    float3 c = l * lerp(_ScreenTint.rgb, 1, l * l * 0.6);
    return float4(_ScreenTint.w > 0.5 ? GammaToLinearSpace(c) : c, 1);
   }
   ENDCG
  }
  // 3 to 6: the lens's defocus (NightVisionThermalNear.cs). Focused far away, it spreads a point d from it over a disc of
  // even light, as wide seen from it as its aperture over d.
  // 3: each pixel's disc's radius (pixels of the picture), from the depth of the camera that drew it.
  Pass {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.0
   UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
   float4 _NearLens;   // x a disc's radius in pixels at 1 m, y the radius it eases toward, z the lens ahead of the camera (m)
   float2 _NearTan;    // the tangents of half the field
   float4 frag (v2f_img i) : SV_Target {
    float z = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(i.uv, 0, 0)));
    float2 ray = (i.uv * 2 - 1) * _NearTan;
    float d = max(z * sqrt(1 + dot(ray, ray)) - _NearLens.z, 0.02);
    return _NearLens.y * (1 - exp(-_NearLens.x / (d * _NearLens.y)));
   }
   ENDCG
  }
  // 4: on a small grid: red the brightness of what is near, green its radius (grid texels), both by blue, how much of the
  // texel is near; alpha the brightness of the rest by its share.
  Pass {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.0
   sampler2D _NearRadius;
   float4 _NearGrid;   // xy a grid texel (uv), z grid texels a pixel of the picture
   float2 _NearJitter; // where in the depth the picture's point is (uv)
   float4 frag (v2f_img i) : SV_Target {
    float4 sum = 0;
    for (int y = 0; y < 4; y++)
     for (int x = 0; x < 4; x++) {
      float2 uv = i.uv + (float2(x, y) - 1.5) * 0.25 * _NearGrid.xy;
      float v = dot(saturate(tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb), float3(0.299, 0.587, 0.114));
      float r = tex2Dlod(_NearRadius, float4(uv + _NearJitter, 0, 0)).r * _NearGrid.z;
      float w = saturate(r * 2 - 1);
      sum += float4(v * w, r * w, w, v * (1 - w));
     }
    return sum / 16;
   }
   ENDCG
  }
  // 5: each texel's disc laid on those about it (every texel within the widest disc looked at, so nothing shows as noise):
  // red the near's light, green how much it covers; blue, alpha what lies behind, filled in from about it.
  Pass {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.0
   float4 _NearGrid;
   float4 frag (v2f_img i) : SV_Target {
    float4 sum = 0;
    [loop] for (int y = -7; y <= 7; y++)
     [loop] for (int x = -7; x <= 7; x++) {
      float4 s = tex2Dlod(_MainTex, float4(i.uv + float2(x, y) * _NearGrid.xy, 0, 0));
      float far2 = x * x + y * y;
      float r = s.b > 1e-4 ? s.g / s.b : 0;
      float lit = saturate(r + 0.5 - sqrt(far2)) / (3.14159 * (r * r + 0.0833));
      float about = exp(-far2 / 18);
      sum += float4(s.r * lit, s.b * lit, s.a * about, (1 - s.b) * about);
     }
    return sum;
   }
   ENDCG
  }
  // 6: the picture as the lens gives it: what is near over what lies behind it; the little blurred by its own radius.
  Pass {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.0
   sampler2D _NearRadius, _NearCut, _NearSpread;
   float4 _MainTex_TexelSize;
   float2 _NearJitter;
   float light (float2 uv) { return dot(saturate(tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb), float3(0.299, 0.587, 0.114)); }
   float4 frag (v2f_img i) : SV_Target {
    float4 spread = tex2Dlod(_NearSpread, float4(i.uv, 0, 0));
    float share = tex2Dlod(_NearCut, float4(i.uv, 0, 0)).b;
    float r = min(tex2Dlod(_NearRadius, float4(i.uv + _NearJitter, 0, 0)).r, 6);
    float own = light(i.uv);
    if (r > 0.6) {
     float sum = own, weight = 1;
     [loop] for (int k = 0; k < 12; k++) {
      float d = r * sqrt((k + 0.5) / 12), a = k * 2.3999632;
      float2 uv = i.uv + d * float2(cos(a), sin(a)) * _MainTex_TexelSize.xy;
      float w = saturate(tex2Dlod(_NearRadius, float4(uv + _NearJitter, 0, 0)).r + 0.5 - d);
      sum += light(uv) * w;
      weight += w;
     }
     own = sum / weight;
    }
    float cover = saturate(spread.g), near = spread.g > 1e-4 ? spread.r / spread.g : own;
    float behind = lerp(own, spread.a > 1e-3 ? spread.b / spread.a : near, saturate(share * 1.5));
    float l = lerp(behind, near, cover);
    return float4(l, l, l, 1);
   }
   ENDCG
  }
 }
}

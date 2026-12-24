// The game's night-vision picture in the lenses, made brighter as a tube's gain would make it, before the game's filter
// greens it: the light at each pixel (its luminance; the colour's mix kept) times _TubeGain, and, by _TubeCompress, the
// bright end pressed toward the tube's ceiling as its output saturates (1 - e^-x, which keeps the gain where it is dark)
// instead of going on straight. _TubeGain 1 with _TubeCompress 0 gives the frame unchanged.
// Step 4 of the eyepieces' picture (NightVisionComposite.cs), on the light that reaches the tube (step 2).
Shader "Justachae/NVG/Tube" {
 Properties { _MainTex ("", 2D) = "black" {} }
 SubShader {
  Pass {
   Cull Off ZWrite Off ZTest Always
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   float _TubeGain;      // the gain
   float _TubeCompress;  // 0 straight, 1 the tube's saturation

   float4 frag (v2f_img i) : SV_Target {
    float4 c = tex2D(_MainTex, i.uv);
    float light = dot(c.rgb, float3(0.2126, 0.7152, 0.0722));
    if (light <= 1e-6)
     return c;
    float straight = _TubeGain * light;
    float saturated = 1.0 - exp(-straight);
    float now = lerp(straight, saturated, saturate(_TubeCompress));
    c.rgb *= now / light;
    return c;
   }
   ENDCG
  }
  // 1: a lens's mesh, solid (TwoEyes.cs: where the bare eye's sight lens is).
  Pass {
   Cull Off ZWrite Off ZTest Always Blend Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   float4 vert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
   float4 frag () : SV_Target { return 1; }
   ENDCG
  }
  // 2: the eyepieces' picture (_MainTex) with the bare eye's gun laid back where it is (_Other, the frame before the
  // eyepieces: no night vision on it) by _GunShare, and its sight's lens (_LensLayer, where _LensMask is) over what lies
  // behind it by _LensShare.
  Pass {
   Cull Off ZWrite Off ZTest Always Blend Off
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
   UNITY_DECLARE_DEPTH_TEXTURE(_DirectGD);
   float4 _DirectGD_TexelSize;
   float4 _DirectPlanes;
   sampler2D _MainTex;
   float4 _MainTex_TexelSize;
   // As NvgDirect.shader has them: the gun's own depth into the main camera's.
   float inverseDepth (float raw) {
    #if !defined(UNITY_REVERSED_Z)
    raw = 1 - raw;
    #endif
    return raw * (_DirectPlanes.x - _DirectPlanes.y) + _DirectPlanes.y;
   }
   float mainDepth (float inverse) {
    float limit = _DirectPlanes.z, knee = limit * 0.7;
    if (inverse > knee)
     inverse = knee + (limit - knee) * (1 - exp((knee - inverse) / (limit - knee)));
    float d = saturate((inverse - _DirectPlanes.w) / (_DirectPlanes.z - _DirectPlanes.w));
    #if !defined(UNITY_REVERSED_Z)
    d = 1 - d;
    #endif
    return d;
   }
   bool shownAt (float raw) {
    #if defined(UNITY_REVERSED_Z)
    return raw > 0;
    #else
    return raw < 1;
    #endif
   }
   // The gun seen here (drawn here, and nothing the camera has before it: the device).
   bool gunAt (float2 uv) {
    float raw = SAMPLE_DEPTH_TEXTURE_LOD(_DirectGD, float4(uv, 0, 0));
    if (!shownAt(raw))
     return false;
    // What the camera has there is the gun put in (its depth is the gun's): not where it was left out (its sight's
    // lens), nor where something else stood before it.
    float scene = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0)), gun = mainDepth(inverseDepth(raw));
    return abs(gun - scene) <= max(gun * 0.002, 0.00002);
   }
   sampler2D _Other, _LensLayer, _LensMask, _BareLasers;
   // (SPT 5.0.0: the gun's colours after the game's own grading, which the frame has had by now; _Other is from before it
   // and says only where the gun is.)
   sampler2D _BareLit;
   float _GunShare, _LensShare, _WindowShare;
   // A sight's window on the bare eye's gun (a holographic or red-dot sight's glass, _WindowMask): that eye sees through
   // it bare, so there the frame from before the eyepieces (_SceneBare, no night vision) is laid over their picture by
   // the lens's share: the two eyes' views one over the other, as at a scope's lens.
   sampler2D _WindowMask, _SceneBare;
   // Each eye's own world there, the two standing apart as two eyes' views do: each layer is the camera's frame moved over
   // by how far that eye is from the camera and by the depth of what is seen at this pixel (_WindowWorld: x for the bare
   // eye's layer, w for the goggle eye's, each half the eye's distance across times the projection's scale, 0 for the eye
   // the camera is; y, z a raw depth to metres; _WindowDepth). By this pixel's own depth, one step: a window looks out on
   // what is far, and that needs no search (searched along the line of sight, the gun round the window got in the way).
   // Nothing counts as nearer than two metres, so the gun's own edge cannot throw it far over.
   sampler2D_float _WindowDepth;
   float4 _WindowWorld;
   float2 windowWorld (float2 uv, float k) {
    float metres = max(1 / (_WindowWorld.y * tex2Dlod(_WindowDepth, float4(uv, 0, 0)).r + _WindowWorld.z), 2);
    return saturate(uv + float2(k / metres, 0));
   }
   float4 frag (v2f_img i) : SV_Target {
    float4 c = tex2D(_MainTex, i.uv);
    // The bare eye's sight's lens while it aims: only the sight's picture there for that eye.
    if (tex2D(_LensMask, i.uv).r > 0.5) {
     c.rgb = lerp(c.rgb, tex2D(_LensLayer, i.uv).rgb, _LensShare);
     return c;
    }
    // The bare eye's gun (pass 3: in alpha where it is), and its lasers as that eye sees them.
    // (Drawn unjittered: NightVisionDirect.DrawGun.)
    float2 at = i.uv;
    float4 g = float4(tex2D(_BareLit, at).rgb, tex2D(_Other, at).a);
    if (tex2D(_WindowMask, at).r > 0.5)
    {
     float3 goggle = tex2Dlod(_MainTex, float4(windowWorld(at, _WindowWorld.w), 0, 0)).rgb;
     float3 bare = tex2Dlod(_SceneBare, float4(windowWorld(at, _WindowWorld.x), 0, 0)).rgb;
     // (By as much as that gun is there, _WindowShare: whole while the gun faded away as the aim was let go, the window
     // stayed, a sharp hole in the goggle's picture where the sight had been: the user's, 2026-11-19.)
     c.rgb = lerp(c.rgb, lerp(goggle, bare, _LensShare), (1 - saturate(g.a)) * _WindowShare);
    }
    c.rgb = lerp(c.rgb, g.rgb, _GunShare * saturate(g.a));
    c.rgb += tex2D(_BareLasers, at).rgb * _GunShare;
    return c;
   }
   ENDCG
  }
  // 3: the bare eye's gun whole, out of the frame it was put into on every other pixel (NvgDirect.shader, pass 13): its own
  // pixels as they are, the others made from those next to them; in alpha where it is.
  Pass {
   Cull Off ZWrite Off ZTest Always Blend Off
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
   UNITY_DECLARE_DEPTH_TEXTURE(_DirectGD);
   float4 _DirectGD_TexelSize;
   float4 _DirectPlanes;
   sampler2D _MainTex;
   float4 _MainTex_TexelSize;
   // As NvgDirect.shader has them: the gun's own depth into the main camera's.
   float inverseDepth (float raw) {
    #if !defined(UNITY_REVERSED_Z)
    raw = 1 - raw;
    #endif
    return raw * (_DirectPlanes.x - _DirectPlanes.y) + _DirectPlanes.y;
   }
   float mainDepth (float inverse) {
    float limit = _DirectPlanes.z, knee = limit * 0.7;
    if (inverse > knee)
     inverse = knee + (limit - knee) * (1 - exp((knee - inverse) / (limit - knee)));
    float d = saturate((inverse - _DirectPlanes.w) / (_DirectPlanes.z - _DirectPlanes.w));
    #if !defined(UNITY_REVERSED_Z)
    d = 1 - d;
    #endif
    return d;
   }
   bool shownAt (float raw) {
    #if defined(UNITY_REVERSED_Z)
    return raw > 0;
    #else
    return raw < 1;
    #endif
   }
   // The gun seen here (drawn here, and nothing the camera has before it: the device).
   bool gunAt (float2 uv) {
    float raw = SAMPLE_DEPTH_TEXTURE_LOD(_DirectGD, float4(uv, 0, 0));
    if (!shownAt(raw))
     return false;
    // What the camera has there is the gun put in (its depth is the gun's): not where it was left out (its sight's
    // lens), nor where something else stood before it.
    float scene = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0)), gun = mainDepth(inverseDepth(raw));
    return abs(gun - scene) <= max(gun * 0.002, 0.00002);
   }
   static const float2 around[8] = { float2(1, 0), float2(-1, 0), float2(0, 1), float2(0, -1), float2(1, 1), float2(-1, 1), float2(1, -1), float2(-1, -1) };
   float4 _GunTexel;   // the camera's own pixels (TwoEyes.FillApart: before the upscale)
   sampler2D _GunWhich;   // which eye's gun was put in here (NvgDirect.shader, pass 16): 1 the bare eye's, 0.5 the goggle eye's
   bool bareAt (float2 uv) { return tex2Dlod(_GunWhich, float4(uv, 0, 0)).r > 0.75; }
   float4 frag (v2f_img i) : SV_Target {
    if (!shownAt(SAMPLE_DEPTH_TEXTURE_LOD(_DirectGD, float4(i.uv, 0, 0))))
     return 0;
    if (bareAt(i.uv))
     return float4(tex2D(_MainTex, i.uv).rgb, 1);
    // The four next to it first (the other kind, on a chessboard); the corners only if none of those.
    float3 sum = 0, corners = 0;
    float n = 0, m = 0;
    [unroll] for (int k = 0; k < 8; k++) {
     float2 at = i.uv + around[k] * _GunTexel.xy;
     if (bareAt(at)) {
      float3 v = tex2Dlod(_MainTex, float4(at, 0, 0)).rgb;
      if (k < 4) { sum += v; n += 1; }
      else { corners += v; m += 1; }
     }
    }
    if (n <= 0) { sum = corners; n = m; }
    return n > 0 ? float4(sum / n, 1) : 0;
   }
   ENDCG
  }
  // 4: the frame as the goggle eye alone sees it: where the bare eye's gun was put in, made from the pixels next to it
  // (the goggle eye's).
  Pass {
   Cull Off ZWrite Off ZTest Always Blend Off
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
   UNITY_DECLARE_DEPTH_TEXTURE(_DirectGD);
   float4 _DirectGD_TexelSize;
   float4 _DirectPlanes;
   sampler2D _MainTex;
   float4 _MainTex_TexelSize;
   // As NvgDirect.shader has them: the gun's own depth into the main camera's.
   float inverseDepth (float raw) {
    #if !defined(UNITY_REVERSED_Z)
    raw = 1 - raw;
    #endif
    return raw * (_DirectPlanes.x - _DirectPlanes.y) + _DirectPlanes.y;
   }
   float mainDepth (float inverse) {
    float limit = _DirectPlanes.z, knee = limit * 0.7;
    if (inverse > knee)
     inverse = knee + (limit - knee) * (1 - exp((knee - inverse) / (limit - knee)));
    float d = saturate((inverse - _DirectPlanes.w) / (_DirectPlanes.z - _DirectPlanes.w));
    #if !defined(UNITY_REVERSED_Z)
    d = 1 - d;
    #endif
    return d;
   }
   bool shownAt (float raw) {
    #if defined(UNITY_REVERSED_Z)
    return raw > 0;
    #else
    return raw < 1;
    #endif
   }
   // The gun seen here (drawn here, and nothing the camera has before it: the device).
   bool gunAt (float2 uv) {
    float raw = SAMPLE_DEPTH_TEXTURE_LOD(_DirectGD, float4(uv, 0, 0));
    if (!shownAt(raw))
     return false;
    // What the camera has there is the gun put in (its depth is the gun's): not where it was left out (its sight's
    // lens), nor where something else stood before it.
    float scene = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0)), gun = mainDepth(inverseDepth(raw));
    return abs(gun - scene) <= max(gun * 0.002, 0.00002);
   }
   static const float2 around[8] = { float2(1, 0), float2(-1, 0), float2(0, 1), float2(0, -1), float2(1, 1), float2(-1, 1), float2(1, -1), float2(-1, -1) };
   UNITY_DECLARE_DEPTH_TEXTURE(_DirectHD);
   float _GoggleShare;
   sampler2D _DirectGunLens;
   // The goggle eye's gun put in here (NvgDirect.shader, pass 13: its depth is what the camera has).
   float4 _GunTexel;   // the camera's own pixels (TwoEyes.FillApart: before the upscale)
   sampler2D _GunWhich;   // which eye's gun was put in here (NvgDirect.shader, pass 16): 1 the bare eye's, 0.5 the goggle eye's
   bool bareAt (float2 uv) { return tex2Dlod(_GunWhich, float4(uv, 0, 0)).r > 0.75; }
   bool goggleAt (float2 uv) { float w = tex2Dlod(_GunWhich, float4(uv, 0, 0)).r; return w > 0.25 && w < 0.75; }
   float4 frag (v2f_img i) : SV_Target {
    float4 c = tex2D(_MainTex, i.uv);
    bool bareHere = bareAt(i.uv), goggleHere = goggleAt(i.uv);
    bool goggleCovers = shownAt(SAMPLE_DEPTH_TEXTURE_LOD(_DirectHD, float4(i.uv, 0, 0)));
    // From the pixels next to it (the four first, the corners only if none of those): what lies behind the guns (those
    // with neither put in), and the goggle eye's gun (those with it).
    float3 behind4 = 0, behindC = 0, gun4 = 0, gunC = 0;
    float nb = 0, mb = 0, ng = 0, mg = 0;
    [unroll] for (int k = 0; k < 8; k++) {
     float2 at = i.uv + around[k] * _GunTexel.xy;
     float3 v = tex2Dlod(_MainTex, float4(at, 0, 0)).rgb;
     bool b = bareAt(at), g = goggleAt(at);
     if (!b && !g) { if (k < 4) { behind4 += v; nb += 1; } else { behindC += v; mb += 1; } }
     if (g) { if (k < 4) { gun4 += v; ng += 1; } else { gunC += v; mg += 1; } }
    }
    float3 own = goggleHere ? c.rgb : (ng > 0 ? gun4 / ng : (mg > 0 ? gunC / mg : c.rgb));
    // Behind: this pixel's own where neither gun is put in; else from around; where nothing around has neither, the
    // goggle eye's gun (both guns over it: nothing behind to be seen, the bare eye's laid over after).
    float3 behind = c.rgb;
    if (bareHere || goggleHere)
     behind = nb > 0 ? behind4 / nb : (mb > 0 ? behindC / mb : own);
    // Where the bare eye's gun was put in, what the goggle eye sees is not in the frame: left out (weight 0), filled from
    // around (pass 5), so that the objective's blur does not spread the bare eye's gun into the goggle's picture.
    // Under the bare eye's gun (put in on half the pixels) made from the goggle eye's own pixels next to it; filled from
    // around (pass 5) only where none is.
    float w = bareHere && nb + mb + ng + mg <= 0 ? 0 : 1;
    // Behind the aiming bare eye's sight lens (_DirectGunLens): that eye sees through its sight there, and what the goggle
    // eye's picture adds is what lies beyond, not its own gun (the user's, 2026-11-17).
    float share = tex2Dlod(_DirectGunLens, float4(i.uv, 0, 0)).r > 0.5 ? 0 : _GoggleShare;
    if (!goggleCovers || !goggleHere && ng <= 0 && mg <= 0)
     return float4(behind * w, w);
    return float4(lerp(behind, own, share) * w, w);
   }
   ENDCG
  }
  // 5: the goggle eye's frame with what was left out (pass 4: weight 0 in alpha, colours weighted) filled from around: from
  // the first smaller level of this picture (its mips, made in between) that has some of what was kept.
  Pass {
   Cull Off ZWrite Off ZTest Always Blend Off
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   float4 frag (v2f_img i) : SV_Target {
    float4 s = tex2Dlod(_MainTex, float4(i.uv, 0, 0));
    if (s.a > 0.99)
     return float4(s.rgb / s.a, 1);
    // From the coarsest level to the finest, each laid over by how much of it was kept (the first level found alone came
    // in blocks that jumped as the gun moved, and the objective's blur spread them round it like heat).
    float3 filled = 0;
    float any = 0;
    for (int level = 11; level >= 0; level--) {
     float4 m = tex2Dlod(_MainTex, float4(i.uv, 0, level));
     if (m.a > 0.0001) {
      filled = any > 0 ? lerp(filled, m.rgb / m.a, saturate(m.a * 8)) : m.rgb / m.a;
      any = 1;
     }
    }
    return float4(filled, 1);
   }
   ENDCG
  }
  // 6: not used now (it laid the goggle eye's gun's forward parts back by that gun's share); kept so the passes after it
  // keep their numbers.
  Pass {
   Cull Off ZWrite Off ZTest Always
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   float4 frag (v2f_img i) : SV_Target { return tex2D(_MainTex, i.uv); }
   ENDCG
  }
  // 7: the camera's depth as the goggle eye has it, weighted: where the bare eye's gun was put in (_GunWhich 1) left out, to be
  // filled from around (pass 8) as its picture is (pass 5): the objective's blur goes by the nearest depth about a pixel,
  // and the bare eye's gun's spread its blur round it.
  Pass {
   Cull Off ZWrite Off ZTest Always Blend Off
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
   UNITY_DECLARE_DEPTH_TEXTURE(_DirectHD);
   sampler2D _GunWhich, _DirectGunLens;
   float4 frag (v2f_img i) : SV_Target {
    float which = tex2Dlod(_GunWhich, float4(i.uv, 0, 0)).r;
    bool goggleGun = which > 0.25 && which < 0.75, lens = tex2Dlod(_DirectGunLens, float4(i.uv, 0, 0)).r > 0.5;
    // (Behind the aiming bare eye's sight lens the goggle eye's gun is not seen, pass 4: its depth left out too.)
    float w = which > 0.75 || goggleGun && lens ? 0 : 1;
    // Where the goggle eye's gun stands but this pixel was given neither gun (the chessboard's other kind, the bare eye's
    // gun not there): the frame has what lies behind, far, and the gun's depth was a chessboard of near and far, which the
    // objective's blur, reading a pixel and its corners (all of one kind), took for far on half of them, and lost. Left
    // out too, filled from the gun's own pixels next to it.
    float rawH = SAMPLE_DEPTH_TEXTURE_LOD(_DirectHD, float4(i.uv, 0, 0));
    #if defined(UNITY_REVERSED_Z)
    bool goggleCovers = rawH > 0;
    #else
    bool goggleCovers = rawH < 1;
    #endif
    if (which < 0.25 && goggleCovers && !lens)
     w = 0;
    return float4(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(i.uv, 0, 0)) * w, w, 0, 0);
   }
   ENDCG
  }
  // 8: that depth filled from around (its mips made in between): from the first smaller level that has some of what was kept.
  Pass {
   Cull Off ZWrite Off ZTest Always Blend Off
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   float4 frag (v2f_img i) : SV_Target {
    float2 s = tex2Dlod(_MainTex, float4(i.uv, 0, 0)).rg;
    if (s.y > 0.99)
     return s.x / s.y;
    // As the picture is filled (pass 5): coarsest to finest, each by how much of it was kept.
    float filled = 0, any = 0;
    for (int level = 11; level >= 0; level--) {
     float2 m = tex2Dlod(_MainTex, float4(i.uv, 0, level)).rg;
     if (m.y > 0.0001) {
      filled = any > 0 ? lerp(filled, m.x / m.y, saturate(m.y * 8)) : m.x / m.y;
      any = 1;
     }
    }
    return filled;
   }
   ENDCG
  }
  // 9: the bare eye's gun (pass 3, this frame's: its pixels drawn on half the chessboard, the others made from them) gathered
  // over frames: what it had last frame, followed along its own motion (_BareMotion) and kept within what this frame has about
  // the pixel, eased toward this frame's. It is laid over after the frame is smoothed over frames, so its light's grain and
  // the chessboard (turned over every frame) are smoothed here.
  Pass {
   Cull Off ZWrite Off ZTest Always Blend Off
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   sampler2D _MainTex, _BareHistory, _BareMotion, _GunWhich;
   float4 _GunTexel;
   float _BareHistoryOn;
   float4 frag (v2f_img i) : SV_Target {
    float4 now = tex2Dlod(_MainTex, float4(i.uv, 0, 0));
    if (now.a < 0.5 || _BareHistoryOn < 0.5)
     return now;
    float3 lo = now.rgb, hi = now.rgb;
    [unroll] for (int y = -1; y <= 1; y++)
     [unroll] for (int x = -1; x <= 1; x++) {
      float4 n = tex2Dlod(_MainTex, float4(i.uv + float2(x, y) * _GunTexel.xy, 0, 0));
      if (n.a > 0.5) {
       lo = min(lo, n.rgb);
       hi = max(hi, n.rgb);
      }
     }
    float2 was = i.uv - tex2Dlod(_BareMotion, float4(i.uv, 0, 0)).xy;
    if (any(was < 0) || any(was > 1))
     return now;
    float4 h = tex2Dlod(_BareHistory, float4(was, 0, 0));
    if (h.a < 0.5)
     return now;
    // This frame's own drawn pixels count more than those made from them.
    bool drawn = tex2Dlod(_GunWhich, float4(i.uv, 0, 0)).r > 0.75;
    return float4(lerp(clamp(h.rgb, lo, hi), now.rgb, drawn ? 0.3 : 0.15), now.a);
   }
   ENDCG
  }
  // 10: the bare eye's gun's picture (pass 9: its colour, where it is in alpha) blurred along one line (_BlurStep, uv from
  // one sample to the next; across and then down): each sample by how much of the gun it has, so nothing from outside
  // the gun darkens it, and the gun's edge spreads out with it.
  Pass {
   Cull Off ZWrite Off ZTest Always Blend Off
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   float4 _BlurStep;
   static const float weights[5] = { 0.2270, 0.1945, 0.1216, 0.0541, 0.0162 };
   float4 frag (v2f_img i) : SV_Target {
    float4 c = tex2Dlod(_MainTex, float4(i.uv, 0, 0));
    float3 sum = c.rgb * c.a * weights[0];
    float cover = c.a * weights[0];
    [unroll] for (int k = 1; k < 5; k++) {
     float4 a = tex2Dlod(_MainTex, float4(i.uv + _BlurStep.xy * k, 0, 0));
     float4 b = tex2Dlod(_MainTex, float4(i.uv - _BlurStep.xy * k, 0, 0));
     sum += (a.rgb * a.a + b.rgb * b.a) * weights[k];
     cover += (a.a + b.a) * weights[k];
    }
    return cover > 0.0001 ? float4(sum / cover, cover) : float4(0, 0, 0, 0);
   }
   ENDCG
  }
  // 11: a magnified sight's lens, its mesh drawn over the frame the tube is given: what is there at _SightLight of its light
  // (EyepieceScope.cs). Not where something nearer stands before it (the eyepiece's rim, as the gun sways): its own distance
  // against the frame's depth, which is drawn jittered and may be smaller than the frame.
  Pass {
   Cull Off ZWrite Off ZTest Always Blend Zero SrcColor
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
   float _SightLight;
   float4 _SightFrame;   // xy one over the frame's size, zw where in the depth the frame's point is, from it
   float4 _SightMetres;  // a raw depth to metres: 1 / (x * raw + y)
   struct v2f { float4 pos : SV_POSITION; float ahead : TEXCOORD0; };
   v2f vert (float4 vertex : POSITION) {
    v2f o;
    o.pos = UnityObjectToClipPos(vertex);
    o.ahead = -UnityObjectToViewPos(vertex).z;
    return o;
   }
   float4 frag (v2f i) : SV_Target {
    float raw = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(i.pos.xy * _SightFrame.xy + _SightFrame.zw, 0, 0));
    if (1 / (_SightMetres.x * raw + _SightMetres.y) < i.ahead - 0.004)
     discard;
    return float4(_SightLight.xxx, 1);
   }
   ENDCG
  }
  // 12: the light that reaches the tubes with the lasers' (_IrBeams, EyepieceLasers.cs) and the infrared lights' (_IrLit,
  // EyepieceIrLights.cs) added. Far past where the
  // tube is white, at most: more would only be spread by the near blur.
  Pass {
   Cull Off ZWrite Off ZTest Always Blend Off
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   sampler2D _MainTex, _IrBeams, _IrLit;
   float4 frag (v2f_img i) : SV_Target {
    float4 c = tex2D(_MainTex, i.uv);
    return float4(c.rgb + min(tex2D(_IrBeams, i.uv).rgb + tex2D(_IrLit, i.uv).rgb, 8), c.a);
   }
   ENDCG
  }
  // 13: a screen's own mark over its picture, texel for texel (ScreenMark.cs). A triangle of its own, so that nothing of the
  // camera it is asked for in is touched.
  Pass {
   Cull Off ZWrite Off ZTest Always
   Blend SrcAlpha OneMinusSrcAlpha, Zero One
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   sampler2D _ScreenMark;
   struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
   v2f vert (uint id : SV_VertexID) {
    v2f o;
    float2 at = float2((id << 1) & 2, id & 2);
    o.pos = float4(at * float2(2, -2) + float2(-1, 1), 0.5, 1);
    o.uv = at;
    return o;
   }
   float4 frag (v2f i) : SV_Target { return tex2D(_ScreenMark, i.uv); }
   ENDCG
  }
  // 14: a magnified sight's lens as it is seen, for the near blur (EyepieceDefocus.cs): how much of each point is the lens and
  // not the sight's own rim before it. Its mesh is wider than the opening (the Razor's: 20.9 mm against 18.8), and by the mesh
  // alone a tenth of the rim counted as the picture and stayed sharp. Over the depth's own texels, each at the picture's point it
  // shows (its centre less the jitter), by a tent three texels wide: an edge that stands still however the depth is jittered.
  Pass {
   Cull Off ZWrite Off ZTest Always Blend Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
   float4 _SightFrame, _SightMetres;   // as in pass 11
   float4 _SightDepth;                 // the depth's width and height, and one over each
   struct v2f { float4 pos : SV_POSITION; float ahead : TEXCOORD0; };
   v2f vert (float4 vertex : POSITION) {
    v2f o;
    o.pos = UnityObjectToClipPos(vertex);
    o.ahead = -UnityObjectToViewPos(vertex).z;
    return o;
   }
   float4 frag (v2f i) : SV_Target {
    float2 at = (i.pos.xy * _SightFrame.xy + _SightFrame.zw) * _SightDepth.xy - 0.5;
    float2 first = floor(at) - 1;
    float open = 0, total = 0;
    [unroll] for (int y = 0; y < 4; y++)
     [unroll] for (int x = 0; x < 4; x++) {
      float2 texel = first + float2(x, y);
      float2 far = saturate(1 - abs(texel - at) / 1.5);
      float w = far.x * far.y;
      float raw = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4((texel + 0.5) * _SightDepth.zw, 0, 0));
      open += w * (1 / (_SightMetres.x * raw + _SightMetres.y) >= i.ahead - 0.0015 ? 1 : 0);
      total += w;
     }
    return open / max(total, 1e-4);
   }
   ENDCG
  }
  // 15: tritium vials' discs, added to the light the tubes are given, each a square of its own three radii wide
  // (EyepieceTritium.cs): a disc as wide as the aperture spreads it, its edge a little soft, a little brighter toward the
  // middle (the lens's own aberration), with a faint glow about it as the tube spreads a bright light.
  Pass {
   Cull Off ZWrite Off ZTest Always Blend One One, Zero One
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
   sampler2D _VialWay;    // a tile a vial, side by side: 1 where something of the gun is in the way to that point's own place in the aperture
   float4 _Vials[16];     // xy the vial's place in the frame (0 to 1), z its disc's radius (pixels), w its light
   float4 _VialTint[16];  // rgb its colour, a its depth (m) where the frame itself tells whether it is hidden, else 0
   float4 _VialFrame;     // xy the frame's size, zw where in the depth the frame's point is, from it
   float4 _SightMetres;   // as in pass 11
   struct v2f { float4 pos : SV_POSITION; float2 off : TEXCOORD0; nointerpolation float2 which : TEXCOORD1; };
   static const float2 corners[6] = { float2(-3, -3), float2(3, -3), float2(3, 3), float2(-3, -3), float2(3, 3), float2(-3, 3) };
   v2f vert (uint id : SV_VertexID) {
    v2f o;
    uint k = id / 6;
    float4 vial = _Vials[k];
    o.off = corners[id % 6];
    float2 uv = vial.xy + o.off * vial.z / _VialFrame.xy;
    o.pos = float4(uv.x * 2 - 1, 1 - uv.y * 2, 0.5, 1);
    float shown = 1;
    if (_VialTint[k].a > 0) {
     shown = 0;
     for (int y = -1; y <= 1; y++)
      for (int x = -1; x <= 1; x++) {
       float raw = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(vial.xy + _VialFrame.zw + float2(x, y) / _VialFrame.xy, 0, 0));
       shown += 1 / (_SightMetres.x * raw + _SightMetres.y) > _VialTint[k].a - 0.02 ? 1.0 / 9 : 0;
      }
    }
    o.which = float2(k, shown);
    return o;
   }
   float4 frag (v2f i) : SV_Target {
    int k = (int)(i.which.x + 0.5);
    float4 vial = _Vials[k];
    float r = max(vial.z, 1), d = length(i.off);
    if (d > 3)
     return 0;
    float2 across = d > 1 ? i.off / d : i.off;
    float way = 0;
    if (_VialTint[k].a <= 0)
     // (the vial a couple of millimetres wide, not a point: what stands in its way has a soft edge)
     for (int y = -1; y <= 1; y++)
      for (int x = -1; x <= 1; x++) {
       float2 local = clamp((across + float2(x, y) * 0.07) * 0.5 + 0.5, 0.5 / 64, 1 - 0.5 / 64);
       way += tex2Dlod(_VialWay, float4((k + local.x) / 16, local.y, 0, 0)).r / 9;
      }
    float disc = saturate((1 - d) / max(0.12, 1.5 / r) + 0.5);
    float core = 1 + 0.35 * saturate(1 - d * d);
    float glow = 0.12 * exp(-max(d - 1, 0) / 0.25);
    return float4(_VialTint[k].rgb * vial.w * i.which.y * (1 - way) * (disc * core + glow), 0);
   }
   ENDCG
  }
  // 16: a bare screen's light held at the tube's white, _SightLight in each colour (EyepieceScope.cs); as pass 11 but for that.
  Pass {
   Cull Off ZWrite Off ZTest Always Blend One One BlendOp Min
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
   float _SightLight;
   float4 _SightFrame;   // xy one over the frame's size, zw where in the depth the frame's point is, from it
   float4 _SightMetres;  // a raw depth to metres: 1 / (x * raw + y)
   struct v2f { float4 pos : SV_POSITION; float ahead : TEXCOORD0; };
   v2f vert (float4 vertex : POSITION) {
    v2f o;
    o.pos = UnityObjectToClipPos(vertex);
    o.ahead = -UnityObjectToViewPos(vertex).z;
    return o;
   }
   float4 frag (v2f i) : SV_Target {
    float raw = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(i.pos.xy * _SightFrame.xy + _SightFrame.zw, 0, 0));
    if (1 / (_SightMetres.x * raw + _SightMetres.y) < i.ahead - 0.004)
     discard;
    return float4(_SightLight.xxx, 1);
   }
   ENDCG
  }
 }
}

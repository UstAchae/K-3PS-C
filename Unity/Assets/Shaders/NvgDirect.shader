// The device, drawn apart for each eye into G-buffers of its own, put into the main camera's: the left's on the left, the
// right's on the right, eased from one to the other across the strip in the middle, as the composite does the eyes' views.
// What is seen through a lens is left out (as NvgEyeOptics does), so the scene stays there for the lenses' picture.
// The device is drawn with a near plane of its own: its depth is turned into the main camera's here, what is nearer than
// that camera's near plane kept at it, so nothing of it is cut off and the main camera's own plane is left as it is.
Shader "Justachae/NVG/Direct" {
 CGINCLUDE
 #include "UnityCG.cginc"
 sampler2D _DirectL0, _DirectL1, _DirectL2, _DirectL3, _DirectR0, _DirectR1, _DirectR2, _DirectR3, _DirectLens0, _DirectLens1;
 // Each eye's glass map (NightVisionEyes.cs: where that eye looks at an eyepiece's glass at all).
 sampler2D _DirectGlass0, _DirectGlass1;
 UNITY_DECLARE_DEPTH_TEXTURE(_DirectLD);
 UNITY_DECLARE_DEPTH_TEXTURE(_DirectRD);
 UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
 float _DirectSplit, _DirectStrip, _DirectBehind;
 float4x4 _EyeInvVP0, _EyeInvVP1;
 float4 _TubeField, _TubeAxis0, _TubeAxis1, _TubeAxis2, _TubeAxis3;
 float4 _EyeAim0, _EyeAim1;   // as the composite's (NvgEyes.cginc)
 // (As NvgEyes.cginc's.)
 // A device whose picture is a screen behind its eyepieces, not a tube's cone (the T-7's): the field a rectangle about
 // the axis, level with the camera. _TubeRect: x, y the tangents of its half width and half height, z how far inside
 // its edge (in tangent) it starts to fade; x 0: a cone (_TubeField). _TubeUp: the camera's up (world).
 float4 _TubeRect, _TubeUp;
 float tubeField (float3 ray, float3 axis) {
  if (_TubeRect.x <= 0) return smoothstep(_TubeField.x, _TubeField.y, dot(ray, axis));
  float along = dot(ray, axis);
  if (along <= 1e-4) return 0;
  float3 up = normalize(_TubeUp.xyz - axis * dot(_TubeUp.xyz, axis));
  float3 right = cross(up, axis);
  float2 at = abs(float2(dot(ray, right), dot(ray, up))) / along;
  float2 edge = 1 - smoothstep(_TubeRect.xy - _TubeRect.z, _TubeRect.xy, at);
  return edge.x * edge.y;
 }
 float4 _DirectInset;    // how far past the lens's edge the device goes, as a share of the frame
 float4 _DirectPlanes;   // x its near plane's 1/depth, y its far plane's, z the main camera's near plane's, w its far plane's

 // 1/depth from the device's own depth.
 float inverseDepth (float raw) {
  #if !defined(UNITY_REVERSED_Z)
  raw = 1 - raw;
  #endif
  return raw * (_DirectPlanes.x - _DirectPlanes.y) + _DirectPlanes.y;
 }

 // The main camera's depth at that. What is nearer than its near plane cannot be held as it is: all of it held at the plane, lit there, with
 // a hard edge where that began, the edge of the device flickered as the frame's jitter moved it. So what comes near is eased in toward
 // the plane instead, in its order, never reaching it.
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

 struct v2f { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; };

 v2f vert (float4 v : POSITION) {
  v2f o;
  o.pos = float4(v.xy, UNITY_NEAR_CLIP_VALUE, 1);
  o.screen = ComputeScreenPos(o.pos);
  return o;
 }

 // Well within a lens: all round this pixel too. The device goes on a few pixels past the lens's edge, under the
 // composite's glass: the main camera's frame is jittered and upscaled, the lens's edge is not, and a gap between the two
 // showed the bare scene, flickering.
 // By what the composite shows there: a lens's map as far as its tube's field reaches (NvgEyes.cginc), not the map alone,
 // which goes on past it over the housing.
 bool open (sampler2D map, float2 uv, float4 fields) {
  return dot(tex2D(map, uv) * fields, 1) > 0.01;
 }

 bool within (sampler2D map, float2 uv, float4x4 inverse, float4 aim) {
  float4 far = mul(inverse, float4(uv * 2 - 1, 1, 1));
  float3 ray = normalize(normalize(far.xyz / far.w) + aim.xyz);
  float4 fields = float4(tubeField(ray, _TubeAxis0.xyz), tubeField(ray, _TubeAxis1.xyz), tubeField(ray, _TubeAxis2.xyz), tubeField(ray, _TubeAxis3.xyz));
  if (!open(map, uv, fields)) return false;
  float2 d = _DirectInset.xy;
  return open(map, uv + float2(d.x, 0), fields) && open(map, uv - float2(d.x, 0), fields)
      && open(map, uv + float2(0, d.y), fields) && open(map, uv - float2(0, d.y), fields)
      && open(map, uv + d, fields) && open(map, uv - d, fields)
      && open(map, uv + float2(d.x, -d.y), fields) && open(map, uv + float2(-d.x, d.y), fields);
 }

 // Drawn there. (_DirectOnce: a pixel that is the other half's is closed to this half's depth by a value at the very near
 // plane, pass 22: nothing drawn there either.)
 float _DirectOnce;
 bool shown (float raw) {
  #if defined(UNITY_REVERSED_Z)
  return raw > 0 && !(_DirectOnce > 0.5 && raw >= 1);
  #else
  return raw < 1 && !(_DirectOnce > 0.5 && raw <= 0);
  #endif
 }

 // How much of the device is here, and how far over to the right eye's it is. As the eyes' pictures were eased into each other:
 // the left eye's on the left of the line, the right's on the right, each by its share across the strip about it, and through a
 // lens that eye has nothing of the device. All that goes past the line is gone.
 // A goggle before one eye, the bare eye aiming: the two eyes' views of the device not side by side but one over the other,
 // all over the frame. All of how is given (TwoEyes.Device, TwoEyesBlend.cs), nothing of it worked out here:
 //   _DirectOver.x  how far they are laid so (0: side by side, as for any goggle);
 //   _DirectOver.y  how much of the goggle eye's view is seen then, .z of the bare eye's (the greater leads: whole, on top);
 //   _DirectOver.w  how much of the bare eye's view is put in within the goggle eye's eyepiece;
 //   _DirectBareRight  which of the two views is the bare eye's (0 the left's, 1 the right's).
 float4 _DirectOver;
 float _DirectBareRight;   // the bare eye's side of the device's two views: 0 the left's, 1 the right's
 float coverage (float2 uv, float rawL, float rawR, out float toRight) {
  float t = smoothstep(_DirectSplit - _DirectStrip * 0.5, _DirectSplit + _DirectStrip * 0.5, uv.x);
  bool inL = within(_DirectLens0, uv, _EyeInvVP0, _EyeAim0), inR = within(_DirectLens1, uv, _EyeInvVP1, _EyeAim1);
  bool hasL = shown(rawL), hasR = shown(rawR);
  float c = 0, side = t;
  if (_DirectOver.x > 0) {
   bool bareRight = _DirectBareRight > 0.5, bareLeads = _DirectOver.z > _DirectOver.y;
   bool inGoggle = bareRight ? inL : inR;
   bool hasGoggle = bareRight ? hasL : hasR, hasBare = bareRight ? hasR : hasL;
   float tBare = bareRight ? t : 1 - t;
   // The goggle eye's view: not in its eyepiece's mouth, left open for its picture.
   float sGoggle = hasGoggle && !inGoggle ? lerp(1 - tBare, _DirectOver.y, _DirectOver.x) : 0;
   // The bare eye's view: with a dark glass where that eye looks at an eyepiece's glass (its glass map): the model's own
   // glass is see-through and is not drawn with the rest, and down the tube's middle there was a round hole (pickedDepth
   // gives it a depth; the G-buffers have nothing there: black).
   bool glassBare = (bareRight ? tex2D(_DirectGlass1, uv).r : tex2D(_DirectGlass0, uv).r) > 0.02;
   float sBare = hasBare || glassBare ? lerp(tBare, _DirectOver.z, _DirectOver.x) : 0;
   // Within the goggle eye's eyepiece only by as much as is given: the picture is made from the frame there, and laid over
   // it. (Put in there while the picture was still laid over it, the picture was made from a frame with the device smeared
   // across the eyepiece, sharp only through the hole down that view's tube: the hole of 2026-11-20.)
   if (inGoggle)
    sBare *= _DirectOver.w;
   // Through the goggle eye's eyepiece, that eye leading, nothing of either: the composite shows the eyepiece there whole.
   if (bareLeads || !inGoggle) {
    float leading = bareLeads ? sBare : sGoggle, other = bareLeads ? sGoggle : sBare;
    bool leadingHere = leading > 0 && leading >= other;
    c = leadingHere ? leading : max(other, 0);
    if (c > 0)
     side = (leadingHere == bareLeads) == bareRight ? 1 : 0;
   }
  } else {
   // Through either eye's lens here, nothing of the device: the lenses' picture is made from this frame, and the composite
   // shows the lens there whole.
   bool throughLens = (t < 1 && inL) || (t > 0 && inR);
   bool left = t < 1 && hasL, right = t > 0 && hasR;
   if (!throughLens) {
    if (left && right) c = 1;
    else if (left) { side = 0; c = 1 - t; }
    else if (right) { side = 1; c = t; }
   }
  }
  toRight = side;
  return c;
 }

 // A half fading away is kept whole at some pixels and left out at the others, more of them left out the further it fades. Mixed
 // into the G-buffer it had no depth of its own: the lights took it for what lay behind, and the strip ended in a hard edge.
 bool kept (float2 pixel, float c) {
  if (c >= 1) return true;
  if (c <= 0) return false;
  static const float grid[16] = { 0.5, 8.5, 2.5, 10.5, 12.5, 4.5, 14.5, 6.5, 3.5, 11.5, 1.5, 9.5, 15.5, 7.5, 13.5, 5.5 };
  int x = (int)fmod(pixel.x, 4), y = (int)fmod(pixel.y, 4);
  return c * 16 > grid[y * 4 + x];
 }

 // _DirectOnce: both halves in one set of G-buffers, the model as if pressed together at the line between them. Each pixel is
 // one half's or the other's before anything is drawn (pass 22 closes it to the other), across the strip by the same pattern
 // the halves are eased by. By the texel of the device's textures, the same where they are drawn and where they are read.
 float4 _DirectSize;   // of them, in pixels
 bool ownerRight (float2 texel) {
  float x = (floor(texel.x) + 0.5) / _DirectSize.x;
  return kept(floor(texel), smoothstep(_DirectSplit - _DirectStrip * 0.5, _DirectSplit + _DirectStrip * 0.5, x));
 }

 // Whether this pixel has the device, and whose: each pixel one eye's whole, more of them the other's across the strip. Evened over
 // the pattern once all is lit (pass 2), that is the two eyes' lit pictures eased into each other, as the eyes' cameras were.
 float _DirectSeeThrough;   // the device seen through, all over (F12): 0 solid
 // How much of the device is seen (that setting); less than all, it is put in on every other pixel and evened (pass 2).
 float monocularShown (float2 uv) { return 1 - saturate(_DirectSeeThrough); }
 bool fadingAt (float2 uv) { return monocularShown(uv) < 0.999; }
 // Every other pixel, as on a chessboard: across a monocular's fade those have the device, the others what lies behind.
 bool checker (float2 pixel) { return fmod(floor(pixel.x) + floor(pixel.y), 2) < 0.5; }
 // The gun drawn here (passes 13-15): its own G-buffers and depth, how much of it is seen (1 solid).
 sampler2D _DirectG0, _DirectG1, _DirectG2, _DirectG3;
 UNITY_DECLARE_DEPTH_TEXTURE(_DirectGD);
 float _DirectGunShown;
 // Both guns seen (TwoEyes.BothGuns): the goggle eye's too, on the other pixels.
 sampler2D _DirectH0, _DirectH1, _DirectH2, _DirectH3;
 UNITY_DECLARE_DEPTH_TEXTURE(_DirectHD);
 float _DirectGoggleShown;
 sampler2D _DirectGunLens;   // where the gun's sight's lens is, from the bare eye (pass 15): the gun left out there
 float4 _DirectGunTexel;
 bool gunPicked (float2 pixel, float raw) {
  if (!shown(raw) || _DirectGunShown <= 0)
   return false;
  if (tex2Dlod(_DirectGunLens, float4(pixel * _DirectGunTexel.xy, 0, 0)).r > 0.5)
   return false;
  return _DirectGunShown >= 0.999 || checker(pixel);
 }

 // Both guns seen: which eye's gun this pixel is given (1 the bare eye's, 2 the goggle eye's, 0 neither) and its depth. The
 // aiming eye's gun wherever it is, whole (sharp; it is solid); the other's on its half of the chessboard where the aiming
 // eye's is not (it is seen through: taken apart with what lies behind it, TwoEyes.cs). One gun alone: as gunPicked.
 float _DirectBareAims;
 int gunOf (float2 pixel, float2 uv, out float raw) {
  float rawB = SAMPLE_DEPTH_TEXTURE(_DirectGD, uv);
  bool bare = shown(rawB) && _DirectGunShown > 0 && tex2Dlod(_DirectGunLens, float4(pixel * _DirectGunTexel.xy, 0, 0)).r <= 0.5;
  raw = rawB;
  if (_DirectGoggleShown <= 0)
   return bare && (_DirectGunShown >= 0.999 || checker(pixel)) ? 1 : 0;
  float rawG = SAMPLE_DEPTH_TEXTURE(_DirectHD, uv);
  // (The chessboard as it is every frame: turned over from frame to frame, under the bare eye's gun, seen through, the
  // goggle eye's picture was its own at a pixel one frame and made from those next to it the next.)
  bool goggle = shown(rawG), even = fmod(floor(pixel.x) + floor(pixel.y), 2) < 0.5;
  if (_DirectBareAims > 0.5) {
   // The bare eye aims: its gun on one kind of the chessboard, the goggle eye's (seen through) on the other, what lies
   // behind wherever either is not: under the bare eye's gun the goggle eye's own view is kept on half the pixels (made
   // whole from them, TwoEyes.cs), not guessed (filled from around, it showed round the gun as a blurred outline).
   if (even) return bare ? 1 : 0;
   if (goggle) { raw = rawG; return 2; }
  } else {
   if (goggle) { raw = rawG; return 2; }
   if (bare && even) return 1;
  }
  return 0;
 }

 bool pick (float2 pixel, float2 uv, float rawL, float rawR, out float toRight) {
  float c = coverage(uv, rawL, rawR, toRight);
  if (_DirectOnce > 0.5) {
   bool right = ownerRight(uv * _DirectSize.xy);
   toRight = right ? 1 : 0;
   return c > 0 && shown(right ? rawR : rawL);
  }
  if (c <= 0)
   return false;
  // A G-buffer has no see-through. Across a monocular's fade every other pixel has the device, whole, the eyes' halves mixed in by
  // their shares; once lit, each pixel gets the device's light from the pixels that have it and what lies behind from the others,
  // mixed by how much of the device shows (pass 2). Kept and left out by a coarser pattern and evened over it, the fade showed its
  // squares, what lay behind blurred with it.
  if (fadingAt(uv))
   return checker(pixel);
  if (toRight > 0 && toRight < 1) {
   toRight = kept(pixel, toRight) ? 1 : 0;
   return true;
  }
  return kept(pixel, c);
 }
 // The main camera's depth of this pixel's device.
 // (Where nothing of that eye's device was drawn but it is taken to be there, its eyepiece's glass, coverage: 6 cm off,
 // about where an eyepiece's glass is.)
 float pickedDepth (float rawL, float rawR, float toRight) {
  float left = shown(rawL) ? inverseDepth(rawL) : 1 / 0.06, right = shown(rawR) ? inverseDepth(rawR) : 1 / 0.06;
  return mainDepth(lerp(left, right, toRight));
 }

 // Whether the device stands before a gun here (gun: its depth as the main camera's): behind whichever of the device is
 // here. But with the two eyes' views of the device one over the other (_DirectOver), either eye's gun only behind the
 // device as the leading eye sees it, which is whole; not behind the other eye's view of it, which is seen through
 // (behind any of the device, the leading bare eye's gun was cut away where the goggle eye's view of the device lay, and
 // the goggle eye's gun was left only within its eyepiece: the user's, 2026-11-19).
 bool deviceNearer (float raw, bool lens, float gun) {
  bool nearer = false;
  if (shown(raw) && !lens) {
   float device = mainDepth(inverseDepth(raw));
   #if defined(UNITY_REVERSED_Z)
   nearer = device > gun;
   #else
   nearer = device < gun;
   #endif
  }
  return nearer;
 }
 bool deviceBefore (float2 uv, bool bareGun, float gun) {
  float rawL = SAMPLE_DEPTH_TEXTURE(_DirectLD, uv), rawR = SAMPLE_DEPTH_TEXTURE(_DirectRD, uv), toRight;
  bool leadRight = (_DirectOver.z > _DirectOver.y) == (_DirectBareRight > 0.5);   // the leading eye's view: the right's
  bool before = false;
  if (_DirectOver.x > 0) {
   bool lens = leadRight ? within(_DirectLens1, uv, _EyeInvVP1, _EyeAim1) : within(_DirectLens0, uv, _EyeInvVP0, _EyeAim0);
   before = deviceNearer(leadRight ? rawR : rawL, lens, gun);
  } else if (coverage(uv, rawL, rawR, toRight) > 0) {
   float device = pickedDepth(rawL, rawR, toRight);
   #if defined(UNITY_REVERSED_Z)
   before = device > gun;
   #else
   before = device < gun;
   #endif
  }
  return before;
 }

 // Not behind what the main camera has there (the helmet's brim stands before the device), for what comes once the camera's depth
 // texture is made. Either eye's: across the strip each pixel may be the one's or the other's.
 bool notCovered (float2 uv, float rawL, float rawR) {
  float scene = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv);
  if (_DirectOnce > 0.5) {
   #if defined(UNITY_REVERSED_Z)
   float none = 0;
   #else
   float none = 1;
   #endif
   if (!shown(rawL)) rawL = none;
   if (!shown(rawR)) rawR = none;
  }
  #if defined(UNITY_REVERSED_Z)
  return max(mainDepth(inverseDepth(rawL)), mainDepth(inverseDepth(rawR))) >= scene - 0.001;
  #else
  return min(mainDepth(inverseDepth(rawL)), mainDepth(inverseDepth(rawR))) <= scene + 0.001;
  #endif
 }

 // Through a lens on this side of the line between the eyes: the left eye's left of it, the right's right (drawn first).
 bool throughOwnLens (float2 uv) {
  return uv.x < _DirectSplit ? within(_DirectLens0, uv, _EyeInvVP0, _EyeAim0) : within(_DirectLens1, uv, _EyeInvVP1, _EyeAim1);
 }
 #if defined(UNITY_REVERSED_Z)
 #define FAR_CLIP 0
 #else
 #define FAR_CLIP 1
 #endif

 ENDCG
 SubShader {
  Pass {
   Cull Off ZWrite On ZTest LEqual
   // Lit as anything the main camera draws, as the device is when it is up. All of the stencil: the other bits are what lay behind it (the gun, the hands), and the light passes go by them.
   Stencil { Ref [_DirectStencilRef] WriteMask 255 Comp Always Pass Replace }
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   struct output {
    float4 g0 : SV_Target0;
    float4 g1 : SV_Target1;
    float4 g2 : SV_Target2;
    float4 g3 : SV_Target3;
    float depth : SV_Depth;
   };

   output frag (v2f i) {
    float2 uv = i.screen.xy / i.screen.w;
    float rawL = SAMPLE_DEPTH_TEXTURE(_DirectLD, uv), rawR = SAMPLE_DEPTH_TEXTURE(_DirectRD, uv);
    float toRight;
    if (!pick(i.pos.xy, uv, rawL, rawR, toRight))
     discard;
    output o;
    o.g0 = lerp(tex2D(_DirectL0, uv), tex2D(_DirectR0, uv), toRight);
    o.g1 = lerp(tex2D(_DirectL1, uv), tex2D(_DirectR1, uv), toRight);
    o.g2 = lerp(tex2D(_DirectL2, uv), tex2D(_DirectR2, uv), toRight);
    o.g3 = lerp(tex2D(_DirectL3, uv), tex2D(_DirectR3, uv), toRight);
    o.depth = mainDepth(lerp(inverseDepth(rawL), inverseDepth(rawR), toRight));
    return o;
   }
   ENDCG
  }
  // 1: the device's surface again, once the game's decals are done: they are thrown on whatever the depth holds, and what is
  // put in after the G-buffer is not marked as what they leave alone. The dirt of the ground lay on it, other with each move.
  Pass {
   // By the depth the device was put in with: what stands before it keeps its own surface.
   Cull Off ZWrite Off ZTest LEqual
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   struct surface { float4 g0 : SV_Target0; float4 g1 : SV_Target1; float4 g2 : SV_Target2; float depth : SV_Depth; };
   surface frag (v2f i) {
    float2 uv = i.screen.xy / i.screen.w;
    float rawL = SAMPLE_DEPTH_TEXTURE(_DirectLD, uv), rawR = SAMPLE_DEPTH_TEXTURE(_DirectRD, uv);
    float toRight;
    if (!pick(i.pos.xy, uv, rawL, rawR, toRight))
     discard;
    surface o;
    o.depth = pickedDepth(rawL, rawR, toRight);
    o.g0 = lerp(tex2D(_DirectL0, uv), tex2D(_DirectR0, uv), toRight);
    o.g1 = lerp(tex2D(_DirectL1, uv), tex2D(_DirectR1, uv), toRight);
    o.g2 = lerp(tex2D(_DirectL2, uv), tex2D(_DirectR2, uv), toRight);
    return o;
   }
   ENDCG
  }
  // 2: where a half is fading, once all is lit: its pixels kept and left out (kept) evened into one fade, over the pattern's width.
  Pass {
   Cull Off ZWrite Off ZTest Always
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   sampler2D _DirectLitNow;
   float4 _DirectTexel;
   float4 frag (v2f i) : SV_Target {
    float2 uv = i.screen.xy / i.screen.w;
    float toRight;
    float rawL = SAMPLE_DEPTH_TEXTURE(_DirectLD, uv), rawR = SAMPLE_DEPTH_TEXTURE(_DirectRD, uv);
    float t = smoothstep(_DirectSplit - _DirectStrip * 0.5, _DirectSplit + _DirectStrip * 0.5, uv.x);
    // (_DirectOnce: a pixel of the strip has its own half's depth only. Where that half has nothing and the other has, the
    // fade is evened all the same: by the nearest of either about it.)
    if (_DirectOnce > 0.5 && t > 0 && t < 1) {
     #if defined(UNITY_REVERSED_Z)
     float nearL = 0, nearR = 0;
     #else
     float nearL = 1, nearR = 1;
     #endif
     for (int v = -2; v < 2; v++)
      for (int u = -2; u < 2; u++) {
       float4 at = float4(uv + float2(u, v) * _DirectTexel.xy, 0, 0);
       float l = SAMPLE_DEPTH_TEXTURE_LOD(_DirectLD, at), r = SAMPLE_DEPTH_TEXTURE_LOD(_DirectRD, at);
       #if defined(UNITY_REVERSED_Z)
       if (shown(l)) nearL = max(nearL, l);
       if (shown(r)) nearR = max(nearR, r);
       #else
       if (shown(l)) nearL = min(nearL, l);
       if (shown(r)) nearR = min(nearR, r);
       #endif
      }
     rawL = nearL;
     rawR = nearR;
    }
    float c = coverage(uv, rawL, rawR, toRight);
    bool strip = t > 0 && t < 1, fading = fadingAt(uv);
    // (The bare eye's view of the device laid over the goggle eye's, _DirectOver: seen through anywhere in the frame, kept at
    // some pixels and left out at others there too; left as it was, the pattern showed, most of all where the leaning frame
    // is turned.)
    bool over = _DirectOver.x > 0 && c < 1;
    if (c <= 0 || !strip && !fading && !over || !notCovered(uv, rawL, rawR))
     discard;
    if (fading) {
     // This pixel's own light, and the other kind's from the four next to it (all of the other kind on a chessboard). Next to a
     // pixel without the device, only those that have it there count.
     float3 own = tex2Dlod(_DirectLitNow, float4(uv, 0, 0)).rgb;
     bool device = checker(i.pos.xy);
     float3 other = 0;
     float count = 0;
     static const float2 steps[4] = { float2(1, 0), float2(-1, 0), float2(0, 1), float2(0, -1) };
     [unroll] for (int k = 0; k < 4; k++) {
      float2 at = uv + steps[k] * _DirectTexel.xy;
      float tn = smoothstep(_DirectSplit - _DirectStrip * 0.5, _DirectSplit + _DirectStrip * 0.5, at.x);
      bool has = tn < 1 && shown(SAMPLE_DEPTH_TEXTURE_LOD(_DirectLD, float4(at, 0, 0)))
          || tn > 0 && shown(SAMPLE_DEPTH_TEXTURE_LOD(_DirectRD, float4(at, 0, 0)));
      float w = device || has ? 1 : 0;
      other += tex2Dlod(_DirectLitNow, float4(at, 0, 0)).rgb * w;
      count += w;
     }
     if (count <= 0)
      return float4(own, 1);
     other /= count;
     return float4(lerp(device ? other : own, device ? own : other, c * monocularShown(uv)), 1);
    }
    // Sixteen pixels, each at its middle (whole pixels from this one: the pattern is four by four, so any four by four
    // of them holds each kind once). Taken half a pixel off, each sample fell on the line between two pixels and took
    // either as the rounding went, a row twice here and not at all there: lines across whatever is seen through (raw
    // captures, 2026-11-18: the pattern clean before this pass, striped after it).
    float3 sum = 0;
    for (int y = -2; y < 2; y++)
     for (int x = -2; x < 2; x++)
      sum += tex2Dlod(_DirectLitNow, float4(uv + float2(x, y) * _DirectTexel.xy, 0, 0)).rgb;
    return float4(sum / 16, 1);
   }
   ENDCG
  }
  // 3: the device's own motion on the screen, as the game works it out for what it draws: where this bit of the mesh stood from the
  // eye last frame against where it stands now. Over each half's own depth, only where that half is the one seen.
  Pass {
   Cull Off ZWrite Off ZTest Always
   CGPROGRAM
   #pragma vertex motionVert
   #pragma fragment frag
   #pragma target 3.5
   float4x4 _DirectNowVP, _DirectOldVP, _DirectOldM, _DirectOldMSame;
   float _DirectHalf;
   struct m2f { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; float4 now : TEXCOORD1; float4 old : TEXCOORD2; float4 oldSame : TEXCOORD3; };
   m2f motionVert (float4 v : POSITION) {
    m2f o;
    o.pos = UnityObjectToClipPos(v);
    o.screen = ComputeScreenPos(o.pos);
    o.now = mul(_DirectNowVP, mul(unity_ObjectToWorld, v));
    o.old = mul(_DirectOldVP, mul(_DirectOldM, v));
    o.oldSame = mul(_DirectOldVP, mul(_DirectOldMSame, v));
    return o;
   }
   float4 frag (m2f i) : SV_Target {
    float2 uv = i.screen.xy / i.screen.w;
    float toRight;
    float rawL = SAMPLE_DEPTH_TEXTURE(_DirectLD, uv), rawR = SAMPLE_DEPTH_TEXTURE(_DirectRD, uv);
    if (!pick(i.pos.xy, uv, rawL, rawR, toRight) || (_DirectHalf < 0.5) != (toRight < 0.5) || !notCovered(uv, rawL, rawR))
     discard;
    // Only what this eye's depth says is the front of the device here: that depth is read, so it cannot be the depth target too.
    float own = _DirectHalf < 0.5 ? rawL : rawR;
    if (abs(own - i.pos.z) > max(own * 0.002, 0.0000003))
     discard;
    // Where the device is seen through (kept at some pixels, left out at the others): its motion without the going over of
    // the eye it is drawn from (_DirectOldMSame: last frame's place from this frame's eye). With it, as the aim came up
    // the kept pixels had some 70 pixels a frame beside 1 at the ones left out, and what the frame carries over frames by
    // the motion drew stripes across it (raw captures, 2026-11-18).
    float side;
    float2 before = coverage(uv, rawL, rawR, side) < 0.999 ? i.oldSame.xy / i.oldSame.w : i.old.xy / i.old.w;
    float2 now = (i.now.xy / i.now.w + 1) * 0.5, old = (before + 1) * 0.5;
    // By the camera's own matrices, up being up: no turning over, as the game's motion goes the same way in both directions.
    return float4(now - old, 0, 1);
   }
   ENDCG
  }
  // 4: bit 0 of the stencil the game left under its own drawing of the device.
  Pass {
   Cull Off ZWrite Off ZTest LEqual Offset -1, -64
   Blend One One
   ColorMask R
   Stencil { Ref 255 ReadMask 1 Comp Equal Pass Keep Fail Keep ZFail Keep }
   CGPROGRAM
   #pragma vertex stencilVert
   #pragma fragment frag
   float4 stencilVert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
   float4 frag () : SV_Target { return 0.00392157; }
   ENDCG
  }
  // 5: bit 1 of the stencil the game left under its own drawing of the device.
  Pass {
   Cull Off ZWrite Off ZTest LEqual Offset -1, -64
   Blend One One
   ColorMask R
   Stencil { Ref 255 ReadMask 2 Comp Equal Pass Keep Fail Keep ZFail Keep }
   CGPROGRAM
   #pragma vertex stencilVert
   #pragma fragment frag
   float4 stencilVert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
   float4 frag () : SV_Target { return 0.00784314; }
   ENDCG
  }
  // 6: bit 2 of the stencil the game left under its own drawing of the device.
  Pass {
   Cull Off ZWrite Off ZTest LEqual Offset -1, -64
   Blend One One
   ColorMask R
   Stencil { Ref 255 ReadMask 4 Comp Equal Pass Keep Fail Keep ZFail Keep }
   CGPROGRAM
   #pragma vertex stencilVert
   #pragma fragment frag
   float4 stencilVert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
   float4 frag () : SV_Target { return 0.01568627; }
   ENDCG
  }
  // 7: bit 3 of the stencil the game left under its own drawing of the device.
  Pass {
   Cull Off ZWrite Off ZTest LEqual Offset -1, -64
   Blend One One
   ColorMask R
   Stencil { Ref 255 ReadMask 8 Comp Equal Pass Keep Fail Keep ZFail Keep }
   CGPROGRAM
   #pragma vertex stencilVert
   #pragma fragment frag
   float4 stencilVert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
   float4 frag () : SV_Target { return 0.03137255; }
   ENDCG
  }
  // 8: bit 4 of the stencil the game left under its own drawing of the device.
  Pass {
   Cull Off ZWrite Off ZTest LEqual Offset -1, -64
   Blend One One
   ColorMask R
   Stencil { Ref 255 ReadMask 16 Comp Equal Pass Keep Fail Keep ZFail Keep }
   CGPROGRAM
   #pragma vertex stencilVert
   #pragma fragment frag
   float4 stencilVert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
   float4 frag () : SV_Target { return 0.06274510; }
   ENDCG
  }
  // 9: bit 5 of the stencil the game left under its own drawing of the device.
  Pass {
   Cull Off ZWrite Off ZTest LEqual Offset -1, -64
   Blend One One
   ColorMask R
   Stencil { Ref 255 ReadMask 32 Comp Equal Pass Keep Fail Keep ZFail Keep }
   CGPROGRAM
   #pragma vertex stencilVert
   #pragma fragment frag
   float4 stencilVert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
   float4 frag () : SV_Target { return 0.12549020; }
   ENDCG
  }
  // 10: bit 6 of the stencil the game left under its own drawing of the device.
  Pass {
   Cull Off ZWrite Off ZTest LEqual Offset -1, -64
   Blend One One
   ColorMask R
   Stencil { Ref 255 ReadMask 64 Comp Equal Pass Keep Fail Keep ZFail Keep }
   CGPROGRAM
   #pragma vertex stencilVert
   #pragma fragment frag
   float4 stencilVert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
   float4 frag () : SV_Target { return 0.25098039; }
   ENDCG
  }
  // 11: bit 7 of the stencil the game left under its own drawing of the device.
  Pass {
   Cull Off ZWrite Off ZTest LEqual Offset -1, -64
   Blend One One
   ColorMask R
   Stencil { Ref 255 ReadMask 128 Comp Equal Pass Keep Fail Keep ZFail Keep }
   CGPROGRAM
   #pragma vertex stencilVert
   #pragma fragment frag
   float4 stencilVert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
   float4 frag () : SV_Target { return 0.50196078; }
   ENDCG
  }
  // 12: for a sealed eyecup's dark (NvgShade.shader), where the device seen at each pixel stands from its own eye and which way it faces:
  // only what is seen there, so the same half as the surface, and nothing through a lens. w: 1 the left eye's half, 2 the right's.
  Pass {
   Cull Off ZWrite Off ZTest Always
   CGPROGRAM
   #pragma vertex placeVert
   #pragma fragment frag
   #pragma target 3.5
   float _DirectHalf;
   struct p2f { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; float3 place : TEXCOORD1; float3 n : TEXCOORD2; };
   p2f placeVert (float4 v : POSITION, float3 n : NORMAL) {
    p2f o;
    o.pos = UnityObjectToClipPos(v);
    o.screen = ComputeScreenPos(o.pos);
    o.place = mul(unity_ObjectToWorld, v).xyz;
    o.n = UnityObjectToWorldNormal(n);
    return o;
   }
   struct placed { float4 place : SV_Target0; float4 n : SV_Target1; };
   placed frag (p2f i) {
    float2 uv = i.screen.xy / i.screen.w;
    float rawL = SAMPLE_DEPTH_TEXTURE(_DirectLD, uv), rawR = SAMPLE_DEPTH_TEXTURE(_DirectRD, uv);
    float toRight;
    if (!pick(i.pos.xy, uv, rawL, rawR, toRight) || (_DirectHalf < 0.5) != (toRight < 0.5))
     discard;
    float own = _DirectHalf < 0.5 ? rawL : rawR;
    if (abs(own - i.pos.z) > max(own * 0.002, 0.0000003))
     discard;
    placed o;
    o.place = float4(i.place, _DirectHalf + 1);
    o.n = float4(normalize(i.n), 0);
    return o;
   }
   ENDCG
  }
  // 13: the guns (TwoEyes.cs: the bare eye's, _DirectG0..3, _DirectGD, and the goggle eye's, _DirectH0..3, _DirectHD, each
  // drawn into G-buffers of its own) put into the main camera's, each pixel the one gunOf picks.
  Pass {
   // Before whatever the frame has there (the other eye's gun, the frame's own, is not in this eye's way), but the device.
   Cull Off ZWrite On ZTest Always
   Stencil { Ref [_DirectStencilRef] WriteMask 255 Comp Always Pass Replace }
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   struct output { float4 g0 : SV_Target0; float4 g1 : SV_Target1; float4 g2 : SV_Target2; float4 g3 : SV_Target3; float depth : SV_Depth; };
   output frag (v2f i) {
    float2 uv = i.screen.xy / i.screen.w;
    // On the chessboard's one kind the bare eye's gun, on the other the goggle eye's (both guns seen).
    float raw;
    int which = gunOf(i.pos.xy, uv, raw);
    bool goggle = which == 2;
    if (which == 0)
     discard;
    if (deviceBefore(uv, !goggle, mainDepth(inverseDepth(raw))))
     discard;
    output o;
    o.g0 = goggle ? tex2D(_DirectH0, uv) : tex2D(_DirectG0, uv);
    o.g1 = goggle ? tex2D(_DirectH1, uv) : tex2D(_DirectG1, uv);
    o.g2 = goggle ? tex2D(_DirectH2, uv) : tex2D(_DirectG2, uv);
    o.g3 = goggle ? tex2D(_DirectH3, uv) : tex2D(_DirectG3, uv);
    o.depth = mainDepth(inverseDepth(raw));
    return o;
   }
   ENDCG
  }
  // 14: the gun's surface again once the game's decals are done (as pass 1 for the device).
  Pass {
   Cull Off ZWrite Off ZTest LEqual
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   struct surface { float4 g0 : SV_Target0; float4 g1 : SV_Target1; float4 g2 : SV_Target2; float depth : SV_Depth; };
   surface frag (v2f i) {
    float2 uv = i.screen.xy / i.screen.w;
    float raw;
    int which = gunOf(i.pos.xy, uv, raw);
    bool goggle = which == 2;
    if (which == 0)
     discard;
    surface o;
    o.depth = mainDepth(inverseDepth(raw));
    o.g0 = goggle ? tex2D(_DirectH0, uv) : tex2D(_DirectG0, uv);
    o.g1 = goggle ? tex2D(_DirectH1, uv) : tex2D(_DirectG1, uv);
    o.g2 = goggle ? tex2D(_DirectH2, uv) : tex2D(_DirectG2, uv);
    return o;
   }
   ENDCG
  }
  // 15: the gun's sight's lens, from the bare eye, before what of the gun stands in front of it (the gun's own depth): 1.
  Pass {
   Cull Off ZWrite Off ZTest LEqual
   CGPROGRAM
   #pragma vertex lensVert
   #pragma fragment frag
   #pragma target 3.5
   float4 lensVert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
   float4 frag () : SV_Target { return 1; }
   ENDCG
  }
  // 16: which eye's gun pass 13 put in at each pixel, as it decides it: 1 the bare eye's, 0.5 the goggle eye's (TwoEyes.cs
  // takes the two apart by it; their depths are too near alike to tell them by).
  Pass {
   Cull Off ZWrite Off ZTest Always
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   float4 frag (v2f i) : SV_Target {
    float2 uv = i.screen.xy / i.screen.w;
    float raw;
    int which = gunOf(i.pos.xy, uv, raw);
    bool goggle = which == 2;
    if (which == 0)
     return 0;
    return deviceBefore(uv, !goggle, mainDepth(inverseDepth(raw))) ? 0 : (goggle ? 0.5 : 1);
   }
   ENDCG
  }
  // 17: the goggle eye's gun's own motion on the screen (both guns seen), as pass 3 for the device: the frame is smoothed over
  // frames along the motion, and the game's copy of the gun, kept to its shadow, writes none; left to what lay behind, the
  // gun and what was laid round it drifted. Only its front (its own depth), not before the device, not where the bare eye's
  // gun was put in or behind the aiming bare eye's sight lens (those show what lies behind, and keep its motion).
  Pass {
   Cull Off ZWrite Off ZTest Always
   CGPROGRAM
   #pragma vertex motionVert
   #pragma fragment frag
   #pragma target 3.5
   float4x4 _DirectNowVP, _DirectOldVP, _DirectOldM;
   sampler2D _GunWhich;
   struct m2f { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; float4 now : TEXCOORD1; float4 old : TEXCOORD2; };
   m2f motionVert (float4 v : POSITION) {
    m2f o;
    o.pos = UnityObjectToClipPos(v);
    o.screen = ComputeScreenPos(o.pos);
    o.now = mul(_DirectNowVP, mul(unity_ObjectToWorld, v));
    o.old = mul(_DirectOldVP, mul(_DirectOldM, v));
    return o;
   }
   float4 frag (m2f i) : SV_Target {
    float2 uv = i.screen.xy / i.screen.w;
    if (tex2Dlod(_GunWhich, float4(uv, 0, 0)).r > 0.75 || tex2Dlod(_DirectGunLens, float4(uv, 0, 0)).r > 0.5)
     discard;
    float own = SAMPLE_DEPTH_TEXTURE(_DirectHD, uv);
    if (!shown(own) || abs(own - i.pos.z) > max(own * 0.002, 0.0000003))
     discard;
    if (deviceBefore(uv, false, mainDepth(inverseDepth(own))))
     discard;
    float2 now = (i.now.xy / i.now.w + 1) * 0.5, old = (i.old.xy / i.old.w + 1) * 0.5;
    return float4(now - old, 0, 1);
   }
   ENDCG
  }
  // 18: the bare eye's gun's own motion on the screen (both guns seen), into a target of its own, for gathering its picture
  // over frames (TwoEyes.cs): only its front (its own depth).
  Pass {
   Cull Off ZWrite Off ZTest Always
   CGPROGRAM
   #pragma vertex motionVert
   #pragma fragment frag
   #pragma target 3.5
   float4x4 _DirectNowVP, _DirectOldVP, _DirectOldM;
   struct m2f { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; float4 now : TEXCOORD1; float4 old : TEXCOORD2; };
   m2f motionVert (float4 v : POSITION) {
    m2f o;
    o.pos = UnityObjectToClipPos(v);
    o.screen = ComputeScreenPos(o.pos);
    o.now = mul(_DirectNowVP, mul(unity_ObjectToWorld, v));
    o.old = mul(_DirectOldVP, mul(_DirectOldM, v));
    return o;
   }
   float4 frag (m2f i) : SV_Target {
    float2 uv = i.screen.xy / i.screen.w;
    float own = SAMPLE_DEPTH_TEXTURE(_DirectGD, uv);
    if (!shown(own) || abs(own - i.pos.z) > max(own * 0.002, 0.0000003))
     discard;
    float2 now = (i.now.xy / i.now.w + 1) * 0.5, old = (i.old.xy / i.old.w + 1) * 0.5;
    return float4(now - old, 0, 1);
   }
   ENDCG
  }
  // 19: not used now (an eyepiece swung up on its pod, kept whole across the old monocular's fade); kept so the passes
  // after it keep their numbers.
  Pass {
   Cull Off ZWrite Off ZTest LEqual
   CGPROGRAM
   #pragma vertex raisedVert
   #pragma fragment frag
   float4 raisedVert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
   float4 frag () : SV_Target { return 1; }
   ENDCG
  }
  // 20: the bare eye's gun's own depth (_DirectGD, by the device's near and far planes) as the main camera's projection has it,
  // into a depth target of its own: the bare eye's lasers are drawn against it by the camera's projection, so that its gun
  // hides what of them is behind it and they still reach past the device's far plane (2 m: they were cut off there).
  Pass {
   Cull Off ZWrite On ZTest Always ColorMask 0
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   struct depthOut { float4 c : SV_Target; float depth : SV_Depth; };
   depthOut frag (v2f i) {
    float2 uv = i.screen.xy / i.screen.w;
    float raw = SAMPLE_DEPTH_TEXTURE(_DirectGD, uv);
    depthOut o;
    o.c = 0;
    #if defined(UNITY_REVERSED_Z)
    o.depth = shown(raw) ? mainDepth(inverseDepth(raw)) : 0;
    #else
    o.depth = shown(raw) ? mainDepth(inverseDepth(raw)) : 1;
    #endif
    return o;
   }
   ENDCG
  }
  // 21: the camera's motion at the pixels given the bare eye's gun (_GunWhich 1): that of the pixel next to it (the other kind
  //     of the chessboard), not what the camera worked out from that gun's depth (NightVisionDirect.DrawGunMotion).
  Pass {
   Cull Off ZWrite Off ZTest Always
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   sampler2D _GunWhich, _GunMotionCopy;
   float4 frag (v2f i) : SV_Target {
    float2 uv = i.screen.xy / i.screen.w;
    float which = tex2Dlod(_GunWhich, float4(uv, 0, 0)).r;
    // And the pixels given the goggle eye's gun behind the aiming bare eye's sight lens: the frame shows there what lies
    // beyond (that gun is left out of the picture, pass 17 writes it no motion), but the camera's motion was worked out
    // from that gun's depth, near: some 230 pixels a frame as the head moved, on every other pixel (raw captures,
    // 2026-11-18: the mottle seen through that lens).
    bool bare = which > 0.75;
    bool hidden = which > 0.25 && which <= 0.75 && tex2Dlod(_DirectGunLens, float4(uv, 0, 0)).r > 0.5;
    if (!bare && !hidden)
     discard;
    return tex2Dlod(_GunMotionCopy, float4(uv + float2(_DirectGunTexel.x, 0), 0, 0));
   }
   ENDCG
  }
  // 22: before a half of the device is drawn (_DirectOnce): the pixels that are the other half's closed to it, by a depth nothing
  // is before. Its own left as cleared.
  Pass {
   Cull Off ZWrite On ZTest Always ColorMask 0
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   float _DirectHalf;
   float4 frag (v2f i) : SV_Target {
    if (ownerRight(i.pos.xy) == (_DirectHalf > 0.5))
     discard;
    return 0;
   }
   ENDCG
  }
  // 23 to 26: the device drawn by its own materials straight into the main camera's G-buffer, ahead of the scene
  // (NightVisionDirect.cs, DrawFirst): no G-buffers of its own and nothing put in after.
  // 23: what is seen through a lens closed to it beforehand, by a depth nothing is before, and marked in the stencil.
  Pass {
   Cull Off ZWrite On ZTest Always ColorMask 0
   Stencil { Ref 64 WriteMask 64 Comp Always Pass Replace }
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   float4 frag (v2f i) : SV_Target {
    if (!throughOwnLens(i.screen.xy / i.screen.w))
     discard;
    return 0;
   }
   ENDCG
  }
  // 24: and opened again for the scene, to be drawn there behind it: by the mark.
  Pass {
   Cull Off ZWrite On ZTest Always ColorMask 0
   Stencil { Ref 64 ReadMask 64 Comp Equal Pass Zero }
   CGPROGRAM
   #pragma vertex farVert
   #pragma fragment frag
   float4 farVert (float4 v : POSITION) : SV_POSITION { return float4(v.xy, FAR_CLIP, 1); }
   float4 frag () : SV_Target { return 0; }
   ENDCG
  }
  // 25: the stencil the game leaves under the device (its lamps and its decals go by it), wherever anything of it was drawn. (Its two low
  // bits are left as the device's own material wrote them: the decals go by those.)
  Pass {
   Cull Off ZWrite Off ZTest Greater ColorMask 0
   Stencil { Ref [_DirectStencilRef] WriteMask 252 Comp Always Pass Replace }
   CGPROGRAM
   #pragma vertex farVert
   #pragma fragment frag
   float4 farVert (float4 v : POSITION) : SV_POSITION { return float4(v.xy, FAR_CLIP, 1); }
   float4 frag () : SV_Target { return 0; }
   ENDCG
  }
  // 26: its motion, as pass 3's, where the frame's depth is its own. (By the pixel's own number, not its place in what is drawn to: each half has a
  // viewport of its own on SPT 5.0.0, where the scissor is not to be had.)
  Pass {
   Cull Back ZWrite Off ZTest Always
   CGPROGRAM
   #pragma vertex motionVert
   #pragma fragment frag
   #pragma target 3.5
   float4x4 _DirectNowVP, _DirectOldVP, _DirectOldM;
   float4 _CameraDepthTexture_TexelSize;
   struct m2f { float4 pos : SV_POSITION; float4 now : TEXCOORD1; float4 old : TEXCOORD2; };
   m2f motionVert (float4 v : POSITION) {
    m2f o;
    o.pos = UnityObjectToClipPos(v);
    o.now = mul(_DirectNowVP, mul(unity_ObjectToWorld, v));
    o.old = mul(_DirectOldVP, mul(_DirectOldM, v));
    return o;
   }
   float4 frag (m2f i) : SV_Target {
    float scene = tex2Dlod(_CameraDepthTexture, float4(i.pos.xy * _CameraDepthTexture_TexelSize.xy, 0, 0)).r;
    if (abs(scene - i.pos.z) > max(scene * 0.002, 0.0000003))
     discard;
    return float4((i.now.xy / i.now.w - i.old.xy / i.old.w) * 0.5, 0, 1);
   }
   ENDCG
  }
  // 27: as pass 12, with the device drawn ahead of the scene: on a depth of its own, its lenses closed (pass 23).
  Pass {
   Cull Back ZWrite On ZTest LEqual
   CGPROGRAM
   #pragma vertex placeVert
   #pragma fragment frag
   #pragma target 3.5
   float _DirectHalf;
   struct p2f { float4 pos : SV_POSITION; float3 place : TEXCOORD0; float3 n : TEXCOORD1; };
   p2f placeVert (float4 v : POSITION, float3 n : NORMAL) {
    p2f o;
    o.pos = UnityObjectToClipPos(v);
    o.place = mul(unity_ObjectToWorld, v).xyz;
    o.n = UnityObjectToWorldNormal(n);
    return o;
   }
   struct placed { float4 place : SV_Target0; float4 n : SV_Target1; };
   placed frag (p2f i) {
    placed o;
    o.place = float4(i.place, _DirectHalf + 1);
    o.n = float4(normalize(i.n), 0);
    return o;
   }
   ENDCG
  }
 }
}

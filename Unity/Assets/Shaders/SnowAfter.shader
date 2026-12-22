// The falling snow in the T-7's picture, drawn after the upscaler (NightVisionSnow.cs). Snowflakes leave no depth and no
// motion of their own, so drawn before it they were carried along the ground's motion and smeared into streaks; here
// they are made this frame alone, coloured by the game's own heat as before.
Shader "Justachae/NVG/SnowAfter"
{
    SubShader
    {
        ZTest Always ZWrite Off Cull Off
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _JustachaeSnowBlack, _JustachaeSnowWhite, _JustachaeSnowHeat, _CameraGBufferTexture0;
        UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
        struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
        v2f vert(appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; return o; }
        // How much of a pixel the flakes cover, from them drawn over black and over white (the game's flakes blend by
        // their alpha and leave the target's alpha alone).
        float Covered(float2 uv) { return saturate(1 - dot(tex2D(_JustachaeSnowWhite, uv).rgb - tex2D(_JustachaeSnowBlack, uv).rgb, 1.0 / 3)); }
        ENDCG
        // 0: the scene's depth at the picture's size, for the flakes to be hidden behind what is nearer (one triangle over
        // the whole target, its corners given in clip space)
        Pass
        {
            ColorMask 0 ZWrite On
            CGPROGRAM
            #pragma vertex vclip
            #pragma fragment frag
            v2f vclip(appdata_img v)
            {
                v2f o; o.pos = float4(v.vertex.xy, 0, 1); o.uv = v.vertex.xy * 0.5 + 0.5;
                if (_ProjectionParams.x < 0) o.uv.y = 1 - o.uv.y;
                return o;
            }
            float frag(v2f i, out float depth : SV_Depth) : SV_Target { depth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, i.uv); return 0; }
            ENDCG
        }
        // 1: the flakes' own colour, with the alpha of what is behind them as the game's heat reads it (the albedo's: 0
        // for the sky, where the game shows no flakes)
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                float a = Covered(i.uv);
                return float4(a > 1e-4 ? tex2D(_JustachaeSnowBlack, i.uv).rgb / a : 0, tex2D(_CameraGBufferTexture0, i.uv).a);
            }
            ENDCG
        }
        // 2: the flakes' heat laid over the picture, as much as each covers
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target { return float4(tex2D(_JustachaeSnowHeat, i.uv).rgb, Covered(i.uv)); }
            ENDCG
        }
    }
}

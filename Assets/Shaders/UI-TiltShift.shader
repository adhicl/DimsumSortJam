// Tilt-shift blur for a UI RawImage (used by the home diorama).
// Sharp in a horizontal band, blurring toward the top and bottom so the scene reads as a
// miniature. Cheaper than URP's Bokeh depth of field: one 12-tap pass in the UI draw, with no
// extra render target.
//
// Blurring happens in premultiplied alpha so the transparent background colour does not
// bleed into the soft edges.
Shader "UI/TiltShift"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        _FocusCenter ("Focus Center (0 bottom, 1 top)", Range(0, 1)) = 0.45
        _FocusWidth ("Sharp Band Half-Height", Range(0, 0.5)) = 0.12
        _Falloff ("Falloff Distance", Range(0.01, 1)) = 0.3
        _BlurSize ("Max Blur (texels)", Range(0, 12)) = 5

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _MainTex_TexelSize;
            fixed4 _Color;
            float4 _ClipRect;
            float _FocusCenter, _FocusWidth, _Falloff, _BlurSize;

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.color = v.color * _Color;
                return o;
            }

            // 12-tap disc (two rings), weights favour the centre for a soft, not ringy, blur.
            static const float2 kTaps[12] =
            {
                float2( 1.00,  0.00), float2( 0.50,  0.87), float2(-0.50,  0.87),
                float2(-1.00,  0.00), float2(-0.50, -0.87), float2( 0.50, -0.87),
                float2( 0.43,  0.25), float2( 0.00,  0.50), float2(-0.43,  0.25),
                float2(-0.43, -0.25), float2( 0.00, -0.50), float2( 0.43, -0.25)
            };

            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = i.texcoord;
                float d = abs(uv.y - _FocusCenter) - _FocusWidth;
                float amount = smoothstep(0.0, _Falloff, d);
                float2 radius = _MainTex_TexelSize.xy * _BlurSize * amount;

                half4 c = tex2D(_MainTex, uv);
                half4 acc = half4(c.rgb * c.a, c.a) * 2.0;
                half wsum = 2.0;
                [unroll]
                for (int k = 0; k < 12; k++)
                {
                    half4 s = tex2D(_MainTex, uv + kTaps[k] * radius);
                    half w = k < 6 ? 0.8 : 1.0;
                    acc += half4(s.rgb * s.a, s.a) * w;
                    wsum += w;
                }
                acc /= wsum;

                // acc is premultiplied; apply vertex tint/alpha in premultiplied form too.
                half4 col = half4(acc.rgb * i.color.rgb, acc.a) * i.color.a;

                #ifdef UNITY_UI_CLIP_RECT
                col *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(col.a - 0.001);
                #endif
                return col;
            }
            ENDCG
        }
    }
}

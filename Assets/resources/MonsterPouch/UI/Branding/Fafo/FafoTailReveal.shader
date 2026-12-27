Shader "MonsterPouch/UI/Fafo Joined Tail"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture",2D)="white" {}
        _Color("Tint",Color)=(1,1,1,1)
        _Reveal("White to color",Range(0,1))=0
        _Softness("Appearance softness in source texels",Range(0,1.25))=0
        _StencilComp("Stencil Comparison",Float)=8
        _Stencil("Stencil ID",Float)=0
        _StencilOp("Stencil Operation",Float)=0
        _StencilWriteMask("Stencil Write Mask",Float)=255
        _StencilReadMask("Stencil Read Mask",Float)=255
        _ColorMask("Color Mask",Float)=15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip("Use Alpha Clip",Float)=0
    }
    SubShader
    {
        Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="False"}
        Stencil {Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask]}
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct appdata {float4 vertex:POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;};
            struct v2f {float4 vertex:SV_POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;float4 world:TEXCOORD1;};
            sampler2D _MainTex;float4 _MainTex_TexelSize;fixed4 _Color,_TextureSampleAdd;float4 _ClipRect;float _Reveal,_Softness;
            v2f vert(appdata v){v2f o;o.world=v.vertex;o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color*_Color;return o;}
            // Remove stray matte pixels outside the silhouette, without blurring its RGB.
            // Two source texels are less than one logical pixel at the authored phone size.
            half CleanSilhouetteAlpha(float2 uv)
            {
                float2 d=_MainTex_TexelSize.xy*2;
                half a=tex2D(_MainTex,uv).a;
                a=min(a,tex2D(_MainTex,uv+float2(-d.x,-d.y)).a);
                a=min(a,tex2D(_MainTex,uv+float2(0,-d.y)).a);
                a=min(a,tex2D(_MainTex,uv+float2(d.x,-d.y)).a);
                a=min(a,tex2D(_MainTex,uv+float2(-d.x,0)).a);
                a=min(a,tex2D(_MainTex,uv+float2(d.x,0)).a);
                a=min(a,tex2D(_MainTex,uv+float2(-d.x,d.y)).a);
                a=min(a,tex2D(_MainTex,uv+float2(0,d.y)).a);
                a=min(a,tex2D(_MainTex,uv+float2(d.x,d.y)).a);
                return smoothstep(.08,.92,a);
            }
            fixed4 frag(v2f i):SV_Target
            {
                fixed4 c=tex2D(_MainTex,i.uv)+_TextureSampleAdd;
                if(_Softness>.001)
                {
                    float2 d=_MainTex_TexelSize.xy*_Softness;
                    c.rgb=c.rgb*.5+.125*(tex2D(_MainTex,i.uv+float2(d.x,0)).rgb+tex2D(_MainTex,i.uv-float2(d.x,0)).rgb+tex2D(_MainTex,i.uv+float2(0,d.y)).rgb+tex2D(_MainTex,i.uv-float2(0,d.y)).rgb);
                }
                c.a=CleanSilhouetteAlpha(i.uv);
                // Keep the dark feather outlines and decorative oval rings visible in the white phase.
                fixed3 encoded=c.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                encoded=LinearToGammaSpace(encoded);
                #endif
                fixed whiteMask=smoothstep(.12,.22,encoded.g);
                fixed3 whiteFeather=lerp(c.rgb,fixed3(1,1,1),whiteMask);
                c.rgb=lerp(whiteFeather,c.rgb,saturate(_Reveal));c*=i.color;
                #ifdef UNITY_UI_CLIP_RECT
                c.a*=UnityGet2DClipping(i.world.xy,_ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(c.a-.001);
                #endif
                return c;
            }
            ENDCG
        }
    }
}

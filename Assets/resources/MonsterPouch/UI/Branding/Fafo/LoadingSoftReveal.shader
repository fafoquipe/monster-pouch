Shader "MonsterPouch/UI/Loading Soft Reveal"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture",2D)="white" {}
        _Color("Tint",Color)=(1,1,1,1)
        _BlurStep("Blur UV radius",Vector)=(0,0,0,0)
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
        Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "CanUseSpriteAtlas"="False"}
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
            sampler2D _MainTex;fixed4 _Color,_TextureSampleAdd;float4 _ClipRect,_BlurStep;
            v2f vert(appdata v){v2f o;o.world=v.vertex;o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color*_Color;return o;}
            half4 PremultSample(float2 uv){half4 c=tex2D(_MainTex,saturate(uv))+_TextureSampleAdd;return half4(c.rgb*c.a,c.a);}
            fixed4 frag(v2f i):SV_Target
            {
                half4 c=PremultSample(i.uv);
                if(_BlurStep.x>0.000001)
                {
                    float2 d=_BlurStep.xy;
                    c*=4;
                    c+=2*(PremultSample(i.uv+float2(d.x,0))+PremultSample(i.uv-float2(d.x,0))+PremultSample(i.uv+float2(0,d.y))+PremultSample(i.uv-float2(0,d.y)));
                    c+=PremultSample(i.uv+d)+PremultSample(i.uv-d)+PremultSample(i.uv+float2(d.x,-d.y))+PremultSample(i.uv+float2(-d.x,d.y));
                    c/=16;
                }
                c.rgb/=max(c.a,.0001);c*=i.color;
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

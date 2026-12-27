Shader "MonsterPouch/Case Pouch Morph UI"
{
    Properties
    {
        [PerRendererData] _MainTex("Approved pose sheet",2D)="white" {}
        _Color("Tint",Color)=(1,1,1,1)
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
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha ColorMask [_ColorMask]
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
            struct appdata {float4 vertex:POSITION;fixed4 color:COLOR;float2 source:TEXCOORD0;float3 mouth:TEXCOORD1;};
            struct v2f {float4 vertex:SV_POSITION;fixed4 color:COLOR;float2 source:TEXCOORD0;float3 mouth:TEXCOORD1;float2 world:TEXCOORD2;};
            sampler2D _MainTex;fixed4 _Color;float4 _ClipRect;
            v2f vert(appdata v)
            {
                v2f o;o.world=v.vertex.xy;o.vertex=UnityObjectToClipPos(v.vertex);
                o.source=v.source;o.mouth=v.mouth;o.color=v.color*_Color;return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                // Exactly one texture sample: every visible detail belongs to
                // the same canonical drawing for the whole animation.
                fixed4 c=tex2D(_MainTex,i.source);
                // A restrained amber light grows inside the cavity in the last
                // third. The mesh mask excludes face/body; the luminance guard
                // also excludes teeth and the original gold pull-tab.
                float cavity=smoothstep(0,.09,i.mouth.y)*(1-smoothstep(.91,1,i.mouth.y));
                cavity*=smoothstep(.135,.19,i.mouth.x)*(1-smoothstep(.72,.805,i.mouth.x));
                float2 d=float2((i.mouth.x-.46)/.30,(i.mouth.y-.72)/.85);
                float radiance=saturate(1-dot(d,d));radiance*=radiance;
                float dark=saturate((.30-max(c.r,max(c.g,c.b)))*5);
                float light=saturate(i.mouth.z)*cavity*dark*radiance*.78;
                c.rgb=lerp(c.rgb,fixed3(1,.62,.10),light);
                c.rgb*=c.a;
                c.rgb*=i.color.rgb*i.color.a;c.a*=i.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                c*=UnityGet2DClipping(i.world,_ClipRect);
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

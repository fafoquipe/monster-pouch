Shader "MonsterPouch/UI/Miko Vitals"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture",2D)="white" {}
        _Rider("Foreground silhouette",2D)="black"{}
        _RiderX("Projected horizontal",Vector)=(1,0,0,1)
        _RiderY("Projected vertical",Vector)=(0,1,0,1)
        _RiderUV("Drawing bounds",Vector)=(0,0,1,1)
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
        Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True"}
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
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
            struct v2f {float4 vertex:SV_POSITION;fixed4 color:COLOR;float2 local:TEXCOORD0;float2 world:TEXCOORD1;float2 uv:TEXCOORD2;};
            sampler2D _Rider, _MainTex;
            float4 _RiderX,_RiderY,_RiderUV,_ClipRect;
            fixed4 _Color;
            v2f vert(appdata v)
            {
                v2f o;
                o.world=v.vertex.xy;
                o.uv=v.uv;
                o.vertex=UnityObjectToClipPos(v.vertex);
                float4 pos=ComputeScreenPos(o.vertex);
                float3 p=float3(pos.xy/pos.w,1);
                o.local=float2(dot(p,_RiderX.xyz),dot(p,_RiderY.xyz));
                o.color=v.color*_Color;
                return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                // Plain gauge geometry uses Unity's white texture. The hero emblem uses its atlas.
                fixed4 c=i.color*tex2D(_MainTex,i.uv);
                float2 uv=lerp(_RiderUV.xy,_RiderUV.zw,saturate(i.local));
                fixed coverage=tex2D(_Rider,uv).a;
                if(all(i.local>=0.0)&&all(i.local<=1.0))c.a*=1.0-smoothstep(.04,.6,coverage*_RiderX.w);
                #ifdef UNITY_UI_CLIP_RECT
                c.a*=UnityGet2DClipping(i.world,_ClipRect);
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

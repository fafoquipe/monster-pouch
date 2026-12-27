Shader "MonsterPouch/Registered pose interpolation"
{
    Properties
    {
        _MainTex("Source",2D)="white"{}
        _NextTex("Destination",2D)="white"{}
        _Blend("Phase",Range(0,1))=0
        _Tint("Tint",Color)=(1,1,1,1)
        _AlphaCutoff("Original contour cutoff",Range(0,1))=0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off Lighting Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex,_NextTex;
            float _Blend;
            float _AlphaCutoff;
            fixed4 _Tint;
            struct appdata { float4 vertex:POSITION;float2 uv:TEXCOORD0;float2 next:TEXCOORD1; };
            struct v2f { float4 vertex:SV_POSITION;float2 uv:TEXCOORD0;float2 next:TEXCOORD1; };
            v2f vert(appdata v)
            {v2f o;o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.next=v.next;return o;}
            fixed4 frag(v2f i):SV_Target
            {
                fixed4 a=tex2D(_MainTex,i.uv),b=tex2D(_NextTex,i.next);
                // Interpolate registered geometry, never ink from two drawings. Interpolating
                // their color produced doubled eyes, weapons and outline strokes. Choose the
                // nearer authored drawing on the moving mesh; opacity is applied exactly once.
                a.rgb*=a.a;b.rgb*=b.a;
                fixed4 c=_Blend<.5?a:b;clip(c.a-_AlphaCutoff);c.rgb*=_Tint.rgb*_Tint.a;c.a*=_Tint.a;return c;
            }
            ENDCG
        }
    }
}

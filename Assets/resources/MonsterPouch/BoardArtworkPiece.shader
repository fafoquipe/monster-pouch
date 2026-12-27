Shader "MonsterPouch/BoardArtworkPiece"
{
    Properties
    {
        [PerRendererData] _MainTex ("Rectified RGBA cutout", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off Lighting Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct v2f { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            sampler2D _MainTex;
            float4x4 _SceneryGroundWarp;
            v2f vert(appdata v)
            {
                v2f o;
                float4 world = mul(unity_ObjectToWorld, v.vertex);
                // The main camera already projects the board. The full-screen camera
                // projects the painting; convert only its independent ground cutouts.
                // This is the same camera distinction used by BoardEnvironmentUnlit.
                if (abs(UNITY_MATRIX_P[3][1]) < .000001)
                    world = mul(_SceneryGroundWarp, world);
                o.vertex = mul(UNITY_MATRIX_VP, world);
                o.uv = v.uv; o.color = v.color; return o;
            }
            fixed4 frag(v2f i):SV_Target { return tex2D(_MainTex, i.uv) * i.color; }
            ENDCG
        }
    }
}

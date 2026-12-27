Shader "MonsterPouch/BoardEnvironmentUnlit"
{
    Properties
    {
        [PerRendererData] _MainTex ("Painted environment", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _BoardGroundTex ("Repeating ground", 2D) = "white" {}
        [HideInInspector] _BoardFissureTex ("Transparent ground fissures", 2D) = "black" {}
        [HideInInspector] _BoardDecorTex ("Scenery with contact shadows", 2D) = "black" {}
        [HideInInspector] _BoardGroundUV ("World to floor UV", Vector) = (0,0,0,0)
        [HideInInspector] _BoardPaintingCoverage ("Painted coverage", Vector) = (1,1,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "CanUseSpriteAtlas"="True" }
        Cull Off Lighting Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ BOARD_GROUND_FISSURES
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct v2f { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; float3 ground:TEXCOORD1; fixed4 color:COLOR; };
            sampler2D _MainTex;
            sampler2D _BoardGroundTex, _BoardDecorTex;
            #if defined(BOARD_GROUND_FISSURES)
            sampler2D _BoardFissureTex;
            #endif
            float4 _BoardGroundUV;
            fixed4 _Color;
            float4x4 _BoardWorldUnwarp;
            float4 _BoardPaintingCoverage;
            v2f vert(appdata v)
            {
                v2f o;
                float4 world=mul(unity_ObjectToWorld,v.vertex);
                world.xy=_BoardPaintingCoverage.zw+(world.xy-_BoardPaintingCoverage.zw)*_BoardPaintingCoverage.xy;
                // Convert a painted point back to the actual board plane for both cameras.
                // Divide after interpolation so long rows of tiles share its vanishing point.
                float4 boardPoint=mul(_BoardWorldUnwarp,world);
                o.ground=boardPoint.xyw;
                // Only the board camera has a projective w dependent on y. Keep
                // homogeneous coordinates intact: dividing here would distort UVs.
                if(abs(UNITY_MATRIX_P[3][1])>.000001)
                    world=boardPoint;
                o.vertex=mul(UNITY_MATRIX_VP,world);
                o.uv=.5+(v.uv-.5)*_BoardPaintingCoverage.xy;o.color=v.color*_Color;return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                // Mirror the immediately adjacent artwork outside the original canvas.
                // Coordinates inside the original painting sample it exactly once.
                float2 uv=1-abs(2*frac(i.uv*.5)-1);
                if (_BoardGroundUV.x > 0)
                {
                    float2 floorUV=i.ground.xy/i.ground.z*_BoardGroundUV.xy+_BoardGroundUV.zw;
                    fixed3 ground=tex2D(_BoardGroundTex,floorUV).rgb;
                    #if defined(BOARD_GROUND_FISSURES)
                    fixed4 fissures=tex2D(_BoardFissureTex,floorUV);
                    ground=lerp(ground,fissures.rgb,fissures.a);
                    #endif
                    fixed4 decor=tex2D(_BoardDecorTex,uv);
                    return fixed4(lerp(ground,decor.rgb,decor.a),1)*i.color;
                }
                return tex2D(_MainTex,uv)*i.color;
            }
            ENDCG
        }
    }
}

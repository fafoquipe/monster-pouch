Shader "MonsterPouch/Character skin victim dissolve"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite",2D)="white" {}
        _Color("Tint",Color)=(1,1,1,1)
        [PerRendererData] _SkinKillCut("Dissolve",Range(0,1))=0
        [PerRendererData] _SkinKillBoundsMin("Sprite min",Vector)=(0,0,0,0)
        [PerRendererData] _SkinKillBoundsSize("Sprite size",Vector)=(1,1,0,0)
        [MaterialToggle] PixelSnap("Pixel snap",Float)=0
        [HideInInspector] _RendererColor("RendererColor",Color)=(1,1,1,1)
        [HideInInspector] _Flip("Flip",Vector)=(1,1,1,1)
        [PerRendererData] _AlphaTex("External alpha",2D)="white" {}
        [PerRendererData] _EnableExternalAlpha("Enable external alpha",Float)=0
    }
    SubShader
    {
        Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True"}
        Cull Off Lighting Off ZWrite Off Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma multi_compile _ PIXELSNAP_ON
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            float _SkinKillCut;
            float4 _SkinKillBoundsMin,_SkinKillBoundsSize;
            struct soul_v2f
            {
                float4 vertex:SV_POSITION;
                fixed4 color:COLOR;
                float2 uv:TEXCOORD0;
                float2 local:TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            soul_v2f vert(appdata_t input)
            {
                soul_v2f output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float4 vertex=input.vertex;
                vertex.xy*= _Flip.xy;
                output.vertex=UnityObjectToClipPos(vertex);
                #ifdef PIXELSNAP_ON
                output.vertex=UnityPixelSnap(output.vertex);
                #endif
                output.uv=input.texcoord;
                output.local=(input.vertex.xy-_SkinKillBoundsMin.xy)/max(_SkinKillBoundsSize.xy,float2(.001,.001));
                output.color=input.color*_Color*_RendererColor;
                return output;
            }
            float hash21(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
            float noise21(float2 p)
            {
                float2 cell=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(hash21(cell),hash21(cell+float2(1,0)),f.x),
                    lerp(hash21(cell+float2(0,1)),hash21(cell+1),f.x),f.y);
            }
            fixed4 frag(soul_v2f input):SV_Target
            {
                fixed4 color=SampleSpriteTexture(input.uv)*input.color;
                // Continuous local coordinates, independent of packing/rotation in the sprite atlas.
                // Erode from the outer fragments upward; a narrow cyan rim leaves as blue soul fire.
                float field=noise21(input.local*14)*.58+(1-saturate(input.local.y))*.42;
                float cut=lerp(-.055,1.055,saturate(_SkinKillCut));
                float remaining=smoothstep(cut,cut+.045,field);
                float rim=(1-smoothstep(cut+.045,cut+.12,field))*remaining;
                color.rgb=lerp(color.rgb,float3(.10,.70,1),rim*.85*saturate(_SkinKillCut*12));
                color.a*=remaining;color.rgb*=color.a;return color;
            }
            ENDCG
        }
    }
}

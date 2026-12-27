Shader "MonsterPouch/Shared status sprite"
{
    Properties
    {
        _SharedEnrage("Enrage palette",Range(0,1))=0
        _SharedMirror("Mirror silver",Range(0,1))=0
        [PerRendererData] _PlacementLight("Placement light",Range(0,1))=0
        _SharedGuard("Immovable palette",Range(0,1))=0
        _SharedScale("Escalation reflection",Range(0,1))=0

        [PerRendererData] _MainTex ("Sprite Texture",2D)="white" {}
        _Color ("Tint",Color)=(1,1,1,1)
        [MaterialToggle] PixelSnap ("Pixel snap",Float)=0
        [HideInInspector] _RendererColor ("RendererColor",Color)=(1,1,1,1)
        [HideInInspector] _Flip ("Flip",Vector)=(1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha",2D)="white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha",Float)=0
    }
    SubShader
    {
        Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True"}
        Cull Off Lighting Off ZWrite Off Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment AnuikFragment
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma multi_compile _ PIXELSNAP_ON
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            #include "SharedStatusPalette.cginc"
            fixed4 AnuikFragment(v2f IN):SV_Target
            {
                fixed4 c=SampleSpriteTexture(IN.texcoord);
                // Reject transparent extraction residue, but preserve the painted
                // pixels. The former neighbor test painted extra black over detail.
                // Standard sprite alpha remains continuous.
                c*=IN.color;c.rgb=SharedStatusPalette(c.rgb);c.rgb*=c.a;return c;
            }
            ENDCG
        }
    }
}

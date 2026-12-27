Shader "Hidden/MonsterPouch/LobbyBackdropBlur"
{
    Properties { _MainTex ("Screen", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _BlurAxis;
            fixed4 frag(v2f_img v) : SV_Target
            {
                // Bilinear pairs integrate every texel across a 17-tap Gaussian.
                // A continuous kernel keeps small labels from making repeated outlines.
                float2 pixel = _BlurAxis.xy * .5;
                float2 step1 = pixel * 1.45843, step2 = pixel * 3.40398;
                float2 step3 = pixel * 5.35181, step4 = pixel * 7.30294;
                half4 c = tex2D(_MainTex,v.uv) * .133571;
                c += (tex2D(_MainTex,v.uv-step1) + tex2D(_MainTex,v.uv+step1)) * .233308;
                c += (tex2D(_MainTex,v.uv-step2) + tex2D(_MainTex,v.uv+step2)) * .135928;
                c += (tex2D(_MainTex,v.uv-step3) + tex2D(_MainTex,v.uv+step3)) * .051383;
                c += (tex2D(_MainTex,v.uv-step4) + tex2D(_MainTex,v.uv+step4)) * .012595;
                c.a = 1;
                return c;
            }
            ENDCG
        }
    }
}

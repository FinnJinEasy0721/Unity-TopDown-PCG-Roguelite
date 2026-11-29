Shader "TopDown/ScreenBlur"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _BlurSize ("Blur Size", Float) = 2.4
    }

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        // 横向
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _BlurSize;

            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 step = float2(_MainTex_TexelSize.x * _BlurSize, 0.0);
                fixed4 color = tex2D(_MainTex, i.uv) * 0.2270270270;
                color += tex2D(_MainTex, i.uv + step) * 0.1945945946;
                color += tex2D(_MainTex, i.uv - step) * 0.1945945946;
                color += tex2D(_MainTex, i.uv + step * 2.0) * 0.1216216216;
                color += tex2D(_MainTex, i.uv - step * 2.0) * 0.1216216216;
                color += tex2D(_MainTex, i.uv + step * 3.0) * 0.0540540541;
                color += tex2D(_MainTex, i.uv - step * 3.0) * 0.0540540541;
                color += tex2D(_MainTex, i.uv + step * 4.0) * 0.0162162162;
                color += tex2D(_MainTex, i.uv - step * 4.0) * 0.0162162162;
                return color;
            }
            ENDCG
        }

        // 纵向
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _BlurSize;

            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 step = float2(0.0, _MainTex_TexelSize.y * _BlurSize);
                fixed4 color = tex2D(_MainTex, i.uv) * 0.2270270270;
                color += tex2D(_MainTex, i.uv + step) * 0.1945945946;
                color += tex2D(_MainTex, i.uv - step) * 0.1945945946;
                color += tex2D(_MainTex, i.uv + step * 2.0) * 0.1216216216;
                color += tex2D(_MainTex, i.uv - step * 2.0) * 0.1216216216;
                color += tex2D(_MainTex, i.uv + step * 3.0) * 0.0540540541;
                color += tex2D(_MainTex, i.uv - step * 3.0) * 0.0540540541;
                color += tex2D(_MainTex, i.uv + step * 4.0) * 0.0162162162;
                color += tex2D(_MainTex, i.uv - step * 4.0) * 0.0162162162;
                return color;
            }
            ENDCG
        }
    }

    Fallback Off
}

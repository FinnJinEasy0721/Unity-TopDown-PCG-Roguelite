Shader "TopDown/FenceMetal"
{
    Properties
    {
        _MainTex ("Metal", 2D) = "white" {}
        _RustTex ("Rust", 2D) = "gray" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _RustTiling ("Rust Tiling", Float) = 0.7
        _Metallic ("Metallic", Range(0,1)) = 0.35
        _Glossiness ("Smoothness", Range(0,1)) = 0.45
        _RustMetallic ("Rust Metallic", Range(0,1)) = 0.06
        _RustGlossiness ("Rust Smoothness", Range(0,1)) = 0.14
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _RustTex;
        float _RustTiling;
        fixed4 _Color;
        half _Metallic;
        half _Glossiness;
        half _RustMetallic;
        half _RustGlossiness;

        struct Input
        {
            float2 uv_MainTex;
            // 顶点色 R 通道 = 该顶点处的锈蚀程度（生成网格时按高度与噪声烘焙）
            float4 color : COLOR;
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 metal = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            fixed4 rust = tex2D(_RustTex, IN.uv_MainTex * _RustTiling);

            // 顶点色给基调，锈斑贴图做细碎的明暗起伏，避免整根钢丝颜色过于均匀
            half amount = saturate(IN.color.r + (rust.r - 0.55) * 0.35);

            o.Albedo = lerp(metal.rgb, rust.rgb * _Color.rgb, amount);
            o.Metallic = lerp(_Metallic, _RustMetallic, amount);
            o.Smoothness = lerp(_Glossiness, _RustGlossiness, amount);
            o.Alpha = 1;
        }
        ENDCG
    }

    Fallback "Diffuse"
}

// 建筑外表面（不透明）：一张 Albedo 贴图 + 顶点色染色 + 顶点色 alpha 控制的窗户自发光。
// 同一张墙贴图配合不同顶点色就能得到不同类型的墙色，所以一栋楼只需要很少几个材质。
Shader "TopDown/BuildingSurface"
{
    Properties
    {
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Metallic ("Metallic", Range(0,1)) = 0
        _Glossiness ("Smoothness", Range(0,1)) = 0.15
        [HDR] _EmissionMap ("Emission", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0,0,0,1)
        _EmissionStrength ("Emission Strength", Float) = 0
        [Toggle] _VertexTint ("Use Vertex Tint", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _EmissionMap;
        half4 _Color;
        half4 _EmissionColor;
        half _Metallic;
        half _Glossiness;
        half _EmissionStrength;
        half _VertexTint;

        struct Input
        {
            float2 uv_MainTex;
            float4 color : COLOR;
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            half4 tex = tex2D(_MainTex, IN.uv_MainTex);
            half3 tint = lerp(half3(1, 1, 1), IN.color.rgb, _VertexTint);
            o.Albedo = tex.rgb * _Color.rgb * tint;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Alpha = 1;

            // 顶点色 alpha 标记「亮着的窗」，门与卷帘门写 0 所以不会发光
            half3 emissionTex = tex2D(_EmissionMap, IN.uv_MainTex).rgb;
            o.Emission = emissionTex * _EmissionColor.rgb * _EmissionStrength * IN.color.a;
        }
        ENDCG
    }

    FallBack "Diffuse"
}

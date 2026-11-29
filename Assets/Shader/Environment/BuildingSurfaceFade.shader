// 建筑外表面（半透明）：高层挡住玩家视线时整体换成这版材质淡出。
// 必须 ZWrite Off —— 否则淡出后建筑仍会写深度，把建筑后面的玩家剔除掉。
Shader "TopDown/BuildingSurfaceFade"
{
    Properties
    {
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Alpha ("Alpha", Range(0,1)) = 0.22
        _Metallic ("Metallic", Range(0,1)) = 0
        _Glossiness ("Smoothness", Range(0,1)) = 0.15
        [HDR] _EmissionMap ("Emission", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0,0,0,1)
        _EmissionStrength ("Emission Strength", Float) = 0
        [Toggle] _VertexTint ("Use Vertex Tint", Float) = 1
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        LOD 200
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        CGPROGRAM
        #pragma surface surf Standard alpha:fade fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _EmissionMap;
        half4 _Color;
        half4 _EmissionColor;
        half _Alpha;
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
            // 透明度只由材质决定：不能让「暗窗顶点 a=0」把窗框也变透明
            o.Alpha = _Alpha;

            half3 emissionTex = tex2D(_EmissionMap, IN.uv_MainTex).rgb;
            o.Emission = emissionTex * _EmissionColor.rgb * _EmissionStrength * IN.color.a;
        }
        ENDCG
    }

    FallBack "Transparent/Diffuse"
}

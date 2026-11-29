// 程序化树木表面：不使用任何贴图，颜色全部来自顶点色（分段树皮明暗、叶簇色差）。
// 低多边形造型靠网格本身的平面法线体现，这里只要把顶点色当作 Albedo 即可。
Shader "TopDown/TreeSurface"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Metallic ("Metallic", Range(0,1)) = 0
        _Glossiness ("Smoothness", Range(0,1)) = 0.08
        [Toggle] _VertexTint ("Use Vertex Color", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        half4 _Color;
        half _Metallic;
        half _Glossiness;
        half _VertexTint;

        struct Input
        {
            float4 color : COLOR;
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            half3 tint = lerp(half3(1, 1, 1), IN.color.rgb, _VertexTint);
            o.Albedo = tint * _Color.rgb;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Alpha = 1;
        }
        ENDCG
    }

    FallBack "Diffuse"
}

Shader "TopDown/UI/ScopeVignette"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        _CenterUV ("Center UV", Vector) = (0.5, 0.5, 0, 0)
        _Aspect ("Aspect", Float) = 1.7777
        _Radius ("Radius", Float) = 0.34
        _Softness ("Softness", Float) = 0.16
        _Opacity ("Opacity", Float) = 0.92
        _VignetteColor ("Vignette Color", Color) = (0, 0, 0, 1)
        _RingWidth ("Ring Width", Float) = 0.006
        _RingColor ("Ring Color", Color) = (0.86, 0.92, 1, 0.5)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _VignetteColor;
            fixed4 _RingColor;
            float4 _CenterUV;
            float _Aspect;
            float _Radius;
            float _Softness;
            float _Opacity;
            float _RingWidth;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // 以屏幕高度为基准归一化：宽高比只影响水平方向，圆形在任何分辨率下都不会被拉成椭圆
                float2 d = i.uv - _CenterUV.xy;
                d.x *= _Aspect;
                float dist = length(d);

                float vignette = smoothstep(_Radius, _Radius + _Softness, dist) * _Opacity;

                float ring = 0;
                if (_RingWidth > 0.0001h)
                {
                    float ringDist = abs(dist - _Radius);
                    ring = 1 - smoothstep(_RingWidth * 0.4h, _RingWidth, ringDist);
                }

                fixed3 rgb = lerp(_VignetteColor.rgb, _RingColor.rgb, ring);
                float alpha = max(vignette, ring * _RingColor.a);
                return fixed4(rgb, alpha) * i.color;
            }
            ENDCG
        }
    }
}

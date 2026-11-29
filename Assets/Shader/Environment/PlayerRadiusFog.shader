Shader "TopDown/PlayerRadiusFog"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _FogColor ("Fog Color", Color) = (0.64, 0.68, 0.74, 1)
        _NearDistance ("Near Distance", Float) = 5
        _FarDistance ("Far Distance", Float) = 18
        _Falloff ("Falloff", Range(0.2, 4)) = 1.4
        _Opacity ("Opacity", Range(0, 1)) = 0.85
        _Center ("Player Center (XYZ)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;

            float4 _FogColor;
            float _NearDistance;
            float _FarDistance;
            float _Falloff;
            float _Opacity;
            float4 _Center;

            // 相机基向量 + 投影参数：每个像素还原成一条视线，与 y=0 求交得到地面点
            float4 _CamPos;
            float4 _CamRight;
            float4 _CamUp;
            float4 _CamForward;
            float _HalfHeight;   // 正交：视野半高（米）
            float _TanHalfFov;   // 透视：竖直视野半角的正切
            float _Orthographic; // 1 = 正交，0 = 透视
            float _Aspect;

            float4 frag(v2f_img i) : SV_Target
            {
                float4 color = tex2D(_MainTex, i.uv);

                // i.uv 的原点与屏幕一致（左下为 0），直接映射到「上为正」的屏幕坐标
                float2 ndc = i.uv * 2.0 - 1.0;

                float3 rayDirection;
                float3 origin;
                if (_Orthographic > 0.5)
                {
                    // 正交：所有像素共享视线方向，起点在对应像素的平面上
                    rayDirection = _CamForward.xyz;
                    origin = _CamPos.xyz
                        + _CamRight.xyz * (ndc.x * _HalfHeight * _Aspect)
                        + _CamUp.xyz * (ndc.y * _HalfHeight);
                }
                else
                {
                    // 透视：从相机位置沿每个像素自己的方向发散出去
                    rayDirection = normalize(_CamForward.xyz
                        + _CamRight.xyz * (ndc.x * _TanHalfFov * _Aspect)
                        + _CamUp.xyz * (ndc.y * _TanHalfFov));
                    origin = _CamPos.xyz;
                }

                // 相机朝下看，射线朝下，地面交点恒存在；接近水平时退化成一个极大值
                float t = max(origin.y, 0.0) / max(-rayDirection.y, 0.0001);
                float3 ground = origin + rayDirection * t;

                float distanceToPlayer = length(ground.xz - _Center.xz);
                float t01 = saturate((distanceToPlayer - _NearDistance) / max(_FarDistance - _NearDistance, 0.001));
                float amount = pow(t01, _Falloff) * _Opacity;

                color.rgb = lerp(color.rgb, _FogColor.rgb, saturate(amount));
                return color;
            }
            ENDCG
        }
    }

    Fallback Off
}

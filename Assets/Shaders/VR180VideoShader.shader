Shader "Custom/VR180VideoShader"
{
    Properties
    {
        _MainTex ("Video RenderTexture", 2D) = "black" {}
        [Enum(2D_Flat,0, SideBySide_3D,1, TopBottom_3D,2)] _StereoMode ("Stereo Mode", Float) = 0
        [Enum(VR180,0, VR360,1)] _ViewAngle ("View Angle", Float) = 1
        [Enum(ERP_Standard,0, EAC_3x2,1, EAC_2x3_Rotated,2)] _ProjectionType ("Projection Type", Float) = 0
        _Zoom ("Zoom Scale", Range(0.5, 2.0)) = 1.0
        [Toggle] _FlipY ("Flip Y (Android Video Fix)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 100
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            #define PI 3.14159265359

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float4 vertex : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float _StereoMode;
            float _ViewAngle;
            float _ProjectionType;
            float _Zoom;
            float _FlipY;

            // 统一世界坐标系：u = 0.5 时 theta = 0，直接对应正前方 Z+ 轴
            float3 UVToDirection(float2 uv)
            {
                float theta = (uv.x - 0.5) * 2.0 * PI;
                float phi = (uv.y - 0.5) * PI;
                float cosPhi = cos(phi);
                return float3(
                    cosPhi * sin(theta),
                    sin(phi),
                    cosPhi * cos(theta)
                );
            }

            // 标准 3列 x 2行 EAC 映射
            float2 ConvertToEAC_3x2(float2 uv)
            {
                float3 dir = UVToDirection(uv);
                float3 absDir = abs(dir);
                float maxAxis = max(absDir.x, max(absDir.y, absDir.z));
                float2 faceUV;
                float2 tileOffset;

                if (maxAxis == absDir.x)
                {
                    if (dir.x < 0.0) // 左面 (-X) -> 上排左 (0, 1)
                    {
                        faceUV = float2(dir.z, dir.y) / absDir.x;
                        tileOffset = float2(0.0, 1.0);
                    }
                    else // 右面 (+X) -> 上排右 (2, 1)
                    {
                        faceUV = float2(-dir.z, dir.y) / absDir.x;
                        tileOffset = float2(2.0, 1.0);
                    }
                }
                else if (maxAxis == absDir.z)
                {
                    if (dir.z > 0.0) // 正面 (+Z) -> 上排中 (1, 1)
                    {
                        faceUV = float2(dir.x, dir.y) / absDir.z;
                        tileOffset = float2(1.0, 1.0);
                    }
                    else // 背面 (-Z) -> 下排中 (1, 0)
                    {
                        float2 normalUV = float2(-dir.x, dir.y) / absDir.z;
                        faceUV = float2(normalUV.y, -normalUV.x);
                        tileOffset = float2(1.0, 0.0);
                    }
                }
                else // maxAxis == absDir.y
                {
                    if (dir.y < 0.0) // 底面 (-Y) -> 下排左 (0, 0)
                    {
                        float2 normalUV = float2(dir.x, dir.z) / absDir.y;
                        faceUV = float2(-normalUV.y, normalUV.x);
                        tileOffset = float2(0.0, 0.0);
                    }
                    else // 上面 (+Y) -> 下排右 (2, 0)
                    {
                        float2 normalUV = float2(dir.x, -dir.z) / absDir.y;
                        faceUV = float2(-normalUV.y, normalUV.x);
                        tileOffset = float2(2.0, 0.0);
                    }
                }

                faceUV = atan(faceUV) * (4.0 / PI);
                float2 normUV = faceUV * 0.499 + 0.5;
                return (tileOffset + normUV) / float2(3.0, 2.0);
            }

            // 整体逆时针旋转90度的 2列 x 3行 EAC 映射
            float2 ConvertToEAC_2x3_Rotated(float2 uv)
            {
                float2 eac3x2 = ConvertToEAC_3x2(uv);
                return float2(1.0 - eac3x2.y, eac3x2.x);
            }

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.uv;

                if (_FlipY > 0.5)
                {
                    uv.y = 1.0 - uv.y;
                }

                // 0. 等比光学变焦 (_Zoom)：以正前方中心 (0.5, 0.5) 为锚点放大或缩小
                if (_Zoom != 1.0)
                {
                    uv = (uv - 0.5) / _Zoom + 0.5;
                    // 缩小时超出原画范围的区域填充纯黑
                    if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                    {
                        return fixed4(0, 0, 0, 1);
                    }
                }

                // 1. 视角模式处理：普通 ERP 180° 模式下裁切脑后区域
                if (_ProjectionType < 0.5 && _ViewAngle < 0.5)
                {
                    if (uv.x < 0.25 || uv.x > 0.75)
                    {
                        return fixed4(0, 0, 0, 1);
                    }
                    uv.x = (uv.x - 0.25) * 2.0;
                }

                // 2. 执行 EAC 投影映射
                if (_ProjectionType == 1.0)
                {
                    uv = ConvertToEAC_3x2(uv);
                }
                else if (_ProjectionType == 2.0)
                {
                    uv = ConvertToEAC_2x3_Rotated(uv);
                }

                // 3. 立体分屏采样 (2D / 左右3D / 上下3D)
                if (_StereoMode == 1.0) // 左右 3D (SBS)
                {
                    uv.x = uv.x * 0.5 + (unity_StereoEyeIndex * 0.5);
                }
                else if (_StereoMode == 2.0) // 上下 3D (TB)
                {
                    uv.y = uv.y * 0.5 + ((1.0 - unity_StereoEyeIndex) * 0.5);
                }

                return tex2D(_MainTex, uv);
            }
            ENDCG
        }
    }
}

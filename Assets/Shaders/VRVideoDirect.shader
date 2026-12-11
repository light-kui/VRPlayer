Shader "Custom/VRVideoDirect"
{
    Properties
    {
        [HideInInspector] _MainTex ("Video Texture", 2D) = "black" {}
        [HideInInspector] _VideoSize ("Video Resolution (w, h, 1/w, 1/h)", Vector) = (0, 0, 0, 0)
        [Toggle] _IsFlatScreen ("Is Flat 2D Screen (1=Flat, 0=Sphere)", Float) = 0
        [Enum(2D_Flat,0, SideBySide_3D,1, TopBottom_3D,2)] _StereoMode ("Stereo Mode", Float) = 0
        [Enum(VR180,0, VR360,1)] _ViewAngle ("View Angle", Float) = 0
        [Enum(ERP_Standard,0, EAC_3x2,1, EAC_2x3_Rotated,2, Fisheye,3)] _ProjectionType ("Projection Type", Float) = 0
        _FisheyeFOV ("Fisheye FOV (Degrees)", Range(120, 240)) = 180.0
        _Zoom ("Zoom Scale", Range(0.5, 2.0)) = 1.0
        [Toggle] _FlipY ("Flip Y (Android Video Fix)", Float) = 0
        [Toggle] _ForceMono ("Force Mono (Left Eye Only)", Float) = 0
    }

    // SubShader 0: Windows PC 编辑器调试专用 (支持 2D / 3D / 180 / 360 / EAC / Fisheye / Zoom)
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma exclude_renderers gles gles3
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float3 localPos : TEXCOORD1;
                float4 vertex : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize; // Unity 自动传入: (1/w, 1/h, w, h)
            float4 _VideoSize;
            float _IsFlatScreen;
            float _StereoMode;
            float _ViewAngle;
            float _ProjectionType;
            float _FisheyeFOV;
            float _Zoom;
            float _FlipY;
            float _ForceMono;

            static const float PI = 3.14159265359;

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.localPos = v.vertex.xyz;
                return o;
            }

            // 直接使用精确的 3D 球面方向 dir，并用精确半纹素内缩防止接缝渗色且不挖掉像素
            float2 CalcEAC3x2CG(float3 dir, float2 facePixelSize)
            {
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
                float2 normUV = faceUV * 0.5 + 0.5;

                // 精确半纹素内缩（替代原硬编码 0.4985），消除接缝混色的同时保证线条零断阶
                float2 halfTexel = 0.35 / max(facePixelSize, float2(1.0, 1.0));
                normUV = clamp(normUV, halfTexel, 1.0 - halfTexel);

                return (tileOffset + normUV) / float2(3.0, 2.0);
            }

            float2 CalcEAC2x3RotatedCG(float3 dir, float2 facePixelSize)
            {
                // 注意：2x3 旋转后，单个面在 3x2 坐标系下的宽高互换
                float2 eac3x2 = CalcEAC3x2CG(dir, float2(facePixelSize.y, facePixelSize.x));
                return float2(1.0 - eac3x2.y, eac3x2.x);
            }

            // 等距鱼眼投影 (支持 180 / 190 / 200 等任意视角，超出视野返回 (-1, -1))
            float2 CalcFisheyeCG(float3 dir, float fovDeg)
            {
                float halfFovRad = radians(max(fovDeg, 10.0) * 0.5);
                float theta = acos(clamp(dir.z, -1.0, 1.0));
                if (theta > halfFovRad)
                {
                    return float2(-1.0, -1.0);
                }
                float r = (theta / halfFovRad) * 0.5;
                float lenXY = length(dir.xy);
                float2 dir2D = (lenXY > 1e-5) ? (dir.xy / lenXY) : float2(0.0, 0.0);
                return float2(0.5, 0.5) + dir2D * r;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.uv;

                // 计算单眼纹理的像素分辨率，用于精确半纹素防渗色
                float2 eyeTexSize = (_VideoSize.x > 16.0) ? _VideoSize.xy : _MainTex_TexelSize.zw;
                if (_StereoMode > 0.5 && _StereoMode < 1.5) eyeTexSize.x *= 0.5;
                else if (_StereoMode > 1.5) eyeTexSize.y *= 0.5;

                // 1. 区分 2D 平面巨幕与全景球幕
                if (_IsFlatScreen < 0.5)
                {
                    float3 dir = normalize(i.localPos);
                    if (_ProjectionType > 2.5) {
                        uv = CalcFisheyeCG(dir, _FisheyeFOV);
                        if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                            return fixed4(0, 0, 0, 1);
                    } else if (_ProjectionType > 1.5) {
                        uv = CalcEAC2x3RotatedCG(dir, eyeTexSize / float2(2.0, 3.0));
                    } else if (_ProjectionType > 0.5) {
                        uv = CalcEAC3x2CG(dir, eyeTexSize / float2(3.0, 2.0));
                    } else {
                        float lon = atan2(dir.x, dir.z);
                        float lat = asin(clamp(dir.y, -1.0, 1.0));
                        if (_ViewAngle < 0.5) {
                            if (dir.z < 0.0) return fixed4(0, 0, 0, 1);
                            uv.x = lon / PI + 0.5;
                        } else {
                            uv.x = lon / (2.0 * PI) + 0.5;
                        }
                        uv.y = lat / PI + 0.5;
                    }
                }

                // 2. 中心缩放 (_Zoom)
                float z = max(_Zoom, 0.1);
                uv = (uv - 0.5) / z + 0.5;
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                    return fixed4(0, 0, 0, 1);

                // 3. 3D 左右/上下分屏
                int eyeIndex = (_ForceMono > 0.5) ? 0 : unity_StereoEyeIndex;
                if (_StereoMode > 0.5 && _StereoMode < 1.5) {
                    uv.x = uv.x * 0.5 + (eyeIndex == 1 ? 0.5 : 0.0);
                } else if (_StereoMode > 1.5) {
                    uv.y = uv.y * 0.5 + (eyeIndex == 0 ? 0.5 : 0.0);
                }

                // 4. 垂直翻转修正
                if (_FlipY > 0.5) {
                    uv.y = 1.0 - uv.y;
                }

                return tex2Dlod(_MainTex, float4(uv, 0.0, 0.0));
            }
            ENDCG
        }
    }

    // SubShader 1: Android 奇遇真机零拷贝专用 (支持 Single-Pass Instanced / MultiView + OES)
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off
        Pass
        {
            GLSLPROGRAM
            #pragma only_renderers gles3 gles
            #pragma multi_compile __ STEREO_MULTIVIEW_ON STEREO_INSTANCING_ON

            #ifdef VERTEX
            #if defined(STEREO_MULTIVIEW_ON)
            #extension GL_OVR_multiview : enable
            #extension GL_OVR_multiview2 : enable
            layout(num_views = 2) in;
            #endif

            varying vec2 v_uv;
            varying vec3 v_localPos;
            flat varying int v_eyeIndex;

            void main()
            {
                v_uv = gl_MultiTexCoord0.xy;
                v_localPos = gl_Vertex.xyz;

                #if defined(STEREO_MULTIVIEW_ON)
                v_eyeIndex = int(gl_ViewID_OVR);
                #elif defined(STEREO_INSTANCING_ON)
                v_eyeIndex = gl_InstanceID;
                #else
                v_eyeIndex = 0;
                #endif

                gl_Position = gl_ModelViewProjectionMatrix * gl_Vertex;
            }
            #endif

            #ifdef FRAGMENT
            #if defined(SHADER_API_GLES30) || defined(SHADER_API_GLES3)
            #extension GL_OES_EGL_image_external_essl3 : enable
            #else
            #extension GL_OES_EGL_image_external : require
            #endif

            uniform samplerExternalOES _MainTex;
            uniform vec4 _MainTex_TexelSize;
            uniform vec4 _VideoSize;
            uniform float _IsFlatScreen;
            uniform float _StereoMode;
            uniform float _ViewAngle;
            uniform float _ProjectionType;
            uniform float _FisheyeFOV;
            uniform float _Zoom;
            uniform float _FlipY;
            uniform float _ForceMono;
            uniform int unity_StereoEyeIndex;

            varying vec2 v_uv;
            varying vec3 v_localPos;
            flat varying int v_eyeIndex;

            const float PI = 3.14159265359;

            vec2 CalcEAC3x2(vec3 dir, vec2 facePixelSize)
            {
                vec3 absDir = abs(dir);
                float maxAxis = max(absDir.x, max(absDir.y, absDir.z));
                vec2 faceUV;
                vec2 tileOffset;

                if (maxAxis == absDir.x)
                {
                    if (dir.x < 0.0) // 左面 (-X) -> 上排左 (0, 1)
                    {
                        faceUV = vec2(dir.z, dir.y) / absDir.x;
                        tileOffset = vec2(0.0, 1.0);
                    }
                    else // 右面 (+X) -> 上排右 (2, 1)
                    {
                        faceUV = vec2(-dir.z, dir.y) / absDir.x;
                        tileOffset = vec2(2.0, 1.0);
                    }
                }
                else if (maxAxis == absDir.z)
                {
                    if (dir.z > 0.0) // 正面 (+Z) -> 上排中 (1, 1)
                    {
                        faceUV = vec2(dir.x, dir.y) / absDir.z;
                        tileOffset = vec2(1.0, 1.0);
                    }
                    else // 背面 (-Z) -> 下排中 (1, 0)
                    {
                        vec2 normalUV = vec2(-dir.x, dir.y) / absDir.z;
                        faceUV = vec2(normalUV.y, -normalUV.x);
                        tileOffset = vec2(1.0, 0.0);
                    }
                }
                else // maxAxis == absDir.y
                {
                    if (dir.y < 0.0) // 底面 (-Y) -> 下排左 (0, 0)
                    {
                        vec2 normalUV = vec2(dir.x, dir.z) / absDir.y;
                        faceUV = vec2(-normalUV.y, normalUV.x);
                        tileOffset = vec2(0.0, 0.0);
                    }
                    else // 上面 (+Y) -> 下排右 (2, 0)
                    {
                        vec2 normalUV = vec2(dir.x, -dir.z) / absDir.y;
                        faceUV = vec2(-normalUV.y, normalUV.x);
                        tileOffset = vec2(2.0, 0.0);
                    }
                }

                faceUV = atan(faceUV) * (4.0 / PI);
                vec2 normUV = faceUV * 0.5 + 0.5;

                // 精确半纹素内缩，防止 OES 外部纹理在立方体面边缘发生双线性跨界渗色
                vec2 halfTexel = 0.5 / max(facePixelSize, vec2(1.0, 1.0));
                normUV = clamp(normUV, halfTexel, 1.0 - halfTexel);

                return (tileOffset + normUV) / vec2(3.0, 2.0);
            }

            vec2 CalcEAC2x3Rotated(vec3 dir, vec2 facePixelSize)
            {
                vec2 eac3x2 = CalcEAC3x2(dir, vec2(facePixelSize.y, facePixelSize.x));
                return vec2(1.0 - eac3x2.y, eac3x2.x);
            }

            vec2 CalcFisheye(vec3 dir, float fovDeg)
            {
                float halfFovRad = radians(max(fovDeg, 10.0) * 0.5);
                float theta = acos(clamp(dir.z, -1.0, 1.0));
                if (theta > halfFovRad)
                {
                    return vec2(-1.0, -1.0);
                }
                float r = (theta / halfFovRad) * 0.5;
                float lenXY = length(dir.xy);
                vec2 dir2D = (lenXY > 1e-5) ? (dir.xy / lenXY) : vec2(0.0, 0.0);
                return vec2(0.5, 0.5) + dir2D * r;
            }

            void main()
            {
                vec2 uv = v_uv;

                vec2 eyeTexSize = (_VideoSize.x > 16.0) ? _VideoSize.xy : _MainTex_TexelSize.zw;
                if (_StereoMode > 0.5 && _StereoMode < 1.5) eyeTexSize.x *= 0.5;
                else if (_StereoMode > 1.5) eyeTexSize.y *= 0.5;

                if (_IsFlatScreen < 0.5)
                {
                    vec3 dir = normalize(v_localPos);
                    if (_ProjectionType > 2.5) {
                        uv = CalcFisheye(dir, _FisheyeFOV);
                        if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) {
                            gl_FragColor = vec4(0.0, 0.0, 0.0, 1.0);
                            return;
                        }
                    } else if (_ProjectionType > 1.5) {
                        uv = CalcEAC2x3Rotated(dir, eyeTexSize / vec2(2.0, 3.0));
                    } else if (_ProjectionType > 0.5) {
                        uv = CalcEAC3x2(dir, eyeTexSize / vec2(3.0, 2.0));
                    } else {
                        float lon = atan(dir.x, dir.z);
                        float lat = asin(clamp(dir.y, -1.0, 1.0));
                        if (_ViewAngle < 0.5) {
                            if (dir.z < 0.0) {
                                gl_FragColor = vec4(0.0, 0.0, 0.0, 1.0);
                                return;
                            }
                            uv.x = lon / PI + 0.5;
                        } else {
                            uv.x = lon / (2.0 * PI) + 0.5;
                        }
                        uv.y = lat / PI + 0.5;
                    }
                }

                float z = max(_Zoom, 0.1);
                uv = (uv - 0.5) / z + 0.5;
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) {
                    gl_FragColor = vec4(0.0, 0.0, 0.0, 1.0);
                    return;
                }

                #if defined(STEREO_MULTIVIEW_ON) || defined(STEREO_INSTANCING_ON)
                int rawEye = v_eyeIndex;
                #else
                int rawEye = unity_StereoEyeIndex;
                #endif

                int eyeIndex = (_ForceMono > 0.5) ? 0 : rawEye;

                if (_StereoMode > 0.5 && _StereoMode < 1.5) {
                    uv.x = uv.x * 0.5 + (eyeIndex == 1 ? 0.5 : 0.0);
                } else if (_StereoMode > 1.5) {
                    uv.y = uv.y * 0.5 + (eyeIndex == 0 ? 0.5 : 0.0);
                }

                if (_FlipY > 0.5) {
                    uv.y = 1.0 - uv.y;
                }

                #if defined(SHADER_API_GLES30) || defined(SHADER_API_GLES3)
                vec4 color = textureLod(_MainTex, uv, 0.0);
                #else
                vec4 color = texture2D(_MainTex, uv);
                #endif

                gl_FragColor = vec4(clamp(color.rgb, 0.0, 0.996), 1.0);
            }
            #endif
            ENDGLSL
        }
    }
    Fallback "Unlit/Texture"
}

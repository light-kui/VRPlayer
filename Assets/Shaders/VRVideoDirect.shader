Shader "Custom/VRVideoDirect2"
{
    Properties
    {
        [HideInInspector] _MainTex ("Video Texture", 2D) = "black" {}
        [HideInInspector] _VideoSize ("Video Resolution (w, h, 1/w, 1/h)", Vector) = (0, 0, 0, 0)

        [Header(Projection and Stereo)]
        [Toggle] _IsFlatScreen ("Is Flat 2D Screen (1=Flat, 0=Sphere)", Float) = 0
        [Enum(2D_Flat,0, SideBySide_3D,1, TopBottom_3D,2)] _StereoMode ("Stereo Mode", Float) = 0
        [Enum(VR180,0, VR360,1)] _ViewAngle ("View Angle", Float) = 0
        [Enum(ERP_Standard,0, EAC_3x2,1, EAC_2x3_Rotated,2, Fisheye,3)] _ProjectionType ("Projection Type", Float) = 0
        _FisheyeFOV ("Fisheye FOV (Degrees)", Range(120, 240)) = 180.0
        _Zoom ("Zoom Scale", Range(0.75, 2.0)) = 1.0
        [Toggle] _FlipY ("Flip Y (Android Video Fix)", Float) = 0
        [Toggle] _ForceMono ("Force Mono (Left Eye Only)", Float) = 0

        [Header(3D Stereo Tuning)]
        [Toggle] _SwapEyes ("Swap Left / Right Eyes", Float) = 0
        _StereoOffset ("Stereo Convergence / IPD Offset", Range(-0.05, 0.05)) = 0.0
        _VerticalOffset ("Vertical Eye Alignment Offset", Range(-0.05, 0.05)) = 0.0
        _RollOffset ("Binocular Roll Alignment (Degrees)", Range(-5.0, 5.0)) = 0.0

        [Header(Image Enhancement)]
        _Sharpness ("CAS Edge Sharpness", Range(0.0, 1.0)) = 0.0
        _HDRFix ("HDR-to-SDR De-Haze (ACES)", Range(0.0, 1.0)) = 0.0
        _ShadowBoost ("Shadow Detail Boost", Range(0.0, 1.0)) = 0.0
        _Brightness ("Brightness", Range(0.5, 1.5)) = 1.0
        _Contrast ("Contrast", Range(0.5, 1.5)) = 1.0
        _Saturation ("Saturation", Range(0.0, 2.0)) = 1.0
        _EyeCare ("Eye Care (Warm / Low Blue Light)", Range(0.0, 1.0)) = 0.0
        [Toggle] _Deband ("Anti-Banding Dither", Float) = 1
    }

    // SubShader 0: Windows PC 编辑器调试专用 (含全套画质与 3D 立体增强管线)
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
            float4 _MainTex_TexelSize;
            float4 _VideoSize;
            float _IsFlatScreen;
            float _StereoMode;
            float _ViewAngle;
            float _ProjectionType;
            float _FisheyeFOV;
            float _Zoom;
            float _FlipY;
            float _ForceMono;

            // 3D 与画质增强参数
            float _SwapEyes;
            float _StereoOffset;
            float _VerticalOffset;
            float _RollOffset;
            float _Sharpness;
            float _HDRFix;
            float _ShadowBoost;
            float _Brightness;
            float _Contrast;
            float _Saturation;
            float _EyeCare;
            float _Deband;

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

            float2 CalcEAC3x2CG(float3 dir, float2 facePixelSize)
            {
                float3 absDir = abs(dir);
                float maxAxis = max(absDir.x, max(absDir.y, absDir.z));
                float2 faceUV;
                float2 tileOffset;

                if (maxAxis == absDir.x)
                {
                    if (dir.x < 0.0) { faceUV = float2(dir.z, dir.y) / absDir.x; tileOffset = float2(0.0, 1.0); }
                    else { faceUV = float2(-dir.z, dir.y) / absDir.x; tileOffset = float2(2.0, 1.0); }
                }
                else if (maxAxis == absDir.z)
                {
                    if (dir.z > 0.0) { faceUV = float2(dir.x, dir.y) / absDir.z; tileOffset = float2(1.0, 1.0); }
                    else
                    {
                        float2 normalUV = float2(-dir.x, dir.y) / absDir.z;
                        faceUV = float2(normalUV.y, -normalUV.x);
                        tileOffset = float2(1.0, 0.0);
                    }
                }
                else
                {
                    if (dir.y < 0.0)
                    {
                        float2 normalUV = float2(dir.x, dir.z) / absDir.y;
                        faceUV = float2(-normalUV.y, normalUV.x);
                        tileOffset = float2(0.0, 0.0);
                    }
                    else
                    {
                        float2 normalUV = float2(dir.x, -dir.z) / absDir.y;
                        faceUV = float2(-normalUV.y, normalUV.x);
                        tileOffset = float2(2.0, 0.0);
                    }
                }

                faceUV = atan(faceUV) * (4.0 / PI);
                float2 normUV = faceUV * 0.5 + 0.5;

                float2 halfTexel = 0.5 / max(facePixelSize, float2(1.0, 1.0));
                normUV = clamp(normUV, halfTexel, 1.0 - halfTexel);

                return (tileOffset + normUV) / float2(3.0, 2.0);
            }

            float2 CalcEAC2x3RotatedCG(float3 dir, float2 facePixelSize)
            {
                float2 eac3x2 = CalcEAC3x2CG(dir, float2(facePixelSize.y, facePixelSize.x));
                return float2(1.0 - eac3x2.y, eac3x2.x);
            }

            float2 CalcFisheyeCG(float3 dir, float fovDeg)
            {
                float halfFovRad = radians(max(fovDeg, 10.0) * 0.5);
                float theta = acos(clamp(dir.z, -1.0, 1.0));
                if (theta > halfFovRad) return float2(-1.0, -1.0);
                float r = (theta / halfFovRad) * 0.5;
                float lenXY = length(dir.xy);
                float2 dir2D = (lenXY > 1e-5) ? (dir.xy / lenXY) : float2(0.0, 0.0);
                return float2(0.5, 0.5) + dir2D * r;
            }

            // 轻量级 AMD FidelityFX CAS 对比度自适应锐化（带 UV 安全边界限制，防止跨 EAC 面渗色）
            float3 SampleWithCAS(float2 uv, float2 texSize, float sharpness, float2 minBound, float2 maxBound)
            {
                float3 c = tex2Dlod(_MainTex, float4(uv, 0.0, 0.0)).rgb;
                if (sharpness <= 0.001) return c;

                float2 stepUV = 1.0 / max(texSize, float2(1.0, 1.0));
                float3 n = tex2Dlod(_MainTex, float4(clamp(uv + float2(0.0,  stepUV.y), minBound, maxBound), 0.0, 0.0)).rgb;
                float3 s = tex2Dlod(_MainTex, float4(clamp(uv + float2(0.0, -stepUV.y), minBound, maxBound), 0.0, 0.0)).rgb;
                float3 e = tex2Dlod(_MainTex, float4(clamp(uv + float2( stepUV.x, 0.0), minBound, maxBound), 0.0, 0.0)).rgb;
                float3 w = tex2Dlod(_MainTex, float4(clamp(uv + float2(-stepUV.x, 0.0), minBound, maxBound), 0.0, 0.0)).rgb;

                float minG = min(c.g, min(min(n.g, s.g), min(e.g, w.g)));
                float maxG = max(c.g, max(max(n.g, s.g), max(e.g, w.g)));

                float dMinG = minG;
                float dMaxG = 1.0 - maxG;
                float amp = clamp(min(dMinG, dMaxG) / max(maxG, 1e-4), 0.0, 1.0);
                amp = sqrt(amp);

                float peak = lerp(-0.125, -0.20, sharpness);
                float weight = amp * peak * sharpness;

                float3 sharpened = (c + (n + s + e + w) * weight) / (1.0 + 4.0 * weight);
                return saturate(sharpened);
            }

            // HDR / Log 发灰片源还原（BT.2020 -> BT.709 矩阵 + ACES 曲线）
            float3 ApplyHDRToSDR(float3 col, float strength)
            {
                if (strength <= 0.001) return col;

                float3 lin = pow(max(col, 0.0), 1.45);

                float3 bt709;
                bt709.r =  1.6605 * lin.r - 0.5876 * lin.g - 0.0728 * lin.b;
                bt709.g = -0.1246 * lin.r + 1.1329 * lin.g - 0.0083 * lin.b;
                bt709.b = -0.0182 * lin.r - 0.1006 * lin.g + 1.1187 * lin.b;
                bt709 = max(bt709, 0.0) * 1.35;

                float3 aces = (bt709 * (2.51 * bt709 + 0.03)) / (bt709 * (2.43 * bt709 + 0.59) + 0.14);
                aces = pow(saturate(aces), 1.0 / 1.25);

                return lerp(col, aces, strength);
            }

            // 完整画质后处理管线
            float3 ApplyImageEnhancements(float3 col, float2 screenPos)
            {
                col = ApplyHDRToSDR(col, _HDRFix);

                if (_ShadowBoost > 0.001)
                {
                    float luma = dot(col, float3(0.299, 0.587, 0.114));
                    float shadowMask = pow(1.0 - saturate(luma * 2.5), 2.0);
                    col += col * shadowMask * (_ShadowBoost * 1.6) + (shadowMask * _ShadowBoost * 0.035);
                }

                col *= _Brightness;
                col = (col - 0.5) * _Contrast + 0.5;

                float grey = dot(col, float3(0.299, 0.587, 0.114));
                col = lerp(float3(grey, grey, grey), col, _Saturation);

                if (_EyeCare > 0.001)
                {
                    float3 warmTint = float3(1.04, 0.96, 0.78);
                    col *= lerp(float3(1.0, 1.0, 1.0), warmTint, _EyeCare);
                }

                if (_Deband > 0.5)
                {
                    float noise = frac(sin(dot(screenPos, float2(12.9898, 78.233))) * 43758.5453);
                    float dither = (noise - 0.5) / 255.0;
                    col += dither;
                }
                return saturate(col);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.uv;
                float2 fullTexSize = (_VideoSize.x > 16.0) ? _VideoSize.xy : _MainTex_TexelSize.zw;
                float2 eyeTexSize = fullTexSize;
                if (_StereoMode > 0.5 && _StereoMode < 1.5) eyeTexSize.x *= 0.5;
                else if (_StereoMode > 1.5) eyeTexSize.y *= 0.5;

                // 1. 投影坐标计算
                if (_IsFlatScreen < 0.5)
                {
                    float3 dir = normalize(i.localPos);
                    float zSphere = clamp(_Zoom, 0.5, 3.0);
                    if (abs(zSphere - 1.0) > 1e-4)
                    {
                        float3x3 mvRot = (float3x3)UNITY_MATRIX_MV;
                        float3 viewRay = mul(mvRot, dir);
                        viewRay.xy /= zSphere;
                        dir = normalize(mul(viewRay, mvRot));
                    }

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
                            float halfFovRad = radians(clamp(_FisheyeFOV, 140.0, 230.0)) * 0.5;
                            if (abs(lon) > halfFovRad) {
                                return fixed4(0, 0, 0, 1);
                            }
                            uv.x = lon / (2.0 * halfFovRad) + 0.5;
                            uv.y = lat / (2.0 * halfFovRad) + 0.5;
                        } else {
                            uv.x = lon / (2.0 * PI) + 0.5;
                            uv.y = lat / PI + 0.5;
                        }
                    }
                }
                else
                {
                    // 2. 仅针对 2D/3D 平面巨幕执行中心 UV 缩放
                    float z = max(_Zoom, 0.1);
                    uv = (uv - 0.5) / z + 0.5;
                    if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                        return fixed4(0, 0, 0, 1);
                }

                // 3. 3D 立体控制（支持强制单眼、左右眼互换、双目旋转倾角、垂直高低眼对齐、水平收敛调节）
                int eyeIndex = (_ForceMono > 0.5) ? 0 : unity_StereoEyeIndex;
                if (_SwapEyes > 0.5 && _ForceMono < 0.5)
                {
                    eyeIndex = 1 - eyeIndex;
                }
                if (_StereoMode > 0.5)
                {
                    float eyeSign = (eyeIndex == 0) ? 1.0 : -1.0;

                    // 3.1 双目相对旋转倾角校准 (_RollOffset，单位：度)
                    if (abs(_RollOffset) > 1e-4)
                    {
                        float rad = radians(eyeSign * 0.5 * _RollOffset);
                        float s = sin(rad);
                        float c = cos(rad);
                        float aspect = max(eyeTexSize.x / max(eyeTexSize.y, 1.0), 0.1);
                        float2 rel = uv - 0.5;
                        rel.x *= aspect;
                        rel = float2(rel.x * c - rel.y * s, rel.x * s + rel.y * c);
                        rel.x /= aspect;
                        uv = rel + 0.5;
                    }

                    // 3.2 水平视差收敛与垂直高低眼对齐
                    uv.x += eyeSign * _StereoOffset;
                    uv.y += eyeSign * 0.5 * _VerticalOffset;

                    if (abs(_RollOffset) > 1e-4 || abs(_StereoOffset) > 1e-5 || abs(_VerticalOffset) > 1e-5)
                    {
                        if (uv.y < 0.0 || uv.y > 1.0) return fixed4(0, 0, 0, 1);
                        if (_IsFlatScreen > 0.5 || _ViewAngle < 0.5)
                        {
                            if (uv.x < 0.0 || uv.x > 1.0) return fixed4(0, 0, 0, 1);
                        }
                        else
                        {
                            uv.x = frac(uv.x);
                        }
                    }
                }

                // 4. 分屏映射并计算单眼安全采样边界
                float2 minBound = float2(0.0, 0.0);
                float2 maxBound = float2(1.0, 1.0);
                if (_StereoMode > 0.5 && _StereoMode < 1.5) {
                    float xStart = (eyeIndex == 1) ? 0.5 : 0.0;
                    uv.x = uv.x * 0.5 + xStart;
                    minBound.x = xStart;
                    maxBound.x = xStart + 0.5;
                } else if (_StereoMode > 1.5) {
                    float yStart = (eyeIndex == 0) ? 0.5 : 0.0;
                    uv.y = uv.y * 0.5 + yStart;
                    minBound.y = yStart;
                    maxBound.y = yStart + 0.5;
                }
                // 5. 垂直翻转修正
                if (_FlipY > 0.5) {
                    uv.y = 1.0 - uv.y;
                    float oldMinY = minBound.y;
                    minBound.y = 1.0 - maxBound.y;
                    maxBound.y = 1.0 - oldMinY;
                }
                // 6. 若当前为 EAC 投影，进一步将 CAS 锐化采样边界锁死在当前立方体面内，杜绝接缝白边
                if (_IsFlatScreen < 0.5 && (_ProjectionType > 0.5 && _ProjectionType < 2.5))
                {
                    float2 grid = (_ProjectionType > 1.5) ? float2(2.0, 3.0) : float2(3.0, 2.0);
                    float2 eyeSpan = maxBound - minBound;
                    float2 tileSpan = eyeSpan / grid;
                    float2 normInEye = clamp((uv - minBound) / eyeSpan, 0.0, 0.999999);
                    float2 tileIdx = floor(normInEye * grid);
                    float2 halfTex = 0.5 / max(fullTexSize, float2(1.0, 1.0));
                    float2 tileMin = minBound + tileIdx * tileSpan + halfTex;
                    float2 tileMax = minBound + (tileIdx + 1.0) * tileSpan - halfTex;
                    minBound = tileMin;
                    maxBound = tileMax;
                }
                // 7. CAS 边缘锐化采样 + 色彩/HDR/暗部/护眼/防色带增强
                float3 finalRGB = SampleWithCAS(uv, fullTexSize, _Sharpness, minBound, maxBound);
                finalRGB = ApplyImageEnhancements(finalRGB, i.vertex.xy);
                return fixed4(finalRGB, 1.0);
            }
            ENDCG
        }
    }

    // SubShader 1: Android 奇遇真机零拷贝专用 (支持 Single-Pass Instanced / MultiView + OES + 全套画质与 3D 立体增强)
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

            // 3D 与画质增强参数
            uniform float _SwapEyes;
            uniform float _StereoOffset;
            uniform float _VerticalOffset;
            uniform float _RollOffset;
            uniform float _Sharpness;
            uniform float _HDRFix;
            uniform float _ShadowBoost;
            uniform float _Brightness;
            uniform float _Contrast;
            uniform float _Saturation;
            uniform float _EyeCare;
            uniform float _Deband;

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
                    if (dir.x < 0.0) { faceUV = vec2(dir.z, dir.y) / absDir.x; tileOffset = vec2(0.0, 1.0); }
                    else { faceUV = vec2(-dir.z, dir.y) / absDir.x; tileOffset = vec2(2.0, 1.0); }
                }
                else if (maxAxis == absDir.z)
                {
                    if (dir.z > 0.0) { faceUV = vec2(dir.x, dir.y) / absDir.z; tileOffset = vec2(1.0, 1.0); }
                    else
                    {
                        vec2 normalUV = vec2(-dir.x, dir.y) / absDir.z;
                        faceUV = vec2(normalUV.y, -normalUV.x);
                        tileOffset = vec2(1.0, 0.0);
                    }
                }
                else
                {
                    if (dir.y < 0.0)
                    {
                        vec2 normalUV = vec2(dir.x, dir.z) / absDir.y;
                        faceUV = vec2(-normalUV.y, normalUV.x);
                        tileOffset = vec2(0.0, 0.0);
                    }
                    else
                    {
                        vec2 normalUV = vec2(dir.x, -dir.z) / absDir.y;
                        faceUV = vec2(-normalUV.y, normalUV.x);
                        tileOffset = vec2(2.0, 0.0);
                    }
                }

                faceUV = atan(faceUV) * (4.0 / PI);
                vec2 normUV = faceUV * 0.5 + 0.5;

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
                if (theta > halfFovRad) return vec2(-1.0, -1.0);
                float r = (theta / halfFovRad) * 0.5;
                float lenXY = length(dir.xy);
                vec2 dir2D = (lenXY > 1e-5) ? (dir.xy / lenXY) : vec2(0.0, 0.0);
                return vec2(0.5, 0.5) + dir2D * r;
            }

            vec3 SampleMainTex(vec2 uv)
            {
                #if defined(SHADER_API_GLES30) || defined(SHADER_API_GLES3)
                return textureLod(_MainTex, uv, 0.0).rgb;
                #else
                return texture2D(_MainTex, uv).rgb;
                #endif
            }

            // 轻量级 AMD FidelityFX CAS 对比度自适应锐化（带安全边界锁死，防止跨面渗色）
            vec3 SampleWithCAS(vec2 uv, vec2 texSize, float sharpness, vec2 minBound, vec2 maxBound)
            {
                vec3 c = SampleMainTex(uv);
                if (sharpness <= 0.001) return c;

                vec2 stepUV = 1.0 / max(texSize, vec2(1.0, 1.0));
                vec3 n = SampleMainTex(clamp(uv + vec2(0.0,  stepUV.y), minBound, maxBound));
                vec3 s = SampleMainTex(clamp(uv + vec2(0.0, -stepUV.y), minBound, maxBound));
                vec3 e = SampleMainTex(clamp(uv + vec2( stepUV.x, 0.0), minBound, maxBound));
                vec3 w = SampleMainTex(clamp(uv + vec2(-stepUV.x, 0.0), minBound, maxBound));

                float minG = min(c.g, min(min(n.g, s.g), min(e.g, w.g)));
                float maxG = max(c.g, max(max(n.g, s.g), max(e.g, w.g)));

                float dMinG = minG;
                float dMaxG = 1.0 - maxG;
                float amp = clamp(min(dMinG, dMaxG) / max(maxG, 1e-4), 0.0, 1.0);
                amp = sqrt(amp);

                float peak = mix(-0.125, -0.20, sharpness);
                float weight = amp * peak * sharpness;

                vec3 sharpened = (c + (n + s + e + w) * weight) / (1.0 + 4.0 * weight);
                return clamp(sharpened, 0.0, 1.0);
            }

            // HDR / Log 发灰片源还原（BT.2020 -> BT.709 矩阵 + ACES 曲线）
            vec3 ApplyHDRToSDR(vec3 col, float strength)
            {
                if (strength <= 0.001) return col;

                vec3 lin = pow(max(col, vec3(0.0)), vec3(1.45));

                vec3 bt709;
                bt709.r =  1.6605 * lin.r - 0.5876 * lin.g - 0.0728 * lin.b;
                bt709.g = -0.1246 * lin.r + 1.1329 * lin.g - 0.0083 * lin.b;
                bt709.b = -0.0182 * lin.r - 0.1006 * lin.g + 1.1187 * lin.b;
                bt709 = max(bt709, vec3(0.0)) * 1.35;

                vec3 aces = (bt709 * (2.51 * bt709 + 0.03)) / (bt709 * (2.43 * bt709 + 0.59) + 0.14);
                aces = pow(clamp(aces, 0.0, 1.0), vec3(1.0 / 1.25));

                return mix(col, aces, strength);
            }

            // 完整画质后处理管线
            vec3 ApplyImageEnhancements(vec3 col, vec2 screenPos)
            {
                col = ApplyHDRToSDR(col, _HDRFix);

                if (_ShadowBoost > 0.001)
                {
                    float luma = dot(col, vec3(0.299, 0.587, 0.114));
                    float shadowMask = pow(1.0 - clamp(luma * 2.5, 0.0, 1.0), 2.0);
                    col += col * shadowMask * (_ShadowBoost * 1.6) + (shadowMask * _ShadowBoost * 0.035);
                }

                col *= _Brightness;
                col = (col - 0.5) * _Contrast + 0.5;

                float grey = dot(col, vec3(0.299, 0.587, 0.114));
                col = mix(vec3(grey), col, _Saturation);

                if (_EyeCare > 0.001)
                {
                    vec3 warmTint = vec3(1.04, 0.96, 0.78);
                    col *= mix(vec3(1.0), warmTint, _EyeCare);
                }

                if (_Deband > 0.5)
                {
                    float noise = fract(sin(dot(screenPos, vec2(12.9898, 78.233))) * 43758.5453);
                    float dither = (noise - 0.5) / 255.0;
                    col += dither;
                }
                return clamp(col, 0.0, 1.0);
            }

            void main()
            {
                vec2 uv = v_uv;
                vec2 fullTexSize = (_VideoSize.x > 16.0) ? _VideoSize.xy : _MainTex_TexelSize.zw;
                vec2 eyeTexSize = fullTexSize;
                if (_StereoMode > 0.5 && _StereoMode < 1.5) eyeTexSize.x *= 0.5;
                else if (_StereoMode > 1.5) eyeTexSize.y *= 0.5;

                // 1. 投影坐标计算
                if (_IsFlatScreen < 0.5)
                {
                    vec3 dir = normalize(v_localPos);
                    float zSphere = clamp(_Zoom, 0.5, 3.0);
                    if (abs(zSphere - 1.0) > 1e-4)
                    {
                        mat3 mvRot = mat3(gl_ModelViewMatrix);
                        vec3 viewRay = mvRot * dir;
                        viewRay.xy /= zSphere;
                        dir = normalize(viewRay * mvRot);
                    }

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
                            float halfFovRad = radians(clamp(_FisheyeFOV, 140.0, 230.0)) * 0.5;
                            if (abs(lon) > halfFovRad) {
                                gl_FragColor = vec4(0.0, 0.0, 0.0, 1.0);
                                return;
                            }
                            uv.x = lon / (2.0 * halfFovRad) + 0.5;
                            uv.y = lat / (2.0 * halfFovRad) + 0.5;
                        } else {
                            uv.x = lon / (2.0 * PI) + 0.5;
                            uv.y = lat / PI + 0.5;
                        }
                    }
                }
                else
                {
                    // 2. 仅针对 2D/3D 平面巨幕执行中心 UV 缩放
                    float z = max(_Zoom, 0.1);
                    uv = (uv - 0.5) / z + 0.5;
                    if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) {
                        gl_FragColor = vec4(0.0, 0.0, 0.0, 1.0);
                        return;
                    }
                }

                // 3. 3D 立体控制（支持强制单眼、左右眼互换、双目旋转倾角、垂直高低眼对齐、水平收敛调节）
                #if defined(STEREO_MULTIVIEW_ON) || defined(STEREO_INSTANCING_ON)
                int rawEye = v_eyeIndex;
                #else
                int rawEye = unity_StereoEyeIndex;
                #endif
                int eyeIndex = (_ForceMono > 0.5) ? 0 : rawEye;
                if (_SwapEyes > 0.5 && _ForceMono < 0.5)
                {
                    eyeIndex = 1 - eyeIndex;
                }
                if (_StereoMode > 0.5)
                {
                    float eyeSign = (eyeIndex == 0) ? 1.0 : -1.0;

                    // 3.1 双目相对旋转倾角校准 (_RollOffset，单位：度)
                    if (abs(_RollOffset) > 1e-4)
                    {
                        float rad = radians(eyeSign * 0.5 * _RollOffset);
                        float s = sin(rad);
                        float c = cos(rad);
                        float aspect = max(eyeTexSize.x / max(eyeTexSize.y, 1.0), 0.1);
                        vec2 rel = uv - 0.5;
                        rel.x *= aspect;
                        rel = vec2(rel.x * c - rel.y * s, rel.x * s + rel.y * c);
                        rel.x /= aspect;
                        uv = rel + 0.5;
                    }

                    // 3.2 水平视差收敛与垂直高低眼对齐
                    uv.x += eyeSign * _StereoOffset;
                    uv.y += eyeSign * 0.5 * _VerticalOffset;

                    if (abs(_RollOffset) > 1e-4 || abs(_StereoOffset) > 1e-5 || abs(_VerticalOffset) > 1e-5)
                    {
                        if (uv.y < 0.0 || uv.y > 1.0) {
                            gl_FragColor = vec4(0.0, 0.0, 0.0, 1.0);
                            return;
                        }
                        if (_IsFlatScreen > 0.5 || _ViewAngle < 0.5)
                        {
                            if (uv.x < 0.0 || uv.x > 1.0) {
                                gl_FragColor = vec4(0.0, 0.0, 0.0, 1.0);
                                return;
                            }
                        }
                        else
                        {
                            uv.x = fract(uv.x);
                        }
                    }
                }

                // 4. 分屏映射并计算单眼安全采样边界
                vec2 minBound = vec2(0.0, 0.0);
                vec2 maxBound = vec2(1.0, 1.0);
                if (_StereoMode > 0.5 && _StereoMode < 1.5) {
                    float xStart = (eyeIndex == 1) ? 0.5 : 0.0;
                    uv.x = uv.x * 0.5 + xStart;
                    minBound.x = xStart;
                    maxBound.x = xStart + 0.5;
                } else if (_StereoMode > 1.5) {
                    float yStart = (eyeIndex == 0) ? 0.5 : 0.0;
                    uv.y = uv.y * 0.5 + yStart;
                    minBound.y = yStart;
                    maxBound.y = yStart + 0.5;
                }
                // 5. 垂直翻转修正
                if (_FlipY > 0.5) {
                    uv.y = 1.0 - uv.y;
                    float oldMinY = minBound.y;
                    minBound.y = 1.0 - maxBound.y;
                    maxBound.y = 1.0 - oldMinY;
                }
                // 6. 若当前为 EAC 投影，进一步将 CAS 锐化采样边界锁死在当前立方体面内，杜绝接缝白边
                if (_IsFlatScreen < 0.5 && (_ProjectionType > 0.5 && _ProjectionType < 2.5))
                {
                    vec2 grid = (_ProjectionType > 1.5) ? vec2(2.0, 3.0) : vec2(3.0, 2.0);
                    vec2 eyeSpan = maxBound - minBound;
                    vec2 tileSpan = eyeSpan / grid;
                    vec2 normInEye = clamp((uv - minBound) / eyeSpan, 0.0, 0.999999);
                    vec2 tileIdx = floor(normInEye * grid);
                    vec2 halfTex = 0.5 / max(fullTexSize, vec2(1.0, 1.0));
                    vec2 tileMin = minBound + tileIdx * tileSpan + halfTex;
                    vec2 tileMax = minBound + (tileIdx + 1.0) * tileSpan - halfTex;
                    minBound = tileMin;
                    maxBound = tileMax;
                }
                // 7. CAS 边缘锐化采样 + 色彩/HDR/暗部/护眼/防色带增强
                vec3 finalRGB = SampleWithCAS(uv, fullTexSize, _Sharpness, minBound, maxBound);
                finalRGB = ApplyImageEnhancements(finalRGB, gl_FragCoord.xy);
                gl_FragColor = vec4(clamp(finalRGB, 0.0, 0.996), 1.0);
            }
            #endif
            ENDGLSL
        }
    }
    Fallback "Unlit/Texture"
}

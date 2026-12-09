// Vật liệu skin súng (gacha), dùng chung cho súng trước mặt, súng trên lính và xem trước Gunsmith.
// Vân (rằn ri, hoa văn, chuyển màu) chiếu ba mặt phẳng trong toạ độ của vật (đơn vị mét theo trục vật): vân dính theo súng khi súng xoay
// và không cần UV (mô hình GLB súng thường không có). Chuyển màu chạy dọc nòng (+z). Ánh sáng là PBR của URP (UniversalFragmentPBR).
// Skin neon: thân tối; đường mạch điện trắng trên nền đen (mặt nạ _NeonMask, bản port của drawNeonMask bên web) phát sáng, thêm viền sáng
// theo pháp tuyến (Fresnel) và hơi sáng hơn ở mặt ngửa nên súng có khối thay vì phẳng một màu. Nhịp sáng lấy từ _Time (không cần mã mỗi khung).
// TS: apps/client/src/game/skinMaterials.ts dòng 462–540 (patch: triplanar, gradient, neon)
// Nằm trong Resources để có mặt trong bản build (Shader.Find chỉ thấy shader đã đưa vào build); SkinMaterialSet nạp bằng Resources.Load.
Shader "TenTides/Weapons/SkinSurface"
{
    Properties
    {
        _BaseColor ("Màu nền", Color) = (1, 1, 1, 1)
        _Metallic ("Kim loại", Range(0, 1)) = 0.3
        _Smoothness ("Độ bóng", Range(0, 1)) = 0.45
        _Tone ("Độ sáng theo loại bộ phận", Range(0.5, 1.5)) = 1
        [NoScaleOffset] _PatternTex ("Vân (lặp được)", 2D) = "white" {}
        _PatternScale ("Số lần lặp vân mỗi mét", Float) = 3
        _PatternOn ("Có vân (0/1)", Float) = 0
        _RoughVar ("Độ nhám đổi theo độ sáng vân", Range(0, 1)) = 0
        _GradOn ("Có chuyển màu (0/1)", Float) = 0
        _GradFrom ("Màu chuyển: báng", Color) = (1, 1, 1, 1)
        _GradTo ("Màu chuyển: nòng", Color) = (1, 1, 1, 1)
        _NeonOn ("Neon (0/1)", Float) = 0
        [HDR] _NeonColor ("Màu neon chính", Color) = (0.13, 0.9, 1, 1)
        [HDR] _NeonAccent ("Màu neon phụ", Color) = (1, 1, 1, 1)
        _NeonTwoTone ("Neon hai màu (0/1)", Float) = 0
        _NeonGlow ("Cường độ sáng", Float) = 1.5
        [NoScaleOffset] _NeonMask ("Mặt nạ mạch điện", 2D) = "black" {}
        _NeonScale ("Số lần lặp mặt nạ mỗi mét", Float) = 4
        _RimPower ("Độ gắt viền sáng", Range(0.5, 8)) = 5
        _RimStrength ("Độ sáng viền", Range(0, 3)) = 0.7
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float _Metallic;
            float _Smoothness;
            float _Tone;
            float _PatternScale;
            float _PatternOn;
            float _RoughVar;
            float _GradOn;
            float4 _GradFrom;
            float4 _GradTo;
            float _NeonOn;
            float4 _NeonColor;
            float4 _NeonAccent;
            float _NeonTwoTone;
            float _NeonGlow;
            float _NeonScale;
            float _RimPower;
            float _RimStrength;
        CBUFFER_END

        TEXTURE2D(_PatternTex);
        SAMPLER(sampler_PatternTex);
        TEXTURE2D(_NeonMask);
        SAMPLER(sampler_NeonMask);
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fog
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 posG : TEXCOORD2;   // vị trí trong hệ vật, đơn vị mét theo trục vật
                float3 normalOS : TEXCOORD3;
                half fogFactor : TEXCOORD4;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs vp = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs vn = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = vp.positionCS;
                OUT.positionWS = vp.positionWS;
                OUT.normalWS = vn.normalWS;
                float3 scl = float3(length(unity_ObjectToWorld._m00_m10_m20), length(unity_ObjectToWorld._m01_m11_m21), length(unity_ObjectToWorld._m02_m12_m22));
                OUT.posG = IN.positionOS.xyz * scl;
                OUT.normalOS = IN.normalOS;
                OUT.fogFactor = ComputeFogFactor(vp.positionCS.z);
                return OUT;
            }

            // Lấy mẫu vân theo ba mặt phẳng, trộn theo pháp tuyến (mỗi mặt lệch một đoạn để ba mặt không trùng vân).
            float4 Triplanar(TEXTURE2D_PARAM(tex, samp), float3 p, float3 n, float scale)
            {
                float3 w = pow(abs(normalize(n)), 4.0);
                w /= (w.x + w.y + w.z + 1e-5);
                p *= scale;
                return SAMPLE_TEXTURE2D(tex, samp, p.zy) * w.x
                     + SAMPLE_TEXTURE2D(tex, samp, p.xz + 0.37) * w.y
                     + SAMPLE_TEXTURE2D(tex, samp, p.xy + 0.71) * w.z;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                float3 albedo = _BaseColor.rgb * _Tone;
                float smoothness = _Smoothness;

                if (_PatternOn > 0.5)
                {
                    float4 t = Triplanar(TEXTURE2D_ARGS(_PatternTex, sampler_PatternTex), IN.posG, IN.normalOS, _PatternScale);
                    albedo *= t.rgb;
                    // Độ nhám đổi theo độ sáng vân (thép damascus, carbon, chạm bạc lấp lánh theo lớp).
                    float lum = dot(t.rgb, float3(0.333, 0.333, 0.333));
                    float rough = 1.0 - smoothness;
                    rough = saturate(rough * ((0.5 - lum) * _RoughVar * 2.0 + 1.0));
                    smoothness = 1.0 - max(rough, 0.03);
                }

                if (_GradOn > 0.5)
                {
                    // Báng chừng -0,45 m, đầu nòng chừng +0,75 m; pha chút theo chiều cao cho đỡ phẳng.
                    float g = smoothstep(-0.45, 0.75, IN.posG.z + IN.posG.y * 0.35);
                    albedo *= lerp(_GradFrom.rgb, _GradTo.rgb, g);
                }

                float3 N = NormalizeNormalPerPixel(IN.normalWS);
                float3 V = GetWorldSpaceNormalizeViewDir(IN.positionWS);

                float3 emission = 0;
                if (_NeonOn > 0.5)
                {
                    float pulse = 1.0 + 0.25 * sin(_Time.y * 3.1);
                    float4 m = Triplanar(TEXTURE2D_ARGS(_NeonMask, sampler_NeonMask), IN.posG, IN.normalOS, _NeonScale);
                    float3 tint = _NeonColor.rgb;
                    float level = m.r * 2.0 + 0.004;
                    if (_NeonTwoTone > 0.5)
                    {
                        // Hai màu: kênh đỏ của mặt nạ là màu chính, kênh xanh lá là màu phụ.
                        tint = lerp(_NeonColor.rgb, _NeonAccent.rgb, step(m.r + 0.001, m.g));
                        level = max(m.r, m.g) * 2.0 + 0.004;
                    }

                    // Viền sáng theo pháp tuyến: mép súng sáng hơn mặt đối diện camera; mặt ngửa hơi sáng hơn mặt úp.
                    float fres = pow(1.0 - saturate(dot(N, V)), _RimPower);
                    float up = saturate(N.y * 0.5 + 0.5);
                    emission = (tint * level + _NeonColor.rgb * _RimStrength * fres * (0.55 + 0.9 * up)) * _NeonGlow * pulse;
                }

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.positionCS = IN.positionCS;
                inputData.normalWS = N;
                inputData.viewDirectionWS = V;
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                #else
                    inputData.shadowCoord = float4(0, 0, 0, 0);
                #endif
                inputData.fogCoord = InitializeInputDataFog(float4(IN.positionWS, 1.0), IN.fogFactor);
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    inputData.vertexLighting = VertexLighting(IN.positionWS, N);
                #else
                    inputData.vertexLighting = half3(0, 0, 0);
                #endif
                inputData.bakedGI = SampleSH(N);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = _Metallic;
                surfaceData.smoothness = smoothness;
                surfaceData.occlusion = 1.0;
                surfaceData.emission = emission;
                surfaceData.alpha = 1.0;
                surfaceData.normalTS = half3(0, 0, 1);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = 1.0;
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            ShadowVaryings ShadowVert(ShadowAttributes IN)
            {
                ShadowVaryings OUT;
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                OUT.positionCS = positionCS;
                return OUT;
            }

            half4 ShadowFrag(ShadowVaryings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            DepthVaryings DepthVert(DepthAttributes IN)
            {
                DepthVaryings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half DepthFrag(DepthVaryings IN) : SV_Target
            {
                return IN.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex NormalsVert
            #pragma fragment NormalsFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

            struct NormalsAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct NormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            NormalsVaryings NormalsVert(NormalsAttributes IN)
            {
                NormalsVaryings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 NormalsFrag(NormalsVaryings IN) : SV_Target
            {
                float3 n = normalize(IN.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(n);
                    float2 remapped = saturate(oct * 0.5 + 0.5);
                    return half4(PackFloat2To888(remapped), 0.0);
                #else
                    return half4(n, 0.0);
                #endif
            }
            ENDHLSL
        }
    }

    Fallback Off
}

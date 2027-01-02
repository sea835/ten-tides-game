// URP Lit + vết đạn trên người lính (W30). Chỉ lính đang bị thương dùng shader này (Character/SoldierWounds.cs đổi vật liệu).
// Vết nằm trong mảng toàn cục _TTWounds, mỗi renderer trỏ vào đoạn của mình bằng SetShaderUserValue (giữ SRP Batcher).
// Không khai thuộc tính Color mới: màu vết là hằng tuyến tính. Không UsePass.
Shader "TenTides/Soldier/Wound"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0,1)) = 0.5
        _Smoothness("Smoothness", Range(0,1)) = 0.5
        _SmoothnessTextureChannel("Smoothness texture channel", Float) = 0
        _Metallic("Metallic", Range(0,1)) = 0
        _MetallicGlossMap("Metallic", 2D) = "white" {}
        _SpecColor("Specular", Color) = (0.2, 0.2, 0.2)
        _BumpScale("Scale", Float) = 1
        _BumpMap("Normal Map", 2D) = "bump" {}
        _OcclusionStrength("Strength", Range(0,1)) = 1
        _OcclusionMap("Occlusion", 2D) = "white" {}
        [HDR] _EmissionColor("Color", Color) = (0,0,0)
        _EmissionMap("Emission", 2D) = "white" {}
        _Surface("__surface", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex LitPassVertex
            #pragma fragment WoundFragment

            #define _NORMALMAP 1
            #pragma multi_compile_local_fragment _ _METALLICSPECGLOSSMAP

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            // 128 lính × 8 vết × 3 (= WoundMarks.VectorCount).
            // [0] xyz điểm trên đường đạn, w tuổi (giây) · [1] xyz hướng đạn, w loại (0 máu, 1 giáp chặn, 2 máu giảm, 3 mỏm cụt) ·
            // [2] xyz trục ngang gắn theo xương (nhiễu không trôi khi cử động), w bán kính loang (m).
            // Loại 3: [0] chỗ cụt, [1] trục chi hướng ra đầu mỏm.
            float4 _TTWounds[3072];

            float TTHash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float TTNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(TTHash(i), TTHash(i + float2(1, 0)), f.x), lerp(TTHash(i + float2(0, 1)), TTHash(i + 1.0), f.x), f.y);
            }

            // Vải thấm máu: nhân với màu vải (giữ thớ, giữ hoạ tiết) ra đỏ nâu sẫm, mờ; chỉ lõi còn ướt hơi bóng.
            void Soak(float mask, float core, float wet, float grain, inout SurfaceData s)
            {
                if (mask <= 0.001) return;
                float3 dry = s.albedo * float3(0.24, 0.11, 0.09) + float3(0.010, 0.004, 0.002);
                float3 fresh = s.albedo * float3(0.30, 0.07, 0.06) + float3(0.018, 0.002, 0.0015);
                float3 soaked = lerp(dry, fresh, wet) * (0.8 + 0.4 * grain) * (1.0 - 0.3 * core);
                // Băng tay phe (màu rất thuần và sáng) chỉ sẫm đi, không đổi sắc: vẫn nhận ra phe.
                float hi = max(s.albedo.r, max(s.albedo.g, s.albedo.b));
                float lo = min(s.albedo.r, min(s.albedo.g, s.albedo.b));
                float team = smoothstep(0.85, 0.95, (hi - lo) / max(hi, 1e-4)) * step(0.25, hi);
                soaked = lerp(soaked, s.albedo * (0.3 - 0.1 * core), team);
                s.albedo = lerp(s.albedo, soaked, mask * 0.94);
                s.smoothness = lerp(s.smoothness, lerp(0.1, 0.4, core * wet), mask);
                s.metallic *= 1.0 - mask;
            }

            void ApplyWounds(float3 posWS, float3 geomNormal, inout SurfaceData s)
            {
                uint code = unity_RendererUserValue;
                uint count = min(code & 15u, 8u);
                if (count == 0u) return;
                uint start = min(code >> 4, 1016u);
                float3 n = normalize(geomNormal);
                // Mắt kính (nhẵn bóng) không thấm: chỉ có dòng chảy mỏng.
                float glass = smoothstep(0.6, 0.75, s.smoothness);
                for (uint k = 0u; k < count; k++)
                {
                    uint at = (start + k) * 3u;
                    float4 a = _TTWounds[at];
                    float3 delta = posWS - a.xyz;
                    if (dot(delta, delta) > 0.16) continue;
                    float4 b = _TTWounds[at + 1u];
                    float4 c = _TTWounds[at + 2u];
                    float3 d = b.xyz;
                    float3 side = c.xyz;
                    float depth = dot(delta, d);
                    float2 q = float2(dot(delta, side), dot(delta, cross(d, side)));
                    float r = length(q);
                    float age = a.w;
                    float seed = frac(c.w * 791.9 + k * 0.37);
                    float noise = TTNoise(q * 70.0 + seed * 31.0);
                    float grain = TTNoise(q * float2(650.0, 170.0) + seed * 7.0); // thớ vải

                    if (b.w > 2.5) // quanh đầu mỏm: thấm ngược lên 8–12 cm, mép không đều
                    {
                        float up = -depth;
                        float reach = 0.085 + 0.045 * TTNoise(q * 45.0 + seed * 13.0) + 0.012 * grain;
                        float ring = (1.0 - smoothstep(reach - 0.02, reach, up)) * step(-0.09, up) * (1.0 - smoothstep(c.w, c.w + 0.025, r));
                        Soak(ring, 1.0 - smoothstep(0.0, 0.05, up), 1.0 - smoothstep(40.0, 90.0, age), grain, s);
                        continue;
                    }

                    float facing = dot(n, d);
                    if (facing > 0.2) continue; // mặt quay lưng lại đường đạn: không in xuyên sang bên kia
                    float front = 1.0 - smoothstep(-0.15, 0.2, facing);
                    float window = 1.0 - smoothstep(0.1, 0.16, abs(depth));

                    if (b.w > 0.5 && b.w < 1.5) // giáp chặn: lỗ rách, sợi vải bung sáng màu, bụi; không máu
                    {
                        float dust = (1.0 - smoothstep(0.04, 0.085, r * (0.7 + 0.6 * noise))) * window;
                        s.albedo = lerp(s.albedo, float3(0.24, 0.20, 0.14), dust * 0.45);
                        float fray = (1.0 - smoothstep(0.03, 0.055, r * (0.6 + 0.8 * TTNoise(q * 150.0)))) * window;
                        float fibre = step(0.5, TTNoise(q * float2(420.0, 130.0)));
                        s.albedo = lerp(s.albedo, float3(0.55, 0.48, 0.34), fray * fibre * 0.9);
                        float tear = (1.0 - smoothstep(0.016, 0.022, r * (0.75 + 0.5 * TTNoise(q * 200.0)))) * window;
                        s.albedo = lerp(s.albedo, float3(0.004, 0.003, 0.003), tear);
                        s.smoothness = lerp(s.smoothness, 0.05, max(fray, dust));
                        s.metallic *= 1.0 - max(fray, tear);
                        continue;
                    }

                    if (b.w < 0.5)
                    {
                        // Loang 20–40 s, mép ăn theo thớ.
                        float radius = lerp(0.012, c.w, sqrt(saturate(age / 32.0)));
                        float edge = r * (0.6 + 0.5 * noise + 0.35 * TTNoise(q * 190.0) + 0.2 * grain);
                        float mask = (1.0 - smoothstep(radius * 0.7, radius, edge)) * window * front * (1.0 - glass);
                        float wet = 1.0 - smoothstep(25.0, 60.0, age);
                        Soak(mask, 1.0 - smoothstep(0.25 * radius, 0.55 * radius, edge), wet, grain, s);

                        // Chảy xuống theo trọng lực; vết nhỏ (đầu) có hai dòng mảnh.
                        float2 dh = normalize(d.xz + float2(1e-4, 0.0));
                        float lateral = dot(delta.xz, float2(-dh.y, dh.x));
                        float fall = -delta.y;
                        bool tiny = c.w < 0.02;
                        float len = (tiny ? 0.08 : min(c.w * 3.2, 0.3)) * saturate(age / 24.0);
                        float width = clamp(c.w * 0.13, 0.0028, 0.008);
                        if (fall > 0.0 && abs(dot(delta.xz, dh)) < 0.14)
                        {
                            float streak = 0.0;
                            for (int j = 0; j < (tiny ? 2 : 1); j++)
                            {
                                float l = len * (j == 0 ? 1.0 : 0.6);
                                if (fall >= l) continue;
                                float wobble = (TTNoise(float2(fall * 28.0, seed * 17.0 + j * 5.0)) - 0.5) * 0.018 + (tiny ? (j == 0 ? -0.007 : 0.011) : 0.0);
                                float w = width * (1.0 - 0.55 * fall / l);
                                streak = max(streak, 1.0 - smoothstep(w * 0.6, w, abs(lateral - wobble)));
                            }
                            Soak(streak * front, 0.6, wet, grain, s);
                        }
                    }

                    float hole = (1.0 - smoothstep(0.007, 0.01, r * (0.85 + 0.3 * noise))) * window * front;
                    s.albedo = lerp(s.albedo, float3(0.012, 0.001, 0.001), hole);
                    s.smoothness = lerp(s.smoothness, 0.3, hole);
                }
            }

            void WoundFragment(Varyings input, out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                SurfaceData surfaceData;
                InitializeStandardLitSurfaceData(input.uv, surfaceData);
                ApplyWounds(input.positionWS, input.normalWS, surfaceData);

                InputData inputData;
                InitializeInputData(input, surfaceData.normalTS, inputData);
                SETUP_DEBUG_TEXTURE_DATA(inputData, UNDO_TRANSFORM_TEX(input.uv, _BaseMap));

            #if defined(_DBUFFER)
                ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData);
            #endif

                InitializeBakedGIData(input, inputData);
                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = 1.0;
                outColor = color;

            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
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

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #define _NORMALMAP 1
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
}

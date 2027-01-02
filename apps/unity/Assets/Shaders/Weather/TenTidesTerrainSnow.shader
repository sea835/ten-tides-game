// Địa hình có lớp tuyết đọng toàn cục (_SnowCover): kế thừa toàn bộ ForwardLit của URP Terrain/Lit, chỉ phủ trắng
// mặt ngửa dần theo thời gian tuyết mà không sửa dữ liệu bản đồ. Khi mưa (_TT_Wetness, B-VIS-4): mọi TerrainLayer
// chỉ tối màu, không bóng lên và không đọng vũng (chủ dự án 18/12). Biến mới đều là biến toàn cục, CBUFFER của URP
// Terrain/Lit giữ nguyên.
Shader "TenTides/Terrain/SnowLit"
{
    Properties
    {
        [HideInInspector] [ToggleUI] _EnableHeightBlend("EnableHeightBlend", Float) = 0.0
        _HeightTransition("Height Transition", Range(0, 1.0)) = 0.0
        [HideInInspector] [PerRendererData] _NumLayersCount ("Total Layer Count", Float) = 1.0

        [HideInInspector] _Control("Control (RGBA)", 2D) = "red" {}
        [HideInInspector] _Splat3("Layer 3 (A)", 2D) = "grey" {}
        [HideInInspector] _Splat2("Layer 2 (B)", 2D) = "grey" {}
        [HideInInspector] _Splat1("Layer 1 (G)", 2D) = "grey" {}
        [HideInInspector] _Splat0("Layer 0 (R)", 2D) = "grey" {}
        [HideInInspector] _Normal3("Normal 3 (A)", 2D) = "bump" {}
        [HideInInspector] _Normal2("Normal 2 (B)", 2D) = "bump" {}
        [HideInInspector] _Normal1("Normal 1 (G)", 2D) = "bump" {}
        [HideInInspector] _Normal0("Normal 0 (R)", 2D) = "bump" {}
        [HideInInspector] _Mask3("Mask 3 (A)", 2D) = "grey" {}
        [HideInInspector] _Mask2("Mask 2 (B)", 2D) = "grey" {}
        [HideInInspector] _Mask1("Mask 1 (G)", 2D) = "grey" {}
        [HideInInspector] _Mask0("Mask 0 (R)", 2D) = "grey" {}
        [HideInInspector][Gamma] _Metallic0("Metallic 0", Range(0.0, 1.0)) = 0.0
        [HideInInspector][Gamma] _Metallic1("Metallic 1", Range(0.0, 1.0)) = 0.0
        [HideInInspector][Gamma] _Metallic2("Metallic 2", Range(0.0, 1.0)) = 0.0
        [HideInInspector][Gamma] _Metallic3("Metallic 3", Range(0.0, 1.0)) = 0.0
        [HideInInspector] _Smoothness0("Smoothness 0", Range(0.0, 1.0)) = 0.5
        [HideInInspector] _Smoothness1("Smoothness 1", Range(0.0, 1.0)) = 0.5
        [HideInInspector] _Smoothness2("Smoothness 2", Range(0.0, 1.0)) = 0.5
        [HideInInspector] _Smoothness3("Smoothness 3", Range(0.0, 1.0)) = 0.5

        [HideInInspector] _MainTex("BaseMap (RGB)", 2D) = "grey" {}
        [HideInInspector] _BaseColor("Main Color", Color) = (1,1,1,1)
        [HideInInspector] _TerrainHolesTexture("Holes Map (RGB)", 2D) = "white" {}

        [ToggleUI] _EnableInstancedPerPixelNormal("Enable Instanced per-pixel normal", Float) = 1.0
    }

    HLSLINCLUDE
    #pragma multi_compile_fragment __ _ALPHATEST_ON
    ENDHLSL

    SubShader
    {
        Tags { "Queue" = "Geometry-100" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "False" "TerrainCompatible" = "True"}

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0

            #pragma vertex SplatmapVert
            #pragma fragment SplatmapFragment

            #define _METALLICSPECGLOSSMAP 1
            #define _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A 1

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_fragment _ LIGHTMAP_BICUBIC_SAMPLING
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nomatrices nolightprobe nolightmap

            #pragma shader_feature_local_fragment _TERRAIN_BLEND_HEIGHT
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local _TERRAIN_INSTANCED_PERPIXEL_NORMAL

            #if USE_DYNAMIC_BRANCH_FOG_KEYWORD && SHADER_API_VULKAN && SHADER_API_MOBILE
            #define SKIP_SHADOWS_LIGHT_INDEX_CHECK 1
            #endif

            #include "Packages/com.unity.render-pipelines.universal/Shaders/Terrain/TerrainLitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float _SnowCover;
            half4 _TT_FarForest;
            #include "TenTidesWet.hlsl"

            inline half4 TenTidesTerrainSnowPBR(
                InputData inputData,
                half3 albedo,
                half metallic,
                half3 specular,
                half smoothness,
                half occlusion,
                half3 emission,
                half alpha)
            {
                // Phân biệt cát / bùn theo sắc độ & độ phẳng để tăng vi tiết (gợn gió, hạt cát; vệt bánh/vân bùn nhão), vẫn giữ đất mờ.
                half snowKeep = 1.0h - saturate((half)_SnowCover * 2.0h);
                if (snowKeep > 0.01h)
                {
                    float2 wxz = inputData.positionWS.xz;
                    half flat = saturate((inputData.normalWS.y - 0.68h) / 0.26h);
                    half luma = dot(albedo, half3(0.2126h, 0.7152h, 0.0722h));
                    half warm = saturate((albedo.r - albedo.b) * 5.0h);
                    half notGreen = 1.0h - saturate((albedo.g - albedo.r * 0.96h) * 8.0h);
                    half sandMask = flat * warm * smoothstep(0.16h, 0.30h, luma) * notGreen * snowKeep;
                    half mudMask = flat * warm * (1.0h - smoothstep(0.06h, 0.20h, luma)) * notGreen * snowKeep;

                    if (sandMask > 0.01h)
                    {
                        float macroPatch = TT_WetNoise(wxz * 0.08 + float2(4.2, -7.1));
                        float rippleFade = smoothstep(0.25, 0.75, TT_WetNoise(wxz * 0.16 + float2(-2.3, 5.7)));
                        float warp = TT_WetNoise(wxz * 0.42) * 3.8;
                        float phase = (wxz.x * 0.82 + wxz.y * 0.57) * 9.5 + warp;
                        half ripple = (half)sin(phase) * (half)rippleFade;
                        half grain = (half)(TT_WetHash21(floor(wxz * 24.0)) - 0.5) * 0.10h;
                        half3 sandTint = lerp(half3(0.95h, 0.93h, 0.90h), half3(1.06h, 1.02h, 0.96h), (half)macroPatch);
                        albedo *= lerp(half3(1.0h, 1.0h, 1.0h), sandTint * (1.0h + ripple * 0.065h + grain), sandMask);
                        // Gợn gió làm hơi nghiêng pháp tuyến để bắt sáng mờ nhẹ của cát.
                        half slopeKick = (half)cos(phase) * (half)rippleFade * 0.12h * sandMask;
                        inputData.normalWS = normalize(inputData.normalWS + half3(slopeKick * 0.82h, 0.0h, slopeKick * 0.57h));
                    }

                    if (mudMask > 0.01h)
                    {
                        float clod = TT_WetNoise(wxz * 1.9);
                        float mush = TT_WetNoise(wxz * 0.48 + float2(11.4, -3.6));
                        float trackNoise = TT_WetNoise(wxz * 0.18 + float2(-6.1, 2.4)) * 3.2;
                        float rutWave = abs(sin((wxz.x * 0.64 - wxz.y * 0.77 + trackNoise) * 1.55));
                        half rut = (1.0h - smoothstep(0.03h, 0.28h, (half)rutWave)) * mudMask;
                        half wetPocket = (1.0h - smoothstep(0.25h, 0.58h, (half)mush)) * mudMask;
                        half dark = 1.0h - (rut * 0.26h + wetPocket * 0.18h + (1.0h - (half)clod) * 0.10h * mudMask);
                        albedo *= saturate(dark);
                        albedo = lerp(albedo, albedo * half3(0.92h, 0.84h, 0.74h), saturate(wetPocket + rut));
                        occlusion *= 1.0h - saturate(rut * 0.25h + wetPocket * 0.12h);
                        inputData.normalWS = normalize(inputData.normalWS + half3(((half)clod - 0.5h) * 0.14h * mudMask, 0.0h, ((half)mush - 0.5h) * 0.14h * mudMask));
                    }

                    smoothness = min(smoothness, 0.12h);
                }

                // Nhìn xa (từ máy bay) ô lặp của vân lộ rõ: đổi sắc độ tần số thấp. Dưới 90 m giữ nguyên.
                float viewDist = distance(inputData.positionWS, _WorldSpaceCameraPos);
                half farTone = smoothstep(90.0h, 260.0h, (half)viewDist);
                if (farTone > 0.01h)
                {
                    float2 wxz = inputData.positionWS.xz;
                    float m = TT_WetNoise(wxz * 0.023 + float2(3.7, 9.2)) * 0.6 + TT_WetNoise(wxz * 0.0083 + float2(-5.1, 1.3)) * 0.4;
                    albedo *= 1.0h + ((half)m - 0.5h) * 0.55h * farTone;
                }
                // Vành núi ngoài bản đồ: phủ rừng loang lổ, dày dần khi xa mép (a = 0 với bùn/tuyết).
                if (_TT_FarForest.a > 0.001h && _TT_TerrainRect.z > 0.0)
                {
                    float2 wxz = inputData.positionWS.xz;
                    float2 halfSize = 0.5 / _TT_TerrainRect.zw;
                    float2 outside = max(abs(wxz - _TT_TerrainRect.xy - halfSize) - halfSize, 0.0);
                    half k = smoothstep(0.0h, 130.0h, (half)length(outside)) * _TT_FarForest.a;
                    float stand = TT_WetNoise(wxz * 0.011 + float2(1.9, -4.4)) * 0.6 + TT_WetNoise(wxz * 0.041) * 0.4;
                    float grain = TT_WetNoise(wxz * 0.17);
                    half3 forest = _TT_FarForest.rgb * (half)(0.35 + 1.3 * stand) * (half)(0.8 + 0.4 * grain);
                    albedo = lerp(albedo, forest, k * (half)smoothstep(0.18, 0.42, stand + 0.15));
                }

                half snow = 0.0h;
                if (_SnowCover > 0.001)
                {
                    float2 wxz = inputData.positionWS.xz;
                    half slope = smoothstep(0.42h, 0.78h, inputData.normalWS.y);
                    float broad = TT_WetNoise(wxz * 0.07);
                    float2 driftUV = wxz * 0.31 + float2(7.3, -2.9);
                    float drift = TT_WetNoise(driftUV);
                    float fine = TT_WetNoise(wxz * 1.7);
                    // Dày ở chỗ trũng nhiễu và mặt phẳng, mỏng trên sườn.
                    half thick = smoothstep(0.35h, 0.65h, (half)(broad * 0.5 + drift * 0.4 + fine * 0.1) + (inputData.normalWS.y - 0.92h) * 1.5h);
                    // Vài mảng đất lộ nơi cả ba tầng nhiễu cùng thấp.
                    half bare = 1.0h - smoothstep(0.24h, 0.36h, (half)(broad * 0.35 + drift * 0.45 + fine * 0.2));
                    snow = saturate(_SnowCover * slope * (0.82h + 0.18h * thick + ((half)fine - 0.5h) * 0.2h)) * (1.0h - 0.85h * bare);
                    albedo = lerp(albedo, lerp(half3(0.30h, 0.39h, 0.55h), half3(0.60h, 0.66h, 0.76h), thick), snow);
                    // Gợn tuyết: nghiêng pháp tuyến theo độ dốc của nhiễu để ánh sáng chia mặt sáng/tối.
                    half2 ripple = half2((half)(TT_WetNoise(driftUV + float2(0.25, 0.0)) - drift), (half)(TT_WetNoise(driftUV + float2(0.0, 0.25)) - drift));
                    inputData.normalWS = normalize(inputData.normalWS - half3(ripple.x, 0.0h, ripple.y) * 1.2h * snow);
                    smoothness = lerp(smoothness, 0.18h, snow);
                    metallic = lerp(metallic, 0.0h, snow);
                }
                if (_TT_Wetness > 0.001)
                {
                    half wet = (half)saturate(_TT_Wetness) * (1.0h - (half)saturate(_SnowCover));
                    // Đất ướt: hút nước nên tối đi 24–32 % (nhám tối nhiều hơn). Chủ dự án muốn đất không bóng khi mưa: không tăng độ bóng.
                    half porosity = 1.0h - smoothness;
                    albedo *= 1.0h - wet * (half)(TT_WET_DARKEN_BASE + TT_WET_DARKEN_POROUS * porosity);
                    // Đất ướt hút ánh sáng gián tiếp: bớt phản chiếu trời lấp lại phần đã tối đi (đo ngoài ảnh).
                    occlusion *= 1.0h - wet * (half)TT_WET_OCCLUSION;
                }
                // Không vẽ vũng nước trên địa hình (chủ dự án 18/12: mặt đất không bóng khi mưa).
                half4 color = UniversalFragmentPBR(inputData, albedo, metallic, specular, smoothness, occlusion, emission, alpha);
                if (snow > 0.001h)
                {
                    const half3 lumW = half3(0.2126h, 0.7152h, 0.0722h);
                    // Bóng trên tuyết ngả xanh lạnh: suy từ độ sáng ra so với nắng, khỏi lấy thêm mẫu shadow map.
                    half sun = dot(_MainLightColor.rgb, lumW);
                    half ratio = dot(color.rgb, lumW) / max(dot(albedo, lumW) * sun * 0.8h, 0.001h);
                    half lit = smoothstep(0.35h, 0.9h, ratio);
                    // Khử ám vàng (nắng ấm + đất hắt lên): kéo về trắng hơi xanh, trong bóng xanh hẳn.
                    half3 cool = dot(color.rgb, lumW) * lerp(half3(0.80h, 0.98h, 1.35h), half3(0.95h, 1.0h, 1.07h), lit);
                    color.rgb = lerp(color.rgb, cool, snow * 0.85h);

                    // Lấp lánh thưa, chỉ ở gần; đổi theo hướng nhìn nên nhấp nháy khi di chuyển.
                    float dist = distance(inputData.positionWS, _WorldSpaceCameraPos);
                    float h = TT_WetHash21(floor(inputData.positionWS.xz * 35.0));
                    half glint = (half)(step(0.975, h) * step(0.93, frac(h * 53.0 + dot(inputData.viewDirectionWS, float3(7.0, 3.0, 5.0)))));
                    color.rgb += _MainLightColor.rgb * glint * lit * snow * (half)saturate(1.0 - dist / 14.0) * 0.3h;

                    // Trần độ sáng: tuyết nắng ra màn hình ≤ sRGB 240 (không cháy trắng).
                    color.rgb = lerp(color.rgb, min(color.rgb, half3(1.22h, 1.25h, 1.3h)), snow);
                }
                return color;
            }

            #define UniversalFragmentPBR TenTidesTerrainSnowPBR
            // Chống lặp vân ở xa: ô vân còn nhỏ trên màn hình thì lấy mip mờ hơn hẳn (gần màu trung bình). Đo bằng trục
            // đạo hàm ngắn nên không phụ thuộc góc nhìn xiên, đất ở tầm mắt lính giữ nguyên.
            float4 TT_FarSample(TEXTURE2D_PARAM(tex, smp), float2 uv)
            {
                float2 dx = ddx(uv), dy = ddy(uv);
                float k = 1.0 + smoothstep(0.012, 0.035, min(length(dx), length(dy))) * 12.0;
                return SAMPLE_TEXTURE2D_GRAD(tex, smp, uv, dx * k, dy * k);
            }
            #pragma push_macro("SAMPLE_TEXTURE2D")
            #undef SAMPLE_TEXTURE2D
            #define SAMPLE_TEXTURE2D(tex, smp, uv) TT_FarSample(TEXTURE2D_ARGS(tex, smp), uv)
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Terrain/TerrainLitPasses.hlsl"
            #pragma pop_macro("SAMPLE_TEXTURE2D")
            #undef UniversalFragmentPBR
            ENDHLSL
        }

        // Chỉ UsePass pass còn trong bản build: trỏ vào pass đã bị cắt (GBuffer, Meta, pass của Editor) làm cả SubShader
        // bị loại, bản build rơi xuống FallBack và mất tuyết + đất sẫm khi mưa.
        UsePass "Universal Render Pipeline/Terrain/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Terrain/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Terrain/Lit/DepthNormals"
    }

    Dependency "AddPassShader" = "Hidden/Universal Render Pipeline/Terrain/Lit (Add Pass)"
    Dependency "BaseMapShader" = "Hidden/Universal Render Pipeline/Terrain/Lit (Base Pass)"
    Dependency "BaseMapGenShader" = "Hidden/Universal Render Pipeline/Terrain/Lit (Basemap Gen)"

    Fallback "Universal Render Pipeline/Terrain/Lit"
}

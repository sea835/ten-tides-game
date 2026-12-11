// Địa hình có lớp tuyết đọng toàn cục (_SnowCover): kế thừa toàn bộ ForwardLit của URP Terrain/Lit, chỉ phủ trắng
// mặt ngửa dần theo thời gian tuyết mà không sửa dữ liệu bản đồ. Khi mưa (_TT_Wetness, B-VIS-4): mọi TerrainLayer
// tối màu và bóng lên, chỗ phẳng đọng vũng nước có gợn mưa (TenTidesWet.hlsl: _TT_Puddle, _TT_RippleRain; kênh cỏ không
// đọng vũng theo _TT_TerrainPuddle). Biến mới đều là biến toàn cục, CBUFFER của URP Terrain/Lit giữ nguyên.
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
                if (_SnowCover > 0.001)
                {
                    half slope = smoothstep(0.42h, 0.78h, inputData.normalWS.y);
                    half grain = frac(sin(dot(floor(inputData.positionWS.xz * 2.5), float2(12.9898, 78.233))) * 43758.5453) * 0.05h;
                    half snow = saturate(_SnowCover * (0.78h + 0.22h * slope) * slope + grain * _SnowCover * slope);
                    albedo = lerp(albedo, half3(0.86h, 0.90h, 0.95h), snow);
                    smoothness = lerp(smoothness, 0.22h, snow);
                    metallic = lerp(metallic, 0.0h, snow);
                }
                if (_TT_Wetness > 0.001)
                {
                    half wet = (half)saturate(_TT_Wetness) * (1.0h - (half)saturate(_SnowCover));
                    // Đất ướt: hút nước nên tối đi 24–32 % (nhám tối nhiều hơn), lớp nước mỏng chỉ bóng vừa (≤ 0,50, như
                    // WetnessMath) để không thành gương phản chiếu trời.
                    half porosity = 1.0h - smoothness;
                    albedo *= 1.0h - wet * (half)(TT_WET_DARKEN_BASE + TT_WET_DARKEN_POROUS * porosity);
                    smoothness = lerp(smoothness, max(smoothness, (half)TT_WET_SMOOTHNESS), wet * 0.85h);
                    // Đất ướt hút ánh sáng gián tiếp: bớt phản chiếu trời lấp lại phần đã tối đi (đo ngoài ảnh).
                    occlusion *= 1.0h - wet * (half)TT_WET_OCCLUSION;
                }
                // Vũng nước (B-VIS-4): chỉ ở chỗ phẳng, theo kênh splat (cỏ không đọng vũng, đường/bùn đọng nhiều).
                // Khô dần theo _TT_Puddle (tuyến tính 120 s) độc lập với độ ướt; tuyết phủ thì không có vũng.
                if (_TT_Puddle > 0.001)
                {
                    float accept = 1.0;
                    if (_TT_TerrainRect.z > 0.0)
                    {
                        // Cùng phép đổi uv → tâm texel như TerrainLitPasses (splatUV).
                        float2 tuv = saturate((inputData.positionWS.xz - _TT_TerrainRect.xy) * _TT_TerrainRect.zw);
                        float2 cuv = (tuv * (_Control_TexelSize.zw - 1.0) + 0.5) * _Control_TexelSize.xy;
                        accept = TT_TerrainPuddleAccept(SAMPLE_TEXTURE2D(_Control, sampler_Control, cuv));
                    }
                    accept *= 1.0 - saturate(_SnowCover);
                    TT_ApplyPuddle(inputData.positionWS, inputData.normalWS, albedo, smoothness, metallic, occlusion, accept);
                }
                return UniversalFragmentPBR(inputData, albedo, metallic, specular, smoothness, occlusion, emission, alpha);
            }

            #define UniversalFragmentPBR TenTidesTerrainSnowPBR
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Terrain/TerrainLitPasses.hlsl"
            #undef UniversalFragmentPBR
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Terrain/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Terrain/Lit/GBuffer"
        UsePass "Universal Render Pipeline/Terrain/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Terrain/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Terrain/Lit/SceneSelectionPass"
        UsePass "Universal Render Pipeline/Terrain/Lit/Meta"
        UsePass "Hidden/Nature/Terrain/Utilities/PICKING"
    }

    Dependency "AddPassShader" = "Hidden/Universal Render Pipeline/Terrain/Lit (Add Pass)"
    Dependency "BaseMapShader" = "Hidden/Universal Render Pipeline/Terrain/Lit (Base Pass)"
    Dependency "BaseMapGenShader" = "Hidden/Universal Render Pipeline/Terrain/Lit (Basemap Gen)"

    Fallback "Universal Render Pipeline/Terrain/Lit"
}

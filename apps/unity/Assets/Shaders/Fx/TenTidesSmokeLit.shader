// Khói/bụi lit rẻ thay URP Particles/Lit. Khói dày chồng 30–40 lớp phủ kín màn hình nên mỗi điểm ảnh chỉ còn: texture, normal map, độ sâu mềm.
// Bóng nắng và đèn phụ tính ở đỉnh. Alpha (độ che mắt, luật chơi) tính y hệt URP: texture × màu hạt × soft × mờ-gần-ống-kính.
Shader "TenTides/Fx/SmokeLit"
{
    Properties
    {
        _BaseMap ("Base", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1,1,1,1)
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal scale", Float) = 1
        [HideInInspector] _SoftParticleFadeParams ("Soft (near, 1/dist)", Vector) = (0,0,0,0)
        [HideInInspector] _CameraFadeParams ("Camera fade (near, 1/dist)", Vector) = (0,0,0,0)
        [HideInInspector] _Cull ("Cull", Float) = 0
        // Shader không đọc các số dưới đây (đã gói trong từ khoá và hai vector trên); khai để generator và test đọc được từ vật liệu.
        [HideInInspector] _Surface ("_Surface", Float) = 0
        [HideInInspector] _Blend ("_Blend", Float) = 0
        [HideInInspector] _SrcBlend ("_SrcBlend", Float) = 0
        [HideInInspector] _DstBlend ("_DstBlend", Float) = 0
        [HideInInspector] _ZWrite ("_ZWrite", Float) = 0
        [HideInInspector] _AlphaClip ("_AlphaClip", Float) = 0
        [HideInInspector] _Smoothness ("_Smoothness", Float) = 0
        [HideInInspector] _Metallic ("_Metallic", Float) = 0
        [HideInInspector] _ReceiveShadows ("_ReceiveShadows", Float) = 0
        [HideInInspector] _ColorMode ("_ColorMode", Float) = 0
        [HideInInspector] _FlipbookMode ("_FlipbookMode", Float) = 0
        [HideInInspector] _FlipbookBlending ("_FlipbookBlending", Float) = 0
        [HideInInspector] _SoftParticlesEnabled ("_SoftParticlesEnabled", Float) = 0
        [HideInInspector] _SoftParticlesNearFadeDistance ("_SoftParticlesNearFadeDistance", Float) = 0
        [HideInInspector] _SoftParticlesFarFadeDistance ("_SoftParticlesFarFadeDistance", Float) = 0
        [HideInInspector] _CameraFadingEnabled ("_CameraFadingEnabled", Float) = 0
        [HideInInspector] _CameraNearFadeDistance ("_CameraNearFadeDistance", Float) = 0
        [HideInInspector] _CameraFarFadeDistance ("_CameraFarFadeDistance", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" "PreviewType" = "Plane" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT // chỉ khai để giữ cờ trên vật liệu (test đọc)
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _FLIPBOOKBLENDING_ON
            #pragma shader_feature_local _SOFTPARTICLES_ON
            #pragma shader_feature_local _FADING_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _SoftParticleFadeParams;
                float4 _CameraFadeParams;
                half _BumpScale;
                half _Cull;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                half4 color : COLOR;
                float4 uv : TEXCOORD0;
                float blend : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float4 uv : TEXCOORD0;
                float4 screen : TEXCOORD1;      // xyz: positionNDC, w: độ sâu mắt
                half4 normalWS : TEXCOORD2;     // w: blend flipbook
                half4 tangentWS : TEXCOORD3;    // w: dấu bitangent
                half3 sun : TEXCOORD4;
                half4 extra : TEXCOORD5;        // xyz: đèn phụ, w: fog
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionCS = p.positionCS;
                o.color = v.color * _BaseColor;
                o.uv = v.uv;
                o.screen = float4(p.positionNDC.xyz, p.positionNDC.w);
                o.normalWS = half4(n.normalWS, v.blend);
                o.tangentWS = half4(n.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                Light main = GetMainLight(TransformWorldToShadowCoord(p.positionWS));
                o.sun = main.color * main.shadowAttenuation;
                half3 add = 0;
            #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0; // LIGHT_LOOP_BEGIN (Forward+) đọc tên này
                inputData.positionWS = p.positionWS;
                inputData.normalizedScreenSpaceUV = saturate(p.positionNDC.xy / max(p.positionNDC.w, 1e-4));
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light l = GetAdditionalLight(lightIndex, p.positionWS);
                    add += l.color * l.distanceAttenuation * saturate(dot(n.normalWS, l.direction));
                LIGHT_LOOP_END
            #endif
                o.extra = half4(add, ComputeFogFactor(p.positionCS.z));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy);
            #if defined(_FLIPBOOKBLENDING_ON)
                UNITY_BRANCH if (i.normalWS.w > 0.001) tex = lerp(tex, SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, i.uv.zw, ddx(i.uv.zw), ddy(i.uv.zw)), i.normalWS.w);
            #endif
                half4 c = tex * i.color;
            #if defined(_SOFTPARTICLES_ON)
                float scene = LinearEyeDepth(SampleSceneDepth(i.screen.xy / i.screen.w), _ZBufferParams);
                c.a *= saturate(_SoftParticleFadeParams.y * (scene - _SoftParticleFadeParams.x - i.screen.w));
            #endif
            #if defined(_FADING_ON)
                c.a *= saturate((i.screen.w - _CameraFadeParams.x) * _CameraFadeParams.y);
            #endif
                // Phần lớn mỗi billboard là rìa trong suốt: bỏ sớm, khỏi đọc normal map và tính sáng.
                clip(c.a - 0.001); // ngưỡng thấp: 45 lớp cộng lại vẫn không hở quá vài %
                half3 normal = i.normalWS.xyz;
            #if defined(_NORMALMAP)
                half3 nts = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv.xy), _BumpScale);
                half3 bitangent = i.tangentWS.w * cross(i.normalWS.xyz, i.tangentWS.xyz);
                normal = nts.x * i.tangentWS.xyz + nts.y * bitangent + nts.z * i.normalWS.xyz;
            #endif
                normal = normalize(normal);
                half3 light = SampleSH(normal) + i.sun * saturate(dot(normal, _MainLightPosition.xyz)) + i.extra.xyz;
                c.rgb = MixFog(c.rgb * light, i.extra.w);
                return c;
            }
            ENDHLSL
        }
    }
}

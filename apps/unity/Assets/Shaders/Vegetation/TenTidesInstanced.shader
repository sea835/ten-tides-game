// Cây, cỏ cao và đồ vặt vẽ bằng GPU instancing (Graphics.RenderMeshInstanced) trong URP.
// Gió: vertex colour alpha là trọng số (0 = đứng yên như thân cây, 1 = ngọn lay nhiều nhất).
// Màu: _BaseColor × vertex rgb × biến thiên nhẹ theo từng instance (băm từ gốc). Hai mặt, không cắt alpha.
Shader "TenTides/Vegetation/Instanced"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.3, 0.4, 0.2, 1)
        _Variation ("Per-instance Variation", Range(0, 1)) = 0.2
        _WindStrength ("Wind Strength (m)", Float) = 0.3
        _WindSpeed ("Wind Speed", Float) = 1.2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        LOD 100

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Variation;
                float _WindStrength;
                float _WindSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 color : COLOR;
                float variation : TEXCOORD2;
                float fogCoord : TEXCOORD3;
            };

            float Hash01(float2 p)
            {
                return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453);
            }

            Varyings vert(Attributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                Varyings OUT;

                float3 origin = float3(UNITY_MATRIX_M[0].w, UNITY_MATRIX_M[1].w, UNITY_MATRIX_M[2].w);
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);

                float phase = _Time.y * _WindSpeed + origin.x * 0.37 + origin.z * 0.23;
                float gust = sin(phase) + 0.5 * sin(phase * 2.3 + posWS.y * 0.7);
                float sway = IN.color.a * _WindStrength * gust;
                posWS.x += sway;
                posWS.z += sway * 0.5;

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.color = IN.color;
                OUT.variation = Hash01(origin.xz);
                OUT.fogCoord = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                float3 n = normalize(IN.normalWS);
                // Ánh sáng ôm (wrap) cho lá và cỏ mỏng để không tối đen mặt khuất nắng.
                float ndl = saturate(dot(n, mainLight.direction) * 0.5 + 0.5);
                float3 ambient = SampleSH(n);

                float shade = 1.0 + (IN.variation - 0.5) * 2.0 * _Variation;
                float3 albedo = _BaseColor.rgb * IN.color.rgb * shade;
                float3 lit = albedo * (ambient + mainLight.color * (ndl * mainLight.shadowAttenuation));
                lit = MixFog(lit, IN.fogCoord);
                return half4(lit, 1);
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
            Cull Off

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            ShadowVaryings ShadowVert(ShadowAttributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                ShadowVaryings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, normalWS, _LightDirection));
#if UNITY_REVERSED_Z
                OUT.positionCS.z = min(OUT.positionCS.z, OUT.positionCS.w * UNITY_NEAR_CLIP_VALUE);
#else
                OUT.positionCS.z = max(OUT.positionCS.z, OUT.positionCS.w * UNITY_NEAR_CLIP_VALUE);
#endif
                return OUT;
            }

            half4 ShadowFrag(ShadowVaryings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}

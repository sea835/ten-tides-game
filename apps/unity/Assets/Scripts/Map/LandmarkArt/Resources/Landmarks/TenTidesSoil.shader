// Lớp đất phủ trên địa hình (đồi A1): trộn theo alpha của ảnh để mép không lộ đa giác. Queue Geometry+450 (< 2500) nên vẽ
// trong lượt đục, sau địa hình: sương theo độ cao chạy sau đó dùng độ sâu địa hình ngay dưới, khớp nền xung quanh.
// shortcut: chỉ nắng chính + ánh trời, không nhận đèn phụ (chớp nổ ban đêm); cần thì chuyển sang UniversalFragmentPBR.
Shader "TenTides/Landmark/Soil"
{
    Properties
    {
        _BaseMap ("Soil (alpha = độ phủ)", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+450" "RenderType" = "Opaque" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
            CBUFFER_END
            float _TT_Wetness;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float fog : TEXCOORD3;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv;
                OUT.fog = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 soil = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv) * _BaseColor;
                half3 n = normalize(IN.normalWS);
                Light sun = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));
                half3 light = SampleSH(n) + sun.color * (saturate(dot(n, sun.direction)) * sun.shadowAttenuation);
                // Đất mờ; mưa chỉ làm sẫm.
                half3 color = soil.rgb * (1.0 - 0.3 * saturate(_TT_Wetness)) * light;
                return half4(MixFog(color, IN.fog), soil.a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

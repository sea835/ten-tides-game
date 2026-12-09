// Tia chớp: lưới chữ thập phát sáng cộng dồn (additive), không chịu sương mù để xuyên mây bão.
Shader "TenTides/LightningBolt"
{
    Properties
    {
        _Color ("Color", Color) = (0.86, 0.94, 1.0, 1.0)
        _Intensity ("Intensity", Float) = 4.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "LightningBolt"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half glow = input.color.r;
                half3 col = _Color.rgb * (glow * _Intensity);
                return half4(col, saturate(glow));
            }
            ENDHLSL
        }
    }

    Fallback Off
}

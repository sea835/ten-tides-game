// Pass toàn màn hình (HeightFogPass, trước vật trong suốt): đọc depth, dựng lại vị trí thế giới và trộn sương
// mù theo độ cao + phối cảnh không khí lên vật đục và bầu trời bằng alpha blend (không cần bản sao màu).
Shader "Hidden/TenTides/HeightFog"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "HeightFog"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "TenTidesFog.hlsl"

            // Tam giác toàn màn hình của Blitter (Blit.hlsl): texcoord đã tính lật Y theo đích (RT/back buffer).
            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float depth = SampleSceneDepth(uv);
                float3 cam = _WorldSpaceCameraPos.xyz;

                #if UNITY_REVERSED_Z
                bool sky = depth <= 1e-7;
                float farDepth = 1e-7;
                #else
                bool sky = depth >= 1.0 - 1e-7;
                float farDepth = 1.0 - 1e-7;
                #endif

                float3 wp = ComputeWorldSpacePosition(uv, sky ? farDepth : depth, UNITY_MATRIX_I_VP);
                float3 v = normalize(wp - cam);
                if (sky)
                {
                    // Bầu trời: coi như ở mặt phẳng xa; chỉ phủ gần chân trời để vòm trời trên cao vẫn trong.
                    wp = cam + v * _TT_FogSunDir.w;
                }

                float fogLen;
                float amount = TT_FogAmount(cam, wp, fogLen);
                if (sky) amount *= 1.0 - smoothstep(0.0, 0.22, v.y);
                return half4(TT_FogInscatter(v, fogLen), (half)amount);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

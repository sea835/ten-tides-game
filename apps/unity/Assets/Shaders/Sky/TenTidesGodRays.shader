// Tia nắng (god rays, B-VIS-6): mỗi điểm ảnh lấy mẫu dọc đường thẳng về phía mặt trời trên màn hình, cộng những mẫu là
// bầu trời (độ sâu ở mặt phẳng xa); chỗ bị cây, nhà, vách che thì không có nên thành các luồng sáng tối xen kẽ toả ra từ
// mặt trời. Hai pass: 0 = tính tia ở nửa độ phân giải (chỉ đọc depth), 1 = cộng (additive) lên ảnh cảnh bằng lấy mẫu song tuyến.
// Port ý tưởng từ GodRays.tsx (web); không đọc màu cảnh nên không cần bản sao màu.
Shader "Hidden/TenTides/GodRays"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        // xyz = hướng tới mặt trời (thế giới), w = số mẫu.
        float4 _TT_RaysSun;
        // rgb = màu tia đã nhân độ mạnh, a = tỉ lệ khung hình (rộng / cao).
        float4 _TT_RaysColor;

        // Vị trí mặt trời trên khung (cùng quy ước texcoord với depth): nghịch đảo của ComputeWorldSpacePosition.
        float2 TT_SunUv(out bool visible)
        {
            float3 pos = _WorldSpaceCameraPos.xyz + _TT_RaysSun.xyz * 100.0;
            float4 clip = mul(UNITY_MATRIX_VP, float4(pos, 1.0));
            visible = clip.w > 1e-4;
            float2 ndc = clip.xy / max(clip.w, 1e-4);
            float2 uv = ndc * 0.5 + 0.5;
            #if UNITY_UV_STARTS_AT_TOP
            uv.y = 1.0 - uv.y;
            #endif
            return uv;
        }

        float TT_IsSky(float depth)
        {
            #if UNITY_REVERSED_Z
            return step(depth, 1e-7);
            #else
            return step(1.0 - 1e-7, depth);
            #endif
        }
        ENDHLSL

        Pass
        {
            Name "Shafts"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragShafts

            half4 FragShafts(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                bool visible;
                float2 sun = TT_SunUv(visible);
                if (!visible) return half4(0, 0, 0, 1);

                float samples = _TT_RaysSun.w;
                float2 delta = (sun - uv) * (0.85 / samples);
                // Lệch đầu tia theo điểm ảnh (nhiễu gradient xen kẽ) để khỏi thấy vân bậc.
                float jitter = frac(52.9829189 * frac(dot(input.positionCS.xy, float2(0.06711056, 0.00583715))));
                float2 p = uv + delta * jitter;
                float aspect = _TT_RaysColor.a;
                float decay = 1.0;
                float sum = 0.0;
                [loop]
                for (int k = 0; k < (int)samples; k++)
                {
                    float2 q = clamp(p, 0.001, 0.999);
                    float open = TT_IsSky(SampleSceneDepth(q));
                    // Bầu trời sáng hơn gần mặt trời (quầng tán xạ).
                    float2 dq = (q - sun) * float2(aspect, 1.0);
                    float weight = 0.1 + 0.9 * exp(-2.2 * length(dq));
                    sum += open * weight * decay;
                    decay *= 0.955;
                    p += delta;
                }
                sum = pow(max(sum / (samples * 0.45), 0.0), 1.6);

                float2 d = (uv - sun) * float2(aspect, 1.0);
                float falloff = exp(-2.4 * length(d));
                return half4(_TT_RaysColor.rgb * (sum * falloff), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragComposite

            half4 FragComposite(Varyings input) : SV_Target
            {
                half3 rays = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord).rgb;
                return half4(rays, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

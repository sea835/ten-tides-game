// Pass toàn màn hình (SkyVisibilityHook, ngay sau SSAO): nhân độ hở trời (lưới 3D bám địa hình) vào
// _ScreenSpaceOcclusionTexture, nên mọi shader đọc SSAO đều tối đi trong nhà / trong hào mà không phải sửa.
Shader "Hidden/TenTides/SkyVis"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        TEXTURE3D(_TT_SkyVisTex);
        TEXTURE2D(_TT_SkyVisBase);
        float4 _TT_SkyVisRect;   // xy = gốc x,z; zw = 1 / bề rộng lưới
        float4 _TT_SkyVisHeight; // x = 1 / chiều cao lưới
        float4 _TT_SkyVisSize;   // xyz = số ô (x, lớp, z), w = giá trị khi mọi ô quanh đó nằm trong hộp

        // Vùng mất điện (LabStructure.SetPower): hộp xoay quanh trục đứng, w = phần ánh gián tiếp mất đi.
        float4 _TT_DarkCenter; // xyz = tâm, y là trần hộp
        float4 _TT_DarkBox;    // xy = trục ngang (x,z); zw = nửa cạnh

        half Blackout(float3 wp)
        {
            if (_TT_DarkCenter.w <= 0) return 1;
            float2 d = wp.xz - _TT_DarkCenter.xz;
            float2 p = float2(dot(d, _TT_DarkBox.xy), dot(d, float2(-_TT_DarkBox.y, _TT_DarkBox.x)));
            bool inside = all(abs(p) <= _TT_DarkBox.zw) && wp.y < _TT_DarkCenter.y;
            return inside ? (half)(1 - _TT_DarkCenter.w) : 1;
        }

        half SkyVis(float2 uv)
        {
            float depth = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
            if (depth <= 1e-7) return 1;
            #else
            if (depth >= 1.0 - 1e-7) return 1;
            #endif
            float3 wp = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
            half dark = Blackout(wp);
            // Phải khớp SkyVisibility.Shade (C#): lệch theo normal, trộn 8 ô theo 1/v², bỏ ô trong hộp (= 0).
            wp += SampleSceneNormals(uv) * float3(0.7, 0.8, 0.7);
            float2 xz = (wp.xz - _TT_SkyVisRect.xy) * _TT_SkyVisRect.zw;
            if (any(xz != saturate(xz))) return dark;
            float ground = SAMPLE_TEXTURE2D_LOD(_TT_SkyVisBase, sampler_LinearClamp, xz, 0).r;
            float h = (wp.y - ground) * _TT_SkyVisHeight.x;
            if (h >= 1.05) return dark;
            float3 g = float3(xz.x, h, xz.y) * _TT_SkyVisSize.xyz - 0.5;
            float3 i0 = floor(g);
            float3 f = g - i0;
            float sum = 0, weights = 0;
            UNITY_UNROLL
            for (int c = 0; c < 8; c++)
            {
                float3 o = float3(c & 1, (c >> 1) & 1, c >> 2);
                int3 p = (int3)clamp(i0 + o, 0, _TT_SkyVisSize.xyz - 1);
                float v = LOAD_TEXTURE3D(_TT_SkyVisTex, p).r;
                if (v <= 0) continue;
                float3 t = lerp(1 - f, f, o);
                float w = max(t.x * t.y * t.z, 1e-4);
                sum += w / (v * v);
                weights += w;
            }
            float result = weights > 0 ? sqrt(weights / sum) : _TT_SkyVisSize.w;
            return dark * (half)lerp(result, 1.0, smoothstep(0.85, 1.05, h));
        }

        half4 Frag(Varyings input) : SV_Target
        {
            return SkyVis(input.texcoord).xxxx;
        }
        ENDHLSL

        Pass
        {
            Name "Multiply"
            Blend DstColor Zero
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            ENDHLSL
        }

        Pass
        {
            Name "Debug" // -tt-skyvis debug: xám = độ hở trời
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            ENDHLSL
        }
    }
    Fallback Off
}

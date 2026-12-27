// Gợn tương tác: phương trình sóng 2D trên lưới 256² cuộn theo camera (r = độ cao, g = bước trước). WaterRipples vẽ.
Shader "Hidden/TenTides/RippleSim"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Step"
            ZWrite Off ZTest Always Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "TenTidesWaterCommon.hlsl"
            #include "TenTidesWaterSurface.hlsl"

            TEXTURE2D(_Prev);
            float4 _Shift;     // xy = cuộn (uv), z = texel, w = cỡ vùng (m)
            float4 _Sim;       // x = k, y = damping, z = số giọt
            float4 _Origin;    // gốc xz của vùng mới
            float4 _Drops[16]; // uv, bán kính (uv), độ sâu nhấn (m)

            float4 vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id); }

            float2 State(float2 uv)
            {
                if (any(uv < 0.0) || any(uv > 1.0)) return 0.0;
                return SAMPLE_TEXTURE2D_LOD(_Prev, sampler_linear_clamp, uv, 0).rg;
            }

            // Ô trên cạn là vách: lấy độ cao ô đang tính (sóng dội lại).
            float Neighbour(float2 uv, float2 d, float centre)
            {
                float2 world = _Origin.xy + (uv + d) * _Shift.w;
                if (TT_WaterInfo(world).r <= 0.05) return centre;
                return State(uv + _Shift.xy + d).r;
            }

            float4 frag(float4 pos : SV_POSITION) : SV_Target
            {
                // Toạ độ từ SV_POSITION: hàng 0 = v 0 trên mọi API, khỏi lo lật ảnh.
                float2 uv = pos.xy * _Shift.z;
                if (TT_WaterInfo(_Origin.xy + uv * _Shift.w).r <= 0.05) return 0.0;
                float2 s = State(uv + _Shift.xy);
                float e = _Shift.z;
                float sum = Neighbour(uv, float2(e, 0), s.r) + Neighbour(uv, float2(-e, 0), s.r)
                          + Neighbour(uv, float2(0, e), s.r) + Neighbour(uv, float2(0, -e), s.r);
                float next = (2.0 * s.r - s.g + _Sim.x * (sum - 4.0 * s.r)) * _Sim.y;
                for (int i = 0; i < (int)_Sim.z; i++)
                    next -= _Drops[i].w * (1.0 - smoothstep(0.0, 1.0, distance(uv, _Drops[i].xy) / _Drops[i].z));
                // Mép vùng hút sóng.
                float2 edge = saturate(min(uv, 1.0 - uv) * 16.0);
                next *= lerp(0.9, 1.0, edge.x * edge.y);
                return float4(clamp(next, -0.4, 0.4), s.r, 0.0, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

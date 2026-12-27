// Chấm ngắm của kính phản xạ: tròn, có quầng, cỡ tính theo GÓC nhìn (không phóng to khi kính sát mắt).
// Dùng chung cho quad chấm và quad holo: quad rộng hơn 1 cm thì thêm vòng holo mảnh.
Shader "TenTides/Reticle"
{
    Properties
    {
        [HDR] _BaseColor ("Màu", Color) = (1.8, 0.1, 0.08, 1)
        _CoreMrad ("Bán kính chấm (mrad)", Float) = 1.3
        _HaloMrad ("Bán kính hết quầng (mrad)", Float) = 3.5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Blend One OneMinusSrcAlpha // lõi che nền (trên tường sáng vẫn đỏ), quầng và vòng cộng sáng
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _CoreMrad;
                float _HaloMrad;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionVS : TEXCOORD1;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
                o.positionVS = TransformWorldToView(ws);
                o.uv = v.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // Cỡ quad và khoảng cách tới tâm (mét) suy từ đạo hàm UV: quad "dot" trong GLB có gốc ở gốc súng nên không dùng ma trận vật thể.
                float2 duv = i.uv - 0.5;
                float3 dpx = ddx(i.positionVS), dpy = ddy(i.positionVS);
                float2 ux = ddx(i.uv), uy = ddy(i.uv);
                float det = ux.x * uy.y - ux.y * uy.x;
                det = abs(det) < 1e-12 ? 1e-12 : det;
                float3 dpdu = (dpx * uy.y - dpy * ux.y) / det;
                float3 dpdv = (dpy * ux.x - dpx * uy.x) / det;
                float3 rel = dpdu * duv.x + dpdv * duv.y;
                float mrad = length(rel) / max(length(i.positionVS), 1e-4) * 1000.0;

                float aa = max(fwidth(mrad), 1e-4);
                // aa = mrad mỗi điểm ảnh: ở 1080p lõi 1,3 mrad chỉ hơn 1 px, giữ tối thiểu 1,8 px (quầng 4,5 px) mới thấy được.
                float coreR = max(_CoreMrad, aa * 1.8), haloR = max(_HaloMrad, aa * 4.5);
                float core = saturate((coreR - mrad) / aa + 0.5);
                float t = saturate((mrad - coreR) / (haloR - coreR));
                float halo = 0.35 * (1.0 - t) * (1.0 - t);

                float ring = 0;
                if (length(dpdu) > 0.01)
                {
                    float r = length(duv);
                    ring = 0.6 * saturate(1.0 - abs(r - 0.42) / max(fwidth(r), 0.006));
                }

                return half4(_BaseColor.rgb * _BaseColor.a * max(max(core, halo), ring), _BaseColor.a * core);
            }
            ENDHLSL
        }
    }
}

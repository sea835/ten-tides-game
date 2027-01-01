// Trong nước: WaterUnderwaterPass vẽ khi camera dưới hoặc cắt mặt nước. Mỗi điểm ảnh xét điểm trên mặt phẳng gần: dưới
// mặt sóng thì tô nước (nửa trên khung giữ nguyên), ranh giới là viền nước. Pass 1 cho camera tay súng (depth riêng).
Shader "Hidden/TenTides/Underwater"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #pragma target 3.5
        #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "TenTidesWaterCommon.hlsl"
        #include "TenTidesWaterSurface.hlsl"

        struct V2F { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

        V2F vertFar(uint id : SV_VertexID)
        {
            V2F o;
            o.pos = GetFullScreenTriangleVertexPosition(id, UNITY_RAW_FAR_CLIP_VALUE);
            o.uv = GetFullScreenTriangleTexCoord(id);
            return o;
        }

        float4 _TT_UnderFlat;   // x = camera chìm sâu (mép nước không thể lọt vào khung), y = mặt nước tại camera

        float SurfaceAt(float3 nearP, float2 info)
        {
            if (_TT_UnderFlat.x > 0.5) return _TT_UnderFlat.y;
            // Cả gợn tương tác (lưới mặt nước cũng nhấp theo nó) để đường mép khớp mặt nước đang vẽ.
            return _TT_WaterWave.z + TT_Waves(nearP.xz, TT_WaveAmp(info)).x + TT_RippleHeight(nearP.xz)
                 + (TT_WaterNoiseD(nearP.xz * 40.0 + _TT_WaterWave.y * 2.0).x - 0.5) * 0.008;
        }

        float Hash3(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.zyx + 31.32);
            return frac((p.x + p.y) * p.z);
        }

        // Hạt phù sa lơ lửng và vài bọt nhỏ nổi lên: ô lưới thế giới trên ba mặt cầu quanh mắt (có thị sai).
        // x = hạt, y = thân bọt (khúc xạ), z = chấm sáng nhỏ trên bọt.
        float3 Motes(float3 cam, float3 dir, float path)
        {
            float t = _TT_WaterWave.y;
            float3 m = 0.0;
            const float3 shells = float3(0.7, 1.6, 3.0);
            for (int i = 0; i < 3; i++)
            {
                if (path < shells[i]) break;
                float3 p = (cam + dir * shells[i]) * 9.0 + float3(0.15, -0.12, 0.1) * t;
                float h = Hash3(floor(p) + i * 17.0);
                m.x += step(0.88, h) * (1.0 - smoothstep(0.01, 0.07, length(frac(p) - 0.5)));
                float3 q = (cam + dir * shells[i]) * 6.0 - float3(0.0, t * 2.0, 0.0);
                float on = step(0.99, Hash3(floor(q) + 91.0));
                float3 f = frac(q) - 0.5;
                m.y += on * (1.0 - smoothstep(0.03, 0.11, length(f)));
                m.z += on * (1.0 - smoothstep(0.0, 0.035, length(f - float3(0.0, 0.045, 0.0))));
            }
            return m;
        }

        half4 Water(float2 uv, bool gun)
        {
            float3 cam = _WorldSpaceCameraPos.xyz;
            float3 nearP = ComputeWorldSpacePosition(uv, UNITY_NEAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
            float2 info = TT_WaterInfo(nearP.xz);
            float surf = SurfaceAt(nearP, info);
            float above = nearP.y - surf;
            float px = max(fwidth(above), 1e-5);

            float2 wob = float2(sin(uv.y * 31.0 + _TT_WaterWave.y * 1.7), sin(uv.x * 27.0 + _TT_WaterWave.y * 1.3)) * 0.0018;
            float2 suv = gun ? uv : uv + wob;
            float raw = SampleSceneDepth(suv);
            #if UNITY_REVERSED_Z
            bool sky = raw <= 1e-7;
            #else
            bool sky = raw >= 1.0 - 1e-7;
            #endif
            float3 dir = normalize(nearP - cam);
            float3 scene = sky ? cam + dir * 200.0 : ComputeWorldSpacePosition(suv, raw, UNITY_MATRIX_I_VP);
            // Độ nghiêng bề mặt (đạo hàm lấy trước nhánh rẽ).
            float3 cr = cross(ddx(scene), ddy(scene));
            float flatness = abs(cr.y) / max(length(cr), 1e-6);

            if (above > 0.0)
            {
                // Viền khum phía trên: mảnh, tối, bẻ nhẹ cảnh sau nó.
                float up = 1.0 - smoothstep(0.0, px * 7.0, above);
                float3 dry = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(0.0, up * up * 0.008)).rgb;
                return half4(dry * (1.0 - 0.6 * up * up), 1.0);
            }

            float3 src = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, suv).rgb;
            float path = gun ? 0.6 : length(scene - nearP);
            // Tia đi lên thoát khỏi nước ở mặt nước (mặt nước trong suốt không ghi vào depth texture).
            if (!gun && dir.y > 0.001) path = min(path, max(0.0, surf - nearP.y) / dir.y);
            float3 point_ = gun ? nearP + dir * 0.5 : scene;

            float open = info.g;
            float3 sigma = TT_WaterExtinction(open);
            float3 T = exp(-sigma * path);
            float down = max(0.0, _TT_WaterWave.z - point_.y);
            float eye = max(0.0, _TT_WaterWave.z - nearP.y);
            float3 L = _MainLightPosition.xyz;
            float3 light = TT_WaterLightIn(_MainLightColor.rgb, L.y);
            float day = TT_WaterDay(_MainLightColor.rgb, L.y);
            float2 slant = L.xz / max(L.y, 0.25);

            if (down > 0.0 && (gun || (!sky && scene.y < surf - 0.02)))
            {
                float lit = saturate(dot(light, float3(0.2126, 0.7152, 0.0722)) / 0.6);
                src *= exp(-TT_WaterDownK(open) * down) * lerp(0.3, 1.0, lit);
                if (day > 0.0 && down < 3.5 && path < 12.0)
                {
                    float sun = day * MainLightRealtimeShadow(TransformWorldToShadowCoord(point_));
                    float c = TT_Caustic(point_.xz + slant * down, down) * (gun ? 1.0 : smoothstep(0.3, 0.8, flatness));
                    // Trắng ấm: bù phần đỏ mà nước sẽ hút.
                    src *= 1.0 + float3(1.5, 1.15, 0.85) * (c * sun * exp(-path * 0.3) * 1.3);
                }
            }

            float3 col = src * T + TT_WaterInscatter(open, dir.y, eye, path, light);

            // Tia nắng xiên rung theo sóng: cộng dọc tia nhìn, mẫu chiếu ngược theo tia nắng lên mặt nước.
            if (!gun && day > 0.0)
            {
                float jitter = frac(52.9829189 * frac(dot(uv * _ScreenParams.xy, float2(0.06711056, 0.00583715))));
                float reach = min(path, 6.0);
                float shaft = 0.0;
                const int steps = 5;
                for (int i = 0; i < steps; i++)
                {
                    float3 p = nearP + dir * (reach * (i + jitter) / steps);
                    float d = max(0.0, _TT_WaterWave.z - p.y);
                    float2 q = p.xz + slant * d;
                    // Tầng rung thứ hai là tích sin: gần như không tốn, mắt không phân biệt được với nhiễu ở đây.
                    float n = TT_WaterNoiseD(q * 0.9 + _TT_WaterWave.y * 0.35).x
                            * (0.5 + 0.5 * sin(q.x * 4.1 - _TT_WaterWave.y * 1.3) * sin(q.y * 3.7 + _TT_WaterWave.y * 1.1));
                    shaft += smoothstep(0.25, 0.6, n) * exp(-d * 0.6 - (reach * i / steps) * sigma.g);
                }
                col += _MainLightColor.rgb * TT_WaterAlbedo(open, eye) * (day * shaft * reach * 0.56 / steps);
            }

            if (!gun)
            {
                float3 m = Motes(cam, dir, path);
                float3 lum = light * exp(-TT_WaterDownK(open) * eye);
                col += lum * float3(0.05, 0.045, 0.025) * m.x;
                col = col * (1.0 + 0.3 * saturate(m.y)) + lum * (0.16 * saturate(m.z));
            }
            float rim = 1.0 - smoothstep(0.0, px * 4.0, -above);
            col *= 1.0 - 0.55 * rim;
            return half4(col, 1.0);
        }
        ENDHLSL

        Pass
        {
            Name "Scene"
            ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            half4 frag(Varyings i) : SV_Target { return Water(i.texcoord, false); }
            ENDHLSL
        }

        Pass
        {
            Name "ViewModel"
            // Chỉ điểm ảnh tay súng đã ghi (khác mặt phẳng xa).
            ZTest NotEqual
            HLSLPROGRAM
            #pragma vertex vertFar
            #pragma fragment frag
            half4 frag(V2F i) : SV_Target { return Water(i.uv, true); }
            ENDHLSL
        }
    }
    Fallback Off
}

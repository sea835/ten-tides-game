// Wave L (vis-water-grass): gợn chi tiết 3 tầng nhiễu có đạo hàm trôi theo bản đồ dòng chảy (_RiverFlow, MapLoader nướng
// từ địa hình), phản chiếu trời chặn theo SH (đêm không sáng), specular GGX có trần, bọt bờ đứt quãng theo độ sâu.
// Nước sông/hồ/bờ biển của trận battle (B-VIS-2): biến thể nhỏ của TenTides/Naval/OceanWater. Khác bản hải chiến:
// sóng Gerstner nhỏ (bước sóng 1,4–6,5 m) chỉ tính pháp tuyến theo pixel (mặt nước là một tấm phẳng lớn), hướng và
// độ dập theo gió thời tiết (_GrassWind), màu theo độ sâu thật (depth texture: hấp thụ đỏ trước, tán xạ xanh),
// Lưới đỉnh dày quanh camera (Scripts/Water) nhấp nhô thật; vẽ hai mặt (dưới lên: cửa sổ Snell); pass 2 = đất ướt ở mép.
// khúc xạ đáy (opaque texture), bọt bờ theo độ sâu, phản chiếu bầu trời (reflection probe trời) + Fresnel, lấp lánh
// nắng có bóng, gợn hạt mưa khi mưa, và sương theo độ cao cùng công thức với cảnh (TenTidesFog.hlsl).
Shader "TenTides/Water/River"
{
    Properties
    {
        _ShallowColor ("Shallow Scatter", Color) = (0.085, 0.13, 0.10, 1)
        _DeepColor ("Deep Scatter", Color) = (0.012, 0.034, 0.042, 1)
        _FoamColor ("Foam Color", Color) = (0.80, 0.83, 0.82, 1)
        _Absorption ("Absorption (1/m, rgb)", Vector) = (0.46, 0.15, 0.11, 0)
        _ScatterDensity ("Scatter Density (1/m)", Float) = 0.22
        _DepthRange ("Shallow→Deep Range (m)", Float) = 4.0
        _Clarity ("Clarity", Range(0.2, 3)) = 1.0
        _Refraction ("Refraction", Range(0, 2)) = 0.6
        _WaveScale ("Wave Scale", Range(0, 3)) = 1.0
        _FoamWidth ("Shore Foam Width (m)", Float) = 0.7
        _Roughness ("Reflection Roughness", Range(0, 0.5)) = 0.05
        _FlowSpeed ("Flow Speed (m/s)", Float) = 0.6
        [NoScaleOffset] _RiverFlow ("Flow map RG (internal)", 2D) = "gray" {}
        _RiverFlowRect ("Flow map origin xz, 1/size (internal)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "IgnoreProjector" = "True" }

        Pass
        {
            Name "RiverForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            ZTest LEqual
            Blend One Zero

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "../Sky/TenTidesFog.hlsl"
            #include "../Weather/TenTidesWet.hlsl"
            #include "TenTidesWaterCommon.hlsl"
            #include "TenTidesWaterSurface.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                float4 _Absorption;
                float _ScatterDensity;
                float _DepthRange;
                float _Clarity;
                float _Refraction;
                float _WaveScale;
                float _FoamWidth;
                float _Roughness;
                float _FlowSpeed;
                float4 _RiverFlowRect;
            CBUFFER_END

            TEXTURE2D(_RiverFlow);
            SAMPLER(sampler_RiverFlow);

            // xy = hướng gió, z = biên độ cỏ (0,22 trời quang … 1,1 bão), w = độ giật. AtmosphereController đặt.
            float4 _GrassWind;

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                float fogCoord : TEXCOORD2;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float away = distance(posWS.xz, _WorldSpaceCameraPos.xz);
                if (away < 32.0)
                {
                    float amp = TT_WaveAmp(TT_WaterInfo(posWS.xz)) * (1.0 - smoothstep(22.0, 31.0, away));
                    posWS.y += TT_Waves(posWS.xz, amp).x + TT_RippleHeight(posWS.xz);
                }
                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.screenPos = ComputeScreenPos(OUT.positionCS);
                OUT.fogCoord = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            // Pháp tuyến của một sóng Gerstner (chỉ đạo hàm, như EvalGerstnerWave của bản hải chiến).
            void GerstnerSlope(float2 xz, float t, float2 d, float steep, float wavelength, inout float3 tangent, inout float3 binormal)
            {
                float k = 6.2831853 / wavelength;
                float c = sqrt(9.81 / k);
                float phase = dot(xz, d) * k - t * k * c;
                float sf = sin(phase);
                float cf = cos(phase);
                tangent += float3(-steep * sf * d.x * d.x, steep * cf * d.x, -steep * sf * d.x * d.y);
                binormal += float3(-steep * sf * d.x * d.y, steep * cf * d.y, -steep * sf * d.y * d.y);
            }

            float2 Rotate(float2 v, float a)
            {
                float s = sin(a);
                float c = cos(a);
                return float2(v.x * c - v.y * s, v.x * s + v.y * c);
            }

            float3 SceneWorld(float2 uv, out bool sky)
            {
                float raw = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                sky = raw <= 1e-7;
                #else
                sky = raw >= 1.0 - 1e-7;
                #endif
                return ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
            }

            // 1 = đo A/B: mặt dưới tính cả phần của mặt trên rồi bỏ đi như W28.
            float _TT_DiveUnderOld;

            half4 FromBelow(float3 posWS, float3 V, float2 uv)
            {
                // Từ dưới nhìn lên. Pháp tuyến chỉ từ sóng và vòng gợn (bỏ nhiễu chi tiết) để cửa sổ Snell tròn, mép chỉ méo theo sóng.
                float2 info = TT_WaterInfo(posWS.xz);
                float2 ws = TT_Waves(posWS.xz, TT_WaveAmp(info)).yz + TT_RippleSlope(posWS.xz);
                float3 nu = normalize(float3(-ws.x * 0.7, 1.0, -ws.y * 0.7));
                Light sun = GetMainLight();
                float3 light = TT_WaterLightIn(sun.color, sun.direction.y);
                // Ngoài góc tới hạn: phản xạ toàn phần, thấy màu đáy đục lốm đốm.
                float3 Rd = reflect(-V, -nu);
                float2 bedXz = posWS.xz + Rd.xz / max(-Rd.y, 0.2) * max(info.r, 0.0);
                float3 under = TT_WaterAlbedo(info.g, max(info.r, 0.0)) * light * (0.55 + 0.5 * TT_WaterNoiseD(bedXz * 0.8).x);
                float cosI = saturate(dot(-V, nu));
                float window = smoothstep(0.645, 0.695, cosI);
                if (window <= 0.0) return half4(under, 1.0);
                float3 T = refract(-V, -nu, 1.333);
                if (dot(T, T) < 0.5) T = normalize(float3(-V.x, 0.05, -V.z));
                float2 uvU = uv + nu.xz * 0.1;
                bool skyU;
                SceneWorld(uvU, skyU);
                float3 seen = skyU ? (float3)TT_SkyReflection(T, 0.02) : SampleSceneColor(uvU);
                float glow = saturate(dot(T, normalize(sun.direction)));
                seen += sun.color * (pow(glow, 350.0) * 3.0 + pow(glow, 24.0) * 0.12);
                return half4(lerp(under, seen, window), 1.0);
            }

            half4 frag(Varyings IN, bool front : SV_IsFrontFace) : SV_Target
            {
                float t = _Time.y;
                float3 posWS = IN.positionWS;
                float3 toCam = _WorldSpaceCameraPos - posWS;
                float dist = length(toCam);
                float3 V = toCam / max(dist, 1e-4);
                // Nhìn từ dưới lên không dùng gì của mặt trên: rẽ sớm, khỏi tính dòng chảy, 3 tầng gợn, độ sâu đáy.
                if (!front && _TT_DiveUnderOld < 0.5) return FromBelow(posWS, V, IN.screenPos.xy / IN.screenPos.w);

                // Gió: biên độ cỏ 0,22 (trời quang) → hệ số 1; bão dập hơn. Xa thì lặng dần (chống răng cưa).
                float2 wdir = normalize(_GrassWind.xy + float2(1e-4, 0.0));
                float windK = saturate(_GrassWind.z / 0.22);
                float chop = _WaveScale * lerp(0.55, 1.0, windK) * (1.0 + 0.9 * saturate((_GrassWind.z - 0.22) / 0.7));
                float near = 1.0 - smoothstep(25.0, 220.0, dist);

                // Dòng chảy theo hướng sông (bản đồ dòng MapLoader nướng từ địa hình; ngoài sông/không có thì trôi theo gió).
                float2 flow = wdir * 0.12;
                if (_RiverFlowRect.z > 0.0)
                {
                    float2 fuv = (posWS.xz - _RiverFlowRect.xy) * _RiverFlowRect.zw;
                    if (all(fuv >= 0.0) && all(fuv <= 1.0))
                    {
                        float2 f = SAMPLE_TEXTURE2D_LOD(_RiverFlow, sampler_RiverFlow, fuv, 0).rg * 2.0 - 1.0;
                        flow = f * _FlowSpeed + wdir * 0.05;
                    }
                }

                // Độ sâu thật dưới mặt nước (từ depth texture), rồi khúc xạ đáy nhẹ theo pháp tuyến.
                float2 uv = IN.screenPos.xy / IN.screenPos.w;
                bool sky;
                float3 bed = SceneWorld(uv, sky);
                if (sky) bed = posWS - V * 400.0;
                float depthV = max(0.0, posWS.y - bed.y);
                // Chỗ nông (cửa cạn, lội được): 1 ở sát đáy → 0 từ ~1,4 m. Nước nông trong, ít sóng lớn, nhiều gợn nhỏ.
                float shallowK = 1.0 - smoothstep(0.25, 1.4, depthV);

                // Sóng lớn (Gerstner, chỉ độ dốc) theo gió + gợn chi tiết 3 tầng trôi theo dòng (không lặp ô rõ).
                float3 tangent = float3(1.0, 0.0, 0.0);
                float3 binormal = float3(0.0, 0.0, 1.0);
                float s = chop * (0.25 + 0.75 * near) * lerp(1.0, 0.4, shallowK);
                GerstnerSlope(posWS.xz, t, Rotate(wdir, -1.1), 0.032 * s * near, 2.1, tangent, binormal);
                float3 n = normalize(cross(binormal, tangent));
                float detailFade = 1.0 - smoothstep(30.0, 160.0, dist);
                float2 slope = TT_WaterFlowSlope(posWS.xz, flow, t, 1.9, 0.07 * chop) * (0.3 + 0.7 * detailFade);
                slope += TT_WaterDetailSlope(posWS.xz * 1.0, -wdir * t * 0.35, 0.55, 0.022 * chop) * detailFade;
                // Gợn li ti kiểu nước chảy qua cuội (bước sóng ~0,3 m), chỉ ở chỗ nông.
                slope += TT_WaterDetailSlope(posWS.xz, -wdir * t * 0.2, 0.30, 0.02 * chop) * shallowK * (1.0 - smoothstep(10.0, 60.0, dist));
                slope += TT_RainRipples(posWS.xz, t, _TT_RippleRain) * (1.0 - smoothstep(8.0, 45.0, dist)) * 1.6;
                // Độ dốc của chính sóng hình học và vòng gợn.
                float2 info = TT_WaterInfo(posWS.xz);
                slope += TT_Waves(posWS.xz, TT_WaveAmp(info) * (1.0 - smoothstep(22.0, 31.0, dist))).yz;
                slope += TT_RippleSlope(posWS.xz);
                n = normalize(float3(n.x - slope.x, n.y, n.z - slope.y));

                if (!front) return FromBelow(posWS, V, uv);

                float2 offset = n.xz * (_Refraction * 0.035 * saturate(depthV / 1.5)) / (1.0 + dist * 0.03);
                float2 uvR = uv + offset;
                bool skyR;
                float3 bedR = SceneWorld(uvR, skyR);
                if (skyR) bedR = posWS - V * 400.0;
                // Vật nổi trên mặt nước (bờ, người) không bị kéo vào khúc xạ.
                if (bedR.y > posWS.y + 0.02) { uvR = uv; bedR = bed; }
                float3 refr = SampleSceneColor(uvR);
                float depthR = max(0.0, posWS.y - bedR.y);
                float pathLen = min(length(bedR - posWS), 300.0);
                float4 shadowCoord = TransformWorldToShadowCoord(posWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 L = normalize(mainLight.direction);
                half3 ambient = SampleSH(half3(0.0, 1.0, 0.0));
                float sunShadow = mainLight.shadowAttenuation;
                if (depthR < 3.5)
                {
                    float day = TT_WaterDay(mainLight.color, L.y) * sunShadow;
                    refr *= 1.0 + float3(1.3, 1.05, 0.8) * (TT_Caustic(bedR.xz + L.xz / max(L.y, 0.25) * depthR, depthR) * day * 0.9);
                }
                half3 lightIn = ambient + mainLight.color * (saturate(L.y) * 0.55 * lerp(0.4, 1.0, sunShadow));

                // Thân nước: ánh sáng đáy bị hấp thụ theo quãng đường (đỏ mất trước: nông trong, sâu xanh rêu/lam đậm),
                // cộng tán xạ trong nước (màu theo độ sâu thẳng đứng). Không phát sáng: mọi số hạng nhân ánh sáng tới.
                // (Wave M: hệ số hấp thụ/tán xạ nay là hằng số trong TenTidesWaterCommon.hlsl, không đọc từ vật liệu.)
                float3 body = TT_RiverBody(refr, pathLen, depthR, lightIn, _Clarity);
                // Chỗ nông: đáy là nền đất thật nhưng ướt (tối đi ngay từ vài cm), hấp thụ theo độ sâu thẳng đứng nên nhìn xiên
                // vẫn thấy đáy; chuyển mềm sang nước sâu trong 0,5–2 m.
                float clearK = 1.0 - smoothstep(0.5, 2.0, depthR);
                float3 wetBed = refr * lerp(1.0, 0.66, saturate(depthR / 0.05)) * exp(-float3(0.75, 0.38, 0.45) * depthR)
                    + float3(0.008, 0.020, 0.015) * lightIn * depthR;
                body = lerp(body, wetBed, clearK);

                // Phản chiếu trời (probe, chặn theo SH của giờ hiện tại) + Fresnel Schlick F0 = 0,02: nhìn xiên thấy
                // trời, nhìn thẳng thấy đáy. Xa thì nhám hơn (gợn nhỏ hơn pixel).
                float3 R = reflect(-V, n);
                // Mắt sát mặt nước (đang bơi): sóng che nhau nên không thành dải gương trắng tới chân trời.
                float camK = smoothstep(0.03, 0.5, _WorldSpaceCameraPos.y - posWS.y);
                R.y = max(R.y, lerp(0.3, 0.015, camK));
                half rough = (half)(_Roughness + 0.12 * (1.0 - detailFade));
                half3 refl = TT_SkyReflection(R, rough);
                // Đêm (đèn chính là trăng, yếu): trần theo SH của probe vẫn sáng hơn cát bờ, hạ phản chiếu để nước tối hơn đất.
                float dayK = smoothstep(0.15, 0.8, dot(mainLight.color, half3(0.2126, 0.7152, 0.0722)));
                refl *= lerp(0.12, 1.0, dayK);
                float NdotV = saturate(dot(n, V));
                float fres = (0.02 + 0.98 * pow(1.0 - NdotV, 5.0)) * lerp(0.3, 1.0, camK);
                float3 col = lerp(body, refl, fres * lerp(1.0, 0.85, clearK));

                // Mặt trời/trăng trên nước: GGX có trần (không cháy trắng), tắt trong bóng nhà/đồi.
                float spec = TT_WaterSpecular(n, V, L, 0.07 + 0.10 * (1.0 - detailFade));
                col += mainLight.color * spec * sunShadow * lerp(0.25, 1.0, dayK);

                // Bọt bờ theo độ sâu: vệt đứt quãng, trôi theo dòng, mảnh dần ra chỗ sâu; vạch tiếp xúc mỏng sát bờ.
                float2 drift = flow * t * 0.8;
                float fn = TT_WaterNoiseD((posWS.xz - drift) * 1.3).x * 0.6 + TT_WaterNoiseD((posWS.xz - drift * 1.4) * 3.7 + 9.1).x * 0.4;
                float shore = 1.0 - saturate(depthV / max(_FoamWidth * lerp(1.0, 0.25, clearK), 0.05));
                float foam = saturate((shore * shore * shore * 1.2 - (1.0 - fn) * 1.25) * 3.0) * (1.0 - smoothstep(50.0, 180.0, dist));
                // Vạch tiếp xúc chỉ vài cm và đứt quãng: bờ thoải (khúc cạn) không thành mảng trắng.
                foam = max(foam, smoothstep(0.03, 0.0, depthV) * 0.3 * near * smoothstep(0.55, 0.8, fn));
                col = lerp(col, _FoamColor.rgb * lightIn * 0.8, foam * lerp(0.7, 0.18, clearK));

                // Mép rất nông: hoà dần vào bờ (không lộ đường cắt cứng giữa nước và đất).
                col = lerp(SampleSceneColor(uv), col, saturate(depthV / 0.06));

                col = TT_FogEnabled() ? TT_ApplyFog((half3)col, posWS) : MixFog(col, IN.fogCoord);
                return half4(col, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            // Dải đất ướt sẫm (không bóng) ngay trên mép nước: chỉ chỗ mặt phẳng nước nằm SAU đất (ZTest Greater).
            Name "WetShore"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Back
            ZWrite Off
            ZTest Greater
            Blend DstColor Zero

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "TenTidesWaterCommon.hlsl"
            #include "TenTidesWaterSurface.hlsl"

            float4 vert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 frag(float4 pos : SV_POSITION) : SV_Target
            {
                if (_TT_WaterWave.w < 0.5 || _WorldSpaceCameraPos.y < _TT_WaterWave.z) return 1.0;
                float2 uv = GetNormalizedScreenSpaceUV(pos);
                float3 p = ComputeWorldSpacePosition(uv, SampleSceneDepth(uv), UNITY_MATRIX_I_VP);
                float up = p.y - _TT_WaterWave.z;
                if (up > 0.45 || TT_WaterInfo(p.xz).r < -0.45) return 1.0;
                float edge = 0.18 + 0.22 * TT_WaterNoiseD(p.xz * 2.3).x;
                float wet = (1.0 - smoothstep(edge * 0.6, edge, up)) * (1.0 - smoothstep(35.0, 70.0, distance(p, _WorldSpaceCameraPos)));
                return half4(lerp(float3(1.0, 1.0, 1.0), float3(0.52, 0.50, 0.48), wet), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

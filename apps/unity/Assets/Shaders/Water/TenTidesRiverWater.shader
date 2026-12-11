// Nước sông/hồ/bờ biển của trận battle (B-VIS-2): biến thể nhỏ của TenTides/Naval/OceanWater. Khác bản hải chiến:
// sóng Gerstner nhỏ (bước sóng 1,4–6,5 m) chỉ tính pháp tuyến theo pixel (mặt nước là một tấm phẳng lớn), hướng và
// độ dập theo gió thời tiết (_GrassWind), màu theo độ sâu thật (depth texture: hấp thụ đỏ trước, tán xạ xanh),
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
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "IgnoreProjector" = "True" }

        Pass
        {
            Name "RiverForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite Off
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
            CBUFFER_END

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

            float2 RippleGrad(float2 p, float t)
            {
                float2 g = float2(0.0, 0.0);
                g.x += cos(p.x * 1.65 + p.y * 1.05 + t * 1.9) * 0.035;
                g.y += cos(p.y * 1.86 - p.x * 0.84 - t * 1.6) * 0.035;
                g.x += sin(p.x * 4.35 - p.y * 3.30 + t * 3.1) * 0.018;
                g.y += sin(p.y * 4.05 + p.x * 3.75 - t * 2.8) * 0.018;
                return g;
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

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;
                float3 posWS = IN.positionWS;
                float3 toCam = _WorldSpaceCameraPos - posWS;
                float dist = length(toCam);
                float3 V = toCam / max(dist, 1e-4);

                // Sóng nhỏ theo gió: biên độ cỏ 0,22 (trời quang) → hệ số 1; bão dập hơn. Xa thì lặng dần (chống răng cưa).
                float2 wdir = normalize(_GrassWind.xy + float2(1e-4, 0.0));
                float windK = saturate(_GrassWind.z / 0.22);
                float chop = _WaveScale * lerp(0.55, 1.0, windK) * (1.0 + 0.9 * saturate((_GrassWind.z - 0.22) / 0.7));
                float near = 1.0 - smoothstep(25.0, 220.0, dist);
                float3 tangent = float3(1.0, 0.0, 0.0);
                float3 binormal = float3(0.0, 0.0, 1.0);
                float s = chop * (0.25 + 0.75 * near);
                GerstnerSlope(posWS.xz, t, wdir, 0.075 * s, 6.5, tangent, binormal);
                GerstnerSlope(posWS.xz, t, Rotate(wdir, 0.6), 0.065 * s, 3.9, tangent, binormal);
                GerstnerSlope(posWS.xz, t, Rotate(wdir, -0.9), 0.055 * s * near, 2.3, tangent, binormal);
                GerstnerSlope(posWS.xz, t, Rotate(wdir, 1.7), 0.045 * s * near, 1.4, tangent, binormal);
                float3 n = normalize(cross(binormal, tangent));
                float2 rip = RippleGrad(posWS.xz, t) * near * chop;
                rip += TT_RainRipples(posWS.xz, t, _TT_RippleRain) * (1.0 - smoothstep(8.0, 45.0, dist)) * 1.6;
                n = normalize(float3(n.x + rip.x, n.y, n.z + rip.y));

                // Độ sâu thật dưới mặt nước (từ depth texture), rồi khúc xạ đáy theo pháp tuyến.
                float2 uv = IN.screenPos.xy / IN.screenPos.w;
                bool sky;
                float3 bed = SceneWorld(uv, sky);
                if (sky) bed = posWS - V * 400.0;
                float depthV = max(0.0, posWS.y - bed.y);

                float2 offset = n.xz * (_Refraction * 0.05 * saturate(depthV / 1.5)) / (1.0 + dist * 0.03);
                float2 uvR = uv + offset;
                bool skyR;
                float3 bedR = SceneWorld(uvR, skyR);
                if (skyR) bedR = posWS - V * 400.0;
                // Vật nổi trên mặt nước (bờ, người) không bị kéo vào khúc xạ.
                if (bedR.y > posWS.y + 0.02) { uvR = uv; bedR = bed; }
                float3 refr = SampleSceneColor(uvR);
                float pathLen = min(length(bedR - posWS), 300.0);
                float depthR = max(0.0, posWS.y - bedR.y);

                float4 shadowCoord = TransformWorldToShadowCoord(posWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 L = normalize(mainLight.direction);
                half3 ambient = SampleSH(half3(0.0, 1.0, 0.0));
                half3 lightIn = ambient + mainLight.color * (saturate(L.y) * 0.55 * lerp(0.4, 1.0, mainLight.shadowAttenuation));

                // Thân nước: ánh sáng đáy bị hấp thụ theo quãng đường (đỏ mất trước), cộng tán xạ trong nước.
                float3 trans = exp(-_Absorption.rgb * pathLen / max(_Clarity, 0.05));
                float scatter = 1.0 - exp(-pathLen * _ScatterDensity / max(_Clarity, 0.05));
                half3 scatterCol = lerp(_ShallowColor.rgb, _DeepColor.rgb, saturate(depthR / max(_DepthRange, 0.1)));
                float3 body = refr * trans + scatterCol * lightIn * scatter;

                // Phản chiếu bầu trời (probe trời của AtmosphereController) với Fresnel Schlick F0 = 0,02.
                float3 R = reflect(-V, n);
                R.y = max(R.y, 0.015);
                half3 refl = GlossyEnvironmentReflection(half3(R), half(_Roughness), half(1.0));
                float NdotV = saturate(dot(n, V));
                float fres = 0.02 + 0.98 * pow(1.0 - NdotV, 5.0);
                float3 col = lerp(body, refl, fres);

                // Lấp lánh nắng (tắt trong bóng nhà/đồi).
                float3 H = normalize(L + V);
                float nh = saturate(dot(n, H));
                float glint = (pow(nh, 900.0) * 3.0 + pow(nh, 120.0) * 0.25) * mainLight.shadowAttenuation;
                col += mainLight.color * glint * (0.35 + 0.65 * near);

                // Bọt bờ: dải trắng đứt quãng theo độ sâu, trôi theo gió; vạch tiếp xúc mỏng ngay mép.
                float2 drift = wdir * t * 0.18;
                float fn = TT_WetNoise(posWS.xz * 1.7 + drift) * 0.6 + TT_WetNoise(posWS.xz * 4.1 - drift * 1.7) * 0.4;
                float shore = 1.0 - saturate(depthV / max(_FoamWidth, 0.05));
                float foam = smoothstep(0.45, 0.85, shore * (0.55 + 0.9 * fn)) * (1.0 - smoothstep(60.0, 220.0, dist));
                foam = max(foam, smoothstep(0.1, 0.0, depthV) * 0.6 * near);
                col = lerp(col, _FoamColor.rgb * lightIn * 1.15, foam * 0.85);

                // Mép rất nông: hoà dần vào bờ (không lộ đường cắt cứng giữa nước và đất).
                col = lerp(SampleSceneColor(uv), col, saturate(depthV / 0.06));

                col = TT_FogEnabled() ? TT_ApplyFog((half3)col, posWS) : MixFog(col, IN.fogCoord);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

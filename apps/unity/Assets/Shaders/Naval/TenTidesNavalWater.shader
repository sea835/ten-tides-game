// Mặt biển hải chiến URP: một mesh lưới dồn đỉnh gần tâm, sóng Gerstner nhẹ trong vertex shader,
// bảng màu "war-drab" tối (xám đá / xanh quân sự trầm, sương chân trời, phản xạ Fresnel, lấp lánh mặt trời,
// bọt đầu sóng dịu, nhìn từ dưới nước khi lặn tàu ngầm).
// Wave L (vis-water-grass): phản chiếu lấy từ probe trời theo giờ (chặn theo SH, đêm tối) thay cho 2 màu trời cố định,
// thân nước nhân ánh sáng tới (không tự sáng ban đêm), gợn chi tiết nhiều tầng không lặp ô, specular GGX có trần,
// nước nông/bọt bờ quanh đảo theo depth texture, sương theo cùng hàm TenTidesFog.hlsl (AtmosphereFog).
Shader "TenTides/Naval/OceanWater"
{
    Properties
    {
        _DeepColor ("Deep Color", Color) = (0.015, 0.032, 0.042, 1)
        _MidColor ("Mid Color", Color) = (0.035, 0.062, 0.074, 1)
        _ShallowColor ("Shallow Color", Color) = (0.068, 0.102, 0.106, 1)
        _ScatterColor ("Subsurface Scatter", Color) = (0.055, 0.115, 0.110, 1)
        _SkyHorizon ("Sky Horizon (War-Drab)", Color) = (0.26, 0.29, 0.30, 1)
        _SkyZenith ("Sky Zenith", Color) = (0.11, 0.14, 0.17, 1)
        _FoamColor ("Foam Color", Color) = (0.62, 0.65, 0.64, 1)
        _WaveScale ("Wave Scale", Float) = 1.0
        _WaveFadeDist ("Wave Fade Distance (m)", Float) = 900.0
        _WaveTime ("Wave Time Override", Float) = -1.0
        _SeaLevel ("Sea Level (m)", Float) = 0.0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        LOD 100

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../Sky/TenTidesFog.hlsl"
            #include "../Weather/TenTidesWet.hlsl"
            #include "../Water/TenTidesWaterCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _MidColor;
                half4 _ShallowColor;
                half4 _ScatterColor;
                half4 _SkyHorizon;
                half4 _SkyZenith;
                half4 _FoamColor;
                float _WaveScale;
                float _WaveFadeDist;
                float _WaveTime;
                float _SeaLevel;
            CBUFFER_END

            // Gió thời tiết (AtmosphereController): xy = hướng, z = biên độ (0,22 trời quang … ~0,94 bão).
            float4 _GrassWind;

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float crest : TEXCOORD2;
                float fogCoord : TEXCOORD3;
            };

            // 4 tầng sóng Gerstner nhẹ (hướng web x bị lật dấu sang Unity -x, giữ đều nhịp).
            void EvalGerstnerWave(float2 xz, float t, float2 dir, float steep, float wavelength, float fade,
                                  inout float3 offset, inout float3 tangent, inout float3 binormal)
            {
                float2 d = normalize(dir);
                float k = 6.2831853 / wavelength;
                float c = sqrt(9.81 / k);
                float phase = dot(xz, d) * k - t * k * c;
                float s = steep * fade;
                float a = s / k;
                float sf = sin(phase);
                float cf = cos(phase);

                offset += float3(a * cf * d.x, a * sf, a * cf * d.y);
                tangent += float3(-s * sf * d.x * d.x, s * cf * d.x, -s * sf * d.x * d.y);
                binormal += float3(-s * sf * d.x * d.y, s * cf * d.y, -s * sf * d.y * d.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                posWS.y = _SeaLevel;

                float t = _WaveTime >= 0.0 ? _WaveTime : _Time.y;
                float camDist = length(posWS.xz - _WorldSpaceCameraPos.xz);
                float fade = _WaveScale * (1.0 - smoothstep(_WaveFadeDist * 0.4, _WaveFadeDist, camDist));

                float3 offset = float3(0.0, 0.0, 0.0);
                float3 tangent = float3(1.0, 0.0, 0.0);
                float3 binormal = float3(0.0, 0.0, 1.0);

                EvalGerstnerWave(posWS.xz, t, float2(-1.0, 0.30), 0.036, 52.0, fade, offset, tangent, binormal);
                EvalGerstnerWave(posWS.xz, t, float2(0.65, 1.00), 0.030, 31.0, fade, offset, tangent, binormal);
                EvalGerstnerWave(posWS.xz, t, float2(-0.85, -0.70), 0.025, 19.0, fade, offset, tangent, binormal);
                EvalGerstnerWave(posWS.xz, t, float2(0.20, -1.00), 0.020, 11.5, fade, offset, tangent, binormal);

                posWS += offset;
                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = normalize(cross(binormal, tangent));
                OUT.crest = saturate(offset.y * 2.2 + 0.35);
                OUT.fogCoord = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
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

            half4 frag(Varyings IN, half facing : VFACE) : SV_Target
            {
                float t = _WaveTime >= 0.0 ? _WaveTime : _Time.y;
                float3 posWS = IN.positionWS;
                float3 toCam = _WorldSpaceCameraPos - posWS;
                float dist = length(toCam);
                float3 viewDir = toCam / max(dist, 1e-4);

                // Gợn chi tiết 2 lớp nhiễu có đạo hàm (3 tầng mỗi lớp, xoay từng tầng: không lặp ô), trôi theo gió.
                float2 wdir = normalize(_GrassWind.xy + float2(1e-4, 0.0));
                float windK = saturate(_GrassWind.z / 0.22);
                float detailFade = 1.0 - smoothstep(45.0, 260.0, dist);
                float2 slope = TT_WaterDetailSlope(posWS.xz, wdir * t * 0.9, 7.5, 0.12 * lerp(0.7, 1.3, saturate(windK - 0.5)));
                slope += TT_WaterDetailSlope(posWS.xz, -wdir.yx * t * 0.45, 1.7, 0.06) * detailFade;
                slope *= 0.35 + 0.65 * detailFade;
                slope += TT_RainRipples(posWS.xz, t, _TT_RippleRain) * (1.0 - smoothstep(8.0, 45.0, dist));
                float3 n = normalize(float3(IN.normalWS.x - slope.x, IN.normalWS.y, IN.normalWS.z - slope.y));
                if (facing < 0.0) n = -n;

                Light mainLight = GetMainLight();
                float3 sunDir = normalize(mainLight.direction);
                float3 sunCol = mainLight.color;
                // Ánh sáng tới mặt nước: nền SH (theo giờ) + nắng/trăng. Mọi màu thân nước nhân với nó: ban đêm tối, không tự sáng.
                half3 ambient = SampleSH(half3(0.0, 1.0, 0.0));
                float3 lightIn = ambient + sunCol * (saturate(sunDir.y) * 0.6);

                // Thân nước war-drab: sâu tối, sườn sóng sáng hơn; tán xạ khi ngược sáng.
                float3 body = lerp(_DeepColor.rgb, _MidColor.rgb, saturate(IN.crest * 0.85)) * lightIn;
                float backlit = pow(saturate(dot(viewDir, -float3(sunDir.x, 0.0, sunDir.z))), 3.0);
                body += _ScatterColor.rgb * IN.crest * (0.25 + 0.75 * backlit) * lightIn;

                // Gần đảo/bờ: nước nông sáng và trong hơn theo độ sâu thật (depth texture), có bọt bờ đứt quãng.
                float2 uv = GetNormalizedScreenSpaceUV(IN.positionCS);
                bool sky;
                float3 bed = SceneWorld(uv, sky);
                float depthV = sky ? 1000.0 : max(0.0, posWS.y - bed.y);
                float shallow = 1.0 - saturate(depthV / 6.0);
                body = lerp(body, _ShallowColor.rgb * lightIn * 1.6, shallow * shallow * 0.8);

                // Phản chiếu trời từ probe (chặn theo SH của giờ hiện tại), pha chút sắc war-drab; Fresnel Schlick F0 0,02.
                float cosT = saturate(dot(n, viewDir));
                float fres = 0.02 + 0.98 * pow(1.0 - cosT, 5.0);
                float3 reflDir = reflect(-viewDir, n);
                reflDir.y = max(reflDir.y, 0.015);
                half3 sky0 = TT_SkyReflection(reflDir, (half)(0.06 + 0.14 * (1.0 - detailFade)));
                float skyL = dot(float3(sky0), float3(0.2126, 0.7152, 0.0722));
                float drabL = dot(_SkyHorizon.rgb, float3(0.2126, 0.7152, 0.0722));
                float3 skyCol = lerp(float3(sky0), _SkyHorizon.rgb * (skyL / max(drabL, 1e-3)), 0.35);

                float3 col = lerp(body, skyCol, saturate(fres));

                // Mặt trời/trăng: GGX có trần (không cháy trắng).
                float spec = TT_WaterSpecular(n, viewDir, sunDir, 0.08 + 0.12 * (1.0 - detailFade));
                col += sunCol * spec;

                // Bọt đầu sóng + bọt bờ đảo (đứt quãng theo nhiễu), lit theo ánh sáng tới.
                float fn = TT_WaterNoiseD(posWS.xz * 0.35 + wdir * t * 0.3).x * 0.6 + TT_WaterNoiseD(posWS.xz * 1.3 - wdir * t * 0.5).x * 0.4;
                float foam = smoothstep(0.70, 0.95, IN.crest) * smoothstep(0.45, 0.8, fn) * 0.30 * detailFade;
                float shore = 1.0 - saturate(depthV / 0.8);
                foam = max(foam, saturate((shore * shore * shore * 1.2 - (1.0 - fn) * 1.25) * 3.0) * 0.7);
                col = lerp(col, _FoamColor.rgb * lightIn * 0.8, foam);

                // Mặt dưới nước khi lặn tàu ngầm (cửa sổ Snell).
                if (facing < 0.0)
                {
                    float up = saturate(-viewDir.y);
                    float snell = smoothstep(0.55, 0.82, up);
                    float3 underCol = lerp(_DeepColor.rgb * 0.8, _ShallowColor.rgb * 1.1, up) * lightIn;
                    underCol = lerp(underCol, _SkyHorizon.rgb * 0.85 * lightIn, snell);
                    underCol = MixFog(underCol, IN.fogCoord);
                    return half4(underCol, 0.92);
                }

                float edgeDist = max(abs(posWS.x), abs(posWS.z));
                float alpha = lerp(0.94, 1.0, smoothstep(120.0, 600.0, dist));
                alpha = max(alpha, smoothstep(0.0, 200.0, edgeDist));
                // Mép bờ rất nông: hoà dần vào cát.
                alpha *= saturate(depthV / 0.08);

                col = TT_FogEnabled() ? TT_ApplyFog((half3)col, posWS) : MixFog(col, IN.fogCoord);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}

// Mặt biển hải chiến URP: một mesh lưới dồn đỉnh gần tâm, sóng Gerstner nhẹ trong vertex shader,
// bảng màu "war-drab" tối (xám đá / xanh quân sự trầm, sương chân trời, phản xạ Fresnel, lấp lánh mặt trời,
// bọt đầu sóng dịu, nhìn từ dưới nước khi lặn tàu ngầm).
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

            float2 RippleGrad(float2 p, float t)
            {
                float2 g = float2(0.0, 0.0);
                g.x += cos(p.x * 0.55 + p.y * 0.35 + t * 1.15) * 0.055;
                g.y += cos(p.y * 0.62 - p.x * 0.28 - t * 0.95) * 0.055;
                g.x += sin(p.x * 1.45 - p.y * 1.10 + t * 1.80) * 0.032;
                g.y += sin(p.y * 1.35 + p.x * 1.25 - t * 1.65) * 0.032;
                return g;
            }

            half4 frag(Varyings IN, half facing : VFACE) : SV_Target
            {
                float t = _WaveTime >= 0.0 ? _WaveTime : _Time.y;
                float3 toCam = _WorldSpaceCameraPos - IN.positionWS;
                float dist = length(toCam);
                float3 viewDir = toCam / max(dist, 1e-4);

                float detailFade = 1.0 - smoothstep(45.0, 260.0, dist);
                float2 rip = RippleGrad(IN.positionWS.xz, t) * (0.25 + 0.75 * detailFade);

                float3 n = normalize(float3(IN.normalWS.x + rip.x, IN.normalWS.y, IN.normalWS.z + rip.y));
                if (facing < 0.0) n = -n;

                Light mainLight = GetMainLight();
                float3 sunDir = normalize(mainLight.direction);
                float3 sunCol = mainLight.color;

                // Màu thân nước war-drab tối, hơi sáng hơn ở sườn sóng.
                float3 body = lerp(_DeepColor.rgb, _MidColor.rgb, saturate(IN.crest * 0.85));
                float backlit = pow(saturate(dot(viewDir, -float3(sunDir.x, 0.0, sunDir.z))), 3.0);
                body += _ScatterColor.rgb * IN.crest * (0.25 + 0.75 * backlit);

                // Phản xạ Fresnel bầu trời u ám war-drab.
                float cosT = saturate(dot(n, viewDir));
                float fres = 0.02 + 0.98 * pow(1.0 - cosT, 5.0);
                float3 reflDir = reflect(-viewDir, n);
                float skyH = saturate(reflDir.y);
                float3 skyCol = lerp(_SkyHorizon.rgb, _SkyZenith.rgb, pow(skyH, 0.55));
                float sunHalo = pow(saturate(dot(reflDir, sunDir)), 24.0) * 0.25;
                skyCol += sunCol * sunHalo;

                float3 col = lerp(body, skyCol, saturate(fres * 1.05));

                // Lấp lánh nắng dịu trên gợn sóng.
                float3 halfVec = normalize(sunDir + viewDir);
                float nh = saturate(dot(n, halfVec));
                float glint = pow(nh, 600.0) * 1.8 + pow(nh, 96.0) * 0.18;
                col += sunCol * glint * detailFade;

                // Bọt đầu sóng rất nhẹ (war-drab).
                float foamNoise = 0.5 + 0.5 * sin(IN.positionWS.x * 0.43 + IN.positionWS.z * 0.37 + t * 0.9);
                float foam = smoothstep(0.72, 0.96, IN.crest) * smoothstep(0.35, 0.75, foamNoise) * 0.28 * detailFade;
                col = lerp(col, _FoamColor.rgb, foam);

                // Mặt dưới nước khi lặn tàu ngầm (cửa sổ Snell).
                if (facing < 0.0)
                {
                    float up = saturate(-viewDir.y);
                    float snell = smoothstep(0.55, 0.82, up);
                    float3 underCol = lerp(_DeepColor.rgb * 0.8, _ShallowColor.rgb * 1.1, up);
                    underCol = lerp(underCol, _SkyHorizon.rgb * 0.85, snell);
                    underCol = MixFog(underCol, IN.fogCoord);
                    return half4(underCol, 0.92);
                }

                float edgeDist = max(abs(IN.positionWS.x), abs(IN.positionWS.z));
                float alpha = lerp(0.94, 1.0, smoothstep(120.0, 600.0, dist));
                alpha = max(alpha, smoothstep(0.0, 200.0, edgeDist));

                col = MixFog(col, IN.fogCoord);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}

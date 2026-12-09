Shader "TenTides/Sky"
{
    Properties
    {
        _TopColor ("Top Color", Color) = (0.16, 0.27, 0.41, 1)
        _HorizonColor ("Horizon Color", Color) = (0.58, 0.64, 0.66, 1)
        _GroundColor ("Ground Color", Color) = (0.53, 0.36, 0.15, 1)
        _SunColor ("Sun Color", Color) = (1, 0.91, 0.74, 1)
        _SunDir ("Sun Direction", Vector) = (0.2, 0.85, -0.35, 0)
        _MoonDir ("Moon Direction", Vector) = (0.52, 0.78, 0.35, 0)
        _Night ("Night Factor", Range(0, 1)) = 0
        _Cloud ("Cloud Coverage", Range(0, 1)) = 0.15
        _Storm ("Storm Factor", Range(0, 1)) = 0
        _Flash ("Lightning Flash", Range(0, 1)) = 0
        _CloudDrift ("Cloud Drift", Float) = 0
        _SunDiskIntensity ("Sun Disk Intensity", Float) = 5.0
        _SunGlow ("Golden Hour Glow", Range(0, 1)) = 0
        _GlowColor ("Golden Hour Glow Color", Color) = (1, 0.48, 0.24, 1)
        _AntiColor ("Anti-Solar Band Color", Color) = (0.72, 0.48, 0.63, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off

        Pass
        {
            Name "SkyPass"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half4 _SunColor;
                float4 _SunDir;
                float4 _MoonDir;
                half _Night;
                half _Cloud;
                half _Storm;
                half _Flash;
                float _CloudDrift;
                half _SunDiskIntensity;
                half _SunGlow;
                half4 _GlowColor;
                half4 _AntiColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirOS : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.dirOS = input.positionOS.xyz;
                return output;
            }

            float Hash31(float3 p0)
            {
                float3 p = frac(p0 * 0.3183099 + 0.1) * 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Hash21(float2 p)
            {
                float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float ValueNoise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float2 NextOctave(float2 p)
            {
                float2 r = float2(p.x * 0.8 + p.y * 0.6, -p.x * 0.6 + p.y * 0.8);
                return r * 2.03 + 11.7;
            }

            float Fbm3(float2 p, out float2 nextP, out float nextAmp)
            {
                float sum = 0.0;
                float amp = 0.5;
                [unroll]
                for (int i = 0; i < 3; i++)
                {
                    sum += ValueNoise2D(p) * amp;
                    p = NextOctave(p);
                    amp *= 0.5;
                }
                nextP = p;
                nextAmp = amp;
                return sum;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 d = normalize(input.dirOS);
                float h = d.y;
                half day = 1.0h - _Night;

                half3 topCol = _TopColor.rgb;
                half3 horizonCol = _HorizonColor.rgb;
                half3 groundCol = _GroundColor.rgb;

                // Bầu trời: đỉnh đậm, chân trời sáng mỏng; dưới chân trời chuyển êm về màu mặt biển/đất.
                half horizonGlow = pow(1.0h - saturate((half)h), 5.0h);
                half3 col = lerp(topCol, horizonCol, horizonGlow);
                col = lerp(col, topCol, saturate((half)h - 0.35h) * 0.4h);

                if (h < 0.0)
                {
                    half belowMist = saturate((half)(-h) * 4.0h);
                    half belowGround = smoothstep(-0.04h, -0.35h, (half)h);
                    half3 lower = lerp(horizonCol * 0.82h, groundCol * 0.55h, belowGround);
                    col = lerp(col, lower, belowMist);
                }

                float3 sunDir = normalize(_SunDir.xyz);
                float3 moonDir = normalize(_MoonDir.xyz);

                // Quầng tán xạ Mie & đĩa mặt trời.
                float s = max(dot(d, sunDir), 0.0);
                half disk = (half)smoothstep(0.99945, 0.99978, s);
                half mie = (half)(pow(s, 8.0) * 0.35 + pow(s, 64.0) * 0.65 + pow(s, 2.0) * 0.08 * horizonGlow);
                col += _SunColor.rgb * mie * day * (1.0h - _Cloud * 0.5h);

                // Bình minh/hoàng hôn (B-VIS-6): quầng ấm rộng quanh mặt trời sát chân trời, và dải hồng tím phía đối diện.
                half glowBand = pow(1.0h - saturate((half)h), 2.5h);
                half lobe = (half)(pow(s, 3.0) * 0.9 + pow(s, 1.4) * 0.25);
                col += _GlowColor.rgb * lobe * glowBand * _SunGlow * (1.0h - _Cloud * 0.4h);
                float3 sunFlat = float3(sunDir.x, 0.0, sunDir.z);
                float3 dFlat = float3(d.x, 0.0, d.z);
                half anti = (half)max(dot(normalize(dFlat + float3(1e-5, 0, 0)), -normalize(sunFlat + float3(1e-5, 0, 0))), 0.0);
                half antiBand = pow(1.0h - saturate((half)h * 2.5h), 2.0h);
                col += _AntiColor.rgb * anti * anti * glowBand * antiBand * _SunGlow * 0.3h;

                // Mặt trăng & sao ban đêm (chỉ trên đường chân trời).
                half3 moonAndStars = 0.0h;
                if (_Night > 0.001h && h > 0.0)
                {
                    float m = max(dot(d, moonDir), 0.0);
                    half moonMask = (half)(smoothstep(0.9993, 0.9996, m) * 2.5 + pow(m, 80.0) * 0.25 + pow(m, 8.0) * 0.05);
                    moonAndStars += half3(0.85h, 0.90h, 1.0h) * moonMask * _Night;

                    float3 cell = d * 160.0;
                    float3 id = floor(cell);
                    float nStar = Hash31(id);
                    float starPoint = 1.0 - smoothstep(0.0, 0.32, length(frac(cell) - 0.5));
                    float twinkle = sin(_Time.y * 2.5 + nStar * 60.0) * 0.35 + 0.65;
                    float starVis = step(0.992, nStar) * starPoint * twinkle * smoothstep(0.02, 0.28, h);
                    moonAndStars += (half)(starVis * 1.35 * _Night);
                }

                // Mây 2D cuộn theo gió (bỏ qua nửa dưới chân trời).
                half density = 0.0h;
                half3 cloudCol = 0.0h;
                if (h > 0.001)
                {
                    float2 cloudUV = d.xz / (h + 0.14) * 1.35 + float2(_CloudDrift, _CloudDrift * 0.35);
                    float2 qa;
                    float amp;
                    float nLow = Fbm3(cloudUV, qa, amp);
                    float n = nLow + ValueNoise2D(qa) * amp + ValueNoise2D(NextOctave(qa)) * (amp * 0.5);

                    float cover = lerp(0.68, 0.26, (float)_Cloud);
                    float edge = cover + 0.28 - (float)_Cloud * 0.10;
                    density = (half)smoothstep(cover, edge, n);

                    float2 sunStep = normalize(sunDir.xz + float2(1e-4, 1e-4)) * 0.18;
                    float2 dummyP;
                    float dummyA;
                    float nSun = Fbm3(cloudUV + sunStep, dummyP, dummyA);
                    half lit = saturate((half)((nLow - nSun) * 4.0 + 0.55));

                    half3 shadowCol = lerp(half3(0.52h, 0.58h, 0.66h), half3(0.28h, 0.31h, 0.36h), _Storm);
                    half3 litCol = lerp(half3(1.0h, 1.0h, 1.0h), _SunColor.rgb, 0.35h) * (1.0h - _Storm * 0.45h);
                    cloudCol = lerp(shadowCol, litCol, lit * (1.0h - density * 0.35h));
                    cloudCol *= lerp(half3(1.0h, 1.0h, 1.0h), horizonCol * 1.2h + 0.2h, 0.35h);
                    cloudCol += _SunColor.rgb * (half)pow(s, 6.0) * (1.0h - density) * 1.15h * day;
                    // Đáy mây đỏ cam hắt từ mặt trời thấp.
                    cloudCol += _GlowColor.rgb * _SunGlow * (half)(0.15 + pow(s, 2.5) * 0.9) * saturate(1.0h - (half)h * 1.8h);
                    cloudCol *= 0.08h + day * 0.92h;
                    cloudCol = lerp(cloudCol, half3(0.76h, 0.82h, 0.94h), _Flash * 0.52h);

                    density *= (half)smoothstep(0.0, 0.16, h) * 0.97h;
                }

                col += (_SunColor.rgb * disk * _SunDiskIntensity * day + moonAndStars) * (1.0h - density);
                col += half3(0.45h, 0.55h, 0.78h) * _Flash * 0.18h * saturate((half)h * 2.0h + 0.2h);
                col = lerp(col, cloudCol, density);

                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }

    Fallback Off
}

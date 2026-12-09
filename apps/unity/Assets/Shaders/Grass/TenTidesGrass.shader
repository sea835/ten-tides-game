// Thảm cỏ: mỗi instance (SV_InstanceID) là một khóm cỏ, vị trí tính trên GPU trong ô lặp quanh camera (không có bộ đệm
// điểm, không cấp phát). Độ cao và mật độ đọc từ hai ảnh nướng một lần mỗi bản đồ (GrassField.Build). Gió theo thời gian,
// lính/xe làm cỏ rạp (_GrassTrample). Mờ dần ở mép vòng bằng dither (IGN) để không lộ đường ô.
Shader "TenTides/Grass/Blades"
{
    Properties
    {
        _LushColor ("Lush Colour", Color) = (0.29, 0.42, 0.17, 1)
        _DryColor ("Dry Colour", Color) = (0.52, 0.47, 0.27, 1)
        _GrassHeight ("Height map (internal)", 2D) = "black" {}
        _GrassMask ("Mask R=density G=dry (internal)", 2D) = "black" {}
        _GrassGroundColor ("Ground colour sRGB (internal)", 2D) = "white" {}
        _GrassOrigin ("Terrain origin xz, size xz (internal)", Vector) = (0, 0, 1, 1)
        _RingTile ("Ring tile (internal)", Float) = 44
        _RingGrid ("Ring grid (internal)", Float) = 233
        _RingFade ("Ring fade inFrom inTo outFrom outTo (internal)", Vector) = (-2, -1, 18, 22)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        LOD 100

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_GrassHeight);      SAMPLER(sampler_GrassHeight);
            TEXTURE2D(_GrassMask);        SAMPLER(sampler_GrassMask);
            TEXTURE2D(_GrassGroundColor); SAMPLER(sampler_GrassGroundColor);

            CBUFFER_START(UnityPerMaterial)
                half4 _LushColor;
                half4 _DryColor;
                float4 _GrassOrigin;
                float _RingTile;
                float _RingGrid;
                float4 _RingFade;
                float4 _GrassCam;
            CBUFFER_END

            // Gió (xy = hướng, z = biên độ, w = độ giật 0–1; AtmosphereController/WindMath), điểm rạp cỏ, tuyết đọng
            // và độ ướt toàn cục.
            float4 _GrassWind;
            float _SnowCover;
            float _TT_Wetness;
            float4 _GrassTrample[64];
            int _GrassTrampleCount;

            struct Attributes
            {
                float3 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 albedo : TEXCOORD2;
                float fade : TEXCOORD3;
                float t : TEXCOORD4;
                float fogCoord : TEXCOORD5;
            };

            uint HashU(uint x)
            {
                x ^= x >> 16;
                x *= 0x7feb352du;
                x ^= x >> 15;
                x *= 0x846ca68bu;
                x ^= x >> 16;
                return x;
            }

            float Hash01(uint x)
            {
                return HashU(x) * (1.0 / 4294967296.0);
            }

            float Smooth01(float a, float b, float x)
            {
                float t = saturate((x - a) / max(b - a, 1e-4));
                return t * t * (3.0 - 2.0 * t);
            }

            Varyings vert(Attributes IN, uint instanceID : SV_InstanceID)
            {
                Varyings OUT = (Varyings)0;
                uint id = instanceID;

                // Lưới G×G trong ô T×T: điểm (gx, gz) + độ lệch ngẫu nhiên cố định theo id.
                uint grid = (uint)_RingGrid;
                uint gx = id % grid;
                uint gz = id / grid;
                float2 jit = float2(Hash01(id * 2u + 1u), Hash01(id * 2u + 2u));
                float2 cell = (float2(gx, gz) + jit) / _RingGrid;
                float2 basePos = cell * _RingTile;

                // Chọn bản sao của ô gần camera nhất: vị trí cố định trong thế giới, không nhảy khi camera đi.
                float2 cam = _GrassCam.xy;
                float2 rel = (frac((basePos - cam) / _RingTile + 0.5) - 0.5) * _RingTile;
                float2 xz = cam + rel;
                float dist = length(rel);

                float fade = Smooth01(_RingFade.x, _RingFade.y, dist) * (1.0 - Smooth01(_RingFade.z, _RingFade.w, dist));

                float2 uvT = (xz - _GrassOrigin.xy) / _GrassOrigin.zw;
                bool inside = all(uvT >= 0.0) && all(uvT <= 1.0);
                float4 mask = SAMPLE_TEXTURE2D_LOD(_GrassMask, sampler_GrassMask, uvT, 0);
                float gY = SAMPLE_TEXTURE2D_LOD(_GrassHeight, sampler_GrassHeight, uvT, 0).r;
                half3 groundCol = SAMPLE_TEXTURE2D_LOD(_GrassGroundColor, sampler_GrassGroundColor, uvT, 0).rgb;

                bool keep = inside && fade > 0.001 && Hash01(id * 3u + 7u) < mask.r;
                if (!keep)
                {
                    OUT.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                    return OUT;
                }

                float h1 = Hash01(id * 5u + 11u);
                float h2 = Hash01(id * 7u + 13u);
                float h3 = Hash01(id * 11u + 17u);
                float h4 = Hash01(id * 13u + 19u);
                float dry = mask.g;

                float height = (0.24 + 0.42 * h1 * h1) * lerp(1.0, 0.68, dry);
                float ang = h2 * 6.2831853;
                float2 dir = float2(cos(ang), sin(ang));
                float2 perp = float2(-dir.y, dir.x);
                float halfW = 0.020 + 0.013 * h3;
                float lean = (0.12 + 0.28 * h4) * height;

                float t = IN.positionOS.y;
                float width = IN.positionOS.x * 2.0 * halfW * (1.0 - pow(t, 1.25) * 0.92);

                // Gió mượt nhiều lớp sóng lướt qua bãi cỏ (cộng pha theo lá để chuyển động tự nhiên).
                float windT = _Time.y * 1.45;
                float wave1 = sin(windT + xz.x * 0.16 + xz.y * 0.11);
                float wave2 = sin(windT * 1.9 - xz.x * 0.27 + xz.y * 0.34);
                float gust = 0.35 + 0.48 * wave1 + 0.18 * wave2;
                // Cơn giật chạy theo hướng gió thành dải sóng trên bãi cỏ (tần số cố định, chỉ biên độ theo độ giật,
                // để đổi thời tiết không làm pha nhảy).
                float along = dot(xz, _GrassWind.xy);
                float front = sin(along * 0.085 - _Time.y * 0.9) * 0.6 + sin(along * 0.031 - _Time.y * 0.43 + xz.x * 0.02) * 0.4;
                gust += _GrassWind.w * 1.1 * max(0.0, front) * max(0.0, front);
                // Lá run nhanh khi gió mạnh (chủ yếu ngang hướng gió).
                float2 flutter = float2(-_GrassWind.y, _GrassWind.x) * sin(_Time.y * 7.3 + h3 * 31.0) * 0.12 * _GrassWind.w;
                float2 sway = (_GrassWind.xy * gust + flutter) * _GrassWind.z * (2.2 + 0.6 * h2);

                // Người và xe: cỏ bị đẩy ra theo hướng xa tâm và rạp xuống theo độ gần.
                float2 push = 0;
                float flatten = 0;
                for (int i = 0; i < _GrassTrampleCount; i++)
                {
                    float4 tr = _GrassTrample[i];
                    float2 d = xz - tr.xz;
                    float r = max(tr.w, 1e-3);
                    float dd = dot(d, d);
                    if (dd < r * r)
                    {
                        float f = 1.0 - sqrt(dd) / r;
                        push += normalize(d + 1e-4) * f;
                        flatten = max(flatten, f);
                    }
                }

                float bend = t * t * (0.75 + 0.25 * t);
                float2 xzPos = xz + perp * width + dir * lean * bend + (sway + push * 0.55 * height) * bend * height;
                float yPos = gY - 0.02 + height * (1.0 - 0.7 * flatten) * t;
                float3 pos = float3(xzPos.x, yPos, xzPos.y);

                OUT.positionWS = pos;
                OUT.positionCS = TransformWorldToHClip(pos);
                OUT.normalWS = normalize(float3(dir.x * 0.22, 1.0, dir.y * 0.22));
                float shade = 0.85 + 0.30 * h2;
                half3 biomeCol = lerp(_LushColor.rgb, _DryColor.rgb, dry);
                half3 hueTint = lerp(half3(0.92, 1.04, 0.86), half3(1.16, 1.06, 0.78), smoothstep(0.55, 1.0, h4));
                half3 bladeBase = lerp(groundCol, biomeCol, 0.42 - 0.18 * dry) * hueTint * shade;
                half3 rootCol = lerp(groundCol * 0.94, bladeBase * 0.84, 0.35);
                half3 tipCol = bladeBase * 1.24 + half3(0.02, 0.025, 0.004) * (1.0 - dry);
                half3 bladeCol = lerp(rootCol, tipCol, pow(t, 0.75));
                if (_SnowCover > 0.001)
                {
                    half frost = saturate(_SnowCover * (0.72h + 0.28h * t));
                    bladeCol = lerp(bladeCol, half3(0.84h, 0.89h, 0.95h), frost);
                }
                // Cỏ ướt sẫm màu hơn (nước bám lá).
                bladeCol *= 1.0 - 0.2 * saturate(_TT_Wetness);
                OUT.albedo = bladeCol;
                OUT.fade = fade;
                OUT.t = t;
                OUT.fogCoord = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Dither theo mép vòng: IGN (Jimenez 2014) cho mờ dần không lộ ô.
                float ign = frac(52.9829189 * frac(dot(IN.positionCS.xy, float2(0.06711056, 0.00583715))));
                clip(IN.fade - ign);

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 n = normalize(IN.normalWS);
                float ndl = saturate((dot(n, mainLight.direction) + 0.60) / 1.60);
                float shadow = lerp(0.42, 1.0, mainLight.shadowAttenuation);
                float ao = lerp(0.84, 1.0, IN.t);
                float3 lit = IN.albedo * (SampleSH(n) * ao + mainLight.color * (ndl * shadow + 0.08 * lerp(0.5, 1.0, shadow)));

                // Cỏ mỏng: ánh sáng xuyên qua khi nhìn ngược nắng.
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float back = pow(saturate(dot(V, -mainLight.direction)), 3.0);
                lit += IN.albedo * mainLight.color * (0.42 * back * IN.t * lerp(0.35, 1.0, mainLight.shadowAttenuation));

                // Lá ướt: ánh nắng phản chiếu bóng nhẹ trên ngọn cỏ.
                if (_TT_Wetness > 0.01)
                {
                    float3 H = normalize(V + mainLight.direction);
                    float spec = pow(saturate(dot(n, H)), 48.0) * 0.6 * saturate(_TT_Wetness) * IN.t;
                    lit += mainLight.color * spec * mainLight.shadowAttenuation;
                }

                lit = MixFog(lit, IN.fogCoord);
                return half4(lit, 1);
            }
            ENDHLSL
        }
    }
}

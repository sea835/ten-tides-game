// Cây, cỏ cao và đồ vặt vẽ bằng GPU instancing (Graphics.RenderMeshInstanced) trong URP.
// Gió: vertex colour alpha là trọng số (0 = đứng yên như thân cây, 1 = ngọn lay nhiều nhất).
// Màu: _BaseColor × vân (_MainTex) × vertex rgb × biến thiên nhẹ theo từng instance (băm từ gốc).
// Vỏ cây: _BarkMapping = 1 đổi UV theo mét (v = độ cao thật của instance), có bump theo đạo hàm và AO từ _ARM.
// Lá: _Cutoff > 0 cắt alpha (atlas lá), _Translucency cho ánh sáng xuyên lá. Hai mặt.
Shader "TenTides/Vegetation/Instanced"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _Variation ("Per-instance Variation", Range(0, 1)) = 0.2
        _WindStrength ("Wind Strength (m)", Float) = 0.3
        _WindSpeed ("Wind Speed", Float) = 1.2
        _MainTex ("Albedo (alpha = cutout)", 2D) = "white" {}
        _BumpMap ("Normal (tangent, OpenGL)", 2D) = "bump" {}
        _ARM ("AO (R)", 2D) = "white" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 1
        _Cutoff ("Alpha Cutoff (0 = off)", Range(0, 1)) = 0
        _Translucency ("Translucency", Range(0, 1)) = 0
        _BarkMapping ("Bark UV in metres (1 = on)", Float) = 0
        _UVTile ("Tile per metre (bark)", Float) = 0.5
        _ShadowStrength ("Shadow Receive Strength", Range(0, 1)) = 1
        _Foliage ("Foliage Outward Normal (1 = on)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        LOD 100

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_MainTex);    SAMPLER(sampler_MainTex);
        TEXTURE2D(_BumpMap);    SAMPLER(sampler_BumpMap);
        TEXTURE2D(_ARM);        SAMPLER(sampler_ARM);

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Variation;
            float _WindStrength;
            float _WindSpeed;
            float4 _MainTex_ST;
            half _BumpScale;
            half _Cutoff;
            half _Translucency;
            float _BarkMapping;
            float _UVTile;
            half _ShadowStrength;
            float _Foliage;
        CBUFFER_END

        // Gió toàn cục do AtmosphereController đặt (A-ENV): xy = vận tốc gió (m/s) trên mặt phẳng x-z Unity, z = tốc độ, w = hệ số giật.
        // Ngoài CBUFFER vật liệu nên không phá SRP Batcher. Chưa ai đặt (xy = 0) thì quay về hướng cũ (+x, +0,5 z).
        float4 _TT_Wind;

        // Hướng lắc, độ dài 1,118 như hướng cố định cũ (1; 0,5) nên biên độ lắc không đổi.
        float2 TT_WindDir()
        {
            float len = length(_TT_Wind.xy);
            float2 dir = len > 1e-3 ? _TT_Wind.xy / len : float2(0.8944272, 0.4472136);
            return dir * 1.118034;
        }

        // Vị trí thế giới của đỉnh sau gió. Dùng chung cho ForwardLit và hai pass depth để depth khớp hình vẽ.
        float3 TT_SwayPositionWS(float3 positionOS, float4 vertexColor)
        {
            float3 origin = float3(UNITY_MATRIX_M[0].w, UNITY_MATRIX_M[1].w, UNITY_MATRIX_M[2].w);
            float3 posWS = TransformObjectToWorld(positionOS);
            float phase = _Time.y * _WindSpeed + origin.x * 0.37 + origin.z * 0.23;
            float gust = sin(phase) + 0.5 * sin(phase * 2.3 + posWS.y * 0.7);
            float sway = vertexColor.a * _WindStrength * gust;
            posWS.xz += sway * TT_WindDir();
            return posWS;
        }

        // UV vật liệu (bark mapping theo mét). Dùng chung để alpha clip của pass depth khớp ForwardLit.
        float2 TT_MaterialUV(float2 uv, float4 positionOS)
        {
            if (_BarkMapping > 0.5)
            {
                float heightM = length(float3(UNITY_MATRIX_M[0][1], UNITY_MATRIX_M[1][1], UNITY_MATRIX_M[2][1]));
                uv = float2(uv.x * 2.0, positionOS.y * heightM) * _UVTile;
            }
            return TRANSFORM_TEX(uv, _MainTex);
        }

        // Cắt alpha đúng như ForwardLit (_Cutoff > 0).
        void TT_AlphaClip(float2 uv)
        {
            if (_Cutoff > 0) clip(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).a - _Cutoff);
        }

        // Pass DepthOnly/DepthNormals (URP): cùng đỉnh, cùng cắt alpha với ForwardLit. Lá thì pháp tuyến hình học (không bump).
        struct TTDepthAttributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 color : COLOR;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct TTDepthVaryings
        {
            float4 positionCS : SV_POSITION;
            float3 normalWS : TEXCOORD0;
            float2 uv : TEXCOORD1;
        };

        TTDepthVaryings TTDepthVert(TTDepthAttributes IN)
        {
            UNITY_SETUP_INSTANCE_ID(IN);
            TTDepthVaryings OUT;
            OUT.positionCS = TransformWorldToHClip(TT_SwayPositionWS(IN.positionOS.xyz, IN.color));
            OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
            OUT.uv = TT_MaterialUV(IN.uv, IN.positionOS);
            return OUT;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 color : COLOR;
                float variation : TEXCOORD2;
                float fogCoord : TEXCOORD3;
                float2 uv : TEXCOORD4;
            };

            float Hash01(float2 p)
            {
                return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453);
            }

            Varyings vert(Attributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                Varyings OUT;

                float3 origin = float3(UNITY_MATRIX_M[0].w, UNITY_MATRIX_M[1].w, UNITY_MATRIX_M[2].w);
                float3 posWS = TT_SwayPositionWS(IN.positionOS.xyz, IN.color);

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.color = IN.color;
                OUT.variation = Hash01(origin.xz);
                OUT.fogCoord = ComputeFogFactor(OUT.positionCS.z);

                OUT.uv = TT_MaterialUV(IN.uv, IN.positionOS);
                return OUT;
            }

            // Bump không cần tangent: suy TBN từ đạo hàm màn hình (Mikkelsen, "Bump Mapping Unparametrized Surfaces").
            float3 PerturbNormal(float3 posWS, float3 nWS, float2 uv, float3 nTS)
            {
                float3 dpdx = ddx(posWS);
                float3 dpdy = ddy(posWS);
                float2 duvdx = ddx(uv);
                float2 duvdy = ddy(uv);
                float3 dp2perp = cross(dpdy, nWS);
                float3 dp1perp = cross(nWS, dpdx);
                float3 T = dp2perp * duvdx.x + dp1perp * duvdy.x;
                float3 B = dp2perp * duvdx.y + dp1perp * duvdy.y;
                float invmax = rsqrt(max(dot(T, T), dot(B, B)) + 1e-8);
                return normalize(mul(nTS, float3x3(T * invmax, B * invmax, nWS)));
            }

            half4 frag(Varyings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                if (_Cutoff > 0) clip(tex.a - _Cutoff);

                // Lá hai mặt giữ pháp tuyến hướng ra ngoài tán để tán cây có khối tròn mềm, không tối sẫm nửa số thẻ.
                float faceSign = _Foliage > 0.5 ? 1.0 : (isFrontFace ? 1.0 : -1.0);
                float3 n = normalize(IN.normalWS) * faceSign;
                float3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uv), _BumpScale);
                n = PerturbNormal(IN.positionWS, n, IN.uv, nTS);
                float ao = SAMPLE_TEXTURE2D(_ARM, sampler_ARM, IN.uv).r;

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));

                // Ánh sáng ôm (wrap) cho lá và cỏ mỏng để phần tán khuất nắng vẫn lên khối nhẹ nhàng.
                float ndl = _Foliage > 0.5
                    ? saturate((dot(n, mainLight.direction) + 0.58) / 1.58)
                    : saturate(dot(n, mainLight.direction) * 0.5 + 0.5);
                float shadow = lerp(1.0 - _ShadowStrength, 1.0, mainLight.shadowAttenuation);
                float3 ambient = SampleSH(n);

                float shade = 1.0 + (IN.variation - 0.5) * 2.0 * _Variation;
                float3 hueShift = _Foliage > 0.5
                    ? lerp(float3(0.92, 0.98, 0.96), float3(1.08, 1.04, 0.88), IN.variation)
                    : float3(1.0, 1.0, 1.0);
                float3 albedo = _BaseColor.rgb * tex.rgb * IN.color.rgb * shade * hueShift;
                float3 sunDirect = mainLight.color * (ndl * shadow + 0.08 * _Foliage * lerp(0.5, 1.0, shadow));
                float3 lit = albedo * (ambient * ao + sunDirect);

                // Xuyên lá: mặt nhìn ngược nắng sáng lên (chỉ khi có translucency).
                float back = pow(saturate(dot(V, -mainLight.direction)), 3.0);
                lit += albedo * mainLight.color * (_Translucency * back * lerp(0.35, 1.0, mainLight.shadowAttenuation));

                lit = MixFog(lit, IN.fogCoord);
                return half4(lit, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            ShadowVaryings ShadowVert(ShadowAttributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                ShadowVaryings OUT;
                float3 posWS = TT_SwayPositionWS(IN.positionOS.xyz, IN.color);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, normalWS, _LightDirection));
#if UNITY_REVERSED_Z
                OUT.positionCS.z = min(OUT.positionCS.z, OUT.positionCS.w * UNITY_NEAR_CLIP_VALUE);
#else
                OUT.positionCS.z = max(OUT.positionCS.z, OUT.positionCS.w * UNITY_NEAR_CLIP_VALUE);
#endif
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                return OUT;
            }

            half4 ShadowFrag(ShadowVaryings IN) : SV_Target
            {
                // Bóng lá cắt theo alpha như lá; thân cây và đồ vặt (alpha = 1) đổ bóng đặc.
                TT_AlphaClip(IN.uv);
                return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            // Cùng Cull Off và cắt alpha với ForwardLit: không có pass này cây không vào _CameraDepthTexture (sương tô bầu trời lên tán).
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma vertex TTDepthVert
            #pragma fragment DepthOnlyFrag
            #pragma multi_compile_instancing

            half4 DepthOnlyFrag(TTDepthVaryings IN) : SV_Target
            {
                TT_AlphaClip(IN.uv);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex TTDepthVert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_instancing

            // Mã hóa như URP Lit DepthNormals (không oct): xyz = pháp tuyến thế giới đã chuẩn hóa, w = 0.
            half4 DepthNormalsFrag(TTDepthVaryings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                TT_AlphaClip(IN.uv);
                float faceSign = _Foliage > 0.5 ? 1.0 : (isFrontFace ? 1.0 : -1.0);
                return half4(normalize(normalize(IN.normalWS) * faceSign), 0.0);
            }
            ENDHLSL
        }
    }
}

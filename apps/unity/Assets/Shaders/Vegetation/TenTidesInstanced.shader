// Cây, cỏ cao và đồ vặt vẽ bằng GPU instancing (Graphics.RenderMeshInstanced) trong URP.
// Gió: vertex colour alpha là trọng số (0 = đứng yên như thân cây, 1 = ngọn lay nhiều nhất).
// Màu: _BaseColor × vân (_MainTex) × vertex rgb × biến thiên nhẹ theo từng instance (băm từ gốc).
// Vỏ cây: _BarkMapping = 1 đổi UV theo mét (v = độ cao thật của instance), có bump theo đạo hàm và AO từ _ARM.
// Lá: _Cutoff > 0 cắt alpha (atlas lá), _Translucency cho ánh sáng xuyên lá. Hai mặt.
// W23 (veg): gió ba tầng — thân lắc chậm xuôi gió (vỏ: trọng số = độ cao²; tán: phần _TrunkShare của _WindStrength, cùng
// pha với thân vì pha chỉ theo gốc xz), cành nhanh hơn theo vertex alpha, lá rung tần số cao (_LeafFlutter); cơn gió chạy qua rừng
// theo hướng gió. Tán: tối ở lõi theo khoảng cách tới tâm tán (_CrownAO), xuyên sáng mạnh ở mép, màu khác nhau theo cây;
// gốc vỏ tối ẩm rêu; ambient lá trộn trời để không đen kịt dưới bóng.
// W24 (veg): màu lá lệch theo từng chùm (varying cluster; cỏ cao/dừa theo vùng rộng), đáy tán tối, xuyên sáng thùy rộng (khúc xạ theo
// pháp tuyến) sắc vàng lục, gió theo cụm (pha đổi theo vị trí trong tán; chỉ lá rìa rung nhanh), vỏ có rêu ô liu tối loang một phía + vệt sẫm dọc thân.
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
        _TrunkShare ("Trunk-level sway share of _WindStrength (foliage)", Range(0, 1)) = 0
        _LeafFlutter ("Leaf flutter (x _WindStrength)", Range(0, 0.5)) = 0
        _CrownAO ("Crown core darkening", Range(0, 1)) = 0
        _LeafTiles ("Leaf atlas repeats per cell (1 = off)", Float) = 1
        _RigidSway ("Full trunk-level sway at any height (branches in crown space)", Float) = 0
        _HeightBend ("Foliage bends with height like a trunk (bamboo)", Float) = 0
        _Flap ("Big leaf vertical flap (x _WindStrength)", Range(0, 1)) = 0
        _Snow ("Snow on up-facing parts", Range(0, 1)) = 0
        _FadeFar ("Sink into ground before this distance (0 = off)", Float) = 0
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
            float _TrunkShare;
            float _LeafFlutter;
            half _CrownAO;
            float _LeafTiles;
            float _RigidSway;
            float _HeightBend;
            float _Flap;
            half _Snow;
            float _FadeFar;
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

        // Vị trí thế giới của đỉnh sau gió. Dùng chung cho ForwardLit, ShadowCaster và hai pass depth để depth/bóng khớp hình vẽ.
        // Ba tầng: thân (chậm, lệch xuôi gió), cành (nhịp cũ, nhanh hơn), lá rung (nhanh, nhỏ). Cơn gió `front` chạy qua rừng
        // theo hướng gió: cây xuôi gió nhận cơn sau cây đầu gió, không còn cả rừng lắc đều cùng lúc.
        float3 TT_SwayPositionWS(float3 positionOS, float4 vertexColor)
        {
            float3 origin = float3(UNITY_MATRIX_M[0].w, UNITY_MATRIX_M[1].w, UNITY_MATRIX_M[2].w);
            float3 posWS = TransformObjectToWorld(positionOS);
            float2 dir = TT_WindDir();
            float t = _Time.y;
            float phase = t * _WindSpeed + origin.x * 0.37 + origin.z * 0.23;
            float along = dot(origin.xz, dir * 0.8944272);
            float front = 0.5 + 0.5 * sin(along * 0.06 - t * 0.8 * max(_WindSpeed, 0.2));

            // 1) Thân: vỏ dùng độ cao² (gốc đứng yên), tán dời cả khối bằng đúng đỉnh thân (_WindStrength × _TrunkShare).
            float trunkW = (_BarkMapping > 0.5 || _HeightBend > 0.5) ? saturate(positionOS.y) : 1.0;
            trunkW *= trunkW;
            trunkW = _RigidSway > 0.5 ? 1.0 : trunkW;
            float trunkAmp = _BarkMapping > 0.5 ? 1.0 : _TrunkShare;
            float slow = 0.45 + 0.30 * sin(phase * 0.45) + 0.45 * front;
            float trunk = _WindStrength * trunkAmp * trunkW * slow;

            // 2) Cành: nhịp cũ (sin + 0,5 sin theo độ cao), mạnh lên khi cơn gió đi qua.
            // Tán/lá: pha đổi chậm theo vị trí trong tán nên từng cụm lá lay lệch nhau (cành lớn chậm, cụm nhỏ nhanh hơn), không cả tán nhấp nhô cùng lúc.
            float cluster = (_BarkMapping < 0.5 && _RigidSway < 0.5)
                ? (positionOS.x * 1.3 + positionOS.z * 1.1 + positionOS.y * 0.7) * 0.8 : 0.0;
            float gust = 0.7 * sin(phase * 0.8 + cluster * 0.6) + 0.5 * sin(phase * 1.7 + cluster + posWS.y * 0.7);
            float branch = vertexColor.a * _WindStrength * (1.0 - _TrunkShare) * gust * (0.55 + 0.6 * front);

            // 3) Lá rung: pha riêng từng đỉnh (băm theo toạ độ vật) nên thẻ lá xoắn nhẹ thay vì tịnh tiến.
            float h = frac(sin(dot(positionOS, float3(12.9898, 78.233, 37.719))) * 43758.5453);
            // Lá rìa (alpha cao) rung hết cỡ, lớp trong gần như đứng theo cành.
            float outerLeaf = smoothstep(0.45, 0.85, vertexColor.a);
            float flutter = outerLeaf * _WindStrength * _LeafFlutter * (0.6 + front) * sin(t * 9.0 + h * 6.2831853);

            float sway = trunk + branch;
            posWS.xz += sway * TT_WindDir();
            posWS.xz += flutter * float2(-dir.y, dir.x) * 0.5;
            posWS.y += flutter * 0.5;
            // Lá chuối: cả phiến phất lên xuống, càng ra ngọn càng nhiều.
            posWS.y += _Flap * _WindStrength * vertexColor.a * vertexColor.a * (0.5 + front) * sin(phase * 1.9 + positionOS.x * 2.0 + positionOS.z * 2.3);
            // Đồ trang trí nhỏ lún dần trước tầm cắt nên không bật tắt.
            if (_FadeFar > 0.0)
                posWS.y = origin.y + (posWS.y - origin.y) * saturate((_FadeFar - distance(origin.xz, _WorldSpaceCameraPos.xz)) / 15.0);
            return posWS;
        }

        // UV vật liệu (bark mapping theo mét). Dùng chung để alpha clip của pass depth khớp ForwardLit.
        // Thẻ lá (_LeafTiles > 1.5): ô atlas 4×3 được lặp _LeafTiles×_LeafTiles lần trong thẻ, nên một thẻ to mang nhiều chùm lá nhỏ
        // (lá thật 5–10 cm thay vì vài lá to 40 cm). Mesh phải để UV nằm lọt trong ô (cách mép ≥ 0,002) để floor() tìm đúng ô.
        float2 TT_LeafOrigin(float2 rawUv)
        {
            return _LeafTiles > 1.5 ? floor(rawUv * float2(4.0, 3.0)) * float2(0.25, 1.0 / 3.0) : float2(0.0, 0.0);
        }

        // UV liên tục (nội suy tuyến tính, dùng cho đạo hàm) và UV quấn lại trong ô (dùng để lấy mẫu).
        float2 TT_LeafWrapUV(float2 uvCont, float2 org)
        {
            return _LeafTiles > 1.5 ? org + frac((uvCont - org) * float2(4.0, 3.0)) * float2(0.25, 1.0 / 3.0) : uvCont;
        }

        // Lặp ô làm đạo hàm UV phóng 3× nên mip nhảy ~1,6 bậc; atlas nền đen (rgb → 0) nên lá xa tối sầm. Thu đạo hàm lại để lá không đen đi.
        float TT_LeafGradScale()
        {
            return _LeafTiles > 1.5 ? 0.5 : 1.0;
        }

        float2 TT_MaterialUV(float2 uv, float4 positionOS)
        {
            if (_BarkMapping > 0.5)
            {
                float heightM = length(float3(UNITY_MATRIX_M[0][1], UNITY_MATRIX_M[1][1], UNITY_MATRIX_M[2][1]));
                uv = float2(uv.x * 2.0, positionOS.y * heightM) * _UVTile;
            }
            else if (_LeafTiles > 1.5)
            {
                float2 org = TT_LeafOrigin(uv);
                uv = org + (uv - org) * _LeafTiles;
            }
            return TRANSFORM_TEX(uv, _MainTex);
        }

        // Cắt alpha đúng như ForwardLit (_Cutoff > 0). Đạo hàm lấy từ UV liên tục để đường quấn ô không sinh vệt mip.
        void TT_AlphaClip(float2 uv, float2 org)
        {
            float2 dx = ddx(uv) * TT_LeafGradScale();
            float2 dy = ddy(uv) * TT_LeafGradScale();
            if (_Cutoff > 0) clip(SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, TT_LeafWrapUV(uv, org), dx, dy).a - _Cutoff);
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
            float2 uvOrg : TEXCOORD2;
        };

        TTDepthVaryings TTDepthVert(TTDepthAttributes IN)
        {
            UNITY_SETUP_INSTANCE_ID(IN);
            TTDepthVaryings OUT;
            OUT.positionCS = TransformWorldToHClip(TT_SwayPositionWS(IN.positionOS.xyz, IN.color));
            OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
            OUT.uv = TT_MaterialUV(IN.uv, IN.positionOS);
            OUT.uvOrg = TT_LeafOrigin(IN.uv);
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
            // Bóng mềm đủ mức của URP 17 (như shader cỏ): bóng tán lên đất/cỏ không còn răng cưa cứng.
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            // Môi trường trời đặt toàn cục (MapVegetation), không qua light probe từng instance (CPU tính ~20 nghìn lần mỗi khung).
            float4 _TTAmbientSH[7];
            float3 AmbientSH(float3 n) { return max(float3(0.0, 0.0, 0.0), SampleSH9(_TTAmbientSH, n)); }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                // Tán: x = khoảng cách chuẩn hoá tới tâm cụm lá, y = độ cao trong cụm (−1..1).
                float2 crown : TEXCOORD1;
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
                // Tán: như Attributes.crown. Vỏ cây: y = độ cao (mét).
                float2 osData : TEXCOORD5;
                float2 uvOrg : TEXCOORD6;
                // Nhiễu mượt theo cụm lá (tán) hoặc theo vùng rộng (cỏ cao, dừa), 0..1: lệch màu từng chùm lá.
                float cluster : TEXCOORD7;
            };

            float Hash01(float2 p)
            {
                return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453);
            }

            // Nhiễu giá trị, x tuần hoàn theo `period` ô (u quanh thân 0..1 nên không lộ đường nối).
            float TT_VNoise(float2 p, float period)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float x0 = fmod(i.x, period);
                float x1 = fmod(i.x + 1.0, period);
                return lerp(lerp(Hash01(float2(x0, i.y)), Hash01(float2(x1, i.y)), f.x), lerp(Hash01(float2(x0, i.y + 1.0)), Hash01(float2(x1, i.y + 1.0)), f.x), f.y);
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
                OUT.uvOrg = TT_LeafOrigin(IN.uv);
                // Vỏ: mesh cao 1 đơn vị, nhân chiều cao thật của instance để rêu gốc tính theo mét (thân 9 m không rêu tới 1 m trên đất).
                float heightM = _BarkMapping > 0.5 ? length(float3(UNITY_MATRIX_M[0][1], UNITY_MATRIX_M[1][1], UNITY_MATRIX_M[2][1])) : 1.0;
                OUT.osData = _CrownAO > 0.001 ? IN.crown : float2(0.0, IN.positionOS.y * heightM);
                // Tán (_LeafTiles > 1.5): chùm ~1,5 m theo vị trí vật, lệch pha theo cây. Cỏ/dừa: vùng ~30 m theo vị trí thế giới (đồng nhiều mảng xanh/vàng).
                // Lưới cây có y = phần chiều cao: nhân lại chiều cao instance để chùm màu không kéo dài dọc.
                float3 q = IN.positionOS.xyz * float3(1.0, length(float3(UNITY_MATRIX_M[0][1], UNITY_MATRIX_M[1][1], UNITY_MATRIX_M[2][1])), 1.0) * 0.9 + OUT.variation * 41.0;
                float crownN = 0.5 + 0.25 * sin(q.x * 2.1 + q.y * 1.3 + sin(q.z * 1.7)) + 0.25 * sin(q.z * 2.3 - q.y * 1.9 + q.x * 0.7);
                float zoneN = 0.5 + 0.25 * sin(origin.x * 0.05 + sin(origin.z * 0.031) * 2.0) + 0.25 * sin(origin.z * 0.043 - origin.x * 0.021);
                OUT.cluster = (_LeafTiles > 1.5 || _CrownAO > 0.001) ? crownN : zoneN;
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
                float2 dUVx = ddx(IN.uv) * TT_LeafGradScale();
                float2 dUVy = ddy(IN.uv) * TT_LeafGradScale();
                float2 uvS = TT_LeafWrapUV(IN.uv, IN.uvOrg);
                half4 tex = SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, uvS, dUVx, dUVy);
                if (_Cutoff > 0) clip(tex.a - _Cutoff);
                // Atlas lá nền đen: mip xa và mép lá kéo rgb về 0, thành đốm đen.
                if (_CrownAO > 0.001) tex.rgb = max(tex.rgb, 0.45);

                // Thẻ tán nhìn cạnh (mặt thẻ song song tia nhìn trong ~7°, |n·v| < 0,12) hiện thành vệt phẳng dài: cắt hẳn (không dither).
                // Không áp cho lá mục/cỏ/dừa (nhìn xiên là bình thường).
                if (_Foliage > 0.5 && _Cutoff > 0 && (_LeafTiles > 2.5 || _CrownAO > 0.001))
                {
                    float3 fn = cross(ddy(IN.positionWS), ddx(IN.positionWS));
                    fn *= rsqrt(max(dot(fn, fn), 1e-12));
                    float ndv = abs(dot(fn, normalize(GetWorldSpaceViewDir(IN.positionWS))));
                    clip(ndv - 0.12);
                }

                // Lá hai mặt giữ pháp tuyến hướng ra ngoài tán để tán cây có khối tròn mềm, không tối sẫm nửa số thẻ.
                float faceSign = _Foliage > 0.5 ? 1.0 : (isFrontFace ? 1.0 : -1.0);
                float3 n = normalize(IN.normalWS) * faceSign;
                float3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_BumpMap, sampler_BumpMap, uvS, dUVx, dUVy), _BumpScale);
                n = PerturbNormal(IN.positionWS, n, IN.uv, nTS);
                float ao = SAMPLE_TEXTURE2D_GRAD(_ARM, sampler_ARM, uvS, dUVx, dUVy).r;

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));

                // Ánh sáng ôm (wrap) cho lá và cỏ mỏng để phần tán khuất nắng vẫn lên khối nhẹ nhàng.
                float ndl = _Foliage > 0.5
                    ? saturate((dot(n, mainLight.direction) + 0.58) / 1.58)
                    : saturate(dot(n, mainLight.direction) * 0.5 + 0.5);
                // Tán cây rừng ôm ít hơn: mặt nắng và mặt khuất chênh rõ lúc trưa.
                if (_CrownAO > 0.001) ndl = saturate((dot(n, mainLight.direction) + 0.2) / 1.2);
                float shadow = lerp(1.0 - _ShadowStrength, 1.0, mainLight.shadowAttenuation);
                // Lá/cỏ mỏng nhận sáng trời từ mọi phía: trộn SH theo pháp tuyến với SH hướng lên (không đen kịt dưới bóng, không phát sáng).
                float3 ambient = _Foliage > 0.5
                    ? lerp(AmbientSH(n), AmbientSH(float3(0.0, 1.0, 0.0)), 0.35) * 1.08
                    : AmbientSH(n);

                // Tán: tối ở lõi (lá che nhau), sáng nhẹ ở đỉnh, nắng trực tiếp khó lọt vào lõi; rim = mép tán để xuyên sáng.
                float crown = 1.0;
                float crownSun = 1.0;
                float rim = 1.0;
                if (_CrownAO > 0.001)
                {
                    float d = IN.osData.x;
                    float open = smoothstep(0.25, 1.0, d);
                    float top = saturate(IN.osData.y * 0.5 + 0.5);
                    // Đáy mỗi cụm lá tối dần: lá che nhau và ít nắng lọt lên.
                    float belly = smoothstep(-0.9, -0.1, IN.osData.y);
                    crown = lerp(1.0 - _CrownAO, 1.0, open) * lerp(0.92, 1.06, top) * lerp(0.62, 1.0, belly);
                    crownSun = lerp(1.0 - 0.8 * _CrownAO, 1.0, open) * lerp(0.55, 1.0, belly);
                    rim = smoothstep(0.55, 1.05, d);
                }

                float shade = 1.0 + (IN.variation - 0.5) * 2.0 * _Variation;
                // Màu theo cây: lục lam ↔ vàng lục, ~15 % cây ngả ô liu/úa nhẹ.
                float3 hueShift = float3(1.0, 1.0, 1.0);
                if (_Foliage > 0.5)
                {
                    // Xám lục (ẩm, bóng) ↔ vàng ô liu (nắng), thêm ~15 % cây úa nâu và độ đậm khác nhau từng cây.
                    hueShift = lerp(float3(0.86, 0.96, 0.92), float3(1.08, 1.02, 0.74), IN.variation);
                    hueShift = lerp(hueShift, float3(1.02, 0.90, 0.74), step(0.85, frac(IN.variation * 7.13)) * 0.6);
                    hueShift *= lerp(0.80, 1.08, frac(IN.variation * 3.71));
                    // Từng chùm/vùng: xanh lam sẫm (lá già, bóng) ↔ vàng chanh (lá non, nắng); cỏ cao theo vùng rộng nên có mảng khô/xanh.
                    hueShift *= lerp(float3(0.86, 0.98, 0.90), float3(1.14, 1.06, 0.70), smoothstep(0.2, 0.8, IN.cluster));
                }
                // Tán cây rừng: lệch sắc thêm giữa các cây (lục lam ↔ vàng ô liu).
                if (_CrownAO > 0.001) hueShift *= lerp(float3(0.88, 0.96, 1.02), float3(1.16, 1.06, 0.80), frac(IN.variation * 9.17));
                float3 albedo = _BaseColor.rgb * tex.rgb * IN.color.rgb * shade * hueShift;
                if (_Foliage > 0.5)
                {
                    // Lá thật ít bão hoà hơn nhiều so với màu nền xanh: kéo về độ sáng ~22 %, mặt hướng xuống nhạt/xám hơn.
                    float lum = dot(albedo, float3(0.299, 0.587, 0.114));
                    albedo = lerp(float3(lum, lum, lum), albedo, 0.78);
                    float under = saturate(0.5 - 0.5 * n.y);
                    albedo = lerp(albedo, lum * float3(0.80, 0.84, 0.66) + albedo * 0.40, under * 0.55);
                }
                if (_Snow > 0.0)
                {
                    float up = normalize(IN.normalWS).y;
                    albedo = lerp(albedo, float3(0.72, 0.76, 0.82), _Snow * smoothstep(0.35, 0.85, up) * smoothstep(0.15, 0.65, IN.cluster + up * 0.25));
                }
                // Gốc thân tối ẩm, ánh rêu (rễ và đoạn sát đất): mặt đất ở y = 0,2 m của lưới thân; hết rêu ở ~0,9 m trên đất.
                if (_BarkMapping > 0.5 && _RigidSway < 0.5)
                {
                    // Gốc thân hơi sẫm vì ẩm (không ngả xanh).
                    albedo *= lerp(float3(0.80, 0.78, 0.76), float3(1.0, 1.0, 1.0), smoothstep(0.15, 0.8, IN.osData.y));
                    // Rêu ô liu xám, tối: loang mảng, chỉ mặt khuất nắng (hướng cố định), đậm trong khe vỏ, nhiều cây gần như không có,
                    // tắt ở ~0,8 m trên đất; rễ và cành rơi (sát đất, y ≈ 0,2) không nhuộm.
                    float mossN = TT_VNoise(IN.uv * float2(7.0, 3.5) + float2(0.0, IN.variation * 17.0), 7.0);
                    float side = saturate(dot(IN.normalWS.xz, float2(-0.6, -0.8)) * 0.9 + 0.2);
                    float crevice = 1.0 - smoothstep(0.08, 0.35, tex.g);
                    float moss = saturate((mossN - 0.45) * 3.0) * side * lerp(0.6, 1.0, crevice)
                        * smoothstep(0.3, 0.75, frac(IN.variation * 5.37))
                        * smoothstep(0.22, 0.4, IN.osData.y) * (1.0 - smoothstep(0.55, 1.0, IN.osData.y));
                    float barkLum = dot(albedo, float3(0.299, 0.587, 0.114));
                    albedo = lerp(albedo, float3(0.85, 1.0, 0.62) * min(barkLum, 0.09), moss * 0.6);
                    albedo *= lerp(0.84, 1.08, TT_VNoise(IN.uv * float2(3.0, 0.35) + float2(0.0, 7.3), 3.0));
                }
                else if (_BarkMapping > 0.5)
                {
                    albedo *= lerp(0.86, 1.08, TT_VNoise(IN.uv * float2(3.0, 0.35) + float2(0.0, 7.3), 3.0));
                }
                float sunGain = _CrownAO > 0.001 ? 1.5 : (_LeafTiles > 2.5 ? 1.12 : 1.0);
                float3 sunDirect = sunGain * mainLight.color * (ndl * shadow * crownSun + 0.08 * _Foliage * lerp(0.5, 1.0, shadow));
                float3 lit = albedo * (ambient * ao * crown + sunDirect);

                // Xuyên lá: mặt nhìn ngược nắng sáng lên (chỉ khi có translucency). Chỉ phần mỏng/lay (vertex alpha) mới xuyên;
                // tán thì mạnh ở mép, yếu ở lõi.
                // Thùy rộng: tia nắng bị bẻ theo pháp tuyến lá (distortion 0,35) nên cả mảng tán sáng lên khi nhìn ngược nắng, không chỉ đúng hướng mặt trời.
                float3 Hs = normalize(mainLight.direction + n * 0.35);
                float back = pow(saturate(dot(V, -Hs)), 2.0);
                float thin = saturate(IN.color.a * 3.0 + 0.1);
                // Màu xuyên sáng vàng lục đã giảm bão hoà (không còn mảng xanh neon phẳng khi nhìn ngược nắng ở sát camera).
                // Ánh xuyên qua lá: vàng lục ấm, đủ mạnh để thấy rõ trên nền ambient (≈ 2–3× màu lá ở mép tán), vẫn theo albedo nên không neon.
                float3 transTint = albedo * float3(1.35, 1.20, 0.35);
                lit += transTint * 5.0 * mainLight.color * (_Translucency * back * thin * lerp(0.5, 1.0, rim) * lerp(0.6, 1.0, mainLight.shadowAttenuation));

                if (_CrownAO > 0.001) lit += transTint * mainLight.color * (2.0 * _Translucency * back * thin * rim);

                // Không thẻ tán nào đen tuyệt đối, kể cả đáy tán dưới bóng.
                if (_CrownAO > 0.001) lit = max(lit, albedo * mainLight.color * 0.16);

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
                float2 uvOrg : TEXCOORD1;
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
                OUT.uv = TT_MaterialUV(IN.uv, IN.positionOS);
                OUT.uvOrg = TT_LeafOrigin(IN.uv);
                return OUT;
            }

            half4 ShadowFrag(ShadowVaryings IN) : SV_Target
            {
                // Bóng lá cắt theo alpha như lá; thân cây và đồ vặt (alpha = 1) đổ bóng đặc.
                TT_AlphaClip(IN.uv, IN.uvOrg);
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
                TT_AlphaClip(IN.uv, IN.uvOrg);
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
                TT_AlphaClip(IN.uv, IN.uvOrg);
                float faceSign = _Foliage > 0.5 ? 1.0 : (isFrontFace ? 1.0 : -1.0);
                return half4(normalize(normalize(IN.normalWS) * faceSign), 0.0);
            }
            ENDHLSL
        }
    }
}

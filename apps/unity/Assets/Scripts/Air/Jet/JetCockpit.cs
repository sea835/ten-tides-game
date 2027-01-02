using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.AirView
{
    /// <summary>
    /// Khoang lái góc nhìn thứ nhất của tiêm kích: khung nắp kính, bảng đồng hồ với kim xoay và số 7 đoạn chạy thật theo
    /// <see cref="JetPose"/> (tốc độ m/s, độ cao, ga), cần lái nghiêng theo lệch lái, tầm nhìn phía trước thoáng ≥ 70%.
    /// </summary>
    public sealed class JetCockpit
    {
        public static readonly Vector3 EyeLocalPosition = new Vector3(0f, 0.74f, 2.72f);

        private const float StickMaxPitchDeg = 18f;
        private const float StickMaxRollDeg = 22f;
        private const float MaxGaugeSpeed = 540f;
        private const float MaxGaugeAlt = 500f;

        // Mặt nạ 7 đoạn cho chữ số 0..9: bit 0=a(trên), 1=b(phải trên), 2=c(phải dưới), 3=d(dưới), 4=e(trái dưới), 5=f(trái trên), 6=g(giữa).
        private static readonly int[] SegmentMasks =
        {
            0x3F, // 0
            0x06, // 1
            0x5B, // 2
            0x4F, // 3
            0x66, // 4
            0x6D, // 5
            0x7D, // 6
            0x07, // 7
            0x7F, // 8
            0x6F, // 9
        };

        private sealed class SevenSegDigit
        {
            public readonly GameObject[] Segments = new GameObject[7];
            public int CachedValue = -1;

            public void SetDigit(int digit)
            {
                if (digit == CachedValue) return;
                CachedValue = digit;
                int mask = (uint)digit < (uint)SegmentMasks.Length ? SegmentMasks[digit] : 0;
                for (int i = 0; i < 7; i++)
                {
                    bool on = (mask & (1 << i)) != 0;
                    if (Segments[i] != null && Segments[i].activeSelf != on)
                    {
                        Segments[i].SetActive(on);
                    }
                }
            }
        }

        private readonly GameObject _root;
        private readonly Transform _speedNeedle;
        private readonly Transform _altNeedle;
        private readonly Transform _throttleNeedle;
        private readonly Transform _stickPivot;
        private readonly Transform _throttleLeverPivot;
        private readonly Renderer _abLamp;
        private readonly Material _abLampMat;
        private readonly MaterialPropertyBlock _abMpb = new MaterialPropertyBlock();
        private readonly SevenSegDigit[] _speedDigits;
        private readonly SevenSegDigit[] _altDigits;
        private readonly SevenSegDigit[] _throttleDigits;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public GameObject Root => _root;
        public Transform StickPivot => _stickPivot;
        public Transform SpeedNeedle => _speedNeedle;
        public Transform AltNeedle => _altNeedle;
        public Transform ThrottleNeedle => _throttleNeedle;
        public int DisplayedSpeed { get; private set; }
        public int DisplayedAltitude { get; private set; }
        public int DisplayedThrottle { get; private set; }
        public float SpeedNeedleDeg { get; private set; }
        public float AltNeedleDeg { get; private set; }
        public float ThrottleNeedleDeg { get; private set; }
        public float StickPitchDeg { get; private set; }
        public float StickRollDeg { get; private set; }

        private JetCockpit(
            GameObject root,
            Transform speedNeedle,
            Transform altNeedle,
            Transform throttleNeedle,
            Transform stickPivot,
            Transform throttleLeverPivot,
            Renderer abLamp,
            Material abLampMat,
            SevenSegDigit[] speedDigits,
            SevenSegDigit[] altDigits,
            SevenSegDigit[] throttleDigits)
        {
            _root = root;
            _speedNeedle = speedNeedle;
            _altNeedle = altNeedle;
            _throttleNeedle = throttleNeedle;
            _stickPivot = stickPivot;
            _throttleLeverPivot = throttleLeverPivot;
            _abLamp = abLamp;
            _abLampMat = abLampMat;
            _speedDigits = speedDigits;
            _altDigits = altDigits;
            _throttleDigits = throttleDigits;
        }

        // Bố cục tính từ mắt: bảng đặt cách PanelDistance, mép tấm che chói cao ở giữa, thấp hai bên.
        private const float PanelDistance = 0.70f;
        private const float HumpHalf = 0.30f, ShoulderHalf = 0.42f, HumpY = -0.205f, ShoulderY = -0.275f;

        private static float CoamingY(float x) => Mathf.Lerp(HumpY, ShoulderY, Mathf.InverseLerp(HumpHalf, ShoulderHalf, Mathf.Abs(x)));

        /// <summary>
        /// Phần màn hình phía trước không bị bảng đồng hồ che (màn 16:9), trừ thêm 4% cho khung kính.
        /// </summary>
        public static float ComputeClearForwardFraction(float verticalFovDeg = 62f)
        {
            float halfH = PanelDistance * Mathf.Tan(verticalFovDeg * 0.5f * Mathf.Deg2Rad);
            float halfW = halfH * 16f / 9f;
            const int n = 64;
            float covered = 0f;
            for (int i = 0; i < n; i++) covered += Mathf.Clamp01((CoamingY((i + 0.5f) / n * halfW) + halfH) / (2f * halfH));
            return 1f - covered / n - 0.04f;
        }

        public static JetCockpit Build(Transform parent, JetTextureAtlas.MaterialPack mats, Shader unlitShader, List<Object> owned)
        {
            var root = new GameObject("CockpitRig");
            root.transform.SetParent(parent, false);
            // Mọi toạ độ dưới đây tính từ mắt phi công.
            var eye = new GameObject("EyeSpace").transform;
            eye.SetParent(root.transform, false);
            eye.localPosition = EyeLocalPosition;

            var body = new JetSurf();
            var trim = new JetSurf();
            const int swatch = JetSwatch.Dark;

            // Mặt bảng và tấm che chói theo biên dạng CoamingY, kéo dài xuống quá mép màn hình.
            float[] xs = { -0.66f, -ShoulderHalf, -HumpHalf, -0.15f, 0f, 0.15f, HumpHalf, ShoulderHalf, 0.66f };
            var face = new Vector3[xs.Length];
            var foot = new Vector3[xs.Length];
            var lip = new Vector3[xs.Length];
            var far = new Vector3[xs.Length];
            for (int i = 0; i < xs.Length; i++)
            {
                face[i] = new Vector3(xs[i], CoamingY(xs[i]) - 0.018f, PanelDistance + 0.035f);
                foot[i] = new Vector3(xs[i], -0.62f, PanelDistance - 0.02f);
                lip[i] = new Vector3(xs[i], CoamingY(xs[i]), PanelDistance - 0.035f);
                far[i] = new Vector3(xs[i], CoamingY(xs[i]) - 0.03f, PanelDistance + 0.12f);
            }
            body.Rib(foot, face, Vector3.back, swatch);
            trim.Rib(lip, far, Vector3.up, swatch);
            trim.Rib(lip, face, Vector3.back, swatch);
            trim.Tube(lip, 0.009f, 8, swatch);

            for (int s = -1; s <= 1; s += 2)
            {
                // Vách và bàn điều khiển hai bên.
                trim.Slab(new Vector3(s * 0.66f, -0.255f, 0.74f), new Vector3(s * 0.56f, -0.255f, 0.20f), new Vector3(s * 0.56f, -0.75f, 0.20f), new Vector3(s * 0.66f, -0.75f, 0.74f), new Vector3(s * 0.04f, 0f, 0f), swatch);
                body.Slab(new Vector3(s * 0.43f, -0.355f, 0.70f), new Vector3(s * 0.64f, -0.30f, 0.70f), new Vector3(s * 0.54f, -0.30f, 0.30f), new Vector3(s * 0.31f, -0.355f, 0.30f), new Vector3(0f, -0.04f, 0f), swatch);
                for (int k = 0; k < 4; k++)
                {
                    var p = new Vector3(s * (0.545f - 0.028f * k), -0.315f, 0.66f - 0.07f * k);
                    trim.Rod(p, p + new Vector3(0f, 0.022f, 0f), 0.009f, 8, swatch);
                }
                // Gọng kính mảnh và mép khoang.
                trim.Rod(new Vector3(s * 0.66f, -0.255f, 0.74f), new Vector3(s * 0.56f, -0.255f, 0.20f), 0.022f, 10, swatch);
                trim.Rod(new Vector3(s * 0.46f, CoamingY(0.46f), 0.665f), new Vector3(s * 0.49f, -0.305f, 0.66f), 0.006f, 6, swatch);
            }

            // Gọng trước hình cung.
            var bow = new Vector3[37];
            for (int i = 0; i < bow.Length; i++)
            {
                float a = Mathf.Lerp(-1f, 1f, i / (bow.Length - 1f)) * Mathf.PI * 0.5f;
                bow[i] = new Vector3(Mathf.Sin(a) * 0.70f, -0.27f + Mathf.Pow(Mathf.Max(0f, Mathf.Cos(a)), 0.75f) * 0.665f, 0.76f);
            }
            trim.Tube(bow, 0.013f, 10, swatch);

            // Kính ngắm phản quang: hai trụ, khung trên và tấm kính.
            for (int s = -1; s <= 1; s += 2)
            {
                trim.Rod(new Vector3(s * 0.125f, HumpY, 0.70f), new Vector3(s * 0.108f, 0.06f, 0.70f), 0.006f, 8, swatch);
            }
            trim.Rod(new Vector3(-0.108f, 0.06f, 0.70f), new Vector3(0.108f, 0.06f, 0.70f), 0.004f, 6, swatch);
            trim.Slab(new Vector3(-0.15f, HumpY, 0.67f), new Vector3(0.15f, HumpY, 0.67f), new Vector3(0.13f, HumpY, 0.74f), new Vector3(-0.13f, HumpY, 0.74f), new Vector3(0f, 0.022f, 0f), swatch);

            // Bệ đồng hồ và vành đồng hồ nổi.
            Quaternion tilt = Quaternion.Euler(10f, 0f, 0f);
            var clusterPos = new Vector3(0f, -0.278f, PanelDistance - 0.045f);
            Vector3 OnPanel(float x, float y, float z) => clusterPos + tilt * new Vector3(x, y, z);
            foreach (float x in new[] { -0.125f, 0f, 0.125f })
            {
                trim.Lathe(OnPanel(x, 0f, 0.006f), tilt * Vector3.back, new[] { new Vector2(0f, 0.062f), new Vector2(0.014f, 0.060f), new Vector2(0.014f, 0.053f), new Vector2(0.008f, 0.052f) }, 28, swatch);
                trim.Slab(OnPanel(x - 0.045f, -0.058f, 0f), OnPanel(x + 0.045f, -0.058f, 0f), OnPanel(x + 0.045f, -0.094f, 0f), OnPanel(x - 0.045f, -0.094f, 0f), tilt * Vector3.forward * 0.006f, swatch);
            }
            // Khung hai màn hình đa chức năng.
            foreach (float x in new[] { -0.275f, 0.275f })
            {
                trim.Slab(OnPanel(x - 0.075f, 0.005f, 0.004f), OnPanel(x + 0.075f, 0.005f, 0.004f), OnPanel(x + 0.075f, -0.11f, 0.004f), OnPanel(x - 0.075f, -0.11f, 0.004f), tilt * Vector3.forward * 0.008f, swatch);
            }

            Mesh bodyMesh = body.ToMesh("Jet_CockpitBody");
            Mesh trimMesh = trim.ToMesh("Jet_CockpitTrim");
            owned.Add(bodyMesh);
            owned.Add(trimMesh);
            AddStaticPart("CockpitBody", eye, Vector3.zero, Quaternion.identity, bodyMesh, mats.CockpitBodyMat);
            AddStaticPart("CockpitTrim", eye, Vector3.zero, Quaternion.identity, trimMesh, mats.CockpitTrimMat);

            // Kính HUD trong suốt và vạch ngắm chiếu lên kính (tâm ngắm đúng trục mũi).
            var glass = new JetSurf();
            glass.Slab(new Vector3(-0.108f, HumpY, 0.70f), new Vector3(0.108f, HumpY, 0.70f), new Vector3(0.102f, 0.058f, 0.70f), new Vector3(-0.102f, 0.058f, 0.70f), Vector3.forward * 0.002f, swatch);
            Mesh hudGlassMesh = glass.ToMesh("Jet_CockpitHudGlass");
            owned.Add(hudGlassMesh);
            AddStaticPart("CockpitHudGlass", eye, Vector3.zero, Quaternion.identity, hudGlassMesh, mats.CockpitGlassMat);

            Material hudMat = CreateUnlitMat(unlitShader, "Jet_HudMat", new Color(0.20f, 1f, 0.45f, 1f), owned);
            var reticle = new JetSurf();
            const float hz = 0.69f;
            for (int i = 0; i < 40; i++)
            {
                float a0 = i / 40f * Mathf.PI * 2f, a1 = (i + 1) / 40f * Mathf.PI * 2f;
                reticle.Rod(new Vector3(Mathf.Cos(a0) * 0.038f, Mathf.Sin(a0) * 0.038f, hz), new Vector3(Mathf.Cos(a1) * 0.038f, Mathf.Sin(a1) * 0.038f, hz), 0.0009f, 4, swatch);
            }
            reticle.Rod(new Vector3(0f, -0.0025f, hz), new Vector3(0f, 0.0025f, hz), 0.0025f, 6, swatch);
            for (int s = -1; s <= 1; s += 2)
            {
                reticle.Rod(new Vector3(s * 0.038f, 0f, hz), new Vector3(s * 0.055f, 0f, hz), 0.0009f, 4, swatch);
                reticle.Rod(new Vector3(0f, s * 0.038f, hz), new Vector3(0f, s * 0.050f, hz), 0.0009f, 4, swatch);
                reticle.Rod(new Vector3(s * 0.070f, -0.065f, hz), new Vector3(s * 0.092f, -0.065f, hz), 0.0009f, 4, swatch);
            }
            // Vạch chia ra-đa trên hai màn hình.
            foreach (float x in new[] { -0.275f, 0.275f })
            {
                for (int ring = 1; ring <= 2; ring++)
                {
                    for (int i = 0; i < 10; i++)
                    {
                        float a0 = i / 10f * Mathf.PI, a1 = (i + 1) / 10f * Mathf.PI;
                        float r = 0.028f * ring;
                        reticle.Rod(OnPanel(x + Mathf.Cos(a0) * r, -0.095f + Mathf.Sin(a0) * r, -0.004f), OnPanel(x + Mathf.Cos(a1) * r, -0.095f + Mathf.Sin(a1) * r, -0.004f), 0.001f, 4, swatch);
                    }
                }
                reticle.Rod(OnPanel(x, -0.095f, -0.004f), OnPanel(x + 0.03f, -0.045f, -0.004f), 0.001f, 4, swatch);
                reticle.Rod(OnPanel(x - 0.065f, -0.095f, -0.004f), OnPanel(x + 0.065f, -0.095f, -0.004f), 0.001f, 4, swatch);
            }
            Mesh reticleMesh = reticle.ToMesh("Jet_CockpitReticle");
            owned.Add(reticleMesh);
            AddStaticPart("CockpitReticle", eye, Vector3.zero, Quaternion.identity, reticleMesh, hudMat);

            // Mesh dùng chung cho mặt đồng hồ, kim, thanh 7 đoạn, cần lái.
            Mesh quadMesh = CreateQuadMesh(owned);
            Mesh needleMesh = CreateNeedleMesh(owned);
            Mesh stickMesh = CreateStickMesh(owned);
            Mesh leverMesh = CreateLeverMesh(owned);

            Material needleMat = CreateUnlitMat(unlitShader, "Jet_NeedleMat", new Color(1.0f, 0.92f, 0.35f, 1f), owned);
            Material digitMat = CreateUnlitMat(unlitShader, "Jet_DigitMat", new Color(0.25f, 0.98f, 0.55f, 1f), owned);
            Material abMat = CreateUnlitMat(unlitShader, "Jet_AbLampMat", new Color(0.22f, 0.12f, 0.06f, 1f), owned);

            var panelPivot = new GameObject("InstrumentCluster").transform;
            panelPivot.SetParent(eye, false);
            panelPivot.localPosition = clusterPos + tilt * new Vector3(0f, 0f, -0.006f);
            panelPivot.localRotation = tilt;

            Transform speedNeedle = BuildDial("SpeedDial", panelPivot, new Vector3(-0.125f, 0f, 0f), 0.104f, quadMesh, needleMesh, mats.SpeedDialMat, needleMat);
            Transform altNeedle = BuildDial("AltDial", panelPivot, new Vector3(0.00f, 0f, 0f), 0.104f, quadMesh, needleMesh, mats.AltDialMat, needleMat);
            Transform thrNeedle = BuildDial("ThrottleDial", panelPivot, new Vector3(0.125f, 0f, 0f), 0.104f, quadMesh, needleMesh, mats.ThrottleDialMat, needleMat);

            SevenSegDigit[] speedDigits = BuildReadout("SpeedDigits", panelPivot, new Vector3(-0.125f, -0.076f, -0.004f), 3, 0.028f, quadMesh, digitMat);
            SevenSegDigit[] altDigits = BuildReadout("AltDigits", panelPivot, new Vector3(0.00f, -0.076f, -0.004f), 4, 0.025f, quadMesh, digitMat);
            SevenSegDigit[] thrDigits = BuildReadout("ThrottleDigits", panelPivot, new Vector3(0.125f, -0.076f, -0.004f), 3, 0.028f, quadMesh, digitMat);

            // Đèn báo đốt tăng lực (AB) cạnh đồng hồ ga.
            var abGo = new GameObject("AfterburnerLamp");
            abGo.transform.SetParent(panelPivot, false);
            abGo.transform.localPosition = new Vector3(0.187f, 0.048f, -0.004f);
            abGo.transform.localScale = new Vector3(0.022f, 0.022f, 1f);
            abGo.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            Renderer abLamp = abGo.AddComponent<MeshRenderer>();
            abLamp.sharedMaterial = abMat;
            abLamp.shadowCastingMode = ShadowCastingMode.Off;
            abLamp.receiveShadows = false;

            // Cần lái bên phải (kiểu side-stick) và tay ga bên trái, không che đồng hồ.
            var stickPivot = new GameObject("ControlStickPivot").transform;
            stickPivot.SetParent(eye, false);
            stickPivot.localPosition = new Vector3(0.36f, -0.36f, 0.54f);
            AddStaticPart("ControlStick", stickPivot, Vector3.zero, Quaternion.identity, stickMesh, mats.CockpitTrimMat);

            var thrLeverPivot = new GameObject("ThrottleLeverPivot").transform;
            thrLeverPivot.SetParent(eye, false);
            thrLeverPivot.localPosition = new Vector3(-0.38f, -0.36f, 0.54f);
            AddStaticPart("ThrottleLever", thrLeverPivot, Vector3.zero, Quaternion.identity, leverMesh, mats.CockpitTrimMat);

            root.SetActive(false);

            return new JetCockpit(
                root,
                speedNeedle,
                altNeedle,
                thrNeedle,
                stickPivot,
                thrLeverPivot,
                abLamp,
                abMat,
                speedDigits,
                altDigits,
                thrDigits);
        }

        public void SetActive(bool active)
        {
            if (_root != null && _root.activeSelf != active)
            {
                _root.SetActive(active);
            }
        }

        public void Apply(in JetPose p)
        {
            float spd = Mathf.Max(0f, p.Speed) * 3.6f; // đồng hồ ghi km/h như HUD
            float alt = Mathf.Max(0f, p.Position.y);
            float thr = Mathf.Clamp01(p.Throttle);

            DisplayedSpeed = Mathf.Clamp(Mathf.RoundToInt(spd), 0, 999);
            DisplayedAltitude = Mathf.Clamp(Mathf.RoundToInt(alt), 0, 9999);
            DisplayedThrottle = Mathf.Clamp(Mathf.RoundToInt(thr * 100f), 0, 100);

            SpeedNeedleDeg = Mathf.Lerp(135f, -135f, Mathf.Clamp01(spd / MaxGaugeSpeed));
            AltNeedleDeg = Mathf.Lerp(135f, -135f, Mathf.Clamp01((alt % MaxGaugeAlt) / MaxGaugeAlt));
            ThrottleNeedleDeg = Mathf.Lerp(135f, -135f, thr);

            if (_speedNeedle != null) _speedNeedle.localRotation = Quaternion.Euler(0f, 0f, SpeedNeedleDeg);
            if (_altNeedle != null) _altNeedle.localRotation = Quaternion.Euler(0f, 0f, AltNeedleDeg);
            if (_throttleNeedle != null) _throttleNeedle.localRotation = Quaternion.Euler(0f, 0f, ThrottleNeedleDeg);

            ApplyNumber(_speedDigits, DisplayedSpeed);
            ApplyNumber(_altDigits, DisplayedAltitude);
            ApplyNumber(_throttleDigits, DisplayedThrottle);

            StickPitchDeg = -Mathf.Clamp(p.Pitch, -1f, 1f) * StickMaxPitchDeg;
            StickRollDeg = Mathf.Clamp(p.Roll, -1f, 1f) * StickMaxRollDeg;
            if (_stickPivot != null)
            {
                _stickPivot.localRotation = Quaternion.Euler(StickPitchDeg, 0f, StickRollDeg);
            }

            if (_throttleLeverPivot != null)
            {
                _throttleLeverPivot.localRotation = Quaternion.Euler(Mathf.Lerp(-24f, 24f, thr), 0f, 0f);
            }

            if (_abLamp != null)
            {
                Color c = p.Afterburner ? new Color(1.0f, 0.55f, 0.12f, 1f) : new Color(0.18f, 0.10f, 0.06f, 1f);
                _abMpb.SetColor(BaseColorId, c);
                _abLamp.SetPropertyBlock(_abMpb);
            }
        }

        private static void ApplyNumber(SevenSegDigit[] digits, int value)
        {
            int v = Mathf.Max(0, value);
            for (int i = digits.Length - 1; i >= 0; i--)
            {
                digits[i].SetDigit(v % 10);
                v /= 10;
            }
        }

        private static Transform BuildDial(
            string name,
            Transform parent,
            Vector3 localPos,
            float size,
            Mesh quadMesh,
            Mesh needleMesh,
            Material dialMat,
            Material needleMat)
        {
            var face = new GameObject(name);
            face.transform.SetParent(parent, false);
            face.transform.localPosition = localPos;
            face.transform.localScale = new Vector3(size, size, 1f);
            face.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var faceR = face.AddComponent<MeshRenderer>();
            faceR.sharedMaterial = dialMat;
            faceR.shadowCastingMode = ShadowCastingMode.Off;
            faceR.receiveShadows = false;

            var needlePivot = new GameObject(name + "_Needle").transform;
            needlePivot.SetParent(parent, false);
            needlePivot.localPosition = localPos + new Vector3(0f, 0f, -0.004f);
            needlePivot.localScale = Vector3.one * (size * 0.44f);
            needlePivot.gameObject.AddComponent<MeshFilter>().sharedMesh = needleMesh;
            var needleR = needlePivot.gameObject.AddComponent<MeshRenderer>();
            needleR.sharedMaterial = needleMat;
            needleR.shadowCastingMode = ShadowCastingMode.Off;
            needleR.receiveShadows = false;

            return needlePivot;
        }

        private static SevenSegDigit[] BuildReadout(
            string name,
            Transform parent,
            Vector3 center,
            int digitCount,
            float digitHeight,
            Mesh quadMesh,
            Material mat)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            group.localPosition = center;

            float w = digitHeight * 0.56f;
            float h = digitHeight;
            float pitchX = digitHeight * 0.78f;
            float startX = -0.5f * (digitCount - 1) * pitchX;
            float t = digitHeight * 0.14f;

            var digits = new SevenSegDigit[digitCount];
            for (int d = 0; d < digitCount; d++)
            {
                var digitRoot = new GameObject($"D{d}").transform;
                digitRoot.SetParent(group, false);
                digitRoot.localPosition = new Vector3(startX + d * pitchX, 0f, 0f);

                var seg = new SevenSegDigit();
                seg.Segments[0] = MakeSeg("a", digitRoot, new Vector3(0f,  h * 0.46f, 0f), new Vector3(w, t, 1f), quadMesh, mat);
                seg.Segments[1] = MakeSeg("b", digitRoot, new Vector3( w * 0.46f,  h * 0.23f, 0f), new Vector3(t, h * 0.44f, 1f), quadMesh, mat);
                seg.Segments[2] = MakeSeg("c", digitRoot, new Vector3( w * 0.46f, -h * 0.23f, 0f), new Vector3(t, h * 0.44f, 1f), quadMesh, mat);
                seg.Segments[3] = MakeSeg("d", digitRoot, new Vector3(0f, -h * 0.46f, 0f), new Vector3(w, t, 1f), quadMesh, mat);
                seg.Segments[4] = MakeSeg("e", digitRoot, new Vector3(-w * 0.46f, -h * 0.23f, 0f), new Vector3(t, h * 0.44f, 1f), quadMesh, mat);
                seg.Segments[5] = MakeSeg("f", digitRoot, new Vector3(-w * 0.46f,  h * 0.23f, 0f), new Vector3(t, h * 0.44f, 1f), quadMesh, mat);
                seg.Segments[6] = MakeSeg("g", digitRoot, Vector3.zero, new Vector3(w, t, 1f), quadMesh, mat);
                seg.SetDigit(0);
                digits[d] = seg;
            }
            return digits;
        }

        private static GameObject MakeSeg(string name, Transform parent, Vector3 pos, Vector3 scale, Mesh quadMesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        private static void AddStaticPart(string name, Transform parent, Vector3 pos, Quaternion rot, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private static Material CreateUnlitMat(Shader shader, string name, Color c, List<Object> owned)
        {
            var mat = new Material(shader) { name = name, enableInstancing = true };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            else mat.color = c;
            owned.Add(mat);
            return mat;
        }

        private static Mesh CreateQuadMesh(List<Object> owned)
        {
            var b = new AirMeshBuilder();
            var full = new AirAtlasRect(0f, 0f, 1f, 1f);
            // Quad mặt hướng về -Z (nhìn từ phía phi công).
            JetMeshes.AddOrientedQuad(b,
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                Vector3.back,
                full);
            Mesh m = b.ToMesh("Jet_CockpitQuad", false);
            owned.Add(m);
            return m;
        }

        private static Mesh CreateNeedleMesh(List<Object> owned)
        {
            var b = new AirMeshBuilder();
            var full = new AirAtlasRect(0f, 0f, 1f, 1f);
            b.AddTriangle(new Vector3(-0.08f, -0.10f, 0f), new Vector3(0f, 0.92f, 0f), new Vector3(0.08f, -0.10f, 0f), full);
            Mesh m = b.ToMesh("Jet_CockpitNeedle", false);
            owned.Add(m);
            return m;
        }

        private static Mesh CreateStickMesh(List<Object> owned)
        {
            var b = new JetSurf();
            b.Lathe(Vector3.zero, Vector3.up, new[] { new Vector2(0f, 0.045f), new Vector2(0.025f, 0.028f), new Vector2(0.06f, 0.014f) }, 14, JetSwatch.Dark);
            b.Lathe(new Vector3(0f, 0.05f, 0f), new Vector3(0f, 1f, 0.15f), new[] { new Vector2(0f, 0.016f), new Vector2(0.02f, 0.025f), new Vector2(0.09f, 0.022f), new Vector2(0.115f, 0.030f), new Vector2(0.14f, 0.018f), new Vector2(0.15f, 0.002f) }, 14, JetSwatch.Dark);
            b.Rod(new Vector3(-0.012f, 0.18f, 0.015f), new Vector3(-0.012f, 0.196f, -0.010f), 0.008f, 8, JetSwatch.Dark);
            Mesh m = b.ToMesh("Jet_CockpitStick");
            owned.Add(m);
            return m;
        }

        private static Mesh CreateLeverMesh(List<Object> owned)
        {
            var b = new JetSurf();
            b.Rod(Vector3.zero, new Vector3(0f, 0.09f, 0f), 0.014f, 10, JetSwatch.Dark);
            b.Rod(new Vector3(-0.035f, 0.10f, 0f), new Vector3(0.035f, 0.10f, 0f), 0.024f, 12, JetSwatch.Dark);
            Mesh m = b.ToMesh("Jet_CockpitLever");
            owned.Add(m);
            return m;
        }
    }
}

using System.Collections.Generic;
using TenTides.FxGuards;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Weapons
{
    /// <summary>
    /// Lửa đầu nòng nhiều lớp (VIS-FX-COMBAT, wave L):
    ///  - lõi chói (quầng HDR) sống 30–50 ms;
    ///  - cánh hoa / nón lửa theo lớp súng: AR/LMG 3–4 cánh + nón ngắn, shotgun nón rộng + nhiều cánh, bắn tỉa nón dài + 2 luồng lửa
    ///    ngang của phanh nòng, súng ngắn/SMG nhỏ; mỗi phát xoay ngẫu nhiên, dài/ngắn ±25 %, đôi khi mất một cánh;
    ///  - tia lửa nhỏ; khói mỏng mềm (Mat_Fx_Smoke, đã bỏ premultiply/preserve-specular) hồi sau; đèn chớp 40 ms.
    /// Góc 1: các lớp lửa vẽ trên layer viewmodel (<see cref="WeaponViewModel.DefaultViewLayer"/>) tại muzzle viewmodel nên không bị
    /// thế giới che và đúng chỗ đầu nòng súng trên tay; khói vẫn ở thế giới (được chiếu sáng, soft particles, mờ khi sát camera).
    /// Mọi hệ dựng một lần trong Prewarm, phát bằng Emit → 0 B GC mỗi phát.
    /// </summary>
    public sealed partial class WeaponFxPool
    {
        public const int MaxMuzzleCoreView = 32;
        public const int MaxMuzzlePetalView = 160;
        public const int MaxMuzzleSparkView = 96;
        public const int MaxMuzzleCoreWorld = 64;
        public const int MaxMuzzlePetalWorld = 320;

        private const string CfxFolder = "CombatFx/";
        /// <summary>Hệ số cỡ lửa nòng góc 1 / góc 3 so với bảng <see cref="ShapeOf"/>.</summary>
        public const float ViewFlashScale = 1.5f;
        public const float WorldFlashScale = 1.35f;
        private ParticleSystem _cfxCoreView, _cfxPetalView, _cfxSparkView, _cfxCoreWorld, _cfxPetalWorld, _cfxSparkWorld;

        /// <summary>Số hạt lửa nòng phát ở phát bắn gần nhất (lõi, cánh, tia lửa, khói) — cho test/ảnh.</summary>
        public int LastMuzzleCores { get; private set; }
        public int LastMuzzlePetals { get; private set; }
        public int LastMuzzleSparks { get; private set; }
        public int LastMuzzleSmoke { get; private set; }
        public bool LastMuzzleOnViewLayer { get; private set; }

        public ParticleSystem MuzzleCoreViewPs => _cfxCoreView;
        public ParticleSystem MuzzlePetalViewPs => _cfxPetalView;
        public ParticleSystem MuzzleSparkViewPs => _cfxSparkView;
        public ParticleSystem MuzzleCoreWorldPs => _cfxCoreWorld;
        public ParticleSystem MuzzlePetalWorldPs => _cfxPetalWorld;

        /// <summary>Tổng trần hạt của mọi hệ trong pool súng (lửa nòng, khói, va chạm, máu).</summary>
        public int TotalMaxParticles
        {
            get
            {
                int n = 0;
                ParticleSystem[] all = { _muzzleStarPs, _muzzleSmokePs, _sparksPs, _dustPs, _debrisPs, _splinterPs, _splashPs, _bloodMistPs, _bloodDropsPs,
                    _cfxCoreView, _cfxPetalView, _cfxSparkView, _cfxCoreWorld, _cfxPetalWorld, _cfxSparkWorld };
                for (int i = 0; i < all.Length; i++) if (all[i] != null) n += all[i].main.maxParticles;
                return n;
            }
        }

        /// <summary>Mật độ hạt theo mức đồ hoạ (Thấp 0,5). Đặt được trong test.</summary>
        public float DensityOverride { get; set; } = -1f;

        private float Density()
        {
            if (DensityOverride > 0f) return DensityOverride;
            GraphicsQuality q = GameSettings.Current.quality;
            return q == GraphicsQuality.Low ? 0.5f : (q == GraphicsQuality.High ? 1.2f : 1f);
        }

        private static int Dn(int n, float d) => n <= 0 ? 0 : Mathf.Max(1, Mathf.RoundToInt(n * d));

        private void MuzzleLayersSetup()
        {
            int view = WeaponViewModel.DefaultViewLayer;
            Material flashView = Resources.Load<Material>(CfxFolder + "Mat_Cfx_FlashView");
            Material glowView = Resources.Load<Material>(CfxFolder + "Mat_Cfx_GlowView");
            Material flashWorld = Resources.Load<Material>(CfxFolder + "Mat_Cfx_FlashWorld");
            Material spark = Resources.Load<Material>(CfxFolder + "Mat_Cfx_Spark");
            if (flashView == null || flashWorld == null) return; // chưa sinh asset (CombatFxGenerator) → giữ lửa nòng cũ.

            Gradient fade = FadeGrad(1f, 0f, 0.85f, 0.45f, 0f, 1f);
            _cfxCoreView = MakeFlashPs("Pool_MuzzleCoreView", glowView != null ? glowView : flashView, MaxMuzzleCoreView, view, ParticleSystemRenderMode.Billboard, fade, tiles: false);
            _cfxPetalView = MakeFlashPs("Pool_MuzzlePetalView", flashView, MaxMuzzlePetalView, view, ParticleSystemRenderMode.Stretch, fade, tiles: true);
            _cfxSparkView = MakeFlashPs("Pool_MuzzleSparkView", spark != null ? spark : flashView, MaxMuzzleSparkView, view, ParticleSystemRenderMode.Stretch, FadeGrad(1f, 0f, 0f, 1f), tiles: false);
            _cfxCoreWorld = MakeFlashPs("Pool_MuzzleCoreWorld", flashWorld, MaxMuzzleCoreWorld, -1, ParticleSystemRenderMode.Billboard, fade, tiles: true);
            _cfxPetalWorld = MakeFlashPs("Pool_MuzzlePetalWorld", flashWorld, MaxMuzzlePetalWorld, -1, ParticleSystemRenderMode.Stretch, fade, tiles: true);
            // Hàng atlas (hàng 0 = trên cùng của texture = cánh/nón, hàng 1 = lõi) cố định theo hệ, không đổi lúc chạy.
            SetRow(_cfxCoreWorld, 1);
            SetRow(_cfxPetalView, 0);
            SetRow(_cfxPetalWorld, 0);
            // Tia lửa nòng: vệt ngắn (velocityScale nhỏ) để không kéo đuôi ngược về sau nòng ở khung đầu.
            _cfxSparkWorld = MakeFlashPs("Pool_MuzzleSparkWorld", spark != null ? spark : flashWorld, MaxMuzzleSparkView, -1, ParticleSystemRenderMode.Stretch, FadeGrad(1f, 0f, 0f, 1f), tiles: false);
            foreach (ParticleSystem sp in new[] { _cfxSparkView, _cfxSparkWorld })
            {
                var sr = sp.GetComponent<ParticleSystemRenderer>();
                sr.velocityScale = 0.008f;
                sr.lengthScale = 2f;
            }
        }

        private static Gradient FadeGrad(params float[] at)
        {
            var g = new Gradient();
            var ak = new GradientAlphaKey[at.Length / 2];
            for (int i = 0; i < ak.Length; i++) ak[i] = new GradientAlphaKey(at[i * 2], at[i * 2 + 1]);
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, ak);
            return g;
        }

        private ParticleSystem MakeFlashPs(string name, Material mat, int max, int layer, ParticleSystemRenderMode mode, Gradient fade, bool tiles)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            if (layer >= 0) go.layer = layer;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var em = ps.emission;
            em.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = fade;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 1.15f));
            if (tiles)
            {
                // Atlas 2×2 của cfx_flash: ô chọn theo startFrame lúc Emit qua randomSeed (frameOverTime = 0).
                var tsa = ps.textureSheetAnimation;
                tsa.enabled = true;
                tsa.mode = ParticleSystemAnimationMode.Grid;
                tsa.numTilesX = 2;
                tsa.numTilesY = 2;
                tsa.animation = ParticleSystemAnimationType.SingleRow;
                tsa.rowMode = ParticleSystemAnimationRowMode.Custom;
                tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
                tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 1.99f);
                tsa.cycleCount = 1;
            }

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = mode;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            psr.sortMode = ParticleSystemSortMode.None;
            psr.maxParticleSize = 1f; // wave M: 2 → 1 (không lớn hơn màn hình)
            if (mode == ParticleSystemRenderMode.Stretch)
            {
                psr.lengthScale = 1f;
                psr.velocityScale = 1f;
                psr.cameraVelocityScale = 0f;
            }

            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV,
            });
            ps.Play(false);
            return ps;
        }

        /// <summary>Chọn hàng atlas cfx_flash cho một hệ (chỉ gọi lúc dựng: đổi hàng khi đang chạy đổi cả hạt đang sống).</summary>
        private static void SetRow(ParticleSystem ps, int row)
        {
            var tsa = ps.textureSheetAnimation;
            if (tsa.rowIndex != row) tsa.rowIndex = row;
        }

        /// <summary>Hình lửa nòng theo lớp súng (độ dài m, số cánh…).</summary>
        private struct MuzzleShape
        {
            public float Core;
            public int Petals;
            public float PetalLen;
            public float PetalWidth;
            public float ConeLen;
            public float ConeWidth;
            public bool Brake;
            public int Sparks;
            public int Smoke;
            public float SmokeSize;
            public float Light;
            public float LightRange;
        }

        private static MuzzleShape ShapeOf(string cls)
        {
            switch (cls)
            {
                case "pistol":
                case "smg":
                    return new MuzzleShape { Core = 0.075f, Petals = 3, PetalLen = 0.07f, PetalWidth = 0.0525f, ConeLen = 0.09f, ConeWidth = 0.075f, Sparks = 2, Smoke = 1, SmokeSize = 0.06f, Light = 5f, LightRange = 6f };
                case "shotgun":
                    return new MuzzleShape { Core = 0.17f, Petals = 6, PetalLen = 0.15f, PetalWidth = 0.105f, ConeLen = 0.34f, ConeWidth = 0.3f, Sparks = 8, Smoke = 4, SmokeSize = 0.11f, Light = 12f, LightRange = 12f };
                case "sniper":
                    return new MuzzleShape { Core = 0.12f, Petals = 0, PetalLen = 0.26f, PetalWidth = 0.105f, ConeLen = 0.42f, ConeWidth = 0.165f, Brake = true, Sparks = 5, Smoke = 4, SmokeSize = 0.1f, Light = 12f, LightRange = 13f };
                case "dmr":
                    return new MuzzleShape { Core = 0.11f, Petals = 4, PetalLen = 0.13f, PetalWidth = 0.075f, ConeLen = 0.28f, ConeWidth = 0.135f, Sparks = 4, Smoke = 3, SmokeSize = 0.09f, Light = 10f, LightRange = 11f };
                case "launcher":
                    return new MuzzleShape { Core = 0.22f, Petals = 4, PetalLen = 0.2f, PetalWidth = 0.15f, ConeLen = 0.3f, ConeWidth = 0.3f, Sparks = 6, Smoke = 6, SmokeSize = 0.18f, Light = 14f, LightRange = 14f };
                default: // ar, lmg
                    return new MuzzleShape { Core = 0.10f, Petals = 4, PetalLen = 0.11f, PetalWidth = 0.0675f, ConeLen = 0.2f, ConeWidth = 0.112f, Sparks = 4, Smoke = 2, SmokeSize = 0.075f, Light = 8.5f, LightRange = 10f };
            }
        }

        /// <summary>Phát các lớp lửa nòng mới. Trả false nếu chưa có asset (dùng lửa nòng cũ).</summary>
        private bool EmitMuzzleLayers(Vector3 pos, Vector3 fwd, Vector3 right, Vector3 up, string cls, bool firstPerson, bool flashless, float nowSec)
        {
            if (_cfxCoreView == null || _cfxPetalWorld == null) return false;
            MuzzleShape s = ShapeOf(cls);
            float d = Density();
            bool view = firstPerson;
            ParticleSystem core = view ? _cfxCoreView : _cfxCoreWorld;
            ParticleSystem petals = view ? _cfxPetalView : _cfxPetalWorld;
            ParticleSystem sparks = view ? _cfxSparkView : _cfxSparkWorld;
            ParticleSystemRenderer petalsRenderer = petals != null ? petals.GetComponent<ParticleSystemRenderer>() : null;
            ParticleSystemRenderer sparksRenderer = sparks != null ? sparks.GetComponent<ParticleSystemRenderer>() : null;
            LastMuzzleOnViewLayer = view;
            LastMuzzleCores = 0;
            LastMuzzlePetals = 0;
            LastMuzzleSparks = 0;
            // Góc 1 phóng to hơn một chút (mắt sát báng súng, như mọi game FPS); góc 3 theo cỡ thật ×1,35 cho dễ thấy.
            float var = UnityEngine.Random.Range(0.8f, 1.25f) * (view ? ViewFlashScale : WorldFlashScale);

            if (!flashless)
            {
                // Lõi chói: 1 quầng (30–50 ms).
                _emitParams.position = pos + fwd * (s.Core * 0.25f);
                _emitParams.velocity = Vector3.zero;
                _emitParams.startSize = s.Core * 1.6f * var;
                _emitParams.startLifetime = UnityEngine.Random.Range(0.03f, 0.05f);
                _emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
                _emitParams.startColor = new Color(1f, 0.92f, 0.78f, 1f);
                core.Emit(_emitParams, 1);
                LastMuzzleCores = 1;

                // Nón lửa phía trước + cánh hoa quanh trục nòng (xoay ngẫu nhiên mỗi phát).
                LastMuzzlePetals += EmitPetal(petals, petalsRenderer, pos, fwd, s.ConeLen * var, s.ConeWidth * var);
                float spin = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                bool dropped = false; // tối đa một cánh bị bỏ mỗi phát (biến thiên hình dạng)
                for (int i = 0; i < s.Petals; i++)
                {
                    if (!dropped && s.Petals > 3 && UnityEngine.Random.value < 0.18f)
                    {
                        dropped = true;
                        continue;
                    }

                    float a = spin + i * (Mathf.PI * 2f / s.Petals) + UnityEngine.Random.Range(-0.25f, 0.25f);
                    Vector3 radial = right * Mathf.Cos(a) + up * Mathf.Sin(a);
                    Vector3 dir = (radial * 0.85f + fwd * UnityEngine.Random.Range(0.35f, 0.7f)).normalized;
                    float len = s.PetalLen * UnityEngine.Random.Range(0.75f, 1.25f) * var;
                    LastMuzzlePetals += EmitPetal(petals, petalsRenderer, pos + fwd * 0.01f, dir, len, s.PetalWidth * UnityEngine.Random.Range(0.8f, 1.15f) * var);
                }

                if (s.Brake)
                {
                    // Phanh nòng: hai luồng lửa ngang trái/phải.
                    for (int k = -1; k <= 1; k += 2)
                    {
                        Vector3 dir = (right * k + fwd * 0.18f).normalized;
                        LastMuzzlePetals += EmitPetal(petals, petalsRenderer, pos - fwd * 0.02f, dir, s.PetalLen * UnityEngine.Random.Range(0.85f, 1.2f) * var, s.PetalWidth * var);
                    }
                }

                if (sparks != null)
                {
                    if (!sparks.isPlaying) sparks.Play(false);
                    int n = Dn(s.Sparks, d);
                    for (int i = 0; i < n; i++)
                    {
                        Vector3 cone = (fwd + right * UnityEngine.Random.Range(-0.3f, 0.3f) + up * UnityEngine.Random.Range(-0.25f, 0.3f)).normalized;
                        _emitParams.position = pos + fwd * 0.03f;
                        _emitParams.velocity = cone * UnityEngine.Random.Range(5f, 11f);
                        _emitParams.startSize = UnityEngine.Random.Range(0.004f, 0.008f) * (view ? 1f : 2.2f);
                        _emitParams.startLifetime = UnityEngine.Random.Range(0.05f, 0.12f);
                        _emitParams.startColor = new Color(1f, 0.8f, 0.45f, 1f);
                        if (FxRenderGuard.IsValidStretchEmission(sparks, sparksRenderer, _emitParams)) sparks.Emit(_emitParams, 1);
                    }

                    LastMuzzleSparks = n;
                }

                SpawnMuzzleLight(pos + fwd * 0.12f, nowSec, s.Light * var, s.LightRange);
            }

            // Khói mỏng mềm hồi sau (thế giới, lit, mờ khi sát camera).
            LastMuzzleSmoke = 0;
            if (_muzzleSmokePs != null)
            {
                if (!_muzzleSmokePs.isPlaying) _muzzleSmokePs.Play(false);
                int n = Dn(flashless ? Mathf.Max(1, s.Smoke - 1) : s.Smoke, d);
                for (int i = 0; i < n; i++)
                {
                    Vector3 side = s.Brake ? right * (i % 2 == 0 ? 1f : -1f) * 0.8f : Vector3.zero;
                    _emitParams.position = pos + fwd * (0.05f + i * 0.04f) + UnityEngine.Random.insideUnitSphere * 0.015f;
                    _emitParams.velocity = (fwd * UnityEngine.Random.Range(0.6f, 1.4f) + side) + Vector3.up * UnityEngine.Random.Range(0.15f, 0.4f)
                        + right * UnityEngine.Random.Range(-0.2f, 0.2f);
                    _emitParams.startSize = s.SmokeSize * UnityEngine.Random.Range(0.8f, 1.25f);
                    _emitParams.startLifetime = UnityEngine.Random.Range(0.6f, 1.1f);
                    _emitParams.rotation = UnityEngine.Random.Range(0f, 360f);
                    _emitParams.startColor = new Color(0.82f, 0.82f, 0.84f, flashless ? 0.10f : 0.16f);
                    _muzzleSmokePs.Emit(_emitParams, 1);
                }

                LastMuzzleSmoke = n;
            }

            return true;
        }

        /// <summary>Một cánh/nón lửa: billboard kéo dài theo hướng <paramref name="dir"/>, gốc ở <paramref name="from"/>.</summary>
        private int EmitPetal(ParticleSystem ps, ParticleSystemRenderer renderer, Vector3 from, Vector3 dir, float len, float width)
        {
            if (len <= width) len = width * 1.05f;
            _emitParams.position = from + dir * (len * 0.5f);
            // Stretch: dài = startSize × lengthScale (1) + |v| × velocityScale (1) → |v| = len − width.
            _emitParams.velocity = dir * (len - width);
            _emitParams.startSize = width;
            _emitParams.startLifetime = UnityEngine.Random.Range(0.03f, 0.05f);
            _emitParams.rotation = 0f;
            _emitParams.startColor = new Color(1f, 0.82f, 0.6f, 1f);
            if (!FxRenderGuard.IsValidStretchEmission(ps, renderer, _emitParams)) return 0;
            ps.Emit(_emitParams, 1);
            return 1;
        }
    }
}

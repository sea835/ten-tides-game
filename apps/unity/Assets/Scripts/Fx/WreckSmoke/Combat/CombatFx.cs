using TenTides.FxGuards;
using UnityEngine;

namespace TenTides.WreckSmoke
{
    /// <summary>
    /// Hệ hạt khói lửa &amp; bom đạn dùng chung (VIS-FX-COMBAT, wave L): một vụ nổ gồm chớp lõi HDR (0–100 ms), quả cầu lửa flipbook nở
    /// trong 0–150 ms, vòng bụi/sóng xung kích sát đất, khói đen–xám lit cuộn bốc 4–8 s, bụi đất toả, tia lửa + mảnh văng có trọng lực
    /// và đèn chớp ngắn; cỡ theo <see cref="ExplosionProfile"/>. Xác xe/máy bay cháy dùng cùng hệ: lửa liếm + cột khói đen + tàn lửa.
    /// Mọi hệ hạt và đèn dựng sẵn một lần (<see cref="Prewarm"/>), phát bằng Emit nên 0 B GC mỗi vụ nổ; tổng hạt có trần
    /// <see cref="TotalMaxParticles"/>. Nhiều pool cùng nghe một BoomMessage (xe, máy bay, khí tài, phá huỷ) nên vụ nổ trùng chỗ và
    /// thời điểm (&lt; 1,2 m, &lt; 0,15 s) chỉ phát một lần.
    /// </summary>
    public sealed class CombatFx : MonoBehaviour
    {
        public const int MaxFlash = 32;
        public const int MaxFire = 256;
        public const int MaxSmoke = 384;
        public const int MaxDust = 256;
        public const int MaxRing = 16;
        public const int MaxSparks = 512;
        public const int MaxDebris = 192;
        public const int MaxWreckFire = 256;
        public const int MaxColumn = 320;
        public const int MaxEmbers = 192;
        public const int MaxLights = 4;
        public const int TotalMaxParticles = MaxFlash + MaxFire + MaxSmoke + MaxDust + MaxRing + MaxSparks + MaxDebris + MaxWreckFire + MaxColumn + MaxEmbers;
        /// <summary>
        /// Cạnh tối đa (m) của một hạt sau khi nhân đường cong kích thước theo đời hạt. Đo trong trận: hạt khói/vòng sóng của đạn pháo lên tới 26 m
        /// (RingRadius 13 × 2) và chớp lõi 20,3 m, phủ cả màn hình khi đứng gần (FX-BLACK-FIX, mục D).
        /// </summary>
        public const float MaxParticleMeters = 20f;
        /// <summary>Đỉnh đường cong kích thước (nhân với startSize) của từng hệ; dùng cho <see cref="CapSize"/>.</summary>
        public const float FlashPeak = 1.2f, FirePeak = 1.2f, SmokePeak = 2.7f, DustPeak = 2.3f, RingPeak = 1f, WreckFirePeak = 1f, ColumnPeak = 4.2f;
        /// <summary>Ngưỡng (90% MaxColumn) mà xác cháy ngừng thêm cụm khói mới.</summary>
        public const int ColumnSoftCap = MaxColumn * 9 / 10;
        public const float DedupeMeters = 1.2f;
        public const float DedupeSec = 0.15f;

        private struct LightSlot
        {
            public Light Light;
            public float Born;
            public float Duration;
            public float Peak;
        }

        private struct Recent
        {
            public Vector3 Pos;
            public float Time;
        }

        private static CombatFx _instance;

        private ParticleSystem _flash, _fire, _smoke, _dust, _ring, _sparks, _debris, _wreckFire, _column, _embers;
        private readonly LightSlot[] _lights = new LightSlot[MaxLights];
        private readonly Recent[] _recent = new Recent[8];
        private int _nextLight, _nextRecent;
        private ParticleSystem.EmitParams _ep;
        private uint _rng = 0x9E3779B9u;
        private float _clock;
        private bool _prewarmed;

        /// <summary>Số vụ nổ đã phát (bỏ qua bản trùng).</summary>
        public int ExplosionCount { get; private set; }
        /// <summary>Số lần gọi bị bỏ vì trùng vụ nổ vừa phát.</summary>
        public int DedupedCount { get; private set; }
        /// <summary>Số hạt phát ra ở vụ nổ gần nhất (theo lớp: lửa, khói, bụi, tia lửa, mảnh).</summary>
        public int LastFire { get; private set; }
        public int LastSmoke { get; private set; }
        public int LastDust { get; private set; }
        public int LastSparks { get; private set; }
        public int LastDebris { get; private set; }
        public int LastFlash { get; private set; }
        public int LastRing { get; private set; }
        public float Clock => _clock;
        public bool IsReady => _prewarmed && _smoke != null;

        public ParticleSystem FlashPs => _flash;
        public ParticleSystem FirePs => _fire;
        public ParticleSystem SmokePs => _smoke;
        public ParticleSystem DustPs => _dust;
        public ParticleSystem RingPs => _ring;
        public ParticleSystem SparksPs => _sparks;
        public ParticleSystem DebrisPs => _debris;
        public ParticleSystem WreckFirePs => _wreckFire;
        public ParticleSystem ColumnPs => _column;
        public ParticleSystem EmbersPs => _embers;

        /// <summary>Hệ dùng chung (tự tạo GameObject "CombatFx" lần đầu; trong Play mode sống qua đổi cảnh).</summary>
        public static CombatFx Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindFirstObjectByType<CombatFx>();
                    if (_instance == null)
                    {
                        var go = new GameObject("CombatFx");
                        if (Application.isPlaying) DontDestroyOnLoad(go);
                        _instance = go.AddComponent<CombatFx>();
                    }

                    _instance.Prewarm();
                }

                return _instance;
            }
        }

        public int LiveParticles
        {
            get
            {
                if (!_prewarmed) return 0;
                return Count(_flash) + Count(_fire) + Count(_smoke) + Count(_dust) + Count(_ring) + Count(_sparks) + Count(_debris)
                    + Count(_wreckFire) + Count(_column) + Count(_embers);
            }
        }

        public int ActiveLights
        {
            get
            {
                int n = 0;
                for (int i = 0; i < MaxLights; i++) if (_lights[i].Light != null && _lights[i].Light.gameObject.activeSelf) n++;
                return n;
            }
        }

        /// <summary>
        /// Cục đất văng (W28): 32 tam giác, rộng ~1 đơn vị, bán kính nhiễu và màu đỉnh loang để nhìn gần không còn là
        /// khối đa diện phẳng một màu. Vertex colour nhân với màu hạt.
        /// </summary>
        public static Mesh ClodMesh()
        {
            var rng = new System.Random(28);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var radius = new System.Collections.Generic.Dictionary<Vector3, (Vector3 p, Color c)>();
            var verts = new System.Collections.Generic.List<Vector3>(96);
            var cols = new System.Collections.Generic.List<Color>(96);
            (Vector3 p, Color c) At(Vector3 d)
            {
                d = d.normalized;
                var key = new Vector3(Mathf.Round(d.x * 100f), Mathf.Round(d.y * 100f), Mathf.Round(d.z * 100f));
                if (!radius.TryGetValue(key, out (Vector3 p, Color c) v))
                {
                    float shade = R(0.6f, 1.2f);
                    radius[key] = v = (Vector3.Scale(d, new Vector3(0.5f, 0.38f, 0.5f)) * R(0.6f, 1.25f), new Color(shade, shade * R(0.94f, 1f), shade * R(0.88f, 1f), 1f));
                }
                return v;
            }
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                (Vector3 p, Color col) x = At(a), y = At(b), z = At(c);
                if (Vector3.Dot(Vector3.Cross(y.p - x.p, z.p - x.p), x.p + y.p + z.p) < 0f) (y, z) = (z, y);
                verts.Add(x.p); verts.Add(y.p); verts.Add(z.p);
                cols.Add(x.col); cols.Add(y.col); cols.Add(z.col);
            }
            // Bát diện chia một lần: 8 mặt x 4 = 32 tam giác, đủ cho cục vài cm.
            for (int i = 0; i < 8; i++)
            {
                Vector3 x = (i & 1) == 0 ? Vector3.right : Vector3.left;
                Vector3 y = (i & 2) == 0 ? Vector3.up : Vector3.down;
                Vector3 z = (i & 4) == 0 ? Vector3.forward : Vector3.back;
                Vector3 xy = (x + y).normalized, yz = (y + z).normalized, zx = (z + x).normalized;
                Tri(x, xy, zx); Tri(xy, y, yz); Tri(zx, yz, z); Tri(xy, yz, zx);
            }
            var tris = new int[verts.Count];
            for (int i = 0; i < tris.Length; i++) tris[i] = i;
            var m = new Mesh { name = "Clod", hideFlags = HideFlags.DontSave };
            m.SetVertices(verts);
            m.SetColors(cols);
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static int Count(ParticleSystem ps) => ps != null ? ps.particleCount : 0;

        private void Awake()
        {
            if (_instance == null) _instance = this;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void Update() => Step(Time.deltaTime);

        public void Prewarm()
        {
            if (_prewarmed) return;
            _prewarmed = true;
            Transform t = transform;
            Material smoke = CombatFxAssets.Mat(CombatFxAssets.SmokeLit);
            Material fire = CombatFxAssets.Mat(CombatFxAssets.Fire);
            Material glow = CombatFxAssets.Mat(CombatFxAssets.Glow);
            Material spark = CombatFxAssets.Mat(CombatFxAssets.Spark);
            Material ring = CombatFxAssets.Mat(CombatFxAssets.Ring);
            Material debris = CombatFxAssets.Mat(CombatFxAssets.Debris);
            Mesh chunk = ClodMesh();

            _flash = CombatFxBuild.Make(t, new CombatFxBuild.Spec
            {
                Name = "Cfx_Flash", Mat = glow, Max = MaxFlash, Sort = false,
                Size = CombatFxBuild.Curve(0f, 0.55f, 0.25f, 1f, 1f, 1.2f), Color = CombatFxBuild.Fade(1f, 0f, 0.8f, 0.3f, 0f, 1f),
            });
            _fire = CombatFxBuild.Make(t, new CombatFxBuild.Spec
            {
                Name = "Cfx_Fireball", Mat = fire, Max = MaxFire, Drag = 7f, Gravity = -0.12f, TilesX = 4, TilesY = 4, AnimateTiles = true, SpinDeg = 40f,
                Size = CombatFxBuild.Curve(0f, 0.3f, 0.18f, 1f, 1f, 1.2f),
                // Vàng trắng rất ngắn → cam cuộn → khói xám đen; không dừng ở đỏ sẫm.
                Color = CombatFxBuild.Grad(
                    new[] { new Color(1f, 1f, 0.9f), new Color(1f, 0.88f, 0.45f), new Color(0.76f, 0.52f, 0.2f), new Color(0.27f, 0.21f, 0.16f), new Color(0.1f, 0.09f, 0.085f) },
                    new[] { 0f, 0.12f, 0.32f, 0.55f, 1f }, new[] { 1f, 0.95f, 0.45f, 0f }, new[] { 0f, 0.3f, 0.6f, 0.9f }),
            });
            _smoke = CombatFxBuild.Make(t, new CombatFxBuild.Spec
            {
                Name = "Cfx_Smoke", Mat = smoke, Max = MaxSmoke, Drag = 1.1f, Gravity = -0.035f, TilesX = 4, TilesY = 4, SpinDeg = 14f, Lit = true,
                Size = CombatFxBuild.Curve(0f, 0.45f, 0.12f, 1f, 1f, 2.7f),
                Color = CombatFxBuild.Fade(0f, 0f, 1f, 0.05f, 0.8f, 0.5f, 0f, 1f),
            });
            _dust = CombatFxBuild.Make(t, new CombatFxBuild.Spec
            {
                Name = "Cfx_Dust", Mat = smoke, Max = MaxDust, Drag = 3.2f, Gravity = 0.02f, TilesX = 4, TilesY = 4, SpinDeg = 20f, Lit = true,
                Size = CombatFxBuild.Curve(0f, 0.5f, 0.2f, 1f, 1f, 2.3f),
                Color = CombatFxBuild.Fade(0f, 0f, 0.9f, 0.05f, 0.6f, 0.45f, 0f, 1f),
            });
            _ring = CombatFxBuild.Make(t, new CombatFxBuild.Spec
            {
                Name = "Cfx_GroundRing", Mat = ring, Max = MaxRing, Mode = ParticleSystemRenderMode.HorizontalBillboard, Sort = false, Lit = true, MaxScreenSize = 1.5f,
                Size = CombatFxBuild.Curve(0f, 0.12f, 0.35f, 0.8f, 1f, 1f), Color = CombatFxBuild.Fade(0.9f, 0f, 0.55f, 0.4f, 0f, 1f),
            });
            _sparks = CombatFxBuild.Make(t, new CombatFxBuild.Spec
            {
                Name = "Cfx_Sparks", Mat = spark, Max = MaxSparks, Mode = ParticleSystemRenderMode.Stretch, Gravity = 1f, Drag = 0.6f, Sort = false,
                LengthScale = 1.5f, VelocityScale = 0.025f, Color = CombatFxBuild.Fade(1f, 0f, 1f, 0.6f, 0f, 1f),
            });
            _debris = CombatFxBuild.Make(t, new CombatFxBuild.Spec
            {
                Name = "Cfx_Debris", Mat = debris, Max = MaxDebris, Mode = ParticleSystemRenderMode.Mesh, Mesh = chunk, Gravity = 1.5f, Drag = 0.15f, SpinDeg = 600f,
                Sort = false, Lit = true, Size = CombatFxBuild.Curve(0f, 1f, 0.85f, 1f, 1f, 0f),
            });
            _wreckFire = CombatFxBuild.Make(t, new CombatFxBuild.Spec
            {
                Name = "Cfx_WreckFire", Mat = fire, Max = MaxWreckFire, Drag = 1.2f, Gravity = -0.1f, TilesX = 4, TilesY = 4, AnimateTiles = true, SpinDeg = 30f,
                Size = CombatFxBuild.Curve(0f, 0.5f, 0.25f, 1f, 1f, 0.45f),
                Color = CombatFxBuild.Grad(
                    new[] { new Color(1f, 0.92f, 0.6f), new Color(0.9f, 0.56f, 0.2f), new Color(0.25f, 0.19f, 0.15f) },
                    new[] { 0f, 0.4f, 1f }, new[] { 0f, 1f, 0.55f, 0f }, new[] { 0f, 0.12f, 0.6f, 0.95f }),
            });
            _column = CombatFxBuild.Make(t, new CombatFxBuild.Spec
            {
                Name = "Cfx_WreckColumn", Mat = smoke, Max = MaxColumn, Drag = 0.35f, Gravity = -0.02f, TilesX = 4, TilesY = 4, SpinDeg = 10f, Lit = true,
                Size = CombatFxBuild.Curve(0f, 0.4f, 0.15f, 1f, 1f, 4.2f),
                Color = CombatFxBuild.Fade(0f, 0f, 0.95f, 0.06f, 0.7f, 0.55f, 0f, 1f),
            });
            _embers = CombatFxBuild.Make(t, new CombatFxBuild.Spec
            {
                Name = "Cfx_Embers", Mat = spark, Max = MaxEmbers, Mode = ParticleSystemRenderMode.Stretch, Gravity = -0.06f, Drag = 0.8f, Sort = false,
                LengthScale = 1.2f, VelocityScale = 0.02f, Color = CombatFxBuild.Fade(0f, 0f, 1f, 0.1f, 1f, 0.6f, 0f, 1f),
            });

            for (int i = 0; i < MaxLights; i++)
            {
                var lg = new GameObject("Cfx_Light_" + i);
                lg.transform.SetParent(t, false);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
                l.intensity = 0f;
                lg.SetActive(false);
                _lights[i].Light = l;
            }

            for (int i = 0; i < _recent.Length; i++) _recent[i].Time = -999f;
        }

        /// <summary>Tua đồng hồ nội bộ (đèn chớp, chống trùng). Play mode gọi trong Update; Edit mode (test, ảnh) gọi tay.</summary>
        public void Step(float dt)
        {
            _clock += Mathf.Max(0f, dt);
            for (int i = 0; i < MaxLights; i++)
            {
                ref LightSlot s = ref _lights[i];
                if (s.Light == null || !s.Light.gameObject.activeSelf) continue;
                float u = (_clock - s.Born) / s.Duration;
                if (u >= 1f)
                {
                    s.Light.intensity = 0f;
                    s.Light.gameObject.SetActive(false);
                    continue;
                }

                float k = 1f - u;
                s.Light.intensity = s.Peak * k * k * k;
                s.Light.color = Color.Lerp(new Color(1f, 0.42f, 0.16f), new Color(1f, 0.8f, 0.55f), k);
            }
        }

        /// <summary>startSize sao cho startSize × đỉnh đường cong ≤ <see cref="MaxParticleMeters"/>.</summary>
        public static float CapSize(float startSize, float curvePeak) => Mathf.Min(startSize, MaxParticleMeters / Mathf.Max(0.01f, curvePeak));

        private float R()
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return (_rng & 0xFFFFFF) / 16777216f;
        }

        private float R(float a, float b) => a + (b - a) * R();

        private Vector3 InSphere()
        {
            for (int i = 0; i < 6; i++)
            {
                var v = new Vector3(R() * 2f - 1f, R() * 2f - 1f, R() * 2f - 1f);
                if (v.sqrMagnitude <= 1f) return v;
            }

            return new Vector3(0f, 0.5f, 0f);
        }

        private bool IsDuplicate(Vector3 pos)
        {
            for (int i = 0; i < _recent.Length; i++)
            {
                if (_clock - _recent[i].Time <= DedupeSec && (_recent[i].Pos - pos).sqrMagnitude <= DedupeMeters * DedupeMeters) return true;
            }

            _recent[_nextRecent].Pos = pos;
            _recent[_nextRecent].Time = _clock;
            _nextRecent = (_nextRecent + 1) % _recent.Length;
            return false;
        }

        /// <summary>
        /// Một vụ nổ tại <paramref name="pos"/> (mặt đất hoặc điểm chạm). <paramref name="density"/>: 0,5 mức Thấp, 1 Vừa, 1,2 Cao.
        /// <paramref name="dustTint"/>: màu bụi theo bề mặt (mặc định đất). Trả false nếu trùng vụ vừa phát.
        /// </summary>
        public bool Explode(ExplosionKind kind, Vector3 pos, float density = 1f, Color? dustTint = null)
        {
            if (!_prewarmed) Prewarm();
            if (IsDuplicate(pos))
            {
                DedupedCount++;
                return false;
            }

            ExplosionProfile p = ExplosionProfile.Of(kind);
            ExplosionCount++;
            float R0 = p.FireRadius;
            Vector3 core = pos + Vector3.up * (R0 * 0.35f);

            // 1. Chớp lõi HDR (Mat_Cfx_Glow).
            LastFlash = EmitFlash(core, R0 * 3.2f, p.Flash, 0.07f, 0.11f, new Color(1f, 0.9f, 0.75f, 1f));

            // 2. Quả cầu lửa: hạt bắn ra 3–5 R/s, lực cản 7 → nở hết trong ~150 ms rồi bốc lên.
            int nFire = ExplosionProfile.Scaled(p.Fire, density);
            for (int i = 0; i < nFire; i++)
            {
                Vector3 d = InSphere();
                d.y = Mathf.Abs(d.y) * 0.8f + 0.1f;
                _ep.position = core + d * (R0 * 0.25f);
                _ep.velocity = d.normalized * (R0 * R(3f, 5f)) + Vector3.up * R(0.5f, 2f);
                _ep.startSize = CapSize(R0 * R(0.85f, 1.3f), FirePeak);
                _ep.startLifetime = R(0.35f, 0.7f);
                _ep.rotation = R(0f, 360f);
                float tint = R(0.6f, 1f); // hạt sáng/tối xen nhau cho quả cầu lửa cuộn, không thành một khối phẳng
                _ep.startColor = new Color(tint, tint, tint, 1f);
                _fire.Emit(_ep, 1);
            }

            LastFire = nFire;

            // 3. Khói đen–xám cuộn bốc (lit), sống 4–8 s.
            int nSmoke = ExplosionProfile.Scaled(p.Smoke, density);
            for (int i = 0; i < nSmoke; i++)
            {
                Vector3 d = InSphere();
                d.y = Mathf.Abs(d.y);
                float shade = p.SmokeShade * R(0.7f, 1.35f);
                _ep.position = core + d * (R0 * 0.55f);
                _ep.velocity = new Vector3(d.x * R0 * R(0.6f, 1.6f), R(1.2f, 3.4f) * (0.7f + R0 * 0.18f), d.z * R0 * R(0.6f, 1.6f));
                _ep.startSize = CapSize(R0 * R(0.9f, 1.4f), SmokePeak);
                _ep.startLifetime = R(p.SmokeLifeMin, p.SmokeLifeMax);
                _ep.rotation = R(0f, 360f);
                _ep.startColor = new Color(shade, shade * 0.96f, shade * 0.92f, R(0.75f, 0.95f));
                _smoke.Emit(_ep, 1);
            }

            LastSmoke = nSmoke;

            // 4. Bụi đất toả sát mặt đất + vòng sóng xung kích.
            Color dust = dustTint ?? new Color(0.50f, 0.43f, 0.34f, 1f);
            int nDust = ExplosionProfile.Scaled(p.Dust, density);
            for (int i = 0; i < nDust; i++)
            {
                float a = (i + R() * 0.7f) / Mathf.Max(1, nDust) * Mathf.PI * 2f;
                float sp = p.RingRadius * R(1.1f, 1.8f);
                _ep.position = pos + new Vector3(Mathf.Cos(a) * R0 * 0.3f, R(0.2f, 0.6f), Mathf.Sin(a) * R0 * 0.3f);
                _ep.velocity = new Vector3(Mathf.Cos(a) * sp, R(0.3f, 1.4f), Mathf.Sin(a) * sp);
                _ep.startSize = CapSize(R0 * R(0.55f, 0.9f), DustPeak);
                _ep.startLifetime = R(1.6f, 3.2f);
                _ep.rotation = R(0f, 360f);
                float sh = R(0.85f, 1.1f);
                _ep.startColor = new Color(dust.r * sh, dust.g * sh, dust.b * sh, R(0.55f, 0.8f));
                _dust.Emit(_ep, 1);
            }

            LastDust = nDust;
            LastRing = 0;
            if (p.RingRadius > 0f)
            {
                _ep.position = pos + Vector3.up * 0.08f;
                _ep.velocity = Vector3.zero;
                _ep.startSize = CapSize(p.RingRadius * 2f, RingPeak);
                _ep.startLifetime = 0.55f;
                _ep.rotation = R(0f, 360f);
                _ep.startColor = new Color(dust.r * 1.2f, dust.g * 1.2f, dust.b * 1.2f, 0.8f);
                _ring.Emit(_ep, 1);
                LastRing = 1;
            }

            // 5. Tia lửa + mảnh văng có trọng lực.
            int nSp = ExplosionProfile.Scaled(p.Sparks, density);
            ParticleSystemRenderer sparksRenderer = _sparks.GetComponent<ParticleSystemRenderer>();
            for (int i = 0; i < nSp; i++)
            {
                Vector3 d = InSphere();
                d.y = Mathf.Abs(d.y) + 0.15f;
                _ep.position = core;
                _ep.velocity = d.normalized * R(8f, 18f + R0 * 2f);
                _ep.startSize = R(0.03f, 0.07f);
                _ep.startLifetime = R(0.35f, 1.1f);
                _ep.startColor = Color.white;
                if (FxRenderGuard.IsValidStretchEmission(_sparks, sparksRenderer, _ep)) _sparks.Emit(_ep, 1);
            }

            LastSparks = nSp;
            int nDeb = ExplosionProfile.Scaled(p.Debris, density);
            for (int i = 0; i < nDeb; i++)
            {
                Vector3 d = InSphere();
                d.y = Mathf.Abs(d.y) + 0.35f;
                float sh = R(0.7f, 1.2f);
                _ep.position = pos + Vector3.up * 0.2f;
                _ep.velocity = d.normalized * R(5f, 10f + R0 * 1.5f);
                _ep.startSize = R(0.05f, 0.12f + R0 * 0.02f);
                _ep.startLifetime = R(1.0f, 2.4f);
                _ep.rotation3D = new Vector3(R(0f, 360f), R(0f, 360f), R(0f, 360f));
                _ep.startColor = new Color(dust.r * sh * 0.7f, dust.g * sh * 0.7f, dust.b * sh * 0.7f, 1f);
                _debris.Emit(_ep, 1);
            }

            _ep.rotation3D = Vector3.zero;
            LastDebris = nDeb;

            // 6. Đèn chớp mạnh, ngắn.
            SpawnLight(core + Vector3.up * (R0 * 0.3f), p.LightIntensity, p.LightRange, p.LightSec);
            return true;
        }

        /// <summary>Bom choáng: chớp trắng rất sáng + đèn trắng + chút khói trắng.</summary>
        public bool Flashbang(Vector3 pos, float density = 1f)
        {
            if (!_prewarmed) Prewarm();
            if (IsDuplicate(pos))
            {
                DedupedCount++;
                return false;
            }

            ExplosionCount++;
            Vector3 c = pos + Vector3.up * 0.4f;
            EmitFlash(c, 7f, 3, 0.12f, 0.2f, Color.white);
            int n = ExplosionProfile.Scaled(8, density);
            for (int i = 0; i < n; i++)
            {
                Vector3 d = InSphere();
                d.y = Mathf.Abs(d.y);
                _ep.position = c + d * 0.4f;
                _ep.velocity = d * R(1f, 3f) + Vector3.up * 0.6f;
                _ep.startSize = CapSize(R(1.2f, 2.0f), SmokePeak);
                _ep.startLifetime = R(2.5f, 4f);
                _ep.rotation = R(0f, 360f);
                _ep.startColor = new Color(0.85f, 0.85f, 0.85f, 0.55f);
                _smoke.Emit(_ep, 1);
            }

            int ns = ExplosionProfile.Scaled(20, density);
            ParticleSystemRenderer sparksRenderer = _sparks.GetComponent<ParticleSystemRenderer>();
            for (int i = 0; i < ns; i++)
            {
                Vector3 d = InSphere();
                _ep.position = c;
                _ep.velocity = d.normalized * R(4f, 9f);
                _ep.startSize = R(0.02f, 0.04f);
                _ep.startLifetime = R(0.15f, 0.35f);
                _ep.startColor = Color.white;
                if (FxRenderGuard.IsValidStretchEmission(_sparks, sparksRenderer, _ep)) _sparks.Emit(_ep, 1);
            }

            SpawnLight(c + Vector3.up, 120f, 26f, 0.22f, white: true);
            return true;
        }

        private int EmitFlash(Vector3 at, float size, int count, float lifeMin, float lifeMax, Color c)
        {
            for (int i = 0; i < count; i++)
            {
                _ep.position = at + InSphere() * (size * 0.05f);
                _ep.velocity = Vector3.zero;
                _ep.startSize = CapSize(size * R(0.8f, 1.15f), FlashPeak);
                _ep.startLifetime = R(lifeMin, lifeMax);
                _ep.rotation = R(0f, 360f);
                _ep.startColor = c;
                _flash.Emit(_ep, 1);
            }

            return count;
        }

        private void SpawnLight(Vector3 at, float peak, float range, float sec, bool white = false)
        {
            ref LightSlot s = ref _lights[_nextLight];
            _nextLight = (_nextLight + 1) % MaxLights;
            s.Born = _clock;
            s.Duration = Mathf.Max(0.05f, sec);
            s.Peak = peak;
            s.Light.transform.position = at;
            s.Light.range = range;
            s.Light.intensity = peak;
            s.Light.color = white ? Color.white : new Color(1f, 0.8f, 0.55f);
            s.Light.gameObject.SetActive(true);
        }

        /// <summary>
        /// Một nhịp cháy xác (gọi ~11 lần/s mỗi xác): 2 lưỡi lửa liếm, 1–2 cụm khói đen bốc thành cột cao (sống 6–9 s, nở ×4),
        /// thỉnh thoảng tàn lửa. <paramref name="size"/>: xe tăng ~1,15, jeep ~0,8, trực thăng ~0,9. <paramref name="burn"/>: 1 mới cháy → 0,15 sắp tắt.
        /// <paramref name="wind"/>: gió xz (m/s) đẩy cột khói.
        /// </summary>
        public void EmitWreckBurn(Vector3 origin, float size, float burn, Vector2 wind, float density = 1f)
        {
            if (!_prewarmed) Prewarm();
            float b = Mathf.Clamp01(burn);
            int flames = density < 0.75f ? 1 : 2;
            for (int i = 0; i < flames; i++)
            {
                if (R() > 0.35f + 0.65f * b) continue;
                _ep.position = origin + new Vector3(R(-0.6f, 0.6f) * size, R(-0.1f, 0.25f), R(-0.6f, 0.6f) * size);
                _ep.velocity = new Vector3(R(-0.3f, 0.3f) + wind.x * 0.2f, R(1.4f, 2.8f), R(-0.3f, 0.3f) + wind.y * 0.2f);
                _ep.startSize = CapSize(R(1.1f, 1.9f) * size * (0.55f + 0.45f * b), WreckFirePeak);
                _ep.startLifetime = R(0.45f, 0.85f);
                _ep.rotation = R(0f, 360f);
                _ep.startColor = Color.white;
                _wreckFire.Emit(_ep, 1);
            }

            int puffs = (density >= 1f && R() < 0.5f) ? 2 : 1;
            if (density < 0.75f && R() < 0.4f) puffs = 0;
            // Hệ gần đầy thì bỏ cụm mới thay vì để Emit bị cắt cụt; cột khói của các xác đang cháy tự thưa ra (đo: 634/640 khi 5 xác cháy).
            if (_column.particleCount >= ColumnSoftCap) puffs = 0;
            for (int i = 0; i < puffs; i++)
            {
                float dark = R(0.05f, 0.13f);
                _ep.position = origin + new Vector3(R(-0.4f, 0.4f) * size, 0.5f, R(-0.4f, 0.4f) * size);
                _ep.velocity = new Vector3(R(-0.25f, 0.25f) + wind.x * 0.55f, R(2.6f, 4.2f), R(-0.25f, 0.25f) + wind.y * 0.55f);
                _ep.startSize = CapSize(R(1.1f, 1.8f) * size, ColumnPeak);
                _ep.startLifetime = R(6f, 9f);
                _ep.rotation = R(0f, 360f);
                _ep.startColor = new Color(dark, dark * 0.97f, dark * 0.94f, R(0.7f, 0.9f) * (0.5f + 0.5f * b));
                _column.Emit(_ep, 1);
            }

            if (R() < 0.35f * b)
            {
                ParticleSystemRenderer embersRenderer = _embers.GetComponent<ParticleSystemRenderer>();
                _ep.position = origin + new Vector3(R(-0.3f, 0.3f), 0.3f, R(-0.3f, 0.3f));
                _ep.velocity = new Vector3(R(-1f, 1f) + wind.x * 0.5f, R(2.5f, 5f), R(-1f, 1f) + wind.y * 0.5f);
                _ep.startSize = R(0.025f, 0.05f);
                _ep.startLifetime = R(1f, 2f);
                _ep.startColor = Color.white;
                if (FxRenderGuard.IsValidStretchEmission(_embers, embersRenderer, _ep)) _embers.Emit(_ep, 1);
            }
        }

        /// <summary>Xoá mọi hạt và tắt đèn (đổi trận).</summary>
        public void ClearAll()
        {
            if (!_prewarmed) return;
            ParticleSystem[] all = { _flash, _fire, _smoke, _dust, _ring, _sparks, _debris, _wreckFire, _column, _embers };
            for (int i = 0; i < all.Length; i++) if (all[i] != null) all[i].Clear(false);
            for (int i = 0; i < MaxLights; i++) if (_lights[i].Light != null) _lights[i].Light.gameObject.SetActive(false);
        }
    }
}

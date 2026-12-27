using System.Collections.Generic;
using TenTides.Audio;
using TenTides.Core.Combat;
using TenTides.Core.Water;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Weapons
{
    /// <summary>
    /// Mọi hình ảnh đạn / bom / người chạm nước (W27). Nghe WaterEvents nên các pool khác chỉ cần phát sự kiện; riêng đạn của
    /// pool này gọi SpawnWaterBullet vì cần hướng bay. Hạt dùng vật liệu khói lit (nhận sáng trời, mềm khi cắt đất).
    /// </summary>
    public sealed partial class WeaponFxPool
    {
        public const int MaxWaterColumn = 320;
        public const int MaxWaterDrops = 768;
        public const int MaxWaterNeedles = 96;
        public const int MaxWaterMist = 96;
        public const int MaxWaterFoam = 192;
        public const int MaxWaterStain = 40;
        public const int MaxWaterRings = 64;
        public const int MaxWaterBubbles = 256;
        public const int WaterMaxParticles = MaxWaterColumn + MaxWaterDrops + MaxWaterNeedles + MaxWaterMist + MaxWaterFoam
            + MaxWaterStain + MaxWaterRings + MaxWaterBubbles;
        private const float G = 9.81f;
        private const int AtlasCell = 128;

        private static readonly Color White = new Color(0.93f, 0.96f, 0.98f, 0.92f);
        private static readonly Color Silt = new Color(0.6f, 0.57f, 0.49f, 0.92f);
        private static readonly Color Mud = new Color(0.5f, 0.42f, 0.3f, 0.95f);
        private static Texture2D[] _waterAtlas;

        private enum Later : byte { Ring, Curtain, Rain, Swell, Boil, Stain }

        private struct LaterSlot
        {
            public bool Active;
            public Later What;
            public float In;
            public Vector3 Pos;
            public float A, B;
            public Color Color;
        }

        // _splashPs (khai báo ở tệp hub) là lõi cột nước.
        private ParticleSystem _waterDrops, _waterNeedles, _waterMist, _waterFoam, _waterStain, _waterRings, _waterBubbles;
        private readonly LaterSlot[] _later = new LaterSlot[64];
        private readonly WaterWakeTracker _wakes = new WaterWakeTracker();
        private int _nextLater;
        private double _waterClock;
        private bool _ownWaterEvent;

        public ParticleSystem WaterDropsPs => _waterDrops;
        public ParticleSystem WaterFoamPs => _waterFoam;
        public ParticleSystem WaterBubblesPs => _waterBubbles;
        public ParticleSystem WaterMistPs => _waterMist;
        public ParticleSystem WaterRingsPs => _waterRings;
        public ParticleSystem WaterStainPs => _waterStain;
        public ParticleSystem WaterNeedlesPs => _waterNeedles;

        private static Texture2D Atlas(WaterSprite kind)
        {
            _waterAtlas ??= new Texture2D[6];
            Texture2D tex = _waterAtlas[(int)kind];
            if (tex != null) return tex;
            int w = AtlasCell * WaterImpactAtlas.Columns, h = AtlasCell * WaterImpactAtlas.Rows;
            byte[] alpha = WaterImpactAtlas.Bake(kind, AtlasCell);
            var px = new Color32[alpha.Length];
            for (int i = 0; i < alpha.Length; i++) px[i] = new Color32(255, 255, 255, alpha[i]);
            tex = new Texture2D(w, h, TextureFormat.RGBA32, true)
            {
                name = "WaterFx_" + kind,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave, // dùng chung mọi pool, sống suốt app
            };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return _waterAtlas[(int)kind] = tex;
        }

        /// <summary>Nhân bản vật liệu khói lit (giữ nguyên keyword nên biến thể shader đã có trong bản build), chỉ đổi ảnh.</summary>
        private Material WaterMaterial(Material lit, WaterSprite kind)
        {
            var m = new Material(lit) { name = "WaterFx_" + kind };
            m.SetTexture("_BaseMap", Atlas(kind));
            m.SetTexture("_BumpMap", null); // pháp tuyến phẳng: normal map khói không khớp ảnh mới
            _ownedFallbacks.Add(m);
            return m;
        }

        private void WaterSetup()
        {
            Material lit = Resources.Load<Material>("Mat_Fx_SmokeLit");
            if (lit == null) lit = splashMat != null ? splashMat : _bloodMat;
            Material clump = WaterMaterial(lit, WaterSprite.Clump);

            _splashPs = WaterSystem("Pool_WaterColumnPs", clump, MaxWaterColumn, ParticleSystemRenderMode.Billboard, 1f, 0.7f, 1.5f);
            _waterDrops = WaterSystem("Pool_WaterDropsPs", WaterMaterial(lit, WaterSprite.Spray), MaxWaterDrops, ParticleSystemRenderMode.Stretch, 1f, 1f, 0.9f);
            _waterNeedles = WaterSystem("Pool_WaterNeedlePs", WaterMaterial(lit, WaterSprite.Needle), MaxWaterNeedles, ParticleSystemRenderMode.VerticalBillboard, 0f, 1f, 1f);
            _waterMist = WaterSystem("Pool_WaterMistPs", WaterMaterial(lit, WaterSprite.Silt), MaxWaterMist, ParticleSystemRenderMode.Billboard, 0.04f, 0.7f, 1.8f);
            _waterFoam = WaterSystem("Pool_WaterFoamPs", WaterMaterial(lit, WaterSprite.Lace), MaxWaterFoam, ParticleSystemRenderMode.HorizontalBillboard, 0f, 0.8f, 1.5f);
            _waterStain = WaterSystem("Pool_WaterStainPs", WaterMaterial(lit, WaterSprite.Silt), MaxWaterStain, ParticleSystemRenderMode.HorizontalBillboard, 0f, 0.55f, 1.5f);
            _waterRings = WaterSystem("Pool_WaterRingPs", WaterMaterial(lit, WaterSprite.Hoop), MaxWaterRings, ParticleSystemRenderMode.HorizontalBillboard, 0f, 0.1f, 1f);
            _waterBubbles = WaterSystem("Pool_WaterBubblePs", clump, MaxWaterBubbles, ParticleSystemRenderMode.Billboard, -0.05f, 0.7f, 1.3f);

            _waterStain.GetComponent<ParticleSystemRenderer>().sortingFudge = 20f; // vẽ trước, bọt nằm trên vệt bùn

            var needle = _waterNeedles.main;
            needle.startSize3D = true;
            var grow = _waterNeedles.sizeOverLifetime; // vọt lên rất nhanh rồi thắt lại
            grow.separateAxes = true;
            grow.x = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.6f));
            grow.y = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.75f)));
            grow.z = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Constant(0f, 1f, 1f));

            WaterEvents.Hit -= OnWaterHit;
            WaterEvents.Hit += OnWaterHit;
        }

        private ParticleSystem WaterSystem(string name, Material mat, int max, ParticleSystemRenderMode mode, float gravity, float sizeFrom, float sizeTo)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            // Mỗi hạt lấy ngẫu nhiên một hàng (biến thể), chạy qua các cột (xói dần) theo tuổi.
            var tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = WaterImpactAtlas.Columns;
            tsa.numTilesY = WaterImpactAtlas.Rows;
            tsa.animation = ParticleSystemAnimationType.SingleRow;
            tsa.rowMode = ParticleSystemAnimationRowMode.Random;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 0.999f));

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, sizeFrom, 1f, sizeTo));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.04f), new GradientAlphaKey(0.9f, 0.65f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode;
            if (mode == ParticleSystemRenderMode.Stretch)
            {
                r.lengthScale = 2.2f;
                r.velocityScale = 0.1f;
            }
            if (mode != ParticleSystemRenderMode.VerticalBillboard) r.flip = new Vector3(0.5f, 0.5f, 0f);
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 2f;
            r.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Tangent,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.UV2,
                ParticleSystemVertexStream.AnimBlend,
            });
            ps.Clear(false);
            ps.Play(false);
            return ps;
        }

        private void Put(ParticleSystem ps, Vector3 pos, Vector3 vel, float size, float life, Color color)
        {
            if (!ps.isPlaying) ps.Play(false);
            _emitParams.position = pos;
            _emitParams.velocity = vel;
            _emitParams.startSize = size;
            _emitParams.startLifetime = life;
            _emitParams.rotation = Random.value * 360f;
            _emitParams.startColor = color;
            ps.Emit(_emitParams, 1);
        }

        private static float R(float a, float b) => Random.Range(a, b);

        private static Vector3 Around(float angle) => new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));

        private static float SurfaceOr(float y) => WaterEvents.HasWater ? WaterEvents.SurfaceY : y;

        private void Ring(Vector3 at, float diameter, float life, float alpha)
        {
            Put(_waterRings, new Vector3(at.x, SurfaceOr(at.y) + 0.03f, at.z), Vector3.zero, Mathf.Min(20f, diameter), life, new Color(0.9f, 0.95f, 1f, alpha)); // sóng thật do lưới gợn vẽ, đây chỉ là gờ bọt mảnh
        }

        private void Foam(Vector3 at, float spread, int count, float size, float life)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 off = Around(R(0f, 6.283f)) * (spread * Mathf.Sqrt(Random.value));
                var p = new Vector3(at.x + off.x, SurfaceOr(at.y) + R(0.03f, 0.07f), at.z + off.z);
                Put(_waterFoam, p, off * R(0.1f, 0.25f), size * R(0.6f, 1.4f), life * R(0.5f, 1f), new Color(0.9f, 0.94f, 0.95f, R(0.5f, 0.8f)));
            }
        }

        private void Needle(Vector3 at, float height, float width, float life, Color color)
        {
            if (!_waterNeedles.isPlaying) _waterNeedles.Play(false);
            var e = new ParticleSystem.EmitParams
            {
                position = at + Vector3.up * (height * 0.5f),
                velocity = Vector3.zero,
                startSize3D = new Vector3(width, height, width),
                startLifetime = life,
                startColor = color,
            };
            _waterNeedles.Emit(e, 1);
        }

        private void Bubbles(Vector3 at, float spread, int count, float size)
        {
            float top = SurfaceOr(at.y);
            for (int i = 0; i < count; i++)
            {
                Vector3 p = at + Random.insideUnitSphere * spread;
                p.y = Mathf.Min(p.y, top - 0.05f);
                float rise = R(0.4f, 1.3f);
                // Tan trước khi vượt mặt nước.
                float life = Mathf.Min(R(0.3f, 1.6f), Mathf.Max(0.12f, (top - p.y) / rise));
                Put(_waterBubbles, p, new Vector3(R(-0.15f, 0.15f), rise, R(-0.15f, 0.15f)), size * R(0.4f, 1.2f), life, new Color(0.85f, 0.94f, 0.95f, 0.55f));
            }
        }

        private void Spray(Vector3 at, Vector3 vel, float size, Color color)
        {
            // Rơi trở lại mặt nước thì tắt.
            float life = Mathf.Clamp(2f * Mathf.Max(0f, vel.y) / G + 0.08f, 0.2f, 4.5f);
            Put(_waterDrops, at, vel, size, life, color);
        }

        /// <summary>
        /// Đạn chạm nước (point = chỗ xuyên mặt, hoặc đầu nòng khi bắn dưới nước), height = cao cột nước
        /// (<see cref="WaterImpact.BulletColumn"/>).
        /// </summary>
        public void SpawnWaterBullet(Vector3 point, Vector3 dir, float height)
        {
            if (!_prewarmed) Prewarm();
            LastImpactSurface = WeaponImpactSurface.Water;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.down;
            float sy = SurfaceOr(point.y);
            if (point.y >= sy - 0.05f)
            {
                _ownWaterEvent = true;
                WaterEvents.Raise(new WaterHit(point.x, sy, point.z, 0.15f + height * 0.1f, 0.03f + height * 0.02f, WaterHitKind.Bullet));
                _ownWaterEvent = false;
            }
            DrawWaterBullet(point, dir, height);
        }

        private void DrawWaterBullet(Vector3 point, Vector3 dir, float height)
        {
            float d = Density();
            float sy = SurfaceOr(point.y);
            float trail = 1f + Mathf.Min(1f, height * 0.4f);
            for (int i = 0, n = Dn(10, d); i < n; i++)
            {
                Vector3 p = point + dir * (trail * (i + Random.value) / n);
                if (p.y < sy - 0.05f) Bubbles(p, 0.03f, 1, 0.09f);
            }
            if (point.y < sy - 0.05f) return;

            var fwd = new Vector3(dir.x, 0f, dir.z);
            var at = new Vector3(point.x, sy + 0.02f, point.z);
            if (Mathf.Abs(dir.y) < WaterImpact.GrazingSin)
            {
                // Sượt: dải nước dài theo hướng đạn và viên nảy (chỉ hình).
                fwd.Normalize();
                for (int i = 0, n = Dn(14, d); i < n; i++)
                {
                    Spray(at + fwd * R(0f, 1.2f), fwd * R(2f, 11f) + new Vector3(R(-0.4f, 0.4f), R(0.6f, 2.4f), R(-0.4f, 0.4f)), R(0.04f, 0.09f), White);
                }
                _tracerGateArmed = false;
                SpawnTracer(at, at + new Vector3(dir.x, Mathf.Max(0.06f, -dir.y), dir.z).normalized * 14f, 220f, Time.realtimeSinceStartup, mine: false);
            }
            else
            {
                float tall = height * 0.65f; // súng trường ~0,85 m, đại liên ~1,6 m
                Needle(at, tall * R(0.85f, 1.1f), 0.07f + tall * 0.1f, R(0.3f, 0.4f), White);
                Needle(at, tall * R(0.45f, 0.65f), 0.1f + tall * 0.13f, 0.25f, White);
                Put(_splashPs, at + Vector3.up * 0.05f, Vector3.up * 0.6f, 0.12f + tall * 0.12f, 0.18f, White);
                float v = Mathf.Sqrt(2f * G * tall);
                for (int i = 0, n = Dn(3 + (int)(tall * 4f), d); i < n; i++)
                {
                    Spray(at, fwd * R(0f, 1.5f) + new Vector3(R(-0.5f, 0.5f), v * R(0.6f, 1.05f), R(-0.5f, 0.5f)), R(0.03f, 0.055f), White);
                }
            }
            Ring(at, 0.3f + height * 0.3f, 0.6f, 0.5f);
            Foam(at, 0.12f, 2, 0.18f + height * 0.08f, 1f);
        }

        /// <summary>Máu dưới nước: đám đỏ loang chậm thay cho tia bắn.</summary>
        private void SpawnWaterBlood(Vector3 point, bool headshot)
        {
            if (_bloodMistPs == null) return;
            if (!_bloodMistPs.isPlaying) _bloodMistPs.Play(false);
            float top = SurfaceOr(point.y);
            for (int i = 0, n = headshot ? 7 : 4; i < n; i++)
            {
                Vector3 p = point + Random.insideUnitSphere * 0.15f;
                p.y = Mathf.Min(p.y, top - 0.02f);
                Put(_bloodMistPs, p, Random.insideUnitSphere * 0.25f, R(0.25f, 0.5f), R(2.5f, 4f), Lit(new Color(0.45f, 0.02f, 0.02f, 0.6f)));
            }
        }

        private void OnWaterHit(WaterHit h)
        {
            if (this == null) // EditMode không gọi OnDestroy
            {
                WaterEvents.Hit -= OnWaterHit;
                return;
            }
            if (_ownWaterEvent || _waterDrops == null) return;
            var at = new Vector3(h.X, h.Y, h.Z);
            switch (h.Kind)
            {
                case WaterHitKind.Blast: DrawWaterBlast(at, h.Radius); break;
                case WaterHitKind.Body: DrawWaterBody(at, h.Radius, h.Strength); break;
                case WaterHitKind.Bullet: DrawWaterBullet(at, Vector3.down, WaterImpact.BulletColumn("lmg")); break;
                case WaterHitKind.Wake when h.Radius < 1f: DrawWake(at, h.Radius, h.Strength); break; // xe đã có bọt riêng
            }
        }

        private void DrawWaterBody(Vector3 at, float radius, float strength)
        {
            float d = Density();
            for (int i = 0, n = Dn(2 + (int)(strength * 50f), d); i < n; i++)
            {
                Vector3 dir = Around(R(0f, 6.283f));
                Spray(at + dir * (radius * 0.5f), dir * R(0.3f, 1f + strength * 3f) + Vector3.up * R(0.8f, 1.5f + strength * 6f), R(0.04f, 0.07f) + strength * 0.08f, White);
            }
            if (strength > 0.2f)
            {
                for (int i = 0, n = Dn(6, d); i < n; i++)
                {
                    Put(_splashPs, at, new Vector3(R(-0.8f, 0.8f), R(1f, 1f + strength * 5f), R(-0.8f, 0.8f)), radius * R(0.4f, 0.7f), R(0.35f, 0.65f), White);
                }
                Foam(at, radius * 1.2f, Dn(9, d), radius * 0.7f, 3f);
                Bubbles(at + Vector3.down * 0.4f, radius * 0.5f, Dn(12, d), 0.12f);
            }
            Ring(at, 0.3f + radius * 4f, 1f, 0.5f);

            AudioEngine audio = AudioEngine.Instance;
            if (audio == null || !Application.isPlaying) return;
            if (strength < 0.05f) audio.PlaySample("impact_water", at, 0.12f);
            else audio.PlayWaterSplash(at, 0.3f + strength * 2f);
        }

        private void DrawWake(Vector3 at, float radius, float strength)
        {
            float top = SurfaceOr(at.y);
            bool moving = _wakes.Step(at.x, at.z, _waterClock, out float dx, out float dz, out float speed);
            if (!moving)
            {
                Foam(at, radius, 4, radius * 0.6f, 1.2f);
                Ring(at, 1f, 0.9f, 0.45f);
                return;
            }

            speed = Mathf.Min(speed, 8f);
            float k = Mathf.Clamp01(speed / 5f);
            var fwd = new Vector3(dx, 0f, dz);
            var side = new Vector3(-dz, 0f, dx);
            var here = new Vector3(at.x, top + 0.05f, at.z);
            // Hai cánh: mỗi mảnh bọt trôi ngang dần nên vệt phía sau mở thành chữ V.
            for (int i = 0; i < 4; i++)
            {
                Vector3 back = here - fwd * (speed * 0.25f * i / 4f);
                for (int s = -1; s <= 1; s += 2)
                {
                    Put(_waterFoam, back + side * (s * (0.18f + i * 0.04f)), side * (s * (0.25f + speed * 0.18f)) - fwd * 0.1f,
                        R(0.28f, 0.45f) + k * 0.2f, R(1.3f, 2f), new Color(0.92f, 0.95f, 0.96f, 0.55f + 0.3f * k));
                }
            }
            // Nước dồn trước ống chân, bắn theo tốc độ.
            for (int i = 0, n = Dn(3 + (int)(speed * 2.5f), Density()); i < n; i++)
            {
                Spray(here + fwd * 0.15f + side * R(-0.18f, 0.18f),
                    fwd * (speed * R(0.3f, 0.8f)) + side * R(-0.7f, 0.7f) + Vector3.up * R(0.8f, 1.2f + speed * 0.45f), R(0.035f, 0.07f), White);
            }
            Put(_splashPs, here + fwd * 0.2f, fwd * (speed * 0.3f) + Vector3.up * (0.5f + k), 0.2f + 0.25f * k, 0.25f, White);
        }

        private void DrawWaterBlast(Vector3 center, float radius)
        {
            float top = SurfaceOr(center.y);
            float depth = top - center.y;
            var at = new Vector3(center.x, top + 0.05f, center.z);
            float d = Density();
            Camera cam = Camera.main;
            bool camUnder = cam != null && WaterImpact.Submerged(cam.transform.position.y);
            AudioEngine audio = Application.isPlaying ? AudioEngine.Instance : null;
            if (audio != null) audio.PlayWaterSplash(at, 2.4f);

            switch (WaterImpact.Classify(depth, radius))
            {
                case WaterBlastClass.Above:
                    for (int i = 0, n = Dn(48, d); i < n; i++)
                    {
                        Vector3 dir = Around(R(0f, 6.283f));
                        Spray(at + dir * R(0.3f, radius * 0.4f), dir * R(radius * 0.8f, radius * 1.8f) + Vector3.up * R(1f, 4f), R(0.1f, 0.3f), White);
                    }
                    Ring(at, radius * 2.2f, 0.9f, 0.7f);
                    Foam(at, radius * 0.6f, Dn(10, d), radius * 0.2f, 4f);
                    return;

                case WaterBlastClass.Shallow:
                    // Gần đáy thì hất cả bùn.
                    Color foot = Physics.Raycast(center + Vector3.up * 0.3f, Vector3.down, 1.1f, ~0, QueryTriggerInteraction.Ignore)
                        ? Color.Lerp(Silt, Mud, Mathf.Clamp01(depth / 1.2f))
                        : Color.Lerp(White, Silt, 0.6f);
                    Column(at, radius, WaterImpact.ColumnHeight(radius, depth), foot, d);
                    Bubbles(center + Vector3.up * 0.2f, radius * 0.3f, Dn(30, d), 0.2f);
                    Schedule(Later.Stain, 0.3f, at, radius, 0f, Color.white);
                    break;

                case WaterBlastClass.Deep:
                    Schedule(Later.Swell, 0.25f, at, radius, 0f, White);
                    Schedule(Later.Boil, 0.7f, at, radius, 0f, White);
                    Schedule(Later.Stain, 0.3f, at, radius, 0f, Color.white);
                    Bubbles(center, radius * 0.4f, Dn(70, d), 0.3f);
                    break;

                default:
                    return;
            }

            if (!camUnder || (cam.transform.position - center).sqrMagnitude > radius * radius * 16f) return;
            // Dưới nước: chớp đục trước mắt, chùm bọt nở, ù tai (snapshot Underwater đã bật sẵn theo tai nghe).
            Transform t = cam.transform;
            Put(_waterMist, t.position + t.forward * 1.2f, Vector3.zero, 4f, 0.45f, new Color(0.55f, 0.68f, 0.64f, 0.7f));
            Bubbles(center, radius * 0.6f, Dn(80, d), 0.22f);
            if (audio != null) audio.TriggerStun(2f, 0.6f);
        }

        private void Column(Vector3 at, float radius, float height, Color foot, float d)
        {
            float v = Mathf.Sqrt(2f * G * height);
            float waist = radius * 0.14f;
            // Lõi trắng đặc, rách mép: nhiều mảng nhỏ chồng nhau, chân nhuốm phù sa.
            for (int i = 0, n = Dn(Mathf.Min(100, 36 + (int)(height * 4f)), d); i < n; i++)
            {
                float k = Mathf.Lerp(0.2f, 0.95f, (i + Random.value) / n);
                Vector3 off = Around(R(0f, 6.283f)) * R(0f, waist);
                Put(_splashPs, at + off, off * 0.5f + Vector3.up * (v * k), (0.35f + height * 0.09f) * R(0.6f, 1.3f) * (1.2f - 0.4f * k),
                    (1.7f * v * k / G + 0.25f) * R(0.8f, 1.05f), Color.Lerp(foot, White, Mathf.Clamp01((k - 0.25f) * 2.2f)));
            }
            // Vòi và giọt kéo dài theo đường đạn đạo.
            for (int i = 0, n = Dn(Mathf.Min(170, 50 + (int)(height * 8f)), d); i < n; i++)
            {
                Vector3 off = Around(R(0f, 6.283f)) * R(0f, waist);
                float k = R(0.55f, 1.12f);
                Spray(at + off, off * R(0.5f, 1.6f) + Vector3.up * (v * k), R(0.1f, 0.22f) + height * 0.022f, White);
            }
            // Vành vương miện: màng nước mỏng nghiêng ra ngoài rồi vỡ thành giọt.
            float crown = Mathf.Sqrt(2f * G * Mathf.Max(1f, height * 0.22f));
            for (int i = 0, n = Dn(56, d); i < n; i++)
            {
                Vector3 dir = Around(i * 6.283f / n + R(-0.08f, 0.08f));
                Spray(at + dir * (radius * 0.2f), dir * (crown * R(0.45f, 0.8f)) + Vector3.up * (crown * R(0.6f, 1.15f)),
                    R(0.18f, 0.34f) + radius * 0.02f, Color.Lerp(White, foot, R(0f, 0.6f)));
            }
            // Giọt văng xiên lẻ.
            for (int i = 0, n = Dn(30, d); i < n; i++)
            {
                Vector3 dir = (Around(R(0f, 6.283f)) * R(0.35f, 0.9f) + Vector3.up).normalized;
                Spray(at, dir * (v * R(0.35f, 0.85f)), R(0.06f, 0.14f), White);
            }
            Ring(at, radius * 1.6f, 0.8f, 0.7f);
            Schedule(Later.Ring, 0.35f, at, radius * 2.2f, 0f, White);
            Schedule(Later.Ring, 0.8f, at, radius * 2.8f, 0f, White);
            Schedule(Later.Curtain, v / G * 0.75f, at, radius, height, foot);
            Schedule(Later.Rain, v / G * 1.6f, at, radius, 0f, White);
        }

        /// <summary>Sương trôi: mảng lớn, rất nhạt, thấp; không để mảng nào treo trên trời.</summary>
        private void Mist(Vector3 at, float spread, float height, int count, Color color)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 off = Around(R(0f, 6.283f)) * R(0f, spread);
                Put(_waterMist, at + off + Vector3.up * R(0.2f, height * 0.3f), off * 0.3f + new Vector3(R(-0.3f, 0.6f), R(0f, 0.4f), R(-0.3f, 0.3f)),
                    (0.6f + height * 0.2f) * R(0.7f, 1.3f), R(2.2f, 3.8f), new Color(color.r, color.g, color.b, R(0.14f, 0.24f)));
            }
        }

        private void Schedule(Later what, float inSec, Vector3 pos, float a, float b, Color color)
        {
            _later[_nextLater] = new LaterSlot { Active = true, What = what, In = inSec, Pos = pos, A = a, B = b, Color = color };
            _nextLater = (_nextLater + 1) % _later.Length;
        }

        private void StepWater(float dt)
        {
            _waterClock += dt;
            for (int i = 0; i < _later.Length; i++)
            {
                if (!_later[i].Active) continue;
                _later[i].In -= dt;
                if (_later[i].In > 0f) continue;
                _later[i].Active = false;
                LaterSlot s = _later[i];
                float d = Density();
                switch (s.What)
                {
                    case Later.Ring:
                        Ring(s.Pos, s.A, 1.4f, 0.45f);
                        break;
                    case Later.Stain: // đáy bị khuấy: vệt phù sa loang dần rồi tan
                        for (int k = 0; k < 6; k++)
                        {
                            Vector3 off = Around(R(0f, 6.283f)) * R(0f, s.A * 0.5f);
                            Put(_waterStain, new Vector3(s.Pos.x + off.x, SurfaceOr(s.Pos.y) + 0.02f + k * 0.002f, s.Pos.z + off.z), off * 0.08f,
                                s.A * R(0.6f, 1.1f), R(6f, 8f), new Color(0.46f, 0.39f, 0.27f, R(0.22f, 0.34f)));
                        }
                        break;
                    case Later.Curtain: // cột đổ xuống thành màn nước, sương ở lại
                        for (int k = 0, n = Dn(Mathf.Min(90, 24 + (int)(s.B * 4f)), d); k < n; k++)
                        {
                            Vector3 off = Around(R(0f, 6.283f)) * R(0f, s.A * 0.35f);
                            float y = s.B * R(0.25f, 0.8f);
                            Put(_waterDrops, s.Pos + off + Vector3.up * y, off * R(0.2f, 0.6f) + Vector3.down * R(1f, 4f), R(0.12f, 0.25f) + s.B * 0.015f,
                                Mathf.Sqrt(2f * y / G), new Color(White.r, White.g, White.b, 0.7f));
                        }
                        Mist(s.Pos, s.A * 0.45f, s.B, Dn(9, d), Color.Lerp(White, s.Color, 0.3f));
                        Foam(s.Pos, s.A * 0.6f, Dn(40, d), s.A * 0.35f, 8f); // bọt do nước rơi lại tạo ra, không có sẵn từ lúc nổ
                        break;
                    case Later.Rain: // đỉnh cột rơi lại thành mưa hạt và vòng gợn
                        for (int k = 0, n = Dn(30, d); k < n; k++)
                        {
                            Vector3 off = Around(R(0f, 6.283f)) * R(0f, s.A);
                            float fall = R(1f, s.A * 0.8f);
                            Put(_waterDrops, s.Pos + off + Vector3.up * fall, Vector3.down * R(1f, 3f), R(0.05f, 0.1f),
                                (Mathf.Sqrt(1f + 2f * G * fall) - 1f) / G, s.Color);
                        }
                        for (int k = 0, n = Dn(10, d); k < n; k++)
                        {
                            Ring(s.Pos + Around(R(0f, 6.283f)) * R(0f, s.A), R(0.4f, 1.2f), R(0.5f, 1f), 0.45f);
                        }
                        break;
                    case Later.Swell: // mặt nước phồng lên
                        for (int k = 0, n = Dn(20, d); k < n; k++)
                        {
                            Vector3 off = Around(R(0f, 6.283f)) * R(0f, s.A * 0.5f);
                            Put(_splashPs, s.Pos + off, off * 0.3f + Vector3.up * R(1.5f, 3.5f), s.A * R(0.12f, 0.22f), R(0.45f, 0.75f), s.Color);
                        }
                        Ring(s.Pos, s.A * 1.8f, 1.2f, 0.7f);
                        break;
                    case Later.Boil: // bọt sủi trào
                        for (int k = 0, n = Dn(50, d); k < n; k++)
                        {
                            Vector3 off = Around(R(0f, 6.283f)) * R(0f, s.A * 0.6f);
                            Spray(s.Pos + off, off * 0.3f + Vector3.up * R(1.5f, 5.5f), R(0.1f, 0.25f), s.Color);
                        }
                        Foam(s.Pos, s.A * 0.8f, Dn(26, d), s.A * 0.2f, 7f);
                        Ring(s.Pos, s.A * 2.4f, 1.6f, 0.6f);
                        break;
                }
            }
        }
    }
}

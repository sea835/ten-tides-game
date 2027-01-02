using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using TenTides.AirView;
using TenTides.Core.Protocol;
using TenTides.DestructionView;
using TenTides.FxGuards;
using TenTides.GadgetsView;
using TenTides.Net.Schema;
using TenTides.VehiclesView;
using TenTides.VFX.Editor;
using TenTides.Weapons;
using TenTides.WreckSmoke;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.FxCombat
{
    /// <summary>
    /// VIS-FX-COMBAT (wave L): texture khói mềm, cờ pha trộn (nguyên nhân ô vuông), vỏ đạn đúng cỡ, lửa nòng nhiều lớp trên layer
    /// viewmodel, lọc viên vạch + bề rộng tracer theo pixel, nổ theo loại đủ lớp, bỏ trùng vụ nổ giữa các pool, xác cháy giữ khói builder,
    /// 0 B GC mỗi phát bắn / vụ nổ, trần hạt, mức Thấp giảm hạt.
    /// </summary>
    public sealed class FxCombatTests
    {
        private readonly List<Object> _created = new List<Object>();

        private T Track<T>(T o) where T : Object
        {
            _created.Add(o);
            return o;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--) if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            _created.Clear();
            foreach (CombatFx fx in Object.FindObjectsByType<CombatFx>(FindObjectsSortMode.None)) Object.DestroyImmediate(fx.gameObject);
        }

        private static Color32[] ReadPng(string assetPath, out int w, out int h)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Assert.IsTrue(tex.LoadImage(File.ReadAllBytes(Path.GetFullPath(assetPath))), assetPath);
            w = tex.width;
            h = tex.height;
            Color32[] px = tex.GetPixels32();
            Object.DestroyImmediate(tex);
            return px;
        }

        private static int TileEdgeMaxAlpha(Color32[] px, int w, int tiles, int tx, int ty)
        {
            int t = w / tiles, ox = tx * t, oy = ty * t, max = 0;
            for (int k = 0; k < t; k++)
            {
                max = Math.Max(max, px[(oy) * w + ox + k].a);
                max = Math.Max(max, px[(oy + t - 1) * w + ox + k].a);
                max = Math.Max(max, px[(oy + k) * w + ox].a);
                max = Math.Max(max, px[(oy + k) * w + ox + t - 1].a);
            }

            return max;
        }

        /// <summary>Tua 1 ms để particleCount phản ánh hạt vừa Emit.</summary>
        private static int Live(ParticleSystem ps)
        {
            ps.Simulate(0.001f, true, false, false);
            return ps.particleCount;
        }

        private CombatFx NewCombatFx()
        {
            var go = Track(new GameObject("CombatFxTest"));
            var fx = go.AddComponent<CombatFx>();
            fx.Prewarm();
            return fx;
        }

        private WeaponFxPool NewWeaponPool()
        {
            var pool = Track(new GameObject("WeaponFxPoolFxCombat")).AddComponent<WeaponFxPool>();
            pool.Prewarm();
            return pool;
        }

        // ------------------------------------------------------------------ texture

        [Test]
        public void SmokeTexture_EveryTileHasZeroEdgeAlpha_AndIsRoundNotSquare()
        {
            Color32[] px = ReadPng(CombatFxGenerator.SmokeTex, out int w, out int h);
            Assert.AreEqual(w, h);
            int t = w / 4;
            for (int ty = 0; ty < 4; ty++)
            for (int tx = 0; tx < 4; tx++)
            {
                Assert.LessOrEqual(TileEdgeMaxAlpha(px, w, 4, tx, ty), 1, $"ô ({tx},{ty}) lộ mép quad");
                int filled = 0;
                for (int y = 0; y < t; y++)
                for (int x = 0; x < t; x++)
                    if (px[(ty * t + y) * w + tx * t + x].a > 8) filled++;
                float frac = filled / (float)(t * t);
                Assert.Less(frac, 0.7f, "cụm khói tròn (≤ π/4 của ô), không phủ kín ô vuông");
                Assert.Greater(frac, 0.2f, "cụm khói không quá nhỏ");
                Assert.Greater(px[(ty * t + t / 2) * w + tx * t + t / 2].a, 100, "giữa cụm đặc");
            }
        }

        [Test]
        public void FlashAndGlowTextures_HaveZeroEdgeAlpha()
        {
            Color32[] flash = ReadPng(CombatFxGenerator.FlashTex, out int fw, out _);
            for (int i = 0; i < 4; i++) Assert.LessOrEqual(TileEdgeMaxAlpha(flash, fw, 2, i % 2, i / 2), 1, "atlas lửa nòng ô " + i);
            Color32[] glow = ReadPng(CombatFxGenerator.GlowTex, out int gw, out _);
            Assert.LessOrEqual(TileEdgeMaxAlpha(glow, gw, 1, 0, 0), 1, "quầng sáng");
            Color32[] vm = ReadPng(CombatFxGenerator.ViewmodelFlashTex, out int vw, out _);
            Assert.LessOrEqual(TileEdgeMaxAlpha(vm, vw, 1, 0, 0), 1, "Fx_MuzzleFlash.png của viewmodel");
        }

        // ------------------------------------------------------------------ vật liệu (nguyên nhân ô vuông)

        [Test]
        public void SmokeMaterials_NoPremultiplyNorPreserveSpecular_SoRimNeverShowsAsSquare()
        {
            var mats = new List<Material>
            {
                AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Fx/Mat_Fx_Smoke.mat"),
                AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Fx/Mat_Fx_Dust.mat"),
                AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Fx/Resources/Mat_Fx_SmokeLit.mat"),
            };
            foreach (string n in CombatFxAssets.ParticleMaterials) mats.Add(CombatFxAssets.Mat(n));
            foreach (Material m in mats)
            {
                Assert.NotNull(m);
                Assert.IsFalse(m.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON"), m.name + ": premultiply + preserve specular → specular không nhân alpha → ô vuông");
                if (m.HasProperty("_BlendModePreserveSpecular")) Assert.AreEqual(0f, m.GetFloat("_BlendModePreserveSpecular"), m.name);
                Assert.IsTrue(m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"), m.name);
            }
        }

        [Test]
        public void CombatFxResources_LoadInBuild_WithUrpParticleShaders_AndSoftSmoke()
        {
            foreach (string n in CombatFxAssets.ParticleMaterials)
            {
                Material m = CombatFxAssets.Mat(n);
                Assert.NotNull(m, n + " phải nằm trong Resources/CombatFx");
                Assert.IsTrue(m.shader.isSupported, n);
                if (!n.StartsWith("Mat_Cfx_Smoke")) StringAssert.StartsWith("Universal Render Pipeline/Particles/", m.shader.name, n);
            }

            Material smoke = CombatFxAssets.Mat(CombatFxAssets.SmokeLit);
            Assert.AreEqual("TenTides/Fx/SmokeLit", smoke.shader.name, "khói lit rẻ: đèn ở đỉnh, không trở lại Particles/Lit (GPU 100+ ms khi khói che màn)");
            Assert.IsTrue(smoke.IsKeywordEnabled("_SOFTPARTICLES_ON"), "soft particles / depth fade");
            Assert.IsTrue(smoke.IsKeywordEnabled("_FADING_ON"), "mờ khi sát camera");
            Assert.IsTrue(smoke.IsKeywordEnabled("_NORMALMAP"));
            foreach (string mesh in new[] { CombatFxAssets.MeshCasingRifle, CombatFxAssets.MeshCasingPistol, CombatFxAssets.MeshShell, CombatFxAssets.MeshChunk })
                Assert.NotNull(CombatFxAssets.Mesh(mesh), mesh);
            Assert.AreEqual(2, CombatFxAssets.Mesh(CombatFxAssets.MeshShell).subMeshCount, "vỏ shotgun: đế đồng + thân nhựa");
            Material brass = CombatFxAssets.Mat(CombatFxAssets.Brass);
            Assert.AreEqual(1f, brass.GetFloat("_Metallic"), 1e-4f, "đồng thau PBR");
        }

        [Test]
        public void ExplosionFire_BlendsOverSky_AndClodsAreLumpy()
        {
            // Cộng sáng lên trời xanh ra hồng tím; lửa phải che nền.
            Material fire = CombatFxAssets.Mat(CombatFxAssets.Fire);
            Assert.AreEqual((float)UnityEngine.Rendering.BlendMode.SrcAlpha, fire.GetFloat("_SrcBlend"));
            Assert.AreEqual((float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha, fire.GetFloat("_DstBlend"));
            Color tint = fire.GetColor("_BaseColor"), want = TenTides.VFX.Editor.CombatFxGenerator.FireTint;
            Assert.AreEqual(want.r, tint.r, 1e-4f, "vật liệu lệch generator");
            Assert.AreEqual(want.g, tint.g, 1e-4f);
            Assert.AreEqual(want.b, tint.b, 1e-4f);
            // Đọc thẳng PNG (không qua importer): rìa từng ô và vùng đỏ sẫm phải trong suốt.
            var tex = new Texture2D(2, 2);
            Assert.IsTrue(tex.LoadImage(System.IO.File.ReadAllBytes("Assets/Textures/Fx/fx_fire_flipbook.png")));
            Color32[] px = tex.GetPixels32();
            int cell = tex.width / 4, rim = 0, dark = 0;
            for (int y = 0; y < tex.height; y++)
                for (int x = 0; x < tex.width; x++)
                {
                    Color32 c = px[y * tex.width + x];
                    int u = x % cell, v = y % cell;
                    if (u == 0 || v == 0 || u == cell - 1 || v == cell - 1) rim = Mathf.Max(rim, c.a);
                    if (c.g <= 38) dark = Mathf.Max(dark, c.a);
                }
            Assert.LessOrEqual(rim, 3, "rìa ô flipbook");
            Assert.LessOrEqual(dark, 3, "đỏ sẫm còn đục");
            UnityEngine.Object.DestroyImmediate(tex);
            Mesh clod = CombatFx.ClodMesh();
            Assert.AreEqual(96, clod.triangles.Length);
            var shades = new HashSet<float>();
            foreach (Color c in clod.colors) shades.Add(c.r);
            Assert.Greater(shades.Count, 8);
            UnityEngine.Object.DestroyImmediate(clod);
        }

        // ------------------------------------------------------------------ vỏ đạn

        [Test]
        public void CasingCaliber_MatchesRealCartridges()
        {
            void Check(string ammo, string cls, float lenMm, float diaMm, WeaponFxPool.CasingForm form)
            {
                WeaponFxPool.CasingCaliber c = WeaponFxPool.CaliberFor(ammo, cls);
                Assert.AreEqual(lenMm, c.Length * 1000f, 0.6f, ammo + "/" + cls + " dài");
                Assert.AreEqual(diaMm, c.Diameter * 1000f, 0.6f, ammo + "/" + cls + " đường kính");
                Assert.AreEqual(form, c.Form, ammo);
            }

            Check("556", "ar", 44.7f, 9.6f, WeaponFxPool.CasingForm.Rifle);
            Check("762", "ar", 38.7f, 11.35f, WeaponFxPool.CasingForm.Rifle);
            Check("762", "lmg", 53.7f, 12.4f, WeaponFxPool.CasingForm.Rifle);
            Check("12g", "shotgun", 70f, 20.5f, WeaponFxPool.CasingForm.Shotshell);
            Check("9mm", "pistol", 19.15f, 9.93f, WeaponFxPool.CasingForm.Pistol);
            Check("300", "sniper", 66.5f, 13f, WeaponFxPool.CasingForm.Rifle);
            Check(null, "smg", 19.15f, 9.93f, WeaponFxPool.CasingForm.Pistol);
        }

        [Test]
        public void SpawnCasing_RendersAtRealSize_AkmIs39mmNotAStick()
        {
            WeaponFxPool pool = NewWeaponPool();
            pool.SetShotAmmo("762", "ar");
            pool.SpawnCasing(new Vector3(0f, 1.5f, 0f), Vector3.right, Vector3.forward, 0f, 1f, 1f);
            pool.Step(1.01f, 0.01f, Vector3.zero, 0);
            Transform root = pool.transform.Find("Pool_Casings");
            Renderer live = null;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(false)) live = r;
            Assert.NotNull(live, "vỏ đang bay phải hiện");
            Mesh m = live.GetComponent<MeshFilter>().sharedMesh;
            Vector3 s = live.transform.localScale;
            float len = m.bounds.size.y * s.y, dia = m.bounds.size.x * s.x;
            Assert.AreEqual(0.0387f, len, 0.002f, "7,62×39 dài 38,7 mm");
            Assert.AreEqual(0.0114f, dia, 0.0015f, "đường kính ~11 mm");
            Assert.AreEqual(CombatFxAssets.Mat(CombatFxAssets.Brass), live.sharedMaterial, "đồng thau PBR");
        }

        // ------------------------------------------------------------------ lửa nòng + tracer

        [Test]
        public void MuzzleFx_FirstPerson_DrawsLayeredFlashOnViewmodelLayer_PerClass()
        {
            FxRenderGuard.ResetCounters();
            WeaponFxPool pool = NewWeaponPool();
            pool.SpawnMuzzleFx(Vector3.up, Vector3.forward, "ar", true, false, 1f);
            Assert.IsTrue(pool.LastMuzzleOnViewLayer);
            Assert.AreEqual(WeaponViewModel.DefaultViewLayer, pool.MuzzlePetalViewPs.gameObject.layer, "góc 1 vẽ trên layer viewmodel");
            Assert.AreEqual(1, pool.LastMuzzleCores);
            Assert.GreaterOrEqual(pool.LastMuzzlePetals, 3, "AR: nón + 3–4 cánh");
            Assert.Greater(pool.LastMuzzleSparks, 0);
            Assert.Greater(pool.LastMuzzleSmoke, 0);
            Assert.Greater(Live(pool.MuzzlePetalViewPs), 0);
            Assert.AreEqual(0, Live(pool.MuzzlePetalWorldPs), "góc 1 không vẽ lửa ở layer thế giới");

            pool.SpawnMuzzleFx(Vector3.up, Vector3.forward, "sniper", false, false, 2f);
            Assert.IsFalse(pool.LastMuzzleOnViewLayer);
            Assert.AreEqual(3, pool.LastMuzzlePetals, "bắn tỉa: nón dài + 2 luồng phanh nòng ngang");
            Assert.AreNotEqual(WeaponViewModel.DefaultViewLayer, pool.MuzzlePetalWorldPs.gameObject.layer);
            pool.SpawnMuzzleFx(Vector3.up, Vector3.forward, "shotgun", false, false, 3f);
            Assert.GreaterOrEqual(pool.LastMuzzlePetals, 6, "shotgun: nón rộng + ≥ 5 cánh");
            pool.SpawnMuzzleFx(Vector3.up, Vector3.forward, "ar", false, true, 4f);
            Assert.AreEqual(0, pool.LastMuzzlePetals, "giảm thanh/giấu lửa: không chớp");
            Assert.AreEqual(0, FxRenderGuard.RejectedCount(FxGuardSource.StretchParticle), "normal muzzle petals and sparks stay within guard limits");
        }

        [Test]
        public void Tracers_ArEveryFourth_SniperEveryShot_WidthIsPixelBased()
        {
            WeaponFxPool pool = NewWeaponPool();
            Assert.AreEqual(4, WeaponFxPool.TracerEvery("ar"));
            int before = pool.ActiveTracerCount;
            for (int i = 0; i < 12; i++)
            {
                pool.SpawnMuzzleFx(Vector3.up, Vector3.forward, "ar", false, false, 1f + i * 0.1f);
                pool.SpawnTracer(Vector3.up, new Vector3(0f, 1f, 200f), 715f, 1f + i * 0.1f, false);
            }

            Assert.AreEqual(3, pool.ActiveTracerCount - before, "12 viên AR → 3 viên vạch");
            Assert.AreEqual(9, pool.TracersSkipped);
            for (int i = 0; i < 3; i++)
            {
                pool.SpawnMuzzleFx(Vector3.up, Vector3.forward, "sniper", false, false, 5f);
                pool.SpawnTracer(Vector3.up, new Vector3(0f, 1f, 200f), 900f, 5f, true);
            }

            Assert.AreEqual(6, pool.ActiveTracerCount - before, "bắn tỉa mỗi phát một vệt");
            float pxPerM = 1080f / (2f * Mathf.Tan(35f * Mathf.Deg2Rad));
            Assert.AreEqual(10f * 2.6f / pxPerM, WeaponFxPool.TracerWidthAt(10f, 2.6f, pxPerM), 1e-4f);
            Assert.AreEqual(WeaponFxPool.TracerMinWidth, WeaponFxPool.TracerWidthAt(0.5f, 2.6f, pxPerM), 1e-5f, "sát mắt không thành que");
            Assert.AreEqual(WeaponFxPool.TracerMaxWidth, WeaponFxPool.TracerWidthAt(5000f, 2.6f, pxPerM), 1e-5f);
        }

        [Test]
        public void WeaponFx_ZeroGcPerShot_AndNoNewObjects()
        {
            WeaponFxPool pool = NewWeaponPool();
            Vector3 o = new Vector3(0f, 1.6f, 0f);
            float t = 1f;
            void Shot()
            {
                t += 0.1f;
                pool.SetShotAmmo("556", "ar");
                pool.SpawnMuzzleFx(o, Vector3.forward, "ar", true, false, t);
                pool.SpawnTracer(o, new Vector3(0f, 1.5f, 80f), 880f, t, true);
                pool.SpawnCasing(o, Vector3.right, Vector3.forward, 0f, 1f, t);
                pool.Step(t, 0.1f, o, 0);
            }

            for (int i = 0; i < 40; i++) Shot(); // làm nóng (GameSettings, khe vỏ đổi mesh lần đầu)
            int children = pool.GetComponentsInChildren<Transform>(true).Length;
            long g0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 50; i++) Shot();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - g0;
            Assert.AreEqual(0, bytes, "GC mỗi phát bắn");
            Assert.That(() => Shot(), Is.Not.AllocatingGCMemory());
            Assert.AreEqual(children, pool.GetComponentsInChildren<Transform>(true).Length, "không Instantiate khi bắn");
        }

        // ------------------------------------------------------------------ nổ

        [Test]
        public void Explosion_EveryKindHasAllLayers_SizedByKind()
        {
            CombatFx fx = NewCombatFx();
            int i = 0;
            foreach (ExplosionKind kind in new[] { ExplosionKind.Grenade, ExplosionKind.Mine, ExplosionKind.Shell, ExplosionKind.Rocket })
            {
                Assert.IsTrue(fx.Explode(kind, new Vector3(i++ * 30f, 0f, 0f)), kind.ToString());
                Assert.Greater(fx.LastFlash, 0, kind + " chớp lõi");
                Assert.Greater(fx.LastFire, 0, kind + " cầu lửa");
                Assert.Greater(fx.LastSmoke, 0, kind + " khói");
                Assert.Greater(fx.LastSparks, 0, kind + " tia lửa");
                Assert.Greater(fx.LastDebris, 0, kind + " mảnh văng");
                if (kind != ExplosionKind.Rocket)
                {
                    Assert.Greater(fx.LastDust, 0, kind + " bụi đất");
                    Assert.AreEqual(1, fx.LastRing, kind + " vòng sóng xung kích");
                }

                ExplosionProfile p = ExplosionProfile.Of(kind);
                Assert.GreaterOrEqual(p.SmokeLifeMin, 4f, "khói 4–8 s");
                Assert.LessOrEqual(p.SmokeLifeMax, 8f);
            }

            Assert.AreEqual(4f, ExplosionProfile.Of(ExplosionKind.Grenade).FireRadius * 2f, 0.01f, "lựu đạn ~4 m lửa");
            Assert.AreEqual(9.5f, ExplosionProfile.Of(ExplosionKind.Shell).FireRadius * 2f, 0.6f, "pháo ~10 m");
            Assert.Greater(fx.ActiveLights, 0, "đèn chớp");
            Assert.Greater(Live(fx.FirePs), 0);
            fx.Step(1f);
            Assert.AreEqual(0, fx.ActiveLights, "đèn chớp ngắn (< 0,3 s)");
        }

        [Test]
        public void BoomMessage_HeardByFourPools_DrawsOneExplosion()
        {
            var veh = Track(new GameObject("V")).AddComponent<VehicleFxPool>();
            var air = Track(new GameObject("A")).AddComponent<AirFxPool>();
            var gad = Track(new GameObject("G")).AddComponent<GadgetFxPool>();
            var des = Track(new GameObject("D")).AddComponent<DestructionWorld>();
            veh.Prewarm();
            air.Prewarm();
            gad.Prewarm();
            CombatFx fx = CombatFx.Instance; // có thể đã có từ test khác: đo theo hiệu
            int booms0 = fx.ExplosionCount, dup0 = fx.DedupedCount;
            var m = new BoomMessage { kind = BoomMessage.KindValues.Frag, x = 777.5, y = 0.1, z = -912.25 };
            veh.HandleBoom(m, 1f);
            air.HandleBoom(m, 1f);
            gad.HandleBoom(m, 1f);
            des.HandleBoom(m);
            Assert.AreEqual(booms0 + 1, fx.ExplosionCount, "một vụ nổ");
            Assert.AreEqual(dup0 + 3, fx.DedupedCount, "3 pool còn lại bị bỏ trùng");
            Assert.IsFalse(ExplosionProfile.KindOfBoom(BoomMessage.KindValues.Smoke, out _), "bom khói không phải quả cầu lửa");
            des.HandleBoom(new BoomMessage { kind = BoomMessage.KindValues.Smoke, x = -640, y = 0, z = 515 });
            Assert.AreEqual(booms0 + 1, fx.ExplosionCount);
        }

        [Test]
        public void Explosion_ZeroGc_AndParticleCeiling()
        {
            CombatFx fx = NewCombatFx();
            for (int i = 0; i < 5; i++) fx.Explode(ExplosionKind.Shell, new Vector3(i * 50f, 0f, 0f));
            fx.Step(1f);
            int n = 0;
            void Boom()
            {
                n++;
                fx.Explode(ExplosionKind.Grenade, new Vector3(n * 7f, 0f, 300f));
                fx.EmitWreckBurn(new Vector3(0f, 1f, -50f), 1f, 1f, Vector2.one);
                fx.Step(0.2f);
            }

            Boom();
            long g0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++) Boom();
            Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - g0, "GC mỗi vụ nổ");
            Assert.That(() => Boom(), Is.Not.AllocatingGCMemory());

            int sum = 0;
            foreach (ParticleSystem ps in fx.GetComponentsInChildren<ParticleSystem>(true)) sum += ps.main.maxParticles;
            Assert.AreEqual(CombatFx.TotalMaxParticles, sum);
            Assert.LessOrEqual(CombatFx.TotalMaxParticles, 4000, "trần hạt nổ + xác cháy");
            for (int i = 0; i < 300; i++) fx.Explode(ExplosionKind.Shell, new Vector3(i * 3f, 0f, 900f));
            Assert.LessOrEqual(fx.LiveParticles, CombatFx.TotalMaxParticles);
            Assert.LessOrEqual(NewWeaponPool().TotalMaxParticles, 3500, "trần hạt pool súng");
        }

        [Test]
        public void LowQuality_HalvesParticles_ForExplosionAndMuzzle()
        {
            CombatFx fx = NewCombatFx();
            fx.Explode(ExplosionKind.Shell, Vector3.zero, 1f);
            int fire = fx.LastFire, smoke = fx.LastSmoke, sparks = fx.LastSparks;
            fx.Explode(ExplosionKind.Shell, new Vector3(100f, 0f, 0f), ExplosionProfile.DensityOf("low"));
            Assert.AreEqual(0.5f, ExplosionProfile.DensityOf("low"));
            Assert.LessOrEqual(fx.LastFire, (fire + 1) / 2 + 1);
            Assert.LessOrEqual(fx.LastSmoke, (smoke + 1) / 2 + 1);
            Assert.LessOrEqual(fx.LastSparks, (sparks + 1) / 2 + 1);
            Assert.Greater(fx.LastSmoke, 0);

            WeaponFxPool pool = NewWeaponPool();
            pool.DensityOverride = 1f;
            pool.SpawnMuzzleFx(Vector3.up, Vector3.forward, "shotgun", false, false, 1f);
            int s1 = pool.LastMuzzleSparks, k1 = pool.LastMuzzleSmoke;
            pool.DensityOverride = 0.5f;
            pool.SpawnMuzzleFx(Vector3.up, Vector3.forward, "shotgun", false, false, 2f);
            Assert.AreEqual(s1 / 2, pool.LastMuzzleSparks, "tia lửa nòng mức Thấp");
            Assert.AreEqual(k1 / 2, pool.LastMuzzleSmoke, "khói nòng mức Thấp");
        }

        // ------------------------------------------------------------------ xác cháy

        [Test]
        public void VehicleWreck_KeepsBuilderSmokeRendererOn_HidesConeFlames_EmitsColumn()
        {
            var builder = new VehicleModelBuilder();
            try
            {
                var go = Track(new GameObject("WreckPool"));
                var vw = go.AddComponent<VehicleWorld>();
                var pool = go.AddComponent<VehicleFxPool>();
                pool.Prewarm();
                VehicleVisualRefs tank = builder.Build("wreck_t", "tank", "blue", true);
                Track(tank.Root);
                var entries = (Dictionary<string, VehicleWorld.VehicleEntry>)typeof(VehicleWorld)
                    .GetField("_entries", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vw);
                entries["wreck_t"] = new VehicleWorld.VehicleEntry { Id = "wreck_t", RawKind = "tank", Kind = "tank", Visuals = tank, State = new VehicleState { hp = 0 } };
                for (int i = 0; i < 30; i++)
                {
                    float t = 10f + i * 0.1f;
                    VehicleModelBuilder.AnimateWreckFire(tank, true, 1f, 2.2f, t);
                    pool.Step(t, null);
                }

                Assert.IsTrue(tank.SmokePs.GetComponent<ParticleSystemRenderer>().enabled, "khói builder dưới WreckFireRoot phải hiện");
                Assert.Greater(tank.SmokePs.particleCount, 0);
                foreach (Renderer r in tank.FlameGroup.GetComponentsInChildren<Renderer>(true)) Assert.IsFalse(r.enabled, "nón lửa primitive thay bằng lửa hạt");
                CombatFx fx = CombatFx.Instance;
                Assert.Greater(Live(fx.ColumnPs), 0, "cột khói đen");
                Assert.Greater(Live(fx.WreckFirePs), 0, "lửa liếm");
            }
            finally
            {
                builder.Dispose();
            }
        }

        [Test]
        public void CombatFxRuntimeScripts_NoShaderFind()
        {
            string dir = Path.GetFullPath("Assets/Scripts");
            string[] files =
            {
                "Fx/WreckSmoke/Combat/CombatFx.cs", "Fx/WreckSmoke/Combat/CombatFxBuild.cs", "Fx/WreckSmoke/Combat/CombatFxAssets.cs",
                "Weapons/WeaponFxPool.Muzzle.cs", "Weapons/WeaponFxPool.Casings.cs", "Weapons/WeaponFxPool.Tracers.cs",
            };
            foreach (string f in files)
            {
                string src = File.ReadAllText(Path.Combine(dir, f));
                StringAssert.DoesNotContain("Shader.Find(", src, f);
                StringAssert.DoesNotContain("AssetDatabase", src, f + ": bản build không có AssetDatabase");
            }
        }
    }
}

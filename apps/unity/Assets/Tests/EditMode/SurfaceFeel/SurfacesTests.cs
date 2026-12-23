using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Detail;
using TenTides.Audio.Footsteps;
using TenTides.Character;
using TenTides.Core.Character;
using TenTides.Map;
using TenTides.Settings;
using TenTides.TerrainView;
using TenTides.Weapons;
using UnityEngine;

namespace TenTides.Tests.EditMode.Surfaces
{
    /// <summary>
    /// Kiểm thử task surf (cát ra cát, bùn ra bùn): phân loại splat (Terrain + FootstepSurface + DetailSurface),
    /// bề mặt đạn trúng + hạt cát/bùn, và dấu chân pool mờ 20 s trong 30 m.
    /// </summary>
    public sealed class SurfacesTests
    {
        // ------------------------------------------------------------------ 1. Splat & vật liệu địa hình

        [Test]
        public void MudAndSandLayers_DifferentiateTilingNormals_AndStayMatte()
        {
            Assert.AreEqual(0.12f, TerrainTexturer.GroundMaxSmoothness, 1e-5f, "đất phải luôn mờ");
            Vector4 clamped = TerrainTexturer.MatteRemap(new Vector4(0f, 0f, 0f, 0.9f));
            Assert.AreEqual(0.12f, clamped.w, 1e-5f);

            Vector2 sandTile = TerrainBiomeSets.TileSizeFor("terrain_sand");
            Vector2 rockTile = TerrainBiomeSets.TileSizeFor("terrain_rock");
            Assert.Less(sandTile.x, rockTile.x, "cát lặp mịn hơn đá");
            Assert.Greater(TerrainBiomeSets.NormalScaleFor("terrain_mud"), 1.2f);
            Assert.Greater(TerrainBiomeSets.NormalScaleFor("terrain_sand"), 1.2f);
        }

        [Test]
        public void TerrainSplat_HollowInLowland_CollectsMud_AndMudBiomeFavorsMudInBasins()
        {
            const int n = 20;
            var h = new float[n, n];
            for (int j = 0; j < n; j++)
            {
                for (int i = 0; i < n; i++)
                {
                    h[j, i] = 3.0f;
                }
            }
            // Tạo một chỗ trũng cục bộ ở giữa (nằm trên đồng cỏ phẳng trong đất liền).
            h[10, 10] = 2.0f;

            float[,,] generic = TerrainSplatRules.Compute(h, 2f, new System.Collections.Generic.List<TerrainHub>(), TerrainRuleKind.Generic);
            Assert.Greater(generic[10, 10, 3], generic[4, 4, 3] + 0.2f, "chỗ trũng kéo trọng số về lớp bùn/đất ẩm");

            float[,,] mudBiome = TerrainSplatRules.Compute(h, 2f, new System.Collections.Generic.List<TerrainHub>(), TerrainRuleKind.Mud);
            Assert.Greater(mudBiome[10, 10, 3], 0.8f, "biome mud chỗ trũng chủ yếu là bùn");
        }

        // ------------------------------------------------------------------ 2. Âm thanh bước chân & mặt chi tiết

        [Test]
        public void FootstepSurfaces_MapsMudToMud_NotMergedIntoDirt()
        {
            Assert.AreEqual("step_mud", FootstepSurfaces.GroupOf(FootstepSurface.Mud));
            Assert.AreEqual("step_sand", FootstepSurfaces.GroupOf(FootstepSurface.Sand));
            Assert.AreEqual(FootstepSurface.Mud, FootstepSurfaces.DefaultForBiome("mud"));
            Assert.AreEqual(FootstepSurface.Mud, FootstepSurfaces.FromBoxMat("mud"));
            Assert.AreEqual(FootstepSurface.Sand, FootstepSurfaces.FromBoxMat("sandbag"));

            // Trọng số splat biome "mud": [sand, burned, rock, mud] -> 4 lớp.
            Assert.AreEqual(FootstepSurface.Sand, FootstepSurfaces.FromSplatWeights("mud", new[] { 0.8f, 0.1f, 0.05f, 0.05f }, 4));
            Assert.AreEqual(FootstepSurface.Dirt, FootstepSurfaces.FromSplatWeights("mud", new[] { 0.05f, 0.8f, 0.1f, 0.05f }, 4));
            Assert.AreEqual(FootstepSurface.Concrete, FootstepSurfaces.FromSplatWeights("mud", new[] { 0.05f, 0.1f, 0.8f, 0.05f }, 4));
            Assert.AreEqual(FootstepSurface.Mud, FootstepSurfaces.FromSplatWeights("mud", new[] { 0.05f, 0.05f, 0.1f, 0.8f }, 4));

            // Trọng số splat biome "jungle": [sand, leaf_litter, rock, mud_rocks] -> kênh 3 là Mud.
            Assert.AreEqual(FootstepSurface.Mud, FootstepSurfaces.FromSplatWeights("jungle", new[] { 0.05f, 0.1f, 0.1f, 0.75f }, 4));
        }

        [Test]
        public void FootstepPlanner_PicksStepMud_AndStepSand_Groups()
        {
            var buf = new FootstepLayer[FootstepPlanner.MaxLayers];
            int nMud = FootstepPlanner.Plan(FootstepKind.Run, FootstepSurface.Mud, FootstepRelation.Enemy, 0f, 0, buf);
            Assert.Greater(nMud, 0);
            Assert.AreEqual("step_mud", buf[0].Group);

            int nSand = FootstepPlanner.Plan(FootstepKind.Walk, FootstepSurface.Sand, FootstepRelation.Self, 0f, 0, buf);
            Assert.Greater(nSand, 0);
            Assert.AreEqual("step_sand", buf[0].Group);
        }

        [Test]
        public void DetailSurfaces_DistinguishSandAndMud_WithoutBreakingSandbag()
        {
            Assert.AreEqual(DetailSurface.Sand, DetailSurfaces.FromName("beach_sand"));
            Assert.AreEqual(DetailSurface.Mud, DetailSurfaces.FromName("wet_mud"));
            Assert.AreEqual(DetailSurface.Dirt, DetailSurfaces.FromName("sandbag"), "giữ quy tắc cũ cho bao cát");

            Assert.AreEqual("impact_sand", DetailSurfaces.ImpactGroup(DetailSurface.Sand));
            Assert.AreEqual("impact_mud", DetailSurfaces.ImpactGroup(DetailSurface.Mud));
            Assert.IsTrue(DetailSurfaces.IsSoft(DetailSurface.Sand));
            Assert.IsTrue(DetailSurfaces.IsSoft(DetailSurface.Mud));
            Assert.Less(DetailSurfaces.BouncePitch(DetailSurface.Mud), DetailSurfaces.BouncePitch(DetailSurface.Sand));
        }

        // ------------------------------------------------------------------ 3. Đạn trúng cát / bùn

        [Test]
        public void WeaponImpact_MapsSandAndMud_DecalsSurfacesAndAudioGroups()
        {
            Assert.AreEqual(DecalKind.BulletSand, DecalVariants.BulletKindForMat("sand"));
            Assert.AreEqual(DecalKind.BulletSand, DecalVariants.BulletKindForMat("sandbag"));
            Assert.AreEqual(DecalKind.BulletMud, DecalVariants.BulletKindForMat("mud"));

            Assert.AreEqual(WeaponImpactSurface.Sand, WeaponFxPool.SurfaceForDecal(DecalKind.BulletSand));
            Assert.AreEqual(WeaponImpactSurface.Mud, WeaponFxPool.SurfaceForDecal(DecalKind.BulletMud));
            Assert.AreEqual(WeaponImpactSurface.Dirt, WeaponFxPool.SurfaceForDecal(DecalKind.BulletDirt));

            Assert.AreEqual("impact_sand", WeaponFxPool.AudioGroupForSurface(WeaponImpactSurface.Sand));
            Assert.AreEqual("impact_mud", WeaponFxPool.AudioGroupForSurface(WeaponImpactSurface.Mud));
            Assert.AreEqual(WeaponImpactSurface.Sand, WeaponFxPool.SurfaceForMat("sand"));
            Assert.AreEqual(WeaponImpactSurface.Mud, WeaponFxPool.SurfaceForMat("mud"));
        }

        [Test]
        public void SpawnSurfaceImpact_SandEmitsDustAndGrains_MudEmitsClodsWithoutDust()
        {
            var go = new GameObject("TestFxPool");
            try
            {
                WeaponFxPool pool = go.AddComponent<WeaponFxPool>();
                pool.Prewarm();

                pool.SpawnSurfaceImpact(Vector3.zero, Vector3.up, WeaponImpactSurface.Sand);
                Assert.AreEqual(WeaponImpactSurface.Sand, pool.LastImpactSurface);
                Assert.Greater(pool.DustParticleSystem.particleCount, 0, "cát phải có bụi mịn");
                Assert.Greater(pool.DebrisParticleSystem.particleCount, 0, "cát phải có hạt cát bắn lên");

                pool.DustParticleSystem.Clear(true);
                pool.DebrisParticleSystem.Clear(true);

                pool.SpawnSurfaceImpact(Vector3.zero, Vector3.up, WeaponImpactSurface.Mud);
                Assert.AreEqual(WeaponImpactSurface.Mud, pool.LastImpactSurface);
                Assert.AreEqual(0, pool.DustParticleSystem.particleCount, "bùn ướt tuyệt đối không phát bụi");
                Assert.Greater(pool.DebrisParticleSystem.particleCount, 0, "bùn phải bắn cục bùn sẫm");

                pool.SpawnBulletDecal(Vector3.zero, Vector3.up, 0.2f, DecalKind.BulletMud);
                Assert.Greater(pool.ActiveMudDecalCount, 0, "decal vũng bùn phải được bật");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void WeaponController_TerrainDecalFor_PicksSandAndMudFromTerrainSplat()
        {
            using (LoadedMap desert = MapLoader.Load("alamein", 1u, null))
            {
                Vector3 center = desert.Terrain.transform.position + new Vector3(desert.TerrainData.size.x * 0.5f, 0f, desert.TerrainData.size.z * 0.5f);
                TerrainData td = desert.TerrainData;
                TerrainLayer lSand = new TerrainLayer { name = "terrain_sand" };
                TerrainLayer lRock = new TerrainLayer { name = "terrain_sandstone" };
                TerrainLayer lDry = new TerrainLayer { name = "terrain_dry_rocks" };
                // Biome desert dùng 3 lớp (bỏ kênh cỏ).
                td.terrainLayers = new[] { lSand, lRock, lDry };
                int res = td.alphamapResolution;
                int mid = Mathf.RoundToInt(0.5f * (res - 1));
                var alpha = new float[res, res, 3];
                alpha[mid, mid, 0] = 1f;
                td.SetAlphamaps(0, 0, alpha);
                Assert.AreEqual(DecalKind.BulletSand, WeaponController.TerrainDecalFor(desert, center));
                Object.DestroyImmediate(lSand);
                Object.DestroyImmediate(lRock);
                Object.DestroyImmediate(lDry);
            }

            using (LoadedMap mudMap = MapLoader.Load("verdun", 1u, null))
            {
                Vector3 center = mudMap.Terrain.transform.position + new Vector3(mudMap.TerrainData.size.x * 0.5f, 0f, mudMap.TerrainData.size.z * 0.5f);
                TerrainData td = mudMap.TerrainData;
                TerrainLayer l0 = new TerrainLayer { name = "terrain_sand" };
                TerrainLayer l1 = new TerrainLayer { name = "terrain_burned" };
                TerrainLayer l2 = new TerrainLayer { name = "terrain_rock" };
                TerrainLayer l3 = new TerrainLayer { name = "terrain_mud" };
                td.terrainLayers = new[] { l0, l1, l2, l3 };
                int res = td.alphamapResolution;
                int mid = Mathf.RoundToInt(0.5f * (res - 1));
                var alpha = new float[res, res, 4];
                alpha[mid, mid, 3] = 1f; // kênh 3 của biome mud là terrain_mud
                td.SetAlphamaps(0, 0, alpha);
                Assert.AreEqual(DecalKind.BulletMud, WeaponController.TerrainDecalFor(mudMap, center));
                Object.DestroyImmediate(l0);
                Object.DestroyImmediate(l1);
                Object.DestroyImmediate(l2);
                Object.DestroyImmediate(l3);
            }
        }

        // ------------------------------------------------------------------ 4. Dấu chân trên cát / bùn

        [Test]
        public void FootprintPool_OnlySpawnsOnSandOrMud_Within30m_CappedAndFadesOver20s()
        {
            var go = new GameObject("TestFootprintPool");
            try
            {
                FootprintPool pool = go.AddComponent<FootprintPool>();
                double now = 100.0;
                Vector3 listener = Vector3.zero;

                Assert.IsFalse(pool.TryRecordStep(1, new Vector3(0f, 0f, 2f), FootstepKind.Run, FootstepSurface.Concrete, listener, 0, now, snapToGround: false));
                Assert.IsFalse(pool.TryRecordStep(1, new Vector3(0f, 0f, 2f), FootstepKind.Prone, FootstepSurface.Sand, listener, 0, now, snapToGround: false));
                Assert.IsFalse(pool.TryRecordStep(2, new Vector3(0f, 0f, 35f), FootstepKind.Run, FootstepSurface.Mud, listener, 0, now, snapToGround: false), "ngoài 30 m bỏ qua");
                Assert.AreEqual(0, pool.ActiveCountAt(now));

                Assert.IsTrue(pool.TryRecordStep(1, new Vector3(0f, 0f, 5f), FootstepKind.Walk, FootstepSurface.Sand, listener, 0, now, snapToGround: false));
                Assert.IsTrue(pool.TryRecordStep(1, new Vector3(0f, 0f, 6f), FootstepKind.Walk, FootstepSurface.Mud, listener, 1, now + 0.5, snapToGround: false));
                Assert.AreEqual(2, pool.ActiveCountAt(now + 1.0));

                // Kiểm mờ hết sau ~20 s.
                pool.Refresh(now + FootprintPool.LifetimeSeconds + 0.6, force: true);
                Assert.AreEqual(0, pool.ActiveCountAt(now + FootprintPool.LifetimeSeconds + 0.6));

                // Kiểm giới hạn pool MaxPrints.
                for (int i = 0; i < FootprintPool.MaxPrints + 25; i++)
                {
                    pool.TryRecordStep(3, new Vector3(i * 0.4f % 10f, 0f, 4f), FootstepKind.Run, FootstepSurface.Mud, listener, i, now + 30.0, snapToGround: false);
                }
                Assert.AreEqual(FootprintPool.MaxPrints, pool.ActiveCountAt(now + 30.5));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void FootSurface_MudBiome_ReturnsMudKind_AndEmitsMudClods()
        {
            Assert.AreEqual(FootFxKind.Mud, FootSurface.Classify("mud", groundY: 5.0, seaLevel: 0.0, onBox: false, snowCover: 0.0));
            Assert.AreEqual(FootFxKind.Dust, FootSurface.Classify("desert", groundY: 5.0, seaLevel: 0.0, onBox: false, snowCover: 0.0));

            SoldierFootFx.Dispose();
            try
            {
                int emitted = SoldierFootFx.Emit(FootFxKind.Mud, Vector3.zero, Vector3.up, Vector3.forward, speed: 5.5f, now: 10.0);
                Assert.Greater(emitted, 0);
                Assert.IsNotNull(SoldierFootFx.MudSystem);
                Assert.Greater(SoldierFootFx.MudSystem.particleCount, 0);
            }
            finally
            {
                SoldierFootFx.Dispose();
            }
        }
    }
}

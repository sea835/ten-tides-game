using System.Collections.Generic;
using NUnit.Framework;
using TenTides.DestructionView;
using TenTides.Map;
using TenTides.Net.Schema;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Tests.EditMode.Destruction
{
    /// <summary>A-FX (B-VIS-8/9/10): chọn vân decal theo vật liệu, atlas biến thể, đống vụn, khói lit theo gió.</summary>
    public class FxRealismTests
    {
        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private T Track<T>(T o) where T : Object
        {
            _created.Add(o);
            return o;
        }

        // ------------------------------------------------------------------ decal

        [TestCase("wood", DecalKind.BulletWood)]
        [TestCase("fence", DecalKind.BulletWood)]
        [TestCase("metal", DecalKind.BulletMetal)]
        [TestCase("container", DecalKind.BulletMetal)]
        [TestCase("roof", DecalKind.BulletMetal)]
        [TestCase("sandbag", DecalKind.BulletSand)]
        [TestCase("brick", DecalKind.BulletConcrete)]
        [TestCase("plaster", DecalKind.BulletConcrete)]
        [TestCase("concrete", DecalKind.BulletConcrete)]
        [TestCase(null, DecalKind.BulletConcrete)]
        public void BulletKindForMat_PicksTexturePerMaterial(string mat, DecalKind expected)
        {
            Assert.AreEqual(expected, DecalVariants.BulletKindForMat(mat));
        }

        [Test]
        public void TileUv_MapsTileToAtlasCell()
        {
            DecalVariants.TileUv(0, 4, out Vector2 s0, out Vector2 b0);
            Assert.AreEqual(new Vector2(0.25f, 0.25f), s0);
            Assert.AreEqual(Vector2.zero, b0);
            DecalVariants.TileUv(6, 4, out _, out Vector2 b6);
            Assert.AreEqual(new Vector2(0.5f, 0.25f), b6);
            DecalVariants.TileUv(15, 4, out _, out Vector2 b15);
            Assert.AreEqual(new Vector2(0.75f, 0.75f), b15);
            DecalVariants.TileUv(3, 1, out Vector2 s1, out Vector2 b1);
            Assert.AreEqual(Vector2.one, s1);
            Assert.AreEqual(Vector2.zero, b1);
        }

        [Test]
        public void NextTile_NeverRepeatsPrevious_AndCoversAllTiles()
        {
            var seen = new HashSet<int>();
            var rng = new System.Random(3);
            int prev = -1;
            for (int i = 0; i < 2000; i++)
            {
                int t = DecalVariants.NextTile(prev, 4, (float)rng.NextDouble());
                Assert.That(t, Is.InRange(0, 15));
                Assert.AreNotEqual(prev, t);
                seen.Add(t);
                prev = t;
            }
            Assert.AreEqual(16, seen.Count);
            Assert.AreEqual(15, DecalVariants.NextTile(14, 4, 0.9999f));
            Assert.AreEqual(0, DecalVariants.NextTile(-1, 1, 0.5f));
        }

        [Test]
        public void RollDegrees_WoodKeepsGrainVertical()
        {
            for (int i = 0; i <= 100; i++)
            {
                float r = i / 100f;
                float a = Mathf.Repeat(DecalVariants.RollDegrees(DecalKind.BulletWood, r), 180f);
                Assert.That(Mathf.Min(a, 180f - a), Is.LessThanOrEqualTo(12.001f));
                Assert.That(Mathf.Abs(DecalVariants.RollDegrees(DecalKind.BulletSand, r)), Is.LessThanOrEqualTo(15.001f));
            }
        }

        [Test]
        public void AgeFade_OnlyThreeOldestFade()
        {
            int p = DecalPool.PerKind;
            Assert.AreEqual(1f, DecalVariants.AgeFade(0, p));
            Assert.AreEqual(1f, DecalVariants.AgeFade(p - 4, p));
            Assert.Less(DecalVariants.AgeFade(p - 1, p), DecalVariants.AgeFade(p - 2, p));
            Assert.Less(DecalVariants.AgeFade(p - 2, p), DecalVariants.AgeFade(p - 3, p));
            Assert.Less(DecalVariants.AgeFade(p - 3, p), 1f);
        }

        [Test]
        public void GeneratedDecalLibrary_HasAtlasWithNormalForEveryBulletKind()
        {
            DecalLibrary gen = DecalLibrary.Generated;
            Assert.NotNull(gen, "Resources/" + DecalLibrary.GeneratedResourcePath + " phải có (TenTides/Decals/Generate Bullet Atlases)");
            Assert.AreEqual(4, gen.BulletTileGrid);
            foreach (DecalKind k in new[] { DecalKind.BulletConcrete, DecalKind.BulletWood, DecalKind.BulletMetal, DecalKind.BulletDirt, DecalKind.BulletSand })
            {
                Material m = gen.Get(k, out int grid);
                Assert.NotNull(m, k.ToString());
                Assert.AreEqual(4, grid);
                Assert.IsTrue(m.enableInstancing, k + " instancing");
                Assert.NotNull(m.GetTexture("Base_Map"), k + " Base_Map");
                Assert.NotNull(m.GetTexture("Normal_Map"), k + " Normal_Map");
            }
            // Thư viện cảnh (vật liệu cũ một hình) tự dùng atlas cho lỗ đạn, giữ máu/cháy của mình.
            var scene = Track(ScriptableObject.CreateInstance<DecalLibrary>());
            Assert.AreSame(gen.Get(DecalKind.BulletWood), scene.Get(DecalKind.BulletWood, out int sceneGrid));
            Assert.AreEqual(4, sceneGrid);
            Assert.IsNull(scene.Get(DecalKind.Blood, out int bloodGrid));
            Assert.AreEqual(1, bloodGrid);
        }

        [Test]
        public void DecalPool_ThirtyShots_UseVariedAtlasTiles()
        {
            if (Shader.Find("Shader Graphs/Decal") == null) Assert.Ignore("URP Decal shader not available");
            var pool = Track(new GameObject("DecalAtlasPoolTest")).AddComponent<DecalPool>();
            pool.SetSeed(1);
            pool.Prewarm(null);
            Assert.AreEqual(4, pool.TileGridOf(DecalKind.BulletConcrete));
            var tiles = new HashSet<int>();
            int prev = -1;
            for (int i = 0; i < 30; i++)
            {
                Assert.IsTrue(pool.Spawn(DecalKind.BulletConcrete, new Vector3(i * 0.05f, 1f, 3f), Vector3.back, 0.14f));
                int t = pool.LastTileOf(DecalKind.BulletConcrete);
                Assert.AreNotEqual(prev, t, "hai lỗ liền nhau không được cùng hình");
                Assert.AreEqual(t, pool.TileAtSlot((int)DecalKind.BulletConcrete * DecalPool.PerKind + i));
                tiles.Add(t);
                prev = t;
            }
            Assert.AreEqual(30, pool.ActiveCount, "30 phát vẫn còn đủ 30 vết (PerKind 32)");
            Assert.GreaterOrEqual(tiles.Count, 10);
        }

        // ------------------------------------------------------------------ đống vụn

        private static BoxPlacement Box(float w, float h, float d, string mat = "brick", float x = 0f, float z = 0f, string prop = null)
        {
            return new BoxPlacement { x = x, y = h * 0.5f, z = z, w = w, h = h, d = d, mat = mat, prop = prop, solid = true };
        }

        [Test]
        public void PileCount_FollowsBoxSize()
        {
            Assert.AreEqual(0, RubbleLayout.PileCount(Box(0.4f, 0.4f, 0.4f), "medium"), "khối nhỏ không để đống");
            Assert.AreEqual(0, RubbleLayout.PileCount(Box(2f, 2f, 2f, prop: "barrel"), "medium"), "đồ vật không để đống gạch");
            Assert.AreEqual(0, RubbleLayout.PileCount(Box(6f, 0.1f, 6f, "road"), "medium"));
            Assert.AreEqual(1, RubbleLayout.PileCount(Box(3f, 3f, 0.3f), "medium"));
            Assert.AreEqual(2, RubbleLayout.PileCount(Box(7f, 3f, 0.3f), "medium"));
            Assert.AreEqual(3, RubbleLayout.PileCount(Box(0.3f, 3f, 10f), "medium"));
            Assert.AreEqual(RubbleLayout.MaxPilesPerBox, RubbleLayout.PileCount(Box(12f, 0.3f, 12f), "medium"), "sàn lớn bị chặn");
            Assert.AreEqual(1, RubbleLayout.PileCount(Box(7f, 3f, 0.3f), "low"));
        }

        [Test]
        public void Layout_PlacesPilesOnFloorWithBoundedHeight()
        {
            var output = new RubblePile[RubbleLayout.MaxPilesPerBox];
            int n = RubbleLayout.Layout(Box(7f, 3f, 0.3f, x: 10f, z: -4f), "medium", new System.Random(1), (x, z, top) => 2.5, output);
            Assert.AreEqual(2, n);
            for (int i = 0; i < n; i++)
            {
                Assert.AreEqual(2.5, output[i].Y, 1e-9);
                Assert.That(output[i].Height, Is.InRange(RubbleLayout.MinHeight * 0.8f, RubbleLayout.MaxHeight * 1.2f));
                Assert.That(output[i].X, Is.InRange(10.0 - 4.0, 10.0 + 4.0));
                Assert.That(output[i].Z, Is.InRange(-4.0 - 1.5, -4.0 + 1.5));
                Assert.Greater(output[i].HalfShort, 0.3f, "tường đổ trải rộng hơn bề dày 0.3 m");
            }
            // Kim loại tấm để lại đống thấp hơn.
            RubbleLayout.Layout(Box(7f, 3f, 0.3f, "container"), "medium", new System.Random(1), (x, z, top) => 0, output);
            Assert.LessOrEqual(output[0].Height, 0.25f * 1.2f + 1e-4f);
        }

        [Test]
        public void RubbleField_MergesNearbyPiles_CapsTotal_AndClearsPerBox()
        {
            var field = Track(new GameObject("RubbleTest")).AddComponent<RubbleField>();
            System.Func<double, double, double, double> floor = (x, z, top) => 0.0;
            BoxPlacement wall = Box(3f, 3f, 0.3f);
            Assert.AreEqual(1, field.AddForBox(1, wall, "medium", floor, null));
            Assert.AreEqual(1, field.ActivePileCount);
            Assert.IsTrue(field.TryGetPile(0, out RubblePile before, out int owner));
            Assert.AreEqual(1, owner);
            Assert.AreEqual(0, field.AddForBox(2, wall, "medium", floor, null), "khối thứ hai cùng chỗ gộp vào đống cũ");
            Assert.AreEqual(1, field.ActivePileCount);
            field.TryGetPile(0, out RubblePile after, out _);
            Assert.GreaterOrEqual(after.HalfLong * after.HalfShort * after.Height, before.HalfLong * before.HalfShort * before.Height);
            Assert.LessOrEqual(after.Height, RubbleLayout.MaxHeight);

            for (int i = 0; i < RubbleField.MaxPiles + 60; i++)
            {
                field.AddForBox(10 + i, Box(3f, 3f, 0.3f, x: i * 5f, z: 50f), "medium", floor, null);
            }
            Assert.AreEqual(RubbleField.MaxPiles, field.ActivePileCount, "pool cố định, đống cũ nhất bị thay");
            Assert.AreEqual(RubbleField.MaxPiles, field.transform.GetChild(0).childCount, "không tạo thêm GameObject");

            int last = 10 + RubbleField.MaxPiles + 59;
            field.ClearBox(last);
            Assert.AreEqual(RubbleField.MaxPiles - 1, field.ActivePileCount);
            field.ClearAll();
            Assert.AreEqual(0, field.ActivePileCount);
        }

        [Test]
        public void DestructionWorld_BrokenBoxesLeaveRubble_RestoredBoxesClearIt()
        {
            LoadedMap map = MapLoader.Load("frontier", 1u);
            try
            {
                var dw = Track(new GameObject("DestructionWorldRubbleTest")).AddComponent<DestructionWorld>();
                dw.BindLoadedMap(map);
                var state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
                dw.ReconcileState(state);

                BoxPlacement[] boxes = map.Placements.boxes;
                int expected = 0;
                var picked = new List<int>();
                for (int i = 0; i < boxes.Length && picked.Count < 3; i++)
                {
                    if (boxes[i].solid && RubbleLayout.PileCount(boxes[i], "medium") > 0 && map.GetBoxCollider(i) != null)
                    {
                        picked.Add(i);
                        expected += RubbleLayout.PileCount(boxes[i], "medium");
                    }
                }
                Assert.AreEqual(3, picked.Count);
                dw.SetQualityOverride("medium");
                foreach (int i in picked) state.broken[i.ToString()] = 255;
                dw.ReconcileState(state);
                Assert.NotNull(dw.Rubble);
                Assert.That(dw.Rubble.ActivePileCount, Is.InRange(1, expected), "gộp có thể làm ít đống hơn, không nhiều hơn");

                foreach (int i in picked) state.broken.Remove(i.ToString());
                dw.ReconcileState(state);
                Assert.AreEqual(0, dw.Rubble.ActivePileCount);
            }
            finally
            {
                map.Dispose();
            }
        }

        // ------------------------------------------------------------------ khói

        [Test]
        public void WindFromGlobal_ReadsGrassWindVector()
        {
            Vector2 w = SmokeMath.WindFromGlobal(new Vector4(0.8f, 0.5f, 0.22f * 2f, 0f));
            Assert.AreEqual(0.9f * 2f, w.magnitude, 1e-4f);
            Assert.AreEqual(0.5f / 0.8f, w.y / w.x, 1e-4f);
            Vector2 none = SmokeMath.WindFromGlobal(Vector4.zero);
            Assert.AreEqual(0.9f, none.magnitude, 1e-4f, "chưa có Atmosphere: gió mặc định windStrength 1");
        }

        [Test]
        public void GrenadeRate_MatchesWeb()
        {
            Assert.AreEqual(14f, SmokeMath.GrenadeRate(10, 0));
            Assert.AreEqual(3f, SmokeMath.GrenadeRate(2, 0));
            Assert.AreEqual(3.5f, SmokeMath.GrenadeRate(10, 1.5));
        }

        [Test]
        public void SmokeFx_IsLitSoft_FollowsWind_AndCapsParticles()
        {
            var fx = Track(new GameObject("SmokeFxTest")).AddComponent<SmokeFx>();
            Assert.IsTrue(fx.EnsureBuilt(), "Resources/DestructionFxLibrary + Mat_Fx_SmokeLit phải có");
            Material mat = fx.Blast.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            Assert.AreEqual("Universal Render Pipeline/Particles/Lit", mat.shader.name);
            Assert.IsTrue(mat.IsKeywordEnabled("_SOFTPARTICLES_ON"), "soft particles");
            Assert.NotNull(mat.GetTexture("_BumpMap"), "normal map flipbook");

            fx.ApplyWind(new Vector2(3f, 1f));
            Assert.AreEqual(3f, fx.Blast.velocityOverLifetime.x.curveMultiplier, 1e-5f);
            Assert.AreEqual(3f * SmokeFx.DenseWindFactor, fx.Dense.velocityOverLifetime.x.curveMultiplier, 1e-5f);

            for (int i = 0; i < 200; i++)
            {
                fx.EmitBlast(new Vector3(i, 0f, 0f), big: true, "high");
                fx.EmitCollapse(new Vector3(0f, 0f, i), 8f, 6f, "high");
                fx.EmitGrenadePuff(Vector3.zero, 15.0);
            }
            Assert.LessOrEqual(fx.Blast.particleCount, SmokeFx.MaxBlast);
            Assert.LessOrEqual(fx.Dense.particleCount, SmokeFx.MaxDense);
            Assert.LessOrEqual(fx.Billow.particleCount, SmokeFx.MaxBillow);
            Assert.Greater(fx.ActiveParticleCount, 0);
            fx.ClearAll();
            Assert.AreEqual(0, fx.ActiveParticleCount);
        }

        [Test]
        public void WeaponSmokeMaterials_AreLitParticles()
        {
            foreach (string path in new[] { "Assets/Materials/Fx/Mat_Fx_Smoke.mat", "Assets/Materials/Fx/Mat_Fx_Dust.mat" })
            {
                var m = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
                Assert.NotNull(m, path);
                Assert.AreEqual("Universal Render Pipeline/Particles/Lit", m.shader.name, path);
                Assert.IsTrue(m.IsKeywordEnabled("_SOFTPARTICLES_ON"), path);
            }
        }
    }
}

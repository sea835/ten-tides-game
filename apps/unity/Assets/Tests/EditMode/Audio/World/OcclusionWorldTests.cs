using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Map;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Tests.EditMode.Audio.World
{
    /// <summary>B-AUD-11: che khuất theo vật liệu, đi vòng qua cửa/góc, ngân sách ≤ 16 tia/khung.</summary>
    public class OcclusionWorldTests
    {
        private const string MixerAssetPath = "Assets/Audio/TenTides.mixer";
        private readonly List<GameObject> _created = new List<GameObject>();
        private int _frame;
        private double _now;

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _created.Count; i++)
            {
                if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            }

            _created.Clear();
            Physics.SyncTransforms();
        }

        private GameObject Box(string name, Vector3 center, Vector3 size)
        {
            int world = LayerMask.NameToLayer("World");
            var go = new GameObject(name) { layer = world };
            go.transform.position = center;
            go.AddComponent<BoxCollider>().size = size;
            _created.Add(go);
            return go;
        }

        private GameObject Trunk(Vector3 at)
        {
            int world = LayerMask.NameToLayer("World");
            var go = new GameObject("Trunk") { layer = world };
            go.transform.position = at;
            var cap = go.AddComponent<CapsuleCollider>();
            cap.radius = 0.35f;
            cap.height = 8f;
            _created.Add(go);
            return go;
        }

        private BudgetedOcclusionProbe NewProbe()
        {
            return new BudgetedOcclusionProbe(new PhysicsAudioWorldProbe(), () => _frame, () => _now)
            {
                MaterialOf = c => c.name.StartsWith("Wood") ? "wood" : c.name.StartsWith("Fence") ? "fence" : c.name.StartsWith("Sand") ? "sandbag" : c.name.StartsWith("Wall") || c.name.StartsWith("Concrete") ? "concrete" : null,
            };
        }

        [Test]
        public void OcclusionMath_MaterialOrder_And_WallCountMapping()
        {
            float wood = OcclusionMath.BlockerLoss("wood", 0.2f, 10f);
            float plaster = OcclusionMath.BlockerLoss("plaster", 0.2f, 10f);
            float brick = OcclusionMath.BlockerLoss("brick", 0.2f, 10f);
            float concrete = OcclusionMath.BlockerLoss("concrete", 0.2f, 10f);
            float fence = OcclusionMath.BlockerLoss("fence", 0.2f, 10f);
            Assert.Less(fence, wood);
            Assert.Less(wood, plaster);
            Assert.Less(plaster, brick);
            Assert.Less(brick, concrete);
            Assert.Greater(OcclusionMath.BlockerLoss("concrete", 3f, 10f), concrete, "khối dày phải che nhiều hơn");
            Assert.Less(OcclusionMath.BlockerLoss("sandbag", 0.5f, 0.3f), OcclusionMath.BlockerLoss("sandbag", 0.5f, 10f), "âm vòng qua đỉnh vật cản thấp");

            Assert.AreEqual(0, OcclusionMath.ToWallCount(0f));
            Assert.AreEqual(0, OcclusionMath.ToWallCount(OcclusionMath.DiffractionPenalty));
            Assert.AreEqual(0, OcclusionMath.ToWallCount(fence));
            Assert.AreEqual(1, OcclusionMath.ToWallCount(wood), "một vách gỗ vẫn là 1 tường");
            Assert.AreEqual(1, OcclusionMath.ToWallCount(concrete));
            Assert.AreEqual(2, OcclusionMath.ToWallCount(2f * concrete));
            Assert.AreEqual(AudioMath.MaxOcclusionWalls, OcclusionMath.ToWallCount(99f));
            Assert.AreEqual(OcclusionMath.DiffractionPenalty, OcclusionMath.Combine(1f, 0f, 1f), 1e-5f);
            Assert.AreEqual(0.2f, OcclusionMath.Combine(0.2f, 0f, 0f), 1e-5f, "đường thẳng nhẹ hơn thì giữ đường thẳng");
        }

        [Test]
        public void OpenDoor_FiltersLess_ThanClosedWall()
        {
            var probe = NewProbe();
            var l = new Vector3(0f, 1.5f, 0f);
            var s = new Vector3(0f, 1.5f, 10f);

            // Tường kín.
            GameObject closed = Box("Wall", new Vector3(0f, 2f, 5f), new Vector3(20f, 4f, 0.3f));
            Physics.SyncTransforms();
            OcclusionSample shut = probe.Measure(l, s);
            Object.DestroyImmediate(closed);

            // Cửa mở lệch 1,2 m khỏi đường thẳng (khe x ∈ [0,6; 1,8]): âm đi vòng qua cửa.
            Box("WallA", new Vector3(-9.7f, 2f, 5f), new Vector3(20.6f, 4f, 0.3f));
            Box("WallB", new Vector3(10.9f, 2f, 5f), new Vector3(18.2f, 4f, 0.3f));
            Physics.SyncTransforms();
            _frame++;
            OcclusionSample door = probe.Measure(l, s);

            Assert.AreEqual(1, shut.Walls, "tường kín = 1 tường");
            Assert.IsFalse(shut.Diffracted);
            Assert.Greater(door.DirectLoss, 0.4f, "tia thẳng vẫn chạm tường");
            Assert.IsTrue(door.Diffracted, "một tia lệch đi qua cửa");
            Assert.Less(door.Loss, shut.Loss);
            Assert.Less(door.Walls, shut.Walls, "nguồn sau cửa mở bị lọc ít hơn sau tường kín");
            Assert.AreEqual(3, door.Rays);

            // Cửa mở ngay trên đường thẳng: không che.
            TearDown();
            Box("WallA", new Vector3(-10.6f, 2f, 5f), new Vector3(20f, 4f, 0.3f));
            Box("WallB", new Vector3(10.6f, 2f, 5f), new Vector3(20f, 4f, 0.3f));
            Physics.SyncTransforms();
            _frame++;
            OcclusionSample through = probe.Measure(l, s);
            Assert.AreEqual(0, through.Walls);
            Assert.AreEqual(1, through.Rays, "đường thẳng thông thì không tốn thêm tia lệch");
        }

        [Test]
        public void Materials_WoodLighterThanConcrete_ThickBlockHeavier_TreesBarelyOcclude()
        {
            var probe = NewProbe();
            var l = new Vector3(500f, 1.5f, 0f);
            var s = new Vector3(500f, 1.5f, 12f);

            GameObject wood = Box("Wood", new Vector3(500f, 2f, 6f), new Vector3(30f, 4f, 0.2f));
            Physics.SyncTransforms();
            float woodLoss = probe.Measure(l, s).Loss;
            Object.DestroyImmediate(wood);

            GameObject concrete = Box("Concrete", new Vector3(500f, 2f, 6f), new Vector3(30f, 4f, 0.2f));
            Physics.SyncTransforms();
            _frame++;
            float concreteLoss = probe.Measure(l, s).Loss;
            Object.DestroyImmediate(concrete);

            GameObject thick = Box("Concrete", new Vector3(500f, 2f, 6f), new Vector3(30f, 4f, 4f));
            Physics.SyncTransforms();
            _frame++;
            OcclusionSample thickSample = probe.Measure(l, s);
            Object.DestroyImmediate(thick);

            Assert.Less(woodLoss, concreteLoss);
            Assert.Greater(thickSample.Loss, concreteLoss + 0.5f, "khối bê tông 4 m che nhiều hơn vách 0,2 m");
            Assert.GreaterOrEqual(thickSample.Walls, 2);

            // Ba thân cây trên đường âm: bản cũ đếm 3 tường; bản mới ≤ 1.
            Trunk(new Vector3(500f, 4f, 3f));
            Trunk(new Vector3(500f, 4f, 6f));
            Trunk(new Vector3(500f, 4f, 9f));
            Physics.SyncTransforms();
            _frame++;
            Assert.AreEqual(3, new PhysicsAudioWorldProbe().CountWallBlockers(l, s), "bản cũ coi mỗi thân cây là một tường");
            Assert.LessOrEqual(probe.Measure(l, s, 1).Walls, 1);
        }

        [Test]
        public void LowSandbagWall_SoundGoesOverTheTop()
        {
            var probe = NewProbe();
            var l = new Vector3(800f, 0.6f, 0f);
            var s = new Vector3(800f, 0.6f, 10f);
            GameObject low = Box("Sand", new Vector3(800f, 0.5f, 5f), new Vector3(30f, 1f, 0.6f));
            Physics.SyncTransforms();
            float lowLoss = probe.Measure(l, s, 1).Loss;
            Object.DestroyImmediate(low);

            Box("Sand", new Vector3(800f, 2f, 5f), new Vector3(30f, 4f, 0.6f));
            Physics.SyncTransforms();
            _frame++;
            float tallLoss = probe.Measure(l, s, 1).Loss;
            Assert.Less(lowLoss, tallLoss * 0.75f);
        }

        [Test]
        public void Budget_AtMost16RaysPerFrame_With40Sources_AndCacheReusesResults()
        {
            Box("Wall", new Vector3(0f, 2f, 1000f + 8f), new Vector3(60f, 4f, 0.3f));
            Physics.SyncTransforms();
            var probe = NewProbe();
            var l = new Vector3(0f, 1.5f, 1000f);
            for (int f = 0; f < 40; f++)
            {
                _frame++;
                _now += 0.016;
                for (int i = 0; i < 40; i++)
                {
                    probe.CountWallBlockers(l, new Vector3(-20f + i, 1.5f, 1015f));
                }

                probe.ProbeEnvironment(l, 14f, 12f);
                Assert.LessOrEqual(probe.RaysThisFrame, 16, "khung " + f);
            }

            Assert.LessOrEqual(probe.PeakRaysPerFrame, 16);
            Assert.Greater(probe.CacheHits, 0, "nguồn đứng yên phải dùng lại kết quả");
            // Sau đủ khung mọi nguồn đều đã đo: đều sau tường.
            for (int i = 0; i < 40; i++)
            {
                Assert.AreEqual(1, probe.CountWallBlockers(l, new Vector3(-20f + i, 1.5f, 1015f)), "nguồn " + i);
            }

            // Nguồn mới (tiếng súng vừa nổ) vẫn có tia dành riêng dù khung đã tiêu gần hết.
            _frame++;
            Assert.IsTrue(probe.TryConsume(16 - BudgetedOcclusionProbe.ReserveForNewSources));
            Assert.AreEqual(1, probe.CountWallBlockers(l, new Vector3(5f, 1.5f, 1030f)));
            Assert.LessOrEqual(probe.RaysThisFrame, 16);
            Assert.IsFalse(probe.TryConsume(BudgetedOcclusionProbe.ReserveForNewSources + 1));
        }

        [Test]
        public void AudioEngine_WithBudgetedProbe_StaysWithin16Rays_AndOccludesLoopsBehindWall()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            Assert.IsNotNull(library);
            var go = new GameObject("TestWorldEngine");
            _created.Add(go);
            var engine = go.AddComponent<AudioEngine>();
            engine.Clock = () => _now;
            engine.InitializeForTesting(library, mixer, new System.Random(5));
            engine.MaxRaycastsPerFrame = 16;
            var probe = NewProbe();
            engine.SetWorldProbe(probe);
            Vector3 l = new Vector3(0f, 1.5f, 2000f);
            engine.SetListener(l, Vector3.forward, Vector3.right, Vector3.up);
            Box("Wall", new Vector3(0f, 2f, 2010f), new Vector3(80f, 4f, 0.3f));
            Physics.SyncTransforms();

            var loops = new List<SampleLoop>();
            for (int i = 0; i < 28; i++)
            {
                engine.PlaySample("gun_762", new Vector3(-14f + i, 1.5f, 2020f), 0.8f, Bus.Weapons, hearing: 120f);
            }

            for (int i = 0; i < 12; i++)
            {
                SampleLoop loop = engine.CreateLoop("eng_tank", Bus.Sfx);
                Assert.IsNotNull(loop);
                loop.Set(0.7f, 1f, new Vector3(-6f + i, 1.5f, 2025f), 120f);
                loops.Add(loop);
            }

            Assert.LessOrEqual(probe.RaysThisFrame, 16);
            for (int f = 0; f < 30; f++)
            {
                _frame++;
                _now += 0.02;
                engine.Tick(_now, 0.02f);
                Assert.LessOrEqual(probe.RaysThisFrame, 16, "khung " + f);
            }

            Assert.LessOrEqual(probe.PeakRaysPerFrame, 16);
            foreach (SampleLoop loop in loops)
            {
                Assert.AreEqual(1, loop.OcclusionWalls, "vòng lặp sau tường phải bị che");
                loop.Stop();
            }
        }

        [Test]
        public void FrontierMap_MaterialResolver_FindsBoxMaterial()
        {
            using (LoadedMap loaded = MapLoader.Load("frontier", 1, null))
            {
                Assert.IsNotNull(loaded);
                Physics.SyncTransforms();
                BoxPlacement[] boxes = loaded.Placements.boxes;
                BoxCollider col = loaded.CollidersRoot.GetComponentInChildren<BoxCollider>();
                Assert.IsNotNull(col);
                Assert.IsTrue(loaded.TryGetBoxIndex(col, out int idx));
                string mat = boxes[idx].mat;
                Assert.IsFalse(string.IsNullOrEmpty(mat));

                var probe = new BudgetedOcclusionProbe(new PhysicsAudioWorldProbe(), () => _frame, () => _now)
                {
                    MaterialOf = c => loaded.TryGetBoxIndex(c, out int i) && i >= 0 && i < boxes.Length ? boxes[i].mat : null,
                };
                Vector3 c0 = col.bounds.center;
                Vector3 ext = col.bounds.extents;
                OcclusionSample sample = probe.Measure(c0 + new Vector3(-(ext.x + 3f), 0f, 0f), c0 + new Vector3(ext.x + 3f, 0f, 0f), 1);
                Assert.Greater(sample.Loss, 0f, "hộp " + mat + " phải che");
            }
        }
    }
}

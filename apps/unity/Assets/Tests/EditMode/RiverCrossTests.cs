using System;
using NUnit.Framework;
using TenTides.Core;
using TenTides.Core.Movement;
using TenTides.Player;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>Lội/bơi qua sông trên Terrain thật (bờ dốc như Verdun/Frontier): không được kẹt giữa dòng hay ở bờ.</summary>
    public class RiverCrossTests
    {
        private GameObject _terrainGo;
        private TerrainData _data;

        [TearDown]
        public void TearDown()
        {
            if (_terrainGo != null) UnityEngine.Object.DestroyImmediate(_terrainGo);
            if (_data != null) UnityEngine.Object.DestroyImmediate(_data);
        }

        // Sông chạy dọc trục x ở z = 64 (Unity): đáy floor, bờ cao top, dốc từ inner tới outer mét tính từ tim sông.
        private Terrain BuildRiver(float floor, float top = 0.5f, float inner = 6f, float outer = 18f, bool linear = false)
        {
            const int res = 129;
            const float size = 128f, bottom = -6f, height = 20f;
            _data = new TerrainData { heightmapResolution = res };
            _data.size = new Vector3(size, height, size);
            var h = new float[res, res];
            for (int zi = 0; zi < res; zi++)
            {
                float z = zi * size / (res - 1);
                float d = Mathf.Abs(z - 64f);
                float t = Mathf.Clamp01((d - inner) / (outer - inner));
                if (!linear) t = t * t * (3f - 2f * t);
                float y = Mathf.Lerp(floor, top, t);
                for (int xi = 0; xi < res; xi++) h[zi, xi] = (y - bottom) / height;
            }
            _data.SetHeights(0, 0, h);
            _terrainGo = Terrain.CreateTerrainGameObject(_data);
            _terrainGo.transform.position = new Vector3(-64f, bottom, 0f);
            Physics.SyncTransforms();
            return _terrainGo.GetComponent<Terrain>();
        }

        private static MoveInput Input(double nowMs, int forward, bool run)
        {
            return new MoveInput
            {
                RawDt = 1.0 / 60.0,
                NowMs = nowMs,
                Battle = true,
                GunSpeed = 1.0,
                Strength = 3.0,
                Stamina = 100.0,
                Breath = 100.0,
                WaterLevel = 0.0,
                Forward = forward,
                Shift = run,
                LookYaw = Math.PI, // Unity +Z
                ViewYaw = Math.PI,
                FirstPersonCam = true,
                AimYaw = Math.PI,
                AimAtMs = -10000.0,
            };
        }

        [TestCase(-2.6f, false)]
        [TestCase(-3.6f, false)]
        [TestCase(-3.6f, true)]
        [TestCase(-0.7f, false)] // khúc cạn: lội, không bơi
        public void WalkingAcrossRiver_ReachesFarBank(float floor, bool run)
        {
            Cross(BuildRiver(floor), 0f, run, out bool swam);
            Assert.AreEqual(floor < -1.35f, swam, "sâu thì bơi, khúc cạn thì lội");
        }

        // Bờ dốc như Verdun/Frontier thật (lên tới ~70°, quá giới hạn 55° đi bộ): vừa lên khỏi nước vẫn leo được.
        [TestCase(false)]
        [TestCase(true)]
        public void SteepBank_FromWater_IsClimbable(bool run)
        {
            Cross(BuildRiver(-2.6f, 3.5f, 7f, 10f), 0f, run, out _);
        }

        // Cùng dốc đó mà không có nước (vách hào, hố bom): vẫn chặn như cũ.
        [Test]
        public void SteepBank_WithoutWater_StillBlocks()
        {
            Terrain terrain = BuildRiver(-2.6f, 3.5f, 7f, 10f);
            using var world = new UnityMovementWorld(null, terrain) { WaterLevel = -100f };
            KinematicState s = Walk(world, -100.0, false, out _);
            Assert.Less(s.Pos.Z, 64.0 + 8.0, "không có nước thì không leo được dốc quá 55°");
        }

        // Dốc dưới 55° (bờ sông thật 45–51°): leo giữ nguyên quãng ngang như web; trước đây chỉ chiếu lên mặt dốc nên
        // MovementStep tưởng đâm tường, hãm vận tốc còn ~0,5 m/s và nhân vật bò mãi ở bờ.
        [Test]
        public void SlopeUnder55_KeepsWalkingPace()
        {
            // Dốc thẳng 50°: cao 12 m trên 10 m ngang.
            Terrain terrain = BuildRiver(-2.6f, 9.5f, 7f, 7f + 12.1f / 1.19f, linear: true);
            using var world = new UnityMovementWorld(null, terrain) { WaterLevel = -100f };
            KinematicState s = Walk(world, -100.0, false, out _, 18.0);
            Assert.Greater(s.Pos.Z, 100.0, $"đi 70 m qua hai dốc 50° mất quá 18 s, sửa rồi ~12,6 s, chưa sửa ~27,5 s (mới tới z={s.Pos.Z:F1})");
        }

        // Tường bến/kè bê tông giữa sông cao hơn mặt nước 0,9 m (Verdun, Frontier có mố cầu, bến): bơi tới chỉ trượt dọc vách,
        // Vy bị chặn ở mặt nước nên không bao giờ lên được. Phải tự chống tay trèo qua.
        [Test]
        public void QuayWallInRiver_SwimmerHeavesOver()
        {
            Terrain terrain = BuildRiver(-2.6f);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0f, -1.1f, 72.5f);
            wall.transform.localScale = new Vector3(60f, 4f, 1f);
            Physics.SyncTransforms();
            try { Cross(terrain, 0f, false, out bool swam); Assert.IsTrue(swam); }
            finally { UnityEngine.Object.DestroyImmediate(wall); }
        }

        private static void Cross(Terrain terrain, float water, bool run, out bool swam)
        {
            using var world = new UnityMovementWorld(null, terrain) { WaterLevel = water };
            KinematicState s = Walk(world, water, run, out swam);
            Assert.Greater(s.Pos.Z, 100.0, $"kẹt ở z={s.Pos.Z:F2}, y={s.Pos.Y:F2}, bơi={s.Swimming}");
            Assert.IsFalse(s.Swimming, "lên bờ rồi thì thôi bơi");
        }

        private static KinematicState Walk(UnityMovementWorld world, double water, bool run, out bool swam, double maxSeconds = 40.0)
        {
            var start = new V3(0.0, world.GroundHeight(0.0, 30.0) + LocalKinematics.FEET_OFFSET + 0.02, 30.0);
            var state = new KinematicState { Pos = start, Spawn = start, Grounded = true };
            double now = 1000.0;
            swam = false;
            for (int step = 0; step < 60 * maxSeconds && state.Pos.Z < 100.0; step++)
            {
                now += 1000.0 / 60.0;
                world.SetPosition(state.Pos);
                world.SetGroundedHint(state.Grounded);
                MoveInput input = Input(now, 1, run);
                input.WaterLevel = water;
                MovementStep.Step(state, input, world);
                swam |= state.Swimming;
            }
            return state;
        }
    }
}

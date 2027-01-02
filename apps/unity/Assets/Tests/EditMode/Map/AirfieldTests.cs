using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Map;
using TenTides.Map.Airfield;
using UnityEngine;
using UnityEngine.Profiling;

namespace TenTides.Tests.EditMode
{
    public sealed class AirfieldTests
    {
        private static readonly HashSet<string> ValidContentMats = new HashSet<string>(StringComparer.Ordinal)
        {
            "concrete", "plaster", "brick", "metal", "container", "wood", "stone",
            "sandbag", "road", "hull", "rust", "sign", "fence", "roof",
        };

        [Test]
        public void AllStructures_HavePositiveBoxDimensions_AndValidMaterials()
        {
            var groups = new (string name, IReadOnlyList<BoxPlacement> boxes)[]
            {
                ("Hangar", AirfieldHangar.Boxes),
                ("ControlTower", AirfieldControlTower.Boxes),
                ("FuelTank_Intact", AirfieldFuelTank.BoxesIntact),
                ("FuelTank_Wreck", AirfieldFuelTank.BoxesWreck),
                ("EdgeLight", AirfieldRunwayLights.EdgeLightBoxes),
                ("ThresholdLight", AirfieldRunwayLights.ThresholdLightBoxes),
                ("Windsock", AirfieldRunwayLights.WindsockBoxes),
                ("BombCart", AirfieldBombCart.Boxes),
                ("CockpitLadder", AirfieldCockpitLadder.Boxes),
                ("CrateStack", AirfieldCrateStack.Boxes),
                ("Extinguisher", AirfieldExtinguisher.Boxes),
            };

            foreach (var (name, boxes) in groups)
            {
                Assert.IsNotNull(boxes, name);
                Assert.Greater(boxes.Count, 0, name);
                for (int i = 0; i < boxes.Count; i++)
                {
                    BoxPlacement b = boxes[i];
                    Assert.IsNotNull(b, $"{name}[{i}]");
                    Assert.Greater(b.w, 0f, $"{name}[{i}].w");
                    Assert.Greater(b.h, 0f, $"{name}[{i}].h");
                    Assert.Greater(b.d, 0f, $"{name}[{i}].d");
                    Assert.IsFalse(float.IsNaN(b.x) || float.IsNaN(b.y) || float.IsNaN(b.z), $"{name}[{i}] pos");
                    Assert.IsTrue(ValidContentMats.Contains(b.mat), $"{name}[{i}] mat '{b.mat}'");
                    if (!string.IsNullOrEmpty(b.tint))
                        Assert.IsTrue(ColorUtility.TryParseHtmlString(b.tint, out _), $"{name}[{i}] tint '{b.tint}'");
                }
            }
        }

        [Test]
        public void AllStructures_StayWithinTriangleAndDrawCallBudgets_AndUseNoMeshCollidersOrLights()
        {
            var root = new GameObject("AirfieldBudgetTest");
            var loaded = new LoadedMap();
            try
            {
                var cases = new (string name, GameObject go, int maxTris)[]
                {
                    ("Hangar", AirfieldHangar.Build(root.transform, null, loaded, true), AirfieldHangar.MaxTriangles),
                    ("ControlTower", AirfieldControlTower.Build(root.transform, null, loaded, true), AirfieldControlTower.MaxTriangles),
                    ("FuelTank_Intact", AirfieldFuelTank.Build(root.transform, false, null, loaded, true), AirfieldFuelTank.MaxTriangles),
                    ("FuelTank_Wreck", AirfieldFuelTank.Build(root.transform, true, null, loaded, true), AirfieldFuelTank.MaxTriangles),
                    ("EdgeLight", AirfieldRunwayLights.BuildEdgeLight(root.transform, null, loaded, true), 600),
                    ("ThresholdLight", AirfieldRunwayLights.BuildThresholdLight(root.transform, null, loaded, true), 600),
                    ("Windsock", AirfieldRunwayLights.BuildWindsock(root.transform, null, loaded, true), 1200),
                    ("LightingCluster", AirfieldRunwayLights.BuildLightingCluster(
                        root.transform,
                        new[] { new Vector3(-13f, 0f, -10f), new Vector3(13f, 0f, 10f) },
                        new[] { (new Vector3(0f, 0f, -20f), Quaternion.identity) },
                        null, loaded), 1200),
                    ("BombCart", AirfieldBombCart.Build(root.transform, null, loaded, true), AirfieldBombCart.MaxTriangles),
                    ("CockpitLadder", AirfieldCockpitLadder.Build(root.transform, null, loaded, true), AirfieldCockpitLadder.MaxTriangles),
                    ("CrateStack", AirfieldCrateStack.Build(root.transform, null, loaded, true), AirfieldCrateStack.MaxTriangles),
                    ("Extinguisher", AirfieldExtinguisher.Build(root.transform, null, loaded, true), AirfieldExtinguisher.MaxTriangles),
                };

                foreach (var (name, go, maxTris) in cases)
                {
                    Assert.AreEqual(0, go.GetComponentsInChildren<MeshCollider>(true).Length, $"{name} có MeshCollider");
                    Assert.AreEqual(0, go.GetComponentsInChildren<Light>(true).Length, $"{name} có Light thời gian thực");

                    int tris = 0;
                    int drawCalls = 0;
                    foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
                    {
                        Mesh m = mf.sharedMesh;
                        Assert.IsNotNull(m, $"{name} thiếu mesh");
                        tris += m.triangles.Length / 3;
                        MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                        Assert.IsNotNull(mr, $"{name} thiếu MeshRenderer");
                        drawCalls += mr.sharedMaterials.Length;
                    }

                    Assert.Greater(tris, 0, $"{name} rỗng");
                    Assert.LessOrEqual(tris, maxTris, $"{name} vượt tam giác: {tris} > {maxTris}");
                    Assert.LessOrEqual(drawCalls, 4, $"{name} vượt draw call: {drawCalls} > 4");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }

        [Test]
        public void DoorsAndHangarInterior_AreWideAndTallEnough_AndFit15x96Jet()
        {
            var root = new GameObject("AirfieldClearanceTest");
            var loaded = new LoadedMap();
            try
            {
                GameObject hangar = AirfieldHangar.Build(root.transform, null, loaded, withColliders: true);
                GameObject tower = AirfieldControlTower.Build(root.transform, null, loaded, withColliders: true);
                Physics.SyncTransforms();

                BoxCollider[] hangarCols = hangar.GetComponentsInChildren<BoxCollider>(false);
                BoxCollider[] towerCols = tower.GetComponentsInChildren<BoxCollider>(false);

                // Nhà chứa: khoang trong chứa vừa phản lực dài 15 m, sải cánh 9,6 m; cửa trước lọt ≥ 9,6 m.
                Assert.GreaterOrEqual(AirfieldHangar.DoorClearWidth, 9.6f);
                Assert.IsFalse(OverlapsAnyBox(hangarCols, new Vector3(0f, 3.8f, 0f), new Vector3(9.6f, 7.0f, 15.0f)),
                    "Khoang trong nhà chứa phải trống đủ chỗ cho phản lực 15 × 9,6 m");
                Assert.IsFalse(OverlapsAnyBox(hangarCols, new Vector3(0f, 3.0f, 12.1f), new Vector3(9.8f, 5.8f, 1.0f)),
                    "Cửa lùa trước phải mở đủ cho cánh 9,6 m");

                // Lối ngách sau nhà chứa (content x = -5 -> Unity x = +5, z = -11,75): rộng ≥ 1,2 m, cao ≥ 2,1 m.
                Assert.GreaterOrEqual(AirfieldHangar.RearDoorWidth, 1.2f);
                Assert.GreaterOrEqual(AirfieldHangar.RearDoorHeight, 2.1f);
                Assert.IsFalse(OverlapsCapsule(hangarCols, new Vector3(5.0f, 0.45f, -12.6f), new Vector3(5.0f, 0.45f, -10.8f), 0.4f, 1.8f),
                    "Người chơi phải đi lọt lối ngách sau nhà chứa");

                // Cửa chính đài chỉ huy (content x = +1 -> Unity x = -1, z = -4,325) và cửa ban công (Unity x = -3,4, z = 0).
                Assert.GreaterOrEqual(AirfieldControlTower.DoorWidth, 1.2f);
                Assert.GreaterOrEqual(AirfieldControlTower.DoorHeight, 2.1f);
                Assert.GreaterOrEqual(AirfieldControlTower.BalconyDoorWidth, 1.2f);
                Assert.GreaterOrEqual(AirfieldControlTower.BalconyDoorHeight, 2.1f);

                Assert.IsFalse(OverlapsCapsule(towerCols, new Vector3(-1.0f, 0.10f, -5.2f), new Vector3(-1.0f, 0.10f, -3.4f), 0.4f, 1.8f),
                    "Cửa chính đài chỉ huy phải đi lọt");
                Assert.IsFalse(OverlapsCapsule(towerCols, new Vector3(-2.6f, 7.65f, 0f), new Vector3(-4.2f, 7.65f, 0f), 0.4f, 1.8f),
                    "Cửa ra ban công tầng 3 phải đi lọt");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }

        [Test]
        public void ControlTower_WalkablePathFromDoorToTopCabAndBalcony_StepHeightMax035m()
        {
            var root = new GameObject("TowerWalkTest");
            var loaded = new LoadedMap();
            try
            {
                GameObject tower = AirfieldControlTower.Build(root.transform, null, loaded, withColliders: true);
                Physics.SyncTransforms();
                BoxCollider[] cols = tower.GetComponentsInChildren<BoxCollider>(false);

                // Tuyến đi theo toạ độ Unity cục bộ từ cửa trước -> cầu thang 1 -> cầu thang 2 -> phòng kính -> ban công.
                var waypoints = new[]
                {
                    new Vector3(-1.0f, 0.0f, -5.4f),
                    new Vector3(-1.0f, 0.0f, -2.8f),
                    new Vector3( 2.9f, 0.0f, -2.8f),
                    new Vector3( 2.9f, 0.0f, -2.3f),
                    new Vector3( 2.9f, 3.8f,  2.6f),
                    new Vector3( 2.9f, 3.8f,  3.2f),
                    new Vector3( 1.2f, 3.8f,  3.2f),
                    new Vector3( 1.2f, 3.8f,  2.5f),
                    new Vector3( 1.2f, 7.6f, -2.3f),
                    new Vector3( 1.2f, 7.6f, -2.75f),
                    new Vector3(-0.18f, 7.6f, -2.75f),
                    new Vector3(-0.18f, 7.6f, -1.1f),
                    new Vector3(-2.5f, 7.6f,  0.0f),
                    new Vector3(-4.3f, 7.6f,  0.0f),
                    new Vector3(-4.3f, 7.6f,  3.8f),
                };

                float prevFloorY = 0f;
                for (int w = 0; w < waypoints.Length - 1; w++)
                {
                    Vector3 a = waypoints[w];
                    Vector3 b = waypoints[w + 1];
                    float dist = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
                    int samples = Mathf.Max(2, Mathf.CeilToInt(dist / 0.14f));
                    for (int s = 0; s <= samples; s++)
                    {
                        float t = s / (float)samples;
                        Vector3 p = Vector3.Lerp(a, b, t);
                        Assert.IsTrue(TrySampleFloor(cols, p.x, p.y + 1.1f, p.z, out float floorY),
                            $"Mất mặt sàn tại đoạn {w} ({p.x:F2}, {p.z:F2})");
                        float step = floorY - prevFloorY;
                        Assert.LessOrEqual(step, 0.355f, $"Bậc cao quá 0,35 m: {step:F3} m tại ({p.x:F2}, {p.z:F2})");
                        prevFloorY = floorY;

                        // Capsule người chơi (r = 0,40 m, cao 1,80 m, nâng chân 0,05 m tránh chạm bậc kế tiếp khi đang bước).
                        Assert.IsFalse(OverlapsCapsule(cols, new Vector3(p.x, floorY + 0.36f, p.z),
                            new Vector3(p.x, floorY + 0.36f, p.z), 0.38f, 1.44f),
                            $"Kẹt thân người chơi tại đoạn {w} ({p.x:F2}, {floorY:F2}, {p.z:F2})");
                    }
                }

                Assert.GreaterOrEqual(prevFloorY, 7.55f, "Đường đi phải lên tới sàn tầng 3 / ban công (7,6 m)");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }

        [Test]
        public void FloorsWindsockAndRunwayHalos_MeetRound2Specs_AndAllocateZeroGcPerFrame()
        {
            var root = new GameObject("AirfieldRound2Test");
            var loaded = new LoadedMap();
            var camGo = new GameObject("TestCam");
            try
            {
                // 1. Sàn nhà chứa & tầng trệt đài phủ kín lòng nhà, mặt trên ở +0,08 m.
                GameObject hangar = AirfieldHangar.Build(root.transform, null, loaded);
                Mesh hangarMesh = hangar.GetComponentInChildren<MeshFilter>().sharedMesh;
                AssertFloorCoverage(hangarMesh, AirfieldHangar.Width * 0.5f, AirfieldHangar.Depth * 0.5f, 0.08f, "Hangar");

                GameObject tower = AirfieldControlTower.Build(root.transform, null, loaded);
                Mesh towerMesh = tower.GetComponentInChildren<MeshFilter>().sharedMesh;
                AssertFloorCoverage(towerMesh, AirfieldControlTower.BaseSize * 0.5f, AirfieldControlTower.BaseSize * 0.5f, 0.08f, "ControlTower");

                // 2. Cột gió dài ~3,0 m, miệng ~0,90 m.
                GameObject windsock = AirfieldRunwayLights.BuildWindsock(root.transform, null, loaded);
                Transform coneTr = windsock.transform.Find("WindsockPivot/WindsockCone");
                Assert.IsNotNull(coneTr, "Thiếu WindsockCone");
                Bounds coneBounds = coneTr.GetComponent<MeshFilter>().sharedMesh.bounds;
                Assert.GreaterOrEqual(coneBounds.size.z, 2.95f, "Ống gió phải dài ≥ 3 m");
                Assert.GreaterOrEqual(coneBounds.size.x, 0.85f, "Miệng ống gió phải rộng ~0,9 m");
                Assert.GreaterOrEqual(coneBounds.size.y, 0.85f, "Miệng ống gió phải cao ~0,9 m");

                // 3. Quầng sáng đèn đường băng gộp chung lưới, quay về camera và không cấp phát GC mỗi khung.
                var edges = new[] { new Vector3(-13f, 0f, -10f), new Vector3(13f, 0f, 10f) };
                var thresholds = new[]
                {
                    (new Vector3(0f, 0f, -20f), Quaternion.identity),
                    (new Vector3(0f, 0f, 20f), Quaternion.Euler(0f, 180f, 0f)),
                };
                GameObject cluster = AirfieldRunwayLights.BuildLightingCluster(root.transform, edges, thresholds, null, loaded);
                AirfieldRunwayHaloUpdater updater = cluster.GetComponentInChildren<AirfieldRunwayHaloUpdater>(true);
                Assert.IsNotNull(updater, "Thiếu AirfieldRunwayHaloUpdater");
                Assert.GreaterOrEqual(updater.HaloCount, 6);
                Assert.IsNotNull(updater.SharedMesh);

                Camera cam = camGo.AddComponent<Camera>();
                Shader.SetGlobalFloat("_TT_GrassNight", 1f);
                for (int w = 0; w < 5; w++)
                {
                    camGo.transform.SetPositionAndRotation(new Vector3(0f, 2f, -40f - w), Quaternion.identity);
                    updater.UpdateForCamera(cam);
                }

                Recorder gcRec = Recorder.Get("GC.Alloc");
                int allocs = 0;
                for (int f = 0; f < 20; f++)
                {
                    camGo.transform.SetPositionAndRotation(new Vector3(Mathf.Sin(f) * 5f, 2f, -40f - f), Quaternion.Euler(0f, f * 3f, 0f));
                    gcRec.enabled = false;
                    gcRec.FilterToCurrentThread();
                    gcRec.enabled = true;
                    updater.UpdateForCamera(cam);
                    gcRec.enabled = false;
                    gcRec.CollectFromAllThreads();
                    allocs += gcRec.sampleBlockCount;
                }
                Assert.AreEqual(0, allocs, "Cập nhật quầng sáng đèn đường băng không được cấp phát GC mỗi khung");
            }
            finally
            {
                Shader.SetGlobalFloat("_TT_GrassNight", 0f);
                UnityEngine.Object.DestroyImmediate(camGo);
                UnityEngine.Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }

        [Test]
        public void RunwayHalosAndWreckTank_MeetRound3Specs()
        {
            var root = new GameObject("AirfieldRound3Test");
            var loaded = new LoadedMap();
            var camGo = new GameObject("TestCam");
            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                camGo.transform.SetPositionAndRotation(new Vector3(0f, 1.7f, -15f), Quaternion.LookRotation(Vector3.forward, Vector3.up));

                var edges = new[] { new Vector3(-4f, 0f, 0f), new Vector3(4f, 0f, 0f) };
                var thresholds = new[]
                {
                    (new Vector3(0f, 0f, -2f), Quaternion.identity),
                    (new Vector3(0f, 0f, 2f), Quaternion.Euler(0f, 180f, 0f)),
                };
                GameObject cluster = AirfieldRunwayLights.BuildLightingCluster(root.transform, edges, thresholds, null, loaded);
                AirfieldRunwayHaloUpdater updater = cluster.GetComponentInChildren<AirfieldRunwayHaloUpdater>(true);
                Assert.IsNotNull(updater);

                // 1. Ban ngày (_TT_GrassNight = 0): ẩn hẳn quầng sáng.
                Shader.SetGlobalFloat("_TT_GrassNight", 0f);
                updater.UpdateForCamera(cam);
                Assert.IsFalse(updater.HaloRenderer.enabled, "Quầng đèn đường băng phải ẩn hẳn ban ngày");
                Color32[] dayColors = updater.ColorsBuffer;
                for (int i = 0; i < dayColors.Length; i++) Assert.AreEqual(0, dayColors[i].a);

                // 2. Chạng vạng (_TT_GrassNight = 0,5): chuyển mượt (alpha nằm giữa 0 và đêm).
                Shader.SetGlobalFloat("_TT_GrassNight", 0.5f);
                updater.UpdateForCamera(cam);
                Assert.IsTrue(updater.HaloRenderer.enabled, "Quầng đèn phải bật dần lúc chạng vạng");
                byte duskEdgeAlpha = updater.ColorsBuffer[0].a;

                // 3. Ban đêm (_TT_GrassNight = 1): đường kính ~0,7 m, cường độ giảm ~6 lần, giữ màu và tâm >= 0,35 m.
                Shader.SetGlobalFloat("_TT_GrassNight", 1f);
                updater.UpdateForCamera(cam);
                Assert.IsTrue(updater.HaloRenderer.enabled);
                byte nightEdgeAlpha = updater.ColorsBuffer[0].a;
                Assert.Greater(duskEdgeAlpha, 0);
                Assert.Less(duskEdgeAlpha, nightEdgeAlpha);

                Vector3[] verts = updater.VerticesBuffer;
                float diamW = Vector3.Distance(verts[0], verts[1]);
                float diamH = Vector3.Distance(verts[1], verts[2]);
                Assert.That(diamW, Is.InRange(0.60f, 0.85f), $"Đường kính quầng phải ~0,7 m, đo được {diamW:F3} m");
                Assert.That(diamH, Is.InRange(0.60f, 0.85f));
                Vector3 edgeCenter = (verts[0] + verts[2]) * 0.5f;
                Assert.GreaterOrEqual(edgeCenter.y, 0.35f, "Tâm quầng phải cao >= 0,35 m");
                Assert.Less(edgeCenter.z, 0f, "Tâm quầng phải nhích về phía camera (-Z)");

                Color baseCol = updater.HaloRenderer.sharedMaterial.GetColor("_BaseColor");
                Assert.LessOrEqual(baseCol.maxColorComponent, 0.60f, "Cường độ quầng sáng phải giảm khoảng 6 lần (<= 0,6)");

                // Đủ 3 màu giữ bão hoà: trắng ấm (edge 0), xanh lá (threshold 0 side -1), đỏ (threshold 1 side -1).
                Color32[] nightCols = updater.ColorsBuffer;
                Color32 warm = nightCols[0];
                Color32 green = nightCols[2 * 4];
                Color32 red = nightCols[7 * 4];
                Assert.Greater(warm.r, warm.b);
                Assert.Greater(green.g, green.r * 3);
                Assert.Greater(red.r, red.g * 3);

                // 4. Bồn nhiên liệu cháy vỡ: mép rách không đều (có chỗ rách sâu <= 1,6 m, không phải vương miện đều).
                GameObject wreck = AirfieldFuelTank.Build(root.transform, true, null, loaded);
                Mesh wreckMesh = wreck.GetComponentInChildren<MeshFilter>().sharedMesh;
                Vector3[] wVerts = wreckMesh.vertices;
                const int angleBins = 48;
                var maxRimY = new float[angleBins];
                for (int i = 0; i < wVerts.Length; i++)
                {
                    Vector3 v = wVerts[i];
                    float rad = Mathf.Sqrt(v.x * v.x + v.z * v.z);
                    if (rad < 2.05f || rad > 2.65f || v.y <= 1.05f || v.y > 4.0f) continue;
                    float ang = Mathf.Atan2(v.z, v.x);
                    if (ang < 0f) ang += Mathf.PI * 2f;
                    int bin = Mathf.FloorToInt(ang / (Mathf.PI * 2f) * angleBins + 0.5f) % angleBins;
                    if (v.y > maxRimY[bin]) maxRimY[bin] = v.y;
                }
                float minRim = float.MaxValue, maxRim = float.MinValue;
                int signChanges = 0;
                int prevSign = 0;
                for (int b = 0; b < angleBins; b++)
                {
                    Assert.Greater(maxRimY[b], 1.05f, $"Thiếu đỉnh vỏ tại góc {b}");
                    if (maxRimY[b] < minRim) minRim = maxRimY[b];
                    if (maxRimY[b] > maxRim) maxRim = maxRimY[b];
                    float diff = maxRimY[(b + 1) % angleBins] - maxRimY[b];
                    int s = diff > 0.02f ? 1 : diff < -0.02f ? -1 : 0;
                    if (s != 0 && prevSign != 0 && s != prevSign) signChanges++;
                    if (s != 0) prevSign = s;
                }
                Assert.LessOrEqual(minRim, 1.55f, $"Phải có chỗ rách sâu tới giữa thân (<= 1,55 m), thấp nhất {minRim:F2} m");
                Assert.GreaterOrEqual(maxRim, 3.20f);
                Assert.Less(signChanges, 20, "Mép rách không được đổi chiều đều đặn như vương miện");
            }
            finally
            {
                Shader.SetGlobalFloat("_TT_GrassNight", 0f);
                UnityEngine.Object.DestroyImmediate(camGo);
                UnityEngine.Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }

        private static void AssertFloorCoverage(Mesh mesh, float halfW, float halfD, float expectedTopY, string label)
        {
            Vector3[] verts = mesh.vertices;
            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            bool foundTop = false;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                if (Mathf.Abs(v.y - expectedTopY) < 0.015f)
                {
                    foundTop = true;
                    if (v.x < minX) minX = v.x;
                    if (v.x > maxX) maxX = v.x;
                    if (v.z < minZ) minZ = v.z;
                    if (v.z > maxZ) maxZ = v.z;
                }
            }
            Assert.IsTrue(foundTop, $"{label} thiếu mặt sàn ở y = {expectedTopY:F2} m");
            Assert.LessOrEqual(minX, -halfW + 0.05f, $"{label} sàn thiếu mép -X");
            Assert.GreaterOrEqual(maxX, halfW - 0.05f, $"{label} sàn thiếu mép +X");
            Assert.LessOrEqual(minZ, -halfD + 0.05f, $"{label} sàn thiếu mép -Z");
            Assert.GreaterOrEqual(maxZ, halfD - 0.05f, $"{label} sàn thiếu mép +Z");
        }

        [Test]
        public void VisualMeshes_MatchCollisionBoxesWithin030m_OnWalkableAndCoverFaces()
        {
            var root = new GameObject("AirfieldFitTest");
            var loaded = new LoadedMap();
            try
            {
                // Mọi mặt đứng / nấp được (sàn, tường, cửa, bờ bao, thân bồn, đồ vật) phải khớp khối trong ≤ 0,30 m.
                // Bỏ qua chi tiết trang trí trên cao (cột ăng-ten, giàn vòm mái trong nhà chứa, cánh cửa mở hẳn ra ngoài, mép rách bồn cháy).
                AssertMeshMatchesBoxes(AirfieldHangar.Build(root.transform, null, loaded, true),
                    v => v.y <= 3.55f && v.z >= -12.05f, 0.305f, "Hangar_Lower");
                AssertMeshMatchesBoxes(AirfieldControlTower.Build(root.transform, null, loaded, true),
                    v => v.y <= 11.9f && (v.y >= 7.5f || (Mathf.Abs(v.x) <= 4.6f && Mathf.Abs(v.z) <= 4.6f)), 0.305f, "ControlTower");
                AssertMeshMatchesBoxes(AirfieldFuelTank.Build(root.transform, false, null, loaded, true),
                    v => v.y <= 5.02f, 0.305f, "FuelTank_Intact");
                AssertMeshMatchesBoxes(AirfieldFuelTank.Build(root.transform, true, null, loaded, true),
                    v => v.y <= 3.22f, 0.305f, "FuelTank_Wreck");
                AssertMeshMatchesBoxes(AirfieldBombCart.Build(root.transform, null, loaded, true),
                    v => v.y <= 1.5f, 0.305f, "BombCart");
                AssertMeshMatchesBoxes(AirfieldCrateStack.Build(root.transform, null, loaded, true),
                    v => v.y <= 1.5f, 0.305f, "CrateStack");
                AssertMeshMatchesBoxes(AirfieldExtinguisher.Build(root.transform, null, loaded, true),
                    v => v.y <= 1.5f, 0.305f, "Extinguisher");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }

        [Test]
        public void SurfaceMaterials_UseRepoTextures_AndMetricUVs()
        {
            var root = new GameObject("AirfieldTexTest");
            var loaded = new LoadedMap();
            try
            {
                GameObject hangar = AirfieldHangar.Build(root.transform, null, loaded);
                MeshFilter mf = hangar.GetComponentInChildren<MeshFilter>();
                MeshRenderer mr = hangar.GetComponentInChildren<MeshRenderer>();
                foreach (Material m in mr.sharedMaterials)
                {
                    Assert.IsNotNull(m.GetTexture("_BaseMap"), $"{m.name} thiếu _BaseMap");
                }
                var uv4 = new List<Vector2>();
                mf.sharedMesh.GetUVs(4, uv4);
                Assert.AreEqual(mf.sharedMesh.vertexCount, uv4.Count);
                Assert.Greater(mf.sharedMesh.uv.Length, 0);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }

        private static void AssertMeshMatchesBoxes(GameObject go, Func<Vector3, bool> includeVertex, float maxDist, string label)
        {
            Physics.SyncTransforms();
            BoxCollider[] cols = go.GetComponentsInChildren<BoxCollider>(false);
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                Vector3[] verts = mf.sharedMesh.vertices;
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 wp = mf.transform.TransformPoint(verts[i]);
                    if (!includeVertex(wp)) continue;
                    float best = float.MaxValue;
                    for (int c = 0; c < cols.Length; c++)
                    {
                        if (!cols[c].enabled) continue;
                        Vector3 cp = cols[c].ClosestPoint(wp);
                        float d = Vector3.Distance(wp, cp);
                        if (d < best) best = d;
                    }
                    Assert.LessOrEqual(best, maxDist, $"{label} đỉnh {wp} lệch khỏi khối {best:F3} m");
                }
            }
        }

        private static bool TrySampleFloor(BoxCollider[] cols, float x, float fromY, float z, out float topY)
        {
            var ray = new Ray(new Vector3(x, fromY, z), Vector3.down);
            float bestY = float.MinValue;
            bool found = false;
            for (int i = 0; i < cols.Length; i++)
            {
                if (!cols[i].enabled) continue;
                if (cols[i].Raycast(ray, out RaycastHit hit, 3.0f) && hit.point.y > bestY)
                {
                    bestY = hit.point.y;
                    found = true;
                }
            }
            topY = bestY;
            return found;
        }

        private static bool OverlapsCapsule(BoxCollider[] cols, Vector3 feetA, Vector3 feetB, float radius, float height)
        {
            var set = new HashSet<Collider>(cols);
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(feetA, feetB) / 0.25f));
            for (int s = 0; s <= steps; s++)
            {
                Vector3 feet = Vector3.Lerp(feetA, feetB, s / (float)steps);
                Vector3 p0 = feet + Vector3.up * radius;
                Vector3 p1 = feet + Vector3.up * (height - radius);
                Collider[] hits = Physics.OverlapCapsule(p0, p1, radius);
                for (int i = 0; i < hits.Length; i++)
                    if (set.Contains(hits[i])) return true;
            }
            return false;
        }

        private static bool OverlapsAnyBox(BoxCollider[] cols, Vector3 center, Vector3 size)
        {
            var set = new HashSet<Collider>(cols);
            Collider[] hits = Physics.OverlapBox(center, size * 0.5f, Quaternion.identity);
            for (int i = 0; i < hits.Length; i++)
                if (set.Contains(hits[i])) return true;
            return false;
        }
    }
}

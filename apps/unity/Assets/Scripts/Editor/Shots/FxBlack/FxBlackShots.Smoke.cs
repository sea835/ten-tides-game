using System;
using System.IO;
using System.Text;
using TenTides.DestructionView;
using TenTides.FxDiagnostics;
using TenTides.Map;
using TenTides.VehiclesView;
using TenTides.WreckSmoke;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TenTides.EditorTools.FxBlackShots
{
    /// <summary>
    /// Kịch bản khói/hạt của FX-BLACK-FIX: (1) <see cref="SmokeCover"/> đo % điểm ảnh bị khói bom khói che khi đứng trong tâm, cách 6 m, cách 14 m;
    /// (2) <see cref="RingBuffer"/> dựng Alamein + 10 vụ nổ + 3 bom khói + 4 xác cháy + vết xích rồi render 420 khung liền, đếm cảnh báo
    /// "Ran out of Graphics Ring Buffer space" trong log và ghi bảng byte động mỗi khung theo nguồn.
    /// Chạy: <c>TT_SHOT_TAG=before|after unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.FxBlackShots.FxBlackShots.SmokeCover</c>.
    /// </summary>
    public static partial class FxBlackShots
    {
        private const float Dt = 1f / 30f;

        private static Vector3 FlatSpot(Rig rig, float x, float z)
        {
            Terrain t = rig.Map.Terrain;
            float y = t != null ? t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y : 0f;
            return new Vector3(x, y, z);
        }

        private static void SimAll(float seconds, SmokeFx smoke, Action<float> perStep)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(seconds / Dt));
            CombatFx cfx = UnityEngine.Object.FindFirstObjectByType<CombatFx>();
            ParticleSystem[] all = UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None);
            for (int i = 0; i < n; i++)
            {
                perStep?.Invoke(Dt);
                if (cfx != null) cfx.Step(Dt);
                foreach (ParticleSystem ps in all)
                {
                    if (ps != null) ps.Simulate(Dt, false, false, false);
                }
            }
        }

        private static float[] Lum(Color32[] px)
        {
            var l = new float[px.Length];
            for (int i = 0; i < px.Length; i++) l[i] = (0.2126f * px[i].r + 0.7152f * px[i].g + 0.0722f * px[i].b) / 255f;
            return l;
        }

        /// <summary>
        /// Dựng lại "trước sửa" cho phép đo so sánh: vật liệu khói nhân bản với mờ sát camera 0,35–1,6 m, maxParticleSize 4, trần 420/260/220.
        /// (Chỉ trong bộ nhớ; không chạm tệp .mat.)
        /// </summary>
        private static void MakeLegacy(SmokeFx smoke, StringBuilder log)
        {
            var legacyMat = new Material(smoke.SharedMaterial) { name = "Legacy_SmokeLit" };
            legacyMat.SetFloat("_CameraNearFadeDistance", 0.35f);
            legacyMat.SetFloat("_CameraFarFadeDistance", 1.6f);
            legacyMat.SetVector("_CameraFadeParams", new Vector4(0.35f, 1f / 1.25f, 0f, 0f));
            foreach (ParticleSystem ps in new[] { smoke.Blast, smoke.Dense, smoke.Billow })
            {
                var psr = ps.GetComponent<ParticleSystemRenderer>();
                psr.sharedMaterial = legacyMat;
                psr.maxParticleSize = 4f;
            }
            var m = smoke.Blast.main; m.maxParticles = 260;
            m = smoke.Dense.main; m.maxParticles = 420;
            m = smoke.Billow.main; m.maxParticles = 220;
            log.AppendLine("[LEGACY] mờ sát camera 0,35–1,6 m, maxParticleSize 4, trần 260/420/220");
        }

        public static void SmokeCover()
        {
            var log = new StringBuilder();
            string dir = ShotDir();
            string tag = Tag();
            Rig rig = null;
            GameObject smokeGo = null;
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                rig = Setup("alamein", 1u);
                rig.Atmo.Snap(0.42, "clear", rig.Biome);
                Vector3 centre = FlatSpot(rig, 0f, 0f);
                smokeGo = new GameObject("FxBlackSmoke");
                var smoke = smokeGo.AddComponent<SmokeFx>();
                smoke.SetLibrary(DestructionFxLibrary.Load());
                if (!smoke.EnsureBuilt()) throw new InvalidOperationException("SmokeFx không dựng được (thiếu DestructionFxLibrary)");
                if (Environment.GetEnvironmentVariable("TT_LEGACY") == "1") MakeLegacy(smoke, log);

                bool blast = Environment.GetEnvironmentVariable("TT_SMOKE_KIND") == "blast";
                string kind = blast ? "blast" : "grenade";
                foreach (float dist in blast ? new[] { 0f, 3f, 8f } : new[] { 0f, 6f, 14f })
                {
                    smoke.ClearAll();
                    Vector3 eye = centre + new Vector3(0f, 1.7f, -dist);
                    rig.Cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(new Vector3(0f, 0f, 1f), Vector3.up));
                    rig.Cam.fieldOfView = 70f;
                    float[] refLum = Lum(Grab(rig));
                    double left = 20.0;
                    float acc = 0f;
                    if (blast)
                    {
                        // Đạn pháo rơi sát chân: 3 đợt khói đen nổ lên ngay quanh camera (cỡ 2,5–4,6 m, nở ×2,6).
                        for (int i = 0; i < 3; i++) smoke.EmitBlast(centre, true, "high");
                        SimAll(2.5f, smoke, null);
                    }
                    else
                    {
                        for (int i = 0; i < SmokeFx.GrenadeOpeningPuffs; i++) smoke.EmitGrenadePuff(centre, left);
                        SimAll(7f, smoke, dt =>
                        {
                            left -= dt;
                            acc += dt * SmokeMath.GrenadeRate(left, 0.0);
                            while (acc >= 1f)
                            {
                                acc -= 1f;
                                smoke.EmitGrenadePuff(centre, left);
                            }
                        });
                    }
                    Color32[] px = Grab(rig);
                    float[] lum = Lum(px);
                    int covered = 0, white = 0, strong = 0, lower = 0, lowerStrong = 0;
                    double sumDiff = 0;
                    int w = rig.Readback.width;
                    for (int i = 0; i < lum.Length; i++)
                    {
                        float diff = Mathf.Abs(lum[i] - refLum[i]);
                        sumDiff += diff;
                        if (diff > 0.06f) covered++;
                        if (diff > 0.25f) strong++;
                        // Nửa dưới ảnh (mặt đất trước mặt): khói ở đây là khói sát người chơi, che hẳn tầm nhìn xuống đất.
                        if (i / w < rig.Readback.height / 2)
                        {
                            lower++;
                            if (diff > 0.25f) lowerStrong++;
                        }
                        if (lum[i] > 0.78f && Mathf.Abs(px[i].r - px[i].b) < 24) white++;
                    }
                    string name = $"smokecover_{kind}_{tag}_d{dist:F0}";
                    File.WriteAllBytes(Path.Combine(dir, name + ".png"), rig.Readback.EncodeToPNG());
                    FxBudget.Report rep = FxBudget.Snapshot();
                    log.AppendLine($"{name}: che(>0.06)={100f * covered / lum.Length:F1}% cheMạnh(>0.25)={100f * strong / lum.Length:F1}% cheMạnhNửaDưới={100f * lowerStrong / Mathf.Max(1, lower):F1}% lệchTB={sumDiff / lum.Length:F3} trắng={100f * white / lum.Length:F1}% hạtSống={smoke.ActiveParticleCount} maxKích={rep.MaxSizeMeters:F1}m");
                }
            }
            catch (Exception e)
            {
                log.AppendLine(e.ToString());
                Debug.LogException(e);
            }
            finally
            {
                if (smokeGo != null) UnityEngine.Object.DestroyImmediate(smokeGo);
                if (rig != null) Teardown(rig);
                File.WriteAllText(Path.Combine(dir, $"smokecover_{Environment.GetEnvironmentVariable("TT_SMOKE_KIND") ?? "grenade"}_{tag}_log.txt"), log.ToString());
                Debug.Log("[FxBlackShots.SmokeCover]\n" + log);
            }
        }

        public static void RingBuffer()
        {
            var log = new StringBuilder();
            string dir = ShotDir();
            string tag = Tag();
            Rig rig = null;
            GameObject smokeGo = null, tmGo = null, vmGo = null;
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                rig = Setup("alamein", 1u);
                rig.Atmo.Snap(0.42, "cloudy", rig.Biome);
                Vector3 centre = FlatSpot(rig, 0f, 0f);
                rig.Cam.transform.SetPositionAndRotation(centre + new Vector3(0f, 1.7f, -22f), Quaternion.LookRotation(Vector3.forward, Vector3.up));
                rig.Cam.fieldOfView = 70f;

                smokeGo = new GameObject("FxBlackSmoke");
                var smoke = smokeGo.AddComponent<SmokeFx>();
                smoke.SetLibrary(DestructionFxLibrary.Load());
                smoke.EnsureBuilt();
                CombatFx cfx = CombatFx.Instance;

                // Camera phụ như ViewModelCamera: chỉ thấy lớp 7, không thấy lớp Default.
                vmGo = new GameObject("FxBlackVmCam");
                Camera vmCam = vmGo.AddComponent<Camera>();
                // TT_LEGACY=1: camera phụ thấy cả lớp Default như trước sửa (MapVegetation gửi ma trận cho cả hai camera).
                vmCam.cullingMask = Environment.GetEnvironmentVariable("TT_LEGACY") == "1" ? ~0 : 1 << 7;
                vmCam.targetTexture = rig.Rt;
                vmCam.transform.SetPositionAndRotation(rig.Cam.transform.position, rig.Cam.transform.rotation);
                vmCam.enabled = false;

                tmGo = new GameObject("FxBlackTrackMarks");
                var tm = tmGo.AddComponent<TrackMarkRenderer>();

                var rng = new System.Random(11);
                int warn = 0;
                Application.LogCallback cb = (cond, st, type) => { if (cond != null && cond.Contains(FxBudget.RingBufferWarning)) warn++; };
                Application.logMessageReceived += cb;
                long mainBytes = 0, vmBytes = 0;
                FxBudget.Report peak = null;
                int peakAlive = 0;
                float t = 0f;
                const int Frames = 420;
                int skippedBefore = MapVegetation.SkippedCameraCount;
                MapVegetation veg = rig.Map.Vegetation;
                for (int f = 0; f < Frames; f++)
                {
                    t += Dt;
                    // 10 vụ nổ rải trong 14 s, 3 bom khói, 4 xác cháy liên tục, vết xích mỗi 12 khung.
                    if (f % 42 == 0 && f / 42 < 10)
                    {
                        Vector3 at = centre + new Vector3((float)(rng.NextDouble() * 24 - 12), 0f, (float)(rng.NextDouble() * 20));
                        cfx.Explode(f % 3 == 0 ? ExplosionKind.Shell : (f % 3 == 1 ? ExplosionKind.Grenade : ExplosionKind.Mine), at, 1.2f);
                    }

                    if (f == 0 || f == 60 || f == 120) smoke.EmitBlast(centre + new Vector3(f / 10f - 6f, 0f, 8f), true, "high");
                    for (int g = 0; g < 3; g++)
                    {
                        if (f >= g * 60 && f % 2 == 0) smoke.EmitGrenadePuff(centre + new Vector3(g * 9f - 9f, 0f, 14f), 20.0);
                    }

                    if (f % 3 == 0)
                    {
                        for (int w = 0; w < 4; w++) cfx.EmitWreckBurn(centre + new Vector3(w * 7f - 10f, 0f, 24f), 1.15f, 1f, new Vector2(1f, 0.5f), 1f);
                    }

                    if (f % 12 == 0)
                    {
                        Vector3 a = centre + new Vector3(f * 0.05f, 0f, 2f);
                        tm.Add(a, a + new Vector3(1.2f, 0f, 0.3f), 0.45f, t, null);
                    }

                    tm.Refresh(t);
                    SimAll(Dt, smoke, null);
                    rig.Cam.Render();
                    mainBytes += (long)veg.InstancesLastCamera * MapVegetation.BytesPerInstance;
                    int submits = MapVegetation.SubmitCount;
                    vmCam.Render();
                    if (MapVegetation.SubmitCount != submits) vmBytes += (long)veg.InstancesLastCamera * MapVegetation.BytesPerInstance;
                    if (f % 10 == 0)
                    {
                        FxBudget.Report rep = FxBudget.Snapshot();
                        if (rep.TotalAlive > peakAlive)
                        {
                            peakAlive = rep.TotalAlive;
                            peak = rep;
                        }
                    }
                }

                Application.logMessageReceived -= cb;
                File.WriteAllBytes(Path.Combine(dir, $"ringbuffer_{tag}_last.png"), rig.Readback.EncodeToPNG());
                log.AppendLine($"[ringbuffer {tag}] khung={Frames} cảnhBáoRingBuffer(Debug.Log)={warn} (đếm thêm trong exec.log bằng grep)");
                log.AppendLine($"ma trận cây mỗi khung: camChính={mainBytes / Frames} B, camPhụ(chỉ lớp 7)={vmBytes / Frames} B, camPhụ bịBỏQua={MapVegetation.SkippedCameraCount - skippedBefore}/{Frames}");
                log.AppendLine($"vếtXích: đẩyĐỉnh={tm.VertexUploadCount} đẩyMàu={tm.ColorUploadCount} byte={tm.UploadedBytes} làmTươi={tm.RefreshCount}");
                if (peak != null) log.AppendLine(peak.Format());
            }
            catch (Exception e)
            {
                log.AppendLine(e.ToString());
                Debug.LogException(e);
            }
            finally
            {
                if (vmGo != null) UnityEngine.Object.DestroyImmediate(vmGo);
                if (smokeGo != null) UnityEngine.Object.DestroyImmediate(smokeGo);
                if (tmGo != null) UnityEngine.Object.DestroyImmediate(tmGo);
                if (rig != null) Teardown(rig);
                File.WriteAllText(Path.Combine(dir, $"ringbuffer_{tag}_log.txt"), log.ToString());
                Debug.Log("[FxBlackShots.RingBuffer]\n" + log);
            }
        }
    }
}

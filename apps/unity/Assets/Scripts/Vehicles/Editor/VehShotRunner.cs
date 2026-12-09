using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using TenTides.AirView;
using TenTides.Core.Air;
using TenTides.Core.Vehicles;
using TenTides.Map;
using TenTides.Net.Schema;
using TenTides.TerrainView;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.VehiclesView.Editor
{
    /// <summary>
    /// Ảnh kiểm tra xe (B-VEH-1..5), chạy nền ở Edit mode: <c>TT_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh … TenTides.EditorTools.Shots.VehShots.Run</c>.
    /// Mở cảnh P2_Battle (không lưu), nạp bản đồ bằng MapLoader, gắn vân đất, rồi điều khiển VehicleWorld/AirWorld thật của cảnh
    /// qua StepVisuals từng khung 1/60 s (cùng đường chạy như trong trận, nhưng không cần mạng). Hạt được mô phỏng bằng
    /// ParticleSystem.Simulate vì Edit mode không tự chạy hạt.
    /// </summary>
    public static class VehShotRunner
    {
        private const int Width = 1600;
        private const int Height = 900;
        private const float Dt = 1f / 60f;

        private sealed class Ctx
        {
            public string Dir;
            public StringBuilder Log;
            public RoomMapLoader Loader;
            public Camera Cam;
            public LoadedMap Map;
            public VehicleMap VMap;
            public VehicleWorld World;
            public AirWorld Air;
            public IslandState State;
            public double Now = 100.0;
            public RenderTexture Rt;
            public Texture2D Readback;
            public string MapId;
        }

        /// <summary>Chụp toàn bộ.</summary>
        public static void Run() => Execute(true, true, true, true);

        public static void RunDamage() => Execute(true, false, false, false);
        public static void RunTracks() => Execute(false, true, false, false);
        public static void RunDust() => Execute(false, false, true, false);

        private static void Execute(bool damage, bool tracks, bool dust, bool _)
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/VehShots"));
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int code = 0;
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);

                if (damage)
                {
                    Ctx c = Setup("alamein", 1, dir, log);
                    try { DamageShots(c); }
                    finally { Teardown(c); }
                }
                if (tracks)
                {
                    Ctx c = Setup("alamein", 1, dir, log);
                    try { TrackShots(c); }
                    finally { Teardown(c); }
                }
                if (dust)
                {
                    Ctx a = Setup("alamein", 1, dir, log);
                    try { DustShot(a, "dust_alamein_jeep", "dust_alamein_tank"); }
                    finally { Teardown(a); }
                    Ctx n = Setup("normandy", 1, dir, log);
                    try { DustShot(n, "dust_normandy_jeep", "dust_normandy_tank"); }
                    finally { Teardown(n); }
                    Ctx f = Setup("frontier", 1, dir, log);
                    try { SplashShot(f); }
                    finally { Teardown(f); }
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            File.WriteAllText(Path.Combine(dir, "vehshots.txt"), log.ToString());
            Debug.Log("[VehShots]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        // ------------------------------------------------------------------ dựng cảnh

        private static Ctx Setup(string mapId, uint seed, string dir, StringBuilder log)
        {
            var c = new Ctx { Dir = dir, Log = log, MapId = mapId };
            c.Loader = Object.FindFirstObjectByType<RoomMapLoader>();
            c.World = Object.FindFirstObjectByType<VehicleWorld>();
            c.Air = Object.FindFirstObjectByType<AirWorld>();
            c.Cam = Camera.main;
            if (c.Loader == null || c.World == null || c.Cam == null) throw new InvalidOperationException("Cảnh thiếu RoomMapLoader/VehicleWorld/camera chính");
            foreach (Behaviour b in c.Cam.GetComponents<Behaviour>())
            {
                if (b != null && b.GetType().FullName != null && b.GetType().FullName.Contains("Cinemachine")) b.enabled = false;
            }

            var options = (MapVisualOptions)typeof(RoomMapLoader)
                .GetMethod("BuildVisualOptions", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(c.Loader, null);
            c.Map = MapLoader.Load(mapId, seed, options);
            typeof(RoomMapLoader).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(c.Loader, c.Map);
            foreach (TerrainTexturer t in Object.FindObjectsByType<TerrainTexturer>(FindObjectsSortMode.None)) t.Apply(c.Map);

            c.World.SetReferences(null, c.Loader);
            c.World.ClearAll();
            c.World.FxPool.Prewarm();
            if (c.Air != null) c.Air.SetReferences(null, c.Loader);
            c.VMap = VehicleUtils.BuildVehicleMap(c.Map);
            ResetState(c);

            c.Rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            c.Rt.Create();
            c.Readback = new Texture2D(Width, Height, TextureFormat.RGBA32, false, false);
            c.Cam.targetTexture = c.Rt;
            c.Cam.aspect = (float)Width / Height;
            c.Cam.fieldOfView = 50f;
            return c;
        }

        private static void ResetState(Ctx c)
        {
            c.State = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
        }

        private static void Teardown(Ctx c)
        {
            if (c == null) return;
            c.World?.ClearAll();
            if (c.Air != null) c.Air.ClearAll();
            if (c.Cam != null) c.Cam.targetTexture = null;
            if (c.Loader != null) typeof(RoomMapLoader).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(c.Loader, null);
            c.Map?.Dispose();
            if (c.Rt != null) { c.Rt.Release(); Object.DestroyImmediate(c.Rt); }
            if (c.Readback != null) Object.DestroyImmediate(c.Readback);
        }

        // ------------------------------------------------------------------ nội dung ảnh

        private static void DamageShots(Ctx c)
        {
            FindOpenSpot(c, 60.0, out double ox, out double oz);

            // Hàng xe tăng 100% / 50% / 15% HP, quay mặt về +z, đuôi (khoang máy) hướng camera.
            var tanks = new[] { 1000, 500, 150 };
            for (int i = 0; i < tanks.Length; i++)
            {
                AddVehicle(c, $"tank{i}", "tank", ox + (i - 1) * 9.0, oz, 0.0, tanks[i]);
            }
            Settle(c, 1.5f);
            RunFrames(c, 270, null);
            Look(c, UnityPos(c, ox, oz) + new Vector3(0f, 5.2f, -17f), UnityPos(c, ox, oz) + new Vector3(0f, 2.8f, 0f), 46f);
            Shot(c, "dmg_tank_tiers_100_50_15");
            Look(c, UnityPos(c, ox, oz) + new Vector3(-19f, 4.2f, -9f), UnityPos(c, ox, oz) + new Vector3(0f, 2.5f, 0f), 46f);
            Shot(c, "dmg_tank_tiers_side");
            c.World.ClearAll();
            ResetState(c);

            // Jeep ba mức.
            var jeeps = new[] { 420, 210, 60 };
            for (int i = 0; i < jeeps.Length; i++)
            {
                AddVehicle(c, $"jeep{i}", "jeep", ox + (i - 1) * 6.0, oz, 0.0, jeeps[i]);
            }
            Settle(c, 1.5f);
            RunFrames(c, 270, null);
            Look(c, UnityPos(c, ox, oz) + new Vector3(0f, 3.8f, -12f), UnityPos(c, ox, oz) + new Vector3(0f, 2.2f, 0f), 46f);
            Shot(c, "dmg_jeep_tiers_100_50_15");
            c.World.ClearAll();
            ResetState(c);

            // Trực thăng 100% / 30% / 10%: kéo khói trắng, rồi khói đen kèm lửa.
            if (c.Air != null)
            {
                var heli = new[] { 1000, 300, 100 };
                for (int i = 0; i < heli.Length; i++)
                {
                    double hy = FlatHeight(c, ox + (i - 1) * 14.0, oz) + 14.0;
                    c.State.vehicles[$"heli{i}"] = new VehicleState
                    {
                        kind = "heli", x = ox + (i - 1) * 14.0, y = hy, z = oz, rotY = 0.0, hp = (short)heli[i], team = "blue",
                        rockets = (byte)HeliSpec.Rockets, flares = (byte)HeliSpec.Flares,
                    };
                }
                c.Air.ReconcileState(c.State);
                for (int f = 0; f < 300; f++)
                {
                    c.Now += Dt;
                    c.Air.StepVisuals(c.State, Dt, c.Now);
                    SimulateParticles(c.Air.GetComponent<AirFxPool>());
                }
                Vector3 mid = UnityPos(c, ox, oz) + new Vector3(0f, 14.5f, 0f);
                Look(c, mid + new Vector3(0f, 2f, -34f), mid + new Vector3(0f, 2f, 0f), 46f);
                Shot(c, "dmg_heli_tiers_100_30_10");
                c.Air.ClearAll();
                ResetState(c);
            }
        }

        private static void TrackShots(Ctx c)
        {
            FindOpenSpot(c, 140.0, out double ox, out double oz);
            AddVehicle(c, "tank", "tank", ox, oz, 0.0, 1000);
            VehicleState st = c.State.vehicles["tank"];
            Settle(c, 1.0f);

            double rot = 0.0;
            double x = ox, z = oz;
            // 3 s quay phải tại chỗ (rotY giảm), rồi 4 s chạy thẳng 8 m/s, rồi cua trái nhẹ 2 s.
            for (int f = 0; f < 180; f++)
            {
                rot -= 0.9 * Dt;
                st.rotY = rot;
                Advance(c, 1, null);
            }
            for (int f = 0; f < 240; f++)
            {
                x += Math.Sin(rot) * 8.0 * Dt;
                z += Math.Cos(rot) * 8.0 * Dt;
                Place(c, st, x, z, rot);
                Advance(c, 1, null);
            }
            for (int f = 0; f < 120; f++)
            {
                rot += 0.35 * Dt;
                x += Math.Sin(rot) * 6.0 * Dt;
                z += Math.Cos(rot) * 6.0 * Dt;
                Place(c, st, x, z, rot);
                Advance(c, 1, null);
            }
            // Dừng hẳn để thân và xích đứng yên trước khi chụp.
            for (int f = 0; f < 90; f++) Advance(c, 1, null);

            Vector3 tankU = c.World.Entries["tank"].Visuals.Root.transform.position;
            Vector3 fwd = c.World.Entries["tank"].Visuals.Root.transform.forward;
            Vector3 right = c.World.Entries["tank"].Visuals.Root.transform.right;
            TrackMarkRenderer marks = c.World.FxPool.TrackMarks;
            c.Log.AppendLine($"[xích] số đoạn vết còn nhìn thấy: {marks.ActiveCount((float)c.Now)}/{TrackMarkLedger.MaxMarks}");

            Look(c, tankU - fwd * 15f + Vector3.up * 8f + right * 3f, tankU - fwd * 5f, 48f);
            Shot(c, "tracks_overview");
            // Nhìn thẳng xuống để thấy hình vết (quay tại chỗ cho vòng cung ở gốc).
            Vector3 spin = UnityPos(c, ox, oz);
            Look(c, spin + Vector3.up * 26f + Vector3.back * 1.5f, spin, 52f);
            Shot(c, "tracks_topdown_spin_origin");
            // Cận: sau xe, thấp.
            Look(c, tankU - fwd * 8.5f + right * 2.2f + Vector3.up * 1.7f, tankU - fwd * 1.8f + Vector3.up * 0.2f, 55f);
            Shot(c, "tracks_close_rear");
            // Xích cận từ bên hông: hai ảnh cách nhau một đoạn xe chạy để thấy họa tiết dịch.
            Transform root = c.World.Entries["tank"].Visuals.Root.transform;
            Look(c, tankU + right * 5.0f + Vector3.up * 1.0f, tankU + right * 1.3f + Vector3.up * 0.6f, 38f);
            Shot(c, "tread_close_a");
            for (int f = 0; f < 18; f++)
            {
                x += Math.Sin(rot) * 3.0 * Dt;
                z += Math.Cos(rot) * 3.0 * Dt;
                Place(c, st, x, z, rot);
                Advance(c, 1, null);
            }
            tankU = root.position;
            right = root.right;
            Look(c, tankU + right * 5.0f + Vector3.up * 1.0f, tankU + right * 1.3f + Vector3.up * 0.6f, 38f);
            Shot(c, "tread_close_b_after_0.3s");
        }

        private static void DustShot(Ctx c, string jeepName, string tankName)
        {
            FindOpenSpot(c, 200.0, out double ox, out double oz);
            AddVehicle(c, "jeep", "jeep", ox, oz, 0.0, 420);
            Settle(c, 1.0f);
            VehicleState st = c.State.vehicles["jeep"];
            double x = ox, z = oz;
            float speed = 0f;
            for (int f = 0; f < 240; f++)
            {
                speed = Mathf.Min(18f, speed + 7f * Dt);
                x += 0.0;
                z += speed * Dt;
                Place(c, st, x, z, 0.0);
                Advance(c, 1, null);
            }
            Transform root = c.World.Entries["jeep"].Visuals.Root.transform;
            c.Log.AppendLine($"[bụi] {c.MapId} jeep: bề mặt={c.World.Entries["jeep"].Rig.LastSurface} hạt bụi bánh={c.World.FxPool.WheelDustParticleSystem.particleCount}");
            Vector3 p = root.position;
            Look(c, p + new Vector3(-6.5f, 2.6f, -9.5f), p + new Vector3(0f, 0.9f, -1.5f), 48f);
            Shot(c, jeepName);
            c.World.ClearAll();
            ResetState(c);

            AddVehicle(c, "tank", "tank", ox + 12.0, oz, 0.0, 1000);
            Settle(c, 1.0f);
            st = c.State.vehicles["tank"];
            x = ox + 12.0;
            z = oz;
            speed = 0f;
            for (int f = 0; f < 240; f++)
            {
                speed = Mathf.Min(8f, speed + 2f * Dt);
                z += speed * Dt;
                Place(c, st, x, z, 0.0);
                Advance(c, 1, null);
            }
            root = c.World.Entries["tank"].Visuals.Root.transform;
            c.Log.AppendLine($"[bụi] {c.MapId} xe tăng: bề mặt={c.World.Entries["tank"].Rig.LastSurface} hạt bụi bánh={c.World.FxPool.WheelDustParticleSystem.particleCount}");
            p = root.position;
            Look(c, p + new Vector3(-8.5f, 2.8f, -11f), p + new Vector3(0f, 1.1f, -1.5f), 48f);
            Shot(c, tankName);
        }

        private static void SplashShot(Ctx c)
        {
            // Tìm chỗ nông qua sông (độ cao −0,7…−0,15 m) trên bản đồ Frontier để jeep lội qua.
            bool found = false;
            double fx = 0, fz = 0;
            for (double zz = 100; zz < 220 && !found; zz += 2)
            {
                for (double xx = -90; xx < 90 && !found; xx += 2)
                {
                    double h = VehicleFit.TankGround(c.VMap, xx, zz);
                    double ha = VehicleFit.TankGround(c.VMap, xx, zz - 12);
                    double hb = VehicleFit.TankGround(c.VMap, xx, zz + 12);
                    if (h < -0.15 && h > -0.7 && ha > 0.3 && hb < 0.0)
                    {
                        fx = xx;
                        fz = zz - 12;
                        found = true;
                    }
                }
            }
            if (!found)
            {
                c.Log.AppendLine("[nước] không tìm được chỗ lội nông trên frontier; bỏ qua ảnh bắn nước");
                return;
            }

            AddVehicle(c, "jeep", "jeep", fx, fz, 0.0, 420);
            Settle(c, 1.0f);
            VehicleState st = c.State.vehicles["jeep"];
            double z = fz;
            float speed = 0f;
            for (int f = 0; f < 150; f++)
            {
                speed = Mathf.Min(10f, speed + 7f * Dt);
                z += speed * Dt;
                Place(c, st, fx, z, 0.0);
                Advance(c, 1, null);
                if (VehicleFit.TankGround(c.VMap, fx, z) < -0.05 && f > 30) break;
            }
            // Thêm vài khung nữa trong nước để bọt và giọt dày lên.
            for (int f = 0; f < 18; f++)
            {
                z += speed * Dt;
                Place(c, st, fx, z, 0.0);
                Advance(c, 1, null);
            }
            Transform root = c.World.Entries["jeep"].Visuals.Root.transform;
            c.Log.AppendLine($"[nước] frontier jeep: độ cao đất={VehicleFit.TankGround(c.VMap, fx, z):F2} bề mặt={c.World.Entries["jeep"].Rig.LastSurface} hạt={c.World.FxPool.WheelDustParticleSystem.particleCount}");
            Vector3 p = root.position;
            Look(c, p + new Vector3(-5.5f, 1.6f, -8.0f), p + new Vector3(0f, 0.6f, -1.0f), 50f);
            Shot(c, "splash_river_jeep");
            Look(c, p + new Vector3(-3.2f, 0.9f, -4.5f), p + new Vector3(0f, 0.3f, -0.5f), 50f);
            Shot(c, "splash_river_jeep_close");
        }

        // ------------------------------------------------------------------ tiện ích

        private static void AddVehicle(Ctx c, string id, string kind, double x, double z, double rotY, int hp)
        {
            double y = VehicleFit.TankGround(c.VMap, x, z);
            c.State.vehicles[id] = new VehicleState { kind = kind, x = x, y = y, z = z, rotY = rotY, hp = (short)hp, team = id.EndsWith("1") ? "red" : "blue" };
            c.World.ReconcileState(c.State);
            c.World.PushNetSample(c.State, c.Now);
        }

        private static void Place(Ctx c, VehicleState st, double x, double z, double rotY)
        {
            st.x = x;
            st.z = z;
            st.y = VehicleFit.TankGround(c.VMap, x, z);
            st.rotY = rotY;
        }

        /// <summary>Chạy n khung StepVisuals (kèm mô phỏng hạt); mỗi khung đẩy một mẫu mạng để xe nội suy mượt.</summary>
        private static void Advance(Ctx c, int n, Action perFrame)
        {
            for (int i = 0; i < n; i++)
            {
                c.Now += Dt;
                c.World.PushNetSample(c.State, c.Now);
                c.World.StepVisuals(c.State, Dt, c.Now);
                SimulateParticles(c.World.FxPool);
                perFrame?.Invoke();
            }
        }

        private static void RunFrames(Ctx c, int frames, Action perFrame) => Advance(c, frames, perFrame);

        private static void Settle(Ctx c, float seconds) => Advance(c, Mathf.RoundToInt(seconds / Dt), null);

        private static void SimulateParticles(Component pool)
        {
            if (pool == null) return;
            foreach (ParticleSystem ps in pool.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.Simulate(Dt, false, false, true);
            }
        }

        private static Vector3 UnityPos(Ctx c, double webX, double webZ)
        {
            return new Vector3((float)-webX, (float)VehicleFit.TankGround(c.VMap, webX, webZ), (float)webZ);
        }

        private static double FlatHeight(Ctx c, double x, double z) => VehicleFit.TankGround(c.VMap, x, z);

        /// <summary>Tìm chỗ thoáng gần tâm bản đồ cách tâm tối thiểu minDist: đất khô, phẳng, xe tăng đứng và chạy thẳng +z được.</summary>
        private static void FindOpenSpot(Ctx c, double minDist, out double bx, out double bz)
        {
            bx = 0;
            bz = 0;
            double best = double.MaxValue;
            double half = c.VMap.Half - 40;
            for (double x = -half; x <= half; x += 10)
            {
                for (double z = -half; z <= half; z += 10)
                {
                    double d = Math.Sqrt(x * x + z * z);
                    if (d < minDist * 0.0) continue;
                    double h0 = VehicleFit.TankGround(c.VMap, x, z);
                    if (h0 < 1.0) continue;
                    bool ok = true;
                    for (double dz = -6; dz <= 60 && ok; dz += 6)
                    {
                        for (double dx = -14; dx <= 14 && ok; dx += 7)
                        {
                            double h = VehicleFit.TankGround(c.VMap, x + dx, z + dz);
                            if (Math.Abs(h - h0) > 0.6 || !VehicleFit.TankFits(c.VMap, x + dx, z + dz, 0.0)) ok = false;
                        }
                    }
                    if (!ok) continue;
                    double score = Math.Abs(d - minDist);
                    if (score < best)
                    {
                        best = score;
                        bx = x;
                        bz = z;
                    }
                }
            }
            c.Log.AppendLine($"[chỗ thoáng] {c.MapId}: web x={bx:F0} z={bz:F0}");
        }

        private static void Look(Ctx c, Vector3 pos, Vector3 target, float fov)
        {
            c.Cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos, Vector3.up));
            c.Cam.fieldOfView = fov;
        }

        private static void Shot(Ctx c, string name)
        {
            for (int i = 0; i < 3; i++) c.Cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = c.Rt;
            c.Readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            c.Readback.Apply(false);
            RenderTexture.active = prev;
            string path = Path.Combine(c.Dir, name + ".png");
            File.WriteAllBytes(path, c.Readback.EncodeToPNG());
            c.Log.AppendLine($"{c.MapId}/{name} → {path}");
        }
    }
}

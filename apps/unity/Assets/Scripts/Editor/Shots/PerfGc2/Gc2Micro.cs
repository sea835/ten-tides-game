using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TenTides.AirView;
using TenTides.Character;
using TenTides.Core.Character;
using TenTides.Core.Vehicles;
using TenTides.Net;
using TenTides.EditorTools.Shots.PerfGfx;
using TenTides.Net.Schema;
using TenTides.VehiclesView;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots.PerfGc2
{
    /// <summary>
    /// Đo cấp phát GC từng mảnh nhỏ (wave M perf-gc2), Edit mode, không vào Play: mỗi hàm trả số LẦN cấp phát trung bình mỗi lần gọi
    /// (Recorder "GC.Alloc" của luồng chính, cùng cách Is.Not.AllocatingGCMemory). Chạy:
    /// <c>PERFGFX_DIR=&lt;thư mục&gt; PERFGFX_TAG=before unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.PerfGc2.Gc2Micro.Vehicles</c>.
    /// </summary>
    public static class Gc2Micro
    {
        private const int Warm = 20;
        private const int Calls = 60;

        /// <summary>Số lần cấp phát trung bình mỗi lần gọi <paramref name="a"/> (sau khi làm nóng).</summary>
        public static double PerCall(Action a, int calls = Calls)
        {
            for (int i = 0; i < Warm; i++) a();
            long total = 0;
            for (int i = 0; i < calls; i++)
            {
                GcSweep.Begin();
                a();
                total += GcSweep.End(out _);
            }
            return total / (double)calls;
        }

        private static string OutPath(string name)
        {
            string dir = Environment.GetEnvironmentVariable("PERFGFX_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/PerfGfxShots"));
            Directory.CreateDirectory(dir);
            string tag = Environment.GetEnvironmentVariable("PERFGFX_TAG");
            if (string.IsNullOrEmpty(tag)) tag = "gc2";
            return Path.Combine(dir, tag + "_" + name + ".txt");
        }

        private static void Finish(string name, StringBuilder log, int code)
        {
            File.WriteAllText(OutPath(name), log.ToString());
            Debug.Log("[Gc2Micro " + name + "]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private delegate void FrameDt(in VehicleRigFrame f, float dt);
        private delegate void FrameHullDt(in VehicleRigFrame f, Transform hull, float dt);

        /// <summary>Chia nhỏ VehicleRig.Step (hàm private gọi qua delegate, không cấp phát thêm do reflection).</summary>
        private static void RigParts(StringBuilder log, string tag, VehicleRig rig, VehicleRigFrame frame)
        {
            Type t = typeof(VehicleRig);
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var wheels = (FrameHullDt)Delegate.CreateDelegate(typeof(FrameHullDt), rig, t.GetMethod("StepWheels", flags));
            var tracks = (FrameDt)Delegate.CreateDelegate(typeof(FrameDt), rig, t.GetMethod("StepTracks", flags));
            var dust = (FrameDt)Delegate.CreateDelegate(typeof(FrameDt), rig, t.GetMethod("StepDust", flags));
            var damage = (FrameDt)Delegate.CreateDelegate(typeof(FrameDt), rig, t.GetMethod("StepDamage", flags));
            var marks = (Action<VehicleRigFrame>)null;
            Transform hull = rig.Visuals.HullRoot;
            log.AppendLine("  " + tag + " StepWheels: " + PerCall(() => wheels(in frame, hull, 0.016f)).ToString("F1"));
            if (rig.Kind == "tank") log.AppendLine("  " + tag + " StepTracks: " + PerCall(() => tracks(in frame, 0.016f)).ToString("F1"));
            log.AppendLine("  " + tag + " StepDust: " + PerCall(() => dust(in frame, 0.016f)).ToString("F1"));
            log.AppendLine("  " + tag + " StepDamage: " + PerCall(() => damage(in frame, 0.016f)).ToString("F1"));
            log.AppendLine("  " + tag + " Body.Step: " + PerCall(() => rig.Body.Step(0.1f, 0.1f, 0f, rig.Tuning, 0.016f)).ToString("F1"));
            _ = marks;
        }

        /// <summary>SoldierAnimator.Step theo kịch bản (đứng, đi, chạy, ngắm).</summary>
        public static void Soldier()
        {
            var log = new StringBuilder();
            int code = 0;
            var created = new List<GameObject>();
            try
            {
                GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                created.Add(ground);
                ground.transform.position = new Vector3(0f, -0.5f, 0f);
                ground.transform.localScale = new Vector3(400f, 1f, 400f);
                Physics.SyncTransforms();
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab");
                GameObject go = (GameObject)Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
                created.Add(go);
                var a = go.GetComponent<SoldierAnimator>();
                a.EnsureInitialized();
                a.SetGroundProbeSettings(Physics.DefaultRaycastLayers, true);
                double now = 1.0;
                const float dt = 1f / 60f;
                var scenarios = new (string name, RemoteSoldierMotion m)[]
                {
                    ("đứng yên m416", new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Team = "blue", Reload = -1f }),
                    ("đi bộ m416", new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Team = "blue", Moving = true, Speed = 2f, Reload = -1f }),
                    ("chạy m416", new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Team = "red", Moving = true, Running = true, Speed = 6f, Reload = -1f }),
                    ("ngắm ngồi", new RemoteSoldierMotion { Hp = 100f, Weapon = "awm", Team = "blue", Aiming = true, Crouching = true, Reload = -1f }),
                };
                foreach (var sc in scenarios)
                {
                    RemoteSoldierMotion m = sc.m;
                    a.ApplyMotion(in m);
                    for (int f = 0; f < 60; f++) { if (m.Moving) a.transform.position += a.transform.forward * (m.Speed * dt); now += dt; a.Step(dt, now); }
                    log.AppendLine("Soldier.Step [" + sc.name + "]: " + PerCall(() => { if (m.Moving) a.transform.position += a.transform.forward * (m.Speed * dt); now += dt; a.Step(dt, now); }).ToString("F2") + " lần/khung");
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI " + e);
                code = 1;
            }
            finally
            {
                for (int i = created.Count - 1; i >= 0; i--)
                {
                    if (created[i] == null) continue;
                    var anim = created[i].GetComponent<SoldierAnimator>();
                    if (anim != null) anim.ResetAnimatorState();
                    Object.DestroyImmediate(created[i]);
                }
            }
            Finish("soldier", log, code);
        }

        /// <summary>Các mảnh của đường bước chân (EmitFootFx): IsMapBox, Classify, Emit.</summary>
        public static void Foot()
        {
            var log = new StringBuilder();
            var created = new List<GameObject>();
            try
            {
                GameObject camGo = new GameObject("GcCam") { tag = "MainCamera" };
                camGo.AddComponent<Camera>();
                created.Add(camGo);
                GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                created.Add(ground);
                ground.transform.localScale = new Vector3(400f, 1f, 400f);
                Collider col = ground.GetComponent<Collider>();
                FootFxWorld.Set("desert", -1000f);
                bool b = false;
                log.AppendLine("IsMapBox: " + PerCall(() => b = FootFxWorld.IsMapBox(col)).ToString("F2") + " (" + b + ")");
                FootFxKind k = FootFxKind.None;
                log.AppendLine("Classify: " + PerCall(() => k = FootSurface.Classify(FootFxWorld.Biome, 0.5f, FootFxWorld.SeaLevel, false, FootFxWorld.SnowCover)).ToString("F2") + " (" + k + ")");
                SoldierFootFx.MaxDistance = float.MaxValue;
                int n = 0;
                double t = 1.0;
                log.AppendLine("Emit(dust): " + PerCall(() => { t += 0.3; n += SoldierFootFx.Emit(FootFxKind.Dust, Vector3.zero, Vector3.up, Vector3.forward, 6f, t); }).ToString("F2") + " (phát " + n + ")");
                log.AppendLine("Refresh: " + PerCall(() => FootFxWorld.Refresh(1.0)).ToString("F2"));
            }
            catch (Exception e) { Debug.LogException(e); log.AppendLine("LỖI " + e); }
            finally
            {
                SoldierFootFx.Dispose();
                SoldierFootFx.MaxDistance = 45f;
                FootFxWorld.Reset();
                foreach (GameObject g in created) if (g != null) Object.DestroyImmediate(g);
            }
            Finish("foot", log, 0);
        }

        private static T Priv<T>(object o, string name) where T : class
        {
            return (T)(object)Delegate.CreateDelegate(typeof(T), o, o.GetType().GetMethod(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public));
        }

        /// <summary>AirWorld.StepVisuals (không có trực thăng, rồi có 1 trực thăng) và các mảnh private.</summary>
        public static void Air()
        {
            var log = new StringBuilder();
            int code = 0;
            var go = new GameObject("Gc2AirWorld");
            try
            {
                var aw = go.AddComponent<AirWorld>();
                var state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
                state.vehicles["v0"] = new VehicleState { kind = "tank", x = 1, y = 1, z = 1, hp = 400, team = "blue" };
                aw.ReconcileState(state);
                log.AppendLine("AirWorld.StepVisuals (không trực thăng): " + PerCall(() => aw.StepVisuals(state, 0.016f, Time.realtimeSinceStartupAsDouble)).ToString("F2"));
                var ens = Priv<Action>(aw, "EnsureBuilderAndFx");
                var rec = Priv<Action<IslandState>>(aw, "ReconcileVehicles");
                var map = Priv<Func<TenTides.Core.Vehicles.VehicleMap>>(aw, "EnsureVehicleMap");
                log.AppendLine("  EnsureBuilderAndFx: " + PerCall(ens).ToString("F2"));
                log.AppendLine("  ReconcileVehicles: " + PerCall(() => rec(state)).ToString("F2"));
                log.AppendLine("  EnsureVehicleMap: " + PerCall(() => map()).ToString("F2"));
                state.vehicles["h0"] = new VehicleState { kind = "heli", x = 5, y = 20, z = 5, hp = 400, team = "blue", driver = "p1" };
                aw.ReconcileState(state);
                aw.PushNetSample(state, Time.realtimeSinceStartupAsDouble);
                log.AppendLine("AirWorld.StepVisuals (1 trực thăng): " + PerCall(() => aw.StepVisuals(state, 0.016f, Time.realtimeSinceStartupAsDouble)).ToString("F2"));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI " + e);
                code = 1;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            Finish("air", log, code);
        }

        /// <summary>VehicleWorld.StepVisuals với 7 xe (đủ loại) và từng mảnh của nó.</summary>
        public static void Vehicles()
        {
            var log = new StringBuilder();
            int code = 0;
            var go = new GameObject("Gc2VehicleWorld");
            try
            {
                var vw = go.AddComponent<VehicleWorld>();
                var state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
                string[] kinds = { "tank", "tank", "jeep", "rhib", "boat", "mortar", "hmg_nest" };
                for (int i = 0; i < kinds.Length; i++)
                {
                    var v = new VehicleState { kind = kinds[i], x = i * 12.0, y = 1.0, z = 5.0, rotY = i * 0.6, turret = i * 0.3, hp = 400, team = i % 2 == 0 ? "blue" : "red", moving = true, driver = "p" + i };
                    v.seats.Add("1", "g" + i);
                    state.vehicles["v" + i] = v;
                }
                vw.ReconcileState(state);
                vw.PushNetSample(state, Time.realtimeSinceStartupAsDouble);
                log.AppendLine("StepVisuals toàn bộ (" + kinds.Length + " xe): " + PerCall(() => vw.StepVisuals(state, 0.016f, Time.realtimeSinceStartupAsDouble)).ToString("F1") + " lần/khung");
                VehicleMap map = vw.CurrentVehicleMap;
                foreach (KeyValuePair<string, VehicleWorld.VehicleEntry> kv in vw.Entries)
                {
                    VehicleWorld.VehicleEntry e = kv.Value;
                    VehicleState v = e.State;
                    VehicleVisualRefs vis = e.Visuals;
                    string tag = kv.Key + ":" + e.Kind;
                    log.AppendLine(tag + " UpdateRiders: " + PerCall(() => VehicleModelBuilder.UpdateRiders(vis, v, false, false, 0)).ToString("F1"));
                    log.AppendLine(tag + " AnimateWreckFire(sống): " + PerCall(() => VehicleModelBuilder.AnimateWreckFire(vis, false, 1f, 2f, Time.realtimeSinceStartupAsDouble)).ToString("F1"));
                    if (e.Rig != null)
                    {
                        VehicleRig rig = e.Rig;
                        VehicleSurfaceMap surf = VehicleSurfaceMap.Uniform(VehicleSurface.Dirt);
                        var frame0 = new VehicleRigFrame { Dt = 0.016f, NowSec = (float)Time.realtimeSinceStartupAsDouble, Speed = 3f, RotY = e.AnimRotY, State = v, Map = map, Surfaces = surf, Fx = vw.FxPool };
                        log.AppendLine(tag + " Rig.Step: " + PerCall(() =>
                        {
                            var frame = frame0;
                            rig.Step(in frame);
                        }).ToString("F1"));
                        if (rig.Tuning != null) RigParts(log, tag, rig, frame0);
                    }
                }
                log.AppendLine("fxPool.Step: " + PerCall(() => vw.FxPool.Step((float)Time.realtimeSinceStartupAsDouble, map.World)).ToString("F1"));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI " + e);
                code = 1;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            Finish("vehicles", log, code);
        }
    }
}

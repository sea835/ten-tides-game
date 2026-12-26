using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using TenTides.AtmosphereView;
using TenTides.Character;
using TenTides.Core.Combat;
using TenTides.Net;
using TenTides.Settings;
using TenTides.UI;
using TenTides.Weapons;
using TenTides.Weapons.Impacts;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh kiểm máu me W24, chạy Edit mode trên cảnh trận thật (không lưu):
    /// <c>TT_SHOTS_DIR=&lt;thư mục&gt; unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.GoreShots.Run</c>.
    /// Máu đi đúng đường của trận (ImpactPlayer → WeaponFxPool + GoreDirector); Edit mode không chạy Awake/Update nên công cụ tự đặt
    /// <c>GoreDirector.Instance</c> và tua tuổi bằng <see cref="GoreDirector.Step"/>.
    /// </summary>
    public static class GoreShots
    {
        private const string Runner = "TenTides.AtmosphereView.Editor.EnvShotRunner, TenTides.AtmosphereView.Editor";
        private const double Day = 0.3;
        private const double Night = 0.95;

        private static object _rig;
        private static Type _runner;
        private static string _dir;
        private static readonly StringBuilder Log = new StringBuilder();
        private static GoreDirector _gore;
        private static WeaponFxPool _fx;
        private static ImpactPlayer _player;

        public static void Run()
        {
            _dir = Environment.GetEnvironmentVariable("TT_SHOTS_DIR");
            if (string.IsNullOrEmpty(_dir)) _dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/GoreShots"));
            Directory.CreateDirectory(_dir);
            int code = 0;
            _runner = Type.GetType(Runner);
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                _rig = Call("Setup", "frontier", 1u);
                Physics.SyncTransforms();
                // Trong trận RenderSetup đặt thư viện decal lúc Awake; Edit mode thì đặt tay.
                DecalLibrary.Active = AssetDatabase.LoadAssetAtPath<DecalLibrary>("Assets/Settings/DecalLibrary.asset");
                Shoot();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Log.AppendLine("LỖI: " + e);
                code = 1;
            }
            finally
            {
                GoreBus.Reduced = false;
                try { if (_rig != null) Call("Teardown", _rig); }
                catch (Exception e) { Debug.LogException(e); }
            }
            File.WriteAllText(Path.Combine(_dir, "goreshots.txt"), Log.ToString());
            Debug.Log("[GoreShots]\n" + Log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static void Shoot()
        {
            Atmo(Day);
            Vector3 f = Flat(RenderSettings.sun != null ? RenderSettings.sun.transform.forward : Vector3.forward);
            Vector3 r = Vector3.Cross(Vector3.up, f);
            Vector3 s = FindSpot(0f, 3f, false);
            Log.AppendLine($"sân chụp {s}");

            _fx = Object.FindFirstObjectByType<WeaponFxPool>(); // pool của cảnh: đúng vật liệu hạt máu của trận
            Log.AppendLine("fx pool: " + (_fx != null ? "của cảnh " + _fx.name : "tạo mới"));
            if (_fx == null) _fx = new GameObject("GoreShotFx").AddComponent<WeaponFxPool>();
            _fx.Initialize(AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset"));
            _player = new ImpactPlayer(_fx, null);
            _gore = new GameObject("GoreShotDirector").AddComponent<GoreDirector>();
            typeof(GoreDirector).GetProperty("Instance").GetSetMethod(true).Invoke(null, new object[] { _gore });
            GoreDirector.WorldMask = LayerMask.GetMask("Default", "World");

            // Số đo cho phần "chuẩn bị lúc nạp trận".
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 8; i++) GoreAssets.Get((GoreShape)(i / 2), (i & 1) == 1);
            double atlas = sw.Elapsed.TotalMilliseconds;
            _gore.Splatter(s + Vector3.up * 50f, Vector3.up, false, 30); // chỉ để Build() pool, không trúng gì
            double build = sw.Elapsed.TotalMilliseconds - atlas;
            Log.AppendLine($"[đo] atlas 8 tấm {atlas:F1} ms; pool {GoreMath.MaxDecals} projector {build:F1} ms (Editor batch)");

            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "PlasterWall";
            const float thick = 0.25f;
            wall.transform.SetPositionAndRotation(s + f * (1.15f + thick * 0.5f) + Vector3.up * 1.3f, Quaternion.LookRotation(f));
            wall.transform.localScale = new Vector3(4.5f, 2.8f, thick);
            wall.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Surfaces/plaster.mat");
            SoldierAnimator man = Spawn("red", s, Quaternion.LookRotation(-f), false);
            Physics.SyncTransforms();
            sw.Restart();
            GoreDirector.TagReceivers();
            Log.AppendLine($"[đo] gắn lớp nhận decal {sw.Elapsed.TotalMilliseconds:F1} ms");

            Vector3 aim = (f + r * 0.3f + Vector3.down * 0.04f).normalized;
            Vector3 wallLook = s + f * 1.15f + r * 0.35f + Vector3.up * 1.25f;
            Vector3 wallCam = wallLook - f * 2.3f + r * 1.5f + Vector3.up * 0.3f;

            // a, b: vệt trên tường
            foreach ((string name, bool head) in new[] { ("a_wall_body", false), ("b_wall_head", true) })
            {
                Reset(7);
                Hit(s + Vector3.up * (head ? 1.66f : 1.3f) - f * 0.15f, aim, head);
                ClearParticles();
                _gore.Step(Time.time + 4f); // vệt chảy đã dừng
                Shot(name + "_day", Day, wallCam, wallLook);
                if (head) Shot(name + "_night", Night, wallCam, wallLook);
            }

            // nhiều phát: xem có lộ hình lặp / khung vuông không
            Reset(11);
            for (int i = 0; i < 6; i++)
                Hit(s + r * (-0.9f + 0.36f * i) + Vector3.up * (1.0f + 0.13f * i) - f * 0.15f, (f + r * (0.12f * i - 0.3f)).normalized, i % 3 == 2);
            ClearParticles();
            man.gameObject.SetActive(false);
            _gore.Step(Time.time + 4f);
            Shot("a_wall_multi_day", Day, s + f * 1.15f - f * 2.2f + Vector3.up * 1.5f, s + f * 1.15f + Vector3.up * 1.3f);
            Shot("a_wall_multi_close", Day, s + f * 0.05f + Vector3.up * 1.45f, s + f * 1.15f + Vector3.up * 1.35f);
            // mép tường: vệt không được treo ra ngoài khoảng không
            Reset(13);
            Vector3 edge = s + f * 1.15f + r * 2.2f + Vector3.up * 1.4f;
            Hit(edge - f * 1.1f - r * 0.05f, f, true);
            ClearParticles();
            Shot("a_wall_edge_day", Day, edge - f * 1.8f + r * 0.9f, edge);
            man.gameObject.SetActive(true);

            // d: hạt ngay lúc trúng, nhìn ngang 4 m
            Reset(3);
            Vector3 chest = s + Vector3.up * 1.3f - f * 0.15f;
            Vector3 sideCam = s + r * 4f + Vector3.up * 1.45f;
            foreach (double clock in new[] { Day, Night })
            {
                Reset(3);
                Random.InitState(3);
                ClearParticles();
                // màu hạt lấy theo ambient lúc phát: phải đặt giờ trước khi bắn (chụp nháp rồi xoá)
                Shot("_warm", clock, sideCam, s + Vector3.up * 1.25f);
                File.Delete(Path.Combine(_dir, "_warm.png"));
                Hit(chest, aim, false);
                Simulate(0.06f);
                foreach (ParticleSystem ps in _fx.GetComponentsInChildren<ParticleSystem>(true))
                    if (ps.name.StartsWith("Pool_Blood", StringComparison.Ordinal))
                        Log.AppendLine($"{ps.name}: {ps.particleCount} hạt sau 60 ms, mat {ps.GetComponent<ParticleSystemRenderer>().sharedMaterial}");
                Shot($"d_mist_60ms_{Tag(clock)}", clock, sideCam, s + Vector3.up * 1.25f);
                Simulate(0.19f);
                Shot($"d_mist_250ms_{Tag(clock)}", clock, sideCam, s + Vector3.up * 1.25f);
            }
            ClearParticles();
            Reset(3);
            Shot("_warm", Day, sideCam, s + Vector3.up * 1.4f);
            File.Delete(Path.Combine(_dir, "_warm.png"));
            Hit(s + Vector3.up * 1.66f - f * 0.15f, aim, true);
            Simulate(0.06f);
            foreach (ParticleSystem ps in _fx.GetComponentsInChildren<ParticleSystem>(true))
                if (ps.name.StartsWith("Pool_Blood", StringComparison.Ordinal)) Log.AppendLine($"đầu {ps.name}: {ps.particleCount} hạt, bounds {ps.GetComponent<ParticleSystemRenderer>().bounds}");
            Shot("d_mist_head_60ms_day", Day, sideCam, s + Vector3.up * 1.4f);
            ClearParticles();

            // c: vũng dưới xác
            wall.SetActive(false);
            Object.DestroyImmediate(man.gameObject);
            SoldierAnimator body = Spawn("red", s, Quaternion.LookRotation(-f), true);
            Vector3 torso = BodyCentre(body);
            Vector3 eye = new Vector3(torso.x, s.y + 1.65f, torso.z) - r * 3f;
            Puddles(s, torso, eye);

            // g: bản giảm máu
            GoreBus.Reduced = true;
            Reset(7);
            Shot("g_reduced_puddle_day", Day, eye, torso);
            _gore.Puddle(torso);
            _gore.Step(Time.time + 5f);
            Shot("g_reduced_puddle_day", Day, eye, torso);
            Object.DestroyImmediate(body.gameObject);
            wall.SetActive(true);
            man = Spawn("red", s, Quaternion.LookRotation(-f), false);
            Hit(s + Vector3.up * 1.3f - f * 0.15f, aim, false);
            ClearParticles();
            Shot("g_reduced_wall_body_day", Day, wallCam, wallLook);
            GoreBus.Reduced = false;
            Object.DestroyImmediate(man.gameObject);
            Object.DestroyImmediate(wall);

            // e: dốc và cỏ
            foreach ((string name, Vector3 p) in new[] { ("e_ground_slope", FindSpot(12f, 25f, false)), ("e_ground_grass", FindSpot(0f, 8f, true)) })
            {
                Reset(5);
                for (int i = 0; i < 3; i++)
                {
                    Vector3 from = p + r * (0.7f * i - 0.7f) + Vector3.up * 1.1f;
                    _gore.Splatter(from, (f + Vector3.down * 1.1f).normalized, i == 1, 60);
                }
                _gore.Puddle(p + f * 1.8f);
                _gore.Step(Time.time + 5f);
                Vector3 look = At(p + f * 1f, 0.1f);
                Vector3 cam = At(p - f * 1.6f, 2.3f);
                cam.y = Mathf.Max(cam.y, look.y + 2.2f);
                Shot(name + "_day", Day, cam, look);
                Log.AppendLine($"{name}: {p}, decal {_gore.ActiveCount}");
            }

            Hud(Path.Combine(_dir, "g_reduced_wall_body_day.png")); // nền sạch, không có máu trên tường
        }

        private static void Puddles(Vector3 s, Vector3 torso, Vector3 eye)
        {
            Reset(21);
            _gore.Puddle(torso);
            float born = Time.time;
            _gore.Step(born + 1f);
            Shot("c_puddle_1s_day", Day, eye, torso);
            _gore.Step(born + 5f);
            Shot("c_puddle_5s_day", Day, eye, torso);
            Shot("c_puddle_5s_night", Night, eye, torso);
            Shot("c_puddle_5s_top", Day, torso + Vector3.up * 2.4f - Flat(torso - eye) * 0.6f, torso);
            _gore.Step(born + 9.5f);
            Shot("c_puddle_dry_day", Day, eye, torso);
            Shot("c_puddle_dry_night", Night, eye, torso);
        }

        // ------------------------------------------------------------------ HUD

        private static void Hud(string backgroundPng)
        {
            const int w = 1600, h = 900;
            var bg = new Texture2D(2, 2);
            bg.LoadImage(File.ReadAllBytes(backgroundPng));
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Hud/BattleHud.uxml");
            foreach ((string name, float hp, float amount, float[] rots) in new[]
                     { ("f_screen_edge_light", 80f, 18f, new[] { -90f }), ("f_screen_edge_heavy", 14f, 45f, new[] { -90f, 0f, 120f }) })
            {
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                rt.Create();
                var ps = ScriptableObject.CreateInstance<PanelSettings>();
                ps.scaleMode = PanelScaleMode.ConstantPixelSize;
                ps.targetTexture = rt;
                ps.clearColor = true;
                var go = new GameObject("GoreShotHud");
                var doc = go.AddComponent<UIDocument>();
                doc.panelSettings = ps;
                doc.visualTreeAsset = uxml;
                var view = go.AddComponent<HudView>();
                var so = new SerializedObject(view);
                so.FindProperty("uiDocument").objectReferenceValue = doc;
                so.FindProperty("hudLayout").objectReferenceValue = uxml;
                so.FindProperty("panelSettings").objectReferenceValue = ps;
                so.FindProperty("tickModelTimers").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                var back = new VisualElement();
                back.style.position = Position.Absolute;
                back.style.left = back.style.right = back.style.top = back.style.bottom = 0f;
                back.style.backgroundImage = new StyleBackground(Background.FromTexture2D(bg));
                doc.rootVisualElement.Insert(0, back);

                double now = 10;
                view.KillFeelClock = () => now;
                var m = new HudModel { IsAlive = true, Hp = hp, MaxHp = 100f, CompassYawRad = 0f };
                view.Bind(m);
                Random.InitState(4);
                view.Refresh();
                foreach (float rot in rots)
                {
                    now += 0.1;
                    m.Hurts.Tick(0.1f);
                    m.Hurts.Add(-rot * Mathf.Deg2Rad, amount);
                    view.Refresh();
                }
                for (int i = 0; i < 8; i++) { now += 0.1; m.Hurts.Tick(0.1f); view.Refresh(); }
                Log.AppendLine($"{name}: {view.GoreSmearCount} vệt");

                Type util = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
                const BindingFlags any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                MethodInfo update = util.GetMethod("UpdatePanels", any, null, Type.EmptyTypes, null);
                MethodInfo offscreen = util.GetMethod("RenderOffscreenPanels", any, null, Type.EmptyTypes, null);
                MethodInfo repaint = util.GetMethod("RepaintPanel", any);
                for (int i = 0; i < 5; i++)
                {
                    update.Invoke(null, null);
                    offscreen.Invoke(null, null);
                    RenderTexture.active = rt;
                    repaint.Invoke(null, new object[] { doc.rootVisualElement.panel });
                }
                Save(rt, name);
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(ps);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        // ------------------------------------------------------------------ tiện ích

        private static void Save(RenderTexture rt, string name)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(_dir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static object Call(string method, params object[] args) =>
            _runner.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Invoke(null, args);

        private static string Tag(double clock) => clock == Night ? "night" : "day";

        private static void Atmo(double clock)
        {
            string biome = (string)_rig.GetType().GetField("Biome").GetValue(_rig);
            Object.FindFirstObjectByType<AtmosphereController>().Snap(clock, "sunny", biome);
        }

        private static void Shot(string name, double clock, Vector3 pos, Vector3 look)
        {
            Call("Pose", _rig, pos, look);
            Call("Shot", _rig, _dir, name, clock, "sunny", Log, -1f);
        }

        private static void Reset(int seed)
        {
            _gore.ClearAll();
            Random.InitState(seed);
        }

        private static void Hit(Vector3 point, Vector3 dir, bool head)
        {
            var e = new ImpactEvent { Kind = ImpactKind.Blood, Point = point, Dir = dir, Head = head };
            _player.Play(in e);
        }

        private static void Simulate(float sec)
        {
            foreach (ParticleSystem ps in _fx.GetComponentsInChildren<ParticleSystem>(true))
                if (ps.name.StartsWith("Pool_Blood", StringComparison.Ordinal)) ps.Simulate(sec, false, false, false);
        }

        private static void ClearParticles()
        {
            foreach (ParticleSystem ps in _fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.Simulate(0f, false, true, false); // đặt lại đồng hồ: hệ đã chạy hết duration thì Emit không ra hạt trong edit mode
                ps.Clear();
            }
        }

        private static SoldierAnimator Spawn(string team, Vector3 pos, Quaternion rot, bool dead)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab");
            var go = (GameObject)Object.Instantiate(prefab, pos, rot);
            var a = go.GetComponent<SoldierAnimator>();
            a.EnsureInitialized();
            a.SetGroundProbeSettings(Physics.DefaultRaycastLayers, true);
            var suit = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Soldier/Soldier_Suit_" + (team == "red" ? "Red" : "Blue") + ".mat");
            SkinnedMeshRenderer smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
            if (suit != null && smr != null && smr.sharedMaterials.Length > 4)
            {
                Material[] mats = smr.sharedMaterials;
                mats[4] = suit;
                smr.sharedMaterials = mats;
            }
            var m = new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Team = team, Reload = -1f };
            double now = 1.0;
            for (int i = 0; i < 240; i++)
            {
                if (dead && i == 30) { m.Dead = true; m.Hp = 0f; }
                a.ApplyMotion(m);
                now += 1.0 / 60.0;
                Physics.SyncTransforms();
                a.Step(1f / 60f, now);
            }
            return a;
        }

        private static Vector3 BodyCentre(SoldierAnimator a)
        {
            SkinnedMeshRenderer smr = a.GetComponentInChildren<SkinnedMeshRenderer>();
            var mesh = new Mesh();
            smr.BakeMesh(mesh, true);
            Vector3 sum = Vector3.zero;
            Vector3[] v = mesh.vertices;
            for (int i = 0; i < v.Length; i++) sum += smr.transform.TransformPoint(v[i]);
            Object.DestroyImmediate(mesh);
            Vector3 c = v.Length > 0 ? sum / v.Length : a.transform.position;
            Log.AppendLine($"xác: tâm lưới {c}, gốc {a.transform.position}");
            return new Vector3(c.x, a.transform.position.y + 0.1f, c.z);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 1e-4f ? Vector3.forward : v.normalized;
        }

        private static Vector3 At(Vector3 p, float h)
        {
            Terrain t = Terrain.activeTerrain;
            return new Vector3(p.x, t.SampleHeight(p) + t.transform.position.y + h, p.z);
        }

        /// <summary>Điểm terrain thoáng (không vướng công trình / cây trong 3,5 m) có độ dốc trong khoảng; gần gốc toạ độ nhất.</summary>
        private static Vector3 FindSpot(float minSlope, float maxSlope, bool grass)
        {
            Terrain t = Terrain.activeTerrain;
            TerrainData td = t.terrainData;
            int res = td.alphamapResolution;
            float[,,] maps = grass ? td.GetAlphamaps(0, 0, res, res) : null;
            for (int ring = 2; ring < 60; ring++)
            {
                for (int k = 0; k < 24; k++)
                {
                    float a = k * Mathf.PI / 12f;
                    Vector3 p = At(new Vector3(Mathf.Cos(a) * ring * 5f, 0f, Mathf.Sin(a) * ring * 5f), 0f);
                    Vector3 n = (p - t.transform.position);
                    float nx = n.x / td.size.x, nz = n.z / td.size.z;
                    if (nx <= 0f || nx >= 1f || nz <= 0f || nz >= 1f || p.y < 0.5f) continue;
                    float slope = td.GetSteepness(nx, nz);
                    if (slope < minSlope || slope > maxSlope) continue;
                    if (grass)
                    {
                        float g = 0f;
                        for (int i = 0; i < td.terrainLayers.Length; i++)
                        {
                            string name = td.terrainLayers[i].name.ToLowerInvariant();
                            if (name.Contains("grass") || name.Contains("meadow")) g += maps[(int)(nz * (res - 1)), (int)(nx * (res - 1)), i];
                        }
                        if (g < 0.7f) continue;
                    }
                    bool blocked = false;
                    foreach (Collider c in Physics.OverlapBox(p + Vector3.up * 2.5f, new Vector3(3.5f, 1.4f, 3.5f)))
                        if (!(c is TerrainCollider)) { blocked = true; break; }
                    if (!blocked) return p;
                }
            }
            throw new InvalidOperationException($"Không có chỗ trống dốc {minSlope}-{maxSlope}");
        }
    }
}

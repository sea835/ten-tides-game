using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TenTides.Account.Meta;
using TenTides.Account.Meta.Gunsmith;
using TenTides.Character;
using TenTides.Core.Fire;
using TenTides.Core.Meta;
using TenTides.Core.Protocol;
using TenTides.Core.Weapons;
using TenTides.Net;
using TenTides.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Ảnh kiểm SKINS-INGAME (Edit mode, camera tạm, không vào Play mode):
    ///  - Inspect: vật liệu và UV của từng mô hình súng GLB (ghi skins_inspect.txt);
    ///  - ViewModel: súng trước mặt (WeaponViewModel) với nhiều skin, bảng ô nhỏ + ảnh lớn skin neon;
    ///  - Soldiers: súng trên lính khác (SoldierGunSkin) với nhiều skin;
    ///  - Preview: Gunsmith xem trước 3D (GunPreview3D) dùng chung vật liệu;
    ///  - Summary: bảng điểm cuối trận + băng rôn "Bạn bị hạ bởi" (MatchSummaryView, KillerCardView) trên BattleHud.uxml.
    /// Chạy: TT_SHOT_DIR=&lt;thư mục ảnh&gt; unity_exec.sh $PWD TenTides.EditorTools.Shots.SkinsShots.&lt;Hàm&gt;
    /// </summary>
    public static class SkinsShots
    {
        private const string WeaponDbPath = "Assets/Prefabs/Weapons/WeaponDatabase.asset";
        private const string SoldierPrefabPath = "Assets/Prefabs/Soldier.prefab";
        private const string HudUxml = "Assets/UI/Hud/BattleHud.uxml";
        private const float Dt = 1f / 60f;

        private static readonly StringBuilder Log = new StringBuilder();

        public static string ShotDir()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/SkinsShots"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void All()
        {
            Run(Inspect);
            Run(ViewModel);
            Run(Soldiers);
            Run(Preview);
            Run(Summary);
        }

        private static void Run(Action a)
        {
            try
            {
                a();
            }
            catch (Exception e)
            {
                Note("LỖI " + a.Method.Name + ": " + e);
            }

            Flush();
        }

        private static void Note(string line)
        {
            Log.AppendLine(line);
            Debug.Log("[SkinsShots] " + line);
        }

        private static void Flush()
        {
            File.AppendAllText(Path.Combine(ShotDir(), "skins_shots.log"), Log.ToString());
            Log.Clear();
        }

        // ---------------------------------------------------------------- cảnh và ảnh

        private static void NewScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.45f, 0.5f);
            RenderSettings.fog = false;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.5f;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
        }

        private static Camera MakeCamera(Vector3 pos, Vector3 lookAt, float fov, Color bg)
        {
            var go = new GameObject("SkinsShotCam");
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = bg;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 200f;
            cam.transform.position = pos;
            cam.transform.LookAt(lookAt);
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            return cam;
        }

        private static Texture2D Render(Camera cam, int w, int h, int renders = 2)
        {
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            for (int i = 0; i < renders; i++) cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            return tex;
        }

        private static void Save(Texture2D tex, string name)
        {
            File.WriteAllBytes(Path.Combine(ShotDir(), name), tex.EncodeToPNG());
            Note("ảnh " + name + " " + tex.width + "×" + tex.height);
        }

        private static Texture2D Grid(List<Texture2D> tiles, int cols)
        {
            int w = tiles[0].width, h = tiles[0].height;
            int rows = (tiles.Count + cols - 1) / cols;
            var g = new Texture2D(w * cols, h * rows, TextureFormat.RGB24, false);
            for (int i = 0; i < tiles.Count; i++)
            {
                int cx = i % cols, cy = rows - 1 - i / cols;
                g.SetPixels(cx * w, cy * h, w, h, tiles[i].GetPixels());
            }

            g.Apply();
            return g;
        }

        private static WeaponDatabase Db() => AssetDatabase.LoadAssetAtPath<WeaponDatabase>(WeaponDbPath);

        // ---------------------------------------------------------------- Inspect

        public static void Inspect()
        {
            WeaponDatabase db = Db();
            var sb = new StringBuilder();
            sb.AppendLine("db=" + (db != null) + " template skin shader=" + (SkinMaterialSet.SurfaceShader != null ? SkinMaterialSet.SurfaceShader.name : "THIẾU"));
            foreach (PrefabAssetEntry e in db.gunPrefabs)
            {
                if (e.prefab == null) continue;
                sb.AppendLine("== " + e.id);
                foreach (Renderer r in e.prefab.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh mesh = r is MeshRenderer ? r.GetComponent<MeshFilter>()?.sharedMesh : (r as SkinnedMeshRenderer)?.sharedMesh;
                    var mats = new List<string>();
                    foreach (Material m in r.sharedMaterials)
                        mats.Add(m == null ? "null" : m.name + "[" + (m.shader != null ? m.shader.name : "?") + (SkinMaterialSet.IsSkinnable(m) ? "" : " · GIỮ NGUYÊN") + "]");
                    sb.AppendLine("  " + r.name + " uv=" + (mesh != null ? mesh.uv.Length + "/" + mesh.vertexCount : "?") + " scale=" + r.transform.lossyScale.ToString("F2") + " mats=" + string.Join(", ", mats));
                }
            }

            File.WriteAllText(Path.Combine(ShotDir(), "skins_inspect.txt"), sb.ToString());
            Note("inspect xong: " + db.gunPrefabs.Count + " súng");
        }

        // ---------------------------------------------------------------- súng trước mặt

        private sealed class GunRig
        {
            public WeaponViewModel Vm;
            public WeaponDef Def;
            public FireState Fs = new FireState();
            public FireStance Stance = new FireStance { FirstPerson = true };
            public double NowMs = 5000.0;
        }

        private static GunRig BuildGun(Camera cam, string weaponId)
        {
            WeaponDatabase db = Db();
            var vmGo = new GameObject("SkinsShot_VM");
            var rig = new GunRig { Vm = vmGo.AddComponent<WeaponViewModel>() };
            rig.Vm.Initialize(db, db.Tables, cam);
            rig.Def = db.Tables.Catalog.Weapons[weaponId];
            rig.Stance.Zoom = 1.0;
            rig.Fs.Gun.Weapon = weaponId;
            return rig;
        }

        private static void Tick(GunRig g, string sight, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                g.NowMs += Dt * 1000.0;
                g.Vm.UpdateViewModel(g.NowMs, Dt, true, true, g.Def, sight, "", 30, g.Fs, g.Stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);
            }
        }

        private static readonly string[] SheetSkins =
        {
            "", "gunmetal", "woodland-camo", "tiger-stripe", "hex-teal", "sunset-fade",
            "damascus", "carbon-fiber", "chrome", "gold", "neon-tsunami", "neon-cyberpunk",
        };

        /// <summary>Chỉ các skin neon, ba khẩu, FOV rộng để thấy cả khẩu (chỉnh nhanh vật liệu neon).</summary>
        public static void Neon()
        {
            NewScene();
            Camera cam = MakeCamera(new Vector3(0f, 1.6f, 0f), new Vector3(0f, 1.6f, 5f), 70f, new Color(0.12f, 0.13f, 0.16f));
            var tiles = new List<Texture2D>();
            foreach ((string weapon, string skin) in new[] { ("m416", "neon-tsunami"), ("m416", "neon-cyberpunk"), ("akm", "akm-inferno"), ("m416", "m416-glacier") })
            {
                GunRig g = BuildGun(cam, weapon);
                g.Vm.SkinOverride = skin;
                Tick(g, "reddot", 40);
                Texture2D t = Render(cam, 960, 540);
                // Cắt vùng có súng (góc dưới phải) để thấy rõ hơn.
                var crop = new Texture2D(640, 400, TextureFormat.RGB24, false);
                crop.SetPixels(t.GetPixels(320, 0, 640, 400));
                crop.Apply();
                tiles.Add(crop);
                Object.DestroyImmediate(t);
                Object.DestroyImmediate(g.Vm.gameObject);
            }

            Texture2D sheet = Grid(tiles, 2);
            Save(sheet, "neon_sheet.png");
            Object.DestroyImmediate(sheet);
            foreach (Texture2D t in tiles) Object.DestroyImmediate(t);
            Object.DestroyImmediate(cam.gameObject);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        public static void ViewModel()
        {
            NewScene();
            Camera cam = MakeCamera(new Vector3(0f, 1.6f, 0f), new Vector3(0f, 1.6f, 5f), 70f, new Color(0.2f, 0.23f, 0.28f));
            string[] guns = { "m416", "akm", "awm" };
            foreach (string weapon in guns)
            {
                GunRig g = BuildGun(cam, weapon);
                var tiles = new List<Texture2D>();
                foreach (string skin in SheetSkins)
                {
                    g.Vm.SkinOverride = skin;
                    Tick(g, weapon == "awm" ? "scope8" : "reddot", 40);
                    Note($"{weapon} skin='{skin}' áp={g.Vm.AppliedSkin} renderer={g.Vm.SkinnedRenderers}");
                    tiles.Add(Render(cam, 640, 360));
                }

                Texture2D sheet = Grid(tiles, 3);
                Save(sheet, "vm_sheet_" + weapon + ".png");
                Object.DestroyImmediate(sheet);
                foreach (Texture2D t in tiles) Object.DestroyImmediate(t);
                Object.DestroyImmediate(g.Vm.gameObject);
            }

            // Ảnh lớn: neon (có khối: viền sáng, mạch điện) so với phẳng.
            {
                GunRig g = BuildGun(cam, "m416");
                foreach (string skin in new[] { "neon-tsunami", "neon-cyberpunk", "tiger-stripe" })
                {
                    g.Vm.SkinOverride = skin;
                    Tick(g, "reddot", 40);
                    Texture2D big = Render(cam, 1280, 720);
                    Save(big, "vm_big_" + skin + ".png");
                    Object.DestroyImmediate(big);
                }

                Object.DestroyImmediate(g.Vm.gameObject);
            }

            Object.DestroyImmediate(cam.gameObject);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        // ---------------------------------------------------------------- súng trên lính

        public static void Soldiers()
        {
            NewScene();
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(3f, 1f, 3f);
            var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.32f, 0.34f, 0.3f) };
            ground.GetComponent<Renderer>().sharedMaterial = gm;

            string[] skins = { "", "gold", "neon-tsunami", "neon-cyberpunk", "tiger-stripe" };
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            var soldiers = new List<SoldierAnimator>();
            // Tên lính "Player_p{i}_Test{i}": chữ số ở vị trí 8 là chỉ số skin.
            SoldierGunSkin.SkinSource = (go, weapon) => skins[Mathf.Clamp(go.name[8] - '0', 0, skins.Length - 1)];
            for (int i = 0; i < skins.Length; i++)
            {
                // Camera ở +z nhìn về -z nên trục x của ảnh đảo: i tăng thì sang phải trong ảnh khi x giảm.
                var go = (GameObject)Object.Instantiate(prefab, new Vector3((2 - i) * 1.2f, 0f, 0f), Quaternion.Euler(0f, 20f, 0f));
                go.name = "Player_p" + i + "_Test" + i;
                SoldierAnimator a = go.GetComponent<SoldierAnimator>();
                a.EnsureInitialized();
                soldiers.Add(a);
            }

            double now = 1.0;
            Physics.SyncTransforms();
            for (int f = 0; f < 30; f++)
            {
                now += Dt;
                foreach (SoldierAnimator a in soldiers)
                {
                    a.ApplyMotion(new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" });
                    a.Step(Dt, now);
                }
            }

            foreach (SoldierAnimator a in soldiers)
            {
                SoldierGunSkin s = a.GetComponent<SoldierGunSkin>();
                Note($"{a.name}: skin={(s != null ? s.AppliedSkin("m416") : "(không có)")} renderer={(s != null ? s.SkinnedRenderers("m416") : 0)}");
            }

            Camera cam = MakeCamera(new Vector3(0f, 1.5f, 5.2f), new Vector3(0f, 1.1f, 0f), 34f, new Color(0.46f, 0.55f, 0.66f));
            Texture2D img = Render(cam, 1600, 560);
            Save(img, "soldiers_skins.png");
            Object.DestroyImmediate(img);

            // Cận cảnh hai súng neon.
            cam.fieldOfView = 16f;
            cam.transform.position = new Vector3(-0.6f, 1.4f, 4.4f);
            cam.transform.LookAt(new Vector3(-1.2f, 1.15f, 0f));
            img = Render(cam, 1280, 720);
            Save(img, "soldiers_neon_close.png");
            Object.DestroyImmediate(img);

            SoldierGunSkin.SkinSource = null;
            foreach (SoldierAnimator a in soldiers)
            {
                a.ResetAnimatorState();
                Object.DestroyImmediate(a.gameObject);
            }

            Object.DestroyImmediate(cam.gameObject);
            Object.DestroyImmediate(ground);
            Object.DestroyImmediate(gm);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        // ---------------------------------------------------------------- Gunsmith xem trước

        public static void Preview()
        {
            GunsmithBootstrap.Register();
            GunPreview3D.AllowProceduralInEditMode = true;
            GunsmithBootstrap.DatabaseOverride = Db();
            WeaponDatabase db = Db();
            var tiles = new List<Texture2D>();
            using (var p = new GunPreview3D(db, db.Tables))
            {
                foreach (string skin in new[] { "", "gold", "tiger-stripe", "sunset-fade", "neon-tsunami", "neon-cyberpunk" })
                {
                    p.Show("m416", "reddot", "", skin);
                    p.Tick(0.016f, false);
                    p.Tick(0.016f, false);
                    Note($"preview skin='{skin}' renderer={p.SkinnedRenderers}");
                    RenderTexture prev = RenderTexture.active;
                    RenderTexture.active = p.Texture;
                    var t = new Texture2D(p.Texture.width, p.Texture.height, TextureFormat.RGB24, false);
                    t.ReadPixels(new Rect(0, 0, p.Texture.width, p.Texture.height), 0, 0);
                    t.Apply();
                    RenderTexture.active = prev;
                    tiles.Add(t);
                }
            }

            Texture2D sheet = Grid(tiles, 3);
            Save(sheet, "preview_sheet.png");
            Object.DestroyImmediate(sheet);
            foreach (Texture2D t in tiles) Object.DestroyImmediate(t);
            GunsmithBootstrap.Unregister();
            GunPreview3D.AllowProceduralInEditMode = false;
        }

        // ---------------------------------------------------------------- bảng điểm cuối trận, băng rôn kẻ hạ

        private static MatchSummaryMessage.MatchSummaryRow Row(string id, string name, string team, bool bot, int rank, string card, string emblem, int k, int d, int a, int c, int s, int score)
        {
            return new MatchSummaryMessage.MatchSummaryRow { id = id, name = name, team = team, bot = bot, rank = rank, card = card, emblem = emblem, kills = k, deaths = d, assists = a, captures = c, support = s, score = score };
        }

        public static MatchSummaryMessage SampleSummary(bool war, int extra)
        {
            var rows = new List<MatchSummaryMessage.MatchSummaryRow>
            {
                Row("u1", "Hải Đăng", war ? "blue" : "", false, 22, "steel-rain", "wings", 18, 3, 5, war ? 4 : 0, 2, 2480),
                Row("u2", "Minh Anh", war ? "red" : "", false, 9, "neon-city", "dragon", 14, 5, 2, war ? 7 : 0, 6, 2210),
                Row("ai3", "🤖 Bot Alpha", war ? "blue" : "", true, 0, "", "", 11, 6, 1, war ? 1 : 0, 0, 1530),
                Row("u4", "Khách 4821", war ? "red" : "", false, 0, "", "", 9, 8, 3, 0, 1, 1180),
                Row("u5", "Thu Hà", war ? "blue" : "", false, 30, "", "", 7, 4, 6, war ? 2 : 0, 9, 1100),
            };
            for (int i = 0; i < extra; i++) rows.Add(Row("ai" + (10 + i), "🤖 Bot " + (10 + i), war ? (i % 2 == 0 ? "blue" : "red") : "", true, 0, "", "", i % 6, i % 5, i % 3, 0, 0, 900 - i * 7));
            return new MatchSummaryMessage
            {
                mode = war ? "war" : "solo",
                winner = war ? "blue" : "u1",
                rows = rows.ToArray(),
                mvp = new[]
                {
                    new MatchSummaryMessage.MvpEntry { kind = "kills", id = "u1", value = 18 },
                    new MatchSummaryMessage.MvpEntry { kind = "captures", id = "u2", value = 7 },
                    new MatchSummaryMessage.MvpEntry { kind = "support", id = "u5", value = 9 },
                },
            };
        }

        public static void Summary()
        {
            using (var rig = new MetaShotRig())
            {
                VisualElement root = rig.Load(HudUxml);
                VisualElement match = root.Q<VisualElement>("match-root");
                VisualElement hud = root.Q<VisualElement>("hud-root");
                match.style.unityFontDefinition = hud.style.unityFontDefinition;
                MetaUi.ApplyStyle(root);
                foreach (string n in new[] { "match-score", "deploy-panel", "dead-panel", "lobby-panel", "pause-panel", "status-panel" })
                    match.Q<VisualElement>(n).style.display = DisplayStyle.None;
                hud.style.display = DisplayStyle.None;
                VisualElement panel = match.Q<VisualElement>("summary-panel");
                panel.style.display = DisplayStyle.Flex;
                match.Q<Label>("summary-mvp").style.display = DisplayStyle.None;
                var view = new MatchSummaryView(match.Q<VisualElement>("summary-body"));

                match.Q<Label>("summary-winner").text = "Phe Xanh thắng";
                view.Set(SampleSummary(true, 4), "u2");
                rig.Snap(Path.Combine(ShotDir(), "summary_war.png"), new List<string>());
                Note($"summary war: rows={view.RowCount} badges={view.BadgeCount} thẻ mvp={view.MvpCards.Count}");

                match.Q<Label>("summary-winner").text = "Hải Đăng thắng";
                view.Set(SampleSummary(false, 0), "u4");
                rig.Snap(Path.Combine(ShotDir(), "summary_solo.png"), new List<string>());
                Note($"summary solo: rows={view.RowCount} badges={view.BadgeCount} thẻ mvp={view.MvpCards.Count}");

                view.Set(SampleSummary(true, 40), "ai40");
                rig.Snap(Path.Combine(ShotDir(), "summary_war_many_collapsed.png"), new List<string>());
                Note($"summary 45 người thu gọn: rows={view.RowCount}");
            }

            using (var rig = new MetaShotRig())
            {
                VisualElement root = rig.Load(HudUxml);
                VisualElement hud = root.Q<VisualElement>("hud-root");
                MetaUi.ApplyStyle(hud);
                foreach (VisualElement e in hud.Children()) e.style.display = DisplayStyle.None;
                VisualElement banner = hud.Q<VisualElement>("killer-banner");
                banner.parent.style.display = DisplayStyle.Flex;
                for (VisualElement p = banner.parent; p != null && p != root; p = p.parent) p.style.display = DisplayStyle.Flex;
                banner.style.display = DisplayStyle.Flex;
                hud.Q<Label>("killer-name").text = "Hải Đăng";
                hud.Q<Label>("killer-sub").text = "M416 · phát vào đầu";
                var kicker = banner.Q<Label>(className: "b-killer-kicker");
                rig.Snap(Path.Combine(ShotDir(), "killer_plain.png"), new List<string>());

                var card = new KillerCardView(banner, kicker, hud.Q<Label>("killer-name"), hud.Q<Label>("killer-sub"));
                card.Show(kicker.text, "Hải Đăng", 22, "steel-rain", "wings", KillerCardView.SubLine("M416 · phát vào đầu", 22));
                rig.Snap(Path.Combine(ShotDir(), "killer_card.png"), new List<string>());
                Note("killer card showing=" + card.Showing + " rank=" + card.Card.Rank);
                card.Show(kicker.text, "Khách 4821", 0, "", "", "AKM");
                rig.Snap(Path.Combine(ShotDir(), "killer_card_guest.png"), new List<string>());
            }
        }
    }
}

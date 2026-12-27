using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Net;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>
    /// VIS-SOLDIER: trang bị chiến thuật gắn đúng xương và đủ món, theo phe/vai trò, ngân sách draw/tam giác,
    /// không LOD/không cắt hoạt ảnh, tỷ lệ cơ thể, vật liệu PBR, phe khác màu rõ (ΔE ≥ 30). Không có TS tương ứng.
    /// </summary>
    public class SoldierGearTests
    {
        private const string SoldierPrefabPath = "Assets/Prefabs/Soldier.prefab";
        private const string TexDir = "Assets/Textures/Soldier/";
        private readonly List<GameObject> _created = new List<GameObject>();
        private double _now = 1.0;

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created)
            {
                if (go == null) continue;
                go.GetComponent<SoldierAnimator>()?.ResetAnimatorState();
                Object.DestroyImmediate(go);
            }
            _created.Clear();
            SoldierFootFx.Dispose();
        }

        private SoldierAnimator Spawn(string team = "blue", string weapon = "m416")
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            var go = (GameObject)Object.Instantiate(prefab);
            _created.Add(go);
            var a = go.GetComponent<SoldierAnimator>();
            a.EnsureInitialized();
            a.SetGroundProbeSettings(0, false);
            a.ApplyMotion(new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = weapon, Team = team, Reload = -1f });
            Step(a, 2);
            return a;
        }

        private void Step(SoldierAnimator a, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                _now += 1.0 / 60.0;
                a.Step(1f / 60f, _now);
            }
        }

        private static SoldierGear Gear(SoldierAnimator a) => a.GetComponent<SoldierGear>();

        // ------------------------------------------------------------------ gắn xương, đủ món

        [Test]
        public void Gear_AttachedOnInit_SharesRigBones()
        {
            SoldierAnimator a = Spawn();
            SoldierGear g = Gear(a);
            Assert.IsNotNull(g, "SoldierAnimator.EnsureInitialized phải gắn SoldierGear");
            SkinnedMeshRenderer smr = g.Renderer;
            Assert.IsNotNull(smr);
            Assert.AreEqual(SoldierGear.RendererName, smr.name);
            Assert.IsTrue(smr.enabled, "thiếu vật liệu (SoldierGearLibrary) thì renderer tắt");
            Assert.AreEqual(SoldierRig.BoneCount, smr.bones.Length);
            for (int i = 0; i < SoldierRig.BoneCount; i++)
                Assert.AreSame(a.Rig.GetBone(i), smr.bones[i], SoldierRig.BoneNames[i]);
            Assert.AreEqual(1, a.GetComponentsInChildren<SoldierGear>(true).Length);
        }

        [Test]
        public void Gear_RigidWeights_OnExpectedBones()
        {
            SoldierAnimator a = Spawn();
            Mesh m = Gear(a).Renderer.sharedMesh;
            BoneWeight[] bw = m.boneWeights;
            Vector3[] v = m.vertices;
            var used = new HashSet<int>();
            for (int i = 0; i < bw.Length; i++)
            {
                Assert.AreEqual(1f, bw[i].weight0, 1e-6f);
                used.Add(bw[i].boneIndex0);
                // Mọi đỉnh trên y 1,58 (mũ, kính, chụp tai) thuộc đầu, trừ ăng-ten bộ đàm (sau lưng, z < -0,2).
                if (v[i].y > 1.58f && v[i].z > -0.2f) Assert.AreEqual(SoldierGearLayout.Head, bw[i].boneIndex0, $"đỉnh {i} {v[i]}");
            }
            int[] expected = { SoldierGearLayout.Head, SoldierGearLayout.Torso, SoldierGearLayout.Hips, SoldierGearLayout.UpperL, SoldierGearLayout.UpperR,
                SoldierGearLayout.ShinL, SoldierGearLayout.ShinR }; // đế giày tô thẳng lên lưới giày, không còn đồ mang ở bàn chân
            foreach (int b in expected) Assert.IsTrue(used.Contains(b), "không có món trên " + SoldierRig.BoneNames[b]);
        }

        [Test]
        public void Gear_HasEveryItem_PerRole()
        {
            SoldierAnimator a = Spawn("blue", "m416");
            SoldierGear g = Gear(a);
            Assert.AreEqual(SoldierRole.Assault, g.Role);
            var items = new HashSet<string>(g.Items);
            foreach (string s in SoldierGearLayout.CommonItems) Assert.IsTrue(items.Contains(s), s);
            foreach (string s in SoldierGearLayout.BlueItems) Assert.IsTrue(items.Contains(s), s);
            Assert.IsTrue(items.Contains("rifle_mags_3"), "Đột kích có 3 túi băng đạn");
        }

        [Test]
        public void Gear_RoleFollowsWeapon_AndMeshShared()
        {
            SoldierAnimator a = Spawn("blue", "m249");
            SoldierAnimator b = Spawn("red", "m249");
            Assert.AreEqual(SoldierRole.Support, Gear(a).Role);
            CollectionAssert.Contains(new List<string>(Gear(a).Items), "ammo_box_pouches");
            // W28: lưới theo (vai trò, phe, biến thể); cùng khoá thì cùng một lưới, khác phe thì khác dáng.
            SoldierAnimator c = Spawn("blue", "m249");
            Assert.AreEqual(Gear(a).Variant, Gear(c).Variant);
            Assert.AreSame(Gear(a).Renderer.sharedMesh, Gear(c).Renderer.sharedMesh, "lưới dùng chung giữa các lính cùng vai trò, phe, biến thể");
            Assert.AreNotSame(Gear(a).Renderer.sharedMesh, Gear(b).Renderer.sharedMesh, "hai phe khác dáng");
            a.ApplyMotion(new RemoteSoldierMotion { Hp = 100f, Weapon = "kar98k", Team = "blue", Reload = -1f });
            Step(a, 1);
            Assert.AreEqual(SoldierRole.Recon, Gear(a).Role);
            a.ApplyMotion(new RemoteSoldierMotion { Hp = 100f, Weapon = "p92", Team = "blue", Reload = -1f });
            Step(a, 1);
            Assert.AreEqual(SoldierRole.Recon, Gear(a).Role, "súng lục giữ vai trò cũ");
        }

        // ------------------------------------------------------------------ phe, vật liệu

        [Test]
        public void Gear_TeamMaterial_FollowsMotionTeam()
        {
            SoldierGearLibrary lib = SoldierGearLibrary.Current;
            Assert.IsNotNull(lib, "thiếu Resources/SoldierGearLibrary");
            SoldierAnimator a = Spawn("blue");
            Assert.AreSame(lib.GearFor(false), Gear(a).Renderer.sharedMaterial);
            a.ApplyMotion(new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Team = "red", Reload = -1f });
            Step(a, 1);
            Assert.IsTrue(Gear(a).IsRed);
            Assert.AreSame(lib.GearFor(true), Gear(a).Renderer.sharedMaterial);
            Assert.AreNotSame(lib.GearFor(true), lib.GearFor(false));
        }

        [Test]
        public void SuitColors_TeamsDifferBy_DeltaE30()
        {
            Color blue = MeanColor(TexDir + "suit_blue_albedo.png");
            Color red = MeanColor(TexDir + "suit_red_albedo.png");
            float de = (Lab(blue) - Lab(red)).magnitude;
            Assert.GreaterOrEqual(de, 30f, $"áo Xanh {blue} vs Đỏ {red}");
            // Băng phe trên atlas: ô Team (ô 5) khác nhau rất xa.
            Color tb = TileMean(TexDir + "gear_blue_albedo.png", GearTile.Team), tr = TileMean(TexDir + "gear_red_albedo.png", GearTile.Team);
            Assert.GreaterOrEqual((Lab(tb) - Lab(tr)).magnitude, 80f, $"băng phe {tb} vs {tr}");
            Assert.Greater(tb.b, tb.r * 3f, "băng Xanh là xanh dương");
            Assert.Greater(tr.r, tr.b * 3f, "băng Đỏ là đỏ");
        }

        [Test]
        public void Materials_ArePbr_WithNormalAndRoughness()
        {
            SoldierGearLibrary lib = SoldierGearLibrary.Current;
            foreach (Material m in new[] { lib.SuitFor(false), lib.SuitFor(true), lib.Gloves })
            {
                Assert.IsNotNull(m.GetTexture("_BaseMap"), m.name);
                Assert.IsNotNull(m.GetTexture("_BumpMap"), m.name + " thiếu normal");
                Assert.IsTrue(m.IsKeywordEnabled("_NORMALMAP"), m.name);
                Assert.LessOrEqual(m.GetFloat("_Smoothness"), 0.3f, m.name + ": vải/da găng phải nhám");
            }
            foreach (Material m in new[] { lib.GearFor(false), lib.GearFor(true) })
            {
                Assert.IsNotNull(m.GetTexture("_BumpMap"), m.name);
                Assert.IsNotNull(m.GetTexture("_MetallicGlossMap"), m.name + " thiếu mặt nạ metallic/smoothness");
                Assert.IsTrue(m.IsKeywordEnabled("_METALLICSPECGLOSSMAP"), m.name);
                Assert.IsTrue(m.enableInstancing, m.name);
            }
            // Mặt nạ: kim loại (ô Metal) có metallic cao, vải (ô Camo) nhám.
            var mask = LoadPng(TexDir + "gear_mask.png");
            Color metal = TilePixel(mask, GearTile.Metal), camo = TilePixel(mask, GearTile.Camo);
            Object.DestroyImmediate(mask);
            Assert.Greater(metal.r, 0.7f);
            Assert.Less(camo.a, 0.2f);
            var skin = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Soldier/Human_body.mat");
            Assert.GreaterOrEqual(skin.GetFloat("roughnessFactor"), 0.6f, "da người không bóng sáp");
            // Áo trên prefab và áo Xanh/Đỏ của RemotePlayers là cùng asset với thư viện.
            Assert.AreSame(lib.SuitFor(false), AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Soldier/Soldier_Suit_Blue.mat"));
            Assert.AreSame(lib.SuitFor(true), AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Soldier/Soldier_Suit_Red.mat"));
        }

        // ------------------------------------------------------------------ W28: quân phục theo phe, biến thể

        [Test]
        public void EveryVariant_HasTeamShape_Bones_Budget()
        {
            SoldierAnimator a = Spawn();
            foreach (SoldierRole role in System.Enum.GetValues(typeof(SoldierRole)))
                foreach (bool red in new[] { false, true })
                    for (int v = 0; v < SoldierGearLayout.Variants; v++)
                    {
                        string id = $"{role} red={red} v={v}";
                        Mesh m = SoldierGear.MeshFor(role, a.Rig, red, v);
                        Assert.AreEqual(1, m.subMeshCount, id);
                        Assert.AreEqual(SoldierRig.BoneCount, m.bindposes.Length, id);
                        Assert.That((int)m.GetIndexCount(0) / 3, Is.InRange(1500, 6000), id);
                        var bones = new HashSet<int>();
                        foreach (BoneWeight w in m.boneWeights) bones.Add(w.boneIndex0);
                        Assert.IsTrue(bones.Contains(SoldierGearLayout.Head) && bones.Contains(SoldierGearLayout.Torso), id);
                        Assert.AreEqual(v == 0, bones.Contains(SoldierGearLayout.ForeL) && bones.Contains(SoldierGearLayout.ForeR), id);
                        var items = new List<string>();
                        SoldierGearLayout.Build(new GearMeshBuilder(), role, items, red, v);
                        CollectionAssert.IsSubsetOf(red ? SoldierGearLayout.RedItems : SoldierGearLayout.BlueItems, items, id);
                        CollectionAssert.Contains(items, SoldierGearLayout.VariantItems[v], id);
                    }
        }

        [Test]
        public void Variant_FollowsSoldierName_AllThreeUsed()
        {
            var seen = new HashSet<int>();
            for (int i = 0; i < 30; i++) seen.Add(SoldierGear.VariantFor($"Bot_{i}_x"));
            Assert.AreEqual(SoldierGearLayout.Variants, seen.Count);

            SoldierAnimator a = Spawn("blue");
            a.name = "Player_abc_x";
            a.ApplyMotion(new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Team = "red", Reload = -1f });
            Step(a, 1);
            SoldierGear g = Gear(a);
            Assert.AreEqual(SoldierGear.VariantFor("Player_abc_x"), g.Variant);
            Assert.AreSame(SoldierGear.MeshFor(g.Role, a.Rig, true, g.Variant), g.Renderer.sharedMesh);
        }

        /// <summary>
        /// Độ sáng tuyến tính trung bình theo diện tích (bộ đồ + trang bị) của hai phe. "Ướt" là xấp xỉ: tối 32 % rồi cộng
        /// 0,02 phản chiếu trời (nâng phe tối lên, bất lợi cho tương phản).
        /// </summary>
        [Test]
        public void Uniforms_TeamsDifferInBrightness_DryAndWet()
        {
            SoldierAnimator a = Spawn();
            float Luminance(bool red, int variant)
            {
                string team = red ? "red" : "blue";
                Texture2D suit = LoadPng(TexDir + "suit_" + team + "_albedo.png"), gear = LoadPng(TexDir + "gear_" + team + "_albedo.png");
                float sum = 0f, area = 0f;
                void Add(Mesh mesh, int sub, Texture2D t)
                {
                    Vector3[] p = mesh.vertices;
                    Vector2[] uv = mesh.uv;
                    int[] tris = mesh.GetTriangles(sub);
                    for (int i = 0; i < tris.Length; i += 3)
                    {
                        int i0 = tris[i], i1 = tris[i + 1], i2 = tris[i + 2];
                        float s = Vector3.Cross(p[i1] - p[i0], p[i2] - p[i0]).magnitude;
                        Vector2 c = (uv[i0] + uv[i1] + uv[i2]) / 3f;
                        Color l = t.GetPixelBilinear(c.x, c.y).linear;
                        sum += s * (0.2126f * l.r + 0.7152f * l.g + 0.0722f * l.b);
                        area += s;
                    }
                }
                Add(a.Rig.BodyRenderer.sharedMesh, 4, suit);
                Add(SoldierGear.MeshFor(SoldierRole.Assault, a.Rig, red, variant), 0, gear);
                Object.DestroyImmediate(suit);
                Object.DestroyImmediate(gear);
                return sum / area;
            }

            for (int v = 0; v < SoldierGearLayout.Variants; v++)
            {
                float dark = Luminance(false, v), light = Luminance(true, v);
                Assert.GreaterOrEqual((light - dark) / light, 0.25f, $"khô v={v}: {dark} vs {light}");
                float wd = dark * 0.68f + 0.02f, wl = light * 0.68f + 0.02f;
                Assert.GreaterOrEqual((wl - wd) / wl, 0.20f, $"ướt v={v}: {wd} vs {wl}");
            }
        }

        // ------------------------------------------------------------------ ngân sách, không LOD

        [Test]
        public void Budget_AtMostOneDrawAnd6kTris_EveryRole()
        {
            SoldierAnimator a = Spawn();
            foreach (SoldierRole role in System.Enum.GetValues(typeof(SoldierRole)))
            {
                Mesh m = SoldierGear.MeshFor(role, a.Rig);
                Assert.AreEqual(1, m.subMeshCount, role + ": một submesh = +1 draw call (ngưỡng ≤ +3)");
                int tris = (int)m.GetIndexCount(0) / 3;
                Assert.LessOrEqual(tris, 6000, role.ToString());
                Assert.Greater(tris, 1500, role + ": trang bị quá sơ sài");
            }
        }

        [Test]
        public void NoLod_NoAnimatorCulling_OffscreenMatchesBody()
        {
            SoldierAnimator a = Spawn();
            Assert.AreEqual(0, a.GetComponentsInChildren<LODGroup>(true).Length);
            Assert.AreEqual(0, a.GetComponentsInChildren<Animator>(true).Length);
            SkinnedMeshRenderer body = a.Rig.BodyRenderer, gear = Gear(a).Renderer;
            Assert.AreEqual(body.updateWhenOffscreen, gear.updateWhenOffscreen, "trang bị không được cập nhật khác thân");
            Assert.AreEqual(body.quality, gear.quality);
            Assert.AreEqual(body.shadowCastingMode, gear.shadowCastingMode);
            // Bounds trang bị phủ cả mũ (đỉnh 1,785 m) và đế giày.
            Bounds b = gear.localBounds;
            Assert.GreaterOrEqual(b.max.y, 1.79f);
            Assert.LessOrEqual(b.min.y, 0f);
            // Mã trang bị không đụng tới LOD/culling.
            string src = File.ReadAllText(P("Assets/Scripts/Character/SoldierGear.cs")) + File.ReadAllText(P("Assets/Scripts/Character/SoldierGearMesh.cs"));
            StringAssert.DoesNotContain("LODGroup", src);
            StringAssert.DoesNotContain("cullingMode", src);
            StringAssert.DoesNotContain("updateWhenOffscreen = false", src);
        }

        // ------------------------------------------------------------------ tỷ lệ, không xuyên

        [Test]
        public void Proportions_AdultHeightAndShoulders()
        {
            SoldierAnimator a = Spawn();
            Mesh m = Gear(a).Renderer.sharedMesh;
            float top = m.bounds.max.y;
            Assert.That(top, Is.InRange(1.75f, 1.85f), "đỉnh mũ (người 1,76 m + mũ)");
            Bounds body = a.Rig.BodyRenderer.sharedMesh.bounds;
            Assert.That(body.max.y, Is.InRange(1.74f, 1.80f), "người trưởng thành 1,75–1,80 m");
            // Vai (khớp cánh tay) rộng hơn hông (khớp đùi) rõ rệt; áo giáp + đai hông rộng hơn thắt lưng.
            float shoulders = Vector3.Distance(a.Rig.UpperL.position, a.Rig.UpperR.position);
            float hips = Vector3.Distance(a.Rig.ThighL.position, a.Rig.ThighR.position);
            Assert.Greater(shoulders, hips * 1.8f);
            Assert.That(shoulders, Is.InRange(0.36f, 0.42f));
        }

        [Test]
        public void Helmet_CoversHair_InnerShellOutsideHead()
        {
            Vector3 c = SoldierGearLayout.HelmetCenter, r = SoldierGearLayout.HelmetRadius * 0.93f;
            // Điểm ngoài cùng của tóc/đầu trong soldier.glb (đỉnh, hai bên, sau, trán).
            Vector3[] hair = { new Vector3(0f, 1.763f, 0.04f), new Vector3(0.091f, 1.66f, 0.05f), new Vector3(-0.091f, 1.66f, 0.05f),
                new Vector3(0f, 1.66f, -0.051f), new Vector3(0f, 1.70f, 0.162f) };
            foreach (Vector3 p in hair)
            {
                Vector3 d = p - c;
                float e = d.x * d.x / (r.x * r.x) + d.y * d.y / (r.y * r.y) + d.z * d.z / (r.z * r.z);
                Assert.Less(e, 1f, $"tóc {p} lòi qua lớp trong của mũ");
            }
            Assert.Greater(SoldierGearLayout.BrimY(0f), 1.66f, "mép trước trên lông mày (1,65)");
            Assert.Greater(SoldierGearLayout.BrimY(Mathf.PI * 0.5f), 1.60f, "mép bên trên tai");
        }

        [Test]
        public void Poses_GearFollowsBones_NoGroundSink()
        {
            SoldierAnimator a = Spawn();
            Mesh baked = new Mesh();
            var poses = new[]
            {
                new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Team = "blue", Reload = -1f, Moving = true, Running = true, Speed = 6.5f },
                new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Team = "blue", Reload = -1f, Crouching = true, Aiming = true },
                new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Team = "blue", Reload = -1f, Prone = true },
                new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Team = "blue", Reload = -1f, Aiming = true },
            };
            SkinnedMeshRenderer gear = Gear(a).Renderer;
            foreach (RemoteSoldierMotion m in poses)
            {
                a.ApplyMotion(m);
                Step(a, 90);
                gear.BakeMesh(baked, true);
                Vector3[] v = baked.vertices;
                BoneWeight[] bw = gear.sharedMesh.boneWeights;
                Vector3[] rest = gear.sharedMesh.vertices;
                Matrix4x4[] bp = gear.sharedMesh.bindposes;
                float minY = float.MaxValue, maxErr = 0f;
                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 w = gear.transform.TransformPoint(v[i]);
                    minY = Mathf.Min(minY, w.y);
                    // Gắn cứng: đỉnh = xương.localToWorld × bindpose × đỉnh nghỉ.
                    Vector3 expect = gear.bones[bw[i].boneIndex0].localToWorldMatrix.MultiplyPoint3x4(bp[bw[i].boneIndex0].MultiplyPoint3x4(rest[i]));
                    maxErr = Mathf.Max(maxErr, (expect - w).magnitude);
                }
                Assert.Less(maxErr, 0.002f, "trang bị phải đi cứng theo xương");
                Assert.GreaterOrEqual(minY, -0.04f, $"trang bị chìm xuống đất (crouch={m.Crouching}, prone={m.Prone})");
            }
            Object.DestroyImmediate(baked);
        }

        // ------------------------------------------------------------------ hygiene

        [Test]
        public void Hygiene_NoShaderFind_LibraryInResources_TexturesSized()
        {
            var find = new Regex(@"\bShader\.Find\(");
            foreach (string f in new[] { "SoldierGear.cs", "SoldierGearMesh.cs", "SoldierGearLibrary.cs", "SoldierAnimator.cs" })
            {
                foreach (string line in File.ReadAllLines(P("Assets/Scripts/Character/" + f)))
                    if (!line.TrimStart().StartsWith("//")) Assert.IsFalse(find.IsMatch(line), f + ": " + line);
            }
            string libPath = AssetDatabase.GetAssetPath(SoldierGearLibrary.Current);
            StringAssert.Contains("/Resources/", libPath);
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Textures/Soldier" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var ti = (TextureImporter)AssetImporter.GetAtPath(p);
                Assert.LessOrEqual(ti.maxTextureSize, 1024, p);
                Assert.IsTrue(ti.mipmapEnabled, p + ": không mipmap sẽ nhấp nháy ở xa");
                Assert.Less(new FileInfo(P(p)).Length, 4 * 1024 * 1024, p);
            }
            var gearMat = SoldierGearLibrary.Current.GearFor(false);
            Assert.AreEqual("Universal Render Pipeline/Lit", gearMat.shader.name, "shader có sẵn trong ShaderLibrary, không cần ExtraNames mới");
        }

        [Test]
        public void ArmsGlb_UsesNewSleeveAndGloveTextures()
        {
            // soldier_arms.glb (tay góc 1) nhúng đúng byte ảnh đã nướng (scripts/assets/soldier_fp.py).
            byte[] glb = File.ReadAllBytes(P("Assets/Models/Soldier/soldier_arms.glb"));
            Assert.Less(glb.Length, 15 * 1024 * 1024);
            foreach (string png in new[] { "sleeve_fp_albedo.png", "fp_glove_albedo.png" })
            {
                byte[] img = File.ReadAllBytes(P(TexDir + png));
                Assert.IsTrue(Contains(glb, img, 4096), png + " không nằm trong soldier_arms.glb");
            }
        }

        // ------------------------------------------------------------------ tiện ích

        private static string P(string rel) => Path.Combine(Application.dataPath, "..", rel);

        private static bool Contains(byte[] hay, byte[] needle, int prefix)
        {
            int n = Mathf.Min(prefix, needle.Length);
            for (int i = 0; i + n <= hay.Length; i++)
            {
                if (hay[i] != needle[0]) continue;
                int k = 1;
                while (k < n && hay[i + k] == needle[k]) k++;
                if (k == n) return true;
            }
            return false;
        }

        private static Texture2D LoadPng(string path)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            t.LoadImage(File.ReadAllBytes(P(path)));
            return t;
        }

        private static Color MeanColor(string path)
        {
            Texture2D t = LoadPng(path);
            Color s = Color.clear;
            int n = 0;
            foreach (Color c in t.GetPixels())
            {
                if (c.a < 0.5f) continue;
                s += c.linear;
                n++;
            }
            Object.DestroyImmediate(t);
            return (s / Mathf.Max(1, n)).gamma;
        }

        private static Color TileMean(string path, int tile)
        {
            Texture2D t = LoadPng(path);
            Rect r = GearTile.Rect(tile);
            Color s = Color.clear;
            int n = 0;
            for (float y = 0.1f; y < 0.9f; y += 0.1f)
                for (float x = 0.1f; x < 0.9f; x += 0.1f)
                {
                    s += t.GetPixelBilinear(r.x + x * r.width, r.y + y * r.height);
                    n++;
                }
            Object.DestroyImmediate(t);
            return s / n;
        }

        private static Color TilePixel(Texture2D t, int tile)
        {
            Rect r = GearTile.Rect(tile);
            return t.GetPixelBilinear(r.center.x, r.center.y);
        }

        private static Vector3 Lab(Color c)
        {
            Color l = c.linear;
            float x = (0.4124f * l.r + 0.3576f * l.g + 0.1805f * l.b) / 0.95047f;
            float y = 0.2126f * l.r + 0.7152f * l.g + 0.0722f * l.b;
            float z = (0.0193f * l.r + 0.1192f * l.g + 0.9505f * l.b) / 1.08883f;
            float F(float t) => t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f;
            return new Vector3(116f * F(y) - 16f, 500f * (F(x) - F(y)), 200f * (F(y) - F(z)));
        }
    }
}

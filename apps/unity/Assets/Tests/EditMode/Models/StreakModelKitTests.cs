using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.DestructionView;
using TenTides.StreakModels;
using TenTides.Net.Schema;
using UnityEngine;
using AirKit = TenTides.StreakModels.StreakModelKit;
using AirAtlas = TenTides.StreakModels.StreakModelAtlas;

namespace TenTides.Tests.EditMode.Models
{
    /// <summary>
    /// Kiểm mô hình chi viện dựng bằng code (UAV, thùng thả dù, tên lửa TOW) qua StreakModelKit và hai nơi dùng thật
    /// (StreakWorld, AirdropModelBuilder của DestructionView): dựng không lỗi, đủ điểm gắn cũ, giữ kích thước/collider, vật liệu atlas PBR, ≤ 6 draw call mỗi vật.
    /// </summary>
    public sealed class StreakModelKitTests
    {
        private const int MaxDrawCalls = 6;
        private readonly List<Object> _created = new List<Object>();
        private readonly List<Object> _kitAssets = new List<Object>();
        private StreakModelKit _kit;
        private AirdropModelBuilder _drop;

        [SetUp]
        public void SetUp()
        {
            _kit = StreakModelKit.Create(_kitAssets);
            _drop = new AirdropModelBuilder();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
            for (int i = _kitAssets.Count - 1; i >= 0; i--)
            {
                if (_kitAssets[i] != null) Object.DestroyImmediate(_kitAssets[i]);
            }
            _kitAssets.Clear();
            _kit = null;
            _drop?.Dispose();
            _drop = null;
        }

        private GameObject Track(GameObject go)
        {
            _created.Add(go);
            return go;
        }

        private static int DrawCalls(GameObject root)
        {
            int n = 0;
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                Assert.IsNotNull(mf, $"{r.name} thiếu MeshFilter");
                Assert.IsNotNull(mf.sharedMesh, $"{r.name} thiếu mesh");
                Assert.IsNotNull(r.sharedMaterial, $"{r.name} thiếu vật liệu");
                n += mf.sharedMesh.subMeshCount;
            }
            return n;
        }

        private static Bounds LocalBounds(GameObject root)
        {
            bool any = false;
            var b = new Bounds();
            Matrix4x4 toRoot = root.transform.worldToLocalMatrix;
            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 m = toRoot * mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = m.MultiplyPoint3x4(c);
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                    else b.Encapsulate(p);
                }
            }
            return b;
        }

        private static void AssertPbrAtlas(GameObject root)
        {
            bool found = false;
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material m = r.sharedMaterial;
                if (m == null || m.name != "Streak_BodyAtlas") continue;
                found = true;
                if (m.HasProperty("_BaseMap")) Assert.IsNotNull(m.GetTexture("_BaseMap"), "thiếu albedo");
                if (m.HasProperty("_BumpMap")) Assert.IsNotNull(m.GetTexture("_BumpMap"), "thiếu normal map");
                if (m.HasProperty("_MetallicGlossMap")) Assert.IsNotNull(m.GetTexture("_MetallicGlossMap"), "thiếu mask metallic/smoothness");
            }
            Assert.IsTrue(found, $"{root.name} không dùng vật liệu atlas PBR");
        }

        private static void AssertUav(GameObject root, GameObject blink)
        {
            Assert.IsNotNull(blink, "thiếu đèn nháy");
            Assert.AreEqual(AirKit.BeaconName, blink.name);
            Assert.IsNotNull(blink.GetComponent<MeshRenderer>(), "đèn nháy phải có renderer riêng để bật/tắt");
            Assert.That(Vector3.Distance(blink.transform.localPosition, new Vector3(0f, -0.4f, 0f)), Is.LessThan(1e-4f));
            Assert.AreEqual(0, root.GetComponentsInChildren<Collider>(true).Length, "UAV không có collider");
            Assert.LessOrEqual(DrawCalls(root), MaxDrawCalls);
            Bounds b = LocalBounds(root);
            // Bản web: sải cánh 9 m, thân dài 5 m, vây đuôi cao 1 m.
            Assert.That(b.size.x, Is.InRange(8.9f, 9.1f), "sải cánh");
            Assert.That(b.size.z, Is.InRange(4.9f, 5.5f), "chiều dài thân");
            Assert.That(b.max.y, Is.InRange(0.8f, 1.1f), "đỉnh đuôi");
            AssertPbrAtlas(root);
        }

        private static void AssertTow(GameObject root)
        {
            Assert.AreEqual(0, root.GetComponentsInChildren<Collider>(true).Length, "TOW không có collider");
            Assert.LessOrEqual(DrawCalls(root), MaxDrawCalls);
            Bounds b = LocalBounds(root);
            Assert.That(b.size.z, Is.InRange(1.1f, 1.5f), "dài thân + lửa");
            Assert.That(b.size.x, Is.LessThan(0.4f));
            Assert.That(b.size.y, Is.LessThan(0.4f));
            Assert.That(b.max.z, Is.InRange(0.5f, 0.65f), "mũi theo +Z");
            AssertPbrAtlas(root);
        }

        private static void AssertAirdrop(GameObject root, Transform crate, Transform chute, GameObject lines, BoxCollider col)
        {
            Assert.IsNotNull(crate);
            Assert.IsNotNull(chute);
            Assert.IsNotNull(lines);
            Assert.AreEqual("CrateGroup", crate.name);
            Assert.AreEqual("ChuteGroup", chute.name);
            Assert.AreEqual("LinesGroup", lines.name);
            Assert.That(Vector3.Distance(crate.localPosition, new Vector3(0f, 0.5f, 0f)), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(chute.localPosition, new Vector3(0f, 7f, 0f)), Is.LessThan(1e-4f));
            Assert.AreEqual(1, root.GetComponentsInChildren<Collider>(true).Length, "chỉ một BoxCollider");
            Assert.AreEqual(new Vector3(1.2f, 1.0f, 1.2f), col.size);
            Assert.AreEqual(new Vector3(0f, 0.5f, 0f), col.center);
            Assert.IsFalse(col.enabled, "collider tắt khi đang rơi");
            Assert.LessOrEqual(DrawCalls(root), MaxDrawCalls);
            Assert.Greater(crate.GetComponentsInChildren<MeshRenderer>(true).Length, 0);
            Assert.Greater(chute.GetComponentsInChildren<MeshRenderer>(true).Length, 0);
            Assert.Greater(lines.GetComponentsInChildren<MeshRenderer>(true).Length, 0);

            Bounds cb = LocalBounds(crate.gameObject);
            Assert.That(cb.size.x, Is.InRange(1.15f, 1.25f), "thùng rộng 1,2 m");
            Assert.That(cb.size.z, Is.InRange(1.15f, 1.25f));
            Assert.That(cb.min.y, Is.InRange(-0.51f, -0.49f), "đáy thùng chạm đất");
            Assert.That(cb.max.y, Is.LessThan(0.62f), "khoen móc không nhô quá 12 cm");

            Bounds kb = LocalBounds(chute.gameObject);
            Assert.That(kb.size.x, Is.InRange(6.3f, 7.2f), "tán dù Ø ~6,8 m như bản web");
            Assert.That(kb.min.y, Is.GreaterThan(0f), "mép tán ở trên gốc ChuteGroup");

            // Dây dù nối từ nóc thùng lên mép tán.
            Bounds lb = LocalBounds(lines);
            Assert.That(lb.min.y, Is.InRange(0.95f, 1.1f));
            Assert.That(lb.max.y, Is.InRange(7.2f, 7.6f));
            AssertPbrAtlas(root);
        }

        [Test]
        public void StreakModelKit_HasSingleSharedCopy()
        {
            string root = Application.dataPath;
            Assert.IsTrue(File.Exists(Path.Combine(root, "Scripts/StreakModels/StreakModelKit.cs")), "thiếu bản dùng chung");
            Assert.IsFalse(File.Exists(Path.Combine(root, "Scripts/Air/Models/StreakModelKit.cs")), "còn bản sao ở Air/Models");
            Assert.IsFalse(File.Exists(Path.Combine(root, "Scripts/Destruction/Models/StreakModelKit.cs")), "còn bản sao ở Destruction/Models");
            Assert.AreEqual("TenTides.StreakModels", typeof(AirKit).Namespace);
        }

        [Test]
        public void Kit_Uav_KeepsBeaconSizeAndDrawBudget()
        {
            GameObject root = Track(new GameObject("kit_uav"));
            GameObject blink = _kit.BuildUavInto(root.transform);
            AssertUav(root, blink);
            Debug.Log($"[StreakModelKitTests] atlas {AirAtlas.LastBuildMs:F0} ms, UAV {DrawCalls(root)} draw");
        }

        [Test]
        public void Kit_Tow_KeepsSizeAndDrawBudget()
        {
            GameObject root = Track(new GameObject("kit_tow"));
            _kit.BuildTowInto(root.transform);
            AssertTow(root);
            Assert.IsNotNull(root.transform.Find(AirKit.FlameName), "thiếu lửa đuôi");
        }

        [Test]
        public void Kit_Airdrop_KeepsGroupsColliderAndDrawBudget()
        {
            GameObject root = Track(new GameObject("kit_airdrop"));
            BoxCollider col = root.AddComponent<BoxCollider>();
            col.size = new Vector3(1.2f, 1.0f, 1.2f);
            col.center = new Vector3(0f, 0.5f, 0f);
            col.enabled = false;
            Transform crate = new GameObject("CrateGroup").transform;
            crate.SetParent(root.transform, false);
            crate.localPosition = new Vector3(0f, 0.5f, 0f);
            Transform chute = new GameObject("ChuteGroup").transform;
            chute.SetParent(root.transform, false);
            chute.localPosition = new Vector3(0f, 7.0f, 0f);
            var lines = new GameObject("LinesGroup");
            lines.transform.SetParent(root.transform, false);
            _kit.BuildAirdropInto(crate, chute, lines.transform, 7.0f, 0.5f);
            AssertAirdrop(root, crate, chute, lines, col);
        }

        [Test]
        public void DestructionBuilder_Airdrop_KeepsGroupsColliderAndDrawBudget()
        {
            AirdropCrateRefs refs = _drop.Build("t", null);
            Track(refs.Root);
            AssertAirdrop(refs.Root, refs.CrateGroup, refs.ChuteGroup, refs.LinesGroup, refs.CrateCollider);
            Assert.AreEqual(AirdropModelBuilder.CrateColliderSize, refs.CrateCollider.size);
            int worldLayer = LayerMask.NameToLayer("World");
            if (worldLayer >= 0) Assert.AreEqual(worldLayer, refs.Root.layer);
        }

        [Test]
        public void StreakWorld_UavAndTow_UseKitWithinBudget()
        {
            var host = Track(new GameObject("StreakWorldModelTest"));
            host.SetActive(false);
            StreakWorld sw = host.AddComponent<StreakWorld>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(StreakWorld).GetMethod("EnsureAssets", flags)?.Invoke(sw, null);

            MethodInfo buildUav = typeof(StreakWorld).GetMethod("BuildUav", flags);
            MethodInfo buildTow = typeof(StreakWorld).GetMethod("BuildTow", flags);
            Assert.IsNotNull(buildUav, "StreakWorld.BuildUav đổi tên?");
            Assert.IsNotNull(buildTow, "StreakWorld.BuildTow đổi tên?");

            object uav = buildUav.Invoke(sw, new object[] { "t", 0f });
            var uavRoot = (GameObject)uav.GetType().GetField("Root").GetValue(uav);
            var blink = (GameObject)uav.GetType().GetField("BlinkLight").GetValue(uav);
            AssertUav(uavRoot, blink);

            object tow = buildTow.Invoke(sw, new object[] { "t", new ProjectileState { itemId = "tow" } });
            var towRoot = (GameObject)tow.GetType().GetField("Root").GetValue(tow);
            AssertTow(towRoot);

            // Giải phóng mesh/vật liệu do StreakWorld sở hữu (OnDestroy).
            typeof(StreakWorld).GetMethod("OnDestroy", flags)?.Invoke(sw, null);
        }

        [Test]
        public void Kit_ReusesMeshesAcrossInstances()
        {
            GameObject a = Track(new GameObject("a"));
            GameObject b = Track(new GameObject("b"));
            _kit.BuildUavInto(a.transform);
            _kit.BuildUavInto(b.transform);
            Mesh ma = a.transform.Find("UavBody").GetComponent<MeshFilter>().sharedMesh;
            Mesh mb = b.transform.Find("UavBody").GetComponent<MeshFilter>().sharedMesh;
            Assert.AreSame(ma, mb, "mỗi UAV phải dùng chung mesh, không sinh lại");
            Assert.Less(ma.vertexCount, 20000);
        }
    }
}

using System.Collections.Generic;
using NUnit.Framework;
using TenTides.WreckSmoke;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.FxCombat
{
    /// <summary>
    /// stripes/fire: hạt Mesh có GPU instancing (Cfx_Debris) không được đặt luồng đỉnh tùy chỉnh. URP đọc bố cục instance có AnimFrame;
    /// luồng tùy chỉnh làm lệch dữ liệu từng hạt, cho ma trận rác và NaN (dải đen sắc cạnh trên màn hình). Mã sửa: CombatFxBuild.Make
    /// bỏ SetActiveVertexStreams khi Mode == Mesh. Kiểm bằng luồng đỉnh đang bật so với renderer mặc định.
    /// </summary>
    public sealed class CombatFxMeshStreamTests
    {
        private GameObject _root;

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            _root = null;
        }

        [Test]
        public void CombatFxDebris_MeshInstanced_UsesDefaultVertexStreams()
        {
            _root = new GameObject("MeshStreamTest");
            var cfx = _root.AddComponent<CombatFx>();
            cfx.Prewarm();

            ParticleSystemRenderer psr = cfx.DebrisPs.GetComponent<ParticleSystemRenderer>();
            Assert.AreEqual(ParticleSystemRenderMode.Mesh, psr.renderMode, "Cfx_Debris phải là dạng Mesh");
            Assert.IsTrue(psr.enableGPUInstancing, "Cfx_Debris phải bật GPU instancing");

            var fresh = new GameObject("DefaultStreams");
            ParticleSystemRenderer defaults = fresh.AddComponent<ParticleSystem>().GetComponent<ParticleSystemRenderer>();
            var expected = new List<ParticleSystemVertexStream>();
            var actual = new List<ParticleSystemVertexStream>();
            defaults.GetActiveVertexStreams(expected);
            psr.GetActiveVertexStreams(actual);
            Object.DestroyImmediate(fresh);

            CollectionAssert.AreEqual(expected, actual, "Hạt Mesh instanced không được đặt luồng đỉnh tùy chỉnh (thiếu AnimFrame làm NaN)");
        }
    }
}

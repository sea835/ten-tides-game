// Bản đồ âm học K6 (Core AcousticMap) dựng từ cảnh Unity: tia dò khối nhà bằng Physics (lớp World, bỏ địa hình và thân cây như
// raycastBoxes của web), độ cao từ Terrain, vị trí cây từ các CapsuleCollider "Trunk_*" do MapVegetation tạo. Toạ độ Unity.
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Audio;
using UnityEngine;

namespace TenTides.Audio.Mix
{
    public sealed class UnityAcousticMap
    {
        private const int HitBuffer = 16;

        private readonly RaycastHit[] _hits = new RaycastHit[HitBuffer];
        private readonly int _mask;
        private readonly List<Collider> _trees = new List<Collider>();
        private Terrain _terrain;

        /// <summary>Bản đồ cho AcousticGrid.Probe / AcousticCellCache.</summary>
        public AcousticMap Map { get; }

        public int TreeCount => _trees.Count;

        public UnityAcousticMap(Terrain terrain, IList<Collider> trees)
        {
            _terrain = terrain;
            int world = LayerMask.NameToLayer("World");
            _mask = world >= 0 ? (1 << world) : 1;
            Map = new AcousticMap { HeightAt = HeightAt, Raycast = Raycast };
            SetTrees(trees);
        }

        /// <summary>
        /// Dựng từ cảnh: địa hình `terrain` (mặc định Terrain.activeTerrain) và mọi thân cây dưới các nút "TreeColliders" cùng gốc
        /// với địa hình (gốc Map_* của MapLoader); không có địa hình thì tìm khắp cảnh.
        /// </summary>
        public static UnityAcousticMap FromScene(Terrain terrain = null)
        {
            if (terrain == null) terrain = Terrain.activeTerrain;
            var trees = new List<Collider>();
            CapsuleCollider[] caps = terrain != null
                ? terrain.transform.root.GetComponentsInChildren<CapsuleCollider>(true)
                : Object.FindObjectsByType<CapsuleCollider>(FindObjectsSortMode.None);
            for (int i = 0; i < caps.Length; i++)
            {
                Transform p = caps[i].transform.parent;
                if (p != null && p.name == "TreeColliders") trees.Add(caps[i]);
            }
            return new UnityAcousticMap(terrain, trees);
        }

        public Terrain Terrain => _terrain;

        public void SetTrees(IList<Collider> trees)
        {
            _trees.Clear();
            if (trees != null)
            {
                for (int i = 0; i < trees.Count; i++) if (trees[i] != null) _trees.Add(trees[i]);
            }
            int n = _trees.Count;
            Map.TreeX = new double[n];
            Map.TreeZ = new double[n];
            Map.TreeDead = new bool[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 p = _trees[i].transform.position;
                Map.TreeX[i] = p.x;
                Map.TreeZ[i] = p.z;
            }
        }

        /// <summary>Cập nhật cây đã đổ (collider bị huỷ hoặc tắt). Gọi trước khi dò ô mới.</summary>
        public void RefreshDeadTrees()
        {
            bool[] dead = Map.TreeDead;
            for (int i = 0; i < _trees.Count; i++)
            {
                Collider c = _trees[i];
                dead[i] = c == null || !c.enabled || !c.gameObject.activeInHierarchy;
            }
        }

        private double HeightAt(double x, double z)
        {
            if (_terrain == null) return 0;
            var p = new Vector3((float)x, 0f, (float)z);
            return _terrain.SampleHeight(p) + _terrain.transform.position.y;
        }

        private double Raycast(V3 o, V3 d, double max)
        {
            var origin = new Vector3((float)o.X, (float)o.Y, (float)o.Z);
            var dir = new Vector3((float)d.X, (float)d.Y, (float)d.Z);
            int n = Physics.RaycastNonAlloc(origin, dir, _hits, (float)max, _mask, QueryTriggerInteraction.Ignore);
            double best = double.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                Collider c = _hits[i].collider;
                // Như raycastBoxes của web: chỉ khối nhà / đồ vật; bỏ địa hình và thân cây (cây đếm riêng).
                if (c == null || c is TerrainCollider || c is CapsuleCollider) continue;
                if (_hits[i].distance < best) best = _hits[i].distance;
            }
            return best;
        }
    }
}

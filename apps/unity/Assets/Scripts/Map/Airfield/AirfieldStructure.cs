using System;
using System.Collections.Generic;
using TenTides.WreckSmoke;
using UnityEngine;

namespace TenTides.Map.Airfield
{
    /// <summary>
    /// Hình một công trình theo trạng thái khối: khối vỡ thì bỏ các tam giác nằm trong khối đó; bồn nhiên liệu mất khúc
    /// trên thì đổi sang xác cháy.
    /// </summary>
    public sealed class AirfieldStructure : MonoBehaviour
    {
        private const float Pad = 0.35f; // gờ, nẹp gắn trên tường lồi ra ngoài khối

        private sealed class Part
        {
            public Mesh Mesh;
            public int[][] Tris;
            public int[][] Owner; // khối chứa tâm từng tam giác, -1 nếu không thuộc khối nào
        }

        private readonly List<Part> _parts = new List<Part>();
        private readonly List<int> _scratch = new List<int>();
        private readonly HashSet<int> _owned = new HashSet<int>();
        private readonly HashSet<int> _broken = new HashSet<int>();
        private readonly HashSet<int> _tankTop = new HashSet<int>();
        private LoadedMap _loaded;
        private GameObject _intact, _wreck;
        private float _wreckSince, _nextPuff;
        private bool _dirty;

        public IReadOnlyCollection<int> OwnedBoxes => _owned;
        public bool ShowsWreck => _wreck != null && _wreck.activeSelf;
        public IReadOnlyCollection<int> TankTopBoxes => _tankTop;

        internal void Bind(LoadedMap loaded, BoxPlacement[] boxes, List<int> owned, List<int> tankTop, GameObject intact, GameObject wreck)
        {
            _loaded = loaded;
            _intact = intact;
            _wreck = wreck;
            _owned.UnionWith(owned);
            _tankTop.UnionWith(tankTop);
            foreach (MeshFilter f in intact.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = f.sharedMesh;
                Vector3[] v = mesh.vertices;
                var part = new Part { Mesh = mesh, Tris = new int[mesh.subMeshCount][], Owner = new int[mesh.subMeshCount][] };
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    int[] tris = part.Tris[s] = mesh.GetTriangles(s);
                    var owner = part.Owner[s] = new int[tris.Length / 3];
                    for (int k = 0; k < owner.Length; k++)
                    {
                        Vector3 world = f.transform.TransformPoint((v[tris[k * 3]] + v[tris[k * 3 + 1]] + v[tris[k * 3 + 2]]) / 3f);
                        owner[k] = BoxAt(boxes, owned, world);
                    }
                }
                _parts.Add(part);
            }
            if (loaded != null) loaded.BoxShown += OnBoxShown;
        }

        private static int BoxAt(BoxPlacement[] boxes, List<int> owned, Vector3 p)
        {
            int best = -1;
            float bestOut = Pad;
            foreach (int i in owned)
            {
                BoxPlacement b = boxes[i];
                Vector3 local = Quaternion.Inverse(MapLoader.BoxRotation(b)) * (p - new Vector3(-b.x, b.y, b.z));
                float outside = Mathf.Max(Mathf.Abs(local.x) - b.w * 0.5f, Mathf.Abs(local.y) - b.h * 0.5f, Mathf.Abs(local.z) - b.d * 0.5f);
                // Trước hết là khối chứa tam giác (theo thứ tự khối); chỉ tam giác lồi ra xa mới gán theo khối gần nhất.
                if (outside <= 0.15f) return i;
                if (outside <= bestOut) { best = i; bestOut = outside; }
            }
            return best;
        }

        private void OnBoxShown(int box, bool shown)
        {
            if (!_owned.Contains(box)) return;
            if (shown ? _broken.Remove(box) : _broken.Add(box)) _dirty = true;
        }

        /// <summary>Số tam giác đang vẽ của hình nguyên.</summary>
        public int VisibleTriangles
        {
            get
            {
                int n = 0;
                foreach (Part p in _parts)
                {
                    for (int s = 0; s < p.Mesh.subMeshCount; s++) n += (int)p.Mesh.GetIndexCount(s) / 3;
                }
                return n;
            }
        }

        /// <summary>Áp thay đổi đang chờ (LateUpdate tự gọi; test gọi thẳng).</summary>
        public void Flush()
        {
            if (!_dirty) return;
            _dirty = false;

            if (_wreck != null)
            {
                bool burst = _broken.Overlaps(_tankTop);
                if (burst && !_wreck.activeSelf) _wreckSince = Time.time;
                _wreck.SetActive(burst);
                _intact.SetActive(!burst);
                if (burst) return;
            }

            foreach (Part p in _parts)
            {
                for (int s = 0; s < p.Tris.Length; s++)
                {
                    _scratch.Clear();
                    for (int k = 0; k < p.Owner[s].Length; k++)
                    {
                        if (_broken.Contains(p.Owner[s][k])) continue;
                        for (int j = 0; j < 3; j++) _scratch.Add(p.Tris[s][k * 3 + j]);
                    }
                    p.Mesh.SetTriangles(_scratch, s, false);
                }
            }
        }

        private void LateUpdate()
        {
            Flush();
            // Bồn cháy dùng lửa/khói của xác xe, nhạt dần trong 90 giây.
            if (_wreck == null || !_wreck.activeSelf || Time.time < _nextPuff) return;
            _nextPuff = Time.time + 0.1f;
            CombatFx fx = CombatFx.Instance;
            if (fx == null) return;
            Vector4 g = Shader.GetGlobalVector("_GrassWind");
            float burn = Mathf.Max(0.2f, 1f - (Time.time - _wreckSince) / 90f);
            fx.EmitWreckBurn(_wreck.transform.position + Vector3.up * 2.4f, 1.15f, burn, new Vector2(g.x, g.y), 1f);
        }

        private void OnDestroy()
        {
            if (_loaded != null) _loaded.BoxShown -= OnBoxShown;
        }
    }
}

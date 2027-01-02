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

        private const float Cell = 2f;

        private struct Candidate
        {
            public int Index;
            public Quaternion Inverse;
            public Vector3 Center, Half;
        }

        // Ô lưới XZ -> khối có thể chứa tam giác trong ô, giữ thứ tự khối.
        private readonly Dictionary<(int, int), List<Candidate>> _grid = new Dictionary<(int, int), List<Candidate>>();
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
            Index(boxes, owned);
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
                        owner[k] = BoxAt(world);
                    }
                }
                _parts.Add(part);
            }
            _grid.Clear();
            if (loaded != null) loaded.BoxShown += OnBoxShown;
        }

        private void Index(BoxPlacement[] boxes, List<int> owned)
        {
            foreach (int i in owned)
            {
                BoxPlacement b = boxes[i];
                Quaternion rot = MapLoader.BoxRotation(b);
                var c = new Candidate
                {
                    Index = i, Inverse = Quaternion.Inverse(rot),
                    Center = new Vector3(-b.x, b.y, b.z), Half = new Vector3(b.w, b.h, b.d) * 0.5f,
                };
                Vector3 e = c.Half + Vector3.one * Pad;
                Vector3 x = rot * new Vector3(e.x, 0f, 0f), y = rot * new Vector3(0f, e.y, 0f), z = rot * new Vector3(0f, 0f, e.z);
                float rx = Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), rz = Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z);
                for (int gx = Mathf.FloorToInt((c.Center.x - rx) / Cell); gx <= Mathf.FloorToInt((c.Center.x + rx) / Cell); gx++)
                for (int gz = Mathf.FloorToInt((c.Center.z - rz) / Cell); gz <= Mathf.FloorToInt((c.Center.z + rz) / Cell); gz++)
                {
                    if (!_grid.TryGetValue((gx, gz), out List<Candidate> list)) _grid[(gx, gz)] = list = new List<Candidate>();
                    list.Add(c);
                }
            }
        }

        private int BoxAt(Vector3 p)
        {
            int best = -1;
            float bestOut = Pad;
            if (!_grid.TryGetValue((Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell)), out List<Candidate> list)) return best;
            foreach (Candidate c in list)
            {
                Vector3 local = c.Inverse * (p - c.Center);
                float outside = Mathf.Max(Mathf.Abs(local.x) - c.Half.x, Mathf.Abs(local.y) - c.Half.y, Mathf.Abs(local.z) - c.Half.z);
                // Trước hết là khối chứa tam giác (theo thứ tự khối); chỉ tam giác lồi ra xa mới gán theo khối gần nhất.
                if (outside <= 0.15f) return c.Index;
                if (outside <= bestOut) { best = c.Index; bestOut = outside; }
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

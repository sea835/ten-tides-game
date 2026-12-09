using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Sinh UV triplanar theo mét (và tangent cho normal map) cho các mô hình GLB súng không có sẵn UV
    /// (các mẫu gear:* từ BlendSwap), lưu cache theo mesh nguồn để không cấp phát lại giữa các lần đổi súng.
    /// </summary>
    public static class GunMeshUvCache
    {
        public const float DefaultTilesPerMeter = 4.5f;

        private static readonly Dictionary<int, Mesh> Cache = new Dictionary<int, Mesh>();

        public static Mesh GetOrBuildBoxUvMesh(Mesh src, float tilesPerMeter = DefaultTilesPerMeter)
        {
            if (src == null) return null;
            if (src.uv != null && src.uv.Length == src.vertexCount && src.vertexCount > 0)
            {
                return src;
            }

            int key = src.GetInstanceID();
            if (Cache.TryGetValue(key, out Mesh cached) && cached != null)
            {
                return cached;
            }

            Mesh copy = Object.Instantiate(src);
            copy.name = src.name + "_BoxUV";
            copy.hideFlags = HideFlags.DontSave;

            Vector3[] verts = copy.vertices;
            Vector3[] norms = copy.normals;
            Vector2[] uvs = ComputeBoxUvs(verts, norms, tilesPerMeter);
            copy.uv = uvs;
            if (copy.tangents == null || copy.tangents.Length != copy.vertexCount)
            {
                copy.RecalculateTangents();
            }

            Cache[key] = copy;
            return copy;
        }

        public static Vector2[] ComputeBoxUvs(Vector3[] vertices, Vector3[] normals, float tilesPerMeter = DefaultTilesPerMeter)
        {
            if (vertices == null) return System.Array.Empty<Vector2>();
            var uvs = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i];
                Vector3 n = (normals != null && i < normals.Length) ? normals[i] : Vector3.up;
                float ax = Mathf.Abs(n.x);
                float ay = Mathf.Abs(n.y);
                float az = Mathf.Abs(n.z);
                // Sắp U chạy dọc trục Z của súng để vân gỗ và thớ thép phay chạy dọc theo thân súng.
                Vector2 uv;
                if (ax >= ay && ax >= az)
                {
                    uv = new Vector2(p.z, p.y);
                }
                else if (ay >= az)
                {
                    uv = new Vector2(p.z, p.x);
                }
                else
                {
                    uv = new Vector2(p.x, p.y);
                }
                uvs[i] = uv * tilesPerMeter;
            }
            return uvs;
        }
    }
}

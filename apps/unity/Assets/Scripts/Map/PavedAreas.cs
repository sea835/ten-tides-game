using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Map
{
    /// <summary>Mặt lát (sàn bê tông của khu, đường băng) không mọc cỏ bụi; mép thưa dần trong Feather mét.</summary>
    public static class PavedAreas
    {
        public const float Feather = 5f;

        public readonly struct Rect
        {
            private readonly float _x, _z, _hx, _hz, _cos, _sin;

            /// <summary>Tâm, nửa cạnh và góc theo toạ độ web (như placements).</summary>
            public Rect(float webX, float webZ, float halfX, float halfZ, float rot)
            {
                _x = webX; _z = webZ; _hx = halfX; _hz = halfZ;
                _cos = Mathf.Cos(rot); _sin = Mathf.Sin(rot);
            }

            /// <summary>Khoảng cách (m) từ điểm Unity (x, z) ra ngoài hình; 0 khi ở trong.</summary>
            public float Distance(float x, float z)
            {
                float dx = -x - _x, dz = z - _z;
                float u = Mathf.Max(0f, Mathf.Abs(dx * _cos - dz * _sin) - _hx);
                float v = Mathf.Max(0f, Mathf.Abs(dx * _sin + dz * _cos) - _hz);
                return Mathf.Sqrt(u * u + v * v);
            }
        }

        public static List<Rect> Of(string mapId, MapPlacements placements)
        {
            var list = new List<Rect>();
            foreach (SitePlacement s in placements?.sites ?? Array.Empty<SitePlacement>())
            {
                if (s.ground == "concrete") list.Add(new Rect(s.x, s.z, s.rx, s.rz, s.rot));
            }
            // Đường băng Mường Thanh (warDienBien.ts RUNWAY) không nằm trong placements.
            if (mapId == "dienbien")
            {
                list.Add(new Rect(-120f, -20f, 14f, 120f, 0f));
                list.Add(new Rect(-149f, -31f, 15f, 49f, 0f)); // sân đỗ trước nhà chứa
            }
            return list;
        }

        /// <summary>Tỉ lệ cỏ còn lại ở điểm Unity (x, z): 0 trên mặt lát, 1 khi đã cách Feather mét.</summary>
        public static float Keep(List<Rect> areas, float x, float z)
        {
            float keep = 1f;
            foreach (Rect r in areas) keep = Mathf.Min(keep, Mathf.SmoothStep(0f, 1f, r.Distance(x, z) / Feather));
            return keep;
        }
    }
}

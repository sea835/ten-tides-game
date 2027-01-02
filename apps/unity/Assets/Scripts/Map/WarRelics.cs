using System;
using System.Collections.Generic;
using TenTides.Core.MapGen;
using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// W28 1C.4: chỗ đặt dấu vết chiến tranh ở Điện Biên (toạ độ web). Chỉ là hình: không va chạm, không đổi đường bot.
    /// Đi dọc các đường tiến quân, cứ ~15 m một điểm nhấn hợp với chỗ đó (hào, công sự, cứ điểm, bãi trống); hố bom thật
    /// trên địa hình được thêm viền đất hất. Mọi vật dưới đất cao tối đa 0,5 m để không giống chỗ nấp.
    /// </summary>
    public static partial class WarRelics
    {
        public const float Spacing = 15f;
        private const int MaxTreeChutes = 12;

        public readonly struct Item
        {
            public readonly string Kind;
            /// <summary>Toạ độ web; Lift = độ cao trên mặt đất (chỉ dù vướng cây).</summary>
            public readonly float X, Z, Lift, Scale;
            /// <summary>Góc quay trong Unity (độ).</summary>
            public readonly float Yaw;

            public Item(string kind, float x, float z, float yaw, float scale = 1f, float lift = 0f)
            {
                Kind = kind; X = x; Z = z; Yaw = yaw; Scale = scale; Lift = lift;
            }
        }

        /// <summary>Đường tiến quân chính (web x, z): hai căn cứ qua cầu và hai khúc cạn.</summary>
        public static readonly Vector2[][] Routes =
        {
            new[] { V(-224, 0), V(-120, -30), V(-8, -23), V(-8, -40), V(42, -40), V(69, -19), V(150, -34), V(224, 0) },
            new[] { V(-224, 0), V(-150, 34), V(-60, 150), V(-10, 95), V(45, 95), V(175, 120), V(224, 0) },
            new[] { V(-224, 0), V(-150, -120), V(-20, -150), V(45, -150), V(60, -155), V(69, -19) },
        };

        private static Vector2 V(float x, float z) => new Vector2(x, z);

        /// <summary>Bán kính chiếm chỗ (m) của từng loại, dùng khi tránh tường, nhà, chỗ hồi sinh.</summary>
        public static float Radius(string kind)
        {
            switch (kind)
            {
                case "chute_ground": return 3.3f;
                case "chute_tree": return 2.2f;
                case "wire": return 1.4f;
                case "stretcher": return 1.2f;
                case "drum": return 0.9f;
                default: return 1f;
            }
        }

        /// <summary>
        /// Trong nhà / đè lên khối, trên cờ, chỗ hồi sinh. Chỗ hồi sinh theo server: quanh cờ bán kính r + 6, căn cứ lùi vào
        /// 38 m theo hướng nhìn, bán kính 16.
        /// </summary>
        public static bool Blocked(float x, float z, float r, MapPlacements p)
        {
            foreach (FlagPlacement f in p.flags)
                if (Sq(x - f.x, z - f.z) < Sq(f.r + 6f + r)) return true;
            foreach (BasePlacement b in new[] { p.bases.blue, p.bases.red })
                if (Sq(x - b.x - 38f * Mathf.Sin(b.face), z - b.z - 38f * Mathf.Cos(b.face)) < Sq(16f + r)) return true;
            foreach (Emplacement e in DienBienMap.Emplacements)
                if (Sq(x - (float)e.X, z - (float)e.Z) < Sq(2f + r)) return true;
            return NearBox(x, z, r, p.boxes, false);
        }

        private static float Sq(float a, float b = 0f) => a * a + b * b;

        private static bool NearBox(float x, float z, float margin, BoxPlacement[] boxes, bool fortOnly)
        {
            foreach (BoxPlacement b in boxes)
            {
                float dx = x - b.x, dz = z - b.z;
                float reach = (b.w + b.d) * 0.5f + margin;
                if (Mathf.Abs(dx) > reach || Mathf.Abs(dz) > reach) continue;
                if (fortOnly && b.mat != "sandbag" && b.mat != "concrete" && b.mat != "wood") continue;
                float c = Mathf.Cos(b.rot), s = Mathf.Sin(b.rot);
                if (Mathf.Abs(dx * c - dz * s) < b.w * 0.5f + margin && Mathf.Abs(dx * s + dz * c) < b.d * 0.5f + margin) return true;
            }
            return false;
        }

        /// <summary>Hố bom của địa hình Điện Biên (cùng tham số với DienBienMap.Craters, có test đối chiếu độ cao).</summary>
        public static List<Crater> Craters()
        {
            Pt[] river = { new Pt(40, 340), new Pt(30, 165), new Pt(14, 62), new Pt(24, 0), new Pt(10, -82), new Pt(26, -172), new Pt(16, -340) };
            return CraterField.Scatter(new Rand(1954), 70, -110, -90, 140, 80, 1.6, 4.2,
                (x, z, r) => Geo.PolyDist(river, x, z) < 22 || Math.Abs(x + 120) < 18 || Array.Exists(DienBienMap.Sites, s => s.Id != "school" && Math.Sqrt((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z)) < 14));
        }

        public static float DistanceToRoutes(Vector2 p)
        {
            float best = float.MaxValue;
            foreach (Vector2[] route in Routes)
                for (int i = 1; i < route.Length; i++)
                {
                    Vector2 a = route[i - 1], d = route[i] - a;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude);
                    best = Mathf.Min(best, Vector2.Distance(p, a + d * t));
                }
            return best;
        }

        /// <summary>Điểm cách nhau step mét dọc một đường, kèm hướng đi.</summary>
        public static IEnumerable<(Vector2 pos, Vector2 dir)> Walk(Vector2[] route, float step)
        {
            float carry = 0f;
            for (int i = 1; i < route.Length; i++)
            {
                float len = Vector2.Distance(route[i - 1], route[i]);
                Vector2 dir = (route[i] - route[i - 1]) / len;
                for (; carry < len; carry += step) yield return (route[i - 1] + dir * carry, dir);
                carry -= len;
            }
        }

        public static List<Item> Layout(MapPlacements p, Func<float, float, float> height, IReadOnlyList<MapTree> trees, List<Vector2> pois)
        {
            var items = new List<Item>();
            var rng = new System.Random(1954);
            float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            bool Fits(string kind, float x, float z, float r)
            {
                float h = height(x, z);
                if (h < 0.4f || Blocked(x, z, r, p)) return false; // lòng sông, nước
                // Chênh cao lớn = mép hào / vách: vật sẽ treo lơ lửng.
                if (Mathf.Abs(height(x + r, z) - h) > 0.45f || Mathf.Abs(height(x - r, z) - h) > 0.45f
                    || Mathf.Abs(height(x, z + r) - h) > 0.45f || Mathf.Abs(height(x, z - r) - h) > 0.45f) return false;
                if (trees != null)
                    foreach (MapTree t in trees)
                        if (Sq(x - (float)t.X, z - (float)t.Z) < Sq(r * 0.6f + 0.4f)) return false;
                return true;
            }

            // 1) Viền đất hất quanh hố bom gần đường.
            foreach (Crater c in Craters())
            {
                var centre = new Vector2((float)c.X, (float)c.Z);
                if (DistanceToRoutes(centre) > 16f) continue;
                int n = Mathf.RoundToInt((float)c.R * 3f) + 2, placed = 0;
                for (int i = 0; i < n; i++)
                {
                    float a = (i + Range(-0.3f, 0.3f)) * Mathf.PI * 2f / n;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    Vector2 q = centre + dir * ((float)c.R * 1.15f);
                    if (height(q.x, q.y) < 0.4f || Blocked(q.x, q.y, 0.7f, p)) continue;
                    items.Add(new Item("ejecta", q.x, q.y, Mathf.Atan2(-dir.x, dir.y) * Mathf.Rad2Deg, Range(0.85f, 1.25f)));
                    placed++;
                }
                if (placed >= n / 2) pois.Add(centre);
            }

            // 2) Điểm nhấn dọc đường.
            int trench = 0, fort = 0, flag = 0, open = 0;
            float[] offsets = { 5f, 7f, 3.5f, 9f, 11f };
            float[] shifts = { 0f, 4f, -4f };
            foreach (Vector2[] route in Routes)
            {
                int k = 0;
                foreach ((Vector2 pos, Vector2 dir) in Walk(route, Spacing))
                {
                    k++;
                    if (pois.Exists(o => (o - pos).sqrMagnitude < 81f)) continue;
                    var side = new Vector2(-dir.y, dir.x) * ((k & 1) == 0 ? 1f : -1f);
                    bool done = false;
                    foreach (float off in offsets)
                    {
                        foreach (float shift in shifts)
                        {
                            Vector2 q = pos + dir * shift + side * off;
                            if (!Fits("", q.x, q.y, 1f)) continue;
                            float h = height(q.x, q.y);
                            bool nearTrench = false;
                            for (int a = 0; a < 8 && !nearTrench; a++)
                                nearTrench = h - height(q.x + 4f * Mathf.Cos(a * Mathf.PI / 4f), q.y + 4f * Mathf.Sin(a * Mathf.PI / 4f)) > 0.9f;
                            string[] set;
                            if (nearTrench) set = (trench++ & 1) == 0 ? new[] { "wire", "bags" } : new[] { "wire", "shells" };
                            else if (NearBox(q.x, q.y, 6f, p.boxes, true)) set = (fort++ & 1) == 0 ? new[] { "ammo", "shells" } : new[] { "bags", "ammo" };
                            else if (Array.Exists(p.flags, f => Sq(q.x - f.x, q.y - f.z) < Sq(f.r + 30f)))
                                set = (flag++ & 1) == 0 ? new[] { "stretcher", "ammo" } : new[] { "drum", "bags" };
                            else
                            {
                                int v = open++ % 4;
                                set = v == 0 ? new[] { "chute_ground" } : v == 1 ? new[] { "drum", "shells" } : v == 2 ? new[] { "wire", "ejecta" } : new[] { "stretcher", "drum" };
                            }

                            // Dây thép gai chắn ngang hướng tiến quân; vật khác xoay tự do.
                            float across = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                            for (int i = 0; i < set.Length; i++)
                            {
                                Vector2 at = i == 0 ? q : q + side * 1.9f + dir * Range(-1.2f, 1.2f);
                                if (!Fits(set[i], at.x, at.y, Radius(set[i]))) continue;
                                items.Add(new Item(set[i], at.x, at.y, set[i] == "wire" ? across + Range(-12f, 12f) : Range(0f, 360f), Range(0.92f, 1.1f)));
                                done = true;
                            }
                            if (done) { pois.Add(q); break; }
                        }
                        if (done) break;
                    }
                }
            }

            // 3) Dù vướng trên tán cây cạnh đường.
            var chutes = new List<Vector2>();
            if (trees != null)
                foreach (MapTree t in trees)
                {
                    if (chutes.Count >= MaxTreeChutes) break;
                    var at = new Vector2((float)t.X, (float)t.Z);
                    if (t.Kind != "broadleaf" || t.Height < 9 || DistanceToRoutes(at) > 14f || Blocked(at.x, at.y, Radius("chute_tree"), p)) continue;
                    if (chutes.Exists(o => (o - at).sqrMagnitude < 60f * 60f)) continue;
                    chutes.Add(at);
                    items.Add(new Item("chute_tree", at.x, at.y, Range(0f, 360f), 1f, (float)t.Height + 0.3f));
                }
            return items;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>Vai trò lính, suy từ nhóm súng chính (Assets/Data/Tables/weapons.json "class"; classes.json có 4 lớp).</summary>
    public enum SoldierRole
    {
        Assault = 0,
        Support = 1,
        Recon = 2,
        Engineer = 3,
    }

    /// <summary>
    /// Ô trong atlas trang bị 4×4 (1024², mỗi ô 256 px; ô 0 ở góc dưới trái, đếm theo hàng từ dưới lên).
    /// Phải khớp SoldierLookBake (Editor/Shots/Soldier) khi tô texture.
    /// </summary>
    public static class GearTile
    {
        public const int Grid = 4;
        public const int Camo = 0;
        public const int Nylon = 1;
        public const int Polymer = 2;
        public const int Metal = 3;
        public const int Boot = 4;
        public const int Team = 5;
        public const int Lens = 6;
        public const int Strap = 7;
        public const int Knee = 8;
        public const int Radio = 9;
        public const int Skin = 10; // cẳng tay trần của biến thể xắn tay áo
        public const int Count = 11;

        /// <summary>Vùng UV của ô (đã chừa lề 3% để mipmap không lem sang ô bên).</summary>
        public static Rect Rect(int tile)
        {
            const float s = 1f / Grid;
            const float pad = 0.03f * s;
            int cx = tile % Grid, cy = tile / Grid;
            return new Rect(cx * s + pad, cy * s + pad, s - 2f * pad, s - 2f * pad);
        }
    }

    /// <summary>
    /// Dựng lưới trang bị chiến thuật bằng thủ tục: mỗi món là một mặt tham số (hộp bo, vỏ mũ, vòng quanh chi, dây) gắn cứng
    /// (trọng số 1) vào một xương của SoldierRig. Toạ độ là không gian gốc lính ở tư thế nghỉ (Unity: +x phải, +y lên, +z trước),
    /// số đo lấy từ soldier.glb (vải áo, đầu, chi). Một submesh, một vật liệu atlas → +1 draw call mỗi lính.
    /// </summary>
    public sealed class GearMeshBuilder
    {
        private readonly List<Vector3> _v = new List<Vector3>(4096);
        private readonly List<Vector3> _n = new List<Vector3>(4096);
        private readonly List<Vector2> _uv = new List<Vector2>(4096);
        private readonly List<BoneWeight> _bw = new List<BoneWeight>(4096);
        private readonly List<int> _t = new List<int>(16384);
        private int _bone;
        private Rect _tile;
        private readonly HashSet<int> _usedBones = new HashSet<int>();

        /// <summary>Số món (mặt tham số) đã thêm theo từng xương (chỉ số SoldierRig).</summary>
        public readonly Dictionary<int, int> PiecesPerBone = new Dictionary<int, int>();

        public int TriangleCount => _t.Count / 3;
        public int VertexCount => _v.Count;

        /// <summary>Chọn xương (chỉ số SoldierRig.BoneNames) và ô atlas cho các món kế tiếp.</summary>
        public GearMeshBuilder Use(int bone, int tile)
        {
            _bone = bone;
            _tile = GearTile.Rect(tile);
            return this;
        }

        /// <summary>
        /// Lưới (nu × nv ô) của mặt tham số f(u, v), u, v ∈ [0, 1]. Pháp tuyến lấy từ sai phân, quay ra xa điểm tham chiếu
        /// refF(u, v) (sign = -1: quay vào trong, cho mặt trong vỏ mũ).
        /// </summary>
        public void Grid(int nu, int nv, Func<float, float, Vector3> f, Func<float, float, Vector3> refF, float sign = 1f)
        {
            int b = _v.Count;
            const float e = 1e-3f;
            float orient = 0f;
            for (int j = 0; j <= nv; j++)
            {
                for (int i = 0; i <= nu; i++)
                {
                    float u = (float)i / nu, v = (float)j / nv;
                    Vector3 p = f(u, v);
                    Vector3 du = f(Mathf.Min(1f, u + e), v) - f(Mathf.Max(0f, u - e), v);
                    Vector3 dv = f(u, Mathf.Min(1f, v + e)) - f(u, Mathf.Max(0f, v - e));
                    // Sai phân rất nhỏ (~1e-4 m) → tích có hướng ~1e-8: Vector3.Normalize trả 0 dưới 1e-5, nên tự chia.
                    Vector3 n = Vector3.Cross(du * 1000f, dv * 1000f);
                    Vector3 outward = (p - refF(u, v)) * sign;
                    if (n.sqrMagnitude < 1e-12f) n = outward;
                    float len = n.magnitude;
                    n = len > 0f ? n / len : Vector3.up;
                    orient += Vector3.Dot(n, outward);
                    _v.Add(p);
                    _n.Add(n);
                    _uv.Add(new Vector2(_tile.x + u * _tile.width, _tile.y + v * _tile.height));
                    _bw.Add(new BoneWeight { boneIndex0 = _bone, weight0 = 1f });
                }
            }
            bool flip = orient < 0f;
            if (flip)
            {
                for (int k = b; k < _n.Count; k++) _n[k] = -_n[k];
            }
            int row = nu + 1;
            for (int j = 0; j < nv; j++)
            {
                for (int i = 0; i < nu; i++)
                {
                    int a = b + j * row + i, c1 = a + 1, c2 = a + 1 + row, c3 = a + row;
                    if (!flip)
                    {
                        _t.Add(a); _t.Add(c1); _t.Add(c2);
                        _t.Add(a); _t.Add(c2); _t.Add(c3);
                    }
                    else
                    {
                        _t.Add(a); _t.Add(c2); _t.Add(c1);
                        _t.Add(a); _t.Add(c3); _t.Add(c2);
                    }
                }
            }
            _usedBones.Add(_bone);
            PiecesPerBone.TryGetValue(_bone, out int cnt);
            PiecesPerBone[_bone] = cnt + 1;
        }

        private static float SPow(float x, float p) => Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), p);

        /// <summary>Hộp bo tròn (siêu elip): e ≈ 0,25 vuông vức, 1 là elip. rot quay quanh tâm.</summary>
        public void Box(Vector3 c, Vector3 half, float e = 0.3f, int nu = 12, int nv = 6, Quaternion? rot = null)
        {
            Quaternion q = rot ?? Quaternion.identity;
            Grid(nu, nv, (u, v) =>
            {
                float phi = -Mathf.PI + 2f * Mathf.PI * u;
                float th = -0.5f * Mathf.PI + Mathf.PI * v;
                float ct = SPow(Mathf.Cos(th), e), st = SPow(Mathf.Sin(th), e);
                var p = new Vector3(half.x * ct * SPow(Mathf.Cos(phi), e), half.y * st, half.z * ct * SPow(Mathf.Sin(phi), e));
                return c + q * p;
            }, (u, v) => c);
        }

        /// <summary>
        /// Vòng quanh trục đứng (thắt lưng, băng tay, cổ giày, dây đệm gối): tâm c, bán trục rx/rz,
        /// profile = (độ dày thêm ra ngoài, y) theo thứ tự từ mép dưới trong → ngoài → mép trên trong.
        /// </summary>
        public void Ring(Vector3 c, float rx, float rz, Vector2[] profile, int seg = 16)
        {
            int n = profile.Length - 1;
            Grid(seg, n, (u, v) =>
            {
                float phi = 2f * Mathf.PI * u;
                float fi = v * n;
                int k = Mathf.Min(n - 1, (int)fi);
                Vector2 pr = Vector2.Lerp(profile[k], profile[k + 1], fi - k);
                return new Vector3(c.x + (rx + pr.x) * Mathf.Sin(phi), pr.y, c.z + (rz + pr.x) * Mathf.Cos(phi));
            }, (u, v) =>
            {
                float fi = v * n;
                int k = Mathf.Min(n - 1, (int)fi);
                return new Vector3(c.x, Mathf.Lerp(profile[k].y, profile[k + 1].y, fi - k), c.z);
            });
        }

        /// <summary>Dây dẹt (rộng w, dày t) chạy theo đường gấp khúc pts, mặt rộng quay theo hướng hướng tâm từ điểm hub.</summary>
        public void Strap(Vector3[] pts, Vector3 hub, float w, float t)
        {
            int segs = pts.Length - 1;
            Vector3 Path(float u, out Vector3 tan)
            {
                float fi = u * segs;
                int k = Mathf.Min(segs - 1, (int)fi);
                tan = (pts[k + 1] - pts[k]).normalized;
                return Vector3.Lerp(pts[k], pts[k + 1], fi - k);
            }
            Vector2[] cs = { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f), new Vector2(-1f, -1f) };
            Grid(segs, 4, (u, v) =>
            {
                Vector3 p = Path(u, out Vector3 tan);
                Vector3 up = Vector3.ProjectOnPlane(p - hub, tan).normalized;
                Vector3 side = Vector3.Cross(up, tan).normalized;
                float fi = v * 4f;
                int k = Mathf.Min(3, (int)fi);
                Vector2 q = Vector2.Lerp(cs[k], cs[k + 1], fi - k);
                return p + side * (q.x * 0.5f * w) + up * (q.y * 0.5f * t);
            }, (u, v) => Path(u, out _));
        }

        /// <summary>Phần vỏ elipxoit (tâm c, bán kính r, nhân scale) giữa phi0..phi1 (0 = trước, +z) và hai đường cao yLo(phi)..yHi(phi).</summary>
        public void Shell(Vector3 c, Vector3 r, float scale, float phi0, float phi1, Func<float, float> yLo, Func<float, float> yHi,
            int nu, int nv, float sign = 1f)
        {
            Grid(nu, nv, (u, v) => ShellPoint(c, r, scale, Mathf.Lerp(phi0, phi1, u), Mathf.Lerp(yLo(Mathf.Lerp(phi0, phi1, u)), yHi(Mathf.Lerp(phi0, phi1, u)), v)),
                (u, v) => c, sign);
        }

        public static Vector3 ShellPoint(Vector3 c, Vector3 r, float scale, float phi, float y)
        {
            float el = Mathf.Asin(Mathf.Clamp((y - c.y) / r.y, -1f, 1f));
            float ce = Mathf.Cos(el);
            return c + scale * new Vector3(r.x * ce * Mathf.Sin(phi), r.y * Mathf.Sin(el), r.z * ce * Mathf.Cos(phi));
        }

        /// <summary>Lưới Unity: một submesh, trọng số cứng, bindposes do người gọi cấp (theo thứ tự SoldierRig).</summary>
        public Mesh ToMesh(string name, Matrix4x4[] bindposes)
        {
            var m = new Mesh { name = name };
            if (_v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(_v);
            m.SetNormals(_n);
            m.SetUVs(0, _uv);
            m.boneWeights = _bw.ToArray();
            m.bindposes = bindposes;
            m.SetTriangles(_t, 0);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }
    }

    /// <summary>
    /// Bố cục trang bị theo vai trò. Số đo (m, không gian gốc lính) đo từ soldier.glb: thân áo x ±0,193, z −0,125..0,187 ở
    /// y 1,0–1,3; đầu (tóc) x ±0,09, z −0,051..0,168, đỉnh 1,763; cằm y≈1,50; tai (±0,085, 1,61, 0,04); cánh tay trên tâm
    /// (±0,185, 1,30, 0,012) bán trục 0,068/0,083; ống chân tâm (±0,118, y, −0,012) bán trục 0,057/0,069; giày x ±0,054 quanh
    /// ±0,112, z −0,077..0,223.
    /// </summary>
    public static class SoldierGearLayout
    {
        // Chỉ số xương theo SoldierRig.BoneNames.
        public const int Hips = 1, Torso = 2, Head = 3, ShinL = 5, FootL = 6, ShinR = 8, FootR = 9, UpperL = 10, ForeL = 11, UpperR = 13, ForeR = 14;

        /// <summary>Tâm hướng mặt dây: dây trên thân quay mặt rộng ra xa tâm ngực, dây cằm ra xa tâm đầu.</summary>
        private static readonly Vector3 ChestHub = new Vector3(0f, 1.22f, 0.03f);
        private static readonly Vector3 HeadHub = new Vector3(0f, 1.62f, 0.04f);

        /// <summary>Tâm và bán kính vỏ mũ (kiểu MICH): đỉnh y = 1,785, trước tóc ≥ 1,5 cm, sau gáy 3,4 cm.</summary>
        public static readonly Vector3 HelmetCenter = new Vector3(0f, 1.655f, 0.055f);
        public static readonly Vector3 HelmetRadius = new Vector3(0.126f, 0.13f, 0.143f);

        /// <summary>Mép mũ: trước 1,69 (trên lông mày 1,65), hai bên 1,612 (trên tai), sau 1,63.</summary>
        public static float BrimY(float phi)
        {
            float a = Mathf.Abs(phi) / Mathf.PI;
            return 1.690f + (1.612f - 1.690f) * Smooth(0.20f, 0.42f, a) + (1.630f - 1.612f) * Smooth(0.65f, 0.95f, a);
        }

        private static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Số biến thể mỗi phe: xắn tay áo, khăn, kính.</summary>
        public const int Variants = 3;

        /// <summary>Tên các món (để kiểm thử và snippet trận thật đếm đủ món): chung, riêng từng phe, theo biến thể.</summary>
        public static readonly string[] CommonItems =
        {
            "helmet", "helmet_band", "shoulder_straps", "radio", "antenna", "pack", "team_panel", "sling", "belt", "buckle",
            "belt_pouches", "armbands", "kneepads", "boot_shafts",
        };

        // Phe Xanh: mũ vành phẳng + giáp cao (vuông, rộng ở vai). Phe Đỏ: mũ trùm vải + túi đạn trước bụng (hình chuông).
        public static readonly string[] BlueItems =
        {
            "flat_brim", "goggles", "chinstrap", "earcups", "rails", "plate_front", "plate_back", "cummerbund", "admin_pouch",
            "high_collar", "shoulder_guards",
        };

        public static readonly string[] RedItems = { "cloth_hood", "chest_rig", "belly_pouches" };

        public static readonly string[] VariantItems = { "rolled_sleeves", "scarf", "glasses" };

        public static void Build(GearMeshBuilder g, SoldierRole role, List<string> items, bool red = false, int variant = 0)
        {
            items?.AddRange(CommonItems);
            items?.AddRange(red ? RedItems : BlueItems);
            items?.Add(VariantItems[variant]);
            BuildHelmet(g, red);
            BuildCarrier(g, role, items, red);
            BuildBelt(g, role, items);
            BuildLimbs(g);
            BuildVariant(g, variant);
        }

        private static void BuildHelmet(GearMeshBuilder g, bool red)
        {
            Vector3 c = HelmetCenter, r = HelmetRadius;
            float top = c.y + r.y;
            Func<float, float> brim = BrimY;
            Func<float, float> topF = _ => top;
            // Vỏ ngoài phủ vải camo, mặt trong (thu 7%) và gờ mép nối hai lớp.
            g.Use(Head, GearTile.Camo).Shell(c, r, 1f, -Mathf.PI, Mathf.PI, brim, topF, 28, 9);
            g.Use(Head, GearTile.Polymer).Shell(c, r, 0.93f, -Mathf.PI, Mathf.PI, brim, topF, 16, 4, -1f);
            g.Grid(28, 1, (u, v) =>
            {
                float phi = Mathf.Lerp(-Mathf.PI, Mathf.PI, u);
                return Vector3.Lerp(GearMeshBuilder.ShellPoint(c, r, 1.012f, phi, BrimY(phi)), GearMeshBuilder.ShellPoint(c, r, 0.93f, phi, BrimY(phi) + 0.004f), v);
            }, (u, v) => c + Vector3.up * 0.3f);
            // Băng màu phe quanh hai bên và sau mũ (phía trước để chỗ cho kính).
            g.Use(Head, GearTile.Team).Shell(c, r, 1.03f, 0.95f, 2f * Mathf.PI - 0.95f, p => BrimY(p) + 0.010f, p => BrimY(p) + 0.034f, 14, 1);
            if (red)
            {
                BuildHood(g);
                return;
            }
            // Vành phẳng quanh mũ, chìa 5,5 cm: dáng nhận diện của phe Xanh.
            g.Use(Head, GearTile.Camo).Ring(c, 0.118f, 0.134f, new[]
            {
                new Vector2(-0.004f, 1.692f), new Vector2(0.055f, 1.692f), new Vector2(0.055f, 1.702f), new Vector2(-0.004f, 1.702f),
            }, 28);
            // Ray ARC hai bên mũ.
            g.Use(Head, GearTile.Metal).Shell(c, r, 1.035f, 1.25f, 2.15f, _ => 1.648f, _ => 1.668f, 5, 1);
            g.Shell(c, r, 1.035f, -2.15f, -1.25f, _ => 1.648f, _ => 1.668f, 5, 1);
            // Dây kính quanh mũ, khung kính và hai mắt kính trên trán mũ.
            g.Use(Head, GearTile.Strap).Shell(c, r, 1.022f, -Mathf.PI, Mathf.PI, _ => 1.722f, _ => 1.740f, 20, 1);
            g.Use(Head, GearTile.Polymer).Shell(c, r, 1.045f, -0.78f, 0.78f, _ => 1.716f, _ => 1.758f, 16, 2);
            g.Use(Head, GearTile.Lens).Shell(c, r, 1.062f, -0.62f, -0.05f, _ => 1.722f, _ => 1.752f, 7, 1);
            g.Shell(c, r, 1.062f, 0.05f, 0.62f, _ => 1.722f, _ => 1.752f, 7, 1);
            // Chụp tai (tai nghe chiến thuật) dưới mép mũ.
            g.Use(Head, GearTile.Polymer).Box(new Vector3(0.100f, 1.598f, 0.040f), new Vector3(0.026f, 0.042f, 0.036f), 0.6f, 10, 6);
            g.Box(new Vector3(-0.100f, 1.598f, 0.040f), new Vector3(0.026f, 0.042f, 0.036f), 0.6f, 10, 6);
            // Dây cằm: từ chụp tai vòng xuống dưới cằm.
            Vector3[] chinR = { new Vector3(0.106f, 1.590f, 0.060f), new Vector3(0.074f, 1.532f, 0.104f), new Vector3(0.040f, 1.496f, 0.140f), new Vector3(0f, 1.488f, 0.150f) };
            Vector3[] chinL = Array.ConvertAll(chinR, p => new Vector3(-p.x, p.y, p.z));
            g.Use(Head, GearTile.Strap).Strap(chinR, HeadHub, 0.014f, 0.004f);
            g.Strap(chinL, HeadHub, 0.014f, 0.004f);
        }

        /// <summary>Vải trùm từ mép mũ xuống cổ, hở mặt; hai lớp để không nhìn xuyên từ trong.</summary>
        private static void BuildHood(GearMeshBuilder g)
        {
            const float open = 0.85f;
            Vector3 Drape(float u, float v, float inset)
            {
                float phi = Mathf.Lerp(open, 2f * Mathf.PI - open, u);
                float wave = 1f + 0.05f * Mathf.Sin(9f * phi);
                var low = new Vector3((0.142f - inset) * wave * Mathf.Sin(phi), 1.470f, 0.030f + (0.146f - inset) * wave * Mathf.Cos(phi));
                Vector3 high = GearMeshBuilder.ShellPoint(HelmetCenter, HelmetRadius, 1.035f - inset * 3f, phi, BrimY(phi) + 0.012f);
                return Vector3.Lerp(low, high, v) + new Vector3(Mathf.Sin(phi), 0f, Mathf.Cos(phi)) * (0.012f * Mathf.Sin(Mathf.PI * v));
            }
            Vector3 Axis(float u, float v) => new Vector3(0f, Mathf.Lerp(1.47f, 1.65f, v), 0.040f);
            g.Use(Head, GearTile.Camo).Grid(24, 4, (u, v) => Drape(u, v, 0f), Axis);
            g.Grid(24, 4, (u, v) => Drape(u, v, 0.006f), Axis, -1f);
        }

        private static void BuildCarrier(GearMeshBuilder g, SoldierRole role, List<string> items, bool red)
        {
            if (red)
            {
                // Dây đeo ngực mảnh + đai bụng: ngực để lộ áo sáng, khối lượng dồn xuống trước bụng.
                g.Use(Torso, GearTile.Nylon).Ring(new Vector3(0f, 0f, 0.030f), 0.197f, 0.162f, new[]
                {
                    new Vector2(-0.004f, 1.020f), new Vector2(0.012f, 1.022f), new Vector2(0.012f, 1.098f), new Vector2(-0.004f, 1.100f),
                }, 18);
                for (int s = -1; s <= 1; s += 2)
                {
                    float x = 0.112f * s;
                    g.Strap(new[]
                    {
                        new Vector3(x, 1.095f, 0.202f), new Vector3(x, 1.300f, 0.192f), new Vector3(x, 1.440f, 0.150f),
                        new Vector3(x, 1.507f, 0.010f), new Vector3(x, 1.430f, -0.135f), new Vector3(x, 1.095f, -0.140f),
                    }, ChestHub, 0.040f, 0.010f);
                }
                // Hai túi hông trước.
                for (int k = -1; k <= 1; k += 2)
                    g.Box(new Vector3(0.158f * k, 1.050f, 0.178f), new Vector3(0.036f, 0.056f, 0.032f), 0.4f, 10, 5);
            }
            else
            {
                // Tấm trước/sau cao và đai hông (cummerbund) bằng vải nylon màu phe.
                g.Use(Torso, GearTile.Nylon).Box(new Vector3(0f, 1.268f, 0.207f), new Vector3(0.155f, 0.165f, 0.026f), 0.28f);
                g.Box(new Vector3(0f, 1.265f, -0.157f), new Vector3(0.155f, 0.178f, 0.026f), 0.28f);
                g.Box(new Vector3(0.202f, 1.120f, 0.030f), new Vector3(0.013f, 0.075f, 0.150f), 0.3f, 10, 4);
                g.Box(new Vector3(-0.202f, 1.120f, 0.030f), new Vector3(0.013f, 0.075f, 0.150f), 0.3f, 10, 4);
                // Quai vai trước → đỉnh vai → sau.
                for (int s = -1; s <= 1; s += 2)
                {
                    float x = 0.112f * s;
                    g.Strap(new[]
                    {
                        new Vector3(x, 1.420f, 0.212f), new Vector3(x, 1.478f, 0.120f), new Vector3(x, 1.509f, 0.010f),
                        new Vector3(x, 1.482f, -0.095f), new Vector3(x, 1.425f, -0.170f),
                    }, ChestHub, 0.066f, 0.018f);
                    // Ốp vai trên bắp tay: vai rộng, vuông.
                    g.Use(s < 0 ? UpperL : UpperR, GearTile.Nylon).Box(new Vector3(0.218f * s, 1.412f, 0.012f), new Vector3(0.048f, 0.058f, 0.090f), 0.45f, 12, 6);
                    g.Use(Torso, GearTile.Nylon);
                }
                // Cổ giáp cao: thấp trước cằm, cao hai bên và gáy.
                Vector3 Collar(float u, float v, float r)
                {
                    float phi = -Mathf.PI + 2f * Mathf.PI * u;
                    float top = Mathf.Lerp(1.478f, 1.552f, Smooth(0.15f, 0.55f, Mathf.Abs(phi) / Mathf.PI));
                    float rr = r + 0.014f * (1f - v);
                    return new Vector3(rr * Mathf.Sin(phi), Mathf.Lerp(1.440f, top, v), 0.030f + rr * Mathf.Cos(phi));
                }
                Vector3 Neck(float u, float v) => new Vector3(0f, Mathf.Lerp(1.44f, 1.52f, v), 0.030f);
                g.Grid(24, 2, (u, v) => Collar(u, v, 0.108f), Neck);
                g.Grid(24, 2, (u, v) => Collar(u, v, 0.098f), Neck, -1f);
                // Túi hành chính phía trên túi đạn.
                g.Box(new Vector3(0f, 1.350f, 0.240f), new Vector3(0.110f, 0.040f, 0.013f), 0.3f, 10, 4);
            }

            // Túi đạn theo vai trò: phe Xanh gắn trên tấm ngực, phe Đỏ thấp xuống trước bụng.
            float py = red ? -0.115f : 0f, pz = red ? -0.030f : 0f;
            switch (role)
            {
                case SoldierRole.Support:
                    // 2 túi hộp đạn liên thanh to.
                    items?.Add("ammo_box_pouches");
                    for (int k = -1; k <= 1; k += 2)
                    {
                        g.Use(Torso, GearTile.Nylon).Box(new Vector3(0.068f * k, 1.170f + py, 0.262f + pz), new Vector3(0.062f, 0.068f, 0.040f), 0.3f);
                        g.Use(Torso, GearTile.Strap).Box(new Vector3(0.068f * k, 1.236f + py, 0.262f + pz), new Vector3(0.058f, 0.006f, 0.036f), 0.4f, 8, 2);
                    }
                    break;
                case SoldierRole.Recon:
                    // 2 túi băng đạn tỉa nhỏ + túi ống nhòm.
                    items?.Add("rifle_mags_2");
                    items?.Add("binocular_pouch");
                    for (int k = -1; k <= 1; k += 2)
                    {
                        g.Use(Torso, GearTile.Nylon).Box(new Vector3(0.090f * k, 1.185f + py, 0.248f + pz), new Vector3(0.034f, 0.050f, 0.022f), 0.35f);
                        g.Use(Torso, GearTile.Polymer).Box(new Vector3(0.090f * k, 1.240f + py, 0.246f + pz), new Vector3(0.024f, 0.012f, 0.012f), 0.4f, 8, 3);
                    }
                    g.Use(Torso, GearTile.Nylon).Box(new Vector3(0f, 1.175f + py, 0.252f + pz), new Vector3(0.042f, 0.055f, 0.030f), 0.35f);
                    break;
                default:
                    // 3 túi băng đạn trường (Assault, Engineer), đầu băng nhựa lộ ra.
                    items?.Add("rifle_mags_3");
                    for (int k = -1; k <= 1; k++)
                    {
                        g.Use(Torso, GearTile.Nylon).Box(new Vector3(0.080f * k, 1.175f + py, 0.250f + pz), new Vector3(0.036f, 0.060f, 0.024f), 0.35f);
                        g.Use(Torso, GearTile.Polymer).Box(new Vector3(0.080f * k, 1.243f + py, 0.248f + pz), new Vector3(0.027f, 0.014f, 0.013f), 0.4f, 8, 3);
                    }
                    break;
            }

            // Bộ đàm bên trái sau lưng + ăng-ten kim loại.
            g.Use(Torso, GearTile.Radio).Box(new Vector3(-0.132f, 1.300f, -0.206f + (red ? 0.035f : 0f)), new Vector3(0.034f, 0.070f, 0.022f), 0.3f, 10, 4);
            float az = red ? 0.022f : 0f;
            g.Use(Torso, GearTile.Metal).Strap(new[] { new Vector3(-0.140f, 1.370f, -0.210f + az), new Vector3(-0.146f, 1.500f, -0.218f + az), new Vector3(-0.152f, 1.640f, -0.228f + az) },
                new Vector3(0f, 1.5f, 0f), 0.007f, 0.007f);

            // Balo nhỏ / túi nước sau lưng (Support/Engineer to hơn), tấm màu phe trên balo.
            bool big = role == SoldierRole.Support || role == SoldierRole.Engineer;
            float packHz = big ? 0.055f : 0.036f;
            Vector3 packC = new Vector3(0.040f, big ? 1.200f : 1.215f, -0.183f - packHz + (red ? 0.035f : 0f));
            g.Use(Torso, GearTile.Nylon).Box(packC, new Vector3(0.096f, big ? 0.175f : 0.150f, packHz), 0.3f);
            if (big)
            {
                items?.Add("big_pack");
                g.Use(Torso, GearTile.Strap).Box(packC + new Vector3(0f, -0.185f, -0.005f), new Vector3(0.090f, 0.030f, 0.030f), 0.9f, 10, 4);
            }
            // Miếng vá phe: tấm phẳng nổi 3 mm trên mặt balo.
            float patchZ = packC.z - packHz - 0.003f;
            g.Use(Torso, GearTile.Team).Grid(1, 1, (u, v) => new Vector3(packC.x + 0.060f * (u - 0.5f), packC.y + 0.06f + 0.038f * (v - 0.5f), patchZ),
                (u, v) => new Vector3(packC.x, packC.y, packC.z));

            // Dây đeo súng hai điểm: qua vai trái, chéo lưng áp tấm sau (luồn dưới balo) rồi giắt vào thắt lưng phải.
            float sf = red ? -0.045f : 0f, sb = red ? 0.032f : 0f;
            g.Use(Torso, GearTile.Strap).Strap(new[]
            {
                new Vector3(-0.150f, 1.400f, 0.235f + sf), new Vector3(-0.148f, 1.500f, 0.040f), new Vector3(-0.140f, 1.420f, -0.166f + sb),
                new Vector3(-0.050f, 1.300f, -0.187f + sb), new Vector3(0.110f, 1.100f, -0.187f + sb), new Vector3(0.140f, 0.985f, -0.125f),
            }, ChestHub, 0.030f, 0.006f);
        }

        /// <summary>Biến thể trong phe, chọn theo người chơi (SoldierGear.VariantFor).</summary>
        private static void BuildVariant(GearMeshBuilder g, int variant)
        {
            if (variant == 0)
            {
                // Xắn tay áo: ống da trùm cẳng tay áo + cuộn vải dưới khuỷu (số đo cẳng tay: x ±0,20, z −0,05..0,09).
                for (int s = -1; s <= 1; s += 2)
                {
                    var c = new Vector3(0.201f * s, 0f, 0.022f);
                    g.Use(s < 0 ? ForeL : ForeR, GearTile.Skin).Ring(c, 0.049f, 0.072f, new[]
                    {
                        new Vector2(-0.004f, 0.898f), new Vector2(0f, 0.920f), new Vector2(0.002f, 1.000f), new Vector2(0.002f, 1.075f),
                    }, 14);
                    g.Use(s < 0 ? ForeL : ForeR, GearTile.Camo).Ring(c, 0.050f, 0.073f, new[]
                    {
                        new Vector2(-0.004f, 1.062f), new Vector2(0.014f, 1.078f), new Vector2(0.014f, 1.118f), new Vector2(-0.004f, 1.132f),
                    }, 14);
                }
            }
            else if (variant == 1)
            {
                // Khăn quấn cổ + mảnh tam giác trước ngực, màu phụ của phe.
                g.Use(Torso, GearTile.Knee).Grid(24, 4, (u, v) =>
                {
                    float phi = 2f * Mathf.PI * u;
                    float r = 0.102f + 0.022f * Mathf.Sin(Mathf.PI * v) + 0.004f * Mathf.Sin(7f * phi + 9f * v);
                    return new Vector3(r * Mathf.Sin(phi), Mathf.Lerp(1.432f, 1.512f, v), 0.040f + r * Mathf.Cos(phi));
                }, (u, v) => new Vector3(0f, Mathf.Lerp(1.432f, 1.512f, v), 0.040f));
                g.Box(new Vector3(0f, 1.420f, 0.158f), new Vector3(0.060f, 0.040f, 0.012f), 0.9f, 10, 6);
            }
            else
            {
                // Kính đạn đạo đeo trước mắt.
                g.Use(Head, GearTile.Lens).Strap(new[]
                {
                    new Vector3(-0.092f, 1.640f, 0.070f), new Vector3(-0.070f, 1.638f, 0.152f), new Vector3(0f, 1.642f, 0.176f),
                    new Vector3(0.070f, 1.638f, 0.152f), new Vector3(0.092f, 1.640f, 0.070f),
                }, HeadHub, 0.028f, 0.004f);
            }
        }

        private static void BuildBelt(GearMeshBuilder g, SoldierRole role, List<string> items)
        {
            // Thắt lưng chiến đấu dày quanh hông (vải áo x ±0,195, z −0,122..0,173 ở y 0,98).
            var c = new Vector3(0f, 0f, 0.026f);
            g.Use(Hips, GearTile.Nylon).Ring(c, 0.198f, 0.150f, new[]
            {
                new Vector2(-0.004f, 0.935f), new Vector2(0.016f, 0.935f), new Vector2(0.018f, 0.962f), new Vector2(0.016f, 0.990f), new Vector2(-0.004f, 0.990f),
            }, 18);
            g.Use(Hips, GearTile.Metal).Box(new Vector3(0f, 0.962f, 0.194f), new Vector3(0.030f, 0.022f, 0.008f), 0.3f, 8, 3);
            // Túi thắt lưng: túi đổ băng (trái sau), túi cứu thương (phải sau), túi sau lưng.
            g.Use(Hips, GearTile.Nylon).Box(new Vector3(-0.150f, 0.930f, -0.118f), new Vector3(0.044f, 0.050f, 0.030f), 0.35f, 10, 5);
            g.Box(new Vector3(0.155f, 0.935f, -0.112f), new Vector3(0.040f, 0.045f, 0.030f), 0.35f, 10, 5);
            g.Box(new Vector3(0f, 0.940f, -0.150f), new Vector3(0.060f, 0.040f, 0.024f), 0.35f, 10, 5);
            if (role == SoldierRole.Engineer || role == SoldierRole.Support)
            {
                items?.Add("tool_pouch");
                g.Box(new Vector3(-0.205f, 0.920f, 0.040f), new Vector3(0.022f, 0.060f, 0.040f), 0.35f, 8, 5);
            }
        }

        // Tiết diện ống quần phải (đo từ soldier.glb): y, tâm x, bán trục x, tâm z, bán trục z. Bên trái lấy đối xứng.
        private static readonly float[,] LegSection =
        {
            { 0.08f, 0.108f, 0.052f, -0.004f, 0.069f }, { 0.12f, 0.108f, 0.056f, -0.002f, 0.076f }, { 0.18f, 0.111f, 0.061f, -0.008f, 0.077f },
            { 0.24f, 0.113f, 0.062f, -0.014f, 0.074f }, { 0.36f, 0.116f, 0.066f, -0.025f, 0.074f }, { 0.42f, 0.117f, 0.063f, -0.022f, 0.075f },
            { 0.48f, 0.109f, 0.064f, -0.012f, 0.074f }, { 0.54f, 0.101f, 0.070f, -0.001f, 0.075f },
        };

        private static float LegAt(float y, int column)
        {
            int last = LegSection.GetLength(0) - 1, k = 0;
            while (k < last - 1 && y > LegSection[k + 1, 0]) k++;
            return Mathf.Lerp(LegSection[k, column], LegSection[k + 1, column], (y - LegSection[k, 0]) / (LegSection[k + 1, 0] - LegSection[k, 0]));
        }

        private static Vector3 LegCenter(float side, float y) => new Vector3(side * LegAt(y, 1), y, LegAt(y, 3));

        /// <summary>Điểm trên ống quần ở cao độ y, góc phi (0 = trước), cách mặt vải off mét.</summary>
        private static Vector3 LegPoint(float side, float y, float phi, float off) =>
            LegCenter(side, y) + new Vector3((LegAt(y, 2) + off) * Mathf.Sin(phi), 0f, (LegAt(y, 4) + off) * Mathf.Cos(phi));

        private static void LegLoft(GearMeshBuilder g, float side, int seg, params (float y, float off)[] p)
        {
            int n = p.Length - 1;
            (float y, float off) At(float v)
            {
                float fi = v * n;
                int k = Mathf.Min(n - 1, (int)fi);
                return (Mathf.Lerp(p[k].y, p[k + 1].y, fi - k), Mathf.Lerp(p[k].off, p[k + 1].off, fi - k));
            }
            g.Grid(seg, n, (u, v) => LegPoint(side, At(v).y, 2f * Mathf.PI * u, At(v).off), (u, v) => LegCenter(side, At(v).y));
        }

        private static void BuildLimbs(GearMeshBuilder g)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                // s = -1: trái (x âm trong Unity), s = +1: phải.
                int upper = s < 0 ? UpperL : UpperR;
                int shin = s < 0 ? ShinL : ShinR;
                // Băng tay màu phe ở cánh tay trên.
                g.Use(upper, GearTile.Team).Ring(new Vector3(0.185f * s, 0f, 0.012f), 0.070f, 0.086f, new[]
                {
                    new Vector2(-0.002f, 1.268f), new Vector2(0.006f, 1.270f), new Vector2(0.006f, 1.318f), new Vector2(-0.002f, 1.320f),
                }, 14);
                // Đệm gối: vỏ cứng cong theo ống chân (mép sát vải, giữa gồ 1,3 cm), dưới khớp gối nên đi theo xương chân khi gập.
                g.Use(shin, GearTile.Knee).Grid(10, 6, (u, v) =>
                {
                    float edge = Mathf.Min(1f, 4f * Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v)));
                    return LegPoint(s, Mathf.Lerp(0.418f, 0.508f, v), Mathf.Lerp(-1.05f, 1.05f, u), -0.002f + 0.015f * edge);
                }, (u, v) => LegCenter(s, Mathf.Lerp(0.418f, 0.508f, v)));
                g.Use(shin, GearTile.Strap);
                LegLoft(g, s, 14, (0.432f, -0.001f), (0.435f, 0.004f), (0.455f, 0.004f), (0.458f, -0.001f));
                // Cổ bốt ôm sát ống quần, ống quần bo chùm lên miệng bốt, ba nút dây ở mặt trước.
                g.Use(shin, GearTile.Boot);
                LegLoft(g, s, 14, (0.078f, -0.002f), (0.088f, 0.004f), (0.120f, 0.003f), (0.160f, 0.003f), (0.195f, 0.005f), (0.197f, -0.002f));
                g.Use(shin, GearTile.Camo);
                LegLoft(g, s, 14, (0.186f, -0.001f), (0.200f, 0.011f), (0.222f, 0.010f), (0.248f, -0.003f));
                g.Use(shin, GearTile.Strap);
                for (int k = 0; k < 3; k++)
                {
                    float y = 0.108f + 0.030f * k;
                    g.Box(LegPoint(s, y, 0f, 0.004f), new Vector3(0.024f, 0.004f, 0.004f), 0.5f, 6, 2);
                }
            }
        }
    }
}

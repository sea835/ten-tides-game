using System;
using System.Collections.Generic;
using TenTides.Map.Airfield;
using UnityEngine;
using Random = System.Random;

namespace TenTides.Map.Harbour
{
    /// <summary>
    /// Sân bê tông cũ của bến: đất vẽ theo độ cao nên không tự có bê tông, cần một tấm phẳng (không va chạm) ngay trên đất.
    /// Vết nứt, khe tấm, vạch xếp container và cát phủ mép đều nướng vào một vân; mép tấm lởm chởm để cát thật lộ ra.
    /// </summary>
    public static class HarbourYard
    {
        public const float Lift = 0.04f; // đủ để không nhấp nháy với đất ở xa, chân không thấy lún
        private const int TexW = 1024, TexH = 660;

        public static GameObject Build(Transform parent, LoadedMap loaded = null,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            Texture2D map = Paint();
            loaded?.TrackAsset(map);
            var mb = new AirfieldMeshBuilder();
            int slot = mb.AddSlot(mats.CreatePaintedSurface("harbour_yard", "concrete", map, Color.white,
                smoothness: 0.08f, metallic: 0f, macroStrength: 0.1f, dirtStrength: 0f, streakStrength: 0f, edgeWear: 0f));

            float hu = HarbourLayout.HalfU, hv = HarbourLayout.HalfV;
            var rand = new Random(7);
            // Quạt từ viền trong ra viền ngoài lởm chởm, đi một vòng quanh nền.
            var inner = new List<Vector2>();
            var outer = new List<Vector2>();
            var corners = new[] { new Vector2(-hu, -hv), new Vector2(hu, -hv), new Vector2(hu, hv), new Vector2(-hu, hv) };
            const float band = 2.5f;
            for (int side = 0; side < 4; side++)
            {
                Vector2 a = corners[side], b = corners[(side + 1) % 4];
                int steps = Mathf.CeilToInt(Vector2.Distance(a, b) / 1.5f);
                for (int i = 0; i < steps; i++)
                {
                    Vector2 p = Vector2.Lerp(a, b, i / (float)steps);
                    var pulled = new Vector2(Mathf.Clamp(p.x, -hu + band, hu - band), Mathf.Clamp(p.y, -hv + band, hv - band));
                    inner.Add(pulled);
                    float bite = Mathf.PerlinNoise(side * 9.1f + i * 0.23f, 0.7f) * 1.7f + (float)rand.NextDouble() * 0.5f - 0.4f;
                    outer.Add(Vector2.MoveTowards(p, pulled, Mathf.Max(0f, bite)));
                }
            }
            for (int i = 0; i < inner.Count; i++)
            {
                int j = (i + 1) % inner.Count;
                Quad(mb, slot, inner[i], outer[i], outer[j], inner[j]);
            }
            Quad(mb, slot, new Vector2(-hu + band, -hv + band), new Vector2(-hu + band, hv - band),
                new Vector2(hu - band, hv - band), new Vector2(hu - band, -hv + band));

            var root = new GameObject("HarbourYard");
            root.transform.SetParent(parent, false);
            mb.Emit(root.transform, "HarbourYardMesh", loaded, parent != null ? parent.gameObject.layer : 0,
                UnityEngine.Rendering.ShadowCastingMode.Off);
            return root;
        }

        private static void Quad(AirfieldMeshBuilder mb, int slot, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            Vector3 P(Vector2 p) => new Vector3(-p.x, Lift, p.y);
            Vector2 T(Vector2 p) => new Vector2(p.x / (HarbourLayout.HalfU * 2f) + 0.5f, p.y / (HarbourLayout.HalfV * 2f) + 0.5f);
            if (Vector3.Cross(P(b) - P(a), P(c) - P(a)).y < 0f)
                mb.AddQuadUV(slot, P(a), P(d), P(c), P(b), T(a), T(d), T(c), T(b), 2, 0.5f);
            else
                mb.AddQuadUV(slot, P(a), P(b), P(c), P(d), T(a), T(b), T(c), T(d), 2, 0.5f);
        }

        private static Texture2D Paint()
        {
            var px = new Color[TexW * TexH];
            var rand = new Random(1956);
            float mu = HarbourLayout.HalfU * 2f / TexW, mv = HarbourLayout.HalfV * 2f / TexH; // mét mỗi điểm ảnh
            var baseColor = new Color(0.52f, 0.5f, 0.46f);
            var sand = new Color(0.72f, 0.6f, 0.4f);

            for (int y = 0; y < TexH; y++)
                for (int x = 0; x < TexW; x++)
                {
                    float u = x * mu, v = y * mv;
                    // Mỗi tấm 4 m một sắc, khe giãn nở tối.
                    float slab = Mathf.PerlinNoise((int)(u / 4f) * 0.77f + 0.31f, (int)(v / 4f) * 0.59f + 0.17f) - 0.5f;
                    float blot = Mathf.PerlinNoise(u / 2.3f + 11f, v / 2.3f) - 0.5f;
                    float grain = Mathf.PerlinNoise(u * 9f, v * 9f) - 0.5f;
                    Color col = baseColor * (1f + slab * 0.22f + blot * 0.24f + grain * 0.14f);
                    if (u % 4f < 0.06f || v % 4f < 0.06f) col *= 0.62f;
                    float oil = Mathf.PerlinNoise(u / 1.4f + 40f, v / 1.4f + 3f);
                    if (oil > 0.7f) col *= 1f - Mathf.Min(0.2f, (oil - 0.7f) * 1.4f);
                    col.a = 1f;
                    px[y * TexW + x] = col;
                }

            // Vạch ô xếp container, sơn vàng tróc.
            var yellow = new Color(0.7f, 0.56f, 0.16f);
            var white = new Color(0.72f, 0.72f, 0.68f);
            void Line(float u0, float v0, float u1, float v1, Color color, float width)
            {
                int xa = Mathf.Max(0, (int)((u0 - width * 0.5f + HarbourLayout.HalfU) / mu));
                int xb = Mathf.Min(TexW - 1, (int)((u1 + width * 0.5f + HarbourLayout.HalfU) / mu));
                int ya = Mathf.Max(0, (int)((v0 - width * 0.5f + HarbourLayout.HalfV) / mv));
                int yb = Mathf.Min(TexH - 1, (int)((v1 + width * 0.5f + HarbourLayout.HalfV) / mv));
                for (int y = ya; y <= yb; y++)
                    for (int x = xa; x <= xb; x++)
                    {
                        float worn = Mathf.PerlinNoise(x * mu * 2.1f + 5f, y * mv * 2.1f);
                        float k = Mathf.Clamp01((worn - 0.3f) * 2.2f) * 0.75f;
                        px[y * TexW + x] = Color.Lerp(px[y * TexW + x], color, k);
                    }
            }
            foreach (HarbourLayout.Container c in HarbourLayout.Containers)
            {
                float hw = (c.AlongV ? HarbourLayout.ContainerWidth : c.Length) * 0.5f + 0.22f;
                float hd = (c.AlongV ? c.Length : HarbourLayout.ContainerWidth) * 0.5f + 0.22f;
                Line(c.U - hw, c.V - hd, c.U + hw, c.V - hd, yellow, 0.14f);
                Line(c.U - hw, c.V + hd, c.U + hw, c.V + hd, yellow, 0.14f);
                Line(c.U - hw, c.V - hd, c.U - hw, c.V + hd, yellow, 0.14f);
                Line(c.U + hw, c.V - hd, c.U + hw, c.V + hd, yellow, 0.14f);
            }
            // Khung khu cờ và làn xe nâng.
            float fu = HarbourLayout.FlagU, fv = HarbourLayout.FlagV;
            foreach (float s in new[] { -3.2f, 3.2f })
            {
                Line(fu - 3.2f, fv + s, fu + 3.2f, fv + s, white, 0.12f);
                Line(fu + s, fv - 3.2f, fu + s, fv + 3.2f, white, 0.12f);
            }
            for (float u = -14f; u < 22f; u += 2.4f) Line(u, -8.6f, u + 1.3f, -8.6f, white, 0.12f);

            // Vết nứt: đi ngẫu nhiên, mảnh dần.
            for (int k = 0; k < 90; k++)
            {
                float x = (float)rand.NextDouble() * TexW, y = (float)rand.NextDouble() * TexH;
                float dir = (float)rand.NextDouble() * Mathf.PI * 2f;
                int len = rand.Next(30, 150);
                for (int i = 0; i < len; i++)
                {
                    dir += (float)(rand.NextDouble() - 0.5) * 0.8f;
                    x += Mathf.Cos(dir); y += Mathf.Sin(dir);
                    int ix = (int)x, iy = (int)y;
                    if (ix < 0 || iy < 0 || ix >= TexW - 1 || iy >= TexH) break;
                    px[iy * TexW + ix] *= 0.74f;
                    if (i < len / 2) px[iy * TexW + ix + 1] *= 0.86f;
                }
            }

            // Cát tràn: đậm ở mép, thành lưỡi mềm vào trong.
            var bytes = new Color32[px.Length];
            for (int y = 0; y < TexH; y++)
                for (int x = 0; x < TexW; x++)
                {
                    float u = x * mu, v = y * mv;
                    float edge = Mathf.Min(Mathf.Min(u, HarbourLayout.HalfU * 2f - u), Mathf.Min(v, HarbourLayout.HalfV * 2f - v));
                    float n = Mathf.PerlinNoise(u / 3.1f + 2f, v / 3.1f + 8f) * 0.75f + Mathf.PerlinNoise(u * 1.3f, v * 1.3f) * 0.25f;
                    float cover = Mathf.Clamp01(1.25f - edge / 4.5f + (n - 0.5f) * 2.4f) + Mathf.Clamp01((n - 0.66f) * 3f) * 0.6f;
                    float grain = 1f + (Mathf.PerlinNoise(u * 11f, v * 11f) - 0.5f) * 0.18f;
                    Color col = Color.Lerp(px[y * TexW + x], sand * grain, Mathf.Clamp01(cover));
                    col.a = 1f;
                    bytes[y * TexW + x] = col;
                }
            var tex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, true, false) { name = "Harbour_Yard", wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
            tex.SetPixels32(bytes);
            tex.Apply(true, true);
            return tex;
        }
    }
}

using System;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.FxEditor
{
    /// <summary>
    /// Vẽ bằng code atlas 4×4 biến thể lỗ đạn cho từng vật liệu (màu + độ đục, và bản đồ độ cao để dựng normal map):
    /// bê tông vỡ mép lộ cốt liệu có vết nứt, gỗ toạc theo thớ với dăm nhọn, kim loại thủng có viền lật sáng hoặc lõm bóng,
    /// đất bắn cục, cát lõm mềm (nửa số ô là bao cát rách có cát chảy). Xác định hoàn toàn theo hạt giống (sinh lại ra
    /// đúng ảnh cũ). Ô <c>tile</c> nằm ở cột <c>tile % 4</c>, hàng <c>tile / 4</c> tính từ dưới lên (khớp DecalVariants.TileUv).
    /// </summary>
    public static class DecalAtlasPainter
    {
        public const int Grid = 4;

        /// <summary>Kết quả vẽ một ô: màu sRGB, độ đục, độ cao (−1 sâu … +1 nổi).</summary>
        private sealed class Canvas
        {
            public readonly int N;
            public readonly Color[] Col;
            public readonly float[] A;
            public readonly float[] H;

            public Canvas(int n)
            {
                N = n;
                Col = new Color[n * n];
                A = new float[n * n];
                H = new float[n * n];
            }

            /// <summary>Phủ một lớp màu lên (phép "over" theo độ đục).</summary>
            public void Over(int i, Color c, float a)
            {
                if (a <= 0f) return;
                a = Mathf.Clamp01(a);
                float ab = A[i];
                float ao = a + ab * (1f - a);
                if (ao <= 1e-6f) return;
                Color cb = Col[i];
                Col[i] = new Color(
                    (c.r * a + cb.r * ab * (1f - a)) / ao,
                    (c.g * a + cb.g * ab * (1f - a)) / ao,
                    (c.b * a + cb.b * ab * (1f - a)) / ao,
                    1f);
                A[i] = ao;
            }
        }

        /// <summary>Sinh atlas cỡ <paramref name="atlasSize"/> (bội của 4) cho một loại lỗ đạn.</summary>
        public static void Paint(DecalKind kind, int atlasSize, out Color32[] basePx, out Color32[] normalPx)
        {
            int t = atlasSize / Grid;
            basePx = new Color32[atlasSize * atlasSize];
            normalPx = new Color32[atlasSize * atlasSize];
            for (int tile = 0; tile < Grid * Grid; tile++)
            {
                Canvas c = PaintTile(kind, tile, t);
                float[] h = Blur(c.H, t);
                int ox = (tile % Grid) * t;
                int oy = (tile / Grid) * t;
                float strength = NormalStrength(kind) * t / 256f;
                for (int y = 0; y < t; y++)
                {
                    for (int x = 0; x < t; x++)
                    {
                        int i = y * t + x;
                        int o = (oy + y) * atlasSize + ox + x;
                        float a = Mathf.Clamp01(c.A[i]);
                        Color col = c.Col[i];
                        basePx[o] = new Color32(ToByte(col.r), ToByte(col.g), ToByte(col.b), ToByte(a));

                        float hl = h[y * t + Mathf.Max(0, x - 1)];
                        float hr = h[y * t + Mathf.Min(t - 1, x + 1)];
                        float hd = h[Mathf.Max(0, y - 1) * t + x];
                        float hu = h[Mathf.Min(t - 1, y + 1) * t + x];
                        var n = new Vector3((hl - hr) * strength, (hd - hu) * strength, 1f).normalized;
                        // Ngoài vết: pháp tuyến phẳng (decal trộn normal theo độ đục, nhưng mip vẫn đọc vùng này).
                        n = Vector3.Lerp(Vector3.forward, n, Mathf.Clamp01(a * 1.5f)).normalized;
                        normalPx[o] = new Color32(ToByte(n.x * 0.5f + 0.5f), ToByte(n.y * 0.5f + 0.5f), ToByte(n.z * 0.5f + 0.5f), 255);
                    }
                }
            }
        }

        private static float NormalStrength(DecalKind kind)
        {
            switch (kind)
            {
                case DecalKind.BulletMetal: return 9f;
                case DecalKind.BulletWood: return 7f;
                case DecalKind.BulletSand: return 4.5f;
                case DecalKind.BulletMud: return 7.5f;
                case DecalKind.BulletDirt: return 6f;
                default: return 8f;
            }
        }

        private static int SeedOf(DecalKind kind, int tile) => 7919 * ((int)kind + 1) + 131 * tile + 17;

        private static Canvas PaintTile(DecalKind kind, int tile, int n)
        {
            var rng = new System.Random(SeedOf(kind, tile));
            var c = new Canvas(n);
            switch (kind)
            {
                case DecalKind.BulletWood: PaintWood(c, rng, tile); break;
                case DecalKind.BulletMetal: PaintMetal(c, rng, tile); break;
                case DecalKind.BulletDirt: PaintDirt(c, rng, tile); break;
                case DecalKind.BulletSand: PaintSand(c, rng, tile); break;
                case DecalKind.BulletMud: PaintMud(c, rng, tile); break;
                default: PaintConcrete(c, rng, tile); break;
            }
            // Viền ô: mờ hẳn trước mép để mip không loang sang ô bên cạnh.
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    U(c.N, x, y, out float u, out float v);
                    float edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
                    float k = 1f - Smooth(0.86f, 0.96f, edge);
                    int i = y * n + x;
                    c.A[i] *= k;
                    c.H[i] *= k;
                }
            }
            return c;
        }

        // ------------------------------------------------------------------ bê tông

        private static void PaintConcrete(Canvas c, System.Random rng, int tile)
        {
            int s = tile * 31 + 5;
            float holeR = 0.045f + 0.04f * F(rng);
            float craterR = 0.30f + 0.26f * F(rng);
            float haloR = craterR * (1.5f + 0.5f * F(rng));
            int crackN = 2 + rng.Next(5);
            var cracks = new Crack[crackN];
            for (int k = 0; k < crackN; k++)
            {
                cracks[k] = Crack.Make(rng, craterR * 0.8f, craterR + 0.12f + 0.32f * F(rng), 0.010f + 0.012f * F(rng));
            }
            int chipN = 2 + rng.Next(5);
            var chips = new Vector3[chipN];
            for (int k = 0; k < chipN; k++)
            {
                float a = F(rng) * Mathf.PI * 2f;
                float d = craterR * (0.95f + 0.35f * F(rng));
                chips[k] = new Vector3(Mathf.Cos(a) * d, Mathf.Sin(a) * d, 0.03f + 0.06f * F(rng));
            }
            Color powder = new Color(0.80f, 0.79f, 0.76f);
            bool soot = F(rng) < 0.4f;

            Each(c, (i, u, v, r, th) =>
            {
                float rc = craterR * (1f + 0.30f * (AngNoise(th, s, 3f) - 0.5f) * 2f + 0.12f * (AngNoise(th, s + 7, 9f) - 0.5f) * 2f);

                // Bụi vữa trắng quanh vết, và có khi muội xám của đầu đạn.
                if (r < haloR)
                {
                    float a = 0.24f * (1f - Smooth(rc, haloR, r)) * (0.55f + 0.45f * Fbm(u * 6f, v * 6f, s + 1));
                    c.Over(i, powder, a);
                    if (soot) c.Over(i, new Color(0.16f, 0.15f, 0.14f), 0.18f * (1f - Smooth(rc * 0.9f, rc * 1.35f, r)));
                }

                float chip = 0f;
                for (int k = 0; k < chips.Length; k++)
                {
                    float d = Vector2.Distance(new Vector2(u, v), new Vector2(chips[k].x, chips[k].y));
                    float jr = chips[k].z * (0.75f + 0.5f * Fbm(u * 25f, v * 25f, s + 3 + k));
                    chip = Mathf.Max(chip, Smooth(jr + 0.01f, jr - 0.01f, d));
                }
                float inCr = Mathf.Max(Smooth(rc + 0.012f, rc - 0.012f, r), chip);
                if (inCr > 0f)
                {
                    float k = Mathf.Clamp01(r / Mathf.Max(0.01f, rc));
                    float g = Mathf.Lerp(0.52f, 0.78f, Fbm(u * 14f, v * 14f, s + 2));
                    float sp = VNoise(u * 34f + 3f, v * 34f + 3f, s + 4);
                    g *= Mathf.Lerp(1f, 0.6f, Smooth(0.68f, 0.78f, sp));      // sỏi cốt liệu sẫm
                    g = Mathf.Lerp(g, Mathf.Min(0.85f, g * 1.3f), Smooth(0.28f, 0.18f, sp)); // hạt sáng
                    float shade = Mathf.Lerp(0.62f, 1.08f, k);
                    if (k > 0.86f) shade *= 1.12f; // mép vỡ bắt sáng
                    var col = new Color(g * shade, g * shade * 0.985f, g * shade * 0.96f);
                    c.Over(i, col, inCr);
                    float bowl = -(1f - k * k) * 0.75f + (Fbm(u * 22f, v * 22f, s + 5) - 0.5f) * 0.35f;
                    c.H[i] = Mathf.Lerp(c.H[i], Mathf.Max(bowl, chip > 0.5f && k > 1f ? -0.25f : bowl), inCr);
                }

                for (int k = 0; k < cracks.Length; k++)
                {
                    float w = cracks[k].Coverage(u, v, s + 40 + k);
                    if (w > 0f)
                    {
                        c.Over(i, new Color(0.10f, 0.10f, 0.10f), 0.9f * w);
                        c.H[i] = Mathf.Min(c.H[i], -0.4f * w);
                    }
                }

                float hole = Smooth(holeR * 1.25f, holeR * 0.75f, r * (1f + 0.15f * (AngNoise(th, s + 9, 5f) - 0.5f)));
                if (hole > 0f)
                {
                    c.Over(i, new Color(0.025f, 0.025f, 0.025f), hole);
                    c.H[i] = Mathf.Lerp(c.H[i], -1f, hole);
                }
            });
        }

        // ------------------------------------------------------------------ gỗ

        private static void PaintWood(Canvas c, System.Random rng, int tile)
        {
            int s = tile * 37 + 11;
            float rx = 0.045f + 0.035f * F(rng);
            float ry = rx * (1.4f + 0.6f * F(rng));
            float tornX = rx * (2.2f + 0.8f * F(rng));
            float tornY = ry * (2.6f + 1.2f * F(rng));
            int splN = 5 + rng.Next(7);
            var spl = new Splinter[splN];
            for (int k = 0; k < splN; k++)
            {
                // Dăm chủ yếu xé theo thớ (dọc ảnh), đôi khi chéo.
                float baseAng = F(rng) < 0.5f ? Mathf.PI * 0.5f : -Mathf.PI * 0.5f;
                float ang = baseAng + (F(rng) * 2f - 1f) * (F(rng) < 0.75f ? 0.45f : 1.1f);
                float len = 0.18f + 0.5f * F(rng);
                float start = 0.55f + 0.35f * F(rng);
                spl[k] = new Splinter
                {
                    Ox = Mathf.Cos(ang) * tornX * start,
                    Oy = Mathf.Sin(ang) * tornY * start,
                    Dx = Mathf.Cos(ang),
                    Dy = Mathf.Sin(ang),
                    Len = len,
                    W = 0.022f + 0.03f * F(rng),
                    Bend = (F(rng) * 2f - 1f) * 0.25f,
                };
            }
            Color fresh = new Color(0.82f, 0.66f, 0.44f);
            Color inner = new Color(0.60f, 0.45f, 0.29f);

            Each(c, (i, u, v, r, th) =>
            {
                float grain = 0.5f + 0.5f * Mathf.Sin(u * 70f + Fbm(u * 3f, v * 10f, s) * 9f);

                // Vệt bẩn xám nhẹ quanh lỗ.
                float er = Mathf.Sqrt((u / (tornX * 1.6f)) * (u / (tornX * 1.6f)) + (v / (tornY * 1.4f)) * (v / (tornY * 1.4f)));
                c.Over(i, new Color(0.20f, 0.15f, 0.11f), 0.16f * (1f - Smooth(0.6f, 1f, er)));

                float et = Mathf.Sqrt((u / tornX) * (u / tornX) + (v / tornY) * (v / tornY));
                float jag = 1f + 0.35f * (Fbm(u * 18f, v * 5f, s + 2) - 0.5f) * 2f;
                float torn = Smooth(jag + 0.05f, jag - 0.05f, et);
                if (torn > 0f)
                {
                    Color col = Color.Lerp(inner, fresh, 0.35f + 0.45f * grain) * Mathf.Lerp(0.70f, 1.0f, Mathf.Clamp01(et));
                    c.Over(i, col, torn);
                    c.H[i] = Mathf.Lerp(c.H[i], -0.55f * (1f - et * 0.7f) + (grain - 0.5f) * 0.2f, torn);
                }

                for (int k = 0; k < spl.Length; k++)
                {
                    float w = spl[k].Coverage(u, v, out float side);
                    if (w > 0f)
                    {
                        // Hai mặt của dăm sáng tối khác nhau cho cảm giác nổi.
                        Color col = Color.Lerp(fresh, new Color(0.93f, 0.80f, 0.58f), 0.5f + 0.5f * grain) * (side > 0f ? 1.05f : 0.72f);
                        c.Over(i, col, w);
                        c.H[i] = Mathf.Max(c.H[i], 0.6f * w);
                    }
                }

                float eh = Mathf.Sqrt((u / rx) * (u / rx) + (v / ry) * (v / ry));
                float hjag = 1f + 0.22f * (AngNoise(th, s + 5, 6f) - 0.5f) * 2f;
                float rim = Smooth(hjag * 1.6f, hjag * 1.1f, eh);
                if (rim > 0f) c.Over(i, new Color(0.22f, 0.15f, 0.09f), rim * 0.85f);
                float hole = Smooth(hjag + 0.08f, hjag - 0.08f, eh);
                if (hole > 0f)
                {
                    c.Over(i, new Color(0.035f, 0.025f, 0.018f), hole);
                    c.H[i] = Mathf.Lerp(c.H[i], -1f, hole);
                }
            });
        }

        // ------------------------------------------------------------------ kim loại

        private static void PaintMetal(Canvas c, System.Random rng, int tile)
        {
            int s = tile * 41 + 3;
            bool dent = tile % 3 == 2; // 5/16 ô: lõm không thủng
            float holeR = 0.05f + 0.028f * F(rng);
            float petalR = holeR * (1.9f + 0.6f * F(rng));
            float bareR = 0.20f + 0.18f * F(rng);
            float dentR = 0.20f + 0.12f * F(rng);
            int scratchN = 4 + rng.Next(6);
            var scratches = new Crack[scratchN];
            for (int k = 0; k < scratchN; k++)
            {
                scratches[k] = Crack.Make(rng, holeR, bareR * (0.8f + 0.5f * F(rng)), 0.004f + 0.004f * F(rng));
            }
            Color steel = new Color(0.56f, 0.57f, 0.58f);
            Color bright = new Color(0.88f, 0.88f, 0.86f);

            Each(c, (i, u, v, r, th) =>
            {
                float rb = bareR * (1f + 0.35f * (AngNoise(th, s, 5f) - 0.5f) * 2f + 0.1f * (AngNoise(th, s + 3, 14f) - 0.5f) * 2f);

                // Muội cháy mờ quanh chỗ trúng.
                c.Over(i, new Color(0.09f, 0.085f, 0.08f), 0.22f * (1f - Smooth(rb * 0.8f, rb * 1.7f, r)));

                // Sơn bong lộ thép, mép sơn sẫm.
                float bare = Smooth(rb + 0.01f, rb - 0.01f, r);
                float edge = Smooth(rb + 0.025f, rb, r) - bare;
                if (edge > 0f) c.Over(i, new Color(0.14f, 0.13f, 0.12f), edge * 0.7f);
                if (bare > 0f)
                {
                    float g = 0.85f + 0.3f * Fbm(u * 30f, v * 30f, s + 1);
                    c.Over(i, steel * g, bare);
                    c.H[i] = Mathf.Lerp(c.H[i], -0.18f * (1f - r / Mathf.Max(0.01f, rb)), bare);
                }
                for (int k = 0; k < scratches.Length; k++)
                {
                    float w = scratches[k].Coverage(u, v, s + 20 + k);
                    if (w > 0f) c.Over(i, bright, 0.75f * w * bare);
                }

                if (dent)
                {
                    float kd = r / dentR;
                    if (kd < 1f)
                    {
                        float ring = 0.5f + 0.5f * Mathf.Cos(kd * 9f + AngNoise(th, s + 9, 8f) * 3f);
                        Color col = Color.Lerp(steel, bright, Mathf.Clamp01(1.15f - kd) * (0.65f + 0.35f * ring));
                        c.Over(i, col, Smooth(1f, 0.85f, kd));
                        c.H[i] = -0.85f * (1f - kd * kd);
                    }
                    if (r < 0.06f) c.Over(i, Color.Lerp(bright, Color.white, 0.4f), Smooth(0.06f, 0.03f, r));
                }
                else
                {
                    // Mép thép lật vào trong: cánh hoa sáng, lõm dần về lỗ.
                    float pj = petalR * (1f + 0.25f * (AngNoise(th, s + 5, 7f) - 0.5f) * 2f);
                    float petal = Smooth(pj + 0.01f, pj - 0.01f, r);
                    if (petal > 0f)
                    {
                        float streak = AngNoise(th, s + 6, 22f);
                        float k = Mathf.Clamp01((r - holeR) / Mathf.Max(0.01f, pj - holeR));
                        Color col = Color.Lerp(bright, steel, 0.25f + 0.5f * streak) * Mathf.Lerp(0.75f, 1.12f, k);
                        c.Over(i, col, petal);
                        c.H[i] = Mathf.Lerp(c.H[i], -0.7f * (1f - k) - 0.1f * streak, petal);
                    }
                    float hole = Smooth(holeR * 1.15f, holeR * 0.85f, r * (1f + 0.2f * (AngNoise(th, s + 8, 6f) - 0.5f)));
                    if (hole > 0f)
                    {
                        c.Over(i, new Color(0.02f, 0.02f, 0.022f), hole);
                        c.H[i] = Mathf.Lerp(c.H[i], -1f, hole);
                    }
                }
            });
        }

        // ------------------------------------------------------------------ đất

        private static void PaintDirt(Canvas c, System.Random rng, int tile)
        {
            int s = tile * 43 + 19;
            float craterR = 0.20f + 0.14f * F(rng);
            float sprayAng = F(rng) * Mathf.PI * 2f;
            int clodN = 14 + rng.Next(20);
            var clods = new Vector3[clodN];
            for (int k = 0; k < clodN; k++)
            {
                float a = sprayAng + (F(rng) * 2f - 1f) * (F(rng) < 0.6f ? 0.9f : Mathf.PI);
                float d = craterR * 1.1f + (0.82f - craterR * 1.1f) * Mathf.Pow(F(rng), 1.6f);
                clods[k] = new Vector3(Mathf.Cos(a) * d, Mathf.Sin(a) * d, 0.012f + 0.035f * F(rng) * (1f - d));
            }
            Color wet = new Color(0.12f, 0.09f, 0.065f);
            Color soil = new Color(0.27f, 0.21f, 0.15f);

            Each(c, (i, u, v, r, th) =>
            {
                float rc = craterR * (1f + 0.3f * (AngNoise(th, s, 4f) - 0.5f) * 2f);
                float dir = 0.5f + 0.5f * Mathf.Cos(th - sprayAng);

                // Bụi đất sẫm loang theo hướng bắn.
                c.Over(i, new Color(0.18f, 0.14f, 0.10f), 0.2f * (1f - Smooth(rc, rc * (1.8f + 1.4f * dir), r)) * Fbm(u * 8f, v * 8f, s + 1));

                float rim = Smooth(rc * (1.5f + 0.3f * dir), rc * 1.05f, r) * Smooth(0.35f, 0.6f, Fbm(u * 16f, v * 16f, s + 2) + 0.15f);
                if (rim > 0f)
                {
                    c.Over(i, soil * (0.75f + 0.5f * Fbm(u * 26f, v * 26f, s + 3)), rim);
                    c.H[i] = Mathf.Max(c.H[i], 0.35f * rim * Fbm(u * 20f, v * 20f, s + 4) * 2f);
                }

                float cr = Smooth(rc + 0.015f, rc - 0.015f, r);
                if (cr > 0f)
                {
                    float k = r / Mathf.Max(0.01f, rc);
                    c.Over(i, Color.Lerp(wet, soil * 0.8f, k * 0.7f) * (0.8f + 0.4f * Fbm(u * 20f, v * 20f, s + 5)), cr);
                    c.H[i] = Mathf.Lerp(c.H[i], -0.6f * (1f - k * k), cr);
                }

                for (int k = 0; k < clods.Length; k++)
                {
                    float d = Vector2.Distance(new Vector2(u, v), new Vector2(clods[k].x, clods[k].y));
                    float jr = clods[k].z * (0.8f + 0.4f * Fbm(u * 40f, v * 40f, s + 6 + k));
                    float w = Smooth(jr + 0.006f, jr - 0.006f, d);
                    if (w > 0f)
                    {
                        float lit = Mathf.Clamp01(0.5f + (v - clods[k].y) / Mathf.Max(0.001f, jr) * 0.5f);
                        c.Over(i, soil * Mathf.Lerp(0.6f, 1.15f, lit), w);
                        c.H[i] = Mathf.Max(c.H[i], 0.5f * w);
                    }
                }

                if (r < 0.04f) c.Over(i, new Color(0.04f, 0.03f, 0.02f), Smooth(0.04f, 0.02f, r));
            });
        }

        // ------------------------------------------------------------------ cát / bao cát

        private static void PaintSand(Canvas c, System.Random rng, int tile)
        {
            int s = tile * 47 + 23;
            bool burlap = tile % 2 == 1;
            float craterR = 0.24f + 0.16f * F(rng);
            float holeR = 0.05f + 0.03f * F(rng);
            int grainN = 40 + rng.Next(50);
            var grains = new Vector3[grainN];
            for (int k = 0; k < grainN; k++)
            {
                float a = F(rng) * Mathf.PI * 2f;
                float d = craterR + (0.84f - craterR) * Mathf.Pow(F(rng), 1.3f);
                grains[k] = new Vector3(Mathf.Cos(a) * d, Mathf.Sin(a) * d, 0.006f + 0.014f * F(rng));
            }
            int fiberN = 10 + rng.Next(8);
            var fibers = new Crack[fiberN];
            for (int k = 0; k < fiberN; k++)
            {
                fibers[k] = Crack.Make(rng, holeR * 0.7f, holeR + 0.05f + 0.08f * F(rng), 0.006f + 0.004f * F(rng));
            }
            float trickleLen = 0.25f + 0.35f * F(rng);
            Color sandLight = new Color(0.80f, 0.70f, 0.52f);
            Color sandDark = new Color(0.52f, 0.43f, 0.30f);
            Color jute = new Color(0.50f, 0.41f, 0.27f);

            Each(c, (i, u, v, r, th) =>
            {
                float rc = craterR * (1f + 0.2f * (AngNoise(th, s, 3f) - 0.5f) * 2f);
                float rim = Smooth(rc * 1.6f, rc * 1.0f, r) * (1f - Smooth(rc * 0.9f, rc * 0.6f, r));
                if (rim > 0f)
                {
                    float patchy = Smooth(0.35f, 0.7f, Fbm(u * 9f, v * 9f, s + 7));
                    c.Over(i, sandLight * (0.9f + 0.2f * Fbm(u * 18f, v * 18f, s + 1)), rim * 0.6f * patchy);
                    c.H[i] = Mathf.Max(c.H[i], 0.25f * rim);
                }
                float cr = Smooth(rc, rc * 0.7f, r);
                if (cr > 0f)
                {
                    float k = r / Mathf.Max(0.01f, rc);
                    c.Over(i, Color.Lerp(sandDark, sandLight, k * 0.8f), cr * 0.9f);
                    c.H[i] = Mathf.Lerp(c.H[i], -0.4f * (1f - k * k), cr);
                }
                for (int k = 0; k < grains.Length; k++)
                {
                    float d = Vector2.Distance(new Vector2(u, v), new Vector2(grains[k].x, grains[k].y));
                    float w = Smooth(grains[k].z + 0.004f, grains[k].z - 0.002f, d);
                    if (w > 0f) c.Over(i, Color.Lerp(sandLight, sandDark, Hash(k, tile, s)), w * 0.9f);
                }

                if (burlap)
                {
                    // Cát chảy xuống dưới lỗ (−v), rồi lỗ vải bao rách có sợi đay tua.
                    if (v < 0f && v > -trickleLen)
                    {
                        float wv = 0.035f * (1f - (-v / trickleLen) * 0.5f);
                        float tw = Smooth(wv, wv * 0.4f, Mathf.Abs(u + Mathf.Sin(v * 9f) * 0.01f)) * (1f - Smooth(trickleLen * 0.6f, trickleLen, -v));
                        if (tw > 0f)
                        {
                            c.Over(i, sandLight, tw * 0.9f);
                            c.H[i] = Mathf.Max(c.H[i], 0.2f * tw);
                        }
                    }
                    for (int k = 0; k < fibers.Length; k++)
                    {
                        float w = fibers[k].Coverage(u, v, s + 30 + k);
                        if (w > 0f)
                        {
                            c.Over(i, jute * 1.15f, w);
                            c.H[i] = Mathf.Max(c.H[i], 0.3f * w);
                        }
                    }
                    float hj = holeR * (1f + 0.3f * (AngNoise(th, s + 4, 9f) - 0.5f) * 2f);
                    float hole = Smooth(hj + 0.01f, hj - 0.01f, r);
                    if (hole > 0f)
                    {
                        c.Over(i, new Color(0.08f, 0.06f, 0.04f), hole);
                        c.H[i] = Mathf.Lerp(c.H[i], -0.9f, hole);
                    }
                }
            });
        }

        // ------------------------------------------------------------------ bùn: vũng sẫm nhão và cục bùn bắn quanh

        private static void PaintMud(Canvas c, System.Random rng, int tile)
        {
            int s = tile * 59 + 31;
            float craterR = 0.25f + 0.15f * F(rng);
            float splatAng = F(rng) * Mathf.PI * 2f;
            int blobN = 18 + rng.Next(18);
            var blobs = new Vector3[blobN];
            for (int k = 0; k < blobN; k++)
            {
                float a = splatAng + (F(rng) * 2f - 1f) * (F(rng) < 0.55f ? 1.15f : Mathf.PI);
                float d = craterR * 0.95f + (0.84f - craterR * 0.95f) * Mathf.Pow(F(rng), 1.35f);
                blobs[k] = new Vector3(Mathf.Cos(a) * d, Mathf.Sin(a) * d, 0.014f + 0.038f * F(rng) * (1f - d * 0.7f));
            }
            Color mudCore = new Color(0.08f, 0.055f, 0.035f);
            Color mudWet = new Color(0.16f, 0.115f, 0.075f);
            Color mudRim = new Color(0.24f, 0.175f, 0.115f);

            Each(c, (i, u, v, r, th) =>
            {
                float dir = 0.5f + 0.5f * Mathf.Cos(th - splatAng);
                float rc = craterR * (1f + 0.35f * (AngNoise(th, s, 5f) - 0.5f) * 2f) * (0.9f + 0.25f * dir);

                // Vành bùn ướt loang sẫm quanh vũng.
                float halo = Smooth(rc * (1.85f + 0.5f * dir), rc * 0.9f, r) * Smooth(0.25f, 0.65f, Fbm(u * 10f, v * 10f, s + 1) + 0.2f);
                if (halo > 0f)
                {
                    c.Over(i, Color.Lerp(mudWet, mudRim, Fbm(u * 18f, v * 18f, s + 2)), halo * 0.72f);
                    c.H[i] = Mathf.Max(c.H[i], 0.25f * halo);
                }

                // Lòng vũng bùn lõm sâu sẫm màu.
                float cr = Smooth(rc + 0.02f, rc - 0.02f, r);
                if (cr > 0f)
                {
                    float k = r / Mathf.Max(0.01f, rc);
                    c.Over(i, Color.Lerp(mudCore, mudWet, k * 0.85f), cr * 0.95f);
                    c.H[i] = Mathf.Lerp(c.H[i], -0.75f * (1f - k * k), cr);
                }

                for (int k = 0; k < blobs.Length; k++)
                {
                    float d = Vector2.Distance(new Vector2(u, v), new Vector2(blobs[k].x, blobs[k].y));
                    float br = blobs[k].z * (0.75f + 0.45f * Fbm(u * 30f, v * 30f, s + 7 + k));
                    float w = Smooth(br + 0.008f, br - 0.006f, d);
                    if (w > 0f)
                    {
                        c.Over(i, Color.Lerp(mudCore, mudRim, Hash(k, tile, s)), w * 0.92f);
                        c.H[i] = Mathf.Max(c.H[i], 0.4f * w);
                    }
                }
            });
        }

        // ------------------------------------------------------------------ hình phụ

        private struct Crack
        {
            public float Ox, Oy, Dx, Dy, Len, W;
            public int Seed;

            public static Crack Make(System.Random rng, float start, float end, float width)
            {
                float a = F(rng) * Mathf.PI * 2f;
                return new Crack
                {
                    Ox = Mathf.Cos(a) * start,
                    Oy = Mathf.Sin(a) * start,
                    Dx = Mathf.Cos(a),
                    Dy = Mathf.Sin(a),
                    Len = Mathf.Max(0.02f, end - start),
                    W = width,
                    Seed = rng.Next(1, 100000),
                };
            }

            /// <summary>Độ phủ (0–1) của vết nứt/vết xước ngoằn ngoèo, mảnh dần về cuối.</summary>
            public float Coverage(float u, float v, int seed)
            {
                float px = u - Ox, py = v - Oy;
                float t = px * Dx + py * Dy;
                if (t < 0f || t > Len) return 0f;
                float off = -px * Dy + py * Dx;
                float wig = (Noise1(t * 14f, Seed + seed) - 0.5f) * 0.06f + (Noise1(t * 40f, Seed + seed + 1) - 0.5f) * 0.015f;
                float d = Mathf.Abs(off - wig);
                float w = W * (1f - 0.8f * t / Len);
                return Smooth(w, w * 0.3f, d);
            }
        }

        private struct Splinter
        {
            public float Ox, Oy, Dx, Dy, Len, W, Bend;

            /// <summary>Độ phủ của một dăm gỗ hình nêm nhọn; <paramref name="side"/> cho biết điểm nằm bên nào trục dăm.</summary>
            public float Coverage(float u, float v, out float side)
            {
                float px = u - Ox, py = v - Oy;
                float t = px * Dx + py * Dy;
                side = 0f;
                if (t < -0.01f || t > Len) return 0f;
                float tn = Mathf.Clamp01(t / Len);
                float off = -px * Dy + py * Dx - Bend * tn * tn * Len;
                float w = W * (1f - tn) * (1f - tn * 0.3f);
                side = off;
                return Smooth(w + 0.004f, w - 0.004f, Mathf.Abs(off));
            }
        }

        // ------------------------------------------------------------------ tiện ích

        private delegate void PixelFn(int i, float u, float v, float r, float theta);

        private static void Each(Canvas c, PixelFn fn)
        {
            for (int y = 0; y < c.N; y++)
            {
                for (int x = 0; x < c.N; x++)
                {
                    U(c.N, x, y, out float u, out float v);
                    float r = Mathf.Sqrt(u * u + v * v);
                    fn(y * c.N + x, u, v, r, Mathf.Atan2(v, u));
                }
            }
        }

        private static void U(int n, int x, int y, out float u, out float v)
        {
            u = (x + 0.5f) / n * 2f - 1f;
            v = (y + 0.5f) / n * 2f - 1f;
        }

        private static float[] Blur(float[] h, int n)
        {
            var o = new float[h.Length];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float sum = 0f;
                    int cnt = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int yy = y + dy;
                        if (yy < 0 || yy >= n) continue;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx;
                            if (xx < 0 || xx >= n) continue;
                            sum += h[yy * n + xx];
                            cnt++;
                        }
                    }
                    o[y * n + x] = sum / cnt;
                }
            }
            return o;
        }

        private static float F(System.Random rng) => (float)rng.NextDouble();

        private static byte ToByte(float f) => (byte)Mathf.Clamp(Mathf.RoundToInt(f * 255f), 0, 255);

        private static float Smooth(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static float Hash(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xffffff) / 16777216f;
            }
        }

        private static float Noise1(float x, int s)
        {
            int i = Mathf.FloorToInt(x);
            float f = x - i;
            f = f * f * (3f - 2f * f);
            return Mathf.Lerp(Hash(i, 0, s), Hash(i + 1, 0, s), f);
        }

        private static float VNoise(float x, float y, int s)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Mathf.Lerp(Hash(ix, iy, s), Hash(ix + 1, iy, s), fx);
            float b = Mathf.Lerp(Hash(ix, iy + 1, s), Hash(ix + 1, iy + 1, s), fx);
            return Mathf.Lerp(a, b, fy);
        }

        private static float Fbm(float x, float y, int s)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int o = 0; o < 4; o++)
            {
                sum += VNoise(x, y, s + o * 101) * amp;
                norm += amp;
                x *= 2.03f;
                y *= 2.03f;
                amp *= 0.5f;
            }
            return sum / norm;
        }

        /// <summary>Nhiễu tuần hoàn theo góc (lấy trên vòng tròn) cho mép lởm chởm liền mạch.</summary>
        private static float AngNoise(float theta, int s, float freq)
        {
            return Fbm(Mathf.Cos(theta) * freq * 0.5f + 10f, Mathf.Sin(theta) * freq * 0.5f + 10f, s);
        }
    }
}

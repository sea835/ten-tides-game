using System.Collections.Generic;
using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>M\u1ed9t \u0111o\u1ea1n th\u1eb3ng c\u1ee7a tia ch\u1edbp (to\u1ea1 \u0111\u1ed9 so v\u1edbi ch\u00e2n tia, m\u00e9t) v\u00e0 \u0111\u1ed9 s\u00e1ng (th\u00e2n 1, nh\u00e1nh nh\u1ecf h\u01a1n).</summary>
    public readonly struct BoltSegment
    {
        public readonly Vector3 A;
        public readonly Vector3 B;
        public readonly float Glow;

        public BoltSegment(Vector3 a, Vector3 b, float glow)
        {
            A = a;
            B = b;
            Glow = glow;
        }
    }

    /// <summary>
    /// Ph\u1ea7n thu\u1ea7n s\u1ed1 c\u1ee7a s\u00e9t: h\u00ecnh tia g\u1ea5p kh\u00fac c\u00f3 nh\u00e1nh, l\u1ecbch \u0111\u00e1nh, ch\u1ed7 \u0111\u00e1nh quanh ng\u01b0\u1eddi nh\u00ecn. Kh\u00f4ng \u0111\u1ee5ng \u0111\u1ed1i t\u01b0\u1ee3ng Unity n\u00ean
    /// test EditMode ki\u1ec3m \u0111\u01b0\u1ee3c (c\u00f9ng h\u1ea1t gi\u1ed1ng th\u00ec c\u00f9ng tia).
    /// </summary>
    public static class LightningMath
    {
        /// <summary>\u0110\u1ec9nh tia (m tr\u00ean ch\u00e2n tia), nh\u01b0 web: t\u1eeb m\u00e2y ~90 m xu\u1ed1ng \u0111\u1ea5t.</summary>
        public const float BoltTop = 90f;
        /// <summary>Tia nh\u00ecn th\u1ea5y \u0111\u00e1nh trong v\u00f2ng n\u00e0y (ph\u1ea3i n\u1eb1m trong m\u1eb7t ph\u1eb3ng xa c\u1ee7a camera l\u00fac b\u00e3o ~170 m).</summary>
        public const float NearMin = 85f;
        public const float NearMax = 150f;
        /// <summary>Ch\u1edbp xa (ch\u1ec9 lo\u00e9 tr\u00ean m\u00e2y, kh\u00f4ng th\u1ea5y tia): s\u1ea5m t\u1edbi sau v\u00e0i gi\u00e2y.</summary>
        public const float FarMin = 350f;
        public const float FarMax = 1400f;
        /// <summary>Kho\u1ea3ng gi\u1eefa hai l\u1ea7n ch\u1edbp (s) khi b\u00e3o \u0111\u1ea7y.</summary>
        public const float IntervalMin = 5f;
        public const float IntervalMax = 14f;
        /// <summary>Tia s\u1ed1ng chi\u1ec1u n\u00e0y (s) r\u1ed3i \u1ea9n; lo\u00e9 s\u00e1ng to\u00e0n c\u1ea3nh c\u00f2n t\u1eaft d\u1ea7n th\u00eam ch\u00fat (LightningFlicker).</summary>
        public const float BoltLife = 0.15f;

        /// <summary>
        /// Tia g\u1ea5p kh\u00fac t\u1eeb \u0111\u1ec9nh xu\u1ed1ng \u0111\u1ea5t: m\u1ed7i b\u01b0\u1edbc l\u1ec7ch ngang \u00b14,5 m, xu\u1ed1ng 6\u201314 m; 30% b\u01b0\u1edbc r\u1ebd m\u1ed9t nh\u00e1nh ng\u1eafn
        /// (nh\u00e1nh c\u00f3 th\u1ec3 g\u1eadp th\u00eam 1\u20132 kh\u00fac). \u0110\u00e1y tia lu\u00f4n ch\u1ea1m y = 0.
        /// </summary>
        // TS: apps/client/src/game/Weather.tsx d\u00f2ng 193\u2013212
        public static List<BoltSegment> BuildBolt(int seed)
        {
            var rand = new System.Random(seed);
            var segs = new List<BoltSegment>(48);
            float x = 0f, y = BoltTop, z = 0f;
            while (y > 0f)
            {
                float nx = x + (float)(rand.NextDouble() - 0.5) * 9f;
                float ny = y - 6f - (float)rand.NextDouble() * 8f;
                float nz = z + (float)(rand.NextDouble() - 0.5) * 9f;
                var a = new Vector3(x, y, z);
                var b = new Vector3(nx, Mathf.Max(0f, ny), nz);
                segs.Add(new BoltSegment(a, b, 1f));
                if (rand.NextDouble() < 0.3 && ny > 4f)
                {
                    // Nh\u00e1nh r\u1ebd: g\u1eadp 1\u20132 kh\u00fac, m\u1edd d\u1ea7n v\u1ec1 \u0111\u1ea7u nh\u00e1nh.
                    Vector3 p = b;
                    int kinks = 1 + rand.Next(2);
                    for (int k = 0; k < kinks; k++)
                    {
                        var q = new Vector3(
                            p.x + (float)(rand.NextDouble() - 0.5) * 14f,
                            Mathf.Max(0f, p.y - 4f - (float)rand.NextDouble() * 6f),
                            p.z + (float)(rand.NextDouble() - 0.5) * 14f);
                        segs.Add(new BoltSegment(p, q, 0.55f - 0.2f * k));
                        p = q;
                    }
                }
                x = nx;
                y = ny;
                z = nz;
            }
            return segs;
        }

        /// <summary>Kho\u1ea3ng ch\u1edd t\u1edbi l\u1ea7n ch\u1edbp k\u1ebf (s): b\u00e3o c\u00e0ng y\u1ebfu c\u00e0ng th\u01b0a; u \u2208 [0, 1) l\u00e0 s\u1ed1 ng\u1eabu nhi\u00ean.</summary>
        public static float NextInterval(float storm, float u)
        {
            float s = Mathf.Clamp(storm, 0.3f, 1f);
            return (IntervalMin + u * (IntervalMax - IntervalMin)) / s;
        }

        /// <summary>
        /// \u0110i\u1ec3m \u0111\u00e1nh (Unity xz) quanh ng\u01b0\u1eddi nh\u00ecn theo g\u00f3c a (rad) v\u00e0 h\u1ec7 s\u1ed1 kho\u1ea3ng c\u00e1ch u \u2208 [0, 1); `near` = th\u1ea5y \u0111\u01b0\u1ee3c tia.
        /// </summary>
        public static Vector2 StrikePoint(Vector2 focus, float angle, float u, bool near, out float distance)
        {
            distance = near ? Mathf.Lerp(NearMin, NearMax, u) : Mathf.Lerp(FarMin, FarMax, u);
            return focus + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
        }

        /// <summary>
        /// L\u01b0\u1edbi tia ch\u1edbp: m\u1ed7i \u0111o\u1ea1n hai t\u1ea5m ch\u1eef th\u1eadp (nh\u00ecn h\u01b0\u1edbng n\u00e0o c\u0169ng th\u1ea5y), b\u1ec1 r\u1ed9ng theo \u0111\u1ed9 s\u00e1ng, m\u00e0u \u0111\u1ec9nh = \u0111\u1ed9
        /// s\u00e1ng (shader nh\u00e2n v\u00e0o). Ghi v\u00e0o c\u00e1c danh s\u00e1ch cho s\u1eb5n (kh\u00f4ng c\u1ea5p ph\u00e1t m\u1ea3ng m\u1edbi n\u1ebfu \u0111\u1ee7 s\u1ee9c ch\u1ee9a).
        /// </summary>
        public static void BuildBoltMesh(IReadOnlyList<BoltSegment> segs, float width, List<Vector3> verts, List<Color> colors, List<int> tris)
        {
            verts.Clear();
            colors.Clear();
            tris.Clear();
            for (int i = 0; i < segs.Count; i++)
            {
                BoltSegment s = segs[i];
                Vector3 d = s.B - s.A;
                if (d.sqrMagnitude < 1e-6f) continue;
                Vector3 dir = d.normalized;
                Vector3 side = Vector3.Cross(dir, Vector3.up);
                if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
                side.Normalize();
                Vector3 side2 = Vector3.Cross(dir, side).normalized;
                float hw = width * (0.35f + 0.65f * s.Glow) * 0.5f;
                var c = new Color(s.Glow, s.Glow, s.Glow, 1f);
                AddQuad(s.A, s.B, side * hw, c, verts, colors, tris);
                AddQuad(s.A, s.B, side2 * hw, c, verts, colors, tris);
            }
        }

        private static void AddQuad(Vector3 a, Vector3 b, Vector3 off, Color c, List<Vector3> verts, List<Color> colors, List<int> tris)
        {
            int v = verts.Count;
            verts.Add(a - off);
            verts.Add(a + off);
            verts.Add(b + off);
            verts.Add(b - off);
            for (int k = 0; k < 4; k++) colors.Add(c);
            tris.Add(v); tris.Add(v + 1); tris.Add(v + 2);
            tris.Add(v); tris.Add(v + 2); tris.Add(v + 3);
        }
    }
}

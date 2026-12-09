using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Bộ chạy xe tăng dạng lưới có xương cho một bên: 6 bánh chịu lực, bánh chủ động, bánh dẫn hướng (mesh con 0, vật liệu atlas)
    /// và dải xích khép kín (mesh con 1, vật liệu họa tiết xích cuộn UV). Mỗi bánh chịu lực là một xương nên treo lò xo từng bánh
    /// kéo theo đoạn xích dưới nó.
    /// </summary>
    public sealed class TankRunningGearMeshes
    {
        /// <summary>
        /// Số xương mỗi bên: 0 = neo thân, 1..6 xương treo của bánh chịu lực (chỉ tịnh tiến; dải xích bám vào đây),
        /// 7 bánh chủ động sau, 8 bánh dẫn hướng trước, 9..14 xương quay của bánh chịu lực (con của xương treo; vành bánh bám vào đây).
        /// Tách xương treo khỏi xương quay để bánh lăn không kéo dải xích quay theo.
        /// </summary>
        public const int BoneCount = 15;
        public const int FirstRollBone = 9;
        public const int AnchorBone = 0;
        public const int FirstRoadBone = 1;
        public const int RoadWheelCount = 6;
        public const int SprocketBone = 7;
        public const int IdlerBone = 8;

        /// <summary>Vị trí z của 6 bánh chịu lực (khớp GroundVehicleMeshes).</summary>
        public static readonly float[] RoadWheelZ = { -2.25f, -1.35f, -0.45f, 0.45f, 1.35f, 2.25f };
        public const float RoadWheelY = 0.41f;
        public const float RoadWheelRadius = 0.37f;
        public const float SprocketRadius = 0.30f;
        public const float IdlerRadius = 0.28f;
        public const float TrackX = 1.38f;

        /// <summary>Chiều dài xích ứng với một lần lặp họa tiết (m), đã chỉnh để vòng xích chứa số nguyên lần lặp.</summary>
        public float TileLength;
        /// <summary>Lưới trái (x âm) và phải (x dương), cùng bố cục xương.</summary>
        public Mesh Left;
        public Mesh Right;

        /// <summary>Vị trí nghỉ của xương trong toạ độ HullRoot, theo dấu bên (-1 trái, +1 phải).</summary>
        public static Vector3 BoneRestPosition(int bone, int side)
        {
            float x = side * TrackX;
            if (bone >= FirstRollBone) bone -= FirstRollBone - FirstRoadBone;
            if (bone == AnchorBone) return new Vector3(x, 0.45f, 0f);
            if (bone >= FirstRoadBone && bone < FirstRoadBone + RoadWheelCount)
                return new Vector3(x, RoadWheelY, RoadWheelZ[bone - FirstRoadBone]);
            if (bone == SprocketBone) return new Vector3(x, 0.72f, -2.80f);
            return new Vector3(x, 0.72f, 2.82f);
        }
    }

    /// <summary>Dựng lưới bộ chạy xe tăng (xem <see cref="TankRunningGearMeshes"/>).</summary>
    public static class TankRunningGearBuilder
    {
        private const float BeltWidth = 0.62f;
        private const float BeltThickness = 0.07f;
        private const float BeltSampleStep = 0.10f;
        private const float TargetTile = 0.68f;

        // Đường tâm vòng xích trong mặt phẳng (z, y), khớp AddTankTrackBelt.
        private static readonly Vector2[] LoopControl =
        {
            new Vector2(-2.25f, 0.04f),
            new Vector2( 2.25f, 0.04f),
            new Vector2( 3.06f, 0.48f),
            new Vector2( 3.00f, 0.88f),
            new Vector2( 2.65f, 0.96f),
            new Vector2( 0.00f, 0.95f),
            new Vector2(-2.65f, 0.96f),
            new Vector2(-3.02f, 0.86f),
            new Vector2(-3.02f, 0.48f),
        };

        private sealed class Buffers
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Vector4> T = new List<Vector4>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<BoneWeight> W = new List<BoneWeight>();
            public readonly List<int> GearTris = new List<int>();
            public readonly List<int> BeltTris = new List<int>();
        }

        public static TankRunningGearMeshes Create(List<Object> owned)
        {
            var b = new VehicleMeshBuilder();
            Mesh roadWheel = MakeWheel(b, 0.37f, 0.56f, 0.27f, 12, 6, VehicleAtlasRegions.Rubber, VehicleAtlasRegions.Mud, VehicleAtlasRegions.EdgeWear, "Gear_RoadWheel", owned);
            Mesh sprocket = MakeWheel(b, 0.30f, 0.54f, 0.22f, 12, 8, VehicleAtlasRegions.Steel, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Steel, "Gear_Sprocket", owned);
            Mesh idler = MakeWheel(b, 0.28f, 0.54f, 0.20f, 12, 6, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.Mud, VehicleAtlasRegions.Steel, "Gear_Idler", owned);

            List<Vector2> loop = SmoothLoop(LoopControl, 2);
            float length = LoopLength(loop);
            int tiles = Mathf.Max(1, Mathf.RoundToInt(length / TargetTile));
            float tile = length / tiles;

            var result = new TankRunningGearMeshes { TileLength = tile };
            result.Left = BuildSide(-1, roadWheel, sprocket, idler, loop, length, tile, "Tank_GearLeft");
            result.Right = BuildSide(+1, roadWheel, sprocket, idler, loop, length, tile, "Tank_GearRight");
            owned.Add(result.Left);
            owned.Add(result.Right);
            return result;
        }

        private static Mesh MakeWheel(VehicleMeshBuilder b, float outer, float width, float rim, int segs, int lugs, AtlasRect tire, AtlasRect rimUv, AtlasRect hub, string name, List<Object> owned)
        {
            b.Clear();
            b.AddWheel(Vector3.zero, outer, width, rim, segs, lugs, Quaternion.identity, tire, rimUv, hub);
            Mesh m = b.ToMesh(name);
            owned.Add(m);
            return m;
        }

        private static Mesh BuildSide(int side, Mesh road, Mesh sprocket, Mesh idler, List<Vector2> loop, float length, float tile, string name)
        {
            var buf = new Buffers();
            for (int i = 0; i < TankRunningGearMeshes.RoadWheelCount; i++)
            {
                AppendRigid(buf, road, TankRunningGearMeshes.BoneRestPosition(TankRunningGearMeshes.FirstRoadBone + i, side), TankRunningGearMeshes.FirstRollBone + i);
            }
            AppendRigid(buf, sprocket, TankRunningGearMeshes.BoneRestPosition(TankRunningGearMeshes.SprocketBone, side), TankRunningGearMeshes.SprocketBone);
            AppendRigid(buf, idler, TankRunningGearMeshes.BoneRestPosition(TankRunningGearMeshes.IdlerBone, side), TankRunningGearMeshes.IdlerBone);
            AppendBelt(buf, side * TankRunningGearMeshes.TrackX, loop, length, tile);

            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
            mesh.SetVertices(buf.V);
            mesh.SetNormals(buf.N);
            mesh.SetTangents(buf.T);
            mesh.SetUVs(0, buf.UV);
            mesh.boneWeights = buf.W.ToArray();
            mesh.subMeshCount = 2;
            mesh.SetTriangles(buf.GearTris, 0);
            mesh.SetTriangles(buf.BeltTris, 1);

            var bind = new Matrix4x4[TankRunningGearMeshes.BoneCount];
            for (int i = 0; i < bind.Length; i++)
            {
                bind[i] = Matrix4x4.Translate(-TankRunningGearMeshes.BoneRestPosition(i, side));
            }
            mesh.bindposes = bind;
            mesh.RecalculateBounds();
            Bounds bb = mesh.bounds;
            bb.Expand(new Vector3(0.1f, 0.6f, 0.2f));
            mesh.bounds = bb;
            return mesh;
        }

        private static void AppendRigid(Buffers buf, Mesh src, Vector3 at, int bone)
        {
            Vector3[] v = src.vertices;
            Vector3[] n = src.normals;
            Vector4[] t = src.tangents;
            Vector2[] uv = src.uv;
            int[] tris = src.triangles;
            int baseIdx = buf.V.Count;
            for (int i = 0; i < v.Length; i++)
            {
                buf.V.Add(v[i] + at);
                buf.N.Add(n[i]);
                buf.T.Add(t != null && t.Length == v.Length ? t[i] : new Vector4(1f, 0f, 0f, 1f));
                buf.UV.Add(uv[i]);
                buf.W.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f });
            }
            for (int i = 0; i < tris.Length; i++) buf.GearTris.Add(baseIdx + tris[i]);
        }

        private static void AppendBelt(Buffers buf, float tx, List<Vector2> loop, float length, float tile)
        {
            int n = Mathf.Max(8, Mathf.RoundToInt(length / BeltSampleStep));
            float step = length / n;
            float half = BeltWidth * 0.5f;
            float t2 = BeltThickness * 0.5f;

            // Rải đều theo chiều dài cung.
            var pos = new Vector2[n + 1];
            var tan = new Vector2[n + 1];
            ResampleLoop(loop, length, n, pos, tan);

            // 4 hàng đỉnh: ngoài, trong, hông trái, hông phải (mỗi hàng 2 đỉnh theo bề rộng, hông thì 2 đỉnh theo bề dày).
            int rowOuter = buf.V.Count;
            for (int i = 0; i <= n; i++) AddBeltRow(buf, tx, pos[i], tan[i], i * step / tile, half, t2, 0);
            int rowInner = buf.V.Count;
            for (int i = 0; i <= n; i++) AddBeltRow(buf, tx, pos[i], tan[i], i * step / tile, half, t2, 1);
            int rowSideL = buf.V.Count;
            for (int i = 0; i <= n; i++) AddBeltRow(buf, tx, pos[i], tan[i], i * step / tile, half, t2, 2);
            int rowSideR = buf.V.Count;
            for (int i = 0; i <= n; i++) AddBeltRow(buf, tx, pos[i], tan[i], i * step / tile, half, t2, 3);

            for (int i = 0; i < n; i++)
            {
                AddOrientedQuad(buf, rowOuter + i * 2, rowOuter + i * 2 + 1, rowOuter + (i + 1) * 2 + 1, rowOuter + (i + 1) * 2);
                AddOrientedQuad(buf, rowInner + i * 2, rowInner + i * 2 + 1, rowInner + (i + 1) * 2 + 1, rowInner + (i + 1) * 2);
                AddOrientedQuad(buf, rowSideL + i * 2, rowSideL + i * 2 + 1, rowSideL + (i + 1) * 2 + 1, rowSideL + (i + 1) * 2);
                AddOrientedQuad(buf, rowSideR + i * 2, rowSideR + i * 2 + 1, rowSideR + (i + 1) * 2 + 1, rowSideR + (i + 1) * 2);
            }
        }

        // kind: 0 mặt ngoài, 1 mặt trong, 2 hông -x, 3 hông +x.
        private static void AddBeltRow(Buffers buf, float tx, Vector2 p, Vector2 t, float u, float halfW, float halfT, int kind)
        {
            // (z, y) -> pháp tuyến ngoài của vòng ngược chiều kim đồng hồ: (nz, ny) = (ty, -tz).
            Vector3 nOut = new Vector3(0f, -t.x, t.y);
            Vector3 tan3 = new Vector3(0f, t.y, t.x);
            Vector3 center = new Vector3(tx, p.y, p.x);
            for (int s = 0; s < 2; s++)
            {
                Vector3 pt, nrm;
                Vector2 uv;
                if (kind == 0)
                {
                    pt = center + nOut * halfT + Vector3.right * ((s == 0 ? -1f : 1f) * halfW);
                    nrm = nOut;
                    uv = new Vector2(u, s);
                }
                else if (kind == 1)
                {
                    pt = center - nOut * halfT + Vector3.right * ((s == 0 ? -1f : 1f) * halfW);
                    nrm = -nOut;
                    uv = new Vector2(u, s);
                }
                else
                {
                    float sx = kind == 2 ? -1f : 1f;
                    pt = center + Vector3.right * (sx * halfW) + nOut * ((s == 0 ? 1f : -1f) * halfT);
                    nrm = Vector3.right * sx;
                    uv = new Vector2(u, 0.5f);
                }

                Vector3 bit = Vector3.Cross(nrm, tan3);
                float w = Vector3.Dot(bit, Vector3.right) >= 0f ? 1f : -1f;
                if (kind >= 2) w = 1f;
                buf.V.Add(pt);
                buf.N.Add(nrm);
                buf.T.Add(new Vector4(tan3.x, tan3.y, tan3.z, w));
                buf.UV.Add(uv);
                buf.W.Add(BeltWeight(p));
            }
        }

        /// <summary>Trọng số xương cho điểm xích ở (z, y): đoạn đáy theo 2 bánh chịu lực gần nhất, cung đầu/đuôi và đoạn trên dần về xương neo.</summary>
        public static BoneWeight BeltWeight(Vector2 zy)
        {
            float z = zy.x;
            float y = zy.y;
            float[] zs = TankRunningGearMeshes.RoadWheelZ;
            int last = zs.Length - 1;

            // Hai bánh kẹp hai bên z (kẹp ở hai đầu).
            int lo, hi;
            float k;
            if (z <= zs[0]) { lo = 0; hi = 0; k = 0f; }
            else if (z >= zs[last]) { lo = last; hi = last; k = 0f; }
            else
            {
                lo = 0;
                while (lo < last - 1 && z > zs[lo + 1]) lo++;
                hi = lo + 1;
                k = Mathf.Clamp01((z - zs[lo]) / (zs[hi] - zs[lo]));
            }

            // Phần ôm theo bánh: 1 ở đáy (y ≈ 0,04), giảm dần về 0 khi lên cao 0,7 m.
            float f = Mathf.Clamp01(1f - (y - 0.04f) / 0.70f);
            f = f * f * (3f - 2f * f);

            var w = new BoneWeight();
            w.boneIndex0 = TankRunningGearMeshes.FirstRoadBone + lo;
            w.weight0 = f * (1f - k);
            w.boneIndex1 = TankRunningGearMeshes.FirstRoadBone + hi;
            w.weight1 = f * k;
            w.boneIndex2 = TankRunningGearMeshes.AnchorBone;
            w.weight2 = 1f - f;
            if (lo == hi)
            {
                w.weight0 += w.weight1;
                w.weight1 = 0f;
            }
            return w;
        }

        private static void AddOrientedQuad(Buffers buf, int a, int b, int c, int d)
        {
            // Hướng mặt trước theo pháp tuyến đỉnh: Unity coi mặt thuận chiều kim đồng hồ là mặt trước, pháp tuyến = cross(b-a, c-a).
            Vector3 face = Vector3.Cross(buf.V[b] - buf.V[a], buf.V[c] - buf.V[a]);
            Vector3 want = buf.N[a] + buf.N[b] + buf.N[c] + buf.N[d];
            if (Vector3.Dot(face, want) >= 0f)
            {
                buf.BeltTris.Add(a); buf.BeltTris.Add(b); buf.BeltTris.Add(c);
                buf.BeltTris.Add(a); buf.BeltTris.Add(c); buf.BeltTris.Add(d);
            }
            else
            {
                buf.BeltTris.Add(a); buf.BeltTris.Add(c); buf.BeltTris.Add(b);
                buf.BeltTris.Add(a); buf.BeltTris.Add(d); buf.BeltTris.Add(c);
            }
        }

        /// <summary>Làm tròn góc vòng đa giác kín bằng Chaikin (mỗi lượt cắt góc ở 1/4 và 3/4 mỗi cạnh).</summary>
        private static List<Vector2> SmoothLoop(Vector2[] ctrl, int iterations)
        {
            var cur = new List<Vector2>(ctrl);
            for (int it = 0; it < iterations; it++)
            {
                var next = new List<Vector2>(cur.Count * 2);
                for (int i = 0; i < cur.Count; i++)
                {
                    Vector2 a = cur[i];
                    Vector2 c = cur[(i + 1) % cur.Count];
                    next.Add(Vector2.Lerp(a, c, 0.25f));
                    next.Add(Vector2.Lerp(a, c, 0.75f));
                }
                cur = next;
            }
            return cur;
        }

        private static float LoopLength(List<Vector2> loop)
        {
            float len = 0f;
            for (int i = 0; i < loop.Count; i++) len += Vector2.Distance(loop[i], loop[(i + 1) % loop.Count]);
            return len;
        }

        private static void ResampleLoop(List<Vector2> loop, float length, int n, Vector2[] pos, Vector2[] tan)
        {
            int m = loop.Count;
            var cum = new float[m + 1];
            for (int i = 0; i < m; i++) cum[i + 1] = cum[i] + Vector2.Distance(loop[i], loop[(i + 1) % m]);
            int seg = 0;
            for (int k = 0; k <= n; k++)
            {
                float s = Mathf.Min(length * k / n, length - 1e-5f);
                while (seg < m - 1 && cum[seg + 1] < s) seg++;
                Vector2 a = loop[seg];
                Vector2 c = loop[(seg + 1) % m];
                float segLen = Mathf.Max(1e-5f, cum[seg + 1] - cum[seg]);
                float t = Mathf.Clamp01((s - cum[seg]) / segLen);
                pos[k] = Vector2.Lerp(a, c, t);
            }
            // Điểm cuối trùng điểm đầu (khép vòng, UV tiếp nối nhờ u chạy tới số nguyên lần lặp).
            pos[n] = pos[0];
            // Tiếp tuyến mượt từ hai điểm láng giềng để pháp tuyến không bị khía theo từng cạnh Chaikin.
            for (int k = 0; k < n; k++)
            {
                Vector2 prev = pos[(k + n - 1) % n];
                Vector2 next = pos[(k + 1) % n];
                tan[k] = (next - prev).normalized;
            }
            tan[n] = tan[0];
        }
    }
}

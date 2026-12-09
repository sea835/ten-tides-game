using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Trình dựng mesh thủ tục gộp nhiều chi tiết (hộp vát cạnh, hình thang, ống uốn cong, bánh xe có gai &amp; mâm,
    /// bao cát phồng, decal) thành một Mesh duy nhất theo từng vật liệu để tối ưu draw call.
    /// </summary>
    public sealed class VehicleMeshBuilder
    {
        private readonly List<Vector3> _verts = new List<Vector3>(1024);
        private readonly List<Vector3> _norms = new List<Vector3>(1024);
        private readonly List<Vector2> _uvs = new List<Vector2>(1024);
        private readonly List<int> _tris = new List<int>(2048);

        public void Clear()
        {
            _verts.Clear();
            _norms.Clear();
            _uvs.Clear();
            _tris.Clear();
        }

        public Mesh ToMesh(string name, bool recalculateTangents = true)
        {
            var mesh = new Mesh
            {
                name = name,
                indexFormat = _verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            mesh.SetVertices(_verts);
            mesh.SetNormals(_norms);
            mesh.SetUVs(0, _uvs);
            mesh.SetTriangles(_tris, 0);
            mesh.RecalculateBounds();
            if (recalculateTangents && _verts.Count > 0)
            {
                mesh.RecalculateTangents();
            }
            return mesh;
        }

        public void AddQuad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, AtlasRect uv)
        {
            AddQuadUv(p0, p1, p2, p3, uv.Map(0f, 0f), uv.Map(0f, 1f), uv.Map(1f, 1f), uv.Map(1f, 0f));
        }

        public void AddQuadUv(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3)
        {
            Vector3 n = Vector3.Cross(p1 - p0, p2 - p0).normalized;
            if (n.sqrMagnitude < 1e-8f) n = Vector3.Cross(p2 - p0, p3 - p0).normalized;
            int idx = _verts.Count;
            _verts.Add(p0); _verts.Add(p1); _verts.Add(p2); _verts.Add(p3);
            _norms.Add(n); _norms.Add(n); _norms.Add(n); _norms.Add(n);
            _uvs.Add(uv0); _uvs.Add(uv1); _uvs.Add(uv2); _uvs.Add(uv3);
            _tris.Add(idx); _tris.Add(idx + 1); _tris.Add(idx + 2);
            _tris.Add(idx); _tris.Add(idx + 2); _tris.Add(idx + 3);
        }

        public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, AtlasRect uv)
        {
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            int idx = _verts.Count;
            _verts.Add(a); _verts.Add(b); _verts.Add(c);
            _norms.Add(n); _norms.Add(n); _norms.Add(n);
            _uvs.Add(uv.Map(0f, 0f));
            _uvs.Add(uv.Map(0.5f, 1f));
            _uvs.Add(uv.Map(1f, 0f));
            _tris.Add(idx); _tris.Add(idx + 1); _tris.Add(idx + 2);
        }

        public void AddBox(Vector3 center, Vector3 size, Quaternion rot, AtlasRect uv)
        {
            AddTaperedBox(center, size, size, rot, uv, uv, uv);
        }

        /// <summary>
        /// Khối hộp vát nhẹ 12 cạnh, mặt bên có thể chuyển tiếp bùn->sơn theo chiều cao (`sideUv`), mép vát dùng `bevelUv`.
        /// </summary>
        public void AddBeveledBox(Vector3 center, Vector3 size, float bevel, Quaternion rot, AtlasRect mainUv, AtlasRect bevelUv)
        {
            float b = Mathf.Min(bevel, Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.28f);
            if (b <= 0.004f)
            {
                AddBox(center, size, rot, mainUv);
                return;
            }

            float hx = size.x * 0.5f;
            float hy = size.y * 0.5f;
            float hz = size.z * 0.5f;
            float ix = hx - b;
            float iy = hy - b;
            float iz = hz - b;

            Vector3 T(float x, float y, float z) => center + rot * new Vector3(x, y, z);

            // 6 mặt chính thụt vào.
            // +Z (trước)
            AddQuad(T(-ix, -iy, hz), T(-ix, iy, hz), T(ix, iy, hz), T(ix, -iy, hz), mainUv);
            // -Z (sau)
            AddQuad(T(ix, -iy, -hz), T(ix, iy, -hz), T(-ix, iy, -hz), T(-ix, -iy, -hz), mainUv);
            // +X (phải)
            AddQuad(T(hx, -iy, iz), T(hx, iy, iz), T(hx, iy, -iz), T(hx, -iy, -iz), mainUv);
            // -X (trái)
            AddQuad(T(-hx, -iy, -iz), T(-hx, iy, -iz), T(-hx, iy, iz), T(-hx, -iy, iz), mainUv);
            // +Y (trên)
            AddQuad(T(-ix, hy, iz), T(-ix, hy, -iz), T(ix, hy, -iz), T(ix, hy, iz), mainUv);
            // -Y (dưới)
            AddQuad(T(-ix, -hy, -iz), T(-ix, -hy, iz), T(ix, -hy, iz), T(ix, -hy, -iz), mainUv);

            // 12 cạnh vát 45 độ dùng bevelUv (lộ cạnh mòn).
            // 4 cạnh quanh mặt trên (+Y)
            AddQuad(T(-ix, iy, hz), T(-ix, hy, iz), T(ix, hy, iz), T(ix, iy, hz), bevelUv);
            AddQuad(T(ix, iy, -hz), T(ix, hy, -iz), T(-ix, hy, -iz), T(-ix, iy, -hz), bevelUv);
            AddQuad(T(hx, iy, iz), T(ix, hy, iz), T(ix, hy, -iz), T(hx, iy, -iz), bevelUv);
            AddQuad(T(-hx, iy, -iz), T(-ix, hy, -iz), T(-ix, hy, iz), T(-hx, iy, iz), bevelUv);

            // 4 cạnh quanh mặt dưới (-Y)
            AddQuad(T(ix, -iy, hz), T(ix, -hy, iz), T(-ix, -hy, iz), T(-ix, -iy, hz), bevelUv);
            AddQuad(T(-ix, -iy, -hz), T(-ix, -hy, -iz), T(ix, -hy, -iz), T(ix, -iy, -hz), bevelUv);
            AddQuad(T(hx, -iy, -iz), T(ix, -hy, -iz), T(ix, -hy, iz), T(hx, -iy, iz), bevelUv);
            AddQuad(T(-hx, -iy, iz), T(-ix, -hy, iz), T(-ix, -hy, -iz), T(-hx, -iy, -iz), bevelUv);

            // 4 cạnh đứng góc
            AddQuad(T(ix, -iy, hz), T(ix, iy, hz), T(hx, iy, iz), T(hx, -iy, iz), bevelUv);
            AddQuad(T(-hx, -iy, iz), T(-hx, iy, iz), T(-ix, iy, hz), T(-ix, -iy, hz), bevelUv);
            AddQuad(T(hx, -iy, -iz), T(hx, iy, -iz), T(ix, iy, -hz), T(ix, -iy, -hz), bevelUv);
            AddQuad(T(-ix, -iy, -hz), T(-ix, iy, -hz), T(-hx, iy, -iz), T(-hx, -iy, -iz), bevelUv);

            // 8 góc tam giác vát
            AddTriangle(T(ix, iy, hz), T(ix, hy, iz), T(hx, iy, iz), bevelUv);
            AddTriangle(T(-ix, iy, hz), T(-hx, iy, iz), T(-ix, hy, iz), bevelUv);
            AddTriangle(T(ix, iy, -hz), T(hx, iy, -iz), T(ix, hy, -iz), bevelUv);
            AddTriangle(T(-ix, iy, -hz), T(-ix, hy, -iz), T(-hx, iy, -iz), bevelUv);

            AddTriangle(T(ix, -iy, hz), T(hx, -iy, iz), T(ix, -hy, iz), bevelUv);
            AddTriangle(T(-ix, -iy, hz), T(-ix, -hy, iz), T(-hx, -iy, iz), bevelUv);
            AddTriangle(T(ix, -iy, -hz), T(ix, -hy, -iz), T(hx, -iy, -iz), bevelUv);
            AddTriangle(T(-ix, -iy, -hz), T(-hx, -iy, -iz), T(-ix, -hy, -iz), bevelUv);
        }

        /// <summary>
        /// Hình lăng trụ vát (thân xe, tháp pháo vát cạnh, nắp capo): đáy `botSize` (x, z), đỉnh `topSize` (x, z), cao `size.y`.
        /// Có thể dịch chuyển tâm mặt trên theo (topOffsetX, topOffsetZ) để tạo mũi vát hoặc lưng dốc.
        /// </summary>
        public void AddTaperedBox(
            Vector3 center,
            Vector3 botSize,
            Vector3 topSize,
            Quaternion rot,
            AtlasRect sideUv,
            AtlasRect topUv,
            AtlasRect botUv,
            float topOffsetX = 0f,
            float topOffsetZ = 0f)
        {
            float hy = botSize.y * 0.5f;
            float bx = botSize.x * 0.5f;
            float bz = botSize.z * 0.5f;
            float tx = topSize.x * 0.5f;
            float tz = topSize.z * 0.5f;

            Vector3 P(float x, float y, float z) => center + rot * new Vector3(x, y, z);

            Vector3 b0 = P(-bx, -hy, -bz);
            Vector3 b1 = P(-bx, -hy, bz);
            Vector3 b2 = P(bx, -hy, bz);
            Vector3 b3 = P(bx, -hy, -bz);

            Vector3 t0 = P(-tx + topOffsetX, hy, -tz + topOffsetZ);
            Vector3 t1 = P(-tx + topOffsetX, hy, tz + topOffsetZ);
            Vector3 t2 = P(tx + topOffsetX, hy, tz + topOffsetZ);
            Vector3 t3 = P(tx + topOffsetX, hy, -tz + topOffsetZ);

            // Trên & dưới
            AddQuad(t1, t0, t3, t2, topUv);
            AddQuad(b0, b1, b2, b3, botUv);
            // 4 mặt bên (chú ý chiều UV dọc theo y để bùn dưới chân chuyển lên sơn trên nóc).
            AddQuad(b1, t1, t2, b2, sideUv); // +Z trước
            AddQuad(b3, t3, t0, b0, sideUv); // -Z sau
            AddQuad(b2, t2, t3, b3, sideUv); // +X phải
            AddQuad(b0, t0, t1, b1, sideUv); // -X trái
        }

        /// <summary>
        /// Tạo thân xe/tàu bằng cách nối nhiều mặt cắt dọc (cross-sections) theo trình tự từ sau ra trước.
        /// Mỗi mặt cắt là mảng điểm khép kín cùng số đỉnh theo chiều kim đồng hồ khi nhìn từ trước (+Z).
        /// </summary>
        public void AddLoftedHull(Vector3[][] sections, AtlasRect[] ringUvs, bool capStart, bool capEnd, AtlasRect capUv)
        {
            if (sections == null || sections.Length < 2) return;
            int ringLen = sections[0].Length;

            for (int s = 0; s < sections.Length - 1; s++)
            {
                Vector3[] r0 = sections[s];
                Vector3[] r1 = sections[s + 1];
                AtlasRect uv = ringUvs != null && s < ringUvs.Length ? ringUvs[s] : VehicleAtlasRegions.Armor;

                for (int i = 0; i < ringLen; i++)
                {
                    int next = (i + 1) % ringLen;
                    float u0 = (float)i / ringLen;
                    float u1 = (float)(i + 1) / ringLen;
                    // Đặt mặt cắt theo quy ước clockwise nhìn từ +Z: cạnh i -> next đi lên/sang phải -> r0[i], r0[next], r1[next], r1[i].
                    AddQuadUv(r0[i], r0[next], r1[next], r1[i],
                        uv.Map(u0, 0f), uv.Map(u0, 1f), uv.Map(u1, 1f), uv.Map(u1, 0f));
                }
            }

            if (capStart)
            {
                Vector3[] r = sections[0];
                Vector3 center = Vector3.zero;
                for (int i = 0; i < ringLen; i++) center += r[i];
                center /= ringLen;
                Vector3 avgDir = Vector3.zero;
                for (int i = 0; i < ringLen; i++) avgDir += (sections[1][i] - r[i]);
                Vector3 wantNormal = -avgDir.normalized;
                for (int i = 0; i < ringLen; i++)
                {
                    int next = (i + 1) % ringLen;
                    if (Vector3.Dot(Vector3.Cross(r[i] - center, r[next] - center), wantNormal) >= 0f)
                        AddTriangle(center, r[i], r[next], capUv);
                    else
                        AddTriangle(center, r[next], r[i], capUv);
                }
            }

            if (capEnd)
            {
                int last = sections.Length - 1;
                Vector3[] r = sections[last];
                Vector3 center = Vector3.zero;
                for (int i = 0; i < ringLen; i++) center += r[i];
                center /= ringLen;
                Vector3 avgDir = Vector3.zero;
                for (int i = 0; i < ringLen; i++) avgDir += (r[i] - sections[last - 1][i]);
                Vector3 wantNormal = avgDir.normalized;
                for (int i = 0; i < ringLen; i++)
                {
                    int next = (i + 1) % ringLen;
                    if (Vector3.Dot(Vector3.Cross(r[i] - center, r[next] - center), wantNormal) >= 0f)
                        AddTriangle(center, r[i], r[next], capUv);
                    else
                        AddTriangle(center, r[next], r[i], capUv);
                }
            }
        }

        /// <summary>
        /// Hình trụ / nón cụt trơn dọc trục Y cục bộ, có thể vát hai đầu bằng hai bán kính khác nhau.
        /// </summary>
        public void AddCylinder(
            Vector3 center,
            float radiusBot,
            float radiusTop,
            float length,
            int segs,
            Quaternion rot,
            AtlasRect sideUv,
            AtlasRect capUv,
            bool capBot = true,
            bool capTop = true)
        {
            float hy = length * 0.5f;
            Vector3 dir = rot * Vector3.up;
            Vector3 right = rot * Vector3.right;
            Vector3 fwd = rot * Vector3.forward;

            int baseIdx = _verts.Count;
            for (int i = 0; i <= segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                Vector3 radial = right * ca + fwd * sa;
                Vector3 pBot = center - dir * hy + radial * radiusBot;
                Vector3 pTop = center + dir * hy + radial * radiusTop;

                // Pháp tuyến mượt trên thân trụ nghiêng (slope x tangent hướng ra ngoài theo quy ước bàn tay trái Unity).
                Vector3 slope = (pTop - pBot).normalized;
                Vector3 tangent = -right * sa + fwd * ca;
                Vector3 n = Vector3.Cross(slope, tangent).normalized;
                if (n.sqrMagnitude < 1e-6f) n = radial;

                float u = (float)i / segs;
                _verts.Add(pBot);
                _norms.Add(n);
                _uvs.Add(sideUv.Map(u, 0f));

                _verts.Add(pTop);
                _norms.Add(n);
                _uvs.Add(sideUv.Map(u, 1f));
            }

            for (int i = 0; i < segs; i++)
            {
                int i0 = baseIdx + i * 2;
                int i1 = i0 + 1;
                int i2 = i0 + 2;
                int i3 = i0 + 3;
                // Bên ngoài nhìn vào: i0(dưới) -> i1(trên) -> i3(trên kế) -> i2(dưới kế).
                // Với right=cos, fwd=sin: radial đi từ +X sang +Z (CW quanh +Y).
                _tris.Add(i0); _tris.Add(i1); _tris.Add(i3);
                _tris.Add(i0); _tris.Add(i3); _tris.Add(i2);
            }

            if (capBot && radiusBot > 1e-4f)
            {
                AddCapDisc(center - dir * hy, -dir, right, fwd, radiusBot, segs, invert: true, capUv);
            }
            if (capTop && radiusTop > 1e-4f)
            {
                AddCapDisc(center + dir * hy, dir, right, fwd, radiusTop, segs, invert: false, capUv);
            }
        }

        private void AddCapDisc(Vector3 center, Vector3 normal, Vector3 right, Vector3 fwd, float radius, int segs, bool invert, AtlasRect uv)
        {
            int cIdx = _verts.Count;
            _verts.Add(center);
            _norms.Add(normal);
            _uvs.Add(uv.Map(0.5f, 0.5f));

            for (int i = 0; i <= segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                _verts.Add(center + (right * ca + fwd * sa) * radius);
                _norms.Add(normal);
                _uvs.Add(uv.Map(0.5f + ca * 0.45f, 0.5f + sa * 0.45f));
            }

            bool cwMatchesNormal = Vector3.Dot(Vector3.Cross(right, fwd), normal) > 0f;
            for (int i = 0; i < segs; i++)
            {
                int a = cIdx + 1 + i;
                int b = cIdx + 2 + i;
                if (cwMatchesNormal)
                {
                    _tris.Add(cIdx); _tris.Add(a); _tris.Add(b);
                }
                else
                {
                    _tris.Add(cIdx); _tris.Add(b); _tris.Add(a);
                }
            }
        }

        /// <summary>
        /// Bánh xe / bánh chịu lực hoàn chỉnh: lốp cao su bo vai có gai, mâm thép lõm và trục bu-lông nổi.
        /// Trục bánh xe nằm theo trục X cục bộ khi `rot == Quaternion.identity`.
        /// </summary>
        public void AddWheel(
            Vector3 center,
            float outerRadius,
            float width,
            float rimRadius,
            int segs,
            int lugCount,
            Quaternion rot,
            AtlasRect tireUv,
            AtlasRect rimUv,
            AtlasRect hubUv)
        {
            Quaternion axisRot = rot * Quaternion.Euler(0f, 0f, 90f);
            float hw = width * 0.5f;
            float bevel = Mathf.Min(width * 0.16f, (outerRadius - rimRadius) * 0.25f);
            float midW = hw - bevel;

            // Mặt lốp chính + 2 vai vát của lốp.
            AddCylinder(center, outerRadius, outerRadius, midW * 2f, segs, axisRot, tireUv, tireUv, false, false);
            AddCylinder(center + axisRot * new Vector3(0f, midW + bevel * 0.5f, 0f), outerRadius, outerRadius - bevel, bevel, segs, axisRot, tireUv, tireUv, false, false);
            AddCylinder(center - axisRot * new Vector3(0f, midW + bevel * 0.5f, 0f), outerRadius - bevel, outerRadius, bevel, segs, axisRot, tireUv, tireUv, false, false);

            // Thành hông lốp nối từ vai vào mâm + mâm lõm hai bên.
            Vector3 axle = axisRot * Vector3.up;
            Vector3 uAxis = axisRot * Vector3.right;
            Vector3 vAxis = axisRot * Vector3.forward;

            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 n = axle * side;
                Vector3 sideCenter = center + axle * (side * (midW + bevel));
                Vector3 rimRecessCenter = center + axle * (side * (midW - width * 0.12f));

                // Vòng hông lốp từ (outerRadius - bevel) vào (rimRadius)
                AddAnnulus(sideCenter, rimRecessCenter, outerRadius - bevel, rimRadius, segs, n, tireUv);
                // Mâm thép từ rimRadius vào hub
                float hubR = rimRadius * 0.42f;
                AddAnnulus(rimRecessCenter, rimRecessCenter, rimRadius, hubR, segs, n, rimUv);
                // Nắp trục nổi ở giữa
                AddCylinder(center + axle * (side * (midW * 0.92f)), hubR, hubR * 0.78f, width * 0.12f, Mathf.Max(8, segs / 2), axisRot, hubUv, hubUv, side < 0, side > 0);

                // Các chốt bu-lông quanh mâm
                float lugRing = rimRadius * 0.68f;
                for (int k = 0; k < lugCount; k++)
                {
                    float a = (float)k / lugCount * Mathf.PI * 2f;
                    Vector3 lp = rimRecessCenter + (uAxis * Mathf.Cos(a) + vAxis * Mathf.Sin(a)) * lugRing + n * 0.015f;
                    AddCylinder(lp, rimRadius * 0.08f, rimRadius * 0.07f, 0.03f, 6, axisRot, hubUv, hubUv, side < 0, side > 0);
                }
            }
        }

        private void AddAnnulus(Vector3 outerCenter, Vector3 innerCenter, float rOut, float rIn, int segs, Vector3 normal, AtlasRect uv)
        {
            Vector3 orthoA = Vector3.Cross(normal, Vector3.up);
            if (orthoA.sqrMagnitude < 1e-4f) orthoA = Vector3.Cross(normal, Vector3.forward);
            orthoA.Normalize();
            Vector3 orthoB = Vector3.Cross(normal, orthoA).normalized;

            int baseIdx = _verts.Count;
            for (int i = 0; i <= segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                Vector3 dir = orthoA * Mathf.Cos(a) + orthoB * Mathf.Sin(a);
                float u = (float)i / segs;
                _verts.Add(outerCenter + dir * rOut);
                _norms.Add(normal);
                _uvs.Add(uv.Map(u, 0f));

                _verts.Add(innerCenter + dir * rIn);
                _norms.Add(normal);
                _uvs.Add(uv.Map(u, 1f));
            }

            bool cwMatchesNormal = Vector3.Dot(Vector3.Cross(orthoA, orthoB), normal) > 0f;
            for (int i = 0; i < segs; i++)
            {
                int o0 = baseIdx + i * 2;
                int i0 = o0 + 1;
                int o1 = o0 + 2;
                int i1 = o0 + 3;
                if (cwMatchesNormal)
                {
                    _tris.Add(o0); _tris.Add(i1); _tris.Add(i0);
                    _tris.Add(o0); _tris.Add(o1); _tris.Add(i1);
                }
                else
                {
                    _tris.Add(o0); _tris.Add(i0); _tris.Add(i1);
                    _tris.Add(o0); _tris.Add(i1); _tris.Add(o1);
                }
            }
        }

        /// <summary>
        /// Tạo ống uốn cong liên tục theo đường gấp khúc (dùng cho phao xuồng RHIB, càng đáp trực thăng, khung chống lật).
        /// </summary>
        public void AddSweptTube(Vector3[] points, float[] radii, int segs, bool capEnds, AtlasRect uv)
        {
            if (points == null || points.Length < 2) return;

            int n = points.Length;
            var tangents = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                if (i == 0) tangents[i] = (points[1] - points[0]).normalized;
                else if (i == n - 1) tangents[i] = (points[n - 1] - points[n - 2]).normalized;
                else tangents[i] = (points[i + 1] - points[i - 1]).normalized;
            }

            Vector3 prevN = Vector3.Cross(tangents[0], Vector3.up);
            if (prevN.sqrMagnitude < 1e-4f) prevN = Vector3.Cross(tangents[0], Vector3.right);
            prevN.Normalize();

            int baseIdx = _verts.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 t = tangents[i];
                // Parallel transport để ống không bị xoắn.
                prevN = (prevN - Vector3.Dot(prevN, t) * t);
                if (prevN.sqrMagnitude < 1e-5f)
                {
                    prevN = Vector3.Cross(t, Mathf.Abs(t.y) < 0.9f ? Vector3.up : Vector3.right);
                }
                prevN.Normalize();
                Vector3 b = Vector3.Cross(t, prevN).normalized;
                float r = radii != null && i < radii.Length ? radii[i] : radii[0];
                float vCoord = (float)i / (n - 1);

                for (int j = 0; j <= segs; j++)
                {
                    float a = (float)j / segs * Mathf.PI * 2f;
                    Vector3 dir = prevN * Mathf.Cos(a) + b * Mathf.Sin(a);
                    _verts.Add(points[i] + dir * r);
                    _norms.Add(dir);
                    _uvs.Add(uv.Map((float)j / segs, vCoord));
                }
            }

            int stride = segs + 1;
            for (int i = 0; i < n - 1; i++)
            {
                for (int j = 0; j < segs; j++)
                {
                    int i0 = baseIdx + i * stride + j;
                    int i1 = i0 + 1;
                    int j0 = i0 + stride;
                    int j1 = j0 + 1;
                    _tris.Add(i0); _tris.Add(i1); _tris.Add(j1);
                    _tris.Add(i0); _tris.Add(j1); _tris.Add(j0);
                }
            }

            if (capEnds)
            {
                Vector3 t0 = tangents[0];
                Vector3 n0 = Vector3.Cross(t0, Mathf.Abs(t0.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 b0 = Vector3.Cross(t0, n0).normalized;
                AddCapDisc(points[0], -t0, n0, b0, radii[0], segs, invert: true, uv);

                Vector3 t1 = tangents[n - 1];
                Vector3 n1 = Vector3.Cross(t1, Mathf.Abs(t1.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 b1 = Vector3.Cross(t1, n1).normalized;
                AddCapDisc(points[n - 1], t1, n1, b1, radii[n - 1], segs, invert: false, uv);
            }
        }

        /// <summary>
        /// Bao cát phồng dạng gối mềm với hai đầu túm nhẹ thay cho khối hộp thô cứng.
        /// </summary>
        public void AddPillowBag(Vector3 center, Vector3 size, Quaternion rot, AtlasRect uv)
        {
            const int rings = 6;
            const int segs = 10;
            float hx = size.x * 0.5f;
            float hy = size.y * 0.5f;
            float hz = size.z * 0.5f;

            var sections = new Vector3[rings][];
            var uvs = new AtlasRect[rings - 1];
            float[] xFrac = { -0.98f, -0.78f, -0.32f, 0.32f, 0.78f, 0.98f };
            float[] scaleYZ = { 0.30f, 0.86f, 1.0f, 1.0f, 0.86f, 0.30f };

            for (int r = 0; r < rings; r++)
            {
                sections[r] = new Vector3[segs];
                float x = xFrac[r] * hx;
                float sy = scaleYZ[r] * hy;
                float sz = scaleYZ[r] * hz;
                for (int i = 0; i < segs; i++)
                {
                    float a = (float)i / segs * Mathf.PI * 2f;
                    // Dạng gối chữ nhật bo tròn góc; góc tăng từ +Y sang +Z để mặt bên hướng ngoài theo quy ước bàn tay trái.
                    float ca = Mathf.Cos(a);
                    float sa = Mathf.Sin(a);
                    float y = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), 0.72f) * sy;
                    float z = Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), 0.72f) * sz;
                    sections[r][i] = center + rot * new Vector3(x, y, z);
                }
                if (r < rings - 1) uvs[r] = uv;
            }

            AddLoftedHull(sections, uvs, capStart: true, capEnd: true, uv);
        }
    }
}

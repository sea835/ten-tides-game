using System;
using System.IO;
using UnityEditor;
using TenTides.Character;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// W23 chars: độ cũ/bẩn/AO nướng vào albedo bộ đồ + da (không thêm shader). Mỗi điểm ảnh UV lấy giá trị từ đỉnh lưới thân
    /// (BakeMesh ở tư thế nghỉ, toạ độ gốc lính): bẩn bùn dày dần từ giày lên gối, AO ở nách/khuỷu/gối/háng/thắt lưng;
    /// da: má, mũi, tai, bàn tay đỏ hơn. Mọi thứ bọc try/catch: lỗi thì bỏ lớp cũ, không làm hỏng bản bake gốc.
    /// Chạy lại <see cref="Bake"/> (suit + gear) và <see cref="BakeSkin"/> để sinh PNG; skin_base.png giữ da gốc nên chạy lại không chồng lớp.
    /// </summary>
    public static partial class SoldierLookBake
    {
        private const string SoldierPrefab = "Assets/Prefabs/Soldier.prefab";
        private const string SkinMatPath = MatDir + "/Human_body.mat";
        private const int SuitSlot = 4, SkinSlot = 1; // ô vật liệu trong Soldier.prefab (SoldierShots.SuitIndex)

        /// <summary>Độ nhám da (roughnessFactor của vật liệu glTF) → smoothness 0,40.</summary>
        public const float SkinRoughness = 0.6f;

        // ------------------------------------------------------------------ lớp bám lên albedo bộ đồ

        private static Color[] s_suitWear;
        private static bool s_suitWearTried;

        /// <summary>Nhân AO, trộn bụi bẩn vào albedo bộ đồ (UV thân, không dùng cho tay áo góc 1).</summary>
        private static Color[] WearSuit(Color[] albedo)
        {
            if (!s_suitWearTried)
            {
                s_suitWearTried = true;
                try
                {
                    s_suitWear = RasterBody(SuitSlot, Size, Size, new Color(1f, 0f, 0f, 0f), SuitAttr);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[SoldierLookBake] bỏ lớp cũ/bẩn bộ đồ: " + e.Message);
                }
            }

            Color[] w = s_suitWear;
            if (w == null || w.Length != albedo.Length) return albedo;
            Color mud = new Color(0.12f, 0.085f, 0.055f);
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int i = y * Size + x;
                    Color m = w[i];
                    float ao = m.r, dirt = m.g;
                    if (ao >= 0.999f && dirt <= 0.001f) continue;
                    float splash = Mathf.Clamp(0.45f + 1.1f * Fbm((x + 0.5f) / Size, (y + 0.5f) / Size, 20, 9001), 0f, 1.4f);
                    float d = Mathf.Clamp01(dirt * splash);
                    Color lin = albedo[i].linear;
                    lin = Color.Lerp(lin, lin * 0.45f + mud * 0.55f, d) * ao;
                    Color c = lin.gamma;
                    c.a = albedo[i].a;
                    albedo[i] = c;
                }
            }

            return albedo;
        }

        private static float Blob(Vector3 p, Vector3 c, float r)
        {
            float d2 = (p - c).sqrMagnitude;
            return Mathf.Exp(-d2 / (r * r));
        }

        private static Vector3 JointPos(Transform root, string bone)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == bone) return root.InverseTransformPoint(t.position);
            }

            return new Vector3(0f, -9f, 0f); // thiếu xương: blob rơi ra ngoài thân, không ảnh hưởng
        }

        /// <summary>(r = hệ số AO 0..1, g = lượng bẩn 0..1) theo vị trí/pháp tuyến đỉnh trong toạ độ gốc lính (mét, chân ở y = 0).</summary>
        private static Func<Vector3, Vector3, Color> SuitAttr(Transform root)
        {
            Vector3 shL = JointPos(root, "upper_L"), shR = JointPos(root, "upper_R");
            Vector3 elL = JointPos(root, "fore_L"), elR = JointPos(root, "fore_R");
            Vector3 knL = JointPos(root, "shin_L"), knR = JointPos(root, "shin_R");
            Vector3 hip = JointPos(root, "hips"), waist = JointPos(root, "torso");
            Vector3 pit = new Vector3(0f, -0.07f, 0f);
            return (p, n) =>
            {
                float ao = 1f;
                ao *= 1f - 0.36f * Blob(p, shL + pit, 0.085f);
                ao *= 1f - 0.36f * Blob(p, shR + pit, 0.085f);
                ao *= 1f - 0.26f * Blob(p, elL, 0.07f);
                ao *= 1f - 0.26f * Blob(p, elR, 0.07f);
                ao *= 1f - 0.20f * Blob(p, knL, 0.09f);
                ao *= 1f - 0.20f * Blob(p, knR, 0.09f);
                ao *= 1f - 0.30f * Blob(p, hip + new Vector3(0f, -0.06f, 0f), 0.10f);
                float band = (p.y - waist.y) / 0.035f;
                ao *= 1f - 0.18f * Mathf.Exp(-band * band);

                float h01 = Mathf.Clamp01(p.y / 0.65f);
                float dirt = (1f - h01 * h01 * (3f - 2f * h01)) * 0.8f; // đậm ở giày, tắt dần quanh đầu gối
                dirt += 0.22f * (Blob(p, knL + new Vector3(0f, 0f, 0.06f), 0.10f) + Blob(p, knR + new Vector3(0f, 0f, 0.06f), 0.10f));
                dirt += 0.12f * (Blob(p, elL, 0.08f) + Blob(p, elR, 0.08f));
                return new Color(Mathf.Clamp01(ao), Mathf.Clamp01(dirt), 0f, 1f);
            };
        }

        // ------------------------------------------------------------------ nướng thuộc tính đỉnh → UV

        /// <summary>
        /// Rải thuộc tính đỉnh của một ô vật liệu lên ảnh w×h theo UV0 (nội suy trọng tâm), nới 4 điểm ảnh ra mép để khỏi lộ đường nối.
        /// Điểm ảnh không phủ giữ neutral. Ảnh dùng cùng quy ước chỉ số với bake: hàng y = v·h.
        /// </summary>
        private static Color[] RasterBody(int slot, int w, int h, Color neutral, Func<Transform, Func<Vector3, Vector3, Color>> make)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefab);
            if (prefab == null) throw new InvalidOperationException("thiếu " + SoldierPrefab);
            GameObject go = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            go.hideFlags = HideFlags.HideAndDontSave;
            var baked = new Mesh();
            try
            {
                var smr = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (smr == null) throw new InvalidOperationException("Soldier.prefab không có SkinnedMeshRenderer");
                smr.BakeMesh(baked, false);
                if (slot >= baked.subMeshCount) throw new InvalidOperationException("không có submesh " + slot);
                Vector3[] v = baked.vertices, nrm = baked.normals;
                Vector2[] uv = baked.uv;
                if (uv.Length != v.Length || nrm.Length != v.Length) throw new InvalidOperationException("lưới thiếu UV/pháp tuyến");
                Transform st = smr.transform, rt = go.transform;
                for (int i = 0; i < v.Length; i++)
                {
                    v[i] = rt.InverseTransformPoint(st.TransformPoint(v[i]));
                    nrm[i] = rt.InverseTransformDirection(st.TransformDirection(nrm[i]));
                }

                Func<Vector3, Vector3, Color> attr = make(rt);
                var vc = new Color[v.Length];
                for (int i = 0; i < v.Length; i++) vc[i] = attr(v[i], nrm[i]);

                var o = new Color[w * h];
                var covered = new bool[w * h];
                for (int i = 0; i < o.Length; i++) o[i] = neutral;
                int[] tris = baked.GetTriangles(slot);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    Vector2 pa = new Vector2(uv[a].x * w, uv[a].y * h), pb = new Vector2(uv[b].x * w, uv[b].y * h), pc = new Vector2(uv[c].x * w, uv[c].y * h);
                    float den = (pb.y - pc.y) * (pa.x - pc.x) + (pc.x - pb.x) * (pa.y - pc.y);
                    if (Mathf.Abs(den) < 1e-9f) continue;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.x, Mathf.Min(pb.x, pc.x)))), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(pa.x, Mathf.Max(pb.x, pc.x))));
                    int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.y, Mathf.Min(pb.y, pc.y)))), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(pa.y, Mathf.Max(pb.y, pc.y))));
                    for (int y = y0; y <= y1; y++)
                    {
                        for (int x = x0; x <= x1; x++)
                        {
                            float qx = x + 0.5f, qy = y + 0.5f;
                            float l0 = ((pb.y - pc.y) * (qx - pc.x) + (pc.x - pb.x) * (qy - pc.y)) / den;
                            float l1 = ((pc.y - pa.y) * (qx - pc.x) + (pa.x - pc.x) * (qy - pc.y)) / den;
                            float l2 = 1f - l0 - l1;
                            const float eps = -0.02f;
                            if (l0 < eps || l1 < eps || l2 < eps) continue;
                            int idx = y * w + x;
                            o[idx] = vc[a] * l0 + vc[b] * l1 + vc[c] * l2;
                            covered[idx] = true;
                        }
                    }
                }

                for (int pass = 0; pass < 4; pass++)
                {
                    var add = new System.Collections.Generic.List<int>();
                    var val = new System.Collections.Generic.List<Color>();
                    for (int y = 0; y < h; y++)
                    {
                        for (int x = 0; x < w; x++)
                        {
                            int idx = y * w + x;
                            if (covered[idx]) continue;
                            for (int dy = -1; dy <= 1; dy++)
                            {
                                for (int dx = -1; dx <= 1; dx++)
                                {
                                    int nx = x + dx, ny = y + dy;
                                    if (nx < 0 || ny < 0 || nx >= w || ny >= h || !covered[ny * w + nx]) continue;
                                    add.Add(idx);
                                    val.Add(o[ny * w + nx]);
                                    dy = 2;
                                    break;
                                }
                            }
                        }
                    }

                    for (int k = 0; k < add.Count; k++)
                    {
                        o[add[k]] = val[k];
                        covered[add[k]] = true;
                    }
                }

                return o;
            }
            finally
            {
                Object.DestroyImmediate(baked);
                Object.DestroyImmediate(go);
            }
        }

        // ------------------------------------------------------------------ giáp/mũ: sờn mép, trầy

        /// <summary>Thêm vết sờn ở mép ô và các đốm trầy thưa lên màu gốc của ô trang bị (ô băng phe và kính giữ nguyên).</summary>
        private static Color Worn(Color c, int tile, float lu, float lv, int x, int y)
        {
            if (tile == GearTile.Lens || tile == GearTile.Team || tile == GearTile.Skin) return c;
            float edge = 1f - Mathf.Min(Mathf.Min(lu, 1f - lu), Mathf.Min(lv, 1f - lv)) * 2f;
            float speck = Mathf.Clamp01((Fbm(x / (float)Size, y / (float)Size, 64, 7100 + tile) - 0.62f) * 6f);
            float rim = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((edge - 0.86f) / 0.14f));
            float wgt = Mathf.Clamp01(speck * 0.55f + rim * 0.45f);
            bool hard = tile == GearTile.Polymer || tile == GearTile.Metal;
            Color lin = c.linear;
            Color worn = hard ? Color.Lerp(lin, new Color(0.17f, 0.17f, 0.17f), 0.55f) : lin * 1.35f + new Color(0.02f, 0.018f, 0.014f);
            Color o = Color.Lerp(lin, worn, wgt * 0.5f).gamma;
            o.a = c.a;
            return o;
        }

        // ------------------------------------------------------------------ da

        /// <summary>
        /// Da người: má/mũi/tai/bàn tay đỏ hơn, lỗ chân lông mịn. Nguồn là skin_base.png (chụp từ texture gốc của vật liệu lần đầu),
        /// ghi ra skin_albedo.png và gán vào baseColorTexture của Human_body.mat; roughness <see cref="SkinRoughness"/>.
        /// Chạy: unity_exec.sh $PWD TenTides.EditorTools.Shots.SoldierLookBake.BakeSkin
        /// </summary>
        public static void BakeSkin()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(SkinMatPath);
            if (mat == null) { Debug.LogWarning("[SoldierLookBake] thiếu " + SkinMatPath); return; }
            string basePath = TexDir + "/skin_base.png", outPath = TexDir + "/skin_albedo.png";
            if (!File.Exists(basePath))
            {
                Texture src = mat.GetTexture("baseColorTexture");
                if (src == null) { Debug.LogWarning("[SoldierLookBake] Human_body.mat chưa có baseColorTexture"); return; }
                int w0 = Mathf.Min(src.width, 1024), h0 = Mathf.Min(src.height, 1024); // SoldierGearTests: texture lính ≤ 1024
                var rt = RenderTexture.GetTemporary(w0, h0, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(src, rt);
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                var cap = new Texture2D(w0, h0, TextureFormat.RGBA32, false, false);
                cap.ReadPixels(new Rect(0, 0, w0, h0), 0, 0);
                cap.Apply();
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                Directory.CreateDirectory(TexDir);
                File.WriteAllBytes(basePath, cap.EncodeToPNG());
                Object.DestroyImmediate(cap);
                AssetDatabase.ImportAsset(basePath, ImportAssetOptions.ForceSynchronousImport);
            }

            var baseImg = new Texture2D(2, 2, TextureFormat.RGBA32, false, false) { hideFlags = HideFlags.HideAndDontSave };
            baseImg.LoadImage(File.ReadAllBytes(basePath), false);
            int w = baseImg.width, h = baseImg.height;
            if (w > 1024 || h > 1024)
            {
                // skin_base.png cũ lớn hơn giới hạn: hạ về ≤ 1024 và ghi đè để lần sau không phải làm lại.
                int nw = Mathf.Min(w, 1024), nh = Mathf.Min(h, 1024);
                var small = new Texture2D(nw, nh, TextureFormat.RGBA32, false, false) { hideFlags = HideFlags.HideAndDontSave };
                for (int y = 0; y < nh; y++)
                    for (int x = 0; x < nw; x++)
                        small.SetPixel(x, y, baseImg.GetPixelBilinear((x + 0.5f) / nw, (y + 0.5f) / nh));
                small.Apply();
                File.WriteAllBytes(basePath, small.EncodeToPNG());
                Object.DestroyImmediate(small);
                Object.DestroyImmediate(baseImg);
                baseImg = new Texture2D(2, 2, TextureFormat.RGBA32, false, false) { hideFlags = HideFlags.HideAndDontSave };
                baseImg.LoadImage(File.ReadAllBytes(basePath), false);
                w = baseImg.width;
                h = baseImg.height;
            }

            CapImport(basePath);
            Color[] px = baseImg.GetPixels();
            Color[] soft = BoxBlur(px, w, h, 2), low = BoxBlur(px, w, h, 9);
            Object.DestroyImmediate(baseImg);

            Color[] mask = null;
            try
            {
                mask = RasterBody(SkinSlot, w, h, new Color(0f, 0f, 0f, 0f), SkinAttr);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SoldierLookBake] da: bỏ mặt nạ vùng đỏ: " + e.Message);
            }

            var o = new Color[px.Length];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    float red = mask != null ? mask[i].r : 0f; // r = mức đỏ, g = tối thêm
                    float shade = mask != null ? 1f - mask[i].g : 1f;
                    // Da gốc (MakeHuman) có hạt lốm đốm như râu ở má/cằm: làm mịn vùng đầu, thêm nhiễu cực nhẹ tần số thấp.
                    float face = mask != null ? mask[i].b : 0f;
                    Color src = Color.Lerp(px[i], DeSpeckle(soft[i], low[i]), 0.92f * face);
                    float pore = 0.99f + 0.02f * Fbm((x + 0.5f) / w, (y + 0.5f) / h, 32, 3303);
                    Color lin = src.linear;
                    lin = new Color(lin.r * (1f + 0.20f * red), lin.g * (1f - 0.20f * red), lin.b * (1f - 0.20f * red)) * (pore * shade);
                    Color c = lin.gamma;
                    c.a = px[i].a;
                    o[i] = c;
                }
            }

            var outTex = new Texture2D(w, h, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave };
            outTex.SetPixels(o);
            outTex.Apply();
            File.WriteAllBytes(outPath, outTex.EncodeToPNG());
            Object.DestroyImmediate(outTex);
            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(outPath);
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.mipmapEnabled = true;
            ti.maxTextureSize = 1024;
            ti.anisoLevel = 4;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();

            mat.SetTexture("baseColorTexture", AssetDatabase.LoadAssetAtPath<Texture2D>(outPath));
            if (mat.HasProperty("roughnessFactor")) mat.SetFloat("roughnessFactor", SkinRoughness);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SoldierLookBake] BakeSkin xong {w}×{h}, mặt nạ vùng đỏ: {(mask != null ? "có" : "KHÔNG")}");
        }

        /// <summary>Biên độ dưới mức này quanh nền mịn bị coi là đốm/râu của texture gốc; mắt, môi, lỗ mũi (biên độ lớn) giữ nguyên.</summary>
        private const float SpeckleCut = 0.045f;

        /// <summary>Nền tần số thấp + phần chi tiết đã trừ ngưỡng (soft threshold): bỏ đốm li ti, giữ nét lớn và sắc da tự nhiên.</summary>
        private static Color DeSpeckle(Color mid, Color low)
        {
            return new Color(Cut(low.r, mid.r), Cut(low.g, mid.g), Cut(low.b, mid.b), mid.a);
        }

        private static float Cut(float low, float mid)
        {
            float d = mid - low, a = Mathf.Abs(d) - SpeckleCut;
            return a <= 0f ? low : low + Mathf.Sign(d) * a;
        }

        private static void CapImport(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null || ti.maxTextureSize <= 1024) return;
            ti.maxTextureSize = 1024;
            ti.SaveAndReimport();
        }

        /// <summary>Làm mờ hộp tách được (hai lượt ngang/dọc), bán kính r điểm ảnh; mép lấy điểm ảnh sát biên.</summary>
        private static Color[] BoxBlur(Color[] src, int w, int h, int r)
        {
            var tmp = new Color[src.Length];
            var dst = new Color[src.Length];
            float inv = 1f / (2 * r + 1);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color a = Color.clear;
                    for (int k = -r; k <= r; k++) a += src[y * w + Mathf.Clamp(x + k, 0, w - 1)];
                    tmp[y * w + x] = a * inv;
                }

            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color a = Color.clear;
                    for (int k = -r; k <= r; k++) a += tmp[Mathf.Clamp(y + k, 0, h - 1) * w + x];
                    dst[y * w + x] = a * inv;
                }

            return dst;
        }

        /// <summary>(r = mức đỏ 0..1, g = tối thêm 0..1, b = vùng đầu để làm mịn) cho da: má, mũi, tai, bàn tay; cổ tối nhẹ.</summary>
        private static Func<Vector3, Vector3, Color> SkinAttr(Transform root)
        {
            Vector3 hc = JointPos(root, "head") + new Vector3(0f, 0.12f, 0f); // cùng tâm đầu với SoldierAnimator.NotifyShot
            Vector3 hL = JointPos(root, "hand_L"), hR = JointPos(root, "hand_R");
            return (p, n) =>
            {
                Vector3 r = p - hc;
                float red = 0f;
                red += 0.65f * (Blob(r, new Vector3(0.055f, -0.03f, 0.07f), 0.045f) + Blob(r, new Vector3(-0.055f, -0.03f, 0.07f), 0.045f));
                red += 0.55f * Blob(r, new Vector3(0f, -0.035f, 0.10f), 0.03f);
                red += 0.45f * (Blob(r, new Vector3(0.085f, -0.01f, -0.01f), 0.035f) + Blob(r, new Vector3(-0.085f, -0.01f, -0.01f), 0.035f));
                red += 0.40f * (Blob(p, hL, 0.07f) + Blob(p, hR, 0.07f));
                float shade = 0.08f * Mathf.Clamp01((hc.y - 0.08f - p.y) / 0.03f) * Mathf.Clamp01((p.y - (hc.y - 0.24f)) / 0.03f); // dưới hàm, mép mềm (không hằn khối chữ nhật)
                float face = Mathf.Clamp01(Blob(r, new Vector3(0f, 0f, 0.02f), 0.17f) * 1.6f + (Blob(p, hL, 0.09f) + Blob(p, hR, 0.09f)) * 1.6f); // đầu (không tới vai) + bàn tay
                return new Color(Mathf.Clamp01(red), shade, face, 1f);
            };
        }
    }
}

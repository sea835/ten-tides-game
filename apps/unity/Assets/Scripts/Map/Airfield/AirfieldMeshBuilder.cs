using System;
using System.Collections.Generic;
using TenTides.Settings;
using TenTides.WreckSmoke;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map.Airfield
{
    /// <summary>
    /// Nguồn vật liệu PBR có sẵn trong repo (PuddleLit + phong hoá theo mét) và vật liệu kính / đèn phát sáng.
    /// Giới hạn tối đa 4 submesh (draw call) cho mỗi công trình.
    /// </summary>
    internal sealed class AirfieldMaterials
    {
        private readonly MapLoader.BoxMaterialCache _cache;
        private readonly LoadedMap _loaded;
        private readonly Dictionary<string, Material> _custom = new Dictionary<string, Material>(StringComparer.Ordinal);
        private Texture2D _flatNormal;
        private Texture2D _uniformGloss;

        public AirfieldMaterials(MapVisualOptions options, LoadedMap loaded)
        {
            _loaded = loaded;
            _cache = new MapLoader.BoxMaterialCache(ShaderLibrary.ResolveLit(), options, loaded);
        }

        public static MapVisualOptions Wrap(IReadOnlyDictionary<string, Material> surfaceMaterials)
        {
            if (surfaceMaterials == null) return null;
            if (surfaceMaterials is Dictionary<string, Material> dict)
                return new MapVisualOptions { BoxMaterials = dict };
            var copy = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (var kv in surfaceMaterials) copy[kv.Key] = kv.Value;
            return new MapVisualOptions { BoxMaterials = copy };
        }

        public Material Surface(string matKey, string tint = null) => _cache.Get(matKey, tint);

        public Material Glass()
        {
            if (_custom.TryGetValue("glass", out Material m)) return m;
            Shader lit = ShaderLibrary.ResolveLit();
            m = new Material(lit) { name = "Airfield_Glass", enableInstancing = true };
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetColor("_BaseColor", new Color(0.11f, 0.21f, 0.27f, 0.45f));
            m.SetFloat("_Smoothness", 0.88f);
            m.SetFloat("_Metallic", 0.12f);
            _loaded?.TrackAsset(m);
            _custom["glass"] = m;
            return m;
        }

        public Material Emissive(string key, Color hdrColor)
        {
            if (_custom.TryGetValue(key, out Material m)) return m;
            Shader unlit = ShaderLibrary.ResolveUnlit();
            m = new Material(unlit) { name = "Airfield_" + key, enableInstancing = true };
            m.SetColor("_BaseColor", hdrColor);
            _loaded?.TrackAsset(m);
            _custom[key] = m;
            return m;
        }

        public Material EmissivePalette(string key, Texture2D palette, Color hdrMultiplier)
        {
            if (_custom.TryGetValue(key, out Material m)) return m;
            Shader unlit = ShaderLibrary.ResolveUnlit();
            m = new Material(unlit) { name = "Airfield_" + key, enableInstancing = true };
            if (palette != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", palette);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", palette);
            }
            m.SetColor("_BaseColor", hdrMultiplier);
            _loaded?.TrackAsset(m);
            _custom[key] = m;
            return m;
        }

        /// <summary>
        /// Tạo vật liệu sơn từ bản sao vật liệu nền (giữ nguyên shader + biến thể build), thay vân vẽ riêng
        /// để tránh loang bê tông trên vỏ thép hoặc ống vải.
        /// </summary>
        public Material CreatePaintedSurface(
            string key, string baseMatKey, Texture2D baseMap, Color baseColor,
            float smoothness = 0.28f, float metallic = 0.12f,
            float macroStrength = 0.08f, float dirtStrength = 0.35f,
            float streakStrength = 0.20f, float mossStrength = 0f, float edgeWear = 0.12f)
        {
            if (_custom.TryGetValue(key, out Material existing)) return existing;
            Material src = Surface(baseMatKey, null);
            Material m = src != null
                ? new Material(src) { name = "Airfield_" + key, enableInstancing = true }
                : new Material(ShaderLibrary.ResolveLit()) { name = "Airfield_" + key, enableInstancing = true };

            if (_flatNormal == null) _flatNormal = MakeSolidTex("Airfield_FlatNrm", new Color(0.5f, 0.5f, 1f, 1f), true);
            if (_uniformGloss == null) _uniformGloss = MakeSolidTex("Airfield_UniformGloss", new Color(0.25f, 0.25f, 0.25f, 1f), true);

            if (baseMap != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", baseMap);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", baseMap);
            }
            if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", _flatNormal);
            if (m.HasProperty("_DetailAlbedoMap")) m.SetTexture("_DetailAlbedoMap", Texture2D.linearGrayTexture);
            if (m.HasProperty("_MetallicGlossMap")) m.SetTexture("_MetallicGlossMap", _uniformGloss);
            if (m.HasProperty("_OcclusionMap")) m.SetTexture("_OcclusionMap", Texture2D.whiteTexture);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_TT_MacroStrength")) m.SetFloat("_TT_MacroStrength", macroStrength);
            if (m.HasProperty("_TT_DirtStrength")) m.SetFloat("_TT_DirtStrength", dirtStrength);
            if (m.HasProperty("_TT_StreakStrength")) m.SetFloat("_TT_StreakStrength", streakStrength);
            if (m.HasProperty("_TT_MossStrength")) m.SetFloat("_TT_MossStrength", mossStrength);
            if (m.HasProperty("_TT_EdgeWear")) m.SetFloat("_TT_EdgeWear", edgeWear);

            _loaded?.TrackAsset(m);
            _custom[key] = m;
            return m;
        }

        public Material RunwayHalo()
        {
            if (_custom.TryGetValue("runway_halo", out Material existing)) return existing;
            Material baseGlow = CombatFxAssets.Mat(CombatFxAssets.GlowView);
            Material m;
            if (baseGlow != null)
            {
                m = new Material(baseGlow) { name = "Airfield_RunwayHalo", enableInstancing = false };
            }
            else
            {
                Shader s = ShaderLibrary.ResolveParticlesUnlit();
                m = new Material(s) { name = "Airfield_RunwayHalo", enableInstancing = false };
                Texture2D glowTex = BuildRadialGlowTexture(64);
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", glowTex);
                m.mainTexture = glowTex;
                if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
                if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 2f);
                if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.One);
                if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
                if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
                if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }

            // Cường độ ~0,46 (giảm ~6 lần so với 2,8) để giữ màu trắng ấm / xanh lá / đỏ bão hoà, không cháy trắng.
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.46f, 0.46f, 0.46f, 1f));
            if (m.HasProperty("_Color")) m.SetColor("_Color", new Color(0.46f, 0.46f, 0.46f, 1f));
            m.renderQueue = (int)RenderQueue.Transparent + 10;
            _loaded?.TrackAsset(m);
            _custom["runway_halo"] = m;
            return m;
        }

        private Texture2D MakeSolidTex(string name, Color c, bool linear)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false, linear) { name = name };
            t.SetPixel(0, 0, c);
            t.Apply(false, true);
            _loaded?.TrackAsset(t);
            return t;
        }

        private Texture2D BuildRadialGlowTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Airfield_RadialGlow",
                wrapMode = TextureWrapMode.Clamp,
            };
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - c) / c;
                    float dy = (y - c) / c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float core = Mathf.Exp(-d * d * 18f);
                    float halo = Mathf.Exp(-d * d * 4.5f) * 0.55f;
                    float a = Mathf.Clamp01(core + halo) * Mathf.Clamp01(1.25f * (1f - d));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _loaded?.TrackAsset(tex);
            return tex;
        }
    }

    /// <summary>
    /// Bộ dựng lưới gộp theo vật liệu (tối đa 4 submesh), ghi đủ UV theo mét (2 m/ô), UV3 cạnh hộp và UV4 loại
    /// phong hoá để shader PuddleLit vẽ bẩn chân tường, gỉ, vệt nước chảy và cạnh mòn đồng bộ với công trình khác.
    /// </summary>
    internal sealed class AirfieldMeshBuilder
    {
        public const int MaxDrawCalls = 4;

        private readonly List<Vector3> _verts = new List<Vector3>(1024);
        private readonly List<Vector3> _norms = new List<Vector3>(1024);
        private readonly List<Vector4> _tans = new List<Vector4>(1024);
        private readonly List<Vector2> _uvs = new List<Vector2>(1024);
        private readonly List<Vector4> _edges = new List<Vector4>(1024);
        private readonly List<Vector2> _kinds = new List<Vector2>(1024);
        private readonly List<Material> _mats = new List<Material>(MaxDrawCalls);
        private readonly List<List<int>> _tris = new List<List<int>>(MaxDrawCalls);

        private readonly int _maxSlots;

        public AirfieldMeshBuilder(int maxSlots = MaxDrawCalls) => _maxSlots = maxSlots;

        public int AddSlot(Material mat)
        {
            for (int i = 0; i < _mats.Count; i++)
                if (ReferenceEquals(_mats[i], mat)) return i;
            if (_mats.Count >= _maxSlots)
                throw new InvalidOperationException($"Vượt quá giới hạn {_maxSlots} draw call.");
            _mats.Add(mat);
            _tris.Add(new List<int>(512));
            return _mats.Count - 1;
        }

        public static Vector3 ContentToUnity(float x, float y, float z) => new Vector3(-x, y, z);

        public static BoxPlacement Box(
            float x, float y, float z, float w, float h, float d,
            string mat, string tint = null, float rot = 0f, float pitch = 0f, bool solid = true, string part = null)
        {
            return new BoxPlacement
            {
                x = x,
                y = y,
                z = z,
                w = w,
                h = h,
                d = d,
                rot = rot,
                pitch = pitch,
                mat = mat,
                tint = tint,
                solid = solid,
                part = part,
            };
        }

        /// <summary>Tạo BoxCollider đúng quy ước MapLoader (không dùng MeshCollider).</summary>
        public static void CreateColliders(Transform parent, IReadOnlyList<BoxPlacement> boxes, int layer = -1)
        {
            if (parent == null || boxes == null) return;
            var root = new GameObject("Colliders").transform;
            if (layer >= 0) root.gameObject.layer = layer;
            root.SetParent(parent, false);
            for (int i = 0; i < boxes.Count; i++)
            {
                BoxPlacement b = boxes[i];
                var go = new GameObject($"Col_{i}");
                if (layer >= 0) go.layer = layer;
                go.transform.SetParent(root, false);
                go.transform.localPosition = ContentToUnity(b.x, b.y, b.z);
                go.transform.localRotation = MapLoader.BoxRotation(b);
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.size = new Vector3(b.w, b.h, b.d);
                bc.enabled = b.solid;
            }
        }

        /// <summary>Thêm khối hộp theo toạ độ content, giữ UV mét và cạnh hộp cho PuddleLit.</summary>
        public void AddContentBox(int slot, BoxPlacement b, float seed = 0.17f, int topSlot = -1)
        {
            AddBox(slot, ContentToUnity(b.x, b.y, b.z), new Vector3(b.w, b.h, b.d),
                MapLoader.BoxRotation(b), MapLoader.WeatherKind(b.mat), seed, topSlot);
        }

        public void AddBox(
            int slot, Vector3 center, Vector3 size, Quaternion rot,
            int weatherKind, float seed = 0.17f, int topSlot = -1)
        {
            for (int f = 0; f < 6; f++)
            {
                Vector3 n = rot * MapLoader.CubeFaceNormals[f];
                Vector3 uDir = rot * MapLoader.FaceAxisU[f];
                Vector3 vDir = rot * MapLoader.FaceAxisV[f];
                float handed = Vector3.Dot(Vector3.Cross(n, uDir), vDir) < 0f ? -1f : 1f;
                var tan = new Vector4(uDir.x, uDir.y, uDir.z, handed);
                float fw = Mathf.Abs(Vector3.Dot(size, MapLoader.FaceAxisU[f]));
                float fh = Mathf.Abs(Vector3.Dot(size, MapLoader.FaceAxisV[f]));
                int target = (topSlot >= 0 && n.y > 0.7f) ? topSlot : slot;
                List<int> tris = _tris[target];
                int q = _verts.Count;
                var kind = new Vector2(weatherKind, seed);

                for (int c = 0; c < 4; c++)
                {
                    Vector3 p = center + rot * Vector3.Scale(MapLoader.CubeFaceCorners[f, c], size);
                    _verts.Add(p);
                    _norms.Add(n);
                    _tans.Add(tan);
                    _uvs.Add(new Vector2(Vector3.Dot(p, uDir), Vector3.Dot(p, vDir)) / MapLoader.SurfaceTileMeters);
                    _edges.Add(new Vector4(
                        (Vector3.Dot(MapLoader.CubeFaceCorners[f, c], MapLoader.FaceAxisU[f]) + 0.5f) * fw,
                        (Vector3.Dot(MapLoader.CubeFaceCorners[f, c], MapLoader.FaceAxisV[f]) + 0.5f) * fh,
                        fw, fh));
                    _kinds.Add(kind);
                }

                tris.Add(q); tris.Add(q + 1); tris.Add(q + 2);
                tris.Add(q); tris.Add(q + 2); tris.Add(q + 3);
            }
        }

        /// <summary>Thêm khối hộp với UV cố định (dùng cho đèn nhiều màu chung bảng màu).</summary>
        public void AddBoxConstUV(
            int slot, Vector3 center, Vector3 size, Quaternion rot,
            Vector2 uvConst, int weatherKind, float seed)
        {
            for (int f = 0; f < 6; f++)
            {
                Vector3 n = rot * MapLoader.CubeFaceNormals[f];
                Vector3 uDir = rot * MapLoader.FaceAxisU[f];
                Vector3 vDir = rot * MapLoader.FaceAxisV[f];
                float handed = Vector3.Dot(Vector3.Cross(n, uDir), vDir) < 0f ? -1f : 1f;
                var tan = new Vector4(uDir.x, uDir.y, uDir.z, handed);
                float fw = Mathf.Abs(Vector3.Dot(size, MapLoader.FaceAxisU[f]));
                float fh = Mathf.Abs(Vector3.Dot(size, MapLoader.FaceAxisV[f]));
                List<int> tris = _tris[slot];
                int q = _verts.Count;
                var kind = new Vector2(weatherKind, seed);

                for (int c = 0; c < 4; c++)
                {
                    Vector3 p = center + rot * Vector3.Scale(MapLoader.CubeFaceCorners[f, c], size);
                    _verts.Add(p);
                    _norms.Add(n);
                    _tans.Add(tan);
                    _uvs.Add(uvConst);
                    _edges.Add(new Vector4(
                        (Vector3.Dot(MapLoader.CubeFaceCorners[f, c], MapLoader.FaceAxisU[f]) + 0.5f) * fw,
                        (Vector3.Dot(MapLoader.CubeFaceCorners[f, c], MapLoader.FaceAxisV[f]) + 0.5f) * fh,
                        fw, fh));
                    _kinds.Add(kind);
                }

                tris.Add(q); tris.Add(q + 1); tris.Add(q + 2);
                tris.Add(q); tris.Add(q + 2); tris.Add(q + 3);
            }
        }

        /// <summary>Thêm quad (a,b,c,d theo chiều kim đồng hồ nhìn từ mặt trước) với UV theo mét.</summary>
        public void AddQuad(
            int slot, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            int weatherKind, float seed, bool doubleSided = false, float uvScale = 1f)
        {
            Vector3 uAxis = (d - a);
            Vector3 vAxis = (b - a);
            float w = uAxis.magnitude;
            float h = vAxis.magnitude;
            if (w < 1e-5f || h < 1e-5f) return;
            Vector3 uDir = uAxis / w;
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            if (n.sqrMagnitude < 1e-6f) return;

            EmitQuad(slot, a, b, c, d, n, uDir, w, h, weatherKind, seed, uvScale);
            if (doubleSided)
            {
                EmitQuad(slot, d, c, b, a, -n, -uDir, w, h, weatherKind, seed, uvScale);
            }
        }

        /// <summary>Thêm quad với UV tuỳ chỉnh (a,b,c,d theo chiều kim đồng hồ nhìn từ mặt trước).</summary>
        public void AddQuadUV(
            int slot, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud,
            int weatherKind, float seed, bool doubleSided = false)
        {
            Vector3 uAxis = (d - a);
            Vector3 vAxis = (b - a);
            float w = uAxis.magnitude;
            float h = vAxis.magnitude;
            if (w < 1e-5f || h < 1e-5f) return;
            Vector3 uDir = uAxis / w;
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            if (n.sqrMagnitude < 1e-6f) return;

            EmitQuadUV(slot, a, b, c, d, ua, ub, uc, ud, n, uDir, w, h, weatherKind, seed);
            if (doubleSided)
            {
                EmitQuadUV(slot, d, c, b, a, ud, uc, ub, ua, -n, -uDir, w, h, weatherKind, seed);
            }
        }

        private void EmitQuad(
            int slot, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 n, Vector3 uDir, float w, float h, int weatherKind, float seed, float uvScale)
        {
            Vector3 vDir = Vector3.Cross(n, uDir).normalized;
            float tile = MapLoader.SurfaceTileMeters / Mathf.Max(0.05f, uvScale);
            EmitQuadUV(slot, a, b, c, d,
                new Vector2(Vector3.Dot(a, uDir), Vector3.Dot(a, vDir)) / tile,
                new Vector2(Vector3.Dot(b, uDir), Vector3.Dot(b, vDir)) / tile,
                new Vector2(Vector3.Dot(c, uDir), Vector3.Dot(c, vDir)) / tile,
                new Vector2(Vector3.Dot(d, uDir), Vector3.Dot(d, vDir)) / tile,
                n, uDir, w, h, weatherKind, seed);
        }

        private void EmitQuadUV(
            int slot, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud,
            Vector3 n, Vector3 uDir, float w, float h, int weatherKind, float seed)
        {
            Vector3 vDir = Vector3.Cross(n, uDir).normalized;
            float handed = Vector3.Dot(Vector3.Cross(n, uDir), vDir) < 0f ? -1f : 1f;
            var tan = new Vector4(uDir.x, uDir.y, uDir.z, handed);
            var kind = new Vector2(weatherKind, seed);

            int q = _verts.Count;
            _verts.Add(a); _verts.Add(b); _verts.Add(c); _verts.Add(d);
            _uvs.Add(ua); _uvs.Add(ub); _uvs.Add(uc); _uvs.Add(ud);
            _edges.Add(new Vector4(0f, 0f, w, h));
            _edges.Add(new Vector4(0f, h, w, h));
            _edges.Add(new Vector4(w, h, w, h));
            _edges.Add(new Vector4(w, 0f, w, h));
            for (int i = 0; i < 4; i++)
            {
                _norms.Add(n);
                _tans.Add(tan);
                _kinds.Add(kind);
            }
            List<int> tris = _tris[slot];
            tris.Add(q); tris.Add(q + 1); tris.Add(q + 2);
            tris.Add(q); tris.Add(q + 2); tris.Add(q + 3);
        }

        /// <summary>Thêm hình trụ / nón cụt đứng (dùng cho bồn nhiên liệu, bánh xe, cột, ống).</summary>
        public void AddCylinder(
            int slot, Vector3 baseCenter, float radiusBot, float radiusTop, float height,
            int sides, int weatherKind, float seed, bool capTop = true, bool capBot = true, bool innerWall = false)
        {
            if (sides < 3 || height <= 1e-4f) return;
            float circum = Mathf.PI * (radiusBot + radiusTop);
            float stepW = circum / sides;
            var bot = new Vector3[sides + 1];
            var top = new Vector3[sides + 1];
            for (int i = 0; i <= sides; i++)
            {
                float a = (i % sides) * Mathf.PI * 2f / sides;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                bot[i] = baseCenter + new Vector3(ca * radiusBot, 0f, sa * radiusBot);
                top[i] = baseCenter + new Vector3(ca * radiusTop, height, sa * radiusTop);
            }

            List<int> tris = _tris[slot];
            var kind = new Vector2(weatherKind, seed);
            for (int i = 0; i < sides; i++)
            {
                // Chiều nhìn từ ngoài (trái-dưới -> trái-trên -> phải-trên -> phải-dưới) khớp MapLoader.
                EmitCylinderQuad(tris, bot[i], top[i], top[i + 1], bot[i + 1], i * stepW, stepW, height, kind);
                if (innerWall)
                    EmitCylinderQuad(tris, bot[i + 1], top[i + 1], top[i], bot[i], i * stepW, stepW, height, kind);
            }

            if (capTop && radiusTop > 1e-4f) AddDisc(slot, baseCenter + Vector3.up * height, radiusTop, sides, true, weatherKind, seed);
            if (capBot && radiusBot > 1e-4f) AddDisc(slot, baseCenter, radiusBot, sides, false, weatherKind, seed);
        }

        private void EmitCylinderQuad(
            List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            float uBase, float stepW, float h, Vector2 kind)
        {
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            Vector3 uDir = (d - a).normalized;
            Vector3 vDir = (b - a).normalized;
            float handed = Vector3.Dot(Vector3.Cross(n, uDir), vDir) < 0f ? -1f : 1f;
            var tan = new Vector4(uDir.x, uDir.y, uDir.z, handed);
            int q = _verts.Count;
            _verts.Add(a); _verts.Add(b); _verts.Add(c); _verts.Add(d);
            for (int k = 0; k < 4; k++) { _norms.Add(n); _tans.Add(tan); _kinds.Add(kind); }
            _uvs.Add(new Vector2(uBase, 0f) / MapLoader.SurfaceTileMeters);
            _uvs.Add(new Vector2(uBase, h) / MapLoader.SurfaceTileMeters);
            _uvs.Add(new Vector2(uBase + stepW, h) / MapLoader.SurfaceTileMeters);
            _uvs.Add(new Vector2(uBase + stepW, 0f) / MapLoader.SurfaceTileMeters);
            _edges.Add(new Vector4(uBase, 0f, stepW, h));
            _edges.Add(new Vector4(uBase, h, stepW, h));
            _edges.Add(new Vector4(uBase + stepW, h, stepW, h));
            _edges.Add(new Vector4(uBase + stepW, 0f, stepW, h));
            tris.Add(q); tris.Add(q + 1); tris.Add(q + 2);
            tris.Add(q); tris.Add(q + 2); tris.Add(q + 3);
        }

        private void AddDisc(int slot, Vector3 center, float radius, int sides, bool topUp, int weatherKind, float seed)
        {
            Vector3 n = topUp ? Vector3.up : Vector3.down;
            var tan = new Vector4(1f, 0f, 0f, topUp ? 1f : -1f);
            var kind = new Vector2(weatherKind, seed);
            var edge = new Vector4(radius, radius, radius * 2f, radius * 2f);
            int cIdx = _verts.Count;
            _verts.Add(center);
            _norms.Add(n);
            _tans.Add(tan);
            _uvs.Add(new Vector2(center.x, center.z) / MapLoader.SurfaceTileMeters);
            _edges.Add(edge);
            _kinds.Add(kind);

            for (int i = 0; i <= sides; i++)
            {
                float a = (i % sides) * Mathf.PI * 2f / sides;
                Vector3 p = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                _verts.Add(p);
                _norms.Add(n);
                _tans.Add(tan);
                _uvs.Add(new Vector2(p.x, p.z) / MapLoader.SurfaceTileMeters);
                _edges.Add(edge);
                _kinds.Add(kind);
            }

            List<int> tris = _tris[slot];
            for (int i = 0; i < sides; i++)
            {
                int v1 = cIdx + 1 + i;
                int v2 = cIdx + 2 + i;
                if (topUp) { tris.Add(cIdx); tris.Add(v2); tris.Add(v1); }
                else { tris.Add(cIdx); tris.Add(v1); tris.Add(v2); }
            }
        }

        /// <summary>Thanh giằng / ống hộp nối từ p0 tới p1 (tiết diện chữ nhật w × h).</summary>
        public void AddBeam(int slot, Vector3 p0, Vector3 p1, float w, float h, int weatherKind, float seed)
        {
            Vector3 d = p1 - p0;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            Vector3 fwd = d / len;
            Vector3 up = Mathf.Abs(Vector3.Dot(fwd, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
            Quaternion rot = Quaternion.LookRotation(fwd, up);
            AddBox(slot, (p0 + p1) * 0.5f, new Vector3(w, h, len), rot, weatherKind, seed);
        }

        public GameObject Emit(
            Transform parent, string name, LoadedMap loaded = null,
            int layer = -1, ShadowCastingMode shadows = ShadowCastingMode.On)
        {
            var usedMats = new List<Material>(_mats.Count);
            var usedTris = new List<List<int>>(_tris.Count);
            for (int i = 0; i < _mats.Count; i++)
            {
                if (_tris[i].Count == 0) continue;
                usedMats.Add(_mats[i]);
                usedTris.Add(_tris[i]);
            }

            var mesh = new Mesh
            {
                name = "Airfield_" + name,
                indexFormat = _verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            mesh.SetVertices(_verts);
            mesh.SetNormals(_norms);
            mesh.SetTangents(_tans);
            mesh.SetUVs(0, _uvs);
            mesh.SetUVs(3, _edges);
            mesh.SetUVs(4, _kinds);
            mesh.subMeshCount = usedTris.Count;
            for (int s = 0; s < usedTris.Count; s++) mesh.SetTriangles(usedTris[s], s);
            mesh.RecalculateBounds();
            loaded?.TrackAsset(mesh);

            var go = new GameObject(name);
            if (layer >= 0) go.layer = layer;
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = usedMats.ToArray();
            mr.shadowCastingMode = shadows;
            return go;
        }
    }
}

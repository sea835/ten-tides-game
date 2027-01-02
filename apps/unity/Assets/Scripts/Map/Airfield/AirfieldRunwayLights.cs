using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map.Airfield
{
    /// <summary>
    /// Đèn đường băng (đèn mép trắng ấm 0,3 m, đèn đầu băng xanh lá / cuối băng đỏ có quầng sáng billboard gộp lưới
    /// không cấp phát mỗi khung) và cột gió ống vải đỏ trắng dài 3 m, miệng 0,9 m thấy rõ từ 100 m.
    /// </summary>
    public static class AirfieldRunwayLights
    {
        public const float EdgeHeight = 0.30f;
        public const float HaloDiameter = 0.70f;
        public const float HaloRadius = HaloDiameter * 0.5f;
        public const float HaloCenterHeight = 0.35f;
        public const float WindsockHeight = 6.0f;
        public const float WindsockLength = 3.0f;
        public const float WindsockMouthDiameter = 0.90f;

        private static readonly BoxPlacement[] CachedEdgeBoxes =
        {
            AirfieldMeshBuilder.Box(0f, EdgeHeight * 0.5f, 0f, 0.34f, EdgeHeight, 0.34f, "metal", "#b58b28", solid: false, part: "prop"),
        };

        private static readonly BoxPlacement[] CachedThresholdBoxes =
        {
            AirfieldMeshBuilder.Box(0f, EdgeHeight * 0.5f, 0f, 0.84f, EdgeHeight, 0.36f, "metal", "#5a6058", solid: false, part: "prop"),
        };

        private static readonly BoxPlacement[] CachedWindsockBoxes =
        {
            AirfieldMeshBuilder.Box(0f, 0.15f, 0f, 0.8f, 0.3f, 0.8f, "concrete", "#969289", solid: true, part: "base"),
            AirfieldMeshBuilder.Box(0f, WindsockHeight * 0.5f, 0f, 0.22f, WindsockHeight, 0.22f, "metal", "#b8b4aa", solid: true, part: "wall"),
        };

        public static IReadOnlyList<BoxPlacement> EdgeLightBoxes => CachedEdgeBoxes;
        public static IReadOnlyList<BoxPlacement> ThresholdLightBoxes => CachedThresholdBoxes;
        public static IReadOnlyList<BoxPlacement> WindsockBoxes => CachedWindsockBoxes;

        public static IReadOnlyList<BoxPlacement> Boxes => CachedThresholdBoxes;

        private static readonly Color WarmWhiteDay = new Color(0.32f, 0.25f, 0.14f, 1f);
        private static readonly Color GreenDay = new Color(0.03f, 0.28f, 0.06f, 1f);
        private static readonly Color RedDay = new Color(0.28f, 0.03f, 0.02f, 1f);
        private static readonly Color PaletteDay = new Color(0.28f, 0.28f, 0.28f, 1f);

        private static readonly Color WarmWhiteGlow = new Color(0.95f, 0.72f, 0.38f, 1f);
        private static readonly Color GreenGlow = new Color(0.05f, 0.95f, 0.16f, 1f);
        private static readonly Color RedGlow = new Color(0.95f, 0.05f, 0.03f, 1f);
        private static readonly Color PaletteNight = new Color(0.95f, 0.95f, 0.95f, 1f);

        private static readonly Color32 WarmWhiteHalo = new Color32(255, 200, 115, 230);
        private static readonly Color32 GreenHalo = new Color32(20, 255, 65, 235);
        private static readonly Color32 RedHalo = new Color32(255, 28, 18, 235);

        public static GameObject Build(
            Transform parent,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null,
            LoadedMap loaded = null,
            bool withColliders = false)
        {
            return BuildThresholdLight(parent, surfaceMaterials, loaded, withColliders);
        }

        public static GameObject BuildEdgeLight(
            Transform parent,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null,
            LoadedMap loaded = null,
            bool withColliders = false)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            int layer = parent != null ? parent.gameObject.layer : 0;

            var root = new GameObject("RunwayEdgeLight");
            root.layer = layer;
            if (parent != null) root.transform.SetParent(parent, false);

            var mb = new AirfieldMeshBuilder();
            int baseSlot = mb.AddSlot(mats.Surface("metal", "#b58b28"));
            Material warmMat = mats.Emissive("WarmWhiteGlow", WarmWhiteDay);
            int glowSlot = mb.AddSlot(warmMat);
            var halos = new List<AirfieldRunwayHaloUpdater.HaloEntry>(1);
            AppendEdgeLight(mb, baseSlot, glowSlot, Vector3.zero, halos);
            mb.Emit(root.transform, "EdgeLightMesh", loaded, layer, ShadowCastingMode.Off);
            var bulbs = new[] { new AirfieldRunwayHaloUpdater.BulbMatEntry(warmMat, WarmWhiteDay, WarmWhiteGlow) };
            BuildHaloMesh(root.transform, halos, mats.RunwayHalo(), bulbs, loaded, layer);

            if (withColliders) AirfieldMeshBuilder.CreateColliders(root.transform, CachedEdgeBoxes, layer);
            return root;
        }

        public static GameObject BuildThresholdLight(
            Transform parent,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null,
            LoadedMap loaded = null,
            bool withColliders = false)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            int layer = parent != null ? parent.gameObject.layer : 0;

            var root = new GameObject("RunwayThresholdLight");
            root.layer = layer;
            if (parent != null) root.transform.SetParent(parent, false);

            var mb = new AirfieldMeshBuilder();
            int metalSlot = mb.AddSlot(mats.Surface("metal", "#5a6058"));
            Material greenMat = mats.Emissive("GreenGlow", GreenDay);
            Material redMat = mats.Emissive("RedGlow", RedDay);
            int greenSlot = mb.AddSlot(greenMat);
            int redSlot = mb.AddSlot(redMat);
            var halos = new List<AirfieldRunwayHaloUpdater.HaloEntry>(4);
            AppendThresholdLight(mb, metalSlot, greenSlot, redSlot, Vector3.zero, Quaternion.identity, halos);
            mb.Emit(root.transform, "ThresholdLightMesh", loaded, layer, ShadowCastingMode.Off);
            var bulbs = new[]
            {
                new AirfieldRunwayHaloUpdater.BulbMatEntry(greenMat, GreenDay, GreenGlow),
                new AirfieldRunwayHaloUpdater.BulbMatEntry(redMat, RedDay, RedGlow),
            };
            BuildHaloMesh(root.transform, halos, mats.RunwayHalo(), bulbs, loaded, layer);

            if (withColliders) AirfieldMeshBuilder.CreateColliders(root.transform, CachedThresholdBoxes, layer);
            return root;
        }

        /// <summary>Gộp cả dãy đèn mép + đầu/cuối băng và toàn bộ quầng sáng billboard vào 3 draw call.</summary>
        public static GameObject BuildLightingCluster(
            Transform parent,
            IReadOnlyList<Vector3> edgePositions,
            IReadOnlyList<(Vector3 pos, Quaternion rot)> thresholdPoses,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null,
            LoadedMap loaded = null)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            int layer = parent != null ? parent.gameObject.layer : 0;

            var root = new GameObject("AirfieldLightingCluster");
            root.layer = layer;
            if (parent != null) root.transform.SetParent(parent, false);

            var mb = new AirfieldMeshBuilder();
            int metalSlot = mb.AddSlot(mats.Surface("metal", "#6a6e62"));
            Material bulbMat = mats.EmissivePalette("RunwayBulbPalette", PaintBulbPaletteTex(loaded), PaletteDay);
            int bulbSlot = mb.AddSlot(bulbMat);

            int haloCap = (edgePositions != null ? edgePositions.Count : 0) + (thresholdPoses != null ? thresholdPoses.Count * 4 : 0);
            var halos = new List<AirfieldRunwayHaloUpdater.HaloEntry>(Mathf.Max(4, haloCap));

            if (edgePositions != null)
            {
                for (int i = 0; i < edgePositions.Count; i++)
                    AppendEdgeLightPalette(mb, metalSlot, bulbSlot, edgePositions[i], halos);
            }
            if (thresholdPoses != null)
            {
                for (int i = 0; i < thresholdPoses.Count; i++)
                    AppendThresholdLightPalette(mb, metalSlot, bulbSlot, thresholdPoses[i].pos, thresholdPoses[i].rot, halos);
            }

            mb.Emit(root.transform, "LightingClusterMesh", loaded, layer, ShadowCastingMode.Off);
            var bulbs = new[] { new AirfieldRunwayHaloUpdater.BulbMatEntry(bulbMat, PaletteDay, PaletteNight) };
            BuildHaloMesh(root.transform, halos, mats.RunwayHalo(), bulbs, loaded, layer);
            return root;
        }

        public static GameObject BuildWindsock(
            Transform parent,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null,
            LoadedMap loaded = null,
            bool withColliders = false)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            int layer = parent != null ? parent.gameObject.layer : 0;

            var root = new GameObject("AirfieldWindsock");
            root.layer = layer;
            if (parent != null) root.transform.SetParent(parent, false);

            // Cột thép, bệ bê tông và thanh giằng xoay (2 draw call).
            var poleMb = new AirfieldMeshBuilder();
            int concSlot = poleMb.AddSlot(mats.Surface("concrete", "#969289"));
            int metalSlot = poleMb.AddSlot(mats.Surface("metal", "#c2beb4"));
            int metalKind = MapLoader.WeatherKind("metal");
            poleMb.AddContentBox(concSlot, CachedWindsockBoxes[0], 0.1f);
            poleMb.AddCylinder(metalSlot, new Vector3(0f, 0.3f, 0f), 0.11f, 0.06f, WindsockHeight - 0.3f, 8, metalKind, 0.25f);
            poleMb.AddBox(metalSlot, new Vector3(0f, WindsockHeight - 0.06f, 0.36f), new Vector3(0.055f, 0.055f, 0.72f), Quaternion.identity, metalKind, 0.4f);
            poleMb.Emit(root.transform, "WindsockPole", loaded, layer);

            // Vòng miệng 0,9 m + dây giằng + ống vải 5 khoang đỏ trắng sáng dài 3,0 m (gộp vào 2 draw call còn lại → tổng 4 draw call).
            var pivot = new GameObject("WindsockPivot");
            pivot.layer = layer;
            pivot.transform.SetParent(root.transform, false);
            pivot.transform.localPosition = new Vector3(0f, WindsockHeight - 0.06f, 0.72f);

            var sockMb = new AirfieldMeshBuilder();
            int hoopSlot = sockMb.AddSlot(mats.Surface("metal", "#d0ccc0"));
            Material fabricMat = mats.CreatePaintedSurface(
                "WindsockFabric", "sign", PaintWindsockTex(loaded), Color.white,
                smoothness: 0.22f, metallic: 0f, macroStrength: 0f, dirtStrength: 0f, streakStrength: 0f, mossStrength: 0f, edgeWear: 0f);
            int fabricSlot = sockMb.AddSlot(fabricMat);

            const int bands = 5;
            const int sides = 12;
            const float mouthR = WindsockMouthDiameter * 0.5f; // 0,45 m -> đường kính 0,90 m
            const float tailR = 0.17f;
            const float bridleLen = 0.42f;
            float bandLen = WindsockLength / bands;

            // 4 dây giằng từ khớp xoay ra vòng miệng 0,9 m + vòng thép giữ tròn miệng ống gió.
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI * 0.5f;
                Vector3 ringPt = new Vector3(Mathf.Cos(a) * mouthR, Mathf.Sin(a) * mouthR, bridleLen);
                sockMb.AddBeam(hoopSlot, Vector3.zero, ringPt, 0.025f, 0.025f, metalKind, 0.2f);
            }
            for (int s = 0; s < sides; s++)
            {
                float a0 = s * Mathf.PI * 2f / sides;
                float a1 = (s + 1) * Mathf.PI * 2f / sides;
                Vector3 r0 = new Vector3(Mathf.Cos(a0) * mouthR, Mathf.Sin(a0) * mouthR, bridleLen);
                Vector3 r1 = new Vector3(Mathf.Cos(a1) * mouthR, Mathf.Sin(a1) * mouthR, bridleLen);
                sockMb.AddBeam(hoopSlot, r0, r1, 0.03f, 0.03f, metalKind, 0.35f);
            }

            // Ống vải 5 khoang đỏ trắng xen kẽ dài 3,0 m (UV u dọc chiều dài 0..1).
            for (int b = 0; b < bands; b++)
            {
                float t0 = b / (float)bands;
                float t1 = (b + 1) / (float)bands;
                float z0 = bridleLen + b * bandLen;
                float z1 = z0 + bandLen;
                float r0 = Mathf.Lerp(mouthR, tailR, t0);
                float r1 = Mathf.Lerp(mouthR, tailR, t1);
                float drop0 = -0.045f * b * b;
                float drop1 = -0.045f * (b + 1) * (b + 1);
                for (int s = 0; s < sides; s++)
                {
                    float a0 = s * Mathf.PI * 2f / sides;
                    float a1 = (s + 1) * Mathf.PI * 2f / sides;
                    float v0 = s / (float)sides;
                    float v1 = (s + 1) / (float)sides;
                    Vector3 p00 = new Vector3(Mathf.Cos(a0) * r0, Mathf.Sin(a0) * r0 + drop0, z0);
                    Vector3 p01 = new Vector3(Mathf.Cos(a1) * r0, Mathf.Sin(a1) * r0 + drop0, z0);
                    Vector3 p11 = new Vector3(Mathf.Cos(a1) * r1, Mathf.Sin(a1) * r1 + drop1, z1);
                    Vector3 p10 = new Vector3(Mathf.Cos(a0) * r1, Mathf.Sin(a0) * r1 + drop1, z1);
                    sockMb.AddQuadUV(fabricSlot, p00, p01, p11, p10,
                        new Vector2(t0, v0), new Vector2(t0, v1), new Vector2(t1, v1), new Vector2(t1, v0),
                        0, (b * 0.21f) % 1f, doubleSided: true);
                }
            }
            sockMb.Emit(pivot.transform, "WindsockCone", loaded, layer);
            pivot.AddComponent<AirfieldWindsockSway>();

            if (withColliders) AirfieldMeshBuilder.CreateColliders(root.transform, CachedWindsockBoxes, layer);
            return root;
        }

        private static void AppendEdgeLight(
            AirfieldMeshBuilder mb, int metalSlot, int warmSlot, Vector3 at,
            List<AirfieldRunwayHaloUpdater.HaloEntry> halos)
        {
            int metalKind = MapLoader.WeatherKind("metal");
            mb.AddCylinder(metalSlot, at, 0.17f, 0.11f, 0.19f, 8, metalKind, 0.15f);
            mb.AddCylinder(metalSlot, at + Vector3.up * 0.19f, 0.105f, 0.105f, 0.03f, 8, metalKind, 0.35f);
            mb.AddCylinder(warmSlot, at + Vector3.up * 0.22f, 0.09f, 0.06f, 0.09f, 8, 0, 0f);
            halos?.Add(new AirfieldRunwayHaloUpdater.HaloEntry(at + Vector3.up * HaloCenterHeight, Vector3.zero, false, HaloRadius, WarmWhiteHalo));
        }

        private static void AppendThresholdLight(
            AirfieldMeshBuilder mb, int metalSlot, int greenSlot, int redSlot, Vector3 at, Quaternion rot,
            List<AirfieldRunwayHaloUpdater.HaloEntry> halos)
        {
            int metalKind = MapLoader.WeatherKind("metal");
            mb.AddBox(metalSlot, at + rot * new Vector3(0f, 0.07f, 0f), new Vector3(0.84f, 0.14f, 0.36f), rot, metalKind, 0.22f);
            Vector3 greenDir = rot * Vector3.back;
            Vector3 redDir = rot * Vector3.forward;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 c = at + rot * new Vector3(side * 0.24f, 0.22f, 0f);
                mb.AddBox(metalSlot, c, new Vector3(0.24f, 0.16f, 0.24f), rot, metalKind, 0.44f);
                mb.AddBox(greenSlot, c + rot * new Vector3(0f, 0f, -0.125f), new Vector3(0.18f, 0.10f, 0.03f), rot, 0, 0f);
                mb.AddBox(redSlot, c + rot * new Vector3(0f, 0f, 0.125f), new Vector3(0.18f, 0.10f, 0.03f), rot, 0, 0f);
                halos?.Add(new AirfieldRunwayHaloUpdater.HaloEntry(at + rot * new Vector3(side * 0.24f, HaloCenterHeight, -0.14f), greenDir, true, HaloRadius, GreenHalo));
                halos?.Add(new AirfieldRunwayHaloUpdater.HaloEntry(at + rot * new Vector3(side * 0.24f, HaloCenterHeight, 0.14f), redDir, true, HaloRadius, RedHalo));
            }
        }

        private static void AppendEdgeLightPalette(
            AirfieldMeshBuilder mb, int metalSlot, int bulbSlot, Vector3 at,
            List<AirfieldRunwayHaloUpdater.HaloEntry> halos)
        {
            int metalKind = MapLoader.WeatherKind("metal");
            mb.AddCylinder(metalSlot, at, 0.17f, 0.11f, 0.19f, 8, metalKind, 0.15f);
            mb.AddCylinder(metalSlot, at + Vector3.up * 0.19f, 0.105f, 0.105f, 0.03f, 8, metalKind, 0.35f);
            mb.AddBoxConstUV(bulbSlot, at + Vector3.up * 0.265f, new Vector3(0.13f, 0.09f, 0.13f), Quaternion.identity, new Vector2(0.167f, 0.5f), 0, 0f);
            halos?.Add(new AirfieldRunwayHaloUpdater.HaloEntry(at + Vector3.up * HaloCenterHeight, Vector3.zero, false, HaloRadius, WarmWhiteHalo));
        }

        private static void AppendThresholdLightPalette(
            AirfieldMeshBuilder mb, int metalSlot, int bulbSlot, Vector3 at, Quaternion rot,
            List<AirfieldRunwayHaloUpdater.HaloEntry> halos)
        {
            int metalKind = MapLoader.WeatherKind("metal");
            mb.AddBox(metalSlot, at + rot * new Vector3(0f, 0.07f, 0f), new Vector3(0.84f, 0.14f, 0.36f), rot, metalKind, 0.22f);
            Vector3 greenDir = rot * Vector3.back;
            Vector3 redDir = rot * Vector3.forward;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 c = at + rot * new Vector3(side * 0.24f, 0.22f, 0f);
                mb.AddBox(metalSlot, c, new Vector3(0.24f, 0.16f, 0.24f), rot, metalKind, 0.44f);
                mb.AddBoxConstUV(bulbSlot, c + rot * new Vector3(0f, 0f, -0.125f), new Vector3(0.18f, 0.10f, 0.03f), rot, new Vector2(0.50f, 0.5f), 0, 0f);
                mb.AddBoxConstUV(bulbSlot, c + rot * new Vector3(0f, 0f, 0.125f), new Vector3(0.18f, 0.10f, 0.03f), rot, new Vector2(0.833f, 0.5f), 0, 0f);
                halos?.Add(new AirfieldRunwayHaloUpdater.HaloEntry(at + rot * new Vector3(side * 0.24f, HaloCenterHeight, -0.14f), greenDir, true, HaloRadius, GreenHalo));
                halos?.Add(new AirfieldRunwayHaloUpdater.HaloEntry(at + rot * new Vector3(side * 0.24f, HaloCenterHeight, 0.14f), redDir, true, HaloRadius, RedHalo));
            }
        }

        private static void BuildHaloMesh(
            Transform parent, List<AirfieldRunwayHaloUpdater.HaloEntry> halos,
            Material haloMat, AirfieldRunwayHaloUpdater.BulbMatEntry[] bulbs, LoadedMap loaded, int layer)
        {
            if (halos == null || halos.Count == 0) return;
            var go = new GameObject("LightingHalos");
            go.layer = layer;
            go.transform.SetParent(parent, false);
            var updater = go.AddComponent<AirfieldRunwayHaloUpdater>();
            updater.Initialize(halos.ToArray(), haloMat, bulbs, loaded);
        }

        private static Texture2D PaintBulbPaletteTex(LoadedMap loaded)
        {
            var tex = new Texture2D(12, 4, TextureFormat.RGBA32, false)
            {
                name = "Airfield_BulbPalette",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point,
            };
            var px = new Color32[12 * 4];
            var warm = new Color32(255, 200, 115, 255);
            var green = new Color32(20, 255, 65, 255);
            var red = new Color32(255, 28, 18, 255);
            for (int y = 0; y < 4; y++)
            {
                for (int x = 0; x < 12; x++)
                    px[y * 12 + x] = x < 4 ? warm : x < 8 ? green : red;
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            loaded?.TrackAsset(tex);
            return tex;
        }

        private static Texture2D PaintWindsockTex(LoadedMap loaded)
        {
            const int w = 512, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true)
            {
                name = "Airfield_WindsockFabric",
                wrapModeU = TextureWrapMode.Clamp,
                wrapModeV = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    int band = Mathf.Min(4, Mathf.FloorToInt(u * 5f));
                    float bandFrac = (u * 5f) % 1f;
                    bool isRed = (band % 2) == 0;
                    float weave = ((x + y) % 2 == 0 ? 0.015f : -0.015f);
                    Color c = isRed
                        ? new Color(0.90f + weave, 0.20f, 0.12f, 1f)
                        : new Color(0.96f + weave, 0.95f + weave, 0.91f + weave, 1f);
                    // Đường chỉ may mảnh giữa 5 khoang.
                    if (bandFrac < 0.02f || bandFrac > 0.98f) c *= 0.82f;
                    px[y * w + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            loaded?.TrackAsset(tex);
            return tex;
        }
    }

    /// <summary>Đung đưa ống vải cột gió nhẹ nhàng theo thời gian, không cấp phát bộ nhớ.</summary>
    public sealed class AirfieldWindsockSway : MonoBehaviour
    {
        public float BaseYawDeg = 25f;

        private void Update()
        {
            float t = Time.time;
            float yaw = BaseYawDeg + Mathf.Sin(t * 1.4f) * 14f + Mathf.Sin(t * 3.1f) * 4f;
            float pitch = Mathf.Sin(t * 2.3f) * 5f;
            transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
        }
    }

    /// <summary>
    /// Lưới gộp toàn bộ quầng sáng đèn đường băng (tấm phẳng phát sáng quay về camera, không cấp phát mỗi khung).
    /// </summary>
    [ExecuteAlways]
    public sealed class AirfieldRunwayHaloUpdater : MonoBehaviour
    {
        public readonly struct BulbMatEntry
        {
            public readonly Material Mat;
            public readonly Color DayColor;
            public readonly Color NightColor;

            public BulbMatEntry(Material mat, Color dayColor, Color nightColor)
            {
                Mat = mat;
                DayColor = dayColor;
                NightColor = nightColor;
            }
        }

        public readonly struct HaloEntry
        {
            public readonly Vector3 LocalPos;
            public readonly Vector3 LocalDir;
            public readonly bool Directional;
            public readonly float BaseRadius;
            public readonly Color32 Color;

            public HaloEntry(Vector3 localPos, Vector3 localDir, bool directional, float baseRadius, Color32 color)
            {
                LocalPos = localPos;
                LocalDir = localDir;
                Directional = directional;
                BaseRadius = baseRadius;
                Color = color;
            }
        }

        private const MeshUpdateFlags NoValidate =
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers;

        // Đọc _TT_GrassNight do AtmosphereController đẩy từ AtmosphereSnapshot.Night (tránh vòng asmdef, mượt lúc chạng vạng).
        private static readonly int NightPropId = Shader.PropertyToID("_TT_GrassNight");
        private static readonly int BaseColorPropId = Shader.PropertyToID("_BaseColor");

        private HaloEntry[] _entries;
        private BulbMatEntry[] _bulbs;
        private Vector3[] _verts;
        private Vector2[] _uvs;
        private Color32[] _colors;
        private Mesh _mesh;
        private MeshRenderer _mr;
        private Vector3 _lastCamLocalPos = new Vector3(float.NaN, 0f, 0f);
        private Vector3 _lastRight;
        private Vector3 _lastUp;
        private float _lastNight = float.NaN;

        public int HaloCount => _entries != null ? _entries.Length : 0;
        public Mesh SharedMesh => _mesh;
        public MeshRenderer HaloRenderer => _mr;
        internal Vector3[] VerticesBuffer => _verts;
        internal Color32[] ColorsBuffer => _colors;

        internal void Initialize(HaloEntry[] entries, Material haloMat, BulbMatEntry[] bulbs, LoadedMap loaded)
        {
            _entries = entries ?? Array.Empty<HaloEntry>();
            _bulbs = bulbs ?? Array.Empty<BulbMatEntry>();
            int n = _entries.Length;
            _verts = new Vector3[n * 4];
            _uvs = new Vector2[n * 4];
            _colors = new Color32[n * 4];
            var tris = new ushort[n * 6];

            for (int i = 0; i < n; i++)
            {
                int v = i * 4;
                int t = i * 6;
                _uvs[v + 0] = new Vector2(0f, 0f);
                _uvs[v + 1] = new Vector2(1f, 0f);
                _uvs[v + 2] = new Vector2(1f, 1f);
                _uvs[v + 3] = new Vector2(0f, 1f);

                tris[t + 0] = (ushort)(v + 0); tris[t + 1] = (ushort)(v + 2); tris[t + 2] = (ushort)(v + 1);
                tris[t + 3] = (ushort)(v + 0); tris[t + 4] = (ushort)(v + 3); tris[t + 5] = (ushort)(v + 2);
            }

            _mesh = new Mesh { name = "Airfield_RunwayHalos" };
            _mesh.MarkDynamic();
            _mesh.SetVertexBufferParams(n * 4,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, 1),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4, 2));
            _mesh.SetVertexBufferData(_uvs, 0, 0, _uvs.Length, 1, NoValidate);
            _mesh.SetIndexBufferParams(tris.Length, IndexFormat.UInt16);
            _mesh.SetIndexBufferData(tris, 0, 0, tris.Length, NoValidate);
            _mesh.subMeshCount = 1;
            _mesh.SetSubMesh(0, new SubMeshDescriptor(0, tris.Length), NoValidate);
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(4000f, 400f, 4000f));
            loaded?.TrackAsset(_mesh);

            var mf = gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = _mesh;
            _mr = gameObject.AddComponent<MeshRenderer>();
            _mr.sharedMaterial = haloMat;
            _mr.shadowCastingMode = ShadowCastingMode.Off;
            _mr.receiveShadows = false;
            _mr.lightProbeUsage = LightProbeUsage.Off;
            _mr.reflectionProbeUsage = ReflectionProbeUsage.Off;

            Camera cam = Camera.main;
            if (cam != null) UpdateForCamera(cam);
            else UpdateForVectors(new Vector3(0f, 2f, -150f), Vector3.right, Vector3.up);
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam != null) UpdateForCamera(cam);
        }

        private void OnBeginCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam != null) UpdateForCamera(cam);
        }

        public void UpdateForCamera(Camera cam)
        {
            if (cam == null || _mesh == null || _entries == null || _entries.Length == 0) return;
            Transform camTr = cam.transform;
            Vector3 camLocalPos = transform.InverseTransformPoint(camTr.position);
            Vector3 localRight = transform.InverseTransformDirection(camTr.right);
            Vector3 localUp = transform.InverseTransformDirection(camTr.up);
            UpdateForVectors(camLocalPos, localRight, localUp);
        }

        internal void UpdateForVectors(Vector3 camLocalPos, Vector3 localRight, Vector3 localUp)
        {
            if (_mesh == null || _entries == null || _entries.Length == 0) return;
            float night = Mathf.Clamp01(Shader.GetGlobalFloat(NightPropId));
            bool nightChanged = float.IsNaN(_lastNight) || Mathf.Abs(night - _lastNight) > 0.002f;
            if (!nightChanged && camLocalPos == _lastCamLocalPos && localRight == _lastRight && localUp == _lastUp) return;

            _lastCamLocalPos = camLocalPos;
            _lastRight = localRight;
            _lastUp = localUp;
            _lastNight = night;

            bool show = night > 0.001f;
            if (_mr != null && _mr.enabled != show) _mr.enabled = show;

            if (nightChanged && _bulbs != null)
            {
                for (int b = 0; b < _bulbs.Length; b++)
                {
                    Material m = _bulbs[b].Mat;
                    if (m != null && m.HasProperty(BaseColorPropId))
                        m.SetColor(BaseColorPropId, Color.Lerp(_bulbs[b].DayColor, _bulbs[b].NightColor, night));
                }
            }

            for (int i = 0; i < _entries.Length; i++)
            {
                HaloEntry e = _entries[i];
                int v = i * 4;
                if (!show)
                {
                    _verts[v + 0] = _verts[v + 1] = _verts[v + 2] = _verts[v + 3] = e.LocalPos;
                    _colors[v + 0] = _colors[v + 1] = _colors[v + 2] = _colors[v + 3] = default;
                    continue;
                }

                Vector3 toCam = camLocalPos - e.LocalPos;
                float dist = Mathf.Sqrt(Mathf.Max(toCam.sqrMagnitude, 1e-6f));
                Vector3 dir = toCam / dist;

                float alphaScale = night;
                if (e.Directional)
                {
                    float facing = Vector3.Dot(dir, e.LocalDir);
                    if (facing <= 0.02f)
                    {
                        _verts[v + 0] = _verts[v + 1] = _verts[v + 2] = _verts[v + 3] = e.LocalPos;
                        _colors[v + 0] = _colors[v + 1] = _colors[v + 2] = _colors[v + 3] = default;
                        continue;
                    }
                    alphaScale *= Mathf.Clamp01(facing * 2.5f);
                }

                // Đường kính ~0,70 m ở tầm gần/trung (bán kính 0,35 m), giữ gọn ở xa để không phình thành cục 2 m.
                float half = e.BaseRadius * Mathf.Clamp(1f + Mathf.Max(0f, dist - 20f) * 0.0025f, 1f, 1.35f);
                // Tâm quầng cao 0,35 m, nhích về phía camera và nâng bù nhẹ phần dư để không bị đất cắt.
                Vector3 center = e.LocalPos + dir * Mathf.Min(0.40f, dist * 0.35f);
                if (half > AirfieldRunwayLights.HaloRadius) center.y += half - AirfieldRunwayLights.HaloRadius;
                Vector3 r = localRight * half;
                Vector3 u = localUp * half;

                _verts[v + 0] = center - r - u;
                _verts[v + 1] = center + r - u;
                _verts[v + 2] = center + r + u;
                _verts[v + 3] = center - r + u;

                Color32 c = e.Color;
                c.a = (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * alphaScale), 0, 255);
                _colors[v + 0] = _colors[v + 1] = _colors[v + 2] = _colors[v + 3] = c;
            }

            _mesh.SetVertexBufferData(_verts, 0, 0, _verts.Length, 0, NoValidate);
            _mesh.SetVertexBufferData(_colors, 0, 0, _colors.Length, 2, NoValidate);
        }
    }
}

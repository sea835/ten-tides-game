using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Số đo hình học của từng khẩu súng / ống ngắm / phụ kiện theo apps/client/src/game/GunModel.tsx
    /// (muzzle, sight, rail, support, eject, action travel, stock) — toạ độ Unity (+Z hướng nòng, +X phải, +Y lên).
    /// </summary>
    public static class GunSpecs
    {
        public readonly struct Spec
        {
            public readonly Vector3 Muzzle;
            public readonly float Sight;
            public readonly Vector3 Support;
            public readonly float Stock;
            public readonly Vector3 Eject;
            public readonly float Travel;
            public readonly bool HasMag;
            public readonly Vector3 MagCenter;

            public Spec(
                Vector3 muzzle,
                float sight,
                Vector3 support,
                float stock,
                Vector3 eject,
                float travel,
                bool hasMag,
                Vector3 magCenter)
            {
                Muzzle = muzzle;
                Sight = sight;
                Support = support;
                Stock = stock;
                Eject = eject;
                Travel = travel;
                HasMag = hasMag;
                MagCenter = magCenter;
            }
        }

        // 2026-12-23: Support của UMP45 (z 0,22 chỉ có nòng mảnh, tay trái trôi) và SKS (thấp hơn ốp lót 4 cm) đặt lại theo mặt cắt mesh: tay ngay dưới ốp lót.
        // W28: m249, dp28, kar98k, s686, s1897 có mô hình riêng (guns_new.py); m416, ump45, sks nâng đường ngắm (kính chấm đỏ / thước cao).
        // 2026-12-23: súng dựng thủ tục (rpg7, igla, tow) có đường ngắm sắt cao hơn nắp thân tới 4–8 cm (số lấy từ mô hình
        // web cao hơn) nên ống ngắm và đầu ruồi lơ lửng trên thân. Nay Sight = nắp thân (Muzzle.y + 0,011) + ~3 cm.
        // Lưu ý: GunModel.tsx có bên phải = -x, trái = +x. Sang Unity (glTFast đảo X): bên phải = +x, trái = -x.
        private static readonly Dictionary<string, Spec> Specs = new Dictionary<string, Spec>(StringComparer.Ordinal)
        {
            ["p92"] = new Spec(new Vector3(0f, 0.075f, 0.165f), 0.094f, new Vector3(-0.024f, -0.012f, 0.005f), 0f, new Vector3(0.016f, 0.08f, 0.07f), 0.03f, true, new Vector3(0f, -0.015f, -0.012f)),
            ["deagle"] = new Spec(new Vector3(0f, 0.085f, 0.215f), 0.108f, new Vector3(-0.026f, -0.014f, 0.005f), 0f, new Vector3(0.019f, 0.09f, 0.09f), 0.035f, true, new Vector3(0f, -0.02f, -0.015f)),
            ["ump45"] = new Spec(new Vector3(0f, 0.095f, 0.35f), 0.195f, new Vector3(0f, 0.04f, 0.30f), 0.31f, new Vector3(0.028f, 0.1f, 0.07f), 0.025f, true, new Vector3(0f, -0.045f, 0.13f)),
            ["vector"] = new Spec(new Vector3(0f, 0.095f, 0.355f), 0.16f, new Vector3(0f, 0.025f, 0.21f), 0.29f, new Vector3(0.026f, 0.105f, 0.07f), 0.025f, true, new Vector3(0f, -0.07f, 0.1f)),
            ["m416"] = new Spec(new Vector3(0f, 0.105f, 0.565f), 0.188f, new Vector3(0f, 0.06f, 0.3f), 0.34f, new Vector3(0.028f, 0.115f, 0.06f), 0.02f, true, new Vector3(0f, -0.03f, 0.115f)),
            ["akm"] = new Spec(new Vector3(0f, 0.09f, 0.68f), 0.145f, new Vector3(0f, 0.055f, 0.29f), 0.41f, new Vector3(0.026f, 0.1f, 0.06f), 0.03f, true, new Vector3(0f, -0.04f, 0.14f)),
            ["scar"] = new Spec(new Vector3(0f, 0.1f, 0.51f), 0.208f, new Vector3(0f, 0.06f, 0.28f), 0.36f, new Vector3(0.028f, 0.115f, 0.07f), 0.02f, true, new Vector3(0f, -0.03f, 0.115f)),
            ["m249"] = new Spec(new Vector3(0f, 0.09f, 0.66f), 0.155f, new Vector3(0f, 0.045f, 0.3f), 0.38f, new Vector3(0.03f, 0.075f, 0.06f), 0.04f, true, new Vector3(0f, -0.03f, 0.115f)),
            ["dp28"] = new Spec(new Vector3(0f, 0.09f, 0.85f), 0.168f, new Vector3(0f, 0.045f, 0.3f), 0.42f, new Vector3(0.026f, 0.07f, 0.09f), 0.03f, true, new Vector3(0f, 0.12f, 0.09f)),
            ["minigun"] = new Spec(new Vector3(0f, 0.08f, 0.78f), 0.2f, new Vector3(0f, 0.15f, 0.35f), 0.18f, new Vector3(0.08f, 0.05f, 0.08f), 0f, true, new Vector3(0f, -0.06f, 0.08f)),
            ["s686"] = new Spec(new Vector3(0f, 0.092f, 0.73f), 0.127f, new Vector3(0f, 0.042f, 0.26f), 0.41f, new Vector3(0.024f, 0.1f, 0.09f), 0f, false, new Vector3(0f, -0.1f, 0.1f)),
            ["s1897"] = new Spec(new Vector3(0f, 0.1f, 0.60f), 0.132f, new Vector3(0f, 0.045f, 0.27f), 0.40f, new Vector3(0.024f, 0.095f, 0.05f), 0.06f, false, new Vector3(0f, -0.1f, 0.1f)),
            ["sks"] = new Spec(new Vector3(0f, 0.085f, 0.66f), 0.146f, new Vector3(0f, 0.066f, 0.27f), 0.4f, new Vector3(0.022f, 0.095f, 0.07f), 0.025f, true, new Vector3(0f, -0.02f, 0.12f)),
            ["kar98k"] = new Spec(new Vector3(0f, 0.09f, 0.7f), 0.142f, new Vector3(0f, 0.038f, 0.26f), 0.41f, new Vector3(0.022f, 0.105f, 0.02f), 0.07f, false, new Vector3(0f, -0.1f, 0.1f)),
            ["awm"] = new Spec(new Vector3(0f, 0.1f, 0.78f), 0.16f, new Vector3(0f, 0.04f, 0.29f), 0.43f, new Vector3(0.024f, 0.115f, 0.05f), 0.07f, true, new Vector3(0f, 0.015f, 0.07f)),
            // W29: ba ống phóng có mô hình riêng. Eject = miệng sau (chỗ phụt lửa); "mag" = đầu đạn lộ ở miệng ống.
            ["rpg7"] = new Spec(new Vector3(0f, 0.095f, 0.30f), 0.158f, new Vector3(0f, 0.062f, 0.17f), 0.38f, new Vector3(0f, 0.095f, -0.65f), 0f, true, new Vector3(0f, 0.095f, 0.46f)),
            ["igla"] = new Spec(new Vector3(0f, 0.11f, 0.60f), 0.185f, new Vector3(0f, 0.064f, 0.26f), 0.42f, new Vector3(0f, 0.11f, -0.95f), 0f, true, new Vector3(0f, 0.11f, 0.51f)),
            ["tow"] = new Spec(new Vector3(0f, 0.135f, 0.67f), 0.238f, new Vector3(0f, 0.062f, 0.28f), 0.4f, new Vector3(0f, 0.135f, -0.50f), 0f, true, new Vector3(0f, 0.135f, 0.58f)),
        };

        private static readonly Spec DefaultSpec = Specs["m416"];

        public static Spec Get(string weaponId)
        {
            return !string.IsNullOrEmpty(weaponId) && Specs.TryGetValue(weaponId, out Spec s) ? s : DefaultSpec;
        }

        /// <summary>
        /// Chỗ ống ngắm ngồi trên ray: y là đỉnh ray, z0 là chỗ mặc định, [ZMin, ZMax] là đoạn ray phẳng để ống ngắm nằm trọn trong.
        /// Súng GLB: đo từ đỉnh mesh thân tại |x| &lt; 1,2 cm (script phân tích 2026-12-23). Súng thủ tục: nắp thân.
        /// </summary>
        public readonly struct RailSeat
        {
            public readonly float Y, Z0, ZMin, ZMax;
            public RailSeat(float y, float z0, float zMin, float zMax) { Y = y; Z0 = z0; ZMin = zMin; ZMax = zMax; }
            public Vector3 Point => new Vector3(0f, Y, Z0);
        }

        private static readonly Dictionary<string, RailSeat> Rails = new Dictionary<string, RailSeat>(StringComparer.Ordinal)
        {
            // AKM không có anchor "rail": số cũ (0,133; z 0,07) rơi đúng rãnh lõm của nắp (đỉnh chỉ 0,062) nên ống ngắm lơ lửng 7 cm.
            ["akm"] = new RailSeat(0.136f, 0.16f, 0.10f, 0.25f),
            ["m416"] = new RailSeat(0.160f, 0.308f, 0.10f, 0.45f),
            ["awm"] = new RailSeat(0.126f, 0.161f, 0.06f, 0.25f),
            // UMP45: anchor cũ (0,153; z 0,073) cao hơn đỉnh thân (0,127) 2,6 cm.
            ["ump45"] = new RailSeat(0.127f, 0.11f, 0.02f, 0.20f),
            // SCAR: anchor cũ z 0,065 rơi vào vùng thấp 0,147; răng ray 0,166 nằm quanh z 0,165.
            ["scar"] = new RailSeat(0.166f, 0.165f, 0.09f, 0.23f),
            ["sks"] = new RailSeat(0.120f, 0.154f, 0.0f, 0.50f),
            ["vector"] = new RailSeat(0.148f, 0.146f, -0.05f, 0.30f),
            // DP-28: đĩa đạn nằm trên nóc (tới z 0,20, cao 0,138), bệ ray riêng phía trước đĩa.
            ["dp28"] = new RailSeat(0.128f, 0.255f, 0.225f, 0.29f),
            ["m249"] = new RailSeat(0.128f, 0.075f, 0.0f, 0.15f),
            ["kar98k"] = new RailSeat(0.108f, 0.06f, -0.02f, 0.16f),
            ["s686"] = new RailSeat(0.113f, 0.08f, 0.0f, 0.20f),
            ["s1897"] = new RailSeat(0.115f, 0.05f, -0.02f, 0.12f),
            ["rpg7"] = new RailSeat(0.119f, 0.05f, -0.015f, 0.10f),
            ["igla"] = new RailSeat(0.147f, 0.05f, -0.03f, 0.20f),
            ["tow"] = new RailSeat(0.20f, 0.05f, -0.03f, 0.20f),
        };

        /// <summary>Có số đo ray riêng cho khẩu này (nếu không thì dùng nắp thân thủ tục).</summary>
        public static bool HasMeasuredRail(string weaponId) => !string.IsNullOrEmpty(weaponId) && Rails.ContainsKey(weaponId);

        public static RailSeat RailSeatOf(string weaponId)
        {
            if (!string.IsNullOrEmpty(weaponId) && Rails.TryGetValue(weaponId, out RailSeat r)) return r;
            Spec g = Get(weaponId);
            // Súng thủ tục: nắp thân (receiver) cao Muzzle.y + 0,011, dài z −0,08…0,24 (súng ngắn −0,02…0,14).
            bool pistol = g.Stock == 0f;
            float z0 = pistol ? 0.045f : 0.07f;
            return new RailSeat(g.Muzzle.y + 0.011f, z0, pistol ? -0.02f : -0.08f, pistol ? 0.14f : 0.24f);
        }

        public static Vector3 RailMount(string weaponId) => RailSeatOf(weaponId).Point;

        /// <summary>
        /// Gốc của ống ngắm trên ray: y = đỉnh ray, z kẹp cho cả ống nằm trong đoạn ray (ống dài hơn ray thì đặt giữa ray).
        /// <paramref name="sightMin"/>/<paramref name="sightMax"/>: hộp bao của mô hình ống (cùng toạ độ với gốc của nó).
        /// </summary>
        public static Vector3 SightParent(string weaponId, Vector3 sightMin, Vector3 sightMax)
        {
            RailSeat r = RailSeatOf(weaponId);
            float lo = r.ZMin - sightMin.z, hi = r.ZMax - sightMax.z;
            float z = lo <= hi ? Mathf.Clamp(r.Z0, lo, hi) : (r.ZMin + r.ZMax) * 0.5f - (sightMin.z + sightMax.z) * 0.5f;
            return new Vector3(0f, r.Y, z);
        }

        /// <summary>
        /// Kính chấm đỏ / thước ngắm cao dựng sẵn trong mô hình (node "optic", chấm "dot"): lắp ống ngắm lên ray thì tháo ra,
        /// không thì hai thứ đâm vào nhau. Đặt ở đây vì mọi nơi lắp ống ngắm đều đi qua hai hàm Build*Sight*.
        /// </summary>
        private static void HideBuiltinOptic(Transform sightParent)
        {
            if (sightParent.parent == null) return;
            foreach (Transform t in sightParent.parent.GetComponentsInChildren<Transform>(true))
                if ((t.name == "optic" || t.name == "dot" || t.name == "ads") && !t.IsChildOf(sightParent)) t.gameObject.SetActive(false);
        }

        /// <summary>
        /// Chân đế lấp khe giữa ray và đáy ống (mô hình ống GLB chỉ có thân ống, đáy cao hơn gốc 0,7–1,5 cm nên lơ lửng): hộp rộng 3,2 cm
        /// từ gốc tới đáy ống. Không làm gì nếu khe &lt; 2 mm (red dot, holo).
        /// </summary>
        public static void BuildSightMount(Transform parent, Vector3 sightMin, Vector3 sightMax, Material mat, Color tint, bool applyTint)
        {
            HideBuiltinOptic(parent);
            float gap = sightMin.y;
            if (gap < 0.002f) return;
            float len = Mathf.Min(0.07f, sightMax.z - sightMin.z);
            CreateBox(parent, "mount", new Vector3(0f, gap * 0.5f, (sightMin.z + sightMax.z) * 0.5f), new Vector3(0.032f, gap + 0.002f, len), Quaternion.identity, mat, tint, applyTint);
        }

        /// <summary>
        /// Núm khoá nòng của súng bắn tỉa lên đạn tay (toạ độ nhóm súng, lúc khoá đóng): tay phải tới đây khi kéo khoá.
        /// AWM đo từ hộp bao của mesh "action" (x 0,011–0,042, z 0,03–0,18); Kar98k là quả nắm cần khoá trong guns_new.py.
        /// </summary>
        public static Vector3 BoltKnob(string weaponId)
        {
            switch (weaponId)
            {
                case "awm": return new Vector3(0.038f, 0.09f, 0.05f);
                case "kar98k": return new Vector3(0.038f, 0.067f, -0.025f);
                default: return new Vector3(0.03f, Get(weaponId).Muzzle.y - 0.005f, 0.07f);
            }
        }

        public static float OpticHeight(string sight)
        {
            switch (sight)
            {
                case "reddot": return 0.024f;
                case "holo": return 0.028f;
                case "x2": return 0.032f;
                case "x4": return 0.036f;
                case "x8": return 0.04f;
                case "x15": return 0.044f;
                case "x20": return 0.048f;
                default: return 0.012f;
            }
        }

        public static float AimLineHeight(string weaponId, string sight)
        {
            return !string.IsNullOrEmpty(sight)
                ? RailMount(weaponId).y + OpticHeight(sight)
                : Get(weaponId).Sight;
        }

        public static float MuzzleExtra(string weaponId, string atts)
        {
            if (string.IsNullOrEmpty(atts))
            {
                return 0f;
            }

            bool pistol = Get(weaponId).Stock == 0f;
            string[] list = atts.Split(',');
            for (int i = 0; i < list.Length; i++)
            {
                string id = list[i];
                if (id == "suppressor") return pistol ? 0.12f : 0.17f;
                if (id == "comp" || id == "flashhider") return 0.055f;
                if (id == "choke") return 0.03f;
            }
            return 0f;
        }

        public static Vector3 MuzzleOffset(string weaponId, string atts)
        {
            Vector3 m = Get(weaponId).Muzzle;
            m.z += MuzzleExtra(weaponId, atts);
            return m;
        }

        public static Vector3 SupportOffset(string weaponId, string atts)
        {
            Vector3 p = Get(weaponId).Support;
            if (string.IsNullOrEmpty(atts))
            {
                return p;
            }

            string[] list = atts.Split(',');
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] == "vgrip")
                {
                    p.y -= 0.075f;
                    return p;
                }
                if (list[i] == "agrip")
                {
                    p.y -= 0.035f;
                    p.z += 0.02f; // trong TS trừ Z là gần tay cầm; wait: support.z là dương, trong TS p[2] -= 0.02
                    p.z -= 0.04f; // sửa lại: giữ đúng -0.02f so với ban đầu:
                    p = Get(weaponId).Support;
                    p.y -= 0.035f;
                    p.z -= 0.02f;
                    return p;
                }
                if (list[i] == "halfgrip")
                {
                    p.y -= 0.03f;
                    return p;
                }
            }
            return p;
        }

        /// <summary>
        /// Phủ vật liệu nướng riêng của khẩu (Materials/Guns/Resources/GunMats, atlas màu / normal / mặt nạ) lên các vật liệu giữ chỗ
        /// "gear:*" của GLB. Khẩu không có (AKM, P92 mang ảnh trong GLB; khẩu chưa làm) giữ nguyên để đường gear_* cũ xử lý.
        /// </summary>
        public static void ApplyBakedMaterial(Transform gun, string weaponId)
        {
            Material baked = Resources.Load<Material>("GunMats/gun_" + weaponId);
            if (baked == null) return;
            foreach (Renderer r in gun.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name == "ads") r.gameObject.SetActive(false); // khung ngắm chỉ bật khi áp mắt (WeaponViewModel.Scope.cs)
                if (r.name == "tripod") r.gameObject.SetActive(false); // TOW đang vác trên vai: bệ ba chân sẽ lơ lửng
                if (r.name == "dot") // chấm đỏ của kính dựng sẵn: cùng vật liệu với chấm của ống red dot
                {
                    r.sharedMaterial = Resources.Load<Material>("GunMats/gun_reticle");
                    continue;
                }

                Material[] shared = r.sharedMaterials;
                for (int i = 0; i < shared.Length; i++)
                    if (shared[i] != null && shared[i].name.StartsWith("gear:", StringComparison.OrdinalIgnoreCase)) shared[i] = baked;
                r.sharedMaterials = shared;
            }
        }

        /// <summary>
        /// Tạo mô hình thủ tục tối giản (body / mag / action) cho khẩu chưa có GLB hoặc GLB chưa nạp được.
        /// </summary>
        public static void BuildProceduralGun(Transform parent, string weaponId, string weaponClass, Material baseMat, out Transform magTransform, out Transform actionTransform, Func<string, Material> resolveMat = null)
        {
            Spec s = Get(weaponId);
            bool isPistol = weaponClass == "pistol" || s.Stock == 0f;
            Material metalMat = resolveMat?.Invoke("metal") ?? baseMat;
            Material polyMat = resolveMat?.Invoke("poly") ?? baseMat;
            Material steelMat = resolveMat?.Invoke("steel") ?? baseMat;
            Material stockMat = (weaponId == "kar98k" || weaponId == "s686" || weaponId == "s1897" || weaponId == "dp28")
                ? (resolveMat?.Invoke("wood") ?? baseMat)
                : polyMat;
            bool tintFallback = resolveMat == null;

            var body = new GameObject("body");
            body.transform.SetParent(parent, false);

            // Tay cầm.
            CreateBox(body.transform, "grip", new Vector3(0f, -0.01f, -0.01f), new Vector3(0.032f, 0.105f, 0.045f), Quaternion.Euler(17f, 0f, 0f), polyMat, tintFallback ? new Color(0.16f, 0.17f, 0.18f) : Color.white, tintFallback);
            // Thân chính + nòng.
            float recLen = isPistol ? 0.16f : 0.32f;
            float recZ = isPistol ? 0.06f : 0.08f;
            CreateBox(body.transform, "receiver", new Vector3(0f, s.Muzzle.y - 0.02f, recZ), new Vector3(0.046f, 0.062f, recLen), Quaternion.identity, metalMat, tintFallback ? new Color(0.20f, 0.21f, 0.23f) : Color.white, tintFallback);
            float barrelStart = recZ + recLen * 0.5f;
            float barrelLen = Mathf.Max(0.04f, s.Muzzle.z - barrelStart);
            CreateCylinder(body.transform, "barrel", new Vector3(0f, s.Muzzle.y, barrelStart + barrelLen * 0.5f), 0.012f, barrelLen, Quaternion.Euler(90f, 0f, 0f), metalMat, tintFallback ? new Color(0.15f, 0.16f, 0.17f) : Color.white, tintFallback);

            // Báng súng nếu là súng dài.
            if (s.Stock > 0.05f)
            {
                CreateBox(body.transform, "stock", new Vector3(0f, s.Muzzle.y - 0.02f, -s.Stock * 0.5f), new Vector3(0.038f, 0.09f, s.Stock), Quaternion.identity, stockMat, tintFallback ? new Color(0.26f, 0.20f, 0.14f) : Color.white, tintFallback);
            }

            // Đầu ruồi (đứng trên nòng) + thước ngắm sau (đứng trên nắp thân), đỉnh đúng độ cao đường ngắm Sight; chân lún 2 mm vào thân để không hở.
            Color sightTint = tintFallback ? new Color(0.15f, 0.16f, 0.17f) : Color.white;
            float barrelTop = s.Muzzle.y + 0.012f - 0.002f, recTop = s.Muzzle.y + 0.011f - 0.002f, sightTop = s.Sight + 0.002f;
            CreateBox(body.transform, "front_sight", new Vector3(0f, (barrelTop + sightTop) * 0.5f, s.Muzzle.z - 0.04f), new Vector3(0.006f, sightTop - barrelTop, 0.01f), Quaternion.identity, metalMat, sightTint, tintFallback);
            CreateBox(body.transform, "rear_sight_l", new Vector3(-0.011f, (recTop + sightTop) * 0.5f, -0.04f), new Vector3(0.008f, sightTop - recTop, 0.012f), Quaternion.identity, metalMat, sightTint, tintFallback);
            CreateBox(body.transform, "rear_sight_r", new Vector3(0.011f, (recTop + sightTop) * 0.5f, -0.04f), new Vector3(0.008f, sightTop - recTop, 0.012f), Quaternion.identity, metalMat, sightTint, tintFallback);

            // Băng đạn.
            var magGo = new GameObject("mag");
            magGo.transform.SetParent(parent, false);
            if (s.HasMag)
            {
                Vector3 mc = s.MagCenter;
                Vector3 magSize = isPistol ? new Vector3(0.024f, 0.095f, 0.036f) : new Vector3(0.028f, 0.16f, 0.064f);
                CreateBox(magGo.transform, "mag_mesh", mc, magSize, Quaternion.Euler(-8f, 0f, 0f), polyMat, tintFallback ? new Color(0.18f, 0.18f, 0.19f) : Color.white, tintFallback);
            }
            magTransform = magGo.transform;

            // Khoá nòng / khối trượt.
            var actGo = new GameObject("action");
            actGo.transform.SetParent(parent, false);
            CreateBox(actGo.transform, "bolt", new Vector3(isPistol ? 0f : 0.025f, s.Muzzle.y + 0.005f, recZ), isPistol ? new Vector3(0.032f, 0.032f, 0.18f) : new Vector3(0.008f, 0.018f, 0.06f), Quaternion.identity, steelMat, tintFallback ? new Color(0.55f, 0.57f, 0.6f) : Color.white, tintFallback);
            actionTransform = actGo.transform;
        }

        /// <summary>Hộp bao của ống ngắm thủ tục (cùng toạ độ gốc ống): đáy y = 0 (đã có chân đế), dài theo loại ống.</summary>
        public static void ProceduralSightBounds(string sightId, out Vector3 min, out Vector3 max)
        {
            bool dot = sightId == "reddot" || sightId == "holo";
            float len = dot ? 0.04f : sightId == "x2" ? 0.09f : sightId == "x4" ? 0.14f : sightId == "x8" ? 0.20f : 0.25f;
            float h = OpticHeight(sightId);
            min = new Vector3(-0.02f, 0f, -len * 0.5f);
            max = new Vector3(0.02f, h + (dot ? 0.017f : 0.018f), len * 0.5f);
        }

        public static void BuildProceduralSight(Transform parent, string sightId, Material baseMat, Func<string, Material> resolveMat = null)
        {
            HideBuiltinOptic(parent);
            float h = OpticHeight(sightId);
            Material mat = resolveMat?.Invoke("metal") ?? baseMat;
            bool tint = resolveMat == null;
            Color metal = new Color(0.18f, 0.19f, 0.20f);
            CreateBox(parent, "mount", new Vector3(0f, 0.006f, 0f), new Vector3(0.032f, 0.012f, 0.07f), Quaternion.identity, mat, metal, tint);
            if (sightId == "reddot" || sightId == "holo")
            {
                CreateBox(parent, "frame_l", new Vector3(-0.018f, h, 0.015f), new Vector3(0.004f, 0.032f, 0.035f), Quaternion.identity, mat, metal, tint);
                CreateBox(parent, "frame_r", new Vector3(0.018f, h, 0.015f), new Vector3(0.004f, 0.032f, 0.035f), Quaternion.identity, mat, metal, tint);
                CreateBox(parent, "frame_top", new Vector3(0f, h + 0.017f, 0.015f), new Vector3(0.04f, 0.005f, 0.035f), Quaternion.identity, mat, metal, tint);
            }
            else
            {
                float len = sightId == "x2" ? 0.09f : sightId == "x4" ? 0.14f : sightId == "x8" ? 0.20f : 0.25f;
                CreateCylinder(parent, "tube", new Vector3(0f, h, 0f), 0.018f, len, Quaternion.Euler(90f, 0f, 0f), mat, metal, tint);
            }
        }

        public static void BuildProceduralMuzzleAttachment(Transform parent, string attId, bool pistol, Material baseMat, Func<string, Material> resolveMat = null)
        {
            Material mat = resolveMat?.Invoke("metal") ?? baseMat;
            bool tint = resolveMat == null;
            Color metal = new Color(0.16f, 0.17f, 0.18f);
            if (attId == "suppressor")
            {
                float len = pistol ? 0.12f : 0.17f;
                float r = pistol ? 0.014f : 0.019f;
                CreateCylinder(parent, "suppressor", new Vector3(0f, 0f, len * 0.5f), r, len, Quaternion.Euler(90f, 0f, 0f), mat, metal, tint);
            }
            else if (attId == "comp" || attId == "flashhider")
            {
                CreateCylinder(parent, attId, new Vector3(0f, 0f, 0.027f), 0.013f, 0.055f, Quaternion.Euler(90f, 0f, 0f), mat, metal, tint);
            }
            else if (attId == "choke")
            {
                CreateCylinder(parent, "choke", new Vector3(0f, 0f, 0.015f), 0.015f, 0.03f, Quaternion.Euler(90f, 0f, 0f), mat, metal, tint);
            }
        }

        // Edit mode (test, màn xem súng) không cho Destroy: dùng DestroyImmediate.
        private static void DestroyCollider(GameObject go)
        {
            Collider c = go.GetComponent<Collider>();
            if (c == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(c);
            else UnityEngine.Object.DestroyImmediate(c);
        }

        private static void CreateBox(Transform parent, string name, Vector3 pos, Vector3 scale, Quaternion rot, Material mat, Color color, bool applyTint = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            DestroyCollider(go);
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                if (mat != null) r.sharedMaterial = mat;
                if (applyTint)
                {
                    var mpb = new MaterialPropertyBlock();
                    mpb.SetColor("_BaseColor", color);
                    r.SetPropertyBlock(mpb);
                }
            }
        }

        private static void CreateCylinder(Transform parent, string name, Vector3 pos, float radius, float length, Quaternion rot, Material mat, Color color, bool applyTint = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
            DestroyCollider(go);
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                if (mat != null) r.sharedMaterial = mat;
                if (applyTint)
                {
                    var mpb = new MaterialPropertyBlock();
                    mpb.SetColor("_BaseColor", color);
                    r.SetPropertyBlock(mpb);
                }
            }
        }
    }
}

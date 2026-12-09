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

        // Lưu ý: GunModel.tsx có bên phải = -x, trái = +x. Sang Unity (glTFast đảo X): bên phải = +x, trái = -x.
        private static readonly Dictionary<string, Spec> Specs = new Dictionary<string, Spec>(StringComparer.Ordinal)
        {
            ["p92"] = new Spec(new Vector3(0f, 0.075f, 0.165f), 0.094f, new Vector3(-0.024f, -0.012f, 0.005f), 0f, new Vector3(0.016f, 0.08f, 0.07f), 0.03f, true, new Vector3(0f, -0.015f, -0.012f)),
            ["deagle"] = new Spec(new Vector3(0f, 0.085f, 0.215f), 0.108f, new Vector3(-0.026f, -0.014f, 0.005f), 0f, new Vector3(0.019f, 0.09f, 0.09f), 0.035f, true, new Vector3(0f, -0.02f, -0.015f)),
            ["ump45"] = new Spec(new Vector3(0f, 0.095f, 0.35f), 0.165f, new Vector3(0f, 0.03f, 0.22f), 0.31f, new Vector3(0.028f, 0.1f, 0.07f), 0.025f, true, new Vector3(0f, -0.045f, 0.13f)),
            ["vector"] = new Spec(new Vector3(0f, 0.095f, 0.355f), 0.16f, new Vector3(0f, 0.025f, 0.21f), 0.29f, new Vector3(0.026f, 0.105f, 0.07f), 0.025f, true, new Vector3(0f, -0.07f, 0.1f)),
            ["m416"] = new Spec(new Vector3(0f, 0.105f, 0.565f), 0.172f, new Vector3(0f, 0.06f, 0.3f), 0.34f, new Vector3(0.028f, 0.115f, 0.06f), 0.02f, true, new Vector3(0f, -0.03f, 0.115f)),
            ["akm"] = new Spec(new Vector3(0f, 0.09f, 0.68f), 0.145f, new Vector3(0f, 0.055f, 0.29f), 0.41f, new Vector3(0.026f, 0.1f, 0.06f), 0.03f, true, new Vector3(0f, -0.04f, 0.14f)),
            ["scar"] = new Spec(new Vector3(0f, 0.1f, 0.51f), 0.178f, new Vector3(0f, 0.06f, 0.28f), 0.36f, new Vector3(0.028f, 0.115f, 0.07f), 0.02f, true, new Vector3(0f, -0.03f, 0.115f)),
            ["m249"] = new Spec(new Vector3(0f, 0.09f, 0.66f), 0.185f, new Vector3(0f, 0.045f, 0.3f), 0.4f, new Vector3(0.035f, 0.105f, 0.08f), 0.02f, true, new Vector3(0f, -0.04f, 0.1f)),
            ["dp28"] = new Spec(new Vector3(0f, 0.09f, 0.68f), 0.155f, new Vector3(0f, 0.045f, 0.28f), 0.42f, new Vector3(0.026f, 0.09f, 0.07f), 0.02f, true, new Vector3(0f, 0.14f, 0.06f)),
            ["minigun"] = new Spec(new Vector3(0f, 0.08f, 0.78f), 0.2f, new Vector3(0f, 0.15f, 0.35f), 0.18f, new Vector3(0.08f, 0.05f, 0.08f), 0f, true, new Vector3(0f, -0.06f, 0.08f)),
            ["s686"] = new Spec(new Vector3(0f, 0.095f, 0.66f), 0.118f, new Vector3(0f, 0.04f, 0.34f), 0.41f, new Vector3(0.02f, 0.09f, 0.05f), 0f, false, new Vector3(0f, -0.1f, 0.1f)),
            ["s1897"] = new Spec(new Vector3(0f, 0.1f, 0.67f), 0.12f, new Vector3(0f, 0.04f, 0.32f), 0.41f, new Vector3(0.022f, 0.095f, 0.08f), 0.06f, false, new Vector3(0f, -0.1f, 0.1f)),
            ["sks"] = new Spec(new Vector3(0f, 0.085f, 0.66f), 0.128f, new Vector3(0f, 0.035f, 0.27f), 0.4f, new Vector3(0.022f, 0.095f, 0.07f), 0.025f, true, new Vector3(0f, -0.02f, 0.12f)),
            ["kar98k"] = new Spec(new Vector3(0f, 0.09f, 0.7f), 0.145f, new Vector3(0f, 0.035f, 0.26f), 0.42f, new Vector3(0.022f, 0.1f, 0.04f), 0.07f, false, new Vector3(0f, -0.1f, 0.1f)),
            ["awm"] = new Spec(new Vector3(0f, 0.1f, 0.78f), 0.16f, new Vector3(0f, 0.04f, 0.29f), 0.43f, new Vector3(0.024f, 0.115f, 0.05f), 0.07f, true, new Vector3(0f, 0.015f, 0.07f)),
            ["rpg7"] = new Spec(new Vector3(0f, 0.1f, 0.64f), 0.17f, new Vector3(0f, 0.03f, 0.22f), 0.38f, new Vector3(0f, 0.1f, -0.35f), 0f, true, new Vector3(0f, 0.1f, 0.56f)),
            ["igla"] = new Spec(new Vector3(0f, 0.11f, 0.72f), 0.18f, new Vector3(0f, 0.03f, 0.26f), 0.42f, new Vector3(0f, 0.11f, -0.4f), 0f, true, new Vector3(0f, 0.11f, 0.62f)),
            ["tow"] = new Spec(new Vector3(0f, 0.1f, 0.68f), 0.17f, new Vector3(0f, 0.03f, 0.24f), 0.4f, new Vector3(0f, 0.1f, -0.38f), 0f, true, new Vector3(0f, 0.1f, 0.58f)),
        };

        private static readonly Spec DefaultSpec = Specs["m416"];

        public static Spec Get(string weaponId)
        {
            return !string.IsNullOrEmpty(weaponId) && Specs.TryGetValue(weaponId, out Spec s) ? s : DefaultSpec;
        }

        public static Vector3 RailMount(string weaponId)
        {
            Spec g = Get(weaponId);
            return new Vector3(0f, g.Sight - 0.012f, g.Stock == 0f ? 0.045f : 0.07f);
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

            // Đầu ruồi + thước ngắm sau đơn giản.
            CreateBox(body.transform, "front_sight", new Vector3(0f, s.Sight - 0.008f, s.Muzzle.z - 0.04f), new Vector3(0.006f, 0.022f, 0.01f), Quaternion.identity, metalMat, tintFallback ? new Color(0.15f, 0.16f, 0.17f) : Color.white, tintFallback);
            CreateBox(body.transform, "rear_sight_l", new Vector3(-0.011f, s.Sight - 0.004f, -0.04f), new Vector3(0.008f, 0.018f, 0.012f), Quaternion.identity, metalMat, tintFallback ? new Color(0.15f, 0.16f, 0.17f) : Color.white, tintFallback);
            CreateBox(body.transform, "rear_sight_r", new Vector3(0.011f, s.Sight - 0.004f, -0.04f), new Vector3(0.008f, 0.018f, 0.012f), Quaternion.identity, metalMat, tintFallback ? new Color(0.15f, 0.16f, 0.17f) : Color.white, tintFallback);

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

        public static void BuildProceduralSight(Transform parent, string sightId, Material baseMat, Func<string, Material> resolveMat = null)
        {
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

        private static void CreateBox(Transform parent, string name, Vector3 pos, Vector3 scale, Quaternion rot, Material mat, Color color, bool applyTint = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            UnityEngine.Object.Destroy(go.GetComponent<Collider>());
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
            UnityEngine.Object.Destroy(go.GetComponent<Collider>());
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

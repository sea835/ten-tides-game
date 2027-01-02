using TenTides.Core.Weapons;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Túi đồ (phím J, UI/Bag): súng đang cầm nghiêng ra giữa, phơi sườn trái cho thấy năm điểm lắp; tay trái đi tới đúng chỗ
    /// tháo / lắp. Chỉ là hình: món chỉ đổi khi server đổi kit.
    /// </summary>
    public sealed partial class WeaponViewModel
    {
        private const float BagBlendSeconds = 0.22f;

        /// <summary>Bảng túi đồ đang mở: súng ra tư thế lắp đồ.</summary>
        public bool BagOpen;

        /// <summary>Ống / phụ kiện mẫu cho cờ chụp -tt-bag (null = theo kit thật).</summary>
        public string BagPreviewSight, BagPreviewAtts;

        /// <summary>Đóng băng động tác lắp ở mốc 0..1 để chụp; âm = chạy theo giờ.</summary>
        public float BagFitFreeze = -1f;

        private float _bagK;
        private string _fitPart;
        private string _fitOld = "";
        private double _fitStartMs;
        private double _fitSeconds;
        private float _fitT;
        private GameObject _heldNew, _heldOld;
        private Transform _hiddenMount;
        private string _fitNew = "";
        private string _heldKey;
        private readonly Dictionary<Material, Material> _cleanMags = new Dictionary<Material, Material>();
        private readonly List<(Renderer r, Material m)> _dirtyMag = new List<(Renderer, Material)>();

        public bool IsFitting => _fitPart != null;

        /// <summary>Điểm đang lắp (null khi không lắp): bảng chỉ giữ nhãn và đường chỉ của điểm này.</summary>
        public string FittingPart => _fitPart;

        /// <summary><paramref name="newId"/> là món đưa vào ("" khi chỉ tháo), <paramref name="oldId"/> là món đang lắp ("" nếu trống).</summary>
        public void BeginFit(string part, double nowMs, string newId, string oldId)
        {
            EndFit();
            _fitPart = part;
            _fitOld = oldId ?? "";
            _fitStartMs = nowMs;
            _fitSeconds = BagRules.Seconds(part);
            _fitNew = newId ?? "";
        }

        /// <summary>
        /// Món cầm tay dựng từ mô hình đang hiện, không dựng lúc BeginFit: khi đó súng có thể chưa được dựng (vừa mở túi / đổi khẩu)
        /// và bản sao băng sẽ là băng của khẩu trước.
        /// </summary>
        private void BuildHeldProps()
        {
            if (_heldKey == _builtKey) return;
            _heldKey = _builtKey;
            DestroyObj(_heldNew);
            DestroyObj(_heldOld);
            if (_fitPart == "mag") CleanMag();
            _heldNew = BuildHeld(_fitPart, _fitNew);
            // Băng cũ là chính băng trên súng (đi theo tay), không cần dựng bản sao.
            _heldOld = _fitPart == "mag" ? null : BuildHeld(_fitPart, _fitOld);
        }

        public void CancelFit() => EndFit();

        /// <summary>
        /// Ảnh nướng của khẩu tính phần băng khuất trong ổ là "kẽ": phủ bụi nâu và tối AO, rút ra thì trông như vân gỗ.
        /// Lúc lắp băng dùng bản màu trơn (vẫn giữ normal / mặt nạ, cùng keyword nên bản build không cắt biến thể).
        /// </summary>
        private void CleanMag()
        {
            if (_magTransform == null) return;
            foreach (Renderer r in _magTransform.GetComponentsInChildren<Renderer>(true))
            {
                Material src = r.sharedMaterial;
                if (src == null || !src.name.StartsWith("gun_", System.StringComparison.Ordinal)) continue; // AKM, P92, skin: giữ nguyên
                if (!_cleanMags.TryGetValue(src, out Material clean) || clean == null)
                {
                    clean = new Material(src) { name = src.name + "_mag" };
                    clean.SetTexture("_BaseMap", null);
                    clean.SetColor("_BaseColor", new Color32(46, 48, 51, 255));
                    clean.SetFloat("_OcclusionStrength", 0f);
                    _cleanMags[src] = clean;
                }

                _dirtyMag.Add((r, src));
                r.sharedMaterial = clean;
            }
        }

        private void EndFit()
        {
            _fitPart = null;
            DestroyObj(_heldNew);
            DestroyObj(_heldOld);
            _heldNew = _heldOld = null;
            _heldKey = null;
            foreach ((Renderer r, Material m) in _dirtyMag)
                if (r != null) r.sharedMaterial = m;
            _dirtyMag.Clear();
            if (_hiddenMount != null) _hiddenMount.gameObject.SetActive(true);
            _hiddenMount = null;
        }

        /// <summary>Món cầm trong tay trái: đúng mô hình phụ kiện lắp trên súng; tay cầm và báng súng không có mô hình nên dựng khối đơn giản.</summary>
        private GameObject BuildHeld(string part, string id)
        {
            // Băng "" là băng thường lắp lại sau khi tháo băng mở rộng.
            if (_leftG == null || (string.IsNullOrEmpty(id) && part != "mag")) return null;
            var holder = new GameObject($"Held_{part}_{id}");
            Transform h = holder.transform;
            System.Func<string, Material> gear = key => ResolveGearMaterial("gear:" + key);
            Material metal = ResolveGearMaterial("gear:metal") ?? _procGunMat;
            if (part == "sight")
            {
                GameObject prefab = _db != null ? _db.GetSightPrefab(id) : null;
                if (prefab != null) Instantiate(prefab, h, false);
                else GunSpecs.BuildProceduralSight(h, id, _procGunMat, gear);
            }
            else if (part == "muzzle")
            {
                GameObject prefab = _db != null ? _db.GetMuzzlePrefab(id) : null;
                if (prefab != null) Instantiate(prefab, h, false);
                else GunSpecs.BuildProceduralMuzzleAttachment(h, id, _weaponClass == "pistol", _procGunMat, gear);
            }
            else if (part == "mag")
            {
                if (_magTransform != null)
                {
                    GameObject mag = Instantiate(_magTransform.gameObject);
                    mag.SetActive(true);
                    Vector3 size = _magTransform.lossyScale;
                    bool longNow = HasAttachment(_atts, "extmag") || HasAttachment(_atts, "extquick");
                    bool longNew = id == "extmag" || id == "extquick";
                    if (longNow != longNew) size.y *= longNew ? 1.35f : 1f / 1.35f;
                    mag.transform.localScale = size;
                    mag.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Inverse(_gunG.rotation) * _magTransform.rotation);
                    mag.transform.SetParent(h, true);
                }
            }
            else if (id == "vgrip" || id == "halfgrip")
            {
                Piece(h, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0f), new Vector3(0.03f, id == "vgrip" ? 0.045f : 0.026f, 0.03f), Vector3.zero, metal);
                Piece(h, PrimitiveType.Cube, new Vector3(0f, id == "vgrip" ? 0.05f : 0.031f, 0f), new Vector3(0.028f, 0.012f, 0.05f), Vector3.zero, metal);
            }
            else if (id == "agrip")
            {
                Piece(h, PrimitiveType.Cube, new Vector3(0f, 0.015f, 0f), new Vector3(0.03f, 0.018f, 0.1f), Vector3.zero, metal);
                Piece(h, PrimitiveType.Cube, new Vector3(0f, -0.015f, -0.005f), new Vector3(0.028f, 0.055f, 0.028f), new Vector3(38f, 0f, 0f), metal);
            }
            else if (id == "bipod")
            {
                Piece(h, PrimitiveType.Cube, new Vector3(0f, 0.07f, 0f), new Vector3(0.05f, 0.018f, 0.03f), Vector3.zero, metal);
                Piece(h, PrimitiveType.Cylinder, new Vector3(-0.03f, 0f, 0f), new Vector3(0.012f, 0.07f, 0.012f), new Vector3(0f, 0f, -18f), metal);
                Piece(h, PrimitiveType.Cylinder, new Vector3(0.03f, 0f, 0f), new Vector3(0.012f, 0.07f, 0.012f), new Vector3(0f, 0f, 18f), metal);
            }
            else if (id == Flashlight.Id)
            {
                Flashlight.Build(h, Vector3.zero, metal, viewLayer);
            }
            else if (id == "cheekpad")
            {
                Piece(h, PrimitiveType.Cube, Vector3.zero, new Vector3(0.045f, 0.028f, 0.12f), Vector3.zero, metal);
            }
            else
            {
                Piece(h, PrimitiveType.Cube, new Vector3(0f, 0.035f, 0f), new Vector3(0.028f, 0.028f, 0.15f), Vector3.zero, metal);
                Piece(h, PrimitiveType.Cube, new Vector3(0f, 0f, -0.075f), new Vector3(0.036f, 0.105f, 0.022f), Vector3.zero, metal);
                Piece(h, PrimitiveType.Cube, new Vector3(0f, -0.005f, -0.01f), new Vector3(0.018f, 0.018f, 0.14f), new Vector3(-28f, 0f, 0f), metal);
            }

            // Đặt món vào lòng bàn tay, nhích về phía mắt (-x) để ngón tay không che hết.
            Bounds b = default;
            bool any = false;
            foreach (Renderer r in holder.GetComponentsInChildren<Renderer>(true))
            {
                if (any) b.Encapsulate(r.bounds);
                else b = r.bounds;
                any = true;
            }

            h.SetParent(_leftG, false);
            // Băng: bàn tay ôm phần dưới, đúng như MeasureMagGrip, để lúc ấn vào khớp đúng ổ. Món khác: tâm vào lòng bàn tay.
            Vector3 inPalm = part == "mag" ? new Vector3(0.022f, b.extents.y - 0.045f, 0f) : new Vector3(-0.028f, 0.014f, 0.022f);
            h.localPosition = PalmFromGrip + inPalm - b.center;
            ApplyViewLayerAndShadows(holder);
            foreach (Transform t in holder.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = viewLayer;
            holder.SetActive(false);
            return holder;
        }

        private static void Piece(Transform parent, PrimitiveType type, Vector3 at, Vector3 scale, Vector3 euler, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            DestroyObj(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        /// <summary>Vị trí điểm lắp trên mô hình, toạ độ viewport của camera súng (0..1, gốc dưới trái). False nếu súng không hiện.</summary>
        public bool TryBagAnchor(string part, out Vector2 viewport)
        {
            viewport = default;
            if (_gunVisualRoot == null || viewCamera == null || !viewCamera.enabled) return false;
            Vector3 v = viewCamera.WorldToViewportPoint(_gunG.TransformPoint(FitPoint(part)));
            viewport = v;
            return v.z > 0f;
        }

        /// <summary>Điểm lắp trong toạ độ nhóm súng.</summary>
        private Vector3 FitPoint(string part)
        {
            GunSpecs.Spec spec = GunSpecs.Get(_weaponId);
            switch (part)
            {
                case "sight": return GunSpecs.RailMount(_weaponId) + Vector3.up * 0.02f;
                case "muzzle": return _muzzleRef.localPosition;
                case "grip": return spec.Support;
                case "light": return Flashlight.Mount(spec.Muzzle, _weaponClass == "pistol");
                case "mag": return _magGrip + PalmFromGrip;
                default: return new Vector3(0f, spec.Muzzle.y - 0.045f, -spec.Stock * 0.65f);
            }
        }

        private void ApplyFittingPreview(ref string sightId, ref string atts)
        {
            if (!BagOpen) return;
            if (BagPreviewSight != null) sightId = BagPreviewSight;
            if (BagPreviewAtts != null) atts = BagPreviewAtts;
        }

        /// <summary>Hoà tư thế bình thường sang tư thế lắp đồ (súng ngang trước mặt, nòng sang trái, nửa trên màn hình để trống).</summary>
        private void ApplyBagPose(double nowMs, float dt, float raise)
        {
            _bagK = Mathf.MoveTowards(_bagK, BagOpen ? 1f : 0f, dt / BagBlendSeconds);
            if (_fitPart != null)
            {
                _fitT = BagFitFreeze >= 0f ? BagFitFreeze : (float)((nowMs - _fitStartMs) / (_fitSeconds * 1000.0));
                if (_fitT >= 1f || !BagOpen) EndFit();
            }

            if (_bagK <= 0f) return;
            GunSpecs.Spec spec = GunSpecs.Get(_weaponId);
            bool pistol = _weaponClass == "pistol";
            // Lắp báng: xoay súng cho nòng chếch ra trước, báng về phía tay trái (để ngang thì tay trái phải vắt qua tay phải).
            float swing = _fitPart == "stock" ? Ramp(_fitT, 0f, 0.28f) * (1f - Ramp(_fitT, 0.74f, 1f)) : 0f;
            var rot = Quaternion.AngleAxis(-0.06f * Mathf.Rad2Deg, Vector3.right)
                * Quaternion.AngleAxis(-Mathf.Lerp(1.28f, -0.5f, swing) * Mathf.Rad2Deg, Vector3.up)
                * Quaternion.AngleAxis(-0.18f * Mathf.Rad2Deg, Vector3.forward);
            var center = pistol ? new Vector3(-0.08f, -0.09f, 0.48f) : new Vector3(-0.11f, -0.14f, 0.72f);
            center = Vector3.Lerp(center, new Vector3(0.03f, -0.11f, center.z), swing);
            // Lắp băng: nâng súng để bàn tay cầm băng không chui xuống sau khung máu.
            if (_fitPart == "mag") center.y += 0.07f * Ramp(_fitT, 0f, 0.2f) * (1f - Ramp(_fitT, 0.82f, 1f));
            Vector3 pos = center - rot * new Vector3(0f, spec.Muzzle.y * 0.7f, (spec.Muzzle.z - spec.Stock) * 0.5f);
            pos += Vector3.down * (raise * 0.25f); // đổi súng bằng 1/2/3 vẫn thấy cất / rút
            float k = Mathf.SmoothStep(0f, 1f, _bagK);
            _gunG.localPosition = Vector3.Lerp(_gunG.localPosition, pos, k);
            _gunG.localRotation = Quaternion.Slerp(_gunG.localRotation, rot, k);
        }

        /// <summary>
        /// Tay cầm món mới đi tới (0–0,3), ấn vào theo trục lắp (0,3–0,48), đổi tay ở 0,52, rút món cũ ra (0,56–0,74), mang về (0,82–1).
        /// Riêng băng đạn (ổ chỉ chứa một): rút băng cũ (0,22–0,34), tay cầm băng mới dưới ổ (0,34–0,5), ấn vào (0,5–0,75).
        /// </summary>
        private void FittingHands(ref Vector3 hand, ref Vector3 magOffset, ref float leftHold)
        {
            if (_fitPart == null || _bagK <= 0f) return;
            BuildHeldProps();
            float t = _fitT;
            float reach = Ramp(t, 0f, 0.22f) * (1f - Ramp(t, 0.82f, 1f));
            float gap = 1f - Ramp(t, 0.3f, 0.48f) + Ramp(t, 0.56f, 0.74f);
            Vector3 away;
            switch (_fitPart)
            {
                case "sight": away = new Vector3(-0.02f, 0.09f, -0.02f); break;
                case "muzzle": away = new Vector3(0f, 0f, 0.1f); break;
                case "light": away = new Vector3(0.09f, 0f, 0f); break;
                case "stock": away = new Vector3(0f, -0.02f, -0.09f); break;
                case "mag":
                    away = new Vector3(-0.02f, -0.11f, 0f);
                    gap = Ramp(t, 0.22f, 0.34f) - Ramp(t, 0.5f, 0.75f);
                    break;
                default: away = new Vector3(-0.02f, -0.12f, 0f); break;
            }

            hand = Vector3.Lerp(hand, FitPoint(_fitPart) - PalmFromGrip + away * gap, reach);
            // Vặn đầu nòng / xiết ốc: cổ tay xoay vòng nhỏ lúc siết vào và lúc nới ra.
            if (_fitPart == "muzzle" || _fitPart == "sight")
            {
                float turn = Bump(t, 0.42f, 0.5f) + Bump(t, 0.54f, 0.64f);
                hand += new Vector3(Mathf.Sin(t * 90f), Mathf.Cos(t * 90f), 0f) * (0.012f * turn);
            }

            if (_fitPart == "mag")
            {
                bool carrying = t >= 0.34f && t < 0.75f && _heldNew != null;
                if (t < 0.34f) magOffset = away * gap; // băng cũ đi theo tay ra khỏi ổ
                if (_heldNew != null) _heldNew.SetActive(carrying);
                HideMounted(carrying);
            }
            else
            {
                bool leaving = t >= 0.52f;
                if (_heldNew != null) _heldNew.SetActive(!leaving);
                bool holdingOld = leaving && t < 0.9f && _heldOld != null;
                if (_heldOld != null) _heldOld.SetActive(holdingOld);
                HideMounted(holdingOld);
            }

            leftHold = Mathf.Max(leftHold, reach);
            _gunG.localPosition += Vector3.down * (0.012f * Bump(t, 0.46f, 0.56f)); // khớp vào: súng nảy
        }

        /// <summary>Món cũ đang ở trong tay thì giấu bản trên súng (bị từ chối hay huỷ thì hiện lại).</summary>
        private void HideMounted(bool hide)
        {
            if (hide && _hiddenMount == null && _gunVisualRoot != null)
            {
                string node = _fitPart == "sight" ? "Sight_" : _fitPart == "muzzle" ? "MuzzleAtt_" : null;
                _hiddenMount = _fitPart == "mag" ? _magTransform : node != null ? _gunVisualRoot.Find(node + _fitOld) : null;
            }

            if (_hiddenMount != null) _hiddenMount.gameObject.SetActive(!hide);
        }
    }
}

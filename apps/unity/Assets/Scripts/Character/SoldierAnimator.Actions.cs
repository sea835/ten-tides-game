using System;
using System.Collections.Generic;
using TenTides.Core.Character;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Nạp đạn, lên khoá nòng và ném lựu đạn nhìn từ ngoài (W27). Băng đạn (`mag`) đi theo tay trái, khoá nòng (`action`)
    /// lùi theo tay kéo. Quỹ đạo ném lấy mẫu từ clip soldier_grenade_throw (đo bằng Blender), bắt đầu từ lúc thả tay.
    /// </summary>
    public sealed partial class SoldierAnimator
    {
        public const float THROW_SECONDS = 0.7f;
        private const float BLADE = 0.55f, BLADE_AIM = 0.8f, BLADE_RUN = 0.45f, HEAD_ROLL = 0.3f;
        // Rút chốt: giơ lựu đạn ra sau vai chờ ném; quá lâu (mất tin huỷ) thì hạ xuống.
        private const float COOK_IN = 0.25f, COOK_MAX = 8f;
        private static readonly Vector3 CookHand = new Vector3(-0.12f, 0.14f, -0.28f);
        private float _cookT;
        private const float HIT_TWIST = 7f, HIT_TWIST_GAIN = 0.6f;
        private const float RELOAD_FALLBACK = 2f, RELOAD_BLEND_OUT = 0.12f, ACTION_PULL = 0.06f;

        // Mốc nạp đạn (phần của thời gian nạp).
        private enum Spot { Support, Mag, MagLow, Pouch, Action, ActionBack }
        private static readonly (float t, Spot spot)[] ReloadKeys =
        {
            (0f, Spot.Support), (0.12f, Spot.Mag), (0.22f, Spot.MagLow), (0.38f, Spot.Pouch), (0.46f, Spot.Pouch),
            (0.60f, Spot.MagLow), (0.67f, Spot.Mag), (0.79f, Spot.Action), (0.86f, Spot.ActionBack), (0.89f, Spot.Action),
            (1f, Spot.Support),
        };

        // (giây, cổ tay phải so với vai phải (web), xoay thân, gập thân).
        private static readonly (float t, Vector3 hand, float yaw, float pitch)[] ThrowKeys =
        {
            (0f, new Vector3(-0.14f, 0.20f, 0.40f), 0.35f, 0.20f), // thả tay: cao, phía trước
            (0.12f, new Vector3(0.01f, -0.32f, 0.26f), 0.80f, 0.50f),
            (0.26f, new Vector3(-0.06f, -0.45f, 0.16f), 0.32f, 0.12f),
            (0.40f, new Vector3(-0.13f, -0.46f, 0.16f), -0.08f, 0f),
            (0.55f, new Vector3(-0.17f, -0.46f, 0.04f), -0.20f, 0f),
            (THROW_SECONDS, new Vector3(-0.08f, -0.35f, 0.14f), 0f, 0f),
        };

        private sealed class GunParts
        {
            public Transform Gun, Mag, Action;
            public Vector3 MagHome, ActionHome;   // vị trí cục bộ lúc nghỉ của bộ phận
            public Vector3 MagGrip, ActionGrip;   // điểm nắm trong hệ súng
            public Vector3 MagPivot, ActionPivot; // gốc bộ phận trong hệ súng
            public float Butt;                    // đế báng cách tay cầm bao xa (đo trên mesh)
            public float Muzzle;                  // đầu nòng cách tay cầm (đo khi cần chống nạng)
        }

        private readonly Dictionary<string, GunParts> _gunParts = new Dictionary<string, GunParts>(StringComparer.Ordinal);
        private GunParts _parts;
        private bool _reloading;
        private float _reloadT, _reloadDur, _reloadP, _reloadW;
        private bool _reloadPerShell;
        private float _throwW, _throwYaw, _throwPitch;
        private Vector3 _throwHand;
        private float _boltT = 99f;
        private int _boltFire = -1;
        private double _boltRpm;
        private BoltPose _boltPose;
        private readonly Spring _hitY = new Spring();
        private float _pendTwist;

        /// <summary>Tiến độ nạp 0–1; −1 khi không nạp.</summary>
        public float ReloadProgress => _reloading ? _reloadP : -1f;
        /// <summary>Thời gian của lần nạp đang chạy, lấy từ bảng súng (s).</summary>
        public float ReloadSeconds => _reloadDur;
        /// <summary>Mức tay đang theo hoạt ảnh nạp (mờ dần về 0 khi bị huỷ).</summary>
        public float ReloadWeight => _reloadW;
        public float ThrowWeight => _throwW;
        private bool Cooking => _act == "cook" && _cookT < COOK_MAX;
        public float BoltReach => _boltPose.Reach;
        public double HitTwistX => _hitY.X;

        /// <summary>Đạn lệch tâm thân làm vai xoay: dương = xoay sang trái (đẩy vai trái ra sau).</summary>
        private float HitTwist(double dirX, double dirZ, double endX, double endZ)
        {
            Vector3 p = transform.position;
            double yaw = -transform.eulerAngles.y * Mathf.Deg2Rad, c = Math.Cos(yaw), s = Math.Sin(yaw);
            double ex = endX + p.x, ez = endZ - p.z;
            double rx = ex * c - ez * s, rz = ex * s + ez * c;
            double dx = dirX * c - dirZ * s, dz = dirX * s + dirZ * c;
            return Mathf.Clamp((float)((rz * dx - rx * dz) / 0.2), -1f, 1f);
        }

        private void ActionsReset()
        {
            RestoreGunParts();
            _reloading = false;
            _reloadW = _reloadP = _reloadT = 0f;
            _throwW = _throwYaw = _throwPitch = _cookT = 0f;
            _boltT = 99f;
            _boltFire = -1;
            _boltPose = default;
            _flinchT = 99f;
            _flinchTorso = _flinchHead = default;
            _flinchDip = 0f;
        }

        private void UpdateActions(float dt, float span, string gunId)
        {
            // Nạp đạn: mạng chỉ cho biết "đang nạp", thời lượng lấy từ bảng súng.
            bool reload = gunId.Length > 0 && _motion.Reload >= 0f;
            if (reload)
            {
                if (!_reloading)
                {
                    _reloadT = 0f;
                    _reloadDur = ReloadDuration(gunId, out _reloadPerShell);
                }
                else _reloadT += Mathf.Min(span, 0.25f);
                float k = _reloadT / _reloadDur;
                _reloadP = _reloadPerShell ? k - Mathf.Floor(k) : Mathf.Min(1f, k);
                _reloadW = 1f;
            }
            else _reloadW = gunId.Length > 0 ? Mathf.Max(0f, _reloadW - dt / RELOAD_BLEND_OUT) : 0f;
            _reloading = reload;

            // Lên khoá nòng sau phát bắn (súng bắn tỉa không tự động).
            if (_motion.Firing != _boltFire)
            {
                if (_boltFire != -1) _boltT = 0f;
                _boltFire = _motion.Firing;
            }
            else _boltT += dt;
            _boltPose = default;
            if (_boltT < 5f && !reload)
            {
                _boltRpm = BoltRpm(gunId);
                if (_boltRpm > 0) BoltCycle.Evaluate(_boltT, _boltRpm, out _boltPose);
            }

            // Ném.
            _throwW = _throwYaw = _throwPitch = 0f;
            _cookT = _act == "cook" ? _cookT + dt : 0f;
            if (Cooking)
            {
                _actT = 0f; // bàn tay giữ dáng nắm (Fingers đọc _actT)
                _throwW = Mathf.SmoothStep(0f, 1f, _cookT / COOK_IN);
                _throwHand = CookHand;
                _throwYaw = -0.45f * _throwW;
                _throwPitch = -0.12f * _throwW;
            }
            else if (_act == "throw" && _actT < THROW_SECONDS)
            {
                // Lựu đạn đã bay khi tin tới: vào gần như ngay, ra êm.
                _throwW = Mathf.Clamp01(0.7f + _actT / 0.05f) * Mathf.Clamp01((THROW_SECONDS - _actT) / 0.15f);
                int i = 1;
                while (i < ThrowKeys.Length - 1 && ThrowKeys[i].t < _actT) i++;
                var a = ThrowKeys[i - 1];
                var b = ThrowKeys[i];
                float k = Mathf.InverseLerp(a.t, b.t, _actT);
                _throwHand = Vector3.Lerp(a.hand, b.hand, k);
                _throwYaw = Mathf.Lerp(a.yaw, b.yaw, k) * _throwW;
                _throwPitch = Mathf.Lerp(a.pitch, b.pitch, k) * _throwW;
            }
        }

        private float ReloadDuration(string gunId, out bool perShell)
        {
            perShell = false;
            WeaponCatalog c = weaponDatabase != null ? weaponDatabase.Tables?.Catalog : null;
            if (c == null || !c.Weapons.TryGetValue(gunId, out WeaponDef def)) return RELOAD_FALLBACK;
            perShell = def.Shell > 0;
            // Trạng thái lật hộp đạn kép không có trên mạng: coi như nạp thường.
            return Mathf.Max(0.3f, (float)Reload.ReloadTime(def, _motion.Atts ?? "", c, false));
        }

        private double BoltRpm(string gunId)
        {
            WeaponCatalog c = weaponDatabase != null ? weaponDatabase.Tables?.Catalog : null;
            return c != null && c.Weapons.TryGetValue(gunId, out WeaponDef def) && BoltCycle.Applies(def) ? def.Rpm : 0;
        }

        private void BindGunParts(string weaponId)
        {
            if (!_gunParts.TryGetValue(weaponId, out _parts))
            {
                Transform gun = _activeGunGo.transform;
                _parts = new GunParts { Gun = gun };
                foreach (Transform t in _activeGunGo.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "mag" && _parts.Mag == null) _parts.Mag = t;
                    else if (t.name == "action" && _parts.Action == null) _parts.Action = t;
                }

                _parts.Butt = MeasureButt(gun, _activeWeaponSpec.StockLength);
                Vector3 grip = GunLocal(_activeWeaponSpec.Grip);
                // Thiếu bộ phận: nắm vào chỗ hợp lý quanh khoá nòng.
                _parts.MagGrip = new Vector3(0f, grip.y + 0.02f, grip.z + 0.15f);
                _parts.ActionGrip = new Vector3(0f, grip.y + 0.13f, grip.z + 0.1f);
                if (_parts.Mag != null)
                {
                    _parts.MagHome = _parts.Mag.localPosition;
                    _parts.MagPivot = gun.InverseTransformPoint(_parts.Mag.position);
                    _parts.MagGrip = PartCenter(gun, _parts.Mag, _parts.MagGrip) + Vector3.down * (_activeWeaponSpec.IsPistol ? 0.04f : 0.03f);
                }
                if (_parts.Action != null)
                {
                    _parts.ActionHome = _parts.Action.localPosition;
                    _parts.ActionPivot = gun.InverseTransformPoint(_parts.Action.position);
                    _parts.ActionGrip = PartCenter(gun, _parts.Action, _parts.ActionGrip);
                }
                _gunParts[weaponId] = _parts;
            }
        }

        private float ButtLength => _parts != null ? _parts.Butt : _activeWeaponSpec.StockLength;

        private static float MeasureButt(Transform gun, float fallback)
        {
            float min = 0f;
            foreach (MeshFilter mf in gun.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    min = Mathf.Min(min, gun.InverseTransformPoint(mf.transform.TransformPoint(c)).z);
                }
            }
            return min < -0.05f ? -min : fallback;
        }

        // ------------------------------------------------------------------ giật trúng đạn

        private const float FLINCH_IN = 0.06f, FLINCH_HOLD = 0.1f, FLINCH_OUT = 0.4f;
        private const float FLINCH_CHEST = 0.19f, FLINCH_HEAD = 0.32f, FLINCH_DIP = 0.09f;
        private float _flinchT = 99f;
        private Vector2 _flinchDir;                 // hướng đạn bay trong hệ thân: x = cúi/ngửa, y = nghiêng
        private float _flinchChestA, _flinchHeadA, _flinchDipA;
        private Vector2 _flinchTorso, _flinchHead;  // cộng vào (rx, rz) web khung này
        private float _flinchDip;

        /// <summary>Cú giật thấy được, cộng thêm vào lò xo: chỉ đổi tư thế, không đổi đường đạn.</summary>
        private void StartFlinch(double dirX, double dirZ, double yaw, bool head, bool leg)
        {
            if (!HitReact.ToLocal(dirX, dirZ, yaw, out double lx, out double lz)) { lx = 0; lz = -1; }
            _flinchDir = new Vector2((float)lz, -(float)lx);
            _flinchChestA = head || leg ? FLINCH_CHEST * 0.35f : FLINCH_CHEST;
            _flinchHeadA = head ? FLINCH_HEAD : FLINCH_CHEST * 0.3f;
            _flinchDipA = leg ? FLINCH_DIP : 0f;
            _flinchT = 0f;
        }

        private void StepFlinch(float dt)
        {
            _flinchT += dt;
            float e = _flinchT < FLINCH_HOLD
                ? Mathf.Clamp01(_flinchT / FLINCH_IN)
                : 1f - Mathf.SmoothStep(0f, 1f, (_flinchT - FLINCH_HOLD) / FLINCH_OUT);
            _flinchTorso = _flinchDir * (_flinchChestA * e);
            _flinchHead = _flinchDir * (_flinchHeadA * e);
            _flinchDip = _flinchDipA * e;
        }

        private static Vector3 PartCenter(Transform gun, Transform part, Vector3 fallback)
        {
            MeshFilter mf = part.GetComponentInChildren<MeshFilter>(true);
            return mf != null && mf.sharedMesh != null ? gun.InverseTransformPoint(mf.transform.TransformPoint(mf.sharedMesh.bounds.center)) : fallback;
        }

        private void RestoreGunParts()
        {
            if (_parts == null) return;
            if (_parts.Mag != null)
            {
                _parts.Mag.localPosition = _parts.MagHome;
                if (!_parts.Mag.gameObject.activeSelf) _parts.Mag.gameObject.SetActive(true);
            }
            if (_parts.Action != null) _parts.Action.localPosition = _parts.ActionHome;
        }

        private Vector3 ReloadSpot(Spot spot, Vector3 support)
        {
            Transform gun = _parts.Gun;
            switch (spot)
            {
                case Spot.Mag: return gun.TransformPoint(_parts.MagGrip);
                case Spot.MagLow: return gun.TransformPoint(_parts.MagGrip + Vector3.down * 0.1f);
                case Spot.Pouch: return _rig.Torso.TransformPoint(new Vector3(-0.09f, 0.16f, 0.31f)); // túi băng ngực trái, ngoài giáp
                case Spot.Action: return gun.TransformPoint(_parts.ActionGrip);
                case Spot.ActionBack: return gun.TransformPoint(_parts.ActionGrip + Vector3.back * ACTION_PULL);
                default: return support;
            }
        }

        /// <summary>Đích lòng bàn tay trái: ốp lót, hoặc theo hoạt ảnh nạp; kéo theo băng đạn và khoá nòng.</summary>
        private Vector3 ReloadPalm(Vector3 support)
        {
            if (_parts == null) return support;
            Transform gun = _parts.Gun;
            float p = _reloadP, pull = _boltPose.Pull;
            Vector3 palm = support;
            if (_reloadW > 0f)
            {
                int i = 1;
                while (i < ReloadKeys.Length - 1 && ReloadKeys[i].t < p) i++;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ReloadKeys[i - 1].t, ReloadKeys[i].t, p));
                palm = Vector3.Lerp(ReloadSpot(ReloadKeys[i - 1].spot, support), ReloadSpot(ReloadKeys[i].spot, support), k);
                palm = Vector3.Lerp(support, palm, _reloadW);
                if (p > 0.79f && p < 0.89f) pull = Mathf.InverseLerp(0.79f, 0.86f, p) * _reloadW;
            }

            if (_parts.Mag != null)
            {
                bool held = _reloading && p > 0.12f && p < 0.67f;
                bool shown = !(held && p > 0.405f && p < 0.43f); // cất băng rỗng, rút băng mới
                if (_parts.Mag.gameObject.activeSelf != shown) _parts.Mag.gameObject.SetActive(shown);
                if (held) _parts.Mag.position = gun.TransformPoint(_parts.MagPivot + gun.InverseTransformPoint(palm) - _parts.MagGrip);
                else _parts.Mag.localPosition = _parts.MagHome;
            }
            if (_parts.Action != null)
            {
                if (pull > 0f) _parts.Action.position = gun.TransformPoint(_parts.ActionPivot + Vector3.back * (ACTION_PULL * pull));
                else _parts.Action.localPosition = _parts.ActionHome;
            }
            return palm;
        }

        /// <summary>Tay phải rời báng tới cần khoá rồi kéo (chỉ súng bắn tỉa lên đạn tay).</summary>
        private Vector3 BoltPalm(Vector3 grip)
        {
            if (_boltPose.Reach <= 0f || _parts == null) return grip;
            Vector3 knob = _parts.Gun.TransformPoint(_parts.ActionGrip + new Vector3(0.02f, 0f, -ACTION_PULL * _boltPose.Pull));
            return Vector3.Lerp(grip, knob, _boltPose.Reach);
        }

        /// <summary>Gọi sau khi tay đã đặt xong: tay phải vung ném (cả khi không cầm súng).</summary>
        private void ApplyHandActions(bool acting)
        {
            // "cook" không có thời lượng trong ActDuration nên `acting` là false.
            if (_throwW <= 0f || !(acting || Cooking)) return;
            Quaternion upper = _rig.UpperR.localRotation, fore = _rig.ForeR.localRotation;
            Vector3 shoulder = ShoulderWeb(_rig.UpperR);
            SolveArm(_rig.UpperR, _rig.ForeR, shoulder, shoulder + _throwHand, new Vector3(-0.9f, -0.4f, -0.3f));
            _rig.UpperR.localRotation = Quaternion.Slerp(upper, _rig.UpperR.localRotation, _throwW);
            _rig.ForeR.localRotation = Quaternion.Slerp(fore, _rig.ForeR.localRotation, _throwW);
        }
    }
}

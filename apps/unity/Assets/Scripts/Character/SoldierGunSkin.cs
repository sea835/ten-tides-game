using System;
using System.Collections.Generic;
using Colyseus.Schema;
using TenTides.Account.Meta;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Skin súng đang lắp (gacha) của lính người chơi khác, phủ lên súng cầm tay của họ (góc nhìn ba). Skin lấy từ state server
    /// (PlayerState.skins: id súng → id skin); máy (bot) và khách không có skin. SoldierAnimator đăng ký từng khẩu vừa dựng bằng
    /// <see cref="Register"/>; component tự thêm vào lính (hook <see cref="For"/>, không cần sửa prefab), cứ ~1,5 s kiểm lại skin
    /// (người chơi đổi skin ở Gunsmith giữa các trận) và phủ/gỡ vật liệu. Vật liệu dùng chung giữa các lính (SkinMaterialSet.Shared).
    /// TS: apps/client/src/game/Character.tsx dòng 525–1537 (gunSkin → GunModel skin)
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoldierGunSkin : MonoBehaviour
    {
        public const float CheckInterval = 1.5f;

        private sealed class Entry
        {
            public GameObject Gun;
            public SkinBinding Binding = new SkinBinding();
        }

        /// <summary>Nguồn skin đặt tay (test, ảnh chụp): (lính, id súng) → id skin. null thì đọc từ state server.</summary>
        public static Func<GameObject, string, string> SkinSource { get; set; }

        private static NetClient _net;
        private static float _nextNetFind;

        private readonly Dictionary<string, Entry> _guns = new Dictionary<string, Entry>();
        private string _playerId;
        private float _next;

        /// <summary>Component của lính (thêm nếu chưa có).</summary>
        public static SoldierGunSkin For(GameObject soldier)
        {
            if (soldier == null) return null;
            SoldierGunSkin s = soldier.GetComponent<SoldierGunSkin>();
            return s != null ? s : soldier.AddComponent<SoldierGunSkin>();
        }

        /// <summary>Id skin đang phủ trên súng này của lính ("" là mặc định).</summary>
        public string AppliedSkin(string weaponId) => _guns.TryGetValue(weaponId ?? "", out Entry e) ? e.Binding.SkinId : "";

        /// <summary>Số renderer đã phủ skin trên súng này (cho test).</summary>
        public int SkinnedRenderers(string weaponId) => _guns.TryGetValue(weaponId ?? "", out Entry e) ? e.Binding.Count : 0;

        /// <summary>Súng vừa được dựng cho lính: nhớ và phủ skin ngay nếu có.</summary>
        public void Register(string weaponId, GameObject gun)
        {
            if (gun == null || string.IsNullOrEmpty(weaponId)) return;
            // Bot không có tài khoản nên không có skin: khỏi theo dõi.
            if (SkinSource == null && name.StartsWith("Bot_", StringComparison.Ordinal)) return;
            _guns[weaponId] = new Entry { Gun = gun };
            Apply(weaponId, _guns[weaponId]);
        }

        /// <summary>Kiểm lại skin của mọi súng đã đăng ký và đổi vật liệu nếu skin khác (Update gọi mỗi ~1,5 s).</summary>
        public void CheckNow()
        {
            foreach (KeyValuePair<string, Entry> kv in _guns) Apply(kv.Key, kv.Value);
        }

        private void Update()
        {
            if (_guns.Count == 0 || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + CheckInterval;
            CheckNow();
        }

        private void Apply(string weaponId, Entry e)
        {
            if (e.Gun == null) return;
            string want = Resolve(weaponId);
            if (want == e.Binding.SkinId) return;
            e.Binding.Revert();
            e.Binding = SkinMaterialSet.Shared.Bind(e.Gun.transform, want);
        }

        private string Resolve(string weaponId)
        {
            if (SkinSource != null) return SkinSource(gameObject, weaponId) ?? "";
            if (_net == null && Time.unscaledTime >= _nextNetFind)
            {
                _nextNetFind = Time.unscaledTime + 2f;
                _net = FindFirstObjectByType<NetClient>();
            }

            MapSchema<PlayerState> players = _net != null ? _net.Room?.State?.players : null;
            if (players == null) return "";
            if (_playerId == null || !players.ContainsKey(_playerId)) _playerId = FindPlayerId(players);
            if (_playerId != null && players.TryGetValue(_playerId, out PlayerState p) && p?.skins != null && p.skins.TryGetValue(weaponId, out string skin))
                return skin ?? "";
            return "";
        }

        /// <summary>RemotePlayers đặt tên lính là "{Player|Bot}_{id}_{tên}": tìm id (dài nhất) khớp phần đầu tên.</summary>
        private string FindPlayerId(MapSchema<PlayerState> players)
        {
            string best = null;
            foreach (KeyValuePair<string, PlayerState> kv in players)
            {
                if (!name.StartsWith("Player_" + kv.Key + "_", StringComparison.Ordinal)) continue;
                if (best == null || kv.Key.Length > best.Length) best = kv.Key;
            }

            return best;
        }
    }
}

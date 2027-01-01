using System;
using System.Collections.Generic;
using TenTides.Audio.Detail;
using TenTides.Core.Protocol;
using TenTides.Input;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using TenTides.Weapons;
using UnityEngine;
using UnityEngine.InputSystem;
using TenTides.Localization;

namespace TenTides.UI.Battle
{
    /// <summary>
    /// Cửa hàng trong trận (phím B, gửi <c>battleBuy</c>) và băng bó / túi y tế (phím 8, 9, gửi <c>heal</c>; đây là NƠI DUY NHẤT
    /// đọc phím 8/9, rồi gọi <c>WeaponController.BeginHeal</c> để súng bắt đầu đồng hồ băng bó).
    /// Luật mở và mua lấy từ web (BuyRules); server vẫn là nơi quyết, lý do từ chối (message <c>rejected</c>) hiện ngay trong cửa hàng.
    /// // TS: apps/client/src/game/battle/BattleHud.tsx dòng 757–884 (BuyMenu), Shooter.tsx dòng 301–317, 510–521.
    /// Message trong web là <c>battleBuy</c> {item}; message <c>buy</c> {itemId} là của chế độ Island cũ, BattleRoom không nghe.
    /// </summary>
    [DefaultExecutionOrder(45)]
    public sealed class BattleShopController : MonoBehaviour
    {
        [SerializeField] private HudView hudView;
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private WeaponController weapon;

        private BuyCatalog _catalog;
        private bool _open;
        private bool _subscribed;
        private BuyMenuElement _boundMenu;
        private TenTidesInput _disabledInput;

        /// <summary>Phát sau khi gói đã qua MessageValidator.Validate == null (dùng trong test).</summary>
        public event Action<string, Dictionary<string, object>> OnOutboundMessageValidated;

        public bool IsOpen => _open;
        public BuyCatalog Catalog => _catalog;

        public void SetReferences(HudView view, NetClient net, PlayerMotor motor, WeaponController gun)
        {
            hudView = view;
            netClient = net;
            playerMotor = motor;
            weapon = gun;
        }

        private void OnEnable()
        {
            Loc.Changed += HandleLanguageChanged;
            ResolveReferences();
            if (netClient != null)
            {
                netClient.OnRejectedReceived += HandleRejected;
                _subscribed = true;
            }
        }

        private void OnDisable()
        {
            Loc.Changed -= HandleLanguageChanged;
            if (_subscribed && netClient != null)
            {
                netClient.OnRejectedReceived -= HandleRejected;
            }

            _subscribed = false;
            if (_open)
            {
                CloseMenu(restoreGameplay: true);
            }
        }

        /// <summary>Đổi ngôn ngữ giữa trận: danh mục hàng đã dịch sẵn lúc dựng nên dựng lại và nạp vào cửa hàng.</summary>
        private void HandleLanguageChanged()
        {
            _catalog = null;
            if (_boundMenu != null) _boundMenu.SetCatalog(EnsureCatalog());
        }

        private void ResolveReferences()
        {
            if (hudView == null) hudView = FindFirstObjectByType<HudView>();
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = FindFirstObjectByType<PlayerMotor>();
            if (weapon == null) weapon = FindFirstObjectByType<WeaponController>();
        }

        private void Update()
        {
            IslandState state = netClient != null ? netClient.Room?.State : null;
            PlayerState me = null;
            bool hasMe = netClient != null && netClient.TryGetMyServerPlayer(out me) && me != null;
            if (state == null || !hasMe)
            {
                if (_open) CloseMenu(restoreGameplay: true);
                return;
            }

            BindMenu();
            TenTidesInput input = playerMotor != null ? playerMotor.Input : null;
            bool canOpen = BuyRules.CanOpen(state.phase, me.alive);

            if (_open)
            {
                // Gục, hết trận hay sang giai đoạn không cho mua: đóng hẳn (web: barred → buyOpen = false).
                if (!canOpen)
                {
                    CloseMenu(restoreGameplay: true);
                }
                else
                {
                    Keyboard kb = Keyboard.current;
                    bool esc = kb != null && kb.escapeKey.wasPressedThisFrame;
                    bool toggle = input != null && input.Player.BuyMenu.WasPressedThisFrame();
                    if (esc)
                    {
                        // Esc còn mở màn tạm dừng của MatchFlow: để MatchFlow lo chuột và điều khiển.
                        CloseMenu(restoreGameplay: false);
                    }
                    else if (toggle)
                    {
                        CloseMenu(restoreGameplay: true);
                    }
                    else
                    {
                        PushKit(me);
                    }
                }

                return;
            }

            if (input == null)
            {
                return;
            }

            // Ngồi trong xe thì không mở: bộ điều khiển xe/tàu/trực thăng đọc chuột bằng Input riêng, bấm vào bảng sẽ bắn pháo.
            if (canOpen && string.IsNullOrEmpty(me.vehicle) && input.Player.BuyMenu.WasPressedThisFrame())
            {
                OpenMenu(me);
                return;
            }

            HandleHealKeys(input, me);
        }

        // ---------------------------------------------------------------- cửa hàng

        private void BindMenu()
        {
            BuyMenuElement menu = hudView != null && hudView.Overlays != null ? hudView.Overlays.Buy : null;
            if (menu == _boundMenu)
            {
                return;
            }

            if (_boundMenu != null)
            {
                _boundMenu.BuyClicked -= HandleBuyClicked;
                _boundMenu.CloseRequested -= HandleCloseRequested;
            }

            _boundMenu = menu;
            if (menu != null)
            {
                menu.BuyClicked += HandleBuyClicked;
                menu.CloseRequested += HandleCloseRequested;
                menu.SetCatalog(EnsureCatalog());
            }
        }

        private BuyCatalog EnsureCatalog()
        {
            if (_catalog != null)
            {
                return _catalog;
            }

            WeaponTables tables = weapon != null ? weapon.Tables : null;
            if (tables == null)
            {
                return null;
            }

            _catalog = BuyCatalog.Build(tables.Catalog, AmmoList(tables));
            return _catalog;
        }

        /// <summary>Danh sách đạn theo thứ tự id trong ammo.json (web: Object.keys(AMMO)).</summary>
        public static List<BuyAmmoInfo> AmmoList(WeaponTables tables)
        {
            var list = new List<BuyAmmoInfo>(8);
            foreach (KeyValuePair<string, AmmoDef> kv in tables.Ammo)
            {
                list.Add(new BuyAmmoInfo { Id = kv.Key, Name = kv.Value.Name, Pack = kv.Value.Pack, Price = kv.Value.Price });
            }

            return list;
        }

        private void OpenMenu(PlayerState me)
        {
            BuyMenuElement menu = _boundMenu;
            if (menu == null)
            {
                return;
            }

            TenTides.Core.HitchLog.Mark("shop.open");
            if (_catalog == null)
            {
                menu.SetCatalog(EnsureCatalog());
            }

            PushKit(me);
            menu.Open();
            _open = true;
            HudModal.BuyMenuOpen = true;

            // Chặn điều khiển nhân vật (bắn, di chuyển, nhìn) nhưng vẫn nghe phím B để đóng.
            TenTidesInput input = playerMotor != null ? playerMotor.Input : null;
            if (input != null && input.Player.enabled)
            {
                input.Player.Disable();
                input.Player.BuyMenu.Enable();
                _disabledInput = input;
            }

            if (Application.isPlaying)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private void CloseMenu(bool restoreGameplay)
        {
            _open = false;
            HudModal.BuyMenuOpen = false;
            if (_boundMenu != null)
            {
                _boundMenu.Close();
            }

            if (_disabledInput != null)
            {
                if (restoreGameplay)
                {
                    _disabledInput.Player.Enable();
                }

                _disabledInput = null;
            }

            if (restoreGameplay && Application.isPlaying)
            {
                // Khoá chuột lại ngay để chơi tiếp (web: closeBuyMenu → requestPointerLock).
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void PushKit(PlayerState me)
        {
            if (_boundMenu == null || me?.kit == null)
            {
                return;
            }

            _boundMenu.SetKit(new BuyKitView
            {
                Money = me.kit.money,
                Armor = me.kit.armor,
                Helmet = me.kit.helmet,
                Outfit = me.kit.outfit ?? string.Empty,
            });
        }

        private void HandleCloseRequested() => CloseMenu(restoreGameplay: true);

        private void HandleBuyClicked(BuyItem item)
        {
            if (item == null) return;
            _boundMenu?.ShowMessage(string.Empty);
            TrySendBuy(item.Id);
        }

        /// <summary>Gửi <c>battleBuy</c>. Trả false nếu gói không hợp lệ hoặc chưa kết nối.</summary>
        public bool TrySendBuy(string itemId)
        {
            var msg = new BattleBuyMessage { item = itemId ?? string.Empty };
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Shop] BattleBuyMessage invalid: {err}");
                return false;
            }

            Dictionary<string, object> wire = msg.ToWire();
            OnOutboundMessageValidated?.Invoke(MessageNames.BattleBuy, wire);
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(MessageNames.BattleBuy, wire);
            }

            // TS: BattleHud.tsx dòng 781 (tiếng mua phát ngay khi bấm, không đợi server).
            DetailSfxHooks.Buy();
            return true;
        }

        private void HandleRejected(RejectedMessage m)
        {
            if (m == null || string.IsNullOrEmpty(m.reason)) return;
            if (_open && _boundMenu != null)
            {
                _boundMenu.ShowMessage(Loc.Tr(m.reason));
            }
            else if (hudView != null)
            {
                hudView.Model.ShowToast(Loc.Tr(m.reason));
            }
        }

        // ---------------------------------------------------------------- băng bó / túi y tế

        private void HandleHealKeys(TenTidesInput input, PlayerState me)
        {
            if (me.kit == null)
            {
                return;
            }

            bool inVehicle = !string.IsNullOrEmpty(me.vehicle);
            if (input.Player.Slot8.WasPressedThisFrame())
            {
                TryHeal(BuyRules.KindBandage, me.alive, inVehicle, me.kit.bandage, me.hp);
            }
            else if (input.Player.Slot9.WasPressedThisFrame())
            {
                TryHeal(BuyRules.KindMedkit, me.alive, inVehicle, me.kit.medkit, me.hp);
            }
        }

        /// <summary>Gửi <c>heal</c> nếu luật web cho phép (còn món, còn sống, không ngồi xe, máu dưới mức tối đa của món).</summary>
        public bool TryHeal(string kind, bool alive, bool inVehicle, int have, double hp)
        {
            if (!BuyRules.CanHeal(kind, alive, inVehicle, have, hp))
            {
                return false;
            }

            var msg = new HealMessage { kind = kind };
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Shop] HealMessage invalid: {err}");
                return false;
            }

            Dictionary<string, object> wire = msg.ToWire();
            OnOutboundMessageValidated?.Invoke(MessageNames.Heal, wire);
            if (netClient != null && netClient.IsConnected)
            {
                _ = netClient.Room.Send(MessageNames.Heal, wire);
            }

            // Phím 8/9 chỉ đọc ở đây; đồng hồ băng bó (huỷ nạp đạn, chặn bắn) của súng khởi động từ cùng một lần bấm.
            weapon?.BeginHeal(kind, alive, inVehicle, have, hp);
            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using TenTides.Audio;
using TenTides.Core.Combat;
using TenTides.Core.Protocol;
using TenTides.Core.Weapons;
using TenTides.Input;
using TenTides.Localization;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using TenTides.Weapons;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace TenTides.UI.Bag
{
    /// <summary>
    /// Túi đồ trong trận (phím J): nghe tin <c>bag</c>, gửi <c>bagAct</c>, dựng <see cref="BagPanel"/> và bảo
    /// <see cref="WeaponViewModel"/> đưa súng ra. Trận không dừng, vẫn đi bộ được, không bắn. Món chỉ đổi khi server đổi kit / túi.
    /// Cờ chụp: <c>-tt-bag [fit:&lt;part&gt;]</c> mở bảng với súng ở <c>-tt-gun</c> và túi mẫu (không gửi gì).
    /// </summary>
    [DefaultExecutionOrder(46)]
    public sealed class BagController : MonoBehaviour
    {
        private static readonly string[] Slots = { "primary1", "primary2", "pistol" };
        private const double ReplyGraceMs = 2500;

        private sealed class Kit
        {
            public readonly string[] Weapon = { "", "", "" }, Sight = { "", "", "" }, Atts = { "", "", "" };
            public int Active = -1;
        }

        private NetClient _net;
        private PlayerMotor _motor;
        private WeaponController _weapon;
        private WeaponViewModel _view;
        private HudView _hud;

        private Colyseus.Room<IslandState> _bagRoom;
        private string[] _items = Array.Empty<string>();
        private readonly Kit _kit = new Kit();

        private BagPanel _panel;
        private bool _open;
        private const int PartCount = 6; // BagRules.Parts
        private int _focus = PartCount;
        private string _shown;
        private string _message = "";
        private double _messageUntil;

        private string _pendingSignature;
        private string _pendingPart;
        private double _pendingStart;
        private int _pendingSounds;
        private bool _ownsAction;

        private readonly List<InputAction> _muted = new List<InputAction>();
        private readonly List<(int index, string path)> _arrows = new List<(int, string)>();
        private InputAction _moveAction;

        private bool _sample;
        private string _sampleFit;

        public bool IsOpen => _open;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Ensure();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Ensure();

        private static void Ensure()
        {
            if (FindFirstObjectByType<HudView>() != null && FindFirstObjectByType<BagController>() == null)
                new GameObject("HudBag").AddComponent<BagController>();
        }

        private static double Now => Time.realtimeSinceStartupAsDouble * 1000.0;

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-tt-bag");
            if (i < 0) return;
            _sample = true;
            // fit:<part>[@<mốc 0..1>]: đóng băng động tác (mặc định 0,4 là đang mang món mới tới; 0,65 là đang rút món cũ).
            if (i + 1 < args.Length && args[i + 1].StartsWith("fit:", StringComparison.Ordinal)) _sampleFit = args[i + 1].Substring(4);
        }

        private void OnEnable() => Loc.Changed += Invalidate;

        private void OnDisable()
        {
            Loc.Changed -= Invalidate;
            if (_open) Close();
            if (_net != null)
            {
                _net.OnRejectedReceived -= HandleRejected;
                _net.OnHurtReceived -= HandleHurt;
                _net = null;
            }
        }

        private void Invalidate() => _shown = null;

        private void Resolve()
        {
            if (_net == null)
            {
                _net = FindFirstObjectByType<NetClient>();
                if (_net != null)
                {
                    _net.OnRejectedReceived += HandleRejected;
                    _net.OnHurtReceived += HandleHurt;
                }
            }

            if (_motor == null) _motor = FindFirstObjectByType<PlayerMotor>();
            if (_weapon == null) _weapon = FindFirstObjectByType<WeaponController>();
            if (_view == null) _view = FindFirstObjectByType<WeaponViewModel>();
            if (_hud == null) _hud = FindFirstObjectByType<HudView>();

            // Túi chỉ được gửi khi đổi: nghe từ lúc có phòng, kể cả khi bảng đang đóng.
            if (_net != null && _net.Room != null && _net.Room != _bagRoom)
            {
                _bagRoom = _net.Room;
                _items = Array.Empty<string>();
                _bagRoom.OnMessage<BagMessage>(ServerMessageNames.Bag, m => _items = m?.items ?? Array.Empty<string>());
            }
        }

        private void Update()
        {
            Resolve();
            TenTidesInput input = _motor != null ? _motor.Input : null;
            PlayerState me = null;
            bool hasMe = _net != null && _net.TryGetMyServerPlayer(out me) && me != null && me.kit != null;
            if (input == null || !hasMe || _weapon == null || _weapon.Tables == null || _view == null)
            {
                if (_open) Close();
                return;
            }

            bool playing = input.Player.Move.enabled;
            bool toggle = input.asset.FindAction("Player/Bag").WasPressedThisFrame();
            if (!_open)
            {
                bool auto = _sample && playing && me.alive;
                if ((!toggle && !auto) || !me.alive || !string.IsNullOrEmpty(me.vehicle) || HudModal.BlocksGameplayInput) return;
                if (!WoundState.CanTwoHand(me.wounds))
                {
                    _hud?.Model.ShowToast(UiText.T("ui.bag.noArm", "Mất tay, không lắp được phụ kiện.", "You lost an arm and cannot fit attachments."));
                    return;
                }

                Open(input, me);
                return;
            }

            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;
            bool back = (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
            if (toggle || back || !playing || !me.alive || !string.IsNullOrEmpty(me.vehicle) || !WoundState.CanTwoHand(me.wounds))
            {
                Close();
                return;
            }

            if (!_sample) Read(me.kit);
            TickPending();
            ReadKeys(kb, pad);
            Render();
        }

        // ---------------------------------------------------------------- mở / đóng

        private void Open(TenTidesInput input, PlayerState me)
        {
            VisualElement root = _hud != null ? _hud.Overlays?.Buy?.parent : null;
            if (root == null) return;
            if (_panel == null || _panel.parent != root)
            {
                _panel?.RemoveFromHierarchy();
                _panel = new BagPanel();
                _panel.Hovered += i => { if (i < BagPanel.TabTarget) _focus = i; };
                _panel.Clicked += HandleClick;
                _panel.Dropped += HandleDrop;
                _panel.SecondaryClicked += DropItem;
                root.Add(_panel);
            }

            _panel.style.display = DisplayStyle.Flex;
            _open = true;
            _focus = PartCount;
            _shown = null;
            _message = "";
            HudModal.BagOpen = true;
            _view.BagOpen = true;
            _view.CancelInspect();
            Mute(input);
            if (Application.isPlaying)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (_sample) FillSample();
            else Read(me.kit);
        }

        private void Close()
        {
            _open = false;
            HudModal.BagOpen = false;
            if (_view != null)
            {
                _view.BagOpen = false;
                _view.CancelFit();
                _view.BagPreviewSight = _view.BagPreviewAtts = null;
            }

            if (_panel != null)
            {
                _panel.EndDrag();
                _panel.style.display = DisplayStyle.None;
            }

            _pendingSignature = null;
            ClearAction();
            Unmute();
        }

        /// <summary>Tắt mọi thao tác chiến đấu; đi bộ (WASD, cần trái) và đổi súng 1/2/3 vẫn chạy. Mũi tên dành cho con trỏ.</summary>
        private void Mute(TenTidesInput input)
        {
            var p = input.Player;
            foreach (InputAction a in new[]
            {
                p.Fire, p.Aim, p.Look, p.Reload, p.Jump, p.Sprint, p.Crouch, p.Dive, p.Prone, p.Lean, p.Interact, p.Inspect, p.Drop,
                p.Melee, p.Holster, p.CycleWeapon, p.Slot4, p.Slot5, p.Slot6, p.Slot7, p.Slot8, p.Slot9, p.Gadget, p.ZeroUp, p.ZeroDown,
                p.CameraView, p.BuyMenu, p.StreakMenu, p.Ping, p.Chat,
            })
            {
                if (!a.enabled) continue;
                a.Disable();
                _muted.Add(a);
            }

            _moveAction = p.Move;
            for (int i = 0; i < _moveAction.bindings.Count; i++)
            {
                InputBinding b = _moveAction.bindings[i];
                if (b.effectivePath == null || !b.effectivePath.EndsWith("Arrow", StringComparison.Ordinal)) continue;
                _arrows.Add((i, b.overridePath));
                _moveAction.ApplyBindingOverride(i, "");
            }
        }

        private void Unmute()
        {
            foreach ((int index, string path) in _arrows) _moveAction?.ApplyBindingOverride(index, new InputBinding { overridePath = path });
            _arrows.Clear();
            // Bản đồ phím Player bị người khác tắt (tạm dừng, chat, chết) thì để họ bật lại: bật ở đây là người chơi đi được trong menu.
            bool live = _moveAction != null && _moveAction.enabled;
            if (live)
            {
                foreach (InputAction a in _muted) a.Enable();
            }

            _muted.Clear();
            if (live && Application.isPlaying)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void HandleHurt(HurtMessage m)
        {
            if (_open && !_sample) Close();
        }

        private void HandleRejected(RejectedMessage m)
        {
            if (!_open || _pendingSignature == null || m == null || string.IsNullOrEmpty(m.reason)) return;
            _pendingSignature = null;
            _view.CancelFit();
            ClearAction();
            Say(Loc.Tr(m.reason));
        }

        // ---------------------------------------------------------------- dữ liệu

        private void Read(KitState k)
        {
            _kit.Weapon[0] = k.primary1 ?? "";
            _kit.Weapon[1] = k.primary2 ?? "";
            _kit.Weapon[2] = k.pistol ?? "";
            _kit.Sight[0] = k.sight1 ?? "";
            _kit.Sight[1] = k.sight2 ?? "";
            _kit.Sight[2] = k.sightP ?? "";
            _kit.Atts[0] = k.att1 ?? "";
            _kit.Atts[1] = k.att2 ?? "";
            _kit.Atts[2] = k.attP ?? "";
            int active = Array.IndexOf(Slots, k.active ?? "");
            if (active != _kit.Active) _view.CancelFit(); // đổi khẩu giữa chừng: tay không còn lắp khẩu cũ
            _kit.Active = active;
        }

        private void FillSample()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-tt-gun");
            string gun = i >= 0 && i + 1 < args.Length ? args[i + 1].ToLowerInvariant() : "m416";
            if (!_weapon.Tables.Catalog.Weapons.TryGetValue(gun, out WeaponDef def)) def = _weapon.Tables.Catalog.Weapons["m416"];
            bool pistol = def.Class == "pistol";
            _kit.Weapon[0] = pistol ? "m416" : def.Id;
            _kit.Weapon[1] = def.Id == "akm" ? "m416" : "akm";
            _kit.Weapon[2] = pistol ? def.Id : "";
            _kit.Active = pistol ? 2 : 0;
            _kit.Sight[_kit.Active] = pistol ? "reddot" : "holo";
            _kit.Atts[_kit.Active] = pistol ? "" : "flashhider";
            _items = new[] { "sight:x4", "att:comp", "att:vgrip", "att:extmag", "att:tacstock", "att:suppressor", "sight:reddot", "att:choke", "att:flashlight" };
            _view.BagPreviewSight = _kit.Sight[_kit.Active];
            _view.BagPreviewAtts = _kit.Atts[_kit.Active];
            if (_sampleFit == null) return;
            string[] fit = _sampleFit.Split('@');
            int n = Array.IndexOf(BagRules.Parts, fit[0]);
            if (n < 0) return;
            if (fit.Length < 2 || !float.TryParse(fit[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float at)) at = 0.4f;
            _view.BagFitFreeze = at;
            string[] sampleNew = { "x4", "comp", "vgrip", "extmag", "tacstock", "flashlight" };
            _view.BeginFit(fit[0], Now, sampleNew[n], Fitted(_kit.Active, fit[0]));
        }

        private WeaponCatalog Catalog => _weapon.Tables.Catalog;

        private WeaponDef Gun(int slot) =>
            slot >= 0 && Catalog.Weapons.TryGetValue(_kit.Weapon[slot], out WeaponDef d) ? d : null;

        private string Fitted(int slot, string part) =>
            part == "sight" ? _kit.Sight[slot] : BagRules.Fitted(_kit.Atts[slot], part, Catalog);

        private static string Code(string part, string id) => (part == "sight" ? "sight:" : "att:") + id;

        private string ItemName(string code)
        {
            if (!BagRules.TryParse(code, Catalog, out string part, out string id)) return code;
            return Loc.Tr(part == "sight" ? Catalog.Sights[id].Name : Catalog.Attachments[id].Name);
        }

        private string Signature() =>
            string.Join("|", _kit.Sight) + "#" + string.Join("|", _kit.Atts) + "#" + string.Join("|", _items);

        // ---------------------------------------------------------------- thao tác

        private void ReadKeys(Keyboard kb, Gamepad pad)
        {
            bool Key(Func<Keyboard, UnityEngine.InputSystem.Controls.ButtonControl> k) => kb != null && k(kb).wasPressedThisFrame;
            bool Btn(Func<Gamepad, UnityEngine.InputSystem.Controls.ButtonControl> b) => pad != null && b(pad).wasPressedThisFrame;
            int dx = (Key(k => k.rightArrowKey) || Btn(g => g.dpad.right) ? 1 : 0) - (Key(k => k.leftArrowKey) || Btn(g => g.dpad.left) ? 1 : 0);
            int dy = (Key(k => k.downArrowKey) || Btn(g => g.dpad.down) ? 1 : 0) - (Key(k => k.upArrowKey) || Btn(g => g.dpad.up) ? 1 : 0);
            if (dx != 0 || dy != 0)
            {
                _focus = BagRules.Move(_focus, dx, dy);
                // Bỏ qua điểm lắp khẩu này không có; khẩu không có điểm nào thì ở lại lưới túi.
                for (int n = 0; n < PartCount && _focus < PartCount && !HasPart(_focus); n++) _focus = BagRules.Move(_focus, 0, dy < 0 ? -1 : 1);
                if (_focus < PartCount && !HasPart(_focus)) _focus = PartCount;
            }
            else if (Key(k => k.enterKey) || Key(k => k.numpadEnterKey) || Btn(g => g.buttonSouth)) HandleClick(_focus);
            else if (Key(k => k.rKey) || Btn(g => g.buttonWest)) MoveToOtherGun(_focus);
            else if (Key(k => k.deleteKey) || Key(k => k.backspaceKey) || Btn(g => g.rightShoulder)) DropItem(_focus);
        }

        private bool HasPart(int part) => BagRules.HasPart(Gun(_kit.Active), BagRules.Parts[part], Catalog);

        private void HandleClick(int index)
        {
            if (index >= BagPanel.TabTarget) SwitchGun(index - BagPanel.TabTarget);
            else if (index < PartCount) Unequip(index);
            else Equip(index - PartCount, _kit.Active);
        }

        private void HandleDrop(int from, int to)
        {
            bool tab = to >= BagPanel.TabTarget;
            int slot = tab ? to - BagPanel.TabTarget : _kit.Active;
            if (from >= PartCount)
            {
                if (tab || to < PartCount) Equip(from - PartCount, slot);
            }
            else if (tab) Swap(from, slot);
            else if (to >= PartCount) Unequip(from);
        }

        private void SwitchGun(int slot)
        {
            if (slot == _kit.Active || _kit.Weapon[slot].Length == 0 || _sample) return;
            var msg = new SwitchMessage { slot = Slots[slot] };
            if (MessageValidator.Validate(msg) == null) _ = _net.Room.Send(MessageNames.SwitchSlot, msg.ToWire());
        }

        private void Equip(int item, int slot)
        {
            if (item >= _items.Length || Gun(slot) == null) return;
            string code = _items[item];
            if (!BagRules.TryParse(code, Catalog, out string part, out string id)) return;
            if (!BagRules.Fits(code, Gun(slot), Catalog))
            {
                Say(Reason(code, Gun(slot)));
                return;
            }

            Send(new BagActMessage { op = BagActMessage.OpValues.Equip, i = item, slot = Slots[slot] }, part, id, slot == _kit.Active ? Fitted(slot, part) : "");
        }

        private void Unequip(int part)
        {
            string name = BagRules.Parts[part];
            if (_kit.Active < 0 || Fitted(_kit.Active, name).Length == 0) return;
            if (_items.Length >= BagRules.Capacity)
            {
                Say(UiText.T("server.bag.full", "Túi đã đầy.", "Your bag is full."));
                return;
            }

            Send(new BagActMessage { op = BagActMessage.OpValues.Unequip, slot = Slots[_kit.Active], part = name }, name, "", Fitted(_kit.Active, name));
        }

        /// <summary>Phím R / nút X: chuyển món đang lắp sang khẩu khác nhận được nó; ô túi thì lắp cho khẩu khác.</summary>
        private void MoveToOtherGun(int index)
        {
            if (_kit.Active < 0 || index >= BagPanel.TabTarget) return;
            string code;
            if (index >= PartCount) code = index - PartCount < _items.Length ? _items[index - PartCount] : null;
            else
            {
                string id = Fitted(_kit.Active, BagRules.Parts[index]);
                code = id.Length > 0 ? Code(BagRules.Parts[index], id) : null;
            }

            if (code == null) return;
            for (int n = 1; n < 3; n++)
            {
                int slot = (_kit.Active + n) % 3;
                if (!BagRules.Fits(code, Gun(slot), Catalog)) continue;
                if (index >= PartCount) Equip(index - PartCount, slot);
                else Swap(index, slot);
                return;
            }

            Say(UiText.T("ui.bag.noOther", "Không khẩu nào khác lắp được món này.", "No other gun takes this item."));
        }

        private void Swap(int part, int to)
        {
            string name = BagRules.Parts[part];
            if (_kit.Active < 0 || to == _kit.Active || Gun(to) == null) return;
            string id = Fitted(_kit.Active, name);
            if (id.Length == 0) return;
            if (!BagRules.Fits(Code(name, id), Gun(to), Catalog))
            {
                Say(Reason(Code(name, id), Gun(to)));
                return;
            }

            Send(new BagActMessage { op = BagActMessage.OpValues.Swap, from = Slots[_kit.Active], to = Slots[to], part = name }, name, "", id);
        }

        private void DropItem(int index)
        {
            if (index < PartCount || index - PartCount >= _items.Length) return;
            Send(new BagActMessage { op = BagActMessage.OpValues.Drop, i = index - PartCount }, null, "", "");
        }

        /// <summary>Gửi một lệnh; chờ server trả lời rồi mới nhận lệnh kế (khỏi dồn dập, chỉ số túi không bị lệch).</summary>
        private void Send(BagActMessage msg, string part, string newId, string oldId)
        {
            if (_pendingSignature != null || _sample) return;
            string err = MessageValidator.Validate(msg);
            if (err != null)
            {
                Debug.LogError($"[Bag] bagAct invalid: {err}");
                return;
            }

            if (_net == null || !_net.IsConnected) return;
            _ = _net.Room.Send(MessageNames.BagAct, msg.ToWire());
            _message = "";
            _pendingSignature = Signature();
            _pendingPart = part;
            _pendingStart = Now;
            _pendingSounds = 0;
            if (part != null) _view.BeginFit(part, _pendingStart, newId, oldId);
        }

        private void TickPending()
        {
            if (_pendingSignature == null) return;
            double seconds = _pendingPart == null ? 0 : BagRules.Seconds(_pendingPart);
            double elapsed = (Now - _pendingStart) / 1000.0;
            float k = seconds > 0 ? (float)(elapsed / seconds) : 1f;
            if (_pendingPart != null && _view.IsFitting) PlayFitSounds(k);

            bool answered = Signature() != _pendingSignature;
            if (answered && (k >= 1f || !_view.IsFitting))
            {
                _pendingSignature = null;
                ClearAction();
            }
            else if (!answered && elapsed * 1000 > seconds * 1000 + ReplyGraceMs)
            {
                _pendingSignature = null;
                ClearAction();
                Say(UiText.T("ui.bag.noReply", "Máy chủ không phản hồi, đồ vẫn ở chỗ cũ.", "No reply from the server, nothing changed."));
            }
            else if (seconds > 0 && _hud != null)
            {
                _hud.Model.SetAction(_pendingPart == "sight"
                    ? UiText.T("ui.bag.fittingSight", "Đang lắp ống ngắm", "Fitting sight")
                    : UiText.T("ui.bag.fitting", "Đang lắp phụ kiện", "Fitting attachment"), Mathf.Min(k, 1f));
                _ownsAction = true;
            }
        }

        private void ClearAction()
        {
            if (!_ownsAction) return;
            _hud?.Model.SetAction("", -1f);
            _ownsAction = false;
        }

        /// <summary>Ba tiếng theo đúng nhịp tay: nắm (0), tháo (0,32), khớp vào (0,75). Phát theo mốc nên huỷ là im.</summary>
        private void PlayFitSounds(float k)
        {
            float[] at = { 0f, 0.32f, 0.75f };
            while (_pendingSounds < at.Length && k >= at[_pendingSounds])
            {
                string group;
                if (_pendingSounds == 0) group = "mech_swap";
                else
                {
                    switch (_pendingPart)
                    {
                        case "mag": group = "mech_mag"; break;
                        case "muzzle": group = "mech_bolt"; break;
                        case "sight": group = "mech_lmg_cover"; break;
                        case "grip":
                        case "light": group = "mech_slide_release"; break;
                        default: group = "mech_charge"; break;
                    }
                }

                AudioEngine.Instance?.PlaySample(group, bus: Bus.Weapons, volume: _pendingSounds == 2 ? 0.7f : 0.5f, priority: VoicePriority.Self);
                _pendingSounds++;
            }
        }

        private void Say(string text)
        {
            _message = text;
            _messageUntil = Now + 3500;
        }

        private string Reason(string code, WeaponDef def)
        {
            if (def.Class == "launcher") return UiText.T("ui.bag.launcher", "Súng phóng không lắp phụ kiện.", "Launchers take no attachments.");
            if (code.StartsWith("sight:", StringComparison.Ordinal))
                return UiText.T("ui.bag.maxZoom", "{0}: ống tối đa {1}x.", "{0}: scopes up to {1}x.", Loc.Tr(def.Name), Fitting.MaxSightZoom(def));
            var classes = BagRules.ClassesFor(code, Catalog);
            if (classes.Count == 0 || classes.Contains(def.Class))
                return UiText.T("ui.bag.notThisGun", "Không lắp được lên {0}.", "Does not fit the {0}.", Loc.Tr(def.Name));
            var names = new List<string>(classes.Count);
            foreach (string c in BattleShopData.ClassOrder)
                if (classes.Contains(c)) names.Add(BattleShopData.ClassLabel(c));
            return UiText.T("ui.bag.onlyFor", "Chỉ lắp cho: {0}.", "Only fits: {0}.", string.Join(", ", names));
        }

        // ---------------------------------------------------------------- hiển thị

        /// <summary>Đang lắp thì chỉ còn điểm đang lắp: súng xoay làm các đường chỉ khác bắt chéo nhau.</summary>
        private bool ShowsPart(int i, string fitting) => HasPart(i) && (fitting == null || BagRules.Parts[i] == fitting);

        private void Render()
        {
            if (_message.Length > 0 && Now > _messageUntil) _message = "";
            _panel.SetProgress(_pendingSignature != null && _pendingPart != null
                ? (float)((Now - _pendingStart) / 1000.0 / BagRules.Seconds(_pendingPart))
                : -1f);
            string fitting = _view.FittingPart;
            for (int i = 0; i < PartCount; i++)
            {
                Vector2? at = null;
                if (ShowsPart(i, fitting) && _view.TryBagAnchor(BagRules.Parts[i], out Vector2 vp)) at = new Vector2(vp.x, 1f - vp.y);
                _panel.SetAnchor(i, at);
            }

            string key = Signature() + "#" + string.Join("|", _kit.Weapon) + "#" + _kit.Active + "#" + _focus + "#" + _message + "#" + fitting;
            if (key == _shown) return;
            _shown = key;
            _panel.SetPistol(Gun(_kit.Active)?.Class == "pistol");

            WeaponDef def = Gun(_kit.Active);
            for (int i = 0; i < 3; i++)
            {
                WeaponDef g = Gun(i);
                _panel.SetTab(i, (i + 1) + " " + (g != null ? Loc.Tr(g.Name) : "-"), i == _kit.Active);
            }

            for (int i = 0; i < PartCount; i++)
            {
                string part = BagRules.Parts[i];
                string id = def != null ? Fitted(_kit.Active, part) : "";
                _panel.SetChip(i, ShowsPart(i, fitting), PartName(part), id.Length > 0 ? ItemName(Code(part, id)) : UiText.T("meta.gs.empty", "Trống", "Empty"), id.Length > 0, _focus == i);
            }

            for (int i = 0; i < BagRules.Capacity; i++)
            {
                if (i >= _items.Length)
                {
                    _panel.SetCell(i, "", "", "", false, _focus == PartCount + i);
                    continue;
                }

                bool fits = def != null && BagRules.Fits(_items[i], def, Catalog);
                BagRules.TryParse(_items[i], Catalog, out _, out string id);
                string note = fits ? "" : UiText.T("ui.bag.noFit", "Không vừa", "Won't fit");
                _panel.SetCell(i, id, ItemName(_items[i]), note, fits, _focus == PartCount + i);
            }

            string message = _message;
            if (message.Length == 0 && def == null) message = UiText.T("ui.bag.noGun", "Cầm một khẩu súng (1, 2, 3).", "Hold a gun (1, 2, 3).");
            _panel.SetTexts(
                UiText.T("ui.bag.title", "TÚI ĐỒ {0}/{1}", "BAG {0}/{1}", _items.Length, BagRules.Capacity),
                message,
                Gamepad.current != null
                    ? UiText.T("ui.bag.hintPad", "A lắp/tháo · X sang súng khác · RB vứt · B đóng", "A fit/remove · X other gun · RB drop · B close")
                    : UiText.T("ui.bag.hintKeys", "Enter lắp/tháo · R sang súng khác · Del vứt · J đóng", "Enter fit/remove · R other gun · Del drop · J close"));
            RenderCompare(def);
        }

        private void RenderCompare(WeaponDef def)
        {
            string part = null, id = "", code = null;
            if (def != null && _focus < PartCount)
            {
                part = BagRules.Parts[_focus];
                string fitted = Fitted(_kit.Active, part);
                if (fitted.Length > 0) code = Code(part, fitted);
            }
            else if (def != null && _focus - PartCount < _items.Length && BagRules.TryParse(_items[_focus - PartCount], Catalog, out part, out id))
            {
                code = _items[_focus - PartCount];
            }

            if (code == null)
            {
                _panel.SetCompare(null, null, null);
                return;
            }

            if (_focus >= PartCount && !BagRules.Fits(code, def, Catalog))
            {
                _panel.SetCompare(ItemName(code), null, Reason(code, def));
                return;
            }

            string atts = _kit.Atts[_kit.Active];
            GunNumbers before = BagRules.Numbers(def, atts, Catalog);
            GunNumbers after = part == "sight" ? before : BagRules.Numbers(def, BagRules.With(atts, part, id, Catalog), Catalog);
            var rows = new List<BagPanel.Row3>
            {
                Row(UiText.T("meta.gs.statRecoilV", "Giật dọc", "Vertical recoil"), before.RecoilV, after.RecoilV, "0.00°", false),
                Row(UiText.T("meta.gs.statRecoilH", "Giật ngang", "Side recoil"), before.RecoilH, after.RecoilH, "0.00°", false),
                Row(UiText.T("ui.bag.spread", "Độ tản", "Spread"), before.Spread, after.Spread, "0.000°", false),
                Row(UiText.T("ui.bag.mag", "Số đạn", "Magazine"), before.Mag, after.Mag, "0", true),
                Row(UiText.T("meta.gs.statReload", "Thay đạn", "Reload"), before.Reload, after.Reload, "0.0 s", false),
            };
            if (part == "sight")
            {
                string sight = _kit.Sight[_kit.Active];
                var zoom = Row(UiText.T("ui.bag.zoom", "Độ phóng", "Zoom"), Fitting.ZoomOf(def, sight, Catalog), Fitting.ZoomOf(def, id, Catalog), "0.##x", true);
                zoom.Verdict = 0; // phóng to hơn không phải lúc nào cũng hơn
                rows.Insert(0, zoom);
            }

            rows.RemoveAll(r => r.Before == r.After);
            string title = _focus < PartCount
                ? UiText.T("ui.bag.ifRemoved", "Tháo {0}", "Remove {0}", ItemName(code))
                : UiText.T("ui.bag.ifFitted", "Lắp {0}", "Fit {0}", ItemName(code));
            string note = part != "sight" ? BuyCatalog.AttachmentDesc(Catalog.Attachments[_focus < PartCount ? Fitted(_kit.Active, part) : id]) : null;
            // Không con số nào đổi (giảm thanh, ống cùng độ phóng): chỉ một dòng.
            if (rows.Count == 0 && note == null) note = UiText.T("ui.bag.noChange", "Không đổi chỉ số bắn.", "No change to firing stats.");
            _panel.SetCompare(title, rows, note);
        }

        private static BagPanel.Row3 Row(string label, double before, double after, string format, bool moreIsBetter)
        {
            var r = new BagPanel.Row3
            {
                Label = label,
                Before = before.ToString(format, CultureInfo.InvariantCulture),
                After = after.ToString(format, CultureInfo.InvariantCulture),
                BeforeValue = (float)before,
                AfterValue = (float)after,
            };
            if (Math.Abs(after - before) > 1e-9) r.Verdict = (after > before) == moreIsBetter ? 1 : -1;
            return r;
        }

        private static string PartName(string part) =>
            part == "sight" ? Loc.Tr("Ống ngắm") : BattleShopData.AttachmentSlotLabel(part);
    }
}

// Các thao tác meta của người đã đăng nhập: quay gacha, lắp/tháo skin, lắp thẻ tên và huy hiệu, lưu bộ phụ kiện Gunsmith.
// Gọi AccountClient (Core) rồi cập nhật hồ sơ trong phiên và báo AccountSession.Changed (nút tài khoản ở sảnh đổi xu ngay).
// Không biết gì về UI nên test được bằng transport giả.
// TS: apps/client/src/account/account.ts dòng 176–209 (rollGacha, equipSkin, equipCard, saveLoadout)
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TenTides.Core.Account;
using TenTides.Core.Meta;

namespace TenTides.Account.Meta
{
    public sealed class MetaActions
    {
        private readonly AccountSession _session;

        public MetaActions(AccountSession session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
        }

        public AccountSession Session => _session;

        /// <summary>Hồ sơ hiện tại; null nếu chưa đăng nhập.</summary>
        public ProfileResponse Profile => _session.Status == AccountStatus.User ? _session.Profile : null;

        public int Coins => Profile != null ? Profile.user.coins : 0;

        private ProfileResponse Need()
        {
            ProfileResponse p = Profile;
            if (p == null) throw new AccountException(AccountErrorCode.Unauthorized, 401, "Chưa đăng nhập hoặc phiên đã hết hạn.");
            return p;
        }

        /// <summary>Quay 1 hoặc 10 lượt. Kiểm đủ xu trước khi gọi server (server vẫn là nơi quyết). Cập nhật xu, bảo hiểm và kho skin.</summary>
        public async Task<RollResponse> RollAsync(int count)
        {
            if (count != 1 && count != 10) throw new ArgumentOutOfRangeException(nameof(count), "Chỉ quay 1 hoặc 10 lượt.");
            ProfileResponse p = Need();
            int cost = Gacha.Cost(count);
            if (p.user.coins < cost) throw new AccountException(AccountErrorCode.NotEnoughCoins, 402, "Không đủ xu (cần " + cost + ").");

            RollResponse r = await _session.Client.RollGachaAsync(count);
            p = Profile ?? p;
            p.user.coins = r.coins;
            p.pity = r.pity ?? p.pity;
            foreach (RollResultDto res in r.results)
            {
                SkinOwned owned = p.skins.Find(s => s.skinId == res.skinId);
                if (owned == null) p.skins.Add(new SkinOwned { skinId = res.skinId, count = res.count });
                else owned.count = Math.Max(owned.count, res.count);
            }

            _session.NotifyProfileChanged();
            return r;
        }

        /// <summary>Lắp skin cho một khẩu; skinId rỗng là tháo (về mặc định).</summary>
        public async Task EquipSkinAsync(string weaponId, string skinId)
        {
            Need();
            EquipSkinResponse r = await _session.Client.EquipSkinAsync(weaponId, skinId ?? "");
            ProfileResponse p = Profile;
            if (p == null) return;
            p.equipped = r.equipped ?? new Dictionary<string, string>();
            _session.NotifyProfileChanged();
        }

        /// <summary>Lắp thẻ tên và huy hiệu (rỗng là bỏ).</summary>
        public async Task EquipCardAsync(string cardId, string emblemId)
        {
            Need();
            CardResponse r = await _session.Client.EquipCardAsync(cardId ?? "", emblemId ?? "");
            ProfileResponse p = Profile;
            if (p == null) return;
            if (r.progress != null) p.progress = r.progress;
            _session.NotifyProfileChanged();
        }

        /// <summary>
        /// Lưu bộ phụ kiện một khẩu. skinId = null: không đổi skin; "" : tháo skin; còn lại lắp skin đó (như saveLoadout của web).
        /// </summary>
        public async Task SaveLoadoutAsync(string weaponId, GunsmithLoadout loadout, string skinId)
        {
            Need();
            GunsmithResponse r = await _session.Client.SaveLoadoutAsync(weaponId, loadout, skinId);
            ProfileResponse p = Profile;
            if (p == null) return;
            if (r.loadouts != null) p.loadouts = r.loadouts;
            if (r.equipped != null) p.equipped = r.equipped;
            _session.NotifyProfileChanged();
        }

        // ------------------------------------------------------------------ đọc hồ sơ

        /// <summary>Quân hàm (1–30) của hồ sơ: số server gửi, thiếu thì tính từ XP.</summary>
        public static int RankOf(ProgressDto pr)
        {
            if (pr == null) return 1;
            return pr.rank >= 1 && pr.rank <= Ranks.MaxRank ? pr.rank : Ranks.RankOf(pr.xp);
        }

        /// <summary>Id skin đang có (không lặp), theo thứ tự trong hồ sơ.</summary>
        public static List<string> OwnedIds(ProfileResponse p)
        {
            var list = new List<string>();
            if (p?.skins == null) return list;
            foreach (SkinOwned s in p.skins)
                if (s.count > 0 && !list.Contains(s.skinId)) list.Add(s.skinId);
            return list;
        }

        /// <summary>Số bản sao của skin (0 nếu chưa có).</summary>
        public static int CountOf(ProfileResponse p, string skinId)
        {
            if (p?.skins == null) return 0;
            foreach (SkinOwned s in p.skins)
                if (s.skinId == skinId) return s.count;
            return 0;
        }

        /// <summary>Skin đang lắp cho khẩu ("" nếu mặc định).</summary>
        public static string EquippedOf(ProfileResponse p, string weaponId)
        {
            return p?.equipped != null && p.equipped.TryGetValue(weaponId, out string s) ? s ?? "" : "";
        }

        /// <summary>Bộ phụ kiện đã lưu của khẩu (đủ năm ô, rỗng nếu chưa có).</summary>
        public static GunsmithLoadout LoadoutOf(ProfileResponse p, string weaponId)
        {
            if (p?.loadouts != null && p.loadouts.TryGetValue(weaponId, out GunsmithLoadout l) && l != null) return Copy(l);
            return new GunsmithLoadout();
        }

        public static GunsmithLoadout Copy(GunsmithLoadout l) => new GunsmithLoadout
        {
            muzzle = l.muzzle ?? "",
            grip = l.grip ?? "",
            mag = l.mag ?? "",
            stock = l.stock ?? "",
            sight = l.sight ?? "",
        };

        public static string SlotOf(GunsmithLoadout l, string slot)
        {
            switch (slot)
            {
                case "muzzle": return l.muzzle ?? "";
                case "grip": return l.grip ?? "";
                case "mag": return l.mag ?? "";
                case "stock": return l.stock ?? "";
                case "sight": return l.sight ?? "";
                default: return "";
            }
        }

        public static void SetSlot(GunsmithLoadout l, string slot, string id)
        {
            switch (slot)
            {
                case "muzzle": l.muzzle = id ?? ""; break;
                case "grip": l.grip = id ?? ""; break;
                case "mag": l.mag = id ?? ""; break;
                case "stock": l.stock = id ?? ""; break;
                case "sight": l.sight = id ?? ""; break;
            }
        }
    }
}

// Server tài khoản giả cho ảnh chụp và test meta: giữ trạng thái (xu, bảo hiểm, kho skin, skin đang lắp, thẻ tên, bộ phụ kiện) và trả lời
// các đường /api đúng hình dạng server thật, dùng luật Core (quay gacha có bảo hiểm, kiểm skin hợp súng, kiểm thẻ đã mở khoá).
// Không đụng mạng; không có luật nào ngoài những gì Core đã port.
// TS: apps/server/src/api/api.ts dòng 100–165, db/accounts.ts dòng 190–270
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TenTides.Account;
using TenTides.Core.Account;
using TenTides.Core.Meta;

namespace TenTides.EditorTools.Shots
{
    public sealed class FakeAccountServer : IAccountTransport, ITokenStore
    {
        private readonly UnityJsonCodec _json = new UnityJsonCodec();

        public string Username = "kiro_demo";
        public int Coins = 1250;
        public int Xp = 70000;
        public string Card = "";
        public string Emblem = "";
        public PityState Pity = new PityState { SinceEpic = 4, SinceLegendary = 17 };
        public readonly Dictionary<string, int> Owned = new Dictionary<string, int>();
        public readonly Dictionary<string, string> Equipped = new Dictionary<string, string>();
        public readonly Dictionary<string, GunsmithLoadout> Loadouts = new Dictionary<string, GunsmithLoadout>();
        public Func<double> Rng = new System.Random(2026).NextDouble;
        public bool AccountsEnabled = true;
        public bool Offline;
        /// <summary>Đặt thì mọi lần lưu Gunsmith bị từ chối với thông báo này (400 invalid).</summary>
        public string RejectLoadoutReason;
        public readonly List<string> Requests = new List<string>();
        public readonly List<string> Bodies = new List<string>();

        // ITokenStore (kho mã phiên trong bộ nhớ)
        public string Token;
        public string GetToken() => Token;
        public void SaveToken(string token) => Token = token;
        public void ClearToken() => Token = null;

        public AccountSession NewSession()
        {
            return new AccountSession(new AccountClient(_json, this, this), this);
        }

        /// <summary>Phiên đã đăng nhập sẵn (có mã phiên, hồ sơ đã nạp).</summary>
        public AccountSession SignedInSession()
        {
            Token = "demo-token";
            AccountSession s = NewSession();
            s.InitAsync().Wait(5000);
            return s;
        }

        public int Rank => Ranks.RankOf(Xp);

        private ProfileResponse BuildProfile()
        {
            var p = new ProfileResponse
            {
                user = new UserDto { id = 1, username = Username, coins = Coins },
                pity = new PityDto { sinceEpic = Pity.SinceEpic, sinceLegendary = Pity.SinceLegendary },
                progress = new ProgressDto { xp = Xp, rank = Rank, card = Card, emblem = Emblem },
            };
            foreach (KeyValuePair<string, int> kv in Owned) p.skins.Add(new SkinOwned { skinId = kv.Key, count = kv.Value });
            foreach (KeyValuePair<string, string> kv in Equipped) p.equipped[kv.Key] = kv.Value;
            foreach (KeyValuePair<string, GunsmithLoadout> kv in Loadouts) p.loadouts[kv.Key] = kv.Value;
            return p;
        }

        private static TransportResponse Ok(string json) => new TransportResponse { StatusCode = 200, BodyJson = json };

        private TransportResponse Err(int status, string code, string message)
        {
            return new TransportResponse { StatusCode = status, BodyJson = _json.Serialize(new ErrorDto { error = code, message = message }) };
        }

        public Task<TransportResponse> SendAsync(TransportRequest req, CancellationToken ct)
        {
            Requests.Add(req.Method + " " + req.Path);
            Bodies.Add(req.BodyJson ?? "");
            if (Offline) throw new InvalidOperationException("mất mạng");
            return Task.FromResult(Handle(req));
        }

        private bool Authed(TransportRequest req) =>
            req.Headers.TryGetValue("Authorization", out string h) && h == "Bearer " + Token && !string.IsNullOrEmpty(Token);

        private TransportResponse Handle(TransportRequest req)
        {
            string route = req.Method + " " + req.Path;
            if (route == "GET /api/status") return Ok(AccountsEnabled ? "{\"accounts\":true}" : "{\"accounts\":false}");
            if (!AccountsEnabled) return Err(503, "accounts_disabled", "Server chưa bật tài khoản (chưa có database).");
            if (route == "POST /api/login" || route == "POST /api/register")
            {
                Token = "demo-token";
                return new TransportResponse { StatusCode = route.EndsWith("register") ? 201 : 200, BodyJson = _json.Serialize(new LoginResponse { token = Token, user = new UserDto { id = 1, username = Username, coins = Coins } }) };
            }

            if (!Authed(req)) return Err(401, "unauthorized", "Phiên đăng nhập không còn hợp lệ.");
            switch (route)
            {
                case "GET /api/me":
                    return Ok(_json.Serialize(BuildProfile()));
                case "POST /api/logout":
                    return Ok("{\"ok\":true}");
                case "POST /api/gacha/roll":
                    return Roll(_json.Deserialize<RollRequest>(req.BodyJson).count);
                case "POST /api/skins/equip":
                {
                    var b = _json.Deserialize<EquipSkinRequest>(req.BodyJson);
                    TransportResponse bad = EquipInternal(b.weaponId, b.skinId);
                    return bad ?? Ok(_json.Serialize(new EquipSkinResponse { equipped = new Dictionary<string, string>(Equipped) }));
                }
                case "POST /api/profile/card":
                {
                    var b = _json.Deserialize<CardRequest>(req.BodyJson);
                    var owned = new List<string>(Owned.Keys);
                    if (!Unlock.CanUseCard(b.cardId, Rank, owned) || !Unlock.CanUseEmblem(b.emblemId, Rank, owned)) return Err(403, "locked", "Thẻ tên hoặc huy hiệu này chưa mở khoá.");
                    Card = b.cardId ?? "";
                    Emblem = b.emblemId ?? "";
                    return Ok(_json.Serialize(new CardResponse { progress = BuildProfile().progress }));
                }
                case "POST /api/gunsmith/save":
                {
                    var b = _json.Deserialize<GunsmithRequestLoose>(req.BodyJson);
                    if (RejectLoadoutReason != null) return Err(400, "invalid", RejectLoadoutReason);
                    if (b.skinId != null)
                    {
                        TransportResponse bad = EquipInternal(b.weaponId, b.skinId);
                        if (bad != null) return bad;
                    }

                    Loadouts[b.weaponId] = b.loadout ?? new GunsmithLoadout();
                    return Ok(_json.Serialize(new GunsmithResponse { loadouts = new Dictionary<string, GunsmithLoadout>(Loadouts), equipped = new Dictionary<string, string>(Equipped) }));
                }
                default:
                    return Err(404, "not_found", "Không có đường này.");
            }
        }

        /// <summary>Thân gunsmith/save đọc lỏng: khoá skinId vắng mặt nghĩa là không đổi skin.</summary>
        private sealed class GunsmithRequestLoose
        {
            public string weaponId = "";
            public GunsmithLoadout loadout;
            public string skinId;
        }

        private TransportResponse EquipInternal(string weaponId, string skinId)
        {
            if (string.IsNullOrEmpty(skinId))
            {
                Equipped.Remove(weaponId);
                return null;
            }

            if (!Skins.SkinFitsWeapon(skinId, weaponId)) return Err(400, "skin_mismatch", "Skin này không lắp được lên khẩu đó.");
            if (!Owned.TryGetValue(skinId, out int n) || n <= 0) return Err(403, "not_owned", "Bạn chưa có skin này.");
            Equipped[weaponId] = skinId;
            return null;
        }

        private TransportResponse Roll(int count)
        {
            if (count != 1 && count != 10) return Err(400, "invalid", "count phải là 1 hoặc 10.");
            int cost = Gacha.Cost(count);
            if (Coins < cost) return Err(402, "not_enough_coins", "Không đủ xu (cần " + cost + ").");
            RollSkinsResult rolled = GachaRoll.RollSkins(count, Pity, Rng);
            Coins -= cost;
            Pity = rolled.Pity;
            var resp = new RollResponse { coins = Coins, pity = new PityDto { sinceEpic = Pity.SinceEpic, sinceLegendary = Pity.SinceLegendary } };
            foreach (RollResult r in rolled.Results)
            {
                Owned.TryGetValue(r.SkinId, out int c);
                Owned[r.SkinId] = c + 1;
                resp.results.Add(new RollResultDto { skinId = r.SkinId, rarity = RarityId(r.Rarity), count = c + 1, isNew = c == 0 });
            }

            return Ok(_json.Serialize(resp));
        }

        public static string RarityId(SkinRarity r)
        {
            switch (r)
            {
                case SkinRarity.Rare: return "rare";
                case SkinRarity.Epic: return "epic";
                case SkinRarity.Legendary: return "legendary";
                default: return "common";
            }
        }

        /// <summary>Kho mẫu: nhiều skin đủ độ hiếm để thấy mọi kiểu ô.</summary>
        public static FakeAccountServer Sample()
        {
            var s = new FakeAccountServer();
            foreach (string id in new[] { "desert-sand", "desert-sand", "desert-sand", "olive-drab", "gunmetal", "gunmetal", "woodland-camo", "tiger-stripe", "sunset-fade", "m416-carbon", "akm-siberia", "carbon-fiber", "damascus", "chrome", "scar-toxic", "gold", "neon-tsunami", "akm-inferno", "m416-glacier" })
            {
                s.Owned.TryGetValue(id, out int c);
                s.Owned[id] = c + 1;
            }

            s.Equipped["m416"] = "m416-glacier";
            s.Equipped["akm"] = "akm-inferno";
            s.Equipped["scar"] = "scar-toxic";
            s.Equipped["p92"] = "gold";
            s.Card = "officer";
            s.Emblem = "crosshair";
            s.Loadouts["m416"] = new GunsmithLoadout { muzzle = "comp", grip = "vgrip", mag = "extmag", stock = "", sight = "reddot" };
            return s;
        }
    }
}

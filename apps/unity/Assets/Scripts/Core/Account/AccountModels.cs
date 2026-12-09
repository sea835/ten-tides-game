// Mẫu yêu cầu / phản hồi cho mọi điểm cuối trong apps/server/src/api/api.ts và db/accounts.ts.
// Lớp thuần có trường public (tương thích JsonUtility), không dùng thư viện JSON trong Core.
//
// QUAN TRỌNG: tên trường public viết camelCase, KHỚP TỪNG KÝ TỰ với khoá JSON của server
// (username, weaponId, sinceEpic...). JsonUtility dùng nguyên tên trường làm khoá JSON và không có
// cách đổi tên, nên viết PascalCase theo quy ước C# sẽ gửi/đọc sai khoá và server từ chối mọi yêu cầu.
// Không đổi tên các trường này; thêm trường mới thì cũng lấy đúng khoá của server.
using System.Collections.Generic;

namespace TenTides.Core.Account
{
    /// <summary>Người dùng công khai. TS: apps/server/src/db/accounts.ts dòng 22–26 (PublicUser).</summary>
    public sealed class UserDto
    {
        public int id;
        public string username = "";
        public int coins;
    }

    /// <summary>Thân yêu cầu đăng ký / đăng nhập. TS: apps/server/src/api/schemas.ts dòng 7–16 (Username, Password, Credentials).</summary>
    public sealed class CredentialsDto
    {
        public string username = "";
        public string password = "";
    }

    /// <summary>Lỗi server trả về. TS: apps/server/src/api/api.ts dòng 43–45 (fail).</summary>
    public sealed class ErrorDto
    {
        public string error = "";
        public string message = "";
    }

    /// <summary>GET /api/status. TS: apps/server/src/api/api.ts dòng 108.</summary>
    public sealed class StatusResponse
    {
        public bool accounts;
    }

    /// <summary>Một hạng độ hiếm trong danh mục (id + RARITY[id]). TS: apps/server/src/api/api.ts dòng 95–103 (catalog).</summary>
    public sealed class RarityDto
    {
        public string id = "";
        public string name = "";
        public double weight;
        public string color = "";
    }

    /// <summary>Ngưỡng bảo hiểm trong danh mục gacha (epic / legendary).</summary>
    public sealed class CatalogPityDto
    {
        public int epic;
        public int legendary;
    }

    /// <summary>Bộ đếm bảo hiểm của người chơi (hồ sơ, kết quả quay). TS: packages/content/src/skins.ts dòng 135–138 (PityState).</summary>
    public sealed class PityDto
    {
        public int sinceEpic;
        public int sinceLegendary;
    }

    /// <summary>
    /// Skin trong danh mục. Server còn gửi "finish" (kiểu đa hình, chỉ client web dùng để vẽ);
    /// DTO này bỏ qua nó. "weapon" vắng mặt nghĩa là skin lắp được mọi khẩu (giữ rỗng).
    /// </summary>
    public sealed class SkinDto
    {
        public string id = "";
        public string name = "";
        public string rarity = "";
        public string weapon = "";
    }

    /// <summary>
    /// GET /api/gacha/catalog. "costs" là đối tượng có khoá "1" và "10" (không phải tên trường C# hợp lệ)
    /// nên đọc bằng từ điển: costs["1"], costs["10"].
    /// </summary>
    public sealed class CatalogResponse
    {
        public List<RarityDto> rarities = new List<RarityDto>();
        public Dictionary<string, int> costs = new Dictionary<string, int>();
        public CatalogPityDto pity = new CatalogPityDto();
        public List<string> weapons = new List<string>();
        public List<SkinDto> skins = new List<SkinDto>();
    }

    /// <summary>POST /api/register (201). TS: apps/server/src/db/accounts.ts dòng 78.</summary>
    public sealed class RegisterResponse
    {
        public string token = "";
        public UserDto user = new UserDto();
    }

    /// <summary>POST /api/login (200). TS: apps/server/src/db/accounts.ts dòng 96.</summary>
    public sealed class LoginResponse
    {
        public string token = "";
        public UserDto user = new UserDto();
    }

    /// <summary>POST /api/logout.</summary>
    public sealed class LogoutResponse
    {
        public bool ok;
    }

    public sealed class SkinOwned
    {
        public string skinId = "";
        public int count;
    }

    public sealed class ProgressDto
    {
        public int xp;
        public int rank;
        public string card = "";
        public string emblem = "";
    }

    /// <summary>Bộ phụ kiện Gunsmith của một khẩu (mỗi ô một id, rỗng là trống).</summary>
    public sealed class GunsmithLoadout
    {
        public string muzzle = "";
        public string grip = "";
        public string mag = "";
        public string stock = "";
        public string sight = "";
    }

    /// <summary>GET /api/me. TS: apps/server/src/db/accounts.ts dòng 28–39 (Profile).</summary>
    public sealed class ProfileResponse
    {
        public UserDto user = new UserDto();
        public List<SkinOwned> skins = new List<SkinOwned>();
        public Dictionary<string, string> equipped = new Dictionary<string, string>();
        public PityDto pity = new PityDto();
        public ProgressDto progress = new ProgressDto();
        public Dictionary<string, GunsmithLoadout> loadouts = new Dictionary<string, GunsmithLoadout>();
    }

    public sealed class RollResultDto
    {
        public string skinId = "";
        public string rarity = "";
        public int count;
        public bool isNew;
    }

    /// <summary>POST /api/gacha/roll. TS: apps/server/src/db/accounts.ts dòng 236–240 (RollOutcome).</summary>
    public sealed class RollResponse
    {
        public List<RollResultDto> results = new List<RollResultDto>();
        public int coins;
        public PityDto pity = new PityDto();
    }

    /// <summary>POST /api/skins/equip.</summary>
    public sealed class EquipSkinResponse
    {
        public Dictionary<string, string> equipped = new Dictionary<string, string>();
    }

    /// <summary>POST /api/profile/card.</summary>
    public sealed class CardResponse
    {
        public ProgressDto progress = new ProgressDto();
    }

    /// <summary>Thân POST /api/gacha/roll: count chỉ nhận 1 hoặc 10.</summary>
    public sealed class RollRequest
    {
        public int count;
    }

    public sealed class EquipSkinRequest
    {
        public string weaponId = "";
        public string skinId = "";
    }

    public sealed class CardRequest
    {
        public string cardId = "";
        public string emblemId = "";
    }

    /// <summary>Thân POST /api/gunsmith/save kèm skin ưa thích (skinId rỗng là tháo skin).</summary>
    public sealed class GunsmithRequest
    {
        public string weaponId = "";
        public GunsmithLoadout loadout = new GunsmithLoadout();
        public string skinId = "";
    }

    /// <summary>
    /// Thân POST /api/gunsmith/save KHÔNG đổi skin: khoá "skinId" phải vắng mặt (null hay "skinId":null bị zod từ chối,
    /// còn chuỗi rỗng nghĩa là tháo skin). JsonUtility không bỏ được trường nên dùng lớp riêng không có skinId.
    /// </summary>
    public sealed class GunsmithNoSkinRequest
    {
        public string weaponId = "";
        public GunsmithLoadout loadout = new GunsmithLoadout();
    }

    /// <summary>POST /api/gunsmith/save. TS: apps/server/src/api/api.ts dòng 162.</summary>
    public sealed class GunsmithResponse
    {
        public Dictionary<string, GunsmithLoadout> loadouts = new Dictionary<string, GunsmithLoadout>();
        public Dictionary<string, string> equipped = new Dictionary<string, string>();
    }
}

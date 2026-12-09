// Lưu trữ mã phiên (token). Bản Unity của chủ dự án sẽ triển khai (PlayerPrefs / keychain / v.v.);
// Core chỉ định nghĩa giao diện, không biết token được lưu ở đâu.
namespace TenTides.Core.Account
{
    public interface ITokenStore
    {
        string GetToken();
        void SaveToken(string token);
        void ClearToken();
    }
}

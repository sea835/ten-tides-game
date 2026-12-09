// Ranh giới JSON của Core: Core KHÔNG được dùng thư viện JSON. Việc seri/giai mã đứng sau giao diện này;
// CoreTests~ triển khai bằng System.Text.Json (chỉ test), bản Unity của chủ dự án sẽ triển khai sau.
namespace TenTides.Core.Account
{
    public interface IJsonCodec
    {
        string Serialize<T>(T v);
        T Deserialize<T>(string s);
    }
}

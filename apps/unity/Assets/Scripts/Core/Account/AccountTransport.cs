// Yêu cầu / phản hồi chuyển qua mạng. Chủ dự án sẽ triển khai UnityWebRequest + lưu trữ bảo mật;
// Core chỉ định nghĩa giao diện và các DTO, không tự nối HTTP hay tự xử lý JSON.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TenTides.Core.Account
{
    public sealed class TransportRequest
    {
        public string Method = "GET";
        public string Path = "";
        public string BodyJson = "";
        public Dictionary<string, string> Headers = new Dictionary<string, string>();
    }

    public sealed class TransportResponse
    {
        public int StatusCode;
        public string BodyJson = "";
        public Dictionary<string, string> Headers = new Dictionary<string, string>();
    }

    public interface IAccountTransport
    {
        Task<TransportResponse> SendAsync(TransportRequest req, CancellationToken ct);
    }
}

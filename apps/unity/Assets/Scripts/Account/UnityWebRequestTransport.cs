// Bản Unity của IAccountTransport: UnityWebRequest không chặn luồng chính, có hạn chờ và huỷ.
// Mã HTTP lỗi (4xx/5xx) KHÔNG ném ngoại lệ: trả về TransportResponse để AccountClient đọc mã lỗi từ thân JSON.
// Chỉ lỗi mạng (không có phản hồi), hết giờ hoặc bị huỷ mới ném ngoại lệ.
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TenTides.Core.Account;
using UnityEngine.Networking;

namespace TenTides.Account
{
    public sealed class UnityWebRequestTransport : IAccountTransport
    {
        private readonly Func<string> _baseUrl;
        private readonly int _timeoutSeconds;

        public UnityWebRequestTransport(Func<string> baseUrl = null, int timeoutSeconds = AccountConfig.TimeoutSeconds)
        {
            _baseUrl = baseUrl ?? AccountConfig.BaseUrl;
            _timeoutSeconds = timeoutSeconds;
        }

        /// <summary>Gọi từ luồng chính (UnityWebRequest chỉ dùng được ở đó). Phần tiếp theo cũng chạy ở luồng chính.</summary>
        public async Task<TransportResponse> SendAsync(TransportRequest req, CancellationToken ct)
        {
            string url = _baseUrl().TrimEnd('/') + req.Path;
            using (var www = new UnityWebRequest(url, req.Method))
            {
                www.downloadHandler = new DownloadHandlerBuffer();
                www.timeout = _timeoutSeconds;
                if (!string.IsNullOrEmpty(req.BodyJson))
                {
                    www.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(req.BodyJson))
                    {
                        contentType = "application/json",
                    };
                }

                foreach (KeyValuePair<string, string> h in req.Headers) www.SetRequestHeader(h.Key, h.Value);

                var done = new TaskCompletionSource<bool>();
                UnityWebRequestAsyncOperation op = www.SendWebRequest();
                op.completed += _ => done.TrySetResult(true);
                using (ct.Register(() =>
                {
                    // Abort làm completed bắn ra ở khung kế tiếp; hoàn tất sớm để người gọi thoát ngay.
                    www.Abort();
                    done.TrySetResult(false);
                }))
                {
                    await done.Task;
                }

                ct.ThrowIfCancellationRequested();

                switch (www.result)
                {
                    case UnityWebRequest.Result.Success:
                    case UnityWebRequest.Result.ProtocolError:
                        return Read(www);
                    case UnityWebRequest.Result.ConnectionError:
                        if (IsTimeout(www.error)) throw new OperationCanceledException("timeout");
                        throw new InvalidOperationException(www.error ?? "connection error");
                    default:
                        throw new InvalidOperationException(www.error ?? "request failed");
                }
            }
        }

        /// <summary>Unity báo hết giờ bằng ConnectionError kèm chuỗi "Request timeout" (curl: "timed out").</summary>
        private static bool IsTimeout(string error)
        {
            if (string.IsNullOrEmpty(error)) return false;
            return error.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0
                || error.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static TransportResponse Read(UnityWebRequest www)
        {
            var resp = new TransportResponse
            {
                StatusCode = (int)www.responseCode,
                BodyJson = www.downloadHandler != null ? www.downloadHandler.text ?? "" : "",
            };
            Dictionary<string, string> headers = www.GetResponseHeaders();
            if (headers != null) foreach (KeyValuePair<string, string> h in headers) resp.Headers[h.Key] = h.Value;
            return resp;
        }
    }
}

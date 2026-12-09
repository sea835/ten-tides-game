// Công cụ chụp ảnh màn tài khoản (và nút tài khoản ở màn vào game) bằng UI Toolkit dựng trong Edit mode:
// PanelSettings + RenderTexture, trạng thái giả (transport giả, hồ sơ mẫu), ghi PNG ra thư mục ảnh.
// Chạy: unity_exec.sh <worktree> TenTides.EditorTools.Shots.AccountShots.Capture
// Thư mục ảnh: biến môi trường TT_SHOT_DIR, mặc định <tạm>/tentides-account-shots.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using TenTides.Account;
using TenTides.Core.Account;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    public static class AccountShots
    {
        private const int Width = 1920;
        private const int Height = 1080;
        private const string LobbyUxml = "Assets/UI/Lobby/Lobby.uxml";
        private const string PanelSettingsAsset = "Assets/UI/Hud/BattleHudPanelSettings.asset";

        private const string ProfileJson = "{\"user\":{\"id\":1,\"username\":\"kiro_demo\",\"coins\":1250},\"skins\":[{\"skinId\":\"desert-sand\",\"count\":3},{\"skinId\":\"olive-drab\",\"count\":1},{\"skinId\":\"gunmetal\",\"count\":2}],\"equipped\":{\"m416\":\"desert-sand\"},\"pity\":{\"sinceEpic\":4,\"sinceLegendary\":17},\"progress\":{\"xp\":3400,\"rank\":4,\"card\":\"\",\"emblem\":\"\"},\"loadouts\":{}}";

        /// <summary>Transport giả: trả theo đường dẫn, không đụng mạng.</summary>
        private sealed class ScriptedTransport : IAccountTransport
        {
            public Func<TransportRequest, TransportResponse> Handler;

            public Task<TransportResponse> SendAsync(TransportRequest req, CancellationToken ct)
            {
                return Task.FromResult(Handler(req));
            }
        }

        private sealed class MemoryTokens : ITokenStore
        {
            public string Token;
            public string GetToken() => Token;
            public void SaveToken(string token) => Token = token;
            public void ClearToken() => Token = null;
        }

        private static AccountSession NewSession(ScriptedTransport transport, MemoryTokens tokens)
        {
            return new AccountSession(new AccountClient(new UnityJsonCodec(), transport, tokens), tokens);
        }

        private static TransportResponse Ok(string json) => new TransportResponse { StatusCode = 200, BodyJson = json };

        private static TransportResponse Err(int status, string code, string message)
        {
            return new TransportResponse { StatusCode = status, BodyJson = "{\"error\":\"" + code + "\",\"message\":\"" + message + "\"}" };
        }

        private static string ShotDir()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Path.GetTempPath(), "tentides-account-shots");
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>Chụp toàn bộ: nút tài khoản ở màn vào game (khách, đã đăng nhập) và màn tài khoản (đăng nhập, lỗi, đăng ký, hồ sơ).</summary>
        public static void Probe()
        {
            var sb = new System.Text.StringBuilder();
            Type t = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
            sb.AppendLine("type=" + (t != null));
            if (t != null)
                foreach (MethodInfo m in t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    sb.AppendLine(m.Name + "(" + string.Join(",", Array.ConvertAll(m.GetParameters(), p => p.ParameterType.Name)) + ")");
            File.WriteAllText(Path.Combine(ShotDir(), "probe.txt"), sb.ToString());
        }

        public static void Capture()
        {
            string dir = ShotDir();
            var log = new List<string>();
            try
            {
                CaptureAll(dir, log);
            }
            catch (Exception e)
            {
                log.Add("LỖI: " + e);
            }

            File.WriteAllText(Path.Combine(dir, "shots.log"), string.Join("\n", log));
            Debug.Log("[AccountShots] " + string.Join(" | ", log));
        }

        private static void CaptureAll(string dir, List<string> log)
        {
            var tokens = new MemoryTokens();
            var transport = new ScriptedTransport();
            AccountSession session = NewSession(transport, tokens);

            using (var rig = new Rig())
            {
                VisualElement root = rig.Load(LobbyUxml);
                // Màn vào game hiện sẵn (USS mặc định display none cho .lb-screen).
                VisualElement entry = root.Q<VisualElement>("entry-panel");
                entry.style.display = DisplayStyle.Flex;
                TextField name = root.Q<TextField>("name-input");
                name.value = "Hải";

                using (AccountLobbyBinder binder = AccountLobbyBinder.Attach(root, name, session, autoStart: false))
                {
                    log.Add("binder=" + (binder != null));

                    // 1) Khách, màn vào game, nút tài khoản.
                    transport.Handler = r => Ok("{\"accounts\":true}");
                    RunSync(session.InitAsync());
                    rig.Snap(Path.Combine(dir, "1_lobby_guest_chip.png"), log);

                    // 2) Màn tài khoản, tab Đăng nhập.
                    binder.Panel.Open();
                    rig.Snap(Path.Combine(dir, "2_account_login.png"), log);

                    // 3) Đăng nhập sai mật khẩu: lỗi tiếng Việt.
                    root.Q<TextField>("account-user").value = "kiro_demo";
                    root.Q<TextField>("account-pass").value = "saimatkhau";
                    transport.Handler = r => Err(401, "bad_credentials", "Sai tên đăng nhập hoặc mật khẩu.");
                    RunSync(binder.Panel.SubmitAsync());
                    rig.Snap(Path.Combine(dir, "3_account_login_error.png"), log);

                    // 4) Tab Đăng ký + lỗi trùng tên.
                    binder.Panel.SetRegisterMode(true);
                    root.Q<TextField>("account-pass").value = "matkhau123";
                    transport.Handler = r => Err(409, "username_taken", "Tên này đã có người dùng.");
                    RunSync(binder.Panel.SubmitAsync());
                    rig.Snap(Path.Combine(dir, "4_account_register_error.png"), log);

                    // 5) Đăng ký thành công: hồ sơ.
                    transport.Handler = r =>
                    {
                        if (r.Path == "/api/register") return new TransportResponse { StatusCode = 201, BodyJson = "{\"token\":\"demo-token\",\"user\":{\"id\":1,\"username\":\"kiro_demo\",\"coins\":1000}}" };
                        return Ok(ProfileJson);
                    };
                    binder.Panel.SetRegisterMode(true);
                    RunSync(binder.Panel.SubmitAsync());
                    binder.Panel.Open();
                    rig.Snap(Path.Combine(dir, "5_account_signed_in.png"), log);

                    // 6) Đóng màn: nút tài khoản hiện tên + xu, ô tên khoá.
                    binder.Panel.Close();
                    rig.Snap(Path.Combine(dir, "6_lobby_signed_in_chip.png"), log);

                }

                // 7) Server tắt tài khoản hoặc mất mạng: nút "Ngoại tuyến" và màn báo.
                var offTokens = new MemoryTokens();
                var offTransport = new ScriptedTransport { Handler = r => Err(503, "accounts_disabled", "Server chưa bật tài khoản (chưa có database).") };
                AccountSession offline = NewSession(offTransport, offTokens);
                VisualElement root2 = rig.Load(LobbyUxml);
                root2.Q<VisualElement>("entry-panel").style.display = DisplayStyle.Flex;
                using (AccountLobbyBinder b2 = AccountLobbyBinder.Attach(root2, root2.Q<TextField>("name-input"), offline, autoStart: false))
                {
                    RunSync(offline.InitAsync());
                    b2.Panel.Open();
                    rig.Snap(Path.Combine(dir, "7_account_offline.png"), log);
                }
            }
        }

        private static void RunSync(Task t)
        {
            if (!t.Wait(5000)) throw new TimeoutException("tác vụ không xong");
        }

        /// <summary>PanelSettings ghi vào RenderTexture, một UIDocument, và đường chụp ra PNG.</summary>
        private sealed class Rig : IDisposable
        {
            private readonly GameObject _go;
            private readonly PanelSettings _ps;
            private readonly RenderTexture _rt;
            private readonly UIDocument _doc;

            public Rig()
            {
                PanelSettings baseSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsAsset);
                _ps = baseSettings != null ? Object.Instantiate(baseSettings) : ScriptableObject.CreateInstance<PanelSettings>();
                _rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "AccountShotsRT" };
                _rt.Create();
                _ps.targetTexture = _rt;
                _ps.clearColor = true;
                _ps.colorClearValue = new Color(0.07f, 0.075f, 0.063f, 1f);
                _ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                _ps.referenceResolution = new Vector2Int(Width, Height);
                _go = new GameObject("AccountShotsDoc") { hideFlags = HideFlags.HideAndDontSave };
                _doc = _go.AddComponent<UIDocument>();
                _doc.panelSettings = _ps;
            }

            public VisualElement Load(string uxmlPath)
            {
                var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(uxmlPath);
                if (uxml == null) throw new FileNotFoundException(uxmlPath);
                _doc.visualTreeAsset = uxml;
                Pump();
                return _doc.rootVisualElement;
            }

            private static readonly Type Runtime = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");

            private static void Call(string method)
            {
                MethodInfo m = Runtime?.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                m?.Invoke(null, null);
            }

            /// <summary>Chạy vài vòng cập nhật (kiểu, bố cục) rồi vẽ panel ra RenderTexture.</summary>
            public void Pump()
            {
                IPanel panel = _doc.rootVisualElement != null ? _doc.rootVisualElement.panel : null;
                for (int i = 0; i < 4; i++)
                {
                    Call("UpdatePanels");
                    Call("EnableRenderingAndInputCallbacks");
                    if (panel != null)
                    {
                        Invoke("RepaintPanel", panel);
                        Invoke("RenderPanel", panel, true);
                    }

                    Call("RenderOffscreenPanels");
                }
            }

            private static void Invoke(string method, params object[] args)
            {
                foreach (MethodInfo m in Runtime.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (m.Name != method || m.GetParameters().Length != args.Length) continue;
                    try { m.Invoke(null, args); }
                    catch (Exception e) { Debug.Log("[AccountShots] " + method + " lỗi: " + (e.InnerException ?? e).Message); }
                    return;
                }
            }

            public void Snap(string path, List<string> log)
            {
                Pump();
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = _rt;
                var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(path, tex.EncodeToPNG());
                // Đếm điểm ảnh khác màu nền để biết có vẽ được không.
                Color32[] px = tex.GetPixels32();
                int lit = 0;
                for (int i = 0; i < px.Length; i += 7) if (px[i].r > 40 || px[i].g > 40 || px[i].b > 40) lit++;
                log.Add(Path.GetFileName(path) + " lit=" + lit);
                Object.DestroyImmediate(tex);
            }

            public void Dispose()
            {
                if (_go != null) Object.DestroyImmediate(_go);
                if (_rt != null)
                {
                    _rt.Release();
                    Object.DestroyImmediate(_rt);
                }

                if (_ps != null) Object.DestroyImmediate(_ps);
            }
        }
    }
}

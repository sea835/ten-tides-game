using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Settings;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.Hygiene
{
    /// <summary>
    /// Dọn hiệu năng và log (NEXT-PLAN B-PERF-1, B-NET-1, B-PERF-2): log đường nóng không cấp phát, log không lộ token,
    /// mọi shader lúc chạy đi qua ShaderLibrary. Không có TS tương ứng (Unity thuần).
    /// </summary>
    public class HygieneTests
    {
        private const string GuestToken = "0123456789abcdef0123456789abcdef";

        private static string ScriptsDir => Path.Combine(Application.dataPath, "Scripts");

        // ---------------------------------------------------------------- B-NET-1

        [Test]
        public void Hide_MasksNonEmptySecrets_AndKeepsEmpty()
        {
            Assert.AreEqual("****", NetLog.Hide(GuestToken));
            Assert.AreEqual("****", NetLog.Hide("x"));
            Assert.AreEqual("", NetLog.Hide(""));
            Assert.AreEqual("", NetLog.Hide(null));
        }

        [Test]
        public void Scrub_MasksGuestTokenKnownAndByShape()
        {
            string byKnown = NetLog.Scrub("join failed for abcd1234efgh", "abcd1234efgh");
            Assert.AreEqual("join failed for ****", byKnown);

            string byShape = NetLog.Scrub($"server rejected {GuestToken} (retry)");
            StringAssert.DoesNotContain(GuestToken, byShape);
            StringAssert.Contains("****", byShape);
            StringAssert.Contains("server rejected", byShape);
        }

        [Test]
        public void Scrub_MasksNamedSecretsBearerAndJwt()
        {
            string jwt = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIn0.c2lnbmF0dXJl";
            string[] inputs =
            {
                "token=secretvalue99",
                "{\"token\":\"secretvalue99\"}",
                "Authorization: Bearer secretvalue99",
                "password: secretvalue99",
                "reconnectionToken=secretvalue99",
                "sessionId: secretvalue99",
                "failed with " + jwt,
            };
            foreach (string input in inputs)
            {
                string scrubbed = NetLog.Scrub(input);
                StringAssert.DoesNotContain("secretvalue99", scrubbed, input);
                StringAssert.DoesNotContain(jwt, scrubbed, input);
                StringAssert.Contains("****", scrubbed, input);
            }
        }

        [Test]
        public void Scrub_LeavesOrdinaryMessagesAlone()
        {
            Assert.AreEqual("room full (code 4002)", NetLog.Scrub("room full (code 4002)"));
            Assert.AreEqual("invalid token format", NetLog.Scrub("invalid token format"));
            Assert.AreEqual("", NetLog.Scrub(null));
            Assert.AreEqual("", NetLog.Scrub(""));
        }

        [Test]
        public void NetworkLogCalls_NeverInterpolateRawTokenOrSession()
        {
            // Mọi dòng log trong Net/Account/Lobby không được nội suy GuestToken/SessionId/ReconnectionToken trần.
            var logCall = new Regex(@"Debug\.Log(Warning|Error)?\(|NetLog\.Verbose\(");
            var raw = new Regex(@"\{[^{}]*(GuestToken|SessionId|ReconnectionToken|sessionId|reconnectToken)[^{}]*\}");
            foreach (string dir in new[] { "Net", "Account", "Lobby" })
            {
                foreach (string file in Directory.GetFiles(Path.Combine(ScriptsDir, dir), "*.cs", SearchOption.AllDirectories))
                {
                    if (file.EndsWith("NetLog.cs", StringComparison.Ordinal) || file.Contains("/Schema/"))
                    {
                        continue;
                    }

                    string[] lines = File.ReadAllLines(file);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i];
                        if (!logCall.IsMatch(line))
                        {
                            continue;
                        }

                        foreach (Match m in raw.Matches(line))
                        {
                            Assert.That(m.Value, Does.Contain("NetLog.Hide(").Or.Contain("NetLog.Scrub("),
                                $"{Path.GetFileName(file)}:{i + 1} log lộ bí mật: {line.Trim()}");
                        }
                    }
                }
            }
        }

        // ---------------------------------------------------------------- B-PERF-1

#if !TT_VERBOSE
        [Test]
        public void VerboseLog_IsCompiledOut_AndAllocatesNothing()
        {
            NetLog.Verbose("warm up");
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2000; i++)
            {
                NetLog.Verbose($"[Net] correct ({i * 0.37f:F2}, {i * 0.11f:F2}, {-i * 0.5f:F2}) token {GuestToken}");
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Less(allocated, 1024, $"Verbose phải bị bỏ khi không có TT_VERBOSE (đã cấp {allocated} byte)");
        }

        [Test]
        public void HandleServerHit_DoesNotAllocateOrLogPerHit()
        {
            var go = new GameObject("HygieneWeapon");
            try
            {
                var weapon = go.AddComponent<WeaponController>();
                MethodInfo method = typeof(WeaponController).GetMethod("HandleServerHit", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(method, "đổi tên HandleServerHit thì cập nhật test này");
                var handle = (Action<HitMessage>)Delegate.CreateDelegate(typeof(Action<HitMessage>), weapon, method);

                int confirmed = 0;
                weapon.OnHitConfirmed += (kind, dmg) => confirmed++;
                var hit = new HitMessage { kind = "hit", armor = true, amount = 27.4 };

                handle(hit); // khởi động JIT
                const int shots = 5000;
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < shots; i++)
                {
                    handle(hit);
                }

                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.AreEqual(shots + 1, confirmed);
                Assert.AreEqual(shots + 1, weapon.ServerHitsConfirmed);
                // Trước đây mỗi phát dựng chuỗi nội suy rồi Debug.Log; giờ lệnh log bị biên dịch bỏ nên không cấp phát.
                Assert.Less(allocated, 2048, $"bắn trúng liên tục không được cấp phát (đã cấp {allocated} byte / {shots} phát)");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
#endif

        [Test]
        public void HotPathSources_HaveNoDirectDebugLog()
        {
            // Đường mỗi phát bắn / mỗi lần hiệu chỉnh / mỗi giây: chỉ được log qua NetLog.Verbose (biên dịch có điều kiện).
            string weapon = File.ReadAllText(Path.Combine(ScriptsDir, "Weapons/WeaponController.cs"));
            StringAssert.DoesNotContain("Debug.Log(", weapon, "WeaponController có Debug.Log( trên đường mỗi phát");
            string motor = File.ReadAllText(Path.Combine(ScriptsDir, "Player/PlayerMotor.cs"));
            StringAssert.DoesNotContain("Debug.Log($\"[Player] correct", motor);

            string net = File.ReadAllText(Path.Combine(ScriptsDir, "Net/NetClient.cs"));
            StringAssert.DoesNotContain("Debug.Log($\"[Net] correct", net);
            StringAssert.DoesNotContain("Debug.Log($\"[Net] me '", net);
            string battle = File.ReadAllText(Path.Combine(ScriptsDir, "Net/BattleConnection.cs"));
            int update = battle.IndexOf("void Update()", StringComparison.Ordinal);
            int logState = battle.IndexOf("void LogState", StringComparison.Ordinal);
            Assert.Greater(update, 0);
            Assert.Greater(logState, update);
            StringAssert.DoesNotContain(".ToList()", battle.Substring(update, logState - update), "Update không được dùng LINQ");
        }

        // ---------------------------------------------------------------- B-PERF-2

        [Test]
        public void RuntimeScripts_HaveNoDirectShaderFindOrStandardFallback()
        {
            var find = new Regex(@"\bShader\.Find\(");
            foreach (string file in Directory.GetFiles(ScriptsDir, "*.cs", SearchOption.AllDirectories))
            {
                string rel = file.Substring(ScriptsDir.Length + 1).Replace('\\', '/');
                if (rel.StartsWith("Editor/", StringComparison.Ordinal) || rel.Contains("/Editor/") || rel == "Settings/ShaderLibrary.cs")
                {
                    continue;
                }

                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].TrimStart();
                    if (line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith("///", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    Assert.IsFalse(find.IsMatch(line), $"{rel}:{i + 1} còn Shader.Find: dùng ShaderLibrary ({line})");
                    Assert.IsFalse(line.Contains("Shader") && line.Contains("\"Standard\""), $"{rel}:{i + 1} còn dự phòng shader Standard (không chạy trên URP)");
                }
            }
        }

        [Test]
        public void ShaderLibraryAsset_HoldsEveryRuntimeShader()
        {
            ShaderLibrary lib = AssetDatabase.LoadAssetAtPath<ShaderLibrary>(ShaderLibrary.AssetPath);
            Assert.IsNotNull(lib, "thiếu " + ShaderLibrary.AssetPath);

            string[] required =
            {
                ShaderLibrary.LitName, ShaderLibrary.UnlitName, ShaderLibrary.UnlitColorName, ShaderLibrary.OceanWaterName,
                ShaderLibrary.ParticlesUnlitName, ShaderLibrary.TerrainLitName, ShaderLibrary.SnowLitName,
                ShaderLibrary.LightningBoltName, ShaderLibrary.SkyName, ShaderLibrary.SkyboxProceduralName,
                ShaderLibrary.VegetationInstancedName,
            };
            foreach (string name in required)
            {
                Assert.IsTrue(lib.Contains(name), $"ShaderLibrary.asset thiếu '{name}': chạy ShaderLibrarySetup.Install");
            }

            // Decal là shader graph của gói URP: có trong Editor thì phải nằm trong thư viện.
            if (Shader.Find(ShaderLibrary.DecalName) != null)
            {
                Assert.IsTrue(lib.Contains(ShaderLibrary.DecalName), "ShaderLibrary.asset thiếu Shader Graphs/Decal");
            }
        }

        [Test]
        public void ShaderLibraryFind_ReturnsLibraryShaders_WithoutFallbackWarnings()
        {
            ShaderLibrary lib = ShaderLibrary.Current;
            Assert.IsNotNull(lib);
            Assert.AreSame(lib.Lit, ShaderLibrary.ResolveLit());
            Assert.AreSame(lib.Unlit, ShaderLibrary.ResolveUnlit());
            Assert.IsNotNull(ShaderLibrary.Find(ShaderLibrary.SnowLitName));
            Assert.IsNotNull(ShaderLibrary.Find(ShaderLibrary.LightningBoltName));
            Assert.IsNotNull(ShaderLibrary.Find(ShaderLibrary.TerrainLitName));
            Assert.IsNotNull(ShaderLibrary.Find(ShaderLibrary.VegetationInstancedName));
            Assert.IsNotNull(ShaderLibrary.ResolveParticlesUnlit());
            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
        }
    }
}

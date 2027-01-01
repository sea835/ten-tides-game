using NUnit.Framework;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class RemoteSpawnThrottleTests
    {
        [Test]
        public void MotKhungChiDungToiDaSpawnsPerFrame()
        {
            var host = new GameObject("players");
            var prefab = new GameObject("soldier");
            try
            {
                var players = host.AddComponent<RemotePlayers>();
                players.SetTestContext(prefab, null, "me");
                players.TestThrottleSpawns();
                for (int i = 0; i < RemotePlayers.SpawnsPerFrame + 3; i++)
                    players.TestNotifyPlayerAdded("b" + i, new PlayerState { bot = true, alive = true });
                Assert.AreEqual(RemotePlayers.SpawnsPerFrame, players.RemoteCount);
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(prefab);
            }
        }
    }
}

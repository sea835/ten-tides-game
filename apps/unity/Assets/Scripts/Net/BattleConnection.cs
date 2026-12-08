// P0.2: vào phòng "battle" của server Colyseus thật và in state đồng bộ mỗi giây, để kiểm SDK + lớp schema sinh từ packages/protocol.
using System;
using System.Linq;
using Colyseus;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Net
{
    public class BattleConnection : MonoBehaviour
    {
        public string serverUrl = "ws://localhost:2567";
        public string playerName = "Unity";

        Room<IslandState> room;
        float nextLog;

        async void Start()
        {
            try
            {
                var client = new Client(serverUrl);
                // JoinOptions của server: tên + token khách (16–64 ký tự) để vào lại đúng nhân vật; P0 tạo mới mỗi lần chạy.
                room = await client.JoinOrCreate<IslandState>("battle", new() { ["name"] = playerName, ["token"] = Guid.NewGuid().ToString("N") });
                room.OnLeave += code => Debug.Log($"[Net] left code {code}");
                room.OnError += (code, msg) => Debug.LogError($"[Net] error {code}: {msg}");
                Debug.Log($"[Net] joined {room.RoomId} session {room.SessionId}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[Net] join failed: {e.Message}");
            }
        }

        void Update()
        {
            var s = room?.State;
            if (s == null || Time.unscaledTime < nextLog) return;
            nextLog = Time.unscaledTime + 1f;
            var players = s.players.Values.ToList();
            var bots = players.Count(p => p.bot);
            var first = string.Join(" | ", players.Take(3).Select(p => $"{p.name} ({p.x:F1},{p.y:F1},{p.z:F1})"));
            Debug.Log($"[Net] phase {s.phase} mode {s.mode} battleMode {s.battleMode} seed {s.worldSeed} players {players.Count} (bot {bots}, human {players.Count - bots}) {first}");
        }

        async void OnDestroy()
        {
            if (room == null) return;
            var r = room;
            room = null;
            await r.Leave();
        }
    }
}

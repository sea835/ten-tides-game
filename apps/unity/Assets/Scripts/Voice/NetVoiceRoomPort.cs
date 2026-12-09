using System.Collections.Generic;
using Colyseus;
using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Voice
{
    /// <summary>Nối <see cref="IVoiceRoomPort"/> với phòng Colyseus thật qua <see cref="NetClient"/>.</summary>
    public sealed class NetVoiceRoomPort : IVoiceRoomPort
    {
        private readonly NetClient _net;

        public NetVoiceRoomPort(NetClient net)
        {
            _net = net;
        }

        private Room<IslandState> Room => _net != null ? _net.Room : null;

        public string MyId
        {
            get
            {
                if (_net == null) return "";
                if (!string.IsNullOrEmpty(_net.MyPlayerId)) return _net.MyPlayerId;
                Room<IslandState> room = Room;
                if (room?.State?.players == null || string.IsNullOrEmpty(room.SessionId)) return "";
                foreach (KeyValuePair<string, PlayerState> kv in room.State.players)
                {
                    if (kv.Value != null && kv.Value.sessionId == room.SessionId) return kv.Key;
                }
                return "";
            }
        }

        public bool TryGetPlayer(string id, out VoicePlayer player)
        {
            player = default;
            MapSchemaPlayers(out var players);
            if (players == null || string.IsNullOrEmpty(id) || !players.TryGetValue(id, out PlayerState p) || p == null) return false;
            player = Convert(id, p);
            return true;
        }

        public void GetPlayers(List<VoicePlayer> into)
        {
            into.Clear();
            MapSchemaPlayers(out var players);
            if (players == null) return;
            foreach (KeyValuePair<string, PlayerState> kv in players)
            {
                if (kv.Value != null) into.Add(Convert(kv.Key, kv.Value));
            }
        }

        public bool TryGetBodyPosition(string id, out Vector3 position)
        {
            position = default;
            if (_net == null) return false;
            if (_net.TrySamplePlayer(id, out NetPose pose))
            {
                position = NetClient.WebToUnityPosition(pose.x, pose.y, pose.z);
                return true;
            }
            MapSchemaPlayers(out var players);
            if (players != null && players.TryGetValue(id, out PlayerState p) && p != null)
            {
                position = NetClient.WebToUnityPosition(p.x, p.y, p.z);
                return true;
            }
            return false;
        }

        public void SendSignal(VoiceSignalMessage m)
        {
            Room<IslandState> room = Room;
            if (room == null || m == null) return;
            _ = room.Send(VoiceMessageNames.Signal, m.ToWire());
        }

        public void SendTalk(VoiceTalkMessage m)
        {
            Room<IslandState> room = Room;
            if (room == null || m == null) return;
            string err = MessageValidator.Validate(m);
            if (err != null)
            {
                Debug.LogWarning("[Voice] Bỏ gói voiceTalk không hợp lệ: " + err);
                return;
            }
            _ = room.Send(VoiceMessageNames.Talk, m.ToWire());
        }

        private void MapSchemaPlayers(out Colyseus.Schema.MapSchema<PlayerState> players)
        {
            players = Room?.State?.players;
        }

        private static VoicePlayer Convert(string id, PlayerState p)
        {
            return new VoicePlayer(id, p.name, p.team, p.bot, p.connected, p.alive, p.x, p.z, p.prone, p.crouching);
        }
    }
}

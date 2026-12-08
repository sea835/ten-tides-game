// Ảnh trạng thái tối thiểu mà luật liên lạc cần (người, xe, đồ dưới đất, cứ điểm), giữ đúng thứ tự thêm vào như Map của TS.
using System.Collections.Generic;

namespace TenTides.Core.Comms
{
    public sealed class CommsPlayer
    {
        public string Id = "";
        public string Name = "";
        /// <summary>Đội (rỗng = không đội, solo).</summary>
        public string Team = "";
        public string Role = "";
        /// <summary>Id xe đang lái, rỗng nếu đi bộ.</summary>
        public string Vehicle = "";
        public bool Bot;
        public bool Alive;
        public bool Prone;
        public bool Crouch;
        public double X, Y, Z;
    }

    public sealed class CommsVehicle
    {
        public string Id = "";
        public string Driver = "";
        public string Team = "";
        public double Hp;
        public double X, Y, Z;
    }

    public sealed class GroundItem
    {
        /// <summary>Khoá trong groundItems (dấu đồ gửi khoá này).</summary>
        public string Key = "";
        public string ItemId = "";
        public double X, Y, Z;
    }

    public sealed class FlagPoint
    {
        public string Id = "";
        public double X, Z;
    }

    public sealed class CommsState
    {
        public readonly List<CommsPlayer> Players = new List<CommsPlayer>();
        public readonly List<CommsVehicle> Vehicles = new List<CommsVehicle>();
        public readonly List<GroundItem> GroundItems = new List<GroundItem>();
        public readonly List<FlagPoint> Flags = new List<FlagPoint>();
        /// <summary>lobby | prep | battle | ended (BattleRoom.fighting: prep hoặc battle).</summary>
        public string Phase = "lobby";
        /// <summary>solo | squad | war | naval.</summary>
        public string BattleMode = "solo";

        public bool Fighting => Phase == "prep" || Phase == "battle";

        public CommsPlayer Player(string id)
        {
            foreach (var p in Players) if (p.Id == id) return p;
            return null;
        }

        public CommsVehicle Vehicle(string id)
        {
            foreach (var v in Vehicles) if (v.Id == id) return v;
            return null;
        }

        public GroundItem Ground(string key)
        {
            foreach (var g in GroundItems) if (g.Key == key) return g;
            return null;
        }
    }
}

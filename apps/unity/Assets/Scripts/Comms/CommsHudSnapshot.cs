using System.Collections.Generic;
using TenTides.Core.Comms;

namespace TenTides.CommsView
{
    public struct PingMarkerHudItem
    {
        public int Key;
        public string Kind;
        public string Text;
        public int DistanceMeters;
        public float ScreenX;
        public float ScreenY;
        public bool Edge;
        public float ArrowRad;
        public bool Mine;
    }

    public struct RadioFeedHudItem
    {
        public int Key;
        public string Name;
        public string Text;
        public bool Mine;
    }

    public struct ChatFeedHudItem
    {
        public int Key;
        public string Name;
        public string Text;
        public string Channel;
        public bool Mine;
    }

    public struct KillcamHudSnapshot
    {
        public bool Active;
        public string KillerName;
        public string WeaponLabel;
        public bool Headshot;
        public int DistanceMeters;
        public float Progress01;
    }

    public struct SpectatorHudSnapshot
    {
        public bool Active;
        public bool FreeCam;
        public bool EverAlive;
        public bool SquadMode;
        public string TargetName;
        public float Hp;
        public float MaxHp;
        public string WeaponLabel;
        public int ArmorLevel;
        public int HelmetLevel;
    }

    /// <summary>
    /// Toàn bộ trạng thái hiển thị cho CommsHud.uxml: marker ping xuyên tường, vòng radio/ping,
    /// bảng tin radio, chat đội, nhãn killcam/spectator và bảng điểm Tab 2 đội.
    /// </summary>
    public sealed class CommsHudSnapshot
    {
        public readonly List<PingMarkerHudItem> Markers = new List<PingMarkerHudItem>(CommsRules.MarkerPool);
        public readonly List<RadioFeedHudItem> RadioFeed = new List<RadioFeedHudItem>(6);
        public readonly List<ChatFeedHudItem> ChatFeed = new List<ChatFeedHudItem>(8);

        public bool RadioWheelOpen;
        public int RadioWheelPick = -1;

        public bool PingWheelOpen;
        public int PingWheelPick = -1;

        public bool ChatOpen;
        public string ChatChannelLabel = "Đội / Phòng";

        public KillcamHudSnapshot Killcam;
        public SpectatorHudSnapshot Spectator;
        public readonly ScoreboardSnapshot Scoreboard = new ScoreboardSnapshot();
    }
}

using System;
using System.Collections.Generic;
using TenTides.Core.Protocol;
using TenTides.Localization;
using TenTides.Net.Schema;
using TenTides.UI;

namespace TenTides.CommsView
{
    public struct ScoreboardRow
    {
        public string Id;
        public string Name;
        public string Team;
        public string RoleTag;
        public int Kills;
        public int Deaths;
        public int Score;
        public int PingMs; // < 0 nếu chưa có số đo hoặc là bot
        public bool Alive;
        public bool Bot;
        public bool IsMe;
        /// <summary>Dấu giọng nói (hook mục 4 của GLUE): đang nói / bộ đàm / tắt tiếng.</summary>
        public ScoreVoiceMark Voice;
    }

    public sealed class ScoreboardSnapshot
    {
        public bool Visible;
        public bool IsTeamMode;
        public string ModeLabel = "";
        /// <summary>Chiến trường (war) không giới hạn giờ: bảng điểm ẩn đồng hồ.</summary>
        public bool HasTimeLimit = true;
        public int TimeLeftSeconds;
        public int BlueTickets;
        public int RedTickets;
        public int BlueAlive;
        public int RedAlive;
        public readonly List<ScoreboardRow> BlueRows = new List<ScoreboardRow>(50);
        public readonly List<ScoreboardRow> RedRows = new List<ScoreboardRow>(50);
    }

    /// <summary>
    /// Tổng hợp bảng điểm Tab (2 đội Phe Xanh / Phe Đỏ hoặc Solo): K/D/Điểm, ping và sắp xếp theo
    /// Điểm giảm dần → Hạ gục giảm dần → Chết tăng dần → Còn sống → Tên.
    /// Theo quy tắc tính điểm của server (mvp.ts: kill=100, assist=50, capture=200, support=50).
    /// </summary>
    public sealed class CommsScoreboard
    {
        public const int ScorePerKill = 100;
        public const int ScorePerAssist = 50;
        public const int ScorePerCapture = 200;
        public const int ScorePerSupport = 50;

        private static readonly Comparison<ScoreboardRow> RowOrder = CompareRows;

        private readonly Dictionary<string, int> _deaths = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, MatchSummaryMessage.MatchSummaryRow> _summaryById =
            new Dictionary<string, MatchSummaryMessage.MatchSummaryRow>(StringComparer.Ordinal);
        private uint _lastKillN;

        public void Reset()
        {
            _deaths.Clear();
            _summaryById.Clear();
            _lastKillN = 0;
        }

        /// <summary>Ghi nhận lượt gục mới từ IslandState.feed theo số thứ tự n (tránh đếm trùng).</summary>
        public void IngestState(IslandState state)
        {
            if (state == null) return;
            if (state.phase == "lobby")
            {
                if (_deaths.Count > 0 || _lastKillN != 0)
                {
                    _deaths.Clear();
                    _lastKillN = 0;
                }
                return;
            }

            if (state.feed == null) return;

            uint newest = 0;
            foreach (KillState k in state.feed)
            {
                if (k != null && k.n > newest) newest = k.n;
            }

            if (newest > 0 && newest < _lastKillN)
            {
                _deaths.Clear();
                _lastKillN = 0;
            }

            foreach (KillState k in state.feed)
            {
                if (k == null || k.n <= _lastKillN) continue;
                if (!string.IsNullOrEmpty(k.victim))
                {
                    _deaths[k.victim] = _deaths.TryGetValue(k.victim, out int d) ? d + 1 : 1;
                }
            }

            if (newest > _lastKillN) _lastKillN = newest;
        }

        public int GetTrackedDeaths(string playerId) =>
            !string.IsNullOrEmpty(playerId) && _deaths.TryGetValue(playerId, out int d) ? d : 0;

        public void BuildSnapshot(
            IslandState state,
            string myId,
            IReadOnlyDictionary<string, int> pingById = null,
            MatchSummaryMessage summary = null,
            ScoreboardSnapshot dest = null)
        {
            ScoreboardSnapshot snap = dest ?? new ScoreboardSnapshot();
            snap.BlueRows.Clear();
            snap.RedRows.Clear();
            snap.BlueAlive = 0;
            snap.RedAlive = 0;

            if (state == null)
            {
                snap.IsTeamMode = false;
                snap.ModeLabel = "";
                snap.TimeLeftSeconds = 0;
                snap.BlueTickets = 0;
                snap.RedTickets = 0;
                return;
            }

            IngestState(state);

            _summaryById.Clear();
            if (summary?.rows != null)
            {
                foreach (MatchSummaryMessage.MatchSummaryRow sr in summary.rows)
                {
                    if (sr != null && !string.IsNullOrEmpty(sr.id))
                    {
                        _summaryById[sr.id] = sr;
                    }
                }
            }

            string mode = state.battleMode ?? "solo";
            snap.IsTeamMode = mode != "solo";
            snap.ModeLabel = ModeDisplayName(mode);
            snap.HasTimeLimit = HudModel.ModeHasTimeLimit(mode);
            snap.TimeLeftSeconds = state.timeLeft;
            snap.BlueTickets = state.ticketsBlue;
            snap.RedTickets = state.ticketsRed;

            if (state.players != null)
            {
                foreach (KeyValuePair<string, PlayerState> kv in state.players)
                {
                    PlayerState p = kv.Value;
                    if (p == null) continue;

                    int kills = p.kills;
                    int deaths = GetTrackedDeaths(kv.Key);
                    int score = kills * ScorePerKill;

                    if (_summaryById.TryGetValue(kv.Key, out MatchSummaryMessage.MatchSummaryRow sr))
                    {
                        kills = Math.Max(kills, (int)Math.Round(sr.kills));
                        deaths = Math.Max(deaths, (int)Math.Round(sr.deaths));
                        score = (int)Math.Round(sr.score);
                    }

                    int pingMs = -1;
                    if (!p.bot && pingById != null && pingById.TryGetValue(kv.Key, out int measured))
                    {
                        pingMs = measured;
                    }

                    var row = new ScoreboardRow
                    {
                        Id = kv.Key,
                        Name = p.name ?? kv.Key,
                        Team = p.team ?? "",
                        RoleTag = snap.IsTeamMode ? RoleTagOf(p.gear != null ? p.gear.cls : "") : "",
                        Kills = kills,
                        Deaths = deaths,
                        Score = score,
                        PingMs = pingMs,
                        Alive = p.alive,
                        Bot = p.bot,
                        IsMe = !string.IsNullOrEmpty(myId) && kv.Key == myId,
                        Voice = ScoreVoiceMarks.MarkOf(kv.Key, p.bot),
                    };

                    if (snap.IsTeamMode)
                    {
                        if (row.Team == "red")
                        {
                            snap.RedRows.Add(row);
                            if (row.Alive) snap.RedAlive++;
                        }
                        else
                        {
                            snap.BlueRows.Add(row);
                            if (row.Alive) snap.BlueAlive++;
                        }
                    }
                    else
                    {
                        snap.BlueRows.Add(row);
                        if (row.Alive) snap.BlueAlive++;
                    }
                }
            }

            snap.BlueRows.Sort(RowOrder);
            snap.RedRows.Sort(RowOrder);
        }

        public static int CompareRows(ScoreboardRow a, ScoreboardRow b)
        {
            int c = b.Score.CompareTo(a.Score);
            if (c != 0) return c;
            c = b.Kills.CompareTo(a.Kills);
            if (c != 0) return c;
            c = a.Deaths.CompareTo(b.Deaths);
            if (c != 0) return c;
            c = b.Alive.CompareTo(a.Alive);
            if (c != 0) return c;
            return string.CompareOrdinal(a.Name, b.Name);
        }

        private static string ModeDisplayName(string mode)
        {
            switch (mode)
            {
                case "war": return Loc.Tr("Chiến trường 50 vs 50");
                case "squad": return Loc.Tr("Đồng đội");
                case "naval": return Loc.Tr("Hải chiến");
                default: return Loc.Tr("Đấu đơn (Solo)");
            }
        }

        private static string RoleTagOf(string cls)
        {
            switch (cls)
            {
                case "assault": return "A";
                case "recon": return "R";
                case "support": return "S";
                case "engineer": return "E";
                default: return "";
            }
        }
    }
}

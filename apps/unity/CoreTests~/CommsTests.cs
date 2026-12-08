// Đối chiếu Core/Comms với (1) vector do scripts/unity/vectors/comms.ts sinh từ TS gốc (sai số 1e-9, số nguyên và chuỗi khớp
// tuyệt đối) và (2) kịch bản kiểm bằng tay từ đọc TS (ghi dòng). System.Text.Json chỉ dùng trong test (Unity không có).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Gadgets;
using TenTides.Core.Protocol;
using TenTides.Core.Tests;

namespace TenTides.Core.Comms.Tests
{
    public class CommsTests
    {
        private const double Tol = 1e-9;

        private static readonly Lazy<JsonElement> Doc = new Lazy<JsonElement>(() => Vectors.Load("comms.json").Clone());

        private static JsonElement Root => Doc.Value;

        private static double D(JsonElement e, string key) => e.GetProperty(key).GetDouble();

        private static bool B(JsonElement e, string key) => e.GetProperty(key).GetBoolean();

        private static string S(JsonElement e, string key) =>
            e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static string SOrEmpty(JsonElement e, string key) => S(e, key) ?? "";

        private static void Near(double expected, double actual, string what) =>
            Assert.That(actual, Is.EqualTo(expected).Within(Tol), what);

        // ---------------------------------------------------------------- dựng trạng thái từ vector

        private static CommsState ReadState(JsonElement st)
        {
            var s = new CommsState { Phase = SOrEmpty(st, "phase"), BattleMode = SOrEmpty(st, "battleMode") };
            foreach (var p in st.GetProperty("players").EnumerateArray())
            {
                s.Players.Add(new CommsPlayer
                {
                    Id = SOrEmpty(p, "id"),
                    Name = SOrEmpty(p, "name"),
                    Team = SOrEmpty(p, "team"),
                    Role = SOrEmpty(p, "role"),
                    Bot = B(p, "bot"),
                    Alive = B(p, "alive"),
                    X = D(p, "x"),
                    Y = D(p, "y"),
                    Z = D(p, "z"),
                    Prone = B(p, "prone"),
                    Crouch = B(p, "crouch"),
                    Vehicle = SOrEmpty(p, "vehicle"),
                });
            }
            foreach (var v in st.GetProperty("vehicles").EnumerateArray())
            {
                s.Vehicles.Add(new CommsVehicle { Id = SOrEmpty(v, "id"), X = D(v, "x"), Y = D(v, "y"), Z = D(v, "z"), Hp = D(v, "hp"), Driver = SOrEmpty(v, "driver"), Team = SOrEmpty(v, "team") });
            }
            foreach (var g in st.GetProperty("ground").EnumerateArray())
            {
                s.GroundItems.Add(new GroundItem { Key = SOrEmpty(g, "key"), ItemId = SOrEmpty(g, "itemId"), X = D(g, "x"), Y = D(g, "y"), Z = D(g, "z") });
            }
            foreach (var f in st.GetProperty("flags").EnumerateArray())
            {
                s.Flags.Add(new FlagPoint { Id = SOrEmpty(f, "id"), X = D(f, "x"), Z = D(f, "z") });
            }
            return s;
        }

        private static CommsState StateAt(int i) => ReadState(Root.GetProperty("states")[i]);

        private static V3 V(JsonElement arr) => new V3(arr[0].GetDouble(), arr[1].GetDouble(), arr[2].GetDouble());

        private static double[] Arr(JsonElement arr) => arr.EnumerateArray().Select(x => x.GetDouble()).ToArray();

        private static string Str(JsonElement e) => e.ValueKind == JsonValueKind.Null ? null : e.GetString();

        /// <summary>Ghi lại gói gửi đi (thay cho clientOf(id).send của server).</summary>
        private sealed class Sink : ICommsSink
        {
            public readonly List<(string To, string Type, object Msg)> Sent = new List<(string, string, object)>();

            public void Deliver(string to, string type, object msg) => Sent.Add((to, type, msg));
        }

        private static void AssertPing(JsonElement expected, PingBroadcast actual, string what)
        {
            if (expected.ValueKind == JsonValueKind.Null)
            {
                Assert.That(actual, Is.Null, what + ": phải bị bỏ");
                return;
            }
            Assert.That(actual, Is.Not.Null, what + ": phải chuyển đi");
            Assert.That(actual.from, Is.EqualTo(S(expected, "from")), what + ".from");
            Assert.That(actual.name, Is.EqualTo(S(expected, "name")), what + ".name");
            Assert.That(actual.kind, Is.EqualTo(S(expected, "kind")), what + ".kind");
            Near(D(expected, "x"), actual.x, what + ".x");
            Near(D(expected, "y"), actual.y, what + ".y");
            Near(D(expected, "z"), actual.z, what + ".z");
            Assert.That(actual.target ?? "", Is.EqualTo(SOrEmpty(expected, "target")), what + ".target");
            Near(D(expected, "ttl"), actual.ttl, what + ".ttl");
            Assert.That(string.IsNullOrEmpty(actual.item) ? null : actual.item, Is.EqualTo(S(expected, "item")), what + ".item");
        }

        private static PingMessage PingFrom(JsonElement m) => new PingMessage
        {
            kind = SOrEmpty(m, "kind"),
            x = D(m, "x"),
            y = D(m, "y"),
            z = D(m, "z"),
            target = S(m, "target"),
            item = S(m, "item"),
        };

        // ---------------------------------------------------------------- 1. vector: luật server

        [Test]
        public void Vectors_ValidatePing_MatchesTs()
        {
            int i = 0;
            foreach (var c in Root.GetProperty("validatePing").EnumerateArray())
            {
                var s = StateAt(c.GetProperty("state").GetInt32());
                double half = D(c, "half");
                var actual = PingRules.Validate(s, SOrEmpty(c, "id"), PingFrom(c.GetProperty("msg")), half);
                AssertPing(c.GetProperty("out"), actual, $"validatePing[{i}]");
                i++;
            }
        }

        [Test]
        public void Vectors_Audience_MatchesTs()
        {
            int i = 0;
            foreach (var c in Root.GetProperty("audience").EnumerateArray())
            {
                var s = StateAt(c.GetProperty("state").GetInt32());
                var got = PingRules.Audience(s, SOrEmpty(c, "id"));
                var want = c.GetProperty("out").EnumerateArray().Select(x => x.GetString()).ToList();
                Assert.That(got, Is.EqualTo(want), $"audience[{i}]");
                i++;
            }
        }

        [Test]
        public void Vectors_ServerOps_MatchTs()
        {
            int i = 0;
            foreach (var c in Root.GetProperty("server").EnumerateArray())
            {
                var s = StateAt(c.GetProperty("state").GetInt32());
                var sink = new Sink();
                var server = new CommsServer(s, sink);
                var ops = c.GetProperty("ops").EnumerateArray().ToList();
                var results = c.GetProperty("results").EnumerateArray().ToList();
                for (int k = 0; k < ops.Count; k++)
                {
                    var op = ops[k];
                    var want = results[k];
                    string what = $"server[{i}].op[{k}]";
                    int before = sink.Sent.Count;
                    string kind = SOrEmpty(op, "op");
                    if (kind == "ping")
                    {
                        var got = server.Ping(SOrEmpty(op, "id"), PingFrom(op.GetProperty("msg")), D(op, "now"));
                        AssertPing(want.GetProperty("out"), got, what);
                    }
                    else if (kind == "radio")
                    {
                        var got = server.Radio(SOrEmpty(op, "id"), SOrEmpty(op, "line"), D(op, "now"), op.TryGetProperty("force", out var f) && f.GetBoolean());
                        AssertRadio(want.GetProperty("out"), got, what);
                    }
                    else
                    {
                        var got = server.Acknowledge(SOrEmpty(op, "team"), D(op, "now"), SOrEmpty(op, "prefer"));
                        AssertRadio(want.GetProperty("out"), got, what);
                    }
                    var sent = want.GetProperty("sent").EnumerateArray().ToList();
                    Assert.That(sink.Sent.Count - before, Is.EqualTo(sent.Count), what + ": số gói gửi");
                    for (int j = 0; j < sent.Count; j++)
                    {
                        var (to, type, msg) = sink.Sent[before + j];
                        Assert.That(to, Is.EqualTo(S(sent[j], "to")), what + ".sent[" + j + "].to");
                        Assert.That(type, Is.EqualTo(S(sent[j], "type")), what + ".sent[" + j + "].type");
                        if (type == ServerMessageNames.Ping) AssertPing(sent[j].GetProperty("msg"), (PingBroadcast)msg, what + ".sent[" + j + "]");
                        else AssertRadio(sent[j].GetProperty("msg"), (RadioBroadcast)msg, what + ".sent[" + j + "]");
                    }
                }
                i++;
            }
        }

        private static void AssertRadio(JsonElement expected, RadioBroadcast actual, string what)
        {
            if (expected.ValueKind == JsonValueKind.Null)
            {
                Assert.That(actual, Is.Null, what + ": bộ đàm phải bị bỏ");
                return;
            }
            Assert.That(actual, Is.Not.Null, what + ": bộ đàm phải chuyển đi");
            Assert.That(actual.from, Is.EqualTo(S(expected, "from")), what + ".from");
            Assert.That(actual.name, Is.EqualTo(S(expected, "name")), what + ".name");
            Assert.That(actual.line, Is.EqualTo(S(expected, "line")), what + ".line");
            Assert.That(actual.flag ?? "", Is.EqualTo(SOrEmpty(expected, "flag")), what + ".flag");
        }

        // ---------------------------------------------------------------- 2. vector: vòng chọn, chữ, bảng dấu

        [Test]
        public void Vectors_WheelSlice_MatchesTs()
        {
            int i = 0;
            foreach (var c in Root.GetProperty("wheelSlice").EnumerateArray())
            {
                int got = PingRules.WheelSlice(D(c, "dx"), D(c, "dy"), c.GetProperty("n").GetInt32(), D(c, "dead"));
                Assert.That(got, Is.EqualTo(c.GetProperty("out").GetInt32()), $"wheelSlice[{i}]");
                i++;
            }
        }

        [Test]
        public void Vectors_RadioText_MatchesTs()
        {
            int i = 0;
            foreach (var c in Root.GetProperty("radioText").EnumerateArray())
            {
                var m = c.GetProperty("m");
                var msg = new RadioBroadcast { from = SOrEmpty(m, "from"), name = SOrEmpty(m, "name"), line = SOrEmpty(m, "line"), flag = SOrEmpty(m, "flag") };
                Assert.That(RadioRules.Text(msg), Is.EqualTo(SOrEmpty(c, "out")), $"radioText[{i}]");
                i++;
            }
        }

        [Test]
        public void Vectors_EnemyAlong_MatchesTs()
        {
            int i = 0;
            foreach (var c in Root.GetProperty("enemyAlong").EnumerateArray())
            {
                var s = StateAt(c.GetProperty("state").GetInt32());
                string got = Targeting.EnemyAlong(s, SOrEmpty(c, "me"), V(c.GetProperty("o")), V(c.GetProperty("d")), D(c, "maxT"));
                Assert.That(got, Is.EqualTo(SOrEmpty(c, "out")), $"enemyAlong[{i}]");
                i++;
            }
        }

        [Test]
        public void Vectors_LootAlong_MatchesTs()
        {
            int i = 0;
            foreach (var c in Root.GetProperty("lootAlong").EnumerateArray())
            {
                var s = StateAt(c.GetProperty("state").GetInt32());
                string got = Targeting.LootAlong(s, V(c.GetProperty("o")), V(c.GetProperty("d")), D(c, "maxT"));
                Assert.That(got, Is.EqualTo(SOrEmpty(c, "out")), $"lootAlong[{i}]");
                i++;
            }
        }

        [Test]
        public void Vectors_EmptyTankAlong_MatchesTs()
        {
            int i = 0;
            foreach (var c in Root.GetProperty("emptyTankAlong").EnumerateArray())
            {
                var s = StateAt(c.GetProperty("state").GetInt32());
                string got = Targeting.EmptyTankAlong(s, SOrEmpty(c, "team"), V(c.GetProperty("o")), V(c.GetProperty("d")), D(c, "maxT"));
                Assert.That(got, Is.EqualTo(SOrEmpty(c, "out")), $"emptyTankAlong[{i}]");
                i++;
            }
        }

        [Test]
        public void Vectors_PingText_MatchesTs()
        {
            var labels = Root.GetProperty("tables").GetProperty("itemLabels");
            Func<string, string> lootLabel = id => labels.GetProperty(id).GetString();
            int i = 0;
            foreach (var c in Root.GetProperty("pingText").EnumerateArray())
            {
                string got = PingRules.PingText(SOrEmpty(c, "kind"), SOrEmpty(c, "item"), lootLabel);
                Assert.That(got, Is.EqualTo(SOrEmpty(c, "out")), $"pingText[{i}]");
                i++;
            }
        }

        [Test]
        public void Vectors_PingBoard_MatchesTs()
        {
            int i = 0;
            foreach (var c in Root.GetProperty("board").EnumerateArray())
            {
                var board = new PingBoard();
                int n = 0;
                foreach (var op in c.GetProperty("ops").EnumerateArray())
                {
                    string what = $"board[{i}].op[{n}]";
                    if (SOrEmpty(op, "op") == "add")
                    {
                        var b = op.GetProperty("b");
                        var msg = new PingBroadcast
                        {
                            from = SOrEmpty(b, "from"),
                            name = SOrEmpty(b, "name"),
                            kind = SOrEmpty(b, "kind"),
                            x = D(b, "x"),
                            y = D(b, "y"),
                            z = D(b, "z"),
                            target = SOrEmpty(b, "target"),
                            ttl = D(b, "ttl"),
                            item = S(b, "item") ?? "",
                        };
                        board.Add(msg, SOrEmpty(op, "me"), D(op, "now"));
                    }
                    else
                    {
                        var snap = new Dictionary<string, BodyAt>();
                        foreach (var kv in op.GetProperty("bodies").EnumerateObject())
                            snap[kv.Name] = new BodyAt { X = D(kv.Value, "x"), Y = D(kv.Value, "y"), Z = D(kv.Value, "z"), Alive = B(kv.Value, "alive") };
                        board.Update(D(op, "now"), id => snap.TryGetValue(id, out var b) ? b : null);
                    }
                    var want = op.GetProperty("pings").EnumerateArray().ToList();
                    Assert.That(board.Pings.Count, Is.EqualTo(want.Count), what + ": số dấu");
                    for (int k = 0; k < want.Count; k++)
                    {
                        var w = want[k];
                        var g = board.Pings[k];
                        Assert.That(g.Key, Is.EqualTo(w.GetProperty("key").GetInt32()), what + ".key");
                        Assert.That(g.From, Is.EqualTo(SOrEmpty(w, "from")), what + ".from");
                        Assert.That(g.Name, Is.EqualTo(SOrEmpty(w, "name")), what + ".name");
                        Assert.That(g.Kind, Is.EqualTo(SOrEmpty(w, "kind")), what + ".kind");
                        Near(D(w, "x"), g.X, what + ".x");
                        Near(D(w, "y"), g.Y, what + ".y");
                        Near(D(w, "z"), g.Z, what + ".z");
                        Assert.That(g.Target, Is.EqualTo(SOrEmpty(w, "target")), what + ".target");
                        Near(D(w, "until"), g.Until, what + ".until");
                        Assert.That(g.Mine, Is.EqualTo(B(w, "mine")), what + ".mine");
                        Assert.That(g.Item, Is.EqualTo(SOrEmpty(w, "item")), what + ".item");
                    }
                    n++;
                }
                i++;
            }
        }

        [Test]
        public void Vectors_RadioFeed_MatchesTs()
        {
            int i = 0;
            foreach (var c in Root.GetProperty("feed").EnumerateArray())
            {
                var feed = new RadioFeed();
                int n = 0;
                foreach (var op in c.GetProperty("ops").EnumerateArray())
                {
                    if (SOrEmpty(op, "op") == "push")
                    {
                        var m = op.GetProperty("m");
                        feed.Push(new RadioBroadcast { from = SOrEmpty(m, "from"), name = SOrEmpty(m, "name"), line = SOrEmpty(m, "line"), flag = SOrEmpty(m, "flag") }, SOrEmpty(op, "me"), D(op, "now"));
                    }
                    else feed.Prune(D(op, "now"), D(op, "ms"));
                    var want = op.GetProperty("feed").EnumerateArray().ToList();
                    string what = $"feed[{i}].op[{n}]";
                    Assert.That(feed.Entries.Count, Is.EqualTo(want.Count), what + ": số dòng");
                    for (int k = 0; k < want.Count; k++)
                    {
                        var e = feed.Entries[k];
                        Assert.That(e.Key, Is.EqualTo(want[k].GetProperty("key").GetInt32()), what + ".key");
                        Near(D(want[k], "at"), e.At, what + ".at");
                        Assert.That(e.Name, Is.EqualTo(SOrEmpty(want[k], "name")), what + ".name");
                        Assert.That(e.Text, Is.EqualTo(SOrEmpty(want[k], "text")), what + ".text");
                        Assert.That(e.Mine, Is.EqualTo(B(want[k], "mine")), what + ".mine");
                    }
                    n++;
                }
                i++;
            }
        }

        [Test]
        public void Vectors_SquadSlots_MatchTs()
        {
            int i = 0;
            foreach (var c in Root.GetProperty("squadSlots").EnumerateArray())
            {
                var mates = c.GetProperty("mates").EnumerateArray().Select(m => (SOrEmpty(m, "id"), SOrEmpty(m, "role"))).ToList();
                var got = Squad.Slots(mates);
                var want = c.GetProperty("out").EnumerateArray().Select(Str).ToArray();
                Assert.That(got, Is.EqualTo(want), $"squadSlots[{i}]");
                i++;
            }
        }

        // ---------------------------------------------------------------- 3. vector: bộ đệm killcam

        /// <summary>Người mẫu, đúng công thức của scripts/unity/vectors/comms.ts (replayPlayer): số dyadic nên float32 khớp.</summary>
        private static ReplayPlayer ReplayPlayerAt(int k, int i)
        {
            bool alive = !(k == 2 && i >= 300 && i < 340);
            string vehicle = k == 1 && i % 50 < 10 ? "v1" : "";
            string[] actives = { "primary1", "primary2", "pistol", "frag", "" };
            return new ReplayPlayer
            {
                Id = "p" + k,
                X = k * 16 + (i % 40) / 4.0,
                Y = k * 0.5,
                Z = (i % 17) / 2.0 - k,
                RotY = ((i % 8) - 4) / 8.0,
                AimPitch = ((i % 5) - 2) / 16.0,
                Lean = ((i % 3) - 1) / 2.0,
                Crouching = i % 4 == 1,
                Prone = i % 6 == 2,
                Aiming = i % 2 == 0,
                Moving = i % 3 == 0,
                Shots = Math.Floor(i / 2.0),
                Alive = alive && vehicle == "",
                Vehicle = vehicle,
                KitActive = actives[(i + k) % 5],
                Primary1 = "m416",
                Primary2 = k == 1 ? "akm" : "",
                Pistol = "p1911",
                Outfit = k == 0 ? "ghillie" : "woodland",
                Color = k == 0 ? "#ff0000" : k == 1 ? "#00ff00" : "#0000ff",
            };
        }

        private static KillcamBuffer RecordReplay()
        {
            var buf = new KillcamBuffer();
            const int samples = 500;
            for (int i = 0; i < samples; i++)
            {
                double t = i * 0.05;
                var players = new List<ReplayPlayer> { ReplayPlayerAt(0, i), ReplayPlayerAt(1, i), ReplayPlayerAt(2, i) };
                buf.Record(t, players);
                buf.Record(t + 0.02, players);
                if (i % 7 == 0)
                {
                    string id = "p" + (i % 3);
                    var o = new double[] { i * 0.25, 1.5, -i * 0.125 };
                    var e = i % 2 == 0 ? new[] { new double[] { i * 0.25 + 40, 1, -i * 0.125 } } : new double[0][];
                    buf.RecordShot(id, "m416", o, e, i % 2 == 1, t + 0.01);
                }
            }
            return buf;
        }

        [Test]
        public void Vectors_KillcamReplay_MatchTs()
        {
            var buf = RecordReplay();
            int i = 0;
            foreach (var q in Root.GetProperty("replay").GetProperty("queries").EnumerateArray())
            {
                string id = SOrEmpty(q, "id");
                double t = D(q, "t");
                string what = $"replay.query[{i}] ({t}, {id})";
                Near(D(q, "oldest"), buf.OldestTime(), what + ".oldest");
                Assert.That(buf.HasTrack(id), Is.EqualTo(B(q, "hasTrack")), what + ".hasTrack");
                var look = buf.TrackLook(id);
                var wantLook = q.GetProperty("look");
                Assert.That(look.Weapon, Is.EqualTo(SOrEmpty(wantLook, "weapon")), what + ".weapon");
                Assert.That(look.Outfit, Is.EqualTo(SOrEmpty(wantLook, "outfit")), what + ".outfit");
                Assert.That(look.Color, Is.EqualTo(SOrEmpty(wantLook, "color")), what + ".color");

                buf.Active = true;
                buf.Seek(t);
                var pose = buf.ReplayPose(id);
                var wantPose = q.GetProperty("pose");
                buf.Active = false;
                if (wantPose.ValueKind == JsonValueKind.Null)
                {
                    Assert.That(pose, Is.Null, what + ": không có tư thế");
                }
                else
                {
                    Assert.That(pose, Is.Not.Null, what + ": phải có tư thế");
                    Near(D(wantPose, "x"), pose.X, what + ".x");
                    Near(D(wantPose, "y"), pose.Y, what + ".y");
                    Near(D(wantPose, "z"), pose.Z, what + ".z");
                    Near(D(wantPose, "rotY"), pose.RotY, what + ".rotY");
                    Near(D(wantPose, "aimPitch"), pose.AimPitch, what + ".aimPitch");
                    Near(D(wantPose, "lean"), pose.Lean, what + ".lean");
                    Near(D(wantPose, "shots"), pose.Shots, what + ".shots");
                    Assert.That(pose.Crouching, Is.EqualTo(B(wantPose, "crouching")), what + ".crouching");
                    Assert.That(pose.Prone, Is.EqualTo(B(wantPose, "prone")), what + ".prone");
                    Assert.That(pose.Aiming, Is.EqualTo(B(wantPose, "aiming")), what + ".aiming");
                    Assert.That(pose.Moving, Is.EqualTo(B(wantPose, "moving")), what + ".moving");
                    Assert.That(pose.Alive, Is.EqualTo(B(wantPose, "alive")), what + ".alive");
                }
                i++;
            }

            int w = 0;
            foreach (var win in Root.GetProperty("replay").GetProperty("shots").EnumerateArray())
            {
                var got = buf.ShotsBetween(D(win, "from"), D(win, "to")).Select(s => (s.Id, s.T)).ToList();
                var want = win.GetProperty("ids").EnumerateArray().Select(x => x.GetString()).ToList();
                Assert.That(got.Count, Is.EqualTo(want.Count), $"replay.shots[{w}] số phát");
                for (int k = 0; k < want.Count; k++)
                {
                    int at = want[k].LastIndexOf('@');
                    Assert.That(got[k].Id, Is.EqualTo(want[k].Substring(0, at)), $"replay.shots[{w}][{k}].id");
                    Near(double.Parse(want[k].Substring(at + 1), CultureInfo.InvariantCulture), got[k].T, $"replay.shots[{w}][{k}].t");
                }
                w++;
            }
        }

        // ---------------------------------------------------------------- 4. vector: chat và đầu vào

        [Test]
        public void Vectors_Chat_MatchZod()
        {
            int i = 0;
            foreach (var c in Root.GetProperty("chat").EnumerateArray())
            {
                string text = SOrEmpty(c, "text");
                bool ok = B(c, "ok");
                Assert.That(ChatRules.IsValid(text), Is.EqualTo(ok), $"chat[{i}] hợp lệ");
                if (ok) Assert.That(ChatRules.Trimmed(text), Is.EqualTo(SOrEmpty(c, "trimmed")), $"chat[{i}] trimmed");
                i++;
            }
        }

        [Test]
        public void Vectors_Intake_MatchZod()
        {
            int checkedCount = 0;
            int skipped = 0;
            foreach (var c in Root.GetProperty("intake").EnumerateArray())
            {
                string kind = SOrEmpty(c, "kind");
                var msg = c.GetProperty("msg");
                bool ok = B(c, "ok");
                if (kind == "ping")
                {
                    // x, y, z là số thực bắt buộc trong C#: đầu vào sai kiểu (chuỗi) hay thiếu trường thì không biểu diễn được,
                    // lớp giải mã đã loại từ trước. Chỉ so các ca có đủ số.
                    if (!HasNumbers(msg, "x", "y", "z")) { skipped++; continue; }
                    Assert.That(MessageValidator.Validate(PingFrom(msg)) == null, Is.EqualTo(ok), "intake ping " + msg.GetRawText());
                }
                else
                {
                    if (msg.TryGetProperty("line", out var line) && line.ValueKind != JsonValueKind.String && line.ValueKind != JsonValueKind.Null) { skipped++; continue; }
                    var rm = new RadioMessage { line = S(msg, "line") };
                    Assert.That(MessageValidator.Validate(rm) == null, Is.EqualTo(ok), "intake radio " + msg.GetRawText());
                }
                checkedCount++;
            }
            Assert.That(checkedCount, Is.GreaterThan(10));
            TestContext.WriteLine($"intake: so {checkedCount} ca, bỏ {skipped} ca (sai kiểu / thiếu trường)");
        }

        private static bool HasNumbers(JsonElement e, params string[] keys)
        {
            foreach (var k in keys)
            {
                if (!e.TryGetProperty(k, out var v) || v.ValueKind != JsonValueKind.Number) return false;
            }
            return true;
        }

        // ---------------------------------------------------------------- 5. kịch bản (tính tay từ TS)

        [Test]
        public void Scenario_PingCooldownAndBurst_Enforced()
        {
            // comms.ts 102–114: nhịp 500 ms (protocol 1154) và 5 dấu trong 5 s (comms.ts 26).
            var s = Squad4();
            var sink = new Sink();
            var server = new CommsServer(s, sink);
            var m = new PingMessage { kind = "danger", x = 105, y = 0, z = 0 };
            Assert.That(server.Ping("h0", m, 10_000), Is.Not.Null);
            Assert.That(server.Ping("h0", m, 10_200), Is.Null, "cách 200 ms < 500 ms");
            Assert.That(server.Ping("h0", m, 10_600), Is.Not.Null, "cách 600 ms");
            // Năm dấu trong 5 s (0, 600, 1200, 1800, 2400 sau mốc 10 000): dấu thứ sáu bị chặn.
            var server2 = new CommsServer(Squad4(), new Sink());
            for (int k = 0; k < 5; k++) Assert.That(server2.Ping("h0", m, 20_000 + k * 600), Is.Not.Null, "dấu " + k);
            Assert.That(server2.Ping("h0", m, 23_000), Is.Null, "dấu thứ sáu trong 5 s");
            Assert.That(server2.Ping("h0", m, 25_100), Is.Not.Null, "dấu cũ đã hết hạn khỏi cửa sổ 5 s");
        }

        [Test]
        public void Scenario_InvalidPing_RejectedLikeServer()
        {
            var s = Squad4();
            var sink = new Sink();
            var server = new CommsServer(s, sink);
            // Kind ngoài danh sách gửi được (zod): bỏ, không tốn nhịp.
            Assert.That(server.Ping("h0", new PingMessage { kind = "spotted", x = 1, y = 0, z = 0 }, 1000), Is.Null);
            Assert.That(server.Ping("h0", new PingMessage { kind = "spot", x = 1, y = 0, z = 0 }, 1000), Is.Not.Null, "bỏ rồi vẫn nhận dấu kế tiếp cùng lúc");
            // Quá xa (comms.ts 45, 450 m), ngoài bản đồ (44), đang chuẩn bị không đánh (phase), người gửi đã gục.
            Assert.That(server.Ping("h0", new PingMessage { kind = "spot", x = 500, y = 0, z = 0 }, 5000), Is.Null, "quá 450 m");
            Assert.That(server.Ping("h0", new PingMessage { kind = "spot", x = 999, y = 0, z = 0 }, 6000), Is.Null, "ngoài bản đồ");
            s.Phase = "ended";
            Assert.That(server.Ping("h0", new PingMessage { kind = "spot", x = 1, y = 0, z = 0 }, 7000), Is.Null, "trận đã kết thúc");
            s.Phase = "battle";
            s.Player("h0").Alive = false;
            Assert.That(server.Ping("h0", new PingMessage { kind = "spot", x = 1, y = 0, z = 0 }, 8000), Is.Null, "người gửi đã gục");
            // Đối chiếu: dấu bị bỏ không có gói nào được gửi.
            Assert.That(sink.Sent.Count, Is.EqualTo(1), "chỉ dấu hợp lệ duy nhất được gửi (tới 1 người trong đội là h0)");
        }

        [Test]
        public void Scenario_RadioPhrases_MapOneToOne()
        {
            // protocol RADIO_LINES (8) ↔ client RADIO_WHEEL (8) ↔ RADIO_TEXT (8) ↔ schema zod (validator sinh).
            var lines = CommsRules.RadioLines.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var wheel = CommsRules.RadioWheel.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var text = CommsRules.RadioText.Keys.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            Assert.That(wheel, Is.EqualTo(lines), "vòng khẩu lệnh đủ đúng 8 câu");
            Assert.That(text, Is.EqualTo(lines), "chữ có đủ đúng 8 câu");
            Assert.That(CommsRules.RadioWheel.Length, Is.EqualTo(8));
            var protocolLines = RadioMessage.LineValues.All.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            Assert.That(lines, Is.EqualTo(protocolLines), "khớp schema RadioMessage");
            foreach (var line in CommsRules.RadioLines)
            {
                Assert.That(MessageValidator.Validate(new RadioMessage { line = line }), Is.Null, line);
            }
            // Chữ khớp bảng TS đã xuất (tables.radioText).
            var tsText = Root.GetProperty("tables").GetProperty("radioText");
            foreach (var kv in tsText.EnumerateObject())
                Assert.That(CommsRules.RadioText[kv.Name], Is.EqualTo(kv.Value.GetString()), "chữ " + kv.Name);
        }

        [Test]
        public void Scenario_SpectatorCyclesOnlyAliveTeammates()
        {
            // Spectator.tsx 50–59: đội mình còn người sống thì chỉ xem đội; đội hết người thì xem tất cả người còn sống.
            var players = new List<CommsPlayer>
            {
                Pl("me", "A", alive: false),
                Pl("m1", "A", alive: true),
                Pl("m2", "A", alive: false),
                Pl("m3", "A", alive: true),
                Pl("e1", "B", alive: true),
                Pl("e2", "B", alive: true),
            };
            Assert.That(Spectate.Cycle(players, "me", "", 1), Is.EqualTo("m1"), "vào đầu danh sách");
            Assert.That(Spectate.Cycle(players, "me", "m1", 1), Is.EqualTo("m3"), "kế tiếp bỏ người đã gục và địch");
            Assert.That(Spectate.Cycle(players, "me", "m3", 1), Is.EqualTo("m1"), "vòng lại");
            Assert.That(Spectate.Cycle(players, "me", "m1", -1), Is.EqualTo("m3"), "lùi có vòng");
            // Không bao giờ ra địch khi còn đồng đội sống.
            var seen = new HashSet<string>();
            string cur = "";
            for (int k = 0; k < 6; k++)
            {
                cur = Spectate.Cycle(players, "me", cur, 1);
                seen.Add(cur);
            }
            CollectionAssert.AreEquivalent(new[] { "m1", "m3" }, seen);
            // Đội hết người sống: xem tất cả người còn sống (địch).
            players[1].Alive = false;
            players[3].Alive = false;
            Assert.That(Spectate.Cycle(players, "me", "", 1), Is.EqualTo("e1"));
            Assert.That(Spectate.Cycle(players, "me", "e1", 1), Is.EqualTo("e2"), "xem tất cả người còn sống khi đội hết người");
            players.ForEach(p => p.Alive = false);
            Assert.That(Spectate.Cycle(players, "me", "", 1), Is.Null, "không còn ai để xem");
        }

        [Test]
        public void Scenario_KillcamBuffer_CoversServerDeathDelay()
        {
            // Killcam.tsx 16–22 (5 s trước, 0,6 s sau, 0,8 s chờ feed) và lagComp.ts 16 (tua lại tối đa 0,6 s). Server không
            // có hằng số "death delay" riêng: độ trễ phát hiện gục = tua lag comp + chờ feed = 1,4 s. Băng 16 s (replay.ts 10–12)
            // phải chứa 5 + 0,6 + 1,4 = 7 s.
            Assert.That(KillcamBuffer.Span, Is.EqualTo(16).Within(Tol));
            double deathDelay = CommsRules.LagMaxRewind + KillcamRules.FeedWait;
            Assert.That(KillcamRules.BufferCovers(deathDelay), Is.True);
            Assert.That(KillcamRules.BufferCovers(12), Is.False, "độ trễ 12 s thì băng 16 s không đủ 5 s trước lúc gục");

            var buf = RecordReplay();
            // Gục lúc t = 20 s, client thấy dòng feed sau deathDelay: mở khung lùi đúng 5 s từ lúc thấy.
            double now = 20 + deathDelay;
            var win = KillcamRules.Start(now, buf.OldestTime(), killerPresent: true, killerTracked: buf.HasTrack("p1"));
            Assert.That(win, Is.Not.Null, "phải mở được khung");
            Assert.That(win.Duration, Is.EqualTo(KillcamRules.Before + KillcamRules.After).Within(Tol), "5 s trước lúc thấy cộng 0,6 s sau");
            Assert.That(win.T0, Is.GreaterThanOrEqualTo(buf.OldestTime()), "điểm đầu nằm trong băng");
            Assert.That(KillcamRules.Start(now, buf.OldestTime(), killerPresent: false, killerTracked: true), Is.Null, "kẻ hạ không còn trong phòng");
            // Băng 4 s (vừa vào phòng) vẫn mở nhưng ngắn; dưới 1 s thì thôi (Killcam.tsx 20, 74–75).
            Assert.That(KillcamRules.Start(0.5, 0.0, true, true), Is.Null);
        }

        [Test]
        public void Scenario_KillcamKillerView()
        {
            // Killcam.tsx 125–146: mắt kẻ hạ theo tư thế; camera lùi 0,75 m, lệch phải 0,38 m, cao hơn mắt 0,12 m; nhìn 30 m
            // theo hướng ngắm; đuổi bằng min(1, dt·14).
            Assert.That(KillcamView.EyeHeight(prone: true, crouching: false), Is.EqualTo(0.45));
            Assert.That(KillcamView.EyeHeight(prone: false, crouching: true), Is.EqualTo(1.2));
            Assert.That(KillcamView.EyeHeight(prone: false, crouching: false), Is.EqualTo(1.62));
            // rotY = 0 (nhìn về +z): x − sin0·0,75 − cos0·0,38 = x − 0,38; z − cos0·0,75 + sin0·0,38 = z − 0,75.
            var cam = KillcamView.CameraWant(10, 0, 20, 0, 1.62);
            Assert.That(cam.X, Is.EqualTo(10 - 0.38).Within(Tol));
            Assert.That(cam.Y, Is.EqualTo(1.62 + 0.12).Within(Tol));
            Assert.That(cam.Z, Is.EqualTo(20 - 0.75).Within(Tol));
            var look = KillcamView.LookWant(10, 0, 20, 0, 0, 1.62);
            Assert.That(look.X, Is.EqualTo(10).Within(Tol));
            Assert.That(look.Y, Is.EqualTo(1.62).Within(Tol));
            Assert.That(look.Z, Is.EqualTo(20 + 30).Within(Tol));
            // Đuổi: dt 0,05 → a = 0,7; dt 1 → a = 1 (đặt thẳng).
            var moved = KillcamView.Smooth(new V3(0, 0, 0), new V3(10, 0, 0), 0.05);
            Assert.That(moved.X, Is.EqualTo(7).Within(Tol));
            Assert.That(KillcamView.Smooth(new V3(0, 0, 0), new V3(10, 0, 0), 1).X, Is.EqualTo(10).Within(Tol));
            // Con trỏ vệt đạn: min(rt, now − 0,05), không lùi lại (Killcam.tsx 107–114).
            Assert.That(KillcamView.ShotCursorEnd(rt: 4, now: 10), Is.EqualTo(4).Within(Tol));
            Assert.That(KillcamView.ShotCursorEnd(rt: 9.99, now: 10), Is.EqualTo(9.95).Within(1e-9));
            Assert.That(KillcamView.ShotCursorNext(lastShot: 6, rt: 4, now: 10), Is.EqualTo(6).Within(Tol), "không lùi con trỏ");
        }

        [Test]
        public void Scenario_KillcamStop_Rules()
        {
            // Killcam.tsx 101–103: dừng khi sống lại, hết trận, bỏ qua, hết khung, kẻ hạ biến mất.
            Assert.That(KillcamRules.ShouldStop(alive: true, fighting: true, skipRequested: false, rt: 1, tEnd: 9, killerPresent: true), Is.True);
            Assert.That(KillcamRules.ShouldStop(alive: false, fighting: false, skipRequested: false, rt: 1, tEnd: 9, killerPresent: true), Is.True);
            Assert.That(KillcamRules.ShouldStop(alive: false, fighting: true, skipRequested: true, rt: 1, tEnd: 9, killerPresent: true), Is.True);
            Assert.That(KillcamRules.ShouldStop(alive: false, fighting: true, skipRequested: false, rt: 9, tEnd: 9, killerPresent: true), Is.True);
            Assert.That(KillcamRules.ShouldStop(alive: false, fighting: true, skipRequested: false, rt: 1, tEnd: 9, killerPresent: false), Is.True);
            Assert.That(KillcamRules.ShouldStop(alive: false, fighting: true, skipRequested: false, rt: 1, tEnd: 9, killerPresent: true), Is.False);
            Assert.That(KillcamRules.FeedWaitExpired(10.5, 10.0), Is.False, "mới chờ 0,5 s");
            Assert.That(KillcamRules.FeedWaitExpired(10.9, 9.0), Is.True);
        }

        [Test]
        public void Scenario_SquadLeaderAndPossess()
        {
            // bots.ts 668: người chơi trước, rồi máy đội trưởng, máy thường, xe tăng; số hiệu nhỏ hơn thắng.
            var s = new CommsState { Phase = "battle", BattleMode = "squad" };
            s.Players.Add(Pl("h0", "h0", alive: true));
            s.Players.Add(Pl("bot2", "h0", alive: true, bot: true, role: "rifle"));
            s.Players.Add(Pl("bot1", "h0", alive: true, bot: true, role: "leader"));
            s.Players.Add(Pl("bot9", "h0", alive: true, bot: true, role: "rifle", vehicle: "v1"));
            Assert.That(Squad.Leaders(s)["h0"], Is.EqualTo("h0"), "người chơi luôn làm đội trưởng");
            s.Player("h0").Alive = false;
            Assert.That(Squad.Leaders(s)["h0"], Is.EqualTo("bot1"), "đội trưởng máy khi không còn người chơi");
            s.Player("bot1").Alive = false;
            Assert.That(Squad.Leaders(s)["h0"], Is.EqualTo("bot2"), "máy thường số nhỏ nhất, xe tăng xếp sau");

            // BattleRoom.ts 968–972: đã gục, máy cùng đội còn sống, đang đánh, không phải chiến trường.
            var me = s.Player("h0");
            var mate = s.Player("bot2");
            Assert.That(Squad.CanPossess(me, mate, fighting: true, battleMode: "squad"), Is.True);
            Assert.That(Squad.CanPossess(me, mate, fighting: false, battleMode: "squad"), Is.False, "không đang đánh");
            Assert.That(Squad.CanPossess(me, mate, fighting: true, battleMode: "war"), Is.False, "chiến trường không nhập máy");
            mate.Alive = false;
            Assert.That(Squad.CanPossess(me, mate, fighting: true, battleMode: "squad"), Is.False, "máy đã gục");
        }

        [Test]
        public void Scenario_SquadBuildAndBotTotal()
        {
            // bots.ts 393–411: mỗi người 5 máy vai 1–5; còn lại chia đội máy 6 người (đội trưởng là máy đầu).
            var plan = Squad.PlanBots(new List<string> { "h0", "h1" }, total: 16, perHuman: 5);
            Assert.That(plan.Count, Is.EqualTo(16));
            Assert.That(plan.Where(b => b.Team == "h0").Select(b => b.Role).ToArray(), Is.EqualTo(new[] { "rifle", "sniper", "tanker", "support", "antitank" }));
            var ai = plan.Where(b => b.Team == "ai1").ToList();
            Assert.That(ai.Count, Is.EqualTo(6), "đội máy 6 người");
            Assert.That(ai[0].Role, Is.EqualTo("leader"));
            Assert.That(ai[1].Role, Is.EqualTo("rifle"));
            Assert.That(plan.Select(b => b.Id).Distinct().Count(), Is.EqualTo(16));
            // BattleRoom.ts 828: ít nhất 5 máy mỗi người, trần 100.
            Assert.That(Squad.BotTotal(bots: 3, humans: 2), Is.EqualTo(10));
            Assert.That(Squad.BotTotal(bots: 50, humans: 2), Is.EqualTo(50));
            Assert.That(Squad.BotTotal(bots: 500, humans: 2), Is.EqualTo(100));
        }

        [Test]
        public void Scenario_FreeCamStaysInsideBounds()
        {
            // Spectator.tsx 94–111: giới hạn ±half, trên đất 1,2 m, dưới trần 160 m; Shift nhanh ×3; dt tối đa 0,1 s.
            Func<double, double, double> flat = (x, z) => 0;
            var (p1, _) = Spectate.FreeCamStep(new V3(239.9, 10, 0), 0, 0, fwd: false, back: false, right: true, left: false, shift: false, dt: 1, half: 240, heightAt: flat);
            Assert.That(p1.X, Is.LessThanOrEqualTo(240 + Tol), "không ra khỏi bản đồ");
            var (p2, _) = Spectate.FreeCamStep(new V3(0, 159.9, 0), 0, -1, fwd: true, back: false, right: false, left: false, shift: false, dt: 1, half: 240, heightAt: flat);
            Assert.That(p2.Y, Is.LessThanOrEqualTo(Spectate.FlyTop + Tol), "trần 160 m");
            var (p3, _) = Spectate.FreeCamStep(new V3(0, 0, 0), 0, 0, fwd: false, back: false, right: false, left: false, shift: false, dt: 0.5, half: 240, heightAt: (x, z) => 5);
            Assert.That(p3.Y, Is.EqualTo(5 + 1.2).Within(Tol), "đứng trên đất 1,2 m");
            var (fast, _) = Spectate.FreeCamStep(new V3(0, 50, 0), 0, 0, fwd: false, back: false, right: true, left: false, shift: true, dt: 0.05, half: 240, heightAt: flat);
            var (slow, _) = Spectate.FreeCamStep(new V3(0, 50, 0), 0, 0, fwd: false, back: false, right: true, left: false, shift: false, dt: 0.05, half: 240, heightAt: flat);
            Assert.That(fast.X / slow.X, Is.EqualTo(3).Within(1e-9), "Shift nhanh gấp ba");
        }

        [Test]
        public void Scenario_WatchingRules()
        {
            // Spectator.tsx 62–66: chỉ khi đã gục, không phải chiến trường / hải chiến, trận đang đánh.
            Assert.That(Spectate.Watching(true, false, "squad", "battle"), Is.True);
            Assert.That(Spectate.Watching(true, false, "solo", "prep"), Is.True);
            Assert.That(Spectate.Watching(true, false, "war", "battle"), Is.False);
            Assert.That(Spectate.Watching(true, false, "naval", "battle"), Is.False);
            Assert.That(Spectate.Watching(true, true, "squad", "battle"), Is.False, "còn sống");
            Assert.That(Spectate.Watching(true, false, "squad", "ended"), Is.False);
        }

        [Test]
        public void Scenario_ChatRouteAndRate()
        {
            // IslandRoom.ts 777–785 và 398; BattleRoom.ts 629: sảnh cả phòng, đêm ngoài trại thì không ai nghe.
            var all = new List<string> { "a", "b", "c" };
            var players = new List<(string Id, bool Alive)> { ("a", true), ("b", true), ("c", false) };
            var camp = new List<string> { "a", "b" };
            var lobby = ChatRules.Route("lobby", "a", players, camp, all);
            Assert.That(lobby.Channel, Is.EqualTo("room"));
            Assert.That(lobby.To, Is.EqualTo(all));
            var ghost = ChatRules.Route("day", "c", players, camp, all);
            Assert.That(ghost.Channel, Is.EqualTo("ghost"));
            Assert.That(ghost.To, Is.EqualTo(new[] { "c" }));
            Assert.That(ChatRules.Route("day", "a", players, camp, all), Is.Null, "ban ngày, còn sống: không ai nghe");
            var night = ChatRules.Route("night", "a", players, camp, all);
            Assert.That(night.Channel, Is.EqualTo("camp"));
            Assert.That(night.To, Is.EqualTo(new[] { "a", "b", "c" }), "trại và hồn ma");
            Assert.That(ChatRules.Route("night", "c", players, camp, all).Channel, Is.EqualTo("ghost"));
            Assert.That(ChatRules.RateOk(1000, 0), Is.True);
            Assert.That(ChatRules.RateOk(1500, 1000), Is.False, "500 ms < 700 ms");
            Assert.That(ChatRules.RateOk(1700, 1000), Is.True, "đủ 700 ms");
        }

        [Test]
        public void Scenario_RadioWheelKeepsPickInDeadZone_PingWheelDoesNot()
        {
            // CommsHud.tsx 68–73 giữ ô cũ trong vùng chết; CommsWorld.tsx 72 (wheelSlice) trả −1.
            Assert.That(RadioRules.WheelPick(0, -200, 0), Is.EqualTo(0), "trên cùng là ô 0");
            Assert.That(RadioRules.WheelPick(0, 0, 3), Is.EqualTo(3), "vùng chết giữ ô cũ");
            Assert.That(PingRules.WheelSlice(0, 0, 6, 24), Is.EqualTo(-1), "vòng dấu: vùng chết là −1");
            var (cx, cy) = RadioRules.ClampLook(300, 400);
            Assert.That(Math.Sqrt(cx * cx + cy * cy), Is.EqualTo(CommsRules.LookClamp).Within(1e-9));
        }

        [Test]
        public void Scenario_ProbeAndMarkerScreen()
        {
            // CommsWorld.tsx 90–117: tia từ camera; trúng địch trong tầm (t + 1,5) thì dấu địch; không trúng thì 150 m hoặc
            // điểm đất. Camera ở (0, 2, 0) nhìn về +z, địch đứng ở (0, 1, 20) có tâm y = 2 (đứng, 1,0 m trên chân).
            var s = new CommsState { Phase = "battle", BattleMode = "squad" };
            s.Players.Add(new CommsPlayer { Id = "me", Name = "P", Team = "h0", Alive = true });
            s.Players.Add(new CommsPlayer { Id = "foe", Name = "E", Team = "h1", Alive = true, X = 0, Y = 1, Z = 20 });
            Func<double, double, double> flat = (x, z) => 0;
            var look = new V3(0, 0, 1);
            var hitFoe = Targeting.Probe(s, "me", new V3(0, 2, 0), look, inVehicle: false, physicsT: null, heightAt: flat);
            Assert.That(hitFoe.kind, Is.EqualTo("enemy"));
            Assert.That(hitFoe.target, Is.EqualTo("foe"));
            Assert.That(hitFoe.z, Is.EqualTo(20).Within(Tol), "dấu địch lấy vị trí người bị đánh dấu");
            // Vật lý trúng tường ở 5 m (trước địch): dấu chỗ trống ở đó, không gắn địch.
            var wall = Targeting.Probe(s, "me", new V3(0, 2, 0), look, inVehicle: false, physicsT: 5, heightAt: flat);
            Assert.That(wall.kind, Is.EqualTo("spot"));
            Assert.That(wall.z, Is.EqualTo(0.3 + 5).Within(Tol), "điểm chỗ tường: gốc tia lùi 0,3 m + 5 m");
            // Ngồi xe tăng: gốc tia lùi 6 m, nên dấu rơi xa hơn.
            var inTank = Targeting.Probe(s, "me", new V3(0, 2, 0), look, inVehicle: true, physicsT: 5, heightAt: flat);
            Assert.That(inTank.z, Is.EqualTo(6 + 5).Within(Tol));

            // Ô trên màn hình (CommsWorld.tsx 46–61): trong khung giữ nguyên; ngoài khung nép vào mép có mũi tên.
            var (nx, ny, edge, _) = MarkerScreen.Clamp(0.5, 0.2, behind: false);
            Assert.That(edge, Is.False);
            Assert.That(nx, Is.EqualTo(0.5).Within(Tol));
            var (ex, ey, edge2, arrow) = MarkerScreen.Clamp(1.2, 0, behind: false);
            Assert.That(edge2, Is.True);
            Assert.That(ex, Is.EqualTo(MarkerScreen.EdgeX).Within(1e-9), "nép vào mép X");
            Assert.That(arrow, Is.EqualTo(0).Within(Tol), "mũi tên chỉ sang phải");
            var (_, _, edge3, _) = MarkerScreen.Clamp(0.2, 0.1, behind: true);
            Assert.That(edge3, Is.True, "sau lưng luôn ở mép");
            var (px, py) = MarkerScreen.ToPixels(0, 0, 1920, 1080);
            Assert.That(px, Is.EqualTo(960).Within(Tol));
            Assert.That(py, Is.EqualTo(540).Within(Tol));
            // Số mét (CommsWorld.tsx 62): Math.round(hypot) theo kiểu JS.
            Assert.That(MarkerScreen.DistanceLabel(3, 0, 4, 0, 0, 0), Is.EqualTo(5));
            Assert.That(MarkerScreen.DistanceLabel(2.5, 0, 0, 0, 0, 0), Is.EqualTo(3), "làm tròn nửa lên");
        }

        [Test]
        public void Scenario_MarkerLifetime_ExpiresAtUntil_NoFadeOut()
        {
            // comms.ts 74: dấu bị bỏ khi now > until; không có mờ dần (chỉ fade-in 0,18 s của bảng tin, CSS).
            var board = new PingBoard();
            board.Add(new PingBroadcast { from = "h0", name = "P0", kind = "spot", x = 1, y = 0, z = 1, ttl = 8000, target = "", item = "" }, "h0", 1000);
            Assert.That(board.Pings[0].Until, Is.EqualTo(9000));
            board.Update(9000, id => null);
            Assert.That(board.Pings.Count, Is.EqualTo(1), "đúng lúc hết hạn còn");
            board.Update(9001, id => null);
            Assert.That(board.Pings.Count, Is.EqualTo(0), "quá hạn là bỏ");
        }

        // ---------------------------------------------------------------- tiện ích

        private static CommsPlayer Pl(string id, string team, bool alive, bool bot = false, string role = "", string vehicle = "") =>
            new CommsPlayer { Id = id, Name = id, Team = team, Alive = alive, Bot = bot, Role = role, Vehicle = vehicle };

        /// <summary>Trận đồng đội nhỏ: h0 (người chơi, đội h0) còn sống ở gốc; hai máy đội h0 gần; một địch.</summary>
        private static CommsState Squad4()
        {
            var s = new CommsState { Phase = "battle", BattleMode = "squad" };
            s.Players.Add(new CommsPlayer { Id = "h0", Name = "P0", Team = "h0", Alive = true, X = 0, Y = 0, Z = 0 });
            s.Players.Add(new CommsPlayer { Id = "bot1", Name = "🤖 Bot1", Team = "h0", Role = "rifle", Bot = true, Alive = true, X = 3, Y = 0, Z = 0 });
            s.Players.Add(new CommsPlayer { Id = "e1", Name = "E1", Team = "h1", Alive = true, X = 100, Y = 0, Z = 0 });
            return s;
        }
    }
}

// Phòng không và trực thăng phía server: gói vị trí của phi công, rocket mũi, pháo sáng và mồi, khoá IGLA, bắn tên lửa,
// cảnh báo tổ lái, nạp đạn ở sân đỗ, rơi xác, tên lửa bay và nổ. TS: apps/server/src/battle/air.ts (move 108-131,
// rocket 134-151, flare 154-169, tryDecoy 172-178, lock 181-193, canLock 196-216, fireMissile 224-253, updateAlert 256-265,
// tick 267-326, flyMissiles 329-380). Khác với TS: không có phòng / người / Date.now / Math.random; các giá trị đó đưa vào
// (now bằng ms, Rand là hàm 0–1). Hiệu ứng ra ngoài (sát thương, nổ, phát tin, phóng rocket) ghi thành AirEvent để máy chủ
// (hay test) thực hiện; sát thương chỉ trừ máu (VehicleRules.HpAfter), không kéo theo giết người trên xe.
using System;
using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Vehicles;

namespace TenTides.Core.Air
{
    /// <summary>Một trực thăng trong sim (TS: VehicleState, các trường dùng tới).</summary>
    public sealed class AirVehicle
    {
        public readonly string Id;
        public string Team = "";
        public string Kind = "heli";
        public string Driver = "";
        public double X, Y, Z, RotY, Tilt, Roll;
        public double Hp;
        public int Rockets, Flares;
        public int Alert;
        public bool Moving;

        public AirVehicle(string id, double hp = HeliSpec.Hp) { Id = id; Hp = hp; }
    }

    /// <summary>Một phi công (TS: PlayerState, các trường dùng tới). ActiveItem là món đang cầm (kit[active]).</summary>
    public sealed class AirPlayer
    {
        public readonly string Id;
        public bool Alive = true;
        public string Vehicle = "";
        public double X, Y, Z;
        public string Team = "";
        public string ActiveItem = "";

        public AirPlayer(string id) { Id = id; }
    }

    /// <summary>Gói vị trí của phi công (TS: VehicleMoveMessage). Tilt, Roll, Impact có thể thiếu (TS: ?? 0).</summary>
    public sealed class AirMoveMsg
    {
        public double X, Y, Z, RotY;
        public double? Tilt, Roll, Impact;
        public bool Moving;
    }

    /// <summary>Sự kiện sim phát ra. Kind là tên thông điệp / hành động; Args theo đúng thứ tự TS (xem AirSim).</summary>
    public sealed class AirEvent
    {
        public readonly string Kind;
        public readonly object[] Args;
        public AirEvent(string kind, object[] args) { Kind = kind; Args = args; }
    }

    /// <summary>Tên lửa đang bay kèm người bắn và vị trí gửi lần cuối (TS: Flying).</summary>
    public sealed class AirMissile : MissileState
    {
        public string Id;
        public string Owner;
        public double SendLeft;
        public double Sx, Sy, Sz;
    }

    public sealed class AirSim
    {
        public readonly VehicleMap Map;
        /// <summary>Đấu đơn: không có đội, bắn được xe cùng đội.</summary>
        public bool Solo;
        /// <summary>Đang giao tranh (TS: room.fighting()).</summary>
        public bool Fighting = true;
        /// <summary>Hàm ngẫu nhiên 0–1 (TS: Math.random). Thứ tự gọi khớp TS.</summary>
        public Func<double> Rand = () => 0.5;

        public readonly List<AirVehicle> Vehicles = new List<AirVehicle>();
        public readonly List<AirPlayer> Players = new List<AirPlayer>();
        public readonly List<AirEvent> Events = new List<AirEvent>();

        private readonly List<AirMissile> missiles = new List<AirMissile>();
        private readonly Dictionary<string, LockState> locks = new Dictionary<string, LockState>();
        private readonly Dictionary<string, double> flareAt = new Dictionary<string, double>();
        private readonly Dictionary<string, double> flareBurn = new Dictionary<string, double>();
        private readonly Dictionary<string, double> rocketAt = new Dictionary<string, double>();
        private readonly Dictionary<string, int> pod = new Dictionary<string, int>();
        private readonly Dictionary<string, double> moveAt = new Dictionary<string, double>();
        private readonly Dictionary<string, double> rearmLeft = new Dictionary<string, double>();
        private readonly Dictionary<string, (double X, double Z)> home = new Dictionary<string, (double X, double Z)>();
        private int seq;

        public AirSim(VehicleMap map) { Map = map; }

        // ------------------------------------------------------------------ đọc trạng thái (test, HUD)

        public IReadOnlyList<AirMissile> Missiles => missiles;
        public IReadOnlyDictionary<string, LockState> Locks => locks;
        /// <summary>Pháo sáng còn cháy (s) theo id trực thăng.</summary>
        public IReadOnlyDictionary<string, double> FlareBurn => flareBurn;
        public IReadOnlyDictionary<string, double> RearmLeft => rearmLeft;

        public AirVehicle Vehicle(string id)
        {
            foreach (var v in Vehicles) if (v.Id == id) return v;
            return null;
        }

        public AirPlayer Player(string id)
        {
            foreach (var p in Players) if (p.Id == id) return p;
            return null;
        }

        /// <summary>Sân đỗ nhà của trực thăng (TS: homeOf).</summary>
        public bool HomeOf(string vid, out double x, out double z)
        {
            if (home.TryGetValue(vid, out var h)) { x = h.X; z = h.Z; return true; }
            x = 0; z = 0;
            return false;
        }

        /// <summary>Khoá IGLA của người pid đã chín chưa (TS: lockReadyFor).</summary>
        public bool LockReadyFor(string pid, double now) => MissileMath.LockReady(locks.TryGetValue(pid, out var lk) ? lk : null, now);

        // ------------------------------------------------------------------ vòng đời

        /// <summary>Xoá mọi trạng thái bay (TS: clear). Số thứ tự tên lửa không đặt lại, như TS.</summary>
        public void Clear()
        {
            missiles.Clear();
            locks.Clear();
            flareAt.Clear();
            flareBurn.Clear();
            rocketAt.Clear();
            pod.Clear();
            moveAt.Clear();
            rearmLeft.Clear();
            home.Clear();
        }

        /// <summary>Trực thăng mới: đầy rocket, pháo sáng; chỗ đặt là sân đỗ nhà (TS: arm).</summary>
        public void Arm(AirVehicle v)
        {
            v.Rockets = HeliSpec.Rockets;
            v.Flares = HeliSpec.Flares;
            home[v.Id] = (v.X, v.Z);
        }

        // ------------------------------------------------------------------ phi công

        /// <summary>
        /// Gói vị trí của phi công (TS: move, 108-131). Sai luật thì gửi lệnh sửa vị trí và trả false. Va chạm: lấy tốc độ va
        /// chạm máy báo, hay server tự thấy (rơi nhanh sát đất), cái nào lớn hơn; đủ mạnh thì mất máu.
        /// </summary>
        public bool Move(string pid, string vid, AirVehicle v, AirMoveMsg m, double now)
        {
            double last = moveAt.TryGetValue(vid, out var t0) ? t0 : now - 100;
            double elapsed = Math.Max(0.1, (now - last) / 1000);
            if (!HeliFlight.MoveOk(Map, new V3(v.X, v.Y, v.Z), new V3(m.X, m.Y, m.Z), m.RotY, elapsed))
            {
                Emit("correct", pid, v.X, v.Y, v.Z);
                return false;
            }
            double ground = HeliFlight.Ground(Map, m.X, m.Z);
            double vy = (m.Y - v.Y) / elapsed;
            double impact = Math.Min(m.Impact ?? 0, 60);
            if (m.Y - ground < 0.6 && vy < -HeliSpec.SafeSink) impact = Math.Max(impact, -vy);
            moveAt[vid] = now;
            v.X = m.X;
            v.Y = Math.Max(ground, m.Y);
            v.Z = m.Z;
            v.RotY = m.RotY;
            v.Tilt = Clamp(m.Tilt ?? 0, -HeliSpec.TiltMax, HeliSpec.TiltMax);
            v.Roll = Clamp(m.Roll ?? 0, -HeliSpec.RollMax - 0.12, HeliSpec.RollMax + 0.12);
            v.Moving = m.Moving;
            double dmg = HeliFlight.CrashDamage(impact);
            if (dmg > 0) Damage(vid, dmg, "", "crash");
            return true;
        }

        /// <summary>
        /// Phi công bắn một quả rocket mũi, luân phiên hai ống, theo hướng ngắm đã kẹp vào nón (TS: rocket, 134-151).
        /// Ba lần Rand() tản nhẹ theo x, y, z.
        /// </summary>
        public void Rocket(string pid, string vid, AirVehicle v, double yaw, double pitch, double now)
        {
            if (v.Driver != pid || v.Hp <= 0 || v.Rockets <= 0 || !Fighting) return;
            if (now < (rocketAt.TryGetValue(vid, out var r0) ? r0 : 0)) return;
            rocketAt[vid] = now + HeliSpec.RocketGap * 1000 * 0.85;
            v.Rockets -= 1;
            int k = pod.TryGetValue(vid, out var pk) ? pk : 0;
            pod[vid] = k + 1;
            var (o, d) = HeliWeapons.Aim(Pose(v), k, yaw, pitch);
            double spread = HydraSpec.HipSpread;
            double dx = d.X + (Rand() - 0.5) * spread;
            double dy = d.Y + (Rand() - 0.5) * spread;
            double dz = d.Z + (Rand() - 0.5) * spread;
            double l = JsMath.Hypot(dx, dy, dz);
            Emit("launch", pid, o.X, o.Y, o.Z, dx / l, dy / l, dz / l, HydraSpec.Velocity, HydraSpec.ExplosiveRadius, HydraSpec.ExplosiveDamage, HydraSpec.ExplosiveArmor, HydraSpec.Id, vid, HydraSpec.BoostVmax, HydraSpec.BoostAccel);
        }

        /// <summary>
        /// Phi công thả pháo sáng (TS: flare, 154-169): mồi tên lửa đang đuổi theo trong tầm, cắt mọi khoá đang giữ trong lúc
        /// pháo cháy. Chờ FlareCooldown giây giữa hai lượt (mốc đầu tiên tính từ 0 ms như TS).
        /// </summary>
        public void Flare(string pid, double now)
        {
            var p = Player(pid);
            string vid = p != null ? p.Vehicle : "";
            var v = vid != "" ? Vehicle(vid) : null;
            if (p == null || !p.Alive || v == null || v.Kind != "heli" || v.Driver != pid || v.Hp <= 0 || v.Flares <= 0 || !Fighting) return;
            if (now < (flareAt.TryGetValue(vid, out var f0) ? f0 : 0) + HeliSpec.FlareCooldown * 1000) return;
            flareAt[vid] = now;
            flareBurn[vid] = FlareSpec.Burn;
            v.Flares -= 1;
            foreach (var shooter in new List<string>(locks.Keys)) if (locks[shooter].Vid == vid) locks.Remove(shooter);
            foreach (var m in missiles) if (m.Target == vid) TryDecoy(m, v, Rand());
            Emit("airFx", "flare", vid, v.X, v.Y + 0.8, v.Z, 0.0, 0.0, 0.0, 0.0);
            UpdateAlert(vid, v, now);
        }

        /// <summary>Pháo sáng đang cháy quanh trực thăng: tên lửa trong tầm bị mồi, rẽ về đám pháo, bỏ trực thăng (TS: tryDecoy, 172-178).</summary>
        private void TryDecoy(AirMissile m, AirVehicle v, double roll)
        {
            if (m.HasDecoy) return;
            double dist = JsMath.Hypot(m.X - v.X, m.Y - v.Y, m.Z - v.Z);
            if (!MissileMath.FlareDecoys(dist, roll)) return;
            m.HasDecoy = true;
            m.Decoy = new V3(v.X, v.Y - 4, v.Z);
            m.Target = "";
        }

        /// <summary>Người cầm IGLA đang ngắm vào trực thăng: kiểm rồi cộng dồn thời gian khoá (TS: lock, 181-193).</summary>
        public void Lock(string pid, string vid, double now)
        {
            var p = Player(pid);
            var v = Vehicle(vid);
            bool ok = p != null && v != null && CanLock(pid, vid);
            if (!ok)
            {
                locks.Remove(pid);
                return;
            }
            locks[pid] = MissileMath.AdvanceLock(locks.TryGetValue(pid, out var lk) ? lk : null, vid, now);
            UpdateAlert(vid, v, now);
        }

        /// <summary>Người pid khoá được trực thăng vid không: cầm IGLA, đi bộ, trực thăng địch đang bay, trong tầm, thấy được (TS: canLock, 196-216).</summary>
        public bool CanLock(string pid, string vid)
        {
            var p = Player(pid);
            var v = Vehicle(vid);
            if (p == null || !p.Alive || p.Vehicle != "" || v == null || v.Kind != "heli" || v.Hp <= 0 || !Fighting) return false;
            if (p.ActiveItem != "igla") return false;
            if (flareBurn.TryGetValue(vid, out var burn) && burn > 0) return false;
            if (!Solo && p.Team != "" && v.Team == p.Team) return false;
            if (v.Y - HeliFlight.Ground(Map, v.X, v.Z) < IglaLock.MinAlt) return false;
            var eye = new V3(p.X, p.Y + 1.55, p.Z);
            double dx = v.X - eye.X;
            double dy = v.Y + 1.2 - eye.Y;
            double dz = v.Z - eye.Z;
            double dist = JsMath.Hypot(dx, dy, dz);
            if (dist > IglaLock.Range || dist < 1) return false;
            var d = new V3(dx / dist, dy / dist, dz / dist);
            double reach = dist - 3;
            return VehicleRays.RaycastTerrain(Map.World, eye, d, reach) >= reach && Boxes.RaycastBoxes(Map.Index, eye, d, reach, true) >= reach;
        }

        /// <summary>
        /// Bắn IGLA (đạn đã qua kiểm súng ở máy chủ): khoá chín thì tên lửa đuổi theo, không thì bay thẳng (TS: fireMissile, 224-253).
        /// </summary>
        public void FireMissile(string pid, V3 o, V3 dir, double now)
        {
            var lk = locks.TryGetValue(pid, out var l0) ? l0 : null;
            locks.Remove(pid);
            string target = MissileMath.LockReady(lk, now) && CanLock(pid, lk.Vid) ? lk.Vid : "";
            double l = JsMath.Hypot(dir.X, dir.Y, dir.Z);
            if (l == 0) l = 1;
            var m = new AirMissile
            {
                Id = "m" + (++seq),
                Owner = pid,
                X = o.X,
                Y = o.Y,
                Z = o.Z,
                Dx = dir.X / l,
                Dy = dir.Y / l,
                Dz = dir.Z / l,
                Speed = MissileSpec.Speed,
                Age = 0,
                Target = target,
                HasDecoy = false,
                SendLeft = 0,
                Sx = o.X,
                Sy = o.Y,
                Sz = o.Z,
            };
            missiles.Add(m);
            var v = target != "" ? Vehicle(target) : null;
            if (v != null && (flareBurn.TryGetValue(target, out var b) ? b : 0) > 0) TryDecoy(m, v, Rand());
            Emit("airFx", "missile", m.Id, m.X, m.Y, m.Z, m.X, m.Y, m.Z, m.Speed);
            if (v != null) UpdateAlert(target, v, now);
        }

        /// <summary>Cảnh báo tổ lái: tên lửa đang tới (3), đã bị khoá (2), đang bị ngắm (1), không (0) (TS: updateAlert, 256-265).</summary>
        public void UpdateAlert(string vid, AirVehicle v, double now)
        {
            int alert = 0;
            foreach (var m in missiles) if (m.Target == vid) alert = 3;
            if (alert < 3)
                foreach (var lk in locks.Values)
                {
                    if (lk.Vid != vid || now - lk.At > IglaLock.Gap * 1000) continue;
                    alert = Math.Max(alert, lk.Held >= IglaLock.Time ? 2 : 1);
                }
            if (v.Alert != alert) v.Alert = alert;
        }

        // ------------------------------------------------------------------ nhịp server

        /// <summary>
        /// Một nhịp (TS: tick, 267-326): đếm pháo sáng, tự thả pháo khi tên lửa tới gần (dưới 220 m), rơi xác không người lái,
        /// ngập máy dưới biển, nạp đạn ở sân đỗ, rồi bay tên lửa.
        /// </summary>
        public void Tick(double dt, double now)
        {
            foreach (var vid in new List<string>(flareBurn.Keys))
            {
                double left = flareBurn[vid];
                if (left - dt <= 0) flareBurn.Remove(vid);
                else flareBurn[vid] = left - dt;
            }
            foreach (var v in new List<AirVehicle>(Vehicles))
            {
                if (v.Kind != "heli") continue;
                string vid = v.Id;
                if (v.Hp <= 0)
                {
                    // Xác trực thăng rơi thẳng xuống đất.
                    double g0 = HeliFlight.Ground(Map, v.X, v.Z);
                    if (v.Y > g0) v.Y = Math.Max(g0, v.Y - 14 * dt);
                    if (v.Alert != 0) v.Alert = 0;
                    continue;
                }
                // Hệ thống tự vệ: tên lửa tới gần (dưới 220 m) mà phi công chưa thả pháo thì tự thả.
                if (v.Driver != "" && v.Alert >= 3 && v.Flares > 0 && !flareBurn.ContainsKey(vid))
                {
                    foreach (var m in missiles)
                        if (m.Target == vid && JsMath.Hypot(m.X - v.X, m.Y - v.Y, m.Z - v.Z) < 220)
                        {
                            Flare(v.Driver, now);
                            break;
                        }
                }
                double ground = HeliFlight.Ground(Map, v.X, v.Z);
                // Bỏ trống trên không: mặt đỗ thật bên dưới (nóc nhà, bệ bê tông) chứ không chỉ mặt đất.
                if (v.Driver == "" && v.Y - ground > 0.05) ground = HeliFlight.Probe(Map, v.X, v.Y, v.Z, v.RotY).Floor;
                double alt = v.Y - ground;
                if (v.Driver == "" && alt > 0.05)
                {
                    // Không người lái: cánh quạt tự quay, rơi chậm xuống; chạm đất thì hư nhẹ.
                    double fall = HeliSpec.Sink * 0.8 * dt;
                    v.Y = Math.Max(ground, v.Y - fall);
                    v.Tilt *= 0.95;
                    v.Roll *= 0.95;
                    if (v.Y <= ground)
                    {
                        double dmg = HeliFlight.CrashDamage(HeliSpec.Sink * 0.8);
                        if (dmg > 0) Damage(vid, dmg, "", "crash");
                    }
                }
                if (alt < 0.4 && v.Hp > 0)
                {
                    // Đậu dưới biển: ngập máy.
                    if (Map.World.HeightAt(v.X, v.Z) < -0.4 && v.Y < 0.4) Damage(vid, HeliSpec.Drown * dt, "", "crash");
                    // Đáp ở sân đỗ nhà: nạp dần rocket, pháo sáng.
                    if (HomeOf(vid, out double hx, out double hz) && JsMath.Hypot(v.X - hx, v.Z - hz) < HeliSpec.RearmRadius && (v.Rockets < HeliSpec.Rockets || v.Flares < HeliSpec.Flares))
                    {
                        double left = (rearmLeft.TryGetValue(vid, out var r0) ? r0 : HeliSpec.RearmEvery) - dt;
                        if (left <= 0)
                        {
                            v.Rockets = Math.Min(HeliSpec.Rockets, v.Rockets + 2);
                            if (v.Flares < HeliSpec.Flares) v.Flares += 1;
                            rearmLeft[vid] = HeliSpec.RearmEvery;
                        }
                        else rearmLeft[vid] = left;
                    }
                }
                UpdateAlert(vid, v, now);
            }
            foreach (var pid in new List<string>(locks.Keys))
                if (now - locks[pid].At > IglaLock.Gap * 1000 * 2) locks.Remove(pid);
            if (missiles.Count > 0) FlyMissiles(dt);
        }

        /// <summary>
        /// Tên lửa bay một bước (TS: flyMissiles, 329-380): đuổi theo trực thăng (hay đám pháo sáng); chạm đất / nhà, tới gần
        /// mục tiêu (ngòi cận đích) thì nổ.
        /// </summary>
        private void FlyMissiles(double dt)
        {
            var keep = new List<AirMissile>();
            foreach (var m in missiles)
            {
                var tv = m.Target != "" ? Vehicle(m.Target) : null;
                if (m.Target != "" && (tv == null || tv.Hp <= 0)) m.Target = "";
                if (m.HasDecoy) m.Decoy = new V3(m.Decoy.X, m.Decoy.Y - 3 * dt, m.Decoy.Z);
                bool hasAim;
                V3 aim;
                if (m.HasDecoy)
                {
                    hasAim = true;
                    aim = m.Decoy;
                }
                else if (tv != null && m.Target != "")
                {
                    hasAim = true;
                    aim = new V3(tv.X, tv.Y + 1.2, tv.Z);
                }
                else
                {
                    hasAim = false;
                    aim = default(V3);
                }
                var o = new V3(m.X, m.Y, m.Z);
                double len = MissileMath.Step(m, hasAim, aim, dt);
                var d = new V3(m.Dx, m.Dy, m.Dz);
                double end = Math.Min(VehicleRays.RaycastTerrain(Map.World, o, d, len), Boxes.RaycastBoxes(Map.Index, o, d, len, true));
                if (m.Y < 0 && end > len) end = len;
                string hitVid = "";
                // Ngòi cận đích: trực thăng nào (sau khi đã vũ trang) có tâm gần đoạn bay này.
                if (m.Age > MissileSpec.Arm)
                    foreach (var v in Vehicles)
                    {
                        if (v.Kind != "heli" || v.Hp <= 0) continue;
                        double cx = v.X - o.X;
                        double cy = v.Y + 1.2 - o.Y;
                        double cz = v.Z - o.Z;
                        double t = Clamp(cx * d.X + cy * d.Y + cz * d.Z, 0, len);
                        double miss = JsMath.Hypot(cx - d.X * t, cy - d.Y * t, cz - d.Z * t);
                        if (miss <= MissileSpec.Fuse && t < end)
                        {
                            end = t;
                            hitVid = v.Id;
                        }
                    }
                bool decoyed = m.HasDecoy && JsMath.Hypot(m.X - m.Decoy.X, m.Y - m.Decoy.Y, m.Z - m.Decoy.Z) < 6;
                if (end < len || decoyed || m.Age > MissileSpec.Life)
                {
                    double t = Math.Min(end, len);
                    double x = o.X + d.X * t;
                    double y = o.Y + d.Y * t;
                    double z = o.Z + d.Z * t;
                    Emit("airFx", "end", m.Id, x, y, z, m.Sx, m.Sy, m.Sz, m.Speed);
                    if (hitVid != "") Damage(hitVid, MissileSpec.Armor, m.Owner, "igla");
                    Emit("explode", x, y, z, "shell", m.Owner, MissileSpec.Radius, MissileSpec.Damage, "igla", hitVid);
                    continue;
                }
                m.SendLeft -= dt;
                if (m.SendLeft <= 0)
                {
                    m.SendLeft = MissileSpec.Send;
                    Emit("airFx", "missile", m.Id, m.X, m.Y, m.Z, m.Sx, m.Sy, m.Sz, m.Speed);
                    m.Sx = m.X;
                    m.Sy = m.Y;
                    m.Sz = m.Z;
                }
                keep.Add(m);
            }
            missiles.Clear();
            missiles.AddRange(keep);
        }

        // ------------------------------------------------------------------ tiện ích nội bộ

        /// <summary>Sát thương trực thăng: trừ máu (làm tròn như JS, không xuống dưới 0). Chỉ khi đang giao tranh và còn máu (TS: damage, 579-608, phần máu).</summary>
        private void Damage(string vid, double amount, string attacker, string weapon)
        {
            var v = Vehicle(vid);
            if (v == null || v.Hp <= 0 || !Fighting) return;
            // Không bắn hỏng xe của đội mình, trừ người trên chính xe đó (TS: 585-586; tổ lái = Driver hoặc ai có Vehicle == vid).
            var a = string.IsNullOrEmpty(attacker) ? null : Player(attacker);
            bool own = a != null && (v.Driver == attacker || a.Vehicle == vid);
            if (a != null && a.Team != "" && a.Team == v.Team && !Solo && !own) return;
            v.Hp = VehicleRules.HpAfter(v.Hp, amount);
            Emit("damage", vid, amount, attacker, weapon);
        }

        private static HeliPose Pose(AirVehicle v) => new HeliPose(v.X, v.Y, v.Z, v.RotY, v.Tilt, v.Roll);

        private void Emit(string kind, params object[] args) => Events.Add(new AirEvent(kind, args));

        private static double Clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));

    }
}

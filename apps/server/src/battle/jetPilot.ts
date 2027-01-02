import { JET, JET_BOMB, WAR_JET, bulletAt, heliGround, projectileAt, warJetStep, warJetRoll, warJetSweep, JET_CANNON_WEAPON, type UnitPose } from "@tentides/content";
import type { PlayerState, VehicleState } from "@tentides/protocol";
import type { BattleRoom } from "./BattleRoom.ts";
import { jetNose } from "./jets.ts";

// Máy lái máy bay (server bay bằng warJetStep, cùng mô hình với người). Có xe bay địch thì không chiến; không thì tuần
// tra, chờ hết giãn cách rồi bổ nhào vào cụm ≥ 3 địch hay xe tăng: loạt pháo ngắn, thả bom, kéo lên, bay ra. Hết bom hay
// máu thấp thì ra rìa phía nhà nạp. Không bám một người chơi quá 2 lượt liền.

/** Nghỉ giữa hai lượt đánh đất (s): núm chỉnh chính để máy bay không gây quá 12% số hạ gục. */
const PASS_GAP = 12;
const ALT = 120;
/** Thấp hơn đất phía trước chừng này thì kéo lên. */
const MIN_ALT = 35;
/** Cụm địch: đủ người trong bán kính này; có đồng đội trong bán kính kia thì không thả. */
const CLUSTER = { radius: 10, size: 3, friendly: 15 } as const;

const clamp = (v: number, a: number, b: number) => Math.max(a, Math.min(b, v));
const wrap = (a: number) => Math.atan2(Math.sin(a), Math.cos(a));

interface Brain {
  clock: number;
  yawRate: number;
  pitchRate: number;
  mode: "patrol" | "attack" | "egress" | "rearm";
  next: number;
  scan: number;
  aim: { x: number; y: number; z: number } | null;
  /** Cụm đang đánh: ai, tâm lúc chọn và lúc nào, để bom đón hướng chạy. */
  group: { ids: string[]; x: number; z: number; at: number } | null;
  /** Số lượt liền mỗi người chơi đã nằm trong vùng ngắm. */
  streak: Map<string, number>;
  /** Giây còn được bắn pháo trong lượt này. */
  burst: number;
}

export class JetPilots {
  private brains = new Map<string, Brain>();

  constructor(private readonly room: BattleRoom) {}

  forget(id: string) {
    this.brains.delete(id);
  }

  clear() {
    this.brains.clear();
  }

  /** Cụm đáng đánh nhất: xe tăng, hay ≥ 3 địch đứng gần nhau; bỏ chỗ sát đồng đội và người đã bị bám 2 lượt. */
  findTarget(team: string, banned: ReadonlySet<string>): { x: number; y: number; z: number; ids: string[] } | null {
    const s = this.room.state;
    const all = [...s.players].filter(([, p]) => p.alive);
    const near = (p: PlayerState, r: number) => all.filter(([, q]) => Math.hypot(q.x - p.x, q.z - p.z) < r);
    let best: { x: number; y: number; z: number; ids: string[] } | null = null;
    let score = 0;
    for (const [, p] of all) {
      if (p.team === team) continue;
      const ride = p.vehicle ? s.vehicles.get(p.vehicle) : undefined;
      if (ride && ride.kind !== "tank" && ride.kind !== "jeep") continue;
      const group = near(p, CLUSTER.radius);
      const foes = group.filter(([, q]) => q.team !== team);
      const value = ride?.kind === "tank" ? Math.max(4, foes.length) : foes.length >= CLUSTER.size ? foes.length : 0;
      if (value <= score || foes.some(([id]) => banned.has(id)) || near(p, CLUSTER.friendly).some(([, q]) => q.team === team)) continue;
      score = value;
      best = { x: p.x, y: p.y, z: p.z, ids: foes.map(([id]) => id) };
    }
    return best;
  }

  private centre(ids: readonly string[]): { x: number; z: number } | null {
    let x = 0;
    let z = 0;
    let n = 0;
    for (const id of ids) {
      const q = this.room.state.players.get(id);
      if (!q?.alive) continue;
      x += q.x;
      z += q.z;
      n++;
    }
    return n ? { x: x / n, z: z / n } : null;
  }

  /** Xe bay địch đang ở trên không. */
  private airTarget(team: string): [string, VehicleState] | null {
    const map = this.room.map;
    for (const [vid, v] of this.room.state.vehicles)
      if ((v.kind === "jet" || v.kind === "heli") && v.hp > 0 && v.driver && v.team !== team && v.y - heliGround(map, v.x, v.z) > 15 && !this.room.bots.heliShielded(v, vid)) return [vid, v];
    return null;
  }

  tick(id: string, vid: string, v: VehicleState, dt: number) {
    const room = this.room;
    const jets = room.vehicles.jets;
    const j = jets.slotOf(vid);
    const p = room.state.players.get(id);
    if (!j || !p) return;
    const map = room.map;
    let b = this.brains.get(id);
    if (!b) this.brains.set(id, (b = { clock: 0, yawRate: 0, pitchRate: 0, mode: "patrol", next: 5, scan: 0, aim: null, group: null, streak: new Map(), burst: 0 }));
    b.clock += dt;
    let pose: UnitPose = { x: v.x, y: v.y, z: v.z, yaw: v.rotY, pitch: -v.tilt, roll: -v.roll, speed: j.speed, yawRate: b.yawRate, pitchRate: b.pitchRate };

    // Còn trên đường băng: chạy đà thẳng tới khi đủ tốc độ nhấc bánh.
    if (!j.airborne && pose.speed < WAR_JET.liftSpeed) {
      const n = warJetRoll(pose, 1, 0, dt);
      n.y = heliGround(map, n.x, n.z);
      this.apply(id, vid, v, p, b, n, warJetSweep(map, v, n));
      return;
    }

    if (v.alert >= 2 && v.flares > 0) room.vehicles.air.flare(id);
    const base = map.war!.bases[j.side];
    const bl = Math.hypot(base.x, base.z) || 1;
    const air = this.airTarget(p.team);
    if (v.hp < WAR_JET.hp * 0.35 || (v.bombs <= 0 && (!air || v.rockets <= 0) && b.mode !== "egress")) b.mode = "rearm";

    let goal = { x: 0, y: ALT, z: 0 };
    let throttle = 0;
    if (b.mode === "rearm") {
      goal = { x: (base.x / bl) * 800, y: ALT, z: (base.z / bl) * 800 };
      if (j.rearmed) b.mode = "patrol";
    } else if (air) {
      const [tid, t] = air;
      goal = { x: t.x, y: Math.max(t.y, MIN_ALT + 15), z: t.z };
      const dist = Math.hypot(t.x - v.x, t.y - v.y, t.z - v.z);
      throttle = dist > 300 ? 1 : -0.4;
      if (v.rockets > 0) {
        room.vehicles.air.lock(id, tid);
        if (room.vehicles.air.lockReadyFor(id)) jets.fire(id, { w: "missile", target: tid });
      }
      if (dist < 500) this.shoot(id, vid, v, b, t.x, t.y + 1, t.z, dt);
    } else if (b.mode === "egress") {
      goal = { x: v.x + Math.sin(v.rotY) * 200, y: ALT, z: v.z + Math.cos(v.rotY) * 200 };
      if (!b.aim || Math.hypot(v.x - b.aim.x, v.z - b.aim.z) > 320) b.mode = "patrol";
    } else if (b.mode === "attack" && b.aim) {
      const aim = b.aim;
      const g = b.group;
      const c = g && this.centre(g.ids);
      if (g && c) {
        // Đón đầu: vận tốc trung bình của cụm từ lúc chọn, nhân thời gian bom rơi.
        const t = b.clock - g.at;
        const lead = t > 0.5 ? Math.max(JET_BOMB.fuse, Math.hypot(c.x - v.x, c.z - v.z) / Math.max(JET.min, j.speed)) / t : 0;
        aim.x = c.x + (c.x - g.x) * lead;
        aim.z = c.z + (c.z - g.z) * lead;
      }
      const flat = Math.hypot(aim.x - v.x, aim.z - v.z);
      const off = Math.abs(wrap(Math.atan2(aim.x - v.x, aim.z - v.z) - v.rotY));
      // Bổ nhào vừa phải: ngắm cao hơn đích để còn đường kéo lên.
      goal = { x: aim.x, y: aim.y + (flat > 450 ? ALT : 25), z: aim.z };
      if (off < 0.1 && flat < 450 && flat > 180) this.shoot(id, vid, v, b, aim.x, aim.y + 1, aim.z, dt);
      // Thả khi điểm rơi dự đoán tới đích (hay vừa vượt qua).
      if (v.bombs > 0 && off < 0.2 && flat < 400 && this.impactRange(v, j.speed, aim.y) >= flat - 6) jets.fire(id, { w: "bomb" });
      if (v.bombs <= 0 || flat < 90 || (flat < 250 && off > 0.8)) b.mode = "egress";
    } else {
      // Tuần tra: lượn vòng giữa bản đồ.
      const a = b.clock * 0.25 + (j.side === "blue" ? 0 : Math.PI);
      goal = { x: Math.sin(a) * 320, y: ALT + 20, z: Math.cos(a) * 320 };
      b.scan -= dt;
      if (b.clock >= b.next && v.bombs > 0 && b.scan <= 0) {
        b.scan = 1;
        const banned = new Set([...b.streak].filter(([, n]) => n >= 2).map(([k]) => k));
        const t = this.findTarget(p.team, banned);
        // Không còn ai khác ngoài người bị bám: lượt sau được quay lại.
        if (!t && banned.size) b.streak.clear();
        if (t) {
          const humans = t.ids.filter((k) => !room.state.players.get(k)?.bot);
          b.streak = new Map(humans.map((k) => [k, (b!.streak.get(k) ?? 0) + 1]));
          b.aim = t;
          const c = this.centre(t.ids);
          b.group = c && { ids: t.ids, ...c, at: b.clock };
          b.mode = "attack";
          b.next = b.clock + PASS_GAP;
          b.burst = 0.8;
        }
      }
    }

    let wantYaw = Math.atan2(goal.x - v.x, goal.z - v.z);
    // Gần biên thì quay về giữa.
    if (b.mode !== "rearm" && Math.hypot(v.x, v.z) > WAR_JET.warn - 50) wantYaw = Math.atan2(-v.x, -v.z);
    let wantPitch = clamp(Math.atan2(goal.y - v.y, Math.max(60, Math.hypot(goal.x - v.x, goal.z - v.z))), -0.45, 0.6);
    // Né đất: nhìn trước 1,5 s theo góc đang chúc, 3 s theo độ cao đang có (núi trước mặt).
    for (const t of [0, 1.5, 3]) {
      const x = v.x + Math.sin(v.rotY) * pose.speed * t;
      const z = v.z + Math.cos(v.rotY) * pose.speed * t;
      if (v.y + (t < 2 ? Math.sin(Math.min(0, pose.pitch)) * pose.speed * t : 0) - heliGround(map, x, z) < MIN_ALT) {
        wantPitch = 0.7;
        throttle = 1;
      }
    }
    pose = warJetStep(pose, wantYaw, wantPitch, throttle, dt);
    this.apply(id, vid, v, p, b, pose, warJetSweep(map, v, pose));
  }

  private apply(id: string, vid: string, v: VehicleState, p: PlayerState, b: Brain, pose: UnitPose, hit: boolean) {
    const jets = this.room.vehicles.jets;
    const j = jets.slotOf(vid)!;
    jets.place(v, pose);
    j.speed = pose.speed;
    b.yawRate = pose.yawRate ?? 0;
    b.pitchRate = pose.pitchRate ?? 0;
    if (pose.y - heliGround(this.room.map, pose.x, pose.z) > 3) j.airborne = true;
    p.x = v.x;
    p.y = v.y;
    p.z = v.z;
    p.rotY = v.rotY;
    if (hit) jets.crash(vid, v);
  }

  /** Bom thả lúc này chạm độ cao `y` cách bao xa trên mặt bằng. */
  private impactRange(v: VehicleState, speed: number, y: number): number {
    const d = jetNose(v);
    const vel = clamp(speed, JET.min, JET.max);
    const o: [number, number, number] = [v.x, v.y - 0.5, v.z];
    for (let s = 8; s < 900; s += 8) {
      const at = projectileAt(o, d, vel, s);
      if (at[1] <= y) return Math.hypot(at[0] - v.x, at[2] - v.z);
    }
    return Infinity;
  }

  /** Một viên pháo về phía (x, y, z), lệch chút ít; báo trúng ai đứng trên đường đạn. Loạt ngắn theo `burst`. */
  private shoot(id: string, vid: string, v: VehicleState, b: Brain, x: number, y: number, z: number, dt: number) {
    if (b.burst <= -2) b.burst = 0.8;
    b.burst -= dt;
    if (b.burst <= 0) return;
    const nose = jetNose(v);
    const o: [number, number, number] = [v.x + nose[0] * 7, v.y + 1 + nose[1] * 7, v.z + nose[2] * 7];
    const l = Math.hypot(x - o[0], y - o[1], z - o[2]) || 1;
    const err = WAR_JET.cannon.spread * 2;
    const d: [number, number, number] = [(x - o[0]) / l + (Math.random() - 0.5) * err, (y - o[1]) / l + (Math.random() - 0.5) * err, (z - o[2]) / l + (Math.random() - 0.5) * err];
    const len = Math.hypot(d[0], d[1], d[2]);
    d[0] /= len;
    d[1] /= len;
    d[2] /= len;
    const hits: { target: string; part: "body"; d: number; ray: number }[] = [];
    const me = this.room.state.players.get(id)!;
    for (const [oid, q] of this.room.state.players) {
      if (!q.alive || q.vehicle || q.team === me.team) continue;
      const along = (q.x - o[0]) * d[0] + (q.y + 1 - o[1]) * d[1] + (q.z - o[2]) * d[2];
      if (along <= 0 || along > WAR_JET.cannon.range) continue;
      const pt = bulletAt(o, d, JET_CANNON_WEAPON.velocity, along);
      if (Math.hypot(pt[0] - q.x, pt[2] - q.z) > 0.6 || pt[1] < q.y || pt[1] > q.y + 1.7) continue;
      hits.push({ target: oid, part: "body", d: along, ray: 0 });
      break;
    }
    this.room.vehicles.jets.cannon(id, vid, v, { o, d, hits });
  }
}

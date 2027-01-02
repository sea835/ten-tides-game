import {
  JET,
  JET_BOMB,
  JET_BOMB_WEAPON,
  JET_CANNON_WEAPON,
  JET_MISSILE,
  WAR_JET,
  heliGround,
  jetEntry,
  jetPark,
  raycastTerrain,
  vehicleFits,
  warJetSpeedOk,
  warJetStep,
  warJetSweep,
  type UnitPose,
} from "@tentides/content";
import { Messages, type CorrectMessage, type JetFireMessage, type VehicleGunMessage, type VehicleMoveMessage, type VehicleState } from "@tentides/protocol";
import type { BattleRoom } from "./BattleRoom.ts";
import type { Vehicles } from "./vehicles.ts";

// Máy bay phản lực chiến trường: mỗi phe một chiếc, hết `WAR_JET.respawn` giây mới có lại. Phi công người tự bay trên
// máy mình (server kiểm tốc độ, va chạm, biên); máy lái thì server bay (jetPilot.ts). Không hạ cánh: đã bay mà chạm đất
// hay nhà là nổ. Nạp bom, tên lửa, pháo sáng, vá máu bằng cách bay ra ngoài rìa phía nhà.

const SIDES = ["blue", "red"] as const;
type Side = (typeof SIDES)[number];
/** Nạp lại: cách tâm ít nhất chừng này (phía nhà), ở đó đủ lâu (s), vá phần máu này. */
export const JET_REARM = { range: 700, time: 6, heal: 0.4 } as const;

export interface JetSlot {
  side: Side;
  vid: string;
  /** Giây đã chờ từ lúc mất máy bay. */
  wait: number;
  /** Đỗ ở đường băng (tự cất cánh); không thì lên ghế là vào trận từ rìa. */
  runway: boolean;
  /** Đã rời đất: từ đây chạm đất là nổ. */
  airborne: boolean;
  speed: number;
  moveAt: number;
  outside: number;
  rearmed: boolean;
  bombAt: number;
  missileAt: number;
  gunAt: number;
  heat: number;
  jamUntil: number;
  home: { x: number; z: number };
}

const clamp = (v: number, a: number, b: number) => Math.max(a, Math.min(b, v));

/** Hướng mũi (đơn vị) của máy bay. */
export function jetNose(v: { rotY: number; tilt: number }): [number, number, number] {
  const cp = Math.cos(-v.tilt);
  return [Math.sin(v.rotY) * cp, Math.sin(-v.tilt), Math.cos(v.rotY) * cp];
}

export class Jets {
  private slots: JetSlot[] = [];

  constructor(
    private readonly room: BattleRoom,
    private readonly vehicles: Vehicles,
  ) {}

  clear() {
    this.slots = [];
  }

  /** Đặt máy bay lúc vào trận (chỉ chiến trường, gọi từ Fleet.setup). */
  setup() {
    this.slots = SIDES.map((side) => ({ side, vid: "", wait: 0, runway: false, airborne: false, speed: 0, moveAt: 0, outside: 0, rearmed: false, bombAt: 0, missileAt: 0, gunAt: 0, heat: 0, jamUntil: 0, home: { x: 0, z: 0 } }));
    for (const j of this.slots) this.spawn(j);
  }

  slotOf(vid: string): JetSlot | undefined {
    return this.slots.find((j) => j.vid === vid);
  }

  /** Chỗ đỗ của máy bay `vid` (máy đi bộ tới đó để lái). */
  homeOf(vid: string): { x: number; z: number } | undefined {
    return this.slotOf(vid)?.home;
  }

  private spawn(j: JetSlot) {
    const map = this.room.map;
    const strip = map.war?.airfield;
    let park = jetPark(map, j.side, !!strip && this.room.state.flags.get(strip.flag)?.owner === j.side);
    if (!park.runway && !vehicleFits("jet", map, park.x, park.z, park.rotY)) {
      const spot = this.vehicles.findSpot(park.x, park.z, 2, 30, Math.random, "jet");
      if (spot) park = { ...spot, y: heliGround(map, spot.x, spot.z), runway: false };
    }
    const vid = this.vehicles.spawn(park.x, park.z, park.rotY, j.side, "", "jet");
    const v = this.room.state.vehicles.get(vid);
    if (!v) return;
    v.y = park.y;
    this.rearm(v);
    Object.assign(j, { vid, wait: 0, runway: park.runway, airborne: false, speed: 0, outside: 0, rearmed: false, bombAt: 0, missileAt: 0, gunAt: 0, heat: 0, jamUntil: 0, home: { x: park.x, z: park.z } });
  }

  private rearm(v: VehicleState) {
    v.bombs = WAR_JET.bombs;
    v.rockets = WAR_JET.missiles;
    v.flares = WAR_JET.flares;
  }

  /** Vừa có người ngồi vào: không đỗ ở đường băng thì vào trận ngay từ rìa phía nhà. */
  boarded(vid: string, v: VehicleState) {
    const j = this.slotOf(vid);
    if (!j) return;
    j.moveAt = Date.now();
    if (j.airborne || j.runway) return;
    const e = jetEntry(this.room.map, j.side);
    this.place(v, e);
    j.airborne = true;
    j.speed = e.speed;
    this.vehicles.syncCrew(v);
  }

  /** Ghi tư thế (UnitPose) vào state. */
  place(v: VehicleState, p: UnitPose) {
    v.x = p.x;
    v.y = p.y;
    v.z = p.z;
    v.rotY = p.yaw;
    v.tilt = -p.pitch;
    v.roll = -p.roll;
    v.moving = p.speed > 1;
  }

  /** Nổ tung vì va chạm (người ngồi chết theo, không ai được công). */
  crash(vid: string, v: VehicleState) {
    this.vehicles.damage(vid, v.hp, "", "crash");
  }

  /** Gói vị trí của phi công người. Trả false nếu bị từ chối. */
  move(pid: string, vid: string, v: VehicleState, m: VehicleMoveMessage): boolean {
    const j = this.slotOf(vid);
    if (!j || !this.room.fighting()) return false;
    const map = this.room.map;
    const now = Date.now();
    const elapsed = clamp((now - j.moveAt) / 1000, 0.05, 1);
    const correct = () => this.room.clientOf(pid)?.send(Messages.correct, { x: v.x, y: v.y, z: v.z } satisfies CorrectMessage);
    if (!warJetSpeedOk(map, v, m, elapsed)) {
      correct();
      return false;
    }
    const alt = m.y - heliGround(map, m.x, m.z);
    const speed = Math.hypot(m.x - v.x, m.y - v.y, m.z - v.z) / elapsed;
    const hit = warJetSweep(map, v, m);
    if (j.airborne ? hit || alt <= 0.5 || (m.impact ?? 0) > 0 : hit && speed > 15) {
      v.x = m.x;
      v.y = Math.max(heliGround(map, m.x, m.z), m.y);
      v.z = m.z;
      this.crash(vid, v);
      return false;
    }
    if (hit) {
      correct();
      return false;
    }
    j.moveAt = now;
    j.speed = clamp(speed, 0, JET.max);
    if (alt > 3) j.airborne = true;
    v.x = m.x;
    v.y = j.airborne ? m.y : heliGround(map, m.x, m.z);
    v.z = m.z;
    v.rotY = m.rotY;
    v.tilt = clamp(m.tilt ?? 0, -WAR_JET.pitchMax, WAR_JET.pitchMax);
    v.roll = clamp(m.roll ?? 0, -1.3, 1.3);
    v.moving = m.moving;
    // Ngoài 900 m client tự quay đầu; cố bay tiếp quá 1.000 m thì đẩy về.
    const d = Math.hypot(v.x, v.z);
    if (d > WAR_JET.hardLimit) {
      v.x *= WAR_JET.hardLimit / d;
      v.z *= WAR_JET.hardLimit / d;
      correct();
    }
    return true;
  }

  /** Phi công còn bay được, đang trong trận. */
  private pilot(pid: string): { j: JetSlot; vid: string; v: VehicleState } | null {
    const p = this.room.state.players.get(pid);
    const vid = p?.vehicle ?? "";
    const v = vid ? this.room.state.vehicles.get(vid) : undefined;
    const j = this.slotOf(vid);
    return p && p.alive && v && j && v.kind === "jet" && v.driver === pid && v.hp > 0 && this.room.fighting() ? { j, vid, v } : null;
  }

  /** Pháo: phi công dò trúng trên máy mình (đã gồm độ toả), server kiểm đầu nòng, hướng mũi, nhịp, nhiệt. */
  cannon(pid: string, vid: string, v: VehicleState, m: VehicleGunMessage) {
    const mine = this.pilot(pid);
    if (!mine || mine.vid !== vid) return;
    const { j } = mine;
    const now = Date.now();
    if (now < j.gunAt || now < j.jamUntil) return;
    const l = Math.hypot(m.d[0], m.d[1], m.d[2]);
    if (l < 1e-6) return;
    const d: [number, number, number] = [m.d[0] / l, m.d[1] / l, m.d[2] / l];
    const nose = jetNose(v);
    // Máy bay 80 m/s: gói bắn đi trước gói vị trí, nới rộng.
    if (Math.hypot(m.o[0] - v.x, m.o[1] - v.y, m.o[2] - v.z) > 45 || d[0] * nose[0] + d[1] * nose[1] + d[2] * nose[2] < Math.cos(0.25)) return;
    const c = WAR_JET.cannon;
    // Nguội khi ngừng bắn quá 150 ms; đầy nhiệt thì kẹt đủ `cooldown` giây rồi nguội hẳn.
    const idle = Math.max(0, now - j.gunAt - 150) / 1000;
    j.heat = j.jamUntil ? 0 : Math.max(0, j.heat - idle / c.cooldown);
    j.jamUntil = 0;
    j.heat += c.gap / c.overheat;
    if (j.heat >= 1 - 1e-9) j.jamUntil = now + c.cooldown * 1000;
    j.gunAt = now + c.gap * 1000 * 0.8;
    v.heat = Math.min(100, Math.round(j.heat * 100));
    v.jam = j.jamUntil > 0;
    this.room.shootRays(pid, JET_CANNON_WEAPON, [m.o[0], m.o[1], m.o[2]], [d], m.hits, false, vid);
  }

  /** Thả bom hay phóng tên lửa (tin jetFire). */
  fire(pid: string, m: JetFireMessage) {
    const mine = this.pilot(pid);
    if (!mine) return;
    const { j, vid, v } = mine;
    const now = Date.now();
    const o: [number, number, number] = [v.x, v.y - 0.5, v.z];
    if (m.w === "bomb") {
      if (!j.airborne || v.bombs <= 0 || now < j.bombAt) return;
      j.bombAt = now + JET_BOMB.gap * 1000 * 0.85;
      v.bombs -= 1;
      this.vehicles.launch(pid, o, jetNose(v), clamp(j.speed, JET.min, JET.max), JET_BOMB, JET_BOMB_WEAPON.id, vid, undefined, JET_BOMB.range, JET_BOMB.fuse);
      return;
    }
    const air = this.vehicles.air;
    if (v.rockets <= 0 || now < j.missileAt || air.lockOf(pid)?.vid !== m.target || !air.lockReadyFor(pid)) return;
    j.missileAt = now + JET_MISSILE.gap * 1000;
    // Phóng trước rồi mới trừ: kiểm khoá bên trong đòi còn tên lửa (quả cuối cũng phải đuổi được).
    air.fireMissile(pid, o, jetNose(v), "jetmissile", vid);
    v.rockets -= 1;
  }

  /** Phi công `pid` có khoá được xe bay địch `vid` không: còn tên lửa, trong tầm, trong nón trước mũi, không bị đồi che. */
  canLock(pid: string, vid: string): boolean {
    const mine = this.pilot(pid);
    const t = this.room.state.vehicles.get(vid);
    if (!mine || !t || vid === mine.vid || mine.v.rockets <= 0 || t.team === mine.v.team) return false;
    const { v } = mine;
    const map = this.room.map;
    if (t.y - heliGround(map, t.x, t.z) < 3) return false;
    const dx = t.x - v.x;
    const dy = t.y - v.y;
    const dz = t.z - v.z;
    const dist = Math.hypot(dx, dy, dz);
    if (dist < 1 || dist > JET_MISSILE.range) return false;
    const d: [number, number, number] = [dx / dist, dy / dist, dz / dist];
    const nose = jetNose(v);
    if (d[0] * nose[0] + d[1] * nose[1] + d[2] * nose[2] < Math.cos(JET_MISSILE.cone)) return false;
    return raycastTerrain(map.world, [v.x, v.y + 1, v.z], d, dist - 5) >= dist - 5;
  }

  tick(dt: number) {
    const s = this.room.state;
    const map = this.room.map;
    if (s.phase !== "battle") return;
    const now = Date.now();
    for (const j of this.slots) {
      const v = s.vehicles.get(j.vid);
      if (!v || v.hp <= 0) {
        // Xác rơi xuống đất; hết giờ chờ thì có máy mới (xác đã dọn).
        if (v) v.y = Math.max(heliGround(map, v.x, v.z), v.y - 30 * dt);
        j.wait += dt;
        if (!v && j.wait >= WAR_JET.respawn && s.settings.vehiclesEnabled) this.spawn(j);
        continue;
      }
      if (j.jamUntil && now >= j.jamUntil) {
        j.jamUntil = 0;
        j.heat = 0;
      }
      if (v.heat) {
        const idle = Math.max(0, now - j.gunAt - 150) / 1000;
        v.heat = Math.round(Math.max(0, j.jamUntil ? j.heat : j.heat - idle / WAR_JET.cannon.cooldown) * 100);
        v.jam = j.jamUntil > 0;
      }
      if (!j.airborne) continue;
      const driver = v.driver ? s.players.get(v.driver) : undefined;
      // Không người lái, hay người chơi mất mạng lưới quá 1 s: máy chúc mũi bay thẳng (không treo giữa trời).
      if (!driver || (!driver.bot && now - j.moveAt > 1000)) {
        const speed = Math.max(JET.min, j.speed);
        const n = warJetStep({ x: v.x, y: v.y, z: v.z, yaw: v.rotY, pitch: -v.tilt, roll: -v.roll, speed }, v.rotY, driver ? 0 : -0.5, 0, dt);
        const hit = warJetSweep(map, v, n) || n.y - heliGround(map, n.x, n.z) <= 0.5 || Math.hypot(n.x, n.z) > WAR_JET.hardLimit;
        this.place(v, n);
        j.speed = n.speed;
        this.vehicles.syncCrew(v);
        if (hit) {
          this.crash(j.vid, v);
          continue;
        }
      }
      const base = map.war!.bases[j.side];
      const out = !!driver && Math.hypot(v.x, v.z) >= JET_REARM.range && v.x * base.x + v.z * base.z > 0;
      if (!out) {
        j.outside = 0;
        j.rearmed = false;
        continue;
      }
      j.outside += dt;
      if (!j.rearmed && j.outside >= JET_REARM.time) {
        j.rearmed = true;
        this.rearm(v);
        v.hp = Math.min(WAR_JET.hp, v.hp + WAR_JET.hp * JET_REARM.heal);
      }
    }
  }
}

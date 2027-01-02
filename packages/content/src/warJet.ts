// Máy bay phản lực của chiến trường ("jet"): mỗi phe một chiếc. Bay bằng `jetStep` của hải chiến (naval.ts, giữ nguyên
// hằng JET); ở đây là phần riêng trên đất liền: trần bay, chạy đà, biên vùng trời, kiểm gói vị trí, chỗ vào trận / đỗ.
// Bản C#: Core/Air/WarJet.cs. Gốc toạ độ ở đáy bánh, giữa thân.
//
// Quy ước đổi UnitPose → VehicleState / vehicleMove: rotY = yaw, tilt = −pitch (tilt dương là chúc xuống),
// roll = −roll (state: dương là nghiêng phải).

import { boxAt, type BattleMap } from "./battle.ts";
import { heliGround } from "./aircraft.ts";
import { WEAPON, type WeaponDef } from "./battleItems.ts";
import { JET, jetStep, type UnitPose } from "./naval.ts";

export const WAR_JET = {
  hp: 700,
  /** Nửa kích thước hộp thân (ngang, cao, dọc). */
  half: [1.2, 1.0, 7.2] as const,
  enter: 6,
  bulletFactor: 0.25,
  blastFactor: 0.8,
  pitchMax: 1,
  rollMax: 1.25,
  /** Trần bay (độ cao tuyệt đối, m). */
  ceiling: 260,
  /** Bán kính vùng trời tính từ tâm bản đồ: quá `warn` thì cảnh báo, quá `airspace` tự quay đầu, quá `hardLimit` bị đẩy về. */
  warn: 800,
  airspace: 900,
  hardLimit: 1000,
  liftSpeed: 50,
  /** Giây. */
  respawn: 120,
  bombs: 2,
  missiles: 2,
  flares: 2,
  /** `overheat`: giây bắn liên tục thì quá nhiệt; `cooldown`: giây nguội. */
  cannon: { gap: 0.08, damage: 18, range: 700, spread: 0.006, overheat: 2.5, cooldown: 3 },
  /** Chạy đà: gia tốc, phanh, trôi (m/s²), tốc độ quay mũi trên mặt đất (rad/s). */
  roll: { accel: 14, brake: 20, coast: 2, turn: 0.6 },
  /** Điểm vào trận: cách tâm (m), độ cao, tốc độ. */
  entry: { range: 650, alt: 120, speed: 80 },
} as const;

const clamp = (v: number, a: number, b: number) => Math.max(a, Math.min(b, v));

/** Một bước bay: `jetStep`, kẹp pitch ±1 và trần bay. Vừa nhấc bánh (đủ liftSpeed, đang tăng ga) thì mũi không bị chúi. */
export function warJetStep(pose: UnitPose, wantYaw: number, wantPitch: number, throttle: number, dt: number): UnitPose {
  const n = jetStep(pose, wantYaw, clamp(wantPitch, -WAR_JET.pitchMax, WAR_JET.pitchMax), throttle, dt);
  // jetStep coi dưới 54 m/s là thiếu tốc: ở 50–54 m/s sẽ dúi mũi xuống đường băng.
  const lifting = throttle > 0 && pose.speed >= WAR_JET.liftSpeed && wantPitch > pose.pitch;
  let pitch = clamp(lifting ? Math.max(n.pitch, pose.pitch) : n.pitch, -WAR_JET.pitchMax, WAR_JET.pitchMax);
  let pitchRate = n.pitchRate ?? 0;
  let y = pose.y + Math.sin(pitch) * n.speed * dt;
  if (y >= WAR_JET.ceiling) {
    y = WAR_JET.ceiling;
    pitch = Math.min(pitch, 0);
    pitchRate = Math.min(pitchRate, 0);
  }
  return { ...n, y, pitch, pitchRate };
}

/** Chạy đà trên đường băng (`steer` dương là rẽ phải). y giữ nguyên (người gọi đặt y = heliGround); đủ `liftSpeed` thì gọi `warJetStep` để nhấc mũi. */
export function warJetRoll(pose: UnitPose, throttle: number, steer: number, dt: number): UnitPose {
  const r = WAR_JET.roll;
  const t = clamp(throttle, -1, 1);
  const a = t > 0 ? t * r.accel : t < 0 ? t * r.brake : -r.coast;
  const speed = clamp(pose.speed + a * dt, 0, JET.max);
  const yaw = pose.yaw - clamp(steer, -1, 1) * r.turn * Math.min(1, 0.3 + speed / 15) * dt;
  return { x: pose.x + Math.sin(yaw) * speed * dt, y: pose.y, z: pose.z + Math.cos(yaw) * speed * dt, yaw, pitch: 0, roll: 0, speed, yawRate: 0, pitchRate: 0 };
}

/** 0 trong vùng trời, 1 cảnh báo, 2 phải tự quay đầu. */
export function warJetBounds(x: number, z: number): 0 | 1 | 2 {
  const d = Math.hypot(x, z);
  return d > WAR_JET.airspace ? 2 : d > WAR_JET.warn ? 1 : 0;
}

/** Điểm (gốc máy bay) có đâm đất, nhà hay thân cây lớn không (chỉ xét trục thân, không xét sải cánh). */
export function warJetBlocked(map: BattleMap, x: number, y: number, z: number): boolean {
  const ground = heliGround(map, x, z);
  if (y < ground - 0.5) return true;
  if (boxAt(map.index, x, y + 1, z, 0.5)) return true;
  if (y > ground + 25) return false;
  const trees = map.world.trees;
  for (let i = 0; i < trees.length; i++) {
    const t = trees[i]!;
    if (t.height >= 5 && Math.abs(t.x - x) < 1.5 && Math.abs(t.z - z) < 1.5 && !map.treeDead?.[i] && y < heliGround(map, t.x, t.z) + t.height) return true;
  }
  return false;
}

type Point = { x: number; y: number; z: number };

/** Gói vị trí có hợp tốc độ và trần bay không (`elapsed` giây từ gói nhận trước). Cả hai đầu sát đất là đang chạy đà. */
export function warJetSpeedOk(map: BattleMap, prev: Point, next: Point, elapsed: number): boolean {
  const dist = Math.hypot(next.x - prev.x, next.y - prev.y, next.z - prev.z);
  // Nới trễ mạng: gói dồn cục hay đến chậm làm `elapsed` lệch.
  if (dist > JET.max * 1.3 * elapsed + 8 || next.y > WAR_JET.ceiling + 1) return false;
  const low = (p: Point) => p.y - heliGround(map, p.x, p.z) < 1.5;
  return (low(prev) && low(next)) || dist >= JET.min * 0.5 * elapsed - 8;
}

/** Đoạn bay prev → next có đâm đất, nhà, cây không (dò mỗi 3 m). */
export function warJetSweep(map: BattleMap, prev: Point, next: Point): boolean {
  const dx = next.x - prev.x;
  const dy = next.y - prev.y;
  const dz = next.z - prev.z;
  const n = Math.max(1, Math.ceil(Math.hypot(dx, dy, dz) / 3));
  for (let k = 1; k <= n; k++) if (warJetBlocked(map, prev.x + (dx * k) / n, prev.y + (dy * k) / n, prev.z + (dz * k) / n)) return true;
  return false;
}

/** Server kiểm một gói vị trí của phi công: tốc độ, trần bay, không xuyên vật cản. */
export function warJetMoveOk(map: BattleMap, prev: Point, next: Point, elapsed: number): boolean {
  return warJetSpeedOk(map, prev, next, elapsed) && !warJetSweep(map, prev, next);
}

/** Cất cánh thử từ đầu bắc đường băng (chạy đà rồi leo 3 s) có thông không. */
export function runwayClear(map: BattleMap, strip: { x: number; z1: number }): boolean {
  const z = strip.z1 - WAR_JET.half[2] - 2;
  let p: UnitPose = { x: strip.x, y: heliGround(map, strip.x, z), z, yaw: Math.PI, pitch: 0, roll: 0, speed: 0 };
  for (let k = 0, climb = 0; k < 600 && climb < 90; k++) {
    let n: UnitPose;
    if (climb === 0 && p.speed < WAR_JET.liftSpeed) {
      n = warJetRoll(p, 1, 0, 1 / 30);
      n.y = heliGround(map, n.x, n.z);
    } else {
      n = warJetStep(p, Math.PI, 0.4, 1, 1 / 30);
      climb++;
    }
    if (warJetSweep(map, p, n)) return false;
    p = n;
  }
  return true;
}

// ---------------------------------------------------------------------------- vũ khí

/** Bom: nổ bán kính, sát thương người ở tâm, vào xe; rơi ít nhất `fuse` giây (bộ binh kịp thấy), giãn cách `gap` giây. */
export const JET_BOMB = { radius: 8, damage: 140, armor: 450, fuse: 1.2, gap: 0.5, range: 900 } as const;
/** Tên lửa không đối không: tầm khoá, nón khoá quanh mũi (rad), giãn cách (s). Đạn bay như IGLA (MISSILE). */
export const JET_MISSILE = { range: 600, cone: 0.35, gap: 1 } as const;

const jetWeapon = (def: WeaponDef): WeaponDef => {
  if (!WEAPON.has(def.id)) (WEAPON as Map<string, WeaponDef>).set(def.id, def);
  return def;
};
export const JET_BOMB_WEAPON = jetWeapon({ ...WEAPON.get("rpg7")!, id: "jetbomb", name: "Bom máy bay", velocity: WAR_JET.entry.speed, range: JET_BOMB.range, price: 0, rare: true, boost: undefined, explosive: { radius: JET_BOMB.radius, damage: JET_BOMB.damage, armor: JET_BOMB.armor } });
export const JET_CANNON_WEAPON = jetWeapon({ ...WEAPON.get("m249")!, id: "jetcannon", name: "Pháo máy bay", damage: WAR_JET.cannon.damage, range: WAR_JET.cannon.range, velocity: 900, rpm: Math.round(60 / WAR_JET.cannon.gap), hipSpread: WAR_JET.cannon.spread, adsSpread: WAR_JET.cannon.spread, price: 0, rare: true });

/** Điểm vào trận từ rìa phía nhà, mũi hướng về tâm bản đồ. Chỉ gọi trên bản đồ chiến trường. */
export function jetEntry(map: BattleMap, team: "blue" | "red"): UnitPose {
  const base = map.war!.bases[team];
  const d = Math.hypot(base.x, base.z) || 1;
  const e = WAR_JET.entry;
  const x = (base.x / d) * e.range;
  const z = (base.z / d) * e.range;
  return { x, y: e.alt, z, yaw: Math.atan2(-x, -z), pitch: 0, roll: 0, speed: e.speed, yawRate: 0, pitchRate: 0 };
}

/**
 * Chỗ đỗ. Phe đang giữ cứ điểm sân bay (`map.war.airfield.flag`): đầu bắc đường băng (z1), mũi hướng −z, tự cất cánh
 * (`runway` true). Không thì đỗ cạnh sân trực thăng nhà, lên ghế là vào trận bằng `jetEntry`.
 */
export function jetPark(map: BattleMap, team: "blue" | "red", ownsAirfield: boolean): { x: number; y: number; z: number; rotY: number; runway: boolean } {
  const war = map.war!;
  const strip = war.airfield;
  // Đường băng còn vướng (xác máy bay, dốc gỗ) thì đỗ cạnh sân trực thăng như không có.
  if (strip && ownsAirfield && runwayClear(map, strip)) {
    // Đầu bắc: đầu nam của đường băng Điện Biên trèo lên vòng núi (đất cao tới 11 m), không chạy đà được.
    const z = strip.z1 - WAR_JET.half[2] - 2;
    return { x: strip.x, y: heliGround(map, strip.x, z), z, rotY: Math.PI, runway: true };
  }
  const pad = war.helipads[team];
  const x = pad.x + Math.cos(pad.rotY) * 16;
  const z = pad.z - Math.sin(pad.rotY) * 16;
  return { x, y: heliGround(map, x, z), z, rotY: pad.rotY, runway: false };
}

import { caliberOf, type Caliber } from "./ballistics.ts";
import { bulletEnergy, falloff, type WeaponDef } from "./battleItems.ts";
import { leanShift, proneParts, rightOf, LEAN, type BodyPose } from "./squad.ts";

// Sát thương đạn vào người theo bộ phận và năng lượng còn lại (SERVER-RULES-1209). Server tính sát thương bằng các hàm ở
// đây; TenTides.Core (Unity, Core/Combat/Wounds.cs) port y hệt để client đoán trước và để test đối chiếu.

type V3 = readonly [number, number, number];

/** Bộ phận trúng đạn: đầu, cổ, ngực, bụng, tay, chân. */
export const HIT_ZONES = ["head", "neck", "chest", "stomach", "arm", "leg"] as const;
export type HitZone = (typeof HIT_ZONES)[number];

/**
 * Hệ số sát thương theo bộ phận (so với `damage` của súng, là sát thương vào ngực) và cỡ đạn. Đầu dùng `headshot` của
 * từng súng (đã cân bằng theo bảng sát thương đầu); cổ không quá đầu. Đạn nặng (7.62 / .300) xé tay chân nặng hơn đạn
 * súng lục; viên chì shotgun toả đều nên chênh lệch giữa các phần nhỏ hơn.
 */
export const ZONE_MULT: Record<Caliber, Record<Exclude<HitZone, "head">, number>> = {
  heavy: { neck: 1.6, chest: 1, stomach: 0.95, arm: 0.7, leg: 0.8 },
  rifle: { neck: 1.5, chest: 1, stomach: 0.9, arm: 0.6, leg: 0.7 },
  light: { neck: 1.4, chest: 1, stomach: 0.85, arm: 0.55, leg: 0.6 },
  pellet: { neck: 1.3, chest: 1, stomach: 0.9, arm: 0.7, leg: 0.75 },
};

/**
 * Ranh giới các bộ phận khi đứng (m, tính từ chân): cổ từ `neck` lên tới đáy đầu, ngực từ `chest`, bụng từ `stomach`,
 * dưới nữa là chân. Tay: điểm trúng lệch ngang khỏi trục thân quá `arm` m, ở độ cao từ `armLow` lên. Ngồi xổm thì co
 * theo hông và đầu (`standEquivalent`). Nằm sấp: đo dọc trục thân từ vai về gót (`prone*`).
 */
export const ZONE_GEOMETRY = {
  neck: 1.4,
  chest: 1.08,
  stomach: 0.88,
  arm: 0.2,
  armLow: 0.88,
  /** Nằm sấp: ngực tới `proneChest` m sau vai, bụng tới `proneStomach` m, sau nữa là chân; trước vai là cổ (gần đầu) hoặc tay. */
  proneChest: 0.35,
  proneStomach: 0.6,
  proneNeck: 0.3,
} as const;

/** Độ cao chuẩn khi đứng ứng với độ cao `h` (m, từ chân) ở tư thế ngồi xổm: co dưới hông theo hông, trên hông theo đầu. */
function standEquivalent(h: number, crouch: boolean): number {
  if (!crouch) return h;
  const hipS = LEAN.hipY.stand;
  const hipC = LEAN.hipY.crouch;
  if (h <= hipC) return (h * hipS) / hipC;
  return hipS + ((h - hipC) * (1.62 - hipS)) / (1.12 - hipC);
}

/**
 * Bộ phận trúng của điểm `p` (đã nằm trên đường đạn, đã qua `checkBodyPoint`) trên thân người tư thế `b`. `head` là kết
 * quả trúng đầu của `checkBodyPoint` (client khai, server xác nhận): đúng thì là đầu, không thì chia phần còn lại.
 */
export function hitZone(p: V3, b: BodyPose, head: boolean): HitZone {
  if (head) return "head";
  const G = ZONE_GEOMETRY;
  if (b.prone) {
    const { head: hc, c } = proneParts(b);
    // Trục thân từ vai (c) về gót: hướng ngược mặt nhìn.
    const fx = Math.sin(b.rotY);
    const fz = Math.cos(b.rotY);
    const back = -((p[0] - c[0]) * fx + (p[2] - c[2]) * fz);
    if (back < 0) return Math.hypot(p[0] - hc[0], p[1] - hc[1], p[2] - hc[2]) < G.proneNeck ? "neck" : "arm";
    if (back < G.proneChest) return "chest";
    if (back < G.proneStomach) return "stomach";
    return "leg";
  }
  const h = p[1] - b.y;
  const sh = leanShift(b.rotY, b.lean ?? 0, b.crouch, h);
  const [rx, rz] = rightOf(b.rotY);
  const side = Math.abs((p[0] - b.x - sh[0]) * rx + (p[2] - b.z - sh[2]) * rz);
  const e = standEquivalent(h, b.crouch);
  if (side > G.arm && e >= G.armLow) return "arm";
  if (e >= G.neck) return "neck";
  if (e >= G.chest) return "chest";
  if (e >= G.stomach) return "stomach";
  return "leg";
}

/** Súng bắn tỉa: tay, chân luôn mất chừng này máu (trong tầm hiệu quả), bất kể sát thương thân. */
export const SNIPER_LIMB = 90;

/**
 * Sức phá tường, vỏ xe, cây của một viên: súng thường lấy `damage`; bắn tỉa giữ mức phá cũ (trước khi tăng sát thương
 * người), nên một phát bắn tỉa không phá nhà, xe dễ hơn trước.
 */
export const SNIPER_BREAK: Readonly<Record<string, number>> = { kar98k: 79, awm: 105 };
export const breakDamage = (def: Pick<WeaponDef, "id" | "damage">): number => SNIPER_BREAK[def.id] ?? def.damage;

/** Hệ số sát thương của bộ phận `zone` với súng `def`. */
export function zoneMult(def: Pick<WeaponDef, "ammo" | "pellets" | "headshot" | "class" | "damage">, zone: HitZone): number {
  if (zone === "head") return def.headshot;
  if (def.class === "sniper" && (zone === "arm" || zone === "leg")) return SNIPER_LIMB / def.damage;
  const m = ZONE_MULT[caliberOf(def)][zone];
  return zone === "neck" ? Math.min(def.headshot, m) : m;
}

/** Giáp nào đỡ bộ phận này: mũ cho đầu, áo giáp cho ngực và bụng; cổ, tay, chân không có gì đỡ. */
export function zoneArmor(zone: HitZone): "helmet" | "vest" | null {
  if (zone === "head") return "helmet";
  if (zone === "chest" || zone === "stomach") return "vest";
  return null;
}

/**
 * Đạn còn ít nhất chừng này phần động năng đầu nòng thì gây đủ sát thương; ít hơn thì sát thương theo căn bậc hai năng
 * lượng còn lại so với mốc này (đạn chậm hẳn thì vết thương nông hơn). Với lực cản BULLET_DRAG, đạn 5.56 giữ đủ tới
 * ~220 m, 7.62x39 ~170 m, súng lục ~110 m.
 */
export const ENERGY_FULL = 0.7;

/** Hệ số sát thương theo năng lượng còn lại ở quãng `s` (1 khi còn ≥ ENERGY_FULL). */
export function energyFactor(velocity: number, s: number): number {
  const e = bulletEnergy(velocity, s);
  return e >= ENERGY_FULL ? 1 : Math.sqrt(e / ENERGY_FULL);
}

/**
 * Hệ số sát thương theo cự ly: tầm hiệu quả của súng (`falloff`: đạn tản, mất ổn định ngoài tầm) nhân năng lượng còn
 * lại (`energyFactor`). Dùng cho người, vỏ xe, tường.
 */
export function damageAt(def: Pick<WeaponDef, "range" | "velocity">, s: number): number {
  return falloff(def, s) * energyFactor(def.velocity, s);
}

/** Sát thương một viên trúng bộ phận `zone` ở quãng `s`, đã qua các lớp xuyên còn `through` phần (trước giáp). */
export function shotDamage(def: WeaponDef, s: number, zone: HitZone, through = 1): number {
  return def.damage * damageAt(def, s) * zoneMult(def, zone) * through;
}

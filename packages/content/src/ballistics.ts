import type { BattleBox, BoxIndex, BoxMat } from "./battle.ts";
import type { WeaponDef } from "./battleItems.ts";

// Đạn gặp vật cản: xuyên qua tấm mỏng (tuỳ vật liệu và cỡ đạn) hay nảy đi (bắn sượt vào kim loại, bê tông).
// Client (Shooter: lỗ đạn, tia lửa, báo trúng) và server (BattleRoom.fire: kiểm tra trúng, tính sát thương) cùng gọi các
// hàm ở đây với cùng khối hộp của bản đồ, nên quyết định xuyên / nảy khớp nhau ở hai bên.

/**
 * Cỡ đạn theo sức xuyên: `heavy` đạn 7.62 / .300 (AKM, SKS, Kar98k, AWM, DP-28), `rifle` đạn 5.56, `light` đạn súng lục
 * và tiểu liên (9mm, .45), `pellet` từng viên chì shotgun.
 */
export type Caliber = "heavy" | "rifle" | "light" | "pellet";

export function caliberOf(def: Pick<WeaponDef, "ammo" | "pellets">): Caliber {
  if (def.pellets > 1 || def.ammo === "12g") return "pellet";
  if (def.ammo === "762" || def.ammo === "300") return "heavy";
  if (def.ammo === "556") return "rifle";
  return "light";
}

/**
 * Sức xuyên của cỡ đạn (SERVER-RULES-1209), đo bằng mét "gỗ tương đương": đạn đi qua vật liệu tốn sức xuyên bằng
 * quãng đi trong vật liệu nhân hệ số cứng của vật liệu (`PEN_MAT`); tốn quá sức xuyên thì găm lại. 7.62 / .300 khoẻ
 * nhất, 5.56 sau đó, đạn súng lục / tiểu liên yếu, viên chì shotgun yếu nhất.
 */
export const PEN_THICK: Record<Caliber, number> = { heavy: 0.75, rifle: 0.6, light: 0.3, pellet: 0.15 };

/** Tấm kim loại mỏng hơn chừng này (m) là tôn, vách thép mỏng: súng trường xuyên được. */
export const SHEET_METAL = 0.12;

/**
 * Hệ số cứng của vật liệu khi đạn xuyên (SERVER-RULES-1209). `perM`: mỗi mét đi trong vật liệu tốn chừng ấy mét gỗ
 * tương đương. `fixed`: tấm mỏng thật (tôn, biển báo) mà hộp trên bản đồ vẽ dày hơn thật, nên tốn cố định chừng ấy, bất
 * kể hộp dày bao nhiêu. Vật liệu không có ở đây (bê tông dày, đá, bao cát, thép dày, thân tàu, đường, lưới rào) chặn hẳn;
 * lưới rào thì đạn vốn bay qua (`bulletPasses`). Tường trên bản đồ dày 0,25 m: gỗ, vữa thì súng trường, súng lục xuyên (yếu đi),
 * viên chì chỉ qua vách gỗ mỏng hơn; gạch chỉ đạn 7.62 / .300 qua được; bê tông 0,25 m không đạn nào qua (tấm 10 cm thì đạn nặng qua, yếu hẳn).
 */
export const PEN_MAT: Partial<Record<BoxMat | "sheet", { perM?: number; fixed?: number }>> = {
  wood: { perM: 0.6 },
  plaster: { perM: 1 },
  roof: { perM: 1.5 },
  brick: { perM: 2.6 },
  concrete: { perM: 6.5 },
  sign: { fixed: 0.08 },
  sheet: { fixed: 0.2 },
};

/** Vật liệu của khối khi xét xuyên đạn (kim loại đủ mỏng là "tôn"). */
function penMat(b: BattleBox): BoxMat | "sheet" {
  if ((b.mat === "metal" || b.mat === "rust" || b.mat === "container") && Math.min(b.w, b.h, b.d) <= SHEET_METAL) return "sheet";
  return b.mat;
}

/** Sức xuyên (mét gỗ tương đương) đạn tốn khi đi `thick` mét trong khối `b`; Infinity nếu vật liệu chặn hẳn. */
export function penCost(b: BattleBox, thick: number): number {
  const m = PEN_MAT[penMat(b)];
  if (!m) return Infinity;
  return m.fixed ?? (m.perM ?? Infinity) * Math.max(0, thick);
}

/**
 * Phần sát thương còn lại khi đạn cỡ `cal` xuyên qua khối `b` dày `thick` mét theo đường đạn (0: đạn găm lại). Đạn mất
 * động năng đúng bằng phần sức xuyên đã tốn, sát thương theo căn bậc hai năng lượng còn lại: √(1 − tốn / sức xuyên).
 */
export function penetration(b: BattleBox, cal: Caliber, thick: number): number {
  const cost = penCost(b, thick);
  const cap = PEN_THICK[cal];
  if (!(cost < cap)) return 0;
  return Math.sqrt(1 - cost / cap);
}

/** Khối này có thể cho đạn cỡ `cal` xuyên không, bất kể độ dày (tấm cố định thì xét luôn sức xuyên). */
export function penetrableBy(b: BattleBox, cal: Caliber): boolean {
  const m = PEN_MAT[penMat(b)];
  if (!m) return false;
  return m.fixed === undefined || m.fixed < PEN_THICK[cal];
}

// ---------------------------------------------------------------------------- đạn nảy

/**
 * Đạn nảy: bắn sượt (góc giữa đường đạn và mặt phẳng nhỏ hơn `metal` độ) vào kim loại thì nảy đi tóe lửa, bê tông, đá,
 * đường nhựa thì góc phải sượt hơn (`hard`). Viên nảy bay thẳng tối đa `range` mét nữa, sát thương còn `damage` phần.
 */
export const RICOCHET = { metal: 15, hard: 8, range: 25, damage: 0.5 } as const;

/** Góc sượt tối đa (radian) để đạn nảy trên vật liệu này; 0 là không nảy. */
export function ricochetLimit(mat: BoxMat): number {
  if (mat === "metal" || mat === "container" || mat === "hull" || mat === "rust" || mat === "sign") return (RICOCHET.metal * Math.PI) / 180;
  if (mat === "concrete" || mat === "stone" || mat === "road") return (RICOCHET.hard * Math.PI) / 180;
  return 0;
}

/** Pháp tuyến (hướng ra ngoài) của mặt khối `i` gần điểm `p` nhất (điểm đạn chạm, toạ độ thế giới). */
export function boxNormalAt(index: BoxIndex, i: number, p: readonly [number, number, number]): [number, number, number] {
  const b = index.boxes[i]!;
  const a = index.axes;
  const k = i * 9;
  const rx = p[0] - b.x;
  const ry = p[1] - b.y;
  const rz = p[2] - b.z;
  let best = -Infinity;
  let axis = 0;
  let sign = 1;
  for (let j = 0; j < 3; j++) {
    const o = k + j * 3;
    const l = rx * a[o]! + ry * a[o + 1]! + rz * a[o + 2]!;
    const half = (j === 0 ? b.w : j === 1 ? b.h : b.d) / 2;
    // Mặt gần nhất: toạ độ cục bộ sát nửa cạnh nhất (điểm chạm nằm trên mặt nào thì khoảng cách tới mặt đó ≈ 0).
    const q = Math.abs(l) - half;
    if (q > best) {
      best = q;
      axis = j;
      sign = l >= 0 ? 1 : -1;
    }
  }
  const o = k + axis * 3;
  return [a[o]! * sign, a[o + 1]! * sign, a[o + 2]! * sign];
}

/**
 * Đạn theo hướng `d` (vector đơn vị) chạm khối `i` ở điểm `p`: có nảy không, nảy theo hướng nào (phản xạ gương qua mặt
 * khối, hoàn toàn tất định để server tính lại đúng như client). Trả null nếu găm lại.
 */
export function ricochet(
  index: BoxIndex,
  i: number,
  p: readonly [number, number, number],
  d: readonly [number, number, number],
): { d: [number, number, number]; n: [number, number, number]; mult: number } | null {
  const b = index.boxes[i];
  if (!b) return null;
  const limit = ricochetLimit(b.mat);
  if (limit <= 0) return null;
  const n = boxNormalAt(index, i, p);
  const dn = d[0] * n[0] + d[1] * n[1] + d[2] * n[2];
  // Đạn phải đi vào mặt (dn < 0) và sượt dưới góc giới hạn: sin(góc sượt) = |d·n|.
  if (dn >= 0 || -dn >= Math.sin(limit)) return null;
  const r: [number, number, number] = [d[0] - 2 * dn * n[0], d[1] - 2 * dn * n[1], d[2] - 2 * dn * n[2]];
  const l = Math.hypot(r[0], r[1], r[2]) || 1;
  return { d: [r[0] / l, r[1] / l, r[2] / l], n, mult: RICOCHET.damage };
}

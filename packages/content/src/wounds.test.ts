import { describe, expect, it } from "vitest";
import { ARMOR, HELMETS, WEAPON, bulletDragOf, bulletEnergy, bulletSpeed, bulletTime, falloff, type WeaponDef } from "./battleItems.ts";
import { ENERGY_FULL, ZONE_MULT, damageAt, energyFactor, hitZone, shotDamage, zoneArmor, zoneMult, WOUND, WOUND_BITS, bleedLevel, canClimb, canJump, canSprint, canTwoHand, hitSide, woundReload, woundSpeed, woundSway, type HitZone } from "./wounds.ts";
import type { BodyPose } from "./squad.ts";

// Luật bắn 09/12 (docs/SERVER-RULES-1209.md): lực cản, sát thương theo bộ phận, cân bằng TTK súng trường ở 50 m.

const W = (id: string): WeaponDef => WEAPON.get(id)!;
const stand: BodyPose = { x: 0, y: 0, z: 0, rotY: 0, crouch: false, prone: false };

describe("lực cản đạn", () => {
  it("tốc độ giảm theo hàm mũ, đạn chậm cản nhiều hơn", () => {
    expect(bulletDragOf(300)).toBe(0.0016);
    expect(bulletDragOf(2000)).toBe(0.0007);
    expect(bulletDragOf(W("m416").velocity)).toBeLessThan(bulletDragOf(W("akm").velocity));
    // 5.56 880 m/s còn ~660 m/s ở 300 m (thật ≈ 640).
    expect(bulletSpeed(880, 300)).toBeGreaterThan(620);
    expect(bulletSpeed(880, 300)).toBeLessThan(700);
    expect(bulletEnergy(880, 300)).toBeCloseTo((bulletSpeed(880, 300) / 880) ** 2, 12);
  });

  it("thời gian bay lâu hơn bay đều, khớp đạo hàm 1/v(s)", () => {
    for (const v of [300, 715, 945]) {
      expect(bulletTime(v, 0)).toBe(0);
      expect(bulletTime(v, 200)).toBeGreaterThan(200 / v);
      const ds = 0.01;
      const vs = ds / (bulletTime(v, 150 + ds) - bulletTime(v, 150));
      expect(vs).toBeCloseTo(bulletSpeed(v, 150), 0);
    }
  });

  it("sát thương đủ khi còn ≥ ENERGY_FULL động năng, sau đó giảm theo căn năng lượng", () => {
    expect(energyFactor(880, 50)).toBe(1);
    const far = 600;
    expect(bulletEnergy(880, far)).toBeLessThan(ENERGY_FULL);
    expect(energyFactor(880, far)).toBeCloseTo(Math.sqrt(bulletEnergy(880, far) / ENERGY_FULL), 12);
    const awm = W("awm");
    expect(damageAt(awm, 400)).toBeCloseTo(falloff(awm, 400) * energyFactor(awm.velocity, 400), 12);
    expect(damageAt(awm, 400)).toBeLessThan(1);
    expect(damageAt(awm, 400)).toBeGreaterThan(0.75);
  });
});

describe("bộ phận trúng", () => {
  it("đứng: chia theo độ cao, lệch ngang là tay", () => {
    expect(hitZone([0, 1.6, 0.3], stand, true)).toBe("head");
    expect(hitZone([0, 1.43, 0.3], stand, false)).toBe("neck");
    expect(hitZone([0, 1.25, 0.3], stand, false)).toBe("chest");
    expect(hitZone([0, 0.95, 0.3], stand, false)).toBe("stomach");
    expect(hitZone([0, 0.5, 0.3], stand, false)).toBe("leg");
    // Mặt nhìn +z: vector phải là trục x; lệch 0,26 m ở ngang ngực là tay.
    expect(hitZone([0.26, 1.2, 0.1], stand, false)).toBe("arm");
    expect(hitZone([-0.26, 1.2, 0.1], stand, false)).toBe("arm");
    // Lệch theo hướng mặt (trước ngực) không phải tay.
    expect(hitZone([0, 1.2, 0.3], stand, false)).toBe("chest");
  });

  it("ngồi xổm co theo hông và đầu; nghiêng người thì trục thân lệch theo", () => {
    const crouch = { ...stand, crouch: true };
    expect(hitZone([0, 0.85, 0.3], crouch, false)).toBe("chest");
    expect(hitZone([0, 0.65, 0.3], crouch, false)).toBe("stomach");
    expect(hitZone([0, 0.4, 0.3], crouch, false)).toBe("leg");
    // Nghiêng phải hết cỡ: ngực lệch sang phải, điểm giữa thân lệch vẫn là ngực.
    const lean = { ...stand, lean: 1 };
    const right = -Math.cos(0);
    const k = (1.25 - 0.95) / (1.62 - 0.95);
    // Điểm cách trục đứng 0,33 m (đứng thẳng thì là tay) nhưng chỉ cách trục đã lệch 0,15 m: ngực.
    expect(hitZone([right * (0.4 * k + 0.15), 1.25, 0.3], lean, false)).toBe("chest");
    expect(hitZone([right * (0.4 * k + 0.15), 1.25, 0.3], stand, false)).toBe("arm");
  });

  it("nằm sấp: dọc trục từ vai về gót", () => {
    const prone = { ...stand, prone: true };
    expect(hitZone([0, 0.2, 0.4], prone, false)).toBe("chest");
    expect(hitZone([0, 0.2, 0.0], prone, false)).toBe("stomach");
    expect(hitZone([0, 0.2, -0.6], prone, false)).toBe("leg");
    expect(hitZone([0, 0.3, 0.6], prone, false)).toBe("neck");
    expect(hitZone([0.3, 0.2, 0.7], prone, false)).toBe("arm");
  });

  it("hệ số: đầu theo súng, cổ không quá đầu, tay chân nhẹ hơn, giáp chỉ đỡ ngực bụng", () => {
    for (const def of WEAPON.values()) {
      if (def.damage <= 0) continue;
      expect(zoneMult(def, "head")).toBe(def.headshot);
      expect(zoneMult(def, "neck")).toBeLessThanOrEqual(def.headshot);
      expect(zoneMult(def, "chest")).toBe(1);
      expect(zoneMult(def, "arm")).toBeLessThan(zoneMult(def, "stomach"));
      expect(zoneMult(def, "leg")).toBeLessThan(zoneMult(def, "stomach"));
    }
    expect(ZONE_MULT.heavy.arm).toBeGreaterThan(ZONE_MULT.light.arm);
    expect(zoneArmor("head")).toBe("helmet");
    expect(zoneArmor("chest")).toBe("vest");
    expect(zoneArmor("stomach")).toBe("vest");
    for (const z of ["neck", "arm", "leg"] as const) expect(zoneArmor(z)).toBeNull();
    expect(shotDamage(W("m416"), 50, "chest")).toBe(W("m416").damage);
  });
});

// ---------------------------------------------------------------------------- cân bằng: TTK súng trường ở 50 m

/** Phân bố trúng giả định khi bắn tâm người ở 50 m (đầu 10%, cổ 5%, ngực 35%, bụng 20%, tay 15%, chân 15%). */
const MIX: [HitZone, number][] = [["head", 0.1], ["neck", 0.05], ["chest", 0.35], ["stomach", 0.2], ["arm", 0.15], ["leg", 0.15]];

function rng(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** Số phát để hạ (100 máu), luật cũ (đầu / thân, giáp đỡ mọi phát vào thân) hoặc mới; giáp, mũ cấp 2 nếu `armored`. */
function shotsToKill(def: WeaponDef, d: number, rules: "old" | "new", zone: () => HitZone, armored: boolean): number {
  let hp = 100;
  let n = 0;
  let vest = armored ? 2 : 0;
  let vestHp = ARMOR[1].durability;
  let helm = armored ? 2 : 0;
  let helmHp = HELMETS[1].durability;
  while (hp > 0 && n < 100) {
    n++;
    const z = zone();
    let amt = rules === "old" ? def.damage * falloff(def, d) * (z === "head" ? def.headshot : 1) : shotDamage(def, d, z);
    const prot = rules === "old" ? (z === "head" ? "helmet" : "vest") : zoneArmor(z);
    if (prot === "helmet" && helm) {
      const b = amt * HELMETS[helm - 1]!.absorb;
      amt -= b;
      helmHp -= Math.round(b * 1.5);
      if (helmHp <= 0) helm = 0;
    } else if (prot === "vest" && vest) {
      const b = amt * ARMOR[vest - 1]!.absorb;
      amt -= b;
      vestHp -= Math.round(b * 1.5);
      if (vestHp <= 0) vest = 0;
    }
    hp -= Math.max(1, Math.round(amt));
  }
  return n;
}

/** Thời gian hạ trung bình (ms) theo phân bố MIX. */
function meanTtk(def: WeaponDef, d: number, rules: "old" | "new", armored: boolean): number {
  const r = rng(7);
  const pickZone = (): HitZone => {
    let u = r();
    for (const [z, p] of MIX) if ((u -= p) < 0) return z;
    return "leg";
  };
  const N = 4000;
  let total = 0;
  for (let i = 0; i < N; i++) total += shotsToKill(def, d, rules, pickZone, armored) - 1;
  return (total / N) * (60000 / def.rpm);
}

describe("cân bằng (TTK súng trường 50 m không đổi quá ±20%)", () => {
  for (const id of ["m416", "scar", "akm"]) {
    it(id, () => {
      const def = W(id);
      // Bắn trúng ngực liên tục: như cũ (đạn còn đủ năng lượng ở 50 m, ngực hệ số 1).
      expect(shotsToKill(def, 50, "new", () => "chest", false)).toBe(shotsToKill(def, 50, "old", () => "chest", false));
      for (const armored of [false, true]) {
        const before = meanTtk(def, 50, "old", armored);
        const after = meanTtk(def, 50, "new", armored);
        expect(after / before, `${id} giáp=${armored}`).toBeGreaterThan(0.8);
        expect(after / before, `${id} giáp=${armored}`).toBeLessThan(1.2);
      }
    });
  }
});

describe("vết thương (W30)", () => {
  const B = WOUND_BITS;
  it("hệ số theo bit", () => {
    expect([woundSpeed(0), woundSway(0), woundReload(0)]).toEqual([1, 1, 1]);
    expect(woundSpeed(B.legL)).toBe(WOUND.legSpeed);
    expect(woundSpeed(B.legL | B.legR)).toBe(WOUND.bothLegsSpeed);
    expect(woundSpeed(B.lostLegR | B.legL)).toBe(WOUND.lostLegSpeed);
    expect([woundSway(B.armL), woundReload(B.lostArmR)]).toEqual([WOUND.armSway, WOUND.armReload]);
    expect([canSprint(B.legL), canJump(B.legL), canJump(B.lostLegL)]).toEqual([false, true, false]);
    expect([canTwoHand(B.armL), canTwoHand(B.lostArmL), canClimb(B.lostArmR)]).toEqual([true, false, false]);
    expect(bleedLevel(2 << B.bleedShift)).toBe(2);
  });

  it("bên trúng là của người bị trúng, tay chân không có bên giữa, vùng không đổi", () => {
    // rotY = 0: mặt nhìn +z, bên phải là −x (rightOf).
    expect(hitSide([0.3, 1.2, 0], stand, "arm")).toBe(-1);
    expect(hitSide([-0.3, 1.2, 0], stand, "arm")).toBe(1);
    expect(hitSide([0.02, 1.2, 0], stand, "chest")).toBe(0);
    expect(hitSide([0, 0.4, 0], stand, "leg")).not.toBe(0);
    expect(hitZone([0.3, 1.2, 0], stand, false)).toBe("arm");
  });
});

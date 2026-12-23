import { describe, expect, it } from "vitest";
import { PlayerState } from "@tentides/protocol";
import { WEAPON, breakDamage, zoneMult } from "@tentides/content";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { receive } from "./kit.ts";
import { Vehicles } from "./vehicles.ts";

// Súng bắn tỉa lên đạn tay: một phát thân/đầu gục, chân 90 máu, giáp nặng cứu được một phát thân nhưng không cứu phát đầu.

type V3 = [number, number, number];
const Y = 260;

function shoot(gun: string, y: number, head: boolean, vest = 0, helmet = 0) {
  const room = new BattleRoom();
  room.broadcast = (() => {}) as typeof room.broadcast;
  room.state.battleMode = "solo";
  room.bots = new Bots(room);
  room.vehicles = new Vehicles(room);
  (room as unknown as { setupMap: (seed: number) => void }).setupMap(4242);
  room.state.phase = "battle";
  room.clientOf = (() => ({ send: () => {}, leave: () => {} })) as unknown as typeof room.clientOf;
  const mk = (id: string, at: V3, g?: string) => {
    const p = new PlayerState();
    p.name = id;
    p.created = true;
    p.alive = true;
    p.hp = 100;
    [p.x, p.y, p.z] = at;
    room.state.players.set(id, p);
    if (g) {
      receive(p.kit, g, []);
      p.kit.active = "primary1";
      p.kit.ammo.set(WEAPON.get(g)!.ammo, 30);
    }
    return p;
  };
  mk("shooter", [0, Y, 0], gun);
  const target = mk("target", [10, Y, 0]);
  target.rotY = -Math.PI / 2;
  if (vest) [target.kit.armor, target.kit.armorHp] = [vest, 250];
  if (helmet) [target.kit.helmet, target.kit.helmetHp] = [helmet, 230];
  const o: V3 = [0, Y + 1.5, 0];
  const aim: V3 = [head ? 10 : 9.7, Y + y, 0];
  const l = Math.hypot(aim[0] - o[0], aim[1] - o[1], aim[2] - o[2]);
  room.fire("shooter", gun, o, [[(aim[0] - o[0]) / l, (aim[1] - o[1]) / l, 0]], [{ target: "target", part: head ? "head" : "body", d: l, ray: 0 }]);
  return target;
}

describe.each(["kar98k", "awm"])("%s: bắn tỉa một phát", (gun) => {
  it("trúng thân (ngực, bụng) không giáp là gục", () => {
    expect(shoot(gun, 1.2, false).alive).toBe(false);
    expect(shoot(gun, 0.95, false).alive).toBe(false);
  });
  it("trúng cổ, đầu là gục, kể cả mũ cấp 3", () => {
    expect(shoot(gun, 1.42, false).alive).toBe(false);
    expect(shoot(gun, 1.62, true).alive).toBe(false);
    expect(shoot(gun, 1.62, true, 0, 3).alive).toBe(false);
  });
  it("trúng chân mất 90 máu", () => {
    const t = shoot(gun, 0.5, false);
    expect(t.alive).toBe(true);
    expect(t.hp).toBe(10);
  });
  it("áo giáp cấp 3 cứu được một phát thân, còn ít máu", () => {
    const t = shoot(gun, 1.2, false, 3);
    expect(t.alive).toBe(true);
    expect(t.hp).toBeGreaterThan(0);
    expect(t.hp).toBeLessThan(50);
  });
});

describe("sức phá của súng bắn tỉa", () => {
  it("không tăng theo sát thương người mới: giữ mức phá tường, xe cũ", () => {
    expect(breakDamage(WEAPON.get("kar98k")!)).toBe(79);
    expect(breakDamage(WEAPON.get("awm")!)).toBe(105);
    expect(breakDamage(WEAPON.get("m416")!)).toBe(WEAPON.get("m416")!.damage);
  });
});

describe("hệ số bộ phận của súng bắn tỉa", () => {
  it("tay, chân đúng 90 máu; súng khác không đổi", () => {
    for (const id of ["kar98k", "awm"]) {
      const d = WEAPON.get(id)!;
      expect(d.damage * zoneMult(d, "leg")).toBeCloseTo(90, 9);
      expect(d.damage * zoneMult(d, "arm")).toBeCloseTo(90, 9);
    }
    const akm = WEAPON.get("akm")!;
    expect(zoneMult(akm, "leg")).toBe(0.8); // đạn nặng: chân 0,8 như bảng cũ
  });
});

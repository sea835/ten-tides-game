import { describe, expect, it } from "vitest";
import { insideBox } from "@tentides/content";
import { PlayerState } from "@tentides/protocol";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { BOX_HEAL } from "./gadgets.ts";
import { Vehicles } from "./vehicles.ts";
import { War } from "./war.ts";

// Máy dùng khí tài qua cùng luật với người chơi; hộp đạn của Quân Nhu hồi máu đồng đội đã yên (thay lớp quân y).

function makeWar() {
  const room = new BattleRoom();
  room.broadcast = (() => {}) as typeof room.broadcast;
  room.state.battleMode = "war";
  room.bots = new Bots(room);
  room.vehicles = new Vehicles(room);
  room.war = new War(room);
  (room as unknown as { setupMap: (seed: number) => void }).setupMap(7);
  for (const id of ["u1", "u2", "u3"]) {
    const p = new PlayerState();
    p.name = id;
    p.created = true;
    room.state.players.set(id, p);
  }
  room.war.pickSide("u1", "blue");
  room.war.pickSide("u2", "red");
  room.war.pickSide("u3", "blue");
  room.state.bots = 4;
  (room as unknown as { startMatch: () => void }).startMatch();
  (room as unknown as { beginBattle: () => void }).beginBattle();
  for (const [id, q] of room.state.players) if (q.bot) room.state.players.delete(id);
  room.state.vehicles.clear();
  let t = 1_000_000;
  room.gadgets.now = () => t;
  return { room, advance: (ms: number) => (t += ms) };
}

/** Chỗ đất bằng, trống trong vài mét. */
function flat(room: BattleRoom): [number, number, number] {
  const w = room.map.world;
  for (let x = -200; x < 200; x += 7)
    for (let z = -200; z < 200; z += 9) {
      const h = w.heightAt(x, z);
      if (h < 1.5) continue;
      let ok = true;
      for (const [dx, dz] of [[-3, 0], [3, 0], [0, -3], [0, 3]]) if (Math.abs(w.heightAt(x + dx!, z + dz!) - h) > 0.15) ok = false;
      if (ok && !insideBox(room.map.index, x, h + 1, z, 3)) return [x, h, z];
    }
  throw new Error("không tìm được chỗ đất bằng");
}

function place(room: BattleRoom, id: string, at: [number, number, number], dx = 0) {
  const p = room.state.players.get(id)!;
  p.alive = true;
  p.vehicle = "";
  p.hp = 100;
  [p.x, p.y, p.z] = [at[0] + dx, at[1], at[2]];
  return p;
}

describe("máy dùng khí tài", () => {
  it("máy đặt hộp đạn không cần đổi món đang cầm; người chơi vẫn phải cầm khí tài; người thật không dùng đường của máy", () => {
    const { room } = makeWar();
    const at = flat(room);
    const p = place(room, "u1", at);
    room.gadgets.equip(p, "support");
    p.kit.active = "primary1";
    expect(room.gadgets.use("u1", { use: "ammobox" })).toBe(false);
    expect(room.gadgets.botUse("u1", { use: "ammobox" })).toBe(false);
    p.bot = true;
    expect(room.gadgets.ready(p, "u1", "ammobox")).toBe(true);
    expect(room.gadgets.botUse("u1", { use: "ammobox" })).toBe(true);
    expect(p.kit.active).toBe("primary1");
    // Cùng thời gian chờ như người chơi.
    expect(room.gadgets.ready(p, "u1", "ammobox")).toBe(false);
    expect(room.gadgets.botUse("u1", { use: "ammobox" })).toBe(false);
    // Lớp khác không có món đó.
    expect(room.gadgets.botUse("u1", { use: "syringe" })).toBe(false);
    room.onDispose();
  });
});

describe("hộp đạn kiêm trạm hồi máu", () => {
  it("đồng đội dưới 70 máu đứng trong 4 m, yên 2 s thì hồi 10 máu/giây tới 70; vừa đánh nhau hay phe kia thì không", () => {
    const { room, advance } = makeWar();
    const at = flat(room);
    const owner = place(room, "u1", at);
    owner.bot = true;
    room.gadgets.equip(owner, "support");
    expect(room.gadgets.botUse("u1", { use: "ammobox" })).toBe(true);
    const mate = place(room, "u3", at, 2);
    const foe = place(room, "u2", at, -2);
    mate.hp = 40;
    foe.hp = 40;
    advance(5000);
    room.gadgets.tick(BOX_HEAL.every);
    room.gadgets.tick(BOX_HEAL.every);
    expect(mate.hp).toBe(40 + BOX_HEAL.rate * BOX_HEAL.every * 2);
    expect(foe.hp).toBe(40);
    for (let k = 0; k < 20; k++) room.gadgets.tick(BOX_HEAL.every);
    expect(mate.hp).toBe(BOX_HEAL.cap);
    // Vừa trúng đạn: chưa hồi.
    mate.hp = 30;
    room.bots.fightAt.set("u3", room.gadgets.now());
    room.gadgets.tick(BOX_HEAL.every);
    expect(mate.hp).toBe(30);
    advance(BOX_HEAL.calm * 1000 + 1);
    room.gadgets.tick(BOX_HEAL.every);
    expect(mate.hp).toBeGreaterThan(30);
    // Ngoài 4 m: không hồi.
    mate.x = at[0] + BOX_HEAL.radius + 1;
    const before = mate.hp;
    room.gadgets.tick(BOX_HEAL.every);
    expect(mate.hp).toBe(before);
    room.onDispose();
  });
});

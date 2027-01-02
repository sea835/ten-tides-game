import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { WAR_JET, heliGround } from "@tentides/content";
import { PlayerState, type VehicleState } from "@tentides/protocol";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { JET_REARM } from "./jets.ts";
import { Vehicles } from "./vehicles.ts";
import { War } from "./war.ts";

function warRoom() {
  const room = new BattleRoom();
  room.broadcast = (() => {}) as typeof room.broadcast;
  room.state.battleMode = "war";
  room.state.settings.warMap = "dienbien";
  room.bots = new Bots(room);
  room.vehicles = new Vehicles(room);
  room.war = new War(room);
  (room as unknown as { setupMap: (seed: number) => void }).setupMap(7);
  room.state.bots = 4;
  (room as unknown as { startMatch: () => void }).startMatch();
  room.state.phase = "battle";
  // Các ca ở đây thử máy bay đỗ ở nhà: bỏ chủ sân bay rồi đặt lại.
  ownAirfield(room, "");
  return room;
}

function ownAirfield(room: BattleRoom, team: string) {
  for (const [vid, v] of room.state.vehicles) if (v.kind === "jet") room.state.vehicles.delete(vid);
  room.state.flags.get("E")!.owner = team;
  room.vehicles.jets.setup();
}

function addPlayer(room: BattleRoom, id: string, team: string, x: number, z: number, bot = false) {
  const p = new PlayerState();
  p.name = id;
  p.created = true;
  p.alive = true;
  p.bot = bot;
  p.hp = 100;
  p.team = team;
  p.x = x;
  p.z = z;
  p.y = room.map.world.heightAt(x, z);
  room.state.players.set(id, p);
  return p;
}

function jetOf(room: BattleRoom, team: string): [string, VehicleState] {
  const e = [...room.state.vehicles.entries()].find(([, v]) => v.kind === "jet" && v.team === team);
  if (!e) throw new Error("không có máy bay");
  return e;
}

/** Phi công `id` của phe `team` lên máy bay đỗ: vào trận ngay từ rìa phía nhà. */
function fly(room: BattleRoom, id: string, team: string, bot = false) {
  const [vid, v] = jetOf(room, team);
  const p = addPlayer(room, id, team, v.x, v.z, bot);
  room.vehicles.board(id, vid);
  return { vid, v, p };
}

const tick = (room: BattleRoom, seconds: number, dt = 0.05) => {
  for (let t = 0; t < seconds - 1e-9; t += dt) room.vehicles.tick(dt);
};

let now = 1_000_000;
beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date"] });
  now = 1_000_000;
  vi.setSystemTime(now);
});
afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});
const advance = (ms: number) => {
  now += ms;
  vi.setSystemTime(now);
};

describe("chiến trường: máy bay phản lực", () => {
  it("phe giữ sân bay thì máy bay đỗ trên đường băng, lên ghế vẫn ở dưới đất để tự cất cánh", () => {
    const room = warRoom();
    ownAirfield(room, "blue");
    const strip = room.map.war!.airfield!;
    const { v } = fly(room, "a", "blue");
    expect([v.x, v.z]).toEqual([strip.x, strip.z1 - WAR_JET.half[2] - 2]);
    expect(v.y).toBeCloseTo(heliGround(room.map, v.x, v.z));
  });

  it("mỗi phe một chiếc đỗ ở nhà, đầy bom, tên lửa, pháo sáng; lên ghế là vào trận từ rìa", () => {
    const room = warRoom();
    const [, parked] = jetOf(room, "blue");
    expect([parked.bombs, parked.rockets, parked.flares, parked.hp]).toEqual([WAR_JET.bombs, WAR_JET.missiles, WAR_JET.flares, WAR_JET.hp]);
    expect([...room.state.vehicles.values()].filter((v) => v.kind === "jet")).toHaveLength(2);
    const { v, p } = fly(room, "a", "blue");
    expect(Math.hypot(v.x, v.z)).toBeCloseTo(WAR_JET.entry.range, 0);
    expect(v.y).toBeCloseTo(WAR_JET.entry.alt, 0);
    expect(p.y).toBeGreaterThan(100);
  });

  it("đã bay mà chạm đất là nổ, phi công chết theo", () => {
    const room = warRoom();
    const { vid, v, p } = fly(room, "a", "blue");
    const fx = Math.sin(v.rotY);
    const fz = Math.cos(v.rotY);
    for (let k = 0; k < 60 && v.hp > 0; k++) {
      advance(100);
      room.vehicles.move("a", { x: v.x + fx * 8, y: v.y - 6, z: v.z + fz * 8, rotY: v.rotY, turret: 0, pitch: 0, moving: true, tilt: 0.5, roll: 0, impact: 0 });
    }
    expect(room.state.vehicles.get(vid)!.hp).toBe(0);
    expect(p.alive).toBe(false);
  });

  it("bị hạ: người bắn được công; 120 s mới có máy mới", () => {
    const room = warRoom();
    const { vid } = fly(room, "a", "blue");
    const e = addPlayer(room, "e", "red", 0, 0);
    room.vehicles.damage(vid, 9999, "e", "igla");
    expect(e.kills).toBe(1);
    tick(room, WAR_JET.respawn - 2, 0.5);
    expect([...room.state.vehicles.values()].filter((v) => v.kind === "jet" && v.team === "blue")).toHaveLength(0);
    tick(room, 4, 0.5);
    expect(jetOf(room, "blue")[1].hp).toBe(WAR_JET.hp);
  });

  it("ra ngoài rìa phía nhà đủ 6 s thì nạp bom, tên lửa, pháo sáng, vá 40% máu; rìa phía địch thì không", () => {
    const room = warRoom();
    const { v } = fly(room, "a", "blue");
    const base = room.map.war!.bases.blue;
    const d = Math.hypot(base.x, base.z);
    const put = (k: number) => {
      v.x = (base.x / d) * k;
      v.z = (base.z / d) * k;
    };
    v.bombs = v.rockets = v.flares = 0;
    v.hp = 100;
    put(-(JET_REARM.range + 20));
    tick(room, JET_REARM.time + 1);
    expect(v.bombs).toBe(0);
    put(JET_REARM.range + 20);
    tick(room, JET_REARM.time - 1);
    expect(v.bombs).toBe(0);
    tick(room, 1.5);
    expect([v.bombs, v.rockets, v.flares, v.hp]).toEqual([WAR_JET.bombs, WAR_JET.missiles, WAR_JET.flares, 100 + WAR_JET.hp * JET_REARM.heal]);
  });

  it("bay quá 1.000 m thì bị đẩy về", () => {
    const room = warRoom();
    const { v } = fly(room, "a", "blue");
    v.x = -(WAR_JET.hardLimit - 2);
    v.z = 0;
    advance(100);
    room.vehicles.move("a", { x: v.x - 8, y: v.y, z: 0, rotY: -Math.PI / 2, turret: 0, pitch: 0, moving: true, tilt: 0, roll: 0, impact: 0 });
    expect(Math.hypot(v.x, v.z)).toBeCloseTo(WAR_JET.hardLimit, 1);
  });

  it("đạn súng trường chỉ gây 25%, súng máy và đại liên ăn đủ", () => {
    const room = warRoom();
    const [vid, v] = jetOf(room, "blue");
    for (const [weapon, lost] of [["m416", 25], ["m249", 100], ["hmg", 100]] as const) {
      const hp = v.hp;
      room.vehicles.bulletHit(vid, 100, "", weapon, "side", 1);
      expect(hp - v.hp).toBe(lost);
    }
  });

  it("bom thả sát đất vẫn nổ sau ít nhất 1,2 giây", () => {
    const room = warRoom();
    const { v } = fly(room, "a", "blue");
    v.x = -200;
    v.z = 60;
    v.y = heliGround(room.map, v.x, v.z) + 15;
    v.tilt = 1;
    const boom = vi.spyOn(room, "explode");
    room.vehicles.jets.fire("a", { w: "bomb" });
    expect(v.bombs).toBe(WAR_JET.bombs - 1);
    tick(room, 1.1);
    expect(boom).not.toHaveBeenCalled();
    tick(room, 0.3);
    expect(boom).toHaveBeenCalledOnce();
  });

  it("tên lửa phải khoá trước (mục tiêu trước mũi), trúng máy bay địch mất 390 máu", () => {
    const room = warRoom();
    const a = fly(room, "a", "blue");
    const b = fly(room, "b", "red");
    for (const [v, x] of [[a.v, -100], [b.v, 100]] as const) {
      v.x = x;
      v.z = 0;
      v.y = 150;
      v.rotY = Math.PI / 2;
      v.tilt = 0;
    }
    room.vehicles.jets.fire("a", { w: "missile", target: b.vid });
    expect(a.v.rockets).toBe(WAR_JET.missiles);
    for (let k = 0; k < 14; k++) {
      room.vehicles.air.lock("a", b.vid);
      advance(200);
    }
    room.vehicles.air.lock("a", b.vid);
    room.vehicles.jets.fire("a", { w: "missile", target: b.vid });
    expect(a.v.rockets).toBe(WAR_JET.missiles - 1);
    tick(room, 5);
    expect(b.v.hp).toBe(WAR_JET.hp - 390);
    // Quay lưng lại thì không khoá được.
    a.v.rotY = -Math.PI / 2;
    expect(room.vehicles.air.canLock("a", b.vid)).toBe(false);
  });

  it("IGLA khoá được máy bay địch đang bay", () => {
    const room = warRoom();
    const { vid, v } = fly(room, "a", "blue");
    v.x = -150;
    v.z = 60;
    v.y = 120;
    const e = addPlayer(room, "e", "red", -200, 60);
    e.kit.primary1 = "igla";
    e.kit.active = "primary1";
    expect(room.vehicles.air.canLock("e", vid)).toBe(true);
  });

  it("bung ghế giữa trời: người ra ngoài, máy bỏ trống rơi rồi nổ", () => {
    const room = warRoom();
    const { vid, v, p } = fly(room, "a", "blue");
    room.vehicles.exit("a");
    expect(p.vehicle).toBe("");
    expect(p.y).toBeCloseTo(v.y, 0);
    tick(room, 10);
    expect(room.state.vehicles.get(vid)?.hp ?? 0).toBe(0);
    expect(p.alive).toBe(true);
  });

  it("máy lái bay 60 s không đâm đất, không ra khỏi vùng trời", () => {
    const room = warRoom();
    room.state.players.clear();
    const { vid, v } = fly(room, "bot1", "blue", true);
    for (let k = 0; k < 1200; k++) {
      advance(50);
      room.bots.jetPilots.tick("bot1", vid, v, 0.05);
      room.vehicles.tick(0.05);
      expect(v.hp).toBeGreaterThan(0);
      expect(Math.hypot(v.x, v.z)).toBeLessThan(WAR_JET.hardLimit);
    }
  });

  it("máy lái chọn cụm từ 3 địch, bỏ cụm có người đã bị bám 2 lượt", () => {
    const room = warRoom();
    room.state.players.clear();
    for (let k = 0; k < 2; k++) addPlayer(room, `e${k}`, "red", -60 + k, 40);
    expect(room.bots.jetPilots.findTarget("blue", new Set())).toBeNull();
    addPlayer(room, "e2", "red", -58, 40);
    expect(room.bots.jetPilots.findTarget("blue", new Set())?.ids.sort()).toEqual(["e0", "e1", "e2"]);
    expect(room.bots.jetPilots.findTarget("blue", new Set(["e1"]))).toBeNull();
  });
});

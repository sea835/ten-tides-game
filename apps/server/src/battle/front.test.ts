import { describe, expect, it } from "vitest";
import { IslandState, PlayerState } from "@tentides/protocol";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { Vehicles } from "./vehicles.ts";
import { FRONT_DELAY, SPAWN_CLEAR, War, frontShift, frontStart, frontWidth } from "./war.ts";
import { baseAhead, deckTop, warMapById } from "@tentides/content";
import { Destruction, type DestructionHost } from "./destruction.ts";
import { NavGrid } from "./nav.ts";

function makeWar(warMap?: string) {
  const room = new BattleRoom();
  room.broadcast = (() => {}) as typeof room.broadcast;
  room.state.battleMode = "war";
  if (warMap) room.state.settings.warMap = warMap;
  room.bots = new Bots(room);
  room.vehicles = new Vehicles(room);
  room.war = new War(room);
  (room as unknown as { setupMap: (seed: number) => void }).setupMap(99);
  room.state.bots = 2;
  (room as unknown as { startMatch: () => void }).startMatch();
  (room as unknown as { beginBattle: () => void }).beginBattle();
  // Không ai đứng trong cờ: chỉ xét mặt trận.
  for (const p of room.state.players.values()) {
    p.alive = false;
    p.respawn = 1e6;
  }
  return room;
}

/** Cờ xếp từ căn cứ Xanh sang Đỏ. */
const line = (room: BattleRoom) => {
  const from = room.war.base("blue");
  const to = room.war.base("red");
  const t = (f: { x: number; z: number }) => (f.x - from.x) * (to.x - from.x) + (f.z - from.z) * (to.z - from.z);
  return [...room.state.flags.values()].sort((a, b) => t(a) - t(b));
};
const open = (room: BattleRoom) => line(room).map((f) => (f.open ? "o" : "-")).join("");
const wait = (room: BattleRoom, s: number) => {
  for (let k = 0; k < Math.ceil(s / 0.5); k++) room.war.tick(0.5);
};

describe("mặt trận theo cờ", () => {
  it("cửa sổ mở cho bản đồ 3 / 5 / 7 cờ", () => {
    for (const [n, w, s] of [[3, 3, 0], [5, 3, 1], [7, 3, 2]] as const) {
      expect(frontWidth(n)).toBe(w);
      expect(frontStart(n)).toBe(s);
    }
    const all = ["", "", ""];
    expect(frontShift(["blue", "blue", ""], 0, 3)).toBe(0);
    expect(frontShift(all, 0, 3)).toBe(0);
    expect(frontShift(["blue", "blue", "blue", "", "red"], 1, 3)).toBe(1);
    expect(frontShift(["blue", "", "red", "red", "red"], 1, 3)).toBe(-1);
    // Cờ xa nhất còn của địch thì chưa dịch (không thì dịch xong lại lùi ngay).
    expect(frontShift(["blue", "blue", "blue", "red", "red"], 1, 3)).toBe(0);
  });

  it("đầu trận mở 3 cờ giữa; chiếm thì dịch sau thời gian báo trước, mất thì lùi", () => {
    const room = makeWar();
    const f = line(room);
    expect(open(room)).toBe("--ooo--");
    expect(f.map((x) => x.owner)).toEqual(["blue", "blue", "", "", "", "red", "red"]);
    f[2]!.owner = f[3]!.owner = "blue";
    wait(room, 1);
    expect(open(room)).toBe("--ooo--");
    expect(f[5]!.opensIn).toBeGreaterThan(0);
    wait(room, FRONT_DELAY);
    expect(open(room)).toBe("---ooo-");
    expect(f[5]!.opensIn).toBe(0);
    // Cửa sổ mới không tự lùi lại.
    wait(room, FRONT_DELAY * 2);
    expect(open(room)).toBe("---ooo-");
    f[3]!.owner = f[4]!.owner = f[5]!.owner = "";
    f[4]!.owner = f[5]!.owner = "red";
    wait(room, FRONT_DELAY + 1);
    expect(open(room)).toBe("--ooo--");
  });

  it("cờ khoá không đổi tiến độ", () => {
    const room = makeWar();
    const locked = line(room)[6]!;
    const p = [...room.state.players.values()].find((q) => q.team === "blue")!;
    Object.assign(p, { alive: true, x: locked.x, y: locked.y, z: locked.z });
    wait(room, 5);
    expect(locked.progress).toBe(-1);
    expect(locked.owner).toBe("red");
  });

  it("hồi sinh: không ở cờ đang bị tranh, không sát địch", () => {
    const room = makeWar();
    const war = room.war as unknown as { spawnPoint: (side: string, at: string) => { x: number; z: number } };
    const [id, flag] = [...room.state.flags.entries()].find(([, f]) => f.owner === "blue")!;
    const near = war.spawnPoint("blue", id);
    expect(Math.hypot(near.x - flag.x, near.z - flag.z)).toBeLessThan(flag.r + 7);
    flag.red = 1;
    const away = war.spawnPoint("blue", id);
    expect(Math.hypot(away.x - flag.x, away.z - flag.z)).toBeGreaterThan(flag.r + 7);
    flag.red = 0;
    const enemy = new PlayerState();
    Object.assign(enemy, { team: "red", alive: true, x: flag.x, y: flag.y, z: flag.z });
    room.state.players.set("enemy", enemy);
    const safe = war.spawnPoint("blue", id);
    expect(Math.hypot(safe.x - enemy.x, safe.z - enemy.z)).toBeGreaterThanOrEqual(SPAWN_CLEAR);
  });

  it("kế hoạch: cả hai phe cùng nhắm cờ giữa cửa sổ; giữ được thì để tổ thủ lại và đánh tiếp", () => {
    const room = makeWar();
    const f = line(room);
    const id = (i: number) => [...room.state.flags.entries()].find(([, x]) => x === f[i])![0];
    expect(room.war.plan("blue")).toEqual({ attack: id(3), guard: "", rear: id(2) });
    expect(room.war.plan("red")).toEqual({ attack: id(3), guard: "", rear: id(4) });
    f[2]!.owner = f[3]!.owner = "blue";
    expect(room.war.plan("blue")).toEqual({ attack: id(4), guard: id(3), rear: "" });
    expect(room.war.plan("red").attack).toBe(id(3));
  });
});

describe("Điện Biên: cân hai phe và cầu phá được", () => {
  const map = warMapById("dienbien", 1)!;
  const walk = (deck?: (x: number, z: number) => boolean) => {
    const nav = new NavGrid(map, (x, z) => Math.max(map.world.heightAt(x, z), deckTop(map.index, x, z)));
    const intact = deck ?? ((x: number, z: number) => deckTop(map.index, x, z) > -Infinity);
    return (a: { x: number; z: number }, b: { x: number; z: number }) => {
      let { x, z } = a;
      let len = 0;
      for (let i = 0; i < 30 && Math.hypot(b.x - x, b.z - z) > 6; i++) {
        const v = map.war!.route!(x, z, b.x, b.z, intact);
        const path = nav.findPath(x, z, v.x, v.z, 60000);
        if (!path?.length) return Infinity;
        for (const p of path) {
          len += Math.hypot(p.x - x, p.z - z);
          x = p.x;
          z = p.z;
        }
      }
      return Math.hypot(b.x - x, b.z - z) > 15 ? Infinity : len;
    };
  };
  const hq = (side: "blue" | "red") => baseAhead(map.war!.bases[side], map.war!.ahead?.[side] ?? 38);
  const flag = (id: string) => map.flags!.find((f) => f.id === id)!;

  it("cửa sổ đầu trận: D và C, mỗi cờ một bờ sông; căn cứ hai phe tới được cả hai", () => {
    const room = makeWar("dienbien");
    expect([...room.state.flags].filter(([, f]) => f.open).map(([id]) => id).sort()).toEqual(["C", "D"]);
    const go = walk();
    for (const side of ["blue", "red"] as const) for (const id of ["C", "D"]) expect(go(hq(side), flag(id))).toBeLessThan(450);
  });

  it("cầu Mường Thanh không phá được (bản đồ Điện Biên)", () => {
    const room = makeWar("dienbien");
    const d = new Destruction({ state: new IslandState(), map: room.map, broadcast: () => {}, crush: () => {} } as DestructionHost);
    d.reset();
    const i = room.map.index.boxes.findIndex((b) => b.deck && b.z === -40);
    expect(i).toBeGreaterThanOrEqual(0);
    d.hitBox(i, 1e6);
    expect(room.map.index.dead?.[i] ?? 0).toBe(0);
  });

  it("đường máy bỏ cầu khi cầu gãy, đi qua khúc cạn", () => {
    const whole = walk()(flag("C"), flag("D"));
    const broken = walk(() => false)(flag("C"), flag("D"));
    expect(broken).toBeLessThan(Infinity);
    expect(broken).toBeGreaterThan(whole + 50);
  });
});

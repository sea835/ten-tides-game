import { describe, expect, it } from "vitest";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { Vehicles } from "./vehicles.ts";
import { War } from "./war.ts";
import { Naval } from "./naval.ts";

function navalRoom(blue: string, red: string) {
  const room = new BattleRoom();
  const fx: { k: string }[] = [];
  room.broadcast = ((type: string, msg: { k: string }) => {
    if (type === "navalFx") fx.push(msg);
  }) as typeof room.broadcast;
  room.state.mode = "battle";
  room.state.battleMode = "naval";
  room.state.settings.shipBlue = blue;
  room.state.settings.shipRed = red;
  (room as unknown as { setupMap: (seed: number) => void }).setupMap(5);
  room.bots = new Bots(room);
  room.vehicles = new Vehicles(room);
  room.war = new War(room);
  room.naval = new Naval(room);
  (room as unknown as { startMatch: () => void }).startMatch();
  room.state.phase = "battle";
  return { room, fx };
}

describe("hải chiến (mô phỏng máy đấu máy)", () => {
  for (const [blue, red] of [
    ["battleship", "destroyer"],
    ["carrier", "cruiser"],
    ["submarine", "battleship"],
    ["destroyer", "submarine"],
    ["cruiser", "battleship"],
    ["carrier", "destroyer"],
  ] as const) {
    it(`${blue} vs ${red}: tàu chạy, bắn, trúng, cháy`, () => {
      const { room, fx } = navalRoom(blue, red);
      const ns = room.state.naval;
      const b = ns.ships.get("blue")!;
      const r = ns.ships.get("red")!;
      // Quãng đường thật từng tàu đã chạy: so chỗ cuối với chỗ đầu thì tàu lượn vòng về gần chỗ cũ bị tính là đứng yên.
      const run = { b: 0, r: 0 };
      const counts = () => fx.reduce<Record<string, number>>((m, f) => ((m[f.k] = (m[f.k] ?? 0) + 1), m), {});
      let t = 0;
      const ticks = (s: number) => {
        for (let k = 0; k < s / 0.05; k++) {
          const [bx, bz, rx, rz] = [b.x, b.z, r.x, r.z];
          (room as unknown as { tick: (dt: number) => void }).tick(0.05);
          run.b += Math.hypot(b.x - bx, b.z - bz);
          run.r += Math.hypot(r.x - rx, r.z - rz);
          t += 0.05;
          if (room.state.phase !== "battle") return;
        }
      };
      ticks(Number(process.env.NAVAL_SIM_SECONDS ?? 360));
      const c = counts();
      console.log(`${blue} vs ${red} t=${t.toFixed(0)} phase=${room.state.phase} winner=${room.state.winner} hp blue ${b.hp}/${b.maxHp} red ${r.hp}/${r.maxHp} fires b${b.fires.size} r${r.fires.size} parts b${[...b.parts.entries()].map(([k, v]) => k + v).join(",")} r${[...r.parts.entries()].map(([k, v]) => k + v).join(",")} moved b${run.b.toFixed(0)} r${run.r.toFixed(0)} units=${ns.units.size}`, JSON.stringify(c));
      expect(run.b).toBeGreaterThan(100);
      expect(run.r).toBeGreaterThan(100);
      expect(b.hp < b.maxHp || r.hp < r.maxHp).toBe(true);
      // Mọi người trên tàu đều ở vị trí (máy) hay còn sống.
      for (const p of room.state.players.values()) expect(Number.isFinite(p.x) && Number.isFinite(p.y)).toBe(true);
      // Mô phỏng 6 phút trận: chạy song song với cả bộ kiểm thử thì quá 30 giây mặc định.
    }, 120_000);
  }
});

describe("hải chiến: đổi vị trí với máy", () => {
  it("người vào vị trí máy đang đứng: máy sang vị trí người bỏ trống", () => {
    const { room } = navalRoom("battleship", "destroyer");
    const naval = room.naval as unknown as { station: (id: string, k: number) => void; seatOf: (p: unknown) => { station: number } | null };
    const ship = room.state.naval.ships.get("blue")!;
    // Biến máy thuyền trưởng thành "người": rời vị trí 0, đứng cạnh bàn vị trí 1.
    const me = room.state.players.get("nb_blue0")!;
    me.bot = false;
    naval.station("nb_blue0", -1);
    expect(ship.crew.has("0")).toBe(false);
    const st = room.naval.cls(ship).roles[1]!.station;
    const pose = room.naval.pose(ship);
    const c = Math.cos(pose.rotY);
    const s = Math.sin(pose.rotY);
    me.x = pose.x + c * st[0] + s * st[2];
    me.y = pose.y + st[1];
    me.z = pose.z - s * st[0] + c * st[2];
    naval.station("nb_blue0", 1);
    expect(naval.seatOf(me)?.station).toBe(1);
    const bot = room.state.players.get("nb_blue1")!;
    expect(naval.seatOf(bot)?.station).toBe(0);
    expect(ship.crew.get("0")).toBe("nb_blue1");
    expect(ship.crew.get("1")).toBe("nb_blue0");
  });
});

describe("hải chiến: người lái rời phòng", () => {
  it("trả lại ghế lái, kể cả khi xin xuống xe lúc đang đứng vị trí", () => {
    const { room } = navalRoom("battleship", "destroyer");
    const ship = room.state.naval.ships.get("blue")!;
    const me = room.state.players.get("nb_blue0")!;
    me.bot = false;
    me.sessionId = "s1";
    (room as unknown as { sessions: Map<string, string> }).sessions.set("s1", "nb_blue0");
    room.vehicles.exit("nb_blue0");
    expect(me.vehicle).toBe("ship:blue:0");
    expect(ship.crew.get("0")).toBe("nb_blue0");
    room.onLeave({ sessionId: "s1" } as Parameters<typeof room.onLeave>[0]);
    expect(room.state.players.has("nb_blue0")).toBe(false);
    expect(ship.crew.has("0")).toBe(false);
  });
});

describe("hải chiến: tàu sân bay cất cánh lại", () => {
  it("máy bay dẫn đầu đâm vào tàu địch: hết giờ chờ thì cất cánh được phi đội mới", () => {
    const { room } = navalRoom("carrier", "battleship");
    const naval = room.naval as unknown as { launchJet: (id: string, s: unknown) => void };
    const ship = room.state.naval.ships.get("blue")!;
    const enemy = room.state.naval.ships.get("red")!;
    const pilot = [...room.state.players.entries()].find(([, p]) => p.team === "blue" && p.role === "1")![0];
    naval.launchJet(pilot, ship);
    const first = ship.jet;
    expect(first).not.toBe("");
    // Đưa máy bay vào giữa thân tàu địch.
    const u = room.state.naval.units.get(first)!;
    u.x = enemy.x;
    u.y = enemy.y + 8;
    u.z = enemy.z;
    const tick = (s: number) => {
      for (let k = 0; k < s / 0.05; k++) (room as unknown as { tick: (dt: number) => void }).tick(0.05);
    };
    tick(0.1);
    expect(room.state.naval.units.has(first)).toBe(false);
    expect(ship.jet).toBe("");
    expect(ship.jetWait).toBeGreaterThan(0);
    tick(ship.jetWait + 0.5);
    naval.launchJet(pilot, ship);
    expect(ship.jet).not.toBe("");
    expect(ship.jet).not.toBe(first);
  });
});

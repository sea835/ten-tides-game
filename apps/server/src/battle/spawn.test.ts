import { describe, expect, it, vi } from "vitest";
import { floorBelow } from "@tentides/content";
import { Messages, PlayerState, RespawnMessage, type SpawnOptionsMessage } from "@tentides/protocol";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { BotTeam } from "./botTeam.ts";
import { Vehicles } from "./vehicles.ts";
import { MATE_CLEAR, UNDER_FIRE, War } from "./war.ts";

/** Trận War: mọi máy gục sẵn; người chơi "me" (đã gục) và một đồng đội người "mate" cùng tổ đứng ở cờ D. */
function setup() {
  const room = new BattleRoom();
  room.broadcast = (() => {}) as typeof room.broadcast;
  room.state.battleMode = "war";
  room.bots = new Bots(room);
  room.vehicles = new Vehicles(room);
  room.war = new War(room);
  (room as unknown as { setupMap: (seed: number) => void }).setupMap(99);
  for (const id of ["me", "mate"]) {
    const p = new PlayerState();
    p.name = id;
    p.created = true;
    room.state.players.set(id, p);
    room.war.pickSide(id, "blue");
  }
  room.state.bots = 2;
  (room as unknown as { startMatch: () => void }).startMatch();
  (room as unknown as { beginBattle: () => void }).beginBattle();
  for (const p of room.state.players.values()) {
    p.alive = false;
    p.respawn = 1e6;
  }
  const me = room.state.players.get("me")!;
  const mate = room.state.players.get("mate")!;
  me.respawn = 0;
  mate.alive = true;
  const d = room.state.flags.get("D")!;
  mate.x = d.x + 3;
  mate.z = d.z + 3;
  mate.y = floorBelow(room.map, mate.x, 50, mate.z);
  // Địch đứng xa tít cho tới khi test gọi ra.
  const foe = [...room.state.players.values()].find((p) => p.team === "red")!;
  const why = (at: string) => room.war.spawnOptions("me").options.find((o) => o.at === at)?.why;
  const call = (dx: number) => {
    foe.alive = true;
    foe.x = mate.x + dx;
    foe.y = mate.y;
    foe.z = mate.z;
  };
  return { room, me, mate, foe, why, call };
}

const dist = (a: PlayerState, b: PlayerState) => Math.hypot(a.x - b.x, a.z - b.z);

describe("hồi sinh cạnh tổ đội", () => {
  it("đồng đội yên thì ra cạnh được, và là chỗ mặc định khi quanh đó không có địch", () => {
    const { room, me, mate, why } = setup();
    expect(why("mate")).toBe("");
    room.war.respawn("me", "mate", "rifle");
    expect(me.alive).toBe(true);
    expect(dist(me, mate)).toBeLessThan(8);
  });

  it("từ chối khi địch trong 30 m, người chơi vẫn chờ", () => {
    const { room, me, why, call } = setup();
    call(MATE_CLEAR - 10);
    expect(why("mate")).toBe("enemy");
    room.war.respawn("me", "mate", "rifle");
    expect(me.alive).toBe(false);
  });

  it("từ chối khi địch nhìn thấy chỗ đó từ xa", () => {
    const { room, why, call } = setup();
    call(60);
    vi.spyOn(room.bots, "visible").mockReturnValue(true);
    expect(why("mate")).toBe("enemy");
  });

  it("từ chối khi đồng đội đang bị địch bắn, hết hạn thì cho lại", () => {
    const { room, mate, why } = setup();
    mate.hp = 100;
    const foe = [...room.state.players.entries()].find(([, p]) => p.team === "red")![0];
    room.damage("mate", 5, "body", foe, "m416");
    expect(why("mate")).toBe("fire");
    for (let t = 0; t <= UNDER_FIRE; t += 0.5) room.war.tick(0.5);
    expect(why("mate")).toBe("");
  });

  it("tổ chết hết: không có đồng đội để ra cạnh, chỗ mặc định vẫn mở", () => {
    const { room, me, mate, why } = setup();
    mate.alive = false;
    expect(why("mate")).toBe("none");
    room.war.respawn("me", "mate", "rifle");
    expect(me.alive).toBe(false);
    const { pick, options } = room.war.spawnOptions("me");
    expect(options.find((o) => o.at === pick)!.why).toBe("");
  });

  it("cờ đang tranh chấp bị đóng kèm lý do và bị từ chối", () => {
    const { room, me, why } = setup();
    const f = room.state.flags.get("D")!;
    f.owner = "blue";
    f.red = 1;
    expect(why("D")).toBe("contested");
    room.war.respawn("me", "D", "rifle");
    expect(me.alive).toBe(false);
  });

  it("client không tự đặt được vị trí: gói respawn chỉ giữ chỗ xin và lớp lính, server tính toạ độ", () => {
    const { room, me, mate } = setup();
    const msg = RespawnMessage.parse({ at: "hq", role: "rifle", x: mate.x, y: mate.y, z: mate.z });
    expect(msg).toEqual({ at: "hq", role: "rifle" });
    room.war.respawn("me", msg.at, msg.role);
    expect(dist(me, mate)).toBeGreaterThan(100);
  });

  it("người đang chờ hồi sinh được gửi danh sách chỗ; chờ quá lâu thì ra chỗ gợi ý", () => {
    const { room, me, mate } = setup();
    const sent: SpawnOptionsMessage[] = [];
    room.clientOf = ((id: string) => (id === "me" ? { send: (type: string, m: SpawnOptionsMessage) => type === Messages.spawnOptions && sent.push(m) } : undefined)) as unknown as typeof room.clientOf;
    for (let k = 0; k < 30 && !me.alive; k++) room.war.tick(0.5);
    expect(sent.length).toBeGreaterThan(5);
    expect(me.alive).toBe(true);
    expect(dist(me, mate)).toBeLessThan(8);
  });
});

describe("tổ của máy", () => {
  it("máy đang gục vẫn biết đồng đội cùng tổ năm người", () => {
    const team = new BotTeam();
    const units = Array.from({ length: 7 }, (_, i) => ({ id: `bot${i}`, team: "blue", role: "rifle", bot: true, alive: i !== 0, vehicle: "", x: 0, z: 0 }));
    team.tick(units, [], ["blue"]);
    expect(team.kin("bot0")).toEqual(["bot1", "bot2", "bot3", "bot4"]);
    expect(team.kin("bot6")).toEqual(["bot5"]);
  });
});

describe("rút chốt lựu đạn", () => {
  it("chỉ báo khi đang cầm đúng quả còn lại; ném thì thành throw, gục thì bỏ", () => {
    const { room, me } = setup();
    room.war.respawn("me", "hq", "rifle");
    me.kit.frag = 1;
    me.kit.active = "primary1";
    room.cook("me", "frag");
    expect(me.act).not.toBe("cook");
    me.kit.active = "frag";
    const n = me.actN;
    room.cook("me", "frag");
    expect(me.act).toBe("cook");
    expect(me.actN).toBe(n + 1);
    room.throwGrenade("me", "frag", [me.x, me.y + 1.4, me.z], [1, 1, 1]);
    expect(me.act).toBe("throw");
    me.kit.frag = 1;
    me.kit.active = "frag";
    room.cook("me", "frag");
    room.kill("me", "", "zone", false);
    expect(me.act).toBe("");
  });
});

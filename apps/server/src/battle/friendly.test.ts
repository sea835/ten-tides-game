import { describe, expect, it } from "vitest";
import { Messages, PlayerState, type HitMessage } from "@tentides/protocol";
import { WEAPON, MELEE } from "@tentides/content";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { receive } from "./kit.ts";
import { Vehicles } from "./vehicles.ts";

// Bắn nhầm đồng đội: đạn, dao, nổ đều gây sát thương đầy đủ; hạ nhầm thì không XP/chuỗi, trừ một điểm hạ gục.

type V3 = [number, number, number];
const Y = 260;

function setup() {
  const room = new BattleRoom();
  room.broadcast = (() => {}) as typeof room.broadcast;
  room.state.battleMode = "solo";
  room.bots = new Bots(room);
  room.vehicles = new Vehicles(room);
  (room as unknown as { setupMap: (seed: number) => void }).setupMap(4242);
  room.state.phase = "battle";
  const sent: { to: string; type: string; msg: unknown }[] = [];
  room.clientOf = ((id: string) => ({ send: (type: string, msg: unknown) => sent.push({ to: id, type, msg }), leave: () => {} })) as unknown as typeof room.clientOf;
  const add = (id: string, at: V3, team: string, gun?: string) => {
    const p = new PlayerState();
    p.name = id;
    p.created = true;
    p.alive = true;
    p.hp = 100;
    p.team = team;
    [p.x, p.y, p.z] = at;
    room.state.players.set(id, p);
    if (gun) {
      receive(p.kit, gun, []);
      p.kit.active = "primary1";
      p.kit.ammo.set(WEAPON.get(gun)!.ammo, 30);
    }
    return p;
  };
  return { room, sent, add };
}

describe("bắn nhầm đồng đội", () => {
  it("đạn trúng đồng đội mất máu như địch, báo cờ friendly cho người bắn", () => {
    const { room, sent, add } = setup();
    add("a", [0, Y, 0], "red", "m416");
    const mate = add("b", [10, Y, 0], "red");
    mate.rotY = -Math.PI / 2;
    room.fire("a", "m416", [0, Y + 1.5, 0], [[1, 0, 0]], [{ target: "b", part: "body", d: 10, ray: 0 }]);
    expect(mate.hp).toBeLessThan(100);
    const hit = sent.find((s) => s.to === "a" && s.type === Messages.hit)!.msg as HitMessage;
    expect(hit.friendly).toBe(1);
  });

  it("đạn trúng địch không có cờ friendly", () => {
    const { room, sent, add } = setup();
    add("a", [0, Y, 0], "red", "m416");
    add("b", [10, Y, 0], "blue");
    room.fire("a", "m416", [0, Y + 1.5, 0], [[1, 0, 0]], [{ target: "b", part: "body", d: 10, ray: 0 }]);
    const hit = sent.find((s) => s.to === "a" && s.type === Messages.hit)!.msg as HitMessage;
    expect(hit.friendly).toBeUndefined();
  });

  it("dao đâm được đồng đội", () => {
    const { room, sent, add } = setup();
    const a = add("a", [0, Y, 0], "red");
    const mate = add("b", [1, Y, 0], "red");
    a.rotY = 0;
    room.melee("a", Math.atan2(-1, 0) + 0, "b");
    expect(mate.hp).toBeLessThanOrEqual(100 - MELEE.damage + 1);
    const hit = sent.find((m) => m.to === "a" && m.type === Messages.hit)!.msg as HitMessage;
    expect(hit.melee).toBe(1); // client phát tiếng dao
    expect(hit.friendly).toBe(1);
  });

  it("nổ (lựu đạn) gây sát thương cả đồng đội", () => {
    const { room, add } = setup();
    add("a", [0, Y, 0], "red");
    const mate = add("b", [2, Y, 0], "red");
    room.explode(2, Y + 0.5, 0, "frag", "a", 8, 120);
    expect(mate.hp).toBeLessThan(100);
  });

  it("hạ nhầm đồng đội: không cộng hạ gục, trừ 1 điểm, không dưới 0", () => {
    const { room, add } = setup();
    const a = add("a", [0, Y, 0], "red");
    add("b", [5, Y, 0], "red");
    add("c", [50, Y, 0], "blue");
    a.kills = 2;
    room.kill("b", "a", "m416", false);
    expect(a.kills).toBe(1);
    room.kill("c", "a", "m416", false);
    expect(a.kills).toBe(2);
    const z = add("d", [0, Y, 5], "red");
    add("e", [0, Y, 9], "red");
    z.kills = 0;
    room.kill("e", "d", "m416", false);
    expect(z.kills).toBe(0);
  });

  it("tự sát (chính mình) không bị tính là bắn nhầm", () => {
    const { room, add } = setup();
    const a = add("a", [0, Y, 0], "red");
    add("c", [50, Y, 0], "blue");
    a.kills = 3;
    room.kill("a", "a", "frag", false);
    expect(a.kills).toBe(3);
  });
});

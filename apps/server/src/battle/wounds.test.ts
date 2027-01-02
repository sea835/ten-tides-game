import { describe, expect, it } from "vitest";
import { Messages, PlayerState, type WoundMessage } from "@tentides/protocol";
import { HMG, MAX_HP, WEAPON, WOUND, WOUND_BITS as B, bleedLevel } from "@tentides/content";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { Vehicles } from "./vehicles.ts";
import { War } from "./war.ts";
import { bagAct } from "./bag.ts";
import { bagOf, copyKit, everything, receive, resetKit } from "./kit.ts";

// Luật vết thương, mất chi, garô, kéo, túi đồ (W30, docs/W30-PLAN.md mục 3).

type V3 = [number, number, number];
const Y = 260;

function makeRoom() {
  const room = new BattleRoom();
  const wounds: WoundMessage[] = [];
  room.broadcast = ((type: string, msg: unknown) => void (type === Messages.wound && wounds.push(msg as WoundMessage))) as typeof room.broadcast;
  room.state.battleMode = "solo";
  room.bots = new Bots(room);
  room.vehicles = new Vehicles(room);
  room.war = new War(room);
  (room as unknown as { setupMap: (seed: number) => void }).setupMap(4242);
  room.state.phase = "battle";
  room.clientOf = (() => ({ send: () => {}, leave: () => {} })) as unknown as typeof room.clientOf;
  return { room, wounds };
}

function add(room: BattleRoom, id: string, at: V3, gun?: string, team = "") {
  const p = new PlayerState();
  p.name = id;
  p.created = true;
  p.hp = p.maxHp = MAX_HP;
  p.team = team;
  [p.x, p.y, p.z] = at;
  room.state.players.set(id, p);
  if (gun) {
    receive(p.kit, gun, []);
    p.kit.ammo.set(WEAPON.get(gun)!.ammo, 30);
  }
  return p;
}

/** Một đòn đã gây `amount` vào người (không trừ máu). */
const hit = (room: BattleRoom, id: string, zone: "arm" | "leg" | "chest", side: -1 | 1, amount: number, more: { sever?: boolean; armor?: boolean; by?: string; weapon?: string } = {}) =>
  room.wounding.hit(id, { by: more.by ?? "", weapon: more.weapon ?? "awm", zone, side, p: [1.23456, 2, 3], d: [1, 0, 0], amount, armor: more.armor ?? false, sever: more.sever ?? false });

const run = (room: BattleRoom, seconds: number) => {
  const r = room as unknown as { tickTimers: (dt: number) => void };
  for (let i = 0; i < Math.round(seconds * 20); i++) {
    r.tickTimers(0.05);
    room.wounding.tick(0.05);
  }
};

describe("vết thương", () => {
  it("bắn vào chân: một tin wound đúng vùng, bên, làm tròn, và bit chân", () => {
    const { room, wounds } = makeRoom();
    add(room, "a", [0, Y, 0], "m416");
    const t = add(room, "b", [10, Y, 0]);
    room.fire("a", "m416", [0, Y + 0.5, 0], [[1, 0, 0]], [{ target: "b", part: "body", d: 10, ray: 0 }]);
    expect(wounds).toHaveLength(1);
    expect(wounds[0]!.z).toBe("leg");
    expect([-1, 1]).toContain(wounds[0]!.s);
    expect(t.wounds & (B.legL | B.legR)).toBeGreaterThan(0);
    expect(wounds[0]!.p.every((v) => Math.abs(v * 100 - Math.round(v * 100)) < 1e-6)).toBe(true);
    expect(wounds[0]!.n).toBeGreaterThan(0);
  });

  it("thân chảy 1 máu/s, tối đa 25, không tự giết; giáp chặn thì không chảy", () => {
    const { room } = makeRoom();
    const p = add(room, "a", [0, Y, 0]);
    hit(room, "a", "chest", 1, 20, { armor: true });
    expect(p.wounds).toBe(0);
    hit(room, "a", "chest", 1, 20);
    expect(p.wounds & B.torso).toBeTruthy();
    run(room, 40);
    expect(p.hp).toBe(MAX_HP - WOUND.torsoBleedMax);
    expect(bleedLevel(p.wounds)).toBe(0);
    p.hp = 3;
    hit(room, "a", "chest", 1, 5);
    run(room, 30);
    expect(p.hp).toBe(1);
    expect(p.alive).toBe(true);
  });

  it("mất chi: đủ ngưỡng, nguồn nặng, còn sống; tối đa một tay một chân; Juggernaut và đòn yếu thì không", () => {
    const { room, wounds } = makeRoom();
    const p = add(room, "a", [0, Y, 0], "m416");
    receive(p.kit, "p92", []);
    p.kit.active = "primary1";
    hit(room, "a", "arm", -1, WOUND.severDamage - 1, { sever: true });
    hit(room, "a", "arm", -1, 90);
    expect(p.wounds & (B.lostArmL | B.lostArmR)).toBe(0);
    p.gear.jugg = true;
    hit(room, "a", "arm", -1, 90, { sever: true });
    expect(p.wounds & B.lostArmL).toBe(0);
    p.gear.jugg = false;
    hit(room, "a", "arm", -1, 90, { sever: true });
    expect(p.wounds & B.lostArmL).toBeTruthy();
    expect(wounds.at(-1)!.lost).toBe(1);
    expect(p.kit.active).toBe("pistol");
    hit(room, "a", "arm", 1, 90, { sever: true });
    expect(p.wounds & B.lostArmR).toBe(0);
    hit(room, "a", "leg", 1, 90, { sever: true });
    expect(p.wounds & B.lostLegR).toBeTruthy();
    // Mất tay: không bắn được súng dài.
    p.kit.active = "primary1";
    const mag = p.kit.mag1;
    room.fire("a", "m416", [0, Y + 1.5, 0], [[1, 0, 0]], []);
    expect(p.kit.mag1).toBe(mag);
    expect(p.kit.active).toBe("pistol");
  });

  it("ngưỡng đạn 60, nổ 40: một viên DP-28 vào chân không cụt, nổ 45 thì cụt", () => {
    const { room, wounds } = makeRoom();
    add(room, "a", [0, Y, 0], "dp28");
    const t = add(room, "b", [10, Y, 0]);
    room.fire("a", "dp28", [0, Y + 0.5, 0], [[1, 0, 0]], [{ target: "b", part: "body", d: 10, ray: 0 }]);
    expect(wounds.at(-1)!.z).toBe("leg");
    expect(wounds.at(-1)!.n).toBeGreaterThanOrEqual(WOUND.severBlast);
    expect(t.wounds & (B.lostLegL | B.lostLegR)).toBe(0);
    room.wounding.blast("b", [10, Y, 1], "a", "frag", 45, false);
    expect(t.wounds & (B.lostLegL | B.lostLegR)).toBeTruthy();
  });

  it("đại liên (hmg): viên đầu chỉ làm bị thương; viên hai cùng chi thì mất; viên hai chi khác thì không", () => {
    const { room, wounds } = makeRoom();
    add(room, "a", [0, Y, 0]);
    const t = add(room, "b", [10, Y, 0], "m416");
    receive(t.kit, "p92", []);
    t.kit.active = "primary1";

    // Viên đầu vào tay trái: sát thương dưới 60 nên chỉ bị thương.
    room.shootRays("a", HMG, [10.25, Y + 1.2, 5], [[0, 0, -1]], [{ target: "b", part: "body", d: 5, ray: 0 }], false);
    expect(wounds.at(-1)!.z).toBe("arm");
    expect(wounds.at(-1)!.s).toBe(-1);
    expect(wounds.at(-1)!.lost).toBeUndefined();
    expect(t.wounds & B.armL).toBeTruthy();
    expect(t.wounds & B.lostArmL).toBe(0);

    // Viên hai vào tay phải (khác bên): chỉ bị thương tay phải, chưa mất chi.
    room.shootRays("a", HMG, [9.75, Y + 1.2, 5], [[0, 0, -1]], [{ target: "b", part: "body", d: 5, ray: 0 }], false);
    expect(wounds.at(-1)!.z).toBe("arm");
    expect(wounds.at(-1)!.s).toBe(1);
    expect(wounds.at(-1)!.lost).toBeUndefined();
    expect(t.wounds & (B.armL | B.armR)).toBe(B.armL | B.armR);
    expect(t.wounds & (B.lostArmL | B.lostArmR)).toBe(0);

    // Viên ba trúng lại đúng tay trái đã bị thương: mất tay trái dù dưới 60.
    room.shootRays("a", HMG, [10.25, Y + 1.2, 5], [[0, 0, -1]], [{ target: "b", part: "body", d: 5, ray: 0 }], false);
    expect(wounds.at(-1)!.lost).toBe(1);
    expect(t.wounds & B.lostArmL).toBeTruthy();
    expect(t.wounds & B.armL).toBe(0);
    expect(t.kit.active).toBe("pistol");
  });

  it("đại liên (hmg): chân, tối đa một tay một chân, không áp dụng cho súng khác, jugg hay hải chiến", () => {
    const { room, wounds } = makeRoom();
    const p = add(room, "a", [0, Y, 0]);

    // Viên đầu vào chân trái chỉ bị thương; sang tay trái (chi khác) không làm mất; DP-28 dưới 60 cũng không mất.
    hit(room, "a", "leg", -1, 25, { sever: true, weapon: "hmg" });
    expect(p.wounds & B.legL).toBeTruthy();
    expect(p.wounds & B.lostLegL).toBe(0);
    hit(room, "a", "arm", -1, 22, { sever: true, weapon: "hmg" });
    expect(p.wounds & B.armL).toBeTruthy();
    expect(p.wounds & B.lostArmL).toBe(0);
    hit(room, "a", "leg", -1, 35, { sever: true, weapon: "dp28" });
    expect(p.wounds & B.lostLegL).toBe(0);

    // Trúng lại đúng chân trái bằng hmg: mất chân trái.
    hit(room, "a", "leg", -1, 25, { sever: true, weapon: "hmg" });
    expect(p.wounds & B.lostLegL).toBeTruthy();
    expect(p.wounds & B.legL).toBe(0);
    expect(wounds.at(-1)!.lost).toBe(1);

    // Đã mất một chân thì chân còn lại không thể mất thêm.
    hit(room, "a", "leg", 1, 25, { sever: true, weapon: "hmg" });
    hit(room, "a", "leg", 1, 25, { sever: true, weapon: "hmg" });
    expect(p.wounds & B.lostLegR).toBe(0);

    // Juggernaut và hải chiến không mất chi dù tay trái đang bị thương.
    p.gear.jugg = true;
    hit(room, "a", "arm", -1, 22, { sever: true, weapon: "hmg" });
    expect(p.wounds & B.lostArmL).toBe(0);
    p.gear.jugg = false;
    room.state.battleMode = "naval";
    hit(room, "a", "arm", -1, 22, { sever: true, weapon: "hmg" });
    expect(p.wounds & B.lostArmL).toBe(0);
  });

  it("chảy máu chết: người gây vết được một mạng; đồng đội thì chỉ phạt một lần", () => {
    const { room } = makeRoom();
    room.state.battleMode = "war";
    const a = add(room, "a", [0, Y, 0], undefined, "blue");
    const b = add(room, "b", [10, Y, 0], undefined, "red");
    const c = add(room, "c", [20, Y, 0], undefined, "blue");
    b.hp = 5;
    hit(room, "b", "leg", 1, 90, { sever: true, by: "a" });
    run(room, 5);
    expect(b.alive).toBe(false);
    expect(a.kills).toBe(1);
    c.hp = 5;
    hit(room, "c", "leg", 1, 90, { sever: true, by: "a" });
    run(room, 5);
    expect(c.alive).toBe(false);
    expect(a.kills).toBe(0);
  });

  it("garô: tự 3 s, đồng đội 1,5 s; đi thì huỷ; băng bó chữa vết nhưng không mọc lại chi", () => {
    const { room } = makeRoom();
    const p = add(room, "a", [0, Y, 0], undefined, "blue");
    const q = add(room, "b", [1, Y, 0], undefined, "blue");
    hit(room, "a", "leg", 1, 90, { sever: true });
    hit(room, "a", "arm", 1, 10);
    room.wounding.aid("a", "a");
    run(room, 2);
    p.x += 1;
    run(room, 2);
    expect(p.wounds & B.tourniquet).toBe(0);
    q.x = p.x + 1;
    room.wounding.aid("b", "a");
    run(room, 1.6);
    expect(p.wounds & B.tourniquet).toBeTruthy();
    const hp = p.hp;
    run(room, 3);
    expect(p.hp).toBe(hp);
    room.wounding.bandage(p);
    expect(p.wounds & (B.armR | B.lostLegR)).toBe(B.lostLegR);
    room.wounding.reset(p);
    expect(p.wounds).toBe(0);
  });

  it("cụt chân đang đi trúng thêm thì máy ngã sấp; aid rỗng huỷ garô", () => {
    const { room } = makeRoom();
    const p = add(room, "a", [0, Y, 0]);
    p.bot = p.moving = true;
    hit(room, "a", "leg", 1, 90, { sever: true });
    expect(p.prone).toBe(false);
    hit(room, "a", "chest", 1, WOUND.knockdownDamage);
    expect(p.prone).toBe(true);
    expect(room.wounding.down(p)).toBe(true);
    room.wounding.aid("a", "a");
    expect(room.wounding.aiding("a")).toBe(true);
    room.wounding.aid("a", "");
    expect(room.wounding.aiding("a")).toBe(false);
  });

  it("kéo: đồng đội mất chân đi theo sau, người kéo một tay và chậm; xa quá thì tuột", () => {
    const { room } = makeRoom();
    const p = add(room, "a", [0, Y, 0], "m416", "blue");
    const t = add(room, "b", [1, Y, 0], undefined, "blue");
    room.wounding.drag("a", "b");
    expect(t.dragBy).toBe("");
    hit(room, "b", "leg", -1, 90, { sever: true });
    room.wounding.drag("a", "b");
    expect(t.dragBy).toBe("a");
    expect(room.wounding.oneHanded("a", p)).toBe(true);
    expect(room.wounding.speed("a", p, Date.now() + 1000)).toBe(WOUND.dragSpeed);
    p.x = -1;
    room.wounding.tick(0.05);
    expect(t.x - p.x).toBeCloseTo(1.1, 5);
    p.x = -20;
    room.wounding.tick(0.05);
    expect(t.dragBy).toBe("");
    expect(room.wounding.oneHanded("a", p)).toBe(false);
  });

  it("tốc độ: nới 400 ms sau khi trúng rồi mới chậm; thay đạn chậm khi tay bị thương", () => {
    const { room } = makeRoom();
    const p = add(room, "a", [0, Y, 0], "m416");
    hit(room, "a", "leg", 1, 10);
    expect(room.wounding.speed("a", p, Date.now())).toBe(1);
    expect(room.wounding.speed("a", p, Date.now() + WOUND.moveGrace * 1000 + 50)).toBe(WOUND.legSpeed);
    hit(room, "a", "arm", 1, 10);
    p.kit.mag1 = 0;
    room.reload("a");
    const timer = (room as unknown as { timers: Map<string, { left: number }> }).timers.get("a")!;
    expect(timer.left).toBeCloseTo(WEAPON.get("m416")!.reload * WOUND.armReload, 5);
  });
});

describe("túi đồ", () => {
  function setup() {
    const { room } = makeRoom();
    const p = add(room, "a", [0, Y, 0], "m416");
    receive(p.kit, "att:comp", []);
    receive(p.kit, "att:suppressor", []);
    return { room, p };
  }

  it("chỗ đã có món khác thì vào túi, đầy thì rơi món cũ như trước", () => {
    const { p } = setup();
    expect(p.kit.att1).toBe("comp");
    expect(bagOf(p.kit)).toEqual(["att:suppressor"]);
    bagOf(p.kit).push(...Array<string>(11).fill("att:choke"));
    const dropped: string[] = [];
    receive(p.kit, "att:flashhider", dropped);
    expect(p.kit.att1).toBe("flashhider");
    expect(dropped).toEqual(["att:comp"]);
    expect(bagOf(p.kit)).toHaveLength(WOUND.bagSize);
  });

  it("dồn lệnh không nhân đôi; lắp xong đổi chỗ với món đang lắp", () => {
    const { room, p } = setup();
    for (let i = 0; i < 5; i++) bagAct(room, "a", { op: "equip", i: 0, slot: "primary1" });
    run(room, 1);
    expect(p.kit.att1).toBe("comp");
    run(room, 0.3);
    expect(p.kit.att1).toBe("suppressor");
    expect(bagOf(p.kit)).toEqual(["att:comp"]);
    bagAct(room, "a", { op: "unequip", slot: "primary1", part: "muzzle" });
    bagAct(room, "a", { op: "drop", i: 0 });
    run(room, 1.5);
    expect(p.kit.att1).toBe("");
    expect(bagOf(p.kit)).toEqual(["att:suppressor"]);
    expect([...room.state.groundItems.values()].filter((g) => g.itemId.startsWith("att:"))).toHaveLength(1);
  });

  it("mỗi bagAct có trả lời: xong thì gửi bag, từ chối hay bị ngắt thì rejected; chảy máu không gửi hurt", () => {
    const { room, p } = setup();
    const sent: { type: string; msg: { code?: string } }[] = [];
    room.clientOf = (() => ({ send: (type: string, msg: { code?: string }) => sent.push({ type, msg }) })) as unknown as typeof room.clientOf;
    const codes = () => sent.filter((s) => s.type === Messages.rejected).map((s) => s.msg.code);
    bagAct(room, "a", { op: "drop", i: 5 });
    bagAct(room, "a", { op: "equip", i: 0, slot: "primary1" });
    bagAct(room, "a", { op: "equip", i: 0, slot: "primary1" });
    room.damage("a", 5, "chest", "", "zone");
    expect(codes()).toEqual(["bag.cannot", "bag.busy", "bag.interrupted"]);
    bagAct(room, "a", { op: "equip", i: 0, slot: "primary1" });
    run(room, 1.5);
    room.bagSync.tick();
    expect(sent.filter((s) => s.type === Messages.bag)).toHaveLength(1);
    sent.length = 0;
    hit(room, "a", "chest", 1, 20);
    run(room, 5);
    expect(sent.filter((s) => s.type === Messages.hurt)).toHaveLength(0);
  });

  it("gục giữa lúc lắp: đồ rơi đúng một lần mỗi món", () => {
    const { room, p } = setup();
    bagAct(room, "a", { op: "equip", i: 0, slot: "primary1" });
    run(room, 0.5);
    room.kill("a", "", "", false);
    run(room, 2);
    const dropped = [...room.state.groundItems.values()].map((g) => g.itemId).filter((i) => i.startsWith("att:"));
    expect(dropped.sort()).toEqual(["att:comp", "att:suppressor"]);
    expect(bagOf(p.kit)).toEqual([]);
  });

  it("nhập vào máy mang theo túi, phụ kiện; reset thì sạch; rơi đồ kể cả túi", () => {
    const { p } = setup();
    const to = new PlayerState().kit;
    copyKit(p.kit, to);
    expect(to.att1).toBe("comp");
    expect(bagOf(to)).toEqual(["att:suppressor"]);
    expect(everything(to)).toEqual(expect.arrayContaining(["att:comp", "att:suppressor"]));
    resetKit(to, 0);
    expect(bagOf(to)).toEqual([]);
  });
});

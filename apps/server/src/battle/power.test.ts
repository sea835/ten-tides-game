import { afterEach, describe, expect, it, vi } from "vitest";
import { PlayerState, GAIT } from "@tentides/protocol";
import { MAX_HP, POWER, attachmentFits, buildIndex, WEAPON, type BattleBox } from "@tentides/content";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { Vehicles } from "./vehicles.ts";
import { War } from "./war.ts";
import { bagAct } from "./bag.ts";
import { attOf, bagOf, receive } from "./kit.ts";

// Đèn gắn súng và điện của khu (W32). Chưa bản đồ nào có khu mất điện được: test tự gắn `war.power` vào cứ điểm D.

const POWER_SITE = { flag: "D", gen: { x: 0, z: 0 }, dark: { x: 0, z: 0, hx: 20, hz: 20 } };

function makeRoom() {
  const room = new BattleRoom();
  room.broadcast = (() => {}) as typeof room.broadcast;
  room.state.battleMode = "war";
  room.state.settings.warMap = "dienbien";
  room.bots = new Bots(room);
  room.vehicles = new Vehicles(room);
  room.war = new War(room);
  (room as unknown as { setupMap: (seed: number) => void }).setupMap(4242);
  (room as unknown as { startMatch: () => void }).startMatch();
  (room as unknown as { beginBattle: () => void }).beginBattle();
  room.map = { ...room.map, war: { ...room.map.war!, power: POWER_SITE } };
  room.clientOf = (() => ({ send: () => {}, leave: () => {} })) as unknown as typeof room.clientOf;
  return room;
}

function add(room: BattleRoom, id: string, x: number, z: number, bot = false) {
  const p = new PlayerState();
  p.hp = p.maxHp = MAX_HP;
  p.bot = bot;
  [p.x, p.z] = [x, z];
  room.state.players.set(id, p);
  receive(p.kit, "m416", []);
  return p;
}

const lit = (p: PlayerState) => !!(p.gait & GAIT.light);
const flag = (room: BattleRoom) => room.state.flags.get("D")!;

afterEach(() => vi.useRealTimers());

describe("đèn gắn súng", () => {
  it("không chiếm chỗ tay cầm, lắp được cho súng lục, cất túi và lắp lại được", () => {
    expect(attachmentFits("flashlight", WEAPON.get("p92")!)).toBe(true);
    const room = makeRoom();
    const p = add(room, "a", 0, 0);
    receive(p.kit, "att:vgrip", []);
    receive(p.kit, "att:flashlight", []);
    expect(attOf(p.kit, "primary1").split(",").sort()).toEqual(["flashlight", "vgrip"]);
    bagAct(room, "a", { op: "unequip", slot: "primary1", part: "light" });
    (room as unknown as { tickTimers: (dt: number) => void }).tickTimers(10);
    expect(bagOf(p.kit)).toEqual(["att:flashlight"]);
  });

  it("chỉ bật khi có đèn, giới hạn nhịp, đổi sang súng không đèn hay gục thì tắt", () => {
    vi.useFakeTimers({ now: 10_000 });
    const room = makeRoom();
    const p = add(room, "a", 0, 0);
    room.power.light("a", true);
    expect(lit(p)).toBe(false);
    receive(p.kit, "att:flashlight", []);
    room.power.light("a", true);
    expect(lit(p)).toBe(true);
    room.power.light("a", false);
    expect(lit(p)).toBe(true);
    vi.advanceTimersByTime(POWER.toggleMs);
    room.power.light("a", false);
    expect(lit(p)).toBe(false);
    vi.advanceTimersByTime(POWER.toggleMs);
    room.power.light("a", true);
    p.kit.active = "";
    room.power.tick(0.05);
    expect(lit(p)).toBe(false);
    p.kit.active = "primary1";
    vi.advanceTimersByTime(POWER.toggleMs);
    room.power.light("a", true);
    room.kill("a", "", "", false);
    expect(lit(p)).toBe(false);
  });
});

describe("điện của khu", () => {
  it("máy phát hết máu thì mất điện; giữ E đủ giây thì có lại, thả hay trúng đạn thì không", () => {
    const room = makeRoom();
    const i = 0;
    const boxes = room.map.index.boxes as BattleBox[];
    boxes[i] = { ...boxes[i]!, generator: true, building: undefined };
    room.destruction.reset();
    room.destruction.hitBox(i, POWER.generatorHp - 1);
    expect(flag(room).power).toBe(true);
    room.destruction.hitBox(i, 1);
    expect(flag(room).power).toBe(false);
    expect(room.map.index.dead![i]).toBeFalsy();

    const p = add(room, "a", 1, 0);
    room.power.repair("a", true);
    room.power.tick(POWER.repairSeconds - 0.1);
    room.power.repair("a", false);
    room.power.tick(1);
    expect(flag(room).power).toBe(false);
    room.power.repair("a", true);
    p.hp -= 5;
    room.power.tick(POWER.repairSeconds);
    expect(flag(room).power).toBe(false);
    room.power.repair("a", true);
    room.power.tick(POWER.repairSeconds);
    expect(flag(room).power).toBe(true);
    // Sửa xong máy phát đầy máu lại.
    room.destruction.hitBox(i, POWER.generatorHp - 1);
    expect(flag(room).power).toBe(true);
  });

  it("máy bật đèn trong vùng tối mất điện, ra thì tắt; tầm thấy giảm nửa, người bật đèn lộ xa hơn", () => {
    const room = makeRoom();
    const bot = add(room, "b", 0, 0, true);
    const enemy = add(room, "e", 5, 5);
    receive(bot.kit, "att:flashlight", []);
    room.power.tick(0.05);
    expect(lit(bot)).toBe(false);
    expect(room.power.sight(bot, enemy)).toBe(1);
    room.power.cut();
    expect(room.power.sight(enemy, bot)).toBe(POWER.dark);
    room.power.tick(0.05);
    expect(lit(bot)).toBe(true);
    expect(room.power.sight(bot, enemy)).toBe(1);
    expect(room.power.sight(enemy, bot)).toBe(POWER.lit);
    bot.x = 100;
    room.power.tick(0.05);
    expect(lit(bot)).toBe(false);
  });

  it("máy phe công thỉnh thoảng bắn hỏng máy phát, phe giữ cờ ở gần thì tới sửa; máy có lệnh thì không", () => {
    vi.useFakeTimers({ now: 10_000 });
    const room = makeRoom();
    const gen = { x: 0, z: 0 };
    const i = 0;
    const boxes = room.map.index.boxes as BattleBox[];
    // Bãi trống xa mọi thứ: chỉ còn máy phát.
    boxes.forEach((b, k) => Math.hypot(b.x, b.z) < 60 && (boxes[k] = { ...b, y: -100 }));
    const y = room.map.world.heightAt(0, 0);
    boxes[i] = { ...boxes[i]!, x: gen.x, y: y + 0.75, z: gen.z, w: 1.3, h: 1.1, d: 2.1, rot: 0, mat: "metal", generator: true, building: undefined };
    room.map = { ...room.map, index: buildIndex(boxes), war: { ...room.map.war!, power: POWER_SITE } };
    room.destruction.reset();
    flag(room).owner = "red";
    room.state.players.clear();
    room.vehicles.clear();
    room.state.vehicles.clear();
    const bot = add(room, "b", 0, 8, true);
    bot.team = "blue";
    bot.kit.active = "primary1";
    const run = (seconds: number, until: () => boolean) => {
      for (let t = 0; t < seconds && !until(); t += 0.1) {
        vi.advanceTimersByTime(100);
        room.bots.tick(0.1);
        room.power.tick(0.1);
      }
    };
    bot.y = room.map.world.heightAt(bot.x, bot.z);
    room.bots.commands.set("b", { x: bot.x, z: bot.z, r: 5, until: Date.now() + 1e9 } as never);
    room.power.reset();
    run(200, () => room.power.out);
    expect(room.power.out).toBe(false);
    room.bots.commands.clear();
    [bot.x, bot.z] = [0, 8];
    run(20, () => room.power.out);
    expect(room.power.out).toBe(true);

    flag(room).owner = "blue";
    run(30, () => !room.power.out);
    expect(room.power.out).toBe(false);
    // Vừa phá xong: còn lâu máy mới được phá nữa.
    expect(room.power.botMayCut).toBe(false);
  });
});

import { afterEach, describe, expect, it, vi } from "vitest";
import { PlayerState } from "@tentides/protocol";
import { WEAPON } from "@tentides/content";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { LAG_MAX_REWIND, LagComp } from "./lagComp.ts";
import { receive } from "./kit.ts";
import { Vehicles } from "./vehicles.ts";

// Tua lại theo trễ mạng: người bắn trúng chỗ họ THẤY người kia (vị trí cũ), dung sai hẹp; không có lịch sử thì như cũ.

const pose = (x: number, y = 0) => ({ x, y, z: 0, rotY: 0, crouching: false, prone: false });

describe("LagComp (vòng đệm tư thế)", () => {
  it("nội suy giữa hai mẫu, giữ tối đa ~1 s, null khi chưa đủ lịch sử", () => {
    const lag = new LagComp();
    expect(lag.poseAt("a", 5)).toBeNull();
    lag.record([["a", pose(0)]], 1000);
    expect(lag.poseAt("a", 1)).toBeNull();
    lag.record([["a", pose(10)]], 2000);
    expect(lag.poseAt("a", 1.5)?.x).toBeCloseTo(5);
    expect(lag.poseAt("a", 0.5)).toBeNull();
    // Mẫu cũ quá 1 s bị bỏ.
    lag.record([["a", pose(20)]], 3500);
    expect(lag.poseAt("a", 1.5)).toBeNull();
    // Người rời phòng thì xoá lịch sử.
    lag.record([], 3600);
    expect(lag.poseAt("a", 3.55)).toBeNull();
  });

  it("tua lại theo rtt cộng độ trễ vẽ của client, có trần chống khai giả", () => {
    const lag = new LagComp();
    expect(lag.rewind("x")).toBeCloseTo(0.2);
    lag.noteRtt("x", 200);
    expect(lag.rewind("x")).toBeCloseTo(0.3);
    for (let i = 0; i < 30; i++) lag.noteRtt("x", 5000);
    expect(lag.rewind("x")).toBe(LAG_MAX_REWIND);
  });
});

type V3 = [number, number, number];
const Y = 260;

function makeRoom() {
  const room = new BattleRoom();
  room.broadcast = (() => {}) as typeof room.broadcast;
  room.state.battleMode = "solo";
  room.bots = new Bots(room);
  room.vehicles = new Vehicles(room);
  (room as unknown as { setupMap: (seed: number) => void }).setupMap(4242);
  room.state.phase = "battle";
  room.clientOf = ((id: string) => ({ send: () => {}, leave: () => {}, id })) as unknown as typeof room.clientOf;
  return room;
}

function addPlayer(room: BattleRoom, id: string, at: V3, gun?: string) {
  const p = new PlayerState();
  p.name = id;
  p.created = true;
  p.alive = true;
  p.hp = 100;
  [p.x, p.y, p.z] = at;
  room.state.players.set(id, p);
  if (gun) {
    receive(p.kit, gun, []);
    p.kit.active = "primary1";
    p.kit.ammo.set(WEAPON.get(gun)!.ammo, 30);
  }
  return p;
}

/** Mục tiêu chạy dọc tia bắn 6 m/s: bây giờ ở x = 13,6; 0,2 s trước (lúc shooter thấy, rtt mặc định 0,1 s + vẽ lùi 0,1 s) ở x = 12,4. */
function shootMoving(d: number, history: boolean) {
  vi.useFakeTimers({ toFake: ["Date"] });
  const now = 1_000_000;
  vi.setSystemTime(now);
  const room = makeRoom();
  addPlayer(room, "shooter", [0, Y, 0], "kar98k");
  const target = addPlayer(room, "target", [13.6, Y, 0]);
  if (history) {
    for (let ms = 600; ms >= 0; ms -= 50) {
      const t = now - ms;
      room.lag.record([["target", pose(13.6 - (6 * ms) / 1000, Y)]], t);
    }
  }
  room.fire("shooter", "kar98k", [0, Y + 1.6, 0], [[1, 0, 0]], [{ target: "target", part: "body", d, ray: 0 }]);
  return target;
}

describe("dò trúng có tua lại theo trễ", () => {
  afterEach(() => vi.useRealTimers());

  it("trúng chỗ người kia từng đứng lúc người bắn thấy (dù giờ đã chạy xa hơn 0,5 m)", () => {
    const target = shootMoving(12.4, true);
    expect(target.hp).toBeLessThan(100);
  });

  it("điểm cách chỗ đã tua lại quá 0,5 m thì bị từ chối", () => {
    // 14,4 m: cách chỗ đã tua lại 2 m (cách chỗ hiện tại chỉ 0,8 m).
    const target = shootMoving(14.4, true);
    expect(target.hp).toBe(100);
  });

  it("chưa có lịch sử thì dùng chỗ hiện tại với dung sai cũ 1,6 m", () => {
    const target = shootMoving(14.4, false);
    expect(target.hp).toBeLessThan(100);
  });
});

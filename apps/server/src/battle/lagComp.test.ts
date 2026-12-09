import { afterEach, describe, expect, it, vi } from "vitest";
import { PlayerState } from "@tentides/protocol";
import { WEAPON } from "@tentides/content";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { LAG_FIRE_BURST, LAG_INTERP, LAG_MAX_REWIND, LAG_RTT_CAP, LAG_RTT_SAMPLES, LAG_SLACK, LAG_SLACK_RUN_MAX, LAG_SLACK_RUN_TIME, LagComp } from "./lagComp.ts";
import { magOf, receive } from "./kit.ts";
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

describe("LagComp (rtt bền khi mạng nghẽn)", () => {
  const feed = (lag: LagComp, ms: number[]) => ms.forEach((m) => lag.noteRtt("x", m));

  it("một lần nghẽn không kéo rtt lên: trung vị bỏ mẫu lạc (trung bình trượt cũ mang nó thêm vài giây)", () => {
    const lag = new LagComp();
    feed(lag, [150, 150, 150, 150, 150, 150]);
    lag.noteRtt("x", 700);
    expect(lag.rttOf("x")).toBeCloseTo(0.15);
    expect(lag.rewind("x")).toBeCloseTo(0.15 + LAG_INTERP);
    // Mẫu tiếp theo bình thường: vẫn 0,15 (không phải 0,15 + dư âm của 700).
    lag.noteRtt("x", 150);
    expect(lag.rewind("x")).toBeCloseTo(0.25);
  });

  it("nghẽn thường xuyên (2 trong 9 mẫu, kiểu mất 3%) vẫn bám rtt thật", () => {
    const lag = new LagComp();
    feed(lag, [200, 600, 200, 200, 200, 500, 200, 200, 200]);
    expect(lag.rttOf("x")).toBeCloseTo(0.2);
  });

  it("rtt đổi thật (đổi mạng) thì ước lượng theo sau sau chừng nửa cửa sổ mẫu, không kẹt ở số cũ", () => {
    const lag = new LagComp();
    feed(lag, Array(LAG_RTT_SAMPLES).fill(100));
    for (let i = 0; i < (LAG_RTT_SAMPLES >> 1); i++) feed(lag, [300]);
    expect(lag.rttOf("x")).toBeCloseTo(0.1);
    feed(lag, [300]);
    expect(lag.rttOf("x")).toBeCloseTo(0.3);
  });

  it("chưa đủ ba mẫu thì lấy mẫu nhỏ hơn: mẫu đầu bị nghẽn không kéo tua lại ra xa; chưa có mẫu thì mặc định", () => {
    const lag = new LagComp();
    expect(lag.rttOf("x")).toBeCloseTo(0.1);
    feed(lag, [450]);
    expect(lag.rttOf("x")).toBeCloseTo(0.45);
    feed(lag, [120]);
    expect(lag.rttOf("x")).toBeCloseTo(0.12);
  });

  it("mẫu bị chặn ở LAG_RTT_CAP và tổng tua lại không vượt LAG_MAX_REWIND; mẫu hỏng bị bỏ", () => {
    const lag = new LagComp();
    feed(lag, Array(LAG_RTT_SAMPLES).fill(60_000));
    expect(lag.rttOf("x")).toBe(LAG_RTT_CAP);
    expect(lag.rewind("x")).toBe(LAG_MAX_REWIND);
    expect(LAG_RTT_CAP + LAG_INTERP).toBeLessThanOrEqual(LAG_MAX_REWIND);
    const other = new LagComp();
    feed(other, [Number.NaN, -5, Infinity, 200]);
    expect(other.rttOf("x")).toBeCloseTo(0.2);
  });

  it("forget xoá cả rtt lẫn lịch sử", () => {
    const lag = new LagComp();
    feed(lag, [300, 300, 300]);
    lag.forget("x");
    expect(lag.rttOf("x")).toBeCloseTo(0.1);
  });
});

describe("LagComp.slackAt (dung sai theo vận tốc người bị bắn)", () => {
  const trail = (vx: number) => {
    const lag = new LagComp();
    for (let ms = 0; ms <= 1000; ms += 50) lag.record([["a", pose((vx * ms) / 1000)]], 10_000 + ms);
    return lag;
  };

  it("đứng yên giữ LAG_SLACK; chưa đủ lịch sử cũng vậy", () => {
    expect(trail(0).slackAt("a", 10.5)).toBeCloseTo(LAG_SLACK);
    expect(new LagComp().slackAt("a", 10.5)).toBe(LAG_SLACK);
    // Mốc t − 0,1 s cũ hơn mẫu đầu tiên.
    expect(trail(5).slackAt("a", 10.05)).toBe(LAG_SLACK);
  });

  it("chạy 5,6 m/s thì nới thêm quãng đi trong LAG_SLACK_RUN_TIME", () => {
    expect(trail(5.6).slackAt("a", 10.5)).toBeCloseTo(LAG_SLACK + 5.6 * LAG_SLACK_RUN_TIME);
  });

  it("nước rút bị chặn ở LAG_SLACK_RUN_MAX, và tổng vẫn chặt hơn dung sai 1,6 m của lúc không có lịch sử", () => {
    const lag = trail(30);
    expect(lag.slackAt("a", 10.5)).toBeCloseTo(LAG_SLACK + LAG_SLACK_RUN_MAX);
    expect(LAG_SLACK + LAG_SLACK_RUN_MAX).toBeLessThan(1.6);
  });

  it("chỉ tính chuyển động ngang (rơi / nhảy dọc không nới)", () => {
    const lag = new LagComp();
    for (let ms = 0; ms <= 1000; ms += 50) lag.record([["a", pose(0, (20 * ms) / 1000)]], 10_000 + ms);
    expect(lag.slackAt("a", 10.5)).toBeCloseTo(LAG_SLACK);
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

  it("phát bắn nghẽn mạng tới muộn: người đang chạy được nới dung sai (0,9 m sau chỗ đã tua lại vẫn trúng)", () => {
    // Chỗ đã tua lại x = 12,4; điểm khai 11,5 cách 0,9 m > LAG_SLACK nhưng < 0,5 + 6 m/s × 0,1 s.
    const target = shootMoving(11.5, true);
    expect(target.hp).toBeLessThan(100);
  });

  it("người đứng yên không được nới: cùng độ lệch 0,9 m thì bị từ chối", () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    const now = 1_000_000;
    vi.setSystemTime(now);
    const room = makeRoom();
    addPlayer(room, "shooter", [0, Y, 0], "kar98k");
    const target = addPlayer(room, "target", [12.4, Y, 0]);
    for (let ms = 600; ms >= 0; ms -= 50) room.lag.record([["target", pose(12.4, Y)]], now - ms);
    room.fire("shooter", "kar98k", [0, Y + 1.6, 0], [[1, 0, 0]], [{ target: "target", part: "body", d: 11.5, ray: 0 }]);
    expect(target.hp).toBe(100);
  });

  it("chưa có lịch sử thì dùng chỗ hiện tại với dung sai cũ 1,6 m", () => {
    const target = shootMoving(14.4, false);
    expect(target.hp).toBeLessThan(100);
  });
});

describe("nhịp bắn khi gói tới dồn cục sau nghẽn mạng", () => {
  afterEach(() => vi.useRealTimers());

  const setup = () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(1_000_000);
    const room = makeRoom();
    const me = addPlayer(room, "shooter", [0, Y, 0], "m416");
    const shoot = () => room.fire("shooter", "m416", [0, Y + 1.6, 0], [[1, 0, 0]], []);
    return { me, shoot };
  };

  it("phát bắn dồn cục tới cùng lúc: nhận thêm vài phát (nợ ghi lại), phát thừa bị bỏ", () => {
    const { me, shoot } = setup();
    for (let i = 0; i < 6; i++) shoot();
    // M416: nhịp 68,6 ms, cho sớm 150 ms: 3 phát cùng lúc.
    expect(30 - magOf(me.kit, "primary1")).toBe(3);
    // Nợ đã trả sau chừng nửa giây: bắn lại được.
    vi.setSystemTime(1_000_500);
    shoot();
    expect(30 - magOf(me.kit, "primary1")).toBe(4);
  });

  it("tốc độ trung bình vẫn không vượt rpm (bóp cò liên tục 1 s chỉ ra ~16 phát, không phải 100)", () => {
    const { me, shoot } = setup();
    for (let ms = 0; ms < 1000; ms += 5) {
      vi.setSystemTime(1_000_000 + ms);
      shoot();
    }
    const fired = 30 - magOf(me.kit, "primary1");
    const gap = (60000 / WEAPON.get("m416")!.rpm) * 0.8;
    expect(fired).toBeLessThanOrEqual(Math.ceil(1000 / gap + (LAG_FIRE_BURST * 1000) / gap) + 1);
    expect(fired).toBeGreaterThanOrEqual(Math.floor(1000 / gap));
  });

  it("súng chậm không bắn được hai phát liền nhau dù nợ còn", () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(1_000_000);
    const room = makeRoom();
    const me = addPlayer(room, "shooter", [0, Y, 0], "kar98k");
    const shoot = () => room.fire("shooter", "kar98k", [0, Y + 1.6, 0], [[1, 0, 0]], []);
    const before = magOf(me.kit, "primary1");
    shoot();
    vi.setSystemTime(1_000_500);
    shoot();
    expect(before - magOf(me.kit, "primary1")).toBe(1);
  });
});

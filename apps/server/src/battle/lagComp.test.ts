import { afterEach, describe, expect, it, vi } from "vitest";
import { FireMessage, PlayerState } from "@tentides/protocol";
import { WEAPON } from "@tentides/content";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { LAG_FIRE_BURST, LAG_FIRE_T_TOLERANCE, LAG_INTERP, LAG_MAX_REWIND, LAG_RTT_CAP, LAG_RTT_SAMPLES, LAG_SLACK, LAG_SLACK_RUN_MAX, LAG_SLACK_RUN_TIME, LagComp } from "./lagComp.ts";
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

describe("LagComp.rewindTime (giờ bắn `t` client khai, có kẹp)", () => {
  const NOW = 1000;

  it("thiếu `t` hay `t` không phải số hữu hạn: y hệt cách cũ (giờ nhận − rtt − LAG_INTERP)", () => {
    const lag = new LagComp();
    lag.noteRtt("x", 180);
    const legacy = NOW - lag.rewind("x");
    expect(lag.rewindTime("x", NOW)).toBe(legacy);
    expect(lag.rewindTime("x", NOW, undefined)).toBe(legacy);
    for (const bad of [Number.NaN, Infinity, -Infinity, "9" as unknown as number, null as unknown as number]) expect(lag.rewindTime("x", NOW, bad)).toBe(legacy);
  });

  it("`t` khớp cách cũ thì ra đúng giờ cũ; `t` sớm hơn (gói bị nghẽn chiều đi) thì tua lại xa hơn đúng bấy nhiêu", () => {
    const lag = new LagComp();
    // rtt mặc định 0,1 s: cách cũ tua tới NOW − 0,2.
    expect(lag.rewindTime("x", NOW, NOW - 0.1)).toBeCloseTo(NOW - 0.2);
    expect(lag.rewindTime("x", NOW, NOW - 0.1 - 0.25)).toBeCloseTo(NOW - 0.2 - 0.25);
  });

  it("`t` quá xa quá khứ chỉ lùi tới mép rtt + LAG_FIRE_T_TOLERANCE quanh cách cũ, và không quá LAG_MAX_REWIND", () => {
    const lag = new LagComp();
    const edge = NOW - 0.2 - (0.1 + LAG_FIRE_T_TOLERANCE);
    expect(lag.rewindTime("x", NOW, NOW - 100)).toBeCloseTo(edge);
    expect(lag.rewindTime("x", NOW, -1e12)).toBeCloseTo(edge);
    // rtt lớn (khai giả hay mạng tồi): mép bị trần tua lại chặn, không lùi quá cách cũ đã chạm trần.
    const slow = new LagComp();
    for (let i = 0; i < LAG_RTT_SAMPLES; i++) slow.noteRtt("x", 60_000);
    expect(slow.rewind("x")).toBe(LAG_MAX_REWIND);
    expect(slow.rewindTime("x", NOW, NOW - 100)).toBeCloseTo(NOW - LAG_MAX_REWIND);
    for (const t of [NOW - 100, NOW - 0.5, NOW, NOW + 100]) expect(slow.rewindTime("x", NOW, t)).toBeGreaterThanOrEqual(NOW - LAG_MAX_REWIND - 1e-9);
  });

  it("`t` ở tương lai không bao giờ dò vào tương lai: tối đa là giờ nhận", () => {
    const lag = new LagComp();
    expect(lag.rewindTime("x", NOW, NOW + 100)).toBeLessThanOrEqual(NOW);
    expect(lag.rewindTime("x", NOW, 1e300)).toBeLessThanOrEqual(NOW);
    // Và không mới hơn cách cũ quá rtt + dung sai.
    expect(lag.rewindTime("x", NOW, NOW + 100)).toBeLessThanOrEqual(NOW - 0.2 + 0.1 + LAG_FIRE_T_TOLERANCE + 1e-9);
  });

  it("với mọi `t` kết quả nằm trong [NOW − LAG_MAX_REWIND, NOW] và cách giờ cũ ≤ rtt + dung sai", () => {
    for (const rttMs of [0, 50, 150, 300, 5000]) {
      const lag = new LagComp();
      for (let i = 0; i < 5; i++) lag.noteRtt("x", rttMs);
      const legacy = NOW - lag.rewind("x");
      for (const t of [-1e9, NOW - 50, NOW - 1, NOW - 0.6, NOW - 0.3, NOW - 0.1, NOW, NOW + 0.1, NOW + 50, 1e9]) {
        const r = lag.rewindTime("x", NOW, t);
        expect(r).toBeGreaterThanOrEqual(NOW - LAG_MAX_REWIND - 1e-9);
        expect(r).toBeLessThanOrEqual(NOW + 1e-9);
        expect(Math.abs(r - legacy)).toBeLessThanOrEqual(lag.rttOf("x") + LAG_FIRE_T_TOLERANCE + 1e-9);
      }
    }
  });
});

describe("dò trúng với giờ bắn `t` (phát bắn bị nghẽn chiều đi)", () => {
  afterEach(() => vi.useRealTimers());

  const V = 9; // nước rút 8,6 m/s làm tròn
  const X0 = 20;
  const NOW = 1_000_000;

  /**
   * Mục tiêu chạy dọc tia bắn 9 m/s, bây giờ ở x = 20. rtt mặc định 0,1 s nên cách cũ tua tới now − 0,2 s. Phát bắn bị nghẽn chiều đi
   * thêm `delay` giây: người bắn bóp cò lúc thấy mục tiêu ở giờ `now − 0,2 − delay` (client ước lượng giờ server lúc bắn = now − 0,1 − delay,
   * trừ LAG_INTERP). `point`: điểm trúng khai (m dọc tia); mặc định chỗ người bắn thật sự thấy. `t`: giờ khai (undefined = thiếu).
   */
  function shoot(delay: number, t: number | undefined, point?: number, history = true) {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(NOW);
    const room = makeRoom();
    addPlayer(room, "shooter", [0, Y, 0], "kar98k");
    const target = addPlayer(room, "target", [X0, Y, 0]);
    if (history) for (let ms = 600; ms >= 0; ms -= 50) room.lag.record([["target", pose(X0 - (V * ms) / 1000, Y)]], NOW - ms);
    const seen = X0 - V * (0.2 + delay);
    room.fire("shooter", "kar98k", [0, Y + 1.6, 0], [[1, 0, 0]], [{ target: "target", part: "body", d: point ?? seen, ray: 0 }], t);
    return target.hp;
  }
  const honestT = (delay: number) => (NOW - 100 - delay * 1000) / 1000;

  it.each([0.15, 0.2, 0.25])("gói trễ chiều đi %s s: cách cũ bỏ (lệch %s×9 m > dung sai), có `t` thật thì trúng", (delay) => {
    expect(shoot(delay, undefined)).toBe(100);
    expect(shoot(delay, honestT(delay))).toBeLessThan(100);
  });

  it("gói không trễ thêm: có `t` hay không đều trúng như nhau", () => {
    expect(shoot(0, undefined)).toBeLessThan(100);
    expect(shoot(0, honestT(0))).toBeLessThan(100);
  });

  it("thiếu `t` hoặc `t` không phải số: kết quả y hệt trước (đều bị bỏ ở độ trễ 0,25 s)", () => {
    const base = shoot(0.25, undefined);
    expect(shoot(0.25, Number.NaN)).toBe(base);
    expect(shoot(0.25, Infinity)).toBe(base);
    expect(base).toBe(100);
  });

  it("`t` khai giả quá xa quá khứ: bị kẹp, không bắn được vào chỗ mục tiêu đứng 0,7 s trước", () => {
    // Chỗ mục tiêu 0,7 s trước: x = 13,7. Mép kẹp là now − 0,5 s (x = 15,5), cách 1,8 m > dung sai 1,3 m.
    expect(shoot(0.5, honestT(0.5), X0 - V * 0.7)).toBe(100);
    expect(shoot(0.5, (NOW - 100_000) / 1000, X0 - V * 0.7)).toBe(100);
    expect(shoot(0.5, -1e12, X0 - V * 0.7)).toBe(100);
  });

  it("`t` ở tương lai: không dò vào tương lai, và không giúp bắn vào chỗ cũ mà cách cũ cũng trúng", () => {
    // Điểm khai ở chỗ cách cũ tua tới (x = 18,2): cách cũ trúng; `t` tương lai kẹp về giờ nhận (x = 20), lệch 1,8 m > 1,3 m nên bị bỏ.
    const legacySpot = X0 - V * 0.2;
    expect(shoot(0, undefined, legacySpot)).toBeLessThan(100);
    expect(shoot(0, NOW / 1000 + 50, legacySpot)).toBe(100);
  });

  it("không tăng tỉ lệ trúng gian lận: quét mọi `t` khai và mọi điểm trong 3 m, tập điểm trúng không rộng hơn cách cũ ∪ cửa sổ kẹp", () => {
    // Với mỗi điểm khai, tìm `t` giả nào đó làm phát trúng. Điểm nào cách quá xa cả cửa sổ kẹp [now − 0,5; now] thì không `t` nào cứu được.
    const farBack = X0 - V * 0.5 - 1.4; // cách mép cũ nhất của cửa sổ hơn dung sai 1,3 m
    for (const t of [-1e12, NOW / 1000 - 10, NOW / 1000 - 0.7, NOW / 1000 - 0.45, NOW / 1000 - 0.2, NOW / 1000, NOW / 1000 + 10, Number.NaN]) {
      expect(shoot(0.5, t, farBack)).toBe(100);
    }
    // Điểm quá xa phía trước (mục tiêu chưa tới đó), kể cả tại giờ hiện tại.
    const ahead = X0 + 1.5;
    for (const t of [-1e12, NOW / 1000 - 0.2, NOW / 1000, NOW / 1000 + 10]) expect(shoot(0, t, ahead)).toBe(100);
  });

  it("chưa có lịch sử (người mới vào): `t` không đổi gì, vẫn dùng chỗ hiện tại với dung sai 1,6 m", () => {
    expect(shoot(0.25, honestT(0.25), X0 - 1.0, false)).toBeLessThan(100);
    expect(shoot(0.25, undefined, X0 - 1.0, false)).toBeLessThan(100);
  });
});

describe("FireMessage.t (trường tuỳ chọn trên dây)", () => {
  const base = { weapon: "m416", o: [0, 1, 0], rays: [[0, 0, 1]], hits: [] };

  it("thiếu `t` (bản web) vẫn hợp lệ và không sinh trường `t`", () => {
    const r = FireMessage.safeParse(base);
    expect(r.success).toBe(true);
    expect(r.success && "t" in r.data).toBe(false);
  });

  it("`t` là số hữu hạn thì giữ nguyên; NaN, vô cực, chuỗi thì cả gói bị loại", () => {
    expect(FireMessage.parse({ ...base, t: 1_781_000_000.123 }).t).toBe(1_781_000_000.123);
    for (const bad of [Number.NaN, Infinity, -Infinity, "1", null]) expect(FireMessage.safeParse({ ...base, t: bad }).success).toBe(false);
  });
});

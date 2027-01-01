import { describe, expect, it, vi } from "vitest";
import { FRAG, buildIndex, type BattleBox } from "@tentides/content";
import type { PlayerState } from "@tentides/protocol";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { Vehicles } from "./vehicles.ts";

// Máy như người chơi thật: nghe ra hướng (có sai số), đạn vèo sát thì giật mình rồi nấp rồi ngó ra bắn trả, không bắn khi đồng
// đội chắn đường đạn, không ném lựu đạn lên đầu đồng đội, không nhìn xuyên tường.

type Priv = {
  brains: Map<string, { wx: number; wz: number; visAt: number; pause: number; burst: number; nade: number; target: string; sees: boolean; lx: number; lz: number; zero: number }>;
  shoot(id: string, b: unknown, dt: number, weaponId: string, eye: [number, number, number], target: PlayerState, d: number): void;
  lob(id: string, p: PlayerState, tx: number, ty: number, tz: number, kind: "frag" | "smoke"): void;
};

function setup(n = 3) {
  const room = new BattleRoom();
  room.broadcast = (() => {}) as typeof room.broadcast;
  room.state.battleMode = "solo";
  room.bots = new Bots(room);
  room.vehicles = new Vehicles(room);
  (room as unknown as { setupMap: (seed: number) => void }).setupMap(4242);
  room.state.phase = "battle";
  room.clientOf = (() => ({ send: () => {}, leave: () => {} })) as unknown as typeof room.clientOf;
  room.bots.sync(n);
  room.bots.equipAll();
  const at = (id: string, x: number, z: number, team = "") => {
    const p = room.state.players.get(id)!;
    p.x = x;
    p.z = z;
    p.y = room.map.world.heightAt(x, z);
    p.team = team;
    p.alive = true;
    return p;
  };
  return { room, bots: room.bots, priv: room.bots as unknown as Priv, at };
}

describe("máy nghe tiếng súng", () => {
  it("đi dò về hướng tiếng súng nhưng không biết chỗ chính xác của kẻ bắn", () => {
    const { priv, bots, at } = setup(2);
    at("bot1", 0, 0);
    at("bot2", 90, 0);
    // Sai số nghe là ngẫu nhiên (đuôi hiếm khi lệch quá 80 m): cố định ở mức +0,7σ; phân bố đã kiểm ở botSenses.test.ts.
    const rand = vi.spyOn(Math, "random").mockReturnValue(0.6);
    bots.onShot("bot2", 90, 0, 140);
    rand.mockRestore();
    const b = priv.brains.get("bot1")!;
    expect(b.wx === 90 && b.wz === 0).toBe(false);
    expect(Math.hypot(b.wx - 90, b.wz)).toBeLessThan(80);
    expect(b.wx).toBeGreaterThan(20);
  });

  it("xa quá tầm nghe thì không phản ứng", () => {
    const { priv, bots, at } = setup(2);
    at("bot1", 0, 0);
    at("bot2", 150, 0);
    const b = priv.brains.get("bot1")!;
    const [wx, wz] = [b.wx, b.wz];
    bots.onShot("bot2", 150, 0, 60);
    expect([b.wx, b.wz]).toEqual([wx, wz]);
  });
});

describe("đạn vèo sát", () => {
  it("giật mình (khựng) rồi nấp rồi ngó ra bắn trả; không tự biết chỗ thật của kẻ bắn", () => {
    const { room, bots, at } = setup(2);
    const me = at("bot1", 0, 0);
    at("bot2", 140, 0);
    expect(bots.reflexOf("bot1")).toBe("");
    // Đạn bay từ chỗ kẻ bắn ngang qua cách bot1 ~1 m.
    bots.onShot("bot2", 140, 0, 160, [140, me.y + 1.5, 0], [[-20, me.y + 1.5, 1]]);
    expect(bots.reflexOf("bot1")).toBe("freeze");
    const seen: string[] = [];
    let crouched = false;
    for (let t = 0; t < 8; t += 0.05) {
      bots.tick(0.05);
      const ph = bots.reflexOf("bot1");
      if (seen[seen.length - 1] !== ph) seen.push(ph);
      if (ph === "hide" && me.crouching) crouched = true;
    }
    expect(seen.slice(0, 3)).toEqual(["freeze", "hide", "peek"]);
    expect(crouched).toBe(true);
    expect(room.state.players.get("bot1")!.alive).toBe(true);
  });
});

describe("đồng đội chắn đường đạn", () => {
  it("đồng đội đứng giữa máy và địch thì máy không bóp cò; dịch ra khỏi đường đạn thì bắn", () => {
    const { room, priv, at } = setup(3);
    const me = at("bot1", 0, 0, "red");
    const mate = at("bot2", 10, 0, "red");
    const foe = at("bot3", 30, 0, "blue");
    const fire = vi.spyOn(room, "fire").mockImplementation(() => {});
    const b = priv.brains.get("bot1")!;
    b.visAt = 0; // vừa dò thấy: khỏi dò tia tầm nhìn
    const eye: [number, number, number] = [me.x, me.y + 1.55, me.z];
    priv.shoot("bot1", b, 0.05, "m416", eye, foe, 30);
    expect(fire).not.toHaveBeenCalled();
    mate.z = 10;
    b.pause = 0;
    b.burst = 0;
    priv.shoot("bot1", b, 0.05, "m416", eye, foe, 30);
    expect(fire).toHaveBeenCalled();
  });

  it("không ném lựu đạn khi đồng đội trong tầm nổ", () => {
    const { room, priv, at } = setup(3);
    const me = at("bot1", 0, 0, "red");
    me.kit.frag = 2;
    const mate = at("bot2", 22, 0, "red");
    at("bot3", 20, 0, "blue");
    const throwG = vi.spyOn(room, "throwGrenade").mockImplementation(() => {});
    priv.lob("bot1", me, 20, me.y, 0, "frag");
    expect(throwG).not.toHaveBeenCalled();
    mate.x = 20 + FRAG.radius + 5;
    priv.lob("bot1", me, 20, me.y, 0, "frag");
    expect(throwG).toHaveBeenCalledTimes(1);
  });
});

describe("tầm nhìn", () => {
  it("không nhìn xuyên tường", () => {
    const { room, bots } = setup(1);
    // Tự dựng một bức tường gạch trên chỗ đất bằng, thoáng (chưa có tường thì nhìn thông cả hai phía): tường là thứ duy nhất đổi kết quả.
    const hAt = room.map.world.heightAt;
    const eyeAt = (sx: number, sh: number, sz: number): [number, number, number] => [sx, sh + 1.55, sz - 4];
    let spot: [number, number, number] | null = null;
    for (let x = -150; x < 150 && !spot; x += 11)
      for (let z = -150; z < 150 && !spot; z += 13) {
        const h = hAt(x, z);
        if (h < 1.5 || ![-6, -3, 3, 6].every((k) => Math.abs(hAt(x, z + k) - h) < 0.1)) continue;
        if (bots.visible(eyeAt(x, h, z), x, h + 1.2, z + 4) && bots.visible(eyeAt(x, h, z), x, h + 1.2, z - 1)) spot = [x, h, z];
      }
    expect(spot).not.toBeNull();
    const [sx, sh, sz] = spot!;
    const wall: BattleBox = { x: sx, y: sh + 1.5, z: sz, w: 8, h: 3, d: 0.3, rot: 0, pitch: 0, mat: "brick", solid: true };
    room.map.index = buildIndex([...room.map.index.boxes, wall]);
    const eye = eyeAt(sx, sh, sz);
    // Hai bên tường: có tường chắn thì không thấy; cùng một phía thì vẫn thấy.
    expect(bots.visible(eye, sx, sh + 1.2, sz + 4)).toBe(false);
    expect(bots.visible(eye, sx, sh + 1.2, sz - 1)).toBe(true);
  });
});

describe("sai lầm giống người", () => {
  const armed = () => {
    const h = setup(3);
    const me = h.at("bot1", 0, 0, "red");
    const foe = h.at("bot2", 60, 0, "blue");
    const other = h.at("bot3", 0, 60, "blue");
    const shots: { rays: [number, number, number][]; hits: unknown[] }[] = [];
    vi.spyOn(h.room, "fire").mockImplementation((_id, _w, _o, rays, hits) => void shots.push({ rays, hits }));
    const b = h.priv.brains.get("bot1")!;
    const eye: [number, number, number] = [me.x, me.y + 1.55, me.z];
    const shoot = (t: PlayerState) => {
      b.visAt = 0;
      b.pause = 0;
      h.priv.shoot("bot1", b, 0.05, "m416", eye, t, 60);
    };
    return { ...h, me, foe, other, b, eye, shots, shoot };
  };

  it("đổi mục tiêu thì dò đạn lại từ đầu", () => {
    const { b, foe, other, shoot } = armed();
    for (let i = 0; i < 4; i++) shoot(foe);
    expect(b.zero).toBe(4);
    shoot(other);
    expect(b.zero).toBe(1);
  });

  it("phát trượt đi sát người (đủ gần để nghe đạn vèo), không đè lên người", () => {
    const { foe, eye, shots, shoot } = armed();
    const rand = vi.spyOn(Math, "random").mockReturnValue(0.99);
    shoot(foe);
    rand.mockRestore();
    const [rx, ry, rz] = shots[0]!.rays[0]!;
    expect(shots[0]!.hits).toEqual([]);
    const k = (foe.x - eye[0]) / rx;
    const off = Math.hypot(eye[2] + rz * k - foe.z, eye[1] + ry * k - (foe.y + 1.2));
    expect(off).toBeGreaterThan(0.6);
    expect(off).toBeLessThan(2.2);
  });

  it("bị người chưa nhìn thấy bắn trúng thì không quay theo chỗ thật của họ", () => {
    const { b, bots } = armed();
    b.target = "bot2";
    b.sees = true;
    bots.onHurt("bot1", "bot3");
    expect(b.sees).toBe(false);
    expect(b.lx === 0 && b.lz === 60).toBe(false);
  });
});

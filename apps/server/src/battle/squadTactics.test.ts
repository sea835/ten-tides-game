import { describe, expect, it } from "vitest";
import { BotTeam } from "./botTeam.ts";
import { CHARGE, CONTACT, TURN, charging, inContact, newSquad, openGap, stepTurn } from "./squadTactics.ts";

describe("tổ đánh theo hai nhóm", () => {
  it("đổi vai khi cả nhóm chạy đã tới, hay hết giờ lượt", () => {
    const s = newSquad();
    expect(stepTurn(s, 2, 10)).toBe(true);
    const first = s.mover;
    s.arrived.add("a");
    expect(stepTurn(s, 2, 10 + TURN.min)).toBe(false);
    s.arrived.add("b");
    expect(stepTurn(s, 2, 10 + TURN.min)).toBe(true);
    expect(s.mover).not.toBe(first);
    expect(stepTurn(s, 2, 10 + TURN.min + TURN.max)).toBe(true);
    expect(s.mover).toBe(first);
  });

  it("đo đoạn trống liền dài nhất", () => {
    expect(openGap(() => 30, 0, 0, 1, 0)).toBe(40);
    expect(openGap((x) => (x % 16 === 0 ? 0 : 30), 0, 0, 1, 0)).toBe(12);
  });

  it("chỉ thay phiên khi địch gần và mới thấy; sát cờ thì xông vào", () => {
    const seen = { x: 0, z: 0, t: 10 };
    expect(inContact(seen, 11, CONTACT.dist - 1, 0)).toBe(true);
    expect(inContact(seen, 11, CONTACT.dist + 1, 0)).toBe(false);
    expect(inContact(seen, 10 + CONTACT.fresh, 1, 0)).toBe(false);
    const f = { x: 0, z: 0, r: 20 };
    expect(charging(f, 20 + CHARGE - 1, 0)).toBe(true);
    expect(charging(f, 20 + CHARGE + 1, 0)).toBe(false);
  });

  const unit = (n: number, x: number, bot = true, role = "rifle") => ({ id: bot ? `bot${n}` : `human${n}`, team: "blue", role, bot, alive: true, vehicle: "", x, z: 0 });
  const flags: [string, { x: number; z: number; owner: string; blue: number; red: number }][] = [["A", { x: 100, z: 0, owner: "", blue: 0, red: 0 }]];

  it("người chơi vào tổ thì máy trong tổ theo người chơi; súng máy ở nhóm yểm trợ", () => {
    const team = new BotTeam();
    team.tick([unit(1, 0, false), ...Array.from({ length: 9 }, (_, k) => unit(k + 1, 0, true, k === 7 ? "support" : "rifle"))], flags, ["blue"]);
    for (const n of [1, 2, 3, 4]) expect(team.orders.get(`bot${n}`)).toMatchObject({ task: "follow", lead: "human1" });
    expect(team.orders.get("bot5")!.task).not.toBe("follow");
    expect(team.element("bot8")).toBe(0);
  });

  it("đổi màu hai phe (lật bản đồ 180°) thì lệnh của tổ đối xứng theo", () => {
    // Hai cờ của mình cùng bị đánh và một cờ trống: chạy một lần cho Xanh, một lần cho Đỏ trên thế trận lật lại.
    const orders = (side: "blue" | "red") => {
      const k = side === "blue" ? 1 : -1;
      const units = Array.from({ length: 30 }, (_, i) => ({ ...unit(i + 1, k * (-20 - (i % 7))), team: side, z: k * (i % 3) }));
      const flag = (x: number, owner: string, enemies: number) => ({ x: k * x, z: 0, owner, blue: side === "red" ? enemies : 0, red: side === "blue" ? enemies : 0 });
      // Thứ tự cờ trên bản đồ giữ nguyên A, B, C dù phe nào: A luôn ở x âm.
      const list = [flag(-100, side, 3), flag(0, side, 7), flag(100, "", 0)];
      if (side === "red") list.reverse();
      const team = new BotTeam();
      team.tick(units, list.map((f, i) => ["ABC"[i]!, f] as [string, typeof f]), [side]);
      const flip: Record<string, string> = { A: "C", B: "B", C: "A" };
      const mirror = (id: string) => (side === "blue" ? id : flip[id]);
      const at = (v: { x: number; z: number } | null | undefined) => v && [k * v.x, k * v.z].map((n) => Math.round(n) + 0);
      return units.map((u) => {
        const o = team.orders.get(u.id)!;
        return { flag: mirror(o.flag), task: o.task, via: at(o.via) };
      });
    };
    expect(orders("red")).toEqual(orders("blue"));
  });

  it("tổ còn dưới nửa thì nhập tổ gần đó", () => {
    const team = new BotTeam();
    const units = Array.from({ length: 10 }, (_, k) => ({ ...unit(k + 1, k < 5 ? 0 : 60), alive: k < 7 }));
    team.tick(units, flags, ["blue"]);
    expect(team.mates("bot6")).toContain("bot1");
    expect(team.orders.get("bot6")!.squad).toBe("blue:0");
    expect(team.orders.get("bot6")!.rally).toBeTruthy();
  });
});

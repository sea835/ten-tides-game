import { describe, expect, it } from "vitest";
import { BotTeam, pickRole, quotaRoles, roleShares } from "./botTeam.ts";

const count = (roles: string[]) => roles.reduce<Record<string, number>>((m, r) => ((m[r] = (m[r] ?? 0) + 1), m), {});

describe("hạn mức vai trò của máy", () => {
  it("47 máy bộ binh chia theo bảng: súng máy 20%, chống tăng 15%, bắn tỉa 10% (≤12%), còn lại đột kích", () => {
    const c = count(quotaRoles(47, 0));
    expect(c.support).toBe(9);
    expect(c.antitank).toBe(7);
    expect(c.sniper).toBe(5);
    expect(c.sniper! / 47).toBeLessThanOrEqual(0.12);
    expect(c.rifle).toBe(26);
  });

  it("địch còn ≥2 xe tăng thì chống tăng lên 25%", () => {
    expect(roleShares(2).antitank).toBe(0.25);
    expect(roleShares(1).antitank).toBe(0.15);
    expect(count(quotaRoles(40, 3)).antitank).toBe(10);
  });

  it("hồi sinh bù vai đang thiếu so với số đang sống", () => {
    // 10 đột kích, không ai khác: máy kế tiếp là súng máy (thiếu nhiều nhất).
    expect(pickRole({ rifle: 10 }, 0)).toBe("support");
    // Đã đủ súng máy, chống tăng, bắn tỉa: về đột kích.
    expect(pickRole({ rifle: 5, support: 2, antitank: 2, sniper: 1 }, 0)).toBe("rifle");
    // Lái tăng không tính vào hạn mức.
    expect(pickRole({ rifle: 6, support: 2, antitank: 1, sniper: 1, tanker: 3 }, 0)).toBe("antitank");
  });
});

describe("phối hợp cấp đội", () => {
  const unit = (n: number, team: string, role: string, x: number, z = 0) => ({ id: `bot${n}`, team, role, bot: true, alive: true, vehicle: "", x, z });
  const flag = (x: number, owner = "", blue = 0, red = 0) => ({ x, z: 0, owner, blue, red });

  it("tổ 5 người theo thứ tự id, mỗi tổ một tổ trưởng không phải bắn tỉa; cờ bị đánh có tổ giữ", () => {
    const team = new BotTeam();
    const units = Array.from({ length: 20 }, (_, k) => unit(k + 1, "blue", k === 0 ? "sniper" : k % 4 === 1 ? "support" : "rifle", -100 + k));
    team.tick(units, [["A", flag(-120, "blue", 0, 3)], ["B", flag(0)], ["C", flag(100)]], ["blue"]);
    expect(team.mates("bot1")).toEqual(["bot2", "bot3", "bot4", "bot5"]);
    expect(team.orders.get("bot1")!.leader).toBe(false);
    expect(team.orders.get("bot2")!.leader).toBe(true);
    const tasks = [...team.orders.values()].map((o) => o.task);
    expect(tasks).toContain("defend");
    expect(team.orders.get("bot1")!.flag).toBe("A");
    // Tổ đánh nhắm cờ chưa phải của phe mình.
    for (const o of team.orders.values()) if (o.task === "attack" || o.task === "flank") expect(o.flag).not.toBe("A");
  });

  it("cờ vừa chiếm được giữ bằng vài máy súng máy / chống tăng", () => {
    const team = new BotTeam();
    // 5 súng máy: tổ trưởng không ở lại giữ cờ, nên cần đủ súng máy không phải tổ trưởng cho trường hợp 3 người.
    const units = Array.from({ length: 10 }, (_, k) => unit(k + 1, "blue", k % 2 === 1 ? "support" : "rifle", 0));
    team.tick(units, [["A", flag(0)], ["B", flag(150)]], ["blue"]);
    team.tick(units, [["A", flag(0, "blue")], ["B", flag(150)]], ["blue"]);
    const hold = [...team.orders.entries()].filter(([, o]) => o.task === "hold");
    // Không có địch trong vòng cờ: chỉ một người ở lại, còn lại đi đánh tiếp.
    expect(hold.length).toBe(1);
    expect(hold.every(([id, o]) => o.flag === "A" && units.find((u) => u.id === id)!.role === "support")).toBe(true);
    team.tick(units, [["A", flag(0, "blue", 0, 2)], ["B", flag(150)]], ["blue"]);
    expect([...team.orders.values()].filter((o) => o.task === "hold").length).toBe(3);
  });
});

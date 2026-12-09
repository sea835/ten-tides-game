import { existsSync, readFileSync, readdirSync } from "node:fs";
import { resolve } from "node:path";
import { describe, expect, it } from "vitest";
import { ARTILLERY, STREAKS } from "@tentides/content";
import { Messages, PlayerState, type RejectedMessage } from "@tentides/protocol";
import { BattleRoom } from "./BattleRoom.ts";
import { Bots } from "./bots.ts";
import { REJECTS, rejection } from "./rejects.ts";
import { MatchRewards } from "./rewards.ts";
import { Vehicles } from "./vehicles.ts";
import { War } from "./war.ts";

// Mã lỗi cho tin `rejected` của trận: `reason` tiếng Việt giữ nguyên, thêm `code` (+ `args`) để client Unity tự dịch.

type Sent = { to: string; type: string; msg: unknown };

function makeWar() {
  const room = new BattleRoom();
  const sent: Sent[] = [];
  room.broadcast = (() => undefined) as typeof room.broadcast;
  room.clientOf = ((id: string) => ({ send: (type: string, msg: unknown) => sent.push({ to: id, type, msg }) })) as unknown as typeof room.clientOf;
  room.state.battleMode = "war";
  room.bots = new Bots(room);
  room.vehicles = new Vehicles(room);
  room.war = new War(room);
  (room as unknown as { setupMap: (seed: number) => void }).setupMap(7);
  const rewards = (room as unknown as { rewards: MatchRewards }).rewards;
  for (const id of ["u1", "u2"]) {
    const p = new PlayerState();
    p.name = id;
    p.created = true;
    room.state.players.set(id, p);
    rewards.xp.track(id, p, 0);
  }
  room.war.pickSide("u1", "blue");
  room.war.pickSide("u2", "red");
  room.state.bots = 2;
  (room as unknown as { startMatch: () => void }).startMatch();
  (room as unknown as { beginBattle: () => void }).beginBattle();
  for (const [id, q] of room.state.players) if (q.bot) room.state.players.delete(id);
  let t = 1_000_000;
  room.streaks.now = () => t;
  return { room, sent, advance: (ms: number) => (t += ms) };
}

const rejected = (sent: Sent[]) => sent.filter((s) => s.type === Messages.rejected).map((s) => s.msg as RejectedMessage);

/** Máy khách giả ghi lại mọi tin gửi đi. */
function fakeClient() {
  const out: { type: string; msg: unknown }[] = [];
  return { out, client: { sessionId: "s", send: (type: string, msg: unknown) => out.push({ type, msg }) } };
}

describe("rejection()", () => {
  it("điền {n} vào reason, giữ code, args là chuỗi; không đối số thì không có args", () => {
    expect(rejection(REJECTS.streakCooldown, "Mưa pháo", 12)).toEqual({ reason: "Mưa pháo: chờ thêm 12 giây.", code: "streak.cooldown", args: ["Mưa pháo", "12"] });
    expect(rejection(REJECTS.buyNoMoney)).toEqual({ reason: "Không đủ tiền.", code: "buy.noMoney" });
  });

  it("mã không trùng nhau và có dạng <nhóm>.<mục>", () => {
    const codes = Object.values(REJECTS).map((d) => d.code);
    expect(new Set(codes).size).toBe(codes.length);
    for (const c of codes) expect(c).toMatch(/^[a-z]+\.[a-z][a-zA-Z]+$/);
  });
});

describe("BattleRoom gửi code kèm reason", () => {
  it("mua hàng: hết tiền, món không bán", () => {
    const { room, sent } = makeWar();
    const { client, out } = fakeClient();
    const buy = (item: string) => (room as unknown as { buy: (id: string, item: string, c: unknown) => void }).buy("u1", item, client);
    room.state.players.get("u1")!.kit.money = 0;
    buy("frag");
    buy("khong-co-mon-nay");
    const msgs = out.filter((o) => o.type === Messages.rejected).map((o) => o.msg as RejectedMessage);
    expect(msgs[0]).toEqual({ reason: "Không đủ tiền.", code: "buy.noMoney" });
    expect(msgs[1]).toEqual({ reason: "Món này không bán.", code: "buy.notForSale" });
    expect(rejected(sent)).toEqual([]);
    room.onDispose();
  });

  it("chỉ chủ phòng", () => {
    const { room } = makeWar();
    const { client, out } = fakeClient();
    (room as unknown as { sessions: Map<string, string> }).sessions.set("s", "u2");
    room.state.hostId = "u1";
    expect((room as unknown as { hostOnly: (c: unknown) => boolean }).hostOnly(client)).toBe(false);
    expect(out[0]).toEqual({ type: Messages.rejected, msg: { reason: "Chỉ chủ phòng mới làm được việc này.", code: "room.hostOnly" } });
    room.onDispose();
  });

  it("chi viện: thiếu điểm, chờ, ngoài bản đồ, mưa pháo sát mình", () => {
    const { room, sent, advance } = makeWar();
    const u1 = room.state.players.get("u1")!;
    u1.alive = true;
    u1.hp = 100;
    u1.vehicle = "";
    u1.gear.tp = STREAKS.uav.cost - 1;
    expect(room.streaks.call("u1", { kind: "uav" })).toBe(false);
    u1.gear.tp = 5000;
    expect(room.streaks.call("u1", { kind: "uav" })).toBe(true);
    advance(1000);
    expect(room.streaks.call("u1", { kind: "uav" })).toBe(false);
    expect(room.streaks.call("u1", { kind: "artillery", x: 99999, z: 0 })).toBe(false);
    expect(room.streaks.call("u1", { kind: "artillery", x: u1.x + 2, z: u1.z })).toBe(false);
    const msgs = rejected(sent);
    expect(msgs[0]).toMatchObject({ code: "streak.noPoints", args: [String(STREAKS.uav.cost)], reason: `Chưa đủ điểm chiến thuật (cần ${STREAKS.uav.cost}).` });
    expect(msgs[1]).toMatchObject({ code: "streak.cooldown", args: [STREAKS.uav.name, expect.stringMatching(/^\d+$/)] });
    expect(msgs[1]!.reason).toBe(`${STREAKS.uav.name}: chờ thêm ${msgs[1]!.args![1]} giây.`);
    expect(msgs[2]).toEqual({ reason: "Toạ độ nằm ngoài bản đồ.", code: "streak.outOfMap" });
    expect(msgs[3]).toMatchObject({ code: "streak.tooClose", args: [String(ARTILLERY.minRange)] });
    room.onDispose();
  });
});

describe("mã lỗi có chuỗi dịch cho client Unity", () => {
  it("mỗi reason có dòng vi+en trong strings.csv hoặc pending/*.csv (khoá server.<code>, hoặc khoá cũ nếu cặp đã có)", () => {
    const unity = resolve(import.meta.dirname, "../../../unity/Localization");
    const files = [resolve(unity, "strings.csv")];
    const pending = resolve(unity, "pending");
    if (existsSync(pending)) for (const f of readdirSync(pending)) if (f.endsWith(".csv")) files.push(resolve(pending, f));
    const byVi = new Map<string, string[]>();
    const keys = new Set<string>();
    for (const f of files) {
      const text = readFileSync(f, "utf8");
      for (const cells of parseCsv(text).slice(1)) {
        byVi.set(cells[1]!, cells);
        keys.add(cells[0]!);
      }
    }
    for (const def of Object.values(REJECTS)) {
      const row = byVi.get(def.reason);
      expect(row, `thiếu dòng cho "${def.reason}"`).toBeDefined();
      expect(row![2]).not.toBe("");
      const placeholders = (t: string) => [...new Set(t.match(/\{\d+\}/g) ?? [])].sort().join(",");
      expect(placeholders(row![2]!)).toBe(placeholders(def.reason));
      // Mã chưa dùng lại khoá cũ thì khoá server.<code> phải có.
      if (!row![0]!.startsWith("server.")) expect(keys.has(`server.${def.code}`)).toBe(false);
      else expect(row![0]).toBe(`server.${def.code}`);
    }
  });
});

/** Đọc CSV có ngoặc kép (ô có thể chứa dấu phẩy, xuống dòng, "" là một dấu nháy). */
function parseCsv(text: string): string[][] {
  const rows: string[][] = [];
  let row: string[] = [];
  let cur = "";
  let q = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i]!;
    if (q) {
      if (c === '"' && text[i + 1] === '"') {
        cur += '"';
        i++;
      } else if (c === '"') q = false;
      else cur += c;
    } else if (c === '"') q = true;
    else if (c === ",") {
      row.push(cur);
      cur = "";
    } else if (c === "\n") {
      row.push(cur);
      rows.push(row);
      row = [];
      cur = "";
    } else cur += c;
  }
  if (cur !== "" || row.length) {
    row.push(cur);
    rows.push(row);
  }
  return rows.filter((r) => r.length >= 3);
}

import { CLASSES, MAX_HP, ROLES, WATER_LEVEL, baseAhead, WEAPON, classOfRole, floorBelow, launcherExtras, insideBox, isSoldierClass, warSquadLeader, type SquadRole } from "@tentides/content";
import { FlagState, Messages, WAR_TICKETS_DEFAULT, type CorrectMessage, type PlayerState, type SpawnOptionsMessage, type SpawnWhy } from "@tentides/protocol";
import type { BattleRoom } from "./BattleRoom.ts";
import { addAmmo, ammoOf, receive, resetKit, weaponIn } from "./kit.ts";
import { awardXp } from "./xp.ts";
import { pickRole, quotaRoles, type TeamPlan } from "./botTeam.ts";

// Chiến trường 50 vs 50: phe Xanh (căn cứ phía tây) đấu phe Đỏ (phía đông). Mỗi phe có số vé quân; mỗi người gục
// mất một vé; phe giữ quá 4/7 cứ điểm thì cứ 3 giây đối phương mất thêm một vé. Đứng trong vùng một cứ điểm mà không
// có địch thì chiếm dần (đông người chiếm nhanh hơn), có cả hai phe thì giằng co. Gục rồi thì chờ vài giây, chọn lớp
// lính và chỗ hồi sinh (căn cứ, cứ điểm phe mình giữ, hay cạnh đội trưởng tổ mình). Đứng cạnh hòm đạn dã chiến (Kho
// Quân Nhu, căn cứ) thì được tiếp đạn. Mỗi phe ba xe tăng ở căn cứ, xe nổ thì một lúc sau có xe mới.
// Hết vé là thua.
// Mặt trận: chỉ ba cờ liền nhau (xếp theo trục căn cứ Xanh → Đỏ) mở; phe nắm hai cờ phía mình và cờ thứ ba không còn
// của địch thì cửa sổ dịch một cờ về phía địch sau vài giây, địch lấy lại thì lùi.

export type Side = "blue" | "red";
export const SIDES: readonly Side[] = ["blue", "red"];
/** Vé quân lúc đầu mỗi phe (mặc định; chủ phòng chỉnh qua `state.warTickets`), thời gian chờ hồi sinh, nhịp trừ vé theo cứ điểm (giây). */
export const WAR_TICKETS = WAR_TICKETS_DEFAULT;
export const RESPAWN_SECONDS = 8;
const BLEED_EVERY = 3;
/** Giữ quá phần này số cứ điểm (4/7) thì đối phương bị trừ vé dần. */
const BLEED_SHARE = 4 / 7;
/** Hòm đạn dã chiến: bán kính đứng cạnh, thời gian chờ giữa hai lần tiếp đạn (giây). */
const SUPPLY_RADIUS = 3.5;
const SUPPLY_COOLDOWN = 15;
/** Chờ quá chừng này giây (sau khi được hồi sinh) mà chưa chọn chỗ thì tự hồi sinh ở căn cứ. */
const AUTO_RESPAWN = 10;
/** Tốc độ chiếm cứ điểm: phần tiến độ mỗi giây cho mỗi người (tối đa 4 người tính). */
const CAPTURE_RATE = 0.045;
const TANKS_PER_SIDE = 3;
const TANK_RESPAWN = 45;
/** Màu băng tay mỗi phe. */
export const SIDE_COLOR: Record<Side, string> = { blue: "#2f6bff", red: "#e0332b" };

/** Điều kiện dịch mặt trận phải giữ liên tục chừng này giây (cũng là thời gian báo trước cờ sắp mở). */
export const FRONT_DELAY = 8;
/** Không hồi sinh cách địch dưới chừng này mét, hay trong tầm nhìn thẳng của địch gần hơn SPAWN_SIGHT. */
export const SPAWN_CLEAR = 40;
const SPAWN_SIGHT = 100;
/** Cạnh đồng đội: không có địch trong chừng này mét (gần mặt trận hơn cờ nên nới hơn SPAWN_CLEAR, vẫn đòi khuất mắt địch). */
export const MATE_CLEAR = 30;
/**
 * Máy (và chỗ mặc định của người chơi) chỉ tự ra cạnh đồng đội khi quanh đó không có địch trong chừng này mét: đo bằng
 * `pace`, ở 30 m thì ~40% lượt ra cạnh đồng đội thấy địch ngay trong 2,2 s. Người chơi vẫn tự chọn được từ MATE_CLEAR.
 */
export const MATE_CALM = 90;
/** Đồng đội vừa trúng đạn địch trong chừng này giây thì coi là đang bị bắn. */
export const UNDER_FIRE = 5;

type Spot = { x: number; y: number; z: number };

/** Số cờ mở cùng lúc. */
export const frontWidth = (n: number) => Math.min(3, n);
/** Vị trí cửa sổ lúc đầu (chính giữa). */
export const frontStart = (n: number) => Math.floor((n - frontWidth(n)) / 2);

/**
 * Mặt trận nên dịch không: `owners` xếp từ căn cứ Xanh sang Đỏ, cửa sổ mở bắt đầu ở `start`. +1 (về phía Đỏ) khi Xanh
 * giữ hết trừ cờ xa nhất và cờ đó không còn của Đỏ; -1 ngược lại. Đòi cờ xa nhất không thuộc địch để dịch xong không
 * thoả ngay điều kiện lùi (nhấp nháy).
 */
export function frontShift(owners: readonly string[], start: number, width: number): -1 | 0 | 1 {
  const end = start + width - 1;
  const held = (side: Side, from: number, to: number) => owners.slice(from, to + 1).every((o) => o === side);
  if (end + 1 < owners.length && held("blue", start, end - 1) && owners[end] !== "red") return 1;
  if (start > 0 && held("red", start + 1, end) && owners[start] !== "blue") return -1;
  return 0;
}

/** Máy hồi sinh theo đợt: hết giờ chờ thì đợi tới đợt kế (mỗi chừng này giây) để cả nhóm ra cùng chỗ, đi cùng nhau. */
const WAVE_EVERY = 4;

/** Người đứng trong vùng cứ điểm (tính chiếm cứ điểm). */
export function inFlag(f: FlagState, p: PlayerState): boolean {
  return Math.hypot(p.x - f.x, p.z - f.z) <= f.r && Math.abs(p.y - f.y) <= 12;
}

/** Có địch của `side` đứng trong vùng cờ. */
function contested(f: FlagState, side: Side): boolean {
  return (side === "blue" ? f.red : f.blue) > 0;
}

/** Máy chống tăng nào mang IGLA: chia đôi theo tên (ổn định qua các lần hồi sinh). */
function botAA(name: string): boolean {
  let h = 0;
  for (const c of name) h = (h * 31 + c.charCodeAt(0)) | 0;
  return (h & 1) === 1;
}

export class War {
  private bleed = 0;
  private tankTimer: Record<Side, number> = { blue: 0, red: 0 };
  /** Người chơi đã tự chọn lớp lính gần nhất (để tự hồi sinh). */
  private lastRole = new Map<string, SquadRole>();
  /** Lần tiếp đạn kế tiếp được phép của từng người (giây theo đồng hồ trận), nhịp dò hòm đạn. */
  private supplyAt = new Map<string, number>();
  private clock = 0;
  private supplyScan = 0;
  /** Giờ chờ hồi sinh còn lại (giây, có phần lẻ); `p.respawn` chỉ ghi số giây làm tròn lên khi đổi (đỡ gửi mỗi nhịp). */
  private left = new Map<string, number>();
  /** Đồng hồ đợt hồi sinh máy của mỗi phe. */
  private wave: Record<Side, number> = { blue: 0, red: 0 };
  /** Id cờ xếp từ căn cứ Xanh sang Đỏ; vị trí cửa sổ mở; hướng đang đếm ngược và giây còn lại. */
  private order: string[] = [];
  private width = 0;
  private front = 0;
  private shiftDir = 0;
  private shiftIn = 0;
  /** Lần trúng đạn địch gần nhất của mỗi người (giây theo đồng hồ trận). */
  private hurtAt = new Map<string, number>();
  /** Đếm ngược tới lần gửi danh sách chỗ hồi sinh kế tiếp. */
  private optionsIn = 0;

  constructor(private readonly room: BattleRoom) {}

  /** Phe người chơi đang ở (người chưa chọn thì chia đều). */
  private sideCounts(): Record<Side, number> {
    const c = { blue: 0, red: 0 };
    for (const p of this.room.state.players.values()) if (!p.bot && (p.team === "blue" || p.team === "red")) c[p.team]++;
    return c;
  }

  /** Ở sảnh: người chơi chọn phe (hay tự chia khi vào phòng). */
  pickSide(id: string, side: Side) {
    const p = this.room.state.players.get(id);
    if (!p) return;
    p.team = side;
    p.color = SIDE_COLOR[side];
  }

  /** Người mới vào: cho vào phe ít người hơn. */
  assign(id: string) {
    const p = this.room.state.players.get(id);
    if (!p || p.team === "blue" || p.team === "red") return;
    const c = this.sideCounts();
    this.pickSide(id, c.blue <= c.red ? "blue" : "red");
  }

  /** Bắt đầu trận: chia phe, thêm máy cho đủ mỗi phe `perSide` người, dựng cứ điểm, vé quân, xe tăng. */
  start(perSide: number) {
    const s = this.room.state;
    const humans = [...s.players.entries()].filter(([, p]) => !p.bot);
    for (const [id] of humans) this.assign(id);
    const c = this.sideCounts();
    // Tắt xe cơ giới: không có máy lái tăng, không đặt xe.
    const tanks = s.settings.vehiclesEnabled ? TANKS_PER_SIDE : 0;
    // Vai trò theo hạn mức (botTeam.ts); `tanks` chỗ đầu là lái tăng nên chừa ra.
    const roles = [...Array<SquadRole>(tanks).fill("rifle"), ...quotaRoles(Math.max(1, perSide - tanks), tanks)];
    this.room.bots.buildWar(Math.max(0, perSide - c.blue), Math.max(0, perSide - c.red), roles, tanks);
    for (const p of s.players.values()) {
      if (p.team !== "blue" && p.team !== "red") continue;
      p.color = SIDE_COLOR[p.team];
    }
    s.flags.clear();
    for (const f of this.room.map.flags ?? []) {
      const fs = new FlagState();
      fs.name = f.name;
      fs.x = f.x;
      fs.y = f.y;
      fs.z = f.z;
      fs.r = f.r;
      s.flags.set(f.id, fs);
    }
    const from = this.base("blue");
    const to = this.base("red");
    const along = (id: string) => (s.flags.get(id)!.x - from.x) * (to.x - from.x) + (s.flags.get(id)!.z - from.z) * (to.z - from.z);
    const cfg = this.room.map.war?.front;
    if (cfg) {
      // `order` ghi theo chiều Xanh → Đỏ; căn cứ bị đổi chỗ (công cụ đo đối chứng) thì lật lại.
      const flip = from.x > to.x;
      this.order = flip ? [...cfg.order].reverse() : [...cfg.order];
      this.width = cfg.width;
      this.front = flip ? cfg.order.length - cfg.width - cfg.start : cfg.start;
    } else {
      this.order = [...s.flags.keys()].sort((a, b) => along(a) - along(b));
      this.width = frontWidth(this.order.length);
      this.front = frontStart(this.order.length);
    }
    this.shiftDir = 0;
    this.applyFront();
    s.ticketsBlue = s.settings.warTickets || WAR_TICKETS;
    s.ticketsRed = s.settings.warTickets || WAR_TICKETS;
    this.bleed = 0;
    this.clock = 0;
    this.hurtAt.clear();
    this.supplyAt.clear();
    this.left.clear();
    this.wave = { blue: 0, red: 0 };
    this.tankTimer = { blue: 0, red: 0 };
    // Vùng an toàn không dùng: phủ cả bản đồ.
    s.zone.x = s.zone.nx = 0;
    s.zone.z = s.zone.nz = 0;
    s.zone.r = s.zone.nr = 2000;
    s.zone.dps = 0;
    // Xe tăng đậu ở căn cứ; máy lái tăng ngồi sẵn.
    for (const side of SIDES) for (let k = 0; k < tanks; k++) this.spawnTank(side);
    // Xe trinh sát ở căn cứ, thuyền tuần tra neo ngoài bờ biển.
    this.room.vehicles.fleet.setup();
    for (const [id, p] of s.players) {
      p.respawn = 0;
      this.place(id, p, "hq");
      // Người chơi: lớp đã chọn lần trước, không thì lớp chọn ở sảnh.
      const picked = isSoldierClass(p.gear.cls) ? CLASSES[p.gear.cls].role : "rifle";
      this.equip(p, (p.bot ? (p.role as SquadRole) : this.lastRole.get(id)) || picked);
    }
    this.seatTankers();
  }

  /** Khoá / mở cờ theo cửa sổ mặt trận; cờ ngoài cửa sổ thuộc phe ở phía đó. */
  private applyFront() {
    const width = this.width;
    this.order.forEach((id, i) => {
      const f = this.room.state.flags.get(id)!;
      f.opensIn = 0;
      f.open = i >= this.front && i < this.front + width;
      if (f.open) return;
      f.owner = i < this.front ? "blue" : "red";
      f.progress = i < this.front ? 1 : -1;
      f.blue = f.red = 0;
    });
  }

  /** Đếm ngược rồi dịch mặt trận (điều kiện mất giữa chừng thì huỷ). */
  private tickFront(dt: number) {
    const flags = this.order.map((id) => this.room.state.flags.get(id)!);
    const width = this.width;
    const dir = frontShift(flags.map((f) => f.owner), this.front, width);
    if (dir !== this.shiftDir) {
      this.shiftDir = dir;
      this.shiftIn = FRONT_DELAY;
      for (const f of flags) f.opensIn = 0;
    }
    if (!dir) return;
    this.shiftIn -= dt;
    if (this.shiftIn <= 0) {
      this.front += dir;
      this.shiftDir = 0;
      this.applyFront();
      return;
    }
    const next = flags[dir > 0 ? this.front + width : this.front - 1]!;
    const left = Math.ceil(this.shiftIn);
    if (next.opensIn !== left) next.opensIn = left;
  }

  /**
   * Việc của phe trên cửa sổ mặt trận: `attack` = cờ giữa khi chưa giữ (cả hai phe cùng dồn vào đó mà giằng co), giữ rồi
   * thì cờ còn thiếu kể từ phía nhà; `guard` = cờ giữa đang giữ; `rear` = cờ phía nhà chưa giữ (cần nó mới dịch được).
   */
  plan(side: Side): TeamPlan {
    const ids = this.order.slice(this.front, this.front + this.width);
    if (side === "red") ids.reverse();
    if (!ids.length) return { attack: "", guard: "", rear: "" };
    const owns = (id: string) => this.room.state.flags.get(id)?.owner === side;
    const mid = ids[Math.floor(ids.length / 2)]!;
    const attack = !owns(mid) ? mid : (ids.find((id) => !owns(id)) ?? ids[ids.length - 1]!);
    return { attack, guard: owns(mid) ? mid : "", rear: !owns(ids[0]!) && ids[0] !== attack ? ids[0]! : "" };
  }

  /**
   * Chỗ hồi sinh: quanh một cứ điểm phe mình giữ và không bị tranh, hay trước căn cứ (phía trận địa); tránh chỗ gần
   * hay trong tầm nhìn của địch. Cứ điểm không còn chỗ an toàn thì về căn cứ.
   */
  private spawnPoint(side: Side, at: string): { x: number; z: number } {
    const flag = at !== "hq" ? this.room.state.flags.get(at) : undefined;
    if (flag && flag.owner === side && !contested(flag, side)) {
      const pt = this.pickSpot(side, flag.x, flag.z, flag.r * 0.4, flag.r + 6, false);
      if (pt) return pt;
    }
    const front = baseAhead(this.base(side), this.room.map.war?.ahead?.[side] ?? 38);
    return this.pickSpot(side, front.x, front.z, 2, 16, true) ?? { x: front.x, z: front.z };
  }

  /** Điểm đứng được trong vành (r0, r1) quanh (cx, cz) và an toàn; `fallback`: không có thì lấy điểm đỡ lộ nhất. */
  private pickSpot(side: Side, cx: number, cz: number, r0: number, r1: number, fallback: boolean): { x: number; z: number } | null {
    const map = this.room.map;
    let best: { x: number; z: number } | null = null;
    let bestScore = -1;
    for (let tries = 0; tries < 30; tries++) {
      const a = Math.random() * Math.PI * 2;
      const r = r0 + Math.random() * (r1 - r0);
      const x = cx + Math.cos(a) * r;
      const z = cz + Math.sin(a) * r;
      const h = map.world.heightAt(x, z);
      if (h < WATER_LEVEL + 0.8 || insideBox(map.index, x, h + 1, z, 0.5)) continue;
      const score = this.clearance(side, x, h, z);
      if (score === Infinity) return { x, z };
      if (score > bestScore) {
        bestScore = score;
        best = { x, z };
      }
    }
    return fallback ? best : null;
  }

  /** Infinity nếu chỗ này an toàn để hồi sinh; không thì càng lớn càng đỡ (khoảng cách tới địch gần, hay bị nhìn thấy). */
  private clearance(side: Side, x: number, y: number, z: number, clear = SPAWN_CLEAR): number {
    const sight: PlayerState[] = [];
    let near = Infinity;
    for (const q of this.room.state.players.values()) {
      if (!q.alive || q.team === side) continue;
      const d = Math.hypot(q.x - x, q.z - z);
      if (d < clear) near = Math.min(near, d);
      else if (d < SPAWN_SIGHT) sight.push(q);
    }
    if (near < clear) return near;
    return sight.some((q) => this.room.bots.visible([q.x, q.y + 1.5, q.z], x, y + 1.2, z)) ? clear : Infinity;
  }

  /** Đội trưởng tổ của người này (cùng phe, còn sống, không phải chính mình), hay undefined. */
  leaderOf(id: string): PlayerState | undefined {
    const s = this.room.state;
    const p = s.players.get(id);
    const lid = warSquadLeader(s.players.entries(), id);
    const leader = lid && lid !== id ? s.players.get(lid) : undefined;
    return p && leader && leader.alive && leader.team === p.team ? leader : undefined;
  }

  /** Người này vừa trúng đạn địch (BattleRoom.damage gọi). */
  noteHurt(id: string) {
    this.hurtAt.set(id, this.clock);
  }

  /** Đồng đội cùng tổ còn sống. Người chơi: tổ như HUD (`warSquadLeader`); máy: tổ của botTeam. */
  private squadMates(id: string): [string, PlayerState][] {
    const s = this.room.state;
    const p = s.players.get(id);
    if (!p) return [];
    let ids: readonly string[];
    if (p.bot) ids = this.room.bots.team.kin(id);
    else {
      const lead = warSquadLeader(s.players.entries(), id);
      ids = [...s.players.keys()].filter((m) => m !== id && warSquadLeader(s.players.entries(), m) === lead);
    }
    const out: [string, PlayerState][] = [];
    for (const m of ids) {
      const q = s.players.get(m);
      if (m !== id && q && q.alive && q.team === p.team) out.push([m, q]);
    }
    return out;
  }

  /**
   * Chỗ hồi sinh cạnh một đồng đội: cùng tầng (trên sàn nhà, mặt cầu…), không kẹt tường, không dưới nước, không có địch
   * trong MATE_CLEAR m hay nhìn thấy, và người đó không đang bị bắn. Không được thì trả lý do.
   */
  private beside(side: Side, mateId: string, mate: PlayerState, clear = MATE_CLEAR): Spot | SpawnWhy {
    if (this.clock - (this.hurtAt.get(mateId) ?? -Infinity) < UNDER_FIRE) return "fire";
    const map = this.room.map;
    let why: SpawnWhy = "blocked";
    for (let tries = 0; tries < 24; tries++) {
      const a = Math.random() * Math.PI * 2;
      const r = (mate.vehicle ? 4.5 : 1.8) + Math.random() * 3;
      const x = mate.x + Math.cos(a) * r;
      const z = mate.z + Math.sin(a) * r;
      const y = floorBelow(map, x, mate.y + 1.2, z);
      if (Math.abs(y - mate.y) > 1.5 || y < WATER_LEVEL + 0.3 || insideBox(map.index, x, y + 1, z, 0.4)) continue;
      if (this.clearance(side, x, y, z, clear) === Infinity) return { x, y, z };
      why = "enemy";
    }
    return why;
  }

  /** Mặt trận của phe: cờ đang cần đánh, không có thì căn cứ địch. */
  private goal(side: Side): { x: number; z: number } {
    return this.room.state.flags.get(this.plan(side).attack) ?? this.base(side === "blue" ? "red" : "blue");
  }

  /** Đồng đội an toàn gần mặt trận nhất; không ai được thì `why` của người gần mặt trận nhất. */
  private bestMate(id: string, side: Side, clear = MATE_CLEAR): { spot: Spot | null; name: string; why: SpawnWhy | "" } {
    const goal = this.goal(side);
    const far = (q: PlayerState) => Math.hypot(q.x - goal.x, q.z - goal.z);
    let why: SpawnWhy | "" = "";
    for (const [mid, q] of this.squadMates(id).sort((a, b) => far(a[1]) - far(b[1]))) {
      const spot = this.beside(side, mid, q, clear);
      if (typeof spot !== "string") return { spot, name: q.name, why: "" };
      why ||= spot;
    }
    return { spot: null, name: "", why: why || "none" };
  }

  /** Đứng ở cứ điểm `f`: chỗ cụ thể, hay lý do đang đóng. */
  private atFlag(side: Side, f: FlagState): Spot | SpawnWhy {
    if (contested(f, side)) return "contested";
    if (f.owner !== side) return "owner";
    const pt = this.pickSpot(side, f.x, f.z, f.r * 0.4, f.r + 6, false);
    return pt ? { x: pt.x, y: this.room.map.world.heightAt(pt.x, pt.z), z: pt.z } : "enemy";
  }

  /** Danh sách chỗ hồi sinh của người này và chỗ chọn được gần mặt trận nhất. */
  spawnOptions(id: string): SpawnOptionsMessage {
    const side = this.room.state.players.get(id)!.team as Side;
    const goal = this.goal(side);
    const hq = baseAhead(this.base(side), this.room.map.war?.ahead?.[side] ?? 38);
    const options: SpawnOptionsMessage["options"] = [];
    let pick = "hq";
    let best = Math.hypot(hq.x - goal.x, hq.z - goal.z);
    const consider = (at: string, pt: { x: number; z: number }) => {
      const d = Math.hypot(pt.x - goal.x, pt.z - goal.z);
      if (d < best) [pick, best] = [at, d];
    };
    options.push({ at: "hq", why: "" });
    const mate = this.bestMate(id, side);
    options.push({ at: "mate", why: mate.why, ...(mate.name ? { name: mate.name } : {}) });
    const calm = mate.spot && this.bestMate(id, side, MATE_CALM).spot;
    if (calm) consider("mate", calm);
    for (const [fid, f] of this.room.state.flags) {
      if (f.owner !== side && !f.open) continue;
      const spot = this.atFlag(side, f);
      options.push({ at: fid, why: typeof spot === "string" ? spot : "" });
      if (typeof spot !== "string") consider(fid, f);
    }
    return { pick, options };
  }

  private sendOptions(id: string) {
    this.room.clientOf(id)?.send(Messages.spawnOptions, this.spawnOptions(id) satisfies SpawnOptionsMessage);
  }

  private place(id: string, p: PlayerState, at: string, spot?: Spot | null) {
    const side = p.team as Side;
    const pt = spot ?? this.spawnPoint(side, at);
    p.x = pt.x;
    p.z = pt.z;
    p.y = (spot ? spot.y : this.room.map.world.heightAt(pt.x, pt.z)) + 0.05;
    p.rotY = this.base(side).face;
    this.room.clientOf(id)?.send(Messages.correct, { x: p.x, y: p.y, z: p.z } satisfies CorrectMessage);
  }

  /**
   * Đồ theo lớp lính: súng chính, ống ngắm, súng lục, giáp mũ cấp 2, lựu đạn, băng gạc (tiền giữ nguyên), khí tài của
   * lớp (súng trường → Đột Kích, bắn tỉa → Bắn Tỉa, súng máy → Quân Nhu, chống tăng, lái tăng → Kỹ Thuật).
   */
  equip(p: PlayerState, role: SquadRole) {
    const money = p.kit.money;
    const outfit = p.kit.outfit;
    resetKit(p.kit, money);
    this.room.wounding.reset(p);
    p.kit.outfit = role === "sniper" ? "ghillie" : outfit === "ghillie" ? "woodland" : outfit;
    const spec = ROLES[role];
    const gun = spec.guns[Math.floor(Math.random() * spec.guns.length)]!;
    const def = WEAPON.get(gun)!;
    receive(p.kit, gun, []);
    addAmmo(p.kit, def.ammo, def.mag * (def.class === "lmg" ? 2 : 4));
    // SKS mang ống 4x, Kar98k / AWM ống 8x.
    if (spec.sight) receive(p.kit, `sight:${gun === "sks" ? "x4" : spec.sight}`, []);
    // Bản đồ có khu mất điện được: máy mang sẵn đèn.
    if (p.bot && this.room.map.war?.power) receive(p.kit, "att:flashlight", []);
    receive(p.kit, "p92", []);
    addAmmo(p.kit, "9mm", 30);
    receive(p.kit, "armor:2", []);
    receive(p.kit, "helmet:2", []);
    // Kỹ Thuật chọn IGLA phòng không thì mang IGLA thay RPG-7.
    // Máy chống tăng: cứ hai máy thì một máy mang IGLA (phòng không), để trực thăng địch có đối thủ.
    const aa = p.bot ? role === "antitank" && botAA(p.name) : p.gear.aa;
    for (const extra of launcherExtras(spec.extras, aa && classOfRole(role) === "engineer")) receive(p.kit, extra, []);
    // Máy (trừ bắn tỉa) mang thêm một quả lựu đạn để ném vào địch nấp sau tường, trong nhà.
    if (p.bot && role !== "sniper") receive(p.kit, "frag", []);
    // Máy Đột Kích mang một quả khói: tổ trưởng ném che trước khi tổ băng qua bãi trống.
    if (p.bot && role === "rifle") receive(p.kit, "smoke", []);
    p.kit.active = "primary1";
    p.role = role;
    this.room.gadgets.equip(p, classOfRole(role));
    p.hp = MAX_HP;
    p.maxHp = MAX_HP;
    p.alive = true;
    p.crouching = p.prone = p.aiming = false;
    p.vehicle = "";
  }

  /** Gục: mất một vé, chờ hồi sinh. */
  onDeath(id: string) {
    const s = this.room.state;
    const p = s.players.get(id);
    if (!p) return;
    if (p.team === "blue") s.ticketsBlue = Math.max(0, s.ticketsBlue - 1);
    else if (p.team === "red") s.ticketsRed = Math.max(0, s.ticketsRed - 1);
    p.respawn = RESPAWN_SECONDS;
    this.left.delete(id);
    this.room.bots.forget(id);
  }

  /** Người chơi xin chỗ và lớp lính để hồi sinh (khi đã hết giờ chờ); chỗ không an toàn thì từ chối, vẫn chờ. */
  respawn(id: string, at: string, role: SquadRole) {
    const s = this.room.state;
    const p = s.players.get(id);
    if (!p || p.alive || p.respawn > 0 || s.phase !== "battle" && s.phase !== "prep") return;
    if (p.team !== "blue" && p.team !== "red") return;
    this.lastRole.set(id, role);
    let spot: Spot | SpawnWhy | null = null;
    if (at === "mate") {
      const m = this.bestMate(id, p.team);
      spot = m.spot ?? (m.why || "none");
    } else if (at === "lead") {
      const lid = warSquadLeader(s.players.entries(), id);
      const leader = this.leaderOf(id);
      spot = leader ? this.beside(p.team, lid, leader) : "none";
    } else {
      const flag = s.flags.get(at);
      if (flag) spot = this.atFlag(p.team, flag);
    }
    // Từ chối: báo lại ngay lý do để màn hồi sinh làm mờ chỗ đó.
    if (typeof spot === "string") return this.sendOptions(id);
    p.respawn = 0;
    this.equip(p, role);
    this.place(id, p, "hq", spot);
    // Lớp lái tăng: có xe trống ở căn cứ thì ngồi luôn.
    if (role === "tanker") this.seatIn(id, p);
    this.room.updateAliveCount();
  }

  /** Máy dùng cùng luật: đồng đội cùng tổ an toàn mà gần mặt trận hơn chỗ của đợt (`at`) thì ra cạnh đồng đội. */
  private botMate(id: string, side: Side, at: string): Spot | null {
    const { spot } = this.bestMate(id, side, MATE_CALM);
    if (!spot) return null;
    const goal = this.goal(side);
    const wave = this.room.state.flags.get(at) ?? baseAhead(this.base(side), this.room.map.war?.ahead?.[side] ?? 38);
    return Math.hypot(spot.x - goal.x, spot.z - goal.z) < Math.hypot(wave.x - goal.x, wave.z - goal.z) ? spot : null;
  }

  /** Chỗ hồi sinh cho đợt máy: cứ điểm phe mình yên ổn gần cờ đang mở cần đánh / cứu nhất, không thì căn cứ. */
  private frontSpawn(side: Side): string {
    const flags = [...this.room.state.flags.entries()];
    const enemies = [...this.room.state.players.values()].filter((q) => q.alive && q.team !== side);
    const owned = flags.filter(([, f]) => f.owner === side && !contested(f, side) && !enemies.some((q) => Math.hypot(q.x - f.x, q.z - f.z) < SPAWN_CLEAR + f.r));
    if (!owned.length || Math.random() < 0.1) return "hq";
    const open = flags.filter(([, f]) => f.open);
    const attack = this.plan(side).attack;
    const need = open.filter(([id, f]) => id === attack || contested(f, side));
    const targets = need.length ? need : open;
    const far = ([, f]: (typeof flags)[number]) => Math.min(...targets.map(([, t]) => Math.hypot(t.x - f.x, t.z - f.z)));
    owned.sort((a, b) => far(a) - far(b));
    // Thỉnh thoảng dùng cờ gần nhì để không dồn cả phe vào một cửa.
    return owned[Math.random() < 0.7 ? 0 : Math.min(1, owned.length - 1)]![0];
  }

  /** Vai trò cho máy phe `side` sắp hồi sinh: theo hạn mức trên số đang sống (lái tăng giữ nguyên vai). */
  private botRole(side: Side, cur: string): SquadRole {
    if (cur === "tanker") return "tanker";
    const s = this.room.state;
    const count: Record<string, number> = {};
    for (const q of s.players.values()) if (q.alive && q.team === side) count[q.role] = (count[q.role] ?? 0) + 1;
    let enemyTanks = 0;
    for (const v of s.vehicles.values()) if (v.kind === "tank" && v.hp > 0 && v.team && v.team !== side) enemyTanks++;
    return pickRole(count, enemyTanks);
  }

  /** Đứng cạnh hòm đạn dã chiến: nạp lại đạn dự trữ cho súng chính (tối đa vài băng), mỗi người cách nhau ít giây. */
  private resupply() {
    const supplies = this.room.map.supplies ?? [];
    if (!supplies.length) return;
    for (const [id, p] of this.room.state.players) {
      if (!p.alive || p.vehicle || (this.supplyAt.get(id) ?? 0) > this.clock) continue;
      if (!supplies.some((c) => Math.hypot(c.x - p.x, c.z - p.z) < SUPPLY_RADIUS && Math.abs(c.y - p.y) < 3)) continue;
      let gave = false;
      for (const slot of ["primary1", "primary2"] as const) {
        const def = weaponIn(p.kit, slot);
        if (!def) continue;
        const want = def.mag * (def.class === "lmg" ? 2 : 4);
        const have = ammoOf(p.kit, def.ammo);
        if (have >= want) continue;
        addAmmo(p.kit, def.ammo, want - have);
        gave = true;
      }
      if (gave) this.supplyAt.set(id, this.clock + SUPPLY_COOLDOWN);
    }
  }

  /** Căn cứ của phe trên bản đồ đang chơi. */
  base(side: Side) {
    return this.room.map.war?.bases[side] ?? { x: side === "blue" ? -262 : 262, z: 0, face: side === "blue" ? Math.PI / 2 : -Math.PI / 2 };
  }

  private spawnTank(side: Side) {
    const base = this.base(side);
    const near = baseAhead(base, 44);
    const far = baseAhead(base, 60);
    const spot = this.room.vehicles.findSpot(near.x, near.z, 0, 22, Math.random) ?? this.room.vehicles.findSpot(far.x, far.z, 0, 40, Math.random);
    if (!spot) return;
    this.room.vehicles.spawn(spot.x, spot.z, base.face, side);
  }

  /** Người lái tăng (máy) đang ở căn cứ mà có xe trống thì lên xe. */
  private seatTankers() {
    for (const [id, p] of this.room.state.players) if (p.bot && p.alive && p.role === "tanker" && !p.vehicle) this.seatIn(id, p);
  }

  private seatIn(id: string, p: PlayerState) {
    for (const [vid, v] of this.room.state.vehicles) {
      if (v.hp <= 0 || v.driver || v.team !== p.team || v.kind !== "tank") continue;
      if (Math.hypot(v.x - p.x, v.z - p.z) > 90) continue;
      this.room.vehicles.board(id, vid);
      return;
    }
  }

  /** Chiếm xong cứ điểm: ai phe mình còn sống đứng trong vùng đều được XP chiếm cứ điểm. */
  private creditCapture(f: FlagState, side: Side) {
    for (const [id, p] of this.room.state.players) {
      if (!p.alive || p.team !== side || !inFlag(f, p)) continue;
      awardXp(id, "capture");
      this.room.stats.noteCapture(id);
    }
  }

  tick(dt: number) {
    const s = this.room.state;
    if (s.phase !== "battle" && s.phase !== "prep") return;
    // Hồi sinh: máy tự hồi sinh ở tiền tuyến theo đợt (cả đợt cùng một chỗ); người chơi chọn, chờ lâu quá thì tự về căn cứ.
    const waveAt: Partial<Record<Side, string>> = {};
    for (const side of SIDES) {
      this.wave[side] -= dt;
      if (this.wave[side] > 0) continue;
      this.wave[side] += WAVE_EVERY;
      waveAt[side] = this.frontSpawn(side);
    }
    this.optionsIn -= dt;
    const tellOptions = this.optionsIn <= 0;
    if (tellOptions) this.optionsIn = 1;
    for (const [id, p] of s.players) {
      if (p.alive) continue;
      if (p.team !== "blue" && p.team !== "red") continue;
      if (tellOptions && !p.bot) this.sendOptions(id);
      // Ai khác ghi `p.respawn` (thử nghiệm, đổi chế độ) thì lấy theo giá trị đó.
      let left = this.left.get(id);
      if (left === undefined || Math.ceil(left) !== p.respawn) left = p.respawn;
      left -= dt;
      if (!p.bot && left <= 0) left = Math.max(-AUTO_RESPAWN - 1, left);
      this.left.set(id, left);
      if (p.respawn !== Math.ceil(left)) p.respawn = Math.ceil(left);
      if (left > 0) continue;
      if (p.bot) {
        const at = waveAt[p.team];
        if (at === undefined) continue;
        const role = this.botRole(p.team, p.role);
        const mate = role === "tanker" ? null : this.botMate(id, p.team, at);
        this.equip(p, role);
        this.place(id, p, role === "tanker" ? "hq" : at, mate);
        if (role === "tanker") this.seatIn(id, p);
        p.respawn = 0;
        this.left.delete(id);
        this.room.updateAliveCount();
      } else if (left < -AUTO_RESPAWN) {
        p.respawn = 0;
        this.left.delete(id);
        const role = this.lastRole.get(id) ?? "rifle";
        this.respawn(id, this.spawnOptions(id).pick, role);
        // Chỗ vừa chọn đóng ngay lúc đó: về căn cứ.
        if (!p.alive) this.respawn(id, "hq", role);
      }
    }
    if (s.phase !== "battle") return;
    // Chiếm cứ điểm.
    for (const f of s.flags.values()) {
      if (!f.open) continue;
      let blue = 0;
      let red = 0;
      for (const p of s.players.values()) {
        if (!p.alive) continue;
        if (!inFlag(f, p)) continue;
        if (p.team === "blue") blue++;
        else if (p.team === "red") red++;
      }
      f.blue = Math.min(255, blue);
      f.red = Math.min(255, red);
      if (blue && red) continue;
      const push = (Math.min(4, blue) - Math.min(4, red)) * CAPTURE_RATE * dt;
      if (!push) continue;
      const before = f.progress;
      f.progress = Math.max(-1, Math.min(1, f.progress + push));
      // Qua mốc 0 là mất cứ điểm (thành trung lập); chạm ±1 là chiếm xong.
      if (f.owner === "blue" && f.progress < 0 && before >= 0) f.owner = "";
      if (f.owner === "red" && f.progress > 0 && before <= 0) f.owner = "";
      if (f.progress >= 1 && f.owner !== "blue") {
        f.owner = "blue";
        this.room.broadcastFlag(f.name, "blue");
        this.creditCapture(f, "blue");
      }
      if (f.progress <= -1 && f.owner !== "red") {
        f.owner = "red";
        this.room.broadcastFlag(f.name, "red");
        this.creditCapture(f, "red");
      }
    }
    this.tickFront(dt);
    // Phe giữ quá 4/7 cứ điểm: cứ 3 giây đối phương mất một vé.
    this.bleed += dt;
    if (this.bleed >= BLEED_EVERY) {
      this.bleed -= BLEED_EVERY;
      const drain = bleedOf(s.flags.values());
      s.ticketsRed = Math.max(0, s.ticketsRed - drain.red);
      s.ticketsBlue = Math.max(0, s.ticketsBlue - drain.blue);
    }
    this.clock += dt;
    this.supplyScan -= dt;
    if (this.supplyScan <= 0) {
      this.supplyScan = 1;
      this.resupply();
    }
    // Xe tăng: thiếu xe thì một lúc sau có xe mới ở căn cứ (dọn bớt xác xe).
    for (const side of s.settings.vehiclesEnabled ? SIDES : []) {
      const alive = [...s.vehicles.values()].filter((v) => v.kind === "tank" && v.team === side && v.hp > 0).length;
      if (alive >= TANKS_PER_SIDE) {
        this.tankTimer[side] = 0;
        continue;
      }
      this.tankTimer[side] += dt;
      if (this.tankTimer[side] < TANK_RESPAWN) continue;
      this.tankTimer[side] = 0;
      // Xác xe cũ cháy một lúc rồi tự được dọn (vehicles.ts).
      this.spawnTank(side);
      this.seatTankers();
    }
    // Hết vé: thua.
    if (s.ticketsBlue <= 0 || s.ticketsRed <= 0) this.room.endWar(s.ticketsBlue > 0 ? "blue" : "red");
  }
}

/** Số vé mỗi phe bị trừ trong một nhịp trừ vé: phe giữ quá 4/7 số cứ điểm làm đối phương mất một vé. */
export function bleedOf(flags: Iterable<{ owner: string }>): { blue: number; red: number } {
  let blue = 0;
  let red = 0;
  let total = 0;
  for (const f of flags) {
    total++;
    if (f.owner === "blue") blue++;
    else if (f.owner === "red") red++;
  }
  return { red: total && blue > total * BLEED_SHARE ? 1 : 0, blue: total && red > total * BLEED_SHARE ? 1 : 0 };
}

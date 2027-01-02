import {
  WOUND,
  canSprint,
  canTwoHand,
  woundSpeed,
  woundSway, ADRENALINE, FRAG, HELI, WAR_JET, M203, MAX_HP, ROLES, vehicleSpec, SMOKE_CLEAR, SMOKE_SIGHT, SQUAD_ROLES, START_MONEY, TANK, WATER_LEVEL, WEAPON, deckTop, flightTime, insideBox, isEmplacement, POWER, raycastBoxes, raycastTrunks, type SquadRole } from "@tentides/content";
import type { PlayerState } from "@tentides/protocol";
import type { BattleRoom } from "./BattleRoom.ts";
import { addAmmo, ammoOf, isGunSlot, magOf, receive, resetKit, weaponIn } from "./kit.ts";
import { hurtBits, unstanched } from "./wounds.ts";
import { NavGrid, type NavPoint } from "./nav.ts";
import { coverNear, coverSpot, lookOut, mgSpot, overwatch, type TacticsHost } from "./tactics.ts";
import { HeliPilots } from "./heliPilot.ts";
import { JetPilots } from "./jetPilot.ts";
import { DangerMap, Openness } from "./danger.ts";
import { BotTeam, type TeamOrder } from "./botTeam.ts";
import { FLANK_WAIT, GAP, charging, inContact, openGap, stepTurn, type SquadState } from "./squadTactics.ts";
import { SENSE, estimateSource, gauss, hearsSteps, inCone, mateWithin, newReflex, phaseOf, reactDelay, startle, stealthOf, stepReflex, surpriseDelay, zeroFactor, ZERO, type Phase, type Reflex } from "./botSenses.ts";

// Máy (bot) cho Battleground: đi lang thang trong vùng an toàn (hay đi theo đội hình của đội trưởng ở chế độ Đồng đội),
// tránh tường và nước, thấy ai trong tầm nhìn (không bị tường, đồi che) thì quay lại bắn từng loạt, trúng hay trật tuỳ
// khoảng cách; bị bắn thì quay sang kẻ bắn mình. Bắn qua đúng hàm `fire` của người chơi nên cũng bị kiểm tra đạn, tốc độ
// bắn, tường chắn như ai. Công bằng: máy chỉ nhìn thấy trong hình nón phía trước (sát bên thì nghe tiếng chân), người
// ngồi xổm, nằm sấp, mặc ghillie thì khó thấy hơn; chỉ bắn khi đang thật sự thấy mục tiêu; mất dấu thì đi tới chỗ thấy
// lần cuối chứ không bám theo vị trí thật; nghe tiếng súng hay bị bắn trúng thì chỉ biết hướng đại khái để đi dò.
// Chế độ Đồng đội: mỗi máy có vai trò (tay súng trường, bắn tỉa nằm bắn từ xa, súng máy, lái xe tăng), không bắn người
// cùng đội, nghe lệnh người dẫn đội (theo sau, giữ chỗ, tới điểm).
// Chạy nhẹ với 50 máy: mỗi máy nhìn quanh lệch nhịp nhau, chỉ dò tia tới vài người gần nhất trong tầm, độ cao địa hình
// lấy từ lưới tính sẵn.
// Đi lại theo lưới dẫn đường (nav.ts, tìm đường A*): vòng qua nhà, tường, sông thay vì đi thẳng rồi kẹt; đứng mãi
// không nhích thì tìm đường lại, vẫn kẹt thì lùi ra chỗ trống gần đó. Chiến thuật theo lớp lính (tactics.ts): bắn tỉa
// tìm chỗ cao xa nhìn thẳng vào cứ điểm rồi nằm rình, bắn vài phát thì đổi chỗ; súng máy xả áp chế vào chỗ địch vừa
// nấp; tay súng ném lựu đạn vào địch nấp sau tường, trong nhà; phe giữ cứ điểm vào nhà, nấp sau tường thấp, phục kích
// chờ địch tới gần mới nổ súng; máu thấp thì ném khói rút lui. Đứng canh thì nhìn ra khoảng trống phía địch tới.

const NAMES = [
  "Hải Âu", "Cá Mập", "Kền Kền", "Rắn Hổ", "Bão Cát", "Sói Xám", "Đại Bàng", "Chim Cắt", "Báo Đốm", "Gấu Nâu", "Cú Mèo", "Mãng Xà",
  "Hổ Mang", "Linh Miêu", "Diều Hâu", "Bọ Cạp", "Cá Sấu", "Tê Giác", "Sư Tử", "Báo Săn", "Quạ Đen", "Ó Biển", "Nhím", "Chồn",
  "Sấm Sét", "Lốc Xoáy", "Mũi Tên", "Thép", "Đá Tảng", "Bóng Đêm",
];
const LOADOUTS = ["m416", "akm", "scar", "ump45", "vector", "sks", "s686", "s1897", "dp28", "m416", "akm"];
/** Tầm nhìn (m) theo vai trò; lái tăng nhìn từ tháp pháo, xa hơn. */
const SIGHT: Record<string, number> = { "": 75, leader: 85, rifle: 85, support: 85, sniper: 150, tanker: 160 };
/** Tầm máy dùng IGLA khoá trực thăng (m), ngắn hơn tầm tối đa của người chơi. */
const BOT_AA_RANGE = 260;
/** Đội hình mũi tên sau lưng đội trưởng: (ngang, dọc) theo hướng đội trưởng nhìn, dương là bên phải / phía trước. */
const SLOTS: readonly [number, number][] = [
  [-4, -4],
  [4, -4],
  [-8, -8],
  [8, -8],
  [0, -10],
  [-12, -12],
];
/** Xe tăng đi sau đội hình một đoạn. */
const TANK_SLOT: [number, number] = [0, -18];
/**
 * Tầm đánh ưa thích (m) theo loại súng: trong tầm thì giữ chỗ nấp mà bắn, gần quá thì lùi, xa quá thì áp sát qua chỗ
 * nấp (thay cho né ngang giữa bãi trống).
 */
const PREF_RANGE: Record<string, [number, number]> = { smg: [8, 30], shotgun: [0, 15], ar: [20, 60], lmg: [40, 90], dmr: [60, 140], sniper: [90, 250], pistol: [0, 20] };
/** Hệ số chi phí đường đi theo nguy hiểm (`1 + k·nguy hiểm`, nguy hiểm tính tối đa 2): đi vòng chỗ đồng đội vừa gục. */
const DANGER_K = 3;
/** Bị áp chế thì xác suất trúng nhân với chừng này. */
const SUPPRESSED_AIM = 0.6;

interface Brain {
  wx: number;
  wz: number;
  target: string;
  /** Chỗ thấy mục tiêu lần cuối, và lúc này có đang thấy không. */
  lx: number;
  ly: number;
  lz: number;
  sees: boolean;
  seen: number;
  react: number;
  burst: number;
  pause: number;
  scan: number;
  strafe: number;
  /** Chỗ trong đội hình. */
  slot: number;
  /** Chờ bao lâu nữa mới ném lựu đạn tiếp (giây). */
  nade: number;
  /** Chiến trường: cứ điểm đang nhắm, tới lúc nào thì chọn lại, chỗ đứng trong vùng (góc, bán kính 0–1). */
  goal: string;
  goalUntil: number;
  ga: number;
  gr: number;
  /** Máy chống tăng: xe tăng địch đang nhắm (id người lái), lần dò kế tiếp. */
  at: string;
  atScan: number;
  /** Kẹt: thử né sang bên trong chừng này giây. */
  detour: number;
  detourDir: number;
  /** Xe tăng: vận tốc hiện tại, thời gian kẹt, đang lùi ra. */
  tankSpeed: number;
  stuck: number;
  backUp: number;
  /** Đường đang đi (lưới dẫn đường), điểm kế tiếp, đích lúc tìm đường, cần tìm lại. */
  path: NavPoint[] | null;
  pathI: number;
  pgx: number;
  pgz: number;
  replan: boolean;
  /** Đo kẹt: chỗ đứng lúc bắt đầu đo, thời gian đã đo, số lần kẹt liền; đang lùi ra chỗ trống (giây, toạ độ). */
  progX: number;
  progZ: number;
  progT: number;
  stuckN: number;
  unstick: number;
  ux: number;
  uz: number;
  /** Hướng canh gác đang nhìn và lúc tính lại. */
  lookYaw: number;
  lookAt: number;
  /** Chỗ đứng chiến thuật cho khu vực hiện tại (khoá khu vực, toạ độ, loại chỗ). */
  tacKey: string;
  tacX: number;
  tacZ: number;
  tacKind: "" | "overwatch" | "cover" | "open" | "mg";
  /** Số phát đã bắn từ chỗ bắn tỉa hiện tại (bắn vài phát thì đổi chỗ). */
  shots: number;
  /** Lúc mất dấu mục tiêu, lúc bị bắn gần nhất (giây trận). */
  lostAt: number;
  hurtAt: number;
  /** Đang rút lui (giây còn lại) về chỗ (rx, rz); chờ ném khói lần sau. */
  retreat: number;
  rx: number;
  rz: number;
  smokeCd: number;
  /** Bị áp chế (giây còn lại): chạy vào chỗ nấp gần, ngồi xuống, bắn kém đi, thôi chạy nhanh. */
  supp: number;
  /** Chỗ nấp gần đang nhắm tới (giao tranh, áp chế, cuối chặng) và hạn dùng (giây trận). */
  cx: number;
  cz: number;
  cUntil: number;
  /** Đi theo chặng: mét còn lại của chặng hiện tại; đang nấp quan sát tới lúc (giây trận). */
  leg: number;
  holdTill: number;
  /** Lần dò thấy mục tiêu gần nhất (giây trận): bóp cò trong 0,15 s sau đó khỏi dò lại. */
  visAt: number;
  /** Dò đạn: đang bắn vào ai, đã bao nhiêu phát, phát gần nhất lúc nào (giây trận). */
  zeroOn: string;
  zero: number;
  zeroAt: number;
  /** Tính lại tinh thần lúc; cá tính (0,85 thận trọng – 1,15 liều). */
  moraleAt: number;
  brave: number;
  /** Lần dùng khí tài kế tiếp; số lần trúng đạn từ ngoài khoảng bắn (súng máy); lúc thấy địch gần nhất. */
  gadgetAt: number;
  offHits: number;
  busyAt: number;
  /** Chỗ đã đặt hộp đạn / bao cát (khoá chỗ chiến thuật). */
  kitKey: string;
  /** Mìn đã cài đời này, chỗ định cài; xe phe mình đang sửa và hạn sửa (giây trận). */
  mines: number;
  mineX: number;
  mineZ: number;
  fixV: string;
  fixUntil: number;
  /** Lệnh tổ đã đi qua điểm vu hồi chưa (khoá lệnh). */
  viaKey: string;
  /** Lúc hết chặng, bắt đầu tìm chỗ nấp (NaN khi đang đi chặng). */
  legT: number;
  /** Lượt chạy của tổ đã nhận (tổ:lượt); yểm trợ: lần dò tầm kế, có nhìn tới chỗ địch không. */
  turnKey: string;
  supAt: number;
  supOk: boolean;
  /** Đích lần tìm đường gần nhất không tới được trong hạn mức (failT: lúc đó). */
  failX: number;
  failZ: number;
  failT: number;
  /** Phản xạ khi bị bắn / đạn vèo sát (botSenses.ts). */
  sense: Reflex;
  /** Số loạt đã bắn từ chỗ đứng này (đủ 3 thì đổi chỗ); đang đổi chỗ (giây) về (shiftX, shiftZ); lúc bắt đầu giao tranh với mục tiêu này. */
  bursts: number;
  shiftT: number;
  shiftX: number;
  shiftZ: number;
  engAt: number;
}

/** Lệnh của người chơi cho một máy trên chiến trường (vẽ vùng trên bản đồ): đánh chiếm hay giữ khu vực. */
export interface WarCommand {
  kind: "attack" | "hold";
  x: number;
  z: number;
  r: number;
  /** Người ra lệnh, hết hạn lúc (Date.now(), ms). */
  by: string;
  until: number;
}

/** Chỗ đứng của máy: toạ độ, khoảng cách tới đó, loại chỗ (bắn tỉa, nấp, chỗ trống), hướng địch tới (NaN nếu không rõ). */
interface Placement {
  x: number;
  z: number;
  far: number;
  kind: "" | "overwatch" | "cover" | "open" | "mg";
  threat: number;
}

export interface SquadOrder {
  kind: "follow" | "hold" | "move";
  x: number;
  z: number;
  /** Hướng lúc ra lệnh (để xếp đội hình khi giữ chỗ, tới điểm). */
  rot: number;
}

/** Lưới độ cao địa hình tính sẵn (ô 2 m) để máy dò tầm nhìn, bước đi mà khỏi tính lại địa hình mỗi lần. */
class HeightGrid {
  private readonly n: number;
  private readonly data: Float32Array;
  constructor(
    private readonly heightAt: (x: number, z: number) => number,
    private readonly half = 210,
    private readonly cell = 2,
  ) {
    this.n = Math.floor((half * 2) / cell) + 1;
    this.data = new Float32Array(this.n * this.n);
    for (let j = 0; j < this.n; j++) for (let i = 0; i < this.n; i++) this.data[j * this.n + i] = heightAt(-half + i * cell, -half + j * cell);
  }
  at(x: number, z: number): number {
    const fx = (x + this.half) / this.cell;
    const fz = (z + this.half) / this.cell;
    const i = Math.floor(fx);
    const j = Math.floor(fz);
    if (i < 0 || j < 0 || i >= this.n - 1 || j >= this.n - 1) return this.heightAt(x, z);
    const u = fx - i;
    const v = fz - j;
    const k = j * this.n + i;
    const d = this.data;
    return (d[k]! * (1 - u) + d[k + 1]! * u) * (1 - v) + (d[k + this.n]! * (1 - u) + d[k + this.n + 1]! * u) * v;
  }
}

/** Ụ súng được lấn ra ngoài vùng lệnh chừng này mét. */
const ORDER_SLACK = 5;
export class Bots {
  private brains = new Map<string, Brain>();
  private flip = false;
  /** Lệnh của từng đội (theo id đội). */
  orders = new Map<string, SquadOrder>();
  /** Máy đang chạy tới lên xe tăng theo lệnh đội trưởng: id máy → id xe. */
  boarding = new Map<string, string>();
  private grid: HeightGrid | null = null;
  private gridMap: object | null = null;
  /** Đội trưởng từng đội, tính lại mỗi nhịp. */
  private leaders = new Map<string, string>();
  private nameSeq = 0;
  /** Lệnh vùng của người chơi cho từng máy (chiến trường). */
  commands = new Map<string, WarCommand>();

  /** Lệnh còn hạn của người chơi cho máy này. */
  orderOf(id: string): WarCommand | undefined {
    const c = this.commands.get(id);
    return c && c.until > Date.now() ? c : undefined;
  }

  /** Máy đang có lệnh mà (x, z) nằm ngoài vùng lệnh: không được ra đó ngồi ụ súng. */
  outsideOrder(id: string, x: number, z: number): boolean {
    const c = this.orderOf(id);
    return !!c && Math.hypot(x - c.x, z - c.z) > c.r + ORDER_SLACK;
  }
  private navGrid: NavGrid | null = null;
  private navMap: object | null = null;
  /** Hạn mức ô tìm đường còn lại trong nhịp này (chia đều cho các máy cần tìm đường). */
  private planLeft = 0;
  /** Số lần chọn chỗ chiến thuật (dò nhiều tia) còn được làm trong nhịp này. */
  private tacLeft = 0;
  /** Giây trận (cộng dồn theo nhịp). */
  private time = 0;
  /** Máy lái trực thăng (heliPilot.ts); lúc mỗi trực thăng bắt đầu bỏ trống (giây trận). */
  readonly pilots: HeliPilots;
  readonly jetPilots: JetPilots;
  private heliIdle = new Map<string, number>();
  /** Máy đang (hay vừa) khoá IGLA vào trực thăng nào, tới lúc nào (giây trận). */
  private aaClaim = new Map<string, { by: string; until: number }>();
  /** Bản đồ nguy hiểm mỗi đội (danger.ts); lưới bãi trống của bản đồ. */
  private dangers = new Map<string, DangerMap>();
  private openGrid: Openness | null = null;
  private openMap: object | null = null;
  /** Lúc giao tranh gần nhất (bắn hay trúng đạn; theo đồng hồ khí tài, ms) của mọi người: hộp đạn chỉ hồi máu người đã yên. */
  readonly fightAt = new Map<string, number>();
  /** Đồng đội vừa gục (tinh thần của máy quanh đó). */
  private falls: { team: string; x: number; z: number; t: number }[] = [];
  /** Xe tăng địch mỗi đội vừa thấy (máy chống tăng dò): chỗ, hướng, lúc thấy. */
  private tankIntel = new Map<string, { x: number; z: number; rot: number; t: number }>();
  /** Chỗ máy phe nào vừa phóng IGLA (trực thăng phe kia bay tránh khu đó 60 s). */
  private aaSeen: { team: string; x: number; z: number; t: number }[] = [];
  /** Phối hợp cấp đội (chiến trường), chạy lại sau chừng này giây. */
  readonly team = new BotTeam();
  private teamIn = 0;
  /** Báo vị trí địch cho đồng đội (bộ đàm): tới `at` (giây trận) mới nghe được, chỗ báo đã lệch như người nói ước chừng. */
  private callouts: { at: number; team: string; from: string; x: number; z: number }[] = [];

  constructor(private readonly room: BattleRoom) {
    this.pilots = new HeliPilots(room);
    this.jetPilots = new JetPilots(room);
  }

  /** Lưới dẫn đường của bản đồ hiện tại (dựng lười, bản đồ đổi thì dựng lại). */
  nav(): NavGrid {
    const map = this.room.map;
    if (!this.navGrid || this.navMap !== map) {
      const mf = map.sites.find((x) => x.kind === "minefield");
      // Bãi mìn: đi vòng (đắt gấp 8), không cấm hẳn.
      const cost = mf ? (x: number, z: number) => (Math.hypot(x - mf.x, z - mf.z) < Math.max(mf.rx, mf.rz) + 4 ? 8 : 1) : undefined;
      this.navGrid = new NavGrid(map, (x, z) => this.height(x, z), cost);
      this.navMap = map;
    }
    return this.navGrid;
  }

  private get tactics(): TacticsHost {
    return { map: this.room.map, nav: this.nav(), height: (x, z) => this.height(x, z), visible: (e, x, y, z) => this.visible(e, x, y, z) };
  }

  /** Bản đồ nguy hiểm của đội `team` (tạo lười). */
  dangerOf(team: string): DangerMap {
    let d = this.dangers.get(team);
    if (!d) {
      d = new DangerMap(this.room.map.half ?? 240);
      this.dangers.set(team, d);
    }
    return d;
  }

  private openness(): Openness {
    if (!this.openGrid || this.openMap !== this.room.map) {
      this.openGrid = new Openness(this.room.map);
      this.openMap = this.room.map;
    }
    return this.openGrid;
  }

  /** Hệ số chi phí đường đi của máy đội `team`: tránh chỗ nguy hiểm, bãi trống, ưa đi trong khói; vu hồi thì liều hơn (k nhỏ). */
  private pathCost(team: string, k: number): ((x: number, z: number) => number) | undefined {
    if (this.room.state.battleMode !== "war" || !team) return undefined;
    const d = this.dangerOf(team);
    const o = this.openness();
    // Đi qua màn khói đang che thì rẻ hơn (×0,6): địch không thấy.
    const smokes = [...this.room.state.smokes.values()].map((m) => [m.x, m.z] as const);
    const r2 = SMOKE_SIGHT.radius * SMOKE_SIGHT.radius;
    return (x, z) => o.at(x, z) * (1 + k * Math.min(2, d.at(x, z))) * (smokes.some(([sx, sz]) => (sx - x) ** 2 + (sz - z) ** 2 < r2) ? 0.6 : 1);
  }

  /** Ghi một lần giao tranh của người `id` (bắn, trúng đạn). */
  private fought(id: string) {
    this.fightAt.set(id, this.room.gadgets?.now() ?? Date.now());
  }

  private height(x: number, z: number): number {
    const map = this.room.map;
    if (!this.grid || this.gridMap !== map) {
      this.grid = new HeightGrid(map.world.heightAt, (map.half ?? 240) - 20);
      this.gridMap = map;
    }
    // Mặt cầu (khối deck) cao hơn địa hình thì đi trên mặt cầu.
    return Math.max(this.grid.at(x, z), deckTop(map.index, x, z));
  }

  /** Dựng sẵn lưới độ cao (gọi lúc vào trận, khỏi khựng ở nhịp đầu). */
  warm() {
    this.height(0, 0);
  }

  private newBot(id: string, team: string, role: SquadRole | ""): PlayerState {
    const s = this.room.state;
    const p = this.room.newPlayer();
    const k = this.nameSeq++;
    const base = NAMES[k % NAMES.length]!;
    p.name = `🤖 ${base}${k >= NAMES.length ? ` ${Math.floor(k / NAMES.length) + 1}` : ""}`;
    p.bot = true;
    p.connected = true;
    p.color = this.room.pickColor();
    p.team = team;
    p.role = role;
    p.kit.outfit = (role && ROLES[role].outfit) || ["woodland", "desert", "urban", "digital", "ghillie"][k % 5]!;
    s.players.set(id, p);
    this.brains.delete(id);
    return p;
  }

  /** Hải chiến: thêm máy `id` vào phe `team` ở vị trí số `station` trên tàu (naval.ts điều khiển, không dùng não bộ binh). */
  addNavalBot(id: string, team: string, station: number): PlayerState {
    const p = this.newBot(id, team, "");
    p.role = String(station);
    p.kit.outfit = ["urban", "digital", "woodland"][station % 3]!;
    return p;
  }

  /** Bỏ hết máy. */
  clear() {
    const s = this.room.state;
    for (const [id, p] of [...s.players]) if (p.bot) s.players.delete(id);
    this.brains.clear();
    this.orders.clear();
    this.boarding.clear();
    this.commands.clear();
    this.pilots.clear();
    this.jetPilots.clear();
    this.heliIdle.clear();
    this.aaClaim.clear();
    this.dangers.clear();
    this.fightAt.clear();
    this.falls = [];
    this.callouts = [];
    this.aaSeen = [];
    this.tankIntel.clear();
    this.team.clear();
    this.teamIn = 0;
    this.nameSeq = 0;
  }

  /** Chế độ solo: thêm hoặc bớt máy cho đủ `n` (máy không đội). */
  sync(n: number) {
    const s = this.room.state;
    const ids = [...s.players.entries()].filter(([, p]) => p.bot).map(([id]) => id);
    for (const id of ids.slice(n)) {
      s.players.delete(id);
      this.brains.delete(id);
    }
    for (let k = 0; k < n - ids.length; k++) {
      let id = "";
      for (let j = 1; !id || s.players.has(id); j++) id = `bot${j}`;
      this.newBot(id, "", "");
    }
  }

  /**
   * Chế độ Đồng đội: mỗi người chơi được 5 máy đi theo (đủ vai: súng trường, bắn tỉa, lái xe tăng, súng máy); số máy
   * còn lại (theo lựa chọn của chủ phòng, tối đa `total`) chia thành các đội toàn máy 6 người.
   */
  buildSquads(humans: string[], total: number, perHuman: number) {
    this.clear();
    const s = this.room.state;
    let made = 0;
    for (const h of humans) {
      const p = s.players.get(h);
      if (!p) continue;
      p.team = h;
      p.role = "leader";
      for (let k = 0; k < perHuman; k++, made++) this.newBot(`bot${made + 1}`, h, SQUAD_ROLES[k % SQUAD_ROLES.length]!);
    }
    let squad = 0;
    while (made < total) {
      squad++;
      const team = `ai${squad}`;
      const size = Math.min(6, total - made);
      for (let k = 0; k < size; k++, made++) this.newBot(`bot${made + 1}`, team, k === 0 ? "leader" : SQUAD_ROLES[(k - 1) % SQUAD_ROLES.length]!);
    }
  }

  /**
   * Chiến trường: thêm `blue` máy phe Xanh, `red` máy phe Đỏ; mỗi phe `tankers` máy đầu tiên lái tăng, còn lại chia
   * lớp lính theo `roles` (súng trường, bắn tỉa, súng máy, chống tăng).
   */
  buildWar(blue: number, red: number, roles: readonly SquadRole[], tankers: number) {
    this.clear();
    let made = 0;
    for (const [side, n] of [
      ["blue", blue],
      ["red", red],
    ] as const) {
      for (let k = 0; k < n; k++, made++) this.newBot(`bot${made + 1}`, side, k < tankers ? "tanker" : roles[k % roles.length]!);
    }
  }

  /** Mỗi máy một bộ đồ: solo thì ngẫu nhiên; Đồng đội thì theo vai trò (súng, ống ngắm, lựu đạn, băng gạc). */
  equipAll() {
    for (const [id, p] of this.room.state.players) {
      if (!p.bot) continue;
      const outfit = p.kit.outfit;
      resetKit(p.kit, START_MONEY);
      p.kit.outfit = outfit;
      const role = p.role as SquadRole | "";
      const spec = role ? ROLES[role] : null;
      const gun = spec ? spec.guns[Math.floor(Math.random() * spec.guns.length)]! : LOADOUTS[Math.floor(Math.random() * LOADOUTS.length)]!;
      const def = WEAPON.get(gun)!;
      receive(p.kit, gun, []);
      addAmmo(p.kit, def.ammo, def.mag * (def.class === "lmg" ? 2 : 4));
      if (spec?.sight) receive(p.kit, `sight:${spec.sight}`, []);
      if (this.room.map.war?.power) receive(p.kit, "att:flashlight", []);
      receive(p.kit, `armor:${1 + Math.floor(Math.random() * 2)}`, []);
      receive(p.kit, `helmet:${1 + Math.floor(Math.random() * 2)}`, []);
      for (const extra of spec?.extras ?? ["bandage", "frag"]) receive(p.kit, extra, []);
      // Súng phụ (RPG) nhận sau cùng thì thành món đang cầm: cầm lại súng chính.
      if (p.kit.primary1) p.kit.active = "primary1";
      p.hp = MAX_HP;
      p.crouching = p.prone = false;
      this.brains.set(id, this.fresh(p.x, p.z, 0));
    }
    // Chỗ trong đội hình theo thứ tự trong đội.
    const count = new Map<string, number>();
    for (const [id, p] of this.room.state.players) {
      if (!p.bot || !p.team) continue;
      const n = count.get(p.team) ?? 0;
      count.set(p.team, n + 1);
      const b = this.brains.get(id);
      if (b) b.slot = n;
    }
  }

  forget(id: string) {
    this.brains.delete(id);
    this.boarding.delete(id);
    this.pilots.forget(id);
    this.jetPilots.forget(id);
  }

  /**
   * Lệnh lên xe tăng: chọn máy còn sống, đang đi bộ trong đội `team` (ưu tiên máy lái tăng, rồi máy gần xe nhất) chạy
   * tới xe `vid` rồi lên lái. Trả về id máy được giao, hay "" nếu không ai đi được.
   */
  orderBoard(team: string, vid: string): string {
    const s = this.room.state;
    const v = s.vehicles.get(vid);
    if (!v || v.hp <= 0 || v.driver) return "";
    for (const [bid, to] of this.boarding) if (to === vid) this.boarding.delete(bid);
    let best = "";
    let bestScore = Infinity;
    for (const [id, p] of s.players) {
      if (!p.bot || !p.alive || p.team !== team || p.vehicle || ((v.kind === "jet" || v.kind === "heli") && this.orderOf(id))) continue;
      const score = Math.hypot(p.x - v.x, p.z - v.z) + (p.role === "tanker" ? 0 : 10000);
      if (score < bestScore) {
        bestScore = score;
        best = id;
      }
    }
    if (best) this.boarding.set(best, vid);
    return best;
  }

  /** Máy đang theo lệnh lên xe: chỗ chạy tới (null nếu không có lệnh, hay lệnh hết hiệu lực); tới nơi thì lên. */
  private boardStep(id: string, p: PlayerState): { x: number; z: number } | null {
    const vid = this.boarding.get(id);
    if (!vid) return null;
    const v = this.room.state.vehicles.get(vid);
    if (!v || v.hp <= 0 || v.driver || p.vehicle || (v.team && v.team !== p.team) || ((v.kind === "jet" || v.kind === "heli") && this.orderOf(id))) {
      this.boarding.delete(id);
      return null;
    }
    if (Math.hypot(v.x - p.x, v.z - p.z) < (v.kind === "heli" ? HELI.enter * 0.7 : v.kind === "jet" ? WAR_JET.enter * 0.7 : TANK.enter * 0.8)) {
      this.boarding.delete(id);
      this.room.vehicles.board(id, vid);
      v.team = p.team;
      return { x: p.x, z: p.z };
    }
    return { x: v.x, z: v.z };
  }

  /**
   * Chiến trường: trực thăng đậu ở sân nhà bỏ trống một lúc mà không người chơi nào của phe đứng gần thì giao một máy
   * chạy tới lái. Máy đang lái mà đáp ở nhà, có người chơi cùng phe tới sát thì xuống nhường ghế.
   */
  private crewHelis() {
    const s = this.room.state;
    if (s.battleMode !== "war" || s.phase !== "battle") return;
    // Máy được giao lên xe mà đã gục: bỏ lệnh, để giao cho máy khác.
    for (const [bid] of this.boarding) if (!s.players.get(bid)?.alive) this.boarding.delete(bid);
    for (const [vid, v] of s.vehicles) {
      if ((v.kind !== "heli" && v.kind !== "jet") || v.hp <= 0 || !v.team) continue;
      const home = v.kind === "jet" ? this.room.vehicles.jets.homeOf(vid) : this.room.vehicles.air.homeOf(vid);
      const landed = v.y - this.height(v.x, v.z) < 1.5;
      let human = Infinity;
      for (const q of s.players.values()) if (!q.bot && q.alive && q.team === v.team && !q.vehicle) human = Math.min(human, Math.hypot(q.x - v.x, q.z - v.z));
      const driver = v.driver ? s.players.get(v.driver) : undefined;
      if (driver?.bot && landed && human < 9) {
        this.room.vehicles.exit(v.driver);
        this.heliIdle.set(vid, this.time + 30);
        continue;
      }
      if (v.driver || !landed || !home || Math.hypot(v.x - home.x, v.z - home.z) > 15 || human < 40) {
        this.heliIdle.delete(vid);
        continue;
      }
      const since = this.heliIdle.get(vid);
      if (since === undefined) {
        this.heliIdle.set(vid, this.time);
        continue;
      }
      if (this.time - since < 20 || [...this.boarding.values()].includes(vid)) continue;
      let best = "";
      let bestD = 420;
      for (const [id, p] of s.players) {
        if (!p.bot || !p.alive || p.vehicle || p.team !== v.team || p.role === "tanker" || p.role === "sniper" || this.boarding.has(id) || this.orderOf(id)) continue;
        const d = Math.hypot(p.x - v.x, p.z - v.z);
        if (d < bestD) {
          bestD = d;
          best = id;
        }
      }
      if (best) this.boarding.set(best, vid);
    }
  }

  /** Pha phản xạ hiện tại của máy `id` (giật mình / nấp / ngó ra bắn trả), "" nếu không có. */
  reflexOf(id: string): Phase {
    const b = this.brains.get(id);
    return b ? phaseOf(b.sense) : "";
  }

  onHurt(target: string, attacker: string) {
    const s = this.room.state;
    const me = s.players.get(target);
    const a = s.players.get(attacker);
    if (!me || !a || attacker === target) return;
    this.fought(target);
    if (!me.alive) {
      // Gục: đội nạn nhân nhớ chỗ chết (+1) và đường đạn từ nạn nhân tới kẻ bắn (+0,5).
      if (me.team && s.battleMode === "war") {
        const dm = this.dangerOf(me.team);
        dm.add(me.x, me.z, 1);
        dm.line(me.x, me.z, a.x, a.z, 0.5);
        this.falls.push({ team: me.team, x: me.x, z: me.z, t: this.time });
      }
      return;
    }
    const b = this.brains.get(target);
    if (!b) return;
    const yaw = Math.atan2(a.x - me.x, a.z - me.z);
    // Trúng từ sau lưng / sườn (bị vu hồi): báo cả tổ quay về hướng đó.
    if (Math.cos(yaw - me.rotY) < -0.2 && s.battleMode === "war")
      for (const m of this.team.mates(target)) {
        const q = s.players.get(m);
        const mb = this.brains.get(m);
        if (q && mb && !mb.target && !q.vehicle && Math.hypot(q.x - me.x, q.z - me.z) < 60) q.rotY = Math.atan2(a.x - q.x, a.z - q.z);
      }
    b.supp = Math.max(b.supp, 1.5 + Math.random() * 1.5);
    // Súng máy bị bắn từ ngoài khoảng bắn của mình: trúng đủ 3 lần thì dời chỗ.
    if (b.tacKind === "mg" && Math.cos(yaw - b.lookYaw) < 0.85) b.offHits++;
    // Bị bắn: quay về phía đạn tới, biết đại khái chỗ kẻ bắn (lệch vài mét theo khoảng cách), chưa khoá mục tiêu
    // cho tới khi tự nhìn thấy.
    if (b.target !== attacker) {
      b.react = 0.45 + Math.random() * 0.4;
      // Chưa nhìn thấy kẻ bắn: không được coi là đang thấy (kẻo quay theo xuyên tường), dò lại ngay.
      b.sees = false;
      b.scan = 0;
    }
    // Trúng đạn: biết hướng đạn tới nhưng chỉ ước chừng chỗ kẻ bắn (sai số tăng theo khoảng cách), giật mình rồi nấp.
    const est = estimateSource(me.x, me.z, a.x, a.z, false);
    b.target = attacker;
    // Đang tự nhìn thấy kẻ bắn thì giữ chỗ thật, khỏi quay lệch sang chỗ ước chừng.
    if (!b.sees) {
      b.lx = est.x;
      b.lz = est.z;
      b.ly = a.y;
    }
    startle(b.sense, est.x, est.z, this.time);
    b.seen = 4;
    b.hurtAt = this.time;
    // Bắn tỉa bị lộ: bắn xong loạt này thì đổi chỗ.
    if (me.role === "sniper") b.shots = Math.max(b.shots, 3);
    if (!me.vehicle) me.rotY = Math.atan2(est.x - me.x, est.z - me.z);
    // Bị bắn thì nằm hay ngồi xuống cho khó trúng.
    if (!me.vehicle && me.role === "sniper") me.prone = true;
    else if (!me.vehicle && Math.random() < 0.5) me.crouching = true;
  }

  /**
   * Nghe tiếng súng: máy đang rảnh ở gần thì đi dò về hướng đó (chỉ biết đại khái). Máy trong đội người chơi thì không
   * bỏ đội đi. Chiến trường chỉ kéo máy trong 60 m (cả trăm máy không ùa về một tiếng súng). Có đường đạn (`o` → `ends`):
   * đạn sượt qua ≤2 m làm máy địch bị áp chế.
   */
  onShot(shooter: string, x: number, z: number, loud: number, o?: readonly number[], ends?: readonly (readonly number[])[], quiet = false) {
    const s = this.room.state;
    const who = s.players.get(shooter);
    this.fought(shooter);
    const own = this.team.orders.get(shooter);
    if (own) this.team.state(own.squad).firedAt = this.time;
    if (s.battleMode === "war") loud = Math.min(loud, 60);
    for (const [id, p] of s.players) {
      if (!p.bot || !p.alive || id === shooter) continue;
      if (who && p.team && who.team === p.team) continue;
      const b = this.brains.get(id);
      if (!b) continue;
      const d = Math.hypot(x - p.x, z - p.z);
      // Nghe ra hướng, chỉ ước chừng chỗ bắn (sai số tăng theo khoảng cách, giảm thanh thì càng sai); đạn vèo sát thì giật mình.
      const heard = d <= loud;
      const est = heard ? estimateSource(p.x, p.z, x, z, quiet) : null;
      if (o && ends && !p.vehicle)
        for (const e of ends) {
          if (nearSegment(p.x, p.y + 1, p.z, o, e) > SENSE.whiz) continue;
          b.supp = Math.max(b.supp, 1.5 + Math.random() * 1.5);
          const src = est ?? estimateSource(p.x, p.z, x, z, quiet);
          if (startle(b.sense, src.x, src.z, this.time)) p.rotY = Math.atan2(src.x - p.x, src.z - p.z);
          break;
        }
      if (b.target || !est) continue;
      b.wx = est.x;
      b.wz = est.z;
      // Quay về phía tiếng súng để còn nhìn thấy.
      if (!p.vehicle) p.rotY = Math.atan2(est.x - p.x, est.z - p.z);
    }
  }

  private fresh(x: number, z: number, slot: number): Brain {
    return { wx: x, wz: z, target: "", lx: x, ly: 0, lz: z, sees: false, seen: 0, react: 0, burst: 0, pause: 0, scan: Math.random() * 0.4, strafe: 0, slot, nade: 2 + Math.random() * 3, goal: "", goalUntil: 0, ga: 0, gr: 0, at: "", atScan: Math.random(), detour: 0, detourDir: 1, tankSpeed: 0, stuck: 0, backUp: 0, path: null, pathI: 0, pgx: x, pgz: z, replan: false, progX: x, progZ: z, progT: 0, stuckN: 0, unstick: 0, ux: x, uz: z, lookYaw: 0, lookAt: 0, tacKey: "", tacX: x, tacZ: z, tacKind: "", shots: 0, lostAt: -99, hurtAt: -99, retreat: 0, rx: x, rz: z, smokeCd: 0, supp: 0, cx: x, cz: z, cUntil: 0, leg: 0, holdTill: 0, visAt: -99, zeroOn: "", zero: 0, zeroAt: -99, moraleAt: 0, brave: 0.85 + Math.random() * 0.3, gadgetAt: 0, offHits: 0, busyAt: this.time, kitKey: "", mines: 0, mineX: NaN, mineZ: NaN, fixV: "", fixUntil: 0, viaKey: "", legT: NaN, turnKey: "", supAt: 0, supOk: false, failX: NaN, failZ: NaN, failT: -99, sense: newReflex(), bursts: 0, shiftT: 0, shiftX: x, shiftZ: z, engAt: -99 };
  }

  /** Gần (x, z) có IGLA của phe khác `team` vừa phóng lên (60 s qua, trong 130 m) không: trực thăng phe `team` bay tránh. */
  aaThreat(team: string, x: number, z: number): boolean {
    return this.aaSeen.some((a) => a.team !== team && Math.hypot(a.x - x, a.z - z) < 130);
  }

  /** Trực thăng còn trong vùng trời an toàn quanh sân đỗ nhà (đang cất, hạ cánh, nạp đạn): máy không nhắm vào. */
  heliShielded(v: { kind: string; x: number; z: number }, vid: string): boolean {
    if (v.kind !== "heli") return false;
    const home = this.room.vehicles.air.homeOf(vid);
    return !!home && Math.hypot(v.x - home.x, v.z - home.z) < HELI.safeRadius;
  }

  /** Hai người có phải địch của nhau không (cùng đội thì không). */
  hostile(a: PlayerState, b: PlayerState): boolean {
    return a !== b && !(a.team && a.team === b.team);
  }

  /** Đội trưởng của đội: người chơi (còn sống) dẫn đội, không thì máy còn sống đầu tiên. */
  leaderOf(team: string): string {
    return this.leaders.get(team) ?? "";
  }

  private updateLeaders() {
    this.leaders.clear();
    const s = this.room.state;
    for (const [id, p] of s.players) {
      if (!p.team || !p.alive) continue;
      const cur = this.leaders.get(p.team);
      const curP = cur ? s.players.get(cur) : undefined;
      // Người chơi luôn làm đội trưởng; giữa các máy thì máy "leader", rồi máy có số nhỏ nhất.
      const rank = (q: PlayerState, qid: string) => (!q.bot ? 0 : q.role === "leader" ? 1 : q.vehicle ? 3 : 2) * 1000 + (Number(qid.replace(/\D/g, "")) || 0);
      if (!curP || rank(p, id) < rank(curP, cur!)) this.leaders.set(p.team, id);
    }
  }

  tick(dt: number) {
    const room = this.room;
    const s = room.state;
    if (!room.fighting()) return;
    // Hải chiến: máy do naval.ts điều khiển (đứng vị trí trên tàu).
    if (s.battleMode === "naval") return;
    this.time += dt;
    if (this.callouts.length) this.runCallouts();
    this.planLeft = 8000;
    this.tacLeft = 10;
    // Bản đồ nguy hiểm phai mỗi giây; đồng đội gục quá 15 s thì thôi tính vào tinh thần.
    if (Math.floor(this.time) !== Math.floor(this.time - dt)) {
      for (const d of this.dangers.values()) d.fade(1);
      this.falls = this.falls.filter((f) => this.time - f.t < 15);
      this.aaSeen = this.aaSeen.filter((a) => this.time - a.t < 60);
    }
    // Phối hợp cấp đội: chia tổ, giao việc theo cứ điểm (2,5 s một lần).
    this.teamIn -= dt;
    if (s.battleMode === "war" && this.teamIn <= 0) {
      this.teamIn = 2.5;
      this.team.tick(
        [...s.players].map(([id, p]) => ({ id, team: p.team, role: p.role, bot: p.bot, alive: p.alive, vehicle: p.vehicle, x: p.x, z: p.z })),
        s.flags.entries(),
        ["blue", "red"],
        Math.random,
        (side) => room.war.plan(side as "blue" | "red"),
      );
    }
    // Tường bị phá, nhà sập mở ra lối đi mới: dò lại vùng đó (vài giây một lần).
    if (Math.floor(this.time / 3) !== Math.floor((this.time - dt) / 3)) {
      this.nav().refresh();
      this.crewHelis();
    }
    this.updateLeaders();
    // Người trong tầm: danh sách ngắn gọn để các máy duyệt nhanh.
    const alive: [string, PlayerState][] = [];
    for (const e of s.players) if (e[1].alive) alive.push(e);
    // Đảo thứ tự mỗi nhịp: hạn mức tìm đường / chọn chỗ và lượt bắn trước không luôn thuộc về phe Xanh.
    if ((this.flip = !this.flip)) alive.reverse();
    for (const [id, p] of alive) {
      if (!p.bot) continue;
      let b = this.brains.get(id);
      if (!b) {
        b = this.fresh(p.x, p.z, 0);
        this.brains.set(id, b);
      }
      const tank = p.vehicle ? s.vehicles.get(p.vehicle) : undefined;
      if (tank && tank.hp > 0) {
        // Máy lái xe tăng, trực thăng (ghế lái); ngồi xe khác (xe trinh sát, thuyền) thì ngồi yên theo xe.
        if (tank.kind === "tank") this.tickTanker(id, p, b, tank, alive, dt);
        else if (tank.kind === "jet" && tank.driver === id) this.jetPilots.tick(id, p.vehicle, tank, dt);
        else if (tank.kind === "heli" && tank.driver === id) this.pilots.tick(id, p, p.vehicle, tank, room.vehicles.air.homeOf(p.vehicle), dt);
        // Vũ khí cố định: ngồi ổ đại liên canh, quét đạn vào địch (emplacements.ts).
        else if (isEmplacement(tank.kind)) this.room.vehicles.emplacements.tickBot(id, p, tank, dt);
        continue;
      }
      this.tickSoldier(id, p, b, alive, dt);
    }
  }

  /** Nhìn quanh: chỉ thấy trong hình nón phía trước (hay sát bên), không bị tường, đồi, khói che. */
  private scan(id: string, p: PlayerState, b: Brain, alive: [string, PlayerState][], eye: [number, number, number], range: number, cone: boolean, tanks: boolean) {
    const s = this.room.state;
    const fx = Math.sin(p.rotY);
    const fz = Math.cos(p.rotY);
    const night = s.clock > 0.8 || s.clock < 0.2;
    const canSee = (o: PlayerState, r: number) => {
      const dx = o.x - p.x;
      const dz = o.z - p.z;
      const d = Math.hypot(dx, dz);
      // Ngồi xổm, nằm sấp, đứng yên thì khó phát hiện hơn; áo ghillie (lính Bắn Tỉa) giảm 70% tầm bị phát hiện.
      const stealth = stealthOf({ prone: o.prone, crouching: o.crouching, moving: o.moving, ghillie: o.kit.outfit === "ghillie", inGrass: this.room.map.world.inTallGrass(o.x, o.z), night });
      if (d > r * (o.vehicle ? 1.6 : stealth * this.room.power.sight(p, o))) return false;
      if (cone && !inCone(dx, dz, fx, fz)) return false;
      return this.visible(eye, o.x, o.y + (o.vehicle ? 1.6 : o.prone ? 0.3 : o.crouching ? 0.8 : 1.2), o.z);
    };
    // Xạ thủ vũ khí cố định lộ người ra ngoài: bắn được như lính đi bộ.
    // Pháo xe tăng không ngóc lên bắn trực thăng đang bay.
    const airborne = (o: PlayerState) => {
      const v = o.vehicle ? s.vehicles.get(o.vehicle) : undefined;
      return !!v && (v.kind === "heli" || v.kind === "jet") && (v.y - this.height(v.x, v.z) > 6 || this.heliShielded(v, o.vehicle));
    };
    const usable = (o: PlayerState) => o.alive && this.hostile(p, o) && ((tanks && !airborne(o)) || !o.vehicle || this.room.vehicles.emplacements.exposed(o));
    const cur = b.target ? s.players.get(b.target) : undefined;
    b.sees = !!cur && usable(cur) && canSee(cur, range * 1.3);
    const war = s.battleMode === "war" && !!p.team;
    if (!b.sees) {
      // Chỉ dò tia tới vài người gần nhất trong tầm (dò tia tốn kém, 50 máy thì không dò tất cả).
      const near: { id: string; o: PlayerState; d: number }[] = [];
      for (const [oid, o] of alive) {
        if (oid === id || !usable(o)) continue;
        const d = Math.hypot(o.x - p.x, o.z - p.z);
        if (d > range * (o.vehicle ? 1.6 : 1)) continue;
        near.push({ id: oid, o, d });
      }
      near.sort((a, c) => a.d - c.d);
      // Tiếng bước chân người chạy gần (≤15 m): nghe ra hướng (không biết chỗ chính xác), quay đầu về đó.
      if (!b.target)
        for (const n of near) {
          if (n.d > SENSE.steps) break;
          const q = n.o;
          if (q.vehicle || !hearsSteps(n.d, { moving: q.moving, crouching: q.crouching, prone: q.prone })) continue;
          const est = estimateSource(p.x, p.z, q.x, q.z, false);
          b.wx = est.x;
          b.wz = est.z;
          p.rotY = Math.atan2(est.x - p.x, est.z - p.z);
          break;
        }
      for (const n of near.slice(0, 4)) {
        if (!canSee(n.o, range)) continue;
        if (n.id !== b.target) {
          b.react = reactDelay(p.role === "sniper");
          if (!tanks) b.react += surpriseDelay(n.o.x - p.x, n.o.z - p.z, fx, fz, p.moving || p.kit.reloading);
          b.engAt = this.time;
          if (!tanks) this.spotted(id, p, b, n.id, n.o, n.d);
        }
        b.target = n.id;
        b.sees = true;
        break;
      }
    }
    const t = b.target ? s.players.get(b.target) : undefined;
    if (b.sees && t) {
      b.visAt = b.busyAt = this.time;
      b.lx = t.x;
      b.ly = t.y;
      b.lz = t.z;
      b.seen = 4;
      // Cả tổ chỉ biết chỗ địch mà một người trong tổ đang tự nhìn thấy.
      const o = this.team.orders.get(id);
      if (o) this.team.state(o.squad).seen = { x: t.x, z: t.z, t: this.time };
    } else b.seen -= 0.3;
    if (b.seen <= 0 || (t && (!t.alive || !usable(t)))) {
      // Mất dấu hẳn: thôi, đi dò quanh chỗ thấy lần cuối (máy trong đội người chơi thì về đội hình).
      if (b.target) {
        b.wx = b.lx + (Math.random() - 0.5) * 10;
        b.wz = b.lz + (Math.random() - 0.5) * 10;
      }
      b.target = "";
      b.sees = false;
    }
  }

  /**
   * Vừa phát hiện địch `tid`: chiến trường ghi chỗ đó vào bản đồ nguy hiểm (+0,3); báo đồng đội gần chỗ địch qua bộ đàm
   * (nghe được sau ~1 s, chỗ báo lệch vài mét; xem `runCallouts`); bắn tỉa thấy địch xa ≥80 m thì dùng ống nhòm đánh
   * dấu cho cả phe (8 s một lần).
   */
  private spotted(id: string, p: PlayerState, b: Brain, tid: string, o: PlayerState, d: number) {
    if (!p.team) return;
    if (this.room.state.battleMode === "war") this.dangerOf(p.team).add(o.x, o.z, 0.3);
    this.callouts.push({ at: this.time + 1, team: p.team, from: id, x: o.x + gauss() * 2, z: o.z + gauss() * 2 });
    if (p.role === "sniper" && d >= 80 && this.time >= b.gadgetAt && this.room.gadgets.botUse(id, { use: "binoculars", target: tid })) {
      b.gadgetAt = this.time + 8;
      this.dangerOf(p.team).add(o.x, o.z, 0.3);
    }
  }

  /** Báo cáo tới hạn: đồng đội còn sống, rảnh, trong 100 m quanh người báo quay về hướng đó và đi dò tới. */
  private runCallouts() {
    const s = this.room.state;
    const keep: typeof this.callouts = [];
    for (const c of this.callouts) {
      if (c.at > this.time) {
        keep.push(c);
        continue;
      }
      const from = s.players.get(c.from);
      if (!from || !from.alive) continue;
      for (const [mid, q] of s.players) {
        const mb = this.brains.get(mid);
        if (!mb || mid === c.from || !q.alive || q.team !== c.team || q.vehicle || mb.target || Math.hypot(q.x - from.x, q.z - from.z) > 100) continue;
        q.rotY = Math.atan2(c.x - q.x, c.z - q.z);
        mb.wx = c.x;
        mb.wz = c.z;
      }
    }
    this.callouts = keep;
  }

  /** Hướng (radian) từ khu vực (x, z) về phía địch có thể tới: cứ điểm gần nhất chưa phải của phe mình, hay căn cứ địch. */
  private threatYaw(side: string, x: number, z: number): number {
    const s = this.room.state;
    if (s.battleMode !== "war" || (side !== "blue" && side !== "red")) return NaN;
    let best: { x: number; z: number } = this.room.war.base(side === "blue" ? "red" : "blue");
    let bestD = Infinity;
    for (const f of s.flags.values()) {
      const d = Math.hypot(f.x - x, f.z - z);
      if (!f.open || f.owner === side || d < 5 || d > bestD) continue;
      bestD = d;
      best = f;
    }
    return Math.atan2(best.x - x, best.z - z);
  }

  /**
   * Chiến trường: máy nhắm tới một cứ điểm (chưa phải của phe mình, gần nhất hay gần nhì; thỉnh thoảng ở lại giữ
   * cứ điểm đang bị đánh), hay tới vùng người chơi chỉ trên bản đồ. Chỗ đứng theo vai: bắn tỉa tìm chỗ cao xa nhìn
   * thẳng vào khu vực; phe giữ khu vực tìm chỗ nấp (trong nhà, sau tường thấp) hướng ra phía địch; phe đánh rải trong
   * vùng chiếm. Xe tăng đứng ngoài rìa yểm trợ.
   */
  private warSpot(id: string, p: PlayerState, b: Brain, tank: boolean): Placement | null {
    const s = this.room.state;
    const side = p.team;
    const now = Date.now();
    const cmd = this.commands.get(id);
    let area: { key: string; x: number; z: number; r: number; defend: boolean };
    if (cmd && cmd.until > now) {
      area = { key: `cmd:${Math.round(cmd.x)}:${Math.round(cmd.z)}:${cmd.kind}`, x: cmd.x, z: cmd.z, r: cmd.r, defend: cmd.kind === "hold" };
    } else {
      if (cmd) this.commands.delete(id);
      let f = b.goal ? s.flags.get(b.goal) : undefined;
      const enemyIn = (fl: { blue: number; red: number }) => (side === "blue" ? fl.red : fl.blue);
      const secured = f && f.owner === side && Math.abs(f.progress) >= 1 && enemyIn(f) === 0;
      // Chiến trường: theo việc tổ được giao (botTeam.ts); chưa có lệnh tổ thì tự chọn như cũ.
      const order = s.battleMode === "war" ? this.team.orders.get(id) : undefined;
      const of = order ? s.flags.get(order.flag) : undefined;
      if (order?.task === "follow") {
        const led = this.followSpot(id, p, b, order);
        if (led) return led;
      }
      if (order?.rally && Math.hypot(order.rally.x - p.x, order.rally.z - p.z) > 30) {
        b.goal = order.flag;
        const { x, z } = order.rally;
        return { x, z, far: Math.hypot(x - p.x, z - p.z), kind: "open", threat: NaN };
      }
      if (order && of?.open) {
        if (b.goal !== order.flag) {
          b.goal = order.flag;
          b.ga = Math.random() * Math.PI * 2;
          b.gr = Math.sqrt(Math.random());
        }
        f = of;
        // Vu hồi: đi vòng phía khuất qua điểm lệch, nằm chờ ở đó tới khi tổ đánh thẳng nổ súng (tối đa FLANK_WAIT giây) mới vào.
        const key = `${order.squad}:${order.flag}`;
        if (order.task === "flank" && order.via && b.viaKey !== key) {
          const sq = this.team.state(order.squad);
          const side = this.hiddenSide(sq, order, p, f);
          const v = this.nav().nearestWalkable(side.x, side.z, 10);
          const far = v ? Math.hypot(v.x - p.x, v.z - p.z) : 0;
          if (v && far < 8 && sq.goFlag !== order.flag) {
            if (Number.isNaN(sq.waitFrom)) sq.waitFrom = this.time;
            const backed = this.team.supported(order.squad, order.flag, this.time);
            if (backed || this.time - sq.waitFrom > FLANK_WAIT) {
              sq.goFlag = order.flag;
              this.team.log?.(order.squad, `vòng sườn đánh cờ ${order.flag} (${backed ? "nhóm yểm trợ đã nổ súng" : "chờ quá hạn"})`);
            }
          }
          if (!v || Math.hypot(f.x - p.x, f.z - p.z) < Math.hypot(f.x - v.x, f.z - v.z) - 8 || (far < 8 && sq.goFlag === order.flag)) b.viaKey = key;
          else if (far < 8) return { x: p.x, z: p.z, far: 0, kind: "cover", threat: Math.atan2(f.x - p.x, f.z - p.z) };
          else return { x: v.x, z: v.z, far, kind: "open", threat: NaN };
        }
      } else if (!f?.open || now > b.goalUntil || (secured && Math.random() < 0.75)) {
        const flags = [...s.flags.entries()].filter(([, fl]) => fl.open);
        const dist = ([, fl]: (typeof flags)[number]) => Math.hypot(fl.x - p.x, fl.z - p.z);
        const attack = flags.filter(([, fl]) => fl.owner !== side).sort((a, c) => dist(a) - dist(c));
        const defend = flags.filter(([, fl]) => fl.owner === side && enemyIn(fl) > 0);
        let pick = attack[Math.random() < 0.65 || attack.length < 2 ? 0 : 1];
        // Phe mình đang giữ cứ điểm bị đánh: máy giữ nhà ở lại phòng thủ (súng máy, bắn tỉa hay ở lại hơn).
        if (defend.length && Math.random() < (p.role === "support" || p.role === "sniper" ? 0.5 : 0.35)) pick = defend[Math.floor(Math.random() * defend.length)];
        if (!pick) pick = flags[Math.floor(Math.random() * flags.length)];
        if (!pick) return null;
        b.goal = pick[0];
        // Bắn tỉa, giữ nhà: ở lâu một chỗ; phe đánh đổi mục tiêu nhanh hơn.
        b.goalUntil = now + (p.role === "sniper" ? 30000 : 12000) + Math.random() * 12000;
        b.ga = Math.random() * Math.PI * 2;
        b.gr = Math.sqrt(Math.random());
        f = pick[1];
      }
      area = { key: `flag:${b.goal}:${f.owner === side ? "d" : "a"}`, x: f.x, z: f.z, r: f.r, defend: f.owner === side };
    }
    const threat = this.threatYaw(side, area.x, area.z);
    let x: number;
    let z: number;
    let kind: Brain["tacKind"] = "open";
    if (tank && s.battleMode === "war" && !area.defend) {
      // Xe tăng đi sau bộ binh: đứng phía nhà cách cờ đang đánh ~30 m ngoài vùng, yểm trợ chứ không lao vào trước.
      const base = this.room.war.base(side === "red" ? "red" : "blue");
      const a = Math.atan2(base.x - area.x, base.z - area.z) + (b.ga - Math.PI) * 0.35;
      const r = area.r + 30;
      x = area.x + Math.sin(a) * r;
      z = area.z + Math.cos(a) * r;
    } else if (tank) {
      const r = area.r + 12;
      x = area.x + Math.cos(b.ga) * r;
      z = area.z + Math.sin(b.ga) * r;
    } else {
      // Đổi khu vực, hay bắn tỉa đã bắn vài phát ở chỗ cũ (lộ vị trí), lâu không có mục tiêu; súng máy bị bắn từ ngoài
      // khoảng bắn 3 lần: chọn chỗ mới.
      const relocate = (b.tacKind === "overwatch" && (b.shots >= 3 || this.time - b.busyAt > 25)) || (b.tacKind === "mg" && b.offHits >= 3);
      // Chọn chỗ dò nhiều tia: mỗi nhịp chỉ vài máy (đầu trận cả trăm máy cùng chọn thì khựng server); máy chưa tới
      // lượt tạm đi về giữa khu vực.
      if ((b.tacKey !== area.key || relocate) && this.tacLeft <= 0 && b.tacKey !== area.key) {
        b.tacX = area.x;
        b.tacZ = area.z;
        b.tacKind = "open";
      } else if (b.tacKey !== area.key || relocate) {
        this.tacLeft--;
        const host = this.tactics;
        let spot: { x: number; z: number } | null = null;
        const base = this.room.war.base(side === "red" ? "red" : "blue");
        const homeYaw = Math.atan2(base.x - area.x, base.z - area.z);
        if (p.role === "sniper") {
          // Cách chỗ bắn tỉa khác của phe ≥50 m.
          const avoid: { x: number; z: number }[] = [];
          for (const [oid, ob] of this.brains) if (oid !== id && ob.tacKind === "overwatch" && s.players.get(oid)?.team === side) avoid.push({ x: ob.tacX, z: ob.tacZ });
          spot = overwatch(host, area.x, area.z, homeYaw, Math.random, avoid);
          kind = spot ? "overwatch" : "open";
        } else if (p.role === "support" && s.battleMode === "war" && area.defend && area.key.startsWith("cmd:")) {
          // Giữ cờ phe mình: đặt súng máy ở chỗ bắn cố định ngoài cờ. Đi đánh thì vào vùng cờ cùng tổ (chiếm cờ cần người đứng trong).
          spot = mgSpot(host, area.x, area.z, homeYaw);
          kind = spot ? "mg" : "open";
        }
        // Máy trong tổ: mỗi người một góc trong vòng cờ, không đứng chụm.
        if (!spot && s.battleMode === "war" && !area.key.startsWith("cmd:") && this.team.orders.has(id)) {
          const at = this.sector(id, area);
          spot = coverSpot(host, at.x, at.z, area.r * 0.25, threat) ?? this.nav().nearestWalkable(at.x, at.z, 8);
          if (spot) kind = area.defend ? "cover" : "open";
        }
        if (!spot && (area.defend || Math.random() < 0.35)) {
          spot = coverSpot(host, area.x, area.z, area.r * 0.9, Number.isNaN(threat) ? NaN : threat);
          kind = spot ? "cover" : "open";
        }
        if (!spot) {
          const r = area.r * 0.8 * b.gr;
          spot = this.nav().nearestWalkable(area.x + Math.cos(b.ga) * r, area.z + Math.sin(b.ga) * r, 8) ?? { x: area.x, z: area.z };
          kind = "open";
        }
        b.tacKey = area.key;
        b.tacX = spot.x;
        b.tacZ = spot.z;
        b.tacKind = kind;
        b.shots = 0;
        b.offHits = 0;
        b.busyAt = this.time;
      }
      x = b.tacX;
      z = b.tacZ;
      kind = b.tacKind;
    }
    return { x, z, far: Math.hypot(x - p.x, z - p.z), kind, threat };
  }

  /** Chỗ máy này nên đứng theo đội hình (hay theo lệnh), hoặc null nếu tự do (đội trưởng, máy solo). */
  private formationSpot(id: string, p: PlayerState, b: Brain, tank: boolean): Placement | null {
    if (!p.team) return null;
    if (this.room.state.battleMode === "war") return this.warSpot(id, p, b, tank);
    const s = this.room.state;
    const leaderId = this.leaderOf(p.team);
    const order = this.orders.get(p.team);
    const leader = leaderId && leaderId !== id ? s.players.get(leaderId) : undefined;
    let ax: number;
    let az: number;
    let rot: number;
    if (order && order.kind !== "follow") {
      ax = order.x;
      az = order.z;
      rot = order.rot;
    } else if (leader) {
      ax = leader.x;
      az = leader.z;
      rot = leader.rotY;
    } else return null;
    const [u, v] = tank ? TANK_SLOT : SLOTS[b.slot % SLOTS.length]!;
    const c = Math.cos(rot);
    const sn = Math.sin(rot);
    const x = ax + c * u + sn * v;
    const z = az - sn * u + c * v;
    return { x, z, far: Math.hypot(x - p.x, z - p.z), kind: "open", threat: NaN };
  }

  /**
   * Hướng đi (vector đơn vị) để tới (gx, gz) theo lưới dẫn đường: gần, hay đi thẳng được thì đi thẳng; không thì tìm
   * đường A* (trong hạn mức của nhịp, hết hạn mức thì tạm đi thẳng, nhịp sau tìm). null khi đã tới nơi.
   */
  private steer(p: PlayerState, b: Brain, gx: number, gz: number, k = DANGER_K): [number, number] | null {
    // Đang kẹt: lùi ra chỗ trống gần đó trước đã.
    if (b.unstick > 0) {
      // Tới chỗ trống rồi thì thôi lùi, tìm đường lại. Không thì steer trả null, stepMove thoát sớm trước khi đếm
      // unstick và máy đứng im mãi tại đó (harness bot: lỗi kẹt lớn nhất).
      if (Math.hypot(b.ux - p.x, b.uz - p.z) < 0.9) {
        b.unstick = 0;
        b.replan = true;
      } else {
        // Lùi thẳng ra chỗ trống gần (4–9 m), giữ nguyên đường cũ để lát nữa đi tiếp, khỏi tìm A* lại.
        const ux = b.ux - p.x;
        const uz = b.uz - p.z;
        const ud = Math.hypot(ux, uz);
        return [ux / ud, uz / ud];
      }
    }
    const dx = gx - p.x;
    const dz = gz - p.z;
    const d = Math.hypot(dx, dz);
    if (d < 0.9) return null;
    // Chiến trường: cứ điểm bên kia sông thì đi qua cầu, khúc cạn gần nhất trước (đường tìm ngắn hơn hẳn).
    const route = this.room.map.war?.route;
    if (route) {
      const via = route(p.x, p.z, gx, gz, (x, z) => deckTop(this.room.map.index, x, z) > -Infinity);
      gx = via.x;
      gz = via.z;
    }
    const nav = this.nav();
    const path = b.path;
    let moved = !path || Math.hypot(gx - b.pgx, gz - b.pgz) > Math.max(3, d * 0.15);
    // Đích dời ít (chỗ nấp mới gần chỗ cũ) mà đoạn cuối đường cũ đi thẳng tới được: sửa đoạn cuối, khỏi tìm A* lại
    // (tìm lại là phần tốn CPU nhất của máy).
    if (moved && path && !b.replan && path.length > 1 && b.pathI < path.length - 1) {
      const end = path[path.length - 1]!;
      const prev = path[path.length - 2]!;
      if (Math.hypot(gx - end.x, gz - end.z) < Math.max(10, d * 0.3)) {
        const g = { x: gx, z: gz };
        const fixed = nav.clearLine(prev.x, prev.z, gx, gz) ? [...path.slice(b.pathI, -1), g] : nav.clearLine(end.x, end.z, gx, gz) ? [...path.slice(b.pathI), g] : null;
        if (fixed) {
          b.path = fixed;
          b.pathI = 0;
          b.pgx = gx;
          b.pgz = gz;
          moved = false;
        }
      }
    }
    // Vừa lùi ra khỏi chỗ kẹt (chưa kẹt lặp lại): đi tiếp đường cũ từ điểm gần nhất nhìn thẳng tới được.
    if (b.replan && !moved && path && b.stuckN < 3) {
      for (let j = Math.min(path.length - 1, b.pathI + 3); j >= b.pathI; j--) {
        if (!nav.clearLine(p.x, p.z, path[j]!.x, path[j]!.z)) continue;
        b.pathI = j;
        b.replan = false;
        break;
      }
    }
    if (moved || b.replan || b.pathI >= b.path!.length) {
      const danger = this.room.state.battleMode === "war" && p.team ? this.dangerOf(p.team) : null;
      // Đi thẳng được mà không băng qua chỗ đồng đội vừa gục thì đi thẳng; không thì tìm đường có tính nguy hiểm.
      if (d < 4 || (nav.clearLine(p.x, p.z, gx, gz) && (!danger || d < 15 || danger.lineMax(p.x, p.z, gx, gz) < 0.5))) {
        b.path = [{ x: gx, z: gz }];
      } else if (this.planLeft > 1500) {
        const before = nav.expanded;
        // Đích vừa tìm không tới (thường là chỗ bị cô lập bên kia hào, sông): 8 s sau đó chỉ tìm ngắn, khỏi duyệt tràn
        // cả hạn mức lần nữa; đích xa thật thì đi hết đoạn cũ rồi tìm ngắn tiếp vẫn tới.
        const failed = this.time - b.failT < 8 && Math.hypot(gx - b.failX, gz - b.failZ) < 4;
        const found = nav.findPath(p.x, p.z, gx, gz, Math.min(failed ? 800 : 3500, this.planLeft), this.pathCost(p.team, k));
        this.planLeft -= nav.expanded - before;
        const last = found?.[found.length - 1];
        if (!last || Math.hypot(last.x - gx, last.z - gz) > 5) {
          if (!failed) b.failT = this.time;
          b.failX = gx;
          b.failZ = gz;
        }
        b.path = found && found.length ? found : [{ x: gx, z: gz }];
      } else return [dx / d, dz / d];
      b.pathI = 0;
      b.pgx = gx;
      b.pgz = gz;
      b.replan = false;
    }
    const pts = b.path!;
    let wp = pts[b.pathI]!;
    while (b.pathI < pts.length - 1 && Math.hypot(wp.x - p.x, wp.z - p.z) < 1.2) wp = pts[++b.pathI]!;
    const wx = wp.x - p.x;
    const wz = wp.z - p.z;
    const wd = Math.hypot(wx, wz);
    if (wd < 0.6) {
      // Tới cuối đường mà chưa tới đích (đường tìm dở vì hết hạn mức): tìm tiếp.
      b.pathI = pts.length;
      return d > 1.5 ? [dx / d, dz / d] : null;
    }
    return [wx / wd, wz / wd];
  }

  /**
   * Bước đi một nhịp theo hướng (mx, mz): tránh tường, nước sâu; vướng thì thử lách sang hai bên; đi mãi không nhích
   * được thì tìm đường lại, vẫn kẹt thì lùi ra chỗ trống gần đó.
   */
  private stepMove(p: PlayerState, b: Brain, mx: number, mz: number, speed: number, dt: number) {
    const room = this.room;
    if (!mx && !mz) {
      p.moving = false;
      b.progT = 0;
      b.progX = p.x;
      b.progZ = p.z;
      return;
    }
    const base = Math.atan2(mx, mz);
    let stepped = false;
    const solid = this.nav().index;
    // Đang vượt bao cát thì chậm lại.
    if (insideBox(room.map.index, p.x, this.height(p.x, p.z) + 0.9, p.z, 0.35)) speed *= 0.6;
    // Kẹt lâu (lọt xuống hố giữa bao cát, bờ đất): cho trèo bậc cao hơn (như người chơi nhảy lên).
    const climb = b.stuckN >= 3 ? 1.4 : 0.8;
    // Thử cả ±90°: trượt dọc tường/rào thay vì húc vào.
    for (const off of [0, 0.5, -0.5, 1.0, -1.0, 1.57, -1.57]) {
      const a = base + off;
      const nx = p.x + Math.sin(a) * speed * dt;
      const nz = p.z + Math.cos(a) * speed * dt;
      const ny = this.height(nx, nz);
      // Lội được khúc cạn (nước tới gối), nước sâu thì không.
      // Nước sâu thì không xuống; lỡ rơi xuống (cầu sập) thì vẫn đi ra được.
      if ((ny < WATER_LEVEL - 0.7 && ny < p.y - 0.01) || ny - p.y > climb || insideBox(solid, nx, ny + 0.9, nz, 0.35)) continue;
      p.x = nx;
      p.z = nz;
      // Trong chỗ bao cát thấp: nhấc người lên mặt bao (máy khác thấy trèo qua).
      p.y = insideBox(room.map.index, nx, ny + 0.9, nz, 0.35) ? ny + 0.7 : ny;
      stepped = true;
      break;
    }
    p.moving = stepped;
    if (b.unstick > 0) b.unstick -= dt;
    // Đo tiến độ mỗi 1,2 giây.
    b.progT += dt;
    if (b.progT < 1.2) return;
    const moved = Math.hypot(p.x - b.progX, p.z - b.progZ);
    b.progT = 0;
    b.progX = p.x;
    b.progZ = p.z;
    if (moved > speed * 0.25) {
      b.stuckN = 0;
      return;
    }
    b.stuckN++;
    // Một nhịp chậm (chen nhau, vừa đổi hướng) chưa đáng tìm đường lại; chậm hai nhịp liền mới tìm.
    if (b.stuckN >= 2) b.replan = true;
    // Kẹt quá lâu (~8 s, lọt hố giữa bao cát / hàng rào mà trèo cũng không ra): nhấc sang ô đi được gần nhất.
    // shortcut: dịch chuyển tức thì ≤3 m (người chơi có thể thấy giật), nên thay bằng nhảy / leo thật khi máy có động tác đó.
    const out = b.stuckN >= 6 ? this.nav().nearestWalkable(p.x, p.z, 3) : null;
    if (out && Math.hypot(out.x - p.x, out.z - p.z) > 0.3) {
      p.x = out.x;
      p.z = out.z;
      p.y = this.height(out.x, out.z);
      b.stuckN = 0;
      b.path = null;
      return;
    }
    if (b.stuckN >= 2) {
      // Kẹt thật: chọn một chỗ đi được cách 4–9 m rồi lùi ra đó, xong mới tìm đường lại.
      const a = Math.random() * Math.PI * 2;
      const r = 4 + Math.random() * 5;
      const spot = this.nav().nearestWalkable(p.x + Math.sin(a) * r, p.z + Math.cos(a) * r, 4);
      if (spot) {
        b.ux = spot.x;
        b.uz = spot.z;
        b.unstick = 1.6;
      }
      if (!p.team) this.pickWaypoint(b);
    }
  }

  /** Quay mặt canh gác: hướng thoáng về phía địch (tính lại vài giây một lần), quét qua lại nhẹ. */
  private guard(p: PlayerState, b: Brain, threat: number, dt: number) {
    if (this.time >= b.lookAt) {
      b.lookAt = this.time + 3 + Math.random() * 3;
      b.lookYaw = lookOut(this.tactics, p.x, p.y + (p.prone ? 0.4 : p.crouching ? 1.0 : 1.5) - 1.4, p.z, threat);
    }
    const want = b.lookYaw + Math.sin(this.time * 0.5 + b.slot) * 0.45;
    const diff = Math.atan2(Math.sin(want - p.rotY), Math.cos(want - p.rotY));
    p.rotY += diff * Math.min(1, dt * 3);
  }

  private tickSoldier(id: string, p: PlayerState, b: Brain, alive: [string, PlayerState][], dt: number) {
    const room = this.room;
    const s = room.state;
    const eyeH = p.prone ? 0.35 : p.crouching ? 1.05 : 1.55;
    const eye: [number, number, number] = [p.x, p.y + eyeH, p.z];
    // Bắn tỉa đã vào chỗ rình: nhìn xa hơn hẳn (ống ngắm 8x). Sương, mưa, đêm thì nhìn gần lại.
    const range = Math.min(this.sightCap(), (SIGHT[p.role] ?? SIGHT[""]!) * (b.tacKind === "overwatch" && p.prone ? 1.5 : 1));
    b.scan -= dt;
    if (b.scan <= 0) {
      b.scan = 0.3 + Math.random() * 0.1;
      const had = b.sees;
      this.scan(id, p, b, alive, eye, range, true, false);
      if (had && !b.sees) b.lostAt = this.time;
    }

    const target = b.target ? s.players.get(b.target) : undefined;
    const kit = p.kit;
    const war = s.battleMode === "war" && !!p.team;
    const battle = s.phase === "battle";
    const td = target ? Math.hypot(target.x - p.x, target.z - p.z) : Infinity;
    this.pickGun(p, b, td);
    const slot = isGunSlot(kit.active) ? kit.active : null;
    const def = slot ? weaponIn(kit, slot) : undefined;
    if (slot && def && magOf(kit, slot) === 0 && !kit.reloading) room.reload(id);
    b.nade -= dt;
    b.smokeCd -= dt;
    if (b.supp > 0) b.supp -= dt;
    // Giật mình (đạn vèo sát, trúng đạn): khựng ~0,2–0,4 s, quay về phía ước lượng, chưa đi chưa bắn.
    stepReflex(b.sense, dt);
    const phase = phaseOf(b.sense);
    if (phase === "freeze") {
      p.moving = false;
      p.aiming = false;
      if (!p.vehicle) p.rotY = Math.atan2(b.sense.ex - p.x, b.sense.ez - p.z);
      return;
    }

    // Vết thương (W30): đang garô hay được garô thì ngồi yên.
    if (room.wounding.aiding(id) || room.wounding.aidedBy(id)) {
      p.moving = p.aiming = false;
      p.crouching = !p.prone;
      return;
    }

    // Có RPG: thấy xe tăng địch trong tầm thì đổi sang RPG, ngắm (bù đạn rơi) rồi bắn; không thì cầm lại súng chính.
    if (canTwoHand(p.wounds) && this.antiTank(id, p, b, eye, dt, target)) return;
    // Có IGLA: thấy trực thăng địch đang bay thì ngắm giữ khoá rồi phóng tên lửa đuổi theo.
    if (canTwoHand(p.wounds) && this.antiAir(id, p, b, eye, dt, target)) return;

    let mx = 0;
    let mz = 0;
    let goal: { x: number; z: number } | null = null;
    let speed = 5;
    let faceMove = true;
    const spot = this.formationSpot(id, p, b, false);
    const order = p.team ? this.orders.get(p.team) : undefined;
    // Vu hồi thì liều hơn (ít tránh chỗ nguy hiểm), để còn vòng kịp.
    const k = war && this.team.orders.get(id)?.task === "flank" ? 1 : DANGER_K;
    const board = this.boardStep(id, p);
    // Đang đứng trong vòng cờ đi chiếm: nấp trong vòng, không lùi ra, không bỏ chạy khi còn trên 25 máu.
    const cap = war ? this.capZone(p, b) : undefined;
    const push = war && battle && !board ? this.pushSpot(id, p, b) : null;
    // Đang xông cờ cùng tổ (≥2 đồng đội trong 25 m) và còn khoẻ: không rút, không nấp theo phản xạ, không thì cả tổ ghìm
    // nhau ở đầu cầu mãi và cờ có người giữ không bao giờ bị tranh. Lẻ loi hay máu thấp vẫn nấp như cũ.
    // Đã sát cờ (trong CHARGE m) thì xông vào dù lẻ: nấp lại ngoài vòng thì không ai chiếm, không ai giằng.
    const backed = !!push && p.hp > 40 && (charging(this.objective(b), p.x, p.z) || this.team.mates(id).filter((m) => Math.hypot((s.players.get(m)?.x ?? 1e9) - p.x, (s.players.get(m)?.z ?? 1e9) - p.z) < 25).length >= 2);
    if (war && battle && !board && !(cap && p.hp > 25) && !backed) this.morale(p, b, target, td);
    const dodge = war && battle && !board ? this.dodge(p) : null;
    if (board) {
      // Lệnh lên xe: chạy tới xe (theo đường đi được), không dừng lại đấu súng.
      if (p.vehicle) return;
      goal = board;
      speed = 7.8;
      p.aiming = p.prone = p.crouching = false;
      p.aimPitch = 0;
    } else if (dodge) {
      // Lựu đạn rơi sát bên: chạy ra khỏi tầm nổ trước đã.
      goal = dodge;
      speed = 7.8;
      p.aiming = p.prone = p.crouching = false;
    } else if (b.retreat > 0) {
      // Rút lui (sau màn khói, hay tinh thần sa sút): chạy về chỗ phía sau, không đấu súng.
      b.retreat -= dt;
      goal = { x: b.rx, z: b.rz };
      speed = 7.2;
      p.aiming = p.prone = p.crouching = false;
    } else if (target && target.alive && battle && !b.sees) {
      // Mất dấu: tuỳ vai. Súng máy xả áp chế vào chỗ địch vừa nấp; tay súng ném lựu đạn vào chỗ đó; bắn tỉa nằm yên
      // rình tiếp; còn lại đi dò tới chỗ thấy lần cuối (máy theo đội không đi quá xa đội hình), súng chĩa về đó.
      const dx = b.lx - p.x;
      const dz = b.lz - p.z;
      const d = Math.hypot(dx, dz) || 1;
      p.rotY = Math.atan2(dx, dz);
      p.aimPitch = Math.atan2(b.ly + 1 - eye[1], d);
      faceMove = false;
      const since = this.time - b.lostAt;
      if (kit.frag > 0 && b.nade <= 0 && d > 7 && d < 32 && since < 5 && p.role !== "sniper") {
        this.lob(id, p, b.lx, b.ly, b.lz, "frag");
      } else if (p.role === "support" && since < 4 && d < 90 && def && slot && !kit.reloading && magOf(kit, slot) > 0) {
        p.crouching = true;
        p.aiming = true;
        this.suppress(id, b, dt, def.id, eye, b.lx, b.ly + 1, b.lz);
      } else if (p.role === "sniper" && b.tacKind === "overwatch") {
        p.aiming = true;
      } else {
        // Đi kiểm tra chỗ thấy lần cuối: súng giương sẵn (pre-aim) trong ít giây đầu.
        p.aiming = since < 5;
        p.prone = false;
        // Giữ chốt: không rời vị trí quá 12 m; tới điểm & tấn công: được truy địch xa hơn (45 m).
        const leash = spot && spot.far > (order?.kind === "hold" || spot.kind === "cover" ? 12 : order?.kind === "move" ? 45 : 30);
        const stay = cap && Math.hypot(b.lx - cap.x, b.lz - cap.z) > cap.r;
        if (!push && d > 2.5 && !leash && !stay) {
          // Chiến trường: không đi thẳng vào chỗ vừa bị bắn, vòng qua chỗ nấp từng đoạn.
          goal = (war && d > 15 && this.coverToward(p, b, b.lx, b.lz, 10)) || { x: b.lx, z: b.lz };
          speed = 4;
        } else if (!push && spot && spot.far > 3) {
          goal = spot;
          speed = 6;
          faceMove = true;
        }
      }
      // Đang phải vào cờ thì cứ tiến (vừa xả áp chế, ném lựu cũng được), không đứng rình ngoài bãi.
      if (push && !kit.reloading && this.mayAdvance(id, p, b)) {
        goal = push;
        speed = 4.8;
        p.prone = p.crouching = false;
      }
    } else if (target && target.alive && battle) {
      const dx = target.x - p.x;
      const dz = target.z - p.z;
      const d = Math.hypot(dx, dz) || 1;
      // Quay, chĩa súng theo chỗ thấy lần cuối (lần dò hay lúc bóp cò), không theo chỗ thật: khỏi bám xuyên tường.
      p.rotY = Math.atan2(b.lx - p.x, b.lz - p.z);
      p.aimPitch = Math.atan2(b.ly + (target.prone ? 0.3 : 1.1) - eye[1], Math.hypot(b.lx - p.x, b.lz - p.z) || 1);
      p.aiming = d > 25;
      faceMove = false;
      // Tư thế khi đấu súng: bắn tỉa nằm bắn từ xa, súng máy ngồi, tay súng trường né qua lại.
      const hold = p.role === "sniper" || p.role === "support" || b.tacKind === "cover";
      if (p.role === "sniper" && d > 30) {
        p.prone = true;
        p.crouching = false;
      } else if ((p.role === "support" && d > 20) || b.tacKind === "cover" || b.supp > 0) {
        p.crouching = true;
        p.prone = false;
      } else p.prone = false;
      // Nạp đạn giữa trận: ngồi thấp xuống và vào chỗ nấp gần (cả súng máy, bắn tỉa vốn đứng yên).
      if (war && kit.reloading && !p.prone) p.crouching = true;
      if (!hold || d < 15 || (war && kit.reloading)) {
        // Chiến trường: theo tầm ưa thích của súng, đánh từ chỗ nấp (áp sát, lùi, hay nấp ngay cạnh); không có chỗ nấp
        // nào mới né qua lại giữa trống.
        const c = war ? this.combatCover(p, b, target, d, def?.class, cap) : null;
        if (c && Math.hypot(c.x - p.x, c.z - p.z) > 0.8) {
          goal = c;
          speed = 4;
        } else if (c) p.crouching = true;
        else {
          b.strafe -= dt;
          if (b.strafe < -1.2) b.strafe = 1.2 * Math.random() + 0.3;
          const side = b.strafe > 0 ? 1 : -1;
          mx = (-dz / d) * side * 0.6;
          mz = (dx / d) * side * 0.6;
          speed = p.crouching ? 2 : 3;
        }
      }
      // Cờ quan trọng hơn đấu súng tầm xa: xông vào vòng, vừa đi vừa bắn (địch sát bên thì đánh cho xong).
      if (push && d > 15 && !kit.reloading && this.mayAdvance(id, p, b)) {
        goal = push;
        mx = mz = 0;
        speed = 4.5;
        p.crouching = p.prone = false;
      }
      // Máu thấp mà còn khói: ném khói chắn giữa hai bên rồi rút về phía sau.
      if (p.hp < 40 && kit.smoke > 0 && b.smokeCd <= 0 && d > 12 && !(cap && p.hp > 25)) {
        b.smokeCd = 20;
        this.lob(id, p, p.x + (dx / d) * 7, p.y, p.z + (dz / d) * 7, "smoke");
        const back = this.nav().nearestWalkable(p.x - (dx / d) * 22, p.z - (dz / d) * 22, 8);
        if (back) {
          b.retreat = 4;
          b.rx = back.x;
          b.rz = back.z;
        }
      }
      // Lựu đạn vào đám địch đứng sát nhau, hay địch nấp sau vật chắn thấp (ngồi, nằm) ở tầm ném.
      if (kit.frag > 0 && b.nade <= 0 && d > 9 && d < 30 && p.role !== "sniper" && (target.crouching || target.prone || this.crowdAround(target, p, alive) >= 1)) {
        this.lob(id, p, target.x, target.y, target.z, "frag");
      }
      if (war) this.m203(id, p, b, target, d, alive);
      // Phục kích: nấp chờ địch tới gần mới nổ súng (trừ khi đã bị bắn); bắn tỉa thì chỉ bắn xa (≥60 m) trừ khi bị bắn
      // hay địch sát bên (súng lục).
      const ambush = b.tacKind === "cover" && d > 45 && this.time - b.hurtAt > 4 && p.role !== "sniper";
      const sniperWait = war && p.role === "sniper" && d >= 25 && d < 60 && this.time - b.hurtAt > 6;
      if (b.react > 0) b.react -= dt;
      else if (def && slot && !kit.reloading && !ambush && !sniperWait) {
        const before = b.burst;
        this.shoot(id, b, dt, def.id, eye, target, d);
        if (p.role === "sniper" && b.burst !== before) b.shots++;
        // Đủ 3 loạt từ một chỗ thì đổi chỗ (nấp khác hay vòng sang sườn).
        if (b.bursts >= 3 && b.shiftT <= 0 && p.role !== "sniper" && b.tacKind !== "mg" && !push && !(cap && p.hp > 25)) {
          const sp = this.shiftSpot(p, b, target, d);
          b.bursts = 0;
          if (sp) {
            b.shiftT = 2.5 + Math.random() * 1.5;
            b.shiftX = sp.x;
            b.shiftZ = sp.z;
          }
        }
      }
    } else {
      p.aiming = false;
      const z = s.zone;
      const errand = war && battle ? this.powerJob(id, p, b, eye, dt) : null;
      const job = !errand && war && battle ? this.engineerJob(id, p, b, spot) : null;
      if (errand === "stay") {
        faceMove = false;
        p.crouching = true;
        p.prone = false;
      } else if (errand) {
        goal = errand;
        speed = 6;
        p.crouching = p.prone = false;
      } else if (job) {
        goal = job;
        speed = 6;
        p.crouching = p.prone = false;
      } else if (spot) {
        // Tới chỗ của mình (theo đội hình, theo vai); xa thì chạy; tới nơi thì đứng canh theo vai.
        if (spot.far > 2) {
          goal = spot;
          speed = spot.far > 14 ? 7.8 : spot.far > 6 ? 5.6 : 3.5;
          p.crouching = false;
          p.prone = false;
          // Gần mặt trận: đi từng chặng, cuối chặng nấp quan sát.
          const leg = war && battle ? this.bound(id, p, b, spot) : null;
          if (leg === "hold") {
            goal = null;
            p.crouching = true;
            faceMove = false;
            if (!this.coverFire(id, p, b, eye, dt)) this.guard(p, b, Number.isNaN(spot.threat) ? Math.atan2(spot.x - p.x, spot.z - p.z) : spot.threat, dt);
          } else if (leg) {
            goal = leg;
            speed = 5.6;
          }
          // Bị áp chế giữa đường: chạy vào chỗ nấp gần.
          if (b.supp > 0 && war && !backed) {
            const c = this.coverToward(p, b, b.lx, b.lz, 0);
            if (c) goal = c;
            p.crouching = true;
          }
        } else {
          faceMove = false;
          if (spot.kind === "overwatch") {
            p.prone = true;
            p.crouching = false;
          } else {
            p.prone = false;
            p.crouching = spot.kind === "cover" || order?.kind === "hold" || order?.kind === "move" || s.battleMode === "war";
          }
          const leader = s.players.get(this.leaderOf(p.team));
          // Giữ chốt (Đồng đội): mỗi máy canh một hướng, quay lưng vào giữa. Chiến trường: nhìn ra phía địch tới (súng
          // máy nhìn về phía cờ mình giữ).
          if (s.battleMode === "war") {
            const fl = spot.kind === "mg" ? s.flags.get(b.goal) : undefined;
            if (!(battle && this.coverFire(id, p, b, eye, dt))) this.guard(p, b, fl ? Math.atan2(fl.x - p.x, fl.z - p.z) : spot.threat, dt);
            if (battle) this.atSpot(id, p, b, fl);
          } else if (order?.kind === "hold" && Math.hypot(spot.x - order.x, spot.z - order.z) > 1) this.guard(p, b, Math.atan2(spot.x - order.x, spot.z - order.z), dt);
          else if (leader) p.rotY = leader.rotY + ((b.slot % 2 ? 1 : -1) * (0.4 + (b.slot >> 1) * 0.5));
        }
      } else {
        p.crouching = false;
        p.prone = false;
        // Đi về điểm đích trong vùng an toàn; tới nơi hoặc vùng đổi thì chọn điểm mới.
        const inNext = Math.hypot(b.wx - z.nx, b.wz - z.nz) < Math.max(8, z.nr * 0.8);
        if (Math.hypot(b.wx - p.x, b.wz - p.z) < 3 || (s.phase === "battle" && !inNext)) this.pickWaypoint(b);
        goal = { x: b.wx, z: b.wz };
        const outside = Math.hypot(p.x - z.x, p.z - z.z) > z.r - 5;
        // Đội trưởng máy đi chậm lại cho đội theo kịp.
        speed = outside ? 7.5 : p.team ? 4.2 : 5;
      }
      if (!b.target && !p.aiming) p.aimPitch = 0;
    }
    if (!board && !dodge && b.retreat <= 0) {
      if (!b.sees && !backed && phase === "hide") {
        // Nấp: chạy vào chỗ nấp gần theo hướng ngược đường đạn, không có thì ngồi (bắn tỉa nằm) tại chỗ rồi nhìn về hướng đó.
        let c = this.coverToward(p, b, b.sense.ex, b.sense.ez, 0);
        // Đang trong vòng cờ thì chỉ nấp chỗ còn trong vòng.
        if (c && cap && Math.hypot(c.x - cap.x, c.z - cap.z) >= cap.r) c = null;
        p.aiming = false;
        p.crouching = p.role !== "sniper";
        p.prone = p.role === "sniper";
        goal = c && Math.hypot(c.x - p.x, c.z - p.z) > 0.8 ? c : null;
        speed = 6.5;
        faceMove = !!goal;
        if (!goal) p.rotY = Math.atan2(b.sense.ex - p.x, b.sense.ez - p.z);
      } else if (!b.sees && !backed && phase === "peek") {
        // Ngó ra bắn trả: một hai loạt ngắn về phía ước lượng (lệch, không biết chỗ thật), rồi thôi.
        goal = null;
        faceMove = false;
        p.aiming = true;
        p.crouching = true;
        p.rotY = Math.atan2(b.sense.ex - p.x, b.sense.ez - p.z);
        if (def && slot && !kit.reloading && magOf(kit, slot) > 0 && b.sense.shots < 2) {
          this.suppress(id, b, dt, def.id, eye, b.sense.ex, this.height(b.sense.ex, b.sense.ez) + 1, b.sense.ez);
          if (b.burst <= 0) b.sense.shots++;
        }
      } else if (b.shiftT > 0 && target && battle) {
        // Bắn vài loạt rồi đổi chỗ: không đứng yên một chỗ bắn mãi.
        b.shiftT -= dt;
        goal = { x: b.shiftX, z: b.shiftZ };
        speed = 5.2;
      }
    }
    // Đột Kích: chạy xa qua chỗ vừa thấy địch (5 s qua), hay máu dưới 50 lúc đang đánh: bơm Adrenaline.
    if (war && battle && p.role === "rifle" && p.gear.boost <= 0 && ((goal && speed > 5 && Math.hypot(goal.x - p.x, goal.z - p.z) > 30 && this.time - b.lostAt < 5) || (b.sees && p.hp < 50)) && room.gadgets.ready(p, id, "syringe"))
      room.gadgets.botUse(id, { use: "syringe" });
    // Vừa mất chi: vào chỗ nấp rồi garô; không thì đồng đội rảnh gần đó tới buộc giúp.
    const care = battle && !dodge ? this.care(id, p, b) : null;
    if (care === "aid") {
      p.moving = p.aiming = false;
      p.crouching = !p.prone;
      return;
    }
    if (care) {
      goal = care;
      mx = mz = 0;
      speed = 6.5;
      faceMove = true;
    }
    if (p.gear.boost > 0) speed *= ADRENALINE.speed;
    if (b.supp > 0) speed = Math.min(speed, 3.5);
    if (goal) {
      const dir = this.steer(p, b, goal.x, goal.z, k);
      if (dir) {
        mx = dir[0];
        mz = dir[1];
        if (faceMove) p.rotY = Math.atan2(mx, mz);
      }
    }
    if (!canSprint(p.wounds)) speed = Math.min(speed, 5.6);
    speed *= woundSpeed(p.wounds);
    if (room.wounding.down(p)) {
      p.prone = true;
      p.crouching = false;
    }
    if (p.prone) speed = Math.min(speed, 1.2);
    // Đang bị kéo: server đặt chỗ, máy chỉ còn bắn.
    if (p.dragBy) return;
    const ox = p.x;
    const oz = p.z;
    this.stepMove(p, b, mx, mz, speed, dt);
    b.leg -= Math.hypot(p.x - ox, p.z - oz);
    // Xe tăng địch tới gần: súng không xuyên được thép, ném lựu đạn vào.
    if (b.nade <= 0 && kit.frag > 0 && battle) {
      this.throwAtTank(id, p, eye);
      if (b.nade <= 0) b.nade = 1;
    }
    // Máu thấp mà không ai bắn thì băng bó.
    if (!target && (p.hp < 60 || hurtBits(p.wounds)) && kit.bandage > 0 && !kit.healing) this.heal(id);
  }

  /**
   * Tầm nhìn tối đa của máy theo thời tiết, giờ: 3/4 tầm sương của client (DayCycle.tsx: 280 m, đêm bớt 80 m, sương mù
   * còn 24%, mưa / bão còn ~58%). Trời quang ban ngày không giới hạn gì thêm.
   */
  private sightCap(): number {
    const s = this.room.state;
    const murk = s.weather === "fog" ? 1 : s.weather === "rain" || s.weather === "storm" ? 0.55 : 0;
    const night = s.clock > 0.8 || s.clock < 0.2 ? 1 : 0;
    return 0.75 * (280 - 80 * night) * (1 - 0.76 * murk);
  }

  /** Súng lục khi địch sát bên: bắn tỉa (<25 m), hay hết đạn trong băng mà địch <10 m (khỏi nạp); xa ra thì cầm lại súng chính. */
  private pickGun(p: PlayerState, b: Brain, td: number) {
    const kit = p.kit;
    // Mất tay: chỉ còn súng lục.
    if (!canTwoHand(p.wounds)) {
      kit.active = kit.pistol ? "pistol" : "";
      return;
    }
    if (!isGunSlot(kit.active) && kit.primary1) kit.active = "primary1";
    if (!kit.pistol || !kit.primary1) return;
    const close = b.sees && td < (p.role === "sniper" ? 25 : 10);
    const pistol = weaponIn(kit, "pistol");
    if (kit.active === "primary1" && close && (p.role === "sniper" || magOf(kit, "primary1") === 0) && pistol && magOf(kit, "pistol") + ammoOf(kit, pistol.ammo) > 0) {
      kit.active = "pistol";
      kit.reloading = false;
      b.pause = 0.4;
    } else if (kit.active === "pistol" && !(b.sees && td < 16)) {
      kit.active = "primary1";
      kit.reloading = false;
    }
  }

  /** Chỗ đổi sang khi đã bắn vài loạt: thường là chỗ nấp khác, thỉnh thoảng vòng sang sườn địch (đi ngang 22 m, tiến thêm một phần). */
  private shiftSpot(p: PlayerState, b: Brain, t: PlayerState, d: number): { x: number; z: number } | null {
    const dx = t.x - p.x;
    const dz = t.z - p.z;
    const side = Math.random() < 0.5 ? 1 : -1;
    const flank = d > 25 && Math.random() < 0.3;
    if (!flank) {
      const c = this.coverToward(p, b, t.x, t.z, 2);
      if (c && Math.hypot(c.x - p.x, c.z - p.z) > 3) return c;
    }
    const k = flank ? 22 : 9;
    const fwd = flank ? d * 0.25 : 0;
    return this.nav().nearestWalkable(p.x + ((-dz * side * k + dx * fwd) / (d || 1)), p.z + ((dx * side * k + dz * fwd) / (d || 1)), 6);
  }

  /**
   * Chỗ nấp gần điểm cách mình `ahead` m về phía (tx, tz) (âm là lùi ra), địch ở hướng đó; nhớ 2,5–3,5 s (dò nhiều tia
   * nên nằm trong hạn mức chọn chỗ mỗi nhịp). null nếu không có.
   */
  private coverToward(p: PlayerState, b: Brain, tx: number, tz: number, ahead: number): { x: number; z: number } | null {
    if (this.time < b.cUntil) return Number.isNaN(b.cx) ? null : { x: b.cx, z: b.cz };
    if (this.tacLeft <= 0) return null;
    this.tacLeft--;
    const dx = tx - p.x;
    const dz = tz - p.z;
    const d = Math.hypot(dx, dz);
    const yaw = d > 0.5 ? Math.atan2(dx, dz) : p.rotY;
    const a = Math.min(ahead, d * 0.6);
    const danger = p.team ? this.dangerOf(p.team) : null;
    const c = coverNear(this.tactics, p.x + Math.sin(yaw) * a, p.z + Math.cos(yaw) * a, yaw, 8, Math.random, danger ? (x, z) => danger.at(x, z) : undefined);
    b.cUntil = this.time + 2.5 + Math.random();
    b.cx = c ? c.x : NaN;
    b.cz = c ? c.z : NaN;
    return c;
  }

  /** Chỗ nấp khi đấu súng theo tầm ưa thích của súng: gần quá thì lùi ra, xa quá thì áp sát, vừa tầm thì nấp ngay cạnh. */
  private combatCover(p: PlayerState, b: Brain, t: PlayerState, d: number, cls: string | undefined, cap?: { x: number; z: number; r: number }) {
    const [lo, hi] = PREF_RANGE[cls ?? "ar"] ?? PREF_RANGE.ar!;
    if (!cap) return this.coverToward(p, b, t.x, t.z, d < lo * b.brave ? -8 : d > hi * b.brave ? 10 : 2);
    // Trong vòng cờ đang chiếm: chỉ nấp ngay cạnh, chỗ nấp phải còn trong vòng.
    const c = this.coverToward(p, b, t.x, t.z, 2);
    return c && Math.hypot(c.x - cap.x, c.z - cap.z) < cap.r * 0.95 ? c : null;
  }

  /** Cờ mở máy được giao (đánh hay giữ): phải vào trong vòng. */
  private objective(b: Brain) {
    const f = b.goal ? this.room.state.flags.get(b.goal) : undefined;
    return f?.open ? f : undefined;
  }

  /** Cờ đó, nếu máy đã đứng trong vòng. */
  private capZone(p: PlayerState, b: Brain) {
    const f = this.objective(b);
    return f && Math.hypot(f.x - p.x, f.z - p.z) < f.r ? f : undefined;
  }

  /** Còn ở ngoài vòng cờ phải vào: điểm trong vòng để xông tới (vừa đi vừa bắn); bắn tỉa, máy có lệnh riêng thì không. */
  private pushSpot(id: string, p: PlayerState, b: Brain): { x: number; z: number } | null {
    if (p.role === "sniper" || this.commands.has(id)) return null;
    // Đang rút về tổ, hay vu hồi chưa được lệnh đánh: chưa xông.
    const o = this.team.orders.get(id);
    if (o?.rally || (o?.task === "flank" && o.via && b.viaKey !== `${o.squad}:${o.flag}`)) return null;
    const f = this.objective(b);
    if (!f || Math.hypot(f.x - p.x, f.z - p.z) < f.r * 0.8) return null;
    return Math.hypot(b.tacX - f.x, b.tacZ - f.z) < f.r * 0.9 ? { x: b.tacX, z: b.tacZ } : { x: f.x, z: f.z };
  }

  /** Toạ độ góc của máy trong vòng cờ (mỗi người trong tổ một góc, tổ khác nhau lệch nhau). */
  private sector(id: string, area: { x: number; z: number; r: number }) {
    const at = this.team.place(id);
    const a = (at.i / at.n + at.squad * 0.13) * Math.PI * 2;
    return { x: area.x + Math.cos(a) * area.r * 0.65, z: area.z + Math.sin(a) * area.r * 0.65 };
  }

  /** Theo người chơi trong tổ: đội hình sau lưng; người chơi vào vòng cờ thì toả ra các góc trong vòng. */
  private followSpot(id: string, p: PlayerState, b: Brain, order: TeamOrder): Placement | null {
    const s = this.room.state;
    const h = s.players.get(order.lead ?? "");
    if (!h) return null;
    const inside = [...s.flags].find(([, f]) => f.open && Math.hypot(f.x - h.x, f.z - h.z) <= f.r);
    b.goal = inside?.[0] ?? "";
    b.tacKind = "open";
    let at: { x: number; z: number };
    if (inside) at = this.sector(id, inside[1]);
    else {
      const [u, v] = SLOTS[this.team.place(id).i % SLOTS.length]!;
      const c = Math.cos(h.rotY);
      const sn = Math.sin(h.rotY);
      at = { x: h.x + c * u + sn * v, z: h.z - sn * u + c * v };
    }
    b.tacX = at.x;
    b.tacZ = at.z;
    const w = this.nav().nearestWalkable(at.x, at.z, 6) ?? { x: h.x, z: h.z };
    return { x: w.x, z: w.z, far: Math.hypot(w.x - p.x, w.z - p.z), kind: "open", threat: this.threatYaw(p.team, h.x, h.z) };
  }

  /** Bên vu hồi khuất hơn: ít điểm dọc đường (người → điểm vòng → cờ) nhìn thấy được từ cờ. Dò một lần cho mỗi cờ. */
  private hiddenSide(sq: SquadState, order: TeamOrder, p: PlayerState, f: { x: number; z: number }) {
    if (sq.viaFlag !== order.flag) {
      sq.viaFlag = order.flag;
      sq.goFlag = "";
      sq.waitFrom = NaN;
      const eye: [number, number, number] = [f.x, this.height(f.x, f.z) + 1.6, f.z];
      const exposed = (v: { x: number; z: number }) => {
        let n = 0;
        for (const [a, c] of [
          [p, v],
          [v, f],
        ] as const)
          for (const t of [0.25, 0.5, 0.75, 1]) {
            const x = a.x + (c.x - a.x) * t;
            const z = a.z + (c.z - a.z) * t;
            if (this.visible(eye, x, this.height(x, z) + 1.2, z)) n++;
          }
        return n;
      };
      sq.viaAlt = !!order.alt && exposed(order.alt) < exposed(order.via!);
    }
    return (sq.viaAlt && order.alt) || order.via!;
  }

  /**
   * Tới lượt nhóm mình chạy chưa. Đầu lượt: nhận chặng 10–14 m (cộng đoạn vào chỗ nấp là ≤25 m); trước mặt trống hơn
   * 20 m thì ném khói rồi chờ khói nổ, không có khói thì chờ nhóm kia nổ súng (tối đa 0,8 s).
   */
  private myTurn(id: string, p: PlayerState, b: Brain, name: string, to: { x: number; z: number }): boolean {
    const sq = this.team.state(name);
    // Nửa nhóm chạy tới nơi là đổi vai: người đang đấu súng không chạy tới để báo.
    if (stepTurn(sq, Math.ceil(this.team.count(name, sq.mover) / 2), this.time))
      this.team.log?.(name, `nhóm ${sq.mover + 1} tiến, nhóm ${2 - sq.mover} yểm trợ${sq.seen ? ` (địch thấy ở ${Math.round(sq.seen.x)}, ${Math.round(sq.seen.z)})` : ""}`);
    if (this.team.element(id) !== sq.mover) return false;
    const key = `${name}:${sq.turn}`;
    if (b.turnKey !== key) {
      b.turnKey = key;
      b.leg = 10 + Math.random() * 4;
      b.holdTill = b.cUntil = 0;
      b.legT = NaN;
      const d = Math.hypot(to.x - p.x, to.z - p.z) || 1;
      const ux = (to.x - p.x) / d;
      const uz = (to.z - p.z) / d;
      const open = this.openness();
      if (openGap((x, z) => open.dist(x, z), p.x, p.z, ux, uz) > GAP) {
        if (this.time - sq.smokeAt > 20 && this.squadSmoke(id, p, p.x + ux * 16, p.z + uz * 16)) {
          sq.smokeAt = this.time;
          sq.waitTill = this.time + 2;
          this.team.log?.(name, `ném khói che rồi mới băng bãi trống ở ${Math.round(p.x)}, ${Math.round(p.z)}`);
        } else if (this.time - sq.firedAt > 2) sq.waitTill = Math.max(sq.waitTill, sq.since + 0.8);
      }
    }
    return this.time >= sq.waitTill;
  }

  /** Ai trong tổ còn khói và đứng gần (mình trước) thì ném tới (x, z). */
  private squadSmoke(id: string, p: PlayerState, x: number, z: number): boolean {
    for (const m of [id, ...this.team.mates(id)]) {
      const q = this.room.state.players.get(m);
      if (!q?.bot || !q.alive || q.vehicle || q.kit.smoke <= 0 || Math.hypot(q.x - p.x, q.z - p.z) > 15) continue;
      this.lob(m, q, x, p.y, z, "smoke");
      return true;
    }
    return false;
  }

  /** Xông vào cờ đang còn xa mà địch ở gần: chỉ nhóm tới lượt; đã sát cờ thì cả tổ vào. */
  private mayAdvance(id: string, p: PlayerState, b: Brain): boolean {
    const o = this.team.orders.get(id);
    const f = this.objective(b);
    if (!o || !f || charging(f, p.x, p.z)) return true;
    if (!inContact(this.team.state(o.squad).seen, this.time, p.x, p.z) || !this.team.mates(id).length) return true;
    return this.myTurn(id, p, b, o.squad, f);
  }

  /**
   * Nhóm yểm trợ bắn chế áp vào chỗ đồng đội vừa thấy địch, chỉ trong lúc nhóm kia đang chạy (bắn mãi thì cả chiến
   * trường bị ghìm, không ai tiến), và chỉ khi tự mình nhìn tới chỗ đó, còn đạn dư hơn
   * một băng. Không gây sát thương, chỉ ghìm đầu.
   */
  private coverFire(id: string, p: PlayerState, b: Brain, eye: [number, number, number], dt: number): boolean {
    const o = this.team.orders.get(id);
    if (!o || p.role === "sniper") return false;
    const sq = this.team.state(o.squad);
    const e = sq.seen;
    if (!e || this.time - sq.since > 2.5 || !inContact(e, this.time, p.x, p.z) || this.team.element(id) === sq.mover) return false;
    const kit = p.kit;
    const slot = isGunSlot(kit.active) ? kit.active : null;
    const def = slot ? weaponIn(kit, slot) : undefined;
    if (!slot || !def || kit.reloading || magOf(kit, slot) === 0 || ammoOf(kit, def.ammo) <= def.mag) return false;
    const d = Math.hypot(e.x - p.x, e.z - p.z);
    if (d < 10) return false;
    const y = this.height(e.x, e.z) + 1;
    if (this.time >= b.supAt) {
      b.supAt = this.time + 1;
      b.supOk = this.visible(eye, e.x, y, e.z);
    }
    if (!b.supOk) return false;
    p.rotY = Math.atan2(e.x - p.x, e.z - p.z);
    p.aimPitch = Math.atan2(y - eye[1], d);
    p.aiming = true;
    this.suppress(id, b, dt, def.id, eye, e.x, y, e.z);
    return true;
  }

  /**
   * Đi theo chặng khi gần mặt trận. Địch ở gần (đồng đội vừa thấy, ≤70 m): một nhóm nấp yểm trợ,
   * một nhóm chạy một chặng tới chỗ nấp kế rồi đổi vai (squadTactics.ts). Chưa đụng địch (nhưng còn cách đích <60 m):
   * đi 15–25 m rồi dừng nhìn. Sát cờ đang đánh (CHARGE m) thì chạy thẳng vào. Trả về chỗ nấp phải tới, "hold" khi đang
   * nấp, null khi cứ đi tiếp tới đích.
   */
  private bound(id: string, p: PlayerState, b: Brain, spot: Placement): { x: number; z: number } | "hold" | null {
    if (p.role === "sniper" || spot.far < 10) return null;
    const o = this.team.orders.get(id);
    if (o?.task === "follow") return null;
    // Đi chiếm cờ: 25 m cuối chạy thẳng vào vòng cờ, không nấp chờ nữa.
    const f = b.goal ? this.room.state.flags.get(b.goal) : undefined;
    const near = charging(f, p.x, p.z);
    if (near && f!.owner !== p.team) {
      b.holdTill = 0;
      return null;
    }
    const danger = this.dangerOf(p.team);
    const ux = (spot.x - p.x) / spot.far;
    const uz = (spot.z - p.z) / spot.far;
    const ahead = danger.lineMax(p.x, p.z, p.x + ux * 30, p.z + uz * 30);
    const squad = !near && !!o && this.team.mates(id).length > 0 && inContact(this.team.state(o.squad).seen, this.time, p.x, p.z);
    if (squad) {
      if (!this.myTurn(id, p, b, o!.squad, spot)) {
        // Nhóm yểm trợ: vào chỗ nấp ngay cạnh. Nhóm chạy đang chờ khói / yểm trợ: đứng yên.
        const c = this.team.element(id) !== this.team.state(o!.squad).mover ? this.coverToward(p, b, spot.x, spot.z, 0) : null;
        return c && Math.hypot(c.x - p.x, c.z - p.z) > 1 ? c : "hold";
      }
    } else if (this.time < b.holdTill) return "hold";
    if (b.leg > 0) return null;
    const contact = squad || ahead > 0.25 || danger.at(p.x, p.z) > 0.25 || this.time - b.lostAt < 8;
    if (!contact && spot.far >= 60) {
      b.leg = 10;
      return null;
    }
    if (Number.isNaN(b.legT)) b.legT = this.time;
    const c = this.coverToward(p, b, spot.x, spot.z, 3);
    if (c && this.time - b.legT < 4) {
      if (Math.hypot(c.x - p.x, c.z - p.z) > 1) return c;
      if (squad) {
        this.team.state(o!.squad).arrived.add(id);
        return "hold";
      }
      b.holdTill = this.time + (contact ? 0.8 + Math.random() * 1.7 : 0.5 + Math.random() * 0.7);
      b.leg = 15 + Math.random() * 10;
      b.legT = NaN;
      return "hold";
    }
    // Không có chỗ nấp (hay tìm mãi không tới): đi chặng kế; nhóm chạy thì coi như tới nơi.
    if (squad) {
      this.team.state(o!.squad).arrived.add(id);
      return "hold";
    }
    b.leg = 15 + Math.random() * 10;
    b.legT = NaN;
    return null;
  }

  /**
   * Tinh thần = máu còn − 0,1 × đồng đội gục quanh đây trong 15 s − nguy hiểm tại chỗ + cá tính. Dưới 0,35 thì rút về
   * phía sau ~35 m (đường đi né chỗ nguy hiểm), băng bó rồi lên lại. Súng máy, bắn tỉa giữ chỗ trừ khi bị áp sát (<15 m).
   */
  private morale(p: PlayerState, b: Brain, target: PlayerState | undefined, td: number) {
    if (this.time < b.moraleAt || b.retreat > 0) return;
    b.moraleAt = this.time + 1;
    let fallen = 0;
    for (const f of this.falls) if (f.team === p.team && Math.abs(f.x - p.x) < 40 && Math.abs(f.z - p.z) < 40) fallen++;
    const m = p.hp / MAX_HP - 0.1 * fallen - Math.min(0.3, 0.1 * this.dangerOf(p.team).at(p.x, p.z)) + (b.brave - 1);
    if (m >= 0.35) return;
    if ((p.role === "support" || p.role === "sniper") && !(target && b.sees && td < 15)) return;
    const base = this.room.war.base(p.team === "red" ? "red" : "blue");
    const d = Math.hypot(base.x - p.x, base.z - p.z) || 1;
    const back = this.nav().nearestWalkable(p.x + ((base.x - p.x) / d) * 35, p.z + ((base.z - p.z) / d) * 35, 8);
    if (!back) return;
    b.retreat = 6;
    b.rx = back.x;
    b.rz = back.z;
    b.moraleAt = this.time + 14;
  }

  /** Lựu đạn đã rơi xuống đất trong 6 m quanh mình: chỗ chạy ra xa ~9 m (khỏi tầm nổ), hay null. */
  private dodge(p: PlayerState): { x: number; z: number } | null {
    for (const g of this.room.state.projectiles.values()) {
      if (g.itemId !== "frag") continue;
      const dx = p.x - g.x;
      const dz = p.z - g.z;
      const d = Math.hypot(dx, dz);
      if (d > 6 || Math.abs(g.y - p.y) > 3 || g.y - this.height(g.x, g.z) > 1.2) continue;
      const a = d > 0.3 ? Math.atan2(dx, dz) : p.rotY + Math.PI;
      return { x: p.x + Math.sin(a) * 9, z: p.z + Math.cos(a) * 9 };
    }
    return null;
  }

  /** Tới chỗ của mình (chiến trường): súng máy đặt hộp đạn (kiêm trạm hồi máu) và, nếu phía trước trống, dựng bờ bao cát về phía cờ. */
  private atSpot(id: string, p: PlayerState, b: Brain, flag: { x: number; z: number } | undefined) {
    if (p.role !== "support" || b.kitKey === b.tacKey) return;
    b.kitKey = b.tacKey;
    const g = this.room.gadgets;
    g.botUse(id, { use: "ammobox" });
    if (b.tacKind !== "mg" || !flag) return;
    const yaw = Math.atan2(flag.x - p.x, flag.z - p.z);
    if (raycastBoxes(this.room.map.index, [p.x, p.y + 0.7, p.z], [Math.sin(yaw), 0, Math.cos(yaw)], 2.2) < 2.2) return;
    p.rotY = yaw;
    g.botUse(id, { use: "sandbag" });
  }

  /**
   * Kỹ Thuật lúc rảnh (chiến trường): sửa xe tăng phe mình dưới 70% máu trong 60 m (tối đa ~6 s mỗi lần), ra sườn phục
   * kích xe tăng địch đội vừa thấy (10 s qua, trong 220 m), cài 1–2 mìn chống tăng trên hướng địch tới cờ mình giữ.
   * Trả về chỗ phải tới, hay null nếu không có việc.
   */
  /** Máy phát của khu (W32): phe công ở gần thì thỉnh thoảng bắn hỏng, phe giữ cờ ở gần thì tới sửa. */
  private powerJob(id: string, p: PlayerState, b: Brain, eye: [number, number, number], dt: number): { x: number; z: number } | "stay" | null {
    const room = this.room;
    const power = room.map.war?.power;
    if (!power || this.orderOf(id)) return null;
    const { gen } = power;
    const d = Math.hypot(gen.x - p.x, gen.z - p.z);
    const mine = room.state.flags.get(power.flag)?.owner === p.team;
    if (room.power.out) {
      if (!mine || d >= 20) return null;
      if (d > POWER.reach) return this.nav().nearestWalkable(gen.x, gen.z, 4);
      room.power.repair(id, true);
      return "stay";
    }
    if (mine || d >= 40 || d < 2 || !room.power.botMayCut) return null;
    const slot = isGunSlot(p.kit.active) ? p.kit.active : null;
    const def = slot ? weaponIn(p.kit, slot) : undefined;
    if (!def || def.class === "launcher" || p.kit.reloading || magOf(p.kit, slot!) <= 0) return null;
    const dir: [number, number, number] = [gen.x - eye[0], room.map.world.heightAt(gen.x, gen.z) + 0.7 - eye[1], gen.z - eye[2]];
    // Tia dò dừng trước vỏ máy phát, không thì chính nó che.
    const t = 1 - 1.5 / Math.hypot(...dir);
    if (!this.visible(eye, eye[0] + dir[0] * t, eye[1] + dir[1] * t, eye[2] + dir[2] * t)) return null;
    p.rotY = Math.atan2(dir[0], dir[2]);
    p.aimPitch = Math.atan2(dir[1], d);
    p.aiming = true;
    if ((b.pause -= dt) <= 0) {
      room.fire(id, def.id, eye, [dir], []);
      b.pause = 60 / def.rpm + 0.1;
    }
    return "stay";
  }

  private engineerJob(id: string, p: PlayerState, b: Brain, spot: Placement | null): { x: number; z: number } | null {
    if (p.role !== "antitank") return null;
    const s = this.room.state;
    const g = this.room.gadgets;
    if (b.fixV) {
      const v = s.vehicles.get(b.fixV);
      if (!v || v.hp <= 0 || v.hp >= vehicleSpec(v.kind).hp * 0.95 || this.time > b.fixUntil) {
        b.fixV = "";
        b.fixUntil = this.time + 10;
      } else {
        g.botUse(id, { use: "repair", target: b.fixV });
        return { x: v.x, z: v.z };
      }
    } else if (this.time > b.fixUntil) {
      for (const [vid, v] of s.vehicles) {
        if (v.hp <= 0 || v.team !== p.team || v.kind !== "tank" || v.hp >= vehicleSpec(v.kind).hp * 0.7) continue;
        const d = Math.hypot(v.x - p.x, v.z - p.z);
        if (d > 60) continue;
        b.fixV = vid;
        b.fixUntil = this.time + 6 + d / 5;
        return { x: v.x, z: v.z };
      }
    }
    const intel = this.tankIntel.get(p.team);
    if (intel && this.time - intel.t < 10 && Math.hypot(intel.x - p.x, intel.z - p.z) < 220 && (p.kit.primary1 === "rpg7" || p.kit.primary2 === "rpg7")) {
      const hx = Math.sin(intel.rot);
      const hz = Math.cos(intel.rot);
      const side = (p.x - intel.x) * hz - (p.z - intel.z) * hx >= 0 ? 1 : -1;
      const ax = intel.x + hz * side * 80 + hx * 20;
      const az = intel.z - hx * side * 80 + hz * 20;
      if (Math.hypot(ax - p.x, az - p.z) > 5) {
        const at = this.nav().nearestWalkable(ax, az, 10);
        if (at) return at;
      }
    }
    if (Number.isNaN(b.mineX) && spot && spot.far <= 3 && b.mines < 2 && b.tacKey.endsWith(":d") && !Number.isNaN(spot.threat) && g.ready(p, id, "atmine")) {
      const f = s.flags.get(b.goal);
      const m = f && this.nav().nearestWalkable(f.x + Math.sin(spot.threat) * 25 + (Math.random() - 0.5) * 10, f.z + Math.cos(spot.threat) * 25 + (Math.random() - 0.5) * 10, 6);
      if (m) {
        b.mineX = m.x;
        b.mineZ = m.z;
      } else b.mines = 2;
    }
    if (!Number.isNaN(b.mineX)) {
      if (Math.hypot(b.mineX - p.x, b.mineZ - p.z) > 1.5) return { x: b.mineX, z: b.mineZ };
      b.mines = g.botUse(id, { use: "atmine" }) ? b.mines + 1 : 2;
      b.mineX = b.mineZ = NaN;
    }
    return null;
  }

  /** Đột Kích: phóng lựu M203 (qua khí tài như người chơi) vào địch nấp (ngồi, nằm) hay đứng cụm ở 25–55 m, 12 s một phát. */
  private m203(id: string, p: PlayerState, b: Brain, t: PlayerState, d: number, alive: [string, PlayerState][]) {
    if (p.role !== "rifle" || d < 25 || d > 55 || this.time < b.gadgetAt || !b.sees || b.react > 0) return;
    if (!(t.crouching || t.prone || this.crowdAround(t, p, alive) >= 1) || !this.room.gadgets.ready(p, id, "m203")) return;
    if (mateWithin(this.room.state.players.values(), p, p, t.x, t.z, M203.radius + 2)) return;
    const o: [number, number, number] = [p.x, p.y + 1.4, p.z];
    const flight = flightTime(M203.velocity, d);
    const err = 0.02 + d * 0.0004;
    const yaw = Math.atan2(t.x - p.x, t.z - p.z) + (Math.random() - 0.5) * 2 * err;
    const pitch = Math.atan2(t.y + 0.5 + 0.5 * 9.81 * flight * flight - o[1], d) + (Math.random() - 0.5) * err;
    const cp = Math.cos(pitch);
    b.gadgetAt = this.time + 12;
    this.room.gadgets.botUse(id, { use: "m203", o, d: [Math.sin(yaw) * cp, Math.sin(pitch), Math.cos(yaw) * cp] });
  }

  /** Số địch khác (cùng phe với `target`) đứng trong vòng 5 m quanh nó: đáng một quả lựu đạn. */
  private crowdAround(target: PlayerState, me: PlayerState, alive: [string, PlayerState][]): number {
    let n = 0;
    for (const [, o] of alive) {
      if (o === target || !this.hostile(me, o) || o.vehicle) continue;
      if (Math.abs(o.x - target.x) < 5 && Math.abs(o.z - target.z) < 5) n++;
    }
    return n;
  }

  /** Ném lựu đạn (hay khói) theo đường cầu vồng rơi đúng (tx, ty, tz), lệch chút ít theo khoảng cách. */
  private lob(id: string, p: PlayerState, tx: number, ty: number, tz: number, kind: "frag" | "smoke") {
    // Đồng đội trong tầm nổ thì không ném (nổ nay gây sát thương cả đồng đội).
    if (kind === "frag" && mateWithin(this.room.state.players.values(), p, p, tx, tz, FRAG.radius)) {
      const nb = this.brains.get(id);
      if (nb) nb.nade = 2;
      return;
    }
    const o: [number, number, number] = [p.x, p.y + 1.5, p.z];
    const dist = Math.hypot(tx - o[0], tz - o[2]);
    const err = 0.8 + dist * 0.06;
    const ax = tx + (Math.random() - 0.5) * 2 * err;
    const az = tz + (Math.random() - 0.5) * 2 * err;
    const dx = ax - o[0];
    const dz = az - o[2];
    const dy = ty + 0.3 - o[1];
    // Bay ngang ~13 m/s, trọng lực server 20 m/s²; xa thì ném cao hơn cho qua tường, mép cửa sổ.
    const T = Math.max(0.6, Math.hypot(dx, dz) / 12);
    p.rotY = Math.atan2(dx, dz);
    this.room.throwGrenade(id, kind, o, [dx / T, (dy + 0.5 * 20 * T * T) / T, dz / T]);
    const b = this.brains.get(id);
    if (b && kind === "frag") b.nade = 9 + Math.random() * 6;
  }

  /** Súng máy bắn áp chế vào chỗ địch vừa nấp (không trúng ai, chỉ ghìm đầu, người chơi thấy đạn vèo qua). */
  private suppress(id: string, b: Brain, dt: number, weaponId: string, eye: [number, number, number], x: number, y: number, z: number) {
    const def = WEAPON.get(weaponId)!;
    if (b.pause > 0) {
      b.pause -= dt;
      return;
    }
    if (b.burst <= 0) b.burst = 4 + Math.floor(Math.random() * 5);
    const a = Math.random() * Math.PI * 2;
    const spread = 0.8 + Math.random() * 1.5;
    this.room.fire(id, weaponId, eye, [[x + Math.cos(a) * spread - eye[0], y + Math.sin(a) * spread * 0.5 - eye[1], z + Math.sin(a) * spread - eye[2]]], []);
    b.burst -= 1;
    b.pause = b.burst <= 0 ? 0.5 + Math.random() * 0.5 : 60 / def.rpm;
  }

  /** Máy mang RPG bắn xe tăng địch thấy được trong tầm. Trả về true nếu lượt này đang lo bắn xe (không đi lại). */
  private antiTank(id: string, p: PlayerState, b: Brain, eye: [number, number, number], dt: number, infantry: PlayerState | undefined): boolean {
    const s = this.room.state;
    const kit = p.kit;
    const rpgSlot = kit.primary1 === "rpg7" ? "primary1" : kit.primary2 === "rpg7" ? "primary2" : "";
    if (!rpgSlot || s.phase !== "battle") return false;
    const rockets = magOf(kit, rpgSlot) + (kit.ammo.get("rocket") ?? 0);
    b.atScan -= dt;
    if (b.atScan <= 0) {
      b.atScan = 0.5 + Math.random() * 0.2;
      b.at = "";
      let bestD = 150;
      if (rockets > 0)
        for (const v of s.vehicles.values()) {
          if (v.hp <= 0 || !v.driver) continue;
          const driver = s.players.get(v.driver);
          if (!driver || !this.hostile(p, driver)) continue;
          const d = Math.hypot(v.x - p.x, v.z - p.z);
          // RPG không điều khiển: chỉ bắn trực thăng đang lơ lửng thấp (đáp, cất cánh) trong tầm gần.
          if (v.kind === "heli" && (v.y - this.height(v.x, v.z) > 10 || d > 90 || this.heliShielded(v, driver.vehicle))) continue;
          // RPG không bắn máy bay đang bay.
          if (v.kind === "jet" && v.y - this.height(v.x, v.z) > 3) continue;
          // Xe tăng trong 220 m thấy được: báo cả đội (máy chống tăng khác ra sườn phục kích), gần hơn 150 m thì bắn.
          if (d > (v.kind === "tank" && p.team ? 220 : bestD) || d < 8 || !this.visible(eye, v.x, v.y + 1.4, v.z)) continue;
          if (v.kind === "tank" && p.team) this.tankIntel.set(p.team, { x: v.x, z: v.z, rot: v.rotY, t: this.time });
          if (d > bestD) continue;
          b.at = v.driver;
          bestD = d;
        }
    }
    // Lính địch sát bên thì lo bắn người trước.
    const closeInfantry = infantry && b.sees && Math.hypot(infantry.x - p.x, infantry.z - p.z) < 25;
    const tank = b.at && !closeInfantry ? s.players.get(b.at) : undefined;
    if (!tank || !tank.alive || !tank.vehicle) {
      if (kit.active === rpgSlot && kit.primary1 && rpgSlot !== "primary1") kit.active = "primary1";
      return false;
    }
    const v = s.vehicles.get(tank.vehicle);
    if (!v) return false;
    if (kit.active !== rpgSlot) {
      kit.active = rpgSlot;
      kit.reloading = false;
      b.pause = 0.8;
    }
    const def = WEAPON.get("rpg7")!;
    const dx = v.x - p.x;
    const dz = v.z - p.z;
    const d = Math.hypot(dx, dz);
    p.rotY = Math.atan2(dx, dz);
    p.aiming = true;
    p.moving = false;
    p.crouching = true;
    p.prone = false;
    const rocketEye: [number, number, number] = [p.x, p.y + 1.2, p.z];
    // Ngẩng thêm để bù đạn rơi (đạn bay chậm, rơi nhiều ở xa), lệch chút ít theo khoảng cách.
    const flight = flightTime(def.velocity, d, def.boost);
    const drop = 0.5 * 9.81 * flight * flight;
    // Trực thăng nhỏ, chao liệng: khó trúng hơn xe tăng nhiều.
    const err = (0.012 + d * 0.00012) * (v.kind === "heli" ? 3 : 1);
    const ty = v.y + 1.2 + drop - rocketEye[1];
    const aimYaw = Math.atan2(dx, dz) + (Math.random() - 0.5) * 2 * err;
    const aimPitch = Math.atan2(ty, d) + (Math.random() - 0.5) * err;
    p.aimPitch = aimPitch;
    if (magOf(kit, rpgSlot) === 0) {
      if (!kit.reloading) this.room.reload(id);
      return true;
    }
    if (b.pause > 0) {
      b.pause -= dt;
      return true;
    }
    const cp = Math.cos(aimPitch);
    this.room.fire(id, "rpg7", rocketEye, [[Math.sin(aimYaw) * cp, Math.sin(aimPitch), Math.cos(aimYaw) * cp]], []);
    b.pause = 1.5 + Math.random();
    return true;
  }

  /**
   * Máy mang IGLA: trực thăng địch đang bay trong tầm, thấy được thì cầm IGLA, chĩa theo, giữ khoá (như người chơi giữ
   * tâm ngắm) tới khi khoá chín thì phóng. Lính địch sát bên thì lo bắn người trước. Trả về true khi đang lo việc này.
   */
  private antiAir(id: string, p: PlayerState, b: Brain, eye: [number, number, number], dt: number, infantry: PlayerState | undefined): boolean {
    const s = this.room.state;
    const kit = p.kit;
    const slot = kit.primary1 === "igla" ? "primary1" : kit.primary2 === "igla" ? "primary2" : "";
    if (!slot || s.phase !== "battle") return false;
    const missiles = magOf(kit, slot) + (kit.ammo.get("missile") ?? 0);
    const air = this.room.vehicles.air;
    b.atScan -= dt;
    if (b.atScan <= 0) {
      b.atScan = 0.5 + Math.random() * 0.2;
      b.at = "";
      if (missiles > 0)
        for (const [vid, v] of s.vehicles) {
          if ((v.kind !== "heli" && v.kind !== "jet") || v.hp <= 0 || !v.driver) continue;
          const driver = s.players.get(v.driver);
          // Máy chỉ khoá trong tầm gần hơn người (260 m), không đụng trực thăng còn trong vùng trời nhà, và mỗi trực
          // thăng chỉ một máy khoá cùng lúc (không bị cả chục tên lửa từ khắp nơi bay tới một lúc).
          if (!driver || !this.hostile(p, driver) || Math.hypot(v.x - p.x, v.z - p.z) > BOT_AA_RANGE || this.heliShielded(v, vid)) continue;
          const claim = this.aaClaim.get(vid);
          if (claim && claim.by !== id && claim.until > this.time) continue;
          const was = kit.active;
          kit.active = slot;
          const ok = air.canLock(id, vid);
          kit.active = was;
          if (ok) {
            b.at = vid;
            this.aaClaim.set(vid, { by: id, until: this.time + 6 });
            break;
          }
        }
    }
    const closeInfantry = infantry && b.sees && Math.hypot(infantry.x - p.x, infantry.z - p.z) < 25;
    const v = b.at && !closeInfantry ? s.vehicles.get(b.at) : undefined;
    if (!v || v.hp <= 0) {
      if (kit.active === slot && kit.primary1 && slot !== "primary1") kit.active = "primary1";
      return false;
    }
    if (kit.active !== slot) {
      kit.active = slot;
      kit.reloading = false;
    }
    const dx = v.x - p.x;
    const dz = v.z - p.z;
    const d = Math.hypot(dx, dz);
    const o: [number, number, number] = [p.x, p.y + 1.55, p.z];
    p.rotY = Math.atan2(dx, dz);
    p.aimPitch = Math.atan2(v.y + 1.2 - o[1], d);
    p.aiming = true;
    p.moving = false;
    p.crouching = false;
    p.prone = false;
    if (magOf(kit, slot) === 0) {
      if (!kit.reloading) this.room.reload(id);
      return true;
    }
    air.lock(id, b.at);
    if (air.lockReadyFor(id)) {
      const cp = Math.cos(p.aimPitch);
      this.room.fire(id, "igla", o, [[Math.sin(p.rotY) * cp, Math.sin(p.aimPitch), Math.cos(p.rotY) * cp]], []);
      if (p.team) this.aaSeen.push({ team: p.team, x: p.x, z: p.z, t: this.time });
      // Bắn xong thì giữ lượt khoá trực thăng này thêm một lúc (máy khác không khoá tiếp ngay), tự mình nghỉ lâu.
      this.aaClaim.set(b.at, { by: id, until: this.time + 14 });
      b.atScan = 12 + Math.random() * 6;
      b.at = "";
    }
    return true;
  }

  /** Ném lựu đạn vào xe tăng địch gần nhất trong tầm ném (thấy được): tính quỹ đạo cầu vồng rơi đúng chỗ xe. */
  private throwAtTank(id: string, p: PlayerState, eye: [number, number, number]) {
    const s = this.room.state;
    let best: { x: number; y: number; z: number } | null = null;
    let bestD = 26;
    for (const v of s.vehicles.values()) {
      if (v.hp <= 0 || !v.driver) continue;
      const driver = s.players.get(v.driver);
      if (!driver || !this.hostile(p, driver)) continue;
      const d = Math.hypot(v.x - p.x, v.z - p.z);
      if (d > bestD || d < 6) continue;
      if (!this.visible(eye, v.x, v.y + 1.5, v.z)) continue;
      best = v;
      bestD = d;
    }
    if (!best || mateWithin(s.players.values(), p, p, best.x, best.z, FRAG.radius)) return;
    // Bay ngang ~13 m/s, trọng lực server 20 m/s²; lệch chút ít.
    const o: [number, number, number] = [p.x, p.y + 1.5, p.z];
    const tx = best.x + (Math.random() - 0.5) * 2.5;
    const tz = best.z + (Math.random() - 0.5) * 2.5;
    const dx = tx - o[0];
    const dz = tz - o[2];
    const dy = best.y + 0.6 - o[1];
    const T = Math.max(0.6, Math.hypot(dx, dz) / 13);
    p.rotY = Math.atan2(dx, dz);
    this.room.throwGrenade(id, "frag", o, [dx / T, (dy + 0.5 * 20 * T * T) / T, dz / T]);
    const b = this.brains.get(id);
    if (b) b.nade = 6 + Math.random() * 4;
  }

  /** Máy lái xe tăng: theo đội hình (hay đi lang thang), tháp pháo quay về kẻ địch thấy được, ngắm xong thì bắn. */
  private tickTanker(id: string, p: PlayerState, b: Brain, tank: { x: number; y: number; z: number; rotY: number; turret: number; pitch: number }, alive: [string, PlayerState][], dt: number) {
    const room = this.room;
    const s = room.state;
    const eye: [number, number, number] = [tank.x, tank.y + TANK.gunY + 0.4, tank.z];
    b.scan -= dt;
    if (b.scan <= 0) {
      b.scan = 0.35 + Math.random() * 0.1;
      this.scan(id, p, b, alive, eye, SIGHT.tanker!, false, true);
    }
    const target = b.sees && b.target ? s.players.get(b.target) : undefined;
    // Đi đâu: theo đội hình; không có đội trưởng thì lang thang trong vùng; đang bắn nhau thì dừng lại cho bắn trúng.
    let goal: { x: number; z: number } | null = null;
    const spot = this.formationSpot(id, p, b, true);
    if (spot) goal = spot.far > 7 ? spot : null;
    else {
      const z = s.zone;
      const inNext = Math.hypot(b.wx - z.nx, b.wz - z.nz) < Math.max(8, z.nr * 0.8);
      if (Math.hypot(b.wx - tank.x, b.wz - tank.z) < 8 || (s.phase === "battle" && !inNext)) this.pickWaypoint(b);
      goal = { x: b.wx, z: b.wz };
    }
    if (target && Math.hypot(target.x - tank.x, target.z - tank.z) < 90 && (!spot || spot.far < 40)) goal = null;
    // Đội trưởng (người chơi) đi tới sát xe: dừng lại chờ (có thể họ muốn lên lái).
    const leader = p.team ? s.players.get(this.leaderOf(p.team)) : undefined;
    if (leader && !leader.bot && Math.hypot(leader.x - tank.x, leader.z - tank.z) < 12) goal = null;
    room.vehicles.driveAI(p.vehicle, id, b, goal, target && s.phase === "battle" ? target : null, dt);
  }

  private heal(id: string) {
    const p = this.room.state.players.get(id)!;
    p.kit.bandage -= 1;
    p.hp = Math.min(75, p.hp + 15);
    this.room.wounding.bandage(p);
  }

  /** "aid": đang bắt đầu garô; toạ độ: phải đi tới đó; null: không có việc. */
  private care(id: string, p: PlayerState, b: Brain): { x: number; z: number } | "aid" | null {
    const room = this.room;
    if (unstanched(p.wounds)) {
      // Còn thấy địch thì tìm chỗ nấp trước; không có chỗ nấp thì buộc tại chỗ.
      if (b.sees || this.time - b.hurtAt < 2) {
        const c = this.coverToward(p, b, b.lx, b.lz, 0);
        if (c && Math.hypot(c.x - p.x, c.z - p.z) > 0.8) return c;
      }
      room.wounding.aid(id, id);
      return room.wounding.aiding(id) ? "aid" : null;
    }
    if (b.sees || b.target || !p.team) return null;
    for (const [mid, m] of room.state.players) {
      if (mid === id || m.team !== p.team || !m.alive || m.vehicle || !unstanched(m.wounds) || room.wounding.aiding(mid)) continue;
      const d = Math.hypot(m.x - p.x, m.z - p.z);
      const helper = room.wounding.aidedBy(mid);
      if (d > 12 || Math.abs(m.y - p.y) > 2 || (helper && helper !== id)) continue;
      if (d > WOUND.aidRange - 0.4) return { x: m.x, z: m.z };
      room.wounding.aid(id, mid);
      return room.wounding.aiding(id) ? "aid" : null;
    }
    return null;
  }

  /** Tia nhìn từ mắt tới điểm: không bị khói, nhà, xe tăng, đồi che. */
  visible(eye: [number, number, number], x: number, y: number, z: number): boolean {
    const dx = x - eye[0];
    const dy = y - eye[1];
    const dz = z - eye[2];
    const d = Math.hypot(dx, dy, dz) || 1;
    const dir: [number, number, number] = [dx / d, dy / d, dz / d];
    // Khói che tầm nhìn.
    for (const smoke of this.room.state.smokes.values()) {
      const t = (smoke.x - eye[0]) * dir[0] + (smoke.y + SMOKE_SIGHT.lift - eye[1]) * dir[1] + (smoke.z - eye[2]) * dir[2];
      if (t < 0 || t > d) continue;
      const px = eye[0] + dir[0] * t - smoke.x;
      const py = eye[1] + dir[1] * t - smoke.y - SMOKE_SIGHT.lift;
      const pz = eye[2] + dir[2] * t - smoke.z;
      // Lựu đạn vừa thổi thủng một khoảng trong khói thì nhìn xuyên qua được chỗ đó.
      if (smoke.clear > 0 && Math.hypot(px + smoke.x - smoke.cx, pz + smoke.z - smoke.cz) < SMOKE_CLEAR.radius) continue;
      if (Math.hypot(px, py, pz) < SMOKE_SIGHT.radius) return false;
    }
    // Địa hình: dò thưa từng 2,5 m trên lưới độ cao (rẻ hơn nhiều so với dò từng mét).
    const len = d - 0.5;
    for (let t = 2.5; t < len; t += 2.5) {
      if (eye[1] + dir[1] * t < this.height(eye[0] + dir[0] * t, eye[2] + dir[2] * t) + 0.1) return false;
    }
    // Thân cây cũng che (client có va chạm thân cây): nấp sau gốc cây thì máy không thấy, không bắn xuyên được.
    return raycastBoxes(this.room.map.index, eye, dir, len, true) === Infinity && raycastTrunks(this.room.map.world, eye, dir, len, this.room.map.treeDead) === Infinity;
  }

  private shoot(id: string, b: Brain, dt: number, weaponId: string, eye: [number, number, number], target: PlayerState, d: number) {
    const me = this.room.state.players.get(id);
    // Bị bom choáng loá mắt thì không bắn được.
    if (!me || me.blind > 0) return;
    const def = WEAPON.get(weaponId)!;
    if (b.pause > 0) {
      b.pause -= dt;
      return;
    }
    if (b.burst <= 0) b.burst = def.auto ? (def.class === "lmg" ? 6 : 3) + Math.floor(Math.random() * 5) : 1;
    let targetId = "";
    for (const [tid, t] of this.room.state.players) if (t === target) targetId = tid;
    const aimY = target.y + (target.prone ? 0.25 : target.crouching ? 0.8 : 1.2);
    // Dò lại tầm nhìn ngay lúc bóp cò (lần dò định kỳ cách 0,3–0,4 s): người chơi vừa lách vào sau tường, gốc cây
    // thì máy thôi bắn, thay vì xả thêm một loạt vào chỗ nấp như thể nhìn xuyên tường. Vừa dò thấy trong 0,15 s thì
    // dùng lại kết quả đó (loạt đạn súng máy khỏi dò tia mỗi phát).
    if (this.time - b.visAt > 0.15) {
      if (!this.visible(eye, target.x, aimY, target.z)) {
        b.sees = false;
        b.burst = 0;
        return;
      }
      b.visAt = this.time;
      b.lx = target.x;
      b.ly = target.y;
      b.lz = target.z;
    }
    // Đồng đội đứng chắn đường đạn: thôi bóp cò một chút.
    if (me.team)
      for (const q of this.room.state.players.values()) {
        if (q === me || !q.alive || q.team !== me.team || q.vehicle) continue;
        if (Math.abs(q.x - me.x) > d || Math.abs(q.z - me.z) > d) continue;
        if (nearSegment(q.x, q.y + 1, q.z, eye, [target.x, aimY, target.z]) < 1.2 && Math.hypot(q.x - me.x, q.z - me.z) < d - 1) {
          // Có thể bắn trúng đồng đội (nay đạn gây sát thương cả đồng đội): khựng, đổi góc sang bên rồi mới bắn.
          b.pause = 0.35;
          b.burst = 0;
          b.shiftT = 0.8;
          const side = Math.random() < 0.5 ? 1 : -1;
          const dd = Math.hypot(target.x - me.x, target.z - me.z) || 1;
          b.shiftX = me.x + (-(target.z - me.z) / dd) * side * 3;
          b.shiftZ = me.z + ((target.x - me.x) / dd) * side * 3;
          return;
        }
      }
    // Máy bắn kém dần theo khoảng cách, bắn liền nhiều phát thì kém đi (giật súng). Bắn tỉa, nằm bắn thì giữ chính xác xa hơn.
    const reach = def.class === "sniper" ? 420 : def.class === "dmr" ? 260 : 140;
    let chance = Math.max(0.05, Math.min(def.class === "sniper" ? 0.55 : 0.42, 0.5 - d / reach));
    if (me.prone || me.crouching) chance *= 1.15;
    if (target.prone) chance *= 0.6;
    else if (target.crouching) chance *= 0.8;
    if (target.moving) chance *= 0.8;
    // Vừa chạy vừa bắn thì kém đi.
    if (me.moving) chance *= 0.7;
    if (b.supp > 0) chance *= SUPPRESSED_AIM;
    chance /= woundSway(me.wounds);
    // Đổi mục tiêu, hay nghỉ bắn lâu: dò đạn lại. Súng phát một dò nhanh hơn (mỗi phát ngắm kỹ tính bằng hai).
    if (b.zeroOn !== targetId || this.time - b.zeroAt > ZERO.forget) b.zero = 0;
    chance *= zeroFactor(b.zero, d);
    b.zeroOn = targetId;
    b.zeroAt = this.time;
    b.zero += def.auto ? 1 : 2;
    const pellets = def.pellets;
    const rays: [number, number, number][] = [];
    const hits: { target: string; part: "head" | "body"; d: number; ray: number }[] = [];
    for (let k = 0; k < pellets; k++) {
      const hit = Math.random() < chance;
      const a = Math.random() * Math.PI * 2;
      const lie = target.prone && hit;
      let tx = target.x;
      let ty = aimY;
      let tz = target.z;
      if (hit) {
        tx += Math.cos(a) * 0.045 + (lie ? Math.sin(target.rotY) * 0.1 : 0);
        ty += Math.sin(a) * 0.15 * (lie ? 0.15 : 0.6);
        tz += Math.sin(a) * 0.045 + (lie ? Math.cos(target.rotY) * 0.1 : 0);
      } else {
        // Trượt sát người (0,7–1,8 m), lệch ngang đường đạn và phía trên: người bị bắn thấy vệt đạn, nghe đạn vèo.
        const miss = 0.7 + Math.random() * 1.1;
        const side = (Math.cos(a) * miss) / (Math.hypot(target.x - eye[0], target.z - eye[2]) || 1);
        tx -= (target.z - eye[2]) * side;
        tz += (target.x - eye[0]) * side;
        ty += Math.abs(Math.sin(a)) * miss * 0.6;
      }
      rays.push([tx - eye[0], ty - eye[1], tz - eye[2]]);
      if (hit) hits.push({ target: targetId, part: Math.random() < (def.class === "sniper" ? 0.18 : 0.08) ? "head" : "body", d: Math.hypot(tx - eye[0], ty - eye[1], tz - eye[2]), ray: k });
    }
    // Đầu nòng ngay trước mặt.
    this.room.fire(id, weaponId, eye, rays, hits);
    b.burst -= 1;
    if (b.burst <= 0) {
      b.pause = 0.35 + Math.random() * 0.6 + (def.auto ? 0 : 0.4);
      b.bursts++;
    } else b.pause = 60 / def.rpm;
  }

  private pickWaypoint(b: Brain) {
    const s = this.room.state;
    const z = s.zone;
    const map = this.room.map;
    const mf = map.sites.find((x) => x.kind === "minefield");
    for (let tries = 0; tries < 20; tries++) {
      const a = Math.random() * Math.PI * 2;
      const r = Math.sqrt(Math.random()) * Math.max(10, Math.min(z.nr || 150, 150) * 0.85);
      const x = (s.phase === "battle" ? z.nx : 0) + Math.cos(a) * r;
      const zz = (s.phase === "battle" ? z.nz : 0) + Math.sin(a) * r;
      if (this.height(x, zz) < 0.8 || !this.nav().walkable(x, zz)) continue;
      if (mf && Math.hypot(x - mf.x, zz - mf.z) < Math.max(mf.rx, mf.rz) + 4) continue;
      b.wx = x;
      b.wz = zz;
      return;
    }
  }
}

/** Khoảng cách từ điểm (x, y, z) tới đoạn thẳng a→b (đường đạn). */
function nearSegment(x: number, y: number, z: number, a: readonly number[], b: readonly number[]): number {
  const dx = b[0]! - a[0]!;
  const dy = b[1]! - a[1]!;
  const dz = b[2]! - a[2]!;
  const l2 = dx * dx + dy * dy + dz * dz || 1;
  const t = Math.max(0, Math.min(1, ((x - a[0]!) * dx + (y - a[1]!) * dy + (z - a[2]!) * dz) / l2));
  return Math.hypot(a[0]! + dx * t - x, a[1]! + dy * t - y, a[2]! + dz * t - z);
}

import { WAR_SQUAD, type SquadRole } from "@tentides/content";
import { newSquad, type SquadState } from "./squadTactics.ts";

// Phối hợp cấp đội cho máy chiến trường: hạn mức vai trò khi hồi sinh, chia tổ 5 người (một tổ trưởng là cờ phụ trên
// một máy, không phải lớp riêng), giao mỗi tổ một việc theo cứ điểm (đánh ~60%, giữ ~25%, vu hồi ~15%), giữ cờ vừa chiếm
// bằng vài máy súng máy / chống tăng thay vì bỏ đi. Chạy vài giây một lần (rẻ), kết quả máy đọc lại mỗi nhịp.

/** Vai trò máy bộ binh được chia theo hạn mức (lái tăng tính riêng). */
export type FieldRole = "rifle" | "support" | "antitank" | "sniper";
const FIELD: readonly FieldRole[] = ["rifle", "support", "antitank", "sniper"];

/**
 * Phần mỗi vai trò trên số đang sống (không tính lái tăng): súng máy 20% (gánh luôn việc hồi máu thay quân y), chống tăng
 * 15% (địch còn ≥2 xe tăng thì 25%), bắn tỉa 10%; đột kích lấy phần còn lại.
 */
export function roleShares(enemyTanks: number): Record<FieldRole, number> {
  const support = 0.2;
  const antitank = enemyTanks >= 2 ? 0.25 : 0.15;
  const sniper = 0.1;
  return { rifle: 1 - support - antitank - sniper, support, antitank, sniper };
}

/** Vai trò cho một máy sắp hồi sinh: vai thiếu nhiều nhất so với hạn mức, tính cả máy này (`count`: số đang sống mỗi vai). */
export function pickRole(count: Partial<Record<string, number>>, enemyTanks: number): FieldRole {
  const share = roleShares(enemyTanks);
  let total = 1;
  for (const r of FIELD) total += count[r] ?? 0;
  let best: FieldRole = "rifle";
  let bestGap = -Infinity;
  for (const r of FIELD) {
    const gap = share[r] * total - (count[r] ?? 0);
    if (gap > bestGap + 1e-9) {
      bestGap = gap;
      best = r;
    }
  }
  return best;
}

/** Danh sách `n` vai trò đầu trận theo hạn mức (chia lần lượt như hồi sinh từng người). */
export function quotaRoles(n: number, enemyTanks: number): SquadRole[] {
  const count: Record<string, number> = {};
  const out: SquadRole[] = [];
  for (let k = 0; k < n; k++) {
    const r = pickRole(count, enemyTanks);
    count[r] = (count[r] ?? 0) + 1;
    out.push(r);
  }
  return out;
}

/** Việc tổ được giao: đánh / giữ / vu hồi một cứ điểm, giữ cờ vừa chiếm, hay theo người chơi trong tổ. */
export interface TeamOrder {
  flag: string;
  task: "attack" | "defend" | "flank" | "hold" | "follow";
  /** Vu hồi: đi vòng qua điểm này trước rồi mới vào cờ (`alt`: vòng phía bên kia, máy chọn bên khuất hơn). */
  via: { x: number; z: number } | null;
  alt?: { x: number; z: number };
  /** Người chơi đang theo (task "follow"). */
  lead?: string;
  /** Tổ tan (còn dưới nửa) nhập tổ khác mà còn ở xa: rút về đây trước. */
  rally?: { x: number; z: number };
  squad: string;
  leader: boolean;
}

interface Unit {
  id: string;
  team: string;
  role: string;
  bot: boolean;
  alive: boolean;
  vehicle: string;
  x: number;
  z: number;
}
interface Flag {
  x: number;
  z: number;
  owner: string;
  blue: number;
  red: number;
  /** Mặt trận: cờ khoá (false) thì không giao việc. */
  open?: boolean;
}

/** Việc của một phe ở mặt trận (war.ts `plan`): id cờ, rỗng là không có. */
export interface TeamPlan {
  attack: string;
  guard: string;
  rear: string;
}

/** Số trong id máy ("bot17" → 17) để xếp tổ ổn định qua các lần hồi sinh. */
const num = (id: string) => Number(id.replace(/\D/g, "")) || 0;
/** Người trong tổ, tổ 5 người. */
export const SQUAD_SIZE = WAR_SQUAD;
/** Tổ còn chừng này người trở xuống thì nhập tổ khác trong `MERGE_DIST` m (tổ nhận tối đa `MERGE_CAP`). */
const UNDER = 2;
const MERGE_DIST = 80;
const MERGE_CAP = 8;

const centre = (q: readonly { x: number; z: number }[]) => ({ x: q.reduce((s, u) => s + u.x, 0) / q.length, z: q.reduce((s, u) => s + u.z, 0) / q.length });

/**
 * Phối hợp một phe (chạy 2–3 s một lần): chia máy bộ binh thành tổ 5 theo thứ tự id (tổ ổn định qua các lần hồi sinh),
 * mỗi tổ một tổ trưởng (máy còn sống đầu tiên không phải bắn tỉa). Giao việc theo cứ điểm: tổ giữ cờ đang bị đánh tỉ lệ
 * theo số địch trong cờ (tối đa ~25% số tổ), một tổ vu hồi qua làn lệch 60 m (khi có ≥6 tổ), còn lại chia ra các cờ
 * gần nhất (tổ giữ cờ đang đánh khi cờ đó còn trong nhóm gần nhất). Cờ phe vừa chiếm được giữ bằng 1 máy súng máy /
 * chống tăng (3 khi địch đã vào vòng cờ) cho tới khi chiếm cờ kế (thay kiểu bỏ cờ ngẫu nhiên).
 */
export class BotTeam {
  readonly orders = new Map<string, TeamOrder>();
  private members = new Map<string, string[]>();
  private squadOf = new Map<string, string>();
  /** Cả tổ của mỗi người, kể cả người đang gục (để hồi sinh cạnh đồng đội). */
  private family = new Map<string, string[]>();
  private elements = new Map<string, 0 | 1>();
  private states = new Map<string, SquadState>();
  private said = new Map<string, string>();
  /** Nhật ký tổ (công cụ xem, `pace --squad`). */
  log?: (squad: string, text: string) => void;
  private owners = new Map<string, string>();
  /** Cờ mỗi phe vừa chiếm (giữ tới khi chiếm cờ khác hay mất cờ này). */
  private fresh = new Map<string, string>();
  /** Cờ mỗi tổ đang đánh: giữ khi cờ còn trong nhóm cờ gần nhất (khỏi đổi qua lại khi tâm đội xê dịch, máy tìm đường lại liên tục). */
  private aim = new Map<string, string>();

  clear() {
    this.aim.clear();
    this.states.clear();
    this.elements.clear();
    this.said.clear();
    this.orders.clear();
    this.members.clear();
    this.squadOf.clear();
    this.family.clear();
    this.owners.clear();
    this.fresh.clear();
  }

  /** Đồng đội cùng tổ (còn sống, trừ chính mình). */
  mates(id: string): readonly string[] {
    const sq = this.squadOf.get(id);
    return sq ? (this.members.get(sq) ?? []).filter((m) => m !== id) : [];
  }

  /** Cả tổ của máy này, kể cả người đang gục (trừ chính nó). */
  kin(id: string): readonly string[] {
    return (this.family.get(id) ?? []).filter((m) => m !== id);
  }

  /** Trạng thái tổ `sq` (tạo lười). */
  state(sq: string): SquadState {
    let s = this.states.get(sq);
    if (!s) this.states.set(sq, (s = newSquad()));
    return s;
  }

  /** Nhóm của máy trong tổ: 0 gồm súng máy, bắn tỉa trước, 1 còn lại. */
  element(id: string): 0 | 1 {
    return this.elements.get(id) ?? 0;
  }

  /** Số người nhóm `e` của tổ. */
  count(sq: string, e: 0 | 1): number {
    return (this.members.get(sq) ?? []).filter((m) => this.element(m) === e).length;
  }

  /** Chỗ thứ mấy trong tổ, tổ mấy người (để toả ra các góc trong vòng cờ). */
  place(id: string): { i: number; n: number; squad: number } {
    const sq = this.squadOf.get(id) ?? "";
    const list = this.members.get(sq) ?? [];
    return { i: Math.max(0, list.indexOf(id)), n: Math.max(1, list.length), squad: num(sq) };
  }

  /** Có tổ đánh thẳng nào (khác `sq`) của phe vào cờ đó vừa nổ súng (3 s): tổ vu hồi được xông lên. */
  supported(sq: string, flag: string, now: number): boolean {
    const side = sq.split(":")[0]!;
    for (const o of this.orders.values())
      if (o.squad !== sq && o.flag === flag && o.task !== "flank" && o.squad.startsWith(`${side}:`) && now - this.state(o.squad).firedAt < 3) return true;
    return false;
  }

  private form(sq: string, q: readonly Unit[]) {
    this.members.set(
      sq,
      q.map((u) => u.id),
    );
    const base = (u: Unit) => (u.role === "support" || u.role === "sniper" ? 0 : 1);
    [...q].sort((a, b) => base(a) - base(b)).forEach((u, k) => this.elements.set(u.id, k < Math.ceil(q.length / 2) ? 0 : 1));
    for (const u of q) this.squadOf.set(u.id, sq);
  }

  private say(sq: string, text: string) {
    if (this.said.get(sq) === text) return;
    this.said.set(sq, text);
    this.log?.(sq, text);
  }

  tick(units: Iterable<Unit>, flags: Iterable<[string, Flag]>, sides: readonly string[], rand = Math.random, plan?: (side: string) => TeamPlan) {
    const every = [...flags];
    const flagList = every.filter(([, f]) => f.open !== false);
    for (const [fid, f] of every) {
      const was = this.owners.get(fid);
      if (was !== undefined && was !== f.owner && f.owner) this.fresh.set(f.owner, fid);
      if (was && was !== f.owner && this.fresh.get(was) === fid) this.fresh.delete(was);
      this.owners.set(fid, f.owner);
    }
    this.orders.clear();
    this.members.clear();
    this.squadOf.clear();
    this.family.clear();
    this.elements.clear();
    const all = [...units];
    for (const side of sides) {
      const roster = all.filter((u) => u.bot && u.team === side && u.role !== "tanker").sort((a, b) => num(a.id) - num(b.id));
      // Người chơi vào tổ (chia như đội trưởng tổ trên HUD, `warSquadLeader`): máy cùng tổ theo người chơi.
      const humans = all.filter((u) => !u.bot && u.team === side).sort((a, b) => (a.id < b.id ? -1 : 1));
      const claimed = new Set<string>();
      if (humans.length) {
        const order = [...humans, ...all.filter((u) => u.bot && u.team === side).sort((a, b) => num(a.id) - num(b.id))];
        for (let k = 0; k < humans.length; k += SQUAD_SIZE) {
          const chunk = order.slice(k, k + SQUAD_SIZE);
          const ids = chunk.map((u) => u.id);
          for (const u of chunk) this.family.set(u.id, ids);
          const lead = chunk.find((u) => !u.bot && u.alive && !u.vehicle);
          const q = chunk.filter((u) => u.bot && u.alive && !u.vehicle && u.role !== "tanker");
          if (!lead || !q.length) continue;
          const sq = `${side}:h${k / SQUAD_SIZE}`;
          this.form(sq, q);
          for (const u of q) {
            claimed.add(u.id);
            this.orders.set(u.id, { flag: "", task: "follow", via: null, lead: lead.id, squad: sq, leader: false });
          }
          this.say(sq, `theo người chơi ${lead.id} (${q.length} máy)`);
        }
      }
      for (let k = 0; k < roster.length; k += SQUAD_SIZE) {
        const ids = roster.slice(k, k + SQUAD_SIZE).map((u) => u.id);
        // Máy đã theo người chơi thì giữ tổ của người chơi.
        for (const id of ids) if (!this.family.has(id)) this.family.set(id, ids);
      }
      const squads: Unit[][] = [];
      roster.forEach((u, k) => {
        if (!u.alive || u.vehicle || claimed.has(u.id)) return;
        const n = Math.floor(k / SQUAD_SIZE);
        (squads[n] ??= []).push(u);
      });
      // Mã tổ theo vị trí trong danh sách (không đổi khi cả tổ khác chết hết).
      const live = squads.flatMap((q, n) => (q && q.length ? [Object.assign(q, { n })] : []));
      if (!live.length) continue;
      // Tổ còn dưới một nửa: nhập tổ gần nhất; ở xa nhau thì rút về tổ đó trước.
      const rally = new Map<string, { x: number; z: number }>();
      for (let i = live.length - 1; i >= 0; i--) {
        const q = live[i]!;
        if (q.length > UNDER || live.length < 2) continue;
        const c = centre(q);
        let host: (typeof live)[number] | undefined;
        let best = MERGE_DIST;
        for (const h of live) {
          if (h === q || h.length + q.length > MERGE_CAP) continue;
          const at = centre(h);
          const d = Math.hypot(at.x - c.x, at.z - c.z);
          if (d < best) [host, best] = [h, d];
        }
        if (!host) continue;
        if (best > 30) for (const u of q) rally.set(u.id, centre(host));
        this.say(`${side}:${q.n}`, `còn ${q.length} người, rút về nhập tổ ${side}:${host.n}`);
        host.push(...q);
        live.splice(i, 1);
      }
      let cx = 0;
      let cz = 0;
      let n = 0;
      for (const q of live)
        for (const u of q) {
          cx += u.x;
          cz += u.z;
          n++;
        }
      cx /= n;
      cz /= n;
      const enemyIn = (f: Flag) => (side === "blue" ? f.red : f.blue);
      const front = plan?.(side);
      const byId = (id: string) => flagList.find(([fid]) => fid === id);
      // Có kế hoạch mặt trận thì dồn cả đội vào một cờ; không thì chia ra các cờ gần nhất.
      const main = front ? byId(front.attack) : undefined;
      const attack = main ? [main] : flagList.filter(([, f]) => f.owner !== side).sort((a, b) => Math.hypot(a[1].x - cx, a[1].z - cz) - Math.hypot(b[1].x - cx, b[1].z - cz));
      // Cờ gần đội trước: xếp theo thứ tự cờ trên bản đồ thì hai phe chọn cờ cứu khác nhau (phe này lùi, phe kia tiến).
      const threatened = flagList.filter(([, f]) => f.owner === side && enemyIn(f) > 0).sort((a, b) => Math.hypot(a[1].x - cx, a[1].z - cz) - Math.hypot(b[1].x - cx, b[1].z - cz));
      const want = threatened.reduce((s, [, f]) => s + Math.ceil(enemyIn(f) / SQUAD_SIZE), 0);
      const nDef = attack.length ? Math.min(want, Math.max(threatened.length ? 1 : 0, Math.round(live.length * 0.25))) : live.length;
      // Vu hồi chỉ một tổ và chỉ khi đủ đông, để không kéo người khỏi mục tiêu chính.
      const nFlank = live.length >= 6 && attack.length ? 1 : 0;
      // Tổ giữ cờ giữa (đứng trong vòng) và tổ lấy cờ hậu, sau các tổ cứu cờ đang bị đánh.
      const extra: [string, TeamOrder["task"]][] = [];
      if (front?.guard && !threatened.some(([fid]) => fid === front.guard)) extra.push([front.guard, "defend"], [front.guard, "defend"]);
      if (front?.rear) extra.push([front.rear, "attack"]);
      // Đủ đông thì một tổ đánh cờ mở còn lại của địch: hai phe giằng nhau ở nhiều hơn một cờ.
      const raid = front && live.length >= 6 ? flagList.find(([fid, f]) => f.owner !== side && fid !== front.attack && fid !== front.rear) : undefined;
      if (raid) extra.push([raid[0], "attack"]);
      // Luôn còn ít nhất nửa số tổ cho mũi chính.
      extra.length = Math.min(extra.length, Math.max(0, Math.floor(live.length / 2) - nDef));
      live.forEach((q, i) => {
        const sq = `${side}:${q.n}`;
        let flag = "";
        let task: TeamOrder["task"] = "attack";
        let via: TeamOrder["via"] = null;
        let alt: TeamOrder["alt"];
        if (i < nDef && threatened.length) {
          flag = threatened[i % threatened.length]![0];
          task = "defend";
        } else if (i >= nDef && i < nDef + extra.length) {
          [flag, task] = extra[i - nDef]!;
        } else if (i < nDef + extra.length + nFlank && attack[0]) {
          const [fid, f] = attack[0];
          flag = fid;
          task = "flank";
          // Làn vu hồi: lệch 60 m sang một bên đường thẳng từ đội tới cờ, cách cờ ~50 m.
          const d = Math.hypot(f.x - cx, f.z - cz) || 1;
          const ux = (f.x - cx) / d;
          const uz = (f.z - cz) / d;
          const s = i % 2 ? 1 : -1;
          via = { x: f.x - ux * 50 - uz * 60 * s, z: f.z - uz * 50 + ux * 60 * s };
          alt = { x: f.x - ux * 50 + uz * 60 * s, z: f.z - uz * 50 - ux * 60 * s };
        } else {
          // Không có kế hoạch mặt trận: chia các tổ đánh ra nhiều cờ gần nhất (~2 tổ một cờ). Có thì attack chỉ một cờ.
          const spread = Math.min(attack.length, Math.max(2, Math.ceil((live.length - nDef - nFlank) / 2)));
          const keep = this.aim.get(sq);
          flag = keep && attack.slice(0, spread).some(([fid]) => fid === keep) ? keep : (attack[(i - nDef - nFlank) % Math.max(1, spread)]?.[0] ?? flagList[Math.floor(rand() * flagList.length)]?.[0] ?? "");
          this.aim.set(sq, flag);
        }
        if (!flag) return;
        const leader = q.find((u) => u.role !== "sniper")?.id ?? "";
        this.form(sq, q);
        for (const u of q) this.orders.set(u.id, { flag, task, via, alt, rally: rally.get(u.id), squad: sq, leader: u.id === leader });
        this.say(sq, `${task === "attack" ? "tiến đánh" : task === "defend" ? "giữ" : "vòng sườn"} cờ ${flag} (${q.length} người, tổ trưởng ${leader || "không"})`);
      });
      // Giữ cờ vừa chiếm: súng máy / chống tăng gần cờ nhất (không lấy tổ trưởng), 3 người khi địch đã vào vòng cờ, không thì 1.
      const hold = this.fresh.get(side);
      const hf = hold ? flagList.find(([fid]) => fid === hold)?.[1] : undefined;
      if (hold && hf && hf.owner === side) {
        const cand = live
          .flat()
          .filter((u) => (u.role === "support" || u.role === "antitank") && !this.orders.get(u.id)?.leader)
          .sort((a, b) => Math.hypot(a.x - hf.x, a.z - hf.z) - Math.hypot(b.x - hf.x, b.z - hf.z))
          .slice(0, enemyIn(hf) > 0 ? 3 : 1);
        for (const u of cand) this.orders.set(u.id, { ...this.orders.get(u.id)!, flag: hold, task: "hold", via: null });
      }
    }
  }
}

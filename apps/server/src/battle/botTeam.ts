import type { SquadRole } from "@tentides/content";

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

/** Việc tổ được giao: đánh / giữ / vu hồi một cứ điểm, hay giữ cờ vừa chiếm. */
export interface TeamOrder {
  flag: string;
  task: "attack" | "defend" | "flank" | "hold";
  /** Vu hồi: đi vòng qua điểm này trước rồi mới vào cờ. */
  via: { x: number; z: number } | null;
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
export const SQUAD_SIZE = 5;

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
  private owners = new Map<string, string>();
  /** Cờ mỗi phe vừa chiếm (giữ tới khi chiếm cờ khác hay mất cờ này). */
  private fresh = new Map<string, string>();
  /** Cờ mỗi tổ đang đánh: giữ khi cờ còn trong nhóm cờ gần nhất (khỏi đổi qua lại khi tâm đội xê dịch, máy tìm đường lại liên tục). */
  private aim = new Map<string, string>();

  clear() {
    this.aim.clear();
    this.orders.clear();
    this.members.clear();
    this.squadOf.clear();
    this.owners.clear();
    this.fresh.clear();
  }

  /** Đồng đội cùng tổ (còn sống, trừ chính mình). */
  mates(id: string): readonly string[] {
    const sq = this.squadOf.get(id);
    return sq ? (this.members.get(sq) ?? []).filter((m) => m !== id) : [];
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
    const all = [...units];
    for (const side of sides) {
      const roster = all.filter((u) => u.bot && u.team === side && u.role !== "tanker").sort((a, b) => num(a.id) - num(b.id));
      const squads: Unit[][] = [];
      roster.forEach((u, k) => {
        if (!u.alive || u.vehicle) return;
        const n = Math.floor(k / SQUAD_SIZE);
        (squads[n] ??= []).push(u);
      });
      // Mã tổ theo vị trí trong danh sách (không đổi khi cả tổ khác chết hết).
      const live = squads.flatMap((q, n) => (q && q.length ? [Object.assign(q, { n })] : []));
      if (!live.length) continue;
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
      const threatened = flagList.filter(([, f]) => f.owner === side && enemyIn(f) > 0);
      const want = threatened.reduce((s, [, f]) => s + Math.ceil(enemyIn(f) / SQUAD_SIZE), 0);
      const nDef = attack.length ? Math.min(want, Math.max(threatened.length ? 1 : 0, Math.round(live.length * 0.25))) : live.length;
      // Vu hồi chỉ một tổ và chỉ khi đủ đông, để không kéo người khỏi mục tiêu chính.
      const nFlank = live.length >= 6 && attack.length ? 1 : 0;
      // Tổ giữ cờ giữa (đứng trong vòng) và tổ lấy cờ hậu, sau các tổ cứu cờ đang bị đánh.
      const extra: [string, TeamOrder["task"]][] = [];
      if (front?.guard && !threatened.some(([fid]) => fid === front.guard)) extra.push([front.guard, "defend"], [front.guard, "defend"]);
      if (front?.rear) extra.push([front.rear, "attack"]);
      // Luôn còn ít nhất nửa số tổ cho mũi chính.
      extra.length = Math.min(extra.length, Math.max(0, Math.floor(live.length / 2) - nDef));
      live.forEach((q, i) => {
        const sq = `${side}:${q.n}`;
        let flag = "";
        let task: TeamOrder["task"] = "attack";
        let via: TeamOrder["via"] = null;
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
        } else {
          // Không có kế hoạch mặt trận: chia các tổ đánh ra nhiều cờ gần nhất (~2 tổ một cờ). Có thì attack chỉ một cờ.
          const spread = Math.min(attack.length, Math.max(2, Math.ceil((live.length - nDef - nFlank) / 2)));
          const keep = this.aim.get(sq);
          flag = keep && attack.slice(0, spread).some(([fid]) => fid === keep) ? keep : (attack[(i - nDef - nFlank) % Math.max(1, spread)]?.[0] ?? flagList[Math.floor(rand() * flagList.length)]?.[0] ?? "");
          this.aim.set(sq, flag);
        }
        if (!flag) return;
        const leader = q.find((u) => u.role !== "sniper")?.id ?? "";
        this.members.set(
          sq,
          q.map((u) => u.id),
        );
        for (const u of q) {
          this.squadOf.set(u.id, sq);
          this.orders.set(u.id, { flag, task, via, squad: sq, leader: u.id === leader });
        }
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

  /** Tổ trưởng: tổ đã tập hợp chưa (≥60% tổ đứng trong 25 m quanh `x, z`). */
  gathered(id: string, at: (mid: string) => { x: number; z: number } | undefined, x: number, z: number): boolean {
    const mates = this.mates(id);
    if (!mates.length) return true;
    let near = 1;
    for (const m of mates) {
      const q = at(m);
      if (q && Math.hypot(q.x - x, q.z - z) < 25) near++;
    }
    return near >= 0.6 * (mates.length + 1);
  }
}

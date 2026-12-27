// Trạng thái và luật của một tổ (sống qua các lần giao việc lại của botTeam.ts): hai nhóm thay phiên (một yểm trợ, một
// chạy chặng), chỉ biết chỗ địch mà đồng đội thật sự thấy, và đo bãi trống trước mặt. Thuần, test được.

/** Lượt của một nhóm (giây): ngắn để hai nhóm thay nhau liên tục, tối thiểu để khỏi đổi vai mỗi nhịp. */
export const TURN = { min: 1.5, max: 3.5 };
/** Chỉ đi kiểu thay phiên khi địch đồng đội thấy trong `fresh` s còn cách ≤ `dist` m; xa hơn thì cả tổ cùng tiến. */
export const CONTACT = { fresh: 5, dist: 70 };
/** Cách mép cờ được giao chừng này (m) trở vào thì cả tổ xông vào, không nấp chờ. */
export const CHARGE = 40;
/** Tổ vu hồi chờ yểm trợ tối đa (giây). */
export const FLANK_WAIT = 4;
/** Chỗ trống dài hơn chừng này (m) thì phải có khói hay yểm trợ; không vật che trong `BARE` m là trống. */
export const GAP = 20;
export const BARE = 6;

export interface SquadState {
  /** Nhóm đang chạy (0 hay 1), số lượt, lúc bắt đầu lượt, máy của nhóm chạy đã tới chỗ nấp. */
  mover: 0 | 1;
  turn: number;
  since: number;
  arrived: Set<string>;
  /** Chỗ địch một đồng đội vừa tự nhìn thấy, lúc thấy. */
  seen: { x: number; z: number; t: number } | null;
  /** Lần tổ nổ súng gần nhất, lần ném khói gần nhất, nhóm chạy đứng chờ tới lúc (giây trận). */
  firedAt: number;
  smokeAt: number;
  waitTill: number;
  /** Vu hồi: cờ đã chọn bên đi vòng và bên đó (0 = via, 1 = alt); lúc bắt đầu chờ yểm trợ; cờ đã được lệnh đánh. */
  viaFlag: string;
  viaAlt: boolean;
  waitFrom: number;
  goFlag: string;
}

export const newSquad = (): SquadState => ({ mover: 1, turn: 0, since: -99, arrived: new Set(), seen: null, firedAt: -99, smokeAt: -99, waitTill: 0, viaFlag: "", viaAlt: false, waitFrom: NaN, goFlag: "" });

/** Đổi vai khi hết giờ lượt, hay cả nhóm chạy (`movers` người) đã tới chỗ nấp. True nếu vừa đổi. */
export function stepTurn(s: SquadState, movers: number, now: number): boolean {
  const t = now - s.since;
  if (t < TURN.max && !(t >= TURN.min && s.arrived.size >= movers)) return false;
  s.mover = s.mover ? 0 : 1;
  s.turn++;
  s.since = now;
  s.arrived.clear();
  return true;
}

export function inContact(seen: SquadState["seen"], now: number, x: number, z: number): boolean {
  return !!seen && now - seen.t < CONTACT.fresh && Math.hypot(seen.x - x, seen.z - z) <= CONTACT.dist;
}

export function charging(f: { x: number; z: number; r: number } | undefined, x: number, z: number): boolean {
  return !!f && Math.hypot(f.x - x, f.z - z) < f.r + CHARGE;
}

/** Đoạn trống liền dài nhất (m) trong `len` m trước mặt: `coverDist` là khoảng cách tới vật che gần nhất. */
export function openGap(coverDist: (x: number, z: number) => number, x: number, z: number, ux: number, uz: number, len = 40): number {
  let best = 0;
  let run = 0;
  for (let t = 4; t <= len; t += 4) {
    run = coverDist(x + ux * t, z + uz * t) > BARE ? run + 4 : 0;
    best = Math.max(best, run);
  }
  return best;
}

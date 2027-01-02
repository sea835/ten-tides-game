import { POWER, inDark, parseAttachments } from "@tentides/content";
import { GAIT, type PlayerState } from "@tentides/protocol";
import type { BattleRoom } from "./BattleRoom.ts";
import { attOf, isGunSlot } from "./kit.ts";

// Điện của khu (máy phát, `war.power`) và đèn gắn súng (W32). Trạng thái đồng bộ: `FlagState.power` của cứ điểm, bit
// `GAIT.light` của người bật đèn; người vào sau cũng thấy.

/** Điện vừa bị cắt thì chừng này giây sau máy mới được phá tiếp. */
const BOT_CUT_EVERY = 180;

/** Khẩu đang cầm có đèn, người còn đứng được ngoài xe. */
function canLight(p: PlayerState): boolean {
  const slot = p.kit.active;
  return p.alive && !p.vehicle && isGunSlot(slot) && parseAttachments(attOf(p.kit, slot)).some((a) => a.slot === "light");
}

export class Power {
  private toggledAt = new Map<string, number>();
  /** Đang giữ E sửa máy phát: giây còn lại và máu lúc bắt đầu (trúng đạn thì bỏ). */
  private fixing = new Map<string, { left: number; hp: number }>();

  private time = 0;
  private botCutAt = 60;

  constructor(private readonly room: BattleRoom) {}

  /** Trận mới. */
  reset() {
    this.time = 0;
    this.botCutAt = 60 + Math.random() * 120;
    this.fixing.clear();
    this.toggledAt.clear();
  }

  get botMayCut(): boolean {
    return this.time >= this.botCutAt;
  }

  private flag() {
    const power = this.room.map.war?.power;
    return power ? this.room.state.flags.get(power.flag) : undefined;
  }

  get out(): boolean {
    return this.flag()?.power === false;
  }

  /** Máy phát hỏng. */
  cut() {
    const f = this.flag();
    if (!f || this.room.state.phase !== "battle") return;
    f.power = false;
    this.botCutAt = this.time + BOT_CUT_EVERY;
  }

  light(id: string, on: boolean) {
    const p = this.room.state.players.get(id);
    if (!p || (on && !canLight(p))) return;
    const now = Date.now();
    if (now - (this.toggledAt.get(id) ?? 0) < POWER.toggleMs) return;
    this.toggledAt.set(id, now);
    p.gait = on ? p.gait | GAIT.light : p.gait & ~GAIT.light;
  }

  private atGenerator(p: PlayerState): boolean {
    const gen = this.room.map.war?.power?.gen;
    return !!gen && p.alive && !p.vehicle && Math.hypot(p.x - gen.x, p.z - gen.z) <= POWER.reach;
  }

  repair(id: string, hold: boolean) {
    const p = this.room.state.players.get(id);
    if (!hold) this.fixing.delete(id);
    else if (p && this.out && this.atGenerator(p) && !this.fixing.has(id)) this.fixing.set(id, { left: POWER.repairSeconds, hp: p.hp });
  }

  /** Hệ số tầm thấy của máy `viewer` với người `o` (1 ngoài vùng tối hay còn điện). */
  sight(viewer: PlayerState, o: PlayerState): number {
    if (!this.out || !inDark(this.room.map.war, o.x, o.z)) return 1;
    if (o.gait & GAIT.light) return POWER.lit;
    return viewer.gait & GAIT.light ? 1 : POWER.dark;
  }

  tick(dt: number) {
    this.time += dt;
    for (const [id, fix] of this.fixing) {
      const p = this.room.state.players.get(id);
      if (!p || !this.out || !this.atGenerator(p) || p.hp < fix.hp) this.fixing.delete(id);
      else if ((fix.left -= dt) <= 0) {
        this.room.destruction.repair();
        this.flag()!.power = true;
        this.fixing.clear();
      }
    }
    const dark = this.out;
    for (const p of this.room.state.players.values()) {
      // Máy: vào khu tối thì bật, ra thì tắt.
      if (p.bot) {
        const on = dark && canLight(p) && inDark(this.room.map.war, p.x, p.z);
        if (on !== !!(p.gait & GAIT.light)) p.gait ^= GAIT.light;
      } else if (p.gait & GAIT.light && !canLight(p)) p.gait &= ~GAIT.light;
    }
  }
}

import { WEAPON, WOUND, WOUND_BITS as B, bleedLevel, canJump, canTwoHand, caliberOf, floorBelow, hitSide, insideBox, rightOf, woundSpeed, type HitZone, type WeaponDef } from "@tentides/content";
import { Messages, type CorrectMessage, type HitMessage, type PlayerState, type WoundMessage } from "@tentides/protocol";
import type { BattleRoom } from "./BattleRoom.ts";

// Vết thương (W30): bit trên PlayerState.wounds, chảy máu, mất chi, garô, kéo. Số nằm ở WOUND (content/wounds.ts).

type V3 = [number, number, number];
const HURT = B.armL | B.armR | B.legL | B.legR | B.torso;
const LOST = B.lostArmL | B.lostArmR | B.lostLegL | B.lostLegR;
/** Chi mất mà chưa garô. */
export const unstanched = (bits: number): boolean => (bits & LOST) !== 0 && (bits & B.tourniquet) === 0;
export const hurtBits = (bits: number): number => bits & HURT;

/** Nguồn đạn đủ nặng để làm mất chi (nổ xét riêng). `d`: cự ly trúng. */
export function severingGun(def: Pick<WeaponDef, "id" | "class" | "ammo" | "pellets">, d: number): boolean {
  if (def.class === "sniper" || def.id === "hmg") return true;
  if (def.class === "shotgun") return d <= WOUND.severShotgunRange;
  return def.class === "lmg" && caliberOf(def) === "heavy";
}

export interface WoundHit {
  by: string;
  weapon: string;
  zone: HitZone;
  side: -1 | 0 | 1;
  p: V3;
  d: V3;
  /** Sát thương cả đòn sau giáp. */
  amount: number;
  armor: boolean;
  /** Sát thương vào đúng chi ở `zone` (shotgun chia nhiều vùng). */
  limb?: number;
  /** Nguồn làm mất chi được. */
  sever?: boolean;
  blast?: boolean;
}

interface Rec {
  /** Máu thân còn sẽ chảy. */
  torso: number;
  /** Người gây vết mất chi (được tính điểm nếu chảy máu chết). */
  by: string;
  weapon: string;
  acc: number;
  /** Nới kiểm tốc độ: trước lúc này vẫn cho hệ số cũ. */
  graceUntil: number;
  graceSpeed: number;
  /** Máy ngã sấp tới lúc này. */
  downUntil: number;
}

const round2 = (v: V3): V3 => [Math.round(v[0] * 100) / 100, Math.round(v[1] * 100) / 100, Math.round(v[2] * 100) / 100];
const unit = (x: number, y: number, z: number): V3 => {
  const l = Math.hypot(x, y, z) || 1;
  return [x / l, y / l, z / l];
};

export class Wounding {
  private recs = new WeakMap<PlayerState, Rec>();
  /** Đang garô: người buộc → người được buộc, còn bao lâu, chỗ đứng lúc bắt đầu. */
  private aids = new Map<string, { target: string; left: number; x: number; z: number }>();
  /** Người kéo → người bị kéo. */
  private drags = new Map<string, string>();
  /** Đo cân bằng: lần trúng, lần trúng còn sống, lần mất chi. */
  stats = { hits: 0, survived: 0, severed: 0 };

  constructor(private readonly room: BattleRoom) {}

  private rec(p: PlayerState): Rec {
    let r = this.recs.get(p);
    if (!r) this.recs.set(p, (r = { torso: 0, by: "", weapon: "", acc: 0, graceUntil: 0, graceSpeed: 1, downUntil: 0 }));
    return r;
  }

  /** Hồi sinh, trận mới: lành hẳn. */
  reset(p: PlayerState) {
    p.wounds = 0;
    p.dragBy = "";
    this.recs.delete(p);
  }

  /** Người chơi nhập vào máy `from`: mang theo vết thương của nó. */
  transfer(fromId: string, toId: string) {
    const from = this.room.state.players.get(fromId);
    const to = this.room.state.players.get(toId);
    this.leave(fromId);
    this.leave(toId);
    if (!from || !to) return;
    this.reset(to);
    to.wounds = from.wounds;
    const r = this.recs.get(from);
    if (r) this.recs.set(to, { ...r, graceUntil: 0 });
  }

  /** Gục, rời phòng: thôi garô, thôi kéo hay bị kéo. */
  leave(id: string) {
    this.aids.delete(id);
    this.release(id);
    const by = this.room.state.players.get(id)?.dragBy;
    if (by) this.release(by);
  }

  // ------------------------------------------------------------------ hệ số

  /** Đang kéo người khác hay mất tay: chỉ dùng được súng lục và dao. */
  oneHanded(id: string, p: PlayerState): boolean {
    return !canTwoHand(p.wounds) || this.drags.has(id);
  }

  /** Hệ số tốc độ để server kiểm gói di chuyển (còn nới `moveGrace` giây sau khi vừa bị chậm). */
  speed(id: string, p: PlayerState, now: number): number {
    const r = this.recs.get(p);
    if (r && now < r.graceUntil) return r.graceSpeed;
    return woundSpeed(p.wounds) * (this.drags.has(id) ? WOUND.dragSpeed : 1);
  }

  private slowed(id: string, p: PlayerState, change: () => void) {
    const now = Date.now();
    const before = this.speed(id, p, now);
    change();
    const r = this.rec(p);
    r.graceUntil = 0;
    if (this.speed(id, p, now) >= before) return;
    r.graceSpeed = before;
    r.graceUntil = now + WOUND.moveGrace * 1000;
  }

  // ------------------------------------------------------------------ trúng đòn

  /** Một đòn trúng người (gọi sau `damage`, kể cả đòn hạ gục): ghi vết, báo mọi máy. */
  hit(id: string, h: WoundHit) {
    const p = this.room.state.players.get(id);
    if (!p) return;
    this.stats.hits++;
    let { zone, side } = h;
    let lost = false;
    if (p.alive) {
      this.stats.survived++;
      // Đã cụt chân từ trước, đang đi mà trúng thêm: máy ngã sấp.
      if (p.bot && p.moving && !p.swimming && !canJump(p.wounds) && h.amount >= WOUND.knockdownDamage) {
        this.rec(p).downUntil = Date.now() + WOUND.knockdownSeconds * 1000;
        p.prone = true;
        p.crouching = false;
      }
      const jugg = p.gear.jugg;
      const severOk = !jugg && this.room.state.battleMode !== "naval";
      let canSever = severOk && !!h.sever && (h.limb ?? h.amount) >= (h.blast ? WOUND.severBlast : WOUND.severDamage);
      // Nổ: chi đó đã mất rồi thì ăn sang chi loại kia.
      if (canSever && h.blast && this.has(p, zone)) zone = zone === "leg" ? "arm" : "leg";
      if (zone === "arm" || zone === "leg") {
        if (side === 0) side = 1;
        const bit = zone === "arm" ? (side < 0 ? B.armL : B.armR) : side < 0 ? B.legL : B.legR;
        const gone = zone === "arm" ? (side < 0 ? B.lostArmL : B.lostArmR) : side < 0 ? B.lostLegL : B.lostLegR;
        // Đại liên gây ~25–29/viên (dưới 60): trúng lại đúng chi đang bị thương thì mất chi đó.
        if (!canSever && severOk && !h.blast && h.weapon === "hmg" && h.sever && (p.wounds & bit) !== 0) canSever = true;
        if (canSever && !this.has(p, zone)) {
          lost = true;
          this.sever(id, p, zone, side, h);
        } else if (!h.blast || h.amount >= WOUND.blastWound) {
          if (!(p.wounds & gone)) this.slowed(id, p, () => (p.wounds |= bit));
        }
      } else if ((zone === "chest" || zone === "stomach") && !h.armor && !jugg) {
        this.rec(p).torso = WOUND.torsoBleedMax;
        p.wounds |= B.torso;
        this.level(p);
      }
    }
    const msg: WoundMessage = { id, z: zone, s: side, p: round2(h.p), d: round2(h.d), n: Math.max(0, Math.min(255, Math.round(h.amount))), ...(h.armor ? { a: 1 as const } : {}), ...(lost ? { lost: 1 as const } : {}) };
    this.room.sendWound(msg);
  }

  /** Máy vừa ngã, chưa dậy. */
  down(p: PlayerState): boolean {
    return Date.now() < (this.recs.get(p)?.downUntil ?? 0);
  }

  /** Đã mất một tay (hay một chân) rồi: mỗi loại tối đa một. */
  private has(p: PlayerState, zone: HitZone): boolean {
    return (p.wounds & (zone === "leg" ? B.lostLegL | B.lostLegR : B.lostArmL | B.lostArmR)) !== 0;
  }

  private sever(id: string, p: PlayerState, zone: "arm" | "leg", side: -1 | 0 | 1, h: WoundHit) {
    this.stats.severed++;
    const lost = zone === "arm" ? (side < 0 ? B.lostArmL : B.lostArmR) : side < 0 ? B.lostLegL : B.lostLegR;
    const hurt = zone === "arm" ? (side < 0 ? B.armL : B.armR) : side < 0 ? B.legL : B.legR;
    const r = this.rec(p);
    r.by = h.by;
    r.weapon = h.weapon;
    // Vết mới chảy lại dù đã garô chỗ khác.
    this.slowed(id, p, () => (p.wounds = (p.wounds & ~(hurt | B.tourniquet)) | lost));
    this.level(p);
    if (zone === "arm") this.dropHands(id, p);
  }

  /** Nổ: chi theo phía tâm nổ (nổ thấp ăn chân, nổ cao ăn tay). */
  blast(id: string, center: V3, by: string, weapon: string, amount: number, armor: boolean) {
    const p = this.room.state.players.get(id);
    if (!p) return;
    const [rx, rz] = rightOf(p.rotY);
    const side = (center[0] - p.x) * rx + (center[2] - p.z) * rz < 0 ? -1 : 1;
    const zone = center[1] - p.y < 0.9 ? "leg" : "arm";
    const toward = unit(center[0] - p.x, 0, center[2] - p.z);
    const pt: V3 = [p.x + toward[0] * 0.2, p.y + (zone === "leg" ? 0.5 : 1.2), p.z + toward[2] * 0.2];
    this.hit(id, { by, weapon, zone, side, p: pt, d: unit(pt[0] - center[0], pt[1] - center[1], pt[2] - center[2]), amount, armor, sever: weapon !== "collapse", blast: true });
  }

  /** Đòn không dò đạn (dao, mảnh văng): vào ngực, hướng từ `from` tới người bị. */
  strike(id: string, from: V3, by: string, weapon: string, amount: number, armor: boolean) {
    const p = this.room.state.players.get(id);
    if (!p) return;
    const pt: V3 = [p.x, p.y + (p.prone ? 0.3 : p.crouching ? 0.8 : 1.2), p.z];
    const body = { x: p.x, y: p.y, z: p.z, rotY: p.rotY, crouch: p.crouching, prone: p.prone, lean: p.lean };
    this.hit(id, { by, weapon, zone: "chest", side: hitSide(pt, body, "chest"), p: pt, d: unit(pt[0] - from[0], pt[1] - from[1], pt[2] - from[2]), amount, armor });
  }

  /** Băng bó / túi y tế: chữa vết tay chân thân, không mọc lại chi. */
  bandage(p: PlayerState) {
    p.wounds &= ~HURT;
    const r = this.recs.get(p);
    if (r) r.torso = 0;
    this.level(p);
  }

  private level(p: PlayerState) {
    const torso = this.recs.get(p)?.torso ?? 0;
    const n = unstanched(p.wounds) ? 3 : torso > WOUND.torsoBleedMax / 2 ? 2 : torso > 0 ? 1 : 0;
    if (bleedLevel(p.wounds) !== n) p.wounds = (p.wounds & ~B.bleedMask) | (n << B.bleedShift);
  }

  /** Tay không còn cầm được súng dài: cất, chuyển súng lục; đang ngồi ổ đại liên thì rời ra. */
  private dropHands(id: string, p: PlayerState) {
    if (p.vehicle && this.room.vehicles.emplacements.exposed(p) && !p.vehicle.startsWith("ship:")) this.room.vehicles.exit(id);
    const active = p.kit.active;
    if (active === "pistol" || active === "") return;
    this.room.cancelTimer(id);
    this.room.uncook(p);
    p.kit.active = p.kit.pistol ? "pistol" : "";
  }

  // ------------------------------------------------------------------ garô, kéo

  aid(id: string, targetId: string) {
    const p = this.room.state.players.get(id);
    const t = this.room.state.players.get(targetId);
    // Đích rỗng: nhả phím, bỏ dở.
    if (!targetId) return this.stopAid(id);
    if (!p || !t || !this.room.fighting() || this.aids.get(id)?.target === targetId || !this.canAid(id, p, targetId, t)) return;
    this.room.cancelTimer(id);
    this.aids.set(id, { target: targetId, left: id === targetId ? WOUND.tourniquetSelf : WOUND.tourniquetMate, x: p.x, z: p.z });
  }

  private canAid(id: string, p: PlayerState, targetId: string, t: PlayerState): boolean {
    if (!p.alive || !t.alive || p.vehicle || t.vehicle || !unstanched(t.wounds)) return false;
    return id === targetId || (this.room.friend(id, targetId) && Math.hypot(t.x - p.x, t.y - p.y, t.z - p.z) <= WOUND.aidRange);
  }

  /** Bắn, đâm, trúng đạn: bỏ dở garô. */
  stopAid(id: string) {
    this.aids.delete(id);
  }

  aiding(id: string): boolean {
    return this.aids.has(id);
  }

  /** Có ai đang garô cho người này không. */
  aidedBy(targetId: string): string {
    for (const [id, a] of this.aids) if (a.target === targetId) return id;
    return "";
  }

  drag(id: string, targetId: string) {
    const p = this.room.state.players.get(id);
    if (!p) return;
    if (!targetId) {
      this.release(id);
      if (p.dragBy) this.release(p.dragBy);
      return;
    }
    const t = this.room.state.players.get(targetId);
    if (!t || !this.room.fighting() || !p.alive || !t.alive || p.vehicle || t.vehicle || p.dragBy || t.dragBy || this.drags.has(id) || this.drags.has(targetId)) return;
    // Người kéo còn đủ chân, người bị kéo đã mất chân, cùng phe, trong tầm với.
    if (!canJump(p.wounds) || canJump(t.wounds) || !this.room.friend(id, targetId) || Math.hypot(t.x - p.x, t.z - p.z) > WOUND.dragRange || Math.abs(t.y - p.y) > 1.5) return;
    this.slowed(id, p, () => this.drags.set(id, targetId));
    t.dragBy = id;
    this.dropHands(id, p);
  }

  private release(puller: string) {
    const targetId = this.drags.get(puller);
    if (targetId === undefined) return;
    this.drags.delete(puller);
    const t = this.room.state.players.get(targetId);
    if (!t || t.dragBy !== puller) return;
    t.dragBy = "";
    // Trả quyền đi lại đúng từ chỗ server đặt.
    this.room.clientOf(targetId)?.send(Messages.correct, { x: t.x, y: t.y, z: t.z } satisfies CorrectMessage);
  }

  // ------------------------------------------------------------------ mỗi nhịp

  tick(dt: number) {
    const s = this.room.state;
    for (const [puller, targetId] of this.drags) {
      const p = s.players.get(puller);
      const t = s.players.get(targetId);
      const dist = p && t ? Math.hypot(t.x - p.x, t.z - p.z) : Infinity;
      if (!this.room.fighting() || !p?.alive || !t?.alive || p.vehicle || t.vehicle || dist > WOUND.dragBreak || !canJump(p.wounds) || canJump(t.wounds)) {
        this.release(puller);
        continue;
      }
      // Lết theo sau như bị nắm áo: giữ cách tối đa 1,1 m theo hướng đang nằm.
      if (dist > 1.1) {
        const x = p.x + ((t.x - p.x) / dist) * 1.1;
        const z = p.z + ((t.z - p.z) / dist) * 1.1;
        const floor = floorBelow(this.room.map, x, p.y + 0.6, z);
        const y = Math.abs(floor - p.y) > 1.2 ? p.y : floor;
        // Vướng tường thì dồn về sát người kéo.
        const blocked = insideBox(this.room.map.index, x, y + 0.5, z, 0.15);
        t.x = blocked ? p.x : x;
        t.y = blocked ? p.y : y;
        t.z = blocked ? p.z : z;
        t.moving = true;
      } else t.moving = false;
    }
    for (const [id, a] of this.aids) {
      const p = s.players.get(id);
      const t = s.players.get(a.target);
      if (!p || !t || !this.room.fighting() || !this.canAid(id, p, a.target, t) || (!p.dragBy && Math.hypot(p.x - a.x, p.z - a.z) > 0.5)) {
        this.aids.delete(id);
        continue;
      }
      a.left -= dt;
      if (a.left > 0) continue;
      this.aids.delete(id);
      t.wounds |= B.tourniquet;
      this.level(t);
    }
    for (const [id, p] of s.players) {
      if (!p.alive || (!p.wounds && !this.drags.has(id))) continue;
      if (this.oneHanded(id, p)) this.dropHands(id, p);
      if (s.phase === "battle") this.bleed(id, p, dt);
    }
  }

  private bleed(id: string, p: PlayerState, dt: number) {
    if (!bleedLevel(p.wounds)) return;
    const r = this.rec(p);
    r.acc += dt;
    if (r.acc < 1 - 1e-6) return;
    r.acc -= 1;
    if (unstanched(p.wounds)) p.hp = Math.max(0, p.hp - WOUND.limbBleed);
    if (r.torso > 0) {
      // Vết thân không tự giết.
      if (p.hp > WOUND.torsoFloor) p.hp -= WOUND.torsoBleed;
      r.torso -= WOUND.torsoBleed;
      if (r.torso <= 0) p.wounds &= ~B.torso;
    }
    this.level(p);
    if (p.hp > 0) return;
    const { by, weapon } = r;
    const friendly = this.room.friend(by, id);
    // `kill` lo điểm và phạt bắn nhầm, một lần duy nhất.
    this.room.kill(id, by, weapon || "bleed", false);
    if (by && by !== id) this.room.clientOf(by)?.send(Messages.hit, { kind: "kill", armor: false, amount: 0, ...(friendly ? { friendly: 1 as const } : {}) } satisfies HitMessage);
  }
}

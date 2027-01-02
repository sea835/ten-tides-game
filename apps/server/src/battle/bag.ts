import { ATTACHMENTS, WOUND, attachmentFits, sightFits, type AttachmentId } from "@tentides/content";
import type { BagActMessage, KitState } from "@tentides/protocol";
import type { BattleRoom } from "./BattleRoom.ts";
import { REJECTS, type RejectDef } from "./rejects.ts";
import { bagOf, partOf, setPart, weaponIn, type GunSlot, type Part } from "./kit.ts";

// Thao tác túi đồ (W30). Túi nằm trong kit.ts (theo hành trang); ở đây chỉ lắp, tháo, đổi, vứt.
// Không món nào rời chỗ trước khi hết giờ lắp, nên gục, rớt mạng, dồn lệnh giữa chừng không mất, không nhân đôi.

function fits(kit: KitState, slot: GunSlot, code: string): boolean {
  const def = weaponIn(kit, slot);
  const [kind, arg = ""] = code.split(":");
  return !!def && (kind === "sight" ? sightFits(arg, def) : attachmentFits(arg, def));
}

const partFor = (code: string): Part => (code.startsWith("sight:") ? "sight" : ATTACHMENTS[code.slice(4) as AttachmentId].slot);

type Op = Exclude<BagActMessage, { op: "drop" | "equip" }> | { op: "equip"; code: string; slot: GunSlot };

/** Kiểm thao tác theo hành trang lúc này; trả về việc phải làm khi hết giờ, hay lý do không làm được. */
function plan(kit: KitState, m: Op): { part: Part; run: () => void } | RejectDef {
  const bag = bagOf(kit);
  if (m.op === "equip") {
    if (!bag.includes(m.code) || !fits(kit, m.slot, m.code)) return REJECTS.bagCannot;
    const part = partFor(m.code);
    if (partOf(kit, m.slot, part) === m.code) return REJECTS.bagCannot;
    return {
      part,
      run: () => {
        bag.splice(bag.indexOf(m.code), 1);
        const old = setPart(kit, m.slot, part, m.code);
        if (old) bag.push(old);
      },
    };
  }
  if (m.op === "unequip") {
    if (!partOf(kit, m.slot, m.part)) return REJECTS.bagCannot;
    if (bag.length >= WOUND.bagSize) return REJECTS.bagFull;
    return { part: m.part, run: () => void bag.push(setPart(kit, m.slot, m.part, "")) };
  }
  const a = partOf(kit, m.from, m.part);
  const b = partOf(kit, m.to, m.part);
  if (!a || a === b || m.from === m.to || !fits(kit, m.to, a)) return REJECTS.bagCannot;
  const back = !!b && fits(kit, m.from, b);
  if (b && !back && bag.length >= WOUND.bagSize) return REJECTS.bagFull;
  return {
    part: m.part,
    run: () => {
      setPart(kit, m.from, m.part, back ? b : "");
      setPart(kit, m.to, m.part, a);
      if (b && !back) bag.push(b);
    },
  };
}

/** Mỗi `bagAct` đều có trả lời: kit / `bag` đổi, hay `rejected` (từ chối ngay, hoặc bị ngắt giữa chừng). */
export function bagAct(room: BattleRoom, id: string, m: BagActMessage) {
  const p = room.state.players.get(id);
  if (!p) return;
  const no = (def: RejectDef) => room.rejectPlayer(id, def);
  if (!p.alive || p.vehicle) return no(REJECTS.bagUnavailable);
  const kit = p.kit;
  if (m.op === "drop") {
    const [item] = bagOf(kit).splice(m.i, 1);
    if (!item) return no(REJECTS.bagCannot);
    room.dropAround([item], p.x, p.y, p.z);
    return;
  }
  // Đang lắp dở thì bỏ qua lệnh mới; một tay thì không lắp được.
  if (room.busyWithBag(id)) return no(REJECTS.bagBusy);
  if (room.wounding.oneHanded(id, p)) return no(REJECTS.bagOneHand);
  const code = m.op === "equip" ? bagOf(kit)[m.i] : "";
  if (code === undefined) return no(REJECTS.bagCannot);
  const op: Op = m.op === "equip" ? { op: "equip", code, slot: m.slot } : m;
  const first = plan(kit, op);
  if (!("run" in first)) return no(first);
  const guns = () => `${kit.primary1}|${kit.primary2}|${kit.pistol}`;
  const before = guns();
  const interrupted = () => no(REJECTS.bagInterrupted);
  room.startBagTimer(
    id,
    first.part === "sight" ? WOUND.sightSeconds : WOUND.attachSeconds,
    () => {
      // Đổi súng giữa chừng, vừa mất tay, vừa lên xe: huỷ.
      const now = guns() === before && !p.vehicle && !room.wounding.oneHanded(id, p) ? plan(kit, op) : null;
      if (!now || !("run" in now)) return interrupted();
      now.run();
      room.bagSync.forget(id);
    },
    interrupted,
  );
}

/** Gửi `Messages.bag` cho chủ túi mỗi khi túi đổi (mua, nhặt, lắp, vứt, gục, hồi sinh, nhập máy). */
export class BagSync {
  private sent = new Map<string, string>();

  constructor(private readonly room: BattleRoom) {}

  /** Vừa vào, nối lại, mua, nhặt, nhập máy, lắp xong: gửi lại ở nhịp tới dù túi không đổi. */
  forget(id: string) {
    this.sent.delete(id);
  }

  /** Trận mới: gửi lại cho mọi người. */
  clear() {
    this.sent.clear();
  }

  tick() {
    for (const [id, p] of this.room.state.players) {
      if (p.bot || !this.room.clientOf(id)) continue;
      const items = bagOf(p.kit);
      // Kèm sống / gục: hồi sinh là gửi lại.
      const key = `${p.alive}|${items.join()}`;
      if (this.sent.get(id) === key) continue;
      this.sent.set(id, key);
      this.room.sendBag(id, { items: [...items] });
    }
  }
}

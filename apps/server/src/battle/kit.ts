import {
  AMMO,
  ARMOR,
  HEALS,
  HELMETS,
  ATTACHMENTS,
  DUAL_MAG_RELOAD,
  OUTFITS,
  SIGHTS,
  WOUND,
  attachmentFits,
  withAttachments,
  type AttachmentId,
  THROWABLES,
  sightFits,
  WEAPON,
  type AmmoId,
  type HealId,
  type ThrowableId,
  type WeaponDef,
} from "@tentides/content";
import type { KitState } from "@tentides/protocol";

// Hành trang Battleground: đọc, ghi các ô súng, băng đạn, đạn dự trữ; mua đồ; nhặt đồ dưới đất.

export type GunSlot = "primary1" | "primary2" | "pistol";
export const GUN_SLOTS: readonly GunSlot[] = ["primary1", "primary2", "pistol"];

export function isGunSlot(slot: string): slot is GunSlot {
  return (GUN_SLOTS as readonly string[]).includes(slot);
}

/** Túi đồ (W30): phụ kiện, ống ngắm dư. Đi theo hành trang nên reset, chép, rơi đồ đều mang theo; ngoài KitState. */
const bags = new WeakMap<KitState, string[]>();

export function bagOf(kit: KitState): string[] {
  let bag = bags.get(kit);
  if (!bag) bags.set(kit, (bag = []));
  return bag;
}

/** Cất vào túi; đầy thì false. */
function stash(kit: KitState, code: string): boolean {
  const bag = bagOf(kit);
  if (bag.length >= WOUND.bagSize) return false;
  bag.push(code);
  return true;
}

export type Part = "sight" | "muzzle" | "grip" | "mag" | "stock" | "light";

/** Mã món đang lắp ở chỗ `part` của khẩu ô `slot` ("sight:x4", "att:comp"; rỗng là trống). */
export function partOf(kit: KitState, slot: GunSlot, part: Part): string {
  if (part === "sight") return sightOf(kit, slot) && `sight:${sightOf(kit, slot)}`;
  const id = attOf(kit, slot).split(",").find((a) => ATTACHMENTS[a as AttachmentId]?.slot === part);
  return id ? `att:${id}` : "";
}

/** Đặt món `code` (rỗng là tháo) vào chỗ `part`; trả về món cũ. */
export function setPart(kit: KitState, slot: GunSlot, part: Part, code: string): string {
  const old = partOf(kit, slot, part);
  if (part === "sight") setSight(kit, slot, code.slice(6));
  else {
    const keep = attOf(kit, slot)
      .split(",")
      .filter((a) => a && ATTACHMENTS[a as AttachmentId]?.slot !== part);
    if (code) keep.push(code.slice(4));
    setAtt(kit, slot, keep.join(","));
    resetFlip(kit, slot);
    fitMag(kit, slot);
  }
  return old;
}

export function weaponIn(kit: KitState, slot: GunSlot): WeaponDef | undefined {
  return WEAPON.get(kit[slot]);
}

export function magOf(kit: KitState, slot: GunSlot): number {
  return slot === "primary1" ? kit.mag1 : slot === "primary2" ? kit.mag2 : kit.magP;
}

export function setMag(kit: KitState, slot: GunSlot, n: number) {
  if (slot === "primary1") kit.mag1 = n;
  else if (slot === "primary2") kit.mag2 = n;
  else kit.magP = n;
}

/** Ống ngắm đang lắp trên khẩu ở ô này. */
export function sightOf(kit: KitState, slot: GunSlot): string {
  return slot === "primary1" ? kit.sight1 : slot === "primary2" ? kit.sight2 : kit.sightP;
}

export function setSight(kit: KitState, slot: GunSlot, sight: string) {
  if (slot === "primary1") kit.sight1 = sight;
  else if (slot === "primary2") kit.sight2 = sight;
  else kit.sightP = sight;
}

/** Phụ kiện (không kể ống ngắm) lắp trên khẩu ở ô này, dạng "comp,vgrip". */
export function attOf(kit: KitState, slot: GunSlot): string {
  return slot === "primary1" ? kit.att1 : slot === "primary2" ? kit.att2 : kit.attP;
}

export function setAtt(kit: KitState, slot: GunSlot, list: string) {
  if (slot === "primary1") kit.att1 = list;
  else if (slot === "primary2") kit.att2 = list;
  else kit.attP = list;
}

/** Sức chứa băng đạn thật của khẩu ở ô này (tính băng mở rộng). */
export function magSize(kit: KitState, slot: GunSlot): number {
  const def = weaponIn(kit, slot);
  return def ? withAttachments(def, attOf(kit, slot)).mag : 0;
}

/**
 * Hộp đạn kép: ô súng nào đang chờ lần thay "lật băng" (nhanh). Chỉ server cần biết (thời gian thay là của server),
 * nên giữ ngoài KitState; đổi súng, đổi phụ kiện thì về lại lần thay thường.
 */
const dualFlip = new WeakMap<KitState, Partial<Record<GunSlot, boolean>>>();

/**
 * Thời gian thay đạn thật (tính băng thay nhanh, hộp đạn kép). Súng nạp từng viên (S1897): thời gian tới khi viên đầu
 * vào ổ (đưa súng lên + một viên); các viên sau xem `shellTime`.
 */
export function reloadTime(kit: KitState, slot: GunSlot): number {
  const def = weaponIn(kit, slot);
  if (!def) return 1;
  if (def.shell) return def.reload + def.shell;
  const eff = withAttachments(def, attOf(kit, slot));
  return eff.dualMag && dualFlip.get(kit)?.[slot] ? eff.reload * DUAL_MAG_RELOAD : eff.reload;
}

/** Súng nạp từng viên: thời gian nhét thêm một viên (0 nếu súng thay cả băng). */
export function shellTime(kit: KitState, slot: GunSlot): number {
  return weaponIn(kit, slot)?.shell ?? 0;
}

/** Một lần thay xong: hộp đạn kép đổi lượt (lần sau lật băng nhanh, lần sau nữa thay thường). */
export function reloadDone(kit: KitState, slot: GunSlot) {
  const def = weaponIn(kit, slot);
  if (!def || !withAttachments(def, attOf(kit, slot)).dualMag) return;
  const flips = dualFlip.get(kit) ?? {};
  flips[slot] = !flips[slot];
  dualFlip.set(kit, flips);
}

/**
 * Một chặng thay đạn xong: lấy đạn dự trữ nhét vào băng (súng nạp từng viên thì một viên). Trả về số giây cho chặng kế
 * tiếp (súng nạp từng viên còn thiếu đạn và còn đạn dự trữ), 0 là đã thay xong.
 */
export function reloadStep(kit: KitState, slot: GunSlot): number {
  const def = weaponIn(kit, slot);
  if (!def) return 0;
  const need = magSize(kit, slot) - magOf(kit, slot);
  const take = Math.max(0, Math.min(def.shell ? 1 : need, need, ammoOf(kit, def.ammo)));
  kit.ammo.set(def.ammo, ammoOf(kit, def.ammo) - take);
  setMag(kit, slot, magOf(kit, slot) + take);
  if (def.shell && take > 0 && magOf(kit, slot) < magSize(kit, slot) && ammoOf(kit, def.ammo) > 0) return def.shell;
  reloadDone(kit, slot);
  return 0;
}

/** Về lại lần thay thường (đổi súng, tháo lắp phụ kiện ở ô này). */
function resetFlip(kit: KitState, slot: GunSlot) {
  const flips = dualFlip.get(kit);
  if (flips) delete flips[slot];
}

/** Băng đạn nhỏ lại (tháo băng mở rộng): đạn thừa trong băng trả về đạn dự trữ. */
function fitMag(kit: KitState, slot: GunSlot) {
  const def = weaponIn(kit, slot);
  if (!def) return;
  const cap = magSize(kit, slot);
  const cur = magOf(kit, slot);
  if (cur > cap) {
    addAmmo(kit, def.ammo, cur - cap);
    setMag(kit, slot, cap);
  }
}

/**
 * Lắp phụ kiện (đầu nòng, tay cầm, băng đạn, báng): ưu tiên khẩu đang cầm, rồi khẩu còn trống chỗ đó; chỗ đã có
 * món cùng loại thì thay, món cũ rơi xuống. Không khẩu nào lắp được thì không nhận.
 */
export function attachPart(kit: KitState, att: AttachmentId, dropped: Dropped): boolean {
  const a = ATTACHMENTS[att];
  const fits = GUN_SLOTS.filter((slot) => {
    const def = weaponIn(kit, slot);
    return def && attachmentFits(att, def) && !attOf(kit, slot).split(",").includes(att);
  });
  if (!fits.length) return false;
  const has = (slot: GunSlot) => attOf(kit, slot).split(",").some((id) => ATTACHMENTS[id as AttachmentId]?.slot === a.slot);
  const slot = fits.find((sl) => sl === kit.active && !has(sl)) ?? fits.find((sl) => !has(sl)) ?? fits.find((sl) => sl === kit.active) ?? fits[0]!;
  // Chỗ lắp đã có món khác: món mới vào túi (túi đầy thì thay như cũ, món cũ rơi).
  if (has(slot) && stash(kit, `att:${att}`)) return true;
  const list = attOf(kit, slot)
    .split(",")
    .filter((id) => {
      if (!id) return false;
      if (ATTACHMENTS[id as AttachmentId]?.slot === a.slot) {
        dropped.push(`att:${id}`);
        return false;
      }
      return true;
    });
  list.push(att);
  setAtt(kit, slot, list.join(","));
  resetFlip(kit, slot);
  fitMag(kit, slot);
  return true;
}

/**
 * Lắp ống ngắm: ưu tiên khẩu đang cầm, rồi khẩu chưa có ống, rồi khẩu đang có ống kém hơn. Ống cũ tháo ra rơi xuống.
 * Không khẩu nào lắp được thì không nhận.
 */
export function attachSight(kit: KitState, sight: string, dropped: Dropped): boolean {
  const fits = GUN_SLOTS.filter((slot) => {
    const def = weaponIn(kit, slot);
    return def && sightFits(sight, def) && sightOf(kit, slot) !== sight;
  });
  if (!fits.length) return false;
  const zoom = (id: string) => (id in SIGHTS ? SIGHTS[id as keyof typeof SIGHTS].zoom : 0);
  const empty = fits.find((sl) => sl === kit.active && !sightOf(kit, sl)) ?? fits.find((sl) => !sightOf(kit, sl));
  if (!empty && stash(kit, `sight:${sight}`)) return true;
  const slot =
    empty ??
    fits.find((sl) => sl === kit.active) ??
    [...fits].sort((a, b) => zoom(sightOf(kit, a)) - zoom(sightOf(kit, b)))[0]!;
  const old = sightOf(kit, slot);
  if (old) dropped.push(`sight:${old}`);
  setSight(kit, slot, sight);
  return true;
}

export function ammoOf(kit: KitState, ammo: string): number {
  return kit.ammo.get(ammo) ?? 0;
}

export function addAmmo(kit: KitState, ammo: string, n: number) {
  kit.ammo.set(ammo, Math.min(999, ammoOf(kit, ammo) + n));
}

export function resetKit(kit: KitState, money: number) {
  bags.delete(kit);
  kit.money = money;
  kit.primary1 = kit.primary2 = kit.pistol = "";
  kit.mag1 = kit.mag2 = kit.magP = 0;
  kit.sight1 = kit.sight2 = kit.sightP = "";
  kit.att1 = kit.att2 = kit.attP = "";
  kit.active = "";
  kit.ammo.clear();
  kit.frag = kit.smoke = kit.flash = kit.mine = kit.bandage = kit.medkit = 0;
  kit.armor = kit.armorHp = kit.helmet = kit.helmetHp = 0;
  kit.reloading = false;
  kit.healing = "";
}

/** Món rơi ra đất khi thay đồ: trả về id đồ để bỏ xuống (hoặc null). */
export type Dropped = string[];

/** Nhét một khẩu súng vào hành trang: ô trống trước, hết ô thì thay khẩu đang cầm (khẩu cũ rơi xuống). */
export function giveWeapon(kit: KitState, def: WeaponDef, mag = def.mag): Dropped {
  const dropped: Dropped = [];
  let slot: GunSlot;
  if (def.class === "pistol") slot = "pistol";
  else if (!kit.primary1) slot = "primary1";
  else if (!kit.primary2) slot = "primary2";
  else slot = kit.active === "primary2" ? "primary2" : "primary1";
  const old = kit[slot];
  if (old) {
    dropped.push(old);
    const oldDef = WEAPON.get(old);
    if (oldDef) addAmmo(kit, oldDef.ammo, magOf(kit, slot));
  }
  kit[slot] = def.id;
  resetFlip(kit, slot);
  setMag(kit, slot, mag);
  // Ống ngắm của khẩu cũ: lắp được lên khẩu mới thì giữ, không thì tháo ra để lại.
  const sight = sightOf(kit, slot);
  if (sight && !sightFits(sight, def)) {
    dropped.push(`sight:${sight}`);
    setSight(kit, slot, "");
  }
  // Phụ kiện khác cũng vậy: hợp thì giữ, không hợp thì tháo ra để lại.
  const keep = attOf(kit, slot)
    .split(",")
    .filter((id) => {
      if (!id) return false;
      if (attachmentFits(id, def)) return true;
      dropped.push(`att:${id}`);
      return false;
    });
  setAtt(kit, slot, keep.join(","));
  // Súng mới đầy băng thì đầy theo sức chứa thật (có băng mở rộng thì thêm đạn).
  setMag(kit, slot, mag >= def.mag ? magSize(kit, slot) : Math.min(mag, magSize(kit, slot)));
  kit.active = slot;
  kit.reloading = false;
  return dropped;
}

/**
 * Vứt khẩu đang cầm (phím G): súng xuống đất, đạn trong băng trả về đạn dự trữ, ống ngắm và phụ kiện tháo ra rơi theo
 * (nhặt lại lắp vào khẩu khác được). Cầm sang khẩu còn lại (súng chính trước), hết súng thì tay không.
 */
export function dropActive(kit: KitState): Dropped {
  const slot = kit.active;
  if (!isGunSlot(slot)) return [];
  const def = weaponIn(kit, slot);
  if (!def) return [];
  const dropped: Dropped = [def.id];
  addAmmo(kit, def.ammo, magOf(kit, slot));
  const sight = sightOf(kit, slot);
  if (sight) dropped.push(`sight:${sight}`);
  for (const id of attOf(kit, slot).split(",")) if (id) dropped.push(`att:${id}`);
  kit[slot] = "";
  setSight(kit, slot, "");
  setAtt(kit, slot, "");
  setMag(kit, slot, 0);
  resetFlip(kit, slot);
  kit.reloading = false;
  kit.active = GUN_SLOTS.find((s) => kit[s]) ?? "";
  return dropped;
}

/** Nhận một món (mua hoặc nhặt). Trả về false nếu không nhận được (đầy, không tốt hơn...). */
export function receive(kit: KitState, item: string, dropped: Dropped): boolean {
  const def = WEAPON.get(item);
  if (def) {
    dropped.push(...giveWeapon(kit, def));
    return true;
  }
  const [kind, arg, count] = item.split(":");
  if (kind === "ammo" && arg && arg in AMMO) {
    addAmmo(kit, arg, count ? Number(count) : AMMO[arg as AmmoId].pack);
    return true;
  }
  if (kind === "money") {
    kit.money += Number(arg) || 0;
    return true;
  }
  if (kind === "sight" && arg && arg in SIGHTS) return attachSight(kit, arg, dropped);
  if (kind === "att" && arg && arg in ATTACHMENTS) return attachPart(kit, arg as AttachmentId, dropped);
  if (kind === "armor" || kind === "helmet") {
    const level = Number(arg);
    const table = kind === "armor" ? ARMOR : HELMETS;
    const spec = table[level - 1];
    if (!spec) return false;
    const current = kind === "armor" ? kit.armor : kit.helmet;
    if (current) dropped.push(`${kind}:${current}`);
    if (kind === "armor") {
      kit.armor = level;
      kit.armorHp = spec.durability;
    } else {
      kit.helmet = level;
      kit.helmetHp = spec.durability;
    }
    return true;
  }
  if (kind === "outfit") {
    if (!OUTFITS.some((o) => o.id === arg)) return false;
    kit.outfit = arg!;
    return true;
  }
  if (item in THROWABLES) {
    const t = item as ThrowableId;
    if (kit[t] >= THROWABLES[t].max) return false;
    kit[t] += 1;
    return true;
  }
  if (item in HEALS) {
    const h = item as HealId;
    if (kit[h] >= HEALS[h].max) return false;
    kit[h] += 1;
    return true;
  }
  return false;
}

/** Giá của một món trong cửa hàng (null nếu không bán). */
export function priceOf(item: string): number | null {
  const def = WEAPON.get(item);
  if (def) return def.price > 0 ? def.price : null;
  const [kind, arg] = item.split(":");
  if (kind === "ammo" && arg && arg in AMMO) return AMMO[arg as AmmoId].price;
  if (kind === "armor") return ARMOR[Number(arg) - 1]?.price || null;
  if (kind === "helmet") return HELMETS[Number(arg) - 1]?.price || null;
  if (kind === "outfit") return 0;
  if (kind === "sight") return (arg && arg in SIGHTS && SIGHTS[arg as keyof typeof SIGHTS].price) || null;
  if (kind === "att") return (arg && arg in ATTACHMENTS && ATTACHMENTS[arg as AttachmentId].price) || null;
  if (item in THROWABLES) return THROWABLES[item as ThrowableId].price;
  if (item in HEALS) return HEALS[item as HealId].price;
  return null;
}

/** Mọi thứ trong hành trang rơi ra đất khi chết. */
export function everything(kit: KitState): string[] {
  const out: string[] = [];
  for (const slot of GUN_SLOTS) {
    const def = weaponIn(kit, slot);
    if (!def) continue;
    out.push(def.id);
    const sight = sightOf(kit, slot);
    if (sight) out.push(`sight:${sight}`);
    for (const id of attOf(kit, slot).split(",")) if (id) out.push(`att:${id}`);
    const inMag = magOf(kit, slot);
    if (inMag) addAmmo(kit, def.ammo, inMag);
  }
  for (const [ammo, n] of kit.ammo) if (n > 0) out.push(`ammo:${ammo}:${n}`);
  if (kit.armor) out.push(`armor:${kit.armor}`);
  if (kit.helmet) out.push(`helmet:${kit.helmet}`);
  for (const t of ["frag", "smoke", "flash", "mine", "bandage", "medkit"] as const) for (let k = 0; k < kit[t]; k++) out.push(t);
  out.push(...bagOf(kit));
  if (kit.money >= 100) out.push(`money:${Math.floor(kit.money / 2)}`);
  return out;
}

/** Chép toàn bộ hành trang (khi người chơi nhập vào một máy trong đội). */
export function copyKit(from: KitState, to: KitState) {
  to.money = from.money;
  to.primary1 = from.primary1;
  to.primary2 = from.primary2;
  to.pistol = from.pistol;
  to.mag1 = from.mag1;
  to.mag2 = from.mag2;
  to.magP = from.magP;
  to.sight1 = from.sight1;
  to.sight2 = from.sight2;
  to.sightP = from.sightP;
  to.att1 = from.att1;
  to.att2 = from.att2;
  to.attP = from.attP;
  bags.set(to, [...bagOf(from)]);
  to.active = from.active;
  to.ammo.clear();
  for (const [k, n] of from.ammo) to.ammo.set(k, n);
  to.frag = from.frag;
  to.smoke = from.smoke;
  to.flash = from.flash;
  to.mine = from.mine;
  to.bandage = from.bandage;
  to.medkit = from.medkit;
  to.armor = from.armor;
  to.armorHp = from.armorHp;
  to.helmet = from.helmet;
  to.helmetHp = from.helmetHp;
  to.outfit = from.outfit;
  to.reloading = false;
  to.healing = "";
}

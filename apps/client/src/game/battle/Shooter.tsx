import { useEffect, useRef } from "react";
import { useFrame } from "@react-three/fiber";
import { useRapier } from "@react-three/rapier";
import { Vector3 } from "three";
import { DUAL_MAG_RELOAD, HEALS, LEAN, MELEE, RICOCHET, SIGHTS, WEAPON, adsTime, boxSpan, maxRangeOf, caliberOf, mapForState, penetrableBy, penetration, ricochet, withAttachments, bulletAt, bulletSteps, rayBody, weaponDrop, zoomOf, type SightId, type WeaponDef } from "@tentides/content";
import { Messages, type FireMessage, type HitMessage, type HurtMessage, type KitState } from "@tentides/protocol";
import { myId, type IslandRoom } from "../../net.ts";
import { clampPitch, toggleCameraView } from "../camera.ts";
import { isTyping, keys, look, onInputLost, view } from "../input.ts";
import { getSettings } from "../settings.ts";
import { localAim, localMotion, localPosition, shake } from "../shared.ts";
import { playArmorHit, playDryFire, playHeal, playHitMarker, playHurt, playReload, playThrow, playGunshot, playBolt, playKnifeHit, playKnifeSwing, playPinPull, playPump, playRicochet, playShotMechanics, playSpoon, playWeaponSwap } from "../sound/guns.ts";
import { bodies, closeBuyMenu, effects, eject, getBattleHud, localAvatar, localBody, menuOpen, muzzle as muzzleView, recoil, seat, setBattleHud, stance, stopHit, type Body } from "./runtime.ts";
import { BULLET_GROUPS, physicsProbe } from "./surface.ts";
import { sprayBlood } from "./Blood.tsx";
import { wreck } from "./Wreckage.tsx";
import { ejectPort, muzzleOffset } from "../GunModel.tsx";
import { scratchRay, scratchRayFrom } from "../scratch.ts";
import { gadgetFrame, gadgetSlots, heldGadget } from "./gadgets.ts";
import { confirmKill } from "./killConfirm.ts";
import { noteStreakShot, streakRpm } from "./streaks.ts";

// Bắn súng trên máy mình: chuột trái bắn (giữ để bắn liên thanh), chuột phải ngắm (ống ngắm thì phóng to),
// R thay đạn, 1–3 đổi súng, 4–6 lựu đạn / bom khói / mìn, 7–8 băng gạc / hộp cứu thương, lăn chuột đổi món,
// X cất súng, B mở cửa hàng, Tab bảng điểm, 0 rút khí tài lớp lính (bấm lần nữa đổi khí tài thứ hai).
// Mỗi phát: tia từ camera qua tâm ngắm tìm điểm muốn bắn, rồi tia thật từ đầu nòng tới điểm đó (lệch theo độ toả),
// dò trúng người khác theo đúng chỗ họ đang hiện trên màn hình mình, gửi server kiểm tra lại.

type Slot = "primary1" | "primary2" | "pistol" | "frag" | "smoke" | "flash" | "mine" | "gadget1" | "gadget2" | "";
const THROWN = ["frag", "smoke", "flash"] as const;
const isThrown = (slot: string): slot is (typeof THROWN)[number] => (THROWN as readonly string[]).includes(slot);
const GUN_SLOTS = ["primary1", "primary2", "pistol"] as const;

function magOf(kit: KitState, slot: string): number {
  return slot === "primary1" ? kit.mag1 : slot === "primary2" ? kit.mag2 : slot === "pistol" ? kit.magP : 0;
}

/** Phụ kiện khác (đầu nòng, tay cầm, băng, báng) trên khẩu ở ô này. */
export function attsOf(kit: KitState, slot: string): string {
  return slot === "primary1" ? kit.att1 : slot === "primary2" ? kit.att2 : slot === "pistol" ? kit.attP : "";
}

export function sightOf(kit: KitState, slot: string): string {
  return slot === "primary1" ? kit.sight1 : slot === "primary2" ? kit.sight2 : slot === "pistol" ? kit.sightP : "";
}

/** Cự ly chỉnh thước ngắm mặc định và lớn nhất (m) theo loại súng; PageUp/PageDown đổi từng 100 m khi có ống ngắm. */
export function zeroRange(def: WeaponDef, sight: string): { base: number; max: number } {
  const base = def.class === "pistol" || def.class === "shotgun" || def.class === "smg" ? 50 : 100;
  const scoped = sight in SIGHTS && SIGHTS[sight as SightId].scope;
  if (!scoped) return { base, max: base };
  const cls = def.class === "sniper" ? 1000 : def.class === "dmr" ? 800 : def.class === "ar" || def.class === "lmg" ? 500 : 300;
  // Chỉnh nòng không vượt tầm đạn còn dò trúng (maxRange), làm tròn xuống bội số 100 m: chỉnh xa hơn chỉ làm nòng ngóc vô ích.
  return { base, max: Math.max(base, Math.min(cls, Math.floor(maxRangeOf(def) / 100) * 100)) };
}

/**
 * Súng đang cầm và băng đạn dự đoán trên máy (server trả số thật sau). Khai báo ở `runtime.ts`
 * cùng các kho khác của Battleground vì `LocalPlayer` (dùng chung cả hai chế độ) cần đọc nó;
 * nếu khai ở đây thì `LocalPlayer` phải import cả module nặng của Battleground vào gói cốt truyện.
 */
export { gun } from "./runtime.ts";
import { gun } from "./runtime.ts";

/**
 * Giữ lại lần bấm chuột / phím R trong chừng này (ms). Chuột phải và R bấm trong lúc đang nạp
 * hoặc mới đổi súng sẽ ra phát ngay khi trạng thái cho phép, thay vì bị bỏ.
 */
const BUFFER_INPUT = 180;
/** Hai tiếng hitmarker cách nhau ít nhất chừng này (ms): một loạt đạn chỉ kêu một lần. */
const HITMARKER_COOLDOWN = 200;
/** Lần cuối phát tiếng hitmarker (client tự dò hay server báo). */
let lastMarkerAt = 0;
/**
 * Các phát client tự dò trúng, chờ tin Messages.hit của server để khỏi kêu lần hai. Dấu trúng hiện lúc đạn TỚI (bay mất
 * `d / sơ tốc` giây), không phải lúc bóp cò; tin server về sớm hơn thì giữ lại trong `data` tới khi đạn tới.
 */
interface LocalMark {
  /** Lúc bắn (performance.now) và lúc đạn tới. */
  sent: number;
  arrive: number;
  kind: "head" | "body";
  shown: boolean;
  data: HitMessage | null;
}
const localMarks: LocalMark[] = [];

/** Vừa ngừng chạy thì phải chờ chừng này (ms) mới bắn được như thường, và phát đầu dễ trượt hơn. */
const RAISE_TIME = 220;

/** Số giả ngẫu nhiên cố định theo tên súng: mỗi khẩu một kiểu lượn ngang riêng (học được, ghì được). */
function weaponSeed(id: string): number {
  let h = 2166136261;
  for (let i = 0; i < id.length; i++) h = Math.imul(h ^ id.charCodeAt(i), 16777619);
  return ((h >>> 0) % 1000) / 1000;
}

/** Phần cú hất màn hình (punch) bị bù ngược khỏi hướng đạn: đạn chỉ nhận 1 − 0,7 = 30% của nó. */
const PUNCH_BULLET_CUT = 0.7;

/** Giật chung nhân thêm (nặng tay hơn số liệu gốc của từng khẩu). */
const RECOIL_SCALE = 1.4;

/** Cú hất màn hình (chỉ để nhìn) và độ giật tay theo loại súng. */
const PUNCH: Record<WeaponDef["class"], { pitch: number; roll: number; body: number }> = {
  pistol: { pitch: 0.9, roll: 0.012, body: 0.7 },
  smg: { pitch: 0.55, roll: 0.006, body: 0.45 },
  ar: { pitch: 0.7, roll: 0.01, body: 0.6 },
  lmg: { pitch: 0.7, roll: 0.012, body: 0.65 },
  dmr: { pitch: 0.9, roll: 0.02, body: 0.85 },
  sniper: { pitch: 1.1, roll: 0.035, body: 1 },
  shotgun: { pitch: 1.1, roll: 0.03, body: 1 },
  launcher: { pitch: 1.3, roll: 0.03, body: 1.2 },
};

/**
 * Giật của một phát trong loạt (radian): dọc thì phát đầu nhẹ, nặng dần tới phát thứ tám rồi chững lại;
 * ngang lượn theo một đường cố định của từng khẩu (sang một bên rồi quay lại), càng về cuối loạt càng lệch, cộng chút
 * rung tay ngẫu nhiên. Ngắm, ngồi xổm thì đỡ giật; chạy, nhảy thì giật mạnh hơn.
 */
export function recoilFor(def: WeaponDef, shot: number, st: { aiming: boolean; crouching: boolean; prone?: boolean; moving: boolean; airborne: boolean }): { up: number; side: number } {
  // Nằm sấp giảm 65% giật (kế hoạch 5.2), ngồi xổm giảm 20%.
  const tame = (st.aiming ? 0.78 : 1) * (st.prone ? 0.35 : st.crouching ? 0.8 : 1) * (st.moving ? 1.15 : 1) * (st.airborne ? 1.6 : 1);
  const seed = weaponSeed(def.id) * Math.PI * 2;
  // Liên thanh: phát đầu nhẹ, nặng dần tới phát thứ tám, sau đó chững lại (nòng đã "lên" hết cỡ, chủ yếu lượn ngang).
  const ramp = def.auto ? (shot === 0 ? 0.7 : shot < 8 ? 0.9 + shot * 0.05 : Math.max(0.8, 1.25 - (shot - 8) * 0.04)) : 1;
  const up = def.recoil * RECOIL_SCALE * ramp * tame * (0.9 + Math.random() * 0.2);
  const grow = def.auto ? Math.min(1, shot / 4) : 0.4;
  const sway = Math.sin(shot * 0.42 + seed) * 0.9 + Math.sin(shot * 1.17 + seed * 1.7) * 0.35 + (seed > Math.PI ? 0.25 : -0.25) * Math.min(1, shot / 10);
  const side = def.recoilSide * RECOIL_SCALE * 1.1 * tame * (sway * grow * 1.6 + (Math.random() - 0.5) * 0.9);
  return { up, side };
}

const _ro: [number, number, number] = [0, 0, 0];
const _rd: [number, number, number] = [0, 0, 0];
/** Tia gặp thân người (đứng, ngồi xổm, nằm sấp; dùng chung cách tính với server). Trả về khoảng cách và phần trúng. */
function rayPerson(o: Vector3, d: Vector3, b: Body): { t: number; part: "head" | "body" } | null {
  _ro[0] = o.x;
  _ro[1] = o.y;
  _ro[2] = o.z;
  _rd[0] = d.x;
  _rd[1] = d.y;
  _rd[2] = d.z;
  return rayBody(_ro, _rd, { x: b.x, y: b.y, z: b.z, rotY: b.rotY, crouch: b.crouch, prone: b.prone, lean: b.lean });
}

/** Người này có đánh được không (còn sống, không cùng đội với mình). */
function enemy(id: string, b: Body, me: string, team: string): boolean {
  return id !== me && b.alive && !(team && b.team === team);
}

/** Đạn tới nơi: bật dấu trúng, tiếng; dùng số liệu server nếu đã về, không thì dấu tạm của máy mình (số 0). */
function presentMark(m: LocalMark) {
  m.shown = true;
  const at = performance.now();
  const h = m.data;
  if (h?.kind === "kill") {
    lastMarkerAt = at;
    confirmKill(h);
    setBattleHud({ hit: { at, kind: "kill", armor: h.armor, amount: h.amount } });
    stopHit(90);
    return;
  }
  if (at - lastMarkerAt <= HITMARKER_COOLDOWN) return;
  const kind = h?.kind ?? m.kind;
  playHitMarker(kind);
  lastMarkerAt = at;
  setBattleHud({ hit: { at, kind, armor: h?.armor ?? false, amount: h?.amount ?? 0 } });
  stopHit(45);
}

const _cr = new Vector3();
const _cu = new Vector3();
/** Lần đo khoảng cách cuối (ms), và đã hết hơi (nín thở tới cạn) chưa. */
const lastRange = { at: 0 };
const steady = { exhausted: false, k: 1 };

export function Shooter({ room }: { room: IslandRoom }) {
  const { world: physics, rapier } = useRapier();
  // `*At` là mốc thời gian của lần bấm gần nhất, giữ lại BUFFER_INPUT ms để bấm trong lúc
  // đang nạp / mới đổi súng / vừa thả tay chạy vẫn ra phát, thay vì bị nuốt im lặng.
  const input = useRef({
    fire: false,
    firePressed: false,
    firePressedAt: 0,
    /** Người chơi bấm trong lúc đang nạp: bắn luôn phát đầu tiên khi nạp xong. */
    fireAfterReload: false,
    /** Phím R bấm trong lúc chưa bắn được: nạp ngay khoảnh khắc trạng thái cho phép. */
    reloadAt: 0,
    aimHeld: false,
    aimToggle: false,
  });
  const tmp = useRef({ o: new Vector3(), d: new Vector3(), p: new Vector3(), right: new Vector3(), fwd: new Vector3() });
  const bloom = useRef(0);

  // Cho các phần ngoài Physics mượn tia vật lý (lỗ đạn của người khác, súng người khác chạm tường).
  useEffect(() => {
    physicsProbe.cast = (ox, oy, oz, dx, dy, dz, max) => {
      const h = physics.castRayAndGetNormal(scratchRay(rapier, ox, oy, oz, dx, dy, dz), max, true, undefined, BULLET_GROUPS, undefined, localBody.current ?? undefined);
      return h ? { t: h.timeOfImpact, nx: h.normal.x, ny: h.normal.y, nz: h.normal.z } : null;
    };
    // Dev: xem trạng thái súng, giật, hiệu ứng khi thử (window.__tentides).
    if (import.meta.env.DEV) {
      const w = window as unknown as { __tentides?: Record<string, unknown> };
      w.__tentides ??= {};
      Object.assign(w.__tentides, { gun, recoil, stance, effects, hud: getBattleHud });
    }
    return () => {
      physicsProbe.cast = null;
    };
  }, [physics, rapier]);

  const kit = () => room.state.players.get(myId(room))?.kit;
  const alive = () => room.state.players.get(myId(room))?.alive ?? false;

  // Cảnh trận vừa dựng xong (F5 giữa trận): tin mìn của mình tới trước khi BattleEffects kịp nghe, xin lại.
  useEffect(() => room.send(Messages.myMines), [room]);

  // Lệnh từ bàn phím, chuột.
  useEffect(() => {
    const locked = () => !!document.pointerLockElement;
    const switchTo = (slot: Slot) => {
      const k = kit();
      if (!k || !alive()) return;
      if (slot && (GUN_SLOTS as readonly string[]).includes(slot) && !(k as unknown as Record<string, string>)[slot]) return;
      if ((isThrown(slot) || slot === "mine") && k[slot] <= 0) return;
      if ((slot === "gadget1" || slot === "gadget2") && !gadgetSlots(room, room.state.players.get(myId(room))).some((g) => g.slot === slot && g.left !== 0)) return;
      stance.cookAt = 0;
      gun.cancelReload?.();
      gun.cancelReload = null;
      gun.reloadUntil = 0;
      gun.dualPending = "";
      gun.cancelHeal?.();
      gun.cancelHeal = null;
      gun.healUntil = 0;
      room.send(Messages.switchSlot, { slot });
    };
    const cycle = (step: number) => {
      const k = kit();
      if (!k) return;
      const gadgets = gadgetSlots(room, room.state.players.get(myId(room))).filter((g) => g.left !== 0).map((g) => g.slot);
      const list: Slot[] = [...GUN_SLOTS.filter((s) => (k as unknown as Record<string, string>)[s]), ...(["frag", "smoke", "flash", "mine"] as const).filter((s) => k[s] > 0), ...gadgets];
      if (!list.length) return;
      const i = list.indexOf(k.active as Slot);
      switchTo(list[(i + step + list.length) % list.length]!);
    };
    const onKey = (e: KeyboardEvent) => {
      if (isTyping(e) || e.repeat) return;
      // Đang lái xe tăng: bàn phím dành cho xe (Vehicles).
      if (seat.id && e.code !== "Tab" && e.code !== "KeyB" && e.code !== "Escape") return;
      switch (e.code) {
        case "Digit1":
          return switchTo("primary1");
        case "Digit2":
          return switchTo("primary2");
        case "Digit3":
          return switchTo("pistol");
        case "Digit4":
          return switchTo("frag");
        case "Digit5":
          return switchTo("smoke");
        case "Digit6":
          return switchTo("flash");
        case "Digit7":
          return switchTo("mine");
        case "Digit0": {
          // Khí tài lớp lính: rút ô 1; đang cầm ô 1 thì đổi sang ô 2 (nếu lớp có).
          const k = kit();
          const usable = gadgetSlots(room, room.state.players.get(myId(room))).filter((g) => g.left !== 0);
          if (!k || !usable.length) return;
          const i = usable.findIndex((g) => g.slot === k.active);
          return switchTo(usable[(i + 1) % usable.length]!.slot);
        }
        case "KeyX":
          // Cất súng: cầm dao.
          return switchTo("");
        case "KeyG":
          // Vứt khẩu đang cầm xuống đất (server cầm sang khẩu còn lại).
          if (alive()) room.send(Messages.drop);
          return;
        case "KeyV":
          return melee();
        case "KeyT":
          toggleCameraView();
          look.pitch = clampPitch(look.pitch);
          return;
        case "KeyR": {
          // Bấm R sớm (đang đổi súng, đang bị khóa) thì giữ lại, không bỏ.
          const done = reload();
          if (!done) input.current.reloadAt = performance.now();
          return;
        }
        case "PageUp":
        case "PageDown": {
          // Chỉnh cự ly thước ngắm (ống ngắm): đạn đi đúng tâm ở cự ly này.
          const k = kit();
          const def = k && WEAPON.get((k as unknown as Record<string, string>)[k.active] ?? "");
          if (!k || !def) return;
          const { base, max } = zeroRange(def, sightOf(k, k.active));
          stance.zero = Math.max(base, Math.min(max, stance.zero + (e.code === "PageUp" ? 100 : -100)));
          if (stance.zero < 100) stance.zero = base;
          playDryFire();
          return;
        }
        case "Digit8":
          return heal("bandage");
        case "Digit9":
          return heal("medkit");
        case "KeyB": {
          const open = !getBattleHud().buyOpen;
          if (open) {
            const phase = room.state.phase;
            if (!alive() || (phase !== "prep" && phase !== "battle")) return;
            setBattleHud({ buyOpen: true });
            document.exitPointerLock?.();
          } else closeBuyMenu();
          return;
        }
        case "Tab":
          e.preventDefault();
          setBattleHud({ scoreboard: true });
          return;
        case "Escape":
          if (getBattleHud().buyOpen) closeBuyMenu();
          return;
      }
    };
    const onKeyUp = (e: KeyboardEvent) => {
      if (e.code === "Tab") setBattleHud({ scoreboard: false });
    };
    const onDown = (e: MouseEvent) => {
      // Cửa hàng đang mở mà bấm ra ngoài (vào cảnh 3D): đóng cửa hàng, khoá chuột, chơi tiếp luôn.
      if (getBattleHud().buyOpen && e.target instanceof HTMLCanvasElement) {
        closeBuyMenu();
        return;
      }
      if (!locked() || menuOpen()) return;
      if (e.button === 0) {
        input.current.fire = true;
        input.current.firePressed = true;
        input.current.firePressedAt = performance.now();
        // Gục rồi: bấm để xem người kế tiếp.
        if (!alive()) nextSpectate(room);
      }
      if (e.button === 2) {
        if (getSettings().toggleAim) input.current.aimToggle = !input.current.aimToggle;
        input.current.aimHeld = true;
      }
    };
    const onUp = (e: MouseEvent) => {
      if (e.button === 0) input.current.fire = false;
      if (e.button === 2) input.current.aimHeld = false;
    };
    const onWheel = (e: WheelEvent) => {
      // Ngồi xe, vũ khí cố định: lăn chuột không đổi súng (cối dùng để chỉnh góc ngẩng).
      if (!locked() || menuOpen() || seat.id) return;
      cycle(Math.sign(e.deltaY));
    };
    const onMenu = (e: MouseEvent) => {
      if (locked()) e.preventDefault();
    };
    window.addEventListener("keydown", onKey);
    window.addEventListener("keyup", onKeyUp);
    const offLost = onInputLost(() => {
      input.current.fire = input.current.aimHeld = false;
      // Đang rút chốt lựu đạn thì cắm lại, đừng tự ném.
      stance.cookAt = 0;
      setBattleHud({ scoreboard: false });
    });
    window.addEventListener("mousedown", onDown);
    window.addEventListener("mouseup", onUp);
    window.addEventListener("wheel", onWheel, { passive: true });
    window.addEventListener("contextmenu", onMenu);
    return () => {
      window.removeEventListener("keydown", onKey);
      window.removeEventListener("keyup", onKeyUp);
      offLost();
      window.removeEventListener("mousedown", onDown);
      window.removeEventListener("mouseup", onUp);
      window.removeEventListener("wheel", onWheel);
      window.removeEventListener("contextmenu", onMenu);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [room]);

  // Tin từ server: trúng ai, bị ai bắn.
  useEffect(() => {
    const offHit = room.onMessage(Messages.hit, (h: HitMessage) => {
      // Máu và VFX đã hiện ngay lúc client tự dò trúng; server chỉ để xác nhận loại (thân/đầu/hạ)
      // và có trúng giáp hay không. Nếu client chưa báo gì thì đây là lần đầu, bật dấu trúng.
      const at = performance.now();
      // Client đã tự phát tiếng trúng cho loạt này thì server chỉ xác nhận, không phát đè. Mỗi dấu trúng ở
      // máy đổi đúng một tin server (bỏ các dấu cũ quá 1s, coi như server đã từ chối); thêm cooldown 200ms
      // phòng trường hợp không có dấu nào chờ. Riêng hạ gục vẫn kêu vì là tiếng khác, mang thông tin mới.
      while (localMarks.length && at - localMarks[0]!.sent > 1500) localMarks.shift();
      const mark = localMarks.shift();
      // Đạn chưa tới nơi: để dấu trúng hiện đúng lúc đạn tới (presentMark), mang theo loại/số sát thương thật của server.
      if (mark && !mark.shown) {
        mark.data = h;
        return;
      }
      const confirmed = !!mark;
      // Hạ gục: tiếng xác nhận riêng (chuông kim loại nếu trúng đầu), đầu lâu, chuỗi hạ, khựng hình súng tỉa (killConfirm.ts).
      if (h.kind === "kill") {
        lastMarkerAt = at;
        confirmKill(h);
      } else if (!confirmed && at - lastMarkerAt > HITMARKER_COOLDOWN) {
        playHitMarker(h.kind);
        lastMarkerAt = at;
      }
      // Dấu trúng tạm ở máy (số 0) vẫn đang hiện thì giữ mốc thời gian, chỉ điền số thật: không chạy lại hiệu ứng (trông như trúng 2 lần).
      const prev = getBattleHud().hit;
      const keep = confirmed && h.kind !== "kill" && prev && prev.kind !== "kill" && prev.amount === 0 && at - prev.at < 800;
      setBattleHud({ hit: { at: keep ? prev.at : at, kind: h.kind, armor: h.armor, amount: h.amount } });
      // Đóng băng ngắn cho cú đánh trúng trả về, lâu hơn nếu hạ được.
      stopHit(h.kind === "kill" ? 90 : 45);
    });
    const offHurt = room.onMessage(Messages.hurt, (h: HurtMessage) => {
      const angle = Math.atan2(h.x - localPosition.x, h.z - localPosition.z);
      const hurts = [...getBattleHud().hurts.filter((x) => performance.now() - x.at < 1500), { at: performance.now(), angle, amount: h.amount }];
      setBattleHud({ hurts });
      if (h.armor) playArmorHit();
      playHurt();
      shake.amount = Math.min(0.6, shake.amount + h.amount / 120);
      // Bị thương thì hết băng bó.
      gun.cancelHeal?.();
      gun.cancelHeal = null;
      gun.healUntil = 0;
    });
    // Đo trễ: dội lại nguyên gói server gửi, server tính rtt để tua lại khi dò trúng (lag compensation).
    const offRtt = room.onMessage(Messages.rtt, (m: unknown) => room.send(Messages.rtt, m));
    return () => {
      offHit();
      offHurt();
      offRtt();
    };
  }, [room]);

  /**
   * Đâm dao (phím V lúc nào cũng được, hay chuột trái khi đã cất súng): tìm người gần nhất trong tầm với phía trước
   * mặt, báo server (server kiểm tra lại). Máy mình diễn động tác và tiếng ngay.
   */
  const melee = () => {
    const now = performance.now();
    if (seat.id) return;
    if (!alive() || now - gun.lastMelee < MELEE.cooldown * 1000 || now < gun.readyAt) return;
    gun.lastMelee = now;
    stance.meleeAt = now;
    stance.cookAt = 0;
    gun.cancelHeal?.();
    gun.cancelHeal = null;
    gun.healUntil = 0;
    // Hướng đâm theo góc camera (`view.yaw`), không phải chuột thô (`look.yaw`): camera đi sau
    // chuột một nhịp nên đâm theo look.yaw có thể trượt khỏi chỗ mình đang nhìn khi flick nhanh.
    const fx = -Math.sin(view.yaw);
    const fz = -Math.cos(view.yaw);
    let target = "";
    let best = MELEE.range;
    const team = room.state.players.get(myId(room))?.team ?? "";
    for (const [id, b] of bodies) {
      if (!enemy(id, b, myId(room), team)) continue;
      const dx = b.x - localPosition.x;
      const dz = b.z - localPosition.z;
      const d = Math.hypot(dx, dz);
      if (d > best || Math.abs(b.y - localPosition.y) > 1.6) continue;
      if (d > 0.6 && (dx * fx + dz * fz) / d < 0.45) continue;
      best = d;
      target = id;
    }
    room.send(Messages.melee, { yaw: view.yaw, ...(target ? { target } : {}) });
    playKnifeSwing();
    localAim.yaw = view.yaw;
    localAim.at = now;
    if (target) {
      const b = bodies.get(target)!;
      setTimeout(() => {
        playKnifeHit({ x: b.x, y: b.y + 1.2, z: b.z }, true);
        effects.impacts.push({ x: b.x, y: b.y + 1.2, z: b.z, nx: -fx, ny: 0.2, nz: -fz, born: performance.now() / 1000, blood: true });
        sprayBlood(b.x, b.y + 1.2, b.z, fx, 0, fz, { strength: 0.6 });
      }, 140);
    }
    recoil.vPitch += 0.25;
    recoil.vRoll += 0.3;
  };

  /** Nạp băng đạn. Trả về false nếu trạng thái hiện tại chưa cho phép (để caller giữ lại lần bấm). */
  const reload = () => {
    const k = kit();
    if (!k || !alive()) return false;
    const def = WEAPON.get((k as unknown as Record<string, string>)[k.active] ?? "");
    if (!def || gun.reloadUntil > performance.now()) return false;
    // Phụ kiện (nòng, bóp tay, băng, chân súng) đổi cả số tròn trong băng lẫn thời gian nạp.
    const eff = withAttachments(def, attsOf(k, k.active));
    const reserve = k.ammo.get(def.ammo) ?? 0;
    if (magOf(k, k.active) >= eff.mag || reserve <= 0) return false;
    room.send(Messages.reload);
    // Nạp từng viên (S1897): đưa súng lên rồi mỗi viên một nhịp, tới khi đầy hoặc hết đạn dự trữ.
    gun.shells = def.shell ? Math.min(eff.mag - magOf(k, k.active), reserve) : 0;
    // Hộp đạn kép: cứ cách một lần thay là lần lật băng (nhanh). Server giữ lượt thật; máy mình đoán theo lượt đã thay.
    const dualKey = `${k.active}|${def.id}`;
    const flip = eff.dualMag && gun.dualFlip === dualKey;
    gun.dualPending = eff.dualMag ? dualKey : "";
    const dur = def.shell ? def.reload + gun.shells * def.shell : flip ? eff.reload * DUAL_MAG_RELOAD : eff.reload;
    gun.reloadDur = dur;
    gun.reloadUntil = performance.now() + dur * 1000;
    gun.cancelReload = playReload(def.id, dur, { shells: gun.shells, flip });
    return true;
  };

  const heal = (kind: "bandage" | "medkit") => {
    const me = room.state.players.get(myId(room));
    if (!me || !me.alive || me.kit[kind] <= 0 || me.hp >= HEALS[kind].cap) return;
    room.send(Messages.heal, { kind });
    // Server bỏ lần nạp dở khi băng bó: máy mình bỏ theo.
    gun.cancelReload?.();
    gun.cancelReload = null;
    gun.reloadUntil = 0;
    gun.dualPending = "";
    gun.healUntil = performance.now() + HEALS[kind].seconds * 1000;
    gun.cancelHeal = playHeal(kind, HEALS[kind].seconds);
  };

  useFrame(({ camera }, rawDt) => {
    const dt = Math.min(rawDt, 0.05);
    const me = room.state.players.get(myId(room));
    const k = me?.kit;
    const inp = input.current;
    const now = performance.now();
    updateRecoil(dt, now);
    if (!me || !k || !me.alive || menuOpen() || seat.id) {
      stance.aiming = false;
      stance.adsT = 0;
      stance.swayYaw = stance.swayPitch = 0;
      stance.holding = false;
      inp.fire = false;
      // Chết / gục / lên xe: bỏ hết lệnh bắn đang chờ, không thì hồi sinh xong súng tự nhả đạn.
      inp.firePressed = false;
      inp.firePressedAt = 0;
      inp.fireAfterReload = false;
      return;
    }
    const slot = k.active as Slot;
    const weaponId = (GUN_SLOTS as readonly string[]).includes(slot) ? (k as unknown as Record<string, string>)[slot]! : "";
    const def = WEAPON.get(weaponId);
    // Đổi súng hoặc server cập nhật băng đạn: lấy lại số đạn thật (trừ lúc vừa bắn, gói tin chưa kịp về).
    const serverMag = magOf(k, slot);
    const sight = def ? sightOf(k, slot) : "";
    if (gun.slot !== slot || gun.weapon !== weaponId || stance.sight !== sight) {
      if (gun.slot !== slot || gun.weapon !== weaponId) {
        gun.mag = serverMag;
        // Rút món mới ra: hạ món cũ, đưa món mới lên (súng to mất lâu hơn); rút xong mới bắn, ném được.
        stance.swapAt = now;
        stance.swapDur = !slot ? 0.35 : isThrown(slot) || slot === "mine" ? 0.35 : def?.class === "pistol" ? 0.4 : def?.class === "sniper" || def?.class === "lmg" ? 0.75 : 0.55;
        gun.readyAt = now + stance.swapDur * 1000;
        stance.cookAt = 0;
        // Lệnh "bắn ngay khi nạp xong" thuộc về súng cũ.
        inp.fireAfterReload = false;
        playWeaponSwap(!slot ? "knife" : isThrown(slot) || slot === "mine" ? "throwable" : def?.class === "pistol" ? "pistol" : "gun");
      }
      gun.slot = slot;
      gun.weapon = weaponId;
      stance.sight = sight;
      stance.zero = def ? zeroRange(def, sight).base : 100;
    } else if (now - gun.lastShot > 350) gun.mag = serverMag;
    // Hộp đạn kép: lần thay vừa xong thì đổi lượt (lần sau lật băng, lần sau nữa thay thường).
    if (gun.dualPending && gun.reloadUntil && now > gun.reloadUntil && !k.reloading) {
      gun.dualFlip = gun.dualFlip === gun.dualPending ? "" : gun.dualPending;
      gun.dualPending = "";
    }
    if (!k.reloading && gun.reloadUntil && now > gun.reloadUntil + 400) gun.reloadUntil = 0;
    // Vừa bắn ngắt lần nạp từng viên: server chưa kịp báo hết nạp thì vẫn coi như đã thôi nạp.
    const reloading = (k.reloading && now - gun.reloadBreakAt > 500) || gun.reloadUntil > now;
    // Phím R bấm sớm: nạp ngay khoảnh khắc không còn bị chặn nữa.
    if (inp.reloadAt && now >= gun.readyAt && !reloading) {
      inp.reloadAt = 0;
      reload();
    }

    // Vừa ngừng chạy: dùng lên súng mất một nhịp ngắn (nếu không, bỏ Shift là bắn được ngay khung sau,
    // thiếu hẳn cảm giác "giơ súng lên" như lúc đổi món). Hết hạn thì trở về bắn thẳng.
    if (stance.sprinting) gun.raiseUntil = Math.max(gun.raiseUntil, now + RAISE_TIME);
    // Ngắm.
    const wantAim = (getSettings().toggleAim ? inp.aimToggle : inp.aimHeld) && !!def && !reloading && !stance.sprinting && now >= gun.readyAt;
    stance.aiming = wantAim;
    // Tiến độ đưa súng lên ngắm (0 hông → 1 ngắm xong): theo súng (adsTime), buông ngắm thì về nhanh hơn. Độ toả, góc
    // nhìn (LocalPlayer), lớp kính ống ngắm đều trộn theo đây thay vì nhảy tức thì.
    const adsDur = def ? adsTime(def) : 0.2;
    stance.adsT = wantAim ? Math.min(1, stance.adsT + dt / adsDur) : Math.max(0, stance.adsT - dt / (adsDur * 0.6));
    gun.atts = def ? attsOf(k, slot) : "";
    stance.zoom = def ? zoomOf(def, sight) : 1;
    stance.scoped = !!sight && SIGHTS[sight as SightId]?.scope === true;
    stance.holdFire = inp.fire;

    // Khí tài lớp lính (gadgets.ts): bơm tiêm, M203, ống nhòm, hộp đạn, bao cát, mỏ lết, mìn chống tăng.
    const gadget = heldGadget(room, me);
    if (gadget) {
      const buffered = inp.firePressedAt > 0 && now - inp.firePressedAt <= BUFFER_INPUT;
      const pressed = inp.firePressed || buffered;
      if (pressed && now >= gun.readyAt) {
        inp.firePressed = false;
        inp.firePressedAt = 0;
      }
      inp.fireAfterReload = false;
      gadgetFrame(room, me, gadget, camera, { pressed, held: inp.fire, aim: getSettings().toggleAim ? inp.aimToggle : inp.aimHeld }, now, now >= gun.readyAt);
      return;
    }

    // Độ toả: ngắm thì chụm, đi lại, nhảy thì toả; bắn liền nhiều phát thì toả dần (hồi chậm 0,03 rad/s khi thả cò, đủ
    // để bắn lia liền nhau thấy lệch hẳn, còn nhịp bắn thưa thì vẫn chính xác).
    bloom.current = Math.max(0, bloom.current - dt * 0.03);
    if (def) {
      // Trộn toả hông → toả ngắm theo tiến độ đưa súng lên (ease smoothstep).
      const adsK = stance.adsT * stance.adsT * (3 - 2 * stance.adsT);
      let spread = def.hipSpread + (def.adsSpread - def.hipSpread) * adsK;
      if (stance.moving) spread *= stance.aiming ? 1.6 : stance.speed > 6.5 ? 1.9 : 1.5;
      if (stance.airborne) spread *= 3;
      // Ngồi xổm giảm 35% độ toả (kế hoạch 5.2); nằm yên giảm một nửa.
      if (stance.prone) spread *= stance.moving ? 1 : 0.5;
      else if (stance.crouching) spread *= 0.65;
      // Phụ kiện: tay cầm nghiêng chụm hơn khi bắn hông, choke làm chùm đạn shotgun chụm lại.
      spread *= withAttachments(def, gun.atts).spread;
      // Phát đầu của loạt khi đã ngắm (nòng nằm yên) gần như chính xác: còn 20% độ toả nền. Bắn hông giữ nguyên toả,
      // shotgun không co chùm đạn.
      if (recoil.shot === 0 && def.pellets <= 1) spread *= 1 - 0.8 * adsK;
      stance.spread = spread + bloom.current;
    }

    // Hướng camera, trục ngang.
    const { right, fwd } = tmp.current;
    camera.getWorldDirection(fwd);
    // Cú hất màn hình (punch) chỉ để nhìn: hướng đạn chỉ nhận 30% của nó. Trước đây cộng trọn vào đạn nên giật thật gần gấp đôi
    // (cú hất cộng vào cả góc nhìn thật). Bù ngược 70% quanh trục phải / trục lên của camera.
    if (recoil.punchPitch !== 0 || recoil.punchYaw !== 0) {
      _cr.setFromMatrixColumn(camera.matrixWorld, 0);
      _cu.setFromMatrixColumn(camera.matrixWorld, 1);
      fwd.applyAxisAngle(_cr, -recoil.punchPitch * PUNCH_BULLET_CUT).applyAxisAngle(_cu, -recoil.punchYaw * PUNCH_BULLET_CUT);
    }
    right.set(-fwd.z, 0, fwd.x).normalize();
    // Nhìn qua ống: rung tay nhẹ (LocalPlayer đọc stance.sway*), Shift nín thở làm tay vững; nín tối đa ~4 s rồi thở dốc.
    updateSteady(dt, now, def);
    // Thước đo khoảng cách trong ống: tia thẳng từ mắt, 10 lần/giây.
    if (stance.aiming && stance.scoped && now - lastRange.at > 100) {
      lastRange.at = now;
      stance.range = measureRange(camera.position, fwd, def ? maxRangeOf(def) : 600);
    }

    // Lựu đạn, bom khói, bom choáng: bấm giữ chuột trái là rút chốt (tay vung ra sau), thả ra thì ném; đang giữ mà
    // bấm chuột phải thì ném thấp tay (lăn gần). Đổi món thì cắm lại chốt.
    if (isThrown(slot) && stance.cookAt && !inp.fire) {
      const underhand = inp.aimHeld;
      stance.cookAt = 0;
      stance.throwAt = now;
      gun.readyAt = now + 700;
      const eye = new Vector3(localPosition.x, localPosition.y + (underhand ? 1.0 : 1.5), localPosition.z).addScaledVector(fwd, 0.5);
      const v = fwd.clone().multiplyScalar(underhand ? 8 : 17).add(new Vector3(0, underhand ? 2 : 3.5, 0));
      room.send(Messages.battleThrow, { kind: slot, o: [eye.x, eye.y, eye.z], v: [v.x, v.y, v.z] });
      playThrow();
      setTimeout(() => playSpoon({ x: localPosition.x, y: localPosition.y + 1.5, z: localPosition.z }), 120);
      localAim.yaw = view.yaw;
      localAim.at = now;
      return;
    }

    // Bấm chuột trong lúc đang nạp hay mới rút súng vẫn được giữ lại trong khung buffer,
    // thay vì bị `return` ở dưới nuốt mất hoàn toàn (người chơi thường báo là "game lag").
    const buffered = inp.firePressedAt > 0 && now - inp.firePressedAt <= BUFFER_INPUT;
    if (!inp.fire && !inp.firePressed && !buffered && !inp.fireAfterReload) return;
    // Đang chạy nước rút: giữ nguyên lệnh bấm (không tiêu), giữ chuột đã làm LocalPlayer thôi chạy
    // (holdFire), vài khung sau súng giơ lên là phát bắn ra. Trước đây cú bấm bị nuốt mất ở đây.
    if (stance.sprinting) return;
    const pressed = inp.firePressed || buffered || inp.fireAfterReload;
    const pressedAt = inp.firePressedAt;
    inp.firePressed = false;
    inp.firePressedAt = 0;
    // Lệnh chỉ dùng một lần: nếu vẫn đang nạp thì nhánh dưới đặt lại, nạp xong thì thành đúng một phát.
    // Không xoá thì cờ kẹt ở true mãi và súng tự bắn liên tục dù đã thả chuột.
    inp.fireAfterReload = false;
    if (now < gun.readyAt) return;

    if (isThrown(slot)) {
      if (pressed && !stance.cookAt) {
        stance.cookAt = now;
        playPinPull();
      }
      return;
    }
    // Cất súng (tay cầm dao): chuột trái là đâm.
    if (!slot) {
      if (pressed) melee();
      return;
    }
    if (slot === "mine") {
      if (pressed) room.send(Messages.placeMine);
      return;
    }
    if (!def) return;
    if (!def.auto && !pressed) return;
    // Súng nạp từng viên (S1897): bấm cò giữa lúc nạp thì thôi nạp, bắn luôn bằng các viên đã nhét vào.
    if (reloading && pressed && def.shell && gun.mag > 0 && gun.healUntil <= now) {
      gun.cancelReload?.();
      gun.cancelReload = null;
      gun.reloadUntil = 0;
      gun.reloadBreakAt = now;
    } else if (reloading || gun.healUntil > now) {
      // Đang nạp hoặc đang hồi máu: bấm chuột sẽ thành phát đầu tiên sau khi trở lại.
      if (reloading && pressed) inp.fireAfterReload = true;
      return;
    }
    if (gun.mag <= 0) {
      if (pressed) playDryFire();
      reload();
      return;
    }
    // Lịch thay vì so sánh khoảng cách: cổng cũ đánh giá đúng một lần mỗi khung hình nên tần
    // suất thực là ceil(chu kỳ / thời gian khung) — Vector 1100rpm ra 898rpm, M249 750rpm ra 599
    // rpm ở 30fps. Bắn theo lịch thì RPM trung bình đúng ở mọi tần số khung hình.
    // Minigun: quay nòng một nhịp rồi mới nhả đạn, tốc độ bắn tăng dần theo vòng quay (streaks.ts).
    const rpm = streakRpm(def, now);
    if (rpm <= 0) return;
    const interval = 60000 / rpm;
    if (now < gun.nextShotAt) {
      // Súng phát một bấm nhanh hơn nhịp súng: giữ cú bấm lại (trong khung BUFFER_INPUT) để bắn ngay khi tới nhịp, đừng nuốt.
      if (!def.auto && pressed) inp.firePressedAt = pressedAt || now;
      return;
    }
    fire(def, camera.position, fwd, right);
    noteStreakShot(def, now);
    // Phát kế tiếp cách phát này đúng một chu kỳ. Kiểu cũ `max(next + interval, now)` sau một quãng nghỉ
    // lại đặt mốc = now, nên khung sau (~16ms) bắn thêm phát nữa: trừ đạn hai lần và server (chặn
    // nhanh hơn 80% RPM) từ chối phát thứ hai, băng đạn lệch với server.
    gun.nextShotAt = Math.max(gun.nextShotAt, now) + interval;
  });

  /**
   * Rung tay khi nhìn qua ống (độ lớn theo tư thế: nằm sấp vững nhất, di chuyển rung nhiều) và nín thở bằng Shift: hơi còn
   * thì giữ được ~4 s, cạn thì thở dốc (rung mạnh) tới khi hồi đủ 40%. Kết quả ghi vào stance.sway*, LocalPlayer xoay camera.
   */
  const updateSteady = (dt: number, now: number, def: WeaponDef | undefined) => {
    const scopedNow = !!def && stance.aiming && stance.scoped && stance.adsT > 0.6;
    const wantHold = scopedNow && (keys.has("ShiftLeft") || keys.has("ShiftRight")) && !steady.exhausted;
    stance.holding = wantHold && stance.breath > 0;
    if (stance.holding) {
      stance.breath = Math.max(0, stance.breath - dt / 4);
      if (stance.breath <= 0) steady.exhausted = true;
    } else stance.breath = Math.min(1, stance.breath + dt / (steady.exhausted ? 3 : 2));
    if (steady.exhausted && stance.breath >= 0.4) steady.exhausted = false;
    if (!scopedNow) {
      stance.swayYaw = stance.swayPitch = 0;
      return;
    }
    // Trộn mượt giữa các trạng thái (không giật hình khi bắt đầu / thả nín thở).
    steady.k += ((stance.holding ? 0.12 : steady.exhausted ? 1.7 : 1) - steady.k) * Math.min(1, dt * 6);
    const t = now / 1000;
    const amp = 0.0014 * steady.k * (stance.prone ? 0.3 : stance.crouching ? 0.65 : 1) * (stance.moving ? 2.2 : 1);
    stance.swayYaw = amp * (Math.sin(t * 1.27) + 0.45 * Math.sin(t * 3.1 + 1.3));
    stance.swayPitch = amp * (0.8 * Math.sin(t * 0.93 + 2) + 0.5 * Math.sin(t * 2.7 + 0.4));
  };

  /** Khoảng cách (m) tới vật/người đầu tiên theo tia thẳng từ mắt, 0 nếu không gặp gì trong tầm. */
  const measureRange = (camPos: Vector3, dir: Vector3, max: number): number => {
    const { o } = tmp.current;
    o.copy(camPos).addScaledVector(dir, 0.3);
    const hit = physics.castRay(scratchRayFrom(rapier, o, dir), max, true, undefined, BULLET_GROUPS, undefined, localBody.current ?? undefined);
    let t = hit ? hit.timeOfImpact : Infinity;
    const me = myId(room);
    for (const [id, b] of bodies) {
      if (id === me || !b.alive) continue;
      const h = rayPerson(o, dir, b);
      if (h && h.t < t) t = h.t;
    }
    return t <= max ? Math.round(t + 0.3) : 0;
  };

  /**
   * Mỗi khung hình: rải phần giật còn nợ vào góc nhìn (khoảng 35 ms, không giật cục một khung), thả cò một nhịp thì
   * tâm ngắm hồi về chỗ cũ (phần người chơi đã tự ghì xuống thì thôi), cú hất màn hình dao động tắt dần như lò xo.
   */
  const updateRecoil = (dt: number, now: number) => {
    const take = 1 - Math.exp(-dt / 0.035);
    const dp = recoil.pendPitch * take;
    const dy = recoil.pendYaw * take;
    recoil.pendPitch -= dp;
    recoil.pendYaw -= dy;
    look.pitch = clampPitch(look.pitch - dp);
    look.yaw += dy;
    recoil.pitch += dp;
    recoil.yaw += dy;
    const def = WEAPON.get(gun.weapon);
    const interval = def ? 60000 / def.rpm : 100;
    const idle = now - gun.lastShot;
    if (idle > Math.max(140, interval * 1.3)) {
      // Loạt bắn kết thúc: về lại phát đầu, tâm ngắm trôi về chỗ cũ.
      recoil.shot = 0;
      const back = 1 - Math.exp(-dt * 7);
      const bp = recoil.pitch * back;
      const by = recoil.yaw * back;
      recoil.pitch -= bp;
      recoil.yaw -= by;
      look.pitch = clampPitch(look.pitch + bp);
      look.yaw -= by;
    }
    // Lò xo tắt dần (gần tới hạn): hất lên rồi về, không nảy qua lại.
    const kStiff = 260;
    const damp = 27;
    recoil.vPitch += (-kStiff * recoil.punchPitch - damp * recoil.vPitch) * dt;
    recoil.vYaw += (-kStiff * recoil.punchYaw - damp * recoil.vYaw) * dt;
    recoil.vRoll += (-kStiff * recoil.punchRoll - damp * recoil.vRoll) * dt;
    recoil.punchPitch += recoil.vPitch * dt;
    recoil.punchYaw += recoil.vYaw * dt;
    recoil.punchRoll += recoil.vRoll * dt;
    recoil.kick = Math.max(0, recoil.kick - dt * 5);
  };

  const fire = (def: WeaponDef, camPos: Vector3, fwd: Vector3, right: Vector3) => {
    const now = performance.now();
    const { o, d, p } = tmp.current;
    gun.lastShot = now;
    // Súng vừa rút xong: bắn sớm hơn bình thường một chút, và lỡ tay khi vừa rời tay chạy.
    if (now < gun.raiseUntil) {
      recoil.pendPitch += def.recoil * 0.5;
      stance.spread = stance.spread * 1.35 + 0.004;
    }
    gun.mag -= 1;
    const me = myId(room);
    // Điểm muốn bắn: tia từ camera qua tâm ngắm, bỏ qua đoạn từ camera tới trước mặt nhân vật (khỏi trúng chính mình).
    const first = stance.firstPerson;
    const skip = first ? 0.3 : Math.max(0, (localPosition.x - camPos.x) * fwd.x + (localPosition.y + 1.5 - camPos.y) * fwd.y + (localPosition.z - camPos.z) * fwd.z) + 0.6;
    const maxRange = maxRangeOf(def);
    o.copy(camPos).addScaledVector(fwd, skip);
    let aimT = maxRange;
    const hitCam = physics.castRay(scratchRayFrom(rapier, o, fwd), maxRange, true, undefined, BULLET_GROUPS, undefined, localBody.current ?? undefined);
    if (hitCam) aimT = hitCam.timeOfImpact;
    const team = room.state.players.get(me)?.team ?? "";
    for (const [id, b] of bodies) {
      if (!enemy(id, b, me, team)) continue;
      const h = rayPerson(o, fwd, b);
      if (h && h.t < aimT) aimT = h.t;
    }
    p.copy(o).addScaledVector(fwd, aimT);
    // Nghiêng người (góc thứ ba): ngực lệch sang bên khoảng 0,7 phần độ lệch của đầu (góc nhất thì camera đã lệch sẵn).
    const leanChest = stance.lean * LEAN.side * 0.7;
    // Đầu nòng: trước ngực lệch phải (góc thứ ba), hay ngay dưới mắt (góc nhất / ống ngắm).
    let muzzle = first
      ? camPos.clone().addScaledVector(fwd, 0.4).addScaledVector(right, 0.08).add(new Vector3(0, -0.07, 0))
      : new Vector3(localPosition.x, localPosition.y + (stance.prone ? 0.36 : stance.crouching ? 1.05 : 1.42), localPosition.z).addScaledVector(right, (stance.prone ? 0.12 : 0.28) + leanChest).addScaledVector(fwd, stance.prone ? 1.35 : 0.75);
    // Góc thứ ba: lấy đúng đầu nòng khẩu súng trên tay nhân vật.
    const held = first ? null : localAvatar.current?.getObjectByName("weapon");
    if (held?.visible) {
      const at = held.localToWorld(new Vector3(...muzzleOffset(def.id, gun.atts)));
      if (at.distanceTo(localPosition) < 3) muzzle = at;
    }
    // Đầu nòng thò qua tường (đứng sát vật cản): đạn xuất phát ngay mặt tường phía mình, không bắn xuyên qua được.
    {
      const from = first ? camPos.clone() : new Vector3(localPosition.x, localPosition.y + (stance.prone ? 0.36 : stance.crouching ? 1.05 : 1.42), localPosition.z).addScaledVector(fwd, stance.prone ? 0.6 : 0).addScaledVector(right, leanChest);
      const to = muzzle.clone().sub(from);
      const len = to.length();
      if (len > 1e-3) {
        to.divideScalar(len);
        const block = physics.castRay(scratchRayFrom(rapier, from, to), len, true, undefined, BULLET_GROUPS, undefined, localBody.current ?? undefined);
        if (block) muzzle = from.addScaledVector(to, Math.max(0, block.timeOfImpact - 0.06));
      }
    }
    const rays: [number, number, number][] = [];
    const hits: FireMessage["hits"] = [];
    const ends: { at: Vector3; s: number }[] = [];
    const o3: [number, number, number] = [muzzle.x, muzzle.y, muzzle.z];
    // Thước ngắm chỉnh ở cự ly `zero`: nòng ngóc lên một chút để đường đạn cắt tâm ngắm đúng ở cự ly đó.
    const lift = weaponDrop(def, stance.zero) / stance.zero;
    const steps = bulletSteps(def.velocity, maxRange);
    const a3 = new Vector3();
    const b3 = new Vector3();
    const cd = new Vector3();
    // Sức xuyên theo cỡ đạn (súng trường xuyên vách gỗ, tôn gần như nguyên vẹn; tiểu liên, chì shotgun yếu hơn).
    const cal = caliberOf(def);
    for (let k = 0; k < def.pellets; k++) {
      d.copy(p).sub(muzzle).normalize();
      // Lệch ngẫu nhiên trong hình nón độ toả.
      const spread = stance.spread * (def.pellets > 1 ? 1 : 0.5 + Math.random() * 0.5);
      const a = Math.random() * Math.PI * 2;
      const r = Math.sqrt(Math.random()) * spread;
      const up = new Vector3().crossVectors(d, right).normalize();
      d.addScaledVector(right, Math.cos(a) * r).addScaledVector(up, Math.sin(a) * r);
      d.y += lift * Math.sqrt(1 - d.y * d.y);
      d.normalize();
      rays.push([d.x, d.y, d.z]);
      // RPG: server dò đường bay và báo nổ; vệt đạn vẽ theo tin "shot" server gửi về.
      if (def.explosive) continue;
      const d3: [number, number, number] = [d.x, d.y, d.z];
      // Đạn bay theo đường cong: dò từng đoạn dây cung, gặp tường hay người trước thì dừng.
      let sHit = maxRange;
      let normal = { x: 0, y: 1, z: 0 };
      let target = "";
      let part: "head" | "body" = "body";
      let wall = false;
      const battleIndex = mapForState(room.state).index;
      // Vách gỗ, tường vữa mỏng: đạn xuyên qua một lần (như server, xem bulletThrough), để lỗ hai mặt.
      let pens = 0;
      // Khối công trình chặn đạn (để xét đạn nảy, như server).
      let wallBox = -1;
      for (let i = 1; i < steps.length; i++) {
        a3.set(...bulletAt(o3, d3, def.velocity, steps[i - 1]!));
        b3.set(...bulletAt(o3, d3, def.velocity, steps[i]!));
        const len = cd.subVectors(b3, a3).length();
        cd.divideScalar(len || 1);
        let t = len;
        const cast = (ox: number, oy: number, oz: number, max: number) =>
          physics.castRayAndGetNormal(scratchRay(rapier, ox, oy, oz, cd.x, cd.y, cd.z), max, true, undefined, BULLET_GROUPS, undefined, localBody.current ?? undefined);
        let hw = cast(a3.x, a3.y, a3.z, len);
        let offset = 0;
        if (hw && pens < 1) {
          const bi = wreck.colliderBox.get(hw.collider.handle) ?? -1;
          const box = bi >= 0 ? battleIndex.boxes[bi] : undefined;
          const tin = hw.timeOfImpact;
          const tout = box && penetrableBy(box, cal) ? boxSpan(battleIndex, bi, [a3.x, a3.y, a3.z], [cd.x, cd.y, cd.z])[1] : Infinity;
          if (box && tout < Infinity && penetration(box, cal, tout - tin) > 0) {
            pens++;
            // Lỗ đạn ở mặt vào và mặt ra của vách (đạn tới nơi thì mới phụt bụi).
            const arrive = now / 1000 + (steps[i - 1]! + (tin / (len || 1)) * (steps[i]! - steps[i - 1]!)) / def.velocity;
            const n = hw.normal;
            effects.impacts.push({ x: a3.x + cd.x * tin, y: a3.y + cd.y * tin, z: a3.z + cd.z * tin, nx: n.x, ny: n.y, nz: n.z, born: now / 1000, blood: false, size: 0.8, at: arrive });
            effects.impacts.push({ x: a3.x + cd.x * tout, y: a3.y + cd.y * tout, z: a3.z + cd.z * tout, nx: -n.x, ny: -n.y, nz: -n.z, born: now / 1000, blood: false, size: 0.9, at: arrive });
            offset = tout + 0.01;
            hw = offset < len ? cast(a3.x + cd.x * offset, a3.y + cd.y * offset, a3.z + cd.z * offset, len - offset) : null;
          }
        }
        if (hw) {
          t = offset + hw.timeOfImpact;
          normal = hw.normal;
          wall = true;
          wallBox = wreck.colliderBox.get(hw.collider.handle) ?? -1;
        }
        for (const [id, b] of bodies) {
          if (!enemy(id, b, me, team)) continue;
          const h = rayPerson(a3, cd, b);
          if (h && h.t < t) {
            t = h.t;
            target = id;
            part = h.part;
          }
        }
        if (target || wall) {
          sHit = steps[i - 1]! + (t / (len || 1)) * (steps[i]! - steps[i - 1]!);
          break;
        }
      }
      const end = new Vector3(...bulletAt(o3, d3, def.velocity, sHit));
      ends.push({ at: end, s: sHit });
      if (target) hits.push({ target, part, d: sHit, ray: k });
      // Đạn sượt vào kim loại / bê tông: nảy đi (phản xạ qua mặt khối, tính y như server), tóe lửa, rít; viên nảy trúng
      // người thì báo với quãng đường tính cả đoạn nảy (server kiểm tra lại, sát thương giảm).
      let bounce: { d: [number, number, number] } | null = null;
      if (wall && !target && wallBox >= 0) bounce = ricochet(battleIndex, wallBox, [end.x, end.y, end.z], [cd.x, cd.y, cd.z]);
      if (bounce) {
        const rd = new Vector3(...bounce.d);
        const from = end.clone().addScaledVector(rd, 0.02);
        const back = physics.castRay(new rapier.Ray(from, rd), RICOCHET.range, true, undefined, BULLET_GROUPS, undefined, localBody.current ?? undefined);
        let t2 = back ? back.timeOfImpact : RICOCHET.range;
        let hit2 = "";
        let part2: "head" | "body" = "body";
        for (const [id, b] of bodies) {
          if (!enemy(id, b, me, team)) continue;
          const h = rayPerson(from, rd, b);
          if (h && h.t < t2) {
            t2 = h.t;
            hit2 = id;
            part2 = h.part;
          }
        }
        const arrive = now / 1000 + sHit / def.velocity;
        const stop = from.clone().addScaledVector(rd, t2);
        // Không vẽ vệt đạn cho viên nảy: trông y như viên thứ hai bắn ra. Tia lửa văng theo hướng nảy đã có (Decals, `ricochet`).
        if (hit2) {
          hits.push({ target: hit2, part: part2, d: sHit + 0.02 + t2, ray: k });
          const at2 = arrive + t2 / (def.velocity * 0.4);
          effects.impacts.push({ x: stop.x, y: stop.y, z: stop.z, nx: -rd.x, ny: -rd.y, nz: -rd.z, born: now / 1000, blood: true, size: 0.7, at: at2 });
          sprayBlood(stop.x, stop.y, stop.z, rd.x, rd.y, rd.z, { head: part2 === "head", strength: 0.5, at: at2 });
        }
        if (k < 2) playRicochet({ x: end.x, y: end.y, z: end.z }, arrive - now / 1000);
      }
      if (target || wall) {
        const size = def.class === "sniper" ? 1.35 : def.class === "dmr" ? 1.15 : def.pellets > 1 ? 0.6 : def.class === "smg" || def.class === "pistol" ? 0.85 : 1;
        const arrive = now / 1000 + sHit / def.velocity;
        effects.impacts.push({ x: end.x, y: end.y, z: end.z, nx: target ? -cd.x : normal.x, ny: target ? -cd.y : normal.y, nz: target ? -cd.z : normal.z, born: now / 1000, blood: !!target, size, at: arrive, ...(bounce ? { ricochet: bounce.d } : {}) });
        // Trúng người: máu phụt ra (sương máu, giọt bắn ra sau lưng); từng viên shotgun thì nhỏ hơn.
        if (target) sprayBlood(end.x, end.y, end.z, cd.x, cd.y, cd.z, { head: part === "head", strength: def.pellets > 1 ? 0.45 : 1, at: arrive });
        // Trúng người: máu bắn lên tường, sàn phía sau (nếu có gần đó).
        if (target && k < 3) {
          const behind = physics.castRayAndGetNormal(scratchRayFrom(rapier, end, cd), 2.6, true, undefined, BULLET_GROUPS, undefined, localBody.current ?? undefined);
          if (behind) {
            const at = end.clone().addScaledVector(cd, behind.timeOfImpact);
            effects.splats.push({ x: at.x, y: at.y, z: at.z, nx: behind.normal.x, ny: behind.normal.y, nz: behind.normal.z, scale: (part === "head" ? 1.2 : 0.8) * (1 - behind.timeOfImpact / 4) });
          }
        }
      }
    }
    const seconds = now / 1000;
    // Vệt đạn: góc nhất thì bay ra từ đầu nòng khẩu súng trước mặt (chỗ lửa đầu nòng), không phải từ mắt.
    const from = first && muzzleView.valid ? new Vector3(muzzleView.x, muzzleView.y, muzzleView.z) : muzzle;
    // Đang ngắm/soi: súng vẽ bằng FOV gốc còn vệt bằng FOV phóng, nên vệt bắt đầu ở nòng thành cái nêm to lệch tâm.
    // Bắt đầu vệt xa 9 m dọc đường đạn (đúng lúc đạn tới đó), mắt không phân biệt được.
    const lead = stance.aiming ? 9 : 0;
    if (!def.explosive)
      for (const e of ends) {
        const k = lead && e.s > lead * 1.5 ? lead / from.distanceTo(e.at) : 0;
        effects.tracers.push({ ox: from.x + (e.at.x - from.x) * k, oy: from.y + (e.at.y - from.y) * k, oz: from.z + (e.at.z - from.z) * k, ex: e.at.x, ey: e.at.y, ez: e.at.z, born: seconds + (k ? lead / def.velocity : 0), mine: true, speed: def.velocity });
      }
    // Lửa đầu nòng: góc nhất thì ViewModel tự vẽ trên súng; góc ba vẽ ở đầu nòng thật.
    const eff = withAttachments(def, gun.atts);
    // Giảm thanh, che lửa: không loé lửa (không lộ vị trí), giảm thanh thì tiếng đục nhỏ.
    if (!first && !eff.flashless) effects.flashes.push({ x: muzzle.x, y: muzzle.y, z: muzzle.z, born: seconds });
    gun.flashless = eff.flashless;
    playGunshot(def.id, muzzle, true, eff.suppressed);
    if (def.class !== "sniper" && def.class !== "shotgun" && def.class !== "launcher") playShotMechanics(def.id);
    // Vỏ đạn văng ra cửa thoát bên phải (súng khoá nòng: văng khi kéo khoá, sau phát bắn một chút; shotgun hai nòng
    // bẻ ra lúc nạp đạn).
    if ((def.class !== "shotgun" || def.pump) && def.class !== "launcher") {
      let ex: Vector3;
      let rx = right.x;
      let rz = right.z;
      if (first && eject.valid) {
        ex = new Vector3(eject.x, eject.y, eject.z);
        rx = eject.rx;
        rz = eject.rz;
      } else if (held?.visible) ex = held.localToWorld(new Vector3(...ejectPort(def.id)));
      else ex = muzzle.clone().addScaledVector(fwd, -0.5);
      const bolt = def.class === "sniper" || !!def.pump;
      const sp = 1.6 + Math.random() * 1.2;
      effects.casings.push({
        x: ex.x,
        y: ex.y,
        z: ex.z,
        vx: rx * sp + fwd.x * (Math.random() * 0.6 - 0.4),
        vy: 1.2 + Math.random() * 1.1,
        vz: rz * sp + fwd.z * (Math.random() * 0.6 - 0.4),
        at: seconds + (def.pump ? 0.3 : bolt ? 0.55 : 0),
        kind: def.pump ? "shotgun" : "brass",
        size: def.class === "pistol" || def.class === "smg" ? 0.75 : bolt || def.class === "dmr" ? 1.3 : 1,
      });
    }
    if (def.class === "sniper") setTimeout(() => playBolt(), 450);
    // Shotgun bơm: kéo ốp lót tay lên đạn ngay sau phát bắn (vỏ đạn đỏ văng ra lúc kéo về).
    if (def.pump) setTimeout(() => playPump(), 220);
    // Dấu trúng báo từ máy mình nhưng hiện lúc đạn TỚI nơi (d / sơ tốc giây sau): trước đây hiện ngay lúc bóp cò, tức 0,4 s
    // trước khi viên 300 m chạm đích. Server vẫn giữ quyền quyết định: tin Messages.hit về trước thì chờ (xem handler), về sau
    // thì điền số thật vào dấu đang hiện. `part` đã đến từ rayPerson, tức đã dùng HITBOX chung với server.
    if (hits.length) {
      const sent = performance.now();
      const delay = Math.min(...hits.map((h) => h.d)) / def.velocity;
      const mark: LocalMark = { sent, arrive: sent + delay * 1000, kind: hits.some((h) => h.part === "head") ? "head" : "body", shown: false, data: null };
      localMarks.push(mark);
      if (delay < 0.03) presentMark(mark);
      else setTimeout(() => presentMark(mark), delay * 1000);
    }
    room.send(Messages.fire, { weapon: def.id, o: [muzzle.x, muzzle.y, muzzle.z], rays, hits } satisfies FireMessage);
    // Giật: dồn vào góc nhìn trong vài khung hình tới (updateRecoil), hất màn hình một cái, súng trên tay lùi lại.
    const raw = recoilFor(def, recoil.shot, stance);
    // Phụ kiện đỡ giật: bù giật, tay cầm, báng; chân chống chỉ đỡ khi nằm sấp, đứng yên.
    const bipod = stance.prone && !stance.moving ? eff.proneRecoil : 1;
    // Qua ống phóng đại thì cùng góc giật nhìn thành nhảy quá xa (mục tiêu văng khỏi ống): giảm theo căn của mức phóng.
    const scopeK = stance.aiming && stance.scoped ? Math.min(1, Math.sqrt(4 / stance.zoom)) : 1;
    const up = raw.up * eff.recoilV * bipod * scopeK;
    const side = raw.side * eff.recoilH * bipod * scopeK;
    recoil.shot++;
    recoil.pendPitch += up;
    recoil.pendYaw += side;
    const punch = PUNCH[def.class];
    recoil.vPitch += up * punch.pitch * 60;
    recoil.vYaw += side * 35 + (Math.random() - 0.5) * up * 12;
    recoil.vRoll += (Math.random() - 0.5) * 2 * punch.roll * 70 * scopeK;
    recoil.kick = Math.min(1.4, recoil.kick + punch.body);
    recoil.fired++;
    recoil.power = punch.body;
    bloom.current = Math.min(def.hipSpread, bloom.current + def.recoil * 0.25);
    localMotion.firing = (localMotion.firing + 1) % 65536;
    localAim.yaw = view.yaw;
    localAim.at = now;
    if (gun.mag <= 0) setTimeout(reload, 200);
  };

  return null;
}

/** Gục rồi: chuyển sang xem người còn sống kế tiếp. */
export function nextSpectate(room: IslandRoom) {
  // Đồng đội: xem người trong đội mình trước (để chọn máy nhập vào).
  const team = room.state.players.get(myId(room))?.team ?? "";
  const all = [...room.state.players.entries()].filter(([, p]) => p.alive);
  const mates = team ? all.filter(([, p]) => p.team === team) : [];
  const alive = (mates.length ? mates : all).map(([id]) => id);
  if (!alive.length) return;
  const cur = getBattleHud().spectating;
  const i = alive.indexOf(cur);
  setBattleHud({ spectating: alive[(i + 1) % alive.length]! });
}

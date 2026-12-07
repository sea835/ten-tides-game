import { useLayoutEffect, type RefObject } from "react";
import { Bone, Matrix4, MeshStandardMaterial, Skeleton, SkinnedMesh, Vector3, type Group, type Material } from "three";
import type { WeaponClass } from "@tentides/content";
import { camoTexture } from "../camo.ts";
import { drawOnTop } from "../GunModel.tsx";
import type { Template } from "../character/skin.tsx";
import { VIEW_LAYER } from "./ViewModel.tsx";

// Hai cánh tay MakeHuman trước mặt (soldier_arms, scripts/assets/soldier_fp.py): cẳng tay, bàn tay và 15 xương ngón mỗi
// bên. Mỗi xương là con trực tiếp của nhóm nó bám (súng, chỗ đỡ, dao, lựu đạn), ma trận tính một lần khi đổi món cầm:
// cổ tay đặt vào chỗ nắm, cẳng tay chĩa về khuỷu (giữ độ dài thật), ngón uốn theo kiểu cầm (GRIPS).

/**
 * Tư thế một cánh tay trong toạ độ nhóm cha: cổ tay, một điểm phía khuỷu (chỉ lấy hướng), trục bàn tay (cổ tay → khớp
 * ngón) và pháp tuyến lòng bàn tay.
 */
export interface ArmPose {
  wrist: [number, number, number];
  elbow: [number, number, number];
  axis: [number, number, number];
  palm: [number, number, number];
}

type Curl = [number, number, number];
/** Độ gập (độ) ba đốt mỗi ngón; ngón cái đốt 1 là vắt ngang lòng bàn tay (âm = vắt vào), đốt 2–3 gập. */
export interface Grip {
  thumb: Curl;
  index: Curl;
  middle: Curl;
  ring: Curl;
  pinky: Curl;
}

const FINGERS = ["thumb", "index", "middle", "ring", "pinky"] as const;

export const GRIPS = {
  /** Tay cầm súng: ngón trỏ duỗi tới cò, ba ngón dưới ôm thân tay cầm, ngón cái vắt trên đỉnh. */
  trigger: { thumb: [-35, 25, 25], index: [12, 22, 12], middle: [62, 72, 40], ring: [66, 74, 40], pinky: [70, 72, 38] },
  /** Báng súng ngắn mảnh hơn: ba ngón dưới quặp sâu hơn. */
  pistolTrigger: { thumb: [-38, 28, 25], index: [14, 24, 12], middle: [68, 78, 44], ring: [72, 80, 44], pinky: [75, 78, 40] },
  /** Đỡ ốp lót tay: khum lòng, ngón quặp lên sườn phải. */
  support: { thumb: [-20, 10, 10], index: [38, 42, 22], middle: [44, 48, 26], ring: [48, 50, 26], pinky: [52, 50, 26] },
  /** Ốp lót tay to (súng máy, ống phóng): khum rộng hơn. */
  supportWide: { thumb: [-12, 6, 6], index: [28, 32, 16], middle: [34, 38, 18], ring: [38, 40, 18], pinky: [42, 40, 18] },
  /** Tay cầm đứng dưới nòng: nắm trọn như tay cầm súng, cả ngón trỏ. */
  vgrip: { thumb: [-40, 25, 20], index: [58, 68, 40], middle: [62, 72, 40], ring: [66, 74, 40], pinky: [70, 72, 38] },
  /** Tay cầm nghiêng: lòng bàn tay áp mặt nghiêng, ngón chỉ khép hờ. */
  agrip: { thumb: [-25, 15, 10], index: [30, 35, 20], middle: [35, 40, 22], ring: [38, 42, 22], pinky: [42, 42, 22] },
  /** Tay trái ôm ngoài tay phải trên báng súng ngắn. */
  pistolSupport: { thumb: [-10, 5, 5], index: [50, 55, 30], middle: [55, 60, 32], ring: [58, 60, 32], pinky: [60, 60, 30] },
  /** Nắm chặt cán dao. */
  knife: { thumb: [-45, 30, 30], index: [72, 78, 45], middle: [75, 80, 45], ring: [78, 80, 45], pinky: [80, 80, 42] },
  /** Ôm quả lựu đạn (khối tròn) trong lòng bàn tay. */
  grenade: { thumb: [-30, 20, 15], index: [40, 45, 30], middle: [45, 50, 30], ring: [48, 50, 30], pinky: [50, 50, 28] },
} satisfies Record<string, Grip>;

export interface ArmSpec {
  pose: ArmPose;
  grip: Grip;
}

// Toạ độ súng: gốc ở tay cầm, nòng +z, bên phải khẩu súng là −x. Cò ở y ≈ +0.02 (trigger() trong GunModel).
const ELBOW_R: [number, number, number] = [-0.13, -0.24, -0.36];
const ELBOW_L: [number, number, number] = [0.2, -0.22, -0.36];
/** Tay phải nắm tay cầm: lòng bàn tay áp sườn trái tay cầm, cổ tay ngang tầm cò, ngón cái vắt trên đỉnh. */
const RIGHT: ArmPose = { wrist: [-0.032, 0.012, -0.075], elbow: ELBOW_R, axis: [0, 0.05, 1], palm: [1, 0, 0] };
// Tay trái (toạ độ chỗ đỡ, supportOffset):
/** Đỡ ốp lót tay: ngửa lòng bàn tay, ngón quặp lên sườn phải, ngón cái sườn trái. */
const LEFT: ArmPose = { wrist: [0.045, -0.05, -0.05], elbow: ELBOW_L, axis: [-0.6, 0.25, 1], palm: [0, 1, 0] };
/** Tay cầm đứng: nắm từ bên trái, lòng bàn tay quay sang phải, ngón cái trên đỉnh. */
const LEFT_VGRIP: ArmPose = { wrist: [0.032, 0.035, -0.07], elbow: ELBOW_L, axis: [-0.25, 0.05, 1], palm: [-1, 0, 0] };
/** Tay cầm nghiêng: lòng bàn tay chếch lên áp mặt nghiêng. */
const LEFT_AGRIP: ArmPose = { wrist: [0.04, -0.01, -0.06], elbow: ELBOW_L, axis: [-0.3, 0.1, 1], palm: [-0.6, 0.8, 0] };
/** Súng ngắn: lòng bàn tay trái áp sườn trái báng, ngón quặp chéo xuống ôm ngoài các ngón tay phải. */
const LEFT_PISTOL: ArmPose = { wrist: [0.03, -0.01, -0.05], elbow: [0.16, -0.25, -0.34], axis: [-0.3, -0.4, 1], palm: [-1, 0.3, 0] };
// Dao, lựu đạn (toạ độ camera, −z phía trước; món cầm ở gốc): cổ tay dưới món, ngón cái chĩa tới trước.
const KNIFE: ArmPose = { wrist: [-0.025, -0.075, 0.01], elbow: [0.08, -0.3, 0.3], axis: [0, 1, -0.15], palm: [1, 0, 0] };
const GRENADE: ArmPose = { wrist: [-0.03, -0.07, 0.02], elbow: [0.08, -0.3, 0.3], axis: [0, 1, -0.2], palm: [1, 0.2, 0] };

/** Các tư thế (dev: chỉnh tại chỗ qua window.__tentides.armPoses / armGrips rồi gọi placeArms()). */
export const ARM_POSES = { RIGHT, LEFT, LEFT_VGRIP, LEFT_AGRIP, LEFT_PISTOL, KNIFE, GRENADE };

const SPEC = {
  right: { pose: RIGHT, grip: GRIPS.trigger },
  rightPistol: { pose: RIGHT, grip: GRIPS.pistolTrigger },
  left: { pose: LEFT, grip: GRIPS.support },
  leftWide: { pose: LEFT, grip: GRIPS.supportWide },
  leftVgrip: { pose: LEFT_VGRIP, grip: GRIPS.vgrip },
  leftAgrip: { pose: LEFT_AGRIP, grip: GRIPS.agrip },
  leftPistol: { pose: LEFT_PISTOL, grip: GRIPS.pistolSupport },
  knife: { pose: KNIFE, grip: GRIPS.knife },
  grenade: { pose: GRENADE, grip: GRIPS.grenade },
} satisfies Record<string, ArmSpec>;

export const KNIFE_ARM: ArmSpec = SPEC.knife;
export const GRENADE_ARM: ArmSpec = SPEC.grenade;

/** Tay phải trên súng theo loại súng. */
export function rightArm(cls: WeaponClass): ArmSpec {
  return cls === "pistol" ? SPEC.rightPistol : SPEC.right;
}

/** Tay trái theo loại súng và tay cầm dưới nòng (cùng thứ tự ưu tiên với supportOffset). */
export function leftArm(cls: WeaponClass, atts: string): ArmSpec {
  if (cls === "pistol") return SPEC.leftPistol;
  const list = atts.split(",");
  if (list.includes("vgrip")) return SPEC.leftVgrip;
  if (list.includes("agrip")) return SPEC.leftAgrip;
  return cls === "lmg" || cls === "launcher" ? SPEC.leftWide : SPEC.left;
}

const _pm = new Vector3();
const _x3 = new Vector3();

/** Ma trận xoay có cột 0 = trục bàn tay, cột 1 = lòng bàn tay (vuông góc hoá theo trục), cột 2 = tích có hướng. */
function armBasis(axis: Vector3, palm: Vector3, out: Matrix4): Matrix4 {
  _pm.copy(palm).addScaledVector(axis, -palm.dot(axis)).normalize();
  return out.makeBasis(axis, _pm, _x3.crossVectors(axis, _pm));
}

const deg = Math.PI / 180;

/**
 * Ma trận của mọi xương một bên tay. `spec` null: thu cả cánh tay về một điểm (dao, lựu đạn chỉ dùng tay phải).
 * Tư thế gốc (soldier_fp.py): tay buông thẳng, trục bàn tay −y, lòng bàn tay quay vào thân (trái −x, phải +x); cẳng tay
 * xoay cùng lòng bàn tay để cổ tay không vặn xoắn. Mỗi đốt ngón: D = D_cha · T(p) · R(trục gập, góc) · T(−p), trong đó p
 * và trục gập (trục y của xương) đọc từ tư thế gốc; ma trận xương = D · tư thế gốc.
 */
export function placeArm(get: (n: string) => Bone, rest: (n: string) => Matrix4, side: "L" | "R", spec: ArmSpec | null) {
  const fore = get(`fore_${side}`);
  const hand = get(`hand_${side}`);
  const fingers = FINGERS.flatMap((f) => [1, 2, 3].map((i) => `${f}_0${i}_${side}`));
  for (const b of [fore, hand, ...fingers.map(get)]) b.matrixWorldNeedsUpdate = true;
  if (!spec) {
    for (const b of [fore, hand, ...fingers.map(get)]) b.matrix.makeScale(0, 0, 0);
    return;
  }
  const { pose, grip } = spec;
  const r0 = armBasis(new Vector3(0, -1, 0), new Vector3(side === "L" ? -1 : 1, 0, 0), new Matrix4()).transpose();
  const restW = new Vector3().setFromMatrixPosition(rest(hand.name));
  const restE = new Vector3().setFromMatrixPosition(rest(fore.name));
  const w = new Vector3(...pose.wrist);
  const palm = new Vector3(...pose.palm).normalize();
  const t = new Matrix4();
  const dHand = new Matrix4()
    .makeTranslation(w)
    .multiply(armBasis(new Vector3(...pose.axis).normalize(), palm, new Matrix4()).multiply(r0))
    .multiply(t.makeTranslation(-restW.x, -restW.y, -restW.z));
  hand.matrix.copy(dHand).multiply(rest(hand.name));
  const af = w.clone().sub(new Vector3(...pose.elbow)).normalize();
  const e = w.clone().addScaledVector(af, -restW.distanceTo(restE));
  fore.matrix
    .makeTranslation(e)
    .multiply(armBasis(af, palm, new Matrix4()).multiply(r0))
    .multiply(t.makeTranslation(-restE.x, -restE.y, -restE.z))
    .multiply(rest(fore.name));
  const p = new Vector3();
  const a = new Vector3();
  const rot = new Matrix4();
  for (const f of FINGERS) {
    const d = dHand.clone();
    grip[f].forEach((angle, i) => {
      const name = `${f}_0${i + 1}_${side}`;
      const r = rest(name);
      p.setFromMatrixPosition(r);
      a.setFromMatrixColumn(r, 1).normalize();
      d.multiply(t.makeTranslation(p.x, p.y, p.z)).multiply(rot.makeRotationAxis(a, angle * deg)).multiply(t.makeTranslation(-p.x, -p.y, -p.z));
      get(name).matrix.copy(d).multiply(r);
    });
  }
}

const armCache = new Map<string, Material>();
/** Vật liệu tay: tay áo mặc vải rằn ri đang mặc (UV MakeHuman trải cả bộ: lặp dày như skin.tsx), găng giữ ảnh gốc. */
function armMaterial(src: Material, outfit: string): Material {
  const sleeve = /casualsuit|shirt/i.test(src.name);
  const key = sleeve ? `sleeve|${outfit}` : src.uuid;
  let m = armCache.get(key);
  if (!m) {
    let base: MeshStandardMaterial;
    if (sleeve) {
      const map = camoTexture(outfit).clone();
      map.repeat.set(7, 7);
      map.needsUpdate = true;
      base = new MeshStandardMaterial({ map, roughness: 0.92 });
    } else base = (src as MeshStandardMaterial).clone();
    base.userData.detail = "none";
    m = drawOnTop(base);
    armCache.set(key, m);
  }
  return m;
}

/** Các bộ tay đang dựng (dev: placeArms() đặt lại hết sau khi sửa tư thế). */
const placers = new Set<() => void>();
if (import.meta.env.DEV) {
  const w = window as unknown as { __tentides?: Record<string, unknown> };
  w.__tentides ??= {};
  Object.assign(w.__tentides, { armPoses: ARM_POSES, armGrips: GRIPS, placeArms: () => placers.forEach((f) => f()) });
}

/**
 * Hai cánh tay có xương: xương tay phải là con của `right` (súng, dao, lựu đạn), tay trái của `left` (chỗ đỡ: theo nó
 * khi thay đạn). Không có `left` thì thu tay trái lại (dao, lựu đạn cầm một tay).
 */
export function SkinArms({ tpl, outfit, right, left, rightSpec, leftSpec }: { tpl: Template; outfit: string; right: RefObject<Group | null>; left?: RefObject<Group | null>; rightSpec: ArmSpec; leftSpec?: ArmSpec }) {
  useLayoutEffect(() => {
    const r = right.current;
    const l = left?.current ?? null;
    if (!r) return;
    const sk = tpl.meshes[0]!.skeleton;
    const bones = sk.bones.map((b) => {
      const bone = new Bone();
      bone.name = b.name;
      bone.matrixAutoUpdate = false;
      (b.name.endsWith("_L") && l ? l : r).add(bone);
      return bone;
    });
    const byName = new Map(bones.map((b) => [b.name, b]));
    const get = (n: string) => byName.get(n)!;
    const rest = (n: string) => tpl.rest.get(n)!;
    const place = () => {
      placeArm(get, rest, "R", rightSpec);
      placeArm(get, rest, "L", l && leftSpec ? leftSpec : null);
    };
    place();
    placers.add(place);
    const skeleton = new Skeleton(bones, sk.boneInverses.map((m) => m.clone()));
    const meshes = tpl.meshes.map((src) => {
      const mesh = new SkinnedMesh(src.geometry, armMaterial(src.material as Material, outfit));
      mesh.bind(skeleton, new Matrix4());
      mesh.frustumCulled = false;
      mesh.renderOrder = 1;
      mesh.layers.set(VIEW_LAYER);
      r.add(mesh);
      return mesh;
    });
    return () => {
      placers.delete(place);
      for (const m of meshes) r.remove(m);
      for (const b of bones) b.removeFromParent();
      skeleton.dispose();
    };
  }, [tpl, outfit, right, left, rightSpec, leftSpec]);
  return null;
}

import { useEffect, useState } from "react";
import { useThree, type RootState } from "@react-three/fiber";
import type { WebGPURenderer } from "three/webgpu";
import {
  Box3,
  BoxGeometry,
  BufferGeometry,
  CylinderGeometry,
  DoubleSide,
  Euler,
  LatheGeometry,
  Matrix4,
  Group,
  type Material,
  type Mesh,
  MeshStandardMaterial,
  type Object3D,
  Quaternion,
  SphereGeometry,
  TorusGeometry,
  Vector2,
  Vector3,
} from "three";
import { Part } from "./gpu/parts.tsx";
import { mergeGeometries } from "three/examples/jsm/utils/BufferGeometryUtils.js";
import { skinMaterial, skinViewMaterial } from "./skinMaterials.ts";
import { withRim } from "./character/rim.ts";
import { withRelief, type ReliefKind } from "./character/relief.ts";
import { applyDrawOnTop, applyGlint, applyViewWet } from "./viewGlint.ts";
import { float, materialColor, mix, positionGeometry, positionView, smoothstep, vec2, vec3, vec4 } from "three/tsl";
import { slots, type F, type V4 } from "./gpu/slots.ts";
import { noise2 } from "./battle/gpuParticles.ts";
import { loadModel } from "./gpu/assets.ts";
import { anchorsFit, muzzleFits, sightFits } from "./realGunFit.ts";
import { compile } from "./shaderPrep.ts";
import { VIEW_LAYER } from "./battle/ViewModel.tsx";

// Mô hình 3D dựng bằng khối cho chế độ Battleground: súng (cầm trên tay và nằm dưới đất), đạn, giáp, mũ, lựu đạn,
// bom khói, mìn, băng gạc, hộp cứu thương, tiền. Mỗi mô hình gộp các khối cùng vật liệu thành một hình (ít lệnh vẽ),
// dựng một lần rồi dùng chung cho mọi người chơi.
// Quy ước súng: gốc toạ độ ở tay cầm (chỗ tay phải nắm), nòng chĩa theo +z, trên là +y, đơn vị mét, kích thước thật.
// Bên phải khẩu súng là -x (cùng quy ước với nhân vật nhìn theo +z).

type V3 = [number, number, number];

// ---------------------------------------------------------------------------- vật liệu

interface MatDef {
  color: string;
  metal?: number;
  rough?: number;
  detail?: string;
  opacity?: number;
  double?: boolean;
}

const MATS: Record<string, MatDef> = {
  metal: { color: "#2b2d30", metal: 0.6, rough: 0.42, detail: "none" },
  steel: { color: "#8d9299", metal: 0.85, rough: 0.32, detail: "none" },
  poly: { color: "#1e1f21", rough: 0.72, detail: "none" },
  wood: { color: "#7b4a26", rough: 0.55, detail: "none" },
  darkwood: { color: "#553019", rough: 0.55, detail: "none" },
  bakelite: { color: "#4a2a1e", rough: 0.55, detail: "none" },
  tan: { color: "#b39c74", rough: 0.75, detail: "none" },
  olive: { color: "#4c5838", rough: 0.75, detail: "none" },
  glass: { color: "#0d1b26", metal: 0.9, rough: 0.08, detail: "none" },
  /** Kính ống ngắm: xanh tím phản quang, trong một phần. */
  glove: { color: "#2a2b26", rough: 0.88, detail: "fabric" },
  knuckle: { color: "#1c1d1a", rough: 0.6, detail: "none" },
  lens: { color: "#3a5a8a", metal: 0.9, rough: 0.05, detail: "none", opacity: 0.45, double: true },
  /** Kính red dot / holo: phủ màu hổ phách nhạt, gần trong suốt. */
  reflex: { color: "#c8a060", metal: 0.6, rough: 0.05, detail: "none", opacity: 0.18, double: true },
  brass: { color: "#c9a14a", metal: 0.85, rough: 0.3, detail: "none" },
  white: { color: "#e8e6e0", rough: 0.85, detail: "fabric" },
  red: { color: "#b8282a", rough: 0.6, detail: "none" },
  cash: { color: "#7fa36a", rough: 0.9, detail: "paper" },
  band: { color: "#e9dfbf", rough: 0.9, detail: "paper" },
  vest1: { color: "#6f6a4c", rough: 0.92, detail: "fabric" },
  vest2: { color: "#4f5638", rough: 0.9, detail: "fabric" },
  vest3: { color: "#2b2d2b", rough: 0.85, detail: "fabric" },
  pouch: { color: "#5d5f45", rough: 0.92, detail: "fabric" },
  plate: { color: "#3c4130", rough: 0.7, detail: "none" },
  strap: { color: "#232420", rough: 0.9, detail: "fabric" },
  helmet1: { color: "#5e5c3e", rough: 0.9, detail: "fabric" },
  helmet2: { color: "#56603f", metal: 0.15, rough: 0.66, detail: "none" },
  helmet3: { color: "#39402f", metal: 0.15, rough: 0.58, detail: "none" },
  visor: { color: "#1c2a33", metal: 0.6, rough: 0.1, opacity: 0.55, detail: "none", double: true },
  // Hộp đạn: màu theo cỡ đạn cho dễ nhận ra.
  "ammo:9mm": { color: "#c9a33a", rough: 0.7, detail: "none" },
  "ammo:45acp": { color: "#3d6fcf", rough: 0.7, detail: "none" },
  "ammo:556": { color: "#3f8f3f", rough: 0.7, detail: "none" },
  "ammo:762": { color: "#c65a26", rough: 0.7, detail: "none" },
  "ammo:12g": { color: "#b83232", rough: 0.7, detail: "none" },
  "ammo:300": { color: "#7a4bb0", rough: 0.7, detail: "none" },
  "ammo:rocket": { color: "#4c5838", rough: 0.75, detail: "none" },
  ammobox: { color: "#4a4f36", rough: 0.8, detail: "none" },
  /** Vỏ lựu đạn choáng: xám xanh. */
  flash: { color: "#6f7a66", metal: 0.3, rough: 0.6, detail: "none" },
  /** Lưỡi dao mài sáng (vát cạnh). */
  edge: { color: "#c8cdd3", metal: 0.95, rough: 0.16, detail: "none" },
  /** Cán dao cao su đen, có vân nhám. */
  kgrip: { color: "#141414", rough: 0.92, detail: "fabric" },
};

const matCache = new Map<string, MeshStandardMaterial>();

/** Vật liệu dùng chung theo tên (và độ trong: người chơi đã chết vẽ mờ). */
export function gearMaterial(key: string, opacity = 1): MeshStandardMaterial {
  const id = `${key}|${opacity}`;
  let m = matCache.get(id);
  if (m) return m;
  const d = MATS[key] ?? MATS.metal!;
  const alpha = Math.min(opacity, d.opacity ?? 1);
  m = new MeshStandardMaterial({ color: d.color, metalness: d.metal ?? 0, roughness: d.rough ?? 0.7, transparent: alpha < 1, opacity: alpha });
  if (d.double) m.side = DoubleSide;
  if (alpha < 1) m.depthWrite = false;
  if (alpha === 1) wearMetal(m, key);
  m.userData.detail = d.detail ?? "none";
  m.userData.detailSpace = "object";
  // Áo giáp, mũ: viền sáng như người mặc, nổi gân bề mặt (sợi Kevlar, gốm lục giác, mũ sắt trầy xước).
  const relief = GEAR_RELIEF[key];
  if (relief) withRelief(withRim(m), relief[0], relief[1]);
  matCache.set(id, m);
  return m;
}

/**
 * Kim loại súng không đồng nhất: vệt gia công dọc thân, chỗ mòn cầm nắm lộ thép sáng hơn (độ kim loại cao hơn, nhám giảm),
 * thay cho một độ kim loại không đổi. Theo toạ độ trong vật (mét) nên đi theo khẩu súng; xa quá 6 m thì về giá trị
 * trung bình (nhiễu mịn ở xa chỉ nhấp nháy). Chỉ thép xử lý nhiệt và thép trần; đồng, kính, nhựa giữ nguyên.
 */
function wearMetal(m: MeshStandardMaterial, key: string) {
  if (key !== "metal" && key !== "steel") return;
  const p = positionGeometry;
  const near = smoothstep(2, 6, positionView.length()).oneMinus();
  const scratch = mix(float(0.5), noise2(vec2(p.x.add(p.y).mul(420), p.z.mul(36))), near);
  const patch = noise2(vec2(p.x.mul(90).add(p.z.mul(60)), p.y.mul(90)));
  const worn = smoothstep(0.55, 0.85, patch.mul(0.6).add(scratch.mul(0.4))).mul(near);
  const s = slots(m);
  s.metalnessNode = mix(float(m.metalness), float(0.95), worn.mul(0.8));
  s.roughnessNode = mix(scratch.mul(0.36).add(0.82).mul(m.roughness), float(0.26), worn.mul(0.6)) as F;
  s.colorNode = vec4(mix((materialColor as unknown as V4).rgb, vec3(0.42, 0.43, 0.45), worn.mul(0.45)), 1);
}

const GEAR_RELIEF: Record<string, [ReliefKind, number]> = {
  vest1: ["kevlar", 1],
  vest2: ["kevlar", 1],
  vest3: ["kevlar", 0.8],
  pouch: ["kevlar", 0.7],
  plate: ["ceramic", 1],
  helmet1: ["wrinkle", 0.6],
  helmet2: ["scuff", 1],
  helmet3: ["scuff", 1],
};

/**
 * Vật liệu cho súng trước mặt (góc thứ nhất): nén độ sâu về sát mặt kính camera nên súng luôn vẽ đè lên tường,
 * cây, người đứng sát (không bao giờ xuyên vào vật cản), mà các chi tiết của súng vẫn che nhau đúng thứ tự.
 */
const viewCache = new Map<string, MeshStandardMaterial>();
export function viewMaterial(key: string): MeshStandardMaterial {
  let m = viewCache.get(key);
  if (m) return m;
  m = gearMaterial(key).clone();
  // Bản sao không mang theo node của vật liệu gốc: gắn lại phần kim loại mòn.
  wearMetal(m, key);
  m = drawOnTop(m);
  viewCache.set(key, m);
  return m;
}

/** Nén độ sâu của vật liệu về sát camera (dùng cho mọi thứ của súng trước mặt: súng, tay). */
export function drawOnTop<M extends MeshStandardMaterial>(m: M): M {
  delete m.userData.tenDetail;
  applyDrawOnTop(m);
  // Dầm mưa, vừa bơi lên: súng, găng tay bóng nước (atmosphere.ts), rồi vệt sáng quét khi ngắm nghía súng (viewGlint).
  applyGlint(applyViewWet(m));
  m.needsUpdate = true;
  return m;
}

// ---------------------------------------------------------------------------- khối hình

const _m = new Matrix4();
const _q = new Quaternion();
const _e = new Euler();

function place(g: BufferGeometry, p: V3, r: V3 = [0, 0, 0], s: V3 = [1, 1, 1]): BufferGeometry {
  _q.setFromEuler(_e.set(r[0], r[1], r[2]));
  g.applyMatrix4(_m.compose(new Vector3(...p), _q, new Vector3(...s)));
  return g;
}

type Part = [string, BufferGeometry];

/** Hộp rộng w (x), cao h (y), dài d (z). */
const box = (k: string, w: number, h: number, d: number, p: V3, r?: V3): Part => [k, place(new BoxGeometry(w, h, d), p, r)];

/** Ống tròn nằm dọc trục (mặc định z: đầu `r` quay về +z, đầu `r2` quay về -z). */
function cyl(k: string, r: number, len: number, p: V3, o: { r2?: number; axis?: "x" | "y" | "z"; segs?: number; rot?: V3; open?: boolean } = {}): Part {
  const g = new CylinderGeometry(r, o.r2 ?? r, len, o.segs ?? 12, 1, !!o.open);
  if ((o.axis ?? "z") === "z") g.rotateX(Math.PI / 2);
  else if (o.axis === "x") g.rotateZ(-Math.PI / 2);
  return [k, place(g, p, o.rot)];
}

const sph = (k: string, r: number, p: V3, s: V3 = [1, 1, 1], r3?: V3, seg: [number, number] = [12, 8]): Part => [k, place(new SphereGeometry(r, seg[0], seg[1]), p, r3, s)];

/** Chỏm cầu (mũ): phần trên của khối cầu tới góc `theta` tính từ đỉnh. */
const dome = (k: string, theta: number, p: V3, s: V3, r3?: V3): Part => [k, place(new SphereGeometry(1, 20, 10, 0, Math.PI * 2, 0, theta), p, r3, s)];

const torus = (k: string, r: number, tube: number, p: V3, r3?: V3, s?: V3): Part => [k, place(new TorusGeometry(r, tube, 6, 16), p, r3, s)];

/** Vòng bầu dục nằm ngang (bán kính rx theo x, rz theo z, dây dày t), nghiêng `tilt` quanh trục x. */
const ring = (k: string, rx: number, rz: number, t: number, p: V3, tilt = 0): Part => [k, place(new TorusGeometry(1, t / rx, 6, 20), p, [Math.PI / 2 + tilt, 0, 0], [rx, rz, rx])];

/** Gộp các khối cùng vật liệu thành một hình. */
function merge(parts: Part[]): { key: string; geo: BufferGeometry }[] {
  const byKey = new Map<string, BufferGeometry[]>();
  for (const [k, g] of parts) {
    // Chỏm cầu/ống hở có thể thiếu chỉ số hoặc khác thuộc tính: đưa về cùng một kiểu (có chỉ số, đủ normal + uv).
    if (!byKey.has(k)) byKey.set(k, []);
    byKey.get(k)!.push(g);
  }
  return [...byKey].map(([key, list]) => {
    const geo = mergeGeometries(list, false)!;
    for (const g of list) g.dispose();
    geo.computeBoundingSphere();
    // Pháp tuyến có sẵn đã đúng (cạnh hộp sắc, ống tròn mượt): khỏi để trình quét cảnh làm mượt lại.
    geo.userData.smooth = true;
    return { key, geo };
  });
}

// ---------------------------------------------------------------------------- các bộ phận dùng chung

/** Tay cầm súng: nghiêng về sau, gốc ở giữa lòng bàn tay. */
const grip = (k = "poly", w = 0.032): Part => box(k, w, 0.105, 0.045, [0, -0.005, -0.012], [0.3, 0, 0]);

/** Vòng cò và cò súng. */
const trigger = (z = 0.035, y = 0.02): Part[] => [box("metal", 0.008, 0.008, 0.07, [0, y - 0.005, z + 0.01]), box("metal", 0.008, 0.035, 0.008, [0, y + 0.01, z + 0.045]), box("metal", 0.006, 0.025, 0.008, [0, y + 0.018, z])];

/** Băng đạn thẳng kiểu STANAG, hơi cong về trước ở đáy (chỉ băng, không gồm ổ băng). */
const stanag = (z: number, k = "poly"): Part[] => [box(k, 0.028, 0.1, 0.068, [0, -0.005, z], [-0.08, 0, 0]), box(k, 0.028, 0.07, 0.066, [0, -0.085, z + 0.012], [-0.22, 0, 0])];

/** Ổ băng đạn trên thân súng (đứng yên khi rút băng). */
const magwell = (z: number): Part => box("metal", 0.042, 0.05, 0.085, [0, 0.04, z]);

/** Ray gắn phụ kiện trên nóc: một thanh và các rãnh ngang. */
function rail(z0: number, z1: number, y: number, w = 0.028): Part[] {
  const out: Part[] = [box("metal", w, 0.01, z1 - z0, [0, y, (z0 + z1) / 2])];
  for (let z = z0 + 0.01; z < z1 - 0.005; z += 0.022) out.push(box("metal", w + 0.006, 0.006, 0.008, [0, y + 0.007, z]));
  return out;
}

/**
 * Thước ngắm sau kiểu khe (hai tai hai bên, giữa trống): đáy khe đúng đường ngắm `y`, nhìn xuyên qua được. Trước đây
 * thước ngắm sau là một khối đặc cao quá đường ngắm, ngắm bằng mắt thì nó nằm sát mắt, che mất giữa màn hình.
 */
function notch(y: number, z: number, w = 0.03, base = 0.02): Part[] {
  const ear = (w - 0.012) / 2;
  return [
    box("metal", w, base, 0.014, [0, y - base / 2 - 0.001, z]),
    box("metal", ear, 0.012, 0.012, [(w - ear) / 2, y + 0.005, z]),
    box("metal", ear, 0.012, 0.012, [-(w - ear) / 2, y + 0.005, z]),
  ];
}

/** Đầu ruồi: cột mảnh, đỉnh đúng đường ngắm `y`, chân trên nòng ở `foot`. */
const post = (y: number, z: number, foot: number): Part => box("metal", 0.005, y - foot, 0.008, [0, (y + foot) / 2, z]);

/**
 * Thước ngắm sắt của súng trường bắn tỉa (ống ngắm giờ là phụ kiện rời): đầu ruồi trên nòng gần miệng, thước ngắm
 * sau trên hộp khoá nòng, và đế ray để lắp ống.
 */
function irons(y: number, frontZ: number, rearZ: number, barrelTop: number): Part[] {
  return [
    box("metal", 0.004, y - barrelTop + 0.004, 0.006, [0, (y + barrelTop) / 2, frontZ]),
    box("metal", 0.018, 0.014, 0.012, [0, barrelTop + 0.006, frontZ]),
    ...notch(y, rearZ, 0.024, 0.014),
    box("metal", 0.03, 0.01, 0.16, [0, y - 0.017, 0.07]),
  ];
}

/** Chân chống gấp dọc dưới nòng. */
const bipod = (y: number, z: number, len: number): Part[] => [cyl("metal", 0.006, len, [0.014, y, z], { segs: 6 }), cyl("metal", 0.006, len, [-0.014, y, z], { segs: 6 }), box("metal", 0.04, 0.02, 0.03, [0, y + 0.01, z + len / 2])];

/** Tay kéo khoá nòng súng trường (bên phải: -x). */
const bolt = (y: number, z: number): Part[] => [cyl("steel", 0.005, 0.06, [-0.035, y - 0.005, z], { axis: "x", segs: 6, rot: [0, 0, 0.35] }), sph("steel", 0.011, [-0.064, y - 0.018, z], [1, 1, 1], undefined, [8, 6])];

// ---------------------------------------------------------------------------- từng khẩu súng

interface GunSpec {
  /** Thân súng (mọi thứ đứng yên khi bắn và thay đạn). */
  parts: () => Part[];
  /** Băng đạn ở vị trí đã lắp, toạ độ súng (không có: súng bẻ nòng). */
  mag?: () => Part[];
  /** Phần lùi về khi lên đạn: khối trượt súng lục, khoá nòng / tay kéo súng trường, khoá nòng súng bắn tỉa. */
  action?: () => Part[];
  /** Cửa hất vỏ đạn bên phải hộp khoá nòng (x âm). */
  eject: V3;
  /** Quãng lùi của phần `action` theo -z khi lên đạn (mét). */
  travel: number;
  muzzle: V3;
  sight: number;
  /** Chỗ tay trái đỡ (ốp lót tay), trong toạ độ súng. */
  support: V3;
  /** Khoảng cách từ tay cầm tới đế báng (0 là súng lục). */
  stock: number;
}

const GUNS: Record<string, GunSpec> = {
  // Súng lục P92: khung nhựa, khối trượt thép.
  p92: {
    muzzle: [0, 0.075, 0.165],
    sight: 0.094,
    support: [0.024, -0.012, 0.005],
    stock: 0,
    eject: [-0.016, 0.08, 0.07],
    travel: 0.03,
    parts: () => [
      box("poly", 0.03, 0.1, 0.045, [0, -0.005, -0.01], [0.25, 0, 0]),
      box("poly", 0.028, 0.026, 0.15, [0, 0.04, 0.06]),
      cyl("metal", 0.007, 0.012, [0, 0.075, 0.16]),
      ...trigger(0.035, 0.015),
    ],
    // Khối trượt và hai thước ngắm gắn trên nó.
    action: () => [box("metal", 0.03, 0.034, 0.19, [0, 0.07, 0.06]), box("metal", 0.024, 0.008, 0.008, [0, 0.09, -0.025]), box("metal", 0.006, 0.008, 0.008, [0, 0.09, 0.145])],
    // Đế băng lộ dưới tay cầm, thân băng giấu trong tay cầm (chỉ thấy khi rút ra).
    mag: () => [box("poly", 0.03, 0.012, 0.035, [0, -0.057, -0.022]), box("metal", 0.022, 0.09, 0.032, [0, -0.007, -0.0105], [0.25, 0, 0])],
  },
  // Deagle: to, nặng, khối trượt bạc tam giác.
  deagle: {
    muzzle: [0, 0.085, 0.215],
    sight: 0.108,
    support: [0.026, -0.014, 0.005],
    stock: 0,
    eject: [-0.019, 0.09, 0.09],
    travel: 0.035,
    parts: () => [
      box("poly", 0.034, 0.112, 0.05, [0, -0.01, -0.012], [0.25, 0, 0]),
      box("steel", 0.032, 0.03, 0.2, [0, 0.042, 0.08]),
      cyl("metal", 0.009, 0.01, [0, 0.085, 0.21]),
      ...trigger(0.04, 0.012),
    ],
    action: () => [
      box("steel", 0.036, 0.042, 0.25, [0, 0.078, 0.08]),
      box("steel", 0.022, 0.012, 0.25, [0, 0.102, 0.08]),
      box("metal", 0.026, 0.01, 0.01, [0, 0.112, -0.035]),
      box("metal", 0.006, 0.01, 0.01, [0, 0.112, 0.19]),
    ],
    // Băng nằm trọn trong tay cầm (đế băng sát đáy tay cầm).
    mag: () => [box("metal", 0.026, 0.1, 0.036, [0, -0.01, -0.012], [0.25, 0, 0]), box("poly", 0.03, 0.007, 0.044, [0, -0.0604, -0.025], [0.25, 0, 0])],
  },
  // UMP45: thân hộp nhựa to bản, băng thẳng, báng khung gấp.
  ump45: {
    muzzle: [0, 0.095, 0.35],
    sight: 0.165,
    support: [0.0, 0.03, 0.22],
    stock: 0.31,
    eject: [-0.028, 0.1, 0.07],
    travel: 0.025,
    parts: () => [
      box("poly", 0.052, 0.09, 0.36, [0, 0.085, 0.1]),
      box("poly", 0.05, 0.03, 0.12, [0, 0.03, 0.22]),
      ...rail(-0.07, 0.25, 0.135, 0.026),
      cyl("metal", 0.016, 0.02, [0, 0.095, 0.29]),
      cyl("metal", 0.012, 0.07, [0, 0.095, 0.315]),
      grip("poly", 0.035),
      box("poly", 0.03, 0.02, 0.08, [0, 0.015, 0.035]),
      box("metal", 0.006, 0.025, 0.008, [0, 0.035, 0.03]),
      box("poly", 0.012, 0.012, 0.22, [0.018, 0.11, -0.19]),
      box("poly", 0.012, 0.012, 0.22, [-0.018, 0.11, -0.19]),
      box("poly", 0.012, 0.012, 0.2, [0, 0.05, -0.18], [-0.12, 0, 0]),
      box("poly", 0.045, 0.11, 0.025, [0, 0.08, -0.305]),
      ...notch(0.165, -0.04),
      post(0.165, 0.24, 0.135),
    ],
    // Mặt khoá nòng lộ ở cửa hất vỏ.
    action: () => [box("steel", 0.003, 0.016, 0.045, [-0.0265, 0.1, 0.07])],
    mag: () => [box("poly", 0.03, 0.17, 0.06, [0, -0.045, 0.13], [-0.06, 0, 0])],
  },
  // Vector: khối dưới xiên đặc trưng, băng dài trước tay cầm, báng gấp mảnh.
  vector: {
    muzzle: [0, 0.095, 0.355],
    sight: 0.16,
    support: [0.0, 0.025, 0.21],
    stock: 0.29,
    eject: [-0.026, 0.105, 0.07],
    travel: 0.025,
    parts: () => [
      box("poly", 0.05, 0.065, 0.34, [0, 0.1, 0.09]),
      box("poly", 0.05, 0.13, 0.1, [0, 0.03, 0.21], [0.55, 0, 0]),
      box("poly", 0.048, 0.05, 0.14, [0, 0.05, 0.04]),
      grip(),
      ...trigger(0.03, 0.02),
      cyl("metal", 0.016, 0.1, [0, 0.095, 0.3]),
      cyl("metal", 0.01, 0.02, [0, 0.095, 0.35]),
      ...rail(-0.07, 0.25, 0.138, 0.026),
      ...notch(0.16, -0.05, 0.026),
      post(0.16, 0.24, 0.138),
      box("poly", 0.03, 0.05, 0.2, [0, 0.1, -0.17]),
      box("poly", 0.04, 0.09, 0.025, [0, 0.085, -0.28]),
    ],
    action: () => [box("steel", 0.003, 0.016, 0.045, [-0.0255, 0.105, 0.07])],
    mag: () => [box("poly", 0.028, 0.2, 0.055, [0, -0.07, 0.1])],
  },
  // M416: thân nhôm đen, ốp lót tay có ray, báng rút, tay cầm đứng.
  m416: {
    muzzle: [0, 0.105, 0.565],
    sight: 0.172,
    support: [0.0, 0.06, 0.3],
    stock: 0.34,
    eject: [-0.028, 0.115, 0.06],
    travel: 0.02,
    parts: () => [
      box("metal", 0.05, 0.05, 0.22, [0, 0.07, 0.03]),
      box("metal", 0.052, 0.045, 0.3, [0, 0.115, 0.05]),
      ...rail(-0.09, 0.41, 0.143),
      box("metal", 0.058, 0.062, 0.22, [0, 0.1, 0.31]),
      box("metal", 0.066, 0.01, 0.2, [0, 0.1, 0.31]),
      cyl("metal", 0.011, 0.1, [0, 0.105, 0.47]),
      cyl("metal", 0.015, 0.045, [0, 0.105, 0.54], { segs: 8 }),
      post(0.172, 0.39, 0.143),
      ...notch(0.172, -0.07),
      cyl("poly", 0.014, 0.075, [0, 0.035, 0.33], { axis: "y" }),
      magwell(0.11),
      grip(),
      ...trigger(0.035, 0.02),
      cyl("metal", 0.016, 0.15, [0, 0.1, -0.16]),
      box("poly", 0.046, 0.085, 0.13, [0, 0.083, -0.265]),
      box("poly", 0.048, 0.105, 0.016, [0, 0.078, -0.332]),
    ],
    // Tay kéo chữ T sau thước ngắm và bệ khoá nòng lộ ở cửa hất vỏ.
    action: () => [box("metal", 0.04, 0.012, 0.02, [0, 0.135, -0.1]), box("steel", 0.003, 0.016, 0.045, [-0.0265, 0.115, 0.06])],
    mag: () => stanag(0.11),
  },
  // AKM: gỗ ốp, ống trích khí trên nòng, băng cong hình quả chuối, báng gỗ đổ xuống.
  akm: {
    muzzle: [0, 0.09, 0.68],
    sight: 0.145,
    support: [0.0, 0.055, 0.29],
    stock: 0.41,
    eject: [-0.026, 0.1, 0.06],
    travel: 0.03,
    parts: () => [
      box("metal", 0.048, 0.07, 0.3, [0, 0.085, 0.03]),
      cyl("metal", 0.022, 0.28, [0, 0.112, 0.02], { segs: 10 }),
      box("metal", 0.03, 0.016, 0.04, [0, 0.122, 0.17]),
      ...notch(0.145, 0.17, 0.028, 0.012),
      box("wood", 0.05, 0.05, 0.2, [0, 0.075, 0.29]),
      cyl("wood", 0.018, 0.16, [0, 0.128, 0.27], { segs: 10 }),
      cyl("metal", 0.01, 0.1, [0, 0.128, 0.4], { segs: 8 }),
      box("metal", 0.03, 0.035, 0.03, [0, 0.11, 0.44]),
      cyl("metal", 0.011, 0.3, [0, 0.09, 0.49]),
      box("metal", 0.018, 0.05, 0.025, [0, 0.12, 0.6]),
      cyl("metal", 0.014, 0.04, [0, 0.09, 0.66], { segs: 8 }),
      grip("darkwood"),
      ...trigger(0.035, 0.03),
      box("wood", 0.042, 0.072, 0.3, [0, 0.06, -0.26], [-0.12, 0, 0]),
      box("wood", 0.044, 0.11, 0.05, [0, 0.03, -0.39], [-0.12, 0, 0]),
      box("metal", 0.046, 0.115, 0.012, [0, 0.03, -0.418], [-0.12, 0, 0]),
    ],
    // Bệ khoá nòng bên phải với tay kéo liền khối.
    action: () => [
      box("steel", 0.004, 0.012, 0.1, [-0.0255, 0.1, 0.08]),
      cyl("steel", 0.0045, 0.02, [-0.036, 0.1, 0.125], { axis: "x", segs: 6 }),
      sph("steel", 0.007, [-0.047, 0.1, 0.125], [1, 1, 1], undefined, [8, 6]),
    ],
    mag: () => [box("bakelite", 0.03, 0.1, 0.075, [0, -0.01, 0.1], [-0.15, 0, 0]), box("bakelite", 0.03, 0.1, 0.07, [0, -0.1, 0.135], [-0.45, 0, 0])],
  },
  // SCAR-L: thân trên màu cát liền ray, thân dưới đen, báng gấp có tì má, kính ngắm toàn ký.
  scar: {
    muzzle: [0, 0.1, 0.51],
    sight: 0.178,
    support: [0.0, 0.06, 0.26],
    stock: 0.34,
    eject: [-0.029, 0.1, 0.07],
    travel: 0.025,
    parts: () => [
      box("tan", 0.055, 0.065, 0.5, [0, 0.105, 0.12]),
      box("poly", 0.048, 0.05, 0.2, [0, 0.06, 0.03]),
      ...rail(-0.12, 0.37, 0.143),
      box("poly", 0.064, 0.012, 0.16, [0, 0.1, 0.28]),
      cyl("metal", 0.011, 0.09, [0, 0.1, 0.41]),
      cyl("metal", 0.015, 0.05, [0, 0.1, 0.485], { segs: 8 }),
      // Kính toàn ký: đế, hai cột, mái, mặt kính.
      box("poly", 0.04, 0.012, 0.07, [0, 0.155, 0.0]),
      box("poly", 0.006, 0.04, 0.05, [0.017, 0.178, 0.0]),
      box("poly", 0.006, 0.04, 0.05, [-0.017, 0.178, 0.0]),
      box("poly", 0.04, 0.006, 0.05, [0, 0.2, 0.0]),
      // Kính phải trong: trước đây là kính đục, ngắm bằng mắt thì che kín giữa màn hình.
      box("reflex", 0.028, 0.034, 0.003, [0, 0.178, 0.012]),
      magwell(0.11),
      grip(),
      ...trigger(0.035, 0.02),
      box("tan", 0.045, 0.07, 0.22, [0, 0.09, -0.23]),
      box("tan", 0.04, 0.022, 0.14, [0, 0.132, -0.22]),
      box("poly", 0.05, 0.1, 0.02, [0, 0.075, -0.34]),
    ],
    // Tay kéo bên trái (chạy theo khoá nòng) và mặt khoá nòng ở cửa hất vỏ bên phải.
    action: () => [box("poly", 0.02, 0.015, 0.03, [0.035, 0.115, 0.18]), box("steel", 0.003, 0.016, 0.045, [-0.0285, 0.1, 0.07])],
    mag: () => stanag(0.11),
  },
  // M249: súng máy to, hộp đạn treo bên trái, nòng dài có chân chống, quai xách.
  m249: {
    muzzle: [0, 0.1, 0.79],
    sight: 0.17,
    support: [0.0, 0.06, 0.3],
    stock: 0.44,
    eject: [-0.037, 0.085, 0.06],
    travel: 0.03,
    parts: () => [
      box("metal", 0.07, 0.1, 0.34, [0, 0.09, 0.03]),
      box("metal", 0.072, 0.03, 0.2, [0, 0.152, 0.0]),
      box("poly", 0.062, 0.062, 0.2, [0, 0.1, 0.3]),
      cyl("metal", 0.013, 0.34, [0, 0.1, 0.57]),
      cyl("metal", 0.016, 0.05, [0, 0.1, 0.765], { segs: 8 }),
      // Quai xách lệch sang trái, khỏi chắn đường ngắm.
      box("metal", 0.016, 0.026, 0.14, [0.038, 0.15, 0.32]),
      box("metal", 0.012, 0.03, 0.012, [0, 0.145, 0.26]),
      box("metal", 0.012, 0.03, 0.012, [0, 0.145, 0.38]),
      post(0.17, 0.72, 0.11),
      ...notch(0.17, -0.1),
      ...bipod(0.07, 0.56, 0.3),
      grip(),
      ...trigger(0.03, 0.03),
      box("poly", 0.05, 0.1, 0.28, [0, 0.075, -0.28]),
      box("poly", 0.055, 0.125, 0.03, [0, 0.07, -0.43]),
    ],
    // Bệ khoá nòng ở cửa hất vỏ và tay kéo bên phải.
    action: () => [box("steel", 0.003, 0.02, 0.05, [-0.0365, 0.085, 0.06]), cyl("steel", 0.006, 0.025, [-0.047, 0.1, 0.14], { axis: "x", segs: 6 })],
    // Hộp đạn treo và dây đạn.
    mag: () => [box("olive", 0.09, 0.11, 0.1, [0.03, -0.02, 0.07]), box("olive", 0.094, 0.012, 0.104, [0.03, 0.03, 0.07]), box("brass", 0.02, 0.02, 0.05, [0.045, 0.06, 0.07])],
  },
  // S686: hai nòng song song, báng và ốp lót tay gỗ, khung thép sáng.
  s686: {
    muzzle: [0, 0.095, 0.68],
    sight: 0.117,
    support: [0.0, 0.05, 0.22],
    stock: 0.37,
    // Súng bẻ nòng: vỏ đạn rơi ra ở khoá nòng, không có băng, không có phần lùi.
    eject: [-0.014, 0.095, 0.06],
    travel: 0,
    parts: () => [
      box("steel", 0.06, 0.07, 0.12, [0, 0.075, 0.0]),
      cyl("metal", 0.0125, 0.62, [0.0135, 0.095, 0.37]),
      cyl("metal", 0.0125, 0.62, [-0.0135, 0.095, 0.37]),
      box("metal", 0.01, 0.006, 0.62, [0, 0.111, 0.37]),
      sph("steel", 0.004, [0, 0.117, 0.67], [1, 1, 1], undefined, [6, 4]),
      box("wood", 0.05, 0.04, 0.26, [0, 0.07, 0.2]),
      box("darkwood", 0.036, 0.1, 0.05, [0, 0.0, -0.03], [0.45, 0, 0]),
      ...trigger(0.03, 0.03),
      box("wood", 0.045, 0.07, 0.3, [0, 0.055, -0.2], [-0.12, 0, 0]),
      box("wood", 0.046, 0.11, 0.03, [0, 0.035, -0.35], [-0.12, 0, 0]),
      box("metal", 0.048, 0.114, 0.012, [0, 0.033, -0.368], [-0.12, 0, 0]),
    ],
    action: () => [],
  },
  // S1897: shotgun bơm kiểu "trench gun": hộp khoá nòng thép có búa lộ, nòng dài trên ống tiếp đạn, ốp bơm gỗ có rãnh
  // (phần "action": lùi về khi kéo bơm), báng gỗ. Không có băng rời (nạp từng viên vào ống).
  s1897: {
    muzzle: [0, 0.105, 0.72],
    sight: 0.124,
    support: [0.0, 0.05, 0.3],
    stock: 0.4,
    eject: [-0.024, 0.1, 0.05],
    travel: 0.09,
    parts: () => [
      box("metal", 0.046, 0.078, 0.18, [0, 0.085, 0.03]),
      box("metal", 0.034, 0.03, 0.05, [0, 0.13, -0.035]),
      box("metal", 0.009, 0.03, 0.012, [0, 0.148, -0.06], [-0.6, 0, 0]),
      cyl("metal", 0.0135, 0.6, [0, 0.105, 0.42]),
      cyl("metal", 0.011, 0.5, [0, 0.07, 0.36], { segs: 10 }),
      cyl("steel", 0.0125, 0.02, [0, 0.07, 0.615], { segs: 10 }),
      box("metal", 0.012, 0.05, 0.016, [0, 0.088, 0.58]),
      box("metal", 0.03, 0.006, 0.6, [0, 0.12, 0.42]),
      sph("brass", 0.0045, [0, 0.124, 0.71], [1, 1, 1], undefined, [6, 4]),
      box("darkwood", 0.036, 0.1, 0.05, [0, 0.0, -0.03], [0.45, 0, 0]),
      ...trigger(0.03, 0.03),
      box("wood", 0.044, 0.07, 0.3, [0, 0.055, -0.2], [-0.12, 0, 0]),
      box("wood", 0.045, 0.11, 0.03, [0, 0.035, -0.35], [-0.12, 0, 0]),
      box("metal", 0.047, 0.114, 0.012, [0, 0.033, -0.368], [-0.12, 0, 0]),
    ],
    // Ốp bơm gỗ có rãnh và thanh trượt thép nối vào khoá nòng.
    action: () => [
      cyl("wood", 0.023, 0.17, [0, 0.07, 0.3], { segs: 12 }),
      cyl("darkwood", 0.0235, 0.008, [0, 0.07, 0.25], { segs: 12 }),
      cyl("darkwood", 0.0235, 0.008, [0, 0.07, 0.3], { segs: 12 }),
      cyl("darkwood", 0.0235, 0.008, [0, 0.07, 0.35], { segs: 12 }),
      box("steel", 0.004, 0.012, 0.16, [-0.021, 0.08, 0.17]),
    ],
  },
  // DP-28: trung liên Liên Xô, đĩa đạn 47 viên nằm phẳng trên nóc, nòng có ống tản nhiệt đục lỗ, báng gỗ, chân chống.
  dp28: {
    muzzle: [0, 0.09, 0.84],
    sight: 0.19,
    support: [0.0, 0.055, 0.27],
    stock: 0.42,
    eject: [-0.03, 0.06, 0.06],
    travel: 0.035,
    parts: () => [
      box("metal", 0.05, 0.07, 0.32, [0, 0.08, 0.03]),
      cyl("metal", 0.027, 0.38, [0, 0.09, 0.4], { segs: 12 }),
      ...[0.26, 0.34, 0.42, 0.5].map((z) => cyl("poly", 0.0275, 0.025, [0, 0.09, z], { segs: 12 })),
      cyl("metal", 0.011, 0.22, [0, 0.09, 0.69]),
      cyl("metal", 0.021, 0.07, [0, 0.09, 0.805], { segs: 10, r2: 0.012 }),
      post(0.19, 0.6, 0.115),
      box("metal", 0.03, 0.012, 0.03, [0, 0.11, 0.6]),
      ...notch(0.19, -0.09),
      ...bipod(0.06, 0.52, 0.32),
      grip("wood"),
      ...trigger(0.03, 0.03),
      box("wood", 0.044, 0.08, 0.3, [0, 0.05, -0.25], [-0.1, 0, 0]),
      box("wood", 0.046, 0.12, 0.04, [0, 0.03, -0.4], [-0.1, 0, 0]),
      box("metal", 0.048, 0.124, 0.012, [0, 0.03, -0.42], [-0.1, 0, 0]),
    ],
    // Tay kéo khoá nòng bên phải.
    action: () => [box("steel", 0.012, 0.016, 0.03, [-0.033, 0.07, 0.12]), cyl("steel", 0.005, 0.025, [-0.047, 0.07, 0.12], { axis: "x", segs: 6 })],
    // Đĩa đạn: đĩa thép mỏng có gân hướng tâm, chụp giữa.
    mag: () => [
      cyl("metal", 0.125, 0.026, [0, 0.135, 0.02], { axis: "y", segs: 24 }),
      cyl("steel", 0.035, 0.012, [0, 0.153, 0.02], { axis: "y", segs: 12 }),
      ...[0, 1, 2, 3, 4, 5].map((k) => box("steel", 0.006, 0.006, 0.2, [0, 0.149, 0.02], [0, (k * Math.PI) / 6, 0])),
    ],
  },
  // SKS: báng gỗ liền thân, lưỡi lê gấp dưới nòng, ống ngắm 4x.
  sks: {
    muzzle: [0, 0.095, 0.66],
    sight: 0.13,
    support: [0.0, 0.05, 0.2],
    stock: 0.42,
    eject: [-0.021, 0.11, 0.06],
    travel: 0.03,
    parts: () => [
      box("wood", 0.045, 0.06, 0.56, [0, 0.06, 0.05]),
      box("wood", 0.044, 0.1, 0.2, [0, 0.04, -0.32], [-0.12, 0, 0]),
      box("metal", 0.046, 0.104, 0.012, [0, 0.03, -0.42], [-0.12, 0, 0]),
      box("wood", 0.035, 0.09, 0.05, [0, 0.0, -0.03], [0.45, 0, 0]),
      box("metal", 0.038, 0.045, 0.26, [0, 0.105, 0.0]),
      cyl("metal", 0.011, 0.4, [0, 0.095, 0.45]),
      cyl("wood", 0.016, 0.16, [0, 0.118, 0.22], { segs: 10 }),
      cyl("metal", 0.009, 0.2, [0, 0.122, 0.34], { segs: 8 }),
      box("metal", 0.012, 0.02, 0.015, [0, 0.11, 0.6]),
      box("steel", 0.008, 0.012, 0.26, [0, 0.074, 0.47]),
      ...trigger(0.0, 0.035),
      ...irons(0.13, 0.62, 0.17, 0.105),
    ],
    // Bệ khoá nòng bên phải và tay kéo.
    action: () => [
      box("steel", 0.004, 0.014, 0.07, [-0.0205, 0.11, 0.05]),
      cyl("steel", 0.004, 0.022, [-0.031, 0.108, 0.08], { axis: "x", segs: 6 }),
      sph("steel", 0.006, [-0.043, 0.108, 0.08], [1, 1, 1], undefined, [8, 6]),
    ],
    mag: () => [box("metal", 0.035, 0.06, 0.08, [0, 0.01, 0.06])],
  },
  // Kar98k: súng trường khoá nòng cổ điển, báng gỗ dài, tay khoá cong bên phải, ống ngắm.
  kar98k: {
    muzzle: [0, 0.095, 0.71],
    sight: 0.13,
    support: [0.0, 0.05, 0.25],
    stock: 0.45,
    eject: [-0.019, 0.105, 0.02],
    travel: 0.06,
    parts: () => [
      box("wood", 0.045, 0.06, 0.66, [0, 0.06, 0.09]),
      box("wood", 0.044, 0.11, 0.22, [0, 0.035, -0.34], [-0.12, 0, 0]),
      box("metal", 0.046, 0.115, 0.012, [0, 0.03, -0.45], [-0.12, 0, 0]),
      box("wood", 0.035, 0.09, 0.05, [0, 0.0, -0.03], [0.45, 0, 0]),
      box("wood", 0.03, 0.018, 0.3, [0, 0.104, 0.27]),
      cyl("metal", 0.018, 0.22, [0, 0.1, 0.0]),
      cyl("metal", 0.011, 0.31, [0, 0.095, 0.55]),
      cyl("metal", 0.018, 0.015, [0, 0.085, 0.25], { segs: 8 }),
      cyl("metal", 0.018, 0.015, [0, 0.085, 0.4], { segs: 8 }),
      box("metal", 0.016, 0.03, 0.02, [0, 0.115, 0.69]),
      ...trigger(-0.01, 0.035),
      ...irons(0.13, 0.67, 0.18, 0.105),
    ],
    // Tay khoá, thân khoá lộ ở cửa hất vỏ và chụp đuôi khoá sau hộp khoá nòng.
    action: () => [...bolt(0.1, -0.05), box("steel", 0.004, 0.014, 0.07, [-0.0185, 0.1, 0.0]), cyl("steel", 0.011, 0.04, [0, 0.1, -0.13], { segs: 10 })],
    // Nắp đáy hộp tiếp đạn và hộp đạn giấu trong báng.
    mag: () => [box("metal", 0.03, 0.012, 0.07, [0, 0.03, 0.03]), box("metal", 0.024, 0.03, 0.065, [0, 0.05, 0.03])],
  },
  // RPG-7: ống phóng thép dài vác vai, ốp gỗ chống nóng, loe sau, hai tay cầm; quả đạn đầu nhọn cắm ở miệng ống
  // (phần "mag": bắn đi thì biến mất tới khi nạp quả mới).
  rpg7: {
    muzzle: [0, 0.09, 0.62],
    sight: 0.165,
    support: [0.0, 0.03, 0.2],
    stock: 0.34,
    eject: [0, 0.09, -0.5],
    travel: 0,
    parts: () => [
      cyl("metal", 0.036, 0.98, [0, 0.09, 0.12], { segs: 14 }),
      cyl("metal", 0.036, 0.2, [0, 0.09, -0.46], { segs: 14, r2: 0.066, open: true }),
      cyl("wood", 0.047, 0.32, [0, 0.09, 0.02], { segs: 14 }),
      grip("poly", 0.034),
      box("poly", 0.03, 0.1, 0.04, [0, -0.005, 0.2], [0.2, 0, 0]),
      ...trigger(0.035, 0.03),
      post(0.165, 0.36, 0.12),
      ...notch(0.165, -0.08, 0.026, 0.03),
      box("metal", 0.02, 0.035, 0.05, [-0.045, 0.1, -0.1]),
    ],
    action: () => [],
    mag: () => [
      cyl("olive", 0.03, 0.06, [0, 0.09, 0.64], { segs: 12 }),
      cyl("olive", 0.052, 0.16, [0, 0.09, 0.75], { segs: 14, r2: 0.03 }),
      cyl("olive", 0.012, 0.2, [0, 0.09, 0.92], { segs: 12, r2: 0.052 }),
      cyl("steel", 0.006, 0.04, [0, 0.09, 1.04], { segs: 8 }),
    ],
  },
  // Minigun (thùng chi viện, vác cùng giáp Juggernaut): sáu nòng quanh trục, hộp động cơ, tay cầm trên, hộp đạn
  // to treo bên trái. Phần "action" là chùm nòng (ViewModel không lùi nó: travel 0).
  minigun: {
    muzzle: [0, 0.08, 0.78],
    sight: 0.2,
    support: [0.0, 0.17, 0.12],
    stock: 0.2,
    eject: [-0.07, 0.06, 0.05],
    travel: 0,
    parts: () => [
      box("metal", 0.13, 0.13, 0.26, [0, 0.08, -0.05]),
      cyl("steel", 0.07, 0.06, [0, 0.08, 0.1], { segs: 14 }),
      cyl("steel", 0.065, 0.03, [0, 0.08, 0.62], { segs: 14 }),
      grip("poly", 0.036),
      ...trigger(0.035, 0.02),
      box("poly", 0.03, 0.03, 0.2, [0, 0.19, 0.06]),
      box("poly", 0.03, 0.08, 0.03, [0, 0.15, -0.03]),
      box("poly", 0.03, 0.08, 0.03, [0, 0.15, 0.15]),
      box("metal", 0.05, 0.03, 0.18, [0.075, 0.03, 0.0]),
    ],
    action: () => Array.from({ length: 6 }, (_, k) => cyl("metal", 0.013, 0.66, [Math.cos((k / 6) * Math.PI * 2) * 0.042, 0.08 + Math.sin((k / 6) * Math.PI * 2) * 0.042, 0.45], { segs: 8 })),
    mag: () => [box("olive", 0.12, 0.16, 0.22, [0.13, -0.03, -0.02]), box("metal", 0.05, 0.03, 0.08, [0.07, 0.04, 0.02])],
  },
  // TOW: ống phóng tên lửa vác vai, kính ngắm dẫn đường hộp to bên trái, hai tay cầm; đầu đạn lộ ở miệng ống.
  tow: {
    muzzle: [0, 0.1, 0.7],
    sight: 0.2,
    support: [0.0, 0.03, 0.24],
    stock: 0.36,
    eject: [0, 0.1, -0.55],
    travel: 0,
    parts: () => [
      cyl("olive", 0.075, 1.25, [0, 0.1, 0.08], { segs: 16 }),
      cyl("metal", 0.08, 0.04, [0, 0.1, 0.7], { segs: 16 }),
      cyl("metal", 0.08, 0.04, [0, 0.1, -0.54], { segs: 16 }),
      box("metal", 0.08, 0.1, 0.22, [-0.12, 0.16, 0.0]),
      cyl("steel", 0.022, 0.05, [-0.12, 0.17, -0.13], { segs: 10 }),
      grip("poly", 0.034),
      box("poly", 0.03, 0.1, 0.04, [0, -0.01, 0.24], [0.2, 0, 0]),
      ...trigger(0.035, 0.03),
    ],
    action: () => [],
    mag: () => [cyl("steel", 0.06, 0.05, [0, 0.1, 0.68], { segs: 14, r2: 0.03 })],
  },
  // IGLA: ống phóng phòng không dài thẳng màu ô liu, đầu dò tầm nhiệt tròn ở mũi ống, khối nguồn / tay cầm dưới
  // ống, kính ngắm khung bên trái. Bắn đi thì nắp mũi ("mag") biến mất tới khi nạp ống mới.
  igla: {
    muzzle: [0, 0.09, 0.82],
    sight: 0.17,
    support: [0.0, 0.03, 0.26],
    stock: 0.62,
    eject: [0, 0.09, -0.6],
    travel: 0,
    parts: () => [
      cyl("olive", 0.04, 1.42, [0, 0.09, 0.1], { segs: 14 }),
      cyl("olive", 0.046, 0.12, [0, 0.09, -0.56], { segs: 14, r2: 0.052, open: true }),
      cyl("poly", 0.045, 0.06, [0, 0.09, 0.3], { segs: 14 }),
      box("poly", 0.07, 0.09, 0.2, [0, 0.005, 0.12]),
      cyl("poly", 0.022, 0.16, [0, -0.02, 0.27], { segs: 10 }),
      grip("poly", 0.034),
      ...trigger(0.035, 0.03),
      box("metal", 0.012, 0.06, 0.12, [-0.055, 0.15, 0.05]),
      box("metal", 0.03, 0.03, 0.03, [-0.055, 0.19, 0.0]),
      post(0.17, 0.4, 0.13),
    ],
    action: () => [],
    mag: () => [cyl("poly", 0.042, 0.04, [0, 0.09, 0.83], { segs: 14, r2: 0.03 }), sph("steel", 0.03, [0, 0.09, 0.85], [1, 1, 0.6], undefined, [10, 8])],
  },
  // AWM: khung báng xanh ô liu có lỗ ngón cái, nòng to với hãm nẩy, ống ngắm lớn, chân chống.
  awm: {
    muzzle: [0, 0.1, 0.78],
    sight: 0.16,
    support: [0.0, 0.04, 0.25],
    stock: 0.46,
    eject: [-0.021, 0.12, 0.02],
    travel: 0.065,
    parts: () => [
      box("olive", 0.06, 0.07, 0.46, [0, 0.07, 0.1]),
      cyl("metal", 0.02, 0.26, [0, 0.115, 0.0]),
      cyl("metal", 0.014, 0.38, [0, 0.1, 0.52]),
      box("metal", 0.04, 0.035, 0.07, [0, 0.1, 0.745]),
      box("olive", 0.05, 0.05, 0.3, [0, 0.1, -0.28]),
      box("olive", 0.05, 0.035, 0.22, [0, 0.0, -0.3]),
      box("olive", 0.052, 0.14, 0.035, [0, 0.055, -0.44]),
      box("poly", 0.054, 0.14, 0.012, [0, 0.055, -0.463]),
      box("olive", 0.04, 0.022, 0.1, [0, 0.135, -0.25]),
      grip("olive", 0.035),
      ...trigger(0.035, 0.02),
      ...bipod(0.05, 0.42, 0.28),
      ...rail(-0.1, 0.14, 0.142, 0.026),
      // Thước ngắm cao hơn ray (ray nằm ngay trên hộp khoá nòng, trước đây che đường ngắm).
      ...irons(0.16, 0.72, 0.19, 0.115),
    ],
    // Tay khoá và thân khoá lộ ở cửa hất vỏ.
    action: () => [...bolt(0.115, -0.08), box("steel", 0.004, 0.014, 0.07, [-0.0205, 0.115, 0.0])],
    mag: () => [box("metal", 0.035, 0.06, 0.1, [0, 0.015, 0.07])],
  },
};

const DEFAULT_GUN = GUNS.m416!;
type Merged = { key: string; geo: BufferGeometry }[];
const built = new Map<string, Merged>();

/** Các hình đã gộp của súng theo phần: thân, băng đạn, phần lùi khi lên đạn (mỗi phần một khoá cache riêng). */
function gunParts(id: string, part: "body" | "mag" | "action" = "body"): Merged {
  const key = `${id}|${part}`;
  let b = built.get(key);
  if (!b) {
    const g = GUNS[id] ?? DEFAULT_GUN;
    b = merge(part === "body" ? g.parts() : part === "mag" ? (g.mag?.() ?? []) : (g.action?.() ?? []));
    built.set(key, b);
  }
  return b;
}

/** Tâm hộp bao của các hình đã gộp (null nếu rỗng). */
function listCenter(list: Merged): V3 | null {
  if (!list.length) return null;
  const b = new Box3();
  for (const { geo } of list) {
    if (!geo.boundingBox) geo.computeBoundingBox();
    b.union(geo.boundingBox!);
  }
  const c = b.getCenter(new Vector3());
  return [c.x, c.y, c.z];
}

/** Cửa hất vỏ đạn (bên phải hộp khoá nòng) trong toạ độ súng. */
export function ejectPort(id: string): [number, number, number] {
  return [...(GUNS[id] ?? DEFAULT_GUN).eject];
}

/** Quãng lùi của khối trượt / khoá nòng khi lên đạn (mét, theo -z). */
export function actionTravel(id: string): number {
  return (GUNS[id] ?? DEFAULT_GUN).travel;
}

/** Súng có băng đạn rời không (súng bẻ nòng thì không). */
export function hasMag(id: string): boolean {
  return gunParts(id, "mag").length > 0;
}

/** Tâm hộp bao của băng đạn trong toạ độ súng (không có băng: một điểm dưới tay cầm). */
export function magCenter(id: string): [number, number, number] {
  return listCenter(gunParts(id, "mag")) ?? [0, -0.1, 0.1];
}

/** Đầu nòng (nơi loé lửa) trong toạ độ súng, ở tỉ lệ 1; lắp đầu nòng (giảm thanh, bù giật...) thì dài ra. */
export function muzzleOffset(weaponId: string, atts = ""): [number, number, number] {
  const m = [...(GUNS[weaponId] ?? DEFAULT_GUN).muzzle] as [number, number, number];
  m[2] += muzzleExtra(weaponId, atts);
  return m;
}

/** Đầu nòng lắp thêm dài bao nhiêu. */
function muzzleExtra(weaponId: string, atts: string): number {
  const list = atts.split(",");
  const pistol = (GUNS[weaponId] ?? DEFAULT_GUN).stock === 0;
  if (list.includes("suppressor")) return pistol ? 0.12 : 0.17;
  if (list.includes("comp") || list.includes("flashhider")) return 0.055;
  if (list.includes("choke")) return 0.03;
  return 0;
}

/** Độ cao đường ngắm (điểm ruồi / tâm ống ngắm) so với tay cầm. */
export function sightHeight(weaponId: string): number {
  return (GUNS[weaponId] ?? DEFAULT_GUN).sight;
}

/** Chỗ tay trái đỡ súng (dưới ốp lót tay; súng lục thì ôm lấy tay phải). */
export function supportOffset(weaponId: string, atts = ""): [number, number, number] {
  const p = [...(GUNS[weaponId] ?? DEFAULT_GUN).support] as [number, number, number];
  // Có tay cầm dưới ốp lót tay thì tay trái nắm tay cầm (thấp xuống).
  const list = atts.split(",");
  if (list.includes("vgrip")) p[1] -= 0.075;
  else if (list.includes("agrip")) {
    p[1] -= 0.035;
    p[2] -= 0.02;
  } else if (list.includes("halfgrip")) p[1] -= 0.03;
  return p;
}

// ---------------------------------------------------------------------------- phụ kiện

/** Hình của một phụ kiện, đặt đúng chỗ trên khẩu súng này (toạ độ súng). */
function attachmentParts(weaponId: string, att: string): Part[] {
  const g = GUNS[weaponId] ?? DEFAULT_GUN;
  const [, my, mz] = g.muzzle;
  const pistol = g.stock === 0;
  const [, sy, sz] = g.support;
  switch (att) {
    case "suppressor": {
      // Ống giảm thanh: trụ dài đen mờ, hai vành.
      const len = pistol ? 0.12 : 0.17;
      const r = pistol ? 0.014 : 0.019;
      return [
        cyl("poly", r, len, [0, my, mz + len / 2 - 0.005], { segs: 16 }),
        cyl("metal", r * 1.08, 0.012, [0, my, mz + 0.004], { segs: 16 }),
        cyl("metal", r * 1.05, 0.01, [0, my, mz + len - 0.01], { segs: 16 }),
      ];
    }
    case "comp":
      // Bù giật: khối trụ có rãnh xả khí phía trên.
      return [
        cyl("metal", 0.014, 0.055, [0, my, mz + 0.027], { segs: 12 }),
        box("poly", 0.006, 0.006, 0.012, [0, my + 0.013, mz + 0.018]),
        box("poly", 0.006, 0.006, 0.012, [0, my + 0.013, mz + 0.036]),
      ];
    case "flashhider": {
      // Che lửa: ống có các khe dọc (bốn nan).
      const out: Part[] = [cyl("metal", 0.012, 0.02, [0, my, mz + 0.01], { segs: 10 })];
      for (let k = 0; k < 4; k++) {
        const a = (k / 4) * Math.PI * 2 + Math.PI / 4;
        out.push(box("metal", 0.004, 0.004, 0.035, [Math.cos(a) * 0.011, my + Math.sin(a) * 0.011, mz + 0.037]));
      }
      return out;
    }
    case "choke":
      return [cyl("metal", 0.016, 0.03, [0, my, mz + 0.015], { segs: 12, r2: 0.013 })];
    case "vgrip":
      // Tay cầm dọc dưới ốp lót tay.
      return [cyl("poly", 0.013, 0.085, [0, sy - 0.06, sz + 0.005], { axis: "y", segs: 10 }), box("poly", 0.022, 0.012, 0.03, [0, sy - 0.02, sz + 0.005])];
    case "agrip":
      // Tay cầm nghiêng: nêm dẹt chéo về trước.
      return [box("poly", 0.024, 0.03, 0.08, [0, sy - 0.035, sz + 0.02], [0.45, 0, 0])];
    case "halfgrip":
      return [box("poly", 0.022, 0.025, 0.055, [0, sy - 0.03, sz + 0.01], [-0.2, 0, 0])];
    case "bipod":
      // Chân chống gấp dưới ốp lót tay: kẹp ray, hai chân gấp dọc nòng (súng có sẵn chân chống thì thôi).
      if (weaponId === "m249" || weaponId === "dp28" || weaponId === "awm") return [];
      return [box("metal", 0.03, 0.018, 0.035, [0, sy - 0.03, sz + 0.06]), ...bipod(sy - 0.045, sz + 0.06, 0.22)];
    case "dualmag": {
      // Hộp đạn kép: băng thứ hai dán ngược cạnh băng đang lắp, quấn băng dính.
      const c = magCenter(weaponId);
      const spare = (g.mag?.() ?? []).map(([k, geo]): Part => [k, geo.translate(0.032, 0, 0)]);
      return [...spare, box("olive", 0.066, 0.018, 0.075, [c[0] + 0.016, c[1], c[2]])];
    }
    case "tacstock":
      // Báng chiến thuật: đế tì vai cao su, gờ trên.
      return pistol ? [] : [box("poly", 0.04, 0.12, 0.03, [0, -0.02, -g.stock + 0.01]), box("poly", 0.03, 0.02, 0.1, [0, 0.045, -g.stock + 0.06])];
    case "cheekpad":
      return pistol ? [] : [box("tan", 0.032, 0.028, 0.12, [0, 0.055, -g.stock * 0.55])];
    case "quickmag": {
      // Băng thay nhanh: quai kéo đỏ ở đáy băng.
      const c = magCenter(weaponId);
      return [box("red", 0.02, 0.012, 0.03, [c[0], c[1] - (pistol ? 0.06 : 0.1), c[2]])];
    }
    case "extquick": {
      const c = magCenter(weaponId);
      return [box("red", 0.02, 0.012, 0.03, [c[0], c[1] - (pistol ? 0.08 : 0.14), c[2]])];
    }
    case "m203": {
      // Ống phóng lựu M203 dưới ốp lót tay (lính Đột Kích): nòng 40 mm, khối khoá nòng, vòng cò riêng, thước ngắm bậc
      // thang gập bên trái.
      if (pistol) return [];
      const y = sy - 0.052;
      const z0 = sz - 0.07;
      return [
        cyl("metal", 0.024, 0.3, [0, y, z0 + 0.15], { segs: 16 }),
        cyl("poly", 0.0175, 0.012, [0, y, z0 + 0.3], { segs: 14, open: true }),
        box("metal", 0.04, 0.034, 0.1, [0, y + 0.006, z0 - 0.02]),
        box("metal", 0.022, 0.016, 0.24, [0, y + 0.028, z0 + 0.12]),
        box("metal", 0.008, 0.035, 0.008, [0, y - 0.03, z0 - 0.035]),
        box("metal", 0.008, 0.008, 0.06, [0, y - 0.046, z0 - 0.01]),
        box("metal", 0.006, 0.026, 0.008, [0, y - 0.022, z0 - 0.005]),
        box("metal", 0.004, 0.03, 0.022, [0.03, y + 0.05, z0 + 0.02]),
      ];
    }
    default:
      return [];
  }
}

/** Các phụ kiện lắp trên súng (chuỗi "comp,vgrip"), gộp theo vật liệu, cache theo súng + bộ phụ kiện. */
function AttachmentParts({ weaponId, atts, opacity, view }: { weaponId: string; atts: string; opacity: number; view: boolean }) {
  const ids = atts.split(",").filter((id) => id && id !== "extmag");
  const real = useRealMuzzle(weaponId, view ? ids : []);
  if (!ids.length) return null;
  // Đầu nòng đã có mô hình thật thì bỏ hình thủ tục của nó.
  const plain = ids.filter((id) => !real[id]);
  const key = `att:${weaponId}:${[...plain].sort().join(",")}`;
  const [, my, mz] = (GUNS[weaponId] ?? DEFAULT_GUN).muzzle;
  return (
    <>
      <Parts list={gearParts(key, () => plain.flatMap((id) => attachmentParts(weaponId, id)))} opacity={opacity} view={view} />
      {Object.entries(real).map(([id, obj]) => (
        <group key={id} position={[0, my, mz]}>
          <primitive object={obj} />
        </group>
      ))}
    </>
  );
}

/** Đầu nòng có mô hình thật (góc nhất): id phụ kiện → mô hình GLB (gốc ở miệng nòng, dài đúng `muzzleExtra`). */
const REAL_MUZZLE: Record<string, string> = { comp: "gun_att_comp", flashhider: "gun_att_flashhider" };

/** Mô hình thật của các đầu nòng đang lắp, đã tải và khớp độ dài; chưa có thì thiếu khoá (vẽ thủ tục). */
function useRealMuzzle(weaponId: string, ids: string[]): Record<string, Object3D> {
  const want = ids.filter((id) => REAL_MUZZLE[id]).join(",");
  const get = useThree((s) => s.get);
  const [real, setReal] = useState<{ key: string; objs: Record<string, Object3D> }>({ key: "", objs: {} });
  useEffect(() => {
    if (!want) return;
    let alive = true;
    const key = `${weaponId}|${want}`;
    void Promise.all(want.split(",").map(async (id) => [id, await loadRealAttachment(REAL_MUZZLE[id]!, (a) => muzzleFits(a, muzzleExtra(weaponId, id)), get)] as const)).then((all) => {
      if (alive) setReal({ key, objs: Object.fromEntries(all.filter((e): e is [string, Object3D] => !!e[1])) });
    });
    return () => void (alive = false);
  }, [weaponId, want, get]);
  return want && real.key === `${weaponId}|${want}` ? real.objs : {};
}

/** Phụ kiện nằm dưới đất (để nhặt, để làm hình trong cửa hàng): lắp tạm trên một khẩu mẫu rồi dời về gốc. */
function LooseAttachment({ id }: { id: string }) {
  const host = id === "choke" ? "s686" : id === "cheekpad" ? "kar98k" : "m416";
  if (id === "dualmag")
    return (
      <group rotation-z={Math.PI / 2} position-y={0.03}>
        <MagModel weaponId="m416" />
        <group position-x={0.032}>
          <MagModel weaponId="m416" />
        </group>
      </group>
    );
  const g = GUNS[host]!;
  const center: [number, number, number] =
    id === "suppressor" || id === "comp" || id === "flashhider" || id === "choke"
      ? [0, g.muzzle[1], g.muzzle[2] + 0.05]
      : id === "vgrip" || id === "agrip" || id === "halfgrip" || id === "bipod"
        ? [0, g.support[1] - 0.04, g.support[2]]
        : id === "tacstock"
          ? [0, 0, -g.stock + 0.04]
          : id === "cheekpad"
            ? [0, 0.055, -g.stock * 0.55]
            : magCenter(host);
  if (id === "extmag" || id === "quickmag" || id === "extquick") {
    // Băng đạn rời: băng M416, dài hơn nếu là băng mở rộng.
    return (
      <group rotation-z={Math.PI / 2} position-y={0.03} scale={[1, id === "quickmag" ? 1 : 1.35, 1]}>
        <MagModel weaponId="m416" />
      </group>
    );
  }
  return (
    <group rotation-y={Math.PI / 2} position={[0, 0.03, 0]}>
      <group position={[-center[0], -center[1], -center[2]]}>
        <Parts list={gearParts(`loose:${id}`, () => attachmentParts(host, id === "extmag" ? "quickmag" : id))} />
      </group>
    </group>
  );
}

/** Chiều dài báng tính từ tay cầm ra sau (0: súng lục). */
export function stockLength(weaponId: string): number {
  return (GUNS[weaponId] ?? DEFAULT_GUN).stock;
}

// ---------------------------------------------------------------------------- ống ngắm

/** Chỗ đặt ống ngắm trên ray (toạ độ súng): z giữa ống; y là mặt ray (ngay dưới thước ngắm sắt). */
export function railMount(weaponId: string): V3 {
  const g = GUNS[weaponId] ?? DEFAULT_GUN;
  return [0, g.sight - 0.012, g.stock === 0 ? 0.045 : 0.07];
}

/** Tâm ống ngắm cao hơn mặt ray chừng này (mắt nhìn qua đúng tâm ống khi ngắm). */
export function opticHeight(sight: string): number {
  return sight === "reddot" ? 0.024 : sight === "holo" ? 0.028 : sight === "x2" ? 0.032 : sight === "x4" ? 0.036 : sight === "x8" ? 0.04 : sight === "x15" ? 0.044 : sight === "x20" ? 0.048 : 0.012;
}

/** Độ cao đường ngắm so với tay cầm khi lắp ống này (không có ống thì là thước ngắm sắt). */
export function aimLineHeight(weaponId: string, sight: string): number {
  return sight ? railMount(weaponId)[1] + opticHeight(sight) : sightHeight(weaponId);
}

/** Ống ngắm dựng quanh gốc (mặt ray ở y = 0, giữa ống ở z = 0, nhìn theo +z). */
function sightParts(id: string): Part[] {
  const h = opticHeight(id);
  const mount = (len: number): Part[] => [box("metal", 0.03, 0.012, len, [0, 0.006, 0]), box("metal", 0.036, 0.006, 0.012, [0, 0.003, -len / 2 + 0.01]), box("metal", 0.036, 0.006, 0.012, [0, 0.003, len / 2 - 0.01])];
  switch (id) {
    case "reddot":
      // Hộp nhỏ, ống kính tròn ngắn, núm chỉnh độ sáng bên hông.
      return [
        ...mount(0.05),
        cyl("metal", 0.02, 0.045, [0, h, 0], { segs: 16, open: true }),
        cyl("reflex", 0.016, 0.004, [0, h, 0.018], { segs: 16 }),
        cyl("metal", 0.007, 0.012, [-0.024, h - 0.004, -0.004], { axis: "x", segs: 8 }),
      ];
    case "holo":
      // Khung chữ nhật mở, kính phẳng đứng, đế pin phía sau.
      return [
        box("metal", 0.036, 0.018, 0.075, [0, 0.009, 0]),
        box("metal", 0.004, 0.036, 0.03, [0.021, h, 0.02]),
        box("metal", 0.004, 0.036, 0.03, [-0.021, h, 0.02]),
        box("metal", 0.046, 0.005, 0.03, [0, h + 0.02, 0.02]),
        box("reflex", 0.038, 0.032, 0.002, [0, h, 0.03]),
        // Hộp pin thấp hẳn dưới đường ngắm (trước đây nhô cao hơn tâm kính nên che mất vòng holo).
        box("poly", 0.032, 0.008, 0.03, [0, 0.013, -0.022]),
      ];
    case "x2":
      // 2x: thân hộp gọn kiểu ACOG ngắn, ống kính trước to, sợi quang đỏ trên nóc (nhìn là biết ống thấp bội).
      return [
        ...mount(0.07),
        box("metal", 0.034, 0.03, 0.075, [0, h - 0.004, 0]),
        cyl("metal", 0.022, 0.03, [0, h, 0.05], { segs: 16 }),
        cyl("metal", 0.018, 0.025, [0, h, -0.048], { segs: 16 }),
        cyl("lens", 0.02, 0.003, [0, h, 0.066], { segs: 16 }),
        box("red", 0.006, 0.004, 0.045, [0, h + 0.012, 0]),
      ];
    case "x4":
      // 4x: ống trụ dài hơn, loe hai đầu, núm chỉnh trên nóc.
      return [
        ...mount(0.09),
        cyl("metal", 0.018, 0.14, [0, h, 0], { segs: 16 }),
        cyl("metal", 0.024, 0.04, [0, h, 0.085], { segs: 16, r2: 0.018 }),
        cyl("metal", 0.018, 0.035, [0, h, -0.08], { segs: 16, r2: 0.021 }),
        cyl("lens", 0.023, 0.003, [0, h, 0.106], { segs: 16 }),
        cyl("metal", 0.01, 0.016, [0, h + 0.022, 0.005], { axis: "y", segs: 10 }),
      ];
    case "x15":
      // 15x (DMR): ống dài hơn 8x, thân đậm, chụp nắng ở đầu trước, núm chỉnh gió bên hông và độ cao trên nóc.
      return [
        ...mount(0.13),
        cyl("metal", 0.019, 0.25, [0, h, 0], { segs: 16 }),
        cyl("metal", 0.031, 0.075, [0, h, 0.145], { segs: 18, r2: 0.02 }),
        cyl("metal", 0.034, 0.03, [0, h, 0.205], { segs: 18, open: true }),
        cyl("metal", 0.02, 0.055, [0, h, -0.14], { segs: 18, r2: 0.026 }),
        cyl("lens", 0.029, 0.003, [0, h, 0.178], { segs: 18 }),
        cyl("metal", 0.013, 0.022, [0, h + 0.024, 0.01], { axis: "y", segs: 10 }),
        cyl("metal", 0.013, 0.022, [-0.024, h, 0.01], { axis: "x", segs: 10 }),
      ];
    case "x20":
      // 20x (bắn tỉa): ống dài nhất, vòng chỉnh thị sai ở đầu trước, vỏ bọc nắng dài, hai núm chỉnh.
      return [
        ...mount(0.15),
        cyl("metal", 0.02, 0.29, [0, h, 0], { segs: 16 }),
        cyl("metal", 0.034, 0.085, [0, h, 0.165], { segs: 20, r2: 0.021 }),
        cyl("metal", 0.037, 0.045, [0, h, 0.24], { segs: 20, open: true }),
        cyl("metal", 0.022, 0.06, [0, h, -0.16], { segs: 18, r2: 0.028 }),
        cyl("metal", 0.026, 0.012, [0, h, 0.108], { segs: 16 }),
        cyl("lens", 0.032, 0.003, [0, h, 0.205], { segs: 20 }),
        cyl("metal", 0.014, 0.024, [0, h + 0.026, 0.012], { axis: "y", segs: 10 }),
        cyl("metal", 0.014, 0.024, [-0.026, h, 0.012], { axis: "x", segs: 10 }),
        cyl("metal", 0.012, 0.02, [0.026, h, 0.012], { axis: "x", segs: 10 }),
      ];
    default:
      // 8x: ống dài, hai đầu loe, núm chỉnh trên nóc và hông.
      return [
        ...mount(0.11),
        cyl("metal", 0.017, 0.2, [0, h, 0], { segs: 16 }),
        cyl("metal", 0.028, 0.06, [0, h, 0.12], { segs: 18, r2: 0.018 }),
        cyl("metal", 0.018, 0.05, [0, h, -0.115], { segs: 18, r2: 0.024 }),
        cyl("lens", 0.026, 0.003, [0, h, 0.152], { segs: 18 }),
        cyl("metal", 0.012, 0.02, [0, h + 0.022, 0.005], { axis: "y", segs: 10 }),
        cyl("metal", 0.012, 0.02, [-0.022, h, 0.005], { axis: "x", segs: 10 }),
      ];
  }
}

/**
 * Ống ngắm có mô hình thật (góc nhất): id → mô hình GLB (gốc ở mặt ray, giữa ống ở z = 0 như `sightParts`).
 * `glassZ`: chỗ kính phản xạ (đúng chỗ thủ tục, tâm chấm / vòng vẽ ngay sau kính ở ViewModel); `mount`: mô hình không có đế,
 * giữ đế thủ tục (ba hình đầu của `sightParts`). Kính, tâm ngắm và độ cao đường ngắm vẫn theo số thủ tục.
 */
const REAL_SIGHTS: Record<string, { model: string; glassZ?: number; mount?: boolean }> = {
  reddot: { model: "gun_att_reddot", glassZ: 0.018 },
  holo: { model: "gun_att_holo", glassZ: 0.03 },
  x2: { model: "gun_att_x2", mount: true },
  x4: { model: "gun_att_x4", mount: true },
  x8: { model: "gun_att_x8", mount: true },
  x15: { model: "gun_att_x15", mount: true },
  x20: { model: "gun_att_x20", mount: true },
};

/** Ống ngắm theo id (SIGHTS), gốc ở mặt ray. Súng trước mặt: mô hình thật khi đã tải, không thì hình thủ tục. */
export function SightModel({ id, opacity = 1, view = false }: { id: string; opacity?: number; view?: boolean }) {
  const real = useRealSight(id, view);
  if (!real) return <Parts list={gearParts(`sight:${id}`, () => sightParts(id))} opacity={opacity} view={view} />;
  return (
    <>
      {REAL_SIGHTS[id]!.mount && <Parts list={gearParts(`sightmount:${id}`, () => sightParts(id).slice(0, 3))} opacity={opacity} view />}
      <primitive object={real} />
    </>
  );
}

/** Mô hình thật của phụ kiện (GLB) đã tải, khớp số đo (`fits`) và dịch xong shader; null nếu tắt, lỗi hay lệch số đo. */
async function loadRealAttachment(model: string, fits: (anchors: Record<string, V3>) => boolean, get: () => RootState): Promise<Object3D | null> {
  const m = await loadModel(model);
  if (!m) return null;
  if (!fits(m.entry.anchors)) return console.warn(`[assets] ${model} lệch số đo thủ tục, giữ hình thủ tục`), null;
  const { body } = realParts(m.scene);
  body.traverse((o) => o.layers.set(VIEW_LAYER));
  body.updateMatrixWorld(true);
  const { gl, camera, scene } = get();
  await compile(gl as unknown as WebGPURenderer, body, camera, scene);
  return body;
}

/** Mô hình thật của ống ngắm khi đã tải; chưa có thì null (vẽ thủ tục). */
function useRealSight(id: string, on: boolean): Object3D | null {
  const spec = on ? REAL_SIGHTS[id] : undefined;
  const get = useThree((s) => s.get);
  const [real, setReal] = useState<{ id: string; obj: Object3D } | null>(null);
  useEffect(() => {
    if (!spec) return;
    let alive = true;
    void loadRealAttachment(spec.model, (a) => sightFits(a, opticHeight(id), spec.glassZ), get).then((obj) => alive && obj && setReal({ id, obj }));
    return () => void (alive = false);
  }, [id, spec, get]);
  return spec && real?.id === id ? real.obj : null;
}

/** Vẽ các hình đã gộp với vật liệu dùng chung. */
function Parts({ list, opacity = 1, view = false, skin = "" }: { list: { key: string; geo: BufferGeometry }[]; opacity?: number; view?: boolean; skin?: string }) {
  return (
    <>
      {list.map(({ key, geo }) => {
        // Skin súng (gacha): thay vật liệu thân súng (kim loại, nhựa, gỗ); kính, ống ngắm giữ nguyên.
        const skinned = skin ? (view ? skinViewMaterial(key, skin) : skinMaterial(key, skin, opacity)) : null;
        // Súng của người khác vẽ gộp theo (hình, vật liệu); súng trước mặt (`view`) ở lớp vẽ riêng nên vẫn là Mesh.
        return <Part key={key} solo={view} geometry={geo} material={skinned ?? (view ? viewMaterial(key) : gearMaterial(key, opacity))} castShadow={!view} receiveShadow />;
      })}
    </>
  );
}

/** Khẩu súng theo id (WEAPONS). Gốc ở tay cầm, nòng theo +z. `view`: súng trước mặt ở góc thứ nhất (vẽ đè lên cảnh). */
export function GunModel({ weaponId, sight = "", atts = "", skin = "", scale = 1, opacity = 1, view = false }: { weaponId: string; sight?: string; atts?: string; skin?: string; scale?: number; opacity?: number; view?: boolean }) {
  // Băng mở rộng: băng dài thêm về phía dưới.
  const ext = atts.split(",").some((id) => id === "extmag" || id === "extquick");
  // Mô hình thật chỉ cho súng trước mặt, không skin (skin phủ lên vật liệu thủ tục).
  const real = useRealGun(weaponId, view && !skin);
  return (
    <group scale={scale}>
      {real ? <primitive object={real.body} /> : <Parts list={gunParts(weaponId, "body")} opacity={opacity} view={view} skin={skin} />}
      {/* Băng đạn và phần lùi khi lên đạn tách riêng để hoạt ảnh thay đạn / bắn tìm theo tên mà dời hoặc ẩn. */}
      <group name="mag">
        <group scale={[1, ext ? 1.35 : 1, 1]}>
          {real?.mag ? <primitive object={real.mag} /> : <Parts list={gunParts(weaponId, "mag")} opacity={opacity} view={view} skin={skin} />}
        </group>
      </group>
      {atts && <AttachmentParts weaponId={weaponId} atts={atts} opacity={opacity} view={view} />}
      <group name="action">
        {real ? <primitive object={real.action} /> : <Parts list={gunParts(weaponId, "action")} opacity={opacity} view={view} skin={skin} />}
      </group>
      {sight && (
        <group position={railMount(weaponId)}>
          <SightModel id={sight} opacity={opacity} view={view} />
        </group>
      )}
    </group>
  );
}

// ---------------------------------------------------------------------------- mô hình thật (R3.3)

/** Súng có mô hình GLB (manifest tài nguyên) cho góc thứ nhất: id súng → id mô hình. */
const REAL_GUNS: Record<string, string> = { akm: "gun_akm", m416: "gun_m416", p92: "gun_p92", awm: "gun_awm", ump45: "gun_ump45", scar: "gun_scar", deagle: "gun_deagle", minigun: "gun_minigun", sks: "gun_sks", vector: "gun_vector" };

const realGunFits = (weaponId: string, anchors: Record<string, V3>) => {
  const g = GUNS[weaponId];
  return !!g && anchorsFit(anchors, g.muzzle, g.sight, railMount(weaponId)[1]);
};

/** Các phần của mô hình thật; không có băng rời (súng lục liền báng) thì `mag` null và băng thủ tục được dùng. */
type RealGun = { body: Object3D; mag: Object3D | null; action: Object3D };
/** Vật liệu góc nhất (drawOnTop) theo vật liệu gốc của mô hình; theo scene nên trả tài nguyên (releaseAssets) là bỏ theo. */
const realMats = new WeakMap<Object3D, Map<Material, Material>>();

/**
 * Bản sao các phần của mô hình (dùng chung hình, vật liệu góc nhất dùng chung): lưới "mag", "action" riêng, mọi lưới khác
 * gộp vào thân. Vật liệu tên "gear:<khoá>" (mô hình không có vân) dùng vật liệu thủ tục của súng (viewMaterial).
 */
function realParts(scene: Object3D): RealGun {
  let mats = realMats.get(scene);
  if (!mats) realMats.set(scene, (mats = new Map()));
  const prep = (src: Object3D): Object3D => {
    const c = src.clone();
    c.name = "";
    c.traverse((o) => {
      const mesh = o as Mesh;
      if (!mesh.isMesh) return;
      const from = mesh.material as Material;
      let m = mats.get(from);
      if (!m) {
        if (from.name.startsWith("gear:")) m = viewMaterial(from.name.slice(5));
        else {
          const v = (from as MeshStandardMaterial).clone();
          // Vân thật đã có: không phủ vân chi tiết, giữ pháp tuyến của mô hình.
          v.userData.detail = "none";
          m = drawOnTop(v);
        }
        mats.set(from, m);
      }
      mesh.material = m;
      mesh.geometry.userData.smooth = true;
      mesh.receiveShadow = true;
    });
    return c;
  };
  const body = new Group();
  for (const o of scene.children) if (o.name !== "mag" && o.name !== "action" && !o.name.startsWith("anchor_")) body.add(prep(o));
  const mag = scene.getObjectByName("mag");
  const action = scene.getObjectByName("action");
  return { body, mag: mag ? prep(mag) : null, action: action ? prep(action) : new Group() };
}

/** Mô hình thật của súng trước mặt khi đã tải, khớp số đo và dịch xong shader; chưa có thì null (vẽ thủ tục). */
function useRealGun(weaponId: string, on: boolean): RealGun | null {
  const modelId = on ? REAL_GUNS[weaponId] : undefined;
  const get = useThree((s) => s.get);
  const [gun, setGun] = useState<{ id: string; parts: RealGun } | null>(null);
  useEffect(() => {
    if (!modelId) return;
    let alive = true;
    void loadModel(modelId).then(async (m) => {
      if (!m || !alive) return;
      if (!realGunFits(weaponId, m.entry.anchors)) return console.warn(`[assets] ${modelId} lệch số đo ${weaponId}, giữ hình thủ tục`);
      const parts = realParts(m.scene);
      // Dịch shader khi còn chưa hiện (lớp súng trước mặt có camera riêng trong danh sách đích dịch sẵn).
      const tmp = new Group().add(parts.body, parts.action, ...(parts.mag ? [parts.mag] : []));
      tmp.traverse((o) => o.layers.set(VIEW_LAYER));
      tmp.updateMatrixWorld(true);
      const { gl, camera, scene } = get();
      await compile(gl as unknown as WebGPURenderer, tmp, camera, scene);
      if (alive) setGun({ id: weaponId, parts });
    });
    return () => void (alive = false);
  }, [modelId, weaponId, get]);
  return modelId && gun?.id === weaponId ? gun.parts : null;
}

/** Chỉ băng đạn của khẩu súng, dời cho tâm băng ở gốc (để cầm trên tay khi thay đạn). */
export function MagModel({ weaponId, view = false, opacity = 1 }: { weaponId: string; view?: boolean; opacity?: number }) {
  const list = gunParts(weaponId, "mag");
  const real = useRealGun(weaponId, view);
  if (!list.length) return null;
  const c = magCenter(weaponId);
  return (
    <group position={[-c[0], -c[1], -c[2]]}>
      {real?.mag ? <primitive object={real.mag} /> : <Parts list={list} opacity={opacity} view={view} />}
    </group>
  );
}

// ---------------------------------------------------------------------------- áo giáp và mũ

/**
 * Áo giáp theo cấp, dựng trong toạ độ thân người (y = 0 ở eo, ngực quanh y 0.3, mặt trước +z).
 * Cấp 1: áo vải chần mềm. Cấp 2: thêm tấm chắn trước sau và túi băng đạn. Cấp 3: đen, tấm to, đệm vai, cổ, hông, hai hàng túi.
 */
function vestParts(level: number): Part[] {
  const k = level >= 3 ? "vest3" : level === 2 ? "vest2" : "vest1";
  const pts = [
    [0.166, 0.05],
    [0.172, 0.12],
    [0.183, 0.2],
    [0.194, 0.28],
    [0.197, 0.35],
    [0.188, 0.41],
    [0.168, 0.45],
  ].map(([r, y]) => new Vector2(r!, y!));
  const shell = new LatheGeometry(pts, 18);
  const parts: Part[] = [[k, place(shell, [0, 0, 0], [0, 0, 0], [1, 1, 0.78])]];
  // Quai vai.
  for (const x of [-0.095, 0.095]) parts.push(box(k, 0.065, 0.024, 0.25, [x, 0.49, 0], [0, 0, x > 0 ? -0.35 : 0.35]));
  if (level <= 1) {
    // Đường chần ngang trên áo mềm.
    for (const y of [0.16, 0.26, 0.36]) parts.push(ring("strap", 0.176 + (y - 0.16) * 0.1, (0.176 + (y - 0.16) * 0.1) * 0.78, 0.006, [0, y, 0]));
    return parts;
  }
  const big = level >= 3;
  // Tấm chắn trước và sau.
  parts.push(box("plate", big ? 0.28 : 0.25, big ? 0.3 : 0.26, 0.03, [0, 0.28, 0.148]));
  parts.push(box("plate", big ? 0.28 : 0.25, big ? 0.3 : 0.26, 0.03, [0, 0.28, -0.148]));
  // Dải vải MOLLE sau lưng: các hàng đai khâu chặn thành từng ô để móc túi.
  for (const y of big ? [0.19, 0.25, 0.31, 0.37] : [0.22, 0.29, 0.36]) {
    for (let i = 0; i < 5; i++) parts.push(box("strap", 0.044, 0.02, 0.006, [-0.1 + i * 0.05, y, -0.166]));
  }
  // Túi băng đạn phía trước bụng, nắp túi sẫm hơn.
  const rows = big ? [0.13, 0.22] : [0.14];
  for (const y of rows) {
    for (const x of [-0.085, 0, 0.085]) {
      parts.push(box("pouch", 0.07, 0.09, 0.045, [x, y, 0.182]));
      parts.push(box("strap", 0.072, 0.02, 0.047, [x, y + 0.04, 0.183]));
    }
  }
  // Bộ đàm bên trái ngực, dây đai hông.
  parts.push(box("pouch", 0.05, 0.1, 0.04, [0.12, 0.34, 0.16]));
  parts.push(cyl("strap", 0.004, 0.12, [0.12, 0.44, 0.16], { axis: "y", segs: 5 }));
  parts.push(ring("strap", 0.17, 0.134, 0.012, [0, 0.07, 0]));
  if (big) {
    // Tấm hông, đệm vai, cổ giáp, tấm che hạ bộ.
    for (const x of [-0.19, 0.19]) {
      parts.push(box("plate", 0.03, 0.18, 0.14, [x, 0.24, 0]));
      parts.push(sph(k, 0.075, [x * 1.03, 0.44, 0], [1, 0.55, 1.05], [0, 0, x > 0 ? -0.5 : 0.5], [12, 6]));
    }
    parts.push(torus(k, 0.075, 0.022, [0, 0.52, 0.0], [Math.PI / 2, 0, 0], [1.1, 0.85, 1]));
    parts.push(box(k, 0.16, 0.16, 0.03, [0, -0.07, 0.15], [0.12, 0, 0]));
  }
  return parts;
}

/**
 * Mũ theo cấp, trong toạ độ đầu (tâm hộp sọ ở y = 0.1, mặt nhìn +z).
 * Cấp 1: mũ vải có lưỡi trai. Cấp 2: mũ sắt quân đội có ray và giá kính đêm. Cấp 3: mũ nặng có che tai và kính chắn.
 */
function helmetParts(level: number): Part[] {
  if (level <= 1) {
    return [
      dome("helmet1", Math.PI * 0.5, [0, 0.118, -0.005], [0.102, 0.09, 0.114], [-0.12, 0, 0]),
      cyl("helmet1", 0.072, 0.008, [0, 0.128, 0.1], { axis: "y", rot: [0.18, 0, 0], segs: 14 }),
      ring("helmet1", 0.102, 0.114, 0.008, [0, 0.12, -0.005], -0.12),
    ];
  }
  if (level === 2) {
    return [
      dome("helmet2", Math.PI * 0.56, [0, 0.1, -0.008], [0.12, 0.122, 0.132], [-0.1, 0, 0]),
      ring("helmet2", 0.12, 0.132, 0.009, [0, 0.083, -0.006], -0.1),
      box("metal", 0.034, 0.036, 0.016, [0, 0.172, 0.118], [-0.45, 0, 0]),
      box("poly", 0.012, 0.016, 0.085, [0.118, 0.12, -0.005]),
      box("poly", 0.012, 0.016, 0.085, [-0.118, 0.12, -0.005]),
      box("strap", 0.008, 0.07, 0.012, [0.085, 0.035, 0.03], [0, 0, -0.15]),
      box("strap", 0.008, 0.07, 0.012, [-0.085, 0.035, 0.03], [0, 0, 0.15]),
    ];
  }
  return [
    dome("helmet3", Math.PI * 0.6, [0, 0.1, -0.008], [0.13, 0.13, 0.142], [-0.06, 0, 0]),
    ring("helmet3", 0.13, 0.142, 0.011, [0, 0.062, -0.01], -0.06),
    // Che tai hai bên.
    box("helmet3", 0.03, 0.09, 0.11, [0.123, 0.05, -0.015]),
    box("helmet3", 0.03, 0.09, 0.11, [-0.123, 0.05, -0.015]),
    // Kính chắn trước mặt và gờ trán giữ kính.
    [
      "visor",
      place(new CylinderGeometry(0.142, 0.135, 0.095, 16, 1, true, -0.95, 1.9), [0, 0.085, -0.012]),
    ],
    box("helmet3", 0.2, 0.022, 0.03, [0, 0.14, 0.12], [0.15, 0, 0]),
    box("metal", 0.02, 0.03, 0.03, [0.13, 0.12, 0.05]),
    box("metal", 0.02, 0.03, 0.03, [-0.13, 0.12, 0.05]),
  ];
}

const gear = new Map<string, { key: string; geo: BufferGeometry }[]>();
function gearParts(id: string, make: () => Part[]) {
  let b = gear.get(id);
  if (!b) {
    b = merge(make());
    gear.set(id, b);
  }
  return b;
}

/** Áo giáp mặc trên người (toạ độ thân: y = 0 ở eo). */
export function VestModel({ level, opacity = 1 }: { level: number; opacity?: number }) {
  if (level <= 0) return null;
  return <Parts list={gearParts(`vest${level}`, () => vestParts(level))} opacity={opacity} />;
}

/** Mũ đội trên đầu (toạ độ đầu: tâm sọ ở y = 0.1). */
export function HelmetModel({ level, opacity = 1 }: { level: number; opacity?: number }) {
  if (level <= 0) return null;
  return <Parts list={gearParts(`helmet${level}`, () => helmetParts(level))} opacity={opacity} />;
}

// ---------------------------------------------------------------------------- đồ nằm dưới đất

const LOOT: Record<string, () => Part[]> = {
  // Lựu đạn: thân tròn khía, ngòi, cần bẩy, khoen chốt.
  frag: () => [
    sph("olive", 0.034, [0, 0.042, 0], [1, 1.18, 1], undefined, [12, 10]),
    torus("olive", 0.033, 0.004, [0, 0.042, 0], [Math.PI / 2, 0, 0]),
    cyl("steel", 0.012, 0.028, [0, 0.088, 0], { axis: "y", segs: 8 }),
    box("steel", 0.012, 0.07, 0.006, [0, 0.07, 0.034], [-0.15, 0, 0]),
    torus("steel", 0.012, 0.0025, [0.02, 0.095, 0], [0, Math.PI / 2, 0]),
  ],
  // Bom khói: ống trụ xám xanh, sọc trắng, nắp ngòi.
  smoke: () => [
    cyl("olive", 0.03, 0.12, [0, 0.03, 0], { segs: 12 }),
    cyl("white", 0.0305, 0.018, [0, 0.03, 0.02], { segs: 12 }),
    cyl("steel", 0.014, 0.02, [0, 0.03, 0.07], { segs: 8 }),
    box("steel", 0.01, 0.006, 0.07, [0, 0.062, 0.03]),
  ],
  // Lựu đạn choáng: ống trụ xám xanh đục lỗ, hai vành sẫm, ngòi, cần bẩy, khoen chốt.
  flash: () => {
    const r = 0.024;
    const out: Part[] = [
      cyl("flash", r, 0.1, [0, 0.05, 0], { axis: "y", segs: 14 }),
      torus("poly", r, 0.003, [0, 0.012, 0], [Math.PI / 2, 0, 0]),
      torus("poly", r, 0.003, [0, 0.092, 0], [Math.PI / 2, 0, 0]),
      cyl("steel", 0.016, 0.006, [0, 0.103, 0], { axis: "y", segs: 12 }),
      cyl("steel", 0.011, 0.022, [0, 0.116, 0], { axis: "y", segs: 8 }),
      box("steel", 0.012, 0.085, 0.005, [0, 0.07, r + 0.004], [-0.06, 0, 0]),
      box("steel", 0.012, 0.005, 0.026, [0, 0.126, 0.014]),
      torus("steel", 0.012, 0.0025, [0.02, 0.12, 0], [0, Math.PI / 2, 0]),
    ];
    // Ba hàng lỗ thoát chớp sáng quanh thân.
    for (const y of [0.032, 0.052, 0.072]) {
      for (let i = 0; i < 6; i++) {
        const a = (i / 6) * Math.PI * 2 + (y === 0.052 ? Math.PI / 6 : 0);
        out.push(box("poly", 0.008, 0.01, 0.003, [Math.sin(a) * (r + 0.0003), y, Math.cos(a) * (r + 0.0003)], [0, a, 0]));
      }
    }
    return out;
  },
  // Mìn: đĩa dẹt ô liu, mặt nén ở giữa.
  mine: () => [
    cyl("olive", 0.1, 0.04, [0, 0.02, 0], { axis: "y", r2: 0.105, segs: 18 }),
    cyl("poly", 0.036, 0.016, [0, 0.046, 0], { axis: "y", segs: 12 }),
    torus("poly", 0.08, 0.006, [0, 0.04, 0], [Math.PI / 2, 0, 0]),
  ],
  // ---- khí tài lớp lính
  // Bơm tiêm Adrenaline: ống trong suốt có thuốc đỏ, pít-tông, kim, nắp cam (cầm dọc trục y).
  syringe: () => [
    cyl("lens", 0.012, 0.11, [0, 0.06, 0], { axis: "y", segs: 12 }),
    cyl("red", 0.009, 0.07, [0, 0.045, 0], { axis: "y", segs: 10 }),
    cyl("poly", 0.004, 0.06, [0, 0.14, 0], { axis: "y", segs: 6 }),
    cyl("poly", 0.014, 0.006, [0, 0.172, 0], { axis: "y", segs: 12 }),
    box("poly", 0.04, 0.006, 0.012, [0, 0.117, 0]),
    cyl("steel", 0.0015, 0.03, [0, -0.01, 0], { axis: "y", segs: 4 }),
    cyl("red", 0.006, 0.016, [0, 0.003, 0], { axis: "y", segs: 8 }),
  ],
  // Ống nhòm: hai ống bọc cao su ô liu, cầu nối, núm chỉnh tiêu cự, kính vật trước (+z).
  binoculars: () => [
    cyl("olive", 0.026, 0.12, [0.034, 0, 0], { segs: 14 }),
    cyl("olive", 0.026, 0.12, [-0.034, 0, 0], { segs: 14 }),
    cyl("poly", 0.029, 0.03, [0.034, 0, 0.05], { segs: 14 }),
    cyl("poly", 0.029, 0.03, [-0.034, 0, 0.05], { segs: 14 }),
    cyl("lens", 0.022, 0.004, [0.034, 0, 0.066], { segs: 14 }),
    cyl("lens", 0.022, 0.004, [-0.034, 0, 0.066], { segs: 14 }),
    cyl("poly", 0.018, 0.02, [0.034, 0, -0.068], { segs: 12 }),
    cyl("poly", 0.018, 0.02, [-0.034, 0, -0.068], { segs: 12 }),
    box("poly", 0.04, 0.016, 0.07, [0, 0.008, -0.01]),
    cyl("metal", 0.009, 0.024, [0, 0.022, -0.02], { axis: "x", segs: 10 }),
  ],
  // Hộp tiếp đạn dã chiến: thùng gỗ sơn ô liu, đai sắt, sọc vàng, quai xách hai bên, vài hộp đạn trên nắp.
  ammobox: () => [
    box("ammobox", 0.5, 0.3, 0.34, [0, 0.15, 0]),
    box("metal", 0.51, 0.025, 0.35, [0, 0.03, 0]),
    box("metal", 0.51, 0.025, 0.35, [0, 0.27, 0]),
    box("brass", 0.18, 0.05, 0.352, [0, 0.16, 0]),
    box("poly", 0.02, 0.03, 0.12, [0.26, 0.2, 0]),
    box("poly", 0.02, 0.03, 0.12, [-0.26, 0.2, 0]),
    box("ammo:556", 0.16, 0.08, 0.1, [-0.1, 0.34, 0.06]),
    box("ammo:762", 0.16, 0.08, 0.1, [0.1, 0.34, -0.05], [0, 0.3, 0]),
  ],
  // Bao cát gấp gọn cầm tay (lúc chưa dựng).
  sandbag: () => [sph("tan", 0.11, [0, 0.06, 0], [1.3, 0.55, 1]), box("strap", 0.03, 0.012, 0.2, [0, 0.12, 0])],
  // Mỏ lết: cán thép dẹt, đầu hàm có vít chỉnh, chuôi bọc cao su đỏ (cán theo trục y).
  repair: () => [
    box("steel", 0.022, 0.24, 0.01, [0, 0.06, 0]),
    box("steel", 0.06, 0.04, 0.014, [0, 0.2, 0]),
    box("steel", 0.016, 0.034, 0.014, [0.022, 0.235, 0]),
    box("steel", 0.016, 0.03, 0.014, [-0.018, 0.232, 0]),
    cyl("metal", 0.008, 0.026, [0, 0.19, 0], { axis: "x", segs: 8 }),
    box("red", 0.028, 0.1, 0.016, [0, -0.02, 0]),
  ],
  // Mìn chống tăng: đĩa to dày ô liu, nắp nén giữa, sọc vàng quanh thân, quai xách.
  atmine: () => [
    cyl("olive", 0.16, 0.08, [0, 0.04, 0], { axis: "y", r2: 0.165, segs: 20 }),
    cyl("brass", 0.161, 0.014, [0, 0.05, 0], { axis: "y", segs: 20 }),
    cyl("poly", 0.06, 0.02, [0, 0.088, 0], { axis: "y", segs: 14 }),
    torus("poly", 0.12, 0.007, [0, 0.081, 0], [Math.PI / 2, 0, 0]),
    box("strap", 0.012, 0.03, 0.08, [0.165, 0.05, 0]),
  ],
  // Băng gạc: cuộn vải trắng nằm nghiêng, một đoạn duỗi ra.
  bandage: () => [cyl("white", 0.035, 0.07, [0, 0.035, 0], { axis: "x", segs: 14 }), box("white", 0.06, 0.004, 0.09, [0, 0.002, 0.07])],
  // Hộp cứu thương: hộp trắng, chữ thập đỏ, quai xách.
  medkit: () => [
    box("white", 0.26, 0.12, 0.18, [0, 0.06, 0]),
    box("red", 0.26, 0.03, 0.182, [0, 0.06, 0]),
    box("red", 0.1, 0.004, 0.03, [0, 0.122, 0]),
    box("red", 0.03, 0.004, 0.1, [0, 0.122, 0]),
    box("poly", 0.1, 0.02, 0.014, [0, 0.135, -0.07]),
  ],
  // Tiền: ba xấp giấy bạc buộc đai.
  money: () => [
    box("cash", 0.156, 0.03, 0.066, [0, 0.015, 0]),
    box("cash", 0.156, 0.03, 0.066, [0.02, 0.045, 0.01], [0, 0.25, 0]),
    box("cash", 0.156, 0.03, 0.066, [-0.03, 0.015, 0.075], [0, -0.2, 0]),
    box("band", 0.022, 0.032, 0.068, [0, 0.015, 0]),
    box("band", 0.022, 0.032, 0.068, [0.02, 0.045, 0.01], [0, 0.25, 0]),
    box("band", 0.022, 0.032, 0.068, [-0.03, 0.015, 0.075], [0, -0.2, 0]),
  ],
};

/** Hộp đạn: hộp ô liu có dải màu theo cỡ đạn, vài viên nằm trên nắp. */
function ammoParts(ammo: string): Part[] {
  const k = `ammo:${ammo}` in MATS ? `ammo:${ammo}` : "ammo:556";
  const shell = ammo === "12g";
  const parts: Part[] = [box("ammobox", 0.2, 0.11, 0.12, [0, 0.055, 0]), box(k, 0.202, 0.035, 0.122, [0, 0.065, 0]), box("poly", 0.08, 0.012, 0.02, [0, 0.116, 0])];
  for (let i = 0; i < 3; i++) {
    const x = -0.05 + i * 0.05;
    if (shell) parts.push(cyl(k, 0.01, 0.06, [x, 0.12, 0.03], { axis: "x", segs: 8 }));
    else parts.push(cyl("brass", 0.006, 0.05, [x, 0.117, 0.035], { segs: 6, r2: 0.006 }), sph("brass", 0.006, [x, 0.117, 0.06], [1, 1, 1.6], undefined, [6, 4]));
  }
  return parts;
}

/** Món đồ nằm dưới đất: id súng, "ammo:<id>", "armor:<cấp>", "helmet:<cấp>", ném, hồi máu, "money:<n>". */
export function LootModel({ id }: { id: string }) {
  if (id in GUNS) {
    const g = GUNS[id]!;
    const mid = (g.muzzle[2] - g.stock) / 2;
    // Súng nằm nghiêng (mặt trái lên trời), dịch cho giữa khẩu súng ở gốc.
    return (
      <group position-y={0.035} rotation-z={Math.PI / 2}>
        <group position-z={-mid}>
          <GunModel weaponId={id} />
        </group>
      </group>
    );
  }
  const [kind, arg = ""] = id.split(":");
  if (kind === "sight") return <SightModel id={arg} />;
  if (kind === "att") return <LooseAttachment id={arg} />;
  if (kind === "ammo") return <Parts list={gearParts(id, () => ammoParts(arg))} />;
  if (kind === "armor") {
    // Áo giáp nằm sấp gập dẹt trên đất (mặt trước có tấm chắn, túi đạn quay lên).
    return (
      <group position-y={0.075} rotation-x={-Math.PI / 2}>
        <group position-y={-0.27} scale={[1, 1, 0.45]}>
          <VestModel level={Number(arg) || 1} />
        </group>
      </group>
    );
  }
  if (kind === "helmet") {
    return (
      <group position-y={-0.05}>
        <HelmetModel level={Number(arg) || 1} />
      </group>
    );
  }
  if (id === "jugg") {
    // Bộ giáp Juggernaut (thùng chi viện): áo giáp nặng nhất nằm sấp, mũ nặng đặt bên cạnh.
    return (
      <group scale={1.25}>
        <group position-y={0.075} rotation-x={-Math.PI / 2}>
          <group position-y={-0.27} scale={[1, 1, 0.55]}>
            <VestModel level={3} />
          </group>
        </group>
        <group position={[0.42, -0.05, 0]}>
          <HelmetModel level={3} />
        </group>
      </group>
    );
  }
  const make = LOOT[kind ?? ""];
  if (!make) return <Parts list={gearParts("ammo:556", () => ammoParts("556"))} />;
  return <Parts list={gearParts(kind!, make)} />;
}

/** Đồ ném cầm trên tay ("frag" | "smoke" | "flash" | "mine"): cùng hình với bản dưới đất, dời cho tâm ở gốc. */
export function ThrowableModel({ id, view = false }: { id: string; view?: boolean }) {
  const make = LOOT[id];
  if (!make) return null;
  const list = gearParts(id, make);
  const c = listCenter(list) ?? [0, 0, 0];
  return (
    <group position={[-c[0], -c[1], -c[2]]}>
      <Parts list={list} view={view} />
    </group>
  );
}

/**
 * Dao găm: gốc ở giữa cán (chỗ tay nắm), lưỡi theo +z, sống dao phía trên (+y), lưỡi sắc phía dưới.
 * Lưỡi thép dài chừng 0.17 m có dải vát sáng dọc cạnh và sống sẫm, chắn tay, cán đen có khía dài 0.12 m, chuôi.
 */
function knifeParts(): Part[] {
  const out: Part[] = [
    // Lưỡi: thân phẳng, mũi vát lên phía sống, rãnh máu, dải vát cạnh, sống dao sẫm.
    box("steel", 0.004, 0.026, 0.14, [0, 0.0, 0.138]),
    box("steel", 0.004, 0.017, 0.042, [0, 0.002, 0.219], [-0.3, 0, 0]),
    box("metal", 0.0044, 0.004, 0.085, [0, 0.004, 0.12]),
    box("edge", 0.0046, 0.006, 0.14, [0, -0.011, 0.138]),
    box("edge", 0.0046, 0.005, 0.04, [0, -0.0035, 0.216], [-0.3, 0, 0]),
    box("metal", 0.0052, 0.004, 0.14, [0, 0.0125, 0.138]),
    box("metal", 0.0052, 0.004, 0.03, [0, 0.0135, 0.222], [0.12, 0, 0]),
    // Chắn tay.
    box("metal", 0.014, 0.052, 0.008, [0, -0.002, 0.064]),
    // Cán: lõi đen và các gờ nhám.
    box("kgrip", 0.02, 0.028, 0.12, [0, 0, 0]),
    // Chuôi.
    box("metal", 0.024, 0.032, 0.012, [0, 0, -0.066]),
    sph("steel", 0.006, [0, 0, -0.074], [1, 1, 0.6], undefined, [8, 6]),
  ];
  for (let z = -0.05; z <= 0.05; z += 0.0125) out.push(box("kgrip", 0.023, 0.031, 0.004, [0, 0, z]));
  return out;
}

/** Dao cận chiến (gốc ở cán, lưỡi theo +z). */
export function KnifeModel({ view = false, opacity = 1 }: { view?: boolean; opacity?: number }) {
  return <Parts list={gearParts("knife", knifeParts)} opacity={opacity} view={view} />;
}

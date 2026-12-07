import { useEffect, useLayoutEffect, useMemo, useRef, useState, type Ref } from "react";
import { useFrame } from "@react-three/fiber";
import { BufferAttribute, BufferGeometry, Color, DoubleSide, Euler, Matrix4, MeshStandardMaterial, Quaternion, Vector3, type Group, type Object3D } from "three";
import { hitStopScale } from "./battle/runtime.ts";
import { ItemModel, LONG_ITEMS } from "./ItemModel.tsx";
import { Part } from "./gpu/parts.tsx";
import { GunModel, HelmetModel, KnifeModel, ThrowableModel, VestModel, aimLineHeight, stockLength, supportOffset } from "./GunModel.tsx";
import { camoTexture, fabricTexture, type FabricKind } from "./camo.ts";
import { mulberry32 } from "./nature.ts";
import { detailed, type DetailKind } from "./textures.ts";
import { armband, bedroll, belt, body as bodyShapes, chestRig, pack, rucksack, top } from "./character/shapes.ts";
import { beardGeometry, face, hairGeometry } from "./character/head.ts";
import { looks } from "./character/looks.ts";
import { withRim } from "./character/rim.ts";
import { withRelief } from "./character/relief.ts";
import { BeltDangles, GunSling, HeadRig, TorsoDangles } from "./character/accessories.tsx";
import { LEAN_HEAD, LEAN_HIP, LEAN_TORSO, ankleAt, approach, jumpCurve, landCurve, landImpact, smooth01, solveLeg, type GroundProbe } from "./character/locomotion.ts";
import { kickDust, scrapeSparks } from "./character/motionFx.ts";
import * as RAG from "./character/ragdoll.ts";
import { attachSkin, restPivots, useSoldierTemplate } from "./character/skin.tsx";
import { FOOT_TOE, contactLen, duty, foldAngle, footPath, idleNoise, liftHeight, moveAngle, phaseRate, runBlend, springStep, turnState, updateTurn, weightShift, type FootPath, type GaitMode } from "./character/gait.ts";

export interface Motion {
  moving: boolean;
  running?: boolean;
  sitting?: boolean;
  /** Đang trượt (chạy rồi bấm ngồi). */
  sliding?: boolean;
  swimming?: boolean;
  /** Đang leo cây (id cây hoặc true). */
  climbing?: boolean | string;
  /** Động tác vừa làm (swing, chop, throw, shoot, stab, eat) và bộ đếm để diễn đúng một lần. */
  act?: string;
  actN?: number;
  /** Còn choáng / chóng mặt bao nhiêu giây. */
  stun?: number;
  dizzy?: number;
  /** Ngồi xổm (Battleground): hạ người, đi khom. */
  crouching?: boolean;
  /** Nằm sấp (Battleground): cả người áp xuống đất, bò; súng tì vai ngắm về trước. */
  prone?: boolean;
  /** Đang ngắm: giương súng lên vai. */
  aiming?: boolean;
  /** Góc ngẩng nhìn (radian, dương là nhìn lên). */
  aimPitch?: number;
  /** Bộ đếm phát bắn: mỗi lần tăng thì súng giật một cái. */
  firing?: number;
  /** Nòng súng sát vật cản (0–1): dựng súng lên (súng lục thì chĩa xuống) cho khỏi xuyên tường. */
  wall?: number;
  /** Đang thay đạn: tiến trình 0–1 (không thay thì bỏ trống). */
  reload?: number;
  /** Vừa rút món mới: 1 là đang ở dưới, về 0 là đã cầm chắc. */
  swap?: number;
  /** Đang rút chốt lựu đạn (tay vung ra sau chờ ném). */
  cook?: boolean;
  /** Tốc độ ngang thật (m/s): có thì nhịp bước khớp tốc độ (không lướt), không thì theo cờ đi / chạy. */
  speed?: number;
  /** Nghiêng người (Q/E, Battleground): −1 trái … 1 phải; hông đứng yên, thân trên ngả sang bên. */
  lean?: number;
  /** Đang ở trên không (nhảy, rơi) và vận tốc đứng (m/s, dương là lên): co chân giữ thăng bằng, đáp đất nhún theo tốc độ rơi. */
  airborne?: boolean;
  vy?: number;
  /** Bộ đếm cú nhảy: mỗi lần tăng thì diễn nhún lấy đà rồi bật người duỗi thẳng. */
  jumps?: number;
  /** Đang lao người nằm sấp (dolphin dive): bay ra trước rồi trượt khuỷu tay trên đất. */
  diving?: boolean;
  /** Máu hiện có: tụt xuống thì giật người một cái (trúng đạn). */
  hp?: number;
  /** Đã chết: ngã xuống theo hình nộm verlet (character/ragdoll.ts), nằm lại trên đất. */
  dead?: boolean;
}

// Nghiêng người (LEAN_HIP, LEAN_TORSO, LEAN_HEAD): xem character/locomotion.ts, có kiểm thử khớp hộp trúng đạn server.

/** Mỗi động tác kéo dài bao lâu (giây). */
const ACT_SECONDS: Record<string, number> = { swing: 0.32, chop: 0.42, throw: 0.4, shoot: 0.35, stab: 0.3, eat: 0.9 };

// ---------------------------------------------------------------------------- tỉ lệ cơ thể (người cao ~1,78 m)

/** Khớp hông, dài đùi, dài cẳng chân (mắt cá ở y ≈ 0.09). */
const HIP_Y = 0.93;
const HIP_X = 0.095;
const THIGH = 0.43;
const SHIN = 0.41;
/** Eo: gốc xoay của nửa thân trên. Vai, dài cánh tay trên, cẳng tay (tính từ eo). */
const WAIST_Y = 1.0;
const SHOULDER_Y = 0.44;
const SHOULDER_X = 0.195;
const UPPER = 0.29;
const FORE = 0.26;
/** Gốc đầu (đỉnh cổ) tính từ eo. */
const NECK_Y = 0.55;

/** Ngồi bệt: hông hạ xuống chừng này, chân duỗi ra trước. */
const SIT_DROP = 0.74;
/** Ngồi xổm: hông hạ chừng này. */
const CROUCH_DROP = 0.45;
/** Nằm sấp: thân ngả về trước gần nằm ngang (còn hơi chống khuỷu), dời ra sau cho hông nằm đúng chỗ đứng. */
const _camDir = new Vector3();
const PRONE_TILT = 1.42;
const PRONE_BACK = 0.93;
const PRONE_LIFT = 0.12;
/** Trượt kiểu bóng chày: hông hạ chừng này, thân ngả ra sau chừng này (radian). */
const SLIDE_DROP = 0.54;
const SLIDE_BACK = 0.5;
/** Nghiêng vào tâm cua khi chạy nước rút: rad nghiêng cho mỗi rad/giây quay, tối đa chừng này (≈ 11°). */
const BANK_PER_TURN = 0.09;
const BANK_MAX = 0.19;
/** Ở gần hơn chừng này (m) mới đặt chân bám địa hình, tung bụi. */
const IK_RANGE = 26;
/** Điểm xoay của rig ở tư thế gốc (khung nhân vật): xương của lính có xương (character/skin.tsx) bám theo. */
const PIVOTS = restPivots({ HIP_X, HIP_Y, THIGH, SHIN, WAIST_Y, SHOULDER_X, SHOULDER_Y, UPPER, FORE, NECK_Y });
const FX_RANGE = 40;

// ---------------------------------------------------------------------------- vật liệu dùng chung

const mats = new Map<string, MeshStandardMaterial>();

/**
 * Vật liệu theo màu, loại vân, độ trong (tạo một lần, mọi nhân vật dùng chung). `tweak` chỉnh thêm lúc tạo (ánh ấm
 * của da, độ kim loại...), phải kèm `tag` để khoá cache khác đi.
 */
function mat(color: string, detail: DetailKind | "none", opacity: number, rough = 0.85, tag = "", tweak?: (m: MeshStandardMaterial) => void): MeshStandardMaterial {
  const key = `${color}|${detail}|${opacity}|${rough}|${tag}`;
  let m = mats.get(key);
  if (!m) {
    m = withRim(new MeshStandardMaterial({ color, roughness: rough, transparent: opacity < 1, opacity }));
    // Da mặt nhỏ: vân da nhẹ thôi kẻo loang lổ như râu.
    if (detail === "none") m.userData.detail = "none";
    else detailed(m, detail, detail === "skin" ? 0.25 : undefined);
    m.userData.detailSpace = "object";
    tweak?.(m);
    mats.set(key, m);
  }
  return m;
}

/**
 * Da người: nhám vừa (không bóng nhựa), thêm chút ánh đỏ ấm tự phát rất nhẹ như ánh sáng thấm dưới da (vùng tối
 * không xám xịt). Giữ ánh này thật yếu để trình phủ vân không coi là vật phát sáng.
 */
function skinMat(tone: string, opacity: number): MeshStandardMaterial {
  return mat(tone, "skin", opacity, 0.6, "skin", (m) => {
    m.emissive.set(tone).multiply(new Color(0.16, 0.05, 0.035)).multiplyScalar(0.55);
  });
}

/** Vải rằn ri (có ảnh vân nên trình phủ vân bỏ qua). `tint` làm quần tối hơn áo một chút. */
function camoMat(outfit: string, tint: string, opacity: number): MeshStandardMaterial {
  const key = `camo|${outfit}|${tint}|${opacity}`;
  let m = mats.get(key);
  if (!m) {
    m = withRelief(withRim(new MeshStandardMaterial({ color: tint, map: camoTexture(outfit), roughness: 0.92, transparent: opacity < 1, opacity }), outfit === "ghillie" ? 0.3 : 1), "wrinkle");
    mats.set(key, m);
  }
  return m;
}

/** Vải trơn / da thuộc có thớ (ảnh sợi dệt gần trắng nhân với màu). */
function fabricMat(kind: FabricKind, color: string, opacity: number, rough = 0.9): MeshStandardMaterial {
  const key = `fabric|${kind}|${color}|${opacity}|${rough}`;
  let m = mats.get(key);
  if (!m) {
    m = withRim(new MeshStandardMaterial({ color, map: fabricTexture(kind), roughness: rough, transparent: opacity < 1, opacity }));
    // Vải (không phải da thuộc): nếp nhăn tự nhiên.
    if (kind !== "leather") withRelief(m, "wrinkle", 0.8);
    mats.set(key, m);
  }
  return m;
}

/** Sợi ghillie: màu theo đỉnh, hai mặt. */
function strandMat(opacity: number): MeshStandardMaterial {
  const key = `strand|${opacity}`;
  let m = mats.get(key);
  if (!m) {
    m = new MeshStandardMaterial({ vertexColors: true, side: DoubleSide, roughness: 1, transparent: opacity < 1, opacity });
    m.userData.detail = "none";
    mats.set(key, m);
  }
  return m;
}

/** Màu đồ đeo (thắt lưng, đai ngực, balo) hợp với từng bộ rằn ri. */
const GEAR: Record<string, string> = {
  woodland: "#4b4d36",
  desert: "#8a7658",
  urban: "#2e3032",
  digital: "#5b5c42",
  snow: "#c9cdcc",
  ghillie: "#3f4430",
};

// ---------------------------------------------------------------------------- ghillie

const GHILLIE_COLORS = ["#4b5a2c", "#5f6b36", "#3a4424", "#6f6440", "#7f7448", "#2f3a1f", "#56502e"];

/**
 * Chùm sợi ghillie mọc trên một mặt bầu dục (tâm c, bán trục r), chỉ ở vùng thoả `keep`. Mỗi sợi là dải lá
 * ba đốt rũ xuống theo trọng lực, pháp tuyến lấy theo mặt thân nên cả khối sáng tối mềm như một bụi cỏ.
 */
function strands(seed: number, count: number, c: [number, number, number], r: [number, number, number], keep: (n: Vector3) => boolean, len: [number, number]): BufferGeometry {
  const rand = mulberry32(seed);
  const pos: number[] = [];
  const nor: number[] = [];
  const col: number[] = [];
  const idx: number[] = [];
  const n = new Vector3();
  const p = new Vector3();
  const d = new Vector3();
  const w = new Vector3();
  const color = new Color();
  const WIDTH = [0.35, 1, 0.75, 0.15];
  let made = 0;
  for (let tries = 0; made < count && tries < count * 30; tries++) {
    // Điểm ngẫu nhiên trên mặt cầu rồi kéo giãn thành bầu dục.
    n.set(rand() * 2 - 1, rand() * 2 - 1, rand() * 2 - 1);
    if (n.lengthSq() > 1 || n.lengthSq() < 0.01) continue;
    n.normalize();
    if (!keep(n)) continue;
    made++;
    p.set(c[0] + n.x * r[0], c[1] + n.y * r[1], c[2] + n.z * r[2]);
    const normal = new Vector3(n.x / r[0], n.y / r[1], n.z / r[2]).normalize();
    d.copy(normal).multiplyScalar(0.6).add(new Vector3((rand() - 0.5) * 0.6, -0.65, (rand() - 0.5) * 0.6)).normalize();
    w.set(rand() - 0.5, rand() - 0.5, rand() - 0.5).cross(d).normalize();
    const L = len[0] + rand() * (len[1] - len[0]);
    const width = 0.025 + rand() * 0.03;
    color.set(GHILLIE_COLORS[Math.floor(rand() * GHILLIE_COLORS.length)]!).multiplyScalar(0.8 + rand() * 0.4);
    const base = pos.length / 3;
    const q = p.clone();
    for (let i = 0; i < 4; i++) {
      if (i > 0) {
        d.add(new Vector3((rand() - 0.5) * 0.5, -0.55, (rand() - 0.5) * 0.5)).normalize();
        q.addScaledVector(d, L / 3);
      }
      const hw = (width * WIDTH[i]!) / 2;
      pos.push(q.x - w.x * hw, q.y - w.y * hw, q.z - w.z * hw, q.x + w.x * hw, q.y + w.y * hw, q.z + w.z * hw);
      for (let k = 0; k < 2; k++) {
        nor.push(normal.x, normal.y, normal.z);
        // Gốc sợi tối hơn ngọn (khuất trong đám).
        const shade = 0.65 + i * 0.12;
        col.push(color.r * shade, color.g * shade, color.b * shade);
      }
      if (i > 0) {
        const a = base + (i - 1) * 2;
        idx.push(a, a + 1, a + 2, a + 1, a + 3, a + 2);
      }
    }
  }
  const g = new BufferGeometry();
  g.setAttribute("position", new BufferAttribute(new Float32Array(pos), 3));
  g.setAttribute("normal", new BufferAttribute(new Float32Array(nor), 3));
  g.setAttribute("color", new BufferAttribute(new Float32Array(col), 3));
  g.setIndex(idx);
  g.computeBoundingSphere();
  g.userData.smooth = true;
  return g;
}

let ghillieCache: { torso: BufferGeometry; head: BufferGeometry; thigh: BufferGeometry; arm: BufferGeometry } | null = null;
function ghillie() {
  return (ghillieCache ??= {
    // Vai, lưng, ngực trên (toạ độ eo). Phía trước bụng thưa hơn để còn cầm súng.
    torso: strands(11, 260, [0, 0.27, -0.005], [0.2, 0.3, 0.15], (n) => n.y > -0.55 && (n.z < 0.35 || n.y > 0.45), [0.12, 0.3]),
    // Mũ trùm: đỉnh, sau gáy, hai bên; chừa mặt.
    head: strands(12, 80, [0, 0.11, -0.01], [0.11, 0.125, 0.12], (n) => n.y > -0.2 && !(n.z > 0.4 && n.y < 0.55), [0.08, 0.2]),
    thigh: strands(13, 45, [0, -0.18, 0], [0.095, 0.2, 0.09], (n) => n.y > -0.6, [0.1, 0.22]),
    arm: strands(14, 28, [0, -0.1, 0], [0.058, 0.13, 0.058], (n) => n.y > -0.5, [0.08, 0.18]),
  });
}

// ---------------------------------------------------------------------------- IK hai khúc cho tay cầm súng

const _dir = new Vector3();
const _bend = new Vector3();
const _elbow = new Vector3();
const _fore = new Vector3();
const _x = new Vector3();
const _y = new Vector3();
const _z = new Vector3();
const _basis = new Matrix4();
const _t = new Vector3();

/**
 * Đặt cánh tay trên và cẳng tay sao cho cổ tay chạm `target` (toạ độ thân trên), khuỷu hướng về phía `pole`.
 * Cánh tay trên xoay theo cơ sở dựng từ hướng khuỷu, cẳng tay chỉ gập quanh trục x của nó.
 */
function solveArm(upper: Group, fore: Group, shoulder: Vector3, target: Vector3, pole: Vector3) {
  _dir.subVectors(target, shoulder);
  const dist = Math.min(Math.max(_dir.length(), 0.08), UPPER + FORE - 0.004);
  _dir.normalize();
  const cosA = (UPPER * UPPER + dist * dist - FORE * FORE) / (2 * UPPER * dist);
  const A = Math.acos(Math.min(1, Math.max(-1, cosA)));
  _bend.copy(pole).addScaledVector(_dir, -pole.dot(_dir));
  if (_bend.lengthSq() < 1e-6) _bend.set(0, -1, 0).addScaledVector(_dir, _dir.y);
  _bend.normalize();
  _elbow.copy(_dir).multiplyScalar(Math.cos(A)).addScaledVector(_bend, Math.sin(A));
  // Hướng cẳng tay: từ khuỷu tới cổ tay.
  _fore.copy(_dir).multiplyScalar(dist).addScaledVector(_elbow, -UPPER).normalize();
  _y.copy(_elbow).negate();
  _z.copy(_fore).addScaledVector(_y, -_fore.dot(_y));
  if (_z.lengthSq() < 1e-6) _z.set(0, 0, 1);
  _z.normalize();
  _x.crossVectors(_y, _z);
  upper.quaternion.setFromRotationMatrix(_basis.makeBasis(_x, _y, _z));
  const cosB = (UPPER * UPPER + FORE * FORE - dist * dist) / (2 * UPPER * FORE);
  fore.rotation.set(-(Math.PI - Math.acos(Math.min(1, Math.max(-1, cosB)))), 0, 0);
}

const _gunPos = new Vector3();
const _gunQ = new Quaternion();
const _qA = new Quaternion();
const _eul = new Euler();
const _inv = new Matrix4();
const _anchor = new Vector3();
const _eye = new Vector3();
const _off = new Vector3();
const _grip = new Vector3();
const _support = new Vector3();
const _shR = new Vector3(-SHOULDER_X, SHOULDER_Y, 0);
const _shL = new Vector3(SHOULDER_X, SHOULDER_Y, 0);
const _poleR = new Vector3();
const _poleL = new Vector3();
const X_AXIS = new Vector3(1, 0, 0);
const Z_AXIS = new Vector3(0, 0, 1);
const Y_AXIS = new Vector3(0, 1, 0);

const lerp = (a: number, b: number, k: number) => a + (b - a) * k;
const clamp = (v: number, lo: number, hi: number) => Math.min(hi, Math.max(lo, v));
/** Kết quả tạo dáng một chân (dùng lại, không cấp phát mỗi khung hình). */
const _pose = { thigh: 0, knee: 0, foot: 0, twist: 0, splay: 0 };
const _ank = { z: 0, y: 0 };
const _legIk = { thigh: 0, knee: 0 };
const _nC = new Vector3();
const _nL = new Vector3();
const _nR = new Vector3();
const LEGS = [1, -1] as const;
/** Cổ chân khi đứng thẳng (m trên mặt đất), dài cả chân. */
const ANKLE_Y = HIP_Y - THIGH - SHIN;
const LEG = THIGH + SHIN;
/** Quỹ đạo bàn chân theo nhịp và đích cổ chân từng bên (khung hông): dùng lại, không cấp phát mỗi khung hình. */
const _fp: FootPath = { z: 0, lift: 0, toe: 0, stance: false, k: 0 };
const newFoot = () => ({ x: 0, z: 0, lift: 0, toe: 0, thigh: 0, knee: 0, foot: 0, splay: 0 });
const _ftL = newFoot();
const _ftR = newFoot();
const _turn = { offset: 0, step: 0 };

// ---------------------------------------------------------------------------- ngã khi chết: dựng dáng từ hình nộm

/** Các nhóm khớp của một nhân vật (để đọc điểm lúc chết và dựng dáng nằm từ hình nộm). */
interface Rig {
  body: Group;
  hips: Group;
  torso: Group;
  head: Group;
  legs: [Group, Group, Group][];
  arms: [Group, Group, Group][];
}

const _pts = new Float64Array(RAG.POINTS * 3);
const _rp = new Vector3();
const _ra = new Vector3();
const _rb = new Vector3();
const _rc = new Vector3();
const _rW = new Matrix4();
const _rWi = new Matrix4();
const _rL = new Matrix4();
const _rS = new Vector3();
const _gn = new Vector3();

function readPoint(o: Group, x: number, y: number, z: number, i: number) {
  o.localToWorld(_rp.set(x, y, z));
  _pts[i * 3] = _rp.x;
  _pts[i * 3 + 1] = _rp.y;
  _pts[i * 3 + 2] = _rp.z;
}

/** Mặt đất dưới (x, z): dò được thì theo dốc, không thì mặt phẳng ngang ở độ cao `y`. */
function groundAt(ground: GroundProbe | undefined, x: number, y: number, z: number, out: RAG.Ragdoll["ground"]) {
  const h = ground ? ground(x, y + 0.5, z, _gn) : NaN;
  if (Number.isFinite(h) && Math.abs(h - y) < 2.5) Object.assign(out, { x, y: h, z, nx: _gn.x, ny: _gn.y, nz: _gn.z });
  else Object.assign(out, { x, y, z, nx: 0, ny: 1, nz: 0 });
}

/** Dựng hình nộm từ dáng đang có (điểm thế giới lúc chết), đẩy ngã: gối khuỵu tới, thân đổ ra sau lệch sang bên. */
function startRagdoll(rig: Rig, root: Object3D, vx: number, vz: number, ground: GroundProbe | undefined, instant: boolean): RAG.Ragdoll {
  // Nhân vật vừa dựng chưa vẽ lần nào thì ma trận thế giới còn trống: tính lại trước khi đọc điểm.
  root.updateWorldMatrix(true, true);
  readPoint(rig.head, 0, 0.1, 0, RAG.HEAD);
  readPoint(rig.head, 0, 0, 0, RAG.NECK);
  readPoint(rig.hips, 0, HIP_Y, 0, RAG.PELVIS);
  rig.legs.forEach(([leg, shin, foot], k) => {
    readPoint(leg, 0, 0, 0, k === 0 ? RAG.HIP_L : RAG.HIP_R);
    readPoint(shin, 0, 0, 0, k === 0 ? RAG.KNEE_L : RAG.KNEE_R);
    readPoint(foot, 0, 0, 0, k === 0 ? RAG.FOOT_L : RAG.FOOT_R);
  });
  rig.arms.forEach(([arm, , hand], k) => {
    readPoint(arm, 0, 0, 0, k === 0 ? RAG.SH_L : RAG.SH_R);
    readPoint(hand, 0, 0, 0, k === 0 ? RAG.HAND_L : RAG.HAND_R);
  });
  const rm = root.matrixWorld.elements;
  const g = { x: 0, y: 0, z: 0, nx: 0, ny: 1, nz: 0 };
  groundAt(ground, _pts[RAG.PELVIS * 3]!, rm[13]!, _pts[RAG.PELVIS * 3 + 2]!, g);
  const r = RAG.makeRagdoll(_pts, vx, 0, vz, { thigh: THIGH, shin: SHIN, arm: UPPER + FORE }, g);
  // Hướng mặt, bên trái của gốc trên thế giới.
  const fx = rm[8]!;
  const fz = rm[10]!;
  const back = 0.8 + Math.random() * 1.2;
  const side = (Math.random() - 0.5) * 1.6;
  const dt = 1 / 60;
  const push = (i: number, k: number) => {
    r.q[i * 3] = r.q[i * 3]! - (-fx * back + fz * side) * k * dt;
    r.q[i * 3 + 2] = r.q[i * 3 + 2]! - (-fz * back - fx * side) * k * dt;
  };
  for (const i of [RAG.HEAD, RAG.NECK, RAG.SH_L, RAG.SH_R]) push(i, 1);
  for (const i of [RAG.KNEE_L, RAG.KNEE_R]) push(i, -0.7);
  if (instant || !RAG.acquireSim(r)) RAG.settleRagdoll(r);
  return r;
}

/** Dựng dáng nhân vật từ hình nộm: thân theo khung hông–cổ, chân giải theo gối, tay theo bàn tay. */
function poseRagdoll(r: RAG.Ragdoll, rig: Rig, root: Object3D) {
  const p = r.p;
  const at = (v: Vector3, i: number) => v.set(p[i * 3]!, p[i * 3 + 1]!, p[i * 3 + 2]!);
  // Khung thân: trục lên từ hông tới cổ, trục trái từ khớp hông phải sang trái, trục trước = trái × lên.
  const up = at(_ra, RAG.NECK).sub(at(_rp, RAG.PELVIS)).normalize();
  const left = at(_rb, RAG.HIP_L).sub(at(_rc, RAG.HIP_R));
  left.addScaledVector(up, -left.dot(up)).normalize();
  const fwd = _rc.crossVectors(left, up);
  _rW.makeBasis(left, up, fwd);
  at(_rp, RAG.PELVIS).addScaledVector(up, -HIP_Y);
  _rW.setPosition(_rp);
  _rL.copy(root.matrixWorld).invert().multiply(_rW);
  _rL.decompose(rig.body.position, rig.body.quaternion, _rS);
  _rWi.copy(_rW).invert();
  const local = (v: Vector3, i: number) => at(v, i).applyMatrix4(_rWi);
  rig.hips.rotation.set(0, 0, 0);
  rig.torso.rotation.set(0, 0, 0);
  rig.torso.position.set(0, WAIST_Y, 0);
  // Đầu ngả theo điểm đầu so với cổ.
  local(_ra, RAG.HEAD).sub(local(_rb, RAG.NECK));
  rig.head.rotation.set(Math.atan2(_ra.z, _ra.y), 0, Math.atan2(-_ra.x, _ra.y));
  rig.legs.forEach(([leg, shin, foot], k) => {
    const side = k === 0 ? 1 : -1;
    const knee = local(_ra, k === 0 ? RAG.KNEE_L : RAG.KNEE_R);
    const ankle = local(_rb, k === 0 ? RAG.FOOT_L : RAG.FOOT_R).sub(knee);
    const d1 = knee.sub(_rp.set(side * HIP_X, HIP_Y, 0)).normalize();
    ankle.normalize();
    // Gối gập ra sau: trục −z của đùi chĩa về phía cẳng chân lệch khỏi đường đùi.
    _z.copy(ankle).addScaledVector(d1, -ankle.dot(d1));
    if (_z.lengthSq() < 1e-6) _z.set(0, 0, 1).addScaledVector(d1, -d1.z);
    _z.normalize().negate();
    _y.copy(d1).negate();
    _x.crossVectors(_y, _z);
    leg.quaternion.setFromRotationMatrix(_basis.makeBasis(_x, _y, _z));
    shin.rotation.set(Math.acos(clamp(d1.dot(ankle), -1, 1)), 0, 0);
    foot.rotation.set(0.35, 0, 0);
  });
  rig.arms.forEach(([arm, fore, hand], k) => {
    const hip = local(_ra, k === 0 ? RAG.HAND_L : RAG.HAND_R);
    hip.y -= WAIST_Y;
    solveArm(arm, fore, k === 0 ? _shL : _shR, hip, _poleL.set(k === 0 ? 0.3 : -0.3, -0.4, -1));
    hand.rotation.set(0, 0, 0);
  });
}

// ---------------------------------------------------------------------------- nhân vật

type V3 = [number, number, number];

/**
 * Một khối của nhân vật: hình và vật liệu dùng chung, đổ bóng và nhận bóng. Chi tiết nhỏ (mắt, lông mày, môi) không
 * đổ bóng (bóng vài mm không thấy mà tốn thêm một lệnh vẽ) và được đánh dấu để ẩn khi người ở xa; `t` ép đánh dấu.
 */
function P({ g, m, p, s, r, t }: { g: BufferGeometry; m: MeshStandardMaterial; p?: V3; s?: V3 | number; r?: V3; t?: boolean }) {
  const size = s === undefined ? 1 : typeof s === "number" ? s : Math.max(s[0], s[1], s[2]);
  if (!g.boundingSphere) g.computeBoundingSphere();
  const tiny = t || (g.boundingSphere?.radius ?? 1) * size < 0.035;
  // Trong trận các khối này vẽ gộp theo (hình, vật liệu) cho mọi người lính: xem gpu/parts.tsx.
  return <Part geometry={g} material={m} position={p} scale={s} rotation={r} castShadow={!tiny} receiveShadow={!tiny} userData={tiny ? TINY : undefined} />;
}

const TINY = { tiny: true };

/**
 * Nhân vật người: đầu có hàm, mũi, tai, mắt, lông mày, tóc; thân ngực eo hông; tay có khuỷu và bàn tay; chân có gối
 * và giày. Chân đặt ở y = 0, nhìn theo trục +z (bên phải nhân vật là -x). `motion` được đọc mỗi khung hình để tạo dáng.
 * Battleground: `outfit` (vải rằn ri), `armor`/`helmet` (cấp 0–3), `weapon` (súng cầm hai tay, ngắm theo `aimPitch`).
 */
export function Character({
  color,
  opacity = 1,
  carrying = false,
  held = "",
  motion,
  outfit,
  armor = 0,
  helmet = 0,
  weapon,
  sight = "",
  atts = "",
  gunSkin = "",
  throwable = "",
  knife = false,
  ground,
  ref,
}: {
  color: string;
  opacity?: number;
  /** Đang vác rương kho báu: ai nhìn cũng thấy. */
  carrying?: boolean;
  /** Món đang cầm trên tay phải. */
  held?: string;
  motion?: () => Motion;
  /** Trang phục rằn ri (id trong OUTFITS); không có thì mặc áo theo màu người chơi. */
  outfit?: string;
  /** Cấp áo giáp 0–3. */
  armor?: number;
  /** Cấp mũ 0–3. */
  helmet?: number;
  /** Súng đang cầm (id trong WEAPONS): cầm hai tay, được ưu tiên hơn `held`. */
  weapon?: string;
  /** Ống ngắm lắp trên súng đang cầm (id trong SIGHTS). */
  sight?: string;
  /** Phụ kiện lắp trên súng (đầu nòng, tay cầm, băng, báng) và skin súng từ tài khoản. */
  atts?: string;
  gunSkin?: string;
  /** Lựu đạn, bom khói, bom choáng, mìn đang cầm trên tay phải. */
  throwable?: string;
  /** Tay không (đã cất súng): cầm dao. */
  knife?: boolean;
  /** Dò mặt đất (Battleground): có thì bàn chân bám dốc, tung bụi khi đáp đất, trượt, lao người. */
  ground?: GroundProbe;
  ref?: Ref<Group>;
}) {
  const look = useMemo(() => looks(color), [color]);
  const tpl = useSoldierTemplate();
  const [skinOn, setSkinOn] = useState(false);
  const legL = useRef<Group>(null);
  const legR = useRef<Group>(null);
  const shinL = useRef<Group>(null);
  const shinR = useRef<Group>(null);
  const footL = useRef<Group>(null);
  const footR = useRef<Group>(null);
  const armL = useRef<Group>(null);
  const armR = useRef<Group>(null);
  const foreL = useRef<Group>(null);
  const foreR = useRef<Group>(null);
  const handL = useRef<Group>(null);
  const handR = useRef<Group>(null);
  const knifeR = useRef<Group>(null);
  const body = useRef<Group>(null);
  /** Hông và hai chân: xoay theo hướng đi, theo hai bàn chân khi quay tại chỗ (thân trên vẫn nhìn về trước). */
  const hips = useRef<Group>(null);
  const torso = useRef<Group>(null);
  const head = useRef<Group>(null);
  const gun = useRef<Group>(null);
  const butt = useRef<Group>(null);
  const stars = useRef<Group>(null);
  const swirl = useRef<Group>(null);
  const anim = useRef({
    phase: 0, amount: 0, spdS: 0, sit: 0, slide: 0, swim: 0, lie: 0, climb: 0, crouch: 0, prone: 0, aim: 0, run: 0, pitch: 0, kick: 0, wall: 0, lean: 0, fireN: -1, actN: -1, act: "", actT: 99, climbPhase: 0,
    // Chuyển tư thế đều theo thời gian (đứng ↔ ngồi xổm ↔ nằm), trước khi làm mượt hai đầu.
    proneLin: 0, crouchLin: 0, dive: 0,
    // Nhảy: bộ đếm, thời gian từ lúc bật; đáp đất: độ nhún, thời gian từ lúc chạm; tốc độ rơi lúc còn trên không.
    air: 0, wasAir: false, jumpN: -1, jumpT: 99, landT: 99, landAmt: 0, fallV: 0,
    // Quay người (rad/giây) để nghiêng vào cua; IK chân: độ cao đất dưới mỗi chân so với gốc, góc dốc dưới bàn chân.
    yaw: 0, yawRate: 0, bank: 0, ikW: 0, ikL: 0, ikR: 0, pitchL: 0, pitchR: 0, rollL: 0, rollR: 0, fxAt: 0,
    // Vận tốc thật đo từ vị trí gốc (m/s, thế giới), hướng đi so với mặt, gia tốc (để ngả người khi tăng / giảm tốc).
    px: 0, pz: 0, hasPos: false, vx: 0, vz: 0, mAng: 0, spdPrev: 0, acc: 0,
    // Hông xoay theo hướng đi; hông hạ / nhún theo chân trụ; hai bàn chân khi quay tại chỗ.
    hipYaw: 0, hipY: 0, turn: turnState(0),
    // Giật người khi trúng đạn (lò xo ngả ra sau, lắc ngang), máu lần trước; nhịp thở lệch riêng từng người.
    hit: { x: 0, v: 0 }, hitZ: { x: 0, v: 0 }, hp: -1, seed: Math.random() * 100,
    // Số khung đã tính; hình nộm khi chết và lần dò đất gần nhất.
    frames: 0, rag: null as RAG.Ragdoll | null, ragAt: 0,
  });
  // Trả chỗ mô phỏng xác khi nhân vật bị bỏ (đổi mức chi tiết, rời trận).
  useEffect(() => () => {
    const r = anim.current.rag;
    if (r) RAG.releaseSim(r);
  }, []);
  const rigRef = useRef<Rig | null>(null);
  const rigOf = (): Rig | null => {
    if (rigRef.current) return rigRef.current;
    const g = [body, hips, torso, head, legL, shinL, footL, legR, shinR, footR, armL, foreL, handL, armR, foreR, handR].map((r) => r.current);
    if (g.some((o) => !o)) return null;
    const [b, h, t, hd, l1, s1, f1, l2, s2, f2, a1, o1, h1, a2, o2, h2] = g as Group[];
    return (rigRef.current = { body: b!, hips: h!, torso: t!, head: hd!, legs: [[l1!, s1!, f1!], [l2!, s2!, f2!]], arms: [[a1!, o1!, h1!], [a2!, o2!, h2!]] });
  };

  const gunId = weapon || "";
  const pistol = gunId === "p92" || gunId === "deagle";
  // Súng chống tăng luôn vác trên vai phải (cầm ngang hông thì thân người che mất ống phóng).
  const shoulder = gunId === "rpg7" || gunId === "tow" || gunId === "igla";
  const itemInHand = gunId ? "" : held;

  // Tiết kiệm: người ở sau lưng camera thì thôi tính dáng (đứng yên tư thế cũ), ở xa thì tính cách một khung hình;
  // thời gian bỏ qua cộng dồn vào lần tính sau nên chuyển động vẫn đúng nhịp.
  const skip = useRef({ acc: 0, odd: false });
  useFrame(({ camera }, raw) => {
    // Chặn dt như LocalPlayer: dt thô khiến `a.actT` nhảy quá thời lượng trong một bước,
    // nên hành động một lần (swing/chop/throw/shoot) bị bỏ qua hoàn toàn, không phát ra gì.
    let dt = Math.min(raw, 0.05);
    // Thời gian thật từ lần tính trước (gồm các khung bỏ qua), để đo vận tốc từ vị trí.
    let span = raw;
    const bm = body.current?.matrixWorld.elements;
    // Bình phương khoảng cách tới camera (chỉ đặt chân bám đất, tung bụi khi ở gần).
    let camD2 = Infinity;
    if (bm) {
      const dx = bm[12]! - camera.position.x;
      const dy = bm[13]! - camera.position.y;
      const dz = bm[14]! - camera.position.z;
      const d2 = dx * dx + dy * dy + dz * dz;
      camD2 = d2;
      camera.getWorldDirection(_camDir);
      const ahead = dx * _camDir.x + dy * _camDir.y + dz * _camDir.z;
      const sk = skip.current;
      sk.odd = !sk.odd;
      if ((d2 > 16 && ahead < -3) || (d2 > 30 * 30 && sk.odd)) {
        sk.acc = Math.min(0.2, sk.acc + raw);
        return;
      }
      dt += sk.acc;
      span += sk.acc;
      sk.acc = 0;
    }
    // Nhân hitstop thêm: nhân vật đứng lại một nhịp ngắn khi trúng đạn.
    dt *= hitStopScale();
    const m = motion?.() ?? { moving: false };
    const a = anim.current;
    a.frames++;
    // Chết: ngã theo hình nộm verlet rồi nằm lại (súng rơi khỏi tay); hồi sinh thì bỏ hình nộm, dáng thường dựng lại.
    const rootG = body.current?.parent;
    if (m.dead && rootG) {
      const rig = rigOf();
      if (rig) {
        if (!a.rag) {
          // Vừa dựng nhân vật mà đã chết từ trước (vào gần, đổi mức chi tiết): nằm yên luôn, không diễn ngã lại.
          a.rag = startRagdoll(rig, rootG, a.vx, a.vz, ground, a.frames < 3);
          a.ragAt = performance.now();
        }
        if (!a.rag.sleeping) {
          if (performance.now() - a.ragAt > 250) {
            a.ragAt = performance.now();
            groundAt(ground, a.rag.p[RAG.PELVIS * 3]!, a.rag.ground.y, a.rag.p[RAG.PELVIS * 3 + 2]!, a.rag.ground);
          }
          RAG.stepRagdoll(a.rag, Math.min(span, 1 / 20));
        }
        poseRagdoll(a.rag, rig, rootG);
        if (gun.current) gun.current.visible = false;
        if (knifeR.current) knifeR.current.visible = false;
        if (stars.current) stars.current.visible = false;
        if (swirl.current) swirl.current.visible = false;
        return;
      }
    } else if (a.rag) {
      RAG.releaseSim(a.rag);
      a.rag = null;
      a.hasPos = false;
    }
    const now = performance.now();
    // Động tác mới (máy khác thấy qua bộ đếm): bắt đầu diễn từ đầu. Lần đầu thấy thì bỏ qua.
    if (m.actN !== undefined && m.actN !== a.actN) {
      if (a.actN !== -1) {
        a.act = m.act ?? "";
        a.actT = 0;
      }
      a.actN = m.actN;
    }
    // Phát bắn mới: súng giật về sau, nòng hất lên rồi hồi lại.
    if (m.firing !== undefined && m.firing !== a.fireN) {
      if (a.fireN !== -1) a.kick = 1;
      a.fireN = m.firing;
    }
    a.kick *= Math.exp(-dt * 16);
    // Trúng đạn (máu tụt): thân giật ngả ra sau, lắc sang một bên, lò xo phai trong ~0,4 giây.
    if (m.hp !== undefined) {
      if (a.hp >= 0 && m.hp < a.hp && m.hp > 0) {
        const k = 0.5 + Math.min(1, (a.hp - m.hp) / 40);
        a.hit.v += 5 * k;
        a.hitZ.v += (Math.random() < 0.5 ? -4 : 4) * k;
      }
      a.hp = m.hp;
    }
    springStep(a.hit, dt);
    springStep(a.hitZ, dt);
    a.actT += dt;
    const ease = (k: number) => Math.min(1, dt * k);
    a.climb += ((m.climbing ? 1 : 0) - a.climb) * ease(8);
    if (m.climbing && m.moving) a.climbPhase += dt * 9;
    const proning = !!m.prone && !m.swimming && !m.climbing && !m.sitting && !m.sliding;
    // Đổi tư thế: tiến đều theo thời gian (nằm xuống / đứng dậy ~0,55 giây, lao người nhanh hơn; ngồi xổm ~0,28 giây)
    // rồi làm mượt hai đầu, không còn sụp tức thì ở khung đầu như kiểu đuổi theo hàm mũ.
    a.proneLin = approach(a.proneLin, proning ? 1 : 0, dt / (m.diving ? 0.2 : 0.55));
    a.prone = smooth01(a.proneLin);
    const prone = a.prone;
    const crouching = !!m.crouching && !proning && !m.swimming && !m.climbing && !m.sitting && !m.sliding;
    a.crouchLin = approach(a.crouchLin, crouching ? 1 : 0, dt / 0.28);
    a.crouch = smooth01(a.crouchLin);
    // Giữa chừng nằm xuống / đứng dậy: khuỵu gối chống xuống rồi mới nằm hẳn (lao người thì bỏ qua, nằm thẳng luôn).
    a.dive += ((m.diving ? 1 : 0) - a.dive) * ease(m.diving ? 14 : 4);
    const mid = Math.sin(Math.PI * a.proneLin) * (1 - a.dive);
    a.amount += ((m.moving ? 1 : 0) - a.amount) * ease(7);
    a.sit += ((m.sitting && !m.moving ? 1 : 0) - a.sit) * ease(8);
    a.slide += ((m.sliding ? 1 : 0) - a.slide) * ease(12);
    a.swim += ((m.swimming ? 1 : 0) - a.swim) * ease(5);
    a.aim += ((m.aiming ? 1 : 0) - a.aim) * ease(12);
    a.run += ((m.running && m.moving && !m.aiming && !crouching ? 1 : 0) - a.run) * ease(8);
    a.pitch += ((m.aimPitch ?? 0) - a.pitch) * ease(20);
    a.wall += ((m.wall ?? 0) - a.wall) * ease(10);
    a.lean += ((proning || m.swimming || m.climbing || m.sitting || m.sliding ? 0 : (m.lean ?? 0)) - a.lean) * ease(10);
    // Bơi tới thì nằm sấp gần ngang mặt nước; đứng yên thì đạp nước, người thẳng đứng.
    a.lie += ((m.swimming ? (m.moving ? 1.3 : 0.12) : 0) - a.lie) * ease(4);
    const crouch = a.crouch;

    // Nhảy, rơi, đáp đất. Cú nhảy mới (bộ đếm tăng): diễn nhún lấy đà 50 ms rồi bật người (vật lý đã nhảy ngay khi bấm,
    // phần này chỉ là hình). Vừa chạm đất: nhún gối, hạ hông theo tốc độ rơi lúc chạm rồi hồi lên.
    const airNow = !!m.airborne && !m.swimming && !m.climbing && !m.diving && !proning;
    if (m.jumps !== undefined && m.jumps !== a.jumpN) {
      if (a.jumpN !== -1) a.jumpT = 0;
      a.jumpN = m.jumps;
    }
    let landed = 0;
    if (airNow) a.fallV = m.vy ?? 0;
    else if (a.wasAir) {
      const k = landImpact(-a.fallV);
      if (k > 0.04) {
        a.landAmt = k;
        a.landT = 0;
        landed = k;
      }
    }
    a.wasAir = airNow;
    a.jumpT += dt;
    a.landT += dt;
    a.air += ((airNow ? 1 : 0) - a.air) * ease(airNow ? 9 : 22);
    const air = a.air * (1 - a.swim) * (1 - a.climb);
    const jc = jumpCurve(a.jumpT);
    const wind = jc.wind * (1 - prone);
    const ext = jc.ext * (1 - prone);
    const landSq = a.landAmt * landCurve(a.landT) * (1 - prone) * (1 - a.slide) * (1 - a.swim);
    // Đang rơi xuống nhanh thì duỗi chân ra đón đất, bớt co.
    const reachDown = clamp(-(m.vy ?? 0) / 9, 0, 1);

    // Quay người (gốc nhân vật do LocalPlayer / RemotePlayers xoay theo hướng đi): tốc độ quay để nghiêng vào cua.
    const root = body.current?.parent ?? null;
    const yaw = root ? root.rotation.y : 0;
    if (dt > 0) {
      const dYaw = Math.atan2(Math.sin(yaw - a.yaw), Math.cos(yaw - a.yaw));
      a.yawRate += (dYaw / dt - a.yawRate) * ease(8);
    }
    a.yaw = yaw;
    const sprintK = a.run * clamp((m.speed ?? 8) / 6, 0, 1) * (1 - air);
    a.bank += (clamp(-a.yawRate * BANK_PER_TURN, -BANK_MAX, BANK_MAX) * sprintK - a.bank) * ease(6);

    // ------------------------------------------------ nhịp chân (character/gait.ts): nhịp, sải theo tốc độ thật
    // Vận tốc thật đo từ vị trí gốc trên thế giới (ma trận khung trước): biết đi tới, đi ngang hay lùi so với hướng
    // mặt, cho cả mình lẫn người khác mà không cần thêm trường mạng.
    if (root) {
      const rw = root.matrixWorld.elements;
      if (a.hasPos && span > 0) {
        let vx = (rw[12]! - a.px) / span;
        let vz = (rw[14]! - a.pz) / span;
        // Dịch chuyển tức thời (hồi sinh, lên xuống xe): bỏ qua.
        if (vx * vx + vz * vz > 900) vx = vz = 0;
        const k = Math.min(1, span * 10);
        a.vx += (vx - a.vx) * k;
        a.vz += (vz - a.vz) * k;
      } else a.turn.feet = yaw;
      a.px = rw[12]!;
      a.pz = rw[14]!;
      a.hasPos = true;
    }
    // Tốc độ làm mượt (~0,2 s): nhịp, sải, độ nhấc chân theo nó, không giật theo từng khung khi tốc độ dao động (người
    // chơi khác nội suy qua mạng, va vấp, đổi đi / chạy).
    a.spdS += ((m.swimming ? 0 : (m.speed ?? Math.hypot(a.vx, a.vz))) - a.spdS) * ease(5);
    const spd = a.spdS;
    if (dt > 0) a.acc += (clamp((spd - a.spdPrev) / dt, -30, 30) - a.acc) * ease(6);
    a.spdPrev = spd;
    // Hướng đi trong khung nhân vật (+x là bên trái): đi chậm quá thì giữ hướng cũ.
    const lx = a.vx * Math.cos(yaw) - a.vz * Math.sin(yaw);
    const lz = a.vx * Math.sin(yaw) + a.vz * Math.cos(yaw);
    if (lx * lx + lz * lz > 0.16) {
      const want = moveAngle(lx, lz);
      a.mAng += Math.atan2(Math.sin(want - a.mAng), Math.cos(want - a.mAng)) * ease(10);
    } else a.mAng += Math.atan2(Math.sin(-a.mAng), Math.cos(-a.mAng)) * ease(2);
    const gm: GaitMode = proning ? "prone" : crouching ? "crouch" : "stand";
    const upright = !proning && !m.swimming && !m.climbing && !m.sitting && !m.sliding && !m.diving;
    // Đi chéo, đi ngang: hông xoay một phần theo hướng đi (lùi chéo thì xoay ngược lại), thân trên vẫn nhìn về trước.
    a.hipYaw += ((upright && a.amount > 0.1 ? clamp(foldAngle(a.mAng) * 0.55, -0.5, 0.5) : 0) - a.hipYaw) * ease(6);
    const rel = a.mAng - a.hipYaw;
    const cosR = Math.cos(rel);
    const sinR = Math.sin(rel);
    // Bước ngang thì sải ngắn lại, nhịp nhanh lên tương ứng (chân trụ vẫn ghim).
    const strideK = upright ? 1 - 0.35 * Math.abs(sinR) : 1;
    const moving = a.amount > 0.05 || m.swimming;
    const rate = m.swimming ? 7 : phaseRate(spd, gm) / strideK;
    // Dừng thì nhịp chậm dần theo tốc độ (chân thu về dưới hông vì sải co về 0), không quay ngược pha giật chân.
    if (moving && !(m.diving && a.dive > 0.5)) a.phase += dt * rate;
    // Quay tại chỗ: thân quay lệch quá vùng chết thì nhấc chân bước xoay theo.
    updateTurn(a.turn, yaw, !(upright && !airNow && a.amount < 0.1), dt, _turn);
    const swim = a.swim;
    const climb = a.climb;
    const sit = a.sit * (1 - swim);
    const slide = a.slide * (1 - swim);
    const amount = a.amount * (1 - 0.45 * crouch);
    const go = Math.min(1, a.amount);
    // Đi (0) → chạy (1) theo tốc độ thật.
    const runK = runBlend(spd) * go;
    // Đi khom (0–1): đã nhấc chân bước thật; bò (0–1) khi nằm.
    const walkC = Math.min(1, a.amount / 0.5);
    const crawl = Math.min(1, a.amount / 0.3) * (1 - a.dive);
    // Dáng đi đứng bình thường (lắc hông, vặn vai): tắt dần khi ngồi xổm, nằm, trượt, bơi, leo, ngồi, bay.
    const gaitW = amount * (1 - crouch) * (1 - prone) * (1 - slide) * (1 - swim) * (1 - climb) * (1 - sit) * (1 - air);
    // Pha lệch cho sinP = 0 đúng lúc chân trái giữa pha chạm đất (dương: chân trái đang ở sau, tay trái vung trước).
    const dK = duty(spd, gm);
    const shiftP = upright ? Math.PI * dK : 0;
    const sinP = Math.sin(a.phase - shiftP);
    const cosP = Math.cos(a.phase - shiftP);
    // Ngả người: chạy càng nhanh càng đổ tới, tăng tốc đổ thêm, phanh thì ngả lại; lùi thì hơi ngả sau. Đi khom thì cúi
    // người; nhún lấy đà, đáp đất thì gập người tới.
    const runLean = (0.04 + clamp(0.014 * spd, 0, 0.15) + clamp(a.acc * 0.012, -0.08, 0.1)) * go * Math.cos(a.mAng);
    const pitchBody = runLean * (1 - crouch) * (1 - air) + 0.1 * crouch * walkC + 0.08 * air + 0.12 * landSq + 0.1 * wind;
    // Đứng yên: thở (~3,8 giây), dồn trọng tâm sang chân này rồi chân kia (đứng lì một lúc mới chuyển), lệch pha riêng
    // từng người. `stanceK`: thế đứng nghỉ (hai chân dạng, chân trái hơi trước, mũi chân mở, gối chùng) khi đứng thẳng yên.
    const tb = now / 1000 + a.seed;
    const breath = Math.sin((tb * Math.PI * 2) / 3.8);
    const shift = weightShift(tb);
    const stanceK = upright ? (1 - go) * (1 - crouch) * (1 - air) : 0;

    // ------------------------------------------------ đích cổ chân theo nhịp: chân trụ ghim trên đất, chân vung nhấc lên
    // Hông cao theo tầm với của chân trụ (đi: cao nhất giữa bước, thấp lúc hai chân cùng chạm), chạy thì nhún xuống giữa
    // pha chạm đất (gối chùn đỡ người) và bổng lên lúc bay: ngược pha với đi.
    const len = upright ? contactLen(spd, gm) * strideK * go : 0;
    const lift = upright ? liftHeight(spd, gm) * go * Math.min(1, spd / 0.6) : 0;
    let need = 0;
    let comp = 0;
    for (const side of LEGS) {
      const ft = side === 1 ? _ftL : _ftR;
      footPath(a.phase / (2 * Math.PI) + (side === 1 ? 0 : 0.5), len, dK, lift, runK, _fp);
      ft.z = _fp.z * cosR;
      // Bước ngang không bắt chéo chân qua phía bên kia.
      const x = side * HIP_X + _fp.z * sinR;
      ft.x = side === 1 ? Math.max(0.03, x) : Math.min(-0.03, x);
      ft.lift = _fp.lift + (side === 1 ? Math.max(0, _turn.step) : Math.max(0, -_turn.step)) * 0.09;
      ft.toe = _fp.toe;
      if (stanceK > 0.001) {
        // Thế đứng nghỉ: chân dạng rộng hơn hông, chân trái nhích trước, chân phải lùi sau. Chân không chịu lực (bên
        // kia trọng tâm) chùng gối, kiễng nhẹ gót, mũi giày vẫn chạm đất.
        ft.x += side * 0.04 * stanceK;
        ft.z += (side === 1 ? 0.07 : -0.05) * stanceK;
        const rest = (side === 1 ? Math.max(0, -shift) : Math.max(0, shift)) * stanceK;
        const heel = 0.28 * rest;
        ft.toe += heel;
        ft.lift += FOOT_TOE * Math.sin(heel);
      }
      if (_fp.stance && go > 0.01) {
        // Ngay lúc gót chạm thì gót ở dưới, cổ chân còn cao: chưa tính, khỏi hạ hông sâu quá (nhún đi bộ ~5 cm).
        if (_fp.k > 0.1 && _fp.k < 0.5) need = Math.min(need, Math.sqrt(Math.max(0, (LEG - 0.01) ** 2 - _fp.z * _fp.z)) - LEG);
        comp = Math.max(comp, Math.sin(Math.PI * _fp.k) * 0.06 * runK);
      }
    }
    // Đứng nghỉ thì gối chùng nhẹ (hông hạ ~2 cm), không khoá thẳng như cột.
    a.hipY += ((Math.min(0, Math.max(-0.12, need) + CROUCH_DROP * crouch) - comp - 0.022 * stanceK) * (upright ? 1 : 0) - a.hipY) * ease(18);
    // Cao độ hông khi đi (so với đứng thẳng): đích cổ chân tính theo đúng chỗ hông sẽ đặt.
    const hipH = HIP_Y + a.hipY - CROUCH_DROP * crouch;
    const cpb = Math.cos(pitchBody);
    const spb = Math.sin(pitchBody);
    for (const side of LEGS) {
      const ft = side === 1 ? _ftL : _ftR;
      // Vectơ hông → cổ chân trên thế giới, đổi sang khung thân (đã ngả `pitchBody`).
      const wy = ANKLE_Y + ft.lift - hipH;
      const by = wy * cpb + ft.z * spb;
      const bz = -wy * spb + ft.z * cpb;
      const dx = ft.x - side * HIP_X;
      ft.splay = Math.atan2(dx, -by);
      let ys = -Math.hypot(dx, by);
      // Xa quá tầm (cuối pha chạm đất): kiễng gót, mũi giày tì đất đẩy người đi.
      const R = LEG - 0.002;
      let toe = ft.toe;
      if (bz * bz + ys * ys > R * R && Math.abs(bz) < R) {
        const ny = -Math.sqrt(R * R - bz * bz);
        if (bz < 0) toe = Math.max(toe, Math.asin(Math.min(0.9, (ny - ys) / 0.15)));
        ys = ny;
      }
      solveLeg(bz, ys, _legIk);
      ft.thigh = _legIk.thigh;
      ft.knee = _legIk.knee;
      // Bàn chân song song mặt đất (bù cả độ ngả người) rồi gập theo nhịp.
      ft.foot = -(ft.thigh + ft.knee) - pitchBody + toe;
    }
    // Hông xoay (đi ngang, quay tại chỗ) để dò đất đúng chỗ sắp đặt chân.
    const hipYawAll = a.hipYaw + _turn.offset;

    // ------------------------------------------------ đất dưới chân (IK): bàn chân đặt đúng mặt dốc, hông hạ theo chân thấp
    let ikTarget = 0;
    if (ground && root && footL.current && footR.current && camD2 < IK_RANGE * IK_RANGE && !m.airborne && air < 0.05 && prone < 0.05 && slide < 0.05 && swim < 0.05 && climb < 0.05 && sit < 0.05 && !m.diving) {
      const rm = root.matrixWorld.elements;
      const ry = rm[13]!;
      const hc = ground(rm[12]!, ry, rm[14]!, _nC);
      // Gốc cách mặt đất ngay dưới quá xa: đang đứng mép bậc, trên xe... thì thôi.
      if (Number.isFinite(hc) && Math.abs(hc - ry) < 0.3) {
        // Dò đất ở chỗ bàn chân SẮP đặt (đích cổ chân khung này, xoay theo hông rồi theo gốc), không phải chỗ khung
        // trước: chân trụ ghim đúng điểm, không trễ một khung.
        const ch = Math.cos(hipYawAll);
        const sh = Math.sin(hipYawAll);
        const wx = (f: typeof _ftL) => rm[0]! * (f.x * ch + f.z * sh) + rm[8]! * (f.z * ch - f.x * sh) + rm[12]!;
        const wz = (f: typeof _ftL) => rm[2]! * (f.x * ch + f.z * sh) + rm[10]! * (f.z * ch - f.x * sh) + rm[14]!;
        const hl = ground(wx(_ftL), ry, wz(_ftL), _nL);
        const hr = ground(wx(_ftR), ry, wz(_ftR), _nR);
        if (Number.isFinite(hl) && Number.isFinite(hr)) {
          ikTarget = 1;
          const k = ease(16);
          a.ikL += (clamp(hl - ry, -0.4, 0.4) - a.ikL) * k;
          a.ikR += (clamp(hr - ry, -0.4, 0.4) - a.ikR) * k;
          // Pháp tuyến đổi sang khung của nhân vật (chỉ quay quanh trục đứng): ngóc mũi giày lên dốc, nghiêng theo sườn.
          const sy = Math.sin(yaw);
          const cy = Math.cos(yaw);
          const kp = ease(12);
          a.pitchL += (clamp(Math.atan2(_nL.x * sy + _nL.z * cy, _nL.y), -0.6, 0.6) - a.pitchL) * kp;
          a.pitchR += (clamp(Math.atan2(_nR.x * sy + _nR.z * cy, _nR.y), -0.6, 0.6) - a.pitchR) * kp;
          a.rollL += (clamp(-Math.atan2(_nL.x * cy - _nL.z * sy, _nL.y), -0.5, 0.5) - a.rollL) * kp;
          a.rollR += (clamp(-Math.atan2(_nR.x * cy - _nR.z * sy, _nR.y), -0.5, 0.5) - a.rollR) * kp;
        }
      }
    }
    a.ikW += (ikTarget - a.ikW) * ease(8);
    if (!ikTarget) {
      const k = ease(6);
      a.ikL -= a.ikL * k;
      a.ikR -= a.ikR * k;
    }
    const ikW = a.ikW;
    // Hông hạ xuống cho chân ở chỗ thấp hơn với tới đất; chân ở chỗ cao hơn thì co gối lại.
    const drop = clamp(Math.min(0, a.ikL, a.ikR), -0.35, 0) * ikW;

    // ------------------------------------------------ chân: đùi, gối, cổ chân
    // Đứng, đi, chạy, đi khom: đùi và gối giải ngược từ đích cổ chân theo nhịp (chân trụ ghim, chân vung nhấc lên).
    const legPose = (side: 1 | -1) => {
      const ph = a.phase + (side === 1 ? 0 : Math.PI);
      const ft = side === 1 ? _ftL : _ftR;
      let thigh = ft.thigh;
      let knee = ft.knee;
      // Ngồi xổm đứng yên: chân trái chống trước, gối phải quỳ gần chạm đất.
      const idleCrouch = 1 - Math.min(1, a.amount / 0.3);
      thigh = lerp(thigh, side === 1 ? -1.3 : -0.4, crouch * idleCrouch);
      knee = lerp(knee, side === 1 ? 2.05 : 1.95, crouch * idleCrouch);
      // Nhảy: nhún lấy đà (gập gối), bật duỗi thẳng; trên không co chân giữ thăng bằng (trái co nhiều, phải co ít),
      // sắp chạm đất thì duỗi ra đón; vừa đáp thì nhún gối theo độ mạnh cú rơi.
      const tuck = air * (1 - ext) * (1 - 0.55 * reachDown);
      thigh = lerp(thigh, side === 1 ? -0.75 : -0.3, tuck);
      knee = lerp(knee, side === 1 ? 1.3 : 0.75, tuck);
      thigh = lerp(thigh - 0.55 * wind, 0.12, ext * 0.75);
      knee = lerp(knee + 1.1 * wind, 0.05, ext * 0.75);
      thigh -= 0.9 * landSq * (1 - crouch);
      knee += 1.8 * landSq * (1 - crouch);
      // Nằm sấp: hai chân duỗi thẳng theo thân. Bò kiểu rắn: co gối bên này lên sát hông (đùi xoay ra ngoài, gối gập
      // ngang mặt đất như ếch), đổi bên theo nhịp tay. Lao người: hai chân khép, hơi nhấc khỏi đất.
      const draw = Math.max(0, Math.sin(ph)) * crawl;
      thigh = lerp(thigh, lerp(0.05 - draw * 0.15, 0.22, a.dive), prone);
      knee = lerp(knee, lerp(0.12 + draw * 1.25, 0.2, a.dive), prone);
      // Khuỵu gối giữa chừng nằm xuống / đứng dậy.
      thigh -= 0.7 * mid;
      knee += 1.3 * mid;
      // Ngồi bệt: đùi nằm ngang ra trước, gối hơi co.
      thigh = lerp(thigh, -1.42, sit);
      knee = lerp(knee, 0.25, sit);
      // Trượt kiểu bóng chày (thân ngả sau SLIDE_BACK): chân trái duỗi thẳng ra trước sát đất, chân phải gập dưới đùi,
      // gối phải chạm đất, cẳng chân gập ra sau.
      thigh = lerp(thigh, side === 1 ? -0.92 : -0.45, slide);
      knee = lerp(knee, side === 1 ? 0.12 : 2.2, slide);
      // Bơi: đập chân nhỏ và nhanh.
      thigh = lerp(thigh, Math.sin(a.phase * 2 + (side === 1 ? 0 : Math.PI)) * 0.35, swim);
      knee = lerp(knee, 0.25 + 0.2 * Math.sin(a.phase * 2 + (side === 1 ? 0.8 : 0.8 + Math.PI)), swim);
      // Leo cây: hai chân co quặp thay phiên đạp.
      const pull = Math.sin(a.climbPhase) * (side === 1 ? 1 : -1);
      thigh = lerp(thigh, -1.1 - pull * 0.4, climb);
      knee = lerp(knee, 1.35 + pull * 0.3, climb);
      // Cổ chân giữ bàn chân gần song song mặt đất (quỳ thì mũi giày chống xuống; bật nhảy thì mũi chân duỗi).
      const flat = -(thigh + knee);
      const kneelFoot = side === -1 ? (1.25 + flat) * crouch * idleCrouch : 0;
      // Đang đi: góc bàn chân theo quỹ đạo (gót chạm ngóc mũi, kiễng gót lúc đẩy), bù cả độ ngả người.
      const stepFoot = upright ? (ft.foot - flat) * (1 - air) * (1 - crouch * idleCrouch) : 0;
      const foot = lerp(flat * (1 - swim * 0.6) * (1 - climb * 0.5) + kneelFoot + stepFoot + 0.5 * ext, 1.1, prone);
      _pose.thigh = thigh;
      _pose.knee = knee;
      _pose.foot = foot;
      // Bò: đùi xoay quanh trục dọc thân cho gối chĩa ra ngoài; dạng chân ra khi co lên.
      // Mũi giày hơi mở ra ngoài (đứng nghỉ mở rộng hơn đi).
      _pose.twist = side * 1.4 * draw * prone + side * (0.05 + 0.1 * stanceK) * (upright ? 1 : 0) * (1 - air);
      _pose.splay = side * (0.04 + 0.1 * sit + 0.12 * crouch + 0.14 * prone + 0.55 * draw * prone + 0.18 * tuck) + (side === -1 ? -0.4 * slide : 0) + (upright ? ft.splay * (1 - air) : 0);
      return _pose;
    };
    for (const side of LEGS) {
      const leg = side === 1 ? legL : legR;
      const shin = side === 1 ? shinL : shinR;
      const foot = side === 1 ? footL : footR;
      const p = legPose(side);
      if (ikW > 0.01) {
        // Đẩy cổ chân lên / xuống theo đất dưới chân (đã trừ phần hông hạ), giải lại đùi và gối; bàn chân giữ góc cũ
        // so với mặt đất rồi xoay theo dốc.
        ankleAt(p.thigh, p.knee, _ank);
        _ank.y += ((side === 1 ? a.ikL : a.ikR) - drop) * ikW;
        const before = p.thigh + p.knee;
        solveLeg(_ank.z, _ank.y, _legIk);
        p.thigh = _legIk.thigh;
        p.knee = _legIk.knee;
        p.foot += before - (p.thigh + p.knee) + (side === 1 ? a.pitchL : a.pitchR) * ikW;
      }
      // Giới hạn khớp: đùi gập trước tới ~115°, duỗi sau ~57°; gối không gập ngược, không gập quá ~150° (xuyên đùi).
      p.thigh = clamp(p.thigh, -2, 1);
      p.knee = clamp(p.knee, 0, 2.6);
      if (leg.current) {
        // Dạng chân (z) ngoài cùng, xoay dọc đùi (y) ở giữa: khi bò, gối gập ngang mặt đất chứ không chổng lên trời.
        leg.current.rotation.order = "ZYX";
        leg.current.rotation.x = p.thigh;
        leg.current.rotation.y = p.twist;
        // Ngồi thì hai chân hơi dạng; ngồi xổm thì hai gối mở ra.
        leg.current.rotation.z = p.splay;
      }
      if (shin.current) shin.current.rotation.x = p.knee;
      if (foot.current) {
        foot.current.rotation.x = p.foot;
        foot.current.rotation.z = (side === 1 ? a.rollL : a.rollR) * ikW;
      }
    }
    // Hông: theo hướng đi và hai bàn chân (quay tại chỗ); xoay theo chân bước (hông bên chân bước tới đưa ra trước).
    if (hips.current) hips.current.rotation.y = hipYawAll + sinP * 0.08 * gaitW * Math.abs(cosR);

    // ------------------------------------------------ tay khi không cầm súng (và khi đang bơi, leo)
    // Tay vung ngược chân cùng bên (chân trái ở sau thì tay trái vung trước: x âm là đưa ra trước); đi ngang vung ít.
    const swing = sinP * (0.3 + 0.4 * runK) * go * (0.4 + 0.6 * Math.abs(cosR)) * (1 - swim) * (1 - air);
    const stroke = swim * (a.amount > 0.05 ? 1 : 0.35);
    const pull = Math.sin(a.climbPhase);
    // Khuỷu: hơi co khi đi, gập gần vuông khi chạy; co thêm khi tay vung ra trước.
    const elbowWalk = (0.2 + go * (0.15 + 1.1 * runK)) * (1 - sit) * (1 - swim) + 0.45 * sit + 0.15 * swim;
    const elbowSw = 0.3 * go * (0.5 + 0.5 * runK) * (1 - sit) * (1 - swim) * (1 - climb);
    let armLx = ((-swing * (1 - sit) - 0.75 * sit) * (1 - swim) + (-Math.PI + Math.sin(a.phase) * 1.6) * stroke) * (1 - climb) + (-2.6 + pull * 0.45) * climb;
    let armRx = ((swing * (1 - sit) - 0.75 * sit) * (1 - swim) + (-Math.PI - Math.sin(a.phase) * 1.6) * stroke) * (1 - climb) + (-2.6 - pull * 0.45) * climb;
    let elbowL = elbowWalk * (1 - climb) + 0.35 * climb + elbowSw * Math.max(0, sinP);
    let elbowR = elbowWalk * (1 - climb) + 0.35 * climb + elbowSw * Math.max(0, -sinP);
    // Dạng tay sang hai bên (giữ thăng bằng trên không, quệt đất khi trượt).
    let armLz = 0.1 * (1 - climb) + 0.35 * climb;
    let armRz = -0.1 * (1 - climb) - 0.35 * climb;
    // Nhảy: nhún thì vung tay ra sau, bật thì vung tay lên trước; trên không dang tay giữ thăng bằng; đáp đất đưa tay ra trước.
    armLx += 0.55 * wind - 1.1 * ext - 0.35 * air - 0.45 * landSq;
    armRx += 0.55 * wind - 1.1 * ext - 0.35 * air - 0.45 * landSq;
    armLz += 0.6 * air * (1 - ext);
    armRz -= 0.6 * air * (1 - ext);
    // Ngồi xổm tay tì lên gối.
    armLx = lerp(armLx, -0.55, crouch * 0.8);
    armRx = lerp(armRx, -0.35, crouch * 0.8);
    elbowL = lerp(elbowL, 0.9, crouch * 0.8);
    elbowR = lerp(elbowR, 0.8, crouch * 0.8);
    // Nằm sấp tay không: hai tay chống ra trước; bò thì khuỷu bên nào vươn lên trước cùng nhịp gối bên đó co lên.
    // Lao người: hai tay duỗi thẳng ra trước như bay.
    const reach = -Math.sin(a.phase) * 0.35 * crawl;
    armLx = lerp(armLx, lerp(-2.5 + reach, -2.95, a.dive), prone);
    armRx = lerp(armRx, lerp(-2.5 - reach, -2.95, a.dive), prone);
    elbowL = lerp(elbowL, lerp(1.2, 0.25, a.dive), prone);
    elbowR = lerp(elbowR, lerp(1.2, 0.25, a.dive), prone);
    // Trượt: tay trái đưa ra trước giữ thăng bằng, tay phải chống xuống quệt đất phía sau hông.
    armLx = lerp(armLx, -1.0, slide);
    elbowL = lerp(elbowL, 0.5, slide);
    armRx = lerp(armRx, 0.4, slide);
    armRz = lerp(armRz, -0.55, slide);
    elbowR = lerp(elbowR, 0.1, slide);
    // Đang cầm đồ thì tay phải hơi đưa ra trước.
    if (itemInHand && climb < 0.5 && swim < 0.5) {
      armRx = armRx * 0.5 - 0.3;
      elbowR = 0.55;
    }
    // Cầm lựu đạn: tay phải đưa ra trước ngực; rút chốt thì vung tay ra sau lên cao chờ ném. Cầm dao: tay thủ thấp.
    if (!gunId && (throwable || knife) && climb < 0.5 && swim < 0.5) {
      armRx = m.cook ? -2.7 : throwable ? -0.6 : -0.45;
      elbowR = m.cook ? 1.5 : throwable ? 1.35 : 1.1;
    }
    // Động tác một lần: vung, chặt, ném, bắn, đâm, ăn.
    const dur = ACT_SECONDS[a.act] ?? 0;
    let lunge = 0;
    let twist = 0;
    let acting = false;
    if (a.actT < dur) {
      const k = a.actT / dur;
      const snap = k < 0.35 ? k / 0.35 : 1 - (k - 0.35) / 0.65;
      acting = a.act !== "shoot";
      switch (a.act) {
        case "swing":
          armRx = -2.4 + 2.9 * Math.min(1, k * 2.2);
          elbowR = 0.5 * (1 - k);
          twist = Math.sin(k * Math.PI) * 0.5;
          break;
        case "chop":
          armRx = -3.1 + 3.5 * Math.min(1, Math.max(0, k - 0.2) * 2);
          elbowR = 0.25;
          lunge = Math.sin(k * Math.PI) * 0.2;
          break;
        case "throw":
          armRx = k < 0.45 ? -2.9 * (k / 0.45) : -2.9 + 2.6 * ((k - 0.45) / 0.55);
          elbowR = k < 0.45 ? 1.4 * (k / 0.45) : 1.4 * (1 - (k - 0.45) / 0.55);
          twist = Math.sin(k * Math.PI) * 0.4;
          break;
        case "shoot":
          armRx = -1.55 + snap * 0.35;
          elbowR = 0.1;
          break;
        case "stab":
          armRx = -1.5 + (1 - snap) * 0.3;
          elbowR = (1 - snap) * 0.9;
          lunge = snap * 0.45;
          break;
        case "eat":
          armRx = -0.75 + Math.sin(a.actT * 18) * 0.08;
          elbowR = 2.15;
          break;
      }
    }

    // ------------------------------------------------ thân: nhún, ngả, hạ thấp
    // Đâm dao thì cất súng ra sau lưng một nhịp, dao hiện trong tay phải.
    const stabbing = a.act === "stab" && a.actT < (ACT_SECONDS.stab ?? 0);
    const withGun = !!gunId && climb < 0.3 && swim < 0.3 && !stabbing;
    if (knifeR.current) knifeR.current.visible = (knife || stabbing) && climb < 0.5 && swim < 0.5;
    // Nằm sấp: súng luôn tì vai; góc nòng tính trong khung thân (thân đã ngả gần nằm ngang) nên cộng bù góc ngả.
    const aimW = withGun ? Math.max(a.aim, prone, shoulder ? 1 : 0) : 0;
    const idle = (1 - go) * (1 - crouch) * (1 - prone) * (1 - sit) * (1 - swim) * (1 - climb) * (1 - air) * (1 - slide) * (1 - 0.6 * aimW);
    if (body.current) {
      // Hông lên xuống theo chân trụ (a.hipY, tính cùng đích cổ chân); đứng yên thì thở nhẹ; trúng đạn thì chùn gối.
      const bob = a.hipY + breath * 0.004 - Math.abs(a.hit.x) * 0.05;
      // Hạ thấp: ngồi, ngồi xổm, trượt, nhún lấy đà, nhún khi đáp đất, khuỵu gối giữa chừng nằm xuống.
      const low = bob * (1 - sit) - SIT_DROP * sit - CROUCH_DROP * crouch - SLIDE_DROP * slide - 0.3 * landSq * (1 - crouch) - 0.13 * wind - 0.17 * mid;
      // Xoay quanh gót chân nên phải nhấc người lên theo góc nằm để đầu vẫn nhô khỏi mặt nước.
      body.current.position.y = low * (1 - swim) * (1 - prone) + 0.95 * Math.sin(a.lie) + Math.sin(a.phase * 0.5) * 0.04 * swim + PRONE_LIFT * prone + drop;
      // Chạy thì người đổ về trước; ngồi thì hơi ngả ra sau, trượt thì ngả hẳn ra sau; leo cây thì áp vào thân cây.
      // Đi khom thì cúi người về trước; nhún lấy đà, đáp đất thì gập người tới.
      body.current.rotation.x = (pitchBody * (1 - slide) - SLIDE_BACK * slide) * (1 - swim) * (1 - climb) * (1 - prone) + a.lie + 0.32 * climb + lunge * 0.4 + PRONE_TILT * prone;
      body.current.position.z = lunge * 0.5 - 0.2 * climb - PRONE_BACK * prone;
      body.current.rotation.y = twist;
      // Nghiêng người: hông dịch nhẹ sang bên (bên phải nhân vật là −x). Bước đi: hông dồn sang bên chân trụ; đứng
      // yên lâu thì thỉnh thoảng dồn trọng tâm sang chân này rồi chân kia.
      body.current.position.x = -a.lean * LEAN_HIP + cosP * 0.022 * gaitW + shift * 0.032 * idle;
      // Chân trụ bên nào thì hông bên kia trễ xuống 2–3°; chạy nước rút vào cua thì cả người nghiêng vào tâm cua;
      // bò kiểu rắn thì hông lắc ngược nhịp sống lưng. Chóng mặt thì loạng choạng.
      body.current.rotation.z = cosP * 0.045 * gaitW + shift * 0.035 * idle + a.bank - sinP * 0.07 * crawl * prone * (1 - a.dive) + ((m.dizzy ?? 0) > 0 ? Math.sin(now / 260) * 0.12 : 0);
    }
    const look = Math.max(-1.2, Math.min(1.2, a.pitch));
    const pitch = look + PRONE_TILT * prone;
    if (torso.current) {
      // Ngồi xổm thì lưng khom về trước (đứng yên thẳng lưng hơn cho vững tay ngắm, đi khom thì chúi người tới);
      // ngắm súng trường thì vai trái đưa lên trước; ngắm cao thấp thì lưng cong theo.
      // Thở: ngực phồng (thân ngả nhẹ ra sau) theo nhịp thở; trúng đạn thì giật ngả ra sau.
      torso.current.rotation.x = crouch * (0.14 + 0.26 * walkC) * (1 - aimW * 0.5) - 0.12 * sit - look * 0.25 * aimW - 0.3 * prone + 0.25 * landSq + 0.15 * wind + 0.2 * slide - breath * 0.02 * (1 - go) - a.hit.x * 0.4;
      // Vai vặn ngược chiều hông khi bước (giữ thăng bằng), bớt đi khi đang ngắm. Hông (nhóm riêng) đã xoay +0,08.
      // Chạy thì vai vặn mạnh hơn; đứng yên thì thân xoay nhẹ không đều.
      torso.current.rotation.y = (withGun && !pistol ? -0.22 * aimW - 0.1 * (1 - aimW) : 0) + twist * 0.3 - sinP * (0.1 + 0.08 * runK) * gaitW * (1 - 0.7 * aimW) + idleNoise(tb, 6.1) * 0.035 * idle;
      // Nghiêng người: thân trên ngả quanh eo sang bên (z dương là đỉnh ngả về −x, tức bên phải). Vai giữ ngang
      // (bù phần hông trễ); bò thì sống lưng uốn hình sin theo nhịp tay chân.
      // Đứng dồn trọng tâm: vai nghiêng ngược hông một chút (bù cho thăng bằng).
      torso.current.rotation.z = sinP * 0.03 * gaitW - shift * 0.025 * idle + a.hitZ.x * 0.2 + a.lean * LEAN_TORSO - cosP * 0.036 * gaitW + sinP * 0.16 * crawl * prone;
      torso.current.position.set(0, WAIST_Y, 0);
    }
    if (head.current) {
      // Đầu ngẩng theo hướng nhìn, bù lại độ khom lưng; áp má vào báng khi ngắm súng trường.
      const lean = torso.current ? torso.current.rotation.x : 0;
      head.current.rotation.x = -look * (0.55 + 0.25 * aimW) - lean * 0.85 + (pistol ? 0.02 : 0.3) * aimW - (PRONE_TILT - 0.4) * prone + 0.35 * slide - a.hit.x * 0.3;
      // Đứng yên thì đầu nhìn quanh nhè nhẹ, không đơ một hướng.
      head.current.rotation.y = (torso.current ? -torso.current.rotation.y * 0.8 : 0) + idleNoise(tb + 3.7, 5.3) * 0.1 * idle;
      head.current.rotation.x += idleNoise(tb + 1.3, 4.1) * 0.035 * idle;
      head.current.rotation.z = (withGun && !pistol ? 0.14 * aimW : 0) - a.lean * LEAN_HEAD - a.bank * 0.5;
      head.current.position.z = 0.012 + (pistol ? 0.01 : 0.045) * aimW;
      head.current.position.y = NECK_Y - (pistol ? 0 : 0.045) * aimW;
    }

    // ------------------------------------------------ bụi đất, tia lửa (chỉ khi ở gần, có dò mặt đất: Battleground)
    if (ground && root && camD2 < FX_RANGE * FX_RANGE) {
      const rm = root.matrixWorld.elements;
      const fx = Math.sin(yaw);
      const fz = Math.cos(yaw);
      // Đáp đất mạnh: bụi tung quanh hai bàn chân.
      if (landed > 0.12) kickDust(rm[12]!, rm[13]!, rm[14]!, 3 + Math.round(landed * 7), 0.8 + landed * 2.2);
      const speed = m.speed ?? 0;
      // Trượt: tay quệt đất để lại vệt bụi, sỏi bắn tia lửa; lao người: hai khuỷu tay, ngực cày đất.
      const scraping = (slide > 0.6 && m.sliding) || (m.diving && !m.airborne && a.dive > 0.5);
      if (scraping && speed > 1.5 && now - a.fxAt > 55) {
        a.fxAt = now;
        const hand = m.diving ? foreL.current : withGun ? handL.current : handR.current;
        const hm = hand?.matrixWorld.elements;
        if (hm) {
          kickDust(hm[12]!, rm[13]!, hm[14]!, 1, 0.4, -fx * speed * 0.15, -fz * speed * 0.15, 0.3);
          if (!m.diving && Math.random() < 0.45) scrapeSparks(hm[12]!, rm[13]!, hm[14]!, 2, fx, fz);
        }
        const other = m.diving ? foreR.current : null;
        const om = other?.matrixWorld.elements;
        if (om) kickDust(om[12]!, rm[13]!, om[14]!, 1, 0.4, -fx * speed * 0.15, -fz * speed * 0.15, 0.3);
        // Gót chân duỗi trước cũng cày đất.
        const heel = footL.current?.matrixWorld.elements;
        if (heel && !m.diving) kickDust(heel[12]!, rm[13]!, heel[14]!, 1, 0.5, -fx * speed * 0.2, -fz * speed * 0.2, 0.32);
      }
    }

    // ------------------------------------------------ súng: vị trí cầm, tay ôm súng
    if (gun.current) gun.current.visible = withGun;
    if (withGun && gun.current && torso.current && body.current && armR.current && armL.current && foreR.current && foreL.current) {
      torso.current.updateMatrix();
      _anchor.set(0, SHOULDER_Y, 0).applyMatrix4(torso.current.matrix);
      const sightH = aimLineHeight(gunId, sight);
      // Mắt phải (toạ độ thân) là tâm xoay khi ngắm: đường ngắm luôn đi qua mắt.
      _eye.copy(_anchor).add(_off.set(-0.035, pistol ? 0.22 : 0.14, pistol ? 0.11 : 0.17));
      const runW = a.run * (1 - aimW);
      let rx: number, ry: number, rz: number;
      if (pistol) {
        // Súng lục: hạ nòng trước ngực; ngắm thì duỗi hai tay ra trước mặt.
        _gunPos.copy(_anchor).add(_off.set(-0.06, -0.24, 0.3));
        rx = 0.55 - pitch * 0.5;
        ry = 0.05;
        rz = 0;
        _off.set(0, -sightH - 0.015, 0.44).applyAxisAngle(X_AXIS, -pitch);
      } else {
        // Súng trường: cầm ngang hông chĩa về trước; chạy thì ôm chéo trước ngực; ngắm thì tì báng vào vai.
        _gunPos.copy(_anchor).add(_off.set(lerp(-0.13, -0.08, runW), lerp(-0.22, -0.18, runW), lerp(0.24, 0.18, runW)));
        rx = lerp(0.22 - pitch * 0.55, 0.45, runW);
        ry = lerp(0.14, 0.75, runW);
        rz = lerp(0, 0.25, runW);
        _off.set(0, -sightH - 0.008, Math.max(0.2, stockLength(gunId) - 0.1)).applyAxisAngle(X_AXIS, -pitch);
      }
      _off.add(_eye);
      _gunPos.lerp(_off, aimW);
      _gunQ.setFromEuler(_eul.set(rx, ry, rz));
      _qA.setFromEuler(_eul.set(-pitch, 0, 0));
      _gunQ.slerp(_qA, aimW);
      // Sát tường: súng trường dựng nòng lên trời kéo sát ngực, súng lục chĩa xuống đất ôm trước ngực.
      if (a.wall > 0.01) {
        _off.copy(_anchor).add(pistol ? _t.set(-0.05, -0.3, 0.17) : _t.set(-0.1, -0.1, 0.12));
        _gunPos.lerp(_off, a.wall);
        _qA.setFromEuler(pistol ? _eul.set(1.25, 0.1, 0) : _eul.set(-1.15, 0.3, 0.35));
        _gunQ.slerp(_qA, a.wall);
      }
      // Đi, chạy: súng lắc trong tay theo bước (nghiêng, đảo nòng theo vai vặn, nảy theo nhịp chân), ngắm thì giữ chắc.
      const sway = gaitW * (1 - aimW) * (1 - a.wall);
      if (sway > 0.001) {
        _gunPos.x += sinP * (0.012 + 0.018 * runK) * sway;
        _gunPos.y += Math.cos(2 * (a.phase - shiftP)) * (0.006 + 0.012 * runK) * sway;
        _gunQ.multiply(_qA.setFromAxisAngle(Y_AXIS, sinP * (0.03 + 0.05 * runK) * sway));
        _gunQ.multiply(_qA.setFromAxisAngle(Z_AXIS, sinP * (0.03 + 0.04 * runK) * sway));
      }
      // Đứng yên: nòng trôi nhẹ theo nhịp thở.
      if (idle > 0.001) _gunQ.multiply(_qA.setFromAxisAngle(X_AXIS, breath * 0.012 * idle));
      // Giật: lùi về sau theo nòng, nòng hất lên.
      if (a.kick > 0.001) {
        _gunPos.addScaledVector(_t.set(0, 0, 1).applyQuaternion(_gunQ), -0.04 * a.kick * (pistol ? 0.7 : 1));
        _gunQ.multiply(_qA.setFromAxisAngle(X_AXIS, -(pistol ? 0.16 : 0.07) * a.kick));
      }
      // Rút súng: đưa từ dưới lên, nòng chúc xuống; thay đạn: nghiêng súng lật cửa băng đạn ra ngoài.
      const sw = m.swap ?? 0;
      if (sw > 0.001) {
        _gunPos.y -= 0.28 * sw;
        _gunQ.multiply(_qA.setFromAxisAngle(X_AXIS, 0.9 * sw));
      }
      if (m.reload !== undefined && m.reload >= 0 && m.reload < 1) {
        const cant = Math.sin(Math.min(1, m.reload / 0.9) * Math.PI);
        _gunQ.multiply(_qA.setFromAxisAngle(Z_AXIS, -0.45 * cant));
      }
      // Nghiêng người: súng nghiêng theo vai.
      if (Math.abs(a.lean) > 0.001) _gunQ.premultiply(_qA.setFromAxisAngle(Z_AXIS, a.lean * LEAN_TORSO * 0.6));
      gun.current.position.copy(_gunPos);
      gun.current.quaternion.copy(_gunQ);
      // Tay phải nắm tay cầm, tay trái đỡ ốp lót tay (súng lục thì ôm tay phải). Đổi sang toạ độ thân trên.
      _inv.copy(torso.current.matrix).invert();
      _grip.copy(_gunPos).applyMatrix4(_inv);
      _support.set(...supportOffset(gunId, atts)).applyQuaternion(_gunQ).add(_gunPos).applyMatrix4(_inv);
      // Thay đạn: tay trái rời ốp lót tay xuống hông lấy băng mới rồi đẩy vào; băng cũ biến mất một lúc.
      const r = m.reload;
      const magG = gun.current.getObjectByName("mag");
      if (magG) magG.visible = !(r !== undefined && r > 0.28 && r < 0.62);
      if (r !== undefined && r >= 0 && r < 1) {
        const away = Math.sin(Math.min(1, Math.max(0, (r - 0.12) / 0.66)) * Math.PI);
        _support.lerp(_t.set(0.16, -0.32, 0.1), away * 0.85);
      }
      // Cổ tay lùi khỏi điểm nắm một đoạn theo hướng từ vai tới (lòng bàn tay nằm đúng chỗ cầm).
      _grip.addScaledVector(_t.subVectors(_grip, _shR).normalize(), -0.065);
      _support.addScaledVector(_t.subVectors(_support, _shL).normalize(), -0.06);
      // Khuỷu phải chĩa xuống và ra ngoài (ngắm súng trường thì nâng khuỷu), khuỷu trái chĩa xuống.
      _poleR.set(-0.8, lerp(-1, -0.35, aimW * (pistol ? 0 : 1)), -0.2);
      _poleL.set(0.35, -1, -0.1);
      if (!acting) solveArm(armR.current, foreR.current, _shR, _grip, _poleR);
      solveArm(armL.current, foreL.current, _shL, _support, _poleL);
      if (handR.current) handR.current.rotation.set(0.2, 0, -0.35);
      if (handL.current) handL.current.rotation.set(0.1, 0.4, pistol ? 0.6 : 0.9);
      // Trượt cầm súng: tay phải giữ súng, tay trái buông ốp lót tay chống xuống quệt đất bên hông.
      if (slide > 0.5) {
        armL.current.rotation.set(0.45, 0, 0.6);
        foreL.current.rotation.set(-0.15, 0, 0);
        handL.current?.rotation.set(0.3, 0, 0);
      }
    }
    if (!withGun || acting) {
      if (armR.current && (!withGun || acting)) {
        armR.current.rotation.set(armRx, 0, armRz);
        foreR.current?.rotation.set(-elbowR, 0, 0);
        handR.current?.rotation.set(0, 0, 0);
      }
      if (!withGun && armL.current) {
        armL.current.rotation.set(armLx, 0, armLz);
        foreL.current?.rotation.set(-elbowL, 0, 0);
        handL.current?.rotation.set(0, 0, 0);
      }
    }

    if (butt.current) {
      // Chổng mông: to ra khi leo, lắc qua lắc lại khi đang trèo.
      const wiggle = m.climbing && m.moving ? Math.sin(a.climbPhase * 2) * 0.18 : Math.sin(now / 500) * 0.05 * climb;
      butt.current.scale.setScalar(0.9 + 0.55 * climb);
      butt.current.position.set(wiggle, 0.89, -0.02 - 0.12 * climb);
      butt.current.rotation.z = wiggle * 0.8;
    }
    const t = now / 1000;
    if (stars.current) {
      stars.current.visible = (m.stun ?? 0) > 0;
      stars.current.rotation.y = t * 5;
    }
    if (swirl.current) {
      swirl.current.visible = (m.dizzy ?? 0) > 0 && !((m.stun ?? 0) > 0);
      swirl.current.rotation.y = -t * 7;
    }
  });
  // ------------------------------------------------ vật liệu của người này (dùng chung theo màu)
  const o = opacity;
  const soldier = !!outfit;
  // Lính có xương (MakeHuman): có mô hình thì ẩn phần thân, đầu, quần áo thủ tục; giáp, mũ, ba lô, súng vẫn là hình thủ tục.
  const skin3d = soldier && outfit !== "ghillie" ? tpl : null;
  const real = !!skin3d && skinOn;
  const B = bodyShapes();
  const F = face();
  const shirt = outfit ? camoMat(outfit, "#ffffff", o) : fabricMat("linen", color, o, 0.88);
  const pants = outfit ? camoMat(outfit, "#d6d6d6", o) : fabricMat("canvas", look.pants, o, 0.92);
  useLayoutEffect(() => {
    const rig = rigOf();
    if (!skin3d || !rig) return;
    const groups = {
      body: rig.body, hips: rig.hips, torso: rig.torso, head: rig.head,
      thigh_L: legL.current, shin_L: shinL.current, foot_L: footL.current, thigh_R: legR.current, shin_R: shinR.current, foot_R: footR.current,
      upper_L: armL.current, fore_L: foreL.current, hand_L: handL.current, upper_R: armR.current, fore_R: foreR.current, hand_R: handR.current,
    };
    const off = attachSkin(skin3d, rig.body, groups, PIVOTS, { uniform: shirt, skinTone: look.skin, hairTone: look.hair, hideHair: helmet > 0, opacity: o });
    setSkinOn(true);
    return () => {
      off();
      setSkinOn(false);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [skin3d, shirt, look.skin, look.hair, helmet > 0, o]);
  const skin = skinMat(look.skin, o);
  const hair = mat(look.hair, "fur", o, 0.8);
  // Râu lún phún, đầu cạo: màu da pha màu tóc.
  const stubble = mat(new Color(look.skin).lerp(new Color(look.hair), 0.55).getStyle(), "skin", o, 0.85);
  const glove = mat("#2a2926", "fabric", o, 0.78);
  const boot = soldier ? fabricMat("leather", "#3b3329", o, 0.62) : fabricMat("leather", "#6a4527", o, 0.55);
  const sole = mat("#1b1917", "none", o, 0.95);
  const gear = soldier ? mat(GEAR[outfit] ?? GEAR.woodland!, "fabric", o, 0.9) : fabricMat("leather", "#4f321b", o, 0.6);
  const metal = mat(soldier ? "#3a3a38" : "#a08a55", "metal", o, 0.45, "metal", (m) => (m.metalness = 0.55));
  // Viền áo: khoá kéo sẫm (lính), khuy xương màu ngà (sơ mi).
  const trim = soldier ? mat("#262620", "none", o, 0.6) : mat("#e6dcc4", "none", o, 0.4);
  const eyeWhite = mat("#d8d0c4", "none", o, 0.3);
  const iris = mat(look.eyes, "none", o, 0.15);
  const lip = mat(new Color(look.skin).multiply(new Color(0.9, 0.72, 0.7)).getStyle(), "skin", o, 0.5);
  const band = mat(color, "fabric", o);
  const pad = mat("#262622", "none", o, 0.55);
  const shirtShape = top(soldier ? look.top : "shirt");
  const beltShape = belt(soldier);
  const beard = beardGeometry(look.beard);
  const ghil = outfit === "ghillie" ? ghillie() : null;
  const strandM = strandMat(o);

  /**
   * Cánh tay: tay trên liền cơ vai, khuỷu, cẳng tay, bàn tay (lòng, bốn ngón hai đốt, ngón cái). Lính: áo chiến đấu xắn
   * tay dưới khuỷu hoặc áo khoác dài tay, găng tay; dân thường: sơ mi xắn tay trên khuỷu, tay trần.
   */
  const arm = (side: 1 | -1) => {
    const right = side === -1;
    const sleeveLong = soldier && look.top === "jacket";
    return (
      <group ref={right ? armR : armL} position={[side * SHOULDER_X, SHOULDER_Y, 0]}>
        {real ? null : soldier ? (
          <P g={B.upperSleeve} m={shirt} />
        ) : (
          <>
            <P g={B.upperRolled} m={shirt} />
            <P g={B.upperSkin} m={skin} />
          </>
        )}
        {soldier && !real && side === 1 && <P g={armband()} m={band} />}
        {ghil && <mesh geometry={ghil.arm} material={strandM} castShadow />}
        <group ref={right ? foreR : foreL} position={[0, -UPPER, 0]}>
          {!real && <P g={soldier ? B.elbowSleeve : B.elbowSkin} m={soldier ? shirt : skin} />}
          {real ? null : sleeveLong ? (
            <P g={B.foreSleeve} m={shirt} />
          ) : soldier ? (
            <>
              <P g={B.foreRolled} m={shirt} />
              <P g={B.foreSkinLow} m={skin} />
            </>
          ) : (
            <P g={B.foreSkin} m={skin} />
          )}
          <group ref={right ? handR : handL} position={[0, -FORE, 0]}>
            {!real && <P g={soldier ? (right ? B.gloveR : B.gloveL) : right ? B.handR : B.handL} m={soldier ? glove : skin} />}
            {right && (
              <group ref={knifeR} visible={false} position={[0, -0.075, 0.012]} rotation={[Math.PI / 2 + 0.55, 0, 0]}>
                <KnifeModel opacity={o} />
              </group>
            )}
            {right && throwable && !gunId && (
              // Khí tài to (hộp tiếp đạn, mìn chống tăng) cầm thu nhỏ cho khỏi che cả người.
              <group position={[0, -0.085, 0.02]} scale={throwable === "ammobox" ? 0.55 : throwable === "atmine" ? 0.7 : 1}>
                <ThrowableModel id={throwable} />
              </group>
            )}
            {right && itemInHand && (
              // Cầm trong nắm tay phải: đồ dài chĩa ra trước theo cánh tay, đồ nhỏ nắm gọn.
              <group position={[0, -0.075, 0.01]} rotation={LONG_ITEMS.has(itemInHand) ? [Math.PI / 2 + 0.7, 0, 0] : [Math.PI, 0, 0]}>
                <ItemModel itemId={itemInHand} scale={LONG_ITEMS.has(itemInHand) ? 1 : 0.9} />
              </group>
            )}
          </group>
        </group>
      </group>
    );
  };

  /**
   * Chân: đùi (lính có túi hộp bên hông), gối, cẳng chân, giày. Lính: quần nhét trong giày cổ cao buộc dây, đệm gối;
   * dân thường: quần xắn gấu giữa bắp chân, giày da cổ thấp.
   */
  const leg = (side: 1 | -1) => (
    <group ref={side === 1 ? legL : legR} position={[side * HIP_X, HIP_Y, 0]}>
      {!real && <P g={soldier ? (side === 1 ? B.thighCargoL : B.thighCargoR) : B.thigh} m={pants} />}
      {ghil && <mesh geometry={ghil.thigh} material={strandM} castShadow />}
      <group ref={side === 1 ? shinL : shinR} position={[0, -THIGH, 0]}>
        {real ? null : soldier ? (
          <>
            <P g={B.shinFull} m={pants} />
            <P g={B.kneePad} m={pad} />
          </>
        ) : (
          <>
            <P g={B.shinRolled} m={pants} />
            <P g={B.shinSkin} m={skin} />
          </>
        )}
        <group ref={side === 1 ? footL : footR} position={[0, -SHIN, 0]}>
          {!real && <P g={soldier ? B.bootTall : B.bootLow} m={boot} />}
          {!real && <P g={soldier ? B.soleTall : B.soleLow} m={sole} />}
        </group>
      </group>
    </group>
  );

  const packShape = soldier && look.pack > 0 ? pack(look.pack as 1 | 2 | 3) : null;
  const ruck = !soldier && armor === 0 ? rucksack() : null;

  return (
    <group ref={ref}>
      <group ref={body}>
        {/* Hông, mông (bình thường nằm trong quần, leo cây thì chổng ra), thắt lưng, túi đeo hông và hai chân: xoay riêng
            theo hướng đi, hướng hai bàn chân. */}
        <group ref={hips}>
          {leg(1)}
          {leg(-1)}
          {!real && <P g={B.pelvis} m={pants} />}
          <group ref={butt} position={[0, 0.89, -0.03]}>
            {!real && <P g={B.butt} m={pants} />}
          </group>
          <P g={beltShape.gear} m={gear} />
          <P g={beltShape.metal} m={metal} />
          {soldier && <BeltDangles gear={gear} />}
        </group>
        {/* Nửa thân trên: xoay quanh eo. */}
        <group ref={torso} position={[0, WAIST_Y, 0]}>
          {!real && <P g={shirtShape.cloth} m={shirt} />}
          {!real && <P g={shirtShape.trim} m={trim} t />}
          {soldier && armor === 0 && <P g={chestRig()} m={gear} />}
          {armor > 0 && <VestModel level={armor} opacity={o} />}
          {packShape && (
            <>
              <P g={packShape.gear} m={gear} />
              <P g={packShape.metal} m={sole} />
            </>
          )}
          {/* Balo (chế độ đảo hoang): túi vải bạt, quai da, cuộn chăn trên đỉnh. */}
          {ruck && (
            <>
              <P g={ruck.bag} m={fabricMat("canvas", "#6e5634", o)} />
              <P g={ruck.strap} m={gear} />
              <P g={bedroll()} m={fabricMat("canvas", "#4f6a3a", o)} />
            </>
          )}
          {ghil && <mesh geometry={ghil.torso} material={strandM} castShadow />}
          {soldier && <TorsoDangles armor={armor} pack={look.pack} gear={gear} metal={sole} opacity={o} />}
          {arm(1)}
          {arm(-1)}
          {/* Cổ và đầu: sọ, hàm, mũi, tai, mí mắt (một khối da), mắt, lông mày, môi, tóc, râu. */}
          {!real && <P g={B.neck} m={skin} />}
          <group ref={head} position={[0, NECK_Y, 0]}>
            {real ? (
              // Lính có xương: đầu MakeHuman bám thẳng nhóm `head` (không qua HeadRig: nhóm đó tự liếc nhìn và hiện mí mắt
              // của mặt thủ tục khi chớp). Mũ đặt theo số đo hộp sọ MakeHuman (scripts/assets/soldier_rig.py, đo trong
              // GLB): sọ nhô ra trước hơn hộp sọ thủ tục ~5,5 cm, đỉnh sọ cao 1,763 m (khung đầu: 0,213).
              helmet > 0 && (
                <group position={helmet === 1 ? [0, 0.012, 0.055] : [0, 0.004, 0.055]} scale={helmet === 1 ? 1.03 : 1}>
                  <HelmetModel level={helmet} opacity={o} />
                </group>
              )
            ) : (
              <HeadRig skin={skin} motion={motion}>
                <P g={F.skin} m={skin} />
                <P g={F.eyes} m={eyeWhite} t />
                <P g={F.irises} m={iris} t />
                <P g={F.lips} m={lip} t />
                <P g={F.brows[look.brow] ?? F.brows[0]!} m={hair} t />
                <P g={hairGeometry(look.hairStyle, helmet > 0)} m={look.hairStyle === "shaved" && helmet === 0 ? stubble : hair} />
                {beard && <P g={beard} m={look.beard === "stubble" ? stubble : hair} />}
                {/* Mũ cấp 1 (mũ mềm) nới một chút cho vừa hộp sọ mới. */}
                {helmet > 0 && (
                  <group position={helmet === 1 ? [0, 0.008, 0] : undefined} scale={helmet === 1 ? 1.03 : 1}>
                    <HelmetModel level={helmet} opacity={o} />
                  </group>
                )}
                {ghil && <mesh geometry={ghil.head} material={strandM} castShadow />}
              </HeadRig>
            )}
          </group>
        </group>
        {/* Súng: cầm hai tay (vị trí và hướng đặt mỗi khung hình). */}
        {gunId && (
          <group ref={gun} name="weapon" visible={false}>
            <GunModel weaponId={gunId} sight={sight} atts={atts} skin={gunSkin} opacity={o} />
            <GunSling weaponId={gunId} material={gear} />
          </group>
        )}
        {/* Choáng: sao vàng bay vòng quanh đầu. Chóng mặt: vòng xoáy. */}
        <group ref={stars} position={[0, 2.05, 0]} visible={false}>
          {[0, 1, 2, 3].map((k) => (
            <mesh key={k} position={[Math.cos((k * Math.PI) / 2) * 0.32, Math.sin(k * 1.7) * 0.05, Math.sin((k * Math.PI) / 2) * 0.32]}>
              <octahedronGeometry args={[0.07, 0]} />
              <meshBasicMaterial color="#ffe14d" toneMapped={false} />
            </mesh>
          ))}
        </group>
        <group ref={swirl} position={[0, 2.05, 0]} visible={false}>
          <mesh rotation-x={Math.PI / 2}>
            <torusGeometry args={[0.22, 0.02, 4, 16, Math.PI * 1.5]} />
            <meshBasicMaterial color="#b98cff" toneMapped={false} />
          </mesh>
          <mesh rotation-x={Math.PI / 2} scale={0.55}>
            <torusGeometry args={[0.22, 0.03, 4, 16, Math.PI * 1.5]} />
            <meshBasicMaterial color="#e2cbff" toneMapped={false} />
          </mesh>
        </group>
        {carrying && (
          <group position={[0, 2.0, -0.2]}>
            <mesh castShadow>
              <boxGeometry args={[0.7, 0.4, 0.45]} />
              <meshStandardMaterial color="#7a4a1e" />
            </mesh>
            <mesh position-y={0.2}>
              <boxGeometry args={[0.72, 0.08, 0.47]} />
              <meshStandardMaterial color="#d4a017" emissive="#ffb000" emissiveIntensity={1.4} toneMapped={false} />
            </mesh>
          </group>
        )}
      </group>
    </group>
  );
}

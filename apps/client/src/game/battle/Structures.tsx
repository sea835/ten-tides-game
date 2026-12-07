import { useEffect, useLayoutEffect, useMemo, useRef } from "react";
import { useRapier } from "@react-three/rapier";
import {
  BoxGeometry,
  CanvasTexture,
  Color,
  DoubleSide,
  Euler,
  Matrix4,
  MeshStandardMaterial,
  Quaternion,
  RepeatWrapping,
  NoColorSpace,
  SRGBColorSpace,
  Vector3,
  InstancedBufferAttribute,
  type InstancedMesh,
} from "three";
import { bulletPasses, mapOf, type BattleBox, type BoxMat, type World } from "@tentides/content";
import { FENCE_GROUPS } from "./surface.ts";
import { Wreckage, wreck } from "./Wreckage.tsx";
import { Clutter } from "./Clutter.tsx";
import { Props } from "./Props.tsx";
import type { IslandRoom } from "../../net.ts";

type Collider = ReturnType<ReturnType<typeof useRapier>["world"]["createCollider"]>;
import { Fn, attribute, cameraViewMatrix, cross, float, floor, fract, fwidth, materialColor, materialRoughness, min, mix, normalGeometry, normalWorldGeometry, positionGeometry, positionView, positionWorld, select, sign, smoothstep, texture, uv, vec2, vec3, vec4 } from "three/tsl";
import { detailNoise, detailed, perturb, tintAfter, type DetailKind } from "../textures.ts";
import { slots, wrapSlot, type F, type V2, type V3, type V4 } from "../gpu/slots.ts";
import { hash2 } from "./gpuParticles.ts";
import { useProfile } from "../graphics.ts";
import { assetTexture, assetUniforms } from "../gpu/assets.ts";

// Công trình của bản đồ Battleground: hàng nghìn khối hộp gom theo chất liệu và theo ô đất TILE mét, mỗi nhóm một
// InstancedMesh (vài chục lệnh vẽ cho cả thành phố), màu riêng từng khối. Chia ô để three.js bỏ qua được phần
// thành phố sau lưng hay ngoài vùng bóng đổ (gom cả bản đồ vào một khối thì khung bao phủ hết, lúc nào cũng vẽ
// hết, kể cả vào bản đồ bóng). Va chạm dựng thẳng bằng API của Rapier (nhanh hơn nhiều so với hàng nghìn
// component va chạm của React).

/** Cạnh ô đất gom khối (mét). */
const TILE = 128;

const MAT: Record<BoxMat, { color: string; kind: DetailKind | "none"; roughness: number; metalness?: number; strength?: number }> = {
  concrete: { color: "#a19d95", kind: "rock", roughness: 0.95, strength: 0.18 },
  plaster: { color: "#d8d2c4", kind: "rock", roughness: 0.9, strength: 0.1 },
  brick: { color: "#ffffff", kind: "none", roughness: 0.92 },
  metal: { color: "#8a8f94", kind: "metal", roughness: 0.55, metalness: 0.35, strength: 0.12 },
  container: { color: "#ffffff", kind: "none", roughness: 0.6, metalness: 0.3 },
  wood: { color: "#8a6a44", kind: "wood", roughness: 0.9 },
  stone: { color: "#9a948a", kind: "cliff", roughness: 1, strength: 0.28 },
  sandbag: { color: "#a8966b", kind: "fabric", roughness: 1, strength: 0.25 },
  road: { color: "#e8e0c0", kind: "none", roughness: 0.7 },
  hull: { color: "#6e1f1a", kind: "metal", roughness: 0.6, metalness: 0.3, strength: 0.2 },
  rust: { color: "#6e4a32", kind: "dirt", roughness: 0.9, metalness: 0.2, strength: 0.35 },
  sign: { color: "#ffffff", kind: "none", roughness: 0.6 },
  fence: { color: "#8a8a8a", kind: "none", roughness: 0.5, metalness: 0.6 },
  roof: { color: "#8c4a3a", kind: "rock", roughness: 0.8, strength: 0.15 },
};

function canvasTexture(w: number, h: number, draw: (g: CanvasRenderingContext2D) => void, repeat = true) {
  const c = document.createElement("canvas");
  c.width = w;
  c.height = h;
  draw(c.getContext("2d")!);
  const t = new CanvasTexture(c);
  t.colorSpace = SRGBColorSpace;
  if (repeat) t.wrapS = t.wrapT = RepeatWrapping;
  t.anisotropy = 8;
  return t;
}

/** Vách gạch: hàng gạch so le, mạch vữa sáng. */
function brickTexture() {
  return canvasTexture(256, 256, (g) => {
    g.fillStyle = "#d9d2c5";
    g.fillRect(0, 0, 256, 256);
    for (let row = 0; row < 16; row++) {
      for (let col = -1; col < 9; col++) {
        const x = col * 32 + (row % 2) * 16;
        const shade = 0.8 + Math.random() * 0.35;
        g.fillStyle = `rgb(${Math.round(150 * shade)}, ${Math.round(72 * shade)}, ${Math.round(52 * shade)})`;
        g.fillRect(x + 1, row * 16 + 1, 30, 14);
      }
    }
  });
}

/** Tôn sóng của container: gân dọc sáng tối xen kẽ, vệt gỉ. */
function corrugatedTexture() {
  return canvasTexture(256, 64, (g) => {
    for (let x = 0; x < 256; x++) {
      const v = 190 + Math.round(Math.sin((x / 256) * Math.PI * 32) * 45);
      g.fillStyle = `rgb(${v}, ${v}, ${v})`;
      g.fillRect(x, 0, 1, 64);
    }
    g.globalAlpha = 0.25;
    for (let k = 0; k < 18; k++) {
      g.fillStyle = "#6b3f22";
      g.fillRect(Math.random() * 256, Math.random() * 64, 3 + Math.random() * 10, 2 + Math.random() * 20);
    }
  });
}

/** Mặt đường: nhựa sạn, vạch sơn nằm ở khối riêng. */
function roadTexture() {
  return canvasTexture(64, 64, (g) => {
    g.fillStyle = "#ffffff";
    g.fillRect(0, 0, 64, 64);
  });
}

/** Biển cảnh báo mìn: nền đỏ, đầu lâu, chữ. */
function signTexture() {
  return canvasTexture(
    256,
    160,
    (g) => {
      g.fillStyle = "#c21d17";
      g.fillRect(0, 0, 256, 160);
      g.fillStyle = "#fff";
      g.font = "bold 58px sans-serif";
      g.textAlign = "center";
      g.fillText("☠ MÌN", 128, 78);
      g.font = "bold 26px sans-serif";
      g.fillText("KHÔNG VÀO", 128, 128);
    },
    false,
  );
}

/**
 * Mặt nạ của dây thép gai: mấy sợi ngang có gai, trắng là dây, đen là khoảng trống (dùng làm `alphaMap`, đọc kênh xanh).
 * Màu dây là hằng số của vật liệu, KHÔNG nằm trong ảnh: ảnh nền trong suốt có RGB đen nên lọc mipmap trộn đen vào dây,
 * dây xa ra những dải đen dày (cưa răng) thay vì màu kim loại.
 */
function wireTexture() {
  const t = canvasTexture(256, 256, (g) => {
    g.fillStyle = "#000";
    g.fillRect(0, 0, 256, 256);
    g.scale(2, 4);
    g.strokeStyle = "#fff";
    g.lineWidth = 0.9;
    for (const y of [8, 24, 40, 56]) {
      g.beginPath();
      g.moveTo(0, y);
      for (let x = 0; x <= 128; x += 8) g.lineTo(x, y + Math.sin(x * 0.4) * 1.5);
      g.stroke();
      for (let x = 4; x < 128; x += 16) {
        g.beginPath();
        g.moveTo(x - 3, y - 3);
        g.lineTo(x + 3, y + 3);
        g.moveTo(x + 3, y - 3);
        g.lineTo(x - 3, y + 3);
        g.stroke();
      }
    }
  });
  t.colorSpace = NoColorSpace;
  return t;
}

/**
 * Dán ảnh (gạch, tôn) theo toạ độ thế giới, chiếu ba mặt: khối to nhỏ thế nào gạch cũng đúng cỡ thật, không bị kéo giãn.
 * `scale`: số lần lặp ảnh trên một mét.
 */
function worldMapped(m: MeshStandardMaterial, scale: number) {
  const map = m.map;
  if (!map) return null;
  // Vị trí thế giới (đã tính ma trận instance) và pháp tuyến gốc của khối: quay theo khối, không bị co giãn làm lệch.
  const n = normalWorldGeometry.normalize().abs();
  const uv = select(n.x.greaterThan(n.z).and(n.x.greaterThan(n.y)), positionWorld.zy, select(n.z.greaterThan(n.y), positionWorld.xy, positionWorld.xz));
  // Ảnh lấy theo toạ độ thế giới (không qua UV của khối như materialColor). Màu gốc của chất liệu là hằng số, không
  // tham chiếu vật liệu lúc vẽ vì lượt vẽ bóng đổi sang vật liệu khác, không có thuộc tính màu.
  const tint = vec3(m.color.r, m.color.g, m.color.b);
  const sample = texture(map, uv.mul(scale));
  m.colorNode = vec4(tint.mul(sample.rgb), 1);
  return sample;
}

// ---------------------------------------------------------------------------- bề mặt khối hộp (mức Cao, Trung bình)

/** Mỗi khối hộp đi kèm cỡ (w, h, d) và góc quay: shader biết khoảng cách tới cạnh theo mét và hướng thật của các mặt. */
const BOX_SIZE = "aBoxSize";
const BOX_QUAT = "aBoxQuat";
/** Bề rộng dải vát cạnh giả (mét) và độ nghiêng pháp tuyến ở mép dải. */
const BEVEL = 0.05;

/** Quay véc-tơ `v` theo quaternion `q` (xyz, w). */
const qrot = (q: V4, v: V3): V3 => {
  const t = cross(q.xyz, v).mul(2);
  return v.add(t.mul(q.w)).add(cross(q.xyz, t)) as V3;
};

/** Mọi khối có bề mặt mới đều vát cạnh giả: pháp tuyến nghiêng dần về mép (bắt sáng ở cạnh) mà không thêm đỉnh. */
interface BoxFx {
  /** Sơn, vữa tróc ở mép: màu lộ ra (tuyến tính), mức tróc 0–1. */
  wear?: { color: [number, number, number]; amount: number };
  /** Độ kim loại: lớp sơn / bề mặt nguyên, và chỗ tróc lộ kim loại (nhám giảm theo vết mòn). */
  metal?: { paint: number; bare: number };
}

/**
 * Cạnh khối hộp trong shader (khối instanced hình hộp đơn vị, nhân co giãn theo từng khối): khoảng cách (mét) từ điểm
 * đang tô tới cạnh gần nhất của MẶT đó, và pháp tuyến đã vát về phía cạnh (hệ camera). Cần hai thuộc tính instance
 * `aBoxSize`, `aBoxQuat` (BoxGroup ghi).
 */
function boxEdge(pbr?: Pbr): { dist: F; view: V3 } {
  const p = positionGeometry;
  const n = normalGeometry.abs();
  const size = attribute(BOX_SIZE, "vec3");
  const q = attribute(BOX_QUAT, "vec4");
  // Trục pháp tuyến của mặt thì bỏ (khoảng cách 9 m), hai trục còn lại tính (0,5 - |p|) × cỡ.
  const away = (a: F, k: F, sz: F) => select(a.greaterThan(0.5), float(9), float(0.5).sub(k.abs()).mul(sz)) as F;
  const dx = away(n.x, p.x, size.x);
  const dy = away(n.y, p.y, size.y);
  const dz = away(n.z, p.z, size.z);
  const dist = min(min(dx, dy), dz);
  // Ở xa dải vát nhỏ hơn một điểm ảnh: tắt dần cho khỏi lấp lánh.
  const near = smoothstep(14, 48, positionView.length()).oneMinus();
  const band = (d: F) => float(1).sub(smoothstep(0, BEVEL, d)).mul(near);
  let bent = normalGeometry.add(vec3(sign(p.x).mul(band(dx)), sign(p.y).mul(band(dy)), sign(p.z).mul(band(dz))).mul(1.1)).normalize() as V3;
  // Vân PBR: nghiêng thêm theo normal map trong hệ của khối (trục ảnh = trục mặt, xem boxPbr).
  if (pbr) bent = bent.add(pbr.tangent.mul(pbr.normal.x).add(pbr.bitangent.mul(pbr.normal.y)).mul(pbr.ready)).normalize() as V3;
  const world = qrot(q, bent);
  const view = cameraViewMatrix.mul(vec4(world, 0)).xyz.normalize() as V3;
  return { dist, view };
}

/** Gắn bề mặt mới (vát cạnh, tróc mép, độ kim loại, gân nổi) vào một vật liệu khối hộp. `relief`: độ cao (mét) cho gân nổi. */
function boxFx(m: MeshStandardMaterial, fx: BoxFx, relief?: F, pbr?: Pbr) {
  const { dist: dmin, view: nrm } = boxEdge(pbr);
  const s = slots(m);
  s.normalNode = relief ? perturb(nrm, vec2(relief.dFdx(), relief.dFdy())) : nrm;
  const w = fx.wear;
  if (!w) return;
  // Chỗ tróc: dải sát cạnh, rách mép theo nhiễu thô, rỗ theo nhiễu mịn; xa thì nhạt dần.
  const coarse = detailNoise(positionWorld.mul(2.6));
  const fine = detailNoise(positionWorld.mul(11));
  const far = smoothstep(40, 110, positionView.length()).oneMinus();
  const band = float(1).sub(smoothstep(0, 0.12, dmin.add(coarse.sub(0.5).mul(0.1))));
  const wear = band.mul(smoothstep(0.38, 0.62, fine).mul(0.65).add(0.35)).mul(w.amount).mul(far).clamp(0, 1).toVar("tenWear");
  const k = tintAfter();
  const lit = vec3(w.color[0], w.color[1], w.color[2]).div(k);
  wrapSlot(m, "colorNode", materialColor, (cur) => {
    const c = vec4(cur as V4);
    return vec4(mix(c.rgb, lit, wear), c.a);
  });
  wrapSlot(m, "roughnessNode", materialRoughness, (cur) => mix(cur as F, fx.metal ? float(0.42) : float(1), wear.mul(0.7)));
  if (fx.metal) {
    // Sơn thì phi kim (0,04) tới chỗ tróc lộ thép; thép trần (paint cao) lốm đốm theo nhiễu thô.
    const mottle = fx.metal.paint > 0.3 ? smoothstep(0.4, 0.65, coarse).mul(0.6) : float(0);
    s.metalnessNode = mix(float(fx.metal.paint), float(fx.metal.bare), wear.max(mottle));
  }
}

// ---------------------------------------------------------------------------- vân PBR thật (REALISM-R3-PLAN.md, R3.2)

/**
 * Chất liệu có bộ vân CC0 (id = tên chất liệu, assets/sources.json). Mặc định giữ màu chất liệu / màu riêng từng khối
 * (bản đồ đọc màu để phân biệt nhà cửa), ảnh chỉ góp chi tiết sáng tối quanh màu trung bình của nó. `raw`: dùng màu
 * thật của ảnh (gạch). `keep`: nhân lên màu đang có thay vì thay hẳn (đường: giữ vạch sơn). `top`: bộ vân riêng cho mặt
 * ngửa lên (sàn, mái bằng, mặt tường thành).
 */
const PBR: Partial<Record<BoxMat, { raw?: boolean; keep?: boolean; top?: string }>> = {
  concrete: { top: "concrete_floor" },
  plaster: {},
  brick: { raw: true },
  metal: {},
  container: {},
  wood: {},
  stone: { top: "cobblestone" },
  sandbag: {},
  road: { keep: true },
  hull: {},
  rust: {},
  roof: {},
};

interface Pbr {
  color: V3;
  /** Độ nhám tương đối (1 = độ nhám chất liệu). */
  rough: F;
  ao: F;
  /** Normal map (-1..1) theo trục ảnh, và hai trục ảnh trong hệ của khối. */
  normal: V3;
  tangent: V3;
  bitangent: V3;
  /** 0 khi còn ảnh giữ chỗ, 1 khi có ảnh thật: mọi lớp trộn theo nó, đồ thị shader không đổi khi ảnh về. */
  ready: F;
}

/**
 * Lấy mẫu bộ vân `id` trên mặt khối: toạ độ mét trong hệ đã quay của khối, nên các khối cùng hướng nối liền ảnh, khối
 * xoay thì ảnh xoay theo, không kéo giãn. Ảnh KTX2 gốc ở góc trên (không lật được ảnh nén): trục v đảo dấu cho ảnh
 * đứng thẳng. Màu trung bình lấy ở mip nhỏ nhất (1×1) của chính ảnh, ảnh giữ chỗ cho tỉ lệ 1 (không đổi gì).
 */
function boxPbr(id: string, raw: boolean, top?: string): Pbr {
  const q = attribute(BOX_QUAT, "vec4");
  const lp = qrot(vec4(q.xyz.negate(), q.w), positionWorld);
  const an = normalGeometry.abs();
  const onX = an.x.greaterThan(0.5);
  const onZ = an.z.greaterThan(0.5);
  const X = vec3(1, 0, 0);
  const Y = vec3(0, 1, 0);
  const Z = vec3(0, 0, 1);
  const tangent = select(onX, Z, X);
  const bitangent = select(onX.or(onZ), Y, Z);
  const uv = vec2(lp.dot(tangent), lp.dot(bitangent).negate());
  const layer = (id: string) => {
    const { ready, scale } = assetUniforms(id);
    const uvm = uv.mul(scale);
    const at = (c: "color" | "normal" | "orm") => assetTexture(id, c).sample(uvm) as unknown as V4;
    // Mip 1×1: cùng một điểm ảnh cho mọi điểm tô (toạ độ hằng), đọc gần như miễn phí.
    const mean = (c: "color" | "orm") => assetTexture(id, c).sample(vec2(0.5)).level(float(16)) as unknown as V4;
    const col = at("color");
    const orm = at("orm");
    return {
      color: (raw ? col.rgb : col.rgb.div(mean("color").rgb.max(0.02)).min(3)) as V3,
      rough: orm.g.div(mean("orm").g.max(0.05)) as F,
      ao: orm.r as F,
      normal: at("normal").rgb.mul(2).sub(1) as V3,
      ready: ready as unknown as F,
    };
  };
  const side = layer(id);
  const up = top ? layer(top) : side;
  const isTop = normalGeometry.y.greaterThan(0.5);
  return {
    color: select(isTop, up.color, side.color) as V3,
    rough: select(isTop, up.rough, side.rough) as F,
    ao: select(isTop, up.ao, side.ao) as F,
    normal: select(isTop, up.normal, side.normal) as V3,
    tangent: tangent as V3,
    bitangent: bitangent as V3,
    ready: select(isTop, up.ready, side.ready) as F,
  };
}

/** Gạch xếp so le dựng thẳng trong shader (toạ độ mét trên mặt khối: gạch bắt đầu từ góc, thẳng hàng theo tường dù khối xoay). */
const BRICK_W = 0.26;
const BRICK_H = 0.095;
const MORTAR = 0.013;
const brickPattern = Fn(([c]: [V2]) => {
  const row = floor(c.y.div(BRICK_H));
  const x = c.x.div(BRICK_W).add(fract(row.mul(0.5)));
  const cell = vec2(floor(x), row);
  const f = vec2(fract(x), fract(c.y.div(BRICK_H)));
  // Khoảng cách (mét) tới mạch vữa gần nhất; mạch rộng MORTAR, rìa mềm theo cỡ điểm ảnh (xa thì gộp thành màu trung bình).
  const d = min(min(f.x, f.x.oneMinus()).mul(BRICK_W), min(f.y, f.y.oneMinus()).mul(BRICK_H));
  const aa = fwidth(d).max(0.0015);
  const brick = smoothstep(aa.negate().add(MORTAR * 0.5), aa.add(MORTAR * 0.5), d).toVar("tenBrick");
  const blur = smoothstep(MORTAR * 0.8, MORTAR * 3, aa);
  const cover = mix(brick, float(0.88), blur);
  const r1 = hash2(cell);
  const r2 = hash2(cell.add(vec2(7.3, 1.9)));
  // Gạch đậm nhạt từng viên, ngả cam hay nâu chút; mạch vữa sáng, bẩn theo vệt.
  const clay = vec3(0.34, 0.085, 0.045).mul(r1.mul(0.55).add(0.72)).mul(vec3(1, r2.mul(0.5).add(0.85), r2.mul(0.4).add(0.8)));
  const grime = detailNoise(positionWorld.mul(0.9)).mul(0.45).add(0.78);
  const mortar = vec3(0.64, 0.6, 0.53);
  return vec4(mix(mortar, clay, cover).mul(grime), cover);
});

/** Bề mặt mới theo chất liệu (chỉ khi `Profile.surface`). Chất liệu không có ở đây giữ nguyên như cũ. */
const FX: Partial<Record<BoxMat, BoxFx>> = {
  concrete: { wear: { color: [0.6, 0.58, 0.54], amount: 0.5 } },
  plaster: { wear: { color: [0.3, 0.24, 0.19], amount: 0.65 } },
  brick: { wear: { color: [0.52, 0.42, 0.33], amount: 0.5 } },
  metal: { wear: { color: [0.55, 0.56, 0.58], amount: 0.7 }, metal: { paint: 0.55, bare: 0.92 } },
  container: { wear: { color: [0.55, 0.56, 0.58], amount: 0.85 }, metal: { paint: 0.04, bare: 0.9 } },
  hull: { wear: { color: [0.52, 0.53, 0.55], amount: 0.8 }, metal: { paint: 0.04, bare: 0.9 } },
  wood: { wear: { color: [0.5, 0.36, 0.21], amount: 0.55 } },
  stone: {},
  roof: { wear: { color: [0.36, 0.3, 0.27], amount: 0.5 } },
  // Chỉ để có cỡ / góc quay từng khối cho vân PBR (vát cạnh giả đi kèm).
  sandbag: {},
  rust: {},
  road: {},
};

function makeMaterial(mat: BoxMat, surface: boolean): MeshStandardMaterial {
  const def = MAT[mat];
  const fx = surface ? FX[mat] : undefined;
  // Màu gốc của chất liệu đi theo từng khối (khối có màu riêng thì thay hẳn), không nhân hai lần cho tối đi.
  const m = new MeshStandardMaterial({ color: "#ffffff", roughness: def.roughness, metalness: def.metalness ?? 0 });
  let relief: F | undefined;
  if (mat === "brick") {
    if (fx) {
      // Gạch dựng trong shader: mạch vữa thật, mỗi viên một màu, mạch lõm xuống (gân nổi 8 mm).
      const size = attribute(BOX_SIZE, "vec3");
      const an = normalGeometry.abs();
      const pm = positionGeometry.add(0.5).mul(size);
      const c = select(an.x.greaterThan(0.5), vec2(pm.z, pm.y), select(an.z.greaterThan(0.5), vec2(pm.x, pm.y), vec2(pm.x, pm.z)));
      const b = brickPattern(c);
      m.colorNode = vec4(b.rgb, 1);
      relief = b.a.mul(0.008) as unknown as F;
    } else {
      m.map = brickTexture();
      worldMapped(m, 1 / 2.2);
    }
  }
  if (mat === "container") {
    m.map = corrugatedTexture();
    const sample = worldMapped(m, 1 / 3);
    // Tôn sóng nổi gân thật: ảnh gân sáng tối đọc làm độ cao (3 cm).
    if (fx && sample) relief = sample.r.mul(0.03) as unknown as F;
  }
  // Vân PBR thật (mức có tài nguyên): trộn theo `ready` lên màu / độ nhám / pháp tuyến đang có; hình thủ tục của
  // gạch, tôn (màu và gân nổi) nhạt đi khi ảnh thật về.
  const pc = fx ? PBR[mat] : undefined;
  const pbr = pc ? boxPbr(mat, !!pc.raw, pc.top) : undefined;
  if (pbr) {
    const base = vec4((slots(m).colorNode ?? materialColor) as V4).rgb;
    const real = pc!.keep ? base.mul(pbr.color) : pbr.color;
    m.colorNode = vec4(mix(base, real.mul(pbr.ao), pbr.ready), 1);
    slots(m).roughnessNode = materialRoughness.mul(mix(float(1), pbr.rough, pbr.ready)).clamp(0.04, 1);
    if (relief) relief = relief.mul(pbr.ready.oneMinus()) as F;
  }
  if (fx) boxFx(m, fx, relief, pbr);
  if (mat === "road") m.map = roadTexture();
  if (mat === "sign") m.map = signTexture();
  if (mat === "fence") {
    // Ảnh lặp theo mét dọc hàng rào (UV của khối phủ cả đoạn dài: một ảnh kéo giãn thành dải dày lượn sóng). Trộn trong
    // suốt thay vì cắt ngưỡng: dây mảnh ở xa mờ dần theo mipmap thay vì đứt đoạn, lấp lánh.
    const n = normalWorldGeometry;
    m.opacityNode = texture(wireTexture(), vec2(positionWorld.x.mul(n.z).sub(positionWorld.z.mul(n.x)).div(1.2), uv().y)).g;
    m.transparent = true;
    m.depthWrite = false;
    m.side = DoubleSide;
  }
  if (def.kind === "none") m.userData.detail = "none";
  else detailed(m, def.kind, def.strength);
  return m;
}

/** Ma trận của một khối (quay YXZ như server). */
const euler = new Euler();
const quat = new Quaternion();
const pos = new Vector3();
const scl = new Vector3();
const quat_ = new Quaternion();
export function boxQuaternion(b: BattleBox, out = new Quaternion()) {
  euler.set(b.pitch, b.rot, 0, "YXZ");
  return out.setFromEuler(euler);
}

function BoxGroup({ mat, boxes, ids, material, geometry: shared, surface }: { mat: BoxMat; boxes: BattleBox[]; ids: number[]; material: MeshStandardMaterial; geometry: BoxGeometry; surface: boolean }) {
  const mesh = useRef<InstancedMesh>(null);
  // Bề mặt mới cần cỡ và góc quay của từng khối (thuộc tính instance trên hình): mỗi nhóm một bản hình riêng (24 đỉnh).
  const fx = surface && FX[mat] !== undefined;
  const geometry = useMemo(() => (fx ? shared.clone() : shared), [fx, shared]);
  useEffect(() => () => void (geometry !== shared && geometry.dispose()), [geometry, shared]);
  useLayoutEffect(() => {
    const m = mesh.current;
    if (!m) return;
    const matrix = new Matrix4();
    const color = new Color();
    if (fx) {
      const size = new Float32Array(boxes.length * 3);
      const quat = new Float32Array(boxes.length * 4);
      boxes.forEach((b, i) => {
        size.set([b.w, b.h, b.d], i * 3);
        boxQuaternion(b, quat_).toArray(quat, i * 4);
      });
      geometry.setAttribute(BOX_SIZE, new InstancedBufferAttribute(size, 3));
      geometry.setAttribute(BOX_QUAT, new InstancedBufferAttribute(quat, 4));
    }
    boxes.forEach((b, i) => {
      pos.set(b.x, b.y, b.z);
      scl.set(b.w, b.h, b.d);
      matrix.compose(pos, boxQuaternion(b, quat), scl);
      m.setMatrixAt(i, matrix);
      color.set(b.tint ?? MAT[mat].color);
      m.setColorAt(i, color);
      // Cho Wreckage biết khối này nằm ở đâu để ẩn khi vỡ, sạm màu khi hư.
      wreck.instances[ids[i]!] = { mesh: m, local: i, color: color.clone() };
    });
    m.instanceMatrix.needsUpdate = true;
    if (m.instanceColor) m.instanceColor.needsUpdate = true;
    m.computeBoundingSphere();
  }, [boxes, ids, fx, geometry]);
  const solid = mat !== "road" && mat !== "sign" && mat !== "fence";
  return <instancedMesh ref={mesh} args={[geometry, material, boxes.length]} matrixAutoUpdate={false} castShadow={solid} receiveShadow />;
}

/** Va chạm cho mọi khối đặc (một thân cố định, mỗi khối một hộp va chạm), dựng một lần cho mỗi bản đồ. */
function Colliders({ boxes }: { boxes: readonly BattleBox[] }) {
  const { world, rapier } = useRapier();
  useEffect(() => {
    const body = world.createRigidBody(rapier.RigidBodyDesc.fixed());
    const q = new Quaternion();
    const colliders: (Collider | null)[] = [];
    wreck.colliderBox.clear();
    const make = (i: number) => {
      const b = boxes[i]!;
      boxQuaternion(b, q);
      const desc = rapier.ColliderDesc.cuboid(b.w / 2, b.h / 2, b.d / 2).setTranslation(b.x, b.y, b.z).setRotation({ x: q.x, y: q.y, z: q.z, w: q.w });
      // Hàng rào lưới: chặn người, không chặn đạn (xem BULLET_GROUPS).
      if (bulletPasses(b)) desc.setCollisionGroups(FENCE_GROUPS);
      const c = world.createCollider(desc, body);
      colliders[i] = c;
      wreck.colliderBox.set(c.handle, i);
    };
    boxes.forEach((b, i) => {
      if (b.solid) make(i);
    });
    // Khối vỡ thì gỡ va chạm (đạn, người đi qua chỗ đó; người đứng trên sàn nhà sập thì rơi xuống).
    wreck.removeCollider = (i) => {
      const c = colliders[i];
      if (!c) return;
      wreck.colliderBox.delete(c.handle);
      if (world.getCollider(c.handle)) world.removeCollider(c, true);
      colliders[i] = null;
    };
    wreck.restoreCollider = (i) => {
      if (!colliders[i] && boxes[i]?.solid && world.getRigidBody(body.handle)) make(i);
    };
    return () => {
      wreck.removeCollider = null;
      wreck.restoreCollider = null;
      wreck.colliderBox.clear();
      // Đổi bản đồ thì cả thế giới vật lý bị huỷ trước; chỉ gỡ khi thân vẫn còn trong thế giới.
      if (world.getRigidBody(body.handle)) world.removeRigidBody(body);
    };
  }, [world, rapier, boxes]);
  return null;
}

export function BattleStructures({ room, world }: { room: IslandRoom; world: World }) {
  // Đổi mức đồ hoạ làm đổi đồ thị shader khối hộp: dựng lại cả cụm (vật liệu, nhóm khối) thay vì vá tại chỗ.
  const surface = useProfile().surface;
  return <StructuresInner key={String(surface)} room={room} world={world} surface={surface} />;
}

function StructuresInner({ room, world, surface }: { room: IslandRoom; world: World; surface: boolean }) {
  const map = mapOf(world);
  // Mỗi chất liệu một vật liệu và một hình hộp dùng chung cho mọi ô.
  const materials = useMemo(() => new Map<BoxMat, MeshStandardMaterial>(), []);
  const geometry = useMemo(() => {
    const g = new BoxGeometry(1, 1, 1);
    // Ảnh lặp theo kích thước thật của khối (gạch, tôn không bị kéo giãn): UV nhân theo scale trong shader thì
    // phức tạp; ở đây dựa vào vân chi tiết theo toạ độ thế giới, riêng gạch/tôn chấp nhận giãn theo khối.
    g.userData.smooth = true;
    return g;
  }, []);
  useEffect(
    () => () => {
      // Không xoá khỏi danh sách: StrictMode chạy lại effect mà không dựng lại, vật liệu vẫn được dùng tiếp
      // (three.js tự nạp lại lên GPU khi vẽ).
      for (const m of materials.values()) {
        m.map?.dispose();
        m.dispose();
      }
      geometry.dispose();
    },
    [materials, geometry],
  );
  const groups = useMemo(() => {
    const byKey = new Map<string, { mat: BoxMat; boxes: BattleBox[]; ids: number[] }>();
    wreck.instances = [];
    map.boxes.forEach((b, i) => {
      const key = `${b.mat}:${Math.floor(b.x / TILE)}:${Math.floor(b.z / TILE)}`;
      const group = byKey.get(key);
      if (group) {
        group.boxes.push(b);
        group.ids.push(i);
      } else byKey.set(key, { mat: b.mat, boxes: [b], ids: [i] });
    });
    return [...byKey.entries()];
  }, [map]);
  const materialOf = (mat: BoxMat) => {
    let m = materials.get(mat);
    if (!m) {
      m = makeMaterial(mat, surface);
      materials.set(mat, m);
    }
    return m;
  };
  return (
    <>
      {groups.map(([key, g]) => (
        <BoxGroup key={key} mat={g.mat} boxes={g.boxes} ids={g.ids} material={materialOf(g.mat)} geometry={geometry} surface={surface} />
      ))}
      <Colliders boxes={map.boxes} />
      <Wreckage room={room} world={world} />
      <Props world={world} />
      <Clutter world={world} />
    </>
  );
}

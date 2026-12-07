import {
  Box3,
  BufferAttribute,
  BufferGeometry,
  CanvasTexture,
  DoubleSide,
  Group,
  InstancedMesh,
  LinearMipmapLinearFilter,
  MeshStandardMaterial,
  NoColorSpace,
  RepeatWrapping,
  SRGBColorSpace,
  Vector3,
  type Mesh,
  type Object3D,
  type Texture,
} from "three";
import { cameraViewMatrix, color, diffuseColor, float, fwidth, log2, materialColor, max, normalView, positionViewDirection, texture, transformDirection, uv, vec4 } from "three/tsl";
import type { RootState } from "@react-three/fiber";
import type { WebGPURenderer } from "three/webgpu";
import { wrapSlot, type F, type V2, type V3, type V4 } from "./gpu/slots.ts";
import { assetLevel, loadSprite } from "./gpu/assets.ts";
import { mulberry32, swayMaterial } from "./nature.ts";
import { skyUniforms } from "./Sky.tsx";
import { compile } from "./shaderPrep.ts";

// Lá cây thật: thay khối tròn đặc bằng hàng trăm tấm lá nhỏ (ảnh lá vẽ sẵn có nền trong suốt) xếp thành chùm.
// Pháp tuyến mỗi tấm hướng từ tâm chùm ra ngoài nên cả chùm sáng tối mềm như một khối lá dày, còn mép chùm lởm chởm
// thấy được từng lá. Lá mỏng nên nắng chiếu sau lưng thì lá sáng xanh trong (ánh sáng xuyên lá).
// Ảnh lá vẽ bằng canvas lúc chạy. Mức đồ hoạ có tài nguyên thật: khi tấm lá chụp thật về (assets/sources.json "sprites",
// REALISM-R3-PLAN.md R3.6 đợt 1) thì vẽ lại cùng bố cục bằng lá thật, giữ nguyên Texture (needsUpdate): không dịch lại shader.

function canvas(w: number, h: number) {
  const c = document.createElement("canvas");
  c.width = w;
  c.height = h;
  return { c, g: c.getContext("2d")! };
}

function finish(c: HTMLCanvasElement, repeat = false): Texture {
  const t = new CanvasTexture(c);
  t.colorSpace = SRGBColorSpace;
  t.minFilter = LinearMipmapLinearFilter;
  t.anisotropy = 8;
  if (repeat) t.wrapS = t.wrapT = RepeatWrapping;
  return t;
}

/** Màu lá nhạt (màu thật nhân thêm màu của từng cây); `v` 0..1 là độ sáng tối của từng lá. */
function leafColor(rand: () => number, v = rand()) {
  const h = 78 + rand() * 30;
  const s = 28 + rand() * 22;
  const l = 58 + v * 32;
  return `hsl(${h}, ${s}%, ${l}%)`;
}

/** Một chiếc lá: hình thoi thuôn hai đầu, gân giữa sẫm hơn. */
function drawLeaf(g: CanvasRenderingContext2D, x: number, y: number, len: number, width: number, angle: number, fill: string) {
  g.save();
  g.translate(x, y);
  g.rotate(angle);
  g.beginPath();
  g.moveTo(0, 0);
  g.quadraticCurveTo(len * 0.35, -width, len, 0);
  g.quadraticCurveTo(len * 0.35, width, 0, 0);
  g.fillStyle = fill;
  g.fill();
  g.strokeStyle = "rgba(40, 60, 20, 0.35)";
  g.lineWidth = Math.max(1, width * 0.12);
  g.beginPath();
  g.moveTo(0, 0);
  g.lineTo(len * 0.92, 0);
  g.stroke();
  g.restore();
}

let cache: Record<string, Texture> = {};

type Sprites = { image: ImageBitmap | HTMLCanvasElement; dark: HTMLCanvasElement; rects: [number, number, number, number][] };
const spriteSheets = new Map<string, Promise<Sprites | null>>();
/** Tấm lá thật kèm bản tối (cùng alpha) để phủ lên lá phía sau; null khi tắt / không có / lỗi. */
function sprites(id: string): Promise<Sprites | null> {
  let p = spriteSheets.get(id);
  if (!p) {
    p = loadSprite(id).then((s) => {
      if (!s) return null;
      const { c, g } = canvas(s.image.width, s.image.height);
      g.drawImage(s.image, 0, 0);
      g.globalCompositeOperation = "source-atop";
      g.fillStyle = "rgb(20, 30, 10)";
      g.fillRect(0, 0, c.width, c.height);
      return { ...s, dark: c };
    });
    spriteSheets.set(id, p);
  }
  return p;
}

/** Vẽ lại `tex` bằng lá thật khi tấm `id` về (giữ bản canvas nếu tắt / lỗi). */
function upgrade(tex: Texture, id: string, paint: (g: CanvasRenderingContext2D, s: Sprites) => void) {
  if (assetLevel() === "off") return;
  void sprites(id).then((s) => {
    if (!s) return;
    const c = tex.image as HTMLCanvasElement;
    const g = c.getContext("2d")!;
    g.clearRect(0, 0, c.width, c.height);
    paint(g, s);
    tex.needsUpdate = true;
  });
}

/**
 * Một mảnh lá thật `k`: cuống ở (x, y), dài `len` theo góc `angle`, bề ngang theo tỉ lệ ảnh × `widen`. `shade` 0..1: phủ
 * bản tối (lá khuất).
 */
function drawSprite(g: CanvasRenderingContext2D, s: Sprites, k: number, x: number, y: number, len: number, angle: number, shade: number, widen = 1) {
  const [sx, sy, sw, sh] = s.rects[k % s.rects.length]!;
  const h = ((len * sh) / sw) * widen;
  g.save();
  g.translate(x, y);
  g.rotate(angle);
  g.drawImage(s.image, sx, sy, sw, sh, 0, -h / 2, len, h);
  if (shade > 0) {
    g.globalAlpha = shade;
    g.drawImage(s.dark, sx, sy, sw, sh, 0, -h / 2, len, h);
  }
  g.restore();
}

/** Chùm lá cây rừng: vài chục lá bầu dục chồng lên nhau, toả ra từ các cuống. */
export function leafClusterTexture(): Texture {
  if (cache.cluster) return cache.cluster;
  const S = 512;
  const { c, g } = canvas(S, S);
  const rand = mulberry32(5);
  // Lá phía sau tối hơn, lá phía trước sáng hơn.
  for (let i = 0; i < 70; i++) {
    const a = rand() * Math.PI * 2;
    const r = Math.sqrt(rand()) * S * 0.3;
    const x = S / 2 + Math.cos(a) * r;
    const y = S / 2 + Math.sin(a) * r;
    const len = S * (0.16 + rand() * 0.1);
    drawLeaf(g, x, y, len, len * (0.28 + rand() * 0.12), a + (rand() - 0.5) * 1.2, leafColor(rand, i / 70));
  }
  const tex = (cache.cluster = finish(c));
  upgrade(tex, "leaves", (g, s) => {
    const rand = mulberry32(5);
    for (let i = 0; i < 64; i++) {
      const a = rand() * Math.PI * 2;
      const r = Math.sqrt(rand()) * S * 0.3;
      const k = Math.floor(rand() * s.rects.length);
      // Lá tim (ảnh gần vuông) ngắn hơn lá bầu dục cho cùng diện tích.
      const [, , sw, sh] = s.rects[k]!;
      const len = S * (0.17 + rand() * 0.1) * (sh / sw > 0.6 ? 0.75 : 1);
      drawSprite(g, s, k, S / 2 + Math.cos(a) * r, S / 2 + Math.sin(a) * r, len, a + (rand() - 0.5) * 1.2, (1 - i / 64) * 0.45);
    }
  });
  return tex;
}

/**
 * Tàu lá kép (dừa, dương xỉ): trục u chạy dọc sống lá (0 gốc, 1 ngọn), trục v ngang (0.5 là sống lá).
 * Lá chét mọc xiên hai bên, dài ở giữa, ngắn ở gốc và ngọn.
 */
export function frondTexture(): Texture {
  if (cache.frond) return cache.frond;
  const W = 512;
  const H = 128;
  const { c, g } = canvas(W, H);
  const rand = mulberry32(9);
  for (let x = 12; x < W - 6; x += 5) {
    const t = x / W;
    const env = Math.sin(Math.PI * Math.min(1, t * 1.05)) * (0.85 + rand() * 0.25);
    for (const side of [-1, 1]) {
      if (rand() < 0.06) continue; // lá chét gãy rụng
      const len = H * 0.5 * env;
      // Lá chét: dải mảnh xiên về phía ngọn.
      const tipX = x + len * (0.45 + rand() * 0.2);
      const tipY = H / 2 + side * len * 0.95;
      g.beginPath();
      g.moveTo(x - 2, H / 2);
      g.quadraticCurveTo(x + len * 0.15, H / 2 + side * len * 0.55, tipX, tipY);
      g.quadraticCurveTo(x + len * 0.3, H / 2 + side * len * 0.4, x + 3, H / 2);
      g.fillStyle = leafColor(rand);
      g.fill();
    }
  }
  // Sống lá.
  const spine = (g: CanvasRenderingContext2D) => {
    g.strokeStyle = "hsl(60, 30%, 62%)";
    g.lineCap = "round";
    for (let x = 0; x < W; x += 16) {
      g.lineWidth = 5 * (1 - x / W) + 1.5;
      g.beginPath();
      g.moveTo(x, H / 2);
      g.lineTo(x + 17, H / 2);
      g.stroke();
    }
  };
  spine(g);
  const tex = (cache.frond = finish(c));
  // Lá chét thật: lá cỏ dài (bề ngang nới gấp đôi cho tàu lá không thưa khi ở xa), cùng đường bao như bản vẽ.
  upgrade(tex, "blades", (g, s) => {
    const rand = mulberry32(9);
    for (let x = 12; x < W - 6; x += 5) {
      const env = Math.sin(Math.PI * Math.min(1, (x / W) * 1.05)) * (0.85 + rand() * 0.25);
      for (const side of [-1, 1]) {
        if (rand() < 0.06) continue;
        const len = H * 0.5 * env;
        const dx = len * (0.45 + rand() * 0.2);
        const dy = side * len * 0.95;
        drawSprite(g, s, Math.floor(rand() * 3), x - 2, H / 2, Math.hypot(dx, dy), Math.atan2(dy, dx), rand() * 0.35, 2.2);
      }
    }
    spine(g);
  });
  return tex;
}

/** Lá chuối: phiến lá rộng, gân song song xiên, mép rách từng đường. u dọc lá, v ngang lá. */
export function broadLeafTexture(): Texture {
  if (cache.broad) return cache.broad;
  const W = 512;
  const H = 256;
  const { c, g } = canvas(W, H);
  const rand = mulberry32(13);
  g.beginPath();
  g.moveTo(0, H / 2);
  for (let x = 0; x <= W; x += 8) {
    const t = x / W;
    const w = Math.sin(Math.PI * Math.min(1, 0.12 + t * 0.9)) * H * 0.47;
    g.lineTo(x, H / 2 - w);
  }
  for (let x = W; x >= 0; x -= 8) {
    const t = x / W;
    const w = Math.sin(Math.PI * Math.min(1, 0.12 + t * 0.9)) * H * 0.47;
    g.lineTo(x, H / 2 + w);
  }
  g.closePath();
  const grad = g.createLinearGradient(0, 0, 0, H);
  grad.addColorStop(0, "hsl(88, 40%, 70%)");
  grad.addColorStop(0.5, "hsl(92, 38%, 84%)");
  grad.addColorStop(1, "hsl(88, 40%, 70%)");
  g.fillStyle = grad;
  g.fill();
  // Gân lá song song xiên ra mép.
  g.strokeStyle = "rgba(60, 90, 30, 0.22)";
  g.lineWidth = 1.5;
  for (let x = 0; x < W; x += 6) {
    g.beginPath();
    g.moveTo(x, H / 2);
    g.lineTo(x + 40, 0);
    g.moveTo(x, H / 2);
    g.lineTo(x + 40, H);
    g.stroke();
  }
  // Mép lá rách theo gân: xoá những vệt mảnh từ mép vào.
  g.globalCompositeOperation = "destination-out";
  for (let i = 0; i < 26; i++) {
    const x = 60 + rand() * (W - 80);
    const top = rand() < 0.5;
    const depth = H * (0.15 + rand() * 0.3);
    g.lineWidth = 2 + rand() * 3;
    g.beginPath();
    g.moveTo(x + depth * 0.4, top ? 0 : H);
    g.lineTo(x, top ? depth : H - depth);
    g.stroke();
  }
  g.globalCompositeOperation = "source-over";
  // Sống lá.
  g.strokeStyle = "hsl(70, 35%, 78%)";
  g.lineWidth = 7;
  g.beginPath();
  g.moveTo(0, H / 2);
  g.lineTo(W, H / 2);
  g.stroke();
  cache.broad = finish(c);
  return cache.broad;
}

/**
 * Vân dọc lá cỏ (Grass.tsx, cỏ bụi Vegetation): u ngang lá, v dọc lá. Giá trị thô (không đổi hệ màu), trung bình 0,8:
 * chỗ dùng lấy `bladeShade` (1 = không đổi). Trước khi lá thật về (hay khi tắt) là màu phẳng 0,8.
 */
export function grassBladeTexture(): Texture {
  if (cache.blade) return cache.blade;
  const { c, g } = canvas(32, 256);
  const flat = (g: CanvasRenderingContext2D) => {
    g.fillStyle = "rgb(204, 204, 204)";
    g.fillRect(0, 0, 32, 256);
  };
  flat(g);
  const tex = (cache.blade = finish(c));
  tex.colorSpace = NoColorSpace;
  upgrade(tex, "blades", (g, s) => {
    // Dải giữa lá (bỏ mép), gần hết chiều dài, dựng đứng, gốc ở dưới; nền phẳng lót chỗ lá thon (không ra vệt đen).
    flat(g);
    const [sx, sy, sw, sh] = s.rects[0]!;
    g.save();
    g.translate(0, 256);
    g.rotate(-Math.PI / 2);
    g.drawImage(s.image, sx + sw * 0.02, sy + sh * 0.3, sw * 0.9, sh * 0.4, 0, 0, 256, 32);
    g.restore();
  });
  return tex;
}

/** Hệ số nhân màu từ vân lá cỏ tại `at` (UV lá): lá thật gần như một màu, sọc dọc mờ, nên nới tương phản 2,5 lần. */
export function bladeShade(at: V2): V3 {
  const t = (texture(grassBladeTexture(), at) as unknown as V4).rgb;
  return t.mul(1 / 0.8).sub(1).mul(2.5).add(1).max(0.3) as V3;
}

/** Số khóm vẽ cạnh nhau trên ảnh khóm cỏ (`grassTuftTexture`): u của mỗi tấm chọn một khóm. */
export const TUFTS = 4;
const TUFT_W = 256;
const TUFT_H = 512;

/**
 * Khóm cỏ: vài chục lá cỏ mọc từ đáy giữa toả lên, `TUFTS` khóm cạnh nhau (mỗi khóm 256 × 512, u trái → phải, v gốc → ngọn).
 * Cỏ bụi (Vegetation) và thảm cỏ (Grass.tsx) vẽ tấm cắt alpha theo ảnh này: một tấm ra cả chục lá mảnh, thay dải tam giác
 * to bản trông như nhựa. Màu nhạt (nhân màu từng khóm), lá khuất tối hơn, ~1/7 số lá úa vàng. Lá thật (tấm `blades`) về thì
 * vẽ lại cùng bố cục.
 */
export function grassTuftTexture(): Texture {
  if (cache.tuft) return cache.tuft;
  const { c, g } = canvas(TUFT_W * TUFTS, TUFT_H);
  const rand = mulberry32(31);
  // [x gốc, góc so với phương đứng (dương: ngả phải), dài, độ tối, úa]; lá khuất (tối) vẽ trước.
  const blades: [number, number, number, number, boolean][] = [];
  for (let k = 0; k < TUFTS; k++) {
    const mid = k * TUFT_W + TUFT_W / 2;
    const n = 34;
    for (let i = 0; i < n; i++) {
      const off = rand() * 2 - 1;
      const x = mid + off * TUFT_W * 0.28;
      const len = TUFT_H * (0.38 + 0.6 * rand() ** 0.7);
      // Ngọn trong ô (không lấn sang khóm bên cạnh), lá ngoài ngả ra ngoài nhiều hơn.
      const tip = mid + Math.max(-1, Math.min(1, off * 0.7 + (rand() - 0.5) * 0.9)) * TUFT_W * 0.44;
      blades.push([x, Math.atan2(tip - x, len), len, i < n * 0.4 ? 0.15 + rand() * 0.3 : rand() * 0.12, rand() < 0.14]);
    }
  }
  for (const [x, a, len, shade, dry] of blades) {
    const w = 4 + (len / TUFT_H) * 6;
    const bend = Math.sign(a) * len * 0.05;
    g.save();
    g.translate(x, TUFT_H);
    g.rotate(a);
    g.beginPath();
    g.moveTo(-w / 2, 0);
    g.quadraticCurveTo(-w * 0.45, -len * 0.6, bend, -len);
    g.quadraticCurveTo(w * 0.45, -len * 0.6, w / 2, 0);
    g.closePath();
    const l = 74 - shade * 45 + rand() * 8;
    g.fillStyle = dry ? `hsl(48, 40%, ${l + 6}%)` : `hsl(${78 + rand() * 20}, 28%, ${l}%)`;
    g.fill();
    g.restore();
  }
  const tex = (cache.tuft = finish(c));
  upgrade(tex, "blades", (g, s) => {
    // Bản úa: phủ màu rơm (cùng alpha) lên tấm lá.
    const { c: dc, g: dg } = canvas(s.image.width, s.image.height);
    dg.drawImage(s.image, 0, 0);
    dg.globalCompositeOperation = "source-atop";
    dg.globalAlpha = 0.6;
    dg.fillStyle = "rgb(222, 196, 120)";
    dg.fillRect(0, 0, dc.width, dc.height);
    const dryS = { ...s, image: dc };
    const r = mulberry32(37);
    for (const [x, a, len, shade, dry] of blades) drawSprite(g, dry ? dryS : s, Math.floor(r() * 3), x, TUFT_H, len, a - Math.PI / 2, shade, 0.32);
  });
  return tex;
}

/**
 * Màu + alpha khóm cỏ tại `at` (0..1 trên cả ảnh), màu chia 0,8 (1 = giữ màu cây). Alpha nới theo mức mip: lá mảnh lọc nhỏ
 * dần trong suốt, không nới thì cỏ ở xa biến mất khi cắt alpha.
 */
export function tuftSample(at: V2): V4 {
  const t = texture(grassTuftTexture(), at) as unknown as V4;
  const px = max(fwidth(at.x).mul(TUFT_W * TUFTS), fwidth(at.y).mul(TUFT_H));
  const level: F = log2(max(px, float(1)));
  return vec4(t.rgb.mul(1 / 0.8), t.a.mul(level.mul(0.45).add(1)));
}

/** Tô khóm cỏ (`tuftSample` theo UV) lên vật liệu cỏ: nhân màu, lấy alpha để cắt (alphaTest của vật liệu). */
export function tuftDetail<M extends MeshStandardMaterial>(m: M): M {
  const s = tuftSample(uv() as unknown as V2);
  wrapSlot(m, "colorNode", materialColor, (cur) => {
    const c = vec4(cur as V4);
    return vec4(c.rgb.mul(s.rgb), c.a.mul(s.a));
  });
  return m;
}

/** Nhân vân lá cỏ thật lên màu lá cỏ có UV (u ngang, v dọc lá); mức không có tài nguyên thì để nguyên. */
export function bladeDetail<M extends MeshStandardMaterial>(m: M): M {
  if (assetLevel() === "off") return m;
  const shade = bladeShade(uv() as unknown as V2);
  wrapSlot(m, "colorNode", materialColor, (cur) => {
    const c = vec4(cur as V4);
    return vec4(c.rgb.mul(shade), c.a);
  });
  return m;
}

// ---------------------------------------------------------------------------- vật liệu

/**
 * Vật liệu lá: cắt theo nền trong suốt của ảnh (alphaTest, đổ bóng đúng hình lá), vẽ hai mặt, lay theo gió,
 * và sáng lên khi nhìn ngược về phía mặt trời (ánh sáng xuyên qua phiến lá mỏng).
 */
export function leafMaterial(map: Texture, sway: number, from = 0, translucency = 0.55): MeshStandardMaterial {
  const m = swayMaterial({ map, alphaTest: 0.45, side: DoubleSide, roughness: 0.72, metalness: 0 }, sway, from, false);
  const { uSunDir, uSunColor, uNight } = skyUniforms;
  // Nhìn về phía mặt trời qua tán lá: ánh nắng xuyên phiến lá thành xanh vàng trong. Cộng như phát sáng: không
  // nhân với bóng đổ, đúng như bản cũ cộng thẳng vào ánh sáng khuếch tán trực tiếp.
  const sunView = transformDirection(uSunDir, cameraViewMatrix);
  const back = positionViewDirection.dot(sunView).max(0).pow(3);
  const wrap = normalView.dot(sunView).mul(0.5).add(0.5);
  const glow = back.mul(translucency).add(wrap.oneMinus().mul(0.12)).mul(uNight.oneMinus());
  wrapSlot(m, "emissiveNode", color(0, 0, 0), (cur) => (cur as V3).add(diffuseColor.rgb.mul(uSunColor).mul(glow)));
  // Không phủ vân chi tiết lên lá đã có ảnh.
  m.userData.detail = "none";
  return m;
}

// ---------------------------------------------------------------------------- thẻ cây cỏ thật (R3.6 đợt 3)

/** Một thẻ trên tấm: `uv` [u0, v0, u1, v1] (v0 là đáy thẻ), `aspect` = cao / rộng. Gốc cây ở đáy giữa thẻ. */
export interface Card {
  uv: [number, number, number, number];
  aspect: number;
}

/**
 * Tấm thẻ cây cỏ thật `id` (assets/sources.json "cards": ảnh cây cắt alpha lấy từ gói BlendSwap CC0) thành Texture để vẽ
 * tấm cắt alpha; null khi tắt / lỗi / chưa có tấm (chỗ dùng giữ hình thủ tục). Texture là của người gọi (dispose khi bỏ).
 */
export async function cardSheet(id: string): Promise<{ texture: Texture; cards: Card[] } | null> {
  const s = await loadSprite(id);
  if (!s) return null;
  const { width: W, height: H } = s.image;
  const { c, g } = canvas(W, H);
  g.drawImage(s.image, 0, 0);
  // Canvas lật dọc khi nạp (flipY): v = 0 ở đáy ảnh.
  const texture = finish(c);
  texture.name = id;
  return { texture, cards: s.rects.map(([x, y, w, h]) => ({ uv: [x / W, 1 - (y + h) / H, (x + w) / W, 1 - y / H], aspect: h / w })) };
}

/**
 * Cây thẻ: `n` tấm đứng cắt chéo nhau quanh trục đứng, gốc ở y = 0 (chìm 3 cm), rộng ≤ `width`, cao ≤ `height` theo tỉ lệ
 * ảnh. Pháp tuyến hướng lên như cỏ: thẻ vẽ hai mặt, mặt nào cũng sáng đều, màu đã có sẵn bóng đổ trong ảnh.
 */
export function cardCross(card: Card, width: number, height: number, n: number): BufferGeometry {
  const w = Math.min(width, height / card.aspect);
  const h = w * card.aspect;
  const [u0, v0, u1, v1] = card.uv;
  const pos: number[] = [];
  const uv: number[] = [];
  const index: number[] = [];
  for (let k = 0; k < n; k++) {
    const a = (k / n) * Math.PI + 0.3;
    const dx = (Math.cos(a) * w) / 2;
    const dz = (Math.sin(a) * w) / 2;
    const first = pos.length / 3;
    pos.push(-dx, -0.03, -dz, dx, -0.03, dz, dx, h, dz, -dx, h, -dz);
    uv.push(u0, v0, u1, v0, u1, v1, u0, v1);
    index.push(first, first + 1, first + 2, first, first + 2, first + 3);
  }
  const g = new BufferGeometry();
  g.setAttribute("position", new BufferAttribute(new Float32Array(pos), 3));
  g.setAttribute("uv", new BufferAttribute(new Float32Array(uv), 2));
  const normals = new Float32Array(pos.length);
  for (let i = 1; i < normals.length; i += 3) normals[i] = 1;
  g.setAttribute("normal", new BufferAttribute(normals, 3));
  g.setIndex(index);
  g.computeBoundingSphere();
  g.userData.smooth = true;
  return g;
}

/** Dịch sẵn shader của các biến thể (bản instanced, có bóng, lúc còn ẩn) để bật giữa trận không khựng. */
export async function warmVariants(get: () => RootState, variants: FoliageVariant[]): Promise<void> {
  const { gl, camera, scene } = get();
  const warm = new Group();
  for (const v of variants) {
    const m = new InstancedMesh(v.geometry, v.material, 1);
    m.castShadow = m.receiveShadow = true;
    warm.add(m);
  }
  scene.add(warm);
  // Lượt dịch bị huỷ (đổi bản đồ / pha trận) thì thôi: shader dịch ở lần vẽ đầu, chỉ khựng một nhịp.
  await compile(gl as unknown as WebGPURenderer, warm, camera, scene)
    .catch(() => undefined)
    .finally(() => scene.remove(warm));
}

/**
 * Các biến thể thẻ của tấm `id` (mỗi thẻ một hình do `shape` dựng, chung một vật liệu lá của tấm), đã dịch sẵn shader.
 * `texture` của người gọi (dispose khi bỏ). null khi tắt / lỗi.
 */
export async function cardVariants(
  get: () => RootState,
  id: string,
  sway: number,
  translucency: number,
  shape: (c: Card) => BufferGeometry,
): Promise<{ variants: FoliageVariant[]; texture: Texture } | null> {
  const sheet = await cardSheet(id);
  if (!sheet) return null;
  const material = leafMaterial(sheet.texture, sway, 0, translucency);
  const variants = sheet.cards.map((c) => ({ geometry: shape(c), material }));
  await warmVariants(get, variants);
  return { variants, texture: sheet.texture };
}

// ---------------------------------------------------------------------------- mô hình thật (R3.6 đợt 2)

export interface FoliageVariant {
  geometry: BufferGeometry;
  material: MeshStandardMaterial;
}

/**
 * Các cây trong một mô hình GLB cây cỏ (gói Poly Haven: mỗi lưới một cây): lưới chuyển về Float32 theo mét (áp ma trận
 * node: meshopt lượng tử hoá vị trí; gió tính theo độ cao hình học nên phải đúng mét), gốc ở giữa đáy, co ngang `wide`
 * và co đứng cho cây cao nhất gói bằng `height` mét.
 * Một vật liệu lá của game cho cả gói (gió, xuyên sáng, cắt theo alpha) dùng ảnh của mô hình.
 */
export function foliageVariants(scene: Object3D, wide: number, height: number, sway: number, translucency: number): FoliageVariant[] {
  scene.updateMatrixWorld(true);
  const meshes: Mesh[] = [];
  scene.traverse((o) => void ((o as Mesh).isMesh && meshes.push(o as Mesh)));
  const src = meshes[0]?.material as MeshStandardMaterial | undefined;
  if (!src?.map) return [];
  const material = leafMaterial(src.map, sway, 0, translucency);
  if (src.normalMap) material.normalMap = src.normalMap;
  const box = new Box3();
  const c = new Vector3();
  const geos = meshes.map((mesh) => {
    const g = new BufferGeometry();
    for (const name of ["position", "normal", "uv"]) {
      const a = mesh.geometry.getAttribute(name);
      if (!a) continue;
      const arr = new Float32Array(a.count * a.itemSize);
      for (let i = 0; i < a.count; i++) for (let k = 0; k < a.itemSize; k++) arr[i * a.itemSize + k] = a.getComponent(i, k);
      g.setAttribute(name, new BufferAttribute(arr, a.itemSize));
    }
    if (mesh.geometry.index) g.setIndex(mesh.geometry.index.clone());
    g.applyMatrix4(mesh.matrixWorld);
    box.setFromBufferAttribute(g.getAttribute("position") as BufferAttribute).getCenter(c);
    g.translate(-c.x, -box.min.y, -c.z);
    return { g, h: box.max.y - box.min.y };
  });
  const k = height / Math.max(...geos.map((x) => x.h), 1e-3);
  return geos.map(({ g }) => {
    g.scale(wide, k, wide);
    g.computeVertexNormals();
    g.computeBoundingSphere();
    // Giữ pháp tuyến vừa tính (bộ làm mịn của textures.ts bỏ qua).
    g.userData.smooth = true;
    return { geometry: g, material };
  });
}

// ---------------------------------------------------------------------------- hình khối

type Blob = [number, number, number, number];
const UP_BIAS = new Vector3(0, 0.35, 0);

/**
 * Chùm lá: rải `density` tấm lá cho mỗi m² bề mặt các khối cầu `blobs` [x, y, z, bán kính], mỗi tấm vuông cạnh
 * `card`, xoay ngẫu nhiên, nằm dày ở vỏ ngoài. Pháp tuyến hướng từ tâm khối ra (nghiêng lên trời một chút).
 */
export function leafCluster(blobs: Blob[], density: number, card: number, seed: number): BufferGeometry {
  const rand = mulberry32(seed);
  const pos: number[] = [];
  const nor: number[] = [];
  const uv: number[] = [];
  const idx: number[] = [];
  const p = new Vector3();
  const n = new Vector3();
  const a = new Vector3();
  const b = new Vector3();
  const tmp = new Vector3();
  for (const [cx, cy, cz, r] of blobs) {
    const count = Math.max(6, Math.round(4 * Math.PI * r * r * density));
    for (let k = 0; k < count; k++) {
      // Điểm trên vỏ khối cầu, lún vào trong một chút.
      n.set(rand() * 2 - 1, rand() * 2 - 1, rand() * 2 - 1);
      if (n.lengthSq() < 1e-4) n.set(0, 1, 0);
      n.normalize();
      const depth = 0.55 + 0.45 * Math.sqrt(rand());
      p.set(cx, cy, cz).addScaledVector(n, r * depth);
      // Mặt tấm lá: nghiêng ngẫu nhiên quanh hướng pháp tuyến để nhìn từ đâu cũng thấy lá.
      tmp.set(rand() * 2 - 1, rand() * 2 - 1, rand() * 2 - 1).normalize();
      a.crossVectors(n, tmp).normalize();
      b.crossVectors(n, a).normalize();
      const twist = rand() * 0.9;
      a.addScaledVector(n, twist).normalize();
      const s = card * (0.75 + rand() * 0.5) * 0.5;
      const base = pos.length / 3;
      const normal = tmp.copy(n).add(UP_BIAS).normalize();
      for (const [su, sv] of [[-1, -1], [1, -1], [1, 1], [-1, 1]] as const) {
        pos.push(p.x + (a.x * su + b.x * sv) * s, p.y + (a.y * su + b.y * sv) * s, p.z + (a.z * su + b.z * sv) * s);
        nor.push(normal.x, normal.y, normal.z);
      }
      // Lật ảnh ngẫu nhiên để các tấm không giống hệt nhau.
      const flip = rand() < 0.5;
      uv.push(flip ? 1 : 0, 0, flip ? 0 : 1, 0, flip ? 0 : 1, 1, flip ? 1 : 0, 1);
      idx.push(base, base + 1, base + 2, base, base + 2, base + 3);
    }
  }
  const g = new BufferGeometry();
  g.setAttribute("position", new BufferAttribute(new Float32Array(pos), 3));
  g.setAttribute("normal", new BufferAttribute(new Float32Array(nor), 3));
  g.setAttribute("uv", new BufferAttribute(new Float32Array(uv), 2));
  g.setIndex(idx);
  g.computeBoundingSphere();
  // Giữ nguyên pháp tuyến tự tính (bộ làm mịn của textures.ts bỏ qua).
  g.userData.smooth = true;
  return g;
}

/**
 * Tàu lá dạng dải có UV (u dọc sống lá, v ngang): `point(s, side)` trả toạ độ tại vị trí s (0..1) dọc lá,
 * side −1..1 ngang lá. Pháp tuyến ngả lên trời cho lá sáng đều như tán thật.
 */
export function frondStrip(fronds: number, steps: number, point: (frond: number, s: number, side: number) => [number, number, number]): BufferGeometry {
  const pos: number[] = [];
  const uv: number[] = [];
  const idx: number[] = [];
  for (let f = 0; f < fronds; f++) {
    const base = pos.length / 3;
    for (let i = 0; i <= steps; i++) {
      const s = i / steps;
      for (const side of [-1, 0, 1]) {
        pos.push(...point(f, s, side));
        uv.push(s, 0.5 + side * 0.5);
      }
    }
    for (let i = 0; i < steps; i++) {
      const r0 = base + i * 3;
      const r1 = base + (i + 1) * 3;
      idx.push(r0, r1, r1 + 1, r0, r1 + 1, r0 + 1, r0 + 1, r1 + 1, r1 + 2, r0 + 1, r1 + 2, r0 + 2);
    }
  }
  const g = new BufferGeometry();
  g.setAttribute("position", new BufferAttribute(new Float32Array(pos), 3));
  g.setAttribute("uv", new BufferAttribute(new Float32Array(uv), 2));
  g.setIndex(idx);
  g.computeVertexNormals();
  // Ngả pháp tuyến lên trời: lá vẽ hai mặt, mặt dưới không bị tối sẫm.
  const nrm = g.attributes.normal!;
  for (let i = 0; i < nrm.count; i++) {
    const x = nrm.getX(i);
    let y = nrm.getY(i);
    const z = nrm.getZ(i);
    if (y < 0) y = -y;
    const len = Math.hypot(x * 0.5, y + 0.8, z * 0.5);
    nrm.setXYZ(i, (x * 0.5) / len, (y + 0.8) / len, (z * 0.5) / len);
  }
  g.computeBoundingSphere();
  g.userData.smooth = true;
  return g;
}

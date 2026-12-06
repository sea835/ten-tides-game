// Bộ nạp tài nguyên đồ hoạ thật (REALISM-R3-PLAN.md, R3.1): vân PBR KTX2 và mô hình GLB (meshopt) từ CDN.
//
// Nguyên tắc "thay tại chỗ": `assetTexture()` trả ngay một nút texture TSL đang gắn ảnh giữ chỗ 4×4; vật liệu dựng
// shader một lần với nút này. Khi tải xong chỉ đổi `node.value` sang ảnh thật — đồ thị shader không đổi nên không dịch
// lại, không khựng; trận bắt đầu được ngay bằng hình thủ tục rồi tự nâng cấp khi tài nguyên về. Không có CDN
// (VITE_ASSET_BASE trống ở bản build), mức đồ hoạ "off", hay tải lỗi: giữ ảnh giữ chỗ, các chỗ dùng tự về hình cũ.
import { BoxGeometry, DataTexture, LinearMipmapLinearFilter, LinearFilter, Mesh, NoColorSpace, RepeatWrapping, SRGBColorSpace, type Group, type Object3D, type Texture } from "three";
import { normalMap, texture, uniform } from "three/tsl";
import { MeshStandardNodeMaterial, type WebGPURenderer } from "three/webgpu";
import { KTX2Loader } from "three/examples/jsm/loaders/KTX2Loader.js";
import { GLTFLoader } from "three/examples/jsm/loaders/GLTFLoader.js";
import { MeshoptDecoder } from "three/examples/jsm/libs/meshopt_decoder.module.js";
import { getGraphics, profileOf } from "../graphics.ts";
import type { V4 } from "./slots.ts";
import { assetUrl, parseManifest, pickTier, type AssetLevel, type AssetManifest, type ModelEntry, type SpriteEntry, type TexChannel } from "./assetManifest.ts";

type TexNode = ReturnType<typeof texture>;
type FloatUniform = ReturnType<typeof uniform<"float">>;
/** Lặp ảnh mặc định (mét) khi manifest không ghi số đo. */
const DEFAULT_METERS = 2;

/**
 * Gốc tài nguyên: biến VITE_ASSET_BASE nếu có; bản dev đọc assets/out qua Vite (vite.config.ts); bản build đọc bộ đầy đủ
 * trên Cloudflare Pages (`pnpm assets` rồi `wrangler pages deploy assets/out --project-name tentides-assets`).
 * VITE_ASSET_BASE=/real/ dùng bộ chỉ có súng phát kèm game (apps/client/public/real). Thiếu manifest thì vẽ thủ tục.
 */
export const ASSET_BASE: string | null =
  (import.meta.env.VITE_ASSET_BASE as string | undefined) || (import.meta.env.DEV ? "/assets/" : "https://tentides-assets.pages.dev/");

const CHANNELS: TexChannel[] = ["color", "normal", "orm"];

/** Ảnh giữ chỗ trung tính mỗi kênh: xám vừa, pháp tuyến thẳng, AO 1 / nhám 0,8 / không kim loại. */
const placeholder: Record<TexChannel, DataTexture> = {
  color: flat([180, 180, 180], true),
  normal: flat([128, 128, 255], false),
  orm: flat([255, 204, 0], false),
};

function flat(rgb: [number, number, number], srgb: boolean): DataTexture {
  const data = new Uint8Array(4 * 4 * 4);
  for (let i = 0; i < 16; i++) data.set([...rgb, 255], i * 4);
  const t = new DataTexture(data, 4, 4);
  t.wrapS = t.wrapT = RepeatWrapping;
  t.minFilter = LinearMipmapLinearFilter;
  t.magFilter = LinearFilter;
  t.generateMipmaps = true;
  t.colorSpace = srgb ? SRGBColorSpace : NoColorSpace;
  t.needsUpdate = true;
  return t;
}

let ktx2: KTX2Loader | null = null;
let gltf: GLTFLoader | null = null;
let manifestP: Promise<AssetManifest | null> | null = null;
/** Bộ vân theo id: nút TSL ổn định cho từng kênh + ảnh thật đã nạp. */
type TexSet = {
  nodes: Record<TexChannel, TexNode>;
  /** 0 khi còn ảnh giữ chỗ, 1 khi có ảnh thật (uniform: đổi không dựng lại shader). */
  ready: FloatUniform;
  /** Số lần lặp ảnh trên một mét (1 / bề rộng thật). */
  scale: FloatUniform;
  /** Kênh đã có chỗ dùng (`assetTexture`): chỉ tải các kênh này (địa hình không dùng ORM). */
  wanted: Set<TexChannel>;
  loaded: Texture[];
  state: "idle" | "loading" | "ready" | "failed";
  bytes: number;
};
const sets = new Map<string, TexSet>();
const models = new Map<string, Promise<{ scene: Group; entry: ModelEntry } | null>>();
const waiting: (() => void)[] = [];

/** Gọi một lần sau `renderer.init()`: KTX2 cần biết GPU hỗ trợ định dạng nén nào (BC / ETC2 / ASTC). */
export function attachAssetRenderer(renderer: WebGPURenderer) {
  if (!ASSET_BASE || ktx2) return;
  // Bộ giải mã basis: dùng bản three đi kèm (Vite tự xuất ra bản build, chỉ tải khi có vân KTX2 đầu tiên).
  ktx2 = new KTX2Loader().detectSupport(renderer);
  gltf = new GLTFLoader().setKTX2Loader(ktx2).setMeshoptDecoder(MeshoptDecoder);
  for (const go of waiting.splice(0)) go();
}

/** Mức tài nguyên hiện tại theo cấu hình đồ hoạ (Thấp = off). */
export function assetLevel(): AssetLevel {
  return ASSET_BASE ? profileOf(getGraphics().quality).assets : "off";
}

/** Manifest đã kiểm hình dạng; lỗi mạng/hỏng thì null (một lần cảnh báo, không thử lại trong phiên). */
export function assetManifest(): Promise<AssetManifest | null> {
  if (!ASSET_BASE) return Promise.resolve(null);
  manifestP ??= fetch(assetUrl(ASSET_BASE, "manifest.json"), { signal: AbortSignal.timeout(8000) })
    .then((r) => (r.ok ? r.json() : null))
    .then(parseManifest)
    .catch((e: unknown) => {
      console.warn("[assets] không đọc được manifest, dùng hình thủ tục:", e);
      return null;
    });
  return manifestP;
}

const ready = () => (ktx2 ? Promise.resolve() : new Promise<void>((go) => waiting.push(go)));

async function loadSet(id: string) {
  const s = sets.get(id)!;
  s.state = "loading";
  try {
    const level = assetLevel();
    const m = await assetManifest();
    const entry = m?.textures[id];
    const tier = entry ? pickTier(level, entry.tiers) : null;
    if (!tier || !ASSET_BASE) return void (s.state = "failed");
    await ready();
    const chans = CHANNELS.filter((c) => s.wanted.has(c));
    const loaded = await Promise.all(chans.map((c) => ktx2!.loadAsync(assetUrl(ASSET_BASE!, tier[c]))));
    // Ảnh nén khối 4×4: cạnh lẻ làm GPU từ chối cả lượt vẽ (tệp CDN hỏng / build cũ) — bỏ, giữ hình thủ tục.
    if (loaded.some((t) => t.image.width % 4 || t.image.height % 4)) {
      loaded.forEach((t) => t.dispose());
      throw new Error("kích thước ảnh không chia hết cho 4");
    }
    // Người dùng có thể đã rời trận (releaseAssets) trong lúc tải.
    if (sets.get(id) !== s) return loaded.forEach((t) => t.dispose());
    chans.forEach((c, k) => {
      const t = loaded[k]!;
      t.wrapS = t.wrapT = RepeatWrapping;
      t.anisotropy = 8;
      // Màu đã gắn hàm truyền sRGB trong tệp; ép lại cho chắc (khớp ảnh giữ chỗ để đồ thị shader không đổi).
      t.colorSpace = c === "color" ? SRGBColorSpace : NoColorSpace;
      s.nodes[c].value = t;
    });
    s.loaded = loaded;
    s.bytes = tier.bytes; // cả ba kênh (manifest không ghi riêng từng tệp)
    s.scale.value = 1 / (entry!.meters ?? DEFAULT_METERS);
    s.ready.value = 1;
    s.state = "ready";
  } catch (e) {
    console.warn(`[assets] vân ${id} lỗi, giữ hình thủ tục:`, e);
    s.state = "failed";
  }
}

/**
 * Nút texture TSL cho kênh `channel` của bộ vân `id` (ổn định: gọi nhiều lần trả cùng nút). Bắt đầu với ảnh giữ chỗ, tự
 * đổi sang ảnh thật khi tải xong. Dùng `assetReady(id)` để biết có ảnh thật chưa (chỗ dùng có thể trộn với hình cũ).
 */
export function assetTexture(id: string, channel: TexChannel): TexNode {
  const s = setOf(id);
  s.wanted.add(channel);
  return s.nodes[channel];
}

/** Uniform đi kèm bộ vân `id`: `ready` (0 → 1 khi có ảnh thật) và `scale` (lần lặp / mét, theo số đo thật). */
export function assetUniforms(id: string): { ready: FloatUniform; scale: FloatUniform } {
  return setOf(id);
}

function setOf(id: string): TexSet {
  let s = sets.get(id);
  if (!s) {
    s = { nodes: { color: texture(placeholder.color), normal: texture(placeholder.normal), orm: texture(placeholder.orm) }, ready: uniform(0), scale: uniform(1 / DEFAULT_METERS), wanted: new Set(), loaded: [], state: "idle", bytes: 0 };
    sets.set(id, s);
    // Bắt đầu tải sau khi vật liệu đã gọi xong mọi kênh nó cần (cùng một lượt dựng).
    // shortcut: kênh gọi lần đầu SAU khi đã bắt đầu tải thì giữ ảnh giữ chỗ; cần thì tải bổ sung theo kênh.
    if (assetLevel() !== "off") queueMicrotask(() => void loadSet(id));
  }
  return s;
}

export function assetReady(id: string): boolean {
  return sets.get(id)?.state === "ready";
}

/** Mô hình GLB đã nén (bản gốc dùng chung — chỗ dùng tự clone/instancing); null nếu tắt hoặc lỗi. */
export function loadModel(id: string): Promise<{ scene: Group; entry: ModelEntry } | null> {
  let p = models.get(id);
  if (!p) {
    p = (async () => {
      if (assetLevel() === "off" || !ASSET_BASE) return null;
      const entry = (await assetManifest())?.models[id];
      if (!entry) return null;
      await ready();
      const g = await gltf!.loadAsync(assetUrl(ASSET_BASE, entry.file));
      return { scene: g.scene, entry };
    })().catch((e: unknown) => {
      console.warn(`[assets] mô hình ${id} lỗi, giữ hình thủ tục:`, e);
      return null;
    });
    models.set(id, p);
  }
  return p;
}

const sprites = new Map<string, Promise<{ image: ImageBitmap; rects: SpriteEntry["rects"] } | null>>();
/**
 * Tấm ảnh ghép (lá cây…) đã giải mã, để vẽ lên canvas (foliage.ts); null nếu tắt hoặc lỗi. Giữ suốt phiên (vài trăm KB,
 * ảnh canvas vẽ từ nó dùng chung mọi trận), không trả về ở releaseAssets.
 */
export function loadSprite(id: string): Promise<{ image: ImageBitmap; rects: SpriteEntry["rects"] } | null> {
  let p = sprites.get(id);
  if (!p) {
    p = (async () => {
      if (assetLevel() === "off" || !ASSET_BASE) return null;
      const entry = (await assetManifest())?.sprites[id];
      if (!entry) return null;
      const r = await fetch(assetUrl(ASSET_BASE, entry.file), { signal: AbortSignal.timeout(15000) });
      if (!r.ok) throw new Error(`HTTP ${r.status}`);
      return { image: await createImageBitmap(await r.blob()), rects: entry.rects };
    })().catch((e: unknown) => {
      console.warn(`[assets] tấm ảnh ${id} lỗi, giữ hình thủ tục:`, e);
      return null;
    });
    sprites.set(id, p);
  }
  return p;
}

/** Tải trước (sảnh chờ / Command Center) để vào trận là có sẵn. */
export function preloadAssets(want: { textures?: string[]; models?: string[] }) {
  for (const id of want.textures ?? []) for (const c of CHANNELS) assetTexture(id, c);
  for (const id of want.models ?? []) void loadModel(id);
}

/** Rời trận / đổi bản đồ: trả ảnh thật và mô hình về GPU, nút vân quay lại ảnh giữ chỗ (vật liệu cũ vẫn dùng được). */
export function releaseAssets() {
  for (const s of sets.values()) {
    for (const c of CHANNELS) s.nodes[c].value = placeholder[c];
    s.ready.value = 0;
    s.loaded.forEach((t) => t.dispose());
  }
  sets.clear();
  for (const p of models.values())
    void p.then((m) =>
      m?.scene.traverse((o) => {
        const mesh = o as { geometry?: { dispose(): void }; material?: { dispose(): void } | { dispose(): void }[] };
        mesh.geometry?.dispose();
        for (const mat of ([] as { dispose(): void }[]).concat(mesh.material ?? [])) mat.dispose();
      }),
    );
  models.clear();
}

/** Thống kê cho bảng F3 / kiểm tra từ console. */
export function assetStats() {
  const tex = [...sets.entries()].map(([id, s]) => ({ id, state: s.state, bytes: s.bytes }));
  return { base: ASSET_BASE, level: assetLevel(), attached: !!ktx2, textures: tex, models: models.size };
}

/** Dev: đặt một khối 4 m phủ bộ vân `id` và (nếu có) mô hình `model` tại (x, y, z) để xem/đo bằng mắt. */
async function probe(scene: Object3D, x: number, y: number, z: number, id = "concrete", model = "crate_military") {
  const mat = new MeshStandardNodeMaterial();
  mat.colorNode = assetTexture(id, "color") as unknown as V4;
  mat.normalNode = normalMap(assetTexture(id, "normal"));
  const orm = assetTexture(id, "orm") as unknown as V4;
  mat.aoNode = orm.r;
  mat.roughnessNode = orm.g;
  mat.metalnessNode = orm.b;
  const box = new Mesh(new BoxGeometry(4, 4, 4), mat);
  box.position.set(x, y + 2, z);
  scene.add(box);
  const m = await loadModel(model);
  if (m) {
    const c = m.scene.clone();
    c.position.set(x + 3.5, y, z);
    scene.add(c);
  }
  return { box, model: !!m };
}

if (import.meta.env.DEV && typeof window !== "undefined") {
  const w = window as unknown as { __tentides?: Record<string, unknown> };
  w.__tentides = Object.assign(w.__tentides ?? {}, { assets: { stats: assetStats, texture: assetTexture, loadModel, manifest: assetManifest, release: releaseAssets, probe } });
}

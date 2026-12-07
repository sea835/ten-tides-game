// Đường ống tài nguyên đồ hoạ (REALISM-R3-PLAN.md, R3.0): đọc assets/sources.json, tải tài nguyên CC0 (Poly Haven) về
// assets/cache, nén ra assets/out:
//   - bộ vân PBR → 3 tệp KTX2 mỗi mức (màu: ETC1S sRGB; normal: UASTC + zstd; ORM: ETC1S tuyến tính), có mipmap;
//   - mô hình glTF → GLB: dedup/weld/giản lược, vân KTX2, nén hình meshopt; ghi khung bao và điểm gắn (node tên `anchor_*`);
//   - tấm thẻ cây cỏ (ảnh RGBA cắt alpha lấy từ .blend BlendSwap qua Blender, blend2images.py) → WebP trong sprites/;
//   - súng .blend (BlendSwap, đã tải tay vào assets/cache/blendswap/<id>/ vì cần tài khoản) → GLB qua Blender (blend2glb.py);
//   - nhân vật có xương (MakeHuman CC0, dựng sẵn bằng scripts/assets/soldier.sh vào assets/cache/characters/) → GLB.
// Kèm manifest.json (tên tệp có hash), _headers (CORS + cache) cho Cloudflare Pages,
// và assets/CREDITS.md.
// Chạy: pnpm assets            (đưa lên mạng: npx wrangler pages deploy assets/out --project-name <tên>)
import { spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { copyFile, mkdir, readFile, rm, writeFile, access, stat } from "node:fs/promises";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import sharp from "sharp";
import { encodeToKTX2 } from "ktx2-encoder";
import { ktx2 } from "ktx2-encoder/gltf-transform";
import { NodeIO, getBounds, type Document } from "@gltf-transform/core";
import { ALL_EXTENSIONS } from "@gltf-transform/extensions";
import { dedup, flatten, join as joinMeshes, meshopt, prune, simplify, weld } from "@gltf-transform/functions";
import { MeshoptEncoder, MeshoptSimplifier } from "meshoptimizer";
import type { AssetManifest, AssetTier, ModelEntry, SpriteEntry, TexTier } from "../../apps/client/src/game/gpu/assetManifest.ts";

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
const CACHE = join(ROOT, "assets/cache");
const OUT = join(ROOT, "assets/out");
const UA = { "User-Agent": "asset-build" };

interface Sources {
  textures: { id: string; polyhaven: string; tiers: AssetTier[] }[];
  /** `alpha`: cây cỏ — ghép ảnh Alpha của Poly Haven vào ảnh màu (glTF của họ trỏ ảnh màu JPG, không có kênh alpha). */
  models: ({ id: string; tier: AssetTier; maxTriangles?: number; maxError?: number } & ({ polyhaven: string; alpha?: boolean } | { blendswap: number; blend: string; gun: Record<string, unknown> }))[];
  /** Tấm ảnh ghép từng chiếc lá: `crop` [x, y, rộng, cao] trên ảnh 2K của mô hình Poly Haven, `rotate` độ (theo chiều kim
   * đồng hồ) cho cuống sang trái, ngọn sang phải; `size` cạnh dài mỗi mảnh trên tấm (điểm ảnh). */
  sprites?: { id: string; size: number; items: { polyhaven: string; crop: [number, number, number, number]; rotate: number }[] }[];
  /** Tấm thẻ cây cỏ (ảnh RGBA cắt alpha trong .blend BlendSwap, vd. gói "2D Trees and bushes"): `items` là tên ảnh trong .blend, `size`
   * cạnh dài mỗi thẻ, `lum` độ sáng trung bình (shader chỉ làm tối được màu, ảnh nguồn tối thì nâng lên), `base` đặt gốc thân ở giữa
   * (cây có thân: thẻ dựng lên theo gốc), `width` bề rộng tấm (mặc định 1024). */
  cards?: { id: string; blendswap: number; blend: string; size: number; lum: number; base?: boolean; width?: number; items: string[] }[];
  /** Nhân vật có xương: `glb` trong assets/cache/characters/ (dựng bằng scripts/assets/soldier.sh), `credits` các món CC0 đã dùng. */
  characters?: { id: string; glb: string; credits: { name: string; author: string; url: string }[] }[];
}

const exists = (p: string) => access(p).then(() => true, () => false);
const hash = (b: Uint8Array) => createHash("sha256").update(b).digest("hex").slice(0, 10);

async function getJson(url: string): Promise<any> {
  const r = await fetch(url, { headers: UA });
  if (!r.ok) throw new Error(`${url}: HTTP ${r.status}`);
  return r.json();
}

/** Tải một lần vào cache (giữ nguyên tên), lần sau đọc từ đĩa. */
async function fetchCached(url: string, file: string): Promise<Uint8Array> {
  if (await exists(file)) return new Uint8Array(await readFile(file));
  const r = await fetch(url, { headers: UA });
  if (!r.ok) throw new Error(`${url}: HTTP ${r.status}`);
  const b = new Uint8Array(await r.arrayBuffer());
  await mkdir(dirname(file), { recursive: true });
  await writeFile(file, b);
  return b;
}

/** Lũy thừa 2 gần nhất: ảnh nén khối 4×4 (ETC/ASTC/BC) bắt buộc cạnh chia hết cho 4, mipmap đều đặn (nguồn có ảnh 1024×1026). */
const pow2 = (n: number) => 2 ** Math.round(Math.log2(n));

const decode = async (b: Uint8Array) => {
  const img = sharp(b);
  const { width = 0, height = 0 } = await img.metadata();
  if (pow2(width) !== width || pow2(height) !== height) img.resize(pow2(width), pow2(height), { fit: "fill" });
  const { data, info } = await img.ensureAlpha().raw().toBuffer({ resolveWithObject: true });
  return { data: new Uint8Array(data), width: info.width, height: info.height };
};

type Kind = "color" | "normal" | "orm";
/** Tăng khi đổi cách xử lý ảnh trước khi nén (vd. co lũy thừa 2) để bỏ bản nén cũ trong cache. */
const ENCODE_VERSION = 1;
const KTX_OPTS: Record<Kind, Parameters<typeof encodeToKTX2>[1]> = {
  color: { isUASTC: false, qualityLevel: 160, compressionLevel: 2, isSetKTX2SRGBTransferFunc: true, isPerceptual: true, generateMipmap: true, imageDecoder: decode },
  // RDO giúp zstd nén tốt hơn: normal 2K 3 MB → ~1,8 MB ở mức 1 (vẫn giữ chất lượng UASTC).
  normal: { isUASTC: true, uastcLDRQualityLevel: 2, needSupercompression: true, enableRDO: true, rdoQualityLevel: 1, isNormalMap: true, isPerceptual: false, isSetKTX2SRGBTransferFunc: false, generateMipmap: true, imageDecoder: decode },
  orm: { isUASTC: false, qualityLevel: 160, compressionLevel: 2, isPerceptual: false, isSetKTX2SRGBTransferFunc: false, generateMipmap: true, imageDecoder: decode },
};

async function writeOut(rel: string, data: Uint8Array): Promise<string> {
  const dot = rel.lastIndexOf(".");
  const name = `${rel.slice(0, dot)}.${hash(data)}${rel.slice(dot)}`;
  await mkdir(dirname(join(OUT, name)), { recursive: true });
  await writeFile(join(OUT, name), data);
  return name;
}

const credits: string[] = [];
async function credit(ph: string, kind: string): Promise<{ dimensions?: number[] }> {
  const info = await getJson(`https://api.polyhaven.com/info/${ph}`);
  const authors = Object.keys(info.authors ?? {}).join(", ");
  credits.push(`| ${kind} | ${info.name ?? ph} | ${authors} | [Poly Haven](https://polyhaven.com/a/${ph}) | CC0 |`);
  return info;
}

/** Ghi công từ meta.json (API BlendSwap, lưu lúc tải); chỉ nhận CC0. */
async function creditBlendswap(id: number, kind = "Mô hình") {
  const a = JSON.parse(await readFile(join(CACHE, "blendswap", String(id), "meta.json"), "utf8")).asset;
  if (a.license?.key !== "cc0") throw new Error(`BlendSwap ${id}: giấy phép ${a.license?.key}, chỉ nhận CC0`);
  // Một bộ kit cho nhiều mô hình (phụ kiện súng): mỗi nguồn ghi một dòng.
  const line = `| ${kind} | ${a.title} | ${a.author.username} | [BlendSwap](${a.url}) | CC0 (người đăng khai) |`;
  if (!credits.includes(line)) credits.push(line);
}

async function buildTexture(t: Sources["textures"][number]): Promise<AssetManifest["textures"][string]> {
  const files = await getJson(`https://api.polyhaven.com/files/${t.polyhaven}`);
  const tiers: Partial<Record<AssetTier, TexTier>> = {};
  for (const tier of t.tiers) {
    const src: Record<Kind, string> = {
      color: files.Diffuse[tier].jpg.url,
      // Normal kiểu OpenGL (+Y lên) như three; png để không có nhiễu nén jpg trên pháp tuyến.
      normal: files.nor_gl[tier].png.url,
      orm: files.arm[tier].jpg.url,
    };
    const out = {} as Record<Kind, string>;
    let bytes = 0;
    for (const kind of ["color", "normal", "orm"] as Kind[]) {
      const raw = await fetchCached(src[kind], join(CACHE, t.polyhaven, tier, src[kind].split("/").pop()!));
      // Bản nén lưu theo hash (nguồn + tuỳ chọn + phiên bản cách nén): thêm bộ vân mới không phải nén lại cả kho.
      const key = hash(new TextEncoder().encode(`${ENCODE_VERSION}|${src[kind]}|${JSON.stringify(KTX_OPTS[kind])}`));
      const enc = join(CACHE, t.polyhaven, tier, `${kind}.${key}.ktx2`);
      const ktx = (await exists(enc)) ? new Uint8Array(await readFile(enc)) : await encodeToKTX2(raw, KTX_OPTS[kind]);
      if (!(await exists(enc))) await writeFile(enc, ktx);
      out[kind] = await writeOut(`tex/${t.id}-${tier}-${kind}.ktx2`, ktx);
      bytes += ktx.byteLength;
    }
    tiers[tier] = { ...out, bytes };
    console.log(`vân ${t.id} ${tier}: ${(bytes / 1024).toFixed(0)} KB`);
  }
  // Số đo thật của bộ vân (mm): shader lặp ảnh đúng cỡ, gạch ra gạch, ván ra ván.
  const dim = (await credit(t.polyhaven, "Vân")).dimensions?.[0];
  return dim ? { tiers, meters: Math.round(dim) / 1000 } : { tiers };
}

/** Chỉ giữ vùng alpha liền lớn nhất (khung cắt hay dính mép lá bên cạnh, cuống lạ): xoá alpha phần còn lại. */
function keepLargest(a: Uint8Array, w: number, h: number, on = 32): void {
  const label = new Int32Array(w * h).fill(-1);
  let best = -1;
  let bestSize = 0;
  const stack: number[] = [];
  for (let s = 0; s < w * h; s++) {
    if (label[s] !== -1 || a[s]! < on) continue;
    let size = 0;
    label[s] = s;
    stack.push(s);
    while (stack.length) {
      const i = stack.pop()!;
      size++;
      const x = i % w;
      for (const j of [x > 0 ? i - 1 : -1, x < w - 1 ? i + 1 : -1, i - w, i + w])
        if (j >= 0 && j < w * h && label[j] === -1 && a[j]! >= on) {
          label[j] = s;
          stack.push(j);
        }
    }
    if (size > bestSize) [best, bestSize] = [s, size];
  }
  for (let i = 0; i < w * h; i++) if (label[i] !== best) a[i] = 0;
}
{
  // Tự kiểm: hai vùng (3 điểm và 1 điểm, nối chéo không tính là liền) → chỉ còn vùng 3 điểm.
  const a = new Uint8Array([255, 255, 0, 255, 0, 0, 0, 0, 255]);
  keepLargest(a, 3, 3);
  if (a.join() !== "255,255,0,255,0,0,0,0,0") throw new Error(`keepLargest sai: ${a.join()}`);
}

/**
 * Tấm lá (foliage.ts vẽ lại ảnh lá canvas bằng các mảnh này): cắt ảnh màu + ảnh alpha, chuẩn hoá màu (độ sáng trung bình
 * 0,8, bớt nửa độ đậm: game nhân màu từng cây lên, như lá vẽ canvas), xoay, cắt sát theo alpha, xếp hàng trên tấm rộng 1024.
 */
async function buildSprite(s: NonNullable<Sources["sprites"]>[number]): Promise<SpriteEntry> {
  const W = 1024;
  const pieces: { data: Buffer; w: number; h: number }[] = [];
  const sources = new Set<string>();
  for (const it of s.items) {
    const files = await getJson(`https://api.polyhaven.com/files/${it.polyhaven}`);
    const dir = join(CACHE, it.polyhaven, "2k");
    const get = (url: string) => fetchCached(url, join(dir, url.split("/").pop()!));
    const [left, top, width, height] = it.crop;
    const box = { left, top, width, height };
    const rgb = await sharp(await get(files.Diffuse["2k"].jpg.url)).extract(box).removeAlpha().raw().toBuffer();
    const a = await sharp(await get(files.Alpha["2k"].jpg.url)).extract(box).toColourspace("b-w").extractChannel(0).raw().toBuffer();
    keepLargest(a, width, height);
    const px = Buffer.alloc(width * height * 4);
    let sum = 0;
    let n = 0;
    for (let i = 0; i < width * height; i++) {
      if (a[i]! < 128) continue;
      sum += 0.2126 * rgb[i * 3]! + 0.7152 * rgb[i * 3 + 1]! + 0.0722 * rgb[i * 3 + 2]!;
      n++;
    }
    if (!n) throw new Error(`sprite ${s.id}: mảnh ${it.polyhaven} ${it.crop} không có điểm ảnh đặc`);
    const k = (0.8 * 255) / (sum / n);
    for (let i = 0; i < width * height; i++) {
      const l = (0.2126 * rgb[i * 3]! + 0.7152 * rgb[i * 3 + 1]! + 0.0722 * rgb[i * 3 + 2]!) * k;
      for (let c = 0; c < 3; c++) px[i * 4 + c] = Math.min(255, Math.round(l + (rgb[i * 3 + c]! * k - l) * 0.5));
      px[i * 4 + 3] = a[i]!;
    }
    // Xoay (nền trong suốt), rồi cắt sát vùng có alpha.
    const r = await sharp(px, { raw: { width, height, channels: 4 } }).rotate(it.rotate, { background: { r: 0, g: 0, b: 0, alpha: 0 } }).raw().toBuffer({ resolveWithObject: true });
    const { width: rw, height: rh } = r.info;
    let [x0, y0, x1, y1] = [rw, rh, -1, -1];
    for (let y = 0; y < rh; y++)
      for (let x = 0; x < rw; x++)
        if (r.data[(y * rw + x) * 4 + 3]! > 8) [x0, y0, x1, y1] = [Math.min(x0, x), Math.min(y0, y), Math.max(x1, x), Math.max(y1, y)];
    const cut = sharp(r.data, { raw: { width: rw, height: rh, channels: 4 } }).extract({ left: x0, top: y0, width: x1 - x0 + 1, height: y1 - y0 + 1 });
    const fit = await sharp(await cut.png().toBuffer()).resize(s.size, s.size, { fit: "inside" }).raw().toBuffer({ resolveWithObject: true });
    pieces.push({ data: fit.data, w: fit.info.width, h: fit.info.height });
    sources.add(it.polyhaven);
  }
  const { sheet, rects, H } = await packSheet(pieces, W);
  for (const ph of sources) await credit(ph, "Lá");
  console.log(`tấm lá ${s.id}: ${pieces.length} mảnh, ${W}×${H}, ${(sheet.byteLength / 1024).toFixed(0)} KB`);
  return { file: await writeOut(`sprites/${s.id}.webp`, new Uint8Array(sheet)), bytes: sheet.byteLength, rects };
}

/** Xếp kệ: từng hàng trái sang phải, cách nhau 2 điểm ảnh (mipmap không lem sang mảnh bên); WebP có alpha; `exact` giữ màu dưới điểm trong suốt (thẻ đã tràn màu ra mép). */
async function packSheet(pieces: { data: Buffer; w: number; h: number }[], W: number, exact = false) {
  const rects: SpriteEntry["rects"] = [];
  let [x, y, row] = [0, 0, 0];
  for (const p of pieces) {
    if (x + p.w > W) [x, y, row] = [0, y + row + 2, 0];
    rects.push([x, y, p.w, p.h]);
    x += p.w + 2;
    row = Math.max(row, p.h);
  }
  const H = Math.ceil((y + row) / 4) * 4;
  const sheet = await sharp({ create: { width: W, height: H, channels: 4, background: { r: 0, g: 0, b: 0, alpha: 0 } } })
    .composite(pieces.map((p, i) => ({ input: p.data, raw: { width: p.w, height: p.h, channels: 4 as const }, left: rects[i]![0], top: rects[i]![1] })))
    .webp({ quality: 90, alphaQuality: 100, exact })
    .toBuffer();
  return { sheet, rects, H };
}

/** Lấy ảnh trong .blend ra PNG qua Blender (cache theo hash script + danh sách + tệp nguồn); null nếu chưa có tệp nguồn. */
async function blendImages(blendswap: number, blend: string, names: string[]): Promise<string | null> {
  const dir = join(CACHE, "blendswap", String(blendswap));
  const src = join(dir, blend);
  if (!(await exists(src))) return null;
  const script = join(ROOT, "scripts/assets/blend2images.py");
  const list = JSON.stringify(names);
  const st = await stat(src);
  const out = join(dir, `images.${hash(new TextEncoder().encode(`${await readFile(script, "utf8")}|${list}|${st.size}|${st.mtimeMs}`))}`);
  if (await exists(join(out, "done"))) return out;
  const r = spawnSync(process.env.BLENDER ?? "blender", ["-b", "--disable-autoexec", "--factory-startup", src, "--python", script, "--", out, list], { encoding: "utf8" });
  if (r.status !== 0) throw new Error(`blender ${blend}: ${r.error?.message ?? ""}\n${(r.stdout ?? "").slice(-2000)}\n${r.stderr ?? ""}`);
  await writeFile(join(out, "done"), "");
  return out;
}

/** Tràn màu điểm ảnh đặc ra vùng trong suốt `n` điểm: ảnh mipmap / lọc song tuyến không lẫn màu đen ở mép lá. */
function bleed(px: Buffer, w: number, h: number, n: number): void {
  for (let pass = 0; pass < n; pass++) {
    const src = Buffer.from(px);
    for (let y = 0; y < h; y++)
      for (let x = 0; x < w; x++) {
        const i = (y * w + x) * 4;
        if (src[i + 3]! >= 8) continue;
        for (const [dx, dy] of [[-1, 0], [1, 0], [0, -1], [0, 1]] as const) {
          const [u, v] = [x + dx, y + dy];
          if (u < 0 || v < 0 || u >= w || v >= h) continue;
          const j = (v * w + u) * 4;
          if (src[j + 3]! < 8) continue;
          px[i] = src[j]!;
          px[i + 1] = src[j + 1]!;
          px[i + 2] = src[j + 2]!;
          break;
        }
      }
  }
}

/**
 * Tấm thẻ cây cỏ: mỗi ảnh cắt sát vùng alpha (đáy = mặt đất), `base` thì gốc thân (trung tâm alpha các hàng đáy) nằm đúng giữa
 * thẻ, thu về `size`, kéo độ sáng trung bình lên `lum`, tràn màu ra mép, xếp kệ như tấm lá. Mảnh k trong `rects` = items[k].
 */
async function buildCards(c: NonNullable<Sources["cards"]>[number]): Promise<SpriteEntry | null> {
  const dir = await blendImages(c.blendswap, c.blend, c.items);
  if (!dir) {
    console.warn(`thẻ ${c.id}: thiếu assets/cache/blendswap/${c.blendswap}/${c.blend} (tải tay từ BlendSwap), bỏ qua`);
    return null;
  }
  const pieces: { data: Buffer; w: number; h: number }[] = [];
  for (const name of c.items) {
    const { data, info } = await sharp(join(dir, `${name.replace(/\.[^.]+$/, "")}.png`)).ensureAlpha().raw().toBuffer({ resolveWithObject: true });
    const { width: w, height: h } = info;
    let [x0, y0, x1, y1] = [w, h, -1, -1];
    for (let y = 0; y < h; y++)
      for (let x = 0; x < w; x++)
        if (data[(y * w + x) * 4 + 3]! > 8) [x0, y0, x1, y1] = [Math.min(x0, x), Math.min(y0, y), Math.max(x1, x), Math.max(y1, y)];
    if (x1 < 0) throw new Error(`thẻ ${c.id}: ảnh ${name} trong suốt hết`);
    // Gốc thân: trung tâm alpha trong 3% chiều cao dưới cùng của vùng đặc.
    let [sx, n] = [0, 0];
    if (c.base) for (let y = Math.max(y0, y1 - Math.ceil((y1 - y0) * 0.03)); y <= y1; y++) for (let x = x0; x <= x1; x++) if (data[(y * w + x) * 4 + 3]! > 8) [sx, n] = [sx + x, n + 1];
    const pivot = c.base && n ? Math.round(sx / n) : Math.round((x0 + x1) / 2);
    const half = Math.max(pivot - x0, x1 - pivot) + 1;
    const cut = await sharp(data, { raw: { width: w, height: h, channels: 4 } })
      .extract({ left: x0, top: y0, width: x1 - x0 + 1, height: y1 - y0 + 1 })
      .extend({ left: half - (pivot - x0), right: half - (x1 - pivot), background: { r: 0, g: 0, b: 0, alpha: 0 } })
      .png()
      .toBuffer();
    const fit = await sharp(cut).resize(c.size, c.size, { fit: "inside" }).raw().toBuffer({ resolveWithObject: true });
    const px = Buffer.from(fit.data);
    let [sum, cnt] = [0, 0];
    for (let i = 0; i < px.length; i += 4) {
      if (px[i + 3]! < 128) continue;
      sum += 0.2126 * px[i]! + 0.7152 * px[i + 1]! + 0.0722 * px[i + 2]!;
      cnt++;
    }
    const k = Math.min(2.5, (c.lum * 255) / (sum / cnt));
    for (let i = 0; i < px.length; i += 4) for (let ch = 0; ch < 3; ch++) px[i + ch] = Math.min(255, Math.round(px[i + ch]! * k));
    bleed(px, fit.info.width, fit.info.height, 6);
    pieces.push({ data: px, w: fit.info.width, h: fit.info.height });
  }
  const W = c.width ?? 1024;
  const { sheet, rects, H } = await packSheet(pieces, W, true);
  console.log(`tấm thẻ ${c.id}: ${pieces.length} thẻ, ${W}×${H}, ${(sheet.byteLength / 1024).toFixed(0)} KB`);
  await creditBlendswap(c.blendswap, "Thẻ cây cỏ");
  return { file: await writeOut(`sprites/${c.id}.webp`, new Uint8Array(sheet)), bytes: sheet.byteLength, rects };
}

function countTriangles(doc: Document): number {
  let n = 0;
  for (const mesh of doc.getRoot().listMeshes())
    for (const p of mesh.listPrimitives()) n += (p.getIndices()?.getCount() ?? p.getAttribute("POSITION")?.getCount() ?? 0) / 3;
  return Math.round(n);
}

/** .blend → GLB qua Blender (cache theo hash script + cấu hình + tệp nguồn); null nếu chưa có tệp nguồn. */
async function blendToGlb(m: { blendswap: number; blend: string; gun: Record<string, unknown>; tier: AssetTier }): Promise<string | null> {
  const dir = join(CACHE, "blendswap", String(m.blendswap));
  const src = join(dir, m.blend);
  if (!(await exists(src))) return null;
  const script = join(ROOT, "scripts/assets/blend2glb.py");
  const cfg = JSON.stringify({ ...m.gun, tex: parseInt(m.tier) * 1024 });
  const st = await stat(src);
  const out = join(dir, `export.${hash(new TextEncoder().encode(`${await readFile(script, "utf8")}|${cfg}|${st.size}|${st.mtimeMs}`))}.glb`);
  if (await exists(out)) return out;
  // Tệp .blend tải từ mạng: tắt chạy script nhúng trong tệp.
  const r = spawnSync(process.env.BLENDER ?? "blender", ["-b", "--disable-autoexec", "--factory-startup", src, "--python", script, "--", out, cfg], { encoding: "utf8" });
  if (r.status !== 0 || !(await exists(out))) throw new Error(`blender ${m.blend}: ${r.error?.message ?? ""}\n${(r.stdout ?? "").slice(-2000)}\n${r.stderr ?? ""}`);
  return out;
}

async function buildModel(m: Sources["models"][number], io: NodeIO): Promise<ModelEntry | null> {
  let main: string;
  if ("blendswap" in m) {
    const glb = await blendToGlb(m);
    if (!glb) {
      console.warn(`mô hình ${m.id}: thiếu assets/cache/blendswap/${m.blendswap}/${m.blend} (tải tay từ BlendSwap), bỏ qua`);
      return null;
    }
    main = glb;
  } else {
    const files = await getJson(`https://api.polyhaven.com/files/${m.polyhaven}`);
    const g = files.gltf[m.tier].gltf;
    const dir = join(CACHE, m.polyhaven, m.tier);
    main = join(dir, g.url.split("/").pop());
    await fetchCached(g.url, main);
    for (const [rel, f] of Object.entries(g.include as Record<string, { url: string }>)) await fetchCached(f.url, join(dir, rel));
  }
  const doc = await io.read(main);
  if ("polyhaven" in m && m.alpha) {
    const files = await getJson(`https://api.polyhaven.com/files/${m.polyhaven}`);
    const url: string = files.Alpha[m.tier].jpg.url;
    const mask = await fetchCached(url, join(CACHE, m.polyhaven, m.tier, url.split("/").pop()!));
    for (const mat of doc.getRoot().listMaterials()) {
      const tex = mat.getBaseColorTexture();
      const img = tex?.getImage();
      if (!tex || !img) continue;
      const { width = 0, height = 0 } = await sharp(img).metadata();
      const a = await sharp(mask).resize(width, height).toColourspace("b-w").extractChannel(0).raw().toBuffer();
      tex.setImage(new Uint8Array(await sharp(img).removeAlpha().joinChannel(a, { raw: { width, height, channels: 1 } }).png().toBuffer())).setMimeType("image/png");
      mat.setAlphaMode("MASK").setAlphaCutoff(0.5);
    }
  }
  // Điểm gắn: node tên anchor_<tên> (muzzle, rail…) — đọc trước prune (node rỗng ở lá bị prune xoá).
  const anchors: Record<string, [number, number, number]> = {};
  for (const n of doc.getRoot().listNodes()) {
    const name = n.getName();
    if (name.startsWith("anchor_")) anchors[name.slice(7)] = n.getWorldTranslation() as [number, number, number];
  }
  const before = countTriangles(doc);
  // Súng: vật liệu "gear:<khoá>" chỉ khác nhau ở tên (thuộc tính mặc định giống hệt), dedup thường gộp hết về một khoá.
  await doc.transform(dedup({ keepUniqueNames: "blendswap" in m }), prune(), weld());
  if (m.maxTriangles && before > m.maxTriangles)
    // Cây cỏ: lá là mảnh rời nhỏ, giản lược thường xoá lá trước (còn trơ cành): khoá viền để giữ nguyên từng lá.
    await doc.transform(simplify({ simplifier: MeshoptSimplifier, ratio: m.maxTriangles / before, error: m.maxError ?? 0.002, lockBorder: "polyhaven" in m && !!m.alpha }));
  // Gộp các mảnh cùng vật liệu (sau giản lược: gộp trước thì giản lược kém hẳn): đồ vật vẽ instanced, mỗi mảnh một lệnh vẽ.
  // Súng giữ các lưới tên riêng (body, mag, action) cho hoạt ảnh thay đạn / lên đạn; cây cỏ (`alpha`) giữ từng biến thể
  // (gói Poly Haven xếp vài cây cạnh nhau, mỗi cây một node).
  const keepMeshes = "blendswap" in m || m.alpha;
  await doc.transform(flatten(), ...(keepMeshes ? [] : [joinMeshes()]));
  // Vân trong mô hình: normal UASTC, còn lại ETC1S (màu sRGB, ORM tuyến tính).
  await doc.transform(
    ktx2({ ...KTX_OPTS.normal, slots: /normalTexture/ }),
    ktx2({ ...KTX_OPTS.color, slots: /baseColorTexture|emissiveTexture/ }),
    ktx2({ ...KTX_OPTS.orm, slots: /metallicRoughnessTexture|occlusionTexture/ }),
  );
  const scene = doc.getRoot().getDefaultScene() ?? doc.getRoot().listScenes()[0]!;
  const b = getBounds(scene);
  const triangles = countTriangles(doc);
  // Vật liệu "gear:*" (súng không vân) dùng vật liệu thủ tục của GunModel, tính nhiễu mòn theo toạ độ đỉnh tính bằng mét:
  // meshopt lượng tử hoá vị trí (số nguyên + tỉ lệ ở node) làm sai thang đo, nên bỏ nén (các tệp này chỉ vài trăm KB).
  const gear = doc.getRoot().listMaterials().some((mat) => mat.getName().startsWith("gear:"));
  if (!gear) await doc.transform(meshopt({ encoder: MeshoptEncoder, level: "medium" }));
  const glb = await io.writeBinary(doc);
  const file = await writeOut(`models/${m.id}.glb`, glb);
  console.log(`mô hình ${m.id}: ${before} → ${triangles} tam giác, ${(glb.byteLength / 1024).toFixed(0)} KB`);
  if ("blendswap" in m) await creditBlendswap(m.blendswap);
  else await credit(m.polyhaven, "Mô hình");
  const r = (v: number) => Math.round(v * 1000) / 1000;
  return { file, bytes: glb.byteLength, triangles, bounds: [b.min.map(r) as [number, number, number], b.max.map(r) as [number, number, number]], anchors };
}

/**
 * Nhân vật có xương: giữ nguyên cây node và lưới (không flatten/join/giản lược: phá xương), không nén meshopt (lượng tử hoá
 * vị trí dời thang đo vào node, lưới có xương bỏ qua ma trận node). Blender xuất mọi vật liệu MakeHuman ở chế độ pha trộn
 * hai mặt: chuyển về đục một mặt (lông mày: cắt alpha), không thì sắp thứ tự sai, loang lổ.
 */
async function buildCharacter(c: NonNullable<Sources["characters"]>[number], io: NodeIO): Promise<ModelEntry | null> {
  const src = join(CACHE, "characters", c.glb);
  if (!(await exists(src))) {
    console.warn(`nhân vật ${c.id}: thiếu assets/cache/characters/${c.glb} (chạy scripts/assets/soldier.sh), bỏ qua`);
    return null;
  }
  const doc = await io.read(src);
  for (const mat of doc.getRoot().listMaterials()) {
    const alpha = /eyebrow|eyelash|short0|hair/i.test(mat.getName());
    mat.setAlphaMode(alpha ? "MASK" : "OPAQUE").setAlphaCutoff(0.5).setDoubleSided(alpha);
  }
  await doc.transform(dedup(), prune());
  await doc.transform(
    ktx2({ ...KTX_OPTS.normal, slots: /normalTexture/ }),
    ktx2({ ...KTX_OPTS.color, slots: /baseColorTexture|emissiveTexture/ }),
    ktx2({ ...KTX_OPTS.orm, slots: /metallicRoughnessTexture|occlusionTexture/ }),
  );
  const scene = doc.getRoot().getDefaultScene() ?? doc.getRoot().listScenes()[0]!;
  const b = getBounds(scene);
  const triangles = countTriangles(doc);
  const glb = await io.writeBinary(doc);
  const file = await writeOut(`models/${c.id}.glb`, glb);
  console.log(`nhân vật ${c.id}: ${triangles} tam giác, ${(glb.byteLength / 1024).toFixed(0)} KB`);
  for (const k of c.credits) {
    const line = `| Nhân vật | ${k.name} | ${k.author} | [MakeHuman](${k.url}) | CC0 |`;
    if (!credits.includes(line)) credits.push(line);
  }
  const r = (v: number) => Math.round(v * 1000) / 1000;
  return { file, bytes: glb.byteLength, triangles, bounds: [b.min.map(r) as [number, number, number], b.max.map(r) as [number, number, number]], anchors: {} };
}

// Bộ mã hoá basis in từng lát ảnh ra console.log: lọc bớt cho dễ đọc.
const log = console.log;
console.log = (...a: unknown[]) => {
  if (typeof a[0] === "string" && /^(Slice|Encoding|Mode|basis_|Total|Source|Using|Processing|ETC1S|UASTC|  )/.test(a[0])) return;
  log(...a);
};

async function main() {
  const sources: Sources = JSON.parse(await readFile(join(ROOT, "assets/sources.json"), "utf8"));
  await MeshoptEncoder.ready;
  await MeshoptSimplifier.ready;
  const io = new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({ "meshopt.encoder": MeshoptEncoder });
  const manifest: AssetManifest = { version: 1, textures: {}, models: {}, sprites: {} };
  for (const t of sources.textures) manifest.textures[t.id] = await buildTexture(t);
  for (const s of sources.sprites ?? []) manifest.sprites[s.id] = await buildSprite(s);
  for (const c of sources.cards ?? []) {
    const e = await buildCards(c);
    if (e) manifest.sprites[c.id] = e;
  }
  for (const m of sources.models) {
    const e = await buildModel(m, io);
    if (e) manifest.models[m.id] = e;
  }
  for (const c of sources.characters ?? []) {
    const e = await buildCharacter(c, io);
    if (e) manifest.models[c.id] = e;
  }
  await writeFile(join(OUT, "manifest.json"), JSON.stringify(manifest, null, 1));
  // Bản phát kèm game (Vercel, /real/: apps/client/public/real, có trong git): chỉ các mô hình súng góc nhất, để bản build
  // đặt VITE_ASSET_BASE=/real/ (không có CDN) vẫn có súng thật mà không kéo cả kho vân (gpu/assets.ts).
  const BUNDLE = join(ROOT, "apps/client/public/real");
  await rm(BUNDLE, { recursive: true, force: true });
  const guns = Object.fromEntries(Object.entries(manifest.models).filter(([id]) => id.startsWith("gun_")));
  for (const e of Object.values(guns)) {
    await mkdir(dirname(join(BUNDLE, e.file)), { recursive: true });
    await copyFile(join(OUT, e.file), join(BUNDLE, e.file));
  }
  await writeFile(join(BUNDLE, "manifest.json"), JSON.stringify({ version: manifest.version, textures: {}, models: guns, sprites: {} }, null, 1));
  // Cloudflare Pages: game ở domain khác nên cần CORS; tên tệp có hash (tex/, models/, sprites/) nên cache vĩnh viễn, manifest thì
  // không. Không đặt Cache-Control ở /*: Pages nối giá trị của mọi luật khớp (`! Cache-Control` không gỡ được), manifest
  // từng ra "immutable, max-age=31536000, max-age=60".
  await writeFile(
    join(OUT, "_headers"),
    [
      "/*",
      "  Access-Control-Allow-Origin: *",
      "/tex/*",
      "  Cache-Control: public, max-age=31536000, immutable",
      "/models/*",
      "  Cache-Control: public, max-age=31536000, immutable",
      "/sprites/*",
      "  Cache-Control: public, max-age=31536000, immutable",
      "/manifest.json",
      "  Cache-Control: public, max-age=60",
      "",
    ].join("\n"),
  );
  await writeFile(
    join(ROOT, "assets/CREDITS.md"),
    ["# Nguồn tài nguyên đồ hoạ", "", "Sinh tự động bởi `pnpm assets` từ `assets/sources.json`. Chỉ dùng tài nguyên CC0.", "", "| Loại | Tên | Tác giả | Nguồn | Giấy phép |", "|---|---|---|---|---|", ...credits, ""].join("\n"),
  );
  const total = [...Object.values(manifest.textures).flatMap((t) => Object.values(t.tiers).map((x) => x!.bytes)), ...Object.values(manifest.models).map((m) => m.bytes)].reduce((a, b) => a + b, 0);
  console.log(`xong: ${(total / 1024 / 1024).toFixed(1)} MB → ${OUT}`);
}

await main();

// Danh mục tài nguyên đồ hoạ đã nén (assets/out/manifest.json, do `pnpm assets` sinh ra): kiểu dữ liệu, kiểm tra hình
// dạng (tệp tải từ CDN, không tin mù quáng) và chọn mức chất lượng. Không phụ thuộc three để script build và test dùng chung.

export type AssetTier = "1k" | "2k";
/** Mức tài nguyên theo cấu hình đồ hoạ: "off" = giữ hình thủ tục (mức Thấp, hoặc không có CDN). */
export type AssetLevel = "off" | AssetTier;
export type TexChannel = "color" | "normal" | "orm";

export interface TexTier {
  color: string;
  normal: string;
  /** Kênh R = che khuất (AO), G = độ nhám, B = kim loại (quy ước glTF/three). */
  orm: string;
  bytes: number;
}

export interface ModelEntry {
  file: string;
  bytes: number;
  triangles: number;
  /** Khung bao [min, max] (mét, toạ độ mô hình). */
  bounds: [[number, number, number], [number, number, number]];
  /** Điểm gắn đặt tên trong mô hình (muzzle, rail…): vị trí theo toạ độ mô hình. */
  anchors: Record<string, [number, number, number]>;
}

/** Tấm ảnh ghép (WebP, có alpha) các mảnh cắt từ ảnh nguồn, vd. từng chiếc lá: `rects` [x, y, rộng, cao] (điểm ảnh),
 * mỗi mảnh nằm ngang, gốc (cuống) bên trái, ngọn bên phải. */
export interface SpriteEntry {
  file: string;
  bytes: number;
  rects: [number, number, number, number][];
}

export interface AssetManifest {
  version: 1;
  /** `meters`: bề rộng thật (mét) một lần lặp ảnh, theo số đo của nguồn; thiếu thì chỗ dùng tự chọn. */
  textures: Record<string, { tiers: Partial<Record<AssetTier, TexTier>>; meters?: number }>;
  models: Record<string, ModelEntry>;
  sprites: Record<string, SpriteEntry>;
}

const isNum = (v: unknown): v is number => typeof v === "number" && Number.isFinite(v);
const isStr = (v: unknown): v is string => typeof v === "string" && v.length > 0 && v.length < 300 && !v.includes("..");
const isVec3 = (v: unknown): v is [number, number, number] => Array.isArray(v) && v.length === 3 && v.every(isNum);
const isObj = (v: unknown): v is Record<string, unknown> => typeof v === "object" && v !== null && !Array.isArray(v);

/** Kiểm tra hình dạng manifest; sai thì null (game dùng hình thủ tục). Bỏ qua mục hỏng thay vì bỏ cả tệp. */
export function parseManifest(raw: unknown): AssetManifest | null {
  if (!isObj(raw) || raw.version !== 1 || !isObj(raw.textures) || !isObj(raw.models)) return null;
  const out: AssetManifest = { version: 1, textures: {}, models: {}, sprites: {} };
  for (const [id, t] of Object.entries(raw.textures)) {
    if (!isObj(t) || !isObj(t.tiers)) continue;
    const tiers: Partial<Record<AssetTier, TexTier>> = {};
    for (const tier of ["1k", "2k"] as const) {
      const v = t.tiers[tier];
      if (isObj(v) && isStr(v.color) && isStr(v.normal) && isStr(v.orm) && isNum(v.bytes)) tiers[tier] = { color: v.color, normal: v.normal, orm: v.orm, bytes: v.bytes };
    }
    if (!Object.keys(tiers).length) continue;
    out.textures[id] = isNum(t.meters) && t.meters > 0.05 && t.meters < 100 ? { tiers, meters: t.meters } : { tiers };
  }
  for (const [id, m] of Object.entries(raw.models)) {
    if (!isObj(m) || !isStr(m.file) || !isNum(m.bytes) || !isNum(m.triangles) || !Array.isArray(m.bounds) || !isVec3(m.bounds[0]) || !isVec3(m.bounds[1])) continue;
    const anchors: Record<string, [number, number, number]> = {};
    if (isObj(m.anchors)) for (const [k, v] of Object.entries(m.anchors)) if (isVec3(v)) anchors[k] = v;
    out.models[id] = { file: m.file, bytes: m.bytes, triangles: m.triangles, bounds: [m.bounds[0], m.bounds[1]], anchors };
  }
  // Manifest cũ không có sprites.
  for (const [id, s] of Object.entries(isObj(raw.sprites) ? raw.sprites : {})) {
    if (!isObj(s) || !isStr(s.file) || !isNum(s.bytes) || !Array.isArray(s.rects)) continue;
    const rects = s.rects.filter((r): r is [number, number, number, number] => Array.isArray(r) && r.length === 4 && r.every(isNum) && r[2]! > 0 && r[3]! > 0);
    if (rects.length) out.sprites[id] = { file: s.file, bytes: s.bytes, rects };
  }
  return out;
}

/** Mức vân dùng được: đúng mức muốn nếu có, không thì mức gần nhất có sẵn; "off" hoặc không có gì thì null. */
export function pickTier(level: AssetLevel, tiers: Partial<Record<AssetTier, TexTier>>): TexTier | null {
  if (level === "off") return null;
  const order: AssetTier[] = level === "2k" ? ["2k", "1k"] : ["1k", "2k"];
  for (const t of order) if (tiers[t]) return tiers[t]!;
  return null;
}

/** Ghép gốc tài nguyên (có hoặc không có "/" cuối) với đường dẫn tương đối trong manifest. */
export function assetUrl(base: string, path: string): string {
  return base.endsWith("/") ? base + path : `${base}/${path}`;
}

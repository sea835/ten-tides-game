import type { AssetLevel } from "./gpu/assetManifest.ts";
import { useSyncExternalStore } from "react";
import { platform } from "./platform.ts";

// Cài đặt đồ hoạ, nhớ theo trình duyệt. Ba mức chất lượng:
// - "high": hậu kỳ đủ (bóng tối ở khe, quầng sáng, khử răng cưa), bóng đổ nét, cỏ dày, ánh sáng lấy từ bầu trời.
// - "medium": bỏ bóng tối ở khe (AO), bóng đổ cập nhật thưa hơn, cỏ thưa hơn.
// - "low": cho máy yếu, không hậu kỳ, không vân chất liệu, không thảm cỏ, bóng đổ nhẹ.
// Kèm giới hạn khung hình (mặc định 60, đỡ nóng máy và ồn quạt), độ phân giải vẽ tối đa, và tự hạ độ phân giải khi
// máy không theo kịp. Phím P đổi mức chất lượng, F3 bật bảng số liệu hiệu năng.

export type Quality = "high" | "medium" | "low";

export interface GraphicsSettings {
  quality: Quality;
  /** Số khung hình tối đa mỗi giây (0 là không giới hạn, theo tần số màn hình). */
  fpsCap: number;
  /** Tỉ lệ điểm ảnh tối đa khi vẽ (0 là tự chọn theo mức chất lượng). Màn Retina là 2, vẽ đủ thì nặng gấp bốn lần 1. */
  maxDpr: number;
  /** Tự hạ độ phân giải khi số khung hình tụt dưới mức giới hạn, nâng lại khi máy rảnh. */
  adaptive: boolean;
}

/** Thông số dựng hình theo mức chất lượng. */
export interface Profile {
  /** Tỉ lệ điểm ảnh tối đa mặc định. */
  dpr: number;
  shadowMap: number;
  /** Nửa cạnh vùng có bóng đổ quanh người chơi (mét). */
  shadowExtent: number;
  /** Số lần vẽ lại bóng đổ mỗi giây (0 là mỗi khung hình). */
  shadowHz: number;
  shadowRadius: number;
  /** Hậu kỳ: "full" có AO, "lite" chỉ quầng sáng, tone map và khử răng cưa, "none" không có. */
  post: "full" | "lite" | "none";
  /** Số lá cỏ của thảm cỏ quanh camera (0 là không có thảm cỏ). */
  grass: number;
  /** Thảm cỏ nhận bóng đổ (100 nghìn lá × tra bóng hai lần, nặng): chỉ mức Cao; mức khác lá cỏ ăn màu đất đã chụp sẵn. */
  grassShadow: boolean;
  /** Mật độ bụi cây, cỏ khóm rải sẵn (1 là đủ). */
  vegetation: number;
  /** Nhân tầm vẽ của cây cỏ (1 là đủ): cụm ở xa hơn thì ẩn. */
  drawDistance: number;
  /** Ánh sáng môi trường lấy từ bầu trời. */
  ibl: boolean;
  /** Vân chất liệu phủ lên mọi vật. */
  detail: boolean;
  /**
   * Bề mặt công trình kiểu mới (Structures.tsx): gạch dựng trong shader, vát cạnh giả, sơn tróc mép, kim loại có nhám
   * và độ kim loại thay đổi theo vết mòn. Đổi đồ thị shader của vật liệu khối hộp nên quyết lúc dựng (đổi mức thì dựng lại).
   */
  surface: boolean;
  /**
   * Tài nguyên đồ hoạ thật (vân PBR KTX2, mô hình GLB — REALISM-R3-PLAN.md): "off" giữ hình thủ tục, "1k"/"2k" là độ
   * phân giải vân. Chỉ đổi ảnh gắn vào vật liệu (không đổi đồ thị shader), nên đổi mức không phải dịch lại shader.
   */
  assets: AssetLevel;
  /** Số ô lưới mỗi cạnh của mặt biển (đỉnh dồn về gần camera; 180 ô ≈ 65 nghìn tam giác, trước đây 300–360). */
  water: number;
  /**
   * Mặt nước phản chiếu người, xe, lửa nổ (vẽ lại cảnh nhìn từ dưới mặt nước): tỉ lệ độ phân giải so với màn hình,
   * 0 là tắt (chỉ phản chiếu bầu trời tính trong shader).
   */
  reflect: number;
  rain: number;
  snow: number;
}

export const PROFILES: Record<Quality, Profile> = {
  high: { dpr: 2, shadowMap: 2048, shadowExtent: 55, shadowHz: 40, shadowRadius: 4, post: "full", grass: 100000, grassShadow: true, vegetation: 1, drawDistance: 1, ibl: true, detail: true, surface: true, assets: "2k", water: 180, reflect: 0.5, rain: 1600, snow: 2400 },
  medium: { dpr: 1.35, shadowMap: 2048, shadowExtent: 45, shadowHz: 30, shadowRadius: 3, post: "lite", grass: 50000, grassShadow: false, vegetation: 0.65, drawDistance: 0.8, ibl: true, detail: true, surface: true, assets: "1k", water: 160, reflect: 0, rain: 1000, snow: 1500 },
  low: { dpr: 0.85, shadowMap: 1024, shadowExtent: 35, shadowHz: 20, shadowRadius: 1, post: "none", grass: 0, grassShadow: false, vegetation: 0.35, drawDistance: 0.65, ibl: false, detail: false, surface: false, assets: "off", water: 120, reflect: 0, rain: 600, snow: 900 },
};

export const QUALITY_LABEL: Record<Quality, string> = { high: "Cao", medium: "Trung bình", low: "Thấp" };
const ORDER: Quality[] = ["high", "medium", "low"];

const KEY = "tentides.graphics";
const OLD_KEY = "tentides.quality";

function guessQuality(): Quality {
  // Vẽ bằng CPU (tắt tăng tốc phần cứng, card bị trình duyệt chặn) hay card tích hợp đời cũ (Intel HD/UHD): mức Thấp.
  // Máy ít nhân hoặc màn hình cảm ứng (thường là điện thoại) cũng chạy nhẹ. Còn lại mặc định Trung bình: đo trên
  // M5 Pro, mức Cao giữ 60 khung hình vẫn bắt GPU làm gần hết sức (nóng, quạt kêu), Trung bình chỉ còn khoảng nửa.
  const tier = platform().tier;
  if (tier === "software" || tier === "weak") return "low";
  const cores = navigator.hardwareConcurrency ?? 8;
  if (cores <= 4 || matchMedia("(pointer: coarse)").matches) return "low";
  return "medium";
}

export const DEFAULT_GRAPHICS: GraphicsSettings = { quality: "medium", fpsCap: 60, maxDpr: 0, adaptive: true };

function load(): GraphicsSettings {
  try {
    const raw = localStorage.getItem(KEY);
    if (raw) {
      const saved = { ...DEFAULT_GRAPHICS, ...JSON.parse(raw) } as GraphicsSettings;
      if (ORDER.includes(saved.quality)) return saved;
    }
    // Bản cũ chỉ lưu mức chất lượng.
    const old = localStorage.getItem(OLD_KEY);
    if (old === "high" || old === "low") return { ...DEFAULT_GRAPHICS, quality: old };
  } catch {
    // Không đọc được thì đoán theo máy.
  }
  return { ...DEFAULT_GRAPHICS, quality: guessQuality() };
}

let current: GraphicsSettings = load();
const listeners = new Set<() => void>();

/**
 * Kính mờ (backdrop-filter) của menu chỉ bật ở mức Cao: đặt trên cảnh 3D đang chạy, trình duyệt phải làm mờ lại cả
 * vùng phía sau mỗi khung hình (rất nặng trên Windows, card tích hợp). Mức khác dùng nền kính đục hơn (CSS đọc
 * `html[data-glass]`). `data-os` để CSS chỉnh riêng từng hệ điều hành nếu cần.
 */
function applyDocument() {
  const root = document.documentElement;
  root.dataset.glass = current.quality === "high" ? "on" : "off";
  root.dataset.os = platform().os;
}
applyDocument();

function emit() {
  applyDocument();
  listeners.forEach((l) => l());
}

export function getGraphics(): GraphicsSettings {
  return current;
}

export function setGraphics(patch: Partial<GraphicsSettings>) {
  current = { ...current, ...patch };
  try {
    localStorage.setItem(KEY, JSON.stringify(current));
  } catch {
    // Không lưu được thì chỉ đổi trong lần chơi này.
  }
  emit();
}

export function setQuality(next: Quality) {
  if (next !== current.quality) setGraphics({ quality: next });
}

/** Phím P: Cao → Trung bình → Thấp → Cao. */
export function cycleQuality() {
  setQuality(ORDER[(ORDER.indexOf(current.quality) + 1) % ORDER.length]!);
}

function subscribe(l: () => void) {
  listeners.add(l);
  return () => {
    listeners.delete(l);
  };
}

export function useGraphics(): GraphicsSettings {
  return useSyncExternalStore(subscribe, () => current);
}

export function useQuality(): Quality {
  return useSyncExternalStore(subscribe, () => current.quality);
}

/**
 * Chỉ khi dev: đè từng thông số của mức đồ hoạ bằng tham số `?gfx={...}` trên địa chỉ (JSON của một phần Profile),
 * vd. `?gfx={"detail":true,"grass":8000}` trên nền mức Thấp. Để soi riêng một tính năng trên máy yếu (hay trình duyệt
 * không màn hình vẽ bằng CPU) mà không phải bật cả mức Cao.
 */
function devOverrides(): Partial<Profile> {
  if (!import.meta.env.DEV) return {};
  try {
    const raw = new URLSearchParams(location.search).get("gfx");
    return raw ? (JSON.parse(raw) as Partial<Profile>) : {};
  } catch {
    return {};
  }
}
const OVERRIDES = devOverrides();
const merged = new Map<Quality, Profile>();

/** Thông số dựng hình của một mức chất lượng (đã tính phần đè khi dev). */
export function profileOf(quality: Quality): Profile {
  let p = merged.get(quality);
  if (!p) merged.set(quality, (p = { ...PROFILES[quality], ...OVERRIDES }));
  return p;
}

export function useProfile(): Profile {
  return profileOf(useQuality());
}

/** Tỉ lệ điểm ảnh tối đa đang dùng (theo cài đặt hoặc theo mức chất lượng), không vượt quá màn hình thật. */
export function targetDpr(g: GraphicsSettings): number {
  const cap = g.maxDpr > 0 ? g.maxDpr : profileOf(g.quality).dpr;
  return Math.max(0.5, Math.min(window.devicePixelRatio || 1, cap));
}

/**
 * Gợi ý cho vòng lặp vẽ: `idle` (phòng đang tạm dừng, cảnh gần như đứng yên) hay `covered` (cảnh bị nền sảnh 3D che
 * kín, vd. Trung tâm chỉ huy) thì vẽ thưa lại.
 */
export const renderHints = { idle: false, covered: false };

// ---------------------------------------------------------------------------- số liệu hiệu năng (F3)

/** Số liệu đo mỗi nửa giây, bảng F3 đọc. */
export const perfStats = {
  fps: 0,
  /** Thời gian trung bình giữa hai khung hình (ms). */
  frameMs: 0,
  /** Khung hình chậm nhất trong nửa giây vừa qua (ms). */
  worstMs: 0,
  /** Thời gian chạy logic và gửi lệnh vẽ của một khung hình trên CPU (ms). */
  cpuMs: 0,
  /** Trong đó, phần dựng và gửi lệnh vẽ (ma trận cảnh, lưới gộp, renderer): làm mượt theo thời gian (ms). */
  drawMs: 0,
  calls: 0,
  triangles: 0,
  geometries: 0,
  textures: 0,
  programs: 0,
  dpr: 1,
  /** Hệ số độ phân giải của chế độ tự thích ứng (1 là đủ). */
  scale: 1,
};

let statsOpen = false;
const statsListeners = new Set<() => void>();

export function toggleStats() {
  statsOpen = !statsOpen;
  statsListeners.forEach((l) => l());
}

export function useStatsOpen(): boolean {
  return useSyncExternalStore(
    (l) => {
      statsListeners.add(l);
      return () => {
        statsListeners.delete(l);
      };
    },
    () => statsOpen,
  );
}

import { useSyncExternalStore } from "react";

// Cài đặt điều khiển của người chơi, nhớ theo trình duyệt: độ nhạy chuột (thường, khi ngắm, khi dùng ống ngắm),
// đảo trục dọc, giữ hay bấm để ngắm, góc nhìn rộng. Đổi trong bảng Cài đặt (phím Esc hoặc nút bánh răng).

export interface Settings {
  /** Độ nhạy chuột (1 là mặc định). */
  sensitivity: number;
  /** Nhân thêm khi ngắm thường (không ống) và khi nhìn qua ống ngắm. */
  adsSensitivity: number;
  scopeSensitivity: number;
  invertY: boolean;
  /** true: bấm chuột phải một lần để ngắm, bấm lần nữa thôi ngắm. false: giữ để ngắm. */
  toggleAim: boolean;
  /** Góc nhìn DỌC (độ): three.js PerspectiveCamera.fov là góc dọc, 70° ở màn 16:9 là ~102° ngang. */
  fov: number;
  /** Làm mượt chuột (0 tắt, 1 mượt nhất): camera đuổi theo góc chuột trong vài phần trăm giây, khỏi giật cục. */
  smoothing: number;
  /** Camera nhún theo bước chân, cú đáp đất (0 tắt, 1 đầy đủ). */
  headBob: number;
}

const KEY = "tentides.settings";
const ZOOM_LINEAR = "tentides.settings.zoomLinear";
// Mặc định ngắm/ống giữ đúng tốc độ cũ ở ~1,3x và 4x (công thức cũ chia sqrt(zoom), nay chia zoom).
export const DEFAULT_SETTINGS: Settings = { sensitivity: 1, adsSensitivity: 0.85, scopeSensitivity: 1.1, invertY: false, toggleAim: false, fov: 70, smoothing: 0.35, headBob: 1 };

function load(): Settings {
  try {
    const raw = localStorage.getItem(KEY);
    if (raw) {
      const saved = JSON.parse(raw) as Partial<Settings>;
      // Cài đặt lưu theo công thức độ nhạy cũ (chia sqrt(zoom)): quy đổi một lần để 4x và ~1,3x giữ tốc độ như trước.
      if (!localStorage.getItem(ZOOM_LINEAR)) {
        if (saved.scopeSensitivity) saved.scopeSensitivity = Math.min(3, saved.scopeSensitivity * 2);
        if (saved.adsSensitivity) saved.adsSensitivity = Math.min(2, saved.adsSensitivity * (0.85 / 0.75));
        localStorage.setItem(KEY, JSON.stringify(saved));
      }
      localStorage.setItem(ZOOM_LINEAR, "1");
      return { ...DEFAULT_SETTINGS, ...saved };
    }
    localStorage.setItem(ZOOM_LINEAR, "1");
  } catch {
    // Không đọc được thì dùng mặc định.
  }
  return { ...DEFAULT_SETTINGS };
}

let current: Settings = load();
const listeners = new Set<() => void>();

export function getSettings(): Settings {
  return current;
}

export function setSettings(patch: Partial<Settings>) {
  current = { ...current, ...patch };
  try {
    localStorage.setItem(KEY, JSON.stringify(current));
  } catch {
    // Không lưu được thì chỉ đổi trong lần chơi này.
  }
  listeners.forEach((l) => l());
}

export function useSettings(): Settings {
  return useSyncExternalStore(
    (l) => {
      listeners.add(l);
      return () => listeners.delete(l);
    },
    () => current,
  );
}

/** Mức phóng đại đang ngắm (1 là không ngắm), LocalPlayer và bộ bắn súng ghi; input đọc để giảm độ nhạy. */
export const aimZoom = { value: 1 };

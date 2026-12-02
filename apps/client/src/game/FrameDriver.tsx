import { useEffect, useRef, useState } from "react";
import { advance, useStore, useThree } from "@react-three/fiber";
import type { WebGPURenderer } from "three/webgpu";
import { getGraphics, perfStats, renderHints, targetDpr, useGraphics, useStatsOpen } from "./graphics.ts";
import { paceInterval } from "./pacing.ts";
import { rendererInfo } from "./gpu/renderer.ts";
import { warm } from "./shaderPrep.ts";

// Vòng lặp vẽ tự quản (Canvas đặt frameloop="never"): vẽ tối đa `fpsCap` khung hình mỗi giây thay vì theo tần số
// màn hình (màn 120 Hz thì GPU làm gấp đôi mà mắt khó thấy khác, máy nóng, quạt rú). Nhịp vẽ là một số nguyên lần chu
// kỳ màn hình (paceInterval) để các khung cách đều nhau: màn 144 Hz giới hạn 60 thì vẽ đều 72 khung (cách 2 nhịp)
// thay vì 60 khung lệch nhịp 14 ms / 21 ms (mắt thấy giật dù số khung đủ). Cửa sổ không được chọn (đang xem cửa sổ
// khác) hay phòng đang tạm dừng thì hạ còn 20 khung hình; cảnh bị Trung tâm chỉ huy che kín thì gần như dừng.
// Chế độ tự thích ứng hạ độ phân giải vẽ khi không theo kịp giới hạn và nâng lại khi máy rảnh. Đo số liệu cho bảng F3.

/** Không bao giờ vẽ mờ hơn mức này (điểm ảnh vẽ trên mỗi điểm ảnh CSS). */
const MIN_DPR = 0.75;
/** Số khung hình khi cửa sổ không được chọn. */
const BACKGROUND_FPS = 20;
/** Số khung hình khi cảnh bị nền 3D của menu che kín (vẫn chạy logic, dịch sẵn shader, chỉ không cần vẽ mượt). */
const COVERED_FPS = 6;

/**
 * `onDpr`: báo độ phân giải cần vẽ cho nơi giữ prop `dpr` của <Canvas>. Không gọi `setDpr` của R3F ở đây: mỗi lần
 * Canvas render lại (đổi kích thước cửa sổ, kéo sang màn hình khác) R3F áp lại prop `dpr`, đè mất giá trị vừa đặt (bảng
 * F3 báo 2.00x mà canvas vẫn vẽ 1x, hình mờ; hoặc ngược lại vẽ 2x trên màn 1x, nặng gấp bốn).
 */
export function FrameDriver({ onDpr }: { onDpr: (dpr: number) => void }) {
  const store = useStore();
  const gl = useThree((s) => s.gl);
  const g = useGraphics();

  // Độ phân giải: theo cài đặt, nhân hệ số tự thích ứng.
  const [scale, setScaleState] = useState(1);
  const scaleRef = useRef(1);
  const setScale = (v: number) => {
    scaleRef.current = v;
    setScaleState(v);
  };
  useEffect(() => {
    const apply = () => {
      const dpr = Math.max(MIN_DPR, targetDpr(getGraphics()) * scale);
      perfStats.dpr = dpr;
      perfStats.scale = scale;
      onDpr(dpr);
    };
    apply();
    // Kéo cửa sổ sang màn hình khác thì tỉ lệ điểm ảnh của màn hình đổi.
    window.addEventListener("resize", apply);
    return () => window.removeEventListener("resize", apply);
  }, [g.quality, g.maxDpr, scale, onDpr]);
  // Đổi cài đặt đồ hoạ thì bắt đầu lại từ độ phân giải đủ.
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useEffect(() => setScale(1), [g.quality, g.maxDpr, g.adaptive]);

  useEffect(() => {
    // Tự đếm lệnh vẽ của cả khung hình (hậu kỳ và bóng đổ vẽ nhiều lượt, để tự reset thì chỉ còn số của lượt cuối).
    // WebGPURenderer: `render.calls` đếm số lần gọi render() (không phải lệnh vẽ), lệnh vẽ thật nằm ở `drawCalls`.
    const info = (gl as unknown as WebGPURenderer).info;
    info.autoReset = false;
    let focused = document.hasFocus();
    const onFocus = () => (focused = true);
    const onBlur = () => (focused = false);
    window.addEventListener("focus", onFocus);
    window.addEventListener("blur", onBlur);

    let raf = 0;
    let base = -1;
    let last = -Infinity;
    // Chu kỳ màn hình (ms): trung vị khoảng cách giữa các lần gọi requestAnimationFrame gần đây.
    const deltas: number[] = [];
    let prevRaf = -1;
    let period = 0;
    // Số liệu gom trong từng nửa giây.
    let windowStart = 0;
    let frames = 0;
    let worst = 0;
    let cpu = 0;
    let prevFrame = 0;
    // Tự thích ứng: đếm số lần đo liên tiếp chậm / dư sức.
    let slow = 0;
    let spare = 0;

    const loop = (t: number) => {
      raf = requestAnimationFrame(loop);
      if (prevRaf >= 0) {
        const d = t - prevRaf;
        // Bỏ các quãng tab bị ẩn, khung bị trễ lâu.
        if (d > 2 && d < 50) {
          deltas.push(d);
          if (deltas.length > 40) deltas.shift();
          if (deltas.length >= 10 && deltas.length % 5 === 0) period = [...deltas].sort((a, b) => a - b)[deltas.length >> 1]!;
        }
      }
      prevRaf = t;
      const settings = getGraphics();
      const active = focused && !renderHints.idle && !renderHints.covered;
      const cap = renderHints.covered ? COVERED_FPS : active ? settings.fpsCap : Math.min(settings.fpsCap || BACKGROUND_FPS, BACKGROUND_FPS);
      if (cap > 0) {
        const interval = paceInterval(cap, period);
        const elapsed = t - last;
        // Dung sai nửa chu kỳ màn hình: rAF lệch nhịp vài phần mười ms vẫn vẽ đúng khung đã định.
        if (elapsed < interval - (period > 0 ? period * 0.5 : interval * 0.1)) return;
        last = elapsed > interval * 2 ? t : last + interval;
      }
      if (base < 0) {
        base = t;
        windowStart = t;
        prevFrame = t;
      }
      info.reset();
      const c0 = performance.now();
      advance((t - base) / 1000, true, store.getState());
      cpu += performance.now() - c0;
      frames++;
      worst = Math.max(worst, t - prevFrame);
      prevFrame = t;

      const span = t - windowStart;
      if (span < 500) return;
      const fps = (frames * 1000) / span;
      perfStats.fps = fps;
      perfStats.frameMs = span / frames;
      perfStats.worstMs = worst;
      perfStats.cpuMs = cpu / frames;
      // Mỗi khung có nhiều lượt (bóng động, bóng tĩnh, cảnh, súng trước mặt, các bước hậu kỳ): `info` cộng dồn cả khung
      // vì đã tắt tự reset và ta reset đầu mỗi khung; ở đây đọc số của khung vừa xong.
      perfStats.calls = info.render.drawCalls;
      perfStats.triangles = info.render.triangles;
      perfStats.geometries = info.memory.geometries;
      perfStats.textures = info.memory.textures;
      perfStats.programs = info.memory.programs;

      // Nửa giây có một khung chậm vọt lên so với phần còn lại là khựng (tải cảnh, dịch shader; `warm.jobs` là đang dịch ở nền), không phải GPU đuối: hạ độ
      // phân giải chỉ làm hình mờ. GPU đuối thật thì mọi khung chậm đều nhau.
      const hitch = worst > 100 && worst > (span / frames) * 3;
      if (!hitch && warm.jobs === 0 && settings.adaptive && focused && !renderHints.idle && !renderHints.covered && document.visibilityState === "visible") {
        const goal = cap > 0 ? 1000 / paceInterval(cap, period) : 60;
        // Chậm vì CPU (logic, React) thì hạ độ phân giải cũng vô ích.
        const gpuBound = perfStats.cpuMs < (1000 / goal) * 0.6;
        if (fps < goal * 0.8 && gpuBound) {
          spare = 0;
          if (++slow >= 3 && scaleRef.current > 0.6) {
            slow = 0;
            setScale(Math.round((scaleRef.current - 0.1) * 100) / 100);
          }
        } else if (fps >= goal * 0.95) {
          slow = 0;
          if (++spare >= 10 && scaleRef.current < 1) {
            spare = 0;
            setScale(Math.min(1, Math.round((scaleRef.current + 0.1) * 100) / 100));
          }
        } else {
          slow = 0;
          spare = 0;
        }
      }
      windowStart = t;
      frames = 0;
      worst = 0;
      cpu = 0;
    };
    raf = requestAnimationFrame(loop);
    return () => {
      cancelAnimationFrame(raf);
      window.removeEventListener("focus", onFocus);
      window.removeEventListener("blur", onBlur);
      info.autoReset = true;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [gl, store]);

  return null;
}

/** Bảng số liệu hiệu năng góc màn hình (F3). */
export function PerfOverlay() {
  const open = useStatsOpen();
  const g = useGraphics();
  const [, tick] = useState(0);
  useEffect(() => {
    if (!open) return;
    const timer = setInterval(() => tick((n) => n + 1), 500);
    return () => clearInterval(timer);
  }, [open]);
  if (!open) return null;
  const s = perfStats;
  const fmt = (n: number) => (n >= 1e6 ? `${(n / 1e6).toFixed(2)}M` : n >= 1e3 ? `${(n / 1e3).toFixed(1)}k` : String(n));
  return (
    <div className="perf-overlay">
      <b>{s.fps.toFixed(0)} FPS</b> <span>/ {g.fpsCap || "∞"}</span>
      <div>khung {s.frameMs.toFixed(1)} ms · chậm nhất {s.worstMs.toFixed(0)} ms</div>
      <div>
        CPU {s.cpuMs.toFixed(1)} ms/khung · riêng vẽ {s.drawMs.toFixed(1)} ms
      </div>
      <div>
        {fmt(s.calls)} lệnh vẽ · {fmt(s.triangles)} tam giác
      </div>
      <div>
        độ phân giải {s.dpr.toFixed(2)}x{s.scale < 1 ? ` (tự hạ ${Math.round(s.scale * 100)}%)` : ""}
      </div>
      <div>
        {s.geometries} hình · {s.textures} ảnh · {s.programs} shader
      </div>
      <div>nền {rendererInfo.backend === "webgpu" ? "WebGPU" : rendererInfo.backend === "webgl2" ? "WebGL 2 (dự phòng)" : "?"}</div>
    </div>
  );
}

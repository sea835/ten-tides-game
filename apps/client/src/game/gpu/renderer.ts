import { attachAssetRenderer } from "./assets.ts";
import { Mesh } from "three";
import { WebGPURenderer } from "three/webgpu";

// Mọi canvas của game (trận đấu, sảnh 3D, Kho quân nhu, bục vinh danh) dựng hình bằng WebGPURenderer của three.js:
// chạy WebGPU khi trình duyệt có, tự lùi về WebGL 2 khi không. Vật liệu, hiệu ứng viết bằng TSL (three/tsl) nên cùng
// một mã chạy trên cả hai nền. Thêm `?webgl` vào địa chỉ để ép nền WebGL 2 (kiểm tra máy không có WebGPU).

export interface RendererOptions {
  antialias?: boolean;
  alpha?: boolean;
  stencil?: boolean;
  powerPreference?: "high-performance" | "low-power";
}

const FORCE_WEBGL = typeof location !== "undefined" && new URLSearchParams(location.search).has("webgl");

// Mesh không có dispose(): vật bị gỡ mà hình, vật liệu dùng chung còn sống thì trạng thái vẽ của nó (RenderObject) nằm lại
// mãi. R3F gọi dispose() của vật bị gỡ: cho Mesh phát sự kiện để renderer dọn.
(Mesh.prototype as unknown as { dispose?: () => void }).dispose ??= function (this: Mesh) {
  this.dispatchEvent({ type: "dispose" } as never);
};

/** Renderer đang chạy của canvas trận đấu (để công cụ kiểm tra và bảng F3 đọc). */
export const rendererInfo = { backend: "" as "" | "webgpu" | "webgl2" };

interface Internals {
  backend: {
    capabilities?: { getUniformBufferLimit?: () => number };
    updateBinding(b: { buffer?: { byteLength: number }; updateRanges: unknown[]; clearUpdateRanges(): void }): void;
  };
}

function tuneBackend(renderer: WebGPURenderer) {
  const { backend } = renderer as unknown as Internals;
  // three để ma trận của InstancedMesh ≤ 1024 vật trong bộ đệm uniform có cỡ ghi thẳng vào mã shader: mỗi số lượng vật ra
  // một mã khác, một pipeline khác. Giới hạn 0 đưa ma trận sang thuộc tính đỉnh, mã giống nhau dùng chung pipeline (đo
  // trên M5 Pro: 1529 pipeline còn 139, màn chờ vào trận 8,7 s còn 3 s).
  if (backend.capabilities) backend.capabilities.getUniformBufferLimit = () => 0;
  // Nhóm uniform của một vật chừng vài trăm byte: three ghi từng mẩu vừa đổi (đo: hơn 4000 lần writeBuffer mỗi khung), gửi
  // cả nhóm một lần.
  const write = backend.updateBinding?.bind(backend);
  if (write)
    backend.updateBinding = (b) => {
      if (b.updateRanges.length > 1 && b.buffer && b.buffer.byteLength <= 4096) b.clearUpdateRanges();
      write(b);
    };
}

/**
 * Hàm tạo renderer cho prop `gl` của <Canvas> (R3F chờ được hàm async): `gl={makeRenderer({ antialias: true })}`.
 * R3F truyền vào canvas và các thông số mặc định; `options` đè lên.
 */
export function makeRenderer(options: RendererOptions = {}) {
  return async (props: unknown) => {
    const renderer = new WebGPURenderer({ ...(props as object), ...options, forceWebGL: FORCE_WEBGL } as ConstructorParameters<typeof WebGPURenderer>[0]);
    await renderer.init();
    tuneBackend(renderer);
    attachAssetRenderer(renderer);
    rendererInfo.backend = (renderer.backend as { isWebGPUBackend?: boolean }).isWebGPUBackend ? "webgpu" : "webgl2";
    // R3F khai báo kiểu theo WebGLRenderer; WebGPURenderer cùng giao diện ở những chỗ R3F dùng.
    return renderer as never;
  };
}

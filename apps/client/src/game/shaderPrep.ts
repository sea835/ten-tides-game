import type { Camera, DirectionalLight, Material, Mesh, Object3D, RenderTarget, Scene } from "three";
import type { WebGPURenderer } from "three/webgpu";
import { detailMesh, detailScene } from "./textures.ts";
import { staticShadowLights } from "./staticShadow.ts";
import { renderHints } from "./graphics.ts";

// Dịch sẵn shader để khỏi khựng hình giữa trận. WebGPURenderer dựng node và tạo pipeline của một vật liệu ngay lần
// đầu vẽ nó, và lần đó chặn cả khung hình (WebGPU: createRenderPipeline; nền WebGL 2: dịch GLSL, trên Windows qua
// ANGLE → Direct3D 11 còn chậm hơn nhiều). Ở đây: vá vân trước (để shader dịch sẵn đúng là bản sẽ dùng), rồi dịch
// bằng compileAsync (tạo pipeline bất đồng bộ, không chặn khung hình).
//
// Pipeline phụ thuộc đích vẽ (định dạng, số mẫu MSAA của ảnh đích): có hậu kỳ thì cảnh vẽ vào ảnh của `pass`, không thì
// vẽ ra màn hình; dịch sai đích thì lúc vẽ thật vẫn phải dịch lại. Nên nơi dựng chuỗi vẽ (Game.tsx) khai báo các đích
// thật qua `setPrepTargets`.

/**
 * Một đích vẽ cần dịch sẵn: `target` null là màn hình; `camera` riêng nếu lượt đó dùng camera khác (lớp súng trước mặt,
 * ảnh phản chiếu). `nested`: lượt này vẽ lồng bên trong lượt vẽ cảnh chính (ảnh phản chiếu mặt nước).
 */
export interface PrepTarget {
  target: RenderTarget | null;
  camera?: Camera;
  nested?: boolean;
}

let prepTargets: PrepTarget[] = [{ target: null }];
/** Đích vẽ phụ do nơi khác khai báo (ảnh phản chiếu của Water.tsx): hàm trả đích hiện tại, hoặc null khi chưa có. */
export const extraPrepTargets = new Set<(camera: Camera) => PrepTarget | null>();

/**
 * Trạng thái dịch sẵn (ShaderWarmup đặt lại mỗi khi dựng bản đồ mới hay rời sảnh vào trận, bật khi dịch xong). Chưa
 * `ready` thì RenderDriver không vẽ cảnh (menu đang che, hay lớp phủ WarmOverlay): lần vẽ đầu dựng node của mọi vật
 * liệu ĐỒNG BỘ (đo trên M5 Pro: treo luồng chính 4–10 giây), còn compileAsync làm đúng việc đó nhưng nhả luồng chính
 * sau mỗi vật. `jobs`: số lượt dịch đang chạy (FrameDriver không hạ độ phân giải lúc đó). `probed`: đã vẽ khung dò để các đích vẽ có ngữ cảnh thật.
 */
export const warm = { ready: false, probed: false, jobs: 0 };
const warmListeners = new Set<() => void>();

export function setWarm(ready: boolean) {
  if (warm.ready === ready) return;
  warm.ready = ready;
  warmListeners.forEach((l) => l());
}

export function subscribeWarm(l: () => void) {
  warmListeners.add(l);
  return () => void warmListeners.delete(l);
}

// WebGPURenderer (three 0.186) định danh ngữ cảnh vẽ theo cả ĐỘ SÂU LỒNG của lệnh render (`_callDepth`): cảnh chính vẽ
// lồng trong chuỗi hậu kỳ (độ sâu 3), còn compileAsync luôn hỏi ngữ cảnh ở độ sâu 0. Khoá đệm shader của vật liệu có
// chứa mã ngữ cảnh, nên để nguyên thì mọi thứ dịch sẵn đều nằm ở một ngữ cảnh không bao giờ được vẽ, lúc vẽ thật vẫn
// dựng lại hết (đo: 1879 bản shader, gần nửa là bản thừa). Ta ghi lại độ sâu thật của từng đích vẽ mỗi lần nó được
// vẽ, và khi compileAsync hỏi ngữ cảnh (không truyền độ sâu) thì trả ngữ cảnh ở đúng độ sâu đó.
const realDepth = new WeakMap<RenderTarget, number>();
/** Độ sâu để dùng cho lần hỏi ngữ cảnh kế tiếp của compileAsync; null khi không đang dịch (lời gọi khác giữ nguyên). */
let prepDepth: number | null = null;
const hooked = new WeakSet<object>();

interface Contexts {
  get(target?: RenderTarget | null, mrt?: unknown, depth?: number): unknown;
}
interface Internals {
  _renderContexts?: Contexts;
  _currentRenderContext: unknown;
  _nodes?: { _createNodeBuilder(o: { context: unknown }, material: unknown): { _getBindGroup(...args: unknown[]): unknown } };
}

function hookContexts(gl: WebGPURenderer) {
  const internals = gl as unknown as Internals;
  const contexts = internals._renderContexts;
  const nodes = internals._nodes;
  // Bản three khác không còn các trường này: bỏ qua, dịch sẵn chạy như cũ.
  if (!contexts || !nodes || hooked.has(contexts)) return;
  hooked.add(contexts);
  // Nhóm uniform dùng chung (camera, đèn) được three nhớ theo `_currentRenderContext` lúc dựng, mà ở phần bất đồng bộ của
  // compileAsync biến đó đã bị trả lại: mọi ngữ cảnh rơi vào MỘT bộ đệm, lượt phản chiếu (vẽ lồng) ghi đè camera của
  // cảnh chính, vật trong cảnh chập chờn ở chỗ đối xứng qua mặt nước. Đặt đúng ngữ cảnh của vật trong lúc gom nhóm.
  const create = nodes._createNodeBuilder;
  nodes._createNodeBuilder = function (o, material) {
    const builder = create.call(this, o, material);
    const bind = builder._getBindGroup;
    builder._getBindGroup = function (...args) {
      const prev = internals._currentRenderContext;
      internals._currentRenderContext = o.context;
      try {
        return bind.apply(this, args);
      } finally {
        internals._currentRenderContext = prev;
      }
    };
    return builder;
  };
  const get = contexts.get.bind(contexts);
  contexts.get = (target = null, mrt = null, depth?: number) => {
    if (depth === undefined) return get(target, mrt, prepDepth ?? undefined);
    if (target && depth >= 0) realDepth.set(target, depth);
    return get(target, mrt, depth);
  };
}

/** Khai báo các đích vẽ thật của khung hình (đổi chuỗi hậu kỳ thì gọi lại; vật liệu sẽ được dịch lại cho đích mới). */
export function setPrepTargets(gl: WebGPURenderer, targets: PrepTarget[]) {
  // Phải gắn trước khung vẽ đầu tiên thì mới ghi được độ sâu thật của các đích.
  hookContexts(gl);
  prepTargets = targets.length ? targets : [{ target: null }];
  warm.probed = false;
  compiled = new WeakSet();
  compiledInstanced = new WeakSet();
}

/** Dịch `o` cho mọi đích vẽ. Trạng thái đích chỉ được đọc ở đoạn chạy đồng bộ đầu compileAsync nên đặt rồi trả lại ngay. */
export function compile(gl: WebGPURenderer, o: Object3D, camera: Camera, scene?: Scene, all = true): Promise<unknown> {
  const prev = gl.getRenderTarget();
  const jobs: Promise<unknown>[] = [];
  const restore = all ? reveal(o) : () => {};
  const targets = [...prepTargets];
  for (const extra of extraPrepTargets) {
    const t = extra(camera);
    if (t) targets.push(t);
  }
  // Lượt lồng (ảnh phản chiếu) vẽ bên trong lượt cảnh chính: sâu hơn đích chính một bậc.
  const main = prepTargets[0]?.target;
  const mainDepth = main ? realDepth.get(main) : undefined;
  try {
    for (const t of targets) {
      gl.setRenderTarget(t.target);
      const cam = t.camera ?? camera;
      prepDepth = (t.target && realDepth.get(t.target)) ?? (t.nested && mainDepth !== undefined ? mainDepth + 1 : 0);
      jobs.push((scene ? gl.compileAsync(o, cam, scene) : gl.compileAsync(o, cam)).catch(() => {}));
    }
  } finally {
    prepDepth = null;
    restore();
    gl.setRenderTarget(prev);
  }
  warm.jobs++;
  return Promise.all(jobs).finally(() => warm.jobs--);
}

/**
 * compileAsync của WebGPURenderer chỉ dịch vật ĐANG HIỆN và NẰM TRONG KHUNG NHÌN (nó dựng danh sách vẽ như một khung
 * hình thật; `compile` của WebGLRenderer cũ thì duyệt hết). Để nguyên thì mọi thứ sau lưng người chơi, đang ẩn (hiệu
 * ứng nổ, xe chưa tới, đồ chưa rơi) đều bị dịch đúng lúc xuất hiện lần đầu, chặn cả khung hình: quay người lại là
 * khựng. Nên trong đoạn chạy đồng bộ của compileAsync ta cho hiện hết và tắt cắt theo khung nhìn, xong trả lại ngay
 * (chưa có khung hình nào được vẽ ở giữa). Đèn giữ nguyên: bật đèn đang tắt sẽ đổi bộ đèn, shader dịch ra thành bản khác.
 */
function reveal(root: Object3D): () => void {
  const hidden: Object3D[] = [];
  const culled: Object3D[] = [];
  root.traverse((o) => {
    if ((o as { isLight?: boolean }).isLight) return;
    if (!o.visible) {
      hidden.push(o);
      o.visible = true;
    }
    if (o.frustumCulled && (o as { isMesh?: boolean }).isMesh) {
      culled.push(o);
      o.frustumCulled = false;
    }
  });
  return () => {
    for (const o of hidden) o.visible = false;
    for (const o of culled) o.frustumCulled = true;
  };
}

/** Vật liệu đã gửi đi dịch (WebGPURenderer không cho hỏi vật liệu đã có shader chưa). */
let compiled = new WeakSet<Material>();
/** Vật vẽ instanced, gộp: three dựng node riêng cho TỪNG vật (khoá đệm có mã vật), nên nhớ theo vật. */
let compiledInstanced = new WeakSet<Object3D>();

function materialsOf(o: Object3D): Material[] {
  const m = (o as { material?: Material | Material[] }).material;
  return !m ? [] : Array.isArray(m) ? m : [m];
}

function needsProgram(o: Object3D): boolean {
  const instanced = !!(o as { isInstancedMesh?: boolean }).isInstancedMesh || !!(o as { isBatchedMesh?: boolean }).isBatchedMesh;
  if (instanced) {
    if (compiledInstanced.has(o)) return false;
    compiledInstanced.add(o);
    return true;
  }
  let fresh = false;
  for (const m of materialsOf(o)) {
    if (compiled.has(m)) continue;
    compiled.add(m);
    fresh = true;
  }
  return fresh;
}

// compileAsync nhường luồng chính sau mỗi vật bằng scheduler.yield(), mà phần tiếp theo của nó được ưu tiên hơn mọi timer,
// gói mạng: pipeline trùng nhiều (khỏi chờ GPU) thì cả lượt dịch chạy liền một mạch, đo được 8–9 giây không timer nào
// chạy. Trong lúc có lượt dịch: làm đủ quỹ thời gian rồi nhường thật. Đang che màn hình thì quỹ dài cho chóng xong, đã
// vẽ cảnh thì mỗi khung một lát ngắn.
interface Waiter {
  resolve: () => void;
  reject: (e: Error) => void;
}
/** Các lượt dịch đang chờ lượt chạy: mỗi nhịp chỉ một lượt chạy (các lượt cùng chạy thì mỗi lượt tiêu trọn quỹ, cộng dồn). */
const queue: Waiter[] = [];
let slice = 0;
let pumping = false;
/** Quỹ thời gian mỗi lát (ms): che màn hình chờ thì dài cho chóng xong, menu đang mở thì ngắn cho menu mượt, đã vẽ cảnh thì mỗi khung một lát. */
const budget = () => (warm.ready ? 6 : renderHints.covered ? 12 : 40);

function pump() {
  pumping = false;
  const next = queue.shift();
  if (!next) return;
  slice = performance.now();
  next.resolve();
  if (queue.length) schedule();
}

function schedule() {
  if (pumping) return;
  pumping = true;
  if (warm.ready) requestAnimationFrame(() => setTimeout(pump));
  else setTimeout(pump);
}

const sched = (globalThis as { scheduler?: { yield?: () => Promise<void> } }).scheduler;
const nativeYield = sched?.yield?.bind(sched);
if (sched && nativeYield)
  sched.yield = () => {
    if (warm.jobs === 0) return nativeYield();
    if (performance.now() - slice < budget()) return Promise.resolve();
    return new Promise<void>((resolve, reject) => {
      queue.push({ resolve, reject });
      schedule();
    });
  };

/** Huỷ các lượt dịch đang dở (bản đồ, pha trận vừa đổi): để chúng chạy tiếp chỉ tranh thời gian với lượt mới. */
function cancelPending() {
  for (const w of queue.splice(0)) w.reject(new Error("dịch sẵn bị thay"));
}

/**
 * Vá vân rồi dịch sẵn shader: phần camera đang thấy trước (xong thì gọi `onVisible`, cảnh vẽ được rồi), sau đó mọi vật
 * liệu còn lại trong cảnh (vật đang ẩn, ngoài tầm nhìn).
 */
export async function prepareScene(gl: WebGPURenderer, scene: Scene, camera: Camera, onVisible: () => void): Promise<void> {
  cancelPending();
  detailScene(scene);
  // Menu đang che cảnh thì không vội: dịch hết một lượt rồi mới vẽ.
  if (!renderHints.covered) {
    await compile(gl, scene, camera, undefined, false);
    onVisible();
  }
  await compile(gl, scene, camera);
  onVisible();
}

let busy = false;

/**
 * Một lượt duyệt cảnh: phủ vân cho khối đổi vật liệu giữa chừng, rồi dịch sẵn shader cho vật vừa xuất hiện mà chưa
 * từng được vẽ (đồ rơi mới, người mới vào, xe mới...). Ít vật thì dịch từng vật (gom ánh sáng từ cả cảnh), nhiều thì
 * dịch lại cả cảnh một lượt. Trước đây là hai lượt duyệt riêng (vài nghìn vật mỗi lượt).
 */
export function scanScene(gl: WebGPURenderer, scene: Scene, camera: Camera) {
  const fresh: Object3D[] = [];
  let many = false;
  scene.traverse((o) => {
    if ((o as { isMesh?: boolean }).isMesh) detailMesh(o as Mesh);
    // Đang dịch cả cảnh (ShaderWarmup) thì thôi: dịch chồng chỉ kéo dài thêm, lượt quét sau bắt phần còn thiếu.
    if (busy || many || warm.jobs > 0) return;
    if (!(o as { isMesh?: boolean }).isMesh && !(o as { isPoints?: boolean }).isPoints && !(o as { isLine?: boolean }).isLine) return;
    if (needsProgram(o)) {
      fresh.push(o);
      if (fresh.length > 24) many = true;
    }
  });
  if (busy || warm.jobs > 0 || fresh.length === 0) return;
  busy = true;
  const done = () => {
    busy = false;
  };
  if (many) void compile(gl, scene, camera).finally(done);
  else void Promise.all(fresh.map((o) => compile(gl, o, camera, scene))).finally(done);
}

/**
 * Bóng đổ dùng shader riêng (vẽ độ sâu từ phía mặt trời), compileAsync không dịch sẵn được. Mở vùng bóng ra phủ cả bản
 * đồ trong đúng một khung hình để mọi vật đổ bóng đều được vẽ vào bản đồ bóng một lần (shader của chúng dịch luôn lúc
 * đó), rồi trả về hàm khôi phục vùng bóng cũ (gọi ở khung sau). Gọi lúc cảnh còn bị menu che: khựng một lần ở đó thay
 * vì khựng lắt nhắt giữa trận. Cả đèn giữ bóng tĩnh (nằm ngoài cảnh) cũng được mở: vật tĩnh chỉ vẽ ở bản đồ của nó.
 */
export function expandShadows(_gl: WebGPURenderer, scene: Scene, reach = 800): (() => void) | null {
  const lights: DirectionalLight[] = [];
  scene.traverse((o) => {
    if ((o as DirectionalLight).isDirectionalLight && (o as DirectionalLight).castShadow) lights.push(o as DirectionalLight);
  });
  const keep = staticShadowLights()?.keep;
  if (keep && !lights.includes(keep)) lights.push(keep);
  if (!lights.length) return null;
  const saved = lights.map((l) => {
    const cam = l.shadow.camera;
    return { cam, left: cam.left, right: cam.right, top: cam.top, bottom: cam.bottom, near: cam.near, far: cam.far };
  });
  for (const l of lights) {
    const cam = l.shadow.camera;
    cam.left = cam.bottom = -reach;
    cam.right = cam.top = reach;
    cam.near = -reach;
    cam.far = reach;
    cam.updateProjectionMatrix();
    l.shadow.needsUpdate = true;
  }
  return () => {
    for (const [i, l] of lights.entries()) {
      const { cam, ...box } = saved[i]!;
      Object.assign(cam, box);
      cam.updateProjectionMatrix();
      l.shadow.needsUpdate = true;
    }
  };
}

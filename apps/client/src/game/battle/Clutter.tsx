import { useEffect, useRef } from "react";
import { useFrame, useThree } from "@react-three/fiber";
import { InstancedMesh, Matrix4, Vector3, type Group, type Mesh } from "three";
import type { WebGPURenderer } from "three/webgpu";
import { mapOf, scatterClutter, type ClutterProp, type World } from "@tentides/content";
import { assetLevel, loadModel } from "../gpu/assets.ts";
import { useProfile } from "../graphics.ts";
import { compile } from "../shaderPrep.ts";
import { refreshSoon } from "../staticShadow.ts";

// Đồ vặt trang trí (hộp đạn, can xăng, lốp) rải quanh bao cát, kho, bãi xe (content/clutter.ts). Chỉ là phần vẽ, không va
// chạm, không vào trạng thái nào. Cùng đường vẽ với Props.tsx: mỗi loại × ô TILE một InstancedMesh cho từng mảnh GLB, dịch
// shader khi còn ẩn rồi mới hiện. Không có mô hình / lỗi / mức đồ hoạ tắt thì không vẽ gì (không có hình thay thế).

const TILE = 32;
/** Vật nhỏ (≤ 0,5 m): quá xa thì ẩn cả ô (khỏi vẽ vài trăm nghìn tam giác mà không thấy). */
const FAR = 70;
/** Mô hình lốp nằm đứng (trục bánh theo Z): xoay cho nằm phẳng. Hai loại kia đã đứng đúng. */
const FLAT = new Matrix4().makeRotationX(Math.PI / 2);

const _a = new Matrix4();
const _v = new Vector3();

export function Clutter({ world }: { world: World }) {
  const map = mapOf(world);
  const level = useProfile().assets;
  const get = useThree((s) => s.get);
  const root = useRef<Group>(null);
  useEffect(() => {
    const group = root.current;
    if (!group || assetLevel() === "off") return;
    let alive = true;
    const byProp = new Map<ClutterProp, ReturnType<typeof scatterClutter>>();
    for (const it of scatterClutter(map)) byProp.set(it.prop, [...(byProp.get(it.prop) ?? []), it]);
    for (const [prop, items] of byProp)
      void loadModel(prop).then(async (model) => {
        if (!model || !alive) return;
        model.scene.updateMatrixWorld(true);
        const parts: Mesh[] = [];
        model.scene.traverse((o) => void ((o as Mesh).isMesh && parts.push(o as Mesh)));
        for (const p of parts) {
          for (const mat of ([] as { userData: Record<string, unknown> }[]).concat(p.material)) mat.userData.detail = "none";
          p.geometry.userData.smooth = true;
        }
        const [lo, hi] = model.entry.bounds;
        const centre = new Matrix4().makeTranslation(-(lo[0]! + hi[0]!) / 2, 0, -(lo[2]! + hi[2]!) / 2);
        const tiles = new Map<string, Matrix4[]>();
        for (const it of items) {
          // Quay (yaw · nghiêng · nằm phẳng) · co giãn, rồi nâng cho điểm thấp nhất của mô hình chạm mặt đất.
          const rot = new Matrix4().makeRotationY(it.yaw).multiply(_a.makeRotationX(it.tilt));
          if (prop === "tire") rot.multiply(FLAT);
          const m = rot.multiply(_a.makeScale(it.scale, it.scale, it.scale)).multiply(centre);
          // Điểm thấp nhất thật trên hình (hộp bao ở góc sẽ chìm / hở khi lốp nghiêng).
          let low = Infinity;
          for (const p of parts) {
            const pos = p.geometry.getAttribute("position");
            const full = new Matrix4().multiplyMatrices(m, p.matrixWorld);
            for (let k = 0; k < pos.count; k += 3) low = Math.min(low, _v.fromBufferAttribute(pos, k).applyMatrix4(full).y);
          }
          m.premultiply(_a.makeTranslation(it.x, it.y - low, it.z));
          const key = `${Math.floor(it.x / TILE)}:${Math.floor(it.z / TILE)}`;
          tiles.set(key, [...(tiles.get(key) ?? []), m]);
        }
        const sub: InstancedMesh[] = [];
        for (const mats of tiles.values())
          for (const p of parts) {
            const mesh = new InstancedMesh(p.geometry, p.material, mats.length);
            mats.forEach((m, i) => mesh.setMatrixAt(i, _a.multiplyMatrices(m, p.matrixWorld)));
            mesh.receiveShadow = true;
            mesh.matrixAutoUpdate = false;
            mesh.visible = false;
            mesh.computeBoundingSphere();
            sub.push(mesh);
          }
        if (!sub.length) return;
        group.add(...sub);
        const { gl, camera, scene } = get();
        await compile(gl as unknown as WebGPURenderer, group, camera, scene);
        if (!alive) return;
        for (const mesh of sub) mesh.userData.ready = true;
        refreshSoon();
      });
    return () => {
      alive = false;
      // Hình, vật liệu là của mô hình dùng chung: chỉ bỏ lưới.
      for (const o of [...group.children]) (o as InstancedMesh).dispose();
      group.clear();
      refreshSoon();
    };
  }, [map, level, get]);
  // Cắt theo khoảng cách (nửa giây một lần), chỉ ô đã dịch xong shader.
  const tick = useRef(0);
  useFrame(({ camera }) => {
    if (tick.current++ % 30) return;
    for (const o of root.current?.children ?? []) {
      const c = (o as InstancedMesh).boundingSphere;
      if (o.userData.ready && c) o.visible = camera.position.distanceTo(c.center) - c.radius < FAR;
    }
  });
  return <group ref={root} name="clutter" />;
}

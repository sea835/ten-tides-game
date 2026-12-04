import { useEffect, useRef } from "react";
import { useThree } from "@react-three/fiber";
import { InstancedMesh, Matrix4, Quaternion, Vector3, type Group, type Mesh } from "three";
import type { WebGPURenderer } from "three/webgpu";
import { mapOf, type World } from "@tentides/content";
import { assetLevel, loadModel } from "../gpu/assets.ts";
import { useProfile } from "../graphics.ts";
import { compile } from "../shaderPrep.ts";
import { refreshSoon } from "../staticShadow.ts";
import { boxQuaternion } from "./Structures.tsx";
import { wreck } from "./Wreckage.tsx";
import { fitProp } from "./propFit.ts";

// Đồ vật thật (REALISM-R3-PLAN.md, R3.4): khối có nhãn `prop` được vẽ bằng mô hình GLB cùng tên (thùng, phuy, rào...),
// co giãn / xếp bản sao cho khớp khối (propFit.ts). Chỉ là phần vẽ: va chạm, chặn đạn, máu vẫn theo khối. Mỗi loại × ô
// TILE một InstancedMesh cho từng mảnh của GLB (cắt theo tầm nhìn như Structures). Mô hình về thì dịch sẵn shader
// trong lúc còn ẩn rồi mới hiện và ẩn khối; không có mô hình / lỗi / mức Thấp thì khối vẽ như cũ.

const TILE = 128;
const ZERO = new Matrix4().makeScale(0, 0, 0);

interface Tile {
  meshes: InstancedMesh[];
  /** Ma trận của từng mảnh trong GLB (toạ độ mô hình). */
  nodes: Matrix4[];
}
/** Chỗ của một khối: các bản sao mô hình ở instance [start, start + mats.length) của mọi lưới trong ô. */
interface Slot {
  tile: Tile;
  start: number;
  mats: Matrix4[];
  shown: boolean;
}

const _m = new Matrix4();

function show(s: Slot, on: boolean) {
  s.tile.meshes.forEach((mesh, k) => {
    s.mats.forEach((m, c) => mesh.setMatrixAt(s.start + c, on ? _m.multiplyMatrices(m, s.tile.nodes[k]!) : ZERO));
    mesh.instanceMatrix.needsUpdate = true;
  });
}

export function Props({ world }: { world: World }) {
  const map = mapOf(world);
  const level = useProfile().assets;
  const get = useThree((s) => s.get);
  const root = useRef<Group>(null);
  useEffect(() => {
    const group = root.current;
    if (!group || assetLevel() === "off") return;
    let alive = true;
    const slots = new Map<number, Slot>();
    const byProp = new Map<string, number[]>();
    map.boxes.forEach((b, i) => {
      if (b.prop) byProp.set(b.prop, [...(byProp.get(b.prop) ?? []), i]);
    });
    const pos = new Vector3();
    const quat = new Quaternion();
    const one = new Vector3(1, 1, 1);
    for (const [prop, ids] of byProp)
      void loadModel(prop).then(async (model) => {
        if (!model || !alive) return;
        model.scene.updateMatrixWorld(true);
        const parts: Mesh[] = [];
        model.scene.traverse((o) => void ((o as Mesh).isMesh && parts.push(o as Mesh)));
        for (const p of parts) {
          // Vân thật đã có: không phủ vân chi tiết, không làm mịn lại pháp tuyến (hình meshopt có chỉ số, giữ nguyên).
          for (const mat of ([] as { userData: Record<string, unknown> }[]).concat(p.material)) mat.userData.detail = "none";
          p.geometry.userData.smooth = true;
        }
        // Gom theo ô, tính sẵn ma trận các bản sao của từng khối (khối nào méo quá thì bỏ, giữ khối).
        const tiles = new Map<string, { tile: Tile; boxes: { i: number; mats: Matrix4[] }[]; count: number }>();
        for (const i of ids) {
          const b = map.boxes[i]!;
          const fit = fitProp(model.entry.bounds, b.w, b.h, b.d);
          if (!fit) continue;
          const at = new Matrix4().compose(pos.set(b.x, b.y, b.z), boxQuaternion(b, quat), one);
          const key = `${Math.floor(b.x / TILE)}:${Math.floor(b.z / TILE)}`;
          let t = tiles.get(key);
          if (!t) tiles.set(key, (t = { tile: { meshes: [], nodes: parts.map((p) => p.matrixWorld.clone()) }, boxes: [], count: 0 }));
          t.boxes.push({ i, mats: fit.map((f) => at.clone().multiply(f)) });
          t.count += fit.length;
        }
        const sub: InstancedMesh[] = [];
        for (const t of tiles.values()) {
          let start = 0;
          const list = t.boxes.map(({ i, mats }) => {
            const s: Slot = { tile: t.tile, start, mats, shown: false };
            start += mats.length;
            return [i, s] as const;
          });
          for (const p of parts) {
            const mesh = new InstancedMesh(p.geometry, p.material, t.count);
            mesh.castShadow = mesh.receiveShadow = true;
            mesh.matrixAutoUpdate = false;
            mesh.visible = false;
            t.tile.meshes.push(mesh);
            sub.push(mesh);
          }
          for (const [i, s] of list) {
            show(s, true);
            slots.set(i, s);
          }
          // Khung bao tính khi mọi bản sao đang hiện (ma trận 0 của bản ẩn sẽ kéo khung về gốc toạ độ).
          for (const mesh of t.tile.meshes) mesh.computeBoundingSphere();
        }
        if (!sub.length) return;
        group.add(...sub);
        // Dịch shader (vật liệu GLB mới) khi còn ẩn: hiện ra giữa trận không khựng.
        const { gl, camera, scene } = get();
        await compile(gl as unknown as WebGPURenderer, group, camera, scene);
        if (!alive) return;
        const dead = map.index.dead;
        for (const [i, s] of slots) {
          if (s.shown || !s.tile.meshes.length || !sub.includes(s.tile.meshes[0]!)) continue;
          s.shown = true;
          if (dead?.[i]) show(s, false);
          else {
            const inst = wreck.instances[i];
            inst?.mesh.setMatrixAt(inst.local, ZERO);
            if (inst) inst.mesh.instanceMatrix.needsUpdate = true;
          }
        }
        for (const mesh of sub) mesh.visible = true;
        refreshSoon();
      });
    wreck.prop = (i, on) => {
      const s = slots.get(i);
      if (!s?.shown) return false;
      show(s, on);
      refreshSoon();
      return true;
    };
    return () => {
      alive = false;
      wreck.prop = null;
      // Trả khối về như cũ (khối chưa vỡ), bỏ lưới (hình, vật liệu là của mô hình dùng chung, không huỷ).
      for (const [i, s] of slots) {
        const inst = wreck.instances[i];
        const b = map.boxes[i]!;
        if (!s.shown || !inst || map.index.dead?.[i]) continue;
        inst.mesh.setMatrixAt(inst.local, _m.compose(pos.set(b.x, b.y, b.z), boxQuaternion(b, quat), new Vector3(b.w, b.h, b.d)));
        inst.mesh.instanceMatrix.needsUpdate = true;
      }
      for (const o of [...group.children]) (o as InstancedMesh).dispose();
      group.clear();
      refreshSoon();
    };
  }, [map, level, get]);
  return <group ref={root} />;
}

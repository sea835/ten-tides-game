import { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import { Frozen } from "./gpu/Frozen.tsx";
import { useFrame, useThree } from "@react-three/fiber";
import { CylinderCollider, RigidBody } from "@react-three/rapier";
import {
  BufferGeometry,
  Color,
  CylinderGeometry,
  IcosahedronGeometry,
  Matrix4,
  MeshStandardMaterial,
  Object3D,
  SphereGeometry,
  Vector3,
  type Group,
  type InstancedMesh,
} from "three";
import { mergeGeometries } from "three/examples/jsm/utils/BufferGeometryUtils.js";
import { CLIMBABLE_GROWTH, PALM_BEND, PALM_SEGMENTS, palmTopOffset, palmYaw, type Tree, type World } from "@tentides/content";
import type { IslandRoom } from "../net.ts";
import { useFx } from "./fxStore.ts";
import { barkPbr, grain, mulberry32, swayMaterial } from "./nature.ts";
import { detailed } from "./textures.ts";
import { cardCross, cardVariants, frondStrip, frondTexture, leafCluster, leafClusterTexture, leafMaterial, type FoliageVariant } from "./foliage.ts";
import { assetLevel } from "./gpu/assets.ts";
import { useProfile } from "./graphics.ts";
import { useRoomSnapshot } from "./useRoomSnapshot.ts";
import { refreshSoon } from "./staticShadow.ts";

// Cây leo được, chặt được: dừa và cây rừng tán rộng của bản đồ (trừ cây đã bị đốn, chỉ còn gốc),
// cộng cây mới trồng lớn dần. Cây bị đốn thì đổ rạp xuống theo hướng nhát chặt cuối.

/** Độ cong của thân dừa ở độ cao t (0 gốc, 1 ngọn), tính theo bề ngang. */
const TRUNK_BEND = PALM_BEND;
export const bend = (t: number) => TRUNK_BEND * t * t;

function buildTrunk(): BufferGeometry {
  const g = new CylinderGeometry(0.17, 0.3, 1, 10, 6);
  g.translate(0, 0.5, 0);
  const p = g.attributes.position!;
  for (let i = 0; i < p.count; i++) {
    const t = p.getY(i);
    p.setX(i, p.getX(i) + bend(t));
    // Gờ vòng trên thân dừa.
    const ring = 1 + 0.08 * Math.abs(Math.sin(t * 40));
    p.setX(i, bend(t) + (p.getX(i) - bend(t)) * ring);
    p.setZ(i, p.getZ(i) * ring);
  }
  const flat = g.toNonIndexed();
  flat.computeVertexNormals();
  return flat;
}

/** Tán dừa: 9 tàu lá kép rủ xuống (ảnh lá chét có nền trong suốt) và chùm dừa. */
function buildCrown(): { leaves: BufferGeometry; nuts: BufferGeometry } {
  const count = 9;
  const leaves = frondStrip(count, 8, (f, s, side) => {
    const angle = (f / count) * Math.PI * 2 + (f % 2) * 0.2;
    const length = 3.1 + (f % 3) * 0.35;
    // Tàu lá non ở giữa vươn cao, tàu già rủ thấp.
    const young = f % 3 === 0 ? 0.5 : 0;
    const along = s * length;
    const droop = -(0.9 - young) * s * s * length * 0.45 + (0.35 + young) * s;
    const width = 0.85 * side * Math.min(1, 0.3 + s * 2);
    const x = Math.cos(angle) * along - Math.sin(angle) * width;
    const z = Math.sin(angle) * along + Math.cos(angle) * width;
    // Hai nửa lá cụp xuống thành hình chữ V.
    return [x, droop - Math.abs(width) * 0.3, z];
  });
  const nutParts = [0, 1, 2].map((i) => {
    const s = new SphereGeometry(0.2, 10, 8);
    const a = (i / 3) * Math.PI * 2;
    s.translate(Math.cos(a) * 0.22, -0.25, Math.sin(a) * 0.22);
    return s;
  });
  const nuts = mergeGeometries(nutParts)!;
  return { leaves, nuts };
}

const CANOPY_BLOBS: [number, number, number, number][] = [
  [0, 0, 0, 2.2],
  [1.5, -0.4, 0.4, 1.6],
  [-1.3, -0.3, -0.6, 1.7],
  [0.2, 0.9, -0.3, 1.5],
  [0.3, -0.6, -1.3, 1.3],
];

/** Tán cây rừng: vài chùm lá lớn chồng lệch nhau quanh ngọn thân, lõi đặc sẫm màu che khoảng trống giữa các lá. */
function canopy(): { leaves: BufferGeometry; core: BufferGeometry } {
  const leaves = leafCluster(CANOPY_BLOBS, 3.2, 1.25, 31);
  // Lõi chỉ là nền sẫm sau lá: chia mức 1 (80 mặt/khối) là đủ, mức 2 tốn gấp bốn tam giác.
  const core = mergeGeometries(CANOPY_BLOBS.map(([x, y, z, r]) => new IcosahedronGeometry(r * 0.72, 1).translate(x, y, z)))!;
  core.computeVertexNormals();
  return { leaves, core };
}

/** Thân cây rừng kèm vài cành chĩa lên đỡ tán (thân cao 1 đơn vị, co giãn theo cây). */
/**
 * Độ cao để cắm gốc cây: điểm thấp nhất của mặt đất quanh gốc (bán kính `r`), trừ thêm một chút. Trên sườn dốc
 * mà đặt theo độ cao ngay tâm thì phía dưới dốc gốc cây lơ lửng, lộ đáy; cắm theo điểm thấp nhất thì gốc luôn
 * chìm vào đất cả hai phía.
 */
export function rootDepth(world: World, x: number, z: number, r: number): { ground: number; root: number } {
  const ground = world.heightAt(x, z);
  let low = ground;
  for (let k = 0; k < 8; k++) {
    const a = (k / 8) * Math.PI * 2;
    low = Math.min(low, world.heightAt(x + Math.cos(a) * r, z + Math.sin(a) * r));
  }
  return { ground, root: low - 0.2 };
}

function broadTrunk(): BufferGeometry {
  // Thân kéo dài xuống dưới gốc (y âm) một đoạn: phần chìm trong đất, để trên dốc không hở đáy.
  const trunk = new CylinderGeometry(0.2, 0.4, 1.15, 12, 5).translate(0, 0.425, 0);
  // Gốc loe ra như rễ bạnh.
  const p = trunk.attributes.position!;
  for (let i = 0; i < p.count; i++) {
    const y = p.getY(i);
    const flare = 1 + Math.max(0, 0.25 - y) * 2.2;
    p.setX(i, p.getX(i) * flare);
    p.setZ(i, p.getZ(i) * flare);
  }
  const branches = [0, 1, 2].map((k) => {
    const a = (k / 3) * Math.PI * 2 + 0.4;
    const b = new CylinderGeometry(0.05, 0.1, 0.34, 7).translate(0, 0.17, 0);
    b.rotateZ(0.8);
    b.rotateY(a);
    return b.translate(0, 0.72 + k * 0.06, 0);
  });
  const g = mergeGeometries([trunk, ...branches])!;
  g.computeVertexNormals();
  return g;
}

function hashId(id: string): number {
  let h = 2166136261;
  for (let i = 0; i < id.length; i++) h = Math.imul(h ^ id.charCodeAt(i), 16777619);
  return h >>> 0;
}

/** Dáng cố định của từng cây (theo id, nên chặt cây này không làm cây khác đổi dáng). */
function pose(tree: { id: string; x: number; z: number; kind: string }) {
  const rand = mulberry32(hashId(tree.id));
  // Lần rút đầu: hướng cây rừng; với dừa `palmYaw` (content, server dùng chung để dựng hitbox cong) rút cùng số đó.
  const draw = rand();
  const yaw = tree.kind === "palm" ? palmYaw(tree.id, tree.x, tree.z) : draw * Math.PI * 2;
  return { yaw, tilt: [(rand() - 0.5) * 0.25, rand() * Math.PI * 2, (rand() - 0.5) * 0.25] as const, hue: rand(), sat: rand(), light: rand() };
}

/** Cây đang đứng mà người chơi leo được (cây của bản đồ chưa bị đốn và cây trồng đủ lớn). */
export interface ClimbTree {
  id: string;
  kind: string;
  x: number;
  /** Mặt đất ở gốc. */
  y: number;
  z: number;
  height: number;
  /** Độ lệch ngang của ngọn so với gốc (dừa cong, cây rừng thẳng). */
  sway: number;
  yaw: number;
}

/** Cây của bản đồ (tính một lần cho mỗi thế giới và mỗi lần có cây bị đốn, vì độ cao địa hình tính khá tốn). */
let standingCache: { world: World | null; key: string; trees: ClimbTree[] } = { world: null, key: "", trees: [] };
/** Bản đầy đủ (đã cộng cây trồng) cho các vòng lặp khung hình; dựng lại khi kho thực vật đổi. */
let allCache: { key: string; trees: ClimbTree[] } = { key: "", trees: [] };

/**
 * Cây đủ lớn để leo. Mặc định trả về bản sao (dùng ở nơi sẽ giữ lại danh sách);
 * `withPlants` trả thẳng danh sách đã dựng để dùng trong vòng lặp khung hình mà không cấp phát lại.
 */
export function climbTrees(room: IslandRoom, world: World, withPlants = false): ClimbTree[] {
  const key = room.state.stumps.join(",");
  if (standingCache.world !== world || standingCache.key !== key) {
    const felled = new Set(room.state.stumps);
    const trees: ClimbTree[] = [];
    for (const t of world.trees) {
      if (felled.has(t.id)) continue;
      const palmy = t.kind === "palm";
      trees.push({ id: t.id, kind: t.kind, x: t.x, y: world.heightAt(t.x, t.z), z: t.z, height: t.height, sway: palmy ? 1 + (t.lean + 0.25) * 0.3 : 0, yaw: pose(t).yaw });
    }
    standingCache = { world, key, trees };
  }
  // Cây đã trồng thay đổi rất hiếm (chỉ khi có người trồng/chặt), nên danh sách đầy đủ được
  // dựng lại khi kho thực vật đổi chứ không copy mỗi khung hình. `withPlants` cho phép người gọi
  // dùng luôn danh sách đã dựng mà không cấp phát bản sao.
  const plants = room.state.plants;
  const pkey = `${plants.size}:${key}`;
  if (withPlants && plants.size === 0) return standingCache.trees;
  if (withPlants && plants.size > 0 && allCache.key === pkey) return allCache.trees;
  const out = standingCache.trees.slice();
  for (const [id, p] of plants) {
    if (p.growth < CLIMBABLE_GROWTH) continue;
    const palmy = p.kind === "palm";
    const yaw = pose({ id, kind: p.kind, x: p.x, z: p.z }).yaw;
    out.push({ id, kind: p.kind, x: p.x, y: p.y, z: p.z, height: (palmy ? 7 : 5.5) * p.growth, sway: palmy ? (1 + 0.35 * 0.3) * p.growth : 0, yaw });
  }
  if (withPlants) allCache = { key: pkey, trees: out };
  return out;
}

/** Tâm thân cây ở độ cao `h` tính từ gốc (thân dừa cong dần về một phía). */
export function trunkAt(tree: ClimbTree, h: number): { x: number; z: number } {
  const off = tree.sway * bend(Math.min(1, Math.max(0, h / tree.height)));
  return { x: tree.x + off * Math.cos(tree.yaw), z: tree.z - off * Math.sin(tree.yaw) };
}

/** Leo tới đâu thì hết: dừa tới dưới tán lá, cây rừng tới chạc cây. */
export function climbTop(tree: ClimbTree): number {
  return tree.kind === "palm" ? tree.height - 1.1 : tree.height * 0.72;
}

const palm = { trunk: buildTrunk(), ...buildCrown() };
const tops = canopy();
const shared = {
  trunk: broadTrunk(),
  canopy: tops.leaves,
  core: tops.core,
  stump: new CylinderGeometry(0.28, 0.36, 0.45, 12).translate(0, 0.2, 0),
};
const mats = {
  palmTrunk: detailed(barkPbr(swayMaterial({ color: "#8b6b43", flatShading: true, roughness: 1 }, 0.004), "bark_willow"), "bark"),
  palmLeaves: leafMaterial(frondTexture(), 0.035, -2, 0.7),
  nuts: detailed(new MeshStandardMaterial({ color: "#5a4020", flatShading: true }), "fur"),
  trunk: detailed(barkPbr(new MeshStandardMaterial({ flatShading: true, roughness: 1 })), "bark"),
  canopy: leafMaterial(leafClusterTexture(), 0.004, 1),
  core: detailed(swayMaterial({ roughness: 1 }, 0.004, 1), "leaf"),
  stump: detailed(new MeshStandardMaterial({ color: "#7a5a38", flatShading: true, roughness: 1 }), "wood"),
  leaf: (() => {
    const m = leafMaterial(leafClusterTexture(), 0.004, 1);
    m.color.set("#4a6634");
    return m;
  })(),
  leafCore: detailed(new MeshStandardMaterial({ color: "#2c4423", roughness: 1 }), "leaf"),
  bark: detailed(barkPbr(new MeshStandardMaterial({ color: "#5a4028", flatShading: true, roughness: 1 })), "bark"),
};

interface TreeLike {
  id: string;
  kind: string;
  x: number;
  z: number;
  height: number;
  lean: number;
}

/** Ma trận thân và tán của một cây dừa, co giãn theo `scale` (cây non nhỏ hơn). */
function palmMatrices(tree: TreeLike, ground: number, scale: number) {
  const dummy = new Object3D();
  const p = pose(tree);
  const lean = tree.lean + 0.25;
  dummy.position.set(tree.x, ground - 0.1, tree.z);
  dummy.rotation.set(0, p.yaw, 0);
  dummy.scale.set((1 + lean * 0.3) * scale, tree.height * scale, (1 + lean * 0.3) * scale);
  dummy.updateMatrix();
  const trunk = dummy.matrix.clone();
  const top = new Vector3(bend(1), 1, 0).applyMatrix4(dummy.matrix);
  dummy.position.copy(top);
  dummy.rotation.set(p.tilt[0], p.tilt[1], p.tilt[2]);
  const s = (0.85 + (tree.height - 6) / 10) * scale;
  dummy.scale.set(s, s, s);
  dummy.updateMatrix();
  return { trunk, crown: dummy.matrix.clone(), p };
}

// Thẻ cây xa (R3.6 đợt 3): ô rừng cách camera quá `CARD_RANGE` mét thì vẽ mỗi cây bằng hai thẻ ảnh cây thật (BlendSwap 30075) thay
// thân + tán thủ tục; sương mù đã làm mờ chi tiết ở đó, còn bóng tĩnh chỉ phủ ~80 m quanh người. Kích cỡ khớp cây thủ tục (cùng chiều
// cao, bề rộng tán): tầm nhìn xuyên rừng không đổi. Chưa có tài nguyên (mức Thấp / lỗi / chưa về) thì giữ hình thủ tục ở mọi khoảng cách.
const CARD_RANGE = 120;

type TreeCards = { tree?: FoliageVariant[]; palm?: FoliageVariant[] };

function useTreeCards(): TreeCards {
  const level = useProfile().assets;
  const get = useThree((s) => s.get);
  const [cards, setCards] = useState<TreeCards>({});
  useEffect(() => {
    setCards({});
    if (assetLevel() === "off") return;
    let alive = true;
    const owned: { variants: FoliageVariant[]; texture: { dispose(): void } }[] = [];
    // Hình đơn vị (rộng 1, cao 1, hai thẻ chéo): cỡ từng cây do ma trận instance; tỉ lệ thẻ ghi ở userData.
    const load = (id: string, key: keyof TreeCards) =>
      void cardVariants(get, id, 0, 0.3, (c) => Object.assign(cardCross({ ...c, aspect: 1 }, 1, 1, 2), { userData: { smooth: true, aspect: c.aspect } })).then((r) => {
        if (!r) return;
        owned.push(r);
        if (alive) setCards((x) => ({ ...x, [key]: r.variants }));
      });
    load("card_tree", "tree");
    load("card_palm", "palm");
    return () => {
      alive = false;
      for (const r of owned) {
        r.variants.forEach((v) => v.geometry.dispose());
        r.variants[0]?.material.dispose();
        r.texture.dispose();
      }
    };
  }, [level, get]);
  return cards;
}

/** Khoảng cách (m) từ camera tới ô rừng `cell` ("gx,gz"). */
function cellDistance(camera: { position: Vector3 }, cell: string): number {
  const [cx, cz] = cell.split(",").map(Number) as [number, number];
  const p = camera.position;
  return Math.hypot(Math.max(cx * FOREST_CELL - p.x, 0, p.x - (cx + 1) * FOREST_CELL), Math.max(cz * FOREST_CELL - p.z, 0, p.z - (cz + 1) * FOREST_CELL));
}

/**
 * Thẻ của một ô rừng: mỗi biến thể thẻ một InstancedMesh (cây chia đều theo chỉ số trong cả danh sách), ẩn sẵn; `cover(i)` cho
 * (cao, rộng tối đa) của cây i; `tint` pha màu từng cây. Ô trả về qua `meshes` để cha bật / tắt theo khoảng cách.
 */
function TreeCards({ trees, indices, world, variants, size, tint, meshes }: {
  trees: Tree[];
  indices: number[];
  world: World;
  variants: FoliageVariant[];
  size: (t: Tree) => [number, number];
  tint: (c: Color, i: number) => Color;
  meshes: { current: InstancedMesh[] };
}) {
  const refs = useRef<(InstancedMesh | null)[]>([]);
  const groups = useMemo(() => variants.map((_, k) => trees.map((t, i) => ({ t, i: indices[i]! })).filter((x) => x.i % variants.length === k)), [trees, indices, variants]);
  useLayoutEffect(() => {
    const dummy = new Object3D();
    const color = new Color();
    groups.forEach((g, k) => {
      const m = refs.current[k];
      if (!m) return;
      g.forEach(({ t, i }, j) => {
        const [height, maxWide] = size(t);
        const wide = Math.min(height / (variants[k]!.geometry.userData.aspect as number), maxWide);
        dummy.position.set(t.x, world.heightAt(t.x, t.z) - 0.3, t.z);
        dummy.rotation.set(0, pose(t).yaw, 0);
        dummy.scale.set(wide, height, wide);
        dummy.updateMatrix();
        m.setMatrixAt(j, dummy.matrix);
        m.setColorAt(j, tint(color.setHSL(0.27 + grain(i, 41) * 0.06, 0.45, 0.3 + grain(i, 42) * 0.08), i));
      });
      m.instanceMatrix.needsUpdate = true;
      if (m.instanceColor) m.instanceColor.needsUpdate = true;
      m.computeBoundingSphere();
      m.visible = false;
    });
    meshes.current = refs.current.filter((m): m is InstancedMesh => !!m);
  }, [groups, world, size, tint, variants, meshes]);
  return (
    <>
      {groups.map((g, k) =>
        g.length ? (
          <instancedMesh key={`${k}:${g.length}`} ref={(m) => void (refs.current[k] = m)} args={[variants[k]!.geometry, variants[k]!.material, g.length]} matrixAutoUpdate={false} />
        ) : null,
      )}
    </>
  );
}

const plain = (c: Color) => c;

/** Cây dừa: thẻ cao bằng thân + tán, rộng cỡ tán (7 m × tỉ lệ cây). */
const palmCard = (t: Tree): [number, number] => [t.height + 1.6, 6.5 * (0.85 + (t.height - 6) / 10)];
/** Cây rừng: cao tới đỉnh tán (0,95 thân + 2,3 bán kính khối lá lớn), rộng 6,1 m × tỉ lệ (thêm 30% để thẻ không hẹp hơn tán). */
const broadCard = (t: Tree): [number, number] => [0.95 * t.height + 2.3 * t.lean, 7.9 * t.lean];

function PalmForest({ trees, world, cell, indices, cards }: { trees: Tree[]; world: World; cell: string; indices: number[]; cards?: FoliageVariant[] }) {
  const trunks = useRef<InstancedMesh>(null);
  const crowns = useRef<InstancedMesh>(null);
  const nuts = useRef<InstancedMesh>(null);
  const far = useRef<InstancedMesh[]>([]);
  useFrame(({ camera }) => {
    if (!cards || !trunks.current) return;
    const isFar = cellDistance(camera, cell) > CARD_RANGE;
    for (const m of [trunks, crowns, nuts]) m.current!.visible = !isFar;
    for (const m of far.current) m.visible = isFar;
  });
  useLayoutEffect(() => {
    if (!trunks.current || !crowns.current || !nuts.current) return;
    const color = new Color();
    trees.forEach((tree, i) => {
      // Cây dừa trên dốc: hạ cả cây xuống theo điểm thấp nhất quanh gốc cho gốc không lơ lửng.
      const m = palmMatrices(tree, rootDepth(world, tree.x, tree.z, 0.4).root + 0.1, 1);
      trunks.current!.setMatrixAt(i, m.trunk);
      crowns.current!.setMatrixAt(i, m.crown);
      nuts.current!.setMatrixAt(i, m.crown);
      crowns.current!.setColorAt(i, color.setHSL(0.25 + m.p.hue * 0.06, 0.45 + m.p.sat * 0.15, 0.36 + m.p.light * 0.1));
    });
    for (const m of [trunks, crowns, nuts]) {
      m.current!.instanceMatrix.needsUpdate = true;
      m.current!.computeBoundingSphere();
    }
    if (crowns.current.instanceColor) crowns.current.instanceColor.needsUpdate = true;
  }, [trees, world]);
  if (trees.length === 0) return null;
  return (
    <group key={trees.length}>
      <instancedMesh matrixAutoUpdate={false} ref={trunks} args={[palm.trunk, mats.palmTrunk, trees.length]} castShadow receiveShadow />
      <instancedMesh matrixAutoUpdate={false} ref={crowns} args={[palm.leaves, mats.palmLeaves, trees.length]} castShadow />
      <instancedMesh matrixAutoUpdate={false} ref={nuts} args={[palm.nuts, mats.nuts, trees.length]} />
      {cards && <TreeCards trees={trees} indices={indices} world={world} variants={cards} size={palmCard} tint={plain} meshes={far} />}
    </group>
  );
}

const FROST = new Color("#e4eaf0");
const DEAD = new Color("#5b4a35");
const DUSTY = new Color("#8a8a55");
/** Màu tán cây theo cảnh quan chiến trường: tuyết phủ trắng tán, rừng cháy (bùn) trơ màu nâu úa, sa mạc xám bụi. */
function crownTint(world: World, c: Color, i: number): Color {
  if (world.biome === "snow") return c.lerp(FROST, 0.55 + grain(i, 31) * 0.25);
  if (world.biome === "mud") return c.lerp(DEAD, 0.45 + grain(i, 32) * 0.4);
  if (world.biome === "desert") return c.lerp(DUSTY, 0.4);
  return c;
}

/** Lõi tán chỉ vẽ trong tầm này (m) tính tới mép ô rừng: xa hơn lá che đủ, bỏ lõi bớt ~70% tam giác cây. */
const CORE_RANGE = 90;

function BroadleafForest({ trees, world, indices, cell, cards }: { trees: Tree[]; world: World; indices: number[]; cell: string; cards?: FoliageVariant[] }) {
  const trunks = useRef<InstancedMesh>(null);
  const canopies = useRef<InstancedMesh>(null);
  const cores = useRef<InstancedMesh>(null);
  const far = useRef<InstancedMesh[]>([]);
  const biomeTint = useMemo(() => (c: Color, i: number) => crownTint(world, c, i), [world]);
  useFrame(({ camera }) => {
    const c = cores.current;
    if (!c) return;
    const d = cellDistance(camera, cell);
    const isFar = !!cards && d > CARD_RANGE;
    c.visible = d < CORE_RANGE && !isFar;
    trunks.current!.visible = canopies.current!.visible = !isFar;
    for (const m of far.current) m.visible = isFar;
  });
  useLayoutEffect(() => {
    if (!trunks.current || !canopies.current || !cores.current) return;
    const dummy = new Object3D();
    const color = new Color();
    trees.forEach((t, i) => {
      const { ground, root } = rootDepth(world, t.x, t.z, 0.75 * t.lean);
      const p = pose(t);
      // Gốc cắm ở điểm thấp nhất quanh gốc, ngọn vẫn ở đúng độ cao cũ (thân dài thêm phần chìm).
      const height = t.height + (ground - root);
      dummy.position.set(t.x, root, t.z);
      dummy.rotation.set(0, p.yaw, 0);
      dummy.scale.set(t.lean, height, t.lean);
      dummy.updateMatrix();
      trunks.current!.setMatrixAt(i, dummy.matrix);
      // Màu theo thứ tự trong cả khu rừng (không theo ô) để chia ô không làm đổi màu từng cây.
      trunks.current!.setColorAt(i, color.setHSL(0.07, 0.35, 0.22 + grain(indices[i]!, 15) * 0.06));
      dummy.position.set(t.x, ground + t.height * 0.95, t.z);
      dummy.scale.setScalar(t.lean);
      dummy.updateMatrix();
      canopies.current!.setMatrixAt(i, dummy.matrix);
      cores.current!.setMatrixAt(i, dummy.matrix);
      canopies.current!.setColorAt(i, crownTint(world, color.setHSL(0.24 + p.hue * 0.07, 0.42 + p.sat * 0.12, 0.3 + p.light * 0.1), indices[i]!));
      cores.current!.setColorAt(i, color.multiplyScalar(0.45));
    });
    for (const m of [trunks, canopies, cores]) {
      m.current!.instanceMatrix.needsUpdate = true;
      if (m.current!.instanceColor) m.current!.instanceColor.needsUpdate = true;
      m.current!.computeBoundingSphere();
    }
  }, [trees, world, indices]);
  if (trees.length === 0) return null;
  return (
    <group key={trees.length}>
      <instancedMesh matrixAutoUpdate={false} ref={trunks} args={[shared.trunk, mats.trunk, trees.length]} castShadow receiveShadow />
      <instancedMesh matrixAutoUpdate={false} ref={canopies} args={[shared.canopy, mats.canopy, trees.length]} castShadow receiveShadow />
      <instancedMesh matrixAutoUpdate={false} ref={cores} args={[shared.core, mats.core, trees.length]} receiveShadow />
      {cards && <TreeCards trees={trees} indices={indices} world={world} variants={cards} size={broadCard} tint={biomeTint} meshes={far} />}
    </group>
  );
}

interface PlantView {
  id: string;
  kind: string;
  x: number;
  y: number;
  z: number;
  growth: number;
}

function Matrixed({ geometry, material, matrix }: { geometry: BufferGeometry; material: MeshStandardMaterial; matrix: Matrix4 }) {
  return <mesh geometry={geometry} material={material} matrix={matrix} matrixAutoUpdate={false} castShadow />;
}

/** Cây mới trồng: nhú mầm rồi lớn dần thành cây. */
function Planted({ plant }: { plant: PlantView }) {
  const g = Math.max(0.12, plant.growth);
  if (plant.kind === "palm") {
    const m = palmMatrices({ id: plant.id, kind: "palm", x: plant.x, z: plant.z, height: 7, lean: 0.1 }, plant.y, g);
    return (
      <group>
        <Matrixed geometry={palm.trunk} material={mats.palmTrunk} matrix={m.trunk} />
        <Matrixed geometry={palm.leaves} material={mats.palmLeaves} matrix={m.crown} />
      </group>
    );
  }
  const h = 5.5 * g;
  return (
    <group position={[plant.x, plant.y, plant.z]}>
      <mesh geometry={shared.trunk} material={mats.bark} scale={[g, h, g]} castShadow />
      <mesh geometry={shared.canopy} material={mats.leaf} position-y={h * 0.95} scale={g} castShadow />
      <mesh geometry={shared.core} material={mats.leafCore} position-y={h * 0.95} scale={g} />
    </group>
  );
}

interface FallingTree extends TreeLike {
  y: number;
  /** Phần thân chìm dưới mặt đất ở gốc (cây rừng cắm theo điểm thấp nhất quanh gốc). */
  drop: number;
}

/** Cây đang đổ chuyển động từng khung: bóng vẽ vào bản đồ động, không vào bản đồ tĩnh. */
const FALLING = { dynamicShadow: true };

/** Cây đang đổ: xoay quanh gốc theo hướng nhát chặt cuối, rơi nhanh dần, nảy nhẹ rồi lún mất. */
function Falling({ tree, dir, onDone }: { tree: FallingTree; dir: number; onDone: () => void }) {
  const pivot = useRef<Group>(null);
  const start = useRef(-1);
  const done = useRef(false);
  useFrame(({ clock }) => {
    const g = pivot.current;
    if (!g) return;
    if (start.current < 0) start.current = clock.elapsedTime;
    const t = clock.elapsedTime - start.current;
    const fall = Math.min(1, (t / 1.1) ** 2);
    const bounce = t > 1.1 ? Math.sin((t - 1.1) * 12) * 0.06 * Math.max(0, 1 - (t - 1.1) * 2) : 0;
    g.rotation.x = fall * 1.5 - bounce;
    g.position.y = -Math.max(0, t - 2.2) * 0.8;
    if (t > 3.2 && !done.current) {
      done.current = true;
      onDone();
    }
  });
  const m = tree.kind === "palm" ? palmMatrices({ ...tree, x: 0, z: 0 }, 0, 1) : null;
  return (
    <group position={[tree.x, tree.y, tree.z]} rotation-y={dir} userData={FALLING}>
      <group ref={pivot}>
        {m ? (
          <group rotation-y={-dir}>
            <Matrixed geometry={palm.trunk} material={mats.palmTrunk} matrix={m.trunk} />
            <Matrixed geometry={palm.leaves} material={mats.palmLeaves} matrix={m.crown} />
          </group>
        ) : (
          <>
            <mesh geometry={shared.trunk} material={mats.bark} scale={[tree.lean, tree.height + tree.drop, tree.lean]} castShadow />
            <mesh geometry={shared.canopy} material={mats.leaf} position-y={tree.height * 0.95 + tree.drop} scale={tree.lean} castShadow />
            <mesh geometry={shared.core} material={mats.leafCore} position-y={tree.height * 0.95 + tree.drop} scale={tree.lean} />
          </>
        )}
      </group>
    </group>
  );
}

/**
 * Cạnh ô chia rừng (mét): mỗi ô một bộ InstancedMesh, three.js bỏ qua ô ngoài khung hình và ngoài vùng bóng đổ. Ô to
 * (128 m) thì ít lệnh vẽ: mỗi ô là ba lệnh vẽ CPU phải gửi, ô 64 m chỉ chứa vài cây nên cả rừng thành mấy trăm lệnh.
 */
const FOREST_CELL = 128;

interface ForestChunk {
  key: string;
  trees: Tree[];
  /** Thứ tự của từng cây trong cả danh sách (giữ màu ổn định). */
  indices: number[];
}

function forestChunks(trees: Tree[]): ForestChunk[] {
  const map = new Map<string, ForestChunk>();
  trees.forEach((t, i) => {
    const key = `${Math.floor(t.x / FOREST_CELL)},${Math.floor(t.z / FOREST_CELL)}`;
    let c = map.get(key);
    if (!c) {
      c = { key, trees: [], indices: [] };
      map.set(key, c);
    }
    c.trees.push(t);
    c.indices.push(i);
  });
  return [...map.values()];
}

export function Trees({ room, world }: { room: IslandRoom; world: World }) {
  const stumpKey = useRoomSnapshot(room, (s) => [...s.stumps].join(","));
  const plants = useRoomSnapshot(room, (s) =>
    [...s.plants.entries()].map(([id, p]) => ({ id, kind: p.kind, x: p.x, y: p.y, z: p.z, growth: Math.round(p.growth * 25) / 25 })),
  );
  const felled = useMemo(() => new Set(stumpKey.split(",").filter(Boolean)), [stumpKey]);
  const palms = useMemo(() => world.trees.filter((t) => t.kind === "palm" && !felled.has(t.id)), [world, felled]);
  const broad = useMemo(() => world.trees.filter((t) => t.kind === "broadleaf" && !felled.has(t.id)), [world, felled]);
  const stumps = useMemo(() => world.trees.filter((t) => felled.has(t.id)), [world, felled]);
  // Cây vừa đổ biến khỏi rừng: bóng tĩnh vẽ lại ngay.
  useEffect(() => refreshSoon(), [felled]);
  // Cây trồng nhú/lớn (làm tròn 1/25): bóng tĩnh vẽ lại theo, không đợi chu kỳ dài.
  useEffect(() => refreshSoon(), [plants]);
  const cards = useTreeCards();
  const palmChunks = useMemo(() => forestChunks(palms), [palms]);
  const broadChunks = useMemo(() => forestChunks(broad), [broad]);
  const [falling, setFalling] = useState<{ key: number; tree: FallingTree; dir: number }[]>([]);
  const lastPlants = useRef(plants);
  lastPlants.current = plants;

  useFx((fx) => {
    if (fx.kind !== "fell" || !fx.treeId) return;
    const t = world.trees.find((x) => x.id === fx.treeId);
    const planted = lastPlants.current.find((p) => p.id === fx.treeId);
    const growth = planted?.growth ?? 0.6;
    // Cây của bản đồ đổ từ đúng tư thế đang đứng (gốc cắm theo `rootDepth` như trong rừng), không nhảy lên khi đổ.
    const rd = t ? rootDepth(world, t.x, t.z, t.kind === "palm" ? 0.4 : 0.75 * t.lean) : null;
    const tree: FallingTree = t
      ? { ...t, y: t.kind === "palm" ? rd!.root + 0.1 : rd!.root, drop: t.kind === "palm" ? 0 : rd!.ground - rd!.root }
      : { id: fx.treeId, kind: planted?.kind ?? "broadleaf", x: fx.x, y: fx.y, z: fx.z, height: (planted?.kind === "palm" ? 7 : 5.5) * growth, lean: growth, drop: 0 };
    setFalling((list) => [...list, { key: performance.now() + Math.random(), tree, dir: fx.dir ?? 0 }]);
  });

  const colliders = useMemo(
    () => [
      ...broad.map((t) => ({ id: t.id, x: t.x, z: t.z, y: world.heightAt(t.x, t.z), h: t.height, r: 0.35 * t.lean })),
      // Thân dừa cong: nhiều trụ chồng nhau dời theo độ cong (cùng công thức server trong raycastTrunksHit).
      ...palms.flatMap((t) => {
        const [ox, oz] = palmTopOffset(t);
        const y = world.heightAt(t.x, t.z);
        const h = t.height / PALM_SEGMENTS;
        return Array.from({ length: PALM_SEGMENTS }, (_, s) => {
          const m = ((s + 0.5) / PALM_SEGMENTS) ** 2;
          return { id: `${t.id}:${s}`, x: t.x + ox * m, z: t.z + oz * m, y: y + s * h, h, r: 0.3 };
        });
      }),
      ...plants.filter((p) => p.growth >= 0.3).map((p) => ({ id: p.id, x: p.x, z: p.z, y: p.y, h: 5 * p.growth, r: 0.3 * p.growth })),
    ],
    [palms, broad, plants, world],
  );

  return (
    <>
      {palmChunks.map((c) => (
        <PalmForest key={`${c.key}:${c.trees.length}`} trees={c.trees} world={world} cell={c.key} indices={c.indices} cards={cards.palm} />
      ))}
      {broadChunks.map((c) => (
        <BroadleafForest key={`${c.key}:${c.trees.length}`} trees={c.trees} world={world} indices={c.indices} cell={c.key} cards={cards.tree} />
      ))}
      {stumps.map((t) => {
        // Gốc cắm theo điểm thấp nhất quanh gốc (như cây đứng) và kéo dài xuống đó, trên dốc không hở đáy phía thấp.
        const sc = t.kind === "palm" ? 0.8 : t.lean;
        const { ground, root } = rootDepth(world, t.x, t.z, 0.36 * sc);
        return <mesh key={t.id} geometry={shared.stump} material={mats.stump} position={[t.x, root, t.z]} scale={[sc, (ground + 0.4 - root) / 0.425, sc]} castShadow receiveShadow />;
      })}
      {plants.map((p) => (
        <Planted key={p.id} plant={p} />
      ))}
      {falling.map((f) => (
        <Falling key={f.key} tree={f.tree} dir={f.dir} onDone={() => setFalling((list) => list.filter((x) => x.key !== f.key))} />
      ))}
      {/* Cả nghìn vật va chạm cố định: không cần tính lại ma trận mỗi khung hình. */}
      <Frozen stamp={colliders}>
        <RigidBody type="fixed" colliders={false}>
          {colliders.map((c) => (
            <CylinderCollider key={c.id} args={[c.h / 2, c.r]} position={[c.x, c.y + c.h / 2, c.z]} />
          ))}
        </RigidBody>
      </Frozen>
    </>
  );
}

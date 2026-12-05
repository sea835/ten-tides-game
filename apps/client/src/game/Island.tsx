import { useEffect, useMemo, useRef } from "react";
import { mergeGeometries } from "three/examples/jsm/utils/BufferGeometryUtils.js";
import { useFrame } from "@react-three/fiber";
import { CuboidCollider, HeightfieldCollider, RigidBody } from "@react-three/rapier";
import {
  BoxGeometry,
  BufferAttribute,
  BufferGeometry,
  Color,
  DoubleSide,
  MeshStandardMaterial,
  Object3D,
  Vector3,
  type Group,
  type InstancedMesh,
  type Mesh,
  type PointLight,
} from "three";
import { ANCHORS, CAVE, MAP_HALF_SIZE, TREASURE_SITES, VOLCANO, WATER_LEVEL, heightAt, shoreRadius, type World } from "@tentides/content";
import type { IslandRoom } from "../net.ts";
import { localEnv, sky } from "./shared.ts";
import { useRoomSnapshot } from "./useRoomSnapshot.ts";
import { Vegetation } from "./Vegetation.tsx";
import { Water, waterUniforms } from "./Water.tsx";
import { WindClock, grain, mulberry32, patch } from "./nature.ts";
import { Structures } from "./Structures.tsx";
import { Points } from "./Points.tsx";
import { Wildlife } from "./Wildlife.tsx";
import { SeaLife } from "./SeaLife.tsx";
import { Trees } from "./Trees.tsx";
import { Camp } from "./Camp.tsx";
import { Landmarks } from "./Landmarks.tsx";
import { SurvivalWorld } from "./SurvivalWorld.tsx";
import { tide } from "./tide.ts";
import { detailed } from "./textures.ts";
import { Fn, attribute, cameraViewMatrix, color, cos, diffuseColor, float, length, materialColor, materialRoughness, mix, normalView, normalWorldGeometry, positionWorld, select, sin, smoothstep, step, transformDirection, vec2, vec3, vec4 } from "three/tsl";
import { assetTexture, assetUniforms } from "./gpu/assets.ts";
import type { AssetLevel } from "./gpu/assetManifest.ts";
import { cloudShade } from "./atmosphere.ts";
import { slots, wrapSlot, type F, type V2, type V3, type V4 } from "./gpu/slots.ts";
import { skyUniforms } from "./Sky.tsx";
import { GrassField } from "./Grass.tsx";
import { Flame } from "./Flame.tsx";
import { useProfile } from "./graphics.ts";
import { latticeHeight, FINE, terrainField, terrainGrids, type TerrainGrid } from "./terrainField.ts";
import { StaticShadowRoot } from "./StaticShadows.tsx";

// ---------------------------------------------------------------------------
// Địa hình
// ---------------------------------------------------------------------------

const C = {
  deepBed: new Color("#1d4f5a"),
  bed: new Color("#c7b286"),
  reefBed: new Color("#c99a86"),
  wetSand: new Color("#b89c70"),
  sand: new Color("#dcc79a"),
  blackSand: new Color("#3a3738"),
  blackWet: new Color("#262425"),
  grassLight: new Color("#8fa654"),
  grass: new Color("#62883a"),
  forest: new Color("#4b6d2c"),
  forestDark: new Color("#3b5523"),
  rock: new Color("#878079"),
  rockDark: new Color("#5f5953"),
  ash: new Color("#5f5751"),
  lava: new Color("#c8401f"),
  straw: new Color("#a79d5c"),
  dirt: new Color("#6e5b44"),
  asphalt: new Color("#3f4143"),
  concrete: new Color("#8f8c85"),
  // Cảnh quan chiến trường (World.biome).
  duneLight: new Color("#dcbd84"),
  duneDark: new Color("#c39a5f"),
  desertRock: new Color("#a58c68"),
  snow: new Color("#e9edf2"),
  snowShade: new Color("#c9d3de"),
  snowMud: new Color("#857a6e"),
  mud: new Color("#5f4b37"),
  mudDark: new Color("#43362a"),
  mudGrass: new Color("#5b6338"),
  jungle: new Color("#3f6a28"),
  jungleDark: new Color("#2d4f1d"),
};

/**
 * Màu đất liền theo cảnh quan (null: cảnh quan mặc định, tô như đảo). Sa mạc: đụn cát vàng sáng tối theo sườn;
 * tuyết: trắng ngả xanh, dốc lộ đá; bùn: đất nâu cày nát lẫn mảng cỏ úa; rừng rậm: xanh đậm.
 */
function biomeColor(world: World, out: Color, x: number, z: number, h: number, slope: number, n: number): Color | null {
  const g = grain(x, z);
  switch (world.biome) {
    case "desert":
      if (slope > 0.5 && h > 3) return out.copy(C.desertRock).lerp(C.duneDark, 0.3 * g);
      return out.copy(C.duneLight).lerp(C.duneDark, Math.min(1, Math.max(0, 0.45 + n * 0.6 + slope * 0.8)));
    case "snow":
      if (slope > 0.6 && h > 2) return out.copy(C.rockDark).lerp(C.snowShade, 0.35 * g);
      return out.copy(C.snow).lerp(C.snowShade, Math.min(1, Math.max(0, 0.25 + n * 0.5 + slope)));
    case "mud":
      if (n > 0.35) return out.copy(C.mudGrass).lerp(C.mud, 0.4 + 0.3 * g);
      return out.copy(C.mud).lerp(C.mudDark, Math.min(1, Math.max(0, 0.3 + slope * 1.2 + g * 0.3)));
    case "jungle":
      if (slope > 0.6 && h > 4) return out.copy(C.rockDark).lerp(C.jungleDark, 0.4);
      return out.copy(C.jungle).lerp(n > 0 ? C.jungleDark : C.grass, Math.abs(n) * 0.9);
    default:
      return null;
  }
}

function faceColor(world: World, out: Color, x: number, z: number, h: number, slope: number) {
  const surf = world.surface(x, z);
  const inland = surf.inland;
  const n = patch(x, z);
  const islet = surf.islet && surf.inland > -30 ? surf.islet : null;
  const volcanic = islet?.kind === "volcanic";
  if (world.kind !== "battle" && !islet && Math.hypot(x - VOLCANO.x, z - VOLCANO.z) < VOLCANO.craterRadius + 1) return out.copy(C.lava);
  // Nền nhân tạo của Battleground: đường nhựa, sân bê tông, sân đá, đất trống.
  if (surf.ground && h >= WATER_LEVEL + 0.35) {
    const g = grain(x, z);
    // Tuyết phủ lên đường phố, sân bê tông (mỏng hơn ngoài đồng).
    if (world.biome === "snow" && surf.ground !== "dirt") return out.copy(surf.ground === "asphalt" ? C.asphalt : C.concrete).lerp(C.snow, 0.35 + 0.3 * g);
    if (surf.ground === "dirt" && world.biome === "snow") return out.copy(C.snowMud).lerp(C.dirt, 0.3 * g);
    if (surf.ground === "dirt" && world.biome === "desert") return out.copy(C.duneDark).lerp(C.dirt, 0.35 + 0.2 * g);
    if (surf.ground === "asphalt") return out.copy(C.asphalt).multiplyScalar(0.92 + 0.12 * g);
    if (surf.ground === "concrete") return out.copy(C.concrete).multiplyScalar(0.9 + 0.12 * g);
    if (surf.ground === "stone") return out.copy(C.rock).lerp(C.dirt, 0.25 + 0.2 * g);
    return out.copy(C.dirt).lerp(C.straw, 0.15 * g);
  }
  if (h < WATER_LEVEL - 0.3) {
    const bed = surf.reef ? C.reefBed : volcanic ? C.blackWet : C.bed;
    return out.copy(bed).lerp(C.deepBed, Math.min(1, (WATER_LEVEL - h) / (surf.reef ? 9 : 7)));
  }
  if (h < WATER_LEVEL + 0.35) return out.copy(volcanic ? C.blackWet : C.wetSand);
  // Chiến trường có cảnh quan riêng (trừ bãi biển ven bờ của cảnh quan mặc định).
  if (world.biome && world.biome !== "temperate" && (world.biome !== "jungle" || inland > 14)) {
    const tinted = biomeColor(world, out, x, z, h, slope, n);
    if (tinted) return tinted;
  }
  // Sàn trong lòng hang, hầm và sân trước cửa: đất nện lẫn đá vụn.
  if (surf.pad || world.structureAt(x, z)) return out.copy(C.dirt).lerp(C.rockDark, 0.3 + 0.3 * grain(x, z));
  // Dốc đứng thì lộ đá, bất kể vùng nào.
  if (slope > 0.55 && h > 2) return out.copy(C.rockDark).lerp(C.rock, grain(x, z));
  if (islet) {
    switch (islet.kind) {
      case "volcanic":
        return h > 4 ? out.copy(C.ash).lerp(C.rockDark, Math.max(0, n) * 0.6) : out.copy(C.blackSand).lerp(C.ash, Math.max(0, n) * 0.5);
      case "rocky":
        if (h > 3 || n > 0.3) return out.copy(C.rock).lerp(C.rockDark, 0.5 + 0.5 * n);
        return inland < 4 ? out.copy(C.sand).lerp(C.rock, 0.4) : out.copy(C.grassLight).lerp(C.rock, 0.35);
      case "sandbar":
      case "atoll":
        return inland < 6 + n * 2 ? out.copy(C.sand) : out.copy(C.sand).lerp(C.grassLight, 0.5 + 0.3 * n);
      case "jungle":
        if (inland < 4 + n * 1.5) return out.copy(C.sand).lerp(C.wetSand, Math.min(1, Math.max(0, 1 - inland / 2)) * 0.8);
        if (inland < 7) return out.copy(C.sand).lerp(C.grassLight, Math.max(0, (inland - 4) / 3));
        return out.copy(C.grass).lerp(C.forest, 0.5 + 0.5 * n);
    }
  }
  if (world.zoneAt(x, z) === "volcano" && h > 6) return out.copy(C.ash).lerp(C.rockDark, Math.max(0, n) * 0.6);
  if (h > 8) return out.copy(C.rock).lerp(C.rockDark, 0.5 + 0.5 * n);
  if (inland < 12 + n * 3) return out.copy(C.sand).lerp(C.wetSand, Math.min(1, Math.max(0, 1 - inland / 4)) * 0.8);
  if (inland < 16) return out.copy(C.sand).lerp(C.grassLight, Math.max(0, (inland - 12) / 4));
  if (inland < 40) out.copy(C.grass).lerp(C.forest, 0.5 + 0.5 * n);
  else out.copy(C.forest).lerp(n > 0.2 ? C.forestDark : C.grassLight, Math.abs(n) * 0.8);
  // Nền dưới đám cỏ tranh ngả màu rơm.
  for (const p of world.tallGrass) {
    const dx = p.x - x;
    const dz = p.z - z;
    const reach = p.radius * 1.2;
    if (dx * dx + dz * dz >= reach * reach) continue;
    const d = Math.hypot(dx, dz) / p.radius;
    if (d < 1.2) out.lerp(C.straw, 0.55 * Math.min(1, (1.2 - d) * 2));
  }
  return out;
}

/**
 * Trộn vân địa hình tại một đỉnh: [cát, cỏ, vách đá, đất], cùng logic vùng với faceColor nhưng gọn hơn
 * (tính theo đỉnh nên chỗ giáp hai loại chuyển dần, không gãy theo mặt tam giác).
 */
function splatAt(world: World, x: number, z: number, h: number, slope: number): [number, number, number, number] {
  const surf = world.surface(x, z);
  const n = patch(x, z);
  const islet = surf.islet && surf.inland > -30 ? surf.islet : null;
  if (h < WATER_LEVEL + 0.35) return [1, 0, 0, 0];
  if (surf.ground) return surf.ground === "dirt" ? [0, 0, 0.2, 0.8] : [0, 0, 1, 0];
  // Cảnh quan chiến trường: cát (sa mạc, tuyết dùng vân cát mịn), bùn đất, rừng.
  if (world.biome === "desert" || world.biome === "snow") return slope > 0.55 && h > 2 ? [0.3, 0, 0.7, 0] : [1, 0, 0, 0];
  if (world.biome === "mud") return n > 0.35 ? [0, 0.5, 0, 0.5] : slope > 0.55 ? [0, 0, 0.5, 0.5] : [0, 0, 0.1, 0.9];
  if (surf.pad || world.structureAt(x, z)) return [0, 0, 0.3, 0.7];
  if (slope > 0.55 && h > 2) return [0, 0, 1, 0];
  const mix = (t: number, a: [number, number, number, number], b: [number, number, number, number]) =>
    a.map((v, i) => v * (1 - t) + b[i]! * t) as [number, number, number, number];
  const SAND: [number, number, number, number] = [1, 0, 0, 0];
  const GRASS: [number, number, number, number] = [0, 1, 0, 0];
  const CLIFF: [number, number, number, number] = [0, 0, 1, 0];
  const DIRT: [number, number, number, number] = [0, 0, 0, 1];
  if (islet) {
    switch (islet.kind) {
      case "volcanic":
        return h > 4 ? mix(0.4, DIRT, CLIFF) : mix(0.3, SAND, DIRT);
      case "rocky":
        if (h > 3 || n > 0.3) return CLIFF;
        return surf.inland < 4 ? mix(0.4, SAND, CLIFF) : mix(0.35, GRASS, CLIFF);
      case "sandbar":
      case "atoll":
        return surf.inland < 6 + n * 2 ? SAND : mix(0.5, SAND, GRASS);
      case "jungle":
        if (surf.inland < 4 + n * 1.5) return SAND;
        if (surf.inland < 7) return mix(Math.max(0, (surf.inland - 4) / 3), SAND, GRASS);
        return GRASS;
    }
  }
  if (world.zoneAt(x, z) === "volcano" && h > 6) return mix(0.35, DIRT, CLIFF);
  if (h > 8) return mix(Math.min(1, (h - 8) / 3), GRASS, CLIFF);
  const inland = surf.inland;
  if (inland < 12 + n * 3) return SAND;
  if (inland < 16) return mix(Math.max(0, (inland - 12) / 4), SAND, GRASS);
  // Rừng sâu: đất lẫn cỏ.
  return inland > 40 && n > 0.2 ? mix(0.35, GRASS, DIRT) : GRASS;
}

interface TerrainChunk {
  geometry: BufferGeometry;
}

/**
 * Dựng hình vẽ địa hình từ lưới độ cao của từng ô (terrainField.ts: ô có đất hay đáy nông dùng lưới mịn,
 * ô toàn biển sâu dùng lưới thưa). Màu, pháp tuyến và trọng số vân tính theo đỉnh nên mặt đất chuyển mượt.
 */
function buildTerrain(world: World, grids: readonly TerrainGrid[]): TerrainChunk[] {
  const chunks: TerrainChunk[] = [];
  const tint = new Color();
  const heightOn = latticeHeight(world);
  for (const { verts, indices, cells } of grids) {
    // Lưới dùng chung đỉnh: pháp tuyến và màu nội suy mượt giữa các đỉnh (không còn tô phẳng từng mặt).
    const grid = new BufferGeometry();
    grid.setAttribute("position", new BufferAttribute(verts, 3));
    grid.setIndex(new BufferAttribute(indices, 1));
    const count = (cells + 1) * (cells + 1);
    const normals = new Float32Array(count * 3);
    const colors = new Float32Array(count * 3);
    const splat = new Float32Array(count * 4);
    const e = FINE;
    for (let v = 0; v < count; v++) {
      const x = verts[v * 3]!;
      const y = verts[v * 3 + 1]!;
      const z = verts[v * 3 + 2]!;
      // Pháp tuyến tính thẳng từ độ cao thế giới nên hai ô cạnh nhau khớp nhau, không lộ đường nối.
      const nx = heightOn(x - e, z) - heightOn(x + e, z);
      const nz = heightOn(x, z - e) - heightOn(x, z + e);
      const len = Math.hypot(nx, 2 * e, nz);
      normals[v * 3] = nx / len;
      normals[v * 3 + 1] = (2 * e) / len;
      normals[v * 3 + 2] = nz / len;
      const slope = 1 - (2 * e) / len;
      faceColor(world, tint, x, z, y, slope);
      // Lệch màu rất nhẹ theo chỗ, cho đỡ phẳng lì.
      tint.multiplyScalar(0.96 + 0.06 * grain(x, z));
      tint.toArray(colors, v * 3);
      splat.set(splatAt(world, x, z, y, slope), v * 4);
    }
    grid.setAttribute("normal", new BufferAttribute(normals, 3));
    grid.setAttribute("color", new BufferAttribute(colors, 3));
    grid.setAttribute("splat", new BufferAttribute(splat, 4));
    grid.userData.smooth = true;
    grid.computeBoundingSphere();
    chunks.push({ geometry: grid });
  }
  return chunks;
}

/**
 * Mặt đất gần nước: cát ướt sẫm màu và bóng hơn ở mép nước (mép ướt dâng hạ theo sóng), đáy biển có vân sáng
 * lung linh do nắng khúc xạ qua mặt sóng (caustics), càng sâu càng mờ và ngả xanh.
 */
/** Vân sáng khúc xạ (caustics): 4 vòng lặp trải ra lúc dựng shader. */
const caustic = Fn(([p, t]: [V2, F]) => {
  const inten = 0.005;
  let i = p.toVar();
  let c: F = float(1);
  for (let n = 0; n < 4; n++) {
    const tt = t.mul(1 - 3.5 / (n + 1));
    i = p.add(vec2(cos(tt.sub(i.x)).add(sin(tt.add(i.y))), sin(tt.sub(i.y)).add(cos(tt.add(i.x))))).toVar();
    c = c.add(float(1).div(length(vec2(p.x.div(sin(i.x.add(tt)).div(inten)), p.y.div(cos(i.y.add(tt)).div(inten))))));
  }
  const k = float(1.17).sub(c.div(4).pow(1.4));
  return k.abs().pow(8).clamp(0, 2);
});

function seabedLight(m: MeshStandardMaterial) {
  const { uTime, uTide } = waterUniforms;
  const above = positionWorld.y.sub(uTide.add(WATER_LEVEL));
  const wetLine = sin(uTime.mul(0.75).add(positionWorld.x.add(positionWorld.z).mul(0.05))).mul(0.25).add(0.45);
  const wet = smoothstep(0, wetLine, above).oneMinus().toVar("tenSeabedWet");
  const depth = above.negate().max(0);
  wrapSlot(m, "colorNode", materialColor, (cur) => {
    const c = vec4(cur as V4);
    const wetted = c.rgb.mul(wet.mul(0.32).oneMinus());
    // Càng sâu càng mất màu đỏ, ngả xanh lục lam.
    return vec4(mix(wetted, wetted.mul(vec3(0.55, 0.85, 0.95)), smoothstep(0, 6, depth)), c.a);
  });
  wrapSlot(m, "roughnessNode", materialRoughness, (cur) => mix(cur as F, float(0.3), wet.mul(step(0, above))));
  // Vân sáng theo nắng trực tiếp đang chiếu xuống (đêm thì tắt). Cộng như phát sáng để vẫn nhận sương mù; bản cũ
  // nhân đúng phần ánh sáng trực tiếp thật (có bóng đổ), ở đây ước theo cường độ mặt trời của DayCycle.
  const fade = smoothstep(0, 0.6, depth).mul(smoothstep(4, 14, depth).oneMinus());
  const sunView = transformDirection(skyUniforms.uSunDir, cameraViewMatrix);
  const sunLit = normalView.dot(sunView).max(0).mul(skyUniforms.uSunDir.y.max(0).pow(0.6).mul(2.1).add(0.6)).mul(skyUniforms.uNight.oneMinus()).mul(cloudShade(positionWorld.xz)).mul(1 / Math.PI);
  const c = caustic(positionWorld.xz.mul(0.4).add(vec2(0, uTime.mul(0.03))).mod(6.28318).sub(250), uTime.mul(0.5));
  wrapSlot(m, "emissiveNode", color(0, 0, 0), (cur) => (cur as V3).add(diffuseColor.rgb.mul(skyUniforms.uSunColor).mul(sunLit).mul(c).mul(2.2).mul(fade).mul(step(above, 0))));
}

/**
 * Vân PBR thật cho địa hình (REALISM-R3-PLAN.md, R3.2): một bộ vân cho mỗi kênh splat [cát, cỏ, vách đá, đất], đổi theo
 * biome (tuyết dùng kênh cát). null = kênh không xuất hiện ở biome đó (splatAt): không tải, không lấy mẫu.
 */
const TERRAIN_SETS: Record<string, [string, string | null, string, string]> = {
  // Đảo sinh tồn, Battleground: đất trống là lối mòn lún phún cỏ.
  default: ["terrain_sand", "terrain_grass", "terrain_rock", "terrain_path"],
  // Đồng quê, núi rừng ôn đới: đồng cỏ lẫn đá; đất nện lẫn sỏi, lá rụng quanh công trình, đường đi.
  temperate: ["terrain_sand", "terrain_meadow", "terrain_rock", "terrain_forest_floor"],
  // Rừng nhiệt đới: thảm lá mục thay cỏ; đất bùn lẫn đá.
  jungle: ["terrain_sand", "terrain_leaf_litter", "terrain_rock", "terrain_mud_rocks"],
  desert: ["terrain_sand", null, "terrain_sandstone", "terrain_dry_rocks"],
  // Đất trống dưới tuyết: sỏi, gạch vụn.
  snow: ["terrain_snow", null, "terrain_rock", "terrain_gravel"],
  // Chiến hào: mảng đất cháy sém vì pháo xen bùn.
  mud: ["terrain_sand", "terrain_burned", "terrain_rock", "terrain_mud"],
};

/**
 * Gắn vân thật lên vật liệu địa hình. Màu đỉnh (faceColor) vẫn quyết định màu từng vùng; ảnh góp chi tiết sáng tối quanh
 * màu trung bình của nó (mip 1×1) và normal map. Không dùng ảnh ORM: 4 lớp × 3 ảnh cộng các ảnh sẵn có (vân chi tiết,
 * bóng đổ, môi trường) là 19 ảnh, quá giới hạn 16 ảnh mỗi shader (WebGPU mặc định, WebGL2 trên Mac). Chiếu theo trục trội của pháp tuyến (mặt đất: từ
 * trên xuống; vách dựng: từ bên) nên vách đá không bị kéo giãn. Ảnh giữ chỗ cho tỉ lệ 1, normal tắt theo `ready`:
 * đồ thị shader không đổi khi ảnh về.
 */
function terrainPbr(m: MeshStandardMaterial, ids: readonly (string | null)[]) {
  const n = normalWorldGeometry.normalize();
  const an = n.abs();
  const onY = an.y.greaterThanEqual(an.x.max(an.z));
  const onX = an.x.greaterThan(an.z);
  const X = vec3(1, 0, 0);
  const Y = vec3(0, 1, 0);
  const Z = vec3(0, 0, 1);
  const tangent = select(onY, X, select(onX, Z, X));
  const bitangent = select(onY, Z, Y);
  // Ảnh KTX2 gốc ở góc trên: trục v đảo dấu cho ảnh đứng thẳng trên vách.
  const uvBase = vec2(positionWorld.dot(tangent), positionWorld.dot(bitangent).negate());
  const w = attribute("splat", "vec4");
  const weights = [w.x, w.y, w.z, w.w];
  let detail: V3 = vec3(0);
  let tilt: V2 = vec2(0);
  ids.forEach((id, i) => {
    const wi = weights[i]! as F;
    if (!id) {
      detail = detail.add(wi) as V3;
      return;
    }
    const { ready, scale } = assetUniforms(id);
    const uv = uvBase.mul(scale);
    const col = assetTexture(id, "color").sample(uv) as unknown as V4;
    const avg = assetTexture(id, "color").sample(vec2(0.5)).level(float(16)) as unknown as V4;
    const nrm = assetTexture(id, "normal").sample(uv) as unknown as V4;
    detail = detail.add(col.rgb.div(avg.rgb.max(0.02)).min(3).mul(wi)) as V3;
    tilt = tilt.add(nrm.xy.mul(2).sub(1).mul(ready).mul(wi)) as V2;
  });
  const sum = w.dot(vec4(1)).max(1e-3);
  const s = slots(m);
  s.colorNode = vec4(detail.div(sum), 1);
  // Hai trục ảnh chiếu xuống mặt phẳng tiếp tuyến của đỉnh (sườn dốc), rồi nghiêng pháp tuyến theo normal map.
  const tp = tangent.sub(n.mul(n.dot(tangent))).normalize();
  const bp = bitangent.sub(n.mul(n.dot(bitangent))).normalize();
  const t = tilt.div(sum);
  const world = n.add(tp.mul(t.x)).add(bp.mul(t.y)).normalize();
  s.normalNode = cameraViewMatrix.mul(vec4(world, 0)).xyz.normalize();
}

/** Trại, điểm sự kiện, chỗ đào: không mọc cỏ dày (người qua lại giẫm hết). */
function grassClearings(room: IslandRoom, world: World) {
  if (world.kind === "battle") return () => {};
  const fixed = [
    ...ANCHORS.map((a) => [a.x, a.z, LANDMARK_ANCHORS.has(a.type) ? 10 : 3.5] as const),
    ...TREASURE_SITES.map((t) => [t.x, t.z, 2.5] as const),
  ];
  return (out: Vector3[]) => {
    let i = 0;
    const st = room.state;
    if (!st.campPacked) out[i++]!.set(st.campX, st.campZ, 7.5);
    for (const [x, z, r] of fixed) if (i < out.length) out[i++]!.set(x, z, r);
  };
}

const LANDMARK_ANCHORS = new Set(["shipwreck", "jungle_ruin", "cliff_nest", "hot_spring"]);

function terrainMaterial(assets: AssetLevel, biome: string | undefined) {
  const m = detailed(new MeshStandardMaterial({ vertexColors: true, roughness: 0.95 }), "grass");
  if (assets !== "off") terrainPbr(m, TERRAIN_SETS[biome ?? ""] ?? TERRAIN_SETS.default!);
  seabedLight(m);
  m.userData.detailSplat = true;
  m.userData.detailBump = 0.2;
  m.userData.detailStrength = 0.24;
  return m;
}

export function Terrain({ room, world }: { room: IslandRoom; world: World }) {
  const clearings = useMemo(() => grassClearings(room, world), [room, world]);
  const grids = useMemo(() => terrainGrids(world), [world]);
  const chunks = useMemo(() => buildTerrain(world, grids), [world, grids]);
  const geometries = useMemo(() => chunks.map((c) => c.geometry), [chunks]);
  // Vẽ: gộp từng khối 4 × 4 ô thành một lưới (bản đồ biển 2 km có ~1 700 ô, mỗi ô một lệnh vẽ thì quá nhiều); vẫn cắt
  // bỏ khối ngoài tầm nhìn. Cỏ, va chạm vẫn dùng từng ô.
  const blocks = useMemo(() => {
    const groups = new Map<string, BufferGeometry[]>();
    grids.forEach((g, i) => {
      const key = `${g.cx >> 2},${g.cz >> 2}`;
      const list = groups.get(key) ?? [];
      list.push(geometries[i]!);
      groups.set(key, list);
    });
    return [...groups.values()].map((list) => {
      const merged = mergeGeometries(list)!;
      merged.userData.smooth = true;
      merged.computeBoundingSphere();
      merged.computeBoundingBox();
      // Cả khối nằm sâu dưới đáy biển (nước sâu gần như đục hẳn): chỉ vẽ khi camera lặn xuống nước.
      return { geometry: merged, deep: merged.boundingBox!.max.y < WATER_LEVEL - 16 };
    });
  }, [grids, geometries]);
  useEffect(() => () => blocks.forEach((b) => b.geometry.dispose()), [blocks]);
  const deepRefs = useRef<(Mesh | null)[]>([]);
  useFrame(() => {
    for (const m of deepRefs.current) if (m) m.visible = localEnv.underwater;
  });
  // 100 ô vẽ (mỗi ô một draw call, cắt bớt phần ngoài tầm nhìn) nhưng va chạm chỉ một heightfield phủ cả bản đồ
  // (bản đồ chiến trường rộng hơn MAP_HALF_SIZE): dựng ~1 ms thay vì ~130 ms cho 25 trimesh 212 000 tam giác.
  const field = useMemo(() => terrainField(grids, world.half ?? MAP_HALF_SIZE), [grids, world]);
  // Số lá cỏ do mức chất lượng quyết định (0 ở "low"): mỗi bụi là một vòng lặp 32 phép tính trên
  // vertex, 100 000 bụi là khoảng 22 triệu phép tính mỗi khung hình.
  const { grass, assets } = useProfile();
  const material = useMemo(() => terrainMaterial(assets, world.biome), [assets, world.biome]);
  useEffect(() => () => material.dispose(), [material]);
  useEffect(() => () => chunks.forEach((c) => c.geometry.dispose()), [chunks]);
  return (
    <RigidBody type="fixed" colliders={false}>
      <HeightfieldCollider args={[field.nrows, field.ncols, field.heights as unknown as number[], field.scale]} />
      {blocks.map((b, i) => (
        <mesh key={i} ref={b.deep ? (m) => void (deepRefs.current[i] = m) : undefined} geometry={b.geometry} material={material} receiveShadow />
      ))}
      {grass > 0 && <GrassField geometries={geometries} count={grass} clearings={clearings} heightAt={world.heightAt} half={world.half ?? MAP_HALF_SIZE} />}
    </RigidBody>
  );
}

// ---------------------------------------------------------------------------
// Hang động: va chạm vẫn là khối hộp, phần nhìn thấy là đá lởm chởm phủ ngoài.
// ---------------------------------------------------------------------------

interface Block {
  size: [number, number, number];
  at: [number, number, number];
}

/** Khối hộp chia nhỏ rồi xô lệch đỉnh (theo vị trí thế giới, nên các cạnh chung vẫn khép kín). */
function rockBlock(size: [number, number, number], at: [number, number, number]): BufferGeometry {
  const seg = (n: number) => Math.max(1, Math.round(n / 1.2));
  const g = new BoxGeometry(size[0], size[1], size[2], seg(size[0]), seg(size[1]), seg(size[2]));
  const p = g.attributes.position!;
  for (let i = 0; i < p.count; i++) {
    const wx = p.getX(i) + at[0];
    const wy = p.getY(i) + at[1];
    const wz = p.getZ(i) + at[2];
    const j = 0.28;
    p.setXYZ(i, p.getX(i) + (grain(wx, wy + wz) - 0.5) * j, p.getY(i) + (grain(wy, wx - wz) - 0.5) * j, p.getZ(i) + (grain(wz, wx + wy) - 0.5) * j);
  }
  const flat = g.toNonIndexed();
  flat.computeVertexNormals();
  return flat;
}

function Cave() {
  const floor = 3;
  const height = 4.5;
  const blocks: Block[] = [
    { size: [1.5, height, 14], at: [CAVE.x - 5.5, floor + height / 2, CAVE.z - 2] },
    { size: [1.5, height, 14], at: [CAVE.x + 5.5, floor + height / 2, CAVE.z - 2] },
    { size: [12.5, height, 1.5], at: [CAVE.x, floor + height / 2, CAVE.z - 9] },
    { size: [12.5, 1.5, 15.5], at: [CAVE.x, floor + height + 0.75, CAVE.z - 2] },
    { size: [6, height, 1], at: [CAVE.x - 1.5, floor + height / 2, CAVE.z - 3] },
    { size: [3.5, height, 1.5], at: [CAVE.x - 3.5, floor + height / 2, CAVE.z + 5] },
    { size: [3.5, height, 1.5], at: [CAVE.x + 3.5, floor + height / 2, CAVE.z + 5] },
  ];
  const geometries = useMemo(() => blocks.map((b) => rockBlock([b.size[0] + 0.2, b.size[1] + 0.1, b.size[2] + 0.2], b.at)), []);
  return (
    <>
      <RigidBody type="fixed" colliders={false}>
        {blocks.map((b, i) => (
          <group key={i} position={b.at}>
            <CuboidCollider args={[b.size[0] / 2, b.size[1] / 2, b.size[2] / 2]} />
            <mesh geometry={geometries[i]} castShadow receiveShadow>
              <meshStandardMaterial color={i === 3 ? "#5f5a55" : "#716b65"} flatShading roughness={1} />
            </mesh>
          </group>
        ))}
      </RigidBody>
      {/* Đuốc cắm cửa hang: dẫn đường ban đêm. */}
      {[-1, 1].map((side) => (
        <group key={side} position={[CAVE.x + side * 2.2, floor + 2.2, CAVE.z + 6.2]}>
          <mesh>
            <cylinderGeometry args={[0.06, 0.08, 1, 5]} />
            <meshStandardMaterial color="#5a3d22" flatShading />
          </mesh>
          <Flame position={[0, 0.5, 0]} width={0.35} height={0.6} seed={side * 0.37 + 0.5} />
        </group>
      ))}
      <pointLight position={[CAVE.x, floor + 3, CAVE.z + 6.5]} color="#ff9a4a" intensity={8} distance={10} />
    </>
  );
}

// ---------------------------------------------------------------------------
// Núi lửa: hồ dung nham phát sáng và cột khói dày dần theo mức núi lửa.
// ---------------------------------------------------------------------------

const SMOKE_PUFFS = 22;

function Volcano({ room }: { room: IslandRoom }) {
  const level = useRoomSnapshot(room, (s) => s.volcano);
  const lava = useRef<Mesh>(null);
  const smoke = useRef<InstancedMesh>(null);
  const glow = useRef<PointLight>(null);
  const top = heightAt(VOLCANO.x, VOLCANO.z);
  const puffs = useMemo(() => {
    const rand = mulberry32(21);
    return Array.from({ length: SMOKE_PUFFS }, () => ({ offset: rand(), drift: rand() * Math.PI * 2, size: 0.7 + rand() * 0.6 }));
  }, []);
  const dummy = useMemo(() => new Object3D(), []);

  useFrame(({ clock }) => {
    const t = clock.elapsedTime;
    const heat = 0.3 + (level / 100) * 0.7;
    if (lava.current) {
      const m = lava.current.material as MeshStandardMaterial;
      m.emissiveIntensity = (1.4 + Math.sin(t * 1.7) * 0.3) * (1 + heat);
    }
    if (glow.current) glow.current.intensity = (20 + Math.sin(t * 2.3) * 5) * heat * (0.6 + sky.night);
    const mesh = smoke.current;
    if (!mesh) return;
    const rise = 3 + heat * 5;
    puffs.forEach((p, i) => {
      const life = (t * (0.06 + heat * 0.05) + p.offset) % 1;
      const r = life * (2 + heat * 5);
      dummy.position.set(VOLCANO.x + Math.cos(p.drift + t * 0.1) * r + life * 6, top + 1 + life * rise * 4, VOLCANO.z + Math.sin(p.drift) * r);
      const s = p.size * (1 + life * (2 + heat * 4)) * Math.sin(Math.PI * Math.min(1, life * 1.3));
      dummy.scale.setScalar(Math.max(0.001, s));
      dummy.rotation.set(t * 0.1 + i, i, 0);
      dummy.updateMatrix();
      mesh.setMatrixAt(i, dummy.matrix);
    });
    mesh.instanceMatrix.needsUpdate = true;
  });

  return (
    <>
      <mesh ref={lava} rotation-x={-Math.PI / 2} position={[VOLCANO.x, top + 0.4, VOLCANO.z]}>
        <circleGeometry args={[3.6, 12]} />
        <meshStandardMaterial color="#ff7a1a" emissive="#ff4d00" emissiveIntensity={2} toneMapped={false} />
      </mesh>
      <pointLight ref={glow} position={[VOLCANO.x, top + 4, VOLCANO.z]} color="#ff6a2a" distance={60} decay={1.2} />
      <instancedMesh ref={smoke} args={[undefined, undefined, SMOKE_PUFFS]} frustumCulled={false}>
        <icosahedronGeometry args={[1, 0]} />
        <meshStandardMaterial color="#9a938e" flatShading transparent opacity={0.7} roughness={1} depthWrite={false} />
      </instancedMesh>
    </>
  );
}

function Boat({ room }: { room: IslandRoom }) {
  const hull = useRoomSnapshot(room, (s) => s.hull);
  const boat = useRef<Group>(null);
  const boatZ = shoreRadius(0, 1) + 4;
  const hullGeo = useMemo(() => {
    const g = new BoxGeometry(2.4, 1, 6.4, 2, 1, 4);
    const p = g.attributes.position!;
    for (let i = 0; i < p.count; i++) {
      const z = p.getZ(i);
      const y = p.getY(i);
      // Thu hẹp hai đầu thành mũi và lái, đáy hẹp hơn mạn.
      const taper = 1 - Math.pow(Math.abs(z) / 3.2, 2.2) * 0.85;
      const bottom = y < 0 ? 0.55 : 1;
      p.setX(i, p.getX(i) * taper * bottom);
      if (y > 0) p.setY(i, y + Math.pow(Math.abs(z) / 3.2, 2) * 0.35);
    }
    const flat = g.toNonIndexed();
    flat.computeVertexNormals();
    return flat;
  }, []);
  // Thuyền càng hư càng nghiêng và buồm càng rách.
  const damage = 1 - hull / 100;

  useFrame(({ clock }) => {
    const b = boat.current;
    if (!b) return;
    const t = clock.elapsedTime;
    b.position.y = tide.level + 0.35 + Math.sin(t * 1.2) * 0.12 - damage * 0.35;
    b.rotation.z = Math.sin(t * 0.9) * 0.05 + damage * 0.22;
    b.rotation.x = Math.sin(t * 0.7 + 1) * 0.03;
  });

  return (
    <group ref={boat} position={[0, 0, boatZ]}>
      <mesh geometry={hullGeo} castShadow receiveShadow>
        <meshStandardMaterial color="#8a4b27" flatShading roughness={0.9} />
      </mesh>
      <mesh position={[0, 0.52, 0]}>
        <boxGeometry args={[1.9, 0.06, 5.2]} />
        <meshStandardMaterial color="#b98a55" flatShading />
      </mesh>
      <mesh position={[0, 2.9, 0.4]} castShadow>
        <cylinderGeometry args={[0.07, 0.1, 5, 6]} />
        <meshStandardMaterial color="#5a3d22" flatShading />
      </mesh>
      <mesh position={[0, 3.1 - damage * 0.6, 1.3]} rotation-y={Math.PI / 2} scale={[1, 1 - damage * 0.55, 1]} castShadow>
        <planeGeometry args={[1.7, 3.6, 3, 3]} />
        <meshStandardMaterial color={damage > 0.6 ? "#b8ad97" : "#efe6d2"} side={DoubleSide} flatShading />
      </mesh>
    </group>
  );
}

export function Island({ room, world }: { room: IslandRoom; world: World }) {
  return (
    <>
      <WindClock />
      <Terrain room={room} world={world} />
      <Water world={world} tidal />
      <StaticShadowRoot>
        <Trees room={room} world={world} />
        <Vegetation world={world} />
        <Structures world={world} />
      </StaticShadowRoot>
      <Points room={room} world={world} />
      <Wildlife room={room} />
      <SeaLife world={world} />
      <Cave />
      <Volcano room={room} />
      <Camp room={room} world={world} />
      <Landmarks world={world} />
      <Boat room={room} />
      <SurvivalWorld room={room} world={world} />
    </>
  );
}

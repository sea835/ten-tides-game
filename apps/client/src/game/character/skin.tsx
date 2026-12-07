import { useEffect, useState } from "react";
import { Bone, Color, Matrix4, MeshStandardMaterial, RepeatWrapping, Skeleton, SkinnedMesh, Sphere, Vector3, type Group, type Material, type Object3D, type Texture } from "three";
import { loadModel } from "../gpu/assets.ts";

// Lính có xương (R3.7): lưới MakeHuman CC0 dựng sẵn bằng scripts/assets/soldier.sh, bộ xương đặt đúng điểm xoay của
// rig thủ tục (Character.tsx). Mỗi xương gắn làm con của nhóm khớp cùng tên, ma trận cục bộ cố định = độ lệch giữa tư thế
// gốc của xương và của nhóm. Nhờ vậy dáng đi, ngắm, nằm, IK, ragdoll và hitbox giữ nguyên: chỉ thay phần hình.

/** Điểm xoay của rig thủ tục (khung nhân vật, tư thế gốc), phải trùng PIVOTS trong scripts/assets/soldier_rig.py. */
export interface RigPivots {
  HIP_X: number;
  HIP_Y: number;
  THIGH: number;
  SHIN: number;
  WAIST_Y: number;
  SHOULDER_X: number;
  SHOULDER_Y: number;
  UPPER: number;
  FORE: number;
  NECK_Y: number;
}

/** Các nhóm khớp của một nhân vật, theo tên xương trong GLB. */
export type SkinGroups = Record<string, Group | null | undefined>;

export function restPivots(p: RigPivots): Record<string, [number, number, number]> {
  const out: Record<string, [number, number, number]> = {
    body: [0, 0, 0],
    hips: [0, 0, 0],
    torso: [0, p.WAIST_Y, 0],
    head: [0, p.WAIST_Y + p.NECK_Y, 0],
  };
  for (const [s, x] of [["L", 1], ["R", -1]] as const) {
    out[`thigh_${s}`] = [x * p.HIP_X, p.HIP_Y, 0];
    out[`shin_${s}`] = [x * p.HIP_X, p.HIP_Y - p.THIGH, 0];
    out[`foot_${s}`] = [x * p.HIP_X, p.HIP_Y - p.THIGH - p.SHIN, 0];
    out[`upper_${s}`] = [x * p.SHOULDER_X, p.WAIST_Y + p.SHOULDER_Y, 0];
    out[`fore_${s}`] = [x * p.SHOULDER_X, p.WAIST_Y + p.SHOULDER_Y - p.UPPER, 0];
    out[`hand_${s}`] = [x * p.SHOULDER_X, p.WAIST_Y + p.SHOULDER_Y - p.UPPER - p.FORE, 0];
  }
  return out;
}

export interface Template {
  /** GLTFLoader tách lưới nhiều vật liệu thành nhiều SkinnedMesh (mỗi vật liệu một cái) dùng chung một bộ xương. */
  meshes: SkinnedMesh[];
  /** Tư thế gốc của từng xương trong khung nhân vật (nghịch đảo boneInverses). */
  rest: Map<string, Matrix4>;
}

const templates = new Map<string, Promise<Template | null>>();

function loadTemplate(id: string): Promise<Template | null> {
  let t = templates.get(id);
  if (!t) templates.set(id, (t = loadModel(id).then((m) => {
    if (!m) return null;
    const meshes: SkinnedMesh[] = [];
    m.scene.traverse((o) => {
      if ((o as SkinnedMesh).isSkinnedMesh) meshes.push(o as SkinnedMesh);
    });
    if (!meshes.length) return null;
    const sk = meshes[0]!.skeleton;
    const rest = new Map<string, Matrix4>();
    sk.bones.forEach((b, i) => rest.set(b.name, sk.boneInverses[i]!.clone().invert()));
    return { meshes, rest };
  })));
  return t;
}

/** Mô hình lính đã tải xong (null khi chưa có / tắt tài nguyên thật: giữ hình thủ tục). `soldier_arms`: tay góc nhìn thứ nhất. */
export function useSoldierTemplate(id = "soldier"): Template | null {
  const [t, setT] = useState<Template | null>(null);
  useEffect(() => {
    let live = true;
    void loadTemplate(id).then((v) => live && setT(v));
    return () => {
      live = false;
    };
  }, [id]);
  return t;
}

/** Vật liệu theo tên vật liệu MakeHuman (xem soldier_rig.py): áo quần thay bằng vải rằn ri của nhân vật, da nhuộm theo tông. */
export interface SkinLook {
  uniform: MeshStandardMaterial;
  skinTone: string;
  hairTone: string;
  /** Đội mũ: bỏ lưới tóc (tóc đâm xuyên mũ). */
  hideHair: boolean;
  opacity: number;
}

const skinMats = new Map<string, Material>();
const _white = new Color(1, 1, 1);

/** Ảnh rằn ri lặp dày hơn: UV MakeHuman trải cả bộ quân phục trong 0–1 (ảnh vân thủ tục thì vừa một mảnh áo). */
function denseCamo(m: MeshStandardMaterial, opacity: number): MeshStandardMaterial {
  const key = `uniform|${m.uuid}|${opacity}`;
  let out = skinMats.get(key) as MeshStandardMaterial | undefined;
  if (!out) {
    out = m.clone();
    if (m.map) {
      const t: Texture = m.map.clone();
      t.wrapS = t.wrapT = RepeatWrapping;
      t.repeat.set(7, 7);
      t.needsUpdate = true;
      out.map = t;
    }
    skinMats.set(key, out);
  }
  return out;
}

function pickMaterial(src: Material, look: SkinLook): Material {
  const name = src.name;
  if (/casualsuit|worksuit|shirt|pants/i.test(name)) return denseCamo(look.uniform, look.opacity);
  const hairy = /short0|hair|eyebrow/i.test(name);
  const key = `${src.uuid}|${/body/i.test(name) ? look.skinTone : hairy ? look.hairTone : ""}|${look.opacity}`;
  let m = skinMats.get(key);
  if (!m) {
    const c = (src as MeshStandardMaterial).clone();
    // Ảnh da MakeHuman là da sáng: nhuộm nửa chừng theo tông da của nhân vật (looks.ts) cho đa dạng.
    if (/body/i.test(name)) c.color.copy(_white).lerp(new Color(look.skinTone), 0.55);
    // Tóc, lông mày: ảnh xám, nhân màu tóc của nhân vật.
    if (hairy) c.color.set(look.hairTone).multiplyScalar(1.6);
    if (look.opacity < 1) {
      c.transparent = true;
      c.opacity = look.opacity;
    }
    skinMats.set(key, c);
    m = c;
  }
  return m;
}

const _m = new Matrix4();

/**
 * Dựng lưới có xương cho một nhân vật: xương là con của nhóm khớp tương ứng (ma trận cục bộ cố định), lưới gắn vào `root`.
 * Trả hàm gỡ.
 */
export function attachSkin(tpl: Template, root: Object3D, groups: SkinGroups, pivots: Record<string, [number, number, number]>, look: SkinLook): () => void {
  const sk = tpl.meshes[0]!.skeleton;
  const bones: Bone[] = [];
  for (const b of sk.bones) {
    const bone = new Bone();
    bone.name = b.name;
    const group = groups[b.name];
    const p = pivots[b.name];
    const rest = tpl.rest.get(b.name);
    if (group && p && rest) {
      // Ma trận cục bộ = (tư thế gốc của nhóm)⁻¹ · (tư thế gốc của xương); nhóm ở tư thế gốc không xoay, chỉ dời tới điểm xoay.
      bone.matrix.copy(_m.makeTranslation(-p[0], -p[1], -p[2]).multiply(rest));
      bone.matrixAutoUpdate = false;
      bone.matrixWorldNeedsUpdate = true;
      group.add(bone);
    } else {
      root.add(bone);
    }
    bones.push(bone);
  }
  const skeleton = new Skeleton(bones, sk.boneInverses.map((m) => m.clone()));
  // Mọi phần dùng chung bộ xương: thứ tự xương của từng phần trong GLB giống nhau (cùng một skin).
  const parts = look.hideHair ? tpl.meshes.filter((m) => !/short0|hair/i.test((m.material as Material).name)) : tpl.meshes;
  const meshes = parts.map((src) => {
    const mesh = new SkinnedMesh(src.geometry, pickMaterial(src.material as Material, look));
    mesh.name = "soldier_skin";
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    mesh.bind(skeleton, new Matrix4());
    // Khung bao cố định đủ rộng cho mọi tư thế (đứng, nằm, ragdoll): tính lại theo xương mỗi khung thì tốn.
    mesh.boundingSphere = new Sphere(new Vector3(0, 0.9, 0), 2.2);
    root.add(mesh);
    return mesh;
  });
  return () => {
    for (const mesh of meshes) root.remove(mesh);
    for (const b of bones) b.removeFromParent();
    skeleton.dispose();
  };
}

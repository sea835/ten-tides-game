# Bước 3 dựng lính: hai cánh tay cho góc nhìn thứ nhất (tay cầm súng, dao, lựu đạn), cùng nhân vật MPFB với soldier.glb.
# Chạy: blender -b --factory-startup <soldier.blend> -P soldier_fp.py -- <out.glb> [tex_px]
#
# Duỗi tay thẳng xuống như soldier_rig.py, nướng vào lưới, chỉ giữ cẳng tay + bàn tay (+ một đoạn bắp tay sát khuỷu).
# Bộ xương: fore_L/R ở khuỷu thật, hand_L/R ở cổ tay thật (trục hướng lên, không xoay), và 15 xương ngón mỗi bên
# (thumb/index/middle/ring/pinky_01..03_L/R) đặt ở khớp ngón với trục xương (head → tail) là TRỤC GẬP của khớp đó: game
# (ViewModel.tsx) đọc trục từ tư thế gốc của xương rồi uốn ngón theo từng kiểu cầm, mọi xương là con trực tiếp của nhóm.
import bpy, sys, mathutils

argv = sys.argv[sys.argv.index("--") + 1:]
out = argv[0]
TEX = int(argv[1]) if len(argv) > 1 else 1024
FINGERS = ("thumb", "index", "middle", "ring", "pinky")
KEEP_ABOVE_ELBOW = 0.09  # m bắp tay giữ lại phía trên khuỷu (che chỗ cắt khi khuỷu lọt vào khung hình)

rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
keep = ("male1591", "casualsuit", "gloves")
for o in list(bpy.data.objects):
    if o.type == "MESH" and not any(k in o.name for k in keep):
        bpy.data.objects.remove(o)
meshes = [o for o in bpy.data.objects if o.type == "MESH"]

bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode="POSE")
DOWN = mathutils.Vector((0, 0, -1))


def point(name: str, direction: mathutils.Vector):
    pb = rig.pose.bones[name]
    bpy.context.view_layer.update()
    m = pb.matrix.copy()
    q = m.col[1].to_3d().normalized().rotation_difference(direction)
    head = m.translation.copy()
    pb.matrix = mathutils.Matrix.Translation(head) @ q.to_matrix().to_4x4() @ mathutils.Matrix.Translation(-head) @ m
    bpy.context.view_layer.update()


for s in ("l", "r"):
    for b in (f"upperarm_{s}", f"lowerarm_{s}", f"hand_{s}"):
        point(b, DOWN)
bpy.context.view_layer.update()
# tên xương mới: (vị trí khớp, trục xương). Ngón: trục gập = trục X cục bộ của xương MakeHuman (dương = gập vào lòng
# bàn tay); riêng đốt 1 ngón cái là trục Z (vắt ngang lòng bàn tay).
joints: dict[str, tuple[mathutils.Vector, mathutils.Vector]] = {}
UP = mathutils.Vector((0, 0, 1))
for s, S in (("l", "L"), ("r", "R")):
    joints[f"fore_{S}"] = ((rig.matrix_world @ rig.pose.bones[f"lowerarm_{s}"].head).copy(), UP)
    joints[f"hand_{S}"] = ((rig.matrix_world @ rig.pose.bones[f"hand_{s}"].head).copy(), UP)
    for f in FINGERS:
        for i in (1, 2, 3):
            pb = rig.pose.bones[f"{f}_0{i}_{s}"]
            m = rig.matrix_world @ pb.matrix
            col = 2 if (f, i) == ("thumb", 1) else 0
            joints[f"{f}_0{i}_{S}"] = (m.translation.copy(), m.col[col].to_3d().normalized())
bpy.ops.object.mode_set(mode="OBJECT")


def target(mh: str) -> str | None:
    side = "L" if mh.endswith("_l") else "R" if mh.endswith("_r") else None
    if not side:
        return None
    base = mh[:-2]
    if base in ("upperarm", "lowerarm"):
        return f"fore_{side}"
    if base == "hand":
        return f"hand_{side}"
    if base.split("_")[0] in FINGERS:
        return f"{base}_{side}"
    return None


# Nướng tư thế, bỏ phần thân bị quần áo che (MASK), rồi xoá mọi đỉnh không thuộc cẳng tay / bàn tay.
for o in meshes:
    bpy.context.view_layer.objects.active = o
    if o.data.shape_keys:
        o.shape_key_clear()
    for m in list(o.modifiers):
        if m.type in ("ARMATURE", "MASK"):
            bpy.ops.object.modifier_apply(modifier=m.name)
        else:
            o.modifiers.remove(m)

for o in meshes:
    names = {g.index: g.name for g in o.vertex_groups}
    weights: dict[int, dict[str, float]] = {}
    drop = []
    for v in o.data.vertices:
        acc: dict[str, float] = {}
        tot = 0.0
        upper = 0.0
        for g in v.groups:
            tot += g.weight
            t = target(names[g.group])
            if t:
                acc[t] = acc.get(t, 0) + g.weight
                if names[g.group].startswith("upperarm"):
                    upper += g.weight
        arm = sum(acc.values())
        w = o.matrix_world @ v.co
        side = "L" if sum(x for k, x in acc.items() if k.endswith("_L")) > sum(x for k, x in acc.items() if k.endswith("_R")) else "R"
        too_high = upper > 0.5 and w.z > joints[f"fore_{side}"][0].z + KEEP_ABOVE_ELBOW
        if tot <= 0 or arm / tot < 0.5 or too_high:
            drop.append(v.index)
        else:
            weights[v.index] = {k: x / arm for k, x in acc.items()}
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="DESELECT")
    bpy.ops.object.mode_set(mode="OBJECT")
    for i in drop:
        o.data.vertices[i].select = True
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.delete(type="VERT")
    bpy.ops.object.mode_set(mode="OBJECT")
    # Sau khi xoá, chỉ số đỉnh dồn lại theo thứ tự cũ.
    kept = sorted(weights)
    o.vertex_groups.clear()
    groups = {n: o.vertex_groups.new(name=n) for n in joints}
    for new_i, old_i in enumerate(kept):
        for n, x in weights[old_i].items():
            groups[n].add([new_i], x, "REPLACE")
    print(o.name, "giữ", len(kept), "đỉnh")

meshes = [o for o in meshes if len(o.data.vertices)]
arm = bpy.data.armatures.new("arms")
new_rig = bpy.data.objects.new("arms", arm)
bpy.context.scene.collection.objects.link(new_rig)
bpy.context.view_layer.objects.active = new_rig
bpy.ops.object.mode_set(mode="EDIT")
for name, (p, axis) in joints.items():
    eb = arm.edit_bones.new(name)
    eb.head = p
    eb.tail = p + axis * (0.08 if axis is UP else 0.015)
    eb.roll = 0
bpy.ops.object.mode_set(mode="OBJECT")
bpy.data.objects.remove(rig)
for o in meshes:
    o.parent = new_rig
    o.matrix_parent_inverse.identity()
    mod = o.modifiers.new("Armature", "ARMATURE")
    mod.object = new_rig

bpy.ops.object.select_all(action="DESELECT")
for o in meshes:
    o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
bpy.ops.object.join()
body = bpy.context.view_layer.objects.active
body.name = "soldier_arms"
for img in bpy.data.images:
    if img.size[0] > TEX:
        img.scale(TEX, max(1, int(img.size[1] * TEX / img.size[0])))
print("materials:", [m.name for m in body.data.materials], "tris:", sum(len(p.vertices) - 2 for p in body.data.polygons))
print("bones:", len(joints))

bpy.ops.object.select_all(action="SELECT")
bpy.ops.export_scene.gltf(filepath=out, export_format="GLB", use_selection=True, export_skins=True, export_animations=False,
                          export_morph=False, export_yup=True, export_image_format="AUTO", export_apply=False)
print("saved", out)

# Bước 2 dựng lính: đưa nhân vật MPFB (soldier_mpfb.py) về rig của game rồi xuất GLB.
# Chạy: blender -b --factory-startup <soldier.blend> -P soldier_rig.py -- <out.glb> [tex_px]
#
# Rig trong game (Character.tsx) là cây nhóm khớp xoay quanh các điểm cố định, tư thế gốc đứng thẳng, tay xuôi:
#   body → hips → thigh/shin/foot (hai bên); body → torso → head, upper/fore/hand (hai bên).
# Ở đây: duỗi tay chân MakeHuman (tư thế chữ A) về tư thế đó, chỉnh cẳng chân cho cùng độ dài, nướng tư thế vào lưới,
# dựng bộ xương mới đặt khớp đúng điểm xoay của game và gộp trọng số da từ rig game_engine sang. Trong game mỗi xương
# gắn làm con của nhóm khớp cùng tên (CharacterSkin), nên mọi chuyển động thủ tục, IK, ragdoll giữ nguyên.
import bpy, sys, mathutils

argv = sys.argv[sys.argv.index("--") + 1:]
out = argv[0]
TEX = int(argv[1]) if len(argv) > 1 else 1024

# Điểm xoay của game (Character.tsx, mét, toạ độ game: y lên, mặt nhìn +z). Blender: (x, -z, y).
HIP_Y, HIP_X, THIGH, SHIN = 0.93, 0.095, 0.43, 0.41
WAIST_Y, SHOULDER_Y, SHOULDER_X, UPPER, FORE, NECK_Y = 1.0, 0.44, 0.195, 0.29, 0.26, 0.55
PIVOTS = {  # tên xương: (cha, vị trí trong khung nhân vật)
    "body": (None, (0, 0, 0)),
    "hips": ("body", (0, 0, 0)),
    "torso": ("body", (0, WAIST_Y, 0)),
    "head": ("torso", (0, WAIST_Y + NECK_Y, 0)),
}
for side, sx in (("L", 1), ("R", -1)):
    PIVOTS[f"thigh_{side}"] = ("hips", (sx * HIP_X, HIP_Y, 0))
    PIVOTS[f"shin_{side}"] = (f"thigh_{side}", (sx * HIP_X, HIP_Y - THIGH, 0))
    PIVOTS[f"foot_{side}"] = (f"shin_{side}", (sx * HIP_X, HIP_Y - THIGH - SHIN, 0))
    PIVOTS[f"upper_{side}"] = ("torso", (sx * SHOULDER_X, WAIST_Y + SHOULDER_Y, 0))
    PIVOTS[f"fore_{side}"] = (f"upper_{side}", (sx * SHOULDER_X, WAIST_Y + SHOULDER_Y - UPPER, 0))
    PIVOTS[f"hand_{side}"] = (f"fore_{side}", (sx * SHOULDER_X, WAIST_Y + SHOULDER_Y - UPPER - FORE, 0))

# Xương thêm cho Humanoid (tổng 56). 16 xương trên giữ nguyên pivot/trục; xương mới ở tư thế nghỉ không xoay nên lưới không đổi.
# "pelvis" nằm ở tầm hông làm Hips của Humanoid (tổ tiên chung của sống lưng và hai chân); vị trí còn lại lấy từ khớp MakeHuman.
FINGERS = ("thumb", "index", "middle", "ring", "pinky")

def extra_bones(joint) -> None:
    """joint(tên xương game_engine) → vị trí đã duỗi, trong khung game."""
    PIVOTS["pelvis"] = ("body", (0, HIP_Y + 0.02, 0))
    for n in ("hips", "torso"):
        PIVOTS[n] = ("pelvis", PIVOTS[n][1])
    for name, parent, mh in (("spine1", "torso", "spine_02"), ("spine2", "spine1", "spine_03"), ("neck", "spine2", "neck_01")):
        PIVOTS[name] = (parent, (0, joint(mh)[1], joint(mh)[2]))
    PIVOTS["head"] = ("neck", PIVOTS["head"][1])
    for side, s in (("L", "l"), ("R", "r")):
        PIVOTS[f"clavicle_{side}"] = ("spine2", joint(f"clavicle_{s}"))
        PIVOTS[f"upper_{side}"] = (f"clavicle_{side}", PIVOTS[f"upper_{side}"][1])
        fore, hand = PIVOTS[f"fore_{side}"][1], PIVOTS[f"hand_{side}"][1]
        PIVOTS[f"twist_{side}"] = (f"fore_{side}", tuple((a + b) / 2 for a, b in zip(fore, hand)))
        PIVOTS[f"toe_{side}"] = (f"foot_{side}", joint(f"ball_{s}"))
        for f in FINGERS:
            parent = f"hand_{side}"
            for k in (1, 2, 3):
                PIVOTS[f"{f}{k}_{side}"] = (parent, joint(f"{f}_0{k}_{s}"))
                parent = f"{f}{k}_{side}"

def targets(mh: str, height: float) -> list[tuple[str, float]]:
    """Xương game_engine → [(xương game, phần)]. height: cao độ đỉnh (m). "_l" là bên trái nhân vật, trùng "L"."""
    spine = {"pelvis": "hips", "spine_01": "torso", "spine_02": "spine1", "spine_03": "spine2", "head": "head"}
    if mh in spine: return [(spine[mh], 1.0)]
    if mh == "neck_01": return [("neck", 0.5), ("head", 0.5)]  # chia đôi để cổ không gãy nếp khi đầu quay
    side = "L" if mh.endswith("_l") else "R" if mh.endswith("_r") else None
    if not side: return []
    base = mh[:-2]
    finger, _, k = base.partition("_0")
    if finger in FINGERS and k: return [(f"{finger}{k}_{side}", 1.0)]
    if base == "lowerarm":  # nửa dưới cẳng tay chuyển dần sang xương xoắn
        t = (PIVOTS[f"fore_{side}"][1][1] - height) / FORE
        u = min(1.0, max(0.0, (t - 0.35) / 0.55))
        share = u * u * (3 - 2 * u)
        return [(f"fore_{side}", 1 - share), (f"twist_{side}", share)]
    name = {"clavicle": "clavicle", "thigh": "thigh", "calf": "shin", "foot": "foot", "ball": "toe", "upperarm": "upper"}.get(base, "hand")
    return [(f"{name}_{side}", 1.0)]

rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
human = next(o for o in bpy.data.objects if o.name == "Human")
meshes = [o for o in bpy.data.objects if o.type == "MESH" and o is not human and "eyelashes" not in o.name]
for o in [o for o in bpy.data.objects if o.type == "MESH" and o not in meshes]:
    bpy.data.objects.remove(o)

# 1. Duỗi về tư thế gốc của game: chân, tay thẳng đứng chỉ xuống đất; cẳng chân co về đúng độ dài SHIN.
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
    rig.data.bones[f"foot_{s}"].inherit_scale = "NONE"
    for b in (f"thigh_{s}", f"calf_{s}", f"upperarm_{s}", f"lowerarm_{s}", f"hand_{s}"):
        point(b, DOWN)
    calf = rig.data.bones[f"calf_{s}"]
    rig.pose.bones[f"calf_{s}"].scale = (1, SHIN / calf.length, 1)
bpy.context.view_layer.update()
bpy.ops.object.mode_set(mode="OBJECT")

# 2. Nướng tư thế vào lưới (và bỏ phần thân bị quần áo che: các modifier MASK của proxy).
for o in meshes:
    bpy.context.view_layer.objects.active = o
    if o.data.shape_keys:
        o.shape_key_clear()
    for m in list(o.modifiers):
        if m.type in ("ARMATURE", "MASK"):
            bpy.ops.object.modifier_apply(modifier=m.name)
        else:
            o.modifiers.remove(m)

# 3. Bộ xương mới đúng điểm xoay của game.
def joint(name: str) -> tuple[float, float, float]:
    p = rig.matrix_world @ rig.pose.bones[name].head  # Blender (x, y, z) → game (x, z, -y)
    return (p.x, p.z, -p.y)

extra_bones(joint)
arm = bpy.data.armatures.new("soldier")
new_rig = bpy.data.objects.new("soldier", arm)
bpy.context.scene.collection.objects.link(new_rig)
bpy.context.view_layer.objects.active = new_rig
bpy.ops.object.mode_set(mode="EDIT")
for name, (_, (x, y, z)) in PIVOTS.items():
    eb = arm.edit_bones.new(name)
    eb.head = (x, -z, y)
    eb.tail = (x, -z, y + 0.08)  # trục xương hướng lên: xương ở tư thế gốc không xoay
    eb.roll = 0
for name, (parent, _) in PIVOTS.items():
    if parent:
        arm.edit_bones[name].parent = arm.edit_bones[parent]
bpy.ops.object.mode_set(mode="OBJECT")
bpy.data.objects.remove(rig)

# Miệng tay áo MakeHuman rộng gấp đôi cổ tay găng nên nhìn thấy ruột áo: bóp dần về sát găng (elip 2,5 × 4,2 cm).
def close_cuff(v) -> None:
    k = min(1.0, max(0.0, (0.90 - v.co.z) / 0.045))
    if k <= 0:
        return
    cx = 0.190 if v.co.x > 0 else -0.190
    dx, dy = v.co.x - cx, v.co.y + 0.015
    r = ((dx / 0.025) ** 2 + (dy / 0.042) ** 2) ** 0.5
    if r > 1:
        s = 1 - k * k * (3 - 2 * k) * (1 - 1 / r)
        v.co.x, v.co.y = cx + dx * s, -0.015 + dy * s

# 4. Gộp trọng số: mỗi đỉnh cộng trọng số các xương MakeHuman thuộc cùng một xương game.
for o in meshes:
    sums: dict[int, dict[str, float]] = {}
    names = {g.index: g.name for g in o.vertex_groups}
    for v in o.data.vertices:
        acc: dict[str, float] = {}
        for g in v.groups:
            if g.weight <= 0:
                continue
            for t, share in targets(names[g.group], (o.matrix_world @ v.co).z):
                if share > 0:
                    acc[t] = acc.get(t, 0) + g.weight * share
        if "casualsuit" in o.name and sum(w for t, w in acc.items() if t.split("_")[0] in ("fore", "twist", "hand")) > 0.5 * sum(acc.values()):
            close_cuff(v)
        sums[v.index] = dict(sorted(acc.items(), key=lambda kv: -kv[1])[:4])  # tối đa 4 xương mỗi đỉnh
    o.vertex_groups.clear()
    groups = {n: o.vertex_groups.new(name=n) for n in PIVOTS}
    lost = 0
    for vi, acc in sums.items():
        tot = sum(acc.values())
        if tot <= 0:
            lost += 1
            continue
        for n, w in acc.items():
            groups[n].add([vi], w / tot, "REPLACE")
    if lost:
        print(f"{o.name}: {lost} đỉnh không có trọng số")
    o.parent = new_rig
    o.matrix_parent_inverse.identity()
    mod = o.modifiers.new("Armature", "ARMATURE")
    mod.object = new_rig

# 5. Gộp thành một lưới (mỗi vật liệu một phần), thu nhỏ vân, xuất GLB.
bpy.ops.object.select_all(action="DESELECT")
for o in meshes:
    o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
bpy.ops.object.join()
body = bpy.context.view_layer.objects.active
body.name = "soldier_body"
for img in bpy.data.images:
    if img.size[0] > TEX:
        img.scale(TEX, max(1, int(img.size[1] * TEX / img.size[0])))
tris = sum(len(p.vertices) - 2 for p in body.data.polygons)
print("materials:", [m.name for m in body.data.materials], "tris:", tris)
bpy.ops.object.select_all(action="SELECT")
bpy.ops.export_scene.gltf(filepath=out, export_format="GLB", use_selection=True, export_skins=True, export_animations=False,
                          export_morph=False, export_yup=True, export_image_format="AUTO", export_apply=False)
print("saved", out)

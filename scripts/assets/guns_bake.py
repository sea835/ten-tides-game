# Thêm chi tiết + bộ phận tách rời cho GLB súng, mở UV và nướng ảnh màu / normal / mặt nạ (R kim loại, G AO, A độ bóng, kiểu URP Lit).
# Gọi qua guns.sh: blender -b ... -P guns_bake.py -- <id> <nguồn.glb> <Assets>
# Toạ độ Blender: nòng -Y, lên +Z, bên phải súng -X (mét).
import bpy, bmesh, sys, math, time, zlib, struct, json, os
import numpy as np
from mathutils import Vector

GID, SRC, ASSETS = sys.argv[sys.argv.index("--") + 1:]
SIZE = 2048
T0 = time.time()
bpy.ops.wm.read_factory_settings(use_empty=True)
if SRC != "-":  # "-": súng dựng từ đầu (guns_new.py)
    bpy.ops.import_scene.gltf(filepath=SRC)
scene = bpy.context.scene
for o in list(scene.objects):
    if o.type != "MESH":
        bpy.data.objects.remove(o)
objs = {o.name: o for o in scene.objects}


def game_mat(key):
    name = "gear:" + key
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        b = m.node_tree.nodes["Principled BSDF"]
        b.inputs["Base Color"].default_value = (0.8, 0.8, 0.8, 1)
    m.use_backface_culling = False
    return m


def new_object(name, bm, mat):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(mat)
    o = bpy.data.objects.new(name, me)
    scene.collection.objects.link(o)
    return o


def join(target, parts):
    """Gộp các mảnh vào đối tượng `target` (tạo đối tượng tên đó nếu chưa có), giữ gốc toạ độ của target."""
    if target not in objs:
        objs[target] = parts[0]
        parts[0].name = target
        parts = parts[1:]
    if not parts:
        return
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    objs[target].select_set(True)
    bpy.context.view_layer.objects.active = objs[target]
    bpy.ops.object.join()


def box(lo, hi, key, bevel=0.0008):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    lo, hi = Vector(lo), Vector(hi)
    bmesh.ops.scale(bm, vec=hi - lo, verts=bm.verts)
    bmesh.ops.translate(bm, vec=(lo + hi) / 2, verts=bm.verts)
    if bevel:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect="EDGES", profile=0.5)
    return new_object("part", bm, game_mat(key))


def cyl(center, axis, radius, length, key, seg=12):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=radius, radius2=radius, depth=length)
    rot = Vector((0, 0, 1)).rotation_difference(Vector(axis)).to_matrix()
    bmesh.ops.rotate(bm, matrix=rot, verts=bm.verts)
    bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    bmesh.ops.bevel(bm, geom=[e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > 1], offset=0.0005,
                    segments=1, affect="EDGES", profile=0.5)
    return new_object("part", bm, game_mat(key))


def surface(y, z, side, obj="body"):
    """Toạ độ x của mặt ngoài tại (y, z), bên `side` (-1 phải, +1 trái)."""
    bpy.context.view_layer.update()
    o = objs[obj]
    inv = o.matrix_world.inverted()
    hit, loc, _, _ = o.ray_cast(inv @ Vector((side * 0.3, y, z)), (inv.to_3x3() @ Vector((-side, 0, 0))).normalized())
    if not hit:
        raise SystemExit(f"{GID}: không có mặt tại y={y} z={z} bên {side} ({obj})")
    return (o.matrix_world @ loc).x


def pin(y, z, r=0.0038, key="steel", sides=(-1, 1), obj="body", slot=True):
    """Chốt / ốc nhô 1,2 mm trên mặt bên, có rãnh tua-vít."""
    parts = []
    for s in sides:
        x = surface(y, z, s, obj)
        parts.append(cyl((x, y, z), (1, 0, 0), r, 0.0024, key))
        if slot:
            parts.append(box((x + s * 0.0008, y - r * 0.75, z - 0.0005), (x + s * 0.0016, y + r * 0.75, z + 0.0005), "metal", 0))
    join(obj, parts)


def plate(y0, y1, z0, z1, side, key, thick=0.0016, obj="body", into=None, out=0.0012):
    """Tấm mỏng nằm trên mặt bên (cần gạt, lẫy, nắp)."""
    x = surface((y0 + y1) / 2, (z0 + z1) / 2, side, obj) + side * out
    a, b = sorted((x, x - side * thick))
    join(into or obj, [box((a, y0, z0), (b, y1, z1), key)])


GROOVES = []  # (lo, hi, sâu) đường ghép / khe, nướng vào normal + AO
REGIONS = []  # (lo, hi, loại vật liệu) đổi loại bề mặt theo vùng (đai sắt trên gỗ, đế cao su...)
FLUTE = None  # (y0, y1, trục z) rãnh dọc nòng
PAD_OBJECTS = set()


def groove(y0, y1, z0, z1, depth=0.0008, x0=-1.0, x1=1.0):
    GROOVES.append(((x0, y0, z0), (x1, y1, z1), depth))


# ------------------------------------------------------------------ từng khẩu
def build_m416():
    for y, z in ((-0.016, 0.070), (-0.188, 0.066), (-0.047, 0.062), (-0.075, 0.064)):
        pin(y, z, 0.004 if y in (-0.016, -0.188) else 0.0026)
    # Khoá nòng lộ trong cửa thoát vỏ + nút thả băng, cần chọn chế độ bắn.
    plate(-0.178, -0.110, 0.1135, 0.1290, -1, "steel", obj="body", into="action", out=0.0014)
    for i, y in enumerate((-0.170, -0.163, -0.156)):
        x = surface(y, 0.121, -1, "action")
        join("action", [box((x - 0.0008, y - 0.0016, 0.115), (x + 0.001, y + 0.0016, 0.127), "steel", 0.0004)])
    pin(-0.128, 0.068, 0.0055, "metal", (-1,), slot=False)
    pin(-0.014, 0.077, 0.0042, "metal", (1,))
    plate(-0.012, 0.012, 0.0735, 0.0805, 1, "metal", out=0.0026)
    for y in (-0.262, -0.440):
        pin(y, 0.1425, 0.003)
    groove(-0.20, 0.02, 0.0915, 0.0927)        # ghép thân trên / dưới
    groove(-0.205, -0.203, 0.02, 0.15)         # ghép ốp tay
    groove(-0.112, -0.1105, 0.02, 0.09)        # viền cổ băng
    for y in (0.185, 0.215, 0.245):
        groove(y, y + 0.004, 0.090, 0.124, 0.0012)
    REGIONS.append(((-1, 0.318, -1), (1, 1, 1), "rubber"))


def build_ump45():
    for y, z in ((-0.092, 0.058), (-0.158, 0.056), (-0.190, 0.112), (-0.297, 0.112)):
        pin(y, z, 0.0036)
    pin(0.030, 0.088, 0.0036, sides=(-1,))     # bên trái chỗ này đã rộng nhất: thêm chốt là quá hộp bao
    # Khoá nòng trong cửa thoát vỏ (phải) + tay kéo khoá gập (trái, phía trước).
    plate(-0.158, -0.108, 0.0835, 0.1005, -1, "steel", into="action", out=0.0012)
    for y in (-0.150, -0.143):
        x = surface(y, 0.092, -1, "action")
        join("action", [box((x - 0.0008, y - 0.0015, 0.086), (x + 0.001, y + 0.0015, 0.098), "steel", 0.0004)])
    plate(-0.246, -0.214, 0.110, 0.118, 1, "metal", thick=0.003, into="action", out=0.0010)
    plate(-0.246, -0.238, 0.108, 0.122, 1, "steel", thick=0.003, into="action", out=0.0012)
    groove(-0.255, -0.180, 0.1145, 0.1155, 0.0012, 0.0, 1.0)   # rãnh chạy của tay kéo
    pin(-0.008, 0.062, 0.0045, "metal")
    for s in (-1, 1):
        plate(-0.010, 0.016, 0.0595, 0.0645, s, "metal", out=0.0014)
    pin(-0.128, 0.046, 0.004, "metal", (1,), slot=False)
    for i in range(16):                        # rãnh ray trên nóc
        y = -0.008 - i * 0.010
        groove(y - 0.0046, y, 0.1475, 0.20, 0.0022)
    groove(-0.30, 0.04, 0.1262, 0.1274)        # ghép nắp thân
    groove(-0.040, -0.0386, 0.0, 0.13)         # khớp gập báng
    groove(-0.178, -0.1766, 0.076, 0.127)
    for i in range(7):                         # vân chống trượt tay cầm
        z = 0.030 - i * 0.008
        groove(-0.06, 0.05, z - 0.0022, z, 0.0007)
    for z in (-0.035, -0.065, -0.095):         # gân băng đạn
        groove(-0.215, -0.125, z - 0.003, z, 0.0009)
    groove(-0.215, -0.125, -0.1185, -0.117)    # đáy băng tháo được
    REGIONS.append(((-1, 0.246, -1), (1, 1, 1), "rubber"))


def build_sks():
    for y, z in ((0.000, 0.078), (-0.050, 0.074), (-0.150, 0.082), (0.020, 0.082)):
        pin(y, z, 0.0032)
    pin(-0.310, 0.094, 0.0036, sides=(-1, 1))
    pin(0.150, 0.046, 0.006, "metal", (1,))
    # Khuyên đeo dây.
    for y, z in ((0.185, 0.006), (-0.262, 0.066)):
        join("metal", [box((-0.005, y - 0.004, z - 0.009), (-0.003, y + 0.004, z + 0.012), "metal"),
                       box((0.003, y - 0.004, z - 0.009), (0.005, y + 0.004, z + 0.012), "metal"),
                       cyl((0, y, z - 0.008), (1, 0, 0), 0.0022, 0.012, "steel", 8)])
    for z in (0.028, 0.040, 0.052):
        groove(-0.128, -0.072, z, z + 0.0028, 0.001)      # gân băng đạn
    groove(-0.40, -0.165, 0.0985, 0.1000)                  # ghép ốp tay trên / dưới
    REGIONS.append(((-1, -0.420, 0.0), (1, -0.397, 0.2), "metal"))   # đầu bịt ốp
    REGIONS.append(((-1, -0.270, 0.0), (1, -0.254, 0.2), "metal"))   # đai súng
    REGIONS.append(((-1, 0.2525, -1), (1, 1, 1), "metal"))           # đế báng
    groove(-0.3975, -0.396, 0.0, 0.2)
    groove(0.2505, 0.252, -0.1, 0.1)


def build_awm():
    global FLUTE
    for y, z, r in ((0.150, 0.040, 0.0055), (0.215, 0.040, 0.0055), (-0.012, 0.070, 0.0045), (-0.150, 0.066, 0.0055),
                    (-0.305, 0.064, 0.0045), (-0.425, 0.064, 0.0045)):
        pin(y, z, r, "steel", obj="stock", slot=True)
    # Ống ngắm khối hộp cũ (tấm + gờ trên hộp khoá): xoá, optic_awm dựng ống tròn.
    bm = bmesh.new()
    bm.from_mesh(objs["body"].data)
    seen, old = set(), []
    for v in bm.verts:
        if v in seen:
            continue
        stack, comp = [v], [v]
        seen.add(v)
        while stack:
            for e in stack.pop().link_edges:
                for b in e.verts:
                    if b not in seen:
                        seen.add(b)
                        stack.append(b)
                        comp.append(b)
        if all(c.co.z > 0.1135 and -0.25 < c.co.y < -0.06 for c in comp):
            old += comp
    if not old:
        raise SystemExit("awm: không thấy khối ống ngắm cũ")
    bmesh.ops.delete(bm, geom=old, context="VERTS")
    bm.to_mesh(objs["body"].data)
    bm.free()
    groove(-0.355, -0.195, 0.0685, 0.0705, 0.0014)        # khe ốp thân
    groove(0.050, 0.225, 0.0135, 0.0150)                   # ghép hai nửa ốp báng
    groove(0.095, 0.097, -0.03, 0.11)
    for i in range(3):                                     # khe loa hãm nảy
        y = -0.772 + i * 0.014
        groove(y, y + 0.007, 0.090, 0.110, 0.004)
    groove(-0.722, -0.7205, 0.0, 0.2)
    FLUTE = (-0.68, -0.34, 0.100)
    PAD_OBJECTS.add("pad")


def build_p92():
    # Đế băng đạn đang đúc trong "body": tách thành "mag", thêm thân băng giấu trong tay cầm (chỉ lộ khi thay đạn).
    body = objs["body"]
    bm = bmesh.new()
    bm.from_mesh(body.data)
    mw = body.matrix_world
    seen, floor = set(), []
    for v in bm.verts:
        if v in seen:
            continue
        stack, comp = [v], []
        seen.add(v)
        while stack:
            a = stack.pop()
            comp.append(a)
            for e in a.link_edges:
                b = e.other_vert(a)
                if b not in seen:
                    seen.add(b)
                    stack.append(b)
        if max((mw @ c.co).z for c in comp) < -0.030:
            floor += comp
    if not floor:
        raise SystemExit("p92: không thấy đế băng đạn")
    ids = {f.index for v in floor for f in v.link_faces}
    bm.free()
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = body
    body.select_set(True)
    for p in body.data.polygons:
        p.select = p.index in ids
    for e in body.data.edges:
        e.select = False
    for v in body.data.vertices:
        v.select = False
    bpy.context.tool_settings.mesh_select_mode = (False, False, True)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.separate(type="SELECTED")
    bpy.ops.object.mode_set(mode="OBJECT")
    mag = [o for o in scene.objects if o.type == "MESH" and o not in objs.values()][0]
    mag.name = "mag"
    objs["mag"] = mag
    # Gốc toạ độ ở gốc súng (như băng của các khẩu khác: hoạt ảnh và băng nối dài bám vào đó).
    mag.data.transform(mag.matrix_world)
    mag.matrix_world.identity()
    # Thân băng xiên theo tay cầm.
    bm = bmesh.new()
    vs = []
    for z, y0, y1 in ((-0.0345, -0.009, 0.022), (0.052, -0.030, 0.001)):
        vs.append([bm.verts.new((x, y, z)) for x, y in ((-0.0062, y0), (0.0062, y0), (0.0062, y1), (-0.0062, y1))])
    lo, hi = vs
    bm.faces.new(lo[::-1])
    bm.faces.new(hi)
    for i in range(4):
        bm.faces.new((lo[i], lo[(i + 1) % 4], hi[(i + 1) % 4], hi[i]))
    uv = bm.loops.layers.uv.new("UVMap")
    src = mag.data.uv_layers[0].data
    u = sum((d.uv.x for d in src), 0.0) / len(src)
    v = sum((d.uv.y for d in src), 0.0) / len(src)
    for f in bm.faces:
        for i, l in enumerate(f.loops):
            l[uv].uv = (u + (i % 2) * 0.02, v + (i // 2) * 0.02)  # mẫu vùng thép của đế băng trên atlas cũ
    part = new_object("part", bm, mag.data.materials[0])
    part.data.uv_layers[0].name = mag.data.uv_layers[0].name
    join("mag", [part])


# Điểm neo (y, z) Unity của khẩu dựng từ đầu / đổi đường ngắm; ghi vào manifest.json.
ANCHORS = {
    "m249": {"muzzle": (0.09, 0.66), "sight": (0.155, 0.52), "rail": (0.128, 0.075)},
    "dp28": {"muzzle": (0.09, 0.85), "sight": (0.168, 0.755), "rail": (0.128, 0.25)},
    "kar98k": {"muzzle": (0.09, 0.70), "sight": (0.142, 0.665), "rail": (0.108, 0.06)},
    "s686": {"muzzle": (0.092, 0.73), "sight": (0.127, 0.718), "rail": (0.113, 0.09)},
    "s1897": {"muzzle": (0.10, 0.60), "sight": (0.132, 0.592), "rail": (0.115, 0.04)},
    "m416": {"sight": (0.188, 0.12)},
    "ump45": {"sight": (0.195, 0.10)},
    "sks": {"sight": (0.146, 0.536)},
    "scar": {"muzzle": (0.10, 0.51), "sight": (0.208, 0.04), "rail": (0.166, 0.165)},
    "awm": {"sight": (0.16, 0.161), "rail": (0.126, 0.161)},
    "rpg7": {"muzzle": (0.095, 0.30), "sight": (0.158, 0.265), "rail": (0.119, 0.05), "backblast": (0.095, -0.65)},
    "igla": {"muzzle": (0.11, 0.60), "sight": (0.185, 0.42), "rail": (0.147, 0.05), "backblast": (0.11, -0.95)},
    "tow": {"muzzle": (0.135, 0.67), "sight": (0.238, 0.55), "rail": (0.20, 0.05), "backblast": (0.135, -0.50)},
}


def write_manifest():
    path = f"{ASSETS}/Models/Guns/manifest.json"
    with open(path) as f:
        data = json.load(f)
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ v.co for o in objs.values() for v in o.data.vertices]
    lo = [min(p[i] for p in pts) for i in range(3)]
    hi = [max(p[i] for p in pts) for i in range(3)]
    name = "gun_" + GID
    m = data["models"].setdefault(name, {"file": f"models/{name}.glb", "anchors": {}})
    m["bytes"] = os.path.getsize(f"{ASSETS}/Models/Guns/{name}.glb")
    m["triangles"] = sum(len(p.vertices) - 2 for o in objs.values() for p in o.data.polygons)
    # Manifest ở toạ độ glTF: (x_blender, z_blender, -y_blender).
    m["bounds"] = [[round(lo[0], 3), round(lo[2], 3), round(-hi[1], 3)], [round(hi[0], 3), round(hi[2], 3), round(-lo[1], 3)]]
    for key, (y, z) in ANCHORS.get(GID, {}).items():
        m["anchors"][key] = [0, y, z]
    with open(path, "w", newline="\n") as f:
        json.dump(data, f, indent=1, ensure_ascii=False)
        f.write("\n")


def add_dot():
    """Chấm đỏ của kính mặc định: quad riêng, không nướng; game gán vật liệu chấm đỏ theo tên node "dot"."""
    y, z = ANCHORS[GID]["sight"]
    bm = bmesh.new()
    vs = [bm.verts.new((x, -(z - 0.002), y + dy)) for x, dy in ((0.0024, -0.0024), (-0.0024, -0.0024), (-0.0024, 0.0024), (0.0024, 0.0024))]
    f = bm.faces.new(vs)
    bm.normal_update()
    if f.normal.y < 0:  # mặt phải quay về mắt (+Y Blender)
        f.normal_flip()
    uv = bm.loops.layers.uv.new("UVMap")
    for l, c in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
        l[uv].uv = c
    mat = bpy.data.materials.new("reflex_dot")
    mat.use_nodes = True
    b = mat.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (1, 0.05, 0.03, 1)
    b.inputs["Emission Color"].default_value = (1, 0.05, 0.03, 1)
    b.inputs["Emission Strength"].default_value = 1.0
    objs["dot"] = new_object("dot", bm, mat)


def export():
    bpy.ops.export_scene.gltf(filepath=f"{ASSETS}/Models/Guns/gun_{GID}.glb", export_format="GLB", export_yup=True,
                              export_tangents=True, export_normals=True, export_texcoords=True, export_animations=False,
                              export_cameras=False, export_lights=False, export_vertex_color="NONE")
    tris = sum(len(p.vertices) - 2 for o in objs.values() for p in o.data.polygons)
    print("OUT", GID, "tris", tris, "nodes", sorted(objs))
    write_manifest()


if GID == "p92":
    build_p92()
    export()
    sys.exit(0)

# Hàn đỉnh trùng (GLB tách đỉnh ở cạnh cứng) rồi làm mịn theo góc, để UV thành mảng lớn và bake không hở đường.
for o in objs.values():
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.00005)
    if GID == "awm":  # nòng / thân của mẫu này có mặt lộn ngược: AO coi là kẽ kín, bám bụi loang cả khẩu
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(o.data)
    bm.free()
    while o.data.color_attributes:
        o.data.color_attributes.remove(o.data.color_attributes[0])
exec(compile(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "guns_new.py")).read(), "guns_new.py", "exec"), globals())
BUILD = {"m416": build_m416, "ump45": build_ump45, "sks": build_sks, "awm": build_awm, "scar": build_scar,
         "m249": build_m249, "dp28": build_dp28, "kar98k": build_kar98k, "s686": build_s686, "s1897": build_s1897,
         "rpg7": build_rpg7, "igla": build_igla, "tow": build_tow}
BUILD[GID]()
if "optic_" + GID in globals():
    globals()["optic_" + GID]()
for node, parts in PARTS.items():
    join(node, parts)
bpy.ops.object.select_all(action="DESELECT")
for o in objs.values():
    o.select_set(True)
bpy.context.view_layer.objects.active = objs["body"]
if "custom_normal" in objs["body"].data.attributes:
    for o in objs.values():
        if "custom_normal" in o.data.attributes:
            o.data.attributes.remove(o.data.attributes["custom_normal"])
bpy.ops.object.shade_smooth_by_angle(angle=math.radians(38))

# ------------------------------------------------------------------ UV chung một atlas
for o in objs.values():
    while o.data.uv_layers:
        o.data.uv_layers.remove(o.data.uv_layers[0])
    o.data.uv_layers.new(name="UVMap")
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.0, area_weight=0.0)
bpy.ops.uv.select_all(action="SELECT")
bpy.ops.uv.average_islands_scale()
bpy.ops.uv.pack_islands(rotate=True, margin_method="FRACTION", margin=0.0022, shape_method="AABB")
bpy.ops.object.mode_set(mode="OBJECT")


# ------------------------------------------------------------------ vật liệu nướng
def lin(c):
    return tuple((v / 255 / 12.92) if v / 255 <= 0.04045 else (((v / 255) + 0.055) / 1.055) ** 2.4 for v in c)


#        màu nền, biến thiên, kim loại, bóng | màu mòn, kim loại mòn, bóng mòn, lượng mòn | hạt (tần số, cao m), xước
KINDS = {
    "metal": dict(base=(50, 52, 56), var=(38, 40, 45), m=0.75, s=0.46, wear=(152, 150, 145), wm=0.95, ws=0.66, w=0.9, grain=(1600, 0.000035), scratch=0.55),
    "steel": dict(base=(128, 129, 133), var=(84, 84, 86), m=1.0, s=0.64, wear=(196, 196, 192), wm=1.0, ws=0.76, w=0.8, grain=(900, 0.00002), scratch=0.7),
    "poly": dict(base=(43, 44, 46), var=(33, 34, 37), m=0.0, s=0.30, wear=(86, 86, 86), wm=0.0, ws=0.46, w=0.6, grain=(1100, 0.00011), scratch=0.18),
    "olive": dict(base=(92, 98, 66), var=(72, 80, 54), m=0.0, s=0.30, wear=(34, 36, 34), wm=0.0, ws=0.40, w=0.85, grain=(1000, 0.00010), scratch=0.22),
    "rubber": dict(base=(27, 27, 28), var=(20, 20, 21), m=0.0, s=0.14, wear=(52, 50, 48), wm=0.0, ws=0.24, w=0.5, grain=(700, 0.0002), scratch=0.1),
    "tan": dict(base=(150, 128, 92), var=(128, 108, 78), m=0.15, s=0.34, wear=(70, 66, 60), wm=0.8, ws=0.5, w=0.75, grain=(1200, 0.00006), scratch=0.25),
    "brass": dict(base=(186, 146, 70), var=(150, 112, 50), m=1.0, s=0.62, wear=(226, 196, 120), wm=1.0, ws=0.75, w=0.8, grain=(900, 0.00002), scratch=0.4),
    "wood": dict(base=(124, 68, 31), var=(84, 40, 18), m=0.0, s=0.55, wear=(180, 128, 78), wm=0.0, ws=0.30, w=0.75, grain=(2200, 0.00002), scratch=0.25),
}
# Gỗ sẫm ít bão hoà (mốc: vân gỗ AKM, trung bình ~(79, 46, 35)); "pore"/"blotch" thay màu lỗ vân và mảng đỏ của "wood".
KINDS["darkwood"] = dict(KINDS["wood"], base=(88, 50, 33), var=(58, 32, 22), wear=(126, 94, 70), s=0.45, pore=(32, 19, 13), blotch=(70, 37, 24))
DUST = (112, 96, 74)


class Graph:
    def __init__(self, nt):
        self.nt = nt

    def node(self, kind, **props):
        n = self.nt.nodes.new(kind)
        for k, v in props.items():
            setattr(n, k, v)
        return n

    def put(self, socket, v):
        if isinstance(v, bpy.types.NodeSocket):
            self.nt.links.new(v, socket)
        else:
            socket.default_value = v

    def math(self, op, a, b=0.0, clamp=False):
        n = self.node("ShaderNodeMath", operation=op, use_clamp=clamp)
        self.put(n.inputs[0], a)
        self.put(n.inputs[1], b)
        return n.outputs[0]

    def vmath(self, op, a, b):
        n = self.node("ShaderNodeVectorMath", operation=op)
        self.put(n.inputs[0], a)
        self.put(n.inputs[1], b)
        return n.outputs["Value" if op == "DOT_PRODUCT" else "Vector"]

    def step(self, v, a, b):
        """smoothstep: 0 khi v <= a, 1 khi v >= b (a > b thì ngược lại)."""
        n = self.node("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP", clamp=True)
        self.put(n.inputs["Value"], v)
        n.inputs["From Min"].default_value = a
        n.inputs["From Max"].default_value = b
        return n.outputs["Result"]

    def noise(self, vec, scale, detail=3.0, stretch=(1, 1, 1)):
        n = self.node("ShaderNodeTexNoise", noise_dimensions="3D")
        self.put(n.inputs["Vector"], self.vmath("MULTIPLY", vec, stretch))
        n.inputs["Scale"].default_value = scale
        n.inputs["Detail"].default_value = detail
        return n.outputs["Fac"]

    def mix(self, a, b, f):
        n = self.node("ShaderNodeMix", data_type="RGBA")
        self.put(n.inputs[0], f)
        self.put(n.inputs[6], a if isinstance(a, bpy.types.NodeSocket) else (*a, 1))
        self.put(n.inputs[7], b if isinstance(b, bpy.types.NodeSocket) else (*b, 1))
        return n.outputs[2]

    def lerp(self, a, b, f):
        return self.math("ADD", a, self.math("MULTIPLY", self.math("SUBTRACT", b, a), f))

    def inside(self, xyz, lo, hi, soft=0.0007):
        m = 1.0
        for i in range(3):
            if lo[i] > -0.9:
                m = self.math("MULTIPLY", m, self.step(xyz[i], lo[i] - soft, lo[i] + soft))
            if hi[i] < 0.9:
                m = self.math("MULTIPLY", m, self.step(xyz[i], hi[i] + soft, hi[i] - soft))
        return m


def bake_material(kind):
    """Một vật liệu cho loại gốc `kind`; vùng REGIONS đổi tham số sang loại khác ngay trong đồ thị."""
    m = bpy.data.materials.new("bake_" + kind)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    g = Graph(nt)
    geo = g.node("ShaderNodeNewGeometry")
    pos, nrm = geo.outputs["Position"], geo.outputs["Normal"]
    sep = g.node("ShaderNodeSeparateXYZ")
    nt.links.new(pos, sep.inputs[0])
    xyz = sep.outputs

    bevel = g.node("ShaderNodeBevel", samples=8)
    bevel.inputs["Radius"].default_value = 0.0016
    ao = g.node("ShaderNodeAmbientOcclusion", samples=16, only_local=False)
    ao.inputs["Distance"].default_value = 0.022
    aos = g.node("ShaderNodeAmbientOcclusion", samples=16)
    aos.inputs["Distance"].default_value = 0.004
    edge = g.step(g.math("SUBTRACT", 1.0, g.vmath("DOT_PRODUCT", bevel.outputs[0], nrm)), 0.012, 0.11)
    open_ = g.step(aos.outputs["AO"], 0.55, 0.85)
    breakup = g.step(g.noise(pos, 90, 6), 0.40, 0.62)
    edge = g.math("MULTIPLY", g.math("MULTIPLY", edge, open_), g.math("ADD", 0.25, g.math("MULTIPLY", breakup, 0.75)))
    blotch = g.noise(pos, 26, 5)
    grime = g.noise(pos, 60, 6)
    crevice = g.math("MULTIPLY", g.step(ao.outputs["AO"], 0.80, 0.30), g.step(grime, 0.35, 0.65))

    def surface_of(k):
        p = KINDS[k]
        wear = g.math("MULTIPLY", edge, p["w"])
        if k.endswith("wood"):
            warp = g.noise(pos, 14, 2)
            v = g.node("ShaderNodeCombineXYZ")
            g.put(v.inputs[0], g.math("ADD", xyz[0], g.math("MULTIPLY", warp, 0.011)))
            g.put(v.inputs[1], g.math("MULTIPLY", xyz[1], 0.055))
            g.put(v.inputs[2], g.math("ADD", xyz[2], g.math("MULTIPLY", warp, 0.016)))
            rings = g.step(g.noise(v.outputs[0], 190, 4), 0.40, 0.62)
            pores = g.step(g.noise(v.outputs[0], 900, 2), 0.56, 0.68)
            col = g.mix(lin(p["base"]), lin(p["var"]), rings)
            col = g.mix(col, lin(p.get("pore", (46, 20, 9))), g.math("MULTIPLY", pores, 0.7))
            col = g.mix(col, lin(p.get("blotch", (96, 40, 16))), g.math("MULTIPLY", g.step(blotch, 0.48, 0.66), 0.55))
            height = g.math("MULTIPLY", pores, -0.00006)
        else:
            col = g.mix(lin(p["base"]), lin(p["var"]), g.step(blotch, 0.40, 0.62))
            fine = g.noise(pos, p["grain"][0], 1)
            col = g.mix(col, lin(p["wear"]), g.math("MULTIPLY", g.step(fine, 0.62, 0.78), 0.06))
            height = g.math("MULTIPLY", fine, p["grain"][1])
        # Xước mảnh chạy xiên, thưa theo mảng.
        sc = g.noise(pos, 1.0, 2, (700, 45, 1100))
        sc = g.math("MULTIPLY", g.step(sc, 0.66, 0.72), g.step(g.noise(pos, 34, 3), 0.48, 0.64))
        sc = g.math("MULTIPLY", sc, p["scratch"])
        col = g.mix(col, lin(p["wear"]), g.math("ADD", wear, g.math("MULTIPLY", sc, 0.7), clamp=True))
        metal = g.lerp(p["m"], p["wm"], wear)
        smooth = g.math("ADD", p["s"], g.math("MULTIPLY", g.math("SUBTRACT", grime, 0.5), 0.34))
        smooth = g.lerp(smooth, p["ws"], g.math("ADD", wear, sc, clamp=True))
        height = g.math("SUBTRACT", height, g.math("MULTIPLY", sc, 0.00003))
        return col, metal, smooth, height

    col, metal, smooth, height = surface_of(kind)
    for lo, hi, other in REGIONS:
        f = g.inside(xyz, lo, hi)
        c2, m2, s2, h2 = surface_of(other)
        col, metal, smooth, height = g.mix(col, c2, f), g.lerp(metal, m2, f), g.lerp(smooth, s2, f), g.lerp(height, h2, f)

    cut = 0.0
    for lo, hi, depth in GROOVES:
        f = g.inside(xyz, lo, hi)
        height = g.math("SUBTRACT", height, g.math("MULTIPLY", f, depth))
        cut = g.math("MAXIMUM", cut, f)
    if FLUTE:
        y0, y1, z = FLUTE
        dz = g.math("SUBTRACT", xyz[2], z)
        r = g.math("SQRT", g.math("ADD", g.math("POWER", xyz[0], 2), g.math("POWER", dz, 2)))
        ang = g.math("ARCTAN2", dz, xyz[0])
        f = g.step(g.math("SINE", g.math("MULTIPLY", ang, 6)), 0.25, 0.75)
        f = g.math("MULTIPLY", f, g.math("MULTIPLY", g.step(r, 0.020, 0.016), g.inside(xyz, (-1, y0, -1), (1, y1, 1), 0.006)))
        height = g.math("SUBTRACT", height, g.math("MULTIPLY", f, 0.0016))
        cut = g.math("MAXIMUM", cut, f)

    # Bụi đất: đọng kẽ, và loang nhẹ ở phần thấp.
    dust = g.math("ADD", g.math("MULTIPLY", g.math("MAXIMUM", crevice, g.math("MULTIPLY", cut, 0.5)), 0.6),
                  g.math("MULTIPLY", g.step(g.noise(pos, 11, 7), 0.54, 0.74), 0.13), clamp=True)
    col = g.mix(col, lin(DUST), dust)
    col = g.mix(col, (0, 0, 0), g.math("MULTIPLY", cut, 0.45))
    metal = g.lerp(metal, 0.0, dust)
    smooth = g.math("ADD", g.lerp(smooth, 0.12, dust), 0.0, clamp=True)
    occl = g.math("MULTIPLY", g.math("ADD", 0.25, g.math("MULTIPLY", ao.outputs["AO"], 0.75)),
                  g.math("SUBTRACT", 1.0, g.math("MULTIPLY", cut, 0.5)), clamp=True)

    bump = g.node("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 1.0
    bump.inputs["Distance"].default_value = 1.0
    g.put(bump.inputs["Height"], height)
    g.put(bump.inputs["Normal"], bevel.outputs[0])
    bsdf = g.node("ShaderNodeBsdfDiffuse")
    g.put(bsdf.inputs["Normal"], bump.outputs[0])
    em = g.node("ShaderNodeEmission")
    out = g.node("ShaderNodeOutputMaterial")
    pack = g.node("ShaderNodeCombineColor")
    g.put(pack.inputs[0], metal)
    g.put(pack.inputs[1], occl)
    g.put(pack.inputs[2], smooth)
    tex = g.node("ShaderNodeTexImage")
    nt.nodes.active = tex
    return m, dict(nt=nt, col=col, mask=pack.outputs[0], em=em, bsdf=bsdf, out=out, tex=tex)


if os.environ.get("GUNS_DRY"):  # xem thử hình: xuất GLB vào GUNS_DRY, không nướng, không đụng manifest
    bpy.ops.export_scene.gltf(filepath=f"{os.environ['GUNS_DRY']}/gun_{GID}.glb", export_format="GLB", export_yup=True)
    print("DRY", GID, sum(len(p.vertices) - 2 for o in objs.values() for p in o.data.polygons), sorted(objs))
    sys.exit(0)

baked, original = {}, {}
for o in objs.values():
    original[o.name] = [s.material for s in o.material_slots]
    for s in o.material_slots:
        kind = "rubber" if o.name in PAD_OBJECTS else s.material.name[5:].split(".")[0]
        if kind not in baked:
            baked[kind] = bake_material(kind)
        s.material = baked[kind][0]

scene.render.engine = "CYCLES"
scene.cycles.samples = 24
scene.cycles.seed = 7
scene.cycles.device = "CPU"  # GPU Metal biên dịch kernel bake rất lâu; CPU cũng cho kết quả ổn định
scene.render.bake.margin = 6
scene.render.bake.use_clear = False


def image(name, fill, data):
    im = bpy.data.images.new(name, SIZE, SIZE, alpha=True)
    if data:
        im.colorspace_settings.name = "Non-Color"
    im.pixels.foreach_set(np.tile(np.array(fill, np.float32), SIZE * SIZE))
    return im


def run(channel, im):
    for _, d in baked.values():
        nt = d["nt"]
        d["tex"].image = im
        nt.nodes.active = d["tex"]
        if channel == "NORMAL":
            nt.links.new(d["bsdf"].outputs[0], d["out"].inputs[0])
        else:
            nt.links.new(d[channel], d["em"].inputs[0])
            nt.links.new(d["em"].outputs[0], d["out"].inputs[0])
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs.values():
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs["body"]
    bpy.ops.object.bake(type="NORMAL" if channel == "NORMAL" else "EMIT", margin=6, use_clear=False)
    print("BAKED", channel, int(time.time() - T0), "s", flush=True)
    a = np.empty(SIZE * SIZE * 4, np.float32)
    im.pixels.foreach_get(a)
    return (np.clip(a.reshape(SIZE, SIZE, 4)[::-1], 0, 1) * 255 + 0.5).astype(np.uint8)


def png(path, a):
    h, w, c = a.shape
    raw = a.astype(np.int16)
    raw[1:] -= a[:-1].astype(np.int16)  # lọc "Up" cho tệp nhỏ
    rows = np.empty((h, w * c + 1), np.uint8)
    rows[:, 0] = 2
    rows[:, 1:] = (raw & 255).astype(np.uint8).reshape(h, -1)
    def chunk(t, d):
        return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2 if c == 3 else 6, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(rows.tobytes(), 9)) + chunk(b"IEND", b""))


tex_dir = f"{ASSETS}/Materials/Guns/Textures/gun_{GID}"
diff = run("col", image("diff", (0.05, 0.05, 0.05, 1), False))
png(tex_dir + "_diff.png", diff[:, :, :3])
mask = run("mask", image("mask", (0.0, 1.0, 0.3, 1), True))
png(tex_dir + "_mask.png", np.dstack([mask[:, :, 0], mask[:, :, 1], np.zeros_like(mask[:, :, 0]), mask[:, :, 2]]))
nor = run("NORMAL", image("nor", (0.5, 0.5, 1.0, 1), True))
png(tex_dir + "_nor.png", nor[:, :, :3])

# Một submesh mỗi đối tượng (không thêm draw call so với bản cũ): chi tiết thêm vào nhận tên "gear:*" của thân chứa nó.
for o in objs.values():
    o.data.polygons.foreach_set("material_index", [0] * len(o.data.polygons))
    while len(o.data.materials) > 1:
        o.data.materials.pop()
    o.material_slots[0].material = original[o.name][0]
if GID in ("m416", "ump45", "scar", "awm"):
    add_dot()
export()

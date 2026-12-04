# Xuất một mô hình súng .blend (BlendSwap) ra GLB theo quy ước của GunModel (REALISM-R3-PLAN.md, R3.3).
# Chạy (build.ts gọi): blender -b --disable-autoexec --factory-startup <file.blend> --python blend2glb.py -- <out.glb> '<json>'
# json: { "rotate": [rx, ry, rz] (độ, tuỳ chọn: đưa nguồn về nòng +Y, lên +Z của Blender),
#         "origin": [x, y, z] (điểm của nguồn thành gốc súng = giữa tay cầm, đã xoay),
#         "parts": { "mag": [[lo], [hi]], ... } (mảnh rời có khung bao khớp ±3 mm → tách thành lưới riêng tên đó),
#         "anchors": { "muzzle": [x, y, z], ... } (điểm của nguồn → node anchor_<tên>), "tex": 1024 }
# Ra: lưới "body" + các lưới trong parts, các node anchor_*; toạ độ three/glTF: nòng +Z, lên +Y, bên phải -X.
import bpy, bmesh, sys, json, math, mathutils

argv = sys.argv[sys.argv.index("--") + 1:]
out, cfg = argv[0], json.loads(argv[1])

scene = bpy.context.scene
for o in list(scene.objects):
    if o.type != "MESH" or not o.visible_get() or o.hide_render:
        bpy.data.objects.remove(o, do_unlink=True)
meshes = list(scene.objects)
assert meshes, "không có lưới"
# Đưa mọi lưới về toạ độ thế giới rồi gộp làm một.
for o in meshes:
    o.data = o.data.copy()
    o.data.transform(o.matrix_world)
    o.matrix_world = mathutils.Matrix.Identity(4)
body = meshes[0]
if len(meshes) > 1:
    with bpy.context.temp_override(active_object=body, selected_editable_objects=meshes):
        bpy.ops.object.join()
body.name = body.data.name = "body"

# Nguồn về nòng +Y, lên +Z (rotate), dời origin về gốc, rồi xoay 180° quanh Z: trình xuất glTF đổi (x, y, z) → (x, z, -y)
# nên nòng +Y của Blender thành -Z; xoay trước để ra nòng +Z, lên +Y, bên phải -X như súng thủ tục.
rot = mathutils.Euler([math.radians(a) for a in cfg.get("rotate", [0, 0, 0])]).to_matrix().to_4x4()
pre = rot
body.data.transform(pre)
origin = mathutils.Vector(cfg["origin"])
fit = mathutils.Matrix.Rotation(math.pi, 4, "Z") @ mathutils.Matrix.Translation(-origin)

# Mảnh rời (đảo đỉnh nối nhau) theo khung bao (toạ độ sau rotate, trước origin).
bm = bmesh.new()
bm.from_mesh(body.data)
bm.verts.ensure_lookup_table()
island_of = {}
islands = []
for v in bm.verts:
    if v.index in island_of:
        continue
    k = len(islands)
    stack, vs = [v], []
    island_of[v.index] = k
    while stack:
        x = stack.pop()
        vs.append(x)
        for e in x.link_edges:
            y = e.other_vert(x)
            if y.index not in island_of:
                island_of[y.index] = k
                stack.append(y)
    lo = [min(x.co[i] for x in vs) for i in range(3)]
    hi = [max(x.co[i] for x in vs) for i in range(3)]
    islands.append((lo, hi))
face_island = [island_of[f.verts[0].index] for f in bm.faces]
bm.free()

def near(a, b):
    return all(abs(p - q) <= 0.003 for p, q in zip(a, b))

taken = set()
part_faces = {}
for name, (lo, hi) in cfg.get("parts", {}).items():
    ks = {k for k, (l, h) in enumerate(islands) if near(l, lo) and near(h, hi)}
    assert ks, f"không tìm thấy mảnh {name} khung {lo}..{hi}"
    assert not ks & taken, f"mảnh {name} trùng mảnh khác"
    taken |= ks
    part_faces[name] = {i for i, k in enumerate(face_island) if k in ks}

def keep_faces(obj, keep):
    b = bmesh.new()
    b.from_mesh(obj.data)
    b.faces.ensure_lookup_table()
    bmesh.ops.delete(b, geom=[f for f in b.faces if f.index not in keep], context="FACES")
    b.to_mesh(obj.data)
    b.free()

all_faces = set(range(len(face_island)))
parts = []
for name, faces in part_faces.items():
    o = body.copy()
    o.data = body.data.copy()
    o.name = o.data.name = name
    scene.collection.objects.link(o)
    keep_faces(o, faces)
    parts.append(o)
keep_faces(body, all_faces - set().union(*part_faces.values()) if part_faces else all_faces)
for o in [body, *parts]:
    o.data.transform(fit)

for name, p in cfg.get("anchors", {}).items():
    e = bpy.data.objects.new(f"anchor_{name}", None)
    e.location = fit @ (pre @ mathutils.Vector(p))
    scene.collection.objects.link(e)
    print("ANCHOR", name, [round(c, 4) for c in e.location])

# Vân 4K đóng gói trong .blend: thu về cỡ `tex` (trình xuất ghi lại ảnh đã đổi).
tex = cfg.get("tex", 1024)
for img in bpy.data.images:
    if img.source == "FILE" and img.size[0] > tex:  # đọc size thì ảnh đóng gói mới được nạp (has_data trước đó là False)
        img.scale(tex, tex * img.size[1] // img.size[0])
        img.pack()  # không đóng gói lại thì trình xuất ghi nguyên tệp 4K gốc

bpy.ops.export_scene.gltf(
    filepath=out, export_format="GLB", use_selection=False, export_apply=True, export_yup=True,
    export_cameras=False, export_lights=False, export_animations=False, export_extras=False,
)
print("EXPORT_OK", out, "faces", {o.name: len(o.data.polygons) for o in [body, *parts]})

# Xuất một mô hình súng .blend (BlendSwap) ra GLB theo quy ước của GunModel (REALISM-R3-PLAN.md, R3.3).
# Chạy (build.ts gọi): blender -b --disable-autoexec --factory-startup <file.blend> --python blend2glb.py -- <out.glb> '<json>'
#
# json (toạ độ "nguồn" = toạ độ thế giới của .blend sau `rotate`, đơn vị của tệp):
#   rotate   [rx, ry, rz] độ, tuỳ chọn: đưa nguồn về nòng +Y, lên +Z, bên phải +X.
#   only     [tên vật thể] chỉ giữ các vật thể này (phụ kiện cắt từ bộ kit nhiều món).
#   remove   [tên vật thể] bỏ đi (tấm nền, ống ngắm liền súng...). Vật thể ẩn / không phải lưới luôn bị bỏ.
#   subsurf  mức Subdivision tối đa (mô hình high-poly); modifier được áp dụng trước khi gộp.
#   origin   [x, y, z] điểm thành gốc súng (giữa tay cầm);  scale: hệ số ra mét (mặc định 1).
#   parts    { "mag": sel | [sel...], ... } tách thành lưới riêng tên đó; còn lại là lưới "body".
#            sel: [[lo], [hi]] hay {"box": [[lo], [hi]]} (mảnh rời có khung bao khớp ±tol), {"object": "tên"},
#            {"in": [[lo], [hi]]} (mọi mặt có đủ đỉnh nằm trong hộp: tách băng đạn đúc liền thân).
#   shift    [{ "sel": sel | {"verts": [[lo], [hi]]}, "by": [x, y, z] }] dời mảnh / các đỉnh trong hộp (vd. hạ thước ngắm cho
#            khớp đường ngắm thủ tục).
#   materials { "body" | tên part: khoá vật liệu súng của game ("metal", "poly", "wood"...) } → vật liệu "gear:<khoá>"
#            (mô hình không có vân: client dùng vật liệu thủ tục của GunModel).
#   pbr      { tên vật liệu: { "base": ảnh, "normal": ảnh, "rough": số, "metal": số } } dựng lại Principled BSDF (tệp cũ có ảnh
#            vân đóng gói nhưng chưa nối vào node nào).
#   anchors  { "muzzle": [x, y, z], ... } (toạ độ nguồn, sau shift) → node anchor_<tên>.
#   boxes    [{ "lo": [..], "hi": [..], "like": "tên vật thể" }] thêm khối hộp (vd. đế nâng ray) mang vật liệu của vật thể đó.
#   tex      cạnh ảnh vân tối đa;  tol: dung sai khớp khung bao (mặc định 0,003).
# Ra: toạ độ three/glTF, mét: nòng +Z, lên +Y, bên phải -X.
import bpy, bmesh, sys, json, math, mathutils

argv = sys.argv[sys.argv.index("--") + 1:]
out, cfg = argv[0], json.loads(argv[1])
tol = cfg.get("tol", 0.003)

scene = bpy.context.scene
ROT = mathutils.Euler([math.radians(a) for a in cfg.get("rotate", [0, 0, 0])]).to_matrix().to_4x4()
remove = set(cfg.get("remove", []))
only = set(cfg.get("only", []))
for o in list(scene.objects):
    if o.type != "MESH" or not o.visible_get() or o.hide_render or o.name in remove or (only and o.name not in only):
        bpy.data.objects.remove(o, do_unlink=True)
for k, b in enumerate(cfg.get("boxes", [])):
    lo, hi = mathutils.Vector(b["lo"]), mathutils.Vector(b["hi"])
    me = bpy.data.meshes.new(f"box{k}")
    bmb = bmesh.new()
    bmesh.ops.create_cube(bmb, size=1)
    bmesh.ops.scale(bmb, vec=hi - lo, verts=bmb.verts)
    bmesh.ops.translate(bmb, vec=(lo + hi) / 2, verts=bmb.verts)
    bmb.to_mesh(me)
    bmb.free()
    me.transform(ROT.inverted())  # hộp cho theo toạ độ nguồn (sau `rotate`), cả lưới được xoay sau khi gộp
    like = scene.objects[b["like"]]
    if like.data.materials:
        me.materials.append(like.data.materials[0])
    scene.collection.objects.link(bpy.data.objects.new(f"~box{k}", me))
src = sorted(scene.objects, key=lambda o: o.name)
assert src, "không có lưới"
names = [o.name for o in src]

# Áp dụng modifier (mirror, bevel, subsurf có giới hạn mức) và ma trận thế giới, đánh dấu mặt theo vật thể gốc rồi gộp.
cap = cfg.get("subsurf")
for o in src:
    for m in o.modifiers:
        if m.type == "SUBSURF" and cap is not None:
            m.levels = min(m.levels, cap)
            m.render_levels = min(m.render_levels, cap)
dg = bpy.context.evaluated_depsgraph_get()
objs = []
for k, o in enumerate(src):
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    me.transform(o.matrix_world)
    a = me.attributes.new("src_obj", "INT", "FACE")
    a.data.foreach_set("value", [k] * len(me.polygons))
    n = bpy.data.objects.new(o.name + "_eval", me)
    scene.collection.objects.link(n)
    objs.append(n)
for o in src:
    bpy.data.objects.remove(o, do_unlink=True)
body = objs[0]
if len(objs) > 1:
    with bpy.context.temp_override(active_object=body, selected_editable_objects=objs):
        bpy.ops.object.join()
body.name = body.data.name = "body"
body.data.transform(ROT)

for mname, d in cfg.get("pbr", {}).items():
    m = bpy.data.materials[mname]
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], nt.nodes.new("ShaderNodeOutputMaterial").inputs["Surface"])
    bsdf.inputs["Roughness"].default_value = d.get("rough", 0.5)
    bsdf.inputs["Metallic"].default_value = d.get("metal", 0)
    if "base" in d:
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = bpy.data.images[d["base"]]
        nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
    if "normal" in d:
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = bpy.data.images[d["normal"]]
        t.image.colorspace_settings.name = "Non-Color"
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nt.links.new(t.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])

# Mảnh rời (đảo đỉnh nối nhau) và khung bao của chúng.
bm = bmesh.new()
bm.from_mesh(body.data)
bm.verts.ensure_lookup_table()
bm.faces.ensure_lookup_table()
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
    islands.append(([min(x.co[i] for x in vs) for i in range(3)], [max(x.co[i] for x in vs) for i in range(3)]))
face_island = [island_of[f.verts[0].index] if f.verts else -1 for f in bm.faces]
layer = bm.faces.layers.int.get("src_obj")
face_src = [f[layer] for f in bm.faces]


def near(a, b):
    return all(abs(p - q) <= tol for p, q in zip(a, b))


def faces_of(sel):
    """Tập mặt của một bộ chọn (hay danh sách bộ chọn)."""
    plain_box = isinstance(sel, list) and len(sel) == 2 and all(isinstance(c, (int, float)) for c in sel[0])
    if isinstance(sel, list) and not plain_box:
        return set().union(*(faces_of(s) for s in sel))
    if isinstance(sel, dict) and "object" in sel:
        assert sel["object"] in names, f"không có vật thể {sel['object']}"
        k = names.index(sel["object"])
        return {i for i, s in enumerate(face_src) if s == k}
    if isinstance(sel, dict) and "in" in sel:
        lo, hi = sel["in"]
        fs = {k for k, pts in enumerate(face_pts) if all(all(lo[i] <= c[i] <= hi[i] for i in range(3)) for c in pts)}
        assert fs, f"không có mặt nào trong {lo}..{hi}"
        return fs
    lo, hi = sel["box"] if isinstance(sel, dict) else sel
    ks = {k for k, (l, h) in enumerate(islands) if near(l, lo) and near(h, hi)}
    assert ks, f"không tìm thấy mảnh khung {lo}..{hi}"
    return {i for i, k in enumerate(face_island) if k in ks}


# Dời mảnh (theo khung bao trước khi dời). {"verts": [[lo], [hi]]}: chỉ các đỉnh trong hộp (kéo cao một khối liền thân,
# vd. thước ngắm sau đúc liền hộp khoá nòng).
for s in cfg.get("shift", []):
    sel = s["sel"]
    if isinstance(sel, dict) and "verts" in sel:
        lo, hi = sel["verts"]
        vs = [v for v in bm.verts if all(lo[i] <= v.co[i] <= hi[i] for i in range(3))]
        assert vs, f"không có đỉnh trong {lo}..{hi}"
    else:
        vs = {v for i in faces_of(sel) for v in bm.faces[i].verts}
    bmesh.ops.translate(bm, vec=mathutils.Vector(s["by"]), verts=list(vs))
face_pts = [[tuple(v.co) for v in f.verts] for f in bm.faces]  # cho bộ chọn "in" (toạ độ sau shift)
bm.to_mesh(body.data)
bm.free()

taken = set()
part_faces = {}
for name, sel in cfg.get("parts", {}).items():
    fs = faces_of(sel)
    assert not fs & taken, f"mảnh {name} trùng mảnh khác"
    taken |= fs
    part_faces[name] = fs


def keep_faces(obj, keep):
    b = bmesh.new()
    b.from_mesh(obj.data)
    b.faces.ensure_lookup_table()
    bmesh.ops.delete(b, geom=[f for f in b.faces if f.index not in keep], context="FACES")
    b.to_mesh(obj.data)
    b.free()


all_faces = set(range(len(face_island)))
parts = {}
for name, faces in part_faces.items():
    o = body.copy()
    o.data = body.data.copy()
    o.name = o.data.name = name
    scene.collection.objects.link(o)
    keep_faces(o, faces)
    parts[name] = o
keep_faces(body, all_faces - taken)
parts["body"] = body

for name, key in cfg.get("materials", {}).items():
    mat = bpy.data.materials.get(f"gear:{key}") or bpy.data.materials.new(f"gear:{key}")
    me = parts[name].data
    me.materials.clear()
    me.materials.append(mat)
    for p in me.polygons:
        p.material_index = 0

# Dời origin về gốc, đổi ra mét, rồi xoay 180° quanh Z: trình xuất glTF đổi (x, y, z) → (x, z, -y) nên nòng +Y của Blender
# thành -Z; xoay trước để ra nòng +Z, lên +Y, bên phải -X như súng thủ tục.
s = cfg.get("scale", 1)
fit = mathutils.Matrix.Rotation(math.pi, 4, "Z") @ mathutils.Matrix.Scale(s, 4) @ mathutils.Matrix.Translation(-mathutils.Vector(cfg["origin"]))
for o in parts.values():
    o.data.transform(fit)
    o.data.update()

for name, p in cfg.get("anchors", {}).items():
    e = bpy.data.objects.new(f"anchor_{name}", None)
    e.location = fit @ mathutils.Vector(p)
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
    export_cameras=False, export_lights=False, export_animations=False, export_extras=False, export_attributes=False,
)
print("EXPORT_OK", out, "tris", {n: sum(len(p.vertices) - 2 for p in o.data.polygons) for n, o in parts.items()})

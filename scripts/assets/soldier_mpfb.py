# Dựng lính bằng MPFB (MakeHuman cho Blender): thân người, da, mắt, lông mày, quần áo CC0 và rig game_engine.
# Chạy: BLENDER_USER_RESOURCES=<hồ sơ có MPFB> blender -b --factory-startup -P soldier_mpfb.py -- <out.blend> [preview.png]
# Chỉ dùng tài nguyên CC0: gói hệ thống MakeHuman, skins0x, pants01, shirts01, shoes01, gloves01, hats02.
import bpy, sys, os, glob, math, mathutils, importlib
argv = sys.argv[sys.argv.index("--") + 1:]
out_blend = argv[0]
preview = argv[1] if len(argv) > 1 else None
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.preferences.addon_enable(module="bl_ext.user_default.mpfb")
P = "bl_ext.user_default.mpfb.services."
HumanService = importlib.import_module(P + "humanservice").HumanService
LocationService = importlib.import_module(P + "locationservice").LocationService
data = LocationService.get_user_data()

def asset(kind, name, ext):
    hits = glob.glob(os.path.join(data, kind, name, "*" + ext))
    if not hits: raise SystemExit(f"thiếu {kind}/{name}/*{ext}")
    return hits[0]

macro = {"gender": 1.0, "age": 0.5, "muscle": 0.62, "weight": 0.48, "proportions": 0.6, "height": 0.52, "cupsize": 0.5, "firmness": 0.5,
         "race": {"asian": 0.2, "caucasian": 0.6, "african": 0.2}}
human = HumanService.create_human(macro_detail_dict=macro, scale=0.1)
HumanService.add_builtin_rig(human, "game_engine")
# Lưới proxy nhẹ thay thân gốc (18k tam giác): trận vẽ tới 100 người mà không giảm chi tiết ở xa.
PROXY = os.environ.get("SOLDIER_PROXY", "male1591")
proxy = HumanService.add_mhclo_asset(asset("proxymeshes", PROXY, ".proxy"), human, asset_type="Proxymeshes", subdiv_levels=0, material_type="NONE")
HumanService.set_character_skin(asset("skins", "young_caucasian_male", ".mhmat"), human, bodyproxy=proxy, skin_type="GAMEENGINE")
human.hide_render = True; human.hide_set(True)
for kind, name in (("eyes", "low-poly"), ("eyebrows", "eyebrow001"), ("eyelashes", "eyelashes01"), ("hair", "short02")):
    try:
        HumanService.add_mhclo_asset(asset(kind, name, ".mhclo"), human, asset_type=kind.capitalize(), subdiv_levels=0, material_type="GAMEENGINE")
    except SystemExit as e:
        print("bỏ qua", e)
CLOTHES = os.environ.get("SOLDIER_CLOTHES", "male_casualsuit05,toigo_ankle_boots_male,toigo_gloves_short").split(",")
for name in CLOTHES:
    HumanService.add_mhclo_asset(asset("clothes", name, ".mhclo"), human, asset_type="Clothes", subdiv_levels=0, material_type="GAMEENGINE")
print("objects:", [(o.name, o.type, len(o.data.polygons) if o.type == "MESH" else 0) for o in bpy.data.objects])
bpy.ops.wm.save_as_mainfile(filepath=out_blend)

if preview:
    meshes = [o for o in bpy.data.objects if o.type == "MESH" and o.visible_get()]
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ mathutils.Vector(c) for o in meshes for c in o.bound_box]
    lo = mathutils.Vector([min(p[i] for p in pts) for i in range(3)]); hi = mathutils.Vector([max(p[i] for p in pts) for i in range(3)])
    c = (lo + hi) / 2
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); bpy.context.scene.collection.objects.link(cam)
    cam.data.lens = 50; d = (hi.z - lo.z) * 2.3
    cam.location = c + mathutils.Vector((d * 0.45, -d, d * 0.05))
    cam.rotation_euler = (c - cam.location).to_track_quat("-Z", "Y").to_euler()
    for rot, e in (((50, 0, 30), 3.0), ((60, 0, -140), 1.2)):
        l = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); l.data.energy = e
        l.rotation_euler = [math.radians(a) for a in rot]; bpy.context.scene.collection.objects.link(l)
    w = bpy.data.worlds.new("w"); w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.35, 0.37, 0.4, 1)
    s = bpy.context.scene; s.world = w; s.camera = cam; s.render.engine = "BLENDER_EEVEE"
    s.render.resolution_x = 600; s.render.resolution_y = 900; s.render.filepath = preview
    print("height", round(hi.z - lo.z, 3), "tris", sum(len(o.data.polygons) for o in meshes))
    bpy.ops.render.render(write_still=True)

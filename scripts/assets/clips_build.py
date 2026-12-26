# Kho clip lính: GLB của Mesh2Motion (CC0) → FBX khung xương 30 fps + clips.json (loại, vòng lặp, vận tốc gốc).
# Chạy: blender -b --factory-startup --disable-autoexec -P clips_build.py -- <thư mục glb> <apps/unity/Assets/Animations/Soldier>
import bpy, sys, os, json, statistics

src, out = sys.argv[sys.argv.index("--") + 1:][:2]
FPS = 30

CLIPS = {  # tên tệp: (loại, vòng lặp)
    "rest-pose": ("Avatar", False),
    "rifle-idle": ("Idle", True), "rifle-walk": ("Move", True), "rifle-run": ("Move", True),
    "walk": ("Move", True), "walk-backwards": ("Move", True), "jog": ("Move", True), "sprint": ("Sprint", True),
    "strafe-left": ("Move", True), "strafe-right": ("Move", True),
    "crouch-idle": ("CrouchIdle", True), "crouch-walk": ("CrouchMove", True),
    "pistol-prone": ("ProneIdle", True), "crawl": ("ProneMove", True), "laytoidle": ("GetUp", False),
    "jump-start": ("JumpStart", False), "jump-air": ("Fall", True), "jump-land": ("Land", False),
    "hit-chest": ("Hit", False), "hit-head": ("Hit", False),
    "death-a": ("Death", False), "death-b": ("Death", False), "death-c": ("Death", False), "death-d": ("Death", False),
    "rifle-fire": ("Fire", False), "rifle-reload": ("Reload", False), "grenade-throw": ("Throw", False),
}
# Nguồn đặt tên ngang theo mắt người xem: đo chân trụ thì "strafe-left" đi sang PHẢI của nhân vật.
RENAME = {"strafe-left": "strafe-right", "strafe-right": "strafe-left"}
MOVING = ("Move", "Sprint", "CrouchMove")


def load(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = 24  # fps nguồn; đặt trước khi nhập để glTF quy giây ra frame đúng
    bpy.ops.import_scene.gltf(filepath=os.path.join(src, name + ".glb"))
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    for o in list(bpy.data.objects):
        if o is not arm:
            bpy.data.objects.remove(o)
    return arm


def sample(arm):
    """Lấy mẫu action ở 30 fps: [(matrix_basis mỗi xương, vị trí bóng bàn chân, vị trí root)]."""
    start, end = arm.animation_data.action.frame_range
    count = round((end - start) / 24 * FPS)
    frames = []
    for i in range(count + 1):
        f = start + i * 24 / FPS if i < count else end
        bpy.context.scene.frame_set(int(f), subframe=f - int(f))
        bones = arm.pose.bones
        frames.append(({b.name: b.matrix_basis.copy() for b in bones},
                       {k: (arm.matrix_world @ bones[k].head).copy() for k in ("ball_l", "ball_r", "hand_l", "hand_r", "foot_l", "foot_r")},
                       (arm.matrix_world @ bones["pelvis"].head).copy()))
    return frames


def close_loop(frames):
    gap = max((frames[0][1][k] - frames[-1][1][k]).length for k in frames[0][1])
    step = statistics.median(max((a[1][k] - b[1][k]).length for k in a[1]) for a, b in zip(frames, frames[1:]))
    if gap > 0.005 and gap > step * 0.5:
        frames.append(frames[0])   # nguồn bỏ frame khép vòng
    else:
        frames[-1] = frames[0]


def velocity(frames):
    """Clip tại chỗ: chân đang chạm đất trôi ngược chiều đi. Trả (x = sang phải, y = tới) m/s."""
    vx, vy = [], []
    for a, b in zip(frames, frames[1:]):
        k = min(("ball_l", "ball_r"), key=lambda k: a[1][k].z + b[1][k].z)  # chân trụ = chân thấp hơn
        if max(a[1][k].z, b[1][k].z) < 0.04:                              # cả hai chân trên không (chạy) thì bỏ
            vx.append((b[1][k].x - a[1][k].x) * FPS)
            vy.append((b[1][k].y - a[1][k].y) * FPS)
    # nhân vật nhìn -Y: tay phải là -X, nên vận tốc thân (-chân) đổi sang (phải, tới) = (vx, vy) của chân
    x, y = statistics.median(vx), statistics.median(vy)
    if abs(x) > abs(y):  # đi ngang: chân lướt sát đất khi đang vung làm hỏng trung vị → sải hai chân / chu kỳ, giữ dấu
        span = sum(max(f[1][k].x for f in frames) - min(f[1][k].x for f in frames) for k in ("ball_l", "ball_r"))
        x, y = span * FPS / (len(frames) - 1) * (1 if x > 0 else -1), 0
    return [round(x, 2), round(y, 2)]


os.makedirs(out, exist_ok=True)
rm = sample(load("crawl-rm"))
crawl_speed = round((rm[-1][2] - rm[0][2]).length / ((len(rm) - 1) / FPS), 2)  # bò dùng khuỷu/gối, không đo được từ bàn chân

manifest = []
for name, (kind, loop) in CLIPS.items():
    arm = load(name)
    frames = sample(arm)
    if loop:
        close_loop(frames)
    file = "soldier_" + RENAME.get(name, name).replace("-", "_")
    vel = velocity(frames) if kind in MOVING else [0, crawl_speed] if kind == "ProneMove" else [0, 0]

    scene = bpy.context.scene
    scene.render.fps = FPS
    arm.animation_data_clear()
    for a in list(bpy.data.actions):
        bpy.data.actions.remove(a)
    arm.animation_data_create()
    arm.animation_data.action = bpy.data.actions.new(file)
    for i, (pose, _, _) in enumerate(frames):
        for b in arm.pose.bones:
            b.rotation_mode = "QUATERNION"
            prev = b.rotation_quaternion.copy()
            b.matrix_basis = pose[b.name]
            if i:
                b.rotation_quaternion.make_compatible(prev)
            for path in ("location", "rotation_quaternion"):
                b.keyframe_insert(path, frame=i)
    scene.frame_start, scene.frame_end = 0, len(frames) - 1
    if kind == "Avatar":  # tư thế T làm chuẩn avatar, không kèm hoạt ảnh
        arm.animation_data_clear()
        for b in arm.pose.bones:
            b.matrix_basis.identity()
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(out, file + ".fbx"), object_types={"ARMATURE"}, add_leaf_bones=False,
        apply_scale_options="FBX_SCALE_UNITS", bake_anim=kind != "Avatar", bake_anim_use_all_actions=False,
        bake_anim_use_nla_strips=False, bake_anim_simplify_factor=0.5)
    if kind != "Avatar":
        manifest.append({"file": file, "source": name + ".glb", "kind": kind, "loop": loop,
                         "vx": vel[0], "vz": vel[1], "length": round((len(frames) - 1) / FPS, 3)})
    print("CLIP", file, kind, len(frames), vel)

with open(os.path.join(out, "clips.json"), "w") as fh:
    json.dump({"clips": manifest}, fh, indent=1)

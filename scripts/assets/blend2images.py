# Lấy ảnh đóng gói / liên kết trong .blend ra PNG (RGBA, alpha thẳng) cho tấm thẻ cây cỏ (build.ts: cards).
# Chạy (build.ts gọi): blender -b --disable-autoexec --factory-startup <file.blend> --python blend2images.py -- <thư mục ra> '<json ["tên ảnh", ...]>'
# Ảnh .dds (gói Shrubbery) Blender đọc được; ảnh thiếu thì dừng lỗi (không lặng lẽ bỏ thẻ).
import bpy, sys, json, os

argv = sys.argv[sys.argv.index("--") + 1:]
out, names = argv[0], json.loads(argv[1])
os.makedirs(out, exist_ok=True)
for name in names:
    img = bpy.data.images.get(name)
    if img is None:
        # Ảnh không đóng gói: tìm theo tên tệp trong thư mục của .blend.
        img = bpy.data.images.load(os.path.join(os.path.dirname(bpy.data.filepath), name))
    img.alpha_mode = "STRAIGHT"
    # img.save (không phải save_render): giữ nguyên điểm ảnh, không qua view transform của cảnh.
    img.filepath_raw = os.path.join(out, os.path.splitext(name)[0] + ".png")
    img.file_format = "PNG"
    img.save()

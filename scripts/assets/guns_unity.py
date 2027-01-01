# Sinh .meta cho ảnh và vật liệu URP Lit "gun_<id>" (Resources/GunMats) theo khuôn gear_metal. GUID suy từ đường dẫn: chạy lại không đổi.
import hashlib, os, re, sys

guns = f"{sys.argv[1]}/apps/unity/Assets/Materials/Guns"


def guid(rel):
    return hashlib.md5(("tentides/guns/" + rel).encode()).hexdigest()


def write(path, text):
    with open(path, "w", newline="\n") as f:
        f.write(text)


def folder(rel):
    os.makedirs(f"{guns}/{rel}", exist_ok=True)
    write(f"{guns}/{rel}.meta", f"fileFormatVersion: 2\nguid: {guid(rel)}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n"
          "  userData: \n  assetBundleName: \n  assetBundleVariant: \n")


folder("Resources")
folder("Resources/GunMats")
mat = open(f"{guns}/gear_metal.mat").read()
mat_meta = open(f"{guns}/gear_metal.mat.meta").read()
# GLB của khẩu dựng từ đầu: .meta theo khuôn m416 (GUID cố định để WeaponDatabase trỏ tới).
models = f"{sys.argv[1]}/apps/unity/Assets/Models/Guns"
glb_meta = open(f"{models}/gun_m416.glb.meta").read()
for gun in ("m249", "dp28", "kar98k", "s686", "s1897", "rpg7", "igla", "tow"):
    write(f"{models}/gun_{gun}.glb.meta", re.sub(r"guid: \w+", "guid: " + guid(f"Models/gun_{gun}.glb"), glb_meta, count=1))

# Chấm đỏ của kính mặc định: bản sao Fx_Reticle trong Resources (giữ đúng biến thể shader đã có trong bản build).
reticle = open(f"{guns}/../Fx/Fx_Reticle.mat").read().replace("m_Name: Fx_Reticle", "m_Name: gun_reticle")
write(f"{guns}/Resources/GunMats/gun_reticle.mat", reticle)
write(f"{guns}/Resources/GunMats/gun_reticle.mat.meta", re.sub(r"guid: \w+", "guid: " + guid("Resources/GunMats/gun_reticle.mat"), mat_meta, count=1))

for gun in ("m416", "ump45", "sks", "awm", "scar", "m249", "dp28", "kar98k", "s686", "s1897", "rpg7", "igla", "tow"):
    tex = {}
    for kind in ("diff", "nor", "mask"):
        rel = f"Textures/gun_{gun}_{kind}.png"
        tex[kind] = guid(rel)
        meta = open(f"{guns}/Textures/gun_metal_{kind}.png.meta").read()
        meta = re.sub(r"guid: \w+", "guid: " + tex[kind], meta, count=1)
        # Khuôn giới hạn mặc định 512; atlas cần đủ 2048.
        meta = meta.replace("maxTextureSize: 512", "maxTextureSize: 2048")
        meta = re.sub(r"wrap([UVW]): 0", r"wrap\1: 1", meta)
        write(f"{guns}/{rel}.meta", meta)
    m = mat.replace("m_Name: gear_metal", f"m_Name: gun_{gun}")
    slot = {"_BaseMap": "diff", "_MainTex": "diff", "_BumpMap": "nor", "_MetallicGlossMap": "mask", "_OcclusionMap": "mask"}
    for name, kind in slot.items():
        m, n = re.subn(rf"(- {name}:\n        m_Texture: \{{fileID: 2800000, guid: )\w+", rf"\g<1>{tex[kind]}", m)
        assert n == 1, name
    for name, value in {"_Metallic": 1, "_Smoothness": 1, "_BumpScale": 1, "_OcclusionStrength": 1}.items():
        m, n = re.subn(rf"- {name}: [\d.]+", f"- {name}: {value}", m)
        assert n == 1, name
    for name in ("_BaseColor", "_Color"):
        m, n = re.subn(rf"- {name}: \{{[^}}]*\}}", f"- {name}: {{r: 1, g: 1, b: 1, a: 1}}", m)
        assert n == 1, name
    rel = f"Resources/GunMats/gun_{gun}.mat"
    write(f"{guns}/{rel}", m)
    write(f"{guns}/{rel}.meta", re.sub(r"guid: \w+", "guid: " + guid(rel), mat_meta, count=1))

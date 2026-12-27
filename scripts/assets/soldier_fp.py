# Bước 3 dựng lính: hai cánh tay góc nhìn thứ nhất (tay áo liền tới quá vai, găng chiến thuật) → soldier_arms.glb + texture.
# Dựng hoàn toàn bằng mã (không cần soldier.blend hay MPFB): vị trí khớp và trục gập lấy từ bộ xương MakeHuman cũ (CC0) nên
# tư thế trong ViewArmsRig giữ nguyên toạ độ.
# Chạy: blender -b --factory-startup -P soldier_fp.py -- <out.glb> <thư mục texture>
#
# Toạ độ trong tệp này là glTF (Y lên, tay duỗi xuống, tay trái ở +X, lòng bàn tay quay vào thân, ngón cái hướng +Z).
# Xương (mọi xương là con trực tiếp của "arms"): fore_L/R ở khuỷu, upper_L/R cũng ở khuỷu (bắp tay, game xoay về vai),
# hand_L/R ở cổ tay, 15 xương ngón mỗi bên có trục head → tail là trục gập.
import bpy, bmesh, os, struct, sys, zlib
import mathutils
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:]
OUT, TEXDIR = argv[0], argv[1]
SIZE = 1024
FINGERS = ("thumb", "index", "middle", "ring", "pinky")


def v(*a):
    return np.array(a, dtype=float)


# ---------------------------------------------------------------- khớp (bên trái; bên phải soi gương qua x = 0)
ELBOW = v(0.1935, 1.1422, 0.0194)
WRIST = v(0.1935, 0.8757, 0.0194)
JOINTS = {
    "thumb": [v(0.193, 0.8316, 0.0421), v(0.1711, 0.816, 0.063), v(0.1535, 0.7852, 0.0823)],
    "index": [v(0.1954, 0.7594, 0.0366), v(0.1888, 0.7316, 0.038), v(0.178, 0.7082, 0.0384)],
    "middle": [v(0.1995, 0.7632, 0.008), v(0.1884, 0.7284, -0.0003), v(0.1766, 0.701, -0.0048)],
    "ring": [v(0.1989, 0.7719, -0.0127), v(0.1898, 0.7429, -0.0254), v(0.1795, 0.7188, -0.0334)],
    "pinky": [v(0.1918, 0.7842, -0.0318), v(0.1837, 0.7651, -0.0429), v(0.1754, 0.7517, -0.0496)],
}
# trục gập (trái, phải): giữ đúng số của bộ xương cũ, không phải phép soi gương đơn thuần.
AXES = {
    "thumb": [((-0.524, -0.323, -0.788), (0.524, -0.323, -0.788)), ((0.724, -0.613, -0.316), (0.724, 0.613, 0.316)), ((0.812, -0.528, -0.249), (0.812, 0.528, 0.249))],
    "index": [((0.212, -0.1, -0.972), (0.212, 0.1, 0.972)), ((0.208, -0.113, -0.972), (0.208, 0.113, 0.972)), ((0.193, -0.143, -0.971), (0.193, 0.143, 0.971))],
    "middle": [((0.124, 0.19, -0.974), (0.124, -0.19, 0.974)), ((0.094, 0.122, -0.988), (0.094, -0.122, 0.988)), ((0.097, 0.133, -0.986), (0.097, -0.133, 0.986))],
    "ring": [((0.1, 0.371, -0.923), (0.1, -0.371, 0.923)), ((0.091, 0.28, -0.956), (0.091, -0.28, 0.956)), ((0.088, 0.338, -0.937), (0.088, -0.338, 0.937))],
    "pinky": [((-0.04, 0.515, -0.856), (-0.04, -0.515, 0.856)), ((-0.06, 0.476, -0.877), (-0.06, -0.476, 0.877)), ((-0.075, 0.507, -0.859), (-0.075, -0.507, 0.859))],
}
UPPER_LEN = 0.36


# ---------------------------------------------------------------- lưới
class Mesh:
    """Lưới đang dựng (bên trái, tên xương không hậu tố)."""

    def __init__(self):
        self.P, self.W, self.F, self.UV, self.M = [], [], [], [], []

    def vert(self, p, w):
        self.P.append(np.asarray(p, float))
        self.W.append(w)
        return len(self.P) - 1

    def face(self, idx, uvs, mat):
        self.F.append(idx)
        self.UV.append(uvs)
        self.M.append(mat)


def norm(a):
    return a / np.linalg.norm(a)


def smooth(a, b, x):
    k = np.clip((x - a) / (b - a), 0.0, 1.0)
    return k * k * (3 - 2 * k)


def tube(m, rings, seg, rect, mat, caps=(True, True)):
    """rings: (tâm, trục b (θ=0, "mu"), trục c, rb, rc, trọng số, v trong ô 0..1, hàm phình(θ) | None).
    UV: u theo θ (θ=0 ở giữa, đường nối ở phía lòng), v theo vòng. rect = (u0, v0, u1, v1)."""
    u0, v0, u1, v1 = rect
    idx = []
    for c, b, s, rb, rs, w, _, bulge in rings:
        row = []
        for i in range(seg):
            th = -np.pi + 2 * np.pi * i / seg
            k = 1.0 + (bulge(th) if bulge else 0.0)
            row.append(m.vert(c + b * (np.cos(th) * rb * k) + s * (np.sin(th) * rs * k), w))
        idx.append(row)

    def uv(i, r):
        return (u0 + (u1 - u0) * i / seg, v0 + (v1 - v0) * rings[r][6])

    for r in range(len(rings) - 1):
        for i in range(seg):
            j = (i + 1) % seg
            m.face([idx[r][i], idx[r][j], idx[r + 1][j], idx[r + 1][i]], [uv(i, r), uv(i + 1, r), uv(i + 1, r + 1), uv(i, r + 1)], mat)
    for end, r in ((caps[0], 0), (caps[1], len(rings) - 1)):
        if not end:
            continue
        ctr = m.vert(rings[r][0], rings[r][5])
        for i in range(seg):
            j = (i + 1) % seg
            m.face([ctr, idx[r][i], idx[r][j]], [uv(i + 0.5, r), uv(i, r), uv(i + 1, r)], mat)


def pad(m, centre, n, t, half_t, half_s, height, w, rect, mat, seg=12):
    """Miếng đệm vòm (đốt ngón, khoá dán, khuy): nửa ellipsoid dẹt đặt trên mặt có pháp tuyến n, dài theo t."""
    n = norm(n)
    t = norm(t - n * np.dot(t, n))
    s = np.cross(n, t)
    u0, v0, u1, v1 = rect
    rows = [(1.0, -0.25), (0.96, 0.35), (0.8, 0.75), (0.45, 0.96)]
    idx = []
    for k, h in rows:
        row = []
        for i in range(seg):
            a = 2 * np.pi * i / seg
            # góc bo vuông (superellipse): miếng ép khuôn, không phải giọt tròn
            ca, sa = np.cos(a), np.sin(a)
            x = np.sign(ca) * abs(ca) ** 0.7 * half_t * k
            y = np.sign(sa) * abs(sa) ** 0.7 * half_s * k
            row.append(m.vert(centre + t * x + s * y + n * (height * h), w))
        idx.append(row)

    def uv(i, k):
        a = 2 * np.pi * i / seg
        return ((u0 + u1) / 2 + (u1 - u0) / 2 * np.cos(a) * k, (v0 + v1) / 2 + (v1 - v0) / 2 * np.sin(a) * k)

    for r in range(len(rows) - 1):
        for i in range(seg):
            j = (i + 1) % seg
            m.face([idx[r][i], idx[r][j], idx[r + 1][j], idx[r + 1][i]], [uv(i, rows[r][0]), uv(i + 1, rows[r][0]), uv(i + 1, rows[r + 1][0]), uv(i, rows[r + 1][0])], mat)
    top = m.vert(centre + n * height, w)
    for i in range(seg):
        j = (i + 1) % seg
        m.face([idx[-1][i], idx[-1][j], top], [uv(i, rows[-1][0]), uv(i + 1, rows[-1][0]), ((u0 + u1) / 2, (v0 + v1) / 2)], mat)


# Ô atlas găng (u0, v0, u1, v1), v = 0 ở đáy ảnh.
G_FINGER = {f: (i * 0.2, 0.5, i * 0.2 + 0.2, 1.0) for i, f in enumerate(FINGERS)}
G_PALM = (0.0, 0.0, 0.6, 0.5)
G_CUFF = (0.6, 0.0, 1.0, 0.25)
G_ARMOR = (0.6, 0.25, 0.8, 0.5)
G_STRAP = (0.8, 0.25, 1.0, 0.5)
# Ô atlas tay áo.
S_TUBE = (0.0, 0.0, 0.75, 1.0)
S_BAND = (0.75, 0.0, 1.0, 0.25)
S_TAB = (0.75, 0.25, 1.0, 0.5)
S_BUTTON = (0.75, 0.5, 1.0, 0.75)

GLOVE, SLEEVE = 0, 1
RADII = {"thumb": (0.0135, 0.0122, 0.0108), "index": (0.0113, 0.0101, 0.0092), "middle": (0.0116, 0.0103, 0.0093),
         "ring": (0.011, 0.0099, 0.009), "pinky": (0.0099, 0.009, 0.0083)}
FINGER_LEN = {}


def back_of(f, i, t):
    """Pháp tuyến mu ngón: vuông góc trục gập và trục xương, quay ra ngoài (+X ở tay trái; ngón cái quay ra trước/ngoài)."""
    n = norm(np.cross(norm(v(*AXES[f][i][0])), t))
    ref = v(0.45, 0.2, 0.87) if f == "thumb" else v(1.0, 0.0, 0.0)
    return n if np.dot(n, ref) >= 0 else -n


def finger(m, f):
    p1, p2, p3 = JOINTS[f]
    d3 = norm(p3 - p2)
    tip = p3 + d3 * np.linalg.norm(p3 - p2) * (1.05 if f != "thumb" else 0.85)
    if f == "thumb":
        base = v(0.192, 0.862, 0.024)  # ô mô cái từ cổ tay
    else:
        base = p1 + norm(v(WRIST[0], WRIST[1], p1[2] * 0.5 + 0.01) - p1) * 0.035
    r1, r2, r3 = RADII[f]
    r0 = 0.019 if f == "thumb" else r1 * 1.05
    pts = [base, p1, p2, p3, tip]
    lens = [np.linalg.norm(b - a) for a, b in zip(pts[:-1], pts[1:])]
    cum = np.concatenate([[0], np.cumsum(lens)])
    total = cum[-1]
    FINGER_LEN[f] = total
    bones = ["hand", f"{f}_01", f"{f}_02", f"{f}_03"]
    stations = []
    for k in range(4):
        for a in ((0.0, 0.2, 0.5, 0.8) if k else (0.0, 0.5, 0.82)):
            stations.append(cum[k] + a * lens[k])
    stations = [s for s in stations if s < total - r3] + [total - r3 * 0.9, total - r3 * 0.55, total - r3 * 0.22, total - 0.0006]
    rings = []
    for s in sorted(set(round(float(x), 6) for x in stations)):
        k = max(0, min(3, int(np.searchsorted(cum, s, side="right")) - 1))
        c = pts[k] + (pts[k + 1] - pts[k]) * ((s - cum[k]) / lens[k])
        # tiếp tuyến làm trơn qua khớp
        t = norm(sum(norm(pts[i + 1] - pts[i]) * max(0.0, 1 - abs(s - (cum[i] + cum[i + 1]) / 2) / (lens[i] / 2 + 0.008)) for i in range(4)))
        n = back_of(f, max(0, min(2, k - 1)), t)
        side = np.cross(t, n)
        rad = float(np.interp(s, cum, [r0, r1, r2, r3, r3 * 0.9]))
        left = total - s
        if left < r3:  # đầu ngón tròn
            rad *= max(0.12, np.sqrt(max(0.0, 1 - ((r3 - left) / r3) ** 2)))
        w = {}  # hoà ±6 mm quanh khớp
        half = 0.006
        for i in range(4):
            lo = smooth(cum[i] - half, cum[i] + half, s) if i else 1.0
            hi = 1 - smooth(cum[i + 1] - half, cum[i + 1] + half, s) if i < 3 else 1.0
            x = float(lo * hi)
            if x > 1e-3:
                w[bones[i]] = w.get(bones[i], 0) + x
        # gờ khớp: mu ngón phồng ở khớp, lòng ngón thắt nếp
        knuckle = float(sum(np.exp(-((s - cum[i]) / 0.0045) ** 2) for i in (2, 3)))
        bulge = lambda th, kk=knuckle: kk * (0.13 * max(0.0, np.cos(th)) - 0.07 * max(0.0, -np.cos(th)))
        rings.append((c, n, side, rad * 0.95, rad, w, s / total, bulge))
    tube(m, rings, 12, G_FINGER[f], GLOVE)
    # đệm mu đốt gần và đốt giữa
    for i, (a, b) in enumerate(((p1, p2), (p2, p3))):
        t = norm(b - a)
        n = back_of(f, i, t)
        rad = (RADII[f][i] + RADII[f][i + 1]) / 2
        pad(m, a + (b - a) * 0.5 + n * rad * 0.82, n, t, np.linalg.norm(b - a) * 0.34, rad * 0.68, 0.0028 if i == 0 else 0.0022,
            {f"{f}_0{i + 1}": 1.0}, G_ARMOR, GLOVE, seg=8)


def palm(m):
    # (y, tâm x, tâm z, nửa dày, nửa rộng)
    st = [(0.915, 0.1935, 0.0194, 0.0215, 0.0265), (0.895, 0.1935, 0.0194, 0.021, 0.027), (0.876, 0.1935, 0.019, 0.0195, 0.0275),
          (0.856, 0.1935, 0.018, 0.0195, 0.033), (0.832, 0.194, 0.013, 0.02, 0.040), (0.808, 0.195, 0.008, 0.019, 0.0435),
          (0.785, 0.196, 0.006, 0.0165, 0.044), (0.768, 0.1965, 0.006, 0.0145, 0.042), (0.756, 0.196, 0.006, 0.0105, 0.036)]
    rings = []
    top, bot = st[0][0], st[-1][0]
    for y, x, z, rx, rz in st:
        h = float(smooth(0.866, 0.905, y))
        w = {"hand": 1 - h, "fore": h} if h > 0 else {"hand": 1.0}
        rings.append((v(x, y, z), v(1, 0, 0), v(0, 0, 1), rx, rz, w, (y - bot) / (top - bot), None))
    tube(m, rings, 24, G_PALM, GLOVE)
    # tấm bảo vệ đốt ngón: 4 vòm cứng trên khớp gốc + gờ nối
    for f in FINGERS[1:]:
        p1 = JOINTS[f][0]
        pad(m, v(0.2055 if f != "pinky" else 0.202, p1[1] + 0.008, p1[2] * 0.97), v(1, 0.12, 0), v(0, -1, 0),
            0.0135, 0.0088 if f != "pinky" else 0.0078, 0.0072, {"hand": 1.0}, G_ARMOR, GLOVE, seg=12)
    pad(m, v(0.208, 0.796, 0.004), v(1, 0.06, 0), v(0, 0, 1), 0.039, 0.0075, 0.0042, {"hand": 1.0}, G_ARMOR, GLOVE, seg=16)
    # miếng da đệm gót lòng bàn tay
    pad(m, v(0.176, 0.842, 0.006), v(-1, 0, 0), v(0, -1, 0), 0.022, 0.019, 0.0035, {"hand": 1.0}, G_STRAP, GLOVE)
    # đai cổ tay (khoá dán) trên mu, ngay dưới viền tay áo
    pad(m, v(0.2135, 0.884, 0.019), v(1, 0, 0), v(0, 0, 1), 0.021, 0.0095, 0.0045, {"hand": 0.85, "fore": 0.15}, G_STRAP, GLOVE)


def sleeve_weights(y):
    u = float(smooth(ELBOW[1] - 0.055, ELBOW[1] + 0.055, y))
    if u <= 0:
        return {"fore": 1.0}
    return {"upper": 1.0} if u >= 1 else {"fore": 1 - u, "upper": u}


def sleeve(m):
    end = ELBOW[1] + UPPER_LEN
    bottom = 0.894

    # nếp dồn ở cổ tay và khuỷu: gờ lệch pha theo góc để không thành vòng đều
    def wrinkle(y):
        wr = np.exp(-((y - 0.958) / 0.033) ** 2)
        el = np.exp(-((y - ELBOW[1]) / 0.07) ** 2)

        def f(th):
            a = wr * 0.075 * np.sin((y - 0.9) * 250 + 2.1 * np.sin(th) + 1.3 * np.sin(2 * th))
            b = el * 0.065 * np.sin((y - ELBOW[1]) * 170 + 2.6 * np.sin(th + 0.7)) * (0.6 - 0.4 * np.cos(th))
            return a + b + 0.018 * np.sin(y * 61 + 3 * th) * np.sin(y * 23 - 2 * th)
        return f

    ys = list(np.linspace(bottom + 0.016, 1.02, 15)) + list(np.linspace(1.03, 1.225, 20)) + list(np.linspace(1.245, end - 0.02, 7)) + [end - 0.006, end]
    prof_y = [bottom, 0.93, 0.965, 1.03, 1.09, ELBOW[1], 1.20, 1.30, end - 0.02, end]
    prof_r = [0.032, 0.0355, 0.0415, 0.0455, 0.0485, 0.0505, 0.052, 0.057, 0.058, 0.035]
    rings = []
    # lòng tay áo gấp vào trong: nhìn từ phía bàn tay không thấy lỗ rỗng
    for y, rr in ((bottom + 0.022, 0.0262), (bottom + 0.004, 0.0285), (bottom, 0.0325)):
        rings.append((v(WRIST[0], y, WRIST[2]), v(1, 0, 0), v(0, 0, 1), rr * 0.86, rr, {"fore": 1.0}, 0.0, None))
    for y in ys:
        rr = float(np.interp(y, prof_y, prof_r))
        flat = float(np.interp(y, [bottom, 1.02], [0.86, 0.97]))
        rings.append((v(WRIST[0], y, WRIST[2]), v(1, 0, 0), v(0, 0, 1), rr * flat, rr, sleeve_weights(y), (y - bottom) / (end - bottom), wrinkle(y)))
    tube(m, rings, 28, S_TUBE, SLEEVE, caps=(False, True))
    # viền cổ tay (bo) nổi trên ống
    band = []
    for i, (y, rr) in enumerate(((bottom + 0.001, 0.0335), (bottom + 0.004, 0.0372), (bottom + 0.022, 0.0385), (bottom + 0.027, 0.0352))):
        band.append((v(WRIST[0], y, WRIST[2]), v(1, 0, 0), v(0, 0, 1), rr * 0.87, rr, {"fore": 1.0}, i / 3, None))
    tube(m, band, 28, S_BAND, SLEEVE, caps=(False, False))
    # dây siết cổ tay + khuy
    pad(m, v(WRIST[0] + 0.0338, bottom + 0.015, WRIST[2] - 0.004), v(1, 0, 0), v(0, 0, 1), 0.024, 0.0092, 0.0042, {"fore": 1.0}, S_TAB, SLEEVE)
    pad(m, v(WRIST[0] + 0.0375, bottom + 0.015, WRIST[2] + 0.012), v(1, 0, 0), v(0, 0, 1), 0.0065, 0.0065, 0.0038, {"fore": 1.0}, S_BUTTON, SLEEVE)


def build_side():
    m = Mesh()
    palm(m)
    for f in FINGERS:
        finger(m, f)
    sleeve(m)
    return m


# ---------------------------------------------------------------- texture
def vnoise(x, y, px, py, seed):
    """Nhiễu giá trị, lặp theo chu kỳ (px, py) ô."""
    x0, y0 = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
    fx, fy = x - x0, y - y0
    fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)

    def h(a, b):
        n = ((a % px) * 374761393 + (b % py) * 668265263 + seed * 2147483647) & 0xFFFFFFFF
        n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
        return ((n ^ (n >> 16)) & 0xFFFFFF) / 16777215.0

    a = h(x0, y0) * (1 - fx) + h(x0 + 1, y0) * fx
    b = h(x0, y0 + 1) * (1 - fx) + h(x0 + 1, y0 + 1) * fx
    return a * (1 - fy) + b * fy


def fbm(u, v_, cu, cv, seed, octaves=3):
    s, amp, tot = 0.0, 0.55, 0.0
    for o in range(octaves):
        a, b = cu << o, cv << o
        s = s + amp * vnoise(u * a, v_ * b, a, b, seed + o * 31)
        tot += amp
        amp *= 0.45
    return s / tot


def grid(rect):
    """Lát cắt ảnh của ô và toạ độ (a, b) ∈ [0,1] trong ô (hàng 0 của mảng là v = 0)."""
    u0, v0, u1, v1 = (int(round(k * SIZE)) for k in rect)
    a, b = np.meshgrid((np.arange(u1 - u0) + 0.5) / (u1 - u0), (np.arange(v1 - v0) + 0.5) / (v1 - v0))
    return (slice(v0, v1), slice(u0, u1)), a, b


def line(d, width):
    return np.exp(-(d / width) ** 2)


def stitch(across, along, width=0.0007, pitch=0.0048):
    """Đường chỉ đứt đoạn: across = khoảng cách (m) tới đường, along = toạ độ dọc (m)."""
    return line(across, width) * (np.mod(along, pitch) < pitch * 0.62)


def write_png(path, rgba):
    """rgba float [h,w,3|4], hàng 0 = đáy ảnh."""
    a = (np.clip(rgba[::-1], 0, 1) * 255 + 0.5).astype(np.uint8)
    h, w, c = a.shape
    raw = b"".join(b"\x00" + a[y].tobytes() for y in range(h))
    chunk = lambda t, d: struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2 if c == 3 else 6, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def normal_map(height, mpp_u, mpp_v):
    """height (m) → normal tiếp tuyến (+Y theo v) với số mét trên điểm ảnh riêng của từng ô."""
    dv, du = np.gradient(height)
    n = np.stack([-du / mpp_u, -dv / mpp_v, np.ones_like(height)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5


DUST = np.array((0.30, 0.22, 0.14))
GLOVE_COLORS = {  # vải mu, da lòng, đệm cứng, chỉ
    "blue": ((0.17, 0.20, 0.12), (0.10, 0.11, 0.08), (0.07, 0.085, 0.06), (0.30, 0.33, 0.22)),
    "red": ((0.70, 0.57, 0.39), (0.45, 0.34, 0.22), (0.36, 0.29, 0.20), (0.82, 0.72, 0.54)),
}


def glove_textures():
    col = {k: np.zeros((SIZE, SIZE, 3)) for k in GLOVE_COLORS}
    smoothness = np.zeros((SIZE, SIZE))
    nrm = np.zeros((SIZE, SIZE, 3))
    nrm[:] = (0.5, 0.5, 1.0)

    def paint(rect, W, H, kind):
        """W = chu vi (m), H = chiều dài (m) mà ô phủ."""
        sl, a, b = grid(rect)
        th = (a - 0.5) * 2 * np.pi  # 0 = mu, ±π = lòng
        x, s = a * W, b * H
        grain = fbm(a, b, 90, 90, 5, 2)
        weave = np.sin(x * 2 * np.pi / 0.0021) * np.sin(s * 2 * np.pi / 0.0021)
        pores = fbm(a, b, 48, 48, 17)
        if kind in ("finger", "palm"):
            over = (np.abs(th) - np.pi / 2) * W / (2 * np.pi)  # > 0 ở phía lòng (m)
            seam = np.abs(over)
            palm_side = smooth(-0.001, 0.001, over)
            if kind == "finger":  # da bọc đầu ngón cả hai mặt
                palm_side = np.maximum(palm_side, smooth(H - 0.0215, H - 0.0195, s))
                st = np.maximum(stitch(seam - 0.0016, s), stitch(np.abs(s - (H - 0.022)), x))
                groove = line(seam, 0.0008) + line(np.abs(s - (H - 0.0205)), 0.0009)
            else:
                centre = np.abs(th) * W / (2 * np.pi)
                st = np.maximum.reduce([stitch(seam - 0.0018, s), stitch(np.abs(centre - 0.019), s) * (s < H * 0.6),
                                        stitch(np.abs(s - 0.052), x)])
                creases = (line(np.abs(s - 0.040 - 0.012 * np.sin(th * 1.7)), 0.0014) + line(np.abs(s - 0.072 - 0.008 * np.sin(th * 2.3 + 1)), 0.0012)) * palm_side
                groove = line(seam, 0.0008) + 0.7 * creases
            h = (1 - palm_side) * (weave * 0.00010 + (grain - 0.5) * 0.00012) + palm_side * ((pores - 0.5) * 0.00022 + (grain - 0.5) * 0.00010)
            h += -0.00045 * np.clip(groove, 0, 1) + 0.00030 * st
            sm = 0.07 + palm_side * 0.27 + (grain - 0.5) * 0.05
            tone = 1 + (grain - 0.5) * 0.14 + (pores - 0.5) * 0.10 * palm_side + weave * 0.05 * (1 - palm_side) - 0.22 * np.clip(groove, 0, 1)
            for k, (fab, lea, arm, thr) in GLOVE_COLORS.items():
                c = np.array(fab) * (1 - palm_side[..., None]) + np.array(lea) * palm_side[..., None]
                c = c * tone[..., None]
                col[k][sl] = c * (1 - st[..., None]) + np.array(thr) * st[..., None]
        else:
            r = np.hypot(a - 0.5, b - 0.5) * 2
            ang = np.arctan2(b - 0.5, a - 0.5)
            if kind == "armor":
                h = -0.0004 * line(np.abs(r - 0.62), 0.04) + (pores - 0.5) * 0.00010
                sm = 0.36 + (grain - 0.5) * 0.08
                tone = 1 + (grain - 0.5) * 0.10 + 0.35 * line(np.abs(r - 0.7), 0.06)
                for k, (fab, lea, arm, thr) in GLOVE_COLORS.items():
                    col[k][sl] = np.array(arm) * tone[..., None]
            elif kind == "strap":
                st = stitch(np.abs(r - 0.82) * 0.014, ang * 0.014, 0.0006, 0.0042)
                h = weave * 0.00012 + 0.00028 * st
                sm = 0.14 + (grain - 0.5) * 0.05
                tone = 1 + (grain - 0.5) * 0.14 + weave * 0.07
                for k, (fab, lea, arm, thr) in GLOVE_COLORS.items():
                    col[k][sl] = np.array(lea) * 1.12 * tone[..., None] * (1 - st[..., None]) + np.array(thr) * st[..., None]
            else:  # cổ găng: vải chun có gân
                rib = np.sin(x * 2 * np.pi / 0.0045)
                h = rib * 0.00022
                sm = np.full_like(a, 0.08)
                tone = 1 + rib * 0.08 + (grain - 0.5) * 0.12
                for k, (fab, lea, arm, thr) in GLOVE_COLORS.items():
                    col[k][sl] = np.array(fab) * 0.8 * tone[..., None]
        smoothness[sl] = sm
        nrm[sl] = normal_map(h, W / a.shape[1], H / a.shape[0])

    for f in FINGERS:
        paint(G_FINGER[f], 2 * np.pi * RADII[f][1], FINGER_LEN[f], "finger")
    paint(G_PALM, 0.21, 0.16, "palm")
    paint(G_CUFF, 0.17, 0.035, "cuff")
    paint(G_ARMOR, 0.03, 0.02, "armor")
    paint(G_STRAP, 0.04, 0.025, "strap")

    # bám bẩn nhẹ: bụi đất loang
    u, w_ = np.meshgrid((np.arange(SIZE) + 0.5) / SIZE, (np.arange(SIZE) + 0.5) / SIZE)
    dirt = smooth(0.55, 0.85, fbm(u, w_, 14, 14, 91, 4)) * 0.30
    for k in col:
        col[k] = col[k] * (1 - dirt[..., None]) + DUST * dirt[..., None]
        write_png(f"{TEXDIR}/fp_glove_{k}_albedo.png", col[k])
    write_png(f"{TEXDIR}/fp_glove_albedo.png", col["blue"][::2, ::2])
    write_png(f"{TEXDIR}/fp_glove_normal.png", nrm)
    mask = np.zeros((SIZE, SIZE, 4))
    mask[..., 3] = np.clip(smoothness * (1 - dirt), 0, 1)
    write_png(f"{TEXDIR}/fp_glove_mask.png", mask[::2, ::2])


def rgb(h):
    return ((h >> 16 & 255) / 255, (h >> 8 & 255) / 255, (h & 255) / 255)


# Cùng bảng màu với SoldierLookBake (quân phục lính nhìn từ ngoài): base, A, B, C, D, ngưỡng D, camo ô vuông.
PALETTES = {
    "blue": ((0.22, 0.26, 0.15), (0.14, 0.18, 0.09), (0.24, 0.20, 0.12), (0.07, 0.09, 0.06), None, 2.0, False),
    "red": ((0.76, 0.65, 0.47), (0.66, 0.52, 0.35), (0.56, 0.42, 0.28), (0.86, 0.78, 0.60), None, 2.0, False),
    "desert": (rgb(0xcdb88c), rgb(0xb39468), rgb(0x8f7253), rgb(0xe2d3ae), None, 2.0, False),
    "urban": (rgb(0x8e9196), rgb(0xb9bbbd), rgb(0x5f6368), rgb(0x2f3236), None, 2.0, False),
    "digital": (rgb(0x7b7a52), rgb(0x565c38), rgb(0x6d5a3e), rgb(0x2c2f22), None, 2.0, True),
    "snow": (rgb(0xe9ecef), rgb(0xc3c8cd), rgb(0x8f959b), rgb(0xf7f9fa), None, 2.0, False),
    "ghillie": ((0.33, 0.36, 0.22), (0.24, 0.30, 0.15), (0.38, 0.32, 0.20), (0.16, 0.18, 0.11), None, 2.0, False),
}


def camo(p, u, w_):
    """u quanh ống (lặp), w_ dọc ống; mảng ~12 cm, cùng cỡ với quân phục nhìn từ ngoài."""
    base, A, B, C, D, dcut, pixel = p
    cu, cv = 2, 5
    if pixel:
        u = (np.floor(u * 72) + 0.5) / 72
        w_ = (np.floor(w_ * 144) + 0.5) / 144
    wu = u + 0.07 * (fbm(u, w_, cu, cv, 501) - 0.5)
    wv = w_ + 0.035 * (fbm(u, w_, cu, cv, 733) - 0.5)
    wu, wv = (wu + 0.025 * (fbm(wu, wv, cu * 4, cv * 4, 811) - 0.5), wv + 0.012 * (fbm(wu, wv, cu * 4, cv * 4, 919) - 0.5))
    c = np.zeros(u.shape + (3,)) + np.array(base)

    def mix(to, f, cut):
        t = smooth(cut, cut + 0.02, f)[..., None]
        return c * (1 - t) + np.array(to) * t

    c = mix(A, fbm(wu, wv, cu, cv, 11), 0.53)
    c = mix(B, fbm(wu, wv, cu, cv, 37), 0.58)
    if D is not None:
        c = mix(D, fbm(wu, wv, cu, cv, 97), dcut)
    return mix(C, fbm(wu, wv, cu * 2, cv * 2, 71), 0.66)


def sleeve_textures():
    col = {k: np.zeros((SIZE, SIZE, 3)) for k in PALETTES}
    nrm = np.zeros((SIZE, SIZE, 3))
    nrm[:] = (0.5, 0.5, 1.0)
    bottom, end = 0.894, ELBOW[1] + UPPER_LEN
    LEN = end - bottom
    CIRC = 0.29

    def ripstop(x, s):
        return np.maximum(line(np.mod(x, 0.0065) - 0.00325, 0.0004), line(np.mod(s, 0.0065) - 0.00325, 0.0004))

    for rect, W, H, kind in ((S_TUBE, CIRC, LEN, "tube"), (S_BAND, 0.23, 0.033, "band"), (S_TAB, 0.05, 0.02, "tab"), (S_BUTTON, 0.014, 0.014, "button")):
        sl, a, b = grid(rect)
        th = (a - 0.5) * 2 * np.pi
        x, s = a * W, b * H
        grain = fbm(a, b, 180, 180, 7, 2)
        rs = ripstop(x, s)
        h = rs * 0.00018 + (grain - 0.5) * 0.00016
        shade = 1 + (grain - 0.5) * 0.14 - rs * 0.07
        thread = np.zeros_like(a)
        if kind == "tube":
            y = bottom + s
            warp = fbm(a, b, 6, 14, 201)
            # nếp dồn cổ tay (ngang, gãy khúc), nếp khuỷu (chéo), nếp rộng rải rác
            wr = np.exp(-((y - 0.962) / 0.038) ** 2)
            wrist = np.sin((y + 0.012 * np.sin(th * 2 + 6 * warp) + 0.014 * warp) * 2 * np.pi / 0.0215)
            el = np.exp(-((y - ELBOW[1]) / 0.075) ** 2)
            elbow = np.sin((y + 0.030 * np.sin(th + 0.7) + 0.022 * warp) * 2 * np.pi / 0.031)
            broad = np.sin((y + 0.05 * np.sin(th) + 0.06 * warp) * 2 * np.pi / 0.085)
            fold = wr * 0.0021 * np.sign(wrist) * np.abs(wrist) ** 1.6 + el * 0.0024 * np.sign(elbow) * np.abs(elbow) ** 1.6 + 0.0014 * broad * (0.5 + warp)
            h = h + fold
            under = (np.pi - np.abs(th)) * CIRC / (2 * np.pi)  # đường ráp dọc mặt lòng
            seam = np.abs(np.abs(th) - 1.25) * CIRC / (2 * np.pi)
            h = h - 0.0007 * line(under, 0.0012) - 0.0005 * line(seam, 0.0009)
            thread = np.maximum(stitch(under - 0.0032, s, 0.0006), stitch(seam - 0.0025, s, 0.0005))
            # miếng vá khuỷu mặt ngoài, may viền đôi
            px = th * CIRC / (2 * np.pi)
            py = y - (ELBOW[1] + 0.012)
            box = np.maximum(np.abs(px) - 0.036, np.abs(py) - 0.062)
            inside = smooth(0.001, -0.001, box)
            h = h + inside * 0.0011
            thread = np.maximum.reduce([thread, stitch(np.abs(box + 0.004), px + py, 0.0006), stitch(np.abs(box + 0.009), px + py, 0.0006)])
            shade = shade * (1 - 0.10 * inside) * (1 + np.clip(fold / 0.0025, -1, 1) * 0.16) * (1 - 0.25 * line(under, 0.0016) - 0.18 * line(seam, 0.0012))
        elif kind == "band":
            edge = np.minimum(s, H - s)
            thread = np.maximum(stitch(np.abs(s - 0.007), x, 0.0007), stitch(np.abs(s - H + 0.007), x, 0.0007))
            h = h + 0.0009 * smooth(0.0, 0.004, edge)
            shade = shade * 0.88 * (1 - 0.3 * line(edge, 0.002))
        elif kind == "tab":
            r = np.maximum(np.abs(a - 0.5), np.abs(b - 0.5)) * 2
            thread = stitch(np.abs(r - 0.72) * 0.012, x + s, 0.0006, 0.004)
            hook = (np.mod(x, 0.002) < 0.001) & (np.mod(s, 0.002) < 0.001)
            h = h + 0.00025 * hook
            shade = shade * (0.72 + 0.10 * hook)
        else:
            r = np.hypot(a - 0.5, b - 0.5) * 2
            hole = np.clip(sum(line(np.hypot(a - 0.5 - dx, b - 0.5), 0.06) for dx in (-0.12, 0.12)), 0, 1)
            h = 0.0006 * line(np.abs(r - 0.6), 0.14) - 0.0006 * hole
            shade = 0.42 + 0.14 * line(np.abs(r - 0.6), 0.14) - 0.2 * hole
        h = h + 0.00022 * thread
        nrm[sl] = normal_map(h, W / a.shape[1], H / a.shape[0])
        dirt = smooth(0.52, 0.86, fbm(a, b, 5, 13, 133, 4)) * 0.28
        if kind == "tube":
            dirt = np.maximum(dirt, 0.22 * np.exp(-((bottom + s - 0.91) / 0.04) ** 2) * fbm(a, b, 24, 60, 55))
        for k, p in PALETTES.items():
            if kind == "tube":
                c = camo(p, a, b)
            elif kind == "button":
                c = np.zeros(a.shape + (3,)) + np.array(p[1])
            else:
                c = camo(p, a * W / CIRC, b * H / LEN + (0.31 if kind == "tab" else 0.67))
            c = c * shade[..., None]
            c = c * (1 - 0.35 * thread[..., None]) + np.array(p[0]) * 1.15 * 0.35 * thread[..., None]
            col[k][sl] = c * (1 - dirt[..., None]) + DUST * dirt[..., None]
    for k in col:
        write_png(f"{TEXDIR}/sleeve_{k}_albedo.png", col[k])
    write_png(f"{TEXDIR}/sleeve_fp_albedo.png", col["blue"][::2, ::2])
    write_png(f"{TEXDIR}/sleeve_fp_normal.png", nrm)


# ---------------------------------------------------------------- Blender
def bl(p):
    return mathutils.Vector((p[0], -p[2], p[1]))


def export():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.name = "Scene"
    side = build_side()

    joints = {}
    for S, sx, k in (("L", 1, 0), ("R", -1, 1)):
        mir = v(sx, 1, 1)
        for name, p in (("fore", ELBOW), ("upper", ELBOW), ("hand", WRIST)):
            joints[f"{name}_{S}"] = (p * mir, None)
        for f in FINGERS:
            for i in range(3):
                joints[f"{f}_0{i + 1}_{S}"] = (JOINTS[f][i] * mir, norm(v(*AXES[f][i][k])))

    arm = bpy.data.armatures.new("arms")
    rig = bpy.data.objects.new("arms", arm)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for name, (p, axis) in joints.items():
        eb = arm.edit_bones.new(name)
        eb.head = bl(p)
        eb.tail = bl(p + (v(0, 0.08, 0) if axis is None else axis * 0.015))
        eb.roll = 0
    bpy.ops.object.mode_set(mode="OBJECT")

    verts, weights, faces, uvs, mats = [], [], [], [], []
    for S, sx in (("L", 1), ("R", -1)):
        n0 = len(verts)
        verts += [p * v(sx, 1, 1) for p in side.P]
        weights += [{f"{k}_{S}": x for k, x in w.items()} for w in side.W]
        for f, uv, mat in zip(side.F, side.UV, side.M):
            faces.append([n0 + i for i in (f if sx > 0 else f[::-1])])
            uvs.append(uv if sx > 0 else uv[::-1])
            mats.append(mat)

    me = bpy.data.meshes.new("soldier_arms")
    me.from_pydata([bl(p) for p in verts], [], faces)
    layer = me.uv_layers.new(name="UVMap")
    k = 0
    for uv in uvs:
        for c in uv:
            layer.data[k].uv = c
            k += 1
    for mat_name, tex in (("FpGlove", "fp_glove_albedo.png"), ("Soldier_Sleeve_fp", "sleeve_fp_albedo.png")):
        mat = bpy.data.materials.new(mat_name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes["Principled BSDF"]
        bsdf.inputs["Roughness"].default_value = 0.85
        bsdf.inputs["Metallic"].default_value = 0.0
        node = mat.node_tree.nodes.new("ShaderNodeTexImage")
        node.image = bpy.data.images.load(os.path.abspath(f"{TEXDIR}/{tex}"))
        mat.node_tree.links.new(node.outputs["Color"], bsdf.inputs["Base Color"])
        me.materials.append(mat)
    for poly, mat in zip(me.polygons, mats):
        poly.material_index = mat
        poly.use_smooth = True
    obj = bpy.data.objects.new("soldier_arms", me)
    bpy.context.scene.collection.objects.link(obj)

    # pháp tuyến quay ra ngoài trên từng vỏ
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()

    groups = {n: obj.vertex_groups.new(name=n) for n in joints}
    for i, w in enumerate(weights):
        total = sum(w.values())
        for n, x in w.items():
            groups[n].add([i], float(x / total), "REPLACE")
    obj.parent = rig
    obj.modifiers.new("Armature", "ARMATURE").object = rig

    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    print("tris:", tris, "verts:", len(me.vertices), "bones:", len(joints))
    assert tris <= 14000, "quá ngân sách 14k tam giác"
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.gltf(filepath=OUT, export_format="GLB", use_selection=True, export_skins=True, export_animations=False,
                              export_morph=False, export_yup=True, export_image_format="AUTO", export_apply=False)
    print("saved", OUT)


os.makedirs(TEXDIR, exist_ok=True)
build_side()  # điền FINGER_LEN cho texture
glove_textures()
sleeve_textures()
export()

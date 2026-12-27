# Dựng tài nguyên ba địa danh Điện Biên (hầm Đờ Cát, đồi A1, sân bay Mường Thanh) và ảnh xem thử.
#   Blender -b --disable-autoexec --python scripts/blender/landmarks.py -- [thư_mục_ảnh_xem_thử]
# Lưới ghi ở hệ cục bộ Unity của khối va chạm (y lên, gốc ở tâm khối) để khớp đúng khối server đang dùng.
import bpy, json, math, os, random, struct, sys
import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "apps/unity/Assets/Scripts/Map/LandmarkArt/Resources/Landmarks")
MAP = os.path.join(ROOT, "apps/unity/Assets/StreamingAssets/Maps/dienbien_1/placements.json")
os.makedirs(OUT, exist_ok=True)
random.seed(1954)

# Thứ tự khớp LandmarkDress.Slot.
TIN, ARMOUR, DARK, DRUM, WOOD, EARTH = range(6)


class Mesh:
    def __init__(self):
        self.v = [[] for _ in range(6)]
        self.i = [[] for _ in range(6)]

    def poly(self, slot, pts, out, scale=1.0):
        """Đa giác lồi; `out` là hướng ra ngoài (để chọn chiều mặt kiểu Unity)."""
        p = [np.array(q, float) for q in pts]
        n = np.zeros(3)
        for k in range(1, len(p) - 1):
            n += np.cross(p[k] - p[0], p[k + 1] - p[0])
        if np.linalg.norm(n) < 1e-9:
            return
        if np.dot(n, out) < 0:
            p.reverse()
            n = -n
        n = n / np.linalg.norm(n)
        axis = int(np.argmax(np.abs(n)))
        a, b = [(2, 1), (0, 2), (0, 1)][axis]
        base = len(self.v[slot])
        for q in p:
            self.v[slot].append((*q, *n, q[a] / scale, q[b] / scale))
        for k in range(1, len(p) - 1):
            self.i[slot] += [base, base + k, base + k + 1]

    def prism(self, slot, ring_a, ring_b, caps=True, scale=1.0):
        """Vỏ nối hai vòng điểm cùng số đỉnh (lồi), bịt hai đầu."""
        a = [np.array(q, float) for q in ring_a]
        b = [np.array(q, float) for q in ring_b]
        mid = (sum(a) + sum(b)) / (2 * len(a))
        for k in range(len(a)):
            j = (k + 1) % len(a)
            face = [a[k], a[j], b[j], b[k]]
            self.poly(slot, face, sum(face) / 4 - mid, scale)
        if caps:
            for r in (a, b):
                self.poly(slot, r, sum(r) / len(r) - mid, scale)

    def box(self, slot, c, s, scale=1.0):
        x, y, z = c
        w, h, d = s[0] / 2, s[1] / 2, s[2] / 2
        self.prism(slot, [(x - w, y - h, z - d), (x + w, y - h, z - d), (x + w, y + h, z - d), (x - w, y + h, z - d)],
                   [(x - w, y - h, z + d), (x + w, y - h, z + d), (x + w, y + h, z + d), (x - w, y + h, z + d)], scale=scale)

    def cyl(self, slot, a, b, r, sides=8, r2=None, scale=1.0, caps=True):
        a, b = np.array(a, float), np.array(b, float)
        d = (b - a) / np.linalg.norm(b - a)
        u = np.cross(d, (0, 1, 0) if abs(d[1]) < 0.9 else (1, 0, 0))
        u /= np.linalg.norm(u)
        v = np.cross(d, u)
        ring = lambda c, rr: [c + rr * (math.cos(t) * u + math.sin(t) * v) for t in np.arange(sides) * 2 * math.pi / sides]
        self.prism(slot, ring(a, r), ring(b, r if r2 is None else r2), caps, scale)

    def tris(self):
        return sum(len(i) for i in self.i) // 3

    def save(self, name):
        with open(os.path.join(OUT, name + ".bytes"), "wb") as f:
            used = [s for s in range(6) if self.i[s]]
            f.write(b"TTLM" + struct.pack("<i", len(used)))
            for s in used:
                f.write(struct.pack("<ii", s, len(self.v[s])))
                f.write(np.array(self.v[s], "<f4").tobytes())
                f.write(struct.pack("<i", len(self.i[s])))
                f.write(np.array(self.i[s], "<i4").tobytes())


# ---------------------------------------------------------------- hầm Đờ Cát: tôn lượn sóng
def tin_box(w, h, d, round_r):
    """Khối w×h×d thành tôn gợn sóng (gợn lõm vào ≤ 5 cm); round_r > 0: hai mép trên bo tròn như mái vòm."""
    m = Mesh()
    along_x = w >= d
    length, width = (w, d) if along_x else (d, w)
    r = min(round_r, h, width / 2)
    # Tiết diện (ngang, cao) kèm pháp tuyến vào trong.
    prof = [(-width / 2, -h / 2)]
    if r > 0:
        for k in range(7):
            t = math.pi - k * math.pi / 12
            prof.append((-width / 2 + r + r * math.cos(t), h / 2 - r + r * math.sin(t)))
        for k in range(7):
            t = math.pi / 2 - k * math.pi / 12
            prof.append((width / 2 - r + r * math.cos(t), h / 2 - r + r * math.sin(t)))
    else:
        prof += [(-width / 2, h / 2), (width / 2, h / 2)]
    prof.append((width / 2, -h / 2))
    inward = []
    for k, (p, q) in enumerate(prof):
        a, b = np.array(prof[k - 1]), np.array(prof[(k + 1) % len(prof)])
        t = b - a
        n = np.array((t[1], -t[0])) / np.linalg.norm(t)
        if np.dot(n, -np.array((p, q))) < 0:
            n = -n
        inward.append(n)
    steps = max(4, round(length / 0.15))
    wave = 0.6
    rings = []
    for s in range(steps + 1):
        u = -length / 2 + length * s / steps
        depth = 0.05 * (0.5 - 0.5 * math.cos(2 * math.pi * u / wave))
        ring = []
        for (p, q), n in zip(prof, inward):
            a, b = p + n[0] * depth, q + n[1] * depth
            ring.append(np.array((u, b, a) if along_x else (a, b, u)))
        rings.append(ring)
    for s in range(steps):
        for k in range(len(prof)):
            j = (k + 1) % len(prof)
            face = [rings[s][k], rings[s][j], rings[s + 1][j], rings[s + 1][k]]
            mid = -(inward[k] + inward[j])
            out = (0, mid[1], mid[0]) if along_x else (mid[0], mid[1], 0)
            if k == len(prof) - 1:
                out = (0, -1, 0)
            m.poly(TIN, face, np.array(out, float), 2.0)
    for ring, sign in ((rings[0], -1), (rings[-1], 1)):
        m.poly(TIN, ring, (sign, 0, 0) if along_x else (0, 0, sign), 2.0)
    return m


def portal():
    """Hai trụ tôn ốp mép cửa hầm (cửa rộng 4 m, cao 3 m). Gốc: giữa ngưỡng cửa, mặt ngoài tường; nhô ra −z."""
    m = Mesh()
    for side in (-1, 1):
        m.box(TIN, (side * 2.12, 1.5, -0.06), (0.24, 3.0, 0.12), 2.0)
        for k in range(9):  # mép tôn gợn
            m.box(DARK, (side * 2.12, 0.2 + k * 0.33, -0.125), (0.26, 0.05, 0.02))
    return m


def arches():
    """Ba đầu vòm tôn trên diềm mái: nằm trọn trong chiều cao lớp mái (y 0..0,6), nhô ra −z 12 cm."""
    m = Mesh()
    n = 16
    for cx in (-6.0, 0.0, 6.0):
        pt = lambda k, lift: (cx + (-2.9 + 5.8 * k / n) * (1 - lift * 0.3), 0.02 + lift + (0.44 - lift) * math.sin(math.pi * k / n) ** 0.7)
        for k in range(n):
            z = -0.12 if k % 2 else -0.09
            a0, a1, b0, b1 = pt(k, 0.0), pt(k + 1, 0.0), pt(k, 0.16), pt(k + 1, 0.16)
            m.prism(TIN, [(a0[0], a0[1], z), (a1[0], a1[1], z), (b1[0], b1[1], z), (b0[0], b0[1], z)],
                    [(a0[0], a0[1], 0), (a1[0], a1[1], 0), (b1[0], b1[1], 0), (b0[0], b0[1], 0)], scale=2.0)
            m.poly(DARK, [(a0[0], 0.02, -0.06), (a1[0], 0.02, -0.06), (a1[0], a1[1], -0.06), (a0[0], a0[1], -0.06)], (0, 0, -1))
    return m


def antenna():
    m = Mesh()
    m.cyl(DARK, (0, 0, 0), (0, 2.6, 0), 0.05, 6)
    m.cyl(DARK, (0, 2.6, 0), (0, 5.6, 0), 0.028, 6)
    for y, w in ((3.4, 0.9), (4.3, 0.65), (5.2, 0.4)):
        m.cyl(DARK, (-w, y, 0), (w, y, 0), 0.018, 4)
    for x, z in ((2.4, 0), (-1.2, 2.0), (-1.2, -2.0)):
        m.cyl(DARK, (0, 4.3, 0), (x, 0, z), 0.008, 3, caps=False)
    return m


# ---------------------------------------------------------------- ụ thùng dầu (thay tường bao cát của sân bay)
def drum_wall(w, h, d):
    m = Mesh()
    along_x = w >= d
    length, width = (w, d) if along_x else (d, w)
    n = max(1, round(length / width))
    step = length / n
    tier = h / 2
    at = lambda u, y, v: (u, y, v) if along_x else (v, y, u)
    for level in range(2):
        for k in range(n):
            u = -length / 2 + step * (k + 0.5)
            y0 = -h / 2 + tier * level

            def ring(y, shrink):
                pts = []
                for s in range(16):
                    t = 2 * math.pi * s / 16
                    c, si = math.cos(t), math.sin(t)
                    # Siêu elip bậc 4: nhìn vẫn là thùng, góc hụt ≤ 11 cm so với khối va chạm.
                    pts.append(at(u + (step / 2 - shrink) * math.copysign(math.sqrt(abs(c)), c), y,
                                  (width / 2 - shrink) * math.copysign(math.sqrt(abs(si)), si)))
                return pts
            cuts = [(0, 0.0), (0.07, 0.035), (0.32, 0.035), (0.35, 0.0), (0.38, 0.035), (0.62, 0.035), (0.65, 0.0), (0.68, 0.035), (0.93, 0.035), (1, 0.0)]
            rings = [ring(y0 + tier * f * 0.985, s) for f, s in cuts]
            for a, b in zip(rings, rings[1:]):
                m.prism(DRUM, a, b, caps=False)
            top = ring(y0 + tier * 0.95, 0.05)
            m.poly(EARTH if level == 1 else DARK, top, (0, 1, 0))
            m.poly(DARK, ring(y0 + 0.01, 0.02), (0, -1, 0))
    # Lõi tối bịt khe giữa các thùng để không nhìn xuyên được qua tường đặc.
    m.box(DARK, (0, -0.03, 0), at(length - 0.3, h - 0.12, width - 0.28) if along_x else (width - 0.28, h - 0.12, length - 0.3))
    return m


# ---------------------------------------------------------------- cây gãy, ván sắt cong
def stump(height, r):
    """Thân gãy toác: chỉ mảnh (bán kính ≤ 14 cm) vì không có vật cản."""
    m = Mesh()
    lean = random.uniform(-0.08, 0.08)
    m.cyl(WOOD, (0, -0.15, 0), (lean, height, 0), r, 7, r * 0.75, caps=False)
    for s in range(5):
        t = 2 * math.pi * s / 5
        base = [(lean + r * 0.75 * math.cos(t + a), height, r * 0.75 * math.sin(t + a)) for a in (-0.6, 0.6)]
        tip = (lean + r * 0.4 * math.cos(t), height + random.uniform(0.1, 0.4), r * 0.4 * math.sin(t))
        m.poly(WOOD, base + [tip], (math.cos(t), 0.2, math.sin(t)))
        m.poly(DARK, base + [tip], (-math.cos(t), -0.2, -math.sin(t)))
    for _ in range(2):
        y = random.uniform(0.35, 0.8) * height
        t = random.uniform(0, 6.28)
        m.cyl(WOOD, (lean * y / height, y, 0), (lean + 0.4 * math.cos(t), y + 0.25, 0.4 * math.sin(t)), 0.035, 5, 0.012)
    return m


def fallen_log():
    m = Mesh()
    m.cyl(WOOD, (-1.4, 0.06, 0), (1.2, 0.05, 0.15), 0.08, 7, 0.055)
    m.cyl(WOOD, (0.2, 0.05, 0.08), (0.8, 0.04, 0.7), 0.035, 5, 0.015)
    m.cyl(WOOD, (-0.6, 0.05, 0.03), (-1.0, 0.03, -0.5), 0.03, 5, 0.012)
    return m


def bent_planks():
    """Vài tấm ghi sắt bật khỏi mặt đường băng, cong vênh (cao ≤ 14 cm)."""
    m = Mesh()
    for p in range(4):
        ang = random.uniform(-0.5, 0.5)
        ox, oz = random.uniform(-0.9, 0.9), p * 0.5 - 0.8 + random.uniform(-0.1, 0.1)
        c, s = math.cos(ang), math.sin(ang)
        lift = random.uniform(0.05, 0.085)
        sec = []
        for k in range(9):
            x = -1.5 + 3.0 * k / 8
            y = 0.02 + lift * max(0, (k - 3) / 5) ** 2 + random.uniform(0, 0.012)
            sec.append((x, y))
        at = lambda x, y, z: (ox + x * c - z * s, y, oz + x * s + z * c)
        for (x0, y0), (x1, y1) in zip(sec, sec[1:]):
            twist = 0.02 if x1 > 0 else 0
            face = [at(x0, y0, -0.19), at(x1, y1, -0.19), at(x1, y1 + twist, 0.19), at(x0, y0, 0.19)]
            m.poly(TIN, face, (0, 1, 0))
            for hz in (-0.1, 0, 0.1):  # lỗ đục
                xm, ym = (x0 + x1) / 2, (y0 + y1) / 2 + 0.006 + twist * (hz + 0.19) / 0.38
                m.poly(DARK, [at(xm - 0.07, ym, hz - 0.028), at(xm + 0.07, ym, hz - 0.028), at(xm + 0.07, ym, hz + 0.028), at(xm - 0.07, ym, hz + 0.028)], (0, 1, 0))
    return m


# ---------------------------------------------------------------- ảnh bề mặt
def noise(h, w, cells, seed):
    rng = np.random.default_rng(seed)
    g = rng.random((cells + 1, cells + 1))
    g[-1], g[:, -1] = g[0], g[:, 0]  # lặp liền mép
    y, x = np.linspace(0, cells, h, False), np.linspace(0, cells, w, False)
    yi, xi = y.astype(int), x.astype(int)
    fy, fx = y - yi, x - xi
    fy, fx = fy * fy * (3 - 2 * fy), fx * fx * (3 - 2 * fx)
    a = g[yi][:, xi] * (1 - fx) + g[yi][:, xi + 1] * fx
    b = g[yi + 1][:, xi] * (1 - fx) + g[yi + 1][:, xi + 1] * fx
    return a * (1 - fy[:, None]) + b * fy[:, None]


def fbm(h, w, cells, seed):
    return sum(noise(h, w, cells * 2 ** k, seed + k) / 2 ** k for k in range(4)) / 1.875


def mix(img, color, t):
    t = np.clip(t, 0, 1)[..., None]
    return img * (1 - t) + np.array(color) / 255 * t


def flat(h, w, color):
    return np.ones((h, w, 3)) * np.array(color) / 255


def save_png(name, img, alpha=1.0):
    """img: hàng 0 là v = 0 (đáy ảnh, đúng quy ước Blender và Unity)."""
    h, w, _ = img.shape
    bi = bpy.data.images.new(name, w, h, alpha=True)
    bi.alpha_mode = "STRAIGHT"
    rgba = np.ones((h, w, 4), np.float32)
    rgba[..., :3] = np.clip(img, 0, 1)
    rgba[..., 3] = np.clip(alpha, 0, 1)
    bi.pixels.foreach_set(rgba.ravel())
    bi.filepath_raw = os.path.join(OUT, name + ".png")
    bi.file_format = "PNG"
    bi.save()


def painted(name, base, rust, streak, seed):
    n = 512
    img = flat(n, n, base) * (0.85 + 0.3 * fbm(n, n, 6, seed))[..., None]
    img = mix(img, rust, (fbm(n, n, 5, seed + 9) - 0.5) * 4)
    img = mix(img, streak, (noise(n, n, 48, seed + 20)[:1] - 0.55) * 2 * fbm(n, n, 4, seed + 30))
    img = mix(img, (46, 36, 28), (fbm(n, n, 9, seed + 40) - 0.72) * 4)
    save_png(name, img)


def psp():
    """Ghi sắt đục lỗ: ảnh phủ 3,048 × 3,048 m = 8 tấm 0,381 m, mỗi tấm 3 hàng lỗ, so le nửa tấm."""
    n = 1024
    yy, xx = np.mgrid[0:n, 0:n] / n * 3.048
    plank = (yy / 0.381).astype(int)
    v = yy % 0.381
    u = (xx + (plank % 2) * 1.524) % 3.048
    img = flat(n, n, (104, 98, 86)) * (0.8 + 0.4 * fbm(n, n, 8, 3))[..., None]
    img *= (0.9 + 0.2 * np.random.default_rng(5).random(8))[plank % 8][..., None]
    img = mix(img, (122, 74, 42), (fbm(n, n, 6, 11) - 0.52) * 3.5)
    hole = np.zeros((n, n))
    rim = np.zeros((n, n))
    for row in (0.085, 0.19, 0.295):
        dist = np.hypot(np.maximum(np.abs((u % 0.21) - 0.105) - 0.03, 0), v - row)
        hole = np.maximum(hole, dist < 0.033)
        rim = np.maximum(rim, (dist >= 0.033) & (dist < 0.047))
    img = mix(img, (168, 160, 142), rim * 0.55)
    img = mix(img, (38, 28, 20), hole * 0.93)
    img = mix(img, (30, 26, 22), ((v < 0.014) | (u < 0.014)) * 0.9)
    img = mix(img, (118, 70, 50), (fbm(n, n, 3, 17) - 0.55) * 1.6)  # bùn đỏ trám
    save_png("psp", img)


def save_grid(name, cx, cz, half_x, half_z, heights, holes):
    nz, nx = heights.shape
    data = np.clip(np.round(heights * 1000), 0, 250).astype(np.uint8)
    data[holes] = 255
    with open(os.path.join(OUT, name + ".bytes"), "wb") as f:
        f.write(b"TTLH" + struct.pack("<iiffff", nx, nz, cx, cz, half_x, half_z))
        f.write(data.tobytes())
    return dict(cx=cx, cz=cz, hx=half_x, hz=half_z, h=data)


def seg_dist(x, z, pts):
    d = np.full(x.shape, 1e9)
    for (ax, az), (bx, bz) in zip(pts, pts[1:]):
        dx, dz = bx - ax, bz - az
        t = np.clip(((x - ax) * dx + (z - az) * dz) / (dx * dx + dz * dz), 0, 1)
        d = np.minimum(d, np.hypot(x - ax - t * dx, z - az - t * dz))
    return d


def a1_ground(data):
    """Đất đỏ trơ trọi đồi A1: hố bộc phá, hai vành hào đổ lấp. Toạ độ Unity (x = −x web)."""
    site = next(s for s in data["sites"] if s["id"] == "c")
    ring = [b for b in data["boxes"] if b.get("tint") == "#6d6152"]
    cx, cz = -site["x"], site["z"]
    kx = -sum(b["x"] for b in ring) / len(ring) - cx
    kz = sum(b["z"] for b in ring) / len(ring) - cz
    half = 24.0
    lines = []
    for radius, count, phase in ((13.0, 18, 0.0), (19.5, 26, 0.13)):
        pts = []
        for k in range(count + 1):
            a = 2 * math.pi * k / count + phase
            r = radius + (1.0 if k % 2 else -1.0)
            pts.append((r * math.cos(a), r * math.sin(a)))
        lines.append(pts)
    for a in (0.6, 2.7, 4.4):  # giao thông hào nối ra ngoài
        lines.append([((6 + 3.4 * k) * math.cos(a) + (-1) ** k, (6 + 3.4 * k) * math.sin(a) - (-1) ** k) for k in range(6)])

    def fields(n):
        x, z = np.meshgrid(np.linspace(-half, half, n), np.linspace(-half, half, n))
        rc = np.hypot(x - kx, z - kz) + (fbm(n, n, 12, 51) - 0.5) * 1.6
        trench = np.minimum.reduce([seg_dist(x, z, p) for p in lines])
        trench = np.where(rc < 9.0, 9.0, trench)
        return x, z, rc, trench

    x, z, rc, tr = fields(65)
    height = 0.03 + 0.11 * np.exp(-((rc - 7.0) / 1.1) ** 2) + 0.085 * np.exp(-((tr - 0.75) / 0.3) ** 2)
    save_grid("a1_ground", cx, cz, half, half, height, np.hypot(x, z) > 24)

    n = 1024
    x, z, rc, tr = fields(n)
    tr = tr + (fbm(n, n, 90, 76) - 0.5) * 0.7  # bờ rãnh lở, không thẳng
    grain = noise(n, n, 420, 75)
    # Bazan nâu đỏ: ít bão hoà; mảng đất khô ngả xám vàng, chỗ ẩm sẫm hơn.
    img = flat(n, n, (108, 80, 61)) * (0.8 + 0.4 * fbm(n, n, 16, 71))[..., None]
    img = mix(img, (132, 111, 84), (fbm(n, n, 6, 72) - 0.5) * 4)
    img = mix(img, (80, 60, 48), (fbm(n, n, 11, 73) - 0.54) * 4)
    # Cỏ cháy: từng đám rạ vàng úa và tro đen.
    tuft = np.clip((fbm(n, n, 8, 77) - 0.52) * 5, 0, 1)
    img = mix(img, (128, 112, 66), tuft * (noise(n, n, 300, 78) - 0.35) * 4)
    img = mix(img, (52, 47, 36), tuft * (noise(n, n, 230, 79) - 0.6) * 4)
    # Sỏi: hạt sáng và hạt tối cỡ vài cm.
    img = mix(img, (138, 123, 104), (noise(n, n, 420, 80) - 0.79) * 6)
    img = mix(img, (64, 52, 43), (noise(n, n, 360, 84) - 0.78) * 6)
    img *= (0.86 + 0.28 * grain)[..., None]
    # Hố bộc phá: lòng tối dần, vành đất hất sáng, tia đất văng.
    img = mix(img, (146, 116, 88), np.exp(-((rc - 7.2) / 1.0) ** 2) * (0.5 + fbm(n, n, 30, 85)))
    angle = np.arctan2(z - kz, x - kx)
    rays = np.clip(np.sin(angle * 17 + 6 * fbm(n, n, 5, 74)) - 0.35, 0, 1)
    img = mix(img, (142, 112, 86), rays * np.clip((13 - rc) / 5, 0, 1) * (rc > 7.6))
    img = mix(img, (72, 52, 41), np.clip((6.6 - rc) / 2.2, 0, 1) * 0.9)
    img = mix(img, (46, 35, 29), np.clip((4.2 - rc) / 3.2, 0, 1) * 0.85)
    # Rãnh đổ lấp: đáy nâu (không đen), hai bờ đất xới sáng.
    img = mix(img, (66, 48, 37), np.clip((0.5 - tr) / 0.35, 0, 1) * 0.75)
    img = mix(img, (148, 118, 90), np.exp(-((tr - 0.75) / 0.22) ** 2) * (0.3 + grain * 0.6))
    # Mép tan dần theo mảng rồi vụn thành vệt đất, dừng trước hào thật (r ≈ 23 m).
    r = np.hypot(x, z)
    ragged = r + (fbm(n, n, 7, 86) - 0.5) * 12 + (fbm(n, n, 45, 87) - 0.5) * 5
    alpha = np.clip((22.0 - ragged) / 6.0, 0, 1)
    alpha = np.clip(alpha + (grain - 0.5) * 0.9 * (alpha > 0) * (1 - alpha), 0, 1)
    alpha *= np.clip((23.5 - r) / 2.5, 0, 1)
    # Trung bình ≈ (92, 70, 53): giữa hai màu vân đất và đá của địa hình rừng (TerrainTexturer) để không chói hơn nền.
    img *= np.array((92, 70, 53)) / 255 / img[alpha > 0.9].mean(axis=0)
    print("a1 mean", (img[alpha > 0.9].mean(axis=0) * 255).round())
    save_png("a1_ground", img, alpha)
    return (cx, cz, kx, kz)


def runway_ground():
    # Đường băng content: x web −120 (Unity 120), z −140..100, rộng 28 m.
    nx, nz = 20, 161
    x, z = np.meshgrid(np.linspace(-14, 14, nx), np.linspace(-120, 120, nz))
    warp = np.clip(fbm(nz, nx, 9, 81) - 0.56, 0, 1) * 0.45
    ragged = (np.abs(x) > 13) & (fbm(nz, nx, 25, 82) > 0.55)
    ragged |= (np.abs(z) > 117) & (fbm(nz, nx, 17, 83) > 0.5)
    save_grid("runway", 120.0, -20.0, 14.0, 120.0, 0.03 + np.minimum(warp, 0.11), ragged)


def scorch():
    x, z = np.meshgrid(np.linspace(-1, 1, 17), np.linspace(-1, 1, 17))
    r = np.hypot(x, z) + (fbm(17, 17, 6, 91) - 0.5) * 0.7
    save_grid("scorch", 0.0, 0.0, 3.5, 3.5, 0.025 + 0.09 * np.exp(-((r - 0.62) / 0.14) ** 2), r > 0.95)
    n = 256
    x, z = np.meshgrid(np.linspace(-1, 1, n), np.linspace(-1, 1, n))
    r = np.hypot(x, z) + (fbm(n, n, 7, 92) - 0.5) * 0.5
    img = flat(n, n, (92, 70, 52)) * (0.7 + 0.6 * fbm(n, n, 12, 93))[..., None]
    img = mix(img, (150, 112, 78), np.exp(-((r - 0.65) / 0.12) ** 2))
    img = mix(img, (18, 14, 12), np.clip((0.55 - r) * 3, 0, 1))
    save_png("scorch", img)


def build():
    data = json.load(open(MAP))
    meshes = {}
    for w, h, d, rr in ((19, 0.6, 13.6, 0.36), (18, 0.7, 12.6, 0.36), (18, 3, 0.8, 0), (0.8, 3, 12.8, 0), (7, 3, 0.8, 0)):
        meshes["tin_%d_%d_%d" % (round(w * 100), round(h * 100), round(d * 100))] = tin_box(w, h, d, rr)
    for w, h, d in ((0.9, 1.8, 10), (8, 1.8, 0.9)):
        meshes["drums_%d_%d_%d" % (round(w * 100), round(h * 100), round(d * 100))] = drum_wall(w, h, d)
    meshes.update(portal=portal(), arches=arches(), antenna=antenna(),
                  stump_a=stump(1.3, 0.13), stump_b=stump(0.8, 0.14), stump_c=stump(1.9, 0.1), log=fallen_log(), planks=bent_planks())
    for name, m in meshes.items():
        m.save(name)
        print("%-20s %6d tris" % (name, m.tris()))
    painted("tin", (112, 112, 102), (128, 78, 46), (84, 52, 34), 101)
    painted("drum", (86, 84, 56), (130, 72, 36), (70, 40, 26), 301)
    psp()
    runway_ground()
    scorch()
    return data, meshes, a1_ground(data)


# ---------------------------------------------------------------- ảnh xem thử
def preview(data, meshes, a1, out):
    """Dựng bằng đúng lưới/ảnh vừa ghi; khối không thay thế vẽ thành hộp trơn; đất phẳng."""
    scene = bpy.context.scene
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    mats = {}

    def mat(key, color=None, png=None):
        if key in mats:
            return mats[key]
        m = bpy.data.materials.new(key)
        m.use_nodes = True
        b = m.node_tree.nodes["Principled BSDF"]
        b.inputs["Roughness"].default_value = 0.85
        if png:
            t = m.node_tree.nodes.new("ShaderNodeTexImage")
            t.image = bpy.data.images.load(os.path.join(OUT, png + ".png"))
            m.node_tree.links.new(t.outputs["Color"], b.inputs["Base Color"])
            m.node_tree.links.new(t.outputs["Alpha"], b.inputs["Alpha"])
        else:
            lin = [(c / 255) ** 2.2 for c in color]
            b.inputs["Base Color"].default_value = (*lin, 1)
        m.use_backface_culling = True
        mats[key] = m
        return m

    slot_mats = lambda: [mat("tin", png="tin"), mat("armour", (80, 88, 52)), mat("dark", (30, 27, 24)), mat("drum", png="drum"),
                         mat("wood", (74, 56, 40)), mat("earth", (120, 72, 46))]

    def add(name, verts, faces, uvs, material):
        me = bpy.data.meshes.new(name)
        faces = [tuple(reversed(f)) for f in faces]  # đổi y↔z lật chiều mặt
        me.from_pydata([(x, z, y) for x, y, z in verts], [], faces)
        layer = me.uv_layers.new()
        for poly in me.polygons:
            for li in poly.loop_indices:
                layer.data[li].uv = uvs[me.loops[li].vertex_index]
        me.materials.append(material)
        ob = bpy.data.objects.new(name, me)
        scene.collection.objects.link(ob)
        return ob

    def put(m, pos, rot=0.0):
        c, s = math.cos(rot), math.sin(rot)
        for slot in range(6):
            if not m.i[slot]:
                continue
            verts = [(pos[0] + v[0] * c - v[2] * s, pos[1] + v[1], pos[2] + v[0] * s + v[2] * c) for v in m.v[slot]]
            idx = m.i[slot]
            add("m", verts, [tuple(idx[k:k + 3]) for k in range(0, len(idx), 3)], [(v[6], v[7]) for v in m.v[slot]], slot_mats()[slot])

    def box(b, floor, color):
        m = Mesh()
        m.box(0, (0, 0, 0), (b["w"], b["h"], b["d"]))
        c, s = math.cos(b["rot"]), math.sin(b["rot"])
        verts = [(-b["x"] + v[0] * c - v[2] * s, b["y"] - floor + v[1], b["z"] + v[0] * s + v[2] * c) for v in m.v[0]]
        add("b", verts, [tuple(m.i[0][k:k + 3]) for k in range(0, len(m.i[0]), 3)], [(0, 0)] * len(verts), mat(str(color), color))

    def drape(name, png, cx, cz, tile=None):
        raw = open(os.path.join(OUT, name + ".bytes"), "rb").read()
        nx, nz, gx, gz, hx, hz = struct.unpack("<iiffff", raw[4:28])
        h = np.frombuffer(raw[28:], np.uint8).reshape(nz, nx)
        verts, uvs, faces = [], [], []
        for j in range(nz):
            for i in range(nx):
                x, z = -hx + 2 * hx * i / (nx - 1), -hz + 2 * hz * j / (nz - 1)
                verts.append((cx + x, (h[j, i] % 255) / 1000, cz + z))
                uvs.append((x / tile, z / tile) if tile else (i / (nx - 1), j / (nz - 1)))
        for j in range(nz - 1):
            for i in range(nx - 1):
                a = j * nx + i
                q = (a, a + nx, a + nx + 1, a + 1)
                if all(h.flat[k] != 255 for k in q):
                    faces.append(q)
        add(name, verts, faces, uvs, mat(name, png=png))

    boxes = data["boxes"]
    near = lambda x, z, r: [b for b in boxes if math.hypot(-b["x"] - x, b["z"] - z) < r]

    def stage(centre, eye, look, path, floor, fov=None, near=0.1):
        add("ground", [(centre[0] - 90, -0.02 if centre[1] < 0 else 0, centre[1] - 90), (centre[0] + 90, 0, centre[1] - 90),
                       (centre[0] + 90, 0, centre[1] + 90), (centre[0] - 90, 0, centre[1] + 90)], [(0, 3, 2, 1)], [(0, 0)] * 4, mat("gnd", (130, 110, 84)))
        sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
        sun.data.energy, sun.rotation_euler = 3.5, (0.8, 0.2, 0.7)
        scene.collection.objects.link(sun)
        world = bpy.data.worlds.new("w")
        world.use_nodes = True
        world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.5, 0.6, 0.75, 1)
        world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.7
        scene.world = world
        cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
        cam.data.lens = 32
        if fov:
            cam.data.sensor_fit, cam.data.angle = "VERTICAL", math.radians(fov)
        cam.data.clip_start = near
        scene.collection.objects.link(cam)
        e = np.array((centre[0] + eye[0], centre[1] + eye[2], eye[1]))
        t = np.array((centre[0] + look[0], centre[1] + look[2], look[1]))
        from mathutils import Vector
        cam.location = e
        cam.rotation_euler = Vector(t - e).to_track_quat("-Z", "Y").to_euler()
        scene.camera = cam
        scene.render.engine = "BLENDER_EEVEE" if bpy.app.version >= (5, 0) else "BLENDER_EEVEE_NEXT"
        scene.render.resolution_x, scene.render.resolution_y = 1280, 720
        scene.view_settings.view_transform = "Standard"
        scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        for o in list(scene.collection.objects):
            bpy.data.objects.remove(o)

    def dress(b, floor):
        key = "%d_%d_%d" % (round(b["w"] * 100), round(b["h"] * 100), round(b["d"] * 100))
        pos = (-b["x"], b["y"] - floor, b["z"])
        rot = b["rot"]
        tint = b.get("tint")
        if tint in ("#8b8676", "#4e4f48") and "tin_" + key in meshes or b["mat"] == "sandbag" and key == "1800_70_1260":
            put(meshes["tin_" + key], pos, rot)
        elif b["mat"] == "sandbag" and "drums_" + key in meshes:
            put(meshes["drums_" + key], pos, rot)
        else:
            box(b, floor, {"sandbag": (168, 150, 107), "stone": (109, 97, 82), "concrete": (140, 136, 120), "metal": (112, 116, 108),
                           "wood": (100, 78, 52), "fence": (80, 74, 66), "plaster": (200, 195, 180)}.get(b["mat"], (120, 120, 120)))

    # Hầm Đờ Cát (Unity 30, 10).
    def bunker(eye, look, name):
        for b in near(30, 10, 28):
            dress(b, 2.0)
        put(meshes["portal"], (30, 0, 13 - 6.4), 0)
        put(meshes["arches"], (30, 3.0, 13 - 6.8), 0)
        put(meshes["arches"], (30, 3.0, 13 + 6.8), math.pi)
        put(meshes["antenna"], (35, 4.9, 10), 0)
        stage((30, 10), eye, look, os.path.join(out, name), 2.0)

    bunker((18, 9, -24), (0, 2, 2), "ham_tren.png")
    bunker((-3, 1.7, -17), (0, 2.2, 0), "ham_cua.png")
    bunker((24, 3, -26), (10, 1.5, -10), "tang.png")

    cx, cz, kx, kz = a1
    floor = min(b["y"] - b["h"] / 2 for b in boxes if b.get("tint") == "#6d6152")

    def hill(eye, look, name, fov=None, near_clip=0.1):
        for b in near(cx, cz, 30):
            dress(b, floor)
        drape("a1_ground", "a1_ground", cx, cz)
        for k, (sx, sz, kind, yaw) in enumerate(stump_spots()):
            put(meshes[kind], (cx + sx, 0, cz + sz), yaw)
        stage((cx, cz), eye, look, os.path.join(out, name), floor, fov, near_clip)

    hill((10, 36, -34), (-4, 0, 0), "a1_tren.png")
    hill((kx - 13, 3.5, kz - 9), (kx, 0, kz), "a1_mat.png")
    hill((0, 26, -35), (0, 0, -2), "a1_top.png", 70)
    for near_clip, name in ((0.3, "a1_eye.png"), (0.05, "a1_eye_near005.png")):
        hill((4, 1.7, -13), (-2, 1, 7), name, 70, near_clip)

    def field(eye, look, name):
        drape("runway", "psp", 120, -20, 3.048)
        for b in near(120, -30, 45):
            dress(b, 2.0)
        for x, z in ((127, -14), (112, -48), (116, 20), (124, -70), (119, 4)):
            drape("scorch", "scorch", x, z)
        for x, z, yaw in ((117, -26, 0.4), (123, -41, 2.0), (115, 4, 1.1), (125, -6, 2.8)):
            put(meshes["planks"], (x, 0.02, z), yaw)
        stage((120, -30), eye, look, os.path.join(out, name), 2.0)

    field((-34, 20, -40), (2, 0, 0), "sanbay_tren.png")
    field((-4, 1.7, 1), (4, 0.2, 9), "sanbay_mat.png")
    field((-4, 3, -12), (-15, 0.8, -1), "sanbay_thung.png")


def stump_spots():
    """Phải khớp LandmarkDress.StumpSpots."""
    out = []
    for k in range(22):
        a, r = k * 2.39996, 8.5 + (k * 7.3) % 13
        kind = ("log", "stump_a", "stump_b", "stump_c")[k % 4]
        out.append((r * math.cos(a), r * math.sin(a), kind, k * 1.7))
    return out


data, meshes, a1 = build()
if "--" in sys.argv:
    preview(data, meshes, a1, sys.argv[sys.argv.index("--") + 1])

# Mô hình dấu vết chiến tranh (W28 1C.4): sinh tam giác bằng Python thuần, ghi relics.bytes, tuỳ chọn dựng ảnh xem trước.
# Dùng: Blender -b --disable-autoexec --factory-startup -P scripts/assets/war_relics.py -- <out.bytes> [preview.png [tên,tên]]
# Toạ độ Unity (y lên, mét). Tam giác (a,b,c): cross(b-a, c-a) hướng ra ngoài. Màu sRGB theo từng tam giác.
import math, random, struct, sys

def sub(a, b): return (a[0]-b[0], a[1]-b[1], a[2]-b[2])
def add(a, b): return (a[0]+b[0], a[1]+b[1], a[2]+b[2])
def mul(a, s): return (a[0]*s, a[1]*s, a[2]*s)
def dot(a, b): return a[0]*b[0]+a[1]*b[1]+a[2]*b[2]
def cross(a, b): return (a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0])
def norm(a):
    l = math.sqrt(dot(a, a)) or 1.0
    return mul(a, 1/l)

# Nắng trong game (shader cây, tonemap) làm màu sáng hơn chừng 1,4–1,6 lần và ngả vàng: bảng ngoài trời để sẫm.
SOIL = (68, 54, 37); SOIL_D = (52, 42, 30); SOIL_L = (76, 61, 41)
WIRE = (68, 54, 45); POST = (70, 57, 40)
OLIVE = (56, 58, 42); OLIVE_D = (41, 43, 32); OLIVE_L = (68, 69, 50)
SILK = (148, 146, 138); SILK_D = (124, 122, 114); CORD = (104, 98, 76)
BURLAP = (100, 86, 58); BURLAP_D = (82, 70, 48); SAND = (102, 85, 56)
RUST = (68, 46, 34); BRASS = (118, 94, 50); CANVAS = (84, 76, 52)
CHAR = (27, 24, 21); STEEL = (52, 51, 47); DUST = (74, 62, 42); FADED = (108, 102, 82); STENCIL = (122, 108, 58)
# Bàn nằm trong hầm (chỉ có sáng trời yếu) nên giữ màu sáng.
WOOD = (168, 130, 84); WOOD_D = (128, 96, 62); PAPER = (214, 202, 164)
TABLE_OLIVE = (96, 104, 62); TABLE_STEEL = (92, 90, 84)

class M:
    def __init__(self): self.t = []
    def tri(self, a, b, c, col): self.t.append((a, b, c, col))
    def quad(self, a, b, c, d, col): self.tri(a, b, c, col); self.tri(a, c, d, col)
    def hull(self, faces, col):
        """Khối lồi: tự quay mặt ra ngoài theo tâm khối."""
        pts = [p for f in faces for p in f]
        mid = mul((sum(p[0] for p in pts), sum(p[1] for p in pts), sum(p[2] for p in pts)), 1/len(pts))
        for f in faces:
            fm = mul((sum(p[0] for p in f), sum(p[1] for p in f), sum(p[2] for p in f)), 1/len(f))
            for i in range(1, len(f)-1):
                a, b, c = f[0], f[i], f[i+1]
                if dot(cross(sub(b, a), sub(c, a)), sub(fm, mid)) < 0: b, c = c, b
                self.tri(a, b, c, col)
    def prism(self, bottom, top, col):
        n = len(bottom)
        self.hull([list(bottom), list(top)] + [[bottom[i], bottom[(i+1) % n], top[(i+1) % n], top[i]] for i in range(n)], col)
    def box(self, c, s, col, yaw=0, roll=0, pitch=0):
        def p(x, y, z):
            v = (x*s[0]/2, y*s[1]/2, z*s[2]/2)
            v = rot(v, pitch, yaw, roll)
            return add(c, v)
        self.prism([p(-1,-1,-1), p(1,-1,-1), p(1,-1,1), p(-1,-1,1)], [p(-1,1,-1), p(1,1,-1), p(1,1,1), p(-1,1,1)], col)
    def cyl(self, a, b, r, col, n=8, r2=None, cap=None):
        r2 = r if r2 is None else r2
        d = norm(sub(b, a))
        u = norm(cross(d, (0, 1, 0) if abs(d[1]) < 0.9 else (1, 0, 0))); v = cross(d, u)
        ring = lambda o, rr: [add(o, add(mul(u, rr*math.cos(k*math.tau/n)), mul(v, rr*math.sin(k*math.tau/n)))) for k in range(n)]
        lo, hi = ring(a, r), ring(b, r2)
        if cap is None: self.prism(lo, hi, col); return
        mid = mul(add(a, b), 0.5)
        for i in range(n):
            self.hull_side(lo[i], lo[(i+1) % n], hi[(i+1) % n], hi[i], mid, col)
            for o, ring_, in ((a, lo), (b, hi)):
                self.face(o, ring_[i], ring_[(i+1) % n], sub(o, mid), cap)
    def face(self, a, b, c, out, col):
        if dot(cross(sub(b, a), sub(c, a)), out) < 0: b, c = c, b
        self.tri(a, b, c, col)
    def hull_side(self, a, b, c, d, mid, col):
        out = sub(mul(add(a, c), 0.5), mid)
        self.face(a, b, c, out, col); self.face(a, c, d, out, col)
    def lump(self, c, s, col, rng, rough=0.3):
        """Cục méo (đất, bao): bát diện chia một lần, bán kính nhiễu."""
        base = [(1,0,0), (-1,0,0), (0,1,0), (0,-1,0), (0,0,1), (0,0,-1)]
        cache = {}
        def v(d):
            d = norm(d); k = tuple(round(x, 4) for x in d)
            if k not in cache:
                r = 1 + rng.uniform(-rough, rough)
                cache[k] = add(c, (d[0]*s[0]/2*r, d[1]*s[1]/2*r, d[2]*s[2]/2*r))
            return cache[k]
        for x in (0, 1):
            for y in (2, 3):
                for z in (4, 5):
                    a, b, d = base[x], base[y], base[z]
                    ab, bd, da = add(a, b), add(b, d), add(d, a)
                    for f in ((a, ab, da), (ab, b, bd), (da, bd, d), (ab, bd, da)):
                        p = [v(q) for q in f]
                        self.face(p[0], p[1], p[2], sub(mul(add(add(p[0], p[1]), p[2]), 1/3), c), col)

def rot(v, pitch, yaw, roll):
    x, y, z = v
    cr, sr = math.cos(roll), math.sin(roll); x, y = x*cr - y*sr, x*sr + y*cr
    cp, sp = math.cos(pitch), math.sin(pitch); y, z = y*cp - z*sp, y*sp + z*cp
    cy, sy = math.cos(yaw), math.sin(yaw); x, z = x*cy + z*sy, -x*sy + z*cy
    return (x, y, z)

def ejecta():
    m, rng = M(), random.Random(7)
    ground = (62, 52, 33)
    def tone(x, z):   # đất mới ở giữa, ra ngoài lẫn vào màu nền
        t = math.hypot(x/1.3, z/0.8)
        return tuple(round(v) for v in mix([SOIL, SOIL_D, SOIL_L][rng.randrange(3)], ground, (t - 0.35)*1.2))
    for i in range(6):
        s = rng.uniform(0.16, 0.26)
        x, z = rng.uniform(-0.9, 0.9), rng.gauss(0, 0.14)
        m.lump((x, 0.0, z), (s, s*0.5, s*rng.uniform(0.8, 1.2)), tone(x, z), rng, 0.25)
    for i in range(100):
        x, z = rng.uniform(-1.25, 1.25), rng.gauss(0.08, 0.33)
        far = min(1.0, math.hypot(x/1.3, z/0.8))
        s = rng.uniform(0.05, 0.13)*(1 - 0.5*far)
        a = rng.uniform(0, math.tau)
        p, q, r = [(x + math.cos(a + k*2.1)*s, -0.008, z + math.sin(a + k*2.1)*s) for k in range(3)]
        m.hull([[p, q, r], [p, q, (x, s*0.55, z)], [q, r, (x, s*0.55, z)], [r, p, (x, s*0.55, z)]], tone(x, z))
    return m

def wire():
    m, rng = M(), random.Random(11)
    seg, loops, prev = 8, 8, None
    for i in range(seg*loops + 1):
        t = i / (seg*loops)
        a = i * math.tau / seg
        r = 0.17 + 0.05*math.sin(i*0.37)
        p = (-1.3 + 2.6*t + 0.09*math.sin(a), 0.19 + r*math.sin(a)*(0.8 + 0.2*math.sin(t*9)), r*math.cos(a) + 0.08*math.sin(t*5))
        if prev: m.cyl(prev, p, 0.009, WIRE, 3)
        prev = p
    for x, lean in ((-1.25, 0.25), (0.05, -0.15), (1.3, -0.3)):
        m.cyl((x, -0.1, 0), (x + lean*0.4, 0.42, lean*0.25), 0.035, POST, 5)
    return m

def ammo():
    m = M()
    def crate(c, yaw, open_):
        w, h, d = 0.62, 0.24, 0.3
        def at(x, y, z): return add(c, rot((x, y, z), 0, yaw, 0))
        m.box(at(0, h/2, 0), (w, h, d), OLIVE, yaw)
        for sx in (-0.22, 0.22): m.box(at(sx, h/2, 0), (0.04, h + 0.012, d + 0.012), OLIVE_D, yaw)
        m.box(at(0.02, h*0.62, d/2 + 0.004), (0.2, 0.045, 0.004), STENCIL, yaw)
        if open_:
            m.box(at(0, h + 0.004, 0), (w - 0.07, 0.008, d - 0.07), CHAR, yaw)
            for k in range(7): m.cyl(at(-0.21 + k*0.07, h + 0.02, -0.09), at(-0.21 + k*0.07, h + 0.02, 0.08), 0.022, BRASS, 6)
        else:
            m.box(at(0, h + 0.02, 0), (w + 0.02, 0.04, d + 0.02), OLIVE_L, yaw)
    crate((-0.22, 0, 0.0), 0.1, False)
    crate((0.45, 0, 0.12), -0.5, True)
    m.box((0.62, 0.02, -0.24), (0.64, 0.035, 0.32), OLIVE_L, 0.4, 0.06)
    for k in range(6):
        x, z = -0.15 + k*0.11, -0.32 - (k % 3)*0.07
        m.cyl((x, 0.02, z), (x + 0.11, 0.02, z + 0.04*(k % 2)), 0.018, BRASS, 5)
    return m

def bags():
    m, rng = M(), random.Random(23)
    def bag(c, yaw, col, roll=0.0):
        n = 6
        def ring(x, w, h): return [add(c, rot(add((x, 0, 0), (0, h*math.sin(k*math.tau/n + 0.5), w*math.cos(k*math.tau/n + 0.5))), 0, yaw, roll)) for k in range(n)]
        rs = [ring(-0.36, 0.09, 0.04), ring(-0.27, 0.19, 0.09), ring(0.0, 0.2, 0.1), ring(0.27, 0.18, 0.085), ring(0.37, 0.07, 0.03)]
        for a, b in zip(rs, rs[1:]): m.prism(a, b, col)
    bag((-0.45, 0.08, 0.05), 0.2, BURLAP)
    bag((0.3, 0.07, -0.12), -0.35, BURLAP_D)
    bag((-0.1, 0.24, -0.02), 0.05, BURLAP, 0.18)
    bag((0.55, 0.06, 0.35), 1.2, BURLAP, -0.1)
    # cát đổ từ bao rách
    n = 9
    lo = [(0.5 + math.cos(k*math.tau/n)*rng.uniform(0.3, 0.55), -0.02, -0.3 + math.sin(k*math.tau/n)*rng.uniform(0.2, 0.4)) for k in range(n)]
    for i in range(n): m.face(lo[i], lo[(i+1) % n], (0.45, 0.12, -0.24), (0, 1, 0), SAND)
    return m

def silk_grid(m, n_a, n_r, point, cols):
    for i in range(n_a):
        for j in range(n_r):
            a, b = point(i, j), point(i + 1, j)
            c, d = point(i + 1, j + 1), point(i, j + 1)
            col = cols[(i // 2) % len(cols)]
            if j: m.face(a, b, c, (0, 1, 0), col)
            m.face(a, c, d, (0, 1, 0), col)

def chute_ground():
    m, rng = M(), random.Random(31)
    n_a, n_r = 18, 4
    jit = {(i, j): (rng.uniform(-0.14, 0.14), rng.random()) for i in range(n_a) for j in range(n_r + 1)}
    def point(i, j):
        i %= n_a
        a = i*math.tau/n_a
        dr, dy = jit[(i, j)]
        r = 2.0*j/n_r*(1 + dr + 0.18*math.sin(3*a))
        fold = 0.11 if i % 2 else 0.0
        y = 0.03 + (fold + dy*0.09)*math.sin(math.pi*min(1, j/n_r*0.9 + 0.1))
        return (math.cos(a)*r, y if j < n_r else 0.015, math.sin(a)*r*0.72)
    silk_grid(m, n_a, n_r, point, [SILK, SILK_D, SILK])
    for i in range(0, n_a, 2): m.cyl(point(i, n_r), (2.9, 0.05, 0.2), 0.008, CORD, 3)
    m.box((3.0, 0.11, 0.22), (0.45, 0.24, 0.35), OLIVE, 0.3)
    m.box((3.0, 0.11, 0.22), (0.47, 0.05, 0.37), CANVAS, 0.3)
    return m

def chute_tree():
    m, rng = M(), random.Random(37)
    n_a, n_r = 16, 4
    jit = [rng.uniform(-0.2, 0.2) for _ in range(n_a)]
    def point(i, j):
        i %= n_a
        a = i*math.tau/n_a
        t = j/n_r
        r = 2.1*t*(1 + jit[i]*t)
        droop = 1.5*t*t + (0.9*t*t if math.cos(a) > 0.3 else 0)   # một bên rũ xuống
        return (math.cos(a)*r, -droop + (0.18 if i % 2 else 0)*t, math.sin(a)*r)
    silk_grid(m, n_a, n_r, point, [SILK, SILK_D, SILK])
    hook = (0.9, -4.6, 0.1)
    for i in range(0, n_a, 2): m.cyl(point(i, n_r), hook, 0.01, CORD, 3)
    m.cyl(hook, (0.9, -5.5, 0.1), 0.22, OLIVE_D, 8)
    m.cyl((0.9, -4.75, 0.1), (0.9, -4.85, 0.1), 0.232, CANVAS, 8)
    return m

def drum():
    m = M()
    a, b = (-0.45, 0.16, 0.0), (0.45, 0.16, 0.0)
    m.cyl(a, b, 0.29, OLIVE_D, 12, cap=RUST)
    for x in (-0.44, -0.16, 0.16, 0.44): m.cyl((x - 0.016, 0.16, 0), (x + 0.016, 0.16, 0), 0.3, RUST, 12)
    m.cyl((0.45, 0.28, 0.1), (0.475, 0.28, 0.1), 0.045, STEEL, 6)
    n = 8
    ring = [(0.55 + math.cos(k*math.tau/n)*0.35*(1 + 0.3*(k % 2)), 0.008, 0.05 + math.sin(k*math.tau/n)*0.3) for k in range(n)]
    for i in range(n): m.face(ring[i], ring[(i+1) % n], (0.55, 0.014, 0.05), (0, 1, 0), CHAR)
    return m

def stretcher():
    m = M()
    for z in (-0.3, 0.3):
        m.cyl((-1.1, 0.12, z), (1.1, 0.12, z), 0.028, WOOD_D, 6)
        for x in (-0.75, 0.75): m.box((x, 0.055, z), (0.05, 0.11, 0.05), STEEL)
    xs = [-0.82, -0.4, 0.0, 0.4, 0.82]; zs = [-0.29, -0.1, 0.1, 0.29]
    sag = lambda i, k: (xs[i], 0.13 - (0.045 if 0 < k < 3 else 0.0) - 0.008*(i % 2), zs[k])
    for i in range(4):
        for k in range(3):
            a, b, c, d = sag(i, k), sag(i+1, k), sag(i+1, k+1), sag(i, k+1)
            m.face(a, b, c, (0, 1, 0), CANVAS); m.face(a, c, d, (0, 1, 0), CANVAS)
    m.box((-0.68, 0.13, 0), (0.28, 0.08, 0.42), OLIVE, 0.06)
    return m

def shells():
    m, rng = M(), random.Random(41)
    for k in range(9):
        a = rng.uniform(-0.5, 0.5)
        x, z = rng.uniform(-0.5, 0.5), -0.55 + k*0.13
        y = 0.055 if k % 4 else 0.13
        d = (math.cos(a)*0.22, 0, math.sin(a)*0.22)
        m.cyl(sub((x, y, z), d), add((x, y, z), d), 0.058, BRASS if k % 3 else RUST, 8, cap=CHAR)
        m.cyl(sub((x, y, z), d), sub((x, y, z), mul(d, 0.86)), 0.068, BRASS, 8)
    for k in range(5):   # ống đựng đạn rỗng
        x = -0.85 + 0.09*k
        m.cyl((x, 0.04, 0.3), (x + 0.05, 0.04, 0.85), 0.042, OLIVE_D, 7)
    return m

def m24_hull():
    m = M()
    def side_profile(x0, x1, pts, col):
        m.prism([(x0, y, z) for z, y in pts], [(x1, y, z) for z, y in pts], col)
    # thân dưới (mũi vát), thân trên phủ cả xích
    side_profile(-1.0, 1.0, [(-2.3, -0.45), (2.05, -0.45), (2.58, 0.08), (-2.55, 0.08)], OLIVE_D)
    side_profile(-1.42, 1.42, [(-2.55, 0.08), (2.6, 0.08), (2.6, 0.2), (2.05, 0.7), (-2.45, 0.7)], OLIVE)
    for sx in (-1, 1):
        x = sx*1.24
        m.box((x + sx*0.02, 0.03, 0.0), (0.54, 0.05, 5.15), OLIVE_D)
        wheels = [(-1.6 + i*0.8, -0.44, 0.31) for i in range(5)] + [(2.25, -0.3, 0.25), (-2.28, -0.3, 0.25)]
        for z, y, r in wheels:
            m.cyl((x - 0.15, y, z), (x + 0.15, y, z), r, CHAR, 12)
            m.cyl((x - 0.17, y, z), (x + 0.17, y, z), r*0.72, OLIVE_D, 10)
            m.cyl((x - 0.19, y, z), (x + 0.19, y, z), r*0.25, RUST, 8)
        # mắt xích quanh bánh
        path = [(-1.75, -0.775), (1.75, -0.775), (2.3, -0.6), (2.52, -0.3), (2.3, -0.02), (1.6, -0.06), (-1.6, -0.06), (-2.32, -0.02), (-2.55, -0.3), (-2.32, -0.6), (-1.75, -0.775)]
        k = 0
        for (z0, y0), (z1, y1) in zip(path, path[1:]):
            l = math.hypot(z1 - z0, y1 - y0); n = max(1, int(l/0.2))
            for i in range(n):
                t = (i + 0.5)/n
                m.box((x, y0 + (y1 - y0)*t, z0 + (z1 - z0)*t), (0.42, 0.055, l/n*0.86), STEEL if k % 2 else RUST, 0, 0, -math.atan2(y1 - y0, z1 - z0))
                k += 1
    # xích đứt nằm trên đất
    for i in range(9):
        m.box((1.34 + 0.015*i*i*0.2, -0.77, 2.2 + i*0.19), (0.42, 0.05, 0.16), RUST if i % 2 else STEEL, 0.03*i*i*0.3)
    # nắp lái, đại liên thân, đèn, móc kéo
    for x in (-0.55, 0.55):
        m.cyl((x, 0.7, 1.55), (x, 0.76, 1.55), 0.27, OLIVE_L, 10)
        m.box((x, 0.79, 1.72), (0.16, 0.06, 0.05), CHAR)
    m.lump((0.62, 0.38, 2.42), (0.3, 0.3, 0.3), OLIVE_D, random.Random(2), 0.05)
    m.cyl((0.62, 0.38, 2.45), (0.62, 0.38, 2.82), 0.03, CHAR, 6)
    for x in (-1.1, 1.1): m.cyl((x, 0.34, 2.4), (x, 0.34, 2.52), 0.09, STEEL, 8, cap=FADED)
    for x in (-0.6, 0.6): m.box((x, -0.12, 2.42), (0.1, 0.2, 0.12), STEEL)
    # sàn máy: khe gió, dụng cụ, ám cháy
    for i in range(8):
        for x in (-0.55, 0.55): m.box((x, 0.71, -1.35 - i*0.12), (0.8, 0.02, 0.055), CHAR)
    m.cyl((-1.25, 0.76, -0.9), (-1.25, 0.76, 0.5), 0.03, WOOD_D, 5)
    m.box((1.22, 0.79, -0.6), (0.3, 0.18, 0.7), OLIVE_D)
    for dy, dz, s in ((0.42, -0.5, 0.17), (0.38, -0.95, 0.1)):   # lỗ đạn xuyên thành phải
        m.cyl((1.415, dy, dz), (1.435, dy, dz), s, RUST, 9)
        m.cyl((1.42, dy, dz), (1.445, dy, dz), s*0.55, CHAR, 9)
    # đuôi xe: mối hàn, nắp khoang bắt bu lông, ống xả, đèn hậu, mắt xích dự phòng, cáp kéo
    for y in (0.11, 0.66):
        m.box((0, y, -2.545 + (0.075 if y > 0.6 else 0)), (2.8, 0.025, 0.025), STEEL)
    for x in (-1.0, 1.0): m.box((x, 0.38, -2.53), (0.025, 0.55, 0.025), STEEL, 0, 0, 0.17)
    for x in (-0.48, 0.48):
        m.box((x, 0.4, -2.545), (0.76, 0.42, 0.035), OLIVE_D, 0, 0, 0.17)
        for dx in (-0.33, 0.33):
            for dy in (0.24, 0.55): m.box((x + dx, dy, -2.57 + (dy - 0.38)*0.17), (0.045, 0.045, 0.02), STEEL)
        m.box((x, 0.47, -2.555), (0.18, 0.03, 0.03), CHAR)
        m.cyl((x*1.1, -0.2, -2.33), (x*1.1, -0.2, -2.56), 0.11, RUST, 9, cap=CHAR)
    for x in (-1.25, 1.25): m.box((x, 0.56, -2.53), (0.14, 0.09, 0.06), CHAR); m.box((x, 0.56, -2.565), (0.08, 0.045, 0.01), RUST)
    for i in range(5): m.box((-0.5 + i*0.25, 0.0, -2.5), (0.2, 0.14, 0.05), STEEL if i % 2 else RUST)
    cable = [(-1.3, 0.5, -2.56), (-0.95, 0.2, -2.585), (-0.4, 0.13, -2.585), (0.2, 0.25, -2.59), (0.75, 0.15, -2.585), (1.3, 0.48, -2.56)]
    for a, b in zip(cable, cable[1:]): m.cyl(a, b, 0.028, STEEL, 5)
    for end in (cable[0], cable[-1]): m.cyl(add(end, (0, 0, -0.03)), add(end, (0, 0, 0.04)), 0.075, CHAR, 8)
    for x in (-0.62, 0.62): m.box((x, -0.24, -2.48), (0.11, 0.18, 0.14), STEEL)
    for x in (-1.36, 1.36):   # mối hàn sàn trên
        m.box((x, 0.71, -0.3), (0.025, 0.025, 4.2), STEEL)
    return m

def m24_turret():
    m = M()
    plan = [(-0.55, 1.05), (0.55, 1.05), (0.95, 0.5), (0.98, -0.55), (0.7, -1.18), (-0.7, -1.18), (-0.98, -0.55), (-0.95, 0.5)]
    lo = [(x, -0.45, z) for x, z in plan]; mid = [(x*1.02, 0.05, z*1.02) for x, z in plan]; hi = [(x*0.86, 0.45, z*0.9) for x, z in plan]
    m.prism(lo, mid, OLIVE_D); m.prism(mid, hi, OLIVE)
    m.box((0, -0.02, 1.1), (1.05, 0.6, 0.22), OLIVE_D)                       # tấm chắn nòng
    m.cyl((0, 0, 1.15), (0, 0, 1.32), 0.2, OLIVE, 10)
    m.cyl((-0.45, 0.45, -0.35), (-0.45, 0.6, -0.35), 0.33, OLIVE, 12, cap=OLIVE_L)  # tháp chỉ huy
    m.cyl((0.42, 0.45, -0.1), (0.42, 0.49, -0.1), 0.27, CHAR, 10)            # cửa nạp mở
    m.box((0.42, 0.68, -0.4), (0.5, 0.06, 0.46), OLIVE_L, 0, 0, -1.05)
    m.box((0, 0.12, -1.3), (1.2, 0.36, 0.3), OLIVE_D)                        # hòm sau tháp
    m.cyl((0.7, 0.4, -0.8), (0.95, 1.45, -1.15), 0.012, CHAR, 4)             # cần ăng-ten cong
    for x in (-0.72, 0.72): m.cyl((x, 0.2, -1.22), (x*0.4, 0.2, -1.25), 0.018, STEEL, 4)   # tay vịn sau
    m.box((0, 0.31, -1.3), (1.26, 0.025, 0.34), STEEL)                        # nắp hòm
    for x in (-0.35, 0.35): m.box((x, 0.14, -1.46), (0.05, 0.3, 0.02), CANVAS)  # đai buộc
    m.box((0, 0.05, -1.19), (1.9, 0.025, 0.025), STEEL)
    for x in (-0.99, 0.99):
        m.box((x, 0.05, 0.0), (0.02, 0.24, 0.3), FADED)
    m.cyl((-0.995, -0.1, -0.5), (-0.975, -0.1, -0.5), 0.17, CHAR, 9)
    return m

def m24_gun():
    m = M()
    m.cyl((0, 0, -1.5), (0, 0, -0.6), 0.11, OLIVE, 10)
    m.cyl((0, 0, -0.6), (0, 0, 1.28), 0.08, OLIVE_D, 10)
    m.cyl((0, 0, 1.28), (0, 0, 1.5), 0.115, STEEL, 10, cap=CHAR)
    m.cyl((-0.13, 0, 1.39), (0.13, 0, 1.39), 0.045, CHAR, 6)
    return m

def table():
    m, rng = M(), random.Random(53)
    for i in range(5):
        m.box((0, 0.42, -0.64 + i*0.32), (3.0, 0.06, 0.305), [WOOD, WOOD_D][i % 2])
    # thành bàn ghép ván kín (khối va chạm đặc nên không để gầm trống)
    for i in range(14):
        x = -1.33 + i*0.205
        for z in (-0.72, 0.72): m.box((x, -0.03, z), (0.196, 0.84, 0.05), [WOOD_D, WOOD, WOOD_D][rng.randrange(3)])
    for i in range(7):
        z = -0.6 + i*0.2
        for x in (-1.41, 1.41): m.box((x, -0.03, z), (0.05, 0.84, 0.192), [WOOD_D, WOOD][i % 2])
    for x in (-1.44, 1.44):
        for z in (-0.75, 0.75): m.box((x, -0.03, z), (0.1, 0.84, 0.09), WOOD)
    m.box((-0.25, 0.454, 0.02), (1.5, 0.006, 1.05), PAPER, 0.04)
    for pts in (((-0.8, 0.3), (-0.4, 0.1), (0.1, 0.25), (0.35, -0.2)), ((-0.7, -0.35), (-0.2, -0.2), (0.1, -0.4))):
        for (x0, z0), (x1, z1) in zip(pts, pts[1:]): m.cyl((x0, 0.458, z0), (x1, 0.458, z1), 0.008, (134, 82, 48), 3)
    m.box((0.95, 0.54, -0.3), (0.42, 0.18, 0.26), (66, 72, 46), 0.3)             # máy điện thoại dã chiến
    m.cyl((0.82, 0.66, -0.34), (1.09, 0.66, -0.26), 0.035, (46, 40, 34), 7)
    m.cyl((0.9, 0.45, 0.4), (0.9, 0.58, 0.4), 0.05, TABLE_STEEL, 8)
    m.lump((-1.15, 0.52, 0.4), (0.36, 0.16, 0.36), TABLE_OLIVE, rng, 0.04)        # mũ sắt
    return m

ALL = [ejecta, wire, ammo, bags, chute_ground, chute_tree, drum, stretcher, shells, m24_hull, m24_turret, m24_gun, table]

def noise(x, y, z):
    """Nhiễu giá trị 3D 0..1."""
    ix, iy, iz = math.floor(x), math.floor(y), math.floor(z)
    f = [t*t*(3 - 2*t) for t in (x - ix, y - iy, z - iz)]
    h = lambda i, j, k: (math.sin(i*127.1 + j*311.7 + k*74.7)*43758.5453) % 1.0
    lerp = lambda a, b, t: a + (b - a)*t
    at = lambda k: lerp(lerp(h(ix, iy, k), h(ix+1, iy, k), f[0]), lerp(h(ix, iy+1, k), h(ix+1, iy+1, k), f[0]), f[1])
    return lerp(at(iz), at(iz+1), f[2])

def mix(a, b, t):
    t = max(0.0, min(1.0, t))
    return tuple(a[i] + (b[i] - a[i])*t for i in range(3))

def refine(tris, area):
    """Chẻ đôi cạnh dài nhất tới khi tam giác nhỏ hơn area (m²), để màu đỉnh có chỗ mà loang."""
    todo, done = list(tris), []
    while todo:
        a, b, c, col = todo.pop()
        e = [(math.dist(a, b), a, b, c), (math.dist(b, c), b, c, a), (math.dist(c, a), c, a, b)]
        l, p, q, r = max(e, key=lambda t: t[0])
        n = cross(sub(b, a), sub(c, a))
        if math.sqrt(dot(n, n))/2 <= area: done.append((a, b, c, col)); continue
        m = mul(add(p, q), 0.5)
        todo += [(p, m, r, col), (m, q, r, col)]
    return done

def weather(name, p, col):
    """Màu một đỉnh: loang sáng tối, bụi đất phía dưới, riêng xe tăng thêm vệt gỉ chảy và ám khói."""
    if name == "table": return col
    x, y, z = p
    k = 1 + (noise(x*2.3, y*2.3, z*2.3) - 0.5)*0.42 + (noise(x*8, y*8, z*8) - 0.5)*0.2
    c = col
    if name.startswith("m24"):
        if name == "m24_turret": y, z = y + 1.15, z - 0.2   # về hệ thân xe
        olive = col in (OLIVE, OLIVE_D, OLIVE_L)
        if olive: c = mix(c, FADED, (noise(x*1.3 + 9, y*1.3, z*1.3) - 0.5)*1.1)          # sơn bạc màu
        if olive and noise(x*7, y*1.2, z*7) > 0.62: c = mix(c, RUST, (noise(x*7, y*1.2, z*7) - 0.62)*4)  # vệt gỉ dọc
        c = mix(c, DUST, (0.12 - y)*1.1*(0.5 + noise(x*4, y*4, z*4)))                     # bụi đất dưới gầm
        burn = 1.35 - math.dist((x, y*1.3, z), (0.25, 0.95, -1.55)) + (noise(x*3.5, y*3.5, z*3.5) - 0.5)*0.9
        c = mix(c, CHAR, burn*1.6)                                                        # cháy khoang máy
    elif name != "chute_tree":
        c = mix(c, DUST, (0.07 - y)*4*noise(x*5 + 3, y*5, z*5))
    if name.startswith("chute"): c = mix(c, DUST, (noise(x*1.7, y*1.7, z*1.7) - 0.45)*1.8)   # dù bẩn
    return tuple(max(0, min(255, round(v*k))) for v in c)

def write(path, meshes):
    with open(path, "wb") as f:
        f.write(b"TTR2" + struct.pack("<i", len(meshes)))
        for name, m in meshes:
            f.write(struct.pack("<B", len(name)) + name.encode() + struct.pack("<i", len(m.t)))
            for a, b, c, cols in m.t:
                f.write(struct.pack("<9f9B", *a, *b, *c, *cols[0], *cols[1], *cols[2]))

def preview(out, meshes, only):
    import bpy, mathutils
    bpy.ops.wm.read_factory_settings(use_empty=True)
    def make(name, m, off):
        # Blender z lên: (x, y, z) Unity → (x, z, y) là phép phản chiếu nên đảo chiều tam giác.
        verts, faces = [], []
        for a, b, c, _ in m.t:
            i = len(verts)
            verts += [(p[0], p[2], p[1]) for p in (a, c, b)]
            faces.append((i, i+1, i+2))
        me = bpy.data.meshes.new(name); me.from_pydata(verts, [], faces)
        ca = me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
        for i, (_, _, _, cols) in enumerate(m.t):
            for k, col in enumerate((cols[0], cols[2], cols[1])): ca.data[i*3+k].color_srgb = (col[0]/255, col[1]/255, col[2]/255, 1)
        ob = bpy.data.objects.new(name, me); ob.location = off; bpy.context.collection.objects.link(ob)
    d = dict(meshes)
    if only in (["tank"], ["rear"]):
        make("h", d["m24_hull"], (0, 0, 0.8)); make("t", d["m24_turret"], (0, -0.2, 1.95)); make("g", d["m24_gun"], (0, 2.4, 2.0))
        target, size = (0, 0.3, 1.0), 7.5
    else:
        names = only or [n for n, _ in meshes if not n.startswith("m24")]
        cols = max(1, math.ceil(math.sqrt(len(names))))
        step = 1.6 if len(names) == 1 else 3.6
        for i, n in enumerate(names):
            lift = 5.5 if n == "chute_tree" else 0.45 if n == "table" else 0
            make(n, d[n], ((i % cols)*step*1.45, -(i//cols)*step, lift))
        rows = math.ceil(len(names)/cols)
        target = ((cols-1)*step*0.72, -(rows-1)*step/2, 0.3)
        size = 4.0 if len(names) == 1 else cols*step*1.6
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); bpy.context.collection.objects.link(cam)
    cam.data.type = "ORTHO"; cam.data.ortho_scale = size
    direction = mathutils.Vector((0.75, 1.0, 0.62) if only == ["tank"] else (-0.45, -1.0, 0.5) if only == ["rear"] else (0.35, -1.0, 0.85)).normalized()
    cam.location = mathutils.Vector(target) + direction*30
    cam.rotation_euler = direction.to_track_quat("Z", "Y").to_euler()
    s = bpy.context.scene; s.camera = cam
    s.render.engine = "BLENDER_WORKBENCH"
    s.display.shading.light = "STUDIO"; s.display.shading.color_type = "VERTEX"
    s.display.shading.show_shadows = True; s.display.shading.show_cavity = True
    s.view_settings.view_transform = "Standard"
    s.render.resolution_x, s.render.resolution_y = 1600, 1100
    s.render.film_transparent = False
    s.world = bpy.data.worlds.new("w"); s.world.color = (0.25, 0.28, 0.32)
    s.render.filepath = out
    bpy.ops.render.render(write_still=True)

if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:]
    meshes = [(f.__name__, f()) for f in ALL]
    for n, m in meshes:
        cut = {"m24_hull": 0.11, "m24_turret": 0.07, "chute_ground": 0.12, "chute_tree": 0.25}.get(n)
        if cut: m.t = refine(m.t, cut)
        m.t = [(a, b, c, [weather(n, p, col) for p in (a, b, c)]) for a, b, c, col in m.t]
    write(args[0], meshes)
    for n, m in meshes:
        ys = [p[1] for t in m.t for p in t[:3]]
        print(f"{n}: {len(m.t)} tris, y {min(ys):.2f}..{max(ys):.2f}")
    if len(args) > 1:
        preview(args[1], meshes, args[2].split(",") if len(args) > 2 else None)

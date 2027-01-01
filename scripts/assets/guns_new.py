# Súng dựng từ đầu (W28) và phần thêm cho súng cũ (kính chấm đỏ, thước ngắm cao). Được guns_bake.py nạp chung không gian tên.
# Toạ độ ở đây là toạ độ Unity: x = sang phải, y = lên, z = ra đầu nòng (mét).
AXES = {"x": (1, 0, 0), "y": (0, 0, 1), "z": (0, 1, 0)}
PARTS = {}


def add(node, *parts):
    PARTS.setdefault(node, []).extend(parts)


def B(node, x0, x1, y0, y1, z0, z1, key, bevel=0.0015):
    add(node, box((-x1, -z1, y0), (-x0, -z0, y1), key, min(bevel, (x1 - x0) / 3, (y1 - y0) / 3, (z1 - z0) / 3)))


def C(node, x, y, z, axis, r, length, key, seg=16):
    add(node, cyl((-x, -z, y), AXES[axis], r, length, key, seg))


def cone(node, y, z0, z1, r0, r1, key, seg=16):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r0, radius2=r1, depth=z1 - z0)
    bmesh.ops.rotate(bm, matrix=Vector((0, 0, 1)).rotation_difference(Vector((0, -1, 0))).to_matrix(), verts=bm.verts)
    bmesh.ops.translate(bm, vec=(0, -(z0 + z1) / 2, y), verts=bm.verts)
    add(node, new_object("part", bm, game_mat(key)))


def T(node, points, r, key, seg=8):
    """Ống thép uốn qua các điểm (x, y, z): vòng cò, càng, quai."""
    pts = [Vector((-x, -z, y)) for x, y, z in points]
    for a, b in zip(pts, pts[1:]):
        d = b - a
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r, radius2=r, depth=d.length + r)
        bmesh.ops.rotate(bm, matrix=Vector((0, 0, 1)).rotation_difference(d.normalized()).to_matrix(), verts=bm.verts)
        bmesh.ops.translate(bm, vec=(a + b) / 2, verts=bm.verts)
        add(node, new_object("part", bm, game_mat(key)))


def P(node, zy, width, key, bevel=0.006, x=0.0):
    """Đùn đường viền nhìn ngang (z, y) theo bề dày: báng, ốp, tay cầm."""
    bm = bmesh.new()
    lo = [bm.verts.new((-x + width / 2, -z, y)) for z, y in zy]
    hi = [bm.verts.new((-x - width / 2, -z, y)) for z, y in zy]
    bm.faces.new(lo)
    bm.faces.new(hi[::-1])
    for i in range(len(zy)):
        j = (i + 1) % len(zy)
        bm.faces.new((lo[j], lo[i], hi[i], hi[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if bevel:
        bmesh.ops.bevel(bm, geom=[e for e in bm.edges if e.calc_face_angle(0) > 0.6], offset=bevel, segments=2,
                        affect="EDGES", profile=0.5, clamp_overlap=True)
    add(node, new_object("part", bm, game_mat(key)))


def trigger(z, y):
    """Cò + vòng cò: z giữa cò, y đáy thân súng."""
    T("body", [(0, y, z - 0.03), (0, y - 0.028, z - 0.022), (0, y - 0.03, z + 0.022), (0, y, z + 0.032)], 0.0028, "metal")
    T("body", [(0, y, z), (0, y - 0.011, z - 0.002), (0, y - 0.02, z + 0.005)], 0.0026, "steel")


def notch(z, y0, y1, gap=0.004, w=0.004, node="optic"):
    """Thước ngắm sau: hai tai, đế; đỉnh tai cao hơn đường ngắm y1 2 mm."""
    for s in (-1, 1):
        a, b = sorted((s * gap, s * (gap + w)))
        B(node, a, b, y0, y1 + 0.002, z - 0.005, z + 0.005, "metal", 0.0008)
    B(node, -gap - w, gap + w, y0, max(y0 + 0.006, y1 - 0.014), z - 0.007, z + 0.007, "metal", 0.001)


def post(z, y0, y1, node="optic"):
    """Đầu ruồi: cọc mảnh, hai tai che hai bên."""
    B(node, -0.0016, 0.0016, y0, y1, z - 0.002, z + 0.002, "metal", 0.0004)
    for s in (-1, 1):
        a, b = sorted((s * 0.008, s * 0.011))
        B(node, a, b, y0, y1 + 0.004, z - 0.005, z + 0.005, "metal", 0.0008)
    B(node, -0.011, 0.011, y0, max(y0 + 0.007, y1 - 0.018), z - 0.008, z + 0.008, "metal", 0.002)


def red_dot(lens_y, rail_y, z):
    """Kính chấm đỏ mặc định: đế kẹp ray, cổ hẹp, khung cửa sổ mỏng. Chấm đỏ thêm sau khi nướng (node "dot")."""
    hw, hh, t = 0.017, 0.0145, 0.003
    B("optic", -0.014, 0.014, rail_y - 0.001, rail_y + 0.008, z - 0.03, z + 0.03, "metal")
    B("optic", -0.008, 0.008, rail_y + 0.006, lens_y - hh - t - 0.004, z - 0.018, z + 0.018, "metal")
    B("optic", -hw - t, hw + t, lens_y - hh - t - 0.006, lens_y - hh, z - 0.016, z + 0.016, "metal")
    for s in (-1, 1):
        a, b = sorted((s * hw, s * (hw + t)))
        B("optic", a, b, lens_y - hh - 0.001, lens_y + hh, z - 0.008, z + 0.008, "metal", 0.0008)
    B("optic", -hw - t, hw + t, lens_y + hh, lens_y + hh + t, z - 0.008, z + 0.008, "metal", 0.001)
    B("optic", hw + t, hw + t + 0.006, lens_y - hh - 0.004, lens_y - hh + 0.008, z - 0.006, z + 0.006, "steel")  # núm chỉnh


def rail_teeth(y, z0, z1, node="body"):
    B(node, -0.009, 0.009, y - 0.008, y - 0.003, z0, z1, "metal", 0.0005)
    z = z0
    while z + 0.006 <= z1:
        B(node, -0.011, 0.011, y - 0.004, y, z, z + 0.006, "metal", 0.0006)
        z += 0.01


def build_m249():
    # Thân, nắp nạp đạn có ray.
    B("body", -0.028, 0.028, 0.048, 0.11, -0.10, 0.22, "metal", 0.004)
    B("body", -0.031, 0.031, 0.108, 0.122, -0.015, 0.165, "metal", 0.004)
    rail_teeth(0.128, 0.0, 0.15)
    # Báng polymer rỗng + đế cao su + ống giảm giật.
    P("furniture", [(-0.38, -0.025), (-0.38, 0.108), (-0.33, 0.115), (-0.095, 0.108), (-0.095, 0.062), (-0.24, 0.045), (-0.33, -0.025)], 0.044, "poly", 0.01)
    B("furniture", -0.024, 0.024, -0.026, 0.11, -0.38, -0.362, "rubber", 0.004)
    C("body", 0, 0.085, -0.10, "z", 0.022, 0.03, "metal")
    P("furniture", [(-0.062, -0.068), (-0.026, -0.072), (0.022, 0.05), (-0.028, 0.05)], 0.03, "poly", 0.008)
    trigger(0.045, 0.048)
    # Ốp tay + tấm che nhiệt.
    P("furniture", [(0.215, 0.046), (0.385, 0.046), (0.39, 0.075), (0.37, 0.088), (0.215, 0.088)], 0.062, "poly", 0.012)
    B("body", -0.018, 0.018, 0.098, 0.106, 0.24, 0.40, "metal", 0.002)
    # Nòng, ống trích khí, loa che lửa.
    C("body", 0, 0.09, 0.41, "z", 0.0125, 0.40, "metal")
    C("body", 0, 0.064, 0.37, "z", 0.009, 0.30, "steel")
    B("body", -0.015, 0.015, 0.056, 0.104, 0.50, 0.535, "metal", 0.003)
    C("body", 0, 0.09, 0.63, "z", 0.0145, 0.06, "metal", 8)
    # Quai xách gập sang phải.
    T("body", [(0.01, 0.095, 0.245), (0.04, 0.108, 0.26), (0.042, 0.108, 0.35)], 0.005, "steel")
    B("furniture", 0.034, 0.052, 0.098, 0.118, 0.27, 0.345, "poly", 0.006)
    # Càng hai chân gập dưới nòng.
    for s in (-1, 1):
        T("body", [(s * 0.012, 0.062, 0.515), (s * 0.034, 0.038, 0.40), (s * 0.04, 0.032, 0.30)], 0.005, "metal")
        B("body", s * 0.04 - 0.008, s * 0.04 + 0.008, 0.022, 0.034, 0.285, 0.315, "metal")
    notch(-0.055, 0.108, 0.155)
    post(0.52, 0.10, 0.155)
    # Hộp đạn dây bên trái + dây đạn vắt lên khay nạp: nhìn rõ từ mắt người cầm.
    B("mag", -0.092, -0.006, -0.092, 0.03, 0.045, 0.185, "olive", 0.008)
    B("mag", -0.095, -0.004, 0.028, 0.04, 0.04, 0.19, "olive", 0.004)
    B("mag", -0.028, 0.012, 0.03, 0.05, 0.085, 0.14, "metal")
    for x, y in [(-0.07, 0.046), (-0.068, 0.059), (-0.064, 0.072), (-0.058, 0.083), (-0.05, 0.093), (-0.04, 0.101), (-0.029, 0.105)]:
        C("mag", x, y, 0.108, "z", 0.0062, 0.044, "brass", 10)
        C("mag", x, y, 0.138, "z", 0.0032, 0.018, "brass", 8)
        C("mag", x, y, 0.100, "z", 0.0072, 0.010, "metal", 10)
    # Tay kéo khoá nòng (phải).
    B("action", 0.027, 0.036, 0.062, 0.08, 0.09, 0.15, "steel")
    C("action", 0.044, 0.071, 0.135, "x", 0.008, 0.022, "steel")


def build_dp28():
    # Báng gỗ liền tay cầm.
    P("furniture", [(-0.42, -0.04), (-0.42, 0.07), (-0.26, 0.08), (-0.07, 0.102), (0.012, 0.095), (0.02, 0.06), (-0.002, 0.045),
                    (-0.016, -0.055), (-0.058, -0.066), (-0.082, -0.002), (-0.13, 0.012), (-0.27, -0.008)], 0.042, "wood", 0.012)
    B("body", -0.023, 0.023, -0.042, 0.072, -0.42, -0.41, "metal", 0.003)
    # Hộp khoá.
    B("body", -0.025, 0.025, 0.055, 0.103, -0.03, 0.26, "metal", 0.005)
    C("body", 0, 0.092, 0.10, "z", 0.02, 0.26, "metal")
    trigger(0.045, 0.056)
    # Áo nòng đục lỗ, ống trích khí, nòng, loa che lửa hình nón.
    C("body", 0, 0.089, 0.39, "z", 0.024, 0.27, "metal", 24)
    for i in range(7):
        z = 0.285 + i * 0.033
        groove(-z - 0.016, -z, 0.096, 0.108, 0.003)
    C("body", 0, 0.058, 0.40, "z", 0.0125, 0.32, "metal")
    C("body", 0, 0.09, 0.66, "z", 0.0115, 0.27, "metal")
    cone("body", 0.09, 0.775, 0.85, 0.014, 0.027, "metal")
    B("body", -0.016, 0.016, 0.05, 0.11, 0.545, 0.57, "metal", 0.003)
    for s in (-1, 1):
        T("body", [(s * 0.015, 0.06, 0.55), (s * 0.038, 0.035, 0.42), (s * 0.044, 0.028, 0.33)], 0.0055, "metal")
    # Bệ lắp ống ngắm trước đĩa đạn (ray): cao hơn mặt đĩa một chút để ống nhìn qua được đĩa.
    B("body", -0.011, 0.011, 0.09, 0.128, 0.225, 0.29, "metal", 0.002)
    notch(-0.022, 0.10, 0.168)
    post(0.755, 0.098, 0.168)
    # Đĩa đạn 47 viên nằm ngang trên nóc.
    C("mag", 0, 0.118, 0.09, "y", 0.108, 0.018, "metal", 40)
    C("mag", 0, 0.129, 0.09, "y", 0.098, 0.006, "metal", 40)
    C("mag", 0, 0.134, 0.09, "y", 0.03, 0.008, "steel", 20)
    C("mag", 0, 0.106, 0.09, "y", 0.075, 0.008, "metal", 32)
    for i in range(16):
        a = i * math.tau / 16
        T("mag", [(math.sin(a) * 0.038, 0.132, 0.09 + math.cos(a) * 0.038), (math.sin(a) * 0.092, 0.132, 0.09 + math.cos(a) * 0.092)], 0.0028, "metal", 6)
    # Tay kéo khoá nòng.
    B("action", 0.024, 0.03, 0.062, 0.074, 0.09, 0.19, "steel")
    C("action", 0.038, 0.068, 0.10, "x", 0.007, 0.022, "steel")


def wood_stock(butt, comb, wrist_top, grip_z=0.0):
    """Báng gỗ cổ thon có chỗ nắm bán súng lục."""
    P("furniture", [(butt, -0.05), (butt, comb), (butt + 0.17, comb + 0.012), (-0.05, wrist_top), (grip_z + 0.015, wrist_top),
                    (grip_z + 0.025, 0.05), (grip_z, 0.035), (grip_z - 0.02, -0.038), (grip_z - 0.058, -0.048), (grip_z - 0.085, 0.008),
                    (grip_z - 0.14, 0.012), (butt + 0.14, -0.028)], 0.04, "wood", 0.013)


def build_kar98k():
    wood_stock(-0.41, 0.058, 0.082)
    B("body", -0.021, 0.021, -0.052, 0.06, -0.41, -0.40, "metal", 0.003)
    # Ốp gỗ dài dưới nòng + ốp trên, hai đai thép.
    P("furniture", [(-0.02, 0.04), (0.49, 0.065), (0.49, 0.088), (-0.02, 0.085)], 0.038, "wood", 0.01)
    P("furniture", [(0.21, 0.088), (0.49, 0.088), (0.49, 0.1), (0.21, 0.104)], 0.028, "wood", 0.006)
    for z in (0.34, 0.47):
        B("body", -0.021, 0.021, 0.062, 0.103, z, z + 0.018, "steel", 0.006)
    C("body", 0, 0.09, 0.0725, "z", 0.0165, 0.155, "metal", 20)  # sau z = -0,005 là khoá nòng, thấp và thon để không chắn mắt
    C("body", 0, 0.09, 0.40, "z", 0.0105, 0.56, "metal")
    C("body", 0, 0.09, 0.685, "z", 0.012, 0.03, "metal")
    B("body", -0.012, 0.012, 0.028, 0.045, -0.005, 0.105, "metal", 0.003)  # nắp hộp đạn trong
    trigger(0.035, 0.038)
    B("body", -0.013, 0.013, 0.098, 0.113, 0.17, 0.215, "metal", 0.002)  # bệ thước tầm
    notch(0.176, 0.108, 0.142)
    post(0.665, 0.097, 0.142)
    # Khoá nòng + cần gạt cong xuống bên phải. Thép sẫm (không "steel") để không loá ngay trước mắt.
    C("action", 0, 0.09, -0.02, "z", 0.0105, 0.05, "metal")
    C("action", 0, 0.09, -0.047, "z", 0.0095, 0.014, "metal")
    T("action", [(0.006, 0.09, -0.025), (0.026, 0.082, -0.025), (0.036, 0.07, -0.025)], 0.0042, "metal")
    C("action", 0.038, 0.067, -0.025, "y", 0.0085, 0.015, "metal", 12)


def shotgun_bead(z, y0, y1):
    B("body", -0.0012, 0.0012, y0, y1 - 0.002, z - 0.003, z + 0.003, "metal", 0.0004)
    C("body", 0, y1 - 0.002, z, "z", 0.0026, 0.006, "brass", 10)


def build_s686():
    # Hai nòng chồng + thanh ngắm thông gió.
    for y in (0.096, 0.072):
        C("body", 0, y, 0.415, "z", 0.0118, 0.63, "metal", 20)
    B("body", -0.004, 0.004, 0.08, 0.09, 0.12, 0.725, "metal", 0.001)
    B("body", -0.0045, 0.0045, 0.108, 0.113, 0.09, 0.725, "metal", 0.001)
    for i in range(12):
        z = 0.11 + i * 0.053
        B("body", -0.003, 0.003, 0.104, 0.11, z, z + 0.012, "metal", 0.0005)
    shotgun_bead(0.718, 0.112, 0.127)
    # Hộp khoá thép sáng chạm.
    P("body", [(-0.035, 0.044), (0.11, 0.05), (0.11, 0.108), (-0.02, 0.112), (-0.04, 0.095)], 0.046, "steel", 0.008)
    for s in (-1, 1):
        for y in (0.063, 0.09):
            C("body", s * 0.0235, y, 0.075, "x", 0.0042, 0.003, "metal", 12)
    trigger(0.035, 0.046)
    P("furniture", [(0.118, 0.05), (0.34, 0.056), (0.37, 0.07), (0.36, 0.082), (0.118, 0.082)], 0.05, "wood", 0.012)
    wood_stock(-0.385, 0.064, 0.092)
    B("body", -0.022, 0.022, -0.052, 0.068, -0.41, -0.383, "rubber", 0.006)
    # Lẫy bẻ nòng trên cổ báng.
    B("action", -0.0045, 0.0045, 0.108, 0.117, -0.04, 0.012, "steel", 0.002)
    C("action", 0.004, 0.113, -0.042, "y", 0.0075, 0.008, "steel", 12)


def build_s1897():
    # Nòng, ống đạn dưới nòng, tấm che nhiệt đục lỗ (bản chiến hào).
    C("body", 0, 0.1, 0.355, "z", 0.0125, 0.49, "metal", 20)
    C("body", 0, 0.07, 0.32, "z", 0.012, 0.40, "metal", 16)
    C("body", 0, 0.07, 0.522, "z", 0.0135, 0.012, "steel", 16)
    B("body", -0.012, 0.012, 0.062, 0.112, 0.47, 0.49, "steel", 0.004)
    B("body", -0.017, 0.017, 0.104, 0.119, 0.36, 0.49, "metal", 0.006)
    for i in range(5):
        z = 0.37 + i * 0.024
        groove(-z - 0.012, -z, 0.108, 0.125, 0.002)
    B("body", -0.006, 0.006, 0.046, 0.06, 0.50, 0.55, "metal", 0.002)  # mấu lưỡi lê
    shotgun_bead(0.592, 0.11, 0.132)
    # Hộp khoá + búa lộ.
    P("body", [(-0.04, 0.045), (0.13, 0.048), (0.13, 0.108), (0.09, 0.115), (-0.015, 0.112), (-0.04, 0.085)], 0.042, "metal", 0.008)
    T("body", [(0, 0.095, -0.03), (0, 0.114, -0.047), (0, 0.118, -0.058)], 0.005, "steel")
    trigger(0.035, 0.046)
    wood_stock(-0.38, 0.062, 0.09)
    B("body", -0.022, 0.022, -0.052, 0.066, -0.40, -0.378, "metal", 0.004)
    # Ốp bơm có gân + thanh đẩy: cả cụm lùi khi lên đạn.
    C("action", 0, 0.069, 0.27, "z", 0.024, 0.14, "wood", 20)
    for i in range(8):
        z = 0.208 + i * 0.016
        groove(-z - 0.006, -z, 0.03, 0.10, 0.0025)
    for s in (-1, 1):
        B("action", s * 0.016 - 0.002, s * 0.016 + 0.002, 0.064, 0.074, 0.13, 0.21, "steel", 0.0008)


def Q(node, z0, z1, section, key, bevel=0.0012):
    """Đùn mặt cắt ngang (x, y) dọc trục nòng: thân vát cạnh thay cho khối hộp."""
    bm = bmesh.new()
    lo = [bm.verts.new((-x, -z0, y)) for x, y in section]
    hi = [bm.verts.new((-x, -z1, y)) for x, y in section]
    bm.faces.new(lo)
    bm.faces.new(hi[::-1])
    for i in range(len(section)):
        j = (i + 1) % len(section)
        bm.faces.new((lo[j], lo[i], hi[i], hi[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.bevel(bm, geom=[e for e in bm.edges if e.calc_face_angle(0) > 0.3], offset=bevel, segments=1, affect="EDGES", profile=0.5)
    add(node, new_object("part", bm, game_mat(key)))


def octagon(w, y0, y1, c):
    return [(-w + c, y0), (w - c, y0), (w, y0 + c), (w, y1 - c), (w - c, y1), (-w + c, y1), (-w, y1 - c), (-w, y0 + c)]


def build_scar():
    # Thân trên liền khối vát cạnh, ray trên chạy suốt; ốp dưới và hai ray bên.
    Q("body", -0.065, 0.335, octagon(0.022, 0.094, 0.159, 0.009), "tan")
    rail_teeth(0.166, -0.06, 0.33)
    Q("body", 0.14, 0.325, octagon(0.02, 0.066, 0.098, 0.009), "tan")
    for s in (-1, 1):
        for i in range(10):
            z = 0.215 + i * 0.011
            B("body", s * 0.022 - 0.003, s * 0.022 + 0.003, 0.103, 0.121, z, z + 0.006, "metal", 0.0006)
    for i in range(4):  # khe tản nhiệt
        z = 0.20 + i * 0.033
        groove(-z - 0.022, -z, 0.136, 0.144, 0.003)
    groove(-0.335, 0.065, 0.0945, 0.096)
    B("body", 0.021, 0.0232, 0.108, 0.128, 0.03, 0.095, "metal", 0.0008)  # cửa hất vỏ (phải)
    B("body", 0.0225, 0.027, 0.118, 0.132, 0.005, 0.022, "tan", 0.002)     # gờ hắt vỏ
    # Thân dưới, miệng băng, tay cầm, cò.
    P("body", [(-0.07, 0.062), (0.075, 0.052), (0.082, 0.034), (0.148, 0.034), (0.145, 0.098), (-0.07, 0.098)], 0.038, "tan", 0.005)
    for z, y in ((-0.05, 0.08), (0.02, 0.07), (0.13, 0.085), (0.27, 0.082)):
        for s in (-1, 1):
            C("body", s * 0.0205, y, z, "x", 0.0038, 0.003, "metal", 12)
    P("furniture", [(-0.052, -0.064), (-0.015, -0.07), (0.024, 0.058), (-0.03, 0.064)], 0.03, "poly", 0.008)
    trigger(0.042, 0.055)
    # Báng gập: ốp má thấp hơn ray 2,6 cm.
    P("furniture", [(-0.275, 0.0), (-0.275, 0.135), (-0.20, 0.14), (-0.09, 0.14), (-0.063, 0.128), (-0.063, 0.092),
                    (-0.17, 0.08), (-0.235, 0.008)], 0.04, "tan", 0.01)
    B("furniture", -0.022, 0.022, -0.004, 0.137, -0.287, -0.273, "rubber", 0.004)
    # Băng đạn STANAG hơi cong.
    P("mag", [(0.086, 0.052), (0.143, 0.052), (0.15, -0.01), (0.168, -0.07), (0.113, -0.083), (0.094, -0.02)], 0.024, "poly", 0.004)
    for y in (0.01, -0.015, -0.04):
        groove(-0.18, -0.085, y - 0.0025, y, 0.0008)
    # Khớp gập báng, nút chỉnh ốp má, thước ruồi gập trên khối trích khí.
    B("furniture", -0.019, 0.019, 0.086, 0.136, -0.072, -0.058, "metal", 0.003)
    for s in (-1, 1):
        C("furniture", s * 0.021, 0.105, -0.19, "x", 0.007, 0.004, "metal", 12)
        B("body", s * 0.009 - 0.002, s * 0.009 + 0.002, 0.138, 0.158, 0.345, 0.36, "metal", 0.0008)
    B("body", -0.011, 0.011, 0.138, 0.146, 0.335, 0.368, "metal", 0.002)
    for i in range(3):  # khe loa che lửa
        groove(-0.482 - i * 0.008, -0.478 - i * 0.008, 0.08, 0.12, 0.0015)
    # Khối trích khí, nòng, loa che lửa.
    Q("body", 0.33, 0.37, octagon(0.014, 0.088, 0.14, 0.006), "metal")
    C("body", 0, 0.10, 0.41, "z", 0.0095, 0.16, "metal")
    C("body", 0, 0.10, 0.49, "z", 0.0125, 0.04, "metal", 8)
    B("action", -0.038, -0.021, 0.126, 0.138, 0.19, 0.212, "metal", 0.002)  # tay kéo khoá nòng (trái)


def optic_scar():
    red_dot(0.208, 0.166, 0.04)
    # Đế cao đặc: WeaponViewModel còn đặt sẵn một ô holo ở (0, 0,178, 0,013) cho SCAR; nằm trong khối này thì không lộ ra.
    B("optic", -0.0095, 0.0095, 0.164, 0.1885, 0.004, 0.024, "metal", 0.002)


# Phần thêm cho ba khẩu đã có: đường ngắm cao hơn hộp khoá / tay kéo để nửa dưới màn hình bớt bị che khi ngắm.
def optic_m416():
    red_dot(0.188, 0.160, 0.12)


def optic_ump45():
    red_dot(0.195, 0.127, 0.10)


def optic_sks():
    notch(0.15, 0.114, 0.146, gap=0.0045)
    post(0.536, 0.116, 0.146)


# ------------------------------------------------------------------ W29: ống phóng. Gốc = tay cầm cò; "mag" = đầu đạn lộ ở miệng ống.
def launcher_grip(y_top):
    P("furniture", [(-0.062, -0.068), (-0.026, -0.072), (0.022, y_top), (-0.028, y_top)], 0.03, "poly", 0.008)
    trigger(0.045, 0.048)


def build_rpg7():
    y = 0.095
    C("body", 0, y, -0.10, "z", 0.024, 0.80, "metal", 24)            # ống phóng; miệng z 0,30
    C("body", 0, y, 0.29, "z", 0.027, 0.02, "steel", 24)
    cone("body", y, -0.62, -0.50, 0.042, 0.024, "metal", 24)         # loa phụt sau: đuôi z −0,65 (ống dài 0,95 m)
    cone("body", y, -0.65, -0.62, 0.050, 0.042, "metal", 24)
    C("body", 0, y, -0.651, "z", 0.044, 0.002, "rubber", 24)
    C("furniture", 0, y, -0.25, "z", 0.032, 0.30, "darkwood", 24)        # ốp gỗ cách nhiệt + hai đai
    for z in (-0.40, -0.10):
        C("furniture", 0, y, z, "z", 0.0335, 0.016, "steel", 24)
    B("body", -0.014, 0.014, 0.046, 0.074, -0.035, 0.095, "metal", 0.003)
    T("body", [(0, 0.07, -0.035), (0, 0.082, -0.055), (0, 0.098, -0.062)], 0.0045, "steel")  # búa
    launcher_grip(0.05)
    P("furniture", [(-0.19, -0.05), (-0.158, -0.054), (-0.118, 0.066), (-0.162, 0.066)], 0.03, "darkwood", 0.009)  # tay nắm sau
    P("furniture", [(0.115, 0.054), (0.225, 0.054), (0.232, 0.076), (0.108, 0.076)], 0.048, "darkwood", 0.01)       # ốp tay trước
    notch(-0.03, 0.115, 0.158, node="body")
    post(0.265, 0.115, 0.158, node="body")
    # Kính PGO-7 bên trái.
    B("body", -0.048, -0.018, 0.088, 0.118, -0.02, 0.035, "metal", 0.003)
    B("body", -0.075, -0.037, 0.108, 0.15, -0.045, 0.06, "olive", 0.008)
    C("body", -0.056, 0.132, -0.068, "z", 0.017, 0.05, "rubber", 20)
    C("body", -0.056, 0.132, 0.078, "z", 0.024, 0.04, "olive", 20)
    C("body", -0.056, 0.132, 0.0985, "z", 0.020, 0.002, "rubber", 20)
    C("body", -0.056, 0.155, 0.01, "y", 0.008, 0.012, "metal", 12)
    # Đạn PG-7V (B41): chuôi nằm trong ống, đầu nổ lộ trước miệng.
    C("mag", 0, y, 0.22, "z", 0.019, 0.24, "metal", 16)
    cone("mag", y, 0.335, 0.385, 0.021, 0.0425, "olive", 24)
    C("mag", 0, y, 0.44, "z", 0.0425, 0.11, "olive", 24)
    C("mag", 0, y, 0.392, "z", 0.0432, 0.008, "brass", 24)
    cone("mag", y, 0.495, 0.61, 0.0425, 0.014, "olive", 24)
    C("mag", 0, y, 0.628, "z", 0.013, 0.036, "steel", 16)
    cone("mag", y, 0.646, 0.665, 0.011, 0.003, "metal", 16)


def build_igla():
    y = 0.11
    C("body", 0, y, -0.175, "z", 0.037, 1.55, "olive", 24)           # ống −0,95…0,60 (cả đầu đạn: 1,57 m)
    for z, w in ((0.575, 0.05), (-0.925, 0.05), (0.36, 0.016), (-0.52, 0.016)):
        C("body", 0, y, z, "z", 0.042, w, "poly", 24)
    C("body", 0, y, -0.951, "z", 0.033, 0.002, "rubber", 24)
    C("body", 0, y, 0.601, "z", 0.034, 0.002, "rubber", 24)
    B("body", -0.018, 0.018, 0.046, 0.077, -0.055, 0.10, "metal", 0.005)  # cơ cấu cò
    launcher_grip(0.05)
    # Khối pin / khí làm lạnh trước cò.
    B("body", -0.012, 0.012, 0.055, 0.078, 0.115, 0.165, "metal", 0.003)
    C("body", 0, 0.028, 0.14, "y", 0.03, 0.062, "olive", 20)
    C("body", 0, -0.006, 0.14, "y", 0.022, 0.012, "metal", 20)
    C("body", 0, 0.06, 0.14, "y", 0.033, 0.008, "steel", 20)
    P("furniture", [(0.215, 0.056), (0.31, 0.056), (0.318, 0.079), (0.207, 0.079)], 0.05, "poly", 0.01)
    notch(-0.04, 0.143, 0.185, node="body")
    post(0.42, 0.143, 0.185, node="body")
    B("body", -0.062, -0.034, 0.096, 0.128, 0.02, 0.10, "metal", 0.006)  # hộp hỏi-đáp bên trái
    # Đầu tự dẫn lộ ở miệng ống.
    C("mag", 0, y, 0.50, "z", 0.03, 0.20, "metal", 20)
    cone("mag", y, 0.601, 0.612, 0.029, 0.018, "steel", 24)
    cone("mag", y, 0.612, 0.62, 0.018, 0.004, "steel", 24)


def build_tow():
    y = 0.135  # ống thu còn 13 cm (thật ~18 cm) và dời tới trước: đúng cỡ thì che nửa màn hình người vác
    C("body", 0, y, 0.085, "z", 0.065, 1.17, "olive", 32)            # ống −0,50…0,67
    for z, w in ((0.645, 0.05), (-0.475, 0.05), (0.34, 0.02), (-0.20, 0.02)):
        C("body", 0, y, z, "z", 0.071, w, "tan", 32)
    for z in (-0.501, 0.671):
        C("body", 0, y, z, "z", 0.056, 0.002, "rubber", 32)
    B("body", -0.042, 0.042, 0.046, 0.08, -0.06, 0.17, "tan", 0.01)   # khối điều hướng
    launcher_grip(0.05)
    P("furniture", [(0.23, 0.052), (0.33, 0.052), (0.338, 0.075), (0.222, 0.075)], 0.05, "poly", 0.01)
    # Kính ngắm quang học bên trái.
    B("body", -0.15, -0.062, 0.095, 0.195, -0.04, 0.15, "tan", 0.018)
    C("body", -0.108, 0.16, -0.065, "z", 0.022, 0.05, "rubber", 20)
    C("body", -0.105, 0.14, 0.165, "z", 0.034, 0.035, "metal", 24)
    C("body", -0.105, 0.14, 0.1835, "z", 0.028, 0.002, "rubber", 24)
    C("body", -0.105, 0.20, 0.05, "y", 0.012, 0.016, "metal", 14)
    notch(-0.04, 0.195, 0.238, node="body")
    post(0.55, 0.195, 0.238, node="body")
    # Bệ ba chân (rút ngắn để vác được).
    C("tripod", 0, 0.052, 0.42, "y", 0.033, 0.045, "metal", 20)
    C("tripod", 0, 0.018, 0.42, "y", 0.022, 0.04, "steel", 16)
    for x, z in ((0.0, 0.65), (-0.23, 0.26), (0.23, 0.26)):
        T("tripod", [(0, 0.018, 0.42), (x, -0.30, z)], 0.013, "metal", 10)
        T("tripod", [(x * 0.55, -0.16, 0.42 + (z - 0.42) * 0.55), (0, -0.07, 0.42)], 0.006, "steel", 8)
        B("tripod", x - 0.022, x + 0.022, -0.315, -0.298, z - 0.022, z + 0.022, "metal", 0.004)
    # Mũi tên lửa ở miệng ống.
    C("mag", 0, y, 0.57, "z", 0.05, 0.19, "metal", 24)
    cone("mag", y, 0.672, 0.695, 0.043, 0.014, "tan", 24)


# Kính ngắm liền của AWM: ống tròn trên đúng trục ngắm 0,16. Lắp ống ngắm phụ kiện thì cả cụm "optic" tắt, còn ray.
def ring_mesh(node, y, z, r0, r1, key, seg=40):
    """Vành phẳng quay mặt về mắt (−z)."""
    bm = bmesh.new()
    vs = [[bm.verts.new((-r * math.cos(i * math.tau / seg), -z, y + r * math.sin(i * math.tau / seg))) for i in range(seg)] for r in (r0, r1)]
    for i in range(seg):
        j = (i + 1) % seg
        f = bm.faces.new((vs[0][i], vs[0][j], vs[1][j], vs[1][i]))
        f.normal_update()
        if f.normal.y < 0:
            f.normal_flip()
    add(node, new_object("part", bm, game_mat(key)))


def optic_awm():
    y, s = 0.16, 16
    rail_teeth(0.126, 0.06, 0.25)
    B("body", -0.011, 0.011, 0.110, 0.120, 0.06, 0.25, "metal", 0.001)
    C("optic", 0, y, 0.145, "z", 0.017, 0.19, "metal", s)              # thân ống 34 mm
    C("optic", 0, y, 0.015, "z", 0.022, 0.05, "metal", s)              # thị kính loe
    cone("optic", y, 0.04, 0.062, 0.022, 0.017, "metal", s)
    C("optic", 0, y, -0.009, "z", 0.0235, 0.012, "rubber", s)
    C("optic", 0, y, -0.0155, "z", 0.018, 0.002, "rubber", s)
    cone("optic", y, 0.23, 0.258, 0.017, 0.028, "metal", s)            # vật kính loe
    C("optic", 0, y, 0.282, "z", 0.028, 0.048, "metal", s)
    C("optic", 0, y, 0.307, "z", 0.0295, 0.006, "rubber", s)
    C("optic", 0, y, 0.3105, "z", 0.023, 0.002, "steel", s)
    for z in (0.085, 0.205):                                           # vòng kẹp + đế + ốc
        C("optic", 0, y, z, "z", 0.021, 0.018, "steel", s)
        B("optic", -0.008, 0.008, 0.124, y - 0.015, z - 0.009, z + 0.009, "metal", 0.002)
        for x in (-0.022, 0.022):
            B("optic", x - 0.004, x + 0.004, y - 0.006, y + 0.006, z - 0.006, z + 0.006, "metal", 0.001)
    C("optic", 0, y, 0.145, "z", 0.0195, 0.036, "metal", s)            # khối núm chỉnh
    for px, py, axis in ((0, y + 0.029, "y"), (0.029, y, "x"), (-0.029, y, "x")):
        C("optic", px, py, 0.145, axis, 0.0115 if px >= 0 else 0.013, 0.022, "metal", s)
        C("optic", px * 1.38, y + (py - y) * 1.38, 0.145, axis, 0.0125 if px >= 0 else 0.0105, 0.006, "steel", s)
    # Khung ngắm khi áp mắt (node "ads", game bật lúc ngắm và tắt thân ống): vành ống + chữ thập mảnh.
    z, r = 0.161, 0.037
    ring_mesh("ads", y, z, r, r + 0.007, "rubber")
    for d in (-1, 1):
        a, b = sorted((d * 0.005, d * r))
        B("ads", a, b, y - 0.00025, y + 0.00025, z, z + 0.0005, "rubber", 0)
        B("ads", -0.00025, 0.00025, y + a, y + b, z, z + 0.0005, "rubber", 0)
        a, b = sorted((d * 0.018, d * r))
        B("ads", a, b, y - 0.0008, y + 0.0008, z, z + 0.0005, "rubber", 0)
    B("ads", -0.0008, 0.0008, y - r, y - 0.018, z, z + 0.0005, "rubber", 0)

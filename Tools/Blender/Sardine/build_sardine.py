"""
Generador reproducible de la sardina del Pacífico (Sardinops sagax) para Unity 6.3 LTS (URP).
Misma dirección artística que el marlín (Tools/Blender/Marlin), optimizada para cientos de instancias.

Uso (desde la raíz del repositorio):
    blender -b --factory-startup -P Tools/Blender/Sardine/build_sardine.py

Opcionalmente:
    ... -- --blend <ruta.blend> --fbx <ruta.fbx> --textures <carpeta>

Convenciones (Blender, unidades = metros = unidades Unity):
    * Se modela con el morro en -Y; el objeto armadura se gira 180° en Z (en el .blend mira a +Y). Exportado con forward=-Z / up=Y: en Unity mira a +Z con +Y arriba.
    * Longitud total 1.35 (hocico y=-0.675, puntas de la cola y=+0.675). Pivote en (0,0,0) sobre el eje del cuerpo.
    * Dos mallas con el mismo esqueleto: Sardine_LOD0 y Sardine_LOD1 (Unity crea el LODGroup por el sufijo).
    * 4 huesos que deforman, como máximo 2 influencias por vértice.
    * Clips Swim_Glide / Swim / Swim_Burst: mismo ciclo y fase, sólo cambia la amplitud
      (0.35x / 1x / 1.8x) para mezclarlos en un Blend Tree por intensidad. Sin root motion.
"""

import argparse
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Quaternion, Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", "..", ".."))


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--blend", default=os.path.join(SCRIPT_DIR, "Sardine.blend"))
    p.add_argument("--fbx", default=os.path.join(REPO_ROOT, "Assets", "Art", "Sardine", "Sardine.fbx"))
    p.add_argument("--textures", default=os.path.join(REPO_ROOT, "Assets", "Art", "Sardine", "Textures"))
    p.add_argument("--tex-size", type=int, default=1024)
    return p.parse_args(argv)


# ----------------------------------------------------------------------------
# Utilidades
# ----------------------------------------------------------------------------
def smoothstep(e0, e1, x):
    t = np.clip((np.asarray(x, dtype=np.float64) - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def pchip(xs, ys):
    xs = np.asarray(xs, float)
    ys = np.asarray(ys, float)
    h = np.diff(xs)
    d = np.diff(ys) / h
    m = np.zeros_like(ys)
    m[0], m[-1] = d[0], d[-1]
    for i in range(1, len(xs) - 1):
        if d[i - 1] * d[i] <= 0:
            m[i] = 0.0
        else:
            w1, w2 = 2 * h[i] + h[i - 1], h[i] + 2 * h[i - 1]
            m[i] = (w1 + w2) / (w1 / d[i - 1] + w2 / d[i])

    def f(x):
        x = float(np.clip(x, xs[0], xs[-1]))
        i = int(np.clip(np.searchsorted(xs, x) - 1, 0, len(xs) - 2))
        t = (x - xs[i]) / h[i]
        return ((2 * t ** 3 - 3 * t ** 2 + 1) * ys[i] + (t ** 3 - 2 * t ** 2 + t) * h[i] * m[i]
                + (-2 * t ** 3 + 3 * t ** 2) * ys[i + 1] + (t ** 3 - t ** 2) * h[i] * m[i + 1])

    return f


def lerp(a, b, t):
    return a + (b - a) * t


# ----------------------------------------------------------------------------
# Perfil anatómico (nariz en -Y)
# ----------------------------------------------------------------------------
L = 1.35
Y_TIP = -0.675
Y_BODY_END = 0.40
Y_TAIL = 0.675

#           y      semialto  semiancho  centro z
BODY_KEYS = [
    (-0.675, 0.006, 0.004, -0.010),
    (-0.645, 0.034, 0.022, -0.006),
    (-0.590, 0.063, 0.040, -0.002),
    (-0.500, 0.092, 0.055, 0.000),
    (-0.320, 0.112, 0.064, 0.000),
    (-0.120, 0.108, 0.061, 0.000),
    (0.080, 0.090, 0.051, 0.000),
    (0.250, 0.060, 0.034, 0.000),
    (0.350, 0.036, 0.021, 0.000),
    (0.400, 0.030, 0.016, 0.000),
]
_ky = [k[0] for k in BODY_KEYS]
body_h = pchip(_ky, [k[1] for k in BODY_KEYS])
body_w = pchip(_ky, [k[2] for k in BODY_KEYS])
body_c = pchip(_ky, [k[3] for k in BODY_KEYS])


def body_point(y, theta):
    """theta = 0 en el dorso, pi en el vientre. Vientre algo más ancho que el dorso."""
    h, w, c = body_h(y), body_w(y), body_c(y)
    s, co = math.sin(theta), math.cos(theta)
    return Vector((w * s * (1.0 - 0.15 * co), y, c + h * co))


# ----------------------------------------------------------------------------
# Atlas UV
# ----------------------------------------------------------------------------
UV_RECTS = {
    "body": (0.000, 0.500, 1.000, 1.000),
    "caudal": (0.000, 0.000, 0.375, 0.500),
    "dorsal": (0.375, 0.250, 0.625, 0.500),
    "small_fin": (0.375, 0.000, 0.625, 0.250),
    "eye": (0.750, 0.250, 0.875, 0.375),
}
UV_MARGIN = 0.04


def atlas_uv(rect, u, v):
    u0, v0, u1, v1 = UV_RECTS[rect]
    m = UV_MARGIN
    return (u0 + (m + u * (1 - 2 * m)) * (u1 - u0), v0 + (m + v * (1 - 2 * m)) * (v1 - v0))


# ----------------------------------------------------------------------------
# Mallas
# ----------------------------------------------------------------------------
class Part:
    def __init__(self, name, kind="axis"):
        self.name = name
        self.kind = kind
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.meta = []

    def vert(self, co, **meta):
        meta.setdefault("y", co[1])
        self.meta.append(meta)
        return self.bm.verts.new(co)

    def face(self, verts, uvs):
        f = self.bm.faces.new(verts)
        for loop, uv in zip(f.loops, uvs):
            loop[self.uv].uv = uv
        return f


def build_body(part, ys, n_around):
    rings = [[part.vert(body_point(y, 2 * math.pi * j / n_around)) for j in range(n_around)] for y in ys]
    span = Y_BODY_END - Y_TIP

    def uv(y, j):
        return atlas_uv("body", (y - Y_TIP) / span, j / n_around)

    for i in range(len(ys) - 1):
        for j in range(n_around):
            jn = j + 1
            part.face([rings[i][j], rings[i + 1][j], rings[i + 1][jn % n_around], rings[i][jn % n_around]],
                      [uv(ys[i], j), uv(ys[i + 1], j), uv(ys[i + 1], jn), uv(ys[i], jn)])
    tip = part.vert(Vector((0.0, Y_TIP, body_c(Y_TIP))))
    for j in range(n_around):
        jn = j + 1
        part.face([tip, rings[0][jn % n_around], rings[0][j]],
                  [atlas_uv("body", 0.0, (j + 0.5) / n_around), uv(ys[0], jn), uv(ys[0], j)])
    end = rings[-1]
    cv = part.vert(sum((v.co for v in end), Vector()) / n_around)
    for j in range(n_around):
        jn = j + 1
        part.face([cv, end[j], end[jn % n_around]],
                  [atlas_uv("body", 1.0, (j + 0.5) / n_around), uv(ys[-1], j), uv(ys[-1], jn)])


def build_fin(part, rect, point_fn, normal, thick, na, nb):
    """Lámina cerrada con grosor. thick <= 0 crea una lámina de una sola cara por lado (2 caras, sin borde)."""
    normal = Vector(normal).normalized()
    top, bot = [], []
    for i in range(na):
        a = i / (na - 1)
        rt, rb = [], []
        for k in range(nb):
            b = k / (nb - 1)
            p = point_fn(a, b)
            t = thick * (1.0 - 0.7 * b) * 0.5
            rt.append(part.vert(p + normal * t, a=a, b=b))
            rb.append(part.vert(p - normal * t, a=a, b=b))
        top.append(rt)
        bot.append(rb)

    def uv(i, k):
        return atlas_uv(rect, i / (na - 1), k / (nb - 1))

    for i in range(na - 1):
        for k in range(nb - 1):
            q = [(i, k), (i + 1, k), (i + 1, k + 1), (i, k + 1)]
            part.face([top[a][b] for a, b in q], [uv(a, b) for a, b in q])
            qr = q[::-1]
            part.face([bot[a][b] for a, b in qr], [uv(a, b) for a, b in qr])
    border = [(i, 0) for i in range(na)] + [(na - 1, k) for k in range(1, nb)] + \
             [(i, nb - 1) for i in range(na - 2, -1, -1)] + [(0, k) for k in range(nb - 2, 0, -1)]
    for idx in range(len(border)):
        p0, p1 = border[idx], border[(idx + 1) % len(border)]
        part.face([top[p0[0]][p0[1]], bot[p0[0]][p0[1]], bot[p1[0]][p1[1]], top[p1[0]][p1[1]]],
                  [uv(*p0), uv(*p0), uv(*p1), uv(*p1)])


def caudal_point(a, b):
    """Aleta caudal profundamente ahorquillada."""
    s = 2 * a - 1
    root = Vector((0.0, 0.37, s * 0.026))
    tip = Vector((0.0, 0.515 + 0.16 * abs(s) ** 1.15, s * 0.205))
    p = root.lerp(tip, b)
    p.y += 0.012 * math.sin(math.pi * b) * abs(s)
    return p


def dorsal_point(a, b):
    y = lerp(-0.13, 0.03, a)
    root = Vector((0.0, y, body_c(y) + body_h(y) * 0.92))
    hgt = lerp(0.085, 0.022, a ** 0.8)
    return root + Vector((0.0, hgt * 0.45 * b, hgt * b))


def anal_point(a, b):
    y = lerp(0.16, 0.30, a)
    root = Vector((0.0, y, body_c(y) - body_h(y) * 0.92))
    hgt = lerp(0.035, 0.012, a)
    return root + Vector((0.0, hgt * 0.4 * b, -hgt * b))


def pectoral_point_fn(side):
    y0 = -0.47
    z0 = body_c(y0) - body_h(y0) * 0.55
    x0 = body_w(y0) * 0.80 * side
    r0, r1 = Vector((x0, y0 - 0.025, z0 + 0.004)), Vector((x0, y0 + 0.020, z0 - 0.010))
    tip = Vector((x0 + side * 0.040, y0 + 0.12, z0 - 0.050))

    def f(a, b):
        return r0.lerp(r1, a).lerp(tip + Vector((0, 0.030 * a, 0.006 * a)), b)

    normal = (tip - r0).cross(r1 - r0).normalized()
    return f, normal


def pelvic_point_fn(side):
    y0 = -0.05
    z0 = body_c(y0) - body_h(y0) * 0.95
    r0, r1 = Vector((side * 0.012, y0 - 0.018, z0)), Vector((side * 0.012, y0 + 0.016, z0))
    tip = Vector((side * 0.03, y0 + 0.070, z0 - 0.032))

    def f(a, b):
        return r0.lerp(r1, a).lerp(tip + Vector((0, 0.020 * a, 0.004 * a)), b)

    return f


def build_eye(part, side, n=10):
    """Ojo grande en disco ligeramente abombado (sólo la cara visible)."""
    ye, th, r = -0.565, 1.22, 0.026
    surf = body_point(ye, th)
    center = Vector((side * (abs(surf.x) + 0.002), ye, surf.z))
    nrm = Vector((side, 0.0, 0.18)).normalized()
    t1 = Vector((0, 1, 0))
    t2 = nrm.cross(t1).normalized()
    tip = part.vert(center + nrm * 0.006)
    ring = []
    for j in range(n):
        ang = 2 * math.pi * j / n
        ring.append(part.vert(center + (t1 * math.cos(ang) + t2 * math.sin(ang)) * r - nrm * 0.003))

    def uv(j):
        ang = 2 * math.pi * j / n
        return atlas_uv("eye", 0.5 + 0.5 * math.cos(ang), 0.5 + 0.5 * math.sin(ang))

    for j in range(n):
        jn = (j + 1) % n
        part.face([tip, ring[j], ring[jn]], [atlas_uv("eye", 0.5, 0.5), uv(j), uv(j + 1)])


def build_lod(level):
    parts = []
    if level == 0:
        ys = [float(v) for v in np.concatenate((np.linspace(-0.655, -0.47, 4, endpoint=False),
                                                 np.linspace(-0.47, Y_BODY_END, 10)))]
        body = Part("Body")
        build_body(body, ys, 10)
        parts.append(body)
        p = Part("Caudal", "caudal")
        build_fin(p, "caudal", caudal_point, (1, 0, 0), 0.008, 7, 4)
        parts.append(p)
        p = Part("Dorsal")
        build_fin(p, "dorsal", dorsal_point, (1, 0, 0), 0.006, 4, 3)
        parts.append(p)
        p = Part("Anal")
        build_fin(p, "small_fin", anal_point, (1, 0, 0), 0.004, 3, 2)
        parts.append(p)
        for side in (1, -1):
            f, nrm = pectoral_point_fn(side)
            p = Part("Pectoral", "head")
            build_fin(p, "small_fin", f, nrm, 0.004, 2, 3)
            parts.append(p)
            p = Part("Pelvic")
            build_fin(p, "small_fin", pelvic_point_fn(side), (1, 0, 0), 0.003, 2, 2)
            parts.append(p)
            p = Part("Eye", "head")
            build_eye(p, side)
            parts.append(p)
    else:
        ys = [float(v) for v in np.linspace(-0.62, Y_BODY_END, 7)]
        body = Part("Body")
        build_body(body, ys, 6)
        parts.append(body)
        p = Part("Caudal", "caudal")
        build_fin(p, "caudal", caudal_point, (1, 0, 0), 0.008, 3, 2)
        parts.append(p)
        p = Part("Dorsal")
        build_fin(p, "dorsal", dorsal_point, (1, 0, 0), 0.006, 2, 2)
        parts.append(p)
    return parts


# ----------------------------------------------------------------------------
# Esqueleto y pesos (máx. 2 huesos por vértice)
# ----------------------------------------------------------------------------
BONES = [
    ("Root", (0, 0, 0), (0, 0, 0.08), None, False),
    ("Head", (0, -0.30, 0), (0, -0.62, 0), "Root", True),
    ("Spine_1", (0, -0.30, 0), (0, -0.02, 0), "Root", True),
    ("Spine_2", (0, -0.02, 0), (0, 0.22, 0), "Spine_1", True),
    ("Tail", (0, 0.22, 0), (0, 0.62, 0), "Spine_2", True),
]
AXIS_WEIGHTS = [("Head", -0.42), ("Spine_1", -0.14), ("Spine_2", 0.12), ("Tail", 0.34)]


def axis_weights(y):
    names = [n for n, _ in AXIS_WEIGHTS]
    cs = [c for _, c in AXIS_WEIGHTS]
    if y <= cs[0]:
        return {names[0]: 1.0}
    if y >= cs[-1]:
        return {names[-1]: 1.0}
    i = int(np.searchsorted(cs, y)) - 1
    t = (y - cs[i]) / (cs[i + 1] - cs[i])
    t = t * t * (3 - 2 * t)
    return {names[i]: 1 - t, names[i + 1]: t}


def weights_for(part, meta):
    if part.kind == "head":
        return {"Head": 1.0}
    if part.kind == "caudal":
        return {"Tail": 1.0} if meta["b"] > 0.0 else axis_weights(meta["y"])
    return axis_weights(meta["y"])


def build_armature():
    arm_data = bpy.data.armatures.new("Sardine_Armature")
    arm = bpy.data.objects.new("Sardine_Armature", arm_data)
    bpy.context.scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm_data.edit_bones
    for name, head, tail, parent, deform in BONES:
        b = eb.new(name)
        b.head, b.tail, b.roll, b.use_deform = Vector(head), Vector(tail), 0.0, deform
        if parent:
            b.parent = eb[parent]
            b.use_connect = name in ("Spine_2", "Tail")
    bpy.ops.object.mode_set(mode="OBJECT")
    arm_data.display_type = "STICK"
    arm.show_in_front = True
    return arm


# ----------------------------------------------------------------------------
# Texturas (1024 color + 512 metálico/suavidad; sin normal map para abaratar)
# ----------------------------------------------------------------------------
def rect_local(U, V, rect):
    u0, v0, u1, v1 = UV_RECTS[rect]
    m = UV_MARGIN
    u = np.clip(((U - u0) / (u1 - u0) - m) / (1 - 2 * m), 0, 1)
    v = np.clip(((V - v0) / (v1 - v0) - m) / (1 - 2 * m), 0, 1)
    inside = (U >= u0) & (U < u1) & (V >= v0) & (V < v1)
    return u, v, inside


def mix(a, b, t):
    return a * (1 - np.asarray(t)[..., None]) + b * np.asarray(t)[..., None]


def generate_textures(size):
    xs = (np.arange(size) + 0.5) / size
    U, V = np.meshgrid(xs, xs)
    shape3 = U.shape + (3,)
    col = np.zeros(shape3)
    col[:] = (0.30, 0.36, 0.40)
    metal = np.zeros(U.shape)
    smooth = np.full(U.shape, 0.6)
    rng = np.random.default_rng(11)
    C = lambda *c: np.array(c, float)

    back = C(0.04, 0.17, 0.20)     # azul verdoso oscuro
    teal = C(0.10, 0.36, 0.40)
    silver = C(0.74, 0.78, 0.80)
    white = C(0.90, 0.92, 0.93)

    # ---------------- Cuerpo
    u, v, m = rect_local(U, V, "body")
    y = Y_TIP + u * (Y_BODY_END - Y_TIP)
    th = v * 2 * math.pi
    d = np.cos(th)
    s1 = smoothstep(0.92, 0.55, d)
    s2 = smoothstep(0.42, 0.18, d + 0.03 * np.sin(y * 30))
    s3 = smoothstep(-0.55, -0.90, d)
    c = mix(mix(mix(np.broadcast_to(back, shape3), teal, s1 * 0.8), silver, s2), white, s3)
    # Franja iridiscente fina en el límite dorso/flanco
    iri = smoothstep(0.05, 0.0, np.abs(d - 0.36)) * smoothstep(-0.60, -0.45, y)
    c = mix(c, C(0.35, 0.62, 0.66), 0.35 * iri)
    # Manchas oscuras laterales: una fila principal y otra tenue, a ambos lados
    hv = np.vectorize(lambda yy: math.sqrt(body_h(yy) * body_w(yy)))(np.linspace(Y_TIP, Y_BODY_END, 256))
    r_y = np.interp(y, np.linspace(Y_TIP, Y_BODY_END, 256), hv)
    spots = np.zeros(U.shape)
    side_th = np.where(th < math.pi, th, 2 * math.pi - th)   # simetría izquierda/derecha
    for row_d, y0, y1, step, rad, amp in ((0.28, -0.43, 0.12, 0.052, 0.0085, 1.0),
                                          (0.05, -0.33, -0.05, 0.075, 0.0070, 0.55)):
        th_row = math.acos(row_d)
        for i, yc in enumerate(np.arange(y0, y1 + 1e-6, step)):
            jitter = 0.008 * math.sin(i * 2.3)
            dy = y - (yc + jitter)
            dth = (side_th - th_row) * r_y
            rr = np.hypot(dy, dth)
            spots = np.maximum(spots, amp * smoothstep(rad, rad * 0.45, rr))
    c = mix(c, C(0.03, 0.05, 0.07), 0.85 * spots)
    # Opérculo (línea curva) y hocico más oscuro
    yg = -0.50 + 0.035 * d ** 2
    gill = smoothstep(0.007, 0.002, np.abs(y - yg)) * smoothstep(0.75, 0.5, d) * smoothstep(-0.9, -0.6, d)
    c = mix(c, C(0.20, 0.26, 0.30), 0.35 * gill)
    c = mix(c, C(0.55, 0.48, 0.32), 0.18 * smoothstep(-0.49, -0.53, y) * smoothstep(0.4, 0.0, d))  # brillo dorado
    snout = smoothstep(-0.60, -0.66, y)
    c = mix(c, C(0.10, 0.18, 0.22), 0.5 * snout * smoothstep(-0.3, 0.4, d))
    # Ojo pintado (visible en LOD1, que no tiene malla de ojo; en LOD0 queda bajo el disco)
    re = np.hypot(y + 0.565, (side_th - 1.22) * r_y) / 0.026
    c = mix(c, C(0.80, 0.82, 0.84), smoothstep(1.0, 0.9, re))
    c = mix(c, C(0.01, 0.01, 0.02), smoothstep(0.58, 0.50, re))
    c *= (1.0 + 0.03 * rng.normal(0, 1, U.shape))[..., None]
    col[m] = c[m]
    metal[m] = (0.15 + 0.65 * s2 * (1 - 0.8 * spots))[m]
    smooth[m] = (0.70 + 0.15 * s2)[m]

    # ---------------- Aletas (gris verdoso translúcido aparente)
    for rect, rays in (("caudal", 18), ("dorsal", 12), ("small_fin", 8)):
        a, b, m = rect_local(U, V, rect)
        ray = 0.5 + 0.5 * np.cos(2 * math.pi * a * rays)
        cc = mix(np.broadcast_to(C(0.20, 0.30, 0.33), shape3), C(0.42, 0.50, 0.52), smoothstep(0.1, 0.7, b))
        cc = cc * (0.88 + 0.12 * ray)[..., None]
        if rect == "caudal":
            cc = mix(cc, C(0.06, 0.12, 0.15), 0.7 * smoothstep(0.80, 1.0, b))  # borde oscuro
        col[m] = cc[m]
        metal[m] = 0.1
        smooth[m] = 0.55

    # ---------------- Ojo
    u, v, m = rect_local(U, V, "eye")
    r = np.hypot(u - 0.5, v - 0.5) * 2
    cc = mix(np.broadcast_to(C(0.80, 0.82, 0.84), shape3), C(0.01, 0.01, 0.02), smoothstep(0.58, 0.50, r))
    cc = mix(cc, C(0.30, 0.34, 0.36), smoothstep(0.85, 1.0, r))
    cc = mix(cc, C(0.95, 0.95, 0.97), 0.7 * smoothstep(0.12, 0.05, np.hypot(u - 0.40, v - 0.62)))
    col[m] = cc[m]
    metal[m] = (0.6 * smoothstep(0.50, 0.58, r))[m]
    smooth[m] = 0.92
    return np.clip(col, 0, 1), metal, np.clip(smooth, 0, 1)


def downsample(a, f):
    h, w = a.shape[:2]
    return a.reshape(h // f, f, w // f, f, *a.shape[2:]).mean(axis=(1, 3))


def save_image(name, rgba, path, non_color):
    h, w = rgba.shape[:2]
    img = bpy.data.images.new(name, w, h, alpha=True)
    if non_color:
        img.colorspace_settings.name = "Non-Color"
    img.alpha_mode = "CHANNEL_PACKED"
    img.pixels.foreach_set(rgba.astype(np.float32).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    return img


def build_textures(tex_dir, size):
    os.makedirs(tex_dir, exist_ok=True)
    col, metal, smooth = generate_textures(size)
    metal, smooth = downsample(metal, 2), downsample(smooth, 2)
    z = np.zeros_like(metal)
    return {
        "base": save_image("Sardine_BaseColor", np.dstack((col, np.ones(col.shape[:2]))),
                           os.path.join(tex_dir, "Sardine_BaseColor.png"), False),
        "mask": save_image("Sardine_MetallicSmoothness", np.dstack((metal, z, z, smooth)),
                           os.path.join(tex_dir, "Sardine_MetallicSmoothness.png"), True),
    }


def build_material(imgs):
    mat = bpy.data.materials.new("M_Sardine")
    if mat.node_tree is None:
        mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    out.location = (500, 0)
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.location = (200, 0)
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    tb = nt.nodes.new("ShaderNodeTexImage")
    tb.image, tb.location = imgs["base"], (-500, 200)
    nt.links.new(tb.outputs["Color"], bsdf.inputs["Base Color"])
    tm = nt.nodes.new("ShaderNodeTexImage")
    tm.image, tm.location = imgs["mask"], (-500, -100)
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    sep.location = (-200, 0)
    nt.links.new(tm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs[0], bsdf.inputs["Metallic"])
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation, inv.location = "SUBTRACT", (-200, -150)
    inv.inputs[0].default_value = 1.0
    nt.links.new(tm.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    return mat


# ----------------------------------------------------------------------------
# Animación de natación (subcarangiforme: la onda crece hacia la cola)
# ----------------------------------------------------------------------------
FPS = 30
CYCLE = 20  # frames: 0.667 s a velocidad 1 (1.5 Hz)
SWIM_AMP = {"Head": 3.0, "Spine_1": 3.5, "Spine_2": 8.0, "Tail": 17.0}
SWIM_PHASE = {"Head": math.pi + 0.35, "Spine_1": 0.0, "Spine_2": 0.95, "Tail": 1.9}
INTENSITIES = (("Swim_Glide", 0.35), ("Swim", 1.0), ("Swim_Burst", 1.8))


def key_swim(arm, name, scale):
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    arm.animation_data.action = act
    yaw = Vector((0, 0, 1))
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
    axes = {pb.name: (pb.bone.matrix_local.to_3x3().inverted() @ yaw).normalized() for pb in arm.pose.bones}
    for f in range(CYCLE + 1):
        ph = 2 * math.pi * f / CYCLE
        for pb in arm.pose.bones:
            if pb.name == "Root":
                continue
            deg = SWIM_AMP[pb.name] * scale * math.sin(ph - SWIM_PHASE[pb.name])
            pb.rotation_quaternion = Quaternion(axes[pb.name], math.radians(deg))
            pb.keyframe_insert("rotation_quaternion", frame=f, group=pb.name)
    act.use_frame_range = True
    act.frame_start, act.frame_end = 0, CYCLE
    act.use_cyclic = True
    track = arm.animation_data.nla_tracks.new()
    track.name = name
    track.strips.new(name, 0, act).name = name
    arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.rotation_quaternion = Quaternion()


# ----------------------------------------------------------------------------
# Ensamblado
# ----------------------------------------------------------------------------
def make_object(name, parts, mat, group_names):
    objs = []
    for part in parts:
        weights = [weights_for(part, m) for m in part.meta]
        if part.name != "Eye":  # el disco del ojo ya tiene el orden correcto (abierto por detrás)
            bmesh.ops.recalc_face_normals(part.bm, faces=part.bm.faces)
        me = bpy.data.meshes.new(part.name)
        part.bm.to_mesh(me)
        obj = bpy.data.objects.new(part.name, me)
        bpy.context.scene.collection.objects.link(obj)
        for g in group_names:
            obj.vertex_groups.new(name=g)
        for idx, w in enumerate(weights):
            tot = sum(w.values())
            for g, val in w.items():
                if val > 1e-4:
                    obj.vertex_groups[g].add([idx], val / tot, "REPLACE")
        me.materials.append(mat)
        objs.append(obj)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    obj = objs[0]
    obj.name = obj.data.name = name
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))
    obj.data.update()
    return obj


def main():
    args = parse_args()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    sc = bpy.context.scene
    sc.unit_settings.system, sc.unit_settings.scale_length = "METRIC", 1.0
    sc.render.fps = FPS
    sc.frame_start, sc.frame_end = 0, CYCLE

    imgs = build_textures(args.textures, args.tex_size)
    mat = build_material(imgs)
    arm = build_armature()
    groups = [b.name for b in arm.data.bones if b.use_deform]

    meshes = []
    for level in (0, 1):
        obj = make_object("Sardine_LOD%d" % level, build_lod(level), mat, groups)
        obj.parent = arm
        obj.modifiers.new("Armature", "ARMATURE").object = arm
        meshes.append(obj)
    meshes[1].hide_set(True)  # LOD1 oculto en la vista de Blender; se exporta igual

    arm.animation_data_create()
    for name, scale in INTENSITIES:
        key_swim(arm, name, scale)

    # Unity compensa el sistema de ejes declarado en el FBX, así que la opción Forward del exportador
    # no cambia la orientación final. Para que el modelo mire a +Z en Unity se gira el objeto armadura
    # (y la malla hija) 180° sobre el eje vertical: en Blender queda mirando hacia +Y.
    # Las animaciones son locales a los huesos y no se ven afectadas.
    arm.rotation_mode = "XYZ"
    arm.rotation_euler = (0.0, 0.0, math.pi)
    bpy.context.view_layer.update()

    blend_dir = os.path.dirname(os.path.abspath(args.blend))
    os.makedirs(blend_dir, exist_ok=True)
    for img in imgs.values():
        img.filepath = bpy.path.relpath(os.path.abspath(img.filepath_raw), start=blend_dir)
    if os.path.exists(args.blend):
        os.remove(args.blend)
    bpy.ops.wm.save_as_mainfile(filepath=args.blend, relative_remap=False)

    os.makedirs(os.path.dirname(args.fbx), exist_ok=True)
    meshes[1].hide_set(False)
    bpy.ops.object.select_all(action="DESELECT")
    for o in [arm] + meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(
        filepath=args.fbx, use_selection=True, object_types={"ARMATURE", "MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
        use_space_transform=True, bake_space_transform=False, use_mesh_modifiers=False,
        mesh_smooth_type="FACE", use_tspace=False, add_leaf_bones=False,
        primary_bone_axis="Y", secondary_bone_axis="X", armature_nodetype="NULL",
        bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=True,
        bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True,
        bake_anim_step=1.0, bake_anim_simplify_factor=0.0, path_mode="RELATIVE", embed_textures=False,
    )
    for o in meshes:
        tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
        print("SARDINE_LOD %s verts=%d tris=%d" % (o.name, len(o.data.vertices), tris))
    print("SARDINE_BUILD_OK bones=%d -> %s" % (len(arm.data.bones), args.fbx))


if __name__ == "__main__":
    main()

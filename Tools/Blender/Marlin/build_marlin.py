"""
Generador reproducible del marlín rayado (Kajikia audax) para Unity 6.3 LTS (URP).

Uso (desde la raíz del repositorio):
    blender -b --factory-startup -P Tools/Blender/Marlin/build_marlin.py

Opcionalmente:
    blender -b --factory-startup -P Tools/Blender/Marlin/build_marlin.py -- \
        --blend Tools/Blender/Marlin/Marlin.blend \
        --fbx Assets/Art/Marlin/Marlin.fbx \
        --textures Assets/Art/Marlin/Textures

Convenciones (Blender, unidades = metros = unidades Unity):
    * La geometría se modela con el morro en -Y y al final el objeto armadura se gira 180° en Z,
      así que en el .blend el marlín mira hacia +Y. Exportado con forward=-Z / up=Y, Unity lo ve
      mirando hacia +Z con +Y arriba (verificado midiendo el prefab dentro de Unity).
    * Longitud total 4.0 (punta del pico y=-2.0, puntas de la cola y=+2.0).
    * Pivote en (0,0,0): centro de la longitud, sobre el eje del cuerpo.
    * Animaciones en el sitio: el hueso Root nunca se anima (sin root motion).
"""

import argparse
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Quaternion, Vector

# ----------------------------------------------------------------------------
# Rutas
# ----------------------------------------------------------------------------
SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", "..", ".."))


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--blend", default=os.path.join(SCRIPT_DIR, "Marlin.blend"))
    p.add_argument("--fbx", default=os.path.join(REPO_ROOT, "Assets", "Art", "Marlin", "Marlin.fbx"))
    p.add_argument("--textures", default=os.path.join(REPO_ROOT, "Assets", "Art", "Marlin", "Textures"))
    p.add_argument("--tex-size", type=int, default=2048)
    return p.parse_args(argv)


# ----------------------------------------------------------------------------
# Utilidades numéricas
# ----------------------------------------------------------------------------
def smoothstep(e0, e1, x):
    t = np.clip((np.asarray(x, dtype=np.float64) - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def pchip(xs, ys):
    """Interpolador cúbico monótono (Fritsch-Carlson): suave y sin sobreoscilaciones."""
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
        h00 = 2 * t ** 3 - 3 * t ** 2 + 1
        h10 = t ** 3 - 2 * t ** 2 + t
        h01 = -2 * t ** 3 + 3 * t ** 2
        h11 = t ** 3 - t ** 2
        return h00 * ys[i] + h10 * h[i] * m[i] + h01 * ys[i + 1] + h11 * h[i] * m[i + 1]

    return f


def lerp(a, b, t):
    return a + (b - a) * t


# ----------------------------------------------------------------------------
# Perfil anatómico (Blender: nariz en -Y)
# ----------------------------------------------------------------------------
Y_TIP = -2.0      # punta del pico
Y_BODY_END = 1.50  # fin del pedúnculo caudal (el resto lo cubre la aleta caudal)
Y_TAIL = 2.0      # puntas de la aleta caudal

#           y      semialto h   semiancho w   centro z
BODY_KEYS = [
    (-2.00, 0.004, 0.004, 0.020),
    (-1.75, 0.010, 0.011, 0.024),
    (-1.50, 0.017, 0.019, 0.028),
    (-1.30, 0.027, 0.029, 0.030),
    (-1.18, 0.060, 0.050, 0.025),
    (-1.05, 0.125, 0.085, 0.008),
    (-0.88, 0.200, 0.120, 0.000),
    (-0.60, 0.262, 0.148, 0.000),
    (-0.30, 0.280, 0.155, 0.000),
    (0.00, 0.265, 0.150, 0.000),
    (0.40, 0.215, 0.127, 0.000),
    (0.80, 0.150, 0.092, 0.000),
    (1.15, 0.088, 0.056, 0.000),
    (1.38, 0.052, 0.040, 0.000),
    (1.50, 0.042, 0.032, 0.000),
]
_ky = [k[0] for k in BODY_KEYS]
body_h = pchip(_ky, [k[1] for k in BODY_KEYS])
body_w = pchip(_ky, [k[2] for k in BODY_KEYS])
body_c = pchip(_ky, [k[3] for k in BODY_KEYS])


def keel(y):
    """Quillas laterales del pedúnculo caudal."""
    return 0.022 * float(smoothstep(1.10, 1.30, y)) * (1.0 - 0.3 * float(smoothstep(1.42, 1.50, y)))


def body_point(y, theta):
    """theta = 0 en el dorso, pi en el vientre."""
    h, w, c = body_h(y), body_w(y), body_c(y)
    s, co = math.sin(theta), math.cos(theta)
    x = w * s * (1.0 - 0.12 * co) + keel(y) * math.copysign(abs(s) ** 12, s)
    z = c + h * co
    return Vector((x, y, z))


# ----------------------------------------------------------------------------
# Atlas UV (u0, v0, u1, v1)
# ----------------------------------------------------------------------------
UV_RECTS = {
    "body": (0.000, 0.500, 1.000, 1.000),
    "dorsal": (0.000, 0.250, 0.500, 0.500),
    "caudal": (0.500, 0.250, 0.750, 0.500),
    "pectoral": (0.750, 0.250, 1.000, 0.375),
    "pelvic": (0.750, 0.375, 1.000, 0.500),
    "anal": (0.000, 0.125, 0.250, 0.250),
    "small_fin": (0.250, 0.125, 0.375, 0.250),
    "jaw": (0.500, 0.125, 0.750, 0.250),
    "eye": (0.750, 0.000, 0.875, 0.125),
    "mouth": (0.875, 0.000, 1.000, 0.125),
}
UV_MARGIN = 0.03


def atlas_uv(rect_name, u, v):
    u0, v0, u1, v1 = UV_RECTS[rect_name]
    m = UV_MARGIN
    return (u0 + (m + u * (1 - 2 * m)) * (u1 - u0), v0 + (m + v * (1 - 2 * m)) * (v1 - v0))


# ----------------------------------------------------------------------------
# Construcción de mallas
# ----------------------------------------------------------------------------
class Part:
    """Una pieza de malla con sus parámetros por vértice para el pesado."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.meta = []  # metadatos por vértice (dict)

    def vert(self, co, **meta):
        v = self.bm.verts.new(co)
        self.meta.append(meta)
        return v

    def face(self, verts, uvs):
        f = self.bm.faces.new(verts)
        for loop, uv in zip(f.loops, uvs):
            loop[self.uv].uv = uv
        return f


def build_tube(part, rect, ys, ring_fn, n_around, close_start_point=None, close_end=True):
    """Tubo de anillos. ring_fn(y, theta) -> Vector. UV: u = a lo largo, v = alrededor."""
    y0, y1 = ys[0], ys[-1]
    rings = []
    for y in ys:
        ring = [part.vert(ring_fn(y, 2 * math.pi * j / n_around), y=y, theta=2 * math.pi * j / n_around)
                for j in range(n_around)]
        rings.append(ring)

    def uv(y, j):
        u = (y - y0) / (y1 - y0) if close_start_point is None else (y - close_start_point[1]) / (y1 - close_start_point[1])
        return atlas_uv(rect, u, j / n_around)

    for i in range(len(ys) - 1):
        for j in range(n_around):
            jn = j + 1
            a, b = rings[i][j], rings[i][jn % n_around]
            c, d = rings[i + 1][jn % n_around], rings[i + 1][j]
            part.face([a, d, c, b], [uv(ys[i], j), uv(ys[i + 1], j), uv(ys[i + 1], jn), uv(ys[i], jn)])

    if close_start_point is not None:
        tip = part.vert(close_start_point, y=close_start_point[1], theta=0.0)
        for j in range(n_around):
            jn = j + 1
            part.face([tip, rings[0][j], rings[0][jn % n_around]],
                      [atlas_uv(rect, 0.0, (j + 0.5) / n_around), uv(ys[0], j), uv(ys[0], jn)])
    if close_end:
        last = rings[-1]
        cy = ys[-1]
        center = sum((v.co for v in last), Vector()) / len(last)
        cv = part.vert(center, y=cy, theta=0.0)
        for j in range(n_around):
            jn = j + 1
            part.face([cv, last[jn % n_around], last[j]],
                      [atlas_uv(rect, 1.0, (j + 0.5) / n_around), uv(cy, jn), uv(cy, j)])
    return rings


def build_fin(part, rect, point_fn, normal, thick_fn, na, nb):
    """Aleta como lámina cerrada con grosor.
    point_fn(a, b) -> Vector, a en [0,1] a lo largo de la cuerda/columnas, b en [0,1] base->punta.
    """
    normal = Vector(normal).normalized()
    top, bot = [], []
    for i in range(na):
        a = i / (na - 1)
        rt, rb = [], []
        for k in range(nb):
            b = k / (nb - 1)
            p = point_fn(a, b)
            t = thick_fn(a, b) * 0.5
            rt.append(part.vert(p + normal * t, a=a, b=b, y=p.y))
            rb.append(part.vert(p - normal * t, a=a, b=b, y=p.y))
        top.append(rt)
        bot.append(rb)

    def uv(i, k):
        return atlas_uv(rect, i / (na - 1), k / (nb - 1))

    for i in range(na - 1):
        for k in range(nb - 1):
            q = [(i, k), (i + 1, k), (i + 1, k + 1), (i, k + 1)]
            part.face([top[a][b] for a, b in q], [uv(a, b) for a, b in q])
            qr = list(reversed(q))
            part.face([bot[a][b] for a, b in qr], [uv(a, b) for a, b in qr])

    # Borde: recorrer el contorno de la rejilla
    border = [(i, 0) for i in range(na)] + [(na - 1, k) for k in range(1, nb)] + \
             [(i, nb - 1) for i in range(na - 2, -1, -1)] + [(0, k) for k in range(nb - 2, 0, -1)]
    for idx in range(len(border)):
        p0 = border[idx]
        p1 = border[(idx + 1) % len(border)]
        part.face([top[p0[0]][p0[1]], bot[p0[0]][p0[1]], bot[p1[0]][p1[1]], top[p1[0]][p1[1]]],
                  [uv(*p0), uv(*p0), uv(*p1), uv(*p1)])


def sample_ys():
    segs = [
        np.linspace(-1.985, -1.30, 8, endpoint=False),
        np.linspace(-1.30, -0.80, 12, endpoint=False),
        np.linspace(-0.80, 0.90, 17, endpoint=False),
        np.linspace(0.90, Y_BODY_END, 12),
    ]
    return [float(v) for v in np.concatenate(segs)]


def build_body():
    part = Part("Body")
    build_tube(part, "body", sample_ys(), body_point, 24,
               close_start_point=Vector((0.0, Y_TIP, body_c(Y_TIP))), close_end=True)
    return part


# Mandíbula inferior: arista superior bajo el pico, inferior asomando bajo la cabeza
JAW_Y = [-1.44, -1.30, -1.15, -1.00]
jaw_top = pchip(JAW_Y, [0.008, 0.004, -0.030, -0.060])
jaw_bot = pchip(JAW_Y, [0.000, -0.045, -0.085, -0.150])
jaw_wid = pchip(JAW_Y, [0.006, 0.026, 0.052, 0.075])
JAW_HINGE = Vector((0.0, -1.00, -0.075))


def jaw_point(y, theta):
    top, bot, w = jaw_top(y), jaw_bot(y), jaw_wid(y)
    c, h = 0.5 * (top + bot), 0.5 * (top - bot)
    return Vector((w * math.sin(theta), y, c + h * math.cos(theta)))


def build_jaw():
    part = Part("Jaw")
    ys = [float(v) for v in np.linspace(-1.00, -1.43, 12)]
    build_tube(part, "jaw", ys, jaw_point, 12, close_start_point=None, close_end=True)
    # Tapa posterior (dentro de la cabeza) y punta
    return part


def build_mouth():
    """Cavidad bucal oscura, oculta dentro de la mandíbula cuando está cerrada."""
    part = Part("Mouth")
    ys = [float(v) for v in np.linspace(-1.02, -1.42, 10)]

    def ring(y, theta):
        top = body_c(y)
        bot = 0.5 * (jaw_top(y) + jaw_bot(y))
        c, h = 0.5 * (top + bot), 0.5 * (top - bot)
        return Vector((0.55 * jaw_wid(y) * math.sin(theta), y, c + h * math.cos(theta)))

    build_tube(part, "mouth", ys, ring, 8, close_end=True)
    return part


def build_eyes():
    parts = []
    ye, th = -1.035, 1.05
    r = 0.046
    for side in (1, -1):
        part = Part("Eye_" + ("L" if side > 0 else "R"))
        surf = body_point(ye, th)
        center = Vector((side * (abs(surf.x) - 0.012), ye, surf.z))
        ret = bmesh.ops.create_uvsphere(part.bm, u_segments=14, v_segments=8, radius=r)
        for v in ret["verts"]:
            v.co = Vector((v.co.x * 0.45, v.co.y, v.co.z)) + center
            part.meta.append({"y": v.co.y})
        for f in part.bm.faces:
            for loop in f.loops:
                co = loop.vert.co
                loop[part.uv].uv = atlas_uv("eye", 0.5 + (co.y - center.y) / (2 * r), 0.5 + (co.z - center.z) / (2 * r))
        parts.append(part)
    return parts


def dorsal_profile():
    return pchip([0.0, 0.04, 0.12, 0.25, 0.40, 0.60, 0.85, 1.0],
                 [0.40, 0.60, 0.52, 0.24, 0.12, 0.09, 0.08, 0.03])


def build_fins():
    parts = []

    # --- Primera dorsal: lóbulo anterior alto, después baja a lo largo del dorso
    H = dorsal_profile()
    part = Part("Fin_Dorsal")

    def dorsal(a, b):
        y = lerp(-0.88, 0.97, a)
        root = Vector((0.0, y, body_c(y) + body_h(y) * 0.93))
        hgt = H(a)
        return root + Vector((0.0, hgt * 0.38 * b ** 1.3, hgt * b))

    build_fin(part, "dorsal", dorsal, (1, 0, 0), lambda a, b: 0.016 * (1 - b) + 0.003, 26, 7)
    part.kind = "dorsal"
    parts.append(part)

    # --- Segunda dorsal y segunda anal (pequeñas)
    for name, sign in (("Fin_Dorsal2", 1.0), ("Fin_Anal2", -1.0)):
        part = Part(name)

        def small(a, b, sign=sign):
            y = lerp(1.18, 1.31, a)
            root = Vector((0.0, y, body_c(y) + sign * body_h(y) * 0.9))
            hgt = lerp(0.075, 0.02, a)
            return root + Vector((0.0, hgt * 0.5 * b, sign * hgt * b))

        build_fin(part, "small_fin", small, (1, 0, 0), lambda a, b: 0.010 * (1 - b) + 0.003, 5, 4)
        part.kind = "spine"
        parts.append(part)

    # --- Primera anal
    part = Part("Fin_Anal")
    HA = pchip([0.0, 0.15, 0.5, 1.0], [0.17, 0.23, 0.10, 0.04])

    def anal(a, b):
        y = lerp(0.36, 0.86, a)
        root = Vector((0.0, y, body_c(y) - body_h(y) * 0.93))
        hgt = HA(a)
        return root + Vector((0.0, hgt * 0.45 * b, -hgt * b))

    build_fin(part, "anal", anal, (1, 0, 0), lambda a, b: 0.012 * (1 - b) + 0.003, 10, 5)
    part.kind = "spine"
    parts.append(part)

    # --- Aleta caudal ahorquillada (forma de media luna)
    part = Part("Fin_Caudal")

    def caudal(a, b):
        s = 2 * a - 1
        root = Vector((0.0, 1.40, s * 0.055))
        span = 0.62 if s > 0 else 0.57
        tip = Vector((0.0, 1.62 + 0.38 * abs(s) ** 1.25, s * span))
        p = root.lerp(tip, b)
        # leve curvatura de los lóbulos hacia atrás
        p.y += 0.035 * math.sin(math.pi * b) * abs(s)
        return p

    build_fin(part, "caudal", caudal, (1, 0, 0), lambda a, b: 0.022 * (1 - b) ** 1.5 + 0.003, 23, 9)
    part.kind = "caudal"
    parts.append(part)

    # --- Pectorales (largas y falcadas) y pélvicas (finas)
    for side in (1, -1):
        sfx = "L" if side > 0 else "R"
        yr = -0.80
        zr = body_c(yr) - body_h(yr) * 0.42
        xr = body_w(yr) * 0.88 * side
        root_lead = Vector((xr, -0.88, zr))
        root_trail = Vector((xr, -0.72, zr - 0.01))
        tip = Vector((xr + side * 0.13, -0.24, zr - 0.20))
        tip_trail = tip + Vector((0.0, 0.035, 0.0))
        chord = root_trail - root_lead
        normal = (tip - root_lead).cross(chord).normalized()

        def pect(a, b, rl=root_lead, rt=root_trail, t0=tip, t1=tip_trail, side=side):
            r = rl.lerp(rt, a)
            t = t0.lerp(t1, a)
            p = r.lerp(t, b)
            # curvatura falcada y leve arqueo hacia fuera
            p += Vector((side * 0.03, 0.05, -0.02)) * math.sin(math.pi * b)
            return p

        part = Part("Fin_Pectoral_" + sfx)
        build_fin(part, "pectoral", pect, normal, lambda a, b: 0.012 * (1 - b) + 0.003, 6, 9)
        part.kind = "pectoral"
        part.side = sfx
        part.root = root_lead.lerp(root_trail, 0.5)
        part.tip = tip
        parts.append(part)

        yp = -0.58
        zp = body_c(yp) - body_h(yp) * 0.96
        pr0 = Vector((side * 0.025, yp - 0.03, zp))
        pr1 = Vector((side * 0.025, yp + 0.02, zp))
        ptip = Vector((side * 0.05, yp + 0.40, zp - 0.10))

        def pelv(a, b, r0=pr0, r1=pr1, t=ptip):
            return r0.lerp(r1, a).lerp(t + Vector((0, 0.01 * a, 0)), b)

        part = Part("Fin_Pelvic_" + sfx)
        build_fin(part, "pelvic", pelv, (1, 0, 0), lambda a, b: 0.008 * (1 - b) + 0.002, 3, 6)
        part.kind = "spine"
        parts.append(part)

    return parts


# ----------------------------------------------------------------------------
# Esqueleto
# ----------------------------------------------------------------------------
BONES = [
    # nombre, cabeza, cola, padre, deforma
    ("Root", (0, 0, 0), (0, 0, 0.25), None, False),
    ("Spine_0", (0, -0.55, 0), (0, -0.10, 0), "Root", True),
    ("Spine_1", (0, -0.10, 0), (0, 0.35, 0), "Spine_0", True),
    ("Spine_2", (0, 0.35, 0), (0, 0.78, 0), "Spine_1", True),
    ("Spine_3", (0, 0.78, 0), (0, 1.12, 0), "Spine_2", True),
    ("Spine_4", (0, 1.12, 0), (0, 1.44, 0), "Spine_3", True),
    ("Tail", (0, 1.44, 0), (0, 1.95, 0), "Spine_4", True),
    ("Head", (0, -0.55, 0), (0, -1.25, 0.025), "Root", True),
    ("Bill", (0, -1.25, 0.025), (0, -2.0, 0.02), "Head", True),
    ("Jaw", tuple(JAW_HINGE), (0, -1.43, 0.0), "Head", True),
    ("Dorsal", (0, -0.80, 0.24), (0, -0.62, 0.78), "Spine_0", True),
]

# Centros (y) para el pesado suave a lo largo del eje
AXIS_WEIGHTS = [("Bill", -1.55), ("Head", -0.92), ("Spine_0", -0.33), ("Spine_1", 0.12),
                ("Spine_2", 0.56), ("Spine_3", 0.95), ("Spine_4", 1.28), ("Tail", 1.58)]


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


def blend(wa, wb, t):
    out = {}
    for k, v in wa.items():
        out[k] = out.get(k, 0.0) + v * (1 - t)
    for k, v in wb.items():
        out[k] = out.get(k, 0.0) + v * t
    return out


def part_weights(part, vert, meta):
    name = part.name
    y = meta.get("y", vert.co.y)
    if name == "Jaw":
        return {"Jaw": 1.0}
    if name.startswith("Eye") or name == "Mouth":
        return {"Head": 1.0}
    kind = getattr(part, "kind", "spine")
    base = axis_weights(y)
    if kind == "dorsal":
        a, b = meta["a"], meta["b"]
        front = 1.0 - float(smoothstep(0.15, 0.40, a))
        d = float(smoothstep(0.10, 0.60, b)) * front
        return blend(base, {"Dorsal": 1.0}, d)
    if kind == "pectoral":
        b = meta["b"]
        bone = "Pectoral_" + part.side
        return blend(axis_weights(part.root.y), {bone: 1.0}, float(smoothstep(0.0, 0.25, b)))
    if kind == "caudal":
        return blend(base, {"Tail": 1.0}, float(smoothstep(0.0, 0.25, meta["b"])))
    return base


def build_armature(fin_parts):
    arm_data = bpy.data.armatures.new("Marlin_Armature")
    arm = bpy.data.objects.new("Marlin_Armature", arm_data)
    bpy.context.scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm_data.edit_bones
    bones = list(BONES)
    for p in fin_parts:
        if getattr(p, "kind", "") == "pectoral":
            bones.append(("Pectoral_" + p.side, tuple(p.root), tuple(p.tip), "Head", True))
    for name, head, tail, parent, deform in bones:
        b = eb.new(name)
        b.head, b.tail = Vector(head), Vector(tail)
        b.roll = 0.0
        b.use_deform = deform
        if parent:
            b.parent = eb[parent]
            b.use_connect = (Vector(head) - eb[parent].tail).length < 1e-5 and name.startswith(("Spine", "Tail"))
    bpy.ops.object.mode_set(mode="OBJECT")
    arm_data.display_type = "STICK"
    arm.show_in_front = True
    return arm


# ----------------------------------------------------------------------------
# Texturas procedurales (numpy)
# ----------------------------------------------------------------------------
def rect_local(U, V, rect):
    u0, v0, u1, v1 = UV_RECTS[rect]
    m = UV_MARGIN
    u = np.clip(((U - u0) / (u1 - u0) - m) / (1 - 2 * m), 0, 1)
    v = np.clip(((V - v0) / (v1 - v0) - m) / (1 - 2 * m), 0, 1)
    inside = (U >= u0) & (U < u1) & (V >= v0) & (V < v1)
    return u, v, inside


def mix(a, b, t):
    t = np.asarray(t)[..., None]
    return a * (1 - t) + b * t


def generate_textures(size):
    W = size
    Hh = size
    xs = (np.arange(W) + 0.5) / W
    ys = (np.arange(Hh) + 0.5) / Hh
    U, V = np.meshgrid(xs, ys)
    col = np.zeros((Hh, W, 3))
    col[:] = (0.05, 0.08, 0.20)
    metal = np.zeros((Hh, W))
    smooth = np.full((Hh, W), 0.5)
    height = np.zeros((Hh, W))
    rng = np.random.default_rng(7)

    C = lambda *c: np.array(c, float)
    back = C(0.035, 0.065, 0.17)
    cobalt = C(0.08, 0.22, 0.48)
    silver = C(0.72, 0.76, 0.82)
    white = C(0.88, 0.90, 0.93)
    stripe = C(0.48, 0.66, 0.98)

    # ---------------- Cuerpo
    u, v, m = rect_local(U, V, "body")
    y = Y_TIP + u * (Y_BODY_END - Y_TIP)
    th = v * 2 * math.pi
    d = np.cos(th)
    wave = 0.05 * np.sin(y * 9.0 + 0.7)
    s1 = smoothstep(0.90, 0.35, d)
    s2 = smoothstep(0.12, -0.28, d + wave)
    s3 = smoothstep(-0.62, -0.95, d)
    c = mix(mix(mix(np.broadcast_to(back, U.shape + (3,)), cobalt, s1), silver, s2), white, s3)
    # Franjas verticales azuladas
    ys_ = y + 0.025 * np.sin(th * 3.0)
    q = np.mod((ys_ + 0.80) / 0.135, 1.0)
    sm = smoothstep(0.17, 0.08, np.abs(q - 0.5))
    fade_y = smoothstep(-0.86, -0.70, y) * smoothstep(1.30, 1.05, y)
    fade_d = smoothstep(0.80, 0.50, d) * smoothstep(-0.62, -0.30, d)
    sm = sm * fade_y * fade_d
    c = mix(c, stripe, 0.80 * sm)
    # Pico: más oscuro y uniforme
    bill = smoothstep(-1.22, -1.32, y)
    bill_col = mix(np.broadcast_to(C(0.05, 0.07, 0.12), U.shape + (3,)), C(0.30, 0.32, 0.36), smoothstep(0.3, -0.6, d))
    c = mix(c, bill_col, bill)
    # Línea del opérculo
    yg = -0.86 + 0.06 * d ** 2
    gill = smoothstep(0.010, 0.003, np.abs(y - yg)) * smoothstep(0.65, 0.4, d) * smoothstep(-0.85, -0.6, d)
    c = mix(c, C(0.02, 0.04, 0.10), 0.7 * gill)
    # Comisura de la boca: línea fina y oscura bajo el pico (la cavidad es una malla aparte)
    yl = -1.30 + 0.34 * smoothstep(-0.30, -0.80, d)
    lip = smoothstep(0.012, 0.004, np.abs(y - yl)) * smoothstep(-0.25, -0.40, d) * smoothstep(-0.98, -0.88, d)
    c = mix(c, C(0.05, 0.06, 0.10), 0.6 * lip)
    # Línea lateral sutil
    lat = smoothstep(0.012, 0.0, np.abs(d - 0.18 - 0.03 * np.sin(y * 4))) * fade_y
    c = mix(c, C(0.55, 0.70, 0.95), 0.25 * lat)
    noise = rng.normal(0, 1, U.shape)
    c *= (1.0 + 0.025 * noise)[..., None]
    col[m] = c[m]
    metal[m] = (0.10 + 0.50 * s2 * (1 - bill))[m]
    smooth[m] = (0.72 + 0.08 * s2)[m]
    height[m] = (-0.8 * gill + 0.15 * noise * 0.2 + 0.15 * sm)[m]

    # ---------------- Aletas
    fin_base = C(0.04, 0.07, 0.22)
    fin_root = C(0.07, 0.15, 0.38)
    for rect, rays, base_col in (("dorsal", 34, C(0.05, 0.06, 0.22)), ("caudal", 26, fin_base),
                                 ("pectoral", 10, fin_base), ("pelvic", 5, fin_base),
                                 ("anal", 10, C(0.08, 0.12, 0.30)), ("small_fin", 5, fin_base)):
        a, b, m = rect_local(U, V, rect)
        ray = 0.5 + 0.5 * np.cos(2 * math.pi * a * rays)
        cc = mix(np.broadcast_to(fin_root, U.shape + (3,)), base_col, smoothstep(0.0, 0.35, b))
        cc = cc * (0.85 + 0.15 * ray)[..., None]
        cc = mix(cc, C(0.02, 0.03, 0.08), 0.5 * smoothstep(0.85, 1.0, b))
        if rect == "dorsal":
            # manchas oscuras difusas en la membrana
            spots = smoothstep(0.55, 0.85, 0.5 + 0.5 * np.sin(a * 60.0) * np.sin(b * 9.0 + a * 13.0))
            cc = mix(cc, C(0.02, 0.03, 0.12), 0.45 * spots * smoothstep(0.2, 0.5, b))
        col[m] = cc[m]
        metal[m] = 0.05
        smooth[m] = 0.55
        height[m] = (0.6 * ray * (1 - 0.6 * b))[m]

    # ---------------- Mandíbula
    u, v, m = rect_local(U, V, "jaw")
    d = np.cos(v * 2 * math.pi)
    cc = mix(np.broadcast_to(C(0.62, 0.65, 0.70), U.shape + (3,)), C(0.14, 0.06, 0.07), smoothstep(0.1, 0.5, d))
    cc = mix(cc, C(0.25, 0.27, 0.32), smoothstep(0.6, 1.0, u) * smoothstep(0.5, -0.2, d))
    col[m] = cc[m]
    metal[m] = (0.4 * smoothstep(0.4, 0.0, d))[m]
    smooth[m] = 0.7

    # ---------------- Ojo
    u, v, m = rect_local(U, V, "eye")
    r = np.hypot(u - 0.5, v - 0.5) * 2
    cc = np.broadcast_to(C(0.08, 0.10, 0.16), U.shape + (3,)).copy()
    cc = mix(cc, C(0.62, 0.56, 0.38), smoothstep(0.80, 0.72, r))
    cc = mix(cc, C(0.01, 0.01, 0.02), smoothstep(0.46, 0.40, r))
    hl = smoothstep(0.12, 0.05, np.hypot(u - 0.40, v - 0.60))
    cc = mix(cc, C(0.9, 0.9, 0.95), 0.6 * hl)
    col[m] = cc[m]
    metal[m] = (0.35 * smoothstep(0.80, 0.72, r) * smoothstep(0.40, 0.46, r))[m]
    smooth[m] = 0.92

    # ---------------- Cavidad bucal
    u, v, m = rect_local(U, V, "mouth")
    col[m] = C(0.15, 0.05, 0.06)
    smooth[m] = 0.6

    # Normal map (convención OpenGL, +Y; la misma que Unity)
    gy, gx = np.gradient(height)
    strength = 6.0
    n = np.dstack((-gx * strength, -gy * strength, np.ones_like(height)))
    n /= np.linalg.norm(n, axis=2, keepdims=True)

    col = np.clip(col, 0, 1)
    return col, metal, np.clip(smooth, 0, 1), n


def save_image(name, rgba, path, non_color):
    h, w = rgba.shape[:2]
    img = bpy.data.images.get(name) or bpy.data.images.new(name, w, h, alpha=True)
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
    col, metal, smooth, nrm = generate_textures(size)
    ones = np.ones(col.shape[:2])
    paths = {
        "base": os.path.join(tex_dir, "Marlin_BaseColor.png"),
        "mask": os.path.join(tex_dir, "Marlin_MetallicSmoothness.png"),
        "normal": os.path.join(tex_dir, "Marlin_Normal.png"),
    }
    imgs = {
        "base": save_image("Marlin_BaseColor", np.dstack((col, ones)), paths["base"], False),
        "mask": save_image("Marlin_MetallicSmoothness",
                           np.dstack((metal, np.zeros_like(metal), np.zeros_like(metal), smooth)), paths["mask"], True),
        "normal": save_image("Marlin_Normal", np.dstack((nrm * 0.5 + 0.5, ones)), paths["normal"], True),
    }
    return imgs


def build_material(imgs):
    mat = bpy.data.materials.new("M_Marlin")
    if mat.node_tree is None:  # Blender < 5: activar nodos explícitamente
        mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    out.location = (600, 0)
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.location = (300, 0)
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tb = nt.nodes.new("ShaderNodeTexImage")
    tb.image, tb.location, tb.label = imgs["base"], (-500, 250), "Base Color"
    nt.links.new(tb.outputs["Color"], bsdf.inputs["Base Color"])

    tm = nt.nodes.new("ShaderNodeTexImage")
    tm.image, tm.location, tm.label = imgs["mask"], (-500, 0), "Metallic (R) / Smoothness (A)"
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    sep.location = (-200, 50)
    nt.links.new(tm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs[0], bsdf.inputs["Metallic"])
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation, inv.location = "SUBTRACT", (-200, -100)
    inv.inputs[0].default_value = 1.0
    nt.links.new(tm.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])

    tn = nt.nodes.new("ShaderNodeTexImage")
    tn.image, tn.location, tn.label = imgs["normal"], (-500, -300), "Normal"
    nm = nt.nodes.new("ShaderNodeNormalMap")
    nm.location = (-200, -300)
    nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
    nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


# ----------------------------------------------------------------------------
# Animaciones (todas en el sitio; Root sin claves)
# ----------------------------------------------------------------------------
FPS = 30
WORLD_YAW = Vector((0, 0, 1))    # lateral (izquierda/derecha)
WORLD_PITCH = Vector((1, 0, 0))  # cabeceo / apertura de mandíbula
WORLD_ROLL = Vector((0, 1, 0))   # eje longitudinal

SWIM_AMP = {"Head": 2.2, "Spine_0": 1.5, "Spine_1": 2.5, "Spine_2": 4.5, "Spine_3": 7.0, "Spine_4": 9.0, "Tail": 13.0}
SWIM_PHASE = {"Head": math.pi + 0.3, "Spine_0": 0.0, "Spine_1": 0.55, "Spine_2": 1.1, "Spine_3": 1.65,
              "Spine_4": 2.2, "Tail": 2.85}


def local_axis(pb, world_axis):
    return (pb.bone.matrix_local.to_3x3().inverted() @ world_axis).normalized()


def swim_angles(phase, amp_scale=1.0):
    """Ángulos (grados) de la onda corporal para una fase en ciclos."""
    out = {}
    for name, amp in SWIM_AMP.items():
        out[name] = {"yaw": amp * amp_scale * math.sin(2 * math.pi * phase - SWIM_PHASE[name])}
    out["Dorsal"] = {"yaw": 3.5 * amp_scale * math.sin(2 * math.pi * phase - 0.9)}
    out["Pectoral_L"] = {"roll": 3.0 * math.sin(2 * math.pi * phase - 0.5)}
    out["Pectoral_R"] = {"roll": -3.0 * math.sin(2 * math.pi * phase - 0.5 + 0.4)}
    out["Jaw"] = {"pitch": 1.0 + 1.0 * math.sin(2 * math.pi * phase)}
    return out


def add(out, bone, key, deg):
    out.setdefault(bone, {})
    out[bone][key] = out[bone].get(key, 0.0) + deg


def attack_angles(f, n):
    t = f / n
    env = math.sin(math.pi * t) ** 2
    out = swim_angles(2.0 * t, 1.0 + 0.9 * env)            # dos coletazos rápidos, el doble de amplitud
    slash = 14.0 * math.sin(2 * math.pi * t) * math.sin(math.pi * t)  # barrido lateral del pico
    add(out, "Head", "yaw", slash)
    add(out, "Spine_0", "yaw", -0.15 * slash)
    add(out, "Dorsal", "yaw", 0.5 * slash)                  # el lóbulo dorsal acompaña a la cabeza
    add(out, "Head", "pitch", -3.0 * env)
    add(out, "Pectoral_L", "yaw", 18.0 * env)               # pectorales pegadas al cuerpo
    add(out, "Pectoral_R", "yaw", -18.0 * env)
    add(out, "Dorsal", "pitch", 6.0 * env)                 # dorsal erguida
    add(out, "Jaw", "pitch", 6.0 * env)
    return out


def bite_angles(f, n):
    t = f / n
    out = swim_angles(t, 0.7)
    # apertura: 0 -> 24° (f=4) -> sostener (f=6) -> cerrar (f=11)
    if f <= 4:
        j = smoothstep(0, 4, f)
    elif f <= 6:
        j = 1.0
    else:
        j = smoothstep(11, 6, f)
    add(out, "Jaw", "pitch", 24.0 * float(j))
    add(out, "Head", "pitch", -3.0 * float(j))
    return out


def key_action(arm, name, n_frames, angles_fn):
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    arm.animation_data.action = act
    pbs = arm.pose.bones
    for pb in pbs:
        pb.rotation_mode = "QUATERNION"
    axes = {pb.name: {"yaw": local_axis(pb, WORLD_YAW), "pitch": local_axis(pb, WORLD_PITCH),
                      "roll": local_axis(pb, WORLD_ROLL)} for pb in pbs}
    for f in range(n_frames + 1):
        ang = angles_fn(f, n_frames)
        for pb in pbs:
            if pb.name == "Root":
                continue
            q = Quaternion()
            for key in ("roll", "pitch", "yaw"):
                deg = ang.get(pb.name, {}).get(key, 0.0)
                if deg:
                    q = Quaternion(axes[pb.name][key], math.radians(deg)) @ q
            pb.rotation_quaternion = q
            pb.location = (0, 0, 0)
            pb.keyframe_insert("rotation_quaternion", frame=f, group=pb.name)
    act.use_frame_range = True
    act.frame_start, act.frame_end = 0, n_frames
    act.use_cyclic = name == "Swim"
    track = arm.animation_data.nla_tracks.new()
    track.name = name
    strip = track.strips.new(name, 0, act)
    strip.name = name
    arm.animation_data.action = None
    for pb in pbs:
        pb.rotation_quaternion = Quaternion()
    return act


def build_animations(arm):
    arm.animation_data_create()
    key_action(arm, "Swim", 30, lambda f, n: swim_angles(f / n))  # 1.0 s, ciclo cerrado
    key_action(arm, "Attack", 24, attack_angles)                 # 0.8 s
    key_action(arm, "Bite", 12, bite_angles)                     # 0.4 s


# ----------------------------------------------------------------------------
# Ensamblado
# ----------------------------------------------------------------------------
def part_to_object(part):
    bmesh.ops.recalc_face_normals(part.bm, faces=part.bm.faces)
    me = bpy.data.meshes.new(part.name)
    part.bm.to_mesh(me)
    obj = bpy.data.objects.new(part.name, me)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0  # sin copias .blend1
    sc = bpy.context.scene
    sc.unit_settings.system = "METRIC"
    sc.unit_settings.scale_length = 1.0
    sc.render.fps = FPS
    sc.frame_start, sc.frame_end = 0, 30


def main():
    args = parse_args()
    reset_scene()

    imgs = build_textures(args.textures, args.tex_size)
    mat = build_material(imgs)

    parts = [build_body(), build_jaw(), build_mouth()] + build_eyes()
    fins = build_fins()
    parts += fins

    arm = build_armature(fins)
    group_names = [b.name for b in arm.data.bones if b.use_deform]

    objs = []
    for part in parts:
        verts_meta = list(zip(part.bm.verts, part.meta))
        weights = [part_weights(part, v, m) for v, m in verts_meta]
        obj = part_to_object(part)
        for g in group_names:
            obj.vertex_groups.new(name=g)
        for idx, w in enumerate(weights):
            total = sum(w.values())
            for g, val in w.items():
                if val > 1e-4:
                    obj.vertex_groups[g].add([idx], val / total, "REPLACE")
        obj.data.materials.append(mat)
        objs.append(obj)

    # Unir en una sola malla (un SkinnedMeshRenderer, un material)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    body = objs[0]
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()
    body.name = "Marlin_Mesh"
    body.data.name = "Marlin_Mesh"
    body.data.polygons.foreach_set("use_smooth", [True] * len(body.data.polygons))
    body.data.update()

    body.parent = arm
    mod = body.modifiers.new("Armature", "ARMATURE")
    mod.object = arm

    build_animations(arm)

    # Unity compensa el sistema de ejes declarado en el FBX, así que la opción Forward del exportador
    # no cambia la orientación final. Para que el modelo mire a +Z en Unity se gira el objeto armadura
    # (y la malla hija) 180° sobre el eje vertical: en Blender queda mirando hacia +Y.
    # Las animaciones son locales a los huesos y no se ven afectadas.
    arm.rotation_mode = "XYZ"
    arm.rotation_euler = (0.0, 0.0, math.pi)
    bpy.context.view_layer.update()

    # Guardar .blend
    blend_dir = os.path.dirname(os.path.abspath(args.blend))
    os.makedirs(blend_dir, exist_ok=True)
    for img in imgs.values():  # rutas de textura relativas al .blend
        img.filepath = bpy.path.relpath(os.path.abspath(img.filepath_raw), start=blend_dir)
    if os.path.exists(args.blend):
        os.remove(args.blend)
    bpy.ops.wm.save_as_mainfile(filepath=args.blend, relative_remap=False)

    # Exportar FBX para Unity
    os.makedirs(os.path.dirname(args.fbx), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    body.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(
        filepath=args.fbx,
        use_selection=True,
        object_types={"ARMATURE", "MESH"},
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        use_space_transform=True,
        bake_space_transform=False,
        use_mesh_modifiers=False,
        mesh_smooth_type="FACE",
        use_tspace=True,
        add_leaf_bones=False,
        primary_bone_axis="Y",
        secondary_bone_axis="X",
        armature_nodetype="NULL",
        bake_anim=True,
        bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=True,
        bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True,
        bake_anim_step=1.0,
        bake_anim_simplify_factor=0.0,
        path_mode="RELATIVE",
        embed_textures=False,
    )

    tris = sum(len(p.vertices) - 2 for p in body.data.polygons)
    print("MARLIN_BUILD_OK verts=%d tris=%d bones=%d -> %s" % (len(body.data.vertices), tris, len(arm.data.bones), args.fbx))


if __name__ == "__main__":
    main()

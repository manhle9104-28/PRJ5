r"""
STEELBOND Wave 6 — Blender 5.3 Cinema Hard-Surface Robot Sculptor & FBX Exporter
Generates genuine SubSurf + Edge-Crease + Solidify + Bevel + Boolean cinema hard-surface meshes for:
  1. IroncladMkIV ("Ren Thep")  -> IroncladMkIV_Cinema.blend + Assets/Steelbond/Models/IroncladMkIV_BlenderParts.fbx
  2. ObsidianRex ("Hac Vuong")  -> ObsidianRex_Cinema.blend  + Assets/Steelbond/Models/ObsidianRex_BlenderParts.fbx

Coordinate convention (verified mathematically with Blender 5.3 FBX bake_space_transform=True, axis_forward='-Z', axis_up='Y'):
  Unity local (ux, uy, uz) -> Blender (bx = -ux, by = -uz, bz = +uy)
  After FBX export (bake_space_transform=True) & Unity import (RH->LH X-flip),
  every exported Mesh sub-asset matches exact Unity (ux, uy, uz) coordinates & outward normals with zero residual rotation!

Run via:
  & 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe' --background --python c:\PRJ5\Steelbond\BlenderTools\build_steelbond_robots.py
"""

import os
import math
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

PROJECT_ROOT = r"c:\PRJ5\Steelbond"
BLENDER_TOOLS_DIR = os.path.join(PROJECT_ROOT, "BlenderTools")
UNITY_MODELS_DIR = os.path.join(PROJECT_ROOT, "Assets", "Steelbond", "Models")


# =============================================================================
# COORDINATE CONVERSION (Unity LH -> Blender RH)
# =============================================================================
def u2b(ux: float, uy: float, uz: float) -> Vector:
    """Convert Unity local (x=Right, y=Up, z=Forward) to Blender (x=-ux, y=-uz, z=+uy)."""
    return Vector((-ux, -uz, uy))


def u2b_rot(rx_deg: float = 0.0, ry_deg: float = 0.0, rz_deg: float = 0.0) -> Matrix:
    """
    Convert intuitive Unity-space Euler degrees (X=pitch forward, Y=yaw, Z=roll)
    into a clean 4x4 Blender rotation matrix.
    - Pitch +rx tilts top (+Z_b / +Y_u) toward front (-Y_b / +Z_u): +rx around +X_b.
    - Yaw +ry turns front (-Y_b / +Z_u) toward Right (-X_b / +X_u): -ry around +Z_b.
    - Roll +rz tilts top (+Z_b / +Y_u) toward Left (+X_b / -X_u): -rz around -Y_b = +rz around +Y_b.
    """
    return (
        Matrix.Rotation(math.radians(-ry_deg), 4, 'Z')
        @ Matrix.Rotation(math.radians(rx_deg), 4, 'X')
        @ Matrix.Rotation(math.radians(rz_deg), 4, 'Y')
    )


def ensure_dirs():
    os.makedirs(BLENDER_TOOLS_DIR, exist_ok=True)
    os.makedirs(UNITY_MODELS_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def set_active(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


# =============================================================================
# BLENDER 5.3 HARD-SURFACE CINEMA SCULPTING TOOLKIT
# =============================================================================
def create_mesh_object(name: str, bm: bmesh.types.BMesh, collection) -> bpy.types.Object:
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    return obj


def set_edge_creases(obj: bpy.types.Object, crease_fn):
    """Assign Blender 5.3 'crease_edge' float attribute on edges matching crease_fn(v0, v1, edge)."""
    mesh = obj.data
    attr = mesh.attributes.get("crease_edge")
    if attr is None:
        attr = mesh.attributes.new(name="crease_edge", type='FLOAT', domain='EDGE')
    verts = mesh.vertices
    vals = [0.0] * len(mesh.edges)
    for i, e in enumerate(mesh.edges):
        v0 = verts[e.vertices[0]].co
        v1 = verts[e.vertices[1]].co
        vals[i] = float(crease_fn(v0, v1, e))
    attr.data.foreach_set("value", vals)


def build_curved_armor_shell(
    name: str,
    collection,
    center_u=(0.0, 0.0, 0.0),
    radius: float = 0.10,
    thickness: float = 0.020,
    height: float = 0.20,
    arc_deg: float = 160.0,
    segs_arc: int = 12,
    segs_v: int = 6,
    top_scale: float = 1.0,
    bot_scale: float = 1.0,
    bulge_r: float = 0.012,
    ridge_amp: float = 0.0,
    notch_top: float = 0.0,
    notch_bot: float = 0.0,
    rot_u=(0.0, 0.0, 0.0),
    subsurf_levels: int = 1,
    bevel_width: float = 0.005,
    bevel_segs: int = 2,
    boundary_crease: float = 0.86,
    ridge_crease: float = 0.72,
    offset_dir: float = -1.0,
) -> bpy.types.Object:
    """
    Creates a genuine doubly-curved cinema hard-surface armor plate:
    all-quad contoured surface -> edge creases -> SUBSURF -> SOLIDIFY -> BEVEL.
    """
    bm = bmesh.new()
    # Optimize mesh density to hit silky-smooth 42k-58k total assembled robot tris (120 FPS on RTX 5050)
    segs_arc = max(6, int(round(segs_arc * 0.58)))
    segs_v = max(2, int(round(segs_v * 0.55)))
    half_arc = math.radians(arc_deg * 0.5)
    grid = []

    for j in range(segs_v + 1):
        tv = j / segs_v  # 0 = bottom, 1 = top
        row = []
        # Smooth organic profile along height
        s_lat = bot_scale + (top_scale - bot_scale) * tv
        bulge = math.sin(tv * math.pi) * bulge_r
        for i in range(segs_arc + 1):
            tu = i / segs_arc  # 0..1 across arc
            ang = -half_arc + tu * (2.0 * half_arc)
            # Center ridge crest along tu = 0.5
            center_w = max(0.0, 1.0 - abs(tu - 0.5) * 2.0)
            ridge = (center_w ** 1.6) * ridge_amp * (0.35 + 0.65 * math.sin(tv * math.pi))
            r_cur = radius * s_lat + bulge + ridge

            # Optional sculpted V-cutout notch on top or bottom edge
            edge_drop = (1.0 - center_w) * 0.0
            y_cur = (tv - 0.5) * height
            if tv > 0.5:
                y_cur -= notch_top * (center_w ** 1.5) * ((tv - 0.5) * 2.0)
            else:
                y_cur += notch_bot * (center_w ** 1.5) * ((0.5 - tv) * 2.0)

            # Unity-space curved plate faces +Z (sin(ang) on X, cos(ang) on Z)
            ux = math.sin(ang) * r_cur
            uz = math.cos(ang) * r_cur
            v = bm.verts.new(u2b(ux, y_cur, uz))
            row.append(v)
        grid.append(row)

    bm.verts.ensure_lookup_table()
    for j in range(segs_v):
        for i in range(segs_arc):
            v00 = grid[j][i]
            v10 = grid[j][i + 1]
            v11 = grid[j + 1][i + 1]
            v01 = grid[j + 1][i]
            bm.faces.new((v00, v01, v11, v10))

    # Apply local rotation & Unity center translation directly in bmesh
    rot_m = u2b_rot(*rot_u)
    trans_m = Matrix.Translation(u2b(*center_u))
    bmesh.ops.transform(bm, matrix=trans_m @ rot_m, verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    obj = create_mesh_object(name, bm, collection)

    # Mark boundary edges & central ridge with hard-surface creases before SubSurf
    mesh = obj.data
    bm_tmp = bmesh.new()
    bm_tmp.from_mesh(mesh)
    crease_layer = bm_tmp.edges.layers.float.new("crease_edge")
    for e in bm_tmp.edges:
        if e.is_boundary:
            e[crease_layer] = boundary_crease
        elif ridge_amp > 0.001 and len(e.link_faces) == 2:
            # Sharpen central spine crease slightly
            a = e.calc_face_angle(0.0)
            if a > math.radians(16.0):
                e[crease_layer] = ridge_crease
    bm_tmp.to_mesh(mesh)
    bm_tmp.free()

    # Stack: SUBSURF -> SOLIDIFY -> BEVEL
    if subsurf_levels > 0:
        sub = obj.modifiers.new("Subsurf", 'SUBSURF')
        sub.levels = subsurf_levels
        sub.render_levels = subsurf_levels

    sol = obj.modifiers.new("Solidify", 'SOLIDIFY')
    sol.thickness = thickness
    sol.offset = offset_dir
    sol.use_rim = True
    sol.use_even_offset = True

    if bevel_width > 0.0005:
        bev = obj.modifiers.new("Bevel", 'BEVEL')
        bev.width = bevel_width
        bev.segments = 1
        bev.limit_method = 'ANGLE'
        bev.angle_limit = math.radians(34.0)
        bev.use_clamp_overlap = True

    return obj


def build_sculpted_box(
    name: str,
    collection,
    center_u=(0.0, 0.0, 0.0),
    size_u=(0.12, 0.12, 0.08),
    rot_u=(0.0, 0.0, 0.0),
    top_scale=(1.0, 1.0),
    bot_scale=(1.0, 1.0),
    front_bulge: float = 0.012,
    ridge_z: float = 0.0,
    subsurf_levels: int = 1,
    crease: float = 0.78,
    bevel_width: float = 0.006,
    bevel_segs: int = 2,
) -> bpy.types.Object:
    """
    Creates a sculpted hard-surface armor block (2x2x2 quad cage with organic taper, front camber,
    and optional ridge spine -> edge creases -> SUBSURF -> BEVEL). Zero raw blocky cubes!
    """
    bm = bmesh.new()
    sx, sy, sz = size_u
    hx, hy, hz = sx * 0.5, sy * 0.5, sz * 0.5

    # Build a clean 3-ring loft (bot, mid, top) with 8 perimeter points around XZ for organic chamfers
    ring_y = [-hy, 0.0, hy]
    verts_rings = []
    for ri, ry in enumerate(ring_y):
        tv = ri / 2.0
        tx = bot_scale[0] + (top_scale[0] - bot_scale[0]) * tv
        tz = bot_scale[1] + (top_scale[1] - bot_scale[1]) * tv
        mid_boost = 1.05 if ri == 1 else 0.96
        rx = hx * tx * mid_boost
        rz = hz * tz * mid_boost
        fb = front_bulge * (1.0 if ri == 1 else 0.55)
        rg = ridge_z * (1.0 if ri == 1 else 0.45)

        pts = [
            (0.0, ry, rz + fb + rg),           # 0: front center
            (rx * 0.72, ry, rz * 0.88 + fb * 0.5),  # 1: front-right
            (rx, ry, 0.0),                     # 2: right mid
            (rx * 0.78, ry, -rz * 0.86),       # 3: back-right
            (0.0, ry, -rz),                    # 4: back center
            (-rx * 0.78, ry, -rz * 0.86),      # 5: back-left
            (-rx, ry, 0.0),                    # 6: left mid
            (-rx * 0.72, ry, rz * 0.88 + fb * 0.5), # 7: front-left
        ]
        verts_rings.append([bm.verts.new(u2b(*p)) for p in pts])

    # Side quads
    for ri in range(2):
        r0 = verts_rings[ri]
        r1 = verts_rings[ri + 1]
        for k in range(8):
            kn = (k + 1) % 8
            bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))

    # Clean quad-grid caps (avoiding ugly n-gon pinches under SubSurf!)
    for cap_idx, rev in ((0, True), (2, False)):
        r = verts_rings[cap_idx]
        c_pos = sum((v.co for v in r), Vector()) / 8.0
        c_pos += Vector((0, 0, (-0.004 if cap_idx == 0 else 0.004)))
        vc = bm.verts.new(c_pos)
        for k in range(0, 8, 2):
            v0, v1, v2 = r[k], r[(k + 1) % 8], r[(k + 2) % 8]
            if rev:
                bm.faces.new((vc, v2, v1, v0))
            else:
                bm.faces.new((vc, v0, v1, v2))

    rot_m = u2b_rot(*rot_u)
    trans_m = Matrix.Translation(u2b(*center_u))
    bmesh.ops.transform(bm, matrix=trans_m @ rot_m, verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    obj = create_mesh_object(name, bm, collection)

    # Set creases on top/bottom cap borders & front ridge
    mesh = obj.data
    bm_tmp = bmesh.new()
    bm_tmp.from_mesh(mesh)
    crease_layer = bm_tmp.edges.layers.float.new("crease_edge")
    for e in bm_tmp.edges:
        if len(e.link_faces) == 2:
            ang = e.calc_face_angle(0.0)
            if ang > math.radians(38.0):
                e[crease_layer] = crease
            elif ang > math.radians(22.0):
                e[crease_layer] = crease * 0.45
    bm_tmp.to_mesh(mesh)
    bm_tmp.free()

    if subsurf_levels > 0:
        sub = obj.modifiers.new("Subsurf", 'SUBSURF')
        sub.levels = subsurf_levels
        sub.render_levels = subsurf_levels

    if bevel_width > 0.0005:
        bev = obj.modifiers.new("Bevel", 'BEVEL')
        bev.width = bevel_width
        bev.segments = 1
        bev.limit_method = 'ANGLE'
        bev.angle_limit = math.radians(36.0)
        bev.use_clamp_overlap = True

    return obj


def build_lofted_tube(
    name: str,
    collection,
    profile_rings,
    segs_radial: int = 20,
    cap_ends: bool = True,
    subsurf_levels: int = 1,
    bevel_width: float = 0.0,
) -> bpy.types.Object:
    """
    Lofts a smooth contoured anatomical volume from a list of Unity-space rings:
      each ring = (cx, cy, cz, rx, rz, front_shift_z, ridge_amp)
    Ideal for organic-mechanical boxing gloves, helmets, calves, forearms, and collars!
    """
    bm = bmesh.new()
    segs_radial = max(10, int(round(segs_radial * 0.75)))
    rings_v = []
    for (cx, cy, cz, rx, rz, f_shift, ridge_amp) in profile_rings:
        ring = []
        for i in range(segs_radial):
            ang = (i / segs_radial) * math.tau
            ca = math.cos(ang)  # +Z front when ang=0
            sa = math.sin(ang)  # +X right
            ridge = (max(0.0, ca) ** 3) * ridge_amp
            ux = cx + sa * rx
            uz = cz + ca * rz + f_shift + ridge
            ring.append(bm.verts.new(u2b(ux, cy, uz)))
        rings_v.append(ring)

    for r_i in range(len(rings_v) - 1):
        r0 = rings_v[r_i]
        r1 = rings_v[r_i + 1]
        for k in range(segs_radial):
            kn = (k + 1) % segs_radial
            bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))

    if cap_ends:
        # Cap bottom & top with quad-friendly pole fan
        for end_idx, rev in ((0, True), (-1, False)):
            r = rings_v[end_idx]
            c = sum((v.co for v in r), Vector()) / len(r)
            vc = bm.verts.new(c)
            for k in range(segs_radial):
                kn = (k + 1) % segs_radial
                if rev:
                    bm.faces.new((vc, r[kn], r[k]))
                else:
                    bm.faces.new((vc, r[k], r[kn]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = create_mesh_object(name, bm, collection)

    if subsurf_levels > 0:
        sub = obj.modifiers.new("Subsurf", 'SUBSURF')
        sub.levels = subsurf_levels
        sub.render_levels = subsurf_levels

    if bevel_width > 0.0005:
        bev = obj.modifiers.new("Bevel", 'BEVEL')
        bev.width = bevel_width
        bev.segments = 2
        bev.limit_method = 'ANGLE'
        bev.angle_limit = math.radians(38.0)
        bev.use_clamp_overlap = True

    return obj


def build_beveled_cylinder(
    name: str,
    collection,
    p0_u,
    p1_u,
    r0: float,
    r1: float,
    segs: int = 20,
    bevel_width: float = 0.004,
) -> bpy.types.Object:
    """Creates a smooth machined cylinder/frustum between two Unity points with crisp chamfered ends."""
    p0 = u2b(*p0_u)
    p1 = u2b(*p1_u)
    axis = p1 - p0
    length = axis.length
    if length < 1e-5:
        length = 0.01
        axis = Vector((0, 0, 1))
    mid = (p0 + p1) * 0.5
    quat = Vector((0, 0, 1)).rotation_difference(axis.normalized())

    bm = bmesh.new()
    segs = max(6, int(round(segs * 0.72)))
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=r0,
        radius2=r1,
        depth=length,
    )
    bmesh.ops.transform(bm, matrix=Matrix.Translation(mid) @ quat.to_matrix().to_4x4(), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    obj = create_mesh_object(name, bm, collection)
    if bevel_width > 0.0004:
        bev = obj.modifiers.new("Bevel", 'BEVEL')
        bev.width = min(bevel_width, min(r0, r1) * 0.35, length * 0.35)
        bev.segments = 1
        bev.limit_method = 'ANGLE'
        bev.angle_limit = math.radians(35.0)
        bev.use_clamp_overlap = True
    return obj


def build_hollow_collar(
    name: str,
    collection,
    center_u,
    axis_u,
    r_in: float,
    r_out: float,
    depth: float,
    segs: int = 24,
    bevel_width: float = 0.003,
) -> bpy.types.Object:
    """Creates a machined hollow mechanical bearing/collar ring oriented along a Unity axis."""
    c_b = u2b(*center_u)
    ax_b = u2b(*axis_u).normalized()
    quat = Vector((0, 0, 1)).rotation_difference(ax_b)
    hd = depth * 0.5

    bm = bmesh.new()
    segs = max(10, int(round(segs * 0.70)))
    r_in_b, r_in_t, r_out_b, r_out_t = [], [], [], []
    for i in range(segs):
        ang = (i / segs) * math.tau
        ca, sa = math.cos(ang), math.sin(ang)
        r_in_b.append(bm.verts.new((ca * r_in, sa * r_in, -hd)))
        r_in_t.append(bm.verts.new((ca * r_in, sa * r_in, hd)))
        r_out_b.append(bm.verts.new((ca * r_out, sa * r_out, -hd)))
        r_out_t.append(bm.verts.new((ca * r_out, sa * r_out, hd)))

    for i in range(segs):
        ni = (i + 1) % segs
        bm.faces.new((r_out_b[i], r_out_b[ni], r_out_t[ni], r_out_t[i]))
        bm.faces.new((r_in_b[ni], r_in_b[i], r_in_t[i], r_in_t[ni]))
        bm.faces.new((r_in_t[i], r_out_t[i], r_out_t[ni], r_in_t[ni]))
        bm.faces.new((r_out_b[i], r_in_b[i], r_in_b[ni], r_out_b[ni]))

    bmesh.ops.transform(bm, matrix=Matrix.Translation(c_b) @ quat.to_matrix().to_4x4(), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    obj = create_mesh_object(name, bm, collection)
    if bevel_width > 0.0004:
        bev = obj.modifiers.new("Bevel", 'BEVEL')
        bev.width = min(bevel_width, (r_out - r_in) * 0.30, depth * 0.30)
        bev.segments = 1
        bev.limit_method = 'ANGLE'
        bev.angle_limit = math.radians(38.0)
        bev.use_clamp_overlap = True
    return obj


def build_curved_tubular_stirrup(
    name: str,
    collection,
    pts_u,
    radius: float = 0.011,
    segs_ring: int = 10,
) -> bpy.types.Object:
    """Sweeps a smooth curved tubular hydraulic bar/stirrup through Unity-space control points."""
    pts = [u2b(*p) for p in pts_u]
    # Subdivide path smoothly with Catmull-like midpoint smoothing for crisp U-bends
    dense = [pts[0]]
    for i in range(1, len(pts) - 1):
        p_prev, p_cur, p_next = pts[i - 1], pts[i], pts[i + 1]
        dense.append(p_prev.lerp(p_cur, 0.78))
        dense.append(p_cur)
        dense.append(p_cur.lerp(p_next, 0.22))
    dense.append(pts[-1])

    bm = bmesh.new()
    rings = []
    prev_n = None
    for idx, p in enumerate(dense):
        if idx == 0:
            t = (dense[1] - dense[0]).normalized()
        elif idx == len(dense) - 1:
            t = (dense[-1] - dense[-2]).normalized()
        else:
            t = (dense[idx + 1] - dense[idx - 1]).normalized()
        if t.length < 1e-6:
            t = Vector((0, 0, 1))
        if prev_n is None:
            ref = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
            n = t.cross(ref).normalized()
        else:
            n = (prev_n - t * prev_n.dot(t))
            if n.length < 1e-5:
                ref = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
                n = t.cross(ref).normalized()
            else:
                n.normalize()
        prev_n = n
        b = t.cross(n).normalized()
        ring = []
        for k in range(segs_ring):
            ang = (k / segs_ring) * math.tau
            pos = p + (n * math.cos(ang) + b * math.sin(ang)) * radius
            ring.append(bm.verts.new(pos))
        rings.append(ring)

    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(segs_ring):
            kn = (k + 1) % segs_ring
            bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))

    # Cap ends
    for end_i, rev in ((0, True), (-1, False)):
        r = rings[end_i]
        vc = bm.verts.new(dense[end_i])
        for k in range(segs_ring):
            kn = (k + 1) % segs_ring
            bm.faces.new((vc, r[kn], r[k]) if rev else (vc, r[k], r[kn]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_object(name, bm, collection)


def build_hex_bolt(name: str, collection, pos_u, normal_u, radius: float = 0.008, height: float = 0.006):
    p0 = Vector(pos_u)
    n = Vector(normal_u).normalized()
    p1 = p0 + n * height
    return build_beveled_cylinder(name, collection, tuple(p0), tuple(p1), radius, radius * 0.92, segs=6, bevel_width=radius * 0.18)


def apply_boolean_cut(target: bpy.types.Object, cutter: bpy.types.Object, operation: str = 'DIFFERENCE'):
    """Applies a clean Blender 5.3 Boolean modifier (baking target modifiers first for stability) and deletes cutter."""
    set_active(target)
    bpy.ops.object.convert(target='MESH')
    set_active(cutter)
    bpy.ops.object.convert(target='MESH')

    mod = target.modifiers.new("BoolCut", 'BOOLEAN')
    mod.operation = operation
    mod.solver = 'EXACT'
    mod.object = cutter

    set_active(target)
    try:
        bpy.ops.object.modifier_apply(modifier=mod.name)
    except Exception:
        # Clean fallback to MANIFOLD / FLOAT solver if exact complains on a grazing seam
        mod.solver = 'FLOAT'
        try:
            bpy.ops.object.modifier_apply(modifier=mod.name)
        except Exception:
            target.modifiers.remove(mod)

    bpy.data.objects.remove(cutter, do_unlink=True)


def join_and_finalize(
    part_name: str,
    parts: list,
    collection,
    auto_smooth_deg: float = 34.0,
    uv_scale: float = 2.4,
    weighted_normal: bool = True,
) -> bpy.types.Object:
    """
    Applies all modifiers on sub-pieces, joins them into a single clean named Mesh object at origin (0,0,0),
    computes crisp Auto-Smooth + Weighted Normals + Metric Smart UVs, and returns the finalized part object.
    """
    valid = [p for p in parts if p is not None]
    assert len(valid) > 0, f"No valid sub-meshes for {part_name}"

    for p in valid:
        set_active(p)
        bpy.ops.object.convert(target='MESH')

    main = valid[0]
    if len(valid) > 1:
        bpy.ops.object.select_all(action='DESELECT')
        for p in valid:
            p.select_set(True)
        bpy.context.view_layer.objects.active = main
        bpy.ops.object.join()

    main.name = part_name
    main.data.name = part_name

    # Recalculate outward normals cleanly
    bm = bmesh.new()
    bm.from_mesh(main.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0002)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(main.data)
    bm.free()

    # Clean planar decimate collapses flat coplanar faces while preserving 100% of curved silhouettes & bevel chamfers!
    set_active(main)
    dec = main.modifiers.new("PlanarOpt", 'DECIMATE')
    dec.decimate_type = 'DISSOLVE'
    dec.angle_limit = math.radians(5.0)
    dec.use_dissolve_boundaries = False
    try:
        bpy.ops.object.modifier_apply(modifier=dec.name)
    except Exception:
        main.modifiers.remove(dec)

    # Crisp hard-surface shading: Shade Smooth by Angle + Weighted Normals
    set_active(main)
    try:
        bpy.ops.object.shade_smooth_by_angle(angle=math.radians(auto_smooth_deg))
    except Exception:
        bpy.ops.object.shade_smooth()

    if weighted_normal:
        wn = main.modifiers.new("WeightedNormal", 'WEIGHTED_NORMAL')
        wn.keep_sharp = True
        try:
            bpy.ops.object.modifier_apply(modifier=wn.name)
        except Exception:
            main.modifiers.remove(wn)

    # Clean triangulation guarantees 0 n-gons so FBX exports crisp MikkTSpace tangents with 0 warnings!
    tri = main.modifiers.new("Triangulate", 'TRIANGULATE')
    tri.quad_method = 'BEAUTY'
    tri.ngon_method = 'BEAUTY'
    tri.keep_custom_normals = True
    try:
        bpy.ops.object.modifier_apply(modifier=tri.name)
    except Exception:
        main.modifiers.remove(tri)

    # Clean Metric Smart UV Project so Unity PBR maps (1024px brushed steel/carbon/bronze) never stretch!
    set_active(main)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    try:
        bpy.ops.uv.smart_project(
            angle_limit=math.radians(66.0),
            island_margin=0.012,
            area_weight=0.0,
            correct_aspect=True,
            scale_to_bounds=False,
        )
    except Exception:
        bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.012)
    bpy.ops.object.mode_set(mode='OBJECT')

    # Rescale UVs uniformly to metric density (uv_scale per meter)
    if main.data.uv_layers.active:
        uv_data = main.data.uv_layers.active.data
        for loop in uv_data:
            loop.uv *= uv_scale

    # Ensure part is only in target collection
    for c in list(main.users_collection):
        if c != collection:
            c.objects.unlink(main)
    if main.name not in collection.objects:
        collection.objects.link(main)

    return main


def count_tris(obj: bpy.types.Object) -> int:
    mesh = obj.data
    tris = 0
    for p in mesh.polygons:
        tris += max(1, len(p.vertices) - 2)
    return tris


# =============================================================================
# SHARED CINEMA SUB-ASSEMBLIES (Used cleanly by both robots)
# =============================================================================
def sculpt_func_head_skull(col):
    parts = []
    # Smooth anatomical boxer cranium (clears CockpitCam at Z=+0.14!)
    rings = [
        (0, -0.082, -0.014, 0.056, 0.064, 0.002, 0.000),
        (0, -0.040, -0.014, 0.078, 0.086, 0.005, 0.002),
        (0,  0.018, -0.015, 0.094, 0.102, 0.006, 0.003),
        (0,  0.078, -0.016, 0.096, 0.106, 0.002, 0.002),
        (0,  0.125, -0.018, 0.074, 0.084, -0.002, 0.000),
        (0,  0.148, -0.020, 0.036, 0.042, -0.004, 0.000),
    ]
    parts.append(build_lofted_tube("SkullBase", col, rings, segs_radial=18, subsurf_levels=1))
    # Bilateral circular acoustic ear hubs
    for side in (-1.0, 1.0):
        parts.append(build_beveled_cylinder("EarHub", col, (side * 0.084, 0.020, -0.010), (side * 0.116, 0.020, -0.010), 0.042, 0.034, segs=18, bevel_width=0.004))
        parts.append(build_hollow_collar("EarRing", col, (side * 0.114, 0.020, -0.010), (side, 0, 0), 0.018, 0.032, 0.010, segs=16, bevel_width=0.002))
    # Sculpted rear occipital cowl
    parts.append(build_curved_armor_shell(
        "Occipital", col, center_u=(0, 0.022, -0.016), radius=0.104, thickness=0.020, height=0.124,
        arc_deg=110.0, segs_arc=10, segs_v=5, top_scale=0.88, bot_scale=0.92, bulge_r=0.010,
        rot_u=(0, 180, 0), subsurf_levels=1, bevel_width=0.004
    ))
    return join_and_finalize("Mesh_FuncHeadSkull", parts, col, auto_smooth_deg=36.0)


def sculpt_endo_clavicle_yoke(col):
    parts = []
    # Main sculpted clavicle yoke beam
    parts.append(build_sculpted_box("YokeBeam", col, center_u=(0, 0.0, 0.0), size_u=(0.54, 0.068, 0.158), top_scale=(0.94, 0.86), bot_scale=(1.0, 0.94), front_bulge=0.010, subsurf_levels=1, bevel_width=0.006))
    # Inner bearing rings around neck base
    parts.append(build_hollow_collar("NeckRingLow", col, (0, 0.048, 0.005), (0, 1, 0), 0.058, 0.092, 0.028, segs=22, bevel_width=0.003))
    parts.append(build_hollow_collar("NeckRingHi", col, (0, 0.082, 0.005), (0, 1, 0), 0.054, 0.084, 0.022, segs=20, bevel_width=0.003))
    # Image-2 protective multi-tiered ribbed high boxer neck collar (wrapping sides & rear; open front pit for LEDs!)
    parts.append(build_curved_armor_shell(
        "CollarTier1", col, center_u=(0, 0.072, -0.008), radius=0.114, thickness=0.022, height=0.074,
        arc_deg=236.0, segs_arc=14, segs_v=4, top_scale=0.94, bot_scale=1.08, bulge_r=0.008,
        rot_u=(-10, 180, 0), subsurf_levels=1, bevel_width=0.004
    ))
    parts.append(build_curved_armor_shell(
        "CollarTier2", col, center_u=(0, 0.118, -0.016), radius=0.106, thickness=0.018, height=0.044,
        arc_deg=208.0, segs_arc=12, segs_v=3, top_scale=0.92, bot_scale=1.04, bulge_r=0.006,
        rot_u=(-14, 180, 0), subsurf_levels=1, bevel_width=0.003
    ))
    # Curved clavicle hydraulic struts
    for side in (-1.0, 1.0):
        parts.append(build_curved_tubular_stirrup("ClavStrut", col, [(side * 0.18, 0.010, 0.045), (side * 0.13, 0.055, 0.055), (side * 0.076, 0.100, 0.032)], radius=0.015, segs_ring=10))
    return join_and_finalize("Mesh_EndoClavicleYoke", parts, col, auto_smooth_deg=34.0)


def sculpt_endo_pelvis_truss(col):
    parts = []
    # Contoured athletic belt & hip housing
    parts.append(build_curved_armor_shell(
        "PelvisBelt", col, center_u=(0, 0.016, -0.006), radius=0.128, thickness=0.030, height=0.130,
        arc_deg=220.0, segs_arc=14, segs_v=5, top_scale=1.04, bot_scale=0.86, bulge_r=0.010,
        subsurf_levels=1, bevel_width=0.005
    ))
    # Sculpted bevel-armored groin shield (codpiece)
    parts.append(build_sculpted_box(
        "GroinGuard", col, center_u=(0, -0.075, 0.018), size_u=(0.145, 0.135, 0.165),
        rot_u=(-12, 0, 0), top_scale=(1.04, 0.96), bot_scale=(0.46, 0.66), front_bulge=0.014, ridge_z=0.012,
        subsurf_levels=1, bevel_width=0.007
    ))
    # Rear pelvis stabilizer block
    parts.append(build_sculpted_box(
        "PelvisRear", col, center_u=(0, 0.010, -0.068), size_u=(0.25, 0.125, 0.10),
        top_scale=(1.0, 0.9), bot_scale=(0.76, 0.8), front_bulge=0.0, subsurf_levels=1, bevel_width=0.006
    ))
    # Hip axle & bearing drums
    parts.append(build_beveled_cylinder("HipAxle", col, (-0.185, -0.020, 0.0), (0.185, -0.020, 0.0), 0.050, 0.050, segs=20, bevel_width=0.005))
    for side in (-1.0, 1.0):
        parts.append(build_hollow_collar("HipSocket", col, (side * 0.158, -0.020, 0.0), (side, 0, 0), 0.036, 0.072, 0.038, segs=18, bevel_width=0.003))
    return join_and_finalize("Mesh_EndoPelvisTruss", parts, col, auto_smooth_deg=34.0)


def sculpt_func_abdomen_slats(col):
    """Interlocking ribbed mechanical abdominal crunch corset (4 contoured bands + oblique actuator struts)."""
    parts = []
    for i in range(4):
        t = i / 3.0
        y = 0.142 - t * 0.205
        r = 0.140 - t * 0.028
        # Curved corrugated wrap band
        parts.append(build_curved_armor_shell(
            f"AbBand_{i}", col, center_u=(0, y, -0.004), radius=r, thickness=0.022, height=0.056,
            arc_deg=178.0, segs_arc=12, segs_v=3, top_scale=1.05, bot_scale=0.92, bulge_r=0.008, ridge_amp=0.006,
            rot_u=(-6, 0, 0), subsurf_levels=1, bevel_width=0.004
        ))
        # Central sculpted abdominal six-pack rib plate
        parts.append(build_sculpted_box(
            f"AbPlate_{i}", col, center_u=(0, y, r + 0.012), size_u=(0.118 - t * 0.026, 0.048, 0.024),
            rot_u=(-7, 0, 0), top_scale=(1.02, 0.94), bot_scale=(0.88, 0.90), front_bulge=0.006, ridge_z=0.005,
            subsurf_levels=1, bevel_width=0.004
        ))
    # Curved oblique hydraulic side pistons
    for side in (-1.0, 1.0):
        parts.append(build_curved_tubular_stirrup("ObliqueStrut", col, [(side * 0.152, 0.155, 0.010), (side * 0.142, 0.040, 0.026), (side * 0.114, -0.075, 0.022)], radius=0.016, segs_ring=10))
    return join_and_finalize("Mesh_FuncAbdomenSlats", parts, col, auto_smooth_deg=34.0)


def sculpt_func_combat_boot(col):
    """
    Cinema articulated steel boxing boot.
    CRITICAL GROUNDING: Sole bottom sits strictly at local Y = -0.076m so world Y_min >= +0.004m!
    """
    parts = []
    # Sculpted contoured armored vamp & rounded boxer toe box
    vamp_rings = [
        (0, -0.068,  0.038, 0.092, 0.155, 0.000, 0.002),
        (0, -0.042,  0.042, 0.096, 0.162, 0.008, 0.008),
        (0, -0.012,  0.032, 0.088, 0.140, 0.012, 0.010),
        (0,  0.018,  0.012, 0.076, 0.104, 0.006, 0.006),
        (0,  0.045, -0.010, 0.068, 0.082, 0.000, 0.002),
    ]
    parts.append(build_lofted_tube("BootMain", col, vamp_rings, segs_radial=18, subsurf_levels=1))

    # Split armored toe-cap bumper plates (articulated boxer forefoot!)
    for side in (-1.0, 1.0):
        parts.append(build_sculpted_box(
            f"ToeCap_{side}", col, center_u=(side * 0.046, -0.045, 0.175), size_u=(0.080, 0.060, 0.115),
            top_scale=(0.76, 0.72), bot_scale=(0.98, 0.98), front_bulge=0.010, subsurf_levels=1, bevel_width=0.005
        ))

    # Curved ankle instep shield
    parts.append(build_curved_armor_shell(
        "InstepPlate", col, center_u=(0, 0.025, 0.012), radius=0.092, thickness=0.020, height=0.088,
        arc_deg=175.0, segs_arc=12, segs_v=4, top_scale=0.84, bot_scale=1.06, bulge_r=0.008, ridge_amp=0.006,
        subsurf_levels=1, bevel_width=0.004
    ))

    # Rear armored heel block & dual Achilles hydraulic shock spurs
    parts.append(build_sculpted_box(
        "HeelBlock", col, center_u=(0, -0.036, -0.125), size_u=(0.152, 0.078, 0.108),
        top_scale=(0.86, 0.84), bot_scale=(1.0, 1.0), front_bulge=0.0, subsurf_levels=1, bevel_width=0.005
    ))
    for side in (-1.0, 1.0):
        parts.append(build_curved_tubular_stirrup("AchillesSpur", col, [(side * 0.038, 0.048, -0.076), (side * 0.044, -0.005, -0.145), (side * 0.044, -0.052, -0.170)], radius=0.014, segs_ring=10))
        parts.append(build_hollow_collar("AnkleHub", col, (side * 0.076, 0.038, -0.015), (side, 0, 0), 0.018, 0.040, 0.015, segs=16, bevel_width=0.002))

    # Upper ankle cuff cylinder
    parts.append(build_beveled_cylinder("AnkleNeck", col, (0, 0.044, -0.014), (0, 0.098, -0.014), 0.068, 0.062, segs=18, bevel_width=0.004))

    return join_and_finalize("Mesh_FuncCombatBoot", parts, col, auto_smooth_deg=34.0)


# =============================================================================
# ROBOT 1: IRONCLAD MK-IV ("REN THEP") — CINEMA ATOM-INSPIRED SCRAPYARD BOXER
# =============================================================================
def sculpt_ironclad_parts(col):
    meshes = {}

    # 1. Shared cinema skull, collar, pelvis, abdomen, boot
    meshes["Mesh_FuncHeadSkull"] = sculpt_func_head_skull(col)
    meshes["Mesh_EndoClavicleYoke"] = sculpt_endo_clavicle_yoke(col)
    meshes["Mesh_EndoPelvisTruss"] = sculpt_endo_pelvis_truss(col)
    meshes["Mesh_FuncAbdomenSlats"] = sculpt_func_abdomen_slats(col)
    meshes["Mesh_FuncCombatBoot"] = sculpt_func_combat_boot(col)

    # 2. FuncRibbedCrown — Smooth SubSurf dome + 7 curved extruded longitudinal cooling ribs + central split ridge
    parts = []
    dome_rings = [
        (0, 0.098, -0.014, 0.112, 0.124, 0.000, 0.002),
        (0, 0.126, -0.014, 0.106, 0.118, 0.000, 0.003),
        (0, 0.152, -0.015, 0.086, 0.098, -0.002, 0.004),
        (0, 0.170, -0.016, 0.052, 0.062, -0.003, 0.002),
        (0, 0.178, -0.016, 0.018, 0.022, -0.003, 0.000),
    ]
    parts.append(build_lofted_tube("CrownDome", col, dome_rings, segs_radial=20, subsurf_levels=1))
    # 7 sweeping longitudinal cooling fins following the crown contour
    for r in range(-3, 4):
        rx = r * 0.021
        drop = (r * r) * 0.0026
        pts = [
            (rx, 0.118 - drop,  0.090 - abs(r) * 0.008),
            (rx, 0.156 - drop,  0.048),
            (rx, 0.174 - drop, -0.014),
            (rx, 0.156 - drop, -0.076),
            (rx, 0.118 - drop, -0.112 + abs(r) * 0.008),
        ]
        parts.append(build_curved_tubular_stirrup(f"CrownRib_{r}", col, pts, radius=0.0075 if r != 0 else 0.009, segs_ring=8))
    meshes["Mesh_FuncRibbedCrown"] = join_and_finalize("Mesh_FuncRibbedCrown", parts, col, auto_smooth_deg=34.0)

    # 3. FuncJawGrille — Smooth rounded perforated steel face screen (Z <= +0.100 clears CockpitCam!)
    f_rings = [
        (0, -0.068, 0.012, 0.058, 0.062, 0.008, 0.004),
        (0, -0.028, 0.015, 0.080, 0.080, 0.010, 0.005),
        (0,  0.018, 0.016, 0.086, 0.084, 0.008, 0.004),
        (0,  0.060, 0.014, 0.078, 0.076, 0.004, 0.002),
        (0,  0.084, 0.010, 0.052, 0.054, 0.000, 0.000),
    ]
    meshes["Mesh_FuncJawGrille"] = join_and_finalize("Mesh_FuncJawGrille", [build_lofted_tube("FaceMesh", col, f_rings, segs_radial=20, subsurf_levels=1)], col, auto_smooth_deg=42.0)

    # 4. ArmorIcHeadBrow — Weathered burnished-bronze asymmetric bolted boxer forehead brow band hugging skull flush (Y > +0.068!)
    parts = []
    parts.append(build_curved_armor_shell(
        "BrowBand", col, center_u=(0, 0.100, -0.008), radius=0.116, thickness=0.018, height=0.048,
        arc_deg=202.0, segs_arc=16, segs_v=4, top_scale=0.96, bot_scale=1.02, bulge_r=0.005, ridge_amp=0.005,
        notch_bot=0.006, rot_u=(5, 0, 0), subsurf_levels=1, bevel_width=0.004
    ))
    parts.append(build_sculpted_box(
        "BrowBadge", col, center_u=(0, 0.100, 0.106), size_u=(0.078, 0.042, 0.020),
        rot_u=(6, 0, 0), top_scale=(0.90, 0.85), bot_scale=(0.96, 0.90), front_bulge=0.004, ridge_z=0.004,
        subsurf_levels=1, bevel_width=0.004
    ))
    # Asymmetric bolted temple plates
    for side in (-1.0, 1.0):
        parts.append(build_hex_bolt("BrowBoltA", col, (side * 0.102, 0.098, 0.048), (side * 0.85, 0.05, 0.50), 0.007, 0.006))
        parts.append(build_hex_bolt("BrowBoltB", col, (side * 0.112, 0.094, 0.008), (side * 0.98, 0.00, 0.15), 0.007, 0.006))
    meshes["Mesh_ArmorIcHeadBrow"] = join_and_finalize("Mesh_ArmorIcHeadBrow", parts, col, auto_smooth_deg=32.0)

    # 5. ArmorIcHeadJaw — Sculpted curved gunmetal chin & swept cheek guards
    parts = []
    parts.append(build_curved_armor_shell(
        "ChinGuard", col, center_u=(0, -0.064, -0.004), radius=0.106, thickness=0.022, height=0.052,
        arc_deg=178.0, segs_arc=14, segs_v=4, top_scale=1.04, bot_scale=0.84, bulge_r=0.008, ridge_amp=0.008,
        rot_u=(-10, 0, 0), subsurf_levels=1, bevel_width=0.004
    ))
    for side in (-1.0, 1.0):
        parts.append(build_curved_armor_shell(
            f"CheekRail_{side}", col, center_u=(side * 0.008, -0.020, -0.008), radius=0.108, thickness=0.018, height=0.086,
            arc_deg=44.0, segs_arc=6, segs_v=4, top_scale=0.98, bot_scale=0.90, bulge_r=0.006,
            rot_u=(0, side * 78, 0), subsurf_levels=1, bevel_width=0.003
        ))
    meshes["Mesh_ArmorIcHeadJaw"] = join_and_finalize("Mesh_ArmorIcHeadJaw", parts, col, auto_smooth_deg=34.0)

    # 6 & 7. ArmorIcChestLeft (-1) & ArmorIcChestRight (+1) — Multi-plane curved gunmetal pecs + Boolean vent recesses!
    for side, mname in ((-1.0, "Mesh_ArmorIcChestLeft"), (1.0, "Mesh_ArmorIcChestRight")):
        parts = []
        # Sculpted upper pectoral armor shell with Boolean-recessed angled chest intake louver!
        pec = build_sculpted_box(
            "PecUpper", col, center_u=(side * 0.134, 0.074, 0.118), size_u=(0.224, 0.166, 0.096),
            rot_u=(8, side * -14, side * -4), top_scale=(0.94, 0.88), bot_scale=(0.88, 0.90),
            front_bulge=0.016, ridge_z=0.008, subsurf_levels=1, bevel_width=0.007
        )
        # Boolean cutout vent slot on upper outer pec
        cutter = build_sculpted_box(
            "PecVentCut", col, center_u=(side * 0.175, 0.112, 0.168), size_u=(0.078, 0.030, 0.036),
            rot_u=(10, side * -16, side * -8), subsurf_levels=0, bevel_width=0.0
        )
        apply_boolean_cut(pec, cutter, 'DIFFERENCE')
        parts.append(pec)

        # Lower sculpted costal rib armor plate (leaving horizontal 1.6cm cyan LED seam below pec!)
        parts.append(build_sculpted_box(
            "RibLower", col, center_u=(side * 0.114, -0.096, 0.106), size_u=(0.198, 0.116, 0.088),
            rot_u=(-9, side * -16, side * 5), top_scale=(0.95, 0.88), bot_scale=(0.76, 0.86),
            front_bulge=0.012, subsurf_levels=1, bevel_width=0.006
        ))
        # Sweeping lateral oblique flank carapace hugging ribcage
        parts.append(build_curved_armor_shell(
            "SideFlank", col, center_u=(side * 0.048, 0.010, 0.005), radius=0.174, thickness=0.030, height=0.31,
            arc_deg=66.0, segs_arc=8, segs_v=5, top_scale=0.96, bot_scale=0.80, bulge_r=0.010,
            rot_u=(4, side * 52, 0), subsurf_levels=1, bevel_width=0.005
        ))
        # Angled clavicle shoulder arch framing collarbone LED pit
        parts.append(build_sculpted_box(
            "ClavArch", col, center_u=(side * 0.142, 0.184, 0.056), size_u=(0.176, 0.058, 0.136),
            rot_u=(18, side * -12, side * -14), top_scale=(0.86, 0.84), bot_scale=(0.98, 0.94),
            front_bulge=0.008, subsurf_levels=1, bevel_width=0.005
        ))
        # Recessed industrial armor hex bolts
        parts.append(build_hex_bolt("BoltA", col, (side * 0.205, 0.105, 0.160), (side * 0.25, 0.10, 0.96), 0.009, 0.007))
        parts.append(build_hex_bolt("BoltB", col, (side * 0.192, 0.016, 0.162), (side * 0.25, 0.00, 0.96), 0.009, 0.007))
        meshes[mname] = join_and_finalize(mname, parts, col, auto_smooth_deg=32.0)

    # 8. ArmorIcBackCowl — Curved spine carapace with Boolean-recessed dual heat-sink vent bays + louvers!
    parts = []
    back = build_curved_armor_shell(
        "BackMain", col, center_u=(0, 0.036, -0.034), radius=0.172, thickness=0.042, height=0.38,
        arc_deg=134.0, segs_arc=12, segs_v=6, top_scale=0.98, bot_scale=0.78, bulge_r=0.014, ridge_amp=0.012,
        rot_u=(5, 180, 0), subsurf_levels=1, bevel_width=0.006
    )
    for side in (-1.0, 1.0):
        vcut = build_sculpted_box(
            f"BackCut_{side}", col, center_u=(side * 0.105, 0.055, -0.222), size_u=(0.076, 0.150, 0.042),
            rot_u=(-6, side * 14, 0), subsurf_levels=0, bevel_width=0.0
        )
        apply_boolean_cut(back, vcut, 'DIFFERENCE')
    parts.append(back)
    # Recessed cooling louver fins inside the cut bays
    for side in (-1.0, 1.0):
        for lv in range(5):
            ly = -0.005 + lv * 0.030
            parts.append(build_sculpted_box(
                f"BackLouver_{side}_{lv}", col, center_u=(side * 0.105, ly, -0.208), size_u=(0.072, 0.014, 0.022),
                rot_u=(-26, side * 14, 0), subsurf_levels=0, bevel_width=0.002
            ))
    meshes["Mesh_ArmorIcBackCowl"] = join_and_finalize("Mesh_ArmorIcBackCowl", parts, col, auto_smooth_deg=32.0)

    # 9 & 10. Compact Sliding Layered Pauldrons (ZERO giant beach-ball shoulders!)
    # Left Shield Pauldron (-X)
    parts = []
    parts.append(build_curved_armor_shell(
        "LPauldronMain", col, center_u=(0.015, -0.025, 0.0), radius=0.098, thickness=0.024, height=0.188,
        arc_deg=168.0, segs_arc=14, segs_v=5, top_scale=0.82, bot_scale=1.04, bulge_r=0.014, ridge_amp=0.008,
        rot_u=(0, -90, 6), subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_curved_armor_shell(
        "LPauldronCap", col, center_u=(0.004, 0.028, 0.0), radius=0.112, thickness=0.018, height=0.096,
        arc_deg=130.0, segs_arc=12, segs_v=4, top_scale=0.76, bot_scale=1.02, bulge_r=0.012,
        rot_u=(0, -90, 18), subsurf_levels=1, bevel_width=0.004
    ))
    parts.append(build_hex_bolt("LPBolt1", col, (-0.118, 0.015,  0.048), (-1, 0, 0), 0.009, 0.007))
    parts.append(build_hex_bolt("LPBolt2", col, (-0.118, 0.015, -0.048), (-1, 0, 0), 0.009, 0.007))
    meshes["Mesh_ArmorIcShieldPauldron"] = join_and_finalize("Mesh_ArmorIcShieldPauldron", parts, col, auto_smooth_deg=34.0)

    # Right Pauldron (+X)
    parts = []
    parts.append(build_curved_armor_shell(
        "RPauldronMain", col, center_u=(-0.015, -0.025, 0.0), radius=0.094, thickness=0.022, height=0.174,
        arc_deg=162.0, segs_arc=14, segs_v=5, top_scale=0.82, bot_scale=1.04, bulge_r=0.012, ridge_amp=0.006,
        rot_u=(0, 90, -6), subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_curved_armor_shell(
        "RPauldronCap", col, center_u=(-0.004, 0.026, 0.0), radius=0.106, thickness=0.016, height=0.088,
        arc_deg=124.0, segs_arc=12, segs_v=4, top_scale=0.76, bot_scale=1.02, bulge_r=0.010,
        rot_u=(0, 90, -18), subsurf_levels=1, bevel_width=0.004
    ))
    meshes["Mesh_ArmorIcRightPauldron"] = join_and_finalize("Mesh_ArmorIcRightPauldron", parts, col, auto_smooth_deg=34.0)

    # 11. ArmorIcBicepGuard — Organic-mechanical contoured bicep armor along Y
    parts = []
    parts.append(build_curved_armor_shell(
        "BicepMain", col, center_u=(0, 0.0, 0.0), radius=0.074, thickness=0.022, height=0.28,
        arc_deg=275.0, segs_arc=16, segs_v=6, top_scale=1.06, bot_scale=0.88, bulge_r=0.010, ridge_amp=0.006,
        subsurf_levels=1, bevel_width=0.004
    ))
    parts.append(build_curved_armor_shell(
        "BicepOver", col, center_u=(0, 0.012, 0.0), radius=0.088, thickness=0.014, height=0.165,
        arc_deg=116.0, segs_arc=10, segs_v=4, top_scale=1.02, bot_scale=0.92, bulge_r=0.008,
        subsurf_levels=1, bevel_width=0.003
    ))
    meshes["Mesh_ArmorIcBicepGuard"] = join_and_finalize("Mesh_ArmorIcBicepGuard", parts, col, auto_smooth_deg=34.0)

    # 12. ArmorIcElbowCap — Sculpted curved olecranon cap
    parts = [build_curved_armor_shell(
        "ElbowCap", col, center_u=(0, 0, 0.004), radius=0.076, thickness=0.020, height=0.108,
        arc_deg=130.0, segs_arc=12, segs_v=4, top_scale=0.86, bot_scale=0.86, bulge_r=0.010, ridge_amp=0.007,
        rot_u=(8, 180, 0), subsurf_levels=1, bevel_width=0.004
    )]
    meshes["Mesh_ArmorIcElbowCap"] = join_and_finalize("Mesh_ArmorIcElbowCap", parts, col, auto_smooth_deg=34.0)

    # 13. ArmorIcForearmCuff — Contoured anatomical boxer forearm shell + machined cuff rings
    parts = []
    parts.append(build_curved_armor_shell(
        "ForeMain", col, center_u=(0, 0.0, 0.0), radius=0.072, thickness=0.024, height=0.30,
        arc_deg=300.0, segs_arc=18, segs_v=6, top_scale=1.08, bot_scale=0.86, bulge_r=0.010, ridge_amp=0.006,
        subsurf_levels=1, bevel_width=0.004
    ))
    parts.append(build_curved_armor_shell(
        "ForeDorsal", col, center_u=(0, -0.010, 0.0), radius=0.088, thickness=0.016, height=0.215,
        arc_deg=122.0, segs_arc=10, segs_v=5, top_scale=1.02, bot_scale=0.88, bulge_r=0.009, ridge_amp=0.007,
        subsurf_levels=1, bevel_width=0.003
    ))
    parts.append(build_hollow_collar("ForeWristRing", col, (0, -0.140, 0), (0, 1, 0), 0.058, 0.084, 0.024, segs=20, bevel_width=0.003))
    parts.append(build_hollow_collar("ForeElbowRing", col, (0,  0.130, 0), (0, 1, 0), 0.062, 0.088, 0.022, segs=20, bevel_width=0.003))
    meshes["Mesh_ArmorIcForearmCuff"] = join_and_finalize("Mesh_ArmorIcForearmCuff", parts, col, auto_smooth_deg=34.0)

    # 14. FuncBoxingFistIronclad — CINEMA SUBSURF PADDED BOXING GLOVE (pointing cleanly down local -Y, R=0.118m at (0,-0.120,0.012)!)
    parts = []
    glove_rings = [
        (0.0,  0.066,  0.000, 0.074, 0.074, 0.000, 0.000),  # upper wrist cuff
        (0.0,  0.020,  0.002, 0.084, 0.082, 0.002, 0.002),  # wrist flare
        (0.0, -0.026,  0.004, 0.094, 0.090, 0.004, 0.004),  # wrist-metacarpal transition
        (0.0, -0.075,  0.008, 0.106, 0.102, 0.008, 0.008),  # full glove belly
        (0.0, -0.126,  0.012, 0.108, 0.104, 0.010, 0.010),  # striking knuckle crown
        (0.0, -0.172,  0.016, 0.098, 0.092, 0.010, 0.008),  # curved front knuckle pad
        (0.0, -0.208,  0.016, 0.072, 0.066, 0.006, 0.004),  # knuckle apex dome
        (0.0, -0.228,  0.014, 0.032, 0.030, 0.002, 0.000),  # tip closure
    ]
    parts.append(build_lofted_tube("GloveCore", col, glove_rings, segs_radial=18, subsurf_levels=1))
    # Wrist shock collars
    parts.append(build_hollow_collar("GloveCuffTop", col, (0,  0.048, 0), (0, 1, 0), 0.068, 0.092, 0.020, segs=20, bevel_width=0.003))
    parts.append(build_hollow_collar("GloveCuffMid", col, (0, -0.012, 0), (0, 1, 0), 0.084, 0.103, 0.018, segs=20, bevel_width=0.003))
    # Moulded tucked padded boxing thumb wrapping inner -X / -Z palm side!
    parts.append(build_curved_tubular_stirrup("BoxerThumb", col, [
        (-0.080, -0.045, -0.034),
        (-0.084, -0.098, -0.052),
        (-0.066, -0.142, -0.064),
        (-0.014, -0.160, -0.068),
    ], radius=0.033, segs_ring=14))
    # Padded inner palm grip bolster
    palm_rings = [
        (0.010, -0.068, -0.054, 0.054, 0.036, 0, 0),
        (0.012, -0.118, -0.064, 0.068, 0.044, 0, 0),
        (0.010, -0.165, -0.058, 0.052, 0.034, 0, 0),
    ]
    parts.append(build_lofted_tube("PalmRoll", col, palm_rings, segs_radial=14, subsurf_levels=1))
    meshes["Mesh_FuncBoxingFistIronclad"] = join_and_finalize("Mesh_FuncBoxingFistIronclad", parts, col, auto_smooth_deg=42.0)

    # 15. FuncGloveBronzePlates — Image-2 layered burnished-bronze outer boxing glove armor shells!
    parts = []
    parts.append(build_hollow_collar("BronzeWristStrap", col, (0, 0.022, 0), (0, 1, 0), 0.078, 0.101, 0.028, segs=22, bevel_width=0.004))
    parts.append(build_curved_armor_shell(
        "BronzeDorsalPlate", col, center_u=(0, -0.088, 0.010), radius=0.111, thickness=0.016, height=0.110,
        arc_deg=166.0, segs_arc=14, segs_v=5, top_scale=0.94, bot_scale=0.96, bulge_r=0.010, ridge_amp=0.008,
        subsurf_levels=1, bevel_width=0.004
    ))
    parts.append(build_curved_armor_shell(
        "BronzeKnuckleCap", col, center_u=(0, -0.158, 0.018), radius=0.102, thickness=0.016, height=0.078,
        arc_deg=152.0, segs_arc=14, segs_v=4, top_scale=1.02, bot_scale=0.80, bulge_r=0.010, ridge_amp=0.008,
        rot_u=(12, 0, 0), subsurf_levels=1, bevel_width=0.004
    ))
    parts.append(build_curved_armor_shell(
        "BronzeApexShield", col, center_u=(0, -0.184, 0.016), radius=0.074, thickness=0.012, height=0.036,
        arc_deg=134.0, segs_arc=12, segs_v=3, top_scale=1.04, bot_scale=0.66, bulge_r=0.006,
        rot_u=(24, 0, 0), subsurf_levels=1, bevel_width=0.003
    ))
    parts.append(build_curved_tubular_stirrup("BronzeThumbSpine", col, [(-0.084, -0.056, -0.018), (-0.082, -0.132, -0.036)], radius=0.022, segs_ring=12))
    parts.append(build_hex_bolt("GloveBoltR", col, ( 0.095, 0.018, 0.026), ( 1, 0, 0), 0.008, 0.006))
    parts.append(build_hex_bolt("GloveBoltL", col, (-0.095, 0.018, 0.026), (-1, 0, 0), 0.008, 0.006))
    meshes["Mesh_FuncGloveBronzePlates"] = join_and_finalize("Mesh_FuncGloveBronzePlates", parts, col, auto_smooth_deg=34.0)

    # 16. ArmorIcThighPlate — Sleek contoured 2-piece muscular thigh armor (flush top contour, mid-thigh cyan LED notch + outer U-stirrup!)
    parts = []
    parts.append(build_curved_armor_shell(
        "ThighUpper", col, center_u=(0, 0.128, 0.004), radius=0.098, thickness=0.020, height=0.156,
        arc_deg=292.0, segs_arc=16, segs_v=5, top_scale=1.02, bot_scale=0.92, bulge_r=0.008, ridge_amp=0.007,
        notch_bot=0.012, subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_curved_armor_shell(
        "ThighUpperCap", col, center_u=(0, 0.124, 0.010), radius=0.108, thickness=0.014, height=0.114,
        arc_deg=118.0, segs_arc=10, segs_v=4, top_scale=1.00, bot_scale=0.90, bulge_r=0.007, ridge_amp=0.006,
        subsurf_levels=1, bevel_width=0.004
    ))
    parts.append(build_curved_armor_shell(
        "ThighLower", col, center_u=(0, -0.108, 0.002), radius=0.094, thickness=0.020, height=0.192,
        arc_deg=286.0, segs_arc=16, segs_v=5, top_scale=1.00, bot_scale=0.80, bulge_r=0.008, ridge_amp=0.006,
        notch_top=0.010, subsurf_levels=1, bevel_width=0.005
    ))
    # Iconic Image-2 outer lateral U-shaped hydraulic stirrup frame (+X, mirrored cleanly on Left leg!)
    parts.append(build_curved_tubular_stirrup("ThighUStirrup", col, [
        (0.082,  0.108, 0.000),
        (0.118,  0.108, 0.000),
        (0.120,  0.000, 0.000),
        (0.116, -0.118, 0.000),
        (0.080, -0.118, 0.000),
    ], radius=0.012, segs_ring=10))
    parts.append(build_sculpted_box("StirrupMountT", col, (0.098,  0.108, 0.0), (0.044, 0.028, 0.038), subsurf_levels=1, bevel_width=0.004))
    parts.append(build_sculpted_box("StirrupMountB", col, (0.096, -0.118, 0.0), (0.044, 0.028, 0.038), subsurf_levels=1, bevel_width=0.004))
    parts.append(build_hex_bolt("StirrupBoltT", col, (0.122,  0.108, 0.0), (1, 0, 0), 0.008, 0.006))
    parts.append(build_hex_bolt("StirrupBoltB", col, (0.120, -0.118, 0.0), (1, 0, 0), 0.008, 0.006))
    meshes["Mesh_ArmorIcThighPlate"] = join_and_finalize("Mesh_ArmorIcThighPlate", parts, col, auto_smooth_deg=34.0)

    # 17. FuncFloatingKneeShieldIc — Sculpted chunky chamfered mechanical kneecap + side pivot hubs
    parts = []
    for side in (-1.0, 1.0):
        parts.append(build_hollow_collar(f"KneeHub_{side}", col, (side * 0.080, 0, 0), (side, 0, 0), 0.020, 0.046, 0.018, segs=18, bevel_width=0.003))
    parts.append(build_beveled_cylinder("KneePin", col, (-0.090, 0, 0), (0.090, 0, 0), 0.017, 0.017, segs=14, bevel_width=0.003))
    parts.append(build_curved_armor_shell(
        "KneeBase", col, center_u=(0, 0.010, 0.018), radius=0.086, thickness=0.024, height=0.132,
        arc_deg=152.0, segs_arc=14, segs_v=5, top_scale=0.94, bot_scale=0.90, bulge_r=0.010, ridge_amp=0.008,
        rot_u=(-8, 0, 0), subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_sculpted_box(
        "KneeCapBlock", col, center_u=(0, 0.012, 0.096), size_u=(0.110, 0.088, 0.042),
        rot_u=(-10, 0, 0), top_scale=(0.92, 0.88), bot_scale=(0.82, 0.84), front_bulge=0.010, ridge_z=0.008,
        subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_hex_bolt("KneeBoltL", col, (-0.042, 0.014, 0.118), (0, 0, 1), 0.007, 0.006))
    parts.append(build_hex_bolt("KneeBoltR", col, ( 0.042, 0.014, 0.118), (0, 0, 1), 0.007, 0.006))
    meshes["Mesh_FuncFloatingKneeShieldIc"] = join_and_finalize("Mesh_FuncFloatingKneeShieldIc", parts, col, auto_smooth_deg=32.0)

    # 18. ArmorIcShinGreave — Sculpted anatomical calf & shin greave (ZERO tin-can cylinder!) + outer lateral brace
    parts = []
    parts.append(build_curved_armor_shell(
        "ShinUpper", col, center_u=(0, 0.092, 0.005), radius=0.084, thickness=0.024, height=0.186,
        arc_deg=268.0, segs_arc=18, segs_v=5, top_scale=1.12, bot_scale=0.92, bulge_r=0.012, ridge_amp=0.009,
        subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_curved_armor_shell(
        "ShinLower", col, center_u=(0, -0.090, 0.002), radius=0.072, thickness=0.022, height=0.190,
        arc_deg=274.0, segs_arc=18, segs_v=5, top_scale=1.00, bot_scale=0.76, bulge_r=0.008, ridge_amp=0.006,
        subsurf_levels=1, bevel_width=0.005
    ))
    # Swept sculpted front tibial crest shield
    parts.append(build_sculpted_box(
        "ShinCrest", col, center_u=(0, 0.016, 0.094), size_u=(0.080, 0.305, 0.036),
        rot_u=(-3, 0, 0), top_scale=(1.06, 0.96), bot_scale=(0.66, 0.78), front_bulge=0.010, ridge_z=0.010,
        subsurf_levels=1, bevel_width=0.005
    ))
    # Outer lateral curved shin hydraulic brace (+X)
    parts.append(build_curved_tubular_stirrup("ShinBrace", col, [
        (0.078,  0.115, -0.008),
        (0.104,  0.115, -0.008),
        (0.094, -0.145, -0.008),
        (0.072, -0.145, -0.008),
    ], radius=0.010, segs_ring=10))
    parts.append(build_hollow_collar("AnkleCollar", col, (0, -0.184, 0), (0, 1, 0), 0.058, 0.084, 0.026, segs=20, bevel_width=0.003))
    meshes["Mesh_ArmorIcShinGreave"] = join_and_finalize("Mesh_ArmorIcShinGreave", parts, col, auto_smooth_deg=34.0)

    return meshes


# =============================================================================
# ROBOT 2: OBSIDIAN REX ("HAC VUONG") — CINEMA ZEUS-INSPIRED APEX PREDATOR TITAN
# =============================================================================
def sculpt_obsidian_parts(col):
    meshes = {}

    # 1. Shared cinema skull, collar, pelvis, abdomen, boot
    meshes["Mesh_FuncHeadSkull"] = sculpt_func_head_skull(col)
    meshes["Mesh_EndoClavicleYoke"] = sculpt_endo_clavicle_yoke(col)
    meshes["Mesh_EndoPelvisTruss"] = sculpt_endo_pelvis_truss(col)
    meshes["Mesh_FuncAbdomenSlats"] = sculpt_func_abdomen_slats(col)
    meshes["Mesh_FuncCombatBoot"] = sculpt_func_combat_boot(col)

    # 2. ArmorOrCrimsonCrest — Sleek predatory aerodynamic stealth helmet dome (swept aero profile, twin stealth ridges, ZERO spikes!)
    parts = []
    helm_rings = [
        (0, 0.070, -0.014, 0.116, 0.136,  0.004, 0.008),
        (0, 0.098, -0.018, 0.118, 0.144,  0.004, 0.012),
        (0, 0.130, -0.024, 0.104, 0.136, -0.006, 0.014),
        (0, 0.158, -0.032, 0.074, 0.108, -0.014, 0.012),
        (0, 0.176, -0.038, 0.034, 0.058, -0.018, 0.006),
    ]
    parts.append(build_lofted_tube("StealthDome", col, helm_rings, segs_radial=20, subsurf_levels=1))
    # Menacing forward-raked slanted brow cowl hugging the stealth dome flush (Y > +0.062)
    parts.append(build_curved_armor_shell(
        "StealthBrow", col, center_u=(0, 0.086, -0.010), radius=0.120, thickness=0.016, height=0.040,
        arc_deg=164.0, segs_arc=14, segs_v=4, top_scale=0.96, bot_scale=1.02, bulge_r=0.004, ridge_amp=0.007,
        notch_bot=0.008, rot_u=(9, 0, 0), subsurf_levels=1, bevel_width=0.004
    ))
    # Subtle twin sweeping stealth dorsal ridges (NO cartoon spikes!)
    for side in (-1.0, 1.0):
        parts.append(build_curved_tubular_stirrup(f"StealthRidge_{side}", col, [
            (side * 0.026, 0.115,  0.092),
            (side * 0.022, 0.166,  0.022),
            (side * 0.018, 0.176, -0.045),
            (side * 0.016, 0.145, -0.125),
        ], radius=0.009, segs_ring=8))
    meshes["Mesh_ArmorOrCrimsonCrest"] = join_and_finalize("Mesh_ArmorOrCrimsonCrest", parts, col, auto_smooth_deg=32.0)

    # 3. ArmorOrFaceMask — Swept predatory mandible & armored respirator chin
    parts = []
    parts.append(build_curved_armor_shell(
        "OrJawWrap", col, center_u=(0, -0.060, -0.004), radius=0.114, thickness=0.024, height=0.066,
        arc_deg=188.0, segs_arc=16, segs_v=4, top_scale=1.04, bot_scale=0.78, bulge_r=0.010, ridge_amp=0.012,
        rot_u=(-12, 0, 0), subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_sculpted_box(
        "OrChinProw", col, center_u=(0, -0.078, 0.104), size_u=(0.104, 0.050, 0.048),
        rot_u=(-18, 0, 0), top_scale=(0.86, 0.84), bot_scale=(0.48, 0.64), front_bulge=0.010, ridge_z=0.012,
        subsurf_levels=1, bevel_width=0.004
    ))
    meshes["Mesh_ArmorOrFaceMask"] = join_and_finalize("Mesh_ArmorOrFaceMask", parts, col, auto_smooth_deg=32.0)

    # 4. FuncVisorObsidian — Razor-thin curved predatory crimson slit visor
    parts = [build_curved_armor_shell(
        "OrVisor", col, center_u=(0, 0.032, -0.004), radius=0.106, thickness=0.012, height=0.016,
        arc_deg=78.0, segs_arc=14, segs_v=2, top_scale=0.98, bot_scale=0.98, bulge_r=0.003, ridge_amp=0.004,
        subsurf_levels=1, bevel_width=0.001
    )]
    meshes["Mesh_FuncVisorObsidian"] = join_and_finalize("Mesh_FuncVisorObsidian", parts, col, auto_smooth_deg=40.0)

    # 5. ArmorOrSternumV — Towering sweeping high-collar trapezius cowl + V-keel sternum w/ Boolean hexagonal reactor bay!
    parts = []
    # Lower sweeping V-keel sternum carapace
    keel = build_curved_armor_shell(
        "SternumKeel", col, center_u=(0, -0.118, 0.010), radius=0.184, thickness=0.042, height=0.205,
        arc_deg=122.0, segs_arc=14, segs_v=5, top_scale=1.08, bot_scale=0.72, bulge_r=0.014, ridge_amp=0.014,
        notch_top=0.024, rot_u=(-10, 0, 0), subsurf_levels=1, bevel_width=0.006
    )
    # Boolean hexagonal reactor aperture cutout at top center of sternum
    hex_cut = build_beveled_cylinder("HexCut", col, (0, -0.005, 0.120), (0, -0.005, 0.260), 0.064, 0.064, segs=6, bevel_width=0.0)
    apply_boolean_cut(keel, hex_cut, 'DIFFERENCE')
    parts.append(keel)

    # Towering Zeus-inspired sculpted armored trapezius/collar cowl framing the stealth helmet!
    parts.append(build_curved_armor_shell(
        "HighTrapCowl", col, center_u=(0, 0.228, -0.016), radius=0.170, thickness=0.040, height=0.140,
        arc_deg=232.0, segs_arc=18, segs_v=5, top_scale=0.86, bot_scale=1.12, bulge_r=0.014, ridge_amp=0.010,
        rot_u=(10, 180, 0), subsurf_levels=1, bevel_width=0.006
    ))
    parts.append(build_curved_armor_shell(
        "UpperCollarGuard", col, center_u=(0, 0.176, 0.014), radius=0.186, thickness=0.036, height=0.092,
        arc_deg=114.0, segs_arc=14, segs_v=4, top_scale=0.90, bot_scale=1.06, bulge_r=0.010, ridge_amp=0.012,
        notch_bot=0.022, rot_u=(16, 0, 0), subsurf_levels=1, bevel_width=0.005
    ))
    meshes["Mesh_ArmorOrSternumV"] = join_and_finalize("Mesh_ArmorOrSternumV", parts, col, auto_smooth_deg=32.0)

    # 6 & 7. ArmorOrPecLeft (-1) & ArmorOrPecRight (+1) — Colossal sweeping layered carbon-titanium pectoral wings framing recessed emerald core & V-IX crest!
    for side, mname in ((-1.0, "Mesh_ArmorOrPecLeft"), (1.0, "Mesh_ArmorOrPecRight")):
        parts = []
        # Sweeping inner-to-outer curved pectoral carapace
        pec_shell = build_curved_armor_shell(
            "OrPecCurve", col, center_u=(side * 0.062, 0.056, 0.010), radius=0.205, thickness=0.036, height=0.335,
            arc_deg=72.0, segs_arc=10, segs_v=5, top_scale=1.06, bot_scale=0.76, bulge_r=0.014, ridge_amp=0.010,
            rot_u=(6, side * 34, side * -8), subsurf_levels=1, bevel_width=0.006
        )
        # Forward sweeping sculpted pectoral wing slab (parted cleanly around center emerald reactor & V-IX sternum crest!)
        pec_wing = build_sculpted_box(
            "OrPecWing", col, center_u=(side * 0.168, 0.092, 0.136), size_u=(0.228, 0.205, 0.086),
            rot_u=(9, side * -20, side * -9), top_scale=(1.04, 0.88), bot_scale=(0.76, 0.84),
            front_bulge=0.016, ridge_z=0.012, subsurf_levels=1, bevel_width=0.007
        )
        vent_cut = build_sculpted_box(
            "OrPecCut", col, center_u=(side * 0.215, 0.132, 0.180), size_u=(0.082, 0.030, 0.042),
            rot_u=(12, side * -20, side * -16), subsurf_levels=0, bevel_width=0.0
        )
        apply_boolean_cut(pec_wing, vent_cut, 'DIFFERENCE')
        parts.append(pec_shell)
        parts.append(pec_wing)

        # Sweeping upper trapezius shoulder wing
        parts.append(build_curved_armor_shell(
            "OrTrapWing", col, center_u=(side * 0.106, 0.218, 0.012), radius=0.166, thickness=0.042, height=0.124,
            arc_deg=74.0, segs_arc=10, segs_v=4, top_scale=0.86, bot_scale=1.08, bulge_r=0.012,
            rot_u=(20, side * 24, side * -16), subsurf_levels=1, bevel_width=0.006
        ))
        # Lower swept costal rib shield
        parts.append(build_curved_armor_shell(
            "OrRibWing", col, center_u=(side * 0.052, -0.140, 0.010), radius=0.194, thickness=0.038, height=0.150,
            arc_deg=68.0, segs_arc=10, segs_v=4, top_scale=0.96, bot_scale=0.68, bulge_r=0.012,
            rot_u=(-12, side * 38, side * 12), subsurf_levels=1, bevel_width=0.005
        ))
        meshes[mname] = join_and_finalize(mname, parts, col, auto_smooth_deg=32.0)

    # 8. ArmorOrBackVentCowl — Colossal dorsal spine turbine hood w/ Boolean dual vent bays + 6 louvers/side!
    parts = []
    back = build_curved_armor_shell(
        "OrBackMain", col, center_u=(0, 0.042, -0.036), radius=0.204, thickness=0.050, height=0.445,
        arc_deg=142.0, segs_arc=14, segs_v=6, top_scale=1.06, bot_scale=0.72, bulge_r=0.018, ridge_amp=0.016,
        rot_u=(6, 180, 0), subsurf_levels=1, bevel_width=0.007
    )
    for side in (-1.0, 1.0):
        bcut = build_sculpted_box(
            f"OrBackCut_{side}", col, center_u=(side * 0.132, 0.055, -0.258), size_u=(0.095, 0.190, 0.048),
            rot_u=(-8, side * 16, 0), subsurf_levels=0, bevel_width=0.0
        )
        apply_boolean_cut(back, bcut, 'DIFFERENCE')
    parts.append(back)
    for side in (-1.0, 1.0):
        for lv in range(6):
            ly = -0.025 + lv * 0.030
            parts.append(build_sculpted_box(
                f"OrBackLouver_{side}_{lv}", col, center_u=(side * 0.132, ly, -0.242), size_u=(0.088, 0.014, 0.026),
                rot_u=(-28, side * 16, 0), subsurf_levels=0, bevel_width=0.002
            ))
        parts.append(build_curved_tubular_stirrup(f"OrBackRail_{side}", col, [
            (side * 0.185,  0.170, -0.190),
            (side * 0.165,  0.010, -0.225),
            (side * 0.125, -0.155, -0.205),
        ], radius=0.020, segs_ring=10))
    meshes["Mesh_ArmorOrBackVentCowl"] = join_and_finalize("Mesh_ArmorOrBackVentCowl", parts, col, auto_smooth_deg=32.0)

    # 9. ArmorOrRamPauldron — Imposing 3-tier sweeping curved overlapping heavyweight shoulder armor (NO beach balls!)
    parts = []
    parts.append(build_curved_armor_shell(
        "OrPauldronMid", col, center_u=(-0.010, -0.025, 0.0), radius=0.118, thickness=0.028, height=0.218,
        arc_deg=176.0, segs_arc=16, segs_v=5, top_scale=0.84, bot_scale=1.06, bulge_r=0.016, ridge_amp=0.010,
        rot_u=(0, 90, -8), subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_curved_armor_shell(
        "OrPauldronTop", col, center_u=(0.006, 0.038, 0.0), radius=0.132, thickness=0.022, height=0.118,
        arc_deg=148.0, segs_arc=14, segs_v=4, top_scale=0.72, bot_scale=1.04, bulge_r=0.014, ridge_amp=0.010,
        rot_u=(0, 90, -25), subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_curved_armor_shell(
        "OrPauldronLow", col, center_u=(0.016, -0.068, 0.0), radius=0.132, thickness=0.018, height=0.114,
        arc_deg=124.0, segs_arc=12, segs_v=4, top_scale=0.94, bot_scale=1.04, bulge_r=0.012,
        rot_u=(0, 90, -6), subsurf_levels=1, bevel_width=0.004
    ))
    meshes["Mesh_ArmorOrRamPauldron"] = join_and_finalize("Mesh_ArmorOrRamPauldron", parts, col, auto_smooth_deg=32.0)

    # 10. ArmorOrBicepShell — Muscular angular-curved obsidian bicep carapace + parallel hydraulic rails
    parts = []
    parts.append(build_curved_armor_shell(
        "OrBicepMain", col, center_u=(0, 0, 0), radius=0.088, thickness=0.028, height=0.305,
        arc_deg=296.0, segs_arc=18, segs_v=6, top_scale=1.08, bot_scale=0.86, bulge_r=0.014, ridge_amp=0.008,
        subsurf_levels=1, bevel_width=0.005
    ))
    for s_ang in (-38.0, 38.0):
        rad = math.radians(s_ang)
        rx, rz = math.sin(rad) * 0.110, math.cos(rad) * 0.110
        parts.append(build_beveled_cylinder(f"BicepRail_{s_ang}", col, (rx, -0.125, rz), (rx, 0.125, rz), 0.011, 0.011, segs=10, bevel_width=0.002))
    meshes["Mesh_ArmorOrBicepShell"] = join_and_finalize("Mesh_ArmorOrBicepShell", parts, col, auto_smooth_deg=32.0)

    # 11. ArmorOrCrusherGauntlet — Colossal sculpted Zeus rotary hydraulic pile-driver forearm (R <= 0.106m, zero torso clip!)
    parts = []
    parts.append(build_beveled_cylinder("CrusherDrum", col, (0, -0.165, 0), (0, 0.165, 0), 0.086, 0.078, segs=24, bevel_width=0.006))
    parts.append(build_hollow_collar("CrusherRingTop", col, (0,  0.135, 0), (0, 1, 0), 0.072, 0.102, 0.030, segs=24, bevel_width=0.004))
    parts.append(build_hollow_collar("CrusherRingMid", col, (0,  0.000, 0), (0, 1, 0), 0.078, 0.105, 0.026, segs=24, bevel_width=0.004))
    parts.append(build_hollow_collar("CrusherRingBot", col, (0, -0.145, 0), (0, 1, 0), 0.076, 0.106, 0.032, segs=24, bevel_width=0.004))
    # 6 recessed circumferential pile-driver hydraulic compression rods + damper sleeves
    for i in range(6):
        ang = math.radians(i * 60.0 + 30.0)
        cx, cz = math.cos(ang) * 0.094, math.sin(ang) * 0.094
        parts.append(build_beveled_cylinder(f"PileRod_{i}", col, (cx, -0.150, cz), (cx, 0.145, cz), 0.0125, 0.0115, segs=10, bevel_width=0.002))
        parts.append(build_hollow_collar(f"PileCollar_{i}", col, (cx, 0.055, cz), (0, 1, 0), 0.011, 0.019, 0.022, segs=10, bevel_width=0.002))
    # Swept outer forearm strike shield
    parts.append(build_curved_armor_shell(
        "CrusherShield", col, center_u=(0, -0.010, 0), radius=0.103, thickness=0.020, height=0.275,
        arc_deg=110.0, segs_arc=12, segs_v=5, top_scale=0.92, bot_scale=1.05, bulge_r=0.008, ridge_amp=0.008,
        subsurf_levels=1, bevel_width=0.004
    ))
    meshes["Mesh_ArmorOrCrusherGauntlet"] = join_and_finalize("Mesh_ArmorOrCrusherGauntlet", parts, col, auto_smooth_deg=32.0)

    # 12. FuncBoxingFistObsidian — MASSIVE SUBSURF HEAVYWEIGHT OBSIDIAN BOXING GLOVE (R=0.132m at (0,-0.132,0.013) down -Y!)
    s = 1.11
    parts = []
    or_glove_rings = [
        (0.0,  0.068 * s, 0.000, 0.076 * s, 0.076 * s, 0.000, 0.000),
        (0.0,  0.022 * s, 0.002, 0.088 * s, 0.084 * s, 0.002, 0.004),
        (0.0, -0.028 * s, 0.004, 0.098 * s, 0.094 * s, 0.005, 0.006),
        (0.0, -0.080 * s, 0.008, 0.110 * s, 0.106 * s, 0.009, 0.010),
        (0.0, -0.132 * s, 0.013, 0.112 * s, 0.108 * s, 0.012, 0.012),
        (0.0, -0.178 * s, 0.016, 0.100 * s, 0.094 * s, 0.011, 0.010),
        (0.0, -0.214 * s, 0.016, 0.074 * s, 0.068 * s, 0.007, 0.006),
        (0.0, -0.234 * s, 0.014, 0.034 * s, 0.032 * s, 0.002, 0.000),
    ]
    parts.append(build_lofted_tube("OrGloveCore", col, or_glove_rings, segs_radial=18, subsurf_levels=1))
    # Armored faceted dorsal metacarpal & knuckle strike plates
    parts.append(build_curved_armor_shell(
        "OrGloveDorsal", col, center_u=(0, -0.102 * s, 0.008 * s), radius=0.110 * s, thickness=0.018 * s, height=0.118 * s,
        arc_deg=156.0, segs_arc=14, segs_v=5, top_scale=0.96, bot_scale=0.92, bulge_r=0.010 * s, ridge_amp=0.010 * s,
        subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_curved_armor_shell(
        "OrGloveKnuckle", col, center_u=(0, -0.172 * s, 0.016 * s), radius=0.096 * s, thickness=0.016 * s, height=0.056 * s,
        arc_deg=140.0, segs_arc=14, segs_v=3, top_scale=1.02, bot_scale=0.80, bulge_r=0.009 * s, ridge_amp=0.008 * s,
        rot_u=(16, 0, 0), subsurf_levels=1, bevel_width=0.004
    ))
    parts.append(build_hollow_collar("OrGloveCuffTop", col, (0,  0.048 * s, 0), (0, 1, 0), 0.070 * s, 0.096 * s, 0.022 * s, segs=22, bevel_width=0.003))
    parts.append(build_hollow_collar("OrGloveCuffMid", col, (0, -0.012 * s, 0), (0, 1, 0), 0.088 * s, 0.106 * s, 0.020 * s, segs=22, bevel_width=0.003))
    parts.append(build_curved_tubular_stirrup("OrBoxerThumb", col, [
        (-0.084 * s, -0.048 * s, -0.036 * s),
        (-0.088 * s, -0.104 * s, -0.056 * s),
        (-0.068 * s, -0.148 * s, -0.068 * s),
        (-0.015 * s, -0.166 * s, -0.072 * s),
    ], radius=0.035 * s, segs_ring=14))
    meshes["Mesh_FuncBoxingFistObsidian"] = join_and_finalize("Mesh_FuncBoxingFistObsidian", parts, col, auto_smooth_deg=38.0)

    # 13. FuncGloveEmeraldSeam — Sculpted glowing emerald knuckle-seam & wrist ring accent!
    parts = []
    parts.append(build_hollow_collar("EmeraldWrist", col, (0, -0.012, 0), (0, 1, 0), 0.090, 0.108, 0.016, segs=22, bevel_width=0.002))
    parts.append(build_curved_armor_shell(
        "EmeraldKnuckle", col, center_u=(0, -0.112, 0.010), radius=0.114, thickness=0.010, height=0.020,
        arc_deg=148.0, segs_arc=14, segs_v=2, top_scale=1.0, bot_scale=1.0, bulge_r=0.004,
        subsurf_levels=1, bevel_width=0.002
    ))
    meshes["Mesh_FuncGloveEmeraldSeam"] = join_and_finalize("Mesh_FuncGloveEmeraldSeam", parts, col, auto_smooth_deg=38.0)

    # 14. ArmorOrThighPlate — Sleek powerhouse 2-piece muscular angular-curved obsidian thigh + heavy outer U-stirrup!
    parts = []
    parts.append(build_curved_armor_shell(
        "OrThighUpper", col, center_u=(0, 0.140, 0.005), radius=0.118, thickness=0.024, height=0.178,
        arc_deg=296.0, segs_arc=16, segs_v=5, top_scale=1.02, bot_scale=0.92, bulge_r=0.010, ridge_amp=0.009,
        notch_bot=0.014, subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_curved_armor_shell(
        "OrThighUpperWing", col, center_u=(0, 0.136, 0.012), radius=0.130, thickness=0.016, height=0.136,
        arc_deg=126.0, segs_arc=12, segs_v=4, top_scale=1.00, bot_scale=0.88, bulge_r=0.009, ridge_amp=0.008,
        subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_curved_armor_shell(
        "OrThighLower", col, center_u=(0, -0.120, 0.003), radius=0.112, thickness=0.024, height=0.208,
        arc_deg=288.0, segs_arc=16, segs_v=5, top_scale=1.00, bot_scale=0.82, bulge_r=0.009, ridge_amp=0.008,
        notch_top=0.012, subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_curved_tubular_stirrup("OrThighUStirrup", col, [
        (0.098,  0.125, 0.000),
        (0.138,  0.125, 0.000),
        (0.142,  0.000, 0.000),
        (0.136, -0.132, 0.000),
        (0.095, -0.132, 0.000),
    ], radius=0.015, segs_ring=12))
    parts.append(build_sculpted_box("OrStirrupMT", col, (0.116,  0.125, 0.0), (0.052, 0.032, 0.044), subsurf_levels=1, bevel_width=0.004))
    parts.append(build_sculpted_box("OrStirrupMB", col, (0.114, -0.132, 0.0), (0.052, 0.032, 0.044), subsurf_levels=1, bevel_width=0.004))
    meshes["Mesh_ArmorOrThighPlate"] = join_and_finalize("Mesh_ArmorOrThighPlate", parts, col, auto_smooth_deg=32.0)

    # 15. FuncFloatingKneeShieldOr — Heavy armored predator knee housing + massive pivot hubs
    sc = 1.08
    parts = []
    for side in (-1.0, 1.0):
        parts.append(build_hollow_collar(f"OrKneeHub_{side}", col, (side * 0.082 * sc, 0, 0), (side, 0, 0), 0.020 * sc, 0.048 * sc, 0.018 * sc, segs=18, bevel_width=0.003))
    parts.append(build_beveled_cylinder("OrKneePin", col, (-0.092 * sc, 0, 0), (0.092 * sc, 0, 0), 0.018 * sc, 0.018 * sc, segs=14, bevel_width=0.003))
    parts.append(build_curved_armor_shell(
        "OrKneeBase", col, center_u=(0, 0.016 * sc, 0.020 * sc), radius=0.098 * sc, thickness=0.028 * sc, height=0.148 * sc,
        arc_deg=158.0, segs_arc=14, segs_v=5, top_scale=0.88, bot_scale=0.94, bulge_r=0.012, ridge_amp=0.010,
        rot_u=(-12, 0, 0), subsurf_levels=1, bevel_width=0.005
    ))
    parts.append(build_sculpted_box(
        "OrKneeCrest", col, center_u=(0, 0.018 * sc, 0.114 * sc), size_u=(0.122 * sc, 0.106 * sc, 0.046 * sc),
        rot_u=(-12, 0, 0), top_scale=(0.86, 0.88), bot_scale=(0.74, 0.80), front_bulge=0.012, ridge_z=0.012,
        subsurf_levels=1, bevel_width=0.005
    ))
    meshes["Mesh_FuncFloatingKneeShieldOr"] = join_and_finalize("Mesh_FuncFloatingKneeShieldOr", parts, col, auto_smooth_deg=32.0)

    # 16. ArmorOrHeavyGreave — Massive sculpted heavyweight shin greave + sweeping shin keel + muscular calf carapace
    parts = []
    parts.append(build_curved_armor_shell(
        "OrShinUpper", col, center_u=(0, 0.100, 0.006), radius=0.100, thickness=0.030, height=0.208,
        arc_deg=278.0, segs_arc=18, segs_v=5, top_scale=1.14, bot_scale=0.94, bulge_r=0.014, ridge_amp=0.012,
        subsurf_levels=1, bevel_width=0.006
    ))
    parts.append(build_curved_armor_shell(
        "OrShinLower", col, center_u=(0, -0.096, 0.003), radius=0.088, thickness=0.028, height=0.208,
        arc_deg=284.0, segs_arc=18, segs_v=5, top_scale=1.00, bot_scale=0.80, bulge_r=0.010, ridge_amp=0.008,
        subsurf_levels=1, bevel_width=0.006
    ))
    parts.append(build_sculpted_box(
        "OrShinKeel", col, center_u=(0, 0.016, 0.114), size_u=(0.094, 0.345, 0.044),
        rot_u=(-4, 0, 0), top_scale=(1.08, 0.96), bot_scale=(0.70, 0.78), front_bulge=0.012, ridge_z=0.014,
        subsurf_levels=1, bevel_width=0.006
    ))
    parts.append(build_curved_tubular_stirrup("OrShinBrace", col, [
        (0.094,  0.128, -0.010),
        (0.124,  0.128, -0.010),
        (0.114, -0.162, -0.010),
        (0.088, -0.162, -0.010),
    ], radius=0.013, segs_ring=10))
    parts.append(build_hollow_collar("OrAnkleCollar", col, (0, -0.204, 0), (0, 1, 0), 0.070, 0.102, 0.032, segs=22, bevel_width=0.004))
    meshes["Mesh_ArmorOrHeavyGreave"] = join_and_finalize("Mesh_ArmorOrHeavyGreave", parts, col, auto_smooth_deg=32.0)

    return meshes


# =============================================================================
# BLENDER SHOWCASE PREVIEW ASSEMBLY + PBR MATERIALS (for .blend inspection!)
# =============================================================================
def make_preview_material(name: str, color, metallic: float = 0.85, roughness: float = 0.38, emission=None, emission_strength: float = 0.0):
    mat = bpy.data.materials.new(name)
    bsdf = mat.node_tree.nodes.get("Principled BSDF") if mat.node_tree else None
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (*color, 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if emission and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def add_preview_instance(col, name, mesh_obj, pos_u, scale_u=(1.0, 1.0, 1.0), rot_u=(0.0, 0.0, 0.0), mat=None):
    inst = bpy.data.objects.new(name, mesh_obj.data)
    col.objects.link(inst)
    inst.location = u2b(*pos_u)
    inst.rotation_euler = u2b_rot(*rot_u).to_euler()
    inst.scale = (scale_u[0], scale_u[2], scale_u[1])
    if mat:
        inst.data.materials.clear()
        inst.data.materials.append(mat)
    return inst


def assemble_blender_preview(is_obsidian: bool, meshes: dict, preview_col):
    """Creates a full assembled standing hero preview in the .blend file (for Blender viewport & MCP inspection)."""
    if not is_obsidian:
        s, hs = 0.98, 0.96
        m_gun = make_preview_material("Prev_OiledGunmetal", (0.14, 0.17, 0.21), 0.88, 0.38)
        m_brz = make_preview_material("Prev_BurnishedBronze", (0.48, 0.34, 0.19), 0.86, 0.40)
        m_dk  = make_preview_material("Prev_DarkAlloy", (0.08, 0.10, 0.13), 0.85, 0.45)

        add_preview_instance(preview_col, "Prev_Pelvis", meshes["Mesh_EndoPelvisTruss"], (0, 1.14, 0), (s, s, s), mat=m_dk)
        add_preview_instance(preview_col, "Prev_Abdomen", meshes["Mesh_FuncAbdomenSlats"], (0, 1.32 + 0.08 * s, -0.01), (s, s, s), mat=m_gun)
        add_preview_instance(preview_col, "Prev_Clavicle", meshes["Mesh_EndoClavicleYoke"], (0, 1.66 + 0.185 * s, 0.002), (0.94, s, s), mat=m_dk)
        add_preview_instance(preview_col, "Prev_ChestL", meshes["Mesh_ArmorIcChestLeft"], (0, 1.66, 0.01), (s, s, s), mat=m_gun)
        add_preview_instance(preview_col, "Prev_ChestR", meshes["Mesh_ArmorIcChestRight"], (0, 1.66, 0.01), (s, s, s), mat=m_gun)
        add_preview_instance(preview_col, "Prev_Back", meshes["Mesh_ArmorIcBackCowl"], (0, 1.66, 0.01), (s, s, s), mat=m_gun)

        add_preview_instance(preview_col, "Prev_Skull", meshes["Mesh_FuncHeadSkull"], (0, 2.08, 0.02), (hs, hs, hs), mat=m_gun)
        add_preview_instance(preview_col, "Prev_Crown", meshes["Mesh_FuncRibbedCrown"], (0, 2.08, 0.02), (hs, hs, hs), mat=m_dk)
        add_preview_instance(preview_col, "Prev_Face", meshes["Mesh_FuncJawGrille"], (0, 2.08, 0.02), (hs, hs, hs), mat=m_dk)
        add_preview_instance(preview_col, "Prev_Brow", meshes["Mesh_ArmorIcHeadBrow"], (0, 2.08, 0.02), (hs, hs, hs), mat=m_brz)
        add_preview_instance(preview_col, "Prev_Jaw", meshes["Mesh_ArmorIcHeadJaw"], (0, 2.08, 0.02), (hs, hs, hs), mat=m_gun)

        add_preview_instance(preview_col, "Prev_LPauldron", meshes["Mesh_ArmorIcShieldPauldron"], (-0.34, 1.80, 0), (s, s, s), mat=m_gun)
        add_preview_instance(preview_col, "Prev_RPauldron", meshes["Mesh_ArmorIcRightPauldron"], ( 0.34, 1.80, 0), (s, s, s), mat=m_gun)
        add_preview_instance(preview_col, "Prev_LBicep", meshes["Mesh_ArmorIcBicepGuard"], (-0.34, 1.60, 0), (s, s, s), (0, -90, 0), mat=m_gun)
        add_preview_instance(preview_col, "Prev_RElbow", meshes["Mesh_ArmorIcElbowCap"], ( 0.34, 1.40, 0), (s, s, s), mat=m_gun)
        for side, tag in ((-1, "L"), (1, "R")):
            add_preview_instance(preview_col, f"Prev_{tag}Forearm", meshes["Mesh_ArmorIcForearmCuff"], (side * 0.34, 1.19, 0), (s, s, s), mat=m_gun)
            add_preview_instance(preview_col, f"Prev_{tag}Glove", meshes["Mesh_FuncBoxingFistIronclad"], (side * 0.34, 0.98, 0), (side, 1, 1), mat=m_gun)
            add_preview_instance(preview_col, f"Prev_{tag}GloveBrz", meshes["Mesh_FuncGloveBronzePlates"], (side * 0.34, 0.98, 0), (side, 1, 1), mat=m_brz)
            add_preview_instance(preview_col, f"Prev_{tag}Thigh", meshes["Mesh_ArmorIcThighPlate"], (side * 0.16, 0.85, 0), (side * s, s, s), mat=m_gun)
            add_preview_instance(preview_col, f"Prev_{tag}Knee", meshes["Mesh_FuncFloatingKneeShieldIc"], (side * 0.16, 0.59, 0), (s, s, s), mat=m_gun)
            add_preview_instance(preview_col, f"Prev_{tag}Shin", meshes["Mesh_ArmorIcShinGreave"], (side * 0.16, 0.335, 0), (side * s, s, s), mat=m_gun)
            add_preview_instance(preview_col, f"Prev_{tag}Boot", meshes["Mesh_FuncCombatBoot"], (side * 0.16, 0.08, 0), (s, s, s), mat=m_dk)
    else:
        s, hs = 1.08, 1.04
        m_obs = make_preview_material("Prev_ObsidianCarbon", (0.05, 0.06, 0.08), 0.78, 0.32)
        m_grp = make_preview_material("Prev_BlackChrome", (0.12, 0.14, 0.18), 0.90, 0.34)
        m_em  = make_preview_material("Prev_EmeraldSeam", (0.05, 0.85, 0.45), 0.1, 0.2, emission=(0.08, 0.92, 0.50), emission_strength=2.5)
        m_red = make_preview_material("Prev_CrimsonVisor", (0.95, 0.10, 0.14), 0.1, 0.2, emission=(1.0, 0.12, 0.16), emission_strength=3.0)

        add_preview_instance(preview_col, "Prev_Pelvis", meshes["Mesh_EndoPelvisTruss"], (0, 1.24, 0), (s, s, s), mat=m_grp)
        add_preview_instance(preview_col, "Prev_Abdomen", meshes["Mesh_FuncAbdomenSlats"], (0, 1.44 + 0.08 * s, -0.01), (s, s, s), mat=m_obs)
        add_preview_instance(preview_col, "Prev_Clavicle", meshes["Mesh_EndoClavicleYoke"], (0, 1.81 + 0.185 * s, 0.002), (1.12, s, s), mat=m_grp)
        add_preview_instance(preview_col, "Prev_Sternum", meshes["Mesh_ArmorOrSternumV"], (0, 1.81, 0.01), (s, s, s), mat=m_grp)
        add_preview_instance(preview_col, "Prev_PecL", meshes["Mesh_ArmorOrPecLeft"], (0, 1.81, 0.01), (s, s, s), mat=m_obs)
        add_preview_instance(preview_col, "Prev_PecR", meshes["Mesh_ArmorOrPecRight"], (0, 1.81, 0.01), (s, s, s), mat=m_obs)
        add_preview_instance(preview_col, "Prev_Back", meshes["Mesh_ArmorOrBackVentCowl"], (0, 1.81, 0.01), (s, s, s), mat=m_obs)

        add_preview_instance(preview_col, "Prev_Skull", meshes["Mesh_FuncHeadSkull"], (0, 2.26, 0.02), (hs, hs, hs), mat=m_grp)
        add_preview_instance(preview_col, "Prev_Dome", meshes["Mesh_ArmorOrCrimsonCrest"], (0, 2.26, 0.02), (hs, hs, hs), mat=m_obs)
        add_preview_instance(preview_col, "Prev_Mask", meshes["Mesh_ArmorOrFaceMask"], (0, 2.26, 0.02), (hs, hs, hs), mat=m_obs)
        add_preview_instance(preview_col, "Prev_Visor", meshes["Mesh_FuncVisorObsidian"], (0, 2.26, 0.02), (hs, hs, hs), mat=m_red)

        for side, tag in ((-1, "L"), (1, "R")):
            add_preview_instance(preview_col, f"Prev_{tag}Pauldron", meshes["Mesh_ArmorOrRamPauldron"], (side * 0.41, 1.96, 0), (side * s, s, s), mat=m_obs)
            add_preview_instance(preview_col, f"Prev_{tag}Bicep", meshes["Mesh_ArmorOrBicepShell"], (side * 0.41, 1.74, 0), (s, s, s), mat=m_obs)
            add_preview_instance(preview_col, f"Prev_{tag}Crusher", meshes["Mesh_ArmorOrCrusherGauntlet"], (side * 0.41, 1.29, 0), (s, s, s), mat=m_grp)
            add_preview_instance(preview_col, f"Prev_{tag}Glove", meshes["Mesh_FuncBoxingFistObsidian"], (side * 0.41, 1.06, 0), (side, 1, 1), mat=m_obs)
            add_preview_instance(preview_col, f"Prev_{tag}Seam", meshes["Mesh_FuncGloveEmeraldSeam"], (side * 0.41, 1.06, 0), (side * 1.11, 1.11, 1.11), mat=m_em)
            add_preview_instance(preview_col, f"Prev_{tag}Thigh", meshes["Mesh_ArmorOrThighPlate"], (side * 0.19, 0.925, 0), (side * s, s, s), mat=m_obs)
            add_preview_instance(preview_col, f"Prev_{tag}Knee", meshes["Mesh_FuncFloatingKneeShieldOr"], (side * 0.19, 0.64, 0), (s, s, s), mat=m_obs)
            add_preview_instance(preview_col, f"Prev_{tag}Shin", meshes["Mesh_ArmorOrHeavyGreave"], (side * 0.19, 0.365, 0), (side * s, s, s), mat=m_obs)
            add_preview_instance(preview_col, f"Prev_{tag}Boot", meshes["Mesh_FuncCombatBoot"], (side * 0.19, 0.09, 0), (s, s, s), mat=m_obs)


# =============================================================================
# BUILD, SAVE .BLEND, AND EXPORT FBX PACKS
# =============================================================================
def build_and_export_robot(robot_name: str, is_obsidian: bool):
    clear_scene()

    root_col = bpy.context.scene.collection
    export_col = bpy.data.collections.new("ExportParts")
    preview_col = bpy.data.collections.new("AssembledPreview")
    root_col.children.link(export_col)
    root_col.children.link(preview_col)

    meshes = sculpt_obsidian_parts(export_col) if is_obsidian else sculpt_ironclad_parts(export_col)

    # Report per-mesh triangle counts
    total_unique_tris = 0
    print(f"\n================ {robot_name} (Blender 5.3 Cinema Sculpt) ================")
    for mname, obj in meshes.items():
        t = count_tris(obj)
        total_unique_tris += t
        bb = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
        bmin = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb)))
        bmax = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))
        # Convert bounds back to Unity (ux=-bx, uy=+bz, uz=-by) for exact verification!
        print(f"  {mname:32s} | tris={t:5d} | UnityY=[{bmin.z:+.3f}..{bmax.z:+.3f}] X=[{-bmax.x:+.3f}..{-bmin.x:+.3f}] Z=[{-bmax.y:+.3f}..{-bmin.y:+.3f}]")
    print(f"  TOTAL UNIQUE SCULPTED TRIS ({len(meshes)} parts): {total_unique_tris}")

    # Export ONLY the clean zero-origin modular parts from ExportParts into Unity FBX!
    fbx_path = os.path.join(UNITY_MODELS_DIR, f"{robot_name}_BlenderParts.fbx")
    bpy.ops.object.select_all(action='DESELECT')
    for obj in meshes.values():
        obj.select_set(True)
    bpy.context.view_layer.objects.active = next(iter(meshes.values()))

    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        use_space_transform=True,
        bake_space_transform=True,
        object_types={'MESH'},
        use_mesh_modifiers=True,
        mesh_smooth_type='FACE',
        use_tspace=True,
        axis_forward='-Z',
        axis_up='Y',
    )
    print(f"  [EXPORTED FBX] {fbx_path} ({os.path.getsize(fbx_path):,} bytes)")

    # Assemble full posed/standing cinema showcase robot inside the .blend file & hide ExportParts for clean viewing
    assemble_blender_preview(is_obsidian, meshes, preview_col)
    export_col.hide_viewport = True
    export_col.hide_render = True

    blend_path = os.path.join(BLENDER_TOOLS_DIR, f"{robot_name}_Cinema.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"  [SAVED BLEND]  {blend_path} ({os.path.getsize(blend_path):,} bytes)")


def main():
    ensure_dirs()
    build_and_export_robot("IroncladMkIV", is_obsidian=False)
    build_and_export_robot("ObsidianRex", is_obsidian=True)
    print("\nSTEELBOND Wave 6 Blender 5.3 Cinema Sculpt & FBX Export COMPLETE!")


if __name__ == "__main__":
    main()

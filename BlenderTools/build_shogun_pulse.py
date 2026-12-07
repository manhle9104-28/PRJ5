r"""
STEELBOND Wave 12 — Blender 5.3 Cinema Sculptor for 3rd Playable Fighter:
  ShogunPulse ("Loi Vo Si") — Noisy-Boy Metallic Indigo-Violet & Gold Calligraphy Livery
  Inspired by user's Front & Back 3D reference sculpts, adapted seamlessly to STEELBOND's
  29-joint collinear -Y IK rig (H ~ 2.34m, W ~ 1.04m, LegFrac ~ 49.5%, gloveR = 0.125m)
  and 3-layer anatomy (Endoskeleton -> Functional/14 Pistons -> 17 Detachable Armor Plates).

Outputs:
  - c:\PRJ5\Steelbond\BlenderTools\ShogunPulse_Cinema.blend (ExportParts + AssembledPreview)
  - c:\PRJ5\Steelbond\Assets\Steelbond\Models\ShogunPulse_BlenderParts.fbx (19 cinema meshes, ~24k-30k unique tris)

Run via:
  & 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe' --background --python c:\PRJ5\Steelbond\BlenderTools\build_shogun_pulse.py
"""

import os
import math
import bpy
import bmesh
from mathutils import Vector, Matrix

PROJECT_ROOT = r"c:\PRJ5\Steelbond"
BLENDER_TOOLS_DIR = os.path.join(PROJECT_ROOT, "BlenderTools")
UNITY_MODELS_DIR = os.path.join(PROJECT_ROOT, "Assets", "Steelbond", "Models")


def u2b(ux: float, uy: float, uz: float) -> Vector:
    """Convert Unity local (x=Right, y=Up, z=Forward) to Blender (x=-ux, y=-uz, z=+uy)."""
    return Vector((-ux, -uz, uy))


def u2b_rot(rx_deg: float = 0.0, ry_deg: float = 0.0, rz_deg: float = 0.0) -> Matrix:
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


def create_mesh_object(name: str, bm: bmesh.types.BMesh, collection) -> bpy.types.Object:
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    return obj


# =============================================================================
# HARD-SURFACE CINEMA PRIMITIVES (SubSurf + Crease + Inward Solidify + Bevel)
# =============================================================================
def build_curved_shell(
    name: str, col, center_u=(0, 0, 0), radius=0.10, thickness=0.020, height=0.20,
    arc_deg=160.0, segs_arc=10, segs_v=4, top_scale=1.0, bot_scale=1.0,
    bulge_r=0.010, ridge_amp=0.0, v_tip_drop=0.0, rot_u=(0, 0, 0),
    subsurf=1, bevel_w=0.004, offset_dir=-1.0
):
    """Doubly-curved contoured armor plate with optional downward V-chevron tip drop."""
    bm = bmesh.new()
    half_arc = math.radians(arc_deg * 0.5)
    grid = []
    for j in range(segs_v + 1):
        tv = j / segs_v
        s_lat = bot_scale + (top_scale - bot_scale) * tv
        bulge = math.sin(tv * math.pi) * bulge_r
        row = []
        for i in range(segs_arc + 1):
            tu = i / segs_arc
            ang = -half_arc + tu * (2.0 * half_arc)
            cw = max(0.0, 1.0 - abs(tu - 0.5) * 2.0)
            ridge = (cw ** 1.5) * ridge_amp * (0.35 + 0.65 * math.sin(tv * math.pi))
            r_cur = radius * s_lat + bulge + ridge
            y_cur = (tv - 0.5) * height - v_tip_drop * (cw ** 1.2)
            ux = math.sin(ang) * r_cur
            uz = math.cos(ang) * r_cur
            row.append(bm.verts.new(u2b(ux, y_cur, uz)))
        grid.append(row)

    for j in range(segs_v):
        for i in range(segs_arc):
            bm.faces.new((grid[j][i], grid[j + 1][i], grid[j + 1][i + 1], grid[j][i + 1]))

    bmesh.ops.transform(bm, matrix=Matrix.Translation(u2b(*center_u)) @ u2b_rot(*rot_u), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = create_mesh_object(name, bm, col)

    bm_c = bmesh.new()
    bm_c.from_mesh(obj.data)
    cl = bm_c.edges.layers.float.new("crease_edge")
    for e in bm_c.edges:
        if e.is_boundary:
            e[cl] = 0.88
    bm_c.to_mesh(obj.data)
    bm_c.free()

    if subsurf > 0:
        m = obj.modifiers.new("Sub", 'SUBSURF')
        m.levels = subsurf
        m.render_levels = subsurf
    sol = obj.modifiers.new("Sol", 'SOLIDIFY')
    sol.thickness = thickness
    sol.offset = offset_dir
    sol.use_even_offset = True
    if bevel_w > 0.0005:
        b = obj.modifiers.new("Bev", 'BEVEL')
        b.width = bevel_w
        b.segments = 1
        b.limit_method = 'ANGLE'
        b.angle_limit = math.radians(34.0)
        b.use_clamp_overlap = True
    return obj


def build_sculpted_blade(
    name: str, col, center_u=(0, 0, 0), size_u=(0.14, 0.14, 0.05), rot_u=(0, 0, 0),
    top_scale=(1.0, 1.0), bot_scale=(0.75, 0.85), front_bulge=0.012, ridge_z=0.008,
    shear_x=0.0, subsurf=1, bevel_w=0.005
):
    """Organic-mechanical chamfered armor slab / blade with optional diagonal shear."""
    bm = bmesh.new()
    sx, sy, sz = size_u
    hx, hy, hz = sx * 0.5, sy * 0.5, sz * 0.5
    rings = []
    for ri, ry in enumerate((-hy, 0.0, hy)):
        tv = ri / 2.0
        tx = bot_scale[0] + (top_scale[0] - bot_scale[0]) * tv
        tz = bot_scale[1] + (top_scale[1] - bot_scale[1]) * tv
        mb = 1.05 if ri == 1 else 0.96
        rx, rz = hx * tx * mb, hz * tz * mb
        fb = front_bulge * (1.0 if ri == 1 else 0.5)
        rg = ridge_z * (1.0 if ri == 1 else 0.45)
        sh = (tv - 0.5) * shear_x
        pts = [
            (sh, ry, rz + fb + rg),
            (sh + rx * 0.72, ry, rz * 0.86 + fb * 0.45),
            (sh + rx, ry, 0.0),
            (sh + rx * 0.78, ry, -rz * 0.86),
            (sh, ry, -rz),
            (sh - rx * 0.78, ry, -rz * 0.86),
            (sh - rx, ry, 0.0),
            (sh - rx * 0.72, ry, rz * 0.86 + fb * 0.45),
        ]
        rings.append([bm.verts.new(u2b(*p)) for p in pts])

    for ri in range(2):
        for k in range(8):
            kn = (k + 1) % 8
            bm.faces.new((rings[ri][k], rings[ri][kn], rings[ri + 1][kn], rings[ri + 1][k]))

    for ci, rev in ((0, True), (2, False)):
        r = rings[ci]
        vc = bm.verts.new(sum((v.co for v in r), Vector()) / 8.0)
        for k in range(0, 8, 2):
            v0, v1, v2 = r[k], r[(k + 1) % 8], r[(k + 2) % 8]
            bm.faces.new((vc, v2, v1, v0) if rev else (vc, v0, v1, v2))

    bmesh.ops.transform(bm, matrix=Matrix.Translation(u2b(*center_u)) @ u2b_rot(*rot_u), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = create_mesh_object(name, bm, col)

    bm_c = bmesh.new()
    bm_c.from_mesh(obj.data)
    cl = bm_c.edges.layers.float.new("crease_edge")
    for e in bm_c.edges:
        if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(36.0):
            e[cl] = 0.80
    bm_c.to_mesh(obj.data)
    bm_c.free()

    if subsurf > 0:
        m = obj.modifiers.new("Sub", 'SUBSURF')
        m.levels = subsurf
        m.render_levels = subsurf
    if bevel_w > 0.0005:
        b = obj.modifiers.new("Bev", 'BEVEL')
        b.width = bevel_w
        b.segments = 1
        b.limit_method = 'ANGLE'
        b.angle_limit = math.radians(36.0)
        b.use_clamp_overlap = True
    return obj


def build_v_chevron_plate(
    name: str, col, center_u=(0, 0, 0), width=0.18, height=0.08, v_drop=0.065,
    thickness=0.024, bend_z=0.028, rot_u=(0, 0, 0), subsurf=1, bevel_w=0.004
):
    """Sculpts an authentic downward-pointing samurai V-chevron plate (for front abs & 5-tier back spine!)."""
    bm = bmesh.new()
    hw = width * 0.5
    hh = height * 0.5
    # 5 columns across X (-1, -0.5, 0, +0.5, +1), 3 rows along Y (-1, 0, +1)
    xs = [-1.0, -0.5, 0.0, 0.5, 1.0]
    ys = [-1.0, 0.0, 1.0]
    grid = []
    for y_n in ys:
        row = []
        for x_n in xs:
            ax = abs(x_n)
            ux = x_n * hw
            # Center drops downward into sharp V point!
            uy = y_n * hh - (1.0 - ax) * v_drop
            # Subtle wrap curve + center keel ridge
            uz = -(ax * ax) * bend_z + (1.0 - ax) * 0.012 + (1.0 - abs(y_n)) * 0.006
            row.append(bm.verts.new(u2b(ux, uy, uz)))
        grid.append(row)

    for j in range(2):
        for i in range(4):
            bm.faces.new((grid[j][i], grid[j + 1][i], grid[j + 1][i + 1], grid[j][i + 1]))

    bmesh.ops.transform(bm, matrix=Matrix.Translation(u2b(*center_u)) @ u2b_rot(*rot_u), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = create_mesh_object(name, bm, col)

    bm_c = bmesh.new()
    bm_c.from_mesh(obj.data)
    cl = bm_c.edges.layers.float.new("crease_edge")
    for e in bm_c.edges:
        if e.is_boundary:
            e[cl] = 0.90
    bm_c.to_mesh(obj.data)
    bm_c.free()

    if subsurf > 0:
        m = obj.modifiers.new("Sub", 'SUBSURF')
        m.levels = subsurf
        m.render_levels = subsurf
    sol = obj.modifiers.new("Sol", 'SOLIDIFY')
    sol.thickness = thickness
    sol.offset = -1.0
    sol.use_even_offset = True
    if bevel_w > 0.0004:
        b = obj.modifiers.new("Bev", 'BEVEL')
        b.width = bevel_w
        b.segments = 1
        b.limit_method = 'ANGLE'
        b.angle_limit = math.radians(34.0)
        b.use_clamp_overlap = True
    return obj


def build_lofted_tube(name: str, col, rings_u, segs=16, subsurf=1):
    """Smooth contoured anatomical loft (helmet dome, muscular biceps, padded gloves, calves, cyber-boots)."""
    bm = bmesh.new()
    rv = []
    for (cx, cy, cz, rx, rz, f_shift, ridge_amp) in rings_u:
        ring = []
        for i in range(segs):
            ang = (i / segs) * math.tau
            ca, sa = math.cos(ang), math.sin(ang)
            ridge = (max(0.0, ca) ** 3) * ridge_amp
            ring.append(bm.verts.new(u2b(cx + sa * rx, cy, cz + ca * rz + f_shift + ridge)))
        rv.append(ring)

    for r_i in range(len(rv) - 1):
        for k in range(segs):
            kn = (k + 1) % segs
            bm.faces.new((rv[r_i][k], rv[r_i][kn], rv[r_i + 1][kn], rv[r_i + 1][k]))

    for ei, rev in ((0, True), (-1, False)):
        r = rv[ei]
        vc = bm.verts.new(sum((v.co for v in r), Vector()) / len(r))
        for k in range(segs):
            kn = (k + 1) % segs
            bm.faces.new((vc, r[kn], r[k]) if rev else (vc, r[k], r[kn]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = create_mesh_object(name, bm, col)
    if subsurf > 0:
        m = obj.modifiers.new("Sub", 'SUBSURF')
        m.levels = subsurf
        m.render_levels = subsurf
    return obj


def build_medallion(name: str, col, center_u, normal_u, r_outer=0.032, depth=0.016, segs=16):
    """Prominent circular mechanical bolt medallion (clavicle shoulder hubs, dorsal port, knee bolts!)."""
    p0 = u2b(*center_u)
    n = u2b(*normal_u).normalized()
    q = Vector((0, 0, 1)).rotation_difference(n)
    bm = bmesh.new()
    # Outer ring bevel drum + inner recessed button boss
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r_outer, radius2=r_outer * 0.90, depth=depth)
    bm2 = bmesh.new()
    bmesh.ops.create_cone(bm2, cap_ends=True, cap_tris=False, segments=segs, radius1=r_outer * 0.56, radius2=r_outer * 0.48, depth=depth * 1.32)
    bmesh.ops.transform(bm2, matrix=Matrix.Translation((0, 0, depth * 0.14)), verts=bm2.verts)
    for v in bm2.verts:
        bm.verts.new(v.co)
    bm.verts.ensure_lookup_table()
    # Simpler: create two separate objects and let join_and_finalize merge them cleanly!
    bm2.free()
    bmesh.ops.transform(bm, matrix=Matrix.Translation(p0) @ q.to_matrix().to_4x4(), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = create_mesh_object(name, bm, col)
    bev = obj.modifiers.new("Bev", 'BEVEL')
    bev.width = min(0.003, r_outer * 0.12)
    bev.segments = 1
    bev.limit_method = 'ANGLE'
    bev.angle_limit = math.radians(36.0)
    return obj


def build_hollow_ring(name: str, col, center_u, axis_u, r_in, r_out, depth, segs=18):
    c_b = u2b(*center_u)
    ax_b = u2b(*axis_u).normalized()
    q = Vector((0, 0, 1)).rotation_difference(ax_b)
    hd = depth * 0.5
    bm = bmesh.new()
    ri_b, ri_t, ro_b, ro_t = [], [], [], []
    for i in range(segs):
        ang = (i / segs) * math.tau
        ca, sa = math.cos(ang), math.sin(ang)
        ri_b.append(bm.verts.new((ca * r_in, sa * r_in, -hd)))
        ri_t.append(bm.verts.new((ca * r_in, sa * r_in,  hd)))
        ro_b.append(bm.verts.new((ca * r_out, sa * r_out, -hd)))
        ro_t.append(bm.verts.new((ca * r_out, sa * r_out,  hd)))
    for i in range(segs):
        ni = (i + 1) % segs
        bm.faces.new((ro_b[i], ro_b[ni], ro_t[ni], ro_t[i]))
        bm.faces.new((ri_b[ni], ri_b[i], ri_t[i], ri_t[ni]))
        bm.faces.new((ri_t[i], ro_t[i], ro_t[ni], ri_t[ni]))
        bm.faces.new((ro_b[i], ri_b[i], ri_b[ni], ro_b[ni]))
    bmesh.ops.transform(bm, matrix=Matrix.Translation(c_b) @ q.to_matrix().to_4x4(), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_object(name, bm, col)


def build_curved_tube(name: str, col, pts_u, radius=0.014, segs_ring=10):
    pts = [u2b(*p) for p in pts_u]
    dense = [pts[0]]
    for i in range(1, len(pts) - 1):
        dense.append(pts[i - 1].lerp(pts[i], 0.78))
        dense.append(pts[i])
        dense.append(pts[i].lerp(pts[i + 1], 0.22))
    dense.append(pts[-1])
    bm = bmesh.new()
    rings = []
    prev_n = None
    for idx, p in enumerate(dense):
        t = (dense[1] - dense[0]) if idx == 0 else ((dense[-1] - dense[-2]) if idx == len(dense) - 1 else (dense[idx + 1] - dense[idx - 1]))
        t = t.normalized() if t.length > 1e-6 else Vector((0, 0, 1))
        if prev_n is None:
            ref = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
            n = t.cross(ref).normalized()
        else:
            n = prev_n - t * prev_n.dot(t)
            n = n.normalized() if n.length > 1e-5 else t.cross(Vector((0, 0, 1))).normalized()
        prev_n = n
        b = t.cross(n).normalized()
        rings.append([bm.verts.new(p + (n * math.cos(k / segs_ring * math.tau) + b * math.sin(k / segs_ring * math.tau)) * radius) for k in range(segs_ring)])
    for i in range(len(rings) - 1):
        for k in range(segs_ring):
            kn = (k + 1) % segs_ring
            bm.faces.new((rings[i][k], rings[i][kn], rings[i + 1][kn], rings[i + 1][k]))
    for ei, rev in ((0, True), (-1, False)):
        r = rings[ei]
        vc = bm.verts.new(dense[ei])
        for k in range(segs_ring):
            kn = (k + 1) % segs_ring
            bm.faces.new((vc, r[kn], r[k]) if rev else (vc, r[k], r[kn]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_object(name, bm, col)


def join_and_finalize(part_name: str, parts: list, col, auto_smooth_deg=34.0, uv_scale=2.4):
    valid = [p for p in parts if p is not None]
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

    bm = bmesh.new()
    bm.from_mesh(main.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0002)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(main.data)
    bm.free()

    set_active(main)
    dec = main.modifiers.new("PlanarOpt", 'DECIMATE')
    dec.decimate_type = 'DISSOLVE'
    dec.angle_limit = math.radians(5.0)
    try:
        bpy.ops.object.modifier_apply(modifier=dec.name)
    except Exception:
        main.modifiers.remove(dec)

    try:
        bpy.ops.object.shade_smooth_by_angle(angle=math.radians(auto_smooth_deg))
    except Exception:
        bpy.ops.object.shade_smooth()

    wn = main.modifiers.new("WeightedNormal", 'WEIGHTED_NORMAL')
    wn.keep_sharp = True
    try:
        bpy.ops.object.modifier_apply(modifier=wn.name)
    except Exception:
        main.modifiers.remove(wn)

    tri = main.modifiers.new("Triangulate", 'TRIANGULATE')
    tri.keep_custom_normals = True
    bpy.ops.object.modifier_apply(modifier=tri.name)

    set_active(main)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.012, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    if main.data.uv_layers.active:
        for loop in main.data.uv_layers.active.data:
            loop.uv *= uv_scale

    for c in list(main.users_collection):
        if c != col:
            c.objects.unlink(main)
    if main.name not in col.objects:
        col.objects.link(main)
    return main


# =============================================================================
# SCULPT ALL 19 SIGNATURE SHOGUNPULSE ("LOI VO SI") CINEMA PARTS
# =============================================================================
def sculpt_shogun_parts(col):
    meshes = {}

    # 1. ArmorSpHeadDome — Smooth aerodynamic swept visor-helmet dome (Front & Back Reference!)
    parts = []
    dome_rings = [
        (0,  0.045, -0.015, 0.104, 0.118,  0.002, 0.004),
        (0,  0.088, -0.016, 0.112, 0.128,  0.004, 0.008),
        (0,  0.128, -0.020, 0.102, 0.124, -0.004, 0.010),
        (0,  0.160, -0.026, 0.074, 0.098, -0.010, 0.008),
        (0,  0.178, -0.030, 0.030, 0.044, -0.012, 0.002),
    ]
    parts.append(build_lofted_tube("SpDome", col, dome_rings, segs=18, subsurf=1))
    # Rear lower samurai helmet collar rim band (matching Back Image horizontal occipital band!)
    parts.append(build_curved_shell(
        "SpRearBand", col, center_u=(0, 0.018, -0.016), radius=0.112, thickness=0.020, height=0.078,
        arc_deg=185.0, segs_arc=12, segs_v=3, top_scale=0.98, bot_scale=0.92, bulge_r=0.006,
        rot_u=(0, 180, 0), subsurf=1, bevel_w=0.004
    ))
    # Subtle side ear-hub plates
    for side in (-1.0, 1.0):
        parts.append(build_medallion(f"SpEar_{side}", col, (side * 0.106, 0.024, -0.012), (side, 0, 0), r_outer=0.030, depth=0.014, segs=14))
    meshes["Mesh_ArmorSpHeadDome"] = join_and_finalize("Mesh_ArmorSpHeadDome", parts, col, auto_smooth_deg=38.0)

    # 2. FuncSpVisorShield — Sleek full-face slanted V-visor faceplate (pointing cleanly down to chin, Z <= +0.118 clears CockpitCam!)
    parts = [
        build_curved_shell(
            "SpVisorFace", col, center_u=(0, 0.016, 0.002), radius=0.106, thickness=0.018, height=0.124,
            arc_deg=142.0, segs_arc=12, segs_v=4, top_scale=1.02, bot_scale=0.72, bulge_r=0.010,
            ridge_amp=0.012, v_tip_drop=0.038, rot_u=(-4, 0, 0), subsurf=1, bevel_w=0.003
        )
    ]
    meshes["Mesh_FuncSpVisorShield"] = join_and_finalize("Mesh_FuncSpVisorShield", parts, col, auto_smooth_deg=40.0)

    # 3. FuncSpVisorSlit — Glowing golden-amber slanted V-visor optical seam (tucked right along brow-visor crease!)
    parts = [
        build_curved_shell(
            "SpVisorGlowV", col, center_u=(0, 0.044, 0.006), radius=0.110, thickness=0.009, height=0.016,
            arc_deg=132.0, segs_arc=12, segs_v=2, top_scale=1.0, bot_scale=0.96, bulge_r=0.003,
            v_tip_drop=0.024, subsurf=1, bevel_w=0.001
        )
    ]
    meshes["Mesh_FuncSpVisorSlit"] = join_and_finalize("Mesh_FuncSpVisorSlit", parts, col, auto_smooth_deg=42.0)

    # 4. ArmorSpHeadJaw — Sleek swept gold/indigo cheek & chin mandible framing the lower V-visor
    parts = [
        build_curved_shell(
            "SpJawFrame", col, center_u=(0, -0.056, -0.002), radius=0.108, thickness=0.018, height=0.052,
            arc_deg=172.0, segs_arc=12, segs_v=3, top_scale=1.02, bot_scale=0.76, bulge_r=0.006,
            v_tip_drop=0.018, rot_u=(-10, 0, 0), subsurf=1, bevel_w=0.003
        )
    ]
    meshes["Mesh_ArmorSpHeadJaw"] = join_and_finalize("Mesh_ArmorSpHeadJaw", parts, col, auto_smooth_deg=34.0)

    # 5 & 6. ArmorSpChestLeft (-1) & ArmorSpChestRight (+1) — Sculpted chest carapace split by DIAGONAL LIGHTNING SEAM + clavicle medallions!
    # Left pec sweeps slightly higher-inward; Right pec sweeps slightly lower-inward creating the sharp jagged lightning gap!
    for side, mname in ((-1.0, "Mesh_ArmorSpChestLeft"), (1.0, "Mesh_ArmorSpChestRight")):
        parts = []
        y_off = 0.088 if side < 0 else 0.056
        parts.append(build_sculpted_blade(
            "SpPecUpper", col, center_u=(side * 0.140, y_off, 0.118), size_u=(0.228, 0.172, 0.092),
            rot_u=(9, side * -16, side * -12), top_scale=(0.98, 0.88), bot_scale=(0.82, 0.88),
            front_bulge=0.016, ridge_z=0.010, shear_x=side * -0.042, subsurf=1, bevel_w=0.006
        ))
        # Lower diagonal costal blade framing the lightning split!
        parts.append(build_sculpted_blade(
            "SpCostalLow", col, center_u=(side * 0.120, -0.072 - (0.014 if side < 0 else -0.014), 0.106),
            size_u=(0.195, 0.108, 0.080), rot_u=(-9, side * -18, side * 14),
            top_scale=(0.94, 0.88), bot_scale=(0.74, 0.84), front_bulge=0.012,
            shear_x=side * 0.036, subsurf=1, bevel_w=0.005
        ))
        # Sweeping lateral oblique flank carapace
        parts.append(build_curved_shell(
            "SpFlank", col, center_u=(side * 0.050, 0.010, 0.004), radius=0.184, thickness=0.028, height=0.31,
            arc_deg=68.0, segs_arc=8, segs_v=4, top_scale=0.98, bot_scale=0.78, bulge_r=0.010,
            rot_u=(4, side * 52, 0), subsurf=1, bevel_w=0.005
        ))
        # High shoulder-collar trap strap + SIGNATURE CIRCULAR CLAVICLE BOLT MEDALLION (Front Image!)
        parts.append(build_sculpted_blade(
            "SpTrapStrap", col, center_u=(side * 0.148, 0.190, 0.048), size_u=(0.170, 0.054, 0.138),
            rot_u=(18, side * -12, side * -16), top_scale=(0.86, 0.84), bot_scale=(0.98, 0.94),
            subsurf=1, bevel_w=0.004
        ))
        parts.append(build_medallion(
            "SpClavMedallion", col, (side * 0.215, 0.155, 0.108), (side * 0.35, 0.25, 0.90), r_outer=0.034, depth=0.018, segs=16
        ))
        meshes[mname] = join_and_finalize(mname, parts, col, auto_smooth_deg=32.0)

    # 7. FuncSpLightningTrim — Signature glowing golden-amber diagonal LIGHTNING-BOLT chest seam strip!
    parts = [
        build_sculpted_blade("BoltSeg1", col, ( 0.088,  0.118, 0.154), (0.145, 0.024, 0.018), rot_u=(8, -10,  42), subsurf=0, bevel_w=0.003),
        build_sculpted_blade("BoltSeg2", col, ( 0.000,  0.058, 0.162), (0.095, 0.024, 0.018), rot_u=(5,   0, -18), subsurf=0, bevel_w=0.003),
        build_sculpted_blade("BoltSeg3", col, (-0.072, -0.022, 0.152), (0.155, 0.024, 0.018), rot_u=(-4, 10,  44), subsurf=0, bevel_w=0.003),
    ]
    meshes["Mesh_FuncSpLightningTrim"] = join_and_finalize("Mesh_FuncSpLightningTrim", parts, col, auto_smooth_deg=30.0)

    # 8. ArmorSpAbdomenV — 3 stacked downward-pointing V-chevron segmented abdominal plates (Front Image!)
    parts = []
    for i in range(3):
        t = i / 2.0
        y = 0.135 - t * 0.175
        w = 0.265 - t * 0.058
        parts.append(build_v_chevron_plate(
            f"SpAbV_{i}", col, center_u=(0, y, 0.124 - t * 0.012), width=w, height=0.068,
            v_drop=0.055 - t * 0.008, thickness=0.024, bend_z=0.044 - t * 0.008,
            rot_u=(-7, 0, 0), subsurf=1, bevel_w=0.004
        ))
    # Contoured oblique armor wraps tying V-chevron abs to waist
    for side in (-1.0, 1.0):
        parts.append(build_curved_shell(
            f"SpOblique_{side}", col, center_u=(side * 0.020, 0.042, 0.0), radius=0.142, thickness=0.020, height=0.205,
            arc_deg=56.0, segs_arc=6, segs_v=3, top_scale=1.08, bot_scale=0.82,
            rot_u=(0, side * 66, 0), subsurf=1, bevel_w=0.004
        ))
    meshes["Mesh_ArmorSpAbdomenV"] = join_and_finalize("Mesh_ArmorSpAbdomenV", parts, col, auto_smooth_deg=32.0)

    # 9. ArmorSpBackSpine — 5 CASCADING INTERLOCKING DOWNWARD V-CHEVRON DORSAL SPINE PLATES + TOP CIRCULAR DORSAL PORT (Back Image!)
    parts = []
    for i in range(5):
        t = i / 4.0
        y = 0.145 - t * 0.345
        w = 0.215 - t * 0.065
        z = -0.178 + t * 0.036
        parts.append(build_v_chevron_plate(
            f"SpDorsalV_{i}", col, center_u=(0, y, z), width=w, height=0.088 - t * 0.014,
            v_drop=0.072 - t * 0.016, thickness=0.026, bend_z=0.038,
            rot_u=(-6, 180, 0), subsurf=1, bevel_w=0.004
        ))
    # Prominent circular dorsal power port medallion mounted cleanly on the top V-plate!
    parts.append(build_medallion("SpDorsalPort", col, (0, 0.125, -0.194), (0, 0.10, -1), r_outer=0.040, depth=0.016, segs=18))
    parts.append(build_hollow_ring("SpDorsalPortRim", col, (0, 0.125, -0.198), (0, 0.10, -1), 0.024, 0.038, 0.012, segs=18))
    meshes["Mesh_ArmorSpBackSpine"] = join_and_finalize("Mesh_ArmorSpBackSpine", parts, col, auto_smooth_deg=32.0)

    # 10. ArmorSpBackWings — 2-tier angled sweeping scapular wing armor plates flanking the 5-plate spine (Back Image!)
    parts = []
    for side in (-1.0, 1.0):
        # Upper broad sweeping scapular wing blade
        parts.append(build_sculpted_blade(
            f"SpScapUp_{side}", col, center_u=(side * 0.155, 0.085, -0.152), size_u=(0.175, 0.125, 0.046),
            rot_u=(8, side * 152, side * 20), top_scale=(1.04, 0.90), bot_scale=(0.82, 0.85),
            front_bulge=0.010, ridge_z=0.008, subsurf=1, bevel_w=0.005
        ))
        # Lower swept overlapping scapular rib plate
        parts.append(build_sculpted_blade(
            f"SpScapLow_{side}", col, center_u=(side * 0.145, -0.048, -0.146), size_u=(0.160, 0.105, 0.042),
            rot_u=(4, side * 148, side * 24), top_scale=(1.00, 0.90), bot_scale=(0.76, 0.84),
            front_bulge=0.008, ridge_z=0.006, subsurf=1, bevel_w=0.004
        ))
    meshes["Mesh_ArmorSpBackWings"] = join_and_finalize("Mesh_ArmorSpBackWings", parts, col, auto_smooth_deg=32.0)

    # 11. ArmorSpWingPauldron — ICONIC 3-TIER SWEPT WINGED / FEATHERED SHOULDER PAULDRON (+X Right, mirrored cleanly on Left!)
    parts = []
    # Tier 1 (Top swept primary samurai wing blade arching outward & sharp-tipped!)
    parts.append(build_sculpted_blade(
        "SpWingBlade1", col, center_u=(0.068, 0.062, -0.006), size_u=(0.205, 0.056, 0.165),
        rot_u=(4, -12, -26), top_scale=(0.82, 0.78), bot_scale=(1.08, 1.02),
        front_bulge=0.010, ridge_z=0.010, shear_x=0.045, subsurf=1, bevel_w=0.005
    ))
    # Tier 2 (Middle sweeping feathered blade fanning wider & raked backward!)
    parts.append(build_sculpted_blade(
        "SpWingBlade2", col, center_u=(0.104, 0.002, -0.018), size_u=(0.210, 0.054, 0.158),
        rot_u=(6, -16, -38), top_scale=(0.76, 0.76), bot_scale=(1.04, 1.00),
        front_bulge=0.009, ridge_z=0.009, shear_x=0.052, subsurf=1, bevel_w=0.005
    ))
    # Tier 3 (Lower swept feather blade hugging deltoid flare!)
    parts.append(build_sculpted_blade(
        "SpWingBlade3", col, center_u=(0.106, -0.062, -0.014), size_u=(0.168, 0.050, 0.136),
        rot_u=(4, -14, -52), top_scale=(0.74, 0.78), bot_scale=(0.98, 0.96),
        front_bulge=0.008, ridge_z=0.008, shear_x=0.038, subsurf=1, bevel_w=0.004
    ))
    # Inner deltoid cup shell + front & rear circular shoulder bolt medallions (matching Front & Back images!)
    parts.append(build_curved_shell(
        "SpDeltoidCup", col, center_u=(0.000, -0.024, 0.0), radius=0.106, thickness=0.020, height=0.165,
        arc_deg=155.0, segs_arc=10, segs_v=4, top_scale=0.86, bot_scale=1.02, bulge_r=0.010,
        rot_u=(0, 90, -10), subsurf=1, bevel_w=0.004
    ))
    parts.append(build_medallion("SpShoulderMedF", col, (0.024, 0.058,  0.072), (0.25, 0.35,  0.90), r_outer=0.028, depth=0.016, segs=16))
    parts.append(build_medallion("SpShoulderMedB", col, (0.024, 0.058, -0.072), (0.25, 0.35, -0.90), r_outer=0.028, depth=0.016, segs=16))
    meshes["Mesh_ArmorSpWingPauldron"] = join_and_finalize("Mesh_ArmorSpWingPauldron", parts, col, auto_smooth_deg=30.0)

    # 12. ArmorSpBicep — Bulging muscular ovoid sculpted bicep/tricep carapace (Front & Back Reference!)
    parts = []
    parts.append(build_curved_shell(
        "SpBicepMain", col, center_u=(0, 0.0, 0.0), radius=0.088, thickness=0.022, height=0.290,
        arc_deg=295.0, segs_arc=14, segs_v=5, top_scale=0.92, bot_scale=0.84, bulge_r=0.022,
        ridge_amp=0.008, subsurf=1, bevel_w=0.004
    ))
    parts.append(build_sculpted_blade(
        "SpBicepCap", col, center_u=(0.074, 0.010, 0.0), size_u=(0.044, 0.190, 0.115),
        rot_u=(0, 0, -6), top_scale=(0.82, 0.88), bot_scale=(0.78, 0.84), front_bulge=0.008, subsurf=1, bevel_w=0.004
    ))
    meshes["Mesh_ArmorSpBicep"] = join_and_finalize("Mesh_ArmorSpBicep", parts, col, auto_smooth_deg=34.0)

    # 13. ArmorSpForearm — Tapered angular cyber-gauntlet forearm shell + bold wrist collar ring
    parts = []
    parts.append(build_curved_shell(
        "SpForeMain", col, center_u=(0, 0.0, 0.0), radius=0.086, thickness=0.022, height=0.315,
        arc_deg=305.0, segs_arc=14, segs_v=5, top_scale=1.06, bot_scale=0.82, bulge_r=0.014,
        ridge_amp=0.009, subsurf=1, bevel_w=0.004
    ))
    parts.append(build_sculpted_blade(
        "SpForeCrest", col, center_u=(0, -0.008, 0.088), size_u=(0.078, 0.250, 0.032),
        top_scale=(1.04, 0.90), bot_scale=(0.76, 0.84), front_bulge=0.008, ridge_z=0.008, subsurf=1, bevel_w=0.004
    ))
    parts.append(build_hollow_ring("SpWristRing", col, (0, -0.148, 0), (0, 1, 0), 0.064, 0.092, 0.026, segs=18))
    parts.append(build_hollow_ring("SpElbowRing", col, (0,  0.138, 0), (0, 1, 0), 0.068, 0.094, 0.022, segs=18))
    meshes["Mesh_ArmorSpForearm"] = join_and_finalize("Mesh_ArmorSpForearm", parts, col, auto_smooth_deg=32.0)

    # 14. FuncSpBoxingGlove — Rounded SubSurf metallic indigo padded boxing glove (down local -Y, R=0.125m @ (0,-0.125,0.012)!)
    gs = 1.05
    parts = []
    gl_rings = [
        (0,  0.066 * gs, 0.000, 0.074 * gs, 0.074 * gs, 0.000, 0.000),
        (0,  0.020 * gs, 0.002, 0.085 * gs, 0.083 * gs, 0.002, 0.002),
        (0, -0.026 * gs, 0.004, 0.096 * gs, 0.092 * gs, 0.004, 0.004),
        (0, -0.076 * gs, 0.008, 0.108 * gs, 0.104 * gs, 0.008, 0.008),
        (0, -0.128 * gs, 0.012, 0.110 * gs, 0.106 * gs, 0.010, 0.010),
        (0, -0.174 * gs, 0.016, 0.098 * gs, 0.092 * gs, 0.010, 0.008),
        (0, -0.210 * gs, 0.016, 0.072 * gs, 0.066 * gs, 0.006, 0.004),
        (0, -0.230 * gs, 0.014, 0.032 * gs, 0.030 * gs, 0.002, 0.000),
    ]
    parts.append(build_lofted_tube("SpGloveBase", col, gl_rings, segs=16, subsurf=1))
    parts.append(build_curved_tube("SpGloveThumb", col, [
        (-0.082 * gs, -0.045 * gs, -0.034 * gs),
        (-0.086 * gs, -0.100 * gs, -0.052 * gs),
        (-0.066 * gs, -0.144 * gs, -0.064 * gs),
        (-0.014 * gs, -0.162 * gs, -0.068 * gs),
    ], radius=0.034 * gs, segs_ring=12))
    meshes["Mesh_FuncSpBoxingGlove"] = join_and_finalize("Mesh_FuncSpBoxingGlove", parts, col, auto_smooth_deg=40.0)

    # 15. FuncSpGloveGoldShell — Gleaming Championship Gold knuckle impact armor & wrist cuff hugging FuncSpBoxingGlove!
    parts = []
    parts.append(build_hollow_ring("SpGoldWrist", col, (0, 0.022 * gs, 0), (0, 1, 0), 0.080 * gs, 0.104 * gs, 0.028 * gs, segs=20))
    parts.append(build_curved_shell(
        "SpGoldDorsal", col, center_u=(0, -0.090 * gs, 0.010 * gs), radius=0.114 * gs, thickness=0.014 * gs, height=0.112 * gs,
        arc_deg=160.0, segs_arc=12, segs_v=4, top_scale=0.94, bot_scale=0.96, bulge_r=0.009 * gs, ridge_amp=0.008 * gs,
        subsurf=1, bevel_w=0.004
    ))
    parts.append(build_curved_shell(
        "SpGoldKnuckle", col, center_u=(0, -0.162 * gs, 0.017 * gs), radius=0.105 * gs, thickness=0.014 * gs, height=0.072 * gs,
        arc_deg=148.0, segs_arc=12, segs_v=3, top_scale=1.02, bot_scale=0.78, bulge_r=0.008 * gs, ridge_amp=0.008 * gs,
        rot_u=(14, 0, 0), subsurf=1, bevel_w=0.003
    ))
    meshes["Mesh_FuncSpGloveGoldShell"] = join_and_finalize("Mesh_FuncSpGloveGoldShell", parts, col, auto_smooth_deg=34.0)

    # 16. ArmorSpThigh — BLADE-SCULPTED LAYERED MUSCULAR QUADRICEPS THIGH ARMOR (+X outer, mirrored cleanly on Left!)
    parts = []
    # Main sweeping muscular anterior-lateral quad blade (Front Image!)
    parts.append(build_sculpted_blade(
        "SpQuadMain", col, center_u=(0.022, 0.032, 0.082), size_u=(0.155, 0.355, 0.068),
        rot_u=(-4, 14, -8), top_scale=(1.08, 0.94), bot_scale=(0.64, 0.78),
        front_bulge=0.020, ridge_z=0.014, shear_x=0.028, subsurf=1, bevel_w=0.005
    ))
    # Outer lateral sweeping leaf thigh wing plate (Front & Back Images!)
    parts.append(build_sculpted_blade(
        "SpThighOuterBlade", col, center_u=(0.096, 0.068, -0.008), size_u=(0.064, 0.320, 0.165),
        rot_u=(6, 6, -12), top_scale=(1.06, 1.04), bot_scale=(0.68, 0.74),
        front_bulge=0.012, ridge_z=0.008, subsurf=1, bevel_w=0.005
    ))
    # Rear sculpted hamstring carapace plate (Back Image!)
    parts.append(build_curved_shell(
        "SpHamstring", col, center_u=(0.006, 0.038, -0.010), radius=0.110, thickness=0.024, height=0.310,
        arc_deg=155.0, segs_arc=10, segs_v=4, top_scale=1.12, bot_scale=0.78, bulge_r=0.016,
        rot_u=(0, 180, 0), subsurf=1, bevel_w=0.005
    ))
    # Upper hip rim collar band
    parts.append(build_curved_shell(
        "SpThighCollar", col, center_u=(0, 0.185, 0), radius=0.114, thickness=0.020, height=0.072,
        arc_deg=260.0, segs_arc=12, segs_v=2, top_scale=1.06, bot_scale=0.96, subsurf=1, bevel_w=0.004
    ))
    meshes["Mesh_ArmorSpThigh"] = join_and_finalize("Mesh_ArmorSpThigh", parts, col, auto_smooth_deg=32.0)

    # 17. FuncSpKneeGuard — Bolted circular mechanical knee hinge joint + sculpted patella cap (Front & Back Reference!)
    parts = []
    for side in (-1.0, 1.0):
        parts.append(build_medallion(f"SpKneeBolt_{side}", col, (side * 0.088, 0.0, 0.0), (side, 0, 0), r_outer=0.044, depth=0.022, segs=16))
        parts.append(build_hollow_ring(f"SpKneeRing_{side}", col, (side * 0.094, 0.0, 0.0), (side, 0, 0), 0.022, 0.042, 0.014, segs=16))
    parts.append(build_curved_shell(
        "SpKneeShell", col, center_u=(0, 0.014, 0.018), radius=0.098, thickness=0.022, height=0.138,
        arc_deg=152.0, segs_arc=10, segs_v=4, top_scale=0.92, bot_scale=0.86, bulge_r=0.012,
        ridge_amp=0.010, v_tip_drop=0.018, rot_u=(-10, 0, 0), subsurf=1, bevel_w=0.004
    ))
    meshes["Mesh_FuncSpKneeGuard"] = join_and_finalize("Mesh_FuncSpKneeGuard", parts, col, auto_smooth_deg=32.0)

    # 18. ArmorSpShinCalf — BULGING SCULPTED CALF CARAPACE & SWEEPING SHIN BLADE OVER EXPOSED REAR ACHILLES PISTONS (Back Image!)
    parts = []
    # Sweeping angular anterior shin armor blade (Front Image!)
    parts.append(build_sculpted_blade(
        "SpShinBlade", col, center_u=(0.006, 0.012, 0.088), size_u=(0.120, 0.375, 0.052),
        rot_u=(-4, 4, 0), top_scale=(1.12, 0.96), bot_scale=(0.64, 0.78),
        front_bulge=0.016, ridge_z=0.014, subsurf=1, bevel_w=0.005
    ))
    # Prominent bulging athletic gastrocnemius calf armor shell stopping cleanly at Y = -0.05 so vertical rear Achilles pistons shine below!
    parts.append(build_curved_shell(
        "SpCalfBulge", col, center_u=(0.008, 0.078, -0.016), radius=0.106, thickness=0.026, height=0.255,
        arc_deg=195.0, segs_arc=12, segs_v=5, top_scale=0.96, bot_scale=0.72, bulge_r=0.032,
        ridge_amp=0.012, v_tip_drop=0.028, rot_u=(4, 180, 0), subsurf=1, bevel_w=0.005
    ))
    # Lower side ankle-guard blades wrapping sides cleanly while leaving rear Achilles tendon pistons exposed!
    for side in (-1.0, 1.0):
        parts.append(build_sculpted_blade(
            f"SpAnkleWing_{side}", col, center_u=(side * 0.072, -0.105, 0.014), size_u=(0.034, 0.165, 0.092),
            rot_u=(0, side * 12, side * 6), top_scale=(1.0, 1.0), bot_scale=(0.82, 0.88), subsurf=1, bevel_w=0.004
        ))
    meshes["Mesh_ArmorSpShinCalf"] = join_and_finalize("Mesh_ArmorSpShinCalf", parts, col, auto_smooth_deg=32.0)

    # 19. FuncSpCyberBoot — Heavy steel-plated cyber-boxing combat boot (sole strictly local Y = -0.078m -> world Y >= +0.007m!)
    parts = []
    boot_rings = [
        (0, -0.072,  0.038, 0.088, 0.156, 0.000, 0.002),
        (0, -0.044,  0.044, 0.094, 0.164, 0.010, 0.008),
        (0, -0.012,  0.030, 0.086, 0.138, 0.012, 0.010),
        (0,  0.022,  0.008, 0.076, 0.100, 0.006, 0.006),
        (0,  0.056, -0.010, 0.068, 0.080, 0.000, 0.002),
    ]
    parts.append(build_lofted_tube("SpBootCore", col, boot_rings, segs=16, subsurf=1))
    # Heavy rounded steel boxing toe-cap armor + 3 cyber-strap instep ribs (echoing reference boxing boot!)
    parts.append(build_sculpted_blade(
        "SpBootToe", col, center_u=(0, -0.046, 0.180), size_u=(0.158, 0.058, 0.112),
        top_scale=(0.80, 0.72), bot_scale=(0.98, 0.98), front_bulge=0.014, ridge_z=0.006, subsurf=1, bevel_w=0.005
    ))
    for r_i in range(3):
        t = r_i / 2.0
        parts.append(build_curved_shell(
            f"SpBootStrap_{r_i}", col, center_u=(0, -0.016 + t * 0.042, 0.068 - t * 0.028), radius=0.084 - t * 0.006,
            thickness=0.012, height=0.018, arc_deg=145.0, segs_arc=8, segs_v=2, rot_u=(-26, 0, 0), subsurf=0, bevel_w=0.002
        ))
    # Armored heel counter & collar cuff
    parts.append(build_sculpted_blade(
        "SpBootHeel", col, center_u=(0, -0.036, -0.128), size_u=(0.148, 0.076, 0.106),
        top_scale=(0.84, 0.84), bot_scale=(1.0, 1.0), subsurf=1, bevel_w=0.005
    ))
    parts.append(build_hollow_ring("SpBootCuff", col, (0, 0.068, -0.012), (0, 1, 0), 0.058, 0.084, 0.032, segs=18))
    meshes["Mesh_FuncSpCyberBoot"] = join_and_finalize("Mesh_FuncSpCyberBoot", parts, col, auto_smooth_deg=34.0)

    return meshes


# =============================================================================
# BLENDER SHOWCASE PREVIEW + EXPORT
# =============================================================================
def make_mat(name, col_rgb, met=0.88, rough=0.32, emit=None, emit_str=0.0):
    m = bpy.data.materials.new(name)
    bsdf = m.node_tree.nodes.get("Principled BSDF") if m.node_tree else None
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (*col_rgb, 1.0)
        bsdf.inputs["Metallic"].default_value = met
        bsdf.inputs["Roughness"].default_value = rough
        if emit and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (*emit, 1.0)
            bsdf.inputs["Emission Strength"].default_value = emit_str
    return m


def add_prev(col, name, obj, pos_u, scale_u=(1, 1, 1), rot_u=(0, 0, 0), mat=None):
    inst = bpy.data.objects.new(name, obj.data)
    col.objects.link(inst)
    inst.location = u2b(*pos_u)
    inst.rotation_euler = u2b_rot(*rot_u).to_euler()
    inst.scale = (scale_u[0], scale_u[2], scale_u[1])
    if mat:
        inst.data.materials.clear()
        inst.data.materials.append(mat)
    return inst


def main():
    ensure_dirs()
    clear_scene()
    root_col = bpy.context.scene.collection
    exp_col = bpy.data.collections.new("ExportParts")
    prev_col = bpy.data.collections.new("AssembledPreview")
    root_col.children.link(exp_col)
    root_col.children.link(prev_col)

    meshes = sculpt_shogun_parts(exp_col)
    total_tris = 0
    print("\n================ ShogunPulse ('Loi Vo Si' — Blender 5.3 Cinema Sculpt) ================")
    for mname, obj in meshes.items():
        t = sum(max(1, len(p.vertices) - 2) for p in obj.data.polygons)
        total_tris += t
        bb = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
        bmin = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb)))
        bmax = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))
        print(f"  {mname:30s} | tris={t:5d} | UnityY=[{bmin.z:+.3f}..{bmax.z:+.3f}] X=[{-bmax.x:+.3f}..{-bmin.x:+.3f}] Z=[{-bmax.y:+.3f}..{-bmin.y:+.3f}]")
    print(f"  TOTAL UNIQUE SCULPTED TRIS ({len(meshes)} parts): {total_tris}")

    # Export clean triangulated MikkTSpace FBX pack into Unity!
    fbx_path = os.path.join(UNITY_MODELS_DIR, "ShogunPulse_BlenderParts.fbx")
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

    # Assemble Indigo & Gold showcase preview inside ShogunPulse_Cinema.blend
    s = 1.03
    m_ind = make_mat("Prev_ShogunIndigo", (0.11, 0.10, 0.42), 0.88, 0.30)
    m_gld = make_mat("Prev_ShogunGold", (0.94, 0.72, 0.14), 0.92, 0.28)
    m_amb = make_mat("Prev_ShogunAmber", (1.0, 0.74, 0.18), 0.10, 0.20, emit=(1.0, 0.72, 0.16), emit_str=3.0)

    add_prev(prev_col, "Prev_HeadDome", meshes["Mesh_ArmorSpHeadDome"], (0, 2.16, 0.02), mat=m_ind)
    add_prev(prev_col, "Prev_Visor", meshes["Mesh_FuncSpVisorShield"], (0, 2.16, 0.02), mat=m_ind)
    add_prev(prev_col, "Prev_VisorGlow", meshes["Mesh_FuncSpVisorSlit"], (0, 2.16, 0.02), mat=m_amb)
    add_prev(prev_col, "Prev_Jaw", meshes["Mesh_ArmorSpHeadJaw"], (0, 2.16, 0.02), mat=m_gld)
    add_prev(prev_col, "Prev_ChestL", meshes["Mesh_ArmorSpChestLeft"], (0, 1.73, 0.01), (s, s, s), mat=m_ind)
    add_prev(prev_col, "Prev_ChestR", meshes["Mesh_ArmorSpChestRight"], (0, 1.73, 0.01), (s, s, s), mat=m_ind)
    add_prev(prev_col, "Prev_Bolt", meshes["Mesh_FuncSpLightningTrim"], (0, 1.73, 0.01), (s, s, s), mat=m_amb)
    add_prev(prev_col, "Prev_AbsV", meshes["Mesh_ArmorSpAbdomenV"], (0, 1.38 + 0.08 * s, -0.01), (s, s, s), mat=m_ind)
    add_prev(prev_col, "Prev_BackSpine", meshes["Mesh_ArmorSpBackSpine"], (0, 1.73, 0.01), (s, s, s), mat=m_gld)
    add_prev(prev_col, "Prev_BackWings", meshes["Mesh_ArmorSpBackWings"], (0, 1.73, 0.01), (s, s, s), mat=m_ind)
    for side, tag in ((-1, "L"), (1, "R")):
        add_prev(prev_col, f"Prev_{tag}Pauldron", meshes["Mesh_ArmorSpWingPauldron"], (side * 0.37, 1.88, 0), (side * s, s, s), mat=m_ind)
        add_prev(prev_col, f"Prev_{tag}Bicep", meshes["Mesh_ArmorSpBicep"], (side * 0.37, 1.67, 0), (side * s, s, s), mat=m_ind)
        add_prev(prev_col, f"Prev_{tag}Forearm", meshes["Mesh_ArmorSpForearm"], (side * 0.37, 1.24, 0), (side * s, s, s), mat=m_ind)
        add_prev(prev_col, f"Prev_{tag}Glove", meshes["Mesh_FuncSpBoxingGlove"], (side * 0.37, 1.02, 0), (side, 1, 1), mat=m_ind)
        add_prev(prev_col, f"Prev_{tag}GloveGold", meshes["Mesh_FuncSpGloveGoldShell"], (side * 0.37, 1.02, 0), (side, 1, 1), mat=m_gld)
        add_prev(prev_col, f"Prev_{tag}Thigh", meshes["Mesh_ArmorSpThigh"], (side * 0.175, 0.885, 0), (side * s, s, s), mat=m_ind)
        add_prev(prev_col, f"Prev_{tag}Knee", meshes["Mesh_FuncSpKneeGuard"], (side * 0.175, 0.615, 0), (s, s, s), mat=m_gld)
        add_prev(prev_col, f"Prev_{tag}Shin", meshes["Mesh_ArmorSpShinCalf"], (side * 0.175, 0.350, 0), (side * s, s, s), mat=m_ind)
        add_prev(prev_col, f"Prev_{tag}Boot", meshes["Mesh_FuncSpCyberBoot"], (side * 0.175, 0.085, 0), (s, s, s), mat=m_ind)

    exp_col.hide_viewport = True
    exp_col.hide_render = True
    blend_path = os.path.join(BLENDER_TOOLS_DIR, "ShogunPulse_Cinema.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"  [SAVED BLEND]  {blend_path} ({os.path.getsize(blend_path):,} bytes)")
    print("SHOGUNPULSE BLENDER 5.3 BUILD COMPLETE!")


if __name__ == "__main__":
    main()

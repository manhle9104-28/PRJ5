r"""
STEELBOND Wave 14 — AAA Concept Hero Sculptor (Blender 5.3 -> 3 Unity FBX Packs + .blend Files)
Sculpts ALL 3 playable STEELBOND fighters directly from the 3 user concept renders with:
  - Thick muscular heroic silhouettes (zero skinny stick-waists or thin pipe-limbs!)
  - Multi-layer 4-material separation (Glossy Automotive Clearcoat Main Armor + Matte-Satin
    Brushed Metallic Trim Overlays + Recessed Dark Perforated Vent Grilles + Micro-LED Slits)
  - Exact 29-joint collinear -Y IK rig compatibility & strict foot grounding (sole >= +0.008m)
  - GPU-friendly hero polycount (~18k-24k unique tris per FBX -> ~45k-62k total tris in Unity!)

Outputs:
  1. Assets/Steelbond/Models/ShogunPulse_BlenderParts.fbx  (+ BlenderTools/ShogunPulse_Cinema.blend)
     Concept 1: Royal Violet-Purple & Matte Champagne-Silver Samurai Boxer
       - Peaked-brow kabuto helmet + silver jaw mask
       - 3-tier overlapping Samurai sode shoulder plates + champagne-silver rim trim
       - Broad muscular purple/silver chest + interlocking purple abs + pelvis armor
       - Iconic 3-tier cascading Samurai hip/thigh tasset skirt + muscular calves & cyber boots
  2. Assets/Steelbond/Models/ObsidianRex_BlenderParts.fbx  (+ BlenderTools/ObsidianRex_Cinema.blend)
     Concept 2: Blood-Crimson & Burnished Bronze-Gold Heavyweight Juggernaut
       - Low-set fierce crimson dome helmet recessed inside curved bronze-rimmed neck roll-cage cowl
       - Colossal wide domed crimson pauldrons w/ dark perforated vents & stepped bronze/lamellar rim
       - Barrel crimson chest + ICONIC recessed vertical-slat bronze lower-chest radiator grille + heavy belt
       - Colossal bulbous crimson boxing gloves w/ thick double bronze wrist collars
       - Massive juggernaut thighs + blocky-beveled crimson shins w/ large perforated front grille + stomper boots
  3. Assets/Steelbond/Models/IroncladMkIV_BlenderParts.fbx (+ BlenderTools/IroncladMkIV_Cinema.blend)
     Concept 3: British Racing Emerald & Champagne-Gold Agile Ranger-Boxer
       - ICONIC wide-brimmed aerodynamic Ranger/Matador visor hat-helmet (strictly Y >= +0.068 above CockpitCam!)
       - Sleek angular champagne-gold full faceplate mask
       - Sweeping curved emerald-gold shoulder mantles
       - Sculpted V-chevron emerald chest w/ dual dark perforated honeycomb intake grilles + tight muscular waist
       - Athletic emerald-gold gloves, contoured thighs/shins w/ gold vent panels & boxing shoes

Run via:
  & 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe' --background --python c:\PRJ5\Steelbond\BlenderTools\build_wave14_concepts.py
"""

import os
import math
import bpy
import bmesh
from mathutils import Vector, Matrix

PROJECT_ROOT = r"c:\PRJ5\Steelbond"
BLENDER_TOOLS_DIR = os.path.join(PROJECT_ROOT, "BlenderTools")
UNITY_MODELS_DIR = os.path.join(PROJECT_ROOT, "Assets", "Steelbond", "Models")


# =============================================================================
# COORDINATE & SCENE HELPERS (Verified Waves 6 & 12 Unity <-> Blender Mapping)
# =============================================================================
def u2b(ux: float, uy: float, uz: float) -> Vector:
    """Unity local (x=Right, y=Up, z=Forward) -> Blender (x=-ux, y=-uz, z=+uy)."""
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


def create_mesh_object(name: str, bm: bmesh.types.BMesh, col) -> bpy.types.Object:
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    col.objects.link(obj)
    return obj


# =============================================================================
# HARD-SURFACE HERO PRIMITIVES (Optimized for Automotive Clearcoat + 60+ FPS)
# =============================================================================
def build_curved_shell(
    name: str, col, center_u=(0, 0, 0), radius=0.10, thickness=0.020, height=0.20,
    arc_deg=160.0, segs_arc=8, segs_v=3, top_scale=1.0, bot_scale=1.0,
    bulge_r=0.012, ridge_amp=0.0, v_tip_drop=0.0, rot_u=(0, 0, 0),
    subsurf=1, bevel_w=0.0035, offset_dir=-1.0
):
    """Doubly-curved contoured armor plate with inward solidify and crisp automotive bevel."""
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
    if bevel_w > 0.0004:
        b = obj.modifiers.new("Bev", 'BEVEL')
        b.width = bevel_w
        b.segments = 1
        b.limit_method = 'ANGLE'
        b.angle_limit = math.radians(34.0)
        b.use_clamp_overlap = True
    return obj


def build_domed_cap(
    name: str, col, center_u=(0, 0, 0), rx=0.22, ry=0.14, rz=0.19,
    lat_start_deg=-15.0, lat_end_deg=86.0, lon_start_deg=-110.0, lon_end_deg=110.0,
    segs_lon=10, segs_lat=5, thickness=0.022, rot_u=(0, 0, 0), subsurf=1, bevel_w=0.004
):
    """Sculpted doubly-curved spherical/ellipsoidal armored shell (juggernaut pauldron / kabuto dome / mantle)."""
    bm = bmesh.new()
    grid = []
    for j in range(segs_lat + 1):
        lat = math.radians(lat_start_deg + (lat_end_deg - lat_start_deg) * (j / segs_lat))
        clat, slat = math.cos(lat), math.sin(lat)
        row = []
        for i in range(segs_lon + 1):
            lon = math.radians(lon_start_deg + (lon_end_deg - lon_start_deg) * (i / segs_lon))
            ux = math.cos(lon) * clat * rx
            uy = slat * ry
            uz = math.sin(lon) * clat * rz
            row.append(bm.verts.new(u2b(ux, uy, uz)))
        grid.append(row)

    for j in range(segs_lat):
        for i in range(segs_lon):
            bm.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))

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


def build_sculpted_slab(
    name: str, col, center_u=(0, 0, 0), size_u=(0.14, 0.14, 0.05), rot_u=(0, 0, 0),
    top_scale=(1.0, 1.0), bot_scale=(0.80, 0.88), front_bulge=0.014, ridge_z=0.008,
    shear_x=0.0, subsurf=1, bevel_w=0.004
):
    """Chamfered anatomical hard-surface armor block/blade."""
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
            e[cl] = 0.82
    bm_c.to_mesh(obj.data)
    bm_c.free()

    if subsurf > 0:
        m = obj.modifiers.new("Sub", 'SUBSURF')
        m.levels = subsurf
        m.render_levels = subsurf
    if bevel_w > 0.0004:
        b = obj.modifiers.new("Bev", 'BEVEL')
        b.width = bevel_w
        b.segments = 1
        b.limit_method = 'ANGLE'
        b.angle_limit = math.radians(36.0)
        b.use_clamp_overlap = True
    return obj


def build_v_chevron(
    name: str, col, center_u=(0, 0, 0), width=0.22, height=0.075, v_drop=0.055,
    thickness=0.024, bend_z=0.032, rot_u=(0, 0, 0), subsurf=1, bevel_w=0.0035
):
    """Downward-pointing muscular V-chevron armor plate / trim border."""
    bm = bmesh.new()
    hw = width * 0.5
    hh = height * 0.5
    xs = [-1.0, -0.5, 0.0, 0.5, 1.0]
    ys = [-1.0, 0.0, 1.0]
    grid = []
    for y_n in ys:
        row = []
        for x_n in xs:
            ax = abs(x_n)
            ux = x_n * hw
            uy = y_n * hh - (1.0 - ax) * v_drop
            uz = -(ax * ax) * bend_z + (1.0 - ax) * 0.012 + (1.0 - abs(y_n)) * 0.005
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


def build_lofted_tube(name: str, col, rings_u, segs=14, subsurf=1):
    """Smooth contoured anatomical loft (helmets, muscular limbs, boxing gloves, calves, boots)."""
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


def build_hollow_ring(name: str, col, center_u, axis_u, r_in, r_out, depth, segs=16, bevel_w=0.0025):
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
    obj = create_mesh_object(name, bm, col)
    if bevel_w > 0.0004:
        b = obj.modifiers.new("Bev", 'BEVEL')
        b.width = bevel_w
        b.segments = 1
        b.limit_method = 'ANGLE'
        b.angle_limit = math.radians(38.0)
        b.use_clamp_overlap = True
    return obj


def build_box(name: str, col, center_u=(0, 0, 0), size_u=(0.10, 0.10, 0.03), rot_u=(0, 0, 0), bevel_w=0.0025):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    sx, sy, sz = size_u
    # Blender axes: X=-Ux, Y=-Uz, Z=+Uy
    bmesh.ops.scale(bm, vec=(sx, sz, sy), verts=bm.verts)
    bmesh.ops.transform(bm, matrix=Matrix.Translation(u2b(*center_u)) @ u2b_rot(*rot_u), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = create_mesh_object(name, bm, col)
    if bevel_w > 0.0003:
        b = obj.modifiers.new("Bev", 'BEVEL')
        b.width = bevel_w
        b.segments = 1
        b.limit_method = 'ANGLE'
        b.angle_limit = math.radians(36.0)
        b.use_clamp_overlap = True
    return obj


def build_medallion(name: str, col, center_u, normal_u, r_outer=0.030, depth=0.015, segs=12):
    p0 = u2b(*center_u)
    n = u2b(*normal_u).normalized()
    q = Vector((0, 0, 1)).rotation_difference(n)
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r_outer, radius2=r_outer * 0.88, depth=depth)
    bmesh.ops.transform(bm, matrix=Matrix.Translation(p0) @ q.to_matrix().to_4x4(), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = create_mesh_object(name, bm, col)
    bev = obj.modifiers.new("Bev", 'BEVEL')
    bev.width = min(0.0028, r_outer * 0.12)
    bev.segments = 1
    bev.limit_method = 'ANGLE'
    bev.angle_limit = math.radians(36.0)
    return obj


def build_wide_hat_brim(
    name: str, col, center_y=0.088, r_in_x=0.095, r_in_z=0.105,
    r_out_x=0.255, r_out_z=0.185, wing_lift=0.036, front_dip=-0.014,
    thickness=0.014, segs=24, bevel_w=0.0025
):
    """Concept 3 iconic sweeping wide-brimmed aerodynamic Ranger/Matador visor hat brim!"""
    bm = bmesh.new()
    inner_r, mid_r, outer_r = [], [], []
    for i in range(segs):
        ang = (i / segs) * math.tau
        sa = math.sin(ang)  # +1/-1 on X sides
        ca = math.cos(ang)  # +1 front (+Z), -1 back (-Z)
        side_w = abs(sa) ** 1.4
        front_w = max(0.0, ca) ** 1.4
        back_w = max(0.0, -ca) ** 1.3

        # Inner crown seating ring
        ix, iz = sa * r_in_x, ca * r_in_z
        iy = center_y

        # Mid brim ring
        mx = sa * (r_in_x + (r_out_x - r_in_x) * 0.55)
        mz = ca * (r_in_z + (r_out_z - r_in_z) * 0.58)
        my = center_y + wing_lift * 0.35 * side_w + front_dip * 0.55 * front_w - 0.008 * back_w

        # Outer dramatic upturned Ranger brim edge!
        # Slightly pinched forward point + broad swooping wings
        ox = sa * r_out_x * (1.0 + 0.06 * side_w)
        oz = ca * r_out_z * (1.08 if ca > 0 else 0.92)
        oy = center_y + wing_lift * side_w + front_dip * front_w - 0.012 * back_w

        inner_r.append(bm.verts.new(u2b(ix, iy, iz)))
        mid_r.append(bm.verts.new(u2b(mx, my, mz)))
        outer_r.append(bm.verts.new(u2b(ox, oy, oz)))

    for i in range(segs):
        ni = (i + 1) % segs
        bm.faces.new((inner_r[i], mid_r[i], mid_r[ni], inner_r[ni]))
        bm.faces.new((mid_r[i], outer_r[i], outer_r[ni], mid_r[ni]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = create_mesh_object(name, bm, col)
    sol = obj.modifiers.new("Sol", 'SOLIDIFY')
    sol.thickness = thickness
    sol.offset = 0.0
    sol.use_even_offset = True
    if bevel_w > 0.0003:
        b = obj.modifiers.new("Bev", 'BEVEL')
        b.width = bevel_w
        b.segments = 1
        b.limit_method = 'ANGLE'
        b.angle_limit = math.radians(32.0)
        b.use_clamp_overlap = True
    return obj


def build_hat_brim_trim_ring(
    name: str, col, center_y=0.088, r_out_x=0.258, r_out_z=0.188,
    band_w=0.020, wing_lift=0.036, front_dip=-0.014, thickness=0.018, segs=24
):
    """Sweeping champagne-gold beveled outer rim border wrapping Concept 3's wide Ranger hat brim."""
    bm = bmesh.new()
    inner_r, outer_r = [], []
    for i in range(segs):
        ang = (i / segs) * math.tau
        sa, ca = math.sin(ang), math.cos(ang)
        side_w = abs(sa) ** 1.4
        front_w = max(0.0, ca) ** 1.4
        back_w = max(0.0, -ca) ** 1.3

        ox = sa * r_out_x * (1.0 + 0.06 * side_w)
        oz = ca * r_out_z * (1.08 if ca > 0 else 0.92)
        oy = center_y + wing_lift * side_w + front_dip * front_w - 0.012 * back_w

        ix = sa * (r_out_x - band_w) * (1.0 + 0.05 * side_w)
        iz = ca * (r_out_z - band_w * 0.85) * (1.07 if ca > 0 else 0.92)
        iy = center_y + wing_lift * 0.85 * side_w + front_dip * 0.85 * front_w - 0.010 * back_w

        inner_r.append(bm.verts.new(u2b(ix, iy, iz)))
        outer_r.append(bm.verts.new(u2b(ox, oy, oz)))

    for i in range(segs):
        ni = (i + 1) % segs
        bm.faces.new((inner_r[i], outer_r[i], outer_r[ni], inner_r[ni]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = create_mesh_object(name, bm, col)
    sol = obj.modifiers.new("Sol", 'SOLIDIFY')
    sol.thickness = thickness
    sol.offset = 0.0
    sol.use_even_offset = True
    b = obj.modifiers.new("Bev", 'BEVEL')
    b.width = 0.0022
    b.segments = 1
    b.limit_method = 'ANGLE'
    b.angle_limit = math.radians(32.0)
    b.use_clamp_overlap = True
    return obj


def join_and_finalize(part_name: str, parts: list, col, auto_smooth_deg=34.0, uv_scale=2.2, planar_deg=6.0):
    """Apply modifiers, dissolve coplanar faces, shade smooth + WeightedNormal + Triangulate + Metric UVs."""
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
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.00025)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(main.data)
    bm.free()

    set_active(main)
    if planar_deg > 0.5:
        dec = main.modifiers.new("PlanarOpt", 'DECIMATE')
        dec.decimate_type = 'DISSOLVE'
        dec.angle_limit = math.radians(planar_deg)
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


def export_fbx_and_blend(export_col, fbx_name: str, blend_name: str):
    fbx_path = os.path.join(UNITY_MODELS_DIR, fbx_name)
    blend_path = os.path.join(BLENDER_TOOLS_DIR, blend_name)

    bpy.ops.object.select_all(action='DESELECT')
    total_tris = 0
    for obj in export_col.objects:
        if obj.type == 'MESH':
            obj.select_set(True)
            total_tris += len(obj.data.polygons)

    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        use_space_transform=True,
        bake_space_transform=True,
        axis_forward='-Z',
        axis_up='Y',
        object_types={'MESH'},
        use_mesh_modifiers=True,
        mesh_smooth_type='FACE',
        use_tspace=True,
        bake_anim=False,
    )
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"[Wave14] Exported {fbx_name}: {len(export_col.objects)} meshes, {total_tris} unique tris -> {fbx_path}")
    return total_tris


# =============================================================================
# 1. SHOGUN PULSE (CONCEPT 1 — ROYAL PURPLE & CHAMPAGNE-SILVER SAMURAI BOXER)
# =============================================================================
def build_shogun_pulse_pack():
    clear_scene()
    col = bpy.data.collections.new("ExportParts")
    bpy.context.scene.collection.children.link(col)

    # --- 1. HEAD: KABUTO PEAKED-BROW HELMET + CHAMPAGNE JAW MASK + ICE-CYAN EYES ---
    # ArmorSpHeadDome (Glossy Royal Purple)
    p = [
        build_lofted_tube("Dome", col, [
            (0.0,  0.030, -0.008, 0.106, 0.118, 0.000, 0.008),
            (0.0,  0.075, -0.004, 0.104, 0.116, 0.004, 0.012),
            (0.0,  0.122, -0.004, 0.088, 0.098, 0.003, 0.015),
            (0.0,  0.156, -0.006, 0.056, 0.064, 0.000, 0.012),
            (0.0,  0.172, -0.008, 0.020, 0.024, 0.000, 0.005),
        ], segs=14, subsurf=1),
        # Signature forward-swept Samurai kabuto peaked brow brim! (Strictly Y >= +0.062 above CockpitCam!)
        build_curved_shell("PeakedBrim", col, center_u=(0.0, 0.078, 0.010), radius=0.146, thickness=0.018, height=0.036,
                           arc_deg=205.0, segs_arc=10, segs_v=2, top_scale=0.80, bot_scale=1.12,
                           bulge_r=0.008, ridge_amp=0.022, v_tip_drop=0.012, rot_u=(20.0, 0.0, 0.0), subsurf=1),
        # Bold sagittal kabuto ridge crest
        build_sculpted_slab("CrestFin", col, center_u=(0.0, 0.142, 0.016), size_u=(0.028, 0.076, 0.175),
                            rot_u=(-10.0, 0, 0), top_scale=(0.60, 0.72), bot_scale=(1.10, 1.05), front_bulge=0.008, subsurf=0),
        # Flared samurai neck-guard shikoro plates at rear
        build_curved_shell("RearShikoro", col, center_u=(0.0, 0.005, -0.025), radius=0.118, thickness=0.016, height=0.088,
                           arc_deg=155.0, segs_arc=8, segs_v=2, top_scale=0.88, bot_scale=1.10,
                           rot_u=(12.0, 180.0, 0.0), subsurf=1),
    ]
    join_and_finalize("Mesh_ArmorSpHeadDome", p, col)

    # FuncSpVisorShield (Dark inner visor bezel)
    join_and_finalize("Mesh_FuncSpVisorShield", [
        build_curved_shell("VisorBg", col, center_u=(0.0, 0.036, 0.014), radius=0.098, thickness=0.014, height=0.044,
                           arc_deg=128.0, segs_arc=8, segs_v=2, rot_u=(4.0, 0, 0), subsurf=0)
    ], col)

    # FuncSpVisorSlit (Crisp narrow angled ice-cyan twin samurai eye slits!)
    join_and_finalize("Mesh_FuncSpVisorSlit", [
        build_box("EyeL", col, center_u=(-0.034, 0.038, 0.112), size_u=(0.044, 0.012, 0.012), rot_u=(0, -18.0, -8.0), bevel_w=0.002),
        build_box("EyeR", col, center_u=( 0.034, 0.038, 0.112), size_u=(0.044, 0.012, 0.012), rot_u=(0,  18.0,  8.0), bevel_w=0.002),
    ], col, planar_deg=0.0)

    # ArmorSpHeadJaw (Matte Champagne-Silver segmented samurai jaw & cheek faceplate!)
    join_and_finalize("Mesh_ArmorSpHeadJaw", [
        build_curved_shell("JawMask", col, center_u=(0.0, -0.028, 0.018), radius=0.102, thickness=0.018, height=0.072,
                           arc_deg=150.0, segs_arc=8, segs_v=2, top_scale=1.04, bot_scale=0.78,
                           bulge_r=0.008, ridge_amp=0.010, v_tip_drop=0.018, rot_u=(-8.0, 0, 0), subsurf=1),
        build_sculpted_slab("ChinBlock", col, center_u=(0.0, -0.058, 0.095), size_u=(0.068, 0.046, 0.044),
                            rot_u=(-10.0, 0, 0), top_scale=(1.08, 1.0), bot_scale=(0.68, 0.80), front_bulge=0.008, subsurf=0),
        build_medallion("EarHubL", col, (-0.106, 0.028, -0.005), (-1, 0, 0), r_outer=0.026, depth=0.018),
        build_medallion("EarHubR", col, ( 0.106, 0.028, -0.005), ( 1, 0, 0), r_outer=0.026, depth=0.018),
    ], col)

    # --- 2. TORSO: +8% V-TAPER HEROIC PURPLE CHEST + HIGH TRAPEZIUS SAMURAI COLLAR + DETAILED LOWER BACK ---
    # ArmorSpChestLeft / Right (Broad +8% V-taper curved glossy purple chest + tucked trapezius neck collar!)
    for side_tag, sx in (("Left", -1.0), ("Right", 1.0)):
        parts = [
            build_curved_shell(f"PecMain_{side_tag}", col, center_u=(sx * 0.076, 0.060, 0.036), radius=0.184, thickness=0.028,
                               height=0.232, arc_deg=108.0, segs_arc=6, segs_v=3, top_scale=1.14, bot_scale=0.90,
                               bulge_r=0.018, ridge_amp=0.010, rot_u=(-6.0, sx * 15.0, sx * -3.0), subsurf=1),
            # Solid central sternum keel half so Left + Right meet flush with ZERO exposed reactor hole!
            build_sculpted_slab(f"SternumHalf_{side_tag}", col, center_u=(sx * 0.046, 0.058, 0.184), size_u=(0.110, 0.218, 0.064),
                                rot_u=(-6.0, sx * 10.0, 0.0), top_scale=(1.10, 1.0), bot_scale=(0.86, 0.92), front_bulge=0.014, subsurf=1),
            # Raised armored Samurai trapezius collar shroud nesting the neck muscularly into the shoulders!
            build_sculpted_slab(f"Collar_{side_tag}", col, center_u=(sx * 0.132, 0.205, 0.042), size_u=(0.172, 0.105, 0.145),
                                rot_u=(10.0, sx * 16.0, sx * -18.0), top_scale=(0.86, 0.84), bot_scale=(1.14, 1.08), front_bulge=0.012, subsurf=0),
            # Broad side ribcage wrap closing the side torso solidly!
            build_curved_shell(f"RibWrap_{side_tag}", col, center_u=(sx * 0.168, -0.048, 0.008), radius=0.134, thickness=0.024,
                               height=0.195, arc_deg=118.0, segs_arc=6, segs_v=2, top_scale=1.12, bot_scale=0.90,
                               rot_u=(0.0, sx * 76.0, 0.0), subsurf=1),
        ]
        join_and_finalize(f"Mesh_ArmorSpChest{side_tag}", parts, col)

    # ArmorSpChestTrim (Matte Champagne-Silver flush curved lower-pec V-border + raised Samurai gorget neck collar!)
    join_and_finalize("Mesh_ArmorSpChestTrim", [
        build_v_chevron("PecSilverChevron", col, center_u=(0.0, -0.048, 0.214), width=0.422, height=0.044, v_drop=0.044,
                        thickness=0.022, bend_z=0.072, rot_u=(8.0, 0, 0), subsurf=1),
        # High protective Samurai gorget arch hugging around the back & sides of the neck!
        build_curved_shell("CollarGorget", col, center_u=(0.0, 0.242, 0.002), radius=0.128, thickness=0.024, height=0.088,
                           arc_deg=235.0, segs_arc=10, segs_v=2, top_scale=0.86, bot_scale=1.12, rot_u=(-8.0, 180.0, 0.0), subsurf=1),
        build_curved_shell("CollarFrontTrim", col, center_u=(0.0, 0.205, 0.042), radius=0.136, thickness=0.020, height=0.044,
                           arc_deg=180.0, segs_arc=8, segs_v=2, top_scale=0.90, bot_scale=1.08, rot_u=(16.0, 0, 0), subsurf=1),
    ], col)

    # ArmorSpChestVents (Flush dark recessed perforated vent strips seated cleanly along the upper chest!)
    join_and_finalize("Mesh_ArmorSpChestVents", [
        build_box("ChestVentL", col, center_u=(-0.114, 0.032, 0.220), size_u=(0.112, 0.034, 0.014), rot_u=(-6.0, -18.0, -8.0), bevel_w=0.002),
        build_box("ChestVentR", col, center_u=( 0.114, 0.032, 0.220), size_u=(0.112, 0.034, 0.014), rot_u=(-6.0,  18.0,  8.0), bevel_w=0.002),
    ], col, uv_scale=1.8, planar_deg=0.0)

    # FuncSpLightningTrim (Subtle slim center chest accent line — NO giant blurry glow blob!)
    join_and_finalize("Mesh_FuncSpLightningTrim", [
        build_box("TinyAccentL", col, center_u=(-0.095, -0.078, 0.194), size_u=(0.065, 0.009, 0.010), rot_u=(10.0, -20.0, -14.0), bevel_w=0.001),
        build_box("TinyAccentR", col, center_u=( 0.095, -0.078, 0.194), size_u=(0.065, 0.009, 0.010), rot_u=(10.0,  20.0,  14.0), bevel_w=0.001),
    ], col, planar_deg=0.0)

    # ArmorSpAbdomenV (THICK 4-tier muscular purple abs + detailed sculpted lower-back Samurai hip cowls & wider pelvis!)
    ab_parts = [
        build_v_chevron("AbTier1", col, center_u=(0.0,  0.115, 0.150), width=0.310, height=0.072, v_drop=0.034, thickness=0.030, bend_z=0.044, subsurf=1),
        build_v_chevron("AbTier2", col, center_u=(0.0,  0.042, 0.146), width=0.285, height=0.070, v_drop=0.032, thickness=0.030, bend_z=0.042, subsurf=1),
        build_v_chevron("AbTier3", col, center_u=(0.0, -0.030, 0.142), width=0.268, height=0.070, v_drop=0.030, thickness=0.030, bend_z=0.040, subsurf=1),
        build_v_chevron("AbTier4", col, center_u=(0.0, -0.100, 0.140), width=0.292, height=0.070, v_drop=0.028, thickness=0.034, bend_z=0.044, subsurf=1),
        # Thick armored side obliques & hip belt closing waist -> hip transition completely!
        build_curved_shell("ObliqueL", col, center_u=(-0.132, 0.005, -0.005), radius=0.114, thickness=0.028, height=0.285,
                           arc_deg=148.0, segs_arc=6, segs_v=3, top_scale=1.08, bot_scale=1.04, rot_u=(0, -90.0, 0), subsurf=1),
        build_curved_shell("ObliqueR", col, center_u=( 0.132, 0.005, -0.005), radius=0.114, thickness=0.028, height=0.285,
                           arc_deg=148.0, segs_arc=6, segs_v=3, top_scale=1.08, bot_scale=1.04, rot_u=(0,  90.0, 0), subsurf=1),
        # Sculpted armored Samurai pelvis, groin codpiece & lateral hip cowls closing the hip socket gap!
        build_sculpted_slab("PelvisCodpiece", col, center_u=(0.0, -0.215, 0.092), size_u=(0.220, 0.225, 0.165),
                            rot_u=(-8.0, 0, 0), top_scale=(1.24, 1.06), bot_scale=(0.64, 0.86), front_bulge=0.024, ridge_z=0.014, subsurf=1),
        build_sculpted_slab("HipCowlL", col, center_u=(-0.155, -0.185, 0.010), size_u=(0.095, 0.155, 0.195),
                            rot_u=(0, 0, 12.0), top_scale=(0.95, 0.92), bot_scale=(1.12, 1.06), front_bulge=0.010, subsurf=1),
        build_sculpted_slab("HipCowlR", col, center_u=( 0.155, -0.185, 0.010), size_u=(0.095, 0.155, 0.195),
                            rot_u=(0, 0, -12.0), top_scale=(0.95, 0.92), bot_scale=(1.12, 1.06), front_bulge=0.010, subsurf=1),
        # Sculpted faceted dual-plate Samurai rear pelvic armor (replaces smooth plain back block from Iter 1!)
        build_sculpted_slab("RearHipArmorL", col, center_u=(-0.092, -0.188, -0.138), size_u=(0.155, 0.185, 0.068),
                            rot_u=(8.0, -162.0, 8.0), top_scale=(0.92, 0.90), bot_scale=(1.08, 1.06), front_bulge=0.016, ridge_z=0.010, subsurf=1),
        build_sculpted_slab("RearHipArmorR", col, center_u=( 0.092, -0.188, -0.138), size_u=(0.155, 0.185, 0.068),
                            rot_u=(8.0,  162.0, -8.0), top_scale=(0.92, 0.90), bot_scale=(1.08, 1.06), front_bulge=0.016, ridge_z=0.010, subsurf=1),
        build_v_chevron("RearLumbarChevron1", col, center_u=(0.0, -0.112, -0.154), width=0.220, height=0.058, v_drop=0.032,
                        thickness=0.024, bend_z=0.030, rot_u=(6.0, 180.0, 0.0), subsurf=1),
        build_v_chevron("RearLumbarChevron2", col, center_u=(0.0, -0.185, -0.162), width=0.195, height=0.058, v_drop=0.036,
                        thickness=0.024, bend_z=0.026, rot_u=(8.0, 180.0, 0.0), subsurf=0),
    ]
    join_and_finalize("Mesh_ArmorSpAbdomenV", ab_parts, col, planar_deg=8.5)

    # ArmorSpBackSpine (Champagne-Silver 7-tier cascading samurai dorsal spine extending all the way down the lower back!)
    spine_parts = []
    for i in range(7):
        t = i / 6.0
        spine_parts.append(build_v_chevron(
            f"BackVert_{i}", col,
            center_u=(0.0, 0.165 - t * 0.455, -0.176 + t * 0.018),
            width=0.172 - t * 0.048, height=0.052, v_drop=0.034, thickness=0.024, bend_z=0.024,
            rot_u=(6.0, 180.0, 0.0), subsurf=0))
    # Rear lower-back champagne-silver hip buckle accent!
    spine_parts.append(build_box("RearPelvisTrimL", col, center_u=(-0.105, -0.355, -0.172), size_u=(0.072, 0.024, 0.022), rot_u=(6.0, 165.0, 12.0), bevel_w=0.002))
    spine_parts.append(build_box("RearPelvisTrimR", col, center_u=( 0.105, -0.355, -0.172), size_u=(0.072, 0.024, 0.022), rot_u=(6.0, -165.0, -12.0), bevel_w=0.002))
    join_and_finalize("Mesh_ArmorSpBackSpine", spine_parts, col, planar_deg=8.5)

    # ArmorSpBackWings (Sculpted broad glossy purple dorsal shoulder blades)
    join_and_finalize("Mesh_ArmorSpBackWings", [
        build_curved_shell("BackWingL", col, center_u=(-0.105, 0.045, -0.055), radius=0.155, thickness=0.026, height=0.270,
                           arc_deg=88.0, segs_arc=6, segs_v=3, top_scale=1.12, bot_scale=0.82,
                           bulge_r=0.016, rot_u=(8.0, -148.0, 6.0), subsurf=1),
        build_curved_shell("BackWingR", col, center_u=( 0.105, 0.045, -0.055), radius=0.155, thickness=0.026, height=0.270,
                           arc_deg=88.0, segs_arc=6, segs_v=3, top_scale=1.12, bot_scale=0.82,
                           bulge_r=0.016, rot_u=(8.0,  148.0, -6.0), subsurf=1),
    ], col)

    # --- 3. SHOULDERS: SIGNATURE 3-TIER OVERLAPPING SAMURAI SODE PAULDRONS (RIGHT +X CANONICAL) ---
    # ArmorSpWingPauldron (3 wide sweeping curved glossy purple sode tiers hugging snugly with flush silver rims!)
    sode_specs = [
        # (cx, cy, r, h, arc, rot_z, top_s, bot_s)
        (0.018,  0.078, 0.164, 0.108, 174.0, -22.0, 0.80, 1.10),
        (0.052,  0.002, 0.176, 0.100, 166.0, -16.0, 0.94, 1.10),
        (0.076, -0.072, 0.186, 0.092, 156.0, -10.0, 0.96, 1.08),
    ]
    sode_main = []
    sode_trim = []
    sode_vents = []
    for idx, (cx, cy, rad, h, arc, rz, ts, bs) in enumerate(sode_specs):
        sode_main.append(build_curved_shell(
            f"SodePlate_{idx}", col, center_u=(cx, cy, 0.0), radius=rad, thickness=0.024, height=h,
            arc_deg=arc, segs_arc=6, segs_v=2, top_scale=ts, bot_scale=bs,
            bulge_r=0.012, ridge_amp=0.006, rot_u=(0.0, 90.0, rz), subsurf=1))
        # Exact matching flush champagne-silver lower outer rim strip on EVERY sode tier!
        sode_trim.append(build_curved_shell(
            f"SodeTrim_{idx}", col, center_u=(cx + 0.006, cy - h * 0.42, 0.0), radius=rad * bs + 0.003, thickness=0.024,
            height=0.026, arc_deg=arc + 2.0, segs_arc=6, segs_v=1, top_scale=0.98, bot_scale=1.02,
            bulge_r=0.003, rot_u=(0.0, 90.0, rz), subsurf=1))
        if idx > 0:
            sode_vents.append(build_box(
                f"SodeVent_{idx}", col, center_u=(cx + rad * 0.96, cy + 0.006, 0.055),
                size_u=(0.014, 0.032, 0.068), rot_u=(0.0, 22.0, rz), bevel_w=0.002))
    # Solid inner deltoid dome bridging cleanly into shoulder socket
    sode_main.append(build_domed_cap("SodeCap", col, center_u=(0.008, 0.068, 0.0), rx=0.142, ry=0.105, rz=0.152,
                                     lat_start_deg=8.0, lat_end_deg=86.0, lon_start_deg=-130.0, lon_end_deg=130.0,
                                     segs_lon=8, segs_lat=4, thickness=0.022, subsurf=1))
    join_and_finalize("Mesh_ArmorSpWingPauldron", sode_main, col)
    join_and_finalize("Mesh_ArmorSpPauldronTrim", sode_trim, col)
    join_and_finalize("Mesh_ArmorSpPauldronVents", sode_vents, col, uv_scale=1.8, planar_deg=0.0)

    # --- 4. ARMS & CHUNKY PURPLE-CHAMPAGNE BOXING GLOVES ---
    # ArmorSpBicep (Thick muscular purple bicep + outer deltoid sleeve)
    join_and_finalize("Mesh_ArmorSpBicep", [
        build_lofted_tube("BicepCore", col, [
            (0.0,  0.155, 0.0, 0.095, 0.098, 0.004, 0.006),
            (0.0,  0.045, 0.0, 0.112, 0.114, 0.008, 0.010),
            (0.0, -0.065, 0.0, 0.108, 0.106, 0.006, 0.008),
            (0.0, -0.155, 0.0, 0.088, 0.088, 0.002, 0.004),
        ], segs=12, subsurf=1),
        build_curved_shell("BicepShield", col, center_u=(0.025, 0.010, 0.0), radius=0.104, thickness=0.022, height=0.220,
                           arc_deg=155.0, segs_arc=6, segs_v=2, top_scale=1.06, bot_scale=0.92,
                           bulge_r=0.014, rot_u=(0, 90.0, 0), subsurf=1),
    ], col)

    # ArmorSpForearm (Chunky sculpted purple boxing gauntlet!)
    join_and_finalize("Mesh_ArmorSpForearm", [
        build_lofted_tube("ForearmBase", col, [
            (0.0,  0.185, 0.0, 0.098, 0.102, 0.004, 0.006),
            (0.0,  0.065, 0.0, 0.120, 0.124, 0.008, 0.010),
            (0.0, -0.085, 0.0, 0.116, 0.118, 0.006, 0.008),
            (0.0, -0.190, 0.0, 0.096, 0.098, 0.004, 0.006),
        ], segs=12, subsurf=1),
        build_curved_shell("GauntletOuter", col, center_u=(0.024, -0.010, 0.006), radius=0.110, thickness=0.024, height=0.330,
                           arc_deg=165.0, segs_arc=6, segs_v=2, top_scale=1.04, bot_scale=0.96,
                           bulge_r=0.014, ridge_amp=0.008, rot_u=(0, 90.0, 0), subsurf=1),
    ], col)

    # ArmorSpForearmTrim (Clean champagne-silver outer forearm cuffs & side spine — ZERO z-clipping!)
    join_and_finalize("Mesh_ArmorSpForearmTrim", [
        build_hollow_ring("ForeTrimTop", col, (0.008,  0.158, 0.004), (0, 1, 0), 0.094, 0.128, 0.044, segs=14, bevel_w=0.0025),
        build_hollow_ring("ForeTrimBot", col, (0.006, -0.165, 0.004), (0, 1, 0), 0.092, 0.124, 0.042, segs=14, bevel_w=0.0025),
        build_curved_shell("ForeTrimOuter", col, center_u=(0.028, -0.008, 0.004), radius=0.124, thickness=0.018, height=0.285,
                           arc_deg=68.0, segs_arc=5, segs_v=2, top_scale=1.02, bot_scale=0.94,
                           bulge_r=0.008, rot_u=(0, 112.0, 0), subsurf=1),
    ], col)

    # FuncSpBoxingGlove (Chunky glossy purple championship boxing glove!)
    join_and_finalize("Mesh_FuncSpBoxingGlove", [
        build_lofted_tube("GloveMain", col, [
            (0.0,  0.012, 0.006, 0.092, 0.095, 0.000, 0.000),
            (0.0, -0.055, 0.012, 0.120, 0.128, 0.008, 0.006),
            (0.0, -0.132, 0.018, 0.132, 0.142, 0.014, 0.008),
            (0.0, -0.205, 0.014, 0.116, 0.122, 0.008, 0.006),
            (0.0, -0.248, 0.006, 0.068, 0.072, 0.002, 0.002),
        ], segs=14, subsurf=1),
        build_lofted_tube("GloveThumb", col, [
            (-0.088, -0.065, 0.062, 0.044, 0.048, 0.0, 0.0),
            (-0.106, -0.122, 0.088, 0.052, 0.056, 0.0, 0.0),
            (-0.082, -0.175, 0.084, 0.042, 0.046, 0.0, 0.0),
        ], segs=10, subsurf=1),
    ], col)

    # FuncSpGloveGoldShell (Clean thick champagne-silver boxing wrist collar matching Concept 1 — ZERO stray bars!)
    join_and_finalize("Mesh_FuncSpGloveGoldShell", [
        build_hollow_ring("WristCollar", col, (0.0, -0.012, 0.008), (0, 1, 0), 0.080, 0.118, 0.056, segs=16, bevel_w=0.003),
    ], col)

    # --- 5. LEGS: FRONT-OUTER 3-TIER SAMURAI TASSET SKIRT + MUSCULAR CALVES + CYBER BOOTS ---
    # ArmorSpThigh (Thick muscular purple thigh + non-clipping front-outer 3-tier Samurai hip tassets!)
    thigh_main = [
        build_lofted_tube("ThighMuscle", col, [
            (0.0,  0.220, 0.000, 0.126, 0.132, 0.008, 0.010),
            (0.0,  0.075, 0.006, 0.134, 0.144, 0.014, 0.014),
            (0.0, -0.095, 0.004, 0.120, 0.128, 0.010, 0.010),
            (0.0, -0.225, 0.000, 0.098, 0.104, 0.004, 0.006),
        ], segs=12, subsurf=1),
    ]
    thigh_trim = [
        # Flush curved champagne-silver lower thigh knee-cuff bevel!
        build_curved_shell("ThighBotBevel", col, center_u=(0.0, -0.175, 0.010), radius=0.122, thickness=0.018, height=0.042,
                           arc_deg=170.0, segs_arc=6, segs_v=1, subsurf=1),
    ]
    # Iconic 3-tier cascading Samurai hip/thigh tasset skirt plates sweeping front-outer (48 deg) cleanly clear of hanging fists!
    tasset_specs = [
        (0.022, 0.195, 0.146, 0.095, 132.0, -14.0),
        (0.032, 0.116, 0.156, 0.090, 128.0, -11.0),
        (0.042, 0.038, 0.164, 0.086, 122.0,  -8.0),
    ]
    for idx, (cx, cy, rad, h, arc, rz) in enumerate(tasset_specs):
        thigh_main.append(build_curved_shell(
            f"TassetPlate_{idx}", col, center_u=(cx, cy, 0.018), radius=rad, thickness=0.020, height=h,
            arc_deg=arc, segs_arc=6, segs_v=2, top_scale=0.94, bot_scale=1.08,
            bulge_r=0.008, rot_u=(0, 52.0, rz), subsurf=1))
        thigh_trim.append(build_curved_shell(
            f"TassetTrim_{idx}", col, center_u=(cx + 0.005, cy - h * 0.42, 0.020), radius=rad * 1.08 + 0.003, thickness=0.020,
            height=0.024, arc_deg=arc + 2.0, segs_arc=6, segs_v=1, rot_u=(0, 52.0, rz), subsurf=1))
    join_and_finalize("Mesh_ArmorSpThigh", thigh_main, col)
    join_and_finalize("Mesh_ArmorSpThighTrim", thigh_trim, col)

    # FuncSpKneeGuard (Faceted matte champagne-silver samurai kneecap!)
    join_and_finalize("Mesh_FuncSpKneeGuard", [
        build_sculpted_slab("KneeCap", col, center_u=(0.0, 0.005, 0.108), size_u=(0.145, 0.168, 0.072),
                            rot_u=(-6.0, 0, 0), top_scale=(1.10, 0.92), bot_scale=(0.78, 0.88),
                            front_bulge=0.020, ridge_z=0.016, subsurf=1),
        build_medallion("KneeBoltL", col, (-0.095, 0.0, 0.005), (-1, 0, 0), r_outer=0.032, depth=0.022),
        build_medallion("KneeBoltR", col, ( 0.095, 0.0, 0.005), ( 1, 0, 0), r_outer=0.032, depth=0.022),
    ], col)

    # ArmorSpShinCalf (Bulging sculpted muscular purple calf & shin greave!)
    join_and_finalize("Mesh_ArmorSpShinCalf", [
        build_lofted_tube("ShinCalfMuscle", col, [
            (0.0,  0.220,  0.005, 0.108, 0.116, 0.010, 0.012),
            (0.0,  0.085, -0.014, 0.126, 0.142, 0.012, 0.018),
            (0.0, -0.065, -0.010, 0.112, 0.126, 0.010, 0.014),
            (0.0, -0.215,  0.002, 0.092, 0.098, 0.006, 0.008),
        ], segs=14, subsurf=1),
        build_curved_shell("ShinFrontShield", col, center_u=(0.0, 0.015, 0.030), radius=0.112, thickness=0.024, height=0.410,
                           arc_deg=135.0, segs_arc=6, segs_v=3, top_scale=1.08, bot_scale=0.88,
                           bulge_r=0.016, ridge_amp=0.018, v_tip_drop=0.016, subsurf=1),
    ], col)

    # ArmorSpShinTrim (Sweeping matte champagne-silver outer shin/calf border!)
    join_and_finalize("Mesh_ArmorSpShinTrim", [
        build_curved_shell("ShinTrimOuter", col, center_u=(0.032, 0.045, 0.010), radius=0.124, thickness=0.022, height=0.355,
                           arc_deg=86.0, segs_arc=6, segs_v=3, top_scale=1.10, bot_scale=0.84,
                           bulge_r=0.014, rot_u=(0, 68.0, 0), subsurf=1),
        build_medallion("AnkleHubOuter", col, (0.094, -0.210, 0.0), (1, 0, 0), r_outer=0.034, depth=0.022),
    ], col)

    # FuncSpCyberBoot (Glossy purple armored boxing boot — SOLE STRICTLY >= -0.072m!)
    join_and_finalize("Mesh_FuncSpCyberBoot", [
        build_sculpted_slab("BootUpper", col, center_u=(0.0, -0.024, 0.042), size_u=(0.158, 0.090, 0.295),
                            rot_u=(0, 0, 0), top_scale=(0.86, 0.88), bot_scale=(1.04, 1.02), front_bulge=0.012, subsurf=1),
        build_curved_shell("BootInstep", col, center_u=(0.0, 0.014, 0.068), radius=0.088, thickness=0.018, height=0.082,
                           arc_deg=150.0, segs_arc=6, segs_v=2, rot_u=(-42.0, 0, 0), subsurf=1),
    ], col)

    # FuncSpBootTrim (Champagne-silver armored toe cap & heel bumper — SOLE STRICTLY >= -0.072m!)
    join_and_finalize("Mesh_FuncSpBootTrim", [
        build_sculpted_slab("ToeCap", col, center_u=(0.0, -0.042, 0.168), size_u=(0.148, 0.056, 0.092),
                            rot_u=(6.0, 0, 0), top_scale=(0.82, 0.78), bot_scale=(1.04, 1.04), front_bulge=0.012, subsurf=1),
        build_sculpted_slab("HeelBumper", col, center_u=(0.0, -0.040, -0.094), size_u=(0.142, 0.060, 0.072),
                            top_scale=(0.90, 0.88), bot_scale=(1.04, 1.04), subsurf=0),
    ], col)

    return export_fbx_and_blend(col, "ShogunPulse_BlenderParts.fbx", "ShogunPulse_Cinema.blend")


# =============================================================================
# 2. OBSIDIAN REX (CONCEPT 2 — BLOOD-CRIMSON & BURNISHED BRONZE JUGGERNAUT)
# =============================================================================
def build_obsidian_rex_pack():
    clear_scene()
    col = bpy.data.collections.new("ExportParts")
    bpy.context.scene.collection.children.link(col)

    # --- 1. HEAD: COMPACT FIERCE CRIMSON DOME HELMET + BRONZE JAW MASK + AMBER EYES ---
    # ArmorOrCrimsonCrest (Glossy Blood-Crimson dome helmet + ribbed central mohawk ridge)
    join_and_finalize("Mesh_ArmorOrCrimsonCrest", [
        build_lofted_tube("OrHelmetDome", col, [
            (0.0,  0.018, -0.004, 0.112, 0.122, 0.004, 0.008),
            (0.0,  0.072, -0.002, 0.110, 0.118, 0.006, 0.012),
            (0.0,  0.124, -0.004, 0.090, 0.098, 0.004, 0.014),
            (0.0,  0.158, -0.008, 0.052, 0.058, 0.000, 0.008),
        ], segs=14, subsurf=1),
        # Aggressive scowling crimson brow shield overhanging the amber eyes
        build_curved_shell("OrBrowShield", col, center_u=(0.0, 0.066, 0.014), radius=0.116, thickness=0.020, height=0.044,
                           arc_deg=155.0, segs_arc=8, segs_v=2, v_tip_drop=0.016, rot_u=(10.0, 0, 0), subsurf=1),
        # Central mechanical crest mohawk bar
        build_sculpted_slab("OrMohawk", col, center_u=(0.0, 0.138, 0.000), size_u=(0.044, 0.064, 0.185),
                            rot_u=(-6.0, 0, 0), top_scale=(0.76, 0.82), bot_scale=(1.05, 1.05), subsurf=0),
    ], col)

    # ArmorOrFaceMask (Heavy Burnished-Bronze jaw/cheek guard + ear hubs!)
    join_and_finalize("Mesh_ArmorOrFaceMask", [
        build_curved_shell("OrJawGuard", col, center_u=(0.0, -0.032, 0.018), radius=0.106, thickness=0.020, height=0.076,
                           arc_deg=156.0, segs_arc=8, segs_v=2, top_scale=1.06, bot_scale=0.80,
                           v_tip_drop=0.014, rot_u=(-8.0, 0, 0), subsurf=1),
        build_sculpted_slab("OrChinPlate", col, center_u=(0.0, -0.062, 0.100), size_u=(0.076, 0.044, 0.046),
                            top_scale=(1.05, 1.0), bot_scale=(0.74, 0.84), subsurf=0),
        build_medallion("OrEarL", col, (-0.112, 0.025, 0.0), (-1, 0, 0), r_outer=0.030, depth=0.020),
        build_medallion("OrEarR", col, ( 0.112, 0.025, 0.0), ( 1, 0, 0), r_outer=0.030, depth=0.020),
    ], col)

    # FuncVisorObsidian (Fierce narrow glowing warm amber-orange eyes!)
    join_and_finalize("Mesh_FuncVisorObsidian", [
        build_box("OrEyeL", col, center_u=(-0.036, 0.034, 0.116), size_u=(0.042, 0.013, 0.014), rot_u=(0, -18.0, -14.0), bevel_w=0.002),
        build_box("OrEyeR", col, center_u=( 0.036, 0.034, 0.116), size_u=(0.042, 0.013, 0.014), rot_u=(0,  18.0,  14.0), bevel_w=0.002),
    ], col, planar_deg=0.0)

    # --- 2. TORSO: MASSIVE NECK ROLL-CAGE COWL + BARREL CHEST + VERTICAL BRONZE RADIATOR GRILLE ---
    # ArmorOrSternumV (Massive glossy blood-crimson curved armored neck roll-cage cowl framing the low-set head + solid sternum!)
    join_and_finalize("Mesh_ArmorOrSternumV", [
        # Hulkbuster/Juggernaut heavy horseshoe armored neck roll-cage cowl hugging close around the fierce helmet!
        build_curved_shell("NeckRollCage", col, center_u=(0.0, 0.312, 0.005), radius=0.222, thickness=0.048, height=0.205,
                           arc_deg=245.0, segs_arc=12, segs_v=3, top_scale=0.86, bot_scale=1.12,
                           bulge_r=0.022, rot_u=(-10.0, 180.0, 0.0), subsurf=1),
        # Solid crimson upper sternum closing center chest completely above the bronze vertical-slat radiator grille!
        build_sculpted_slab("UpperSternum", col, center_u=(0.0, 0.095, 0.184), size_u=(0.210, 0.175, 0.092),
                            rot_u=(8.0, 0, 0), top_scale=(1.12, 1.0), bot_scale=(0.86, 0.92), front_bulge=0.018, subsurf=1),
        # Flanking crimson lower chest armor frames around the radiator grille
        build_sculpted_slab("GrilleCheekL", col, center_u=(-0.155, -0.088, 0.168), size_u=(0.155, 0.145, 0.082),
                            rot_u=(-10.0, -26.0, 12.0), top_scale=(1.08, 1.0), bot_scale=(0.86, 0.90), front_bulge=0.014, subsurf=1),
        build_sculpted_slab("GrilleCheekR", col, center_u=( 0.155, -0.088, 0.168), size_u=(0.155, 0.145, 0.082),
                            rot_u=(-10.0,  26.0, -12.0), top_scale=(1.08, 1.0), bot_scale=(0.86, 0.90), front_bulge=0.014, subsurf=1),
    ], col)

    # ArmorOrChestTrim (Heavy Burnished-Bronze roll-cage rim arch + lower chest grille bezel!)
    join_and_finalize("Mesh_ArmorOrChestTrim", [
        build_curved_shell("CowlBronzeRim", col, center_u=(0.0, 0.302, 0.024), radius=0.188, thickness=0.028, height=0.172,
                           arc_deg=235.0, segs_arc=12, segs_v=2, top_scale=0.88, bot_scale=1.08,
                           rot_u=(-12.0, 180.0, 0.0), subsurf=1),
        build_box("GrilleFrameTop", col, center_u=(0.0, -0.008, 0.224), size_u=(0.168, 0.026, 0.024), rot_u=(-6.0, 0, 0), bevel_w=0.003),
        build_box("GrilleFrameBot", col, center_u=(0.0, -0.158, 0.208), size_u=(0.158, 0.026, 0.024), rot_u=(-8.0, 0, 0), bevel_w=0.003),
    ], col)

    # FuncOrChestGrille (ICONIC Concept 2 Recessed Vertical-Slat Burnished-Bronze Lower-Chest Radiator Grille!)
    grille_parts = [
        build_box("GrilleBack", col, center_u=(0.0, -0.082, 0.188), size_u=(0.160, 0.135, 0.020), rot_u=(-8.0, 0, 0), bevel_w=0.002),
    ]
    for gi in range(-3, 4):
        grille_parts.append(build_box(
            f"GrilleBar_{gi + 3}", col,
            center_u=(gi * 0.022, -0.082, 0.208),
            size_u=(0.012, 0.132, 0.022), rot_u=(-8.0, 0, 0), bevel_w=0.002))
    grille_parts.append(build_box("GrilleMidBar", col, center_u=(0.0, -0.082, 0.204), size_u=(0.152, 0.016, 0.020), rot_u=(-8.0, 0, 0), bevel_w=0.002))
    join_and_finalize("Mesh_FuncOrChestGrille", grille_parts, col, planar_deg=0.0)

    # ArmorOrPecLeft / Right (Massive broad barrel-chested glossy crimson upper pectorals meeting solidly at X = 0!)
    for side_tag, sx in (("Left", -1.0), ("Right", 1.0)):
        join_and_finalize(f"Mesh_ArmorOrPec{side_tag}", [
            build_curved_shell(f"OrPecMain_{side_tag}", col, center_u=(sx * 0.082, 0.075, 0.044), radius=0.194, thickness=0.032,
                               height=0.232, arc_deg=104.0, segs_arc=6, segs_v=3, top_scale=1.10, bot_scale=0.92,
                               bulge_r=0.022, ridge_amp=0.012, rot_u=(-8.0, sx * 16.0, sx * -4.0), subsurf=1),
            build_curved_shell(f"OrRibTank_{side_tag}", col, center_u=(sx * 0.185, -0.055, 0.012), radius=0.140, thickness=0.028,
                               height=0.215, arc_deg=118.0, segs_arc=6, segs_v=2, top_scale=1.08, bot_scale=0.94,
                               rot_u=(0, sx * 80.0, 0), subsurf=1),
        ], col)

    # ArmorOrAbdomenBelt (+10% Juggernaut waist belt, armored pelvis & lateral hip cowls — immovable heavyweight girth!)
    join_and_finalize("Mesh_ArmorOrAbdomenBelt", [
        build_curved_shell("BeltFront", col, center_u=(0.0, -0.068, 0.028), radius=0.220, thickness=0.040, height=0.132,
                           arc_deg=220.0, segs_arc=10, segs_v=2, top_scale=1.05, bot_scale=1.04, bulge_r=0.014, subsurf=1),
        build_curved_shell("BeltBack", col, center_u=(0.0, -0.068, -0.020), radius=0.208, thickness=0.036, height=0.165,
                           arc_deg=180.0, segs_arc=8, segs_v=2, rot_u=(0, 180.0, 0), subsurf=1),
        build_curved_shell("UpperWaistFill", col, center_u=(0.0, 0.052, 0.010), radius=0.202, thickness=0.034, height=0.145,
                           arc_deg=245.0, segs_arc=10, segs_v=2, top_scale=1.08, bot_scale=1.02, subsurf=1),
        # Beefed-up +10% juggernaut groin codpiece + side hip armor bridging waist -> thighs cleanly!
        build_sculpted_slab("OrGroinBlock", col, center_u=(0.0, -0.218, 0.102), size_u=(0.248, 0.228, 0.202),
                            rot_u=(-6.0, 0, 0), top_scale=(1.24, 1.10), bot_scale=(0.70, 0.90), front_bulge=0.026, subsurf=1),
        build_sculpted_slab("OrHipGuardL", col, center_u=(-0.175, -0.188, 0.015), size_u=(0.115, 0.168, 0.225),
                            rot_u=(0, 0, 14.0), top_scale=(0.95, 0.94), bot_scale=(1.15, 1.08), front_bulge=0.012, subsurf=1),
        build_sculpted_slab("OrHipGuardR", col, center_u=( 0.175, -0.188, 0.015), size_u=(0.115, 0.168, 0.225),
                            rot_u=(0, 0, -14.0), top_scale=(0.95, 0.94), bot_scale=(1.15, 1.08), front_bulge=0.012, subsurf=1),
        build_curved_shell("OrPelvisRear", col, center_u=(0.0, -0.205, -0.025), radius=0.204, thickness=0.034, height=0.208,
                           arc_deg=165.0, segs_arc=8, segs_v=2, rot_u=(0, 180.0, 0), subsurf=1),
    ], col)

    # ArmorOrBackVentCowl (Colossal juggernaut domed crimson back reactor housing)
    join_and_finalize("Mesh_ArmorOrBackVentCowl", [
        build_domed_cap("OrBackShell", col, center_u=(0.0, 0.055, -0.085), rx=0.255, ry=0.245, rz=0.165,
                        lat_start_deg=-65.0, lat_end_deg=78.0, lon_start_deg=20.0, lon_end_deg=160.0,
                        segs_lon=10, segs_lat=5, thickness=0.032, rot_u=(0, 180.0, 0), subsurf=1),
    ], col)

    # --- 3. SHOULDERS: COLOSSAL WIDE DOMED JUGGERNAUT PAULDRONS (FLUSH ELLIPTICAL BRONZE RIMS!) ---
    # ArmorOrRamPauldron (MASSIVE sweeping wide crimson domed juggernaut pauldron!)
    join_and_finalize("Mesh_ArmorOrRamPauldron", [
        build_domed_cap("OrPauldronDome", col, center_u=(0.062, 0.042, 0.0), rx=0.242, ry=0.188, rz=0.220,
                        lat_start_deg=-18.0, lat_end_deg=86.0, lon_start_deg=-124.0, lon_end_deg=124.0,
                        segs_lon=10, segs_lat=5, thickness=0.030, rot_u=(0.0, 0.0, -14.0), subsurf=1),
        # Lower matching elliptical crimson skirt tier tucked snugly under the dome rim!
        build_domed_cap("OrPauldronSkirt", col, center_u=(0.062, 0.042, 0.0), rx=0.232, ry=0.175, rz=0.210,
                        lat_start_deg=-42.0, lat_end_deg=-14.0, lon_start_deg=-118.0, lon_end_deg=118.0,
                        segs_lon=10, segs_lat=2, thickness=0.028, rot_u=(0.0, 0.0, -14.0), subsurf=1),
    ], col)

    # ArmorOrPauldronTrim (100% FLUSH matching elliptical burnished-bronze pauldron rim & stepped lower border!)
    join_and_finalize("Mesh_ArmorOrPauldronTrim", [
        build_domed_cap("OrPauldronBronzeRim", col, center_u=(0.062, 0.042, 0.0), rx=0.248, ry=0.192, rz=0.226,
                        lat_start_deg=-21.0, lat_end_deg=-4.0, lon_start_deg=-125.0, lon_end_deg=125.0,
                        segs_lon=10, segs_lat=2, thickness=0.024, rot_u=(0.0, 0.0, -14.0), subsurf=1),
        build_domed_cap("OrPauldronLowerTrim", col, center_u=(0.062, 0.042, 0.0), rx=0.238, ry=0.179, rz=0.216,
                        lat_start_deg=-45.0, lat_end_deg=-33.0, lon_start_deg=-118.0, lon_end_deg=118.0,
                        segs_lon=10, segs_lat=1, thickness=0.022, rot_u=(0.0, 0.0, -14.0), subsurf=1),
    ], col)

    # ArmorOrPauldronVents (Flush contoured dark perforated vent patches hugging the crimson dome curvature!)
    join_and_finalize("Mesh_ArmorOrPauldronVents", [
        build_domed_cap("OrDomeVentF", col, center_u=(0.062, 0.042, 0.0), rx=0.246, ry=0.192, rz=0.224,
                        lat_start_deg=26.0, lat_end_deg=56.0, lon_start_deg=18.0, lon_end_deg=64.0,
                        segs_lon=4, segs_lat=2, thickness=0.010, rot_u=(0.0, 0.0, -14.0), subsurf=0, bevel_w=0.002),
        build_domed_cap("OrDomeVentB", col, center_u=(0.062, 0.042, 0.0), rx=0.246, ry=0.192, rz=0.224,
                        lat_start_deg=26.0, lat_end_deg=56.0, lon_start_deg=-64.0, lon_end_deg=-18.0,
                        segs_lon=4, segs_lat=2, thickness=0.010, rot_u=(0.0, 0.0, -14.0), subsurf=0, bevel_w=0.002),
    ], col, uv_scale=1.8, planar_deg=0.0)

    # --- 4. ARMS & COLOSSAL BULBOUS BLOOD-CRIMSON BOXING GLOVES ---
    # ArmorOrBicepShell (Thick juggernaut crimson bicep)
    join_and_finalize("Mesh_ArmorOrBicepShell", [
        build_lofted_tube("OrBicep", col, [
            (0.0,  0.165, 0.0, 0.118, 0.122, 0.004, 0.006),
            (0.0,  0.035, 0.0, 0.132, 0.134, 0.008, 0.010),
            (0.0, -0.105, 0.0, 0.122, 0.124, 0.006, 0.008),
            (0.0, -0.175, 0.0, 0.105, 0.108, 0.002, 0.004),
        ], segs=12, subsurf=1),
    ], col)

    # ArmorOrCrusherGauntlet (HUGE thick blocky-curved glossy crimson boxing gauntlet!)
    join_and_finalize("Mesh_ArmorOrCrusherGauntlet", [
        build_lofted_tube("OrForearmBulk", col, [
            (0.0,  0.195, 0.0, 0.122, 0.128, 0.006, 0.008),
            (0.0,  0.060, 0.0, 0.148, 0.154, 0.012, 0.014),
            (0.0, -0.095, 0.0, 0.146, 0.152, 0.012, 0.014),
            (0.0, -0.200, 0.0, 0.122, 0.126, 0.006, 0.008),
        ], segs=12, subsurf=1),
        build_curved_shell("OrGauntletArmor", col, center_u=(0.0, -0.015, 0.018), radius=0.146, thickness=0.028, height=0.345,
                           arc_deg=210.0, segs_arc=10, segs_v=3, top_scale=1.02, bot_scale=1.04,
                           bulge_r=0.018, ridge_amp=0.010, subsurf=1),
    ], col)

    # ArmorOrForearmTrim (Heavy burnished-bronze elbow & wrist armor bands!)
    join_and_finalize("Mesh_ArmorOrForearmTrim", [
        build_hollow_ring("OrElbowBand", col, (0.0,  0.170, 0.004), (0, 1, 0), 0.106, 0.144, 0.048, segs=16, bevel_w=0.003),
        build_hollow_ring("OrWristBand", col, (0.0, -0.175, 0.004), (0, 1, 0), 0.108, 0.146, 0.050, segs=16, bevel_w=0.003),
    ], col)

    # FuncBoxingFistObsidian (COLOSSAL bulbous glossy blood-crimson boxing glove!)
    join_and_finalize("Mesh_FuncBoxingFistObsidian", [
        build_lofted_tube("OrGloveBulb", col, [
            (0.0,  0.012, 0.008, 0.105, 0.110, 0.000, 0.000),
            (0.0, -0.055, 0.014, 0.144, 0.154, 0.012, 0.006),
            (0.0, -0.138, 0.022, 0.158, 0.168, 0.018, 0.008),
            (0.0, -0.218, 0.016, 0.138, 0.146, 0.010, 0.006),
            (0.0, -0.264, 0.006, 0.078, 0.084, 0.002, 0.002),
        ], segs=14, subsurf=1),
        build_lofted_tube("OrGloveThumb", col, [
            (-0.104, -0.068, 0.072, 0.054, 0.058, 0.0, 0.0),
            (-0.124, -0.130, 0.102, 0.062, 0.066, 0.0, 0.0),
            (-0.096, -0.188, 0.098, 0.050, 0.054, 0.0, 0.0),
        ], segs=10, subsurf=1),
    ], col)

    # FuncGloveEmeraldSeam (Repurposed cleanly as Heavy Double Burnished-Bronze Juggernaut Wrist Collar!)
    join_and_finalize("Mesh_FuncGloveEmeraldSeam", [
        build_hollow_ring("OrGloveCollar1", col, (0.0,  0.005, 0.008), (0, 1, 0), 0.094, 0.132, 0.036, segs=16, bevel_w=0.003),
        build_hollow_ring("OrGloveCollar2", col, (0.0, -0.036, 0.010), (0, 1, 0), 0.102, 0.140, 0.030, segs=16, bevel_w=0.003),
    ], col)

    # --- 5. LEGS: MASSIVE JUGGERNAUT THIGHS + BLOCKY VENTED SHIN GREAVES + HEAVY STOMPERS ---
    # ArmorOrThighPlate (+10% Colossal bulging curved crimson juggernaut thigh + hip skirt!)
    join_and_finalize("Mesh_ArmorOrThighPlate", [
        build_lofted_tube("OrThighCore", col, [
            (0.0,  0.248, 0.000, 0.164, 0.174, 0.012, 0.014),
            (0.0,  0.075, 0.008, 0.175, 0.188, 0.018, 0.018),
            (0.0, -0.105, 0.006, 0.152, 0.164, 0.014, 0.014),
            (0.0, -0.235, 0.000, 0.122, 0.128, 0.006, 0.006),
        ], segs=12, subsurf=1),
        # Stepped heavy crimson outer hip-skirt dome matching Concept 2!
        build_curved_shell("OrHipSkirt", col, center_u=(0.068, 0.162, 0.0), radius=0.188, thickness=0.028, height=0.175,
                           arc_deg=158.0, segs_arc=8, segs_v=2, top_scale=0.90, bot_scale=1.14,
                           bulge_r=0.016, rot_u=(0, 90.0, -14.0), subsurf=1),
    ], col)

    # ArmorOrThighTrim (Burnished-bronze thigh lower collar & hip skirt rim!)
    join_and_finalize("Mesh_ArmorOrThighTrim", [
        build_curved_shell("OrHipSkirtRim", col, center_u=(0.078, 0.075, 0.0), radius=0.198, thickness=0.026, height=0.034,
                           arc_deg=160.0, segs_arc=8, segs_v=1, rot_u=(0, 90.0, -14.0), subsurf=1),
        build_hollow_ring("OrThighBotRim", col, (0.0, -0.215, 0.004), (0, 1, 0), 0.108, 0.142, 0.036, segs=16, bevel_w=0.003),
    ], col)

    # FuncFloatingKneeShieldOr (Heavy bronze-beveled juggernaut knee housing!)
    join_and_finalize("Mesh_FuncFloatingKneeShieldOr", [
        build_sculpted_slab("OrKneeBlock", col, center_u=(0.0, 0.008, 0.118), size_u=(0.172, 0.175, 0.088),
                            rot_u=(-6.0, 0, 0), top_scale=(1.10, 0.94), bot_scale=(0.86, 0.90), front_bulge=0.022, subsurf=1),
        build_medallion("OrKneeBoltL", col, (-0.118, 0.0, 0.005), (-1, 0, 0), r_outer=0.042, depth=0.026),
        build_medallion("OrKneeBoltR", col, ( 0.118, 0.0, 0.005), ( 1, 0, 0), r_outer=0.042, depth=0.026),
    ], col)

    # ArmorOrHeavyGreave (Chunky blocky-beveled crimson juggernaut shin greave!)
    join_and_finalize("Mesh_ArmorOrHeavyGreave", [
        build_lofted_tube("OrShinBulk", col, [
            (0.0,  0.225,  0.006, 0.132, 0.142, 0.012, 0.012),
            (0.0,  0.065, -0.008, 0.156, 0.168, 0.016, 0.016),
            (0.0, -0.100, -0.006, 0.148, 0.160, 0.014, 0.014),
            (0.0, -0.225,  0.004, 0.130, 0.142, 0.010, 0.010),
        ], segs=12, subsurf=1),
        build_sculpted_slab("OrShinFrontArmor", col, center_u=(0.0, 0.005, 0.115), size_u=(0.228, 0.415, 0.128),
                            top_scale=(1.12, 1.0), bot_scale=(0.94, 0.96), front_bulge=0.020, ridge_z=0.012, subsurf=1),
    ], col)

    # ArmorOrShinTrim (Heavy burnished-bronze upper & lower shin cuffs + front vent bezel!)
    join_and_finalize("Mesh_ArmorOrShinTrim", [
        build_curved_shell("OrShinTopCuff", col, center_u=(0.0, 0.195, 0.022), radius=0.162, thickness=0.028, height=0.062,
                           arc_deg=205.0, segs_arc=10, segs_v=1, bulge_r=0.008, subsurf=1),
        build_curved_shell("OrShinBotCuff", col, center_u=(0.0, -0.195, 0.020), radius=0.156, thickness=0.028, height=0.056,
                           arc_deg=205.0, segs_arc=10, segs_v=1, bulge_r=0.008, subsurf=1),
        # Clean bronze outer frame framing the recessed front perforated shin grille!
        build_box("OrVentBezel", col, center_u=(0.0, -0.005, 0.196), size_u=(0.132, 0.212, 0.018),
                  rot_u=(-3.0, 0, 0), bevel_w=0.003),
    ], col)

    # ArmorOrShinVent (ICONIC Concept 2 Large Dark Perforated Front Shin Grille Panel — 100% crisp, ZERO poke-through!)
    join_and_finalize("Mesh_ArmorOrShinVent", [
        build_box("OrFrontShinGrille", col, center_u=(0.0, -0.005, 0.206), size_u=(0.110, 0.188, 0.012),
                  rot_u=(-3.0, 0, 0), bevel_w=0.002),
    ], col, uv_scale=1.6, planar_deg=0.0)

    # FuncOrStomperBoot (Massive wide heavy crimson stomper boot — SOLE STRICTLY >= -0.073m!)
    join_and_finalize("Mesh_FuncOrStomperBoot", [
        build_sculpted_slab("OrBootBase", col, center_u=(0.0, -0.022, 0.044), size_u=(0.215, 0.098, 0.345),
                            top_scale=(0.86, 0.88), bot_scale=(1.08, 1.04), front_bulge=0.014, subsurf=1),
        build_curved_shell("OrBootArch", col, center_u=(0.0, 0.020, 0.076), radius=0.118, thickness=0.024, height=0.092,
                           arc_deg=155.0, segs_arc=6, segs_v=2, rot_u=(-40.0, 0, 0), subsurf=1),
    ], col)

    # FuncOrBootTrim (Heavy burnished-bronze stomper toe & side bumper frame — SOLE STRICTLY >= -0.073m!)
    join_and_finalize("Mesh_FuncOrBootTrim", [
        build_sculpted_slab("OrToeTrim", col, center_u=(0.0, -0.044, 0.194), size_u=(0.205, 0.056, 0.096),
                            rot_u=(5.0, 0, 0), top_scale=(0.84, 0.80), bot_scale=(1.06, 1.04), front_bulge=0.012, subsurf=1),
        build_sculpted_slab("OrHeelTrim", col, center_u=(0.0, -0.042, -0.112), size_u=(0.195, 0.060, 0.082),
                            top_scale=(0.90, 0.88), bot_scale=(1.06, 1.04), subsurf=0),
        build_medallion("OrAnkleHubOuter", col, (0.118, 0.010, -0.015), (1, 0, 0), r_outer=0.036, depth=0.024),
    ], col)

    return export_fbx_and_blend(col, "ObsidianRex_BlenderParts.fbx", "ObsidianRex_Cinema.blend")


# =============================================================================
# 3. IRONCLAD MK-IV (CONCEPT 3 — BRITISH RACING EMERALD & CHAMPAGNE-GOLD RANGER)
# =============================================================================
def build_ironclad_mkiv_pack():
    clear_scene()
    col = bpy.data.collections.new("ExportParts")
    bpy.context.scene.collection.children.link(col)

    # --- 1. HEAD: LOWERED (-0.024m) SLEEK AERODYNAMIC WIDE-BRIMMED RANGER HAT-HELMET + GOLD FACEPLATE ---
    # FuncRibbedCrown (Glossy Racing Emerald rounded hat crown seated lower & sleeker!)
    join_and_finalize("Mesh_FuncRibbedCrown", [
        build_lofted_tube("RangerCrown", col, [
            (0.0,  0.056, -0.002, 0.106, 0.118, 0.002, 0.004),
            (0.0,  0.104, -0.002, 0.096, 0.106, 0.003, 0.006),
            (0.0,  0.144, -0.004, 0.066, 0.074, 0.002, 0.005),
            (0.0,  0.162, -0.006, 0.024, 0.028, 0.000, 0.002),
        ], segs=14, subsurf=1),
    ], col)

    # ArmorIcHeadBrow (SIGNATURE Concept 3 Lowered Swept-Forward Wide Ranger Hat-Brim — strictly Y >= +0.058 above CockpitCam!)
    join_and_finalize("Mesh_ArmorIcHeadBrow", [
        build_wide_hat_brim("RangerHatBrim", col, center_y=0.064, r_in_x=0.094, r_in_z=0.106,
                            r_out_x=0.268, r_out_z=0.198, wing_lift=0.036, front_dip=-0.015,
                            thickness=0.014, segs=24, bevel_w=0.0025),
    ], col)

    # ArmorIcHeadBrimTrim (Champagne-Gold sleek outer hat-brim rim + twin crown ridges!)
    join_and_finalize("Mesh_ArmorIcHeadBrimTrim", [
        build_hat_brim_trim_ring("RangerBrimGoldRim", col, center_y=0.064, r_out_x=0.272, r_out_z=0.202,
                                 band_w=0.020, wing_lift=0.036, front_dip=-0.015, thickness=0.018, segs=24),
        build_sculpted_slab("CrownGoldRidgeL", col, center_u=(-0.032, 0.132, 0.002), size_u=(0.014, 0.044, 0.175),
                            rot_u=(-6.0, 0, 12.0), top_scale=(0.8, 0.8), bot_scale=(1.0, 1.0), subsurf=0),
        build_sculpted_slab("CrownGoldRidgeR", col, center_u=( 0.032, 0.132, 0.002), size_u=(0.014, 0.044, 0.175),
                            rot_u=(-6.0, 0, -12.0), top_scale=(0.8, 0.8), bot_scale=(1.0, 1.0), subsurf=0),
    ], col)

    # ArmorIcHeadJaw (Sleek angular Matte Champagne-Gold full faceplate mask coming to a sharp chin!)
    join_and_finalize("Mesh_ArmorIcHeadJaw", [
        build_curved_shell("RangerGoldFace", col, center_u=(0.0, -0.022, 0.018), radius=0.098, thickness=0.018, height=0.088,
                           arc_deg=155.0, segs_arc=8, segs_v=2, top_scale=1.06, bot_scale=0.72,
                           bulge_r=0.008, ridge_amp=0.018, v_tip_drop=0.026, rot_u=(-10.0, 0, 0), subsurf=1),
        build_sculpted_slab("RangerChinPoint", col, center_u=(0.0, -0.068, 0.088), size_u=(0.056, 0.050, 0.054),
                            rot_u=(-14.0, 0, 0), top_scale=(1.10, 1.0), bot_scale=(0.45, 0.72), front_bulge=0.010, ridge_z=0.010, subsurf=0),
    ], col)

    # FuncVisorIronclad (Crisp razor-thin electric-cyan curved horizontal visor strip right under the hat brim!)
    join_and_finalize("Mesh_FuncVisorIronclad", [
        build_curved_shell("RangerCyanVisor", col, center_u=(0.0, 0.046, 0.016), radius=0.104, thickness=0.010, height=0.017,
                           arc_deg=118.0, segs_arc=10, segs_v=1, ridge_amp=0.008, v_tip_drop=0.008, rot_u=(4.0, 0, 0), subsurf=0, bevel_w=0.001),
    ], col, planar_deg=0.0)

    # --- 2. TORSO: SOLID CLOSED V-CHEVRON RACING EMERALD CHEST + DUAL PERFORATED INTAKE GRILLES + ZERO-GAP WAIST ---
    # ArmorIcChestLeft / Right (Sculpted aerodynamic V-chevron emerald chest plates meeting solidly at X = 0!)
    for side_tag, sx in (("Left", -1.0), ("Right", 1.0)):
        join_and_finalize(f"Mesh_ArmorIcChest{side_tag}", [
            build_curved_shell(f"IcPec_{side_tag}", col, center_u=(sx * 0.066, 0.058, 0.036), radius=0.168, thickness=0.026,
                               height=0.220, arc_deg=106.0, segs_arc=6, segs_v=3, top_scale=1.10, bot_scale=0.86,
                               bulge_r=0.016, ridge_amp=0.010, rot_u=(-6.0, sx * 14.0, sx * -4.0), subsurf=1),
            # Solid central emerald sternum keel half closing X = 0 completely (ZERO exposed reactor hole!)
            build_sculpted_slab(f"IcSternum_{side_tag}", col, center_u=(sx * 0.040, 0.056, 0.172), size_u=(0.098, 0.210, 0.064),
                                rot_u=(-6.0, sx * 10.0, 0.0), top_scale=(1.08, 1.0), bot_scale=(0.82, 0.90), front_bulge=0.014, subsurf=1),
            # Raised sculpted Ranger cape-collar shroud tucking the neck cleanly into the emerald shoulders!
            build_sculpted_slab(f"IcCollar_{side_tag}", col, center_u=(sx * 0.132, 0.212, 0.028), size_u=(0.168, 0.106, 0.145),
                                rot_u=(8.0, sx * 18.0, sx * -20.0), top_scale=(0.86, 0.84), bot_scale=(1.12, 1.08), subsurf=0),
            # Side flank rib wrap
            build_curved_shell(f"IcSideRib_{side_tag}", col, center_u=(sx * 0.148, -0.050, 0.005), radius=0.118, thickness=0.022,
                               height=0.185, arc_deg=110.0, segs_arc=6, segs_v=2, top_scale=1.08, bot_scale=0.86,
                               rot_u=(0, sx * 78.0, 0), subsurf=1),
        ], col)

    # ArmorIcChestTrim (Bold sweeping Champagne-Gold V-chevron chest border & high Ranger neck collar rim!)
    join_and_finalize("Mesh_ArmorIcChestTrim", [
        build_v_chevron("IcGoldVChevron", col, center_u=(0.0, -0.042, 0.204), width=0.395, height=0.048, v_drop=0.072,
                        thickness=0.022, bend_z=0.070, rot_u=(8.0, 0, 0), subsurf=1),
        build_curved_shell("IcGoldNeckShroud", col, center_u=(0.0, 0.246, -0.002), radius=0.128, thickness=0.022, height=0.092,
                           arc_deg=235.0, segs_arc=10, segs_v=2, top_scale=0.88, bot_scale=1.12, rot_u=(-8.0, 180.0, 0.0), subsurf=1),
        build_curved_shell("IcGoldNeckCollar", col, center_u=(0.0, 0.208, 0.028), radius=0.132, thickness=0.020, height=0.048,
                           arc_deg=190.0, segs_arc=8, segs_v=2, top_scale=0.90, bot_scale=1.10, rot_u=(14.0, 0, 0), subsurf=1),
    ], col)

    # ArmorIcChestVents (ICONIC Concept 3 Dual Dark Perforated Honeycomb Chest Intake Grilles sitting flush on the emerald chest!)
    join_and_finalize("Mesh_ArmorIcChestVents", [
        build_sculpted_slab("IcChestVentL", col, center_u=(-0.100, 0.048, 0.214), size_u=(0.122, 0.056, 0.014),
                            rot_u=(-8.0, -18.0, -16.0), top_scale=(1.10, 1.0), bot_scale=(0.76, 1.0), subsurf=0, bevel_w=0.002),
        build_sculpted_slab("IcChestVentR", col, center_u=( 0.100, 0.048, 0.214), size_u=(0.122, 0.056, 0.014),
                            rot_u=(-8.0,  18.0,  16.0), top_scale=(1.10, 1.0), bot_scale=(0.76, 1.0), subsurf=0, bevel_w=0.002),
    ], col, uv_scale=1.6, planar_deg=0.0)

    # FuncAbdomenSlats (4-tier continuous sculpted Racing Emerald athletic midriff closing waist -> pelvis with ZERO gap!)
    join_and_finalize("Mesh_FuncAbdomenSlats", [
        build_v_chevron("IcAb1", col, center_u=(0.0,  0.115, 0.142), width=0.268, height=0.068, v_drop=0.038, thickness=0.028, bend_z=0.044, subsurf=1),
        build_v_chevron("IcAb2", col, center_u=(0.0,  0.042, 0.136), width=0.244, height=0.068, v_drop=0.036, thickness=0.028, bend_z=0.042, subsurf=1),
        build_v_chevron("IcAb3", col, center_u=(0.0, -0.030, 0.132), width=0.232, height=0.068, v_drop=0.034, thickness=0.028, bend_z=0.040, subsurf=1),
        build_v_chevron("IcAb4", col, center_u=(0.0, -0.102, 0.130), width=0.240, height=0.068, v_drop=0.032, thickness=0.028, bend_z=0.040, subsurf=1),
        build_curved_shell("IcObliqueL", col, center_u=(-0.106, -0.005, -0.006), radius=0.102, thickness=0.026, height=0.295,
                           arc_deg=146.0, segs_arc=6, segs_v=3, top_scale=1.08, bot_scale=0.96, rot_u=(0, -90.0, 0), subsurf=1),
        build_curved_shell("IcObliqueR", col, center_u=( 0.106, -0.005, -0.006), radius=0.102, thickness=0.026, height=0.295,
                           arc_deg=146.0, segs_arc=6, segs_v=3, top_scale=1.08, bot_scale=0.96, rot_u=(0,  90.0, 0), subsurf=1),
    ], col)

    # ArmorIcPelvisArmor (Sculpted athletic emerald pelvis + hip guards closing waist -> thighs cleanly!)
    join_and_finalize("Mesh_ArmorIcPelvisArmor", [
        build_sculpted_slab("IcPelvisFront", col, center_u=(0.0, 0.005, 0.090), size_u=(0.208, 0.250, 0.165),
                            rot_u=(-6.0, 0, 0), top_scale=(1.24, 1.08), bot_scale=(0.60, 0.86), front_bulge=0.022, ridge_z=0.014, subsurf=1),
        build_sculpted_slab("IcHipFlankL", col, center_u=(-0.142, -0.012, 0.008), size_u=(0.088, 0.155, 0.185),
                            rot_u=(0, 0, 12.0), top_scale=(0.94, 0.92), bot_scale=(1.10, 1.05), subsurf=1),
        build_sculpted_slab("IcHipFlankR", col, center_u=( 0.142, -0.012, 0.008), size_u=(0.088, 0.155, 0.185),
                            rot_u=(0, 0, -12.0), top_scale=(0.94, 0.92), bot_scale=(1.10, 1.05), subsurf=1),
        build_curved_shell("IcPelvisRear", col, center_u=(0.0, 0.015, -0.022), radius=0.160, thickness=0.026, height=0.220,
                           arc_deg=170.0, segs_arc=8, segs_v=2, rot_u=(0, 180.0, 0), subsurf=1),
    ], col)

    # ArmorIcBackCowl (Sleek aerodynamic emerald dorsal thruster cowl)
    join_and_finalize("Mesh_ArmorIcBackCowl", [
        build_curved_shell("IcBackL", col, center_u=(-0.095, 0.055, -0.052), radius=0.148, thickness=0.024, height=0.255,
                           arc_deg=86.0, segs_arc=6, segs_v=3, top_scale=1.12, bot_scale=0.80,
                           bulge_r=0.014, rot_u=(8.0, -148.0, 6.0), subsurf=1),
        build_curved_shell("IcBackR", col, center_u=( 0.095, 0.055, -0.052), radius=0.148, thickness=0.024, height=0.255,
                           arc_deg=86.0, segs_arc=6, segs_v=3, top_scale=1.12, bot_scale=0.80,
                           bulge_r=0.014, rot_u=(8.0,  148.0, -6.0), subsurf=1),
    ], col)

    # --- 3. SHOULDERS: SWEEPING CURVED AERODYNAMIC EMERALD-GOLD SHOULDER MANTLES (100% FLUSH ELLIPTICAL GOLD RIM!) ---
    for name_m, sx in (("Mesh_ArmorIcShieldPauldron", -1.0), ("Mesh_ArmorIcRightPauldron", 1.0)):
        join_and_finalize(name_m, [
            build_domed_cap("MantleUpper", col, center_u=(sx * 0.055, 0.052, 0.0), rx=0.226, ry=0.120, rz=0.175,
                            lat_start_deg=2.0, lat_end_deg=84.0, lon_start_deg=-124.0, lon_end_deg=124.0,
                            segs_lon=10, segs_lat=4, thickness=0.022, rot_u=(0, 0, sx * -18.0), subsurf=1),
            build_domed_cap("MantleLower", col, center_u=(sx * 0.055, 0.052, 0.0), rx=0.214, ry=0.112, rz=0.166,
                            lat_start_deg=-26.0, lat_end_deg=4.0, lon_start_deg=-118.0, lon_end_deg=118.0,
                            segs_lon=10, segs_lat=2, thickness=0.020, rot_u=(0, 0, sx * -18.0), subsurf=1),
        ], col)

    # ArmorIcPauldronTrim (100% FLUSH matching elliptical champagne-gold mantle rim — ZERO floating gap!)
    join_and_finalize("Mesh_ArmorIcPauldronTrim", [
        build_domed_cap("MantleGoldRim1", col, center_u=(0.055, 0.052, 0.0), rx=0.232, ry=0.124, rz=0.180,
                        lat_start_deg=-2.0, lat_end_deg=14.0, lon_start_deg=-125.0, lon_end_deg=125.0,
                        segs_lon=10, segs_lat=2, thickness=0.020, rot_u=(0, 0, -18.0), subsurf=1),
        build_domed_cap("MantleGoldRim2", col, center_u=(0.055, 0.052, 0.0), rx=0.220, ry=0.116, rz=0.171,
                        lat_start_deg=-30.0, lat_end_deg=-16.0, lon_start_deg=-118.0, lon_end_deg=118.0,
                        segs_lon=10, segs_lat=1, thickness=0.018, rot_u=(0, 0, -18.0), subsurf=1),
    ], col)

    # --- 4. ARMS & SLEEK EMERALD-GOLD BOXING GLOVES ---
    # ArmorIcBicepGuard (Contoured muscular emerald bicep)
    join_and_finalize("Mesh_ArmorIcBicepGuard", [
        build_lofted_tube("IcBicep", col, [
            (0.0,  0.148, 0.0, 0.088, 0.092, 0.004, 0.006),
            (0.0,  0.035, 0.0, 0.104, 0.108, 0.008, 0.010),
            (0.0, -0.065, 0.0, 0.098, 0.102, 0.006, 0.008),
            (0.0, -0.148, 0.0, 0.082, 0.084, 0.002, 0.004),
        ], segs=12, subsurf=1),
    ], col)

    # ArmorIcElbowCap (Compact sculpted emerald elbow cap)
    join_and_finalize("Mesh_ArmorIcElbowCap", [
        build_sculpted_slab("IcElbow", col, center_u=(0.0, 0.0, -0.078), size_u=(0.096, 0.112, 0.056),
                            top_scale=(0.86, 0.88), bot_scale=(0.78, 0.84), front_bulge=0.010, subsurf=1),
    ], col)

    # ArmorIcForearmCuff (Sleek tapered glossy emerald boxing forearm!)
    join_and_finalize("Mesh_ArmorIcForearmCuff", [
        build_lofted_tube("IcForearm", col, [
            (0.0,  0.175, 0.0, 0.092, 0.098, 0.004, 0.006),
            (0.0,  0.055, 0.0, 0.114, 0.120, 0.010, 0.012),
            (0.0, -0.080, 0.0, 0.108, 0.112, 0.008, 0.010),
            (0.0, -0.180, 0.0, 0.090, 0.094, 0.004, 0.006),
        ], segs=12, subsurf=1),
    ], col)

    # ArmorIcForearmTrim (Sweeping champagne-gold inner/lower gauntlet trim!)
    join_and_finalize("Mesh_ArmorIcForearmTrim", [
        build_curved_shell("IcForeGoldTrim", col, center_u=(0.018, -0.012, -0.018), radius=0.116, thickness=0.020, height=0.310,
                           arc_deg=118.0, segs_arc=6, segs_v=3, top_scale=0.98, bot_scale=0.92,
                           bulge_r=0.010, rot_u=(0, 128.0, 0), subsurf=1),
        build_hollow_ring("IcForeGoldRing", col, (0.0, -0.160, 0.004), (0, 1, 0), 0.084, 0.108, 0.032, segs=14, bevel_w=0.002),
    ], col)

    # FuncBoxingFistIronclad (Sleek rounded glossy Racing Emerald boxing glove!)
    join_and_finalize("Mesh_FuncBoxingFistIronclad", [
        build_lofted_tube("IcGlove", col, [
            (0.0,  0.012, 0.006, 0.086, 0.090, 0.000, 0.000),
            (0.0, -0.052, 0.012, 0.114, 0.122, 0.008, 0.006),
            (0.0, -0.125, 0.016, 0.124, 0.134, 0.012, 0.008),
            (0.0, -0.196, 0.012, 0.110, 0.116, 0.008, 0.006),
            (0.0, -0.238, 0.005, 0.064, 0.068, 0.002, 0.002),
        ], segs=14, subsurf=1),
        build_lofted_tube("IcThumb", col, [
            (-0.082, -0.060, 0.058, 0.042, 0.046, 0.0, 0.0),
            (-0.098, -0.114, 0.082, 0.048, 0.052, 0.0, 0.0),
            (-0.076, -0.164, 0.078, 0.038, 0.042, 0.0, 0.0),
        ], segs=10, subsurf=1),
    ], col)

    # FuncGloveBronzePlates (Bold Champagne-Gold knuckle stripe & boxing wrist collar — ZERO z-clipping!)
    join_and_finalize("Mesh_FuncGloveBronzePlates", [
        build_hollow_ring("IcGloveGoldCuff", col, (0.0, -0.008, 0.006), (0, 1, 0), 0.074, 0.106, 0.044, segs=16, bevel_w=0.0025),
        # Raised curved champagne-gold knuckle wrap hugging cleanly outside the glossy emerald boxing glove!
        build_curved_shell("IcGloveGoldBand", col, center_u=(0.000, -0.124, 0.018), radius=0.146, thickness=0.012, height=0.138,
                           arc_deg=54.0, segs_arc=6, segs_v=3, top_scale=0.92, bot_scale=0.90,
                           bulge_r=0.012, rot_u=(0, 28.0, 0), subsurf=1),
    ], col)

    # --- 5. LEGS: CONTOURED AERODYNAMIC EMERALD THIGHS/SHINS + GOLD VENT PANELS + BOXING SHOES ---
    # ArmorIcThighPlate (Thicker upper-hip/thigh aerodynamic Racing Emerald thigh closing hip transition!)
    join_and_finalize("Mesh_ArmorIcThighPlate", [
        build_lofted_tube("IcThighCore", col, [
            (0.0,  0.238, 0.000, 0.128, 0.138, 0.010, 0.014),
            (0.0,  0.075, 0.006, 0.132, 0.144, 0.014, 0.016),
            (0.0, -0.090, 0.004, 0.114, 0.124, 0.010, 0.010),
            (0.0, -0.215, 0.000, 0.094, 0.100, 0.004, 0.006),
        ], segs=12, subsurf=1),
    ], col)

    # ArmorIcThighTrim (Sweeping champagne-gold upper hip curve & diagonal outer vent bezel!)
    join_and_finalize("Mesh_ArmorIcThighTrim", [
        build_curved_shell("IcThighHipArch", col, center_u=(0.015, 0.175, 0.008), radius=0.128, thickness=0.022, height=0.042,
                           arc_deg=170.0, segs_arc=8, segs_v=1, rot_u=(0, 48.0, -18.0), subsurf=1),
        build_sculpted_slab("IcThighOuterFrame", col, center_u=(0.104, 0.010, 0.045), size_u=(0.042, 0.245, 0.096),
                            rot_u=(0, 26.0, -8.0), top_scale=(1.04, 1.0), bot_scale=(0.86, 0.88), subsurf=0),
    ], col)

    # ArmorIcThighVent (Dark perforated diagonal thigh vent grille!)
    join_and_finalize("Mesh_ArmorIcThighVent", [
        build_box("IcThighGrille", col, center_u=(0.118, 0.010, 0.056), size_u=(0.018, 0.175, 0.064),
                  rot_u=(0, 26.0, -8.0), bevel_w=0.002),
    ], col, uv_scale=1.6, planar_deg=0.0)

    # FuncFloatingKneeShieldIc (Champagne-gold framed athletic kneecap!)
    join_and_finalize("Mesh_FuncFloatingKneeShieldIc", [
        build_sculpted_slab("IcKneeCap", col, center_u=(0.0, 0.004, 0.102), size_u=(0.132, 0.152, 0.068),
                            rot_u=(-6.0, 0, 0), top_scale=(1.08, 0.92), bot_scale=(0.76, 0.86), front_bulge=0.018, ridge_z=0.014, subsurf=1),
        build_medallion("IcKneeHubL", col, (-0.088, 0.0, 0.004), (-1, 0, 0), r_outer=0.030, depth=0.020),
        build_medallion("IcKneeHubR", col, ( 0.088, 0.0, 0.004), ( 1, 0, 0), r_outer=0.030, depth=0.020),
    ], col)

    # ArmorIcShinGreave (Sleek contoured Racing Emerald shin & calf!)
    join_and_finalize("Mesh_ArmorIcShinGreave", [
        build_lofted_tube("IcShinCalf", col, [
            (0.0,  0.210,  0.004, 0.102, 0.112, 0.010, 0.012),
            (0.0,  0.075, -0.014, 0.120, 0.136, 0.012, 0.016),
            (0.0, -0.065, -0.010, 0.104, 0.118, 0.008, 0.012),
            (0.0, -0.205,  0.002, 0.086, 0.094, 0.006, 0.008),
        ], segs=14, subsurf=1),
    ], col)

    # ArmorIcShinTrim (Prominent Champagne-Gold front shin intake bezel & upper collar!)
    join_and_finalize("Mesh_ArmorIcShinTrim", [
        build_curved_shell("IcShinTopCollar", col, center_u=(0.0, 0.185, 0.014), radius=0.118, thickness=0.022, height=0.046,
                           arc_deg=180.0, segs_arc=8, segs_v=1, subsurf=1),
        build_sculpted_slab("IcShinFrontFrame", col, center_u=(0.0, -0.015, 0.126), size_u=(0.112, 0.340, 0.038),
                            top_scale=(1.12, 1.0), bot_scale=(0.76, 0.90), front_bulge=0.008, subsurf=0),
    ], col)

    # ArmorIcShinVent (Prominent dark perforated front shin intake grille — 100% flush, ZERO emerald poke-through!)
    join_and_finalize("Mesh_ArmorIcShinVent", [
        build_box("IcShinGrille", col, center_u=(0.0, -0.015, 0.152), size_u=(0.062, 0.250, 0.012),
                  rot_u=(-2.0, 0, 0), bevel_w=0.002),
    ], col, uv_scale=1.6, planar_deg=0.0)

    # FuncCombatBoot (Sleek Racing Emerald armored boxing shoe — SOLE STRICTLY >= -0.071m!)
    join_and_finalize("Mesh_FuncCombatBoot", [
        build_sculpted_slab("IcBootMain", col, center_u=(0.0, -0.022, 0.040), size_u=(0.148, 0.088, 0.285),
                            top_scale=(0.86, 0.88), bot_scale=(1.04, 1.02), front_bulge=0.012, subsurf=1),
        build_curved_shell("IcBootTongue", col, center_u=(0.0, 0.012, 0.066), radius=0.082, thickness=0.018, height=0.078,
                           arc_deg=148.0, segs_arc=6, segs_v=2, rot_u=(-42.0, 0, 0), subsurf=1),
    ], col)

    # FuncIcBootTrim (Champagne-gold armored toe cap & heel bumper — SOLE STRICTLY >= -0.071m!)
    join_and_finalize("Mesh_FuncIcBootTrim", [
        build_sculpted_slab("IcToeGold", col, center_u=(0.0, -0.040, 0.162), size_u=(0.140, 0.054, 0.086),
                            rot_u=(5.0, 0, 0), top_scale=(0.82, 0.78), bot_scale=(1.04, 1.04), front_bulge=0.010, subsurf=1),
        build_sculpted_slab("IcHeelGold", col, center_u=(0.0, -0.038, -0.088), size_u=(0.136, 0.058, 0.072),
                            top_scale=(0.90, 0.88), bot_scale=(1.04, 1.04), subsurf=0),
    ], col)

    return export_fbx_and_blend(col, "IroncladMkIV_BlenderParts.fbx", "IroncladMkIV_Cinema.blend")


def main():
    ensure_dirs()
    sp = build_shogun_pulse_pack()
    ob = build_obsidian_rex_pack()
    ic = build_ironclad_mkiv_pack()
    print(f"[Wave14] ALL 3 CONCEPT PACKS EXPORTED SUCCESSFULLY! Shogun={sp} tris | Obsidian={ob} tris | Ironclad={ic} tris")


if __name__ == "__main__":
    main()

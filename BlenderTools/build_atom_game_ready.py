r"""
STEELBOND Wave 8 — Game-Ready (<25,000 tris) Humanoid-Rigged Atom-Inspired Robot
Builds a 2.25m athletic boxer mecha in Blender 5.3 with:
  - Smooth rounded protective boxing helmet dome (no face features) + recessed dark perforated mesh visor grille
  - Exposed mechanical neck, shoulder, elbow & hip endoskeleton frames, hydraulic pistons & power cables
  - Thin Cyan-Blue LED emission strips along collar rim, chest armor seams & shoulder crevices
  - Clean T-pose Unity Humanoid Armature (Hips -> Spine -> Chest -> UpperChest -> Neck -> Head, L/R Arms & Legs)
    with crisp rigid per-bone vertex weights (zero squishy metal deformation!)
  - Single non-overlapping UV atlas + Cycles-baked 1024x1024 PBR maps:
      AtomHero_Albedo.png, AtomHero_Normal.png, AtomHero_Roughness.png,
      AtomHero_MetallicSmoothness.png, AtomHero_Emission.png
  - Strictly < 25,000 tris (target ~18,000-22,500 tris)

Outputs:
  - c:\PRJ5\Steelbond\BlenderTools\AtomHero_GameReady.blend
  - c:\PRJ5\Steelbond\Assets\Steelbond\Models\AtomHero_Rigged.fbx
  - c:\PRJ5\Steelbond\Assets\Steelbond\Models\Textures\AtomHero_*.png
"""

import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix

PROJECT_ROOT = r"c:\PRJ5\Steelbond"
BLENDER_TOOLS_DIR = os.path.join(PROJECT_ROOT, "BlenderTools")
UNITY_MODELS_DIR = os.path.join(PROJECT_ROOT, "Assets", "Steelbond", "Models")
UNITY_TEX_DIR = os.path.join(UNITY_MODELS_DIR, "Textures")

TEX_RES = 1024
TARGET_HEIGHT = 2.250


def ensure_dirs():
    os.makedirs(BLENDER_TOOLS_DIR, exist_ok=True)
    os.makedirs(UNITY_MODELS_DIR, exist_ok=True)
    os.makedirs(UNITY_TEX_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def set_active(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


# =============================================================================
# COORDINATE HELPERS (Blender RH: +Z = Up, -Y = Front, +X = Robot Left, -X = Robot Right)
# =============================================================================
def u2b(ux: float, uy: float, uz: float) -> Vector:
    """Unity (x=Right, y=Up, z=Forward) -> Blender (x=-ux, y=-uz, z=+uy)."""
    return Vector((-ux, -uz, uy))


def u2b_rot(rx_deg: float = 0.0, ry_deg: float = 0.0, rz_deg: float = 0.0) -> Matrix:
    return (
        Matrix.Rotation(math.radians(-ry_deg), 4, 'Z')
        @ Matrix.Rotation(math.radians(rx_deg), 4, 'X')
        @ Matrix.Rotation(math.radians(rz_deg), 4, 'Y')
    )


# =============================================================================
# PROCEDURAL BATTLE-WORN PBR SHADERS (For Cycles Baking -> Unity URP/Lit)
# =============================================================================
def create_materials():
    """Creates 4 procedural PBR materials baked into one unified 1024x1024 texture atlas."""
    mats = {}

    # 0. Battle-Worn Brushed Steel Armor (dull silver-grey, scratches, micro-dents, rust/oil crevices, Rough 0.46..0.62, Met 0.88)
    m_steel = bpy.data.materials.new("Mat_BrushedSteelArmor")
    nt = m_steel.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    mp_brush = nt.nodes.new("ShaderNodeMapping")
    mp_brush.inputs["Scale"].default_value = (6.0, 48.0, 6.0)
    nt.links.new(tc.outputs["Object"], mp_brush.inputs["Vector"])

    n_brush = nt.nodes.new("ShaderNodeTexNoise")
    n_brush.inputs["Scale"].default_value = 4.5
    n_brush.inputs["Detail"].default_value = 8.0
    n_brush.inputs["Roughness"].default_value = 0.65
    nt.links.new(mp_brush.outputs["Vector"], n_brush.inputs["Vector"])

    # Scratches & micro-dents noise
    n_dent = nt.nodes.new("ShaderNodeTexNoise")
    n_dent.inputs["Scale"].default_value = 18.0
    n_dent.inputs["Detail"].default_value = 10.0
    n_dent.inputs["Roughness"].default_value = 0.72
    nt.links.new(tc.outputs["Object"], n_dent.inputs["Vector"])

    # Crevice AO for rust & oil grime at joints/seams
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 8
    ao.inputs["Distance"].default_value = 0.14

    ramp_steel = nt.nodes.new("ShaderNodeValToRGB")
    ramp_steel.color_ramp.elements[0].position = 0.25
    ramp_steel.color_ramp.elements[0].color = (0.28, 0.31, 0.35, 1.0)
    ramp_steel.color_ramp.elements[1].position = 0.78
    ramp_steel.color_ramp.elements[1].color = (0.50, 0.54, 0.59, 1.0)
    nt.links.new(n_brush.outputs["Fac"], ramp_steel.inputs["Fac"])

    mix_grime = nt.nodes.new("ShaderNodeMix")
    mix_grime.data_type = 'RGBA'
    mix_grime.inputs[6].default_value = (0.14, 0.10, 0.08, 1.0)  # oil + subtle rust grime in tight seams
    nt.links.new(ao.outputs["AO"], mix_grime.inputs[0])
    nt.links.new(ramp_steel.outputs["Color"], mix_grime.inputs[7])
    nt.links.new(mix_grime.outputs[2], bsdf.inputs["Base Color"])

    # Metallic 0.85..0.93 (slightly lower in oily crevices)
    mr_met = nt.nodes.new("ShaderNodeMapRange")
    mr_met.inputs["From Min"].default_value = 0.0
    mr_met.inputs["From Max"].default_value = 1.0
    mr_met.inputs["To Min"].default_value = 0.72
    mr_met.inputs["To Max"].default_value = 0.91
    nt.links.new(ao.outputs["AO"], mr_met.inputs["Value"])
    nt.links.new(mr_met.outputs["Result"], bsdf.inputs["Metallic"])

    # Roughness 0.46..0.64
    mr_rgh = nt.nodes.new("ShaderNodeMapRange")
    mr_rgh.inputs["From Min"].default_value = 0.2
    mr_rgh.inputs["From Max"].default_value = 0.8
    mr_rgh.inputs["To Min"].default_value = 0.46
    mr_rgh.inputs["To Max"].default_value = 0.63
    nt.links.new(n_dent.outputs["Fac"], mr_rgh.inputs["Value"])
    nt.links.new(mr_rgh.outputs["Result"], bsdf.inputs["Roughness"])

    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.22
    bump.inputs["Distance"].default_value = 0.004
    nt.links.new(n_dent.outputs["Fac"], bump.inputs["Height"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    mats["steel"] = m_steel

    # 1. Dark Titanium Exposed Mechanical Endoskeleton, Pistons & Cables (dark charcoal steel, oil grime, Met 0.92, Rough 0.45..0.60)
    m_ti = bpy.data.materials.new("Mat_DarkTitaniumJoint")
    nt = m_ti.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    n_ti = nt.nodes.new("ShaderNodeTexNoise")
    n_ti.inputs["Scale"].default_value = 26.0
    n_ti.inputs["Detail"].default_value = 8.0
    nt.links.new(tc.outputs["Object"], n_ti.inputs["Vector"])

    ramp_ti = nt.nodes.new("ShaderNodeValToRGB")
    ramp_ti.color_ramp.elements[0].position = 0.2
    ramp_ti.color_ramp.elements[0].color = (0.09, 0.10, 0.12, 1.0)
    ramp_ti.color_ramp.elements[1].position = 0.8
    ramp_ti.color_ramp.elements[1].color = (0.20, 0.22, 0.26, 1.0)
    nt.links.new(n_ti.outputs["Fac"], ramp_ti.inputs["Fac"])
    nt.links.new(ramp_ti.outputs["Color"], bsdf.inputs["Base Color"])

    bsdf.inputs["Metallic"].default_value = 0.92
    mr_tr = nt.nodes.new("ShaderNodeMapRange")
    mr_tr.inputs["To Min"].default_value = 0.44
    mr_tr.inputs["To Max"].default_value = 0.60
    nt.links.new(n_ti.outputs["Fac"], mr_tr.inputs["Value"])
    nt.links.new(mr_tr.outputs["Result"], bsdf.inputs["Roughness"])

    bump_ti = nt.nodes.new("ShaderNodeBump")
    bump_ti.inputs["Strength"].default_value = 0.28
    bump_ti.inputs["Distance"].default_value = 0.005
    nt.links.new(n_ti.outputs["Fac"], bump_ti.inputs["Height"])
    nt.links.new(bump_ti.outputs["Normal"], bsdf.inputs["Normal"])
    mats["titanium"] = m_ti

    # 2. Dark Metallic Perforated Mesh Visor Grille (no face features — tight dark acoustic steel mesh!)
    m_visor = bpy.data.materials.new("Mat_PerforatedVisorGrille")
    nt = m_visor.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    vor = nt.nodes.new("ShaderNodeTexVoronoi")
    vor.inputs["Scale"].default_value = 145.0
    vor.inputs["Randomness"].default_value = 0.04  # crisp regular machined grille holes!
    nt.links.new(tc.outputs["Object"], vor.inputs["Vector"])

    ramp_v = nt.nodes.new("ShaderNodeValToRGB")
    ramp_v.color_ramp.elements[0].position = 0.28
    ramp_v.color_ramp.elements[0].color = (0.015, 0.020, 0.028, 1.0)  # deep recessed hole
    ramp_v.color_ramp.elements[1].position = 0.38
    ramp_v.color_ramp.elements[1].color = (0.16, 0.18, 0.21, 1.0)     # dark steel mesh bridge
    nt.links.new(vor.outputs["Distance"], ramp_v.inputs["Fac"])
    nt.links.new(ramp_v.outputs["Color"], bsdf.inputs["Base Color"])

    bsdf.inputs["Metallic"].default_value = 0.86
    bsdf.inputs["Roughness"].default_value = 0.50
    bump_v = nt.nodes.new("ShaderNodeBump")
    bump_v.inputs["Strength"].default_value = 0.65
    bump_v.inputs["Distance"].default_value = 0.006
    nt.links.new(vor.outputs["Distance"], bump_v.inputs["Height"])
    nt.links.new(bump_v.outputs["Normal"], bsdf.inputs["Normal"])
    mats["visor"] = m_visor

    # 3. Thin Cyan-Blue LED Emission Strips (collar rim, chest armor seams, shoulder crevices!)
    m_led = bpy.data.materials.new("Mat_CyanLedStrip")
    nt = m_led.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    bsdf.inputs["Base Color"].default_value = (0.08, 0.86, 1.0, 1.0)
    bsdf.inputs["Metallic"].default_value = 0.10
    bsdf.inputs["Roughness"].default_value = 0.25
    if "Emission Color" in bsdf.inputs:
        bsdf.inputs["Emission Color"].default_value = (0.09, 0.88, 1.0, 1.0)
        bsdf.inputs["Emission Strength"].default_value = 1.0
    mats["led"] = m_led

    return mats


# =============================================================================
# LOW-BUDGET CINEMA HARD-SURFACE PRIMITIVES (Target: 18k-22k tris total!)
# =============================================================================
def finalize_piece(obj, bone_name: str, mat, col):
    """Applies modifiers, assigns rigid 1.0 vertex weight to bone_name, assigns material slot."""
    set_active(obj)
    bpy.ops.object.convert(target='MESH')
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0002)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()

    obj.data.materials.clear()
    obj.data.materials.append(mat)

    vg = obj.vertex_groups.new(name=bone_name)
    vg.add([v.index for v in obj.data.vertices], 1.0, 'REPLACE')
    return obj


def add_curved_plate(
    col, bone_name, mat, center_u, radius, thickness, height, arc_deg,
    segs_arc=8, segs_v=3, top_scale=1.0, bot_scale=1.0, bulge_r=0.008,
    ridge_amp=0.0, rot_u=(0, 0, 0), bevel_w=0.004, subsurf=1
):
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
            r_cur = radius * s_lat + bulge + (cw ** 1.5) * ridge_amp * math.sin(tv * math.pi)
            ux = math.sin(ang) * r_cur
            uy = (tv - 0.5) * height
            uz = math.cos(ang) * r_cur
            row.append(bm.verts.new(u2b(ux, uy, uz)))
        grid.append(row)

    for j in range(segs_v):
        for i in range(segs_arc):
            bm.faces.new((grid[j][i], grid[j + 1][i], grid[j + 1][i + 1], grid[j][i + 1]))

    bmesh.ops.transform(bm, matrix=Matrix.Translation(u2b(*center_u)) @ u2b_rot(*rot_u), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    mesh = bpy.data.meshes.new("Plate")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("Plate", mesh)
    col.objects.link(obj)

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
    if bevel_w > 0.0005:
        b = obj.modifiers.new("Bev", 'BEVEL')
        b.width = bevel_w
        b.segments = 1
        b.limit_method = 'ANGLE'
        b.angle_limit = math.radians(36.0)
        b.use_clamp_overlap = True

    return finalize_piece(obj, bone_name, mat, col)


def add_sculpted_block(
    col, bone_name, mat, center_u, size_u, rot_u=(0, 0, 0),
    top_scale=(1.0, 1.0), bot_scale=(1.0, 1.0), front_bulge=0.010, bevel_w=0.005, subsurf=1
):
    bm = bmesh.new()
    sx, sy, sz = size_u
    hx, hy, hz = sx * 0.5, sy * 0.5, sz * 0.5
    rings = []
    for ri, ry in enumerate((-hy, 0.0, hy)):
        tv = ri / 2.0
        tx = bot_scale[0] + (top_scale[0] - bot_scale[0]) * tv
        tz = bot_scale[1] + (top_scale[1] - bot_scale[1]) * tv
        mb = 1.04 if ri == 1 else 0.96
        rx, rz = hx * tx * mb, hz * tz * mb
        fb = front_bulge * (1.0 if ri == 1 else 0.5)
        pts = [
            (0, ry, rz + fb), (rx * 0.74, ry, rz * 0.86 + fb * 0.4), (rx, ry, 0),
            (rx * 0.78, ry, -rz * 0.86), (0, ry, -rz), (-rx * 0.78, ry, -rz * 0.86),
            (-rx, ry, 0), (-rx * 0.74, ry, rz * 0.86 + fb * 0.4)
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

    mesh = bpy.data.meshes.new("Block")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("Block", mesh)
    col.objects.link(obj)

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

    return finalize_piece(obj, bone_name, mat, col)


def add_lofted_mesh(col, bone_name, mat, rings_u, segs=12, axis='Y', subsurf=1):
    """
    Lofts smooth organic/anatomical shapes along Unity Y (axis='Y') or Unity X (axis='X', for T-pose arms!).
    Each ring = (cx, cy, cz, ra, rb) where ra/rb are transverse semi-axes.
    """
    bm = bmesh.new()
    rv = []
    for (cx, cy, cz, ra, rb) in rings_u:
        ring = []
        for i in range(segs):
            ang = (i / segs) * math.tau
            ca, sa = math.cos(ang), math.sin(ang)
            if axis == 'Y':
                p = (cx + sa * ra, cy, cz + ca * rb)
            else:  # axis == 'X' (T-pose arm along +/-X!)
                p = (cx, cy + sa * ra, cz + ca * rb)
            ring.append(bm.verts.new(u2b(*p)))
        rv.append(ring)

    for i in range(len(rv) - 1):
        for k in range(segs):
            kn = (k + 1) % segs
            bm.faces.new((rv[i][k], rv[i][kn], rv[i + 1][kn], rv[i + 1][k]))

    for ei, rev in ((0, True), (-1, False)):
        r = rv[ei]
        vc = bm.verts.new(sum((v.co for v in r), Vector()) / len(r))
        for k in range(segs):
            kn = (k + 1) % segs
            bm.faces.new((vc, r[kn], r[k]) if rev else (vc, r[k], r[kn]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("Loft")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("Loft", mesh)
    col.objects.link(obj)
    if subsurf > 0:
        m = obj.modifiers.new("Sub", 'SUBSURF')
        m.levels = subsurf
        m.render_levels = subsurf
    return finalize_piece(obj, bone_name, mat, col)


def add_cylinder_part(col, bone_name, mat, p0_u, p1_u, r0, r1, segs=12):
    p0, p1 = u2b(*p0_u), u2b(*p1_u)
    ax = p1 - p0
    length = max(ax.length, 0.005)
    mid = (p0 + p1) * 0.5
    q = Vector((0, 0, 1)).rotation_difference(ax.normalized())
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r0, radius2=r1, depth=length)
    bmesh.ops.transform(bm, matrix=Matrix.Translation(mid) @ q.to_matrix().to_4x4(), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("Cyl")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("Cyl", mesh)
    col.objects.link(obj)
    return finalize_piece(obj, bone_name, mat, col)


def add_cable(col, bone_name, mat, pts_u, radius=0.011, segs=8):
    pts = [u2b(*p) for p in pts_u]
    bm = bmesh.new()
    rings = []
    prev_n = None
    for idx, p in enumerate(pts):
        t = (pts[1] - pts[0]) if idx == 0 else ((pts[-1] - pts[-2]) if idx == len(pts) - 1 else (pts[idx + 1] - pts[idx - 1]))
        t = t.normalized() if t.length > 1e-6 else Vector((0, 0, 1))
        if prev_n is None:
            ref = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
            n = t.cross(ref).normalized()
        else:
            n = prev_n - t * prev_n.dot(t)
            n = n.normalized() if n.length > 1e-5 else t.cross(Vector((0, 0, 1))).normalized()
        prev_n = n
        b = t.cross(n).normalized()
        rings.append([bm.verts.new(p + (n * math.cos(k / segs * math.tau) + b * math.sin(k / segs * math.tau)) * radius) for k in range(segs)])

    for i in range(len(rings) - 1):
        for k in range(segs):
            kn = (k + 1) % segs
            bm.faces.new((rings[i][k], rings[i][kn], rings[i + 1][kn], rings[i + 1][k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("Cable")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("Cable", mesh)
    col.objects.link(obj)
    return finalize_piece(obj, bone_name, mat, col)


# =============================================================================
# BUILD ATOM-INSPIRED GAME-READY ROBOT IN CLEAN UNITY T-POSE (H = 2.250m)
# =============================================================================
def build_atom_robot_mesh(col, mats):
    """Builds all parts directly in clean T-Pose (Unity space mapped via u2b) with exact Humanoid bone vertex groups."""
    parts = []
    m_st = mats["steel"]
    m_ti = mats["titanium"]
    m_vi = mats["visor"]
    m_ed = mats["led"]

    # ---- 1. HEAD (H = 2.04 .. 2.25m, smooth rounded helmet dome, NO facial features, recessed mesh visor grille!) ----
    # Smooth rounded protective boxing helmet dome
    head_rings = [
        (0, 2.025, 0.000, 0.068, 0.078),
        (0, 2.065, 0.002, 0.092, 0.104),
        (0, 2.120, 0.002, 0.104, 0.118),
        (0, 2.180, 0.000, 0.102, 0.116),
        (0, 2.225, -0.004, 0.074, 0.088),
        (0, 2.250, -0.006, 0.024, 0.030),
    ]
    parts.append(add_lofted_mesh(col, "Head", m_st, head_rings, segs=14, axis='Y', subsurf=1))
    # Sculpted curved helmet brow band & chin frame wrapping around the recessed visor grille
    parts.append(add_curved_plate(col, "Head", m_st, (0, 2.172, 0.002), 0.118, 0.016, 0.042, 195, segs_arc=10, segs_v=2, top_scale=0.96, bot_scale=1.02, bevel_w=0.003))
    parts.append(add_curved_plate(col, "Head", m_st, (0, 2.048, 0.004), 0.108, 0.016, 0.042, 170, segs_arc=8, segs_v=2, top_scale=1.02, bot_scale=0.88, rot_u=(-8, 0, 0), bevel_w=0.003))
    # Recessed dark metallic perforated mesh visor grille across eye/face zone (NO eyes/mouth features!)
    parts.append(add_curved_plate(col, "Head", m_vi, (0, 2.110, 0.014), 0.104, 0.012, 0.092, 140, segs_arc=10, segs_v=3, bulge_r=0.006, bevel_w=0.0, subsurf=1))
    # Bilateral circular ear servo hubs & crown cooling ribs
    for side in (-1.0, 1.0):
        parts.append(add_cylinder_part(col, "Head", m_ti, (side * 0.094, 2.115, 0.0), (side * 0.122, 2.115, 0.0), 0.036, 0.030, segs=12))
    for rx in (-0.036, 0.0, 0.036):
        parts.append(add_cable(col, "Head", m_ti, [(rx, 2.195, 0.088), (rx, 2.244, 0.010), (rx, 2.238, -0.065), (rx, 2.185, -0.108)], radius=0.006, segs=6))

    # ---- 2. EXPOSED MECHANICAL NECK (Endoskeleton column, dual hydraulic pistons & power cables!) ----
    parts.append(add_cylinder_part(col, "Neck", m_ti, (0, 1.91, -0.005), (0, 2.04, 0.0), 0.044, 0.040, segs=10))
    for side in (-1.0, 1.0):
        parts.append(add_cylinder_part(col, "Neck", m_ti, (side * 0.056, 1.90, 0.030), (side * 0.048, 2.03, 0.018), 0.012, 0.010, segs=8))
        parts.append(add_cable(col, "Neck", m_ti, [(side * 0.065, 1.89, -0.030), (side * 0.072, 1.96, -0.048), (side * 0.052, 2.03, -0.025)], radius=0.010, segs=6))

    # ---- 3. TORSO, COLLAR, CHEST ARMOR, ABDOMEN & THIN CYAN LED SEAM STRIPS ----
    # Protective ribbed boxer neck collar + thin Cyan LED collar rim strip!
    parts.append(add_curved_plate(col, "UpperChest", m_ti, (0, 1.925, -0.006), 0.118, 0.020, 0.076, 235, segs_arc=10, segs_v=2, top_scale=0.92, bot_scale=1.08, rot_u=(-10, 180, 0), bevel_w=0.003))
    parts.append(add_curved_plate(col, "UpperChest", m_ed, (0, 1.906, 0.008), 0.106, 0.008, 0.012, 145, segs_arc=10, segs_v=1, bevel_w=0.0, subsurf=0))  # CYAN COLLAR RIM LED!
    # Clavicle yoke frame
    parts.append(add_sculpted_block(col, "UpperChest", m_ti, (0, 1.84, -0.005), (0.46, 0.08, 0.16), top_scale=(0.94, 0.88), bevel_w=0.005, subsurf=0))

    # Left & Right Sculpted Brushed-Steel Pectoral Armor Plates + Lower Rib Plates + Thin Cyan Chest Seam LEDs!
    for side in (-1.0, 1.0):
        # Upper pec plate
        parts.append(add_sculpted_block(col, "UpperChest", m_st, (side * 0.128, 1.735, 0.098), (0.215, 0.165, 0.100), rot_u=(8, side * -14, side * -4), top_scale=(0.96, 0.88), bot_scale=(0.88, 0.90), front_bulge=0.014, bevel_w=0.006))
        # Lower costal plate (leaving crisp horizontal seam!)
        parts.append(add_sculpted_block(col, "Chest", m_st, (side * 0.112, 1.565, 0.090), (0.188, 0.115, 0.088), rot_u=(-8, side * -15, side * 5), top_scale=(0.94, 0.88), bot_scale=(0.78, 0.84), front_bulge=0.010, bevel_w=0.005))
        # Side oblique armor wrap
        parts.append(add_curved_plate(col, "Chest", m_st, (side * 0.045, 1.66, 0.0), 0.172, 0.024, 0.28, 66, segs_arc=6, segs_v=3, top_scale=0.98, bot_scale=0.80, rot_u=(4, side * 54, 0), bevel_w=0.004))
        # THIN CYAN-BLUE LED CHEST SEAM STRIP tucked cleanly between upper pec & lower costal plate!
        parts.append(add_sculpted_block(col, "Chest", m_ed, (side * 0.116, 1.640, 0.132), (0.145, 0.012, 0.014), rot_u=(0, side * -14, side * 4), bevel_w=0.0, subsurf=0))

    # Center sternum cyan LED vertical seam accent + inner chest titanium core
    parts.append(add_sculpted_block(col, "Chest", m_ti, (0, 1.66, 0.00), (0.28, 0.34, 0.19), top_scale=(1.04, 0.96), bot_scale=(0.76, 0.84), bevel_w=0.005, subsurf=0))
    parts.append(add_sculpted_block(col, "UpperChest", m_ed, (0, 1.725, 0.134), (0.016, 0.115, 0.014), bevel_w=0.0, subsurf=0))
    # Rear dorsal back cowl
    parts.append(add_curved_plate(col, "UpperChest", m_st, (0, 1.68, -0.028), 0.168, 0.032, 0.35, 130, segs_arc=8, segs_v=3, top_scale=0.98, bot_scale=0.78, rot_u=(5, 180, 0), bevel_w=0.005))

    # Ribbed athletic abdomen & exposed waist hydraulic pistons (Spine)
    for i in range(3):
        t = i / 2.0
        y = 1.44 - t * 0.16
        r = 0.134 - t * 0.020
        parts.append(add_curved_plate(col, "Spine", m_st, (0, y, -0.004), r, 0.018, 0.056, 175, segs_arc=8, segs_v=2, top_scale=1.04, bot_scale=0.92, rot_u=(-5, 0, 0), bevel_w=0.003))
    parts.append(add_cylinder_part(col, "Spine", m_ti, (0, 1.22, -0.01), (0, 1.50, -0.01), 0.054, 0.058, segs=10))
    for side in (-1.0, 1.0):
        parts.append(add_cylinder_part(col, "Spine", m_ti, (side * 0.115, 1.22, 0.020), (side * 0.135, 1.49, 0.035), 0.016, 0.014, segs=8))
        parts.append(add_cable(col, "Spine", m_ti, [(side * 0.105, 1.24, -0.04), (side * 0.125, 1.36, -0.075), (side * 0.115, 1.48, -0.04)], radius=0.010, segs=6))

    # ---- 4. HIPS & EXPOSED HIP ENDOSKELETON JOINTS ----
    parts.append(add_curved_plate(col, "Hips", m_st, (0, 1.155, -0.004), 0.126, 0.024, 0.115, 210, segs_arc=10, segs_v=2, top_scale=1.02, bot_scale=0.86, bevel_w=0.004))
    parts.append(add_sculpted_block(col, "Hips", m_st, (0, 1.075, 0.016), (0.135, 0.125, 0.155), rot_u=(-12, 0, 0), top_scale=(1.0, 0.94), bot_scale=(0.46, 0.66), bevel_w=0.005))
    # Exposed titanium hip axle & bilateral bearing drums
    parts.append(add_cylinder_part(col, "Hips", m_ti, (-0.19, 1.10, 0.0), (0.19, 1.10, 0.0), 0.044, 0.044, segs=12))

    # ---- 5. T-POSE AGILE BOXING ARMS (Left = Unity -X, Right = Unity +X; Exposed Shoulder/Elbow Joints + Cyan Crevice LEDs!) ----
    for side, pfx in ((-1.0, "Left"), (1.0, "Right")):
        # Exposed Shoulder mechanical servo drum + power cable loop + compact sliding pauldron + thin Cyan shoulder-crevice LED!
        parts.append(add_cylinder_part(col, f"{pfx}Shoulder", m_ti, (side * 0.22, 1.82, -0.048), (side * 0.22, 1.82, 0.048), 0.052, 0.052, segs=12))
        parts.append(add_cable(col, f"{pfx}Shoulder", m_ti, [(side * 0.18, 1.76, -0.04), (side * 0.25, 1.74, -0.07), (side * 0.30, 1.79, -0.04)], radius=0.010, segs=6))
        # Compact curved pauldron hugging top/front/back of shoulder
        parts.append(add_curved_plate(col, f"{pfx}UpperArm", m_st, (side * 0.32, 1.825, 0.0), 0.098, 0.020, 0.165, 175, segs_arc=8, segs_v=3, top_scale=0.84, bot_scale=1.02, rot_u=(0, side * 90, side * -82), bevel_w=0.004))
        # THIN CYAN-BLUE LED SHOULDER CREVICE STRIP tucked beneath pauldron rim!
        parts.append(add_sculpted_block(col, f"{pfx}UpperArm", m_ed, (side * 0.295, 1.815, 0.072), (0.095, 0.012, 0.012), rot_u=(0, 0, side * -12), bevel_w=0.0, subsurf=0))

        # Exposed UpperArm skeletal core + bicep hydraulic piston + sculpted brushed-steel bicep armor shell (X = 0.28..0.66)
        parts.append(add_cylinder_part(col, f"{pfx}UpperArm", m_ti, (side * 0.28, 1.82, 0.0), (side * 0.65, 1.82, 0.0), 0.036, 0.032, segs=10))
        parts.append(add_cylinder_part(col, f"{pfx}UpperArm", m_ti, (side * 0.32, 1.76, -0.035), (side * 0.62, 1.77, -0.035), 0.014, 0.012, segs=8))
        bicep_rings = [
            (side * 0.34, 1.82, 0.0, 0.068, 0.072),
            (side * 0.46, 1.82, 0.0, 0.078, 0.080),
            (side * 0.59, 1.82, 0.0, 0.064, 0.066),
        ]
        parts.append(add_lofted_mesh(col, f"{pfx}UpperArm", m_st, bicep_rings, segs=12, axis='X', subsurf=1))

        # EXPOSED ELBOW MECHANICAL JOINT (servo drum + twin piston struts + braided cable loop at X = 0.66!)
        parts.append(add_cylinder_part(col, f"{pfx}LowerArm", m_ti, (side * 0.66, 1.82, -0.052), (side * 0.66, 1.82, 0.052), 0.044, 0.044, segs=12))
        parts.append(add_cable(col, f"{pfx}LowerArm", m_ti, [(side * 0.60, 1.79, -0.045), (side * 0.66, 1.75, -0.072), (side * 0.72, 1.79, -0.045)], radius=0.009, segs=6))

        # Forearm skeletal frame + sculpted tapered boxing gauntlet (X = 0.68..1.02)
        parts.append(add_cylinder_part(col, f"{pfx}LowerArm", m_ti, (side * 0.66, 1.82, 0.0), (side * 1.02, 1.82, 0.0), 0.034, 0.028, segs=10))
        parts.append(add_cylinder_part(col, f"{pfx}LowerArm", m_ti, (side * 0.70, 1.86, 0.032), (side * 0.98, 1.85, 0.026), 0.012, 0.010, segs=8))
        fore_rings = [
            (side * 0.72, 1.82, 0.0, 0.072, 0.074),
            (side * 0.85, 1.82, 0.0, 0.076, 0.078),
            (side * 0.99, 1.82, 0.0, 0.060, 0.062),
        ]
        parts.append(add_lofted_mesh(col, f"{pfx}LowerArm", m_st, fore_rings, segs=12, axis='X', subsurf=1))

        # Sculpted Padded Boxing Glove (X = 1.00..1.24 along arm axis!)
        glove_rings = [
            (side * 1.00, 1.82, 0.000, 0.068, 0.068),
            (side * 1.05, 1.82, 0.004, 0.092, 0.090),
            (side * 1.12, 1.82, 0.008, 0.104, 0.100),
            (side * 1.19, 1.82, 0.010, 0.092, 0.088),
            (side * 1.24, 1.82, 0.008, 0.042, 0.040),
        ]
        parts.append(add_lofted_mesh(col, f"{pfx}Hand", m_st, glove_rings, segs=12, axis='X', subsurf=1))
        # Tucked padded boxing thumb on anterior +Z side
        parts.append(add_cable(col, f"{pfx}Hand", m_ti, [(side * 1.04, 1.79, 0.072), (side * 1.11, 1.78, 0.082), (side * 1.16, 1.80, 0.062)], radius=0.028, segs=8))

    # ---- 6. ATHLETIC LEGS & GROUNDED STEEL BOXING BOOTS (Z = 0.000 .. 1.10m!) ----
    for side, pfx in ((-1.0, "Left"), (1.0, "Right")):
        lx = side * 0.16
        # Exposed Hip-to-Knee internal titanium femur + quad piston
        parts.append(add_cylinder_part(col, f"{pfx}UpperLeg", m_ti, (lx, 1.10, 0.0), (lx, 0.60, 0.0), 0.044, 0.038, segs=10))
        parts.append(add_cylinder_part(col, f"{pfx}UpperLeg", m_ti, (lx + side * 0.042, 1.07, 0.052), (lx + side * 0.036, 0.64, 0.056), 0.016, 0.014, segs=8))
        # Sculpted 2-piece contoured thigh armor + outer U-stirrup
        parts.append(add_curved_plate(col, f"{pfx}UpperLeg", m_st, (lx, 0.96, 0.004), 0.096, 0.020, 0.175, 290, segs_arc=10, segs_v=3, top_scale=1.04, bot_scale=0.92, bevel_w=0.004))
        parts.append(add_curved_plate(col, f"{pfx}UpperLeg", m_st, (lx, 0.74, 0.002), 0.090, 0.018, 0.185, 280, segs_arc=10, segs_v=3, top_scale=1.00, bot_scale=0.80, bevel_w=0.004))
        parts.append(add_cable(col, f"{pfx}UpperLeg", m_ti, [(lx + side * 0.080, 0.96, 0.0), (lx + side * 0.112, 0.95, 0.0), (lx + side * 0.110, 0.74, 0.0), (lx + side * 0.078, 0.74, 0.0)], radius=0.011, segs=6))

        # Exposed Knee servo hub + sculpted kneecap shield
        parts.append(add_cylinder_part(col, f"{pfx}LowerLeg", m_ti, (lx - 0.072, 0.60, 0.0), (lx + 0.072, 0.60, 0.0), 0.042, 0.042, segs=12))
        parts.append(add_sculpted_block(col, f"{pfx}LowerLeg", m_st, (lx, 0.61, 0.088), (0.104, 0.092, 0.044), rot_u=(-10, 0, 0), top_scale=(0.92, 0.88), bot_scale=(0.82, 0.84), bevel_w=0.005))

        # LowerLeg tibia truss + Achilles pistons + contoured sculpted shin greave
        parts.append(add_cylinder_part(col, f"{pfx}LowerLeg", m_ti, (lx, 0.60, 0.0), (lx, 0.09, 0.0), 0.038, 0.032, segs=10))
        parts.append(add_cylinder_part(col, f"{pfx}LowerLeg", m_ti, (lx, 0.56, -0.056), (lx, 0.10, -0.095), 0.016, 0.014, segs=8))
        parts.append(add_curved_plate(col, f"{pfx}LowerLeg", m_st, (lx, 0.36, 0.004), 0.086, 0.020, 0.37, 275, segs_arc=10, segs_v=4, top_scale=1.08, bot_scale=0.76, ridge_amp=0.008, bevel_w=0.004))

        # Grounded heavy steel boxing boot (Y_min strictly = 0.000!)
        boot_rings = [
            (lx, 0.000,  0.035, 0.088, 0.145),
            (lx, 0.035,  0.038, 0.092, 0.152),
            (lx, 0.072,  0.022, 0.082, 0.118),
            (lx, 0.110, -0.006, 0.068, 0.082),
        ]
        parts.append(add_lofted_mesh(col, f"{pfx}Foot", m_ti, boot_rings, segs=12, axis='Y', subsurf=1))
        parts.append(add_sculpted_block(col, f"{pfx}Toes", m_st, (lx, 0.035, 0.178), (0.148, 0.066, 0.105), top_scale=(0.80, 0.74), bot_scale=(0.98, 0.98), bevel_w=0.005))

    # Join all pieces into ONE clean single-mesh game-ready character!
    bpy.ops.object.select_all(action='DESELECT')
    for p in parts:
        p.select_set(True)
    main = parts[0]
    bpy.context.view_layer.objects.active = main
    bpy.ops.object.join()
    main.name = "AtomHero_Body"
    main.data.name = "AtomHero_Body"

    # Normalize exact height = 2.250m with soles resting at Z = 0.000m!
    bb = [Vector(c) for c in main.bound_box]
    min_z = min(v.z for v in bb)
    max_z = max(v.z for v in bb)
    cur_h = max_z - min_z
    scale_f = TARGET_HEIGHT / cur_h
    bm = bmesh.new()
    bm.from_mesh(main.data)
    for v in bm.verts:
        v.co.z = (v.co.z - min_z) * scale_f
        v.co.x *= scale_f
        v.co.y *= scale_f
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(main.data)
    bm.free()

    # Planar optimization + Shade Smooth by Angle + Weighted Normals + clean Triangulation
    set_active(main)
    dec = main.modifiers.new("PlanarOpt", 'DECIMATE')
    dec.decimate_type = 'DISSOLVE'
    dec.angle_limit = math.radians(5.5)
    bpy.ops.object.modifier_apply(modifier=dec.name)

    try:
        bpy.ops.object.shade_smooth_by_angle(angle=math.radians(36.0))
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

    # Hard safety polycount cap strictly < 25,000 tris (target ~20,000 tris)
    tris = len(main.data.polygons)
    if tris > 23500:
        ratio = 21500.0 / tris
        dc = main.modifiers.new("PolyBudgetCap", 'DECIMATE')
        dc.decimate_type = 'COLLAPSE'
        dc.ratio = ratio
        bpy.ops.object.modifier_apply(modifier=dc.name)

    # Clean Non-Overlapping Smart UV Unwrap (0..1 atlas for 1024x1024 Cycles PBR bake!)
    set_active(main)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.008, correct_aspect=True, scale_to_bounds=True)
    bpy.ops.object.mode_set(mode='OBJECT')

    return main


# =============================================================================
# UNITY HUMANOID ARMATURE (Exact T-Pose Bone Hierarchy)
# =============================================================================
def build_unity_humanoid_armature(col, body_obj):
    arm_data = bpy.data.armatures.new("AtomHero_Armature")
    arm_obj = bpy.data.objects.new("Armature", arm_data)
    col.objects.link(arm_obj)
    set_active(arm_obj)
    bpy.ops.object.mode_set(mode='EDIT')

    eb = arm_data.edit_bones
    bone_specs = [
        # (name, parent, head_u, tail_u)
        ("Hips", None, (0, 1.12, 0), (0, 1.24, 0)),
        ("Spine", "Hips", (0, 1.24, 0), (0, 1.48, 0)),
        ("Chest", "Spine", (0, 1.48, 0), (0, 1.72, 0)),
        ("UpperChest", "Chest", (0, 1.72, 0), (0, 1.92, 0)),
        ("Neck", "UpperChest", (0, 1.92, 0), (0, 2.04, 0)),
        ("Head", "Neck", (0, 2.04, 0), (0, 2.25, 0)),

        # Left Arm (Unity -X -> Blender +X)
        ("LeftShoulder", "UpperChest", (-0.06, 1.84, 0), (-0.28, 1.82, 0)),
        ("LeftUpperArm", "LeftShoulder", (-0.28, 1.82, 0), (-0.66, 1.82, 0)),
        ("LeftLowerArm", "LeftUpperArm", (-0.66, 1.82, 0), (-1.02, 1.82, 0)),
        ("LeftHand", "LeftLowerArm", (-1.02, 1.82, 0), (-1.22, 1.82, 0)),

        # Right Arm (Unity +X -> Blender -X)
        ("RightShoulder", "UpperChest", (0.06, 1.84, 0), (0.28, 1.82, 0)),
        ("RightUpperArm", "RightShoulder", (0.28, 1.82, 0), (0.66, 1.82, 0)),
        ("RightLowerArm", "RightUpperArm", (0.66, 1.82, 0), (1.02, 1.82, 0)),
        ("RightHand", "RightLowerArm", (1.02, 1.82, 0), (1.22, 1.82, 0)),

        # Left Leg (Unity -X)
        ("LeftUpperLeg", "Hips", (-0.16, 1.10, 0), (-0.16, 0.60, 0)),
        ("LeftLowerLeg", "LeftUpperLeg", (-0.16, 0.60, 0), (-0.16, 0.09, 0)),
        ("LeftFoot", "LeftLowerLeg", (-0.16, 0.09, 0), (-0.16, 0.03, 0.14)),
        ("LeftToes", "LeftFoot", (-0.16, 0.03, 0.14), (-0.16, 0.03, 0.23)),

        # Right Leg (Unity +X)
        ("RightUpperLeg", "Hips", (0.16, 1.10, 0), (0.16, 0.60, 0)),
        ("RightLowerLeg", "RightUpperLeg", (0.16, 0.60, 0), (0.16, 0.09, 0)),
        ("RightFoot", "RightLowerLeg", (0.16, 0.09, 0), (0.16, 0.03, 0.14)),
        ("RightToes", "RightFoot", (0.16, 0.03, 0.14), (0.16, 0.03, 0.23)),
    ]

    created = {}
    for bname, pname, h_u, t_u in bone_specs:
        b = eb.new(bname)
        b.head = u2b(*h_u)
        b.tail = u2b(*t_u)
        if pname and pname in created:
            b.parent = created[pname]
        created[bname] = b

    bpy.ops.object.mode_set(mode='OBJECT')

    # Bind body mesh to Armature cleanly using our exact pre-tagged per-bone vertex groups!
    body_obj.parent = arm_obj
    arm_mod = body_obj.modifiers.new("Armature", 'ARMATURE')
    arm_mod.object = arm_obj
    return arm_obj


# =============================================================================
# CYCLES 1024x1024 PBR MAP BAKER (Albedo, Normal, Roughness, MetallicSmoothness, Emission)
# =============================================================================
def bake_pbr_maps(body_obj):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 4
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 4
    scene.render.bake.use_clear = True

    def make_bake_image(name: str, is_data: bool = False):
        img = bpy.data.images.new(name, width=TEX_RES, height=TEX_RES, alpha=True, float_buffer=False)
        img.colorspace_settings.name = 'Non-Color' if is_data else 'sRGB'
        return img

    def set_active_bake_node(img):
        for mat in body_obj.data.materials:
            nt = mat.node_tree
            node = nt.nodes.get("_BakeTarget")
            if node is None:
                node = nt.nodes.new("ShaderNodeTexImage")
                node.name = "_BakeTarget"
            node.image = img
            for n in nt.nodes:
                n.select = False
            node.select = True
            nt.nodes.active = node

    set_active(body_obj)

    # 1. Albedo (Diffuse Color only)
    img_albedo = make_bake_image("AtomHero_Albedo", is_data=False)
    set_active_bake_node(img_albedo)
    scene.render.bake.use_pass_direct = False
    scene.render.bake.use_pass_indirect = False
    scene.render.bake.use_pass_color = True
    bpy.ops.object.bake(type='DIFFUSE')
    img_albedo.filepath_raw = os.path.join(UNITY_TEX_DIR, "AtomHero_Albedo.png")
    img_albedo.file_format = 'PNG'
    img_albedo.save()

    # 2. Normal (Tangent Space OpenGL)
    img_normal = make_bake_image("AtomHero_Normal", is_data=True)
    set_active_bake_node(img_normal)
    scene.render.bake.normal_space = 'TANGENT'
    bpy.ops.object.bake(type='NORMAL')
    img_normal.filepath_raw = os.path.join(UNITY_TEX_DIR, "AtomHero_Normal.png")
    img_normal.file_format = 'PNG'
    img_normal.save()

    # 3. Roughness
    img_rough = make_bake_image("AtomHero_Roughness", is_data=True)
    set_active_bake_node(img_rough)
    bpy.ops.object.bake(type='ROUGHNESS')
    img_rough.filepath_raw = os.path.join(UNITY_TEX_DIR, "AtomHero_Roughness.png")
    img_rough.file_format = 'PNG'
    img_rough.save()

    # 4. Emission (Thin Cyan-Blue LED strips!)
    img_emit = make_bake_image("AtomHero_Emission", is_data=False)
    set_active_bake_node(img_emit)
    bpy.ops.object.bake(type='EMIT')
    img_emit.filepath_raw = os.path.join(UNITY_TEX_DIR, "AtomHero_Emission.png")
    img_emit.file_format = 'PNG'
    img_emit.save()

    # 5. Metallic pass (route Metallic -> Emission temporarily to bake exact procedural Metallic cleanly!)
    saved_links = []
    for mat in body_obj.data.materials:
        nt = mat.node_tree
        bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
        out = next((n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'), None)
        if not bsdf or not out:
            continue
        em = nt.nodes.new("ShaderNodeEmission")
        em.name = "_TmpMetEmit"
        met_in = bsdf.inputs["Metallic"]
        if met_in.is_linked:
            nt.links.new(met_in.links[0].from_socket, em.inputs["Color"])
        else:
            v = met_in.default_value
            em.inputs["Color"].default_value = (v, v, v, 1.0)
        orig_src = out.inputs["Surface"].links[0].from_socket
        saved_links.append((nt, out, orig_src, em))
        nt.links.new(em.outputs["Emission"], out.inputs["Surface"])

    img_met = make_bake_image("_TmpMetallic", is_data=True)
    set_active_bake_node(img_met)
    bpy.ops.object.bake(type='EMIT')

    # Restore original shader links & clean temp nodes
    for nt, out, orig_src, em in saved_links:
        nt.links.new(orig_src, out.inputs["Surface"])
        nt.nodes.remove(em)
    for mat in body_obj.data.materials:
        n = mat.node_tree.nodes.get("_BakeTarget")
        if n:
            mat.node_tree.nodes.remove(n)

    # Pack Unity URP/Lit MetallicSmoothness.png via fast numpy (R = Metallic, A = 1 - Roughness normalized for _Smoothness=0.48)
    met_px = np.empty(TEX_RES * TEX_RES * 4, dtype=np.float32)
    rgh_px = np.empty(TEX_RES * TEX_RES * 4, dtype=np.float32)
    img_met.pixels.foreach_get(met_px)
    img_rough.pixels.foreach_get(rgh_px)

    met_r = met_px[0::4]
    rgh_r = rgh_px[0::4]
    # True smoothness (1 - roughness) is ~0.37..0.54; store relative micro-variation (0.85..1.00) in A so URP _Smoothness=0.48 yields exact 0.41..0.48!
    smooth_a = np.clip(1.0 - (rgh_r - 0.45) * 0.75, 0.84, 1.00)

    packed = np.empty(TEX_RES * TEX_RES * 4, dtype=np.float32)
    packed[0::4] = np.clip(met_r, 0.0, 1.0)
    packed[1::4] = np.clip(met_r, 0.0, 1.0)
    packed[2::4] = np.clip(met_r, 0.0, 1.0)
    packed[3::4] = smooth_a

    img_ms = make_bake_image("AtomHero_MetallicSmoothness", is_data=True)
    img_ms.pixels.foreach_set(packed)
    img_ms.filepath_raw = os.path.join(UNITY_TEX_DIR, "AtomHero_MetallicSmoothness.png")
    img_ms.file_format = 'PNG'
    img_ms.save()

    bpy.data.images.remove(img_met)
    print("  [BAKED 5 PBR MAPS @ 1024x1024] Albedo, Normal, Roughness, MetallicSmoothness, Emission")


def main():
    ensure_dirs()
    clear_scene()

    col = bpy.context.scene.collection
    mats = create_materials()
    body = build_atom_robot_mesh(col, mats)
    arm = build_unity_humanoid_armature(col, body)

    # Collapse to single unified UV-baked material slot AFTER baking so Unity gets 1 single draw call!
    bake_pbr_maps(body)

    # Create clean single baked preview material on the mesh
    mat_baked = bpy.data.materials.new("Mat_AtomHero_Baked")
    body.data.materials.clear()
    body.data.materials.append(mat_baked)

    # Compute final exact stats
    bb = [Vector(c) for c in body.bound_box]
    min_z = min(v.z for v in bb)
    max_z = max(v.z for v in bb)
    min_x = min(v.x for v in bb)
    max_x = max(v.x for v in bb)
    tri_count = sum(max(1, len(p.vertices) - 2) for p in body.data.polygons)
    bone_count = len(arm.data.bones)
    print(f"\n================ AtomHero Game-Ready (Blender 5.3) ================")
    print(f"  Tris={tri_count} (<25000: {tri_count < 25000}) | Bones={bone_count} | Height={max_z - min_z:.3f}m (Z={min_z:.3f}..{max_z:.3f}) | SpanX={max_x - min_x:.3f}m")

    # Export clean Unity Humanoid FBX (Armature + Skinned Mesh, use_mesh_modifiers=False, add_leaf_bones=False!)
    fbx_path = os.path.join(UNITY_MODELS_DIR, "AtomHero_Rigged.fbx")
    bpy.ops.object.select_all(action='DESELECT')
    arm.select_set(True)
    body.select_set(True)
    bpy.context.view_layer.objects.active = arm

    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=True,
        object_types={'ARMATURE', 'MESH'},
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        use_space_transform=True,
        bake_space_transform=False,
        add_leaf_bones=False,
        use_mesh_modifiers=False,
        mesh_smooth_type='FACE',
        use_tspace=True,
        axis_forward='-Z',
        axis_up='Y',
    )
    print(f"  [EXPORTED FBX] {fbx_path} ({os.path.getsize(fbx_path):,} bytes)")

    blend_path = os.path.join(BLENDER_TOOLS_DIR, "AtomHero_GameReady.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"  [SAVED BLEND]  {blend_path} ({os.path.getsize(blend_path):,} bytes)")
    print("WAVE 8 BLENDER BUILD COMPLETE!")


if __name__ == "__main__":
    main()

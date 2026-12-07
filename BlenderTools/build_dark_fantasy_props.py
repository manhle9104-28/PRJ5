import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector

OUT_DIR = r"C:\PRJ5\Steelbond\Assets\Steelbond\Models\DarkFantasy"
TEX_DIR = os.path.join(OUT_DIR, "Textures")
BLEND_PATH = r"C:\PRJ5\Steelbond\BlenderTools\DarkFantasy_Sanctuary.blend"
FBX_PATH = os.path.join(OUT_DIR, "DarkFantasy_MonolithPillar.fbx")

os.makedirs(TEX_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def create_3layer_pbr_material(name, base_col_a, base_col_b, crevice_moss_strength, base_rough_min, base_rough_max, metallic_val, noise_scale, bump_strength):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nodes = nt.nodes
    links = nt.links
    nodes.clear()

    out = nodes.new("ShaderNodeOutputMaterial")
    out.location = (800, 0)

    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.location = (450, 0)
    bsdf.inputs["Metallic"].default_value = metallic_val
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    # Texture coordinates (Object space for seamless 3D procedural relief)
    texcoord = nodes.new("ShaderNodeTexCoord")
    texcoord.location = (-950, 0)

    # Layer 1: Base weathered material (multi-scale noise + Voronoi fractures/grain)
    noise_macro = nodes.new("ShaderNodeTexNoise")
    noise_macro.location = (-680, 260)
    noise_macro.inputs["Scale"].default_value = noise_scale
    noise_macro.inputs["Detail"].default_value = 8.0
    noise_macro.inputs["Roughness"].default_value = 0.65
    links.new(texcoord.outputs["Object"], noise_macro.inputs["Vector"])

    voronoi = nodes.new("ShaderNodeTexVoronoi")
    voronoi.location = (-680, 20)
    voronoi.feature = 'DISTANCE_TO_EDGE'
    voronoi.inputs["Scale"].default_value = noise_scale * 1.4
    links.new(texcoord.outputs["Object"], voronoi.inputs["Vector"])

    mix_base = nodes.new("ShaderNodeMix")
    mix_base.data_type = 'RGBA'
    mix_base.location = (-360, 220)
    mix_base.inputs["A"].default_value = (*base_col_a, 1.0)
    mix_base.inputs["B"].default_value = (*base_col_b, 1.0)
    links.new(noise_macro.outputs["Fac"], mix_base.inputs["Factor"])

    # Darken fine fracture lines from Voronoi edge distance
    crack_ramp = nodes.new("ShaderNodeValToRGB")
    crack_ramp.location = (-400, 20)
    crack_ramp.color_ramp.elements[0].position = 0.0
    crack_ramp.color_ramp.elements[0].color = (0.18, 0.18, 0.18, 1.0)
    crack_ramp.color_ramp.elements[1].position = 0.12
    crack_ramp.color_ramp.elements[1].color = (1.0, 1.0, 1.0, 1.0)
    links.new(voronoi.outputs["Distance"], crack_ramp.inputs["Fac"])

    mul_cracks = nodes.new("ShaderNodeMix")
    mul_cracks.data_type = 'RGBA'
    mul_cracks.blend_type = 'MULTIPLY'
    mul_cracks.location = (-160, 200)
    mul_cracks.inputs["Factor"].default_value = 0.72
    links.new(mix_base.outputs["Result"], mul_cracks.inputs["A"])
    links.new(crack_ramp.outputs["Color"], mul_cracks.inputs["B"])

    # Layer 2: Automatic Crevice Moss (#283A22) & Dust/Soot via AO + Geometry Pointiness
    ao_node = nodes.new("ShaderNodeAmbientOcclusion")
    ao_node.location = (-680, -240)
    ao_node.samples = 8
    ao_node.only_local = True
    ao_node.inputs["Distance"].default_value = 0.42

    geom_node = nodes.new("ShaderNodeNewGeometry")
    geom_node.location = (-680, -440)

    point_ramp = nodes.new("ShaderNodeValToRGB")
    point_ramp.location = (-440, -420)
    point_ramp.color_ramp.elements[0].position = 0.44
    point_ramp.color_ramp.elements[0].color = (1.0, 1.0, 1.0, 1.0)
    point_ramp.color_ramp.elements[1].position = 0.53
    point_ramp.color_ramp.elements[1].color = (0.0, 0.0, 0.0, 1.0)
    links.new(geom_node.outputs["Pointiness"], point_ramp.inputs["Fac"])

    ao_invert = nodes.new("ShaderNodeMath")
    ao_invert.operation = 'SUBTRACT'
    ao_invert.location = (-440, -240)
    ao_invert.inputs[0].default_value = 1.0
    links.new(ao_node.outputs["AO"], ao_invert.inputs[1])

    crevice_combine = nodes.new("ShaderNodeMath")
    crevice_combine.operation = 'MAXIMUM'
    crevice_combine.use_clamp = True
    crevice_combine.location = (-200, -280)
    links.new(ao_invert.outputs["Value"], crevice_combine.inputs[0])
    links.new(point_ramp.outputs["Color"], crevice_combine.inputs[1])

    moss_factor = nodes.new("ShaderNodeMath")
    moss_factor.operation = 'MULTIPLY'
    moss_factor.use_clamp = True
    moss_factor.location = (-20, -240)
    moss_factor.inputs[1].default_value = crevice_moss_strength
    links.new(crevice_combine.outputs["Value"], moss_factor.inputs[0])

    # Damp moss (#283A22 linear) + dark dust blend in crevices
    mix_moss = nodes.new("ShaderNodeMix")
    mix_moss.data_type = 'RGBA'
    mix_moss.location = (180, 160)
    mix_moss.inputs["B"].default_value = (0.022, 0.044, 0.017, 1.0)
    links.new(moss_factor.outputs["Value"], mix_moss.inputs["Factor"])
    links.new(mul_cracks.outputs["Result"], mix_moss.inputs["A"])
    links.new(mix_moss.outputs["Result"], bsdf.inputs["Base Color"])

    # Layer 3: Multi-scale Micro-Roughness Variation (subtle wet/dry sheen in crevices & bevels)
    noise_micro = nodes.new("ShaderNodeTexNoise")
    noise_micro.location = (-680, -640)
    noise_micro.inputs["Scale"].default_value = noise_scale * 7.5
    noise_micro.inputs["Detail"].default_value = 10.0
    noise_micro.inputs["Roughness"].default_value = 0.72
    links.new(texcoord.outputs["Object"], noise_micro.inputs["Vector"])

    rough_map = nodes.new("ShaderNodeMapRange")
    rough_map.location = (-160, -560)
    rough_map.inputs["To Min"].default_value = base_rough_min
    rough_map.inputs["To Max"].default_value = base_rough_max
    links.new(noise_micro.outputs["Fac"], rough_map.inputs["Value"])

    # Dampen crevices slightly for glossy wet moss/moisture variation
    rough_damp = nodes.new("ShaderNodeMix")
    rough_damp.data_type = 'FLOAT'
    rough_damp.location = (180, -340)
    rough_damp.inputs["B"].default_value = max(0.32, base_rough_min - 0.14)
    links.new(moss_factor.outputs["Value"], rough_damp.inputs["Factor"])
    links.new(rough_map.outputs["Result"], rough_damp.inputs["A"])
    links.new(rough_damp.outputs["Result"], bsdf.inputs["Roughness"])

    # High-frequency procedural bump for crisp Cycles Normal map bake
    bump = nodes.new("ShaderNodeBump")
    bump.location = (220, -520)
    bump.inputs["Strength"].default_value = bump_strength
    bump.inputs["Distance"].default_value = 0.025
    bump_mix = nodes.new("ShaderNodeMath")
    bump_mix.operation = 'MULTIPLY'
    bump_mix.location = (0, -560)
    links.new(crack_ramp.outputs["Color"], bump_mix.inputs[0])
    links.new(noise_micro.outputs["Fac"], bump_mix.inputs[1])
    links.new(bump_mix.outputs["Value"], bump.inputs["Height"])
    links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

    return mat


def build_stone_monolith(mat_stone):
    mesh = bpy.data.meshes.new("StoneMonolithMesh")
    obj = bpy.data.objects.new("StoneMonolith", mesh)
    bpy.context.collection.objects.link(obj)
    bm = bmesh.new()

    # Stacked temple monolith profile (plinth -> notched rune shaft -> weathered capital)
    sections = [
        (0.00, 0.56, 0.56),
        (0.42, 0.54, 0.54),
        (0.48, 0.44, 0.44),
        (1.15, 0.41, 0.41),
        (1.25, 0.36, 0.36),  # carved rune recess band 1
        (1.38, 0.40, 0.40),
        (2.45, 0.37, 0.37),
        (2.55, 0.32, 0.32),  # carved rune recess band 2
        (2.68, 0.36, 0.36),
        (3.65, 0.34, 0.34),
        (3.78, 0.49, 0.49),  # temple capital overhang
        (4.18, 0.46, 0.46),
        (4.32, 0.35, 0.35),
    ]

    rings = []
    for z, rx, ry in sections:
        # Chamfered 8-sided temple cross-section
        pts = [
            ( rx,  ry * 0.52), ( rx * 0.52,  ry),
            (-rx * 0.52,  ry), (-rx,  ry * 0.52),
            (-rx, -ry * 0.52), (-rx * 0.52, -ry),
            ( rx * 0.52, -ry), ( rx, -ry * 0.52),
        ]
        ring = [bm.verts.new((px, py, z)) for px, py in pts]
        rings.append(ring)

    for r_idx in range(len(rings) - 1):
        r0 = rings[r_idx]
        r1 = rings[r_idx + 1]
        n = len(r0)
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((r0[i], r0[j], r1[j], r1[i]))

    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])

    # Crease horizontal architectural ledges slightly so SubSurf keeps carved Gothic relief crisp
    crease_layer = bm.edges.layers.float.new("crease_edge")
    for e in bm.edges:
        dz = abs(e.verts[0].co.z - e.verts[1].co.z)
        if dz < 0.01:
            e[crease_layer] = 0.55

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()

    for p in mesh.polygons:
        p.use_smooth = True

    obj.data.materials.append(mat_stone)

    # Mandatory SUBSURF (level 2) + DISPLACE modifier for real 3D carved rock-fracture silhouette relief
    sub = obj.modifiers.new("SubSurf", 'SUBSURF')
    sub.levels = 2
    sub.render_levels = 2

    tex = bpy.data.textures.new("RockFractureDisplace", type='CLOUDS')
    tex.noise_scale = 0.38
    tex.noise_depth = 4
    disp = obj.modifiers.new("StoneReliefDisplace", 'DISPLACE')
    disp.texture = tex
    disp.texture_coords = 'OBJECT'
    disp.strength = 0.048
    disp.mid_level = 0.5

    return obj


def build_aged_timber_brace(mat_wood, mat_iron):
    objs = []
    # Heavy crossbeam arm protruding forward (+Y in Blender -> -Z in Unity) for banner hanging
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0.0, 0.56, 3.46))
    beam = bpy.context.active_object
    beam.name = "TimberCrossBeam"
    beam.scale = (0.16, 0.92, 0.16)
    bpy.ops.object.transform_apply(scale=True)
    b_sub = beam.modifiers.new("SubSurf", 'SUBSURF')
    b_sub.levels = 1
    b_sub.render_levels = 1
    w_tex = bpy.data.textures.new("WoodGrainDisplace", type='WOOD')
    w_tex.noise_scale = 0.18
    b_disp = beam.modifiers.new("WoodDisplace", 'DISPLACE')
    b_disp.texture = w_tex
    b_disp.strength = 0.012
    beam.data.materials.append(mat_wood)
    objs.append(beam)

    # Angled diagonal oak knee brace supporting the crossbeam
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0.0, 0.48, 3.04))
    strut = bpy.context.active_object
    strut.name = "TimberKneeBrace"
    strut.scale = (0.12, 0.72, 0.12)
    strut.rotation_euler = (math.radians(-42.0), 0.0, 0.0)
    bpy.ops.object.transform_apply(rotation=True, scale=True)
    strut.data.materials.append(mat_wood)
    objs.append(strut)

    # Forged dark iron clamping collar wrapping the monolith around Z = 3.46m
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0.0, 0.0, 3.46))
    collar = bpy.context.active_object
    collar.name = "IronClampCollar"
    collar.scale = (0.76, 0.76, 0.14)
    bpy.ops.object.transform_apply(scale=True)
    bev = collar.modifiers.new("Bevel", 'BEVEL')
    bev.width = 0.018
    bev.segments = 2
    collar.data.materials.append(mat_iron)
    objs.append(collar)

    return objs


def build_banner_cloth(mat_cloth):
    mesh = bpy.data.meshes.new("BannerClothMesh")
    obj = bpy.data.objects.new("BannerCloth", mesh)
    bpy.context.collection.objects.link(obj)
    bm = bmesh.new()

    cols = 10
    rows = 18
    w = 0.62
    top_z = 3.38
    bot_z = 1.12
    y_base = 0.76

    grid = []
    for r in range(rows + 1):
        v_frac = r / rows
        z = top_z * (1.0 - v_frac) + bot_z * v_frac
        row_verts = []
        for c in range(cols + 1):
            u_frac = c / cols
            x = (u_frac - 0.5) * w
            # Natural hanging wave folds + tattered V-notched hem at bottom
            fold = math.sin(u_frac * math.pi * 3.0 + v_frac * 2.2) * 0.045 * v_frac
            sway = math.sin(v_frac * math.pi * 1.4) * 0.055
            hem_notch = -0.22 * (1.0 - abs(u_frac - 0.5) * 2.0) if r == rows else 0.0
            row_verts.append(bm.verts.new((x, y_base + fold + sway, z + hem_notch)))
        grid.append(row_verts)

    for r in range(rows):
        for c in range(cols):
            bm.faces.new((grid[r][c], grid[r][c + 1], grid[r + 1][c + 1], grid[r + 1][c]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()

    for p in mesh.polygons:
        p.use_smooth = True

    solid = obj.modifiers.new("ClothThickness", 'SOLIDIFY')
    solid.thickness = 0.018
    obj.data.materials.append(mat_cloth)
    return obj


def bake_pass_to_image(obj, img_name, size, bake_type, is_data=True, pass_filter=None):
    img = bpy.data.images.new(img_name, width=size, height=size, alpha=False, float_buffer=False)
    img.colorspace_settings.name = 'Non-Color' if is_data else 'sRGB'

    # Set active bake target Image Texture node on every material slot
    tex_nodes = []
    for mat in obj.data.materials:
        nt = mat.node_tree
        node = nt.nodes.new("ShaderNodeTexImage")
        node.image = img
        node.location = (800, -350)
        for n in nt.nodes:
            n.select = False
        node.select = True
        nt.nodes.active = node
        tex_nodes.append((nt, node))

    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    kwargs = {'type': bake_type, 'margin': 8}
    if pass_filter is not None:
        kwargs['pass_filter'] = pass_filter
    if bake_type == 'NORMAL':
        kwargs['normal_space'] = 'TANGENT'
        kwargs['normal_r'] = 'POS_X'
        kwargs['normal_g'] = 'POS_Y'
        kwargs['normal_b'] = 'POS_Z'

    bpy.ops.object.bake(**kwargs)

    for nt, node in tex_nodes:
        nt.nodes.remove(node)

    return img


def bake_metallic_via_emit(obj, size):
    saved_links = []
    temp_nodes = []
    for mat in obj.data.materials:
        nt = mat.node_tree
        out = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL')
        bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
        met_val = bsdf.inputs["Metallic"].default_value
        for lk in list(out.inputs["Surface"].links):
            saved_links.append((nt, lk.from_socket, out.inputs["Surface"]))
            nt.links.remove(lk)
        em = nt.nodes.new("ShaderNodeEmission")
        em.inputs["Color"].default_value = (met_val, met_val, met_val, 1.0)
        nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
        temp_nodes.append((nt, em))

    img = bake_pass_to_image(obj, "TempMetallic", size, 'EMIT', is_data=True)

    for nt, em in temp_nodes:
        nt.nodes.remove(em)
    for nt, from_sock, to_sock in saved_links:
        nt.links.new(from_sock, to_sock)

    return img


def main():
    clear_scene()
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 12
    scene.cycles.use_denoising = False

    # 3-Layer PBR materials (Base -> Crevice AO/Pointiness Moss & Grime -> Micro-Roughness)
    mat_stone = create_3layer_pbr_material(
        "Mat_DF_AncientStone",
        base_col_a=(0.085, 0.095, 0.112),
        base_col_b=(0.040, 0.046, 0.058),
        crevice_moss_strength=0.88,
        base_rough_min=0.58,
        base_rough_max=0.88,
        metallic_val=0.04,
        noise_scale=4.2,
        bump_strength=0.65,
    )
    mat_wood = create_3layer_pbr_material(
        "Mat_DF_AgedTimber",
        base_col_a=(0.062, 0.040, 0.024),
        base_col_b=(0.025, 0.016, 0.010),
        crevice_moss_strength=0.65,
        base_rough_min=0.62,
        base_rough_max=0.90,
        metallic_val=0.02,
        noise_scale=8.5,
        bump_strength=0.55,
    )
    mat_iron = create_3layer_pbr_material(
        "Mat_DF_ForgedIron",
        base_col_a=(0.095, 0.102, 0.115),
        base_col_b=(0.042, 0.046, 0.052),
        crevice_moss_strength=0.35,
        base_rough_min=0.36,
        base_rough_max=0.62,
        metallic_val=0.84,
        noise_scale=11.0,
        bump_strength=0.35,
    )
    mat_cloth = create_3layer_pbr_material(
        "Mat_DF_BattleBanner",
        base_col_a=(0.135, 0.028, 0.026),
        base_col_b=(0.055, 0.016, 0.018),
        crevice_moss_strength=0.45,
        base_rough_min=0.80,
        base_rough_max=0.96,
        metallic_val=0.0,
        noise_scale=16.0,
        bump_strength=0.40,
    )

    stone = build_stone_monolith(mat_stone)
    timbers = build_aged_timber_brace(mat_wood, mat_iron)
    banner = build_banner_cloth(mat_cloth)

    # Save .blend with live procedural modifiers intact BEFORE collapsing for FBX/Bake
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)

    # Collapse modifiers into clean unified mesh and Smart UV Project for 2K baking
    all_parts = [stone] + timbers + [banner]
    bpy.ops.object.select_all(action='DESELECT')
    for o in all_parts:
        o.select_set(True)
    bpy.context.view_layer.objects.active = stone
    bpy.ops.object.convert(target='MESH')
    bpy.ops.object.join()

    hero = bpy.context.active_object
    hero.name = "DarkFantasy_MonolithPillar"
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.008)
    bpy.ops.object.mode_set(mode='OBJECT')

    tri_count = sum(len(p.vertices) - 2 for p in hero.data.polygons)
    print(f"[DarkFantasy] Hero mesh tris={tri_count}, mats={len(hero.data.materials)}")

    # Cycles-bake 2K (2048x2048) PBR maps
    size = 2048
    img_albedo = bake_pass_to_image(hero, "DarkFantasy_Albedo", size, 'DIFFUSE', is_data=False, pass_filter={'COLOR'})
    albedo_path = os.path.join(TEX_DIR, "DarkFantasy_Albedo.png")
    img_albedo.filepath_raw = albedo_path
    img_albedo.file_format = 'PNG'
    img_albedo.save()

    img_normal = bake_pass_to_image(hero, "DarkFantasy_Normal_OpenGL", size, 'NORMAL', is_data=True)
    normal_path = os.path.join(TEX_DIR, "DarkFantasy_Normal_OpenGL.png")
    img_normal.filepath_raw = normal_path
    img_normal.file_format = 'PNG'
    img_normal.save()

    img_ao = bake_pass_to_image(hero, "TempAO", size, 'AO', is_data=True)
    img_rough = bake_pass_to_image(hero, "TempRough", size, 'ROUGHNESS', is_data=True)
    img_met = bake_metallic_via_emit(hero, size)

    # Pack RGBA MaskMap (R=Metallic, G=AO, B=Detail/MicroVar, A=Smoothness) via fast NumPy
    met_arr = np.array(img_met.pixels[:], dtype=np.float32).reshape(size, size, 4)[:, :, 0]
    ao_arr = np.array(img_ao.pixels[:], dtype=np.float32).reshape(size, size, 4)[:, :, 0]
    rough_arr = np.array(img_rough.pixels[:], dtype=np.float32).reshape(size, size, 4)[:, :, 0]
    smooth_arr = np.clip(1.0 - rough_arr, 0.06, 0.72)
    detail_arr = np.clip(0.5 + (rough_arr - np.mean(rough_arr)) * 2.5, 0.0, 1.0)

    mask_rgba = np.stack([met_arr, ao_arr, detail_arr, smooth_arr], axis=-1).ravel()
    img_mask = bpy.data.images.new("DarkFantasy_MaskMap", width=size, height=size, alpha=True)
    img_mask.colorspace_settings.name = 'Non-Color'
    img_mask.pixels.foreach_set(mask_rgba)
    mask_path = os.path.join(TEX_DIR, "DarkFantasy_MaskMap.png")
    img_mask.filepath_raw = mask_path
    img_mask.file_format = 'PNG'
    img_mask.save()

    # Export clean triangulated FBX for Unity 6 URP
    bpy.ops.object.select_all(action='DESELECT')
    hero.select_set(True)
    bpy.context.view_layer.objects.active = hero
    bpy.ops.export_scene.fbx(
        filepath=FBX_PATH,
        use_selection=True,
        axis_forward='-Z',
        axis_up='Y',
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=True,
        use_mesh_modifiers=True,
        mesh_smooth_type='FACE',
        use_tspace=True,
        use_triangles=True,
    )
    print(f"[DarkFantasy] Exported FBX={FBX_PATH}, Albedo={albedo_path}, Normal={normal_path}, MaskMap={mask_path}")


if __name__ == "__main__":
    main()

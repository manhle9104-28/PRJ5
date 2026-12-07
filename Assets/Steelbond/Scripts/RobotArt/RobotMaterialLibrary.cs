using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Steelbond.RobotArt
{
    public enum RobotMaterialId
    {
        IroncladArmorGunmetal = 0,
        IroncladArmorCobalt = 1,
        IroncladHazardYellow = 2,
        IroncladVisorCoreCyan = 3,

        ObsidianArmorCarbon = 4,
        ObsidianArmorGraphite = 5,
        ObsidianGoldAnodized = 6,
        ObsidianEndoDarkSteel = 7,
        ObsidianOpticCrimson = 8,
        ObsidianCoreAmber = 9,

        EndoTitanium = 10,
        EndoHydraulicChrome = 11,
        EndoCopperCoil = 12,
        EndoBraidedCable = 13,
        IroncladDecal04 = 14,
        ObsidianDecalIX = 15,
        DarkMachinedAlloy = 16,
        IroncladFaceMesh = 17,
        ObsidianWarmSeamAmber = 18,
        ShogunArmorIndigo = 19,
        ShogunGoldAccent = 20,
        ShogunCalligraphy = 21,
        ShogunAmberGlow = 22
    }

    /// <summary>
    /// Creates, configures, and persists all custom URP 17.6 PBR robot materials
    /// matching the exact hex color & surface specs in ROBOT_DESIGN_BIBLE.md.
    /// </summary>
    public static class RobotMaterialLibrary
    {
        public const string MaterialsFolder = "Assets/Steelbond/Materials";

        private const string ShaderArmor = "Steelbond/RobotArmor";
        private const string ShaderCore = "Steelbond/ReactorCore";
        private const string ShaderHydraulic = "Steelbond/HydraulicMetal";

        private static readonly Dictionary<RobotMaterialId, Material> RuntimeCache = new Dictionary<RobotMaterialId, Material>();
        private static readonly Dictionary<PbrTextureSetId, BakedPbrTextureSet> TextureCache = new Dictionary<PbrTextureSetId, BakedPbrTextureSet>();

        public static string GetMaterialName(RobotMaterialId id)
        {
            switch (id)
            {
                case RobotMaterialId.IroncladArmorGunmetal: return "Mat_Ironclad_ArmorGunmetal";
                case RobotMaterialId.IroncladArmorCobalt:   return "Mat_Ironclad_ArmorCobalt";
                case RobotMaterialId.IroncladHazardYellow:  return "Mat_Ironclad_HazardYellow";
                case RobotMaterialId.IroncladVisorCoreCyan: return "Mat_Ironclad_VisorCoreCyan";
                case RobotMaterialId.ObsidianArmorCarbon:   return "Mat_Obsidian_ArmorCarbon";
                case RobotMaterialId.ObsidianArmorGraphite: return "Mat_Obsidian_ArmorGraphite";
                case RobotMaterialId.ObsidianGoldAnodized:  return "Mat_Obsidian_GoldAnodized";
                case RobotMaterialId.ObsidianEndoDarkSteel: return "Mat_Obsidian_EndoDarkSteel";
                case RobotMaterialId.ObsidianOpticCrimson:  return "Mat_Obsidian_OpticCrimson";
                case RobotMaterialId.ObsidianCoreAmber:     return "Mat_Obsidian_CoreAmber";
                case RobotMaterialId.EndoTitanium:          return "Mat_Endo_Titanium";
                case RobotMaterialId.EndoHydraulicChrome:   return "Mat_Endo_HydraulicChrome";
                case RobotMaterialId.EndoCopperCoil:        return "Mat_Endo_CopperCoil";
                case RobotMaterialId.EndoBraidedCable:      return "Mat_Endo_BraidedCable";
                case RobotMaterialId.IroncladDecal04:       return "Mat_Ironclad_Decal04";
                case RobotMaterialId.ObsidianDecalIX:       return "Mat_Obsidian_DecalIX";
                case RobotMaterialId.DarkMachinedAlloy:     return "Mat_DarkMachinedAlloy";
                case RobotMaterialId.IroncladFaceMesh:      return "Mat_Ironclad_FaceMesh";
                case RobotMaterialId.ObsidianWarmSeamAmber: return "Mat_Obsidian_WarmSeamAmber";
                case RobotMaterialId.ShogunArmorIndigo:     return "Mat_Shogun_Indigo";
                case RobotMaterialId.ShogunGoldAccent:      return "Mat_Shogun_GoldAccent";
                case RobotMaterialId.ShogunCalligraphy:     return "Mat_Shogun_Calligraphy";
                case RobotMaterialId.ShogunAmberGlow:       return "Mat_Shogun_AmberGlow";
                default: return "Mat_Endo_Titanium";
            }
        }

        public static Material GetOrCreateMaterial(RobotMaterialId id)
        {
            if (RuntimeCache.TryGetValue(id, out var cached) && cached != null)
                return cached;

#if UNITY_EDITOR
            string path = $"{MaterialsFolder}/{GetMaterialName(id)}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                RuntimeCache[id] = existing;
                return existing;
            }
#endif
            Material built = CreateMaterialInstance(id, useEditorTextures: false);
            RuntimeCache[id] = built;
            return built;
        }

#if UNITY_EDITOR
        public static Dictionary<RobotMaterialId, Material> BakeAllMaterialsToAssets(bool rebakeTextures = false)
        {
            EnsureFolder(MaterialsFolder);
            RuntimeCache.Clear();
            TextureCache.Clear();

            var texValues = (PbrTextureSetId[])Enum.GetValues(typeof(PbrTextureSetId));
            for (int i = 0; i < texValues.Length; i++)
            {
                TextureCache[texValues[i]] = rebakeTextures
                    ? ProceduralPbrTextureBaker.BakeAndImportSet(texValues[i])
                    : ProceduralPbrTextureBaker.LoadExistingOrBake(texValues[i]);
            }

            var result = new Dictionary<RobotMaterialId, Material>();
            var matValues = (RobotMaterialId[])Enum.GetValues(typeof(RobotMaterialId));
            for (int i = 0; i < matValues.Length; i++)
            {
                RobotMaterialId id = matValues[i];
                string assetPath = $"{MaterialsFolder}/{GetMaterialName(id)}.mat";
                Material fresh = CreateMaterialInstance(id, useEditorTextures: true);

                Material existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
                if (existing != null)
                {
                    // Preserve Wave 8 Universal Render Pipeline/Lit calibration on Ironclad materials if already upgraded
                    bool keepUrpLit = existing.shader != null && existing.shader.name == "Universal Render Pipeline/Lit"
                        && (id == RobotMaterialId.IroncladArmorGunmetal || id == RobotMaterialId.IroncladArmorCobalt || id == RobotMaterialId.IroncladVisorCoreCyan);
                    if (!keepUrpLit)
                    {
                        existing.shader = fresh.shader;
                        existing.CopyPropertiesFromMaterial(fresh);
                        existing.enableInstancing = true;
                        EditorUtility.SetDirty(existing);
                    }
                    UnityEngine.Object.DestroyImmediate(fresh);
                    result[id] = existing;
                    RuntimeCache[id] = existing;
                }
                else
                {
                    fresh.enableInstancing = true;
                    AssetDatabase.CreateAsset(fresh, assetPath);
                    result[id] = fresh;
                    RuntimeCache[id] = fresh;
                }
            }

            AssetDatabase.SaveAssets();
            return result;
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string[] parts = assetPath.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
#endif

        private static BakedPbrTextureSet GetTextures(PbrTextureSetId id, bool useEditorTextures)
        {
            if (TextureCache.TryGetValue(id, out var cached) && cached.Albedo != null)
                return cached;

            BakedPbrTextureSet set;
#if UNITY_EDITOR
            if (useEditorTextures)
                set = ProceduralPbrTextureBaker.LoadExistingOrBake(id);
            else
                set = ProceduralPbrTextureBaker.GenerateInMemory(id, 512);
#else
            set = ProceduralPbrTextureBaker.GenerateInMemory(id, 512);
#endif
            TextureCache[id] = set;
            return set;
        }

        private static Shader ResolveShader(string name)
        {
            Shader s = Shader.Find(name);
            if (s != null) return s;
            s = Shader.Find("Universal Render Pipeline/Lit");
            return s != null ? s : Shader.Find("Standard");
        }

        private static Color Hex(string hex, float lift = 1f)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return new Color(Mathf.Clamp01(c.r * lift), Mathf.Clamp01(c.g * lift), Mathf.Clamp01(c.b * lift), 1f);
        }

        private static Material CreateMaterialInstance(RobotMaterialId id, bool useEditorTextures)
        {
            Material mat;
            switch (id)
            {
                case RobotMaterialId.IroncladArmorGunmetal:
                    // Image-2 Target: Deep oiled dark-gunmetal / charcoal forged steel with crisp silver bevel edge-wear & cyan rim sheen!
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.IroncladGunmetal, useEditorTextures,
                        baseColor: Hex("#454F5C"), metallic: 0.88f, smoothness: 0.56f, bumpScale: 1.18f,
                        edgeWear: 0.52f, edgeColor: Hex("#AAB8C8"), rimSheen: 0.28f, rimColor: Hex("#48CCFF"),
                        clearCoat: 0.24f);
                    break;

                case RobotMaterialId.IroncladArmorCobalt:
                    // Image-2 Target: Weathered burnished antique bronze-brass (helmet brow band & layered dorsal boxing-glove armor)!
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.IroncladCobalt, useEditorTextures,
                        baseColor: Hex("#9E7A52"), metallic: 0.86f, smoothness: 0.54f, bumpScale: 1.14f,
                        edgeWear: 0.48f, edgeColor: Hex("#D2BA96"), rimSheen: 0.16f, rimColor: Hex("#FFD090"),
                        clearCoat: 0.16f);
                    break;

                case RobotMaterialId.IroncladHazardYellow:
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.IroncladHazard, useEditorTextures,
                        baseColor: Hex("#CFA028"), metallic: 0.28f, smoothness: 0.46f, bumpScale: 0.90f,
                        edgeWear: 0.30f, edgeColor: Hex("#96A0AA"), rimSheen: 0.08f, rimColor: Hex("#FFD880"),
                        clearCoat: 0.06f);
                    break;

                case RobotMaterialId.IroncladVisorCoreCyan:
                    // Controlled crisp electric cyan glow <= 1.0 HDR (ZERO pure-white blowout!)
                    mat = CreateReactorMaterial(
                        GetMaterialName(id),
                        coolColor: Hex("#1AD8FF"),
                        overheatColor: Hex("#FF5A1F"),
                        hdrIntensity: 0.96f,
                        swirlSpeed: 2.2f,
                        pulseSpeed: 3.0f,
                        bandFreq: 6.5f,
                        gridScale: 10f);
                    break;

                case RobotMaterialId.ObsidianArmorCarbon:
                    // Zeus-inspired monolithic gloss-matte jet-black obsidian carbon-steel!
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.ObsidianCarbon, useEditorTextures,
                        baseColor: Hex("#161920"), metallic: 0.72f, smoothness: 0.56f, bumpScale: 1.10f,
                        edgeWear: 0.34f, edgeColor: Hex("#4A5464"), rimSheen: 0.22f, rimColor: Hex("#48B8FF"),
                        clearCoat: 0.34f);
                    break;

                case RobotMaterialId.ObsidianArmorGraphite:
                    // Zeus-inspired machined black-chrome gunmetal (collars, pile-driver barrels, joints)!
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.ObsidianCarbon, useEditorTextures,
                        baseColor: Hex("#252A34"), metallic: 0.88f, smoothness: 0.60f, bumpScale: 0.95f,
                        edgeWear: 0.32f, edgeColor: Hex("#6A7484"), rimSheen: 0.18f, rimColor: Hex("#6CC4FF"),
                        clearCoat: 0.24f);
                    break;

                case RobotMaterialId.ObsidianGoldAnodized:
                    // Smoked dark machined titanium-gunmetal trim (eliminates white-clipped yellow shoulder glare!)
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.ObsidianGold, useEditorTextures,
                        baseColor: Hex("#505866"), metallic: 0.86f, smoothness: 0.56f, bumpScale: 0.85f,
                        edgeWear: 0.28f, edgeColor: Hex("#848E9E"), rimSheen: 0.14f, rimColor: Hex("#88C8FF"),
                        clearCoat: 0.14f);
                    break;

                case RobotMaterialId.ObsidianEndoDarkSteel:
                    mat = CreateHydraulicMaterial(
                        GetMaterialName(id), PbrTextureSetId.EndoTitanium, useEditorTextures,
                        baseColor: Hex("#2E343E"), metallic: 0.88f, smoothness: 0.54f, bumpScale: 0.95f,
                        aniso: 0.16f, rimHighlight: 0.12f);
                    break;

                case RobotMaterialId.ObsidianOpticCrimson:
                    // Menacing narrow crimson slit visor (saturated red, <= 1.05 HDR, zero white clipping!)
                    mat = CreateReactorMaterial(
                        GetMaterialName(id),
                        coolColor: Hex("#FF2030"),
                        overheatColor: Hex("#FF5518"),
                        hdrIntensity: 1.04f,
                        swirlSpeed: 1.6f,
                        pulseSpeed: 3.4f,
                        bandFreq: 5.0f,
                        gridScale: 12f);
                    break;

                case RobotMaterialId.ObsidianCoreAmber:
                    // Zeus-inspired subtle recessed emerald-green mechanical vent glow (shifts fiery red-amber on overheat; strictly <= 0.92 HDR, ZERO nuclear orb!)
                    mat = CreateReactorMaterial(
                        GetMaterialName(id),
                        coolColor: Hex("#18E082"),
                        overheatColor: Hex("#FF4814"),
                        hdrIntensity: 0.92f,
                        swirlSpeed: 2.4f,
                        pulseSpeed: 3.2f,
                        bandFreq: 7.5f,
                        gridScale: 10f);
                    break;

                case RobotMaterialId.EndoTitanium:
                    mat = CreateHydraulicMaterial(
                        GetMaterialName(id), PbrTextureSetId.EndoTitanium, useEditorTextures,
                        baseColor: Hex("#56606D"), metallic: 0.86f, smoothness: 0.52f, bumpScale: 0.95f,
                        aniso: 0.16f, rimHighlight: 0.12f);
                    break;

                case RobotMaterialId.EndoHydraulicChrome:
                    // Realistic brushed hydraulic chrome (zero specular bloom flare!)
                    mat = CreateHydraulicMaterial(
                        GetMaterialName(id), PbrTextureSetId.EndoChrome, useEditorTextures,
                        baseColor: Hex("#9EA9B5"), metallic: 0.94f, smoothness: 0.68f, bumpScale: 0.65f,
                        aniso: 0.16f, rimHighlight: 0.10f);
                    break;

                case RobotMaterialId.EndoCopperCoil:
                    mat = CreateHydraulicMaterial(
                        GetMaterialName(id), PbrTextureSetId.EndoCopperCoil, useEditorTextures,
                        baseColor: Hex("#AE5F32"), metallic: 0.90f, smoothness: 0.58f, bumpScale: 1.35f,
                        aniso: 0.22f, rimHighlight: 0.12f);
                    break;

                case RobotMaterialId.IroncladDecal04:
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.IroncladDecal04, useEditorTextures,
                        baseColor: Color.white, metallic: 0.84f, smoothness: 0.54f, bumpScale: 1.05f,
                        edgeWear: 0.36f, edgeColor: Hex("#8A96A6"), rimSheen: 0.18f, rimColor: Hex("#58D8FF"),
                        clearCoat: 0.18f);
                    mat.SetFloat("_DecalGlowBoost", 0.92f);
                    break;

                case RobotMaterialId.ObsidianDecalIX:
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.ObsidianDecalIX, useEditorTextures,
                        baseColor: Color.white, metallic: 0.82f, smoothness: 0.58f, bumpScale: 1.10f,
                        edgeWear: 0.34f, edgeColor: Hex("#6A7484"), rimSheen: 0.20f, rimColor: Hex("#36E08A"),
                        clearCoat: 0.24f);
                    mat.SetFloat("_DecalGlowBoost", 0.90f);
                    break;

                case RobotMaterialId.DarkMachinedAlloy:
                    mat = CreateHydraulicMaterial(
                        GetMaterialName(id), PbrTextureSetId.EndoTitanium, useEditorTextures,
                        baseColor: Hex("#1A1F26"), metallic: 0.86f, smoothness: 0.46f, bumpScale: 0.85f,
                        aniso: 0.12f, rimHighlight: 0.10f);
                    break;

                case RobotMaterialId.IroncladFaceMesh:
                    // Perforated dark brushed-steel speaker-grille face mesh for Atom-inspired Ironclad head!
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.IroncladFaceMesh, useEditorTextures,
                        baseColor: Color.white, metallic: 0.84f, smoothness: 0.46f, bumpScale: 1.45f,
                        edgeWear: 0.22f, edgeColor: Hex("#707A86"), rimSheen: 0.10f, rimColor: Hex("#48C8FF"),
                        clearCoat: 0.05f);
                    break;

                case RobotMaterialId.ObsidianWarmSeamAmber:
                    // Subtle warm furnace-amber internal chassis seam bleed for ObsidianRex collar/bicep slots (<= 0.86 HDR, zero glare!)
                    mat = CreateReactorMaterial(
                        GetMaterialName(id),
                        coolColor: Hex("#FF9424"),
                        overheatColor: Hex("#FF3810"),
                        hdrIntensity: 0.86f,
                        swirlSpeed: 1.8f,
                        pulseSpeed: 2.8f,
                        bandFreq: 6.0f,
                        gridScale: 10f);
                    break;

                case RobotMaterialId.ShogunArmorIndigo:
                    // Noisy-Boy inspired glossy automotive-lacquer metallic indigo-violet (#1D1A60..#2E2890, Metallic 0.88, Smoothness 0.62!)
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.ShogunIndigo, useEditorTextures,
                        baseColor: Hex("#8A84E8"), metallic: 0.88f, smoothness: 0.62f, bumpScale: 1.05f,
                        edgeWear: 0.42f, edgeColor: Hex("#D4B458"), rimSheen: 0.30f, rimColor: Hex("#7E76FF"),
                        clearCoat: 0.38f);
                    break;

                case RobotMaterialId.ShogunGoldAccent:
                    // Vibrant anodized championship gold (#F0B418..#FFD248) for lightning trim, V-chevrons, medallions & wrist cuffs!
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.ShogunGoldAccent, useEditorTextures,
                        baseColor: Hex("#F5C438"), metallic: 0.92f, smoothness: 0.66f, bumpScale: 0.92f,
                        edgeWear: 0.36f, edgeColor: Hex("#FFE898"), rimSheen: 0.22f, rimColor: Hex("#FFD452"),
                        clearCoat: 0.30f);
                    break;

                case RobotMaterialId.ShogunCalligraphy:
                    // Deep metallic indigo badge with bold gold Samurai Thunder Calligraphy crest!
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.ShogunCalligraphy, useEditorTextures,
                        baseColor: Color.white, metallic: 0.88f, smoothness: 0.64f, bumpScale: 1.02f,
                        edgeWear: 0.30f, edgeColor: Hex("#F5C438"), rimSheen: 0.22f, rimColor: Hex("#FFD452"),
                        clearCoat: 0.34f);
                    break;

                case RobotMaterialId.ShogunAmberGlow:
                    // Crisp golden-amber visor/core/lightning-seam LED glow (#FFB820, controlled HDR, zero whiteout!)
                    mat = CreateReactorMaterial(
                        GetMaterialName(id),
                        coolColor: Hex("#FFB820"),
                        overheatColor: Hex("#FF4810"),
                        hdrIntensity: 1.04f,
                        swirlSpeed: 2.2f,
                        pulseSpeed: 3.0f,
                        bandFreq: 6.5f,
                        gridScale: 10f);
                    break;

                case RobotMaterialId.EndoBraidedCable:
                default:
                    mat = CreateHydraulicMaterial(
                        GetMaterialName(id), PbrTextureSetId.EndoBraidedHose, useEditorTextures,
                        baseColor: Hex("#242830"), metallic: 0.22f, smoothness: 0.36f, bumpScale: 1.35f,
                        aniso: 0.10f, rimHighlight: 0.14f);
                    break;
            }

            mat.enableInstancing = true;
            return mat;
        }

        private static Material CreateArmorMaterial(
            string matName,
            PbrTextureSetId texId,
            bool useEditorTextures,
            Color baseColor,
            float metallic,
            float smoothness,
            float bumpScale,
            float edgeWear,
            Color edgeColor,
            float rimSheen,
            Color rimColor,
            float clearCoat)
        {
            var mat = new Material(ResolveShader(ShaderArmor)) { name = matName };
            var tex = GetTextures(texId, useEditorTextures);

            mat.SetTexture("_BaseMap", tex.Albedo);
            mat.SetTexture("_BumpMap", tex.Normal);
            mat.SetTexture("_MaskMap", tex.Mask);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_BumpScale", bumpScale);
            mat.SetFloat("_OcclusionStrength", 0.88f);
            mat.SetFloat("_EdgeWear", edgeWear);
            mat.SetColor("_EdgeWearColor", edgeColor);
            mat.SetFloat("_RimSheen", rimSheen);
            mat.SetColor("_RimColor", rimColor);
            mat.SetFloat("_ClearCoatMask", clearCoat);
            mat.SetFloat("_ClearCoatSmoothness", 0.74f);
            mat.SetColor("_EmissionColor", Color.black);
            mat.SetColor("_HeatColor", new Color(2.8f, 0.72f, 0.14f, 1f));
            return mat;
        }

        private static Material CreateHydraulicMaterial(
            string matName,
            PbrTextureSetId texId,
            bool useEditorTextures,
            Color baseColor,
            float metallic,
            float smoothness,
            float bumpScale,
            float aniso,
            float rimHighlight)
        {
            var mat = new Material(ResolveShader(ShaderHydraulic)) { name = matName };
            var tex = GetTextures(texId, useEditorTextures);

            mat.SetTexture("_BaseMap", tex.Albedo);
            mat.SetTexture("_BumpMap", tex.Normal);
            mat.SetTexture("_MaskMap", tex.Mask);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_BumpScale", bumpScale);
            mat.SetFloat("_OcclusionStrength", 0.85f);
            mat.SetFloat("_AnisoStrength", aniso);
            mat.SetFloat("_RimHighlight", rimHighlight);
            mat.SetColor("_EmissionColor", Color.black);
            return mat;
        }

        private static Material CreateReactorMaterial(
            string matName,
            Color coolColor,
            Color overheatColor,
            float hdrIntensity,
            float swirlSpeed,
            float pulseSpeed,
            float bandFreq,
            float gridScale)
        {
            var mat = new Material(ResolveShader(ShaderCore)) { name = matName };
            mat.SetColor("_BaseColor", coolColor);
            mat.SetColor("_OverheatColor", overheatColor);
            mat.SetColor("_EmissionColor", coolColor * hdrIntensity);
            mat.SetFloat("_EmissionIntensity", hdrIntensity);
            mat.SetFloat("_SwirlSpeed", swirlSpeed);
            mat.SetFloat("_PulseSpeed", pulseSpeed);
            mat.SetFloat("_BandFrequency", bandFreq);
            mat.SetFloat("_FresnelPower", 2.1f);
            mat.SetFloat("_GridScale", gridScale);
            return mat;
        }
    }
}

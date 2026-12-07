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
        private const string ShaderMechaClearcoat = "Steelbond/MechaArmor";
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
                    existing.shader = fresh.shader;
                    existing.CopyPropertiesFromMaterial(fresh);
                    existing.enableInstancing = true;
                    EditorUtility.SetDirty(existing);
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
                    // Wave 14 Iter 2 Concept 3: Deep Dark British Racing Emerald Clearcoat (#123B24!)
                    mat = CreateClearcoatMaterial(
                        GetMaterialName(id), PbrTextureSetId.ConceptClearcoatPaint, useEditorTextures,
                        baseColor: Hex("#123B24"), metallic: 0.64f, smoothness: 0.86f, bumpScale: 0.88f,
                        clearCoat: 0.92f, clearCoatSmooth: 0.94f, coatBoost: 0.78f, flake: 0.28f,
                        edgeWear: 0.38f, edgeColor: Hex("#B58C4A"), rimSheen: 0.32f, rimColor: Hex("#46B882"));
                    break;

                case RobotMaterialId.IroncladArmorCobalt:
                    // Wave 14 Iter 2 Concept 3: Satin Burnished Champagne-Gold Trim (#B58C4A, Metallic 0.88, Smoothness 0.58!)
                    mat = CreateClearcoatMaterial(
                        GetMaterialName(id), PbrTextureSetId.ConceptBrushedTrim, useEditorTextures,
                        baseColor: Hex("#B58C4A"), metallic: 0.88f, smoothness: 0.58f, bumpScale: 1.00f,
                        clearCoat: 0.16f, clearCoatSmooth: 0.78f, coatBoost: 0.24f, flake: 0.08f,
                        edgeWear: 0.30f, edgeColor: Hex("#DCC292"), rimSheen: 0.18f, rimColor: Hex("#E6C88A"));
                    break;

                case RobotMaterialId.IroncladHazardYellow:
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.IroncladHazard, useEditorTextures,
                        baseColor: Hex("#CFA028"), metallic: 0.28f, smoothness: 0.46f, bumpScale: 0.90f,
                        edgeWear: 0.30f, edgeColor: Hex("#96A0AA"), rimSheen: 0.08f, rimColor: Hex("#FFD880"),
                        clearCoat: 0.06f);
                    break;

                case RobotMaterialId.IroncladVisorCoreCyan:
                    // Wave 14 Iter 2 Concept 3: Sharp razor-thin Electric-Cyan accent slits & visor (#2EEBFF, zero white blowout!)
                    mat = CreateReactorMaterial(
                        GetMaterialName(id),
                        coolColor: Hex("#2EEBFF"),
                        overheatColor: Hex("#FF5A1F"),
                        hdrIntensity: 1.55f,
                        swirlSpeed: 1.4f,
                        pulseSpeed: 2.2f,
                        bandFreq: 5.0f,
                        gridScale: 10f);
                    break;

                case RobotMaterialId.ObsidianArmorCarbon:
                    // Wave 14 Iter 2 Concept 2: Rich Velvet Blood-Crimson Automotive Clearcoat (#7E1219!)
                    mat = CreateClearcoatMaterial(
                        GetMaterialName(id), PbrTextureSetId.ConceptClearcoatPaint, useEditorTextures,
                        baseColor: Hex("#7E1219"), metallic: 0.64f, smoothness: 0.88f, bumpScale: 0.90f,
                        clearCoat: 0.95f, clearCoatSmooth: 0.95f, coatBoost: 0.82f, flake: 0.30f,
                        edgeWear: 0.40f, edgeColor: Hex("#B5844A"), rimSheen: 0.34f, rimColor: Hex("#E86048"));
                    break;

                case RobotMaterialId.ObsidianArmorGraphite:
                    // Wave 14 Iter 2 Concept 2: Heavy Satin Burnished Bronze-Gold Trim (#AF7D42, Metallic 0.88, Smoothness 0.56!)
                    mat = CreateClearcoatMaterial(
                        GetMaterialName(id), PbrTextureSetId.ConceptBrushedTrim, useEditorTextures,
                        baseColor: Hex("#AF7D42"), metallic: 0.88f, smoothness: 0.56f, bumpScale: 1.05f,
                        clearCoat: 0.16f, clearCoatSmooth: 0.78f, coatBoost: 0.24f, flake: 0.08f,
                        edgeWear: 0.32f, edgeColor: Hex("#D8B078"), rimSheen: 0.20f, rimColor: Hex("#E8A464"));
                    break;

                case RobotMaterialId.ObsidianGoldAnodized:
                    // Smoked dark machined titanium-gunmetal lamellar trim for Concept 2 lower pauldron tiers
                    mat = CreateClearcoatMaterial(
                        GetMaterialName(id), PbrTextureSetId.ConceptBrushedTrim, useEditorTextures,
                        baseColor: Hex("#322C2A"), metallic: 0.86f, smoothness: 0.56f, bumpScale: 0.90f,
                        clearCoat: 0.30f, clearCoatSmooth: 0.80f, coatBoost: 0.35f, flake: 0.08f,
                        edgeWear: 0.34f, edgeColor: Hex("#B88446"), rimSheen: 0.26f, rimColor: Hex("#FF9A50"));
                    break;

                case RobotMaterialId.ObsidianEndoDarkSteel:
                    mat = CreateHydraulicMaterial(
                        GetMaterialName(id), PbrTextureSetId.EndoTitanium, useEditorTextures,
                        baseColor: Hex("#2E343E"), metallic: 0.88f, smoothness: 0.54f, bumpScale: 0.95f,
                        aniso: 0.16f, rimHighlight: 0.12f);
                    break;

                case RobotMaterialId.ObsidianOpticCrimson:
                    // Wave 14 Iter 2 Concept 2: Rich glowing warm Amber-Orange Juggernaut eyes (#FF8C1A, HDR 2.4!)
                    mat = CreateReactorMaterial(
                        GetMaterialName(id),
                        coolColor: Hex("#FF8C1A"),
                        overheatColor: Hex("#FF3810"),
                        hdrIntensity: 2.40f,
                        swirlSpeed: 1.6f,
                        pulseSpeed: 2.8f,
                        bandFreq: 5.0f,
                        gridScale: 10f);
                    break;

                case RobotMaterialId.ObsidianCoreAmber:
                    // Wave 14 Iter 2 Concept 2: Vibrant warm glowing Amber-Orange rim slits on pauldrons/chest/knees/boots (#FF8C1A, HDR 2.4!)
                    mat = CreateReactorMaterial(
                        GetMaterialName(id),
                        coolColor: Hex("#FF8C1A"),
                        overheatColor: Hex("#FF340C"),
                        hdrIntensity: 2.35f,
                        swirlSpeed: 1.8f,
                        pulseSpeed: 2.6f,
                        bandFreq: 5.5f,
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
                    // Wave 14 Iter 2: Deep dark-charcoal recessed perforated honeycomb cooling grille (#12151A, Metallic 0.60, Smoothness 0.30 — NEVER light grey!)
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.IroncladFaceMesh, useEditorTextures,
                        baseColor: Hex("#464C54"), metallic: 0.60f, smoothness: 0.30f, bumpScale: 1.75f,
                        edgeWear: 0.14f, edgeColor: Hex("#3A4048"), rimSheen: 0.04f, rimColor: Hex("#505862"),
                        clearCoat: 0.02f);
                    break;

                case RobotMaterialId.ObsidianWarmSeamAmber:
                    // Subtle warm furnace-amber internal chassis seam bleed for ObsidianRex collar/bicep slots
                    mat = CreateReactorMaterial(
                        GetMaterialName(id),
                        coolColor: Hex("#FF9424"),
                        overheatColor: Hex("#FF3810"),
                        hdrIntensity: 1.40f,
                        swirlSpeed: 1.8f,
                        pulseSpeed: 2.8f,
                        bandFreq: 6.0f,
                        gridScale: 10f);
                    break;

                case RobotMaterialId.ShogunArmorIndigo:
                    // Wave 14 Iter 2 Concept 1: Deep Metallic Royal Plum-Violet Automotive Clearcoat (#2E1656 — zero plastic toy brightness!)
                    mat = CreateClearcoatMaterial(
                        GetMaterialName(id), PbrTextureSetId.ConceptClearcoatPaint, useEditorTextures,
                        baseColor: Hex("#2E1656"), metallic: 0.66f, smoothness: 0.86f, bumpScale: 0.90f,
                        clearCoat: 0.94f, clearCoatSmooth: 0.94f, coatBoost: 0.78f, flake: 0.32f,
                        edgeWear: 0.38f, edgeColor: Hex("#ADA390"), rimSheen: 0.34f, rimColor: Hex("#7E5ED8"));
                    break;

                case RobotMaterialId.ShogunGoldAccent:
                    // Wave 14 Iter 2 Concept 1: Satin-Matte Brushed Champagne-Silver Trim (#ADA390, Smoothness 0.54 — NEVER clips blinding white!)
                    mat = CreateClearcoatMaterial(
                        GetMaterialName(id), PbrTextureSetId.ConceptBrushedTrim, useEditorTextures,
                        baseColor: Hex("#ADA390"), metallic: 0.88f, smoothness: 0.54f, bumpScale: 1.05f,
                        clearCoat: 0.14f, clearCoatSmooth: 0.76f, coatBoost: 0.20f, flake: 0.08f,
                        edgeWear: 0.26f, edgeColor: Hex("#D2C9B6"), rimSheen: 0.16f, rimColor: Hex("#C8D2E4"));
                    break;

                case RobotMaterialId.ShogunCalligraphy:
                    // Deep metallic plum-violet badge with brushed champagne-silver emblem
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.ShogunCalligraphy, useEditorTextures,
                        baseColor: Color.white, metallic: 0.82f, smoothness: 0.62f, bumpScale: 1.00f,
                        edgeWear: 0.26f, edgeColor: Hex("#ADA390"), rimSheen: 0.20f, rimColor: Hex("#7E5ED8"),
                        clearCoat: 0.45f);
                    break;

                case RobotMaterialId.ShogunAmberGlow:
                    // Wave 14 Iter 2 Concept 1: Sharp crisp Ice-Cyan micro-LED eyes, forearm dots & shin dots (#48EEFF!)
                    mat = CreateReactorMaterial(
                        GetMaterialName(id),
                        coolColor: Hex("#48EEFF"),
                        overheatColor: Hex("#FF5A22"),
                        hdrIntensity: 1.65f,
                        swirlSpeed: 1.4f,
                        pulseSpeed: 2.2f,
                        bandFreq: 5.0f,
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

        private static Material CreateClearcoatMaterial(
            string matName,
            PbrTextureSetId texId,
            bool useEditorTextures,
            Color baseColor,
            float metallic,
            float smoothness,
            float bumpScale,
            float clearCoat,
            float clearCoatSmooth,
            float coatBoost,
            float flake,
            float edgeWear,
            Color edgeColor,
            float rimSheen,
            Color rimColor)
        {
            var mat = new Material(ResolveShader(ShaderMechaClearcoat)) { name = matName };
            var tex = GetTextures(texId, useEditorTextures);

            mat.SetTexture("_BaseMap", tex.Albedo);
            mat.SetTexture("_BumpMap", tex.Normal);
            mat.SetTexture("_MaskMap", tex.Mask);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_BumpScale", bumpScale);
            mat.SetFloat("_OcclusionStrength", 0.90f);
            mat.SetFloat("_ClearCoatMask", clearCoat);
            mat.SetFloat("_ClearCoatSmoothness", clearCoatSmooth);
            mat.SetFloat("_ClearCoatSpecBoost", coatBoost);
            mat.SetFloat("_FlakeStrength", flake);
            mat.SetFloat("_EdgeWear", edgeWear);
            mat.SetColor("_EdgeWearColor", edgeColor);
            mat.SetFloat("_RimSheen", rimSheen);
            mat.SetColor("_RimColor", rimColor);
            mat.SetColor("_EmissionColor", Color.black);
            mat.SetColor("_HeatColor", new Color(2.4f, 0.68f, 0.14f, 1f));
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

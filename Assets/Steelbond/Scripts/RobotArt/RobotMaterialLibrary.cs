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
        DarkMachinedAlloy = 16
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
                    UnityEngine.Object.DestroyImmediate(fresh);
                    EditorUtility.SetDirty(existing);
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
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.IroncladGunmetal, useEditorTextures,
                        baseColor: Hex("#464E58"), metallic: 0.82f, smoothness: 0.46f, bumpScale: 1.10f,
                        edgeWear: 0.50f, edgeColor: Hex("#9EAAB8"), rimSheen: 0.22f, rimColor: Hex("#6CC8FF"),
                        clearCoat: 0.12f);
                    break;

                case RobotMaterialId.IroncladArmorCobalt:
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.IroncladCobalt, useEditorTextures,
                        baseColor: Hex("#2A5B86"), metallic: 0.78f, smoothness: 0.50f, bumpScale: 1.05f,
                        edgeWear: 0.52f, edgeColor: Hex("#A6B6C6"), rimSheen: 0.24f, rimColor: Hex("#58D8FF"),
                        clearCoat: 0.18f);
                    break;

                case RobotMaterialId.IroncladHazardYellow:
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.IroncladHazard, useEditorTextures,
                        baseColor: Hex("#E8AC1A"), metallic: 0.26f, smoothness: 0.48f, bumpScale: 0.90f,
                        edgeWear: 0.35f, edgeColor: Hex("#96A0AA"), rimSheen: 0.10f, rimColor: Hex("#FFD880"),
                        clearCoat: 0.10f);
                    break;

                case RobotMaterialId.IroncladVisorCoreCyan:
                    mat = CreateReactorMaterial(
                        GetMaterialName(id),
                        coolColor: Hex("#18E0FF"),
                        overheatColor: Hex("#FF5A1F"),
                        hdrIntensity: 1.65f,
                        swirlSpeed: 2.6f,
                        pulseSpeed: 3.4f,
                        bandFreq: 7.5f,
                        gridScale: 11f);
                    break;

                case RobotMaterialId.ObsidianArmorCarbon:
                    // Carbon-obsidian stealth armor (#17191E lifted subtly so twill weave & cyan rim sparkle under ACES!)
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.ObsidianCarbon, useEditorTextures,
                        baseColor: Hex("#232730"), metallic: 0.68f, smoothness: 0.46f, bumpScale: 1.20f,
                        edgeWear: 0.58f, edgeColor: Hex("#748092"), rimSheen: 0.34f, rimColor: Hex("#52D6FF"),
                        clearCoat: 0.24f);
                    break;

                case RobotMaterialId.ObsidianArmorGraphite:
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.ObsidianCarbon, useEditorTextures,
                        baseColor: Hex("#363D4A"), metallic: 0.80f, smoothness: 0.52f, bumpScale: 1.00f,
                        edgeWear: 0.48f, edgeColor: Hex("#94A0B0"), rimSheen: 0.26f, rimColor: Hex("#7ACFFF"),
                        clearCoat: 0.16f);
                    break;

                case RobotMaterialId.ObsidianGoldAnodized:
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.ObsidianGold, useEditorTextures,
                        baseColor: Hex("#CFA02E"), metallic: 0.92f, smoothness: 0.72f, bumpScale: 0.88f,
                        edgeWear: 0.38f, edgeColor: Hex("#F5DA92"), rimSheen: 0.24f, rimColor: Hex("#FFD070"),
                        clearCoat: 0.20f);
                    break;

                case RobotMaterialId.ObsidianEndoDarkSteel:
                    mat = CreateHydraulicMaterial(
                        GetMaterialName(id), PbrTextureSetId.EndoTitanium, useEditorTextures,
                        baseColor: Hex("#464E5A"), metallic: 0.88f, smoothness: 0.56f, bumpScale: 1.00f,
                        aniso: 0.22f, rimHighlight: 0.18f);
                    break;

                case RobotMaterialId.ObsidianOpticCrimson:
                    mat = CreateReactorMaterial(
                        GetMaterialName(id),
                        coolColor: Hex("#FF1E2D"),
                        overheatColor: Hex("#FF6814"),
                        hdrIntensity: 2.15f,
                        swirlSpeed: 1.8f,
                        pulseSpeed: 4.0f,
                        bandFreq: 5.5f,
                        gridScale: 14f);
                    break;

                case RobotMaterialId.ObsidianCoreAmber:
                    mat = CreateReactorMaterial(
                        GetMaterialName(id),
                        coolColor: Hex("#FF7A14"),
                        overheatColor: Hex("#FFD060"),
                        hdrIntensity: 1.95f,
                        swirlSpeed: 3.2f,
                        pulseSpeed: 4.4f,
                        bandFreq: 9.0f,
                        gridScale: 10f);
                    break;

                case RobotMaterialId.EndoTitanium:
                    mat = CreateHydraulicMaterial(
                        GetMaterialName(id), PbrTextureSetId.EndoTitanium, useEditorTextures,
                        baseColor: Hex("#5B6573"), metallic: 0.88f, smoothness: 0.56f, bumpScale: 1.00f,
                        aniso: 0.24f, rimHighlight: 0.18f);
                    break;

                case RobotMaterialId.EndoHydraulicChrome:
                    mat = CreateHydraulicMaterial(
                        GetMaterialName(id), PbrTextureSetId.EndoChrome, useEditorTextures,
                        baseColor: Hex("#BAC5D0"), metallic: 0.96f, smoothness: 0.78f, bumpScale: 0.65f,
                        aniso: 0.26f, rimHighlight: 0.16f);
                    break;

                case RobotMaterialId.EndoCopperCoil:
                    mat = CreateHydraulicMaterial(
                        GetMaterialName(id), PbrTextureSetId.EndoCopperCoil, useEditorTextures,
                        baseColor: Hex("#C66B34"), metallic: 0.92f, smoothness: 0.64f, bumpScale: 1.40f,
                        aniso: 0.34f, rimHighlight: 0.18f);
                    break;

                case RobotMaterialId.IroncladDecal04:
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.IroncladDecal04, useEditorTextures,
                        baseColor: Color.white, metallic: 0.72f, smoothness: 0.50f, bumpScale: 1.05f,
                        edgeWear: 0.40f, edgeColor: Hex("#A6B6C6"), rimSheen: 0.18f, rimColor: Hex("#58D8FF"),
                        clearCoat: 0.18f);
                    break;

                case RobotMaterialId.ObsidianDecalIX:
                    mat = CreateArmorMaterial(
                        GetMaterialName(id), PbrTextureSetId.ObsidianDecalIX, useEditorTextures,
                        baseColor: Color.white, metallic: 0.78f, smoothness: 0.56f, bumpScale: 1.15f,
                        edgeWear: 0.45f, edgeColor: Hex("#8A94A2"), rimSheen: 0.24f, rimColor: Hex("#52D6FF"),
                        clearCoat: 0.22f);
                    break;

                case RobotMaterialId.DarkMachinedAlloy:
                    mat = CreateHydraulicMaterial(
                        GetMaterialName(id), PbrTextureSetId.EndoTitanium, useEditorTextures,
                        baseColor: Hex("#1E232B"), metallic: 0.86f, smoothness: 0.48f, bumpScale: 0.90f,
                        aniso: 0.16f, rimHighlight: 0.14f);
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

using System;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Steelbond.RobotArt
{
    public enum PbrTextureSetId
    {
        IroncladGunmetal = 0,
        IroncladCobalt = 1,
        IroncladHazard = 2,
        ObsidianCarbon = 3,
        ObsidianGold = 4,
        EndoTitanium = 5,
        EndoChrome = 6,
        EndoCopperCoil = 7,
        EndoBraidedHose = 8,
        IroncladDecal04 = 9,
        ObsidianDecalIX = 10,
        IroncladFaceMesh = 11
    }

    public struct BakedPbrTextureSet
    {
        public PbrTextureSetId Id;
        public Texture2D Albedo;
        public Texture2D Normal;
        public Texture2D Mask; // R=Metallic, G=AO, B=EdgeWear/Curvature, A=Smoothness
    }

    /// <summary>
    /// High-resolution procedural PBR texture baker for STEELBOND robots.
    /// Generates Albedo (sRGB), Tangent Normal Map, and Packed Mask Map (R=Metallic, G=AO, B=EdgeWear, A=Smoothness)
    /// using fast flat Color32 arrays and Sobel height-to-normal synthesis.
    /// </summary>
    public static class ProceduralPbrTextureBaker
    {
        public const string TexturesFolder = "Assets/Steelbond/Textures";
        public const int DefaultResolution = 1024;

        public static string GetBaseName(PbrTextureSetId id)
        {
            switch (id)
            {
                case PbrTextureSetId.IroncladGunmetal: return "Tex_Ironclad_Gunmetal";
                case PbrTextureSetId.IroncladCobalt:   return "Tex_Ironclad_Cobalt";
                case PbrTextureSetId.IroncladHazard:   return "Tex_Ironclad_Hazard";
                case PbrTextureSetId.ObsidianCarbon:   return "Tex_Obsidian_Carbon";
                case PbrTextureSetId.ObsidianGold:     return "Tex_Obsidian_Gold";
                case PbrTextureSetId.EndoTitanium:     return "Tex_Endo_Titanium";
                case PbrTextureSetId.EndoChrome:       return "Tex_Endo_Chrome";
                case PbrTextureSetId.EndoCopperCoil:   return "Tex_Endo_CopperCoil";
                case PbrTextureSetId.EndoBraidedHose:  return "Tex_Endo_BraidedHose";
                case PbrTextureSetId.IroncladDecal04:  return "Tex_Ironclad_Decal04";
                case PbrTextureSetId.ObsidianDecalIX:  return "Tex_Obsidian_DecalIX";
                case PbrTextureSetId.IroncladFaceMesh: return "Tex_Ironclad_FaceMesh";
                default: return "Tex_Endo_Titanium";
            }
        }

        public static BakedPbrTextureSet GenerateInMemory(PbrTextureSetId id, int size = 512)
        {
            BuildBuffers(id, size, out Color32[] albedo, out Color32[] normal, out Color32[] mask);
            string baseName = GetBaseName(id);

            var tAlbedo = CreateTexture(baseName + "_Albedo", size, albedo, linear: false);
            var tNormal = CreateTexture(baseName + "_Normal", size, normal, linear: true);
            var tMask = CreateTexture(baseName + "_Mask", size, mask, linear: true);

            return new BakedPbrTextureSet { Id = id, Albedo = tAlbedo, Normal = tNormal, Mask = tMask };
        }

#if UNITY_EDITOR
        public static BakedPbrTextureSet BakeAndImportSet(PbrTextureSetId id, int size = DefaultResolution)
        {
            EnsureFolder(TexturesFolder);
            string baseName = GetBaseName(id);
            string albedoPath = $"{TexturesFolder}/{baseName}_Albedo.png";
            string normalPath = $"{TexturesFolder}/{baseName}_Normal.png";
            string maskPath = $"{TexturesFolder}/{baseName}_Mask.png";

            BuildBuffers(id, size, out Color32[] albedo, out Color32[] normal, out Color32[] mask);

            WritePng(albedoPath, size, albedo);
            WritePng(normalPath, size, normal);
            WritePng(maskPath, size, mask);

            AssetDatabase.ImportAsset(albedoPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(normalPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(maskPath, ImportAssetOptions.ForceUpdate);

            ConfigureImporter(albedoPath, isNormal: false, sRGB: true, size: size);
            ConfigureImporter(normalPath, isNormal: true, sRGB: false, size: size);
            ConfigureImporter(maskPath, isNormal: false, sRGB: false, size: size);

            return new BakedPbrTextureSet
            {
                Id = id,
                Albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath),
                Normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath),
                Mask = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath)
            };
        }

        public static BakedPbrTextureSet LoadExistingOrBake(PbrTextureSetId id, int size = DefaultResolution)
        {
            string baseName = GetBaseName(id);
            var a = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesFolder}/{baseName}_Albedo.png");
            var n = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesFolder}/{baseName}_Normal.png");
            var m = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesFolder}/{baseName}_Mask.png");
            if (a != null && n != null && m != null)
            {
                return new BakedPbrTextureSet { Id = id, Albedo = a, Normal = n, Mask = m };
            }
            return BakeAndImportSet(id, size);
        }

        private static void WritePng(string assetPath, int size, Color32[] pixels)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);

            string fullPath = Path.Combine(Directory.GetCurrentDirectory(), assetPath);
            string dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllBytes(fullPath, png);
        }

        private static void ConfigureImporter(string assetPath, bool isNormal, bool sRGB, int size)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = sRGB;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = size;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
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

        private static Texture2D CreateTexture(string name, int size, Color32[] pixels, bool linear)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, linear)
            {
                name = name,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8
            };
            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return tex;
        }

        private static void BuildBuffers(PbrTextureSetId id, int size, out Color32[] albedo, out Color32[] normal, out Color32[] mask)
        {
            int count = size * size;
            albedo = new Color32[count];
            mask = new Color32[count];
            float[] height = new float[count];
            float normalStrength = 3.2f;

            switch (id)
            {
                case PbrTextureSetId.IroncladGunmetal:
                    GenerateIroncladPlate(size, albedo, mask, height, isCobalt: false);
                    normalStrength = 4.0f;
                    break;
                case PbrTextureSetId.IroncladCobalt:
                    GenerateIroncladPlate(size, albedo, mask, height, isCobalt: true);
                    normalStrength = 3.8f;
                    break;
                case PbrTextureSetId.IroncladHazard:
                    GenerateHazardStripes(size, albedo, mask, height);
                    normalStrength = 3.2f;
                    break;
                case PbrTextureSetId.ObsidianCarbon:
                    GenerateObsidianCarbon(size, albedo, mask, height);
                    normalStrength = 4.2f;
                    break;
                case PbrTextureSetId.ObsidianGold:
                    GenerateObsidianGold(size, albedo, mask, height);
                    normalStrength = 3.0f;
                    break;
                case PbrTextureSetId.EndoTitanium:
                    GenerateEndoTitanium(size, albedo, mask, height);
                    normalStrength = 4.0f;
                    break;
                case PbrTextureSetId.EndoChrome:
                    GenerateEndoChrome(size, albedo, mask, height);
                    normalStrength = 2.2f;
                    break;
                case PbrTextureSetId.EndoCopperCoil:
                    GenerateCopperCoil(size, albedo, mask, height);
                    normalStrength = 5.2f;
                    break;
                case PbrTextureSetId.EndoBraidedHose:
                    GenerateBraidedHose(size, albedo, mask, height);
                    normalStrength = 5.0f;
                    break;
                case PbrTextureSetId.IroncladDecal04:
                    GenerateIroncladDecal04(size, albedo, mask, height);
                    normalStrength = 3.6f;
                    break;
                case PbrTextureSetId.ObsidianDecalIX:
                    GenerateObsidianDecalIX(size, albedo, mask, height);
                    normalStrength = 3.8f;
                    break;
                case PbrTextureSetId.IroncladFaceMesh:
                    GeneratePerforatedFaceMesh(size, albedo, mask, height);
                    normalStrength = 5.5f;
                    break;
            }

            normal = HeightToNormal(height, size, normalStrength);
        }

        private static void GenerateIroncladPlate(int size, Color32[] albedo, Color32[] mask, float[] height, bool isCobalt)
        {
            // Atom-inspired weathered raw brushed silver-titanium (primary) & warm burnished bronze-steel (arms/gauntlets/brow)!
            Color baseCol = isCobalt ? new Color(0.84f, 0.72f, 0.60f) : new Color(0.84f, 0.86f, 0.89f);
            Color bareSteel = new Color(0.92f, 0.94f, 0.97f);
            Color grimeCol = new Color(0.20f, 0.19f, 0.18f);
            Color stencilCol = new Color(0.86f, 0.88f, 0.90f);

            float invSize = 1f / size;

            for (int y = 0; y < size; y++)
            {
                float v = y * invSize;
                for (int x = 0; x < size; x++)
                {
                    float u = x * invSize;
                    int idx = y * size + x;

                    // Asymmetric riveted shipyard panel layout (2x2 with staggered inner plate)
                    float pu = (u * 2f) % 1f;
                    float pv = (v * 2f) % 1f;
                    int cellX = (int)(u * 2f);
                    int cellY = (int)(v * 2f);
                    float cellHash = Hash(cellX * 13 + cellY * 29 + (isCobalt ? 7 : 3));

                    float seamDist = Mathf.Min(Mathf.Min(pu, 1f - pu), Mathf.Min(pv, 1f - pv));

                    // Secondary inspection hatch inside quadrant (1,0) and (0,1)
                    bool hasHatch = ((cellX + cellY) & 1) == 1;
                    float hatchSeam = 1f;
                    if (hasHatch)
                    {
                        float hu = Mathf.Abs(pu - 0.5f);
                        float hv = Mathf.Abs(pv - 0.5f);
                        float boxD = Mathf.Max(hu - 0.26f, hv - 0.22f);
                        hatchSeam = Mathf.Abs(boxD);
                    }

                    float minSeam = Mathf.Min(seamDist, hatchSeam);
                    float seamGroove = 1f - Smoothstep(0.008f, 0.022f, minSeam);
                    float bevelEdge = Smoothstep(0.012f, 0.028f, minSeam) * (1f - Smoothstep(0.028f, 0.052f, minSeam));

                    // Hex socket bolts near panel corners
                    float boltH = 0f;
                    float boltRing = 0f;
                    float bx = Mathf.Min(Mathf.Abs(pu - 0.085f), Mathf.Abs(pu - 0.915f));
                    float by = Mathf.Min(Mathf.Abs(pv - 0.085f), Mathf.Abs(pv - 0.915f));
                    float bDist = Mathf.Sqrt(bx * bx + by * by);
                    if (bDist < 0.036f)
                    {
                        float rim = Smoothstep(0.034f, 0.024f, bDist);
                        float socket = 1f - Smoothstep(0.008f, 0.014f, bDist);
                        boltH = rim * 0.42f - socket * 0.28f;
                        boltRing = Smoothstep(0.036f, 0.026f, bDist) * (1f - Smoothstep(0.022f, 0.016f, bDist));
                    }

                    // Brushed rolled-steel grain + subtle mottled weathering + subtle micro-scratches
                    float brush = ValueNoise(u * 18f, v * 140f) * 0.55f + ValueNoise(u * 48f, v * 280f) * 0.45f;
                    float mottle = Fbm(u * 8f + cellHash * 5f, v * 8f + cellHash * 7f);
                    float scratch1 = ValueNoise((u * 1.4f + v * 0.6f) * 65f, (v * 1.4f - u * 0.6f) * 14f);
                    float scratchMask = Smoothstep(0.89f, 0.97f, scratch1) * (0.32f + 0.38f * mottle);

                    // Subtle weathered technical stencil markings on cobalt plates
                    float stencil = 0f;
                    if (isCobalt && pv > 0.81f && pv < 0.855f && pu > 0.18f && pu < 0.72f)
                    {
                        float dash = ((pu * 14f) % 1f) < 0.64f ? 1f : 0f;
                        stencil = dash * (0.45f - mottle * 0.18f);
                    }

                    // Weld bead line along bottom seam
                    float weld = 0f;
                    if (seamDist < 0.032f && seamDist > 0.014f)
                    {
                        float beadWave = 0.5f + 0.5f * Mathf.Sin((pu + pv) * 210f);
                        weld = beadWave * (1f - Smoothstep(0.016f, 0.032f, seamDist)) * 0.22f;
                    }

                    float h = 0.52f + (brush - 0.5f) * 0.05f + (mottle - 0.5f) * 0.04f - seamGroove * 0.44f + boltH + weld - scratchMask * 0.06f;
                    height[idx] = Mathf.Clamp01(h);

                    // Combine Albedo (refined gritty shipyard steel without loud white streaks)
                    float plateTone = 0.92f + cellHash * 0.14f + (brush - 0.5f) * 0.08f;
                    Color c = baseCol * plateTone;
                    if (stencil > 0.04f) c = Color.Lerp(c, stencilCol, stencil * 0.50f);
                    float grime = Mathf.Clamp01(seamGroove * 0.85f + (1f - Smoothstep(0.0f, 0.14f, minSeam)) * mottle * 0.48f);
                    c = Color.Lerp(c, grimeCol, grime * 0.72f);

                    float edgeWear = Mathf.Clamp01(bevelEdge * (0.58f + 0.28f * mottle) + boltRing * 0.72f + scratchMask * 0.45f);
                    c = Color.Lerp(c, bareSteel, edgeWear * (isCobalt ? 0.30f : 0.22f));

                    // Mask: R=Metallic, G=AO, B=EdgeWear, A=Smoothness
                    float met = Mathf.Clamp01((isCobalt ? 0.82f : 0.92f) + edgeWear * 0.15f - grime * 0.45f - stencil * 0.5f);
                    float ao = Mathf.Clamp01(1f - seamGroove * 0.65f - grime * 0.25f - (bDist < 0.042f && bDist > 0.028f ? 0.22f : 0f));
                    float smooth = Mathf.Clamp01(0.72f + (brush - 0.5f) * 0.16f + edgeWear * 0.20f - grime * 0.42f - mottle * 0.12f);

                    albedo[idx] = ToColor32(c);
                    mask[idx] = new Color32(ToByte(met), ToByte(ao), ToByte(edgeWear), ToByte(smooth));
                }
            }
        }

        private static void GenerateHazardStripes(int size, Color32[] albedo, Color32[] mask, float[] height)
        {
            Color yellow = new Color(0.96f, 0.72f, 0.09f);
            Color black = new Color(0.08f, 0.09f, 0.11f);
            Color bareSteel = new Color(0.68f, 0.72f, 0.78f);
            Color trimSteel = new Color(0.24f, 0.27f, 0.32f);
            float invSize = 1f / size;

            for (int y = 0; y < size; y++)
            {
                float v = y * invSize;
                for (int x = 0; x < size; x++)
                {
                    float u = x * invSize;
                    int idx = y * size + x;

                    float diag = (u * 5f + v * 5f) % 1f;
                    float stripe = Smoothstep(0.47f, 0.485f, diag) * (1f - Smoothstep(0.97f, 0.985f, diag));

                    bool border = v < 0.10f || v > 0.90f;
                    float borderSeam = Mathf.Min(Mathf.Abs(v - 0.10f), Mathf.Abs(v - 0.90f));
                    float seamGroove = 1f - Smoothstep(0.005f, 0.014f, borderSeam);

                    float grime = Fbm(u * 12f, v * 12f);
                    float scratch = Smoothstep(0.87f, 0.96f, ValueNoise((u - v) * 56f, (u + v) * 14f));
                    float edgeChip = (1f - Smoothstep(0.0f, 0.036f, borderSeam)) * Smoothstep(0.50f, 0.82f, grime);

                    // Rivets along top/bottom steel trim
                    float rx = ((u * 8f) % 1f) - 0.5f;
                    float ry = border ? (v < 0.5f ? v - 0.050f : v - 0.950f) * 8f : 2f;
                    float rDist = Mathf.Sqrt(rx * rx + ry * ry);
                    float rivet = Smoothstep(0.16f, 0.09f, rDist);

                    Color c = border ? trimSteel : Color.Lerp(black, yellow, stripe);
                    float wear = Mathf.Clamp01(edgeChip * 0.65f + scratch * 0.42f + rivet * 0.38f);
                    c = Color.Lerp(c, bareSteel, wear * 0.38f);
                    c *= (0.90f + 0.12f * (1f - grime));

                    height[idx] = Mathf.Clamp01(0.50f - seamGroove * 0.38f + rivet * 0.34f - scratch * 0.05f + (border ? 0.06f : 0f));

                    float met = border ? 0.86f : Mathf.Lerp(0.24f, 0.80f, wear);
                    float ao = Mathf.Clamp01(1f - seamGroove * 0.55f - grime * 0.14f);
                    float smooth = Mathf.Clamp01(0.64f + wear * 0.18f - grime * 0.24f);

                    albedo[idx] = ToColor32(c);
                    mask[idx] = new Color32(ToByte(met), ToByte(ao), ToByte(wear), ToByte(smooth));
                }
            }
        }

        private static void GenerateObsidianCarbon(int size, Color32[] albedo, Color32[] mask, float[] height)
        {
            Color carbonDark = new Color(0.54f, 0.57f, 0.64f); // multiplied by dark _BaseColor #17191E
            Color carbonLight = new Color(0.84f, 0.88f, 0.95f);
            Color chamferSilver = new Color(0.95f, 0.97f, 1.0f);
            Color ventDark = new Color(0.16f, 0.17f, 0.20f);
            float invSize = 1f / size;

            for (int y = 0; y < size; y++)
            {
                float v = y * invSize;
                for (int x = 0; x < size; x++)
                {
                    float u = x * invSize;
                    int idx = y * size + x;

                    // Crisp 2x2 diagonal twill carbon fiber micro-weave
                    int wx = (int)(u * 128f);
                    int wy = (int)(v * 128f);
                    int twill = (wx + wy) & 3;
                    bool warpOver = twill < 2;
                    float localX = (u * 128f) % 1f;
                    float localY = (v * 128f) % 1f;
                    float fiberProfile = warpOver
                        ? Mathf.Sin(localX * Mathf.PI) * (0.75f + 0.25f * Mathf.Sin(localY * Mathf.PI))
                        : Mathf.Sin(localY * Mathf.PI) * (0.75f + 0.25f * Mathf.Sin(localX * Mathf.PI));

                    // Angular stealth chamfered panel lines (diagonal + horizontal)
                    float pu = (u * 2f) % 1f;
                    float pv = (v * 2f) % 1f;
                    float diagLine = Mathf.Abs((pu + pv * 0.5f) - 0.75f);
                    float seamRect = Mathf.Min(Mathf.Min(pu, 1f - pu), Mathf.Min(pv, 1f - pv));
                    float seamD = Mathf.Min(seamRect, diagLine * 0.85f);

                    float seamGroove = 1f - Smoothstep(0.005f, 0.014f, seamD);
                    float sharpBevel = Smoothstep(0.010f, 0.020f, seamD) * (1f - Smoothstep(0.020f, 0.036f, seamD));

                    // Recessed precision cooling louver slots in one panel section
                    float louver = 0f;
                    if (pu > 0.62f && pu < 0.88f && pv > 0.14f && pv < 0.42f)
                    {
                        float slotPhase = ((pv - 0.14f) * 28f) % 1f;
                        louver = Smoothstep(0.18f, 0.28f, slotPhase) * (1f - Smoothstep(0.68f, 0.78f, slotPhase));
                    }

                    float h = 0.52f + (fiberProfile - 0.5f) * 0.10f - seamGroove * 0.45f - louver * 0.36f + sharpBevel * 0.06f;
                    height[idx] = Mathf.Clamp01(h);

                    Color c = Color.Lerp(carbonDark, carbonLight, fiberProfile * (warpOver ? 0.9f : 0.55f));
                    c = Color.Lerp(c, ventDark, Mathf.Clamp01(seamGroove * 0.9f + louver * 0.85f));
                    c = Color.Lerp(c, chamferSilver, sharpBevel * 0.48f);

                    float met = Mathf.Clamp01(0.75f + (warpOver ? 0.12f : -0.05f) + sharpBevel * 0.22f - louver * 0.45f);
                    float ao = Mathf.Clamp01(1f - seamGroove * 0.72f - louver * 0.65f - (1f - fiberProfile) * 0.14f);
                    float edge = Mathf.Clamp01(sharpBevel * 0.95f + (warpOver ? 0.10f : 0.0f));
                    float smooth = Mathf.Clamp01((warpOver ? 0.84f : 0.58f) + sharpBevel * 0.16f - seamGroove * 0.45f - louver * 0.4f);

                    albedo[idx] = ToColor32(c);
                    mask[idx] = new Color32(ToByte(met), ToByte(ao), ToByte(edge), ToByte(smooth));
                }
            }
        }

        private static void GenerateObsidianGold(int size, Color32[] albedo, Color32[] mask, float[] height)
        {
            Color goldBase = new Color(0.95f, 0.86f, 0.68f);
            Color goldRecess = new Color(0.45f, 0.36f, 0.22f);
            float invSize = 1f / size;

            for (int y = 0; y < size; y++)
            {
                float v = y * invSize;
                for (int x = 0; x < size; x++)
                {
                    float u = x * invSize;
                    int idx = y * size + x;

                    float brush = ValueNoise(u * 10f, v * 220f) * 0.65f + ValueNoise(u * 28f, v * 420f) * 0.35f;
                    float chan = Mathf.Min(Mathf.Abs(((v * 4f) % 1f) - 0.5f), Mathf.Abs(((u * 2f) % 1f) - 0.5f));
                    float groove = 1f - Smoothstep(0.010f, 0.022f, chan);
                    float bevel = Smoothstep(0.016f, 0.030f, chan) * (1f - Smoothstep(0.030f, 0.048f, chan));

                    height[idx] = Mathf.Clamp01(0.55f + (brush - 0.5f) * 0.05f - groove * 0.35f + bevel * 0.05f);

                    Color c = Color.Lerp(goldBase * (0.90f + brush * 0.16f), goldRecess, groove * 0.72f);
                    c = Color.Lerp(c, Color.white, bevel * 0.22f);

                    float met = Mathf.Clamp01(0.96f - groove * 0.25f);
                    float ao = Mathf.Clamp01(1f - groove * 0.55f);
                    float edge = Mathf.Clamp01(bevel * 0.85f);
                    float smooth = Mathf.Clamp01(0.84f + (brush - 0.5f) * 0.14f - groove * 0.38f);

                    albedo[idx] = ToColor32(c);
                    mask[idx] = new Color32(ToByte(met), ToByte(ao), ToByte(edge), ToByte(smooth));
                }
            }
        }

        private static void GenerateEndoTitanium(int size, Color32[] albedo, Color32[] mask, float[] height)
        {
            // Refined low-contrast aerospace milled brushed titanium (#4E5663 satin body + #1F242C oiled panel seams)
            // Zero loud diagonal X stripes so 3D vertebrae, ribs, chrome pistons, and copper coils pop cleanly!
            Color tiBody = new Color(0.64f, 0.68f, 0.74f);
            Color tiRecess = new Color(0.30f, 0.33f, 0.38f);
            Color tiMachinedEdge = new Color(0.76f, 0.80f, 0.86f);
            float invSize = 1f / size;

            for (int y = 0; y < size; y++)
            {
                float v = y * invSize;
                for (int x = 0; x < size; x++)
                {
                    float u = x * invSize;
                    int idx = y * size + x;

                    // Subtle CNC machined rectangular bay grooves & recessed micro-fasteners (no loud X grids)
                    float gx = (u * 2f) % 1f;
                    float gy = (v * 2f) % 1f;
                    float seamDist = Mathf.Min(Mathf.Min(gx, 1f - gx), Mathf.Min(gy, 1f - gy));
                    float seamGroove = 1f - Smoothstep(0.008f, 0.020f, seamDist);
                    float bevelEdge = Smoothstep(0.015f, 0.028f, seamDist) * (1f - Smoothstep(0.028f, 0.048f, seamDist));

                    // Subtle machined weight-relief recess inside center of tile
                    float bx = Mathf.Abs(gx - 0.5f);
                    float by = Mathf.Abs(gy - 0.5f);
                    float pocketDist = Mathf.Max(bx - 0.28f, by - 0.24f);
                    float inPocket = 1f - Smoothstep(-0.02f, 0.015f, pocketDist);
                    float pocketRim = Smoothstep(-0.03f, 0.0f, pocketDist) * (1f - Smoothstep(0.0f, 0.03f, pocketDist));

                    // Fine horizontal brushed aerospace titanium grain + faint oil weathering
                    float cncGrain = ValueNoise(u * 16f, v * 220f) * 0.65f + ValueNoise(u * 48f, v * 360f) * 0.35f;
                    float oilGrime = Fbm(u * 8f, v * 8f);

                    height[idx] = Mathf.Clamp01(0.56f - seamGroove * 0.36f - inPocket * 0.14f + (cncGrain - 0.5f) * 0.04f);

                    Color c = Color.Lerp(tiBody * (0.92f + cncGrain * 0.14f), tiRecess, Mathf.Clamp01(seamGroove * 0.85f + inPocket * 0.28f));
                    c = Color.Lerp(c, tiMachinedEdge, Mathf.Clamp01(bevelEdge * 0.32f + pocketRim * 0.25f));
                    c *= (1f - oilGrime * 0.14f);

                    float met = Mathf.Clamp01(0.88f - seamGroove * 0.28f - oilGrime * 0.08f);
                    float ao = Mathf.Clamp01(1f - seamGroove * 0.62f - inPocket * 0.18f - oilGrime * 0.10f);
                    float edge = Mathf.Clamp01(bevelEdge * 0.45f + pocketRim * 0.35f);
                    float smooth = Mathf.Clamp01(0.62f + (cncGrain - 0.5f) * 0.12f - seamGroove * 0.35f - inPocket * 0.08f);

                    albedo[idx] = ToColor32(c);
                    mask[idx] = new Color32(ToByte(met), ToByte(ao), ToByte(edge), ToByte(smooth));
                }
            }
        }

        private static void GenerateEndoChrome(int size, Color32[] albedo, Color32[] mask, float[] height)
        {
            float invSize = 1f / size;
            for (int y = 0; y < size; y++)
            {
                float v = y * invSize;
                for (int x = 0; x < size; x++)
                {
                    float u = x * invSize;
                    int idx = y * size + x;

                    float turnRing = ValueNoise(u * 6f, v * 320f);
                    float sealGroove = 1f - Smoothstep(0.008f, 0.018f, Mathf.Abs(((v * 3f) % 1f) - 0.5f));
                    height[idx] = Mathf.Clamp01(0.60f + (turnRing - 0.5f) * 0.04f - sealGroove * 0.35f);

                    float val = Mathf.Lerp(0.92f + (turnRing - 0.5f) * 0.06f, 0.30f, sealGroove);
                    albedo[idx] = ToColor32(new Color(val * 0.96f, val * 0.98f, val));
                    mask[idx] = new Color32(
                        ToByte(Mathf.Lerp(0.98f, 0.55f, sealGroove)),
                        ToByte(Mathf.Lerp(1.0f, 0.45f, sealGroove)),
                        ToByte(sealGroove * 0.3f),
                        ToByte(Mathf.Lerp(0.92f, 0.35f, sealGroove))
                    );
                }
            }
        }

        private static void GenerateCopperCoil(int size, Color32[] albedo, Color32[] mask, float[] height)
        {
            Color copperBright = new Color(0.96f, 0.62f, 0.36f);
            Color copperDark = new Color(0.36f, 0.18f, 0.09f);
            Color statorBand = new Color(0.24f, 0.26f, 0.30f);
            float invSize = 1f / size;

            for (int y = 0; y < size; y++)
            {
                float v = y * invSize;
                for (int x = 0; x < size; x++)
                {
                    float u = x * invSize;
                    int idx = y * size + x;

                    // Tightly wound cylindrical copper wire strands
                    float wirePhase = (v * 52f + u * 2f) % 1f;
                    float wireArc = Mathf.Sqrt(Mathf.Max(0f, 1f - (wirePhase * 2f - 1f) * (wirePhase * 2f - 1f)));
                    float strandVar = 0.88f + 0.22f * Hash((int)(v * 52f));

                    // Vertical iron stator clamping straps
                    float strapDist = Mathf.Abs(((u * 4f) % 1f) - 0.5f);
                    float isStrap = 1f - Smoothstep(0.06f, 0.08f, strapDist);

                    height[idx] = Mathf.Clamp01(isStrap > 0.5f ? 0.78f : (0.18f + wireArc * 0.52f));

                    Color c = Color.Lerp(copperDark, copperBright * strandVar, wireArc);
                    c = Color.Lerp(c, statorBand, isStrap);

                    float met = isStrap > 0.5f ? 0.86f : Mathf.Lerp(0.75f, 0.96f, wireArc);
                    float ao = isStrap > 0.5f ? 0.95f : Mathf.Lerp(0.35f, 1.0f, wireArc);
                    float smooth = isStrap > 0.5f ? 0.45f : Mathf.Lerp(0.38f, 0.78f, wireArc);

                    albedo[idx] = ToColor32(c);
                    mask[idx] = new Color32(ToByte(met), ToByte(ao), ToByte(wireArc * 0.3f), ToByte(smooth));
                }
            }
        }

        private static void GenerateBraidedHose(int size, Color32[] albedo, Color32[] mask, float[] height)
        {
            Color rubberDark = new Color(0.36f, 0.39f, 0.44f);
            Color braidCrest = new Color(0.76f, 0.80f, 0.86f);
            float invSize = 1f / size;

            for (int y = 0; y < size; y++)
            {
                float v = y * invSize;
                for (int x = 0; x < size; x++)
                {
                    float u = x * invSize;
                    int idx = y * size + x;

                    float a = (u + v) * 24f;
                    float b = (u - v) * 24f;
                    float sa = Mathf.Sin(a * Mathf.PI);
                    float sb = Mathf.Sin(b * Mathf.PI);
                    float weave = Mathf.Max(Mathf.Abs(sa), Mathf.Abs(sb));
                    float cross = (sa * sb > 0f) ? 1f : 0.78f;
                    float strand = Mathf.Clamp01(weave * cross);

                    height[idx] = Mathf.Clamp01(0.18f + strand * 0.68f);

                    Color c = Color.Lerp(rubberDark, braidCrest, Mathf.Pow(strand, 1.6f));
                    albedo[idx] = ToColor32(c);
                    mask[idx] = new Color32(
                        ToByte(Mathf.Lerp(0.18f, 0.62f, strand)),
                        ToByte(Mathf.Lerp(0.38f, 1.0f, strand)),
                        ToByte(strand * 0.35f),
                        ToByte(Mathf.Lerp(0.24f, 0.58f, strand))
                    );
                }
            }
        }

        private static void GenerateIroncladDecal04(int size, Color32[] albedo, Color32[] mask, float[] height)
        {
            // Dedicated 1:1 UV riveted weathered silver-titanium plate with crisp dark stenciled "04" + industrial caution band!
            Color plateSteel = new Color(0.56f, 0.60f, 0.65f);
            Color stencilCharcoal = new Color(0.14f, 0.16f, 0.19f);
            Color hazardYellow = new Color(0.82f, 0.56f, 0.14f);
            Color hazardBlack = new Color(0.09f, 0.10f, 0.12f);
            Color bareSteel = new Color(0.82f, 0.86f, 0.90f);
            float invSize = 1f / size;

            for (int y = 0; y < size; y++)
            {
                float v = y * invSize;
                for (int x = 0; x < size; x++)
                {
                    float u = x * invSize;
                    int idx = y * size + x;

                    float borderDist = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    float borderGroove = 1f - Smoothstep(0.015f, 0.032f, borderDist);
                    float bevelEdge = Smoothstep(0.022f, 0.042f, borderDist) * (1f - Smoothstep(0.042f, 0.070f, borderDist));

                    float brush = ValueNoise(u * 14f, v * 160f) * 0.6f + ValueNoise(u * 40f, v * 300f) * 0.4f;
                    float wear = Fbm(u * 10f, v * 10f);

                    float bx = Mathf.Min(Mathf.Abs(u - 0.09f), Mathf.Abs(u - 0.91f));
                    float by = Mathf.Min(Mathf.Abs(v - 0.09f), Mathf.Abs(v - 0.91f));
                    float bDist = Mathf.Sqrt(bx * bx + by * by);
                    float bolt = Smoothstep(0.034f, 0.022f, bDist);

                    bool inHazard = v > 0.08f && v < 0.20f && u > 0.08f && u < 0.92f;
                    float hazBand = 0f;
                    if (inHazard)
                    {
                        float diag = (u * 8f + v * 8f) % 1f;
                        hazBand = Smoothstep(0.46f, 0.50f, diag) * (1f - Smoothstep(0.96f, 1.0f, diag));
                    }

                    float dZero = SdfStencilZero(u, v, 0.31f, 0.58f, 0.135f, 0.21f);
                    float dFour = SdfStencilFour(u, v, 0.69f, 0.58f, 0.135f, 0.21f);
                    float glyphDist = Mathf.Min(dZero, dFour);
                    bool stencilGap = (Mathf.Abs(v - 0.58f) < 0.011f && Mathf.Abs(u - 0.31f) < 0.16f)
                                   || (Mathf.Abs(u - 0.69f) < 0.010f && v > 0.50f && v < 0.57f);
                    float glyphMask = stencilGap ? 0f : (1f - Smoothstep(-0.004f, 0.006f, glyphDist));
                    glyphMask *= Mathf.Clamp01(1.10f - wear * 0.36f);

                    float ruleLine = (Mathf.Abs(v - 0.265f) < 0.010f && u > 0.10f && u < 0.90f) ? 1f : 0f;

                    Color c = plateSteel * (0.88f + brush * 0.18f);
                    if (inHazard) c = Color.Lerp(hazardBlack, hazardYellow, hazBand);
                    c = Color.Lerp(c, stencilCharcoal, Mathf.Clamp01(glyphMask + ruleLine * 0.80f));
                    c = Color.Lerp(c, bareSteel, Mathf.Clamp01(bevelEdge * 0.45f + bolt * 0.55f));
                    c *= (1f - borderGroove * 0.55f);

                    height[idx] = Mathf.Clamp01(0.54f - borderGroove * 0.40f + bolt * 0.36f - glyphMask * 0.04f + (brush - 0.5f) * 0.04f);

                    float met = inHazard ? 0.32f : Mathf.Lerp(0.84f, 0.24f, glyphMask);
                    float ao = Mathf.Clamp01(1f - borderGroove * 0.62f - (bDist < 0.040f && bDist > 0.026f ? 0.20f : 0f));
                    float edge = Mathf.Clamp01(bevelEdge * 0.65f + bolt * 0.55f);
                    float smooth = Mathf.Clamp01(0.54f + (brush - 0.5f) * 0.12f - glyphMask * 0.14f - borderGroove * 0.30f);

                    albedo[idx] = ToColor32(c);
                    mask[idx] = new Color32(ToByte(met), ToByte(ao), ToByte(edge), ToByte(smooth));
                }
            }
        }

        private static void GenerateObsidianDecalIX(int size, Color32[] albedo, Color32[] mask, float[] height)
        {
            // Dedicated 1:1 UV monolithic jet-black carbon weave plate with brushed smoked-silver "IX" & subtle emerald-crimson champion trim (zero bright yellow glare!)
            Color carbonDark = new Color(0.08f, 0.09f, 0.11f);
            Color carbonLight = new Color(0.16f, 0.18f, 0.22f);
            Color silverTrim = new Color(0.58f, 0.62f, 0.68f);
            Color emeraldBar = new Color(0.14f, 0.62f, 0.38f);
            float invSize = 1f / size;

            for (int y = 0; y < size; y++)
            {
                float v = y * invSize;
                for (int x = 0; x < size; x++)
                {
                    float u = x * invSize;
                    int idx = y * size + x;

                    int wx = (int)(u * 96f);
                    int wy = (int)(v * 96f);
                    bool warpOver = ((wx + wy) & 3) < 2;
                    float lx = (u * 96f) % 1f;
                    float ly = (v * 96f) % 1f;
                    float weave = warpOver ? Mathf.Sin(lx * Mathf.PI) : Mathf.Sin(ly * Mathf.PI);

                    float borderDist = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    float borderGroove = 1f - Smoothstep(0.014f, 0.028f, borderDist);
                    float bevelEdge = Smoothstep(0.020f, 0.036f, borderDist) * (1f - Smoothstep(0.036f, 0.060f, borderDist));

                    float dI = SdfBox(u - 0.34f, v - 0.56f, 0.042f, 0.22f);
                    float dITop = SdfBox(u - 0.34f, v - 0.76f, 0.095f, 0.030f);
                    float dIBot = SdfBox(u - 0.34f, v - 0.36f, 0.095f, 0.030f);
                    float dX1 = SdfSegment(new Vector2(u, v), new Vector2(0.49f, 0.36f), new Vector2(0.76f, 0.76f)) - 0.040f;
                    float dX2 = SdfSegment(new Vector2(u, v), new Vector2(0.49f, 0.76f), new Vector2(0.76f, 0.36f)) - 0.040f;
                    float dIX = Mathf.Min(Mathf.Min(dI, Mathf.Min(dITop, dIBot)), Mathf.Min(dX1, dX2));

                    float cX = Mathf.Abs(u - 0.50f);
                    float chev1 = Mathf.Abs((v - 0.16f) - cX * 0.42f);
                    float chev2 = Mathf.Abs((v - 0.23f) - cX * 0.42f);
                    float dChev = (cX < 0.36f) ? (Mathf.Min(chev1, chev2) - 0.016f) : 1f;

                    float trimMask = 1f - Smoothstep(-0.004f, 0.005f, Mathf.Min(dIX, dChev));
                    float emAccent = (v > 0.85f && v < 0.885f && cX < 0.34f) ? 1f : 0f;

                    Color c = Color.Lerp(carbonDark, carbonLight, weave * (warpOver ? 0.9f : 0.55f));
                    c = Color.Lerp(c, silverTrim, trimMask);
                    c = Color.Lerp(c, emeraldBar, emAccent * 0.85f);
                    c *= (1f - borderGroove * 0.65f);

                    height[idx] = Mathf.Clamp01(0.50f + (weave - 0.5f) * 0.07f - borderGroove * 0.40f + trimMask * 0.22f);

                    float met = Mathf.Lerp(0.74f, 0.92f, trimMask);
                    float ao = Mathf.Clamp01(1f - borderGroove * 0.68f - (1f - weave) * 0.12f);
                    float edge = Mathf.Clamp01(bevelEdge * 0.72f + trimMask * 0.30f);
                    float smooth = Mathf.Lerp(warpOver ? 0.64f : 0.44f, 0.68f, trimMask);

                    albedo[idx] = ToColor32(c);
                    mask[idx] = new Color32(ToByte(met), ToByte(ao), ToByte(edge), ToByte(smooth));
                }
            }
        }

        private static void GeneratePerforatedFaceMesh(int size, Color32[] albedo, Color32[] mask, float[] height)
        {
            // Atom-inspired dark perforated brushed-steel face grille (staggered circular acoustic/sensor holes with crisp metallic bevels!)
            Color meshMetal = new Color(0.26f, 0.29f, 0.33f);
            Color meshRim = new Color(0.42f, 0.46f, 0.52f);
            Color holeDark = new Color(0.03f, 0.045f, 0.06f);
            float invSize = 1f / size;
            float cells = 28f;

            for (int y = 0; y < size; y++)
            {
                float v = y * invSize;
                for (int x = 0; x < size; x++)
                {
                    float u = x * invSize;
                    int idx = y * size + x;

                    // Staggered hexagonal-grid circular perforations
                    float gy = v * cells;
                    int row = Mathf.FloorToInt(gy);
                    float gx = u * cells + ((row & 1) == 1 ? 0.5f : 0f);

                    float fx = (gx % 1f) - 0.5f;
                    float fy = (gy % 1f) - 0.5f;
                    float dist = Mathf.Sqrt(fx * fx + fy * fy);

                    float inHole = 1f - Smoothstep(0.28f, 0.35f, dist);
                    float holeRim = Smoothstep(0.32f, 0.38f, dist) * (1f - Smoothstep(0.38f, 0.46f, dist));
                    float grain = ValueNoise(u * 30f, v * 180f);

                    height[idx] = Mathf.Clamp01(0.72f - inHole * 0.68f + holeRim * 0.14f + (grain - 0.5f) * 0.03f);

                    Color c = Color.Lerp(meshMetal * (0.90f + grain * 0.18f), meshRim, holeRim * 0.65f);
                    c = Color.Lerp(c, holeDark, inHole);

                    float met = Mathf.Lerp(0.86f, 0.08f, inHole);
                    float ao = Mathf.Lerp(0.95f, 0.10f, inHole);
                    float edge = Mathf.Clamp01(holeRim * 0.70f);
                    float smooth = Mathf.Lerp(0.56f, 0.14f, inHole);

                    albedo[idx] = ToColor32(c);
                    mask[idx] = new Color32(ToByte(met), ToByte(ao), ToByte(edge), ToByte(smooth));
                }
            }
        }

        private static float SdfBox(float px, float py, float bx, float by)
        {
            float dx = Mathf.Abs(px) - bx;
            float dy = Mathf.Abs(py) - by;
            float outD = Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f));
            return outD + Mathf.Min(Mathf.Max(dx, dy), 0f);
        }

        private static float SdfSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-6f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude;
        }

        private static float SdfStencilZero(float u, float v, float cx, float cy, float rx, float ry)
        {
            float outer = SdfBox(u - cx, v - cy, rx, ry) - 0.024f;
            float inner = SdfBox(u - cx, v - cy, rx * 0.46f, ry * 0.56f) - 0.012f;
            return Mathf.Max(outer, -inner);
        }

        private static float SdfStencilFour(float u, float v, float cx, float cy, float rx, float ry)
        {
            float rightVert = SdfBox(u - (cx + rx * 0.46f), v - cy, rx * 0.28f, ry);
            float midBar = SdfBox(u - cx, v - (cy - ry * 0.18f), rx, ry * 0.18f);
            float diagLeg = SdfSegment(new Vector2(u, v), new Vector2(cx - rx * 0.82f, cy - ry * 0.16f), new Vector2(cx + rx * 0.34f, cy + ry * 0.92f)) - rx * 0.26f;
            return Mathf.Min(rightVert, Mathf.Min(midBar, diagLeg));
        }

        private static Color32[] HeightToNormal(float[] h, int size, float strength)
        {
            var normals = new Color32[size * size];
            int maskIdx = size - 1;
            bool isPow2 = (size & maskIdx) == 0;

            for (int y = 0; y < size; y++)
            {
                int ym = isPow2 ? ((y - 1) & maskIdx) : (y - 1 + size) % size;
                int yp = isPow2 ? ((y + 1) & maskIdx) : (y + 1) % size;
                int row = y * size;
                int rowM = ym * size;
                int rowP = yp * size;

                for (int x = 0; x < size; x++)
                {
                    int xm = isPow2 ? ((x - 1) & maskIdx) : (x - 1 + size) % size;
                    int xp = isPow2 ? ((x + 1) & maskIdx) : (x + 1) % size;

                    float tl = h[rowM + xm];
                    float t  = h[rowM + x];
                    float tr = h[rowM + xp];
                    float l  = h[row + xm];
                    float r  = h[row + xp];
                    float bl = h[rowP + xm];
                    float b  = h[rowP + x];
                    float br = h[rowP + xp];

                    float dx = (tr + 2f * r + br) - (tl + 2f * l + bl);
                    float dy = (bl + 2f * b + br) - (tl + 2f * t + tr);

                    Vector3 n = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                    normals[row + x] = new Color32(
                        ToByte(n.x * 0.5f + 0.5f),
                        ToByte(n.y * 0.5f + 0.5f),
                        ToByte(n.z * 0.5f + 0.5f),
                        255
                    );
                }
            }
            return normals;
        }

        private static float Hash(int n)
        {
            n = (n << 13) ^ n;
            int t = (n * (n * n * 15731 + 789221) + 1376312589) & 0x7fffffff;
            return 1f - t / 1073741824f;
        }

        private static float Hash2(int x, int y)
        {
            return Mathf.Abs(Hash(x * 374761393 + y * 668265263));
        }

        private static float ValueNoise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);

            float a = Hash2(ix, iy);
            float b = Hash2(ix + 1, iy);
            float c = Hash2(ix, iy + 1);
            float d = Hash2(ix + 1, iy + 1);

            return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
        }

        private static float Fbm(float x, float y)
        {
            return 0.55f * ValueNoise(x, y)
                 + 0.30f * ValueNoise(x * 2.07f + 13.1f, y * 2.03f + 7.7f)
                 + 0.15f * ValueNoise(x * 4.11f + 29.3f, y * 4.19f + 19.4f);
        }

        private static float Smoothstep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);

        private static Color32 ToColor32(Color c) => new Color32(ToByte(c.r), ToByte(c.g), ToByte(c.b), 255);
    }
}

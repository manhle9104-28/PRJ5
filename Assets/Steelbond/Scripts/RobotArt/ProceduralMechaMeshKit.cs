using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Steelbond.RobotArt
{
    public enum MechaMeshId
    {
        // Endoskeleton (Layer 1)
        EndoVertebra = 0,
        EndoRibArch = 1,
        EndoPelvisTruss = 2,
        EndoReactorTurbine6 = 3,
        EndoReactorTurbine8 = 4,
        EndoReactorOrb = 5,
        EndoReactorCage = 6,
        EndoServoDrum = 7,
        EndoCopperCoil = 8,
        EndoLimbTruss = 9,
        EndoHydraulicCylinder = 10,
        EndoHydraulicRod = 11,
        EndoBraidedHoseLoop = 12,
        EndoClavicleYoke = 13,

        // Functional Sub-Assemblies (Layer 2)
        FuncHeadSkull = 14,
        FuncVisorIronclad = 15,
        FuncVisorObsidian = 16,
        FuncJawGrille = 17,
        FuncExhaustStack = 18,
        FuncBoxingFistIronclad = 19,
        FuncBoxingFistObsidian = 20,
        FuncCombatBoot = 21,
        FuncShoulderRamBar = 22,

        // Ironclad Mk-IV Detachable Armor Plates (Layer 3 - Slim Athletic Atom-Inspired Boxer)
        ArmorIcHeadBrow = 23,
        ArmorIcHeadJaw = 24,
        ArmorIcChestLeft = 25,
        ArmorIcChestRight = 26,
        ArmorIcBackCowl = 27,
        ArmorIcShieldPauldron = 28,
        ArmorIcRightPauldron = 29,
        ArmorIcBicepGuard = 30,
        ArmorIcForearmCuff = 31,
        ArmorIcElbowCap = 32,
        ArmorIcThighPlate = 33,
        ArmorIcShinGreave = 34,

        // Obsidian Rex Detachable Armor Plates (Layer 3 - Lean V-Taper Zeus-Inspired Champion)
        ArmorOrCrimsonCrest = 35,
        ArmorOrFaceMask = 36,
        ArmorOrSternumV = 37,
        ArmorOrPecLeft = 38,
        ArmorOrPecRight = 39,
        ArmorOrBackVentCowl = 40,
        ArmorOrRamPauldron = 41,
        ArmorOrBicepShell = 42,
        ArmorOrCrusherGauntlet = 43,
        ArmorOrThighPlate = 44,
        ArmorOrHeavyGreave = 45,
        ArmorOrHazardTrimBar = 46,

        // Sculpted Functional & Hero Additions
        FuncAbdomenSlats = 47,
        FuncFloatingKneeShieldIc = 48,
        FuncFloatingKneeShieldOr = 49,
        ArmorDecalBadge = 50,
        FuncHeadAntennas = 51,
        FuncGloveEmeraldSeam = 52,

        // Wave 5 Image-2 Sculpted Details & Shrapnel
        FuncRibbedCrown = 53,
        FuncSubframeGlowBar = 54,
        ArmorChipShard = 55,
        FuncGloveBronzePlates = 56,

        // Wave 12 ShogunPulse ("Loi Vo Si") Blender 5.3 Cinema Sculpt Parts
        ArmorSpHeadDome = 57,
        FuncSpVisorShield = 58,
        FuncSpVisorSlit = 59,
        ArmorSpHeadJaw = 60,
        ArmorSpChestLeft = 61,
        ArmorSpChestRight = 62,
        FuncSpLightningTrim = 63,
        ArmorSpAbdomenV = 64,
        ArmorSpBackSpine = 65,
        ArmorSpBackWings = 66,
        ArmorSpWingPauldron = 67,
        ArmorSpBicep = 68,
        ArmorSpForearm = 69,
        FuncSpBoxingGlove = 70,
        FuncSpGloveGoldShell = 71,
        ArmorSpThigh = 72,
        FuncSpKneeGuard = 73,
        ArmorSpShinCalf = 74,
        FuncSpCyberBoot = 75,

        // Wave 13 Continuous Torso-to-Shoulder Mechanical Linkage (Eliminates Floating Arms!)
        EndoShoulderSocketBridge = 76,

        // Wave 14 Concept 1-3 Hero Trim Overlays, Perforated Vent Grilles & Dedicated Sculpt Parts
        ArmorSpPauldronTrim = 77,
        ArmorSpChestTrim = 78,
        ArmorSpForearmTrim = 79,
        ArmorSpThighTrim = 80,
        ArmorSpShinTrim = 81,
        FuncSpBootTrim = 82,
        ArmorSpChestVents = 83,
        ArmorSpPauldronVents = 84,

        FuncOrChestGrille = 85,
        ArmorOrAbdomenBelt = 86,
        ArmorOrPauldronTrim = 87,
        ArmorOrPauldronVents = 88,
        ArmorOrChestTrim = 89,
        ArmorOrForearmTrim = 90,
        ArmorOrThighTrim = 91,
        ArmorOrShinTrim = 92,
        ArmorOrShinVent = 93,
        FuncOrStomperBoot = 94,
        FuncOrBootTrim = 95,

        ArmorIcHeadBrimTrim = 96,
        ArmorIcPauldronTrim = 97,
        ArmorIcChestTrim = 98,
        ArmorIcChestVents = 99,
        ArmorIcPelvisArmor = 100,
        ArmorIcForearmTrim = 101,
        ArmorIcThighTrim = 102,
        ArmorIcThighVent = 103,
        ArmorIcShinTrim = 104,
        ArmorIcShinVent = 105,
        FuncIcBootTrim = 106
    }

    /// <summary>
    /// High-poly procedural hard-surface mecha mesh library producing 53 sculpted Real-Steel CAD meshes
    /// calibrated to Wave 4 lean athletic humanoid proportions (Image 7 Real-Steel lineup):
    /// - Compact layered deltoid-hugging pauldrons (no giant beach-ball shoulders).
    /// - Slim chest depth and crisp V-taper into a narrow athletic waist.
    /// - Rounded padded boxing-glove fists oriented along local -Y (knuckle dome faces down the extended arm!).
    /// - Slimmer long athletic arms & legs (~49% height legs, ~1.0m arm reach).
    /// </summary>
    public static class ProceduralMechaMeshKit
    {
        public const string MeshesFolder = "Assets/Steelbond/Meshes";
        public const string ModelsFolder = "Assets/Steelbond/Models";
        public const string IroncladBlenderFbxPath = ModelsFolder + "/IroncladMkIV_BlenderParts.fbx";
        public const string ObsidianBlenderFbxPath = ModelsFolder + "/ObsidianRex_BlenderParts.fbx";
        public const string ShogunBlenderFbxPath = ModelsFolder + "/ShogunPulse_BlenderParts.fbx";

        private static readonly Dictionary<MechaMeshId, Mesh> RuntimeCache = new Dictionary<MechaMeshId, Mesh>();
        private static readonly Dictionary<string, Mesh> BlenderFbxCache = new Dictionary<string, Mesh>();
        private static bool BlenderFbxCacheLoaded;

        public static string GetMeshName(MechaMeshId id) => "Mesh_" + id.ToString();

        public static Mesh GetOrCreateMesh(MechaMeshId id)
        {
            if (RuntimeCache.TryGetValue(id, out var cached) && cached != null)
                return cached;

#if UNITY_EDITOR
            if (!BlenderFbxCacheLoaded)
                LoadBlenderFbxCacheOnly();

            if (BlenderFbxCache.TryGetValue(GetMeshName(id), out var fbxMesh) && fbxMesh != null)
            {
                RuntimeCache[id] = fbxMesh;
                return fbxMesh;
            }

            string path = $"{MeshesFolder}/{GetMeshName(id)}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (asset != null)
            {
                RuntimeCache[id] = asset;
                return asset;
            }
#endif
            Mesh built = BuildMesh(id);
            RuntimeCache[id] = built;
            return built;
        }

#if UNITY_EDITOR
        public static int LastConfiguredBlenderMeshCount { get; private set; }

        /// <summary>
        /// Configures both Blender 5.3 FBX model packs (readWriteEnabled=true, MikkTSpace tangents,
        /// imported Weighted Normals, no dummy Blender materials) and caches all sub-asset Mesh references
        /// so prefabs bind directly to the Blender-sculpted meshes!
        /// </summary>
        public static Dictionary<string, Mesh> ConfigureAndLoadBlenderFbxMeshes()
        {
            BlenderFbxCache.Clear();
            BlenderFbxCacheLoaded = true;

            string[] fbxPaths = { IroncladBlenderFbxPath, ObsidianBlenderFbxPath, ShogunBlenderFbxPath };
            for (int f = 0; f < fbxPaths.Length; f++)
            {
                string fbxPath = fbxPaths[f];
                var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (importer == null)
                {
                    AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);
                    importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                }
                if (importer == null) continue;

                bool dirty = false;
                if (!importer.isReadable) { importer.isReadable = true; dirty = true; }
                if (importer.importNormals != ModelImporterNormals.Import) { importer.importNormals = ModelImporterNormals.Import; dirty = true; }
                if (importer.importTangents != ModelImporterTangents.CalculateMikk) { importer.importTangents = ModelImporterTangents.CalculateMikk; dirty = true; }
                if (importer.importAnimation) { importer.importAnimation = false; dirty = true; }
                if (importer.importBlendShapes) { importer.importBlendShapes = false; dirty = true; }
                if (importer.importCameras) { importer.importCameras = false; dirty = true; }
                if (importer.importLights) { importer.importLights = false; dirty = true; }
                if (importer.materialImportMode != ModelImporterMaterialImportMode.None) { importer.materialImportMode = ModelImporterMaterialImportMode.None; dirty = true; }
                if (importer.meshOptimizationFlags != MeshOptimizationFlags.Everything) { importer.meshOptimizationFlags = MeshOptimizationFlags.Everything; dirty = true; }

                if (dirty)
                    importer.SaveAndReimport();

                LoadMeshesFromFbx(fbxPath);
            }

            LastConfiguredBlenderMeshCount = BlenderFbxCache.Count;
            return BlenderFbxCache;
        }

        private static void LoadBlenderFbxCacheOnly()
        {
            BlenderFbxCache.Clear();
            BlenderFbxCacheLoaded = true;
            LoadMeshesFromFbx(IroncladBlenderFbxPath);
            LoadMeshesFromFbx(ObsidianBlenderFbxPath);
            LoadMeshesFromFbx(ShogunBlenderFbxPath);
            LastConfiguredBlenderMeshCount = BlenderFbxCache.Count;
        }

        private static void LoadMeshesFromFbx(string fbxPath)
        {
            var subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            if (subAssets == null) return;
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is Mesh m && !string.IsNullOrEmpty(m.name))
                {
                    if (!BlenderFbxCache.ContainsKey(m.name))
                        BlenderFbxCache[m.name] = m;
                }
            }
        }

        public static Dictionary<MechaMeshId, Mesh> BakeAllMeshesToAssets()
        {
            EnsureFolder(MeshesFolder);
            RuntimeCache.Clear();

            var blenderMeshes = ConfigureAndLoadBlenderFbxMeshes();

            var result = new Dictionary<MechaMeshId, Mesh>();
            var values = (MechaMeshId[])Enum.GetValues(typeof(MechaMeshId));
            for (int i = 0; i < values.Length; i++)
            {
                MechaMeshId id = values[i];
                string meshName = GetMeshName(id);

                // Prefer direct Blender 5.3 FBX sub-asset mesh whenever present!
                if (blenderMeshes.TryGetValue(meshName, out Mesh fbxMesh) && fbxMesh != null)
                {
                    result[id] = fbxMesh;
                    RuntimeCache[id] = fbxMesh;
                    continue;
                }

                string assetPath = $"{MeshesFolder}/{meshName}.asset";
                Mesh fresh = BuildMesh(id);

                Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
                if (existing != null)
                {
                    // Direct mesh buffer overwrite preserves .meta GUIDs and guarantees fresh geometry on Unity 6
                    existing.Clear(false);
                    existing.indexFormat = fresh.indexFormat;
                    existing.vertices = fresh.vertices;
                    existing.normals = fresh.normals;
                    existing.tangents = fresh.tangents;
                    existing.uv = fresh.uv;
                    existing.triangles = fresh.triangles;
                    existing.RecalculateBounds();
                    UnityEngine.Object.DestroyImmediate(fresh);
                    EditorUtility.SetDirty(existing);
                    result[id] = existing;
                    RuntimeCache[id] = existing;
                }
                else
                {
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

        public static Mesh BuildMesh(MechaMeshId id)
        {
            var b = new MechaMeshBuilder { UvScale = 2.6f };
            switch (id)
            {
                // ==================== LAYER 1: SLIM ATHLETIC ENDOSKELETON ====================
                case MechaMeshId.EndoVertebra:
                    b.AddCylinder(new Vector3(0, -0.038f, 0), new Vector3(0, 0.038f, 0), 0.056f, 0.052f, 20, true, 0.007f);
                    b.AddHollowRing(Vector3.zero, Vector3.up, 0.050f, 0.066f, 0.020f, 18);
                    b.AddBeveledBox(new Vector3(0, 0, -0.062f), new Vector3(0.036f, 0.060f, 0.072f), 0.009f, Quaternion.Euler(-14f, 0, 0), 0.70f, 0.72f);
                    b.AddBeveledBox(new Vector3(-0.070f, 0.005f, -0.010f), new Vector3(0.075f, 0.026f, 0.036f), 0.006f, Quaternion.Euler(0, 14f, -8f));
                    b.AddBeveledBox(new Vector3( 0.070f, 0.005f, -0.010f), new Vector3(0.075f, 0.026f, 0.036f), 0.006f, Quaternion.Euler(0, -14f, 8f));
                    break;

                case MechaMeshId.EndoRibArch:
                    // Slim athletic curved ribcage (tight chest depth ~0.22m so guard arms never clip!)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 p0 = new Vector3(side * 0.044f, 0.014f, -0.095f);
                        Vector3 p1 = new Vector3(side * 0.195f, 0.008f, -0.068f);
                        Vector3 p2 = new Vector3(side * 0.215f, -0.005f, 0.055f);
                        Vector3 p3 = new Vector3(side * 0.105f, -0.012f, 0.112f);
                        b.AddBezierTube(p0, p1, p2, p3, 0.015f, 16, 10);
                        b.AddBeveledBox(p3 + new Vector3(-side * 0.010f, 0, 0.003f), new Vector3(0.040f, 0.028f, 0.020f), 0.005f, Quaternion.Euler(0, side * -26f, 0));
                    }
                    break;

                case MechaMeshId.EndoPelvisTruss:
                    // Compact narrow athletic pelvis saddle matching Image 7!
                    b.AddCurvedArmorPlate(new Vector3(0, 0.015f, -0.005f), 0.125f, 0.038f, 0.135f, 165f, 14, 1.02f, 0.86f, 0.011f);
                    b.AddBeveledBox(new Vector3(0, 0.015f, -0.005f), new Vector3(0.30f, 0.125f, 0.175f), 0.020f, default, 1.02f, 0.94f, 0.72f, 0.84f);
                    b.AddBeveledBox(new Vector3(0, -0.082f, 0.020f), new Vector3(0.145f, 0.125f, 0.165f), 0.018f, Quaternion.Euler(-12f, 0, 0), 1.00f, 0.94f, 0.44f, 0.66f);
                    b.AddCylinder(new Vector3(-0.185f, -0.02f, 0), new Vector3(0.185f, -0.02f, 0), 0.054f, 0.054f, 20, true, 0.008f);
                    b.AddHollowRing(new Vector3(-0.160f, -0.02f, 0), Vector3.right, 0.038f, 0.072f, 0.040f, 18);
                    b.AddHollowRing(new Vector3( 0.160f, -0.02f, 0), Vector3.right, 0.038f, 0.072f, 0.040f, 18);
                    break;

                case MechaMeshId.EndoReactorTurbine6:
                    BuildReactorTurbine(b, bladeCount: 6, outerRadius: 0.080f);
                    break;

                case MechaMeshId.EndoReactorTurbine8:
                    BuildReactorTurbine(b, bladeCount: 8, outerRadius: 0.092f);
                    break;

                case MechaMeshId.EndoReactorOrb:
                    b.AddEllipsoid(Vector3.zero, new Vector3(0.068f, 0.068f, 0.030f), 22, 14);
                    break;

                case MechaMeshId.EndoReactorCage:
                    b.AddHollowRing(new Vector3(0, 0, -0.012f), Vector3.forward, 0.076f, 0.114f, 0.065f, 22);
                    b.AddHollowRing(new Vector3(0, 0,  0.024f), Vector3.forward, 0.068f, 0.104f, 0.018f, 20);
                    for (int i = 0; i < 6; i++)
                    {
                        float deg = i * 60f;
                        float rad = deg * Mathf.Deg2Rad;
                        Vector3 finPos = new Vector3(Mathf.Cos(rad) * 0.088f, Mathf.Sin(rad) * 0.088f, 0.028f);
                        Quaternion finRot = Quaternion.Euler(0, 0, deg + 24f) * Quaternion.Euler(0, 18f, 0);
                        b.AddBeveledBox(finPos, new Vector3(0.036f, 0.016f, 0.018f), 0.003f, finRot, 0.78f, 0.82f);
                    }
                    break;

                case MechaMeshId.EndoServoDrum:
                    b.AddCylinder(new Vector3(-0.056f, 0, 0), new Vector3(0.056f, 0, 0), 0.056f, 0.056f, 20, true, 0.008f);
                    b.AddHollowRing(new Vector3(-0.042f, 0, 0), Vector3.right, 0.044f, 0.072f, 0.018f, 20);
                    b.AddHollowRing(new Vector3( 0.042f, 0, 0), Vector3.right, 0.044f, 0.072f, 0.018f, 20);
                    b.AddCylinder(new Vector3(-0.068f, 0, 0), new Vector3(0.068f, 0, 0), 0.024f, 0.024f, 12, true, 0.004f);
                    break;

                case MechaMeshId.EndoCopperCoil:
                    b.AddCylinder(new Vector3(-0.034f, 0, 0), new Vector3(0.034f, 0, 0), 0.065f, 0.065f, 20, true, 0.004f);
                    break;

                case MechaMeshId.EndoLimbTruss:
                    // Sleeker open skeletal bone frame along Y (-0.5..+0.5 normalized height)
                    b.AddBeveledBox(new Vector3(-0.026f, 0, 0), new Vector3(0.024f, 0.96f, 0.048f), 0.005f);
                    b.AddBeveledBox(new Vector3( 0.026f, 0, 0), new Vector3(0.024f, 0.96f, 0.048f), 0.005f);
                    b.AddHollowRing(new Vector3(0, -0.44f, 0), Vector3.up, 0.032f, 0.050f, 0.070f, 16);
                    b.AddHollowRing(new Vector3(0,  0.00f, 0), Vector3.up, 0.028f, 0.048f, 0.052f, 16);
                    b.AddHollowRing(new Vector3(0,  0.44f, 0), Vector3.up, 0.032f, 0.050f, 0.070f, 16);
                    b.AddCylinder(new Vector3(-0.026f, -0.40f, 0), new Vector3(0.026f, -0.04f, 0), 0.009f, 0.009f, 8, false);
                    b.AddCylinder(new Vector3( 0.026f, -0.40f, 0), new Vector3(-0.026f, -0.04f, 0), 0.009f, 0.009f, 8, false);
                    b.AddCylinder(new Vector3(-0.026f,  0.04f, 0), new Vector3(0.026f,  0.40f, 0), 0.009f, 0.009f, 8, false);
                    b.AddCylinder(new Vector3( 0.026f,  0.04f, 0), new Vector3(-0.026f,  0.40f, 0), 0.009f, 0.009f, 8, false);
                    break;

                case MechaMeshId.EndoHydraulicCylinder:
                    b.AddCylinder(new Vector3(0, 0, 0.04f), new Vector3(0, 0, 0.62f), 0.026f, 0.026f, 14, true, 0.004f);
                    b.AddHollowRing(new Vector3(0, 0, 0.08f), Vector3.forward, 0.022f, 0.035f, 0.026f, 14);
                    b.AddHollowRing(new Vector3(0, 0, 0.58f), Vector3.forward, 0.020f, 0.035f, 0.030f, 14);
                    b.AddBeveledBox(new Vector3(0, 0, 0.01f), new Vector3(0.044f, 0.044f, 0.038f), 0.006f);
                    break;

                case MechaMeshId.EndoHydraulicRod:
                    b.AddCylinder(new Vector3(0, 0, 0.03f), new Vector3(0, 0, 0.72f), 0.014f, 0.014f, 12, true, 0.003f);
                    b.AddCylinder(new Vector3(-0.020f, 0, 0.01f), new Vector3(0.020f, 0, 0.01f), 0.018f, 0.018f, 10, true, 0.003f);
                    break;

                case MechaMeshId.EndoBraidedHoseLoop:
                    b.AddBezierTube(
                        new Vector3(0, -0.14f, -0.015f),
                        new Vector3(0.020f, -0.07f, -0.075f),
                        new Vector3(0.020f,  0.07f, -0.075f),
                        new Vector3(0,  0.14f, -0.015f),
                        0.013f, 14, 10);
                    break;

                case MechaMeshId.EndoClavicleYoke:
                    b.AddBeveledBox(new Vector3(0, 0, 0), new Vector3(0.56f, 0.072f, 0.165f), 0.015f, default, 0.94f, 0.85f);
                    b.AddHollowRing(new Vector3(0, 0.048f, 0.005f), Vector3.up, 0.058f, 0.092f, 0.030f, 20);
                    b.AddHollowRing(new Vector3(0, 0.082f, 0.005f), Vector3.up, 0.054f, 0.084f, 0.024f, 20);
                    // Image-2 protective multi-ribbed mechanical boxer neck collar wrapping sides & back (open front pit for recessed LED glow!)
                    b.AddCurvedArmorPlate(new Vector3(0, 0.074f, -0.006f), 0.112f, 0.024f, 0.072f, 235f, 18, 0.94f, 1.08f, 0.007f, Quaternion.Euler(-8f, 180f, 0));
                    b.AddCurvedArmorPlate(new Vector3(0, 0.118f, -0.014f), 0.104f, 0.020f, 0.042f, 210f, 16, 0.92f, 1.04f, 0.006f, Quaternion.Euler(-12f, 180f, 0));
                    b.AddRoundedCapsule(new Vector3(-0.17f, 0.015f, 0.055f), new Vector3(-0.072f, 0.098f, 0.032f), 0.016f, 10);
                    b.AddRoundedCapsule(new Vector3( 0.17f, 0.015f, 0.055f), new Vector3( 0.072f, 0.098f, 0.032f), 0.016f, 10);
                    break;

                // ==================== LAYER 2: FUNCTIONAL SUB-ASSEMBLIES & BOXING GLOVES ====================
                case MechaMeshId.FuncHeadSkull:
                    // Sleek 1/7.5-height humanoid boxer cranium + circular ear hubs (clears CockpitCam at Z=+0.14!)
                    b.AddEllipsoid(new Vector3(0, 0.030f, -0.015f), new Vector3(0.096f, 0.118f, 0.106f), 24, 16);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddCylinder(new Vector3(s * 0.088f, 0.020f, -0.010f), new Vector3(s * 0.118f, 0.020f, -0.010f), 0.042f, 0.034f, 18, true, 0.005f);
                        b.AddHollowRing(new Vector3(s * 0.114f, 0.020f, -0.010f), Vector3.right * s, 0.018f, 0.032f, 0.010f, 16);
                    }
                    b.AddCurvedArmorPlate(new Vector3(0, 0.022f, -0.015f), 0.110f, 0.026f, 0.125f, 100f, 12, 0.88f, 0.94f, 0.007f, Quaternion.Euler(0, 180f, 0));
                    break;

                case MechaMeshId.FuncHeadAntennas:
                    b.AddHollowRing(new Vector3(-0.120f, 0.020f, -0.010f), Vector3.left,  0.014f, 0.024f, 0.007f, 16);
                    b.AddHollowRing(new Vector3( 0.120f, 0.020f, -0.010f), Vector3.right, 0.014f, 0.024f, 0.007f, 16);
                    break;

                case MechaMeshId.FuncVisorIronclad:
                    // Atom-inspired subtle glowing cyan LED eyes right behind the perforated steel face mesh!
                    b.AddEllipsoid(new Vector3(-0.036f, 0.034f, 0.095f), new Vector3(0.020f, 0.011f, 0.009f), 14, 10);
                    b.AddEllipsoid(new Vector3( 0.036f, 0.034f, 0.095f), new Vector3(0.020f, 0.011f, 0.009f), 14, 10);
                    break;

                case MechaMeshId.FuncVisorObsidian:
                    // Menacing narrow crimson stealth slit visor
                    b.AddCurvedArmorPlate(new Vector3(0, 0.032f, -0.004f), 0.106f, 0.011f, 0.016f, 76f, 14, 0.96f, 0.96f, 0.002f);
                    break;

                case MechaMeshId.FuncJawGrille:
                    // Smooth rounded dark perforated steel face mask (behind Z=+0.105 so CockpitCam is unobstructed!)
                    b.AddEllipsoid(new Vector3(0, 0.010f, 0.014f), new Vector3(0.088f, 0.100f, 0.086f), 22, 16);
                    break;

                case MechaMeshId.FuncAbdomenSlats:
                    // Narrow V-taper athletic segmented abdominal plates bridging slim chest into narrow waist!
                    for (int i = 0; i < 3; i++)
                    {
                        float t = i / 2f;
                        float y = Mathf.Lerp(0.130f, -0.045f, t);
                        float r = Mathf.Lerp(0.142f, 0.114f, t);
                        b.AddCurvedArmorPlate(new Vector3(0, y, -0.002f), r, 0.030f, 0.072f, 155f, 16, 1.04f, 0.92f, 0.008f);
                        b.AddBeveledBox(new Vector3(0, y, r + 0.012f), new Vector3(0.118f - t * 0.024f, 0.058f, 0.022f), 0.006f, Quaternion.Euler(-8f, 0, 0));
                    }
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddRoundedCapsule(new Vector3(s * 0.155f, 0.15f, 0.012f), new Vector3(s * 0.115f, -0.07f, 0.025f), 0.018f, 10);
                    }
                    break;

                case MechaMeshId.FuncExhaustStack:
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Vector3 p0 = new Vector3(s * 0.110f, -0.07f, -0.10f);
                        Vector3 p1 = new Vector3(s * 0.130f,  0.12f, -0.15f);
                        b.AddCylinder(p0, p1, 0.030f, 0.026f, 14, true, 0.004f);
                        b.AddHollowRing(Vector3.Lerp(p0, p1, 0.55f), (p1 - p0).normalized, 0.024f, 0.040f, 0.012f, 14);
                    }
                    break;

                case MechaMeshId.FuncBoxingFistIronclad:
                    BuildPaddedBoxingGlove(b, scale: 1.00f);
                    break;

                case MechaMeshId.FuncBoxingFistObsidian:
                    BuildPaddedBoxingGlove(b, scale: 1.11f);
                    break;

                case MechaMeshId.FuncGloveEmeraldSeam:
                    // Sleek subtle recessed emerald seam accent hugging Obsidian Rex's glossy black boxing glove!
                    b.AddHollowRing(new Vector3(0, -0.012f, 0), Vector3.up, 0.088f, 0.106f, 0.016f, 22);
                    b.AddCurvedArmorPlate(new Vector3(0, -0.108f, 0.008f), 0.110f, 0.012f, 0.022f, 140f, 14, 1f, 1f, 0.003f);
                    break;

                case MechaMeshId.FuncCombatBoot:
                    // Sleek grounded athletic industrial boxing boot (sole cleanly at Y = -0.079 local -> Y = 0.000 world!)
                    b.AddCylinder(new Vector3(0, 0.050f, -0.015f), new Vector3(0, 0.098f, -0.015f), 0.072f, 0.066f, 16, true, 0.007f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.020f, 0.015f), 0.098f, 0.032f, 0.095f, 170f, 14, 0.85f, 1.06f, 0.009f);
                    b.AddBeveledBox(new Vector3(0, -0.028f, 0.035f), new Vector3(0.185f, 0.092f, 0.255f), 0.018f, default, 0.84f, 0.86f, 1.0f, 1.0f);
                    b.AddBeveledBox(new Vector3(-0.048f, -0.045f, 0.180f), new Vector3(0.084f, 0.066f, 0.125f), 0.016f, default, 0.78f, 0.74f);
                    b.AddBeveledBox(new Vector3( 0.048f, -0.045f, 0.180f), new Vector3(0.084f, 0.066f, 0.125f), 0.016f, default, 0.78f, 0.74f);
                    b.AddBeveledBox(new Vector3(0, -0.034f, -0.130f), new Vector3(0.160f, 0.086f, 0.115f), 0.016f, default, 0.84f, 0.84f);
                    b.AddRoundedCapsule(new Vector3(-0.038f, 0.045f, -0.085f), new Vector3(-0.045f, -0.048f, -0.172f), 0.016f, 10);
                    b.AddRoundedCapsule(new Vector3( 0.038f, 0.045f, -0.085f), new Vector3( 0.045f, -0.048f, -0.172f), 0.016f, 10);
                    b.AddHollowRing(new Vector3(-0.078f, 0.038f, -0.015f), Vector3.left, 0.018f, 0.040f, 0.015f, 16);
                    b.AddHollowRing(new Vector3( 0.078f, 0.038f, -0.015f), Vector3.right, 0.018f, 0.040f, 0.015f, 16);
                    break;

                case MechaMeshId.FuncShoulderRamBar:
                    b.AddRoundedCapsule(new Vector3(-0.018f, -0.065f, -0.032f), new Vector3(0.012f, 0.055f, -0.032f), 0.018f, 12);
                    b.AddRoundedCapsule(new Vector3(-0.018f, -0.065f,  0.032f), new Vector3(0.012f, 0.055f,  0.032f), 0.018f, 12);
                    break;

                case MechaMeshId.FuncFloatingKneeShieldIc:
                    BuildFloatingKneeShield(b, isObsidian: false);
                    break;

                case MechaMeshId.FuncFloatingKneeShieldOr:
                    BuildFloatingKneeShield(b, isObsidian: true);
                    break;

                case MechaMeshId.ArmorDecalBadge:
                    b.AddDecalBadgePlate(Vector3.zero, 0.15f, 0.15f, 0.012f, 0.006f);
                    break;

                case MechaMeshId.FuncRibbedCrown:
                    // Image-2 dark oiled-steel ribbed skullcap dome sitting cleanly above the weathered bronze forehead brow band!
                    b.AddEllipsoid(new Vector3(0, 0.096f, -0.014f), new Vector3(0.112f, 0.082f, 0.124f), 26, 16, default, 0.0f, 0.56f);
                    for (int r = -3; r <= 3; r++)
                    {
                        float rx = r * 0.022f;
                        float archDrop = (r * r) * 0.0026f;
                        // Three smoothly curved fin segments following the skullcap dome contour front-to-back
                        b.AddBeveledBox(new Vector3(rx, 0.165f - archDrop, -0.014f), new Vector3(0.010f, 0.018f, 0.088f), 0.0025f);
                        b.AddBeveledBox(new Vector3(rx, 0.148f - archDrop,  0.048f), new Vector3(0.010f, 0.017f, 0.058f), 0.0025f, Quaternion.Euler(26f, 0, 0));
                        b.AddBeveledBox(new Vector3(rx, 0.146f - archDrop, -0.078f), new Vector3(0.010f, 0.017f, 0.064f), 0.0025f, Quaternion.Euler(-28f, 0, 0));
                    }
                    break;

                case MechaMeshId.FuncSubframeGlowBar:
                    // Sleek beveled recessed internal chassis LED strip (placed tucked inside collar/chest/arm/thigh/knee seams!)
                    b.AddBeveledBox(Vector3.zero, new Vector3(0.100f, 0.020f, 0.018f), 0.004f);
                    break;

                case MechaMeshId.ArmorChipShard:
                    // Jagged sheared metallic armor-flake shrapnel piece for physical hit ejection!
                    b.AddBeveledBox(Vector3.zero, new Vector3(0.048f, 0.026f, 0.009f), 0.0025f, Quaternion.Euler(6f, 12f, -14f), 0.65f, 0.90f, 1.05f, 0.85f);
                    b.AddBeveledBox(new Vector3(0.014f, 0.008f, 0.002f), new Vector3(0.028f, 0.016f, 0.007f), 0.002f, Quaternion.Euler(-8f, -18f, 22f), 0.55f, 0.80f);
                    break;

                case MechaMeshId.FuncGloveBronzePlates:
                    // Image-2 weathered burnished bronze-brass layered knuckle & dorsal armor plates wrapping over dark gunmetal boxing glove!
                    b.AddHollowRing(new Vector3(0, 0.022f, 0), Vector3.up, 0.078f, 0.100f, 0.028f, 22);
                    b.AddCurvedArmorPlate(new Vector3(0, -0.088f, 0.008f), 0.111f, 0.018f, 0.112f, 165f, 18, 0.94f, 0.94f, 0.007f);
                    b.AddCurvedArmorPlate(new Vector3(0, -0.158f, 0.016f), 0.102f, 0.018f, 0.078f, 150f, 16, 1.02f, 0.80f, 0.006f, Quaternion.Euler(12f, 0, 0));
                    b.AddCurvedArmorPlate(new Vector3(0, -0.195f, 0.016f), 0.078f, 0.015f, 0.042f, 130f, 14, 1.04f, 0.68f, 0.005f, Quaternion.Euler(28f, 0, 0));
                    b.AddRoundedCapsule(new Vector3(-0.084f, -0.056f, -0.022f), new Vector3(-0.078f, -0.132f, -0.036f), 0.024f, 12);
                    b.AddHexBolt(new Vector3( 0.094f, 0.018f, 0.026f), Vector3.right, 0.008f, 0.006f);
                    b.AddHexBolt(new Vector3(-0.094f, 0.018f, 0.026f), Vector3.left,  0.008f, 0.006f);
                    break;

                // ==================== LAYER 3A: IRONCLAD MK-IV (IMAGE-2 DARK GUNMETAL + BRONZE BROW/GLOVES) ====================
                case MechaMeshId.ArmorIcHeadBrow:
                    // Image-2 thick weathered burnished bronze-brass boxer forehead brow band hugging right below the dark ribbed skullcap!
                    // Strictly above Y = +0.068 so CockpitCameraAnchor at Y = +0.030 remains 100% unobstructed!
                    b.AddCurvedArmorPlate(new Vector3(0, 0.092f, -0.005f), 0.114f, 0.026f, 0.054f, 195f, 20, 0.94f, 1.04f, 0.009f, Quaternion.Euler(7f, 0, 0));
                    b.AddBeveledBox(new Vector3(0, 0.092f, 0.114f), new Vector3(0.088f, 0.044f, 0.026f), 0.007f, Quaternion.Euler(8f, 0, 0), 0.92f, 0.85f);
                    b.AddHexBolt(new Vector3(-0.106f, 0.092f, 0.048f), new Vector3(-0.85f, 0.05f, 0.50f), 0.008f, 0.006f);
                    b.AddHexBolt(new Vector3( 0.106f, 0.092f, 0.048f), new Vector3( 0.85f, 0.05f, 0.50f), 0.008f, 0.006f);
                    break;

                case MechaMeshId.ArmorIcHeadJaw:
                    b.AddCurvedArmorPlate(new Vector3(0, -0.066f, -0.004f), 0.110f, 0.022f, 0.050f, 175f, 16, 1.04f, 0.86f, 0.008f, Quaternion.Euler(-10f, 0, 0));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddCurvedArmorPlate(new Vector3(s * 0.008f, -0.022f, -0.008f), 0.110f, 0.018f, 0.086f, 45f, 8, 1.0f, 0.92f, 0.005f, Quaternion.Euler(0, s * 78f, 0));
                    }
                    break;

                case MechaMeshId.ArmorIcChestLeft:
                    BuildAtomSlimChestHalf(b, side: -1f);
                    break;

                case MechaMeshId.ArmorIcChestRight:
                    BuildAtomSlimChestHalf(b, side: 1f);
                    break;

                case MechaMeshId.ArmorIcBackCowl:
                    // Slim sculpted athletic back plate hugging the ribcage tightly
                    b.AddCurvedArmorPlate(new Vector3(0, 0.035f, -0.035f), 0.172f, 0.048f, 0.38f, 130f, 16, 0.98f, 0.80f, 0.013f, Quaternion.Euler(5f, 180f, 0));
                    b.AddLouverBank(new Vector3(-0.11f, 0.05f, -0.205f), 0.088f, 0.17f, 0.024f, 5, -24f, Quaternion.Euler(-6f, -14f, 0));
                    b.AddLouverBank(new Vector3( 0.11f, 0.05f, -0.205f), 0.088f, 0.17f, 0.024f, 5, -24f, Quaternion.Euler(-6f,  14f, 0));
                    break;

                case MechaMeshId.ArmorIcShieldPauldron:
                    // COMPACT layered deltoid-hugging pauldron (NO giant beach-ball shoulder!)
                    b.AddCurvedArmorPlate(new Vector3(0.015f, -0.025f, 0), 0.098f, 0.026f, 0.185f, 165f, 16, 0.84f, 1.04f, 0.009f, Quaternion.Euler(0, -90f, 6f));
                    b.AddCurvedArmorPlate(new Vector3(0.005f,  0.025f, 0), 0.112f, 0.020f, 0.095f, 125f, 12, 0.78f, 1.02f, 0.007f, Quaternion.Euler(0, -90f, 18f));
                    b.AddHexBolt(new Vector3(-0.115f, 0.015f,  0.048f), Vector3.left, 0.009f, 0.007f);
                    b.AddHexBolt(new Vector3(-0.115f, 0.015f, -0.048f), Vector3.left, 0.009f, 0.007f);
                    break;

                case MechaMeshId.ArmorIcRightPauldron:
                    // Compact sleek athletic right deltoid pauldron
                    b.AddCurvedArmorPlate(new Vector3(-0.015f, -0.025f, 0), 0.094f, 0.024f, 0.170f, 160f, 14, 0.84f, 1.04f, 0.009f, Quaternion.Euler(0, 90f, -6f));
                    b.AddCurvedArmorPlate(new Vector3(-0.005f,  0.025f, 0), 0.106f, 0.018f, 0.085f, 120f, 12, 0.78f, 1.02f, 0.007f, Quaternion.Euler(0, 90f, -18f));
                    break;

                case MechaMeshId.ArmorIcBicepGuard:
                    // Lean contoured athletic bicep armor (runs cleanly down -Y!)
                    b.AddCurvedArmorPlate(Vector3.zero, 0.074f, 0.024f, 0.28f, 275f, 18, 1.06f, 0.90f, 0.008f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.01f, 0), 0.088f, 0.014f, 0.16f, 110f, 10, 1.02f, 0.94f, 0.005f);
                    break;

                case MechaMeshId.ArmorIcForearmCuff:
                    // Slim tapered bronze boxing forearm sleeve leading seamlessly into the padded glove cuff!
                    b.AddCurvedArmorPlate(Vector3.zero, 0.072f, 0.026f, 0.30f, 300f, 20, 1.06f, 0.88f, 0.009f);
                    b.AddCurvedArmorPlate(new Vector3(0, -0.01f, 0), 0.088f, 0.018f, 0.21f, 120f, 12, 1.02f, 0.90f, 0.006f);
                    b.AddHollowRing(new Vector3(0, -0.140f, 0), Vector3.up, 0.058f, 0.084f, 0.024f, 18);
                    b.AddHollowRing(new Vector3(0,  0.130f, 0), Vector3.up, 0.062f, 0.088f, 0.022f, 18);
                    break;

                case MechaMeshId.ArmorIcElbowCap:
                    b.AddCurvedArmorPlate(new Vector3(0, 0, 0.005f), 0.076f, 0.022f, 0.105f, 125f, 12, 0.88f, 0.88f, 0.007f, Quaternion.Euler(8f, 180f, 0));
                    break;

                case MechaMeshId.ArmorIcThighPlate:
                    // Image-2 contoured muscular two-piece tapered thigh armor + mid-thigh recessed glow notch + outer U-shaped hydraulic stirrup!
                    // Upper flared quad armor block (Y = +0.058 .. +0.205)
                    b.AddCurvedArmorPlate(new Vector3(0, 0.132f, 0.004f), 0.092f, 0.030f, 0.152f, 290f, 20, 1.15f, 0.94f, 0.010f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.128f, 0.010f), 0.110f, 0.018f, 0.118f, 118f, 12, 1.08f, 0.90f, 0.006f);
                    // Lower tapered thigh sleeve below recessed LED gap (Y = -0.205 .. -0.014)
                    b.AddCurvedArmorPlate(new Vector3(0, -0.108f, 0.002f), 0.086f, 0.028f, 0.190f, 285f, 20, 1.02f, 0.80f, 0.010f);
                    b.AddCurvedArmorPlate(new Vector3(0, -0.095f, 0.008f), 0.100f, 0.016f, 0.140f, 108f, 12, 0.96f, 0.82f, 0.006f);
                    // Iconic Image-2 outer lateral U-shaped hydraulic stirrup bar on +X flank (mirrored cleanly on Left leg!)
                    b.AddRoundedCapsule(new Vector3(0.116f,  0.108f, 0.000f), new Vector3(0.116f, -0.118f, 0.000f), 0.012f, 10);
                    b.AddBeveledBox(new Vector3(0.098f,  0.108f, 0.000f), new Vector3(0.044f, 0.026f, 0.036f), 0.005f);
                    b.AddBeveledBox(new Vector3(0.098f, -0.118f, 0.000f), new Vector3(0.044f, 0.026f, 0.036f), 0.005f);
                    b.AddHexBolt(new Vector3(0.122f,  0.108f, 0.000f), Vector3.right, 0.008f, 0.006f);
                    b.AddHexBolt(new Vector3(0.122f, -0.118f, 0.000f), Vector3.right, 0.008f, 0.006f);
                    break;

                case MechaMeshId.ArmorIcShinGreave:
                    // Image-2 contoured sculpted athletic shin greave (NO straight tin-can tube!) + outer hydraulic brace + ankle guard
                    b.AddCurvedArmorPlate(new Vector3(0,  0.090f, 0.005f), 0.084f, 0.028f, 0.185f, 265f, 20, 1.12f, 0.92f, 0.010f);
                    b.AddCurvedArmorPlate(new Vector3(0, -0.088f, 0.002f), 0.072f, 0.026f, 0.190f, 270f, 20, 1.00f, 0.78f, 0.009f);
                    // Sculpted chamfered front shin ridge plate
                    b.AddBeveledBox(new Vector3(0, 0.015f, 0.094f), new Vector3(0.078f, 0.300f, 0.034f), 0.009f, Quaternion.Euler(-3f, 0, 0), 1.06f, 0.96f, 0.68f, 0.78f);
                    // Outer lateral shin brace bar on +X flank
                    b.AddRoundedCapsule(new Vector3(0.102f,  0.115f, -0.008f), new Vector3(0.092f, -0.145f, -0.008f), 0.010f, 10);
                    b.AddBeveledBox(new Vector3(0.088f,  0.115f, -0.008f), new Vector3(0.034f, 0.022f, 0.032f), 0.004f);
                    b.AddBeveledBox(new Vector3(0.080f, -0.145f, -0.008f), new Vector3(0.032f, 0.022f, 0.032f), 0.004f);
                    b.AddHollowRing(new Vector3(0, -0.185f, 0), Vector3.up, 0.058f, 0.084f, 0.026f, 18);
                    break;

                case MechaMeshId.ArmorOrHazardTrimBar:
                    b.AddBeveledBox(Vector3.zero, new Vector3(0.20f, 0.056f, 0.036f), 0.007f);
                    break;

                // ==================== LAYER 3B: OBSIDIAN REX (LEAN V-TAPER ZEUS PROPORTIONS) ====================
                case MechaMeshId.ArmorOrCrimsonCrest:
                    // Sleek low-profile aerodynamic jet-black domed stealth helmet (1/7.5 height, zero spikes!)
                    b.AddEllipsoid(new Vector3(0, 0.068f, -0.015f), new Vector3(0.122f, 0.106f, 0.148f), 26, 16, Quaternion.Euler(-8f, 0, 0), 0.0f, 0.58f);
                    b.AddBeveledBox(new Vector3(0, 0.158f, -0.028f), new Vector3(0.030f, 0.028f, 0.220f), 0.007f, Quaternion.Euler(-10f, 0, 0), 0.55f, 0.78f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.076f, -0.006f), 0.122f, 0.022f, 0.040f, 155f, 18, 0.90f, 1.05f, 0.007f, Quaternion.Euler(14f, 0, 0));
                    break;

                case MechaMeshId.ArmorOrFaceMask:
                    b.AddCurvedArmorPlate(new Vector3(0, -0.062f, -0.004f), 0.116f, 0.024f, 0.064f, 185f, 18, 1.04f, 0.80f, 0.009f, Quaternion.Euler(-12f, 0, 0));
                    b.AddBeveledBox(new Vector3(0, -0.078f, 0.104f), new Vector3(0.104f, 0.048f, 0.048f), 0.011f, Quaternion.Euler(-18f, 0, 0), 0.86f, 0.84f, 0.50f, 0.65f);
                    break;

                case MechaMeshId.ArmorOrSternumV:
                    // Lean V-taper jet-black sternum keel + sleek low-profile armored trap collar (slim depth!)
                    b.AddCurvedArmorPlate(new Vector3(0, -0.125f, 0.008f), 0.185f, 0.044f, 0.19f, 118f, 16, 1.08f, 0.74f, 0.013f, Quaternion.Euler(-10f, 0, 0));
                    b.AddCurvedArmorPlate(new Vector3(0,  0.220f, -0.012f), 0.165f, 0.042f, 0.120f, 220f, 18, 0.88f, 1.10f, 0.012f, Quaternion.Euler(10f, 180f, 0));
                    b.AddCurvedArmorPlate(new Vector3(0,  0.175f,  0.012f), 0.185f, 0.040f, 0.088f, 110f, 14, 0.92f, 1.04f, 0.011f, Quaternion.Euler(16f, 0, 0));
                    break;

                case MechaMeshId.ArmorOrPecLeft:
                    BuildZeusLeanPec(b, side: -1f);
                    break;

                case MechaMeshId.ArmorOrPecRight:
                    BuildZeusLeanPec(b, side: 1f);
                    break;

                case MechaMeshId.ArmorOrBackVentCowl:
                    b.AddCurvedArmorPlate(new Vector3(0, 0.04f, -0.035f), 0.205f, 0.056f, 0.44f, 138f, 18, 1.04f, 0.74f, 0.014f, Quaternion.Euler(6f, 180f, 0));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddLouverBank(new Vector3(s * 0.135f, 0.05f, -0.240f), 0.105f, 0.20f, 0.028f, 6, -26f, Quaternion.Euler(-8f, s * 16f, 0));
                        b.AddRoundedCapsule(new Vector3(s * 0.18f, 0.16f, -0.19f), new Vector3(s * 0.125f, -0.15f, -0.21f), 0.022f, 12);
                    }
                    break;

                case MechaMeshId.ArmorOrRamPauldron:
                    // COMPACT layered deltoid-hugging Zeus pauldron (REMOVED giant beach-ball sphere from Image 1!)
                    b.AddCurvedArmorPlate(new Vector3(-0.010f, -0.025f, 0), 0.118f, 0.032f, 0.215f, 175f, 18, 0.84f, 1.04f, 0.011f, Quaternion.Euler(0, 90f, -8f));
                    b.AddCurvedArmorPlate(new Vector3( 0.005f,  0.035f, 0), 0.132f, 0.024f, 0.115f, 145f, 14, 0.74f, 1.04f, 0.009f, Quaternion.Euler(0, 90f, -24f));
                    b.AddCurvedArmorPlate(new Vector3( 0.015f, -0.065f, 0), 0.132f, 0.020f, 0.115f, 120f, 12, 0.94f, 1.02f, 0.007f, Quaternion.Euler(0, 90f, -6f));
                    break;

                case MechaMeshId.ArmorOrBicepShell:
                    // Lean muscular jet-black obsidian bicep shell
                    b.AddCurvedArmorPlate(Vector3.zero, 0.088f, 0.030f, 0.30f, 295f, 20, 1.08f, 0.88f, 0.010f);
                    break;

                case MechaMeshId.ArmorOrCrusherGauntlet:
                    // TIGHTER, SLEEKER ZEUS ROTARY HYDRAULIC PILE-DRIVER FOREARM (slimmed radius 0.084m so it NEVER clips torso!)
                    b.AddCylinder(new Vector3(0, -0.165f, 0), new Vector3(0, 0.165f, 0), 0.088f, 0.078f, 22, true, 0.009f);
                    b.AddHollowRing(new Vector3(0,  0.135f, 0), Vector3.up, 0.072f, 0.102f, 0.030f, 22);
                    b.AddHollowRing(new Vector3(0,  0.000f, 0), Vector3.up, 0.078f, 0.106f, 0.026f, 22);
                    b.AddHollowRing(new Vector3(0, -0.145f, 0), Vector3.up, 0.076f, 0.108f, 0.032f, 22);
                    // 6 crisp slim circumferential chrome pile-driver rods hugging the forearm barrel!
                    for (int i = 0; i < 6; i++)
                    {
                        float ang = (i * 60f + 30f) * Mathf.Deg2Rad;
                        float cx = Mathf.Cos(ang) * 0.094f;
                        float cz = Mathf.Sin(ang) * 0.094f;
                        b.AddCylinder(new Vector3(cx, -0.150f, cz), new Vector3(cx, 0.145f, cz), 0.013f, 0.012f, 10, true, 0.003f);
                        b.AddHollowRing(new Vector3(cx, 0.055f, cz), Vector3.up, 0.011f, 0.019f, 0.018f, 10);
                    }
                    b.AddCurvedArmorPlate(new Vector3(0, -0.01f, 0), 0.104f, 0.022f, 0.27f, 105f, 12, 0.92f, 1.04f, 0.008f);
                    break;

                case MechaMeshId.ArmorOrThighPlate:
                    // Contoured muscular two-piece heavyweight jet-black thigh armor + mid-thigh recessed emerald vent notch + outer heavy hydraulic stirrup!
                    b.AddCurvedArmorPlate(new Vector3(0, 0.145f, 0.005f), 0.108f, 0.036f, 0.175f, 295f, 20, 1.16f, 0.94f, 0.012f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.140f, 0.012f), 0.128f, 0.022f, 0.138f, 124f, 14, 1.08f, 0.90f, 0.008f);
                    b.AddCurvedArmorPlate(new Vector3(0, -0.120f, 0.003f), 0.100f, 0.034f, 0.205f, 285f, 20, 1.02f, 0.82f, 0.012f);
                    b.AddCurvedArmorPlate(new Vector3(0, -0.105f, 0.010f), 0.118f, 0.020f, 0.155f, 112f, 12, 0.96f, 0.84f, 0.008f);
                    // Heavyweight outer lateral U-shaped hydraulic stirrup bar on +X flank (mirrored cleanly on Left leg!)
                    b.AddRoundedCapsule(new Vector3(0.136f,  0.125f, 0.000f), new Vector3(0.136f, -0.132f, 0.000f), 0.015f, 12);
                    b.AddBeveledBox(new Vector3(0.116f,  0.125f, 0.000f), new Vector3(0.052f, 0.030f, 0.044f), 0.006f);
                    b.AddBeveledBox(new Vector3(0.116f, -0.132f, 0.000f), new Vector3(0.052f, 0.030f, 0.044f), 0.006f);
                    break;

                case MechaMeshId.ArmorOrHeavyGreave:
                    // Contoured muscular heavyweight shin greave + sculpted shin keel + outer side brace + ankle ring
                    b.AddCurvedArmorPlate(new Vector3(0,  0.098f, 0.006f), 0.100f, 0.034f, 0.205f, 275f, 20, 1.12f, 0.94f, 0.012f);
                    b.AddCurvedArmorPlate(new Vector3(0, -0.096f, 0.003f), 0.088f, 0.032f, 0.205f, 280f, 20, 1.00f, 0.82f, 0.011f);
                    b.AddBeveledBox(new Vector3(0, 0.015f, 0.112f), new Vector3(0.094f, 0.340f, 0.042f), 0.011f, Quaternion.Euler(-4f, 0, 0), 1.08f, 0.96f, 0.72f, 0.80f);
                    b.AddRoundedCapsule(new Vector3(0.122f,  0.128f, -0.010f), new Vector3(0.112f, -0.162f, -0.010f), 0.013f, 12);
                    b.AddHollowRing(new Vector3(0, -0.205f, 0), Vector3.up, 0.070f, 0.102f, 0.032f, 20);
                    break;

                // ==================== LAYER 3C: SHOGUNPULSE PROCEDURAL FALLBACKS (Primary geometry from ShogunPulse_BlenderParts.fbx) ====================
                case MechaMeshId.ArmorSpHeadDome:
                case MechaMeshId.FuncSpVisorShield:
                case MechaMeshId.FuncSpVisorSlit:
                case MechaMeshId.ArmorSpHeadJaw:
                case MechaMeshId.ArmorSpChestLeft:
                case MechaMeshId.ArmorSpChestRight:
                case MechaMeshId.FuncSpLightningTrim:
                case MechaMeshId.ArmorSpAbdomenV:
                case MechaMeshId.ArmorSpBackSpine:
                case MechaMeshId.ArmorSpBackWings:
                case MechaMeshId.ArmorSpWingPauldron:
                case MechaMeshId.ArmorSpBicep:
                case MechaMeshId.ArmorSpForearm:
                case MechaMeshId.FuncSpBoxingGlove:
                case MechaMeshId.FuncSpGloveGoldShell:
                case MechaMeshId.ArmorSpThigh:
                case MechaMeshId.FuncSpKneeGuard:
                case MechaMeshId.ArmorSpShinCalf:
                case MechaMeshId.FuncSpCyberBoot:
                case MechaMeshId.ArmorSpPauldronTrim:
                case MechaMeshId.ArmorSpChestTrim:
                case MechaMeshId.ArmorSpForearmTrim:
                case MechaMeshId.ArmorSpThighTrim:
                case MechaMeshId.ArmorSpShinTrim:
                case MechaMeshId.FuncSpBootTrim:
                case MechaMeshId.ArmorSpChestVents:
                case MechaMeshId.ArmorSpPauldronVents:
                case MechaMeshId.FuncOrChestGrille:
                case MechaMeshId.ArmorOrAbdomenBelt:
                case MechaMeshId.ArmorOrPauldronTrim:
                case MechaMeshId.ArmorOrPauldronVents:
                case MechaMeshId.ArmorOrChestTrim:
                case MechaMeshId.ArmorOrForearmTrim:
                case MechaMeshId.ArmorOrThighTrim:
                case MechaMeshId.ArmorOrShinTrim:
                case MechaMeshId.ArmorOrShinVent:
                case MechaMeshId.FuncOrStomperBoot:
                case MechaMeshId.FuncOrBootTrim:
                case MechaMeshId.ArmorIcHeadBrimTrim:
                case MechaMeshId.ArmorIcPauldronTrim:
                case MechaMeshId.ArmorIcChestTrim:
                case MechaMeshId.ArmorIcChestVents:
                case MechaMeshId.ArmorIcPelvisArmor:
                case MechaMeshId.ArmorIcForearmTrim:
                case MechaMeshId.ArmorIcThighTrim:
                case MechaMeshId.ArmorIcThighVent:
                case MechaMeshId.ArmorIcShinTrim:
                case MechaMeshId.ArmorIcShinVent:
                case MechaMeshId.FuncIcBootTrim:
                    b.AddBeveledBox(Vector3.zero, new Vector3(0.14f, 0.14f, 0.08f), 0.01f);
                    break;

                case MechaMeshId.EndoShoulderSocketBridge:
                    // Continuous heavy mechanical Clavicle-to-Shoulder Ball-Socket Bridge spanning X = 0.08 .. 1.04 (normalized to shoulderX!)
                    // 1. Primary thick titanium clavicle-to-shoulder horizontal axle shaft
                    b.AddCylinder(new Vector3(0.10f, 0.00f, 0.00f), new Vector3(1.04f, 0.00f, 0.00f), 0.044f, 0.046f, 18, true, 0.005f);
                    // 2. Stepped flanged structural collar bearings + outer rotator-cuff ball-socket housing
                    b.AddHollowRing(new Vector3(0.56f, 0.00f, 0.00f), Vector3.right, 0.036f, 0.068f, 0.085f, 18);
                    b.AddHollowRing(new Vector3(0.84f, 0.00f, 0.00f), Vector3.right, 0.040f, 0.076f, 0.110f, 18);
                    b.AddBeveledBox(new Vector3(0.68f, 0.015f, -0.005f), new Vector3(0.46f, 0.095f, 0.125f), 0.014f, default, 0.92f, 0.88f);
                    // 3. Heavy angled rear scapular truss beam + hydraulic damper anchoring upper dorsal spine/ribcage to back of shoulder socket!
                    b.AddBeveledBox(new Vector3(0.58f, -0.065f, -0.078f), new Vector3(0.62f, 0.068f, 0.056f), 0.010f, Quaternion.Euler(0, 12f, 20f));
                    b.AddCylinder(new Vector3(0.28f, -0.155f, -0.105f), new Vector3(0.95f, -0.015f, -0.048f), 0.024f, 0.022f, 12, true, 0.003f);
                    // 4. Lower lat / armpit structural diagonal strut + curved braided power cable bundle bridging ribcage to shoulder underside!
                    b.AddCylinder(new Vector3(0.34f, -0.165f, 0.028f), new Vector3(0.96f, -0.042f, 0.018f), 0.022f, 0.020f, 12, true, 0.003f);
                    b.AddBezierTube(
                        new Vector3(0.32f, -0.130f, -0.055f),
                        new Vector3(0.56f, -0.115f, -0.095f),
                        new Vector3(0.78f, -0.075f, -0.075f),
                        new Vector3(0.96f, -0.030f, -0.025f),
                        0.016f, 12, 8);
                    break;
            }

            return b.ToMesh(GetMeshName(id));
        }

        private static void BuildReactorTurbine(MechaMeshBuilder b, int bladeCount, float outerRadius)
        {
            b.AddCylinder(new Vector3(0, 0, -0.015f), new Vector3(0, 0, 0.016f), 0.026f, 0.018f, 16, true, 0.004f);
            b.AddHollowRing(Vector3.zero, Vector3.forward, outerRadius * 0.84f, outerRadius, 0.020f, 20);
            for (int i = 0; i < bladeCount; i++)
            {
                float deg = (360f / bladeCount) * i;
                Quaternion rot = Quaternion.Euler(0, 0, deg) * Quaternion.Euler(0, 34f, 0);
                Vector3 pos = Quaternion.Euler(0, 0, deg) * new Vector3(outerRadius * 0.54f, 0, 0.003f);
                b.AddBeveledBox(pos, new Vector3(outerRadius * 0.62f, 0.020f, 0.009f), 0.0025f, rot, 0.75f, 0.85f);
            }
        }

        /// <summary>
        /// Builds a true rounded padded steel BOXING GLOVE (Images 2 & 3 — Atom & Noisy Boy inspired!):
        /// - Wrist pivot at local (0, 0, 0).
        /// - Padded knuckle striking dome points straight down local -Y (collinear with extended punch axis!).
        /// - Smooth bulbous knuckle cushion, moulded tucked boxing thumb on inner -X side (mirrored on LeftFist),
        ///   armored seam band, and flared protective wrist cuff (ZERO separate finger sticks!).
        /// </summary>
        private static void BuildPaddedBoxingGlove(MechaMeshBuilder b, float scale)
        {
            float s = scale;

            // 1. Flared protective wrist cuff wrapping seamlessly over the wrist pivot (Y = +0.065 .. -0.025)
            b.AddCylinder(new Vector3(0, -0.028f * s, 0), new Vector3(0, 0.068f * s, 0), 0.094f * s, 0.076f * s, 24, true, 0.008f * s);
            b.AddHollowRing(new Vector3(0, 0.048f * s, 0), Vector3.up, 0.070f * s, 0.092f * s, 0.022f * s, 22);
            b.AddHollowRing(new Vector3(0, -0.012f * s, 0), Vector3.up, 0.086f * s, 0.104f * s, 0.020f * s, 22);

            // 2. Smooth bulbous padded main boxing glove body (~1.6x old hand size! Centered near Y = -0.115)
            b.AddEllipsoid(new Vector3(0, -0.102f * s, 0.008f * s), new Vector3(0.106f * s, 0.118f * s, 0.102f * s), 28, 18);

            // 3. Smooth curved padded knuckle striking face protruding along -Y (main punch impact dome!)
            b.AddEllipsoid(new Vector3(0, -0.145f * s, 0.016f * s), new Vector3(0.098f * s, 0.088f * s, 0.090f * s), 26, 16);

            // 4. Curved dorsal armored glove plate & subtle knuckle seam crease (echoing Atom's bronze steel glove in Image 2!)
            b.AddCurvedArmorPlate(new Vector3(0, -0.105f * s, 0.006f * s), 0.106f * s, 0.018f * s, 0.118f * s, 145f, 16, 0.94f, 0.90f, 0.007f * s);
            b.AddCurvedArmorPlate(new Vector3(0, -0.172f * s, 0.014f * s), 0.092f * s, 0.016f * s, 0.052f * s, 130f, 14, 1.00f, 0.82f, 0.006f * s);

            // 5. Moulded tucked padded boxing thumb hugging inner palm side (-X / -Z), no loose finger sticks!
            b.AddRoundedCapsule(
                new Vector3(-0.082f * s, -0.052f * s, -0.042f * s),
                new Vector3(-0.072f * s, -0.128f * s, -0.058f * s),
                0.036f * s, 16);
            b.AddRoundedCapsule(
                new Vector3(-0.072f * s, -0.128f * s, -0.058f * s),
                new Vector3(-0.018f * s, -0.158f * s, -0.068f * s),
                0.032f * s, 16);

            // 6. Subtle palm grip roll pad & side cuff rivets
            b.AddEllipsoid(new Vector3(0.012f * s, -0.118f * s, -0.065f * s), new Vector3(0.072f * s, 0.068f * s, 0.046f * s), 18, 12);
            b.AddHexBolt(new Vector3( 0.088f * s, 0.012f * s, 0.025f * s), Vector3.right, 0.008f * s, 0.006f * s);
            b.AddHexBolt(new Vector3(-0.088f * s, 0.012f * s, 0.025f * s), Vector3.left,  0.008f * s, 0.006f * s);
        }

        private static void BuildFloatingKneeShield(MechaMeshBuilder b, bool isObsidian)
        {
            float sc = isObsidian ? 1.08f : 0.96f;
            b.AddHollowRing(new Vector3(-0.082f * sc, 0, 0), Vector3.left,  0.020f * sc, 0.048f * sc, 0.018f * sc, 18);
            b.AddHollowRing(new Vector3( 0.082f * sc, 0, 0), Vector3.right, 0.020f * sc, 0.048f * sc, 0.018f * sc, 18);
            b.AddCylinder(new Vector3(-0.092f * sc, 0, 0), new Vector3(0.092f * sc, 0, 0), 0.018f * sc, 0.018f * sc, 12, true, 0.003f);

            if (!isObsidian)
            {
                // Image-2 sculpted chunky chamfered dark-gunmetal kneecap block with side bolts!
                b.AddCurvedArmorPlate(new Vector3(0, 0.010f, 0.018f), 0.086f, 0.028f, 0.130f, 150f, 16, 0.94f, 0.90f, 0.009f, Quaternion.Euler(-8f, 0, 0));
                b.AddBeveledBox(new Vector3(0, 0.012f, 0.098f), new Vector3(0.110f, 0.088f, 0.040f), 0.011f, Quaternion.Euler(-10f, 0, 0), 0.92f, 0.88f, 0.84f, 0.84f);
                b.AddHexBolt(new Vector3(-0.042f, 0.014f, 0.118f), Vector3.forward, 0.007f, 0.006f);
                b.AddHexBolt(new Vector3( 0.042f, 0.014f, 0.118f), Vector3.forward, 0.007f, 0.006f);
            }
            else
            {
                b.AddCurvedArmorPlate(new Vector3(0, 0.016f * sc, 0.020f * sc), 0.098f * sc, 0.032f * sc, 0.148f * sc, 155f, 16, 0.88f, 0.94f, 0.011f, Quaternion.Euler(-12f, 0, 0));
                b.AddBeveledBox(new Vector3(0, 0.018f * sc, 0.114f * sc), new Vector3(0.122f * sc, 0.104f * sc, 0.044f * sc), 0.012f, Quaternion.Euler(-12f, 0, 0), 0.86f, 0.88f, 0.78f, 0.82f);
            }
        }

        private static void BuildAtomSlimChestHalf(MechaMeshBuilder b, float side)
        {
            // Image-2 sculpted dark oiled-gunmetal muscular pectoral block + recessed horizontal mid-chest slot (shows inner cyan glow!) + costal armor
            b.AddBeveledBox(
                new Vector3(side * 0.132f, 0.072f, 0.118f),
                new Vector3(0.224f, 0.168f, 0.098f),
                0.018f,
                Quaternion.Euler(8f, side * -14f, side * -4f),
                0.96f, 0.90f, 0.88f, 0.90f);

            // Lower sculpted rib armor plate with intentional 1.5cm horizontal gap below pec for recessed cyan sub-frame bleed!
            b.AddBeveledBox(
                new Vector3(side * 0.114f, -0.096f, 0.105f),
                new Vector3(0.200f, 0.118f, 0.088f),
                0.016f,
                Quaternion.Euler(-9f, side * -16f, side * 5f),
                0.96f, 0.88f, 0.78f, 0.86f);

            b.AddCurvedArmorPlate(
                new Vector3(side * 0.048f, 0.01f, 0.005f),
                0.175f, 0.036f, 0.31f, 65f, 12, 0.96f, 0.82f, 0.011f,
                Quaternion.Euler(4f, side * 52f, 0));

            // Angled sculpted shoulder-collar bevel shelf framing the recessed collarbone LED pit
            b.AddBeveledBox(
                new Vector3(side * 0.140f, 0.184f, 0.058f),
                new Vector3(0.178f, 0.058f, 0.136f),
                0.014f,
                Quaternion.Euler(18f, side * -12f, side * -14f),
                0.86f, 0.86f);

            b.AddHexBolt(new Vector3(side * 0.205f, 0.105f, 0.165f), new Vector3(side * 0.25f, 0.1f, 0.96f), 0.009f, 0.007f);
            b.AddHexBolt(new Vector3(side * 0.192f, 0.015f, 0.166f), new Vector3(side * 0.25f, 0.0f, 0.96f), 0.009f, 0.007f);
        }

        private static void BuildZeusLeanPec(MechaMeshBuilder b, float side)
        {
            // Slimmer, athletic V-taper Zeus jet-black pectoral carapace (Image 7 proportions!)
            b.AddCurvedArmorPlate(
                new Vector3(side * 0.042f, 0.052f, 0.018f),
                0.222f, 0.054f, 0.36f, 76f, 16, 1.06f, 0.76f, 0.015f,
                Quaternion.Euler(7f, side * 26f, side * -8f));

            b.AddBeveledBox(
                new Vector3(side * 0.155f, 0.088f, 0.175f),
                new Vector3(0.270f, 0.225f, 0.095f),
                0.022f,
                Quaternion.Euler(10f, side * -18f, side * -9f),
                1.02f, 0.88f, 0.76f, 0.84f);

            b.AddCurvedArmorPlate(
                new Vector3(side * 0.105f, 0.215f, 0.012f),
                0.165f, 0.046f, 0.120f, 72f, 12, 0.86f, 1.06f, 0.013f,
                Quaternion.Euler(20f, side * 24f, side * -16f));

            b.AddCurvedArmorPlate(
                new Vector3(side * 0.052f, -0.140f, 0.010f),
                0.195f, 0.042f, 0.148f, 66f, 12, 0.96f, 0.70f, 0.012f,
                Quaternion.Euler(-12f, side * 38f, side * 12f));
        }
    }
}

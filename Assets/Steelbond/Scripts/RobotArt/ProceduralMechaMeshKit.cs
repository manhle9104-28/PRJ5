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

        // Ironclad Mk-IV Detachable Armor Plates (Layer 3 - Atom-inspired Athletic Scrapyard Boxer)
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

        // Obsidian Rex Detachable Armor Plates (Layer 3 - Zeus-inspired Monolithic Jet-Black Champion)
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
        FuncHeadAntennas = 51
    }

    /// <summary>
    /// High-poly procedural hard-surface mecha mesh library producing 52 sculpted Real-Steel CAD meshes
    /// (~65k-80k tris per robot!) across all 3 mechanical layers:
    /// - IroncladMkIV: Athletic Atom-inspired underdog boxer (perforated mesh head, horizontal layered steel chest, bronze boxing arms).
    /// - ObsidianRex: Monolithic Zeus-inspired jet-black champion (sleek domed stealth helmet, sweeping curved shoulder domes, massive rotary pile-driver forearms).
    /// </summary>
    public static class ProceduralMechaMeshKit
    {
        public const string MeshesFolder = "Assets/Steelbond/Meshes";
        private static readonly Dictionary<MechaMeshId, Mesh> RuntimeCache = new Dictionary<MechaMeshId, Mesh>();

        public static string GetMeshName(MechaMeshId id) => "Mesh_" + id.ToString();

        public static Mesh GetOrCreateMesh(MechaMeshId id)
        {
            if (RuntimeCache.TryGetValue(id, out var cached) && cached != null)
                return cached;

#if UNITY_EDITOR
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
        public static Dictionary<MechaMeshId, Mesh> BakeAllMeshesToAssets()
        {
            EnsureFolder(MeshesFolder);
            RuntimeCache.Clear();

            var result = new Dictionary<MechaMeshId, Mesh>();
            var values = (MechaMeshId[])Enum.GetValues(typeof(MechaMeshId));
            for (int i = 0; i < values.Length; i++)
            {
                MechaMeshId id = values[i];
                string assetPath = $"{MeshesFolder}/{GetMeshName(id)}.asset";
                Mesh fresh = BuildMesh(id);

                Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
                if (existing != null)
                {
                    // Copy mesh buffers directly (EditorUtility.CopySerialized leaves stale vertex buffers on Unity 6 Mesh assets!)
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
            var b = new MechaMeshBuilder { UvScale = 2.4f };
            switch (id)
            {
                // ==================== LAYER 1: ENDOSKELETON ====================
                case MechaMeshId.EndoVertebra:
                    b.AddCylinder(new Vector3(0, -0.042f, 0), new Vector3(0, 0.042f, 0), 0.070f, 0.064f, 20, true, 0.009f);
                    b.AddHollowRing(Vector3.zero, Vector3.up, 0.062f, 0.080f, 0.024f, 18);
                    b.AddBeveledBox(new Vector3(0, 0, -0.078f), new Vector3(0.044f, 0.070f, 0.090f), 0.011f, Quaternion.Euler(-16f, 0, 0), 0.70f, 0.72f);
                    b.AddBeveledBox(new Vector3(-0.088f, 0.006f, -0.014f), new Vector3(0.095f, 0.032f, 0.044f), 0.008f, Quaternion.Euler(0, 14f, -8f));
                    b.AddBeveledBox(new Vector3( 0.088f, 0.006f, -0.014f), new Vector3(0.095f, 0.032f, 0.044f), 0.008f, Quaternion.Euler(0, -14f, 8f));
                    b.AddHexBolt(new Vector3(0, 0.01f, -0.124f), Vector3.back, 0.012f, 0.008f);
                    break;

                case MechaMeshId.EndoRibArch:
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 p0 = new Vector3(side * 0.052f, 0.016f, -0.135f);
                        Vector3 p1 = new Vector3(side * 0.235f, 0.010f, -0.095f);
                        Vector3 p2 = new Vector3(side * 0.270f, -0.006f, 0.080f);
                        Vector3 p3 = new Vector3(side * 0.132f, -0.014f, 0.160f);
                        b.AddBezierTube(p0, p1, p2, p3, 0.018f, 16, 12);
                        b.AddBeveledBox(p3 + new Vector3(-side * 0.014f, 0, 0.004f), new Vector3(0.048f, 0.034f, 0.026f), 0.006f, Quaternion.Euler(0, side * -28f, 0));
                    }
                    break;

                case MechaMeshId.EndoPelvisTruss:
                    b.AddCurvedArmorPlate(new Vector3(0, 0.02f, -0.01f), 0.165f, 0.052f, 0.16f, 165f, 14, 1.04f, 0.88f, 0.014f);
                    b.AddBeveledBox(new Vector3(0, 0.02f, -0.01f), new Vector3(0.40f, 0.145f, 0.24f), 0.024f, default, 1.04f, 0.96f, 0.72f, 0.84f);
                    b.AddBeveledBox(new Vector3(0, -0.092f, 0.030f), new Vector3(0.180f, 0.148f, 0.21f), 0.022f, Quaternion.Euler(-12f, 0, 0), 1.02f, 0.96f, 0.46f, 0.68f);
                    b.AddCylinder(new Vector3(-0.24f, -0.02f, 0), new Vector3(0.24f, -0.02f, 0), 0.072f, 0.072f, 22, true, 0.010f);
                    b.AddHollowRing(new Vector3(-0.21f, -0.02f, 0), Vector3.right, 0.050f, 0.094f, 0.052f, 20);
                    b.AddHollowRing(new Vector3( 0.21f, -0.02f, 0), Vector3.right, 0.050f, 0.094f, 0.052f, 20);
                    break;

                case MechaMeshId.EndoReactorTurbine6:
                    BuildReactorTurbine(b, bladeCount: 6, outerRadius: 0.098f);
                    break;

                case MechaMeshId.EndoReactorTurbine8:
                    BuildReactorTurbine(b, bladeCount: 8, outerRadius: 0.112f);
                    break;

                case MechaMeshId.EndoReactorOrb:
                    // Compact recessed internal mechanical plasma/emerald energy core (nested strictly inside ribcage!)
                    b.AddEllipsoid(Vector3.zero, new Vector3(0.082f, 0.082f, 0.038f), 24, 16);
                    break;

                case MechaMeshId.EndoReactorCage:
                    // Deep dark-titanium recessed turbine shroud housing + 6 angled mechanical iris blades
                    b.AddHollowRing(new Vector3(0, 0, -0.015f), Vector3.forward, 0.092f, 0.138f, 0.082f, 24);
                    b.AddHollowRing(new Vector3(0, 0,  0.030f), Vector3.forward, 0.082f, 0.124f, 0.022f, 22);
                    for (int i = 0; i < 6; i++)
                    {
                        float deg = i * 60f;
                        float rad = deg * Mathf.Deg2Rad;
                        Vector3 finPos = new Vector3(Mathf.Cos(rad) * 0.104f, Mathf.Sin(rad) * 0.104f, 0.036f);
                        Quaternion finRot = Quaternion.Euler(0, 0, deg + 24f) * Quaternion.Euler(0, 18f, 0);
                        b.AddBeveledBox(finPos, new Vector3(0.044f, 0.020f, 0.024f), 0.004f, finRot, 0.78f, 0.82f);
                    }
                    for (int i = 0; i < 8; i++)
                    {
                        float rad = i * 45f * Mathf.Deg2Rad;
                        b.AddHexBolt(new Vector3(Mathf.Cos(rad) * 0.118f, Mathf.Sin(rad) * 0.118f, 0.042f), Vector3.forward, 0.0075f, 0.006f);
                    }
                    break;

                case MechaMeshId.EndoServoDrum:
                    b.AddCylinder(new Vector3(-0.072f, 0, 0), new Vector3(0.072f, 0, 0), 0.072f, 0.072f, 24, true, 0.010f);
                    b.AddHollowRing(new Vector3(-0.054f, 0, 0), Vector3.right, 0.058f, 0.094f, 0.024f, 22);
                    b.AddHollowRing(new Vector3( 0.054f, 0, 0), Vector3.right, 0.058f, 0.094f, 0.024f, 22);
                    b.AddCylinder(new Vector3(-0.088f, 0, 0), new Vector3(0.088f, 0, 0), 0.030f, 0.030f, 12, true, 0.005f);
                    break;

                case MechaMeshId.EndoCopperCoil:
                    b.AddCylinder(new Vector3(-0.042f, 0, 0), new Vector3(0.042f, 0, 0), 0.084f, 0.084f, 22, true, 0.005f);
                    break;

                case MechaMeshId.EndoLimbTruss:
                    b.AddBeveledBox(new Vector3(-0.036f, 0, 0), new Vector3(0.032f, 0.96f, 0.062f), 0.006f);
                    b.AddBeveledBox(new Vector3( 0.036f, 0, 0), new Vector3(0.032f, 0.96f, 0.062f), 0.006f);
                    b.AddHollowRing(new Vector3(0, -0.44f, 0), Vector3.up, 0.042f, 0.066f, 0.085f, 18);
                    b.AddHollowRing(new Vector3(0,  0.00f, 0), Vector3.up, 0.038f, 0.062f, 0.064f, 18);
                    b.AddHollowRing(new Vector3(0,  0.44f, 0), Vector3.up, 0.042f, 0.066f, 0.085f, 18);
                    b.AddCylinder(new Vector3(-0.036f, -0.40f, 0), new Vector3(0.036f, -0.04f, 0), 0.012f, 0.012f, 10, false);
                    b.AddCylinder(new Vector3( 0.036f, -0.40f, 0), new Vector3(-0.036f, -0.04f, 0), 0.012f, 0.012f, 10, false);
                    b.AddCylinder(new Vector3(-0.036f,  0.04f, 0), new Vector3(0.036f,  0.40f, 0), 0.012f, 0.012f, 10, false);
                    b.AddCylinder(new Vector3( 0.036f,  0.04f, 0), new Vector3(-0.036f,  0.40f, 0), 0.012f, 0.012f, 10, false);
                    break;

                case MechaMeshId.EndoHydraulicCylinder:
                    b.AddCylinder(new Vector3(0, 0, 0.04f), new Vector3(0, 0, 0.62f), 0.032f, 0.032f, 16, true, 0.005f);
                    b.AddHollowRing(new Vector3(0, 0, 0.08f), Vector3.forward, 0.028f, 0.043f, 0.030f, 16);
                    b.AddHollowRing(new Vector3(0, 0, 0.58f), Vector3.forward, 0.026f, 0.043f, 0.036f, 16);
                    b.AddBeveledBox(new Vector3(0, 0, 0.01f), new Vector3(0.056f, 0.056f, 0.046f), 0.008f);
                    break;

                case MechaMeshId.EndoHydraulicRod:
                    b.AddCylinder(new Vector3(0, 0, 0.03f), new Vector3(0, 0, 0.72f), 0.017f, 0.017f, 14, true, 0.003f);
                    b.AddCylinder(new Vector3(-0.025f, 0, 0.01f), new Vector3(0.025f, 0, 0.01f), 0.022f, 0.022f, 12, true, 0.003f);
                    break;

                case MechaMeshId.EndoBraidedHoseLoop:
                    b.AddBezierTube(
                        new Vector3(0, -0.14f, -0.02f),
                        new Vector3(0.025f, -0.08f, -0.095f),
                        new Vector3(0.025f,  0.08f, -0.095f),
                        new Vector3(0,  0.14f, -0.02f),
                        0.016f, 16, 12);
                    break;

                case MechaMeshId.EndoClavicleYoke:
                    // Clean anatomical collarbone beam + ribbed mechanical neck collar rings + angled trap hydraulic braces
                    b.AddBeveledBox(new Vector3(0, 0, 0), new Vector3(0.68f, 0.088f, 0.21f), 0.018f, default, 0.94f, 0.85f);
                    b.AddHollowRing(new Vector3(0, 0.055f, 0.01f), Vector3.up, 0.072f, 0.112f, 0.036f, 22);
                    b.AddHollowRing(new Vector3(0, 0.095f, 0.01f), Vector3.up, 0.068f, 0.102f, 0.026f, 22);
                    b.AddRoundedCapsule(new Vector3(-0.20f, 0.02f, 0.07f), new Vector3(-0.085f, 0.115f, 0.04f), 0.020f, 12);
                    b.AddRoundedCapsule(new Vector3( 0.20f, 0.02f, 0.07f), new Vector3( 0.085f, 0.115f, 0.04f), 0.020f, 12);
                    break;

                // ==================== LAYER 2: FUNCTIONAL SUB-ASSEMBLIES ====================
                case MechaMeshId.FuncHeadSkull:
                    // Smooth athletic humanoid-boxer cranium + circular ear joint hubs (clears CockpitCam at Z=+0.14!)
                    b.AddEllipsoid(new Vector3(0, 0.032f, -0.016f), new Vector3(0.106f, 0.124f, 0.116f), 26, 18);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddCylinder(new Vector3(s * 0.096f, 0.022f, -0.012f), new Vector3(s * 0.130f, 0.022f, -0.012f), 0.046f, 0.038f, 20, true, 0.006f);
                        b.AddHollowRing(new Vector3(s * 0.126f, 0.022f, -0.012f), Vector3.right * s, 0.020f, 0.036f, 0.012f, 18);
                    }
                    b.AddCurvedArmorPlate(new Vector3(0, 0.025f, -0.018f), 0.122f, 0.032f, 0.135f, 100f, 12, 0.88f, 0.94f, 0.008f, Quaternion.Euler(0, 180f, 0));
                    break;

                case MechaMeshId.FuncHeadAntennas:
                    // Subtle low-profile circular ear LED accent rings + short rugged telemetry stub (classic Atom boxer silhouette!)
                    b.AddHollowRing(new Vector3(-0.132f, 0.022f, -0.012f), Vector3.left,  0.016f, 0.026f, 0.008f, 16);
                    b.AddHollowRing(new Vector3( 0.132f, 0.022f, -0.012f), Vector3.right, 0.016f, 0.026f, 0.008f, 16);
                    break;

                case MechaMeshId.FuncVisorIronclad:
                    // Atom-inspired subtle twin glowing cyan LED eyes glowing cleanly from behind the perforated steel face mesh!
                    b.AddEllipsoid(new Vector3(-0.040f, 0.036f, 0.104f), new Vector3(0.022f, 0.012f, 0.010f), 14, 10);
                    b.AddEllipsoid(new Vector3( 0.040f, 0.036f, 0.104f), new Vector3(0.022f, 0.012f, 0.010f), 14, 10);
                    break;

                case MechaMeshId.FuncVisorObsidian:
                    // Zeus-inspired menacing razor-narrow recessed crimson stealth slit visor tucked deep under sleek brow!
                    b.AddCurvedArmorPlate(new Vector3(0, 0.034f, -0.004f), 0.116f, 0.012f, 0.018f, 78f, 14, 0.96f, 0.96f, 0.002f);
                    break;

                case MechaMeshId.FuncJawGrille:
                    // Atom-inspired curved dark perforated steel mesh faceplate covering front face smoothly (behind Z=+0.114 so CockpitCam is clear!)
                    b.AddEllipsoid(new Vector3(0, 0.010f, 0.016f), new Vector3(0.098f, 0.106f, 0.094f), 24, 16);
                    break;

                case MechaMeshId.FuncAbdomenSlats:
                    // Athletic sculpted horizontal layered steel abdominal armor plates + ribbed oblique frame!
                    for (int i = 0; i < 3; i++)
                    {
                        float t = i / 2f;
                        float y = Mathf.Lerp(0.135f, -0.045f, t);
                        float r = Mathf.Lerp(0.188f, 0.158f, t);
                        b.AddCurvedArmorPlate(new Vector3(0, y, -0.002f), r, 0.038f, 0.078f, 148f, 16, 1.04f, 0.94f, 0.009f);
                        b.AddBeveledBox(new Vector3(0, y, r + 0.016f), new Vector3(0.155f - t * 0.03f, 0.064f, 0.030f), 0.008f, Quaternion.Euler(-8f, 0, 0));
                    }
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddRoundedCapsule(new Vector3(s * 0.21f, 0.16f, 0.02f), new Vector3(s * 0.15f, -0.08f, 0.04f), 0.022f, 12);
                    }
                    break;

                case MechaMeshId.FuncExhaustStack:
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Vector3 p0 = new Vector3(s * 0.135f, -0.08f, -0.14f);
                        Vector3 p1 = new Vector3(s * 0.160f,  0.14f, -0.21f);
                        b.AddCylinder(p0, p1, 0.038f, 0.032f, 16, true, 0.005f);
                        for (int k = 0; k < 3; k++)
                        {
                            float f = 0.28f + k * 0.26f;
                            b.AddHollowRing(Vector3.Lerp(p0, p1, f), (p1 - p0).normalized, 0.030f, 0.050f, 0.014f, 16);
                        }
                    }
                    break;

                case MechaMeshId.FuncBoxingFistIronclad:
                    BuildSculptedBoxingGauntlet(b, isObsidian: false);
                    break;

                case MechaMeshId.FuncBoxingFistObsidian:
                    BuildSculptedBoxingGauntlet(b, isObsidian: true);
                    break;

                case MechaMeshId.FuncCombatBoot:
                    // Sturdy athletic industrial boxing boot (grounded cleanly on Y = 0.00!)
                    b.AddCylinder(new Vector3(0, 0.055f, -0.02f), new Vector3(0, 0.105f, -0.02f), 0.088f, 0.080f, 18, true, 0.008f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.025f, 0.02f), 0.122f, 0.040f, 0.108f, 170f, 14, 0.85f, 1.06f, 0.010f);
                    b.AddBeveledBox(new Vector3(0, -0.028f, 0.035f), new Vector3(0.230f, 0.095f, 0.280f), 0.020f, default, 0.84f, 0.86f, 1.0f, 1.0f);
                    b.AddBeveledBox(new Vector3(-0.060f, -0.044f, 0.198f), new Vector3(0.105f, 0.068f, 0.140f), 0.018f, default, 0.78f, 0.74f);
                    b.AddBeveledBox(new Vector3( 0.060f, -0.044f, 0.198f), new Vector3(0.105f, 0.068f, 0.140f), 0.018f, default, 0.78f, 0.74f);
                    b.AddBeveledBox(new Vector3(0, -0.034f, -0.148f), new Vector3(0.195f, 0.088f, 0.132f), 0.018f, default, 0.84f, 0.84f);
                    b.AddRoundedCapsule(new Vector3(-0.045f, 0.05f, -0.10f), new Vector3(-0.055f, -0.050f, -0.195f), 0.020f, 12);
                    b.AddRoundedCapsule(new Vector3( 0.045f, 0.05f, -0.10f), new Vector3( 0.055f, -0.050f, -0.195f), 0.020f, 12);
                    b.AddHollowRing(new Vector3(-0.098f, 0.042f, -0.02f), Vector3.left, 0.022f, 0.050f, 0.018f, 16);
                    b.AddHollowRing(new Vector3( 0.098f, 0.042f, -0.02f), Vector3.right, 0.022f, 0.050f, 0.018f, 16);
                    break;

                case MechaMeshId.FuncShoulderRamBar:
                    // Sleek black-chrome internal shoulder hydraulic piston assembly (tucked neatly UNDER Zeus's domed shoulder, NO yellow Lego block!)
                    b.AddRoundedCapsule(new Vector3(-0.025f, -0.08f, -0.04f), new Vector3(0.015f, 0.07f, -0.04f), 0.024f, 14);
                    b.AddRoundedCapsule(new Vector3(-0.025f, -0.08f,  0.04f), new Vector3(0.015f, 0.07f,  0.04f), 0.024f, 14);
                    break;

                case MechaMeshId.FuncFloatingKneeShieldIc:
                    BuildFloatingKneeShield(b, isObsidian: false);
                    break;

                case MechaMeshId.FuncFloatingKneeShieldOr:
                    BuildFloatingKneeShield(b, isObsidian: true);
                    break;

                case MechaMeshId.ArmorDecalBadge:
                    b.AddDecalBadgePlate(Vector3.zero, 0.19f, 0.19f, 0.014f, 0.007f);
                    break;

                // ==================== LAYER 3A: IRONCLAD MK-IV (ATOM-INSPIRED ATHLETIC BOXER) ====================
                case MechaMeshId.ArmorIcHeadBrow:
                    // Atom's iconic smooth rounded weathered boxer helmet dome + thick curved brow band (clears CockpitCam Y=+0.03!)
                    b.AddEllipsoid(new Vector3(0, 0.082f, -0.014f), new Vector3(0.132f, 0.106f, 0.144f), 28, 16, default, 0.0f, 0.56f);
                    // Thick rounded protective boxer brow ridge sweeping across the forehead
                    b.AddCurvedArmorPlate(new Vector3(0, 0.088f, -0.008f), 0.130f, 0.028f, 0.050f, 175f, 18, 0.94f, 1.04f, 0.009f, Quaternion.Euler(8f, 0, 0));
                    b.AddHexBolt(new Vector3(-0.098f, 0.102f, 0.092f), new Vector3(-0.5f, 0.1f, 0.85f), 0.008f, 0.006f);
                    b.AddHexBolt(new Vector3( 0.098f, 0.102f, 0.092f), new Vector3( 0.5f, 0.1f, 0.85f), 0.008f, 0.006f);
                    break;

                case MechaMeshId.ArmorIcHeadJaw:
                    // Sleek rounded bronze/silver boxer chin & cheek rim framing the dark perforated mesh face! (below Y=+0.005)
                    b.AddCurvedArmorPlate(new Vector3(0, -0.072f, -0.004f), 0.122f, 0.026f, 0.056f, 175f, 16, 1.04f, 0.86f, 0.009f, Quaternion.Euler(-10f, 0, 0));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddCurvedArmorPlate(new Vector3(s * 0.01f, -0.025f, -0.01f), 0.122f, 0.022f, 0.095f, 45f, 8, 1.0f, 0.92f, 0.006f, Quaternion.Euler(0, s * 78f, 0));
                    }
                    break;

                case MechaMeshId.ArmorIcChestLeft:
                    BuildAtomHorizontalChestHalf(b, side: -1f);
                    break;

                case MechaMeshId.ArmorIcChestRight:
                    BuildAtomHorizontalChestHalf(b, side: 1f);
                    break;

                case MechaMeshId.ArmorIcBackCowl:
                    // Sleek curved athletic steel back armor + twin heatsink louver banks + twin hydraulic dorsal dampers
                    b.AddCurvedArmorPlate(new Vector3(0, 0.04f, -0.05f), 0.220f, 0.068f, 0.42f, 128f, 16, 0.98f, 0.82f, 0.016f, Quaternion.Euler(6f, 180f, 0));
                    b.AddLouverBank(new Vector3(-0.14f, 0.06f, -0.275f), 0.110f, 0.20f, 0.032f, 6, -24f, Quaternion.Euler(-8f, -14f, 0));
                    b.AddLouverBank(new Vector3( 0.14f, 0.06f, -0.275f), 0.110f, 0.20f, 0.032f, 6, -24f, Quaternion.Euler(-8f,  14f, 0));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddRoundedCapsule(new Vector3(s * 0.18f, 0.18f, -0.22f), new Vector3(s * 0.13f, -0.14f, -0.25f), 0.024f, 12);
                    }
                    break;

                case MechaMeshId.ArmorIcShieldPauldron:
                    // Atom-inspired sleek athletic rounded shoulder dome with riveted scrapyard reinforcement flange (compact boxer proportion!)
                    b.AddEllipsoid(new Vector3(-0.02f, 0.045f, 0), new Vector3(0.155f, 0.145f, 0.155f), 24, 14, Quaternion.Euler(0, 0, 12f), 0.0f, 0.62f);
                    b.AddCurvedArmorPlate(new Vector3(0.01f, -0.01f, 0), 0.145f, 0.038f, 0.23f, 170f, 16, 0.86f, 1.06f, 0.012f, Quaternion.Euler(0, -90f, 8f));
                    for (int r = -1; r <= 1; r++)
                    {
                        b.AddHexBolt(new Vector3(-0.165f, 0.045f, r * 0.068f), Vector3.left, 0.011f, 0.008f);
                    }
                    break;

                case MechaMeshId.ArmorIcRightPauldron:
                    // Matching streamlined rounded athletic boxer shoulder dome
                    b.AddEllipsoid(new Vector3(0.02f, 0.040f, 0), new Vector3(0.142f, 0.132f, 0.142f), 22, 14, Quaternion.Euler(0, 0, -12f), 0.0f, 0.62f);
                    b.AddCurvedArmorPlate(new Vector3(-0.01f, -0.01f, 0), 0.135f, 0.034f, 0.20f, 160f, 14, 0.86f, 1.04f, 0.011f, Quaternion.Euler(0, 90f, -8f));
                    break;

                case MechaMeshId.ArmorIcBicepGuard:
                    // Full athletic curved bronze/steel bicep shell wrapping smoothly around upper arm
                    b.AddCurvedArmorPlate(Vector3.zero, 0.106f, 0.036f, 0.23f, 250f, 18, 1.06f, 0.90f, 0.011f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.01f, 0), 0.124f, 0.020f, 0.14f, 110f, 10, 1.02f, 0.94f, 0.006f);
                    break;

                case MechaMeshId.ArmorIcForearmCuff:
                    // Muscular tapered curved Atom bronze boxing forearm shell + twin side hydraulic collars + wrist ring!
                    b.AddCurvedArmorPlate(Vector3.zero, 0.108f, 0.040f, 0.27f, 290f, 20, 0.94f, 1.08f, 0.013f);
                    b.AddCurvedArmorPlate(new Vector3(0, -0.01f, 0), 0.128f, 0.026f, 0.20f, 130f, 12, 0.92f, 1.04f, 0.009f);
                    b.AddHollowRing(new Vector3(0, -0.125f, 0), Vector3.up, 0.086f, 0.122f, 0.030f, 20);
                    b.AddHollowRing(new Vector3(0,  0.115f, 0), Vector3.up, 0.082f, 0.116f, 0.026f, 20);
                    break;

                case MechaMeshId.ArmorIcElbowCap:
                    b.AddEllipsoid(new Vector3(0, 0, -0.055f), new Vector3(0.088f, 0.082f, 0.072f), 16, 10);
                    break;

                case MechaMeshId.ArmorIcThighPlate:
                    // Fuller athletic rounded silver-titanium thigh armor (Atom's sturdy boxer thighs — never spindly!)
                    b.AddCurvedArmorPlate(Vector3.zero, 0.132f, 0.044f, 0.36f, 285f, 20, 1.12f, 0.88f, 0.014f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.02f, 0), 0.154f, 0.026f, 0.26f, 135f, 12, 1.06f, 0.92f, 0.009f);
                    break;

                case MechaMeshId.ArmorIcShinGreave:
                    // Sturdy athletic contoured shin greave wrapping cleanly around calf + ankle collar
                    b.AddCurvedArmorPlate(new Vector3(0, -0.01f, 0), 0.118f, 0.044f, 0.37f, 265f, 20, 1.08f, 0.86f, 0.014f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.01f, 0), 0.138f, 0.024f, 0.30f, 90f, 10, 0.95f, 0.86f, 0.009f);
                    b.AddHollowRing(new Vector3(0, -0.175f, 0), Vector3.up, 0.084f, 0.118f, 0.034f, 20);
                    break;

                case MechaMeshId.ArmorOrHazardTrimBar:
                    b.AddBeveledBox(Vector3.zero, new Vector3(0.24f, 0.068f, 0.042f), 0.008f);
                    break;

                // ==================== LAYER 3B: OBSIDIAN REX (ZEUS-INSPIRED MONOLITHIC JET-BLACK CHAMPION) ====================
                case MechaMeshId.ArmorOrCrimsonCrest:
                    // Zeus's sleek streamlined aerodynamic jet-black domed stealth helmet (ZERO 3-spike cartoon crown! Clears CockpitCam Y=+0.03!)
                    b.AddEllipsoid(new Vector3(0, 0.072f, -0.018f), new Vector3(0.138f, 0.118f, 0.172f), 28, 18, Quaternion.Euler(-8f, 0, 0), 0.0f, 0.58f);
                    // Sleek low-profile swept central aerodynamic crown keel (subtle stealth ridge, NOT a tall cartoon horn!)
                    b.AddBeveledBox(new Vector3(0, 0.175f, -0.035f), new Vector3(0.036f, 0.036f, 0.255f), 0.009f, Quaternion.Euler(-10f, 0, 0), 0.55f, 0.78f);
                    // Menacing low-slung swept stealth brow visor cowl overhanging the narrow crimson slit!
                    b.AddCurvedArmorPlate(new Vector3(0, 0.082f, -0.008f), 0.138f, 0.026f, 0.044f, 155f, 18, 0.90f, 1.06f, 0.008f, Quaternion.Euler(14f, 0, 0));
                    break;

                case MechaMeshId.ArmorOrFaceMask:
                    // Smooth sleek monolithic jet-black stealth jaw & cheek cowl tucked deep into Zeus's collar (below Y=+0.005!)
                    b.AddCurvedArmorPlate(new Vector3(0, -0.068f, -0.004f), 0.132f, 0.030f, 0.072f, 185f, 18, 1.04f, 0.80f, 0.010f, Quaternion.Euler(-12f, 0, 0));
                    b.AddBeveledBox(new Vector3(0, -0.086f, 0.118f), new Vector3(0.118f, 0.056f, 0.058f), 0.014f, Quaternion.Euler(-18f, 0, 0), 0.86f, 0.84f, 0.50f, 0.65f);
                    break;

                case MechaMeshId.ArmorOrSternumV:
                    // Zeus's monolithic overlapping black-chrome sternum shell + heavy arched armored high-collar trap guard!
                    b.AddCurvedArmorPlate(new Vector3(0, -0.145f, 0.015f), 0.245f, 0.058f, 0.22f, 120f, 16, 1.08f, 0.76f, 0.016f, Quaternion.Euler(-10f, 0, 0));
                    // Massive high-collar armored neck shroud framing Zeus's helmet!
                    b.AddCurvedArmorPlate(new Vector3(0, 0.255f, -0.015f), 0.205f, 0.055f, 0.155f, 225f, 18, 0.88f, 1.12f, 0.014f, Quaternion.Euler(12f, 180f, 0));
                    b.AddCurvedArmorPlate(new Vector3(0, 0.205f,  0.020f), 0.245f, 0.052f, 0.105f, 110f, 14, 0.92f, 1.05f, 0.014f, Quaternion.Euler(18f, 0, 0));
                    break;

                case MechaMeshId.ArmorOrPecLeft:
                    BuildZeusMonolithicPec(b, side: -1f);
                    break;

                case MechaMeshId.ArmorOrPecRight:
                    BuildZeusMonolithicPec(b, side: 1f);
                    break;

                case MechaMeshId.ArmorOrBackVentCowl:
                    // Sweeping curved monolithic black-chrome dorsal carapace + twin heavy radiator louvers + stabilizer cylinders
                    b.AddCurvedArmorPlate(new Vector3(0, 0.05f, -0.05f), 0.268f, 0.082f, 0.50f, 140f, 18, 1.04f, 0.76f, 0.018f, Quaternion.Euler(7f, 180f, 0));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddLouverBank(new Vector3(s * 0.175f, 0.06f, -0.320f), 0.130f, 0.24f, 0.036f, 6, -28f, Quaternion.Euler(-10f, s * 16f, 0));
                        b.AddRoundedCapsule(new Vector3(s * 0.23f, 0.18f, -0.25f), new Vector3(s * 0.16f, -0.16f, -0.28f), 0.028f, 12);
                    }
                    break;

                case MechaMeshId.ArmorOrRamPauldron:
                    // Zeus's iconic MASSIVE sweeping curved domed jet-black obsidian shoulder pauldron (ZERO boxy Lego wings or bright yellow blocks!)
                    b.AddEllipsoid(new Vector3(0.03f, 0.065f, 0), new Vector3(0.215f, 0.195f, 0.215f), 28, 16, Quaternion.Euler(0, 0, -14f), 0.0f, 0.62f);
                    // Layered overlapping curved outer shoulder carapace hugging the upper arm seamlessly
                    b.AddCurvedArmorPlate(new Vector3(0.01f, -0.015f, 0), 0.195f, 0.054f, 0.28f, 185f, 18, 0.88f, 1.06f, 0.016f, Quaternion.Euler(0, 90f, -10f));
                    b.AddCurvedArmorPlate(new Vector3(0.03f, -0.045f, 0), 0.218f, 0.032f, 0.18f, 130f, 14, 0.94f, 1.04f, 0.010f, Quaternion.Euler(0, 90f, -10f));
                    b.AddLouverBank(new Vector3(0.215f, 0.05f, 0), 0.16f, 0.075f, 0.022f, 3, 24f, Quaternion.Euler(0, 90f, -18f));
                    break;

                case MechaMeshId.ArmorOrBicepShell:
                    // Hulking curved cylindrical obsidian bicep armor
                    b.AddCurvedArmorPlate(Vector3.zero, 0.132f, 0.046f, 0.26f, 290f, 20, 1.06f, 0.88f, 0.014f);
                    break;

                case MechaMeshId.ArmorOrCrusherGauntlet:
                    // ZEUS SIGNATURE: MASSIVE ROTARY HYDRAULIC PILE-DRIVER FOREARM GAUNTLET!
                    // Hulking cylindrical black-chrome/obsidian drum ringed by 6 exposed circumferential pile-driver hydraulic pistons + heavy rotary collars!
                    b.AddCylinder(new Vector3(0, -0.155f, 0), new Vector3(0, 0.155f, 0), 0.148f, 0.126f, 24, true, 0.012f);
                    // Heavy flanged rotary shock-absorber collars at elbow, mid-forearm, and wrist
                    b.AddHollowRing(new Vector3(0,  0.125f, 0), Vector3.up, 0.118f, 0.162f, 0.042f, 24);
                    b.AddHollowRing(new Vector3(0, -0.010f, 0), Vector3.up, 0.128f, 0.168f, 0.036f, 24);
                    b.AddHollowRing(new Vector3(0, -0.135f, 0), Vector3.up, 0.122f, 0.172f, 0.046f, 24);
                    // 6 heavy external circumferential hydraulic pile-driver piston barrels wrapping the forearm!
                    for (int i = 0; i < 6; i++)
                    {
                        float ang = (i * 60f + 30f) * Mathf.Deg2Rad;
                        float cx = Mathf.Cos(ang) * 0.154f;
                        float cz = Mathf.Sin(ang) * 0.154f;
                        b.AddCylinder(new Vector3(cx, -0.145f, cz), new Vector3(cx, 0.140f, cz), 0.022f, 0.020f, 12, true, 0.004f);
                        b.AddHollowRing(new Vector3(cx, 0.06f, cz), Vector3.up, 0.018f, 0.030f, 0.024f, 10);
                    }
                    // Heavy curved dorsal armor impact shield down outer face
                    b.AddCurvedArmorPlate(new Vector3(0, -0.01f, 0), 0.172f, 0.034f, 0.26f, 105f, 12, 0.90f, 1.06f, 0.011f);
                    break;

                case MechaMeshId.ArmorOrThighPlate:
                    // Thick muscular curved jet-black obsidian thigh carapace
                    b.AddCurvedArmorPlate(Vector3.zero, 0.156f, 0.054f, 0.41f, 295f, 20, 1.12f, 0.88f, 0.016f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.02f, 0), 0.180f, 0.032f, 0.30f, 130f, 14, 1.05f, 0.90f, 0.011f);
                    break;

                case MechaMeshId.ArmorOrHeavyGreave:
                    // Monolithic curved jet-black heavyweight shin greave + heavy armored ankle collar
                    b.AddCurvedArmorPlate(new Vector3(0, -0.01f, 0), 0.145f, 0.054f, 0.43f, 285f, 20, 0.96f, 1.12f, 0.016f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.02f, 0), 0.172f, 0.034f, 0.35f, 110f, 12, 0.90f, 1.06f, 0.012f);
                    b.AddHollowRing(new Vector3(0, -0.205f, 0), Vector3.up, 0.105f, 0.148f, 0.044f, 20);
                    break;
            }

            return b.ToMesh(GetMeshName(id));
        }

        private static void BuildReactorTurbine(MechaMeshBuilder b, int bladeCount, float outerRadius)
        {
            b.AddCylinder(new Vector3(0, 0, -0.018f), new Vector3(0, 0, 0.020f), 0.032f, 0.022f, 18, true, 0.004f);
            b.AddHollowRing(Vector3.zero, Vector3.forward, outerRadius * 0.84f, outerRadius, 0.024f, 22);
            for (int i = 0; i < bladeCount; i++)
            {
                float deg = (360f / bladeCount) * i;
                Quaternion rot = Quaternion.Euler(0, 0, deg) * Quaternion.Euler(0, 34f, 0);
                Vector3 pos = Quaternion.Euler(0, 0, deg) * new Vector3(outerRadius * 0.54f, 0, 0.004f);
                b.AddBeveledBox(pos, new Vector3(outerRadius * 0.62f, 0.024f, 0.010f), 0.003f, rot, 0.75f, 0.85f);
            }
        }

        private static void BuildSculptedBoxingGauntlet(MechaMeshBuilder b, bool isObsidian)
        {
            float sc = isObsidian ? 1.24f : 1.04f;

            // Heavy hydraulic wrist shock-absorber collar
            b.AddCylinder(new Vector3(0, 0.07f * sc, -0.02f), new Vector3(0, 0.135f * sc, -0.02f), 0.080f * sc, 0.090f * sc, 20, true, 0.008f);
            b.AddHollowRing(new Vector3(0, 0.10f * sc, -0.02f), Vector3.up, 0.078f * sc, 0.102f * sc, 0.026f * sc, 20);

            // Smooth rounded curved boxing-glove metacarpal shell
            b.AddEllipsoid(new Vector3(0, 0.005f * sc, 0.015f * sc), new Vector3(0.118f * sc, 0.102f * sc, 0.122f * sc), 22, 14);
            b.AddCurvedArmorPlate(new Vector3(0, 0.018f * sc, 0.005f * sc), 0.120f * sc, 0.030f * sc, 0.130f * sc, 165f, 16, 0.92f, 1.04f, 0.011f);

            // 4 articulated rounded hydraulic fingers curled tightly into a heavyweight fighting fist!
            for (int i = 0; i < 4; i++)
            {
                float fx = (-0.068f + i * 0.045f) * sc;
                b.AddSphere(new Vector3(fx, 0.008f * sc, 0.118f * sc), 0.023f * sc, 12, 8);
                b.AddRoundedCapsule(new Vector3(fx, 0.005f * sc, 0.120f * sc), new Vector3(fx, -0.062f * sc, 0.112f * sc), 0.021f * sc, 10);
                b.AddRoundedCapsule(new Vector3(fx, -0.062f * sc, 0.112f * sc), new Vector3(fx, -0.082f * sc, 0.042f * sc), 0.019f * sc, 10);
            }

            // Curved armored thumb guard wrapping across inner palm
            b.AddRoundedCapsule(new Vector3(-0.098f * sc, -0.015f * sc, 0.015f * sc), new Vector3(-0.086f * sc, -0.055f * sc, 0.098f * sc), 0.027f * sc, 12);
            b.AddRoundedCapsule(new Vector3(-0.086f * sc, -0.055f * sc, 0.098f * sc), new Vector3(-0.032f * sc, -0.052f * sc, 0.128f * sc), 0.024f * sc, 12);

            if (!isObsidian)
            {
                // Atom-inspired curved smooth bronze boxing knuckle plate + twin subtle hydraulic impact rams!
                b.AddCurvedArmorPlate(new Vector3(0, 0.028f * sc, 0.018f * sc), 0.130f * sc, 0.026f * sc, 0.072f * sc, 120f, 12, 0.96f, 0.96f, 0.008f);
                b.AddCylinder(new Vector3(-0.048f, 0.028f, 0.105f), new Vector3(-0.048f, 0.028f, 0.160f), 0.023f, 0.020f, 14, true, 0.005f);
                b.AddCylinder(new Vector3( 0.048f, 0.028f, 0.105f), new Vector3( 0.048f, 0.028f, 0.160f), 0.023f, 0.020f, 14, true, 0.005f);
            }
            else
            {
                // Zeus-inspired colossal smooth beveled black-chrome heavyweight impact knuckle ram block (sleek machined brutality!)
                b.AddCurvedArmorPlate(new Vector3(0, 0.028f * sc, 0.020f * sc), 0.136f * sc, 0.034f * sc, 0.088f * sc, 130f, 14, 0.94f, 0.98f, 0.010f);
                for (int i = 0; i < 4; i++)
                {
                    float ang = Mathf.Lerp(-22f, 22f, i / 3f) * Mathf.Deg2Rad;
                    Vector3 sPos = new Vector3(Mathf.Sin(ang) * 0.146f * sc, 0.030f * sc, 0.022f * sc + Mathf.Cos(ang) * 0.142f * sc);
                    b.AddBeveledBox(sPos, new Vector3(0.036f * sc, 0.056f * sc, 0.032f * sc), 0.008f * sc, Quaternion.Euler(0, Mathf.Lerp(-16f, 16f, i / 3f), 0));
                }
            }
        }

        private static void BuildFloatingKneeShield(MechaMeshBuilder b, bool isObsidian)
        {
            float sc = isObsidian ? 1.15f : 1.02f;
            b.AddHollowRing(new Vector3(-0.108f * sc, 0, 0), Vector3.left, 0.026f * sc, 0.064f * sc, 0.024f * sc, 20);
            b.AddHollowRing(new Vector3( 0.108f * sc, 0, 0), Vector3.right, 0.026f * sc, 0.064f * sc, 0.024f * sc, 20);
            b.AddCylinder(new Vector3(-0.122f * sc, 0, 0), new Vector3(0.122f * sc, 0, 0), 0.024f * sc, 0.024f * sc, 14, true, 0.004f);

            if (!isObsidian)
            {
                // Atom-inspired smooth rounded silver-titanium boxing kneecap
                b.AddCurvedArmorPlate(new Vector3(0, 0.015f, 0.022f), 0.120f, 0.038f, 0.160f, 145f, 14, 0.90f, 0.88f, 0.012f, Quaternion.Euler(-10f, 0, 0));
            }
            else
            {
                // Zeus-inspired heavy monolithic curved obsidian knee ram guard
                b.AddCurvedArmorPlate(new Vector3(0, 0.022f * sc, 0.026f * sc), 0.136f * sc, 0.044f * sc, 0.185f * sc, 155f, 16, 0.86f, 0.94f, 0.014f, Quaternion.Euler(-12f, 0, 0));
            }
        }

        private static void BuildAtomHorizontalChestHalf(MechaMeshBuilder b, float side)
        {
            // ATOM SIGNATURE: Heavy layered HORIZONTAL weathered silver-steel pectoral slabs meeting closely at sternum (only ~2cm vertical seam!)
            // Completely conceals the internal round turbine in FullArmor, revealing it dramatically on Armor Detach or EndoskeletonOnly!
            b.AddBeveledBox(
                new Vector3(side * 0.148f, 0.068f, 0.172f),
                new Vector3(0.282f, 0.220f, 0.148f),
                0.022f,
                Quaternion.Euler(8f, side * -12f, side * -3f),
                0.96f, 0.90f, 0.92f, 0.92f);

            // Second layered lower horizontal steel chest/rib slab stepping smoothly into the athletic waist
            b.AddBeveledBox(
                new Vector3(side * 0.138f, -0.105f, 0.152f),
                new Vector3(0.258f, 0.142f, 0.128f),
                0.020f,
                Quaternion.Euler(-10f, side * -15f, side * 5f),
                0.96f, 0.90f, 0.82f, 0.86f);

            // Smooth curved outer rib wrap connecting chest slab seamlessly around the flank
            b.AddCurvedArmorPlate(
                new Vector3(side * 0.06f, 0.01f, 0.01f),
                0.228f, 0.046f, 0.34f, 65f, 12, 0.96f, 0.84f, 0.013f,
                Quaternion.Euler(4f, side * 52f, 0));

            // Sculpted curved clavicle shoulder collar frame
            b.AddBeveledBox(
                new Vector3(side * 0.160f, 0.205f, 0.085f),
                new Vector3(0.225f, 0.072f, 0.175f),
                0.016f,
                Quaternion.Euler(20f, side * -10f, side * -12f),
                0.86f, 0.86f);

            // Subtle machined rivets along horizontal armor block edge
            b.AddHexBolt(new Vector3(side * 0.255f, 0.115f, 0.228f), new Vector3(side * 0.25f, 0.1f, 0.96f), 0.011f, 0.008f);
            b.AddHexBolt(new Vector3(side * 0.240f, 0.010f, 0.232f), new Vector3(side * 0.25f, 0.0f, 0.96f), 0.011f, 0.008f);
        }

        private static void BuildZeusMonolithicPec(MechaMeshBuilder b, float side)
        {
            // ZEUS SIGNATURE: Massive sweeping curved overlapping jet-black obsidian pectoral carapace
            // leaving only a tight recessed armored emerald vent channel down the center sternum!
            b.AddCurvedArmorPlate(
                new Vector3(side * 0.048f, 0.055f, 0.025f),
                0.282f, 0.072f, 0.39f, 78f, 16, 1.06f, 0.80f, 0.018f,
                Quaternion.Euler(8f, side * 26f, side * -8f));

            // Layered smooth curved upper pectoral overhang armor meeting closely near sternum
            b.AddBeveledBox(
                new Vector3(side * 0.180f, 0.095f, 0.228f),
                new Vector3(0.320f, 0.248f, 0.118f),
                0.028f,
                Quaternion.Euler(12f, side * -18f, side * -9f),
                1.02f, 0.88f, 0.80f, 0.84f);

            // Swept heavy layered trap/collar armor rising smoothly around Zeus's tucked stealth helmet!
            b.AddCurvedArmorPlate(
                new Vector3(side * 0.125f, 0.245f, 0.02f),
                0.205f, 0.062f, 0.145f, 75f, 12, 0.86f, 1.06f, 0.016f,
                Quaternion.Euler(22f, side * 24f, side * -18f));

            // Lower swept oblique rib prow
            b.AddCurvedArmorPlate(
                new Vector3(side * 0.065f, -0.155f, 0.015f),
                0.255f, 0.054f, 0.165f, 68f, 12, 0.96f, 0.74f, 0.014f,
                Quaternion.Euler(-12f, side * 38f, side * 12f));
        }
    }
}

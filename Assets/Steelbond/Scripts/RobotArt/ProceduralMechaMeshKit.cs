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

        // Ironclad Mk-IV Detachable Armor Plates (Layer 3)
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

        // Obsidian Rex Detachable Armor Plates (Layer 3)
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

        // Wave 2 AAA Sculpted Additions
        FuncAbdomenSlats = 47,
        FuncFloatingKneeShieldIc = 48,
        FuncFloatingKneeShieldOr = 49,
        ArmorDecalBadge = 50,
        FuncHeadAntennas = 51
    }

    /// <summary>
    /// High-poly procedural hard-surface mecha mesh library producing 52 sculpted, curved, beveled CAD meshes
    /// (~60k-75k tris per robot!) across all 3 mechanical layers (Endoskeleton, Functional Sub-Assemblies, Detachable Armor).
    /// Persists real .asset Mesh files into Assets/Steelbond/Meshes/ when baked in Editor.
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
                    EditorUtility.CopySerialized(fresh, existing);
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
                // ==================== LAYER 1: HIGH-POLY ENDOSKELETON ====================
                case MechaMeshId.EndoVertebra:
                    // Sculpted machined spinal drum + curved dorsal fin + twin transverse actuator flanges + cable collars
                    b.AddCylinder(new Vector3(0, -0.042f, 0), new Vector3(0, 0.042f, 0), 0.072f, 0.066f, 20, true, 0.009f);
                    b.AddHollowRing(new Vector3(0, 0, 0), Vector3.up, 0.064f, 0.082f, 0.024f, 18);
                    b.AddBeveledBox(new Vector3(0, 0, -0.082f), new Vector3(0.044f, 0.072f, 0.095f), 0.011f, Quaternion.Euler(-16f, 0, 0), 0.70f, 0.72f);
                    b.AddBeveledBox(new Vector3(-0.092f, 0.006f, -0.014f), new Vector3(0.100f, 0.034f, 0.046f), 0.008f, Quaternion.Euler(0, 14f, -8f));
                    b.AddBeveledBox(new Vector3( 0.092f, 0.006f, -0.014f), new Vector3(0.100f, 0.034f, 0.046f), 0.008f, Quaternion.Euler(0, -14f, 8f));
                    b.AddHexBolt(new Vector3(0, 0.01f, -0.128f), Vector3.back, 0.013f, 0.009f);
                    break;

                case MechaMeshId.EndoRibArch:
                    // Swept high-segment arched titanium ribs with machined sternum flanges
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 p0 = new Vector3(side * 0.055f, 0.018f, -0.145f);
                        Vector3 p1 = new Vector3(side * 0.265f, 0.012f, -0.105f);
                        Vector3 p2 = new Vector3(side * 0.305f, -0.006f, 0.095f);
                        Vector3 p3 = new Vector3(side * 0.148f, -0.016f, 0.188f);
                        b.AddBezierTube(p0, p1, p2, p3, 0.019f, 18, 12);
                        b.AddBeveledBox(p3 + new Vector3(-side * 0.015f, 0, 0.005f), new Vector3(0.052f, 0.038f, 0.028f), 0.007f, Quaternion.Euler(0, side * -28f, 0));
                        b.AddHexBolt(p3 + new Vector3(-side * 0.01f, 0, 0.019f), Vector3.forward, 0.009f, 0.006f);
                    }
                    break;

                case MechaMeshId.EndoPelvisTruss:
                    // Sculpted heavy industrial hydraulic pelvis saddle + dual bearing sockets + angled groin guard
                    b.AddCurvedArmorPlate(new Vector3(0, 0.02f, -0.01f), 0.165f, 0.052f, 0.16f, 160f, 14, 1.05f, 0.88f, 0.014f);
                    b.AddBeveledBox(new Vector3(0, 0.02f, -0.01f), new Vector3(0.42f, 0.145f, 0.24f), 0.024f, default, 1.06f, 0.96f, 0.72f, 0.84f);
                    b.AddBeveledBox(new Vector3(0, -0.095f, 0.032f), new Vector3(0.185f, 0.15f, 0.21f), 0.022f, Quaternion.Euler(-12f, 0, 0), 1.02f, 0.96f, 0.46f, 0.68f);
                    b.AddCylinder(new Vector3(-0.25f, -0.02f, 0), new Vector3(0.25f, -0.02f, 0), 0.072f, 0.072f, 22, true, 0.010f);
                    b.AddHollowRing(new Vector3(-0.22f, -0.02f, 0), Vector3.right, 0.050f, 0.094f, 0.052f, 20);
                    b.AddHollowRing(new Vector3( 0.22f, -0.02f, 0), Vector3.right, 0.050f, 0.094f, 0.052f, 20);
                    b.AddHexBolt(new Vector3(-0.14f, 0.04f, 0.145f), Vector3.forward, 0.013f, 0.009f);
                    b.AddHexBolt(new Vector3( 0.14f, 0.04f, 0.145f), Vector3.forward, 0.013f, 0.009f);
                    break;

                case MechaMeshId.EndoReactorTurbine6:
                    BuildReactorTurbine(b, bladeCount: 6, outerRadius: 0.122f);
                    break;

                case MechaMeshId.EndoReactorTurbine8:
                    BuildReactorTurbine(b, bladeCount: 8, outerRadius: 0.142f);
                    break;

                case MechaMeshId.EndoReactorOrb:
                    // Recessed lenticular plasma/furnace core dome sitting cleanly BEHIND the spinning turbine blades!
                    b.AddEllipsoid(Vector3.zero, new Vector3(0.105f, 0.105f, 0.052f), 28, 18);
                    break;

                case MechaMeshId.EndoReactorCage:
                    // Deep machined dark-titanium Arc-Reactor containment housing + 6 angled mechanical iris shroud fins + 12 perimeter bolts!
                    b.AddHollowRing(new Vector3(0, 0, -0.015f), Vector3.forward, 0.114f, 0.166f, 0.095f, 28);
                    b.AddHollowRing(new Vector3(0, 0,  0.036f), Vector3.forward, 0.102f, 0.148f, 0.026f, 24);
                    b.AddHollowRing(new Vector3(0, 0,  0.048f), Vector3.forward, 0.126f, 0.154f, 0.016f, 24);
                    // 6 angled radial mechanical iris shroud fins framing the spinning turbine
                    for (int i = 0; i < 6; i++)
                    {
                        float deg = i * 60f;
                        float rad = deg * Mathf.Deg2Rad;
                        Vector3 finPos = new Vector3(Mathf.Cos(rad) * 0.128f, Mathf.Sin(rad) * 0.128f, 0.044f);
                        Quaternion finRot = Quaternion.Euler(0, 0, deg + 24f) * Quaternion.Euler(0, 18f, 0);
                        b.AddBeveledBox(finPos, new Vector3(0.056f, 0.024f, 0.028f), 0.004f, finRot, 0.78f, 0.82f);
                    }
                    // 12 precision socket bolts around outer flange
                    for (int i = 0; i < 12; i++)
                    {
                        float rad = i * 30f * Mathf.Deg2Rad;
                        Vector3 pBolt = new Vector3(Mathf.Cos(rad) * 0.144f, Mathf.Sin(rad) * 0.144f, 0.052f);
                        b.AddHexBolt(pBolt, Vector3.forward, 0.0085f, 0.007f);
                    }
                    break;

                case MechaMeshId.EndoServoDrum:
                    // High-poly flanged spoked rotary servo motor drum (axis along X)
                    b.AddCylinder(new Vector3(-0.074f, 0, 0), new Vector3(0.074f, 0, 0), 0.074f, 0.074f, 24, true, 0.010f);
                    b.AddHollowRing(new Vector3(-0.056f, 0, 0), Vector3.right, 0.060f, 0.096f, 0.024f, 24);
                    b.AddHollowRing(new Vector3( 0.056f, 0, 0), Vector3.right, 0.060f, 0.096f, 0.024f, 24);
                    b.AddCylinder(new Vector3(-0.092f, 0, 0), new Vector3(0.092f, 0, 0), 0.032f, 0.032f, 12, true, 0.005f);
                    for (int i = 0; i < 8; i++)
                    {
                        float ang = i * 45f * Mathf.Deg2Rad;
                        Vector3 off = new Vector3(0, Mathf.Cos(ang) * 0.068f, Mathf.Sin(ang) * 0.068f);
                        b.AddHexBolt(new Vector3(-0.074f, off.y, off.z), Vector3.left, 0.008f, 0.007f);
                        b.AddHexBolt(new Vector3( 0.074f, off.y, off.z), Vector3.right, 0.008f, 0.007f);
                    }
                    break;

                case MechaMeshId.EndoCopperCoil:
                    b.AddCylinder(new Vector3(-0.044f, 0, 0), new Vector3(0.044f, 0, 0), 0.086f, 0.086f, 24, true, 0.005f);
                    break;

                case MechaMeshId.EndoLimbTruss:
                    // Open twin-spar milled titanium skeletal bone frame with machined collar rings & X-truss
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
                    b.AddCylinder(new Vector3(0, 0, 0.04f), new Vector3(0, 0, 0.62f), 0.033f, 0.033f, 18, true, 0.005f);
                    b.AddHollowRing(new Vector3(0, 0, 0.08f), Vector3.forward, 0.028f, 0.044f, 0.032f, 16);
                    b.AddHollowRing(new Vector3(0, 0, 0.34f), Vector3.forward, 0.030f, 0.040f, 0.022f, 16);
                    b.AddHollowRing(new Vector3(0, 0, 0.58f), Vector3.forward, 0.026f, 0.044f, 0.038f, 16);
                    b.AddBeveledBox(new Vector3(0, 0, 0.01f), new Vector3(0.058f, 0.058f, 0.048f), 0.008f);
                    break;

                case MechaMeshId.EndoHydraulicRod:
                    b.AddCylinder(new Vector3(0, 0, 0.03f), new Vector3(0, 0, 0.72f), 0.017f, 0.017f, 16, true, 0.003f);
                    b.AddCylinder(new Vector3(-0.026f, 0, 0.01f), new Vector3(0.026f, 0, 0.01f), 0.022f, 0.022f, 12, true, 0.003f);
                    break;

                case MechaMeshId.EndoBraidedHoseLoop:
                    b.AddBezierTube(
                        new Vector3(0, -0.14f, -0.02f),
                        new Vector3(0.03f, -0.08f, -0.105f),
                        new Vector3(0.03f,  0.08f, -0.105f),
                        new Vector3(0,  0.14f, -0.02f),
                        0.016f, 18, 12);
                    break;

                case MechaMeshId.EndoClavicleYoke:
                    // Sculpted clavicle beam + armored neck collar ring + angled shoulder hydraulic braces
                    b.AddBeveledBox(new Vector3(0, 0, 0), new Vector3(0.76f, 0.095f, 0.22f), 0.018f, default, 0.94f, 0.85f);
                    b.AddBeveledBox(new Vector3(-0.34f, -0.03f, 0), new Vector3(0.14f, 0.13f, 0.24f), 0.018f);
                    b.AddBeveledBox(new Vector3( 0.34f, -0.03f, 0), new Vector3(0.14f, 0.13f, 0.24f), 0.018f);
                    b.AddHollowRing(new Vector3(0, 0.075f, 0.01f), Vector3.up, 0.078f, 0.118f, 0.068f, 22);
                    // Twin angled clavicle hydraulic collar struts framing the neck!
                    b.AddRoundedCapsule(new Vector3(-0.22f, 0.03f, 0.08f), new Vector3(-0.09f, 0.12f, 0.05f), 0.022f, 12);
                    b.AddRoundedCapsule(new Vector3( 0.22f, 0.03f, 0.08f), new Vector3( 0.09f, 0.12f, 0.05f), 0.022f, 12);
                    break;

                // ==================== LAYER 2: FUNCTIONAL SUB-ASSEMBLIES ====================
                case MechaMeshId.FuncHeadSkull:
                    // Sleek curved industrial sensor cranium + circular telemetry ear pods + recessed dark visor bezel (clear of CockpitCam at Z=+0.14+)
                    b.AddEllipsoid(new Vector3(0, 0.038f, -0.018f), new Vector3(0.112f, 0.126f, 0.122f), 24, 16);
                    // Recessed dark visor surround bezel
                    b.AddCurvedArmorPlate(new Vector3(0, 0.036f, -0.010f), 0.116f, 0.022f, 0.072f, 110f, 12, 0.96f, 0.96f, 0.005f);
                    // Circular telemetry ear pods on both temples with recessed lens rings
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddCylinder(new Vector3(s * 0.102f, 0.022f, -0.014f), new Vector3(s * 0.136f, 0.022f, -0.014f), 0.048f, 0.038f, 18, true, 0.006f);
                        b.AddHollowRing(new Vector3(s * 0.132f, 0.022f, -0.014f), Vector3.right * s, 0.018f, 0.034f, 0.012f, 14);
                    }
                    // Sculpted rear occipital sensor pack
                    b.AddCurvedArmorPlate(new Vector3(0, 0.028f, -0.02f), 0.128f, 0.036f, 0.13f, 95f, 10, 0.88f, 0.94f, 0.008f, Quaternion.Euler(0, 180f, 0));
                    break;

                case MechaMeshId.FuncHeadAntennas:
                    // Dual swept industrial comms blade + whip telemetry antennas mounted to left temple pod
                    b.AddBeveledBox(new Vector3(-0.126f, 0.125f, -0.055f), new Vector3(0.016f, 0.135f, 0.034f), 0.003f, Quaternion.Euler(-24f, 0, 8f), 0.50f, 0.65f);
                    b.AddCylinder(new Vector3(-0.132f, 0.05f, -0.045f), new Vector3(-0.155f, 0.255f, -0.105f), 0.0065f, 0.0030f, 8, true);
                    b.AddSphere(new Vector3(-0.155f, 0.255f, -0.105f), 0.0065f, 8, 6);
                    break;

                case MechaMeshId.FuncVisorIronclad:
                    // Sleek recessed horizontal cyan visor slit + twin glowing circular micro-optic sensor eyes inside!
                    b.AddCurvedArmorPlate(new Vector3(0, 0.036f, -0.006f), 0.114f, 0.014f, 0.036f, 84f, 12, 1f, 1f, 0.003f);
                    b.AddSphere(new Vector3(-0.042f, 0.036f, 0.100f), 0.017f, 12, 8);
                    b.AddSphere(new Vector3( 0.042f, 0.036f, 0.100f), 0.017f, 12, 8);
                    break;

                case MechaMeshId.FuncVisorObsidian:
                    // Fierce narrow recessed glowing crimson twin-eye predator slits (NO glowing mouth!)
                    b.AddBeveledBox(new Vector3(-0.048f, 0.036f, 0.106f), new Vector3(0.068f, 0.020f, 0.018f), 0.004f, Quaternion.Euler(0, -20f, -15f), 0.85f, 0.85f);
                    b.AddBeveledBox(new Vector3( 0.048f, 0.036f, 0.106f), new Vector3(0.068f, 0.020f, 0.018f), 0.004f, Quaternion.Euler(0,  20f,  15f), 0.85f, 0.85f);
                    break;

                case MechaMeshId.FuncJawGrille:
                    // Dark machined armored respirator mandible with 4 physical angled vent louvers (never glowing white!)
                    b.AddBeveledBox(new Vector3(0, -0.052f, 0.074f), new Vector3(0.135f, 0.072f, 0.068f), 0.012f, default, 0.96f, 0.96f, 0.68f, 0.74f);
                    b.AddLouverBank(new Vector3(0, -0.054f, 0.106f), 0.098f, 0.056f, 0.018f, 4, 22f);
                    break;

                case MechaMeshId.FuncAbdomenSlats:
                    // 3 overlapping curved segmented abdominal armor slats + angled V-taper oblique dampers!
                    for (int i = 0; i < 3; i++)
                    {
                        float t = i / 2f;
                        float y = Mathf.Lerp(0.13f, -0.04f, t);
                        float r = Mathf.Lerp(0.192f, 0.162f, t);
                        b.AddCurvedArmorPlate(new Vector3(0, y, -0.005f), r, 0.034f, 0.072f, 138f, 14, 1.04f, 0.94f, 0.008f);
                        b.AddBeveledBox(new Vector3(0, y, r + 0.014f), new Vector3(0.11f - t * 0.02f, 0.058f, 0.028f), 0.006f, Quaternion.Euler(-8f, 0, 0));
                    }
                    // Oblique V-taper armor ribs flanking the waist
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddRoundedCapsule(new Vector3(s * 0.22f, 0.16f, 0.02f), new Vector3(s * 0.15f, -0.08f, 0.04f), 0.022f, 12);
                    }
                    break;

                case MechaMeshId.FuncExhaustStack:
                    // Twin heavy angled dorsal heatsink exhaust stacks + radiator cooling collars
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Vector3 p0 = new Vector3(s * 0.145f, -0.08f, -0.14f);
                        Vector3 p1 = new Vector3(s * 0.175f,  0.16f, -0.22f);
                        b.AddCylinder(p0, p1, 0.040f, 0.034f, 16, true, 0.005f);
                        for (int k = 0; k < 4; k++)
                        {
                            float f = 0.25f + k * 0.22f;
                            b.AddHollowRing(Vector3.Lerp(p0, p1, f), (p1 - p0).normalized, 0.032f, 0.054f, 0.014f, 16);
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
                    // Sculpted 3-pad industrial combat boot with ankle yoke, split toes, grooved sole, and Achilles heel spur!
                    b.AddCylinder(new Vector3(0, 0.055f, -0.02f), new Vector3(0, 0.105f, -0.02f), 0.086f, 0.078f, 18, true, 0.008f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.025f, 0.02f), 0.118f, 0.038f, 0.105f, 160f, 12, 0.85f, 1.06f, 0.010f);
                    b.AddBeveledBox(new Vector3(0, -0.028f, 0.035f), new Vector3(0.225f, 0.095f, 0.275f), 0.018f, default, 0.84f, 0.86f, 1.0f, 1.0f);
                    // Rounded sculpted articulated split-toe grip pads
                    b.AddBeveledBox(new Vector3(-0.060f, -0.044f, 0.198f), new Vector3(0.102f, 0.068f, 0.138f), 0.016f, default, 0.78f, 0.74f);
                    b.AddBeveledBox(new Vector3( 0.060f, -0.044f, 0.198f), new Vector3(0.102f, 0.068f, 0.138f), 0.016f, default, 0.78f, 0.74f);
                    // Heavy rear heel counter + twin Achilles hydraulic stabilizer spurs
                    b.AddBeveledBox(new Vector3(0, -0.034f, -0.148f), new Vector3(0.190f, 0.088f, 0.130f), 0.016f, default, 0.84f, 0.84f);
                    b.AddRoundedCapsule(new Vector3(-0.045f, 0.05f, -0.10f), new Vector3(-0.055f, -0.050f, -0.195f), 0.020f, 12);
                    b.AddRoundedCapsule(new Vector3( 0.045f, 0.05f, -0.10f), new Vector3( 0.055f, -0.050f, -0.195f), 0.020f, 12);
                    // Machined circular ankle pivot discs
                    b.AddHollowRing(new Vector3(-0.095f, 0.042f, -0.02f), Vector3.left, 0.022f, 0.048f, 0.018f, 16);
                    b.AddHollowRing(new Vector3( 0.095f, 0.042f, -0.02f), Vector3.right, 0.022f, 0.048f, 0.018f, 16);
                    break;

                case MechaMeshId.FuncShoulderRamBar:
                    b.AddRoundedCapsule(new Vector3(-0.035f, -0.09f, -0.045f), new Vector3(0.025f, 0.125f, -0.045f), 0.028f, 14);
                    b.AddRoundedCapsule(new Vector3(-0.035f, -0.09f,  0.045f), new Vector3(0.025f, 0.125f,  0.045f), 0.028f, 14);
                    b.AddBeveledBox(new Vector3(0.025f, 0.130f, 0), new Vector3(0.115f, 0.048f, 0.145f), 0.010f);
                    b.AddBeveledBox(new Vector3(-0.035f, -0.095f, 0), new Vector3(0.095f, 0.044f, 0.135f), 0.010f);
                    break;

                case MechaMeshId.FuncFloatingKneeShieldIc:
                    BuildFloatingKneeShield(b, isObsidian: false);
                    break;

                case MechaMeshId.FuncFloatingKneeShieldOr:
                    BuildFloatingKneeShield(b, isObsidian: true);
                    break;

                case MechaMeshId.ArmorDecalBadge:
                    b.AddDecalBadgePlate(Vector3.zero, 0.21f, 0.21f, 0.016f, 0.008f);
                    break;

                // ==================== LAYER 3A: IRONCLAD MK-IV SCULPTED ARMOR ====================
                case MechaMeshId.ArmorIcHeadBrow:
                    // Sleek rounded-industrial boxer helmet dome + angled brow visor hood + twin brow intake vents (clears CockpitCam Y=+0.03!)
                    b.AddEllipsoid(new Vector3(0, 0.095f, -0.012f), new Vector3(0.138f, 0.112f, 0.155f), 24, 14, default, 0.0f, 0.56f);
                    // Sculpted raised center ridge mohawk seam
                    b.AddBeveledBox(new Vector3(0, 0.185f, -0.022f), new Vector3(0.056f, 0.046f, 0.225f), 0.012f, Quaternion.Euler(6f, 0, 0), 0.62f, 0.78f);
                    // Curved protective brow visor hood over optic slit
                    b.AddCurvedArmorPlate(new Vector3(0, 0.092f, -0.005f), 0.136f, 0.026f, 0.046f, 130f, 14, 0.92f, 1.04f, 0.007f, Quaternion.Euler(10f, 0, 0));
                    b.AddHexBolt(new Vector3(-0.092f, 0.122f, 0.105f), new Vector3(-0.4f, 0.2f, 0.9f), 0.009f, 0.007f);
                    b.AddHexBolt(new Vector3( 0.092f, 0.122f, 0.105f), new Vector3( 0.4f, 0.2f, 0.9f), 0.009f, 0.007f);
                    break;

                case MechaMeshId.ArmorIcHeadJaw:
                    // Curved chamfered boxer cheek guards & angled chin bumper (strictly below eye-line Y=+0.005!)
                    b.AddCurvedArmorPlate(new Vector3(0, -0.072f, 0.002f), 0.134f, 0.028f, 0.076f, 140f, 14, 1.04f, 0.86f, 0.008f, Quaternion.Euler(-8f, 0, 0));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddBeveledBox(new Vector3(s * 0.118f, -0.030f, 0.018f), new Vector3(0.042f, 0.105f, 0.185f), 0.011f, Quaternion.Euler(0, s * -18f, s * 12f), 0.85f, 0.85f);
                        b.AddHexBolt(new Vector3(s * 0.140f, -0.028f, 0.015f), Vector3.right * s, 0.009f, 0.007f);
                    }
                    break;

                case MechaMeshId.ArmorIcChestLeft:
                    BuildIroncladCurvedChest(b, side: -1f);
                    break;

                case MechaMeshId.ArmorIcChestRight:
                    BuildIroncladCurvedChest(b, side: 1f);
                    break;

                case MechaMeshId.ArmorIcBackCowl:
                    // Hero rear 3rd-person dorsal assembly: curved reactor shell + twin 6-fin heatsink radiator banks + twin angled hydraulic stabilizer cylinders + gantry lift rings!
                    b.AddCurvedArmorPlate(new Vector3(0, 0.04f, -0.06f), 0.235f, 0.075f, 0.44f, 118f, 14, 0.96f, 0.82f, 0.016f, Quaternion.Euler(6f, 180f, 0));
                    b.AddBeveledBox(new Vector3(0, 0.14f, -0.295f), new Vector3(0.30f, 0.22f, 0.085f), 0.018f, Quaternion.Euler(-12f, 0, 0), 0.82f, 0.80f);
                    // Twin 6-fin dorsal heatsink radiator banks!
                    b.AddLouverBank(new Vector3(-0.155f, 0.04f, -0.295f), 0.115f, 0.22f, 0.036f, 6, -26f, Quaternion.Euler(-8f, -14f, 0));
                    b.AddLouverBank(new Vector3( 0.155f, 0.04f, -0.295f), 0.115f, 0.22f, 0.036f, 6, -26f, Quaternion.Euler(-8f,  14f, 0));
                    // Twin angled dorsal hydraulic stabilizer cylinders + forged gantry lift rings
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddRoundedCapsule(new Vector3(s * 0.20f, 0.19f, -0.24f), new Vector3(s * 0.14f, -0.14f, -0.27f), 0.026f, 12);
                        b.AddHollowRing(new Vector3(s * 0.155f, 0.245f, -0.24f), Vector3.right, 0.020f, 0.038f, 0.018f, 14);
                        b.AddHexBolt(new Vector3(s * 0.22f, -0.09f, -0.285f), Vector3.back, 0.014f, 0.010f);
                    }
                    break;

                case MechaMeshId.ArmorIcShieldPauldron:
                    // SIGNATURE Layered Curved Asymmetric Left Shoulder Shield Buckler with stepped outer shield, louver vents & 8 hex bolts!
                    b.AddEllipsoid(new Vector3(-0.04f, 0.115f, 0), new Vector3(0.185f, 0.110f, 0.185f), 20, 10, Quaternion.Euler(0, 0, 14f), 0.0f, 0.55f);
                    b.AddCurvedArmorPlate(new Vector3(0.02f, 0.02f, 0), 0.175f, 0.056f, 0.36f, 165f, 14, 0.86f, 1.08f, 0.016f, Quaternion.Euler(0, -90f, 10f));
                    // Stepped reactive outer shield plate + top cooling louver vents
                    b.AddCurvedArmorPlate(new Vector3(-0.02f, 0.01f, 0), 0.195f, 0.032f, 0.24f, 110f, 10, 0.92f, 1.02f, 0.010f, Quaternion.Euler(0, -90f, 10f));
                    b.AddLouverBank(new Vector3(-0.10f, 0.175f, 0), 0.14f, 0.055f, 0.026f, 3, 25f, Quaternion.Euler(0, -90f, 26f));
                    for (int r = -1; r <= 1; r++)
                    {
                        b.AddHexBolt(new Vector3(-0.215f, 0.095f, r * 0.090f), Vector3.left, 0.013f, 0.011f);
                        b.AddHexBolt(new Vector3(-0.220f, -0.045f, r * 0.095f), Vector3.left, 0.013f, 0.011f);
                    }
                    break;

                case MechaMeshId.ArmorIcRightPauldron:
                    // Sculpted domed streamlined right shoulder cap with layered rim + cooling slats
                    b.AddEllipsoid(new Vector3(0.03f, 0.085f, 0), new Vector3(0.155f, 0.092f, 0.155f), 18, 10, Quaternion.Euler(0, 0, -14f), 0.0f, 0.55f);
                    b.AddCurvedArmorPlate(new Vector3(-0.01f, 0.00f, 0), 0.145f, 0.044f, 0.24f, 145f, 12, 0.84f, 1.06f, 0.013f, Quaternion.Euler(0, 90f, -12f));
                    b.AddHexBolt(new Vector3(0.165f, 0.02f, 0.065f), Vector3.right, 0.012f, 0.009f);
                    b.AddHexBolt(new Vector3(0.165f, 0.02f, -0.065f), Vector3.right, 0.012f, 0.009f);
                    break;

                case MechaMeshId.ArmorIcBicepGuard:
                    b.AddCurvedArmorPlate(Vector3.zero, 0.104f, 0.034f, 0.22f, 185f, 14, 1.04f, 0.92f, 0.010f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.01f, 0), 0.122f, 0.020f, 0.13f, 95f, 8, 1.0f, 0.95f, 0.006f);
                    b.AddHexBolt(new Vector3(0, 0.062f, 0.132f), Vector3.forward, 0.010f, 0.008f);
                    b.AddHexBolt(new Vector3(0, -0.062f, 0.132f), Vector3.forward, 0.010f, 0.008f);
                    break;

                case MechaMeshId.ArmorIcForearmCuff:
                    // Sculpted tapered curved boxing gauntlet cuff with overlapping armor shield + wrist hydraulic collar!
                    b.AddCurvedArmorPlate(Vector3.zero, 0.106f, 0.040f, 0.27f, 250f, 16, 0.90f, 1.08f, 0.013f);
                    b.AddCurvedArmorPlate(new Vector3(0, -0.01f, 0), 0.128f, 0.028f, 0.20f, 125f, 10, 0.88f, 1.04f, 0.009f);
                    b.AddHollowRing(new Vector3(0, -0.125f, 0), Vector3.up, 0.088f, 0.122f, 0.032f, 18);
                    b.AddHexBolt(new Vector3(-0.055f, 0.06f, 0.142f), Vector3.forward, 0.010f, 0.008f);
                    b.AddHexBolt(new Vector3( 0.055f, 0.06f, 0.142f), Vector3.forward, 0.010f, 0.008f);
                    b.AddHexBolt(new Vector3(-0.055f, -0.08f, 0.142f), Vector3.forward, 0.010f, 0.008f);
                    b.AddHexBolt(new Vector3( 0.055f, -0.08f, 0.142f), Vector3.forward, 0.010f, 0.008f);
                    break;

                case MechaMeshId.ArmorIcElbowCap:
                    b.AddCurvedArmorPlate(new Vector3(0, 0, 0.01f), 0.108f, 0.036f, 0.145f, 125f, 10, 0.86f, 0.90f, 0.010f, Quaternion.Euler(12f, 180f, 0));
                    b.AddHexBolt(new Vector3(0, 0, -0.130f), Vector3.back, 0.011f, 0.008f);
                    break;

                case MechaMeshId.ArmorIcThighPlate:
                    // Multi-layered curved sculpted thigh wrap + stepped outer reactive armor shield
                    b.AddCurvedArmorPlate(Vector3.zero, 0.122f, 0.044f, 0.35f, 200f, 14, 1.10f, 0.90f, 0.013f);
                    b.AddCurvedArmorPlate(new Vector3(0, 0.02f, 0), 0.146f, 0.028f, 0.25f, 110f, 10, 1.04f, 0.92f, 0.009f);
                    b.AddHexBolt(new Vector3(-0.055f, 0.11f, 0.160f), Vector3.forward, 0.011f, 0.008f);
                    b.AddHexBolt(new Vector3( 0.055f, 0.11f, 0.160f), Vector3.forward, 0.011f, 0.008f);
                    break;

                case MechaMeshId.ArmorIcShinGreave:
                    // Tapered curved heavy shin greave with raised front keel spine + ankle collar (floating knee shield handled separately!)
                    b.AddCurvedArmorPlate(new Vector3(0, -0.01f, 0), 0.112f, 0.044f, 0.37f, 195f, 14, 1.08f, 0.88f, 0.013f);
                    b.AddBeveledBox(new Vector3(0, 0.01f, 0.142f), new Vector3(0.088f, 0.32f, 0.048f), 0.012f, Quaternion.Euler(4f, 0, 0), 0.88f, 0.86f, 0.72f, 0.78f);
                    b.AddHollowRing(new Vector3(0, -0.175f, 0), Vector3.up, 0.082f, 0.118f, 0.036f, 18);
                    break;

                case MechaMeshId.ArmorOrHazardTrimBar:
                    b.AddBeveledBox(Vector3.zero, new Vector3(0.24f, 0.068f, 0.042f), 0.008f);
                    break;

                // ==================== LAYER 3B: OBSIDIAN REX SCULPTED STEALTH TITAN ARMOR ====================
                case MechaMeshId.ArmorOrCrimsonCrest:
                    // Sleek angular stealth-heavyweight predator helmet dome + swept royal V-ridge fin + twin predator horn blades (clears CockpitCam Y=+0.03!)
                    b.AddEllipsoid(new Vector3(0, 0.095f, -0.015f), new Vector3(0.140f, 0.112f, 0.162f), 16, 10, default, 0.0f, 0.56f);
                    // Tall swept royal dorsal predator blade fin
                    b.AddBeveledBox(new Vector3(0, 0.228f, -0.048f), new Vector3(0.042f, 0.125f, 0.285f), 0.010f, Quaternion.Euler(-24f, 0, 0), 0.36f, 0.72f);
                    // Twin angular swept predator horn wings
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddBeveledBox(new Vector3(s * 0.118f, 0.192f, -0.025f), new Vector3(0.034f, 0.118f, 0.255f), 0.008f, Quaternion.Euler(-26f, s * 18f, s * -24f), 0.38f, 0.70f);
                    }
                    // Sharp forward stealth V-brow visor hood
                    b.AddBeveledBox(new Vector3(-0.055f, 0.092f, 0.116f), new Vector3(0.125f, 0.030f, 0.072f), 0.007f, Quaternion.Euler(18f, -16f, -10f), 0.78f, 0.78f);
                    b.AddBeveledBox(new Vector3( 0.055f, 0.092f, 0.116f), new Vector3(0.125f, 0.030f, 0.072f), 0.007f, Quaternion.Euler(18f,  16f,  10f), 0.78f, 0.78f);
                    break;

                case MechaMeshId.ArmorOrFaceMask:
                    // Layered stealth-faceted angular cheek blades & predator jaw prow (below eye-line Y=+0.005!)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddBeveledBox(new Vector3(s * 0.112f, -0.028f, 0.028f), new Vector3(0.044f, 0.118f, 0.205f), 0.011f, Quaternion.Euler(6f, s * -24f, s * 16f), 0.80f, 0.84f);
                        b.AddBeveledBox(new Vector3(s * 0.088f, -0.068f, 0.098f), new Vector3(0.072f, 0.056f, 0.064f), 0.010f, Quaternion.Euler(-16f, s * -28f, s * 12f), 0.82f, 0.78f);
                    }
                    b.AddBeveledBox(new Vector3(0, -0.088f, 0.122f), new Vector3(0.135f, 0.064f, 0.068f), 0.012f, Quaternion.Euler(-20f, 0, 0), 0.86f, 0.84f, 0.42f, 0.60f);
                    break;

                case MechaMeshId.ArmorOrSternumV:
                    // Sculpted sharp V-tapered stealth sternum plow + upper clavicle collar + twin recessed furnace louver baffles
                    b.AddBeveledBox(new Vector3(0, -0.175f, 0.235f), new Vector3(0.32f, 0.21f, 0.105f), 0.022f, Quaternion.Euler(-16f, 0, 0), 1.15f, 0.94f, 0.42f, 0.62f);
                    b.AddBeveledBox(new Vector3(0,  0.188f, 0.215f), new Vector3(0.40f, 0.105f, 0.105f), 0.018f, Quaternion.Euler(20f, 0, 0), 0.88f, 0.82f);
                    // Side curved furnace bezel guards framing the open spinning amber reactor!
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddBeveledBox(new Vector3(s * 0.155f, 0.01f, 0.232f), new Vector3(0.068f, 0.24f, 0.065f), 0.012f, Quaternion.Euler(0, s * -24f, s * -10f));
                    }
                    break;

                case MechaMeshId.ArmorOrPecLeft:
                    BuildObsidianSculptedPecWing(b, side: -1f);
                    break;

                case MechaMeshId.ArmorOrPecRight:
                    BuildObsidianSculptedPecWing(b, side: 1f);
                    break;

                case MechaMeshId.ArmorOrBackVentCowl:
                    // Hero 3rd-person stealth rear dorsal shroud with dual radiator louver banks & twin hydraulic thrusters!
                    b.AddCurvedArmorPlate(new Vector3(0, 0.04f, -0.06f), 0.265f, 0.082f, 0.50f, 122f, 14, 1.02f, 0.76f, 0.018f, Quaternion.Euler(7f, 180f, 0));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.AddBeveledBox(new Vector3(s * 0.20f, 0.19f, -0.32f), new Vector3(0.165f, 0.25f, 0.095f), 0.018f, Quaternion.Euler(-18f, s * 16f, s * -12f), 0.72f, 0.74f);
                        b.AddLouverBank(new Vector3(s * 0.18f, 0.02f, -0.325f), 0.125f, 0.24f, 0.038f, 6, -28f, Quaternion.Euler(-10f, s * 16f, 0));
                        b.AddRoundedCapsule(new Vector3(s * 0.24f, 0.18f, -0.26f), new Vector3(s * 0.16f, -0.16f, -0.29f), 0.028f, 12);
                    }
                    break;

                case MechaMeshId.ArmorOrRamPauldron:
                    // Towering multi-tiered winged stealth shoulder ram shield with recessed louvers & layered skirt!
                    b.AddCurvedArmorPlate(new Vector3(0.01f, 0.01f, 0), 0.175f, 0.056f, 0.30f, 145f, 12, 0.90f, 1.06f, 0.016f, Quaternion.Euler(0, 90f, -14f));
                    b.AddBeveledBox(new Vector3(0.06f, 0.105f, 0), new Vector3(0.32f, 0.15f, 0.36f), 0.026f, Quaternion.Euler(0, 0, -22f), 0.76f, 0.80f, 1.04f, 1.02f);
                    b.AddBeveledBox(new Vector3(0.195f, -0.05f, 0), new Vector3(0.082f, 0.27f, 0.33f), 0.018f, Quaternion.Euler(0, 0, 12f), 0.86f, 0.84f, 0.72f, 0.76f);
                    // Swept upper stealth wing crest + recessed cooling slats
                    b.AddBeveledBox(new Vector3(0.165f, 0.225f, -0.02f), new Vector3(0.24f, 0.095f, 0.28f), 0.016f, Quaternion.Euler(-8f, 0, 28f), 0.58f, 0.72f);
                    b.AddLouverBank(new Vector3(0.235f, 0.02f, 0), 0.18f, 0.095f, 0.024f, 3, 24f, Quaternion.Euler(0, 90f, -10f));
                    break;

                case MechaMeshId.ArmorOrBicepShell:
                    b.AddCurvedArmorPlate(Vector3.zero, 0.118f, 0.042f, 0.25f, 220f, 14, 1.06f, 0.86f, 0.013f);
                    break;

                case MechaMeshId.ArmorOrCrusherGauntlet:
                    // Tapered curved stealth forearm crusher gauntlet + angular dorsal ridge + wrist collar!
                    b.AddCurvedArmorPlate(Vector3.zero, 0.125f, 0.048f, 0.32f, 265f, 16, 0.86f, 1.14f, 0.016f);
                    b.AddBeveledBox(new Vector3(0, -0.01f, 0.155f), new Vector3(0.165f, 0.27f, 0.055f), 0.015f, Quaternion.Euler(6f, 0, 0), 0.74f, 0.72f);
                    b.AddHollowRing(new Vector3(0, -0.150f, 0), Vector3.up, 0.102f, 0.140f, 0.036f, 18);
                    break;

                case MechaMeshId.ArmorOrThighPlate:
                    // Broad sculpted angular stealth thigh wrap + front beveled keel
                    b.AddCurvedArmorPlate(Vector3.zero, 0.145f, 0.052f, 0.40f, 210f, 14, 1.12f, 0.88f, 0.016f);
                    b.AddBeveledBox(new Vector3(0, 0.03f, 0.175f), new Vector3(0.185f, 0.32f, 0.056f), 0.016f, Quaternion.Euler(-6f, 0, 0), 0.80f, 0.80f);
                    break;

                case MechaMeshId.ArmorOrHeavyGreave:
                    // Tapered curved heavyweight stealth greave + front wedge prow + ankle guard ring
                    b.AddCurvedArmorPlate(new Vector3(0, -0.01f, 0), 0.135f, 0.052f, 0.43f, 210f, 14, 0.94f, 1.14f, 0.016f);
                    b.AddBeveledBox(new Vector3(0, 0.02f, 0.172f), new Vector3(0.165f, 0.36f, 0.072f), 0.018f, Quaternion.Euler(7f, 0, 0), 0.72f, 0.74f, 1.04f, 0.92f);
                    b.AddHollowRing(new Vector3(0, -0.205f, 0), Vector3.up, 0.100f, 0.142f, 0.042f, 18);
                    break;
            }

            return b.ToMesh(GetMeshName(id));
        }

        private static void BuildReactorTurbine(MechaMeshBuilder b, int bladeCount, float outerRadius)
        {
            // Sculpted jet-engine spinner hub + pitched curved metallic turbine blades + outer balancing ring
            b.AddCylinder(new Vector3(0, 0, -0.022f), new Vector3(0, 0, 0.024f), 0.038f, 0.024f, 18, true, 0.005f);
            b.AddEllipsoid(new Vector3(0, 0, 0.022f), new Vector3(0.026f, 0.026f, 0.018f), 14, 8);
            b.AddHollowRing(Vector3.zero, Vector3.forward, outerRadius * 0.85f, outerRadius, 0.028f, 24);

            for (int i = 0; i < bladeCount; i++)
            {
                float deg = (360f / bladeCount) * i;
                Quaternion rot = Quaternion.Euler(0, 0, deg) * Quaternion.Euler(0, 34f, 0);
                Vector3 pos = Quaternion.Euler(0, 0, deg) * new Vector3(outerRadius * 0.54f, 0, 0.004f);
                b.AddBeveledBox(pos, new Vector3(outerRadius * 0.62f, 0.028f, 0.012f), 0.0035f, rot, 0.75f, 0.85f);
            }
        }

        private static void BuildSculptedBoxingGauntlet(MechaMeshBuilder b, bool isObsidian)
        {
            float sc = isObsidian ? 1.15f : 1.0f;

            // Machined hydraulic wrist shock-absorber collar + 4 radial damper struts
            b.AddCylinder(new Vector3(0, 0.07f * sc, -0.02f), new Vector3(0, 0.135f * sc, -0.02f), 0.078f * sc, 0.088f * sc, 18, true, 0.008f);
            b.AddHollowRing(new Vector3(0, 0.10f * sc, -0.02f), Vector3.up, 0.076f * sc, 0.098f * sc, 0.024f * sc, 18);

            // Smooth rounded-curved boxing knuckle gauntlet shell (abolishes blocky square fist!)
            b.AddEllipsoid(new Vector3(0, 0.005f * sc, 0.015f * sc), new Vector3(0.115f * sc, 0.098f * sc, 0.118f * sc), 20, 14);
            // Curved overlapping armored metacarpal knuckle cowl on top/front
            b.AddCurvedArmorPlate(new Vector3(0, 0.015f * sc, 0.005f * sc), 0.115f * sc, 0.028f * sc, 0.125f * sc, 155f, 14, 0.92f, 1.04f, 0.010f);

            // 4 articulated ROUNDED hydraulic mechanical fingers (cylindrical knuckle joints + smooth curved phalanges!)
            for (int i = 0; i < 4; i++)
            {
                float fx = (-0.068f + i * 0.045f) * sc;
                // Rounded knuckle joint pin
                b.AddSphere(new Vector3(fx, 0.008f * sc, 0.116f * sc), 0.022f * sc, 12, 8);
                // Proximal curved finger cylinder
                b.AddRoundedCapsule(new Vector3(fx, 0.005f * sc, 0.118f * sc), new Vector3(fx, -0.062f * sc, 0.110f * sc), 0.020f * sc, 10);
                // Curled distal phalanx into palm
                b.AddRoundedCapsule(new Vector3(fx, -0.062f * sc, 0.110f * sc), new Vector3(fx, -0.082f * sc, 0.042f * sc), 0.018f * sc, 10);
            }

            // Curved armored opposable thumb guard with rounded pivot
            b.AddRoundedCapsule(new Vector3(-0.098f * sc, -0.015f * sc, 0.015f * sc), new Vector3(-0.085f * sc, -0.055f * sc, 0.095f * sc), 0.026f * sc, 12);
            b.AddRoundedCapsule(new Vector3(-0.085f * sc, -0.055f * sc, 0.095f * sc), new Vector3(-0.032f * sc, -0.052f * sc, 0.125f * sc), 0.023f * sc, 12);

            if (!isObsidian)
            {
                // Ironclad: Curved hydraulic knuckle impact anvil + twin gleaming chrome horizontal striking pistons!
                b.AddCurvedArmorPlate(new Vector3(0, 0.026f, 0.015f), 0.126f, 0.026f, 0.066f, 110f, 10, 0.96f, 0.96f, 0.007f);
                b.AddCylinder(new Vector3(-0.052f, 0.028f, 0.095f), new Vector3(-0.052f, 0.028f, 0.168f), 0.026f, 0.023f, 16, true, 0.005f);
                b.AddCylinder(new Vector3( 0.052f, 0.028f, 0.095f), new Vector3( 0.052f, 0.028f, 0.168f), 0.026f, 0.023f, 16, true, 0.005f);
            }
            else
            {
                // Obsidian Rex: Curved stealth knuckle anvil + 4 brutal forged pyramidal tungsten striking spikes!
                b.AddCurvedArmorPlate(new Vector3(0, 0.026f * sc, 0.018f * sc), 0.132f * sc, 0.028f * sc, 0.072f * sc, 118f, 10, 0.94f, 0.98f, 0.008f);
                for (int i = 0; i < 4; i++)
                {
                    float ang = Mathf.Lerp(-24f, 24f, i / 3f) * Mathf.Deg2Rad;
                    Vector3 sPos = new Vector3(Mathf.Sin(ang) * 0.145f * sc, 0.030f * sc, 0.018f * sc + Mathf.Cos(ang) * 0.138f * sc);
                    b.AddSpike(sPos, 0.022f * sc, 0.054f * sc, sides: 4, Quaternion.Euler(0, Mathf.Lerp(-16f, 16f, i / 3f), 0));
                }
            }
        }

        private static void BuildFloatingKneeShield(MechaMeshBuilder b, bool isObsidian)
        {
            float sc = isObsidian ? 1.12f : 1.0f;
            // Machined circular lateral pivot discs on inner & outer sides of the knee joint!
            b.AddHollowRing(new Vector3(-0.108f * sc, 0, 0), Vector3.left, 0.026f * sc, 0.062f * sc, 0.024f * sc, 20);
            b.AddHollowRing(new Vector3( 0.108f * sc, 0, 0), Vector3.right, 0.026f * sc, 0.062f * sc, 0.024f * sc, 20);
            b.AddCylinder(new Vector3(-0.122f * sc, 0, 0), new Vector3(0.122f * sc, 0, 0), 0.024f * sc, 0.024f * sc, 14, true, 0.004f);

            // Twin side floating linkage arms holding the forward floating knee armor shield
            b.AddRoundedCapsule(new Vector3(-0.095f * sc, 0, 0), new Vector3(-0.072f * sc, 0.01f, 0.105f * sc), 0.016f * sc, 10);
            b.AddRoundedCapsule(new Vector3( 0.095f * sc, 0, 0), new Vector3( 0.072f * sc, 0.01f, 0.105f * sc), 0.016f * sc, 10);

            if (!isObsidian)
            {
                // Ironclad: Curved heavy industrial bolted floating knee buckler
                b.AddCurvedArmorPlate(new Vector3(0, 0.015f, 0.025f), 0.115f, 0.036f, 0.155f, 125f, 12, 0.90f, 0.88f, 0.011f, Quaternion.Euler(-10f, 0, 0));
                b.AddHexBolt(new Vector3(-0.052f, 0.035f, 0.148f), Vector3.forward, 0.011f, 0.008f);
                b.AddHexBolt(new Vector3( 0.052f, 0.035f, 0.148f), Vector3.forward, 0.011f, 0.008f);
            }
            else
            {
                // Obsidian Rex: Pointed stealth angular floating knee ram prow
                b.AddBeveledBox(new Vector3(0, 0.025f * sc, 0.128f * sc), new Vector3(0.165f * sc, 0.175f * sc, 0.088f * sc), 0.020f * sc, Quaternion.Euler(-18f, 0, 0), 0.56f, 0.52f, 0.92f, 0.90f);
                b.AddCurvedArmorPlate(new Vector3(0, 0.01f * sc, 0.02f * sc), 0.128f * sc, 0.030f * sc, 0.135f * sc, 115f, 10, 0.85f, 0.96f, 0.010f);
            }
        }

        private static void BuildIroncladCurvedChest(MechaMeshBuilder b, float side)
        {
            // Curved sculpted multi-layered breastplate leaving an open circular/hex bay for the machined turbine reactor!
            b.AddCurvedArmorPlate(
                new Vector3(side * 0.075f, 0.045f, 0.015f),
                0.235f, 0.062f, 0.35f, 64f, 12, 0.96f, 0.86f, 0.016f,
                Quaternion.Euler(6f, side * 34f, side * -6f));

            // Raised layered upper pectoral impact plate with cooling intake louver vents
            b.AddBeveledBox(
                new Vector3(side * 0.215f, 0.075f, 0.215f),
                new Vector3(0.205f, 0.22f, 0.072f),
                0.018f,
                Quaternion.Euler(10f, side * -22f, side * -8f),
                0.90f, 0.86f, 0.82f, 0.84f);
            b.AddLouverBank(
                new Vector3(side * 0.225f, 0.145f, 0.242f),
                0.115f, 0.062f, 0.024f, 3, 22f,
                Quaternion.Euler(10f, side * -22f, side * -8f));

            // Sculpted curved clavicle shoulder-collar arch
            b.AddBeveledBox(
                new Vector3(side * 0.185f, 0.230f, 0.115f),
                new Vector3(0.245f, 0.088f, 0.185f),
                0.018f,
                Quaternion.Euler(24f, side * -12f, side * -14f),
                0.84f, 0.84f);

            // Lower curved oblique rib shield flanking the abdominal slats
            b.AddCurvedArmorPlate(
                new Vector3(side * 0.070f, -0.155f, 0.010f),
                0.220f, 0.048f, 0.145f, 58f, 10, 0.96f, 0.82f, 0.012f,
                Quaternion.Euler(-12f, side * 38f, side * 10f));

            // Proud machined bolts
            b.AddHexBolt(new Vector3(side * 0.275f, 0.095f, 0.252f), new Vector3(side * 0.35f, 0.1f, 0.92f), 0.012f, 0.009f);
            b.AddHexBolt(new Vector3(side * 0.255f, -0.035f, 0.255f), new Vector3(side * 0.35f, -0.1f, 0.92f), 0.012f, 0.009f);
        }

        private static void BuildObsidianSculptedPecWing(MechaMeshBuilder b, float side)
        {
            // Swept layered stealth pectoral wing with curved wrap & multi-tiered collar blade
            b.AddCurvedArmorPlate(
                new Vector3(side * 0.085f, 0.055f, 0.020f),
                0.275f, 0.068f, 0.39f, 68f, 12, 1.06f, 0.78f, 0.018f,
                Quaternion.Euler(8f, side * 36f, side * -10f));

            b.AddBeveledBox(
                new Vector3(side * 0.265f, 0.085f, 0.240f),
                new Vector3(0.245f, 0.27f, 0.088f),
                0.022f,
                Quaternion.Euler(12f, side * -26f, side * -14f),
                1.04f, 0.88f, 0.68f, 0.80f);

            b.AddLouverBank(
                new Vector3(side * 0.270f, 0.165f, 0.275f),
                0.135f, 0.072f, 0.026f, 4, 24f,
                Quaternion.Euler(12f, side * -26f, side * -14f));

            // Swept gold-trimmed stealth collar arch
            b.AddBeveledBox(
                new Vector3(side * 0.235f, 0.268f, 0.135f),
                new Vector3(0.285f, 0.105f, 0.225f),
                0.020f,
                Quaternion.Euler(26f, side * -16f, side * -20f),
                0.78f, 0.84f);

            // Lower swept oblique rib prow
            b.AddCurvedArmorPlate(
                new Vector3(side * 0.080f, -0.165f, 0.012f),
                0.252f, 0.052f, 0.165f, 60f, 10, 0.96f, 0.72f, 0.014f,
                Quaternion.Euler(-14f, side * 40f, side * 14f));
        }
    }
}

using System.Collections.Generic;
using Steelbond.Core;
using UnityEngine;

namespace Steelbond.RobotArt
{
    /// <summary>
    /// Constructs ultra-detailed 3-layer procedural combat robots (IroncladMkIV & ObsidianRex)
    /// with exact 29-joint metric anatomy from ROBOT_DESIGN_BIBLE.md, live telescoping hydraulics,
    /// exposed copper servo coils, spinning reactor turbine, per-limb hitboxes, VFX anchors,
    /// and Tier-1/Tier-2 detachable outer armor shells.
    /// </summary>
    public static class SteelbondRobotBuilder
    {
        private struct RobotMetrics
        {
            public bool IsObsidian;
            public string DisplayName;
            public Vector3 Pelvis;
            public Vector3 Spine;
            public Vector3 ChestCore;
            public Vector3 ReactorTurbine;
            public Vector3 Neck;
            public Vector3 Head;
            public Vector3 CockpitCam;

            public Vector3 Shoulder;   // positive X (Right), mirror X for Left
            public Vector3 UpperArm;
            public Vector3 Elbow;
            public Vector3 Forearm;
            public Vector3 Fist;

            public Vector3 Hip;
            public Vector3 Thigh;
            public Vector3 Knee;
            public Vector3 Shin;
            public Vector3 Foot;
            public float BodyScale;
        }

        private static RobotMetrics GetMetrics(RobotModelId modelId)
        {
            if (modelId == RobotModelId.ObsidianRex)
            {
                return new RobotMetrics
                {
                    IsObsidian = true,
                    DisplayName = "OBSIDIAN REX",
                    Pelvis = new Vector3(0.00f, 1.20f, 0.00f),
                    Spine = new Vector3(0.00f, 1.40f, -0.02f),
                    ChestCore = new Vector3(0.00f, 1.78f, 0.03f),
                    ReactorTurbine = new Vector3(0.00f, 1.76f, 0.21f),
                    Neck = new Vector3(0.00f, 2.11f, 0.03f),
                    Head = new Vector3(0.00f, 2.28f, 0.05f),
                    CockpitCam = new Vector3(0.00f, 2.31f, 0.21f),
                    Shoulder = new Vector3(0.52f, 1.98f, 0.00f),
                    UpperArm = new Vector3(0.58f, 1.78f, 0.02f),
                    Elbow = new Vector3(0.60f, 1.52f, 0.05f),
                    Forearm = new Vector3(0.59f, 1.32f, 0.16f),
                    Fist = new Vector3(0.57f, 1.18f, 0.32f),
                    Hip = new Vector3(0.26f, 1.16f, 0.00f),
                    Thigh = new Vector3(0.28f, 0.90f, 0.02f),
                    Knee = new Vector3(0.29f, 0.60f, 0.05f),
                    Shin = new Vector3(0.29f, 0.32f, -0.02f),
                    Foot = new Vector3(0.30f, 0.09f, 0.07f),
                    BodyScale = 1.14f
                };
            }

            return new RobotMetrics
            {
                IsObsidian = false,
                DisplayName = "IRONCLAD MK-IV",
                Pelvis = new Vector3(0.00f, 1.12f, 0.00f),
                Spine = new Vector3(0.00f, 1.30f, -0.02f),
                ChestCore = new Vector3(0.00f, 1.66f, 0.02f),
                ReactorTurbine = new Vector3(0.00f, 1.64f, 0.175f),
                Neck = new Vector3(0.00f, 1.96f, 0.02f),
                Head = new Vector3(0.00f, 2.12f, 0.04f),
                CockpitCam = new Vector3(0.00f, 2.15f, 0.18f),
                Shoulder = new Vector3(0.44f, 1.84f, 0.00f),
                UpperArm = new Vector3(0.49f, 1.66f, 0.02f),
                Elbow = new Vector3(0.51f, 1.42f, 0.04f),
                Forearm = new Vector3(0.50f, 1.24f, 0.14f),
                Fist = new Vector3(0.48f, 1.12f, 0.28f),
                Hip = new Vector3(0.22f, 1.08f, 0.00f),
                Thigh = new Vector3(0.24f, 0.84f, 0.02f),
                Knee = new Vector3(0.25f, 0.56f, 0.04f),
                Shin = new Vector3(0.25f, 0.30f, -0.02f),
                Foot = new Vector3(0.26f, 0.08f, 0.06f),
                BodyScale = 1.00f
            };
        }

        public static RobotRigRefs BuildNewRobot(RobotModelId modelId, int fighterIndex, Vector3 position, Quaternion rotation, Transform parent = null)
        {
            var rootObj = new GameObject(modelId == RobotModelId.ObsidianRex ? "ObsidianRex" : "IroncladMkIV");
            if (parent != null) rootObj.transform.SetParent(parent, false);
            rootObj.transform.SetPositionAndRotation(position, rotation);

            var rig = rootObj.AddComponent<RobotRigRefs>();
            rig.FighterIndex = fighterIndex;
            PopulateExistingRig(rig, modelId);
            return rig;
        }

        /// <summary>
        /// Clears any existing visual/joint children under existingRig and rebuilds the requested model in-place,
        /// preserving all external component references to existingRig.
        /// </summary>
        public static void PopulateExistingRig(RobotRigRefs rig, RobotModelId modelId)
        {
            if (rig == null) return;

            // Remove old visual children cleanly (detach immediately so PlayMode queries never see stale children!)
            for (int i = rig.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = rig.transform.GetChild(i);
                child.SetParent(null, false);
                child.gameObject.SetActive(false);
                if (Application.isPlaying)
                    Object.Destroy(child.gameObject);
                else
                    Object.DestroyImmediate(child.gameObject);
            }

            rig.ArmorPlates.Clear();
            rig.PartGroups.Clear();

            RobotMetrics m = GetMetrics(modelId);
            rig.ModelId = modelId;
            rig.DisplayName = m.DisplayName;
            rig.Root = rig.transform;
            rig.BaseHeatGlowColor = m.IsObsidian ? new Color(1.0f, 0.50f, 0.12f, 1f) : new Color(1.0f, 0.35f, 0.08f, 1f);
            rig.BaseScorchTint = m.IsObsidian ? new Color(0.14f, 0.13f, 0.15f, 1f) : new Color(0.26f, 0.24f, 0.23f, 1f);

            // Resolve PBR materials
            Material matEndoBone = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianEndoDarkSteel : RobotMaterialId.EndoTitanium);
            Material matDarkAlloy = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.DarkMachinedAlloy);
            Material matChrome = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.EndoHydraulicChrome);
            Material matCopper = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.EndoCopperCoil);
            Material matHose = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.EndoBraidedCable);

            Material matPrimary = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianArmorCarbon : RobotMaterialId.IroncladArmorGunmetal);
            Material matSecondary = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianArmorGraphite : RobotMaterialId.IroncladArmorCobalt);
            Material matAccent = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianGoldAnodized : RobotMaterialId.IroncladHazardYellow);
            Material matDecal = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianDecalIX : RobotMaterialId.IroncladDecal04);
            Material matCore = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianCoreAmber : RobotMaterialId.IroncladVisorCoreCyan);
            Material matVisor = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianOpticCrimson : RobotMaterialId.IroncladVisorCoreCyan);

            // Setup or reset Mechanical Detail Driver
            var driver = rig.GetComponent<RobotMechanicalDetailDriver>();
            if (driver == null) driver = rig.gameObject.AddComponent<RobotMechanicalDetailDriver>();
            driver.Rig = rig;
            driver.PistonLinks.Clear();
            driver.MicroIdleVents.Clear();
            driver.CoolCoreLightColor = m.IsObsidian ? new Color(1.0f, 0.48f, 0.08f) : new Color(0.10f, 0.88f, 1.0f);
            driver.OverheatCoreLightColor = m.IsObsidian ? new Color(1.0f, 0.82f, 0.32f) : new Color(1.0f, 0.30f, 0.08f);
            driver.BaseCoreLightIntensity = m.IsObsidian ? 1.10f : 0.85f;
            driver.BaseVisorLightIntensity = m.IsObsidian ? 0.38f : 0.24f;

            // ==================== BUILD 29-JOINT HIERARCHY (UNIFORM SCALE = 1 ON ALL JOINTS!) ====================
            rig.Pelvis = CreateJoint("Pelvis", rig.Root, m.Pelvis);
            rig.Spine = CreateJoint("Spine", rig.Pelvis, m.Spine - m.Pelvis);
            rig.ChestCore = CreateJoint("ChestCore", rig.Spine, m.ChestCore - m.Spine);
            rig.ReactorTurbine = CreateJoint("ReactorTurbine", rig.ChestCore, m.ReactorTurbine - m.ChestCore);
            rig.Neck = CreateJoint("Neck", rig.ChestCore, m.Neck - m.ChestCore);
            rig.Head = CreateJoint("Head", rig.Neck, m.Head - m.Neck);
            rig.CockpitCameraAnchor = CreateJoint("CockpitCameraAnchor", rig.Head, m.CockpitCam - m.Head);

            // Left & Right Arms
            rig.LeftShoulder = CreateJoint("LeftShoulder", rig.ChestCore, MirrorX(m.Shoulder) - m.ChestCore);
            rig.LeftUpperArm = CreateJoint("LeftUpperArm", rig.LeftShoulder, MirrorX(m.UpperArm) - MirrorX(m.Shoulder));
            rig.LeftElbow = CreateJoint("LeftElbow", rig.LeftUpperArm, MirrorX(m.Elbow) - MirrorX(m.UpperArm));
            rig.LeftForearm = CreateJoint("LeftForearm", rig.LeftElbow, MirrorX(m.Forearm) - MirrorX(m.Elbow));
            rig.LeftFist = CreateJoint("LeftFist", rig.LeftForearm, MirrorX(m.Fist) - MirrorX(m.Forearm));

            rig.RightShoulder = CreateJoint("RightShoulder", rig.ChestCore, m.Shoulder - m.ChestCore);
            rig.RightUpperArm = CreateJoint("RightUpperArm", rig.RightShoulder, m.UpperArm - m.Shoulder);
            rig.RightElbow = CreateJoint("RightElbow", rig.RightUpperArm, m.Elbow - m.UpperArm);
            rig.RightForearm = CreateJoint("RightForearm", rig.RightElbow, m.Forearm - m.Elbow);
            rig.RightFist = CreateJoint("RightFist", rig.RightForearm, m.Fist - m.Forearm);

            // Left & Right Legs
            rig.LeftHip = CreateJoint("LeftHip", rig.Pelvis, MirrorX(m.Hip) - m.Pelvis);
            rig.LeftThigh = CreateJoint("LeftThigh", rig.LeftHip, MirrorX(m.Thigh) - MirrorX(m.Hip));
            rig.LeftKnee = CreateJoint("LeftKnee", rig.LeftThigh, MirrorX(m.Knee) - MirrorX(m.Thigh));
            rig.LeftShin = CreateJoint("LeftShin", rig.LeftKnee, MirrorX(m.Shin) - MirrorX(m.Knee));
            rig.LeftFoot = CreateJoint("LeftFoot", rig.LeftShin, MirrorX(m.Foot) - MirrorX(m.Shin));

            rig.RightHip = CreateJoint("RightHip", rig.Pelvis, m.Hip - m.Pelvis);
            rig.RightThigh = CreateJoint("RightThigh", rig.RightHip, m.Thigh - m.Hip);
            rig.RightKnee = CreateJoint("RightKnee", rig.RightThigh, m.Knee - m.Thigh);
            rig.RightShin = CreateJoint("RightShin", rig.RightKnee, m.Shin - m.Knee);
            rig.RightFoot = CreateJoint("RightFoot", rig.RightShin, m.Foot - m.Shin);

            // ==================== POPULATE ANATOMY PER BODY PART ====================
            BuildTorsoAndPelvis(rig, driver, m, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matAccent, matDecal, matCore);
            BuildHeadAssembly(rig, driver, m, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matAccent, matVisor);
            BuildArmAssembly(rig, driver, m, isLeft: true, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matAccent, matDecal);
            BuildArmAssembly(rig, driver, m, isLeft: false, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matAccent, matDecal);
            BuildLegAssembly(rig, driver, m, isLeft: true, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matAccent);
            BuildLegAssembly(rig, driver, m, isLeft: false, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matAccent);

            // ==================== PER-LIMB HITBOX COLLIDERS & VFX ANCHORS ====================
            BuildHitboxesAndVfxAnchors(rig, m);

            // Initial hydraulic alignment & rig state caching
            driver.CacheVentBasePoses();
            driver.UpdateAllHydraulicPistons();

            rig.CaptureAllInitialArmorPoses();
            rig.CacheOriginalMaterialProperties();
            rig.SetArmorInspectMode(ArmorInspectMode.FullArmor);
        }

        private static void BuildTorsoAndPelvis(
            RobotRigRefs rig,
            RobotMechanicalDetailDriver driver,
            RobotMetrics m,
            Material matEndo, Material matDarkAlloy, Material matChrome, Material matCopper, Material matHose,
            Material matPrimary, Material matSecondary, Material matAccent, Material matDecal, Material matCore)
        {
            float s = m.BodyScale;

            // --- LAYER 1: ENDOSKELETON ---
            // Pelvis truss saddle (assigned to Legs group)
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, "Endo_PelvisTruss", rig.Pelvis, MechaMeshId.EndoPelvisTruss, matEndo, Vector3.zero, Quaternion.identity, Vector3.one * s);

            // 5 or 6 stacked articulated titanium spine vertebrae
            int vertCount = m.IsObsidian ? 6 : 5;
            for (int i = 0; i < vertCount; i++)
            {
                float t = (float)i / (vertCount - 1);
                float y = Mathf.Lerp(-0.08f, 0.34f * s, t);
                float z = Mathf.Lerp(-0.01f, -0.05f * s, t);
                float vScale = Mathf.Lerp(1.06f, 0.90f, t) * s;
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, $"Endo_SpineVertebra_{i + 1}", rig.Spine, MechaMeshId.EndoVertebra, matEndo,
                    new Vector3(0, y, z), Quaternion.Euler(t * 6f, 0, 0), Vector3.one * vScale);
            }

            // 4 graduated pairs of curved titanium ribcage framing the open reactor bay
            for (int r = 0; r < 4; r++)
            {
                float t = r / 3f;
                float ry = Mathf.Lerp(-0.15f, 0.14f, t) * s;
                float rx = Mathf.Lerp(0.86f, 1.12f, Mathf.Sin(t * Mathf.PI * 0.75f + 0.3f)) * s;
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, $"Endo_RibCage_Pair{r + 1}", rig.ChestCore, MechaMeshId.EndoRibArch, matEndo,
                    new Vector3(0, ry, 0.01f), Quaternion.identity, new Vector3(rx, s, s));
            }

            // Clavicle upper shoulder yoke + thoracic copper bus bars
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ClavicleYoke", rig.ChestCore, MechaMeshId.EndoClavicleYoke, matEndo,
                new Vector3(0, 0.21f * s, -0.01f), Quaternion.identity, new Vector3(m.IsObsidian ? 1.18f : 1.0f, s, s));
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ThoracicCoilL", rig.ChestCore, MechaMeshId.EndoCopperCoil, matCopper,
                new Vector3(-0.24f * s, 0.15f * s, 0.02f), Quaternion.Euler(0, 0, 90f), new Vector3(0.7f, 0.85f, 0.85f) * s);
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ThoracicCoilR", rig.ChestCore, MechaMeshId.EndoCopperCoil, matCopper,
                new Vector3( 0.24f * s, 0.15f * s, 0.02f), Quaternion.Euler(0, 0, 90f), new Vector3(0.7f, 0.85f, 0.85f) * s);

            // Waist braided hydraulic pressure cables
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_WaistHoseL", rig.Spine, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(-0.17f * s, 0.08f * s, -0.02f), Quaternion.Euler(0, -65f, 0), Vector3.one * (1.25f * s));
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_WaistHoseR", rig.Spine, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3( 0.17f * s, 0.08f * s, -0.02f), Quaternion.Euler(0,  65f, 0), Vector3.one * (1.25f * s));

            // Dual LIVE telescoping lumbar shock pistons (Pelvis flanks -> ChestCore lower flanks!)
            Material waistCylMat = m.IsObsidian ? matAccent : matEndo;
            AddTelescopingPiston(rig, driver, BodyPartId.TorsoCore, "LumbarPistonL",
                rig.Pelvis, new Vector3(-0.19f * s, 0.05f, 0.04f),
                rig.ChestCore, new Vector3(-0.21f * s, -0.18f * s, 0.06f),
                waistCylMat, matChrome, 0.95f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.TorsoCore, "LumbarPistonR",
                rig.Pelvis, new Vector3( 0.19f * s, 0.05f, 0.04f),
                rig.ChestCore, new Vector3( 0.21f * s, -0.18f * s, 0.06f),
                waistCylMat, matChrome, 0.95f * s);

            // --- CENTRAL RECESSED PLASMA/FURNACE CORE + FRONT-FACING DARK SPINNING TURBINE + 3D MACHINED IRIS BEZEL ---
            // Recessed glowing plasma core sits cleanly BEHIND the spinning turbine blades!
            Renderer coreOrbRend = AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ReactorCoreOrb", rig.ChestCore,
                MechaMeshId.EndoReactorOrb, matCore, new Vector3(0, -0.02f, 0.088f * s), Quaternion.identity, Vector3.one * (m.IsObsidian ? 1.18f : 1.05f));
            driver.ReactorCoreRenderer = coreOrbRend;

            // Dark machined titanium turbine blades clearly visible IN FRONT of the recessed plasma furnace!
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ReactorTurbineRotor", rig.ReactorTurbine,
                m.IsObsidian ? MechaMeshId.EndoReactorTurbine8 : MechaMeshId.EndoReactorTurbine6,
                matDarkAlloy, Vector3.zero, Quaternion.identity, Vector3.one * s);

            // Deep 3D machined dark-titanium Arc-Reactor containment bezel + 6 radial mechanical iris fins + 12 bolts
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_ReactorContainmentCage", rig.ChestCore,
                MechaMeshId.EndoReactorCage, matDarkAlloy, new Vector3(0, -0.02f, 0.145f * s), Quaternion.identity, Vector3.one * (m.IsObsidian ? 1.14f : 1.02f));

            // Tight-range emissive core point light illuminating chest ribs cleanly without blowing out outer armor!
            var lightObj = new GameObject("Func_CorePointLight");
            lightObj.transform.SetParent(rig.ChestCore, false);
            lightObj.transform.localPosition = new Vector3(0, -0.02f, 0.34f * s);
            var coreLight = lightObj.AddComponent<Light>();
            coreLight.type = LightType.Point;
            coreLight.color = driver.CoolCoreLightColor;
            coreLight.intensity = driver.BaseCoreLightIntensity;
            coreLight.range = 1.35f;
            coreLight.shadows = LightShadows.None;
            driver.CorePointLight = coreLight;
            rig.GetOrCreatePartGroup(BodyPartId.TorsoCore).PartEmissiveLight = coreLight;

            // --- LAYER 2: FUNCTIONAL DORSAL EXHAUST HEAT-SINK STACKS ---
            Renderer exhaustRend = AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_DorsalExhaustStacks", rig.ChestCore,
                MechaMeshId.FuncExhaustStack, matChrome, new Vector3(0, 0.12f * s, -0.05f), Quaternion.identity, Vector3.one * s);
            driver.MicroIdleVents.Add(exhaustRend.transform);

            // --- LAYER 3: DETACHABLE OUTER TORSO & ABDOMINAL ARMOR PLATES ---
            // Curved segmented abdominal armor slats bridging waist into an athletic boxer V-taper (hides cleanly in EndoskeletonOnly!)
            Transform abdomenPlate = CreateArmorPlateRoot("Armor_Torso_AbdomenSlats", rig.Spine, new Vector3(0, 0.08f * s, 0), Quaternion.identity);
            AddChildMesh("Slats", abdomenPlate, MechaMeshId.FuncAbdomenSlats, m.IsObsidian ? matPrimary : matDarkAlloy, Vector3.zero, Quaternion.identity, Vector3.one * s);
            rig.RegisterArmorPlate(BodyPartId.TorsoCore, abdomenPlate, detachTier: 1, "Armor_Torso_AbdomenSlats");

            if (!m.IsObsidian)
            {
                // Ironclad: Sculpted curved Cobalt & Gunmetal chest plates + "04" chest badge + machined gunmetal chest latch (no green strip!)
                Transform chestL = CreateArmorPlateRoot("Armor_Torso_ChestLeft", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", chestL, MechaMeshId.ArmorIcChestLeft, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one);
                AddChildMesh("LatchBar", chestL, MechaMeshId.ArmorOrHazardTrimBar, matDarkAlloy, new Vector3(-0.205f, -0.145f, 0.215f), Quaternion.Euler(-8f, 22f, -8f), new Vector3(0.62f, 0.56f, 0.65f));
                AddChildMesh("Decal04Chest", chestL, MechaMeshId.ArmorDecalBadge, matDecal, new Vector3(-0.220f, 0.068f, 0.258f), Quaternion.Euler(10f, -22f, 6f), new Vector3(0.72f, 0.72f, 0.65f));
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, chestL, detachTier: 1, "Armor_Torso_ChestLeft");

                Transform chestR = CreateArmorPlateRoot("Armor_Torso_ChestRight", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", chestR, MechaMeshId.ArmorIcChestRight, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, chestR, detachTier: 2, "Armor_Torso_ChestRight");

                Transform backCowl = CreateArmorPlateRoot("Armor_Torso_BackCowl", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", backCowl, MechaMeshId.ArmorIcBackCowl, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, backCowl, detachTier: 2, "Armor_Torso_BackCowl");
            }
            else
            {
                // Obsidian Rex: Sharp V-Sternum Plow w/ Gold "IX" Championship Emblem + Sculpted Carbon/Gold Pectoral Wings + Back Radiator Cowl
                Transform sternumV = CreateArmorPlateRoot("Armor_Torso_SternumV", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", sternumV, MechaMeshId.ArmorOrSternumV, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                AddChildMesh("GoldTrim", sternumV, MechaMeshId.ArmorOrHazardTrimBar, matAccent, new Vector3(0, 0.195f, 0.268f), Quaternion.Euler(20f, 0, 0), new Vector3(1.18f, 0.42f, 0.55f));
                AddChildMesh("DecalIXSternum", sternumV, MechaMeshId.ArmorDecalBadge, matDecal, new Vector3(0, -0.175f, 0.288f), Quaternion.Euler(-16f, 0, 0), new Vector3(0.78f, 0.72f, 0.60f));
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, sternumV, detachTier: 1, "Armor_Torso_SternumV");

                Transform pecL = CreateArmorPlateRoot("Armor_Torso_PecLeft", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", pecL, MechaMeshId.ArmorOrPecLeft, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                AddChildMesh("GoldCollar", pecL, MechaMeshId.ArmorOrHazardTrimBar, matAccent, new Vector3(-0.23f, 0.27f, 0.215f), Quaternion.Euler(24f, 16f, 20f), new Vector3(0.94f, 0.44f, 0.62f));
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, pecL, detachTier: 2, "Armor_Torso_PecLeft");

                Transform pecR = CreateArmorPlateRoot("Armor_Torso_PecRight", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", pecR, MechaMeshId.ArmorOrPecRight, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                AddChildMesh("GoldCollar", pecR, MechaMeshId.ArmorOrHazardTrimBar, matAccent, new Vector3( 0.23f, 0.27f, 0.215f), Quaternion.Euler(24f, -16f, -20f), new Vector3(0.94f, 0.44f, 0.62f));
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, pecR, detachTier: 2, "Armor_Torso_PecRight");

                Transform backCowl = CreateArmorPlateRoot("Armor_Torso_BackCowl", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", backCowl, MechaMeshId.ArmorOrBackVentCowl, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, backCowl, detachTier: 2, "Armor_Torso_BackCowl");
            }
        }

        private static void BuildHeadAssembly(
            RobotRigRefs rig,
            RobotMechanicalDetailDriver driver,
            RobotMetrics m,
            Material matEndo, Material matDarkAlloy, Material matChrome, Material matCopper, Material matHose,
            Material matPrimary, Material matSecondary, Material matAccent, Material matVisor)
        {
            float s = m.IsObsidian ? 1.08f : 1.0f;

            // --- LAYER 1: ENDOSKELETON NECK & CRANIUM ---
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Endo, "Endo_NeckColumn", rig.Neck, MechaMeshId.EndoVertebra, matEndo,
                new Vector3(0, 0.05f, 0), Quaternion.identity, Vector3.one * (0.85f * s));
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Endo, "Endo_NeckCoil", rig.Neck, MechaMeshId.EndoCopperCoil, matCopper,
                new Vector3(0, 0.03f, 0), Quaternion.Euler(0, 0, 90f), new Vector3(0.75f, 0.68f, 0.68f) * s);
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Endo, "Endo_NeckDataHose", rig.Neck, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(0, 0.04f, -0.02f), Quaternion.identity, Vector3.one * (0.85f * s));

            // Dual telescoping neck pistons
            AddTelescopingPiston(rig, driver, BodyPartId.Head, "NeckPistonL",
                rig.ChestCore, new Vector3(-0.09f * s, 0.24f * s, -0.04f),
                rig.Head, new Vector3(-0.07f * s, -0.05f, -0.05f),
                matEndo, matChrome, 0.52f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.Head, "NeckPistonR",
                rig.ChestCore, new Vector3( 0.09f * s, 0.24f * s, -0.04f),
                rig.Head, new Vector3( 0.07f * s, -0.05f, -0.05f),
                matEndo, matChrome, 0.52f * s);

            // --- LAYER 2: FUNCTIONAL HEAD SENSOR POD, DARK JAW GRILLE, COMMS ANTENNAS & GLOWING VISOR ---
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_HeadSkull", rig.Head, MechaMeshId.FuncHeadSkull, matDarkAlloy,
                Vector3.zero, Quaternion.identity, Vector3.one * s);
            // Dark machined jaw grille (NEVER glowing white!)
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_JawGrille", rig.Head, MechaMeshId.FuncJawGrille, matDarkAlloy,
                Vector3.zero, Quaternion.identity, Vector3.one * s);

            if (!m.IsObsidian)
            {
                // Dual swept telemetry whip + blade comms antennas on Ironclad's left temple pod!
                Renderer antRend = AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_HeadAntennas", rig.Head, MechaMeshId.FuncHeadAntennas, matChrome,
                    Vector3.zero, Quaternion.identity, Vector3.one * s);
                driver.MicroIdleVents.Add(antRend.transform);
            }

            Renderer visorRend = AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_OpticalVisor", rig.Head,
                m.IsObsidian ? MechaMeshId.FuncVisorObsidian : MechaMeshId.FuncVisorIronclad,
                matVisor, Vector3.zero, Quaternion.identity, Vector3.one * s);
            driver.VisorRenderer = visorRend;

            var visorLightObj = new GameObject("Func_VisorPointLight");
            visorLightObj.transform.SetParent(rig.Head, false);
            visorLightObj.transform.localPosition = new Vector3(0, 0.04f, 0.20f);
            var visorLight = visorLightObj.AddComponent<Light>();
            visorLight.type = LightType.Point;
            visorLight.color = m.IsObsidian ? new Color(1.0f, 0.14f, 0.18f) : new Color(0.10f, 0.88f, 1.0f);
            visorLight.intensity = driver.BaseVisorLightIntensity;
            visorLight.range = 0.55f;
            visorLight.shadows = LightShadows.None;
            driver.VisorPointLight = visorLight;
            rig.GetOrCreatePartGroup(BodyPartId.Head).PartEmissiveLight = visorLight;

            // --- LAYER 3: DETACHABLE HELMET ARMOR PLATES (UNOBSTRUCTED COCKPIT VIEW!) ---
            if (!m.IsObsidian)
            {
                Transform brow = CreateArmorPlateRoot("Armor_Head_BrowPlate", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", brow, MechaMeshId.ArmorIcHeadBrow, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Head, brow, detachTier: 1, "Armor_Head_BrowPlate");

                Transform jaw = CreateArmorPlateRoot("Armor_Head_JawGuard", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", jaw, MechaMeshId.ArmorIcHeadJaw, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Head, jaw, detachTier: 2, "Armor_Head_JawGuard");
            }
            else
            {
                Transform crest = CreateArmorPlateRoot("Armor_Head_CrimsonCrest", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", crest, MechaMeshId.ArmorOrCrimsonCrest, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddChildMesh("CrimsonTrim", crest, MechaMeshId.ArmorOrHazardTrimBar, matVisor, new Vector3(0, 0.24f * s, 0.03f), Quaternion.Euler(-22f, 0, 0), new Vector3(0.14f, 0.65f, 0.52f) * s);
                AddChildMesh("GoldBrow", crest, MechaMeshId.ArmorOrHazardTrimBar, matAccent, new Vector3(0, 0.105f * s, 0.13f * s), Quaternion.Euler(18f, 0, 0), new Vector3(0.75f, 0.25f, 0.40f) * s);
                rig.RegisterArmorPlate(BodyPartId.Head, crest, detachTier: 1, "Armor_Head_CrimsonCrest");

                Transform mask = CreateArmorPlateRoot("Armor_Head_FaceMask", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", mask, MechaMeshId.ArmorOrFaceMask, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Head, mask, detachTier: 2, "Armor_Head_FaceMask");
            }
        }

        private static void BuildArmAssembly(
            RobotRigRefs rig,
            RobotMechanicalDetailDriver driver,
            RobotMetrics m,
            bool isLeft,
            Material matEndo, Material matDarkAlloy, Material matChrome, Material matCopper, Material matHose,
            Material matPrimary, Material matSecondary, Material matAccent, Material matDecal)
        {
            BodyPartId part = isLeft ? BodyPartId.LeftArm : BodyPartId.RightArm;
            string prefix = isLeft ? "LeftArm" : "RightArm";
            float side = isLeft ? -1f : 1f;
            float s = m.BodyScale;

            Transform shoulder = isLeft ? rig.LeftShoulder : rig.RightShoulder;
            Transform upperArm = isLeft ? rig.LeftUpperArm : rig.RightUpperArm;
            Transform elbow = isLeft ? rig.LeftElbow : rig.RightElbow;
            Transform forearm = isLeft ? rig.LeftForearm : rig.RightForearm;
            Transform fist = isLeft ? rig.LeftFist : rig.RightFist;

            // --- LAYER 1: ENDOSKELETON SERVOS, TRUSS BONES, COPPER COILS & HOSES ---
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ShoulderServo", shoulder, MechaMeshId.EndoServoDrum, matEndo,
                Vector3.zero, Quaternion.identity, Vector3.one * (1.15f * s));
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ShoulderCoil", shoulder, MechaMeshId.EndoCopperCoil, matCopper,
                Vector3.zero, Quaternion.identity, Vector3.one * (1.15f * s));

            // Upper arm truss aligned cleanly from Shoulder -> Elbow
            Vector3 upperVec = elbow.position - shoulder.position;
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_UpperTruss", upperArm, MechaMeshId.EndoLimbTruss, matEndo,
                Vector3.zero, Quaternion.FromToRotation(Vector3.down, upperVec.normalized), new Vector3(1.1f * s, upperVec.magnitude * 0.92f, 1.1f * s));

            // Exposed copper-wound rotary elbow servo
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ElbowServo", elbow, MechaMeshId.EndoServoDrum, matEndo,
                Vector3.zero, Quaternion.identity, Vector3.one * (0.95f * s));
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ElbowCoil", elbow, MechaMeshId.EndoCopperCoil, matCopper,
                Vector3.zero, Quaternion.identity, Vector3.one * (0.95f * s));
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ElbowHose", elbow, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(side * 0.05f * s, 0, -0.02f), Quaternion.Euler(0, side * 35f, 0), Vector3.one * s);

            // Forearm truss aligned cleanly from Elbow -> Fist
            Vector3 foreVec = fist.position - elbow.position;
            Quaternion foreAim = Quaternion.FromToRotation(Vector3.down, foreVec.normalized);
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ForearmTruss", forearm, MechaMeshId.EndoLimbTruss, matEndo,
                Vector3.zero, foreAim, new Vector3(1.05f * s, foreVec.magnitude * 0.90f, 1.05f * s));

            // Telescoping Bicep/Tricep Power Piston & Forearm Recoil Piston!
            Material ramCylMat = m.IsObsidian ? matAccent : matEndo;
            AddTelescopingPiston(rig, driver, part, $"{prefix}_BicepPiston",
                shoulder, new Vector3(side * 0.08f * s, -0.04f, -0.05f),
                elbow, new Vector3(side * 0.07f * s, 0.04f, -0.05f),
                ramCylMat, matChrome, 0.85f * s);
            AddTelescopingPiston(rig, driver, part, $"{prefix}_ForearmPiston",
                elbow, new Vector3(side * 0.06f * s, -0.03f, 0.05f),
                forearm, new Vector3(side * 0.05f * s, -0.08f, 0.10f),
                matEndo, matChrome, 0.72f * s);

            // --- LAYER 2: FUNCTIONAL SHOULDER RAMS (OBSIDIAN) & ARTICULATED BOXING FIST ---
            if (m.IsObsidian)
            {
                AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_GoldShoulderRam", shoulder, MechaMeshId.FuncShoulderRamBar, matAccent,
                    new Vector3(side * 0.04f, 0.05f, 0), Quaternion.identity, new Vector3(side * s, s, s));
            }

            // Articulated mechanical boxing fist (dark stealth graphite on Obsidian so fists never bloom-blowout, industrial titanium on Ironclad!)
            AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_BoxingFist", fist,
                m.IsObsidian ? MechaMeshId.FuncBoxingFistObsidian : MechaMeshId.FuncBoxingFistIronclad,
                m.IsObsidian ? matSecondary : matEndo,
                Vector3.zero, Quaternion.identity, new Vector3(isLeft ? -1f : 1f, 1f, 1f));

            // Add shiny chrome knuckle impact plate on Ironclad or brushed gold wrist anvil on Obsidian
            AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_KnucklePlate", fist, MechaMeshId.ArmorOrHazardTrimBar,
                m.IsObsidian ? matAccent : matChrome,
                new Vector3(0, 0.03f * s, 0.115f * s), Quaternion.identity, new Vector3(0.84f * s, 0.65f * s, 0.55f * s));

            // --- LAYER 3: DETACHABLE OUTER ARM ARMOR PLATES ---
            if (!m.IsObsidian)
            {
                if (isLeft)
                {
                    // SIGNATURE Asymmetric Oversized Left Shoulder Shield Buckler with crisp "04" Unit Stencil & Hazard Rim!
                    Transform shield = CreateArmorPlateRoot("Armor_LeftArm_ShieldPauldron", shoulder, Vector3.zero, Quaternion.identity);
                    AddChildMesh("ShieldMain", shield, MechaMeshId.ArmorIcShieldPauldron, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * 1.08f);
                    AddChildMesh("Decal04Shield", shield, MechaMeshId.ArmorDecalBadge, matDecal, new Vector3(-0.232f, 0.025f, 0.00f), Quaternion.Euler(0, -90f, 10f), new Vector3(1.12f, 1.05f, 0.75f));
                    AddChildMesh("HazardRim", shield, MechaMeshId.ArmorOrHazardTrimBar, matAccent, new Vector3(-0.212f, -0.125f, 0), Quaternion.Euler(0, 90f, -10f), new Vector3(1.36f, 1.12f, 0.98f));
                    rig.RegisterArmorPlate(part, shield, detachTier: 2, "Armor_LeftArm_ShieldPauldron");

                    Transform bicep = CreateArmorPlateRoot("Armor_LeftArm_BicepGuard", upperArm, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", bicep, MechaMeshId.ArmorIcBicepGuard, matPrimary, Vector3.zero, Quaternion.Euler(0, -90f, 0), new Vector3(1.06f, 1.0f, 1.06f));
                    rig.RegisterArmorPlate(part, bicep, detachTier: 1, "Armor_LeftArm_BicepGuard");

                    Transform cuff = CreateArmorPlateRoot("Armor_LeftArm_ForearmCuff", forearm, Vector3.zero, foreAim);
                    AddChildMesh("Mesh", cuff, MechaMeshId.ArmorIcForearmCuff, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                    AddChildMesh("HazardWrist", cuff, MechaMeshId.ArmorOrHazardTrimBar, matAccent, new Vector3(0, -0.115f, 0.115f), Quaternion.identity, new Vector3(0.86f, 0.72f, 0.75f));
                    rig.RegisterArmorPlate(part, cuff, detachTier: 1, "Armor_LeftArm_ForearmCuff");
                }
                else
                {
                    // Right Arm: Leaner, streamlined punching shoulder cap + forearm cuff + elbow shield
                    Transform rPauldron = CreateArmorPlateRoot("Armor_RightArm_Pauldron", shoulder, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", rPauldron, MechaMeshId.ArmorIcRightPauldron, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * 1.08f);
                    rig.RegisterArmorPlate(part, rPauldron, detachTier: 2, "Armor_RightArm_Pauldron");

                    Transform elbowCap = CreateArmorPlateRoot("Armor_RightArm_ElbowCap", elbow, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", elbowCap, MechaMeshId.ArmorIcElbowCap, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                    rig.RegisterArmorPlate(part, elbowCap, detachTier: 1, "Armor_RightArm_ElbowCap");

                    Transform cuff = CreateArmorPlateRoot("Armor_RightArm_ForearmCuff", forearm, Vector3.zero, foreAim);
                    AddChildMesh("Mesh", cuff, MechaMeshId.ArmorIcForearmCuff, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                    rig.RegisterArmorPlate(part, cuff, detachTier: 1, "Armor_RightArm_ForearmCuff");
                }
            }
            else
            {
                // Obsidian Rex: Towering winged stealth ram pauldrons w/ Gold Trim & "IX" Championship Emblem + bicep shell + crusher gauntlet!
                Transform ramPauldron = CreateArmorPlateRoot($"Armor_{prefix}_RamPauldron", shoulder, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", ramPauldron, MechaMeshId.ArmorOrRamPauldron, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side, 1f, 1f));
                AddChildMesh("GoldTrim", ramPauldron, MechaMeshId.ArmorOrHazardTrimBar, matAccent, new Vector3(side * 0.228f, 0.105f, 0), Quaternion.Euler(0, 90f, side * 12f), new Vector3(1.38f, 0.50f, 0.65f));
                AddChildMesh("DecalIXPauldron", ramPauldron, MechaMeshId.ArmorDecalBadge, matDecal, new Vector3(side * 0.246f, -0.045f, 0), Quaternion.Euler(0, isLeft ? -90f : 90f, side * 12f), new Vector3(0.95f, 0.92f, 0.65f));
                rig.RegisterArmorPlate(part, ramPauldron, detachTier: 2, $"Armor_{prefix}_RamPauldron");

                Transform bicep = CreateArmorPlateRoot($"Armor_{prefix}_BicepShell", upperArm, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", bicep, MechaMeshId.ArmorOrBicepShell, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                rig.RegisterArmorPlate(part, bicep, detachTier: 1, $"Armor_{prefix}_BicepShell");

                Transform crusher = CreateArmorPlateRoot($"Armor_{prefix}_CrusherGauntlet", forearm, Vector3.zero, foreAim);
                AddChildMesh("Mesh", crusher, MechaMeshId.ArmorOrCrusherGauntlet, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                AddChildMesh("GoldRidge", crusher, MechaMeshId.ArmorOrHazardTrimBar, matAccent, new Vector3(0, -0.03f, 0.165f), Quaternion.identity, new Vector3(0.55f, 1.55f, 0.45f));
                rig.RegisterArmorPlate(part, crusher, detachTier: 1, $"Armor_{prefix}_CrusherGauntlet");
            }
        }

        private static void BuildLegAssembly(
            RobotRigRefs rig,
            RobotMechanicalDetailDriver driver,
            RobotMetrics m,
            bool isLeft,
            Material matEndo, Material matDarkAlloy, Material matChrome, Material matCopper, Material matHose,
            Material matPrimary, Material matSecondary, Material matAccent)
        {
            string suffix = isLeft ? "L" : "R";
            float side = isLeft ? -1f : 1f;
            float s = m.BodyScale;

            Transform hip = isLeft ? rig.LeftHip : rig.RightHip;
            Transform thigh = isLeft ? rig.LeftThigh : rig.RightThigh;
            Transform knee = isLeft ? rig.LeftKnee : rig.RightKnee;
            Transform shin = isLeft ? rig.LeftShin : rig.RightShin;
            Transform foot = isLeft ? rig.LeftFoot : rig.RightFoot;

            // --- LAYER 1: ENDOSKELETON SERVO JOINTS, LIMB TRUSSES, PISTONS & HOSES ---
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_HipServo_{suffix}", hip, MechaMeshId.EndoServoDrum, matEndo,
                Vector3.zero, Quaternion.identity, Vector3.one * (1.05f * s));
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_HipCoil_{suffix}", hip, MechaMeshId.EndoCopperCoil, matCopper,
                Vector3.zero, Quaternion.identity, Vector3.one * (1.05f * s));

            Vector3 thighVec = knee.position - hip.position;
            Quaternion thighAim = Quaternion.FromToRotation(Vector3.down, thighVec.normalized);
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_ThighTruss_{suffix}", thigh, MechaMeshId.EndoLimbTruss, matEndo,
                Vector3.zero, thighAim, new Vector3(1.25f * s, thighVec.magnitude * 0.90f, 1.25f * s));

            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_KneeServo_{suffix}", knee, MechaMeshId.EndoServoDrum, matEndo,
                Vector3.zero, Quaternion.identity, Vector3.one * (1.05f * s));
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_KneeCoil_{suffix}", knee, MechaMeshId.EndoCopperCoil, matCopper,
                Vector3.zero, Quaternion.identity, Vector3.one * (1.05f * s));

            Vector3 shinVec = foot.position - knee.position;
            Quaternion shinAim = Quaternion.FromToRotation(Vector3.down, shinVec.normalized);
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_ShinTruss_{suffix}", shin, MechaMeshId.EndoLimbTruss, matEndo,
                Vector3.zero, shinAim, new Vector3(1.15f * s, shinVec.magnitude * 0.90f, 1.15f * s));

            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_ShinHose_{suffix}", shin, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(side * 0.042f * s, 0.02f, -0.022f), Quaternion.Euler(0, side * 32f, 0), Vector3.one * (0.94f * s));

            // Live telescoping Quad Thigh Piston & Dual Achilles Calf Thruster Pistons!
            AddTelescopingPiston(rig, driver, BodyPartId.Legs, $"QuadPiston_{suffix}",
                hip, new Vector3(side * 0.06f * s, -0.02f, 0.07f * s),
                knee, new Vector3(side * 0.05f * s, 0.05f, 0.08f * s),
                matEndo, matChrome, 0.95f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.Legs, $"AchillesPistonOuter_{suffix}",
                knee, new Vector3(side * 0.045f * s, -0.04f, -0.08f * s),
                foot, new Vector3(side * 0.048f * s, 0.02f, -0.14f * s),
                m.IsObsidian ? matAccent : matEndo, matChrome, 0.72f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.Legs, $"AchillesPistonInner_{suffix}",
                knee, new Vector3(-side * 0.045f * s, -0.04f, -0.08f * s),
                foot, new Vector3(-side * 0.048f * s, 0.02f, -0.14f * s),
                m.IsObsidian ? matAccent : matEndo, matChrome, 0.72f * s);

            // --- LAYER 2: FLOATING ARTICULATED HYDRAULIC KNEE SHIELD W/ SIDE PIVOT DISCS + COMBAT BOOT ---
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_KneeShield_{suffix}", knee,
                m.IsObsidian ? MechaMeshId.FuncFloatingKneeShieldOr : MechaMeshId.FuncFloatingKneeShieldIc,
                m.IsObsidian ? matSecondary : matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);

            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_CombatBoot_{suffix}", foot, MechaMeshId.FuncCombatBoot,
                m.IsObsidian ? matSecondary : matDarkAlloy, Vector3.zero, Quaternion.identity, Vector3.one * s);
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_BootSoleTread_{suffix}", foot, MechaMeshId.ArmorOrHazardTrimBar,
                matHose, new Vector3(0, -0.062f * s, 0.03f * s), Quaternion.identity, new Vector3(0.95f * s, 0.42f * s, 9.2f * s));

            // --- LAYER 3: DETACHABLE THIGH & SHIN ARMOR PLATES ---
            if (!m.IsObsidian)
            {
                Transform thighPlate = CreateArmorPlateRoot($"Armor_Legs_Thigh{suffix}", thigh, Vector3.zero, thighAim);
                AddChildMesh("Mesh", thighPlate, MechaMeshId.ArmorIcThighPlate, matPrimary, Vector3.zero, Quaternion.Euler(0, side * 12f, 0), new Vector3(1.14f, 1.02f, 1.14f));
                rig.RegisterArmorPlate(BodyPartId.Legs, thighPlate, detachTier: 1, $"Armor_Legs_Thigh{suffix}");

                Transform shinGreave = CreateArmorPlateRoot($"Armor_Legs_Shin{suffix}", shin, Vector3.zero, shinAim);
                AddChildMesh("Mesh", shinGreave, MechaMeshId.ArmorIcShinGreave, matSecondary, Vector3.zero, Quaternion.identity, new Vector3(1.15f, 1.02f, 1.15f));
                AddChildMesh("HazardAnkle", shinGreave, MechaMeshId.ArmorOrHazardTrimBar, matAccent, new Vector3(0, -0.14f, 0.130f), Quaternion.identity, new Vector3(0.84f, 0.72f, 0.68f));
                rig.RegisterArmorPlate(BodyPartId.Legs, shinGreave, detachTier: 2, $"Armor_Legs_Shin{suffix}");
            }
            else
            {
                Transform thighPlate = CreateArmorPlateRoot($"Armor_Legs_ThighPlate{suffix}", thigh, Vector3.zero, thighAim);
                AddChildMesh("Mesh", thighPlate, MechaMeshId.ArmorOrThighPlate, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                AddChildMesh("GoldChevron", thighPlate, MechaMeshId.ArmorOrHazardTrimBar, matAccent, new Vector3(0, 0.06f, 0.185f), Quaternion.Euler(-6f, 0, side * -16f), new Vector3(0.68f, 0.42f, 0.40f));
                rig.RegisterArmorPlate(BodyPartId.Legs, thighPlate, detachTier: 1, $"Armor_Legs_ThighPlate{suffix}");

                Transform greave = CreateArmorPlateRoot($"Armor_Legs_HeavyGreave{suffix}", shin, Vector3.zero, shinAim);
                AddChildMesh("Mesh", greave, MechaMeshId.ArmorOrHeavyGreave, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one);
                AddChildMesh("GoldKneeTrim", greave, MechaMeshId.ArmorOrHazardTrimBar, matAccent, new Vector3(0, 0.21f, 0.215f), Quaternion.Euler(-22f, 0, 0), new Vector3(0.58f, 0.48f, 0.40f));
                rig.RegisterArmorPlate(BodyPartId.Legs, greave, detachTier: 2, $"Armor_Legs_HeavyGreave{suffix}");
            }
        }

        private static void BuildHitboxesAndVfxAnchors(RobotRigRefs rig, RobotMetrics m)
        {
            float s = m.BodyScale;

            // Per-limb trigger hitboxes carrying BodyPartHitbox for combat hit resolution
            AddBoxHitbox(rig, rig.Head, BodyPartId.Head, Vector3.zero, new Vector3(0.28f, 0.30f, 0.30f) * s, 1.15f);
            AddBoxHitbox(rig, rig.ChestCore, BodyPartId.TorsoCore, new Vector3(0, 0.02f, 0.02f), new Vector3(0.66f, 0.56f, 0.48f) * s, 1.0f);
            AddBoxHitbox(rig, rig.LeftUpperArm, BodyPartId.LeftArm, Vector3.zero, new Vector3(0.26f, 0.34f, 0.26f) * s, 0.90f);
            AddBoxHitbox(rig, rig.LeftForearm, BodyPartId.LeftArm, Vector3.zero, new Vector3(0.26f, 0.34f, 0.28f) * s, 0.90f);
            AddBoxHitbox(rig, rig.RightUpperArm, BodyPartId.RightArm, Vector3.zero, new Vector3(0.26f, 0.34f, 0.26f) * s, 0.90f);
            AddBoxHitbox(rig, rig.RightForearm, BodyPartId.RightArm, Vector3.zero, new Vector3(0.26f, 0.34f, 0.28f) * s, 0.90f);
            AddBoxHitbox(rig, rig.Pelvis, BodyPartId.Legs, Vector3.zero, new Vector3(0.50f, 0.24f, 0.32f) * s, 0.95f);
            AddBoxHitbox(rig, rig.LeftThigh, BodyPartId.Legs, Vector3.zero, new Vector3(0.28f, 0.42f, 0.30f) * s, 0.95f);
            AddBoxHitbox(rig, rig.RightThigh, BodyPartId.Legs, Vector3.zero, new Vector3(0.28f, 0.42f, 0.30f) * s, 0.95f);
            AddBoxHitbox(rig, rig.LeftShin, BodyPartId.Legs, Vector3.zero, new Vector3(0.26f, 0.42f, 0.28f) * s, 0.95f);
            AddBoxHitbox(rig, rig.RightShin, BodyPartId.Legs, Vector3.zero, new Vector3(0.26f, 0.42f, 0.28f) * s, 0.95f);

            // Dedicated VFX anchors on exposed endoskeleton rupture junctions for all 5 BodyPartIds!
            AddVfxAnchor(rig, BodyPartId.Head, "Vfx_Head_Temple", rig.Head, new Vector3(0.11f * s, 0.04f, 0.04f));
            AddVfxAnchor(rig, BodyPartId.Head, "Vfx_Head_Neck", rig.Neck, new Vector3(0, 0.04f, -0.06f));

            AddVfxAnchor(rig, BodyPartId.TorsoCore, "Vfx_TorsoCore_Reactor", rig.ChestCore, new Vector3(0, -0.02f, 0.20f * s));
            AddVfxAnchor(rig, BodyPartId.TorsoCore, "Vfx_TorsoCore_Exhaust", rig.ChestCore, new Vector3(0, 0.22f * s, -0.22f * s));

            AddVfxAnchor(rig, BodyPartId.LeftArm, "Vfx_LeftArm_Shoulder", rig.LeftShoulder, new Vector3(-0.08f * s, 0.02f, 0.04f));
            AddVfxAnchor(rig, BodyPartId.LeftArm, "Vfx_LeftArm_Elbow", rig.LeftElbow, new Vector3(-0.06f * s, 0, -0.04f));

            AddVfxAnchor(rig, BodyPartId.RightArm, "Vfx_RightArm_Shoulder", rig.RightShoulder, new Vector3(0.08f * s, 0.02f, 0.04f));
            AddVfxAnchor(rig, BodyPartId.RightArm, "Vfx_RightArm_Elbow", rig.RightElbow, new Vector3(0.06f * s, 0, -0.04f));

            AddVfxAnchor(rig, BodyPartId.Legs, "Vfx_Legs_LeftKnee", rig.LeftKnee, new Vector3(0, 0.02f, 0.08f * s));
            AddVfxAnchor(rig, BodyPartId.Legs, "Vfx_Legs_RightKnee", rig.RightKnee, new Vector3(0, 0.02f, 0.08f * s));
        }

        private enum LayerKind { Endo, Func }

        private static Transform CreateJoint(string name, Transform parent, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            return go.transform;
        }

        private static Transform CreateArmorPlateRoot(string name, Transform parent, Vector3 localPos, Quaternion localRot)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = Vector3.one;
            return go.transform;
        }

        private static Renderer AddChildMesh(string name, Transform parent, MechaMeshId meshId, Material mat, Vector3 localPos, Quaternion localRot, Vector3 localScale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = ProceduralMechaMeshKit.GetOrCreateMesh(meshId);

            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
            return mr;
        }

        private static Renderer AddPartMesh(
            RobotRigRefs rig,
            BodyPartId part,
            LayerKind layer,
            string name,
            Transform parent,
            MechaMeshId meshId,
            Material mat,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 localScale)
        {
            Renderer mr = AddChildMesh(name, parent, meshId, mat, localPos, localRot, localScale);
            var group = rig.GetOrCreatePartGroup(part);
            if (layer == LayerKind.Endo)
                group.EndoskeletonRenderers.Add(mr);
            else
                group.FunctionalRenderers.Add(mr);
            return mr;
        }

        private static void AddTelescopingPiston(
            RobotRigRefs rig,
            RobotMechanicalDetailDriver driver,
            BodyPartId part,
            string label,
            Transform parentA, Vector3 offsetA,
            Transform parentB, Vector3 offsetB,
            Material matCylinder,
            Material matRod,
            float radiusScale)
        {
            Transform anchorA = CreateJoint($"Anchor_{label}_A", parentA, offsetA);
            Transform anchorB = CreateJoint($"Anchor_{label}_B", parentB, offsetB);

            Renderer cylRend = AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{label}_Cyl", parentA,
                MechaMeshId.EndoHydraulicCylinder, matCylinder, offsetA, Quaternion.identity, Vector3.one * radiusScale);
            Renderer rodRend = AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{label}_Rod", parentB,
                MechaMeshId.EndoHydraulicRod, matRod, offsetB, Quaternion.identity, Vector3.one * radiusScale);

            driver.PistonLinks.Add(new HydraulicPistonLink
            {
                Label = label,
                AnchorA = anchorA,
                AnchorB = anchorB,
                CylinderTransform = cylRend.transform,
                RodTransform = rodRend.transform,
                CylinderRadiusScale = radiusScale,
                RodRadiusScale = radiusScale
            });
        }

        private static void AddBoxHitbox(RobotRigRefs rig, Transform joint, BodyPartId part, Vector3 center, Vector3 size, float dmgMult)
        {
            if (joint == null) return;
            var hitGo = new GameObject($"Hitbox_{part}_{joint.name}");
            hitGo.transform.SetParent(joint, false);
            hitGo.transform.localPosition = Vector3.zero;
            hitGo.transform.localRotation = Quaternion.identity;
            hitGo.transform.localScale = Vector3.one;

            var col = hitGo.AddComponent<BoxCollider>();
            col.center = center;
            col.size = size;
            col.isTrigger = true;

            var hb = hitGo.AddComponent<BodyPartHitbox>();
            hb.Configure(rig, part, rig.FighterIndex, dmgMult, isArmorHitZone: true);
        }

        private static void AddVfxAnchor(RobotRigRefs rig, BodyPartId part, string name, Transform parent, Vector3 localOffset)
        {
            Transform anchor = CreateJoint(name, parent, localOffset);
            rig.GetOrCreatePartGroup(part).VfxAnchors.Add(anchor);
        }

        private static Vector3 MirrorX(Vector3 v) => new Vector3(-v.x, v.y, v.z);
    }
}

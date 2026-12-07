using System.Collections.Generic;
using Steelbond.Core;
using UnityEngine;

namespace Steelbond.RobotArt
{
    /// <summary>
    /// Constructs Wave 4 lean athletic Real-Steel combat robots (Image 7 lineup proportions!):
    /// - IroncladMkIV ("Ren Thep", 2.28m): Athletic Atom-inspired boxer — compact layered pauldrons,
    ///   narrow V-taper waist, long 1.06m reach arms, rounded padded bronze boxing gloves, 49% height legs.
    /// - ObsidianRex ("Hac Vuong", 2.48m): Lean athletic V-taper Zeus-inspired champion — sleek domed stealth helmet,
    ///   compact layered obsidian pauldrons (no giant spheres!), tighter 6-rod rotary forearms, glossy jet-black boxing gloves
    ///   with subtle emerald seam accents, and recessed emerald waist/chest vents.
    /// Every robot includes:
    /// - Exact 29 collinear anatomical joints (arms & legs straight down local -Y for clean two-bone analytic IK).
    /// - 6 trigger StrikeVolumes (layer RobotStrike = 9) on gloves, shins/feet, and knees.
    /// - 5 tight analytic SelfCollisionCapsules (Chest, Abdomen, Pelvis, Neck, Head) for arm-body bounce.
    /// - Tight per-limb Capsule/Sphere BodyPartHitbox colliders (layer RobotHitbox = 8) hugging the mesh within ~1 cm.
    /// </summary>
    public static class SteelbondRobotBuilder
    {
        private struct RobotMetrics
        {
            public RobotModelId ModelId;
            public bool IsObsidian => ModelId == RobotModelId.ObsidianRex;
            public bool IsShogun => ModelId == RobotModelId.ShogunPulse;
            public string DisplayName;
            public Vector3 Pelvis;
            public Vector3 Spine;
            public Vector3 ChestCore;
            public Vector3 ReactorTurbine;
            public Vector3 Neck;
            public Vector3 Head;
            public Vector3 CockpitCam;

            // Collinear anatomical arm & leg rest-pose joints (strictly down local -Y!)
            public Vector3 Shoulder;   // +X (Right), mirrored for Left
            public Vector3 UpperArm;
            public Vector3 Elbow;
            public Vector3 Forearm;
            public Vector3 Fist;       // Wrist pivot; glove knuckle pad extends down -Y

            public Vector3 Hip;
            public Vector3 Thigh;
            public Vector3 Knee;
            public Vector3 Shin;
            public Vector3 Foot;

            public float BodyScale;
            public float HeadScale;
            public float GloveRadius;
            public Vector3 GloveCenterLocal;
        }

        private static RobotMetrics GetMetrics(RobotModelId modelId)
        {
            if (modelId == RobotModelId.ShogunPulse)
            {
                // Wave 15 Heroic Cinema Canon (Real Steel Midas 8.8-head proportions!):
                // H = 2.44m, HeadScale = 0.83 (~0.112 H), Shoulder:Waist ~ 2.73:1, HipY = 51.1% H, Arm = 0.45 H!
                return new RobotMetrics
                {
                    ModelId = RobotModelId.ShogunPulse,
                    DisplayName = "SHOGUN PULSE",
                    Pelvis = new Vector3(0.00f, 1.280f, 0.00f),
                    Spine = new Vector3(0.00f, 1.455f, -0.01f),
                    ChestCore = new Vector3(0.00f, 1.845f, 0.01f),
                    ReactorTurbine = new Vector3(0.00f, 1.840f, 0.068f),
                    Neck = new Vector3(0.00f, 2.190f, 0.005f),
                    Head = new Vector3(0.00f, 2.275f, 0.015f),
                    CockpitCam = new Vector3(0.00f, 2.300f, 0.160f),

                    // High snug heroic shoulders (Y = 81.4% H) + long piston-braced boxer arms (0.476 + 0.452 = 0.928m + glove -> mid-thigh!)
                    Shoulder = new Vector3(0.375f, 1.985f, 0.00f),
                    UpperArm = new Vector3(0.375f, 1.747f, 0.00f),
                    Elbow = new Vector3(0.375f, 1.509f, 0.00f),
                    Forearm = new Vector3(0.375f, 1.283f, 0.00f),
                    Fist = new Vector3(0.375f, 1.057f, 0.00f),

                    // Compact rotary-drum pelvis + long straight 51.1%-H pillar legs (thigh=0.574m, shin=0.569m, Foot=0.105m!)
                    Hip = new Vector3(0.178f, 1.248f, 0.00f),
                    Thigh = new Vector3(0.178f, 0.961f, 0.00f),
                    Knee = new Vector3(0.178f, 0.674f, 0.00f),
                    Shin = new Vector3(0.178f, 0.3895f, 0.00f),
                    Foot = new Vector3(0.178f, 0.105f, 0.00f),

                    BodyScale = 1.05f,
                    HeadScale = 0.795f,
                    GloveRadius = 0.130f,
                    GloveCenterLocal = new Vector3(0.00f, -0.130f, 0.012f)
                };
            }

            if (modelId == RobotModelId.ObsidianRex)
            {
                // Wave 15 Towering Super-Heavyweight Boss (H = 2.58m, 8.9-head canon, 2.86:1 V-taper, HipY = 50.6% H!)
                return new RobotMetrics
                {
                    ModelId = RobotModelId.ObsidianRex,
                    DisplayName = "OBSIDIAN REX",
                    Pelvis = new Vector3(0.00f, 1.350f, 0.00f),
                    Spine = new Vector3(0.00f, 1.535f, -0.01f),
                    ChestCore = new Vector3(0.00f, 1.950f, 0.01f),
                    ReactorTurbine = new Vector3(0.00f, 1.945f, 0.074f),
                    Neck = new Vector3(0.00f, 2.315f, 0.005f),
                    Head = new Vector3(0.00f, 2.405f, 0.015f),
                    CockpitCam = new Vector3(0.00f, 2.430f, 0.168f),

                    // Towering high broad shoulders (Y = 81.4% H) + long heavy juggernaut boxer arms (0.504 + 0.478 = 0.982m + glove!)
                    Shoulder = new Vector3(0.420f, 2.100f, 0.00f),
                    UpperArm = new Vector3(0.420f, 1.848f, 0.00f),
                    Elbow = new Vector3(0.420f, 1.596f, 0.00f),
                    Forearm = new Vector3(0.420f, 1.357f, 0.00f),
                    Fist = new Vector3(0.420f, 1.118f, 0.00f),

                    // Compact rotary-drum pelvis + long towering 50.6%-H juggernaut pillar legs (thigh=0.602m, shin=0.591m, Foot=0.112m!)
                    Hip = new Vector3(0.200f, 1.305f, 0.00f),
                    Thigh = new Vector3(0.200f, 1.004f, 0.00f),
                    Knee = new Vector3(0.200f, 0.703f, 0.00f),
                    Shin = new Vector3(0.200f, 0.4075f, 0.00f),
                    Foot = new Vector3(0.200f, 0.112f, 0.00f),

                    BodyScale = 1.12f,
                    HeadScale = 0.86f,
                    GloveRadius = 0.140f,
                    GloveCenterLocal = new Vector3(0.00f, -0.140f, 0.014f)
                };
            }

            // Wave 15 Agile Champion Ranger-Boxer (H = 2.34m, 8.9-head canon, 2.62:1 V-taper, HipY = 51.3% H!)
            return new RobotMetrics
            {
                ModelId = RobotModelId.IroncladMkIV,
                DisplayName = "IRONCLAD MK-IV",
                Pelvis = new Vector3(0.00f, 1.230f, 0.00f),
                Spine = new Vector3(0.00f, 1.395f, -0.01f),
                ChestCore = new Vector3(0.00f, 1.770f, 0.01f),
                ReactorTurbine = new Vector3(0.00f, 1.765f, 0.064f),
                Neck = new Vector3(0.00f, 2.105f, 0.005f),
                Head = new Vector3(0.00f, 2.185f, 0.015f),
                CockpitCam = new Vector3(0.00f, 2.210f, 0.155f),

                // High agile shoulders (Y = 81.4% H) + long whip-fast boxer arms (0.456 + 0.434 = 0.890m + glove -> mid-thigh!)
                Shoulder = new Vector3(0.345f, 1.905f, 0.00f),
                UpperArm = new Vector3(0.345f, 1.677f, 0.00f),
                Elbow = new Vector3(0.345f, 1.449f, 0.00f),
                Forearm = new Vector3(0.345f, 1.232f, 0.00f),
                Fist = new Vector3(0.345f, 1.015f, 0.00f),

                // Compact rotary-drum pelvis + long 51.3%-H athletic pillar legs (thigh=0.552m, shin=0.548m, Foot=0.100m!)
                Hip = new Vector3(0.165f, 1.200f, 0.00f),
                Thigh = new Vector3(0.165f, 0.924f, 0.00f),
                Knee = new Vector3(0.165f, 0.648f, 0.00f),
                Shin = new Vector3(0.165f, 0.374f, 0.00f),
                Foot = new Vector3(0.165f, 0.100f, 0.00f),

                BodyScale = 1.00f,
                HeadScale = 0.80f,
                GloveRadius = 0.124f,
                GloveCenterLocal = new Vector3(0.00f, -0.124f, 0.012f)
            };
        }

        public static RobotRigRefs BuildNewRobot(RobotModelId modelId, int fighterIndex, Vector3 position, Quaternion rotation, Transform parent = null)
        {
            string goName = modelId == RobotModelId.ObsidianRex
                ? "ObsidianRex"
                : modelId == RobotModelId.ShogunPulse
                    ? "ShogunPulse"
                    : "IroncladMkIV";
            var rootObj = new GameObject(goName);
            if (parent != null) rootObj.transform.SetParent(parent, false);
            rootObj.transform.SetPositionAndRotation(position, rotation);

            var rig = rootObj.AddComponent<RobotRigRefs>();
            rig.FighterIndex = fighterIndex;
            PopulateExistingRig(rig, modelId);
            return rig;
        }

        public static void PopulateExistingRig(RobotRigRefs rig, RobotModelId modelId)
        {
            if (rig == null) return;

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
            rig.BaseHeatGlowColor = m.IsObsidian ? new Color(1.0f, 0.34f, 0.10f, 1f) : new Color(1.0f, 0.35f, 0.08f, 1f);
            rig.BaseScorchTint = m.IsObsidian ? new Color(0.10f, 0.10f, 0.12f, 1f) : new Color(0.24f, 0.22f, 0.21f, 1f);

            Material matEndoBone = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian || m.IsShogun ? RobotMaterialId.ObsidianEndoDarkSteel : RobotMaterialId.EndoTitanium);
            Material matDarkAlloy = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.DarkMachinedAlloy);
            Material matChrome = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.EndoHydraulicChrome);
            Material matCopper = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.EndoCopperCoil);
            Material matHose = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.EndoBraidedCable);

            Material matPrimary = RobotMaterialLibrary.GetOrCreateMaterial(
                m.IsShogun ? RobotMaterialId.ShogunArmorIndigo :
                m.IsObsidian ? RobotMaterialId.ObsidianArmorCarbon : RobotMaterialId.IroncladArmorGunmetal);
            Material matSecondary = RobotMaterialLibrary.GetOrCreateMaterial(
                m.IsShogun ? RobotMaterialId.ShogunGoldAccent :
                m.IsObsidian ? RobotMaterialId.ObsidianArmorGraphite : RobotMaterialId.IroncladArmorCobalt);
            Material matFaceMesh = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.IroncladFaceMesh);
            Material matCore = RobotMaterialLibrary.GetOrCreateMaterial(
                m.IsShogun ? RobotMaterialId.ShogunAmberGlow :
                m.IsObsidian ? RobotMaterialId.ObsidianCoreAmber : RobotMaterialId.IroncladVisorCoreCyan);
            Material matSeamAccent = RobotMaterialLibrary.GetOrCreateMaterial(
                m.IsShogun ? RobotMaterialId.ShogunAmberGlow :
                m.IsObsidian ? RobotMaterialId.ObsidianWarmSeamAmber : RobotMaterialId.IroncladVisorCoreCyan);
            Material matVisor = RobotMaterialLibrary.GetOrCreateMaterial(
                m.IsShogun ? RobotMaterialId.ShogunAmberGlow :
                m.IsObsidian ? RobotMaterialId.ObsidianOpticCrimson : RobotMaterialId.IroncladVisorCoreCyan);

            var driver = rig.GetComponent<RobotMechanicalDetailDriver>();
            if (driver == null) driver = rig.gameObject.AddComponent<RobotMechanicalDetailDriver>();
            driver.Rig = rig;
            driver.PistonLinks.Clear();
            driver.MicroIdleVents.Clear();
            driver.CoolCoreLightColor = m.IsShogun ? new Color(0.28f, 0.93f, 1.0f) : m.IsObsidian ? new Color(1.0f, 0.55f, 0.10f) : new Color(0.18f, 0.92f, 1.0f);
            driver.OverheatCoreLightColor = new Color(1.0f, 0.30f, 0.08f);
            driver.BaseCoreLightIntensity = m.IsShogun ? 0.10f : m.IsObsidian ? 0.14f : 0.10f;
            driver.BaseVisorLightIntensity = m.IsShogun ? 0.05f : m.IsObsidian ? 0.07f : 0.05f;

            var impactDriver = rig.GetComponent<RobotPartImpactDriver>();
            if (impactDriver == null) impactDriver = rig.gameObject.AddComponent<RobotPartImpactDriver>();
            impactDriver.Rig = rig;
            impactDriver.ShardMesh = ProceduralMechaMeshKit.GetOrCreateMesh(MechaMeshId.ArmorChipShard);
            impactDriver.ShardMaterial = matPrimary;
            impactDriver.SecondaryShardMaterial = matSecondary;

            // ==================== BUILD 29 COLLINEAR ANATOMICAL JOINTS (UNIFORM SCALE = 1!) ====================
            rig.Pelvis = CreateJoint("Pelvis", rig.Root, m.Pelvis);
            rig.Spine = CreateJoint("Spine", rig.Pelvis, m.Spine - m.Pelvis);
            rig.ChestCore = CreateJoint("ChestCore", rig.Spine, m.ChestCore - m.Spine);
            rig.ReactorTurbine = CreateJoint("ReactorTurbine", rig.ChestCore, m.ReactorTurbine - m.ChestCore);
            rig.Neck = CreateJoint("Neck", rig.ChestCore, m.Neck - m.ChestCore);
            rig.Head = CreateJoint("Head", rig.Neck, m.Head - m.Neck);
            rig.CockpitCameraAnchor = CreateJoint("CockpitCameraAnchor", rig.Head, m.CockpitCam - m.Head);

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

            // ==================== POPULATE 3-LAYER ANATOMY PER BODY PART ====================
            BuildTorsoAndPelvis(rig, driver, m, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matFaceMesh, matCore, matSeamAccent);
            BuildHeadAssembly(rig, driver, m, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matFaceMesh, matVisor);
            BuildArmAssembly(rig, driver, m, isLeft: true, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matFaceMesh, matCore, matSeamAccent);
            BuildArmAssembly(rig, driver, m, isLeft: false, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matFaceMesh, matCore, matSeamAccent);
            BuildLegAssembly(rig, driver, m, isLeft: true, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matFaceMesh, matCore);
            BuildLegAssembly(rig, driver, m, isLeft: false, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matFaceMesh, matCore);

            // ==================== TIGHT COLLIDERS, STRIKE VOLUMES, SELF-COLLISION CAPSULES & VFX ====================
            BuildHitboxesStrikeVolumesAndSelfCollision(rig, m);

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
            Material matPrimary, Material matSecondary, Material matFaceMesh, Material matCore, Material matSeamAccent)
        {
            float s = m.BodyScale;

            // --- LAYER 1: HEROIC V-TAPER ENDOSKELETON (COMPACT PELVIS + BROAD CLAVICLES + FUSED SHOULDER BRIDGES!) ---
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, "Endo_PelvisTruss", rig.Pelvis, MechaMeshId.EndoPelvisTruss, matEndo, Vector3.zero, Quaternion.identity, new Vector3(0.84f, 1.0f, 0.94f) * s);

            int vertCount = m.IsObsidian ? 6 : 5;
            for (int i = 0; i < vertCount; i++)
            {
                float t = (float)i / (vertCount - 1);
                float y = Mathf.Lerp(-0.07f, 0.36f * s, t);
                float z = Mathf.Lerp(-0.01f, -0.04f * s, t);
                float vScale = Mathf.Lerp(0.92f, 0.86f, t) * s;
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, $"Endo_SpineVertebra_{i + 1}", rig.Spine, MechaMeshId.EndoVertebra, matEndo,
                    new Vector3(0, y, z), Quaternion.Euler(t * 5f, 0, 0), Vector3.one * vScale);
            }

            for (int r = 0; r < 4; r++)
            {
                float t = r / 3f;
                float ry = Mathf.Lerp(-0.14f, 0.14f, t) * s;
                float rx = Mathf.Lerp(0.74f, 1.18f, t) * s;
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, $"Endo_RibCage_Pair{r + 1}", rig.ChestCore, MechaMeshId.EndoRibArch, matEndo,
                    new Vector3(0, ry, 0.00f), Quaternion.identity, new Vector3(rx, s, s));
            }

            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ClavicleYoke", rig.ChestCore, MechaMeshId.EndoClavicleYoke, matDarkAlloy,
                new Vector3(0, 0.205f * s, -0.008f), Quaternion.identity, new Vector3(m.IsObsidian ? 1.24f : 1.08f, s, s));

            // Wave 13 Solid Continuous Torso-to-Shoulder Ball-Socket Axle Bridges + Scapular Hydraulic Struts (ZERO floating arm gaps!)
            float shLocalY = m.Shoulder.y - m.ChestCore.y;
            float shLocalZ = m.Shoulder.z - m.ChestCore.z;
            float shSpanX = m.Shoulder.x;
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ShoulderBridgeL", rig.ChestCore, MechaMeshId.EndoShoulderSocketBridge, matDarkAlloy,
                new Vector3(0f, shLocalY, shLocalZ), Quaternion.identity, new Vector3(-shSpanX, s, s));
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ShoulderBridgeR", rig.ChestCore, MechaMeshId.EndoShoulderSocketBridge, matDarkAlloy,
                new Vector3(0f, shLocalY, shLocalZ), Quaternion.identity, new Vector3( shSpanX, s, s));

            // Live chrome scapular damper sleeve + braided armpit conduit bridging ribcage to shoulder drums on both sides!
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ArmpitCableL", rig.ChestCore, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(-shSpanX * 0.72f, shLocalY - 0.04f, -0.025f), Quaternion.Euler(0, -18f, 52f), Vector3.one * (0.95f * s));
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ArmpitCableR", rig.ChestCore, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3( shSpanX * 0.72f, shLocalY - 0.04f, -0.025f), Quaternion.Euler(0,  18f, -52f), Vector3.one * (0.95f * s));
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ThoracicCoilL", rig.ChestCore, MechaMeshId.EndoCopperCoil, matCopper,
                new Vector3(-0.17f * s, 0.13f * s, 0.015f), Quaternion.Euler(0, 0, 90f), new Vector3(0.66f, 0.80f, 0.80f) * s);
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ThoracicCoilR", rig.ChestCore, MechaMeshId.EndoCopperCoil, matCopper,
                new Vector3( 0.17f * s, 0.13f * s, 0.015f), Quaternion.Euler(0, 0, 90f), new Vector3(0.66f, 0.80f, 0.80f) * s);

            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_WaistHoseL", rig.Spine, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(-0.125f * s, 0.08f * s, -0.015f), Quaternion.Euler(0, -65f, 0), Vector3.one * (1.10f * s));
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_WaistHoseR", rig.Spine, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3( 0.125f * s, 0.08f * s, -0.015f), Quaternion.Euler(0,  65f, 0), Vector3.one * (1.10f * s));

            Material waistCylMat = m.IsObsidian ? matSecondary : matEndo;
            AddTelescopingPiston(rig, driver, BodyPartId.TorsoCore, "LumbarPistonL",
                rig.Pelvis, new Vector3(-0.118f * s, 0.04f, 0.025f),
                rig.ChestCore, new Vector3(-0.168f * s, -0.14f * s, 0.035f),
                waistCylMat, matChrome, 0.78f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.TorsoCore, "LumbarPistonR",
                rig.Pelvis, new Vector3( 0.118f * s, 0.04f, 0.025f),
                rig.ChestCore, new Vector3( 0.168f * s, -0.14f * s, 0.035f),
                waistCylMat, matChrome, 0.78f * s);

            // --- COMPACT RECESSED INTERNAL TURBINE CORE (TUCKED INSIDE RIBCAGE — ZERO CHEST BLOB IN FULL ARMOR!) ---
            Renderer coreOrbRend = AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ReactorCoreOrb", rig.ChestCore,
                MechaMeshId.EndoReactorOrb, matCore, new Vector3(0, -0.01f, 0.032f * s), Quaternion.identity, Vector3.one * (0.86f * s));
            driver.ReactorCoreRenderer = coreOrbRend;

            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ReactorTurbineRotor", rig.ReactorTurbine,
                m.IsObsidian ? MechaMeshId.EndoReactorTurbine8 : MechaMeshId.EndoReactorTurbine6,
                matDarkAlloy, Vector3.zero, Quaternion.identity, Vector3.one * (0.86f * s));

            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_ReactorContainmentCage", rig.ChestCore,
                MechaMeshId.EndoReactorCage, matDarkAlloy, new Vector3(0, -0.01f, 0.056f * s), Quaternion.identity, Vector3.one * (0.86f * s));

            var lightObj = new GameObject("Func_CorePointLight");
            lightObj.transform.SetParent(rig.ChestCore, false);
            // Tucked INSIDE chest cavity (never outside sternum clearcoat!) so ZERO bright white sternum glare spot!
            lightObj.transform.localPosition = new Vector3(0, -0.01f, 0.055f * s);
            var coreLight = lightObj.AddComponent<Light>();
            coreLight.type = LightType.Point;
            coreLight.color = driver.CoolCoreLightColor;
            coreLight.intensity = driver.BaseCoreLightIntensity;
            coreLight.range = 0.42f;
            coreLight.shadows = LightShadows.None;
            driver.CorePointLight = coreLight;
            rig.GetOrCreatePartGroup(BodyPartId.TorsoCore).PartEmissiveLight = coreLight;

            // Wave 14 Concept-Specific Functional Inserts & Razor-Thin Crisp Micro-LED Slits (NO giant glow blobs!)
            if (m.IsShogun)
            {
                // Concept 1: Subtle thin ice-cyan hip-crease accent slits framing the muscular purple pelvis!
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_SpHipSlitL", rig.Pelvis,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3(-0.088f * s, 0.055f * s, 0.145f * s), Quaternion.Euler(0, -16f, -32f), new Vector3(0.68f, 0.42f, 0.65f) * s);
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_SpHipSlitR", rig.Pelvis,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3( 0.088f * s, 0.055f * s, 0.145f * s), Quaternion.Euler(0,  16f,  32f), new Vector3(0.68f, 0.42f, 0.65f) * s);
            }
            else if (!m.IsObsidian)
            {
                // Concept 3: Sculpted Emerald/Gold pelvis armor closing waist -> hips cleanly + crisp diagonal electric-cyan under-pec V-slits!
                AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, "Func_IcPelvisArmor", rig.Pelvis,
                    MechaMeshId.ArmorIcPelvisArmor, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_IcPecCyanSlitL", rig.ChestCore,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3(-0.115f * s, -0.072f * s, 0.190f * s), Quaternion.Euler(8f, -24f, -26f), new Vector3(1.10f, 0.42f, 0.65f) * s);
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_IcPecCyanSlitR", rig.ChestCore,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3( 0.115f * s, -0.072f * s, 0.190f * s), Quaternion.Euler(8f,  24f,  26f), new Vector3(1.10f, 0.42f, 0.65f) * s);
            }
            else
            {
                // Concept 2: ICONIC recessed vertical-slat burnished-bronze lower-chest radiator grille + flanking warm amber-orange slits!
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_OrChestGrille", rig.ChestCore,
                    MechaMeshId.FuncOrChestGrille, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_OrChestSlitL", rig.ChestCore,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3(-0.145f * s, -0.052f * s, 0.210f * s), Quaternion.Euler(-6f, -26f, -14f), new Vector3(0.95f, 0.46f, 0.68f) * s);
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_OrChestSlitR", rig.ChestCore,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3( 0.145f * s, -0.052f * s, 0.210f * s), Quaternion.Euler(-6f,  26f,  14f), new Vector3(0.95f, 0.46f, 0.68f) * s);
            }

            Renderer exhaustRend = AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_DorsalExhaustStacks", rig.ChestCore,
                MechaMeshId.FuncExhaustStack, matDarkAlloy, new Vector3(0, 0.10f * s, -0.04f), Quaternion.identity, Vector3.one * s);
            driver.MicroIdleVents.Add(exhaustRend.transform);

            // --- LAYER 3: WAVE 14 CONCEPT DETACHABLE TORSO & ABDOMINAL ARMOR PLATES (WITH CHILD TRIM & VENTS!) ---
            if (m.IsShogun)
            {
                Transform abV = CreateArmorPlateRoot("Armor_Torso_AbdomenV", rig.Spine, new Vector3(0, 0.08f * s, 0), Quaternion.identity);
                AddChildMesh("Mesh", abV, MechaMeshId.ArmorSpAbdomenV, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, abV, detachTier: 1, "Armor_Torso_AbdomenV");

                Transform chestL = CreateArmorPlateRoot("Armor_Torso_ChestLeft", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", chestL, MechaMeshId.ArmorSpChestLeft, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddChildMesh("ChestTrim", chestL, MechaMeshId.ArmorSpChestTrim, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddChildMesh("ChestVents", chestL, MechaMeshId.ArmorSpChestVents, matFaceMesh, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, chestL, detachTier: 1, "Armor_Torso_ChestLeft");

                Transform chestR = CreateArmorPlateRoot("Armor_Torso_ChestRight", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", chestR, MechaMeshId.ArmorSpChestRight, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, chestR, detachTier: 2, "Armor_Torso_ChestRight");

                Transform backSpine = CreateArmorPlateRoot("Armor_Torso_BackSpine", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", backSpine, MechaMeshId.ArmorSpBackSpine, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, backSpine, detachTier: 1, "Armor_Torso_BackSpine");

                Transform backWings = CreateArmorPlateRoot("Armor_Torso_BackWings", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", backWings, MechaMeshId.ArmorSpBackWings, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, backWings, detachTier: 2, "Armor_Torso_BackWings");
            }
            else if (!m.IsObsidian)
            {
                Transform abdomenPlate = CreateArmorPlateRoot("Armor_Torso_AbdomenSlats", rig.Spine, new Vector3(0, 0.08f * s, 0), Quaternion.identity);
                AddChildMesh("Slats", abdomenPlate, MechaMeshId.FuncAbdomenSlats, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, abdomenPlate, detachTier: 1, "Armor_Torso_AbdomenSlats");

                Transform chestL = CreateArmorPlateRoot("Armor_Torso_ChestLeft", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", chestL, MechaMeshId.ArmorIcChestLeft, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddChildMesh("GoldVChevron", chestL, MechaMeshId.ArmorIcChestTrim, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddChildMesh("IntakeGrilles", chestL, MechaMeshId.ArmorIcChestVents, matFaceMesh, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, chestL, detachTier: 1, "Armor_Torso_ChestLeft");

                Transform chestR = CreateArmorPlateRoot("Armor_Torso_ChestRight", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", chestR, MechaMeshId.ArmorIcChestRight, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, chestR, detachTier: 2, "Armor_Torso_ChestRight");

                Transform backCowl = CreateArmorPlateRoot("Armor_Torso_BackCowl", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", backCowl, MechaMeshId.ArmorIcBackCowl, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, backCowl, detachTier: 2, "Armor_Torso_BackCowl");
            }
            else
            {
                Transform abdomenBelt = CreateArmorPlateRoot("Armor_Torso_AbdomenSlats", rig.Spine, new Vector3(0, 0.08f * s, 0), Quaternion.identity);
                AddChildMesh("Mesh", abdomenBelt, MechaMeshId.ArmorOrAbdomenBelt, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, abdomenBelt, detachTier: 1, "Armor_Torso_AbdomenSlats");

                Transform sternumV = CreateArmorPlateRoot("Armor_Torso_SternumV", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", sternumV, MechaMeshId.ArmorOrSternumV, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddChildMesh("RollCageBronzeTrim", sternumV, MechaMeshId.ArmorOrChestTrim, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, sternumV, detachTier: 1, "Armor_Torso_SternumV");

                Transform pecL = CreateArmorPlateRoot("Armor_Torso_PecLeft", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", pecL, MechaMeshId.ArmorOrPecLeft, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, pecL, detachTier: 2, "Armor_Torso_PecLeft");

                Transform pecR = CreateArmorPlateRoot("Armor_Torso_PecRight", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", pecR, MechaMeshId.ArmorOrPecRight, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, pecR, detachTier: 2, "Armor_Torso_PecRight");

                Transform backCowl = CreateArmorPlateRoot("Armor_Torso_BackCowl", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", backCowl, MechaMeshId.ArmorOrBackVentCowl, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, backCowl, detachTier: 2, "Armor_Torso_BackCowl");
            }
        }

        private static void BuildHeadAssembly(
            RobotRigRefs rig,
            RobotMechanicalDetailDriver driver,
            RobotMetrics m,
            Material matEndo, Material matDarkAlloy, Material matChrome, Material matCopper, Material matHose,
            Material matPrimary, Material matSecondary, Material matFaceMesh, Material matVisor)
        {
            // Wave 15 Compact Heroic 8.8-Head Scale (low-seated head nested cleanly between high trapezius collars!)
            float s = m.HeadScale;

            AddPartMesh(rig, BodyPartId.Head, LayerKind.Endo, "Endo_NeckColumn", rig.Neck, MechaMeshId.EndoVertebra, matDarkAlloy,
                new Vector3(0, 0.032f, 0), Quaternion.identity, Vector3.one * (0.76f * s));
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Endo, "Endo_NeckCoil", rig.Neck, MechaMeshId.EndoCopperCoil, matCopper,
                new Vector3(0, 0.018f, 0), Quaternion.Euler(0, 0, 90f), new Vector3(0.66f, 0.60f, 0.60f) * s);
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Endo, "Endo_NeckDataHose", rig.Neck, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(0, 0.025f, -0.012f), Quaternion.identity, Vector3.one * (0.72f * s));

            AddTelescopingPiston(rig, driver, BodyPartId.Head, "NeckPistonL",
                rig.ChestCore, new Vector3(-0.072f * m.BodyScale, 0.24f * m.BodyScale, -0.030f),
                rig.Head, new Vector3(-0.054f * s, -0.040f * s, -0.038f * s),
                matDarkAlloy, matChrome, 0.44f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.Head, "NeckPistonR",
                rig.ChestCore, new Vector3( 0.072f * m.BodyScale, 0.24f * m.BodyScale, -0.030f),
                rig.Head, new Vector3( 0.054f * s, -0.040f * s, -0.038f * s),
                matDarkAlloy, matChrome, 0.44f * s);

            AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_HeadSkull", rig.Head, MechaMeshId.FuncHeadSkull,
                m.IsObsidian || m.IsShogun ? matDarkAlloy : matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);

            if (m.IsShogun)
            {
                AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_SpVisorShield", rig.Head, MechaMeshId.FuncSpVisorShield,
                    matDarkAlloy, Vector3.zero, Quaternion.identity, Vector3.one * s);
                Renderer spVisor = AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_OpticalVisor", rig.Head,
                    MechaMeshId.FuncSpVisorSlit, matVisor, Vector3.zero, Quaternion.identity, Vector3.one * s);
                driver.VisorRenderer = spVisor;
            }
            else
            {
                AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_FaceMeshPlate", rig.Head, MechaMeshId.FuncJawGrille,
                    matDarkAlloy, Vector3.zero, Quaternion.identity, Vector3.one * s);

                if (!m.IsObsidian)
                {
                    // Concept 3: Glossy Racing Emerald Ranger hat crown dome!
                    AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_RibbedCrown", rig.Head, MechaMeshId.FuncRibbedCrown, matPrimary,
                        Vector3.zero, Quaternion.identity, Vector3.one * s);
                }

                Renderer visorRend = AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_OpticalVisor", rig.Head,
                    m.IsObsidian ? MechaMeshId.FuncVisorObsidian : MechaMeshId.FuncVisorIronclad,
                    matVisor, Vector3.zero, Quaternion.identity, Vector3.one * s);
                driver.VisorRenderer = visorRend;
            }

            var visorLightObj = new GameObject("Func_VisorPointLight");
            visorLightObj.transform.SetParent(rig.Head, false);
            visorLightObj.transform.localPosition = new Vector3(0, 0.042f, 0.125f);
            var visorLight = visorLightObj.AddComponent<Light>();
            visorLight.type = LightType.Point;
            visorLight.color = m.IsShogun ? new Color(0.28f, 0.93f, 1.0f) : m.IsObsidian ? new Color(1.0f, 0.55f, 0.10f) : new Color(0.18f, 0.92f, 1.0f);
            visorLight.intensity = driver.BaseVisorLightIntensity;
            visorLight.range = 0.22f;
            visorLight.shadows = LightShadows.None;
            driver.VisorPointLight = visorLight;
            rig.GetOrCreatePartGroup(BodyPartId.Head).PartEmissiveLight = visorLight;

            if (m.IsShogun)
            {
                Transform dome = CreateArmorPlateRoot("Armor_Head_Dome", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", dome, MechaMeshId.ArmorSpHeadDome, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Head, dome, detachTier: 1, "Armor_Head_Dome");

                Transform jaw = CreateArmorPlateRoot("Armor_Head_Jaw", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", jaw, MechaMeshId.ArmorSpHeadJaw, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Head, jaw, detachTier: 2, "Armor_Head_Jaw");
            }
            else if (!m.IsObsidian)
            {
                // Concept 3: Lowered wide-brimmed Ranger/Matador emerald hat-brim + champagne-gold rim + razor-thin cyan wingtip slits!
                Transform brow = CreateArmorPlateRoot("Armor_Head_BrowPlate", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", brow, MechaMeshId.ArmorIcHeadBrow, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddChildMesh("BrimGoldTrim", brow, MechaMeshId.ArmorIcHeadBrimTrim, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddChildMesh("BrimCyanSlitL", brow, MechaMeshId.FuncSubframeGlowBar, matVisor,
                    new Vector3(-0.225f * s, 0.086f * s, 0.056f * s), Quaternion.Euler(0, -14f, -12f), new Vector3(0.56f, 0.34f, 0.48f) * s);
                AddChildMesh("BrimCyanSlitR", brow, MechaMeshId.FuncSubframeGlowBar, matVisor,
                    new Vector3( 0.225f * s, 0.086f * s, 0.056f * s), Quaternion.Euler(0,  14f,  12f), new Vector3(0.56f, 0.34f, 0.48f) * s);
                rig.RegisterArmorPlate(BodyPartId.Head, brow, detachTier: 1, "Armor_Head_BrowPlate");

                // Concept 3: Sleek angular Champagne-Gold full faceplate mask!
                Transform jaw = CreateArmorPlateRoot("Armor_Head_JawGuard", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", jaw, MechaMeshId.ArmorIcHeadJaw, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Head, jaw, detachTier: 2, "Armor_Head_JawGuard");
            }
            else
            {
                Transform dome = CreateArmorPlateRoot("Armor_Head_CrimsonCrest", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", dome, MechaMeshId.ArmorOrCrimsonCrest, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Head, dome, detachTier: 1, "Armor_Head_CrimsonCrest");

                // Concept 2: Burnished-bronze juggernaut jaw & cheek faceplate!
                Transform mask = CreateArmorPlateRoot("Armor_Head_FaceMask", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", mask, MechaMeshId.ArmorOrFaceMask, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Head, mask, detachTier: 2, "Armor_Head_FaceMask");
            }
        }

        private static void BuildArmAssembly(
            RobotRigRefs rig,
            RobotMechanicalDetailDriver driver,
            RobotMetrics m,
            bool isLeft,
            Material matEndo, Material matDarkAlloy, Material matChrome, Material matCopper, Material matHose,
            Material matPrimary, Material matSecondary, Material matFaceMesh, Material matCore, Material matSeamAccent)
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

            // --- LAYER 1: ENDOSKELETON (SLIMMER, LONG ATHLETIC REACH ALONG -Y, FUSED SHOULDER SOCKET!) ---
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ShoulderServo", shoulder, MechaMeshId.EndoServoDrum, matDarkAlloy,
                new Vector3(-side * 0.022f * s, 0f, 0f), Quaternion.identity, new Vector3(1.28f * s, 1.04f * s, 1.04f * s));
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ShoulderCoil", shoulder, MechaMeshId.EndoCopperCoil, matCopper,
                new Vector3(-side * 0.014f * s, 0f, 0f), Quaternion.identity, new Vector3(1.18f * s, 1.00f * s, 1.00f * s));

            float upperLen = Vector3.Distance(shoulder.position, elbow.position);
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_UpperTruss", upperArm, MechaMeshId.EndoLimbTruss, matEndo,
                Vector3.zero, Quaternion.identity, new Vector3(0.95f * s, upperLen * 0.92f, 0.95f * s));

            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ElbowServo", elbow, MechaMeshId.EndoServoDrum, matDarkAlloy,
                Vector3.zero, Quaternion.identity, Vector3.one * (0.86f * s));
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ElbowCoil", elbow, MechaMeshId.EndoCopperCoil, matCopper,
                Vector3.zero, Quaternion.identity, Vector3.one * (0.86f * s));
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ElbowHose", elbow, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(side * 0.038f * s, 0, -0.015f), Quaternion.Euler(0, side * 35f, 0), Vector3.one * (0.92f * s));

            float foreLen = Vector3.Distance(elbow.position, fist.position);
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ForearmTruss", forearm, MechaMeshId.EndoLimbTruss, matEndo,
                Vector3.zero, Quaternion.identity, new Vector3(0.92f * s, foreLen * 0.90f, 0.92f * s));

            Material ramCylMat = m.IsObsidian ? matSecondary : matDarkAlloy;
            AddTelescopingPiston(rig, driver, part, $"{prefix}_BicepPiston",
                shoulder, new Vector3(side * 0.058f * s, -0.03f, -0.036f),
                elbow, new Vector3(side * 0.052f * s, 0.03f, -0.036f),
                ramCylMat, matChrome, 0.72f * s);
            AddTelescopingPiston(rig, driver, part, $"{prefix}_ForearmPiston",
                elbow, new Vector3(side * 0.045f * s, -0.03f, 0.035f),
                forearm, new Vector3(side * 0.040f * s, -0.10f, 0.035f),
                ramCylMat, matChrome, 0.65f * s);

            // --- LAYER 2: WAVE 14 CONCEPT CLEARCOAT BOXING GLOVES & METALLIC WRIST COLLARS ---
            MechaMeshId gloveMeshId = m.IsShogun
                ? MechaMeshId.FuncSpBoxingGlove
                : m.IsObsidian ? MechaMeshId.FuncBoxingFistObsidian : MechaMeshId.FuncBoxingFistIronclad;
            AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_BoxingGlove", fist,
                gloveMeshId, matPrimary,
                Vector3.zero, Quaternion.identity, new Vector3(isLeft ? -1f : 1f, 1f, 1f));

            if (m.IsShogun)
            {
                AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_GloveGoldShell", fist,
                    MechaMeshId.FuncSpGloveGoldShell, matSecondary,
                    Vector3.zero, Quaternion.identity, new Vector3(isLeft ? -1f : 1f, 1f, 1f));
            }
            else if (!m.IsObsidian)
            {
                AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_GloveBronzePlates", fist,
                    MechaMeshId.FuncGloveBronzePlates, matSecondary,
                    Vector3.zero, Quaternion.identity, new Vector3(isLeft ? -1f : 1f, 1f, 1f));
            }
            else
            {
                // Concept 2: Heavy double burnished-bronze juggernaut boxing wrist collar!
                AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_GloveBronzeCollar", fist,
                    MechaMeshId.FuncGloveEmeraldSeam, matSecondary,
                    Vector3.zero, Quaternion.identity, new Vector3(isLeft ? -1f : 1f, 1f, 1f));
            }

            // --- LAYER 3: WAVE 14 CONCEPT PAULDRONS, ARM GAUNTLETS, TRIM OVERLAYS & MICRO-LEDS ---
            if (m.IsShogun)
            {
                Transform wingP = CreateArmorPlateRoot($"Armor_{prefix}_WingPauldron", shoulder, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", wingP, MechaMeshId.ArmorSpWingPauldron, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("SodeTrim", wingP, MechaMeshId.ArmorSpPauldronTrim, matSecondary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("SodeVents", wingP, MechaMeshId.ArmorSpPauldronVents, matFaceMesh, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                rig.RegisterArmorPlate(part, wingP, detachTier: 2, $"Armor_{prefix}_WingPauldron");

                Transform bicep = CreateArmorPlateRoot($"Armor_{prefix}_Bicep", upperArm, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", bicep, MechaMeshId.ArmorSpBicep, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                rig.RegisterArmorPlate(part, bicep, detachTier: 1, $"Armor_{prefix}_Bicep");

                Transform forearmPlate = CreateArmorPlateRoot($"Armor_{prefix}_Forearm", forearm, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", forearmPlate, MechaMeshId.ArmorSpForearm, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("ForearmTrim", forearmPlate, MechaMeshId.ArmorSpForearmTrim, matSecondary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                // Concept 1 signature: 4 crisp tiny ice-cyan forearm LED dots!
                for (int d = 0; d < 4; d++)
                {
                    float dy = Mathf.Lerp(0.055f, -0.065f, d / 3f) * s;
                    AddChildMesh($"ForearmDot_{d}", forearmPlate, MechaMeshId.FuncSubframeGlowBar, matCore,
                        new Vector3(side * 0.132f * s, dy, 0.052f * s), Quaternion.Euler(0, side * 66f, 0), new Vector3(0.14f, 0.45f, 0.55f) * s);
                }
                rig.RegisterArmorPlate(part, forearmPlate, detachTier: 1, $"Armor_{prefix}_Forearm");
            }
            else if (!m.IsObsidian)
            {
                if (isLeft)
                {
                    Transform shield = CreateArmorPlateRoot("Armor_LeftArm_ShieldPauldron", shoulder, Vector3.zero, Quaternion.identity);
                    AddChildMesh("ShieldMain", shield, MechaMeshId.ArmorIcShieldPauldron, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    AddChildMesh("MantleGoldTrim", shield, MechaMeshId.ArmorIcPauldronTrim, matSecondary, Vector3.zero, Quaternion.identity, new Vector3(-s, s, s));
                    rig.RegisterArmorPlate(part, shield, detachTier: 2, "Armor_LeftArm_ShieldPauldron");

                    Transform bicep = CreateArmorPlateRoot("Armor_LeftArm_BicepGuard", upperArm, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", bicep, MechaMeshId.ArmorIcBicepGuard, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(-s, s, s));
                    rig.RegisterArmorPlate(part, bicep, detachTier: 1, "Armor_LeftArm_BicepGuard");

                    Transform cuff = CreateArmorPlateRoot("Armor_LeftArm_ForearmCuff", forearm, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", cuff, MechaMeshId.ArmorIcForearmCuff, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    AddChildMesh("ForearmGoldTrim", cuff, MechaMeshId.ArmorIcForearmTrim, matSecondary, Vector3.zero, Quaternion.identity, new Vector3(-s, s, s));
                    AddChildMesh("ForearmCyanSlit", cuff, MechaMeshId.FuncSubframeGlowBar, matCore,
                        new Vector3(-0.112f * s, -0.015f * s, 0.032f * s), Quaternion.Euler(0, -76f, 88f), new Vector3(1.15f, 0.36f, 0.50f) * s);
                    rig.RegisterArmorPlate(part, cuff, detachTier: 1, "Armor_LeftArm_ForearmCuff");
                }
                else
                {
                    Transform rPauldron = CreateArmorPlateRoot("Armor_RightArm_Pauldron", shoulder, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", rPauldron, MechaMeshId.ArmorIcRightPauldron, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    AddChildMesh("MantleGoldTrim", rPauldron, MechaMeshId.ArmorIcPauldronTrim, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    rig.RegisterArmorPlate(part, rPauldron, detachTier: 2, "Armor_RightArm_Pauldron");

                    Transform rBicep = CreateArmorPlateRoot("Armor_RightArm_BicepGuard", upperArm, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", rBicep, MechaMeshId.ArmorIcBicepGuard, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    rig.RegisterArmorPlate(part, rBicep, detachTier: 1, "Armor_RightArm_BicepGuard");

                    Transform elbowCap = CreateArmorPlateRoot("Armor_RightArm_ElbowCap", elbow, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", elbowCap, MechaMeshId.ArmorIcElbowCap, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    rig.RegisterArmorPlate(part, elbowCap, detachTier: 1, "Armor_RightArm_ElbowCap");

                    Transform cuff = CreateArmorPlateRoot("Armor_RightArm_ForearmCuff", forearm, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", cuff, MechaMeshId.ArmorIcForearmCuff, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    AddChildMesh("ForearmGoldTrim", cuff, MechaMeshId.ArmorIcForearmTrim, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    AddChildMesh("ForearmCyanSlit", cuff, MechaMeshId.FuncSubframeGlowBar, matCore,
                        new Vector3( 0.112f * s, -0.015f * s, 0.032f * s), Quaternion.Euler(0,  76f, -88f), new Vector3(1.15f, 0.36f, 0.50f) * s);
                    rig.RegisterArmorPlate(part, cuff, detachTier: 1, "Armor_RightArm_ForearmCuff");
                }
            }
            else
            {
                // Concept 2: Colossal domed crimson juggernaut pauldron + bronze rim + dark recessed dome vents + twin glowing amber rim slits!
                Transform ramPauldron = CreateArmorPlateRoot($"Armor_{prefix}_RamPauldron", shoulder, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", ramPauldron, MechaMeshId.ArmorOrRamPauldron, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("PauldronBronzeTrim", ramPauldron, MechaMeshId.ArmorOrPauldronTrim, matSecondary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("PauldronVents", ramPauldron, MechaMeshId.ArmorOrPauldronVents, matFaceMesh, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("PauldronAmberSlitF", ramPauldron, MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3(side * 0.162f * s, 0.018f * s, 0.144f * s), Quaternion.Euler(10f, side * 42f, side * -8f), new Vector3(1.12f, 0.38f, 0.48f) * s);
                AddChildMesh("PauldronAmberSlitSide", ramPauldron, MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3(side * 0.200f * s, 0.012f * s, 0.010f * s), Quaternion.Euler(0f, side * 88f, side * -8f), new Vector3(0.95f, 0.38f, 0.48f) * s);
                rig.RegisterArmorPlate(part, ramPauldron, detachTier: 2, $"Armor_{prefix}_RamPauldron");

                Transform bicep = CreateArmorPlateRoot($"Armor_{prefix}_BicepShell", upperArm, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", bicep, MechaMeshId.ArmorOrBicepShell, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(part, bicep, detachTier: 1, $"Armor_{prefix}_BicepShell");

                Transform crusher = CreateArmorPlateRoot($"Armor_{prefix}_CrusherGauntlet", forearm, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", crusher, MechaMeshId.ArmorOrCrusherGauntlet, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddChildMesh("ForearmBronzeBands", crusher, MechaMeshId.ArmorOrForearmTrim, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddChildMesh("ForearmAmberSlit", crusher, MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3(side * 0.145f * s, -0.040f * s, 0.056f * s), Quaternion.Euler(0, side * 66f, 0), new Vector3(0.95f, 0.44f, 0.56f) * s);
                rig.RegisterArmorPlate(part, crusher, detachTier: 1, $"Armor_{prefix}_CrusherGauntlet");
            }
        }

        private static void BuildLegAssembly(
            RobotRigRefs rig,
            RobotMechanicalDetailDriver driver,
            RobotMetrics m,
            bool isLeft,
            Material matEndo, Material matDarkAlloy, Material matChrome, Material matCopper, Material matHose,
            Material matPrimary, Material matSecondary, Material matFaceMesh, Material matCore)
        {
            string suffix = isLeft ? "L" : "R";
            float side = isLeft ? -1f : 1f;
            float s = m.BodyScale;

            Transform hip = isLeft ? rig.LeftHip : rig.RightHip;
            Transform thigh = isLeft ? rig.LeftThigh : rig.RightThigh;
            Transform knee = isLeft ? rig.LeftKnee : rig.RightKnee;
            Transform shin = isLeft ? rig.LeftShin : rig.RightShin;
            Transform foot = isLeft ? rig.LeftFoot : rig.RightFoot;

            // Wave 15 Iconic Real Steel Twin Rotary Hip Gear Drums flanking the compact central pelvic keel!
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_HipServo_{suffix}", hip, MechaMeshId.EndoServoDrum, matDarkAlloy,
                new Vector3(-side * 0.024f * s, 0.015f * s, 0f), Quaternion.identity, new Vector3(0.92f, 1.38f, 1.38f) * s);
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_HipCoil_{suffix}", hip, MechaMeshId.EndoCopperCoil, matSecondary,
                new Vector3(-side * 0.024f * s, 0.015f * s, 0f), Quaternion.identity, new Vector3(0.86f, 1.28f, 1.28f) * s);

            float thighLen = Vector3.Distance(hip.position, knee.position);
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_ThighTruss_{suffix}", thigh, MechaMeshId.EndoLimbTruss, matEndo,
                Vector3.zero, Quaternion.identity, new Vector3(1.04f * s, thighLen * 0.90f, 1.04f * s));

            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_KneeServo_{suffix}", knee, MechaMeshId.EndoServoDrum, matDarkAlloy,
                Vector3.zero, Quaternion.identity, Vector3.one * (0.92f * s));
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_KneeCoil_{suffix}", knee, MechaMeshId.EndoCopperCoil, matCopper,
                Vector3.zero, Quaternion.identity, Vector3.one * (0.92f * s));

            float shinLen = Vector3.Distance(knee.position, foot.position);
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_ShinTruss_{suffix}", shin, MechaMeshId.EndoLimbTruss, matEndo,
                Vector3.zero, Quaternion.identity, new Vector3(0.96f * s, shinLen * 0.90f, 0.96f * s));

            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_ShinHose_{suffix}", shin, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(side * 0.032f * s, 0.02f, -0.015f), Quaternion.Euler(0, side * 30f, 0), Vector3.one * (0.86f * s));

            Material calfCylMat = m.IsObsidian ? matSecondary : matDarkAlloy;
            AddTelescopingPiston(rig, driver, BodyPartId.Legs, $"QuadPiston_{suffix}",
                hip, new Vector3(side * 0.045f * s, -0.02f, 0.055f * s),
                knee, new Vector3(side * 0.040f * s, 0.04f, 0.060f * s),
                calfCylMat, matChrome, 0.80f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.Legs, $"AchillesPistonOuter_{suffix}",
                knee, new Vector3(side * 0.034f * s, -0.04f, -0.060f * s),
                foot, new Vector3(side * 0.036f * s, 0.02f, -0.115f * s),
                calfCylMat, matChrome, 0.62f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.Legs, $"AchillesPistonInner_{suffix}",
                knee, new Vector3(-side * 0.034f * s, -0.04f, -0.060f * s),
                foot, new Vector3(-side * 0.036f * s, 0.02f, -0.115f * s),
                calfCylMat, matChrome, 0.62f * s);

            // Wave 14 Concept Kneecap (Matte-satin metallic kneecap across all 3 concepts!)
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_KneeShield_{suffix}", knee,
                m.IsShogun ? MechaMeshId.FuncSpKneeGuard : (m.IsObsidian ? MechaMeshId.FuncFloatingKneeShieldOr : MechaMeshId.FuncFloatingKneeShieldIc),
                matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);

            // Crisp horizontal micro-LED knee slit (warm amber on ObsidianRex, subtle ice-cyan on ShogunPulse!)
            if (m.IsObsidian)
            {
                AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_KneeAmberSlit_{suffix}", knee,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3(0, -0.068f * s, 0.146f * s), Quaternion.Euler(-8f, 0, 0), new Vector3(0.90f, 0.44f, 0.56f) * s);
            }
            else if (m.IsShogun)
            {
                AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_KneeCyanSlit_{suffix}", knee,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3(0, 0.056f * s, 0.132f * s), Quaternion.Euler(-8f, 0, 0), new Vector3(0.45f, 0.36f, 0.50f) * s);
            }

            // Wave 14 Concept-Specific Combat Boots + Metallic Toe/Heel Trim + Crisp Toe Micro-LED!
            MechaMeshId bootMeshId = m.IsShogun
                ? MechaMeshId.FuncSpCyberBoot
                : (m.IsObsidian ? MechaMeshId.FuncOrStomperBoot : MechaMeshId.FuncCombatBoot);
            MechaMeshId bootTrimId = m.IsShogun
                ? MechaMeshId.FuncSpBootTrim
                : (m.IsObsidian ? MechaMeshId.FuncOrBootTrim : MechaMeshId.FuncIcBootTrim);

            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_CombatBoot_{suffix}", foot,
                bootMeshId, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_CombatBootTrim_{suffix}", foot,
                bootTrimId, matSecondary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_BootSoleTread_{suffix}", foot, MechaMeshId.ArmorOrHazardTrimBar,
                matHose, new Vector3(0, -0.080f * s, 0.03f * s), Quaternion.identity, new Vector3(0.92f * s, 0.36f * s, 8.8f * s));
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_BootToeLed_{suffix}", foot,
                MechaMeshId.FuncSubframeGlowBar, matCore,
                new Vector3(0, -0.060f * s, (m.IsObsidian ? 0.240f : 0.208f) * s), Quaternion.identity,
                new Vector3(m.IsObsidian ? 0.70f : 0.40f, 0.34f, 0.44f) * s);

            if (m.IsShogun)
            {
                Transform thighPlate = CreateArmorPlateRoot($"Armor_Legs_Thigh{suffix}", thigh, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", thighPlate, MechaMeshId.ArmorSpThigh, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("TassetTrim", thighPlate, MechaMeshId.ArmorSpThighTrim, matSecondary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                rig.RegisterArmorPlate(BodyPartId.Legs, thighPlate, detachTier: 1, $"Armor_Legs_Thigh{suffix}");

                Transform shinCalf = CreateArmorPlateRoot($"Armor_Legs_Shin{suffix}", shin, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", shinCalf, MechaMeshId.ArmorSpShinCalf, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("ShinTrim", shinCalf, MechaMeshId.ArmorSpShinTrim, matSecondary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                // Concept 1 signature: 3 crisp tiny ice-cyan vertical shin LED dots!
                for (int d = 0; d < 3; d++)
                {
                    float dy = Mathf.Lerp(0.068f, -0.022f, d / 2f) * s;
                    AddChildMesh($"ShinDot_{d}", shinCalf, MechaMeshId.FuncSubframeGlowBar, matCore,
                        new Vector3(side * 0.088f * s, dy, 0.106f * s), Quaternion.Euler(0, side * 38f, 0), new Vector3(0.14f, 0.44f, 0.55f) * s);
                }
                rig.RegisterArmorPlate(BodyPartId.Legs, shinCalf, detachTier: 2, $"Armor_Legs_Shin{suffix}");
            }
            else if (!m.IsObsidian)
            {
                Transform thighPlate = CreateArmorPlateRoot($"Armor_Legs_Thigh{suffix}", thigh, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", thighPlate, MechaMeshId.ArmorIcThighPlate, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("ThighGoldTrim", thighPlate, MechaMeshId.ArmorIcThighTrim, matSecondary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("ThighVentGrille", thighPlate, MechaMeshId.ArmorIcThighVent, matFaceMesh, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("ThighCyanSlit", thighPlate, MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3(side * 0.042f * s, -0.092f * s, 0.128f * s), Quaternion.Euler(0, side * 18f, side * 18f), new Vector3(0.75f, 0.36f, 0.50f) * s);
                rig.RegisterArmorPlate(BodyPartId.Legs, thighPlate, detachTier: 1, $"Armor_Legs_Thigh{suffix}");

                Transform shinGreave = CreateArmorPlateRoot($"Armor_Legs_Shin{suffix}", shin, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", shinGreave, MechaMeshId.ArmorIcShinGreave, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("ShinGoldTrim", shinGreave, MechaMeshId.ArmorIcShinTrim, matSecondary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("ShinVentGrille", shinGreave, MechaMeshId.ArmorIcShinVent, matFaceMesh, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("ShinCyanSlit", shinGreave, MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3(side * 0.098f * s, 0.032f * s, 0.088f * s), Quaternion.Euler(0, side * 48f, side * -78f), new Vector3(1.05f, 0.36f, 0.50f) * s);
                rig.RegisterArmorPlate(BodyPartId.Legs, shinGreave, detachTier: 2, $"Armor_Legs_Shin{suffix}");
            }
            else
            {
                Transform thighPlate = CreateArmorPlateRoot($"Armor_Legs_ThighPlate{suffix}", thigh, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", thighPlate, MechaMeshId.ArmorOrThighPlate, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("ThighBronzeTrim", thighPlate, MechaMeshId.ArmorOrThighTrim, matSecondary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                rig.RegisterArmorPlate(BodyPartId.Legs, thighPlate, detachTier: 1, $"Armor_Legs_ThighPlate{suffix}");

                Transform greave = CreateArmorPlateRoot($"Armor_Legs_HeavyGreave{suffix}", shin, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", greave, MechaMeshId.ArmorOrHeavyGreave, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("ShinBronzeCuffs", greave, MechaMeshId.ArmorOrShinTrim, matSecondary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("ShinFrontGrille", greave, MechaMeshId.ArmorOrShinVent, matFaceMesh, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                rig.RegisterArmorPlate(BodyPartId.Legs, greave, detachTier: 2, $"Armor_Legs_HeavyGreave{suffix}");
            }
        }

        private static void BuildHitboxesStrikeVolumesAndSelfCollision(RobotRigRefs rig, RobotMetrics m)
        {
            float s = m.BodyScale;
            float headS = m.HeadScale;

            // ==================== 1. TIGHT PER-LIMB HITBOX COLLIDERS (Layer RobotHitbox = 8, matched to Wave 15 Heroic Canon!) ====================
            // Compact Low-Seated Head
            AddCapsuleHitbox(rig, rig.Head, BodyPartId.Head, new Vector3(0, 0.030f * headS, 0), 0.115f * headS, 0.275f * headS, direction: 1, 1.15f);

            // Broad Heroic V-Taper Chest (horizontal capsule) + Lean Tapered Boxer Waist (vertical capsule)
            float chestRad = m.IsObsidian ? 0.185f * s : 0.162f * s;
            float chestSpan = m.IsObsidian ? 0.66f * s : 0.56f * s;
            AddCapsuleHitbox(rig, rig.ChestCore, BodyPartId.TorsoCore, new Vector3(0, 0.045f * s, 0.015f), chestRad, chestSpan, direction: 0, 1.0f);
            AddCapsuleHitbox(rig, rig.Spine, BodyPartId.TorsoCore, new Vector3(0, 0.08f * s, 0.005f), (m.IsObsidian ? 0.132f : 0.118f) * s, 0.32f * s, direction: 1, 1.0f);

            // Long Heavy Piston-Braced Boxer Arms
            float upperLen = Vector3.Distance(rig.LeftShoulder.position, rig.LeftElbow.position);
            float foreLen = Vector3.Distance(rig.LeftElbow.position, rig.LeftFist.position);
            float upperRad = (m.IsObsidian ? 0.104f : 0.088f) * s;
            float foreRad = (m.IsObsidian ? 0.118f : 0.098f) * s;

            AddCapsuleHitbox(rig, rig.LeftUpperArm, BodyPartId.LeftArm, Vector3.zero, upperRad, upperLen * 0.95f, direction: 1, 0.90f, isGuardSurface: false);
            AddCapsuleHitbox(rig, rig.LeftForearm, BodyPartId.LeftArm, Vector3.zero, foreRad, foreLen * 0.95f, direction: 1, 0.85f, isGuardSurface: true);
            AddSphereHitbox(rig, rig.LeftFist, BodyPartId.LeftArm, m.GloveCenterLocal, m.GloveRadius, 0.65f, isGuardSurface: true);

            AddCapsuleHitbox(rig, rig.RightUpperArm, BodyPartId.RightArm, Vector3.zero, upperRad, upperLen * 0.95f, direction: 1, 0.90f, isGuardSurface: false);
            AddCapsuleHitbox(rig, rig.RightForearm, BodyPartId.RightArm, Vector3.zero, foreRad, foreLen * 0.95f, direction: 1, 0.85f, isGuardSurface: true);
            AddSphereHitbox(rig, rig.RightFist, BodyPartId.RightArm, m.GloveCenterLocal, m.GloveRadius, 0.65f, isGuardSurface: true);

            // Compact Rotary-Drum Pelvis + Long 51%-H Pillar Legs
            float thighLen = Vector3.Distance(rig.LeftHip.position, rig.LeftKnee.position);
            float shinLen = Vector3.Distance(rig.LeftKnee.position, rig.LeftFoot.position);
            float thighRad = (m.IsObsidian ? 0.122f : 0.102f) * s;
            float shinRad = (m.IsObsidian ? 0.112f : 0.092f) * s;

            AddCapsuleHitbox(rig, rig.Pelvis, BodyPartId.Legs, Vector3.zero, 0.126f * s, 0.32f * s, direction: 0, 0.95f);
            AddCapsuleHitbox(rig, rig.LeftThigh, BodyPartId.Legs, Vector3.zero, thighRad, thighLen * 0.94f, direction: 1, 0.95f);
            AddCapsuleHitbox(rig, rig.RightThigh, BodyPartId.Legs, Vector3.zero, thighRad, thighLen * 0.94f, direction: 1, 0.95f);
            AddCapsuleHitbox(rig, rig.LeftShin, BodyPartId.Legs, Vector3.zero, shinRad, shinLen * 0.94f, direction: 1, 0.95f);
            AddCapsuleHitbox(rig, rig.RightShin, BodyPartId.Legs, Vector3.zero, shinRad, shinLen * 0.94f, direction: 1, 0.95f);

            // ==================== 2. EXACT STRIKE VOLUMES (Layer RobotStrike = 9) ====================
            AddStrikeVolume(rig, rig.LeftFist, "Strike_LeftGlove", BodyPartId.LeftArm, m.GloveRadius, isKick: false, isLeftSide: true, m.GloveCenterLocal, isKnee: false);
            AddStrikeVolume(rig, rig.RightFist, "Strike_RightGlove", BodyPartId.RightArm, m.GloveRadius, isKick: false, isLeftSide: false, m.GloveCenterLocal, isKnee: false);

            AddStrikeVolume(rig, rig.LeftFoot, "Strike_LeftFoot", BodyPartId.Legs, 0.105f * s, isKick: true, isLeftSide: true, new Vector3(0, 0.04f, 0.05f), isKnee: false);
            AddStrikeVolume(rig, rig.RightFoot, "Strike_RightFoot", BodyPartId.Legs, 0.105f * s, isKick: true, isLeftSide: false, new Vector3(0, 0.04f, 0.05f), isKnee: false);
            AddStrikeVolume(rig, rig.LeftKnee, "Strike_LeftKnee", BodyPartId.Legs, 0.095f * s, isKick: true, isLeftSide: true, new Vector3(0, 0.01f, 0.05f), isKnee: true);
            AddStrikeVolume(rig, rig.RightKnee, "Strike_RightKnee", BodyPartId.Legs, 0.095f * s, isKick: true, isLeftSide: false, new Vector3(0, 0.01f, 0.05f), isKnee: true);

            // ==================== 3. ANALYTIC SELF-COLLISION CAPSULES (Arm-Body Bounce & Clinch) ====================
            AddSelfCollisionCapsule(rig, rig.ChestCore, "SelfCap_Chest", BodyPartId.TorsoCore,
                new Vector3(-0.115f * s, 0.030f * s, 0.012f), new Vector3(0.115f * s, 0.030f * s, 0.012f),
                m.IsObsidian ? 0.175f * s : 0.148f * s);
            AddSelfCollisionCapsule(rig, rig.Spine, "SelfCap_Abdomen", BodyPartId.TorsoCore,
                new Vector3(0, -0.05f * s, 0.005f), new Vector3(0, 0.21f * s, 0.010f),
                m.IsObsidian ? 0.142f * s : 0.125f * s);
            AddSelfCollisionCapsule(rig, rig.Pelvis, "SelfCap_Pelvis", BodyPartId.Legs,
                new Vector3(-0.085f * s, -0.01f, 0.00f), new Vector3(0.085f * s, -0.01f, 0.00f),
                0.132f * s);
            AddSelfCollisionCapsule(rig, rig.Neck, "SelfCap_Neck", BodyPartId.Head,
                new Vector3(0, -0.01f, 0.00f), new Vector3(0, 0.095f * headS, 0.008f),
                0.078f * headS);
            AddSelfCollisionCapsule(rig, rig.Head, "SelfCap_Head", BodyPartId.Head,
                new Vector3(0, -0.035f * headS, 0.00f), new Vector3(0, 0.095f * headS, 0.00f),
                0.116f * headS);

            // ==================== 4. VFX ANCHORS ====================
            AddVfxAnchor(rig, BodyPartId.Head, "Vfx_Head_Temple", rig.Head, new Vector3(0.10f * headS, 0.035f, 0.03f));
            AddVfxAnchor(rig, BodyPartId.Head, "Vfx_Head_Neck", rig.Neck, new Vector3(0, 0.04f, -0.05f));

            AddVfxAnchor(rig, BodyPartId.TorsoCore, "Vfx_TorsoCore_Reactor", rig.ChestCore, new Vector3(0, -0.01f, 0.14f * s));
            AddVfxAnchor(rig, BodyPartId.TorsoCore, "Vfx_TorsoCore_Exhaust", rig.ChestCore, new Vector3(0, 0.18f * s, -0.17f * s));

            AddVfxAnchor(rig, BodyPartId.LeftArm, "Vfx_LeftArm_Shoulder", rig.LeftShoulder, new Vector3(-0.07f * s, 0.01f, 0.03f));
            AddVfxAnchor(rig, BodyPartId.LeftArm, "Vfx_LeftArm_Elbow", rig.LeftElbow, new Vector3(-0.05f * s, 0, -0.03f));

            AddVfxAnchor(rig, BodyPartId.RightArm, "Vfx_RightArm_Shoulder", rig.RightShoulder, new Vector3(0.07f * s, 0.01f, 0.03f));
            AddVfxAnchor(rig, BodyPartId.RightArm, "Vfx_RightArm_Elbow", rig.RightElbow, new Vector3(0.05f * s, 0, -0.03f));

            AddVfxAnchor(rig, BodyPartId.Legs, "Vfx_Legs_LeftKnee", rig.LeftKnee, new Vector3(0, 0.01f, 0.07f * s));
            AddVfxAnchor(rig, BodyPartId.Legs, "Vfx_Legs_RightKnee", rig.RightKnee, new Vector3(0, 0.01f, 0.07f * s));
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
            // Wave 14 Iter 2 60 FPS Optimization: disable shadow casting on tiny non-silhouette details (LED dots/slits, recessed vents, hidden internal coils/hoses/ribs)!
            bool castShadow = ShouldCastShadow(meshId);
            mr.shadowCastingMode = castShadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            return mr;
        }

        private static bool ShouldCastShadow(MechaMeshId id)
        {
            switch (id)
            {
                case MechaMeshId.FuncSubframeGlowBar:
                case MechaMeshId.FuncVisorIronclad:
                case MechaMeshId.FuncVisorObsidian:
                case MechaMeshId.FuncSpVisorSlit:
                case MechaMeshId.FuncSpVisorShield:
                case MechaMeshId.FuncJawGrille:
                case MechaMeshId.ArmorOrHazardTrimBar:
                case MechaMeshId.ArmorSpChestVents:
                case MechaMeshId.ArmorSpPauldronVents:
                case MechaMeshId.ArmorOrPauldronVents:
                case MechaMeshId.ArmorOrShinVent:
                case MechaMeshId.ArmorIcChestVents:
                case MechaMeshId.ArmorIcThighVent:
                case MechaMeshId.ArmorIcShinVent:
                case MechaMeshId.EndoCopperCoil:
                case MechaMeshId.EndoBraidedHoseLoop:
                case MechaMeshId.EndoVertebra:
                case MechaMeshId.EndoRibArch:
                case MechaMeshId.EndoReactorOrb:
                case MechaMeshId.EndoReactorTurbine6:
                case MechaMeshId.EndoReactorTurbine8:
                case MechaMeshId.EndoReactorCage:
                case MechaMeshId.EndoHydraulicRod:
                    return false;
                default:
                    return true;
            }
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

        private static void AddCapsuleHitbox(
            RobotRigRefs rig,
            Transform joint,
            BodyPartId part,
            Vector3 center,
            float radius,
            float height,
            int direction,
            float dmgMult,
            bool isGuardSurface = false)
        {
            if (joint == null) return;
            var hitGo = new GameObject($"Hitbox_{part}_{joint.name}");
            hitGo.transform.SetParent(joint, false);
            hitGo.transform.localPosition = Vector3.zero;
            hitGo.transform.localRotation = Quaternion.identity;
            hitGo.transform.localScale = Vector3.one;

            var col = hitGo.AddComponent<CapsuleCollider>();
            col.center = center;
            col.radius = radius;
            col.height = Mathf.Max(height, radius * 2f);
            col.direction = direction;
            col.isTrigger = true;

            var hb = hitGo.AddComponent<BodyPartHitbox>();
            hb.Configure(rig, part, rig.FighterIndex, dmgMult, isArmorHitZone: true, isGuardSurface: isGuardSurface);
        }

        private static void AddSphereHitbox(
            RobotRigRefs rig,
            Transform joint,
            BodyPartId part,
            Vector3 center,
            float radius,
            float dmgMult,
            bool isGuardSurface = false)
        {
            if (joint == null) return;
            var hitGo = new GameObject($"Hitbox_{part}_{joint.name}");
            hitGo.transform.SetParent(joint, false);
            hitGo.transform.localPosition = Vector3.zero;
            hitGo.transform.localRotation = Quaternion.identity;
            hitGo.transform.localScale = Vector3.one;

            var col = hitGo.AddComponent<SphereCollider>();
            col.center = center;
            col.radius = radius;
            col.isTrigger = true;

            var hb = hitGo.AddComponent<BodyPartHitbox>();
            hb.Configure(rig, part, rig.FighterIndex, dmgMult, isArmorHitZone: true, isGuardSurface: isGuardSurface);
        }

        private static void AddStrikeVolume(
            RobotRigRefs rig,
            Transform joint,
            string name,
            BodyPartId sourceLimb,
            float radius,
            bool isKick,
            bool isLeftSide,
            Vector3 localCenter,
            bool isKnee)
        {
            if (joint == null) return;
            var go = new GameObject(name);
            go.transform.SetParent(joint, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var sv = go.AddComponent<StrikeVolume>();
            sv.Configure(rig, sourceLimb, rig.FighterIndex, radius, isKick, isLeftSide, localCenter, isKnee);
        }

        private static void AddSelfCollisionCapsule(
            RobotRigRefs rig,
            Transform joint,
            string name,
            BodyPartId part,
            Vector3 localA,
            Vector3 localB,
            float radius)
        {
            if (joint == null) return;
            var go = new GameObject(name);
            go.transform.SetParent(joint, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            Transform ptA = CreateJoint($"{name}_A", go.transform, localA);
            Transform ptB = CreateJoint($"{name}_B", go.transform, localB);

            var cap = go.AddComponent<SelfCollisionCapsule>();
            cap.Configure(rig, part, rig.FighterIndex, ptA, ptB, radius);
        }

        private static void AddVfxAnchor(RobotRigRefs rig, BodyPartId part, string name, Transform parent, Vector3 localOffset)
        {
            Transform anchor = CreateJoint(name, parent, localOffset);
            rig.GetOrCreatePartGroup(part).VfxAnchors.Add(anchor);
        }

        private static Vector3 MirrorX(Vector3 v) => new Vector3(-v.x, v.y, v.z);
    }
}

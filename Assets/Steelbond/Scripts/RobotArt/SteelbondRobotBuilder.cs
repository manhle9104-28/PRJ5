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
            public float GloveRadius;
            public Vector3 GloveCenterLocal;
        }

        private static RobotMetrics GetMetrics(RobotModelId modelId)
        {
            if (modelId == RobotModelId.ShogunPulse)
            {
                // Wave 12 ShogunPulse ("Loi Vo Si", 2.34m): Agile Samurai-Boxer with 3-tier winged shoulders, lightning chest & cascading dorsal spine!
                return new RobotMetrics
                {
                    ModelId = RobotModelId.ShogunPulse,
                    DisplayName = "SHOGUN PULSE",
                    Pelvis = new Vector3(0.00f, 1.19f, 0.00f),
                    Spine = new Vector3(0.00f, 1.38f, -0.01f),
                    ChestCore = new Vector3(0.00f, 1.73f, 0.01f),
                    ReactorTurbine = new Vector3(0.00f, 1.72f, 0.105f),
                    Neck = new Vector3(0.00f, 2.02f, 0.01f),
                    Head = new Vector3(0.00f, 2.16f, 0.02f),
                    CockpitCam = new Vector3(0.00f, 2.19f, 0.17f),

                    // Collinear down -Y: upper=0.42m, fore=0.44m -> Fist at Y=1.02m, glove tip at Y=0.77m! (Tucked cleanly at X=0.34m!)
                    Shoulder = new Vector3(0.34f, 1.88f, 0.00f),
                    UpperArm = new Vector3(0.34f, 1.67f, 0.00f),
                    Elbow = new Vector3(0.34f, 1.46f, 0.00f),
                    Forearm = new Vector3(0.34f, 1.24f, 0.00f),
                    Fist = new Vector3(0.34f, 1.02f, 0.00f),

                    // Collinear down -Y: thigh=0.54m, shin=0.53m -> Hip at 1.155m (49.4% height!), Foot at 0.085m (sole at Y>=0.007m!)
                    Hip = new Vector3(0.175f, 1.155f, 0.00f),
                    Thigh = new Vector3(0.175f, 0.885f, 0.00f),
                    Knee = new Vector3(0.175f, 0.615f, 0.00f),
                    Shin = new Vector3(0.175f, 0.350f, 0.00f),
                    Foot = new Vector3(0.175f, 0.085f, 0.00f),

                    BodyScale = 1.03f,
                    GloveRadius = 0.125f,
                    GloveCenterLocal = new Vector3(0.00f, -0.125f, 0.012f)
                };
            }

            if (modelId == RobotModelId.ObsidianRex)
            {
                // Lean athletic V-taper Zeus-inspired proportions (2.48m tall, head ~1/7.6 height, legs 49% height, arm reach ~1.17m!)
                return new RobotMetrics
                {
                    ModelId = RobotModelId.ObsidianRex,
                    DisplayName = "OBSIDIAN REX",
                    Pelvis = new Vector3(0.00f, 1.24f, 0.00f),
                    Spine = new Vector3(0.00f, 1.44f, -0.01f),
                    ChestCore = new Vector3(0.00f, 1.81f, 0.01f),
                    ReactorTurbine = new Vector3(0.00f, 1.80f, 0.115f),
                    Neck = new Vector3(0.00f, 2.11f, 0.01f),
                    Head = new Vector3(0.00f, 2.26f, 0.02f),
                    CockpitCam = new Vector3(0.00f, 2.29f, 0.18f),

                    // Collinear down -Y: upperLen=0.44m, forearmLen=0.46m -> Fist at Y=1.06m (Tucked cleanly at X=0.37m, zero floating gap!)
                    Shoulder = new Vector3(0.37f, 1.96f, 0.00f),
                    UpperArm = new Vector3(0.37f, 1.74f, 0.00f),
                    Elbow = new Vector3(0.37f, 1.52f, 0.00f),
                    Forearm = new Vector3(0.37f, 1.29f, 0.00f),
                    Fist = new Vector3(0.37f, 1.06f, 0.00f),

                    // Collinear down -Y: thighLen=0.57m, shinLen=0.55m -> Hip at 1.21m (48.8% height!), Foot at 0.09m (sole at Y=0.00!)
                    Hip = new Vector3(0.19f, 1.21f, 0.00f),
                    Thigh = new Vector3(0.19f, 0.925f, 0.00f),
                    Knee = new Vector3(0.19f, 0.64f, 0.00f),
                    Shin = new Vector3(0.19f, 0.365f, 0.00f),
                    Foot = new Vector3(0.19f, 0.09f, 0.00f),

                    BodyScale = 1.08f,
                    GloveRadius = 0.132f,
                    GloveCenterLocal = new Vector3(0.00f, -0.132f, 0.013f)
                };
            }

            // Lean athletic Atom-inspired boxer proportions (2.28m tall, head ~1/7.8 height, legs 49% height, arm reach ~1.06m!)
            return new RobotMetrics
            {
                ModelId = RobotModelId.IroncladMkIV,
                DisplayName = "IRONCLAD MK-IV",
                Pelvis = new Vector3(0.00f, 1.14f, 0.00f),
                Spine = new Vector3(0.00f, 1.32f, -0.01f),
                ChestCore = new Vector3(0.00f, 1.66f, 0.01f),
                ReactorTurbine = new Vector3(0.00f, 1.65f, 0.098f),
                Neck = new Vector3(0.00f, 1.94f, 0.01f),
                Head = new Vector3(0.00f, 2.08f, 0.02f),
                CockpitCam = new Vector3(0.00f, 2.11f, 0.16f),

                // Collinear down -Y: upperLen=0.40m, forearmLen=0.42m -> Fist at Y=0.98m (Tucked cleanly at X=0.31m, zero floating gap!)
                Shoulder = new Vector3(0.31f, 1.80f, 0.00f),
                UpperArm = new Vector3(0.31f, 1.60f, 0.00f),
                Elbow = new Vector3(0.31f, 1.40f, 0.00f),
                Forearm = new Vector3(0.31f, 1.19f, 0.00f),
                Fist = new Vector3(0.31f, 0.98f, 0.00f),

                // Collinear down -Y: thighLen=0.52m, shinLen=0.51m -> Hip at 1.11m (48.7% height!), Foot at 0.08m (sole at Y=0.00!)
                Hip = new Vector3(0.16f, 1.11f, 0.00f),
                Thigh = new Vector3(0.16f, 0.85f, 0.00f),
                Knee = new Vector3(0.16f, 0.59f, 0.00f),
                Shin = new Vector3(0.16f, 0.335f, 0.00f),
                Foot = new Vector3(0.16f, 0.08f, 0.00f),

                BodyScale = 0.98f,
                GloveRadius = 0.118f,
                GloveCenterLocal = new Vector3(0.00f, -0.120f, 0.012f)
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
            Material matAccent = RobotMaterialLibrary.GetOrCreateMaterial(
                m.IsShogun ? RobotMaterialId.ShogunGoldAccent :
                m.IsObsidian ? RobotMaterialId.ObsidianGoldAnodized : RobotMaterialId.IroncladHazardYellow);
            Material matDecal = RobotMaterialLibrary.GetOrCreateMaterial(
                m.IsShogun ? RobotMaterialId.ShogunCalligraphy :
                m.IsObsidian ? RobotMaterialId.ObsidianDecalIX : RobotMaterialId.IroncladDecal04);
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
            driver.CoolCoreLightColor = m.IsShogun ? new Color(1.0f, 0.74f, 0.16f) : m.IsObsidian ? new Color(0.10f, 0.88f, 0.50f) : new Color(0.10f, 0.85f, 1.0f);
            driver.OverheatCoreLightColor = new Color(1.0f, 0.30f, 0.08f);
            driver.BaseCoreLightIntensity = m.IsShogun ? 0.42f : m.IsObsidian ? 0.40f : 0.36f;
            driver.BaseVisorLightIntensity = m.IsShogun ? 0.16f : m.IsObsidian ? 0.16f : 0.14f;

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
            BuildTorsoAndPelvis(rig, driver, m, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matDecal, matCore, matSeamAccent);
            BuildHeadAssembly(rig, driver, m, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matFaceMesh, matVisor);
            BuildArmAssembly(rig, driver, m, isLeft: true, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matDecal, matCore, matSeamAccent);
            BuildArmAssembly(rig, driver, m, isLeft: false, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matDecal, matCore, matSeamAccent);
            BuildLegAssembly(rig, driver, m, isLeft: true, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matCore);
            BuildLegAssembly(rig, driver, m, isLeft: false, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matCore);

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
            Material matPrimary, Material matSecondary, Material matDecal, Material matCore, Material matSeamAccent)
        {
            float s = m.BodyScale;

            // --- LAYER 1: SLIM ATHLETIC ENDOSKELETON ---
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, "Endo_PelvisTruss", rig.Pelvis, MechaMeshId.EndoPelvisTruss, matEndo, Vector3.zero, Quaternion.identity, Vector3.one * s);

            int vertCount = m.IsObsidian ? 6 : 5;
            for (int i = 0; i < vertCount; i++)
            {
                float t = (float)i / (vertCount - 1);
                float y = Mathf.Lerp(-0.07f, 0.34f * s, t);
                float z = Mathf.Lerp(-0.01f, -0.04f * s, t);
                float vScale = Mathf.Lerp(1.02f, 0.88f, t) * s;
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, $"Endo_SpineVertebra_{i + 1}", rig.Spine, MechaMeshId.EndoVertebra, matEndo,
                    new Vector3(0, y, z), Quaternion.Euler(t * 5f, 0, 0), Vector3.one * vScale);
            }

            for (int r = 0; r < 4; r++)
            {
                float t = r / 3f;
                float ry = Mathf.Lerp(-0.13f, 0.12f, t) * s;
                float rx = Mathf.Lerp(0.84f, 1.06f, Mathf.Sin(t * Mathf.PI * 0.75f + 0.3f)) * s;
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, $"Endo_RibCage_Pair{r + 1}", rig.ChestCore, MechaMeshId.EndoRibArch, matEndo,
                    new Vector3(0, ry, 0.00f), Quaternion.identity, new Vector3(rx, s, s));
            }

            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ClavicleYoke", rig.ChestCore, MechaMeshId.EndoClavicleYoke, matDarkAlloy,
                new Vector3(0, 0.185f * s, -0.008f), Quaternion.identity, new Vector3(m.IsObsidian ? 1.12f : 0.94f, s, s));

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
                rig.Pelvis, new Vector3(-0.145f * s, 0.04f, 0.03f),
                rig.ChestCore, new Vector3(-0.155f * s, -0.15f * s, 0.04f),
                waistCylMat, matChrome, 0.84f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.TorsoCore, "LumbarPistonR",
                rig.Pelvis, new Vector3( 0.145f * s, 0.04f, 0.03f),
                rig.ChestCore, new Vector3( 0.155f * s, -0.15f * s, 0.04f),
                waistCylMat, matChrome, 0.84f * s);

            // --- COMPACT RECESSED INTERNAL TURBINE CORE (GLARE-FREE!) ---
            Renderer coreOrbRend = AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ReactorCoreOrb", rig.ChestCore,
                MechaMeshId.EndoReactorOrb, matCore, new Vector3(0, -0.01f, 0.052f * s), Quaternion.identity, Vector3.one * s);
            driver.ReactorCoreRenderer = coreOrbRend;

            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ReactorTurbineRotor", rig.ReactorTurbine,
                m.IsObsidian ? MechaMeshId.EndoReactorTurbine8 : MechaMeshId.EndoReactorTurbine6,
                matDarkAlloy, Vector3.zero, Quaternion.identity, Vector3.one * s);

            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_ReactorContainmentCage", rig.ChestCore,
                MechaMeshId.EndoReactorCage, matDarkAlloy, new Vector3(0, -0.01f, 0.082f * s), Quaternion.identity, Vector3.one * s);

            var lightObj = new GameObject("Func_CorePointLight");
            lightObj.transform.SetParent(rig.ChestCore, false);
            lightObj.transform.localPosition = new Vector3(0, -0.01f, 0.20f * s);
            var coreLight = lightObj.AddComponent<Light>();
            coreLight.type = LightType.Point;
            coreLight.color = driver.CoolCoreLightColor;
            coreLight.intensity = driver.BaseCoreLightIntensity;
            coreLight.range = 0.82f;
            coreLight.shadows = LightShadows.None;
            driver.CorePointLight = coreLight;
            rig.GetOrCreatePartGroup(BodyPartId.TorsoCore).PartEmissiveLight = coreLight;

            // Subtle sternum vent glow + Image-2 recessed inner sub-frame chassis seam LEDs (strictly <= 0.95 HDR, zero glare!)
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_SternumVentGlow", rig.ChestCore,
                MechaMeshId.ArmorOrHazardTrimBar, matCore,
                new Vector3(0, m.IsObsidian ? 0.01f : -0.01f, m.IsObsidian ? 0.148f * s : 0.106f * s),
                Quaternion.identity, new Vector3(m.IsObsidian ? 0.34f : 0.16f, m.IsObsidian ? 0.65f : 1.05f, 0.22f) * s);

            // Recessed collarbone sub-frame LED glow strips peeking out beneath the protective boxer collar!
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_CollarGlowPitL", rig.ChestCore,
                MechaMeshId.FuncSubframeGlowBar, matSeamAccent,
                new Vector3(-0.088f * s, 0.215f * s, 0.068f * s), Quaternion.Euler(18f, -24f, 16f), new Vector3(0.85f, 0.80f, 0.85f) * s);
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_CollarGlowPitR", rig.ChestCore,
                MechaMeshId.FuncSubframeGlowBar, matSeamAccent,
                new Vector3( 0.088f * s, 0.215f * s, 0.068f * s), Quaternion.Euler(18f,  24f, -16f), new Vector3(0.85f, 0.80f, 0.85f) * s);

            if (m.IsShogun)
            {
                // ShogunPulse signature glowing golden-amber diagonal lightning-bolt chest seam + dorsal power port glow!
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_SpLightningSeam", rig.ChestCore,
                    MechaMeshId.FuncSpLightningTrim, matCore, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_SpDorsalPortGlow", rig.ChestCore,
                    MechaMeshId.EndoReactorOrb, matCore, new Vector3(0, 0.125f * s, -0.190f * s), Quaternion.identity, Vector3.one * (0.34f * s));
            }
            else if (!m.IsObsidian)
            {
                // Image-2 recessed horizontal cyan LED sub-frame seam bars peeking between pecs, ribs, and waist!
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_PecSeamGlowL", rig.ChestCore,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3(-0.118f * s, -0.022f * s, 0.124f * s), Quaternion.Euler(0, -14f, 4f), new Vector3(1.15f, 0.72f, 0.80f) * s);
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_PecSeamGlowR", rig.ChestCore,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3( 0.118f * s, -0.022f * s, 0.124f * s), Quaternion.Euler(0,  14f, -4f), new Vector3(1.15f, 0.72f, 0.80f) * s);
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_AbdomenSeamGlowL", rig.Spine,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3(-0.080f * s, 0.060f * s, 0.112f * s), Quaternion.Euler(0, -18f, 82f), new Vector3(1.25f, 0.65f, 0.75f) * s);
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_AbdomenSeamGlowR", rig.Spine,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3( 0.080f * s, 0.060f * s, 0.112f * s), Quaternion.Euler(0,  18f, -82f), new Vector3(1.25f, 0.65f, 0.75f) * s);

                // Original Steelbond glowing cyan "K-04" geometric anvil-chevron chest crest prominent in the upper sternum notch!
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_ChestCrestK04", rig.ChestCore,
                    MechaMeshId.ArmorDecalBadge, matDecal,
                    new Vector3(0f, 0.072f * s, 0.172f * s), Quaternion.Euler(7f, 0f, 0f), new Vector3(0.76f, 0.72f, 0.50f) * s);
            }
            else
            {
                // Iconic subtle emerald flank vents + lower pectoral chassis seam slits along ObsidianRex's V-taper torso!
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_ObliqueVentL", rig.ChestCore,
                    MechaMeshId.ArmorOrHazardTrimBar, matCore, new Vector3(-0.145f * s, -0.145f * s, 0.105f * s),
                    Quaternion.Euler(0, -34f, 24f), new Vector3(0.42f, 0.45f, 0.22f) * s);
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_ObliqueVentR", rig.ChestCore,
                    MechaMeshId.ArmorOrHazardTrimBar, matCore, new Vector3( 0.145f * s, -0.145f * s, 0.105f * s),
                    Quaternion.Euler(0,  34f, -24f), new Vector3(0.42f, 0.45f, 0.22f) * s);
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_PecEmeraldSeamL", rig.ChestCore,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3(-0.138f * s, -0.028f * s, 0.166f * s), Quaternion.Euler(0, -18f, 10f), new Vector3(1.18f, 0.70f, 0.80f) * s);
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_PecEmeraldSeamR", rig.ChestCore,
                    MechaMeshId.FuncSubframeGlowBar, matCore,
                    new Vector3( 0.138f * s, -0.028f * s, 0.166f * s), Quaternion.Euler(0,  18f, -10f), new Vector3(1.18f, 0.70f, 0.80f) * s);
            }

            Renderer exhaustRend = AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_DorsalExhaustStacks", rig.ChestCore,
                MechaMeshId.FuncExhaustStack, matDarkAlloy, new Vector3(0, 0.10f * s, -0.04f), Quaternion.identity, Vector3.one * s);
            driver.MicroIdleVents.Add(exhaustRend.transform);

            // --- LAYER 3: SLIM DETACHABLE TORSO & ABDOMINAL ARMOR PLATES ---
            if (m.IsShogun)
            {
                Transform abV = CreateArmorPlateRoot("Armor_Torso_AbdomenV", rig.Spine, new Vector3(0, 0.08f * s, 0), Quaternion.identity);
                AddChildMesh("Mesh", abV, MechaMeshId.ArmorSpAbdomenV, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, abV, detachTier: 1, "Armor_Torso_AbdomenV");

                Transform chestL = CreateArmorPlateRoot("Armor_Torso_ChestLeft", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", chestL, MechaMeshId.ArmorSpChestLeft, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddChildMesh("DecalCalligraphyChest", chestL, MechaMeshId.ArmorDecalBadge, matDecal, new Vector3(-0.140f * s, 0.095f * s, 0.168f * s), Quaternion.Euler(9f, -16f, 10f), new Vector3(0.62f, 0.60f, 0.45f) * s);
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
            else
            {
                Transform abdomenPlate = CreateArmorPlateRoot("Armor_Torso_AbdomenSlats", rig.Spine, new Vector3(0, 0.08f * s, 0), Quaternion.identity);
                AddChildMesh("Slats", abdomenPlate, MechaMeshId.FuncAbdomenSlats, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, abdomenPlate, detachTier: 1, "Armor_Torso_AbdomenSlats");

                if (!m.IsObsidian)
                {
                    Transform chestL = CreateArmorPlateRoot("Armor_Torso_ChestLeft", rig.ChestCore, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", chestL, MechaMeshId.ArmorIcChestLeft, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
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
                    Transform sternumV = CreateArmorPlateRoot("Armor_Torso_SternumV", rig.ChestCore, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", sternumV, MechaMeshId.ArmorOrSternumV, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    AddChildMesh("DecalIXSternum", sternumV, MechaMeshId.ArmorDecalBadge, matDecal, new Vector3(0, -0.125f * s, 0.200f * s), Quaternion.Euler(-10f, 0, 0), new Vector3(0.76f, 0.72f, 0.50f) * s);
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
        }

        private static void BuildHeadAssembly(
            RobotRigRefs rig,
            RobotMechanicalDetailDriver driver,
            RobotMetrics m,
            Material matEndo, Material matDarkAlloy, Material matChrome, Material matCopper, Material matHose,
            Material matPrimary, Material matSecondary, Material matFaceMesh, Material matVisor)
        {
            float s = m.IsShogun ? 1.00f : (m.IsObsidian ? 1.04f : 0.96f);

            AddPartMesh(rig, BodyPartId.Head, LayerKind.Endo, "Endo_NeckColumn", rig.Neck, MechaMeshId.EndoVertebra, matDarkAlloy,
                new Vector3(0, 0.045f, 0), Quaternion.identity, Vector3.one * (0.82f * s));
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Endo, "Endo_NeckCoil", rig.Neck, MechaMeshId.EndoCopperCoil, matCopper,
                new Vector3(0, 0.025f, 0), Quaternion.Euler(0, 0, 90f), new Vector3(0.70f, 0.64f, 0.64f) * s);
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Endo, "Endo_NeckDataHose", rig.Neck, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(0, 0.035f, -0.015f), Quaternion.identity, Vector3.one * (0.78f * s));

            AddTelescopingPiston(rig, driver, BodyPartId.Head, "NeckPistonL",
                rig.ChestCore, new Vector3(-0.072f * s, 0.20f * s, -0.032f),
                rig.Head, new Vector3(-0.058f * s, -0.045f, -0.042f),
                matDarkAlloy, matChrome, 0.45f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.Head, "NeckPistonR",
                rig.ChestCore, new Vector3( 0.072f * s, 0.20f * s, -0.032f),
                rig.Head, new Vector3( 0.058f * s, -0.045f, -0.042f),
                matDarkAlloy, matChrome, 0.45f * s);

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
                    m.IsObsidian ? matDarkAlloy : matFaceMesh, Vector3.zero, Quaternion.identity, Vector3.one * s);

                if (!m.IsObsidian)
                {
                    // Image-2 dark oiled-steel ribbed skullcap dome sitting right above the weathered bronze forehead brow band!
                    AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_RibbedCrown", rig.Head, MechaMeshId.FuncRibbedCrown, matDarkAlloy,
                        Vector3.zero, Quaternion.identity, Vector3.one * s);
                    AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_EarLedRings", rig.Head, MechaMeshId.FuncHeadAntennas, matVisor,
                        Vector3.zero, Quaternion.identity, Vector3.one * s);
                }

                Renderer visorRend = AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_OpticalVisor", rig.Head,
                    m.IsObsidian ? MechaMeshId.FuncVisorObsidian : MechaMeshId.FuncVisorIronclad,
                    matVisor, Vector3.zero, Quaternion.identity, Vector3.one * s);
                driver.VisorRenderer = visorRend;
            }

            var visorLightObj = new GameObject("Func_VisorPointLight");
            visorLightObj.transform.SetParent(rig.Head, false);
            visorLightObj.transform.localPosition = new Vector3(0, 0.034f, 0.16f);
            var visorLight = visorLightObj.AddComponent<Light>();
            visorLight.type = LightType.Point;
            visorLight.color = m.IsShogun ? new Color(1.0f, 0.74f, 0.16f) : m.IsObsidian ? new Color(1.0f, 0.14f, 0.18f) : new Color(0.10f, 0.85f, 1.0f);
            visorLight.intensity = driver.BaseVisorLightIntensity;
            visorLight.range = 0.42f;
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
                Transform brow = CreateArmorPlateRoot("Armor_Head_BrowPlate", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", brow, MechaMeshId.ArmorIcHeadBrow, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Head, brow, detachTier: 1, "Armor_Head_BrowPlate");

                Transform jaw = CreateArmorPlateRoot("Armor_Head_JawGuard", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", jaw, MechaMeshId.ArmorIcHeadJaw, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Head, jaw, detachTier: 2, "Armor_Head_JawGuard");
            }
            else
            {
                Transform dome = CreateArmorPlateRoot("Armor_Head_CrimsonCrest", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", dome, MechaMeshId.ArmorOrCrimsonCrest, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Head, dome, detachTier: 1, "Armor_Head_CrimsonCrest");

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
            Material matPrimary, Material matSecondary, Material matDecal, Material matCore, Material matSeamAccent)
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

            // --- LAYER 2: FUNCTIONAL 2-TONE IMAGE-2 BOXING GLOVE & INNER ARM CHASSIS SEAM GLOWS ---
            if (m.IsObsidian)
            {
                AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_ShoulderDamper", shoulder, MechaMeshId.FuncShoulderRamBar, matSecondary,
                    new Vector3(side * 0.025f, 0.01f, 0), Quaternion.identity, new Vector3(side * s, s, s));
            }

            // Recessed inner upper-arm/shoulder mechanical LED chassis slot (cyan on Ironclad, warm amber on ObsidianRex!)
            AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_ShoulderGlowSlot", upperArm,
                MechaMeshId.FuncSubframeGlowBar, matSeamAccent,
                new Vector3(-side * 0.020f * s, 0.068f * s, 0.064f * s), Quaternion.Euler(0, side * 18f, side * -68f), new Vector3(0.92f, 0.65f, 0.78f) * s);
            AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_BicepGlowSlot", upperArm,
                MechaMeshId.FuncSubframeGlowBar, matCore,
                new Vector3(-side * 0.026f * s, -0.058f * s, 0.058f * s), Quaternion.Euler(0, side * 22f, side * -74f), new Vector3(0.84f, 0.62f, 0.72f) * s);

            // Rounded padded boxing glove!
            // ShogunPulse: Glossy metallic indigo glove + gleaming championship gold outer knuckle armor!
            // Ironclad (Image 2): Deep oiled dark-gunmetal base glove + weathered burnished bronze-brass layered knuckle/dorsal armor plates!
            // Obsidian: Glossy jet-black boxing glove + subtle recessed emerald seam accent!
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
                AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_GloveEmeraldSeam", fist,
                    MechaMeshId.FuncGloveEmeraldSeam, matCore,
                    Vector3.zero, Quaternion.identity, new Vector3(isLeft ? -1.11f : 1.11f, 1.11f, 1.11f));
            }

            // --- LAYER 3: COMPACT LAYERED PAULDRONS & ARM SLEEVES ---
            if (m.IsShogun)
            {
                Transform wingP = CreateArmorPlateRoot($"Armor_{prefix}_WingPauldron", shoulder, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", wingP, MechaMeshId.ArmorSpWingPauldron, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("DecalCalligraphyPauldron", wingP, MechaMeshId.ArmorDecalBadge, matDecal, new Vector3(side * 0.140f * s, 0.025f * s, 0.025f * s), Quaternion.Euler(0, isLeft ? -90f : 90f, side * 18f), new Vector3(0.58f, 0.56f, 0.40f) * s);
                rig.RegisterArmorPlate(part, wingP, detachTier: 2, $"Armor_{prefix}_WingPauldron");

                Transform bicep = CreateArmorPlateRoot($"Armor_{prefix}_Bicep", upperArm, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", bicep, MechaMeshId.ArmorSpBicep, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                rig.RegisterArmorPlate(part, bicep, detachTier: 1, $"Armor_{prefix}_Bicep");

                Transform forearmPlate = CreateArmorPlateRoot($"Armor_{prefix}_Forearm", forearm, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", forearmPlate, MechaMeshId.ArmorSpForearm, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                rig.RegisterArmorPlate(part, forearmPlate, detachTier: 1, $"Armor_{prefix}_Forearm");
            }
            else if (!m.IsObsidian)
            {
                if (isLeft)
                {
                    Transform shield = CreateArmorPlateRoot("Armor_LeftArm_ShieldPauldron", shoulder, Vector3.zero, Quaternion.identity);
                    AddChildMesh("ShieldMain", shield, MechaMeshId.ArmorIcShieldPauldron, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    AddChildMesh("Decal04Shield", shield, MechaMeshId.ArmorDecalBadge, matDecal, new Vector3(-0.118f * s, -0.020f, 0.00f), Quaternion.Euler(0, -90f, 6f), new Vector3(0.72f, 0.68f, 0.50f) * s);
                    rig.RegisterArmorPlate(part, shield, detachTier: 2, "Armor_LeftArm_ShieldPauldron");

                    Transform bicep = CreateArmorPlateRoot("Armor_LeftArm_BicepGuard", upperArm, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", bicep, MechaMeshId.ArmorIcBicepGuard, matPrimary, Vector3.zero, Quaternion.Euler(0, -90f, 0), Vector3.one * s);
                    rig.RegisterArmorPlate(part, bicep, detachTier: 1, "Armor_LeftArm_BicepGuard");

                    Transform cuff = CreateArmorPlateRoot("Armor_LeftArm_ForearmCuff", forearm, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", cuff, MechaMeshId.ArmorIcForearmCuff, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    rig.RegisterArmorPlate(part, cuff, detachTier: 1, "Armor_LeftArm_ForearmCuff");
                }
                else
                {
                    Transform rPauldron = CreateArmorPlateRoot("Armor_RightArm_Pauldron", shoulder, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", rPauldron, MechaMeshId.ArmorIcRightPauldron, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    rig.RegisterArmorPlate(part, rPauldron, detachTier: 2, "Armor_RightArm_Pauldron");

                    Transform rBicep = CreateArmorPlateRoot("Armor_RightArm_BicepGuard", upperArm, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", rBicep, MechaMeshId.ArmorIcBicepGuard, matPrimary, Vector3.zero, Quaternion.Euler(0, 90f, 0), Vector3.one * s);
                    rig.RegisterArmorPlate(part, rBicep, detachTier: 1, "Armor_RightArm_BicepGuard");

                    Transform elbowCap = CreateArmorPlateRoot("Armor_RightArm_ElbowCap", elbow, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", elbowCap, MechaMeshId.ArmorIcElbowCap, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    rig.RegisterArmorPlate(part, elbowCap, detachTier: 1, "Armor_RightArm_ElbowCap");

                    Transform cuff = CreateArmorPlateRoot("Armor_RightArm_ForearmCuff", forearm, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", cuff, MechaMeshId.ArmorIcForearmCuff, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    rig.RegisterArmorPlate(part, cuff, detachTier: 1, "Armor_RightArm_ForearmCuff");
                }
            }
            else
            {
                Transform ramPauldron = CreateArmorPlateRoot($"Armor_{prefix}_RamPauldron", shoulder, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", ramPauldron, MechaMeshId.ArmorOrRamPauldron, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                AddChildMesh("DecalIXPauldron", ramPauldron, MechaMeshId.ArmorDecalBadge, matDecal, new Vector3(side * 0.145f * s, -0.025f, 0), Quaternion.Euler(0, isLeft ? -90f : 90f, side * 8f), new Vector3(0.75f, 0.70f, 0.45f) * s);
                rig.RegisterArmorPlate(part, ramPauldron, detachTier: 2, $"Armor_{prefix}_RamPauldron");

                Transform bicep = CreateArmorPlateRoot($"Armor_{prefix}_BicepShell", upperArm, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", bicep, MechaMeshId.ArmorOrBicepShell, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(part, bicep, detachTier: 1, $"Armor_{prefix}_BicepShell");

                Transform crusher = CreateArmorPlateRoot($"Armor_{prefix}_CrusherGauntlet", forearm, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", crusher, MechaMeshId.ArmorOrCrusherGauntlet, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(part, crusher, detachTier: 1, $"Armor_{prefix}_CrusherGauntlet");
            }
        }

        private static void BuildLegAssembly(
            RobotRigRefs rig,
            RobotMechanicalDetailDriver driver,
            RobotMetrics m,
            bool isLeft,
            Material matEndo, Material matDarkAlloy, Material matChrome, Material matCopper, Material matHose,
            Material matPrimary, Material matSecondary, Material matCore)
        {
            string suffix = isLeft ? "L" : "R";
            float side = isLeft ? -1f : 1f;
            float s = m.BodyScale;

            Transform hip = isLeft ? rig.LeftHip : rig.RightHip;
            Transform thigh = isLeft ? rig.LeftThigh : rig.RightThigh;
            Transform knee = isLeft ? rig.LeftKnee : rig.RightKnee;
            Transform shin = isLeft ? rig.LeftShin : rig.RightShin;
            Transform foot = isLeft ? rig.LeftFoot : rig.RightFoot;

            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_HipServo_{suffix}", hip, MechaMeshId.EndoServoDrum, matDarkAlloy,
                Vector3.zero, Quaternion.identity, Vector3.one * (0.96f * s));
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_HipCoil_{suffix}", hip, MechaMeshId.EndoCopperCoil, matCopper,
                Vector3.zero, Quaternion.identity, Vector3.one * (0.96f * s));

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

            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_KneeShield_{suffix}", knee,
                m.IsShogun ? MechaMeshId.FuncSpKneeGuard : (m.IsObsidian ? MechaMeshId.FuncFloatingKneeShieldOr : MechaMeshId.FuncFloatingKneeShieldIc),
                m.IsShogun ? matSecondary : matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);

            // Recessed mid-thigh & suprapatellar knee sub-frame LED seam strips (cyan Ironclad / emerald Obsidian / golden-amber Shogun!)
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_ThighSeamGlow_{suffix}", thigh,
                MechaMeshId.FuncSubframeGlowBar, matCore,
                new Vector3(0, 0.022f * s, (m.IsObsidian ? 0.088f : 0.074f) * s), Quaternion.identity, new Vector3(0.88f, 0.76f, 0.85f) * s);
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_KneeSeamGlow_{suffix}", knee,
                MechaMeshId.FuncSubframeGlowBar, matCore,
                new Vector3(0, (m.IsObsidian ? 0.072f : 0.062f) * s, (m.IsObsidian ? 0.068f : 0.056f) * s), Quaternion.Euler(-10f, 0, 0), new Vector3(0.76f, 0.65f, 0.78f) * s);

            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_CombatBoot_{suffix}", foot,
                m.IsShogun ? MechaMeshId.FuncSpCyberBoot : MechaMeshId.FuncCombatBoot,
                m.IsObsidian || m.IsShogun ? matPrimary : matDarkAlloy, Vector3.zero, Quaternion.identity, Vector3.one * s);
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_BootSoleTread_{suffix}", foot, MechaMeshId.ArmorOrHazardTrimBar,
                matHose, new Vector3(0, -0.062f * s, 0.03f * s), Quaternion.identity, new Vector3(0.92f * s, 0.42f * s, 8.8f * s));

            if (m.IsShogun)
            {
                Transform thighPlate = CreateArmorPlateRoot($"Armor_Legs_Thigh{suffix}", thigh, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", thighPlate, MechaMeshId.ArmorSpThigh, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                rig.RegisterArmorPlate(BodyPartId.Legs, thighPlate, detachTier: 1, $"Armor_Legs_Thigh{suffix}");

                Transform shinCalf = CreateArmorPlateRoot($"Armor_Legs_Shin{suffix}", shin, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", shinCalf, MechaMeshId.ArmorSpShinCalf, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                rig.RegisterArmorPlate(BodyPartId.Legs, shinCalf, detachTier: 2, $"Armor_Legs_Shin{suffix}");
            }
            else if (!m.IsObsidian)
            {
                // Inner child mesh carries side*s so outer U-shaped hydraulic stirrups sit on outer L/R flanks while PlateTransform keeps scale +1!
                Transform thighPlate = CreateArmorPlateRoot($"Armor_Legs_Thigh{suffix}", thigh, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", thighPlate, MechaMeshId.ArmorIcThighPlate, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                rig.RegisterArmorPlate(BodyPartId.Legs, thighPlate, detachTier: 1, $"Armor_Legs_Thigh{suffix}");

                Transform shinGreave = CreateArmorPlateRoot($"Armor_Legs_Shin{suffix}", shin, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", shinGreave, MechaMeshId.ArmorIcShinGreave, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                rig.RegisterArmorPlate(BodyPartId.Legs, shinGreave, detachTier: 2, $"Armor_Legs_Shin{suffix}");
            }
            else
            {
                Transform thighPlate = CreateArmorPlateRoot($"Armor_Legs_ThighPlate{suffix}", thigh, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", thighPlate, MechaMeshId.ArmorOrThighPlate, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                rig.RegisterArmorPlate(BodyPartId.Legs, thighPlate, detachTier: 1, $"Armor_Legs_ThighPlate{suffix}");

                Transform greave = CreateArmorPlateRoot($"Armor_Legs_HeavyGreave{suffix}", shin, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", greave, MechaMeshId.ArmorOrHeavyGreave, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side * s, s, s));
                rig.RegisterArmorPlate(BodyPartId.Legs, greave, detachTier: 2, $"Armor_Legs_HeavyGreave{suffix}");
            }
        }

        private static void BuildHitboxesStrikeVolumesAndSelfCollision(RobotRigRefs rig, RobotMetrics m)
        {
            float s = m.BodyScale;
            float headS = m.IsObsidian ? 1.04f : 0.96f;

            // ==================== 1. TIGHT PER-LIMB HITBOX COLLIDERS (Layer RobotHitbox = 8, within ~1 cm of mesh!) ====================
            // Head & Neck
            AddCapsuleHitbox(rig, rig.Head, BodyPartId.Head, new Vector3(0, 0.030f * headS, 0), 0.115f * headS, 0.275f * headS, direction: 1, 1.15f);

            // Slim Chest (horizontal capsule hugging ribcage/pecs) + Narrow Abdomen (vertical capsule)
            float chestRad = m.IsObsidian ? 0.175f * s : 0.148f * s;
            float chestSpan = m.IsObsidian ? 0.56f * s : 0.46f * s;
            AddCapsuleHitbox(rig, rig.ChestCore, BodyPartId.TorsoCore, new Vector3(0, 0.025f * s, 0.015f), chestRad, chestSpan, direction: 0, 1.0f);
            AddCapsuleHitbox(rig, rig.Spine, BodyPartId.TorsoCore, new Vector3(0, 0.08f * s, 0.005f), (m.IsObsidian ? 0.142f : 0.128f) * s, 0.30f * s, direction: 1, 1.0f);

            // Arms (UpperArm + Forearm guard surface + Glove guard surface!)
            float upperLen = Vector3.Distance(rig.LeftShoulder.position, rig.LeftElbow.position);
            float foreLen = Vector3.Distance(rig.LeftElbow.position, rig.LeftFist.position);
            float upperRad = (m.IsObsidian ? 0.102f : 0.084f) * s;
            float foreRad = (m.IsObsidian ? 0.108f : 0.084f) * s;

            AddCapsuleHitbox(rig, rig.LeftUpperArm, BodyPartId.LeftArm, Vector3.zero, upperRad, upperLen * 0.95f, direction: 1, 0.90f, isGuardSurface: false);
            AddCapsuleHitbox(rig, rig.LeftForearm, BodyPartId.LeftArm, Vector3.zero, foreRad, foreLen * 0.95f, direction: 1, 0.85f, isGuardSurface: true);
            AddSphereHitbox(rig, rig.LeftFist, BodyPartId.LeftArm, m.GloveCenterLocal, m.GloveRadius, 0.65f, isGuardSurface: true);

            AddCapsuleHitbox(rig, rig.RightUpperArm, BodyPartId.RightArm, Vector3.zero, upperRad, upperLen * 0.95f, direction: 1, 0.90f, isGuardSurface: false);
            AddCapsuleHitbox(rig, rig.RightForearm, BodyPartId.RightArm, Vector3.zero, foreRad, foreLen * 0.95f, direction: 1, 0.85f, isGuardSurface: true);
            AddSphereHitbox(rig, rig.RightFist, BodyPartId.RightArm, m.GloveCenterLocal, m.GloveRadius, 0.65f, isGuardSurface: true);

            // Legs (Pelvis + Tight Thigh & Shin capsules)
            float thighLen = Vector3.Distance(rig.LeftHip.position, rig.LeftKnee.position);
            float shinLen = Vector3.Distance(rig.LeftKnee.position, rig.LeftFoot.position);
            float thighRad = (m.IsObsidian ? 0.118f : 0.100f) * s;
            float shinRad = (m.IsObsidian ? 0.108f : 0.090f) * s;

            AddCapsuleHitbox(rig, rig.Pelvis, BodyPartId.Legs, Vector3.zero, 0.132f * s, 0.34f * s, direction: 0, 0.95f);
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

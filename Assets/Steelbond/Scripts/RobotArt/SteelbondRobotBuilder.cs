using System.Collections.Generic;
using Steelbond.Core;
using UnityEngine;

namespace Steelbond.RobotArt
{
    /// <summary>
    /// Constructs ultra-detailed 3-layer procedural Real-Steel combat robots:
    /// - IroncladMkIV ("Ren Thep"): Athletic Atom-inspired underdog boxer (2.26m, perforated steel face mesh,
    ///   horizontal weathered silver-titanium chest slabs, burnished bronze boxing gauntlets, recessed internal cyan turbine).
    /// - ObsidianRex ("Hac Vuong"): Monolithic Zeus-inspired jet-black champion (2.54m, sleek domed stealth helmet
    ///   tucked in high layered collar traps, sweeping curved obsidian shoulder domes, massive 6-piston rotary pile-driver forearms,
    ///   and glare-free recessed emerald-green chest vents).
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
                // Monolithic Zeus-inspired 2.54m heavyweight juggernaut proportions
                return new RobotMetrics
                {
                    IsObsidian = true,
                    DisplayName = "OBSIDIAN REX",
                    Pelvis = new Vector3(0.00f, 1.18f, 0.00f),
                    Spine = new Vector3(0.00f, 1.38f, -0.02f),
                    ChestCore = new Vector3(0.00f, 1.76f, 0.03f),
                    ReactorTurbine = new Vector3(0.00f, 1.74f, 0.160f),
                    Neck = new Vector3(0.00f, 2.08f, 0.03f),
                    Head = new Vector3(0.00f, 2.24f, 0.05f),
                    CockpitCam = new Vector3(0.00f, 2.27f, 0.21f),
                    Shoulder = new Vector3(0.48f, 1.94f, 0.00f),
                    UpperArm = new Vector3(0.54f, 1.74f, 0.02f),
                    Elbow = new Vector3(0.56f, 1.49f, 0.05f),
                    Forearm = new Vector3(0.55f, 1.29f, 0.16f),
                    Fist = new Vector3(0.53f, 1.16f, 0.32f),
                    Hip = new Vector3(0.25f, 1.14f, 0.00f),
                    Thigh = new Vector3(0.27f, 0.89f, 0.02f),
                    Knee = new Vector3(0.28f, 0.59f, 0.05f),
                    Shin = new Vector3(0.28f, 0.31f, -0.02f),
                    Foot = new Vector3(0.29f, 0.09f, 0.07f),
                    BodyScale = 1.12f
                };
            }

            // Athletic Atom-inspired 2.26m human-proportioned scrapyard boxer
            return new RobotMetrics
            {
                IsObsidian = false,
                DisplayName = "IRONCLAD MK-IV",
                Pelvis = new Vector3(0.00f, 1.08f, 0.00f),
                Spine = new Vector3(0.00f, 1.26f, -0.02f),
                ChestCore = new Vector3(0.00f, 1.60f, 0.02f),
                ReactorTurbine = new Vector3(0.00f, 1.59f, 0.132f),
                Neck = new Vector3(0.00f, 1.89f, 0.02f),
                Head = new Vector3(0.00f, 2.04f, 0.04f),
                CockpitCam = new Vector3(0.00f, 2.07f, 0.18f),
                Shoulder = new Vector3(0.38f, 1.77f, 0.00f),
                UpperArm = new Vector3(0.42f, 1.60f, 0.02f),
                Elbow = new Vector3(0.44f, 1.37f, 0.04f),
                Forearm = new Vector3(0.43f, 1.20f, 0.14f),
                Fist = new Vector3(0.41f, 1.09f, 0.27f),
                Hip = new Vector3(0.21f, 1.04f, 0.00f),
                Thigh = new Vector3(0.22f, 0.81f, 0.02f),
                Knee = new Vector3(0.23f, 0.54f, 0.04f),
                Shin = new Vector3(0.23f, 0.29f, -0.02f),
                Foot = new Vector3(0.24f, 0.08f, 0.06f),
                BodyScale = 0.98f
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

            // Resolve Wave 3 Real-Steel PBR materials
            Material matEndoBone = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianEndoDarkSteel : RobotMaterialId.EndoTitanium);
            Material matDarkAlloy = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.DarkMachinedAlloy);
            Material matChrome = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.EndoHydraulicChrome);
            Material matCopper = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.EndoCopperCoil);
            Material matHose = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.EndoBraidedCable);

            Material matPrimary = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianArmorCarbon : RobotMaterialId.IroncladArmorGunmetal);
            Material matSecondary = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianArmorGraphite : RobotMaterialId.IroncladArmorCobalt);
            Material matAccent = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianGoldAnodized : RobotMaterialId.IroncladHazardYellow);
            Material matDecal = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianDecalIX : RobotMaterialId.IroncladDecal04);
            Material matFaceMesh = RobotMaterialLibrary.GetOrCreateMaterial(RobotMaterialId.IroncladFaceMesh);
            Material matCore = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianCoreAmber : RobotMaterialId.IroncladVisorCoreCyan);
            Material matVisor = RobotMaterialLibrary.GetOrCreateMaterial(m.IsObsidian ? RobotMaterialId.ObsidianOpticCrimson : RobotMaterialId.IroncladVisorCoreCyan);

            // Calibrated subtle realistic mechanical lights (ZERO blinding whiteout!)
            var driver = rig.GetComponent<RobotMechanicalDetailDriver>();
            if (driver == null) driver = rig.gameObject.AddComponent<RobotMechanicalDetailDriver>();
            driver.Rig = rig;
            driver.PistonLinks.Clear();
            driver.MicroIdleVents.Clear();
            driver.CoolCoreLightColor = m.IsObsidian ? new Color(0.10f, 0.88f, 0.50f) : new Color(0.10f, 0.85f, 1.0f);
            driver.OverheatCoreLightColor = new Color(1.0f, 0.30f, 0.08f);
            driver.BaseCoreLightIntensity = m.IsObsidian ? 0.42f : 0.38f;
            driver.BaseVisorLightIntensity = m.IsObsidian ? 0.18f : 0.15f;

            // ==================== BUILD 29-JOINT HIERARCHY (UNIFORM SCALE = 1 ON ALL JOINTS!) ====================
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
            BuildTorsoAndPelvis(rig, driver, m, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matAccent, matDecal, matCore);
            BuildHeadAssembly(rig, driver, m, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matFaceMesh, matVisor);
            BuildArmAssembly(rig, driver, m, isLeft: true, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matAccent, matDecal);
            BuildArmAssembly(rig, driver, m, isLeft: false, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matAccent, matDecal);
            BuildLegAssembly(rig, driver, m, isLeft: true, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matAccent);
            BuildLegAssembly(rig, driver, m, isLeft: false, matEndoBone, matDarkAlloy, matChrome, matCopper, matHose, matPrimary, matSecondary, matAccent);

            BuildHitboxesAndVfxAnchors(rig, m);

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
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, "Endo_PelvisTruss", rig.Pelvis, MechaMeshId.EndoPelvisTruss, matEndo, Vector3.zero, Quaternion.identity, Vector3.one * s);

            int vertCount = m.IsObsidian ? 6 : 5;
            for (int i = 0; i < vertCount; i++)
            {
                float t = (float)i / (vertCount - 1);
                float y = Mathf.Lerp(-0.08f, 0.34f * s, t);
                float z = Mathf.Lerp(-0.01f, -0.05f * s, t);
                float vScale = Mathf.Lerp(1.04f, 0.88f, t) * s;
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, $"Endo_SpineVertebra_{i + 1}", rig.Spine, MechaMeshId.EndoVertebra, matEndo,
                    new Vector3(0, y, z), Quaternion.Euler(t * 6f, 0, 0), Vector3.one * vScale);
            }

            for (int r = 0; r < 4; r++)
            {
                float t = r / 3f;
                float ry = Mathf.Lerp(-0.14f, 0.13f, t) * s;
                float rx = Mathf.Lerp(0.84f, 1.08f, Mathf.Sin(t * Mathf.PI * 0.75f + 0.3f)) * s;
                AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, $"Endo_RibCage_Pair{r + 1}", rig.ChestCore, MechaMeshId.EndoRibArch, matEndo,
                    new Vector3(0, ry, 0.00f), Quaternion.identity, new Vector3(rx, s, s));
            }

            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ClavicleYoke", rig.ChestCore, MechaMeshId.EndoClavicleYoke, matDarkAlloy,
                new Vector3(0, 0.20f * s, -0.01f), Quaternion.identity, new Vector3(m.IsObsidian ? 1.14f : 0.94f, s, s));
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ThoracicCoilL", rig.ChestCore, MechaMeshId.EndoCopperCoil, matCopper,
                new Vector3(-0.21f * s, 0.14f * s, 0.02f), Quaternion.Euler(0, 0, 90f), new Vector3(0.68f, 0.82f, 0.82f) * s);
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ThoracicCoilR", rig.ChestCore, MechaMeshId.EndoCopperCoil, matCopper,
                new Vector3( 0.21f * s, 0.14f * s, 0.02f), Quaternion.Euler(0, 0, 90f), new Vector3(0.68f, 0.82f, 0.82f) * s);

            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_WaistHoseL", rig.Spine, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(-0.16f * s, 0.08f * s, -0.02f), Quaternion.Euler(0, -65f, 0), Vector3.one * (1.20f * s));
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_WaistHoseR", rig.Spine, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3( 0.16f * s, 0.08f * s, -0.02f), Quaternion.Euler(0,  65f, 0), Vector3.one * (1.20f * s));

            // Dual telescoping lumbar shock pistons (dark machined cylinders + realistic chrome rods — zero bright yellow!)
            Material waistCylMat = m.IsObsidian ? matSecondary : matEndo;
            AddTelescopingPiston(rig, driver, BodyPartId.TorsoCore, "LumbarPistonL",
                rig.Pelvis, new Vector3(-0.18f * s, 0.05f, 0.04f),
                rig.ChestCore, new Vector3(-0.19f * s, -0.17f * s, 0.05f),
                waistCylMat, matChrome, 0.90f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.TorsoCore, "LumbarPistonR",
                rig.Pelvis, new Vector3( 0.18f * s, 0.05f, 0.04f),
                rig.ChestCore, new Vector3( 0.19f * s, -0.17f * s, 0.05f),
                waistCylMat, matChrome, 0.90f * s);

            // --- COMPACT RECESSED INTERNAL TURBINE CORE (STRICTLY INSIDE RIBCAGE — GLARE-FREE EVEN IN X-RAY MODE!) ---
            Renderer coreOrbRend = AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ReactorCoreOrb", rig.ChestCore,
                MechaMeshId.EndoReactorOrb, matCore, new Vector3(0, -0.01f, 0.068f * s), Quaternion.identity, Vector3.one * s);
            driver.ReactorCoreRenderer = coreOrbRend;

            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Endo, "Endo_ReactorTurbineRotor", rig.ReactorTurbine,
                m.IsObsidian ? MechaMeshId.EndoReactorTurbine8 : MechaMeshId.EndoReactorTurbine6,
                matDarkAlloy, Vector3.zero, Quaternion.identity, Vector3.one * s);

            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_ReactorContainmentCage", rig.ChestCore,
                MechaMeshId.EndoReactorCage, matDarkAlloy, new Vector3(0, -0.01f, 0.105f * s), Quaternion.identity, Vector3.one * s);

            // Subtle, tight-range mechanical interior core glow (0.38..0.42 intensity, 0.85m range — NEVER blows out!)
            var lightObj = new GameObject("Func_CorePointLight");
            lightObj.transform.SetParent(rig.ChestCore, false);
            lightObj.transform.localPosition = new Vector3(0, -0.01f, 0.24f * s);
            var coreLight = lightObj.AddComponent<Light>();
            coreLight.type = LightType.Point;
            coreLight.color = driver.CoolCoreLightColor;
            coreLight.intensity = driver.BaseCoreLightIntensity;
            coreLight.range = 0.85f;
            coreLight.shadows = LightShadows.None;
            driver.CorePointLight = coreLight;
            rig.GetOrCreatePartGroup(BodyPartId.TorsoCore).PartEmissiveLight = coreLight;

            // Subtle recessed indicator vent slats in the inner sternum seam (Atom soft cyan slit / Zeus subtle emerald vents!)
            AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_SternumVentGlow", rig.ChestCore,
                MechaMeshId.ArmorOrHazardTrimBar, matCore,
                new Vector3(0, m.IsObsidian ? 0.02f : -0.01f, m.IsObsidian ? 0.195f * s : 0.145f * s),
                Quaternion.identity, new Vector3(m.IsObsidian ? 0.42f : 0.18f, m.IsObsidian ? 0.72f : 1.15f, 0.25f) * s);

            Renderer exhaustRend = AddPartMesh(rig, BodyPartId.TorsoCore, LayerKind.Func, "Func_DorsalExhaustStacks", rig.ChestCore,
                MechaMeshId.FuncExhaustStack, matDarkAlloy, new Vector3(0, 0.11f * s, -0.05f), Quaternion.identity, Vector3.one * s);
            driver.MicroIdleVents.Add(exhaustRend.transform);

            // --- LAYER 3: DETACHABLE OUTER TORSO & ABDOMINAL ARMOR PLATES ---
            Transform abdomenPlate = CreateArmorPlateRoot("Armor_Torso_AbdomenSlats", rig.Spine, new Vector3(0, 0.08f * s, 0), Quaternion.identity);
            AddChildMesh("Slats", abdomenPlate, MechaMeshId.FuncAbdomenSlats, m.IsObsidian ? matPrimary : matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
            rig.RegisterArmorPlate(BodyPartId.TorsoCore, abdomenPlate, detachTier: 1, "Armor_Torso_AbdomenSlats");

            if (!m.IsObsidian)
            {
                // ATOM-INSPIRED: Layered horizontal weathered brushed silver-titanium chest blocks!
                Transform chestL = CreateArmorPlateRoot("Armor_Torso_ChestLeft", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", chestL, MechaMeshId.ArmorIcChestLeft, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                AddChildMesh("Decal04Chest", chestL, MechaMeshId.ArmorDecalBadge, matDecal, new Vector3(-0.175f * s, 0.068f * s, 0.236f * s), Quaternion.Euler(8f, -14f, 4f), new Vector3(0.62f, 0.62f, 0.55f) * s);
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
                // ZEUS-INSPIRED: Monolithic overlapping gloss-matte jet-black chest & high-collar trap guard!
                Transform sternumV = CreateArmorPlateRoot("Armor_Torso_SternumV", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", sternumV, MechaMeshId.ArmorOrSternumV, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one);
                AddChildMesh("DecalIXSternum", sternumV, MechaMeshId.ArmorDecalBadge, matDecal, new Vector3(0, -0.155f, 0.270f), Quaternion.Euler(-12f, 0, 0), new Vector3(0.70f, 0.66f, 0.55f));
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, sternumV, detachTier: 1, "Armor_Torso_SternumV");

                Transform pecL = CreateArmorPlateRoot("Armor_Torso_PecLeft", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", pecL, MechaMeshId.ArmorOrPecLeft, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, pecL, detachTier: 2, "Armor_Torso_PecLeft");

                Transform pecR = CreateArmorPlateRoot("Armor_Torso_PecRight", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", pecR, MechaMeshId.ArmorOrPecRight, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                rig.RegisterArmorPlate(BodyPartId.TorsoCore, pecR, detachTier: 2, "Armor_Torso_PecRight");

                Transform backCowl = CreateArmorPlateRoot("Armor_Torso_BackCowl", rig.ChestCore, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", backCowl, MechaMeshId.ArmorOrBackVentCowl, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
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
            float s = m.IsObsidian ? 1.06f : 0.98f;

            // --- LAYER 1: RIBBED MECHANICAL NECK ---
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Endo, "Endo_NeckColumn", rig.Neck, MechaMeshId.EndoVertebra, matDarkAlloy,
                new Vector3(0, 0.05f, 0), Quaternion.identity, Vector3.one * (0.84f * s));
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Endo, "Endo_NeckCoil", rig.Neck, MechaMeshId.EndoCopperCoil, matCopper,
                new Vector3(0, 0.03f, 0), Quaternion.Euler(0, 0, 90f), new Vector3(0.72f, 0.66f, 0.66f) * s);
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Endo, "Endo_NeckDataHose", rig.Neck, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(0, 0.04f, -0.02f), Quaternion.identity, Vector3.one * (0.82f * s));

            AddTelescopingPiston(rig, driver, BodyPartId.Head, "NeckPistonL",
                rig.ChestCore, new Vector3(-0.08f * s, 0.22f * s, -0.04f),
                rig.Head, new Vector3(-0.065f * s, -0.05f, -0.05f),
                matDarkAlloy, matChrome, 0.48f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.Head, "NeckPistonR",
                rig.ChestCore, new Vector3( 0.08f * s, 0.22f * s, -0.04f),
                rig.Head, new Vector3( 0.065f * s, -0.05f, -0.05f),
                matDarkAlloy, matChrome, 0.48f * s);

            // --- LAYER 2: FUNCTIONAL HEAD CRANIUM, PERFORATED FACE MESH & SUBTLE OPTICS ---
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_HeadSkull", rig.Head, MechaMeshId.FuncHeadSkull,
                m.IsObsidian ? matDarkAlloy : matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);

            // Ironclad: iconic Atom dark perforated steel mesh face grille! Obsidian: sleek dark stealth inner visor core!
            AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_FaceMeshPlate", rig.Head, MechaMeshId.FuncJawGrille,
                m.IsObsidian ? matDarkAlloy : matFaceMesh, Vector3.zero, Quaternion.identity, Vector3.one * s);

            if (!m.IsObsidian)
            {
                // Subtle cyan glowing circular ear hub accent rings (signature Atom head detail!)
                AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_EarLedRings", rig.Head, MechaMeshId.FuncHeadAntennas, matVisor,
                    Vector3.zero, Quaternion.identity, Vector3.one * s);
            }

            Renderer visorRend = AddPartMesh(rig, BodyPartId.Head, LayerKind.Func, "Func_OpticalVisor", rig.Head,
                m.IsObsidian ? MechaMeshId.FuncVisorObsidian : MechaMeshId.FuncVisorIronclad,
                matVisor, Vector3.zero, Quaternion.identity, Vector3.one * s);
            driver.VisorRenderer = visorRend;

            var visorLightObj = new GameObject("Func_VisorPointLight");
            visorLightObj.transform.SetParent(rig.Head, false);
            visorLightObj.transform.localPosition = new Vector3(0, 0.036f, 0.18f);
            var visorLight = visorLightObj.AddComponent<Light>();
            visorLight.type = LightType.Point;
            visorLight.color = m.IsObsidian ? new Color(1.0f, 0.14f, 0.18f) : new Color(0.10f, 0.85f, 1.0f);
            visorLight.intensity = driver.BaseVisorLightIntensity;
            visorLight.range = 0.45f;
            visorLight.shadows = LightShadows.None;
            driver.VisorPointLight = visorLight;
            rig.GetOrCreatePartGroup(BodyPartId.Head).PartEmissiveLight = visorLight;

            // --- LAYER 3: DETACHABLE HELMET SHELLS (UNOBSTRUCTED COCKPIT VIEW!) ---
            if (!m.IsObsidian)
            {
                // Atom-inspired smooth weathered bronze-steel dome & brow cap + rounded chin rim
                Transform brow = CreateArmorPlateRoot("Armor_Head_BrowPlate", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", brow, MechaMeshId.ArmorIcHeadBrow, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Head, brow, detachTier: 1, "Armor_Head_BrowPlate");

                Transform jaw = CreateArmorPlateRoot("Armor_Head_JawGuard", rig.Head, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", jaw, MechaMeshId.ArmorIcHeadJaw, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Head, jaw, detachTier: 2, "Armor_Head_JawGuard");
            }
            else
            {
                // Zeus-inspired streamlined jet-black predatory domed stealth helmet (ZERO 3-spike crown!)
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

            // --- LAYER 1: ENDOSKELETON SERVOS, TRUSS BONES, COPPER COILS & PISTONS ---
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ShoulderServo", shoulder, MechaMeshId.EndoServoDrum, matDarkAlloy,
                Vector3.zero, Quaternion.identity, Vector3.one * (1.06f * s));
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ShoulderCoil", shoulder, MechaMeshId.EndoCopperCoil, matCopper,
                Vector3.zero, Quaternion.identity, Vector3.one * (1.06f * s));

            Vector3 upperVec = elbow.position - shoulder.position;
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_UpperTruss", upperArm, MechaMeshId.EndoLimbTruss, matEndo,
                Vector3.zero, Quaternion.FromToRotation(Vector3.down, upperVec.normalized), new Vector3(1.08f * s, upperVec.magnitude * 0.92f, 1.08f * s));

            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ElbowServo", elbow, MechaMeshId.EndoServoDrum, matDarkAlloy,
                Vector3.zero, Quaternion.identity, Vector3.one * (0.94f * s));
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ElbowCoil", elbow, MechaMeshId.EndoCopperCoil, matCopper,
                Vector3.zero, Quaternion.identity, Vector3.one * (0.94f * s));
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ElbowHose", elbow, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(side * 0.048f * s, 0, -0.02f), Quaternion.Euler(0, side * 35f, 0), Vector3.one * s);

            Vector3 foreVec = fist.position - elbow.position;
            Quaternion foreAim = Quaternion.FromToRotation(Vector3.down, foreVec.normalized);
            AddPartMesh(rig, part, LayerKind.Endo, $"Endo_{prefix}_ForearmTruss", forearm, MechaMeshId.EndoLimbTruss, matEndo,
                Vector3.zero, foreAim, new Vector3(1.05f * s, foreVec.magnitude * 0.90f, 1.05f * s));

            Material ramCylMat = m.IsObsidian ? matSecondary : matDarkAlloy;
            AddTelescopingPiston(rig, driver, part, $"{prefix}_BicepPiston",
                shoulder, new Vector3(side * 0.075f * s, -0.04f, -0.045f),
                elbow, new Vector3(side * 0.065f * s, 0.04f, -0.045f),
                ramCylMat, matChrome, 0.82f * s);
            AddTelescopingPiston(rig, driver, part, $"{prefix}_ForearmPiston",
                elbow, new Vector3(side * 0.055f * s, -0.03f, 0.045f),
                forearm, new Vector3(side * 0.048f * s, -0.08f, 0.095f),
                ramCylMat, matChrome, 0.72f * s);

            // --- LAYER 2: FUNCTIONAL SHOULDER PISTONS & SCULPTED BOXING FIST ---
            if (m.IsObsidian)
            {
                // Internal black-chrome shoulder dampers tucked cleanly inside Zeus's domed pauldron (NO bright yellow top blocks!)
                AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_ShoulderDamper", shoulder, MechaMeshId.FuncShoulderRamBar, matSecondary,
                    new Vector3(side * 0.03f, 0.02f, 0), Quaternion.identity, new Vector3(side * s, s, s));
            }

            // Ironclad: Atom burnished bronze boxing fist! Obsidian: Zeus monolithic black-chrome heavyweight fist!
            AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_BoxingFist", fist,
                m.IsObsidian ? MechaMeshId.FuncBoxingFistObsidian : MechaMeshId.FuncBoxingFistIronclad,
                m.IsObsidian ? matSecondary : matSecondary,
                Vector3.zero, Quaternion.identity, new Vector3(isLeft ? -1f : 1f, 1f, 1f));

            AddPartMesh(rig, part, LayerKind.Func, $"Func_{prefix}_KnucklePlate", fist, MechaMeshId.ArmorOrHazardTrimBar,
                m.IsObsidian ? matDarkAlloy : matChrome,
                new Vector3(0, 0.03f * s, 0.118f * s), Quaternion.identity, new Vector3(0.84f * s, 0.64f * s, 0.52f * s));

            // --- LAYER 3: DETACHABLE OUTER ARM ARMOR PLATES ---
            if (!m.IsObsidian)
            {
                if (isLeft)
                {
                    // Atom-inspired sleek rounded weathered silver/bronze shoulder dome + crisp "04" badge
                    Transform shield = CreateArmorPlateRoot("Armor_LeftArm_ShieldPauldron", shoulder, Vector3.zero, Quaternion.identity);
                    AddChildMesh("ShieldMain", shield, MechaMeshId.ArmorIcShieldPauldron, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    AddChildMesh("Decal04Shield", shield, MechaMeshId.ArmorDecalBadge, matDecal, new Vector3(-0.168f * s, 0.005f, 0.00f), Quaternion.Euler(0, -90f, 8f), new Vector3(0.88f, 0.85f, 0.60f) * s);
                    rig.RegisterArmorPlate(part, shield, detachTier: 2, "Armor_LeftArm_ShieldPauldron");

                    // Muscular brushed bronze-steel boxing bicep & forearm gauntlet!
                    Transform bicep = CreateArmorPlateRoot("Armor_LeftArm_BicepGuard", upperArm, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", bicep, MechaMeshId.ArmorIcBicepGuard, matSecondary, Vector3.zero, Quaternion.Euler(0, -90f, 0), Vector3.one * s);
                    rig.RegisterArmorPlate(part, bicep, detachTier: 1, "Armor_LeftArm_BicepGuard");

                    Transform cuff = CreateArmorPlateRoot("Armor_LeftArm_ForearmCuff", forearm, Vector3.zero, foreAim);
                    AddChildMesh("Mesh", cuff, MechaMeshId.ArmorIcForearmCuff, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    rig.RegisterArmorPlate(part, cuff, detachTier: 1, "Armor_LeftArm_ForearmCuff");
                }
                else
                {
                    Transform rPauldron = CreateArmorPlateRoot("Armor_RightArm_Pauldron", shoulder, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", rPauldron, MechaMeshId.ArmorIcRightPauldron, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    rig.RegisterArmorPlate(part, rPauldron, detachTier: 2, "Armor_RightArm_Pauldron");

                    Transform elbowCap = CreateArmorPlateRoot("Armor_RightArm_ElbowCap", elbow, Vector3.zero, Quaternion.identity);
                    AddChildMesh("Mesh", elbowCap, MechaMeshId.ArmorIcElbowCap, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    rig.RegisterArmorPlate(part, elbowCap, detachTier: 1, "Armor_RightArm_ElbowCap");

                    Transform cuff = CreateArmorPlateRoot("Armor_RightArm_ForearmCuff", forearm, Vector3.zero, foreAim);
                    AddChildMesh("Mesh", cuff, MechaMeshId.ArmorIcForearmCuff, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                    rig.RegisterArmorPlate(part, cuff, detachTier: 1, "Armor_RightArm_ForearmCuff");
                }
            }
            else
            {
                // ZEUS-INSPIRED: Massive sweeping curved jet-black obsidian dome shoulder pauldron + hulking 6-piston rotary pile-driver forearm!
                Transform ramPauldron = CreateArmorPlateRoot($"Armor_{prefix}_RamPauldron", shoulder, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", ramPauldron, MechaMeshId.ArmorOrRamPauldron, matPrimary, Vector3.zero, Quaternion.identity, new Vector3(side, 1f, 1f));
                AddChildMesh("DecalIXPauldron", ramPauldron, MechaMeshId.ArmorDecalBadge, matDecal, new Vector3(side * 0.236f, -0.040f, 0), Quaternion.Euler(0, isLeft ? -90f : 90f, side * 10f), new Vector3(0.86f, 0.82f, 0.55f));
                rig.RegisterArmorPlate(part, ramPauldron, detachTier: 2, $"Armor_{prefix}_RamPauldron");

                Transform bicep = CreateArmorPlateRoot($"Armor_{prefix}_BicepShell", upperArm, Vector3.zero, Quaternion.identity);
                AddChildMesh("Mesh", bicep, MechaMeshId.ArmorOrBicepShell, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                rig.RegisterArmorPlate(part, bicep, detachTier: 1, $"Armor_{prefix}_BicepShell");

                Transform crusher = CreateArmorPlateRoot($"Armor_{prefix}_CrusherGauntlet", forearm, Vector3.zero, foreAim);
                AddChildMesh("Mesh", crusher, MechaMeshId.ArmorOrCrusherGauntlet, matSecondary, Vector3.zero, Quaternion.identity, Vector3.one);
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

            // --- LAYER 1: ENDOSKELETON SERVO JOINTS, TRUSS BONES, DUAL ACHILLES PISTONS & HOSES ---
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_HipServo_{suffix}", hip, MechaMeshId.EndoServoDrum, matDarkAlloy,
                Vector3.zero, Quaternion.identity, Vector3.one * (1.06f * s));
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_HipCoil_{suffix}", hip, MechaMeshId.EndoCopperCoil, matCopper,
                Vector3.zero, Quaternion.identity, Vector3.one * (1.06f * s));

            Vector3 thighVec = knee.position - hip.position;
            Quaternion thighAim = Quaternion.FromToRotation(Vector3.down, thighVec.normalized);
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_ThighTruss_{suffix}", thigh, MechaMeshId.EndoLimbTruss, matEndo,
                Vector3.zero, thighAim, new Vector3(1.22f * s, thighVec.magnitude * 0.90f, 1.22f * s));

            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_KneeServo_{suffix}", knee, MechaMeshId.EndoServoDrum, matDarkAlloy,
                Vector3.zero, Quaternion.identity, Vector3.one * (1.04f * s));
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_KneeCoil_{suffix}", knee, MechaMeshId.EndoCopperCoil, matCopper,
                Vector3.zero, Quaternion.identity, Vector3.one * (1.04f * s));

            Vector3 shinVec = foot.position - knee.position;
            Quaternion shinAim = Quaternion.FromToRotation(Vector3.down, shinVec.normalized);
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_ShinTruss_{suffix}", shin, MechaMeshId.EndoLimbTruss, matEndo,
                Vector3.zero, shinAim, new Vector3(1.14f * s, shinVec.magnitude * 0.90f, 1.14f * s));

            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Endo, $"Endo_ShinHose_{suffix}", shin, MechaMeshId.EndoBraidedHoseLoop, matHose,
                new Vector3(side * 0.040f * s, 0.02f, -0.020f), Quaternion.Euler(0, side * 32f, 0), Vector3.one * (0.92f * s));

            Material calfCylMat = m.IsObsidian ? matSecondary : matDarkAlloy;
            AddTelescopingPiston(rig, driver, BodyPartId.Legs, $"QuadPiston_{suffix}",
                hip, new Vector3(side * 0.06f * s, -0.02f, 0.07f * s),
                knee, new Vector3(side * 0.05f * s, 0.05f, 0.08f * s),
                calfCylMat, matChrome, 0.92f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.Legs, $"AchillesPistonOuter_{suffix}",
                knee, new Vector3(side * 0.044f * s, -0.04f, -0.075f * s),
                foot, new Vector3(side * 0.046f * s, 0.02f, -0.135f * s),
                calfCylMat, matChrome, 0.70f * s);
            AddTelescopingPiston(rig, driver, BodyPartId.Legs, $"AchillesPistonInner_{suffix}",
                knee, new Vector3(-side * 0.044f * s, -0.04f, -0.075f * s),
                foot, new Vector3(-side * 0.046f * s, 0.02f, -0.135f * s),
                calfCylMat, matChrome, 0.70f * s);

            // --- LAYER 2: FLOATING KNEE CAPS + STURDY COMBAT BOOTS ---
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_KneeShield_{suffix}", knee,
                m.IsObsidian ? MechaMeshId.FuncFloatingKneeShieldOr : MechaMeshId.FuncFloatingKneeShieldIc,
                m.IsObsidian ? matPrimary : matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);

            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_CombatBoot_{suffix}", foot, MechaMeshId.FuncCombatBoot,
                m.IsObsidian ? matPrimary : matDarkAlloy, Vector3.zero, Quaternion.identity, Vector3.one * s);
            AddPartMesh(rig, BodyPartId.Legs, LayerKind.Func, $"Func_BootSoleTread_{suffix}", foot, MechaMeshId.ArmorOrHazardTrimBar,
                matHose, new Vector3(0, -0.062f * s, 0.03f * s), Quaternion.identity, new Vector3(0.95f * s, 0.42f * s, 9.2f * s));

            // --- LAYER 3: FULL ATHLETIC SILVER-TITANIUM (IRONCLAD) & MONOLITHIC JET-BLACK (OBSIDIAN) LEG ARMOR ---
            if (!m.IsObsidian)
            {
                Transform thighPlate = CreateArmorPlateRoot($"Armor_Legs_Thigh{suffix}", thigh, Vector3.zero, thighAim);
                AddChildMesh("Mesh", thighPlate, MechaMeshId.ArmorIcThighPlate, matPrimary, Vector3.zero, Quaternion.Euler(0, side * 10f, 0), Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Legs, thighPlate, detachTier: 1, $"Armor_Legs_Thigh{suffix}");

                Transform shinGreave = CreateArmorPlateRoot($"Armor_Legs_Shin{suffix}", shin, Vector3.zero, shinAim);
                AddChildMesh("Mesh", shinGreave, MechaMeshId.ArmorIcShinGreave, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one * s);
                rig.RegisterArmorPlate(BodyPartId.Legs, shinGreave, detachTier: 2, $"Armor_Legs_Shin{suffix}");
            }
            else
            {
                Transform thighPlate = CreateArmorPlateRoot($"Armor_Legs_ThighPlate{suffix}", thigh, Vector3.zero, thighAim);
                AddChildMesh("Mesh", thighPlate, MechaMeshId.ArmorOrThighPlate, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                rig.RegisterArmorPlate(BodyPartId.Legs, thighPlate, detachTier: 1, $"Armor_Legs_ThighPlate{suffix}");

                Transform greave = CreateArmorPlateRoot($"Armor_Legs_HeavyGreave{suffix}", shin, Vector3.zero, shinAim);
                AddChildMesh("Mesh", greave, MechaMeshId.ArmorOrHeavyGreave, matPrimary, Vector3.zero, Quaternion.identity, Vector3.one);
                rig.RegisterArmorPlate(BodyPartId.Legs, greave, detachTier: 2, $"Armor_Legs_HeavyGreave{suffix}");
            }
        }

        private static void BuildHitboxesAndVfxAnchors(RobotRigRefs rig, RobotMetrics m)
        {
            float s = m.BodyScale;

            AddBoxHitbox(rig, rig.Head, BodyPartId.Head, Vector3.zero, new Vector3(0.28f, 0.30f, 0.30f) * s, 1.15f);
            AddBoxHitbox(rig, rig.ChestCore, BodyPartId.TorsoCore, new Vector3(0, 0.02f, 0.02f), new Vector3(0.64f, 0.56f, 0.48f) * s, 1.0f);
            AddBoxHitbox(rig, rig.LeftUpperArm, BodyPartId.LeftArm, Vector3.zero, new Vector3(0.26f, 0.34f, 0.26f) * s, 0.90f);
            AddBoxHitbox(rig, rig.LeftForearm, BodyPartId.LeftArm, Vector3.zero, new Vector3(0.28f, 0.34f, 0.28f) * s, 0.90f);
            AddBoxHitbox(rig, rig.RightUpperArm, BodyPartId.RightArm, Vector3.zero, new Vector3(0.26f, 0.34f, 0.26f) * s, 0.90f);
            AddBoxHitbox(rig, rig.RightForearm, BodyPartId.RightArm, Vector3.zero, new Vector3(0.28f, 0.34f, 0.28f) * s, 0.90f);
            AddBoxHitbox(rig, rig.Pelvis, BodyPartId.Legs, Vector3.zero, new Vector3(0.48f, 0.24f, 0.32f) * s, 0.95f);
            AddBoxHitbox(rig, rig.LeftThigh, BodyPartId.Legs, Vector3.zero, new Vector3(0.28f, 0.42f, 0.30f) * s, 0.95f);
            AddBoxHitbox(rig, rig.RightThigh, BodyPartId.Legs, Vector3.zero, new Vector3(0.28f, 0.42f, 0.30f) * s, 0.95f);
            AddBoxHitbox(rig, rig.LeftShin, BodyPartId.Legs, Vector3.zero, new Vector3(0.26f, 0.42f, 0.28f) * s, 0.95f);
            AddBoxHitbox(rig, rig.RightShin, BodyPartId.Legs, Vector3.zero, new Vector3(0.26f, 0.42f, 0.28f) * s, 0.95f);

            AddVfxAnchor(rig, BodyPartId.Head, "Vfx_Head_Temple", rig.Head, new Vector3(0.11f * s, 0.04f, 0.04f));
            AddVfxAnchor(rig, BodyPartId.Head, "Vfx_Head_Neck", rig.Neck, new Vector3(0, 0.04f, -0.06f));

            AddVfxAnchor(rig, BodyPartId.TorsoCore, "Vfx_TorsoCore_Reactor", rig.ChestCore, new Vector3(0, -0.01f, 0.18f * s));
            AddVfxAnchor(rig, BodyPartId.TorsoCore, "Vfx_TorsoCore_Exhaust", rig.ChestCore, new Vector3(0, 0.20f * s, -0.22f * s));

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

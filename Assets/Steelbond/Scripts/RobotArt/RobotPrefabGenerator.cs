#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Steelbond.Audio;
using Steelbond.Core;
using UnityEditor;
using UnityEngine;

namespace Steelbond.RobotArt
{
    /// <summary>
    /// Editor baker that generates and persists all high-res PBR textures (Assets/Steelbond/Textures/),
    /// 47 sculpted hard-surface meshes (Assets/Steelbond/Meshes/), 14 custom URP materials (Assets/Steelbond/Materials/),
    /// and both complete 3-layer robot prefabs (Assets/Steelbond/Prefabs/IroncladMkIV.prefab & ObsidianRex.prefab).
    /// </summary>
    public static class RobotPrefabGenerator
    {
        public const string PrefabsFolder = "Assets/Steelbond/Prefabs";
        public const string IroncladPrefabPath = PrefabsFolder + "/IroncladMkIV.prefab";
        public const string ObsidianPrefabPath = PrefabsFolder + "/ObsidianRex.prefab";
        public const string ShogunPrefabPath = PrefabsFolder + "/ShogunPulse.prefab";

        [MenuItem("Steelbond/Art/Generate All Robot Assets & Prefabs")]
        public static string GenerateAllAssetsAndPrefabs()
        {
            EnsureFolder(PrefabsFolder);

            // 1. Load existing 1024px PBR sets & freshly bake Wave 14 Iter 2 clearcoat, brushed trim & deep dark honeycomb vents!
            var texIds = (PbrTextureSetId[])Enum.GetValues(typeof(PbrTextureSetId));
            for (int i = 0; i < texIds.Length; i++)
            {
                bool forceRebake = texIds[i] == PbrTextureSetId.ConceptClearcoatPaint
                    || texIds[i] == PbrTextureSetId.ConceptBrushedTrim
                    || texIds[i] == PbrTextureSetId.IroncladFaceMesh;
                if (forceRebake)
                    ProceduralPbrTextureBaker.BakeAndImportSet(texIds[i], ProceduralPbrTextureBaker.DefaultResolution);
                else
                    ProceduralPbrTextureBaker.LoadExistingOrBake(texIds[i], ProceduralPbrTextureBaker.DefaultResolution);
            }

            // 2. Configure all 3 Blender 5.3 FBX packs + bake remaining internal endoskeleton meshes
            AssetDatabase.Refresh();
            Dictionary<MechaMeshId, Mesh> meshes = ProceduralMechaMeshKit.BakeAllMeshesToAssets();

            // 3. Bake all custom URP 17.6 PBR materials to .mat files (preserving Wave 8 URP/Lit Ironclad materials)
            Dictionary<RobotMaterialId, Material> materials = RobotMaterialLibrary.BakeAllMaterialsToAssets(rebakeTextures: false);

            // 4. Build, validate, attach MetalCombatAudioManager, and save all 3 robot prefabs
            string icReport = BakeRobotPrefab(RobotModelId.IroncladMkIV, IroncladPrefabPath);
            string orReport = BakeRobotPrefab(RobotModelId.ObsidianRex, ObsidianPrefabPath);
            string spReport = BakeRobotPrefab(RobotModelId.ShogunPulse, ShogunPrefabPath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary =
                $"STEELBOND Robot Art Bake Complete!\n" +
                $"- Textures: {texIds.Length * 3} PNGs ({texIds.Length} PBR sets @ {ProceduralPbrTextureBaker.DefaultResolution}px)\n" +
                $"- Meshes: {meshes.Count} total ({ProceduralMechaMeshKit.LastConfiguredBlenderMeshCount} Blender 5.3 FBX cinema meshes + procedural endo kit)\n" +
                $"- Materials: {materials.Count} URP 17.6 PBR .mat assets\n" +
                $"- {icReport}\n" +
                $"- {orReport}\n" +
                $"- {spReport}";

            Debug.Log(summary);
            return summary;
        }

        private static string BakeRobotPrefab(RobotModelId modelId, string prefabPath)
        {
            RobotRigRefs rig = SteelbondRobotBuilder.BuildNewRobot(modelId, 0, Vector3.zero, Quaternion.identity, null);
            try
            {
                // Validate every required joint, mesh, and material before saving prefab
                int nullJoints = CountNullJoints(rig);
                var renderers = rig.GetComponentsInChildren<MeshRenderer>(true);
                int missingMats = 0;
                int missingMeshes = 0;
                int totalTris = 0;
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i].sharedMaterial == null) missingMats++;
                    var mf = renderers[i].GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) missingMeshes++;
                    else totalTris += mf.sharedMesh.triangles.Length / 3;
                }

                var hitboxes = rig.GetComponentsInChildren<BodyPartHitbox>(true);
                var strikes = rig.GetComponentsInChildren<StrikeVolume>(true);
                var selfCaps = rig.GetComponentsInChildren<SelfCollisionCapsule>(true);
                var driver = rig.GetComponent<RobotMechanicalDetailDriver>();
                var impact = rig.GetComponent<RobotPartImpactDriver>();
                int pistons = driver != null ? driver.PistonLinks.Count : 0;
                bool impactOk = impact != null && impact.Rig == rig && impact.ShardMesh != null && impact.ShardMaterial != null;

                // Wire Wave 10 3D MetalCombatAudioManager + 12 synthesized .wav banks on all 3 prefabs!
                var metalAudio = rig.GetComponent<MetalCombatAudioManager>();
                if (metalAudio == null) metalAudio = rig.gameObject.AddComponent<MetalCombatAudioManager>();
                metalAudio.heavyPunchClips = LoadAudioClips("HeavyPunch_01", "HeavyPunch_02", "HeavyPunch_03");
                metalAudio.metalBlockClips = LoadAudioClips("MetalBlock_01", "MetalBlock_02", "MetalBlock_03");
                metalAudio.servoWhooshClips = LoadAudioClips("ServoWhoosh_01", "ServoWhoosh_02", "ServoWhoosh_03");
                metalAudio.mechFootstepClips = LoadAudioClips("MechFootstep_01", "MechFootstep_02", "MechFootstep_03");
                bool audioOk = metalAudio.heavyPunchClips.Length == 3 && metalAudio.heavyPunchClips[0] != null;

                PrefabUtility.SaveAsPrefabAsset(rig.gameObject, prefabPath);

                return $"{modelId} -> {prefabPath} | Renderers={renderers.Length}, Tris={totalTris}, ArmorPlates={rig.ArmorPlates.Count}, Pistons={pistons}, Hitboxes={hitboxes.Length}, Strikes={strikes.Length}, SelfCaps={selfCaps.Length}, ImpactDriver={(impactOk ? "OK" : "MISSING")}, MetalAudio={(audioOk ? "OK" : "MISSING")}, NullJoints={nullJoints}, MissingMeshes={missingMeshes}, MissingMats={missingMats}";
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rig.gameObject);
            }
        }

        private static AudioClip[] LoadAudioClips(params string[] names)
        {
            var clips = new AudioClip[names.Length];
            for (int i = 0; i < names.Length; i++)
                clips[i] = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/Combat/{names[i]}.wav");
            return clips;
        }

        private static int CountNullJoints(RobotRigRefs r)
        {
            Transform[] all =
            {
                r.Root, r.Pelvis, r.Spine, r.ChestCore, r.ReactorTurbine, r.Neck, r.Head, r.CockpitCameraAnchor,
                r.LeftShoulder, r.LeftUpperArm, r.LeftElbow, r.LeftForearm, r.LeftFist,
                r.RightShoulder, r.RightUpperArm, r.RightElbow, r.RightForearm, r.RightFist,
                r.LeftHip, r.LeftThigh, r.LeftKnee, r.LeftShin, r.LeftFoot,
                r.RightHip, r.RightThigh, r.RightKnee, r.RightShin, r.RightFoot
            };
            int nulls = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) nulls++;
            }
            return nulls;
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
    }
}
#endif

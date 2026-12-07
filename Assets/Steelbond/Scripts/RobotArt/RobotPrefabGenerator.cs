#if UNITY_EDITOR
using System;
using System.Collections.Generic;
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

        [MenuItem("Steelbond/Art/Generate All Robot Assets & Prefabs")]
        public static string GenerateAllAssetsAndPrefabs()
        {
            EnsureFolder(PrefabsFolder);

            // 1. Bake all 9 procedural 1024x1024 PBR texture sets (27 PNGs total)
            var texIds = (PbrTextureSetId[])Enum.GetValues(typeof(PbrTextureSetId));
            for (int i = 0; i < texIds.Length; i++)
            {
                ProceduralPbrTextureBaker.BakeAndImportSet(texIds[i], ProceduralPbrTextureBaker.DefaultResolution);
            }

            // 2. Configure Blender 5.3 FBX packs + bake remaining internal endoskeleton meshes
            AssetDatabase.Refresh();
            Dictionary<MechaMeshId, Mesh> meshes = ProceduralMechaMeshKit.BakeAllMeshesToAssets();

            // 3. Bake all custom URP 17.6 PBR materials to .mat files
            Dictionary<RobotMaterialId, Material> materials = RobotMaterialLibrary.BakeAllMaterialsToAssets(rebakeTextures: false);

            // 4. Build, validate, and save both robot prefabs
            string icReport = BakeRobotPrefab(RobotModelId.IroncladMkIV, IroncladPrefabPath);
            string orReport = BakeRobotPrefab(RobotModelId.ObsidianRex, ObsidianPrefabPath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary =
                $"STEELBOND Robot Art Bake Complete!\n" +
                $"- Textures: {texIds.Length * 3} PNGs ({texIds.Length} PBR sets @ {ProceduralPbrTextureBaker.DefaultResolution}px)\n" +
                $"- Meshes: {meshes.Count} total ({ProceduralMechaMeshKit.LastConfiguredBlenderMeshCount} Blender 5.3 FBX cinema meshes + procedural endo kit)\n" +
                $"- Materials: {materials.Count} URP 17.6 PBR .mat assets\n" +
                $"- {icReport}\n" +
                $"- {orReport}";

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

                PrefabUtility.SaveAsPrefabAsset(rig.gameObject, prefabPath);

                return $"{modelId} -> {prefabPath} | Renderers={renderers.Length}, Tris={totalTris}, ArmorPlates={rig.ArmorPlates.Count}, Pistons={pistons}, Hitboxes={hitboxes.Length}, Strikes={strikes.Length}, SelfCaps={selfCaps.Length}, ImpactDriver={(impactOk ? "OK" : "MISSING")}, NullJoints={nullJoints}, MissingMeshes={missingMeshes}, MissingMats={missingMats}";
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rig.gameObject);
            }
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

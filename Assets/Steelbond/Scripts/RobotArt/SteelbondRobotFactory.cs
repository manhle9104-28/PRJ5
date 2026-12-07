using Steelbond.Core;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Steelbond.RobotArt
{
    /// <summary>
    /// Concrete IRobotFactory implementation for STEELBOND.
    /// Registers automatically in ServiceHub on Awake(), instantiates baked robot prefabs
    /// (with live procedural fallback), supports in-place RebuildRobotModel for Hangar swapping,
    /// and applies ArmorInspectMode cleanly.
    /// </summary>
    [DefaultExecutionOrder(-80)]
    public class SteelbondRobotFactory : MonoBehaviour, IRobotFactory
    {
        public const string IroncladPrefabPath = "Assets/Steelbond/Prefabs/IroncladMkIV.prefab";
        public const string ObsidianPrefabPath = "Assets/Steelbond/Prefabs/ObsidianRex.prefab";
        public const string ShogunPrefabPath = "Assets/Steelbond/Prefabs/ShogunPulse.prefab";

        [Header("Baked Robot Prefabs (Optional — auto-resolved or built procedurally if empty)")]
        public GameObject IroncladMkIVPrefab;
        public GameObject ObsidianRexPrefab;
        public GameObject ShogunPulsePrefab;

        private void Awake()
        {
            ServiceHub.Register<IRobotFactory>(this);
        }

        private void OnDestroy()
        {
            ServiceHub.Unregister<IRobotFactory>(this);
        }

        public RobotRigRefs BuildRobot(RobotModelId modelId, int fighterIndex, Vector3 position, Quaternion rotation, Transform parent = null)
        {
            GameObject prefab = ResolvePrefab(modelId);
            RobotRigRefs rig;

            if (prefab != null)
            {
                GameObject instance = Instantiate(prefab, position, rotation, parent);
                instance.name = $"{modelId}_Fighter{fighterIndex}";
                rig = instance.GetComponent<RobotRigRefs>();
                if (rig == null)
                {
                    rig = instance.AddComponent<RobotRigRefs>();
                    SteelbondRobotBuilder.PopulateExistingRig(rig, modelId);
                }
            }
            else
            {
                rig = SteelbondRobotBuilder.BuildNewRobot(modelId, fighterIndex, position, rotation, parent);
                rig.gameObject.name = $"{modelId}_Fighter{fighterIndex}";
            }

            BindFighterIndex(rig, fighterIndex);
            rig.CaptureAllInitialArmorPoses();
            rig.CacheOriginalMaterialProperties();

            var driver = rig.GetComponent<RobotMechanicalDetailDriver>();
            if (driver != null)
            {
                driver.Rig = rig;
                driver.ResetTelemetry();
                driver.UpdateAllHydraulicPistons();
            }

            return rig;
        }

        public void RebuildRobotModel(RobotRigRefs existingRig, RobotModelId newModelId)
        {
            if (existingRig == null) return;

            int fighterIndex = existingRig.FighterIndex;
            ArmorInspectMode prevInspect = existingRig.CurrentInspectMode;

            SteelbondRobotBuilder.PopulateExistingRig(existingRig, newModelId);
            BindFighterIndex(existingRig, fighterIndex);
            existingRig.SetArmorInspectMode(prevInspect);

            CombatEvents.RaiseRobotModelChanged(fighterIndex, newModelId);
        }

        public void ApplyInspectMode(RobotRigRefs rig, ArmorInspectMode mode)
        {
            if (rig == null) return;
            rig.SetArmorInspectMode(mode);
        }

        private GameObject ResolvePrefab(RobotModelId modelId)
        {
            GameObject prefab = modelId == RobotModelId.ObsidianRex
                ? ObsidianRexPrefab
                : modelId == RobotModelId.ShogunPulse
                    ? ShogunPulsePrefab
                    : IroncladMkIVPrefab;
            if (prefab != null) return prefab;

#if UNITY_EDITOR
            string path = modelId == RobotModelId.ObsidianRex
                ? ObsidianPrefabPath
                : modelId == RobotModelId.ShogunPulse
                    ? ShogunPrefabPath
                    : IroncladPrefabPath;
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab != null)
            {
                if (modelId == RobotModelId.ObsidianRex) ObsidianRexPrefab = prefab;
                else if (modelId == RobotModelId.ShogunPulse) ShogunPulsePrefab = prefab;
                else IroncladMkIVPrefab = prefab;
            }
#endif
            return prefab;
        }

        private static void BindFighterIndex(RobotRigRefs rig, int fighterIndex)
        {
            if (rig == null) return;
            rig.FighterIndex = fighterIndex;

            int hitboxLayer = LayerMask.NameToLayer("RobotHitbox");
            var hitboxes = rig.GetComponentsInChildren<BodyPartHitbox>(true);
            for (int i = 0; i < hitboxes.Length; i++)
            {
                if (hitboxes[i] != null)
                {
                    hitboxes[i].FighterIndex = fighterIndex;
                    hitboxes[i].OwnerRig = rig;
                    if (hitboxLayer >= 0) hitboxes[i].gameObject.layer = hitboxLayer;
                }
            }

            int strikeLayer = LayerMask.NameToLayer("RobotStrike");
            var strikes = rig.GetComponentsInChildren<StrikeVolume>(true);
            for (int i = 0; i < strikes.Length; i++)
            {
                if (strikes[i] != null)
                {
                    strikes[i].FighterIndex = fighterIndex;
                    strikes[i].OwnerRig = rig;
                    if (strikeLayer >= 0) strikes[i].gameObject.layer = strikeLayer;
                }
            }

            var capsules = rig.GetComponentsInChildren<SelfCollisionCapsule>(true);
            for (int i = 0; i < capsules.Length; i++)
            {
                if (capsules[i] != null)
                {
                    capsules[i].FighterIndex = fighterIndex;
                    capsules[i].OwnerRig = rig;
                }
            }

            var impactDriver = rig.GetComponent<RobotPartImpactDriver>();
            if (impactDriver != null)
            {
                impactDriver.Rig = rig;
                impactDriver.ResetImpactState();
            }
        }
    }
}

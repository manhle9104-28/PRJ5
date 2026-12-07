#if UNITY_EDITOR
using System.Collections.Generic;
using Steelbond.AI;
using Steelbond.Arena;
using Steelbond.Audio;
using Steelbond.Cameras;
using Steelbond.Combat;
using Steelbond.Core;
using Steelbond.RobotArt;
using Steelbond.UI;
using Steelbond.VFX;
using Steelbond.Voice;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Steelbond.GameFlow
{
    public static class SteelbondSceneAssembler
    {
        public const string ArenaScenePath = "Assets/Steelbond/Scenes/SteelbondArena.unity";
        public const string PostProcessProfilePath = "Assets/Steelbond/Settings/ArenaPostProcessProfile.asset";

        [MenuItem("Steelbond/Assemble && Save Arena Scene")]
        public static string AssembleAndSaveArenaScene()
        {
            if (EditorApplication.isPlaying)
            {
                EditorApplication.isPlaying = false;
            }

            Scene scene = OpenOrCreateArenaScene();

            // Clean up any stale duplicates from prior assembly runs
            DestroyNamedRootIfExists("SteelbondSystems");
            DestroyNamedRootIfExists("SteelbondArena");
            DestroyNamedRootIfExists("SteelbondUI");
            DestroyNamedRootIfExists("SteelbondFighters");

            // 1. Verify Main Camera & Global Volume
            Camera mainCam = EnsureMainCamera();
            EnsureGlobalVolume();
            SteelbondHudAndMenuController.EnsureEventSystem();

            // 2. Build Real-Steel Arena root
            var arenaGo = new GameObject("SteelbondArena");
            var arenaBuilder = arenaGo.AddComponent<ArenaEnvironmentBuilder>();
            arenaBuilder.BuildOnAwake = true;
            arenaBuilder.InitialHazardMode = ArenaHazardMode.Dry;
            arenaBuilder.BuildArena();

            // 3. Build SteelbondSystems root & wire every subsystem
            var systemsGo = new GameObject("SteelbondSystems");
            var matchDirector = systemsGo.AddComponent<SteelbondMatchDirector>();
            var robotFactory = systemsGo.AddComponent<SteelbondRobotFactory>();
            var cameraDirector = systemsGo.AddComponent<SteelbondCameraDirector>();
            var replayRecorder = systemsGo.AddComponent<KnockdownReplayRecorder>();
            var vfxManager = systemsGo.AddComponent<CombatVfxManager>();
            var combatAudio = systemsGo.AddComponent<ProceduralCombatAudio>();
            var voiceManager = systemsGo.AddComponent<VoiceCommandManager>();
            var shadowCtrl = systemsGo.AddComponent<WebcamShadowController>();
            var knockdownCtrl = systemsGo.AddComponent<KnockdownRecoveryController>();
            var pitStopCtrl = systemsGo.AddComponent<PitStopRepairController>();

            // Link baked 3-layer robot prefabs on SteelbondRobotFactory
            var ironcladPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SteelbondRobotFactory.IroncladPrefabPath);
            var obsidianPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SteelbondRobotFactory.ObsidianPrefabPath);
            var shogunPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SteelbondRobotFactory.ShogunPrefabPath);
            if (ironcladPrefab == null || obsidianPrefab == null || shogunPrefab == null)
            {
                RobotPrefabGenerator.GenerateAllAssetsAndPrefabs();
                ironcladPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SteelbondRobotFactory.IroncladPrefabPath);
                obsidianPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SteelbondRobotFactory.ObsidianPrefabPath);
                shogunPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SteelbondRobotFactory.ShogunPrefabPath);
            }
            robotFactory.IroncladMkIVPrefab = ironcladPrefab;
            robotFactory.ObsidianRexPrefab = obsidianPrefab;
            robotFactory.ShogunPulsePrefab = shogunPrefab;

            cameraDirector.TargetCamera = mainCam;
            cameraDirector.DefaultMode = CameraMode.GarageInspect;
            replayRecorder.AutoTriggerOnKnockdownEvent = false;

            // 4. Create SteelbondUI controller root (builds full uGUI Canvas cleanly on Awake/Play)
            var uiGo = new GameObject("SteelbondUI");
            var hudCtrl = uiGo.AddComponent<SteelbondHudAndMenuController>();

            // 5. Instantiate linked Prefab fighters cleanly under SteelbondFighters for immediate Edit & Play visibility
            var fightersGo = new GameObject("SteelbondFighters");
            RobotRigRefs playerRig = InstantiateSceneFighter(ironcladPrefab, RobotModelId.IroncladMkIV, 0, Vector3.zero, Quaternion.identity, fightersGo.transform);
            RobotRigRefs opponentRig = InstantiateSceneFighter(obsidianPrefab, RobotModelId.ObsidianRex, 1, new Vector3(0f, 0f, 2.0f), Quaternion.Euler(0f, 180f, 0f), fightersGo.transform);

            if (playerRig != null)
            {
                var pFc = playerRig.GetComponent<FighterController>() ?? playerRig.gameObject.AddComponent<FighterController>();
                pFc.IsPlayerControlled = true;
            }
            if (opponentRig != null)
            {
                var oFc = opponentRig.GetComponent<FighterController>() ?? opponentRig.gameObject.AddComponent<FighterController>();
                oFc.IsPlayerControlled = false;
                if (opponentRig.GetComponent<OpponentBoxerAI>() == null)
                {
                    opponentRig.gameObject.AddComponent<OpponentBoxerAI>();
                }
            }

            // 6. Wire all serialized references on SteelbondMatchDirector
            matchDirector.ArenaBuilder = arenaBuilder;
            matchDirector.RobotFactory = robotFactory;
            matchDirector.CameraDirector = cameraDirector;
            matchDirector.ReplayRecorder = replayRecorder;
            matchDirector.VfxManager = vfxManager;
            matchDirector.CombatAudio = combatAudio;
            matchDirector.VoiceManager = voiceManager;
            matchDirector.ShadowController = shadowCtrl;
            matchDirector.KnockdownController = knockdownCtrl;
            matchDirector.PitStopController = pitStopCtrl;
            matchDirector.HudController = hudCtrl;

            // Ensure SteelbondArena.unity is at Build Settings index 0
            EnsureSceneInBuildSettings(ArenaScenePath);

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, ArenaScenePath);
            AssetDatabase.SaveAssets();

            string summary =
                $"SteelbondArena assembled & saved={saved} | " +
                $"IroncladPrefab={(ironcladPrefab != null ? "OK" : "MISSING")} | " +
                $"ObsidianPrefab={(obsidianPrefab != null ? "OK" : "MISSING")} | " +
                $"PlayerRig={(playerRig != null ? playerRig.name : "NULL")} | " +
                $"OpponentRig={(opponentRig != null ? opponentRig.name : "NULL")}";
            Debug.Log("[SteelbondSceneAssembler] " + summary);
            return summary;
        }

        private static Scene OpenOrCreateArenaScene()
        {
            if (System.IO.File.Exists(ArenaScenePath))
            {
                return EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);
            }
            return EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        }

        private static void DestroyNamedRootIfExists(string rootName)
        {
            Scene active = SceneManager.GetActiveScene();
            GameObject[] roots = active.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && roots[i].name == rootName)
                {
                    Object.DestroyImmediate(roots[i]);
                }
            }
        }

        private static Camera EnsureMainCamera()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                var cams = Object.FindObjectsByType<Camera>();
                if (cams.Length > 0) cam = cams[0];
            }

            if (cam == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            else
            {
                cam.tag = "MainCamera";
                if (cam.GetComponent<AudioListener>() == null)
                {
                    cam.gameObject.AddComponent<AudioListener>();
                }
            }

            cam.allowHDR = true;
            cam.fieldOfView = 42f;
            cam.nearClipPlane = 0.15f;
            cam.farClipPlane = 120f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.04f, 0.06f, 1f);
            cam.transform.SetPositionAndRotation(new Vector3(1.65f, 1.85f, 3.35f), Quaternion.LookRotation((new Vector3(0f, 1.24f, 0f) - new Vector3(1.65f, 1.85f, 3.35f)).normalized, Vector3.up));

            var urpCam = cam.GetComponent<UniversalAdditionalCameraData>();
            if (urpCam == null) urpCam = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.volumeLayerMask = ~0;

            return cam;
        }

        private static void EnsureGlobalVolume()
        {
            Volume globalVol = null;
            var vols = Object.FindObjectsByType<Volume>();
            for (int i = 0; i < vols.Length; i++)
            {
                if (vols[i] != null && vols[i].isGlobal)
                {
                    globalVol = vols[i];
                    break;
                }
            }

            if (globalVol == null)
            {
                var volGo = new GameObject("Global Volume");
                globalVol = volGo.AddComponent<Volume>();
                globalVol.isGlobal = true;
            }

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostProcessProfilePath);
            if (profile != null && IsVolumeProfileHealthy(profile))
            {
                globalVol.sharedProfile = profile;
            }
            else
            {
                // Avoid assigning a VolumeProfile with destroyed/null sub-assets (which causes Volume.profile to throw
                // MissingReferenceException at runtime); SteelbondCameraDirector builds a complete runtime ACES/Bloom profile.
                globalVol.sharedProfile = null;
            }
        }

        private static bool IsVolumeProfileHealthy(VolumeProfile profile)
        {
            if (profile == null || profile.components == null || profile.components.Count == 0) return false;
            for (int i = 0; i < profile.components.Count; i++)
            {
                if (profile.components[i] == null) return false;
            }
            return true;
        }

        private static RobotRigRefs InstantiateSceneFighter(
            GameObject prefab,
            RobotModelId modelId,
            int fighterIndex,
            Vector3 pos,
            Quaternion rot,
            Transform parent)
        {
            if (prefab == null) return null;

            var instance = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
            if (instance == null) return null;

            instance.name = $"{modelId}_Fighter{fighterIndex}";
            instance.transform.SetPositionAndRotation(pos, rot);

            var rig = instance.GetComponent<RobotRigRefs>();
            if (rig != null)
            {
                rig.FighterIndex = fighterIndex;
                rig.ModelId = modelId;

                var hitboxes = rig.GetComponentsInChildren<BodyPartHitbox>(true);
                for (int i = 0; i < hitboxes.Length; i++)
                {
                    if (hitboxes[i] != null)
                    {
                        hitboxes[i].FighterIndex = fighterIndex;
                        hitboxes[i].OwnerRig = rig;
                    }
                }
            }

            return rig;
        }

        private static void EnsureSceneInBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s == null || s.path == scenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
#endif

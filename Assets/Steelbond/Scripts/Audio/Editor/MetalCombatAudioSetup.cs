#if UNITY_EDITOR
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Steelbond.Audio.Editor
{
    /// <summary>
    /// Wave 10 idempotent setup: imports the 12 synthesised combat .wav files (mono, DecompressOnLoad, 44.1 kHz preserved),
    /// attaches + fills MetalCombatAudioManager on IroncladMkIV.prefab and the scene fighter IroncladMkIV_Fighter0,
    /// creates the Hangar AudioReverbZone over the ring and saves SteelbondArena.unity.
    /// </summary>
    public static class MetalCombatAudioSetup
    {
        public const string ClipFolder = "Assets/Audio/Combat";
        public const string PrefabPath = "Assets/Steelbond/Prefabs/IroncladMkIV.prefab";
        public const string ScenePath = "Assets/Steelbond/Scenes/SteelbondArena.unity";
        public const string SceneFighterName = "IroncladMkIV_Fighter0";
        public const string ReverbZoneName = "ArenaHangarReverbZone";

        private static readonly string[] Punches = { "HeavyPunch_01", "HeavyPunch_02", "HeavyPunch_03" };
        private static readonly string[] Blocks = { "MetalBlock_01", "MetalBlock_02", "MetalBlock_03" };
        private static readonly string[] Whooshes = { "ServoWhoosh_01", "ServoWhoosh_02", "ServoWhoosh_03" };
        private static readonly string[] Steps = { "MechFootstep_01", "MechFootstep_02", "MechFootstep_03" };

        [MenuItem("Steelbond/Audio/Configure Metal Combat Audio & Hangar Reverb")]
        public static void ConfigureMenu()
        {
            Debug.Log("[MetalCombatAudioSetup]\n" + ConfigureAll());
        }

        public static string ConfigureAll()
        {
            var sb = new StringBuilder();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 1. Importer settings
            int imported = 0;
            foreach (var name in AllNames())
            {
                string path = $"{ClipFolder}/{name}.wav";
                var imp = AssetImporter.GetAtPath(path) as AudioImporter;
                if (imp == null) { sb.AppendLine($"WARN missing importer: {path}"); continue; }
                bool dirty = false;
                if (!imp.forceToMono) { imp.forceToMono = true; dirty = true; }
                if (imp.loadInBackground) { imp.loadInBackground = false; dirty = true; }
                var s = imp.defaultSampleSettings;
                if (s.loadType != AudioClipLoadType.DecompressOnLoad || s.sampleRateSetting != AudioSampleRateSetting.PreserveSampleRate
                    || s.compressionFormat != AudioCompressionFormat.PCM || !s.preloadAudioData)
                {
                    s.loadType = AudioClipLoadType.DecompressOnLoad;
                    s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                    s.compressionFormat = AudioCompressionFormat.PCM;
                    s.preloadAudioData = true;
                    imp.defaultSampleSettings = s;
                    dirty = true;
                }
                if (dirty) imp.SaveAndReimport();
                imported++;
            }
            sb.AppendLine($"Imported/configured {imported}/12 clips (forceToMono, DecompressOnLoad, PCM, PreserveSampleRate)");

            AudioClip[] punches = Load(Punches), blocks = Load(Blocks), whooshes = Load(Whooshes), steps = Load(Steps);
            sb.AppendLine($"Clips loaded: punch={CountValid(punches)} block={CountValid(blocks)} whoosh={CountValid(whooshes)} step={CountValid(steps)}");

            // 2a. Prefab
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            if (root != null)
            {
                var mgr = root.GetComponent<MetalCombatAudioManager>();
                if (mgr == null) mgr = root.AddComponent<MetalCombatAudioManager>();
                Apply(mgr, punches, blocks, whooshes, steps);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                PrefabUtility.UnloadPrefabContents(root);
                sb.AppendLine($"Prefab {PrefabPath}: MetalCombatAudioManager attached + clips assigned");
            }
            else sb.AppendLine($"WARN prefab not found: {PrefabPath}");

            // 2b. Scene
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.path != ScenePath)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            GameObject fighter = FindInScene(SceneFighterName);
            if (fighter != null)
            {
                var mgr = fighter.GetComponent<MetalCombatAudioManager>();
                if (mgr == null) mgr = fighter.AddComponent<MetalCombatAudioManager>();
                Apply(mgr, punches, blocks, whooshes, steps);
                // keep the scene instance in sync with the prefab instead of carrying overrides
                if (PrefabUtility.IsPartOfPrefabInstance(mgr) && !PrefabUtility.IsAddedComponentOverride(mgr))
                    PrefabUtility.RevertObjectOverride(mgr, InteractionMode.AutomatedAction);
                EditorUtility.SetDirty(fighter);
                sb.AppendLine($"Scene {SceneFighterName}: MetalCombatAudioManager present (prefab-driven={PrefabUtility.IsPartOfPrefabInstance(mgr)})");
            }
            else sb.AppendLine($"WARN scene fighter not found: {SceneFighterName}");

            // 3. Hangar reverb zone
            GameObject zoneGo = FindInScene(ReverbZoneName);
            if (zoneGo == null) zoneGo = new GameObject(ReverbZoneName);
            zoneGo.transform.SetParent(null, false);
            zoneGo.transform.position = new Vector3(0f, 2.0f, 0f);
            var zone = zoneGo.GetComponent<AudioReverbZone>();
            if (zone == null) zone = zoneGo.AddComponent<AudioReverbZone>();
            zone.reverbPreset = AudioReverbPreset.Hangar;
            zone.minDistance = 12f;
            zone.maxDistance = 30f;
            zone.enabled = true;
            zoneGo.SetActive(true);
            EditorUtility.SetDirty(zone);
            sb.AppendLine($"ReverbZone {ReverbZoneName}: pos={zoneGo.transform.position} preset={zone.reverbPreset} min={zone.minDistance} max={zone.maxDistance}");

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            sb.AppendLine($"Scene saved={saved}");
            return sb.ToString();
        }

        private static void Apply(MetalCombatAudioManager mgr, AudioClip[] p, AudioClip[] b, AudioClip[] w, AudioClip[] s)
        {
            mgr.AssignClips(p, b, w, s);
            mgr.minDistance = 2.5f;
            mgr.maxDistance = 28f;
            mgr.reverbZoneMix = 0.38f;
            mgr.listenToCombatEvents = true;
            EditorUtility.SetDirty(mgr);
        }

        private static GameObject FindInScene(string name)
        {
            var scene = SceneManager.GetActiveScene();
            foreach (var r in scene.GetRootGameObjects())
            {
                if (r.name == name) return r;
                foreach (var t in r.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t.gameObject;
            }
            return null;
        }

        private static AudioClip[] Load(string[] names)
        {
            var arr = new AudioClip[names.Length];
            for (int i = 0; i < names.Length; i++)
                arr[i] = AssetDatabase.LoadAssetAtPath<AudioClip>($"{ClipFolder}/{names[i]}.wav");
            return arr;
        }

        private static int CountValid(AudioClip[] arr)
        {
            int n = 0;
            foreach (var c in arr) if (c != null) n++;
            return n;
        }

        private static System.Collections.Generic.IEnumerable<string> AllNames()
        {
            foreach (var n in Punches) yield return n;
            foreach (var n in Blocks) yield return n;
            foreach (var n in Whooshes) yield return n;
            foreach (var n in Steps) yield return n;
        }
    }
}
#endif

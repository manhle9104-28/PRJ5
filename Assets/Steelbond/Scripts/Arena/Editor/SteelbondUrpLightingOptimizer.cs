#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Steelbond.Arena.Editor
{
    /// <summary>
    /// Idempotent Unity 6 URP Modern Lighting, Shadow Cascade, SSAO, Post-Processing Profile,
    /// LightProbeGroup, and Box-Projected ReflectionProbe optimizer for SteelbondArena.unity.
    /// Configured for "Đêm trăng u tối" (Dark Moonlit Industrial Night).
    /// </summary>
    public static class SteelbondUrpLightingOptimizer
    {
        private const string ScenePath = "Assets/Steelbond/Scenes/SteelbondArena.unity";
        private const string ProfileAssetPath = "Assets/Steelbond/Settings/ArenaPostProcessProfile.asset";

        [MenuItem("Steelbond/Lighting/Apply Modern URP Lighting & Atmosphere")]
        public static void ApplyAllMenu()
        {
            string summary = ApplyAll();
            Debug.Log("[SteelbondUrpLightingOptimizer]\n" + summary);
        }

        public static string ApplyAll()
        {
            var sb = new StringBuilder();

            // Ensure SteelbondArena.unity is open
            var activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || activeScene.path != ScenePath)
            {
                if (System.IO.File.Exists(ScenePath))
                    activeScene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            // 1. Configure active UniversalRenderPipelineAsset (PC_RPAsset) & PC_Renderer SSAO
            ConfigureUrpPipelineAssetAndSsao(sb);

            // 2. Rebuild & cleanly persist ArenaPostProcessProfile.asset with proper sub-assets (0 nulls!)
            VolumeProfile profile = RebuildPostProcessProfileAsset(sb);

            // 3. Configure Scene Directional Light, Global Volume, Main Camera, Atmosphere, LightProbes & ReflectionProbes
            ConfigureSceneLightingAndAtmosphere(profile, sb);

            // 4. Sync ArenaEnvironmentBuilder preview in Edit Mode if present
            var builders = Object.FindObjectsByType<ArenaEnvironmentBuilder>();
            if (builders.Length > 0 && builders[0] != null)
            {
                builders[0].BuildArena();
                EditorUtility.SetDirty(builders[0]);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();

            sb.AppendLine("Scene & Assets Saved Cleanly.");
            return sb.ToString();
        }

        private static void ConfigureUrpPipelineAssetAndSsao(StringBuilder sb)
        {
            UniversalRenderPipelineAsset urpAsset = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            if (urpAsset == null)
                urpAsset = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;

            if (urpAsset == null)
            {
                sb.AppendLine("ERROR: No active UniversalRenderPipelineAsset found!");
                return;
            }

            // Set public properties + SerializedObject fields so every value persists cleanly to disk
            urpAsset.supportsHDR = true;
            urpAsset.msaaSampleCount = 4;
            urpAsset.shadowDistance = 90f;
            urpAsset.shadowCascadeCount = 4;
            urpAsset.cascade4Split = new Vector3(0.06f, 0.20f, 0.45f);
            urpAsset.shadowDepthBias = 0.35f;
            urpAsset.shadowNormalBias = 0.45f;

            var so = new SerializedObject(urpAsset);
            SetIntProp(so, "m_MainLightShadowmapResolution", 4096);
            SetIntProp(so, "m_AdditionalLightsShadowmapResolution", 2048);
            SetFloatProp(so, "m_ShadowDistance", 90f);
            SetIntProp(so, "m_ShadowCascadeCount", 4);
            SetVector3Prop(so, "m_Cascade4Split", new Vector3(0.06f, 0.20f, 0.45f));
            SetBoolProp(so, "m_SupportsHDR", true);
            SetIntProp(so, "m_MSAA", 4);
            SetFloatProp(so, "m_ShadowDepthBias", 0.35f);
            SetFloatProp(so, "m_ShadowNormalBias", 0.45f);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urpAsset);

            int mainRes = GetIntProp(so, "m_MainLightShadowmapResolution", urpAsset.mainLightShadowmapResolution);
            int addRes = GetIntProp(so, "m_AdditionalLightsShadowmapResolution", urpAsset.additionalLightsShadowmapResolution);
            sb.AppendLine($"URP Asset ({urpAsset.name}): MainShadow={mainRes}, AddShadow={addRes}, Dist={urpAsset.shadowDistance}, Cascades={urpAsset.shadowCascadeCount}, Splits={urpAsset.cascade4Split}, HDR={urpAsset.supportsHDR}, MSAA={urpAsset.msaaSampleCount}x, DepthBias={urpAsset.shadowDepthBias}, NormalBias={urpAsset.shadowNormalBias}");

            // Tune SSAO on active URP Renderer Data (PC_Renderer) without referencing internal SSAO type
            var rendererListProp = so.FindProperty("m_RendererDataList");
            bool ssaoTuned = false;
            if (rendererListProp != null && rendererListProp.isArray)
            {
                for (int i = 0; i < rendererListProp.arraySize; i++)
                {
                    var rendererData = rendererListProp.GetArrayElementAtIndex(i).objectReferenceValue as ScriptableRendererData;
                    if (rendererData == null) continue;

                    for (int f = 0; f < rendererData.rendererFeatures.Count; f++)
                    {
                        var feat = rendererData.rendererFeatures[f];
                        if (feat == null) continue;
                        if (feat.GetType().Name.Contains("ScreenSpaceAmbientOcclusion"))
                        {
                            feat.SetActive(true);
                            var fSo = new SerializedObject(feat);
                            var settingsProp = fSo.FindProperty("m_Settings");
                            if (settingsProp != null)
                            {
                                SetChildFloat(settingsProp, "Intensity", 0.65f);
                                SetChildFloat(settingsProp, "Radius", 0.35f);
                                SetChildFloat(settingsProp, "DirectLightingStrength", 0.25f);
                                fSo.ApplyModifiedPropertiesWithoutUndo();
                            }
                            EditorUtility.SetDirty(feat);
                            EditorUtility.SetDirty(rendererData);
                            ssaoTuned = true;
                            sb.AppendLine($"SSAO ({rendererData.name}/{feat.name}): Active={feat.isActive}, Intensity=0.65, Radius=0.35, DirectLightingStrength=0.25");
                        }
                    }
                }
            }
            if (!ssaoTuned)
            {
                sb.AppendLine("WARN: ScreenSpaceAmbientOcclusion feature not found on renderer data list.");
            }
        }

        private static VolumeProfile RebuildPostProcessProfileAsset(StringBuilder sb)
        {
            string dir = System.IO.Path.GetDirectoryName(ProfileAssetPath);
            if (!string.IsNullOrEmpty(dir) && !System.IO.Directory.Exists(dir))
            {
                System.IO.Directory.CreateDirectory(dir);
            }

            // Load existing or create fresh VolumeProfile asset, purging any broken/null component entries
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfileAssetPath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfileAssetPath);
            }

            // Destroy stale sub-assets & clear list so ZERO null/missing sub-assets exist on disk
            var subAssets = AssetDatabase.LoadAllAssetRepresentationsAtPath(ProfileAssetPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] != null && subAssets[i] != profile)
                {
                    Object.DestroyImmediate(subAssets[i], allowDestroyingAssets: true);
                }
            }
            profile.components.Clear();

            var tonemapping = AddPersistedComponent<Tonemapping>(profile);
            tonemapping.mode.overrideState = true;
            tonemapping.mode.value = TonemappingMode.ACES;

            var bloom = AddPersistedComponent<Bloom>(profile);
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.40f;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 1.00f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.60f;
            bloom.clamp.overrideState = true;
            bloom.clamp.value = 3.0f;
            bloom.highQualityFiltering.overrideState = true;
            bloom.highQualityFiltering.value = true;

            var colorAdj = AddPersistedComponent<ColorAdjustments>(profile);
            colorAdj.contrast.overrideState = true;
            colorAdj.contrast.value = 12f;
            colorAdj.postExposure.overrideState = true;
            colorAdj.postExposure.value = 0.15f;
            colorAdj.saturation.overrideState = true;
            colorAdj.saturation.value = -2f;
            colorAdj.colorFilter.overrideState = true;
            colorAdj.colorFilter.value = new Color(0.965f, 0.980f, 1.0f, 1f);

            var vignette = AddPersistedComponent<Vignette>(profile);
            vignette.intensity.overrideState = true;
            vignette.intensity.value = 0.24f;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = 0.38f;
            vignette.color.overrideState = true;
            vignette.color.value = Color.black;

            var ca = AddPersistedComponent<ChromaticAberration>(profile);
            ca.intensity.overrideState = true;
            ca.intensity.value = 0f;

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            sb.AppendLine($"PostProcessProfile ({ProfileAssetPath}): Components={profile.components.Count} (ACES, Bloom 0.40/1.00/0.60/clamp3.0, ColorAdj +12/+0.15, Vignette 0.24/0.38, CA 0.0)");
            return profile;
        }

        private static T AddPersistedComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var comp = ScriptableObject.CreateInstance<T>();
            comp.name = typeof(T).Name;
            comp.active = true;
            comp.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(comp, profile);
            profile.components.Add(comp);
            return comp;
        }

        private static void ConfigureSceneLightingAndAtmosphere(VolumeProfile profile, StringBuilder sb)
        {
            // 1. Directional Light (Pitch 40°, Yaw -35°, Soft Shadows 0.85, 5200K warm-white, intensity 1.22)
            Light dirLight = null;
            var lights = Object.FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional)
                {
                    dirLight = lights[i];
                    break;
                }
            }
            if (dirLight == null)
            {
                var go = new GameObject("Directional Light");
                dirLight = go.AddComponent<Light>();
                dirLight.type = LightType.Directional;
            }
            dirLight.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
            dirLight.shadows = LightShadows.Soft;
            dirLight.shadowStrength = 0.85f;
            dirLight.useColorTemperature = true;
            dirLight.colorTemperature = 5200f;
            dirLight.color = Color.white;
            dirLight.intensity = 0.65f;
            var lightData = dirLight.GetComponent<UniversalAdditionalLightData>();
            if (lightData == null) lightData = dirLight.gameObject.AddComponent<UniversalAdditionalLightData>();
            lightData.usePipelineSettings = true;
            EditorUtility.SetDirty(dirLight);
            EditorUtility.SetDirty(lightData);
            sb.AppendLine($"DirectionalLight ({dirLight.name}): Rot={dirLight.transform.eulerAngles}, Soft={dirLight.shadows}, Strength={dirLight.shadowStrength}, Temp={dirLight.colorTemperature}K, Int={dirLight.intensity}");

            // 1b. Persistent 3-Point Arena Rim Rig (Atom_KeySpotLight 45°/6000K + Atom_RimBlueLight + Atom_RimOrangeLight)
            var keySpot = CreateOrUpdateSceneSpotLight("Atom_KeySpotLight",
                new Vector3(2.45f, 6.45f, 4.60f), new Vector3(0f, 1.20f, 0f),
                Color.white, intensity: 165f, range: 18f, spotAngle: 56f, innerAngle: 32f,
                shadows: LightShadows.Soft, useColorTemp: true, colorTempK: 6000f);
            var rimBlue = CreateOrUpdateSceneSpotLight("Atom_RimBlueLight",
                new Vector3(-4.4f, 4.4f, -4.6f), new Vector3(0f, 1.35f, 0f),
                new Color(0.165f, 0.659f, 1.0f, 1f), intensity: 195f, range: 19f, spotAngle: 58f, innerAngle: 28f,
                shadows: LightShadows.None, useColorTemp: false, colorTempK: 6500f);
            var rimOrange = CreateOrUpdateSceneSpotLight("Atom_RimOrangeLight",
                new Vector3(4.4f, 4.2f, -4.6f), new Vector3(0f, 1.35f, 0f),
                new Color(1.0f, 0.494f, 0.141f, 1f), intensity: 185f, range: 19f, spotAngle: 58f, innerAngle: 28f,
                shadows: LightShadows.None, useColorTemp: false, colorTempK: 3200f);
            sb.AppendLine($"3PointRig: Key={keySpot.name}(Pitch={keySpot.transform.eulerAngles.x:F1}°, {keySpot.colorTemperature}K, Int={keySpot.intensity}), RimBlue=#{ColorUtility.ToHtmlStringRGB(rimBlue.color)}(Int={rimBlue.intensity}), RimOrange=#{ColorUtility.ToHtmlStringRGB(rimOrange.color)}(Int={rimOrange.intensity})");

            // 2. Main Camera (HDR + PostProcessing + SMAA High)
            Camera cam = Camera.main;
            if (cam == null)
            {
                var cams = Object.FindObjectsByType<Camera>();
                if (cams.Length > 0) cam = cams[0];
            }
            if (cam != null)
            {
                cam.allowHDR = true;
                var camData = cam.GetComponent<UniversalAdditionalCameraData>();
                if (camData == null) camData = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                camData.renderPostProcessing = true;
                camData.volumeLayerMask = ~0;
                camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                camData.antialiasingQuality = AntialiasingQuality.High;
                EditorUtility.SetDirty(cam);
                EditorUtility.SetDirty(camData);
                sb.AppendLine($"MainCamera ({cam.name}): HDR={cam.allowHDR}, PostFX={camData.renderPostProcessing}, AA={camData.antialiasing}/{camData.antialiasingQuality}");
            }

            // 3. Global Volume -> saved ArenaPostProcessProfile.asset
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
                var go = new GameObject("Global Volume");
                globalVol = go.AddComponent<Volume>();
                globalVol.isGlobal = true;
            }
            globalVol.enabled = true;
            globalVol.isGlobal = true;
            globalVol.sharedProfile = profile;
            EditorUtility.SetDirty(globalVol);
            sb.AppendLine($"GlobalVolume ({globalVol.name}): sharedProfile={globalVol.sharedProfile?.name}, Comps={globalVol.sharedProfile?.components.Count}");

            // 4. Atmosphere — "Đêm trăng u tối" (Dark Moonlit Industrial Night)
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ArenaEnvironmentBuilder.MoonlitSkyColor;
            RenderSettings.ambientEquatorColor = ArenaEnvironmentBuilder.MoonlitEquatorColor;
            RenderSettings.ambientGroundColor = ArenaEnvironmentBuilder.MoonlitGroundColor;
            RenderSettings.ambientIntensity = 1.0f;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = ArenaEnvironmentBuilder.MoonlitEquatorColor;
            RenderSettings.fogDensity = ArenaEnvironmentBuilder.MoonlitFogDensity;
            sb.AppendLine($"Atmosphere: Ambient=Trilight (#18263C/#111B2B/#0A0D13), Fog={RenderSettings.fogMode} #111B2B density={RenderSettings.fogDensity}");

            // 5. Light Probe Group (5 x 3 x 5 = 75 probes covering full fighter ring volume)
            GameObject lpGo = GameObject.Find("ArenaLightProbes");
            if (lpGo == null) lpGo = new GameObject("ArenaLightProbes");
            lpGo.transform.position = Vector3.zero;
            lpGo.transform.rotation = Quaternion.identity;
            var lpg = lpGo.GetComponent<LightProbeGroup>();
            if (lpg == null) lpg = lpGo.AddComponent<LightProbeGroup>();

            var positions = new List<Vector3>(75);
            float[] xzSteps = { -4.4f, -2.2f, 0f, 2.2f, 4.4f };
            float[] ySteps = { 0.25f, 1.35f, 2.55f };
            for (int iy = 0; iy < ySteps.Length; iy++)
            {
                for (int ix = 0; ix < xzSteps.Length; ix++)
                {
                    for (int iz = 0; iz < xzSteps.Length; iz++)
                    {
                        positions.Add(new Vector3(xzSteps[ix], ySteps[iy], xzSteps[iz]));
                    }
                }
            }
            lpg.probePositions = positions.ToArray();
            EditorUtility.SetDirty(lpg);
            sb.AppendLine($"LightProbeGroup (ArenaLightProbes): Probes={lpg.probePositions.Length}");

            // 6. Dual Box-Projected HDR Reflection Probes (512px Center Metallic + Low Floor/Oil)
            var centerProbe = CreateOrUpdateSceneReflectionProbe(
                "RingCenterMetalReflectionProbe",
                new Vector3(0f, 1.75f, 0f),
                new Vector3(11.5f, 6.5f, 11.5f),
                1.15f,
                resolution: 512);
            var floorProbe = CreateOrUpdateSceneReflectionProbe(
                "RingFloorOilReflectionProbe",
                new Vector3(0f, 0.45f, 0f),
                new Vector3(9.2f, 2.4f, 9.2f),
                1.15f,
                resolution: 256);
            sb.AppendLine($"ReflectionProbes: {centerProbe.name} (box={centerProbe.size}, res={centerProbe.resolution}, HDR={centerProbe.hdr}, mode={centerProbe.mode}/{centerProbe.refreshMode}), {floorProbe.name} (box={floorProbe.size}, res={floorProbe.resolution}, HDR={floorProbe.hdr})");
        }

        private static Light CreateOrUpdateSceneSpotLight(string name, Vector3 pos, Vector3 target, Color color,
            float intensity, float range, float spotAngle, float innerAngle, LightShadows shadows, bool useColorTemp, float colorTempK)
        {
            GameObject go = GameObject.Find(name);
            if (go == null) go = new GameObject(name);
            go.transform.position = pos;
            go.transform.LookAt(target);

            var l = go.GetComponent<Light>();
            if (l == null) l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.spotAngle = spotAngle;
            l.innerSpotAngle = innerAngle;
            l.shadows = shadows;
            l.useColorTemperature = useColorTemp;
            if (useColorTemp) l.colorTemperature = colorTempK;
            if (shadows != LightShadows.None)
            {
                l.shadowStrength = 0.85f;
                var ld = go.GetComponent<UniversalAdditionalLightData>();
                if (ld == null) ld = go.AddComponent<UniversalAdditionalLightData>();
                ld.usePipelineSettings = true;
                EditorUtility.SetDirty(ld);
            }
            EditorUtility.SetDirty(l);
            return l;
        }

        private static ReflectionProbe CreateOrUpdateSceneReflectionProbe(string name, Vector3 pos, Vector3 boxSize, float intensity, int resolution)
        {
            GameObject go = GameObject.Find(name);
            if (go == null) go = new GameObject(name);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.identity;

            var probe = go.GetComponent<ReflectionProbe>();
            if (probe == null) probe = go.AddComponent<ReflectionProbe>();

            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            probe.boxProjection = true;
            probe.size = boxSize;
            probe.resolution = resolution;
            probe.hdr = true;
            probe.intensity = intensity;
            probe.nearClipPlane = 0.2f;
            probe.farClipPlane = 38f;
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = ArenaEnvironmentBuilder.MoonlitEquatorColor;
            EditorUtility.SetDirty(probe);
            return probe;
        }

        private static void SetIntProp(SerializedObject so, string propName, int value)
        {
            var p = so.FindProperty(propName);
            if (p != null) p.intValue = value;
        }

        private static int GetIntProp(SerializedObject so, string propName, int fallback)
        {
            var p = so.FindProperty(propName);
            return p != null ? p.intValue : fallback;
        }

        private static void SetFloatProp(SerializedObject so, string propName, float value)
        {
            var p = so.FindProperty(propName);
            if (p != null) p.floatValue = value;
        }

        private static void SetBoolProp(SerializedObject so, string propName, bool value)
        {
            var p = so.FindProperty(propName);
            if (p != null) p.boolValue = value;
        }

        private static void SetVector3Prop(SerializedObject so, string propName, Vector3 value)
        {
            var p = so.FindProperty(propName);
            if (p != null) p.vector3Value = value;
        }

        private static void SetChildFloat(SerializedProperty parent, string childName, float value)
        {
            var c = parent.FindPropertyRelative(childName);
            if (c != null) c.floatValue = value;
        }
    }
}
#endif

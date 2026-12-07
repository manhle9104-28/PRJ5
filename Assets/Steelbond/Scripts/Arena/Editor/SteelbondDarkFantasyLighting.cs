#if UNITY_EDITOR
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
    /// Wave 9 Photorealistic Dark Fantasy Unity 6 URP setup:
    /// - Imports 2K Blender 5.3 DarkFantasy_MonolithPillar.fbx + OpenGL Normal + RGBA MaskMap into URP/Lit
    /// - Places 4 carved monolith pillars flanking the 4 outer ring corners
    /// - Configures low raking 25° / -42° 5000K Directional Sun (intensity 2.8) + 4096 150m 4-cascade High Soft Shadows
    /// - Enables Unity 6 Adaptive Probe Volumes (APV) + places ArenaAdaptiveProbeVolume
    /// - Sets SSAO to High Quality (Intensity 1.2, Radius 0.4)
    /// - Configures cold blue-grey Exp2 Fog (#1B2634, d=0.011) + ACES / ColorAdj (+0.1 / +18 / -5) / Bloom (0.25 / 1.2) / Bokeh DoF
    /// </summary>
    public static class SteelbondDarkFantasyLighting
    {
        private const string ScenePath = "Assets/Steelbond/Scenes/SteelbondArena.unity";
        private const string ProfileAssetPath = "Assets/Steelbond/Settings/ArenaPostProcessProfile.asset";
        private const string FbxAssetPath = "Assets/Steelbond/Models/DarkFantasy/DarkFantasy_MonolithPillar.fbx";
        private const string AlbedoPath = "Assets/Steelbond/Models/DarkFantasy/Textures/DarkFantasy_Albedo.png";
        private const string NormalPath = "Assets/Steelbond/Models/DarkFantasy/Textures/DarkFantasy_Normal_OpenGL.png";
        private const string MaskPath = "Assets/Steelbond/Models/DarkFantasy/Textures/DarkFantasy_MaskMap.png";
        private const string MonolithMatPath = "Assets/Steelbond/Materials/Mat_DarkFantasy_Monolith.mat";

        [MenuItem("Steelbond/Lighting/Apply Wave 14 Wukong Lighting & 60FPS URP")]
        public static void ApplyAllMenu()
        {
            Debug.Log("[SteelbondDarkFantasyLighting]\n" + ApplyAll());
        }

        public static string ApplyAll()
        {
            var sb = new StringBuilder();

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || activeScene.path != ScenePath)
            {
                if (System.IO.File.Exists(ScenePath))
                    activeScene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            // 1. Import 2K Dark Fantasy textures & FBX + build Mat_DarkFantasy_Monolith.mat
            Material monolithMat = ImportAndBuildMonolithMaterial(sb);

            // 2. Place 4 Dark Fantasy Monolith Pillars flanking the 4 outer ring corners
            PlaceFourMonolithPillars(monolithMat, sb);

            // 3. Configure URP Asset (4096, 150m, 4 Cascades [0.05/0.15/0.40], Soft High, APV) & SSAO High (1.2 / 0.4)
            ConfigureUrpApvAndSsaoHigh(sb);

            // 4. Rebuild ArenaPostProcessProfile.asset (ACES, ColorAdj +0.1/+18/-5, Bloom 0.25/1.2, Bokeh DoF, Vignette 0.22)
            VolumeProfile profile = RebuildDarkFantasyPostProfile(sb);

            // 5. Configure Scene Directional Sun (25°/-42°, 2.8, 5000K), APV ProbeVolume, Fog (#1B2634 d=0.011), Camera & Arena
            ConfigureDarkFantasyScene(profile, sb);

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
            sb.AppendLine("Wave 9 Dark Fantasy Scene & Assets Saved Cleanly.");
            return sb.ToString();
        }

        private static Material ImportAndBuildMonolithMaterial(StringBuilder sb)
        {
            ConfigureTextureImporter(AlbedoPath, isNormal: false, isSrgb: true);
            ConfigureTextureImporter(NormalPath, isNormal: true, isSrgb: false);
            ConfigureTextureImporter(MaskPath, isNormal: false, isSrgb: false);

            var fbxImp = AssetImporter.GetAtPath(FbxAssetPath) as ModelImporter;
            if (fbxImp != null)
            {
                fbxImp.isReadable = true;
                fbxImp.importNormals = ModelImporterNormals.Import;
                fbxImp.importTangents = ModelImporterTangents.CalculateMikk;
                fbxImp.materialImportMode = ModelImporterMaterialImportMode.None;
                fbxImp.SaveAndReimport();
            }

            var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(AlbedoPath);
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath);
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(MaskPath);

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MonolithMatPath);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, MonolithMatPath);
            }
            else
            {
                mat.shader = urpLit;
            }

            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", albedo);
            if (normal != null)
            {
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 1.15f);
            }
            if (mask != null)
            {
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetTexture("_MetallicGlossMap", mask);
                mat.SetFloat("_Smoothness", 0.88f);
                mat.SetTexture("_OcclusionMap", mask);
                mat.SetFloat("_OcclusionStrength", 0.90f);
            }
            EditorUtility.SetDirty(mat);
            sb.AppendLine($"MonolithMaterial ({MonolithMatPath}): Albedo={(albedo != null ? albedo.width + "px" : "null")}, Normal={(normal != null ? normal.width + "px" : "null")}, MaskMap={(mask != null ? mask.width + "px" : "null")}");
            return mat;
        }

        private static void ConfigureTextureImporter(string path, bool isNormal, bool isSrgb)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            ti.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = isSrgb;
            ti.maxTextureSize = 2048;
            ti.anisoLevel = 8;
            ti.SaveAndReimport();
        }

        private static void PlaceFourMonolithPillars(Material monolithMat, StringBuilder sb)
        {
            var fbxGo = AssetDatabase.LoadAssetAtPath<GameObject>(FbxAssetPath);
            if (fbxGo == null)
            {
                sb.AppendLine("WARN: DarkFantasy_MonolithPillar.fbx not found yet!");
                return;
            }

            Mesh monolithMesh = null;
            var subAssets = AssetDatabase.LoadAllAssetsAtPath(FbxAssetPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is Mesh m) { monolithMesh = m; break; }
            }

            GameObject container = GameObject.Find("DarkFantasy_MonolithPillars");
            if (container != null) Object.DestroyImmediate(container);
            container = new GameObject("DarkFantasy_MonolithPillars");

            Vector3[] corners =
            {
                new Vector3(-5.2f, -0.75f, -5.2f),
                new Vector3( 5.2f, -0.75f, -5.2f),
                new Vector3( 5.2f, -0.75f,  5.2f),
                new Vector3(-5.2f, -0.75f,  5.2f)
            };

            for (int i = 0; i < corners.Length; i++)
            {
                var pillar = new GameObject($"DarkFantasy_MonolithPillar_{i}");
                pillar.transform.SetParent(container.transform, false);
                pillar.transform.position = corners[i];
                // Face inward toward ring center so draped battle-banner hangs toward the arena
                Vector3 toCenter = new Vector3(-corners[i].x, 0f, -corners[i].z).normalized;
                pillar.transform.rotation = Quaternion.LookRotation(toCenter, Vector3.up);
                pillar.transform.localScale = Vector3.one;

                var mf = pillar.AddComponent<MeshFilter>();
                mf.sharedMesh = monolithMesh;
                var mr = pillar.AddComponent<MeshRenderer>();
                int subMeshCount = monolithMesh != null ? Mathf.Max(1, monolithMesh.subMeshCount) : 1;
                var mats = new Material[subMeshCount];
                for (int s = 0; s < subMeshCount; s++) mats[s] = monolithMat;
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
            }

            int tris = monolithMesh != null ? monolithMesh.triangles.Length / 3 : 0;
            sb.AppendLine($"MonolithPillars: Placed=4 at (+/-5.2, -0.75, +/-5.2), MeshTris={tris}, SubMeshes={(monolithMesh != null ? monolithMesh.subMeshCount : 0)}");
        }

        private static void ConfigureUrpApvAndSsaoHigh(StringBuilder sb)
        {
            UniversalRenderPipelineAsset urpAsset = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            if (urpAsset == null) urpAsset = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (urpAsset == null) return;

            urpAsset.supportsHDR = true;
            urpAsset.msaaSampleCount = 4;
            urpAsset.supportsCameraOpaqueTexture = false;
            urpAsset.shadowDistance = 55f;
            urpAsset.shadowCascadeCount = 4;
            urpAsset.cascade4Split = new Vector3(0.07f, 0.20f, 0.46f);
            urpAsset.shadowDepthBias = 0.22f;
            urpAsset.shadowNormalBias = 0.28f;

            var so = new SerializedObject(urpAsset);
            SetInt(so, "m_MainLightShadowmapResolution", 4096);
            SetInt(so, "m_AdditionalLightsShadowmapResolution", 2048);
            SetFloat(so, "m_ShadowDistance", 55f);
            SetInt(so, "m_ShadowCascadeCount", 4);
            SetVec3(so, "m_Cascade4Split", new Vector3(0.07f, 0.20f, 0.46f));
            SetInt(so, "m_SoftShadowQuality", 3); // High
            SetFloat(so, "m_ShadowDepthBias", 0.22f);
            SetFloat(so, "m_ShadowNormalBias", 0.28f);
            // Enable Unity 6 Adaptive Probe Volumes (LightProbeSystem.ProbeVolumes = 1)
            SetInt(so, "m_LightProbeSystem", 1);
            SetInt(so, "m_ProbeVolumeSHBands", 1);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urpAsset);

            var lpProp = so.FindProperty("m_LightProbeSystem");
            var softProp = so.FindProperty("m_SoftShadowQuality");
            sb.AppendLine($"URP6 Asset (60FPS): MainShadow=4096, Dist={urpAsset.shadowDistance}m, Cascades={urpAsset.shadowCascadeCount}, Splits={urpAsset.cascade4Split}, SoftQuality={(softProp != null ? softProp.intValue.ToString() : "n/a")}, DepthBias={urpAsset.shadowDepthBias}, NormalBias={urpAsset.shadowNormalBias}, MSAA={urpAsset.msaaSampleCount}x, OpaqueTex={urpAsset.supportsCameraOpaqueTexture}, APV={(lpProp != null && lpProp.intValue == 1)}");

            // High-Definition 60FPS SSAO (Half-Res bilateral blur, Intensity 1.25, Radius 0.38)
            var rendererListProp = so.FindProperty("m_RendererDataList");
            if (rendererListProp != null && rendererListProp.isArray)
            {
                for (int i = 0; i < rendererListProp.arraySize; i++)
                {
                    var rd = rendererListProp.GetArrayElementAtIndex(i).objectReferenceValue as ScriptableRendererData;
                    if (rd == null) continue;
                    foreach (var feat in rd.rendererFeatures)
                    {
                        if (feat == null || !feat.GetType().Name.Contains("ScreenSpaceAmbientOcclusion")) continue;
                        feat.SetActive(true);
                        var fSo = new SerializedObject(feat);
                        var settings = fSo.FindProperty("m_Settings");
                        if (settings != null)
                        {
                            var samples = settings.FindPropertyRelative("Samples");
                            if (samples != null && samples.propertyType == SerializedPropertyType.Enum)
                            {
                                for (int e = 0; e < samples.enumNames.Length; e++)
                                {
                                    if (samples.enumNames[e].Equals("Medium", System.StringComparison.OrdinalIgnoreCase))
                                    {
                                        samples.enumValueIndex = e;
                                        break;
                                    }
                                }
                            }
                            var downsample = settings.FindPropertyRelative("Downsample");
                            if (downsample != null) downsample.boolValue = true;
                            SetRelFloat(settings, "Intensity", 1.25f);
                            SetRelFloat(settings, "Radius", 0.38f);
                            SetRelFloat(settings, "DirectLightingStrength", 0.18f);
                            fSo.ApplyModifiedPropertiesWithoutUndo();
                        }
                        EditorUtility.SetDirty(feat);
                        EditorUtility.SetDirty(rd);
                        sb.AppendLine($"SSAO ({rd.name}): Active=True, Downsample=True, Samples=Medium, Intensity=1.25, Radius=0.38");
                    }
                }
            }
        }

        private static VolumeProfile RebuildDarkFantasyPostProfile(StringBuilder sb)
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfileAssetPath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfileAssetPath);
            }

            var subAssets = AssetDatabase.LoadAllAssetRepresentationsAtPath(ProfileAssetPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] != null && subAssets[i] != profile)
                    Object.DestroyImmediate(subAssets[i], allowDestroyingAssets: true);
            }
            profile.components.Clear();

            var tm = AddComp<Tonemapping>(profile);
            tm.mode.overrideState = true;
            tm.mode.value = TonemappingMode.ACES;

            var ca = AddComp<ColorAdjustments>(profile);
            ca.postExposure.overrideState = true;
            ca.postExposure.value = 0.15f;
            ca.contrast.overrideState = true;
            ca.contrast.value = 22f;
            ca.saturation.overrideState = true;
            ca.saturation.value = -4f;
            ca.colorFilter.overrideState = true;
            ca.colorFilter.value = new Color(0.97f, 0.99f, 1.0f, 1f);

            var split = AddComp<SplitToning>(profile);
            split.shadows.overrideState = true;
            split.shadows.value = new Color(0.43f, 0.54f, 0.66f, 1f); // cool slate-blue shadows (BMW Image 4)
            split.highlights.overrideState = true;
            split.highlights.value = new Color(1.0f, 0.91f, 0.78f, 1f); // warm sunlit daylight highlights
            split.balance.overrideState = true;
            split.balance.value = -10f;

            var bl = AddComp<Bloom>(profile);
            bl.intensity.overrideState = true;
            bl.intensity.value = 0.30f;
            bl.threshold.overrideState = true;
            bl.threshold.value = 1.05f;
            bl.scatter.overrideState = true;
            bl.scatter.value = 0.58f;
            bl.clamp.overrideState = true;
            bl.clamp.value = 3.0f;
            bl.highQualityFiltering.overrideState = true;
            bl.highQualityFiltering.value = true;

            var dof = AddComp<DepthOfField>(profile);
            dof.mode.overrideState = true;
            dof.mode.value = DepthOfFieldMode.Bokeh;
            dof.focusDistance.overrideState = true;
            dof.focusDistance.value = 4.6f;
            dof.focalLength.overrideState = true;
            dof.focalLength.value = 34f;
            dof.aperture.overrideState = true;
            dof.aperture.value = 8.0f;

            var vg = AddComp<Vignette>(profile);
            vg.intensity.overrideState = true;
            vg.intensity.value = 0.24f;
            vg.smoothness.overrideState = true;
            vg.smoothness.value = 0.40f;
            vg.color.overrideState = true;
            vg.color.value = Color.black;

            var chr = AddComp<ChromaticAberration>(profile);
            chr.intensity.overrideState = true;
            chr.intensity.value = 0f;

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            sb.AppendLine($"PostProcessProfile (Wukong Filmic): Comps={profile.components.Count} (ACES, ColorAdj exp=0.15/con=22/sat=-4, SplitToning, Bloom 0.30/1.05, Bokeh DoF 4.6m/34mm/f8, Vig 0.24)");
            return profile;
        }

        private static T AddComp<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var c = ScriptableObject.CreateInstance<T>();
            c.name = typeof(T).Name;
            c.active = true;
            c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(c, profile);
            profile.components.Add(c);
            return c;
        }

        private static void ConfigureDarkFantasyScene(VolumeProfile profile, StringBuilder sb)
        {
            // 1. Directional Sun (25° pitch, -42° yaw, intensity 2.8, 5000K, Soft)
            Light dir = null;
            foreach (var l in Object.FindObjectsByType<Light>())
            {
                if (l != null && l.type == LightType.Directional) { dir = l; break; }
            }
            if (dir != null)
            {
                // Wave 14 Black Myth: Wukong dramatic diagonal split key shaft (32° pitch, -48° yaw, 5200K, high contrast)
                dir.transform.rotation = Quaternion.Euler(32f, -48f, 0f);
                dir.intensity = 3.25f;
                dir.useColorTemperature = true;
                dir.colorTemperature = 5200f;
                dir.color = Color.white;
                dir.shadows = LightShadows.Soft;
                dir.shadowStrength = 0.94f;
                var ld = dir.GetComponent<UniversalAdditionalLightData>() ?? dir.gameObject.AddComponent<UniversalAdditionalLightData>();
                ld.usePipelineSettings = true;
                EditorUtility.SetDirty(dir);
                EditorUtility.SetDirty(ld);
                sb.AppendLine($"DirectionalSun (Wukong Split Key): Rot={dir.transform.eulerAngles}, Int={dir.intensity}, Temp={dir.colorTemperature}K, ShadowStr={dir.shadowStrength}, Shadows={dir.shadows}");
            }

            // Ensure all scene ReflectionProbes use OnDemand/ViaScripting (ZERO per-frame cubemap cost for 60 FPS!)
            foreach (var rp in Object.FindObjectsByType<ReflectionProbe>())
            {
                if (rp == null) continue;
                rp.mode = ReflectionProbeMode.Realtime;
                rp.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                rp.boxProjection = true;
                rp.hdr = true;
                rp.RenderProbe();
                EditorUtility.SetDirty(rp);
            }

            // 2. Adaptive Probe Volume covering the arena (24x12x24m)
            GameObject apvGo = GameObject.Find("ArenaAdaptiveProbeVolume");
            if (apvGo == null) apvGo = new GameObject("ArenaAdaptiveProbeVolume");
            apvGo.transform.position = new Vector3(0f, 5.2f, 0f);
            apvGo.transform.rotation = Quaternion.identity;
            var pv = apvGo.GetComponent<ProbeVolume>() ?? apvGo.AddComponent<ProbeVolume>();
            pv.mode = ProbeVolume.Mode.Local;
            pv.size = new Vector3(24f, 12f, 24f);
            EditorUtility.SetDirty(pv);
            sb.AppendLine($"AdaptiveProbeVolume ({apvGo.name}): Mode={pv.mode}, Size={pv.size}");

            // 3. Global Volume -> saved profile
            foreach (var v in Object.FindObjectsByType<Volume>())
            {
                if (v != null && v.isGlobal)
                {
                    v.sharedProfile = profile;
                    v.enabled = true;
                    EditorUtility.SetDirty(v);
                    break;
                }
            }

            // 4. Cold blue-grey Exp2 Fog (#1B2634, density = 0.011) + dark fantasy Trilight Ambient
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ArenaEnvironmentBuilder.DarkFantasySkyColor;
            RenderSettings.ambientEquatorColor = ArenaEnvironmentBuilder.DarkFantasyFogColor;
            RenderSettings.ambientGroundColor = ArenaEnvironmentBuilder.DarkFantasyGroundColor;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = ArenaEnvironmentBuilder.DarkFantasyFogColor;
            RenderSettings.fogDensity = ArenaEnvironmentBuilder.DarkFantasyFogDensity;
            sb.AppendLine($"Atmosphere: Fog=Exp2 #{ColorUtility.ToHtmlStringRGB(RenderSettings.fogColor)} d={RenderSettings.fogDensity}");
        }

        private static void SetInt(SerializedObject so, string name, int v) { var p = so.FindProperty(name); if (p != null) p.intValue = v; }
        private static void SetFloat(SerializedObject so, string name, float v) { var p = so.FindProperty(name); if (p != null) p.floatValue = v; }
        private static void SetVec3(SerializedObject so, string name, Vector3 v) { var p = so.FindProperty(name); if (p != null) p.vector3Value = v; }
        private static void SetRelFloat(SerializedProperty parent, string name, float v) { var p = parent.FindPropertyRelative(name); if (p != null) p.floatValue = v; }
    }
}
#endif

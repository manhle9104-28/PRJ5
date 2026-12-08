using System.Collections;
using System.Collections.Generic;
using Steelbond.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Steelbond.Arena
{
    /// <summary>
    /// Procedurally constructs the moody Real-Steel underground/championship boxing arena:
    /// - 8.4m x 8.4m scuffed diamond-plate steel ring deck (top strictly at Y = 0.0f)
    /// - Bolted apron skirt, concrete pit floor (Y = -0.75f), 4 hydraulic stanchions, 3-tier steel cables
    /// - Crisp cutout metallic chain-link perimeter cage + heavy bolted steel I-beams &amp; overhead catwalk girders
    /// - Overhead 7.5m steel box-truss rig, hanging 4-sided glowing Jumbotron &amp; endzone scoreboards
    /// - Darkened tiered stadium stands with layered crowd silhouettes, cheering bokeh lights &amp; scrolling LED ribbon banners
    /// - 3-point Real-Steel sodium/cyan/amber lighting rig + dual-shell volumetric god-ray cones + ReflectionProbe
    /// - Live ArenaHazardMode switcher (Dry / OilSlick / Rain) subscribed to CombatEvents.OnArenaHazardChanged
    /// </summary>
    [DisallowMultipleComponent]
    public class ArenaEnvironmentBuilder : MonoBehaviour
    {
        public const float RingSize = 8.4f;
        public const float RingHalfSize = 4.2f;
        public const float DeckSurfaceY = 0.0f;
        public const float PitFloorY = -0.75f;
        public const float TrussHeightY = 7.5f;

        // Wave 14 Black Myth: Wukong Slate-Blue Atmospheric Depth palette shared with SteelbondDarkFantasyLighting
        public static readonly Color DarkFantasySkyColor = new Color(0.1059f, 0.1569f, 0.2235f, 1f);    // #1B2839
        public static readonly Color DarkFantasyFogColor = new Color(0.0863f, 0.1255f, 0.1725f, 1f);    // #16202C
        public static readonly Color DarkFantasyGroundColor = new Color(0.0353f, 0.0471f, 0.0667f, 1f); // #090C11
        public const float DarkFantasyFogDensity = 0.0125f;

        // Legacy aliases preserved for backwards compatibility with SteelbondUrpLightingOptimizer
        public static readonly Color MoonlitSkyColor = DarkFantasySkyColor;
        public static readonly Color MoonlitEquatorColor = DarkFantasyFogColor;
        public static readonly Color MoonlitGroundColor = DarkFantasyGroundColor;
        public const float MoonlitFogDensity = DarkFantasyFogDensity;

        private const string GeneratedRootName = "SteelbondArena_Generated";

        [Header("Build & Hazard Settings")]
        public bool BuildOnAwake = true;
        public ArenaHazardMode InitialHazardMode = ArenaHazardMode.Dry;
        public float LedBannerScrollSpeed = 0.028f;

        public ArenaHazardMode CurrentHazardMode { get; private set; } = ArenaHazardMode.Dry;
        public Transform GeneratedRoot => _arenaRoot;
        public ReflectionProbe ArenaReflectionProbe => _reflectionProbe;
        public int CombinedStaticBatchCount { get; private set; }
        public int MergedStaticRendererCount { get; private set; }

        private ArenaProceduralMaterials _materials;
        private Transform _arenaRoot;
        private Mesh _volumetricConeMesh;
        private Mesh _puddleQuadMesh;
        private GameObject _oilPuddleGroup;
        private ParticleSystem _dustMotesPs;
        private ParticleSystem _rainCurtainPs;
        private ParticleSystem _rainSplashPs;
        private ParticleSystem _floorMistPs;
        private ReflectionProbe _reflectionProbe;
        private ReflectionProbe _floorReflectionProbe;
        private Light _mainFillLight;
        private float _bannerScrollOffset;
        private readonly List<Light> _warmKeySpots = new List<Light>(2);
        private readonly List<Mesh> _combinedStaticMeshes = new List<Mesh>(16);
        private readonly List<Light> _cyanRimSpots = new List<Light>(2);
        private readonly List<Light> _amberCornerLights = new List<Light>(4);
        private readonly List<Mesh> _ownedMeshes = new List<Mesh>(8);

        private void Awake()
        {
            if (BuildOnAwake && _materials == null)
            {
                BuildArena();
            }
        }

        private void OnEnable()
        {
            CombatEvents.OnArenaHazardChanged += HandleArenaHazardChanged;
        }

        private void OnDisable()
        {
            CombatEvents.OnArenaHazardChanged -= HandleArenaHazardChanged;
        }

        private void Start()
        {
            if (_materials == null)
            {
                BuildArena();
            }

            if (Application.isPlaying)
            {
                StartCoroutine(DeferredReflectionBakeCoroutine());
            }
        }

        private void Update()
        {
            if (_materials == null || !Application.isPlaying) return;

            // Gently scroll the glowing stadium LED ribbon banners so the arena feels alive
            _bannerScrollOffset = (_bannerScrollOffset + Time.unscaledDeltaTime * LedBannerScrollSpeed) % 1f;
            if (_materials.LedBannerCircuitMaterial != null)
            {
                var offset = new Vector2(_bannerScrollOffset, 0f);
                _materials.LedBannerCircuitMaterial.SetTextureOffset("_BaseMap", offset);
                _materials.LedBannerCircuitMaterial.SetTextureOffset("_EmissionMap", offset);
            }
            if (_materials.LedBannerDivisionMaterial != null)
            {
                var offsetRev = new Vector2(-_bannerScrollOffset * 0.85f, 0f);
                _materials.LedBannerDivisionMaterial.SetTextureOffset("_BaseMap", offsetRev);
                _materials.LedBannerDivisionMaterial.SetTextureOffset("_EmissionMap", offsetRev);
            }
        }

        private void OnDestroy()
        {
            DisposeCombinedStaticMeshes();
            DisposeRuntimeResources();
        }

        /// <summary>
        /// Idempotently builds or rebuilds the complete Real-Steel arena hierarchy under this transform.
        /// Safe to call from Editor assembly scripts and at Play Mode startup.
        /// </summary>
        public void BuildArena()
        {
            ClearExistingArena();
            DisposeRuntimeResources();

            _materials = new ArenaProceduralMaterials();
            _volumetricConeMesh = CreateVolumetricConeMesh(0.28f, 2.55f, 7.8f, 28);
            _ownedMeshes.Add(_volumetricConeMesh);
            _puddleQuadMesh = CreateHorizontalQuadMesh();
            _ownedMeshes.Add(_puddleQuadMesh);

            var rootGo = new GameObject(GeneratedRootName);
            _arenaRoot = rootGo.transform;
            _arenaRoot.SetParent(transform, false);
            _arenaRoot.localPosition = Vector3.zero;
            _arenaRoot.localRotation = Quaternion.identity;

            ConfigureAtmosphereAndRenderSettings();
            BuildRingDeckAndApron();
            BuildConcretePitFloor();
            BuildCornerStanchionsAndCables();
            BuildOuterChainLinkCage();
            BuildOverheadTrussAndJumbotron();
            BuildTieredStadiumAndWalls();
            BuildCinematicLightingAndProbe();
            BuildOilSlickPuddles();
            BuildArenaHazardParticles();

            SetHazardMode(InitialHazardMode);
            OptimizeArenaShadowCasters();
            CombineStaticArenaMeshes();
            if (Application.isPlaying)
            {
                SteelbondPerformanceGovernor.EnsureExists();
                ArenaAtmosphereDirector.EnsureExists();
                Steelbond.Audio.ArenaMusicManager.EnsureExists();
            }
            RefreshReflectionProbe();
        }

        private void DisposeCombinedStaticMeshes()
        {
            for (int i = 0; i < _combinedStaticMeshes.Count; i++)
            {
                var m = _combinedStaticMeshes[i];
                if (m == null) continue;
                if (Application.isPlaying) Destroy(m);
                else DestroyImmediate(m);
            }
            _combinedStaticMeshes.Clear();
        }

        /// <summary>
        /// Wave 18 (60+ FPS Draw-Call Optimization): groups all static non-animated visual arena
        /// MeshFilters by (Material, ShadowCastingMode, ReceiveShadows) and combines them via
        /// Mesh.CombineMeshes(..., true, true) into ~10-15 combined static meshes, slashing 300-500+
        /// static draw calls with zero visual change while leaving animated cables, oil puddles,
        /// LED banners, Jumbotron, volumetric cones, and colliders completely untouched.
        /// </summary>
        private void CombineStaticArenaMeshes()
        {
            DisposeCombinedStaticMeshes();
            if (_arenaRoot == null) return;

            var buckets = new Dictionary<(Material mat, ShadowCastingMode shadow, bool recv), List<MeshFilter>>(24);

            var filters = _arenaRoot.GetComponentsInChildren<MeshFilter>(includeInactive: false);
            for (int i = 0; i < filters.Length; i++)
            {
                var mf = filters[i];
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled || mr.sharedMaterial == null) continue;

                // Skip objects with active colliders or dynamic/animated components
                var col = mf.GetComponent<Collider>();
                if (col != null && col.enabled) continue;
                string n = mf.gameObject.name;
                if (n.StartsWith("SteelCable_") || n.StartsWith("CableSpacer_")
                    || n.StartsWith("OilPuddle_") || n.StartsWith("LedBanner")
                    || n.Contains("Jumbotron") || n.Contains("GodRay")
                    || n.Contains("MistShaft") || n.Contains("Volumetric")
                    || n.Contains("RingDeck"))
                    continue;

                var key = (mr.sharedMaterial, mr.shadowCastingMode, mr.receiveShadows);
                if (!buckets.TryGetValue(key, out var list))
                {
                    list = new List<MeshFilter>(32);
                    buckets[key] = list;
                }
                list.Add(mf);
            }

            var combinedGroup = CreateGroup("ArenaStaticCombined", _arenaRoot);
            Matrix4x4 groupWorldToLocal = combinedGroup.worldToLocalMatrix;
            int batchIdx = 0;
            int mergedCount = 0;

            foreach (var kv in buckets)
            {
                var list = kv.Value;
                if (list.Count < 2) continue;

                var instances = new CombineInstance[list.Count];
                for (int i = 0; i < list.Count; i++)
                {
                    instances[i] = new CombineInstance
                    {
                        mesh = list[i].sharedMesh,
                        transform = groupWorldToLocal * list[i].transform.localToWorldMatrix
                    };
                }

                var combinedMesh = new Mesh
                {
                    name = $"ArenaCombined_{batchIdx}_{kv.Key.mat.name}",
                    indexFormat = IndexFormat.UInt32
                };
                combinedMesh.CombineMeshes(instances, mergeSubMeshes: true, useMatrices: true);
                combinedMesh.RecalculateBounds();
                _combinedStaticMeshes.Add(combinedMesh);

                var go = new GameObject($"CombinedStaticBatch_{batchIdx}");
                go.transform.SetParent(combinedGroup, false);
                var cmf = go.AddComponent<MeshFilter>();
                cmf.sharedMesh = combinedMesh;
                var cmr = go.AddComponent<MeshRenderer>();
                cmr.sharedMaterial = kv.Key.mat;
                cmr.shadowCastingMode = kv.Key.shadow;
                cmr.receiveShadows = kv.Key.recv;

                // Disable merged source renderers cleanly (preserving hierarchy if any lights/children hang beneath)
                for (int i = 0; i < list.Count; i++)
                {
                    var srcRend = list[i].GetComponent<MeshRenderer>();
                    if (srcRend != null) srcRend.enabled = false;
                }
                mergedCount += list.Count;
                batchIdx++;
            }

            CombinedStaticBatchCount = batchIdx;
            MergedStaticRendererCount = mergedCount;
        }

        /// <summary>
        /// Wave 14 Iter 2 (60 FPS P95 <= 16.6ms): disables ShadowCastingMode on all background
        /// stadium trusses, distant seating/crowd props, chain-link cage walls, LED billboards,
        /// volumetric cones, turnbuckles/small bolts, and floor decals — preserving ShadowCastingMode.On
        /// strictly for primary foreground shadow-casters (the 4 corner stanchion MainColumns).
        /// </summary>
        private void OptimizeArenaShadowCasters()
        {
            if (_arenaRoot == null) return;
            var renderers = _arenaRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                bool keepShadow = r.name == "MainColumn";
                r.shadowCastingMode = keepShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
        }

        /// <summary>
        /// Switches the live arena deck surface, puddles, rain curtain, floor mist, dust motes,
        /// and updates the ring ReflectionProbe.
        /// </summary>
        public void SetHazardMode(ArenaHazardMode mode)
        {
            CurrentHazardMode = mode;
            if (_materials == null) return;

            var deckMat = _materials.RingDeckMaterial;
            switch (mode)
            {
                case ArenaHazardMode.Dry:
                    if (deckMat != null)
                    {
                        deckMat.SetColor("_BaseColor", new Color(0.92f, 0.94f, 0.98f, 1f));
                        deckMat.SetFloat("_Smoothness", 0.78f);
                        deckMat.SetFloat("_BumpScale", 0.85f);
                    }
                    SetActiveSafe(_oilPuddleGroup, false);
                    SetParticleEmission(_dustMotesPs, true);
                    SetParticleEmission(_rainCurtainPs, false);
                    SetParticleEmission(_rainSplashPs, false);
                    SetParticleEmission(_floorMistPs, false);
                    RenderSettings.fog = true;
                    RenderSettings.fogMode = FogMode.ExponentialSquared;
                    RenderSettings.fogDensity = MoonlitFogDensity;
                    RenderSettings.fogColor = MoonlitEquatorColor;
                    break;

                case ArenaHazardMode.OilSlick:
                    if (deckMat != null)
                    {
                        deckMat.SetColor("_BaseColor", new Color(0.62f, 0.68f, 0.78f, 1f));
                        deckMat.SetFloat("_Smoothness", 0.90f);
                        deckMat.SetFloat("_BumpScale", 0.60f);
                    }
                    SetActiveSafe(_oilPuddleGroup, true);
                    SetParticleEmission(_dustMotesPs, true);
                    SetParticleEmission(_rainCurtainPs, false);
                    SetParticleEmission(_rainSplashPs, false);
                    SetParticleEmission(_floorMistPs, false);
                    RenderSettings.fog = true;
                    RenderSettings.fogMode = FogMode.ExponentialSquared;
                    RenderSettings.fogDensity = MoonlitFogDensity + 0.001f;
                    RenderSettings.fogColor = MoonlitEquatorColor;
                    break;

                case ArenaHazardMode.Rain:
                    if (deckMat != null)
                    {
                        deckMat.SetColor("_BaseColor", new Color(0.58f, 0.66f, 0.78f, 1f));
                        deckMat.SetFloat("_Smoothness", 0.94f);
                        deckMat.SetFloat("_BumpScale", 0.68f);
                    }
                    SetActiveSafe(_oilPuddleGroup, false);
                    SetParticleEmission(_dustMotesPs, false);
                    SetParticleEmission(_rainCurtainPs, true);
                    SetParticleEmission(_rainSplashPs, true);
                    SetParticleEmission(_floorMistPs, true);
                    RenderSettings.fog = true;
                    RenderSettings.fogMode = FogMode.ExponentialSquared;
                    RenderSettings.fogDensity = 0.017f;
                    RenderSettings.fogColor = new Color(0.074f, 0.122f, 0.196f, 1f);
                    break;
            }

            RefreshReflectionProbe();
        }

        public void RefreshReflectionProbe()
        {
            if (_reflectionProbe != null && _reflectionProbe.isActiveAndEnabled)
            {
                _reflectionProbe.RenderProbe();
            }
            if (_floorReflectionProbe != null && _floorReflectionProbe.isActiveAndEnabled)
            {
                _floorReflectionProbe.RenderProbe();
            }
        }

        private void HandleArenaHazardChanged(ArenaHazardMode mode)
        {
            SetHazardMode(mode);
        }

        private IEnumerator DeferredReflectionBakeCoroutine()
        {
            yield return null;
            yield return null;
            RefreshReflectionProbe();
        }

        private void ClearExistingArena()
        {
            _warmKeySpots.Clear();
            _cyanRimSpots.Clear();
            _amberCornerLights.Clear();
            _oilPuddleGroup = null;
            _dustMotesPs = null;
            _rainCurtainPs = null;
            _rainSplashPs = null;
            _floorMistPs = null;
            _reflectionProbe = null;
            _floorReflectionProbe = null;

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child.name == GeneratedRootName)
                {
                    if (Application.isPlaying)
                        Destroy(child.gameObject);
                    else
                        DestroyImmediate(child.gameObject);
                }
            }
            _arenaRoot = null;
        }

        private void DisposeRuntimeResources()
        {
            if (_materials != null)
            {
                _materials.Dispose();
                _materials = null;
            }

            for (int i = 0; i < _ownedMeshes.Count; i++)
            {
                if (_ownedMeshes[i] == null) continue;
                if (Application.isPlaying)
                    Destroy(_ownedMeshes[i]);
                else
                    DestroyImmediate(_ownedMeshes[i]);
            }
            _ownedMeshes.Clear();
        }

        private void ConfigureAtmosphereAndRenderSettings()
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            // "Đêm trăng u tối" (Dark Moonlit Industrial Night) 3-color Trilight Gradient
            RenderSettings.ambientSkyColor = MoonlitSkyColor;
            RenderSettings.ambientEquatorColor = MoonlitEquatorColor;
            RenderSettings.ambientGroundColor = MoonlitGroundColor;
            RenderSettings.ambientIntensity = 1.0f;

            // Exponential Squared fog matched identically to Equator/Horizon (#111B2B)
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = MoonlitEquatorColor;
            RenderSettings.fogDensity = MoonlitFogDensity;
        }

        private void BuildRingDeckAndApron()
        {
            var group = CreateGroup("RingDeck", _arenaRoot);

            // Primary 8.4m x 8.4m diamond-plate steel deck — top surface strictly at Y = 0.000f
            float deckThickness = 0.75f;
            var deck = CreateBox("SteelDiamondPlateDeck", group,
                new Vector3(0f, DeckSurfaceY - deckThickness * 0.5f, 0f),
                new Vector3(RingSize, deckThickness, RingSize),
                _materials.RingDeckMaterial,
                withCollider: true);
            deck.isStatic = false;

            // Painted center battle circle & corner markings overlay cleanly at Y = 0.003f
            var markingsGo = new GameObject("RingDeckMarkings");
            markingsGo.transform.SetParent(group, false);
            markingsGo.transform.localPosition = new Vector3(0f, 0.003f, 0f);
            markingsGo.transform.localScale = new Vector3(RingSize - 0.16f, 1f, RingSize - 0.16f);
            var mf = markingsGo.AddComponent<MeshFilter>();
            mf.sharedMesh = _puddleQuadMesh;
            var mr = markingsGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _materials.RingMarkingsMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;

            // Steel bolted apron skirt wrapping all 4 edges (Y = 0..-0.75m)
            float apronOut = RingHalfSize + 0.14f;
            float apronLen = RingSize + 0.36f;
            for (int side = 0; side < 4; side++)
            {
                float angle = side * 90f;
                var sideRoot = CreateGroup($"ApronSide_{side}", group);
                sideRoot.localRotation = Quaternion.Euler(0f, angle, 0f);

                CreateBox("HazardLip", sideRoot,
                    new Vector3(0f, -0.055f, apronOut),
                    new Vector3(apronLen, 0.11f, 0.14f),
                    _materials.HazardStripeMaterial, false);

                CreateBox("SteelSkirt", sideRoot,
                    new Vector3(0f, -0.43f, apronOut + 0.03f),
                    new Vector3(apronLen, 0.64f, 0.18f),
                    _materials.DarkSteelMaterial, true);

                CreateBox("UnderGlowStrip", sideRoot,
                    new Vector3(0f, -0.68f, apronOut + 0.125f),
                    new Vector3(RingSize - 1.2f, 0.045f, 0.03f),
                    _materials.EmissiveAmberMaterial, false, castShadows: false);

                for (int r = -3; r <= 3; r++)
                {
                    CreateBox($"GussetRib_{r}", sideRoot,
                        new Vector3(r * 1.15f, -0.40f, apronOut + 0.135f),
                        new Vector3(0.14f, 0.56f, 0.08f),
                        _materials.BrushedSteelMaterial, false);
                }
            }

            // Corner steel access steps
            for (int s = -1; s <= 1; s += 2)
            {
                for (int step = 0; step < 3; step++)
                {
                    float sy = PitFloorY + 0.12f + step * 0.22f;
                    float sz = s * (RingHalfSize + 0.95f - step * 0.28f);
                    CreateBox($"CornerStep_{s}_{step}", group,
                        new Vector3(s * 2.2f, sy, sz),
                        new Vector3(1.1f, 0.12f, 0.34f),
                        _materials.BrushedSteelMaterial, false);
                }
            }
        }

        private void BuildConcretePitFloor()
        {
            var group = CreateGroup("UndergroundPitFloor", _arenaRoot);

            CreateBox("ConcreteFloorSlab", group,
                new Vector3(0f, PitFloorY - 0.25f, 0f),
                new Vector3(48f, 0.5f, 48f),
                _materials.ConcreteFloorMaterial,
                withCollider: true);

            float grateOffset = RingHalfSize + 1.15f;
            for (int side = 0; side < 4; side++)
            {
                var sideRoot = CreateGroup($"PitGrateSide_{side}", group);
                sideRoot.localRotation = Quaternion.Euler(0f, side * 90f, 0f);
                CreateBox("DrainGrateStrip", sideRoot,
                    new Vector3(0f, PitFloorY + 0.015f, grateOffset),
                    new Vector3(RingSize + 1.6f, 0.03f, 0.85f),
                    _materials.DarkSteelMaterial, false, castShadows: false);
            }
        }

        private void BuildCornerStanchionsAndCables()
        {
            var group = CreateGroup("RingStanchionsAndCables", _arenaRoot);
            float c = RingHalfSize - 0.12f; // 4.08m
            Vector3[] corners =
            {
                new Vector3(-c, 0f, -c),
                new Vector3( c, 0f, -c),
                new Vector3( c, 0f,  c),
                new Vector3(-c, 0f,  c)
            };

            float[] ropeHeights = { 0.65f, 1.20f, 1.75f };

            for (int i = 0; i < 4; i++)
            {
                Vector3 pos = corners[i];
                var postRoot = CreateGroup($"CornerStanchion_{i}", group);
                postRoot.localPosition = pos;

                CreateBox("BaseFlange", postRoot,
                    new Vector3(0f, 0.06f, 0f),
                    new Vector3(0.46f, 0.12f, 0.46f),
                    _materials.BrushedSteelMaterial, false);

                CreateBox("MainColumn", postRoot,
                    new Vector3(0f, 0.78f, 0f),
                    new Vector3(0.24f, 3.06f, 0.24f),
                    _materials.DarkSteelMaterial, true);

                CreateBox("HazardCollarLow", postRoot,
                    new Vector3(0f, 0.42f, 0f),
                    new Vector3(0.28f, 0.28f, 0.28f),
                    _materials.HazardStripeMaterial, false);
                CreateBox("HazardCollarHigh", postRoot,
                    new Vector3(0f, 1.98f, 0f),
                    new Vector3(0.27f, 0.22f, 0.27f),
                    _materials.HazardStripeMaterial, false);

                Material beaconMat = i == 0 ? _materials.EmissiveCyanMaterial
                    : i == 2 ? _materials.EmissiveCrimsonMaterial
                    : _materials.EmissiveAmberMaterial;
                CreateBox("BeaconCap", postRoot,
                    new Vector3(0f, 2.34f, 0f),
                    new Vector3(0.22f, 0.12f, 0.22f),
                    beaconMat, false, castShadows: false);

                Vector3 dirToCenter = (-pos).normalized;
                for (int r = 0; r < ropeHeights.Length; r++)
                {
                    Vector3 tbPos = dirToCenter * 0.22f + Vector3.up * ropeHeights[r];
                    Quaternion tbRot = Quaternion.LookRotation(dirToCenter) * Quaternion.Euler(90f, 0f, 0f);
                    var tb = CreateCylinder($"HydraulicTurnbuckle_{r}", postRoot,
                        tbPos,
                        tbRot,
                        new Vector3(0.068f, 0.19f, 0.068f),
                        _materials.ChromeMaterial, false);
                    tb.name = $"HydraulicTurnbuckle_{r}";

                    // Heavy bolted turnbuckle tension-spring collar + clevis bracket on stanchion
                    CreateCylinder($"TurnbuckleSpringCollar_{r}", postRoot,
                        dirToCenter * 0.15f + Vector3.up * ropeHeights[r],
                        tbRot,
                        new Vector3(0.092f, 0.085f, 0.092f),
                        _materials.BrushedSteelMaterial, false);
                }
            }

            // 12 dynamic 16-segment braided steel ring cables (4 sides x 3 tiers) with live spring-wave physics
            var cablePhysics = GetComponent<SteelRingCablePhysics>();
            if (cablePhysics == null)
                cablePhysics = gameObject.AddComponent<SteelRingCablePhysics>();
            cablePhysics.InitializeCables(group, corners, ropeHeights, _materials.CableMaterial, _materials.BrushedSteelMaterial);
        }

        private void BuildOuterChainLinkCage()
        {
            var group = CreateGroup("OuterPerimeterCage", _arenaRoot);
            float cageHalf = 7.8f;
            float floorY = PitFloorY;

            // 8 heavy flanged industrial steel cage columns (4 corner towers + 4 mid stanchions)
            Vector3[] postPositions =
            {
                new Vector3(-cageHalf, 0f, -cageHalf),
                new Vector3( 0f,       0f, -cageHalf),
                new Vector3( cageHalf, 0f, -cageHalf),
                new Vector3( cageHalf, 0f,  0f),
                new Vector3( cageHalf, 0f,  cageHalf),
                new Vector3( 0f,       0f,  cageHalf),
                new Vector3(-cageHalf, 0f,  cageHalf),
                new Vector3(-cageHalf, 0f,  0f)
            };

            for (int i = 0; i < postPositions.Length; i++)
            {
                // Keep side-broadcast corridor mid-posts low so BroadcastTV camera never clips a pillar
                bool isLowBroadcastPost = (i == 3 || i == 7);
                float h = isLowBroadcastPost ? 1.85f : 4.25f;
                var colRoot = CreateGroup($"CageColumn_{i}", group);
                colRoot.localPosition = new Vector3(postPositions[i].x, floorY, postPositions[i].z);

                // Steel I-beam profile (web + front/back flanges) + bolted base shoe
                CreateBox("ColumnWeb", colRoot, new Vector3(0f, h * 0.5f, 0f), new Vector3(0.24f, h, 0.24f), _materials.DarkSteelMaterial, false);
                CreateBox("BaseShoe", colRoot, new Vector3(0f, 0.12f, 0f), new Vector3(0.46f, 0.24f, 0.46f), _materials.BrushedSteelMaterial, false);
                if (!isLowBroadcastPost)
                {
                    CreateBox("HazardBand", colRoot, new Vector3(0f, h - 0.35f, 0f), new Vector3(0.28f, 0.24f, 0.28f), _materials.HazardStripeMaterial, false);
                }
            }

            // Build top/mid/bottom steel rails and razor-sharp cutout diamond chain-link panels
            for (int side = 0; side < 4; side++)
            {
                float angle = side * 90f;
                var sideRoot = CreateGroup($"CageSide_{side}", group);
                sideRoot.localRotation = Quaternion.Euler(0f, angle, 0f);

                bool isCameraSide = (side == 1 || side == 3);
                float panelH = isCameraSide ? 1.75f : 3.95f;
                float topY = floorY + panelH;

                CreateBox("CageTopRail", sideRoot,
                    new Vector3(0f, topY, cageHalf),
                    new Vector3(cageHalf * 2f, 0.14f, 0.16f),
                    _materials.BrushedSteelMaterial, false);

                if (!isCameraSide)
                {
                    CreateBox("CageMidRail", sideRoot,
                        new Vector3(0f, floorY + panelH * 0.52f, cageHalf),
                        new Vector3(cageHalf * 2f, 0.08f, 0.10f),
                        _materials.DarkSteelMaterial, false);
                }

                CreateBox("CageBottomCurb", sideRoot,
                    new Vector3(0f, floorY + 0.14f, cageHalf),
                    new Vector3(cageHalf * 2f, 0.28f, 0.22f),
                    _materials.DarkSteelMaterial, false);

                // Crisp alpha-cutout metallic chain-link fence wire weave
                var meshPanel = GameObject.CreatePrimitive(PrimitiveType.Quad);
                meshPanel.name = "ChainLinkMesh";
                meshPanel.transform.SetParent(sideRoot, false);
                meshPanel.transform.localPosition = new Vector3(0f, floorY + 0.28f + (panelH - 0.34f) * 0.5f, cageHalf);
                meshPanel.transform.localScale = new Vector3(cageHalf * 2f - 0.3f, panelH - 0.34f, 1f);
                DestroyCollider(meshPanel);
                var rend = meshPanel.GetComponent<MeshRenderer>();
                rend.sharedMaterial = _materials.ChainLinkMaterial;
                rend.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private void BuildOverheadTrussAndJumbotron()
        {
            var group = CreateGroup("OverheadRigAndJumbotron", _arenaRoot);

            float trussHalf = 6.3f;
            float trussSpan = trussHalf * 2f;
            float trussThickness = 0.65f;

            for (int side = 0; side < 4; side++)
            {
                var sideRoot = CreateGroup($"TrussBeam_{side}", group);
                sideRoot.localRotation = Quaternion.Euler(0f, side * 90f, 0f);

                CreateBox("ChordTopIn", sideRoot, new Vector3(0f, TrussHeightY + 0.30f, trussHalf - 0.26f), new Vector3(trussSpan, 0.12f, 0.12f), _materials.DarkSteelMaterial, false);
                CreateBox("ChordTopOut", sideRoot, new Vector3(0f, TrussHeightY + 0.30f, trussHalf + 0.26f), new Vector3(trussSpan, 0.12f, 0.12f), _materials.DarkSteelMaterial, false);
                CreateBox("ChordBotIn", sideRoot, new Vector3(0f, TrussHeightY - 0.30f, trussHalf - 0.26f), new Vector3(trussSpan, 0.12f, 0.12f), _materials.DarkSteelMaterial, false);
                CreateBox("ChordBotOut", sideRoot, new Vector3(0f, TrussHeightY - 0.30f, trussHalf + 0.26f), new Vector3(trussSpan, 0.12f, 0.12f), _materials.DarkSteelMaterial, false);

                for (int b = -5; b <= 5; b++)
                {
                    float bx = b * 1.15f;
                    CreateBox($"BraceV_{b}", sideRoot, new Vector3(bx, TrussHeightY, trussHalf - 0.26f), new Vector3(0.08f, trussThickness, 0.08f), _materials.BrushedSteelMaterial, false);
                    CreateBox($"BraceCross_{b}", sideRoot, new Vector3(bx, TrussHeightY - 0.30f, trussHalf), new Vector3(0.08f, 0.08f, 0.56f), _materials.BrushedSteelMaterial, false);
                }

                Material stripMat = (side % 2 == 0) ? _materials.EmissiveAmberMaterial : _materials.EmissiveCyanMaterial;
                CreateBox("TrussAccentStrip", sideRoot,
                    new Vector3(0f, TrussHeightY - 0.38f, trussHalf - 0.26f),
                    new Vector3(trussSpan - 2.0f, 0.05f, 0.06f),
                    stripMat, false, castShadows: false);

                for (int f = -1; f <= 1; f += 2)
                {
                    var lampRoot = CreateGroup($"FloodlightHousing_{f}", sideRoot);
                    lampRoot.localPosition = new Vector3(f * 2.7f, TrussHeightY - 0.56f, trussHalf - 0.35f);
                    lampRoot.localRotation = Quaternion.Euler(28f, 180f, 0f);
                    CreateBox("LampBody", lampRoot, Vector3.zero, new Vector3(0.75f, 0.38f, 0.48f), _materials.DarkSteelMaterial, false);
                    CreateBox("LampLens", lampRoot, new Vector3(0f, -0.05f, 0.25f), new Vector3(0.62f, 0.24f, 0.04f), _materials.EmissiveLampMaterial, false, castShadows: false);
                }

                CreateCylinder($"SuspendCable_{side}", sideRoot,
                    new Vector3(trussHalf, TrussHeightY + 4.3f, trussHalf),
                    Quaternion.identity,
                    new Vector3(0.05f, 4.0f, 0.05f),
                    _materials.CableMaterial, false);
            }

            // Hanging 4-Sided Glowing Arena Jumbotron suspended cleanly above the truss (Y = 11.4m, clear of OverheadTactical)
            var jumboRoot = CreateGroup("CentralJumbotron4Sided", group);
            jumboRoot.localPosition = new Vector3(0f, 11.4f, 0f);
            BuildJumbotronCube(jumboRoot, 4.4f, 2.2f);

            // Two angled stadium endzone Jumbotron boards behind +Z and -Z stands
            for (int dir = -1; dir <= 1; dir += 2)
            {
                var wallBoard = CreateGroup($"EndzoneJumbotron_{dir}", group);
                wallBoard.localPosition = new Vector3(0f, 7.1f, dir * 14.2f);
                wallBoard.localRotation = Quaternion.Euler(dir > 0 ? 12f : -12f, dir > 0 ? 0f : 180f, 0f);

                CreateBox("Frame", wallBoard, Vector3.zero, new Vector3(8.2f, 3.4f, 0.45f), _materials.DarkSteelMaterial, false);
                CreateBox("TopTrim", wallBoard, new Vector3(0f, 1.76f, -0.18f), new Vector3(8.3f, 0.10f, 0.14f), _materials.EmissiveAmberMaterial, false, castShadows: false);
                CreateBox("BotTrim", wallBoard, new Vector3(0f, -1.76f, -0.18f), new Vector3(8.3f, 0.10f, 0.14f), _materials.EmissiveCyanMaterial, false, castShadows: false);

                var screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
                screen.name = "Screen";
                screen.transform.SetParent(wallBoard, false);
                screen.transform.localPosition = new Vector3(0f, 0f, -0.24f);
                screen.transform.localRotation = Quaternion.identity;
                screen.transform.localScale = new Vector3(7.6f, 2.95f, 1f);
                DestroyCollider(screen);
                var rend = screen.GetComponent<MeshRenderer>();
                rend.sharedMaterial = _materials.JumbotronScreenMaterial;
                rend.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private void BuildJumbotronCube(Transform parent, float width, float height)
        {
            CreateBox("CoreChassis", parent, Vector3.zero, new Vector3(width, height, width), _materials.DarkSteelMaterial, false);
            CreateBox("TopTrim", parent, new Vector3(0f, height * 0.5f + 0.12f, 0f), new Vector3(width + 0.25f, 0.14f, width + 0.25f), _materials.EmissiveAmberMaterial, false, castShadows: false);
            CreateBox("BottomTrim", parent, new Vector3(0f, -height * 0.5f - 0.12f, 0f), new Vector3(width + 0.25f, 0.14f, width + 0.25f), _materials.EmissiveCyanMaterial, false, castShadows: false);

            for (int side = 0; side < 4; side++)
            {
                var holder = CreateGroup($"ScreenFace_{side}", parent);
                holder.localRotation = Quaternion.Euler(0f, side * 90f, 0f);
                var screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
                screen.name = "JumbotronScreen";
                screen.transform.SetParent(holder, false);
                screen.transform.localPosition = new Vector3(0f, 0f, width * 0.5f + 0.03f);
                screen.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                screen.transform.localScale = new Vector3(width * 0.88f, height * 0.82f, 1f);
                DestroyCollider(screen);
                var rend = screen.GetComponent<MeshRenderer>();
                rend.sharedMaterial = _materials.JumbotronScreenMaterial;
                rend.shadowCastingMode = ShadowCastingMode.Off;
            }

            for (int x = -1; x <= 1; x += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    CreateCylinder($"Cable_{x}_{z}", parent,
                        new Vector3(x * (width * 0.42f), height * 0.5f + 2.5f, z * (width * 0.42f)),
                        Quaternion.identity,
                        new Vector3(0.05f, 2.5f, 0.05f),
                        _materials.CableMaterial, false);
                }
            }
        }

        private void BuildTieredStadiumAndWalls()
        {
            var group = CreateGroup("StadiumStandsAndWalls", _arenaRoot);

            const int tierCount = 5;
            for (int side = 0; side < 4; side++)
            {
                var sideRoot = CreateGroup($"StandSide_{side}", group);
                sideRoot.localRotation = Quaternion.Euler(0f, side * 90f, 0f);

                // 1. Five rising stepped stadium tiers with backlit silhouette crowd & cheering bokeh lights
                for (int t = 0; t < tierCount; t++)
                {
                    float zPos = 10.6f + t * 1.95f;
                    float h = 0.85f + t * 0.95f;
                    float span = 22.0f + t * 3.8f;

                    CreateBox($"Tier_{t}", sideRoot,
                        new Vector3(0f, PitFloorY + h * 0.5f, zPos),
                        new Vector3(span, h, 1.90f),
                        _materials.SpectatorTierMaterial, false, castShadows: false);

                    // Backlit spectator silhouette + cheering bokeh backdrop rising cleanly above each tier step
                    var crowdQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    crowdQuad.name = $"CrowdSilhouettes_T{t}";
                    crowdQuad.transform.SetParent(sideRoot, false);
                    crowdQuad.transform.localPosition = new Vector3(0f, PitFloorY + h + 0.62f, zPos - 0.25f);
                    crowdQuad.transform.localRotation = Quaternion.identity;
                    crowdQuad.transform.localScale = new Vector3(span - 0.8f, 1.38f, 1f);
                    DestroyCollider(crowdQuad);
                    var crowdRend = crowdQuad.GetComponent<MeshRenderer>();
                    crowdRend.sharedMaterial = _materials.CrowdSilhouetteMaterial;
                    crowdRend.shadowCastingMode = ShadowCastingMode.Off;

                    // Tier safety handrail bar
                    CreateBox($"TierRail_{t}", sideRoot,
                        new Vector3(0f, PitFloorY + h + 0.34f, zPos - 0.92f),
                        new Vector3(span - 1.2f, 0.045f, 0.045f),
                        _materials.BrushedSteelMaterial, false, castShadows: false);
                }

                // 2. Lower glowing LED Ribbon Banner ("STEELBOND CIRCUIT // UNDERGROUND LEAGUE")
                BuildLedBannerRibbon(sideRoot, "LowerLedRibbon",
                    new Vector3(0f, 2.25f, 12.1f),
                    width: 24.5f, height: 0.92f,
                    _materials.LedBannerCircuitMaterial);

                // 3. Elevated Industrial Steel Catwalk Gallery & Girders (Y = 5.45m)
                BuildIndustrialCatwalkSide(sideRoot, zCenter: 11.4f, span: 26.0f, heightY: 5.45f);

                // 4. Upper glowing LED Ribbon Banner ("HEAVYWEIGHT DIVISION // IRONCLAD VS OBSIDIAN") mounted on catwalk fascia
                BuildLedBannerRibbon(sideRoot, "UpperLedRibbon",
                    new Vector3(0f, 5.18f, 10.75f),
                    width: 25.0f, height: 0.78f,
                    _materials.LedBannerDivisionMaterial);

                // 5. Heavy vertical structural steel I-beam columns framing the stadium bays
                for (int p = -2; p <= 2; p++)
                {
                    float px = p * 5.6f;
                    var iBeam = CreateGroup($"StadiumIBeam_{p}", sideRoot);
                    iBeam.localPosition = new Vector3(px, 0f, 11.3f);

                    // True 3-piece H/I-beam silhouette (inner flange, outer flange, center web)
                    CreateBox("Web", iBeam, new Vector3(0f, 7.2f, 0f), new Vector3(0.14f, 16.0f, 0.56f), _materials.DarkSteelMaterial, false, castShadows: false);
                    CreateBox("FlangeIn", iBeam, new Vector3(0f, 7.2f, -0.28f), new Vector3(0.46f, 16.0f, 0.09f), _materials.BrushedSteelMaterial, false, castShadows: false);
                    CreateBox("FlangeOut", iBeam, new Vector3(0f, 7.2f, 0.28f), new Vector3(0.46f, 16.0f, 0.09f), _materials.BrushedSteelMaterial, false, castShadows: false);

                    // Diagonal angled roof-truss gusset beam connecting I-beam to ceiling rafters
                    var brace = CreateBox("RoofGusset", iBeam, new Vector3(0f, 11.8f, -1.55f), new Vector3(0.22f, 0.22f, 4.4f), _materials.DarkSteelMaterial, false, castShadows: false);
                    brace.transform.localRotation = Quaternion.Euler(36f, 0f, 0f);

                    // Real-Steel vertical electric-blue stadium column rib lights along upper deck bays
                    CreateBox("StadiumBlueLightRib", iBeam,
                        new Vector3(0f, 9.6f, -0.35f),
                        new Vector3(0.14f, 6.8f, 0.06f),
                        _materials.EmissiveStadiumBlueMaterial, false, castShadows: false);
                }

                // Cool-blue upper-deck stadium architectural wash fascia
                CreateBox("UpperDeckBlueWashBar", sideRoot,
                    new Vector3(0f, 10.6f, 16.2f),
                    new Vector3(32f, 0.22f, 0.12f),
                    _materials.EmissiveStadiumBlueMaterial, false, castShadows: false);

                // 6. Corrugated dark industrial warehouse outer back wall & vertical buttresses
                CreateBox("OuterCorrugatedWall", sideRoot,
                    new Vector3(0f, 7.2f, 21.2f),
                    new Vector3(44f, 16.5f, 0.6f),
                    _materials.StadiumWallMaterial, false, castShadows: false);

                for (int p = -3; p <= 3; p++)
                {
                    CreateBox($"WallButtress_{p}", sideRoot,
                        new Vector3(p * 6.2f, 7.2f, 20.4f),
                        new Vector3(0.65f, 16.2f, 0.90f),
                        _materials.DarkSteelMaterial, false, castShadows: false);
                }
            }

            // Overhead warehouse ceiling deck + structural steel roof rafters
            CreateBox("ArenaCeiling", group,
                new Vector3(0f, 15.6f, 0f),
                new Vector3(45f, 0.6f, 45f),
                _materials.StadiumWallMaterial, false, castShadows: false);

            for (int r = -3; r <= 3; r++)
            {
                CreateBox($"CeilingRafterX_{r}", group, new Vector3(0f, 15.0f, r * 5.8f), new Vector3(43f, 0.45f, 0.35f), _materials.DarkSteelMaterial, false, castShadows: false);
                CreateBox($"CeilingRafterZ_{r}", group, new Vector3(r * 5.8f, 14.6f, 0f), new Vector3(0.35f, 0.45f, 43f), _materials.DarkSteelMaterial, false, castShadows: false);
            }
        }

        private void BuildIndustrialCatwalkSide(Transform sideRoot, float zCenter, float span, float heightY)
        {
            var catRoot = CreateGroup("CatwalkGallery", sideRoot);
            catRoot.localPosition = new Vector3(0f, heightY, zCenter);

            // Main horizontal steel I-girder spine
            CreateBox("CatwalkGirderFront", catRoot, new Vector3(0f, -0.22f, -0.62f), new Vector3(span, 0.32f, 0.16f), _materials.DarkSteelMaterial, false, castShadows: false);
            CreateBox("CatwalkGirderBack", catRoot, new Vector3(0f, -0.22f, 0.62f), new Vector3(span, 0.32f, 0.16f), _materials.DarkSteelMaterial, false, castShadows: false);

            // Perforated grated walkway surface
            var deck = GameObject.CreatePrimitive(PrimitiveType.Quad);
            deck.name = "CatwalkGrateFloor";
            deck.transform.SetParent(catRoot, false);
            deck.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            deck.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            deck.transform.localScale = new Vector3(span, 1.30f, 1f);
            DestroyCollider(deck);
            var mr = deck.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _materials.CatwalkGrateMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;

            // Safety railings along inner edge of catwalk
            CreateBox("HandrailTop", catRoot, new Vector3(0f, 0.95f, -0.62f), new Vector3(span, 0.055f, 0.055f), _materials.BrushedSteelMaterial, false, castShadows: false);
            CreateBox("HandrailMid", catRoot, new Vector3(0f, 0.50f, -0.62f), new Vector3(span, 0.045f, 0.045f), _materials.BrushedSteelMaterial, false, castShadows: false);
            for (int s = -6; s <= 6; s++)
            {
                CreateBox($"RailStanchion_{s}", catRoot, new Vector3(s * 2.0f, 0.48f, -0.62f), new Vector3(0.05f, 0.96f, 0.05f), _materials.DarkSteelMaterial, false, castShadows: false);
            }
        }

        private void BuildLedBannerRibbon(Transform sideRoot, string name, Vector3 localPos, float width, float height, Material bannerMat)
        {
            var holder = CreateGroup(name, sideRoot);
            holder.localPosition = localPos;

            // Dark metallic bezel housing behind the glowing LED banner
            CreateBox("Bezel", holder, new Vector3(0f, 0f, 0.08f), new Vector3(width + 0.25f, height + 0.14f, 0.12f), _materials.DarkSteelMaterial, false, castShadows: false);

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "LedFace";
            quad.transform.SetParent(holder, false);
            quad.transform.localPosition = Vector3.zero;
            quad.transform.localRotation = Quaternion.identity;
            quad.transform.localScale = new Vector3(width, height, 1f);
            DestroyCollider(quad);
            var rend = quad.GetComponent<MeshRenderer>();
            rend.sharedMaterial = bannerMat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void BuildCinematicLightingAndProbe()
        {
            var group = CreateGroup("CinematicLightingRig", _arenaRoot);

            var existingLights = Object.FindObjectsByType<Light>();
            for (int i = 0; i < existingLights.Length; i++)
            {
                if (existingLights[i] != null && existingLights[i].type == LightType.Directional && !existingLights[i].transform.IsChildOf(_arenaRoot))
                {
                    _mainFillLight = existingLights[i];
                    break;
                }
            }

            if (_mainFillLight == null)
            {
                var dirGo = new GameObject("ArenaMainDirectionalFill");
                dirGo.transform.SetParent(group, false);
                _mainFillLight = dirGo.AddComponent<Light>();
                _mainFillLight.type = LightType.Directional;
            }

            // Wave 14 Black Myth: Wukong Dramatic Split Key Light: 32° pitch, -48° yaw, intensity 3.25, 5200K, high-contrast Soft Shadows
            _mainFillLight.color = Color.white;
            _mainFillLight.useColorTemperature = true;
            _mainFillLight.colorTemperature = 5200f;
            _mainFillLight.intensity = 3.25f;
            _mainFillLight.shadows = LightShadows.Soft;
            _mainFillLight.shadowStrength = 0.94f;
            _mainFillLight.transform.rotation = Quaternion.Euler(32f, -48f, 0f);
            var urpLightData = _mainFillLight.GetComponent<UniversalAdditionalLightData>();
            if (urpLightData == null) urpLightData = _mainFillLight.gameObject.AddComponent<UniversalAdditionalLightData>();
            urpLightData.usePipelineSettings = true;

            // 1. Subtle Accent Key & Dramatic 32° Diagonal Volumetric God-Ray Shafts matching the split key sun angle
            Vector3 keyPos = new Vector3(2.45f, 6.45f, 4.60f);
            Vector3 keyTarget = new Vector3(0f, 1.20f, 0f);
            var keySpot = FindOrCreateNamedSpot("Atom_KeySpotLight", group, keyPos, keyTarget,
                Color.white, intensity: 76f, range: 18f, spotAngle: 52f, innerAngle: 28f, shadows: LightShadows.None,
                useColorTemp: true, colorTempK: 5400f);
            _warmKeySpots.Add(keySpot);

            // Dramatic 32° diagonal volumetric daylight shafts slanting along the -48° split key vector
            Vector3 sunDir = (Quaternion.Euler(32f, -48f, 0f) * Vector3.forward).normalized;
            CreateDualLayerVolumetricShaft("SunRakingGodRay_0", group, new Vector3(0f, 1.4f, 0f) - sunDir * 10.5f, new Vector3(0f, 0.2f, 0f),
                _materials.VolumetricWarmCoreMaterial, _materials.VolumetricWarmHaloMaterial, 0.95f);
            CreateDualLayerVolumetricShaft("SunRakingGodRay_1", group, new Vector3(-2.6f, 1.6f, 1.8f) - sunDir * 10.0f, new Vector3(-2.6f, 0.2f, 1.8f),
                _materials.VolumetricWarmCoreMaterial, _materials.VolumetricWarmHaloMaterial, 0.72f);

            // 2. Subtle Low-Intensity Cool Fill / Warm Rim Lights preserving deep shadow relief without flattening contrast
            Vector3 rimBluePos = new Vector3(-4.4f, 4.4f, -4.6f);
            var rimBlue = FindOrCreateNamedSpot("Atom_RimBlueLight", group, rimBluePos, new Vector3(0f, 1.35f, 0f),
                new Color(0.24f, 0.62f, 0.95f, 1f), intensity: 72f, range: 19f, spotAngle: 60f, innerAngle: 30f, shadows: LightShadows.None,
                useColorTemp: false, colorTempK: 6500f);
            _cyanRimSpots.Add(rimBlue);
            CreateDualLayerVolumetricShaft("CyanGodRay_0", group, rimBluePos, new Vector3(0f, 0.45f, 0f),
                _materials.VolumetricCyanCoreMaterial, _materials.VolumetricCyanHaloMaterial, 0.62f);

            Vector3 rimOrangePos = new Vector3(4.4f, 4.2f, -4.6f);
            var rimOrange = FindOrCreateNamedSpot("Atom_RimOrangeLight", group, rimOrangePos, new Vector3(0f, 1.35f, 0f),
                new Color(1.0f, 0.56f, 0.24f, 1f), intensity: 64f, range: 19f, spotAngle: 60f, innerAngle: 30f, shadows: LightShadows.None,
                useColorTemp: false, colorTempK: 3400f);
            _amberCornerLights.Add(rimOrange);

            // Soft low-intensity cool shadow fill preserving stone/armor relief in shadowed crevices
            var frontRim = CreateSpotLight("FrontBalanceFillSpot", group, new Vector3(-4.8f, 4.2f, 4.6f), new Vector3(0f, 1.25f, 0f),
                new Color(0.32f, 0.56f, 0.85f, 1f), intensity: 36f, range: 18f, spotAngle: 68f, innerAngle: 36f, shadows: LightShadows.None);
            _cyanRimSpots.Add(frontRim);

            // Cool-silver backlit misty arena haze behind the ring (Image 4 BMW figure-ground separation)
            CreateSpotLight("BMW_BacklitMistWash", group, new Vector3(0f, 7.6f, -11.5f), new Vector3(0f, 1.5f, 2.0f),
                new Color(0.58f, 0.74f, 0.90f, 1f), intensity: 145f, range: 30f, spotAngle: 82f, innerAngle: 42f, shadows: LightShadows.None);
            CreateDualLayerVolumetricShaft("BMW_BacklitMistShaft_0", group, new Vector3(-2.4f, 7.2f, -6.4f), new Vector3(-1.4f, 0.4f, -4.6f),
                _materials.VolumetricCyanCoreMaterial, _materials.VolumetricCyanHaloMaterial, 0.58f);
            CreateDualLayerVolumetricShaft("BMW_BacklitMistShaft_1", group, new Vector3(2.4f, 7.2f, -6.4f), new Vector3(1.4f, 0.4f, -4.6f),
                _materials.VolumetricCyanCoreMaterial, _materials.VolumetricCyanHaloMaterial, 0.58f);

            // Cool-blue upper-deck stadium wash spots bathing the upper arena stands & catwalks in Real Steel blue
            CreateSpotLight("UpperDeckBlueWash_N", group, new Vector3(0f, 11.2f, -9.5f), new Vector3(0f, 3.0f, 12.0f),
                new Color(0.14f, 0.58f, 1.0f, 1f), intensity: 210f, range: 32f, spotAngle: 95f, innerAngle: 48f, shadows: LightShadows.None);
            CreateSpotLight("UpperDeckBlueWash_S", group, new Vector3(0f, 11.2f, 9.5f), new Vector3(0f, 3.0f, -12.0f),
                new Color(0.14f, 0.58f, 1.0f, 1f), intensity: 210f, range: 32f, spotAngle: 95f, innerAngle: 48f, shadows: LightShadows.None);

            // 4. Bind or create Dual Box-Projected HDR ReflectionProbes (512px Center Metallic + Low Floor/Oil)
            var existingProbes = Object.FindObjectsByType<ReflectionProbe>();
            for (int i = 0; i < existingProbes.Length; i++)
            {
                var p = existingProbes[i];
                if (p == null || p.transform.IsChildOf(_arenaRoot)) continue;
                if (p.name == "RingCenterMetalReflectionProbe") _reflectionProbe = p;
                else if (p.name == "RingFloorOilReflectionProbe") _floorReflectionProbe = p;
            }

            if (_reflectionProbe == null)
            {
                var probeGo = new GameObject("RingCenterMetalReflectionProbe");
                probeGo.transform.SetParent(group, false);
                probeGo.transform.localPosition = new Vector3(0f, 1.75f, 0f);
                _reflectionProbe = probeGo.AddComponent<ReflectionProbe>();
            }
            ConfigureBoxReflectionProbe(_reflectionProbe, new Vector3(11.5f, 6.5f, 11.5f), 1.15f, resolution: 512, ReflectionProbeRefreshMode.ViaScripting);

            if (_floorReflectionProbe == null)
            {
                var floorProbeGo = new GameObject("RingFloorOilReflectionProbe");
                floorProbeGo.transform.SetParent(group, false);
                floorProbeGo.transform.localPosition = new Vector3(0f, 0.45f, 0f);
                _floorReflectionProbe = floorProbeGo.AddComponent<ReflectionProbe>();
            }
            ConfigureBoxReflectionProbe(_floorReflectionProbe, new Vector3(9.2f, 2.4f, 9.2f), 1.15f, resolution: 256, ReflectionProbeRefreshMode.ViaScripting);
        }

        private Light FindOrCreateNamedSpot(string lightName, Transform parent, Vector3 pos, Vector3 target,
            Color color, float intensity, float range, float spotAngle, float innerAngle, LightShadows shadows,
            bool useColorTemp, float colorTempK)
        {
            Light found = null;
            var allLights = Object.FindObjectsByType<Light>();
            for (int i = 0; i < allLights.Length; i++)
            {
                if (allLights[i] != null && allLights[i].name == lightName && !allLights[i].transform.IsChildOf(_arenaRoot))
                {
                    found = allLights[i];
                    break;
                }
            }
            if (found == null)
            {
                found = CreateSpotLight(lightName, parent, pos, target, color, intensity, range, spotAngle, innerAngle, shadows);
            }
            else
            {
                found.type = LightType.Spot;
                found.transform.position = pos;
                found.transform.LookAt(target);
                found.color = color;
                found.intensity = intensity;
                found.range = range;
                found.spotAngle = spotAngle;
                found.innerSpotAngle = innerAngle;
                found.shadows = shadows;
            }
            found.useColorTemperature = useColorTemp;
            if (useColorTemp) found.colorTemperature = colorTempK;
            if (shadows != LightShadows.None)
            {
                found.shadowStrength = 0.85f;
                var ld = found.GetComponent<UniversalAdditionalLightData>();
                if (ld == null) ld = found.gameObject.AddComponent<UniversalAdditionalLightData>();
                ld.usePipelineSettings = true;
            }
            return found;
        }

        private static void ConfigureBoxReflectionProbe(ReflectionProbe probe, Vector3 size, float intensity, int resolution, ReflectionProbeRefreshMode refreshMode)
        {
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = refreshMode;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            probe.boxProjection = true;
            probe.size = size;
            probe.resolution = resolution;
            probe.hdr = true;
            probe.intensity = intensity;
            probe.nearClipPlane = 0.2f;
            probe.farClipPlane = 38f;
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = MoonlitEquatorColor;
        }

        private void BuildOilSlickPuddles()
        {
            var group = CreateGroup("OilSlickPuddles", _arenaRoot);
            _oilPuddleGroup = group.gameObject;

            Vector4[] puddleLayouts =
            {
                new Vector4( 0.20f,  0.10f, 3.4f, 2.7f),
                new Vector4(-2.05f,  1.25f, 2.6f, 2.1f),
                new Vector4( 2.15f, -1.35f, 2.7f, 2.0f),
                new Vector4(-1.60f, -1.95f, 2.2f, 2.4f),
                new Vector4( 1.70f,  2.05f, 2.3f, 1.8f),
                new Vector4(-2.65f, -0.25f, 1.8f, 2.4f),
                new Vector4( 2.55f,  0.40f, 2.0f, 1.7f),
                new Vector4(-0.65f,  2.45f, 2.0f, 1.5f),
                new Vector4( 0.75f, -2.40f, 1.9f, 1.6f)
            };

            for (int i = 0; i < puddleLayouts.Length; i++)
            {
                var p = puddleLayouts[i];
                var go = new GameObject($"OilPuddle_{i}");
                go.transform.SetParent(group, false);
                go.transform.localPosition = new Vector3(p.x, 0.005f + i * 0.0004f, p.y);
                go.transform.localRotation = Quaternion.Euler(0f, i * 43f, 0f);
                go.transform.localScale = new Vector3(p.z, 1f, p.w);

                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _puddleQuadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _materials.OilPuddleMaterial;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
            }

            _oilPuddleGroup.SetActive(false);
        }

        private void BuildArenaHazardParticles()
        {
            var group = CreateGroup("ArenaHazardParticles", _arenaRoot);

            // 1. Illuminated Floating Arena Dust Motes drifting through god-ray shafts
            _dustMotesPs = CreateParticleSystem("DustMotes_Dry", group, new Vector3(0f, 3.3f, 0f));
            {
                var main = _dustMotesPs.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 7.5f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.28f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.095f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1.0f, 0.86f, 0.64f, 0.56f),
                    new Color(0.45f, 0.88f, 1.0f, 0.42f));
                main.maxParticles = 280;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.prewarm = true;

                var emission = _dustMotesPs.emission;
                emission.rateOverTime = 42f;

                var shape = _dustMotesPs.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(9.5f, 5.8f, 9.5f);

                var noise = _dustMotesPs.noise;
                noise.enabled = true;
                noise.strength = 0.24f;
                noise.frequency = 0.35f;

                var col = _dustMotesPs.colorOverLifetime;
                col.enabled = true;
                col.color = BuildFadeInOutGradient(0.55f);

                var rend = _dustMotesPs.GetComponent<ParticleSystemRenderer>();
                rend.sharedMaterial = _materials.DustParticleMaterial;
                rend.renderMode = ParticleSystemRenderMode.Billboard;
            }

            // 2. Spotlight-Lit Angled Falling Rain Curtain
            _rainCurtainPs = CreateParticleSystem("RainCurtain_Storm", group, new Vector3(0f, 9.4f, 0f));
            {
                var main = _rainCurtainPs.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 0.85f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(13.5f, 17.0f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.032f, 0.056f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.76f, 0.92f, 1.0f, 0.62f),
                    new Color(1.0f, 0.92f, 0.78f, 0.48f));
                main.maxParticles = 1200;
                main.simulationSpace = ParticleSystemSimulationSpace.World;

                var emission = _rainCurtainPs.emission;
                emission.rateOverTime = 620f;

                var shape = _rainCurtainPs.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(13.2f, 0.4f, 13.2f);

                _rainCurtainPs.transform.localRotation = Quaternion.Euler(98f, 18f, 0f);

                var rend = _rainCurtainPs.GetComponent<ParticleSystemRenderer>();
                rend.sharedMaterial = _materials.RainParticleMaterial;
                rend.renderMode = ParticleSystemRenderMode.Stretch;
                rend.velocityScale = 0.062f;
                rend.lengthScale = 3.8f;
            }

            // 3. Crisp Rain Deck Splash Ripples at Y = 0.015f
            _rainSplashPs = CreateParticleSystem("RainSplashRipples", group, new Vector3(0f, 0.015f, 0f));
            {
                var main = _rainSplashPs.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.30f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
                main.startColor = new Color(0.76f, 0.92f, 1.0f, 0.72f);
                main.maxParticles = 220;
                main.simulationSpace = ParticleSystemSimulationSpace.World;

                var emission = _rainSplashPs.emission;
                emission.rateOverTime = 175f;

                var shape = _rainSplashPs.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(RingSize - 0.3f, 0.01f, RingSize - 0.3f);

                var sizeOverLife = _rainSplashPs.sizeOverLifetime;
                sizeOverLife.enabled = true;
                sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.3f, 1f, 1.45f));

                var col = _rainSplashPs.colorOverLifetime;
                col.enabled = true;
                col.color = BuildFadeOutGradient(0.72f);

                var rend = _rainSplashPs.GetComponent<ParticleSystemRenderer>();
                rend.sharedMaterial = _materials.SplashParticleMaterial;
                rend.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            }

            // 4. Rising Floor Mist for Rain mode
            _floorMistPs = CreateParticleSystem("RainFloorMist", group, new Vector3(0f, 0.16f, 0f));
            {
                var main = _floorMistPs.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(2.8f, 4.6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.45f);
                main.startSize = new ParticleSystem.MinMaxCurve(1.5f, 3.0f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = new Color(0.60f, 0.74f, 0.88f, 0.22f);
                main.maxParticles = 70;
                main.simulationSpace = ParticleSystemSimulationSpace.World;

                var emission = _floorMistPs.emission;
                emission.rateOverTime = 18f;

                var shape = _floorMistPs.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(RingSize + 1.5f, 0.25f, RingSize + 1.5f);

                var vel = _floorMistPs.velocityOverLifetime;
                vel.enabled = true;
                vel.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
                vel.y = new ParticleSystem.MinMaxCurve(0.12f, 0.32f);
                vel.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);

                var col = _floorMistPs.colorOverLifetime;
                col.enabled = true;
                col.color = BuildFadeInOutGradient(0.28f);

                var rend = _floorMistPs.GetComponent<ParticleSystemRenderer>();
                rend.sharedMaterial = _materials.MistParticleMaterial;
                rend.renderMode = ParticleSystemRenderMode.Billboard;
            }
        }

        private Light CreateSpotLight(string name, Transform parent, Vector3 pos, Vector3 target, Color color,
            float intensity, float range, float spotAngle, float innerAngle, LightShadows shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.LookAt(parent.TransformPoint(target));
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.spotAngle = spotAngle;
            l.innerSpotAngle = innerAngle;
            l.shadows = shadows;
            if (shadows != LightShadows.None)
            {
                l.shadowStrength = 0.72f;
                l.shadowBias = 0.04f;
                l.shadowNormalBias = 0.3f;
            }
            return l;
        }

        private void CreateDualLayerVolumetricShaft(string name, Transform parent, Vector3 origin, Vector3 target,
            Material coreMat, Material haloMat, float widthScale)
        {
            var shaftRoot = CreateGroup(name, parent);
            shaftRoot.localPosition = origin;
            Vector3 dir = target - origin;
            float dist = dir.magnitude;
            shaftRoot.localRotation = Quaternion.FromToRotation(Vector3.down, dir.normalized);

            // Tight luminous core god-ray cone
            CreateConeChild("InnerCore", shaftRoot, coreMat, new Vector3(widthScale * 0.68f, dist / 7.8f, widthScale * 0.68f));
            // Wide soft atmospheric haze halo cone
            CreateConeChild("OuterHalo", shaftRoot, haloMat, new Vector3(widthScale * 1.32f, dist / 7.8f, widthScale * 1.32f));
        }

        private void CreateConeChild(string name, Transform parent, Material mat, Vector3 localScale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _volumetricConeMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private static ParticleSystem CreateParticleSystem(string name, Transform parent, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        private static void SetParticleEmission(ParticleSystem ps, bool active)
        {
            if (ps == null) return;
            var em = ps.emission;
            em.enabled = active;
            if (active)
            {
                if (!ps.isPlaying) ps.Play();
            }
            else
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private static void SetActiveSafe(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active)
                go.SetActive(active);
        }

        private static Transform CreateGroup(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 localPos, Vector3 localScale,
            Material mat, bool withCollider, bool castShadows = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            if (!withCollider) DestroyCollider(go);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = true;
            return go;
        }

        private static GameObject CreateCylinder(string name, Transform parent, Vector3 localPos, Quaternion localRot,
            Vector3 localScale, Material mat, bool withCollider)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            if (!withCollider) DestroyCollider(go);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            return go;
        }

        private static void DestroyCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col == null) return;
            col.enabled = false;
            if (Application.isPlaying)
                Destroy(col);
            else
                DestroyImmediate(col);
        }

        private static Mesh CreateHorizontalQuadMesh()
        {
            var mesh = new Mesh { name = "ArenaHorizontalQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f),
                new Vector3( 0.5f, 0f, -0.5f),
                new Vector3( 0.5f, 0f,  0.5f),
                new Vector3(-0.5f, 0f,  0.5f)
            };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateVolumetricConeMesh(float topRadius, float bottomRadius, float height, int segments)
        {
            var mesh = new Mesh { name = "ArenaVolumetricLightCone" };
            int vertCount = (segments + 1) * 2;
            var verts = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var tris = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float angle = t * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);

                verts[i * 2] = new Vector3(cos * topRadius, 0f, sin * topRadius);
                uvs[i * 2] = new Vector2(t, 1f);

                verts[i * 2 + 1] = new Vector3(cos * bottomRadius, -height, sin * bottomRadius);
                uvs[i * 2 + 1] = new Vector2(t, 0f);
            }

            int triIdx = 0;
            for (int i = 0; i < segments; i++)
            {
                int v0 = i * 2;
                int v1 = v0 + 1;
                int v2 = v0 + 2;
                int v3 = v0 + 3;

                tris[triIdx++] = v0;
                tris[triIdx++] = v1;
                tris[triIdx++] = v2;
                tris[triIdx++] = v2;
                tris[triIdx++] = v1;
                tris[triIdx++] = v3;
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Gradient BuildFadeInOutGradient(float peakAlpha)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(peakAlpha, 0.25f),
                    new GradientAlphaKey(peakAlpha, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            return g;
        }

        private static Gradient BuildFadeOutGradient(float startAlpha)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(startAlpha, 0f),
                    new GradientAlphaKey(startAlpha * 0.5f, 0.5f),
                    new GradientAlphaKey(0f, 1f)
                });
            return g;
        }
    }
}

using Steelbond.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Steelbond.Arena
{
    public enum ArenaMood
    {
        Hangar = 0,
        FightNormal = 1,
        Overdrive = 2,
        ClimaxFinal30s = 3,
        FlashKnockdown = 4,
        VictoryKO = 5
    }

    /// <summary>
    /// Wave 18 — AAA Arena Atmosphere & Dynamic Match Lighting Director (0-GC).
    /// Drives an ultra-lightweight 55-particle floating metal dust-mote ambient volume drifting
    /// through the diagonal BMW light shafts, 2 subtle sweeping overhead volumetric spotlight beams,
    /// live ArenaMood transitions (Hangar / FightNormal / Overdrive / ClimaxFinal30s / FlashKnockdown / VictoryKO),
    /// and transient PulseArenaCue flashes for FistClash & PerfectParry.
    /// </summary>
    [DisallowMultipleComponent]
    public class ArenaAtmosphereDirector : MonoBehaviour
    {
        public static ArenaAtmosphereDirector Instance { get; private set; }

        public ArenaMood CurrentMood { get; private set; } = ArenaMood.Hangar;

        private Transform _atmosphereRoot;
        private ParticleSystem _metalDustPs;
        private Material _dustMaterial;
        private Texture2D _dustTexture;
        private Mesh _sweepBeamMesh;
        private Material _sweepBeamMat;
        private Transform _sweepBeamLeft;
        private Transform _sweepBeamRight;
        private Renderer _sweepRendererLeft;
        private Renderer _sweepRendererRight;
        private MaterialPropertyBlock _beamPropBlock;

        private Color _currentBeamColor = new Color(0.75f, 0.86f, 1.0f, 0.085f);
        private Color _targetBeamColor = new Color(0.75f, 0.86f, 1.0f, 0.085f);
        private float _currentSweepSpeed = 0.28f;
        private float _targetSweepSpeed = 0.28f;
        private float _sweepPhase;

        private Color _pulseColor = Color.white;
        private float _pulseRemaining;
        private float _pulseDuration = 0.4f;

        private static readonly int BaseColorPropId = Shader.PropertyToID("_BaseColor");

        public static ArenaAtmosphereDirector EnsureExists()
        {
            if (Instance != null) return Instance;
            var existing = FindAnyObjectByType<ArenaAtmosphereDirector>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }
            var go = new GameObject("ArenaAtmosphereDirector");
            Instance = go.AddComponent<ArenaAtmosphereDirector>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _beamPropBlock = new MaterialPropertyBlock();
            BuildAtmosphereRig();
        }

        private void OnEnable()
        {
            Instance = this;
            CombatEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
            CombatEvents.OnKnockdownStarted += HandleKnockdownStarted;
        }

        private void OnDisable()
        {
            CombatEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;
            CombatEvents.OnKnockdownStarted -= HandleKnockdownStarted;
            if (Instance == this) Instance = null;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            DestroyAssetSafe(_dustMaterial);
            DestroyAssetSafe(_dustTexture);
            DestroyAssetSafe(_sweepBeamMesh);
            DestroyAssetSafe(_sweepBeamMat);
        }

        public void SetArenaMood(ArenaMood mood)
        {
            CurrentMood = mood;
            switch (mood)
            {
                case ArenaMood.Hangar:
                    _targetBeamColor = new Color(0.72f, 0.86f, 1.0f, 0.075f);
                    _targetSweepSpeed = 0.22f;
                    break;
                case ArenaMood.FightNormal:
                    _targetBeamColor = new Color(0.95f, 0.88f, 0.74f, 0.082f);
                    _targetSweepSpeed = 0.34f;
                    break;
                case ArenaMood.Overdrive:
                    _targetBeamColor = new Color(1.0f, 0.56f, 0.18f, 0.125f);
                    _targetSweepSpeed = 0.72f;
                    break;
                case ArenaMood.ClimaxFinal30s:
                    _targetBeamColor = new Color(1.0f, 0.30f, 0.20f, 0.115f);
                    _targetSweepSpeed = 0.85f;
                    break;
                case ArenaMood.FlashKnockdown:
                    _targetBeamColor = new Color(1.0f, 0.96f, 0.86f, 0.145f);
                    _targetSweepSpeed = 0.15f;
                    break;
                case ArenaMood.VictoryKO:
                    _targetBeamColor = new Color(0.45f, 0.88f, 1.0f, 0.120f);
                    _targetSweepSpeed = 0.45f;
                    break;
            }
        }

        /// <summary>
        /// Triggers a crisp, zero-GC transient arena atmosphere flash (e.g. FistClash gold or PerfectParry cyan).
        /// </summary>
        public void PulseArenaCue(Color color, float duration = 0.45f)
        {
            _pulseColor = color;
            _pulseDuration = Mathf.Max(0.08f, duration);
            _pulseRemaining = _pulseDuration;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (dt <= 0f) return;

            float lerp = 1f - Mathf.Exp(-3.5f * dt);
            _currentBeamColor = Color.Lerp(_currentBeamColor, _targetBeamColor, lerp);
            _currentSweepSpeed = Mathf.Lerp(_currentSweepSpeed, _targetSweepSpeed, lerp);
            _sweepPhase += dt * _currentSweepSpeed;

            Color finalBeamColor = _currentBeamColor;
            if (_pulseRemaining > 0f)
            {
                _pulseRemaining = Mathf.Max(0f, _pulseRemaining - dt);
                float pulseT = _pulseRemaining / _pulseDuration;
                float weight = pulseT * pulseT;
                finalBeamColor = Color.Lerp(finalBeamColor, new Color(_pulseColor.r, _pulseColor.g, _pulseColor.b, 0.17f), weight);
            }

            if (_sweepBeamLeft != null)
            {
                float yawL = Mathf.Sin(_sweepPhase) * 18f;
                float pitchL = 18f + Mathf.Cos(_sweepPhase * 0.7f) * 6f;
                _sweepBeamLeft.localRotation = Quaternion.Euler(pitchL, yawL, -16f);
            }
            if (_sweepBeamRight != null)
            {
                float yawR = Mathf.Sin(_sweepPhase + 1.9f) * 18f;
                float pitchR = 18f + Mathf.Cos(_sweepPhase * 0.7f + 1.4f) * 6f;
                _sweepBeamRight.localRotation = Quaternion.Euler(pitchR, yawR, 16f);
            }

            if (_beamPropBlock != null)
            {
                _beamPropBlock.SetColor(BaseColorPropId, finalBeamColor);
                if (_sweepRendererLeft != null) _sweepRendererLeft.SetPropertyBlock(_beamPropBlock);
                if (_sweepRendererRight != null) _sweepRendererRight.SetPropertyBlock(_beamPropBlock);
            }
        }

        private void BuildAtmosphereRig()
        {
            if (_atmosphereRoot != null) return;

            var rootGo = new GameObject("ArenaAtmosphereRig");
            _atmosphereRoot = rootGo.transform;
            _atmosphereRoot.SetParent(transform, false);

            // 1. Ultra-lightweight 55-particle floating atmospheric metal dust motes in the BMW light shafts
            _dustTexture = CreateSoftDustDotTex(32);
            Shader partShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (partShader == null) partShader = Shader.Find("Universal Render Pipeline/Unlit");
            _dustMaterial = new Material(partShader) { name = "Mat_Atmosphere_MetalDust" };
            _dustMaterial.SetTexture("_BaseMap", _dustTexture);
            _dustMaterial.SetColor("_BaseColor", new Color(1.0f, 0.94f, 0.84f, 0.55f));
            ConfigureAdditiveTransparent(_dustMaterial);

            var dustGo = new GameObject("FloatingMetalDustMotes");
            dustGo.transform.SetParent(_atmosphereRoot, false);
            dustGo.transform.position = new Vector3(0f, 2.4f, 0f);
            _metalDustPs = dustGo.AddComponent<ParticleSystem>();
            var main = _metalDustPs.main;
            main.loop = true;
            main.prewarm = true;
            main.maxParticles = 55;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5.0f, 9.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.22f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.036f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.92f, 0.76f, 0.52f),
                new Color(0.68f, 0.84f, 1.0f, 0.42f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = _metalDustPs.emission;
            emission.enabled = true;
            emission.rateOverTime = 8f;

            var shape = _metalDustPs.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(7.4f, 4.2f, 7.4f);

            var colLife = _metalDustPs.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.65f, 0.25f),
                    new GradientAlphaKey(0.65f, 0.75f),
                    new GradientAlphaKey(0f, 1f)
                });
            colLife.color = grad;

            var dustRend = _metalDustPs.GetComponent<ParticleSystemRenderer>();
            dustRend.sharedMaterial = _dustMaterial;
            dustRend.renderMode = ParticleSystemRenderMode.Billboard;
            dustRend.shadowCastingMode = ShadowCastingMode.Off;
            dustRend.receiveShadows = false;

            // 2. Two subtle sweeping overhead volumetric spotlight beams (0 extra real-time lights!)
            _sweepBeamMesh = CreateSweepBeamConeMesh(0.28f, 1.85f, 9.2f, 14);
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            _sweepBeamMat = new Material(unlitShader) { name = "Mat_Atmosphere_SweepBeam" };
            _sweepBeamMat.SetColor("_BaseColor", _currentBeamColor);
            // Sample the center-to-edge falloff of the shared dust texture along the shaft.
            _sweepBeamMat.SetTexture("_BaseMap", _dustTexture);
            ConfigureAdditiveTransparent(_sweepBeamMat);

            _sweepBeamLeft = CreateSweepBeam("OverheadSweepBeam_Left", new Vector3(-3.8f, 7.25f, -3.4f), out _sweepRendererLeft);
            _sweepBeamRight = CreateSweepBeam("OverheadSweepBeam_Right", new Vector3(3.8f, 7.25f, -3.4f), out _sweepRendererRight);
        }

        private Transform CreateSweepBeam(string name, Vector3 worldPos, out Renderer rend)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_atmosphereRoot, false);
            go.transform.position = worldPos;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _sweepBeamMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _sweepBeamMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            rend = mr;
            return go.transform;
        }

        private void HandleGamePhaseChanged(GameMatchPhase prev, GameMatchPhase next)
        {
            switch (next)
            {
                case GameMatchPhase.HangarInspect:
                    SetArenaMood(ArenaMood.Hangar);
                    break;
                case GameMatchPhase.RoundIntro:
                case GameMatchPhase.Fighting:
                    SetArenaMood(ArenaMood.FightNormal);
                    break;
                case GameMatchPhase.MatchResult:
                    SetArenaMood(ArenaMood.VictoryKO);
                    break;
            }
        }

        private void HandleKnockdownStarted(int fighterIndex, BodyPartId causePart, KnockdownRecoveryStyle style)
        {
            SetArenaMood(ArenaMood.FlashKnockdown);
            PulseArenaCue(new Color(1.0f, 0.84f, 0.52f, 1f), 0.65f);
        }

        private static void ConfigureAdditiveTransparent(Material mat)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent + 12;
        }

        private static Texture2D CreateSoftDustDotTex(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false) { name = "Tex_Atmosphere_DustDot" };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = ((float)y / (size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = ((float)x / (size - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.4f);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels32(px);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, false);
            return tex;
        }

        private static Mesh CreateSweepBeamConeMesh(float topRadius, float bottomRadius, float height, int segments)
        {
            var mesh = new Mesh { name = "Mesh_Atmosphere_SweepCone" };
            int vCount = (segments + 1) * 2;
            var verts = new Vector3[vCount];
            var uvs = new Vector2[vCount];
            var tris = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float ang = ((float)i / segments) * Mathf.PI * 2f;
                float c = Mathf.Cos(ang);
                float s = Mathf.Sin(ang);
                verts[i * 2] = new Vector3(c * topRadius, 0f, s * topRadius);
                uvs[i * 2] = new Vector2(0.5f, 0.5f);
                verts[i * 2 + 1] = new Vector3(c * bottomRadius, -height, s * bottomRadius);
                uvs[i * 2 + 1] = new Vector2(0.5f, 1f);
            }

            int ti = 0;
            for (int i = 0; i < segments; i++)
            {
                int v0 = i * 2;
                int v1 = v0 + 1;
                int v2 = v0 + 2;
                int v3 = v0 + 3;
                tris[ti++] = v0; tris[ti++] = v1; tris[ti++] = v2;
                tris[ti++] = v2; tris[ti++] = v1; tris[ti++] = v3;
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void DestroyAssetSafe(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}

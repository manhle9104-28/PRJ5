using System.Collections;
using System.Collections.Generic;
using Steelbond.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Steelbond.VFX
{
    /// <summary>
    /// Pooled industrial combat VFX manager for STEELBOND using URP 17.6 Particles/Unlit materials
    /// (zero Built-in shaders, zero pink quads).
    /// Handles impact sparks with Y=0 ring-deck bounce, blocked guard blue-white clang rings,
    /// hydraulic oil sprays, armor detach weld blasts, knockdown floor shockwaves, and persistent
    /// limb damage spark / steam emitters anchored directly to RobotRigRefs VfxAnchors.
    /// </summary>
    [DisallowMultipleComponent]
    public class CombatVfxManager : MonoBehaviour, ICombatVfx
    {
        public static CombatVfxManager Instance { get; private set; }

        private struct PersistentLimbEmitter
        {
            public Transform Anchor;
            public ParticleSystem Sparks;
            public ParticleSystem Steam;
        }

        private const int SparkPoolSize = 6;
        private const int GuardPoolSize = 4;
        private const int OilPoolSize = 4;
        private const int ArmorBlastPoolSize = 4;
        private const int ShockwavePoolSize = 2;
        private const int WindupSteamPoolSize = 4;
        private const int FootstepPoolSize = 6;
        private const int ShrapnelPoolSize = 6;
        private const int ConcussionRingPoolSize = 10;
        private const int FloorBattleMarkPoolSize = 24;
        private const int ShatterPoolSize = 6;

        private struct ConcussionRingSlot
        {
            public GameObject Go;
            public Transform Transform;
            public MeshRenderer Renderer;
            public MaterialPropertyBlock PropBlock;
            public bool Active;
            public float DelayRemaining;
            public float Elapsed;
            public float Duration;
            public float StartScale;
            public float EndScale;
            public Color HdrColor;
            public float Thickness;
        }

        private static readonly int PropProgressId = Shader.PropertyToID("_Progress");
        private static readonly int PropColorId = Shader.PropertyToID("_Color");
        private static readonly int PropThicknessId = Shader.PropertyToID("_Thickness");

        private Transform _poolRoot;
        private Transform _floorBouncePlane;

        private Material _matSparkAdditive;
        private Material _matGlowAdditive;
        private Material _matRingAdditive;
        private Material _matSteamAlpha;
        private Material _matOilAlpha;
        private readonly List<Object> _ownedAssets = new List<Object>(16);

        private readonly ParticleSystem[] _sparkPool = new ParticleSystem[SparkPoolSize];
        private readonly ParticleSystem[] _flashPool = new ParticleSystem[SparkPoolSize];
        private readonly ParticleSystem[] _guardRingPool = new ParticleSystem[GuardPoolSize];
        private readonly ParticleSystem[] _oilSprayPool = new ParticleSystem[OilPoolSize];
        private readonly ParticleSystem[] _armorSparkPool = new ParticleSystem[ArmorBlastPoolSize];
        private readonly ParticleSystem[] _armorSmokePool = new ParticleSystem[ArmorBlastPoolSize];
        private readonly ParticleSystem[] _knockdownRingPool = new ParticleSystem[ShockwavePoolSize];
        private readonly ParticleSystem[] _knockdownDustPool = new ParticleSystem[ShockwavePoolSize];
        private readonly ParticleSystem[] _windupSteamPool = new ParticleSystem[WindupSteamPoolSize];
        private readonly ParticleSystem[] _footstepRingPool = new ParticleSystem[FootstepPoolSize];
        private readonly ParticleSystem[] _footstepDustPool = new ParticleSystem[FootstepPoolSize];
        private readonly ParticleSystem[] _shrapnelPool = new ParticleSystem[ShrapnelPoolSize];
        private readonly ParticleSystem[] _armorShardPool = new ParticleSystem[ShatterPoolSize];
        private readonly ParticleSystem[] _visorShardPool = new ParticleSystem[ShatterPoolSize];
        private readonly ParticleSystem[] _shatterDustPool = new ParticleSystem[ShatterPoolSize];
        private readonly ConcussionRingSlot[] _concussionRings = new ConcussionRingSlot[ConcussionRingPoolSize];
        private readonly GameObject[] _floorMarkPool = new GameObject[FloorBattleMarkPoolSize];
        private readonly MeshRenderer[] _floorMarkRenderers = new MeshRenderer[FloorBattleMarkPoolSize];
        private readonly PersistentLimbEmitter[] _surgeEmitters = new PersistentLimbEmitter[2];

        private Material _matConcussionShockwave;
        private Material _matShrapnelHot;
        private Material _matFloorOilMark;
        private Material _matFloorScorchMark;
        private Material _matArmorShardLit;
        private Material _matVisorGlassShard;
        private Mesh _shockwaveQuadMesh;
        private Mesh _floorDecalQuadMesh;
        private Mesh[] _razorShardMeshes;

        private int _sparkCursor;
        private int _guardCursor;
        private int _oilCursor;
        private int _armorCursor;
        private int _shockwaveCursor;
        private int _windupSteamCursor;
        private int _footstepCursor;
        private int _shrapnelCursor;
        private int _concussionCursor;
        private int _floorMarkCursor;
        private int _shatterCursor;

        private RobotRigRefs _playerRig;
        private RobotRigRefs _opponentRig;
        private ArenaHazardMode _currentHazardMode = ArenaHazardMode.Dry;

        private readonly Dictionary<int, PersistentLimbEmitter> _persistentEmitters = new Dictionary<int, PersistentLimbEmitter>(12);
        private float _lastHandledHitTimestamp = -1f;
        private int _lastHandledHitFrame = -1;
        private int _lastArmorBlastFrame = -1;
        private BodyPartId _lastArmorBlastPart;

        private void Awake()
        {
            Instance = this;
            InitializePools();
            ServiceHub.Register<ICombatVfx>(this);
        }

        private void OnEnable()
        {
            Instance = this;
            ServiceHub.Register<ICombatVfx>(this);
            CombatEvents.OnHitLanded += HandleHitLanded;
            CombatEvents.OnArmorDetached += HandleArmorDetached;
            CombatEvents.OnLimbDamageUpdated += HandleLimbDamageUpdated;
            CombatEvents.OnVitalsUpdated += HandleVitalsUpdated;
            CombatEvents.OnKnockdownStarted += HandleKnockdownStarted;
            CombatEvents.OnArenaHazardChanged += HandleArenaHazardChanged;
            CombatEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
            CombatEvents.OnShowcaseActionRequested += HandleShowcaseActionRequested;
            CombatEvents.OnHeavyWindupStarted += HandleHeavyWindupStarted;
            CombatEvents.OnCounterBreakerLanded += HandleCounterBreakerLanded;
            CombatEvents.OnGuardCrushed += HandleGuardCrushed;
            CombatEvents.OnUnderdogSurgeChanged += HandleUnderdogSurgeChanged;
            CombatEvents.OnFootstepPlanted += HandleFootstepPlanted;
        }

        private void OnDisable()
        {
            CombatEvents.OnHitLanded -= HandleHitLanded;
            CombatEvents.OnArmorDetached -= HandleArmorDetached;
            CombatEvents.OnLimbDamageUpdated -= HandleLimbDamageUpdated;
            CombatEvents.OnVitalsUpdated -= HandleVitalsUpdated;
            CombatEvents.OnKnockdownStarted -= HandleKnockdownStarted;
            CombatEvents.OnArenaHazardChanged -= HandleArenaHazardChanged;
            CombatEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;
            CombatEvents.OnShowcaseActionRequested -= HandleShowcaseActionRequested;
            CombatEvents.OnHeavyWindupStarted -= HandleHeavyWindupStarted;
            CombatEvents.OnCounterBreakerLanded -= HandleCounterBreakerLanded;
            CombatEvents.OnGuardCrushed -= HandleGuardCrushed;
            CombatEvents.OnUnderdogSurgeChanged -= HandleUnderdogSurgeChanged;
            CombatEvents.OnFootstepPlanted -= HandleFootstepPlanted;
        }

        private void OnDestroy()
        {
            ClearAllPersistentEffects();
            for (int i = 0; i < _ownedAssets.Count; i++)
            {
                if (_ownedAssets[i] == null) continue;
                if (Application.isPlaying)
                    Destroy(_ownedAssets[i]);
                else
                    DestroyImmediate(_ownedAssets[i]);
            }
            _ownedAssets.Clear();
            if (Instance == this) Instance = null;
            ServiceHub.Unregister<ICombatVfx>(this);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            for (int i = 0; i < ConcussionRingPoolSize; i++)
            {
                if (!_concussionRings[i].Active || _concussionRings[i].Go == null) continue;

                var slot = _concussionRings[i];
                if (slot.DelayRemaining > 0f)
                {
                    slot.DelayRemaining -= dt;
                    if (slot.DelayRemaining <= 0f)
                    {
                        slot.Go.SetActive(true);
                        slot.Elapsed = 0f;
                    }
                    _concussionRings[i] = slot;
                    continue;
                }

                slot.Elapsed += dt;
                float t = Mathf.Clamp01(slot.Elapsed / Mathf.Max(0.02f, slot.Duration));
                if (t >= 1f)
                {
                    slot.Active = false;
                    slot.Go.SetActive(false);
                    _concussionRings[i] = slot;
                    continue;
                }

                // Fast initial blast deceleration curve
                float eased = 1f - (1f - t) * (1f - t);
                float scale = Mathf.Lerp(slot.StartScale, slot.EndScale, eased);
                slot.Transform.localScale = new Vector3(scale, scale, scale);

                slot.PropBlock.SetFloat(PropProgressId, t);
                slot.PropBlock.SetColor(PropColorId, slot.HdrColor);
                slot.PropBlock.SetFloat(PropThicknessId, slot.Thickness);
                slot.Renderer.SetPropertyBlock(slot.PropBlock);

                _concussionRings[i] = slot;
            }
        }

        public void BindFighters(RobotRigRefs playerRig, RobotRigRefs opponentRig)
        {
            ClearAllPersistentEffects();
            _playerRig = playerRig;
            _opponentRig = opponentRig;
        }

        public void ClearAllPersistentEffects()
        {
            foreach (var kv in _persistentEmitters)
            {
                if (kv.Value.Sparks != null) Destroy(kv.Value.Sparks.gameObject);
                if (kv.Value.Steam != null) Destroy(kv.Value.Steam.gameObject);
            }
            _persistentEmitters.Clear();

            for (int i = 0; i < _surgeEmitters.Length; i++)
            {
                if (_surgeEmitters[i].Sparks != null) Destroy(_surgeEmitters[i].Sparks.gameObject);
                if (_surgeEmitters[i].Steam != null) Destroy(_surgeEmitters[i].Steam.gameObject);
                _surgeEmitters[i] = default;
            }
            ClearFloorBattleMarks();
        }

        /// <summary>
        /// Wave 18 — 24-slot zero-GC ring buffer of persistent flat ring-deck battle decals
        /// (dark glossy oil-leak stains or charred steel boot-skid/scorch marks at Y = 0.004m).
        /// </summary>
        public void SpawnFloorBattleMark(Vector3 worldPos, Vector3 dir, bool isOilLeak, float scale = 1f)
        {
            if (_poolRoot == null) InitializePools();

            int idx = _floorMarkCursor;
            _floorMarkCursor = (_floorMarkCursor + 1) % FloorBattleMarkPoolSize;

            var go = _floorMarkPool[idx];
            var rend = _floorMarkRenderers[idx];
            if (go == null || rend == null) return;

            float x = Mathf.Clamp(worldPos.x, -3.75f, 3.75f);
            float z = Mathf.Clamp(worldPos.z, -3.75f, 3.75f);
            float y = 0.004f + idx * 0.00012f;

            Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
            Quaternion rot = flatDir.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(flatDir.normalized, Vector3.up)
                : Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);

            float s = Mathf.Clamp(scale, 0.45f, 2.2f);
            go.transform.SetPositionAndRotation(new Vector3(x, y, z), rot);
            go.transform.localScale = isOilLeak
                ? new Vector3(0.68f * s, 1f, 0.56f * s)
                : new Vector3(0.32f * s, 1f, 0.92f * s);

            rend.sharedMaterial = isOilLeak ? _matFloorOilMark : _matFloorScorchMark;
            go.SetActive(true);
        }

        public void ClearFloorBattleMarks()
        {
            for (int i = 0; i < FloorBattleMarkPoolSize; i++)
            {
                if (_floorMarkPool[i] != null)
                    _floorMarkPool[i].SetActive(false);
            }
            _floorMarkCursor = 0;
        }

        /// <summary>
        /// Wave 18 — Signature Fist Clash burst: radial twin-sided white-gold needle spark shockwave
        /// + bright concussion flash ring + arena atmosphere gold pulse + camera aftershock!
        /// </summary>
        public void SpawnFistClashBurst(Vector3 contactPos)
        {
            if (_poolRoot == null) InitializePools();

            Color core = new Color(1.0f, 0.99f, 0.90f, 1f);
            Color gold = new Color(1.0f, 0.72f, 0.18f, 1f);
            EmitSparks(contactPos, Quaternion.LookRotation(Vector3.up, Vector3.forward), 72, core, gold, 11.5f);
            EmitSparks(contactPos, Quaternion.LookRotation(Vector3.right, Vector3.up), 42, core, gold, 10.5f);

            SpawnConcussionShockwave(contactPos, Vector3.up, 0.95f, isBlocked: false);
            EmitCoreContactFlare(contactPos, 1.0f);
            EmitWindupOrImpactMist(contactPos, Vector3.up, 8, new Color(0.95f, 0.92f, 0.84f, 0.28f));

            if (ServiceHub.CameraDirector is Steelbond.Cameras.SteelbondCameraDirector camDir)
            {
                camDir.TriggerPunchAftershockRipple(contactPos, 0.88f);
            }
            Steelbond.Arena.ArenaAtmosphereDirector.Instance?.PulseArenaCue(new Color(1.0f, 0.78f, 0.25f, 1f), 0.42f);
        }

        /// <summary>
        /// Wave 18 — Signature Perfect Parry flash: razor-sharp electric cyan-gold parry spark fan
        /// + crisp small deflection ring + arena cyan pulse!
        /// </summary>
        public void SpawnPerfectParryFlash(Vector3 contactPos, Vector3 normal)
        {
            if (_poolRoot == null) InitializePools();

            Vector3 dir = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            Quaternion orient = Quaternion.LookRotation((dir + Vector3.up * 0.25f).normalized, Vector3.up);

            EmitSparks(contactPos, orient, 64,
                new Color(0.88f, 0.99f, 1.0f, 1f),
                new Color(0.24f, 0.86f, 1.0f, 1f),
                11.0f);
            EmitSparks(contactPos, orient, 28,
                new Color(1.0f, 0.95f, 0.72f, 1f),
                new Color(1.0f, 0.68f, 0.18f, 1f),
                9.2f);

            SpawnConcussionShockwave(contactPos, dir, 0.65f, isBlocked: true);
            EmitCoreContactFlare(contactPos, 0.65f);

            if (ServiceHub.CameraDirector is Steelbond.Cameras.SteelbondCameraDirector camDir)
            {
                camDir.TriggerPunchAftershockRipple(contactPos, 0.52f);
            }
            Steelbond.Arena.ArenaAtmosphereDirector.Instance?.PulseArenaCue(new Color(0.25f, 0.90f, 1.0f, 1f), 0.38f);
        }

        /// <summary>
        /// Wave 20 — Explosive Image-1 Directional Armor &amp; Visor Shatter Shards VFX (Zero-GC 60+ FPS Pooled!).
        /// Fires 18-34 sharp faceted tumbling 3D polygon shards (large jagged flake, medium triangle,
        /// needle splinter) in a tight forward blast along punchDir + radial shatter corona, plus
        /// 35-60 glittering micro-dust flecks catching specular rim light, with real floor bounce at Y=0.012m!
        /// </summary>
        public void SpawnArmorShatterBurst(Vector3 hitPos, Vector3 punchDir, Color armorColor, bool isVisorGlass, float intensity01)
        {
            if (_poolRoot == null) InitializePools();

            float t = Mathf.Clamp01(intensity01);
            var gov = Steelbond.Arena.SteelbondPerformanceGovernor.Instance;
            float density = gov != null ? gov.ParticleDensityMultiplier : 1f;

            Vector3 dir = punchDir.sqrMagnitude > 0.001f ? punchDir.normalized : Vector3.forward;
            Vector3 forwardBlastDir = (dir + Vector3.up * 0.22f).normalized;
            Quaternion forwardOrient = Quaternion.LookRotation(forwardBlastDir, Vector3.up);
            Quaternion coronaOrient = Quaternion.LookRotation((-dir + Vector3.up * 0.42f).normalized, Vector3.up);

            int idx = _shatterCursor;
            _shatterCursor = (_shatterCursor + 1) % ShatterPoolSize;

            int totalShards = Mathf.Max(8, Mathf.RoundToInt(Mathf.Lerp(18f, 34f, t) * density));
            int forwardCount = Mathf.RoundToInt(totalShards * 0.65f);
            int coronaCount = Mathf.Max(4, totalShards - forwardCount);

            ParticleSystem shardPs = isVisorGlass ? _visorShardPool[idx] : _armorShardPool[idx];
            Color shardA = isVisorGlass
                ? new Color(0.92f, 0.98f, 1.0f, 0.88f)
                : Color.Lerp(armorColor, Color.white, 0.14f);
            Color shardB = isVisorGlass
                ? new Color(0.62f, 0.88f, 1.0f, 0.72f)
                : new Color(0.58f, 0.63f, 0.70f, 1f); // raw chipped titanium underside

            var sMain = shardPs.main;
            sMain.startColor = new ParticleSystem.MinMaxGradient(shardA, shardB);
            sMain.startSpeed = new ParticleSystem.MinMaxCurve(Mathf.Lerp(5.0f, 8.2f, t), Mathf.Lerp(11.0f, 17.5f, t));
            var sShape = shardPs.shape;

            // 1. Tight explosive forward punch-through burst along punchDir
            sShape.angle = 26f;
            shardPs.transform.SetPositionAndRotation(hitPos, forwardOrient);
            shardPs.Emit(forwardCount);

            // 2. Wide radial shatter corona spinning off the fracture rim
            sShape.angle = 78f;
            sMain.startSpeed = new ParticleSystem.MinMaxCurve(Mathf.Lerp(2.8f, 4.8f, t), Mathf.Lerp(6.2f, 10.5f, t));
            shardPs.transform.SetPositionAndRotation(hitPos, coronaOrient);
            shardPs.Emit(coronaCount);

            // 3. 35-60 glittering micro-dust flecks catching specular rim light
            int dustCount = Mathf.Max(14, Mathf.RoundToInt(Mathf.Lerp(35f, 60f, t) * density));
            var dustPs = _shatterDustPool[idx];
            var dMain = dustPs.main;
            dMain.startColor = isVisorGlass
                ? new ParticleSystem.MinMaxGradient(new Color(1.0f, 1.0f, 1.0f, 0.95f), new Color(0.55f, 0.92f, 1.0f, 0.85f))
                : new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.97f, 0.88f, 0.92f), Color.Lerp(armorColor, Color.white, 0.45f));
            dustPs.transform.SetPositionAndRotation(hitPos, forwardOrient);
            dustPs.Emit(dustCount);

            if (ServiceHub.CombatAudio is Steelbond.Audio.ProceduralCombatAudio audio)
            {
                audio.PlayArmorShatterCrack(hitPos, isVisorGlass, t);
            }
        }

        public void SpawnImpact(AttackHitInfo hitInfo)
        {
            SpawnHitSparks(hitInfo);
        }

        public void SpawnHitSparks(AttackHitInfo hitInfo)
        {
            if (_poolRoot == null) InitializePools();

            // Deduplicate if both direct call and CombatEvents fire on the exact same hit
            if (Time.frameCount == _lastHandledHitFrame && Mathf.Approximately(hitInfo.Timestamp, _lastHandledHitTimestamp))
                return;
            _lastHandledHitFrame = Time.frameCount;
            _lastHandledHitTimestamp = hitInfo.Timestamp;

            Vector3 pos = hitInfo.HitPoint.sqrMagnitude > 0.001f
                ? hitInfo.HitPoint
                : ResolvePartPosition(hitInfo.DefenderIndex, hitInfo.TargetPart);
            Vector3 normal = hitInfo.HitNormal.sqrMagnitude > 0.001f ? hitInfo.HitNormal.normalized : Vector3.up;
            Quaternion orient = Quaternion.LookRotation(normal, Vector3.up);

            if (hitInfo.WasBlocked)
            {
                // Crisp translucent ice-cyan guard clang shock ring + localized deflected needle shower
                SpawnConcussionShockwave(pos, normal, 0.50f, isBlocked: true);
                EmitSparks(pos, orient, 42, new Color(0.88f, 0.98f, 1.0f, 1f), new Color(0.32f, 0.82f, 1.0f, 1f), 9.5f);
                return;
            }

            float power01 = Mathf.Clamp01(hitInfo.FinalDamage / 24f);
            bool isPowerShot = hitInfo.Attack == AttackType.OverdriveHaymaker || hitInfo.WasCritical || hitInfo.CausedKnockdown || hitInfo.WasCounterBreaker;
            if (isPowerShot)
                power01 = 1f;

            // Wave 14 Iter 2 Layer A (Image 5 WRB): 55-110 localized 0.15-0.50m white-hot -> gold needle streaks
            // angled slightly upward & tangentially off the fist-on-armor seam (NEVER full-screen rays!)
            Vector3 tangentUp = (normal + Vector3.up * 0.32f).normalized;
            Quaternion sparkOrient = Quaternion.LookRotation(tangentUp, Vector3.up);
            int sparkCount = Mathf.RoundToInt(Mathf.Lerp(55f, 110f, power01));
            float speedScale = Mathf.Lerp(7.2f, 12.5f, power01);

            Color hotCore = new Color(1.0f, 0.99f, 0.94f, 1f);
            Color hotGoldAmber = new Color(1.0f, 0.68f, 0.18f, 1f);
            EmitSparks(pos, sparkOrient, sparkCount, hotCore, hotGoldAmber, speedScale);

            // Wave 14 Iter 2 Layer B: Butter-smooth translucent air-compression shockwave ring + subtle echo (+0.07s) + compact 30ms core flare
            if (power01 >= 0.22f)
            {
                SpawnConcussionShockwave(pos, normal, power01, isBlocked: false);
            }
            if (power01 >= 0.50f || isPowerShot)
            {
                EmitCoreContactFlare(pos, power01);
            }

            // Wave 14 Iter 2 Layer C: Tumbling metallic micro-shrapnel flakes + soft faint compressed-air vapor puff
            if (power01 >= 0.25f)
            {
                EmitShrapnelFlakes(pos, sparkOrient, Mathf.RoundToInt(Mathf.Lerp(8f, 18f, power01)), Mathf.Lerp(4.5f, 9.5f, power01));
                EmitWindupOrImpactMist(pos, normal, Mathf.RoundToInt(Mathf.Lerp(4f, 9f, power01)),
                    new Color(0.84f, 0.88f, 0.94f, 0.24f));
            }

            // Wave 14 Layer D: Crisp directional camera micro-aftershock ripple synced to punch force
            if (power01 >= 0.30f && ServiceHub.CameraDirector is Steelbond.Cameras.SteelbondCameraDirector camDir)
            {
                camDir.TriggerPunchAftershockRipple(pos, power01);
            }

            // In Rain mode, electrical blue-white arc crackles snap on heavy hits
            if (_currentHazardMode == ArenaHazardMode.Rain && power01 > 0.35f)
            {
                EmitSparks(pos, orient, Mathf.RoundToInt(22 + power01 * 28),
                    new Color(0.84f, 0.98f, 1.0f, 1f),
                    new Color(0.26f, 0.88f, 1.0f, 1f),
                    speedScale * 0.80f);
            }

            // Spray dark hydraulic oil droplets on strong/damaging hits
            if (power01 > 0.40f || hitInfo.CausedArmorDetach)
            {
                SpawnOilSprayBurst(pos, normal, Mathf.RoundToInt(Mathf.Lerp(10f, 24f, power01)));
            }
        }

        public void SpawnHydraulicLeak(Transform anchor, BodyPartId part, float severity01)
        {
            if (anchor == null) return;
            if (_poolRoot == null) InitializePools();

            if (severity01 > 0.25f)
            {
                SpawnOilSprayBurst(anchor.position, anchor.forward, Mathf.RoundToInt(Mathf.Lerp(6f, 18f, severity01)));
            }

            int fighterIdx = ResolveFighterIndexFromTransform(anchor);
            UpdatePersistentLimbEmitter(fighterIdx, part, anchor, severity01, 0f);
        }

        public void SpawnOverheatSteam(Transform anchor, float heat01)
        {
            if (anchor == null) return;
            if (_poolRoot == null) InitializePools();

            int fighterIdx = ResolveFighterIndexFromTransform(anchor);
            UpdatePersistentLimbEmitter(fighterIdx, BodyPartId.TorsoCore, anchor, 0f, heat01);
        }

        public void SpawnArmorDebrisBurst(Vector3 position, Vector3 impulse, BodyPartId part)
        {
            if (_poolRoot == null) InitializePools();
            if (Time.frameCount == _lastArmorBlastFrame && _lastArmorBlastPart == part) return;
            _lastArmorBlastFrame = Time.frameCount;
            _lastArmorBlastPart = part;

            Vector3 dir = impulse.sqrMagnitude > 0.01f ? impulse.normalized : Vector3.up;
            Quaternion orient = Quaternion.LookRotation(dir, Vector3.up);

            int idx = _armorCursor;
            _armorCursor = (_armorCursor + 1) % ArmorBlastPoolSize;

            var sparks = _armorSparkPool[idx];
            sparks.transform.SetPositionAndRotation(position, orient);
            sparks.Emit(64);

            var smoke = _armorSmokePool[idx];
            smoke.transform.SetPositionAndRotation(position, Quaternion.identity);
            smoke.Emit(16);

            // Bright weld-shear core flash
            var flash = _flashPool[_sparkCursor];
            _sparkCursor = (_sparkCursor + 1) % SparkPoolSize;
            flash.transform.SetPositionAndRotation(position, Quaternion.identity);
            flash.Emit(3);
        }

        public void SpawnKnockdownShockwave(Vector3 position)
        {
            if (_poolRoot == null) InitializePools();

            Vector3 floorPos = new Vector3(position.x, 0.045f, position.z);
            int idx = _shockwaveCursor;
            _shockwaveCursor = (_shockwaveCursor + 1) % ShockwavePoolSize;

            var ring = _knockdownRingPool[idx];
            ring.transform.SetPositionAndRotation(floorPos, Quaternion.identity);
            ring.Emit(2);

            var dust = _knockdownDustPool[idx];
            dust.transform.SetPositionAndRotation(floorPos, Quaternion.identity);
            dust.Emit(_currentHazardMode == ArenaHazardMode.OilSlick ? 32 : 24);
        }

        /// <summary>
        /// Wave 13 — Sprays low metallic sparks when a 1.5-ton robot's steel boots violently
        /// skid or slide backward across the diamond-plate ring deck from a heavy impact.
        /// </summary>
        public void SpawnBootScrapeSparks(Vector3 footPos, Vector3 slideDir, float intensity01)
        {
            if (_poolRoot == null) InitializePools();

            float t = Mathf.Clamp01(intensity01);
            Vector3 floorPos = new Vector3(footPos.x, Mathf.Max(0.035f, footPos.y), footPos.z);
            Vector3 sprayDir = slideDir.sqrMagnitude > 0.001f ? -slideDir.normalized : Vector3.forward;
            sprayDir = (sprayDir + Vector3.up * 0.28f).normalized;
            Quaternion orient = Quaternion.LookRotation(sprayDir, Vector3.up);

            int count = Mathf.RoundToInt(Mathf.Lerp(10f, 34f, t));
            float speed = Mathf.Lerp(3.2f, 6.8f, t);
            EmitSparks(
                floorPos,
                orient,
                count,
                new Color(1.0f, 0.90f, 0.56f, 1f),
                new Color(1.0f, 0.42f, 0.08f, 1f),
                speed);
        }

        /// <summary>
        /// Wave 13 — Emits hot steel-on-steel grinding sparks when a robot body slams or rubs
        /// against the taut braided steel ring cables.
        /// </summary>
        public void SpawnCableRubSparks(Vector3 pos, Vector3 normal, float intensity01)
        {
            if (_poolRoot == null) InitializePools();

            float t = Mathf.Clamp01(intensity01);
            Vector3 dir = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            dir = (dir + Vector3.up * 0.22f).normalized;
            Quaternion orient = Quaternion.LookRotation(dir, Vector3.up);

            int count = Mathf.RoundToInt(Mathf.Lerp(12f, 42f, t));
            float speed = Mathf.Lerp(3.6f, 7.4f, t);
            EmitSparks(
                pos,
                orient,
                count,
                new Color(1.0f, 0.95f, 0.72f, 1f),
                new Color(1.0f, 0.55f, 0.14f, 1f),
                speed);

            if (t >= 0.45f)
            {
                var flash = _flashPool[_sparkCursor];
                _sparkCursor = (_sparkCursor + 1) % SparkPoolSize;
                flash.transform.SetPositionAndRotation(pos, Quaternion.identity);
                flash.Emit(1);
            }
        }

        /// <summary>
        /// Spawns crisp kinetic strike flash &amp; spark arc feedback during Hangar / Voice Studio move showcases
        /// (works in any GameMatchPhase even with no opponent hit target).
        /// </summary>
        public void SpawnShowcaseStrikeFeedback(Vector3 position, Vector3 direction, bool isHeavy, bool isKick)
        {
            if (_poolRoot == null) InitializePools();

            Vector3 dir = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
            Quaternion orient = Quaternion.LookRotation(dir, Vector3.up);

            Color core = isKick
                ? new Color(0.55f, 0.94f, 1.0f, 1f)
                : (isHeavy ? new Color(1.0f, 0.88f, 0.55f, 1f) : new Color(0.85f, 0.96f, 1.0f, 1f));
            Color tail = isKick
                ? new Color(0.14f, 0.68f, 1.0f, 1f)
                : new Color(1.0f, 0.48f, 0.14f, 1f);

            int count = isHeavy ? 28 : 14;
            EmitSparks(position, orient, count, core, tail, isHeavy ? 6.2f : 4.2f);

            if (isHeavy || isKick)
            {
                var ring = _guardRingPool[_guardCursor];
                _guardCursor = (_guardCursor + 1) % GuardPoolSize;
                ring.transform.SetPositionAndRotation(position, orient);
                ring.Emit(1);
            }
        }

        public void TriggerImpactScreenFeedback(float intensity01, bool isPlayerHit)
        {
            var camDir = ServiceHub.CameraDirector;
            if (camDir != null)
            {
                camDir.TriggerCameraShake(Mathf.Lerp(0.05f, 0.30f, intensity01), Mathf.Lerp(0.10f, 0.32f, intensity01));
                if (camDir is MonoBehaviour mb)
                {
                    mb.SendMessage("ApplyPostProcessPulse", isPlayerHit ? -Mathf.Clamp01(intensity01) : Mathf.Clamp01(intensity01), SendMessageOptions.DontRequireReceiver);
                }
            }
        }

        public void SetArenaHazardVfx(ArenaHazardMode hazardMode)
        {
            _currentHazardMode = hazardMode;
        }

        private void EmitSparks(Vector3 pos, Quaternion orient, int count, Color colA, Color colB, float speed)
        {
            var gov = Steelbond.Arena.SteelbondPerformanceGovernor.Instance;
            int scaledCount = gov != null
                ? Mathf.Max(4, Mathf.RoundToInt(count * gov.ParticleDensityMultiplier))
                : count;

            int idx = _sparkCursor;
            _sparkCursor = (_sparkCursor + 1) % SparkPoolSize;

            var ps = _sparkPool[idx];
            ps.transform.SetPositionAndRotation(pos, orient);
            var main = ps.main;
            main.startColor = new ParticleSystem.MinMaxGradient(colA, colB);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed);
            ps.Emit(scaledCount);

            var flash = _flashPool[idx];
            flash.transform.SetPositionAndRotation(pos, Quaternion.identity);
            var fMain = flash.main;
            fMain.startColor = colA;
            flash.Emit(1);
        }

        private void SpawnOilSprayBurst(Vector3 pos, Vector3 normal, int count)
        {
            int idx = _oilCursor;
            _oilCursor = (_oilCursor + 1) % OilPoolSize;

            var ps = _oilSprayPool[idx];
            Vector3 dir = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            ps.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir, Vector3.up));
            ps.Emit(count);
        }

        private void UpdatePersistentLimbEmitter(int fighterIndex, BodyPartId part, Transform anchor, float damage01, float heat01)
        {
            if (anchor == null) return;
            int key = fighterIndex * 16 + (int)part;

            bool wantsSparks = damage01 >= 0.34f;
            bool wantsSteam = damage01 >= 0.48f || heat01 >= 0.42f;

            if (!wantsSparks && !wantsSteam)
            {
                if (_persistentEmitters.TryGetValue(key, out var existing))
                {
                    SetEmitterRate(existing.Sparks, 0f);
                    SetEmitterRate(existing.Steam, 0f);
                }
                return;
            }

            if (!_persistentEmitters.TryGetValue(key, out var pair) || pair.Sparks == null || pair.Steam == null)
            {
                pair = CreatePersistentLimbEmitterPair(anchor, $"PersistentVfx_F{fighterIndex}_{part}");
                _persistentEmitters[key] = pair;
            }
            else if (pair.Anchor != anchor)
            {
                pair.Anchor = anchor;
                pair.Sparks.transform.SetParent(anchor, false);
                pair.Sparks.transform.localPosition = Vector3.zero;
                pair.Steam.transform.SetParent(anchor, false);
                pair.Steam.transform.localPosition = Vector3.zero;
                _persistentEmitters[key] = pair;
            }

            // Scale spark emission rate by damage severity (shifts blue-white electric arcs during Rain)
            float sparkRate = wantsSparks ? Mathf.Lerp(2.5f, 19f, Mathf.InverseLerp(0.34f, 1f, damage01)) : 0f;
            var sMain = pair.Sparks.main;
            if (_currentHazardMode == ArenaHazardMode.Rain)
            {
                sMain.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.75f, 0.98f, 1.0f, 1f),
                    new Color(0.22f, 0.85f, 1.0f, 1f));
                sparkRate *= 1.35f;
            }
            else
            {
                sMain.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1.0f, 0.92f, 0.70f, 1f),
                    new Color(1.0f, 0.45f, 0.10f, 1f));
            }
            SetEmitterRate(pair.Sparks, sparkRate);

            // Scale pressurized white coolant steam / hydraulic mist by both damage and CoreHeat
            float steamIntensity = Mathf.Max(
                Mathf.InverseLerp(0.48f, 1f, damage01) * 0.7f,
                Mathf.InverseLerp(0.42f, 1f, heat01));
            float steamRate = wantsSteam ? Mathf.Lerp(3f, 24f, steamIntensity) : 0f;
            var stMain = pair.Steam.main;
            stMain.startColor = heat01 > 0.65f
                ? new Color(1.0f, 0.86f, 0.72f, 0.44f)
                : new Color(0.76f, 0.84f, 0.92f, 0.34f);
            SetEmitterRate(pair.Steam, steamRate);
        }

        private PersistentLimbEmitter CreatePersistentLimbEmitterPair(Transform anchor, string baseName)
        {
            var sparks = CreateParticleGo($"{baseName}_Sparks", anchor);
            {
                var main = sparks.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.48f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.8f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.024f, 0.055f);
                main.gravityModifier = 1.4f;
                main.maxParticles = 64;
                main.simulationSpace = ParticleSystemSimulationSpace.World;

                var shape = sparks.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.08f;

                var col = sparks.collision;
                col.enabled = true;
                col.type = ParticleSystemCollisionType.Planes;
                col.SetPlane(0, _floorBouncePlane);
                col.bounce = 0.45f;
                col.dampen = 0.45f;

                var rend = sparks.GetComponent<ParticleSystemRenderer>();
                rend.sharedMaterial = _matSparkAdditive;
                rend.renderMode = ParticleSystemRenderMode.Stretch;
                rend.velocityScale = 0.045f;
                rend.lengthScale = 2.0f;
            }

            var steam = CreateParticleGo($"{baseName}_Steam", anchor);
            {
                var main = steam.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.55f, 1.35f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.36f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.gravityModifier = -0.25f;
                main.maxParticles = 48;
                main.simulationSpace = ParticleSystemSimulationSpace.World;

                var shape = steam.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 26f;
                shape.radius = 0.05f;

                var sizeOverLife = steam.sizeOverLifetime;
                sizeOverLife.enabled = true;
                sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.45f, 1f, 2.1f));

                var colLife = steam.colorOverLifetime;
                colLife.enabled = true;
                colLife.color = BuildFadeInOutGradient(0.45f);

                var rend = steam.GetComponent<ParticleSystemRenderer>();
                rend.sharedMaterial = _matSteamAlpha;
                rend.renderMode = ParticleSystemRenderMode.Billboard;
            }

            return new PersistentLimbEmitter
            {
                Anchor = anchor,
                Sparks = sparks,
                Steam = steam
            };
        }

        private void InitializePools()
        {
            if (_poolRoot != null) return;

            var rootGo = new GameObject("SteelbondVfxPool");
            _poolRoot = rootGo.transform;
            _poolRoot.SetParent(transform, false);

            var floorGo = new GameObject("RingFloorBouncePlane");
            _floorBouncePlane = floorGo.transform;
            _floorBouncePlane.SetParent(_poolRoot, false);
            _floorBouncePlane.position = new Vector3(0f, 0.015f, 0f);
            _floorBouncePlane.up = Vector3.up;

            CreateMaterials();

            // 1. Impact Sparks + Central Impact Flash pool (240 maxParticles for tight localized WRB spark bursts)
            for (int i = 0; i < SparkPoolSize; i++)
            {
                _sparkPool[i] = BuildSparkBurstSystem($"ImpactSparks_{i}", 240, 0.18f, 0.36f);
                _flashPool[i] = BuildFlashSystem($"ImpactFlash_{i}");
            }

            // 2. Blocked Guard / Counter-Breaker / Guard-Crush Shock Ring pool
            for (int i = 0; i < GuardPoolSize; i++)
            {
                _guardRingPool[i] = BuildGuardRingSystem($"GuardClangRing_{i}");
            }

            // 3. Hydraulic Oil Spray pool
            for (int i = 0; i < OilPoolSize; i++)
            {
                _oilSprayPool[i] = BuildOilSpraySystem($"HydraulicOilSpray_{i}");
            }

            // 4. Armor Detach Blast pool (dense sparks + weld smoke puff)
            for (int i = 0; i < ArmorBlastPoolSize; i++)
            {
                _armorSparkPool[i] = BuildSparkBurstSystem($"ArmorDetachSparks_{i}", 180, 0.45f, 0.95f);
                _armorSmokePool[i] = BuildSmokePuffSystem($"ArmorDetachSmoke_{i}");
            }

            // 5. Knockdown Floor Shockwave pool
            for (int i = 0; i < ShockwavePoolSize; i++)
            {
                _knockdownRingPool[i] = BuildKnockdownRingSystem($"KnockdownShockwave_{i}");
                _knockdownDustPool[i] = BuildKnockdownDustSystem($"KnockdownDust_{i}");
            }

            // 6. Twin-Cities Heavy Windup Hydraulic Steam & Impact Mist pool
            for (int i = 0; i < WindupSteamPoolSize; i++)
            {
                _windupSteamPool[i] = BuildWindupSteamSystem($"WindupHydraulicSteam_{i}");
            }

            // 7. 1.5-Ton Footstep Deck Ripple & Dust/Oil Puff pool
            for (int i = 0; i < FootstepPoolSize; i++)
            {
                _footstepRingPool[i] = BuildFootstepRingSystem($"FootstepDeckRipple_{i}");
                _footstepDustPool[i] = BuildFootstepDustSystem($"FootstepDeckDust_{i}");
            }

            // 8. Wave 14 Layer C — Metallic Micro-Shrapnel Flake pool (Zero-GC)
            for (int i = 0; i < ShrapnelPoolSize; i++)
            {
                _shrapnelPool[i] = BuildShrapnelFlakeSystem($"ImpactShrapnel_{i}");
            }

            // 9. Wave 14 Layer B — Pooled Kinetic Concussion & Dual Aftershock Shockwave Rings (Zero-GC)
            _shockwaveQuadMesh = Track(BuildUnitQuadMesh());
            for (int i = 0; i < ConcussionRingPoolSize; i++)
            {
                var ringGo = new GameObject($"ConcussionShockwaveRing_{i}");
                ringGo.transform.SetParent(_poolRoot, false);
                var mf = ringGo.AddComponent<MeshFilter>();
                mf.sharedMesh = _shockwaveQuadMesh;
                var mr = ringGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _matConcussionShockwave;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                ringGo.SetActive(false);

                _concussionRings[i] = new ConcussionRingSlot
                {
                    Go = ringGo,
                    Transform = ringGo.transform,
                    Renderer = mr,
                    PropBlock = new MaterialPropertyBlock(),
                    Active = false
                };
            }

            // 10. Wave 18 — 24-Slot Zero-GC Persistent Ring-Deck Battle Decals (Oil Stains & Steel Scorch/Skid Marks)
            _floorDecalQuadMesh = Track(BuildHorizontalFloorQuadMesh());
            for (int i = 0; i < FloorBattleMarkPoolSize; i++)
            {
                var markGo = new GameObject($"FloorBattleMark_{i}");
                markGo.transform.SetParent(_poolRoot, false);
                var mf = markGo.AddComponent<MeshFilter>();
                mf.sharedMesh = _floorDecalQuadMesh;
                var mr = markGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _matFloorOilMark;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
                markGo.SetActive(false);

                _floorMarkPool[i] = markGo;
                _floorMarkRenderers[i] = mr;
            }

            // 11. Wave 20 — Explosive Image-1 Directional Armor & Visor Shatter Shards Pool (3 faceted razor meshes, Zero-GC!)
            _razorShardMeshes = new[]
            {
                Track(BuildRazorShardMesh(0)), // Large jagged armor flake
                Track(BuildRazorShardMesh(1)), // Medium sharp triangular shard
                Track(BuildRazorShardMesh(2))  // Needle-sharp ceramic/glass splinter
            };
            for (int i = 0; i < ShatterPoolSize; i++)
            {
                _armorShardPool[i] = BuildShatterShardSystem($"ArmorShatterShards_{i}", _matArmorShardLit, isVisorGlass: false);
                _visorShardPool[i] = BuildShatterShardSystem($"VisorShatterShards_{i}", _matVisorGlassShard, isVisorGlass: true);
                _shatterDustPool[i] = BuildShatterDustSystem($"ShatterGlitterDust_{i}");
            }
        }

        private ParticleSystem BuildShatterShardSystem(string name, Material shardMat, bool isVisorGlass)
        {
            var ps = CreateParticleGo(name, _poolRoot);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.65f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6.0f, 15.0f);
            main.startSize = isVisorGlass
                ? new ParticleSystem.MinMaxCurve(0.032f, 0.088f)
                : new ParticleSystem.MinMaxCurve(0.045f, 0.125f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 2.15f;
            main.maxParticles = 64;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 26f;
            shape.radius = 0.045f;

            var rotLife = ps.rotationOverLifetime;
            rotLife.enabled = true;
            rotLife.separateAxes = true;
            rotLife.x = new ParticleSystem.MinMaxCurve(-16f, 16f);
            rotLife.y = new ParticleSystem.MinMaxCurve(-18f, 18f);
            rotLife.z = new ParticleSystem.MinMaxCurve(-16f, 16f);

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            var shrinkCurve = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(0.76f, 1f),
                new Keyframe(1f, 0f));
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, shrinkCurve);

            // Real floor collision bounce (Y = 0.012m, bounce 0.42, dampened slide across steel deck!)
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.Planes;
            col.SetPlane(0, _floorBouncePlane);
            col.bounce = 0.42f;
            col.dampen = 0.38f;
            col.lifetimeLoss = 0.04f;

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Mesh;
            rend.SetMeshes(_razorShardMeshes);
            rend.sharedMaterial = shardMat;
            rend.enableGPUInstancing = true;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            return ps;
        }

        private ParticleSystem BuildShatterDustSystem(string name)
        {
            var ps = CreateParticleGo(name, _poolRoot);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.2f, 11.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.024f);
            main.gravityModifier = 1.15f;
            main.maxParticles = 96;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 54f;
            shape.radius = 0.06f;

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            colLife.color = BuildFadeOutGradient(0.95f);

            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.Planes;
            col.SetPlane(0, _floorBouncePlane);
            col.bounce = 0.38f;
            col.dampen = 0.45f;

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = _matSparkAdditive;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        private static Mesh BuildRazorShardMesh(int variant)
        {
            var mesh = new Mesh { name = $"Mesh_Vfx_RazorShard_{variant}" };
            Vector3[] front;
            float thickness;
            if (variant == 0)
            {
                // Large jagged pentagon armor plate flake
                front = new[]
                {
                    new Vector3(-0.65f, -0.28f, 0f),
                    new Vector3( 0.52f, -0.45f, 0f),
                    new Vector3( 0.85f,  0.14f, 0f),
                    new Vector3( 0.12f,  0.62f, 0f),
                    new Vector3(-0.74f,  0.34f, 0f)
                };
                thickness = 0.09f;
            }
            else if (variant == 1)
            {
                // Medium sharp razor triangle shard
                front = new[]
                {
                    new Vector3(-0.48f, -0.35f, 0f),
                    new Vector3( 0.78f, -0.18f, 0f),
                    new Vector3(-0.08f,  0.74f, 0f)
                };
                thickness = 0.065f;
            }
            else
            {
                // Needle-sharp long ceramic/glass splinter
                front = new[]
                {
                    new Vector3(-0.18f, -0.78f, 0f),
                    new Vector3( 0.22f, -0.12f, 0f),
                    new Vector3( 0.04f,  0.96f, 0f),
                    new Vector3(-0.24f,  0.08f, 0f)
                };
                thickness = 0.045f;
            }

            int n = front.Length;
            var verts = new Vector3[n * 2];
            for (int i = 0; i < n; i++)
            {
                verts[i] = front[i] + new Vector3(0f, 0f, thickness * 0.5f);
                verts[n + i] = front[i] - new Vector3(0f, 0f, thickness * 0.5f);
            }

            var tris = new List<int>(n * 12);
            // Front & back faces
            for (int i = 1; i < n - 1; i++)
            {
                tris.Add(0); tris.Add(i + 1); tris.Add(i);
                tris.Add(n); tris.Add(n + i); tris.Add(n + i + 1);
            }
            // Razor beveled rim edges catching bright specular light
            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                tris.Add(i); tris.Add(next); tris.Add(n + next);
                tris.Add(i); tris.Add(n + next); tris.Add(n + i);
            }

            mesh.vertices = verts;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildHorizontalFloorQuadMesh()
        {
            var mesh = new Mesh { name = "Mesh_Vfx_FloorDecalQuad" };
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

        private void CreateMaterials()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");

            var sparkTex = Track(CreateSparkStreakTex(32, 128));
            var glowTex = Track(CreateSoftCloudTex(128, turbulent: false));
            var steamTex = Track(CreateSoftCloudTex(128, turbulent: true));
            var ringTex = Track(CreateShockRingTex(256));
            var oilTex = Track(CreateOilDropletTex(64));

            _matSparkAdditive = Track(CreateParticleMaterial("Mat_Vfx_SparkAdditive", shader, sparkTex, new Color(4.6f, 4.2f, 3.6f, 1f), additive: true));
            _matGlowAdditive = Track(CreateParticleMaterial("Mat_Vfx_GlowAdditive", shader, glowTex, new Color(4.2f, 4.0f, 3.6f, 1f), additive: true));
            _matRingAdditive = Track(CreateParticleMaterial("Mat_Vfx_RingAdditive", shader, ringTex, new Color(2.6f, 2.6f, 2.6f, 1f), additive: true));
            _matSteamAlpha = Track(CreateParticleMaterial("Mat_Vfx_SteamAlpha", shader, steamTex, Color.white, additive: false));
            _matOilAlpha = Track(CreateParticleMaterial("Mat_Vfx_OilAlpha", shader, oilTex, Color.white, additive: false));
            _matShrapnelHot = Track(CreateParticleMaterial("Mat_Vfx_ShrapnelHot", shader, oilTex, new Color(2.4f, 1.5f, 0.7f, 1f), additive: false));

            Shader shockShader = Shader.Find("Steelbond/VFX/ImpactShockwave");
            if (shockShader != null)
            {
                _matConcussionShockwave = Track(new Material(shockShader) { name = "Mat_Vfx_ConcussionShockwave" });
            }
            else
            {
                _matConcussionShockwave = _matRingAdditive;
            }

            // Wave 18 — Persistent Ring-Deck Battle Decal materials (URP Transparent Lit/Unlit, zero shadow casting)
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? shader;
            var oilMarkTex = Track(CreateSoftCloudTex(64, turbulent: true));
            _matFloorOilMark = Track(CreateParticleMaterial("Mat_Vfx_FloorOilMark", litShader, oilMarkTex, new Color(0.03f, 0.04f, 0.055f, 0.78f), additive: false));
            _matFloorOilMark.SetFloat("_Metallic", 0.35f);
            _matFloorOilMark.SetFloat("_Smoothness", 0.92f);

            var scorchTex = Track(CreateSparkStreakTex(32, 64));
            _matFloorScorchMark = Track(CreateParticleMaterial("Mat_Vfx_FloorScorchMark", litShader, scorchTex, new Color(0.06f, 0.045f, 0.035f, 0.68f), additive: false));
            _matFloorScorchMark.SetFloat("_Metallic", 0.15f);
            _matFloorScorchMark.SetFloat("_Smoothness", 0.25f);

            // Wave 20 — Glossy clearcoat armor shard & bright rimmed visor glass shard materials (GPU-instanced)
            Shader partLit = Shader.Find("Universal Render Pipeline/Particles/Lit") ?? litShader;
            _matArmorShardLit = Track(new Material(partLit) { name = "Mat_Vfx_ArmorShardLit", enableInstancing = true });
            _matArmorShardLit.SetColor("_BaseColor", Color.white);
            _matArmorShardLit.SetFloat("_Metallic", 0.72f);
            _matArmorShardLit.SetFloat("_Smoothness", 0.88f);
            _matArmorShardLit.SetFloat("_Cull", 0f);

            _matVisorGlassShard = Track(new Material(partLit) { name = "Mat_Vfx_VisorGlassShard", enableInstancing = true });
            _matVisorGlassShard.SetColor("_BaseColor", new Color(0.86f, 0.96f, 1.0f, 0.80f));
            _matVisorGlassShard.SetFloat("_Metallic", 0.25f);
            _matVisorGlassShard.SetFloat("_Smoothness", 0.96f);
            _matVisorGlassShard.SetFloat("_Surface", 1f);
            _matVisorGlassShard.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _matVisorGlassShard.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _matVisorGlassShard.SetFloat("_ZWrite", 0f);
            _matVisorGlassShard.SetFloat("_Cull", 0f);
            _matVisorGlassShard.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _matVisorGlassShard.EnableKeyword("_EMISSION");
            _matVisorGlassShard.SetColor("_EmissionColor", new Color(0.45f, 0.85f, 1.15f, 1f));
            _matVisorGlassShard.renderQueue = (int)RenderQueue.Transparent + 18;
        }

        private static Material CreateParticleMaterial(string name, Shader shader, Texture2D tex, Color baseColor, bool additive)
        {
            var mat = new Material(shader) { name = name };
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent + (additive ? 20 : 5);
            return mat;
        }

        private ParticleSystem BuildSparkBurstSystem(string name, int maxParticles, float minLife, float maxLife)
        {
            var ps = CreateParticleGo(name, _poolRoot);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(minLife, maxLife);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5.0f, 12.5f);
            // Localized 0.005-0.011m white-hot metallic sparks (0.15-0.50m Image 5 WRB shower, ZERO full-screen rays)
            main.startSize = new ParticleSystem.MinMaxCurve(0.005f, 0.011f);
            main.gravityModifier = 1.75f;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            // Tight 28-degree directional tangent fan cone off the fist-on-armor seam
            shape.angle = 28f;
            shape.radius = 0.024f;

            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.Planes;
            col.SetPlane(0, _floorBouncePlane);
            col.bounce = 0.45f;
            col.dampen = 0.34f;
            col.lifetimeLoss = 0.10f;

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            colOverLife.color = BuildSparkFadeGradient();

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = _matSparkAdditive;
            rend.renderMode = ParticleSystemRenderMode.Stretch;
            rend.velocityScale = 0.020f;
            rend.lengthScale = 1.25f;
            return ps;
        }

        private ParticleSystem BuildShrapnelFlakeSystem(string name)
        {
            var ps = CreateParticleGo(name, _poolRoot);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.72f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5.5f, 13.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.034f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.72f, 0.32f, 1f),
                new Color(0.28f, 0.32f, 0.38f, 1f));
            main.gravityModifier = 2.4f;
            main.maxParticles = 48;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 52f;
            shape.radius = 0.04f;

            var rotLife = ps.rotationOverLifetime;
            rotLife.enabled = true;
            rotLife.z = new ParticleSystem.MinMaxCurve(-14f, 14f);

            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.Planes;
            col.SetPlane(0, _floorBouncePlane);
            col.bounce = 0.42f;
            col.dampen = 0.45f;

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = _matShrapnelHot;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        private void SpawnConcussionShockwave(Vector3 pos, Vector3 punchNormal, float power01, bool isBlocked)
        {
            Quaternion ringRot = Quaternion.LookRotation(punchNormal.sqrMagnitude > 0.001f ? punchNormal.normalized : Vector3.forward, Vector3.up);
            // Translucent cool-white / pale-ice-cyan air-compression wave (max alpha <= 0.36, zero opaque yellow ring)
            Color primaryColor = isBlocked
                ? new Color(0.82f, 1.30f, 1.65f, 0.34f)
                : Color.Lerp(new Color(1.15f, 1.28f, 1.45f, 0.28f), new Color(1.35f, 1.42f, 1.52f, 0.36f), power01);

            LaunchShockwaveRing(
                pos,
                ringRot,
                delay: 0f,
                duration: 0.18f,
                startScale: 0.14f,
                endScale: Mathf.Lerp(0.78f, 1.15f, power01),
                hdrColor: primaryColor,
                thickness: 0.042f);

            // Subtle secondary delayed Aftershock Echo Ring (+0.07s, alpha <= 0.20)
            if (!isBlocked && power01 >= 0.45f)
            {
                LaunchShockwaveRing(
                    pos,
                    ringRot,
                    delay: 0.07f,
                    duration: 0.20f,
                    startScale: 0.14f,
                    endScale: Mathf.Lerp(0.95f, 1.38f, power01),
                    hdrColor: new Color(1.05f, 1.18f, 1.35f, 0.20f),
                    thickness: 0.032f);
            }
        }

        private void LaunchShockwaveRing(
            Vector3 pos,
            Quaternion rot,
            float delay,
            float duration,
            float startScale,
            float endScale,
            Color hdrColor,
            float thickness)
        {
            int idx = _concussionCursor;
            _concussionCursor = (_concussionCursor + 1) % ConcussionRingPoolSize;

            var slot = _concussionRings[idx];
            if (slot.Go == null) return;

            slot.Transform.SetPositionAndRotation(pos, rot);
            slot.Transform.localScale = new Vector3(startScale, startScale, startScale);
            slot.Active = true;
            slot.DelayRemaining = delay;
            slot.Elapsed = 0f;
            slot.Duration = duration;
            slot.StartScale = startScale;
            slot.EndScale = endScale;
            slot.HdrColor = hdrColor;
            slot.Thickness = thickness;

            slot.PropBlock.SetFloat(PropProgressId, 0f);
            slot.PropBlock.SetColor(PropColorId, hdrColor);
            slot.PropBlock.SetFloat(PropThicknessId, thickness);
            slot.Renderer.SetPropertyBlock(slot.PropBlock);
            slot.Go.SetActive(delay <= 0f);

            _concussionRings[idx] = slot;
        }

        private void EmitCoreContactFlare(Vector3 pos, float power01)
        {
            int idx = _sparkCursor;
            _sparkCursor = (_sparkCursor + 1) % SparkPoolSize;

            var flash = _flashPool[idx];
            flash.transform.SetPositionAndRotation(pos, Quaternion.identity);
            var fMain = flash.main;
            // Compact 0.20m crisp white-hot core flash (30ms) right on the contact seam
            fMain.startLifetime = 0.030f;
            float sz = Mathf.Lerp(0.16f, 0.24f, power01);
            fMain.startSize = new ParticleSystem.MinMaxCurve(sz * 0.85f, sz * 1.15f);
            fMain.startColor = new Color(1.0f, 0.99f, 0.95f, 1f);
            flash.Emit(1);
        }

        private void EmitShrapnelFlakes(Vector3 pos, Quaternion orient, int count, float speed)
        {
            int idx = _shrapnelCursor;
            _shrapnelCursor = (_shrapnelCursor + 1) % ShrapnelPoolSize;

            var ps = _shrapnelPool[idx];
            ps.transform.SetPositionAndRotation(pos, orient);
            var main = ps.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
            ps.Emit(count);
        }

        private static Mesh BuildUnitQuadMesh()
        {
            var mesh = new Mesh { name = "Mesh_Vfx_ShockwaveQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private ParticleSystem BuildFlashSystem(string name)
        {
            var ps = CreateParticleGo(name, _poolRoot);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = 0.11f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            main.maxParticles = 8;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.35f, 1f, 1.55f));

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            colLife.color = BuildFadeOutGradient(0.95f);

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = _matGlowAdditive;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        private ParticleSystem BuildGuardRingSystem(string name)
        {
            var ps = CreateParticleGo(name, _poolRoot);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = 0.24f;
            main.startSpeed = 0.1f;
            main.startSize = 0.95f;
            main.startColor = new Color(0.42f, 0.92f, 1.0f, 1f);
            main.maxParticles = 6;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.22f, 1f, 1.45f));

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            colLife.color = BuildFadeOutGradient(1.0f);

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = _matRingAdditive;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        private ParticleSystem BuildOilSpraySystem(string name)
        {
            var ps = CreateParticleGo(name, _poolRoot);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.055f, 0.13f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.04f, 0.06f, 0.09f, 0.92f),
                new Color(0.09f, 0.14f, 0.19f, 0.85f));
            main.gravityModifier = 1.95f;
            main.maxParticles = 64;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.05f;

            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.Planes;
            col.SetPlane(0, _floorBouncePlane);
            col.bounce = 0.12f;
            col.dampen = 0.82f;

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            colLife.color = BuildFadeOutGradient(0.92f);

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = _matOilAlpha;
            rend.renderMode = ParticleSystemRenderMode.Stretch;
            rend.velocityScale = 0.04f;
            rend.lengthScale = 1.5f;
            return ps;
        }

        private ParticleSystem BuildSmokePuffSystem(string name)
        {
            var ps = CreateParticleGo(name, _poolRoot);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.25f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.30f, 0.72f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.62f, 0.66f, 0.72f, 0.52f);
            main.gravityModifier = -0.18f;
            main.maxParticles = 40;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.18f;

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.4f, 1f, 2.2f));

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            colLife.color = BuildFadeOutGradient(0.55f);

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = _matSteamAlpha;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        private ParticleSystem BuildKnockdownRingSystem(string name)
        {
            var ps = CreateParticleGo(name, _poolRoot);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = 0.52f;
            main.startSpeed = 0f;
            main.startSize = 3.6f;
            main.startColor = new Color(1.0f, 0.76f, 0.42f, 0.95f);
            main.maxParticles = 4;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.15f, 1f, 1.35f));

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            colLife.color = BuildFadeOutGradient(0.95f);

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = _matRingAdditive;
            rend.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            return ps;
        }

        private ParticleSystem BuildKnockdownDustSystem(string name)
        {
            var ps = CreateParticleGo(name, _poolRoot);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.78f);
            main.startColor = new Color(0.58f, 0.62f, 0.68f, 0.45f);
            main.gravityModifier = 0.25f;
            main.maxParticles = 48;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.55f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.4f, 1f, 2.0f));

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            colLife.color = BuildFadeOutGradient(0.48f);

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = _matSteamAlpha;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        private ParticleSystem BuildWindupSteamSystem(string name)
        {
            var ps = CreateParticleGo(name, _poolRoot);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.58f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.34f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.84f, 0.90f, 0.96f, 0.48f);
            main.gravityModifier = -0.22f;
            main.maxParticles = 32;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 28f;
            shape.radius = 0.04f;

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.35f, 1f, 2.2f));

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            colLife.color = BuildFadeOutGradient(0.48f);

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = _matSteamAlpha;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        private ParticleSystem BuildFootstepRingSystem(string name)
        {
            var ps = CreateParticleGo(name, _poolRoot);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = 0.30f;
            main.startSpeed = 0f;
            main.startSize = 0.95f;
            main.startColor = new Color(0.68f, 0.78f, 0.88f, 0.38f);
            main.maxParticles = 4;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.25f, 1f, 1.35f));

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            colLife.color = BuildFadeOutGradient(0.42f);

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = _matRingAdditive;
            rend.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            return ps;
        }

        private ParticleSystem BuildFootstepDustSystem(string name)
        {
            var ps = CreateParticleGo(name, _poolRoot);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.65f, 1.65f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.32f);
            main.startColor = new Color(0.55f, 0.60f, 0.66f, 0.30f);
            main.gravityModifier = 0.15f;
            main.maxParticles = 24;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.18f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.45f, 1f, 1.85f));

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            colLife.color = BuildFadeOutGradient(0.32f);

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = _matSteamAlpha;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        private void EmitWindupOrImpactMist(Vector3 pos, Vector3 dir, int count, Color tint)
        {
            if (_poolRoot == null) InitializePools();
            var ps = _windupSteamPool[_windupSteamCursor];
            _windupSteamCursor = (_windupSteamCursor + 1) % WindupSteamPoolSize;
            Vector3 d = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.up;
            ps.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(d, Vector3.up));
            var main = ps.main;
            main.startColor = tint;
            ps.Emit(count);
        }

        private void HandleHitLanded(AttackHitInfo hit)
        {
            SpawnHitSparks(hit);
        }

        private void HandleArmorDetached(int fighterIndex, BodyPartId part, Transform plateTransform, Vector3 impulse)
        {
            Vector3 pos = plateTransform != null ? plateTransform.position : ResolvePartPosition(fighterIndex, part);
            SpawnArmorDebrisBurst(pos, impulse, part);
        }

        private void HandleLimbDamageUpdated(int fighterIndex, PartDurabilityState state)
        {
            RobotRigRefs rig = ResolveFighterRig(fighterIndex);
            if (rig == null) return;
            Transform anchor = rig.GetPrimaryVfxAnchor(state.Part);
            UpdatePersistentLimbEmitter(fighterIndex, state.Part, anchor, state.Damage01, state.Heat01);
        }

        private void HandleVitalsUpdated(RobotVitalsSnapshot snapshot)
        {
            if (snapshot == null) return;
            RobotRigRefs rig = ResolveFighterRig(snapshot.FighterIndex);
            if (rig == null) return;

            UpdatePersistentLimbEmitter(snapshot.FighterIndex, BodyPartId.Head, rig.GetPrimaryVfxAnchor(BodyPartId.Head), snapshot.Head.Damage01, snapshot.Head.Heat01);
            UpdatePersistentLimbEmitter(snapshot.FighterIndex, BodyPartId.TorsoCore, rig.GetPrimaryVfxAnchor(BodyPartId.TorsoCore), snapshot.TorsoCore.Damage01, Mathf.Max(snapshot.TorsoCore.Heat01, snapshot.CoreHeat / 100f));
            UpdatePersistentLimbEmitter(snapshot.FighterIndex, BodyPartId.LeftArm, rig.GetPrimaryVfxAnchor(BodyPartId.LeftArm), snapshot.LeftArm.Damage01, snapshot.LeftArm.Heat01);
            UpdatePersistentLimbEmitter(snapshot.FighterIndex, BodyPartId.RightArm, rig.GetPrimaryVfxAnchor(BodyPartId.RightArm), snapshot.RightArm.Damage01, snapshot.RightArm.Heat01);
            UpdatePersistentLimbEmitter(snapshot.FighterIndex, BodyPartId.Legs, rig.GetPrimaryVfxAnchor(BodyPartId.Legs), snapshot.Legs.Damage01, snapshot.Legs.Heat01);
        }

        private void HandleKnockdownStarted(int fighterIndex, BodyPartId causePart, KnockdownRecoveryStyle style)
        {
            RobotRigRefs rig = ResolveFighterRig(fighterIndex);
            Vector3 pos = rig != null ? rig.transform.position : Vector3.zero;
            Vector3 dir = rig != null ? rig.transform.forward : Vector3.forward;
            SpawnKnockdownShockwave(pos);
            SpawnFloorBattleMark(pos, dir, isOilLeak: true, scale: 1.35f);
        }

        private void HandleArenaHazardChanged(ArenaHazardMode mode)
        {
            SetArenaHazardVfx(mode);
        }

        private void HandleGamePhaseChanged(GameMatchPhase prev, GameMatchPhase next)
        {
            if (next == GameMatchPhase.HangarInspect)
            {
                ClearAllPersistentEffects();
            }
            else if (next == GameMatchPhase.RoundIntro && (prev == GameMatchPhase.HangarInspect || prev == GameMatchPhase.MatchResult))
            {
                ClearFloorBattleMarks();
            }
        }

        private void HandleShowcaseActionRequested(VoiceActionBinding binding)
        {
            if (binding == null || !isActiveAndEnabled) return;
            StartCoroutine(ShowcaseFeedbackCoroutine(binding));
        }

        private void HandleHeavyWindupStarted(int fighterIndex, AttackType attack, BodyPartId windupLimb, float windupDuration)
        {
            if (_poolRoot == null) InitializePools();
            var rig = ResolveFighterRig(fighterIndex);
            if (rig == null) return;

            Transform ventJoint = windupLimb == BodyPartId.LeftArm
                ? (rig.LeftShoulder != null ? rig.LeftShoulder : rig.ChestCore)
                : windupLimb == BodyPartId.RightArm
                    ? (rig.RightShoulder != null ? rig.RightShoulder : rig.ChestCore)
                    : windupLimb == BodyPartId.Legs
                        ? (rig.Pelvis != null ? rig.Pelvis : rig.RightHip)
                        : rig.ChestCore;

            Vector3 origin = ventJoint != null ? ventJoint.position : rig.transform.position + Vector3.up * 1.55f;
            Vector3 ventDir = (Vector3.up * 0.72f - rig.transform.forward * 0.65f).normalized;
            bool isOverdrive = attack == AttackType.OverdriveHaymaker;
            Color steamColor = isOverdrive
                ? new Color(1.0f, 0.84f, 0.62f, 0.52f)
                : new Color(0.80f, 0.90f, 0.98f, 0.46f);

            EmitWindupOrImpactMist(origin, ventDir, isOverdrive ? 14 : 9, steamColor);
        }

        private void HandleCounterBreakerLanded(int attackerIndex, int defenderIndex, Vector3 hitPoint)
        {
            if (_poolRoot == null) InitializePools();
            Vector3 pos = hitPoint.sqrMagnitude > 0.001f ? hitPoint : ResolvePartPosition(defenderIndex, BodyPartId.TorsoCore);
            Quaternion orient = Quaternion.identity;

            // Electric cyan + molten gold double shockwave ring
            var ringA = _guardRingPool[_guardCursor];
            _guardCursor = (_guardCursor + 1) % GuardPoolSize;
            ringA.transform.SetPositionAndRotation(pos, orient);
            var mA = ringA.main;
            mA.startColor = new Color(0.28f, 0.95f, 1.0f, 1f);
            mA.startSize = 1.65f;
            ringA.Emit(2);

            var ringB = _guardRingPool[_guardCursor];
            _guardCursor = (_guardCursor + 1) % GuardPoolSize;
            ringB.transform.SetPositionAndRotation(pos, orient);
            var mB = ringB.main;
            mB.startColor = new Color(1.0f, 0.82f, 0.25f, 1f);
            mB.startSize = 1.25f;
            ringB.Emit(2);

            // Dramatic 90-spark white-cyan-gold steel explosion
            EmitSparks(pos, Quaternion.LookRotation(Vector3.up), 90,
                new Color(0.88f, 0.99f, 1.0f, 1f),
                new Color(1.0f, 0.72f, 0.16f, 1f),
                12.5f);
        }

        private void HandleGuardCrushed(int brokenFighterIndex, Vector3 hitPoint)
        {
            if (_poolRoot == null) InitializePools();
            Vector3 pos = hitPoint.sqrMagnitude > 0.001f ? hitPoint : ResolvePartPosition(brokenFighterIndex, BodyPartId.TorsoCore);

            // Crimson-amber shield-shatter shock ring
            var ring = _guardRingPool[_guardCursor];
            _guardCursor = (_guardCursor + 1) % GuardPoolSize;
            ring.transform.SetPositionAndRotation(pos, Quaternion.identity);
            var rm = ring.main;
            rm.startColor = new Color(1.0f, 0.26f, 0.12f, 1f);
            rm.startSize = 1.75f;
            ring.Emit(3);

            EmitSparks(pos, Quaternion.LookRotation(Vector3.up), 58,
                new Color(1.0f, 0.86f, 0.45f, 1f),
                new Color(1.0f, 0.22f, 0.08f, 1f),
                10.5f);

            EmitWindupOrImpactMist(pos, Vector3.up, 12, new Color(0.95f, 0.56f, 0.36f, 0.45f));
        }

        private void HandleUnderdogSurgeChanged(int fighterIndex, bool active)
        {
            if (fighterIndex < 0 || fighterIndex >= _surgeEmitters.Length) return;
            if (_poolRoot == null) InitializePools();

            if (!active)
            {
                if (_surgeEmitters[fighterIndex].Sparks != null) SetEmitterRate(_surgeEmitters[fighterIndex].Sparks, 0f);
                if (_surgeEmitters[fighterIndex].Steam != null) SetEmitterRate(_surgeEmitters[fighterIndex].Steam, 0f);
                return;
            }

            var rig = ResolveFighterRig(fighterIndex);
            if (rig == null) return;
            Transform anchor = rig.GetPrimaryVfxAnchor(BodyPartId.TorsoCore);
            if (anchor == null) anchor = rig.ChestCore != null ? rig.ChestCore : rig.transform;

            if (_surgeEmitters[fighterIndex].Sparks == null || _surgeEmitters[fighterIndex].Steam == null)
            {
                _surgeEmitters[fighterIndex] = CreatePersistentLimbEmitterPair(anchor, $"UnderdogSurge_F{fighterIndex}");
            }
            else if (_surgeEmitters[fighterIndex].Anchor != anchor)
            {
                _surgeEmitters[fighterIndex].Anchor = anchor;
                _surgeEmitters[fighterIndex].Sparks.transform.SetParent(anchor, false);
                _surgeEmitters[fighterIndex].Sparks.transform.localPosition = Vector3.zero;
                _surgeEmitters[fighterIndex].Steam.transform.SetParent(anchor, false);
                _surgeEmitters[fighterIndex].Steam.transform.localPosition = Vector3.zero;
            }

            Color surgeColorA = fighterIndex == 0
                ? new Color(0.32f, 0.94f, 1.0f, 0.95f)
                : new Color(0.22f, 0.96f, 0.58f, 0.95f);
            Color surgeColorB = fighterIndex == 0
                ? new Color(0.14f, 0.65f, 1.0f, 0.85f)
                : new Color(1.0f, 0.66f, 0.16f, 0.85f);

            var spMain = _surgeEmitters[fighterIndex].Sparks.main;
            spMain.startColor = new ParticleSystem.MinMaxGradient(surgeColorA, surgeColorB);
            SetEmitterRate(_surgeEmitters[fighterIndex].Sparks, 9f);

            var stMain = _surgeEmitters[fighterIndex].Steam.main;
            stMain.startColor = new Color(surgeColorA.r, surgeColorA.g, surgeColorA.b, 0.24f);
            SetEmitterRate(_surgeEmitters[fighterIndex].Steam, 8f);
        }

        private void HandleFootstepPlanted(int fighterIndex, Vector3 footWorldPos, float heaviness01)
        {
            if (_poolRoot == null) InitializePools();
            float h = Mathf.Clamp01(heaviness01);
            if (h < 0.18f) return;

            Vector3 floorPos = new Vector3(footWorldPos.x, 0.025f, footWorldPos.z);
            int idx = _footstepCursor;
            _footstepCursor = (_footstepCursor + 1) % FootstepPoolSize;

            var ring = _footstepRingPool[idx];
            ring.transform.SetPositionAndRotation(floorPos, Quaternion.identity);
            var rm = ring.main;
            rm.startSize = Mathf.Lerp(0.55f, 1.25f, h);
            rm.startColor = _currentHazardMode == ArenaHazardMode.Rain
                ? new Color(0.75f, 0.94f, 1.0f, 0.55f * h)
                : _currentHazardMode == ArenaHazardMode.OilSlick
                    ? new Color(0.35f, 0.55f, 0.72f, 0.42f * h)
                    : new Color(0.85f, 0.78f, 0.66f, 0.32f * h);
            ring.Emit(1);

            if (_currentHazardMode == ArenaHazardMode.OilSlick)
            {
                SpawnOilSprayBurst(floorPos + Vector3.up * 0.03f, Vector3.up, Mathf.RoundToInt(Mathf.Lerp(4f, 10f, h)));
            }
            else
            {
                var dust = _footstepDustPool[idx];
                dust.transform.SetPositionAndRotation(floorPos, Quaternion.identity);
                dust.Emit(Mathf.RoundToInt(Mathf.Lerp(4f, 11f, h)));
            }
        }

        private IEnumerator ShowcaseFeedbackCoroutine(VoiceActionBinding binding)
        {
            yield return new WaitForSeconds(0.14f);
            var rig = ResolveFighterRig(0);
            if (rig == null) yield break;

            VoiceActionKind kind = binding.ActionKind;
            if (kind == VoiceActionKind.CustomCombo && binding.ComboSteps != null && binding.ComboSteps.Length > 0)
                kind = binding.ComboSteps[0];

            bool isKick = kind == VoiceActionKind.LowLegKick || kind == VoiceActionKind.FrontPushKick
                       || kind == VoiceActionKind.RoundhouseKick || kind == VoiceActionKind.KneeStrike;
            bool isDefense = kind == VoiceActionKind.HighGuard || kind == VoiceActionKind.LowGuard
                          || kind == VoiceActionKind.SlipLeft || kind == VoiceActionKind.SlipRight
                          || kind == VoiceActionKind.StepForward || kind == VoiceActionKind.StepBack
                          || kind == VoiceActionKind.CircleLeft || kind == VoiceActionKind.CircleRight;
            if (isDefense) yield break;

            bool isHeavy = kind == VoiceActionKind.OverdriveHaymaker || kind == VoiceActionKind.Uppercut
                        || kind == VoiceActionKind.RoundhouseKick || kind == VoiceActionKind.FrontPushKick
                        || kind == VoiceActionKind.LeftHook || kind == VoiceActionKind.RightHook;

            Transform emitter = rig.RightFist != null ? rig.RightFist : rig.ChestCore;
            if (kind == VoiceActionKind.LeftJab || kind == VoiceActionKind.LeftHook)
                emitter = rig.LeftFist != null ? rig.LeftFist : emitter;
            else if (kind == VoiceActionKind.KneeStrike)
                emitter = rig.RightKnee != null ? rig.RightKnee : rig.Pelvis;
            else if (isKick)
                emitter = rig.RightFoot != null ? rig.RightFoot : rig.RightShin;

            Vector3 pos = emitter != null ? emitter.position : rig.transform.position + Vector3.up * 1.3f;
            SpawnShowcaseStrikeFeedback(pos, rig.transform.forward, isHeavy, isKick);
        }

        private RobotRigRefs ResolveFighterRig(int fighterIndex)
        {
            if (fighterIndex == 0 && _playerRig != null) return _playerRig;
            if (fighterIndex == 1 && _opponentRig != null) return _opponentRig;

            var rigs = Object.FindObjectsByType<RobotRigRefs>();
            for (int i = 0; i < rigs.Length; i++)
            {
                if (rigs[i].FighterIndex == 0) _playerRig = rigs[i];
                else if (rigs[i].FighterIndex == 1) _opponentRig = rigs[i];
            }
            return fighterIndex == 0 ? _playerRig : _opponentRig;
        }

        private int ResolveFighterIndexFromTransform(Transform t)
        {
            if (t == null) return 0;
            var rig = t.GetComponentInParent<RobotRigRefs>();
            return rig != null ? rig.FighterIndex : 0;
        }

        private Vector3 ResolvePartPosition(int fighterIndex, BodyPartId part)
        {
            var rig = ResolveFighterRig(fighterIndex);
            if (rig == null) return new Vector3(0f, 1.35f, 0f);
            var anchor = rig.GetPrimaryVfxAnchor(part);
            return anchor != null ? anchor.position : rig.transform.position + Vector3.up * 1.35f;
        }

        private T Track<T>(T asset) where T : Object
        {
            if (asset != null) _ownedAssets.Add(asset);
            return asset;
        }

        private static ParticleSystem CreateParticleGo(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        private static void SetEmitterRate(ParticleSystem ps, float rate)
        {
            if (ps == null) return;
            var em = ps.emission;
            if (rate > 0.05f)
            {
                em.enabled = true;
                em.rateOverTime = rate;
                if (!ps.isPlaying) ps.Play();
            }
            else
            {
                em.enabled = false;
                if (ps.isPlaying) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private static Texture2D CreateSparkStreakTex(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false, false) { name = "Tex_Vfx_SparkNeedle" };
            var px = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float ny = ((float)y / (height - 1)) * 2f - 1f;
                // Tapered incandescent needle: bright hot tip fading smoothly down a razor-thin tail
                float longFade = Mathf.Clamp01(1f - Mathf.Pow(Mathf.Abs(ny), 1.45f));
                for (int x = 0; x < width; x++)
                {
                    float nx = ((float)x / (width - 1)) * 2f - 1f;
                    // Razor-sharp horizontal core (zero blobby oval)
                    float crossCore = Mathf.Exp(-(nx * nx) * 18.0f);
                    float a = Mathf.Clamp01(crossCore * longFade);
                    px[y * width + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels32(px);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateSoftCloudTex(int size, bool turbulent)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false) { name = turbulent ? "Tex_Vfx_SteamCloud" : "Tex_Vfx_SoftGlow" };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = (float)y / (size - 1);
                float py = v * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / (size - 1);
                    float pxCoord = u * 2f - 1f;
                    float r = Mathf.Sqrt(pxCoord * pxCoord + py * py);
                    float falloff = Mathf.Pow(Mathf.Clamp01(1f - r), turbulent ? 1.55f : 2.35f);
                    if (turbulent)
                    {
                        float wisp = 0.65f + 0.35f * Mathf.PerlinNoise(u * 4.5f + 1.3f, v * 4.5f + 2.7f);
                        falloff *= wisp;
                    }
                    px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(falloff));
                }
            }
            tex.SetPixels32(px);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateShockRingTex(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false) { name = "Tex_Vfx_ShockRing" };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float py = ((float)y / (size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float pxCoord = ((float)x / (size - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(pxCoord * pxCoord + py * py);
                    float outerRing = Mathf.Clamp01(1f - Mathf.Abs(r - 0.76f) / 0.14f);
                    float innerHalo = Mathf.Clamp01(1f - Mathf.Abs(r - 0.56f) / 0.12f) * 0.35f;
                    float a = Mathf.Clamp01(outerRing * outerRing + innerHalo);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels32(px);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D CreateOilDropletTex(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false) { name = "Tex_Vfx_OilDroplet" };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float py = ((float)y / (size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float pxCoord = ((float)x / (size - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(pxCoord * pxCoord + py * py);
                    float alpha = 1f - Mathf.SmoothStep(0.55f, 0.92f, r);
                    // Tiny bright specular catchlight on the oil droplet
                    float spec = Mathf.Clamp01(1f - Mathf.Sqrt((pxCoord + 0.25f) * (pxCoord + 0.25f) + (py - 0.25f) * (py - 0.25f)) * 3.8f);
                    float lum = Mathf.Lerp(0.18f, 0.95f, spec * spec);
                    px[y * size + x] = new Color(lum, lum * 1.05f, lum * 1.15f, alpha);
                }
            }
            tex.SetPixels32(px);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, false);
            return tex;
        }

        private static Gradient BuildSparkFadeGradient()
        {
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(new Color(1f, 0.72f, 0.28f), 0.45f),
                    new GradientColorKey(new Color(0.95f, 0.28f, 0.05f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.9f, 0.6f),
                    new GradientAlphaKey(0f, 1f)
                });
            return g;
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
                    new GradientAlphaKey(peakAlpha * 0.7f, 0.7f),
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
                    new GradientAlphaKey(startAlpha * 0.5f, 0.55f),
                    new GradientAlphaKey(0f, 1f)
                });
            return g;
        }
    }
}

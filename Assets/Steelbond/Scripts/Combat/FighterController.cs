using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Steelbond.Core;
using Steelbond.RobotArt;
using Steelbond.Arena;
using Steelbond.VFX;
using Steelbond.Audio;
using Steelbond.Cameras;

namespace Steelbond.Combat
{
    /// <summary>
    /// Core fighter brain & combat controller (attached to both Player and Opponent robots).
    /// Handles:
    /// - Ring movement (8.4m x 8.4m bounds [-3.75, +3.75], opponent separation, facing)
    /// - Arena Hazard physics (Dry traction, OilSlick drift & whiff stumble, Rain cooling & electric stun)
    /// - Player Keyboard/Mouse + Gamepad controls (Unity 6 InputSystem with null-safe checks)
    /// - Voice Tactical Command combo queue with Bond & Proficiency bonuses
    /// - 4-phase punch execution (Telegraph -> Active -> HitHold -> Recoil), guard/slip resolution,
    ///   per-fighter Hit-Stop freeze (45-80ms), LimbDamageController integration, VFX/Audio/Camera triggers,
    ///   and QA test helpers (ForceTestKnockdown, ApplyTestDamage).
    /// </summary>
    [DisallowMultipleComponent]
    public class FighterController : MonoBehaviour, IFighterBrain
    {
        private struct AttackSpec
        {
            public AttackType Type;
            public BodyPartId AttackingArm;
            public BodyPartId DefaultTarget;
            public BodyPartId AlternateTarget;
            public float AlternateChance;
            public float BaseDamage;
            public float StaminaCost;
            public float HeatGenerated;
            public float BalanceDamage;
            public float TelegraphDuration;
            public float ActiveDuration;
            public float HitHoldDuration;
            public float RecoilDuration;
            public float ReachMeters;
            public float LungeDistance;
            public float HitStopSeconds;
            public bool IsHeavy;
            public bool IsHighAttack;
            public bool IsHeavyWindup;
        }

        private struct QueuedStrike
        {
            public AttackType Attack;
            public BodyPartId PreferredTarget;
            public bool UseExplicitTarget;
            public bool FromVoiceCommand;
            public float DamageBonusMultiplier;
            public float SpeedBonusMultiplier;
            public int VoiceTokenId;
        }

        private struct QueuedTacticalAction
        {
            public VoiceActionKind Kind;
            public float DamageBonusMultiplier;
            public float SpeedBonusMultiplier;
            public int VoiceTokenId;
        }

        private struct VoiceTickerEntry
        {
            public int TokenId;
            public string LabelVn;
            public VoiceActionKind Kind;
            public int Status; // 0 = Queued, 1 = Executing, 2 = Completed
        }

        private static readonly List<FighterController> RegisteredFighters = new List<FighterController>(4);

        // Wave 18 Combat Feel Static Events & Mutual Clash Constants (all cleared in ClearStaticRegistry!)
        public const float FistClashGlobalCooldownSeconds = 0.65f;
        public const float PerfectParryWindowSeconds = 0.16f;
        public const float CounterBuffDamageMultiplier = 1.35f;

        public static float LastFistClashTime = -10f;
        public static event Action<Vector3> OnFistClash;
        public static event Action<FighterController, Vector3, Vector3> OnPerfectParry;
        public static event Action<Vector3, Vector3, bool, float> OnFloorBattleMarkRequested;
        public static event Action<Vector3, Vector3, Color, bool, float> OnArmorShatterRequested;

        public static void RequestFloorBattleMark(Vector3 worldPos, Vector3 dir, bool isOilLeak, float scale)
        {
            OnFloorBattleMarkRequested?.Invoke(worldPos, dir, isOilLeak, scale);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStaticRegistry()
        {
            RegisteredFighters.Clear();
            LastFistClashTime = -10f;
            OnFistClash = null;
            OnPerfectParry = null;
            OnFloorBattleMarkRequested = null;
            OnArmorShatterRequested = null;
        }

        public static IReadOnlyList<FighterController> AllFighters => RegisteredFighters;

        public static FighterController GetFighterByIndex(int index)
        {
            for (int i = 0; i < RegisteredFighters.Count; i++)
            {
                if (RegisteredFighters[i] != null && RegisteredFighters[i].FighterIndex == index)
                {
                    return RegisteredFighters[i];
                }
            }
            return null;
        }

        [Header("Core References")]
        [SerializeField] private RobotRigRefs rigRefs;
        [SerializeField] private LimbDamageController limbDamage;
        [SerializeField] private ProceduralBoxingAnimator boxingAnimator;
        [SerializeField] private RobotActiveRagdollController activeRagdoll;
        [SerializeField] private RobotPartImpactDriver impactDriver;
        [SerializeField] private Transform opponentTransform;

        [Header("Identity & Control")]
        [SerializeField] private int fighterIndex;
        [SerializeField] private bool isPlayerControlled;
        [SerializeField] private bool isEnabled = true;

        [Header("Ring Movement & Bounds")]
        [SerializeField] private float ringHalfExtent = 3.75f;
        [SerializeField] private float baseMoveSpeed = 3.15f;
        [SerializeField] private float separationRadius = 0.56f;
        [SerializeField] private float turnSpeedDegrees = 420f;

        [Header("Combat State")]
        [SerializeField] private GameMatchPhase currentPhase = GameMatchPhase.HangarInspect;
        [SerializeField] private ArenaHazardMode currentHazard = ArenaHazardMode.Dry;

        private FighterController _opponentController;
        private Vector3 _worldVelocity;
        private Vector3 _knockbackVelocity;
        private float _bootScrapeFxCooldown;
        private Vector2 _externalMoveInput;
        private GuardState _activeGuard = GuardState.None;
        private float _highGuardRaisedTime = -10f;
        private float _parrySlowMoTimer;
        private bool _ownsParrySlowMo;
        private float _slipTimer;
        private float _slipCooldown;
        private float _forcedGuardTimer;
        private float _counterBuffTimer;
        private float _wakeupInvulnTimer;
        private float _hitStopTimer;
        private float _stumbleLockTimer;
        private float _guardCrushTimer;
        private float _counterStaggerTimer;
        private float _servoWhirCooldown;
        private bool _isReplayPaused;

        // Active attack state
        private bool _isAttacking;
        private AttackSpec _currentSpec;
        private QueuedStrike _currentStrike;
        private AttackMotionPhase _attackPhase = AttackMotionPhase.None;
        private float _attackPhaseElapsed;
        private bool _hitResolvedThisSwing;
        private bool _wasBlockedThisSwing;
        private float _activePhaseNormalizedT;
        private float _recoilOverextensionMultiplier = 1f;
        private Vector3 _lungeDirection;

        // Wave 13 Zeus Post-Fight Stalk driver
        private bool _isVictoryStalkDriving;
        private float _victoryStalkDriverElapsed;
        private Vector3 _victoryStalkDir = Vector3.forward;

        // Centimetre-accurate 120Hz swept SphereCast strike state
        private StrikeVolume _leftGloveVolume;
        private StrikeVolume _rightGloveVolume;
        private StrikeVolume _leftShinVolume;
        private StrikeVolume _rightShinVolume;
        private StrikeVolume _leftKneeVolume;
        private StrikeVolume _rightKneeVolume;
        private StrikeVolume _activeStrikeVolume;
        private Vector3 _prevStrikeWorldCenter;
        private bool _hasPrevStrikeWorldCenter;
        private float _peakStrikeSpeedMps;
        private int _strikeQueryMask;
        private readonly RaycastHit[] _sphereCastBuffer = new RaycastHit[24];
        private readonly Collider[] _overlapBuffer = new Collider[24];
        private SelfCollisionCapsule[] _ownSelfCapsules = Array.Empty<SelfCollisionCapsule>();
        private BodyPartHitbox[] _ownArmorHitboxes = Array.Empty<BodyPartHitbox>();
        private readonly RobotSolidBodyHull _solidHull = new RobotSolidBodyHull();
        private bool _opponentCapsulesBound;

        // QA / Verification telemetry
        private AttackHitInfo _lastHitInfo;
        private float _lastContactSurfaceDistanceMeters;
        private float _lastImpactSpeedMps;
        private int _whiffCount;
        private int _counterBreakerCount;
        private int _guardCrushCount;
        private int _comboLinkCancelCount;
        private int _shadowStrikesExecutedCount;
        private int _shadowGuardTransitionsCount;
        private int _voiceChainStepsCompletedCount;

        // Wave 11 Atom Shadowing state
        private bool _shadowWasControllingGuard;
        private GuardState _lastShadowGuardState = GuardState.None;

        // Combo, Voice Command & Live 8-Step Noisy-Boy Ticker queue
        private readonly Queue<QueuedStrike> _attackQueue = new Queue<QueuedStrike>(8);
        private readonly Queue<QueuedTacticalAction> _tacticalQueue = new Queue<QueuedTacticalAction>(10);
        private readonly List<VoiceTickerEntry> _voiceTickerEntries = new List<VoiceTickerEntry>(8);
        private readonly List<int> _hangarShowcaseTokenIds = new List<int>(8);
        private int _nextVoiceTokenId = 1;
        private int _activeVoiceTokenId;
        private string _voiceTickerEngineSummary = string.Empty;
        private float _voiceTickerAutoClearTimer;
        private bool _voiceTickerHasActiveDisplay;
        private Vector2 _voiceMoveOverride;
        private float _voiceMoveTimer;
        private float _lastVoiceBindingTime = -10f;
        private float _voiceExecutionDelayTimer;
        private VoiceCommandSlot _pendingVoiceSlot;

        // Events for Match Director integration
        public event Action<FighterController, BodyPartId, AttackHitInfo> OnKnockdownTriggered;
        public event Action<int, FightStoppageReason> OnStoppageTriggered;

        // IFighterBrain properties
        public int FighterIndex => fighterIndex;
        public bool IsPlayerControlled
        {
            get => isPlayerControlled;
            set => isPlayerControlled = value;
        }
        public bool IsEnabled
        {
            get => isEnabled;
            set => isEnabled = value;
        }
        public RobotVitalsSnapshot CurrentVitals => limbDamage != null ? limbDamage.Vitals : null;

        // Additional helpful read-only properties for AI, UI & MatchDirector
        public RobotRigRefs Rig => rigRefs;
        public LimbDamageController LimbDamage => limbDamage;
        public ProceduralBoxingAnimator BoxingAnimator => boxingAnimator;
        public RobotActiveRagdollController ActiveRagdoll => activeRagdoll;
        public RobotPartImpactDriver ImpactDriver => impactDriver != null ? impactDriver : (impactDriver = GetComponent<RobotPartImpactDriver>());
        public bool IsActiveRagdollRunning => activeRagdoll != null && activeRagdoll.IsActiveRagdollRunning;
        public string LastRagdollCollapseMode => activeRagdoll != null ? activeRagdoll.LastRagdollCollapseMode : "None";
        public int ActiveRagdollBoneCount => activeRagdoll != null ? activeRagdoll.ActiveRagdollBoneCount : 0;
        public FighterController Opponent => ResolveOpponent();
        public Transform OpponentTransform => opponentTransform;
        public GuardState CurrentGuard => _activeGuard;
        public bool IsAttacking => _isAttacking;
        public AttackMotionPhase CurrentAttackPhase => _attackPhase;
        public AttackType CurrentAttackType => _currentSpec.Type;
        public bool IsKnockedDown => limbDamage != null && limbDamage.Vitals != null && limbDamage.Vitals.IsKnockedDown;
        public bool IsInHeavyWindup => _isAttacking && _attackPhase == AttackMotionPhase.Telegraph && _currentSpec.IsHeavyWindup;
        public bool IsGuardCrushed => _guardCrushTimer > 0f || (limbDamage != null && limbDamage.IsGuardCrushed);
        public bool IsCounterStaggered => _counterStaggerTimer > 0f;
        public bool IsStaggerLocked => _guardCrushTimer > 0f || _counterStaggerTimer > 0f || _stumbleLockTimer > 0f;
        public bool IsInCounterWindow => _isAttacking && (_attackPhase == AttackMotionPhase.Telegraph || _attackPhase == AttackMotionPhase.Recoil);
        public bool IsSlipping => _slipTimer > 0f && (_activeGuard == GuardState.SlipLeft || _activeGuard == GuardState.SlipRight);
        public GameMatchPhase CurrentPhase => currentPhase;
        public ArenaHazardMode CurrentHazard => currentHazard;
        public AttackHitInfo LastHitInfo => _lastHitInfo;
        public float LastContactSurfaceDistanceMeters => _lastContactSurfaceDistanceMeters;
        public float LastHitVisualSurfaceGapMeters { get; private set; }
        public float LastImpactSpeedMps => _lastImpactSpeedMps;
        public int WhiffCount => _whiffCount;
        public int CounterBreakerCount => _counterBreakerCount;
        public int GuardCrushCount => _guardCrushCount;
        public int ComboLinkCancelCount => _comboLinkCancelCount;
        public int TacticalQueueCount => currentPhase == GameMatchPhase.Fighting
            ? (_tacticalQueue.Count + _attackQueue.Count)
            : (boxingAnimator != null && boxingAnimator.IsShowcaseActionActive
                ? Mathf.Max(0, boxingAnimator.ShowcaseStepCount - boxingAnimator.ShowcaseCurrentStepIndex)
                : 0);
        public bool IsShadowFrameActive => boxingAnimator != null && boxingAnimator.IsShadowFrameActive;
        public Vector3 LiveShadowLeftHandWorld => boxingAnimator != null ? boxingAnimator.LiveShadowLeftHandWorld : Vector3.zero;
        public Vector3 LiveShadowRightHandWorld => boxingAnimator != null ? boxingAnimator.LiveShadowRightHandWorld : Vector3.zero;
        public int ShadowStrikesExecutedCount => _shadowStrikesExecutedCount;
        public int ShadowGuardTransitionsCount => _shadowGuardTransitionsCount;
        public int VoiceChainStepsCompletedCount => _voiceChainStepsCompletedCount;
        public bool LastStrikeWasSmothered { get; private set; }
        public int SmotheredPunchCount { get; private set; }
        public bool IsChinExposedInDanger => currentPhase == GameMatchPhase.Fighting && !IsKnockedDown && _activeGuard != GuardState.HighGuard && !IsSlipping && _wakeupInvulnTimer <= 0f;
        public bool LastKnockdownWasFlashChin { get; private set; }
        public int FlashKnockdownCount { get; private set; }
        public int FistClashCount { get; private set; }
        public int PerfectParryCount { get; private set; }
        public bool IsCounterBuffActive => _counterBuffTimer > 0f;
        public float CounterDamageMultiplier => _counterBuffTimer > 0f ? CounterBuffDamageMultiplier : 1.0f;
        public bool IsInPerfectParryWindow => _activeGuard == GuardState.HighGuard && (Time.time - _highGuardRaisedTime) <= PerfectParryWindowSeconds;
        public bool IsActivelySwingingPunch => _isAttacking && _attackPhase == AttackMotionPhase.Active && (_currentSpec.AttackingArm == BodyPartId.LeftArm || _currentSpec.AttackingArm == BodyPartId.RightArm);
        public bool IsPlayingVictoryStalk => _isVictoryStalkDriving || (boxingAnimator != null && boxingAnimator.IsPlayingVictoryStalk);
        public float VictoryHeadTurnYawDeg => boxingAnimator != null ? boxingAnimator.VictoryHeadTurnYawDeg : 0f;
        public bool IsReplayPaused => _isReplayPaused;
        public float RingOuterExtent => ringHalfExtent + 0.34f;
        public RobotSolidBodyHull SolidHull => _solidHull;
        public string LastAttackDisplayNameVi { get; private set; } = string.Empty;
        public string LastHitTargetDisplayNameVi { get; private set; } = string.Empty;
        public Vector3 LastHitWorldPosition { get; private set; }
        public SelfCollisionCapsule[] OwnSelfCapsules => _ownSelfCapsules;
        public BodyPartHitbox[] OwnArmorHitboxes => _ownArmorHitboxes;

        private void Awake()
        {
            EnsureSubComponents();
            // Migrate any scene-serialized pre-Wave-4 separation radius down for slim athletic torsos
            if (separationRadius > 0.70f) separationRadius = 0.56f;
            InitPhysicsLayerMask();
            RefreshStrikeVolumes();
            RobotSolidCollisionSolver.EnsureExists();
            if (rigRefs != null) _solidHull.RebuildFromOuterArmor(rigRefs);
        }

        private void OnEnable()
        {
            if (!RegisteredFighters.Contains(this))
            {
                RegisteredFighters.Add(this);
            }

            CombatEvents.OnArenaHazardChanged += HandleArenaHazardChanged;
            CombatEvents.OnVoiceCommandRecognized += HandleVoiceCommandRecognized;
            CombatEvents.OnVoiceActionRecognized += HandleVoiceActionRecognized;
            CombatEvents.OnShowcaseActionRequested += HandleShowcaseActionRequested;
            CombatEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
            CombatEvents.OnSlowMoReplayStarted += HandleReplayStarted;
            CombatEvents.OnSlowMoReplayEnded += HandleReplayEnded;

            if (limbDamage != null)
            {
                limbDamage.OnStoppageConditionMet += HandleLimbStoppageMet;
            }
            SubscribeShowcaseAnimatorEvents();
        }

        private void OnDisable()
        {
            RestoreParrySlowMoIfOwned();
            RegisteredFighters.Remove(this);

            CombatEvents.OnArenaHazardChanged -= HandleArenaHazardChanged;
            CombatEvents.OnVoiceCommandRecognized -= HandleVoiceCommandRecognized;
            CombatEvents.OnVoiceActionRecognized -= HandleVoiceActionRecognized;
            CombatEvents.OnShowcaseActionRequested -= HandleShowcaseActionRequested;
            CombatEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;
            CombatEvents.OnSlowMoReplayStarted -= HandleReplayStarted;
            CombatEvents.OnSlowMoReplayEnded -= HandleReplayEnded;

            if (limbDamage != null)
            {
                limbDamage.OnStoppageConditionMet -= HandleLimbStoppageMet;
            }
            UnsubscribeShowcaseAnimatorEvents();
        }

        private void EnsureSubComponents()
        {
            if (rigRefs == null) rigRefs = GetComponent<RobotRigRefs>();
            if (limbDamage == null)
            {
                limbDamage = GetComponent<LimbDamageController>();
                if (limbDamage == null) limbDamage = gameObject.AddComponent<LimbDamageController>();
            }
            if (boxingAnimator == null)
            {
                boxingAnimator = GetComponent<ProceduralBoxingAnimator>();
                if (boxingAnimator == null) boxingAnimator = gameObject.AddComponent<ProceduralBoxingAnimator>();
            }
            if (activeRagdoll == null)
            {
                activeRagdoll = GetComponent<RobotActiveRagdollController>();
                if (activeRagdoll == null) activeRagdoll = gameObject.AddComponent<RobotActiveRagdollController>();
            }
            if (impactDriver == null)
            {
                impactDriver = GetComponent<RobotPartImpactDriver>();
            }
        }

        public void Initialize(int fighterIndex, RobotRigRefs rig, Transform opponentTransform, bool isPlayerControlled)
        {
            EnsureSubComponents();

            this.fighterIndex = fighterIndex;
            this.rigRefs = rig != null ? rig : rigRefs;
            this.opponentTransform = opponentTransform;
            this.isPlayerControlled = isPlayerControlled;
            _opponentController = opponentTransform != null ? opponentTransform.GetComponentInParent<FighterController>() : null;

            string fighterName = rigRefs != null && !string.IsNullOrEmpty(rigRefs.DisplayName)
                ? rigRefs.DisplayName
                : (isPlayerControlled ? "IRONCLAD MK-IV" : "OBSIDIAN REX");
            RobotModelId modelId = rigRefs != null ? rigRefs.ModelId : (fighterIndex == 0 ? RobotModelId.IroncladMkIV : RobotModelId.ObsidianRex);

            limbDamage.Initialize(fighterIndex, fighterName, modelId, rigRefs);
            boxingAnimator.Initialize(rigRefs, limbDamage, isSouthpaw: fighterIndex == 1);
            activeRagdoll.Initialize(rigRefs, this, boxingAnimator);
            boxingAnimator.SetActiveRagdoll(activeRagdoll);
            impactDriver = GetComponent<RobotPartImpactDriver>();

            InitPhysicsLayerMask();
            RefreshStrikeVolumes();
            RobotSolidCollisionSolver.EnsureExists();
            if (rigRefs != null) _solidHull.RebuildFromOuterArmor(rigRefs);
            _opponentCapsulesBound = false;
            SyncOpponentCapsulesToAnimator();

            limbDamage.OnStoppageConditionMet -= HandleLimbStoppageMet;
            limbDamage.OnStoppageConditionMet += HandleLimbStoppageMet;
            SubscribeShowcaseAnimatorEvents();

            ClearCombatTransientState();
        }

        public void SetOpponent(Transform opponent)
        {
            opponentTransform = opponent;
            _opponentController = opponent != null ? opponent.GetComponentInParent<FighterController>() : null;
            _opponentCapsulesBound = false;
            SyncOpponentCapsulesToAnimator();
        }

        private void InitPhysicsLayerMask()
        {
            int hitboxLayer = LayerMask.NameToLayer("RobotHitbox");
            if (hitboxLayer < 0) hitboxLayer = 8;
            int strikeLayer = LayerMask.NameToLayer("RobotStrike");
            if (strikeLayer < 0) strikeLayer = 9;
            _strikeQueryMask = (1 << hitboxLayer) | (1 << strikeLayer);
        }

        public void RefreshStrikeVolumes()
        {
            _leftGloveVolume = null;
            _rightGloveVolume = null;
            _leftShinVolume = null;
            _rightShinVolume = null;
            _leftKneeVolume = null;
            _rightKneeVolume = null;

            Transform searchRoot = rigRefs != null ? rigRefs.transform : transform;
            StrikeVolume[] volumes = searchRoot.GetComponentsInChildren<StrikeVolume>(true);
            for (int i = 0; i < volumes.Length; i++)
            {
                StrikeVolume sv = volumes[i];
                if (sv == null) continue;
                sv.FighterIndex = fighterIndex;

                if (!sv.IsKick)
                {
                    if (sv.IsLeftSide) _leftGloveVolume = sv;
                    else _rightGloveVolume = sv;
                }
                else if (sv.IsKnee)
                {
                    if (sv.IsLeftSide) _leftKneeVolume = sv;
                    else _rightKneeVolume = sv;
                }
                else
                {
                    if (sv.IsLeftSide) _leftShinVolume = sv;
                    else _rightShinVolume = sv;
                }
            }

            _ownSelfCapsules = searchRoot.GetComponentsInChildren<SelfCollisionCapsule>(true);
            for (int i = 0; i < _ownSelfCapsules.Length; i++)
            {
                if (_ownSelfCapsules[i] != null) _ownSelfCapsules[i].FighterIndex = fighterIndex;
            }

            BodyPartHitbox[] hitboxes = searchRoot.GetComponentsInChildren<BodyPartHitbox>(true);
            var armorList = new List<BodyPartHitbox>(hitboxes.Length);
            for (int i = 0; i < hitboxes.Length; i++)
            {
                BodyPartHitbox hb = hitboxes[i];
                if (hb == null) continue;
                hb.FighterIndex = fighterIndex;
                if (!hb.IsGuardSurface && hb.HitCollider != null)
                {
                    armorList.Add(hb);
                }
            }
            _ownArmorHitboxes = armorList.ToArray();
        }

        private void SyncOpponentCapsulesToAnimator()
        {
            FighterController opp = ResolveOpponent();
            if (opp != null && boxingAnimator != null)
            {
                if (opp._ownSelfCapsules == null || opp._ownSelfCapsules.Length == 0 ||
                    opp._ownArmorHitboxes == null || opp._ownArmorHitboxes.Length == 0)
                {
                    opp.RefreshStrikeVolumes();
                }
                boxingAnimator.SetOpponentCapsules(opp._ownSelfCapsules);
                boxingAnimator.SetOpponentArmorHitboxes(opp._ownArmorHitboxes);
                if (rigRefs != null && !_solidHull.IsBuilt) _solidHull.RebuildFromOuterArmor(rigRefs);
                if (opp.rigRefs != null && !opp._solidHull.IsBuilt) opp._solidHull.RebuildFromOuterArmor(opp.rigRefs);
                boxingAnimator.SetSolidHulls(this, _solidHull, opp._solidHull);
                _opponentCapsulesBound = (opp._ownSelfCapsules != null && opp._ownSelfCapsules.Length > 0) ||
                                         (opp._ownArmorHitboxes != null && opp._ownArmorHitboxes.Length > 0);
            }
        }

        public void SetMatchPhase(GameMatchPhase phase)
        {
            GameMatchPhase previous = currentPhase;
            currentPhase = phase;
            if (boxingAnimator != null)
            {
                boxingAnimator.SetMatchPhase(phase);
            }
            if (previous != phase && phase != GameMatchPhase.SlowMoReplay)
            {
                ClearVoiceTickerState(emitEmpty: true);
            }
            if (phase == GameMatchPhase.HangarInspect)
            {
                activeRagdoll?.DeactivateAndReset();
                ImpactDriver?.ClearAllImpactCraters();
            }
            if (phase != GameMatchPhase.Fighting)
            {
                _externalMoveInput = Vector2.zero;
                _attackQueue.Clear();
                _tacticalQueue.Clear();
                _voiceMoveOverride = Vector2.zero;
                _voiceMoveTimer = 0f;
                if (_isAttacking && phase != GameMatchPhase.SlowMoReplay)
                {
                    CancelCurrentAttack();
                }
            }
        }

        /// <summary>
        /// Sets movement input in fighter-local space (X = strafe right/left, Y = advance/retreat).
        /// Called by OpponentBoxerAI or external drivers.
        /// </summary>
        public void SetAIMoveInput(Vector2 localMoveInput)
        {
            _externalMoveInput = Vector2.ClampMagnitude(localMoveInput, 1f);
        }

        public void QueueAttack(AttackType attack, BodyPartId preferredTarget = BodyPartId.Head)
        {
            QueueAttackInternal(attack, preferredTarget, useExplicitTarget: true, fromVoice: false, 1f, 1f);
        }

        public void QueueAttackAutoTarget(AttackType attack)
        {
            QueueAttackInternal(attack, BodyPartId.Head, useExplicitTarget: false, fromVoice: false, 1f, 1f);
        }

        public void SetGuard(GuardState guard)
        {
            if (IsKnockedDown || _isReplayPaused) return;
            if (guard != GuardState.None && (IsGuardCrushed || _counterStaggerTimer > 0f)) return;

            if (guard == GuardState.SlipLeft || guard == GuardState.SlipRight)
            {
                TryTriggerSlip(guard);
                return;
            }

            if (_slipTimer > 0f) return;

            if (guard == GuardState.HighGuard && _activeGuard != GuardState.HighGuard)
            {
                _highGuardRaisedTime = Time.time;
            }

            _activeGuard = guard;
            if (limbDamage != null) limbDamage.SetGuardState(_activeGuard);
            if (boxingAnimator != null) boxingAnimator.SetGuardState(_activeGuard);
        }

        /// <summary>
        /// Wave 5 backwards-compatible Charlie-Atom Shadowing wrapper forwarding to ApplyShadowPoseFrame(ShadowPoseFrame).
        /// </summary>
        public void ApplyShadowPoseInput(float leanX, float crouch01, bool highGuard, AttackType? triggeredStrike = null)
        {
            var frame = new ShadowPoseFrame
            {
                IsActive = true,
                LeanX = leanX,
                Crouch01 = crouch01,
                HighGuard = highGuard,
                HasContinuousHands = false,
                HasStrikeTrigger = triggeredStrike.HasValue,
                TriggeredStrike = triggeredStrike ?? AttackType.LeftJab,
                HasGuardTrigger = false,
                TriggeredGuard = GuardState.None,
                Confidence01 = 1f
            };
            ApplyShadowPoseFrame(frame);
        }

        /// <summary>
        /// Wave 11 True 1:1 Continuous Atom Shadow Mirroring API:
        /// Drives Torso/Pelvis/Head weave, floor-locked Two-Bone Leg-IK Crouch, continuous Left/Right Arm IK mirroring,
        /// Guard/Slip transitions, and full-momentum Strikes in BOTH HangarInspect AND Fighting phases.
        /// </summary>
        public void ApplyShadowPoseFrame(ShadowPoseFrame frame)
        {
            if (!gameObject.activeInHierarchy || IsKnockedDown || _isReplayPaused) return;

            boxingAnimator?.SetShadowPoseFrame(frame);

            if (!frame.IsActive)
            {
                if (currentPhase == GameMatchPhase.Fighting && _shadowWasControllingGuard &&
                    _forcedGuardTimer <= 0f && _slipTimer <= 0f &&
                    (_activeGuard == GuardState.HighGuard || _activeGuard == GuardState.LowGuard))
                {
                    SetGuard(GuardState.None);
                }
                _shadowWasControllingGuard = false;
                _lastShadowGuardState = GuardState.None;
                return;
            }

            if (currentPhase == GameMatchPhase.HangarInspect)
            {
                GuardState desiredHangarGuard = frame.HasGuardTrigger
                    ? frame.TriggeredGuard
                    : (frame.HighGuard ? GuardState.HighGuard : (frame.Crouch01 > 0.62f ? GuardState.LowGuard : GuardState.None));

                if (desiredHangarGuard != _lastShadowGuardState)
                {
                    if (desiredHangarGuard != GuardState.None)
                    {
                        _shadowGuardTransitionsCount++;
                    }
                    _lastShadowGuardState = desiredHangarGuard;

                    if (desiredHangarGuard == GuardState.SlipLeft || desiredHangarGuard == GuardState.SlipRight)
                    {
                        VoiceActionKind slipKind = desiredHangarGuard == GuardState.SlipLeft
                            ? VoiceActionKind.SlipLeft
                            : VoiceActionKind.SlipRight;
                        boxingAnimator?.PlayShowcaseSequence(new[] { slipKind });
                    }
                }

                if (frame.HasStrikeTrigger)
                {
                    _shadowStrikesExecutedCount++;
                    VoiceActionKind kind = MapAttackTypeToVoiceActionKind(frame.TriggeredStrike);
                    if (kind != VoiceActionKind.None)
                    {
                        boxingAnimator?.PlayShowcaseSequence(new[] { kind });
                    }
                }
                return;
            }

            if (currentPhase != GameMatchPhase.Fighting || !isEnabled || IsStaggerLocked) return;

            if (frame.HasGuardTrigger)
            {
                if (frame.TriggeredGuard == GuardState.SlipLeft || frame.TriggeredGuard == GuardState.SlipRight)
                {
                    if (_slipCooldown <= 0f && !_isAttacking)
                    {
                        TryTriggerSlip(frame.TriggeredGuard);
                        _shadowGuardTransitionsCount++;
                        _lastShadowGuardState = frame.TriggeredGuard;
                    }
                }
                else if (!_isAttacking && _slipTimer <= 0f)
                {
                    if (frame.TriggeredGuard != _activeGuard && frame.TriggeredGuard != GuardState.None)
                    {
                        _shadowGuardTransitionsCount++;
                    }
                    SetGuard(frame.TriggeredGuard);
                    _lastShadowGuardState = frame.TriggeredGuard;
                    _shadowWasControllingGuard = frame.TriggeredGuard != GuardState.None;
                }
            }
            else if (frame.HighGuard)
            {
                if (!_isAttacking && _slipTimer <= 0f)
                {
                    if (_activeGuard != GuardState.HighGuard) _shadowGuardTransitionsCount++;
                    SetGuard(GuardState.HighGuard);
                    _lastShadowGuardState = GuardState.HighGuard;
                    _shadowWasControllingGuard = true;
                }
            }
            else if (frame.Crouch01 > 0.55f)
            {
                if (!_isAttacking && _slipTimer <= 0f)
                {
                    if (_activeGuard != GuardState.LowGuard) _shadowGuardTransitionsCount++;
                    SetGuard(GuardState.LowGuard);
                    _lastShadowGuardState = GuardState.LowGuard;
                    _shadowWasControllingGuard = true;
                }
            }
            else if (Mathf.Abs(frame.LeanX) > 0.72f && _slipCooldown <= 0f && !_isAttacking)
            {
                GuardState slipDir = frame.LeanX < 0f ? GuardState.SlipLeft : GuardState.SlipRight;
                TryTriggerSlip(slipDir);
                _shadowGuardTransitionsCount++;
                _lastShadowGuardState = slipDir;
            }
            else if (_shadowWasControllingGuard && _forcedGuardTimer <= 0f && _slipTimer <= 0f &&
                     (_activeGuard == GuardState.HighGuard || _activeGuard == GuardState.LowGuard))
            {
                SetGuard(GuardState.None);
                _lastShadowGuardState = GuardState.None;
                _shadowWasControllingGuard = false;
            }

            if (frame.HasStrikeTrigger)
            {
                _shadowStrikesExecutedCount++;
                QueueAttackAutoTarget(frame.TriggeredStrike);
            }
        }

        public VoiceQueueTickerSnapshot GetActiveVoiceQueueSnapshot()
        {
            int total = _voiceTickerEntries.Count;
            if (total == 0)
            {
                return new VoiceQueueTickerSnapshot
                {
                    Steps = Array.Empty<VoiceQueueStepSnapshot>(),
                    CompletedCount = 0,
                    TotalCount = 0,
                    EngineSummary = string.Empty
                };
            }

            var steps = new VoiceQueueStepSnapshot[total];
            int completed = 0;
            for (int i = 0; i < total; i++)
            {
                VoiceTickerEntry e = _voiceTickerEntries[i];
                if (e.Status == 2) completed++;
                steps[i] = new VoiceQueueStepSnapshot
                {
                    LabelVn = e.LabelVn,
                    Kind = e.Kind,
                    Status = e.Status
                };
            }

            return new VoiceQueueTickerSnapshot
            {
                Steps = steps,
                CompletedCount = completed,
                TotalCount = total,
                EngineSummary = _voiceTickerEngineSummary
            };
        }

        public void ApplyCounterBreakerStagger(float durationSeconds, BodyPartId hitPart, float sideSign)
        {
            if (IsKnockedDown) return;
            CancelCurrentAttack();
            _attackQueue.Clear();
            _tacticalQueue.Clear();
            _voiceMoveTimer = 0f;
            _voiceMoveOverride = Vector2.zero;
            _activeGuard = GuardState.None;
            _forcedGuardTimer = 0f;
            _counterStaggerTimer = Mathf.Max(_counterStaggerTimer, durationSeconds);
            ClearVoiceTickerState(emitEmpty: true);
            limbDamage?.SetGuardState(GuardState.None);
            boxingAnimator?.SetGuardState(GuardState.None);
            boxingAnimator?.TriggerHeavyStagger(1.0f, hitPart, sideSign);
        }

        public void ApplyGuardCrushStagger(float durationSeconds, BodyPartId hitPart, float sideSign)
        {
            if (IsKnockedDown) return;
            CancelCurrentAttack();
            _attackQueue.Clear();
            _tacticalQueue.Clear();
            _voiceMoveTimer = 0f;
            _voiceMoveOverride = Vector2.zero;
            _activeGuard = GuardState.None;
            _forcedGuardTimer = 0f;
            _guardCrushTimer = Mathf.Max(_guardCrushTimer, durationSeconds);
            ClearVoiceTickerState(emitEmpty: true);
            limbDamage?.SetGuardState(GuardState.None);
            boxingAnimator?.SetGuardState(GuardState.None);
            boxingAnimator?.TriggerHeavyStagger(0.95f, hitPart, sideSign);
        }

        /// <summary>
        /// Executes a tactical multi-hit macro combo or defensive directive from VoiceCommandManager,
        /// applying Coach-Robot Bond & Proficiency bonuses and firing RaiseVoiceCommandExecuted.
        /// </summary>
        public void TriggerVoiceTacticalCommand(VoiceCommandSlot command)
        {
            if (command == null || !isEnabled || IsKnockedDown || _isReplayPaused) return;
            if (currentPhase != GameMatchPhase.Fighting) return;

            _pendingVoiceSlot = command;
            // Short responsive Bond-scaled neural execution delay
            float delay = limbDamage != null ? limbDamage.GetVoiceCommandDelaySeconds() * 0.45f : 0.08f;
            _voiceExecutionDelayTimer = Mathf.Clamp(delay, 0.02f, 0.22f);
        }

        /// <summary>
        /// Live 3D Move Showcase entrypoint — routes directly through ExecuteVoiceActionBinding so
        /// HangarInspect and Fighting share the exact same live 8-step Noisy-Boy Ticker and rapid chain appending!
        /// </summary>
        public void PlayShowcaseAction(VoiceActionBinding binding)
        {
            if (binding == null || !gameObject.activeInHierarchy || IsKnockedDown || _isReplayPaused) return;
            ExecuteVoiceActionBinding(binding, 1f, "Showcase");
        }

        /// <summary>
        /// Executes any Wave 3/5/11 VoiceActionBinding (7 Punches, 4 Kicks, 8 Movement/Defense actions,
        /// or arbitrary multi-step CustomCombo) in BOTH Fighting (full combo link-cancel + stamina)
        /// AND HangarInspect (live multi-step 3D showcase chain), updating the 8-step Noisy-Boy Ticker!
        /// </summary>
        public void ExecuteVoiceActionBinding(VoiceActionBinding binding, float confidence01 = 1f, string engineSource = null)
        {
            if (binding == null || !gameObject.activeInHierarchy || IsKnockedDown || _isReplayPaused) return;

            const int MaxTotalQueuedSteps = 8;
            string srcTag = string.IsNullOrEmpty(engineSource) ? "Voice" : engineSource;
            _voiceTickerEngineSummary = $"{srcTag} • {Mathf.RoundToInt(Mathf.Clamp01(confidence01) * 100f)}%";

            // HangarInspect / PitStopRepair: live multi-step Noisy-Boy showcase chain + Ticker!
            if (currentPhase != GameMatchPhase.Fighting)
            {
                bool showcaseRunning = boxingAnimator != null && boxingAnimator.IsShowcaseActionActive;
                bool rapidHangarChain = showcaseRunning ||
                                        (Time.unscaledTime - _lastVoiceBindingTime <= 1.15f && HasIncompleteVoiceTickerSteps());
                _lastVoiceBindingTime = Time.unscaledTime;

                if (!rapidHangarChain)
                {
                    _voiceTickerEntries.Clear();
                    _hangarShowcaseTokenIds.Clear();
                    _activeVoiceTokenId = 0;
                }
                _voiceTickerAutoClearTimer = 0f;

                var hangarSteps = new List<VoiceActionKind>(MaxTotalQueuedSteps);
                if (binding.ActionKind == VoiceActionKind.CustomCombo && binding.ComboSteps != null && binding.ComboSteps.Length > 0)
                {
                    for (int i = 0; i < binding.ComboSteps.Length; i++)
                    {
                        if (_hangarShowcaseTokenIds.Count >= MaxTotalQueuedSteps) break;
                        VoiceActionKind step = binding.ComboSteps[i];
                        if (step == VoiceActionKind.None || step == VoiceActionKind.CustomCombo) continue;
                        int tokenId = RegisterVoiceTickerStep(step, null, MaxTotalQueuedSteps);
                        _hangarShowcaseTokenIds.Add(tokenId);
                        hangarSteps.Add(step);
                    }
                }
                else if (binding.ActionKind != VoiceActionKind.None && _hangarShowcaseTokenIds.Count < MaxTotalQueuedSteps)
                {
                    int tokenId = RegisterVoiceTickerStep(binding.ActionKind, binding.DisplayNameVn, MaxTotalQueuedSteps);
                    _hangarShowcaseTokenIds.Add(tokenId);
                    hangarSteps.Add(binding.ActionKind);
                }

                if (hangarSteps.Count == 0) return;

                EmitVoiceQueueTickerUpdate();
                if (rapidHangarChain && showcaseRunning)
                {
                    boxingAnimator?.AppendShowcaseSteps(hangarSteps, MaxTotalQueuedSteps);
                }
                else
                {
                    boxingAnimator?.PlayShowcaseSequence(hangarSteps);
                }
                ServiceHub.CombatAudio?.PlayVoiceAck(binding.ActionId ?? binding.DisplayNameEn ?? "VOICE");
                return;
            }

            if (!isEnabled || IsStaggerLocked) return;

            float proficiency01 = Mathf.Clamp01(binding.Proficiency / 100f);
            int bond = limbDamage != null ? limbDamage.BondLevel : 1;
            float voiceDmgBonus = 1.0f + (proficiency01 >= 0.80f ? 0.08f : 0.0f) + Mathf.Min(0.06f, bond * 0.0012f);
            float voiceSpeedBonus = proficiency01 >= 0.80f ? 1.15f : (proficiency01 < 0.30f ? 0.92f : 1.05f);

            bool isEmergencyDefense = binding.Category == VoiceCommandCategory.MovementDefense &&
                                      VoiceActionBinding.TryGetGuardState(binding.ActionKind, out GuardState _);

            bool hasActiveOrQueued = _isAttacking || _attackQueue.Count > 0 || _tacticalQueue.Count > 0 || _voiceMoveTimer > 0f || _slipTimer > 0f;
            bool isRapidChain = !isEmergencyDefense &&
                                (hasActiveOrQueued ||
                                 (Time.unscaledTime - _lastVoiceBindingTime <= 0.95f && HasIncompleteVoiceTickerSteps()));
            _lastVoiceBindingTime = Time.unscaledTime;

            if (isEmergencyDefense || !isRapidChain)
            {
                _attackQueue.Clear();
                _tacticalQueue.Clear();
                _voiceMoveTimer = 0f;
                _voiceMoveOverride = Vector2.zero;
                _voiceTickerEntries.Clear();
                _activeVoiceTokenId = 0;
            }
            _voiceTickerAutoClearTimer = 0f;

            int enqueuedNow = 0;

            if (binding.ActionKind == VoiceActionKind.CustomCombo && binding.ComboSteps != null && binding.ComboSteps.Length > 0)
            {
                for (int i = 0; i < binding.ComboSteps.Length; i++)
                {
                    if (_attackQueue.Count + _tacticalQueue.Count >= MaxTotalQueuedSteps) break;
                    VoiceActionKind step = binding.ComboSteps[i];
                    if (step == VoiceActionKind.None || step == VoiceActionKind.CustomCombo) continue;
                    // Finisher hit of a combo earns a clean +8% armor-break surge!
                    float stepDmg = (i == binding.ComboSteps.Length - 1) ? voiceDmgBonus * 1.08f : voiceDmgBonus;
                    int tokenId = RegisterVoiceTickerStep(step, null, MaxTotalQueuedSteps);
                    _tacticalQueue.Enqueue(new QueuedTacticalAction
                    {
                        Kind = step,
                        DamageBonusMultiplier = stepDmg,
                        SpeedBonusMultiplier = voiceSpeedBonus,
                        VoiceTokenId = tokenId
                    });
                    enqueuedNow++;
                }
            }
            else if (binding.ActionKind != VoiceActionKind.None && _attackQueue.Count + _tacticalQueue.Count < MaxTotalQueuedSteps)
            {
                int tokenId = RegisterVoiceTickerStep(binding.ActionKind, binding.DisplayNameVn, MaxTotalQueuedSteps);
                _tacticalQueue.Enqueue(new QueuedTacticalAction
                {
                    Kind = binding.ActionKind,
                    DamageBonusMultiplier = voiceDmgBonus,
                    SpeedBonusMultiplier = voiceSpeedBonus,
                    VoiceTokenId = tokenId
                });
                enqueuedNow++;
            }

            if (enqueuedNow == 0 && _tacticalQueue.Count == 0) return;

            EmitVoiceQueueTickerUpdate();
            ProcessTacticalActionQueue();

            // Notify legacy HUD toast & audio listeners cleanly
            ServiceHub.CombatAudio?.PlayVoiceAck(binding.ActionId ?? binding.DisplayNameEn ?? "VOICE");
            var compatSlot = new VoiceCommandSlot
            {
                CommandId = binding.ActionId,
                DisplayLabel = !string.IsNullOrEmpty(binding.DisplayNameVn) ? binding.DisplayNameVn : binding.DisplayNameEn,
                Confidence = Mathf.Clamp01(confidence01),
                IsDefensive = binding.Category == VoiceCommandCategory.MovementDefense,
                IsOverdrive = binding.ActionKind == VoiceActionKind.OverdriveHaymaker
            };
            if (VoiceActionBinding.TryGetAttackType(binding.ActionKind, out AttackType mappedAtk))
            {
                compatSlot.MappedAttack = mappedAtk;
            }
            if (VoiceActionBinding.TryGetGuardState(binding.ActionKind, out GuardState mappedGuard))
            {
                compatSlot.MappedGuard = mappedGuard;
            }
            CombatEvents.RaiseVoiceCommandExecuted(fighterIndex, compatSlot);
        }

        public void ResetForNewRound(bool fullReset)
        {
            activeRagdoll?.DeactivateAndReset();
            ClearCombatTransientState();
            if (fullReset)
            {
                ImpactDriver?.ClearAllImpactCraters();
            }
            if (limbDamage != null)
            {
                limbDamage.ResetForNewRound(fullReset);
            }
            if (boxingAnimator != null)
            {
                boxingAnimator.PauseProceduralOverrides(false);
                boxingAnimator.CancelVictoryStalk();
                boxingAnimator.ResetPoseImmediate();
            }
        }

        /// <summary>
        /// Wave 13 Zeus Post-Fight Stalk & Over-The-Shoulder Head-Turn Stare:
        /// Drops guard, stalks slowly away from defeated opponent (0.6-2.4s at ~0.75m/s), then halts
        /// and slowly swivels head ~65 deg back over trailing shoulder locking onto lookBackTarget!
        /// </summary>
        public void PlayVictoryStalkAndTurnBack(Vector3 lookBackTarget)
        {
            if (IsKnockedDown || _isReplayPaused) return;
            CancelCurrentAttack();
            _attackQueue.Clear();
            _tacticalQueue.Clear();
            _activeGuard = GuardState.None;
            _worldVelocity = Vector3.zero;
            _knockbackVelocity = Vector3.zero;
            limbDamage?.SetGuardState(GuardState.None);

            Vector3 away = transform.position - lookBackTarget;
            away.y = 0f;
            _victoryStalkDir = away.sqrMagnitude > 0.01f ? away.normalized : -transform.forward;
            _isVictoryStalkDriving = true;
            _victoryStalkDriverElapsed = 0f;
            boxingAnimator?.TriggerVictoryStalkAndTurnBack(lookBackTarget);
        }

        // ------------------------------------------------------------------
        // QA / Verifier On-Demand Test Helpers
        // ------------------------------------------------------------------

        /// <summary>
        /// Forces an immediate dramatic knockdown on this fighter for testing Slow-Mo Replay,
        /// Referee 10-count, and Knockdown Recovery UI on demand.
        /// </summary>
        public void ForceTestKnockdown(BodyPartId causePart = BodyPartId.Head)
        {
            if (limbDamage == null) return;

            FighterController attacker = ResolveOpponent();
            int attackerIdx = attacker != null ? attacker.FighterIndex : (fighterIndex == 0 ? 1 : 0);

            Vector3 hitPos = rigRefs != null && rigRefs.GetJointForPart(causePart) != null
                ? rigRefs.GetJointForPart(causePart).position
                : transform.position + Vector3.up * 1.7f;
            Vector3 knockDir = (-transform.forward + Vector3.up * 0.45f).normalized;

            // Clamp test damage safely so [F8] never drops the limb to <= 0 or triggers an accidental
            // instant HeadOverloadKO / CoreOverheatKO on an already-damaged robot.
            float currentIntegrity = limbDamage.Vitals != null ? limbDamage.Vitals.GetPart(causePart).CurrentIntegrity : 100f;
            float maxSafeRaw = Mathf.Max(0f, (currentIntegrity - 15f) / 1.25f);
            float safeDamage = Mathf.Min(22f, maxSafeRaw);
            if (causePart == BodyPartId.Head)
            {
                float headOverloadRoom = Mathf.Max(0f, (88f - limbDamage.HeadOverload) / 2.25f);
                safeDamage = Mathf.Min(safeDamage, headOverloadRoom);
            }
            float safeHeat = causePart == BodyPartId.TorsoCore
                ? Mathf.Min(10f, Mathf.Max(0f, 88f - limbDamage.CoreHeat))
                : 8f;

            LimbDamageResult dmg = limbDamage.ApplyDamage(causePart, safeDamage, safeHeat, 100f, knockDir * 6.5f, isBlocked: false);

            var hitInfo = new AttackHitInfo
            {
                AttackerIndex = attackerIdx,
                DefenderIndex = fighterIndex,
                Attack = AttackType.OverdriveHaymaker,
                TargetPart = causePart,
                RawDamage = safeDamage,
                FinalDamage = dmg.EffectiveDamage,
                HeatAdded = safeHeat,
                BalanceDamage = 100f,
                WasBlocked = false,
                WasCounterHit = true,
                WasCritical = true,
                CausedArmorDetach = dmg.CausedArmorDetach,
                CausedKnockdown = true,
                HitPoint = hitPos,
                HitNormal = -knockDir,
                ImpactImpulse = knockDir * 7.5f,
                Timestamp = Time.time
            };

            ServiceHub.CombatVfx?.SpawnHitSparks(hitInfo);
            ServiceHub.CombatAudio?.PlayImpact(hitInfo);
            ServiceHub.CameraDirector?.TriggerCameraShake(0.45f, 0.35f);
            CombatEvents.RaiseHitLanded(hitInfo);

            TriggerKnockdownOnSelf(causePart, hitInfo);
        }

        /// <summary>
        /// Applies direct damage to any BodyPartId for testing UFC-5 MaxHealCap degradation,
        /// Tier-1/Tier-2 armor detachment, cracked cockpit glass, or CoreOverheat on demand.
        /// </summary>
        public LimbDamageResult ApplyTestDamage(BodyPartId part, float damageAmount)
        {
            if (limbDamage == null) return default;

            Vector3 hitPos = rigRefs != null && rigRefs.GetJointForPart(part) != null
                ? rigRefs.GetJointForPart(part).position
                : transform.position + Vector3.up * 1.5f;
            Vector3 impactForce = (-transform.forward + Vector3.up * 0.4f + transform.right * UnityEngine.Random.Range(-0.4f, 0.4f)).normalized * 5.8f;

            LimbDamageResult res = limbDamage.ApplyDamage(part, damageAmount, damageAmount * 0.55f, damageAmount * 0.65f, impactForce, isBlocked: false);

            var hitInfo = new AttackHitInfo
            {
                AttackerIndex = fighterIndex == 0 ? 1 : 0,
                DefenderIndex = fighterIndex,
                Attack = AttackType.RightCross,
                TargetPart = part,
                RawDamage = damageAmount,
                FinalDamage = res.EffectiveDamage,
                HeatAdded = damageAmount * 0.55f,
                BalanceDamage = damageAmount * 0.65f,
                WasBlocked = false,
                WasCounterHit = false,
                WasCritical = res.NewIntegrity <= 25f,
                CausedArmorDetach = res.CausedArmorDetach,
                CausedKnockdown = false,
                HitPoint = hitPos,
                HitNormal = transform.forward,
                ImpactImpulse = impactForce,
                Timestamp = Time.time
            };

            boxingAnimator?.TriggerHitReaction(part, Mathf.Clamp01(damageAmount / 25f), UnityEngine.Random.value > 0.5f ? 1f : -1f);
            ServiceHub.CombatVfx?.SpawnHitSparks(hitInfo);
            ServiceHub.CombatAudio?.PlayImpact(hitInfo);
            if (res.CausedArmorDetach)
            {
                ServiceHub.CombatVfx?.SpawnArmorDebrisBurst(hitPos, impactForce, part);
                ServiceHub.CombatAudio?.PlayArmorDetach(hitPos, part);
            }
            CombatEvents.RaiseHitLanded(hitInfo);
            return res;
        }

        // ------------------------------------------------------------------
        // Main Update Loop
        // ------------------------------------------------------------------

        private void Update()
        {
            // Wave 18: Tactical Perfect Parry slow-mo countdown uses unscaledDeltaTime and never clashes with Knockdown Replay!
            if (_ownsParrySlowMo)
            {
                if (_isReplayPaused || KnockdownReplayRecorder.IsPlaying)
                {
                    _ownsParrySlowMo = false;
                    _parrySlowMoTimer = 0f;
                }
                else
                {
                    _parrySlowMoTimer -= Time.unscaledDeltaTime;
                    if (_parrySlowMoTimer <= 0f)
                    {
                        RestoreParrySlowMoIfOwned();
                    }
                }
            }

            if (_isReplayPaused) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // Handle per-fighter Hit-Stop freeze (keeps sparks/camera moving while fighters lock at impact!)
            if (_hitStopTimer > 0f)
            {
                _hitStopTimer -= dt;
                if (_hitStopTimer <= 0f)
                {
                    boxingAnimator?.SetHitStopFrozen(false);
                }
                return;
            }

            if (_servoWhirCooldown > 0f) _servoWhirCooldown -= dt;
            if (_bootScrapeFxCooldown > 0f) _bootScrapeFxCooldown -= dt;
            if (_slipCooldown > 0f) _slipCooldown -= dt;
            if (_counterBuffTimer > 0f) _counterBuffTimer -= dt;
            if (_wakeupInvulnTimer > 0f) _wakeupInvulnTimer -= dt;
            if (_stumbleLockTimer > 0f) _stumbleLockTimer -= dt;
            if (_counterStaggerTimer > 0f) _counterStaggerTimer = Mathf.Max(0f, _counterStaggerTimer - dt);
            if (_guardCrushTimer > 0f)
            {
                _guardCrushTimer -= dt;
                if (_guardCrushTimer <= 0f)
                {
                    _guardCrushTimer = 0f;
                    limbDamage?.RecoverFromGuardCrush();
                }
            }

            // Forced defensive voice guard (e.g. IRON GUARD / HighGuard / LowGuard)
            if (_forcedGuardTimer > 0f)
            {
                _forcedGuardTimer -= dt;
                if (_forcedGuardTimer <= 0f)
                {
                    if (_activeGuard == GuardState.HighGuard || _activeGuard == GuardState.LowGuard)
                    {
                        SetGuard(GuardState.None);
                    }
                    CompleteActiveNonAttackVoiceToken();
                }
            }

            // Voice tactical footwork movement burst (StepForward / StepBack / CircleLeft / CircleRight)
            if (_voiceMoveTimer > 0f)
            {
                _voiceMoveTimer -= dt;
                if (_voiceMoveTimer <= 0f)
                {
                    _voiceMoveOverride = Vector2.zero;
                    CompleteActiveNonAttackVoiceToken();
                }
            }

            // Slip dodge duration
            if (_slipTimer > 0f)
            {
                _slipTimer -= dt;
                if (_slipTimer <= 0f && (_activeGuard == GuardState.SlipLeft || _activeGuard == GuardState.SlipRight))
                {
                    _activeGuard = GuardState.None;
                    limbDamage?.SetGuardState(GuardState.None);
                    boxingAnimator?.SetGuardState(GuardState.None);
                    CompleteActiveNonAttackVoiceToken();
                }
            }

            // Auto-clear completed Noisy-Boy Ticker 2.2s after the final step finishes (works in Hangar + Fighting!)
            if (_voiceTickerAutoClearTimer > 0f)
            {
                _voiceTickerAutoClearTimer -= dt;
                if (_voiceTickerAutoClearTimer <= 0f)
                {
                    bool anyBusy = _isAttacking || _attackQueue.Count > 0 || _tacticalQueue.Count > 0 ||
                                   _voiceMoveTimer > 0f || _slipTimer > 0f ||
                                   (boxingAnimator != null && boxingAnimator.IsShowcaseActionActive);
                    if (!anyBusy)
                    {
                        ClearVoiceTickerState(emitEmpty: true);
                    }
                }
            }

            if (_isVictoryStalkDriving)
            {
                _victoryStalkDriverElapsed += dt;
                if (_victoryStalkDir.sqrMagnitude > 0.001f)
                {
                    Quaternion stalkRot = Quaternion.LookRotation(_victoryStalkDir, Vector3.up);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, stalkRot, 210f * dt);
                }
                if (_victoryStalkDriverElapsed >= 0.6f && _victoryStalkDriverElapsed <= 2.4f)
                {
                    Vector3 nextPos = transform.position + _victoryStalkDir * (0.75f * dt);
                    nextPos.y = 0f;
                    nextPos.x = Mathf.Clamp(nextPos.x, -ringHalfExtent, ringHalfExtent);
                    nextPos.z = Mathf.Clamp(nextPos.z, -ringHalfExtent, ringHalfExtent);
                    transform.position = nextPos;
                }
                if (boxingAnimator == null || !boxingAnimator.IsPlayingVictoryStalk)
                {
                    _isVictoryStalkDriving = false;
                }
                return;
            }

            if (!isEnabled || currentPhase != GameMatchPhase.Fighting || IsKnockedDown)
            {
                _worldVelocity = Vector3.Lerp(_worldVelocity, Vector3.zero, 1f - Mathf.Exp(-10f * dt));
                boxingAnimator?.SetLocomotionVelocity(Vector3.zero);
                return;
            }

            // Pending Voice Tactical Command execution
            if (_pendingVoiceSlot != null)
            {
                _voiceExecutionDelayTimer -= dt;
                if (_voiceExecutionDelayTimer <= 0f)
                {
                    VoiceCommandSlot slot = _pendingVoiceSlot;
                    _pendingVoiceSlot = null;
                    ExecuteVoiceCommandNow(slot);
                }
            }

            // Read Player Direct Controls OR AI movement input
            Vector2 moveInput = IsStaggerLocked ? Vector2.zero : _externalMoveInput;
            if (isPlayerControlled)
            {
                moveInput = IsStaggerLocked ? Vector2.zero : ReadPlayerCombatInput();
            }

            // Apply active tactical voice footwork step when player isn't overriding with stick/WASD
            if (_voiceMoveTimer > 0f && moveInput.sqrMagnitude < 0.05f)
            {
                moveInput = _voiceMoveOverride;
            }

            // Dequeue multi-step Voice Tactical Actions (movements, guards, slips, punches, kicks)
            ProcessTacticalActionQueue();

            // Update facing, movement, ring bounds & opponent separation
            UpdateLocomotionAndBounds(moveInput, dt);

            // Advance active punch/kick state machine or dequeue next strike in combo
            UpdateAttackStateMachine(dt);
        }

        // ------------------------------------------------------------------
        // Player Input Handling (Keyboard/Mouse + Gamepad via Unity InputSystem)
        // ------------------------------------------------------------------

        private Vector2 ReadPlayerCombatInput()
        {
            Vector2 move = Vector2.zero;
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad pad = Gamepad.current;

            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;
            }

            if (pad != null)
            {
                Vector2 stick = pad.leftStick.ReadValue();
                if (stick.sqrMagnitude > 0.04f)
                {
                    move += stick;
                }
            }

            move = Vector2.ClampMagnitude(move, 1f);

            // Guard & Slip defense controls
            bool highGuardHeld = (kb != null && kb.leftShiftKey.isPressed) ||
                                 (pad != null && pad.leftTrigger.ReadValue() > 0.35f);
            bool lowGuardHeld = (kb != null && kb.leftCtrlKey.isPressed) ||
                                (pad != null && pad.rightTrigger.ReadValue() > 0.35f);

            bool slipLeftPressed = (kb != null && kb.zKey.wasPressedThisFrame) ||
                                   (pad != null && pad.dpad.left.wasPressedThisFrame);
            bool slipRightPressed = (kb != null && kb.xKey.wasPressedThisFrame) ||
                                    (pad != null && pad.dpad.right.wasPressedThisFrame);

            if (slipLeftPressed)
            {
                TryTriggerSlip(GuardState.SlipLeft);
            }
            else if (slipRightPressed)
            {
                TryTriggerSlip(GuardState.SlipRight);
            }
            else if (_slipTimer <= 0f && _forcedGuardTimer <= 0f)
            {
                GuardState desiredGuard = GuardState.None;
                if (lowGuardHeld) desiredGuard = GuardState.LowGuard;
                else if (highGuardHeld) desiredGuard = GuardState.HighGuard;

                if (desiredGuard != _activeGuard)
                {
                    SetGuard(desiredGuard);
                }
            }

            // Punch controls (prevent mouse clicks on HUD from punching!)
            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            bool lmbPressed = !pointerOverUi && mouse != null && mouse.leftButton.wasPressedThisFrame;
            bool rmbPressed = !pointerOverUi && mouse != null && mouse.rightButton.wasPressedThisFrame;
            bool lbHeld = pad != null && pad.leftShoulder.isPressed;

            // Overdrive Haymaker: Space / Shift+LMB / Gamepad RB
            if ((kb != null && kb.spaceKey.wasPressedThisFrame) ||
                (highGuardHeld && lmbPressed) ||
                (pad != null && pad.rightShoulder.wasPressedThisFrame))
            {
                QueueAttackAutoTarget(AttackType.OverdriveHaymaker);
            }
            // Left Jab: J / LMB / Gamepad West (no LB)
            else if ((kb != null && kb.jKey.wasPressedThisFrame) ||
                     (lmbPressed && !highGuardHeld) ||
                     (pad != null && !lbHeld && pad.buttonWest.wasPressedThisFrame))
            {
                QueueAttackAutoTarget(AttackType.LeftJab);
            }
            // Right Cross: K / RMB / Gamepad North (no LB)
            else if ((kb != null && kb.kKey.wasPressedThisFrame) ||
                     rmbPressed ||
                     (pad != null && !lbHeld && pad.buttonNorth.wasPressedThisFrame))
            {
                QueueAttackAutoTarget(AttackType.RightCross);
            }
            // Left Hook: U / Q / Gamepad LB+West
            else if ((kb != null && (kb.uKey.wasPressedThisFrame || kb.qKey.wasPressedThisFrame)) ||
                     (pad != null && lbHeld && pad.buttonWest.wasPressedThisFrame))
            {
                QueueAttackAutoTarget(AttackType.LeftHook);
            }
            // Right Hook: I / E / Gamepad LB+North
            else if ((kb != null && (kb.iKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame)) ||
                     (pad != null && lbHeld && pad.buttonNorth.wasPressedThisFrame))
            {
                QueueAttackAutoTarget(AttackType.RightHook);
            }
            // Uppercut: O / F / Gamepad East
            else if ((kb != null && (kb.oKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame)) ||
                     (pad != null && pad.buttonEast.wasPressedThisFrame))
            {
                QueueAttackAutoTarget(AttackType.Uppercut);
            }
            // Body Rip: L / R / Gamepad South
            else if ((kb != null && (kb.lKey.wasPressedThisFrame || kb.rKey.wasPressedThisFrame)) ||
                     (pad != null && pad.buttonSouth.wasPressedThisFrame))
            {
                QueueAttackAutoTarget(AttackType.BodyRip);
            }
            // Kick direct combat controls: M = LowLegKick, N/, = FrontPushKick, B/. = RoundhouseKick, C = KneeStrike
            else if (kb != null && kb.mKey.wasPressedThisFrame)
            {
                QueueAttackAutoTarget(AttackType.LowLegKick);
            }
            else if (kb != null && (kb.nKey.wasPressedThisFrame || kb.commaKey.wasPressedThisFrame))
            {
                QueueAttackAutoTarget(AttackType.FrontPushKick);
            }
            else if (kb != null && (kb.bKey.wasPressedThisFrame || kb.periodKey.wasPressedThisFrame))
            {
                QueueAttackAutoTarget(AttackType.RoundhouseKick);
            }
            else if (kb != null && kb.cKey.wasPressedThisFrame)
            {
                QueueAttackAutoTarget(AttackType.KneeStrike);
            }

            return move;
        }

        // ------------------------------------------------------------------
        // Movement, Ring Bounds & Arena Hazard Physics
        // ------------------------------------------------------------------

        private void UpdateLocomotionAndBounds(Vector2 moveInput, float dt)
        {
            FighterController opp = ResolveOpponent();

            // Smoothly face opponent
            if (opp != null)
            {
                Vector3 toOpp = opp.transform.position - transform.position;
                toOpp.y = 0f;
                if (toOpp.sqrMagnitude > 0.001f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(toOpp.normalized, Vector3.up);
                    float turnMult = _isAttacking ? 0.35f : 1.0f;
                    if (limbDamage != null) turnMult *= Mathf.Lerp(0.65f, 1.0f, limbDamage.GetLegMobilityMultiplier());
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, turnSpeedDegrees * turnMult * dt);
                }
            }

            float legMult = limbDamage != null ? limbDamage.GetLegMobilityMultiplier() : 1f;
            float guardMult = (_activeGuard == GuardState.HighGuard || _activeGuard == GuardState.LowGuard) ? 0.55f : 1.0f;
            float attackMult = _isAttacking ? 0.25f : 1.0f;
            float stumbleMult = IsStaggerLocked ? 0.22f : 1.0f;
            float maxSpeed = baseMoveSpeed * legMult * guardMult * attackMult * stumbleMult;

            // Fighter-relative movement (W advances toward opponent, A/D circles around opponent)
            Vector3 desiredDir = transform.forward * moveInput.y + transform.right * moveInput.x;
            desiredDir.y = 0f;
            if (desiredDir.sqrMagnitude > 1f) desiredDir.Normalize();

            Vector3 targetVelocity = desiredDir * maxSpeed;

            // Slip lateral burst
            if (_slipTimer > 0f)
            {
                float slipDir = _activeGuard == GuardState.SlipRight ? 1f : -1f;
                targetVelocity += transform.right * (slipDir * 2.2f * legMult);
            }

            // Arena Hazard traction (OilSlick drastically lowers friction & causes momentum drift!)
            float accel = currentHazard == ArenaHazardMode.OilSlick ? 5.2f : (currentHazard == ArenaHazardMode.Rain ? 13.5f : 18.0f);
            float decel = currentHazard == ArenaHazardMode.OilSlick ? 3.2f : (currentHazard == ArenaHazardMode.Rain ? 14.5f : 20.0f);
            float rate = targetVelocity.sqrMagnitude > 0.01f ? accel : decel;

            _worldVelocity = Vector3.MoveTowards(_worldVelocity, targetVelocity, rate * dt);

            // Wave 13: Integrate smooth physics knockback velocity (Newton 3rd-Law recoil + heavy hit slides + steel cable rebounds!)
            float kbDrag = currentHazard == ArenaHazardMode.OilSlick ? 5.5f : 9.5f;
            _knockbackVelocity *= Mathf.Exp(-kbDrag * dt);
            if (_knockbackVelocity.sqrMagnitude < 0.0004f) _knockbackVelocity = Vector3.zero;

            // Emit boot-scrape metallic sparks & audio when a 1.5-ton robot skids backward across the steel deck!
            float kbSpeed = _knockbackVelocity.magnitude;
            if (!IsKnockedDown && kbSpeed > 1.35f && _bootScrapeFxCooldown <= 0f)
            {
                _bootScrapeFxCooldown = 0.18f;
                float scrape01 = Mathf.Clamp01((kbSpeed - 1.0f) / 3.2f);
                Vector3 slideDir = _knockbackVelocity / kbSpeed;
                var vfxMgr = ServiceHub.CombatVfx as CombatVfxManager;
                if (vfxMgr != null)
                {
                    Vector3 lPos = rigRefs != null && rigRefs.LeftFoot != null ? rigRefs.LeftFoot.position : transform.position - transform.right * 0.2f;
                    Vector3 rPos = rigRefs != null && rigRefs.RightFoot != null ? rigRefs.RightFoot.position : transform.position + transform.right * 0.2f;
                    lPos.y = 0.02f;
                    rPos.y = 0.02f;
                    vfxMgr.SpawnBootScrapeSparks(lPos, slideDir, scrape01);
                    vfxMgr.SpawnBootScrapeSparks(rPos, slideDir, scrape01);
                }
                (ServiceHub.CombatAudio as ProceduralCombatAudio)?.PlayBootScrape(transform.position, scrape01);
                if (kbSpeed > 2.0f)
                {
                    Vector3 markPos = transform.position;
                    markPos.y = 0.005f;
                    OnFloorBattleMarkRequested?.Invoke(markPos, slideDir, false, Mathf.Lerp(0.65f, 1.05f, scrape01));
                }
            }

            Vector3 totalVelocity = _worldVelocity + _knockbackVelocity;
            Vector3 pos = transform.position + totalVelocity * dt;
            pos.y = 0f;

            // Enforce non-overlapping fighter separation (~0.56m radius -> ~0.92m slim torso clinch separation)
            if (opp != null && !opp.IsKnockedDown)
            {
                if (!_opponentCapsulesBound) SyncOpponentCapsulesToAnimator();

                Vector3 delta = pos - opp.transform.position;
                delta.y = 0f;
                float minSeparation = separationRadius * 1.86f; // ~1.04m matching Wave 15 heroic V-taper pectorals
                float dist = delta.magnitude;
                if (dist < minSeparation)
                {
                    Vector3 pushDir = dist > 0.001f ? delta / dist : -transform.forward;
                    pos = opp.transform.position + pushDir * minSeparation;
                    pos.y = 0f;
                }
            }

            // Wave 13/15 Dynamic Braided Steel Ring-Cable Collision & Elastic Rebound (adaptive to 2.32-2.56m fighter height!)
            float liveFighterHeight = rigRefs != null && rigRefs.Head != null
                ? Mathf.Clamp(rigRefs.Head.position.y - transform.position.y + 0.18f, 2.15f, 2.65f)
                : 2.42f;
            Vector3 cableImpulse = SteelRingCablePhysics.ResolveFighterRingCableCollision(
                pos, totalVelocity, separationRadius, liveFighterHeight, out float cableImpact01, out Vector3 _);
            if (cableImpulse.sqrMagnitude > 1e-5f)
            {
                _knockbackVelocity += new Vector3(cableImpulse.x, 0f, cableImpulse.z) * dt;
            }

            float outerRingLimit = ringHalfExtent + 0.34f;
            pos.x = Mathf.Clamp(pos.x, -outerRingLimit, outerRingLimit);
            pos.z = Mathf.Clamp(pos.z, -outerRingLimit, outerRingLimit);
            transform.position = pos;

            // Drive procedural footwork stride in local space
            Vector3 localVel = transform.InverseTransformDirection(_worldVelocity);
            boxingAnimator?.SetLocomotionVelocity(localVel);
        }

        // ------------------------------------------------------------------
        // 4-Phase Attack State Machine & Hit Resolution
        // ------------------------------------------------------------------

        private void QueueAttackInternal(
            AttackType attack,
            BodyPartId preferredTarget,
            bool useExplicitTarget,
            bool fromVoice,
            float dmgBonus,
            float speedBonus,
            int voiceTokenId = 0)
        {
            if (!isEnabled || IsKnockedDown || _isReplayPaused || currentPhase != GameMatchPhase.Fighting) return;
            if (IsStaggerLocked) return;

            // Cap buffer queue cleanly so rapid combos stay snappy
            if (_attackQueue.Count >= 8) return;

            _attackQueue.Enqueue(new QueuedStrike
            {
                Attack = attack,
                PreferredTarget = preferredTarget,
                UseExplicitTarget = useExplicitTarget,
                FromVoiceCommand = fromVoice,
                DamageBonusMultiplier = dmgBonus,
                SpeedBonusMultiplier = speedBonus,
                VoiceTokenId = voiceTokenId
            });
        }

        private void UpdateAttackStateMachine(float dt)
        {
            if (!_isAttacking)
            {
                if (_attackQueue.Count > 0 && _slipTimer <= 0f && !IsStaggerLocked)
                {
                    StartNextQueuedAttack(_attackQueue.Dequeue());
                }
                return;
            }

            float limbSpeed = limbDamage != null ? limbDamage.GetAttackSpeedMultiplier(_currentSpec.AttackingArm) : 1f;
            float underdogMult = limbDamage != null ? limbDamage.UnderdogSpeedMultiplier : 1f;
            float speedScale = Mathf.Clamp(limbSpeed * _currentStrike.SpeedBonusMultiplier * underdogMult, 0.45f, 1.55f);
            float jitterPenalty = (limbDamage != null && limbDamage.HasCalibrationJitter && _attackPhase == AttackMotionPhase.Telegraph) ? 0.08f : 0f;

            _attackPhaseElapsed += dt;

            switch (_attackPhase)
            {
                case AttackMotionPhase.Telegraph:
                {
                    float dur = (_currentSpec.TelegraphDuration / speedScale) + jitterPenalty;
                    float progress = dur > 0.001f ? Mathf.Clamp01(_attackPhaseElapsed / dur) : 1f;
                    boxingAnimator?.SetAttackState(_currentSpec.Type, AttackMotionPhase.Telegraph, progress);

                    if (_attackPhaseElapsed >= dur)
                    {
                        _attackPhase = AttackMotionPhase.Active;
                        _attackPhaseElapsed = 0f;
                        _hitResolvedThisSwing = false;
                        _wasBlockedThisSwing = false;
                        _recoilOverextensionMultiplier = 1f;
                        _lungeDirection = transform.forward;
                        BeginActiveStrikeSweep();

                        if (_servoWhirCooldown <= 0f)
                        {
                            _servoWhirCooldown = 0.22f;
                            ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 1.5f, _currentSpec.IsHeavy ? 0.9f : 0.45f);
                        }
                    }
                    break;
                }

                case AttackMotionPhase.Active:
                {
                    float dur = _currentSpec.ActiveDuration / speedScale;
                    float progress = dur > 0.001f ? Mathf.Clamp01(_attackPhaseElapsed / dur) : 1f;
                    _activePhaseNormalizedT = progress;
                    UpdateLivePunchAimTarget();
                    boxingAnimator?.SetAttackState(_currentSpec.Type, AttackMotionPhase.Active, progress);

                    // Forward athletic punch lunge (respecting ring bounds & opponent separation)
                    ApplyForwardLunge(_currentSpec.LungeDistance * (dt / Mathf.Max(0.05f, dur)));

                    // NOTE: Hit detection runs strictly via 120Hz swept SphereCast in FixedUpdate()!
                    if (_attackPhaseElapsed >= dur)
                    {
                        if (!_hitResolvedThisSwing)
                        {
                            // True physical whiff: 0 damage + overextension recovery!
                            HandleAttackWhiff();
                            _attackPhase = AttackMotionPhase.Recoil;
                        }
                        else
                        {
                            _attackPhase = AttackMotionPhase.HitHold;
                        }
                        _attackPhaseElapsed = 0f;
                        _hasPrevStrikeWorldCenter = false;
                    }
                    break;
                }

                case AttackMotionPhase.HitHold:
                {
                    float dur = _wasBlockedThisSwing ? _currentSpec.HitHoldDuration * 0.65f : _currentSpec.HitHoldDuration;
                    boxingAnimator?.SetAttackState(_currentSpec.Type, AttackMotionPhase.HitHold, 1f);

                    if (_attackPhaseElapsed >= dur)
                    {
                        _attackPhase = AttackMotionPhase.Recoil;
                        _attackPhaseElapsed = 0f;
                    }
                    break;
                }

                case AttackMotionPhase.Recoil:
                {
                    float dur = (_currentSpec.RecoilDuration * _recoilOverextensionMultiplier) / speedScale;
                    float progress = dur > 0.001f ? Mathf.Clamp01(_attackPhaseElapsed / dur) : 1f;
                    boxingAnimator?.SetAttackState(_currentSpec.Type, AttackMotionPhase.Recoil, progress);

                    // Wave 5 Noisy-Boy Combo Link-Cancel: smoothly pivot into the next queued strike at 38% Recoil!
                    if (progress >= 0.38f && _recoilOverextensionMultiplier <= 1.20f && !IsStaggerLocked)
                    {
                        if (_attackQueue.Count > 0)
                        {
                            _comboLinkCancelCount++;
                            _isAttacking = false;
                            boxingAnimator?.ClearAttackState();
                            StartNextQueuedAttack(_attackQueue.Dequeue());
                            return;
                        }
                        if (_tacticalQueue.Count > 0 &&
                            VoiceActionBinding.TryGetAttackType(_tacticalQueue.Peek().Kind, out AttackType chainedTacticalAtk))
                        {
                            QueuedTacticalAction nextAct = _tacticalQueue.Dequeue();
                            if (chainedTacticalAtk == AttackType.OverdriveHaymaker)
                            {
                                limbDamage?.AddOverdriveCharge(35f);
                            }
                            _comboLinkCancelCount++;
                            _isAttacking = false;
                            boxingAnimator?.ClearAttackState();
                            StartNextQueuedAttack(new QueuedStrike
                            {
                                Attack = chainedTacticalAtk,
                                PreferredTarget = BodyPartId.Head,
                                UseExplicitTarget = false,
                                FromVoiceCommand = true,
                                DamageBonusMultiplier = nextAct.DamageBonusMultiplier,
                                SpeedBonusMultiplier = nextAct.SpeedBonusMultiplier,
                                VoiceTokenId = nextAct.VoiceTokenId
                            });
                            return;
                        }
                    }

                    if (_attackPhaseElapsed >= dur)
                    {
                        _isAttacking = false;
                        _attackPhase = AttackMotionPhase.None;
                        _recoilOverextensionMultiplier = 1f;
                        boxingAnimator?.ClearAttackState();

                        if (_currentStrike.VoiceTokenId > 0)
                        {
                            CompleteVoiceToken(_currentStrike.VoiceTokenId);
                            if (_activeVoiceTokenId == _currentStrike.VoiceTokenId) _activeVoiceTokenId = 0;
                            if (_attackQueue.Count == 0 && _tacticalQueue.Count == 0)
                            {
                                _voiceTickerAutoClearTimer = 2.2f;
                            }
                            EmitVoiceQueueTickerUpdate();
                        }
                    }
                    break;
                }
            }
        }

        private void StartNextQueuedAttack(QueuedStrike strike)
        {
            AttackSpec spec = GetAttackSpec(strike.Attack);

            if (strike.VoiceTokenId > 0)
            {
                MarkVoiceTokenExecuting(strike.VoiceTokenId);
            }
            else if (_activeVoiceTokenId > 0)
            {
                CompleteVoiceToken(_activeVoiceTokenId);
                _activeVoiceTokenId = 0;
                EmitVoiceQueueTickerUpdate();
            }

            // If attacking arm/legs are critically ruined (<15%), downgrade heavy strike safely
            if (spec.IsHeavy && limbDamage != null && !limbDamage.CanExecuteHeavyAttackWithLimb(spec.AttackingArm))
            {
                if (spec.AttackingArm == BodyPartId.Legs)
                {
                    strike.Attack = AttackType.FrontPushKick;
                }
                else
                {
                    strike.Attack = spec.AttackingArm == BodyPartId.LeftArm ? AttackType.LeftJab : AttackType.RightCross;
                }
                spec = GetAttackSpec(strike.Attack);
            }

            // Require minimal stamina (except allow emergency slow punches)
            if (limbDamage != null)
            {
                limbDamage.ConsumeStamina(spec.StaminaCost);
                limbDamage.AddCoreHeat(spec.HeatGenerated);

                if (spec.Type == AttackType.OverdriveHaymaker && !strike.FromVoiceCommand)
                {
                    if (limbDamage.Vitals.OverdriveCharge >= 50f)
                    {
                        strike.DamageBonusMultiplier *= 1.25f;
                        limbDamage.AddOverdriveCharge(-50f);
                    }
                }
            }

            // Drop guard while committing to a strike
            if (_activeGuard == GuardState.HighGuard || _activeGuard == GuardState.LowGuard)
            {
                _activeGuard = GuardState.None;
                limbDamage?.SetGuardState(GuardState.None);
                boxingAnimator?.SetGuardState(GuardState.None);
            }

            _currentStrike = strike;
            _currentSpec = spec;
            _isAttacking = true;
            _attackPhase = AttackMotionPhase.Telegraph;
            _attackPhaseElapsed = 0f;
            _hitResolvedThisSwing = false;
            _wasBlockedThisSwing = false;
            _recoilOverextensionMultiplier = 1f;
            _hasPrevStrikeWorldCenter = false;
            UpdateLivePunchAimTarget();

            // Wave 5 Twin-Cities Heavy Windup Broadcast (enables HUD/VFX/Audio telegraph & Counter-Breaker window!)
            if (spec.IsHeavyWindup)
            {
                float limbSpeed = limbDamage != null ? limbDamage.GetAttackSpeedMultiplier(spec.AttackingArm) : 1f;
                float underdogMult = limbDamage != null ? limbDamage.UnderdogSpeedMultiplier : 1f;
                float speedScale = Mathf.Clamp(limbSpeed * strike.SpeedBonusMultiplier * underdogMult, 0.45f, 1.55f);
                float windupDur = spec.TelegraphDuration / speedScale;
                CombatEvents.RaiseHeavyWindupStarted(fighterIndex, spec.Type, spec.AttackingArm, windupDur);
            }
        }

        // ------------------------------------------------------------------
        // Centimetre-Accurate 120Hz Swept SphereCast Physical Hit Detection
        // ------------------------------------------------------------------

        private void FixedUpdate()
        {
            if (_isReplayPaused || !isEnabled || currentPhase != GameMatchPhase.Fighting || IsKnockedDown)
            {
                _hasPrevStrikeWorldCenter = false;
                return;
            }

            if (!_isAttacking || _attackPhase != AttackMotionPhase.Active || _hitResolvedThisSwing)
            {
                return;
            }

            if (_activeStrikeVolume == null)
            {
                _activeStrikeVolume = ResolveStrikeVolumeForSpec(_currentSpec);
                if (_activeStrikeVolume == null) return;
            }

            // Sync PhysX collider transforms immediately so IK-driven StrikeVolumes & RobotHitboxes are exact to <1mm
            Physics.SyncTransforms();

            Vector3 currCenter = _activeStrikeVolume.WorldCenter;
            float radius = _activeStrikeVolume.WorldRadius;

            if (!_hasPrevStrikeWorldCenter)
            {
                _prevStrikeWorldCenter = currCenter;
                _hasPrevStrikeWorldCenter = true;
                return;
            }

            Vector3 delta = currCenter - _prevStrikeWorldCenter;
            float sweepDist = delta.magnitude;
            float instantSpeedMps = sweepDist / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
            if (instantSpeedMps > _peakStrikeSpeedMps) _peakStrikeSpeedMps = instantSpeedMps;

            bool foundHit = false;
            bool bestIsHead = false;
            Collider bestCollider = null;
            BodyPartHitbox bestHitbox = null;
            StrikeVolume bestGuardStrikeVol = null;
            Vector3 bestContactPoint = currCenter;
            Vector3 bestContactNormal = -transform.forward;
            float bestSortDist = float.MaxValue;

            FighterController oppForPriority = ResolveOpponent();
            bool preferUnguardedHead = (_currentSpec.IsHighAttack || (_currentStrike.UseExplicitTarget && _currentStrike.PreferredTarget == BodyPartId.Head)) &&
                                       oppForPriority != null &&
                                       oppForPriority.CurrentGuard != GuardState.HighGuard &&
                                       !oppForPriority.IsSlipping;

            // 1. Primary Swept SphereCast from previous physics step to current physics step
            if (sweepDist > 1e-5f)
            {
                Vector3 sweepDir = delta / sweepDist;
                int hitCount = Physics.SphereCastNonAlloc(
                    _prevStrikeWorldCenter,
                    radius,
                    sweepDir,
                    _sphereCastBuffer,
                    sweepDist,
                    _strikeQueryMask,
                    QueryTriggerInteraction.Collide);

                for (int i = 0; i < hitCount; i++)
                {
                    RaycastHit rh = _sphereCastBuffer[i];
                    if (rh.collider == null || !TryClassifyOpponentCollider(rh.collider, out BodyPartHitbox hb, out StrikeVolume sv))
                    {
                        continue;
                    }

                    bool isHeadHit = hb != null && hb.Part == BodyPartId.Head;
                    if (preferUnguardedHead && bestIsHead && !isHeadHit)
                    {
                        continue;
                    }

                    Vector3 surfacePt;
                    Vector3 normal;
                    float sortDist;

                    if (rh.distance > 1e-4f)
                    {
                        // Snap to exact collider surface (<= 0.1mm from surface, never inside!)
                        surfacePt = rh.collider.ClosestPoint(rh.point);
                        normal = rh.normal.sqrMagnitude > 1e-5f ? rh.normal.normalized : -sweepDir;
                        sortDist = rh.distance;
                    }
                    else
                    {
                        // Initial-frame overlap: ClosestPoint from incoming _prevStrikeWorldCenter finds true front entry surface!
                        surfacePt = rh.collider.ClosestPoint(_prevStrikeWorldCenter);
                        Vector3 n = _prevStrikeWorldCenter - surfacePt;
                        normal = n.sqrMagnitude > 1e-6f ? n.normalized : -sweepDir;
                        sortDist = Vector3.Distance(_prevStrikeWorldCenter, surfacePt);
                    }

                    bool upgradesToHead = preferUnguardedHead && isHeadHit && !bestIsHead;
                    if (upgradesToHead || sortDist < bestSortDist)
                    {
                        bestSortDist = sortDist;
                        bestIsHead = isHeadHit;
                        bestCollider = rh.collider;
                        bestHitbox = hb;
                        bestGuardStrikeVol = sv;
                        bestContactPoint = surfacePt;
                        bestContactNormal = normal;
                        foundHit = true;
                    }
                }
            }

            // 2. Fallback OverlapSphere at current position (catches zero-displacement / immediate start-of-active contacts)
            if (!foundHit)
            {
                int overlapCount = Physics.OverlapSphereNonAlloc(
                    currCenter,
                    radius,
                    _overlapBuffer,
                    _strikeQueryMask,
                    QueryTriggerInteraction.Collide);

                for (int i = 0; i < overlapCount; i++)
                {
                    Collider col = _overlapBuffer[i];
                    if (col == null || !TryClassifyOpponentCollider(col, out BodyPartHitbox hb, out StrikeVolume sv))
                    {
                        continue;
                    }

                    bool isHeadHit = hb != null && hb.Part == BodyPartId.Head;
                    if (preferUnguardedHead && bestIsHead && !isHeadHit)
                    {
                        continue;
                    }

                    Vector3 refPt = sweepDist > 1e-4f ? _prevStrikeWorldCenter : (currCenter - transform.forward * (radius + 0.05f));
                    Vector3 surfacePt = col.ClosestPoint(refPt);
                    float distFromIncoming = Vector3.Distance(refPt, surfacePt);

                    bool upgradesToHead = preferUnguardedHead && isHeadHit && !bestIsHead;
                    if (upgradesToHead || distFromIncoming < bestSortDist)
                    {
                        bestSortDist = distFromIncoming;
                        bestIsHead = isHeadHit;
                        bestCollider = col;
                        bestHitbox = hb;
                        bestGuardStrikeVol = sv;
                        bestContactPoint = surfacePt;
                        Vector3 n = refPt - surfacePt;
                        bestContactNormal = n.sqrMagnitude > 1e-6f ? n.normalized : -transform.forward;
                        foundHit = true;
                    }
                }
            }

            if (foundHit && bestCollider != null && oppForPriority != null)
            {
                // Wave 19 Millimeter-Exact Visual-to-Hitbox Gate:
                // Reject oversized SphereCast / OverlapSphere hits if the actual rendered outer-armor OBBs
                // are still > 8mm apart in empty air! Wait for true flush visual contact (<= 8mm).
                float visualGap = RobotSolidCollisionSolver.ComputeAttackLimbVisualSurfaceGap(
                    this, _currentSpec.AttackingArm, _currentSpec.Type, oppForPriority,
                    out _, out _, out Vector3 exactVisualSurfacePt, out Vector3 exactVisualNormal);

                if (visualGap <= 0.008f)
                {
                    float contactSpeedMps = Mathf.Max(instantSpeedMps, _peakStrikeSpeedMps);
                    ResolvePhysicalSweepContact(
                        bestCollider, bestHitbox, bestGuardStrikeVol,
                        exactVisualSurfacePt, exactVisualNormal,
                        radius, contactSpeedMps,
                        isOuterArmorHullContact: true,
                        visualSurfaceGapMeters: visualGap);
                }
            }

            _prevStrikeWorldCenter = currCenter;
        }

        private void BeginActiveStrikeSweep()
        {
            if (_leftGloveVolume == null && _rightGloveVolume == null) RefreshStrikeVolumes();
            _activeStrikeVolume = ResolveStrikeVolumeForSpec(_currentSpec);
            _peakStrikeSpeedMps = 0f;
            if (_activeStrikeVolume != null)
            {
                _prevStrikeWorldCenter = _activeStrikeVolume.WorldCenter;
                _hasPrevStrikeWorldCenter = true;
            }
            else
            {
                _hasPrevStrikeWorldCenter = false;
            }
        }

        private StrikeVolume ResolveStrikeVolumeForSpec(AttackSpec spec)
        {
            if (spec.Type == AttackType.KneeStrike)
            {
                return _rightKneeVolume != null ? _rightKneeVolume : _leftKneeVolume;
            }
            if (spec.AttackingArm == BodyPartId.Legs)
            {
                return _rightShinVolume != null ? _rightShinVolume : _leftShinVolume;
            }
            if (spec.AttackingArm == BodyPartId.LeftArm)
            {
                return _leftGloveVolume;
            }
            return _rightGloveVolume;
        }

        private bool TryClassifyOpponentCollider(Collider col, out BodyPartHitbox hitbox, out StrikeVolume strikeVolume)
        {
            hitbox = null;
            strikeVolume = null;
            if (col == null || col.transform.IsChildOf(transform)) return false;

            hitbox = col.GetComponent<BodyPartHitbox>();
            if (hitbox != null)
            {
                return hitbox.FighterIndex != fighterIndex;
            }

            strikeVolume = col.GetComponent<StrikeVolume>();
            if (strikeVolume != null)
            {
                return strikeVolume.FighterIndex != fighterIndex;
            }

            return false;
        }

        private void UpdateLivePunchAimTarget()
        {
            if (boxingAnimator == null) return;

            FighterController opp = ResolveOpponent();
            if (opp == null || opp.IsKnockedDown || opp.Rig == null)
            {
                boxingAnimator.SetPunchAimTarget(null);
                return;
            }

            BodyPartId aimPart = _currentStrike.UseExplicitTarget ? _currentStrike.PreferredTarget : _currentSpec.DefaultTarget;
            Transform joint = opp.Rig.GetJointForPart(aimPart);
            if (joint != null)
            {
                boxingAnimator.SetPunchAimTarget(joint.position);
            }
            else
            {
                boxingAnimator.SetPunchAimTarget(opp.transform.position + Vector3.up * 1.85f);
            }
        }

        /// <summary>
        /// Wave 16 Swept Outer-Armor Hull Contact Entrypoint: called by ProceduralBoxingAnimator the exact instant
        /// a striking glove/shin's outer hull touches any of the opponent's 13 outer-armor capsules!
        /// Routes straight through ResolvePhysicalSweepContact so damage, sparks, shockwave, Hit-Stop,
        /// Smothering, Flash-KD, and Newton-3rd-Law recoil fire flush on the rendered clearcoat surface!
        /// </summary>
        public void NotifySolidHullStrikeContact(
            BodyPartId hitPart,
            SolidHullRegion hitRegion,
            Vector3 contactPoint,
            Vector3 contactNormal,
            float strikerRadius)
        {
            if (!_isAttacking || _attackPhase != AttackMotionPhase.Active || _hitResolvedThisSwing) return;
            FighterController defender = ResolveOpponent();
            if (defender == null || defender.IsKnockedDown || defender._wakeupInvulnTimer > 0f) return;

            // Wave 18 Mutual Steel Fist Clash: check BEFORE resolving normal strike hit!
            bool contactIsGloveOrForearm = hitRegion == SolidHullRegion.LeftGlove || hitRegion == SolidHullRegion.RightGlove ||
                                           hitRegion == SolidHullRegion.LeftForearm || hitRegion == SolidHullRegion.RightForearm;
            if (IsActivelySwingingPunch && defender.IsActivelySwingingPunch && contactIsGloveOrForearm &&
                (Time.time - LastFistClashTime) >= FistClashGlobalCooldownSeconds)
            {
                TriggerMutualFistClash(this, defender, contactPoint);
                return;
            }

            BodyPartHitbox matchedHitbox = null;
            Collider matchedCol = null;
            bool isGuardRegion = (hitRegion == SolidHullRegion.LeftGlove || hitRegion == SolidHullRegion.RightGlove ||
                                  hitRegion == SolidHullRegion.LeftForearm || hitRegion == SolidHullRegion.RightForearm) &&
                                 (defender.CurrentGuard == GuardState.HighGuard || defender.CurrentGuard == GuardState.LowGuard);

            if (defender._ownArmorHitboxes != null)
            {
                float bestD = float.MaxValue;
                for (int i = 0; i < defender._ownArmorHitboxes.Length; i++)
                {
                    var hb = defender._ownArmorHitboxes[i];
                    if (hb == null || hb.HitCollider == null) continue;
                    if (hb.Part != hitPart) continue;
                    float d = Vector3.SqrMagnitude(hb.HitCollider.bounds.center - contactPoint);
                    if (d < bestD)
                    {
                        bestD = d;
                        matchedHitbox = hb;
                        matchedCol = hb.HitCollider;
                    }
                }
                if (matchedHitbox == null && defender._ownArmorHitboxes.Length > 0)
                {
                    matchedHitbox = defender._ownArmorHitboxes[0];
                    matchedCol = matchedHitbox != null ? matchedHitbox.HitCollider : null;
                }
            }

            StrikeVolume guardVol = isGuardRegion
                ? ((hitRegion == SolidHullRegion.LeftGlove || hitRegion == SolidHullRegion.LeftForearm) ? defender._leftGloveVolume : defender._rightGloveVolume)
                : null;

            float contactSpeedMps = Mathf.Max(_peakStrikeSpeedMps, _currentSpec.IsHeavy ? 10.2f : 8.6f);
            ResolvePhysicalSweepContact(
                matchedCol, matchedHitbox, guardVol, contactPoint, contactNormal,
                strikerRadius, contactSpeedMps,
                isOuterArmorHullContact: true,
                visualSurfaceGapMeters: RobotSolidBodyHull.ArmorSkinPadding);
        }

        private void ResolvePhysicalSweepContact(
            Collider hitCollider,
            BodyPartHitbox hitbox,
            StrikeVolume guardStrikeVol,
            Vector3 exactContactPoint,
            Vector3 contactNormal,
            float strikerRadius,
            float impactSpeedMps,
            bool isOuterArmorHullContact = false,
            float visualSurfaceGapMeters = 0f)
        {
            FighterController defender = ResolveOpponent();
            if (defender == null || defender.IsKnockedDown || defender._wakeupInvulnTimer > 0f) return;

            // Wave 18 Mutual Steel Fist Clash fallback check (catches 120Hz SphereCast glove-on-glove collisions too!)
            bool hitOppArmOrGlove = guardStrikeVol != null ||
                                    (hitbox != null && (hitbox.IsGuardSurface || hitbox.Part == BodyPartId.LeftArm || hitbox.Part == BodyPartId.RightArm));
            if (IsActivelySwingingPunch && defender.IsActivelySwingingPunch && hitOppArmOrGlove &&
                (Time.time - LastFistClashTime) >= FistClashGlobalCooldownSeconds)
            {
                TriggerMutualFistClash(this, defender, exactContactPoint);
                return;
            }

            _hitResolvedThisSwing = true;
            _hasPrevStrikeWorldCenter = false;
            LastHitVisualSurfaceGapMeters = Mathf.Max(0f, visualSurfaceGapMeters);

            // Verify exact surface distance (for outer-armor hull contact, preserve exact outermost clearcoat surface!)
            if (!isOuterArmorHullContact && hitCollider != null)
            {
                Vector3 verifiedSurface = hitCollider.ClosestPoint(exactContactPoint);
                _lastContactSurfaceDistanceMeters = Vector3.Distance(exactContactPoint, verifiedSurface);
                exactContactPoint = verifiedSurface;
            }
            else
            {
                _lastContactSurfaceDistanceMeters = 0f;
            }
            _lastImpactSpeedMps = impactSpeedMps;

            // Determine physical target part & whether glove met opponent's guarding glove/forearm!
            bool hitGuardVolume = guardStrikeVol != null || (hitbox != null && hitbox.IsGuardSurface);
            BodyPartId targetPart = hitbox != null
                ? hitbox.Part
                : (guardStrikeVol != null ? guardStrikeVol.SourceLimb : BodyPartId.TorsoCore);

            // Physical guard check: active HighGuard / LowGuard blocks cleanly!
            // Passive unguarded lowered arms (GuardState.None) do NOT count as an active HighGuard block!
            bool wasBlocked = hitGuardVolume && (defender.CurrentGuard == GuardState.HighGuard ||
                                                 defender.CurrentGuard == GuardState.LowGuard);

            // Wave 13 Final Polish: Unguarded-Chin Clean Hit Priority!
            // If defender drops HighGuard (!HighGuard && !IsSlipping) and a head-targeted strike clips
            // a passive lowered forearm/arm near head/jaw height, punch straight through into BodyPartId.Head!
            bool headTargetedStrike = _currentSpec.IsHighAttack ||
                                      (_currentStrike.UseExplicitTarget && _currentStrike.PreferredTarget == BodyPartId.Head);
            if (headTargetedStrike && !wasBlocked &&
                defender.CurrentGuard != GuardState.HighGuard && !defender.IsSlipping &&
                (targetPart == BodyPartId.LeftArm || targetPart == BodyPartId.RightArm || hitGuardVolume))
            {
                Transform defHead = defender.Rig != null ? defender.Rig.Head : null;
                Vector3 headPos = defHead != null ? defHead.position : defender.transform.position + Vector3.up * 2.20f;
                float horizDistToHead = Vector2.Distance(new Vector2(exactContactPoint.x, exactContactPoint.z), new Vector2(headPos.x, headPos.z));
                if (exactContactPoint.y >= headPos.y - 0.36f || horizDistToHead <= 0.45f)
                {
                    targetPart = BodyPartId.Head;
                    wasBlocked = false;
                    exactContactPoint = Vector3.Lerp(exactContactPoint, headPos + contactNormal * 0.12f, 0.55f);
                }
            }
            _wasBlockedThisSwing = wasBlocked;

            // STOP THE STRIKING GLOVE FLUSH OUTSIDE THE CONTACT SURFACE (ONLY overwrite LockStrikeHardStop on FixedUpdate
            // SphereCast contact — on Wave 17 outer-armor OBB swept contact, ProceduralBoxingAnimator ALREADY locked the
            // exact non-penetrating front-side substep!)
            if (!isOuterArmorHullContact && (_currentSpec.AttackingArm == BodyPartId.LeftArm || _currentSpec.AttackingArm == BodyPartId.RightArm))
            {
                Vector3 stoppedGloveCenter = exactContactPoint + contactNormal * (strikerRadius * 1.015f);
                boxingAnimator?.LockStrikeHardStop(_currentSpec.AttackingArm == BodyPartId.LeftArm, stoppedGloveCenter, 0.055f);
            }

            // Transition immediately into HitHold on contact so glove freezes on surface then recoils!
            _attackPhase = AttackMotionPhase.HitHold;
            _attackPhaseElapsed = 0f;

            // Wave 13/15 Pillar 1: Close-Range Physical Punch Smothering & Tangential Deflection
            // Straight linear punches (LeftJab / RightCross) need ~0.92-0.96m (scaled to 1.13-1.25m arm reach); interior strikes NEVER smother!
            Vector3 horizToDef = defender.transform.position - transform.position;
            horizToDef.y = 0f;
            float centerDist = horizToDef.magnitude;
            bool isStraightLinear = _currentSpec.Type == AttackType.LeftJab || _currentSpec.Type == AttackType.RightCross;
            float liveArmReach = boxingAnimator != null ? Mathf.Max(boxingAnimator.LeftArmTotalReach, boxingAnimator.RightArmTotalReach) : 1.15f;
            float smotherCloseDist = Mathf.Clamp(liveArmReach * 0.78f, 0.92f, 0.96f);
            bool isSmothered = isStraightLinear && (centerDist < smotherCloseDist || (_activePhaseNormalizedT < 0.42f && centerDist < smotherCloseDist + 0.20f));
            LastStrikeWasSmothered = isSmothered;
            if (isSmothered)
            {
                SmotheredPunchCount++;
            }

            // Wave 18 Timed Perfect Parry (0.16s HighGuard snap-parry):
            // 100% chip damage negated, +12 Stamina to defender, +0.35s attacker recoil stun,
            // 1.35x Counter Damage Buff (1.1s) on defender, brief 0.22s 0.48x tactical slow-mo flash!
            if (!isSmothered && defender.IsInPerfectParryWindow && (wasBlocked || headTargetedStrike))
            {
                Vector3 parryFlatNormal = new Vector3(contactNormal.x, 0f, contactNormal.z);
                parryFlatNormal = parryFlatNormal.sqrMagnitude > 1e-4f ? parryFlatNormal.normalized : -transform.forward;
                float parrySideSign = _currentSpec.AttackingArm == BodyPartId.LeftArm ? 1f : -1f;
                bool parryIsRightArm = _currentSpec.AttackingArm == BodyPartId.RightArm;

                defender.PerfectParryCount++;
                defender.limbDamage?.RestoreStamina(12f);
                defender._counterBuffTimer = Mathf.Max(defender._counterBuffTimer, 1.1f);
                defender.TriggerTacticalParrySlowMo(0.22f, 0.48f);

                // Heavy attacker arm shock + 0.35s recovery stun + knockback
                if (_currentSpec.AttackingArm == BodyPartId.LeftArm || _currentSpec.AttackingArm == BodyPartId.RightArm)
                {
                    boxingAnimator?.TriggerAttackerImpactRecoil(parryIsRightArm, 1.0f);
                    boxingAnimator?.TriggerPunchDeflection(parryIsRightArm, parrySideSign, 1.0f);
                }
                ApplyCounterBreakerStagger(0.35f, _currentSpec.AttackingArm, parrySideSign);
                ApplyKnockbackVelocity(parryFlatNormal * 2.5f);
                ApplyHitStop(0.055f);
                defender.ApplyHitStop(0.045f);
                defender.boxingAnimator?.TriggerHitReaction(BodyPartId.LeftArm, 0.25f, -parrySideSign);

                var parryHitInfo = new AttackHitInfo
                {
                    AttackerIndex = fighterIndex,
                    DefenderIndex = defender.FighterIndex,
                    Attack = _currentSpec.Type,
                    TargetPart = targetPart,
                    RawDamage = 0f,
                    FinalDamage = 0f,
                    HeatAdded = 0f,
                    BalanceDamage = 0f,
                    WasBlocked = true,
                    WasCounterHit = false,
                    WasCritical = false,
                    WasCounterBreaker = false,
                    CausedGuardCrush = false,
                    CausedArmorDetach = false,
                    CausedKnockdown = false,
                    HitPoint = exactContactPoint,
                    HitNormal = contactNormal,
                    ImpactImpulse = parryFlatNormal * 4.5f,
                    Timestamp = Time.time
                };
                _lastHitInfo = parryHitInfo;

                ServiceHub.CombatVfx?.SpawnHitSparks(parryHitInfo);
                ServiceHub.CombatAudio?.PlayImpact(parryHitInfo);
                ServiceHub.CameraDirector?.TriggerCameraShake(0.24f, 0.16f);
                ServiceHub.CombatVfx?.TriggerImpactScreenFeedback(0.38f, defender.FighterIndex == 0);
                OnPerfectParry?.Invoke(defender, exactContactPoint, contactNormal);
                return;
            }

            // Damage scales physically with glove/shin speed at contact + limb condition + armor + counter window!
            float limbDmgMult = limbDamage != null ? limbDamage.GetAttackDamageMultiplier(_currentSpec.AttackingArm) : 1f;
            float speedFactor = Mathf.Clamp(impactSpeedMps / 9.0f, 0.55f, 1.45f);
            float hitboxMult = hitbox != null ? hitbox.DamageMultiplier : 1.0f;

            float guardMitigation = wasBlocked
                ? (defender.limbDamage != null
                    ? Mathf.Max(0.55f, defender.limbDamage.GetGuardMitigation(targetPart, defender.CurrentGuard != GuardState.None ? defender.CurrentGuard : GuardState.HighGuard))
                    : 0.65f)
                : 0f;

            float mArmor = defender.limbDamage != null ? defender.limbDamage.GetArmorDamageMultiplier(targetPart) : 1f;

            // Wave 5 Real-Steel Mechanic #1 + Wave 18 1.35x Parry/Slip Counter Buff
            bool wasCounterBreaker = !wasBlocked && !isSmothered && defender.IsInHeavyWindup;
            bool hasCounterBuff = !isSmothered && _counterBuffTimer > 0f;
            bool isCounter = wasCounterBreaker || hasCounterBuff || (!isSmothered && defender.IsInCounterWindow);
            float mCounter = (wasCounterBreaker || hasCounterBuff) ? CounterBuffDamageMultiplier : (isCounter ? 1.30f : 1.0f);
            if (hasCounterBuff) _counterBuffTimer = 0f;

            // Wave 13 Pillar 3: Real Boxing / Real Steel Unguarded-Chin Flash Knockdown & One-Punch KO!
            bool isFlashChinBomb = !wasBlocked && !isSmothered &&
                                   targetPart == BodyPartId.Head &&
                                   IsPowerHeadStrike(_currentSpec.Type) &&
                                   defender.CurrentGuard != GuardState.HighGuard &&
                                   !defender.IsSlipping &&
                                   defender._wakeupInvulnTimer <= 0f;

            // Wave 5 Real-Steel Mechanic #2: Guard Stability Drain & Guard Crush (💥 VỠ THỦ!)
            bool causedGuardCrush = false;
            if (wasBlocked && !isSmothered && defender.limbDamage != null)
            {
                float baseGuardDrain = _currentSpec.Type == AttackType.OverdriveHaymaker ? 44f
                    : (_currentSpec.IsHeavy ? 28f : 13f);
                float guardDrain = baseGuardDrain * Mathf.Clamp(speedFactor, 0.75f, 1.35f);
                causedGuardCrush = defender.limbDamage.DrainGuardStability(guardDrain);
            }

            float rawDamage = _currentSpec.BaseDamage * limbDmgMult * speedFactor * hitboxMult * mCounter * _currentStrike.DamageBonusMultiplier;
            float finalDamage = rawDamage * (1f - guardMitigation) * mArmor;
            float balanceDmg = _currentSpec.BalanceDamage * speedFactor * (wasBlocked ? (causedGuardCrush ? 1.0f : 0.35f) : (wasCounterBreaker ? 1.55f : (isCounter ? 1.35f : 1.0f)));
            float heatAdded = _currentSpec.HeatGenerated * (wasBlocked ? 0.4f : 1.0f);

            if (isSmothered)
            {
                finalDamage *= 0.28f;
                balanceDmg = 0f;
            }
            else if (isFlashChinBomb)
            {
                finalDamage *= 1.45f;
                balanceDmg *= 1.65f;
            }

            Vector3 flatNormal = new Vector3(contactNormal.x, 0f, contactNormal.z);
            flatNormal = flatNormal.sqrMagnitude > 1e-4f ? flatNormal.normalized : -transform.forward;
            Vector3 impactImpulse = (-flatNormal * (_currentSpec.IsHeavy ? 6.8f : 4.2f) * speedFactor) +
                                    Vector3.up * (_currentSpec.Type == AttackType.Uppercut ? 4.8f : 2.1f);

            float defenderHeadBeforeHit = defender.limbDamage != null && defender.limbDamage.Vitals != null
                ? defender.limbDamage.Vitals.Head.CurrentIntegrity
                : 100f;

            // Apply damage directly to the geometrically impacted limb!
            LimbDamageResult dmgResult = defender.limbDamage != null
                ? defender.limbDamage.ApplyDamage(targetPart, finalDamage, heatAdded, balanceDmg, impactImpulse, wasBlocked)
                : default;

            if (isFlashChinBomb && defender.limbDamage != null)
            {
                // Apply +65% bonus Head Overload trauma on an unguarded chin bomb!
                defender.limbDamage.ApplyHeadOverloadBonus(finalDamage * 0.65f);
            }

            // Evaluate Knockdown / Instant Flash KO condition
            bool triggersKnockdown = false;
            bool triggersInstantFlashKO = false;
            if (!wasBlocked && !isSmothered && defender.limbDamage != null && dmgResult.TriggeredStoppage == FightStoppageReason.None)
            {
                if (isFlashChinBomb)
                {
                    defender.LastKnockdownWasFlashChin = true;
                    defender.FlashKnockdownCount++;
                    if (defenderHeadBeforeHit < 45f || dmgResult.NewIntegrity < 45f ||
                        defender.limbDamage.Vitals.KnockdownCount >= LimbDamageController.MaxAllowedKnockdowns)
                    {
                        triggersInstantFlashKO = true;
                    }
                    else
                    {
                        triggersKnockdown = true;
                    }
                }
                else
                {
                    bool balanceDepleted = defender.limbDamage.Vitals.BalanceStability <= 0.01f;
                    bool legsCollapsed = defender.limbDamage.Vitals.Legs.CurrentIntegrity <= 0.01f;
                    bool heavyCriticalDrop = (_currentSpec.Type == AttackType.OverdriveHaymaker || (isCounter && _currentSpec.IsHeavy)) &&
                                             (defender.limbDamage.Vitals.Legs.CurrentIntegrity < 28f || defender.limbDamage.Vitals.Head.CurrentIntegrity < 22f);

                    triggersKnockdown = balanceDepleted || legsCollapsed || heavyCriticalDrop;
                    if (triggersKnockdown)
                    {
                        defender.LastKnockdownWasFlashChin = false;
                    }
                }
            }

            bool isCritical = !isSmothered && (dmgResult.NewIntegrity <= 25f || _currentSpec.Type == AttackType.OverdriveHaymaker || isCounter || causedGuardCrush || isFlashChinBomb);

            var hitInfo = new AttackHitInfo
            {
                AttackerIndex = fighterIndex,
                DefenderIndex = defender.FighterIndex,
                Attack = _currentSpec.Type,
                TargetPart = targetPart,
                RawDamage = rawDamage,
                FinalDamage = dmgResult.EffectiveDamage,
                HeatAdded = heatAdded,
                BalanceDamage = balanceDmg,
                WasBlocked = wasBlocked,
                WasCounterHit = isCounter,
                WasCritical = isCritical,
                WasCounterBreaker = wasCounterBreaker,
                CausedGuardCrush = causedGuardCrush,
                CausedArmorDetach = dmgResult.CausedArmorDetach,
                CausedKnockdown = triggersKnockdown || triggersInstantFlashKO,
                HitPoint = exactContactPoint,
                HitNormal = contactNormal,
                ImpactImpulse = impactImpulse,
                Timestamp = Time.time
            };
            _lastHitInfo = hitInfo;

            // Record decisive strike Vietnamese labels & exact world hit point for Final-KO Slow-Mo Replay banner!
            string atkVi = GetAttackDisplayNameVi(_currentSpec.Type);
            string partVi = GetBodyPartDisplayNameVi(targetPart);
            LastAttackDisplayNameVi = atkVi;
            LastHitTargetDisplayNameVi = partVi;
            LastHitWorldPosition = exactContactPoint;
            defender.LastAttackDisplayNameVi = atkVi;
            defender.LastHitTargetDisplayNameVi = partVi;
            defender.LastHitWorldPosition = exactContactPoint;

            // Update attacker stats, overdrive meter, and Coach-Robot Bond XP
            if (limbDamage != null)
            {
                limbDamage.RecordOffensiveStats(dmgResult.EffectiveDamage, !wasBlocked && !isSmothered, dmgResult.CausedArmorDetach);
                limbDamage.AddOverdriveCharge(wasBlocked ? (causedGuardCrush ? 18f : 4f) : (_currentSpec.IsHeavy ? 14f : 9f));
                if (wasCounterBreaker || isFlashChinBomb)
                {
                    limbDamage.AwardBondXp(18);
                }
                else if (causedGuardCrush)
                {
                    limbDamage.AwardBondXp(16);
                }
                else if (!wasBlocked && !isSmothered && (_currentStrike.FromVoiceCommand || isCounter))
                {
                    limbDamage.AwardBondXp(_currentStrike.FromVoiceCommand ? 14 : 8);
                }
            }

            // Apply crisp Hit-Stop freeze (25ms smothered, 45ms-85ms solid/flash!) to both fighters!
            float hitStop = isSmothered ? 0.025f : (wasBlocked ? 0.032f : _currentSpec.HitStopSeconds);
            if (!isSmothered && (dmgResult.CausedArmorDetach || isCounter)) hitStop = Mathf.Max(hitStop, 0.075f);
            if (isFlashChinBomb) hitStop = Mathf.Max(hitStop, 0.080f);
            if (wasCounterBreaker) hitStop = Mathf.Max(hitStop, 0.085f);
            if (causedGuardCrush) hitStop = Mathf.Max(hitStop, 0.080f);
            ApplyHitStop(hitStop);
            defender.ApplyHitStop(hitStop);

            // Wave 13 Pillar 1 & 2: Attacker tangential wrap deflection (smothered) OR Newton's 3rd Law impact recoil!
            float sideSign = _currentSpec.AttackingArm == BodyPartId.LeftArm ? 1f : -1f;
            bool isRightArm = _currentSpec.AttackingArm == BodyPartId.RightArm;
            if (isSmothered)
            {
                boxingAnimator?.TriggerPunchDeflection(isRightArm, sideSign, 0.95f);
            }
            else
            {
                float heavy01 = _currentSpec.Type == AttackType.OverdriveHaymaker ? 1.0f : (_currentSpec.IsHeavy ? 0.78f : 0.45f);
                if (_currentSpec.AttackingArm == BodyPartId.LeftArm || _currentSpec.AttackingArm == BodyPartId.RightArm)
                {
                    boxingAnimator?.TriggerAttackerImpactRecoil(isRightArm, heavy01);
                }
                ApplyKnockbackVelocity(flatNormal * Mathf.Lerp(0.45f, 0.85f, heavy01));
            }

            // Defender directional hit-flinch + Wave 19 high-frequency limb shudder & weighty 0.24-0.52m power-hit pushback!
            float flinchIntensity = isSmothered ? 0.18f
                : (isFlashChinBomb ? 1.0f
                : (wasBlocked ? (causedGuardCrush ? 0.95f : 0.36f)
                : (_currentSpec.IsHeavy || wasCounterBreaker ? 1.0f : 0.72f)));
            float knockbackDist = isSmothered ? 0.08f
                : (_currentSpec.Type == AttackType.FrontPushKick ? (wasBlocked ? 0.28f : 0.68f)
                : (_currentSpec.Type == AttackType.OverdriveHaymaker ? (wasBlocked ? 0.32f : 0.52f)
                : (_currentSpec.Type == AttackType.BodyRip ? (wasBlocked ? 0.18f : 0.50f)
                : (wasBlocked ? (causedGuardCrush ? 0.42f : 0.16f)
                : (_currentSpec.IsHeavy || wasCounterBreaker || isFlashChinBomb ? 0.48f
                : (_currentSpec.Type == AttackType.RightCross ? 0.38f : 0.26f))))));

            if (wasCounterBreaker)
            {
                _counterBreakerCount++;
                defender.ApplyCounterBreakerStagger(0.78f, targetPart, sideSign);
            }
            else if (causedGuardCrush)
            {
                _guardCrushCount++;
                defender.ApplyGuardCrushStagger(1.10f, targetPart, sideSign);
            }
            else
            {
                defender.boxingAnimator?.TriggerHitReaction(targetPart, flinchIntensity, sideSign, -flatNormal);
            }
            defender.ApplyKnockback(-flatNormal * knockbackDist);

            // VFX sparks spawn at the EXACT swept contact point, Audio, Camera Shake, Flash Chin Jaw Shockwave!
            ServiceHub.CombatVfx?.SpawnHitSparks(hitInfo);
            ServiceHub.CombatAudio?.PlayImpact(hitInfo);
            if (isFlashChinBomb)
            {
                (ServiceHub.CombatAudio as ProceduralCombatAudio)?.PlayJawShockwave(exactContactPoint, 1.0f);
                (ServiceHub.CameraDirector as SteelbondCameraDirector)?.TriggerFlashKnockdownCameraPunch(exactContactPoint);
            }

            float shakeAmp = isSmothered ? 0.04f : (wasBlocked ? 0.08f : (_currentSpec.IsHeavy ? 0.28f : 0.14f));
            if (wasCounterBreaker || causedGuardCrush || isFlashChinBomb) shakeAmp = Mathf.Max(shakeAmp, 0.40f);
            if (dmgResult.CausedArmorDetach || triggersKnockdown || triggersInstantFlashKO) shakeAmp = 0.44f;
            ServiceHub.CameraDirector?.TriggerCameraShake(shakeAmp, wasBlocked && !causedGuardCrush ? 0.10f : 0.24f);
            ServiceHub.CombatVfx?.TriggerImpactScreenFeedback(wasBlocked && !causedGuardCrush ? 0.2f : (isCritical ? 0.85f : 0.45f), defender.FighterIndex == 0);

            if (dmgResult.CausedArmorDetach)
            {
                ServiceHub.CombatVfx?.SpawnArmorDebrisBurst(exactContactPoint, impactImpulse, targetPart);
                ServiceHub.CombatAudio?.PlayArmorDetach(exactContactPoint, targetPart);
            }

            if (!wasBlocked && dmgResult.NewIntegrity < 55f && defender.Rig != null)
            {
                ServiceHub.CombatVfx?.SpawnHydraulicLeak(defender.Rig.GetPrimaryVfxAnchor(targetPart), targetPart, 1f - (dmgResult.NewIntegrity / 100f));
            }

            if (!wasBlocked && !isSmothered && dmgResult.NewIntegrity < 50f)
            {
                Vector3 oilPos = new Vector3(exactContactPoint.x, 0.005f, exactContactPoint.z);
                float oilScale = Mathf.Lerp(0.75f, 1.25f, 1f - Mathf.Clamp01(dmgResult.NewIntegrity / 50f));
                OnFloorBattleMarkRequested?.Invoke(oilPos, -flatNormal, true, oilScale);
            }

            // Wave 20 Stage 2: Stamp RDR2/GTA VI Local Object-Space Impact Crater & fire Image-1 Explosive Armor/Visor Shatter!
            RobotPartImpactDriver defDriver = defender.ImpactDriver;
            if (!isSmothered && defDriver != null)
            {
                float craterSev = Mathf.Clamp01((dmgResult.EffectiveDamage / 22f) + (wasBlocked ? 0.08f : 0.28f));
                defDriver.StampLocalImpactCrater(targetPart, exactContactPoint, craterSev);
            }

            bool shatterByIntegrity = !wasBlocked && !isSmothered && dmgResult.NewIntegrity < 62f && dmgResult.EffectiveDamage >= 13f;
            bool shatterByDetach = dmgResult.CausedArmorDetach;
            bool shatterByVisor = !wasBlocked && !isSmothered && targetPart == BodyPartId.Head &&
                                  (dmgResult.NewIntegrity < 65f || isFlashChinBomb || triggersKnockdown || triggersInstantFlashKO);
            bool shatterByGuardCrush = causedGuardCrush;
            if (shatterByIntegrity || shatterByDetach || shatterByVisor || shatterByGuardCrush)
            {
                Color armorCol = defDriver != null ? defDriver.GetPrimaryArmorColor() : new Color(0.14f, 0.25f, 0.18f, 1f);
                float shatterIntensity = Mathf.Clamp01(
                    (isFlashChinBomb || triggersKnockdown || triggersInstantFlashKO || shatterByDetach) ? 1.0f
                    : (shatterByGuardCrush ? 0.90f : Mathf.Lerp(0.65f, 1.0f, dmgResult.EffectiveDamage / 26f)));
                OnArmorShatterRequested?.Invoke(exactContactPoint, -flatNormal, armorCol, shatterByVisor, shatterIntensity);
            }

            if (wasCounterBreaker)
            {
                CombatEvents.RaiseCounterBreakerLanded(fighterIndex, defender.FighterIndex, exactContactPoint);
            }
            if (causedGuardCrush)
            {
                CombatEvents.RaiseGuardCrushed(defender.FighterIndex, exactContactPoint);
            }

            CombatEvents.RaiseHitLanded(hitInfo);

            if (triggersInstantFlashKO)
            {
                defender.limbDamage?.ForceInstantFlashKO(BodyPartId.Head);
            }
            else if (triggersKnockdown)
            {
                BodyPartId kdCause = defender.limbDamage.Vitals.Legs.CurrentIntegrity <= 0.01f ? BodyPartId.Legs : targetPart;
                defender.TriggerKnockdownOnSelf(kdCause, hitInfo);
            }
        }

        private void HandleAttackWhiff()
        {
            _whiffCount++;

            // Overextension recovery penalty on physical whiff!
            _recoilOverextensionMultiplier = _currentSpec.IsHeavy ? 1.42f : 1.18f;

            // Wave 18 Slip-Counter: slipping past a whiffed strike grants 1.35x Counter Damage Buff for 1.1s!
            FighterController opp = ResolveOpponent();
            if (opp != null && opp.IsSlipping)
            {
                opp._counterBuffTimer = Mathf.Max(opp._counterBuffTimer, 1.1f);
            }

            // OilSlick hazard: whiffing a heavy punch risks a visible slip & balance stumble!
            if (currentHazard == ArenaHazardMode.OilSlick && _currentSpec.IsHeavy)
            {
                float legsIntegrity = limbDamage != null ? limbDamage.Vitals.Legs.CurrentIntegrity : 100f;
                float slipChance = legsIntegrity < 50f ? 0.62f : 0.34f;
                if (UnityEngine.Random.value < slipChance)
                {
                    _stumbleLockTimer = 0.52f;
                    limbDamage?.ApplyDamage(BodyPartId.Legs, 1.5f, 0f, 16f, Vector3.zero, isBlocked: true);
                    boxingAnimator?.TriggerStumble(0.85f, UnityEngine.Random.value > 0.5f ? 1f : -1f);
                }
            }
        }

        private BodyPartId ResolveTargetBodyPart(FighterController defender)
        {
            if (_currentStrike.UseExplicitTarget)
            {
                return _currentStrike.PreferredTarget;
            }

            if (_currentSpec.Type == AttackType.OverdriveHaymaker && defender.limbDamage != null)
            {
                // Overdrive seeks whichever critical zone (Head or TorsoCore) is more exposed!
                float headInt = defender.limbDamage.Vitals.Head.CurrentIntegrity;
                float torsoInt = defender.limbDamage.Vitals.TorsoCore.CurrentIntegrity;
                return torsoInt + 10f < headInt ? BodyPartId.TorsoCore : BodyPartId.Head;
            }

            if (_currentSpec.AlternateChance > 0f && UnityEngine.Random.value < _currentSpec.AlternateChance)
            {
                return _currentSpec.AlternateTarget;
            }

            return _currentSpec.DefaultTarget;
        }

        private void ApplyForwardLunge(float stepDistance)
        {
            if (stepDistance <= 0f) return;
            Vector3 next = transform.position + _lungeDirection * stepDistance;
            next.y = 0f;

            FighterController opp = ResolveOpponent();
            if (opp != null && !opp.IsKnockedDown)
            {
                Vector3 toSelf = next - opp.transform.position;
                toSelf.y = 0f;
                float minSep = separationRadius * 1.86f;
                if (toSelf.magnitude < minSep)
                {
                    next = opp.transform.position + toSelf.normalized * minSep;
                    next.y = 0f;
                }
            }

            next.x = Mathf.Clamp(next.x, -ringHalfExtent, ringHalfExtent);
            next.z = Mathf.Clamp(next.z, -ringHalfExtent, ringHalfExtent);
            transform.position = next;
        }

        private void ApplyKnockback(Vector3 displacement)
        {
            displacement.y = 0f;
            // Convert target slide distance into smooth physics velocity (damped at ~9.5/s -> genuine heavy titanium skid!)
            ApplyKnockbackVelocity(displacement * 9.5f);
        }

        public void ApplyKnockbackVelocity(Vector3 velocityImpulse)
        {
            velocityImpulse.y = 0f;
            _knockbackVelocity += velocityImpulse;
            if (_knockbackVelocity.magnitude > 8.5f)
            {
                _knockbackVelocity = _knockbackVelocity.normalized * 8.5f;
            }
        }

        public static string GetAttackDisplayNameVi(AttackType type)
        {
            switch (type)
            {
                case AttackType.LeftJab: return "ĐẤM THẲNG TRÁI";
                case AttackType.RightCross: return "ĐẤM THẲNG PHẢI";
                case AttackType.LeftHook: return "MÓC TRÁI";
                case AttackType.RightHook: return "MÓC PHẢI";
                case AttackType.Uppercut: return "MÓC NGƯỢC";
                case AttackType.BodyRip: return "ĐÁNH SƯỜN";
                case AttackType.OverdriveHaymaker: return "ĐÒN HỦY DIỆT OVERDRIVE";
                case AttackType.LowLegKick: return "ĐÁ THẤP";
                case AttackType.FrontPushKick: return "ĐẠP TRƯỚC";
                case AttackType.RoundhouseKick: return "ĐÁ VÒNG CẦU";
                case AttackType.KneeStrike: return "LÊN GỐI";
                default: return "ĐÒN QUYẾT ĐỊNH";
            }
        }

        public static string GetBodyPartDisplayNameVi(BodyPartId part)
        {
            switch (part)
            {
                case BodyPartId.Head: return "ĐẦU & CẢM BIẾN";
                case BodyPartId.TorsoCore: return "LÕI NGỰC";
                case BodyPartId.LeftArm: return "TAY TRÁI";
                case BodyPartId.RightArm: return "TAY PHẢI";
                case BodyPartId.Legs: return "CHÂN & TRỤ";
                default: return "THÂN GIÁP";
            }
        }

        private static bool IsPowerHeadStrike(AttackType type)
        {
            return type == AttackType.RightCross ||
                   type == AttackType.LeftHook ||
                   type == AttackType.RightHook ||
                   type == AttackType.Uppercut ||
                   type == AttackType.OverdriveHaymaker ||
                   type == AttackType.RoundhouseKick;
        }

        private void ApplyHitStop(float seconds)
        {
            if (seconds <= 0f) return;
            _hitStopTimer = Mathf.Max(_hitStopTimer, seconds);
            boxingAnimator?.SetHitStopFrozen(true);
        }

        /// <summary>
        /// Wave 18 Mutual Steel Fist Clash: cancels both incoming punches cleanly (zero phantom damage),
        /// triggers 70ms Mutual Hit-Stop, blasts both fighters backward 0.45m scraping boots with sparks,
        /// fires strong arm shock-rebound on both arms, and raises OnFistClash(contactPos).
        /// </summary>
        public static void TriggerMutualFistClash(FighterController a, FighterController b, Vector3 contactPos)
        {
            if (a == null || b == null || a == b) return;
            if ((Time.time - LastFistClashTime) < FistClashGlobalCooldownSeconds) return;

            LastFistClashTime = Time.time;

            bool aRight = a._currentSpec.AttackingArm == BodyPartId.RightArm;
            bool bRight = b._currentSpec.AttackingArm == BodyPartId.RightArm;

            a._hitResolvedThisSwing = true;
            b._hitResolvedThisSwing = true;
            a.CancelCurrentAttack();
            b.CancelCurrentAttack();

            a.FistClashCount++;
            b.FistClashCount++;

            // 70ms Mutual Hit-Stop
            a.ApplyHitStop(0.070f);
            b.ApplyHitStop(0.070f);

            // Strong dual-arm shock rebound on both fighters
            a.boxingAnimator?.TriggerClashShockRebound(aRight, 1.0f);
            b.boxingAnimator?.TriggerClashShockRebound(bRight, 1.0f);

            // Blast BOTH fighters backward ~0.45m (v0 = 0.45m * 9.5 drag = 4.275 m/s -> triggers boot-scrape sparks!)
            Vector3 aToB = b.transform.position - a.transform.position;
            aToB.y = 0f;
            Vector3 dirAtoB = aToB.sqrMagnitude > 1e-4f ? aToB.normalized : a.transform.forward;
            float blastSpeed = 0.45f * 9.5f;
            a.ApplyKnockbackVelocity(-dirAtoB * blastSpeed);
            b.ApplyKnockbackVelocity(dirAtoB * blastSpeed);

            ServiceHub.CameraDirector?.TriggerCameraShake(0.36f, 0.24f);
            ServiceHub.CombatVfx?.TriggerImpactScreenFeedback(0.55f, a.FighterIndex == 0 || b.FighterIndex == 0);
            OnFistClash?.Invoke(contactPos);
        }

        private void TriggerTacticalParrySlowMo(float durationSeconds, float scale)
        {
            if (_isReplayPaused || KnockdownReplayRecorder.IsPlaying) return;
            if (Time.timeScale < 0.85f && !_ownsParrySlowMo) return;
            _parrySlowMoTimer = Mathf.Max(_parrySlowMoTimer, durationSeconds);
            _ownsParrySlowMo = true;
            Time.timeScale = Mathf.Clamp(scale, 0.25f, 1f);
        }

        private void RestoreParrySlowMoIfOwned()
        {
            if (!_ownsParrySlowMo) return;
            _ownsParrySlowMo = false;
            _parrySlowMoTimer = 0f;
            if (!_isReplayPaused && !KnockdownReplayRecorder.IsPlaying)
            {
                Time.timeScale = 1f;
            }
        }

        private void TryTriggerSlip(GuardState slipDirection)
        {
            if (_slipCooldown > 0f || _isAttacking || IsKnockedDown) return;

            float legMult = limbDamage != null ? limbDamage.GetLegMobilityMultiplier() : 1f;
            _activeGuard = slipDirection;
            _slipTimer = 0.36f;
            _slipCooldown = 0.65f / Mathf.Max(0.55f, legMult);
            limbDamage?.ConsumeStamina(8f);
            limbDamage?.SetGuardState(_activeGuard);
            boxingAnimator?.SetGuardState(_activeGuard);
            ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 1.1f, 0.55f);
        }

        private void TriggerKnockdownOnSelf(BodyPartId causePart, AttackHitInfo triggerHit)
        {
            if (IsKnockedDown) return;

            CancelCurrentAttack();
            _attackQueue.Clear();
            _tacticalQueue.Clear();
            _activeGuard = GuardState.None;
            ClearVoiceTickerState(emitEmpty: true);

            limbDamage?.RegisterKnockdown();

            KnockdownRecoveryStyle style = KnockdownRecoveryController.DetermineRecoveryStyle(limbDamage != null ? limbDamage.Vitals : null);

            // Wave 19: Configure 5-Archetype Euphoria directional KO/knockdown fall physics!
            Vector3 knockDirWorld = triggerHit.ImpactImpulse.sqrMagnitude > 1e-4f
                ? new Vector3(triggerHit.ImpactImpulse.x, 0f, triggerHit.ImpactImpulse.z)
                : -transform.forward;
            if (knockDirWorld.sqrMagnitude < 1e-4f) knockDirWorld = -transform.forward;
            knockDirWorld.Normalize();
            bool hitLeftSide = Vector3.Dot(transform.right, triggerHit.HitPoint - transform.position) < 0f;
            float fallSideSign = hitLeftSide ? -1f : 1f;
            boxingAnimator?.SetKnockdownFallArchetype(causePart, knockDirWorld, triggerHit.Attack, hitLeftSide, triggerHit.CausedGuardCrush);
            boxingAnimator?.TriggerKnockdown(style, fallSideSign);

            // Wave 20: Engage EA UFC 12-Bone 1,450kg Active Ragdoll with exact struck-bone impulse & hydraulic collapse mode!
            HydraulicCollapseMode collapseMode = SelectHydraulicCollapseMode(causePart, triggerHit.Attack, triggerHit.CausedGuardCrush);
            float impulseMag = triggerHit.Attack == AttackType.OverdriveHaymaker ? 1850f
                : (triggerHit.WasCritical || triggerHit.Attack == AttackType.Uppercut ? 1450f : 1080f);
            activeRagdoll?.ActivateUfcRagdoll(causePart, triggerHit.HitPoint, knockDirWorld, impulseMag, collapseMode);

            // Wave 18: Persistent floor scorch + oil splatter under downed 1.5-ton chassis
            Vector3 floorPos = new Vector3(transform.position.x, 0.005f, transform.position.z);
            OnFloorBattleMarkRequested?.Invoke(floorPos, -transform.forward, false, 1.35f);
            OnFloorBattleMarkRequested?.Invoke(floorPos + transform.right * 0.22f, transform.forward, true, 1.0f);

            OnKnockdownTriggered?.Invoke(this, causePart, triggerHit);

            // Delegate to KnockdownRecoveryController if present; otherwise raise Core event directly as standalone fallback
            if (KnockdownRecoveryController.Instance != null)
            {
                KnockdownRecoveryController.Instance.BeginKnockdownSequence(this, causePart, triggerHit);
            }
            else
            {
                CombatEvents.RaiseKnockdownStarted(fighterIndex, causePart, style);
            }
        }

        public void CompleteKnockdownWakeup()
        {
            activeRagdoll?.DeactivateAndReset();
            limbDamage?.MarkRecoveredFromKnockdown();
            boxingAnimator?.CompleteKnockdownRecovery();
            _wakeupInvulnTimer = 1.0f;
            _activeGuard = GuardState.None;
            limbDamage?.SetGuardState(GuardState.None);
            boxingAnimator?.SetGuardState(GuardState.None);
        }

        // ------------------------------------------------------------------
        // Voice Command Macro Execution
        // ------------------------------------------------------------------

        private void ExecuteVoiceCommandNow(VoiceCommandSlot command)
        {
            if (command == null || IsKnockedDown || currentPhase != GameMatchPhase.Fighting) return;

            string key = ((command.CommandId ?? string.Empty) + " " + (command.DisplayLabel ?? string.Empty)).ToUpperInvariant();
            float proficiency01 = Mathf.Clamp01(command.Confidence);
            int bond = limbDamage != null ? limbDamage.BondLevel : 1;

            // Proficiency + Bond speed & damage mastery curves (Master Plan: capped cleanly for balance!)
            float voiceDmgBonus = 1.0f + (proficiency01 >= 0.80f ? 0.08f : 0.0f) + Mathf.Min(0.06f, bond * 0.0012f);
            float voiceSpeedBonus = proficiency01 >= 0.80f ? 1.15f : (proficiency01 < 0.30f ? 0.90f : 1.04f);

            _attackQueue.Clear();

            if (command.IsDefensive || key.Contains("IRON") || key.Contains("GUARD") || key.Contains("BLOCK") || key.Contains("PHONG"))
            {
                CancelCurrentAttack();
                _forcedGuardTimer = 2.2f;
                _counterBuffTimer = 2.6f;
                SetGuard(command.MappedGuard != GuardState.None ? command.MappedGuard : GuardState.HighGuard);
                limbDamage?.CoolCore(18f);
            }
            else if (command.IsOverdrive || key.Contains("OVERDRIVE") || key.Contains("FINISH") || key.Contains("MAX") || key.Contains("HET"))
            {
                limbDamage?.AddOverdriveCharge(40f);
                QueueAttackInternal(AttackType.OverdriveHaymaker, BodyPartId.Head, false, true, voiceDmgBonus * 1.14f, voiceSpeedBonus);
            }
            else if (key.Contains("JAB") || key.Contains("CROSS") || key.Contains("COMBO") || key.Contains("ONE") || key.Contains("MOT"))
            {
                QueueAttackInternal(AttackType.LeftJab, BodyPartId.Head, true, true, voiceDmgBonus, voiceSpeedBonus * 1.08f);
                QueueAttackInternal(AttackType.RightCross, BodyPartId.Head, true, true, voiceDmgBonus * 1.06f, voiceSpeedBonus * 1.08f);
                if (proficiency01 >= 0.65f || bond >= 5)
                {
                    QueueAttackInternal(AttackType.LeftHook, BodyPartId.Head, false, true, voiceDmgBonus * 1.10f, voiceSpeedBonus);
                }
            }
            else if (key.Contains("UPPER") || key.Contains("MOC"))
            {
                QueueAttackInternal(AttackType.Uppercut, BodyPartId.Head, true, true, voiceDmgBonus * 1.16f, voiceSpeedBonus);
            }
            else if (key.Contains("BODY") || key.Contains("RIP") || key.Contains("EP"))
            {
                QueueAttackInternal(AttackType.BodyRip, BodyPartId.TorsoCore, true, true, voiceDmgBonus * 1.08f, voiceSpeedBonus);
                QueueAttackInternal(AttackType.RightHook, BodyPartId.Head, false, true, voiceDmgBonus * 1.08f, voiceSpeedBonus);
            }
            else
            {
                QueueAttackInternal(command.MappedAttack, BodyPartId.Head, false, true, voiceDmgBonus, voiceSpeedBonus);
            }

            ServiceHub.CombatAudio?.PlayVoiceAck(command.CommandId ?? command.DisplayLabel ?? "VOICE");
            CombatEvents.RaiseVoiceCommandExecuted(fighterIndex, command);
        }

        // ------------------------------------------------------------------
        // Event Subscriptions & Helpers
        // ------------------------------------------------------------------

        private void ProcessTacticalActionQueue()
        {
            if (_tacticalQueue.Count == 0 || !isEnabled || IsKnockedDown || IsStaggerLocked || currentPhase != GameMatchPhase.Fighting)
            {
                return;
            }

            // Wait while a footwork step, slip, or attack is actively executing
            if (_voiceMoveTimer > 0f || _slipTimer > 0f || _isAttacking || _attackQueue.Count > 0)
            {
                return;
            }

            QueuedTacticalAction next = _tacticalQueue.Dequeue();

            if (VoiceActionBinding.TryGetAttackType(next.Kind, out AttackType attack))
            {
                if (attack == AttackType.OverdriveHaymaker)
                {
                    limbDamage?.AddOverdriveCharge(35f);
                }
                QueueAttackInternal(attack, BodyPartId.Head, false, true, next.DamageBonusMultiplier, next.SpeedBonusMultiplier, next.VoiceTokenId);

                // Chain consecutive attacks directly into _attackQueue for smooth combo-canceling!
                while (_tacticalQueue.Count > 0 && VoiceActionBinding.TryGetAttackType(_tacticalQueue.Peek().Kind, out AttackType chainedAtk))
                {
                    QueuedTacticalAction chained = _tacticalQueue.Dequeue();
                    QueueAttackInternal(chainedAtk, BodyPartId.Head, false, true, chained.DamageBonusMultiplier, chained.SpeedBonusMultiplier, chained.VoiceTokenId);
                }
                return;
            }

            if (next.VoiceTokenId > 0)
            {
                MarkVoiceTokenExecuting(next.VoiceTokenId);
            }

            if (VoiceActionBinding.TryGetGuardState(next.Kind, out GuardState guard))
            {
                if (guard == GuardState.SlipLeft || guard == GuardState.SlipRight)
                {
                    _slipCooldown = 0f;
                    TryTriggerSlip(guard);
                }
                else
                {
                    CancelCurrentAttack();
                    _forcedGuardTimer = _tacticalQueue.Count > 0 ? 0.55f : 1.75f;
                    _counterBuffTimer = 2.4f;
                    SetGuard(guard);
                    limbDamage?.CoolCore(guard == GuardState.HighGuard ? 14f : 10f);
                }
                return;
            }

            // Tactical Footwork Movement Steps
            switch (next.Kind)
            {
                case VoiceActionKind.StepForward:
                    _voiceMoveOverride = new Vector2(0f, 1f);
                    _voiceMoveTimer = 0.42f;
                    ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 0.9f, 0.50f);
                    break;
                case VoiceActionKind.StepBack:
                    _voiceMoveOverride = new Vector2(0f, -1f);
                    _voiceMoveTimer = 0.42f;
                    ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 0.9f, 0.50f);
                    break;
                case VoiceActionKind.CircleLeft:
                    _voiceMoveOverride = new Vector2(-1f, 0.15f);
                    _voiceMoveTimer = 0.48f;
                    ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 0.9f, 0.50f);
                    break;
                case VoiceActionKind.CircleRight:
                    _voiceMoveOverride = new Vector2(1f, 0.15f);
                    _voiceMoveTimer = 0.48f;
                    ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 0.9f, 0.50f);
                    break;
            }
        }

        private void HandleArenaHazardChanged(ArenaHazardMode hazard)
        {
            currentHazard = hazard;
            limbDamage?.SetArenaHazardMode(hazard);
        }

        private void HandleVoiceCommandRecognized(VoiceCommandSlot slot, string rawTranscript)
        {
            if (isPlayerControlled && isEnabled && currentPhase == GameMatchPhase.Fighting && !IsKnockedDown)
            {
                TriggerVoiceTacticalCommand(slot);
            }
        }

        private void HandleVoiceActionRecognized(VoiceActionBinding binding, float confidence01, string engineSource)
        {
            if (binding == null || !isPlayerControlled || !gameObject.activeInHierarchy || IsKnockedDown || _isReplayPaused)
            {
                return;
            }

            if ((currentPhase == GameMatchPhase.Fighting && isEnabled) || currentPhase == GameMatchPhase.HangarInspect)
            {
                ExecuteVoiceActionBinding(binding, confidence01, engineSource);
            }
        }

        private void HandleShowcaseActionRequested(VoiceActionBinding binding)
        {
            if (binding == null || !isPlayerControlled || !gameObject.activeInHierarchy)
            {
                return;
            }

            PlayShowcaseAction(binding);
        }

        // ------------------------------------------------------------------
        // Wave 11 Live 8-Step Noisy-Boy Voice Queue Ticker Tracking
        // ------------------------------------------------------------------

        private void SubscribeShowcaseAnimatorEvents()
        {
            if (boxingAnimator == null) return;
            boxingAnimator.OnShowcaseStepStarted -= HandleAnimatorShowcaseStepStarted;
            boxingAnimator.OnShowcaseStepCompleted -= HandleAnimatorShowcaseStepCompleted;
            boxingAnimator.OnShowcaseSequenceFinished -= HandleAnimatorShowcaseSequenceFinished;

            boxingAnimator.OnShowcaseStepStarted += HandleAnimatorShowcaseStepStarted;
            boxingAnimator.OnShowcaseStepCompleted += HandleAnimatorShowcaseStepCompleted;
            boxingAnimator.OnShowcaseSequenceFinished += HandleAnimatorShowcaseSequenceFinished;
        }

        private void UnsubscribeShowcaseAnimatorEvents()
        {
            if (boxingAnimator == null) return;
            boxingAnimator.OnShowcaseStepStarted -= HandleAnimatorShowcaseStepStarted;
            boxingAnimator.OnShowcaseStepCompleted -= HandleAnimatorShowcaseStepCompleted;
            boxingAnimator.OnShowcaseSequenceFinished -= HandleAnimatorShowcaseSequenceFinished;
        }

        private void HandleAnimatorShowcaseStepStarted(int stepIndex, VoiceActionKind kind)
        {
            if (currentPhase == GameMatchPhase.Fighting) return;
            if (stepIndex >= 0 && stepIndex < _hangarShowcaseTokenIds.Count)
            {
                MarkVoiceTokenExecuting(_hangarShowcaseTokenIds[stepIndex]);
            }
        }

        private void HandleAnimatorShowcaseStepCompleted(int stepIndex, VoiceActionKind kind)
        {
            if (currentPhase == GameMatchPhase.Fighting) return;
            if (stepIndex >= 0 && stepIndex < _hangarShowcaseTokenIds.Count)
            {
                int tokenId = _hangarShowcaseTokenIds[stepIndex];
                CompleteVoiceToken(tokenId);
                if (_activeVoiceTokenId == tokenId) _activeVoiceTokenId = 0;
                EmitVoiceQueueTickerUpdate();
            }
        }

        private void HandleAnimatorShowcaseSequenceFinished()
        {
            if (currentPhase == GameMatchPhase.Fighting) return;
            if (_activeVoiceTokenId > 0)
            {
                CompleteVoiceToken(_activeVoiceTokenId);
                _activeVoiceTokenId = 0;
            }
            if (_voiceTickerEntries.Count > 0)
            {
                _voiceTickerAutoClearTimer = 2.2f;
                EmitVoiceQueueTickerUpdate();
            }
        }

        private int RegisterVoiceTickerStep(VoiceActionKind kind, string explicitLabelVn, int maxSteps)
        {
            // Keep at most maxSteps entries in the visible Noisy-Boy Ticker window
            while (_voiceTickerEntries.Count >= maxSteps)
            {
                int removeIdx = -1;
                for (int i = 0; i < _voiceTickerEntries.Count; i++)
                {
                    if (_voiceTickerEntries[i].Status == 2)
                    {
                        removeIdx = i;
                        break;
                    }
                }
                if (removeIdx < 0) removeIdx = 0;
                _voiceTickerEntries.RemoveAt(removeIdx);
            }

            int tokenId = _nextVoiceTokenId++;
            _voiceTickerEntries.Add(new VoiceTickerEntry
            {
                TokenId = tokenId,
                LabelVn = !string.IsNullOrEmpty(explicitLabelVn) ? explicitLabelVn.ToUpperInvariant() : GetVietnameseStepLabel(kind),
                Kind = kind,
                Status = 0
            });
            return tokenId;
        }

        private void MarkVoiceTokenExecuting(int tokenId)
        {
            if (tokenId <= 0) return;

            if (_activeVoiceTokenId > 0 && _activeVoiceTokenId != tokenId)
            {
                CompleteVoiceToken(_activeVoiceTokenId);
            }

            _activeVoiceTokenId = tokenId;
            _voiceTickerAutoClearTimer = 0f;
            for (int i = 0; i < _voiceTickerEntries.Count; i++)
            {
                if (_voiceTickerEntries[i].TokenId == tokenId)
                {
                    VoiceTickerEntry entry = _voiceTickerEntries[i];
                    if (entry.Status != 1)
                    {
                        entry.Status = 1;
                        _voiceTickerEntries[i] = entry;
                    }
                    break;
                }
            }
            EmitVoiceQueueTickerUpdate();
        }

        private void CompleteVoiceToken(int tokenId)
        {
            if (tokenId <= 0) return;

            for (int i = 0; i < _voiceTickerEntries.Count; i++)
            {
                if (_voiceTickerEntries[i].TokenId == tokenId)
                {
                    VoiceTickerEntry entry = _voiceTickerEntries[i];
                    if (entry.Status != 2)
                    {
                        entry.Status = 2;
                        _voiceTickerEntries[i] = entry;
                        _voiceChainStepsCompletedCount++;
                    }
                    break;
                }
            }
        }

        private void CompleteActiveNonAttackVoiceToken()
        {
            if (_isAttacking || _activeVoiceTokenId <= 0) return;
            if (_voiceMoveTimer > 0f || _slipTimer > 0f || _forcedGuardTimer > 0f) return;

            CompleteVoiceToken(_activeVoiceTokenId);
            _activeVoiceTokenId = 0;
            if (_attackQueue.Count == 0 && _tacticalQueue.Count == 0)
            {
                _voiceTickerAutoClearTimer = 2.2f;
            }
            EmitVoiceQueueTickerUpdate();
        }

        private bool HasIncompleteVoiceTickerSteps()
        {
            for (int i = 0; i < _voiceTickerEntries.Count; i++)
            {
                if (_voiceTickerEntries[i].Status != 2) return true;
            }
            return false;
        }

        private void ClearVoiceTickerState(bool emitEmpty)
        {
            bool hadEntries = _voiceTickerHasActiveDisplay || _voiceTickerEntries.Count > 0;
            _voiceTickerEntries.Clear();
            _hangarShowcaseTokenIds.Clear();
            _activeVoiceTokenId = 0;
            _voiceTickerAutoClearTimer = 0f;
            _voiceTickerHasActiveDisplay = false;
            if (emitEmpty && hadEntries && isPlayerControlled)
            {
                CombatEvents.RaiseVoiceQueueTickerUpdated(new VoiceQueueTickerSnapshot
                {
                    Steps = Array.Empty<VoiceQueueStepSnapshot>(),
                    CompletedCount = 0,
                    TotalCount = 0,
                    EngineSummary = string.Empty
                });
            }
        }

        private void EmitVoiceQueueTickerUpdate()
        {
            if (!isPlayerControlled) return;
            VoiceQueueTickerSnapshot snapshot = GetActiveVoiceQueueSnapshot();
            _voiceTickerHasActiveDisplay = snapshot.TotalCount > 0;
            CombatEvents.RaiseVoiceQueueTickerUpdated(snapshot);
        }

        private static string GetVietnameseStepLabel(VoiceActionKind kind)
        {
            switch (kind)
            {
                case VoiceActionKind.LeftJab: return "ĐẤM TRÁI";
                case VoiceActionKind.RightCross: return "ĐẤM PHẢI";
                case VoiceActionKind.LeftHook: return "MÓC TRÁI";
                case VoiceActionKind.RightHook: return "MÓC PHẢI";
                case VoiceActionKind.Uppercut: return "MÓC NGƯỢC";
                case VoiceActionKind.BodyRip: return "ĐÁNH SƯỜN";
                case VoiceActionKind.OverdriveHaymaker: return "ĐÒN QUYẾT ĐỊNH";
                case VoiceActionKind.LowLegKick: return "ĐÁ THẤP";
                case VoiceActionKind.FrontPushKick: return "ĐẠP TRƯỚC";
                case VoiceActionKind.RoundhouseKick: return "ĐÁ VÒNG CẦU";
                case VoiceActionKind.KneeStrike: return "LÊN GỐI";
                case VoiceActionKind.HighGuard: return "THỦ CAO";
                case VoiceActionKind.LowGuard: return "THỦ THẤP";
                case VoiceActionKind.SlipLeft: return "NÉ TRÁI";
                case VoiceActionKind.SlipRight: return "NÉ PHẢI";
                case VoiceActionKind.StepForward: return "TIẾN LÊN";
                case VoiceActionKind.StepBack: return "LÙI LẠI";
                case VoiceActionKind.CircleLeft: return "VÒNG TRÁI";
                case VoiceActionKind.CircleRight: return "VÒNG PHẢI";
                default: return kind.ToString().ToUpperInvariant();
            }
        }

        private void HandleGamePhaseChanged(GameMatchPhase previousPhase, GameMatchPhase newPhase)
        {
            SetMatchPhase(newPhase);
        }

        private void HandleReplayStarted(AttackHitInfo hit, float slowMoScale)
        {
            _isReplayPaused = true;
            activeRagdoll?.SetReplayPaused(true);
            boxingAnimator?.PauseProceduralOverrides(true);
        }

        private void HandleReplayEnded()
        {
            _isReplayPaused = false;
            activeRagdoll?.SetReplayPaused(false);
            boxingAnimator?.PauseProceduralOverrides(false);
        }

        private void HandleLimbStoppageMet(int stoppedFighterIndex, FightStoppageReason reason)
        {
            if (stoppedFighterIndex != fighterIndex) return;

            CancelCurrentAttack();
            _attackQueue.Clear();

            if (!IsKnockedDown)
            {
                BodyPartId stopPart = reason == FightStoppageReason.CoreOverheatKO ? BodyPartId.TorsoCore
                    : (reason == FightStoppageReason.LegFailureTenCount ? BodyPartId.Legs : BodyPartId.Head);
                AttackType stopAtk = reason == FightStoppageReason.CoreOverheatKO ? AttackType.BodyRip
                    : (reason == FightStoppageReason.LegFailureTenCount ? AttackType.LowLegKick : AttackType.RightCross);
                boxingAnimator?.SetKnockdownFallArchetype(stopPart, -transform.forward, stopAtk, hitLeftSide: false, causedGuardCrush: false);
                boxingAnimator?.TriggerKnockdown(KnockdownRecoveryStyle.RollAndStand, 1f);
                HydraulicCollapseMode stopMode = SelectHydraulicCollapseMode(stopPart, stopAtk, causedGuardCrush: false);
                Vector3 hitPt = rigRefs != null && rigRefs.GetJointForPart(stopPart) != null
                    ? rigRefs.GetJointForPart(stopPart).position
                    : transform.position + Vector3.up * 1.6f;
                activeRagdoll?.ActivateUfcRagdoll(stopPart, hitPt, -transform.forward, 1350f, stopMode);
            }

            OnStoppageTriggered?.Invoke(fighterIndex, reason);
        }

        private static HydraulicCollapseMode SelectHydraulicCollapseMode(BodyPartId causePart, AttackType attack, bool causedGuardCrush)
        {
            if (attack == AttackType.Uppercut || attack == AttackType.OverdriveHaymaker)
            {
                return HydraulicCollapseMode.HydraulicLockStiff;
            }
            if (causedGuardCrush || causePart == BodyPartId.Legs || causePart == BodyPartId.TorsoCore ||
                attack == AttackType.LowLegKick || attack == AttackType.BodyRip || attack == AttackType.FrontPushKick)
            {
                return HydraulicCollapseMode.PressureLeakStumble;
            }
            return HydraulicCollapseMode.LimpPowerCut;
        }

        private void CancelCurrentAttack()
        {
            _isAttacking = false;
            _attackPhase = AttackMotionPhase.None;
            _attackPhaseElapsed = 0f;
            boxingAnimator?.ClearAttackState();
        }

        private void ClearCombatTransientState()
        {
            CancelCurrentAttack();
            _attackQueue.Clear();
            _tacticalQueue.Clear();
            _voiceMoveOverride = Vector2.zero;
            _voiceMoveTimer = 0f;
            _pendingVoiceSlot = null;
            _voiceExecutionDelayTimer = 0f;
            _worldVelocity = Vector3.zero;
            _knockbackVelocity = Vector3.zero;
            _bootScrapeFxCooldown = 0f;
            _isVictoryStalkDriving = false;
            _victoryStalkDriverElapsed = 0f;
            _externalMoveInput = Vector2.zero;
            _activeGuard = GuardState.None;
            _highGuardRaisedTime = -10f;
            RestoreParrySlowMoIfOwned();
            _slipTimer = 0f;
            _slipCooldown = 0f;
            _forcedGuardTimer = 0f;
            _counterBuffTimer = 0f;
            _wakeupInvulnTimer = 0f;
            _hitStopTimer = 0f;
            _stumbleLockTimer = 0f;
            _guardCrushTimer = 0f;
            _counterStaggerTimer = 0f;
            _shadowWasControllingGuard = false;
            _lastShadowGuardState = GuardState.None;
            ClearVoiceTickerState(emitEmpty: true);
            _isReplayPaused = false;
        }

        private static VoiceActionKind MapAttackTypeToVoiceActionKind(AttackType attack)
        {
            switch (attack)
            {
                case AttackType.LeftJab: return VoiceActionKind.LeftJab;
                case AttackType.RightCross: return VoiceActionKind.RightCross;
                case AttackType.LeftHook: return VoiceActionKind.LeftHook;
                case AttackType.RightHook: return VoiceActionKind.RightHook;
                case AttackType.Uppercut: return VoiceActionKind.Uppercut;
                case AttackType.BodyRip: return VoiceActionKind.BodyRip;
                case AttackType.OverdriveHaymaker: return VoiceActionKind.OverdriveHaymaker;
                case AttackType.LowLegKick: return VoiceActionKind.LowLegKick;
                case AttackType.FrontPushKick: return VoiceActionKind.FrontPushKick;
                case AttackType.RoundhouseKick: return VoiceActionKind.RoundhouseKick;
                case AttackType.KneeStrike: return VoiceActionKind.KneeStrike;
                default: return VoiceActionKind.None;
            }
        }

        private FighterController ResolveOpponent()
        {
            if (_opponentController != null) return _opponentController;

            if (opponentTransform != null)
            {
                _opponentController = opponentTransform.GetComponentInParent<FighterController>();
                if (_opponentController != null) return _opponentController;
            }

            for (int i = 0; i < RegisteredFighters.Count; i++)
            {
                var candidate = RegisteredFighters[i];
                if (candidate != null && candidate != this)
                {
                    _opponentController = candidate;
                    opponentTransform = candidate.transform;
                    return _opponentController;
                }
            }
            return null;
        }

        private static AttackSpec GetAttackSpec(AttackType type)
        {
            switch (type)
            {
                case AttackType.LeftJab:
                    // Wave 5 Multi-Ton Heavyweight Jab: 115ms coil -> 135ms >=172 deg snap -> 55ms hold -> 210ms retract
                    return new AttackSpec
                    {
                        Type = AttackType.LeftJab,
                        AttackingArm = BodyPartId.LeftArm,
                        DefaultTarget = BodyPartId.Head,
                        AlternateTarget = BodyPartId.RightArm,
                        AlternateChance = 0.22f,
                        BaseDamage = 10.0f,
                        StaminaCost = 6f,
                        HeatGenerated = 3.5f,
                        BalanceDamage = 8f,
                        TelegraphDuration = 0.115f,
                        ActiveDuration = 0.135f,
                        HitHoldDuration = 0.055f,
                        RecoilDuration = 0.210f,
                        ReachMeters = 1.76f,
                        LungeDistance = 0.24f,
                        HitStopSeconds = 0.048f,
                        IsHeavy = false,
                        IsHighAttack = true,
                        IsHeavyWindup = false
                    };

                case AttackType.RightCross:
                    // Wave 5 Multi-Ton Heavyweight Cross: 200ms load -> 155ms >=172 deg drive -> 65ms hold -> 270ms recovery
                    return new AttackSpec
                    {
                        Type = AttackType.RightCross,
                        AttackingArm = BodyPartId.RightArm,
                        DefaultTarget = BodyPartId.Head,
                        AlternateTarget = BodyPartId.TorsoCore,
                        AlternateChance = 0.26f,
                        BaseDamage = 16.0f,
                        StaminaCost = 11f,
                        HeatGenerated = 7.5f,
                        BalanceDamage = 16f,
                        TelegraphDuration = 0.200f,
                        ActiveDuration = 0.155f,
                        HitHoldDuration = 0.065f,
                        RecoilDuration = 0.270f,
                        ReachMeters = 1.90f,
                        LungeDistance = 0.34f,
                        HitStopSeconds = 0.058f,
                        IsHeavy = false,
                        IsHighAttack = true,
                        IsHeavyWindup = false
                    };

                case AttackType.LeftHook:
                    // Wave 5 Lead Hook: 235ms load -> 165ms 90 deg arc -> 65ms hold -> 290ms recovery
                    return new AttackSpec
                    {
                        Type = AttackType.LeftHook,
                        AttackingArm = BodyPartId.LeftArm,
                        DefaultTarget = BodyPartId.Head,
                        AlternateTarget = BodyPartId.RightArm,
                        AlternateChance = 0.36f,
                        BaseDamage = 18.0f,
                        StaminaCost = 13f,
                        HeatGenerated = 9.5f,
                        BalanceDamage = 19f,
                        TelegraphDuration = 0.235f,
                        ActiveDuration = 0.165f,
                        HitHoldDuration = 0.065f,
                        RecoilDuration = 0.290f,
                        ReachMeters = 1.56f,
                        LungeDistance = 0.26f,
                        HitStopSeconds = 0.064f,
                        IsHeavy = true,
                        IsHighAttack = true,
                        IsHeavyWindup = false
                    };

                case AttackType.RightHook:
                    // Wave 5 Twin-Cities Heavy Shoulder-Pull Rear Hook: 330ms coil -> 170ms smash -> 70ms hold -> 350ms follow-through
                    return new AttackSpec
                    {
                        Type = AttackType.RightHook,
                        AttackingArm = BodyPartId.RightArm,
                        DefaultTarget = BodyPartId.Head,
                        AlternateTarget = BodyPartId.LeftArm,
                        AlternateChance = 0.36f,
                        BaseDamage = 20.5f,
                        StaminaCost = 15f,
                        HeatGenerated = 11f,
                        BalanceDamage = 22f,
                        TelegraphDuration = 0.330f,
                        ActiveDuration = 0.170f,
                        HitHoldDuration = 0.070f,
                        RecoilDuration = 0.350f,
                        ReachMeters = 1.60f,
                        LungeDistance = 0.28f,
                        HitStopSeconds = 0.068f,
                        IsHeavy = true,
                        IsHighAttack = true,
                        IsHeavyWindup = true
                    };

                case AttackType.Uppercut:
                    // Wave 5 Twin-Cities Heavy Uppercut: 360ms deep crouch & shoulder pull -> 175ms rising smash -> 72ms hold -> 365ms recovery
                    return new AttackSpec
                    {
                        Type = AttackType.Uppercut,
                        AttackingArm = BodyPartId.RightArm,
                        DefaultTarget = BodyPartId.Head,
                        AlternateTarget = BodyPartId.TorsoCore,
                        AlternateChance = 0.18f,
                        BaseDamage = 23.5f,
                        StaminaCost = 17f,
                        HeatGenerated = 13.5f,
                        BalanceDamage = 26f,
                        TelegraphDuration = 0.360f,
                        ActiveDuration = 0.175f,
                        HitHoldDuration = 0.072f,
                        RecoilDuration = 0.365f,
                        ReachMeters = 1.44f,
                        LungeDistance = 0.28f,
                        HitStopSeconds = 0.072f,
                        IsHeavy = true,
                        IsHighAttack = true,
                        IsHeavyWindup = true
                    };

                case AttackType.BodyRip:
                    // Wave 5 Twin-Cities Heavy Body Rip: 320ms drop & shoulder coil -> 165ms torso crunch -> 68ms hold -> 340ms recovery
                    return new AttackSpec
                    {
                        Type = AttackType.BodyRip,
                        AttackingArm = BodyPartId.LeftArm,
                        DefaultTarget = BodyPartId.TorsoCore,
                        AlternateTarget = BodyPartId.Legs,
                        AlternateChance = 0.30f,
                        BaseDamage = 19.0f,
                        StaminaCost = 13f,
                        HeatGenerated = 10.5f,
                        BalanceDamage = 21f,
                        TelegraphDuration = 0.320f,
                        ActiveDuration = 0.165f,
                        HitHoldDuration = 0.068f,
                        RecoilDuration = 0.340f,
                        ReachMeters = 1.46f,
                        LungeDistance = 0.28f,
                        HitStopSeconds = 0.065f,
                        IsHeavy = true,
                        IsHighAttack = false,
                        IsHeavyWindup = true
                    };

                case AttackType.LowLegKick:
                    return new AttackSpec
                    {
                        Type = AttackType.LowLegKick,
                        AttackingArm = BodyPartId.Legs,
                        DefaultTarget = BodyPartId.Legs,
                        AlternateTarget = BodyPartId.Legs,
                        AlternateChance = 0f,
                        BaseDamage = 17.5f,
                        StaminaCost = 12f,
                        HeatGenerated = 8.0f,
                        BalanceDamage = 23f,
                        TelegraphDuration = 0.220f,
                        ActiveDuration = 0.155f,
                        HitHoldDuration = 0.060f,
                        RecoilDuration = 0.275f,
                        ReachMeters = 1.72f,
                        LungeDistance = 0.22f,
                        HitStopSeconds = 0.062f,
                        IsHeavy = true,
                        IsHighAttack = false,
                        IsHeavyWindup = false
                    };

                case AttackType.FrontPushKick:
                    return new AttackSpec
                    {
                        Type = AttackType.FrontPushKick,
                        AttackingArm = BodyPartId.Legs,
                        DefaultTarget = BodyPartId.TorsoCore,
                        AlternateTarget = BodyPartId.Legs,
                        AlternateChance = 0.20f,
                        BaseDamage = 15.5f,
                        StaminaCost = 11f,
                        HeatGenerated = 7.5f,
                        BalanceDamage = 26f,
                        TelegraphDuration = 0.210f,
                        ActiveDuration = 0.155f,
                        HitHoldDuration = 0.060f,
                        RecoilDuration = 0.265f,
                        ReachMeters = 1.85f,
                        LungeDistance = 0.26f,
                        HitStopSeconds = 0.062f,
                        IsHeavy = false,
                        IsHighAttack = false,
                        IsHeavyWindup = false
                    };

                case AttackType.RoundhouseKick:
                    // Wave 5 Heavy Roundhouse Kick: 380ms deep chamber -> 180ms high whip -> 75ms hold -> 390ms recovery
                    return new AttackSpec
                    {
                        Type = AttackType.RoundhouseKick,
                        AttackingArm = BodyPartId.Legs,
                        DefaultTarget = BodyPartId.Head,
                        AlternateTarget = BodyPartId.TorsoCore,
                        AlternateChance = 0.40f,
                        BaseDamage = 25.0f,
                        StaminaCost = 18f,
                        HeatGenerated = 14.0f,
                        BalanceDamage = 31f,
                        TelegraphDuration = 0.380f,
                        ActiveDuration = 0.180f,
                        HitHoldDuration = 0.075f,
                        RecoilDuration = 0.390f,
                        ReachMeters = 1.82f,
                        LungeDistance = 0.28f,
                        HitStopSeconds = 0.074f,
                        IsHeavy = true,
                        IsHighAttack = true,
                        IsHeavyWindup = true
                    };

                case AttackType.KneeStrike:
                    return new AttackSpec
                    {
                        Type = AttackType.KneeStrike,
                        AttackingArm = BodyPartId.Legs,
                        DefaultTarget = BodyPartId.TorsoCore,
                        AlternateTarget = BodyPartId.Head,
                        AlternateChance = 0.28f,
                        BaseDamage = 21.5f,
                        StaminaCost = 14f,
                        HeatGenerated = 11.0f,
                        BalanceDamage = 27f,
                        TelegraphDuration = 0.240f,
                        ActiveDuration = 0.160f,
                        HitHoldDuration = 0.065f,
                        RecoilDuration = 0.280f,
                        ReachMeters = 1.38f,
                        LungeDistance = 0.30f,
                        HitStopSeconds = 0.068f,
                        IsHeavy = true,
                        IsHighAttack = false,
                        IsHeavyWindup = false
                    };

                case AttackType.OverdriveHaymaker:
                default:
                    // Wave 5 Full Twin-Cities Shoulder Hitch & Deep Coil: 480ms windup -> 175ms smash -> 85ms hold -> 480ms recovery
                    return new AttackSpec
                    {
                        Type = AttackType.OverdriveHaymaker,
                        AttackingArm = BodyPartId.RightArm,
                        DefaultTarget = BodyPartId.Head,
                        AlternateTarget = BodyPartId.TorsoCore,
                        AlternateChance = 0.35f,
                        BaseDamage = 32.0f,
                        StaminaCost = 22f,
                        HeatGenerated = 21.0f,
                        BalanceDamage = 42f,
                        TelegraphDuration = 0.480f,
                        ActiveDuration = 0.175f,
                        HitHoldDuration = 0.085f,
                        RecoilDuration = 0.480f,
                        ReachMeters = 1.98f,
                        LungeDistance = 0.44f,
                        HitStopSeconds = 0.080f,
                        IsHeavy = true,
                        IsHighAttack = true,
                        IsHeavyWindup = true
                    };
            }
        }
    }
}

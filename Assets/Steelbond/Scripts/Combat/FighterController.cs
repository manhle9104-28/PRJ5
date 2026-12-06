using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Steelbond.Core;
using Steelbond.RobotArt;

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
        }

        private struct QueuedStrike
        {
            public AttackType Attack;
            public BodyPartId PreferredTarget;
            public bool UseExplicitTarget;
            public bool FromVoiceCommand;
            public float DamageBonusMultiplier;
            public float SpeedBonusMultiplier;
        }

        private struct QueuedTacticalAction
        {
            public VoiceActionKind Kind;
            public float DamageBonusMultiplier;
            public float SpeedBonusMultiplier;
        }

        private static readonly List<FighterController> RegisteredFighters = new List<FighterController>(4);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStaticRegistry()
        {
            RegisteredFighters.Clear();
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
        private Vector2 _externalMoveInput;
        private GuardState _activeGuard = GuardState.None;
        private float _slipTimer;
        private float _slipCooldown;
        private float _forcedGuardTimer;
        private float _counterBuffTimer;
        private float _wakeupInvulnTimer;
        private float _hitStopTimer;
        private float _stumbleLockTimer;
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
        private float _recoilOverextensionMultiplier = 1f;
        private Vector3 _lungeDirection;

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
        private bool _opponentCapsulesBound;

        // QA / Verification telemetry
        private AttackHitInfo _lastHitInfo;
        private float _lastContactSurfaceDistanceMeters;
        private float _lastImpactSpeedMps;
        private int _whiffCount;

        // Combo & Voice Command queue
        private readonly Queue<QueuedStrike> _attackQueue = new Queue<QueuedStrike>(6);
        private readonly Queue<QueuedTacticalAction> _tacticalQueue = new Queue<QueuedTacticalAction>(8);
        private Vector2 _voiceMoveOverride;
        private float _voiceMoveTimer;
        private float _lastShowcaseTriggerTime = -10f;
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
        public FighterController Opponent => ResolveOpponent();
        public Transform OpponentTransform => opponentTransform;
        public GuardState CurrentGuard => _activeGuard;
        public bool IsAttacking => _isAttacking;
        public AttackMotionPhase CurrentAttackPhase => _attackPhase;
        public AttackType CurrentAttackType => _currentSpec.Type;
        public bool IsKnockedDown => limbDamage != null && limbDamage.Vitals != null && limbDamage.Vitals.IsKnockedDown;
        public bool IsInCounterWindow => _isAttacking && (_attackPhase == AttackMotionPhase.Telegraph || _attackPhase == AttackMotionPhase.Recoil);
        public bool IsSlipping => _slipTimer > 0f && (_activeGuard == GuardState.SlipLeft || _activeGuard == GuardState.SlipRight);
        public GameMatchPhase CurrentPhase => currentPhase;
        public ArenaHazardMode CurrentHazard => currentHazard;
        public AttackHitInfo LastHitInfo => _lastHitInfo;
        public float LastContactSurfaceDistanceMeters => _lastContactSurfaceDistanceMeters;
        public float LastImpactSpeedMps => _lastImpactSpeedMps;
        public int WhiffCount => _whiffCount;
        public SelfCollisionCapsule[] OwnSelfCapsules => _ownSelfCapsules;

        private void Awake()
        {
            EnsureSubComponents();
            // Migrate any scene-serialized pre-Wave-4 separation radius down for slim athletic torsos
            if (separationRadius > 0.70f) separationRadius = 0.56f;
            InitPhysicsLayerMask();
            RefreshStrikeVolumes();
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
        }

        private void OnDisable()
        {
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

            InitPhysicsLayerMask();
            RefreshStrikeVolumes();
            _opponentCapsulesBound = false;
            SyncOpponentCapsulesToAnimator();

            limbDamage.OnStoppageConditionMet -= HandleLimbStoppageMet;
            limbDamage.OnStoppageConditionMet += HandleLimbStoppageMet;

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
            for (int i = 0; i < hitboxes.Length; i++)
            {
                if (hitboxes[i] != null) hitboxes[i].FighterIndex = fighterIndex;
            }
        }

        private void SyncOpponentCapsulesToAnimator()
        {
            FighterController opp = ResolveOpponent();
            if (opp != null && boxingAnimator != null)
            {
                if (opp._ownSelfCapsules == null || opp._ownSelfCapsules.Length == 0)
                {
                    opp.RefreshStrikeVolumes();
                }
                boxingAnimator.SetOpponentCapsules(opp._ownSelfCapsules);
                _opponentCapsulesBound = opp._ownSelfCapsules != null && opp._ownSelfCapsules.Length > 0;
            }
        }

        public void SetMatchPhase(GameMatchPhase phase)
        {
            currentPhase = phase;
            if (boxingAnimator != null)
            {
                boxingAnimator.SetMatchPhase(phase);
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

            if (guard == GuardState.SlipLeft || guard == GuardState.SlipRight)
            {
                TryTriggerSlip(guard);
                return;
            }

            if (_slipTimer > 0f) return;

            _activeGuard = guard;
            if (limbDamage != null) limbDamage.SetGuardState(_activeGuard);
            if (boxingAnimator != null) boxingAnimator.SetGuardState(_activeGuard);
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
        /// Live 3D Move Showcase entrypoint — works directly in HangarInspect (and PitStopRepair)
        /// WITHOUT being blocked by Fighting phase checks! In Fighting phase, routes to live tactical execution.
        /// </summary>
        public void PlayShowcaseAction(VoiceActionBinding binding)
        {
            if (binding == null || !gameObject.activeInHierarchy || IsKnockedDown || _isReplayPaused) return;

            if (Time.unscaledTime - _lastShowcaseTriggerTime < 0.08f) return;
            _lastShowcaseTriggerTime = Time.unscaledTime;

            if (currentPhase == GameMatchPhase.Fighting && isEnabled)
            {
                ExecuteVoiceActionBinding(binding, 1f);
                return;
            }

            boxingAnimator?.PlayShowcaseAction(binding);
        }

        /// <summary>
        /// Executes any Wave 3 VoiceActionBinding (7 Punches, 4 Kicks, 8 Movement/Defense actions,
        /// or arbitrary multi-step CustomCombo) during live Fighting with Bond & Proficiency bonuses.
        /// </summary>
        public void ExecuteVoiceActionBinding(VoiceActionBinding binding, float confidence01 = 1f)
        {
            if (binding == null || !isEnabled || IsKnockedDown || _isReplayPaused) return;
            if (currentPhase != GameMatchPhase.Fighting)
            {
                PlayShowcaseAction(binding);
                return;
            }

            float proficiency01 = Mathf.Clamp01(binding.Proficiency / 100f);
            int bond = limbDamage != null ? limbDamage.BondLevel : 1;
            float voiceDmgBonus = 1.0f + (proficiency01 >= 0.80f ? 0.08f : 0.0f) + Mathf.Min(0.06f, bond * 0.0012f);
            float voiceSpeedBonus = proficiency01 >= 0.80f ? 1.15f : (proficiency01 < 0.30f ? 0.92f : 1.05f);

            _attackQueue.Clear();
            _tacticalQueue.Clear();
            _voiceMoveTimer = 0f;
            _voiceMoveOverride = Vector2.zero;

            if (binding.ActionKind == VoiceActionKind.CustomCombo && binding.ComboSteps != null && binding.ComboSteps.Length > 0)
            {
                for (int i = 0; i < binding.ComboSteps.Length; i++)
                {
                    VoiceActionKind step = binding.ComboSteps[i];
                    if (step == VoiceActionKind.None || step == VoiceActionKind.CustomCombo) continue;
                    // Finisher hit of a combo earns a clean +8% armor-break surge!
                    float stepDmg = (i == binding.ComboSteps.Length - 1) ? voiceDmgBonus * 1.08f : voiceDmgBonus;
                    _tacticalQueue.Enqueue(new QueuedTacticalAction
                    {
                        Kind = step,
                        DamageBonusMultiplier = stepDmg,
                        SpeedBonusMultiplier = voiceSpeedBonus
                    });
                }
            }
            else if (binding.ActionKind != VoiceActionKind.None)
            {
                _tacticalQueue.Enqueue(new QueuedTacticalAction
                {
                    Kind = binding.ActionKind,
                    DamageBonusMultiplier = voiceDmgBonus,
                    SpeedBonusMultiplier = voiceSpeedBonus
                });
            }

            if (_tacticalQueue.Count == 0) return;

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
            ClearCombatTransientState();
            if (limbDamage != null)
            {
                limbDamage.ResetForNewRound(fullReset);
            }
            if (boxingAnimator != null)
            {
                boxingAnimator.PauseProceduralOverrides(false);
                boxingAnimator.ResetPoseImmediate();
            }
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
            if (_slipCooldown > 0f) _slipCooldown -= dt;
            if (_counterBuffTimer > 0f) _counterBuffTimer -= dt;
            if (_wakeupInvulnTimer > 0f) _wakeupInvulnTimer -= dt;
            if (_stumbleLockTimer > 0f) _stumbleLockTimer -= dt;

            // Forced defensive voice guard (e.g. IRON GUARD / HighGuard / LowGuard)
            if (_forcedGuardTimer > 0f)
            {
                _forcedGuardTimer -= dt;
                if (_forcedGuardTimer <= 0f && (_activeGuard == GuardState.HighGuard || _activeGuard == GuardState.LowGuard))
                {
                    SetGuard(GuardState.None);
                }
            }

            // Voice tactical footwork movement burst (StepForward / StepBack / CircleLeft / CircleRight)
            if (_voiceMoveTimer > 0f)
            {
                _voiceMoveTimer -= dt;
                if (_voiceMoveTimer <= 0f)
                {
                    _voiceMoveOverride = Vector2.zero;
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
                }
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
            Vector2 moveInput = _externalMoveInput;
            if (isPlayerControlled)
            {
                moveInput = ReadPlayerCombatInput();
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
            float stumbleMult = _stumbleLockTimer > 0f ? 0.25f : 1.0f;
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

            Vector3 pos = transform.position + _worldVelocity * dt;
            pos.y = 0f;

            // Enforce non-overlapping fighter separation (~0.56m radius -> ~0.92m slim torso clinch separation)
            if (opp != null && !opp.IsKnockedDown)
            {
                if (!_opponentCapsulesBound) SyncOpponentCapsulesToAnimator();

                Vector3 delta = pos - opp.transform.position;
                delta.y = 0f;
                float minSeparation = separationRadius * 1.65f; // ~0.92m
                float dist = delta.magnitude;
                if (dist < minSeparation)
                {
                    Vector3 pushDir = dist > 0.001f ? delta / dist : -transform.forward;
                    pos = opp.transform.position + pushDir * minSeparation;
                    pos.y = 0f;
                }
            }

            // Clamp strictly inside 8.4m x 8.4m steel ring bounds [-3.75, +3.75]
            pos.x = Mathf.Clamp(pos.x, -ringHalfExtent, ringHalfExtent);
            pos.z = Mathf.Clamp(pos.z, -ringHalfExtent, ringHalfExtent);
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
            float speedBonus)
        {
            if (!isEnabled || IsKnockedDown || _isReplayPaused || currentPhase != GameMatchPhase.Fighting) return;
            if (_stumbleLockTimer > 0f) return;

            // Cap buffer queue cleanly so inputs stay snappy
            if (_attackQueue.Count >= 4) return;

            _attackQueue.Enqueue(new QueuedStrike
            {
                Attack = attack,
                PreferredTarget = preferredTarget,
                UseExplicitTarget = useExplicitTarget,
                FromVoiceCommand = fromVoice,
                DamageBonusMultiplier = dmgBonus,
                SpeedBonusMultiplier = speedBonus
            });
        }

        private void UpdateAttackStateMachine(float dt)
        {
            if (!_isAttacking)
            {
                if (_attackQueue.Count > 0 && _slipTimer <= 0f)
                {
                    StartNextQueuedAttack(_attackQueue.Dequeue());
                }
                return;
            }

            float limbSpeed = limbDamage != null ? limbDamage.GetAttackSpeedMultiplier(_currentSpec.AttackingArm) : 1f;
            float speedScale = Mathf.Clamp(limbSpeed * _currentStrike.SpeedBonusMultiplier, 0.45f, 1.45f);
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

                    // Smooth combo cancel on final 25% of recoil if another strike is queued (blocked if whiffed heavy!)
                    if (_attackQueue.Count > 0 && progress >= 0.72f && _recoilOverextensionMultiplier <= 1.20f)
                    {
                        _isAttacking = false;
                        boxingAnimator?.ClearAttackState();
                        StartNextQueuedAttack(_attackQueue.Dequeue());
                        return;
                    }

                    if (_attackPhaseElapsed >= dur)
                    {
                        _isAttacking = false;
                        _attackPhase = AttackMotionPhase.None;
                        _recoilOverextensionMultiplier = 1f;
                        boxingAnimator?.ClearAttackState();
                    }
                    break;
                }
            }
        }

        private void StartNextQueuedAttack(QueuedStrike strike)
        {
            AttackSpec spec = GetAttackSpec(strike.Attack);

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
            Collider bestCollider = null;
            BodyPartHitbox bestHitbox = null;
            StrikeVolume bestGuardStrikeVol = null;
            Vector3 bestContactPoint = currCenter;
            Vector3 bestContactNormal = -transform.forward;
            float bestSortDist = float.MaxValue;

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

                    if (sortDist < bestSortDist)
                    {
                        bestSortDist = sortDist;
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

                    Vector3 refPt = sweepDist > 1e-4f ? _prevStrikeWorldCenter : (currCenter - transform.forward * (radius + 0.05f));
                    Vector3 surfacePt = col.ClosestPoint(refPt);
                    float distFromIncoming = Vector3.Distance(refPt, surfacePt);

                    if (distFromIncoming < bestSortDist)
                    {
                        bestSortDist = distFromIncoming;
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

            if (foundHit && bestCollider != null)
            {
                float contactSpeedMps = Mathf.Max(instantSpeedMps, _peakStrikeSpeedMps);
                ResolvePhysicalSweepContact(bestCollider, bestHitbox, bestGuardStrikeVol, bestContactPoint, bestContactNormal, radius, contactSpeedMps);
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

        private void ResolvePhysicalSweepContact(
            Collider hitCollider,
            BodyPartHitbox hitbox,
            StrikeVolume guardStrikeVol,
            Vector3 exactContactPoint,
            Vector3 contactNormal,
            float strikerRadius,
            float impactSpeedMps)
        {
            FighterController defender = ResolveOpponent();
            if (defender == null || defender.IsKnockedDown || defender._wakeupInvulnTimer > 0f) return;

            _hitResolvedThisSwing = true;
            _hasPrevStrikeWorldCenter = false;

            // Verify exact surface distance (must be <= 1cm and never inside collider!)
            Vector3 verifiedSurface = hitCollider.ClosestPoint(exactContactPoint);
            _lastContactSurfaceDistanceMeters = Vector3.Distance(exactContactPoint, verifiedSurface);
            exactContactPoint = verifiedSurface;
            _lastImpactSpeedMps = impactSpeedMps;

            // Determine physical target part & whether glove met opponent's guarding glove/forearm!
            bool hitGuardVolume = guardStrikeVol != null || (hitbox != null && hitbox.IsGuardSurface);
            BodyPartId targetPart = hitbox != null
                ? hitbox.Part
                : (guardStrikeVol != null ? guardStrikeVol.SourceLimb : BodyPartId.TorsoCore);

            // Physical guard check: meeting a glove/forearm surface counts as a clean Guard Block!
            bool wasBlocked = hitGuardVolume && (defender.CurrentGuard == GuardState.HighGuard ||
                                                 defender.CurrentGuard == GuardState.LowGuard ||
                                                 !defender.IsAttacking);
            _wasBlockedThisSwing = wasBlocked;

            // STOP THE STRIKING GLOVE FLUSH AT THE CONTACT SURFACE (ZERO PENETRATION!)
            if (_currentSpec.AttackingArm == BodyPartId.LeftArm || _currentSpec.AttackingArm == BodyPartId.RightArm)
            {
                Vector3 stoppedGloveCenter = exactContactPoint + contactNormal * (strikerRadius * 0.96f);
                boxingAnimator?.LockArmToContactPoint(_currentSpec.AttackingArm == BodyPartId.LeftArm, stoppedGloveCenter);
            }

            // Transition immediately into HitHold on contact so glove freezes on surface then recoils!
            _attackPhase = AttackMotionPhase.HitHold;
            _attackPhaseElapsed = 0f;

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
            bool isCounter = defender.IsInCounterWindow || _counterBuffTimer > 0f;
            float mCounter = isCounter ? 1.30f : 1.0f;
            if (_counterBuffTimer > 0f) _counterBuffTimer = 0f;

            float rawDamage = _currentSpec.BaseDamage * limbDmgMult * speedFactor * hitboxMult * mCounter * _currentStrike.DamageBonusMultiplier;
            float finalDamage = rawDamage * (1f - guardMitigation) * mArmor;
            float balanceDmg = _currentSpec.BalanceDamage * speedFactor * (wasBlocked ? 0.35f : (isCounter ? 1.35f : 1.0f));
            float heatAdded = _currentSpec.HeatGenerated * (wasBlocked ? 0.4f : 1.0f);

            Vector3 flatNormal = new Vector3(contactNormal.x, 0f, contactNormal.z);
            flatNormal = flatNormal.sqrMagnitude > 1e-4f ? flatNormal.normalized : -transform.forward;
            Vector3 impactImpulse = (-flatNormal * (_currentSpec.IsHeavy ? 6.8f : 4.2f) * speedFactor) +
                                    Vector3.up * (_currentSpec.Type == AttackType.Uppercut ? 4.8f : 2.1f);

            // Apply damage directly to the geometrically impacted limb!
            LimbDamageResult dmgResult = defender.limbDamage != null
                ? defender.limbDamage.ApplyDamage(targetPart, finalDamage, heatAdded, balanceDmg, impactImpulse, wasBlocked)
                : default;

            // Evaluate Knockdown condition
            bool triggersKnockdown = false;
            if (!wasBlocked && defender.limbDamage != null && dmgResult.TriggeredStoppage == FightStoppageReason.None)
            {
                bool balanceDepleted = defender.limbDamage.Vitals.BalanceStability <= 0.01f;
                bool legsCollapsed = defender.limbDamage.Vitals.Legs.CurrentIntegrity <= 0.01f;
                bool heavyCriticalDrop = (_currentSpec.Type == AttackType.OverdriveHaymaker || (isCounter && _currentSpec.IsHeavy)) &&
                                         (defender.limbDamage.Vitals.Legs.CurrentIntegrity < 28f || defender.limbDamage.Vitals.Head.CurrentIntegrity < 22f);

                triggersKnockdown = balanceDepleted || legsCollapsed || heavyCriticalDrop;
            }

            bool isCritical = dmgResult.NewIntegrity <= 25f || _currentSpec.Type == AttackType.OverdriveHaymaker || isCounter;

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
                CausedArmorDetach = dmgResult.CausedArmorDetach,
                CausedKnockdown = triggersKnockdown,
                HitPoint = exactContactPoint,
                HitNormal = contactNormal,
                ImpactImpulse = impactImpulse,
                Timestamp = Time.time
            };
            _lastHitInfo = hitInfo;

            // Update attacker stats, overdrive meter, and Coach-Robot Bond XP
            if (limbDamage != null)
            {
                limbDamage.RecordOffensiveStats(dmgResult.EffectiveDamage, !wasBlocked, dmgResult.CausedArmorDetach);
                limbDamage.AddOverdriveCharge(wasBlocked ? 4f : (_currentSpec.IsHeavy ? 14f : 9f));
                if (!wasBlocked && (_currentStrike.FromVoiceCommand || isCounter))
                {
                    limbDamage.AwardBondXp(_currentStrike.FromVoiceCommand ? 14 : 8);
                }
            }

            // Apply crisp Hit-Stop freeze (40ms-75ms) to both fighters!
            float hitStop = wasBlocked ? 0.032f : _currentSpec.HitStopSeconds;
            if (dmgResult.CausedArmorDetach || isCounter) hitStop = Mathf.Max(hitStop, 0.075f);
            ApplyHitStop(hitStop);
            defender.ApplyHitStop(hitStop);

            // Defender directional hit-flinch & pushback
            float sideSign = _currentSpec.AttackingArm == BodyPartId.LeftArm ? 1f : -1f;
            float flinchIntensity = wasBlocked ? 0.30f : (_currentSpec.IsHeavy ? 0.95f : 0.62f);
            float knockbackDist = _currentSpec.Type == AttackType.FrontPushKick
                ? (wasBlocked ? 0.26f : 0.68f)
                : (wasBlocked ? 0.10f : (_currentSpec.IsHeavy ? 0.34f : 0.18f));
            defender.boxingAnimator?.TriggerHitReaction(targetPart, flinchIntensity, sideSign);
            defender.ApplyKnockback(-flatNormal * knockbackDist);

            // VFX sparks spawn at the EXACT swept contact point (Image 6!), Audio, Camera Shake, Screen Feedback
            ServiceHub.CombatVfx?.SpawnHitSparks(hitInfo);
            ServiceHub.CombatAudio?.PlayImpact(hitInfo);

            float shakeAmp = wasBlocked ? 0.08f : (_currentSpec.IsHeavy ? 0.28f : 0.14f);
            if (dmgResult.CausedArmorDetach || triggersKnockdown) shakeAmp = 0.42f;
            ServiceHub.CameraDirector?.TriggerCameraShake(shakeAmp, wasBlocked ? 0.10f : 0.22f);
            ServiceHub.CombatVfx?.TriggerImpactScreenFeedback(wasBlocked ? 0.2f : (isCritical ? 0.85f : 0.45f), defender.FighterIndex == 0);

            if (dmgResult.CausedArmorDetach)
            {
                ServiceHub.CombatVfx?.SpawnArmorDebrisBurst(exactContactPoint, impactImpulse, targetPart);
                ServiceHub.CombatAudio?.PlayArmorDetach(exactContactPoint, targetPart);
            }

            if (!wasBlocked && dmgResult.NewIntegrity < 55f && defender.Rig != null)
            {
                ServiceHub.CombatVfx?.SpawnHydraulicLeak(defender.Rig.GetPrimaryVfxAnchor(targetPart), targetPart, 1f - (dmgResult.NewIntegrity / 100f));
            }

            CombatEvents.RaiseHitLanded(hitInfo);

            if (triggersKnockdown)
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

            // If opponent slipped cleanly out of our swing, reward their slip with a counter buff!
            FighterController opp = ResolveOpponent();
            if (opp != null && opp.IsSlipping)
            {
                opp._counterBuffTimer = 1.6f;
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
                float minSep = separationRadius * 1.65f;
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
            Vector3 next = transform.position + displacement;
            next.x = Mathf.Clamp(next.x, -ringHalfExtent, ringHalfExtent);
            next.z = Mathf.Clamp(next.z, -ringHalfExtent, ringHalfExtent);
            transform.position = next;
        }

        private void ApplyHitStop(float seconds)
        {
            if (seconds <= 0f) return;
            _hitStopTimer = Mathf.Max(_hitStopTimer, seconds);
            boxingAnimator?.SetHitStopFrozen(true);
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
            _activeGuard = GuardState.None;

            limbDamage?.RegisterKnockdown();

            KnockdownRecoveryStyle style = KnockdownRecoveryController.DetermineRecoveryStyle(limbDamage != null ? limbDamage.Vitals : null);
            boxingAnimator?.TriggerKnockdown(style, UnityEngine.Random.value > 0.5f ? 1f : -1f);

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
            if (_tacticalQueue.Count == 0 || !isEnabled || IsKnockedDown || currentPhase != GameMatchPhase.Fighting)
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
                QueueAttackInternal(attack, BodyPartId.Head, false, true, next.DamageBonusMultiplier, next.SpeedBonusMultiplier);

                // Chain consecutive attacks directly into _attackQueue for smooth combo-canceling!
                while (_tacticalQueue.Count > 0 && VoiceActionBinding.TryGetAttackType(_tacticalQueue.Peek().Kind, out AttackType chainedAtk))
                {
                    QueuedTacticalAction chained = _tacticalQueue.Dequeue();
                    QueueAttackInternal(chainedAtk, BodyPartId.Head, false, true, chained.DamageBonusMultiplier, chained.SpeedBonusMultiplier);
                }
                return;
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

            if (currentPhase == GameMatchPhase.Fighting && isEnabled)
            {
                ExecuteVoiceActionBinding(binding, confidence01);
            }
            else if (currentPhase == GameMatchPhase.HangarInspect)
            {
                PlayShowcaseAction(binding);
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

        private void HandleGamePhaseChanged(GameMatchPhase previousPhase, GameMatchPhase newPhase)
        {
            SetMatchPhase(newPhase);
        }

        private void HandleReplayStarted(AttackHitInfo hit, float slowMoScale)
        {
            _isReplayPaused = true;
            boxingAnimator?.PauseProceduralOverrides(true);
        }

        private void HandleReplayEnded()
        {
            _isReplayPaused = false;
            boxingAnimator?.PauseProceduralOverrides(false);
        }

        private void HandleLimbStoppageMet(int stoppedFighterIndex, FightStoppageReason reason)
        {
            if (stoppedFighterIndex != fighterIndex) return;

            CancelCurrentAttack();
            _attackQueue.Clear();

            if (!IsKnockedDown)
            {
                boxingAnimator?.TriggerKnockdown(KnockdownRecoveryStyle.RollAndStand, 1f);
            }

            OnStoppageTriggered?.Invoke(fighterIndex, reason);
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
            _externalMoveInput = Vector2.zero;
            _activeGuard = GuardState.None;
            _slipTimer = 0f;
            _slipCooldown = 0f;
            _forcedGuardTimer = 0f;
            _counterBuffTimer = 0f;
            _wakeupInvulnTimer = 0f;
            _hitStopTimer = 0f;
            _stumbleLockTimer = 0f;
            _isReplayPaused = false;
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
                    // Wave 4 Boxing timing: 50ms chamber, 90ms exponential snap to >=172 deg, 40ms hold, 140ms snap-back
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
                        TelegraphDuration = 0.050f,
                        ActiveDuration = 0.090f,
                        HitHoldDuration = 0.040f,
                        RecoilDuration = 0.140f,
                        ReachMeters = 1.65f,
                        LungeDistance = 0.24f,
                        HitStopSeconds = 0.045f,
                        IsHeavy = false,
                        IsHighAttack = true
                    };

                case AttackType.RightCross:
                    // Wave 4 Boxing Cross: 65ms chamber, 95ms snap + 40 deg hip/shoulder torque, 45ms hold, 155ms snap-back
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
                        TelegraphDuration = 0.065f,
                        ActiveDuration = 0.095f,
                        HitHoldDuration = 0.045f,
                        RecoilDuration = 0.155f,
                        ReachMeters = 1.78f,
                        LungeDistance = 0.34f,
                        HitStopSeconds = 0.055f,
                        IsHeavy = false,
                        IsHighAttack = true
                    };

                case AttackType.LeftHook:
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
                        TelegraphDuration = 0.100f,
                        ActiveDuration = 0.105f,
                        HitHoldDuration = 0.045f,
                        RecoilDuration = 0.175f,
                        ReachMeters = 1.48f,
                        LungeDistance = 0.26f,
                        HitStopSeconds = 0.062f,
                        IsHeavy = true,
                        IsHighAttack = true
                    };

                case AttackType.RightHook:
                    return new AttackSpec
                    {
                        Type = AttackType.RightHook,
                        AttackingArm = BodyPartId.RightArm,
                        DefaultTarget = BodyPartId.Head,
                        AlternateTarget = BodyPartId.LeftArm,
                        AlternateChance = 0.36f,
                        BaseDamage = 19.5f,
                        StaminaCost = 15f,
                        HeatGenerated = 11f,
                        BalanceDamage = 21f,
                        TelegraphDuration = 0.105f,
                        ActiveDuration = 0.105f,
                        HitHoldDuration = 0.050f,
                        RecoilDuration = 0.185f,
                        ReachMeters = 1.50f,
                        LungeDistance = 0.28f,
                        HitStopSeconds = 0.065f,
                        IsHeavy = true,
                        IsHighAttack = true
                    };

                case AttackType.Uppercut:
                    return new AttackSpec
                    {
                        Type = AttackType.Uppercut,
                        AttackingArm = BodyPartId.RightArm,
                        DefaultTarget = BodyPartId.Head,
                        AlternateTarget = BodyPartId.TorsoCore,
                        AlternateChance = 0.18f,
                        BaseDamage = 22.5f,
                        StaminaCost = 17f,
                        HeatGenerated = 13.5f,
                        BalanceDamage = 25f,
                        TelegraphDuration = 0.115f,
                        ActiveDuration = 0.105f,
                        HitHoldDuration = 0.050f,
                        RecoilDuration = 0.190f,
                        ReachMeters = 1.42f,
                        LungeDistance = 0.28f,
                        HitStopSeconds = 0.070f,
                        IsHeavy = true,
                        IsHighAttack = true
                    };

                case AttackType.BodyRip:
                    return new AttackSpec
                    {
                        Type = AttackType.BodyRip,
                        AttackingArm = BodyPartId.LeftArm,
                        DefaultTarget = BodyPartId.TorsoCore,
                        AlternateTarget = BodyPartId.Legs,
                        AlternateChance = 0.30f,
                        BaseDamage = 18.0f,
                        StaminaCost = 13f,
                        HeatGenerated = 10.5f,
                        BalanceDamage = 20f,
                        TelegraphDuration = 0.095f,
                        ActiveDuration = 0.100f,
                        HitHoldDuration = 0.045f,
                        RecoilDuration = 0.170f,
                        ReachMeters = 1.46f,
                        LungeDistance = 0.28f,
                        HitStopSeconds = 0.060f,
                        IsHeavy = true,
                        IsHighAttack = false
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
                        TelegraphDuration = 0.125f,
                        ActiveDuration = 0.100f,
                        HitHoldDuration = 0.045f,
                        RecoilDuration = 0.200f,
                        ReachMeters = 1.72f,
                        LungeDistance = 0.22f,
                        HitStopSeconds = 0.060f,
                        IsHeavy = true,
                        IsHighAttack = false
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
                        TelegraphDuration = 0.115f,
                        ActiveDuration = 0.105f,
                        HitHoldDuration = 0.045f,
                        RecoilDuration = 0.195f,
                        ReachMeters = 1.85f,
                        LungeDistance = 0.26f,
                        HitStopSeconds = 0.060f,
                        IsHeavy = false,
                        IsHighAttack = false
                    };

                case AttackType.RoundhouseKick:
                    return new AttackSpec
                    {
                        Type = AttackType.RoundhouseKick,
                        AttackingArm = BodyPartId.Legs,
                        DefaultTarget = BodyPartId.Head,
                        AlternateTarget = BodyPartId.TorsoCore,
                        AlternateChance = 0.40f,
                        BaseDamage = 24.5f,
                        StaminaCost = 18f,
                        HeatGenerated = 14.0f,
                        BalanceDamage = 31f,
                        TelegraphDuration = 0.165f,
                        ActiveDuration = 0.110f,
                        HitHoldDuration = 0.055f,
                        RecoilDuration = 0.240f,
                        ReachMeters = 1.82f,
                        LungeDistance = 0.28f,
                        HitStopSeconds = 0.072f,
                        IsHeavy = true,
                        IsHighAttack = true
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
                        TelegraphDuration = 0.110f,
                        ActiveDuration = 0.095f,
                        HitHoldDuration = 0.050f,
                        RecoilDuration = 0.205f,
                        ReachMeters = 1.38f,
                        LungeDistance = 0.30f,
                        HitStopSeconds = 0.068f,
                        IsHeavy = true,
                        IsHighAttack = false
                    };

                case AttackType.OverdriveHaymaker:
                default:
                    // Longer dramatic telegraph (195ms), then the FASTEST explosive snap (80ms)!
                    return new AttackSpec
                    {
                        Type = AttackType.OverdriveHaymaker,
                        AttackingArm = BodyPartId.RightArm,
                        DefaultTarget = BodyPartId.Head,
                        AlternateTarget = BodyPartId.TorsoCore,
                        AlternateChance = 0.35f,
                        BaseDamage = 31.0f,
                        StaminaCost = 22f,
                        HeatGenerated = 21.0f,
                        BalanceDamage = 40f,
                        TelegraphDuration = 0.195f,
                        ActiveDuration = 0.080f,
                        HitHoldDuration = 0.065f,
                        RecoilDuration = 0.245f,
                        ReachMeters = 1.86f,
                        LungeDistance = 0.44f,
                        HitStopSeconds = 0.075f,
                        IsHeavy = true,
                        IsHighAttack = true
                    };
            }
        }
    }
}

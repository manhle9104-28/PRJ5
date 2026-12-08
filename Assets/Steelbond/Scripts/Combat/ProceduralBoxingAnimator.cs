using System;
using System.Collections.Generic;
using UnityEngine;
using Steelbond.Core;
using Steelbond.RobotArt;

namespace Steelbond.Combat
{
    public enum AttackMotionPhase
    {
        None = 0,
        Telegraph = 1,
        Active = 2,
        HitHold = 3,
        Recoil = 4
    }

    public enum KnockdownFallArchetype
    {
        HeadSnappedStunCollapse,
        LegBuckleSweepCollapse,
        SolarPlexusFoldCrumple,
        UppercutLaunchCollapse,
        GuardCrushSideTumble
    }

    /// <summary>
    /// Wave 5 Full-Throttle Real-Steel Procedural Boxing Animator:
    /// - Analytic Two-Bone Arm IK (Shoulder -> Elbow -> Glove Knuckle Center) with live bone lengths
    /// - Analytic Two-Bone Leg IK (Hip -> Knee -> Foot) + Hard Y >= 0.000m Boot-Sole Floor Lock (zero floor clipping!)
    /// - 1.5-Ton Motion-Capture Step-Slide Gait (4.5cm swing lift, RaiseFootstepPlanted stomps, Pelvis CoM suspension dip,
    ///   Sugar Ray Leonard boxing head-weave & breathing rhythm)
    /// - Multi-Ton Twin-Cities Shoulder-Pull Heavy Windups (deep rear-shoulder coil & hydraulic leg sink)
    /// - Decisive full-extension Jab/Cross (>=174 deg), centered ~90 deg Hooks, knee-dip Uppercut, snappy Kicks
    /// - Continuous per-frame glove & forearm surface pushout against BOTH own SelfCollisionCapsules (k=900, zeta=0.35 bounce)
    ///   AND ALL opponent SelfCollisionCapsules + BodyPartHitbox armor colliders across EVERY phase (zero armor penetration!)
    /// - Charlie-Atom Webcam Shadowing live pose overlay + Hangar Showcase Flex & Voice Studio live 3D Move Showcase
    /// </summary>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public class ProceduralBoxingAnimator : MonoBehaviour
    {
        private struct JointRestPose
        {
            public Transform Joint;
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
        }

        private struct ArmChainRig
        {
            public Transform Shoulder;
            public Transform UpperArm;
            public Transform Elbow;
            public Transform Forearm;
            public Transform Fist;
            public StrikeVolume GloveVolume;
            public float UpperLength;
            public float LowerLength;
            public float GloveRadius;
            public Vector3 GloveLocalCenter;
            public Quaternion UpperRestToDown;
            public Quaternion LowerRestToDown;
            public bool Valid;
        }

        private struct LegChainRig
        {
            public Transform Hip;
            public Transform Thigh;
            public Transform Knee;
            public Transform Shin;
            public Transform Foot;
            public float UpperLength;
            public float LowerLength;
            public float SoleHeightFromFootPivot;
            public Vector3 RestFootRootLocal;
            public Quaternion UpperRestToDown;
            public Quaternion LowerRestToDown;
            public Renderer[] BootRenderers;
            public bool Valid;
        }

        private struct ArmSpringState
        {
            public Vector3 OffsetChestLocal;
            public Vector3 VelocityChestLocal;
            public Vector3 HandTargetChestLocal;
            public Vector3 PoleTargetChestLocal;
            public bool TargetInitialized;
            public float LastElbowAngleDeg;
            public float TestInwardPushTimer;
        }

        [Header("References")]
        [SerializeField] private RobotRigRefs rigRefs;
        [SerializeField] private LimbDamageController limbDamage;
        private RobotActiveRagdollController activeRagdoll;

        [Header("Procedural Tuning")]
        [SerializeField] private float blendSharpness = 18f;
        [SerializeField] private float idleBobFrequency = 2.55f;
        [SerializeField] private float strideFrequency = 5.4f;
        [SerializeField] private float southpawMirror = 1f; // +1 orthodox (left lead), -1 southpaw

        [Header("Arm-Body Self-Collision Spring-Damper (k=900, zeta=0.35)")]
        [SerializeField] private float selfCollisionSpringK = 900f;
        [SerializeField] private float selfCollisionDampingZeta = 0.35f;

        private readonly Dictionary<Transform, JointRestPose> _restPoses = new Dictionary<Transform, JointRestPose>(32);
        private readonly Dictionary<Transform, Vector3> _currentEulerOffsets = new Dictionary<Transform, Vector3>(32);
        private Transform _capturedPelvisRef;
        private Vector3 _currentPelvisPosOffset;
        private bool _restPoseCaptured;

        // Analytic Two-Bone Arm & Leg IK + Self/Opponent Collision Caches
        private ArmChainRig _leftArmChain;
        private ArmChainRig _rightArmChain;
        private LegChainRig _leftLegChain;
        private LegChainRig _rightLegChain;
        private float _restShoulderHalfWidth = 0.34f;
        private float _restHeadAboveChestY = 0.42f;
        private ArmSpringState _leftArmSpring;
        private ArmSpringState _rightArmSpring;
        private SelfCollisionCapsule[] _ownCapsules = Array.Empty<SelfCollisionCapsule>();
        private SelfCollisionCapsule[] _opponentCapsules = Array.Empty<SelfCollisionCapsule>();
        private BodyPartHitbox[] _opponentArmorHitboxes = Array.Empty<BodyPartHitbox>();

        // Wave 16/17 Solid-Body 18-OBB Hulls, 8-Substep Monotonic Swept Hard-Stop (Punches + Kicks) & Post-IK Caches
        private FighterController _ownerFighter;
        private RobotSolidBodyHull _ownSolidHull;
        private RobotSolidBodyHull _opponentSolidHull;
        private bool _strikePhysicallyBlocked;
        private bool _strikeBlockedIsLeftArm;
        private bool _strikeBlockedIsKick;
        private float _strikeBlockCompressionTimer;
        private Vector3 _prevSafeHandWorldLeft, _prevSafePoleWorldLeft;
        private Vector3 _prevSafeHandWorldRight, _prevSafePoleWorldRight;
        private bool _hasPrevSafeLeft, _hasPrevSafeRight;
        private Vector3 _prevSafeKickHip, _prevSafeKickKnee, _prevSafeKickFoot;
        private Vector3 _lockedKickHip, _lockedKickKnee, _lockedKickFoot;
        private bool _hasPrevSafeKick;
        private Vector3 _lastSolvedHandWorldLeft, _lastSolvedPoleWorldLeft;
        private Vector3 _lastSolvedHandWorldRight, _lastSolvedPoleWorldRight;
        private float _lastPronationLeft, _lastPronationRight;
        private Vector3 _lastLeftFootTargetWorld, _lastLeftKneePoleWorld;
        private Vector3 _lastRightFootTargetWorld, _lastRightKneePoleWorld;
        private float _lastLeftFootYaw, _lastRightFootYaw;
        private bool _lastIsRightLegKicking, _hasLastLegSolve;

        // 1.5-Ton Step-Slide Gait & CoM Hydraulic Suspension State
        private float _gaitPhase;
        private bool _leftFootWasAirborne;
        private bool _rightFootWasAirborne;
        private Vector3 _comOffset;
        private Vector3 _comVelocity;
        private Vector3 _prevLocalVelocity;
        private float _footstepEventCooldown;

        // Live motion inputs driven by FighterController / MatchDirector
        private Vector3 _localMoveVelocity;
        private GuardState _guardState = GuardState.None;
        private GameMatchPhase _matchPhase = GameMatchPhase.HangarInspect;
        private bool _isProceduralPaused;
        private bool _isHitStopFrozen;

        // Charlie-Atom Webcam Shadowing live 1:1 pose & hand overlay
        private float _shadowOverrideTimer;
        private bool _shadowFrameActive;
        private float _shadowLeanX;
        private float _shadowCrouch01;
        private bool _shadowHighGuard;
        private GuardState _shadowGuardOverride = GuardState.None;
        private bool _shadowHasContinuousHands;
        private Vector2 _shadowLeftHandNorm = new Vector2(-0.45f, 0.55f);
        private Vector2 _shadowRightHandNorm = new Vector2(0.45f, 0.55f);
        private float _shadowLeftHandExt01;
        private float _shadowRightHandExt01;
        private Vector3 _liveShadowLeftHandWorld;
        private Vector3 _liveShadowRightHandWorld;

        // Active Attack Arc state + Live Aim & Contact Clamp
        private AttackType _activeAttack;
        private AttackMotionPhase _attackPhase = AttackMotionPhase.None;
        private float _attackPhaseProgress01;
        private bool _hasLiveAimTarget;
        private Vector3 _liveAimTargetWorld;

        // Surface contact clamp so glove stops flush on impact surface without penetrating opponent
        private bool _hasContactClamp;
        private bool _contactClampIsLeftArm;
        private Vector3 _contactClampGloveWorld;

        // Directional Hit Flinch, Wave 19 High-Frequency Limb Shudder ("Rung Ban Bat"),
        // Heavy Counter-Breaker/Guard-Crush Stagger, OilSlick Stumble, Smothered Deflection & Recoil
        private BodyPartId _flinchPart = BodyPartId.TorsoCore;
        private float _flinchStrength;
        private float _flinchSideSign = 1f;
        private Vector3 _flinchDirLocal = Vector3.back;
        private float _shudderHeadAmp;
        private float _shudderTorsoAmp;
        private float _shudderLeftArmAmp;
        private float _shudderRightArmAmp;
        private float _shudderLegsAmp;
        private float _shudderLegSideSign = 1f;
        private float _stumbleStrength;
        private float _stumbleSideSign = 1f;
        private float _deflectTimerLeft;
        private float _deflectTimerRight;
        private float _deflectSideLeft = 1f;
        private float _deflectSideRight = 1f;
        private float _deflectIntensityLeft;
        private float _deflectIntensityRight;
        private float _attackerRecoilTimerLeft;
        private float _attackerRecoilTimerRight;
        private float _attackerRecoilHeavyLeft;
        private float _attackerRecoilHeavyRight;

        // Wave 13 Zeus Post-Fight Stalk & Over-The-Shoulder Head-Turn Stare
        private bool _isVictoryStalkActive;
        private float _victoryStalkElapsed;
        private Vector3 _victoryLookBackTarget;
        private float _victoryHeadTurnYawDeg;
        private bool _victoryServoCueFired;

        // Wave 19 5-Archetype Euphoria Knockdown & Seamless 4-Phase Get-Up state
        private struct FallenPoseSnapshot
        {
            public Vector3 PelvisPos, PelvisRot, SpineRot, ChestRot, HeadRot;
            public Vector3 LUpperArm, LElbow, RUpperArm, RElbow;
            public Vector3 LHip, LKnee, RHip, RKnee;
        }

        private bool _isKnockedDown;
        private float _knockdownFallProgress01;
        private float _fallElapsedSeconds;
        private KnockdownFallArchetype _fallArchetype = KnockdownFallArchetype.HeadSnappedStunCollapse;
        private Vector3 _fallKnockDirLocal = Vector3.back;
        private AttackType _fallKnockAttack = AttackType.RightCross;
        private bool _fallHitLeftSide;
        private bool _fallKneeSlamEmitted;
        private bool _fallBodySlamEmitted;
        private FallenPoseSnapshot _fallenEndPose;
        private bool _hasFallenEndPose;
        private bool _hasCapturedRagdollStartPose;
        private bool _ragdollStartProneOrSide;
        private readonly Dictionary<Transform, Quaternion> _ragdollCapturedLocalRots = new Dictionary<Transform, Quaternion>(32);
        private Vector3 _ragdollCapturedPelvisLocalPos;
        private KnockdownRecoveryStyle _recoveryStyle = KnockdownRecoveryStyle.LegThrust;
        private float _recoveryProgress01;
        private float _displayRecoveryP;
        private float _recoveryStumbleDip;
        private float _knockdownSideRoll = 1f;

        public KnockdownFallArchetype ActiveFallArchetype => _fallArchetype;
        public string ActiveFallArchetypeName => _fallArchetype.ToString();
        public float ActiveLimbShudderIntensity => Mathf.Max(_shudderHeadAmp, Mathf.Max(_shudderTorsoAmp, Mathf.Max(_shudderLeftArmAmp, Mathf.Max(_shudderRightArmAmp, _shudderLegsAmp))));

        // Hangar Shadowbox Showcase Flex & Voice Studio Move Showcase state (never modifies _restPoses!)
        private const float HangarFlexTotalDuration = 2.85f;
        private bool _isHangarFlexActive;
        private float _hangarFlexElapsed;
        private int _hangarFlexAudioCueStage;

        private readonly List<VoiceActionKind> _showcaseSteps = new List<VoiceActionKind>(8);
        private int _showcaseStepIndex;
        private float _showcaseStepElapsed;
        private float _showcaseEntryBlend;
        private float _showcaseExitElapsed;
        private bool _showcaseSettlingOut;
        private bool _showcaseStepCueFired;

        // Clocks & QA Telemetry
        private float _animTime;
        private float _glitchTimer;
        private float _glitchSign = 1f;
        private float _lastSelfCollisionDepthMeters;
        private float _lastOpponentArmorPushMeters;
        private int _selfCollisionBounceCount;
        private float _minStandingFootBoundsY = 0.004f;
        private int _footstepsPlantedCount;

        public bool IsProceduralPaused => _isProceduralPaused;
        public bool IsKnockedDown => _isKnockedDown;
        public bool IsHangarFlexActive => _isHangarFlexActive || IsShowcaseActionActive;
        public bool IsShowcaseActionActive => _showcaseSteps.Count > 0 || _showcaseSettlingOut;
        public bool IsPlayingVictoryStalk => _isVictoryStalkActive;
        public float VictoryHeadTurnYawDeg => _victoryHeadTurnYawDeg;
        public bool IsStrikePhysicallyBlocked => _strikePhysicallyBlocked;
        public AttackMotionPhase CurrentAttackPhase => _attackPhase;
        public int ShowcaseCurrentStepIndex => _showcaseStepIndex;
        public int ShowcaseStepCount => _showcaseSteps.Count;

        // Hangar showcase chain lifecycle events (for Noisy-Boy Ticker sync in HangarInspect)
        public event Action<int, VoiceActionKind> OnShowcaseStepStarted;
        public event Action<int, VoiceActionKind> OnShowcaseStepCompleted;
        public event Action OnShowcaseSequenceFinished;

        // Wave 11 Atom Shadowing & Verification / QA telemetry properties
        public bool IsShadowFrameActive => _shadowFrameActive && _shadowOverrideTimer > 0f;
        public Vector3 LiveShadowLeftHandWorld => _liveShadowLeftHandWorld;
        public Vector3 LiveShadowRightHandWorld => _liveShadowRightHandWorld;
        public float LeftElbowAngleDegrees => _leftArmSpring.LastElbowAngleDeg;
        public float RightElbowAngleDegrees => _rightArmSpring.LastElbowAngleDeg;
        public float LastSelfCollisionDepthMeters => _lastSelfCollisionDepthMeters;
        public float LastOpponentArmorPushMeters => _lastOpponentArmorPushMeters;
        public int SelfCollisionBounceCount => _selfCollisionBounceCount;
        public float MinStandingFootBoundsY => _minStandingFootBoundsY;
        public int FootstepsPlantedCount => _footstepsPlantedCount;
        public float LeftArmTotalReach => _leftArmChain.Valid ? (_leftArmChain.UpperLength + _leftArmChain.LowerLength) : 0.90f;
        public float RightArmTotalReach => _rightArmChain.Valid ? (_rightArmChain.UpperLength + _rightArmChain.LowerLength) : 0.90f;

        private void Awake()
        {
            if (rigRefs == null) rigRefs = GetComponent<RobotRigRefs>();
            if (limbDamage == null) limbDamage = GetComponent<LimbDamageController>();
            CaptureRestPose();
        }

        private void OnEnable()
        {
            CombatEvents.OnSlowMoReplayStarted += HandleReplayStarted;
            CombatEvents.OnSlowMoReplayEnded += HandleReplayEnded;
            CombatEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
        }

        private void OnDisable()
        {
            CombatEvents.OnSlowMoReplayStarted -= HandleReplayStarted;
            CombatEvents.OnSlowMoReplayEnded -= HandleReplayEnded;
            CombatEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;
        }

        public void Initialize(RobotRigRefs rig, LimbDamageController damageController, bool isSouthpaw = false)
        {
            rigRefs = rig != null ? rig : GetComponent<RobotRigRefs>();
            limbDamage = damageController != null ? damageController : GetComponent<LimbDamageController>();
            southpawMirror = isSouthpaw ? -1f : 1f;

            // Only re-capture rest pose when initializing a brand-new or rebuilt rig;
            // never overwrite the standing rest pose with a fallen knockdown pose on Rematch / EnterFight!
            bool rigChanged = !_restPoseCaptured || _capturedPelvisRef == null ||
                              (rigRefs != null && rigRefs.Pelvis != _capturedPelvisRef);
            if (rigChanged)
            {
                _restPoseCaptured = false;
                CaptureRestPose();
            }
            else
            {
                RefreshCollisionCaches();
            }

            ResetPoseImmediate();
        }

        public void SetOpponentCapsules(SelfCollisionCapsule[] opponentCapsules)
        {
            _opponentCapsules = opponentCapsules ?? Array.Empty<SelfCollisionCapsule>();
        }

        public void SetOpponentArmorHitboxes(BodyPartHitbox[] opponentArmorHitboxes)
        {
            _opponentArmorHitboxes = opponentArmorHitboxes ?? Array.Empty<BodyPartHitbox>();
        }

        public void SetSolidHulls(FighterController owner, RobotSolidBodyHull ownHull, RobotSolidBodyHull opponentHull)
        {
            _ownerFighter = owner;
            _ownSolidHull = ownHull;
            _opponentSolidHull = opponentHull;
        }

        /// <summary>
        /// Wave 16 Swept Hard-Stop Lock: pins striking fist flush against opponent outer armor for
        /// ~45ms compression hold before clean recoil (NEVER drives through the opponent!).
        /// </summary>
        public void LockStrikeHardStop(bool isLeftArm, Vector3 stoppedGloveWorld, float compressionSeconds = 0.055f)
        {
            _strikePhysicallyBlocked = true;
            _strikeBlockedIsLeftArm = isLeftArm;
            _strikeBlockedIsKick = false;
            _strikeBlockCompressionTimer = Mathf.Max(_strikeBlockCompressionTimer, compressionSeconds);
            LockArmToContactPoint(isLeftArm, stoppedGloveWorld);
        }

        /// <summary>
        /// Called by RobotSolidCollisionSolver's 4-pass post-IK depenetration solver to immediately
        /// re-project an encroaching arm strictly outside opponent outer-armor hulls (0-GC).
        /// </summary>
        public void ReSolveArmAfterSolidPushout(bool isLeftArm, Vector3 handPushWorld, Vector3 elbowPushWorld)
        {
            if (_isKnockedDown || _isProceduralPaused) return;

            if (isLeftArm)
            {
                if (!_leftArmChain.Valid) return;
                _lastSolvedHandWorldLeft += handPushWorld;
                _lastSolvedPoleWorldLeft += elbowPushWorld;
                if (_hasContactClamp && _contactClampIsLeftArm)
                {
                    _contactClampGloveWorld += handPushWorld;
                }
                SolveTwoBoneArmIK(ref _leftArmChain, _lastSolvedHandWorldLeft, _lastSolvedPoleWorldLeft, _lastPronationLeft, out float angle);
                _leftArmSpring.LastElbowAngleDeg = angle;
                _prevSafeHandWorldLeft = _lastSolvedHandWorldLeft;
                _prevSafePoleWorldLeft = _lastSolvedPoleWorldLeft;
                _hasPrevSafeLeft = true;
                _liveShadowLeftHandWorld = _leftArmChain.GloveVolume != null
                    ? _leftArmChain.GloveVolume.WorldCenter
                    : _leftArmChain.Fist.TransformPoint(_leftArmChain.GloveLocalCenter);
            }
            else
            {
                if (!_rightArmChain.Valid) return;
                _lastSolvedHandWorldRight += handPushWorld;
                _lastSolvedPoleWorldRight += elbowPushWorld;
                if (_hasContactClamp && !_contactClampIsLeftArm)
                {
                    _contactClampGloveWorld += handPushWorld;
                }
                SolveTwoBoneArmIK(ref _rightArmChain, _lastSolvedHandWorldRight, _lastSolvedPoleWorldRight, _lastPronationRight, out float angle);
                _rightArmSpring.LastElbowAngleDeg = angle;
                _prevSafeHandWorldRight = _lastSolvedHandWorldRight;
                _prevSafePoleWorldRight = _lastSolvedPoleWorldRight;
                _hasPrevSafeRight = true;
                _liveShadowRightHandWorld = _rightArmChain.GloveVolume != null
                    ? _rightArmChain.GloveVolume.WorldCenter
                    : _rightArmChain.Fist.TransformPoint(_rightArmChain.GloveLocalCenter);
            }
        }

        /// <summary>
        /// Re-applies the hard Y >= 0.000m boot-sole clamp LAST after post-IK root separation.
        /// </summary>
        public void ReapplyHardZeroFloorClamp()
        {
            if (_isKnockedDown || _isProceduralPaused || !_hasLastLegSolve) return;
            if (!_leftLegChain.Valid || !_rightLegChain.Valid) return;
            EnforceHardZeroFloorClamp(
                transform.position.y,
                _lastIsRightLegKicking,
                _lastLeftFootTargetWorld, _lastLeftKneePoleWorld, _lastLeftFootYaw,
                _lastRightFootTargetWorld, _lastRightKneePoleWorld, _lastRightFootYaw);
        }

        /// <summary>
        /// Captures exact rest localPosition & localRotation of all 29 joints in RobotRigRefs,
        /// measures live arm AND leg bone lengths + boot sole thickness for analytic two-bone IK,
        /// and caches SelfCollisionCapsules and StrikeVolumes.
        /// </summary>
        public void CaptureRestPose()
        {
            if (rigRefs == null) return;

            _restPoses.Clear();
            _currentEulerOffsets.Clear();
            _capturedPelvisRef = rigRefs.Pelvis;

            RegisterJoint(rigRefs.Pelvis);
            RegisterJoint(rigRefs.Spine);
            RegisterJoint(rigRefs.ChestCore);
            RegisterJoint(rigRefs.Neck);
            RegisterJoint(rigRefs.Head);

            RegisterJoint(rigRefs.LeftShoulder);
            RegisterJoint(rigRefs.LeftUpperArm);
            RegisterJoint(rigRefs.LeftElbow);
            RegisterJoint(rigRefs.LeftForearm);
            RegisterJoint(rigRefs.LeftFist);

            RegisterJoint(rigRefs.RightShoulder);
            RegisterJoint(rigRefs.RightUpperArm);
            RegisterJoint(rigRefs.RightElbow);
            RegisterJoint(rigRefs.RightForearm);
            RegisterJoint(rigRefs.RightFist);

            RegisterJoint(rigRefs.LeftHip);
            RegisterJoint(rigRefs.LeftThigh);
            RegisterJoint(rigRefs.LeftKnee);
            RegisterJoint(rigRefs.LeftShin);
            RegisterJoint(rigRefs.LeftFoot);

            RegisterJoint(rigRefs.RightHip);
            RegisterJoint(rigRefs.RightThigh);
            RegisterJoint(rigRefs.RightKnee);
            RegisterJoint(rigRefs.RightShin);
            RegisterJoint(rigRefs.RightFoot);

            _restPoseCaptured = _restPoses.Count > 0;
            RefreshCollisionCaches();
            MeasureArmAndLegChainsFromRestPose();
        }

        public void RefreshCollisionCaches()
        {
            if (rigRefs == null)
            {
                _ownCapsules = Array.Empty<SelfCollisionCapsule>();
                return;
            }
            _ownCapsules = rigRefs.GetComponentsInChildren<SelfCollisionCapsule>(true);
        }

        private void MeasureArmAndLegChainsFromRestPose()
        {
            _leftArmChain = BuildArmChain(rigRefs.LeftShoulder, rigRefs.LeftUpperArm, rigRefs.LeftElbow, rigRefs.LeftForearm, rigRefs.LeftFist);
            _rightArmChain = BuildArmChain(rigRefs.RightShoulder, rigRefs.RightUpperArm, rigRefs.RightElbow, rigRefs.RightForearm, rigRefs.RightFist);
            _leftLegChain = BuildLegChain(rigRefs.LeftHip, rigRefs.LeftThigh, rigRefs.LeftKnee, rigRefs.LeftShin, rigRefs.LeftFoot);
            _rightLegChain = BuildLegChain(rigRefs.RightHip, rigRefs.RightThigh, rigRefs.RightKnee, rigRefs.RightShin, rigRefs.RightFoot);

            // Measure live shoulder half-width and chest-to-head vertical offset so all 2.32-2.56m heroic rigs
            // clear broad V-taper pectorals cleanly with zero glove-into-chest clipping!
            if (rigRefs.LeftShoulder != null && rigRefs.RightShoulder != null)
            {
                float halfW = Vector3.Distance(rigRefs.LeftShoulder.position, rigRefs.RightShoulder.position) * 0.5f;
                if (halfW > 0.15f) _restShoulderHalfWidth = halfW;
            }
            if (rigRefs.ChestCore != null && rigRefs.Head != null)
            {
                float dy = rigRefs.Head.position.y - rigRefs.ChestCore.position.y;
                if (dy > 0.18f) _restHeadAboveChestY = dy;
            }
        }

        private ArmChainRig BuildArmChain(Transform shoulder, Transform upperArm, Transform elbow, Transform forearm, Transform fist)
        {
            var chain = new ArmChainRig
            {
                Shoulder = shoulder,
                UpperArm = upperArm,
                Elbow = elbow,
                Forearm = forearm,
                Fist = fist,
                GloveRadius = 0.125f,
                GloveLocalCenter = new Vector3(0f, -0.12f, 0.012f),
                UpperRestToDown = Quaternion.identity,
                LowerRestToDown = Quaternion.identity,
                Valid = false
            };

            if (shoulder == null || elbow == null || fist == null) return chain;

            StrikeVolume sv = fist.GetComponentInChildren<StrikeVolume>(true);
            if (sv != null && !sv.IsKick)
            {
                chain.GloveVolume = sv;
                chain.GloveRadius = Mathf.Max(0.06f, sv.Radius);
                chain.GloveLocalCenter = fist.InverseTransformPoint(sv.WorldCenter);
            }

            Vector3 upperLocal = shoulder.InverseTransformPoint(elbow.position);
            float l1 = upperLocal.magnitude;

            Vector3 gloveWorldRest = fist.TransformPoint(chain.GloveLocalCenter);
            Vector3 lowerLocal = elbow.InverseTransformPoint(gloveWorldRest);
            float l2 = lowerLocal.magnitude;

            if (l1 < 0.05f || l2 < 0.05f) return chain;

            chain.UpperLength = l1;
            chain.LowerLength = l2;
            chain.UpperRestToDown = Quaternion.FromToRotation(upperLocal.normalized, Vector3.down);
            chain.LowerRestToDown = Quaternion.FromToRotation(lowerLocal.normalized, Vector3.down);
            chain.Valid = true;
            return chain;
        }

        private LegChainRig BuildLegChain(Transform hip, Transform thigh, Transform knee, Transform shin, Transform foot)
        {
            var chain = new LegChainRig
            {
                Hip = hip,
                Thigh = thigh,
                Knee = knee,
                Shin = shin,
                Foot = foot,
                SoleHeightFromFootPivot = 0.088f,
                UpperRestToDown = Quaternion.identity,
                LowerRestToDown = Quaternion.identity,
                BootRenderers = Array.Empty<Renderer>(),
                Valid = false
            };

            if (hip == null || knee == null || foot == null) return chain;

            Vector3 upperLocal = hip.InverseTransformPoint(knee.position);
            float l1 = upperLocal.magnitude;
            Vector3 lowerLocal = knee.InverseTransformPoint(foot.position);
            float l2 = lowerLocal.magnitude;

            if (l1 < 0.05f || l2 < 0.05f) return chain;

            // Measure exact vertical sole thickness from Foot pivot down to lowest boot mesh vertex at rest!
            Renderer[] footRenderers = foot.GetComponentsInChildren<Renderer>(true);
            chain.BootRenderers = footRenderers;

            float footPivotWorldY = foot.position.y;
            float lowestY = footPivotWorldY - 0.075f;
            bool foundRenderer = false;
            for (int i = 0; i < footRenderers.Length; i++)
            {
                if (footRenderers[i] == null || !footRenderers[i].enabled) continue;
                float minY = footRenderers[i].bounds.min.y;
                if (!foundRenderer || minY < lowestY)
                {
                    lowestY = minY;
                    foundRenderer = true;
                }
            }

            float measuredSoleThickness = foundRenderer ? Mathf.Max(0.045f, footPivotWorldY - lowestY) : 0.078f;
            // Add crisp 5mm clearance margin so boot sole NEVER dips below Y = 0.000m on any frame
            chain.SoleHeightFromFootPivot = measuredSoleThickness + 0.005f;
            chain.RestFootRootLocal = transform.InverseTransformPoint(foot.position);
            chain.UpperLength = l1;
            chain.LowerLength = l2;
            chain.UpperRestToDown = Quaternion.FromToRotation(upperLocal.normalized, Vector3.down);
            chain.LowerRestToDown = Quaternion.FromToRotation(lowerLocal.normalized, Vector3.down);
            chain.Valid = true;
            return chain;
        }

        public void PauseProceduralOverrides(bool paused)
        {
            _isProceduralPaused = paused;
        }

        public void SetHitStopFrozen(bool frozen)
        {
            _isHitStopFrozen = frozen;
        }

        public void SetMatchPhase(GameMatchPhase phase)
        {
            _matchPhase = phase;
            if (phase == GameMatchPhase.Fighting || phase == GameMatchPhase.HangarInspect)
            {
                CancelVictoryStalk();
            }
            if (phase != GameMatchPhase.HangarInspect)
            {
                _isHangarFlexActive = false;
                _hangarFlexElapsed = 0f;
                _hangarFlexAudioCueStage = 0;
                StopShowcaseAction();
            }
        }

        public void SetLocomotionVelocity(Vector3 localVelocity)
        {
            _localMoveVelocity = localVelocity;
        }

        public void SetGuardState(GuardState guard)
        {
            _guardState = guard;
        }

        /// <summary>
        /// Drives live Charlie-Atom Webcam Shadowing upper-body lean, crouch & guard smoothly in Hangar & Fight.
        /// Backwards-compatible wrapper forwarding to SetShadowPoseFrame(ShadowPoseFrame).
        /// </summary>
        public void SetShadowPoseOverride(float leanX, float crouch01, bool highGuard)
        {
            SetShadowPoseFrame(new ShadowPoseFrame
            {
                IsActive = true,
                LeanX = leanX,
                Crouch01 = crouch01,
                HighGuard = highGuard,
                HasContinuousHands = false,
                Confidence01 = 1f
            });
        }

        /// <summary>
        /// Wave 11 True 1:1 Continuous Atom Shadow Mirroring:
        /// Continuously drives Pelvis/Spine/Head weave (LeanX), Two-Bone Leg-IK Crouch (Crouch01, floor-locked >= 0.000m),
        /// Guard state, AND continuous Two-Bone Arm IK Left/Right Hand mirroring (with full SelfCollisionCapsule pushout!).
        /// </summary>
        public void SetShadowPoseFrame(ShadowPoseFrame frame)
        {
            if (!frame.IsActive)
            {
                _shadowFrameActive = false;
                _shadowOverrideTimer = 0f;
                _shadowHighGuard = false;
                _shadowGuardOverride = GuardState.None;
                _shadowHasContinuousHands = false;
                return;
            }

            _shadowFrameActive = true;
            _shadowOverrideTimer = 0.45f;
            _shadowLeanX = Mathf.Clamp(frame.LeanX, -1f, 1f);
            _shadowCrouch01 = Mathf.Clamp01(frame.Crouch01);
            _shadowHighGuard = frame.HighGuard || (frame.HasGuardTrigger && frame.TriggeredGuard == GuardState.HighGuard);
            _shadowGuardOverride = frame.HasGuardTrigger
                ? frame.TriggeredGuard
                : (frame.HighGuard ? GuardState.HighGuard : GuardState.None);
            _shadowHasContinuousHands = frame.HasContinuousHands;
            if (frame.HasContinuousHands)
            {
                _shadowLeftHandNorm = new Vector2(Mathf.Clamp(frame.LeftHandNorm.x, -1f, 1f), Mathf.Clamp01(frame.LeftHandNorm.y));
                _shadowRightHandNorm = new Vector2(Mathf.Clamp(frame.RightHandNorm.x, -1f, 1f), Mathf.Clamp01(frame.RightHandNorm.y));
                _shadowLeftHandExt01 = Mathf.Clamp01(frame.LeftHandExtension01);
                _shadowRightHandExt01 = Mathf.Clamp01(frame.RightHandExtension01);
            }
        }

        public void SetPunchAimTarget(Vector3? targetWorldPos)
        {
            if (targetWorldPos.HasValue)
            {
                _hasLiveAimTarget = true;
                _liveAimTargetWorld = targetWorldPos.Value;
            }
            else
            {
                _hasLiveAimTarget = false;
            }
        }

        public void SetAttackState(AttackType attack, AttackMotionPhase phase, float phaseProgress01)
        {
            _activeAttack = attack;
            _attackPhase = phase;
            _attackPhaseProgress01 = Mathf.Clamp01(phaseProgress01);

            if (phase == AttackMotionPhase.Telegraph || phase == AttackMotionPhase.None)
            {
                _strikePhysicallyBlocked = false;
                _strikeBlockedIsKick = false;
                _strikeBlockCompressionTimer = 0f;
                _hasPrevSafeKick = false;
                ClearContactClamp();
            }
        }

        public void ClearAttackState()
        {
            _attackPhase = AttackMotionPhase.None;
            _attackPhaseProgress01 = 0f;
            _strikePhysicallyBlocked = false;
            _strikeBlockedIsKick = false;
            _strikeBlockCompressionTimer = 0f;
            _hasPrevSafeKick = false;
            ClearContactClamp();
        }

        public void LockArmToContactPoint(bool isLeftArm, Vector3 stoppedGloveCenterWorld)
        {
            _hasContactClamp = true;
            _contactClampIsLeftArm = isLeftArm;
            _contactClampGloveWorld = stoppedGloveCenterWorld;
        }

        public void ClearContactClamp()
        {
            _hasContactClamp = false;
        }

        public void TriggerTestSelfCollisionImpulse(bool leftArm = true)
        {
            if (leftArm) _leftArmSpring.TestInwardPushTimer = 0.14f;
            else _rightArmSpring.TestInwardPushTimer = 0.14f;
        }

        public void TriggerHangarShowcaseFlex()
        {
            if (_isKnockedDown || _isProceduralPaused) return;
            StopShowcaseAction();
            _isHangarFlexActive = true;
            _hangarFlexElapsed = 0f;
            _hangarFlexAudioCueStage = 0;
            ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 1.5f, 0.45f);
        }

        public void StopHangarShowcaseFlex()
        {
            _isHangarFlexActive = false;
            _hangarFlexElapsed = 0f;
            _hangarFlexAudioCueStage = 0;
            StopShowcaseAction();
        }

        public void PlayShowcaseAction(VoiceActionBinding binding)
        {
            if (binding == null || _isKnockedDown || _isProceduralPaused) return;

            var steps = new List<VoiceActionKind>(8);
            if (binding.ActionKind == VoiceActionKind.CustomCombo && binding.ComboSteps != null && binding.ComboSteps.Length > 0)
            {
                for (int i = 0; i < binding.ComboSteps.Length; i++)
                {
                    if (binding.ComboSteps[i] != VoiceActionKind.None && binding.ComboSteps[i] != VoiceActionKind.CustomCombo)
                    {
                        steps.Add(binding.ComboSteps[i]);
                    }
                }
            }
            else if (binding.ActionKind != VoiceActionKind.None)
            {
                steps.Add(binding.ActionKind);
            }

            if (steps.Count == 0) steps.Add(VoiceActionKind.LeftJab);
            PlayShowcaseSequence(steps);
        }

        public void PlayShowcaseSequence(IReadOnlyList<VoiceActionKind> steps)
        {
            if (steps == null || steps.Count == 0 || _isKnockedDown || _isProceduralPaused) return;

            _isHangarFlexActive = false;
            _hangarFlexElapsed = 0f;
            _showcaseSteps.Clear();
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i] != VoiceActionKind.None && steps[i] != VoiceActionKind.CustomCombo)
                {
                    _showcaseSteps.Add(steps[i]);
                }
            }

            if (_showcaseSteps.Count == 0) return;

            _showcaseStepIndex = 0;
            _showcaseStepElapsed = 0f;
            _showcaseEntryBlend = 0f;
            _showcaseExitElapsed = 0f;
            _showcaseSettlingOut = false;
            _showcaseStepCueFired = false;
            ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 1.5f, 0.50f);
            OnShowcaseStepStarted?.Invoke(0, _showcaseSteps[0]);
        }

        /// <summary>
        /// Appends rapid Noisy-Boy voice steps onto the active Hangar showcase sequence (up to maxSteps)
        /// without interrupting the currently executing move; starts fresh if idle or settling out.
        /// </summary>
        public void AppendShowcaseSteps(IReadOnlyList<VoiceActionKind> steps, int maxSteps = 8)
        {
            if (steps == null || steps.Count == 0 || _isKnockedDown || _isProceduralPaused) return;

            if (_showcaseSteps.Count == 0 || _showcaseSettlingOut || _showcaseStepIndex >= _showcaseSteps.Count)
            {
                PlayShowcaseSequence(steps);
                return;
            }

            _isHangarFlexActive = false;
            _hangarFlexElapsed = 0f;
            int cap = Mathf.Max(1, maxSteps);
            for (int i = 0; i < steps.Count && _showcaseSteps.Count < cap; i++)
            {
                if (steps[i] != VoiceActionKind.None && steps[i] != VoiceActionKind.CustomCombo)
                {
                    _showcaseSteps.Add(steps[i]);
                }
            }
        }

        public void StopShowcaseAction()
        {
            bool wasActive = _showcaseSteps.Count > 0 || _showcaseSettlingOut;
            _showcaseSteps.Clear();
            _showcaseStepIndex = 0;
            _showcaseStepElapsed = 0f;
            _showcaseEntryBlend = 0f;
            _showcaseExitElapsed = 0f;
            _showcaseSettlingOut = false;
            _showcaseStepCueFired = false;
            if (wasActive)
            {
                OnShowcaseSequenceFinished?.Invoke();
            }
        }

        public void TriggerHitReaction(BodyPartId hitPart, float intensity01, float sideSign = 1f, Vector3? impactDirWorld = null)
        {
            float inten = Mathf.Clamp01(intensity01);
            _flinchPart = hitPart;
            _flinchStrength = Mathf.Clamp01(Mathf.Max(_flinchStrength, inten));
            _flinchSideSign = sideSign >= 0f ? 1f : -1f;

            if (impactDirWorld.HasValue && impactDirWorld.Value.sqrMagnitude > 1e-4f)
            {
                Vector3 localD = transform.InverseTransformDirection(impactDirWorld.Value);
                localD.y = 0f;
                _flinchDirLocal = localD.sqrMagnitude > 1e-4f ? localD.normalized : new Vector3(_flinchSideSign * 0.35f, 0f, -0.94f);
            }
            else
            {
                _flinchDirLocal = new Vector3(_flinchSideSign * 0.35f, 0f, -0.94f).normalized;
            }

            // Wave 19 High-Frequency Per-Limb Mechanical Shudder ("Rung Ban Bat")
            switch (hitPart)
            {
                case BodyPartId.Head:
                    _shudderHeadAmp = Mathf.Max(_shudderHeadAmp, inten);
                    _shudderTorsoAmp = Mathf.Max(_shudderTorsoAmp, inten * 0.42f);
                    break;
                case BodyPartId.TorsoCore:
                    _shudderTorsoAmp = Mathf.Max(_shudderTorsoAmp, inten);
                    _shudderHeadAmp = Mathf.Max(_shudderHeadAmp, inten * 0.35f);
                    break;
                case BodyPartId.LeftArm:
                    _shudderLeftArmAmp = Mathf.Max(_shudderLeftArmAmp, inten);
                    _shudderTorsoAmp = Mathf.Max(_shudderTorsoAmp, inten * 0.32f);
                    break;
                case BodyPartId.RightArm:
                    _shudderRightArmAmp = Mathf.Max(_shudderRightArmAmp, inten);
                    _shudderTorsoAmp = Mathf.Max(_shudderTorsoAmp, inten * 0.32f);
                    break;
                case BodyPartId.Legs:
                    _shudderLegsAmp = Mathf.Max(_shudderLegsAmp, inten);
                    _shudderLegSideSign = _flinchSideSign;
                    _shudderTorsoAmp = Mathf.Max(_shudderTorsoAmp, inten * 0.38f);
                    break;
            }
        }

        public void TriggerHeavyStagger(float intensity01, BodyPartId hitPart, float sideSign = 1f)
        {
            TriggerHitReaction(hitPart, Mathf.Clamp01(intensity01), sideSign);
            TriggerStumble(Mathf.Clamp01(intensity01), sideSign);
            // Heavy mechanical chassis shock into Pelvis CoM suspension
            _comVelocity += new Vector3(sideSign * 0.65f, -0.55f, -0.90f);
        }

        public void TriggerStumble(float intensity01, float sideSign = 1f)
        {
            _stumbleStrength = Mathf.Clamp01(Mathf.Max(_stumbleStrength, intensity01));
            _stumbleSideSign = sideSign >= 0f ? 1f : -1f;
        }

        /// <summary>
        /// Wave 13 Close-Range Physical Punch Smothering: deflects/wraps a jammed straight fist
        /// tangentially around the opponent's shoulder/torso instead of clipping through armor.
        /// </summary>
        public void TriggerPunchDeflection(bool isRightArm, float wrapSideSign, float intensity01)
        {
            float side = wrapSideSign >= 0f ? 1f : -1f;
            float inten = Mathf.Clamp01(intensity01);
            if (isRightArm)
            {
                _deflectTimerRight = 0.24f;
                _deflectSideRight = side;
                _deflectIntensityRight = inten;
                _rightArmSpring.VelocityChestLocal += new Vector3(side * 2.2f * inten, 0.35f * inten, -1.1f * inten);
            }
            else
            {
                _deflectTimerLeft = 0.24f;
                _deflectSideLeft = side;
                _deflectIntensityLeft = inten;
                _leftArmSpring.VelocityChestLocal += new Vector3(side * 2.2f * inten, 0.35f * inten, -1.1f * inten);
            }
        }

        /// <summary>
        /// Wave 13 Newton's 3rd Law Attacker Impact Recoil: snaps striking arm back -5..9cm
        /// with a damped metallic shudder on solid titanium contact.
        /// </summary>
        public void TriggerAttackerImpactRecoil(bool isRightArm, float heavy01)
        {
            float h = Mathf.Clamp01(heavy01);
            if (isRightArm)
            {
                _attackerRecoilTimerRight = 0.17f;
                _attackerRecoilHeavyRight = Mathf.Max(_attackerRecoilHeavyRight, h);
                _rightArmSpring.VelocityChestLocal += new Vector3(0.25f * h, 0.15f * h, -Mathf.Lerp(1.6f, 2.8f, h));
            }
            else
            {
                _attackerRecoilTimerLeft = 0.17f;
                _attackerRecoilHeavyLeft = Mathf.Max(_attackerRecoilHeavyLeft, h);
                _leftArmSpring.VelocityChestLocal += new Vector3(-0.25f * h, 0.15f * h, -Mathf.Lerp(1.6f, 2.8f, h));
            }
            _comVelocity += new Vector3(0f, -0.14f * h, -0.35f * h);
        }

        /// <summary>
        /// Wave 18 Mutual Steel Fist Clash: blasts BOTH arms outward & backward with high-energy
        /// damped metallic shock-rebound and heavy pelvis suspension recoil!
        /// </summary>
        public void TriggerClashShockRebound(bool primaryIsRightArm, float intensity01 = 1.0f)
        {
            float inten = Mathf.Clamp01(intensity01);
            float rightScale = primaryIsRightArm ? 1.0f : 0.72f;
            float leftScale = primaryIsRightArm ? 0.72f : 1.0f;

            _attackerRecoilTimerRight = Mathf.Max(_attackerRecoilTimerRight, 0.24f);
            _attackerRecoilHeavyRight = Mathf.Max(_attackerRecoilHeavyRight, inten * rightScale);
            _deflectTimerRight = Mathf.Max(_deflectTimerRight, 0.22f);
            _deflectSideRight = 1f;
            _deflectIntensityRight = Mathf.Max(_deflectIntensityRight, inten * rightScale);
            _rightArmSpring.VelocityChestLocal += new Vector3(2.4f * inten * rightScale, 0.55f * inten, -3.2f * inten * rightScale);

            _attackerRecoilTimerLeft = Mathf.Max(_attackerRecoilTimerLeft, 0.24f);
            _attackerRecoilHeavyLeft = Mathf.Max(_attackerRecoilHeavyLeft, inten * leftScale);
            _deflectTimerLeft = Mathf.Max(_deflectTimerLeft, 0.22f);
            _deflectSideLeft = -1f;
            _deflectIntensityLeft = Mathf.Max(_deflectIntensityLeft, inten * leftScale);
            _leftArmSpring.VelocityChestLocal += new Vector3(-2.4f * inten * leftScale, 0.55f * inten, -3.2f * inten * leftScale);

            _comVelocity += new Vector3(0f, -0.34f * inten, -0.85f * inten);
        }

        /// <summary>
        /// Wave 13 Zeus Post-Fight Stalk & Over-The-Shoulder Head-Turn Stare:
        /// 0.0-0.6s drop guard tall -> 0.6-2.4s slow menacing steps -> 2.4-4.2s halt + 65 deg head-turn stare!
        /// </summary>
        public void TriggerVictoryStalkAndTurnBack(Vector3 lookBackTarget)
        {
            _isVictoryStalkActive = true;
            _victoryStalkElapsed = 0f;
            _victoryLookBackTarget = lookBackTarget;
            _victoryHeadTurnYawDeg = 0f;
            _victoryServoCueFired = false;
            _guardState = GuardState.None;
            ClearAttackState();
            StopShowcaseAction();
        }

        public void CancelVictoryStalk()
        {
            _isVictoryStalkActive = false;
            _victoryStalkElapsed = 0f;
            _victoryHeadTurnYawDeg = 0f;
            _victoryServoCueFired = false;
        }

        /// <summary>
        /// Wave 19: Classifies exact directional Euphoria-inspired KO/knockdown fall archetype
        /// from the deciding strike's target limb, impact vector, attack type, and struck side.
        /// </summary>
        public void SetKnockdownFallArchetype(
            BodyPartId knockPart,
            Vector3 knockDirWorld,
            AttackType knockAttack,
            bool hitLeftSide,
            bool causedGuardCrush = false)
        {
            Vector3 localDir = knockDirWorld.sqrMagnitude > 1e-4f
                ? transform.InverseTransformDirection(knockDirWorld)
                : Vector3.back;
            localDir.y = 0f;
            _fallKnockDirLocal = localDir.sqrMagnitude > 1e-4f ? localDir.normalized : Vector3.back;
            _fallKnockAttack = knockAttack;
            _fallHitLeftSide = hitLeftSide;

            if (knockAttack == AttackType.Uppercut || (knockAttack == AttackType.OverdriveHaymaker && knockPart == BodyPartId.Head))
            {
                _fallArchetype = KnockdownFallArchetype.UppercutLaunchCollapse;
            }
            else if (knockPart == BodyPartId.Legs || knockAttack == AttackType.LowLegKick)
            {
                _fallArchetype = KnockdownFallArchetype.LegBuckleSweepCollapse;
            }
            else if (knockPart == BodyPartId.TorsoCore || knockAttack == AttackType.BodyRip ||
                     knockAttack == AttackType.FrontPushKick || knockAttack == AttackType.KneeStrike)
            {
                _fallArchetype = KnockdownFallArchetype.SolarPlexusFoldCrumple;
            }
            else if (causedGuardCrush || knockPart == BodyPartId.LeftArm || knockPart == BodyPartId.RightArm)
            {
                _fallArchetype = KnockdownFallArchetype.GuardCrushSideTumble;
            }
            else
            {
                _fallArchetype = KnockdownFallArchetype.HeadSnappedStunCollapse;
            }
        }

        public void SetActiveRagdoll(RobotActiveRagdollController ragdoll)
        {
            activeRagdoll = ragdoll;
        }

        /// <summary>
        /// Wave 20: Captures exact settled 29-joint local transforms from the 12-bone EA UFC Active Ragdoll
        /// right before handing off to the Seamless 4-Phase Tripod Get-Up (ZERO snap/pop, ZERO backward jerk!).
        /// </summary>
        public void CaptureLiveRagdollStartPose(bool isProneOrSide, float rollSideSign)
        {
            _ragdollCapturedLocalRots.Clear();
            _ragdollStartProneOrSide = isProneOrSide;
            _knockdownSideRoll = rollSideSign >= 0f ? 1f : -1f;
            foreach (var kv in _restPoses)
            {
                if (kv.Key != null)
                {
                    _ragdollCapturedLocalRots[kv.Key] = kv.Key.localRotation;
                }
            }
            if (rigRefs != null && rigRefs.Pelvis != null && _restPoses.TryGetValue(rigRefs.Pelvis, out var pRest))
            {
                _ragdollCapturedPelvisLocalPos = rigRefs.Pelvis.localPosition - pRest.LocalPosition;
            }
            else
            {
                _ragdollCapturedPelvisLocalPos = Vector3.zero;
            }
            _hasCapturedRagdollStartPose = true;
            _hasFallenEndPose = true;
            _displayRecoveryP = 0f;
        }

        public void TriggerKnockdown(KnockdownRecoveryStyle style, float fallSideSign = 1f)
        {
            _isKnockedDown = true;
            _knockdownFallProgress01 = 0f;
            _fallElapsedSeconds = 0f;
            _fallKneeSlamEmitted = false;
            _fallBodySlamEmitted = false;
            _hasFallenEndPose = false;
            _hasCapturedRagdollStartPose = false;
            _recoveryStyle = style;
            _recoveryProgress01 = 0f;
            _displayRecoveryP = 0f;
            _recoveryStumbleDip = 0f;
            _knockdownSideRoll = fallSideSign >= 0f ? 1f : -1f;
            _attackPhase = AttackMotionPhase.None;
            _guardState = GuardState.None;
            ClearContactClamp();
        }

        public void SetKnockdownRecoveryProgress(KnockdownRecoveryStyle style, float progress01)
        {
            _recoveryStyle = style;
            _recoveryProgress01 = Mathf.Clamp01(progress01);
            if (_recoveryProgress01 <= 0.001f)
            {
                _displayRecoveryP = 0f;
            }
            else if (activeRagdoll != null && activeRagdoll.IsActiveRagdollRunning)
            {
                // Seamless Ragdoll -> 4-Phase Tripod Get-Up handoff!
                activeRagdoll.BeginGetUpFromRagdoll();
            }
        }

        public void TriggerRecoveryStumble()
        {
            _recoveryStumbleDip = 1f;
        }

        public void CompleteKnockdownRecovery()
        {
            activeRagdoll?.DeactivateAndReset();
            _isKnockedDown = false;
            _knockdownFallProgress01 = 0f;
            _fallElapsedSeconds = 0f;
            _recoveryProgress01 = 0f;
            _displayRecoveryP = 0f;
            _recoveryStumbleDip = 0f;
            _hasFallenEndPose = false;
            _hasCapturedRagdollStartPose = false;
            ClearContactClamp();
        }

        public void ResetPoseImmediate()
        {
            activeRagdoll?.DeactivateAndReset();
            _isKnockedDown = false;
            _knockdownFallProgress01 = 0f;
            _fallElapsedSeconds = 0f;
            _fallKneeSlamEmitted = false;
            _fallBodySlamEmitted = false;
            _hasFallenEndPose = false;
            _hasCapturedRagdollStartPose = false;
            _recoveryProgress01 = 0f;
            _displayRecoveryP = 0f;
            _recoveryStumbleDip = 0f;
            _attackPhase = AttackMotionPhase.None;
            _attackPhaseProgress01 = 0f;
            _flinchStrength = 0f;
            _shudderHeadAmp = 0f;
            _shudderTorsoAmp = 0f;
            _shudderLeftArmAmp = 0f;
            _shudderRightArmAmp = 0f;
            _shudderLegsAmp = 0f;
            _stumbleStrength = 0f;
            _guardState = GuardState.None;
            _localMoveVelocity = Vector3.zero;
            _prevLocalVelocity = Vector3.zero;
            _currentPelvisPosOffset = Vector3.zero;
            _comOffset = Vector3.zero;
            _comVelocity = Vector3.zero;
            _leftFootWasAirborne = false;
            _rightFootWasAirborne = false;
            _shadowOverrideTimer = 0f;
            _shadowLeanX = 0f;
            _shadowCrouch01 = 0f;
            _shadowHighGuard = false;
            _isHitStopFrozen = false;
            _isProceduralPaused = false;
            _isHangarFlexActive = false;
            _hangarFlexElapsed = 0f;
            _hangarFlexAudioCueStage = 0;
            _leftArmSpring = default;
            _rightArmSpring = default;
            _deflectTimerLeft = 0f;
            _deflectTimerRight = 0f;
            _attackerRecoilTimerLeft = 0f;
            _attackerRecoilTimerRight = 0f;
            CancelVictoryStalk();
            ClearContactClamp();
            StopShowcaseAction();

            if (!_restPoseCaptured || _capturedPelvisRef == null) CaptureRestPose();

            foreach (var kv in _restPoses)
            {
                if (kv.Key == null) continue;
                kv.Key.localPosition = kv.Value.LocalPosition;
                kv.Key.localRotation = kv.Value.LocalRotation;
                _currentEulerOffsets[kv.Key] = Vector3.zero;
            }

            MeasureArmAndLegChainsFromRestPose();
        }

        // ------------------------------------------------------------------
        // Main Procedural LateUpdate (Core FK -> Two-Bone Leg IK + Ground Lock -> Two-Bone Arm IK + All-Phase Surface Pushout)
        // ------------------------------------------------------------------

        private void LateUpdate()
        {
            if (_isProceduralPaused || rigRefs == null) return;
            if (!_restPoseCaptured) CaptureRestPose();
            if (!_restPoseCaptured) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_isHitStopFrozen) return;

            _animTime += dt;
            if (_footstepEventCooldown > 0f) _footstepEventCooldown -= dt;

            // Decay shadow override smoothly if no fresh webcam frame arrives
            if (_shadowOverrideTimer > 0f)
            {
                _shadowOverrideTimer -= dt;
                if (_shadowOverrideTimer <= 0f)
                {
                    _shadowFrameActive = false;
                    _shadowHighGuard = false;
                    _shadowGuardOverride = GuardState.None;
                    _shadowHasContinuousHands = false;
                }
            }
            else
            {
                _shadowFrameActive = false;
                _shadowLeanX = Mathf.MoveTowards(_shadowLeanX, 0f, dt * 4f);
                _shadowCrouch01 = Mathf.MoveTowards(_shadowCrouch01, 0f, dt * 4f);
            }

            // Decay transient reactions + Wave 19 exponential per-limb shudder decay (~0.35s metallic rattle)
            _flinchStrength = Mathf.Max(0f, _flinchStrength - dt * 3.1f);
            float shudderDecay = Mathf.Exp(-7.2f * dt);
            _shudderHeadAmp = _shudderHeadAmp > 0.005f ? _shudderHeadAmp * shudderDecay : 0f;
            _shudderTorsoAmp = _shudderTorsoAmp > 0.005f ? _shudderTorsoAmp * shudderDecay : 0f;
            _shudderLeftArmAmp = _shudderLeftArmAmp > 0.005f ? _shudderLeftArmAmp * shudderDecay : 0f;
            _shudderRightArmAmp = _shudderRightArmAmp > 0.005f ? _shudderRightArmAmp * shudderDecay : 0f;
            _shudderLegsAmp = _shudderLegsAmp > 0.005f ? _shudderLegsAmp * shudderDecay : 0f;
            _stumbleStrength = Mathf.Max(0f, _stumbleStrength - dt * 2.1f);
            _recoveryStumbleDip = Mathf.Max(0f, _recoveryStumbleDip - dt * 3.0f);
            if (_deflectTimerLeft > 0f) _deflectTimerLeft = Mathf.Max(0f, _deflectTimerLeft - dt);
            if (_deflectTimerRight > 0f) _deflectTimerRight = Mathf.Max(0f, _deflectTimerRight - dt);
            if (_attackerRecoilTimerLeft > 0f)
            {
                _attackerRecoilTimerLeft = Mathf.Max(0f, _attackerRecoilTimerLeft - dt);
                if (_attackerRecoilTimerLeft <= 0f) _attackerRecoilHeavyLeft = 0f;
            }
            if (_attackerRecoilTimerRight > 0f)
            {
                _attackerRecoilTimerRight = Mathf.Max(0f, _attackerRecoilTimerRight - dt);
                if (_attackerRecoilTimerRight <= 0f) _attackerRecoilHeavyRight = 0f;
            }

            // Limb damage glitch tick
            _glitchTimer -= dt;
            if (_glitchTimer <= 0f)
            {
                _glitchTimer = UnityEngine.Random.Range(0.08f, 0.28f);
                _glitchSign = -_glitchSign;
            }

            // Integrate 1.5-ton Pelvis CoM Hydraulic Suspension spring-damper (absorbs footsteps & sudden direction changes!)
            StepCenterOfMassSuspension(dt);

            Vector3 targetPelvisPos = Vector3.zero;
            Vector3 pelvisRot = Vector3.zero;
            Vector3 spineRot = Vector3.zero;
            Vector3 chestRot = Vector3.zero;
            Vector3 neckRot = Vector3.zero;
            Vector3 headRot = Vector3.zero;

            Vector3 lShoulderFk = Vector3.zero, lUpperArmFk = Vector3.zero, lElbowFk = Vector3.zero;
            Vector3 rShoulderFk = Vector3.zero, rUpperArmFk = Vector3.zero, rElbowFk = Vector3.zero;

            Vector3 lHipFk = Vector3.zero, lThighFk = Vector3.zero, lKneeFk = Vector3.zero, lShinFk = Vector3.zero, lFootFk = Vector3.zero;
            Vector3 rHipFk = Vector3.zero, rThighFk = Vector3.zero, rKneeFk = Vector3.zero, rShinFk = Vector3.zero, rFootFk = Vector3.zero;

            bool useTwoBoneArmIK = !_isKnockedDown && _leftArmChain.Valid && _rightArmChain.Valid;
            bool useTwoBoneLegIK = !_isKnockedDown && _leftLegChain.Valid && _rightLegChain.Valid;
            bool isHangarOpenPose = false;
            float hangarToBoxingBlend = 1f;
            GuardState effectiveGuard = _guardState;
            AttackType effectiveAttack = _activeAttack;
            AttackMotionPhase effectiveAttackPhase = _attackPhase;
            float effectiveAttackProgress01 = _attackPhaseProgress01;
            bool isShowcaseMode = false;

            if (_isKnockedDown)
            {
                // Wave 20 EA UFC Active Ragdoll: let the 12-bone PhysX articulated ragdoll drive bones freely!
                if (activeRagdoll != null && activeRagdoll.IsActiveRagdollRunning)
                {
                    if (rigRefs.ReactorTurbine != null)
                    {
                        float heat01 = limbDamage != null ? limbDamage.CoreHeat01 : 0f;
                        rigRefs.ReactorTurbine.Rotate(0f, 0f, Mathf.Lerp(120f, 540f, heat01) * dt, Space.Self);
                    }
                    return;
                }

                if (_recoveryProgress01 <= 0.005f)
                {
                    _fallElapsedSeconds += dt;
                    _knockdownFallProgress01 = Mathf.Clamp01(_fallElapsedSeconds / 1.15f);
                }
                else
                {
                    // Smoothly bridge discrete rhythm taps (0.33 -> 0.67 -> 1.0) so all 4 biomechanical phases flow continuously!
                    _displayRecoveryP = Mathf.MoveTowards(_displayRecoveryP, _recoveryProgress01, dt * 1.85f);
                }
                EvaluateKnockdownAndRecoveryPose(
                    ref targetPelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                    ref lShoulderFk, ref lUpperArmFk, ref lElbowFk,
                    ref rShoulderFk, ref rUpperArmFk, ref rElbowFk,
                    ref lHipFk, ref lKneeFk, ref rHipFk, ref rKneeFk);
            }
            else if (_isVictoryStalkActive)
            {
                _victoryStalkElapsed += dt;
                EvaluateVictoryStalkCorePose(
                    dt,
                    ref targetPelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref neckRot, ref headRot,
                    out hangarToBoxingBlend);
                effectiveGuard = GuardState.None;
                effectiveAttackPhase = AttackMotionPhase.None;
                isHangarOpenPose = true;
            }
            else if (_matchPhase == GameMatchPhase.HangarInspect || _matchPhase == GameMatchPhase.PitStopRepair)
            {
                if (IsShowcaseActionActive)
                {
                    isShowcaseMode = true;
                    EvaluateVoiceShowcaseCoreAndLegs(
                        dt,
                        ref targetPelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref neckRot, ref headRot,
                        ref lHipFk, ref lThighFk, ref lKneeFk, ref lFootFk,
                        ref rHipFk, ref rThighFk, ref rKneeFk, ref rFootFk,
                        out effectiveGuard, out effectiveAttack, out effectiveAttackPhase, out effectiveAttackProgress01,
                        out hangarToBoxingBlend);
                }
                else if (_isHangarFlexActive && _matchPhase == GameMatchPhase.HangarInspect)
                {
                    isShowcaseMode = true;
                    EvaluateHangarFlexCoreAndLegs(
                        dt,
                        ref targetPelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref neckRot, ref headRot,
                        ref lHipFk, ref lThighFk, ref lKneeFk, ref lFootFk,
                        ref rHipFk, ref rThighFk, ref rKneeFk, ref rFootFk,
                        out effectiveAttack, out effectiveAttackPhase, out effectiveAttackProgress01,
                        out hangarToBoxingBlend);
                    effectiveGuard = GuardState.None;
                }
                else
                {
                    isHangarOpenPose = _shadowOverrideTimer <= 0f;
                    hangarToBoxingBlend = _shadowOverrideTimer > 0f ? 1f : 0f;
                    effectiveAttackPhase = AttackMotionPhase.None;
                    effectiveGuard = _shadowHighGuard ? GuardState.HighGuard : GuardState.None;
                    EvaluateHangarShowcaseCoreAndLegs(
                        ref targetPelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                        ref lHipFk, ref lKneeFk, ref lFootFk,
                        ref rHipFk, ref rKneeFk, ref rFootFk);

                    if (_shadowOverrideTimer > 0f && _shadowGuardOverride != GuardState.None)
                    {
                        ApplyGuardCoreAndLegOffsets(
                            _shadowGuardOverride,
                            ref targetPelvisPos, ref spineRot, ref chestRot, ref headRot,
                            ref lHipFk, ref lKneeFk, ref rHipFk, ref rKneeFk);
                    }
                }
            }
            else
            {
                // Live Combat: Core, Spine, Head & Kick FK
                EvaluateBoxingStanceCoreAndLegs(
                    dt,
                    ref targetPelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref neckRot, ref headRot,
                    ref lHipFk, ref lThighFk, ref lKneeFk, ref lFootFk,
                    ref rHipFk, ref rThighFk, ref rKneeFk, ref rFootFk);

                ApplyGuardCoreAndLegOffsets(
                    _guardState,
                    ref targetPelvisPos, ref spineRot, ref chestRot, ref headRot,
                    ref lHipFk, ref lKneeFk, ref rHipFk, ref rKneeFk);

                if (_attackPhase != AttackMotionPhase.None)
                {
                    ApplyAttackCoreAndLegOffsets(
                        _activeAttack, _attackPhase, _attackPhaseProgress01,
                        ref targetPelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                        ref lHipFk, ref lKneeFk, ref lFootFk,
                        ref rHipFk, ref rKneeFk, ref rFootFk);
                }

                ApplyFlinchAndStumbleCoreOffsets(
                    ref targetPelvisPos, ref spineRot, ref chestRot, ref headRot,
                    ref lHipFk, ref rHipFk);

                ApplyLimbDamageCoreAndLegDegradation(
                    ref targetPelvisPos, ref spineRot, ref chestRot, ref headRot,
                    ref lHipFk, ref lKneeFk, ref rHipFk, ref rKneeFk);
            }

            // Apply live Charlie-Atom 1:1 Shadowing Mode torso weave, deep floor-locked crouch & guard cleanly!
            if (!_isKnockedDown && (_shadowOverrideTimer > 0f || Mathf.Abs(_shadowLeanX) > 0.01f || _shadowCrouch01 > 0.01f))
            {
                targetPelvisPos += new Vector3(_shadowLeanX * 0.20f, -_shadowCrouch01 * 0.22f, _shadowCrouch01 * 0.04f);
                spineRot += new Vector3(_shadowCrouch01 * 18f, -_shadowLeanX * 14f, -_shadowLeanX * 24f);
                chestRot += new Vector3(_shadowCrouch01 * 8f, -_shadowLeanX * 7f, -_shadowLeanX * 11f);
                headRot += new Vector3(-_shadowCrouch01 * 12f, _shadowLeanX * 16f, _shadowLeanX * 14f);
                if (effectiveAttackPhase == AttackMotionPhase.None)
                {
                    if (_shadowGuardOverride != GuardState.None) effectiveGuard = _shadowGuardOverride;
                    else if (_shadowHighGuard) effectiveGuard = GuardState.HighGuard;
                }
            }

            // Add 1.5-ton CoM hydraulic suspension dip & inertia lag (strictly within Two-Bone Leg IK + Hard Floor Lock!)
            if (!_isKnockedDown)
            {
                targetPelvisPos += _comOffset;
                targetPelvisPos.y = Mathf.Clamp(targetPelvisPos.y, -0.26f, 0.10f);
            }

            // 1. Apply Pelvis, Spine, ChestCore, Neck, Head FIRST!
            bool fastSnap = effectiveAttackPhase == AttackMotionPhase.Active || effectiveAttackPhase == AttackMotionPhase.HitHold;
            float coreSharpness = fastSnap ? blendSharpness * 2.15f : (_flinchStrength > 0.25f ? blendSharpness * 1.55f : blendSharpness);
            float tCore = 1f - Mathf.Exp(-coreSharpness * dt);

            _currentPelvisPosOffset = Vector3.Lerp(_currentPelvisPosOffset, targetPelvisPos, tCore);
            if (rigRefs.Pelvis != null && _restPoses.TryGetValue(rigRefs.Pelvis, out var pelvisRest))
            {
                rigRefs.Pelvis.localPosition = pelvisRest.LocalPosition + _currentPelvisPosOffset;
            }

            ApplyJointRotation(rigRefs.Pelvis, pelvisRot, tCore);
            ApplyJointRotation(rigRefs.Spine, spineRot, tCore);
            ApplyJointRotation(rigRefs.ChestCore, chestRot, tCore);
            ApplyJointRotation(rigRefs.Neck, neckRot, tCore);
            ApplyJointRotation(rigRefs.Head, headRot, tCore);

            // 2. Solve Legs: Analytic Two-Bone Leg IK + 1.5-Ton Step-Slide Gait + Hard Y >= 0.000m Floor Lock!
            bool isRightLegKicking = effectiveAttackPhase != AttackMotionPhase.None && IsKickAttack(effectiveAttack);
            if (useTwoBoneLegIK)
            {
                SolveBothLegsWithGroundLockedIK(
                    dt,
                    isHangarOpenPose,
                    hangarToBoxingBlend,
                    effectiveAttack,
                    effectiveAttackPhase,
                    effectiveAttackProgress01,
                    isRightLegKicking,
                    rHipFk, rThighFk, rKneeFk, rShinFk, rFootFk,
                    tCore);
            }
            else
            {
                ApplyJointRotation(rigRefs.LeftHip, lHipFk, tCore);
                ApplyJointRotation(rigRefs.LeftThigh, lThighFk, tCore);
                ApplyJointRotation(rigRefs.LeftKnee, lKneeFk, tCore);
                ApplyJointRotation(rigRefs.LeftShin, lShinFk, tCore);
                ApplyJointRotation(rigRefs.LeftFoot, lFootFk, tCore);

                ApplyJointRotation(rigRefs.RightHip, rHipFk, tCore);
                ApplyJointRotation(rigRefs.RightThigh, rThighFk, tCore);
                ApplyJointRotation(rigRefs.RightKnee, rKneeFk, tCore);
                ApplyJointRotation(rigRefs.RightShin, rShinFk, tCore);
                ApplyJointRotation(rigRefs.RightFoot, rFootFk, tCore);
            }

            // 3. Solve Arms: Analytic Two-Bone Arm IK + Spring-Damper Self-Collision + ALL-Phase Opponent Armor Pushout!
            if (useTwoBoneArmIK)
            {
                SolveBothArmsWithIKAndCollision(
                    dt,
                    isHangarOpenPose,
                    hangarToBoxingBlend,
                    isShowcaseMode,
                    effectiveGuard,
                    effectiveAttack,
                    effectiveAttackPhase,
                    effectiveAttackProgress01);
            }
            else
            {
                ApplyJointRotation(rigRefs.LeftShoulder, lShoulderFk, tCore);
                ApplyJointRotation(rigRefs.LeftUpperArm, lUpperArmFk, tCore);
                ApplyJointRotation(rigRefs.LeftElbow, lElbowFk, tCore);
                ApplyJointRotation(rigRefs.LeftForearm, Vector3.zero, tCore);
                ApplyJointRotation(rigRefs.LeftFist, Vector3.zero, tCore);

                ApplyJointRotation(rigRefs.RightShoulder, rShoulderFk, tCore);
                ApplyJointRotation(rigRefs.RightUpperArm, rUpperArmFk, tCore);
                ApplyJointRotation(rigRefs.RightElbow, rElbowFk, tCore);
                ApplyJointRotation(rigRefs.RightForearm, Vector3.zero, tCore);
                ApplyJointRotation(rigRefs.RightFist, Vector3.zero, tCore);
            }

            // Wave 20: During initial ragdoll->tripod get-up handoff (p in 0..0.28), smoothly Slerp from the EXACT
            // captured PhysX ragdoll joint local poses into Phase 1/2 so ZERO pop or backward jerk occurs!
            if (_isKnockedDown && _hasCapturedRagdollStartPose && _recoveryProgress01 > 0.005f)
            {
                float handoffT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_displayRecoveryP / 0.28f));
                if (handoffT < 0.999f)
                {
                    if (rigRefs.Pelvis != null && _restPoses.TryGetValue(rigRefs.Pelvis, out var pRestCap))
                    {
                        Vector3 animPelvisOffset = rigRefs.Pelvis.localPosition - pRestCap.LocalPosition;
                        rigRefs.Pelvis.localPosition = pRestCap.LocalPosition + Vector3.Lerp(_ragdollCapturedPelvisLocalPos, animPelvisOffset, handoffT);
                    }
                    foreach (var kv in _ragdollCapturedLocalRots)
                    {
                        if (kv.Key != null)
                        {
                            kv.Key.localRotation = Quaternion.Slerp(kv.Value, kv.Key.localRotation, handoffT);
                        }
                    }
                }
            }

            // Wave 19: Keep ALL fallen & rising skeleton joints cleanly above steel ring deck (Y >= 0.035m)!
            if (_isKnockedDown)
            {
                EnforceKnockdownJointFloorClearance(transform.position.y + 0.035f);
            }

            // Spin reactor turbine visually
            if (rigRefs.ReactorTurbine != null)
            {
                float heat01 = limbDamage != null ? limbDamage.CoreHeat01 : 0f;
                float spinSpeed = Mathf.Lerp(180f, 720f, heat01);
                rigRefs.ReactorTurbine.Rotate(0f, 0f, spinSpeed * dt, Space.Self);
            }
        }

        // ------------------------------------------------------------------
        // Analytic Two-Bone Leg IK + 1.5-Ton Step-Slide Gait + Hard Y >= 0.000m Floor Lock
        // ------------------------------------------------------------------

        private void StepCenterOfMassSuspension(float dt)
        {
            // Lateral/forward inertial drag when starting/stopping a 1.5-ton chassis!
            Vector3 accelInput = (_localMoveVelocity - _prevLocalVelocity) / Mathf.Max(dt, 0.004f);
            _prevLocalVelocity = _localMoveVelocity;

            Vector3 inertiaForce = Vector3.ClampMagnitude(new Vector3(-accelInput.x * 0.014f, 0f, -accelInput.z * 0.014f), 0.14f);

            const float kCom = 190f;
            const float cCom = 18.5f;
            float rem = Mathf.Min(dt, 0.05f);
            while (rem > 1e-5f)
            {
                float step = Mathf.Min(rem, 0.005f);
                Vector3 acc = -kCom * _comOffset - cCom * _comVelocity + inertiaForce * 14f;
                _comVelocity += acc * step;
                _comOffset += _comVelocity * step;
                rem -= step;
            }

            _comOffset.x = Mathf.Clamp(_comOffset.x, -0.06f, 0.06f);
            _comOffset.y = Mathf.Clamp(_comOffset.y, -0.045f, 0.03f);
            _comOffset.z = Mathf.Clamp(_comOffset.z, -0.06f, 0.06f);
        }

        private void SolveBothLegsWithGroundLockedIK(
            float dt,
            bool isHangarOpenPose,
            float hangarToBoxingBlend,
            AttackType attack,
            AttackMotionPhase attackPhase,
            float attackProgress01,
            bool isRightLegKicking,
            Vector3 rHipFk, Vector3 rThighFk, Vector3 rKneeFk, Vector3 rShinFk, Vector3 rFootFk,
            float tCore)
        {
            float rootY = transform.position.y;
            float m = southpawMirror;

            // Advance 1.5-ton alternating step-slide gait cycle when moving
            Vector2 horizVel = new Vector2(_localMoveVelocity.x, _localMoveVelocity.z);
            float moveSpeed = horizVel.magnitude;
            float move01 = Mathf.Clamp01(moveSpeed / 2.6f);

            if (move01 > 0.05f)
            {
                _gaitPhase = (_gaitPhase + dt * strideFrequency * Mathf.Lerp(0.75f, 1.35f, move01)) % (Mathf.PI * 2f);
            }
            else
            {
                // Smoothly settle phase to planted double-support
                _gaitPhase = Mathf.MoveTowards(_gaitPhase, 0f, dt * 6f);
            }

            // Compute stance foot positions in fighter root space scaled cleanly to 51%-height pillar legs (zero bow-legged gap!)
            float legScale = _leftLegChain.Valid ? Mathf.Clamp((_leftLegChain.UpperLength + _leftLegChain.LowerLength) / 1.05f, 0.90f, 1.25f) : 1.0f;
            Vector3 hLeftBase = new Vector3(_leftLegChain.RestFootRootLocal.x - 0.02f, _leftLegChain.SoleHeightFromFootPivot, 0.07f * legScale);
            Vector3 hRightBase = new Vector3(_rightLegChain.RestFootRootLocal.x + 0.02f, _rightLegChain.SoleHeightFromFootPivot, -0.05f * legScale);

            Vector3 bLeftBase = new Vector3(_leftLegChain.RestFootRootLocal.x - 0.035f, _leftLegChain.SoleHeightFromFootPivot, 0.18f * legScale * m);
            Vector3 bRightBase = new Vector3(_rightLegChain.RestFootRootLocal.x + 0.045f, _rightLegChain.SoleHeightFromFootPivot, -0.16f * legScale * m);

            Vector3 leftFootLocal = Vector3.Lerp(hLeftBase, bLeftBase, hangarToBoxingBlend);
            Vector3 rightFootLocal = Vector3.Lerp(hRightBase, bRightBase, hangarToBoxingBlend);

            // Alternating step-slide gait: Left swings on [0..PI], Right swings on [PI..2*PI]
            float leftLift = 0f;
            float rightLift = 0f;
            bool leftAirborne = false;
            bool rightAirborne = false;

            if (move01 > 0.06f && !isRightLegKicking)
            {
                Vector3 strideDir = new Vector3(_localMoveVelocity.x, 0f, _localMoveVelocity.z).normalized;
                float strideLen = 0.25f * legScale * move01;

                if (_gaitPhase < Mathf.PI)
                {
                    float sub = _gaitPhase / Mathf.PI; // 0..1 Left stepping
                    // Wave 13 Heavyweight 1.5-Ton knee-drive lift (0.09..0.13m arc, strictly floor-clamped >= 0.000m!)
                    float peakLift = Mathf.Lerp(0.09f, 0.13f, move01);
                    leftLift = Mathf.Sin(sub * Mathf.PI) * peakLift;
                    leftFootLocal += strideDir * Mathf.Lerp(-strideLen * 0.45f, strideLen * 0.55f, Mathf.SmoothStep(0f, 1f, sub));
                    rightFootLocal += strideDir * Mathf.Lerp(strideLen * 0.35f, -strideLen * 0.35f, sub);
                    leftAirborne = leftLift > 0.015f;
                }
                else
                {
                    float sub = (_gaitPhase - Mathf.PI) / Mathf.PI; // 0..1 Right stepping
                    float peakLift = Mathf.Lerp(0.09f, 0.13f, move01);
                    rightLift = Mathf.Sin(sub * Mathf.PI) * peakLift;
                    rightFootLocal += strideDir * Mathf.Lerp(-strideLen * 0.45f, strideLen * 0.55f, Mathf.SmoothStep(0f, 1f, sub));
                    leftFootLocal += strideDir * Mathf.Lerp(strideLen * 0.35f, -strideLen * 0.35f, sub);
                    rightAirborne = rightLift > 0.015f;
                }
            }

            // Detect 1.5-ton heavy boot touchdown -> fire RaiseFootstepPlanted + 1.8cm Pelvis hydraulic compression dip!
            if (_leftFootWasAirborne && !leftAirborne)
            {
                OnBootStompPlanted(transform.TransformPoint(leftFootLocal), Mathf.Clamp01(0.55f + move01 * 0.45f));
            }
            if (_rightFootWasAirborne && !rightAirborne)
            {
                OnBootStompPlanted(transform.TransformPoint(rightFootLocal), Mathf.Clamp01(0.55f + move01 * 0.45f));
            }
            _leftFootWasAirborne = leftAirborne;
            _rightFootWasAirborne = rightAirborne;

            // Wave 20 Real Steel Pro Boxing Kinetic Chain Footwork Pivots (strictly Y >= rootY + SoleHeight!):
            float rightFootPivotYaw = 16f * m;
            float leftFootPivotYaw = -10f * m;
            if (attackPhase == AttackMotionPhase.Active || attackPhase == AttackMotionPhase.HitHold)
            {
                float pivotAmt = attackPhase == AttackMotionPhase.HitHold ? 1f : ExponentialSnapEaseOut(attackProgress01, 7f);
                if (attack == AttackType.RightCross || attack == AttackType.RightHook || attack == AttackType.OverdriveHaymaker)
                {
                    // 28 deg rear-heel pivot transferring torque from steel deck up into hip & fist!
                    rightFootPivotYaw -= (attack == AttackType.RightCross ? 28f : 34f) * pivotAmt;
                    rightLift = Mathf.Max(rightLift, 0.024f * pivotAmt);
                }
                else if (attack == AttackType.LeftJab)
                {
                    // Crisp lead-foot boxing micro-step (+0.07m) driving straight jab snap!
                    leftFootLocal.z += 0.07f * pivotAmt;
                    leftFootPivotYaw += 14f * pivotAmt;
                }
                else if (attack == AttackType.LeftHook)
                {
                    leftFootPivotYaw += 26f * pivotAmt;
                }
                else if (isRightLegKicking)
                {
                    // Muay Thai / K-1 38 deg standing-hip pivot turnover!
                    leftFootPivotYaw -= 38f * pivotAmt;
                }
            }

            // HARD FLOOR CLAMP on foot IK targets: strictly Y >= rootY + SoleHeight!
            Vector3 leftTargetWorld = transform.TransformPoint(new Vector3(leftFootLocal.x, _leftLegChain.SoleHeightFromFootPivot + leftLift, leftFootLocal.z));
            leftTargetWorld.y = Mathf.Max(rootY + _leftLegChain.SoleHeightFromFootPivot, leftTargetWorld.y);

            Vector3 rightTargetWorld = transform.TransformPoint(new Vector3(rightFootLocal.x, _rightLegChain.SoleHeightFromFootPivot + rightLift, rightFootLocal.z));
            rightTargetWorld.y = Mathf.Max(rootY + _rightLegChain.SoleHeightFromFootPivot, rightTargetWorld.y);

            // Knee pole hints cleanly IN FRONT (+Z) and slightly outward (±X) so knees always bend anatomically forward!
            Vector3 leftKneePoleWorld = transform.TransformPoint(new Vector3(leftFootLocal.x - 0.14f, 0.62f, leftFootLocal.z + 0.65f));
            Vector3 rightKneePoleWorld = transform.TransformPoint(new Vector3(rightFootLocal.x + 0.14f, 0.62f, rightFootLocal.z + 0.65f));

            // Solve Left Leg IK (always planted/stepping with hard floor lock)
            SolveTwoBoneLegIK(ref _leftLegChain, leftTargetWorld, leftKneePoleWorld, leftFootPivotYaw, leftLift <= 0.008f);

            // Solve Right Leg (8-substep swept OBB blocking during ALL 4 Kicks; Two-Bone Ground-Locked IK otherwise!)
            if (isRightLegKicking)
            {
                SolveRightLegKickWithSweptObbBlocking(dt, attackPhase, attackProgress01, rHipFk, rThighFk, rKneeFk, rShinFk, rFootFk, tCore);
            }
            else
            {
                _hasPrevSafeKick = false;
                SolveTwoBoneLegIK(ref _rightLegChain, rightTargetWorld, rightKneePoleWorld, rightFootPivotYaw, rightLift <= 0.008f);
            }

            // FINAL MILLIMETER HARD-FLOOR GUARDRAIL: verify actual world Renderer.bounds.min.y across standing boots!
            _lastLeftFootTargetWorld = leftTargetWorld;
            _lastLeftKneePoleWorld = leftKneePoleWorld;
            _lastLeftFootYaw = leftFootPivotYaw;
            _lastRightFootTargetWorld = rightTargetWorld;
            _lastRightKneePoleWorld = rightKneePoleWorld;
            _lastRightFootYaw = rightFootPivotYaw;
            _lastIsRightLegKicking = isRightLegKicking;
            _hasLastLegSolve = true;

            EnforceHardZeroFloorClamp(rootY, isRightLegKicking, leftTargetWorld, leftKneePoleWorld, leftFootPivotYaw, rightTargetWorld, rightKneePoleWorld, rightFootPivotYaw);
        }

        /// <summary>
        /// Wave 17 8-Substep Monotonic Front-Side Swept OBB Blocking for ALL 4 Kicks
        /// (LowLegKick, FrontPushKick, RoundhouseKick, KneeStrike): sweeps RightThigh + RightShinBoot + RightBoot
        /// outer-armor OBBs against ALL 18 opponent outer-armor OBBs, hard-locking at the last safe substep on contact!
        /// </summary>
        private void SolveRightLegKickWithSweptObbBlocking(
            float dt,
            AttackMotionPhase attackPhase,
            float attackProgress01,
            Vector3 rHipFk, Vector3 rThighFk, Vector3 rKneeFk, Vector3 rShinFk, Vector3 rFootFk,
            float tCore)
        {
            ApplyJointRotation(rigRefs.RightThigh, rThighFk, tCore);
            ApplyJointRotation(rigRefs.RightShin, rShinFk, tCore);

            if (_matchPhase != GameMatchPhase.Fighting || _opponentSolidHull == null || _ownSolidHull == null)
            {
                ApplyJointRotation(rigRefs.RightHip, rHipFk, tCore);
                ApplyJointRotation(rigRefs.RightKnee, rKneeFk, tCore);
                ApplyJointRotation(rigRefs.RightFoot, rFootFk, tCore);
                return;
            }

            Vector3 curHip = _currentEulerOffsets.TryGetValue(rigRefs.RightHip, out var ch) ? ch : Vector3.zero;
            Vector3 curKnee = _currentEulerOffsets.TryGetValue(rigRefs.RightKnee, out var ck) ? ck : Vector3.zero;
            Vector3 curFoot = _currentEulerOffsets.TryGetValue(rigRefs.RightFoot, out var cf) ? cf : Vector3.zero;

            if (!_hasPrevSafeKick)
            {
                _prevSafeKickHip = curHip;
                _prevSafeKickKnee = curKnee;
                _prevSafeKickFoot = curFoot;
                _hasPrevSafeKick = true;
            }

            Vector3 desiredHip = Vector3.Lerp(curHip, rHipFk, tCore);
            Vector3 desiredKnee = Vector3.Lerp(curKnee, rKneeFk, tCore);
            Vector3 desiredFoot = Vector3.Lerp(curFoot, rFootFk, tCore);

            // If kick already contacted opponent outer armor: hold 55ms surface compression, then smoothly recoil straight back!
            if (_strikePhysicallyBlocked && _strikeBlockedIsKick)
            {
                if (attackPhase == AttackMotionPhase.Recoil)
                {
                    float recoilT = Mathf.SmoothStep(0f, 1f, attackProgress01);
                    SetLegKickAnglesImmediate(
                        Vector3.Lerp(_lockedKickHip, Vector3.zero, recoilT),
                        Vector3.Lerp(_lockedKickKnee, new Vector3(20f, 0f, 0f), recoilT),
                        Vector3.Lerp(_lockedKickFoot, Vector3.zero, recoilT));
                }
                else
                {
                    if (_strikeBlockCompressionTimer > 0f) _strikeBlockCompressionTimer -= dt;
                    SetLegKickAnglesImmediate(_lockedKickHip, _lockedKickKnee, _lockedKickFoot);
                }
                return;
            }

            if (attackPhase == AttackMotionPhase.Active)
            {
                _opponentSolidHull.UpdateWorldObbs();
                Vector3 lastSafeHip = _prevSafeKickHip;
                Vector3 lastSafeKnee = _prevSafeKickKnee;
                Vector3 lastSafeFoot = _prevSafeKickFoot;

                const int substeps = 8;
                for (int s = 1; s <= substeps; s++)
                {
                    float t = s / (float)substeps;
                    Vector3 testHip = Vector3.Lerp(_prevSafeKickHip, desiredHip, t);
                    Vector3 testKnee = Vector3.Lerp(_prevSafeKickKnee, desiredKnee, t);
                    Vector3 testFoot = Vector3.Lerp(_prevSafeKickFoot, desiredFoot, t);
                    SetLegKickAnglesImmediate(testHip, testKnee, testFoot);

                    if (RobotSolidCollisionSolver.TestRightLegObbsAgainstHull(
                        _ownSolidHull, _opponentSolidHull,
                        out Vector3 contactPt, out Vector3 contactNormal,
                        out BodyPartId hitPart, out SolidHullRegion hitRegion, out _))
                    {
                        // HARD-LOCK AT LAST NON-PENETRATING FRONT-SIDE SUBSTEP (impossible to pass through opponent!)
                        SetLegKickAnglesImmediate(lastSafeHip, lastSafeKnee, lastSafeFoot);
                        _lockedKickHip = lastSafeHip;
                        _lockedKickKnee = lastSafeKnee;
                        _lockedKickFoot = lastSafeFoot;
                        _strikePhysicallyBlocked = true;
                        _strikeBlockedIsKick = true;
                        _strikeBlockCompressionTimer = 0.055f;
                        _ownerFighter?.NotifySolidHullStrikeContact(hitPart, hitRegion, contactPt, contactNormal, 0.14f);
                        return;
                    }

                    lastSafeHip = testHip;
                    lastSafeKnee = testKnee;
                    lastSafeFoot = testFoot;
                }

                _prevSafeKickHip = lastSafeHip;
                _prevSafeKickKnee = lastSafeKnee;
                _prevSafeKickFoot = lastSafeFoot;
                return;
            }

            SetLegKickAnglesImmediate(desiredHip, desiredKnee, desiredFoot);
            _prevSafeKickHip = desiredHip;
            _prevSafeKickKnee = desiredKnee;
            _prevSafeKickFoot = desiredFoot;
        }

        private void SetLegKickAnglesImmediate(Vector3 hipEuler, Vector3 kneeEuler, Vector3 footEuler)
        {
            ApplyJointRotation(rigRefs.RightHip, hipEuler, 1f);
            ApplyJointRotation(rigRefs.RightKnee, kneeEuler, 1f);
            ApplyJointRotation(rigRefs.RightFoot, footEuler, 1f);
        }

        private void SolveTwoBoneLegIK(
            ref LegChainRig leg,
            Vector3 footTargetWorld,
            Vector3 kneePoleWorld,
            float footYawDeg,
            bool lockFootFlatToFloor)
        {
            if (!leg.Valid) return;

            if (leg.Thigh != null && _restPoses.TryGetValue(leg.Thigh, out var tRest))
                leg.Thigh.localRotation = tRest.LocalRotation;
            if (leg.Shin != null && _restPoses.TryGetValue(leg.Shin, out var sRest))
                leg.Shin.localRotation = sRest.LocalRotation;

            Vector3 hipPos = leg.Hip.position;
            float l1 = leg.UpperLength;
            float l2 = leg.LowerLength;

            Vector3 toFoot = footTargetWorld - hipPos;
            float rawDist = toFoot.magnitude;
            float minDist = Mathf.Abs(l1 - l2) + 0.14f;
            float maxDist = (l1 + l2) * 0.996f;
            float dist = Mathf.Clamp(rawDist, minDist, maxDist);

            Vector3 dirToFoot = rawDist > 1e-5f ? (toFoot / rawDist) : Vector3.down;
            Vector3 clampedFoot = hipPos + dirToFoot * dist;

            // Bend direction projects Knee Pole perpendicular to hip->foot (points FORWARD +Z!)
            Vector3 toPole = kneePoleWorld - hipPos;
            Vector3 bendDir = toPole - dirToFoot * Vector3.Dot(toPole, dirToFoot);
            if (bendDir.sqrMagnitude < 1e-5f) bendDir = transform.forward;
            bendDir.Normalize();

            float cosHip = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
            float sinHip = Mathf.Sqrt(Mathf.Max(0f, 1f - cosHip * cosHip));

            Vector3 thighDir = (dirToFoot * cosHip + bendDir * sinHip).normalized;
            Vector3 kneeWorld = hipPos + thighDir * l1;
            Vector3 shinDir = (clampedFoot - kneeWorld).normalized;

            // Mirror of elbow: Cross(bendDir, dirToFoot) gives local +X hinge axis!
            Vector3 hingeAxis = Vector3.Cross(bendDir, dirToFoot);
            if (hingeAxis.sqrMagnitude < 1e-6f) hingeAxis = transform.right;
            hingeAxis.Normalize();

            Vector3 thighFwd = Vector3.Cross(thighDir, hingeAxis);
            if (thighFwd.sqrMagnitude < 1e-6f) thighFwd = transform.forward;
            leg.Hip.rotation = Quaternion.LookRotation(thighFwd.normalized, -thighDir) * leg.UpperRestToDown;

            Vector3 shinFwd = Vector3.Cross(shinDir, hingeAxis);
            if (shinFwd.sqrMagnitude < 1e-6f) shinFwd = thighFwd;
            leg.Knee.rotation = Quaternion.LookRotation(shinFwd.normalized, -shinDir) * leg.LowerRestToDown;

            // Lock planted boot flat & level against Y = 0 steel ring deck so toes/heels NEVER poke into floor!
            if (leg.Foot != null)
            {
                Vector3 flatHeading = Quaternion.AngleAxis(footYawDeg, Vector3.up) * transform.forward;
                flatHeading.y = 0f;
                if (flatHeading.sqrMagnitude < 1e-5f) flatHeading = Vector3.forward;
                Quaternion levelRot = Quaternion.LookRotation(flatHeading.normalized, Vector3.up);
                leg.Foot.rotation = lockFootFlatToFloor ? levelRot : Quaternion.Slerp(leg.Foot.rotation, levelRot, 0.85f);
            }
        }

        private void EnforceHardZeroFloorClamp(
            float rootY,
            bool isRightLegKicking,
            Vector3 leftTargetWorld, Vector3 leftPoleWorld, float leftYaw,
            Vector3 rightTargetWorld, Vector3 rightPoleWorld, float rightYaw)
        {
            float lowestY = float.MaxValue;

            if (_leftLegChain.BootRenderers != null)
            {
                for (int i = 0; i < _leftLegChain.BootRenderers.Length; i++)
                {
                    var r = _leftLegChain.BootRenderers[i];
                    if (r != null && r.enabled && r.bounds.min.y < lowestY)
                        lowestY = r.bounds.min.y;
                }
            }

            if (!isRightLegKicking && _rightLegChain.BootRenderers != null)
            {
                for (int i = 0; i < _rightLegChain.BootRenderers.Length; i++)
                {
                    var r = _rightLegChain.BootRenderers[i];
                    if (r != null && r.enabled && r.bounds.min.y < lowestY)
                        lowestY = r.bounds.min.y;
                }
            }

            if (lowestY < float.MaxValue)
            {
                // If any boot geometry dips even 0.5mm below Y = rootY + 0.002m, lift Pelvis & re-solve immediately!
                if (lowestY < rootY + 0.002f && rigRefs.Pelvis != null)
                {
                    float liftNeeded = (rootY + 0.003f) - lowestY;
                    rigRefs.Pelvis.position += Vector3.up * liftNeeded;
                    leftTargetWorld.y += liftNeeded;
                    SolveTwoBoneLegIK(ref _leftLegChain, leftTargetWorld, leftPoleWorld, leftYaw, true);
                    if (!isRightLegKicking)
                    {
                        rightTargetWorld.y += liftNeeded;
                        SolveTwoBoneLegIK(ref _rightLegChain, rightTargetWorld, rightPoleWorld, rightYaw, true);
                    }
                    lowestY = rootY + 0.003f;
                }
                _minStandingFootBoundsY = lowestY;
            }
        }

        private void OnBootStompPlanted(Vector3 footWorldPos, float heaviness01)
        {
            if (_footstepEventCooldown > 0f) return;
            _footstepEventCooldown = 0.14f;
            _footstepsPlantedCount++;

            // 1.5-ton hydraulic compression dip into Pelvis CoM suspension (-1.8cm peak!)
            _comVelocity.y -= 0.42f * Mathf.Lerp(0.65f, 1.15f, heaviness01);

            int fIdx = rigRefs != null ? rigRefs.FighterIndex : 0;
            CombatEvents.RaiseFootstepPlanted(fIdx, new Vector3(footWorldPos.x, transform.position.y, footWorldPos.z), heaviness01);
        }

        // ------------------------------------------------------------------
        // Two-Bone Analytic Arm IK + Twin-Cities Windups + ALL-Phase Surface Pushout
        // ------------------------------------------------------------------

        private void SolveBothArmsWithIKAndCollision(
            float dt,
            bool isHangarOpenPose,
            float hangarToBoxingBlend,
            bool isShowcaseMode,
            GuardState guard,
            AttackType attack,
            AttackMotionPhase attackPhase,
            float attackProgress01)
        {
            Transform chest = rigRefs.ChestCore != null ? rigRefs.ChestCore : transform;
            float bob = Mathf.Sin(_animTime * idleBobFrequency);
            float weave = Mathf.Cos(_animTime * idleBobFrequency * 0.5f);

            // Wave 15: Scale hand & guard offsets smoothly to heroic 2.32-2.56m boxer arm reach (1.13-1.25m),
            // live shoulder half-width (broad V-taper pecs), and chest-to-head height (zero glove-into-chest clipping!)
            float reachScale = Mathf.Clamp(RightArmTotalReach / 0.94f, 0.85f, 1.38f);
            float shoulderWidthScale = Mathf.Clamp(_restShoulderHalfWidth / 0.34f, 0.90f, 1.38f);
            float hangarHandX = Mathf.Max(0.35f * reachScale, _restShoulderHalfWidth + 0.06f);
            float openChinY = Mathf.Clamp(_restHeadAboveChestY * 0.26f, 0.09f, 0.16f);
            float highGuardY = Mathf.Clamp(_restHeadAboveChestY * 0.66f, 0.24f, 0.36f);

            // Hangar open athletic stance (or menacing Zeus Victory Stalk arms-at-sides!)
            Vector3 hLeftHand = _isVictoryStalkActive
                ? new Vector3(-hangarHandX, -0.36f * reachScale + Mathf.Sin(_gaitPhase) * 0.04f, 0.16f * reachScale + Mathf.Sin(_gaitPhase) * 0.06f)
                : new Vector3(-hangarHandX, -0.02f * reachScale + bob * 0.012f, 0.30f * reachScale);
            Vector3 hLeftPole = _isVictoryStalkActive
                ? new Vector3(-(hangarHandX + 0.12f), -0.30f * reachScale, -0.14f * reachScale)
                : new Vector3(-(hangarHandX + 0.18f), -0.34f * reachScale, -0.05f * reachScale);
            Vector3 hRightHand = _isVictoryStalkActive
                ? new Vector3(hangarHandX, -0.36f * reachScale - Mathf.Sin(_gaitPhase) * 0.04f, 0.16f * reachScale - Mathf.Sin(_gaitPhase) * 0.06f)
                : new Vector3(hangarHandX, 0.00f * reachScale - bob * 0.012f, 0.28f * reachScale);
            Vector3 hRightPole = _isVictoryStalkActive
                ? new Vector3(hangarHandX + 0.12f, -0.30f * reachScale, -0.14f * reachScale)
                : new Vector3(hangarHandX + 0.18f, -0.34f * reachScale, -0.07f * reachScale);

            // Wave 20 Real-Steel Pro Orthodox Stance (Philly-Shell / Peek-a-Boo shoulder roll, elbows tucked to ribs, rear glove guarding jaw!)
            Vector3 gLeftHand = new Vector3(-0.21f * shoulderWidthScale + weave * 0.02f, openChinY + 0.02f + bob * 0.02f, 0.41f * reachScale);
            Vector3 gLeftPole = new Vector3(-0.42f * shoulderWidthScale, -0.34f * reachScale, 0.11f * reachScale);
            Vector3 gRightHand = new Vector3(0.18f * shoulderWidthScale + weave * 0.02f, openChinY + 0.06f - bob * 0.02f, 0.35f * reachScale);
            Vector3 gRightPole = new Vector3(0.42f * shoulderWidthScale, -0.36f * reachScale, 0.08f * reachScale);

            switch (guard)
            {
                case GuardState.HighGuard:
                    // Tight protective HighGuard: both gloves locked high over jaw & temples, clearing broad pectorals cleanly!
                    gLeftHand = new Vector3(-0.14f * shoulderWidthScale, highGuardY, 0.37f * reachScale);
                    gLeftPole = new Vector3(-0.35f * shoulderWidthScale, -0.20f * reachScale, 0.20f * reachScale);
                    gRightHand = new Vector3(0.14f * shoulderWidthScale, highGuardY, 0.36f * reachScale);
                    gRightPole = new Vector3(0.35f * shoulderWidthScale, -0.20f * reachScale, 0.20f * reachScale);
                    break;
                case GuardState.LowGuard:
                    gLeftHand = new Vector3(-0.22f * shoulderWidthScale, -0.02f * reachScale, 0.38f * reachScale);
                    gLeftPole = new Vector3(-0.43f * shoulderWidthScale, -0.36f * reachScale, 0.14f * reachScale);
                    gRightHand = new Vector3(0.22f * shoulderWidthScale, -0.02f * reachScale, 0.38f * reachScale);
                    gRightPole = new Vector3(0.43f * shoulderWidthScale, -0.36f * reachScale, 0.14f * reachScale);
                    break;
                case GuardState.SlipLeft:
                    gLeftHand = new Vector3(-0.20f * shoulderWidthScale, openChinY + 0.05f, 0.38f * reachScale);
                    gRightHand = new Vector3(0.15f * shoulderWidthScale, openChinY + 0.10f, 0.36f * reachScale);
                    break;
                case GuardState.SlipRight:
                    gLeftHand = new Vector3(-0.15f * shoulderWidthScale, openChinY + 0.10f, 0.36f * reachScale);
                    gRightHand = new Vector3(0.20f * shoulderWidthScale, openChinY + 0.05f, 0.38f * reachScale);
                    break;
            }

            if (limbDamage != null && limbDamage.Vitals != null && !isHangarOpenPose && !isShowcaseMode)
            {
                float lDmg = limbDamage.Vitals.LeftArm.Damage01;
                if (lDmg > 0.50f)
                {
                    float droop = Mathf.Clamp01((lDmg - 0.50f) / 0.50f);
                    gLeftHand += new Vector3(-0.04f * droop, -0.18f * droop + 0.02f * droop * _glitchSign, -0.04f * droop);
                }
                float rDmg = limbDamage.Vitals.RightArm.Damage01;
                if (rDmg > 0.50f)
                {
                    float droop = Mathf.Clamp01((rDmg - 0.50f) / 0.50f);
                    gRightHand += new Vector3(0.04f * droop, -0.18f * droop - 0.02f * droop * _glitchSign, -0.04f * droop);
                }
            }

            if (_flinchStrength > 0.01f || _shudderLeftArmAmp > 0.01f || _shudderRightArmAmp > 0.01f)
            {
                float f = _flinchStrength * _flinchStrength;
                // Wave 19 32Hz High-Frequency Arm Metallic Rattle + 35-44 deg Struck-Arm Jolt!
                if (_shudderLeftArmAmp > 0.01f || (_flinchStrength > 0.01f && _flinchPart == BodyPartId.LeftArm))
                {
                    float a = Mathf.Max(_shudderLeftArmAmp, _flinchPart == BodyPartId.LeftArm ? f : 0f);
                    float rattleL = Mathf.Sin(_animTime * 201.06f) * a; // 32 Hz metallic rattle!
                    gLeftHand += new Vector3(-0.27f * a + rattleL * 0.045f, -0.06f * a + rattleL * 0.032f, -0.14f * a);
                    gLeftPole += new Vector3(-0.21f * a - rattleL * 0.038f, 0.07f * a, -0.12f * a);
                }
                if (_shudderRightArmAmp > 0.01f || (_flinchStrength > 0.01f && _flinchPart == BodyPartId.RightArm))
                {
                    float a = Mathf.Max(_shudderRightArmAmp, _flinchPart == BodyPartId.RightArm ? f : 0f);
                    float rattleR = Mathf.Sin(_animTime * 201.06f) * a; // 32 Hz metallic rattle!
                    gRightHand += new Vector3(0.27f * a + rattleR * 0.045f, -0.06f * a - rattleR * 0.032f, -0.14f * a);
                    gRightPole += new Vector3(0.21f * a + rattleR * 0.038f, 0.07f * a, -0.12f * a);
                }
            }

            Vector3 desiredLeftHandLocal = Vector3.Lerp(hLeftHand, gLeftHand, hangarToBoxingBlend);
            Vector3 desiredLeftPoleLocal = Vector3.Lerp(hLeftPole, gLeftPole, hangarToBoxingBlend);
            Vector3 desiredRightHandLocal = Vector3.Lerp(hRightHand, gRightHand, hangarToBoxingBlend);
            Vector3 desiredRightPoleLocal = Vector3.Lerp(hRightPole, gRightPole, hangarToBoxingBlend);

            // Capture clean non-penetrating ready guard world targets for post-block smooth recoil!
            Vector3 readyGuardLeftWorld = chest.TransformPoint(desiredLeftHandLocal);
            Vector3 readyGuardRightWorld = chest.TransformPoint(desiredRightHandLocal);

            float leftPronationDeg = -18f;
            float rightPronationDeg = 18f;

            // Wave 11 True 1:1 Continuous Atom Hand Mirroring (chest frame: 0.30..0.68m forward, waist-to-forehead height)
            // Runs whenever shadow frame provides continuous hands and no strike or explicit High/Low guard is overriding!
            bool shadowHandsControlling = _shadowFrameActive && _shadowOverrideTimer > 0f && _shadowHasContinuousHands &&
                                          attackPhase == AttackMotionPhase.None &&
                                          guard != GuardState.HighGuard && guard != GuardState.LowGuard;
            if (shadowHandsControlling)
            {
                float lx = Mathf.Clamp(_shadowLeftHandNorm.x * 0.54f, -0.58f, 0.22f);
                float ly = Mathf.Lerp(-0.22f, 0.30f, _shadowLeftHandNorm.y);
                float lz = Mathf.Lerp(0.34f, 0.68f, _shadowLeftHandExt01);

                float rx = Mathf.Clamp(_shadowRightHandNorm.x * 0.54f, -0.22f, 0.58f);
                float ry = Mathf.Lerp(-0.22f, 0.30f, _shadowRightHandNorm.y);
                float rz = Mathf.Lerp(0.34f, 0.68f, _shadowRightHandExt01);

                desiredLeftHandLocal = new Vector3(lx, ly, lz) * reachScale;
                desiredLeftPoleLocal = new Vector3(Mathf.Min(-0.40f, lx - 0.22f), ly - 0.34f, Mathf.Lerp(0.06f, 0.24f, _shadowLeftHandExt01)) * reachScale;
                leftPronationDeg = Mathf.Lerp(-16f, -72f, _shadowLeftHandExt01);

                desiredRightHandLocal = new Vector3(rx, ry, rz) * reachScale;
                desiredRightPoleLocal = new Vector3(Mathf.Max(0.40f, rx + 0.22f), ry - 0.34f, Mathf.Lerp(0.06f, 0.24f, _shadowRightHandExt01)) * reachScale;
                rightPronationDeg = Mathf.Lerp(16f, 72f, _shadowRightHandExt01);
            }

            bool leftIsPunching = false;
            bool rightIsPunching = false;
            bool hasDirectWorldTargetLeft = false;
            bool hasDirectWorldTargetRight = false;
            Vector3 directWorldHandLeft = Vector3.zero, directWorldPoleLeft = Vector3.zero;
            Vector3 directWorldHandRight = Vector3.zero, directWorldPoleRight = Vector3.zero;

            if (attackPhase != AttackMotionPhase.None)
            {
                ComputeAttackArmTargets(
                    chest,
                    attack,
                    attackPhase,
                    attackProgress01,
                    isShowcaseMode,
                    reachScale,
                    ref desiredLeftHandLocal, ref desiredLeftPoleLocal, ref leftPronationDeg,
                    ref desiredRightHandLocal, ref desiredRightPoleLocal, ref rightPronationDeg,
                    out leftIsPunching, out rightIsPunching,
                    out hasDirectWorldTargetLeft, out directWorldHandLeft, out directWorldPoleLeft,
                    out hasDirectWorldTargetRight, out directWorldHandRight, out directWorldPoleRight);
            }

            if (_leftArmSpring.TestInwardPushTimer > 0f)
            {
                _leftArmSpring.TestInwardPushTimer -= dt;
                desiredLeftHandLocal = new Vector3(0.02f, 0.04f, 0.04f);
                hasDirectWorldTargetLeft = false;
            }
            if (_rightArmSpring.TestInwardPushTimer > 0f)
            {
                _rightArmSpring.TestInwardPushTimer -= dt;
                desiredRightHandLocal = new Vector3(-0.02f, 0.04f, 0.04f);
                hasDirectWorldTargetRight = false;
            }

            // Wave 13 Close-Range Smothered Punch Tangential Wrap + Newton's 3rd Law Attacker Impact Recoil
            if (_deflectTimerLeft > 0f)
            {
                float env = Mathf.SmoothStep(0f, 1f, _deflectTimerLeft / 0.24f) * _deflectIntensityLeft;
                Vector3 deflectOffset = new Vector3(_deflectSideLeft * 0.24f * env, 0.05f * env, -0.08f * env) * reachScale;
                desiredLeftHandLocal += deflectOffset;
                desiredLeftPoleLocal += new Vector3(_deflectSideLeft * 0.14f * env, 0.04f * env, 0f) * reachScale;
                if (hasDirectWorldTargetLeft) directWorldHandLeft += chest.TransformVector(deflectOffset);
            }
            if (_deflectTimerRight > 0f)
            {
                float env = Mathf.SmoothStep(0f, 1f, _deflectTimerRight / 0.24f) * _deflectIntensityRight;
                Vector3 deflectOffset = new Vector3(_deflectSideRight * 0.24f * env, 0.05f * env, -0.08f * env) * reachScale;
                desiredRightHandLocal += deflectOffset;
                desiredRightPoleLocal += new Vector3(_deflectSideRight * 0.14f * env, 0.04f * env, 0f) * reachScale;
                if (hasDirectWorldTargetRight) directWorldHandRight += chest.TransformVector(deflectOffset);
            }
            if (_attackerRecoilTimerLeft > 0f)
            {
                float env = (_attackerRecoilTimerLeft / 0.17f);
                float shudder = Mathf.Sin(_animTime * 226f) * 0.012f * env * _attackerRecoilHeavyLeft;
                Vector3 recoilOffset = new Vector3(shudder, shudder * 0.5f, -Mathf.Lerp(0.05f, 0.09f, _attackerRecoilHeavyLeft) * env);
                desiredLeftHandLocal += recoilOffset;
                if (hasDirectWorldTargetLeft) directWorldHandLeft += chest.TransformVector(recoilOffset);
            }
            if (_attackerRecoilTimerRight > 0f)
            {
                float env = (_attackerRecoilTimerRight / 0.17f);
                float shudder = Mathf.Sin(_animTime * 226f) * 0.012f * env * _attackerRecoilHeavyRight;
                Vector3 recoilOffset = new Vector3(shudder, shudder * 0.5f, -Mathf.Lerp(0.05f, 0.09f, _attackerRecoilHeavyRight) * env);
                desiredRightHandLocal += recoilOffset;
                if (hasDirectWorldTargetRight) directWorldHandRight += chest.TransformVector(recoilOffset);
            }

            bool leftInstantStrike = leftIsPunching &&
                (attackPhase == AttackMotionPhase.Active || attackPhase == AttackMotionPhase.HitHold ||
                 (attackPhase == AttackMotionPhase.Recoil && attackProgress01 < 0.25f));
            bool rightInstantStrike = rightIsPunching &&
                (attackPhase == AttackMotionPhase.Active || attackPhase == AttackMotionPhase.HitHold ||
                 (attackPhase == AttackMotionPhase.Recoil && attackProgress01 < 0.25f));

            Vector3 leftHandWorld;
            Vector3 leftPoleWorld;
            if (hasDirectWorldTargetLeft && leftInstantStrike)
            {
                leftHandWorld = directWorldHandLeft;
                leftPoleWorld = directWorldPoleLeft;
                _leftArmSpring.HandTargetChestLocal = chest.InverseTransformPoint(leftHandWorld);
                _leftArmSpring.PoleTargetChestLocal = chest.InverseTransformPoint(leftPoleWorld);
                _leftArmSpring.TargetInitialized = true;
            }
            else
            {
                Vector3 targetL = hasDirectWorldTargetLeft ? chest.InverseTransformPoint(directWorldHandLeft) : desiredLeftHandLocal;
                Vector3 poleL = hasDirectWorldTargetLeft ? chest.InverseTransformPoint(directWorldPoleLeft) : desiredLeftPoleLocal;
                leftHandWorld = BlendAndConvertTarget(chest, ref _leftArmSpring, targetL, poleL, leftInstantStrike ? 120f : 24f, dt, out leftPoleWorld);
            }

            Vector3 rightHandWorld;
            Vector3 rightPoleWorld;
            if (hasDirectWorldTargetRight && rightInstantStrike)
            {
                rightHandWorld = directWorldHandRight;
                rightPoleWorld = directWorldPoleRight;
                _rightArmSpring.HandTargetChestLocal = chest.InverseTransformPoint(rightHandWorld);
                _rightArmSpring.PoleTargetChestLocal = chest.InverseTransformPoint(rightPoleWorld);
                _rightArmSpring.TargetInitialized = true;
            }
            else
            {
                Vector3 targetR = hasDirectWorldTargetRight ? chest.InverseTransformPoint(directWorldHandRight) : desiredRightHandLocal;
                Vector3 poleR = hasDirectWorldTargetRight ? chest.InverseTransformPoint(directWorldPoleRight) : desiredRightPoleLocal;
                rightHandWorld = BlendAndConvertTarget(chest, ref _rightArmSpring, targetR, poleR, rightInstantStrike ? 120f : 24f, dt, out rightPoleWorld);
            }

            // Wave 17 Post-Contact Compression Hold & Clean Guard Recoil:
            // Once a punch physically contacts opponent outer armor, hold strictly on the front surface during
            // HitHold and smoothly recoil straight back to ready guard (NEVER re-extending toward deep apexWorld!).
            if (_hasContactClamp)
            {
                if (attackPhase == AttackMotionPhase.Recoil)
                {
                    float recoilT = Mathf.SmoothStep(0f, 1f, attackProgress01);
                    if (_contactClampIsLeftArm)
                        leftHandWorld = Vector3.Lerp(_contactClampGloveWorld, readyGuardLeftWorld, recoilT);
                    else
                        rightHandWorld = Vector3.Lerp(_contactClampGloveWorld, readyGuardRightWorld, recoilT);

                    if (attackProgress01 >= 0.98f) _hasContactClamp = false;
                }
                else if (attackPhase == AttackMotionPhase.HitHold || attackPhase == AttackMotionPhase.Active)
                {
                    if (_contactClampIsLeftArm)
                        leftHandWorld = _contactClampGloveWorld;
                    else
                        rightHandWorld = _contactClampGloveWorld;
                }
                else
                {
                    _hasContactClamp = false;
                }
            }

            // Solve both arms + continuous self-collision bounce + ALL-PHASE opponent armor pushout!
            SolveSingleArmWithCollisionPushout(
                chest,
                ref _leftArmChain,
                ref _leftArmSpring,
                isLeft: true,
                isActiveStrikeSwing: leftIsPunching && attackPhase == AttackMotionPhase.Active,
                targetGloveWorld: leftHandWorld,
                poleWorld: leftPoleWorld,
                pronationDeg: leftPronationDeg,
                dt: dt);

            SolveSingleArmWithCollisionPushout(
                chest,
                ref _rightArmChain,
                ref _rightArmSpring,
                isLeft: false,
                isActiveStrikeSwing: rightIsPunching && attackPhase == AttackMotionPhase.Active,
                targetGloveWorld: rightHandWorld,
                poleWorld: rightPoleWorld,
                pronationDeg: rightPronationDeg,
                dt: dt);

            // Capture exact post-IK, post-collision-pushout world fist centers for Atom Shadow telemetry
            if (_leftArmChain.Valid)
            {
                _liveShadowLeftHandWorld = _leftArmChain.GloveVolume != null
                    ? _leftArmChain.GloveVolume.WorldCenter
                    : _leftArmChain.Fist.TransformPoint(_leftArmChain.GloveLocalCenter);
            }
            if (_rightArmChain.Valid)
            {
                _liveShadowRightHandWorld = _rightArmChain.GloveVolume != null
                    ? _rightArmChain.GloveVolume.WorldCenter
                    : _rightArmChain.Fist.TransformPoint(_rightArmChain.GloveLocalCenter);
            }
        }

        private void ComputeAttackArmTargets(
            Transform chest,
            AttackType attack,
            AttackMotionPhase phase,
            float progress01,
            bool isShowcaseMode,
            float reachScale,
            ref Vector3 leftHandLocal, ref Vector3 leftPoleLocal, ref float leftPronation,
            ref Vector3 rightHandLocal, ref Vector3 rightPoleLocal, ref float rightPronation,
            out bool leftIsPunching, out bool rightIsPunching,
            out bool hasDirectWorldLeft, out Vector3 directWorldHandLeft, out Vector3 directWorldPoleLeft,
            out bool hasDirectWorldRight, out Vector3 directWorldHandRight, out Vector3 directWorldPoleRight)
        {
            leftIsPunching = false;
            rightIsPunching = false;
            hasDirectWorldLeft = false;
            hasDirectWorldRight = false;
            directWorldHandLeft = Vector3.zero;
            directWorldPoleLeft = Vector3.zero;
            directWorldHandRight = Vector3.zero;
            directWorldPoleRight = Vector3.zero;

            float windup = 0f;
            float snap = 0f;
            // Subtle high-pressure hydraulic hitch tremor during late Twin-Cities heavy windup!
            float heavyTremor = 0f;

            switch (phase)
            {
                case AttackMotionPhase.Telegraph:
                    windup = Mathf.SmoothStep(0f, 1f, progress01);
                    if (progress01 > 0.62f && IsHeavyWindupAttack(attack))
                    {
                        heavyTremor = Mathf.Sin(_animTime * 55f) * 0.012f * (progress01 - 0.62f);
                    }
                    break;
                case AttackMotionPhase.Active:
                    snap = ExponentialSnapEaseOut(progress01, 9.2f);
                    windup = 1f - snap;
                    break;
                case AttackMotionPhase.HitHold:
                    snap = 1f;
                    break;
                case AttackMotionPhase.Recoil:
                    float recoilT = Mathf.Clamp01((progress01 - 0.08f) / 0.92f);
                    snap = 1f - Mathf.SmoothStep(0f, 1f, recoilT);
                    break;
            }

            Vector3 tightLeftGuardHand = new Vector3(-0.15f, 0.20f, 0.34f) * reachScale;
            Vector3 tightLeftGuardPole = new Vector3(-0.38f, -0.26f, 0.14f) * reachScale;
            Vector3 tightRightGuardHand = new Vector3(0.15f, 0.20f, 0.33f) * reachScale;
            Vector3 tightRightGuardPole = new Vector3(0.38f, -0.26f, 0.14f) * reachScale;

            Vector3 chestPos = chest.position;
            Vector3 fFwd = transform.forward;
            Vector3 fRight = transform.right;
            Vector3 fUp = Vector3.up;

            switch (attack)
            {
                case AttackType.LeftJab:
                {
                    leftIsPunching = true;
                    rightHandLocal = tightRightGuardHand;
                    rightPoleLocal = tightRightGuardPole;

                    Vector3 chamberWorld = chest.TransformPoint(new Vector3(-0.22f, 0.17f, 0.26f) * reachScale);
                    Vector3 apexWorld = ComputeStraightPunchApexWorld(_leftArmChain, isShowcaseMode, BodyPartId.Head, 1.04f);
                    Vector3 guardPoleWorld = chest.TransformPoint(leftPoleLocal);
                    Vector3 snapPoleWorld = chestPos + (-fRight * 0.50f - fUp * 0.22f + fFwd * 0.28f) * reachScale;

                    hasDirectWorldLeft = true;
                    directWorldHandLeft = phase == AttackMotionPhase.Telegraph
                        ? Vector3.Lerp(chest.TransformPoint(leftHandLocal), chamberWorld, windup)
                        : Vector3.Lerp(chamberWorld, apexWorld, snap);
                    directWorldPoleLeft = Vector3.Lerp(guardPoleWorld, snapPoleWorld, snap);
                    leftPronation = Mathf.Lerp(-18f, -92f, snap);
                    break;
                }

                case AttackType.RightCross:
                {
                    rightIsPunching = true;
                    leftHandLocal = tightLeftGuardHand;
                    leftPoleLocal = tightLeftGuardPole;

                    Vector3 chamberWorld = chest.TransformPoint(new Vector3(0.28f, 0.16f, 0.20f) * reachScale);
                    Vector3 apexWorld = ComputeStraightPunchApexWorld(_rightArmChain, isShowcaseMode, BodyPartId.Head, 1.04f);
                    Vector3 guardPoleWorld = chest.TransformPoint(rightPoleLocal);
                    Vector3 snapPoleWorld = chestPos + (fRight * 0.52f - fUp * 0.20f + fFwd * 0.26f) * reachScale;

                    hasDirectWorldRight = true;
                    directWorldHandRight = phase == AttackMotionPhase.Telegraph
                        ? Vector3.Lerp(chest.TransformPoint(rightHandLocal), chamberWorld, windup)
                        : Vector3.Lerp(chamberWorld, apexWorld, snap);
                    directWorldPoleRight = Vector3.Lerp(guardPoleWorld, snapPoleWorld, snap);
                    rightPronation = Mathf.Lerp(18f, 94f, snap);
                    break;
                }

                case AttackType.LeftHook:
                {
                    leftIsPunching = true;
                    rightHandLocal = tightRightGuardHand;
                    rightPoleLocal = tightRightGuardPole;

                    float d90 = Mathf.Sqrt(_leftArmChain.UpperLength * _leftArmChain.UpperLength +
                                           _leftArmChain.LowerLength * _leftArmChain.LowerLength) * 1.01f;
                    Vector3 shoulderW = _leftArmChain.Shoulder.position;

                    Vector3 chamberWorld = chestPos + (-fRight * 0.54f + fUp * 0.16f + fFwd * 0.24f) * reachScale;
                    Vector3 rawApex = chestPos + (fRight * 0.08f + fUp * 0.18f + fFwd * 0.56f) * reachScale;
                    Vector3 toApex = rawApex - shoulderW;
                    Vector3 apexWorld = shoulderW + (toApex.sqrMagnitude > 1e-5f ? toApex.normalized : fFwd) * d90;
                    Vector3 midArcWorld = chestPos + (-fRight * 0.26f + fUp * 0.18f + fFwd * 0.62f) * reachScale;
                    Vector3 hookPoleWorld = chestPos + (-fRight * 0.82f + fUp * 0.15f + fFwd * 0.22f) * reachScale;

                    hasDirectWorldLeft = true;
                    if (phase == AttackMotionPhase.Telegraph)
                    {
                        directWorldHandLeft = Vector3.Lerp(chest.TransformPoint(leftHandLocal), chamberWorld, windup);
                        directWorldPoleLeft = Vector3.Lerp(chest.TransformPoint(leftPoleLocal), hookPoleWorld, windup);
                    }
                    else
                    {
                        directWorldHandLeft = EvaluateQuadraticBezier(chamberWorld, midArcWorld, apexWorld, snap);
                        directWorldPoleLeft = Vector3.Lerp(chest.TransformPoint(leftPoleLocal), hookPoleWorld, Mathf.Clamp01(snap * 1.4f));
                    }
                    leftPronation = Mathf.Lerp(-15f, -72f, snap);
                    break;
                }

                case AttackType.RightHook:
                {
                    // Twin-Cities deep rear-shoulder pull-back coil -> thunderous ~90 deg Right Hook!
                    rightIsPunching = true;
                    leftHandLocal = tightLeftGuardHand;
                    leftPoleLocal = tightLeftGuardPole;

                    float d90 = Mathf.Sqrt(_rightArmChain.UpperLength * _rightArmChain.UpperLength +
                                           _rightArmChain.LowerLength * _rightArmChain.LowerLength) * 1.01f;
                    Vector3 shoulderW = _rightArmChain.Shoulder.position;

                    Vector3 chamberWorld = chestPos + (fRight * (0.66f + heavyTremor) + fUp * 0.14f - fFwd * 0.06f) * reachScale;
                    Vector3 rawApex = chestPos + (-fRight * 0.08f + fUp * 0.18f + fFwd * 0.56f) * reachScale;
                    Vector3 toApex = rawApex - shoulderW;
                    Vector3 apexWorld = shoulderW + (toApex.sqrMagnitude > 1e-5f ? toApex.normalized : fFwd) * d90;
                    Vector3 midArcWorld = chestPos + (fRight * 0.30f + fUp * 0.18f + fFwd * 0.62f) * reachScale;
                    Vector3 hookPoleWorld = chestPos + (fRight * 0.84f + fUp * 0.14f + fFwd * 0.18f) * reachScale;

                    hasDirectWorldRight = true;
                    if (phase == AttackMotionPhase.Telegraph)
                    {
                        directWorldHandRight = Vector3.Lerp(chest.TransformPoint(rightHandLocal), chamberWorld, windup);
                        directWorldPoleRight = Vector3.Lerp(chest.TransformPoint(rightPoleLocal), hookPoleWorld, windup);
                    }
                    else
                    {
                        directWorldHandRight = EvaluateQuadraticBezier(chamberWorld, midArcWorld, apexWorld, snap);
                        directWorldPoleRight = Vector3.Lerp(chest.TransformPoint(rightPoleLocal), hookPoleWorld, Mathf.Clamp01(snap * 1.4f));
                    }
                    rightPronation = Mathf.Lerp(15f, 72f, snap);
                    break;
                }

                case AttackType.Uppercut:
                {
                    // Twin-Cities deep shoulder-hitch drop -> devastating vertical piston launch!
                    rightIsPunching = true;
                    leftHandLocal = tightLeftGuardHand;
                    leftPoleLocal = tightLeftGuardPole;

                    Vector3 chamberWorld = chestPos + (fRight * (0.40f + heavyTremor) - fUp * 0.34f + fFwd * 0.16f) * reachScale;
                    Vector3 midArcWorld = chestPos + (fRight * 0.14f - fUp * 0.04f + fFwd * 0.56f) * reachScale;
                    Vector3 apexWorld = chestPos + (fRight * 0.02f + fUp * 0.34f + fFwd * 0.60f) * reachScale;
                    Vector3 upperPoleWorld = chestPos + (fRight * 0.24f - fUp * 0.60f + fFwd * 0.20f) * reachScale;

                    hasDirectWorldRight = true;
                    if (phase == AttackMotionPhase.Telegraph)
                    {
                        directWorldHandRight = Vector3.Lerp(chest.TransformPoint(rightHandLocal), chamberWorld, windup);
                        directWorldPoleRight = Vector3.Lerp(chest.TransformPoint(rightPoleLocal), upperPoleWorld, windup);
                    }
                    else
                    {
                        directWorldHandRight = EvaluateQuadraticBezier(chamberWorld, midArcWorld, apexWorld, snap);
                        directWorldPoleRight = Vector3.Lerp(chest.TransformPoint(rightPoleLocal), upperPoleWorld, snap);
                    }
                    rightPronation = Mathf.Lerp(15f, -75f, snap);
                    break;
                }

                case AttackType.BodyRip:
                {
                    // Twin-Cities deep low-shoulder pull-back -> brutal levered torso rip!
                    leftIsPunching = true;
                    rightHandLocal = tightRightGuardHand;
                    rightPoleLocal = tightRightGuardPole;

                    Vector3 chamberWorld = chestPos + (-fRight * (0.56f + heavyTremor) - fUp * 0.22f + fFwd * 0.10f) * reachScale;
                    Vector3 midArcWorld = chestPos + (-fRight * 0.30f - fUp * 0.12f + fFwd * 0.54f) * reachScale;
                    Vector3 apexWorld = chestPos + (fRight * 0.06f - fUp * 0.04f + fFwd * 0.60f) * reachScale;
                    Vector3 bodyPoleWorld = chestPos + (-fRight * 0.60f - fUp * 0.36f + fFwd * 0.14f) * reachScale;

                    hasDirectWorldLeft = true;
                    if (phase == AttackMotionPhase.Telegraph)
                    {
                        directWorldHandLeft = Vector3.Lerp(chest.TransformPoint(leftHandLocal), chamberWorld, windup);
                        directWorldPoleLeft = Vector3.Lerp(chest.TransformPoint(leftPoleLocal), bodyPoleWorld, windup);
                    }
                    else
                    {
                        directWorldHandLeft = EvaluateQuadraticBezier(chamberWorld, midArcWorld, apexWorld, snap);
                        directWorldPoleLeft = Vector3.Lerp(chest.TransformPoint(leftPoleLocal), bodyPoleWorld, snap);
                    }
                    leftPronation = Mathf.Lerp(-18f, 22f, snap);
                    break;
                }

                case AttackType.OverdriveHaymaker:
                {
                    // Full 480ms Twin-Cities colossal rear-shoulder hitch -> catastrophic full-extension smash!
                    rightIsPunching = true;
                    leftHandLocal = tightLeftGuardHand;
                    leftPoleLocal = tightLeftGuardPole;

                    Vector3 chamberWorld = chestPos + (fRight * (0.76f + heavyTremor) + fUp * 0.08f - fFwd * 0.18f) * reachScale;
                    Vector3 apexWorld = ComputeStraightPunchApexWorld(_rightArmChain, isShowcaseMode, BodyPartId.Head, 1.05f);
                    Vector3 midArcWorld = Vector3.Lerp(chamberWorld, apexWorld, 0.50f) + (fRight * 0.26f + fUp * 0.04f + fFwd * 0.18f) * reachScale;
                    Vector3 hayPoleWorld = chestPos + (fRight * 0.78f + fUp * 0.04f + fFwd * 0.16f) * reachScale;

                    hasDirectWorldRight = true;
                    if (phase == AttackMotionPhase.Telegraph)
                    {
                        directWorldHandRight = Vector3.Lerp(chest.TransformPoint(rightHandLocal), chamberWorld, windup);
                        directWorldPoleRight = Vector3.Lerp(chest.TransformPoint(rightPoleLocal), hayPoleWorld, windup);
                    }
                    else
                    {
                        float odSnap = phase == AttackMotionPhase.Active ? ExponentialSnapEaseOut(progress01, 10.5f) : snap;
                        directWorldHandRight = EvaluateQuadraticBezier(chamberWorld, midArcWorld, apexWorld, odSnap);
                        directWorldPoleRight = Vector3.Lerp(chest.TransformPoint(rightPoleLocal), hayPoleWorld, odSnap);
                    }
                    rightPronation = Mathf.Lerp(15f, 100f, snap);
                    break;
                }

                case AttackType.LowLegKick:
                case AttackType.RoundhouseKick:
                    leftHandLocal = tightLeftGuardHand;
                    leftPoleLocal = tightLeftGuardPole;
                    rightHandLocal = Vector3.Lerp(tightRightGuardHand, new Vector3(0.52f, -0.14f, -0.06f) * reachScale, snap);
                    rightPoleLocal = new Vector3(0.58f, -0.26f, -0.14f) * reachScale;
                    break;

                case AttackType.FrontPushKick:
                    leftHandLocal = tightLeftGuardHand;
                    leftPoleLocal = tightLeftGuardPole;
                    rightHandLocal = tightRightGuardHand;
                    rightPoleLocal = tightRightGuardPole;
                    break;

                case AttackType.KneeStrike:
                    Vector3 reachL = new Vector3(-0.22f, 0.24f, 0.56f) * reachScale;
                    Vector3 pullL = new Vector3(-0.24f, -0.06f, 0.34f) * reachScale;
                    Vector3 reachR = new Vector3(0.22f, 0.24f, 0.56f) * reachScale;
                    Vector3 pullR = new Vector3(0.24f, -0.06f, 0.34f) * reachScale;
                    leftHandLocal = phase == AttackMotionPhase.Telegraph
                        ? Vector3.Lerp(leftHandLocal, reachL, windup)
                        : Vector3.Lerp(reachL, pullL, snap);
                    rightHandLocal = phase == AttackMotionPhase.Telegraph
                        ? Vector3.Lerp(rightHandLocal, reachR, windup)
                        : Vector3.Lerp(reachR, pullR, snap);
                    break;
            }
        }

        private Vector3 ComputeStraightPunchApexWorld(
            ArmChainRig arm,
            bool isShowcaseMode,
            BodyPartId aimPart,
            float extensionRatio)
        {
            Vector3 shoulderWorld = arm.Shoulder.position;
            float targetReach = (arm.UpperLength + arm.LowerLength) * extensionRatio;

            Vector3 aimDirWorld;
            if (!isShowcaseMode && _hasLiveAimTarget)
            {
                Vector3 toAim = _liveAimTargetWorld - shoulderWorld;
                if (toAim.sqrMagnitude > 1e-4f && Vector3.Dot(toAim.normalized, transform.forward) > 0.35f)
                {
                    aimDirWorld = toAim.normalized;
                }
                else
                {
                    aimDirWorld = (transform.forward + Vector3.up * 0.04f).normalized;
                }
            }
            else
            {
                aimDirWorld = (transform.forward + Vector3.up * (aimPart == BodyPartId.Head ? 0.05f : -0.04f)).normalized;
            }

            return shoulderWorld + aimDirWorld * targetReach;
        }

        private Vector3 BlendAndConvertTarget(
            Transform chest,
            ref ArmSpringState state,
            Vector3 desiredHandLocal,
            Vector3 desiredPoleLocal,
            float blendRate,
            float dt,
            out Vector3 poleWorld)
        {
            if (!state.TargetInitialized)
            {
                state.HandTargetChestLocal = desiredHandLocal;
                state.PoleTargetChestLocal = desiredPoleLocal;
                state.TargetInitialized = true;
            }
            else
            {
                float alpha = 1f - Mathf.Exp(-blendRate * dt);
                state.HandTargetChestLocal = Vector3.Lerp(state.HandTargetChestLocal, desiredHandLocal, alpha);
                state.PoleTargetChestLocal = Vector3.Lerp(state.PoleTargetChestLocal, desiredPoleLocal, alpha);
            }

            poleWorld = chest.TransformPoint(state.PoleTargetChestLocal);
            return chest.TransformPoint(state.HandTargetChestLocal);
        }

        /// <summary>
        /// Wave 5 Zero-Clipping Post-IK Arm Solver:
        /// 1. Steps spring-damper self-collision ODE (k=900, zeta=0.35)
        /// 2. Solves Two-Bone Analytic Arm IK
        /// 3. Tests glove + forearm + elbow spheres against OWN SelfCollisionCapsules (spring-damper bounce)
        /// 4. Tests glove + forearm spheres against ALL OPPONENT SelfCollisionCapsules AND BodyPartHitbox
        ///    torso/head/shoulder colliders across EVERY phase (Active, HitHold, Recoil, Idle, Guard),
        ///    clamping flush at surfacePoint + normal * gloveRadius so NO glove ever sinks inside opponent armor!
        /// </summary>
        private void SolveSingleArmWithCollisionPushout(
            Transform chest,
            ref ArmChainRig arm,
            ref ArmSpringState spring,
            bool isLeft,
            bool isActiveStrikeSwing,
            Vector3 targetGloveWorld,
            Vector3 poleWorld,
            float pronationDeg,
            float dt)
        {
            if (!arm.Valid) return;

            // 1. Sub-step spring-damper bounce ODE (k = 900, zeta = 0.35)
            float k = Mathf.Max(50f, selfCollisionSpringK);
            float omega = Mathf.Sqrt(k);
            float c = 2f * Mathf.Clamp(selfCollisionDampingZeta, 0.1f, 1.0f) * omega;

            float rem = Mathf.Min(dt, 0.05f);
            while (rem > 1e-5f)
            {
                float step = Mathf.Min(rem, 0.004f);
                Vector3 acc = -k * spring.OffsetChestLocal - c * spring.VelocityChestLocal;
                spring.VelocityChestLocal += acc * step;
                spring.OffsetChestLocal += spring.VelocityChestLocal * step;
                rem -= step;
            }

            if (spring.OffsetChestLocal.sqrMagnitude > 0.25f * 0.25f)
            {
                spring.OffsetChestLocal = spring.OffsetChestLocal.normalized * 0.25f;
            }

            Vector3 springWorldOffset = chest.TransformVector(spring.OffsetChestLocal);
            Vector3 solvedTargetWorld = targetGloveWorld + springWorldOffset;
            Vector3 solvedPoleWorld = poleWorld + springWorldOffset * 0.65f;

            // 2. Wave 17 8-Substep Monotonic Front-Side Swept OBB Blocking for ALL 7 Punches!
            //    Sweeps from previous-frame verified safe hand position -> desired target in 8 micro-steps,
            //    testing Glove + Forearm + UpperArm exact outer-armor OBBs against ALL 18 opponent OBBs via 3D SAT!
            //    Hard-locks at the LAST NON-PENETRATING FRONT-SIDE SUBSTEP (zero tunneling, zero back-side pop-through!).
            Vector3 finalHandWorld = solvedTargetWorld;
            Vector3 finalPoleWorld = solvedPoleWorld;
            float elbowAngleDeg = 90f;

            if (isActiveStrikeSwing && _matchPhase == GameMatchPhase.Fighting && _opponentSolidHull != null && _ownSolidHull != null)
            {
                _opponentSolidHull.UpdateWorldObbs();
                float gloveRadius = arm.GloveVolume != null ? arm.GloveVolume.WorldRadius : arm.GloveRadius;

                if (_strikePhysicallyBlocked && !_strikeBlockedIsKick && _strikeBlockedIsLeftArm == isLeft)
                {
                    if (_strikeBlockCompressionTimer > 0f)
                    {
                        _strikeBlockCompressionTimer -= dt;
                    }
                    else
                    {
                        // Smooth elastic rebound backward off steel once 55ms surface compression finishes
                        _contactClampGloveWorld -= transform.forward * (1.35f * dt);
                    }
                    finalHandWorld = _contactClampGloveWorld;
                    SolveTwoBoneArmIK(ref arm, finalHandWorld, finalPoleWorld, pronationDeg, out elbowAngleDeg);
                }
                else
                {
                    Vector3 prevSafeHand = isLeft
                        ? (_hasPrevSafeLeft ? _prevSafeHandWorldLeft : (arm.GloveVolume != null ? arm.GloveVolume.WorldCenter : arm.Fist.TransformPoint(arm.GloveLocalCenter)))
                        : (_hasPrevSafeRight ? _prevSafeHandWorldRight : (arm.GloveVolume != null ? arm.GloveVolume.WorldCenter : arm.Fist.TransformPoint(arm.GloveLocalCenter)));
                    Vector3 prevSafePole = isLeft
                        ? (_hasPrevSafeLeft ? _prevSafePoleWorldLeft : solvedPoleWorld)
                        : (_hasPrevSafeRight ? _prevSafePoleWorldRight : solvedPoleWorld);

                    Vector3 lastSafeHand = prevSafeHand;
                    Vector3 lastSafePole = prevSafePole;
                    bool hitDuringSweep = false;

                    const int substeps = 8;
                    for (int s = 1; s <= substeps; s++)
                    {
                        float t = s / (float)substeps;
                        Vector3 testHand = Vector3.Lerp(prevSafeHand, solvedTargetWorld, t);
                        Vector3 testPole = Vector3.Lerp(prevSafePole, solvedPoleWorld, t);
                        SolveTwoBoneArmIK(ref arm, testHand, testPole, pronationDeg, out elbowAngleDeg);

                        if (RobotSolidCollisionSolver.TestArmObbsAgainstHull(
                            _ownSolidHull, isLeft, _opponentSolidHull,
                            out Vector3 contactPt, out Vector3 contactNormal,
                            out BodyPartId hitPart, out SolidHullRegion hitRegion, out float penDepth))
                        {
                            // HARD-LOCK AT LAST NON-PENETRATING FRONT-SIDE SUBSTEP!
                            // If already touching at substep 1 (ultra-close start), nudge strictly backward along front normal!
                            if (s == 1)
                            {
                                Vector3 awayFromOpp = -transform.forward;
                                Vector3 safePushDir = Vector3.Dot(contactNormal, awayFromOpp) > 0.1f ? contactNormal : awayFromOpp;
                                lastSafeHand = prevSafeHand + safePushDir * (penDepth + 0.006f);
                            }

                            finalHandWorld = lastSafeHand;
                            finalPoleWorld = lastSafePole;
                            LockStrikeHardStop(isLeft, finalHandWorld, 0.055f);
                            SolveTwoBoneArmIK(ref arm, finalHandWorld, finalPoleWorld, pronationDeg, out elbowAngleDeg);
                            _ownerFighter?.NotifySolidHullStrikeContact(hitPart, hitRegion, contactPt, contactNormal, gloveRadius);
                            hitDuringSweep = true;
                            break;
                        }

                        lastSafeHand = testHand;
                        lastSafePole = testPole;
                    }

                    if (!hitDuringSweep)
                    {
                        finalHandWorld = lastSafeHand;
                        finalPoleWorld = lastSafePole;
                    }
                }
            }
            else
            {
                SolveTwoBoneArmIK(ref arm, finalHandWorld, finalPoleWorld, pronationDeg, out elbowAngleDeg);
            }

            // 3. Test OWN SelfCollisionCapsules (arm-body self-collision + bounce!)
            float ownDepth = EvaluateOwnCapsulePenetration(ref arm, out Vector3 ownHandPush, out Vector3 ownElbowPush);

            // 4. Test OPPONENT armor colliders across EVERY phase!
            //    - During Active strike swing: test exact _opponentArmorHitboxes at 1.00*R with 1.00x push so glove
            //      NEVER sinks inside opponent armor!
            //    - During HitHold/Recoil/Idle/Guard/Telegraph (and non-striking arm): test BOTH _opponentCapsules AND
            //      _opponentArmorHitboxes at 1.04*R with 1.02x push for strict zero armor penetration in clinch & recoil!
            float oppDepth = 0f;
            Vector3 oppHandPush = Vector3.zero;
            Vector3 oppElbowPush = Vector3.zero;
            if (_matchPhase == GameMatchPhase.Fighting)
            {
                float radiusScale = isActiveStrikeSwing ? 1.00f : 1.04f;
                bool includeOpponentCapsules = !isActiveStrikeSwing;
                oppDepth = EvaluateOpponentArmorPenetration(ref arm, radiusScale, includeOpponentCapsules, out oppHandPush, out oppElbowPush);
            }

            Vector3 scaledOwnHand = ownHandPush * 1.04f;
            Vector3 scaledOppHand = oppHandPush * (isActiveStrikeSwing ? 1.00f : 1.02f);
            Vector3 totalHandPush = AccumulatePush(scaledOwnHand, scaledOppHand);
            Vector3 totalElbowPush = AccumulatePush(ownElbowPush * 1.35f, oppElbowPush * (isActiveStrikeSwing ? 1.00f : 1.25f));

            if (ownDepth > 0.001f || oppDepth > 0.001f)
            {
                if (ownDepth > 0.001f) _lastSelfCollisionDepthMeters = ownDepth;
                if (oppDepth > 0.001f) _lastOpponentArmorPushMeters = oppDepth;

                finalHandWorld += totalHandPush;
                finalPoleWorld += totalElbowPush;
                SolveTwoBoneArmIK(ref arm, finalHandWorld, finalPoleWorld, pronationDeg, out elbowAngleDeg);

                // Inject lively spring-damper rebound velocity for own-torso self-collision (and gentle non-striker clinch bounce)
                if (ownDepth > 0.001f || (!isActiveStrikeSwing && oppDepth > 0.003f))
                {
                    Vector3 bouncePushWorld = ownDepth > 0.001f ? ownHandPush : oppHandPush * 0.55f;
                    Vector3 pushLocal = chest.InverseTransformVector(bouncePushWorld);
                    spring.OffsetChestLocal += pushLocal;
                    Vector3 pushDirLocal = pushLocal.sqrMagnitude > 1e-6f
                        ? pushLocal.normalized
                        : new Vector3(isLeft ? -0.5f : 0.5f, 0f, 0.866f);

                    float outwardVel = Vector3.Dot(spring.VelocityChestLocal, pushDirLocal);
                    float maxD = Mathf.Max(ownDepth, oppDepth);
                    float desiredBounceSpeed = Mathf.Clamp(0.95f + maxD * 24f, 0.95f, 3.2f);
                    if (outwardVel < desiredBounceSpeed)
                    {
                        spring.VelocityChestLocal += pushDirLocal * (desiredBounceSpeed - outwardVel);
                        if (ownDepth > 0.001f) _selfCollisionBounceCount++;
                    }
                }
            }

            // Cache final arm solve & verified safe hand/pole for next frame's 8-substep sweep & post-IK solver!
            if (isLeft)
            {
                _lastSolvedHandWorldLeft = finalHandWorld;
                _lastSolvedPoleWorldLeft = finalPoleWorld;
                _lastPronationLeft = pronationDeg;
                _prevSafeHandWorldLeft = finalHandWorld;
                _prevSafePoleWorldLeft = finalPoleWorld;
                _hasPrevSafeLeft = true;
            }
            else
            {
                _lastSolvedHandWorldRight = finalHandWorld;
                _lastSolvedPoleWorldRight = finalPoleWorld;
                _lastPronationRight = pronationDeg;
                _prevSafeHandWorldRight = finalHandWorld;
                _prevSafePoleWorldRight = finalPoleWorld;
                _hasPrevSafeRight = true;
            }

            spring.LastElbowAngleDeg = elbowAngleDeg;
        }

        private float EvaluateOwnCapsulePenetration(
            ref ArmChainRig arm,
            out Vector3 handPushWorld,
            out Vector3 elbowPushWorld)
        {
            handPushWorld = Vector3.zero;
            elbowPushWorld = Vector3.zero;
            float maxDepth = 0f;

            Vector3 gloveCenter = arm.GloveVolume != null
                ? arm.GloveVolume.WorldCenter
                : arm.Fist.TransformPoint(arm.GloveLocalCenter);
            float gloveRadius = arm.GloveVolume != null ? arm.GloveVolume.WorldRadius : arm.GloveRadius;

            Vector3 elbowPos = arm.Elbow.position;
            Vector3 forearmMid = Vector3.Lerp(elbowPos, gloveCenter, 0.50f);
            float forearmRadius = Mathf.Clamp(gloveRadius * 0.62f, 0.065f, 0.105f);
            float elbowRadius = Mathf.Clamp(gloveRadius * 0.58f, 0.060f, 0.095f);

            TestCapsuleSet(_ownCapsules, gloveCenter, gloveRadius, forearmMid, forearmRadius, elbowPos, elbowRadius,
                ref maxDepth, ref handPushWorld, ref elbowPushWorld);

            return maxDepth;
        }

        private float EvaluateOpponentArmorPenetration(
            ref ArmChainRig arm,
            float radiusScale,
            bool includeOpponentCapsules,
            out Vector3 handPushWorld,
            out Vector3 elbowPushWorld)
        {
            handPushWorld = Vector3.zero;
            elbowPushWorld = Vector3.zero;
            float maxDepth = 0f;

            Vector3 gloveCenter = arm.GloveVolume != null
                ? arm.GloveVolume.WorldCenter
                : arm.Fist.TransformPoint(arm.GloveLocalCenter);
            float gloveRadius = (arm.GloveVolume != null ? arm.GloveVolume.WorldRadius : arm.GloveRadius) * radiusScale;

            Vector3 elbowPos = arm.Elbow.position;
            Vector3 forearmMid = Vector3.Lerp(elbowPos, gloveCenter, 0.52f);
            float forearmRadius = Mathf.Clamp(gloveRadius * 0.62f, 0.062f, 0.100f);
            float elbowRadius = Mathf.Clamp(gloveRadius * 0.55f, 0.058f, 0.092f);

            // 1. Test against opponent analytic SelfCollisionCapsules (Chest, Abdomen, Pelvis, Neck, Head)
            if (includeOpponentCapsules && _opponentCapsules != null && _opponentCapsules.Length > 0)
            {
                TestCapsuleSet(_opponentCapsules, gloveCenter, gloveRadius, forearmMid, forearmRadius, elbowPos, elbowRadius,
                    ref maxDepth, ref handPushWorld, ref elbowPushWorld);
            }

            // 2. Test glove & forearm spheres against opponent BodyPartHitbox torso/head/shoulder colliders directly!
            if (_opponentArmorHitboxes != null && _opponentArmorHitboxes.Length > 0)
            {
                Vector3 fallbackOutDir = -transform.forward;
                for (int i = 0; i < _opponentArmorHitboxes.Length; i++)
                {
                    BodyPartHitbox hb = _opponentArmorHitboxes[i];
                    if (hb == null || !hb.isActiveAndEnabled || hb.HitCollider == null || !hb.HitCollider.enabled) continue;

                    // Test glove sphere against collider surface
                    float gDepth = TestSphereVsColliderSurface(hb.HitCollider, gloveCenter, gloveRadius, fallbackOutDir, out Vector3 gPush);
                    if (gDepth > 0f)
                    {
                        if (gDepth > maxDepth) maxDepth = gDepth;
                        handPushWorld = AccumulatePush(handPushWorld, gPush);
                    }

                    // Test forearm midpoint sphere against collider surface
                    float fDepth = TestSphereVsColliderSurface(hb.HitCollider, forearmMid, forearmRadius, fallbackOutDir, out Vector3 fPush);
                    if (fDepth > 0f)
                    {
                        if (fDepth > maxDepth) maxDepth = fDepth;
                        handPushWorld = AccumulatePush(handPushWorld, fPush * 0.80f);
                        elbowPushWorld = AccumulatePush(elbowPushWorld, fPush * 0.60f);
                    }
                }
            }

            return maxDepth;
        }

        private static float TestSphereVsColliderSurface(
            Collider col,
            Vector3 sphereCenter,
            float sphereRadius,
            Vector3 fallbackNormal,
            out Vector3 pushOutWorld)
        {
            Vector3 closest = col.ClosestPoint(sphereCenter);
            Vector3 delta = sphereCenter - closest;
            float dist = delta.magnitude;

            if (dist >= sphereRadius)
            {
                pushOutWorld = Vector3.zero;
                return 0f;
            }

            Vector3 normal;
            float depth;
            if (dist > 1e-4f)
            {
                normal = delta / dist;
                depth = sphereRadius - dist;
            }
            else
            {
                // Sphere center is directly inside collider! Push outward along vector from collider center toward attacker!
                Vector3 outVec = sphereCenter - col.bounds.center;
                if (outVec.sqrMagnitude < 1e-5f) outVec = fallbackNormal;
                normal = outVec.normalized;
                Vector3 outsideProbe = col.bounds.center + normal * (col.bounds.extents.magnitude + sphereRadius + 0.2f);
                Vector3 surfacePt = col.ClosestPoint(outsideProbe);
                Vector3 desiredCenter = surfacePt + normal * sphereRadius;
                pushOutWorld = desiredCenter - sphereCenter;
                return pushOutWorld.magnitude;
            }

            pushOutWorld = normal * depth;
            return depth;
        }

        private static void TestCapsuleSet(
            SelfCollisionCapsule[] capsules,
            Vector3 gloveCenter, float gloveRadius,
            Vector3 forearmMid, float forearmRadius,
            Vector3 elbowPos, float elbowRadius,
            ref float maxDepth,
            ref Vector3 handPushWorld,
            ref Vector3 elbowPushWorld)
        {
            if (capsules == null) return;

            for (int i = 0; i < capsules.Length; i++)
            {
                SelfCollisionCapsule cap = capsules[i];
                if (cap == null || !cap.isActiveAndEnabled) continue;

                float dGlove = cap.Penetration(gloveCenter, gloveRadius, out Vector3 pushGlove);
                if (dGlove > 0f)
                {
                    if (dGlove > maxDepth) maxDepth = dGlove;
                    handPushWorld = AccumulatePush(handPushWorld, pushGlove);
                }

                float dForearm = cap.Penetration(forearmMid, forearmRadius, out Vector3 pushForearm);
                if (dForearm > 0f)
                {
                    if (dForearm > maxDepth) maxDepth = dForearm;
                    handPushWorld = AccumulatePush(handPushWorld, pushForearm * 0.75f);
                    elbowPushWorld = AccumulatePush(elbowPushWorld, pushForearm * 0.65f);
                }

                float dElbow = cap.Penetration(elbowPos, elbowRadius, out Vector3 pushElbow);
                if (dElbow > 0f)
                {
                    if (dElbow > maxDepth) maxDepth = dElbow;
                    elbowPushWorld = AccumulatePush(elbowPushWorld, pushElbow);
                    handPushWorld = AccumulatePush(handPushWorld, pushElbow * 0.35f);
                }
            }
        }

        private static Vector3 AccumulatePush(Vector3 current, Vector3 addition)
        {
            if (addition.sqrMagnitude < 1e-8f) return current;
            if (current.sqrMagnitude < 1e-8f) return addition;

            Vector3 addDir = addition.normalized;
            float existingAlong = Vector3.Dot(current, addDir);
            float addMag = addition.magnitude;
            if (existingAlong < addMag)
            {
                return current + addDir * (addMag - existingAlong);
            }
            return current;
        }

        private void SolveTwoBoneArmIK(
            ref ArmChainRig arm,
            Vector3 targetGloveWorld,
            Vector3 poleWorld,
            float pronationDeg,
            out float elbowInteriorAngleDeg)
        {
            if (arm.UpperArm != null && _restPoses.TryGetValue(arm.UpperArm, out var uaRest))
                arm.UpperArm.localRotation = uaRest.LocalRotation;
            if (arm.Forearm != null && _restPoses.TryGetValue(arm.Forearm, out var faRest))
                arm.Forearm.localRotation = faRest.LocalRotation;
            if (arm.Fist != null && _restPoses.TryGetValue(arm.Fist, out var fistRest))
                arm.Fist.localRotation = fistRest.LocalRotation;

            Vector3 shoulderPos = arm.Shoulder.position;
            float l1 = arm.UpperLength;
            float l2 = arm.LowerLength;

            Vector3 toTarget = targetGloveWorld - shoulderPos;
            float rawDist = toTarget.magnitude;
            float minDist = Mathf.Abs(l1 - l2) + 0.04f;
            float maxDist = (l1 + l2) * 0.9990f; // Exact ~175 deg full straight extension safely!
            float dist = Mathf.Clamp(rawDist, minDist, maxDist);

            Vector3 dirToTarget = rawDist > 1e-5f ? (toTarget / rawDist) : transform.forward;
            Vector3 clampedTarget = shoulderPos + dirToTarget * dist;

            Vector3 toPole = poleWorld - shoulderPos;
            Vector3 bendDir = toPole - dirToTarget * Vector3.Dot(toPole, dirToTarget);
            if (bendDir.sqrMagnitude < 1e-5f)
            {
                bendDir = -transform.up - dirToTarget * Vector3.Dot(-transform.up, dirToTarget);
                if (bendDir.sqrMagnitude < 1e-5f) bendDir = transform.right;
            }
            bendDir.Normalize();

            float cosShoulder = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
            float sinShoulder = Mathf.Sqrt(Mathf.Max(0f, 1f - cosShoulder * cosShoulder));

            float cosElbow = Mathf.Clamp((l1 * l1 + l2 * l2 - dist * dist) / (2f * l1 * l2), -1f, 1f);
            elbowInteriorAngleDeg = Mathf.Acos(cosElbow) * Mathf.Rad2Deg;

            Vector3 uDirWorld = (dirToTarget * cosShoulder + bendDir * sinShoulder).normalized;
            Vector3 elbowWorld = shoulderPos + uDirWorld * l1;
            Vector3 fDirWorld = (clampedTarget - elbowWorld).normalized;

            Vector3 hingeAxis = Vector3.Cross(dirToTarget, bendDir);
            if (hingeAxis.sqrMagnitude < 1e-6f) hingeAxis = transform.right;
            hingeAxis.Normalize();

            Vector3 uInnerForward = Vector3.Cross(uDirWorld, hingeAxis);
            if (uInnerForward.sqrMagnitude < 1e-6f) uInnerForward = transform.forward;
            arm.Shoulder.rotation = Quaternion.LookRotation(uInnerForward.normalized, -uDirWorld) * arm.UpperRestToDown;

            Vector3 fInnerForward = Vector3.Cross(fDirWorld, hingeAxis);
            if (fInnerForward.sqrMagnitude < 1e-6f) fInnerForward = uInnerForward;
            arm.Elbow.rotation = Quaternion.LookRotation(fInnerForward.normalized, -fDirWorld) * arm.LowerRestToDown;

            if (arm.Forearm != null && Mathf.Abs(pronationDeg) > 0.1f)
            {
                arm.Forearm.localRotation = arm.Forearm.localRotation * Quaternion.AngleAxis(pronationDeg, Vector3.down);
            }
        }

        // ------------------------------------------------------------------
        // Core, Spine, Head & Kick Pose Evaluators (Sugar Ray Leonard Mocap Rhythm + Twin-Cities Windups)
        // ------------------------------------------------------------------

        private void EvaluateHangarShowcaseCoreAndLegs(
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 headRot,
            ref Vector3 lHip, ref Vector3 lKnee, ref Vector3 lFoot,
            ref Vector3 rHip, ref Vector3 rKnee, ref Vector3 rFoot)
        {
            float breath = Mathf.Sin(_animTime * 1.55f);
            // Wave 15: Tall, commanding heroic stance (-0.022m subtle knee readiness showing full 51%-height pillar legs!)
            pelvisPos = new Vector3(0f, -0.022f + breath * 0.009f, 0f);
            pelvisRot = new Vector3(2f, 10f * southpawMirror, 0f);
            spineRot = new Vector3(2.5f + breath * 1.0f, 5f * southpawMirror, 0f);
            chestRot = new Vector3(-1.5f - breath * 1.2f, 3f * southpawMirror, 0f);
            headRot = new Vector3(1.5f, -15f * southpawMirror + Mathf.Sin(_animTime * 0.65f) * 3.0f, 0f);

            lHip = new Vector3(-10f, -5f, -3f);
            lKnee = new Vector3(16f, 0f, 0f);
            lFoot = new Vector3(-6f, 0f, 0f);

            rHip = new Vector3(7f, 6f, 3f);
            rKnee = new Vector3(12f, 0f, 0f);
            rFoot = new Vector3(-18f, 0f, 0f);
        }

        private void EvaluateBoxingStanceCoreAndLegs(
            float dt,
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 neckRot, ref Vector3 headRot,
            ref Vector3 lHip, ref Vector3 lThigh, ref Vector3 lKnee, ref Vector3 lFoot,
            ref Vector3 rHip, ref Vector3 rThigh, ref Vector3 rKnee, ref Vector3 rFoot)
        {
            float heat01 = limbDamage != null ? limbDamage.CoreHeat01 : 0f;
            float bobSpeed = idleBobFrequency * Mathf.Lerp(1f, 1.40f, heat01);
            // Sugar Ray Leonard Real-Steel figure-8 boxing rhythm (head & shoulders bob/weave organically!)
            float bob = Mathf.Sin(_animTime * bobSpeed);
            float weave = Mathf.Cos(_animTime * bobSpeed * 0.5f);
            float figure8Head = Mathf.Sin(_animTime * bobSpeed * 1.0f);

            float m = southpawMirror;
            float moveSpeed01 = Mathf.Clamp01(new Vector2(_localMoveVelocity.x, _localMoveVelocity.z).magnitude / 2.6f);
            // Wave 13 Heavyweight Gait: contralateral hip heave (+-4 deg) & shoulder counter-roll (+-6 deg)!
            float gaitSin = Mathf.Sin(_gaitPhase) * moveSpeed01;

            // Wave 20 Real-Steel Bladed 22-deg Stance + Philly-Shell lead shoulder roll + weighted 1.5-ton piston knee bounce!
            float pistonBounce = (0.5f + 0.5f * bob);
            pelvisPos = new Vector3(
                weave * 0.048f,
                -0.056f + pistonBounce * 0.022f,
                Mathf.Clamp(_localMoveVelocity.z, -1f, 1f) * 0.04f);

            pelvisRot = new Vector3(
                4.5f + _localMoveVelocity.z * 2.0f,
                22f * m + weave * 3.5f - gaitSin * 3.5f,
                -_localMoveVelocity.x * 2.8f + weave * 2.2f + gaitSin * 4.0f);

            spineRot = new Vector3(9.0f + bob * 2.4f, 6.5f * m + gaitSin * 2.5f, weave * 4.2f - 2.8f * m - gaitSin * 2.5f);
            chestRot = new Vector3(6.0f + bob * 1.9f, 4.5f * m + gaitSin * 4.5f, weave * 2.4f - 2.4f * m - gaitSin * 6.0f);
            neckRot = new Vector3(-5f, -11f * m, 0f);
            headRot = new Vector3(-7.0f - bob * 1.8f, -20f * m + figure8Head * 2.5f, -weave * 3.4f);

            // Base leg FK values (only used when Leg IK is bypassed during Kick)
            lHip = new Vector3(-20f, -8f, -5f);
            lThigh = Vector3.zero;
            lKnee = new Vector3(26f, 0f, 0f);
            lFoot = new Vector3(-8f, 0f, 0f);

            rHip = new Vector3(12f, 10f, 5f);
            rThigh = Vector3.zero;
            rKnee = new Vector3(22f, 0f, 0f);
            rFoot = new Vector3(-20f, 0f, 0f);
        }

        private void ApplyGuardCoreAndLegOffsets(
            GuardState guard,
            ref Vector3 pelvisPos, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 headRot,
            ref Vector3 lHip, ref Vector3 lKnee, ref Vector3 rHip, ref Vector3 rKnee)
        {
            switch (guard)
            {
                case GuardState.HighGuard:
                    pelvisPos.y -= 0.045f;
                    spineRot += new Vector3(9f, -6f, 0f);
                    headRot += new Vector3(8f, 0f, 0f);
                    break;
                case GuardState.LowGuard:
                    pelvisPos.y -= 0.095f;
                    spineRot += new Vector3(13f, -5f, 0f);
                    break;
                case GuardState.SlipLeft:
                    pelvisPos += new Vector3(-0.22f, -0.14f, 0.06f);
                    spineRot += new Vector3(16f, 16f, 28f);
                    chestRot += new Vector3(8f, 8f, 14f);
                    headRot += new Vector3(-10f, -18f, -18f);
                    break;
                case GuardState.SlipRight:
                    pelvisPos += new Vector3(0.22f, -0.14f, 0.06f);
                    spineRot += new Vector3(16f, -18f, -28f);
                    chestRot += new Vector3(8f, -10f, -14f);
                    headRot += new Vector3(-10f, 18f, 18f);
                    break;
            }
        }

        private void ApplyAttackCoreAndLegOffsets(
            AttackType attack, AttackMotionPhase phase, float phaseProgress01,
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 headRot,
            ref Vector3 lHip, ref Vector3 lKnee, ref Vector3 lFoot,
            ref Vector3 rHip, ref Vector3 rKnee, ref Vector3 rFoot)
        {
            float windup = 0f;
            float snap = 0f;

            switch (phase)
            {
                case AttackMotionPhase.Telegraph:
                    windup = Mathf.SmoothStep(0f, 1f, phaseProgress01);
                    break;
                case AttackMotionPhase.Active:
                    snap = ExponentialSnapEaseOut(phaseProgress01, attack == AttackType.OverdriveHaymaker ? 10.0f : 8.5f);
                    windup = 1f - snap;
                    break;
                case AttackMotionPhase.HitHold:
                    snap = 1f;
                    break;
                case AttackMotionPhase.Recoil:
                    float recoilT = Mathf.Clamp01((phaseProgress01 - 0.08f) / 0.92f);
                    snap = 1f - Mathf.SmoothStep(0f, 1f, recoilT);
                    break;
            }

            switch (attack)
            {
                case AttackType.LeftJab:
                    pelvisPos += new Vector3(0f, -0.025f * snap, 0.16f * snap);
                    pelvisRot += new Vector3(3f * snap, 4f * snap, 0f);
                    spineRot += new Vector3(7f * snap, -6f * windup + 6f * snap, -3f * snap);
                    chestRot += new Vector3(5f * snap, -4f * windup + 6f * snap, 0f);
                    headRot += new Vector3(-4f * snap, -14f * snap, 3f * snap);
                    break;

                case AttackType.RightCross:
                    pelvisPos += new Vector3(0f, -0.045f * snap - 0.03f * windup, -0.06f * windup + 0.24f * snap);
                    pelvisRot += new Vector3(5f * snap, 10f * windup - 24f * snap, 0f);
                    spineRot += new Vector3(11f * snap, 10f * windup - 24f * snap, 6f * snap);
                    chestRot += new Vector3(7f * snap, 8f * windup - 20f * snap, 4f * snap);
                    headRot += new Vector3(-6f * snap, -12f * windup + 44f * snap, -4f * snap);
                    break;

                case AttackType.LeftHook:
                    pelvisPos += new Vector3(-0.06f * windup + 0.05f * snap, -0.045f * windup, 0.14f * snap);
                    pelvisRot += new Vector3(0f, -20f * windup + 4f * snap, 0f);
                    spineRot += new Vector3(6f * snap, -14f * windup + 4f * snap, 6f * windup - 7f * snap);
                    chestRot += new Vector3(4f * snap, -10f * windup + 4f * snap, 0f);
                    headRot += new Vector3(0f, 18f * windup - 16f * snap, 0f);
                    break;

                case AttackType.RightHook:
                    // Twin-Cities deep rear-shoulder pull-back coil (+42 deg windup, sinking onto rear leg!) -> ~-36 deg smash!
                    pelvisPos += new Vector3(0.09f * windup - 0.05f * snap, -0.09f * windup - 0.03f * snap, -0.08f * windup + 0.16f * snap);
                    pelvisRot += new Vector3(4f * windup, 18f * windup - 26f * snap, -5f * windup);
                    spineRot += new Vector3(8f * windup + 6f * snap, 14f * windup - 22f * snap, -10f * windup + 8f * snap);
                    chestRot += new Vector3(5f * windup + 4f * snap, 10f * windup - 18f * snap, 0f);
                    headRot += new Vector3(-6f * windup, -24f * windup + 42f * snap, 0f);
                    break;

                case AttackType.Uppercut:
                    // Twin-Cities deep knee-sink & shoulder drop (-0.16m dip absorbed by Leg IK with Y >= 0!) -> explosive launch!
                    pelvisPos += new Vector3(0.08f * windup, -0.16f * windup + 0.07f * snap, -0.06f * windup + 0.18f * snap);
                    pelvisRot += new Vector3(10f * windup - 12f * snap, 22f * windup - 32f * snap, -6f * windup);
                    spineRot += new Vector3(20f * windup - 18f * snap, 16f * windup - 28f * snap, -14f * windup + 10f * snap);
                    chestRot += new Vector3(12f * windup - 14f * snap, 10f * windup - 20f * snap, 0f);
                    headRot += new Vector3(-10f * windup + 10f * snap, -20f * windup + 36f * snap, 0f);
                    break;

                case AttackType.BodyRip:
                    // Twin-Cities deep low-crouch coil -> violent torso rip!
                    pelvisPos += new Vector3(-0.10f * windup + 0.05f * snap, -0.17f * windup - 0.12f * snap, -0.06f * windup + 0.20f * snap);
                    pelvisRot += new Vector3(8f * snap, -24f * windup + 20f * snap, 6f * windup);
                    spineRot += new Vector3(20f * windup + 14f * snap, -18f * windup + 22f * snap, 14f * windup - 10f * snap);
                    chestRot += new Vector3(12f * windup + 10f * snap, -12f * windup + 16f * snap, 0f);
                    headRot += new Vector3(-14f * snap, 22f * windup - 30f * snap, 0f);
                    break;

                case AttackType.OverdriveHaymaker:
                    // Full 480ms Twin-Cities colossal shoulder hitch & deep rear coil -> catastrophic smash!
                    pelvisPos += new Vector3(0.14f * windup - 0.06f * snap, -0.14f * windup + 0.02f * snap, -0.16f * windup + 0.34f * snap);
                    pelvisRot += new Vector3(8f * windup + 6f * snap, 26f * windup - 30f * snap, -8f * windup);
                    spineRot += new Vector3(14f * windup + 14f * snap, 22f * windup - 28f * snap, -16f * windup + 16f * snap);
                    chestRot += new Vector3(10f * windup + 8f * snap, 14f * windup - 22f * snap, 0f);
                    headRot += new Vector3(-8f * windup, -30f * windup + 52f * snap, 0f);
                    break;

                case AttackType.LowLegKick:
                    pelvisPos += new Vector3(-0.08f * windup - 0.10f * snap, -0.04f * windup + 0.03f * snap, 0.12f * snap);
                    pelvisRot += new Vector3(0f, 18f * windup - 52f * snap, 12f * snap);
                    spineRot += new Vector3(4f * snap, -10f * windup - 18f * snap, 10f * snap);
                    chestRot += new Vector3(2f * snap, 14f * snap, 6f * snap);
                    headRot += new Vector3(-4f * snap, 36f * snap, -12f * snap);
                    rHip += new Vector3(14f * windup - 56f * snap, -26f * snap, 12f * windup + 34f * snap);
                    rKnee += new Vector3(42f * windup - 18f * snap, 0f, 0f);
                    rFoot += new Vector3(32f * snap, 0f, 0f);
                    break;

                case AttackType.FrontPushKick:
                    pelvisPos += new Vector3(-0.04f * snap, 0.02f * windup + 0.05f * snap, -0.06f * windup + 0.24f * snap);
                    pelvisRot += new Vector3(-14f * snap, -18f * snap, 6f * snap);
                    spineRot += new Vector3(-10f * windup - 18f * snap, 6f * snap, 4f * snap);
                    chestRot += new Vector3(-8f * snap, 6f * snap, 0f);
                    headRot += new Vector3(14f * snap, 12f * snap, 0f);
                    rHip += new Vector3(-92f * windup - 96f * snap, -6f * snap, 4f * snap);
                    rKnee += new Vector3(88f * windup - 22f * snap, 0f, 0f);
                    rFoot += new Vector3(14f * windup - 28f * snap, 0f, 0f);
                    break;

                case AttackType.RoundhouseKick:
                    pelvisPos += new Vector3(-0.10f * windup - 0.16f * snap, -0.04f * windup + 0.07f * snap, 0.14f * snap);
                    pelvisRot += new Vector3(-6f * snap, -24f * windup - 78f * snap, 14f * windup + 34f * snap);
                    spineRot += new Vector3(-8f * snap, 14f * snap, 10f * windup + 22f * snap);
                    chestRot += new Vector3(-4f * snap, 22f * snap, 10f * snap);
                    headRot += new Vector3(6f * snap, 44f * snap, -22f * snap);
                    rHip += new Vector3(-64f * windup - 88f * snap, -18f * snap, 44f * windup + 64f * snap);
                    rKnee += new Vector3(84f * windup - 22f * snap, 0f, 0f);
                    rFoot += new Vector3(38f * snap, 0f, 0f);
                    break;

                case AttackType.KneeStrike:
                    pelvisPos += new Vector3(0f, -0.08f * windup + 0.10f * snap, -0.08f * windup + 0.26f * snap);
                    pelvisRot += new Vector3(-16f * snap, 16f * windup - 24f * snap, 0f);
                    spineRot += new Vector3(14f * windup - 16f * snap, -8f * snap, 0f);
                    chestRot += new Vector3(8f * windup - 10f * snap, 0f, 0f);
                    headRot += new Vector3(12f * snap, 18f * snap, 0f);
                    rHip += new Vector3(26f * windup - 110f * snap, -10f * snap, 6f * snap);
                    rKnee += new Vector3(58f * windup + 92f * snap, 0f, 0f);
                    rFoot += new Vector3(40f * snap, 0f, 0f);
                    break;
            }
        }

        private void ApplyFlinchAndStumbleCoreOffsets(
            ref Vector3 pelvisPos, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 headRot,
            ref Vector3 lHip, ref Vector3 rHip)
        {
            // Wave 19 Non-KO High-Frequency Limb Shudder ("Rung Ban Bat") + Directional Impact Snap:
            // Head: 28 Hz + 38-52 deg snap strictly away from punch direction
            // TorsoCore: 24 Hz + 24 deg crunch
            // LeftArm/RightArm: 32 Hz metallic rattle + 35-44 deg shoulder/torso jolt
            // Legs: 26 Hz hydraulic rattle + 26 deg struck-knee buckle
            float f = _flinchStrength * _flinchStrength;

            if (_shudderHeadAmp > 0.008f || (f > 0.008f && _flinchPart == BodyPartId.Head))
            {
                float a = Mathf.Max(_shudderHeadAmp, _flinchPart == BodyPartId.Head ? f : 0f);
                float osc28 = Mathf.Sin(_animTime * 175.93f) * _shudderHeadAmp; // 28 Hz damped harmonic
                float backComp = Mathf.Clamp01(-_flinchDirLocal.z + 0.35f);
                float sideComp = Mathf.Clamp(_flinchDirLocal.x, -1f, 1f);
                float pitchBack = -(38f + 14f * backComp) * a + osc28 * 14f;
                float yawAway = (sideComp * 48f + (Mathf.Abs(sideComp) < 0.15f ? _flinchSideSign * 22f : 0f)) * a + osc28 * 12f;
                float rollAway = -sideComp * 28f * a + osc28 * 9f;
                headRot += new Vector3(pitchBack, yawAway, rollAway);
                chestRot += new Vector3(-14f * a, yawAway * 0.32f, -sideComp * 8f * a);
                pelvisPos += new Vector3(sideComp * 0.05f * a, 0f, -0.10f * a);
            }

            if (_shudderTorsoAmp > 0.008f || (f > 0.008f && _flinchPart == BodyPartId.TorsoCore))
            {
                float a = Mathf.Max(_shudderTorsoAmp, _flinchPart == BodyPartId.TorsoCore ? f : 0f);
                float osc24 = Mathf.Sin(_animTime * 150.80f) * _shudderTorsoAmp; // 24 Hz reactor/rib shudder
                if (_flinchPart == BodyPartId.TorsoCore)
                {
                    spineRot += new Vector3(24f * a + osc24 * 8.5f, osc24 * 6f, osc24 * 5f);
                    chestRot += new Vector3(16f * a - osc24 * 6.5f, osc24 * 5f, 0f);
                    pelvisPos += new Vector3(osc24 * 0.025f, -0.11f * a, -0.12f * a);
                }
                else
                {
                    spineRot += new Vector3(osc24 * 5.5f, osc24 * 4.5f, osc24 * 4f);
                    chestRot += new Vector3(osc24 * 4.5f, 0f, 0f);
                }
            }

            if (_shudderLeftArmAmp > 0.008f)
            {
                float a = _shudderLeftArmAmp;
                float osc32 = Mathf.Sin(_animTime * 201.06f) * a; // 32 Hz metallic arm/shoulder rattle
                spineRot += new Vector3(5f * a, -26f * a + osc32 * 9f, -12f * a + osc32 * 6f);
                chestRot += new Vector3(2f * a, -18f * a - osc32 * 7f, -8f * a);
            }

            if (_shudderRightArmAmp > 0.008f)
            {
                float a = _shudderRightArmAmp;
                float osc32 = Mathf.Sin(_animTime * 201.06f) * a; // 32 Hz metallic arm/shoulder rattle
                spineRot += new Vector3(5f * a, 26f * a + osc32 * 9f, 12f * a + osc32 * 6f);
                chestRot += new Vector3(2f * a, 18f * a - osc32 * 7f, 8f * a);
            }

            if (_shudderLegsAmp > 0.008f || (f > 0.008f && _flinchPart == BodyPartId.Legs))
            {
                float a = Mathf.Max(_shudderLegsAmp, _flinchPart == BodyPartId.Legs ? f : 0f);
                float osc26 = Mathf.Sin(_animTime * 163.36f) * _shudderLegsAmp; // 26 Hz hydraulic leg rattle
                bool hitLeftLeg = _shudderLegSideSign < 0f;
                pelvisPos += new Vector3(osc26 * 0.03f, -0.18f * a, -0.05f * a);
                spineRot += new Vector3(14f * a, 0f, 16f * a * _shudderLegSideSign + osc26 * 7f);
                if (hitLeftLeg)
                {
                    lHip += new Vector3(-26f * a + osc26 * 9f, 0f, 18f * a);
                    rHip += new Vector3(-10f * a, 0f, -6f * a);
                }
                else
                {
                    rHip += new Vector3(-26f * a + osc26 * 9f, 0f, -18f * a);
                    lHip += new Vector3(-10f * a, 0f, 6f * a);
                }
            }

            if (_stumbleStrength > 0.01f)
            {
                float s = _stumbleStrength;
                float wobble = Mathf.Sin(_animTime * 16f) * s;
                pelvisPos += new Vector3(0.14f * wobble * _stumbleSideSign, -0.10f * s, -0.06f * s);
                spineRot += new Vector3(16f * s, 0f, 22f * wobble);
            }
        }

        private void ApplyLimbDamageCoreAndLegDegradation(
            ref Vector3 pelvisPos, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 headRot,
            ref Vector3 lHip, ref Vector3 lKnee, ref Vector3 rHip, ref Vector3 rKnee)
        {
            if (limbDamage == null || limbDamage.Vitals == null) return;

            float legsDmg = limbDamage.Vitals.Legs.Damage01;
            if (legsDmg > 0.50f)
            {
                float limp = Mathf.Clamp01((legsDmg - 0.50f) / 0.50f);
                float limpCycle = Mathf.Sin(_animTime * 4.5f) * limp;
                pelvisPos.y -= 0.07f * limp + Mathf.Abs(limpCycle) * 0.03f;
                spineRot += new Vector3(8f * limp, 0f, 7f * limp + limpCycle * 6f);
            }

            float headGlitch = limbDamage.GetHeadGlitchIntensity01();
            if (headGlitch > 0.25f)
            {
                headRot += new Vector3(6f * headGlitch, 5f * headGlitch * _glitchSign, 10f * headGlitch);
            }

            if (limbDamage.CoreHeat > 70f)
            {
                float overheat01 = Mathf.Clamp01((limbDamage.CoreHeat - 70f) / 30f);
                float heave = Mathf.Sin(_animTime * 7.5f) * 4.5f * overheat01;
                chestRot += new Vector3(6f * overheat01 + heave, 0f, 0f);
            }
        }

        private void EvaluateVictoryStalkCorePose(
            float dt,
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 neckRot, ref Vector3 headRot,
            out float boxingWeight)
        {
            float e = _victoryStalkElapsed;
            float breath = Mathf.Sin(_animTime * 1.6f);

            // 0.0-0.6s: Drop guard smoothly to imposing arms-at-sides, straighten chest tall
            if (e < 0.6f)
            {
                float t = Mathf.SmoothStep(0f, 1f, e / 0.6f);
                boxingWeight = 1f - t;
                _localMoveVelocity = Vector3.zero;
                pelvisPos = new Vector3(0f, Mathf.Lerp(-0.08f, -0.025f, t), 0f);
                pelvisRot = new Vector3(Mathf.Lerp(4f, 0f, t), Mathf.Lerp(16f * southpawMirror, 0f, t), 0f);
                spineRot = new Vector3(Mathf.Lerp(8f, -2f, t), 0f, 0f);
                chestRot = new Vector3(Mathf.Lerp(5f, -4f, t) + breath * 0.8f, 0f, 0f);
                headRot = new Vector3(2f, 0f, 0f);
                _victoryHeadTurnYawDeg = 0f;
                return;
            }

            boxingWeight = 0f;

            // 0.6-2.4s: 2-3 slow menacing heavyweight steps away (~0.75m/s, synced steel stomps + servo whine!)
            if (e < 2.4f)
            {
                if (!_victoryServoCueFired)
                {
                    _victoryServoCueFired = true;
                    ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 1.4f, 0.72f);
                }

                _localMoveVelocity = new Vector3(0f, 0f, 0.78f);
                float gaitSin = Mathf.Sin(_gaitPhase);
                pelvisPos = new Vector3(0f, -0.03f + Mathf.Abs(gaitSin) * 0.015f, 0f);
                pelvisRot = new Vector3(1.5f, -gaitSin * 3.5f, gaitSin * 4.0f);
                spineRot = new Vector3(-1.5f, gaitSin * 2.0f, -gaitSin * 2.5f);
                chestRot = new Vector3(-3.5f + breath * 0.8f, gaitSin * 4.0f, -gaitSin * 5.5f);
                neckRot = Vector3.zero;
                headRot = new Vector3(3f, 0f, 0f);
                _victoryHeadTurnYawDeg = 0f;
                return;
            }

            // 2.4-4.2s+: Halt wide-stanced, slowly swivel head/neck ~65 deg back over trailing shoulder (+14 deg torso counter-twist!)
            _localMoveVelocity = Vector3.zero;
            float turnProgress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((e - 2.4f) / 1.8f));

            // Pick trailing shoulder side toward lookBackTarget (defaults to right shoulder +1)
            Vector3 toTargetLocal = transform.InverseTransformPoint(_victoryLookBackTarget);
            float turnSign = toTargetLocal.x < -0.05f ? -1f : 1f;
            _victoryHeadTurnYawDeg = 65f * turnProgress * turnSign;

            pelvisPos = new Vector3(0f, -0.04f + breath * 0.008f, 0f);
            pelvisRot = new Vector3(0f, -6f * turnSign * turnProgress, 0f);
            spineRot = new Vector3(-1f, 5f * turnSign * turnProgress, 0f);
            chestRot = new Vector3(-3f + breath * 0.8f, 14f * turnSign * turnProgress, -3f * turnSign * turnProgress);
            neckRot = new Vector3(2f * turnProgress, 22f * turnSign * turnProgress, 0f);
            headRot = new Vector3(4f * turnProgress, 43f * turnSign * turnProgress, -5f * turnSign * turnProgress);
        }

        // ------------------------------------------------------------------
        // Hangar Flex & Voice Studio Live 3D Move Showcase Sequencers
        // ------------------------------------------------------------------

        private void EvaluateHangarFlexCoreAndLegs(
            float dt,
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 neckRot, ref Vector3 headRot,
            ref Vector3 lHip, ref Vector3 lThigh, ref Vector3 lKnee, ref Vector3 lFoot,
            ref Vector3 rHip, ref Vector3 rThigh, ref Vector3 rKnee, ref Vector3 rFoot,
            out AttackType flexAttack, out AttackMotionPhase flexPhase, out float flexProgress01,
            out float boxingWeight)
        {
            flexAttack = AttackType.LeftJab;
            flexPhase = AttackMotionPhase.None;
            flexProgress01 = 0f;

            _hangarFlexElapsed += dt;
            if (_hangarFlexElapsed >= HangarFlexTotalDuration)
            {
                _isHangarFlexActive = false;
                _hangarFlexElapsed = 0f;
                _hangarFlexAudioCueStage = 0;
                boxingWeight = 0f;
                EvaluateHangarShowcaseCoreAndLegs(
                    ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                    ref lHip, ref lKnee, ref lFoot, ref rHip, ref rKnee, ref rFoot);
                return;
            }

            Vector3 savedVel = _localMoveVelocity;
            _localMoveVelocity = Vector3.zero;
            EvaluateBoxingStanceCoreAndLegs(
                dt,
                ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref neckRot, ref headRot,
                ref lHip, ref lThigh, ref lKnee, ref lFoot,
                ref rHip, ref rThigh, ref rKnee, ref rFoot);
            _localMoveVelocity = savedVel;

            float e = _hangarFlexElapsed;

            // Beat 1: Multi-ton Left Jab (115ms coil -> 135ms snap -> hold -> recoil)
            if (e >= 0.30f && e < 0.95f)
            {
                flexAttack = AttackType.LeftJab;
                if (e < 0.42f) { flexPhase = AttackMotionPhase.Telegraph; flexProgress01 = Mathf.InverseLerp(0.30f, 0.42f, e); }
                else if (e < 0.56f)
                {
                    flexPhase = AttackMotionPhase.Active;
                    flexProgress01 = Mathf.InverseLerp(0.42f, 0.56f, e);
                    if (_hangarFlexAudioCueStage < 1)
                    {
                        _hangarFlexAudioCueStage = 1;
                        ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 1.6f, 0.65f);
                    }
                }
                else if (e < 0.65f) { flexPhase = AttackMotionPhase.HitHold; flexProgress01 = 1f; }
                else { flexPhase = AttackMotionPhase.Recoil; flexProgress01 = Mathf.InverseLerp(0.65f, 0.95f, e); }

                ApplyAttackCoreAndLegOffsets(flexAttack, flexPhase, flexProgress01,
                    ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                    ref lHip, ref lKnee, ref lFoot, ref rHip, ref rKnee, ref rFoot);
            }
            // Beat 2: Multi-ton Right Cross (200ms load -> 155ms snap -> hold -> recovery)
            else if (e >= 0.95f && e < 1.85f)
            {
                flexAttack = AttackType.RightCross;
                if (e < 1.15f) { flexPhase = AttackMotionPhase.Telegraph; flexProgress01 = Mathf.InverseLerp(0.95f, 1.15f, e); }
                else if (e < 1.31f)
                {
                    flexPhase = AttackMotionPhase.Active;
                    flexProgress01 = Mathf.InverseLerp(1.15f, 1.31f, e);
                    if (_hangarFlexAudioCueStage < 2)
                    {
                        _hangarFlexAudioCueStage = 2;
                        ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 1.6f, 0.92f);
                    }
                }
                else if (e < 1.42f) { flexPhase = AttackMotionPhase.HitHold; flexProgress01 = 1f; }
                else { flexPhase = AttackMotionPhase.Recoil; flexProgress01 = Mathf.InverseLerp(1.42f, 1.85f, e); }

                ApplyAttackCoreAndLegOffsets(flexAttack, flexPhase, flexProgress01,
                    ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                    ref lHip, ref lKnee, ref lFoot, ref rHip, ref rKnee, ref rFoot);
            }
            // Beat 3: Athletic knee-piston bob & guard settle
            else if (e >= 1.85f && e < 2.40f)
            {
                float sub = Mathf.InverseLerp(1.85f, 2.40f, e);
                float bobPulse = Mathf.Sin(sub * Mathf.PI);
                float sway = Mathf.Sin(sub * Mathf.PI * 2f);
                pelvisPos += new Vector3(sway * 0.08f, -0.09f * bobPulse, 0.02f);
                spineRot += new Vector3(8f * bobPulse, 0f, sway * 10f);
            }

            boxingWeight = 1f;
            if (e < 0.28f) boxingWeight = Mathf.SmoothStep(0f, 1f, e / 0.28f);
            else if (e > 2.38f) boxingWeight = 1f - Mathf.SmoothStep(0f, 1f, (e - 2.38f) / (HangarFlexTotalDuration - 2.38f));

            BlendCoreAndLegsWithHangarPose(boxingWeight,
                ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref neckRot, ref headRot,
                ref lHip, ref lKnee, ref lFoot, ref rHip, ref rKnee, ref rFoot);
        }

        private void EvaluateVoiceShowcaseCoreAndLegs(
            float dt,
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 neckRot, ref Vector3 headRot,
            ref Vector3 lHip, ref Vector3 lThigh, ref Vector3 lKnee, ref Vector3 lFoot,
            ref Vector3 rHip, ref Vector3 rThigh, ref Vector3 rKnee, ref Vector3 rFoot,
            out GuardState outGuard, out AttackType outAttack, out AttackMotionPhase outPhase, out float outProgress01,
            out float boxingWeight)
        {
            const float entryDuration = 0.16f;
            const float exitDuration = 0.34f;

            outGuard = GuardState.None;
            outAttack = AttackType.LeftJab;
            outPhase = AttackMotionPhase.None;
            outProgress01 = 0f;

            _showcaseEntryBlend = Mathf.Clamp01(_showcaseEntryBlend + dt / entryDuration);

            Vector3 savedVel = _localMoveVelocity;
            Vector3 virtualMoveVel = Vector3.zero;
            VoiceActionKind activeStep = VoiceActionKind.None;

            if (!_showcaseSettlingOut && _showcaseStepIndex < _showcaseSteps.Count)
            {
                activeStep = _showcaseSteps[_showcaseStepIndex];
                _showcaseStepElapsed += dt;

                switch (activeStep)
                {
                    case VoiceActionKind.StepForward: virtualMoveVel = new Vector3(0f, 0f, 2.5f); break;
                    case VoiceActionKind.StepBack: virtualMoveVel = new Vector3(0f, 0f, -2.4f); break;
                    case VoiceActionKind.CircleLeft: virtualMoveVel = new Vector3(-2.4f, 0f, 0.35f); break;
                    case VoiceActionKind.CircleRight: virtualMoveVel = new Vector3(2.4f, 0f, 0.35f); break;
                }
            }

            _localMoveVelocity = virtualMoveVel;
            EvaluateBoxingStanceCoreAndLegs(
                dt,
                ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref neckRot, ref headRot,
                ref lHip, ref lThigh, ref lKnee, ref lFoot,
                ref rHip, ref rThigh, ref rKnee, ref rFoot);
            _localMoveVelocity = savedVel;

            boxingWeight = Mathf.SmoothStep(0f, 1f, _showcaseEntryBlend);

            if (_showcaseSettlingOut)
            {
                _showcaseExitElapsed += dt;
                float exit01 = Mathf.Clamp01(_showcaseExitElapsed / exitDuration);
                boxingWeight = 1f - Mathf.SmoothStep(0f, 1f, exit01);
                if (exit01 >= 1f) StopShowcaseAction();
            }
            else if (activeStep != VoiceActionKind.None)
            {
                float stepDuration = GetShowcaseStepDuration(activeStep);

                if (VoiceActionBinding.TryGetAttackType(activeStep, out AttackType attack))
                {
                    outAttack = attack;
                    float t01 = Mathf.Clamp01(_showcaseStepElapsed / stepDuration);
                    float windupSplit = IsHeavyWindupAttack(attack) ? 0.36f : 0.24f;
                    float activeSplit = windupSplit + 0.20f;
                    float holdSplit = activeSplit + 0.14f;

                    if (t01 < windupSplit)
                    {
                        outPhase = AttackMotionPhase.Telegraph;
                        outProgress01 = t01 / windupSplit;
                    }
                    else if (t01 < activeSplit)
                    {
                        outPhase = AttackMotionPhase.Active;
                        outProgress01 = (t01 - windupSplit) / (activeSplit - windupSplit);
                        if (!_showcaseStepCueFired)
                        {
                            _showcaseStepCueFired = true;
                            TriggerShowcaseStrikeFeedback(attack);
                        }
                    }
                    else if (t01 < holdSplit)
                    {
                        outPhase = AttackMotionPhase.HitHold;
                        outProgress01 = 1f;
                    }
                    else
                    {
                        outPhase = AttackMotionPhase.Recoil;
                        outProgress01 = (t01 - holdSplit) / Mathf.Max(0.05f, 1f - holdSplit);
                    }

                    ApplyAttackCoreAndLegOffsets(outAttack, outPhase, outProgress01,
                        ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                        ref lHip, ref lKnee, ref lFoot, ref rHip, ref rKnee, ref rFoot);
                }
                else if (VoiceActionBinding.TryGetGuardState(activeStep, out GuardState guard))
                {
                    outGuard = guard;
                    if (!_showcaseStepCueFired)
                    {
                        _showcaseStepCueFired = true;
                        ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 1.4f, 0.55f);
                    }

                    float t01 = Mathf.Clamp01(_showcaseStepElapsed / stepDuration);
                    float env = t01 < 0.18f
                        ? Mathf.SmoothStep(0f, 1f, t01 / 0.18f)
                        : (t01 > 0.78f ? 1f - Mathf.SmoothStep(0f, 1f, (t01 - 0.78f) / 0.22f) : 1f);

                    Vector3 gPelvis = pelvisPos, gSpine = spineRot, gChest = chestRot, gHead = headRot;
                    Vector3 gLHip = lHip, gLKnee = lKnee, gRHip = rHip, gRKnee = rKnee;
                    ApplyGuardCoreAndLegOffsets(guard, ref gPelvis, ref gSpine, ref gChest, ref gHead, ref gLHip, ref gLKnee, ref gRHip, ref gRKnee);

                    pelvisPos = Vector3.Lerp(pelvisPos, gPelvis, env);
                    spineRot = Vector3.Lerp(spineRot, gSpine, env);
                    chestRot = Vector3.Lerp(chestRot, gChest, env);
                    headRot = Vector3.Lerp(headRot, gHead, env);
                }
                else
                {
                    if (!_showcaseStepCueFired)
                    {
                        _showcaseStepCueFired = true;
                        ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 0.9f, 0.60f);
                    }

                    float t01 = Mathf.Clamp01(_showcaseStepElapsed / stepDuration);
                    float pulse = Mathf.Sin(t01 * Mathf.PI);

                    switch (activeStep)
                    {
                        case VoiceActionKind.StepForward:
                            pelvisPos += new Vector3(0f, -0.08f * pulse, 0.26f * pulse);
                            spineRot += new Vector3(12f * pulse, 0f, 0f);
                            break;
                        case VoiceActionKind.StepBack:
                            pelvisPos += new Vector3(0f, -0.07f * pulse, -0.26f * pulse);
                            spineRot += new Vector3(-8f * pulse, 0f, 0f);
                            break;
                        case VoiceActionKind.CircleLeft:
                            pelvisPos += new Vector3(-0.24f * pulse, -0.08f * pulse, 0.05f * pulse);
                            pelvisRot += new Vector3(0f, 18f * pulse, 0f);
                            spineRot += new Vector3(4f * pulse, 0f, 14f * pulse);
                            break;
                        case VoiceActionKind.CircleRight:
                            pelvisPos += new Vector3(0.24f * pulse, -0.08f * pulse, 0.05f * pulse);
                            pelvisRot += new Vector3(0f, -18f * pulse, 0f);
                            spineRot += new Vector3(4f * pulse, 0f, -14f * pulse);
                            break;
                    }
                }

                if (_showcaseStepElapsed >= stepDuration)
                {
                    int completedIdx = _showcaseStepIndex;
                    VoiceActionKind completedKind = activeStep;
                    _showcaseStepIndex++;
                    _showcaseStepElapsed = 0f;
                    _showcaseStepCueFired = false;
                    OnShowcaseStepCompleted?.Invoke(completedIdx, completedKind);

                    if (_showcaseStepIndex >= _showcaseSteps.Count)
                    {
                        _showcaseSettlingOut = true;
                        _showcaseExitElapsed = 0f;
                        OnShowcaseSequenceFinished?.Invoke();
                    }
                    else
                    {
                        OnShowcaseStepStarted?.Invoke(_showcaseStepIndex, _showcaseSteps[_showcaseStepIndex]);
                    }
                }
            }

            BlendCoreAndLegsWithHangarPose(boxingWeight,
                ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref neckRot, ref headRot,
                ref lHip, ref lKnee, ref lFoot, ref rHip, ref rKnee, ref rFoot);
        }

        private void BlendCoreAndLegsWithHangarPose(
            float boxingWeight,
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 neckRot, ref Vector3 headRot,
            ref Vector3 lHip, ref Vector3 lKnee, ref Vector3 lFoot,
            ref Vector3 rHip, ref Vector3 rKnee, ref Vector3 rFoot)
        {
            if (boxingWeight >= 0.999f) return;

            Vector3 hPelvisPos = Vector3.zero, hPelvisRot = Vector3.zero, hSpine = Vector3.zero, hChest = Vector3.zero, hHead = Vector3.zero;
            Vector3 hLHip = Vector3.zero, hLKnee = Vector3.zero, hLFoot = Vector3.zero;
            Vector3 hRHip = Vector3.zero, hRKnee = Vector3.zero, hRFoot = Vector3.zero;

            EvaluateHangarShowcaseCoreAndLegs(
                ref hPelvisPos, ref hPelvisRot, ref hSpine, ref hChest, ref hHead,
                ref hLHip, ref hLKnee, ref hLFoot, ref hRHip, ref hRKnee, ref hRFoot);

            pelvisPos = Vector3.Lerp(hPelvisPos, pelvisPos, boxingWeight);
            pelvisRot = Vector3.Lerp(hPelvisRot, pelvisRot, boxingWeight);
            spineRot = Vector3.Lerp(hSpine, spineRot, boxingWeight);
            chestRot = Vector3.Lerp(hChest, chestRot, boxingWeight);
            neckRot = Vector3.Lerp(Vector3.zero, neckRot, boxingWeight);
            headRot = Vector3.Lerp(hHead, headRot, boxingWeight);
            lHip = Vector3.Lerp(hLHip, lHip, boxingWeight);
            lKnee = Vector3.Lerp(hLKnee, lKnee, boxingWeight);
            lFoot = Vector3.Lerp(hLFoot, lFoot, boxingWeight);
            rHip = Vector3.Lerp(hRHip, rHip, boxingWeight);
            rKnee = Vector3.Lerp(hRKnee, rKnee, boxingWeight);
            rFoot = Vector3.Lerp(hRFoot, rFoot, boxingWeight);
        }

        // ------------------------------------------------------------------
        // Wave 19: 5-Archetype Euphoria Knockdown Physics & Seamless 4-Phase Biomechanical Get-Up
        // ------------------------------------------------------------------

        private void EvaluateKnockdownAndRecoveryPose(
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 headRot,
            ref Vector3 lShoulder, ref Vector3 lUpperArm, ref Vector3 lElbow,
            ref Vector3 rShoulder, ref Vector3 rUpperArm, ref Vector3 rElbow,
            ref Vector3 lHip, ref Vector3 lKnee, ref Vector3 rHip, ref Vector3 rKnee)
        {
            float pelvisHeight = rigRefs != null && rigRefs.Pelvis != null && _restPoses.TryGetValue(rigRefs.Pelvis, out var pRest)
                ? pRest.LocalPosition.y
                : 1.12f;
            float fullDropY = -(pelvisHeight - 0.24f);

            // Evaluate the exact multi-stage Euphoria fall pose at current elapsed time (or terminal resting pose once recovery starts)
            if (_recoveryProgress01 <= 0.005f)
            {
                EvaluateEuphoriaFallAtTime(
                    _fallElapsedSeconds, fullDropY,
                    out pelvisPos, out pelvisRot, out spineRot, out chestRot, out headRot,
                    out lUpperArm, out lElbow, out rUpperArm, out rElbow,
                    out lHip, out lKnee, out rHip, out rKnee);

                _fallenEndPose = new FallenPoseSnapshot
                {
                    PelvisPos = pelvisPos,
                    PelvisRot = pelvisRot,
                    SpineRot = spineRot,
                    ChestRot = chestRot,
                    HeadRot = headRot,
                    LUpperArm = lUpperArm,
                    LElbow = lElbow,
                    RUpperArm = rUpperArm,
                    RElbow = rElbow,
                    LHip = lHip,
                    LKnee = lKnee,
                    RHip = rHip,
                    RKnee = rKnee
                };
                _hasFallenEndPose = true;
                return;
            }

            // Ensure we have the exact resting fallen pose of the active archetype (handles instant recovery tests too!)
            if (!_hasFallenEndPose)
            {
                EvaluateEuphoriaFallAtTime(
                    1.20f, fullDropY,
                    out _fallenEndPose.PelvisPos, out _fallenEndPose.PelvisRot, out _fallenEndPose.SpineRot,
                    out _fallenEndPose.ChestRot, out _fallenEndPose.HeadRot,
                    out _fallenEndPose.LUpperArm, out _fallenEndPose.LElbow, out _fallenEndPose.RUpperArm, out _fallenEndPose.RElbow,
                    out _fallenEndPose.LHip, out _fallenEndPose.LKnee, out _fallenEndPose.RHip, out _fallenEndPose.RKnee);
                _hasFallenEndPose = true;
            }

            // Seamless 4-Phase Biomechanical Boxer Get-Up (ZERO backward jerk, ZERO pop at p = 1.0!)
            float stumbleOffset = _recoveryStumbleDip * 0.12f;
            float p = Mathf.Clamp01(_displayRecoveryP - stumbleOffset * 0.45f);
            float sideDir = _knockdownSideRoll >= 0f ? 1f : -1f;
            float standMirror = southpawMirror;

            // Adaptive roll bias so both supine (back-fall) and prone/side endings roll naturally onto hip -> one-knee tripod
            bool isProneOrSideEnd = _hasCapturedRagdollStartPose
                ? _ragdollStartProneOrSide
                : (_fallArchetype == KnockdownFallArchetype.SolarPlexusFoldCrumple ||
                   _fallArchetype == KnockdownFallArchetype.LegBuckleSweepCollapse ||
                   _fallArchetype == KnockdownFallArchetype.GuardCrushSideTumble);
            float stylePushBias = _recoveryStyle == KnockdownRecoveryStyle.HandPushUp ? 1.15f
                : (_recoveryStyle == KnockdownRecoveryStyle.RollAndStand ? 0.85f : 1.0f);

            // Keyframe A (end of Phase 1, p=0.24): Head lifted, rolled cleanly onto hip, BOTH hands planted firmly onto steel deck
            Vector3 k1PelvisPos = new Vector3(sideDir * 0.06f, fullDropY * 0.84f - stumbleOffset, Mathf.Max(_fallenEndPose.PelvisPos.z, -0.22f));
            Vector3 k1PelvisRot = isProneOrSideEnd
                ? new Vector3(34f, 10f * sideDir, 22f * sideDir)
                : new Vector3(-22f, 24f * sideDir, 44f * sideDir);
            Vector3 k1SpineRot = new Vector3(26f, -8f * sideDir, -14f * sideDir);
            Vector3 k1ChestRot = new Vector3(14f, 0f, 0f);
            Vector3 k1HeadRot = new Vector3(-18f, -14f * sideDir, 0f);
            Vector3 k1LArm = new Vector3(-68f * stylePushBias, 0f, -16f);
            Vector3 k1RArm = new Vector3(-68f * stylePushBias, 0f, 16f);
            Vector3 k1LElbow = new Vector3(-28f, 0f, 0f);
            Vector3 k1RElbow = new Vector3(-28f, 0f, 0f);
            Vector3 k1LHip = new Vector3(-54f, 0f, -10f);
            Vector3 k1RHip = new Vector3(-34f, 0f, 12f);
            Vector3 k1LKnee = new Vector3(72f, 0f, 0f);
            Vector3 k1RKnee = new Vector3(84f, 0f, 0f);

            // Keyframe B (end of Phase 2, p=0.54): One-knee tripod stance, lead foot planted flat, weight shifting FORWARD (never backward!)
            Vector3 k2PelvisPos = new Vector3(0f, fullDropY * 0.50f - stumbleOffset, 0.04f);
            Vector3 k2PelvisRot = new Vector3(22f, 12f * standMirror, 0f);
            Vector3 k2SpineRot = new Vector3(24f, 4f * standMirror, 0f);
            Vector3 k2ChestRot = new Vector3(10f, 2f * standMirror, 0f);
            Vector3 k2HeadRot = new Vector3(-22f, -10f * standMirror, 0f);
            Vector3 k2LArm = new Vector3(-56f, 0f, -10f);
            Vector3 k2RArm = new Vector3(-48f, 0f, 14f);
            Vector3 k2LElbow = new Vector3(-42f, 0f, 0f);
            Vector3 k2RElbow = new Vector3(-52f, 0f, 0f);
            Vector3 k2LHip = new Vector3(-86f, 0f, -8f);
            Vector3 k2RHip = new Vector3(-14f, 0f, 8f);
            Vector3 k2LKnee = new Vector3(92f, 0f, 0f);
            Vector3 k2RKnee = new Vector3(102f, 0f, 0f);

            // Keyframe C (end of Phase 3, p=0.84): Hydraulic legs drive heavy pelvis upright with subtle exertion sway
            Vector3 k3PelvisPos = new Vector3(0f, -0.075f - stumbleOffset * 0.4f, 0.01f);
            Vector3 k3PelvisRot = new Vector3(7f, 15f * standMirror, 0f);
            Vector3 k3SpineRot = new Vector3(11f, 6f * standMirror, 0f);
            Vector3 k3ChestRot = new Vector3(5f, 4f * standMirror, 0f);
            Vector3 k3HeadRot = new Vector3(-6f, -12f * standMirror, 0f);
            Vector3 k3LArm = new Vector3(-44f, 0f, 8f);
            Vector3 k3RArm = new Vector3(-38f, 0f, -10f);
            Vector3 k3LElbow = new Vector3(-64f, 0f, 0f);
            Vector3 k3RElbow = new Vector3(-76f, 0f, 0f);
            Vector3 k3LHip = new Vector3(-22f, 0f, -6f);
            Vector3 k3RHip = new Vector3(8f, 0f, 6f);
            Vector3 k3LKnee = new Vector3(28f, 0f, 0f);
            Vector3 k3RKnee = new Vector3(24f, 0f, 0f);

            // Keyframe D (end of Phase 4, p=1.00): Exact ready boxing guard matching EvaluateBoxingStanceCoreAndLegs (ZERO pop!)
            Vector3 k4PelvisPos = new Vector3(0f, -0.045f, 0f);
            Vector3 k4PelvisRot = new Vector3(4f, 16f * standMirror, 0f);
            Vector3 k4SpineRot = new Vector3(8f, 6f * standMirror, 0f);
            Vector3 k4ChestRot = new Vector3(4f, 4f * standMirror, 0f);
            Vector3 k4HeadRot = new Vector3(-4f, -16f * standMirror, 0f);
            Vector3 k4LArm = new Vector3(-48f, 0f, 12f);
            Vector3 k4RArm = new Vector3(-42f, 0f, -14f);
            Vector3 k4LElbow = new Vector3(-76f, 0f, 0f);
            Vector3 k4RElbow = new Vector3(-88f, 0f, 0f);
            Vector3 k4LHip = new Vector3(-18f, 0f, -6f);
            Vector3 k4RHip = new Vector3(10f, 0f, 6f);
            Vector3 k4LKnee = new Vector3(24f, 0f, 0f);
            Vector3 k4RKnee = new Vector3(22f, 0f, 0f);

            if (p < 0.24f)
            {
                float u = Mathf.SmoothStep(0f, 1f, p / 0.24f);
                pelvisPos = Vector3.Lerp(_fallenEndPose.PelvisPos, k1PelvisPos, u);
                pelvisRot = Vector3.Lerp(_fallenEndPose.PelvisRot, k1PelvisRot, u);
                spineRot = Vector3.Lerp(_fallenEndPose.SpineRot, k1SpineRot, u);
                chestRot = Vector3.Lerp(_fallenEndPose.ChestRot, k1ChestRot, u);
                headRot = Vector3.Lerp(_fallenEndPose.HeadRot, k1HeadRot, u);
                lUpperArm = Vector3.Lerp(_fallenEndPose.LUpperArm, k1LArm, u);
                rUpperArm = Vector3.Lerp(_fallenEndPose.RUpperArm, k1RArm, u);
                lElbow = Vector3.Lerp(_fallenEndPose.LElbow, k1LElbow, u);
                rElbow = Vector3.Lerp(_fallenEndPose.RElbow, k1RElbow, u);
                lHip = Vector3.Lerp(_fallenEndPose.LHip, k1LHip, u);
                rHip = Vector3.Lerp(_fallenEndPose.RHip, k1RHip, u);
                lKnee = Vector3.Lerp(_fallenEndPose.LKnee, k1LKnee, u);
                rKnee = Vector3.Lerp(_fallenEndPose.RKnee, k1RKnee, u);
            }
            else if (p < 0.54f)
            {
                float u = Mathf.SmoothStep(0f, 1f, (p - 0.24f) / 0.30f);
                pelvisPos = Vector3.Lerp(k1PelvisPos, k2PelvisPos, u);
                pelvisRot = Vector3.Lerp(k1PelvisRot, k2PelvisRot, u);
                spineRot = Vector3.Lerp(k1SpineRot, k2SpineRot, u);
                chestRot = Vector3.Lerp(k1ChestRot, k2ChestRot, u);
                headRot = Vector3.Lerp(k1HeadRot, k2HeadRot, u);
                lUpperArm = Vector3.Lerp(k1LArm, k2LArm, u);
                rUpperArm = Vector3.Lerp(k1RArm, k2RArm, u);
                lElbow = Vector3.Lerp(k1LElbow, k2LElbow, u);
                rElbow = Vector3.Lerp(k1RElbow, k2RElbow, u);
                lHip = Vector3.Lerp(k1LHip, k2LHip, u);
                rHip = Vector3.Lerp(k1RHip, k2RHip, u);
                lKnee = Vector3.Lerp(k1LKnee, k2LKnee, u);
                rKnee = Vector3.Lerp(k1RKnee, k2RKnee, u);
            }
            else if (p < 0.84f)
            {
                float u = Mathf.SmoothStep(0f, 1f, (p - 0.54f) / 0.30f);
                float exertionSway = Mathf.Sin(u * Mathf.PI) * 5.2f * sideDir;
                pelvisPos = Vector3.Lerp(k2PelvisPos, k3PelvisPos, u) + new Vector3(exertionSway * 0.008f, 0f, 0f);
                pelvisRot = Vector3.Lerp(k2PelvisRot, k3PelvisRot, u) + new Vector3(0f, 0f, exertionSway * 0.65f);
                spineRot = Vector3.Lerp(k2SpineRot, k3SpineRot, u) + new Vector3(0f, 0f, -exertionSway * 0.45f);
                chestRot = Vector3.Lerp(k2ChestRot, k3ChestRot, u);
                headRot = Vector3.Lerp(k2HeadRot, k3HeadRot, u);
                lUpperArm = Vector3.Lerp(k2LArm, k3LArm, u);
                rUpperArm = Vector3.Lerp(k2RArm, k3RArm, u);
                lElbow = Vector3.Lerp(k2LElbow, k3LElbow, u);
                rElbow = Vector3.Lerp(k2RElbow, k3RElbow, u);
                lHip = Vector3.Lerp(k2LHip, k3LHip, u);
                rHip = Vector3.Lerp(k2RHip, k3RHip, u);
                lKnee = Vector3.Lerp(k2LKnee, k3LKnee, u);
                rKnee = Vector3.Lerp(k2RKnee, k3RKnee, u);
            }
            else
            {
                float u = Mathf.SmoothStep(0f, 1f, (p - 0.84f) / 0.16f);
                // Crisp +/-12 deg stun head-shake that damps cleanly to 0 at u=1.0 -> ZERO pop!
                float headShake = Mathf.Sin(u * Mathf.PI * 3.0f) * (1f - u) * 12f;
                pelvisPos = Vector3.Lerp(k3PelvisPos, k4PelvisPos, u);
                pelvisRot = Vector3.Lerp(k3PelvisRot, k4PelvisRot, u);
                spineRot = Vector3.Lerp(k3SpineRot, k4SpineRot, u);
                chestRot = Vector3.Lerp(k3ChestRot, k4ChestRot, u);
                headRot = Vector3.Lerp(k3HeadRot, k4HeadRot, u) + new Vector3(0f, headShake, headShake * 0.25f);
                lUpperArm = Vector3.Lerp(k3LArm, k4LArm, u);
                rUpperArm = Vector3.Lerp(k3RArm, k4RArm, u);
                lElbow = Vector3.Lerp(k3LElbow, k4LElbow, u);
                rElbow = Vector3.Lerp(k3RElbow, k4RElbow, u);
                lHip = Vector3.Lerp(k3LHip, k4LHip, u);
                rHip = Vector3.Lerp(k3RHip, k4RHip, u);
                lKnee = Vector3.Lerp(k3LKnee, k4LKnee, u);
                rKnee = Vector3.Lerp(k3RKnee, k4RKnee, u);
            }
        }

        private void EvaluateEuphoriaFallAtTime(
            float tSec,
            float fullDropY,
            out Vector3 pelvisPos, out Vector3 pelvisRot, out Vector3 spineRot, out Vector3 chestRot, out Vector3 headRot,
            out Vector3 lUpperArm, out Vector3 lElbow, out Vector3 rUpperArm, out Vector3 rElbow,
            out Vector3 lHip, out Vector3 lKnee, out Vector3 rHip, out Vector3 rKnee)
        {
            pelvisPos = Vector3.zero;
            pelvisRot = Vector3.zero;
            spineRot = Vector3.zero;
            chestRot = Vector3.zero;
            headRot = Vector3.zero;
            lUpperArm = Vector3.zero;
            lElbow = Vector3.zero;
            rUpperArm = Vector3.zero;
            rElbow = Vector3.zero;
            lHip = Vector3.zero;
            lKnee = Vector3.zero;
            rHip = Vector3.zero;
            rKnee = Vector3.zero;

            float side = _fallHitLeftSide ? -1f : 1f;
            float rollDir = _knockdownSideRoll >= 0f ? 1f : -1f;
            Vector3 kDir = _fallKnockDirLocal.sqrMagnitude > 1e-4f ? _fallKnockDirLocal : Vector3.back;
            bool isHookHead = _fallKnockAttack == AttackType.LeftHook || _fallKnockAttack == AttackType.RightHook || _fallKnockAttack == AttackType.RoundhouseKick;

            switch (_fallArchetype)
            {
                case KnockdownFallArchetype.HeadSnappedStunCollapse:
                {
                    float sA = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tSec / 0.24f));
                    float sB = Mathf.Clamp01((tSec - 0.24f) / 0.41f);
                    float gravB = sB * sB;
                    float sC = Mathf.Clamp01((tSec - 0.65f) / 0.53f);
                    float bounce = sC > 0f ? Mathf.Sin(sC * Mathf.PI * 2.2f) * 0.06f * (1f - sC) : 0f;

                    // Stage A (0..0.24s): Head snaps 62 deg strictly along knockDir, chest arches, guard drops, stagger step
                    Vector3 posA = new Vector3(kDir.x * 0.16f, -0.06f, kDir.z * 0.20f) * sA;
                    Vector3 headSnapA = isHookHead
                        ? new Vector3(-34f * sA, 64f * side * sA, -32f * side * sA)
                        : new Vector3(-62f * sA, 18f * side * sA, -12f * side * sA);
                    Vector3 chestArchA = new Vector3(-22f * sA, 18f * side * sA, -8f * side * sA);

                    // Stage B (0.24..0.65s): Hydraulic knees buckle inward & ballistic gravity drop along knockDir
                    Vector3 endPos = new Vector3(kDir.x * 0.36f, fullDropY + bounce, Mathf.Min(-0.46f, kDir.z * 0.56f));
                    pelvisPos = Vector3.Lerp(posA, endPos, gravB);
                    pelvisRot = Vector3.Lerp(new Vector3(-12f * sA, 10f * side * sA, 4f * side * sA), new Vector3(-84f, 12f * side, 16f * rollDir), gravB);
                    spineRot = Vector3.Lerp(new Vector3(-14f * sA, 0f, 0f), new Vector3(8f, 6f * side, 0f), gravB);
                    chestRot = Vector3.Lerp(chestArchA, new Vector3(6f, 8f * side, 0f), gravB);
                    headRot = Vector3.Lerp(headSnapA, new Vector3(14f, 34f * rollDir, 18f * rollDir), Mathf.SmoothStep(0f, 1f, sC));

                    lUpperArm = Vector3.Lerp(new Vector3(-14f * sA, 0f, -32f * sA), new Vector3(-22f, 0f, -58f), gravB);
                    rUpperArm = Vector3.Lerp(new Vector3(-12f * sA, 0f, 28f * sA), new Vector3(-16f, 0f, 44f), gravB);
                    lElbow = Vector3.Lerp(new Vector3(-38f * sA, 0f, 0f), new Vector3(-18f, 0f, 0f), gravB);
                    rElbow = Vector3.Lerp(new Vector3(-34f * sA, 0f, 0f), new Vector3(-32f, 0f, 0f), gravB);

                    float bucklePeak = Mathf.Sin(sB * Mathf.PI);
                    lHip = Vector3.Lerp(new Vector3(-18f * sA, 0f, -6f), new Vector3(-12f, 0f, -16f), gravB) + new Vector3(-24f * bucklePeak, 0f, 14f * bucklePeak);
                    rHip = Vector3.Lerp(new Vector3(-14f * sA, 0f, 6f), new Vector3(-22f, 0f, 18f), gravB) + new Vector3(-24f * bucklePeak, 0f, -14f * bucklePeak);
                    lKnee = Vector3.Lerp(new Vector3(24f * sA, 0f, 0f), new Vector3(18f, 0f, 0f), gravB) + new Vector3(58f * bucklePeak, 0f, 0f);
                    rKnee = Vector3.Lerp(new Vector3(22f * sA, 0f, 0f), new Vector3(34f, 0f, 0f), gravB) + new Vector3(54f * bucklePeak, 0f, 0f);

                    if (tSec >= 0.65f && !_fallBodySlamEmitted)
                    {
                        EmitKnockdownFloorImpact(isKneeOnly: false, scale: 1.25f);
                    }
                    break;
                }

                case KnockdownFallArchetype.LegBuckleSweepCollapse:
                {
                    float sA = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tSec / 0.28f));
                    float sB = Mathf.Clamp01((tSec - 0.28f) / 0.57f);
                    float gravB = sB * sB;
                    float sC = Mathf.Clamp01((tSec - 0.85f) / 0.25f);
                    float bounce = sC > 0f ? Mathf.Sin(sC * Mathf.PI * 2.0f) * 0.045f * (1f - sC) : 0f;

                    // Stage A (0..0.28s): Exact struck leg collapses 95 deg inward/sideways, pelvis rolls 35 deg, arms windmill
                    Vector3 posA = new Vector3(side * 0.14f, fullDropY * 0.42f, -0.06f) * sA;
                    Vector3 endPos = new Vector3(side * 0.34f, fullDropY + bounce, -0.18f);
                    pelvisPos = Vector3.Lerp(posA, endPos, gravB);
                    pelvisRot = Vector3.Lerp(new Vector3(14f * sA, 16f * side * sA, 35f * side * sA), new Vector3(-26f, 28f * side, 78f * side), gravB);
                    spineRot = Vector3.Lerp(new Vector3(18f * sA, -12f * side * sA, -18f * side * sA), new Vector3(14f, -10f * side, 12f * side), gravB);
                    chestRot = Vector3.Lerp(new Vector3(10f * sA, 0f, -14f * side * sA), new Vector3(8f, 0f, 10f * side), gravB);
                    headRot = Vector3.Lerp(new Vector3(16f * sA, -22f * side * sA, -16f * side * sA), new Vector3(12f, -26f * side, 22f * side), gravB);

                    // Windmill arms -> splayed on side
                    lUpperArm = Vector3.Lerp(new Vector3(-36f * sA, 0f, -72f * sA), new Vector3(-26f, 0f, -52f), gravB);
                    rUpperArm = Vector3.Lerp(new Vector3(-24f * sA, 0f, 76f * sA), new Vector3(-38f, 0f, 48f), gravB);
                    lElbow = Vector3.Lerp(new Vector3(-22f * sA, 0f, 0f), new Vector3(-34f, 0f, 0f), gravB);
                    rElbow = Vector3.Lerp(new Vector3(-18f * sA, 0f, 0f), new Vector3(-42f, 0f, 0f), gravB);

                    // Exact struck leg buckles 95 deg inward FIRST while opposite leg stumbles wide!
                    if (_fallHitLeftSide)
                    {
                        lHip = Vector3.Lerp(new Vector3(-38f * sA, 0f, 26f * sA), new Vector3(-32f, 0f, 18f), gravB);
                        lKnee = Vector3.Lerp(new Vector3(95f * sA, 0f, 0f), new Vector3(88f, 0f, 0f), gravB);
                        rHip = Vector3.Lerp(new Vector3(-14f * sA, 0f, 22f * sA), new Vector3(-18f, 0f, 16f), gravB);
                        rKnee = Vector3.Lerp(new Vector3(32f * sA, 0f, 0f), new Vector3(44f, 0f, 0f), gravB);
                    }
                    else
                    {
                        rHip = Vector3.Lerp(new Vector3(-38f * sA, 0f, -26f * sA), new Vector3(-32f, 0f, -18f), gravB);
                        rKnee = Vector3.Lerp(new Vector3(95f * sA, 0f, 0f), new Vector3(88f, 0f, 0f), gravB);
                        lHip = Vector3.Lerp(new Vector3(-14f * sA, 0f, -22f * sA), new Vector3(-18f, 0f, -16f), gravB);
                        lKnee = Vector3.Lerp(new Vector3(32f * sA, 0f, 0f), new Vector3(44f, 0f, 0f), gravB);
                    }

                    if (tSec >= 0.34f && !_fallKneeSlamEmitted) EmitKnockdownFloorImpact(isKneeOnly: true, scale: 0.90f);
                    if (tSec >= 0.82f && !_fallBodySlamEmitted) EmitKnockdownFloorImpact(isKneeOnly: false, scale: 1.15f);
                    break;
                }

                case KnockdownFallArchetype.SolarPlexusFoldCrumple:
                {
                    float sA = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tSec / 0.32f));
                    float sKneel = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((tSec - 0.32f) / 0.20f));
                    // 0.18s agonizing kneel pause (0.52..0.70s), then forward/side pitch onto steel deck (0.70..1.05s)
                    float sPitch = Mathf.Clamp01((tSec - 0.66f) / 0.34f);
                    float gravPitch = sPitch * sPitch;
                    float sBounce = Mathf.Clamp01((tSec - 0.96f) / 0.20f);
                    float bounce = sBounce > 0f ? Mathf.Sin(sBounce * Mathf.PI * 2.0f) * 0.04f * (1f - sBounce) : 0f;

                    Vector3 posFold = new Vector3(0f, -0.18f, -0.06f) * sA;
                    Vector3 posKneel = new Vector3(0f, fullDropY * 0.56f, 0.08f);
                    Vector3 posDeck = new Vector3(rollDir * 0.22f, fullDropY + bounce, 0.32f);

                    Vector3 p1 = Vector3.Lerp(posFold, posKneel, sKneel);
                    pelvisPos = Vector3.Lerp(p1, posDeck, gravPitch);

                    Vector3 rotKneel = new Vector3(24f, 0f, 6f * rollDir);
                    Vector3 rotDeck = new Vector3(68f, 18f * rollDir, 44f * rollDir);
                    pelvisRot = Vector3.Lerp(Vector3.Lerp(new Vector3(12f * sA, 0f, 0f), rotKneel, sKneel), rotDeck, gravPitch);

                    // Stage A: Spine + Chest fold sharply forward 58 deg, arms clutch over reactor core!
                    spineRot = Vector3.Lerp(new Vector3(36f * sA, 0f, 0f), new Vector3(22f, 0f, 12f * rollDir), gravPitch);
                    chestRot = Vector3.Lerp(new Vector3(22f * sA, 0f, 0f), new Vector3(12f, 0f, 8f * rollDir), gravPitch);
                    headRot = Vector3.Lerp(new Vector3(28f * sA, 0f, 0f), new Vector3(16f, 32f * rollDir, 14f * rollDir), gravPitch);

                    // Arms clutch core tightly during fold & kneel, then splay asymmetrically on deck
                    lUpperArm = Vector3.Lerp(new Vector3(-52f * sA, 0f, 28f * sA), new Vector3(-36f, 0f, -38f), gravPitch);
                    rUpperArm = Vector3.Lerp(new Vector3(-52f * sA, 0f, -28f * sA), new Vector3(-48f, 0f, 24f), gravPitch);
                    lElbow = Vector3.Lerp(new Vector3(-98f * sA, 0f, 0f), new Vector3(-46f, 0f, 0f), gravPitch);
                    rElbow = Vector3.Lerp(new Vector3(-98f * sA, 0f, 0f), new Vector3(-74f, 0f, 0f), gravPitch);

                    // Drop onto BOTH knees first!
                    lHip = Vector3.Lerp(new Vector3(-24f * sA, 0f, -8f), new Vector3(-52f, 0f, -12f), sKneel);
                    rHip = Vector3.Lerp(new Vector3(-24f * sA, 0f, 8f), new Vector3(-52f, 0f, 12f), sKneel);
                    lKnee = Vector3.Lerp(new Vector3(36f * sA, 0f, 0f), new Vector3(106f, 0f, 0f), sKneel);
                    rKnee = Vector3.Lerp(new Vector3(36f * sA, 0f, 0f), new Vector3(106f, 0f, 0f), sKneel);

                    if (tSec >= 0.48f && !_fallKneeSlamEmitted) EmitKnockdownFloorImpact(isKneeOnly: true, scale: 0.95f);
                    if (tSec >= 0.96f && !_fallBodySlamEmitted) EmitKnockdownFloorImpact(isKneeOnly: false, scale: 1.20f);
                    break;
                }

                case KnockdownFallArchetype.UppercutLaunchCollapse:
                {
                    float sA = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tSec / 0.24f));
                    float sB = Mathf.Clamp01((tSec - 0.24f) / 0.44f);
                    float gravB = sB * sB;
                    float sC = Mathf.Clamp01((tSec - 0.68f) / 0.47f);
                    float bounce = sC > 0f ? Mathf.Sin(sC * Mathf.PI * 2.4f) * 0.068f * (1f - sC) : 0f;

                    // Stage A (0..0.24s): Violent -65 deg skyward chin launch + +0.08m toe-lift!
                    Vector3 posLaunch = new Vector3(0f, 0.08f * Mathf.Sin(sA * Mathf.PI * 0.75f), -0.16f * sA);
                    Vector3 posFlat = new Vector3(0f, fullDropY + bounce, -0.62f);
                    pelvisPos = Vector3.Lerp(posLaunch, posFlat, gravB);
                    pelvisRot = Vector3.Lerp(new Vector3(-24f * sA, 0f, 0f), new Vector3(-86f, 0f, 8f * rollDir), gravB);
                    spineRot = Vector3.Lerp(new Vector3(-24f * sA, 0f, 0f), new Vector3(4f, 0f, 0f), gravB);
                    chestRot = Vector3.Lerp(new Vector3(-28f * sA, 0f, 0f), new Vector3(4f, 0f, 0f), gravB);
                    headRot = Vector3.Lerp(new Vector3(-65f * sA, 0f, 0f), new Vector3(12f, 22f * rollDir, 0f), Mathf.SmoothStep(0f, 1f, sC));

                    lUpperArm = Vector3.Lerp(new Vector3(-54f * sA, 0f, -68f * sA), new Vector3(-16f, 0f, -62f), gravB);
                    rUpperArm = Vector3.Lerp(new Vector3(-54f * sA, 0f, 68f * sA), new Vector3(-18f, 0f, 62f), gravB);
                    lElbow = Vector3.Lerp(new Vector3(-18f * sA, 0f, 0f), new Vector3(-14f, 0f, 0f), gravB);
                    rElbow = Vector3.Lerp(new Vector3(-18f * sA, 0f, 0f), new Vector3(-16f, 0f, 0f), gravB);

                    lHip = Vector3.Lerp(new Vector3(10f * sA, 0f, -10f), new Vector3(-10f, 0f, -16f), gravB);
                    rHip = Vector3.Lerp(new Vector3(10f * sA, 0f, 10f), new Vector3(-14f, 0f, 16f), gravB);
                    lKnee = Vector3.Lerp(new Vector3(12f * sA, 0f, 0f), new Vector3(16f, 0f, 0f), gravB);
                    rKnee = Vector3.Lerp(new Vector3(12f * sA, 0f, 0f), new Vector3(22f, 0f, 0f), gravB);

                    if (tSec >= 0.68f && !_fallBodySlamEmitted) EmitKnockdownFloorImpact(isKneeOnly: false, scale: 1.40f);
                    break;
                }

                case KnockdownFallArchetype.GuardCrushSideTumble:
                default:
                {
                    float sA = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tSec / 0.32f));
                    float sB = Mathf.Clamp01((tSec - 0.32f) / 0.50f);
                    float gravB = sB * sB;
                    float sC = Mathf.Clamp01((tSec - 0.82f) / 0.25f);
                    float bounce = sC > 0f ? Mathf.Sin(sC * Mathf.PI * 2.0f) * 0.052f * (1f - sC) : 0f;

                    // Stage A (0..0.32s): Spins 62 deg around spine along hook torque with guard blown wide open
                    Vector3 posSpin = new Vector3(side * 0.18f, -0.14f, -0.14f) * sA;
                    Vector3 posTumble = new Vector3(side * 0.42f, fullDropY + bounce, -0.34f);
                    pelvisPos = Vector3.Lerp(posSpin, posTumble, gravB);
                    pelvisRot = Vector3.Lerp(new Vector3(-10f * sA, 62f * side * sA, 24f * side * sA), new Vector3(-42f, 66f * side, 76f * side), gravB);
                    spineRot = Vector3.Lerp(new Vector3(8f * sA, 22f * side * sA, 16f * side * sA), new Vector3(14f, 16f * side, 12f * side), gravB);
                    chestRot = Vector3.Lerp(new Vector3(6f * sA, 18f * side * sA, 10f * side * sA), new Vector3(8f, 12f * side, 0f), gravB);
                    headRot = Vector3.Lerp(new Vector3(-14f * sA, -28f * side * sA, 18f * side * sA), new Vector3(14f, -20f * side, 24f * side), gravB);

                    lUpperArm = Vector3.Lerp(new Vector3(-28f * sA, 0f, -76f * sA), new Vector3(-22f, 0f, -58f), gravB);
                    rUpperArm = Vector3.Lerp(new Vector3(-28f * sA, 0f, 76f * sA), new Vector3(-34f, 0f, 54f), gravB);
                    lElbow = Vector3.Lerp(new Vector3(-26f * sA, 0f, 0f), new Vector3(-32f, 0f, 0f), gravB);
                    rElbow = Vector3.Lerp(new Vector3(-26f * sA, 0f, 0f), new Vector3(-48f, 0f, 0f), gravB);

                    lHip = Vector3.Lerp(new Vector3(-22f * sA, 0f, -12f), new Vector3(-28f, 0f, -18f), gravB);
                    rHip = Vector3.Lerp(new Vector3(-18f * sA, 0f, 14f), new Vector3(-16f, 0f, 22f), gravB);
                    lKnee = Vector3.Lerp(new Vector3(44f * sA, 0f, 0f), new Vector3(52f, 0f, 0f), gravB);
                    rKnee = Vector3.Lerp(new Vector3(38f * sA, 0f, 0f), new Vector3(36f, 0f, 0f), gravB);

                    if (tSec >= 0.80f && !_fallBodySlamEmitted) EmitKnockdownFloorImpact(isKneeOnly: false, scale: 1.25f);
                    break;
                }
            }
        }

        private void EmitKnockdownFloorImpact(bool isKneeOnly, float scale)
        {
            if (isKneeOnly) _fallKneeSlamEmitted = true;
            else _fallBodySlamEmitted = true;

            Vector3 impactPos = rigRefs != null && rigRefs.Pelvis != null ? rigRefs.Pelvis.position : transform.position;
            impactPos.y = 0.005f;

            FighterController.RequestFloorBattleMark(impactPos, -transform.forward, isOilLeak: !isKneeOnly && scale > 1.2f, scale);
            int fIdx = rigRefs != null ? rigRefs.FighterIndex : 0;
            CombatEvents.RaiseFootstepPlanted(fIdx, impactPos, isKneeOnly ? 0.95f : 1.35f);
            ServiceHub.CombatVfx?.SpawnHitSparks(new AttackHitInfo
            {
                DefenderIndex = fIdx,
                TargetPart = isKneeOnly ? BodyPartId.Legs : BodyPartId.TorsoCore,
                HitPoint = impactPos + Vector3.up * 0.04f,
                HitNormal = Vector3.up,
                FinalDamage = isKneeOnly ? 10f : 22f,
                WasCritical = !isKneeOnly,
                Timestamp = Time.time
            });
            ServiceHub.CameraDirector?.TriggerCameraShake(isKneeOnly ? 0.14f : 0.28f, isKneeOnly ? 0.12f : 0.22f);
        }

        /// <summary>
        /// Wave 19: Ensures ZERO skeleton joints ever clip below the steel ring floor (Y >= minWorldY)
        /// during any of the 5 Euphoria fall archetypes or 4 biomechanical get-up phases (0-GC).
        /// </summary>
        private void EnforceKnockdownJointFloorClearance(float minWorldY)
        {
            if (rigRefs == null || rigRefs.Pelvis == null) return;

            float lowestY = float.MaxValue;
            CheckJointMinY(rigRefs.Pelvis, ref lowestY, 0.14f);
            CheckJointMinY(rigRefs.Spine, ref lowestY, 0.14f);
            CheckJointMinY(rigRefs.ChestCore, ref lowestY, 0.16f);
            CheckJointMinY(rigRefs.Head, ref lowestY, 0.13f);
            CheckJointMinY(rigRefs.LeftShoulder, ref lowestY, 0.12f);
            CheckJointMinY(rigRefs.RightShoulder, ref lowestY, 0.12f);
            CheckJointMinY(rigRefs.LeftElbow, ref lowestY, 0.09f);
            CheckJointMinY(rigRefs.RightElbow, ref lowestY, 0.09f);
            CheckJointMinY(rigRefs.LeftFist, ref lowestY, 0.10f);
            CheckJointMinY(rigRefs.RightFist, ref lowestY, 0.10f);
            CheckJointMinY(rigRefs.LeftKnee, ref lowestY, 0.11f);
            CheckJointMinY(rigRefs.RightKnee, ref lowestY, 0.11f);
            CheckJointMinY(rigRefs.LeftFoot, ref lowestY, 0.13f);
            CheckJointMinY(rigRefs.RightFoot, ref lowestY, 0.13f);

            if (lowestY < minWorldY)
            {
                float lift = minWorldY - lowestY;
                rigRefs.Pelvis.position += Vector3.up * lift;
            }
        }

        private static void CheckJointMinY(Transform t, ref float lowestY, float radiusOffset = 0.09f)
        {
            if (t == null) return;
            float y = t.position.y - radiusOffset;
            if (y < lowestY) lowestY = y;
        }

        // ------------------------------------------------------------------
        // Math & Event Helpers
        // ------------------------------------------------------------------

        public static bool IsKickAttack(AttackType attack)
        {
            return attack == AttackType.LowLegKick ||
                   attack == AttackType.FrontPushKick ||
                   attack == AttackType.RoundhouseKick ||
                   attack == AttackType.KneeStrike;
        }

        public static bool IsHeavyWindupAttack(AttackType attack)
        {
            return attack == AttackType.RightHook ||
                   attack == AttackType.BodyRip ||
                   attack == AttackType.Uppercut ||
                   attack == AttackType.RoundhouseKick ||
                   attack == AttackType.OverdriveHaymaker;
        }

        private static float ExponentialSnapEaseOut(float t, float sharpness)
        {
            t = Mathf.Clamp01(t);
            if (t >= 1f) return 1f;
            float denom = 1f - Mathf.Exp(-sharpness);
            return denom > 1e-5f ? (1f - Mathf.Exp(-sharpness * t)) / denom : t;
        }

        private static Vector3 EvaluateQuadraticBezier(Vector3 p0, Vector3 p1, Vector3 p2, float t)
        {
            float u = 1f - t;
            return (u * u) * p0 + (2f * u * t) * p1 + (t * t) * p2;
        }

        private static float GetShowcaseStepDuration(VoiceActionKind step)
        {
            switch (step)
            {
                case VoiceActionKind.LeftJab: return 0.56f;
                case VoiceActionKind.RightCross: return 0.72f;
                case VoiceActionKind.LeftHook: return 0.76f;
                case VoiceActionKind.RightHook:
                case VoiceActionKind.BodyRip: return 0.90f;
                case VoiceActionKind.Uppercut:
                case VoiceActionKind.RoundhouseKick: return 0.98f;
                case VoiceActionKind.OverdriveHaymaker: return 1.15f;
                case VoiceActionKind.LowLegKick:
                case VoiceActionKind.FrontPushKick:
                case VoiceActionKind.KneeStrike: return 0.78f;
                case VoiceActionKind.HighGuard:
                case VoiceActionKind.LowGuard: return 0.74f;
                case VoiceActionKind.SlipLeft:
                case VoiceActionKind.SlipRight: return 0.64f;
                default: return 0.64f;
            }
        }

        private void TriggerShowcaseStrikeFeedback(AttackType attack)
        {
            Transform strikeOrigin = rigRefs != null ? rigRefs.RightFist : null;
            bool isKick = IsKickAttack(attack);
            bool isLeft = attack == AttackType.LeftJab || attack == AttackType.LeftHook || attack == AttackType.BodyRip;
            bool isHeavy = IsHeavyWindupAttack(attack) || attack == AttackType.KneeStrike;

            if (rigRefs != null)
            {
                if (attack == AttackType.KneeStrike) strikeOrigin = rigRefs.RightKnee != null ? rigRefs.RightKnee : rigRefs.RightShin;
                else if (isKick) strikeOrigin = rigRefs.RightFoot != null ? rigRefs.RightFoot : rigRefs.RightShin;
                else if (isLeft) strikeOrigin = rigRefs.LeftFist != null ? rigRefs.LeftFist : rigRefs.LeftForearm;
                else strikeOrigin = rigRefs.RightFist != null ? rigRefs.RightFist : rigRefs.RightForearm;
            }

            Vector3 originPos = strikeOrigin != null
                ? strikeOrigin.position + transform.forward * 0.14f
                : transform.position + Vector3.up * (isKick ? 0.95f : 1.55f) + transform.forward * 0.75f;

            ServiceHub.CombatAudio?.PlayServoWhir(originPos, isHeavy ? 0.95f : 0.68f);

            var showcaseHit = new AttackHitInfo
            {
                AttackerIndex = rigRefs != null ? rigRefs.FighterIndex : 0,
                DefenderIndex = 1,
                Attack = attack,
                TargetPart = isKick ? BodyPartId.Legs : BodyPartId.Head,
                RawDamage = isHeavy ? 22f : 12f,
                FinalDamage = isHeavy ? 22f : 12f,
                WasBlocked = false,
                WasCritical = isHeavy,
                HitPoint = originPos,
                HitNormal = -transform.forward,
                ImpactImpulse = transform.forward * (isHeavy ? 5.5f : 3.2f),
                Timestamp = Time.time
            };
            ServiceHub.CombatVfx?.SpawnHitSparks(showcaseHit);
        }

        private void RegisterJoint(Transform joint)
        {
            if (joint == null || _restPoses.ContainsKey(joint)) return;
            _restPoses[joint] = new JointRestPose
            {
                Joint = joint,
                LocalPosition = joint.localPosition,
                LocalRotation = joint.localRotation
            };
            _currentEulerOffsets[joint] = Vector3.zero;
        }

        private void ApplyJointRotation(Transform joint, Vector3 targetEulerOffset, float lerpFactor)
        {
            if (joint == null || !_restPoses.TryGetValue(joint, out var rest)) return;

            Vector3 current = _currentEulerOffsets.TryGetValue(joint, out var prev) ? prev : Vector3.zero;
            Vector3 blended = Vector3.Lerp(current, targetEulerOffset, lerpFactor);
            _currentEulerOffsets[joint] = blended;
            joint.localRotation = rest.LocalRotation * Quaternion.Euler(blended);
        }

        private void HandleReplayStarted(AttackHitInfo hit, float slowMoScale)
        {
            PauseProceduralOverrides(true);
        }

        private void HandleReplayEnded()
        {
            PauseProceduralOverrides(false);
        }

        private void HandleGamePhaseChanged(GameMatchPhase previousPhase, GameMatchPhase newPhase)
        {
            SetMatchPhase(newPhase);
        }
    }
}

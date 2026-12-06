using System;
using System.Collections.Generic;
using UnityEngine;
using Steelbond.Core;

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

    /// <summary>
    /// Weighty procedural boxing animator driving all 29 articulated joints of RobotRigRefs
    /// with zero external animation clips:
    /// - Boxing guard idle & movement-synced footwork stride
    /// - 7 distinct high-impact punch arcs (Telegraph -> Snap Extension -> Hit-Hold -> Recoil)
    /// - 4 defensive poses (HighGuard, LowGuard, SlipLeft, SlipRight)
    /// - Directional hit-flinch per BodyPartId
    /// - Live limb-damage posture degradation (drooping arms, limping legs, twitching head)
    /// - Dramatic knockdown fall & all 3 KnockdownRecoveryStyle animations
    /// - Clean PauseProceduralOverrides(bool) for Slow-Mo Knockdown Replay scrubbing
    /// </summary>
    [DisallowMultipleComponent]
    public class ProceduralBoxingAnimator : MonoBehaviour
    {
        private struct JointRestPose
        {
            public Transform Joint;
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
        }

        [Header("References")]
        [SerializeField] private RobotRigRefs rigRefs;
        [SerializeField] private LimbDamageController limbDamage;

        [Header("Procedural Tuning")]
        [SerializeField] private float blendSharpness = 16f;
        [SerializeField] private float idleBobFrequency = 2.65f;
        [SerializeField] private float strideFrequency = 6.2f;
        [SerializeField] private float southpawMirror = 1f; // +1 orthodox (left lead), -1 southpaw

        private readonly Dictionary<Transform, JointRestPose> _restPoses = new Dictionary<Transform, JointRestPose>(32);
        private readonly Dictionary<Transform, Vector3> _currentEulerOffsets = new Dictionary<Transform, Vector3>(32);
        private Transform _capturedPelvisRef;
        private Vector3 _currentPelvisPosOffset;
        private bool _restPoseCaptured;

        // Live motion inputs driven by FighterController / MatchDirector
        private Vector3 _localMoveVelocity;
        private GuardState _guardState = GuardState.None;
        private GameMatchPhase _matchPhase = GameMatchPhase.HangarInspect;
        private bool _isProceduralPaused;
        private bool _isHitStopFrozen;

        // Active Attack Arc state
        private AttackType _activeAttack;
        private AttackMotionPhase _attackPhase = AttackMotionPhase.None;
        private float _attackPhaseProgress01;

        // Directional Hit Flinch state
        private BodyPartId _flinchPart = BodyPartId.TorsoCore;
        private float _flinchStrength;
        private float _flinchSideSign = 1f;

        // OilSlick / Stumble state
        private float _stumbleStrength;
        private float _stumbleSideSign = 1f;

        // Knockdown & Recovery state
        private bool _isKnockedDown;
        private float _knockdownFallProgress01;
        private KnockdownRecoveryStyle _recoveryStyle = KnockdownRecoveryStyle.LegThrust;
        private float _recoveryProgress01;
        private float _recoveryStumbleDip;
        private float _knockdownSideRoll = 1f;

        // Hangar Shadowbox Showcase Flex & Voice Studio Move Showcase state (never modifies captured rest poses!)
        private const float HangarFlexTotalDuration = 2.55f;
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

        // Clocks
        private float _animTime;
        private float _stridePhase;
        private float _glitchTimer;
        private float _glitchSign = 1f;

        public bool IsProceduralPaused => _isProceduralPaused;
        public bool IsKnockedDown => _isKnockedDown;
        public bool IsHangarFlexActive => _isHangarFlexActive || IsShowcaseActionActive;
        public bool IsShowcaseActionActive => _showcaseSteps.Count > 0 || _showcaseSettlingOut;
        public AttackMotionPhase CurrentAttackPhase => _attackPhase;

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

            ResetPoseImmediate();
        }

        /// <summary>
        /// Captures the exact rest localPosition & localRotation of all 29 joints in RobotRigRefs
        /// so procedural offsets preserve both IroncladMkIV (2.35m) and ObsidianRex (2.52m) proportions.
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
        }

        /// <summary>
        /// Pauses all procedural joint overrides cleanly so IReplaySystem can scrub recorded
        /// 29-joint poses during Slow-Mo Knockdown Replay without fighting this component.
        /// </summary>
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
            if (phase != GameMatchPhase.HangarInspect)
            {
                _isHangarFlexActive = false;
                _hangarFlexElapsed = 0f;
                _hangarFlexAudioCueStage = 0;
                StopShowcaseAction();
            }
        }

        /// <summary>
        /// Plays a crisp 1-2 heavyweight shadowbox combo (Left Jab -> Right Cross -> athletic guard bob & settle)
        /// right inside the Hangar so the user can inspect all 14 telescoping hydraulic pistons and articulated
        /// joints moving smoothly up close without modifying captured rest poses.
        /// </summary>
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

        /// <summary>
        /// Live 3D Move Showcase for Hangar / Voice Command Studio: immediately snaps to boxing guard
        /// and performs the exact punch, kick, movement step, guard/slip, or multi-step custom combo
        /// with piston articulation, servo audio, and strike spark feedback without touching _restPoses.
        /// </summary>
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

            if (steps.Count == 0)
            {
                steps.Add(VoiceActionKind.LeftJab);
            }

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
        }

        public void StopShowcaseAction()
        {
            _showcaseSteps.Clear();
            _showcaseStepIndex = 0;
            _showcaseStepElapsed = 0f;
            _showcaseEntryBlend = 0f;
            _showcaseExitElapsed = 0f;
            _showcaseSettlingOut = false;
            _showcaseStepCueFired = false;
        }

        public void SetLocomotionVelocity(Vector3 localVelocity)
        {
            _localMoveVelocity = localVelocity;
        }

        public void SetGuardState(GuardState guard)
        {
            _guardState = guard;
        }

        public void SetAttackState(AttackType attack, AttackMotionPhase phase, float phaseProgress01)
        {
            _activeAttack = attack;
            _attackPhase = phase;
            _attackPhaseProgress01 = Mathf.Clamp01(phaseProgress01);
        }

        public void ClearAttackState()
        {
            _attackPhase = AttackMotionPhase.None;
            _attackPhaseProgress01 = 0f;
        }

        public void TriggerHitReaction(BodyPartId hitPart, float intensity01, float sideSign = 1f)
        {
            _flinchPart = hitPart;
            _flinchStrength = Mathf.Clamp01(Mathf.Max(_flinchStrength, intensity01));
            _flinchSideSign = sideSign >= 0f ? 1f : -1f;
        }

        public void TriggerStumble(float intensity01, float sideSign = 1f)
        {
            _stumbleStrength = Mathf.Clamp01(Mathf.Max(_stumbleStrength, intensity01));
            _stumbleSideSign = sideSign >= 0f ? 1f : -1f;
        }

        public void TriggerKnockdown(KnockdownRecoveryStyle style, float fallSideSign = 1f)
        {
            _isKnockedDown = true;
            _knockdownFallProgress01 = 0f;
            _recoveryStyle = style;
            _recoveryProgress01 = 0f;
            _recoveryStumbleDip = 0f;
            _knockdownSideRoll = fallSideSign >= 0f ? 1f : -1f;
            _attackPhase = AttackMotionPhase.None;
            _guardState = GuardState.None;
        }

        public void SetKnockdownRecoveryProgress(KnockdownRecoveryStyle style, float progress01)
        {
            _recoveryStyle = style;
            _recoveryProgress01 = Mathf.Clamp01(progress01);
        }

        public void TriggerRecoveryStumble()
        {
            _recoveryStumbleDip = 1f;
        }

        public void CompleteKnockdownRecovery()
        {
            _isKnockedDown = false;
            _knockdownFallProgress01 = 0f;
            _recoveryProgress01 = 0f;
            _recoveryStumbleDip = 0f;
        }

        public void ResetPoseImmediate()
        {
            _isKnockedDown = false;
            _knockdownFallProgress01 = 0f;
            _recoveryProgress01 = 0f;
            _recoveryStumbleDip = 0f;
            _attackPhase = AttackMotionPhase.None;
            _attackPhaseProgress01 = 0f;
            _flinchStrength = 0f;
            _stumbleStrength = 0f;
            _guardState = GuardState.None;
            _localMoveVelocity = Vector3.zero;
            _currentPelvisPosOffset = Vector3.zero;
            _isHitStopFrozen = false;
            _isProceduralPaused = false;
            _isHangarFlexActive = false;
            _hangarFlexElapsed = 0f;
            _hangarFlexAudioCueStage = 0;
            StopShowcaseAction();

            if (!_restPoseCaptured || _capturedPelvisRef == null) CaptureRestPose();

            foreach (var kv in _restPoses)
            {
                if (kv.Key == null) continue;
                kv.Key.localPosition = kv.Value.LocalPosition;
                kv.Key.localRotation = kv.Value.LocalRotation;
                _currentEulerOffsets[kv.Key] = Vector3.zero;
            }
        }

        private void LateUpdate()
        {
            if (_isProceduralPaused || rigRefs == null) return;
            if (!_restPoseCaptured) CaptureRestPose();
            if (!_restPoseCaptured) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_isHitStopFrozen)
            {
                return;
            }

            _animTime += dt;

            // Decay transient reactions
            _flinchStrength = Mathf.Max(0f, _flinchStrength - dt * 3.8f);
            _stumbleStrength = Mathf.Max(0f, _stumbleStrength - dt * 2.2f);
            _recoveryStumbleDip = Mathf.Max(0f, _recoveryStumbleDip - dt * 3.0f);

            // Limb damage glitch tick
            _glitchTimer -= dt;
            if (_glitchTimer <= 0f)
            {
                _glitchTimer = UnityEngine.Random.Range(0.08f, 0.28f);
                _glitchSign = -_glitchSign;
            }

            // Compute target joint Euler deltas & pelvis position offset
            Vector3 targetPelvisPos = Vector3.zero;
            Vector3 pelvisRot = Vector3.zero;
            Vector3 spineRot = Vector3.zero;
            Vector3 chestRot = Vector3.zero;
            Vector3 neckRot = Vector3.zero;
            Vector3 headRot = Vector3.zero;

            Vector3 lShoulderRot = Vector3.zero;
            Vector3 lUpperArmRot = Vector3.zero;
            Vector3 lElbowRot = Vector3.zero;
            Vector3 lForearmRot = Vector3.zero;
            Vector3 lFistRot = Vector3.zero;

            Vector3 rShoulderRot = Vector3.zero;
            Vector3 rUpperArmRot = Vector3.zero;
            Vector3 rElbowRot = Vector3.zero;
            Vector3 rForearmRot = Vector3.zero;
            Vector3 rFistRot = Vector3.zero;

            Vector3 lHipRot = Vector3.zero;
            Vector3 lThighRot = Vector3.zero;
            Vector3 lKneeRot = Vector3.zero;
            Vector3 lShinRot = Vector3.zero;
            Vector3 lFootRot = Vector3.zero;

            Vector3 rHipRot = Vector3.zero;
            Vector3 rThighRot = Vector3.zero;
            Vector3 rKneeRot = Vector3.zero;
            Vector3 rShinRot = Vector3.zero;
            Vector3 rFootRot = Vector3.zero;

            if (_isKnockedDown)
            {
                _knockdownFallProgress01 = Mathf.Clamp01(_knockdownFallProgress01 + dt * 2.4f);
                EvaluateKnockdownAndRecoveryPose(
                    ref targetPelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                    ref lShoulderRot, ref lUpperArmRot, ref lElbowRot,
                    ref rShoulderRot, ref rUpperArmRot, ref rElbowRot,
                    ref lHipRot, ref lKneeRot, ref rHipRot, ref rKneeRot);
            }
            else if (_matchPhase == GameMatchPhase.HangarInspect || _matchPhase == GameMatchPhase.PitStopRepair)
            {
                if (IsShowcaseActionActive)
                {
                    EvaluateVoiceShowcasePose(
                        dt,
                        ref targetPelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref neckRot, ref headRot,
                        ref lShoulderRot, ref lUpperArmRot, ref lElbowRot, ref lForearmRot, ref lFistRot,
                        ref rShoulderRot, ref rUpperArmRot, ref rElbowRot, ref rForearmRot, ref rFistRot,
                        ref lHipRot, ref lThighRot, ref lKneeRot, ref lFootRot,
                        ref rHipRot, ref rThighRot, ref rKneeRot, ref rFootRot);
                }
                else if (_isHangarFlexActive && _matchPhase == GameMatchPhase.HangarInspect)
                {
                    EvaluateHangarShowcaseFlexPose(
                        dt,
                        ref targetPelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref neckRot, ref headRot,
                        ref lShoulderRot, ref lUpperArmRot, ref lElbowRot, ref lForearmRot, ref lFistRot,
                        ref rShoulderRot, ref rUpperArmRot, ref rElbowRot, ref rForearmRot, ref rFistRot,
                        ref lHipRot, ref lThighRot, ref lKneeRot, ref lFootRot,
                        ref rHipRot, ref rThighRot, ref rKneeRot, ref rFootRot);
                }
                else
                {
                    EvaluateHangarShowcasePose(
                        ref targetPelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                        ref lShoulderRot, ref lUpperArmRot, ref lElbowRot,
                        ref rShoulderRot, ref rUpperArmRot, ref rElbowRot,
                        ref lHipRot, ref lKneeRot, ref lFootRot,
                        ref rHipRot, ref rKneeRot, ref rFootRot);
                }
            }
            else
            {
                // 1. Base Heavyweight Boxing Stance + Bob-and-Weave + Stride
                EvaluateBoxingStanceAndFootwork(
                    dt,
                    ref targetPelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref neckRot, ref headRot,
                    ref lShoulderRot, ref lUpperArmRot, ref lElbowRot, ref lForearmRot,
                    ref rShoulderRot, ref rUpperArmRot, ref rElbowRot, ref rForearmRot,
                    ref lHipRot, ref lThighRot, ref lKneeRot, ref lFootRot,
                    ref rHipRot, ref rThighRot, ref rKneeRot, ref rFootRot);

                // 2. Defensive Guard / Slip Overlays
                ApplyGuardAndSlipOffsets(
                    _guardState,
                    ref targetPelvisPos, ref spineRot, ref chestRot, ref headRot,
                    ref lShoulderRot, ref lUpperArmRot, ref lElbowRot,
                    ref rShoulderRot, ref rUpperArmRot, ref rElbowRot,
                    ref lHipRot, ref lKneeRot, ref rHipRot, ref rKneeRot);

                // 3. Punch & Kick Arc Overlay (Telegraph -> Active Snap -> Hit-Hold -> Recoil)
                if (_attackPhase != AttackMotionPhase.None)
                {
                    ApplyAttackArcOffsets(
                        _activeAttack, _attackPhase, _attackPhaseProgress01,
                        ref targetPelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                        ref lShoulderRot, ref lUpperArmRot, ref lElbowRot, ref lForearmRot, ref lFistRot,
                        ref rShoulderRot, ref rUpperArmRot, ref rElbowRot, ref rForearmRot, ref rFistRot,
                        ref lHipRot, ref lKneeRot, ref lFootRot,
                        ref rHipRot, ref rKneeRot, ref rFootRot);
                }

                // 4. Directional Hit-Flinch & OilSlick Stumble
                ApplyFlinchAndStumbleOffsets(
                    ref targetPelvisPos, ref spineRot, ref chestRot, ref headRot,
                    ref lUpperArmRot, ref rUpperArmRot, ref lHipRot, ref rHipRot);

                // 5. Limb-Damage Posture Degradation (drooping arm, limping leg, head twitch)
                ApplyLimbDamagePostureDegradation(
                    ref targetPelvisPos, ref spineRot, ref chestRot, ref headRot,
                    ref lShoulderRot, ref lUpperArmRot, ref lElbowRot,
                    ref rShoulderRot, ref rUpperArmRot, ref rElbowRot,
                    ref lHipRot, ref lKneeRot, ref rHipRot, ref rKneeRot);
            }

            // Smoothly apply all 29 joint offsets (faster snap during active punches, kicks, showcase strikes & flinches)
            bool fastFlexSnap = (_isHangarFlexActive && _matchPhase == GameMatchPhase.HangarInspect &&
                                ((_hangarFlexElapsed >= 0.42f && _hangarFlexElapsed <= 0.72f) ||
                                 (_hangarFlexElapsed >= 1.00f && _hangarFlexElapsed <= 1.38f))) ||
                                (IsShowcaseActionActive && !_showcaseSettlingOut);
            float activeSharpness = (_attackPhase == AttackMotionPhase.Active || fastFlexSnap)
                ? blendSharpness * 1.90f
                : (_flinchStrength > 0.25f ? blendSharpness * 1.5f : blendSharpness);
            float t = 1f - Mathf.Exp(-activeSharpness * dt);

            _currentPelvisPosOffset = Vector3.Lerp(_currentPelvisPosOffset, targetPelvisPos, t);
            if (rigRefs.Pelvis != null && _restPoses.TryGetValue(rigRefs.Pelvis, out var pelvisRest))
            {
                rigRefs.Pelvis.localPosition = pelvisRest.LocalPosition + _currentPelvisPosOffset;
            }

            ApplyJointRotation(rigRefs.Pelvis, pelvisRot, t);
            ApplyJointRotation(rigRefs.Spine, spineRot, t);
            ApplyJointRotation(rigRefs.ChestCore, chestRot, t);
            ApplyJointRotation(rigRefs.Neck, neckRot, t);
            ApplyJointRotation(rigRefs.Head, headRot, t);

            ApplyJointRotation(rigRefs.LeftShoulder, lShoulderRot, t);
            ApplyJointRotation(rigRefs.LeftUpperArm, lUpperArmRot, t);
            ApplyJointRotation(rigRefs.LeftElbow, lElbowRot, t);
            ApplyJointRotation(rigRefs.LeftForearm, lForearmRot, t);
            ApplyJointRotation(rigRefs.LeftFist, lFistRot, t);

            ApplyJointRotation(rigRefs.RightShoulder, rShoulderRot, t);
            ApplyJointRotation(rigRefs.RightUpperArm, rUpperArmRot, t);
            ApplyJointRotation(rigRefs.RightElbow, rElbowRot, t);
            ApplyJointRotation(rigRefs.RightForearm, rForearmRot, t);
            ApplyJointRotation(rigRefs.RightFist, rFistRot, t);

            ApplyJointRotation(rigRefs.LeftHip, lHipRot, t);
            ApplyJointRotation(rigRefs.LeftThigh, lThighRot, t);
            ApplyJointRotation(rigRefs.LeftKnee, lKneeRot, t);
            ApplyJointRotation(rigRefs.LeftShin, lShinRot, t);
            ApplyJointRotation(rigRefs.LeftFoot, lFootRot, t);

            ApplyJointRotation(rigRefs.RightHip, rHipRot, t);
            ApplyJointRotation(rigRefs.RightThigh, rThighRot, t);
            ApplyJointRotation(rigRefs.RightKnee, rKneeRot, t);
            ApplyJointRotation(rigRefs.RightShin, rShinRot, t);
            ApplyJointRotation(rigRefs.RightFoot, rFootRot, t);

            // Spin reactor turbine visually even if mechanical detail driver isn't present
            if (rigRefs.ReactorTurbine != null)
            {
                float heat01 = limbDamage != null ? limbDamage.CoreHeat01 : 0f;
                float spinSpeed = Mathf.Lerp(180f, 720f, heat01);
                rigRefs.ReactorTurbine.Rotate(0f, 0f, spinSpeed * dt, Space.Self);
            }
        }

        // ------------------------------------------------------------------
        // Pose Evaluators
        // ------------------------------------------------------------------

        private void EvaluateHangarShowcasePose(
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 headRot,
            ref Vector3 lShoulder, ref Vector3 lUpperArm, ref Vector3 lElbow,
            ref Vector3 rShoulder, ref Vector3 rUpperArm, ref Vector3 rElbow,
            ref Vector3 lHip, ref Vector3 lKnee, ref Vector3 lFoot,
            ref Vector3 rHip, ref Vector3 rKnee, ref Vector3 rFoot)
        {
            // Imposing heavyweight boxing stance: elbows tucked ~20 deg inward close to flanks,
            // forearms coiled forward-up in athletic poise while keeping the chest reactor 100% unobstructed!
            float breath = Mathf.Sin(_animTime * 1.55f);
            pelvisPos = new Vector3(0f, -0.04f + breath * 0.010f, 0f);
            pelvisRot = new Vector3(2f, 10f * southpawMirror, 0f);
            spineRot = new Vector3(4f + breath * 1.1f, 5f * southpawMirror, 0f);
            chestRot = new Vector3(-1f - breath * 1.3f, 3f * southpawMirror, 0f);
            headRot = new Vector3(2.0f, -15f * southpawMirror + Mathf.Sin(_animTime * 0.65f) * 3.0f, 0f);

            // Arms tucked close to ribcage (no dumbbell flare!), fists poised athletically at flank-chest height
            lShoulder = new Vector3(-6f, 4f, 2f);
            lUpperArm = new Vector3(-24f + breath * 1.4f, 6f, 4f);
            lElbow = new Vector3(-52f - breath * 1.2f, 0f, 8f);

            rShoulder = new Vector3(-6f, -4f, -2f);
            rUpperArm = new Vector3(-20f + breath * 1.4f, -6f, -4f);
            rElbow = new Vector3(-58f - breath * 1.2f, 0f, -8f);

            // Planted athletic heavyweight stance
            lHip = new Vector3(-10f, -5f, -3f);
            lKnee = new Vector3(16f, 0f, 0f);
            lFoot = new Vector3(-6f, 0f, 0f);

            rHip = new Vector3(7f, 6f, 3f);
            rKnee = new Vector3(12f, 0f, 0f);
            rFoot = new Vector3(-18f, 0f, 0f);
        }

        private void EvaluateBoxingStanceAndFootwork(
            float dt,
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 neckRot, ref Vector3 headRot,
            ref Vector3 lShoulder, ref Vector3 lUpperArm, ref Vector3 lElbow, ref Vector3 lForearm,
            ref Vector3 rShoulder, ref Vector3 rUpperArm, ref Vector3 rElbow, ref Vector3 rForearm,
            ref Vector3 lHip, ref Vector3 lThigh, ref Vector3 lKnee, ref Vector3 lFoot,
            ref Vector3 rHip, ref Vector3 rThigh, ref Vector3 rKnee, ref Vector3 rFoot)
        {
            float heat01 = limbDamage != null ? limbDamage.CoreHeat01 : 0f;
            float bobSpeed = idleBobFrequency * Mathf.Lerp(1f, 1.45f, heat01);
            float bob = Mathf.Sin(_animTime * bobSpeed);
            float weave = Mathf.Cos(_animTime * bobSpeed * 0.5f);

            float moveSpeed = new Vector2(_localMoveVelocity.x, _localMoveVelocity.z).magnitude;
            float move01 = Mathf.Clamp01(moveSpeed / 3.0f);
            if (move01 > 0.04f)
            {
                _stridePhase += dt * strideFrequency * Mathf.Lerp(0.65f, 1.35f, move01);
            }

            float strideSin = Mathf.Sin(_stridePhase) * move01;
            float strideCos = Mathf.Cos(_stridePhase) * move01;
            float m = southpawMirror;

            // Athletic crouch + rhythmic heavyweight bob-and-weave
            pelvisPos = new Vector3(
                weave * 0.045f,
                -0.09f + bob * 0.025f - Mathf.Abs(strideSin) * 0.035f,
                Mathf.Clamp(_localMoveVelocity.z, -1f, 1f) * 0.04f);

            pelvisRot = new Vector3(
                4f + _localMoveVelocity.z * 2.2f,
                22f * m + strideSin * 6f,
                -_localMoveVelocity.x * 3.0f);

            spineRot = new Vector3(
                9f + bob * 2.2f,
                8f * m,
                weave * 3.5f);

            chestRot = new Vector3(
                6f + bob * 1.8f,
                6f * m,
                weave * 2.0f);

            neckRot = new Vector3(-6f, -14f * m, 0f);
            headRot = new Vector3(-7f - bob * 1.5f, -22f * m, -weave * 2.5f);

            // Orthodox boxing guard: lead hand (Left) slightly further out, power hand (Right) protecting chin
            lShoulder = new Vector3(-12f, 4f, -4f);
            lUpperArm = new Vector3(-46f + bob * 3.5f, 10f, 14f);
            lElbow = new Vector3(-74f - bob * 2.5f, 0f, 16f);
            lForearm = new Vector3(0f, 18f, 0f);

            rShoulder = new Vector3(-10f, -6f, 4f);
            rUpperArm = new Vector3(-38f - bob * 3.0f, -12f, -16f);
            rElbow = new Vector3(-92f + bob * 2.5f, 0f, -18f);
            rForearm = new Vector3(0f, -20f, 0f);

            // Staggered boxing stance legs + movement stride
            float forwardSign = _localMoveVelocity.z >= -0.05f ? 1f : -1f;
            float leftStride = strideSin * 22f * forwardSign;
            float rightStride = -strideSin * 22f * forwardSign;
            float strafeShift = Mathf.Clamp(_localMoveVelocity.x, -1f, 1f) * 10f;

            lHip = new Vector3(-22f + leftStride, -8f, -6f - strafeShift * 0.5f);
            lThigh = new Vector3(0f, 0f, 0f);
            lKnee = new Vector3(28f + Mathf.Max(0f, -strideCos) * 20f, 0f, 0f);
            lFoot = new Vector3(-8f - leftStride * 0.35f, 0f, 0f);

            rHip = new Vector3(12f + rightStride, 10f, 6f - strafeShift * 0.5f);
            rThigh = new Vector3(0f, 0f, 0f);
            rKnee = new Vector3(24f + Mathf.Max(0f, strideCos) * 20f, 0f, 0f);
            rFoot = new Vector3(-22f - rightStride * 0.35f, 0f, 0f);
        }

        private void ApplyGuardAndSlipOffsets(
            GuardState guard,
            ref Vector3 pelvisPos, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 headRot,
            ref Vector3 lShoulder, ref Vector3 lUpperArm, ref Vector3 lElbow,
            ref Vector3 rShoulder, ref Vector3 rUpperArm, ref Vector3 rElbow,
            ref Vector3 lHip, ref Vector3 lKnee, ref Vector3 rHip, ref Vector3 rKnee)
        {
            switch (guard)
            {
                case GuardState.HighGuard:
                    pelvisPos.y -= 0.04f;
                    spineRot += new Vector3(10f, -8f, 0f);
                    headRot += new Vector3(10f, 0f, 0f);
                    // Tight earmuff steel shell over visor & chin
                    lShoulder += new Vector3(-16f, 14f, 8f);
                    lUpperArm += new Vector3(-34f, 18f, 22f);
                    lElbow += new Vector3(-32f, 0f, 14f);

                    rShoulder += new Vector3(-18f, -14f, -8f);
                    rUpperArm += new Vector3(-38f, -18f, -22f);
                    rElbow += new Vector3(-24f, 0f, -14f);
                    break;

                case GuardState.LowGuard:
                    pelvisPos.y -= 0.08f;
                    spineRot += new Vector3(14f, -6f, 0f);
                    // Forearms tucked tightly across TorsoCore & Ribs
                    lUpperArm += new Vector3(18f, 12f, 24f);
                    lElbow += new Vector3(-12f, 0f, 22f);
                    rUpperArm += new Vector3(16f, -12f, -24f);
                    rElbow += new Vector3(-8f, 0f, -22f);
                    lKnee += new Vector3(12f, 0f, 0f);
                    rKnee += new Vector3(12f, 0f, 0f);
                    break;

                case GuardState.SlipLeft:
                    pelvisPos += new Vector3(-0.22f, -0.14f, 0.06f);
                    spineRot += new Vector3(16f, 16f, 28f);
                    chestRot += new Vector3(8f, 8f, 14f);
                    headRot += new Vector3(-10f, -18f, -18f);
                    lHip += new Vector3(-14f, 0f, 8f);
                    lKnee += new Vector3(22f, 0f, 0f);
                    rKnee += new Vector3(12f, 0f, 0f);
                    break;

                case GuardState.SlipRight:
                    pelvisPos += new Vector3(0.22f, -0.14f, 0.06f);
                    spineRot += new Vector3(16f, -18f, -28f);
                    chestRot += new Vector3(8f, -10f, -14f);
                    headRot += new Vector3(-10f, 18f, 18f);
                    rHip += new Vector3(-14f, 0f, -8f);
                    rKnee += new Vector3(22f, 0f, 0f);
                    lKnee += new Vector3(12f, 0f, 0f);
                    break;
            }
        }

        private void EvaluateHangarShowcaseFlexPose(
            float dt,
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 neckRot, ref Vector3 headRot,
            ref Vector3 lShoulder, ref Vector3 lUpperArm, ref Vector3 lElbow, ref Vector3 lForearm, ref Vector3 lFist,
            ref Vector3 rShoulder, ref Vector3 rUpperArm, ref Vector3 rElbow, ref Vector3 rForearm, ref Vector3 rFist,
            ref Vector3 lHip, ref Vector3 lThigh, ref Vector3 lKnee, ref Vector3 lFoot,
            ref Vector3 rHip, ref Vector3 rThigh, ref Vector3 rKnee, ref Vector3 rFoot)
        {
            _hangarFlexElapsed += dt;
            if (_hangarFlexElapsed >= HangarFlexTotalDuration)
            {
                _isHangarFlexActive = false;
                _hangarFlexElapsed = 0f;
                _hangarFlexAudioCueStage = 0;
                EvaluateHangarShowcasePose(
                    ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                    ref lShoulder, ref lUpperArm, ref lElbow,
                    ref rShoulder, ref rUpperArm, ref rElbow,
                    ref lHip, ref lKnee, ref lFoot,
                    ref rHip, ref rKnee, ref rFoot);
                return;
            }

            // Build athletic heavyweight boxing stance base (with zero locomotion velocity)
            Vector3 savedVel = _localMoveVelocity;
            _localMoveVelocity = Vector3.zero;
            EvaluateBoxingStanceAndFootwork(
                dt,
                ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref neckRot, ref headRot,
                ref lShoulder, ref lUpperArm, ref lElbow, ref lForearm,
                ref rShoulder, ref rUpperArm, ref rElbow, ref rForearm,
                ref lHip, ref lThigh, ref lKnee, ref lFoot,
                ref rHip, ref rThigh, ref rKnee, ref rFoot);
            _localMoveVelocity = savedVel;

            float e = _hangarFlexElapsed;

            // Beat 1 (0.30s..0.84s): Crisp Lead Left Jab
            if (e >= 0.30f && e < 0.84f)
            {
                AttackMotionPhase phase;
                float p01;
                if (e < 0.43f)
                {
                    phase = AttackMotionPhase.Telegraph;
                    p01 = Mathf.InverseLerp(0.30f, 0.43f, e);
                }
                else if (e < 0.58f)
                {
                    phase = AttackMotionPhase.Active;
                    p01 = Mathf.InverseLerp(0.43f, 0.58f, e);
                    if (_hangarFlexAudioCueStage < 1)
                    {
                        _hangarFlexAudioCueStage = 1;
                        ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 1.6f, 0.65f);
                    }
                }
                else if (e < 0.68f)
                {
                    phase = AttackMotionPhase.HitHold;
                    p01 = 1f;
                }
                else
                {
                    phase = AttackMotionPhase.Recoil;
                    p01 = Mathf.InverseLerp(0.68f, 0.84f, e);
                }

                ApplyAttackArcOffsets(
                    AttackType.LeftJab, phase, p01,
                    ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                    ref lShoulder, ref lUpperArm, ref lElbow, ref lForearm, ref lFist,
                    ref rShoulder, ref rUpperArm, ref rElbow, ref rForearm, ref rFist,
                    ref lHip, ref lKnee, ref lFoot,
                    ref rHip, ref rKnee, ref rFoot);
            }
            // Beat 2 (0.84s..1.62s): Power Right Cross full hydraulic extension!
            else if (e >= 0.84f && e < 1.62f)
            {
                AttackMotionPhase phase;
                float p01;
                if (e < 1.03f)
                {
                    phase = AttackMotionPhase.Telegraph;
                    p01 = Mathf.InverseLerp(0.84f, 1.03f, e);
                }
                else if (e < 1.22f)
                {
                    phase = AttackMotionPhase.Active;
                    p01 = Mathf.InverseLerp(1.03f, 1.22f, e);
                    if (_hangarFlexAudioCueStage < 2)
                    {
                        _hangarFlexAudioCueStage = 2;
                        ServiceHub.CombatAudio?.PlayServoWhir(transform.position + Vector3.up * 1.6f, 0.92f);
                    }
                }
                else if (e < 1.38f)
                {
                    phase = AttackMotionPhase.HitHold;
                    p01 = 1f;
                }
                else
                {
                    phase = AttackMotionPhase.Recoil;
                    p01 = Mathf.InverseLerp(1.38f, 1.62f, e);
                }

                ApplyAttackArcOffsets(
                    AttackType.RightCross, phase, p01,
                    ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                    ref lShoulder, ref lUpperArm, ref lElbow, ref lForearm, ref lFist,
                    ref rShoulder, ref rUpperArm, ref rElbow, ref rForearm, ref rFist,
                    ref lHip, ref lKnee, ref lFoot,
                    ref rHip, ref rKnee, ref rFoot);
            }
            // Beat 3 (1.62s..2.12s): Athletic bob-and-weave knee piston flex & guard check
            else if (e >= 1.62f && e < 2.12f)
            {
                float sub = Mathf.InverseLerp(1.62f, 2.12f, e);
                float bobPulse = Mathf.Sin(sub * Mathf.PI);
                float sway = Mathf.Sin(sub * Mathf.PI * 2f);
                pelvisPos += new Vector3(sway * 0.08f, -0.09f * bobPulse, 0.02f);
                spineRot += new Vector3(8f * bobPulse, 0f, sway * 10f);
                lHip += new Vector3(-12f * bobPulse, 0f, 0f);
                lKnee += new Vector3(24f * bobPulse, 0f, 0f);
                rHip += new Vector3(-10f * bobPulse, 0f, 0f);
                rKnee += new Vector3(22f * bobPulse, 0f, 0f);
                lUpperArm += new Vector3(-14f * bobPulse, 8f * bobPulse, 10f * bobPulse);
                rUpperArm += new Vector3(-16f * bobPulse, -8f * bobPulse, -10f * bobPulse);
            }

            // Smooth blend in (0..0.28s) and settle back out (2.10..2.55s) into open Hangar showcase pose
            float boxingWeight = 1f;
            if (e < 0.28f)
            {
                boxingWeight = Mathf.SmoothStep(0f, 1f, e / 0.28f);
            }
            else if (e > 2.10f)
            {
                boxingWeight = 1f - Mathf.SmoothStep(0f, 1f, (e - 2.10f) / (HangarFlexTotalDuration - 2.10f));
            }

            if (boxingWeight < 0.999f)
            {
                Vector3 hPelvisPos = Vector3.zero, hPelvisRot = Vector3.zero, hSpine = Vector3.zero, hChest = Vector3.zero, hHead = Vector3.zero;
                Vector3 hLSh = Vector3.zero, hLUa = Vector3.zero, hLEl = Vector3.zero;
                Vector3 hRSh = Vector3.zero, hRUa = Vector3.zero, hREl = Vector3.zero;
                Vector3 hLHip = Vector3.zero, hLKnee = Vector3.zero, hLFoot = Vector3.zero;
                Vector3 hRHip = Vector3.zero, hRKnee = Vector3.zero, hRFoot = Vector3.zero;

                EvaluateHangarShowcasePose(
                    ref hPelvisPos, ref hPelvisRot, ref hSpine, ref hChest, ref hHead,
                    ref hLSh, ref hLUa, ref hLEl,
                    ref hRSh, ref hRUa, ref hREl,
                    ref hLHip, ref hLKnee, ref hLFoot,
                    ref hRHip, ref hRKnee, ref hRFoot);

                pelvisPos = Vector3.Lerp(hPelvisPos, pelvisPos, boxingWeight);
                pelvisRot = Vector3.Lerp(hPelvisRot, pelvisRot, boxingWeight);
                spineRot = Vector3.Lerp(hSpine, spineRot, boxingWeight);
                chestRot = Vector3.Lerp(hChest, chestRot, boxingWeight);
                neckRot = Vector3.Lerp(Vector3.zero, neckRot, boxingWeight);
                headRot = Vector3.Lerp(hHead, headRot, boxingWeight);

                lShoulder = Vector3.Lerp(hLSh, lShoulder, boxingWeight);
                lUpperArm = Vector3.Lerp(hLUa, lUpperArm, boxingWeight);
                lElbow = Vector3.Lerp(hLEl, lElbow, boxingWeight);
                lForearm = Vector3.Lerp(Vector3.zero, lForearm, boxingWeight);
                lFist = Vector3.Lerp(Vector3.zero, lFist, boxingWeight);

                rShoulder = Vector3.Lerp(hRSh, rShoulder, boxingWeight);
                rUpperArm = Vector3.Lerp(hRUa, rUpperArm, boxingWeight);
                rElbow = Vector3.Lerp(hREl, rElbow, boxingWeight);
                rForearm = Vector3.Lerp(Vector3.zero, rForearm, boxingWeight);
                rFist = Vector3.Lerp(Vector3.zero, rFist, boxingWeight);

                lHip = Vector3.Lerp(hLHip, lHip, boxingWeight);
                lKnee = Vector3.Lerp(hLKnee, lKnee, boxingWeight);
                lFoot = Vector3.Lerp(hLFoot, lFoot, boxingWeight);
                rHip = Vector3.Lerp(hRHip, rHip, boxingWeight);
                rKnee = Vector3.Lerp(hRKnee, rKnee, boxingWeight);
                rFoot = Vector3.Lerp(hRFoot, rFoot, boxingWeight);
            }
        }

        private void EvaluateVoiceShowcasePose(
            float dt,
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 neckRot, ref Vector3 headRot,
            ref Vector3 lShoulder, ref Vector3 lUpperArm, ref Vector3 lElbow, ref Vector3 lForearm, ref Vector3 lFist,
            ref Vector3 rShoulder, ref Vector3 rUpperArm, ref Vector3 rElbow, ref Vector3 rForearm, ref Vector3 rFist,
            ref Vector3 lHip, ref Vector3 lThigh, ref Vector3 lKnee, ref Vector3 lFoot,
            ref Vector3 rHip, ref Vector3 rThigh, ref Vector3 rKnee, ref Vector3 rFoot)
        {
            const float entryDuration = 0.18f;
            const float exitDuration = 0.36f;

            _showcaseEntryBlend = Mathf.Clamp01(_showcaseEntryBlend + dt / entryDuration);

            Vector3 savedVel = _localMoveVelocity;
            Vector3 virtualMoveVel = Vector3.zero;
            VoiceActionKind activeStep = VoiceActionKind.None;

            if (!_showcaseSettlingOut && _showcaseStepIndex < _showcaseSteps.Count)
            {
                activeStep = _showcaseSteps[_showcaseStepIndex];
                _showcaseStepElapsed += dt;

                // Provide crisp stride velocity during showcase movement steps
                switch (activeStep)
                {
                    case VoiceActionKind.StepForward: virtualMoveVel = new Vector3(0f, 0f, 2.8f); break;
                    case VoiceActionKind.StepBack: virtualMoveVel = new Vector3(0f, 0f, -2.6f); break;
                    case VoiceActionKind.CircleLeft: virtualMoveVel = new Vector3(-2.6f, 0f, 0.4f); break;
                    case VoiceActionKind.CircleRight: virtualMoveVel = new Vector3(2.6f, 0f, 0.4f); break;
                }
            }

            _localMoveVelocity = virtualMoveVel;
            EvaluateBoxingStanceAndFootwork(
                dt,
                ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref neckRot, ref headRot,
                ref lShoulder, ref lUpperArm, ref lElbow, ref lForearm,
                ref rShoulder, ref rUpperArm, ref rElbow, ref rForearm,
                ref lHip, ref lThigh, ref lKnee, ref lFoot,
                ref rHip, ref rThigh, ref rKnee, ref rFoot);
            _localMoveVelocity = savedVel;

            float boxingWeight = Mathf.SmoothStep(0f, 1f, _showcaseEntryBlend);

            if (_showcaseSettlingOut)
            {
                _showcaseExitElapsed += dt;
                float exit01 = Mathf.Clamp01(_showcaseExitElapsed / exitDuration);
                boxingWeight = 1f - Mathf.SmoothStep(0f, 1f, exit01);
                if (exit01 >= 1f)
                {
                    StopShowcaseAction();
                }
            }
            else if (activeStep != VoiceActionKind.None)
            {
                float stepDuration = GetShowcaseStepDuration(activeStep);

                if (VoiceActionBinding.TryGetAttackType(activeStep, out AttackType attack))
                {
                    // Telegraph (24%) -> Active Snap (22%) -> Hit-Hold (18%) -> Recoil (36%)
                    float t01 = Mathf.Clamp01(_showcaseStepElapsed / stepDuration);
                    AttackMotionPhase phase;
                    float phase01;

                    if (t01 < 0.24f)
                    {
                        phase = AttackMotionPhase.Telegraph;
                        phase01 = t01 / 0.24f;
                    }
                    else if (t01 < 0.46f)
                    {
                        phase = AttackMotionPhase.Active;
                        phase01 = (t01 - 0.24f) / 0.22f;
                        if (!_showcaseStepCueFired)
                        {
                            _showcaseStepCueFired = true;
                            TriggerShowcaseStrikeFeedback(attack);
                        }
                    }
                    else if (t01 < 0.64f)
                    {
                        phase = AttackMotionPhase.HitHold;
                        phase01 = 1f;
                    }
                    else
                    {
                        phase = AttackMotionPhase.Recoil;
                        phase01 = (t01 - 0.64f) / 0.36f;
                    }

                    ApplyAttackArcOffsets(
                        attack, phase, phase01,
                        ref pelvisPos, ref pelvisRot, ref spineRot, ref chestRot, ref headRot,
                        ref lShoulder, ref lUpperArm, ref lElbow, ref lForearm, ref lFist,
                        ref rShoulder, ref rUpperArm, ref rElbow, ref rForearm, ref rFist,
                        ref lHip, ref lKnee, ref lFoot,
                        ref rHip, ref rKnee, ref rFoot);
                }
                else if (VoiceActionBinding.TryGetGuardState(activeStep, out GuardState guard))
                {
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
                    Vector3 gLSh = lShoulder, gLUa = lUpperArm, gLEl = lElbow;
                    Vector3 gRSh = rShoulder, gRUa = rUpperArm, gREl = rElbow;
                    Vector3 gLHip = lHip, gLKnee = lKnee, gRHip = rHip, gRKnee = rKnee;

                    ApplyGuardAndSlipOffsets(
                        guard,
                        ref gPelvis, ref gSpine, ref gChest, ref gHead,
                        ref gLSh, ref gLUa, ref gLEl,
                        ref gRSh, ref gRUa, ref gREl,
                        ref gLHip, ref gLKnee, ref gRHip, ref gRKnee);

                    pelvisPos = Vector3.Lerp(pelvisPos, gPelvis, env);
                    spineRot = Vector3.Lerp(spineRot, gSpine, env);
                    chestRot = Vector3.Lerp(chestRot, gChest, env);
                    headRot = Vector3.Lerp(headRot, gHead, env);
                    lShoulder = Vector3.Lerp(lShoulder, gLSh, env);
                    lUpperArm = Vector3.Lerp(lUpperArm, gLUa, env);
                    lElbow = Vector3.Lerp(lElbow, gLEl, env);
                    rShoulder = Vector3.Lerp(rShoulder, gRSh, env);
                    rUpperArm = Vector3.Lerp(rUpperArm, gRUa, env);
                    rElbow = Vector3.Lerp(rElbow, gREl, env);
                    lHip = Vector3.Lerp(lHip, gLHip, env);
                    lKnee = Vector3.Lerp(lKnee, gLKnee, env);
                    rHip = Vector3.Lerp(rHip, gRHip, env);
                    rKnee = Vector3.Lerp(rKnee, gRKnee, env);
                }
                else
                {
                    // Footwork Movement Showcase (StepForward / StepBack / CircleLeft / CircleRight)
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
                            pelvisPos += new Vector3(0f, -0.08f * pulse, 0.34f * pulse);
                            spineRot += new Vector3(12f * pulse, 0f, 0f);
                            lHip += new Vector3(-28f * pulse, 0f, 0f);
                            lKnee += new Vector3(32f * pulse, 0f, 0f);
                            rHip += new Vector3(24f * pulse, 0f, 0f);
                            break;
                        case VoiceActionKind.StepBack:
                            pelvisPos += new Vector3(0f, -0.07f * pulse, -0.34f * pulse);
                            spineRot += new Vector3(-8f * pulse, 0f, 0f);
                            rHip += new Vector3(26f * pulse, 0f, 0f);
                            rKnee += new Vector3(28f * pulse, 0f, 0f);
                            lHip += new Vector3(-16f * pulse, 0f, 0f);
                            break;
                        case VoiceActionKind.CircleLeft:
                            pelvisPos += new Vector3(-0.32f * pulse, -0.08f * pulse, 0.06f * pulse);
                            pelvisRot += new Vector3(0f, 18f * pulse, 0f);
                            spineRot += new Vector3(4f * pulse, 0f, 14f * pulse);
                            lHip += new Vector3(-16f * pulse, 0f, -14f * pulse);
                            lKnee += new Vector3(22f * pulse, 0f, 0f);
                            break;
                        case VoiceActionKind.CircleRight:
                            pelvisPos += new Vector3(0.32f * pulse, -0.08f * pulse, 0.06f * pulse);
                            pelvisRot += new Vector3(0f, -18f * pulse, 0f);
                            spineRot += new Vector3(4f * pulse, 0f, -14f * pulse);
                            rHip += new Vector3(-16f * pulse, 0f, 14f * pulse);
                            rKnee += new Vector3(22f * pulse, 0f, 0f);
                            break;
                    }
                }

                if (_showcaseStepElapsed >= stepDuration)
                {
                    _showcaseStepIndex++;
                    _showcaseStepElapsed = 0f;
                    _showcaseStepCueFired = false;
                    if (_showcaseStepIndex >= _showcaseSteps.Count)
                    {
                        _showcaseSettlingOut = true;
                        _showcaseExitElapsed = 0f;
                    }
                }
            }

            if (boxingWeight < 0.999f)
            {
                Vector3 hPelvisPos = Vector3.zero, hPelvisRot = Vector3.zero, hSpine = Vector3.zero, hChest = Vector3.zero, hHead = Vector3.zero;
                Vector3 hLSh = Vector3.zero, hLUa = Vector3.zero, hLEl = Vector3.zero;
                Vector3 hRSh = Vector3.zero, hRUa = Vector3.zero, hREl = Vector3.zero;
                Vector3 hLHip = Vector3.zero, hLKnee = Vector3.zero, hLFoot = Vector3.zero;
                Vector3 hRHip = Vector3.zero, hRKnee = Vector3.zero, hRFoot = Vector3.zero;

                EvaluateHangarShowcasePose(
                    ref hPelvisPos, ref hPelvisRot, ref hSpine, ref hChest, ref hHead,
                    ref hLSh, ref hLUa, ref hLEl,
                    ref hRSh, ref hRUa, ref hREl,
                    ref hLHip, ref hLKnee, ref hLFoot,
                    ref hRHip, ref hRKnee, ref hRFoot);

                pelvisPos = Vector3.Lerp(hPelvisPos, pelvisPos, boxingWeight);
                pelvisRot = Vector3.Lerp(hPelvisRot, pelvisRot, boxingWeight);
                spineRot = Vector3.Lerp(hSpine, spineRot, boxingWeight);
                chestRot = Vector3.Lerp(hChest, chestRot, boxingWeight);
                neckRot = Vector3.Lerp(Vector3.zero, neckRot, boxingWeight);
                headRot = Vector3.Lerp(hHead, headRot, boxingWeight);

                lShoulder = Vector3.Lerp(hLSh, lShoulder, boxingWeight);
                lUpperArm = Vector3.Lerp(hLUa, lUpperArm, boxingWeight);
                lElbow = Vector3.Lerp(hLEl, lElbow, boxingWeight);
                lForearm = Vector3.Lerp(Vector3.zero, lForearm, boxingWeight);
                lFist = Vector3.Lerp(Vector3.zero, lFist, boxingWeight);

                rShoulder = Vector3.Lerp(hRSh, rShoulder, boxingWeight);
                rUpperArm = Vector3.Lerp(hRUa, rUpperArm, boxingWeight);
                rElbow = Vector3.Lerp(hREl, rElbow, boxingWeight);
                rForearm = Vector3.Lerp(Vector3.zero, rForearm, boxingWeight);
                rFist = Vector3.Lerp(Vector3.zero, rFist, boxingWeight);

                lHip = Vector3.Lerp(hLHip, lHip, boxingWeight);
                lKnee = Vector3.Lerp(hLKnee, lKnee, boxingWeight);
                lFoot = Vector3.Lerp(hLFoot, lFoot, boxingWeight);
                rHip = Vector3.Lerp(hRHip, rHip, boxingWeight);
                rKnee = Vector3.Lerp(hRKnee, rKnee, boxingWeight);
                rFoot = Vector3.Lerp(hRFoot, rFoot, boxingWeight);
            }
        }

        private static float GetShowcaseStepDuration(VoiceActionKind step)
        {
            switch (step)
            {
                case VoiceActionKind.LeftJab: return 0.56f;
                case VoiceActionKind.RightCross: return 0.68f;
                case VoiceActionKind.LeftHook:
                case VoiceActionKind.RightHook:
                case VoiceActionKind.BodyRip: return 0.72f;
                case VoiceActionKind.Uppercut:
                case VoiceActionKind.KneeStrike: return 0.76f;
                case VoiceActionKind.LowLegKick:
                case VoiceActionKind.FrontPushKick: return 0.78f;
                case VoiceActionKind.RoundhouseKick:
                case VoiceActionKind.OverdriveHaymaker: return 0.90f;
                case VoiceActionKind.HighGuard:
                case VoiceActionKind.LowGuard: return 0.78f;
                case VoiceActionKind.SlipLeft:
                case VoiceActionKind.SlipRight: return 0.66f;
                default: return 0.64f;
            }
        }

        private void TriggerShowcaseStrikeFeedback(AttackType attack)
        {
            Transform strikeOrigin = rigRefs != null ? rigRefs.RightFist : null;
            bool isKick = attack == AttackType.LowLegKick || attack == AttackType.FrontPushKick ||
                          attack == AttackType.RoundhouseKick || attack == AttackType.KneeStrike;
            bool isLeft = attack == AttackType.LeftJab || attack == AttackType.LeftHook || attack == AttackType.BodyRip;
            bool isHeavy = attack == AttackType.OverdriveHaymaker || attack == AttackType.RoundhouseKick ||
                           attack == AttackType.Uppercut || attack == AttackType.KneeStrike;

            if (rigRefs != null)
            {
                if (attack == AttackType.KneeStrike) strikeOrigin = rigRefs.RightKnee != null ? rigRefs.RightKnee : rigRefs.RightShin;
                else if (isKick) strikeOrigin = rigRefs.RightFoot != null ? rigRefs.RightFoot : rigRefs.RightShin;
                else if (isLeft) strikeOrigin = rigRefs.LeftFist != null ? rigRefs.LeftFist : rigRefs.LeftForearm;
                else strikeOrigin = rigRefs.RightFist != null ? rigRefs.RightFist : rigRefs.RightForearm;
            }

            Vector3 originPos = strikeOrigin != null
                ? strikeOrigin.position + transform.forward * 0.16f
                : transform.position + Vector3.up * (isKick ? 0.95f : 1.55f) + transform.forward * 0.75f;

            ServiceHub.CombatAudio?.PlayServoWhir(originPos, isHeavy ? 0.95f : 0.68f);

            // Spawn crisp showcase kinetic spark flash right at peak strike extension!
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

        private void ApplyAttackArcOffsets(
            AttackType attack, AttackMotionPhase phase, float phaseProgress01,
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 headRot,
            ref Vector3 lShoulder, ref Vector3 lUpperArm, ref Vector3 lElbow, ref Vector3 lForearm, ref Vector3 lFist,
            ref Vector3 rShoulder, ref Vector3 rUpperArm, ref Vector3 rElbow, ref Vector3 rForearm, ref Vector3 rFist,
            ref Vector3 lHip, ref Vector3 lKnee, ref Vector3 lFoot,
            ref Vector3 rHip, ref Vector3 rKnee, ref Vector3 rFoot)
        {
            // Compute windup (-1..0) and strike extension (0..1) envelopes
            float windup = 0f;
            float snap = 0f;

            switch (phase)
            {
                case AttackMotionPhase.Telegraph:
                    windup = Mathf.SmoothStep(0f, 1f, phaseProgress01);
                    break;
                case AttackMotionPhase.Active:
                    // Fast explosive snap curve
                    float snapCurve = 1f - Mathf.Pow(1f - phaseProgress01, 3f);
                    windup = 1f - snapCurve;
                    snap = snapCurve;
                    break;
                case AttackMotionPhase.HitHold:
                    snap = 1f;
                    break;
                case AttackMotionPhase.Recoil:
                    snap = 1f - Mathf.SmoothStep(0f, 1f, phaseProgress01);
                    break;
            }

            switch (attack)
            {
                case AttackType.LeftJab:
                    pelvisPos += new Vector3(0f, -0.02f * snap, 0.16f * snap);
                    pelvisRot += new Vector3(0f, 10f * snap, 0f);
                    spineRot += new Vector3(4f * snap, -10f * windup + 22f * snap, -4f * snap);
                    chestRot += new Vector3(3f * snap, -6f * windup + 18f * snap, 0f);
                    headRot += new Vector3(0f, -26f * snap, 0f);

                    // Left arm chambers slightly then snaps straight out along +Z
                    lShoulder += new Vector3(-18f * snap, 14f * snap, 0f);
                    lUpperArm += new Vector3(12f * windup - 42f * snap, -6f * snap, -10f * snap);
                    lElbow += new Vector3(-14f * windup + 68f * snap, 0f, -14f * snap);
                    lForearm += new Vector3(0f, 55f * snap, 0f);
                    lFist += new Vector3(6f * snap, 0f, 0f);

                    // Right hand stays glued tight to chin
                    rUpperArm += new Vector3(-12f * snap, -8f * snap, -8f * snap);
                    break;

                case AttackType.RightCross:
                    pelvisPos += new Vector3(0f, -0.04f * snap, -0.06f * windup + 0.24f * snap);
                    pelvisRot += new Vector3(0f, 16f * windup - 32f * snap, 0f);
                    spineRot += new Vector3(8f * snap, 18f * windup - 36f * snap, 8f * snap);
                    chestRot += new Vector3(5f * snap, 14f * windup - 28f * snap, 6f * snap);
                    headRot += new Vector3(0f, -14f * windup + 42f * snap, 0f);

                    rShoulder += new Vector3(12f * windup - 26f * snap, -16f * snap, 0f);
                    rUpperArm += new Vector3(24f * windup - 56f * snap, 8f * snap, 14f * snap);
                    rElbow += new Vector3(-18f * windup + 86f * snap, 0f, 16f * snap);
                    rForearm += new Vector3(0f, -65f * snap, 0f);
                    rFist += new Vector3(8f * snap, 0f, 0f);

                    // Left hand pulls to high guard
                    lUpperArm += new Vector3(-14f * snap, 12f * snap, 12f * snap);
                    rHip += new Vector3(12f * snap, -18f * snap, 0f);
                    break;

                case AttackType.LeftHook:
                    pelvisPos += new Vector3(-0.08f * windup + 0.06f * snap, -0.05f * windup, 0.14f * snap);
                    pelvisRot += new Vector3(0f, -24f * windup + 34f * snap, 0f);
                    spineRot += new Vector3(6f * snap, -26f * windup + 44f * snap, 10f * windup - 12f * snap);
                    chestRot += new Vector3(4f * snap, -18f * windup + 34f * snap, 0f);
                    headRot += new Vector3(0f, 22f * windup - 42f * snap, 0f);

                    // Wide horizontal steel hook arc
                    lShoulder += new Vector3(-12f * snap, -18f * windup + 24f * snap, -24f * windup - 16f * snap);
                    lUpperArm += new Vector3(-30f * windup - 42f * snap, -30f * windup + 42f * snap, -54f * windup - 24f * snap);
                    lElbow += new Vector3(-18f * windup - 14f * snap, 0f, 36f * snap);
                    lForearm += new Vector3(0f, 45f * snap, 0f);
                    lHip += new Vector3(8f * snap, 16f * snap, 0f);
                    break;

                case AttackType.RightHook:
                    pelvisPos += new Vector3(0.10f * windup - 0.06f * snap, -0.05f * windup, 0.16f * snap);
                    pelvisRot += new Vector3(0f, 28f * windup - 42f * snap, 0f);
                    spineRot += new Vector3(8f * snap, 28f * windup - 48f * snap, -10f * windup + 14f * snap);
                    chestRot += new Vector3(4f * snap, 20f * windup - 38f * snap, 0f);
                    headRot += new Vector3(0f, -24f * windup + 48f * snap, 0f);

                    rShoulder += new Vector3(-14f * snap, 18f * windup - 26f * snap, 26f * windup + 18f * snap);
                    rUpperArm += new Vector3(-28f * windup - 46f * snap, 32f * windup - 44f * snap, 56f * windup + 26f * snap);
                    rElbow += new Vector3(-16f * windup - 12f * snap, 0f, -38f * snap);
                    rForearm += new Vector3(0f, -45f * snap, 0f);
                    rHip += new Vector3(10f * snap, -18f * snap, 0f);
                    break;

                case AttackType.Uppercut:
                    // Deep crouch dip -> explosive skyward hydraulic piston drive!
                    pelvisPos += new Vector3(0.06f * windup, -0.18f * windup + 0.08f * snap, 0.16f * snap);
                    pelvisRot += new Vector3(8f * windup - 10f * snap, 24f * windup - 30f * snap, 0f);
                    spineRot += new Vector3(18f * windup - 20f * snap, 20f * windup - 32f * snap, -12f * windup + 10f * snap);
                    chestRot += new Vector3(10f * windup - 16f * snap, 12f * windup - 24f * snap, 0f);
                    headRot += new Vector3(-6f * windup + 8f * snap, -18f * windup + 34f * snap, 0f);

                    rShoulder += new Vector3(24f * windup - 38f * snap, 0f, 16f * windup);
                    rUpperArm += new Vector3(42f * windup - 82f * snap, -8f * snap, 18f * windup - 12f * snap);
                    rElbow += new Vector3(10f * windup - 18f * snap, 0f, 0f);
                    rForearm += new Vector3(0f, 75f * snap, 0f);
                    break;

                case AttackType.BodyRip:
                    // Drops level low to dig brutal levered punch into opponent's TorsoCore / Ribs!
                    pelvisPos += new Vector3(-0.10f * windup + 0.04f * snap, -0.22f * windup - 0.14f * snap, 0.20f * snap);
                    pelvisRot += new Vector3(10f * snap, -20f * windup + 30f * snap, 0f);
                    spineRot += new Vector3(20f * windup + 16f * snap, -22f * windup + 36f * snap, 14f * windup - 12f * snap);
                    chestRot += new Vector3(12f * snap, -16f * windup + 26f * snap, 0f);
                    headRot += new Vector3(-16f * snap, 16f * windup - 32f * snap, 0f);

                    lShoulder += new Vector3(16f * windup - 12f * snap, 0f, -18f * windup);
                    lUpperArm += new Vector3(36f * windup - 22f * snap, -18f * windup + 34f * snap, -34f * windup + 8f * snap);
                    lElbow += new Vector3(-8f * windup + 24f * snap, 0f, 22f * snap);
                    lForearm += new Vector3(0f, 45f * snap, 0f);
                    break;

                case AttackType.OverdriveHaymaker:
                    // Massive windup coil -> colossal full-body hydraulic haymaker!
                    pelvisPos += new Vector3(0.14f * windup - 0.08f * snap, -0.14f * windup + 0.02f * snap, -0.14f * windup + 0.34f * snap);
                    pelvisRot += new Vector3(6f * windup, 42f * windup - 56f * snap, 0f);
                    spineRot += new Vector3(14f * windup + 14f * snap, 40f * windup - 60f * snap, -18f * windup + 20f * snap);
                    chestRot += new Vector3(10f * snap, 28f * windup - 46f * snap, 0f);
                    headRot += new Vector3(-6f * windup, -34f * windup + 58f * snap, 0f);

                    rShoulder += new Vector3(18f * windup - 30f * snap, 26f * windup - 32f * snap, 36f * windup + 12f * snap);
                    rUpperArm += new Vector3(22f * windup - 62f * snap, 44f * windup - 48f * snap, 64f * windup + 18f * snap);
                    rElbow += new Vector3(16f * windup + 48f * snap, 0f, -24f * snap);
                    rForearm += new Vector3(0f, -72f * snap, 0f);
                    rFist += new Vector3(12f * snap, 0f, 0f);

                    lUpperArm += new Vector3(18f * windup - 20f * snap, 18f * snap, -18f * windup);
                    rHip += new Vector3(18f * snap, -26f * snap, 0f);
                    break;

                case AttackType.LowLegKick:
                    // Heavy Muay Thai low calf/thigh chop pivoting hard through the hips!
                    pelvisPos += new Vector3(-0.08f * windup - 0.10f * snap, -0.04f * windup + 0.03f * snap, 0.12f * snap);
                    pelvisRot += new Vector3(0f, 18f * windup - 52f * snap, 12f * snap);
                    spineRot += new Vector3(4f * snap, -10f * windup - 18f * snap, 10f * snap);
                    chestRot += new Vector3(2f * snap, 14f * snap, 6f * snap);
                    headRot += new Vector3(-4f * snap, 36f * snap, -12f * snap);

                    // Left guard tight high; Right arm counter-swings down/back for heavy martial torque
                    lUpperArm += new Vector3(-16f * snap, 10f * snap, 14f * snap);
                    rShoulder += new Vector3(14f * snap, 0f, 18f * snap);
                    rUpperArm += new Vector3(46f * snap, -10f * snap, 26f * snap);
                    rElbow += new Vector3(38f * snap, 0f, 0f);

                    // Standing left leg plants firmly; Right leg whips across horizontally at leg height!
                    lHip += new Vector3(10f * snap, -14f * snap, -6f * snap);
                    lKnee += new Vector3(-14f * snap, 0f, 0f);
                    lFoot += new Vector3(4f * snap, 0f, 0f);

                    rHip += new Vector3(14f * windup - 56f * snap, -26f * snap, 12f * windup + 34f * snap);
                    rKnee += new Vector3(42f * windup - 18f * snap, 0f, 0f);
                    rFoot += new Vector3(32f * snap, 0f, 0f);
                    break;

                case AttackType.FrontPushKick:
                    // Explosive Spartan hydraulic teep straight into opponent's TorsoCore!
                    pelvisPos += new Vector3(-0.04f * snap, 0.02f * windup + 0.05f * snap, -0.06f * windup + 0.24f * snap);
                    pelvisRot += new Vector3(-14f * snap, -18f * snap, 6f * snap);
                    spineRot += new Vector3(-10f * windup - 18f * snap, 6f * snap, 4f * snap);
                    chestRot += new Vector3(-8f * snap, 6f * snap, 0f);
                    headRot += new Vector3(14f * snap, 12f * snap, 0f);

                    // High defensive boxing guard while driving piston foot forward
                    lUpperArm += new Vector3(-18f * snap, 8f * snap, 10f * snap);
                    rUpperArm += new Vector3(-10f * snap, -8f * snap, -6f * snap);

                    // Left standing leg anchors firmly; Right knee chambers high then pistons straight!
                    lHip += new Vector3(16f * snap, 0f, -4f * snap);
                    lKnee += new Vector3(-18f * snap, 0f, 0f);
                    lFoot += new Vector3(6f * snap, 0f, 0f);

                    rHip += new Vector3(-92f * windup - 96f * snap, -6f * snap, 4f * snap);
                    rKnee += new Vector3(88f * windup - 22f * snap, 0f, 0f);
                    rFoot += new Vector3(14f * windup - 28f * snap, 0f, 0f);
                    break;

                case AttackType.RoundhouseKick:
                    // Devastating high/mid sweeping steel roundhouse with full hip turnover!
                    pelvisPos += new Vector3(-0.10f * windup - 0.16f * snap, 0.03f * windup + 0.07f * snap, 0.14f * snap);
                    pelvisRot += new Vector3(-6f * snap, -24f * windup - 78f * snap, 14f * windup + 34f * snap);
                    spineRot += new Vector3(-8f * snap, 14f * snap, 10f * windup + 22f * snap);
                    chestRot += new Vector3(-4f * snap, 22f * snap, 10f * snap);
                    headRot += new Vector3(6f * snap, 44f * snap, -22f * snap);

                    // Left arm protects chin; Right arm whips downward for colossal hip balance
                    lUpperArm += new Vector3(-20f * snap, 14f * snap, 16f * snap);
                    rShoulder += new Vector3(18f * snap, 0f, 24f * snap);
                    rUpperArm += new Vector3(54f * snap, 0f, 34f * snap);
                    rElbow += new Vector3(44f * snap, 0f, 0f);

                    lHip += new Vector3(14f * snap, -24f * snap, -12f * snap);
                    lKnee += new Vector3(-20f * snap, 0f, 0f);

                    rHip += new Vector3(-64f * windup - 88f * snap, -18f * snap, 44f * windup + 64f * snap);
                    rKnee += new Vector3(84f * windup - 22f * snap, 0f, 0f);
                    rFoot += new Vector3(38f * snap, 0f, 0f);
                    break;

                case AttackType.KneeStrike:
                    // Brutal clinch hydraulic knee spear thrusting straight into TorsoCore/Head!
                    pelvisPos += new Vector3(0f, -0.08f * windup + 0.11f * snap, -0.08f * windup + 0.26f * snap);
                    pelvisRot += new Vector3(-16f * snap, 16f * windup - 24f * snap, 0f);
                    spineRot += new Vector3(14f * windup - 16f * snap, -8f * snap, 0f);
                    chestRot += new Vector3(8f * windup - 10f * snap, 0f, 0f);
                    headRot += new Vector3(12f * snap, 18f * snap, 0f);

                    // Both arms reach forward on telegraph then yank down powerfully as knee spears up!
                    lShoulder += new Vector3(-22f * windup + 14f * snap, 0f, 0f);
                    lUpperArm += new Vector3(-34f * windup + 32f * snap, 12f * windup, 12f * snap);
                    lElbow += new Vector3(18f * windup - 22f * snap, 0f, 0f);

                    rShoulder += new Vector3(-22f * windup + 14f * snap, 0f, 0f);
                    rUpperArm += new Vector3(-34f * windup + 32f * snap, -12f * windup, -12f * snap);
                    rElbow += new Vector3(18f * windup - 22f * snap, 0f, 0f);

                    // Standing left leg drives upward onto toes; Right knee spears sharply skyward!
                    lHip += new Vector3(18f * snap, 0f, 0f);
                    lKnee += new Vector3(-22f * snap, 0f, 0f);
                    lFoot += new Vector3(26f * snap, 0f, 0f);

                    rHip += new Vector3(26f * windup - 110f * snap, -10f * snap, 6f * snap);
                    rKnee += new Vector3(58f * windup + 92f * snap, 0f, 0f);
                    rFoot += new Vector3(40f * snap, 0f, 0f);
                    break;
            }
        }

        private void ApplyFlinchAndStumbleOffsets(
            ref Vector3 pelvisPos, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 headRot,
            ref Vector3 lUpperArm, ref Vector3 rUpperArm, ref Vector3 lHip, ref Vector3 rHip)
        {
            if (_flinchStrength > 0.01f)
            {
                float f = _flinchStrength * _flinchStrength;
                switch (_flinchPart)
                {
                    case BodyPartId.Head:
                        // Dramatic head snap back & away from punch direction
                        headRot += new Vector3(-34f * f, 28f * f * _flinchSideSign, -16f * f * _flinchSideSign);
                        chestRot += new Vector3(-12f * f, 12f * f * _flinchSideSign, 0f);
                        pelvisPos.z -= 0.08f * f;
                        break;

                    case BodyPartId.TorsoCore:
                        // Gut crunch fold forward
                        spineRot += new Vector3(28f * f, 0f, 0f);
                        chestRot += new Vector3(16f * f, 0f, 0f);
                        pelvisPos += new Vector3(0f, -0.09f * f, -0.10f * f);
                        lUpperArm += new Vector3(16f * f, 0f, 10f * f);
                        rUpperArm += new Vector3(16f * f, 0f, -10f * f);
                        break;

                    case BodyPartId.LeftArm:
                        spineRot += new Vector3(4f * f, -18f * f, -10f * f);
                        lUpperArm += new Vector3(24f * f, 0f, -26f * f);
                        break;

                    case BodyPartId.RightArm:
                        spineRot += new Vector3(4f * f, 18f * f, 10f * f);
                        rUpperArm += new Vector3(24f * f, 0f, 26f * f);
                        break;

                    case BodyPartId.Legs:
                        pelvisPos.y -= 0.16f * f;
                        lHip += new Vector3(-16f * f, 0f, 0f);
                        rHip += new Vector3(-14f * f, 0f, 0f);
                        spineRot += new Vector3(14f * f, 0f, 12f * f * _flinchSideSign);
                        break;
                }
            }

            if (_stumbleStrength > 0.01f)
            {
                float s = _stumbleStrength;
                float wobble = Mathf.Sin(_animTime * 16f) * s;
                pelvisPos += new Vector3(0.14f * wobble * _stumbleSideSign, -0.10f * s, 0.08f * s);
                spineRot += new Vector3(16f * s, 0f, 22f * wobble);
                lUpperArm += new Vector3(-12f * s, 0f, -28f * s);
                rUpperArm += new Vector3(-12f * s, 0f, 28f * s);
            }
        }

        private void ApplyLimbDamagePostureDegradation(
            ref Vector3 pelvisPos, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 headRot,
            ref Vector3 lShoulder, ref Vector3 lUpperArm, ref Vector3 lElbow,
            ref Vector3 rShoulder, ref Vector3 rUpperArm, ref Vector3 rElbow,
            ref Vector3 lHip, ref Vector3 lKnee, ref Vector3 rHip, ref Vector3 rKnee)
        {
            if (limbDamage == null || limbDamage.Vitals == null) return;

            // Damaged LeftArm droops & twitches hydraulically
            float leftArmDmg = limbDamage.Vitals.LeftArm.Damage01;
            if (leftArmDmg > 0.50f && _attackPhase == AttackMotionPhase.None)
            {
                float droop = Mathf.Clamp01((leftArmDmg - 0.50f) / 0.50f);
                float twitch = droop * 6.5f * _glitchSign;
                lShoulder += new Vector3(8f * droop, 0f, -8f * droop);
                lUpperArm += new Vector3(32f * droop + twitch, 0f, -14f * droop);
                lElbow += new Vector3(38f * droop, 0f, 0f);
            }

            // Damaged RightArm droops & twitches
            float rightArmDmg = limbDamage.Vitals.RightArm.Damage01;
            if (rightArmDmg > 0.50f && _attackPhase == AttackMotionPhase.None)
            {
                float droop = Mathf.Clamp01((rightArmDmg - 0.50f) / 0.50f);
                float twitch = droop * 6.5f * -_glitchSign;
                rShoulder += new Vector3(8f * droop, 0f, 8f * droop);
                rUpperArm += new Vector3(32f * droop + twitch, 0f, 14f * droop);
                rElbow += new Vector3(38f * droop, 0f, 0f);
            }

            // Damaged Legs cause hunched asymmetric limp
            float legsDmg = limbDamage.Vitals.Legs.Damage01;
            if (legsDmg > 0.50f)
            {
                float limp = Mathf.Clamp01((legsDmg - 0.50f) / 0.50f);
                float limpCycle = Mathf.Sin(_animTime * 4.5f) * limp;
                pelvisPos.y -= 0.08f * limp + Mathf.Abs(limpCycle) * 0.04f;
                spineRot += new Vector3(8f * limp, 0f, 7f * limp + limpCycle * 6f);
                lKnee += new Vector3(14f * limp, 0f, 0f);
                rHip += new Vector3(-8f * limp, 0f, 0f);
                rKnee += new Vector3(10f * limp, 0f, 0f);
            }

            // Damaged Head tilts & glitches
            float headGlitch = limbDamage.GetHeadGlitchIntensity01();
            if (headGlitch > 0.25f)
            {
                headRot += new Vector3(6f * headGlitch, 5f * headGlitch * _glitchSign, 10f * headGlitch);
            }

            // Overheated Core heavy hydraulic vent hunch
            if (limbDamage.CoreHeat > 70f)
            {
                float overheat01 = Mathf.Clamp01((limbDamage.CoreHeat - 70f) / 30f);
                float heave = Mathf.Sin(_animTime * 7.5f) * 4.5f * overheat01;
                chestRot += new Vector3(6f * overheat01 + heave, 0f, 0f);
            }
        }

        private void EvaluateKnockdownAndRecoveryPose(
            ref Vector3 pelvisPos, ref Vector3 pelvisRot, ref Vector3 spineRot, ref Vector3 chestRot, ref Vector3 headRot,
            ref Vector3 lShoulder, ref Vector3 lUpperArm, ref Vector3 lElbow,
            ref Vector3 rShoulder, ref Vector3 rUpperArm, ref Vector3 rElbow,
            ref Vector3 lHip, ref Vector3 lKnee, ref Vector3 rHip, ref Vector3 rKnee)
        {
            float fall = Mathf.SmoothStep(0f, 1f, _knockdownFallProgress01);
            float bounce = _knockdownFallProgress01 > 0.7f
                ? Mathf.Sin((_knockdownFallProgress01 - 0.7f) * Mathf.PI * 3.33f) * 0.06f * (1f - _knockdownFallProgress01)
                : 0f;

            float pelvisHeight = rigRefs != null && rigRefs.Pelvis != null && _restPoses.TryGetValue(rigRefs.Pelvis, out var pRest)
                ? pRest.LocalPosition.y
                : 1.12f;

            // Ground drop distance so fallen chassis rests cleanly on canvas (Y ~ 0.26m)
            float fullDropY = -(pelvisHeight - 0.26f);
            float stumbleOffset = _recoveryStumbleDip * 0.18f;

            // Fallen flat-on-back pose
            Vector3 fallenPos = new Vector3(0f, fullDropY + bounce, -0.45f);
            Vector3 fallenPelvisRot = new Vector3(-84f, 0f, 14f * _knockdownSideRoll);
            Vector3 fallenSpineRot = new Vector3(8f, 0f, 0f);
            Vector3 fallenHeadRot = new Vector3(14f, 22f * _knockdownSideRoll, 0f);
            Vector3 fallenLArm = new Vector3(-18f, 0f, -48f);
            Vector3 fallenRArm = new Vector3(-22f, 0f, 52f);
            Vector3 fallenLElbow = new Vector3(-20f, 0f, 0f);
            Vector3 fallenRElbow = new Vector3(-24f, 0f, 0f);
            Vector3 fallenLHip = new Vector3(-12f, 0f, -14f);
            Vector3 fallenRHip = new Vector3(-18f, 0f, 16f);
            Vector3 fallenLKnee = new Vector3(18f, 0f, 0f);
            Vector3 fallenRKnee = new Vector3(28f, 0f, 0f);

            if (_recoveryProgress01 <= 0.01f)
            {
                pelvisPos = fallenPos * fall;
                pelvisRot = fallenPelvisRot * fall;
                spineRot = fallenSpineRot * fall;
                headRot = fallenHeadRot * fall;
                lUpperArm = fallenLArm * fall;
                rUpperArm = fallenRArm * fall;
                lElbow = fallenLElbow * fall;
                rElbow = fallenRElbow * fall;
                lHip = fallenLHip * fall;
                rHip = fallenRHip * fall;
                lKnee = fallenLKnee * fall;
                rKnee = fallenRKnee * fall;
                return;
            }

            // Animate 1 of 3 distinct KnockdownRecoveryStyles smoothly from fallen -> standing
            float p = Mathf.Clamp01(_recoveryProgress01 - stumbleOffset * 0.6f);

            switch (_recoveryStyle)
            {
                case KnockdownRecoveryStyle.LegThrust:
                    // Plants one knee on canvas, drives upward explosively with legs!
                    if (p < 0.5f)
                    {
                        float sub = p * 2f;
                        pelvisPos = Vector3.Lerp(fallenPos, new Vector3(0f, fullDropY * 0.58f - stumbleOffset, -0.15f), sub);
                        pelvisRot = Vector3.Lerp(fallenPelvisRot, new Vector3(18f, 10f, 0f), sub);
                        spineRot = Vector3.Lerp(fallenSpineRot, new Vector3(24f, 0f, 0f), sub);
                        lHip = Vector3.Lerp(fallenLHip, new Vector3(-86f, 0f, -8f), sub);
                        lKnee = Vector3.Lerp(fallenLKnee, new Vector3(95f, 0f, 0f), sub);
                        rHip = Vector3.Lerp(fallenRHip, new Vector3(-16f, 0f, 8f), sub);
                        rKnee = Vector3.Lerp(fallenRKnee, new Vector3(105f, 0f, 0f), sub);
                        lUpperArm = Vector3.Lerp(fallenLArm, new Vector3(-42f, 0f, -10f), sub);
                        rUpperArm = Vector3.Lerp(fallenRArm, new Vector3(-35f, 0f, 12f), sub);
                        lElbow = Vector3.Lerp(fallenLElbow, new Vector3(-45f, 0f, 0f), sub);
                        rElbow = Vector3.Lerp(fallenRElbow, new Vector3(-60f, 0f, 0f), sub);
                    }
                    else
                    {
                        float sub = (p - 0.5f) * 2f;
                        pelvisPos = Vector3.Lerp(new Vector3(0f, fullDropY * 0.58f - stumbleOffset, -0.15f), new Vector3(0f, -0.09f, 0f), sub);
                        pelvisRot = Vector3.Lerp(new Vector3(18f, 10f, 0f), new Vector3(4f, 18f, 0f), sub);
                        spineRot = Vector3.Lerp(new Vector3(24f, 0f, 0f), new Vector3(8f, 8f, 0f), sub);
                        lHip = Vector3.Lerp(new Vector3(-86f, 0f, -8f), new Vector3(-20f, 0f, -6f), sub);
                        lKnee = Vector3.Lerp(new Vector3(95f, 0f, 0f), new Vector3(26f, 0f, 0f), sub);
                        rHip = Vector3.Lerp(new Vector3(-16f, 0f, 8f), new Vector3(10f, 0f, 6f), sub);
                        rKnee = Vector3.Lerp(new Vector3(105f, 0f, 0f), new Vector3(22f, 0f, 0f), sub);
                        lUpperArm = Vector3.Lerp(new Vector3(-42f, 0f, -10f), new Vector3(-46f, 0f, 12f), sub);
                        rUpperArm = Vector3.Lerp(new Vector3(-35f, 0f, 12f), new Vector3(-38f, 0f, -14f), sub);
                        lElbow = Vector3.Lerp(new Vector3(-45f, 0f, 0f), new Vector3(-72f, 0f, 0f), sub);
                        rElbow = Vector3.Lerp(new Vector3(-60f, 0f, 0f), new Vector3(-86f, 0f, 0f), sub);
                    }
                    break;

                case KnockdownRecoveryStyle.HandPushUp:
                    // Rolls onto chest/fists, heavy hydraulic push-up off canvas!
                    if (p < 0.55f)
                    {
                        float sub = p / 0.55f;
                        pelvisPos = Vector3.Lerp(fallenPos, new Vector3(0f, fullDropY * 0.62f - stumbleOffset, 0.12f), sub);
                        pelvisRot = Vector3.Lerp(fallenPelvisRot, new Vector3(68f, 0f, 0f), sub);
                        spineRot = Vector3.Lerp(fallenSpineRot, new Vector3(-22f, 0f, 0f), sub);
                        headRot = Vector3.Lerp(fallenHeadRot, new Vector3(-30f, 0f, 0f), sub);
                        lUpperArm = Vector3.Lerp(fallenLArm, new Vector3(-82f, 0f, -18f), sub);
                        rUpperArm = Vector3.Lerp(fallenRArm, new Vector3(-82f, 0f, 18f), sub);
                        lElbow = Vector3.Lerp(fallenLElbow, new Vector3(-22f, 0f, 0f), sub);
                        rElbow = Vector3.Lerp(fallenRElbow, new Vector3(-22f, 0f, 0f), sub);
                        lHip = Vector3.Lerp(fallenLHip, new Vector3(-45f, 0f, -10f), sub);
                        rHip = Vector3.Lerp(fallenRHip, new Vector3(-45f, 0f, 10f), sub);
                        lKnee = Vector3.Lerp(fallenLKnee, new Vector3(72f, 0f, 0f), sub);
                        rKnee = Vector3.Lerp(fallenRKnee, new Vector3(72f, 0f, 0f), sub);
                    }
                    else
                    {
                        float sub = (p - 0.55f) / 0.45f;
                        pelvisPos = Vector3.Lerp(new Vector3(0f, fullDropY * 0.62f - stumbleOffset, 0.12f), new Vector3(0f, -0.10f, 0f), sub);
                        pelvisRot = Vector3.Lerp(new Vector3(68f, 0f, 0f), new Vector3(6f, 16f, 0f), sub);
                        spineRot = Vector3.Lerp(new Vector3(-22f, 0f, 0f), new Vector3(12f, 6f, 0f), sub);
                        headRot = Vector3.Lerp(new Vector3(-30f, 0f, 0f), new Vector3(-6f, -16f, 0f), sub);
                        lUpperArm = Vector3.Lerp(new Vector3(-82f, 0f, -18f), new Vector3(-42f, 0f, 10f), sub);
                        rUpperArm = Vector3.Lerp(new Vector3(-82f, 0f, 18f), new Vector3(-36f, 0f, -12f), sub);
                        lElbow = Vector3.Lerp(new Vector3(-22f, 0f, 0f), new Vector3(-70f, 0f, 0f), sub);
                        rElbow = Vector3.Lerp(new Vector3(-22f, 0f, 0f), new Vector3(-82f, 0f, 0f), sub);
                        lHip = Vector3.Lerp(new Vector3(-45f, 0f, -10f), new Vector3(-18f, 0f, -6f), sub);
                        rHip = Vector3.Lerp(new Vector3(-45f, 0f, 10f), new Vector3(8f, 0f, 6f), sub);
                        lKnee = Vector3.Lerp(new Vector3(72f, 0f, 0f), new Vector3(28f, 0f, 0f), sub);
                        rKnee = Vector3.Lerp(new Vector3(72f, 0f, 0f), new Vector3(24f, 0f, 0f), sub);
                    }
                    break;

                case KnockdownRecoveryStyle.RollAndStand:
                    // Dramatic momentum kip-up rock on spine when both arms & legs are ruined!
                    float rock = Mathf.Sin(p * Mathf.PI * 2.5f) * (1f - p) * 28f;
                    pelvisPos = Vector3.Lerp(fallenPos, new Vector3(0f, -0.12f - stumbleOffset, 0f), Mathf.Pow(p, 1.35f));
                    pelvisRot = Vector3.Lerp(fallenPelvisRot + new Vector3(rock, 0f, 35f * (1f - p) * _knockdownSideRoll), new Vector3(8f, 14f, 0f), p);
                    spineRot = Vector3.Lerp(new Vector3(38f, 0f, 18f * _knockdownSideRoll), new Vector3(14f, 4f, 0f), p);
                    chestRot = Vector3.Lerp(new Vector3(24f, 0f, 0f), new Vector3(6f, 0f, 0f), p);
                    lHip = Vector3.Lerp(new Vector3(-78f, 0f, -12f), new Vector3(-20f, 0f, -6f), p);
                    rHip = Vector3.Lerp(new Vector3(-74f, 0f, 12f), new Vector3(10f, 0f, 6f), p);
                    lKnee = Vector3.Lerp(new Vector3(88f, 0f, 0f), new Vector3(30f, 0f, 0f), p);
                    rKnee = Vector3.Lerp(new Vector3(84f, 0f, 0f), new Vector3(28f, 0f, 0f), p);
                    lUpperArm = Vector3.Lerp(new Vector3(-24f, 0f, -35f), new Vector3(-34f, 0f, 6f), p);
                    rUpperArm = Vector3.Lerp(new Vector3(-24f, 0f, 35f), new Vector3(-30f, 0f, -8f), p);
                    lElbow = Vector3.Lerp(new Vector3(-40f, 0f, 0f), new Vector3(-56f, 0f, 0f), p);
                    rElbow = Vector3.Lerp(new Vector3(-40f, 0f, 0f), new Vector3(-62f, 0f, 0f), p);
                    break;
            }
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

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
            _matchPhase = newPhase;
        }
    }
}

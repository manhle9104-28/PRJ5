using System;
using Steelbond.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Steelbond.Cameras
{
    /// <summary>
    /// 5-mode cinematic 3D Camera Controller for STEELBOND operating on Camera.main.
    /// Modes: CockpitFirstPerson (1), ThirdPersonFighter (2), OverheadTactical (3),
    /// BroadcastTV (4), GarageInspect (5, default in Hangar).
    /// Also manages impact screen shake, replay camera override, and dynamic URP 17.6
    /// Global Volume Chromatic Aberration / Vignette / Bloom punch spikes.
    /// </summary>
    [DisallowMultipleComponent]
    public class SteelbondCameraDirector : MonoBehaviour, ICameraDirector
    {
        [Header("Camera Target & Defaults")]
        public Camera TargetCamera;
        public CameraMode DefaultMode = CameraMode.GarageInspect;
        public bool EnableKeyboardHotkeys = true;

        [Header("Cockpit Mode Settings")]
        public float CockpitNearClip = 0.06f;
        public float DefaultNearClip = 0.15f;
        public float CockpitForwardOffset = 0.06f;
        public float CockpitFov = 72f;

        [Header("Third Person Fighter Settings")]
        public float ThirdPersonFov = 48f;
        public float ThirdPersonMinDist = 3.95f;
        public float ThirdPersonMaxDist = 6.55f;
        public float ThirdPersonHeight = 1.82f;
        public float ThirdPersonLateralLead = 1.72f;

        [Header("Overhead Tactical Settings")]
        public float OverheadHeight = 9.2f;
        public float OverheadBackOffset = -3.8f;
        public float OverheadFov = 50f;

        [Header("Broadcast TV Settings")]
        public float BroadcastSideDistance = 6.05f;
        public float BroadcastHeight = 2.42f;
        public float BroadcastBaseFov = 42f;
        public float BroadcastZoomFov = 33f;

        [Header("Garage Inspect Settings")]
        public bool TurntableAutoOrbit = true;
        public float TurntableSpeedDegPerSec = 4.0f;
        public float HangarEntryTurntableDelay = 4.0f;
        public float OrbitSensitivity = 0.34f;
        public float ZoomSensitivity = 0.55f;
        public float MinInspectDistance = 0.95f;
        public float MaxInspectDistance = 7.6f;
        public float GarageInspectFov = 42f;

        public CameraMode CurrentMode { get; private set; } = CameraMode.GarageInspect;
        public float CockpitCrackLevel01 { get; private set; }
        public bool IsReplayOverrideActive => _replayOverrideActive;
        public bool IsDualCompareActive => _dualCompareInspectActive;
        public bool IsVoiceShowcaseActive => _voiceShowcaseInspectActive;

        private RobotRigRefs _playerRig;
        private RobotRigRefs _opponentRig;
        private RobotRigRefs _inspectTargetRig;

        // Smooth camera pose state
        private Vector3 _smoothedPos;
        private Quaternion _smoothedRot = Quaternion.identity;
        private float _smoothedFov = 45f;
        private bool _poseInitialized;

        // Garage inspect orbit state (Wave 15 heroic low-angle framing for 2.32-2.56m boxers)
        private float _inspectYawOffset = 26f;
        private float _inspectPitch = -1.6f;
        private float _inspectDistance = 4.42f;
        private float _targetInspectYawOffset = 26f;
        private float _targetInspectPitch = -1.6f;
        private float _targetInspectDistance = 4.42f;
        private Vector3 _inspectLocalFocusOffset = new Vector3(0f, 1.34f, 0f);
        private Vector3 _targetInspectLocalFocusOffset = new Vector3(0f, 1.34f, 0f);
        private Transform _inspectFocusJoint;
        private float _manualOrbitPauseTimer = 4.0f;
        private bool _dualCompareInspectActive;
        private bool _voiceShowcaseInspectActive;

        // Broadcast exchange zoom
        private float _broadcastZoomPulse;

        // Cockpit punch bob & hit recoil
        private Vector3 _cockpitRecoilOffset;
        private Vector3 _cockpitRecoilEuler;

        // Screen shake, multi-ton footstep mass tremor & directional punch camera kick
        private float _shakeAmplitude;
        private float _shakeDuration;
        private float _shakeTimer;
        private float _shakeSeed;
        private Vector3 _massTremorOffset;
        private Vector3 _directionalKickOffset;
        private float _directionalKickRoll;

        // Replay & Wave 16/19 Post-KO / Decisive-Blow unscaled camera overrides
        private bool _replayOverrideActive;
        private Vector3 _replayFocusPoint;
        private Vector3 _smoothedReplayFocus;
        private float _replayProgress01;
        private float _smoothedReplayProgress01;
        private float _replayStartYawDeg;
        private float _replayGlideElapsedUnscaled;
        private bool _decisiveReplayCameraActive;
        private Transform _decisiveAttacker;
        private Transform _decisiveVictim;
        private bool _postKoFallHoldActive;
        private Transform _postKoFallenLoser;
        private Transform _postKoWinner;
        private float _postKoHoldElapsed;
        private float _postKoStartYawDeg;

        // URP Post-Processing Volume state
        private Volume _globalVolume;
        private ChromaticAberration _chromaticAberration;
        private Vignette _vignette;
        private Bloom _bloom;
        private float _baseVignetteIntensity = 0.22f;
        private float _baseBloomIntensity = 0.25f;
        private float _caSpike;
        private float _vignetteSpike;
        private float _bloomSpike;
        private float _hitTintRed;
        private float _flashFovPunch;

        private CameraMode _lastCombatMode = CameraMode.ThirdPersonFighter;

        private void Awake()
        {
            CurrentMode = DefaultMode;
            _shakeSeed = UnityEngine.Random.Range(0f, 100f);
            // Upgrade any previously scene-serialized defaults cleanly
            if (Mathf.Approximately(TurntableSpeedDegPerSec, 7.5f))
                TurntableSpeedDegPerSec = 4.0f;
            if (Mathf.Approximately(BroadcastHeight, 2.15f))
                BroadcastHeight = 3.05f;
            if (Mathf.Approximately(BroadcastSideDistance, 6.35f))
                BroadcastSideDistance = 5.75f;
            if (Mathf.Approximately(MaxInspectDistance, 6.2f))
                MaxInspectDistance = 7.2f;
            _manualOrbitPauseTimer = HangarEntryTurntableDelay;
            ServiceHub.Register<ICameraDirector>(this);
        }

        private void OnEnable()
        {
            ServiceHub.Register<ICameraDirector>(this);
            CombatEvents.OnHitLanded += HandleHitLanded;
            CombatEvents.OnArmorDetached += HandleArmorDetached;
            CombatEvents.OnKnockdownStarted += HandleKnockdownStarted;
            CombatEvents.OnLimbDamageUpdated += HandleLimbDamageUpdated;
            CombatEvents.OnVitalsUpdated += HandleVitalsUpdated;
            CombatEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
            CombatEvents.OnFootstepPlanted += HandleFootstepPlanted;
            CombatEvents.OnCounterBreakerLanded += HandleCounterBreakerLanded;
            CombatEvents.OnGuardCrushed += HandleGuardCrushed;
        }

        private void OnDisable()
        {
            CombatEvents.OnHitLanded -= HandleHitLanded;
            CombatEvents.OnArmorDetached -= HandleArmorDetached;
            CombatEvents.OnKnockdownStarted -= HandleKnockdownStarted;
            CombatEvents.OnLimbDamageUpdated -= HandleLimbDamageUpdated;
            CombatEvents.OnVitalsUpdated -= HandleVitalsUpdated;
            CombatEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;
            CombatEvents.OnFootstepPlanted -= HandleFootstepPlanted;
            CombatEvents.OnCounterBreakerLanded -= HandleCounterBreakerLanded;
            CombatEvents.OnGuardCrushed -= HandleGuardCrushed;
        }

        private void Start()
        {
            EnsureCameraAndPostProcessing();
            _manualOrbitPauseTimer = HangarEntryTurntableDelay;
            SetCameraMode(CurrentMode, instant: true);
        }

        private void OnDestroy()
        {
            ServiceHub.Unregister<ICameraDirector>(this);
        }

        /// <summary>
        /// Binds Player (fighter 0) and Opponent (fighter 1) rigs to the camera director.
        /// </summary>
        public void BindFighters(RobotRigRefs playerRig, RobotRigRefs opponentRig)
        {
            _playerRig = playerRig;
            _opponentRig = opponentRig;
            if (_inspectTargetRig == null || (_playerRig != null && CurrentMode == CameraMode.GarageInspect))
            {
                _inspectTargetRig = _playerRig != null ? _playerRig : _opponentRig;
                _inspectFocusJoint = null;
            }
        }

        /// <summary>
        /// Convenience alias matching brief signature.
        /// </summary>
        public void SetFighters(RobotRigRefs player, RobotRigRefs opponent)
        {
            BindFighters(player, opponent);
        }

        public void SetCameraMode(CameraMode mode, bool instant = false)
        {
            _postKoFallHoldActive = false;
            CurrentMode = mode;
            if (mode != CameraMode.GarageInspect)
            {
                _lastCombatMode = mode;
            }
            else if (_inspectTargetRig == null)
            {
                _inspectTargetRig = _playerRig != null ? _playerRig : _opponentRig;
            }

            if (TargetCamera == null) EnsureCameraAndPostProcessing();
            if (TargetCamera != null)
            {
                TargetCamera.nearClipPlane = mode == CameraMode.CockpitFirstPerson ? CockpitNearClip : DefaultNearClip;
            }

            if (instant)
            {
                _poseInitialized = false;
            }

            CombatEvents.RaiseCameraModeChanged(mode);
        }

        public void CycleCameraMode()
        {
            int next = ((int)CurrentMode + 1) % 5;
            SetCameraMode((CameraMode)next, instant: false);
        }

        public void FocusOnGarageInspect(RobotRigRefs targetRig, bool active)
        {
            if (targetRig != null)
            {
                _inspectTargetRig = targetRig;
                _inspectFocusJoint = null;
            }

            if (active)
            {
                FocusInspectPreset("Full");
                SetCameraMode(CameraMode.GarageInspect, instant: false);
            }
            else if (CurrentMode == CameraMode.GarageInspect)
            {
                SetCameraMode(_lastCombatMode, instant: false);
            }
        }

        /// <summary>
        /// Smoothly frames a specific area of the robot in GarageInspect mode:
        /// "Full", "Head", "Core", "Arm", "Legs", "DualCompare" (both robots side-by-side),
        /// or "VoiceShowcase" (full-body center-left framing clear of the right-side Voice Studio drawer).
        /// </summary>
        public void FocusInspectPreset(string preset)
        {
            if (string.IsNullOrEmpty(preset)) preset = "Full";
            string key = preset.Trim().ToLowerInvariant();
            _inspectFocusJoint = null;
            _dualCompareInspectActive = false;
            _voiceShowcaseInspectActive = false;
            _manualOrbitPauseTimer = HangarEntryTurntableDelay;

            var rig = _inspectTargetRig != null ? _inspectTargetRig : _playerRig;
            bool isColossal = rig != null && rig.ModelId == RobotModelId.ObsidianRex;
            bool isHeavy = rig != null && rig.ModelId == RobotModelId.ShogunPulse;

            if (key.Contains("voice") || key.Contains("showcase") || key.Contains("studio") || key.Contains("xem chiêu"))
            {
                _voiceShowcaseInspectActive = true;
                _targetInspectLocalFocusOffset = new Vector3(0f, isColossal ? 1.38f : 1.34f, 0f);
                _targetInspectDistance = isColossal ? 4.62f : 4.48f;
                _targetInspectPitch = 1.5f;
                _targetInspectYawOffset = 22f;
            }
            else if (key.Contains("dual") || key.Contains("compare") || key.Contains("so sánh") || key.Contains("2 mẫu"))
            {
                _dualCompareInspectActive = true;
                _manualOrbitPauseTimer = HangarEntryTurntableDelay + 2.0f;
                _targetInspectLocalFocusOffset = new Vector3(0f, 1.36f, 0f);
                _targetInspectDistance = 5.35f;
                _targetInspectPitch = 3.5f;
                _targetInspectYawOffset = 6f;
            }
            else if (key.Contains("head") || key.Contains("đầu") || key.Contains("kính"))
            {
                _inspectFocusJoint = rig != null ? (rig.Head != null ? rig.Head : rig.Neck) : null;
                _targetInspectLocalFocusOffset = new Vector3(0f, isColossal ? 2.40f : (isHeavy ? 2.30f : 2.24f), 0.04f);
                _targetInspectDistance = 1.38f;
                _targetInspectPitch = -1.0f;
                _targetInspectYawOffset = 22f;
            }
            else if (key.Contains("core") || key.Contains("torso") || key.Contains("lõi") || key.Contains("ngực"))
            {
                _inspectFocusJoint = rig != null ? (rig.ChestCore != null ? rig.ChestCore : rig.Spine) : null;
                _targetInspectLocalFocusOffset = new Vector3(0f, isColossal ? 1.92f : 1.84f, 0.06f);
                _targetInspectDistance = 1.62f;
                _targetInspectPitch = 2.0f;
                _targetInspectYawOffset = 18f;
            }
            else if (key.Contains("arm") || key.Contains("tay") || key.Contains("vai"))
            {
                _inspectFocusJoint = rig != null ? (rig.LeftUpperArm != null ? rig.LeftUpperArm : rig.LeftShoulder) : null;
                _targetInspectLocalFocusOffset = new Vector3(-0.48f, isColossal ? 1.78f : 1.70f, 0.08f);
                _targetInspectDistance = 1.92f;
                _targetInspectPitch = 4.0f;
                _targetInspectYawOffset = -44f;
            }
            else if (key.Contains("leg") || key.Contains("chân") || key.Contains("gối"))
            {
                _inspectFocusJoint = rig != null ? (rig.LeftKnee != null ? rig.LeftKnee : rig.Pelvis) : null;
                _targetInspectLocalFocusOffset = new Vector3(0f, isColossal ? 0.82f : 0.78f, 0.04f);
                _targetInspectDistance = 2.45f;
                _targetInspectPitch = 8.0f;
                _targetInspectYawOffset = 32f;
            }
            else
            {
                // Wave 15 Heroic Low-Angle Full-Body shot (cam Y ~1.22m pitching gently upward at Y ~1.34m, adaptive for 2.32-2.56m boxers)
                _inspectFocusJoint = null;
                _targetInspectLocalFocusOffset = new Vector3(0f, isColossal ? 1.36f : (isHeavy ? 1.34f : 1.32f), 0f);
                _targetInspectDistance = isColossal ? 4.58f : (isHeavy ? 4.44f : 4.32f);
                _targetInspectPitch = isColossal ? -1.8f : (isHeavy ? -1.6f : -1.5f);
                _targetInspectYawOffset = 26f;
            }

            if (CurrentMode != CameraMode.GarageInspect)
            {
                _inspectYawOffset = _targetInspectYawOffset;
                _inspectPitch = _targetInspectPitch;
                _inspectDistance = _targetInspectDistance;
                _inspectLocalFocusOffset = _targetInspectLocalFocusOffset;
                SetCameraMode(CameraMode.GarageInspect, instant: false);
            }
            else
            {
                // Ensure shortest angular transition without spinning multiple revolutions
                _inspectYawOffset = _targetInspectYawOffset - Mathf.DeltaAngle(_inspectYawOffset, _targetInspectYawOffset);
            }
        }

        public void SetDualCompareFocus(bool active)
        {
            FocusInspectPreset(active ? "DualCompare" : "Full");
        }

        public void SetVoiceShowcaseFocus(bool active)
        {
            FocusInspectPreset(active ? "VoiceShowcase" : "Full");
        }

        public void SetTurntableAutoOrbit(bool enabled)
        {
            TurntableAutoOrbit = enabled;
        }

        public void ToggleTurntableAutoOrbit()
        {
            TurntableAutoOrbit = !TurntableAutoOrbit;
        }

        /// <summary>
        /// Overrides the camera during Slow-Mo Knockdown Replay, sweeping a tight dramatic arc around focusPoint.
        /// </summary>
        public void SetReplayCameraOverride(bool active, Vector3 focusPoint, float progress01)
        {
            if (active && !_replayOverrideActive)
            {
                Vector3 camOffset = (TargetCamera != null ? TargetCamera.transform.position : transform.position) - focusPoint;
                camOffset.y = 0f;
                _replayStartYawDeg = camOffset.sqrMagnitude > 0.01f
                    ? Mathf.Atan2(camOffset.x, camOffset.z) * Mathf.Rad2Deg
                    : 35f;
                _smoothedReplayFocus = focusPoint;
                _smoothedReplayProgress01 = Mathf.Clamp01(progress01);
                _replayGlideElapsedUnscaled = 0f;
            }

            _replayOverrideActive = active;
            _replayFocusPoint = focusPoint;
            _replayProgress01 = Mathf.Clamp01(progress01);
            if (!active)
            {
                _decisiveReplayCameraActive = false;
                _decisiveAttacker = null;
                _decisiveVictim = null;
            }

            if (TargetCamera != null)
            {
                TargetCamera.nearClipPlane = (!active && CurrentMode == CameraMode.CockpitFirstPerson)
                    ? CockpitNearClip
                    : DefaultNearClip;
            }
        }

        /// <summary>
        /// Wave 16 — Dramatic low-angle sweeping camera focusing cleanly on the defeated fighter
        /// lying on the steel canvas while the winner stands tall / begins their Zeus walk-away
        /// (clamped Y >= 0.72m and strictly inside the steel ring cables).
        /// </summary>
        public void EnterPostKoFallHoldCamera(Transform fallenLoser, Transform winner)
        {
            _replayOverrideActive = false;
            _decisiveReplayCameraActive = false;
            _postKoFallHoldActive = true;
            _postKoFallenLoser = fallenLoser;
            _postKoWinner = winner;
            _postKoHoldElapsed = 0f;

            Vector3 loserPos = fallenLoser != null ? fallenLoser.position : Vector3.zero;
            Vector3 winnerPos = winner != null ? winner.position : loserPos + Vector3.forward * 2.0f;
            Vector3 loserToWinner = winnerPos - loserPos;
            loserToWinner.y = 0f;
            // Start low beside/behind the fallen loser looking across them toward the towering winner
            Vector3 sideDir = loserToWinner.sqrMagnitude > 0.01f
                ? Quaternion.Euler(0f, -125f, 0f) * loserToWinner.normalized
                : new Vector3(0.75f, 0f, -0.66f);
            _postKoStartYawDeg = Mathf.Atan2(sideDir.x, sideDir.z) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Wave 16 — Tight dramatic slow-orbit replay camera (dist 2.35-2.95m, FOV 34-40 deg)
        /// locked straight onto hitWorldPos so the decisive fist impact, WRB sparks, and shockwave
        /// read clearly with zero ring-cable obstruction.
        /// </summary>
        public void EnterDecisiveBlowReplayCamera(Vector3 hitWorldPos, Transform attacker, Transform victim)
        {
            _postKoFallHoldActive = false;
            _decisiveReplayCameraActive = true;
            _decisiveAttacker = attacker;
            _decisiveVictim = victim;
            _replayOverrideActive = true;
            _replayFocusPoint = hitWorldPos;
            _smoothedReplayFocus = hitWorldPos;
            _replayProgress01 = 0f;
            _smoothedReplayProgress01 = 0f;
            _replayGlideElapsedUnscaled = 0f;

            Vector3 fightAxis = (attacker != null && victim != null)
                ? (victim.position - attacker.position)
                : Vector3.forward;
            fightAxis.y = 0f;
            Vector3 perp = fightAxis.sqrMagnitude > 0.01f
                ? Vector3.Cross(Vector3.up, fightAxis.normalized).normalized
                : Vector3.right;
            if (perp.x < 0f) perp = -perp;
            _replayStartYawDeg = Mathf.Atan2(perp.x, perp.z) * Mathf.Rad2Deg - 28f;
        }

        public void ExitPostKoCamera()
        {
            _postKoFallHoldActive = false;
            _postKoFallenLoser = null;
            _postKoWinner = null;
        }

        public void TriggerCameraShake(float amplitude, float duration)
        {
            float amp = Mathf.Clamp(amplitude, 0.01f, 0.85f);
            float dur = Mathf.Clamp(duration, 0.05f, 1.2f);
            if (amp >= _shakeAmplitude * 0.7f || _shakeTimer <= 0f)
            {
                _shakeAmplitude = Mathf.Max(_shakeAmplitude, amp);
                _shakeDuration = Mathf.Max(_shakeDuration, dur);
                _shakeTimer = Mathf.Max(_shakeTimer, dur);
            }
        }

        /// <summary>
        /// Convenience impact shake + URP Chromatic Aberration / Vignette punch feedback.
        /// </summary>
        public void TriggerImpactShake(float intensity)
        {
            float clamped = Mathf.Clamp01(intensity);
            TriggerCameraShake(Mathf.Lerp(0.05f, 0.34f, clamped), Mathf.Lerp(0.12f, 0.36f, clamped));
            PulsePostProcessingImpact(clamped, isPlayerHit: false);
        }

        /// <summary>
        /// Wave 13 — Dramatic brief FOV punch + crisp directional camera recoil + CA/vignette flash
        /// for unguarded flash-knockdown chin bombs (Zeus vs Atom feel).
        /// </summary>
        public void TriggerFlashKnockdownCameraPunch(Vector3 hitPoint)
        {
            _flashFovPunch = Mathf.Max(_flashFovPunch, 7.5f);
            TriggerCameraShake(0.42f, 0.38f);
            PulsePostProcessingImpact(1.0f, isPlayerHit: false);
            _caSpike = Mathf.Max(_caSpike, 0.78f);

            if (TargetCamera != null)
            {
                Vector3 toHit = hitPoint - TargetCamera.transform.position;
                Vector3 recoilDir = toHit.sqrMagnitude > 0.01f ? -toHit.normalized : -TargetCamera.transform.forward;
                _directionalKickOffset += recoilDir * 0.24f + Vector3.up * 0.06f;
                _directionalKickRoll = Mathf.Clamp(_directionalKickRoll + (UnityEngine.Random.value < 0.5f ? -3.4f : 3.4f), -5.0f, 5.0f);
            }
        }

        /// <summary>
        /// Wave 14 (Layer D) — Crisp directional micro-aftershock camera ripple synced to heavy punch force:
        /// subtle radial FOV shock-pulse + 120ms damped chromatic aberration + directional recoil kick.
        /// Distinct from full Flash Knockdown punch so every heavy hit feels thunderous.
        /// </summary>
        public void TriggerPunchAftershockRipple(Vector3 hitPoint, float force01)
        {
            float t = Mathf.Clamp01(force01);
            if (t < 0.20f) return;

            _flashFovPunch = Mathf.Max(_flashFovPunch, Mathf.Lerp(1.8f, 4.2f, t));
            TriggerCameraShake(Mathf.Lerp(0.06f, 0.24f, t), Mathf.Lerp(0.09f, 0.18f, t));
            _caSpike = Mathf.Max(_caSpike, Mathf.Lerp(0.18f, 0.44f, t));
            _vignetteSpike = Mathf.Max(_vignetteSpike, Mathf.Lerp(0.04f, 0.14f, t));
            _bloomSpike = Mathf.Max(_bloomSpike, Mathf.Lerp(0.03f, 0.10f, t));

            if (TargetCamera != null)
            {
                Vector3 toHit = hitPoint - TargetCamera.transform.position;
                Vector3 kickDir = toHit.sqrMagnitude > 0.01f ? -toHit.normalized : -TargetCamera.transform.forward;
                _directionalKickOffset += kickDir * Mathf.Lerp(0.05f, 0.14f, t);
                float rollSign = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                _directionalKickRoll = Mathf.Clamp(_directionalKickRoll + rollSign * Mathf.Lerp(0.6f, 1.8f, t), -3.5f, 3.5f);
            }
        }

        public void PulsePostProcessingImpact(float intensity01, bool isPlayerHit)
        {
            float t = Mathf.Clamp01(intensity01);
            _caSpike = Mathf.Max(_caSpike, Mathf.Lerp(0.22f, 0.62f, t));
            _vignetteSpike = Mathf.Max(_vignetteSpike, Mathf.Lerp(0.08f, 0.22f, t));
            _bloomSpike = Mathf.Max(_bloomSpike, Mathf.Lerp(0.04f, 0.14f, t));
            if (isPlayerHit)
            {
                _hitTintRed = Mathf.Max(_hitTintRed, Mathf.Lerp(0.35f, 0.85f, t));
            }
        }

        /// <summary>
        /// Single-argument SendMessage-compatible hook: positive = neutral/opponent impact, negative = player hit red tint.
        /// </summary>
        public void ApplyPostProcessPulse(float signedIntensity)
        {
            PulsePostProcessingImpact(Mathf.Abs(signedIntensity), signedIntensity < 0f);
        }

        public void SetCockpitCrackLevel(float damage01)
        {
            CockpitCrackLevel01 = Mathf.Clamp01(damage01);
        }

        private void Update()
        {
            if (TargetCamera == null) EnsureCameraAndPostProcessing();
            if (EnableKeyboardHotkeys && !_replayOverrideActive)
            {
                PollHotkeys();
            }

            if (CurrentMode == CameraMode.GarageInspect && !_replayOverrideActive)
            {
                PollGarageOrbitInput(Time.unscaledDeltaTime);
            }

            UpdatePostProcessingDecay(Time.unscaledDeltaTime);
        }

        private void LateUpdate()
        {
            if (TargetCamera == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            // Decay cockpit recoil, broadcast zoom pulse, mass tremor, and directional punch camera kick
            _cockpitRecoilOffset = Vector3.Lerp(_cockpitRecoilOffset, Vector3.zero, 1f - Mathf.Exp(-12f * dt));
            _cockpitRecoilEuler = Vector3.Lerp(_cockpitRecoilEuler, Vector3.zero, 1f - Mathf.Exp(-11f * dt));
            _massTremorOffset = Vector3.Lerp(_massTremorOffset, Vector3.zero, 1f - Mathf.Exp(-22f * dt));
            _directionalKickOffset = Vector3.Lerp(_directionalKickOffset, Vector3.zero, 1f - Mathf.Exp(-16f * dt));
            _directionalKickRoll = Mathf.Lerp(_directionalKickRoll, 0f, 1f - Mathf.Exp(-15f * dt));
            _broadcastZoomPulse = Mathf.MoveTowards(_broadcastZoomPulse, 0f, dt * 1.4f);

            Vector3 desiredPos;
            Quaternion desiredRot;
            float desiredFov;
            float smoothRate;

            if (_replayOverrideActive)
            {
                ComputeReplayPose(dt, out desiredPos, out desiredRot, out desiredFov);
                smoothRate = 11.5f;
            }
            else if (_postKoFallHoldActive)
            {
                ComputePostKoFallHoldPose(dt, out desiredPos, out desiredRot, out desiredFov);
                smoothRate = 6.5f;
            }
            else
            {
                switch (CurrentMode)
                {
                    case CameraMode.CockpitFirstPerson:
                        ComputeCockpitPose(out desiredPos, out desiredRot, out desiredFov);
                        smoothRate = 24f;
                        break;
                    case CameraMode.ThirdPersonFighter:
                        ComputeThirdPersonPose(out desiredPos, out desiredRot, out desiredFov);
                        smoothRate = 8.5f;
                        break;
                    case CameraMode.OverheadTactical:
                        ComputeOverheadPose(out desiredPos, out desiredRot, out desiredFov);
                        smoothRate = 7.5f;
                        break;
                    case CameraMode.BroadcastTV:
                        ComputeBroadcastPose(out desiredPos, out desiredRot, out desiredFov);
                        smoothRate = 6.5f;
                        break;
                    case CameraMode.GarageInspect:
                    default:
                        ComputeGarageInspectPose(dt, out desiredPos, out desiredRot, out desiredFov);
                        smoothRate = 12f;
                        break;
                }
            }

            if (!_poseInitialized)
            {
                _smoothedPos = desiredPos;
                _smoothedRot = desiredRot;
                _smoothedFov = desiredFov;
                _poseInitialized = true;
            }
            else
            {
                float alpha = 1f - Mathf.Exp(-smoothRate * dt);
                _smoothedPos = Vector3.Lerp(_smoothedPos, desiredPos, alpha);
                _smoothedRot = Quaternion.Slerp(_smoothedRot, desiredRot, alpha);
                _smoothedFov = Mathf.Lerp(_smoothedFov, desiredFov, alpha);
            }

            Vector3 shakeOffset = EvaluateScreenShake(dt, out Vector3 shakeEuler);
            Vector3 totalOffset = shakeOffset + _massTremorOffset + _directionalKickOffset;
            Vector3 totalEuler = shakeEuler + new Vector3(0f, 0f, _directionalKickRoll);
            _flashFovPunch = Mathf.MoveTowards(_flashFovPunch, 0f, dt * 18.5f);
            TargetCamera.transform.SetPositionAndRotation(
                _smoothedPos + totalOffset,
                _smoothedRot * Quaternion.Euler(totalEuler));
            TargetCamera.fieldOfView = Mathf.Clamp(_smoothedFov - _flashFovPunch, 24f, 90f);
        }

        private void ComputeCockpitPose(out Vector3 pos, out Quaternion rot, out float fov)
        {
            fov = CockpitFov;
            Transform anchor = null;
            if (_playerRig != null)
            {
                anchor = _playerRig.CockpitCameraAnchor != null
                    ? _playerRig.CockpitCameraAnchor
                    : _playerRig.Head;
            }

            if (anchor == null)
            {
                pos = new Vector3(0f, 2.12f, -1.4f);
                rot = Quaternion.LookRotation(Vector3.forward, Vector3.up);
                return;
            }

            pos = anchor.position + anchor.forward * CockpitForwardOffset + anchor.TransformDirection(_cockpitRecoilOffset);
            Quaternion baseRot = anchor.rotation;

            // Gentle look-at bias toward opponent upper torso/head so the opponent stays readable inside visor
            if (_opponentRig != null)
            {
                Vector3 oppTarget = GetFighterFocusPoint(_opponentRig, 1.65f);
                Vector3 toOpp = oppTarget - pos;
                if (toOpp.sqrMagnitude > 0.09f)
                {
                    Quaternion lookOpp = Quaternion.LookRotation(toOpp.normalized, Vector3.up);
                    baseRot = Quaternion.Slerp(baseRot, lookOpp, 0.58f);
                }
            }

            // Subtle breathing visor bob
            float bob = Mathf.Sin(Time.time * 3.2f) * 0.012f;
            pos.y += bob;
            rot = baseRot * Quaternion.Euler(_cockpitRecoilEuler);
        }

        private void ComputeThirdPersonPose(out Vector3 pos, out Quaternion rot, out float fov)
        {
            Vector3 pPos = GetFighterRootPosition(_playerRig, new Vector3(0f, 0f, -1.6f));
            Vector3 oPos = GetFighterRootPosition(_opponentRig, new Vector3(0f, 0f, 1.6f));

            Vector3 axis = oPos - pPos;
            axis.y = 0f;
            float dist = axis.magnitude;
            Vector3 fwd = dist > 0.05f ? axis / dist : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            Vector3 midpoint = Vector3.Lerp(pPos, oPos, 0.48f);
            float t = Mathf.InverseLerp(1.3f, 6.0f, dist);
            float camDist = Mathf.Lerp(ThirdPersonMinDist, ThirdPersonMaxDist, t);
            float lateral = Mathf.Lerp(ThirdPersonLateralLead, ThirdPersonLateralLead * 1.45f, t);

            // Over-the-right-shoulder cinematic boxing angle framing both 2.32-2.56m fighters with heroic weight
            pos = midpoint - fwd * (camDist * 0.72f) + right * lateral + Vector3.up * (ThirdPersonHeight + t * 0.36f);

            // Keep inside outer stadium walls & clear of corner stanchions
            pos.x = Mathf.Clamp(pos.x, -6.9f, 6.9f);
            pos.z = Mathf.Clamp(pos.z, -6.9f, 6.9f);
            pos.y = Mathf.Clamp(pos.y, 1.25f, 3.85f);

            Vector3 lookTarget = midpoint + Vector3.up * 1.42f;
            rot = Quaternion.LookRotation((lookTarget - pos).normalized, Vector3.up);
            fov = Mathf.Lerp(ThirdPersonFov, ThirdPersonFov + 7f, t);
        }

        private void ComputeOverheadPose(out Vector3 pos, out Quaternion rot, out float fov)
        {
            Vector3 pPos = GetFighterRootPosition(_playerRig, new Vector3(0f, 0f, -1.5f));
            Vector3 oPos = GetFighterRootPosition(_opponentRig, new Vector3(0f, 0f, 1.5f));
            Vector3 midpoint = (pPos + oPos) * 0.5f;

            pos = new Vector3(
                Mathf.Clamp(midpoint.x * 0.45f, -1.8f, 1.8f),
                OverheadHeight,
                Mathf.Clamp(midpoint.z * 0.45f, -1.8f, 1.8f) + OverheadBackOffset);

            Vector3 lookTarget = new Vector3(midpoint.x * 0.6f, 0.65f, midpoint.z * 0.6f);
            rot = Quaternion.LookRotation((lookTarget - pos).normalized, Vector3.up);
            fov = OverheadFov;
        }

        private void ComputeBroadcastPose(out Vector3 pos, out Quaternion rot, out float fov)
        {
            Vector3 pPos = GetFighterRootPosition(_playerRig, new Vector3(0f, 0f, -1.6f));
            Vector3 oPos = GetFighterRootPosition(_opponentRig, new Vector3(0f, 0f, 1.6f));
            Vector3 midpoint = (pPos + oPos) * 0.5f;

            Vector3 line = oPos - pPos;
            line.y = 0f;
            float separation = line.magnitude;
            Vector3 fwd = separation > 0.05f ? line / separation : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, fwd).normalized;

            // Keep broadcast side consistently oriented toward +X ringside corridor when axis is near Z
            if (side.x < -0.25f) side = -side;

            float distFactor = Mathf.InverseLerp(1.4f, 6.2f, separation);
            float camSideDist = Mathf.Lerp(BroadcastSideDistance - 0.35f, BroadcastSideDistance + 0.95f, distFactor);

            // Low-crane ringside vantage cleanly clears Y=1.75m top cable while giving 2.56m boxers monumental scale
            pos = new Vector3(
                midpoint.x * 0.38f + side.x * camSideDist,
                BroadcastHeight + distFactor * 0.28f,
                midpoint.z * 0.45f + side.z * camSideDist);

            Vector3 lookTarget = midpoint + Vector3.up * 1.34f;
            rot = Quaternion.LookRotation((lookTarget - pos).normalized, Vector3.up);
            float baseFov = Mathf.Lerp(BroadcastBaseFov - 2f, BroadcastBaseFov + 5f, distFactor);
            fov = Mathf.Lerp(baseFov, BroadcastZoomFov, _broadcastZoomPulse);
        }

        private void ComputeGarageInspectPose(float dt, out Vector3 pos, out Quaternion rot, out float fov)
        {
            if (_manualOrbitPauseTimer > 0f)
            {
                _manualOrbitPauseTimer -= dt;
            }
            else if (TurntableAutoOrbit && !_voiceShowcaseInspectActive)
            {
                _targetInspectYawOffset += TurntableSpeedDegPerSec * dt;
            }

            float damp = 1f - Mathf.Exp(-10f * dt);
            _inspectYawOffset = Mathf.Lerp(_inspectYawOffset, _targetInspectYawOffset, damp);
            _inspectPitch = Mathf.Lerp(_inspectPitch, _targetInspectPitch, damp);
            _inspectDistance = Mathf.Lerp(_inspectDistance, _targetInspectDistance, damp);
            _inspectLocalFocusOffset = Vector3.Lerp(_inspectLocalFocusOffset, _targetInspectLocalFocusOffset, damp);

            bool dualReady = _dualCompareInspectActive
                && _playerRig != null && _opponentRig != null
                && _playerRig.gameObject.activeInHierarchy && _opponentRig.gameObject.activeInHierarchy;

            Vector3 focusWorld;
            Vector3 frontDir;
            float effectiveDist = _inspectDistance;

            if (dualReady)
            {
                Vector3 pPos = _playerRig.transform.position;
                Vector3 oPos = _opponentRig.transform.position;
                Vector3 midpoint = (pPos + oPos) * 0.5f;
                float sep = Vector3.Distance(pPos, oPos);

                Vector3 avgFwd = _playerRig.transform.forward + _opponentRig.transform.forward;
                avgFwd.y = 0f;
                if (avgFwd.sqrMagnitude > 0.12f)
                {
                    frontDir = avgFwd.normalized;
                }
                else
                {
                    // Fallback when facing each other: frame perpendicular side-by-side
                    Vector3 span = oPos - pPos;
                    span.y = 0f;
                    frontDir = span.sqrMagnitude > 0.01f
                        ? Vector3.Cross(Vector3.up, span.normalized).normalized
                        : Vector3.forward;
                    if (frontDir.z < 0f && Mathf.Abs(frontDir.z) > 0.25f) frontDir = -frontDir;
                }

                effectiveDist = Mathf.Clamp(Mathf.Max(_inspectDistance, sep * 1.42f + 2.55f), MinInspectDistance, MaxInspectDistance);

                // Subtle stage framing shift so the pair centers cleanly in the unobstructed right 80% beside the Hangar dock
                Vector3 camRight = Vector3.Cross(Vector3.up, -frontDir).normalized;
                focusWorld = midpoint + Vector3.up * _inspectLocalFocusOffset.y - camRight * 0.34f;
            }
            else
            {
                var rig = _inspectTargetRig != null ? _inspectTargetRig : _playerRig;
                Vector3 basePos = rig != null ? rig.transform.position : Vector3.zero;
                frontDir = rig != null ? rig.transform.forward : Vector3.forward;
                frontDir.y = 0f;
                if (frontDir.sqrMagnitude < 0.001f) frontDir = Vector3.forward;
                frontDir.Normalize();

                focusWorld = _inspectFocusJoint != null
                    ? _inspectFocusJoint.position
                    : (rig != null ? rig.transform.TransformPoint(_inspectLocalFocusOffset) : basePos + _inspectLocalFocusOffset);

                if (_voiceShowcaseInspectActive)
                {
                    // Shift aim point slightly right so the full-body robot frames cleanly center-left,
                    // 100% clear of the right-side Voice Command Studio drawer (head to kicking feet visible!)
                    Vector3 camRight = Vector3.Cross(Vector3.up, -frontDir).normalized;
                    focusWorld += camRight * 0.44f;
                }
            }

            // Base yaw looks directly at the robots' FRONT (+frontDir). Negate pitch so positive pitch elevates camera.
            float frontYaw = Mathf.Atan2(frontDir.x, frontDir.z) * Mathf.Rad2Deg;
            Quaternion orbitRot = Quaternion.Euler(-_inspectPitch, frontYaw + _inspectYawOffset, 0f);
            Vector3 offset = orbitRot * (Vector3.forward * effectiveDist);

            pos = focusWorld + offset;
            // Wave 16 Hangar Rear-View Cable Fix: keep single-robot 360° orbit cleanly inside the ±4.08m steel ring cable envelope
            // so rear/side inspections never have a steel ring cable crossing the camera lens!
            if (!dualReady)
            {
                pos = ClampInsideRingCableEnvelope(focusWorld, pos, 3.82f);
            }
            pos.y = Mathf.Max(0.38f, pos.y);
            rot = Quaternion.LookRotation((focusWorld - pos).normalized, Vector3.up);
            fov = GarageInspectFov;
        }

        private static Vector3 ClampInsideRingCableEnvelope(Vector3 focusWorld, Vector3 desiredPos, float maxHalfExtent)
        {
            if (Mathf.Abs(desiredPos.x) <= maxHalfExtent && Mathf.Abs(desiredPos.z) <= maxHalfExtent)
                return desiredPos;

            Vector3 delta = desiredPos - focusWorld;
            float scale = 1f;
            if (Mathf.Abs(delta.x) > 0.001f)
            {
                float limitX = delta.x > 0f ? (maxHalfExtent - focusWorld.x) : (-maxHalfExtent - focusWorld.x);
                if (limitX / delta.x > 0f) scale = Mathf.Min(scale, limitX / delta.x);
            }
            if (Mathf.Abs(delta.z) > 0.001f)
            {
                float limitZ = delta.z > 0f ? (maxHalfExtent - focusWorld.z) : (-maxHalfExtent - focusWorld.z);
                if (limitZ / delta.z > 0f) scale = Mathf.Min(scale, limitZ / delta.z);
            }
            scale = Mathf.Clamp(scale, 0.35f, 1f);
            return focusWorld + delta * scale;
        }

        private void ComputePostKoFallHoldPose(float dt, out Vector3 pos, out Quaternion rot, out float fov)
        {
            _postKoHoldElapsed += dt;
            Vector3 loserPos = _postKoFallenLoser != null ? _postKoFallenLoser.position : Vector3.zero;
            Vector3 winnerPos = _postKoWinner != null ? _postKoWinner.position : loserPos + Vector3.forward * 2.2f;

            // Anchor focus on the defeated fighter on the steel canvas with slight pull toward the towering winner
            Vector3 target = Vector3.Lerp(loserPos + Vector3.up * 0.52f, winnerPos + Vector3.up * 1.15f, 0.24f);
            float sweepYaw = _postKoStartYawDeg + _postKoHoldElapsed * 14f;
            float pitch = Mathf.Lerp(9f, 15f, Mathf.Clamp01(_postKoHoldElapsed / 3.0f));
            float dist = Mathf.Lerp(3.05f, 3.65f, Mathf.Clamp01(_postKoHoldElapsed / 3.0f));

            Quaternion orbit = Quaternion.Euler(-pitch, sweepYaw, 0f);
            pos = target + orbit * (Vector3.forward * dist);
            pos = ClampInsideRingCableEnvelope(target, pos, 3.84f);
            pos.y = Mathf.Max(0.72f, pos.y);
            rot = Quaternion.LookRotation((target - pos).normalized, Vector3.up);
            fov = Mathf.Lerp(38f, 42f, Mathf.Clamp01(_postKoHoldElapsed / 3.0f));
        }

        private void ComputeReplayPose(float unscaledDt, out Vector3 pos, out Quaternion rot, out float fov)
        {
            // Wave 19: strictly Time.unscaledDeltaTime critically-damped glide for silky zero-stutter 0.16x slow-mo orbits
            _replayGlideElapsedUnscaled += unscaledDt;
            float trackAlpha = 1f - Mathf.Exp(-10.5f * unscaledDt);
            _smoothedReplayProgress01 = Mathf.Lerp(_smoothedReplayProgress01, _replayProgress01, trackAlpha);
            _smoothedReplayFocus = Vector3.Lerp(_smoothedReplayFocus, _replayFocusPoint, 1f - Mathf.Exp(-8.5f * unscaledDt));

            if (_decisiveReplayCameraActive)
            {
                // Tight dramatic slow-orbit (dist 2.35-2.95m, FOV 34-40 deg) with gentle continuous unscaled crane sweep
                float smoothT = Mathf.SmoothStep(0f, 1f, _smoothedReplayProgress01);
                float sweepYaw = _replayStartYawDeg + Mathf.Lerp(-24f, 64f, smoothT) + _replayGlideElapsedUnscaled * 4.5f;
                float pitch = Mathf.Lerp(4f, 11f, smoothT);
                float dist = Mathf.Lerp(2.35f, 2.95f, smoothT);

                Quaternion arc = Quaternion.Euler(-pitch, sweepYaw, 0f);
                Vector3 target = _smoothedReplayFocus;
                target.y = Mathf.Clamp(target.y, 0.85f, 2.25f);

                pos = target + arc * (Vector3.forward * dist);
                pos = ClampInsideRingCableEnvelope(target, pos, 3.84f);
                pos.y = Mathf.Max(0.78f, pos.y);
                float dutchRoll = Mathf.Sin(_smoothedReplayProgress01 * Mathf.PI) * 3.8f;
                rot = Quaternion.LookRotation((target - pos).normalized, Vector3.up) * Quaternion.Euler(0f, 0f, dutchRoll);
                fov = Mathf.Lerp(34f, 40f, smoothT);
                return;
            }

            // Dramatic low-angle sweeping slow-mo hero arc around the knockdown impact for 2.32-2.56m boxers
            float kdSmoothT = Mathf.SmoothStep(0f, 1f, _smoothedReplayProgress01);
            float kdSweepYaw = _replayStartYawDeg + Mathf.Lerp(-32f, 76f, kdSmoothT) + _replayGlideElapsedUnscaled * 4.0f;
            float kdPitch = Mathf.Lerp(2f, 12f, kdSmoothT);
            float kdDist = Mathf.Lerp(2.75f, 3.45f, kdSmoothT);

            Quaternion kdArc = Quaternion.Euler(-kdPitch, kdSweepYaw, 0f);
            Vector3 kdTarget = _smoothedReplayFocus;
            kdTarget.y = Mathf.Clamp(kdTarget.y, 0.80f, 2.25f);

            pos = kdTarget + kdArc * (Vector3.forward * kdDist);
            pos = ClampInsideRingCableEnvelope(kdTarget, pos, 3.84f);
            pos.y = Mathf.Max(0.75f, pos.y);
            float kdDutch = Mathf.Sin(_smoothedReplayProgress01 * Mathf.PI) * 4.5f;
            rot = Quaternion.LookRotation((kdTarget - pos).normalized, Vector3.up) * Quaternion.Euler(0f, 0f, kdDutch);
            fov = Mathf.Lerp(36f, 42f, kdSmoothT);
        }

        private void PollHotkeys()
        {
            if (IsTypingInUiInputField()) return;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) SetCameraMode(CameraMode.CockpitFirstPerson);
                else if (kb.digit2Key.wasPressedThisFrame) SetCameraMode(CameraMode.ThirdPersonFighter);
                else if (kb.digit3Key.wasPressedThisFrame) SetCameraMode(CameraMode.OverheadTactical);
                else if (kb.digit4Key.wasPressedThisFrame) SetCameraMode(CameraMode.BroadcastTV);
                else if (kb.digit5Key.wasPressedThisFrame) SetCameraMode(CameraMode.GarageInspect);
                else if (kb.cKey.wasPressedThisFrame) CycleCameraMode();
                return;
            }
#endif
            if (Input.GetKeyDown(KeyCode.Alpha1)) SetCameraMode(CameraMode.CockpitFirstPerson);
            else if (Input.GetKeyDown(KeyCode.Alpha2)) SetCameraMode(CameraMode.ThirdPersonFighter);
            else if (Input.GetKeyDown(KeyCode.Alpha3)) SetCameraMode(CameraMode.OverheadTactical);
            else if (Input.GetKeyDown(KeyCode.Alpha4)) SetCameraMode(CameraMode.BroadcastTV);
            else if (Input.GetKeyDown(KeyCode.Alpha5)) SetCameraMode(CameraMode.GarageInspect);
            else if (Input.GetKeyDown(KeyCode.C)) CycleCameraMode();
        }

        private void PollGarageOrbitInput(float dt)
        {
            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (pointerOverUi) return;

#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            if (mouse != null)
            {
                bool dragging = mouse.rightButton.isPressed || mouse.leftButton.isPressed;
                if (dragging)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    if (delta.sqrMagnitude > 0.001f)
                    {
                        _targetInspectYawOffset += delta.x * OrbitSensitivity;
                        _targetInspectPitch = Mathf.Clamp(_targetInspectPitch - delta.y * OrbitSensitivity * 0.75f, -12f, 58f);
                        _manualOrbitPauseTimer = 4.0f;
                    }
                }

                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    // New Input System scroll is typically +/-120 per wheel notch
                    float wheelNotch = Mathf.Clamp(scrollY / 120f, -3f, 3f);
                    _targetInspectDistance = Mathf.Clamp(_targetInspectDistance - wheelNotch * ZoomSensitivity, MinInspectDistance, MaxInspectDistance);
                    _manualOrbitPauseTimer = 2.5f;
                }
                return;
            }
#endif
            if (Input.GetMouseButton(0) || Input.GetMouseButton(1))
            {
                float dx = Input.GetAxis("Mouse X") * 12f;
                float dy = Input.GetAxis("Mouse Y") * 12f;
                _targetInspectYawOffset += dx * OrbitSensitivity;
                _targetInspectPitch = Mathf.Clamp(_targetInspectPitch - dy * OrbitSensitivity * 0.75f, -12f, 58f);
                _manualOrbitPauseTimer = 4.0f;
            }
            float legacyScroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(legacyScroll) > 0.001f)
            {
                _targetInspectDistance = Mathf.Clamp(_targetInspectDistance - legacyScroll * ZoomSensitivity * 3f, MinInspectDistance, MaxInspectDistance);
                _manualOrbitPauseTimer = 2.5f;
            }
        }

        private Vector3 EvaluateScreenShake(float dt, out Vector3 eulerOffset)
        {
            eulerOffset = Vector3.zero;
            if (_shakeTimer <= 0f || _shakeDuration <= 0.001f)
            {
                _shakeAmplitude = 0f;
                return Vector3.zero;
            }

            _shakeTimer = Mathf.Max(0f, _shakeTimer - dt);
            float norm = _shakeTimer / _shakeDuration;
            float falloff = norm * norm;
            float t = Time.unscaledTime * 36f + _shakeSeed;

            float nx = (Mathf.PerlinNoise(t, 0.37f) - 0.5f) * 2f;
            float ny = (Mathf.PerlinNoise(0.71f, t) - 0.5f) * 2f;
            float nz = (Mathf.PerlinNoise(t * 0.8f, t * 0.5f) - 0.5f) * 2f;

            float amp = _shakeAmplitude * falloff;
            eulerOffset = new Vector3(ny * amp * 12f, nx * amp * 10f, nz * amp * 16f);
            return new Vector3(nx * amp, ny * amp, nz * amp * 0.45f);
        }

        private void EnsureCameraAndPostProcessing()
        {
            if (TargetCamera == null) TargetCamera = Camera.main;
            if (TargetCamera == null)
            {
                var cams = UnityEngine.Object.FindObjectsByType<Camera>();
                if (cams.Length > 0) TargetCamera = cams[0];
            }

            if (TargetCamera != null)
            {
                TargetCamera.allowHDR = true;
                TargetCamera.nearClipPlane = CurrentMode == CameraMode.CockpitFirstPerson ? CockpitNearClip : DefaultNearClip;
                TargetCamera.farClipPlane = 120f;
                TargetCamera.backgroundColor = new Color(0.03f, 0.04f, 0.06f, 1f);
                TargetCamera.clearFlags = CameraClearFlags.SolidColor;

                var camData = TargetCamera.GetComponent<UniversalAdditionalCameraData>();
                if (camData == null) camData = TargetCamera.gameObject.AddComponent<UniversalAdditionalCameraData>();
                camData.renderPostProcessing = true;
                camData.volumeLayerMask = ~0;
                camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                camData.antialiasingQuality = AntialiasingQuality.High;
            }

            // Locate or create the Global URP Volume and ensure all overrides exist with overrideState = true
            var volumes = UnityEngine.Object.FindObjectsByType<Volume>();
            for (int i = 0; i < volumes.Length; i++)
            {
                if (volumes[i] != null && volumes[i].isGlobal)
                {
                    _globalVolume = volumes[i];
                    break;
                }
            }

            if (_globalVolume == null)
            {
                var volGo = new GameObject("SteelbondGlobalVolume");
                _globalVolume = volGo.AddComponent<Volume>();
                _globalVolume.isGlobal = true;
                _globalVolume.priority = 10f;
            }

            _globalVolume.enabled = true;
            _globalVolume.isGlobal = true;

            // Use runtime instantiated profile (never modifies disk asset directly)
            VolumeProfile profile = _globalVolume.profile;
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                _globalVolume.profile = profile;
            }

            // Remove any broken null entries if scene asset had missing subassets
            profile.components.RemoveAll(c => c == null);

            if (!profile.TryGet<Tonemapping>(out var tonemapping))
            {
                tonemapping = profile.Add<Tonemapping>(true);
            }
            tonemapping.mode.overrideState = true;
            tonemapping.mode.value = TonemappingMode.ACES;

            if (!profile.TryGet<ColorAdjustments>(out var colorAdj))
            {
                colorAdj = profile.Add<ColorAdjustments>(true);
            }
            colorAdj.postExposure.overrideState = true;
            colorAdj.postExposure.value = 0.1f;
            colorAdj.contrast.overrideState = true;
            colorAdj.contrast.value = 18f;
            colorAdj.saturation.overrideState = true;
            colorAdj.saturation.value = -5f;
            colorAdj.colorFilter.overrideState = true;
            colorAdj.colorFilter.value = new Color(0.96f, 0.98f, 1.0f, 1f);

            if (!profile.TryGet<Bloom>(out _bloom))
            {
                _bloom = profile.Add<Bloom>(true);
            }
            // Wave 9 Photorealistic Dark Fantasy Bloom: controlled crisp highlights (0.25 / 1.2)
            _bloom.threshold.overrideState = true;
            _bloom.threshold.value = 1.2f;
            _bloom.intensity.overrideState = true;
            _bloom.intensity.value = 0.25f;
            _bloom.scatter.overrideState = true;
            _bloom.scatter.value = 0.56f;
            _bloom.clamp.overrideState = true;
            _bloom.clamp.value = 2.5f;
            _bloom.highQualityFiltering.overrideState = true;
            _bloom.highQualityFiltering.value = true;
            _baseBloomIntensity = 0.25f;

            if (!profile.TryGet<DepthOfField>(out var dof))
            {
                dof = profile.Add<DepthOfField>(true);
            }
            dof.mode.overrideState = true;
            dof.mode.value = DepthOfFieldMode.Bokeh;
            dof.focusDistance.overrideState = true;
            dof.focusDistance.value = 4.2f;
            dof.focalLength.overrideState = true;
            dof.focalLength.value = 38f;
            dof.aperture.overrideState = true;
            dof.aperture.value = 6.5f;

            if (!profile.TryGet<Vignette>(out _vignette))
            {
                _vignette = profile.Add<Vignette>(true);
            }
            _vignette.intensity.overrideState = true;
            _vignette.intensity.value = 0.22f;
            _vignette.smoothness.overrideState = true;
            _vignette.smoothness.value = 0.38f;
            _vignette.color.overrideState = true;
            _vignette.color.value = Color.black;
            _baseVignetteIntensity = 0.22f;

            if (!profile.TryGet<ChromaticAberration>(out _chromaticAberration))
            {
                _chromaticAberration = profile.Add<ChromaticAberration>(true);
            }
            _chromaticAberration.intensity.overrideState = true;
            _chromaticAberration.intensity.value = 0f;
        }

        private void UpdatePostProcessingDecay(float dt)
        {
            _caSpike = Mathf.MoveTowards(_caSpike, 0f, dt * 1.95f);
            _vignetteSpike = Mathf.MoveTowards(_vignetteSpike, 0f, dt * 0.90f);
            _bloomSpike = Mathf.MoveTowards(_bloomSpike, 0f, dt * 1.40f);
            _hitTintRed = Mathf.MoveTowards(_hitTintRed, 0f, dt * 2.20f);

            float replayCa = _replayOverrideActive ? 0.20f : 0f;
            float replayVig = _replayOverrideActive ? 0.14f : 0f;

            if (_chromaticAberration != null)
            {
                _chromaticAberration.intensity.overrideState = true;
                _chromaticAberration.intensity.value = Mathf.Clamp01(Mathf.Max(_caSpike, replayCa));
            }

            if (_vignette != null)
            {
                _vignette.intensity.overrideState = true;
                _vignette.intensity.value = Mathf.Clamp(_baseVignetteIntensity + _vignetteSpike + replayVig, 0f, 0.72f);
                _vignette.color.overrideState = true;
                _vignette.color.value = Color.Lerp(Color.black, new Color(0.45f, 0.04f, 0.03f, 1f), _hitTintRed);
            }

            if (_bloom != null)
            {
                _bloom.intensity.overrideState = true;
                _bloom.intensity.value = _baseBloomIntensity + _bloomSpike;
            }
        }

        private void HandleHitLanded(AttackHitInfo hit)
        {
            float energy = Mathf.Clamp01(hit.FinalDamage / 24f);
            if (hit.WasCritical || hit.Attack == AttackType.OverdriveHaymaker || hit.CausedKnockdown)
                energy = Mathf.Max(energy, 0.92f);
            else if (hit.WasBlocked)
                energy *= 0.45f;

            bool isPlayerDefending = hit.DefenderIndex == 0;
            bool isPlayerAttacking = hit.AttackerIndex == 0;

            // Screen shake + directional punch camera kick + post-processing punch spike
            if (energy > 0.12f)
            {
                TriggerCameraShake(Mathf.Lerp(0.035f, 0.28f, energy), Mathf.Lerp(0.09f, 0.30f, energy));
                if (!hit.WasBlocked && (energy >= 0.42f || hit.WasCounterBreaker || hit.CausedGuardCrush))
                {
                    Vector3 kickDir = hit.ImpactImpulse.sqrMagnitude > 0.001f
                        ? hit.ImpactImpulse.normalized
                        : (hit.HitNormal.sqrMagnitude > 0.001f ? -hit.HitNormal.normalized : Vector3.forward);
                    float kickMag = Mathf.Lerp(0.055f, 0.125f, energy);
                    _directionalKickOffset += kickDir * kickMag;
                    if (TargetCamera != null)
                    {
                        float lateral = Vector3.Dot(kickDir, TargetCamera.transform.right);
                        _directionalKickRoll = Mathf.Clamp(_directionalKickRoll - lateral * 2.4f * energy, -3.5f, 3.5f);
                    }
                }
                if (energy > 0.32f || hit.TargetPart == BodyPartId.Head || hit.CausedArmorDetach || hit.WasCounterBreaker)
                {
                    PulsePostProcessingImpact(energy, isPlayerDefending && !hit.WasBlocked);
                }
            }

            // Broadcast TV subtle zoom-in during active exchanges
            _broadcastZoomPulse = Mathf.Clamp01(_broadcastZoomPulse + 0.42f * energy);

            // Cockpit punch bob & recoil jolt
            if (CurrentMode == CameraMode.CockpitFirstPerson)
            {
                if (isPlayerDefending)
                {
                    float jolt = hit.WasBlocked ? 0.35f : 1.0f;
                    _cockpitRecoilOffset += new Vector3(UnityEngine.Random.Range(-0.04f, 0.04f), -0.025f, -0.09f) * (energy * jolt);
                    _cockpitRecoilEuler += new Vector3(-7.5f * energy * jolt, UnityEngine.Random.Range(-6f, 6f) * energy * jolt, UnityEngine.Random.Range(-5f, 5f) * energy * jolt);
                }
                else if (isPlayerAttacking)
                {
                    _cockpitRecoilOffset += new Vector3(0f, -0.015f, 0.055f) * energy;
                    _cockpitRecoilEuler += new Vector3(2.2f * energy, 0f, 0f);
                }
            }
        }

        private void HandleArmorDetached(int fighterIndex, BodyPartId part, Transform plate, Vector3 impulse)
        {
            TriggerCameraShake(0.24f, 0.28f);
            PulsePostProcessingImpact(0.75f, fighterIndex == 0);
        }

        private void HandleKnockdownStarted(int fighterIndex, BodyPartId causePart, KnockdownRecoveryStyle style)
        {
            TriggerCameraShake(0.36f, 0.45f);
            PulsePostProcessingImpact(1.0f, fighterIndex == 0);
        }

        private void HandleFootstepPlanted(int fighterIndex, Vector3 footWorldPos, float heaviness01)
        {
            if (CurrentMode == CameraMode.GarageInspect || _replayOverrideActive) return;
            float h = Mathf.Clamp01(heaviness01);
            if (h < 0.25f) return;

            // Subtle 0.015f low-frequency vertical mass tremor so 1.5-ton footsteps feel genuinely weighty
            float tremor = 0.015f * h;
            _massTremorOffset.y = Mathf.Clamp(_massTremorOffset.y - tremor, -0.025f, 0.025f);
            TriggerCameraShake(tremor * 0.65f, 0.09f);
        }

        private void HandleCounterBreakerLanded(int attackerIndex, int defenderIndex, Vector3 hitPoint)
        {
            TriggerCameraShake(0.26f, 0.30f);
            PulsePostProcessingImpact(0.88f, defenderIndex == 0);
            _broadcastZoomPulse = Mathf.Clamp01(_broadcastZoomPulse + 0.65f);
        }

        private void HandleGuardCrushed(int brokenFighterIndex, Vector3 hitPoint)
        {
            TriggerCameraShake(0.28f, 0.34f);
            PulsePostProcessingImpact(0.92f, brokenFighterIndex == 0);
            _broadcastZoomPulse = Mathf.Clamp01(_broadcastZoomPulse + 0.55f);
        }

        private void HandleLimbDamageUpdated(int fighterIndex, PartDurabilityState state)
        {
            if (fighterIndex == 0 && state.Part == BodyPartId.Head)
            {
                SetCockpitCrackLevel(state.Damage01);
            }
        }

        private void HandleVitalsUpdated(RobotVitalsSnapshot snapshot)
        {
            if (snapshot != null && snapshot.FighterIndex == 0)
            {
                SetCockpitCrackLevel(snapshot.Head.Damage01);
            }
        }

        private void HandleGamePhaseChanged(GameMatchPhase previousPhase, GameMatchPhase newPhase)
        {
            if (newPhase == GameMatchPhase.HangarInspect)
            {
                SetReplayCameraOverride(false, Vector3.zero, 0f);
                FocusInspectPreset("Full");
                SetCameraMode(CameraMode.GarageInspect, instant: false);
            }
            else if ((newPhase == GameMatchPhase.RoundIntro || newPhase == GameMatchPhase.Fighting)
                     && CurrentMode == CameraMode.GarageInspect)
            {
                SetCameraMode(_lastCombatMode, instant: false);
            }
        }

        private static Vector3 GetFighterRootPosition(RobotRigRefs rig, Vector3 fallback)
        {
            if (rig == null) return fallback;
            return rig.Root != null ? rig.Root.position : rig.transform.position;
        }

        private static Vector3 GetFighterFocusPoint(RobotRigRefs rig, float fallbackHeight)
        {
            if (rig == null) return new Vector3(0f, fallbackHeight, 0f);
            if (rig.ChestCore != null) return rig.ChestCore.position;
            if (rig.Head != null) return rig.Head.position;
            return rig.transform.position + Vector3.up * fallbackHeight;
        }

        private static bool IsTypingInUiInputField()
        {
            var es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null) return false;
            return es.currentSelectedGameObject.GetComponent<InputField>() != null;
        }
    }
}

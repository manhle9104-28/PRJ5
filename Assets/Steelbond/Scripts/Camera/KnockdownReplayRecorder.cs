using System;
using System.Collections;
using Steelbond.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Steelbond.Cameras
{
    /// <summary>
    /// 60Hz circular ring-buffer (3.5s / 210 frames) Knockdown Slow-Mo Replay system.
    /// Captures both fighters' root transforms and all 29 RobotRigRefs joints with zero per-frame GC allocations.
    /// Plays back at 0.28x slow-motion with smooth frame interpolation, drives SteelbondCameraDirector's
    /// replay arc camera, supports Key R / SkipReplay(), and cleanly restores post-knockdown poses on finish.
    /// </summary>
    [DisallowMultipleComponent]
    public class KnockdownReplayRecorder : MonoBehaviour, IReplaySystem
    {
        public const float SampleRateHz = 60f;
        public const float BufferDurationSeconds = 3.5f;
        public const int MaxFrames = 210; // 60Hz * 3.5s
        public const int JointSlotCount = 28; // All 28 joint transforms in RobotRigRefs (+ Root world transform = 29)

        [Header("Replay Configuration")]
        public float DefaultReplayDurationSeconds = 3.5f;
        public float DefaultSlowMoScale = 0.28f;
        [Tooltip("If true, automatically triggers replay shortly after CombatEvents.OnKnockdownStarted unless already started by MatchDirector.")]
        public bool AutoTriggerOnKnockdownEvent = true;
        public float AutoTriggerPostFallDelay = 0.32f;
        public bool AllowSkipKeyR = true;

        public bool IsRecording { get; private set; }
        public bool IsPlayingReplay { get; private set; }
        public float ReplayProgress01 { get; private set; }
        public float CurrentSlowMoScale { get; private set; } = 0.28f;

        private struct FighterPoseFrame
        {
            public bool Valid;
            public Vector3 RootWorldPos;
            public Quaternion RootWorldRot;
            public Vector3[] JointLocalPos;
            public Quaternion[] JointLocalRot;

            public static FighterPoseFrame Allocate()
            {
                return new FighterPoseFrame
                {
                    Valid = false,
                    RootWorldPos = Vector3.zero,
                    RootWorldRot = Quaternion.identity,
                    JointLocalPos = new Vector3[JointSlotCount],
                    JointLocalRot = new Quaternion[JointSlotCount]
                };
            }
        }

        private struct ReplayFrame
        {
            public float Timestamp;
            public FighterPoseFrame Player;
            public FighterPoseFrame Opponent;

            public static ReplayFrame Allocate()
            {
                return new ReplayFrame
                {
                    Timestamp = 0f,
                    Player = FighterPoseFrame.Allocate(),
                    Opponent = FighterPoseFrame.Allocate()
                };
            }
        }

        private ReplayFrame[] _ringBuffer;
        private ReplayFrame _postKnockdownSnapshot;
        private int _writeHead;
        private int _recordedCount;
        private float _sampleAccumulator;

        private RobotRigRefs _playerRig;
        private RobotRigRefs _opponentRig;
        private readonly Transform[] _playerJoints = new Transform[JointSlotCount];
        private readonly Transform[] _opponentJoints = new Transform[JointSlotCount];

        private IFighterBrain _playerBrain;
        private IFighterBrain _opponentBrain;
        private bool _savedPlayerBrainEnabled;
        private bool _savedOpponentBrainEnabled;

        // Active playback state
        private int _playbackStartIdx;
        private int _playbackFrameCount;
        private float _playbackElapsedReal;
        private float _playbackDurationReal;
        private Vector3 _playbackFocusPoint;
        private int _knockedFighterIndex = -1;
        private Action _onReplayComplete;
        private AttackHitInfo _lastKnownHit;
        private Coroutine _pendingAutoTriggerCoroutine;

        private SteelbondCameraDirector _cachedCameraDirector;

        private void Awake()
        {
            AllocateRingBuffer();
            ServiceHub.Register<IReplaySystem>(this);
        }

        private void OnEnable()
        {
            ServiceHub.Register<IReplaySystem>(this);
            CombatEvents.OnHitLanded += HandleHitLanded;
            CombatEvents.OnKnockdownStarted += HandleKnockdownStarted;
            CombatEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
        }

        private void OnDisable()
        {
            CombatEvents.OnHitLanded -= HandleHitLanded;
            CombatEvents.OnKnockdownStarted -= HandleKnockdownStarted;
            CombatEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;
        }

        private void OnDestroy()
        {
            if (IsPlayingReplay)
            {
                CancelReplay();
            }
            ServiceHub.Unregister<IReplaySystem>(this);
        }

        private void AllocateRingBuffer()
        {
            if (_ringBuffer != null) return;
            _ringBuffer = new ReplayFrame[MaxFrames];
            for (int i = 0; i < MaxFrames; i++)
            {
                _ringBuffer[i] = ReplayFrame.Allocate();
            }
            _postKnockdownSnapshot = ReplayFrame.Allocate();
        }

        public void BeginRecording(RobotRigRefs playerRig, RobotRigRefs opponentRig)
        {
            AllocateRingBuffer();
            _playerRig = playerRig;
            _opponentRig = opponentRig;
            CacheJointArrays(_playerRig, _playerJoints);
            CacheJointArrays(_opponentRig, _opponentJoints);

            _playerBrain = _playerRig != null ? _playerRig.GetComponent<IFighterBrain>() : null;
            _opponentBrain = _opponentRig != null ? _opponentRig.GetComponent<IFighterBrain>() : null;

            _writeHead = 0;
            _recordedCount = 0;
            _sampleAccumulator = 0f;
            IsRecording = (_playerRig != null || _opponentRig != null);
        }

        public void StopRecording()
        {
            IsRecording = false;
            CancelPendingAutoTrigger();
        }

        /// <summary>
        /// Convenience entrypoint matching brief signature.
        /// </summary>
        public void StartKnockdownReplay(Vector3 impactPoint, int knockedFighterIndex)
        {
            var syntheticHit = _lastKnownHit;
            syntheticHit.DefenderIndex = knockedFighterIndex;
            syntheticHit.AttackerIndex = knockedFighterIndex == 0 ? 1 : 0;
            syntheticHit.CausedKnockdown = true;
            if (impactPoint.sqrMagnitude > 0.0001f)
            {
                syntheticHit.HitPoint = impactPoint;
            }
            PlayKnockdownReplay(syntheticHit, DefaultReplayDurationSeconds, DefaultSlowMoScale, null);
        }

        public void PlayKnockdownReplay(AttackHitInfo triggerHit, float durationSeconds = 3.5f, float slowMoScale = 0.28f, Action onComplete = null)
        {
            CancelPendingAutoTrigger();
            AllocateRingBuffer();

            if (IsPlayingReplay)
            {
                if (onComplete != null) _onReplayComplete += onComplete;
                return;
            }

            // Refresh joint bindings in case robots were rebuilt/swapped
            if (_playerRig != null) CacheJointArrays(_playerRig, _playerJoints);
            if (_opponentRig != null) CacheJointArrays(_opponentRig, _opponentJoints);
            if (_playerRig != null && _playerBrain == null) _playerBrain = _playerRig.GetComponent<IFighterBrain>();
            if (_opponentRig != null && _opponentBrain == null) _opponentBrain = _opponentRig.GetComponent<IFighterBrain>();

            // Capture current final post-knockdown pose so we restore cleanly after playback
            CaptureFrame(ref _postKnockdownSnapshot);

            CurrentSlowMoScale = Mathf.Clamp(slowMoScale <= 0f ? DefaultSlowMoScale : slowMoScale, 0.12f, 0.75f);
            _playbackDurationReal = Mathf.Clamp(durationSeconds <= 0f ? DefaultReplayDurationSeconds : durationSeconds, 1.4f, 5.5f);
            _playbackElapsedReal = 0f;
            ReplayProgress01 = 0f;
            _onReplayComplete = onComplete;
            _knockedFighterIndex = triggerHit.DefenderIndex;

            // Determine focus point (knockdown impact point or knocked fighter chest)
            _playbackFocusPoint = triggerHit.HitPoint.sqrMagnitude > 0.01f
                ? triggerHit.HitPoint
                : ResolveFighterFocus(_knockedFighterIndex);

            // Compute exact recorded window to play back at slowMoScale
            int desiredRecordedFrames = Mathf.Clamp(Mathf.RoundToInt(_playbackDurationReal * CurrentSlowMoScale * SampleRateHz), 12, MaxFrames);
            _playbackFrameCount = Mathf.Min(_recordedCount, desiredRecordedFrames);
            if (_playbackFrameCount < 2)
            {
                // Still allow dramatic slow-mo camera sweep if knockdown triggered immediately on first frames
                _playbackDurationReal = Mathf.Min(_playbackDurationReal, 2.0f);
                _playbackStartIdx = 0;
            }
            else
            {
                _playbackStartIdx = (_writeHead - _playbackFrameCount + MaxFrames) % MaxFrames;
            }

            // Pause live fighter AI & procedural animations cleanly
            PauseFightersForReplay(true);

            IsPlayingReplay = true;
            CombatEvents.RaiseSlowMoReplayStarted(triggerHit, CurrentSlowMoScale);

            var camDir = ResolveCameraDirector();
            if (camDir != null)
            {
                camDir.SetReplayCameraOverride(true, _playbackFocusPoint, 0f);
            }
        }

        public void SkipReplay()
        {
            CancelReplay();
        }

        public void CancelReplay()
        {
            CancelPendingAutoTrigger();
            if (!IsPlayingReplay) return;
            FinishReplayInternal();
        }

        private void Update()
        {
            if (IsPlayingReplay)
            {
                if (AllowSkipKeyR && CheckSkipKeyPressed())
                {
                    SkipReplay();
                    return;
                }

                _playbackElapsedReal += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                ReplayProgress01 = Mathf.Clamp01(_playbackElapsedReal / Mathf.Max(0.01f, _playbackDurationReal));

                var camDir = ResolveCameraDirector();
                if (camDir != null)
                {
                    Vector3 liveFocus = ResolveTrackedReplayFocus();
                    camDir.SetReplayCameraOverride(true, liveFocus, ReplayProgress01);
                }

                if (_playbackElapsedReal >= _playbackDurationReal)
                {
                    FinishReplayInternal();
                }
            }
        }

        private void LateUpdate()
        {
            if (IsPlayingReplay)
            {
                ApplyInterpolatedReplayFrame(ReplayProgress01);
                return;
            }

            if (!IsRecording) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            float step = 1f / SampleRateHz;
            _sampleAccumulator += dt;
            int samplesThisFrame = 0;
            while (_sampleAccumulator >= step && samplesThisFrame < 3)
            {
                _sampleAccumulator -= step;
                RecordCurrentFrame();
                samplesThisFrame++;
            }
            if (_sampleAccumulator > step * 3f)
            {
                _sampleAccumulator = 0f;
            }
        }

        private void RecordCurrentFrame()
        {
            if (_ringBuffer == null || _ringBuffer.Length != MaxFrames)
            {
                AllocateRingBuffer();
                _writeHead = 0;
                _recordedCount = 0;
            }

            // Re-cache joint references automatically if a robot model was swapped/rebuilt in-place
            if (_playerRig != null && _playerJoints[1] != _playerRig.Pelvis)
                CacheJointArrays(_playerRig, _playerJoints);
            if (_opponentRig != null && _opponentJoints[1] != _opponentRig.Pelvis)
                CacheJointArrays(_opponentRig, _opponentJoints);

            if (_writeHead < 0 || _writeHead >= _ringBuffer.Length)
                _writeHead = 0;

            CaptureFrame(ref _ringBuffer[_writeHead]);
            _writeHead = (_writeHead + 1) % MaxFrames;
            if (_recordedCount < MaxFrames) _recordedCount++;
        }

        private void CaptureFrame(ref ReplayFrame frame)
        {
            if (frame.Player.JointLocalPos == null || frame.Opponent.JointLocalPos == null)
                frame = ReplayFrame.Allocate();

            frame.Timestamp = Time.time;
            CaptureFighterPose(_playerRig, _playerJoints, ref frame.Player);
            CaptureFighterPose(_opponentRig, _opponentJoints, ref frame.Opponent);
        }

        private static void CaptureFighterPose(RobotRigRefs rig, Transform[] joints, ref FighterPoseFrame pose)
        {
            if (rig == null || joints == null || pose.JointLocalPos == null || pose.JointLocalRot == null)
            {
                pose.Valid = false;
                return;
            }

            Transform rootTr = rig.transform;
            if (rootTr == null)
            {
                pose.Valid = false;
                return;
            }

            pose.Valid = true;
            pose.RootWorldPos = rootTr.position;
            pose.RootWorldRot = rootTr.rotation;

            for (int i = 0; i < JointSlotCount; i++)
            {
                Transform j = joints[i];
                if (j != null)
                {
                    pose.JointLocalPos[i] = j.localPosition;
                    pose.JointLocalRot[i] = j.localRotation;
                }
            }
        }

        private void ApplyInterpolatedReplayFrame(float progress01)
        {
            if (_playbackFrameCount < 2) return;

            float floatIdx = progress01 * (_playbackFrameCount - 1);
            int localA = Mathf.Clamp(Mathf.FloorToInt(floatIdx), 0, _playbackFrameCount - 1);
            int localB = Mathf.Clamp(localA + 1, 0, _playbackFrameCount - 1);
            float t = floatIdx - localA;

            int idxA = (_playbackStartIdx + localA) % MaxFrames;
            int idxB = (_playbackStartIdx + localB) % MaxFrames;

            ApplyBlendedFighterPose(_playerRig, _playerJoints, ref _ringBuffer[idxA].Player, ref _ringBuffer[idxB].Player, t);
            ApplyBlendedFighterPose(_opponentRig, _opponentJoints, ref _ringBuffer[idxA].Opponent, ref _ringBuffer[idxB].Opponent, t);
        }

        private static void ApplyBlendedFighterPose(RobotRigRefs rig, Transform[] joints,
            ref FighterPoseFrame a, ref FighterPoseFrame b, float t)
        {
            if (rig == null || !a.Valid || !b.Valid) return;

            Transform rootTr = rig.transform;
            rootTr.SetPositionAndRotation(
                Vector3.Lerp(a.RootWorldPos, b.RootWorldPos, t),
                Quaternion.Slerp(a.RootWorldRot, b.RootWorldRot, t));

            for (int i = 0; i < JointSlotCount; i++)
            {
                Transform j = joints[i];
                if (j == null) continue;
                j.localPosition = Vector3.Lerp(a.JointLocalPos[i], b.JointLocalPos[i], t);
                j.localRotation = Quaternion.Slerp(a.JointLocalRot[i], b.JointLocalRot[i], t);
            }
        }

        private static void RestoreExactFighterPose(RobotRigRefs rig, Transform[] joints, ref FighterPoseFrame snapshot)
        {
            if (rig == null || !snapshot.Valid) return;

            Transform rootTr = rig.transform;
            rootTr.SetPositionAndRotation(snapshot.RootWorldPos, snapshot.RootWorldRot);

            for (int i = 0; i < JointSlotCount; i++)
            {
                Transform j = joints[i];
                if (j == null) continue;
                j.localPosition = snapshot.JointLocalPos[i];
                j.localRotation = snapshot.JointLocalRot[i];
            }
        }

        private void FinishReplayInternal()
        {
            IsPlayingReplay = false;
            ReplayProgress01 = 1f;

            // Restore exact post-knockdown poses cleanly
            RestoreExactFighterPose(_playerRig, _playerJoints, ref _postKnockdownSnapshot.Player);
            RestoreExactFighterPose(_opponentRig, _opponentJoints, ref _postKnockdownSnapshot.Opponent);

            // Re-enable live fighter controllers & procedural animators
            PauseFightersForReplay(false);

            var camDir = ResolveCameraDirector();
            if (camDir != null)
            {
                camDir.SetReplayCameraOverride(false, Vector3.zero, 0f);
            }

            Action callback = _onReplayComplete;
            _onReplayComplete = null;
            callback?.Invoke();
            CombatEvents.RaiseSlowMoReplayEnded();
        }

        private void PauseFightersForReplay(bool paused)
        {
            if (paused)
            {
                if (_playerBrain != null)
                {
                    _savedPlayerBrainEnabled = _playerBrain.IsEnabled;
                    _playerBrain.IsEnabled = false;
                }
                if (_opponentBrain != null)
                {
                    _savedOpponentBrainEnabled = _opponentBrain.IsEnabled;
                    _opponentBrain.IsEnabled = false;
                }
            }
            else
            {
                if (_playerBrain != null) _playerBrain.IsEnabled = _savedPlayerBrainEnabled;
                if (_opponentBrain != null) _opponentBrain.IsEnabled = _savedOpponentBrainEnabled;
            }

            if (_playerRig != null)
                _playerRig.gameObject.SendMessage("PauseProceduralOverrides", paused, SendMessageOptions.DontRequireReceiver);
            if (_opponentRig != null)
                _opponentRig.gameObject.SendMessage("PauseProceduralOverrides", paused, SendMessageOptions.DontRequireReceiver);
        }

        private Vector3 ResolveTrackedReplayFocus()
        {
            RobotRigRefs knocked = _knockedFighterIndex == 0 ? _playerRig
                : _knockedFighterIndex == 1 ? _opponentRig
                : null;
            if (knocked != null)
            {
                Transform chest = knocked.ChestCore != null ? knocked.ChestCore : knocked.Pelvis;
                if (chest != null)
                    return Vector3.Lerp(_playbackFocusPoint, chest.position, 0.55f);
            }
            return _playbackFocusPoint;
        }

        private Vector3 ResolveFighterFocus(int fighterIndex)
        {
            RobotRigRefs rig = fighterIndex == 0 ? _playerRig : _opponentRig;
            if (rig == null) return new Vector3(0f, 1.25f, 0f);
            if (rig.ChestCore != null) return rig.ChestCore.position;
            return rig.transform.position + Vector3.up * 1.25f;
        }

        private SteelbondCameraDirector ResolveCameraDirector()
        {
            if (_cachedCameraDirector != null) return _cachedCameraDirector;
            _cachedCameraDirector = ServiceHub.CameraDirector as SteelbondCameraDirector;
            if (_cachedCameraDirector == null)
            {
                var found = UnityEngine.Object.FindObjectsByType<SteelbondCameraDirector>();
                if (found.Length > 0) _cachedCameraDirector = found[0];
            }
            return _cachedCameraDirector;
        }

        private void HandleHitLanded(AttackHitInfo hit)
        {
            _lastKnownHit = hit;
        }

        private void HandleKnockdownStarted(int fighterIndex, BodyPartId causePart, KnockdownRecoveryStyle style)
        {
            if (!AutoTriggerOnKnockdownEvent || IsPlayingReplay || !IsRecording) return;
            CancelPendingAutoTrigger();
            _pendingAutoTriggerCoroutine = StartCoroutine(DelayedAutoReplayCoroutine(fighterIndex));
        }

        private IEnumerator DelayedAutoReplayCoroutine(int knockedFighterIndex)
        {
            // Let a brief fraction of the knockdown fall record into the ring buffer before launching slow-mo replay
            yield return new WaitForSeconds(AutoTriggerPostFallDelay);
            _pendingAutoTriggerCoroutine = null;
            if (!IsPlayingReplay && IsRecording)
            {
                StartKnockdownReplay(ResolveFighterFocus(knockedFighterIndex), knockedFighterIndex);
            }
        }

        private void CancelPendingAutoTrigger()
        {
            if (_pendingAutoTriggerCoroutine != null)
            {
                StopCoroutine(_pendingAutoTriggerCoroutine);
                _pendingAutoTriggerCoroutine = null;
            }
        }

        private void HandleGamePhaseChanged(GameMatchPhase prev, GameMatchPhase next)
        {
            if (next == GameMatchPhase.HangarInspect || next == GameMatchPhase.PitStopRepair || next == GameMatchPhase.MatchResult)
            {
                CancelPendingAutoTrigger();
                if (IsPlayingReplay) CancelReplay();
            }
        }

        private static bool CheckSkipKeyPressed()
        {
            var es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject != null && es.currentSelectedGameObject.GetComponent<InputField>() != null)
                return false;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) return kb.rKey.wasPressedThisFrame;
#endif
            return Input.GetKeyDown(KeyCode.R);
        }

        private static void CacheJointArrays(RobotRigRefs rig, Transform[] slots)
        {
            Array.Clear(slots, 0, slots.Length);
            if (rig == null) return;

            slots[0]  = rig.Root;
            slots[1]  = rig.Pelvis;
            slots[2]  = rig.Spine;
            slots[3]  = rig.ChestCore;
            slots[4]  = rig.ReactorTurbine;
            slots[5]  = rig.Neck;
            slots[6]  = rig.Head;
            slots[7]  = rig.CockpitCameraAnchor;
            slots[8]  = rig.LeftShoulder;
            slots[9]  = rig.LeftUpperArm;
            slots[10] = rig.LeftElbow;
            slots[11] = rig.LeftForearm;
            slots[12] = rig.LeftFist;
            slots[13] = rig.RightShoulder;
            slots[14] = rig.RightUpperArm;
            slots[15] = rig.RightElbow;
            slots[16] = rig.RightForearm;
            slots[17] = rig.RightFist;
            slots[18] = rig.LeftHip;
            slots[19] = rig.LeftThigh;
            slots[20] = rig.LeftKnee;
            slots[21] = rig.LeftShin;
            slots[22] = rig.LeftFoot;
            slots[23] = rig.RightHip;
            slots[24] = rig.RightThigh;
            slots[25] = rig.RightKnee;
            slots[26] = rig.RightShin;
            slots[27] = rig.RightFoot;
        }
    }
}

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
    /// Wave 19 — High-FPS 120Hz Timestamped Slow-Mo Replay system.
    /// Captures both fighters' root transforms and all 28 RobotRigRefs joints (+ Root = 29) with
    /// exact monotonic double timestamps in FixedUpdate (120Hz) + post-solver LateUpdate (zero GC).
    /// Plays back at full native FPS (60-120+ FPS) strictly on Time.unscaledDeltaTime with a
    /// cinematic speed-ramp (0.58x approach -> 0.16x impact apex -> 0.30x Euphoria collapse),
    /// binary-searched Cubic Catmull-Rom position splines and hemisphere-aligned shortest-arc Slerp.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(250)]
    public class KnockdownReplayRecorder : MonoBehaviour, IReplaySystem
    {
        public const float SampleRateHz = 120f;
        public const float BufferDurationSeconds = 3.5f;
        public const int MaxFrames = 420; // 120Hz * 3.5s rolling buffer
        public const int MaxDecisiveFrames = 288; // ~1.05s pre-impact + ~1.35s post-impact @ 120Hz
        public const int JointSlotCount = 28; // All 28 joint transforms in RobotRigRefs (+ Root world transform = 29)

        private static KnockdownReplayRecorder s_ActiveInstance;
        public static bool IsPlaying => s_ActiveInstance != null && s_ActiveInstance.IsPlayingReplay;

        [Header("Replay Configuration")]
        public float DefaultReplayDurationSeconds = 3.6f;
        public float DefaultSlowMoScale = 0.28f;
        [Tooltip("If true, automatically triggers replay shortly after CombatEvents.OnKnockdownStarted unless already started by MatchDirector.")]
        public bool AutoTriggerOnKnockdownEvent = true;
        public float AutoTriggerPostFallDelay = 0.32f;
        public bool AllowSkipKeyR = true;

        public bool IsRecording { get; private set; }
        public bool IsPlayingReplay { get; private set; }
        public float ReplayProgress01 { get; private set; }
        public float CurrentSlowMoScale { get; private set; } = 0.28f;
        public bool HasSavedDecisiveBlow { get; private set; }
        public string DecisiveBlowHeadlineVi { get; private set; } = string.Empty;

        // Wave 19 High-FPS Replay Telemetry
        public float LastReplayAvgFps { get; private set; }
        public int LastReplaySubframeSamplesEvaluated { get; private set; }
        public float CurrentReplaySpeedScale { get; private set; } = 1f;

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
            public double Timestamp;
            public FighterPoseFrame Player;
            public FighterPoseFrame Opponent;

            public static ReplayFrame Allocate()
            {
                return new ReplayFrame
                {
                    Timestamp = 0.0,
                    Player = FighterPoseFrame.Allocate(),
                    Opponent = FighterPoseFrame.Allocate()
                };
            }
        }

        private ReplayFrame[] _ringBuffer;
        private ReplayFrame[] _savedDecisiveBuffer;
        private ReplayFrame _postKnockdownSnapshot;
        private int _writeHead;
        private int _recordedCount;
        private double _lastCapturedTimestamp = -1.0;

        // Frozen decisive-blow snapshot state (playable post-KO and on-demand from End-Match menu)
        private int _savedDecisiveFrameCount;
        private int _savedImpactFrameIndex;
        private double _savedImpactTimestamp;
        private bool _capturingDecisivePostFrames;
        private double _decisivePostEndTime;
        private Vector3 _savedDecisiveHitPos;
        private Vector3 _savedDecisiveHitNormal = Vector3.up;
        private int _savedDecisiveAttackerIndex;
        private int _savedDecisiveVictimIndex = 1;
        private bool _playingSavedDecisive;
        private bool _decisiveImpactVfxTriggered;

        private RobotRigRefs _playerRig;
        private RobotRigRefs _opponentRig;
        private readonly Transform[] _playerJoints = new Transform[JointSlotCount];
        private readonly Transform[] _opponentJoints = new Transform[JointSlotCount];

        private IFighterBrain _playerBrain;
        private IFighterBrain _opponentBrain;
        private bool _savedPlayerBrainEnabled;
        private bool _savedOpponentBrainEnabled;

        // Active continuous-time playback state (driven strictly by Time.unscaledDeltaTime)
        private int _playbackStartIdx;
        private int _playbackFrameCount;
        private double _playbackStartTime;
        private double _playbackEndTime;
        private double _playbackImpactTime;
        private double _playbackTimestamp;
        private float _playbackElapsedReal;
        private float _playbackDurationReal;
        private float _playbackSpeedMultiplier = 1f;
        private int _replayRenderedFrames;
        private float _replayTotalRealSeconds;
        private Vector3 _playbackFocusPoint;
        private int _knockedFighterIndex = -1;
        private Action _onReplayComplete;
        private AttackHitInfo _lastKnownHit;
        private Coroutine _pendingAutoTriggerCoroutine;

        private SteelbondCameraDirector _cachedCameraDirector;

        private void Awake()
        {
            s_ActiveInstance = this;
            AllocateRingBuffer();
            ServiceHub.Register<IReplaySystem>(this);
        }

        private void OnEnable()
        {
            s_ActiveInstance = this;
            ServiceHub.Register<IReplaySystem>(this);
            CombatEvents.OnHitLanded += HandleHitLanded;
            CombatEvents.OnKnockdownStarted += HandleKnockdownStarted;
            CombatEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
        }

        private void OnDisable()
        {
            if (IsPlayingReplay) Time.timeScale = 1f;
            if (s_ActiveInstance == this) s_ActiveInstance = null;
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
            Time.timeScale = 1f;
            if (s_ActiveInstance == this) s_ActiveInstance = null;
            ServiceHub.Unregister<IReplaySystem>(this);
        }

        private void AllocateRingBuffer()
        {
            if (_ringBuffer == null)
            {
                _ringBuffer = new ReplayFrame[MaxFrames];
                for (int i = 0; i < MaxFrames; i++)
                {
                    _ringBuffer[i] = ReplayFrame.Allocate();
                }
                _postKnockdownSnapshot = ReplayFrame.Allocate();
            }

            if (_savedDecisiveBuffer == null)
            {
                _savedDecisiveBuffer = new ReplayFrame[MaxDecisiveFrames];
                for (int i = 0; i < MaxDecisiveFrames; i++)
                {
                    _savedDecisiveBuffer[i] = ReplayFrame.Allocate();
                }
            }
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
            _lastCapturedTimestamp = -1.0;
            _capturingDecisivePostFrames = false;
            _decisivePostEndTime = 0.0;
            _savedDecisiveFrameCount = 0;
            HasSavedDecisiveBlow = false;
            DecisiveBlowHeadlineVi = string.Empty;
            IsRecording = (_playerRig != null || _opponentRig != null);
        }

        /// <summary>
        /// Wave 16/19 — Freezes a dedicated 120Hz timestamped snapshot of the decisive finishing blow
        /// (~1.05s pre-impact windup + impact + ~1.35s post-impact dramatic collapse) so it can be
        /// played right after the post-KO fall hold AND re-watched on demand from the End-Match menu.
        /// </summary>
        public void CaptureDecisiveBlow(
            Vector3 hitWorldPos,
            int attackerIndex,
            int victimIndex,
            string attackLabelVi,
            string targetPartLabelVi)
        {
            AllocateRingBuffer();
            if (_playerRig != null) CacheJointArrays(_playerRig, _playerJoints);
            if (_opponentRig != null) CacheJointArrays(_opponentRig, _opponentJoints);

            _savedDecisiveAttackerIndex = attackerIndex;
            _savedDecisiveVictimIndex = victimIndex;
            _savedDecisiveHitPos = hitWorldPos.sqrMagnitude > 0.001f
                ? hitWorldPos
                : ResolveFighterFocus(victimIndex);

            Transform attTr = attackerIndex == 0 ? (_playerRig != null ? _playerRig.transform : null) : (_opponentRig != null ? _opponentRig.transform : null);
            Transform vicTr = victimIndex == 0 ? (_playerRig != null ? _playerRig.transform : null) : (_opponentRig != null ? _opponentRig.transform : null);
            if (attTr != null && vicTr != null)
            {
                Vector3 toAtt = attTr.position - vicTr.position;
                toAtt.y = 0f;
                _savedDecisiveHitNormal = toAtt.sqrMagnitude > 0.001f ? toAtt.normalized : Vector3.up;
            }
            else if (_lastKnownHit.HitNormal.sqrMagnitude > 0.001f)
            {
                _savedDecisiveHitNormal = _lastKnownHit.HitNormal.normalized;
            }
            else
            {
                _savedDecisiveHitNormal = Vector3.up;
            }

            string atk = string.IsNullOrWhiteSpace(attackLabelVi) ? "ĐÒN QUYẾT ĐỊNH" : attackLabelVi.Trim().ToUpperInvariant();
            string tgt = string.IsNullOrWhiteSpace(targetPartLabelVi) ? "GIÁP CHÍNH" : targetPartLabelVi.Trim().ToUpperInvariant();
            DecisiveBlowHeadlineVi = $"{atk} — {tgt}";

            // Slice ~1.05s of pre-impact windup from rolling 120Hz ring buffer by exact double timestamp
            double nowTime = Time.timeAsDouble;
            double minPreTime = nowTime - 1.05;
            const int maxPreFrames = 132;
            int available = _recordedCount;
            int oldestIdx = (_writeHead - available + MaxFrames) % MaxFrames;
            int firstIncludedOffset = Mathf.Max(0, available - maxPreFrames);
            for (int k = firstIncludedOffset; k < available; k++)
            {
                int src = (oldestIdx + k) % MaxFrames;
                if (_ringBuffer[src].Timestamp >= minPreTime)
                {
                    firstIncludedOffset = k;
                    break;
                }
            }

            int copyCount = Mathf.Min(available - firstIncludedOffset, maxPreFrames);
            for (int i = 0; i < copyCount; i++)
            {
                int srcIdx = (oldestIdx + firstIncludedOffset + i) % MaxFrames;
                CopyReplayFrame(ref _ringBuffer[srcIdx], ref _savedDecisiveBuffer[i]);
            }

            // Always capture the exact impact moment cleanly if missing or older than 2ms
            if (copyCount == 0 || (copyCount < MaxDecisiveFrames && nowTime - _savedDecisiveBuffer[copyCount - 1].Timestamp > 0.002))
            {
                CaptureFrame(ref _savedDecisiveBuffer[copyCount], nowTime);
                copyCount++;
            }

            _savedDecisiveFrameCount = copyCount;
            _savedImpactFrameIndex = Mathf.Max(0, copyCount - 1);
            _savedImpactTimestamp = _savedDecisiveBuffer[_savedImpactFrameIndex].Timestamp;

            // Continue capturing up to ~1.35s of post-impact collapse at 120Hz in FixedUpdate + LateUpdate
            _decisivePostEndTime = _savedImpactTimestamp + 1.35;
            _capturingDecisivePostFrames = _savedDecisiveFrameCount < MaxDecisiveFrames;
            HasSavedDecisiveBlow = true;
        }

        /// <summary>
        /// Wave 16/19 — Plays the frozen decisive finishing blow at FULL native FPS (60-120+ FPS)
        /// on Time.unscaledDeltaTime with cinematic speed-ramp (0.58x -> 0.16x impact apex -> 0.30x collapse),
        /// Catmull-Rom spline + shortest-arc Slerp sub-frame evaluation, synchronized WRB VFX at impact,
        /// and exact restoration of post-KO transforms + Time.timeScale = 1f on exit.
        /// </summary>
        public void StartSavedDecisiveBlowReplay(Action onComplete, float slowMoScale = 0.24f)
        {
            CancelPendingAutoTrigger();
            AllocateRingBuffer();

            if (!HasSavedDecisiveBlow || _savedDecisiveFrameCount < 2)
            {
                onComplete?.Invoke();
                return;
            }

            if (IsPlayingReplay)
            {
                FinishReplayInternal();
            }

            _capturingDecisivePostFrames = false;

            if (_playerRig != null) CacheJointArrays(_playerRig, _playerJoints);
            if (_opponentRig != null) CacheJointArrays(_opponentRig, _opponentJoints);
            if (_playerRig != null && _playerBrain == null) _playerBrain = _playerRig.GetComponent<IFighterBrain>();
            if (_opponentRig != null && _opponentBrain == null) _opponentBrain = _opponentRig.GetComponent<IFighterBrain>();

            // Save current live fallen-loser / standing-winner poses for exact restoration
            CaptureFrame(ref _postKnockdownSnapshot, Time.timeAsDouble);

            CurrentSlowMoScale = Mathf.Clamp(slowMoScale <= 0f ? 0.24f : slowMoScale, 0.14f, 0.60f);
            _playbackSpeedMultiplier = Mathf.Clamp(CurrentSlowMoScale / 0.24f, 0.70f, 1.45f);
            _playbackStartIdx = 0;
            _playbackFrameCount = _savedDecisiveFrameCount;
            _playbackStartTime = _savedDecisiveBuffer[0].Timestamp;
            _playbackEndTime = _savedDecisiveBuffer[_savedDecisiveFrameCount - 1].Timestamp;
            if (_playbackEndTime <= _playbackStartTime + 0.01)
                _playbackEndTime = _playbackStartTime + 0.5;
            _playbackImpactTime = _savedImpactTimestamp;
            _playbackTimestamp = _playbackStartTime;

            _playbackElapsedReal = 0f;
            _playbackDurationReal = 5.2f; // Hard safety upper cap; normal exit occurs when _playbackTimestamp reaches _playbackEndTime
            ReplayProgress01 = 0f;
            _replayRenderedFrames = 0;
            _replayTotalRealSeconds = 0f;
            LastReplaySubframeSamplesEvaluated = 0;
            CurrentReplaySpeedScale = EvaluateSpeedRampScale(_playbackTimestamp);

            _onReplayComplete = onComplete;
            _knockedFighterIndex = _savedDecisiveVictimIndex;
            _playbackFocusPoint = _savedDecisiveHitPos;
            _playingSavedDecisive = true;
            _decisiveImpactVfxTriggered = false;

            PauseFightersForReplay(true);
            IsPlayingReplay = true;
            Time.timeScale = Mathf.Clamp(CurrentReplaySpeedScale, 0.14f, 0.65f);

            var syntheticHit = _lastKnownHit;
            syntheticHit.AttackerIndex = _savedDecisiveAttackerIndex;
            syntheticHit.DefenderIndex = _savedDecisiveVictimIndex;
            syntheticHit.HitPoint = _savedDecisiveHitPos;
            syntheticHit.HitNormal = _savedDecisiveHitNormal;
            syntheticHit.CausedKnockdown = true;
            syntheticHit.FinalDamage = Mathf.Max(syntheticHit.FinalDamage, 28f);
            CombatEvents.RaiseSlowMoReplayStarted(syntheticHit, CurrentReplaySpeedScale);

            var camDir = ResolveCameraDirector();
            if (camDir != null)
            {
                Transform attTr = _savedDecisiveAttackerIndex == 0 ? (_playerRig != null ? _playerRig.transform : null) : (_opponentRig != null ? _opponentRig.transform : null);
                Transform vicTr = _savedDecisiveVictimIndex == 0 ? (_playerRig != null ? _playerRig.transform : null) : (_opponentRig != null ? _opponentRig.transform : null);
                camDir.EnterDecisiveBlowReplayCamera(_savedDecisiveHitPos, attTr, vicTr);
                camDir.SetReplayCameraOverride(true, _savedDecisiveHitPos, 0f);
            }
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
            CaptureFrame(ref _postKnockdownSnapshot, Time.timeAsDouble);

            CurrentSlowMoScale = Mathf.Clamp(slowMoScale <= 0f ? DefaultSlowMoScale : slowMoScale, 0.12f, 0.75f);
            _playbackSpeedMultiplier = Mathf.Clamp(CurrentSlowMoScale / 0.28f, 0.70f, 1.50f);
            _playbackDurationReal = Mathf.Clamp(durationSeconds <= 0f ? DefaultReplayDurationSeconds : durationSeconds, 1.4f, 5.5f);
            _playbackElapsedReal = 0f;
            ReplayProgress01 = 0f;
            _replayRenderedFrames = 0;
            _replayTotalRealSeconds = 0f;
            LastReplaySubframeSamplesEvaluated = 0;
            _onReplayComplete = onComplete;
            _knockedFighterIndex = triggerHit.DefenderIndex;

            // Determine focus point (knockdown impact point or knocked fighter chest)
            _playbackFocusPoint = triggerHit.HitPoint.sqrMagnitude > 0.01f
                ? triggerHit.HitPoint
                : ResolveFighterFocus(_knockedFighterIndex);

            // Slice recorded window by continuous double timestamp (~1.15s total clip centered around knockdown impact)
            double windowSimSeconds = Mathf.Clamp(_playbackDurationReal * CurrentSlowMoScale * 1.15f, 0.75f, BufferDurationSeconds);
            if (_recordedCount < 2)
            {
                _playbackDurationReal = Mathf.Min(_playbackDurationReal, 2.0f);
                _playbackStartIdx = 0;
                _playbackFrameCount = 0;
                _playbackStartTime = 0.0;
                _playbackEndTime = 1.0;
                _playbackImpactTime = 0.5;
                _playbackTimestamp = 0.0;
            }
            else
            {
                int newestIdx = (_writeHead - 1 + MaxFrames) % MaxFrames;
                double newestTime = _ringBuffer[newestIdx].Timestamp;
                double desiredStart = newestTime - windowSimSeconds;
                int oldestIdx = (_writeHead - _recordedCount + MaxFrames) % MaxFrames;
                int startOffset = 0;
                for (int k = 0; k < _recordedCount; k++)
                {
                    int idx = (oldestIdx + k) % MaxFrames;
                    if (_ringBuffer[idx].Timestamp >= desiredStart)
                    {
                        startOffset = k;
                        break;
                    }
                }
                _playbackStartIdx = (oldestIdx + startOffset) % MaxFrames;
                _playbackFrameCount = _recordedCount - startOffset;
                _playbackStartTime = _ringBuffer[_playbackStartIdx].Timestamp;
                _playbackEndTime = newestTime;
                _playbackImpactTime = _playbackStartTime + (_playbackEndTime - _playbackStartTime) * 0.52;
                _playbackTimestamp = _playbackStartTime;
            }

            // Pause live fighter AI & procedural animations cleanly
            _playingSavedDecisive = false;
            PauseFightersForReplay(true);

            IsPlayingReplay = true;
            CurrentReplaySpeedScale = EvaluateSpeedRampScale(_playbackTimestamp);
            Time.timeScale = Mathf.Clamp(CurrentReplaySpeedScale, 0.14f, 0.65f);
            CombatEvents.RaiseSlowMoReplayStarted(triggerHit, CurrentReplaySpeedScale);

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

        private void FixedUpdate()
        {
            if (IsPlayingReplay) return;
            if (!IsRecording && !_capturingDecisivePostFrames) return;
            SampleHighRateCapture(Time.timeAsDouble);
        }

        private void Update()
        {
            if (!IsPlayingReplay) return;

            if (AllowSkipKeyR && CheckSkipKeyPressed())
            {
                SkipReplay();
                return;
            }

            float unscaledDt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _playbackElapsedReal += unscaledDt;
            _replayTotalRealSeconds += unscaledDt;
            _replayRenderedFrames++;
            if (_replayTotalRealSeconds > 0.02f)
                LastReplayAvgFps = _replayRenderedFrames / _replayTotalRealSeconds;

            // Continuous unscaled speed-ramp advancement (0.58x approach -> 0.16x impact apex -> 0.30x Euphoria collapse)
            float speedScale = EvaluateSpeedRampScale(_playbackTimestamp);
            CurrentReplaySpeedScale = speedScale;
            Time.timeScale = Mathf.Clamp(speedScale, 0.14f, 0.65f);

            if (_playbackFrameCount >= 2)
            {
                _playbackTimestamp += (double)unscaledDt * speedScale;
                double totalSpan = Math.Max(0.001, _playbackEndTime - _playbackStartTime);
                ReplayProgress01 = Mathf.Clamp01((float)((_playbackTimestamp - _playbackStartTime) / totalSpan));
            }
            else
            {
                ReplayProgress01 = Mathf.Clamp01(_playbackElapsedReal / Mathf.Max(0.01f, _playbackDurationReal));
            }

            // Re-trigger synchronized WRB needle sparks + smooth shockwave right at the saved impact timestamp
            if (_playingSavedDecisive && !_decisiveImpactVfxTriggered && _savedDecisiveFrameCount >= 2)
            {
                if (_playbackTimestamp >= _savedImpactTimestamp)
                {
                    _decisiveImpactVfxTriggered = true;
                    TriggerDecisiveImpactReplayFx();
                }
            }

            var camDir = ResolveCameraDirector();
            if (camDir != null)
            {
                Vector3 liveFocus = _playingSavedDecisive ? _savedDecisiveHitPos : ResolveTrackedReplayFocus();
                camDir.SetReplayCameraOverride(true, liveFocus, ReplayProgress01);
            }

            bool reachedEnd = (_playbackFrameCount >= 2 && _playbackTimestamp >= _playbackEndTime)
                              || _playbackElapsedReal >= _playbackDurationReal;
            if (reachedEnd)
            {
                FinishReplayInternal();
            }
        }

        private void LateUpdate()
        {
            if (IsPlayingReplay)
            {
                ApplySubframeInterpolatedPose(_playbackTimestamp);
                return;
            }

            if (!IsRecording && !_capturingDecisivePostFrames) return;
            SampleHighRateCapture(Time.timeAsDouble);
        }

        private void SampleHighRateCapture(double nowTime)
        {
            // Capture at up to 120Hz (both FixedUpdate physics ticks & post-solver LateUpdate renders)
            const double minInterval = (1.0 / SampleRateHz) * 0.72;
            if (_lastCapturedTimestamp >= 0.0 && (nowTime - _lastCapturedTimestamp) < minInterval)
                return;

            double sampleTime = _lastCapturedTimestamp >= 0.0
                ? Math.Max(nowTime, _lastCapturedTimestamp + 0.0005)
                : nowTime;
            _lastCapturedTimestamp = sampleTime;

            if (IsRecording)
                RecordCurrentFrame(sampleTime);
            if (_capturingDecisivePostFrames)
                AppendDecisivePostFrame(sampleTime);
        }

        private float EvaluateSpeedRampScale(double playTime)
        {
            double rel = playTime - _playbackImpactTime;
            float baseScale;
            if (rel < -0.14)
            {
                baseScale = 0.58f;
            }
            else if (rel < -0.08)
            {
                float t = Mathf.Clamp01((float)((rel + 0.14) / 0.06));
                baseScale = Mathf.Lerp(0.58f, 0.16f, Mathf.SmoothStep(0f, 1f, t));
            }
            else if (rel <= 0.22)
            {
                // Phantom-camera impact apex window (-0.08s..+0.22s around decisive blow)
                baseScale = 0.16f;
            }
            else if (rel < 0.36)
            {
                float t = Mathf.Clamp01((float)((rel - 0.22) / 0.14));
                baseScale = Mathf.Lerp(0.16f, 0.30f, Mathf.SmoothStep(0f, 1f, t));
            }
            else
            {
                baseScale = 0.30f;
            }
            return Mathf.Clamp(baseScale * _playbackSpeedMultiplier, 0.12f, 0.75f);
        }

        private void RecordCurrentFrame(double timestamp)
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

            CaptureFrame(ref _ringBuffer[_writeHead], timestamp);
            _writeHead = (_writeHead + 1) % MaxFrames;
            if (_recordedCount < MaxFrames) _recordedCount++;
        }

        private void CaptureFrame(ref ReplayFrame frame, double timestamp)
        {
            if (frame.Player.JointLocalPos == null || frame.Opponent.JointLocalPos == null)
                frame = ReplayFrame.Allocate();

            frame.Timestamp = timestamp;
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

        private void AppendDecisivePostFrame(double timestamp)
        {
            if (!_capturingDecisivePostFrames || _savedDecisiveBuffer == null) return;
            if (_savedDecisiveFrameCount >= MaxDecisiveFrames || timestamp > _decisivePostEndTime)
            {
                _capturingDecisivePostFrames = false;
                return;
            }

            CaptureFrame(ref _savedDecisiveBuffer[_savedDecisiveFrameCount], timestamp);
            _savedDecisiveFrameCount++;
            if (_savedDecisiveFrameCount >= MaxDecisiveFrames || timestamp >= _decisivePostEndTime)
            {
                _capturingDecisivePostFrames = false;
            }
        }

        private static void CopyReplayFrame(ref ReplayFrame src, ref ReplayFrame dst)
        {
            if (dst.Player.JointLocalPos == null || dst.Opponent.JointLocalPos == null)
                dst = ReplayFrame.Allocate();
            dst.Timestamp = src.Timestamp;
            CopyFighterPose(ref src.Player, ref dst.Player);
            CopyFighterPose(ref src.Opponent, ref dst.Opponent);
        }

        private static void CopyFighterPose(ref FighterPoseFrame src, ref FighterPoseFrame dst)
        {
            dst.Valid = src.Valid;
            dst.RootWorldPos = src.RootWorldPos;
            dst.RootWorldRot = src.RootWorldRot;
            if (src.JointLocalPos != null && dst.JointLocalPos != null)
                Array.Copy(src.JointLocalPos, dst.JointLocalPos, JointSlotCount);
            if (src.JointLocalRot != null && dst.JointLocalRot != null)
                Array.Copy(src.JointLocalRot, dst.JointLocalRot, JointSlotCount);
        }

        private void TriggerDecisiveImpactReplayFx()
        {
            var replayHit = new AttackHitInfo
            {
                AttackerIndex = _savedDecisiveAttackerIndex,
                DefenderIndex = _savedDecisiveVictimIndex,
                Attack = AttackType.OverdriveHaymaker,
                TargetPart = BodyPartId.Head,
                RawDamage = 32f,
                FinalDamage = 32f,
                WasBlocked = false,
                WasCritical = true,
                CausedKnockdown = true,
                HitPoint = _savedDecisiveHitPos,
                HitNormal = _savedDecisiveHitNormal,
                Timestamp = Time.unscaledTime + 0.001f
            };
            ServiceHub.CombatVfx?.SpawnHitSparks(replayHit);
            var camDir = ResolveCameraDirector();
            camDir?.TriggerPunchAftershockRipple(_savedDecisiveHitPos, 0.92f);
        }

        private void ApplySubframeInterpolatedPose(double playTimestamp)
        {
            if (_playbackFrameCount < 2) return;

            bool useSaved = _playingSavedDecisive && _savedDecisiveBuffer != null;
            int count = _playbackFrameCount;

            // O(log N) binary search for exact bracketing samples (local0, local1) around continuous double playTimestamp
            int lo = 0;
            int hi = count - 2;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                double midTime = GetSampleTimestamp(useSaved, mid);
                if (midTime <= playTimestamp) lo = mid;
                else hi = mid - 1;
            }

            int local0 = Mathf.Clamp(lo, 0, count - 2);
            int local1 = local0 + 1;
            int localPrev = Mathf.Max(0, local0 - 1);
            int localNext2 = Mathf.Min(count - 1, local1 + 1);

            double t0 = GetSampleTimestamp(useSaved, local0);
            double t1 = GetSampleTimestamp(useSaved, local1);
            double span = t1 - t0;
            float u = span > 1e-6 ? Mathf.Clamp01((float)((playTimestamp - t0) / span)) : 0f;

            LastReplaySubframeSamplesEvaluated++;

            if (useSaved)
            {
                ApplyCatmullRomSlerpFighterPose(_playerRig, _playerJoints,
                    ref _savedDecisiveBuffer[localPrev].Player,
                    ref _savedDecisiveBuffer[local0].Player,
                    ref _savedDecisiveBuffer[local1].Player,
                    ref _savedDecisiveBuffer[localNext2].Player, u);
                ApplyCatmullRomSlerpFighterPose(_opponentRig, _opponentJoints,
                    ref _savedDecisiveBuffer[localPrev].Opponent,
                    ref _savedDecisiveBuffer[local0].Opponent,
                    ref _savedDecisiveBuffer[local1].Opponent,
                    ref _savedDecisiveBuffer[localNext2].Opponent, u);
                return;
            }

            int idxPrev = (_playbackStartIdx + localPrev) % MaxFrames;
            int idx0 = (_playbackStartIdx + local0) % MaxFrames;
            int idx1 = (_playbackStartIdx + local1) % MaxFrames;
            int idxNext2 = (_playbackStartIdx + localNext2) % MaxFrames;

            ApplyCatmullRomSlerpFighterPose(_playerRig, _playerJoints,
                ref _ringBuffer[idxPrev].Player,
                ref _ringBuffer[idx0].Player,
                ref _ringBuffer[idx1].Player,
                ref _ringBuffer[idxNext2].Player, u);
            ApplyCatmullRomSlerpFighterPose(_opponentRig, _opponentJoints,
                ref _ringBuffer[idxPrev].Opponent,
                ref _ringBuffer[idx0].Opponent,
                ref _ringBuffer[idx1].Opponent,
                ref _ringBuffer[idxNext2].Opponent, u);
        }

        private double GetSampleTimestamp(bool useSaved, int localIndex)
        {
            if (useSaved) return _savedDecisiveBuffer[localIndex].Timestamp;
            return _ringBuffer[(_playbackStartIdx + localIndex) % MaxFrames].Timestamp;
        }

        private static void ApplyCatmullRomSlerpFighterPose(
            RobotRigRefs rig,
            Transform[] joints,
            ref FighterPoseFrame pPrev,
            ref FighterPoseFrame p0,
            ref FighterPoseFrame p1,
            ref FighterPoseFrame pNext2,
            float t)
        {
            if (rig == null || !p0.Valid || !p1.Valid) return;

            bool useCubic = pPrev.Valid && pNext2.Valid;
            Vector3 rootPos = useCubic
                ? EvalCatmullRom(pPrev.RootWorldPos, p0.RootWorldPos, p1.RootWorldPos, pNext2.RootWorldPos, t)
                : Vector3.Lerp(p0.RootWorldPos, p1.RootWorldPos, t);

            Transform rootTr = rig.transform;
            rootTr.SetPositionAndRotation(rootPos, SlerpShortestArc(p0.RootWorldRot, p1.RootWorldRot, t));

            for (int i = 0; i < JointSlotCount; i++)
            {
                Transform j = joints[i];
                if (j == null) continue;
                j.localPosition = useCubic
                    ? EvalCatmullRom(pPrev.JointLocalPos[i], p0.JointLocalPos[i], p1.JointLocalPos[i], pNext2.JointLocalPos[i], t)
                    : Vector3.Lerp(p0.JointLocalPos[i], p1.JointLocalPos[i], t);
                j.localRotation = SlerpShortestArc(p0.JointLocalRot[i], p1.JointLocalRot[i], t);
            }
        }

        private static Vector3 EvalCatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (
                (2f * p1)
                + (-p0 + p2) * t
                + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
                + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        private static Quaternion SlerpShortestArc(Quaternion a, Quaternion b, float t)
        {
            // Explicit hemisphere dot-sign alignment guarantees zero 360-degree flip during slow-mo bone spins
            if (Quaternion.Dot(a, b) < 0f)
            {
                b = new Quaternion(-b.x, -b.y, -b.z, -b.w);
            }
            return Quaternion.Slerp(a, b, t);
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
            if (_replayTotalRealSeconds > 0.02f)
                LastReplayAvgFps = _replayRenderedFrames / _replayTotalRealSeconds;
            IsPlayingReplay = false;
            _playingSavedDecisive = false;
            ReplayProgress01 = 1f;
            CurrentReplaySpeedScale = 1f;
            Time.timeScale = 1f;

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

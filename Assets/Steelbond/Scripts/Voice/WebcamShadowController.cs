using System;
using Steelbond.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Steelbond.Voice
{
    /// <summary>
    /// Wave 11 Atom 1:1 CV Shadowing Engine (100% pure Unity C#, zero external DLLs, zero per-frame GC):
    /// - Adaptive 64x48 Luma Background Model (alpha = 0.03 when still) + Histogram-Median Global Brightness
    ///   Normalization (eliminates room light flickers & webcam auto-exposure jumps with 0 false triggers)
    ///   + 3x3 spatial box denoising.
    /// - One-Euro Adaptive Filters for buttery-smooth yet snappy LeanX, Crouch01, LeftHandNorm, RightHandNorm,
    ///   LeftHandExtension01, RightHandExtension01 (full continuous ShadowPoseFrame!).
    /// - Smart Directional Punch Classifier (Jab/Cross, Hook, Uppercut, HighGuard, Slip) with 0.28s per-hand
    ///   refractory lock + opposite-sign retraction velocity rejection so pulling a fist back NEVER fires a 2nd punch.
    /// - Live 128x96 annotated PiP overlay texture (cyan head/torso crosshair, amber hand boxes, flashing red/gold
    ///   strike vector arrow) for BOTH physical webcam and Mouse-Mirror fallback.
    /// - Full calibration controls (CycleWebcam, CalibrateZeroPose, ResetBackgroundModel, SetSensitivity) and
    ///   deterministic CV test hook ProcessSyntheticLumaFrameForTest(byte[] gray64x48, float dt).
    /// </summary>
    public class WebcamShadowController : MonoBehaviour
    {
        public static WebcamShadowController Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStaticInstance()
        {
            Instance = null;
        }

        private const int TrackW = 64;
        private const int TrackH = 48;
        private const int TrackPixels = TrackW * TrackH;
        private const int OverlayW = 128;
        private const int OverlayH = 96;

        private const float BgAdaptAlpha = 0.03f;
        private const float MinHandClusterAreaFrac = 0.032f; // >= 3.2% of quadrant
        private const float RefractoryLockSeconds = 0.28f;
        private const float RecoilGuardWindowSeconds = 0.58f;
        private const float BasePunchDriveThreshold = 0.72f;

        [Header("Shadow Mode Settings")]
        [SerializeField] private bool enableF9Hotkey = true;
        [SerializeField, Range(0.5f, 2.0f)] private float sensitivity = 1.0f;

        // Backwards-compatible Wave 5 pose event + Wave 11 continuous ShadowPoseFrame event
        public event Action<float, float, bool, AttackType?> OnShadowPoseSampled;
        public event Action<ShadowPoseFrame> OnShadowPoseFrameSampled;

        public bool IsActive { get; private set; }
        public bool IsUsingPhysicalWebcam { get; private set; }
        public string ActiveCameraName { get; private set; } = string.Empty;
        public int AvailableWebcamCount { get; private set; }
        public int SelectedWebcamIndex { get; private set; }
        public float Sensitivity => sensitivity;
        public string StatusText { get; private set; } = "SHADOW MODE TẮT — Nhấn [F9] để bật";

        // Live pose & Wave 11 CV telemetry
        public float CurrentLeanX { get; private set; }
        public float CurrentCrouch01 { get; private set; }
        public bool CurrentHighGuard { get; private set; }
        public float LeftZoneMotion01 { get; private set; }
        public float RightZoneMotion01 { get; private set; }
        public float CenterGuardZone01 { get; private set; }
        public string LastTriggeredMoveLabel { get; private set; } = "Sẵn sàng phản chiếu";
        public string LastDetectedGestureName { get; private set; } = "Đứng thủ trung tâm";
        public int ShadowStrikesTriggeredCount { get; private set; }
        public int ShadowFalseTriggerRejectCount { get; private set; }
        public int ShadowRecoilBlockedCount { get; private set; }
        public ShadowPoseFrame LastShadowFrame { get; private set; }

        public Texture ActivePreviewTexture
        {
            get
            {
                EnsureOverlayTexture();
                return _overlayTex;
            }
        }

        // Reusable One-Euro adaptive low-pass filter (zero GC)
        private sealed class OneEuroFilter
        {
            private readonly float _minCutoff;
            private readonly float _beta;
            private readonly float _dCutoff;
            private bool _initialized;
            private float _xPrev;
            private float _dxPrev;

            public OneEuroFilter(float minCutoff = 1.8f, float beta = 0.45f, float dCutoff = 1.0f)
            {
                _minCutoff = minCutoff;
                _beta = beta;
                _dCutoff = dCutoff;
            }

            public void Reset(float value = 0f)
            {
                _initialized = true;
                _xPrev = value;
                _dxPrev = 0f;
            }

            public void Clear()
            {
                _initialized = false;
                _xPrev = 0f;
                _dxPrev = 0f;
            }

            public float Filter(float x, float dt)
            {
                if (!_initialized)
                {
                    _initialized = true;
                    _xPrev = x;
                    _dxPrev = 0f;
                    return x;
                }

                float safeDt = Mathf.Max(0.002f, dt);
                float dx = (x - _xPrev) / safeDt;
                float aD = ComputeAlpha(safeDt, _dCutoff);
                float dxHat = aD * dx + (1f - aD) * _dxPrev;

                float cutoff = _minCutoff + _beta * Mathf.Abs(dxHat);
                float aX = ComputeAlpha(safeDt, cutoff);
                float xHat = aX * x + (1f - aX) * _xPrev;

                _xPrev = xHat;
                _dxPrev = dxHat;
                return xHat;
            }

            private static float ComputeAlpha(float dt, float cutoff)
            {
                float tau = 1f / (2f * Mathf.PI * Mathf.Max(0.01f, cutoff));
                return 1f / (1f + tau / dt);
            }
        }

        private struct HandTrackerState
        {
            public bool HasPrev;
            public bool Active;
            public float PrevX;
            public float PrevY;
            public float PrevArea;
            public float PrevExt;
            public float PrevExtVel;
            public float RefractoryTimer;
            public float RecoilGuardTimer;
            public Vector2 LastStrikeDir;
            public float TrackedScreenX; // 0..1
            public float TrackedScreenY; // 0..1
            public float CurrentArea;
        }

        private static readonly string[] VirtualCameraKeywords =
        {
            "virtual", "lsvcam", "obs ", "bytecast", "nvidia broadcast",
            "snap camera", "manycam", "splitcam", "xsplit", "e2esoft", "camtwist"
        };

        private WebCamTexture _webcamTex;
        private Color32[] _webcamRawBuffer;
        private int _webcamSrcW;
        private int _webcamSrcH;
        private readonly System.Collections.Generic.List<string> _physicalWebcamNames =
            new System.Collections.Generic.List<string>(4);
        private bool _forceMouseMirrorMode;

        // Zero-GC 64x48 CV buffers
        private readonly byte[] _currLuma = new byte[TrackPixels];
        private readonly float[] _bgLuma = new float[TrackPixels];
        private readonly float[] _rawFgMask = new float[TrackPixels];
        private readonly float[] _cleanFgMask = new float[TrackPixels];
        private readonly int[] _diffHist = new int[511]; // [-255..+255] histogram median
        private bool _hasBgModel;
        private float _bgMeanLuma;
        private bool _hasSyntheticLumaPreview;

        // Annotated 128x96 PiP overlay texture
        private Texture2D _overlayTex;
        private Color32[] _overlayPixels;
        private float _overlayRedrawAccum;

        // Calibration zero-pose & One-Euro filters
        private float _zeroCenterX = 0.50f;
        private float _zeroCenterY = 0.54f;
        private float _trackedTorsoScreenX = 0.50f;
        private float _trackedTorsoScreenY = 0.54f;
        private float _prevLeanX;

        private readonly OneEuroFilter _leanFilter = new OneEuroFilter(2.6f, 1.25f);
        private readonly OneEuroFilter _crouchFilter = new OneEuroFilter(2.6f, 1.15f);
        private readonly OneEuroFilter _leftHandXFilter = new OneEuroFilter(2.4f, 0.75f);
        private readonly OneEuroFilter _leftHandYFilter = new OneEuroFilter(2.4f, 0.75f);
        private readonly OneEuroFilter _leftExtFilter = new OneEuroFilter(2.6f, 0.85f);
        private readonly OneEuroFilter _rightHandXFilter = new OneEuroFilter(2.4f, 0.75f);
        private readonly OneEuroFilter _rightHandYFilter = new OneEuroFilter(2.4f, 0.75f);
        private readonly OneEuroFilter _rightExtFilter = new OneEuroFilter(2.6f, 0.85f);

        private HandTrackerState _leftHand;
        private HandTrackerState _rightHand;

        private bool _fallbackNextRightHand;
        private float _lastStrikeFlashTimer;
        private int _lastStrikeSide; // -1 left, +1 right, 0 none
        private Vector2 _lastStrikeArrowDir = Vector2.up;
        private float _syntheticTestLockTimer;
        private Coroutine _deferredWebcamCoroutine;

        private void Awake()
        {
            Instance = this;
            RefreshWebcamCount();
        }

        private void OnDestroy()
        {
            StopWebcamInternal();
            if (_overlayTex != null)
            {
                if (Application.isPlaying) Destroy(_overlayTex);
                else DestroyImmediate(_overlayTex);
                _overlayTex = null;
            }
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            if (enableF9Hotkey && WasF9Pressed())
            {
                ToggleShadowMode();
            }

            if (_syntheticTestLockTimer > 0f)
            {
                _syntheticTestLockTimer = Mathf.Max(0f, _syntheticTestLockTimer - dt);
                return;
            }

            if (!IsActive) return;

            AdvanceTimers(dt);

            ShadowPoseFrame frame;
            if (IsUsingPhysicalWebcam && _webcamTex != null && _webcamTex.isPlaying)
            {
                if (!SamplePhysicalWebcamFrame(dt, out frame))
                {
                    return;
                }
            }
            else
            {
                frame = SampleMouseShadowFallback(dt);
                _overlayRedrawAccum += dt;
                if (_overlayRedrawAccum >= 1f / 30f)
                {
                    _overlayRedrawAccum = 0f;
                    RedrawOverlayTexture(useWebcamRgb: false, useSyntheticLuma: false);
                }
            }

            EmitShadowPoseFrame(frame);
        }

        public void ToggleShadowMode()
        {
            SetShadowModeActive(!IsActive);
        }

        public void SetShadowModeActive(bool active)
        {
            if (IsActive == active) return;

            IsActive = active;
            ResetTrackingStateInternal();

            if (active)
            {
                EnsureOverlayTexture();
                TryStartPhysicalWebcam(SelectedWebcamIndex);
                UpdateStatusText();
                RedrawOverlayTexture(useWebcamRgb: false, useSyntheticLuma: false);
                LastTriggeredMoveLabel = "Đang đồng bộ dáng HLV...";
                LastDetectedGestureName = "Đứng thủ trung tâm";
            }
            else
            {
                StopWebcamInternal();
                StatusText = "SHADOW MODE TẮT — Nhấn [F9] để bật";
                var neutral = BuildNeutralFrame(isActive: false);
                LastShadowFrame = neutral;
                CombatEvents.RaiseShadowPoseFrameUpdated(neutral);
                OnShadowPoseFrameSampled?.Invoke(neutral);
                OnShadowPoseSampled?.Invoke(0f, 0f, false, null);
            }

            CombatEvents.RaiseShadowModeStateChanged(IsActive, StatusText);
        }

        /// <summary>
        /// Cycles cleanly across real physical webcams + Mouse-Mirror mode (skipping inactive OS virtual camera
        /// registry stubs such as LSVCam / ByteCast / OBS Virtual Camera that fail MediaFoundation open) and
        /// defers camera reopen by 2 frames so Windows releases handles with 0 console errors.
        /// </summary>
        public void CycleWebcam()
        {
            RefreshWebcamCount();
            if (_physicalWebcamNames.Count == 0)
            {
                _forceMouseMirrorMode = true;
                StopWebcamInternal();
                StatusText = "SHADOW MOUSE-MIRROR (Không có Webcam vật lý — Di chuột né, Click đấm!)";
                LastDetectedGestureName = "Chế độ Chuột (Mouse-Mirror)";
                CombatEvents.RaiseShadowModeStateChanged(IsActive, StatusText);
                return;
            }

            // Cycle order: PhysicalCam[0] -> ... -> PhysicalCam[N-1] -> Mouse-Mirror -> PhysicalCam[0]
            int totalSlots = _physicalWebcamNames.Count + 1;
            int currentSlot = _forceMouseMirrorMode
                ? _physicalWebcamNames.Count
                : Mathf.Clamp(SelectedWebcamIndex, 0, _physicalWebcamNames.Count - 1);
            int nextSlot = (currentSlot + 1) % totalSlots;

            if (nextSlot >= _physicalWebcamNames.Count)
            {
                _forceMouseMirrorMode = true;
                StopWebcamInternal();
                ResetBackgroundModel();
                StatusText = "SHADOW MOUSE-MIRROR (Chế độ Chuột — Bấm < Cam > để bật Webcam)";
                LastDetectedGestureName = "Chế độ Chuột (Mouse-Mirror)";
                CombatEvents.RaiseShadowModeStateChanged(IsActive, StatusText);
                return;
            }

            _forceMouseMirrorMode = false;
            SelectedWebcamIndex = nextSlot;
            if (IsActive)
            {
                if (IsUsingPhysicalWebcam && _webcamTex != null && _webcamTex.isPlaying &&
                    string.Equals(ActiveCameraName, _physicalWebcamNames[SelectedWebcamIndex], StringComparison.OrdinalIgnoreCase))
                {
                    ResetBackgroundModel();
                    UpdateStatusText();
                    CombatEvents.RaiseShadowModeStateChanged(IsActive, StatusText);
                    return;
                }

                StopWebcamInternal();
                ResetBackgroundModel();
                StartWebcamDeferred(SelectedWebcamIndex);
            }
        }

        private void StartWebcamDeferred(int deviceIndex)
        {
            if (_deferredWebcamCoroutine != null)
            {
                StopCoroutine(_deferredWebcamCoroutine);
                _deferredWebcamCoroutine = null;
            }
            if (isActiveAndEnabled && gameObject.activeInHierarchy)
            {
                _deferredWebcamCoroutine = StartCoroutine(StartWebcamNextFrameCoroutine(deviceIndex));
            }
            else
            {
                TryStartPhysicalWebcam(deviceIndex);
                UpdateStatusText();
                CombatEvents.RaiseShadowModeStateChanged(IsActive, StatusText);
            }
        }

        private System.Collections.IEnumerator StartWebcamNextFrameCoroutine(int deviceIndex)
        {
            // Yield 2 full frames so Unity finalizes Destroy(_webcamTex) and Windows MediaFoundation releases the device handle cleanly
            yield return null;
            yield return null;
            _deferredWebcamCoroutine = null;
            if (!IsActive || (IsUsingPhysicalWebcam && _webcamTex != null && _webcamTex.isPlaying)) yield break;

            TryStartPhysicalWebcam(deviceIndex);
            UpdateStatusText();
            CombatEvents.RaiseShadowModeStateChanged(IsActive, StatusText);
        }

        /// <summary>
        /// Captures the coach's current head/torso centroid as exact neutral Lean=0, Crouch=0 pose.
        /// </summary>
        public void CalibrateZeroPose()
        {
            _zeroCenterX = Mathf.Clamp(_trackedTorsoScreenX, 0.25f, 0.75f);
            _zeroCenterY = Mathf.Clamp(_trackedTorsoScreenY, 0.28f, 0.78f);
            _leanFilter.Reset(0f);
            _crouchFilter.Reset(0f);
            CurrentLeanX = 0f;
            CurrentCrouch01 = 0f;
            LastDetectedGestureName = "Đã căn giữa tư thế 0";
            LastTriggeredMoveLabel = "Căn giữa tư thế chuẩn!";
        }

        /// <summary>
        /// Re-learns the 64x48 adaptive background luma model from scratch on the next frame.
        /// </summary>
        public void ResetBackgroundModel()
        {
            _hasBgModel = false;
            _leftHand.HasPrev = false;
            _rightHand.HasPrev = false;
            LastDetectedGestureName = "Đang học lại nền phòng...";
            LastTriggeredMoveLabel = "Đã làm mới nền phòng CV";
        }

        /// <summary>
        /// Sets punch & tracking sensitivity multiplier (0.5x .. 2.0x).
        /// </summary>
        public void SetSensitivity(float value)
        {
            sensitivity = Mathf.Clamp(value, 0.5f, 2.0f);
        }

        /// <summary>
        /// Backwards-compatible Wave 5 QA / Verifier entrypoint to inject a Shadow Mode pose directly.
        /// </summary>
        public void SimulateShadowPoseForTest(float leanX, float crouch01, bool highGuard, AttackType? strike = null)
        {
            if (!IsActive) SetShadowModeActive(true);

            CurrentLeanX = Mathf.Clamp(leanX, -1f, 1f);
            CurrentCrouch01 = Mathf.Clamp01(crouch01);
            CurrentHighGuard = highGuard;
            LeftZoneMotion01 = strike == AttackType.LeftJab || strike == AttackType.LeftHook ? 0.92f : 0.14f;
            RightZoneMotion01 = strike == AttackType.RightCross || strike == AttackType.Uppercut ? 0.92f : 0.14f;
            CenterGuardZone01 = highGuard ? 0.90f : 0.14f;

            Vector2 leftNorm = new Vector2(highGuard ? -0.22f : (strike == AttackType.LeftJab || strike == AttackType.LeftHook ? -0.88f : -0.42f), highGuard ? 0.80f : 0.56f);
            Vector2 rightNorm = new Vector2(highGuard ? 0.22f : (strike == AttackType.RightCross || strike == AttackType.Uppercut ? 0.88f : 0.42f), strike == AttackType.Uppercut ? 0.86f : (highGuard ? 0.80f : 0.56f));
            float leftExt = strike == AttackType.LeftJab || strike == AttackType.LeftHook ? 0.94f : 0.18f;
            float rightExt = strike == AttackType.RightCross || strike == AttackType.RightHook || strike == AttackType.Uppercut ? 0.94f : 0.18f;

            _trackedTorsoScreenX = 0.5f + CurrentLeanX * 0.24f;
            _trackedTorsoScreenY = 0.56f - CurrentCrouch01 * 0.20f;
            _leftHand.TrackedScreenX = Mathf.Clamp01(0.5f + leftNorm.x * 0.45f);
            _leftHand.TrackedScreenY = Mathf.Clamp01(leftNorm.y);
            _rightHand.TrackedScreenX = Mathf.Clamp01(0.5f + rightNorm.x * 0.45f);
            _rightHand.TrackedScreenY = Mathf.Clamp01(rightNorm.y);

            if (strike.HasValue)
            {
                _lastStrikeSide = (strike.Value == AttackType.LeftJab || strike.Value == AttackType.LeftHook) ? -1 : 1;
                _lastStrikeArrowDir = ComputeStrikeArrowDir(strike.Value);
                _lastStrikeFlashTimer = 0.45f;
            }

            var frame = new ShadowPoseFrame
            {
                IsActive = true,
                LeanX = CurrentLeanX,
                Crouch01 = CurrentCrouch01,
                HighGuard = CurrentHighGuard,
                HasContinuousHands = true,
                LeftHandNorm = leftNorm,
                RightHandNorm = rightNorm,
                LeftHandExtension01 = leftExt,
                RightHandExtension01 = rightExt,
                HasStrikeTrigger = strike.HasValue,
                TriggeredStrike = strike ?? AttackType.LeftJab,
                HasGuardTrigger = highGuard,
                TriggeredGuard = highGuard ? GuardState.HighGuard : GuardState.None,
                Confidence01 = 0.96f
            };

            RedrawOverlayTexture(useWebcamRgb: false, useSyntheticLuma: false);
            EmitShadowPoseFrame(frame);
        }

        /// <summary>
        /// Wave 11 Deterministic CV Test Hook: runs a raw 64x48 grayscale luma frame through the EXACT
        /// adaptive background subtraction, histogram-median global brightness normalization, 3x3 box denoising,
        /// One-Euro continuous hand/head tracking, directional punch classifier, and 0.28s refractory recoil lock!
        /// </summary>
        public ShadowPoseFrame ProcessSyntheticLumaFrameForTest(byte[] gray64x48, float dt)
        {
            if (gray64x48 == null || gray64x48.Length != TrackPixels)
            {
                return BuildNeutralFrame(IsActive);
            }

            if (!IsActive)
            {
                IsActive = true;
                EnsureOverlayTexture();
                StatusText = "SHADOW CV SYNTHETIC STREAM (64x48)";
                CombatEvents.RaiseShadowModeStateChanged(true, StatusText);
            }

            _syntheticTestLockTimer = 0.25f;
            float safeDt = Mathf.Clamp(dt, 0.004f, 0.25f);
            AdvanceTimers(safeDt);

            Array.Copy(gray64x48, _currLuma, TrackPixels);
            _hasSyntheticLumaPreview = true;

            ShadowPoseFrame frame = AnalyzeLumaGridCore(safeDt);
            RedrawOverlayTexture(useWebcamRgb: false, useSyntheticLuma: true);
            EmitShadowPoseFrame(frame);
            return frame;
        }

        // =====================================================================
        // WAVE 11 CORE 64x48 CV PIPELINE (ADAPTIVE BG + BRIGHTNESS NORM + 3x3 DENOISE + ONE-EURO + RECOIL LOCK)
        // =====================================================================

        private ShadowPoseFrame AnalyzeLumaGridCore(float dt)
        {
            // 1. Compute global frame mean luma
            long sumLuma = 0;
            for (int i = 0; i < TrackPixels; i++) sumLuma += _currLuma[i];
            float currMean = sumLuma / (float)TrackPixels;

            // Initialize adaptive background model on first frame
            if (!_hasBgModel)
            {
                for (int i = 0; i < TrackPixels; i++) _bgLuma[i] = _currLuma[i];
                _bgMeanLuma = currMean;
                _hasBgModel = true;
                return BuildNeutralFrame(isActive: true);
            }

            // 2. Histogram-Median Global Brightness Shift (deltaMean)
            // Cancels out room light flickers & webcam auto-exposure even when boxer fills 40% of frame!
            Array.Clear(_diffHist, 0, _diffHist.Length);
            for (int i = 0; i < TrackPixels; i++)
            {
                int d = Mathf.Clamp(Mathf.RoundToInt(_currLuma[i] - _bgLuma[i]), -255, 255);
                _diffHist[d + 255]++;
            }

            int halfPixels = TrackPixels >> 1;
            int accum = 0;
            float deltaMedian = 0f;
            for (int b = 0; b < 511; b++)
            {
                accum += _diffHist[b];
                if (accum >= halfPixels)
                {
                    deltaMedian = b - 255;
                    break;
                }
            }

            // 3. Per-pixel normalized foreground mask
            const float rawDiffFloor = 18f;
            for (int i = 0; i < TrackPixels; i++)
            {
                float normDiff = Mathf.Abs((_currLuma[i] - deltaMedian) - _bgLuma[i]);
                _rawFgMask[i] = normDiff > rawDiffFloor ? Mathf.Clamp01((normDiff - rawDiffFloor) / 96f) : 0f;
            }

            // 4. 3x3 Spatial Box Denoising (eliminates isolated single-pixel sensor noise)
            int totalFgCount = 0;
            const float cleanFgCutoff = 0.14f;
            for (int y = 0; y < TrackH; y++)
            {
                int y0 = Mathf.Max(0, y - 1);
                int y1 = Mathf.Min(TrackH - 1, y + 1);
                int row = y * TrackW;
                for (int x = 0; x < TrackW; x++)
                {
                    int x0 = Mathf.Max(0, x - 1);
                    int x1 = Mathf.Min(TrackW - 1, x + 1);

                    float boxSum = 0f;
                    int boxCnt = 0;
                    for (int ny = y0; ny <= y1; ny++)
                    {
                        int nRow = ny * TrackW;
                        for (int nx = x0; nx <= x1; nx++)
                        {
                            boxSum += _rawFgMask[nRow + nx];
                            boxCnt++;
                        }
                    }

                    float avg = boxSum / boxCnt;
                    float cleaned = avg >= cleanFgCutoff ? avg : 0f;
                    _cleanFgMask[row + x] = cleaned;
                    if (cleaned > 0f) totalFgCount++;
                }
            }

            float totalFgFrac = totalFgCount / (float)TrackPixels;

            // Detect and cleanly reject global room-light / auto-exposure jumps!
            if (Mathf.Abs(deltaMedian) >= 16f && totalFgFrac < 0.055f)
            {
                ShadowFalseTriggerRejectCount++;
                for (int i = 0; i < TrackPixels; i++)
                {
                    _bgLuma[i] = Mathf.Clamp(_bgLuma[i] + deltaMedian, 0f, 255f);
                }
                _bgMeanLuma = currMean;
                LastDetectedGestureName = "Lọc chớp sáng (0 lỗi giả)";
                return BuildSteadyCurrentFrame();
            }

            // 5. Adaptive Background Update (alpha = 0.03 on background/still pixels)
            float bgSumAfter = 0f;
            float globalShiftAlpha = Mathf.Abs(deltaMedian) >= 4f ? 0.25f : 0f;
            for (int i = 0; i < TrackPixels; i++)
            {
                if (_cleanFgMask[i] <= 0.001f)
                {
                    float a = totalFgFrac < 0.02f ? BgAdaptAlpha * 1.4f : BgAdaptAlpha;
                    _bgLuma[i] = Mathf.Lerp(_bgLuma[i], _currLuma[i], Mathf.Max(a, globalShiftAlpha));
                }
                else if (globalShiftAlpha > 0f)
                {
                    _bgLuma[i] = Mathf.Clamp(_bgLuma[i] + deltaMedian * globalShiftAlpha, 0f, 255f);
                }
                bgSumAfter += _bgLuma[i];
            }
            _bgMeanLuma = bgSumAfter / TrackPixels;

            // 6. Regional Foreground Cluster Extraction: Head/Torso Center, Left Hand, Right Hand, High-Guard Zone
            float torsoW = 0f, torsoX = 0f, torsoY = 0f;
            int leftFgPx = 0, leftZonePx = 0;
            float leftW = 0f, leftX = 0f, leftY = 0f, leftMaxReach = 0f;
            int rightFgPx = 0, rightZonePx = 0;
            float rightW = 0f, rightX = 0f, rightY = 0f, rightMaxReach = 0f;
            int guardFgPx = 0, guardZonePx = 0;

            for (int y = 0; y < TrackH; y++)
            {
                float ny = y / (float)(TrackH - 1); // 0 bottom .. 1 top
                int row = y * TrackW;
                for (int x = 0; x < TrackW; x++)
                {
                    float nx = x / (float)(TrackW - 1); // 0 left .. 1 right
                    float fg = _cleanFgMask[row + x];

                    // Center Head/Torso band (widened to [0.18..0.82] so full-body lateral leans track cleanly)
                    if (nx >= 0.18f && nx <= 0.82f && ny >= 0.16f && ny <= 0.94f && fg > 0f)
                    {
                        torsoW += fg;
                        torsoX += nx * fg;
                        torsoY += ny * fg;
                    }

                    // Left Hand Quadrant
                    if (nx < 0.45f && ny >= 0.12f && ny <= 0.96f)
                    {
                        leftZonePx++;
                        if (fg > 0f)
                        {
                            leftFgPx++;
                            float reach = Mathf.Clamp01((0.45f - nx) / 0.45f);
                            float weight = fg * (0.65f + reach * 0.75f);
                            leftW += weight;
                            leftX += nx * weight;
                            leftY += ny * weight;
                            if (reach > leftMaxReach) leftMaxReach = reach;
                        }
                    }

                    // Right Hand Quadrant
                    if (nx > 0.55f && ny >= 0.12f && ny <= 0.96f)
                    {
                        rightZonePx++;
                        if (fg > 0f)
                        {
                            rightFgPx++;
                            float reach = Mathf.Clamp01((nx - 0.55f) / 0.45f);
                            float weight = fg * (0.65f + reach * 0.75f);
                            rightW += weight;
                            rightX += nx * weight;
                            rightY += ny * weight;
                            if (reach > rightMaxReach) rightMaxReach = reach;
                        }
                    }

                    // Center High-Guard Zone (both gloves raised in front of head)
                    if (nx >= 0.30f && nx <= 0.70f && ny >= 0.58f && ny <= 0.94f)
                    {
                        guardZonePx++;
                        if (fg > 0f) guardFgPx++;
                    }
                }
            }

            // 7. One-Euro Smoothed Head/Torso LeanX & Crouch01
            if (torsoW > 2.0f)
            {
                _trackedTorsoScreenX = torsoX / torsoW;
                _trackedTorsoScreenY = torsoY / torsoW;

                float rawLean = Mathf.Clamp((_trackedTorsoScreenX - _zeroCenterX) * 4.2f, -1f, 1f);
                float rawCrouch = Mathf.Clamp01((_zeroCenterY - _trackedTorsoScreenY) * 3.8f);
                CurrentLeanX = Mathf.Clamp(_leanFilter.Filter(rawLean, dt), -1f, 1f);
                CurrentCrouch01 = Mathf.Clamp01(_crouchFilter.Filter(rawCrouch, dt));
            }
            else
            {
                CurrentLeanX = Mathf.Clamp(_leanFilter.Filter(0f, dt), -1f, 1f);
                CurrentCrouch01 = Mathf.Clamp01(_crouchFilter.Filter(0f, dt));
            }

            float leanVel = (CurrentLeanX - _prevLeanX) / Mathf.Max(0.004f, dt);
            _prevLeanX = CurrentLeanX;

            // 8. Continuous Left & Right Hand Tracking + Directional Punch Classifier & Recoil Lock
            float leftAreaFrac = leftZonePx > 0 ? leftFgPx / (float)leftZonePx : 0f;
            float rightAreaFrac = rightZonePx > 0 ? rightFgPx / (float)rightZonePx : 0f;
            float guardAreaFrac = guardZonePx > 0 ? guardFgPx / (float)guardZonePx : 0f;

            bool leftClusterValid = leftAreaFrac >= MinHandClusterAreaFrac && leftW > 0.25f;
            bool rightClusterValid = rightAreaFrac >= MinHandClusterAreaFrac && rightW > 0.25f;

            AttackType? leftStrike = UpdateHandAndClassifyStrike(
                ref _leftHand, isLeft: true, leftClusterValid,
                leftClusterValid ? (leftX / leftW) : 0.30f,
                leftClusterValid ? (leftY / leftW) : 0.54f,
                leftAreaFrac, leftMaxReach, dt,
                out Vector2 rawLeftNorm, out float rawLeftExt, out float leftMotion01);

            AttackType? rightStrike = UpdateHandAndClassifyStrike(
                ref _rightHand, isLeft: false, rightClusterValid,
                rightClusterValid ? (rightX / rightW) : 0.70f,
                rightClusterValid ? (rightY / rightW) : 0.54f,
                rightAreaFrac, rightMaxReach, dt,
                out Vector2 rawRightNorm, out float rawRightExt, out float rightMotion01);

            Vector2 smoothLeftNorm = new Vector2(
                Mathf.Clamp(_leftHandXFilter.Filter(rawLeftNorm.x, dt), -1f, 0f),
                Mathf.Clamp01(_leftHandYFilter.Filter(rawLeftNorm.y, dt)));
            Vector2 smoothRightNorm = new Vector2(
                Mathf.Clamp(_rightHandXFilter.Filter(rawRightNorm.x, dt), 0f, 1f),
                Mathf.Clamp01(_rightHandYFilter.Filter(rawRightNorm.y, dt)));
            float smoothLeftExt = Mathf.Clamp01(_leftExtFilter.Filter(rawLeftExt, dt));
            float smoothRightExt = Mathf.Clamp01(_rightExtFilter.Filter(rawRightExt, dt));

            LeftZoneMotion01 = Mathf.Lerp(LeftZoneMotion01, leftMotion01, Mathf.Clamp01(dt * 18f));
            RightZoneMotion01 = Mathf.Lerp(RightZoneMotion01, rightMotion01, Mathf.Clamp01(dt * 18f));
            CenterGuardZone01 = Mathf.Lerp(CenterGuardZone01, Mathf.Clamp01(guardAreaFrac * 3.8f), Mathf.Clamp01(dt * 14f));

            // Pick stronger strike if both triggered simultaneously
            AttackType? chosenStrike = leftStrike ?? rightStrike;
            if (leftStrike.HasValue && rightStrike.HasValue)
            {
                chosenStrike = leftMotion01 >= rightMotion01 ? leftStrike : rightStrike;
            }

            // HighGuard: high-center guard cluster active OR both hands raised high near center (without active strike)
            bool handsRaisedHigh = leftClusterValid && rightClusterValid &&
                                   smoothLeftNorm.y >= 0.64f && smoothRightNorm.y >= 0.64f &&
                                   Mathf.Abs(smoothLeftNorm.x) < 0.72f && Mathf.Abs(smoothRightNorm.x) < 0.72f;
            bool centerGuardActive = guardAreaFrac >= 0.18f;
            CurrentHighGuard = !chosenStrike.HasValue && (centerGuardActive || handsRaisedHigh);

            if (chosenStrike.HasValue)
            {
                LastDetectedGestureName = FormatStrikeLabel(chosenStrike.Value);
            }
            else if (CurrentHighGuard)
            {
                LastDetectedGestureName = "Thủ Cao (High Guard)";
            }
            else if (Mathf.Abs(leanVel) > 2.1f && Mathf.Abs(CurrentLeanX) > 0.45f)
            {
                LastDetectedGestureName = CurrentLeanX < 0f ? "Né Trái (Slip Left)" : "Né Phải (Slip Right)";
            }
            else if (CurrentCrouch01 > 0.45f)
            {
                LastDetectedGestureName = "Cúi Né Thấp (Duck)";
            }

            bool hasContinuous = leftClusterValid || rightClusterValid;
            float confidence = hasContinuous ? Mathf.Clamp01(0.65f + (leftAreaFrac + rightAreaFrac) * 1.4f) : 0.45f;

            return new ShadowPoseFrame
            {
                IsActive = true,
                LeanX = CurrentLeanX,
                Crouch01 = CurrentCrouch01,
                HighGuard = CurrentHighGuard,
                HasContinuousHands = hasContinuous,
                LeftHandNorm = smoothLeftNorm,
                RightHandNorm = smoothRightNorm,
                LeftHandExtension01 = smoothLeftExt,
                RightHandExtension01 = smoothRightExt,
                HasStrikeTrigger = chosenStrike.HasValue,
                TriggeredStrike = chosenStrike ?? AttackType.LeftJab,
                HasGuardTrigger = CurrentHighGuard,
                TriggeredGuard = CurrentHighGuard ? GuardState.HighGuard : GuardState.None,
                Confidence01 = confidence
            };
        }

        private AttackType? UpdateHandAndClassifyStrike(
            ref HandTrackerState state,
            bool isLeft,
            bool clusterValid,
            float screenX,
            float screenY,
            float areaFrac,
            float maxReach,
            float dt,
            out Vector2 normHand,
            out float extension01,
            out float motion01)
        {
            state.Active = clusterValid;
            state.CurrentArea = areaFrac;

            if (!clusterValid)
            {
                state.HasPrev = false;
                normHand = isLeft ? new Vector2(-0.34f, 0.54f) : new Vector2(0.34f, 0.54f);
                extension01 = 0.12f;
                motion01 = 0f;
                return null;
            }

            state.TrackedScreenX = screenX;
            state.TrackedScreenY = screenY;

            // Normalized coordinates: Left X in [-1..0], Right X in [0..+1], Y in [0..1]
            float normX = isLeft
                ? -Mathf.Clamp01((0.46f - screenX) / 0.42f)
                : Mathf.Clamp01((screenX - 0.54f) / 0.42f);
            float normY = Mathf.Clamp01(screenY);
            normHand = new Vector2(normX, normY);

            // Extension combines outward reach + area expansion (fist coming closer to webcam grows in pixel area)
            float areaScore = Mathf.Clamp01((areaFrac - MinHandClusterAreaFrac) / 0.14f);
            extension01 = Mathf.Clamp01(maxReach * 0.62f + areaScore * 0.52f);

            if (!state.HasPrev)
            {
                state.HasPrev = true;
                state.PrevX = screenX;
                state.PrevY = screenY;
                state.PrevArea = areaFrac;
                state.PrevExt = extension01;
                state.PrevExtVel = 0f;
                motion01 = Mathf.Clamp01(areaFrac * 3f);
                return null;
            }

            float safeDt = Mathf.Max(0.004f, dt);
            float vx = (screenX - state.PrevX) / safeDt;
            float vy = (screenY - state.PrevY) / safeDt;
            float areaVel = (areaFrac - state.PrevArea) / safeDt;
            float extVel = (extension01 - state.PrevExt) / safeDt;
            float speed = Mathf.Sqrt(vx * vx + vy * vy);
            float accel = (extVel - state.PrevExtVel) / safeDt;

            state.PrevX = screenX;
            state.PrevY = screenY;
            state.PrevArea = areaFrac;
            state.PrevExt = extension01;
            state.PrevExtVel = extVel;

            motion01 = Mathf.Clamp01(speed * 0.35f + Mathf.Max(0f, extVel) * 0.45f + Mathf.Max(0f, areaVel) * 1.6f);

            // Detect opposite-sign retraction / pulling fist back toward body
            float outwardVx = isLeft ? -vx : vx;
            Vector2 moveDir = speed > 0.05f ? new Vector2(vx / speed, vy / speed) : Vector2.zero;
            float strikeDot = state.RecoilGuardTimer > 0f && state.LastStrikeDir.sqrMagnitude > 0.01f
                ? Vector2.Dot(moveDir, state.LastStrikeDir)
                : 0f;

            bool isRetracting = extVel < -0.30f || areaVel < -0.06f ||
                                (state.RecoilGuardTimer > 0f && (strikeDot < -0.15f || outwardVx < -0.35f));

            // Significant movement happening during refractory lock or recoil retraction -> block phantom 2nd punch!
            float rawMotionImpulse = speed * 0.42f + Mathf.Abs(extVel) * 0.55f + Mathf.Abs(areaVel) * 1.8f;
            float threshold = BasePunchDriveThreshold / Mathf.Clamp(sensitivity, 0.5f, 2.0f);

            if (state.RefractoryTimer > 0f || (state.RecoilGuardTimer > 0f && isRetracting))
            {
                if (rawMotionImpulse >= threshold * 0.65f)
                {
                    ShadowRecoilBlockedCount++;
                    LastDetectedGestureName = "Khóa giật lùi (Chặn đấm kép)";
                }
                return null;
            }

            if (isRetracting)
            {
                return null;
            }

            // Forward / upward / hook strike drive score (requires positive expansion or strong directional thrust)
            float forwardDrive =
                Mathf.Max(0f, extVel) * 0.60f +
                Mathf.Max(0f, areaVel) * 2.10f +
                Mathf.Max(0f, outwardVx) * 0.40f +
                Mathf.Max(0f, vy) * 0.35f +
                Mathf.Max(0f, accel) * 0.025f;

            // Also capture inward lateral hook sweeps with strong horizontal speed + solid cluster area
            float hookSweepDrive = (Mathf.Abs(vx) > 1.2f && areaFrac >= 0.048f) ? Mathf.Abs(vx) * 0.55f : 0f;
            float punchDrive = Mathf.Max(forwardDrive, hookSweepDrive);

            if (punchDrive < threshold)
            {
                return null;
            }

            // Classify strike direction cleanly
            AttackType strike;
            if (vy > 1.10f && vy > Mathf.Abs(vx) * 1.15f)
            {
                strike = AttackType.Uppercut;
            }
            else if (Mathf.Abs(vx) > 1.25f && Mathf.Abs(vx) > Mathf.Abs(vy) * 1.25f &&
                     ((isLeft && vx > 0.65f) || (!isLeft && vx < -0.65f)))
            {
                strike = isLeft ? AttackType.LeftHook : AttackType.RightHook;
            }
            else
            {
                strike = isLeft ? AttackType.LeftJab : AttackType.RightCross;
            }

            // Engage 0.28s per-hand refractory lock & 0.58s directional recoil guard!
            state.RefractoryTimer = RefractoryLockSeconds;
            state.RecoilGuardTimer = RecoilGuardWindowSeconds;
            state.LastStrikeDir = moveDir.sqrMagnitude > 0.01f
                ? moveDir
                : new Vector2(isLeft ? -1f : 1f, strike == AttackType.Uppercut ? 1f : 0.2f).normalized;

            _lastStrikeSide = isLeft ? -1 : 1;
            _lastStrikeArrowDir = state.LastStrikeDir;
            _lastStrikeFlashTimer = 0.38f;
            return strike;
        }

        // =====================================================================
        // PHYSICAL WEBCAM CAPTURE
        // =====================================================================

        private static bool IsLikelyVirtualCamera(string deviceName)
        {
            if (string.IsNullOrWhiteSpace(deviceName)) return true;
            string lower = deviceName.ToLowerInvariant();
            for (int i = 0; i < VirtualCameraKeywords.Length; i++)
            {
                if (lower.Contains(VirtualCameraKeywords[i])) return true;
            }
            return false;
        }

        private void RefreshWebcamCount()
        {
            _physicalWebcamNames.Clear();
            try
            {
                WebCamDevice[] devices = WebCamTexture.devices;
                if (devices != null)
                {
                    for (int i = 0; i < devices.Length; i++)
                    {
                        if (!IsLikelyVirtualCamera(devices[i].name))
                        {
                            _physicalWebcamNames.Add(devices[i].name);
                        }
                    }
                }
                AvailableWebcamCount = _physicalWebcamNames.Count;
            }
            catch (Exception)
            {
                AvailableWebcamCount = 0;
            }
        }

        private void TryStartPhysicalWebcam(int preferredIdx)
        {
            IsUsingPhysicalWebcam = false;
            ActiveCameraName = string.Empty;
            if (_forceMouseMirrorMode) return;

            try
            {
                RefreshWebcamCount();
                if (_physicalWebcamNames.Count == 0) return;

                int chosenIdx = Mathf.Clamp(preferredIdx, 0, _physicalWebcamNames.Count - 1);
                SelectedWebcamIndex = chosenIdx;
                ActiveCameraName = _physicalWebcamNames[chosenIdx];
                _webcamTex = new WebCamTexture(ActiveCameraName, 320, 240, 30);
                _webcamTex.Play();

                if (_webcamTex.isPlaying)
                {
                    IsUsingPhysicalWebcam = true;
                }
                else
                {
                    StopWebcamInternal();
                }
            }
            catch (Exception)
            {
                StopWebcamInternal();
            }
        }

        private void StopWebcamInternal()
        {
            if (_deferredWebcamCoroutine != null)
            {
                StopCoroutine(_deferredWebcamCoroutine);
                _deferredWebcamCoroutine = null;
            }
            IsUsingPhysicalWebcam = false;
            if (_webcamTex != null)
            {
                try
                {
                    if (_webcamTex.isPlaying) _webcamTex.Stop();
                }
                catch (Exception)
                {
                    // Safe teardown
                }

                if (Application.isPlaying) Destroy(_webcamTex);
                else DestroyImmediate(_webcamTex);
                _webcamTex = null;
            }
            _webcamRawBuffer = null;
            _webcamSrcW = 0;
            _webcamSrcH = 0;
            _hasBgModel = false;
        }

        private bool SamplePhysicalWebcamFrame(float dt, out ShadowPoseFrame frame)
        {
            frame = default;
            if (_webcamTex == null || !_webcamTex.didUpdateThisFrame) return false;

            int srcW = _webcamTex.width;
            int srcH = _webcamTex.height;
            if (srcW < 32 || srcH < 24) return false;

            int needed = srcW * srcH;
            if (_webcamRawBuffer == null || _webcamRawBuffer.Length != needed)
            {
                _webcamRawBuffer = new Color32[needed];
            }
            _webcamSrcW = srcW;
            _webcamSrcH = srcH;

            try
            {
                _webcamTex.GetPixels32(_webcamRawBuffer);
            }
            catch (Exception)
            {
                StopWebcamInternal();
                StatusText = "SHADOW MOUSE-MIRROR (Webcam ngắt kết nối — chuyển sang Chuột)";
                CombatEvents.RaiseShadowModeStateChanged(IsActive, StatusText);
                return false;
            }

            // Downsample horizontally mirrored into 64x48 luma grid
            for (int y = 0; y < TrackH; y++)
            {
                int sy = (y * srcH) / TrackH;
                int srcRow = sy * srcW;
                int dstRow = y * TrackW;
                for (int x = 0; x < TrackW; x++)
                {
                    int sx = srcW - 1 - ((x * srcW) / TrackW);
                    Color32 c = _webcamRawBuffer[srcRow + sx];
                    _currLuma[dstRow + x] = (byte)((c.r * 77 + c.g * 150 + c.b * 29) >> 8);
                }
            }

            _hasSyntheticLumaPreview = false;
            frame = AnalyzeLumaGridCore(dt);
            RedrawOverlayTexture(useWebcamRgb: true, useSyntheticLuma: false);
            return true;
        }

        // =====================================================================
        // MOUSE / CURSOR SHADOW-MIRROR FALLBACK (ZERO WEBCAM REQUIRED)
        // =====================================================================

        private ShadowPoseFrame SampleMouseShadowFallback(float dt)
        {
            Vector2 screenPos = ReadPointerPosition();
            float nx = Screen.width > 1 ? Mathf.Clamp01(screenPos.x / Screen.width) : 0.5f;
            float ny = Screen.height > 1 ? Mathf.Clamp01(screenPos.y / Screen.height) : 0.5f;

            float targetLean = Mathf.Clamp((nx - 0.5f) * 2.1f * sensitivity, -1f, 1f);
            float targetCrouch = Mathf.Clamp01((0.46f - ny) * 2.4f * sensitivity);

            CurrentLeanX = Mathf.Clamp(_leanFilter.Filter(targetLean, dt), -1f, 1f);
            CurrentCrouch01 = Mathf.Clamp01(_crouchFilter.Filter(targetCrouch, dt));

            _trackedTorsoScreenX = 0.5f + CurrentLeanX * 0.24f;
            _trackedTorsoScreenY = 0.54f - CurrentCrouch01 * 0.22f;

            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            bool rmbHeld = IsPointerButtonHeld(1);
            bool lmbPressed = !pointerOverUi && WasPointerButtonPressed(0);
            bool shiftHeld = IsShiftHeld();

            CurrentHighGuard = (!pointerOverUi && rmbHeld) || shiftHeld;
            CenterGuardZone01 = Mathf.Lerp(CenterGuardZone01, CurrentHighGuard ? 0.90f : 0.12f, Mathf.Clamp01(dt * 14f));
            LeftZoneMotion01 = Mathf.MoveTowards(LeftZoneMotion01, CurrentLeanX < -0.25f ? Mathf.Abs(CurrentLeanX) * 0.5f : 0.08f, dt * 3.5f);
            RightZoneMotion01 = Mathf.MoveTowards(RightZoneMotion01, CurrentLeanX > 0.25f ? Mathf.Abs(CurrentLeanX) * 0.5f : 0.08f, dt * 3.5f);

            AttackType? strike = null;
            if (lmbPressed && _leftHand.RefractoryTimer <= 0f && _rightHand.RefractoryTimer <= 0f)
            {
                if (CurrentCrouch01 > 0.42f)
                {
                    strike = AttackType.Uppercut;
                    _rightHand.RefractoryTimer = RefractoryLockSeconds;
                    RightZoneMotion01 = 1f;
                    _lastStrikeSide = 1;
                }
                else if (!_fallbackNextRightHand)
                {
                    strike = CurrentLeanX < -0.35f ? AttackType.LeftHook : AttackType.LeftJab;
                    _leftHand.RefractoryTimer = RefractoryLockSeconds;
                    LeftZoneMotion01 = 1f;
                    _lastStrikeSide = -1;
                }
                else
                {
                    strike = CurrentLeanX > 0.35f ? AttackType.RightHook : AttackType.RightCross;
                    _rightHand.RefractoryTimer = RefractoryLockSeconds;
                    RightZoneMotion01 = 1f;
                    _lastStrikeSide = 1;
                }

                _fallbackNextRightHand = !_fallbackNextRightHand;
                _lastStrikeArrowDir = ComputeStrikeArrowDir(strike.Value);
                _lastStrikeFlashTimer = 0.36f;
                LastDetectedGestureName = FormatStrikeLabel(strike.Value);
            }
            else if (CurrentHighGuard)
            {
                LastDetectedGestureName = "Thủ Cao (High Guard)";
            }

            float leftExt = _lastStrikeFlashTimer > 0f && _lastStrikeSide < 0 ? 0.92f : (CurrentHighGuard ? 0.18f : 0.22f);
            float rightExt = _lastStrikeFlashTimer > 0f && _lastStrikeSide > 0 ? 0.92f : (CurrentHighGuard ? 0.18f : 0.22f);

            Vector2 leftNorm = new Vector2(
                CurrentHighGuard ? -0.20f : Mathf.Clamp(-0.42f + CurrentLeanX * 0.22f - leftExt * 0.35f, -1f, 0f),
                CurrentHighGuard ? 0.80f : Mathf.Clamp01(0.56f - CurrentCrouch01 * 0.20f));
            Vector2 rightNorm = new Vector2(
                CurrentHighGuard ? 0.20f : Mathf.Clamp(0.42f + CurrentLeanX * 0.22f + rightExt * 0.35f, 0f, 1f),
                CurrentHighGuard ? 0.80f : Mathf.Clamp01(0.56f - CurrentCrouch01 * 0.20f));

            _leftHand.Active = true;
            _leftHand.TrackedScreenX = Mathf.Clamp01(_trackedTorsoScreenX - (CurrentHighGuard ? 0.10f : 0.22f) - leftExt * 0.12f);
            _leftHand.TrackedScreenY = Mathf.Clamp01(leftNorm.y);
            _rightHand.Active = true;
            _rightHand.TrackedScreenX = Mathf.Clamp01(_trackedTorsoScreenX + (CurrentHighGuard ? 0.10f : 0.22f) + rightExt * 0.12f);
            _rightHand.TrackedScreenY = Mathf.Clamp01(rightNorm.y);

            return new ShadowPoseFrame
            {
                IsActive = true,
                LeanX = CurrentLeanX,
                Crouch01 = CurrentCrouch01,
                HighGuard = CurrentHighGuard,
                HasContinuousHands = true,
                LeftHandNorm = leftNorm,
                RightHandNorm = rightNorm,
                LeftHandExtension01 = leftExt,
                RightHandExtension01 = rightExt,
                HasStrikeTrigger = strike.HasValue,
                TriggeredStrike = strike ?? AttackType.LeftJab,
                HasGuardTrigger = CurrentHighGuard,
                TriggeredGuard = CurrentHighGuard ? GuardState.HighGuard : GuardState.None,
                Confidence01 = 0.90f
            };
        }

        // =====================================================================
        // LIVE ANNOTATED 128x96 PiP OVERLAY RENDERER (WEBCAM + SYNTHETIC + FALLBACK)
        // =====================================================================

        private void EnsureOverlayTexture()
        {
            if (_overlayTex != null) return;
            _overlayTex = new Texture2D(OverlayW, OverlayH, TextureFormat.RGBA32, false)
            {
                name = "SB_ShadowModeOverlay",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _overlayPixels = new Color32[OverlayW * OverlayH];
        }

        private void RedrawOverlayTexture(bool useWebcamRgb, bool useSyntheticLuma)
        {
            EnsureOverlayTexture();

            var bg = new Color32(10, 15, 23, 255);
            var grid = new Color32(24, 38, 56, 255);
            var cyan = new Color32(28, 226, 255, 255);
            var amber = new Color32(248, 174, 38, 255);
            var green = new Color32(46, 232, 146, 255);
            var strikeRed = new Color32(255, 64, 52, 255);
            var strikeGold = new Color32(255, 214, 72, 255);

            if (useWebcamRgb && _webcamRawBuffer != null && _webcamSrcW >= 32 && _webcamSrcH >= 24)
            {
                // Mirrored webcam feed with subtle foreground emphasis
                for (int y = 0; y < OverlayH; y++)
                {
                    int sy = (y * _webcamSrcH) / OverlayH;
                    int srcRow = sy * _webcamSrcW;
                    int dstRow = y * OverlayW;
                    int fgRow = (y >> 1) * TrackW;
                    for (int x = 0; x < OverlayW; x++)
                    {
                        int sx = _webcamSrcW - 1 - ((x * _webcamSrcW) / OverlayW);
                        Color32 c = _webcamRawBuffer[srcRow + sx];
                        float fg = _cleanFgMask[fgRow + (x >> 1)];
                        if (fg > 0.16f)
                        {
                            c.g = (byte)Mathf.Min(255, c.g + 24);
                            c.b = (byte)Mathf.Min(255, c.b + 36);
                        }
                        c.a = 255;
                        _overlayPixels[dstRow + x] = c;
                    }
                }
            }
            else if (useSyntheticLuma && _hasSyntheticLumaPreview)
            {
                for (int y = 0; y < OverlayH; y++)
                {
                    int dstRow = y * OverlayW;
                    int srcRow = (y >> 1) * TrackW;
                    for (int x = 0; x < OverlayW; x++)
                    {
                        int idx = srcRow + (x >> 1);
                        byte l = _currLuma[idx];
                        float fg = _cleanFgMask[idx];
                        byte r = (byte)Mathf.Clamp(l * 0.45f + fg * 60f, 8, 255);
                        byte g = (byte)Mathf.Clamp(l * 0.60f + fg * 110f, 12, 255);
                        byte b = (byte)Mathf.Clamp(l * 0.78f + fg * 135f, 18, 255);
                        _overlayPixels[dstRow + x] = new Color32(r, g, b, 255);
                    }
                }
            }
            else
            {
                for (int i = 0; i < _overlayPixels.Length; i++) _overlayPixels[i] = bg;

                // Subtle tactical grid + stylized torso/head silhouette in Mouse-Mirror mode
                int xL = OverlayW / 3;
                int xR = (OverlayW * 2) / 3;
                int yMid = OverlayH / 2;
                for (int y = 0; y < OverlayH; y++)
                {
                    _overlayPixels[y * OverlayW + xL] = grid;
                    _overlayPixels[y * OverlayW + xR] = grid;
                }
                for (int x = 0; x < OverlayW; x++)
                {
                    _overlayPixels[yMid * OverlayW + x] = grid;
                }

                int scx = Mathf.Clamp(Mathf.RoundToInt(_trackedTorsoScreenX * (OverlayW - 1)), 18, OverlayW - 18);
                int scy = Mathf.Clamp(Mathf.RoundToInt(_trackedTorsoScreenY * (OverlayH - 1)), 18, OverlayH - 22);
                FillRect(scx - 11, scy - 16, scx + 11, scy + 4, new Color32(34, 62, 86, 255));
                FillRect(scx - 6, scy + 7, scx + 6, scy + 18, new Color32(48, 96, 128, 255));
            }

            if (CurrentHighGuard)
            {
                DrawHollowRect(OverlayW / 3, OverlayH / 2 + 4, (OverlayW * 2) / 3, OverlayH - 6, green);
            }

            // 1. Cyan Crosshair on tracked Head/Torso Center
            int tx = Mathf.Clamp(Mathf.RoundToInt(_trackedTorsoScreenX * (OverlayW - 1)), 8, OverlayW - 9);
            int ty = Mathf.Clamp(Mathf.RoundToInt(_trackedTorsoScreenY * (OverlayH - 1)), 8, OverlayH - 9);
            DrawLine(tx - 7, ty, tx + 7, ty, cyan);
            DrawLine(tx, ty - 7, tx, ty + 7, cyan);
            DrawHollowRect(tx - 3, ty - 3, tx + 3, ty + 3, cyan);

            // 2. Amber/Orange boxes & dots on Left & Right Hands
            int lx = Mathf.Clamp(Mathf.RoundToInt(_leftHand.TrackedScreenX * (OverlayW - 1)), 6, OverlayW - 7);
            int ly = Mathf.Clamp(Mathf.RoundToInt(_leftHand.TrackedScreenY * (OverlayH - 1)), 6, OverlayH - 7);
            int rx = Mathf.Clamp(Mathf.RoundToInt(_rightHand.TrackedScreenX * (OverlayW - 1)), 6, OverlayW - 7);
            int ry = Mathf.Clamp(Mathf.RoundToInt(_rightHand.TrackedScreenY * (OverlayH - 1)), 6, OverlayH - 7);

            Color32 leftCol = CurrentHighGuard ? green : (_lastStrikeFlashTimer > 0f && _lastStrikeSide < 0 ? strikeGold : amber);
            Color32 rightCol = CurrentHighGuard ? green : (_lastStrikeFlashTimer > 0f && _lastStrikeSide > 0 ? strikeGold : amber);

            DrawHollowRect(lx - 6, ly - 6, lx + 6, ly + 6, leftCol);
            FillRect(lx - 2, ly - 2, lx + 2, ly + 2, leftCol);

            DrawHollowRect(rx - 6, ry - 6, rx + 6, ry + 6, rightCol);
            FillRect(rx - 2, ry - 2, rx + 2, ry + 2, rightCol);

            // 3. Flashing Red/Gold Directional Vector Arrow when a strike fires!
            if (_lastStrikeFlashTimer > 0f && _lastStrikeSide != 0)
            {
                int ox = _lastStrikeSide < 0 ? lx : rx;
                int oy = _lastStrikeSide < 0 ? ly : ry;
                Vector2 dir = _lastStrikeArrowDir.sqrMagnitude > 0.01f ? _lastStrikeArrowDir.normalized : Vector2.up;
                int ex = Mathf.Clamp(Mathf.RoundToInt(ox + dir.x * 22f), 3, OverlayW - 4);
                int ey = Mathf.Clamp(Mathf.RoundToInt(oy + dir.y * 22f), 3, OverlayH - 4);

                Color32 arrowCol = ((int)(_lastStrikeFlashTimer * 24f) % 2 == 0) ? strikeRed : strikeGold;
                DrawLine(ox, oy, ex, ey, arrowCol);
                DrawLine(ox, Mathf.Clamp(oy + 1, 0, OverlayH - 1), ex, Mathf.Clamp(ey + 1, 0, OverlayH - 1), arrowCol);
                // Arrowhead wings
                Vector2 perp = new Vector2(-dir.y, dir.x);
                int wx1 = Mathf.Clamp(Mathf.RoundToInt(ex - dir.x * 6f + perp.x * 5f), 2, OverlayW - 3);
                int wy1 = Mathf.Clamp(Mathf.RoundToInt(ey - dir.y * 6f + perp.y * 5f), 2, OverlayH - 3);
                int wx2 = Mathf.Clamp(Mathf.RoundToInt(ex - dir.x * 6f - perp.x * 5f), 2, OverlayW - 3);
                int wy2 = Mathf.Clamp(Mathf.RoundToInt(ey - dir.y * 6f - perp.y * 5f), 2, OverlayH - 3);
                DrawLine(ex, ey, wx1, wy1, arrowCol);
                DrawLine(ex, ey, wx2, wy2, arrowCol);
            }

            _overlayTex.SetPixels32(_overlayPixels);
            _overlayTex.Apply(false, false);
        }

        private void FillRect(int x0, int y0, int x1, int y1, Color32 c)
        {
            x0 = Mathf.Clamp(x0, 0, OverlayW - 1);
            x1 = Mathf.Clamp(x1, 0, OverlayW - 1);
            y0 = Mathf.Clamp(y0, 0, OverlayH - 1);
            y1 = Mathf.Clamp(y1, 0, OverlayH - 1);
            for (int y = y0; y <= y1; y++)
            {
                int row = y * OverlayW;
                for (int x = x0; x <= x1; x++) _overlayPixels[row + x] = c;
            }
        }

        private void DrawHollowRect(int x0, int y0, int x1, int y1, Color32 c)
        {
            x0 = Mathf.Clamp(x0, 0, OverlayW - 1);
            x1 = Mathf.Clamp(x1, 0, OverlayW - 1);
            y0 = Mathf.Clamp(y0, 0, OverlayH - 1);
            y1 = Mathf.Clamp(y1, 0, OverlayH - 1);
            for (int x = x0; x <= x1; x++)
            {
                _overlayPixels[y0 * OverlayW + x] = c;
                _overlayPixels[y1 * OverlayW + x] = c;
            }
            for (int y = y0; y <= y1; y++)
            {
                _overlayPixels[y * OverlayW + x0] = c;
                _overlayPixels[y * OverlayW + x1] = c;
            }
        }

        private void DrawLine(int x0, int y0, int x1, int y1, Color32 c)
        {
            int dx = Mathf.Abs(x1 - x0);
            int dy = Mathf.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1;
            int sy = y0 < y1 ? 1 : -1;
            int err = dx - dy;
            while (true)
            {
                if (x0 >= 0 && x0 < OverlayW && y0 >= 0 && y0 < OverlayH)
                {
                    _overlayPixels[y0 * OverlayW + x0] = c;
                }
                if (x0 == x1 && y0 == y1) break;
                int e2 = err << 1;
                if (e2 > -dy) { err -= dy; x0 += sx; }
                if (e2 < dx) { err += dx; y0 += sy; }
            }
        }

        // =====================================================================
        // EVENT DISPATCH & HELPERS
        // =====================================================================

        private void EmitShadowPoseFrame(ShadowPoseFrame frame)
        {
            LastShadowFrame = frame;
            if (frame.HasStrikeTrigger)
            {
                ShadowStrikesTriggeredCount++;
                LastTriggeredMoveLabel = FormatStrikeLabel(frame.TriggeredStrike);
                LastDetectedGestureName = LastTriggeredMoveLabel;
            }

            CombatEvents.RaiseShadowPoseFrameUpdated(frame);
            OnShadowPoseFrameSampled?.Invoke(frame);
            OnShadowPoseSampled?.Invoke(
                frame.LeanX,
                frame.Crouch01,
                frame.HighGuard,
                frame.HasStrikeTrigger ? (AttackType?)frame.TriggeredStrike : null);
        }

        private void AdvanceTimers(float dt)
        {
            if (_leftHand.RefractoryTimer > 0f) _leftHand.RefractoryTimer = Mathf.Max(0f, _leftHand.RefractoryTimer - dt);
            if (_leftHand.RecoilGuardTimer > 0f) _leftHand.RecoilGuardTimer = Mathf.Max(0f, _leftHand.RecoilGuardTimer - dt);
            if (_rightHand.RefractoryTimer > 0f) _rightHand.RefractoryTimer = Mathf.Max(0f, _rightHand.RefractoryTimer - dt);
            if (_rightHand.RecoilGuardTimer > 0f) _rightHand.RecoilGuardTimer = Mathf.Max(0f, _rightHand.RecoilGuardTimer - dt);
            if (_lastStrikeFlashTimer > 0f) _lastStrikeFlashTimer = Mathf.Max(0f, _lastStrikeFlashTimer - dt);
        }

        private void ResetTrackingStateInternal()
        {
            CurrentLeanX = 0f;
            CurrentCrouch01 = 0f;
            CurrentHighGuard = false;
            LeftZoneMotion01 = 0f;
            RightZoneMotion01 = 0f;
            CenterGuardZone01 = 0f;
            _hasBgModel = false;
            _hasSyntheticLumaPreview = false;
            _prevLeanX = 0f;
            _trackedTorsoScreenX = _zeroCenterX;
            _trackedTorsoScreenY = _zeroCenterY;
            _leftHand = new HandTrackerState { TrackedScreenX = 0.28f, TrackedScreenY = 0.54f };
            _rightHand = new HandTrackerState { TrackedScreenX = 0.72f, TrackedScreenY = 0.54f };
            _leanFilter.Clear();
            _crouchFilter.Clear();
            _leftHandXFilter.Clear();
            _leftHandYFilter.Clear();
            _leftExtFilter.Clear();
            _rightHandXFilter.Clear();
            _rightHandYFilter.Clear();
            _rightExtFilter.Clear();
        }

        private void UpdateStatusText()
        {
            if (!IsUsingPhysicalWebcam)
            {
                StatusText = "SHADOW MOUSE-MIRROR (Không có Webcam — Di chuột né, Click đấm!)";
            }
            else
            {
                string shortCam = ActiveCameraName.Length > 20
                    ? ActiveCameraName.Substring(0, 20) + "..."
                    : ActiveCameraName;
                StatusText = $"WEBCAM CV 1:1: {shortCam}";
            }
        }

        private ShadowPoseFrame BuildNeutralFrame(bool isActive)
        {
            return new ShadowPoseFrame
            {
                IsActive = isActive,
                LeanX = 0f,
                Crouch01 = 0f,
                HighGuard = false,
                HasContinuousHands = false,
                LeftHandNorm = new Vector2(-0.35f, 0.54f),
                RightHandNorm = new Vector2(0.35f, 0.54f),
                LeftHandExtension01 = 0.12f,
                RightHandExtension01 = 0.12f,
                HasStrikeTrigger = false,
                TriggeredStrike = AttackType.LeftJab,
                HasGuardTrigger = false,
                TriggeredGuard = GuardState.None,
                Confidence01 = isActive ? 0.50f : 0f
            };
        }

        private ShadowPoseFrame BuildSteadyCurrentFrame()
        {
            return new ShadowPoseFrame
            {
                IsActive = true,
                LeanX = CurrentLeanX,
                Crouch01 = CurrentCrouch01,
                HighGuard = CurrentHighGuard,
                HasContinuousHands = LastShadowFrame.HasContinuousHands,
                LeftHandNorm = LastShadowFrame.LeftHandNorm,
                RightHandNorm = LastShadowFrame.RightHandNorm,
                LeftHandExtension01 = LastShadowFrame.LeftHandExtension01,
                RightHandExtension01 = LastShadowFrame.RightHandExtension01,
                HasStrikeTrigger = false,
                TriggeredStrike = AttackType.LeftJab,
                HasGuardTrigger = CurrentHighGuard,
                TriggeredGuard = CurrentHighGuard ? GuardState.HighGuard : GuardState.None,
                Confidence01 = LastShadowFrame.Confidence01
            };
        }

        private static Vector2 ComputeStrikeArrowDir(AttackType attack)
        {
            switch (attack)
            {
                case AttackType.LeftJab: return new Vector2(-0.92f, 0.35f);
                case AttackType.RightCross: return new Vector2(0.92f, 0.35f);
                case AttackType.LeftHook: return new Vector2(0.88f, 0.25f);
                case AttackType.RightHook: return new Vector2(-0.88f, 0.25f);
                case AttackType.Uppercut: return new Vector2(0.15f, 0.98f);
                default: return Vector2.up;
            }
        }

        private static bool WasF9Pressed()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null) return kb.f9Key.wasPressedThisFrame;
            return Input.GetKeyDown(KeyCode.F9);
        }

        private static bool IsShiftHeld()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null) return kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        }

        private static Vector2 ReadPointerPosition()
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null) return mouse.position.ReadValue();
            return Input.mousePosition;
        }

        private static bool WasPointerButtonPressed(int button)
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null)
            {
                return button == 0 ? mouse.leftButton.wasPressedThisFrame : mouse.rightButton.wasPressedThisFrame;
            }
            return Input.GetMouseButtonDown(button);
        }

        private static bool IsPointerButtonHeld(int button)
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null)
            {
                return button == 0 ? mouse.leftButton.isPressed : mouse.rightButton.isPressed;
            }
            return Input.GetMouseButton(button);
        }

        private static string FormatStrikeLabel(AttackType attack)
        {
            switch (attack)
            {
                case AttackType.LeftJab: return "Đấm Thẳng Trái (Jab)";
                case AttackType.RightCross: return "Đấm Thẳng Phải (Cross)";
                case AttackType.LeftHook: return "Móc Ngang Trái (Hook)";
                case AttackType.RightHook: return "Móc Ngang Phải (Hook)";
                case AttackType.Uppercut: return "Móc Ngược (Uppercut)";
                default: return attack.ToString();
            }
        }
    }
}

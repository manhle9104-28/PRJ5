using System;
using Steelbond.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Steelbond.Voice
{
    /// <summary>
    /// Wave 5 Charlie-Atom Live Webcam Shadowing Controller (100% pure Unity C#, zero external DLLs):
    /// - Captures UnityEngine.WebCamTexture (320x240 @ 30fps, try/catch guarded) and runs a zero-GC
    ///   64x48 mirrored optical-motion & upper-body silhouette tracker:
    ///     * Body Lean X -> robot torso weave / SlipLeft / SlipRight
    ///     * Duck/Crouch -> knee dip / LowGuard
    ///     * Both hands raised center -> HighGuard
    ///     * Rapid Left/Right hand punch bursts -> LeftJab / LeftHook / RightCross / Uppercut
    /// - Automatically falls back to an interactive Mouse/Cursor Shadow-Mirror mode (with a live
    ///   procedural 128x96 tactical radar PiP texture) when no physical webcam is attached so Shadow Mode
    ///   works cleanly on any PC with 0 errors.
    /// - Toggleable via [F9] or UI button in both HangarInspect and Fighting phases.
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
        private const int FallbackTexW = 128;
        private const int FallbackTexH = 96;

        [Header("Shadow Mode Settings")]
        [SerializeField] private bool enableF9Hotkey = true;
        [SerializeField] private float motionPunchThreshold = 0.24f;
        [SerializeField] private float punchCooldownSeconds = 0.30f;

        public event Action<float, float, bool, AttackType?> OnShadowPoseSampled;

        public bool IsActive { get; private set; }
        public bool IsUsingPhysicalWebcam { get; private set; }
        public string ActiveCameraName { get; private set; } = string.Empty;
        public string StatusText { get; private set; } = "SHADOW MODE TẮT — Nhấn [F9] để bật";

        // Live pose telemetry for HUD PiP indicators & QA verification
        public float CurrentLeanX { get; private set; }
        public float CurrentCrouch01 { get; private set; }
        public bool CurrentHighGuard { get; private set; }
        public float LeftZoneMotion01 { get; private set; }
        public float RightZoneMotion01 { get; private set; }
        public float CenterGuardZone01 { get; private set; }
        public string LastTriggeredMoveLabel { get; private set; } = "Sẵn sàng phản chiếu";
        public int ShadowStrikesTriggeredCount { get; private set; }

        public Texture ActivePreviewTexture => IsUsingPhysicalWebcam && _webcamTex != null
            ? (Texture)_webcamTex
            : (Texture)_fallbackRadarTex;

        private WebCamTexture _webcamTex;
        private Color32[] _webcamRawBuffer;
        private readonly byte[] _currLuma = new byte[TrackW * TrackH];
        private readonly byte[] _prevLuma = new byte[TrackW * TrackH];
        private bool _hasPrevLuma;

        private Texture2D _fallbackRadarTex;
        private Color32[] _fallbackPixels;
        private bool _fallbackNextRightHand;
        private float _radarUpdateAccum;

        private float _leftPunchCooldown;
        private float _rightPunchCooldown;
        private float _lastStrikeFlashTimer;
        private int _lastStrikeSide; // -1 left, +1 right, 0 none
        private float _baselineCentroidY = 0.52f;
        private bool _hasBaselineY;

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            StopWebcamInternal();
            if (_fallbackRadarTex != null)
            {
                if (Application.isPlaying) Destroy(_fallbackRadarTex);
                else DestroyImmediate(_fallbackRadarTex);
                _fallbackRadarTex = null;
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

            if (!IsActive) return;

            if (_leftPunchCooldown > 0f) _leftPunchCooldown = Mathf.Max(0f, _leftPunchCooldown - dt);
            if (_rightPunchCooldown > 0f) _rightPunchCooldown = Mathf.Max(0f, _rightPunchCooldown - dt);
            if (_lastStrikeFlashTimer > 0f) _lastStrikeFlashTimer = Mathf.Max(0f, _lastStrikeFlashTimer - dt);

            AttackType? triggeredStrike = null;
            if (IsUsingPhysicalWebcam && _webcamTex != null && _webcamTex.isPlaying)
            {
                triggeredStrike = SamplePhysicalWebcam(dt);
            }
            else
            {
                triggeredStrike = SampleMouseShadowFallback(dt);
                _radarUpdateAccum += dt;
                if (_radarUpdateAccum >= 1f / 30f)
                {
                    _radarUpdateAccum = 0f;
                    RedrawFallbackRadarTexture();
                }
            }

            if (triggeredStrike.HasValue)
            {
                ShadowStrikesTriggeredCount++;
                LastTriggeredMoveLabel = FormatStrikeLabel(triggeredStrike.Value);
            }

            OnShadowPoseSampled?.Invoke(CurrentLeanX, CurrentCrouch01, CurrentHighGuard, triggeredStrike);
        }

        public void ToggleShadowMode()
        {
            SetShadowModeActive(!IsActive);
        }

        public void SetShadowModeActive(bool active)
        {
            if (IsActive == active) return;

            IsActive = active;
            CurrentLeanX = 0f;
            CurrentCrouch01 = 0f;
            CurrentHighGuard = false;
            LeftZoneMotion01 = 0f;
            RightZoneMotion01 = 0f;
            CenterGuardZone01 = 0f;
            _hasPrevLuma = false;
            _hasBaselineY = false;

            if (active)
            {
                EnsureFallbackRadarTexture();
                TryStartPhysicalWebcam();
                if (!IsUsingPhysicalWebcam)
                {
                    StatusText = "SHADOW MOUSE-MIRROR (Không có Webcam — Di chuột né, Click đấm!)";
                    RedrawFallbackRadarTexture();
                }
                else
                {
                    string shortCam = ActiveCameraName.Length > 22
                        ? ActiveCameraName.Substring(0, 22) + "..."
                        : ActiveCameraName;
                    StatusText = $"WEBCAM LIVE: {shortCam} (Nghiêng/Cúi/Đấm!)";
                }
                LastTriggeredMoveLabel = "Đang đồng bộ dáng HLV...";
            }
            else
            {
                StopWebcamInternal();
                StatusText = "SHADOW MODE TẮT — Nhấn [F9] để bật";
                // Reset neutral shadow pose cleanly on robot
                OnShadowPoseSampled?.Invoke(0f, 0f, false, null);
            }

            CombatEvents.RaiseShadowModeStateChanged(IsActive, StatusText);
        }

        /// <summary>
        /// Deterministic QA / Verifier entrypoint to inject a live Shadow Mode pose & optional punch
        /// in PlayMode without requiring hardware webcam motion.
        /// </summary>
        public void SimulateShadowPoseForTest(float leanX, float crouch01, bool highGuard, AttackType? strike = null)
        {
            if (!IsActive) SetShadowModeActive(true);

            CurrentLeanX = Mathf.Clamp(leanX, -1f, 1f);
            CurrentCrouch01 = Mathf.Clamp01(crouch01);
            CurrentHighGuard = highGuard;
            LeftZoneMotion01 = strike == AttackType.LeftJab || strike == AttackType.LeftHook ? 0.92f : 0.12f;
            RightZoneMotion01 = strike == AttackType.RightCross || strike == AttackType.Uppercut ? 0.92f : 0.12f;
            CenterGuardZone01 = highGuard ? 0.88f : 0.15f;

            if (strike.HasValue)
            {
                ShadowStrikesTriggeredCount++;
                LastTriggeredMoveLabel = FormatStrikeLabel(strike.Value);
                _lastStrikeSide = (strike.Value == AttackType.LeftJab || strike.Value == AttackType.LeftHook) ? -1 : 1;
                _lastStrikeFlashTimer = 0.45f;
            }

            if (!IsUsingPhysicalWebcam)
            {
                RedrawFallbackRadarTexture();
            }

            OnShadowPoseSampled?.Invoke(CurrentLeanX, CurrentCrouch01, CurrentHighGuard, strike);
        }

        // =====================================================================
        // PHYSICAL WEBCAM ZERO-GC 64x48 OPTICAL MOTION & SILHOUETTE TRACKER
        // =====================================================================

        private void TryStartPhysicalWebcam()
        {
            IsUsingPhysicalWebcam = false;
            ActiveCameraName = string.Empty;

            try
            {
                WebCamDevice[] devices = WebCamTexture.devices;
                if (devices == null || devices.Length == 0) return;

                // Prefer front-facing webcam if available
                int chosenIdx = 0;
                for (int i = 0; i < devices.Length; i++)
                {
                    if (devices[i].isFrontFacing)
                    {
                        chosenIdx = i;
                        break;
                    }
                }

                ActiveCameraName = devices[chosenIdx].name;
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
            _hasPrevLuma = false;
        }

        private AttackType? SamplePhysicalWebcam(float dt)
        {
            if (_webcamTex == null || !_webcamTex.didUpdateThisFrame) return null;

            int srcW = _webcamTex.width;
            int srcH = _webcamTex.height;
            if (srcW < 32 || srcH < 24) return null;

            int needed = srcW * srcH;
            if (_webcamRawBuffer == null || _webcamRawBuffer.Length != needed)
            {
                _webcamRawBuffer = new Color32[needed];
            }

            try
            {
                _webcamTex.GetPixels32(_webcamRawBuffer);
            }
            catch (Exception)
            {
                // Fallback seamlessly if driver disconnects mid-session
                StopWebcamInternal();
                StatusText = "SHADOW MOUSE-MIRROR (Webcam ngắt kết nối — chuyển sang Chuột)";
                CombatEvents.RaiseShadowModeStateChanged(IsActive, StatusText);
                return null;
            }

            // Downsample horizontally mirrored into 64x48 luma grid
            for (int y = 0; y < TrackH; y++)
            {
                int sy = (y * srcH) / TrackH;
                int srcRow = sy * srcW;
                int dstRow = y * TrackW;
                for (int x = 0; x < TrackW; x++)
                {
                    // Mirror X so moving right in front of webcam moves right on screen & robot
                    int sx = srcW - 1 - ((x * srcW) / TrackW);
                    Color32 c = _webcamRawBuffer[srcRow + sx];
                    _currLuma[dstRow + x] = (byte)((c.r * 77 + c.g * 150 + c.b * 29) >> 8);
                }
            }

            if (!_hasPrevLuma)
            {
                Array.Copy(_currLuma, _prevLuma, _currLuma.Length);
                _hasPrevLuma = true;
                return null;
            }

            float leftUpperSum = 0f, leftLowerSum = 0f;
            float rightUpperSum = 0f, rightLowerSum = 0f;
            float centerUpperSum = 0f;
            float motionWeightSum = 0f;
            float weightedX = 0f;
            float weightedY = 0f;

            int leftUpperCnt = 0, leftLowerCnt = 0, rightUpperCnt = 0, rightLowerCnt = 0, centerUpperCnt = 0;

            for (int y = 0; y < TrackH; y++)
            {
                float ny = y / (float)(TrackH - 1); // 0 bottom .. 1 top
                int row = y * TrackW;
                for (int x = 0; x < TrackW; x++)
                {
                    int idx = row + x;
                    int diff = Mathf.Abs(_currLuma[idx] - _prevLuma[idx]);
                    float m = diff > 16 ? (diff - 16) / 239f : 0f;

                    float nx = x / (float)(TrackW - 1);
                    if (m > 0.02f)
                    {
                        motionWeightSum += m;
                        weightedX += nx * m;
                        weightedY += ny * m;
                    }

                    if (nx < 0.34f)
                    {
                        if (ny >= 0.45f) { leftUpperSum += m; leftUpperCnt++; }
                        else { leftLowerSum += m; leftLowerCnt++; }
                    }
                    else if (nx > 0.66f)
                    {
                        if (ny >= 0.45f) { rightUpperSum += m; rightUpperCnt++; }
                        else { rightLowerSum += m; rightLowerCnt++; }
                    }
                    else if (ny >= 0.50f)
                    {
                        centerUpperSum += m;
                        centerUpperCnt++;
                    }
                }
            }

            Array.Copy(_currLuma, _prevLuma, _currLuma.Length);

            float lUp = leftUpperCnt > 0 ? Mathf.Clamp01((leftUpperSum / leftUpperCnt) * 7.5f) : 0f;
            float lLo = leftLowerCnt > 0 ? Mathf.Clamp01((leftLowerSum / leftLowerCnt) * 7.5f) : 0f;
            float rUp = rightUpperCnt > 0 ? Mathf.Clamp01((rightUpperSum / rightUpperCnt) * 7.5f) : 0f;
            float rLo = rightLowerCnt > 0 ? Mathf.Clamp01((rightLowerSum / rightLowerCnt) * 7.5f) : 0f;
            float cUp = centerUpperCnt > 0 ? Mathf.Clamp01((centerUpperSum / centerUpperCnt) * 6.5f) : 0f;

            LeftZoneMotion01 = Mathf.Lerp(LeftZoneMotion01, Mathf.Max(lUp, lLo), Mathf.Clamp01(dt * 16f));
            RightZoneMotion01 = Mathf.Lerp(RightZoneMotion01, Mathf.Max(rUp, rLo), Mathf.Clamp01(dt * 16f));
            CenterGuardZone01 = Mathf.Lerp(CenterGuardZone01, cUp, Mathf.Clamp01(dt * 12f));

            // Estimate body lean X and vertical duck/crouch from silhouette motion centroid
            if (motionWeightSum > 1.2f)
            {
                float cx = weightedX / motionWeightSum;
                float cy = weightedY / motionWeightSum;

                if (!_hasBaselineY)
                {
                    _baselineCentroidY = cy;
                    _hasBaselineY = true;
                }
                else
                {
                    _baselineCentroidY = Mathf.Lerp(_baselineCentroidY, cy, dt * 0.35f);
                }

                float targetLean = Mathf.Clamp((cx - 0.5f) * 2.6f, -1f, 1f);
                float targetCrouch = Mathf.Clamp01((_baselineCentroidY - cy) * 3.8f);
                CurrentLeanX = Mathf.Lerp(CurrentLeanX, targetLean, Mathf.Clamp01(dt * 9f));
                CurrentCrouch01 = Mathf.Lerp(CurrentCrouch01, targetCrouch, Mathf.Clamp01(dt * 9f));
            }
            else
            {
                CurrentLeanX = Mathf.Lerp(CurrentLeanX, 0f, Mathf.Clamp01(dt * 4f));
                CurrentCrouch01 = Mathf.Lerp(CurrentCrouch01, 0f, Mathf.Clamp01(dt * 4f));
            }

            CurrentHighGuard = CenterGuardZone01 > 0.22f && lUp < motionPunchThreshold && rUp < motionPunchThreshold;

            // Detect decisive Left / Right punch bursts
            if (_leftPunchCooldown <= 0f && Mathf.Max(lUp, lLo) >= motionPunchThreshold && lUp >= rUp * 1.15f)
            {
                _leftPunchCooldown = punchCooldownSeconds;
                _lastStrikeSide = -1;
                _lastStrikeFlashTimer = 0.35f;
                return lLo > lUp * 1.15f ? AttackType.LeftHook : AttackType.LeftJab;
            }

            if (_rightPunchCooldown <= 0f && Mathf.Max(rUp, rLo) >= motionPunchThreshold && rUp >= lUp * 1.15f)
            {
                _rightPunchCooldown = punchCooldownSeconds;
                _lastStrikeSide = 1;
                _lastStrikeFlashTimer = 0.35f;
                return rLo > rUp * 1.15f ? AttackType.Uppercut : AttackType.RightCross;
            }

            return null;
        }

        // =====================================================================
        // MOUSE / CURSOR SHADOW-MIRROR FALLBACK (ZERO WEBCAM REQUIRED)
        // =====================================================================

        private AttackType? SampleMouseShadowFallback(float dt)
        {
            Vector2 screenPos = ReadPointerPosition();
            float nx = Screen.width > 1 ? Mathf.Clamp01(screenPos.x / Screen.width) : 0.5f;
            float ny = Screen.height > 1 ? Mathf.Clamp01(screenPos.y / Screen.height) : 0.5f;

            float targetLean = Mathf.Clamp((nx - 0.5f) * 2.1f, -1f, 1f);
            float targetCrouch = Mathf.Clamp01((0.46f - ny) * 2.4f);

            CurrentLeanX = Mathf.Lerp(CurrentLeanX, targetLean, Mathf.Clamp01(dt * 12f));
            CurrentCrouch01 = Mathf.Lerp(CurrentCrouch01, targetCrouch, Mathf.Clamp01(dt * 12f));

            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            bool rmbHeld = IsPointerButtonHeld(1);
            bool lmbPressed = !pointerOverUi && WasPointerButtonPressed(0);
            bool shiftHeld = IsShiftHeld();

            CurrentHighGuard = (!pointerOverUi && rmbHeld) || shiftHeld;
            CenterGuardZone01 = Mathf.Lerp(CenterGuardZone01, CurrentHighGuard ? 0.90f : 0.12f, Mathf.Clamp01(dt * 14f));
            LeftZoneMotion01 = Mathf.MoveTowards(LeftZoneMotion01, CurrentLeanX < -0.25f ? Mathf.Abs(CurrentLeanX) * 0.5f : 0.08f, dt * 3.5f);
            RightZoneMotion01 = Mathf.MoveTowards(RightZoneMotion01, CurrentLeanX > 0.25f ? Mathf.Abs(CurrentLeanX) * 0.5f : 0.08f, dt * 3.5f);

            if (lmbPressed && _leftPunchCooldown <= 0f && _rightPunchCooldown <= 0f)
            {
                AttackType strike;
                if (CurrentCrouch01 > 0.42f)
                {
                    strike = AttackType.Uppercut;
                    _rightPunchCooldown = punchCooldownSeconds;
                    RightZoneMotion01 = 1f;
                    _lastStrikeSide = 1;
                }
                else if (!_fallbackNextRightHand)
                {
                    strike = CurrentLeanX < -0.35f ? AttackType.LeftHook : AttackType.LeftJab;
                    _leftPunchCooldown = punchCooldownSeconds * 0.85f;
                    LeftZoneMotion01 = 1f;
                    _lastStrikeSide = -1;
                }
                else
                {
                    strike = CurrentLeanX > 0.35f ? AttackType.RightHook : AttackType.RightCross;
                    _rightPunchCooldown = punchCooldownSeconds * 0.85f;
                    RightZoneMotion01 = 1f;
                    _lastStrikeSide = 1;
                }

                _fallbackNextRightHand = !_fallbackNextRightHand;
                _lastStrikeFlashTimer = 0.35f;
                return strike;
            }

            return null;
        }

        private void EnsureFallbackRadarTexture()
        {
            if (_fallbackRadarTex != null) return;
            _fallbackRadarTex = new Texture2D(FallbackTexW, FallbackTexH, TextureFormat.RGBA32, false)
            {
                name = "SB_ShadowModeRadar",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _fallbackPixels = new Color32[FallbackTexW * FallbackTexH];
        }

        private void RedrawFallbackRadarTexture()
        {
            EnsureFallbackRadarTexture();
            var bg = new Color32(10, 15, 23, 255);
            var grid = new Color32(26, 40, 58, 255);
            var cyan = new Color32(24, 224, 255, 255);
            var amber = new Color32(245, 166, 35, 255);
            var green = new Color32(46, 229, 141, 255);

            for (int i = 0; i < _fallbackPixels.Length; i++) _fallbackPixels[i] = bg;

            // Subtle quadrant grid lines (left/center/right strike zones)
            int xL = FallbackTexW / 3;
            int xR = (FallbackTexW * 2) / 3;
            int yMid = FallbackTexH / 2;
            for (int y = 0; y < FallbackTexH; y++)
            {
                _fallbackPixels[y * FallbackTexW + xL] = grid;
                _fallbackPixels[y * FallbackTexW + xR] = grid;
            }
            for (int x = 0; x < FallbackTexW; x++)
            {
                _fallbackPixels[yMid * FallbackTexW + x] = grid;
            }

            // Highlight active punch/guard zones
            if (_lastStrikeFlashTimer > 0f && _lastStrikeSide < 0)
            {
                FillRadarRect(2, yMid + 2, xL - 2, FallbackTexH - 3, new Color32(18, 92, 118, 255));
            }
            else if (_lastStrikeFlashTimer > 0f && _lastStrikeSide > 0)
            {
                FillRadarRect(xR + 2, yMid + 2, FallbackTexW - 3, FallbackTexH - 3, new Color32(128, 76, 18, 255));
            }
            if (CurrentHighGuard)
            {
                FillRadarRect(xL + 3, yMid + 4, xR - 3, FallbackTexH - 4, new Color32(20, 88, 62, 255));
            }

            // Draw live mirroring humanoid head + shoulders + gloves silhouette
            int cx = Mathf.Clamp(Mathf.RoundToInt(FallbackTexW * (0.5f + CurrentLeanX * 0.26f)), 18, FallbackTexW - 18);
            int cy = Mathf.Clamp(Mathf.RoundToInt(FallbackTexH * (0.52f - CurrentCrouch01 * 0.22f)), 16, FallbackTexH - 22);

            FillRadarRect(cx - 12, cy - 16, cx + 12, cy + 6, new Color32(40, 74, 102, 255)); // torso
            FillRadarRect(cx - 7, cy + 9, cx + 7, cy + 21, cyan); // head
            // Left & Right gloves
            int lgx = cx - (CurrentHighGuard ? 9 : 22) - (_lastStrikeFlashTimer > 0f && _lastStrikeSide < 0 ? 12 : 0);
            int rgx = cx + (CurrentHighGuard ? 9 : 22) + (_lastStrikeFlashTimer > 0f && _lastStrikeSide > 0 ? 12 : 0);
            int gy = cy + (CurrentHighGuard ? 10 : 2);
            FillRadarRect(lgx - 5, gy - 5, lgx + 5, gy + 5, CurrentHighGuard ? green : amber);
            FillRadarRect(rgx - 5, gy - 5, rgx + 5, gy + 5, CurrentHighGuard ? green : amber);

            _fallbackRadarTex.SetPixels32(_fallbackPixels);
            _fallbackRadarTex.Apply(false, false);
        }

        private void FillRadarRect(int x0, int y0, int x1, int y1, Color32 c)
        {
            x0 = Mathf.Clamp(x0, 0, FallbackTexW - 1);
            x1 = Mathf.Clamp(x1, 0, FallbackTexW - 1);
            y0 = Mathf.Clamp(y0, 0, FallbackTexH - 1);
            y1 = Mathf.Clamp(y1, 0, FallbackTexH - 1);
            for (int y = y0; y <= y1; y++)
            {
                int row = y * FallbackTexW;
                for (int x = x0; x <= x1; x++)
                {
                    _fallbackPixels[row + x] = c;
                }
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

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Steelbond.Core;

namespace Steelbond.Combat
{
    /// <summary>
    /// Implements the full 60-second 3-Step Pit-Stop Repair Workbench (Diagnose -> Minigame -> Calibration):
    /// - Step 0 (Diagnose): Inspect all 5 limbs, RepairErrorType, and CurrentIntegrity vs EA UFC 5 MaxHealCap.
    /// - Step 1 (Minigame): Interactive skill minigame tailored to the limb's active fault:
    ///     * ArmorCrackWeld: hold/release precision weld heat inside sweet band
    ///     * HydraulicLeakBalance: keep oscillating hydraulic pressure gauge in green band
    ///     * CoreCoolantPurge: timed rhythm vent pulses dumping CoreHeat live
    ///     * JointHotSwap: 4-step directional torque sequence (W/A/S/D or Arrows or UI buttons) lifting MaxHealCap to 85%
    /// - Step 2 (Calibration): Timed alignment pulse locking in +10%-25% bonus quality, restoring integrity
    ///   strictly up to degraded MaxHealCap and re-attaching detached armor plates when repaired above 65%.
    /// - Supports Quick Core Cool (TriggerQuickCool) and FinishEarly(), firing Pit-Stop CombatEvents.
    /// </summary>
    [DisallowMultipleComponent]
    public class PitStopRepairController : MonoBehaviour
    {
        public static PitStopRepairController Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStaticInstance()
        {
            Instance = null;
        }

        public const int StepDiagnose = 0;
        public const int StepMinigame = 1;
        public const int StepCalibration = 2;

        // Directional indices for JointHotSwap: 0 = Up (W), 1 = Right (D), 2 = Down (S), 3 = Left (A)
        public const int DirUp = 0;
        public const int DirRight = 1;
        public const int DirDown = 2;
        public const int DirLeft = 3;

        [Header("Repair Configuration")]
        [SerializeField] private float defaultPitStopDuration = 60f;
        [SerializeField] private float quickCoolTimeCostSeconds = 4f;
        [SerializeField] private float quickCoolHeatRemoved = 35f;

        [Header("Live Session State")]
        [SerializeField] private RepairSessionState session = new RepairSessionState();

        private LimbDamageController _targetLimbs;
        private readonly List<PartDurabilityState> _diagnosticCache = new List<PartDurabilityState>(5);

        // Minigame & Calibration live parameters
        private float _gaugeValue01 = 0.5f;
        private float _gaugeDirection = 1f;
        private float _targetBandMin01 = 0.40f;
        private float _targetBandMax01 = 0.72f;
        private float _minigameQuality01 = 0.85f;
        private bool _uiHoldInput;
        private int _sparePartsRemaining = 2;
        private readonly int[] _jointSwapSequence = new int[4];
        private int _jointSwapStepIndex;
        private float _stepBroadcastTimer;
        private float _audioCueCooldown;
        private string _statusHintText = "Chọn bộ phận cần sửa chữa (Select a damaged limb)";
        private string _lastOutcomeSummary = string.Empty;

        public event Action<RepairSessionState> OnSessionUpdated;
        public event Action<RepairSessionState> OnSessionFinished;

        // Rich read-only HUD properties
        public RepairSessionState CurrentSession => session;
        public LimbDamageController TargetLimbs => _targetLimbs;
        public bool IsActive => session != null && session.IsActive;
        public int CurrentStepIndex => session != null ? session.CurrentStepIndex : StepDiagnose;
        public float RemainingSeconds => session != null ? session.RemainingSeconds : 0f;
        public BodyPartId SelectedPart => session != null ? session.SelectedPart : BodyPartId.TorsoCore;
        public RepairErrorType ActiveError => session != null ? session.ActiveError : RepairErrorType.None;
        public float MinigameProgress01 => session != null ? session.CurrentMinigameProgress01 : 0f;
        public float GaugeValue01 => _gaugeValue01;
        public float WeldHeat01 => _gaugeValue01;
        public float TargetBandMin01 => _targetBandMin01;
        public float TargetBandMax01 => _targetBandMax01;
        public float MinigameQuality01 => _minigameQuality01;
        public int SparePartsRemaining => _sparePartsRemaining;
        public int[] JointSwapSequence => _jointSwapSequence;
        public int JointSwapStepIndex => _jointSwapStepIndex;
        public string StatusHintText => _statusHintText;
        public string LastOutcomeSummary => _lastOutcomeSummary;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[PitStopRepairController] Duplicate instance detected; replacing singleton reference.");
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// Starts a 60-second between-round Pit-Stop repair session for the given fighter's LimbDamageController.
        /// </summary>
        public void BeginPitStop(LimbDamageController targetLimbs, int roundNumber, float durationSeconds = 60f, int spareHotSwapParts = 2)
        {
            _targetLimbs = targetLimbs;
            _sparePartsRemaining = Mathf.Max(0, spareHotSwapParts);
            _uiHoldInput = false;
            _lastOutcomeSummary = string.Empty;

            if (session == null) session = new RepairSessionState();
            session.FighterIndex = targetLimbs != null ? targetLimbs.FighterIndex : 0;
            session.RoundNumber = Mathf.Max(1, roundNumber);
            session.TotalDurationSeconds = durationSeconds > 1f ? durationSeconds : defaultPitStopDuration;
            session.RemainingSeconds = session.TotalDurationSeconds;
            session.CurrentStepIndex = StepDiagnose;
            session.CurrentMinigameProgress01 = 0f;
            session.PartsRepairedCount = 0;
            session.IsActive = true;
            session.IsCompleted = false;

            BodyPartId mostDamaged = FindMostDamagedPart();
            SelectPart(mostDamaged, autoAdvanceToMinigame: false);

            _statusHintText = "BƯỚC 1: CHẨN ĐOÁN — Chọn bộ phận hư hại để bắt đầu sửa (Select limb to repair)";
            CombatEvents.RaisePitStopStarted(session.Clone());
            BroadcastStepUpdated();
        }

        /// <summary>
        /// Returns all 5 limb states for the Diagnose step UI cards.
        /// </summary>
        public IReadOnlyList<PartDurabilityState> GetDiagnosticParts()
        {
            _diagnosticCache.Clear();
            if (_targetLimbs != null && _targetLimbs.Vitals != null)
            {
                _diagnosticCache.Add(_targetLimbs.Vitals.Head);
                _diagnosticCache.Add(_targetLimbs.Vitals.TorsoCore);
                _diagnosticCache.Add(_targetLimbs.Vitals.LeftArm);
                _diagnosticCache.Add(_targetLimbs.Vitals.RightArm);
                _diagnosticCache.Add(_targetLimbs.Vitals.Legs);
            }
            return _diagnosticCache;
        }

        /// <summary>
        /// Step 1 (Diagnose): Selects a BodyPartId and inspects its active fault.
        /// </summary>
        public void SelectPart(BodyPartId part, bool autoAdvanceToMinigame = false)
        {
            if (!IsActive) return;

            session.SelectedPart = part;
            session.ActiveError = ResolveFaultForPart(part);

            if (autoAdvanceToMinigame)
            {
                StartMinigameForSelectedPart();
            }
            else
            {
                session.CurrentStepIndex = StepDiagnose;
                session.CurrentMinigameProgress01 = 0f;
                _statusHintText = $"Đã chọn {part} [{session.ActiveError}] — Bấm BẮT ĐẦU SỬA (Start Repair)";
                BroadcastStepUpdated();
            }
        }

        /// <summary>
        /// Transitions from Step 1 (Diagnose) -> Step 2 (Minigame) for the currently selected limb.
        /// </summary>
        public void StartMinigameForSelectedPart()
        {
            if (!IsActive) return;

            session.ActiveError = ResolveFaultForPart(session.SelectedPart);
            session.CurrentStepIndex = StepMinigame;
            session.CurrentMinigameProgress01 = 0f;
            _minigameQuality01 = 0.90f;
            _uiHoldInput = false;

            int bondLevel = _targetLimbs != null ? Mathf.Clamp(_targetLimbs.BondLevel, 1, 50) : 1;
            float bondBonus = bondLevel * 0.002f; // Up to +0.10 band width at Lv 50

            switch (session.ActiveError)
            {
                case RepairErrorType.ArmorCrackWeld:
                    _gaugeValue01 = 0.20f;
                    _targetBandMin01 = Mathf.Clamp01(0.44f - bondBonus * 0.5f);
                    _targetBandMax01 = Mathf.Clamp01(0.76f + bondBonus * 0.5f);
                    _statusHintText = "HÀN GIÁP (WELD): Giữ SPACE hoặc nút HÀN để giữ nhiệt trong vùng vàng!";
                    break;

                case RepairErrorType.HydraulicLeakBalance:
                    _gaugeValue01 = 0.50f;
                    _targetBandMin01 = Mathf.Clamp01(0.38f - bondBonus * 0.5f);
                    _targetBandMax01 = Mathf.Clamp01(0.66f + bondBonus * 0.5f);
                    _statusHintText = "CÂN ÁP THỦY LỰC: Nhấp/Giữ SPACE để kìm kim áp suất trong vùng xanh!";
                    break;

                case RepairErrorType.CoreCoolantPurge:
                    _gaugeValue01 = 0.10f;
                    _gaugeDirection = 1f;
                    _targetBandMin01 = Mathf.Clamp01(0.38f - bondBonus * 0.5f);
                    _targetBandMax01 = Mathf.Clamp01(0.64f + bondBonus * 0.5f);
                    _statusHintText = "XẢ NHIỆT LÕI (PURGE): Bấm SPACE đúng vùng mục tiêu (4 nhịp)!";
                    break;

                case RepairErrorType.JointHotSwap:
                    GenerateJointSwapSequence();
                    _jointSwapStepIndex = 0;
                    _gaugeValue01 = 0f;
                    _statusHintText = "THAY NÓNG KHỚP (HOT-SWAP): Nhập chuỗi 4 hướng W/A/S/D để mở & siết bu-lông!";
                    break;

                default:
                    session.ActiveError = RepairErrorType.ArmorCrackWeld;
                    _gaugeValue01 = 0.25f;
                    _targetBandMin01 = 0.42f;
                    _targetBandMax01 = 0.78f;
                    _statusHintText = "HÀN GIÁP (WELD): Giữ SPACE hoặc nút HÀN để giữ nhiệt trong vùng vàng!";
                    break;
            }

            BroadcastStepUpdated();
        }

        public void BackToDiagnose()
        {
            if (!IsActive) return;
            _uiHoldInput = false;
            session.CurrentStepIndex = StepDiagnose;
            session.CurrentMinigameProgress01 = 0f;
            _statusHintText = "BƯỚC 1: CHẨN ĐOÁN — Chọn bộ phận cần sửa chữa";
            BroadcastStepUpdated();
        }

        /// <summary>
        /// Driven by UI Hold button pointer down/up for ArmorCrackWeld & HydraulicLeakBalance.
        /// </summary>
        public void SetMinigameHoldInput(bool isHolding)
        {
            _uiHoldInput = isHolding;
        }

        /// <summary>
        /// Driven by UI Pulse/Action button or Space key during Step 2 (Minigame) or Step 3 (Calibration).
        /// </summary>
        public bool SubmitMinigameAction()
        {
            if (!IsActive) return false;

            if (session.CurrentStepIndex == StepCalibration)
            {
                return SubmitCalibrationPulse();
            }

            if (session.CurrentStepIndex != StepMinigame) return false;

            if (session.ActiveError == RepairErrorType.CoreCoolantPurge)
            {
                bool inZone = _gaugeValue01 >= _targetBandMin01 && _gaugeValue01 <= _targetBandMax01;
                if (inZone)
                {
                    session.CurrentMinigameProgress01 = Mathf.Clamp01(session.CurrentMinigameProgress01 + 0.25f);
                    _targetLimbs?.CoolCore(22f);
                    ServiceHub.CombatAudio?.PlayRepairCue(RepairErrorType.CoreCoolantPurge, true);

                    // Shift vent target band slightly for next pulse
                    float halfW = (_targetBandMax01 - _targetBandMin01) * 0.5f;
                    float center = UnityEngine.Random.Range(0.28f + halfW, 0.72f - halfW);
                    _targetBandMin01 = center - halfW;
                    _targetBandMax01 = center + halfW;

                    if (session.CurrentMinigameProgress01 >= 0.999f)
                    {
                        EnterCalibrationStep();
                    }
                    else
                    {
                        BroadcastStepUpdated();
                    }
                    return true;
                }
                else
                {
                    _minigameQuality01 = Mathf.Max(0.45f, _minigameQuality01 - 0.12f);
                    ServiceHub.CombatAudio?.PlayRepairCue(RepairErrorType.CoreCoolantPurge, false);
                    return false;
                }
            }

            if (session.ActiveError == RepairErrorType.HydraulicLeakBalance)
            {
                // Single tap gives a hydraulic valve boost
                _gaugeValue01 = Mathf.Clamp01(_gaugeValue01 + 0.14f);
                return true;
            }

            if (session.ActiveError == RepairErrorType.ArmorCrackWeld)
            {
                _gaugeValue01 = Mathf.Clamp01(_gaugeValue01 + 0.10f);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Driven by W/A/S/D keys, Arrow keys, or UI directional buttons during JointHotSwap.
        /// dirIndex: 0 = Up, 1 = Right, 2 = Down, 3 = Left.
        /// </summary>
        public bool SubmitDirectionalInput(int dirIndex)
        {
            if (!IsActive || session.CurrentStepIndex != StepMinigame || session.ActiveError != RepairErrorType.JointHotSwap)
            {
                return false;
            }

            if (_jointSwapStepIndex >= _jointSwapSequence.Length) return false;

            if (_jointSwapSequence[_jointSwapStepIndex] == dirIndex)
            {
                _jointSwapStepIndex++;
                session.CurrentMinigameProgress01 = Mathf.Clamp01(_jointSwapStepIndex / (float)_jointSwapSequence.Length);
                _gaugeValue01 = session.CurrentMinigameProgress01;
                ServiceHub.CombatAudio?.PlayRepairCue(RepairErrorType.JointHotSwap, true);

                if (_jointSwapStepIndex >= _jointSwapSequence.Length)
                {
                    EnterCalibrationStep();
                }
                else
                {
                    BroadcastStepUpdated();
                }
                return true;
            }
            else
            {
                _minigameQuality01 = Mathf.Max(0.50f, _minigameQuality01 - 0.10f);
                ServiceHub.CombatAudio?.PlayRepairCue(RepairErrorType.JointHotSwap, false);
                return false;
            }
        }

        /// <summary>
        /// Step 3 (Calibration): Locks timed alignment pulse, granting +10% to +25% bonus efficiency,
        /// applying limb restoration strictly within EA UFC 5 MaxHealCap (or Hot-Swap to 85%),
        /// and re-attaching armor shells visually when repaired above 65%.
        /// </summary>
        public bool SubmitCalibrationPulse()
        {
            if (!IsActive || session.CurrentStepIndex != StepCalibration) return false;

            float center = (_targetBandMin01 + _targetBandMax01) * 0.5f;
            float distFromCenter = Mathf.Abs(_gaugeValue01 - center);
            float halfBand = (_targetBandMax01 - _targetBandMin01) * 0.5f;

            bool isPerfect = distFromCenter <= halfBand * 0.45f;
            bool isGood = _gaugeValue01 >= _targetBandMin01 && _gaugeValue01 <= _targetBandMax01;

            float calibMultiplier = isPerfect ? 1.25f : (isGood ? 1.10f : 0.85f);
            bool success = isPerfect || isGood;

            ApplyRepairResultToLimb(calibMultiplier, isPerfect, failedCalibration: !success);
            ServiceHub.CombatAudio?.PlayRepairCue(session.ActiveError, success);

            session.PartsRepairedCount++;
            session.CurrentMinigameProgress01 = 0f;

            session.CurrentStepIndex = StepDiagnose;
            if (session.RemainingSeconds > 2.0f)
            {
                BodyPartId nextSuggested = FindMostDamagedPart();
                session.SelectedPart = nextSuggested;
                session.ActiveError = ResolveFaultForPart(nextSuggested);
                _statusHintText = isPerfect
                    ? "HIỆU CHỈNH HOÀN HẢO (+25%)! Chọn bộ phận tiếp theo hoặc Vào Hiệp Tiếp."
                    : (isGood
                        ? "HIỆU CHỈNH TỐT (+10%)! Chọn bộ phận tiếp theo hoặc Vào Hiệp Tiếp."
                        : "HIỆU CHỈNH LỆCH! Vẫn đã khôi phục bộ phận — chọn tiếp hoặc kết thúc.");
                BroadcastStepUpdated();
            }
            else
            {
                FinishEarly();
            }

            return success;
        }

        /// <summary>
        /// Quick Core Cool utility action: spends 4 seconds off the Pit-Stop clock to immediately
        /// vent CoreHeat (-35) and lightly stabilize TorsoCore (+8 up to MaxHealCap).
        /// </summary>
        public bool TriggerQuickCool()
        {
            if (!IsActive || _targetLimbs == null) return false;
            if (session.RemainingSeconds < quickCoolTimeCostSeconds) return false;

            session.RemainingSeconds = Mathf.Max(0f, session.RemainingSeconds - quickCoolTimeCostSeconds);
            _targetLimbs.CoolCore(quickCoolHeatRemoved);
            _targetLimbs.RestorePartIntegrity(BodyPartId.TorsoCore, 8f, reattachArmorAbove65: true);
            ServiceHub.CombatAudio?.PlayRepairCue(RepairErrorType.CoreCoolantPurge, true);

            _lastOutcomeSummary = $"Xả Nhiệt Nhanh: -{quickCoolHeatRemoved:0}% Nhiệt Lõi (-{quickCoolTimeCostSeconds:0}s)";
            _statusHintText = _lastOutcomeSummary;
            BroadcastStepUpdated();
            return true;
        }

        public void CancelPitStop()
        {
            if (!IsActive) return;
            _uiHoldInput = false;
            session.IsActive = false;
            session.IsCompleted = false;
            _targetLimbs = null;
        }

        /// <summary>
        /// Ends the 60s Pit-Stop Repair immediately so the coach can jump straight into the next round.
        /// </summary>
        public void FinishEarly()
        {
            if (!IsActive) return;

            // If player was mid-calibration when time expired or finished early, apply standard completion
            if (session.CurrentStepIndex == StepCalibration)
            {
                ApplyRepairResultToLimb(0.95f, false, failedCalibration: false);
                session.PartsRepairedCount++;
            }
            else if (session.CurrentStepIndex == StepMinigame && session.CurrentMinigameProgress01 >= 0.4f)
            {
                // Grant partial field repair for work already done before clock ran out
                ApplyRepairResultToLimb(session.CurrentMinigameProgress01 * 0.75f, false, failedCalibration: true);
            }

            _uiHoldInput = false;
            session.IsActive = false;
            session.IsCompleted = true;

            RepairSessionState finalSnapshot = session.Clone();
            CombatEvents.RaisePitStopCompleted(finalSnapshot);
            OnSessionFinished?.Invoke(finalSnapshot);
        }

        // ------------------------------------------------------------------
        // Per-Frame Simulation & Input
        // ------------------------------------------------------------------

        private void Update()
        {
            if (!IsActive) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_audioCueCooldown > 0f) _audioCueCooldown -= dt;

            // 60-second real-time Pit-Stop countdown
            session.RemainingSeconds = Mathf.Max(0f, session.RemainingSeconds - dt);
            if (session.RemainingSeconds <= 0f)
            {
                FinishEarly();
                return;
            }

            if (session.CurrentStepIndex == StepMinigame)
            {
                UpdateActiveMinigame(dt);
            }
            else if (session.CurrentStepIndex == StepCalibration)
            {
                UpdateCalibrationStep(dt);
            }

            _stepBroadcastTimer += dt;
            if (_stepBroadcastTimer >= 0.12f)
            {
                _stepBroadcastTimer = 0f;
                BroadcastStepUpdated();
            }
        }

        private void UpdateActiveMinigame(float dt)
        {
            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;

            bool holdActive = _uiHoldInput ||
                              (kb != null && kb.spaceKey.isPressed) ||
                              (pad != null && pad.buttonSouth.isPressed);
            bool pulsePressed = (kb != null && kb.spaceKey.wasPressedThisFrame) ||
                                (pad != null && pad.buttonSouth.wasPressedThisFrame);

            switch (session.ActiveError)
            {
                case RepairErrorType.ArmorCrackWeld:
                {
                    // Holding heats weld torch; releasing cools it. Keep inside sweet band to progress!
                    float rate = holdActive ? 0.62f : -0.46f;
                    _gaugeValue01 = Mathf.Clamp01(_gaugeValue01 + rate * dt);

                    bool inSweetBand = _gaugeValue01 >= _targetBandMin01 && _gaugeValue01 <= _targetBandMax01;
                    if (inSweetBand)
                    {
                        session.CurrentMinigameProgress01 = Mathf.Clamp01(session.CurrentMinigameProgress01 + 0.26f * dt);
                        if (_audioCueCooldown <= 0f)
                        {
                            _audioCueCooldown = 0.45f;
                            ServiceHub.CombatAudio?.PlayRepairCue(RepairErrorType.ArmorCrackWeld, true);
                        }
                    }
                    else if (_gaugeValue01 >= 0.94f)
                    {
                        _minigameQuality01 = Mathf.Max(0.45f, _minigameQuality01 - 0.18f * dt);
                    }

                    if (session.CurrentMinigameProgress01 >= 0.999f)
                    {
                        EnterCalibrationStep();
                    }
                    break;
                }

                case RepairErrorType.HydraulicLeakBalance:
                {
                    // Oscillating pressure leak drags needle down; hold/tap pumps hydraulic pressure up
                    float turbulence = Mathf.Sin(Time.time * 4.4f) * 0.24f;
                    float pump = holdActive ? 0.72f : -0.48f;
                    _gaugeValue01 = Mathf.Clamp01(_gaugeValue01 + (pump + turbulence) * dt);

                    if (_gaugeValue01 >= _targetBandMin01 && _gaugeValue01 <= _targetBandMax01)
                    {
                        session.CurrentMinigameProgress01 = Mathf.Clamp01(session.CurrentMinigameProgress01 + 0.27f * dt);
                        if (_audioCueCooldown <= 0f)
                        {
                            _audioCueCooldown = 0.55f;
                            ServiceHub.CombatAudio?.PlayRepairCue(RepairErrorType.HydraulicLeakBalance, true);
                        }
                    }
                    else
                    {
                        _minigameQuality01 = Mathf.Max(0.50f, _minigameQuality01 - 0.06f * dt);
                    }

                    if (session.CurrentMinigameProgress01 >= 0.999f)
                    {
                        EnterCalibrationStep();
                    }
                    break;
                }

                case RepairErrorType.CoreCoolantPurge:
                {
                    // Oscillating vent pulse cursor
                    _gaugeValue01 += _gaugeDirection * 1.05f * dt;
                    if (_gaugeValue01 >= 1f) { _gaugeValue01 = 1f; _gaugeDirection = -1f; }
                    else if (_gaugeValue01 <= 0f) { _gaugeValue01 = 0f; _gaugeDirection = 1f; }

                    if (pulsePressed)
                    {
                        SubmitMinigameAction();
                    }
                    break;
                }

                case RepairErrorType.JointHotSwap:
                {
                    if (kb != null)
                    {
                        if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) SubmitDirectionalInput(DirUp);
                        else if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) SubmitDirectionalInput(DirRight);
                        else if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) SubmitDirectionalInput(DirDown);
                        else if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) SubmitDirectionalInput(DirLeft);
                    }
                    if (pad != null)
                    {
                        if (pad.dpad.up.wasPressedThisFrame) SubmitDirectionalInput(DirUp);
                        else if (pad.dpad.right.wasPressedThisFrame) SubmitDirectionalInput(DirRight);
                        else if (pad.dpad.down.wasPressedThisFrame) SubmitDirectionalInput(DirDown);
                        else if (pad.dpad.left.wasPressedThisFrame) SubmitDirectionalInput(DirLeft);
                    }
                    break;
                }
            }
        }

        private void UpdateCalibrationStep(float dt)
        {
            _gaugeValue01 += _gaugeDirection * 1.18f * dt;
            if (_gaugeValue01 >= 1f) { _gaugeValue01 = 1f; _gaugeDirection = -1f; }
            else if (_gaugeValue01 <= 0f) { _gaugeValue01 = 0f; _gaugeDirection = 1f; }

            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;
            if ((kb != null && kb.spaceKey.wasPressedThisFrame) ||
                (pad != null && pad.buttonSouth.wasPressedThisFrame))
            {
                SubmitCalibrationPulse();
            }
        }

        // ------------------------------------------------------------------
        // Step Transitions & Restoration Math
        // ------------------------------------------------------------------

        private void EnterCalibrationStep()
        {
            _uiHoldInput = false;
            session.CurrentStepIndex = StepCalibration;
            session.CurrentMinigameProgress01 = 1f;
            _gaugeValue01 = 0.08f;
            _gaugeDirection = 1f;

            int bondLevel = _targetLimbs != null ? Mathf.Clamp(_targetLimbs.BondLevel, 1, 50) : 1;
            float halfBand = Mathf.Clamp(0.14f + bondLevel * 0.0012f, 0.14f, 0.22f);
            _targetBandMin01 = 0.50f - halfBand;
            _targetBandMax01 = 0.50f + halfBand;

            _statusHintText = "BƯỚC 3: HIỆU CHỈNH (CALIBRATION) — Bấm SPACE đúng tâm xanh để khóa thưởng +25%!";
            BroadcastStepUpdated();
        }

        private void ApplyRepairResultToLimb(float calibMultiplier, bool isPerfect, bool failedCalibration)
        {
            if (_targetLimbs == null || _targetLimbs.Vitals == null) return;

            BodyPartId part = session.SelectedPart;
            PartDurabilityState partState = _targetLimbs.Vitals.GetPart(part);

            if (session.ActiveError == RepairErrorType.JointHotSwap && _sparePartsRemaining > 0)
            {
                _sparePartsRemaining--;
                float swapTarget = isPerfect ? 90f : 85f;
                _targetLimbs.PerformJointHotSwap(part, swapTarget);
                _lastOutcomeSummary = $"Thay Nóng {part}: Khôi phục Trần & Độ Bền lên {swapTarget:0}%!";
            }
            else
            {
                float missingToCap = Mathf.Max(0f, partState.MaxHealCap - partState.CurrentIntegrity);
                float quality = Mathf.Clamp(_minigameQuality01, 0.55f, 1.0f);
                float restoreAmount = missingToCap * quality * calibMultiplier;
                // Ensure even lightly damaged or near-cap limbs feel rewarded cleanly
                restoreAmount = Mathf.Max(restoreAmount, Mathf.Min(missingToCap, 18f * calibMultiplier));

                float actualRestored = _targetLimbs.RestorePartIntegrity(part, restoreAmount, reattachArmorAbove65: true);
                if (session.ActiveError == RepairErrorType.CoreCoolantPurge)
                {
                    _targetLimbs.CoolCore(35f);
                }

                PartDurabilityState after = _targetLimbs.Vitals.GetPart(part);
                _lastOutcomeSummary = $"Đã sửa {part}: +{actualRestored:0}% ({after.CurrentIntegrity:0}/{after.MaxHealCap:0}% MaxCap)";
            }

            _targetLimbs.ApplyCalibrationOutcome(isPerfect, failedCalibration);
        }

        private BodyPartId FindMostDamagedPart()
        {
            if (_targetLimbs == null || _targetLimbs.Vitals == null) return BodyPartId.TorsoCore;

            BodyPartId worstPart = BodyPartId.TorsoCore;
            float worstScore = float.MaxValue;

            CheckWorst(BodyPartId.Head, _targetLimbs.Vitals.Head, ref worstPart, ref worstScore);
            CheckWorst(BodyPartId.TorsoCore, _targetLimbs.Vitals.TorsoCore, ref worstPart, ref worstScore);
            CheckWorst(BodyPartId.LeftArm, _targetLimbs.Vitals.LeftArm, ref worstPart, ref worstScore);
            CheckWorst(BodyPartId.RightArm, _targetLimbs.Vitals.RightArm, ref worstPart, ref worstScore);
            CheckWorst(BodyPartId.Legs, _targetLimbs.Vitals.Legs, ref worstPart, ref worstScore);

            return worstPart;
        }

        private static void CheckWorst(BodyPartId part, PartDurabilityState state, ref BodyPartId worstPart, ref float worstScore)
        {
            float score = state.CurrentIntegrity - (state.Heat * 0.2f);
            if (score < worstScore)
            {
                worstScore = score;
                worstPart = part;
            }
        }

        private RepairErrorType ResolveFaultForPart(BodyPartId part)
        {
            if (_targetLimbs == null || _targetLimbs.Vitals == null) return RepairErrorType.ArmorCrackWeld;

            PartDurabilityState state = _targetLimbs.Vitals.GetPart(part);
            if (state.ActiveFault != RepairErrorType.None)
            {
                if (state.ActiveFault == RepairErrorType.JointHotSwap && _sparePartsRemaining <= 0)
                {
                    return part == BodyPartId.TorsoCore ? RepairErrorType.CoreCoolantPurge : RepairErrorType.HydraulicLeakBalance;
                }
                return state.ActiveFault;
            }

            if (state.MaxHealCap < 50f && _sparePartsRemaining > 0) return RepairErrorType.JointHotSwap;
            if (part == BodyPartId.TorsoCore) return RepairErrorType.CoreCoolantPurge;
            if (part == BodyPartId.LeftArm || part == BodyPartId.RightArm || part == BodyPartId.Legs)
            {
                return state.CurrentIntegrity < 65f ? RepairErrorType.HydraulicLeakBalance : RepairErrorType.ArmorCrackWeld;
            }
            return RepairErrorType.ArmorCrackWeld;
        }

        private void GenerateJointSwapSequence()
        {
            for (int i = 0; i < _jointSwapSequence.Length; i++)
            {
                _jointSwapSequence[i] = UnityEngine.Random.Range(0, 4);
            }
        }

        private void BroadcastStepUpdated()
        {
            RepairSessionState snapshot = session.Clone();
            CombatEvents.RaisePitStopStepUpdated(snapshot);
            OnSessionUpdated?.Invoke(snapshot);
        }
    }
}

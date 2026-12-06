using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Steelbond.Core;

namespace Steelbond.Combat
{
    /// <summary>
    /// Manages knockdown recovery for both Player and AI fighters:
    /// - Enforces 3-knockdown limit (4th knockdown triggers instant TechnicalInspectionTKO)
    /// - Selects KnockdownRecoveryStyle dynamically from intact limbs (LegThrust / HandPushUp / RollAndStand)
    /// - Runs Referee 10-count (1..10, 1.0s per count), pausing cleanly during Slow-Mo Replay
    /// - Drives interactive Rhythm Reboot Bar (0..1 cursor, Bond-widened sweet spot, 3 timed taps via Space / Gamepad South / SubmitRecoveryTap)
    /// - Automates realistic AI recovery rolls scaled by knockdown count and limb ruin
    /// </summary>
    [DisallowMultipleComponent]
    public class KnockdownRecoveryController : MonoBehaviour
    {
        public static KnockdownRecoveryController Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStaticInstance()
        {
            Instance = null;
        }

        [Header("Recovery Tuning")]
        [SerializeField] private int defaultTapsRequired = 3;
        [SerializeField] private float countIntervalSeconds = 1.0f;
        [SerializeField] private float tapCooldownOnMissSeconds = 0.35f;

        private FighterController _targetFighter;
        private bool _isActive;
        private bool _isPausedForReplay;
        private int _currentCount;
        private float _countTimer;
        private float _cursorPos01 = 0.5f;
        private float _cursorDirection = 1f;
        private float _cursorSpeed = 1.0f;
        private float _sweetSpotCenter01 = 0.5f;
        private float _sweetSpotWidth01 = 0.24f;
        private int _tapsCompleted;
        private int _tapsRequired = 3;
        private KnockdownRecoveryStyle _activeStyle = KnockdownRecoveryStyle.LegThrust;
        private int _targetFighterIndex = -1;
        private float _missCooldownTimer;
        private bool _lastTapWasHit;
        private float _lastTapFeedbackTimer;

        // AI automated recovery state
        private float _aiNextAttemptTimer;
        private float _aiTapSuccessChance;

        public event Action<int, FightStoppageReason> OnRecoveryFailedStoppage;
        public event Action<int, KnockdownRecoveryStyle> OnRecoverySucceeded;

        // Read-only live HUD properties
        public bool IsActive => _isActive;
        public bool IsPausedForReplay => _isPausedForReplay;
        public int CurrentCount => _currentCount;
        public float CursorPos01 => _cursorPos01;
        public float SweetSpotMin01 => Mathf.Clamp01(_sweetSpotCenter01 - _sweetSpotWidth01 * 0.5f);
        public float SweetSpotMax01 => Mathf.Clamp01(_sweetSpotCenter01 + _sweetSpotWidth01 * 0.5f);
        public int TapsCompleted => _tapsCompleted;
        public int TapsRequired => _tapsRequired;
        public KnockdownRecoveryStyle ActiveStyle => _activeStyle;
        public int TargetFighterIndex => _targetFighterIndex;
        public bool IsPlayerRecovering => _targetFighter != null && _targetFighter.IsPlayerControlled;
        public bool LastTapWasHit => _lastTapWasHit;
        public float LastTapFeedbackTimer => _lastTapFeedbackTimer;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[KnockdownRecoveryController] Duplicate instance detected; replacing singleton reference.");
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void OnEnable()
        {
            CombatEvents.OnSlowMoReplayStarted += HandleReplayStarted;
            CombatEvents.OnSlowMoReplayEnded += HandleReplayEnded;
            CombatEvents.OnMatchEnded += HandleMatchEnded;
            CombatEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
        }

        private void OnDisable()
        {
            CombatEvents.OnSlowMoReplayStarted -= HandleReplayStarted;
            CombatEvents.OnSlowMoReplayEnded -= HandleReplayEnded;
            CombatEvents.OnMatchEnded -= HandleMatchEnded;
            CombatEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;
        }

        /// <summary>
        /// Selects physical knockdown recovery stance based on remaining limb integrity (Master Plan rules).
        /// </summary>
        public static KnockdownRecoveryStyle DetermineRecoveryStyle(RobotVitalsSnapshot vitals)
        {
            if (vitals == null) return KnockdownRecoveryStyle.LegThrust;

            if (vitals.Legs.CurrentIntegrity > 35f)
            {
                return KnockdownRecoveryStyle.LegThrust;
            }
            if (vitals.LeftArm.CurrentIntegrity > 30f || vitals.RightArm.CurrentIntegrity > 30f)
            {
                return KnockdownRecoveryStyle.HandPushUp;
            }
            return KnockdownRecoveryStyle.RollAndStand;
        }

        /// <summary>
        /// Starts the Referee 10-count and Rhythm Reboot sequence for a knocked-down fighter.
        /// Enforces the 3-knockdown rule (4th knockdown triggers immediate TechnicalInspectionTKO).
        /// </summary>
        public void BeginKnockdownSequence(FighterController knockedFighter, BodyPartId causePart, AttackHitInfo triggerHit)
        {
            if (knockedFighter == null) return;

            _targetFighter = knockedFighter;
            _targetFighterIndex = knockedFighter.FighterIndex;
            RobotVitalsSnapshot vitals = knockedFighter.CurrentVitals;
            int kdNum = vitals != null ? Mathf.Max(1, vitals.KnockdownCount) : 1;

            _activeStyle = DetermineRecoveryStyle(vitals);

            // Notify replay system, VFX, audio & Match Director immediately
            CombatEvents.RaiseKnockdownStarted(_targetFighterIndex, causePart, _activeStyle);

            // 4th knockdown -> immediate TechnicalInspectionTKO (3-Knockdown Rule!)
            if (kdNum > LimbDamageController.MaxAllowedKnockdowns)
            {
                _isActive = false;
                OnRecoveryFailedStoppage?.Invoke(_targetFighterIndex, FightStoppageReason.TechnicalInspectionTKO);
                return;
            }

            // Configure Rhythm Reboot difficulty by stance, knockdown count (1..3), and Coach-Robot BondLevel
            float baseWidth;
            float baseSpeed;
            switch (_activeStyle)
            {
                case KnockdownRecoveryStyle.LegThrust:
                    baseWidth = 0.27f;
                    baseSpeed = 0.92f;
                    break;
                case KnockdownRecoveryStyle.HandPushUp:
                    baseWidth = 0.22f;
                    baseSpeed = 1.14f;
                    break;
                case KnockdownRecoveryStyle.RollAndStand:
                default:
                    baseWidth = 0.17f;
                    baseSpeed = 1.36f;
                    break;
            }

            float kdSpeedMult = 1f + 0.22f * (kdNum - 1);
            float kdWidthMult = 1f - 0.15f * (kdNum - 1);
            int bondLevel = vitals != null ? Mathf.Clamp(vitals.BondLevel, 1, 50) : 1;
            float bondWidthBonus = bondLevel * 0.0025f; // up to +0.125 at Lv 50

            _cursorSpeed = baseSpeed * kdSpeedMult;
            _sweetSpotWidth01 = Mathf.Clamp(baseWidth * kdWidthMult + bondWidthBonus, 0.11f, 0.42f);
            _sweetSpotCenter01 = 0.50f;

            _tapsRequired = Mathf.Max(1, defaultTapsRequired);
            _tapsCompleted = 0;
            _currentCount = 0;
            _countTimer = 0.45f; // Brief dramatic pause before Count 1
            _cursorPos01 = 0.12f;
            _cursorDirection = 1f;
            _missCooldownTimer = 0f;
            _lastTapFeedbackTimer = 0f;
            _isActive = true;

            // Configure realistic AI opponent recovery probability
            float avgIntegrity = vitals != null ? vitals.GetAverageIntegrity01() : 0.7f;
            _aiTapSuccessChance = Mathf.Clamp(0.84f - (kdNum - 1) * 0.18f - (1f - avgIntegrity) * 0.25f, 0.26f, 0.90f);
            _aiNextAttemptTimer = UnityEngine.Random.Range(1.1f, 1.65f);
        }

        /// <summary>
        /// Public entrypoint for both HUD Rhythm Reboot button and Player input (Space / Gamepad South).
        /// Returns true if the tap landed cleanly inside the golden sweet spot.
        /// </summary>
        public bool SubmitRecoveryTap()
        {
            if (!_isActive || _isPausedForReplay || _missCooldownTimer > 0f) return false;

            bool hit = _cursorPos01 >= SweetSpotMin01 && _cursorPos01 <= SweetSpotMax01;
            _lastTapWasHit = hit;
            _lastTapFeedbackTimer = 0.45f;

            if (hit)
            {
                _tapsCompleted++;
                float progress = Mathf.Clamp01(_tapsCompleted / (float)_tapsRequired);
                _targetFighter?.BoxingAnimator?.SetKnockdownRecoveryProgress(_activeStyle, progress);

                ServiceHub.CombatAudio?.PlayServoWhir(
                    _targetFighter != null ? _targetFighter.transform.position + Vector3.up : Vector3.zero,
                    0.75f);

                if (_tapsCompleted >= _tapsRequired)
                {
                    CompleteRecoverySuccess();
                }
                else
                {
                    // Shift sweet spot subtly for the next rhythm reboot pulse
                    _sweetSpotCenter01 = UnityEngine.Random.Range(0.32f, 0.68f);
                }
                return true;
            }
            else
            {
                // Missed beat: frame drops slightly and brief recovery lock
                _missCooldownTimer = tapCooldownOnMissSeconds;
                _targetFighter?.BoxingAnimator?.TriggerRecoveryStumble();
                ServiceHub.CombatAudio?.PlayRepairCue(RepairErrorType.HydraulicLeakBalance, false);
                return false;
            }
        }

        public void CancelKnockdown()
        {
            _isActive = false;
            _isPausedForReplay = false;
            _targetFighter = null;
            _targetFighterIndex = -1;
            _currentCount = 0;
            _tapsCompleted = 0;
        }

        private void Update()
        {
            if (_lastTapFeedbackTimer > 0f)
            {
                _lastTapFeedbackTimer -= Time.deltaTime;
            }

            if (!_isActive || _isPausedForReplay) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_missCooldownTimer > 0f)
            {
                _missCooldownTimer -= dt;
            }

            // Oscillate Rhythm Reboot Cursor between 0 and 1
            _cursorPos01 += _cursorDirection * _cursorSpeed * dt;
            if (_cursorPos01 >= 1f)
            {
                _cursorPos01 = 1f;
                _cursorDirection = -1f;
            }
            else if (_cursorPos01 <= 0f)
            {
                _cursorPos01 = 0f;
                _cursorDirection = 1f;
            }

            // Player vs AI input
            if (IsPlayerRecovering)
            {
                Keyboard kb = Keyboard.current;
                Gamepad pad = Gamepad.current;
                bool tapPressed = (kb != null && kb.spaceKey.wasPressedThisFrame) ||
                                  (pad != null && pad.buttonSouth.wasPressedThisFrame);
                if (tapPressed)
                {
                    SubmitRecoveryTap();
                    if (!_isActive) return;
                }
            }
            else
            {
                UpdateAIRecoveryAttempt(dt);
                if (!_isActive) return;
            }

            // Referee 10-Count clock (1.0 second per count)
            _countTimer -= dt;
            if (_countTimer <= 0f)
            {
                _countTimer += countIntervalSeconds;
                _currentCount++;

                ServiceHub.CombatAudio?.PlayRefereeCount(_currentCount);
                CombatEvents.RaiseKnockdownCountTicked(_targetFighterIndex, _currentCount);

                if (_currentCount >= 10)
                {
                    CompleteRecoveryFailed();
                }
            }
        }

        private void UpdateAIRecoveryAttempt(float dt)
        {
            _aiNextAttemptTimer -= dt;
            if (_aiNextAttemptTimer > 0f) return;

            // AI attempts timed reboot roughly every 1.15s - 1.95s, slower when heavily damaged
            float damageSlowdown = _targetFighter != null && _targetFighter.CurrentVitals != null
                ? (1f - _targetFighter.CurrentVitals.GetAverageIntegrity01()) * 0.75f
                : 0.2f;
            _aiNextAttemptTimer = UnityEngine.Random.Range(1.15f, 1.75f) + damageSlowdown;

            if (UnityEngine.Random.value <= _aiTapSuccessChance)
            {
                // Snap cursor inside sweet spot visually so HUD mirrors AI beat cleanly
                _cursorPos01 = _sweetSpotCenter01;
                SubmitRecoveryTap();
            }
            else
            {
                _cursorPos01 = _sweetSpotCenter01 > 0.5f ? 0.1f : 0.9f;
                SubmitRecoveryTap();
            }
        }

        private void CompleteRecoverySuccess()
        {
            int recoveredIndex = _targetFighterIndex;
            KnockdownRecoveryStyle usedStyle = _activeStyle;
            FighterController fighter = _targetFighter;

            _isActive = false;
            _targetFighter = null;

            if (fighter != null)
            {
                fighter.CompleteKnockdownWakeup();
                if (fighter.IsPlayerControlled)
                {
                    // Master Plan: +50 Bond XP comeback bonus!
                    fighter.LimbDamage?.AwardBondXp(50);
                }
            }

            CombatEvents.RaiseKnockdownRecovered(recoveredIndex, usedStyle);
            OnRecoverySucceeded?.Invoke(recoveredIndex, usedStyle);
        }

        private void CompleteRecoveryFailed()
        {
            int failedIndex = _targetFighterIndex;
            _isActive = false;
            _targetFighter = null;

            ServiceHub.CombatAudio?.PlayBell(isMatchEnd: true);
            OnRecoveryFailedStoppage?.Invoke(failedIndex, FightStoppageReason.LegFailureTenCount);
        }

        private void HandleReplayStarted(AttackHitInfo hit, float slowMoScale)
        {
            _isPausedForReplay = true;
        }

        private void HandleReplayEnded()
        {
            _isPausedForReplay = false;
        }

        private void HandleMatchEnded(int winnerIndex, FightStoppageReason reason, MatchScoreboardState scoreboard)
        {
            CancelKnockdown();
        }

        private void HandleGamePhaseChanged(GameMatchPhase previousPhase, GameMatchPhase newPhase)
        {
            if (newPhase == GameMatchPhase.HangarInspect ||
                newPhase == GameMatchPhase.MatchResult ||
                newPhase == GameMatchPhase.PitStopRepair)
            {
                CancelKnockdown();
            }
        }
    }
}

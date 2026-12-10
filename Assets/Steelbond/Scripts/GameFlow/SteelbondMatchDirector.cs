using System;
using System.Collections;
using Steelbond.AI;
using Steelbond.Arena;
using Steelbond.Audio;
using Steelbond.Cameras;
using Steelbond.Combat;
using Steelbond.Core;
using Steelbond.RobotArt;
using Steelbond.UI;
using Steelbond.VFX;
using Steelbond.Voice;
using UnityEngine;

namespace Steelbond.GameFlow
{
    [DisallowMultipleComponent]
    public class SteelbondMatchDirector : MonoBehaviour
    {
        public static SteelbondMatchDirector Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStaticInstance()
        {
            Instance = null;
        }

        [Header("Core System References (Auto-Resolved If Empty)")]
        public ArenaEnvironmentBuilder ArenaBuilder;
        public SteelbondRobotFactory RobotFactory;
        public SteelbondCameraDirector CameraDirector;
        public KnockdownReplayRecorder ReplayRecorder;
        public CombatVfxManager VfxManager;
        public ProceduralCombatAudio CombatAudio;
        public VoiceCommandManager VoiceManager;
        public WebcamShadowController ShadowController;
        public KnockdownRecoveryController KnockdownController;
        public PitStopRepairController PitStopController;
        public SteelbondHudAndMenuController HudController;

        [Header("Match Configuration")]
        public int MaxRounds = 3;
        public float RoundDurationSeconds = 120f;
        public float PitStopDurationSeconds = 60f;
        public float RoundIntroDurationSeconds = 1.6f;

        [Header("Live State")]
        [SerializeField] private MatchScoreboardState scoreboard = new MatchScoreboardState();
        [SerializeField] private RobotModelId playerModelId = RobotModelId.IroncladMkIV;
        [SerializeField] private RobotModelId opponentModelId = RobotModelId.ObsidianRex;
        [SerializeField] private ArmorInspectMode currentInspectMode = ArmorInspectMode.FullArmor;
        [SerializeField] private ArenaHazardMode currentHazardMode = ArenaHazardMode.Dry;
        [SerializeField] private bool isDummyOpponent;

        public RobotRigRefs PlayerRig { get; private set; }
        public RobotRigRefs OpponentRig { get; private set; }
        public FighterController PlayerFighter { get; private set; }
        public FighterController OpponentFighter { get; private set; }
        public OpponentBoxerAI OpponentAI { get; private set; }

        public MatchScoreboardState Scoreboard => scoreboard;
        public GameMatchPhase CurrentPhase => scoreboard != null ? scoreboard.Phase : GameMatchPhase.HangarInspect;
        public RobotModelId PlayerModelId => playerModelId;
        public RobotModelId OpponentModelId => opponentModelId;
        public ArmorInspectMode CurrentInspectMode => currentInspectMode;
        public ArenaHazardMode CurrentHazardMode => currentHazardMode;
        public bool IsDummyOpponent => isDummyOpponent;

        private Transform _fightersContainer;
        private Coroutine _phaseCoroutine;
        private Coroutine _postMatchCoroutine;
        private bool _pitStopTriggeredByQuickTest;
        private bool _matchEnded;
        private bool _isDualCompareActive;
        private readonly string[] _hotSwapLabelCache = new string[4];
        private readonly int[] _hotSwapDirections = new int[4];
        private int _lastPlayerFlashKdCount;
        private int _lastOpponentFlashKdCount;
        private int _lastPlayerSmotheredCount;
        private int _postMatchWinnerIndex = -1;
        private float _perfHudAccum;
        private ArenaMood _lastArenaMood = ArenaMood.Hangar;
        private bool _arenaMoodInitialized;
        private MusicContext _lastMusicContext = MusicContext.Hangar;
        private bool _musicContextInitialized;
        private bool _lastMusicMuted;

        public bool IsDualCompareActive => _isDualCompareActive;
        public string PostMatchSequenceStage { get; private set; } = "None";
        public bool IsEndMatchPanelVisible => HudController != null && HudController.IsMatchResultVisible;

        private void Awake()
        {
            Instance = this;
            ResolveAllSystems();
        }

        private void OnEnable()
        {
            ResolveAllSystems();
            WireHudEvents(true);
            WireCombatSystemEvents(true);
        }

        private void OnDisable()
        {
            WireHudEvents(false);
            WireCombatSystemEvents(false);
        }

        private void OnDestroy()
        {
            WireHudEvents(false);
            WireCombatSystemEvents(false);
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            ResolveAllSystems();
            SteelbondPerformanceGovernor.EnsureExists();
            ArenaAtmosphereDirector.EnsureExists();
            var music = ArenaMusicManager.EnsureExists();

            if (ArenaBuilder != null && ArenaBuilder.GeneratedRoot == null)
            {
                ArenaBuilder.BuildArena();
            }

            if (ReplayRecorder != null)
            {
                // MatchDirector orchestrates Knockdown -> SlowMoReplay -> KnockdownCount cleanly without double triggers
                ReplayRecorder.AutoTriggerOnKnockdownEvent = false;
            }

            EnsureFightersSpawned();

            if (VoiceManager != null && music != null)
            {
                music.SetVoiceMicDucking(VoiceManager.IsListening);
            }

            if (HudController != null)
            {
                HudController.BuildUiIfNeeded();
                HudController.BindVoiceManager(VoiceManager);
                HudController.BindShadowController(ShadowController);
                HudController.SetSelectedPlayerModel(playerModelId);
                HudController.SetSelectedInspectMode(currentInspectMode);
                HudController.SetSelectedHazardMode(currentHazardMode);
                HudController.SetDummyOpponentState(isDummyOpponent);
                var gov = SteelbondPerformanceGovernor.Instance;
                if (gov != null)
                {
                    HudController.SetGraphicsQualityLabel(FormatQualityTierLabel(gov.CurrentTier));
                }
                if (music != null)
                {
                    _lastMusicMuted = music.IsMuted;
                    HudController.SetMusicMutedVisual(_lastMusicMuted);
                }
            }

            SetHazardMode(currentHazardMode);
            EnterHangarInspect();
        }

        private void Update()
        {
            if (WasF11Pressed())
            {
                TogglePerfOverlay();
            }

            // Keep Hangar [F12] BGM mute visual cleanly synced (ArenaMusicManager owns the [F12] hotkey)
            var music = ArenaMusicManager.Instance;
            if (music != null && music.IsMuted != _lastMusicMuted)
            {
                _lastMusicMuted = music.IsMuted;
                HudController?.SetMusicMutedVisual(_lastMusicMuted);
            }

            // Throttled 4 Hz 0-GC telemetry update (runs ONLY while PerfTelemetryPanel is visible!)
            if (HudController != null && HudController.IsPerfOverlayVisible)
            {
                _perfHudAccum += Time.unscaledDeltaTime;
                if (_perfHudAccum >= 0.25f)
                {
                    _perfHudAccum = 0f;
                    PushPerfTelemetryToHud();
                }
            }

            UpdateArenaAtmosphereMood();

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            switch (CurrentPhase)
            {
                case GameMatchPhase.Fighting:
                    UpdateFightingRoundClock(dt);
                    PollBoxingTacticalAlerts();
                    break;

                case GameMatchPhase.KnockdownCount:
                    PushKnockdownStateToHud();
                    break;

                case GameMatchPhase.PitStopRepair:
                    PushPitStopStateToHud();
                    break;
            }
        }

        // =====================================================================
        // PUBLIC FLOW & QA CONTROL API
        // =====================================================================

        public void EnterHangarInspect()
        {
            CancelPhaseCoroutine();
            CancelPostMatchSequence();
            _matchEnded = false;
            _pitStopTriggeredByQuickTest = false;
            _isDualCompareActive = false;
            Time.timeScale = 1f;

            KnockdownController?.CancelKnockdown();
            PitStopController?.CancelPitStop();
            ReplayRecorder?.CancelReplay();
            ReplayRecorder?.StopRecording();
            CameraDirector?.ExitPostKoCamera();
            HudController?.HideDecisiveBlowReplayBanner();
            HudController?.HidePostKoBanner();
            HudController?.SetMatchResultPanelVisible(false);
            HudController?.SetCounterBuffBadge(false);
            VfxManager?.ClearAllPersistentEffects();
            CombatVfxManager.Instance?.ClearFloorBattleMarks();

            EnsureFightersSpawned();

            // Place Player showcase robot dead-center under hero spotlights; hide Opponent in Hangar
            if (PlayerRig != null)
            {
                PlayerRig.gameObject.SetActive(true);
                PlayerRig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                PlayerRig.transform.localScale = Vector3.one;
                PlayerRig.ResetAllArmorAndVisuals();
                PlayerRig.SetArmorInspectMode(currentInspectMode);
            }

            if (PlayerFighter != null)
            {
                PlayerFighter.ResetForNewRound(fullReset: true);
                PlayerFighter.BoxingAnimator?.ResetPoseImmediate();
                PlayerFighter.IsEnabled = false;
            }

            if (OpponentFighter != null)
            {
                OpponentFighter.ResetForNewRound(fullReset: true);
                OpponentFighter.BoxingAnimator?.ResetPoseImmediate();
                OpponentFighter.IsEnabled = false;
            }

            if (OpponentRig != null)
            {
                OpponentRig.ResetAllArmorAndVisuals();
                OpponentRig.gameObject.SetActive(false);
            }

            HudController?.SetChinExposedWarning(false);
            ResetBoxingAlertCounters();
            TransitionPhase(GameMatchPhase.HangarInspect);

            if (VoiceManager != null)
            {
                VoiceManager.ShowcaseModeActive = true;
            }

            if (CameraDirector != null && PlayerRig != null)
            {
                CameraDirector.SetVoiceShowcaseFocus(false);
                CameraDirector.BindFighters(PlayerRig, OpponentRig);
                CameraDirector.FocusOnGarageInspect(PlayerRig, true);
                CameraDirector.SetCameraMode(CameraMode.GarageInspect, instant: true);
            }

            if (HudController != null)
            {
                HudController.SetSelectedPlayerModel(playerModelId);
                HudController.SetSelectedInspectMode(currentInspectMode);
                HudController.SetSelectedHazardMode(currentHazardMode);
                HudController.SetDummyOpponentState(isDummyOpponent);
                HudController.SetDualCompareActive(false);
            }
        }

        public void EnterFight()
        {
            CancelPhaseCoroutine();
            CancelPostMatchSequence();
            _matchEnded = false;
            _pitStopTriggeredByQuickTest = false;
            _isDualCompareActive = false;
            Time.timeScale = 1f;
            if (VoiceManager != null) VoiceManager.ShowcaseModeActive = false;
            HudController?.SetVoiceTrainerOpen(false);
            HudController?.HideDecisiveBlowReplayBanner();
            HudController?.HidePostKoBanner();
            HudController?.SetMatchResultPanelVisible(false);
            HudController?.SetCounterBuffBadge(false);
            CameraDirector?.SetVoiceShowcaseFocus(false);
            CameraDirector?.ExitPostKoCamera();
            HudController?.SetDualCompareActive(false);

            KnockdownController?.CancelKnockdown();
            PitStopController?.CancelPitStop();
            ReplayRecorder?.CancelReplay();
            VfxManager?.ClearAllPersistentEffects();
            CombatVfxManager.Instance?.ClearFloorBattleMarks();

            EnsureFightersSpawned();

            // Guarantee distinct rival model on opponent (Ironclad/Shogun -> ObsidianRex; ObsidianRex -> IroncladMkIV)
            RobotModelId desiredOpp = GetDefaultOpponentFor(playerModelId);
            if (OpponentRig != null && OpponentRig.ModelId != desiredOpp)
            {
                opponentModelId = desiredOpp;
                RebuildFighterModel(OpponentRig, OpponentFighter, desiredOpp, isPlayer: false);
            }

            // Reset armor inspect mode to full combat armor for both fighters
            currentInspectMode = ArmorInspectMode.FullArmor;
            if (PlayerRig != null)
            {
                PlayerRig.gameObject.SetActive(true);
                PlayerRig.ResetAllArmorAndVisuals();
                PlayerRig.SetArmorInspectMode(ArmorInspectMode.FullArmor);
            }
            if (OpponentRig != null)
            {
                OpponentRig.gameObject.SetActive(true);
                OpponentRig.ResetAllArmorAndVisuals();
                OpponentRig.SetArmorInspectMode(ArmorInspectMode.FullArmor);
            }

            PositionFightersForRoundStart();

            if (PlayerFighter != null)
            {
                PlayerFighter.Initialize(0, PlayerRig, OpponentRig != null ? OpponentRig.transform : null, isPlayerControlled: true);
                PlayerFighter.ResetForNewRound(fullReset: true);
                PlayerFighter.IsEnabled = true;
            }
            if (OpponentFighter != null)
            {
                OpponentFighter.Initialize(1, OpponentRig, PlayerRig != null ? PlayerRig.transform : null, isPlayerControlled: false);
                OpponentFighter.ResetForNewRound(fullReset: true);
                OpponentFighter.IsEnabled = true;
            }

            if (OpponentAI != null)
            {
                OpponentAI.Bind(OpponentFighter, PlayerFighter);
                OpponentAI.SetTrainingDummy(isDummyOpponent);
            }

            RebindSupportSystems();

            scoreboard = new MatchScoreboardState
            {
                CurrentRound = 1,
                MaxRounds = Mathf.Max(1, MaxRounds),
                RoundDurationSeconds = RoundDurationSeconds,
                RoundTimeRemaining = RoundDurationSeconds,
                Phase = GameMatchPhase.RoundIntro,
                HazardMode = currentHazardMode,
                StoppageReason = FightStoppageReason.None,
                WinnerIndex = -1,
                StoppageSummary = string.Empty
            };

            HudController?.UpdateScoreboard(scoreboard);
            CombatEvents.RaiseRoundChanged(scoreboard.CurrentRound, scoreboard.MaxRounds);
            CombatEvents.RaiseArenaHazardChanged(currentHazardMode);

            if (CameraDirector != null)
            {
                CameraDirector.SetCameraMode(CameraMode.ThirdPersonFighter, instant: false);
            }

            ReplayRecorder?.BeginRecording(PlayerRig, OpponentRig);
            ResetBoxingAlertCounters();
            HudController?.SetChinExposedWarning(false);
            _phaseCoroutine = StartCoroutine(RoundIntroSequenceCoroutine(scoreboard.CurrentRound));
        }

        public void Rematch()
        {
            EnterFight();
        }

        public void SelectPlayerModel(RobotModelId modelId)
        {
            playerModelId = modelId;
            opponentModelId = GetDefaultOpponentFor(modelId);

            EnsureFightersSpawned();

            if (PlayerRig != null && PlayerRig.ModelId != playerModelId)
            {
                RebuildFighterModel(PlayerRig, PlayerFighter, playerModelId, isPlayer: true);
                PlayerRig.SetArmorInspectMode(currentInspectMode);
            }

            if (OpponentRig != null && OpponentRig.ModelId != opponentModelId)
            {
                bool wasActive = OpponentRig.gameObject.activeSelf;
                OpponentRig.gameObject.SetActive(true);
                RebuildFighterModel(OpponentRig, OpponentFighter, opponentModelId, isPlayer: false);
                if (!wasActive && CurrentPhase == GameMatchPhase.HangarInspect)
                {
                    OpponentRig.gameObject.SetActive(false);
                }
            }

            RebindSupportSystems();
            if (CurrentPhase == GameMatchPhase.HangarInspect)
            {
                if (_isDualCompareActive)
                {
                    SetDualCompareMode(true);
                }
                else if (HudController != null && HudController.IsVoiceTrainerOpen && CameraDirector != null && PlayerRig != null)
                {
                    CameraDirector.FocusOnGarageInspect(PlayerRig, true);
                    CameraDirector.SetVoiceShowcaseFocus(true);
                }
                else if (CameraDirector != null && PlayerRig != null)
                {
                    CameraDirector.FocusOnGarageInspect(PlayerRig, true);
                }
            }

            HudController?.SetSelectedPlayerModel(playerModelId);
        }

        public void SetInspectMode(ArmorInspectMode mode)
        {
            currentInspectMode = mode;
            if (PlayerRig != null)
            {
                if (RobotFactory != null) RobotFactory.ApplyInspectMode(PlayerRig, mode);
                else PlayerRig.SetArmorInspectMode(mode);
            }
            if (_isDualCompareActive && OpponentRig != null)
            {
                if (RobotFactory != null) RobotFactory.ApplyInspectMode(OpponentRig, mode);
                else OpponentRig.SetArmorInspectMode(mode);
            }
            HudController?.SetSelectedInspectMode(mode);
        }

        public void FocusInspectPreset(string preset)
        {
            bool wantsDual = !string.IsNullOrEmpty(preset) &&
                             preset.IndexOf("dual", StringComparison.OrdinalIgnoreCase) >= 0;
            if (wantsDual)
            {
                SetDualCompareMode(true);
                return;
            }

            if (_isDualCompareActive)
            {
                SetDualCompareMode(false);
            }
            CameraDirector?.FocusInspectPreset(preset);
        }

        public void SetDualCompareMode(bool active)
        {
            if (CurrentPhase != GameMatchPhase.HangarInspect)
            {
                EnterHangarInspect();
            }

            _isDualCompareActive = active;
            EnsureFightersSpawned();

            if (active)
            {
                HudController?.SetVoiceTrainerOpen(false);
                CameraDirector?.SetVoiceShowcaseFocus(false);

                RobotModelId desiredOpp = GetDefaultOpponentFor(playerModelId);
                if (OpponentRig != null && OpponentRig.ModelId != desiredOpp)
                {
                    opponentModelId = desiredOpp;
                    OpponentRig.gameObject.SetActive(true);
                    RebuildFighterModel(OpponentRig, OpponentFighter, desiredOpp, isPlayer: false);
                }

                if (PlayerRig != null)
                {
                    PlayerRig.gameObject.SetActive(true);
                    PlayerRig.transform.SetPositionAndRotation(new Vector3(-1.05f, 0f, 0f), Quaternion.Euler(0f, 12f, 0f));
                    PlayerRig.SetArmorInspectMode(currentInspectMode);
                }
                if (OpponentRig != null)
                {
                    OpponentRig.gameObject.SetActive(true);
                    OpponentRig.transform.SetPositionAndRotation(new Vector3(1.05f, 0f, 0f), Quaternion.Euler(0f, -12f, 0f));
                    OpponentRig.ResetAllArmorAndVisuals();
                    OpponentRig.SetArmorInspectMode(currentInspectMode);
                }
                PlayerFighter?.BoxingAnimator?.ResetPoseImmediate();
                OpponentFighter?.BoxingAnimator?.ResetPoseImmediate();

                RebindSupportSystems();
                CameraDirector?.FocusInspectPreset("DualCompare");
            }
            else
            {
                if (PlayerRig != null)
                {
                    PlayerRig.gameObject.SetActive(true);
                    PlayerRig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    PlayerRig.SetArmorInspectMode(currentInspectMode);
                }
                if (OpponentRig != null)
                {
                    OpponentRig.gameObject.SetActive(false);
                }
                if (CameraDirector != null && PlayerRig != null)
                {
                    CameraDirector.SetDualCompareFocus(false);
                    CameraDirector.FocusOnGarageInspect(PlayerRig, true);
                    CameraDirector.FocusInspectPreset("Full");
                }
            }

            HudController?.SetDualCompareActive(_isDualCompareActive);
        }

        public void TriggerHangarShowcaseFlex()
        {
            if (CurrentPhase != GameMatchPhase.HangarInspect) return;

            if (PlayerRig != null && PlayerRig.gameObject.activeInHierarchy)
            {
                PlayerFighter?.BoxingAnimator?.TriggerHangarShowcaseFlex();
            }

            if (_isDualCompareActive && OpponentRig != null && OpponentRig.gameObject.activeInHierarchy)
            {
                OpponentFighter?.BoxingAnimator?.TriggerHangarShowcaseFlex();
            }
        }

        public void TriggerHangarZeusStalkPreview()
        {
            if (CurrentPhase != GameMatchPhase.HangarInspect) return;

            if (PlayerRig != null && PlayerRig.gameObject.activeInHierarchy)
            {
                Vector3 startPos = _isDualCompareActive ? new Vector3(-1.05f, 0f, 0f) : Vector3.zero;
                Quaternion startRot = _isDualCompareActive ? Quaternion.Euler(0f, 12f, 0f) : Quaternion.identity;
                PlayerRig.transform.SetPositionAndRotation(startPos, startRot);
                Vector3 lookBackTarget = startPos + (startRot * Vector3.forward) * 2.2f;
                PlayerFighter?.PlayVictoryStalkAndTurnBack(lookBackTarget);
            }

            if (_isDualCompareActive && OpponentRig != null && OpponentRig.gameObject.activeInHierarchy)
            {
                Vector3 oppStart = new Vector3(1.05f, 0f, 0f);
                Quaternion oppRot = Quaternion.Euler(0f, -12f, 0f);
                OpponentRig.transform.SetPositionAndRotation(oppStart, oppRot);
                Vector3 oppLookBack = oppStart + (oppRot * Vector3.forward) * 2.2f;
                OpponentFighter?.PlayVictoryStalkAndTurnBack(oppLookBack);
            }
        }

        public void ToggleShadowMode()
        {
            if (ShadowController == null) ResolveAllSystems();
            ShadowController?.ToggleShadowMode();
        }

        public void TogglePerfOverlay()
        {
            if (HudController == null) ResolveAllSystems();
            if (HudController == null) return;
            bool next = !HudController.IsPerfOverlayVisible;
            HudController.SetPerfOverlayVisible(next);
            if (next)
            {
                _perfHudAccum = 0f;
                PushPerfTelemetryToHud();
            }
        }

        public void CycleGraphicsPreset()
        {
            var gov = SteelbondPerformanceGovernor.EnsureExists();
            gov.CycleQualityTier();
            HudController?.SetGraphicsQualityLabel(FormatQualityTierLabel(gov.CurrentTier));
            if (HudController != null && HudController.IsPerfOverlayVisible)
            {
                PushPerfTelemetryToHud();
            }
        }

        public void ToggleArenaMusicMute()
        {
            var music = ArenaMusicManager.EnsureExists();
            music.ToggleMute();
            _lastMusicMuted = music.IsMuted;
            HudController?.SetMusicMutedVisual(_lastMusicMuted);
        }

        public void SetShadowModeActive(bool active)
        {
            if (ShadowController == null) ResolveAllSystems();
            ShadowController?.SetShadowModeActive(active);
        }

        private void HandleShadowPoseFrameSampled(ShadowPoseFrame frame)
        {
            if (PlayerFighter == null) return;
            if (CurrentPhase == GameMatchPhase.HangarInspect || CurrentPhase == GameMatchPhase.Fighting)
            {
                PlayerFighter.ApplyShadowPoseFrame(frame);
            }
        }

        private void HandleVoiceStudioToggled(bool open)
        {
            if (CurrentPhase != GameMatchPhase.HangarInspect) return;

            if (open)
            {
                if (_isDualCompareActive)
                {
                    SetDualCompareMode(false);
                }
                if (VoiceManager != null) VoiceManager.ShowcaseModeActive = true;
                CameraDirector?.SetVoiceShowcaseFocus(true);
            }
            else
            {
                CameraDirector?.SetVoiceShowcaseFocus(false);
            }
        }

        public void SetHazardMode(ArenaHazardMode mode)
        {
            currentHazardMode = mode;
            if (scoreboard != null) scoreboard.HazardMode = mode;
            ArenaBuilder?.SetHazardMode(mode);
            VfxManager?.SetArenaHazardVfx(mode);
            CombatAudio?.SetArenaAmbience(mode);
            CombatEvents.RaiseArenaHazardChanged(mode);
            HudController?.SetSelectedHazardMode(mode);
        }

        public void SetDummyOpponent(bool dummyMode)
        {
            isDummyOpponent = dummyMode;
            if (OpponentAI != null) OpponentAI.SetTrainingDummy(dummyMode);
            HudController?.SetDummyOpponentState(dummyMode);
        }

        public void SetCameraMode(CameraMode mode)
        {
            CameraDirector?.SetCameraMode(mode, instant: false);
        }

        public void TriggerTestPitStop()
        {
            if (CurrentPhase != GameMatchPhase.Fighting && CurrentPhase != GameMatchPhase.RoundIntro)
            {
                return;
            }

            // Ensure realistic sample limb wear if player triggers F6 before taking hits
            if (PlayerFighter != null && PlayerFighter.LimbDamage != null && PlayerFighter.CurrentVitals != null)
            {
                if (PlayerFighter.CurrentVitals.GetAverageIntegrity01() > 0.92f)
                {
                    PlayerFighter.ApplyTestDamage(BodyPartId.LeftArm, 46f);
                    PlayerFighter.ApplyTestDamage(BodyPartId.TorsoCore, 34f);
                    PlayerFighter.ApplyTestDamage(BodyPartId.Head, 26f);
                }
            }

            _pitStopTriggeredByQuickTest = true;
            BeginPitStopPhase();
        }

        public void TriggerTestKnockdown(int targetFighterIndex = 1)
        {
            if (CurrentPhase != GameMatchPhase.Fighting) return;
            FighterController target = targetFighterIndex == 0 ? PlayerFighter : OpponentFighter;
            target?.ForceTestKnockdown(BodyPartId.Head);
        }

        public void TriggerTestHeadDamageForCockpit(float damage = 65f)
        {
            if (PlayerFighter == null) return;
            PlayerFighter.ApplyTestDamage(BodyPartId.Head, damage);
            HudController?.SetCockpitCrackLevel(PlayerFighter.CurrentVitals != null ? PlayerFighter.CurrentVitals.Head.Damage01 : damage / 100f);
        }

        // =====================================================================
        // INTERNAL LIFECYCLE & PHASE TRANSITIONS
        // =====================================================================

        private void TransitionPhase(GameMatchPhase next)
        {
            GameMatchPhase prev = scoreboard.Phase;
            scoreboard.Phase = next;

            PlayerFighter?.SetMatchPhase(next);
            OpponentFighter?.SetMatchPhase(next);
            HudController?.SetPhase(next);
            CombatEvents.RaiseGamePhaseChanged(prev, next);
        }

        private IEnumerator RoundIntroSequenceCoroutine(int roundNum)
        {
            TransitionPhase(GameMatchPhase.RoundIntro);
            HudController?.ShowRoundIntroBanner(roundNum, scoreboard.MaxRounds, "CHUẨN BỊ CHIẾN ĐẤU!");
            CombatAudio?.PlayBell(isMatchEnd: false);

            yield return new WaitForSeconds(RoundIntroDurationSeconds * 0.65f);
            HudController?.ShowRoundIntroBanner(roundNum, scoreboard.MaxRounds, "BẮT ĐẦU!  (FIGHT!)");
            yield return new WaitForSeconds(RoundIntroDurationSeconds * 0.35f);

            _phaseCoroutine = null;
            if (!_matchEnded)
            {
                TransitionPhase(GameMatchPhase.Fighting);
            }
        }

        private void UpdateFightingRoundClock(float dt)
        {
            if (_matchEnded) return;

            scoreboard.RoundTimeRemaining = Mathf.Max(0f, scoreboard.RoundTimeRemaining - dt);
            HudController?.UpdateScoreboard(scoreboard);

            if (scoreboard.RoundTimeRemaining <= 0f)
            {
                HandleRoundTimeExpired();
            }
        }

        private void HandleRoundTimeExpired()
        {
            CombatAudio?.PlayBell(isMatchEnd: false);
            PlayerFighter?.LimbDamage?.AwardBondXp(35);

            if (scoreboard.CurrentRound < scoreboard.MaxRounds)
            {
                _pitStopTriggeredByQuickTest = false;
                BeginPitStopPhase();
            }
            else
            {
                int winnerIdx = 0;
                int pScore = 30;
                int oScore = 27;
                string summary = "Hết thời gian thi đấu — Thắng bằng tính điểm giám khảo.";

                if (PlayerFighter != null && OpponentFighter != null)
                {
                    LimbDamageController.EvaluateDecisionPoints(
                        PlayerFighter.LimbDamage,
                        OpponentFighter.LimbDamage,
                        out winnerIdx,
                        out pScore,
                        out oScore,
                        out summary);
                }

                scoreboard.PlayerScore = pScore;
                scoreboard.OpponentScore = oScore;
                EndMatch(winnerIdx, FightStoppageReason.DecisionPoints, summary);
            }
        }

        private void BeginPitStopPhase()
        {
            CancelPhaseCoroutine();
            KnockdownController?.CancelKnockdown();
            ReplayRecorder?.CancelReplay();
            ReplayRecorder?.StopRecording();

            TransitionPhase(GameMatchPhase.PitStopRepair);

            if (CameraDirector != null && PlayerRig != null)
            {
                CameraDirector.FocusOnGarageInspect(PlayerRig, true);
            }

            if (PitStopController != null && PlayerFighter != null)
            {
                PitStopController.BeginPitStop(PlayerFighter.LimbDamage, scoreboard.CurrentRound, PitStopDurationSeconds, spareHotSwapParts: 2);
                PushPitStopStateToHud();
            }
        }

        private void HandlePitStopFinished(RepairSessionState completedSession)
        {
            if (_matchEnded || CurrentPhase != GameMatchPhase.PitStopRepair) return;

            // Give opponent realistic corner repair between real rounds (within its degraded UFC-5 MaxHealCap)
            if (!_pitStopTriggeredByQuickTest && OpponentFighter != null && OpponentFighter.LimbDamage != null)
            {
                OpponentFighter.LimbDamage.CoolCore(45f);
                OpponentFighter.LimbDamage.RestorePartIntegrity(BodyPartId.Head, 16f, true);
                OpponentFighter.LimbDamage.RestorePartIntegrity(BodyPartId.TorsoCore, 18f, true);
                OpponentFighter.LimbDamage.RestorePartIntegrity(BodyPartId.LeftArm, 15f, true);
                OpponentFighter.LimbDamage.RestorePartIntegrity(BodyPartId.RightArm, 15f, true);
                OpponentFighter.LimbDamage.RestorePartIntegrity(BodyPartId.Legs, 15f, true);
            }

            if (!_pitStopTriggeredByQuickTest)
            {
                scoreboard.CurrentRound = Mathf.Min(scoreboard.MaxRounds, scoreboard.CurrentRound + 1);
                scoreboard.RoundTimeRemaining = scoreboard.RoundDurationSeconds;
                CombatEvents.RaiseRoundChanged(scoreboard.CurrentRound, scoreboard.MaxRounds);
            }
            _pitStopTriggeredByQuickTest = false;

            PositionFightersForRoundStart();
            PlayerFighter?.ResetForNewRound(fullReset: false);
            OpponentFighter?.ResetForNewRound(fullReset: false);
            OpponentAI?.ResetTransientAIState();

            if (CameraDirector != null)
            {
                CameraDirector.SetCameraMode(CameraMode.ThirdPersonFighter, instant: false);
            }

            ReplayRecorder?.BeginRecording(PlayerRig, OpponentRig);
            HudController?.UpdateScoreboard(scoreboard);
            _phaseCoroutine = StartCoroutine(RoundIntroSequenceCoroutine(scoreboard.CurrentRound));
        }

        private void HandleFighterKnockdown(FighterController knockedFighter, BodyPartId causePart, AttackHitInfo hitInfo)
        {
            if (_matchEnded || knockedFighter == null) return;
            PollBoxingTacticalAlerts();
            HudController?.SetChinExposedWarning(false);

            if (knockedFighter.FighterIndex == 0) scoreboard.PlayerKnockdowns++;
            else scoreboard.OpponentKnockdowns++;

            VfxManager?.SpawnKnockdownShockwave(knockedFighter.transform.position);
            CombatAudio?.PlayKnockdownThud(knockedFighter.transform.position);

            if (KnockdownController != null)
            {
                KnockdownController.BeginKnockdownSequence(knockedFighter, causePart, hitInfo);
                // If 4th knockdown immediately caused TKO, match is already ended
                if (_matchEnded) return;
            }

            CancelPhaseCoroutine();
            _phaseCoroutine = StartCoroutine(LaunchKnockdownReplayCoroutine(hitInfo));
        }

        private IEnumerator LaunchKnockdownReplayCoroutine(AttackHitInfo hitInfo)
        {
            // Brief 0.25s fall moment so knockdown motion enters ring buffer cleanly
            yield return new WaitForSeconds(0.25f);
            _phaseCoroutine = null;

            if (_matchEnded) yield break;

            if (ReplayRecorder != null && ReplayRecorder.IsRecording)
            {
                TransitionPhase(GameMatchPhase.SlowMoReplay);
                ReplayRecorder.PlayKnockdownReplay(hitInfo, 3.0f, 0.28f, HandleReplayCompleted);
            }
            else
            {
                HandleReplayCompleted();
            }
        }

        private void HandleReplayCompleted()
        {
            if (_matchEnded) return;

            if (KnockdownController != null && KnockdownController.IsActive)
            {
                TransitionPhase(GameMatchPhase.KnockdownCount);
                PushKnockdownStateToHud();
            }
            else
            {
                TransitionPhase(GameMatchPhase.Fighting);
            }
        }

        private void HandleKnockdownRecovered(int recoveredFighterIndex, KnockdownRecoveryStyle style)
        {
            if (_matchEnded) return;

            // Ensure clean boxing separation on wakeup so robots don't clip into each other
            if (PlayerRig != null && OpponentRig != null)
            {
                Vector3 delta = OpponentRig.transform.position - PlayerRig.transform.position;
                delta.y = 0f;
                if (delta.magnitude < 2.1f)
                {
                    Vector3 dir = delta.sqrMagnitude > 0.01f ? delta.normalized : Vector3.forward;
                    Vector3 mid = (PlayerRig.transform.position + OpponentRig.transform.position) * 0.5f;
                    PlayerRig.transform.position = ClampToRing(mid - dir * 1.15f);
                    OpponentRig.transform.position = ClampToRing(mid + dir * 1.15f);
                }
            }

            TransitionPhase(GameMatchPhase.Fighting);
        }

        private void HandleFighterStoppage(int loserFighterIndex, FightStoppageReason reason)
        {
            if (_matchEnded) return;
            int winnerIdx = loserFighterIndex == 0 ? 1 : 0;
            EndMatch(winnerIdx, reason, BuildStoppageSummary(loserFighterIndex, reason));
        }

        private void EndMatch(int winnerIndex, FightStoppageReason reason, string summary)
        {
            if (_matchEnded) return;
            PollBoxingTacticalAlerts();
            HudController?.SetChinExposedWarning(false);
            _matchEnded = true;
            _postMatchWinnerIndex = winnerIndex;

            CancelPhaseCoroutine();
            CancelPostMatchSequence();
            KnockdownController?.CancelKnockdown();
            // Cancel any pending/active mid-round replay cleanly to avoid double-replay!
            ReplayRecorder?.CancelReplay();

            scoreboard.WinnerIndex = winnerIndex;
            scoreboard.StoppageReason = reason;
            scoreboard.StoppageSummary = summary;

            if (winnerIndex == 0)
            {
                PlayerFighter?.LimbDamage?.AwardBondXp(40);
            }

            FighterController winnerFighter = winnerIndex == 0 ? PlayerFighter : OpponentFighter;
            FighterController loserFighter = winnerIndex == 0 ? OpponentFighter : PlayerFighter;
            int victimIndex = winnerIndex == 0 ? 1 : 0;

            // Freeze decisive finishing blow snapshot immediately (captures ~1.05s pre-impact + ~1.30s live collapse during Phase 1!)
            bool shouldCaptureDecisive = reason != FightStoppageReason.DecisionPoints && ReplayRecorder != null;
            if (shouldCaptureDecisive)
            {
                RobotRigRefs loserRig = victimIndex == 0 ? PlayerRig : OpponentRig;
                Vector3 hitPos = winnerFighter != null && winnerFighter.LastHitWorldPosition.sqrMagnitude > 0.001f
                    ? winnerFighter.LastHitWorldPosition
                    : (loserRig != null && loserRig.Head != null
                        ? loserRig.Head.position
                        : (loserFighter != null ? loserFighter.transform.position + Vector3.up * 1.4f : new Vector3(0f, 1.4f, 0f)));
                string atkVi = winnerFighter != null && !string.IsNullOrWhiteSpace(winnerFighter.LastAttackDisplayNameVi)
                    ? winnerFighter.LastAttackDisplayNameVi
                    : "ĐÒN QUYẾT ĐỊNH";
                string tgtVi = winnerFighter != null && !string.IsNullOrWhiteSpace(winnerFighter.LastHitTargetDisplayNameVi)
                    ? winnerFighter.LastHitTargetDisplayNameVi
                    : "GIÁP CHÍNH";
                ReplayRecorder.CaptureDecisiveBlow(hitPos, winnerIndex, victimIndex, atkVi, tgtVi);
            }

            // Stop rolling ring-buffer overwrite (post-impact decisive collapse frames continue appending cleanly during Phase 1!)
            ReplayRecorder?.StopRecording();

            // Disable further combat attacks/AI while letting defeated fighter collapse and winner stalk away
            if (PlayerFighter != null) PlayerFighter.IsEnabled = false;
            if (OpponentFighter != null) OpponentFighter.IsEnabled = false;

            // Iconic Real Steel Zeus post-fight slow stalk away + 65-deg over-the-shoulder stare!
            if (winnerFighter != null && loserFighter != null)
            {
                winnerFighter.PlayVictoryStalkAndTurnBack(loserFighter.transform.position);
            }

            CombatAudio?.PlayBell(isMatchEnd: true);

            // Transition to MatchResult phase with MatchResultPanel STRICTLY HIDDEN until Phase 3 completes!
            HudController?.SetMatchResultPanelVisible(false);
            TransitionPhase(GameMatchPhase.MatchResult);

            _postMatchCoroutine = StartCoroutine(RunPostMatchFinishSequenceCoroutine(winnerIndex, reason, summary, winnerFighter, loserFighter));
        }

        private IEnumerator RunPostMatchFinishSequenceCoroutine(
            int winnerIndex,
            FightStoppageReason reason,
            string summary,
            FighterController winnerFighter,
            FighterController loserFighter)
        {
            Transform loserTr = loserFighter != null ? loserFighter.transform : (OpponentRig != null ? OpponentRig.transform : null);
            Transform winnerTr = winnerFighter != null ? winnerFighter.transform : (PlayerRig != null ? PlayerRig.transform : null);

            // PHASE 1 — PostKoFallHold (2.4s unscaled real-time, MatchResultPanel STRICTLY HIDDEN!)
            PostMatchSequenceStage = "PostKoFallHold";
            HudController?.SetMatchResultPanelVisible(false);
            HudController?.ShowPostKoBanner($"●  {GetStoppageBannerHeadline(reason)}");
            if (CameraDirector != null && loserTr != null && winnerTr != null)
            {
                CameraDirector.EnterPostKoFallHoldCamera(loserTr, winnerTr);
            }
            yield return new WaitForSecondsRealtime(2.4f);

            // PHASE 2 — DecisiveBlowReplay (Automatic 0.24x slow-mo replay, MatchResultPanel STILL HIDDEN!)
            HudController?.HidePostKoBanner();
            if (ReplayRecorder != null && ReplayRecorder.HasSavedDecisiveBlow)
            {
                PostMatchSequenceStage = "DecisiveBlowReplay";
                HudController?.SetMatchResultPanelVisible(false);
                bool replayFinished = false;
                ReplayRecorder.StartSavedDecisiveBlowReplay(() => replayFinished = true, 0.24f);
                HudController?.ShowDecisiveBlowReplayBanner(ReplayRecorder.DecisiveBlowHeadlineVi);

                while (!replayFinished)
                {
                    yield return null;
                }

                HudController?.HideDecisiveBlowReplayBanner();
                Time.timeScale = 1f;
            }

            // PHASE 3 — PostReplayHold (1.4s unscaled real-time, MatchResultPanel STILL HIDDEN!) -> EndMatchShown
            PostMatchSequenceStage = "PostReplayHold";
            HudController?.SetMatchResultPanelVisible(false);
            if (CameraDirector != null && loserTr != null && winnerTr != null)
            {
                CameraDirector.EnterPostKoFallHoldCamera(loserTr, winnerTr);
            }
            yield return new WaitForSecondsRealtime(1.4f);

            // Reveal delayed End-Match summary window!
            PostMatchSequenceStage = "EndMatchShown";
            _postMatchCoroutine = null;
            bool hasDecisive = ReplayRecorder != null && ReplayRecorder.HasSavedDecisiveBlow;
            HudController?.ShowMatchResult(winnerIndex, reason, scoreboard, hasDecisive);
            CombatEvents.RaiseMatchEnded(winnerIndex, reason, scoreboard.Clone());
        }

        /// <summary>
        /// Wave 16 — On-demand re-watch of the saved decisive finishing blow from the End-Match menu.
        /// </summary>
        public void WatchDecisiveBlowReplayAgain()
        {
            if (!_matchEnded || ReplayRecorder == null || !ReplayRecorder.HasSavedDecisiveBlow || ReplayRecorder.IsPlayingReplay)
                return;

            if (_postMatchCoroutine != null)
            {
                StopCoroutine(_postMatchCoroutine);
                _postMatchCoroutine = null;
            }
            _postMatchCoroutine = StartCoroutine(WatchDecisiveBlowReplayAgainCoroutine());
        }

        private IEnumerator WatchDecisiveBlowReplayAgainCoroutine()
        {
            PostMatchSequenceStage = "DecisiveBlowReplay";
            HudController?.SetMatchResultPanelVisible(false);

            bool done = false;
            ReplayRecorder.StartSavedDecisiveBlowReplay(() => done = true, 0.24f);
            HudController?.ShowDecisiveBlowReplayBanner(ReplayRecorder.DecisiveBlowHeadlineVi);

            while (!done)
            {
                yield return null;
            }

            HudController?.HideDecisiveBlowReplayBanner();
            Time.timeScale = 1f;

            FighterController winnerFighter = _postMatchWinnerIndex == 0 ? PlayerFighter : OpponentFighter;
            FighterController loserFighter = _postMatchWinnerIndex == 0 ? OpponentFighter : PlayerFighter;
            if (CameraDirector != null && winnerFighter != null && loserFighter != null)
            {
                CameraDirector.EnterPostKoFallHoldCamera(loserFighter.transform, winnerFighter.transform);
            }

            PostMatchSequenceStage = "EndMatchShown";
            _postMatchCoroutine = null;
            HudController?.SetMatchResultPanelVisible(true);
        }

        private void CancelPostMatchSequence()
        {
            if (_postMatchCoroutine != null)
            {
                StopCoroutine(_postMatchCoroutine);
                _postMatchCoroutine = null;
            }
            PostMatchSequenceStage = "None";
        }

        private static string GetStoppageBannerHeadline(FightStoppageReason reason)
        {
            switch (reason)
            {
                case FightStoppageReason.CoreOverheatKO: return "KNOCKOUT!  —  QUÁ NHIỆT LÒ PHẢN ỨNG";
                case FightStoppageReason.HeadOverloadKO: return "KNOCKOUT!  —  QUÁ TẢI CẢM BIẾN ĐẦU";
                case FightStoppageReason.LegFailureTenCount: return "KNOCKOUT!  —  ĐẾM 10 KHÔNG GƯỢNG DẬY";
                case FightStoppageReason.TechnicalInspectionTKO: return "TKO!  —  DỪNG TRẬN KỸ THUẬT";
                default: return "HẾT GIỜ!  —  TÍNH ĐIỂM TRỌNG TÀI";
            }
        }

        private void ResetBoxingAlertCounters()
        {
            _lastPlayerFlashKdCount = PlayerFighter != null ? PlayerFighter.FlashKnockdownCount : 0;
            _lastOpponentFlashKdCount = OpponentFighter != null ? OpponentFighter.FlashKnockdownCount : 0;
            _lastPlayerSmotheredCount = PlayerFighter != null ? PlayerFighter.SmotheredPunchCount : 0;
        }

        private void PollBoxingTacticalAlerts()
        {
            if (HudController == null) return;

            bool chinExposed = CurrentPhase == GameMatchPhase.Fighting &&
                               PlayerFighter != null &&
                               !PlayerFighter.IsKnockedDown &&
                               PlayerFighter.IsChinExposedInDanger;
            HudController.SetChinExposedWarning(chinExposed);

            bool counterActive = CurrentPhase == GameMatchPhase.Fighting &&
                                 PlayerFighter != null &&
                                 PlayerFighter.IsCounterBuffActive;
            HudController.SetCounterBuffBadge(counterActive);

            if (PlayerFighter != null)
            {
                int pFlash = PlayerFighter.FlashKnockdownCount;
                if (pFlash > _lastPlayerFlashKdCount)
                {
                    _lastPlayerFlashKdCount = pFlash;
                    HudController.ShowFlashChinKnockdownCallout(0);
                }

                int pSmother = PlayerFighter.SmotheredPunchCount;
                if (pSmother > _lastPlayerSmotheredCount)
                {
                    _lastPlayerSmotheredCount = pSmother;
                    HudController.ShowSmotheredPunchAlert();
                }
            }

            if (OpponentFighter != null)
            {
                int oFlash = OpponentFighter.FlashKnockdownCount;
                if (oFlash > _lastOpponentFlashKdCount)
                {
                    _lastOpponentFlashKdCount = oFlash;
                    HudController.ShowFlashChinKnockdownCallout(1);
                }
            }
        }

        private void HandleHitLandedForStats(AttackHitInfo hit)
        {
            if (hit.WasBlocked) return;
            if (hit.AttackerIndex == 0) scoreboard.PlayerCleanHits++;
            else if (hit.AttackerIndex == 1) scoreboard.OpponentCleanHits++;
        }

        // =====================================================================
        // HUD TELEMETRY PUSHERS
        // =====================================================================

        private void PushKnockdownStateToHud()
        {
            if (HudController == null || KnockdownController == null) return;
            HudController.UpdateKnockdownHud(
                KnockdownController.IsActive,
                KnockdownController.TargetFighterIndex,
                Mathf.Max(1, KnockdownController.CurrentCount),
                KnockdownController.ActiveStyle,
                KnockdownController.CursorPos01,
                KnockdownController.SweetSpotMin01,
                KnockdownController.SweetSpotMax01,
                KnockdownController.TapsCompleted,
                KnockdownController.TapsRequired);
        }

        private void PushPitStopStateToHud()
        {
            if (HudController == null || PitStopController == null) return;

            int[] seq = PitStopController.JointSwapSequence;
            if (seq != null && seq.Length == 4)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (_hotSwapLabelCache[i] != null && _hotSwapDirections[i] == seq[i]) continue;
                    _hotSwapDirections[i] = seq[i];
                    _hotSwapLabelCache[i] = $"{i + 1}. {DirectionToLabel(seq[i])}";
                }
            }

            HudController.UpdatePitStopHud(
                PitStopController.CurrentSession,
                PlayerFighter != null ? PlayerFighter.CurrentVitals : null,
                PitStopController.GaugeValue01,
                PitStopController.TargetBandMin01,
                PitStopController.TargetBandMax01,
                PitStopController.StatusHintText,
                PitStopController.JointSwapStepIndex,
                _hotSwapLabelCache);
        }

        private static string DirectionToLabel(int dir)
        {
            switch (dir)
            {
                case PitStopRepairController.DirUp: return "[W] ▲";
                case PitStopRepairController.DirRight: return "[D] ▶";
                case PitStopRepairController.DirDown: return "[S] ▼";
                case PitStopRepairController.DirLeft: return "[A] ◀";
                default: return "[W] ▲";
            }
        }

        // =====================================================================
        // FIGHTER SPAWNING & WIRING
        // =====================================================================

        private void EnsureFightersSpawned()
        {
            if (_fightersContainer == null)
            {
                var existing = GameObject.Find("SteelbondFighters");
                _fightersContainer = existing != null ? existing.transform : new GameObject("SteelbondFighters").transform;
            }

            if (PlayerRig == null)
            {
                var existingRigs = FindObjectsByType<RobotRigRefs>();
                for (int i = 0; i < existingRigs.Length; i++)
                {
                    if (existingRigs[i] == null) continue;
                    if (existingRigs[i].FighterIndex == 0 && PlayerRig == null) PlayerRig = existingRigs[i];
                    else if (existingRigs[i].FighterIndex == 1 && OpponentRig == null) OpponentRig = existingRigs[i];
                }
            }

            IRobotFactory factory = RobotFactory != null ? RobotFactory : ServiceHub.RobotFactory;
            if (factory == null)
            {
                Debug.LogError("[SteelbondMatchDirector] No IRobotFactory found in scene!");
                return;
            }

            if (PlayerRig == null)
            {
                PlayerRig = factory.BuildRobot(playerModelId, 0, Vector3.zero, Quaternion.identity, _fightersContainer);
            }

            if (OpponentRig == null)
            {
                OpponentRig = factory.BuildRobot(opponentModelId, 1, new Vector3(0f, 0f, 2.0f), Quaternion.Euler(0f, 180f, 0f), _fightersContainer);
            }

            PlayerFighter = EnsureFighterComponents(PlayerRig, isPlayer: true);
            OpponentFighter = EnsureFighterComponents(OpponentRig, isPlayer: false);

            OpponentAI = OpponentRig.GetComponent<OpponentBoxerAI>();
            if (OpponentAI == null) OpponentAI = OpponentRig.gameObject.AddComponent<OpponentBoxerAI>();

            PlayerFighter.Initialize(0, PlayerRig, OpponentRig.transform, isPlayerControlled: true);
            OpponentFighter.Initialize(1, OpponentRig, PlayerRig.transform, isPlayerControlled: false);
            OpponentAI.Bind(OpponentFighter, PlayerFighter);
            OpponentAI.SetTrainingDummy(isDummyOpponent);

            WireFighterEvents(PlayerFighter, true);
            WireFighterEvents(OpponentFighter, true);
            RebindSupportSystems();
        }

        private FighterController EnsureFighterComponents(RobotRigRefs rig, bool isPlayer)
        {
            var fc = rig.GetComponent<FighterController>();
            if (fc == null) fc = rig.gameObject.AddComponent<FighterController>();
            fc.IsPlayerControlled = isPlayer;
            return fc;
        }

        private void RebuildFighterModel(RobotRigRefs rig, FighterController fighter, RobotModelId newModel, bool isPlayer)
        {
            IRobotFactory factory = RobotFactory != null ? RobotFactory : ServiceHub.RobotFactory;
            if (factory == null || rig == null) return;

            factory.RebuildRobotModel(rig, newModel);
            if (fighter != null)
            {
                Transform oppTr = isPlayer
                    ? (OpponentRig != null ? OpponentRig.transform : null)
                    : (PlayerRig != null ? PlayerRig.transform : null);
                fighter.Initialize(isPlayer ? 0 : 1, rig, oppTr, isPlayer);
            }
        }

        private void PositionFightersForRoundStart()
        {
            if (PlayerRig != null)
            {
                PlayerRig.transform.SetPositionAndRotation(new Vector3(0f, 0f, -1.75f), Quaternion.identity);
            }
            if (OpponentRig != null)
            {
                OpponentRig.transform.SetPositionAndRotation(new Vector3(0f, 0f, 1.75f), Quaternion.Euler(0f, 180f, 0f));
            }
        }

        private void RebindSupportSystems()
        {
            CameraDirector?.BindFighters(PlayerRig, OpponentRig);
            VfxManager?.BindFighters(PlayerRig, OpponentRig);
        }

        private void ResolveAllSystems()
        {
            if (ArenaBuilder == null) ArenaBuilder = FindSingle<ArenaEnvironmentBuilder>();
            if (RobotFactory == null) RobotFactory = FindSingle<SteelbondRobotFactory>();
            if (CameraDirector == null) CameraDirector = FindSingle<SteelbondCameraDirector>();
            if (ReplayRecorder == null) ReplayRecorder = FindSingle<KnockdownReplayRecorder>();
            if (VfxManager == null) VfxManager = FindSingle<CombatVfxManager>();
            if (CombatAudio == null) CombatAudio = FindSingle<ProceduralCombatAudio>();
            if (VoiceManager == null) VoiceManager = FindSingle<VoiceCommandManager>();
            if (ShadowController == null) ShadowController = FindSingle<WebcamShadowController>();
            if (KnockdownController == null) KnockdownController = FindSingle<KnockdownRecoveryController>();
            if (PitStopController == null) PitStopController = FindSingle<PitStopRepairController>();
            if (HudController == null) HudController = FindSingle<SteelbondHudAndMenuController>();
        }

        private static T FindSingle<T>() where T : UnityEngine.Object
        {
            var list = FindObjectsByType<T>();
            return (list != null && list.Length > 0) ? list[0] : null;
        }

        private void WireFighterEvents(FighterController fighter, bool subscribe)
        {
            if (fighter == null) return;
            fighter.OnKnockdownTriggered -= HandleFighterKnockdown;
            fighter.OnStoppageTriggered -= HandleFighterStoppage;
            if (subscribe)
            {
                fighter.OnKnockdownTriggered += HandleFighterKnockdown;
                fighter.OnStoppageTriggered += HandleFighterStoppage;
            }
        }

        private void WireCombatSystemEvents(bool subscribe)
        {
            CombatEvents.OnHitLanded -= HandleHitLandedForStats;
            if (subscribe) CombatEvents.OnHitLanded += HandleHitLandedForStats;

            if (KnockdownController != null)
            {
                KnockdownController.OnRecoverySucceeded -= HandleKnockdownRecovered;
                KnockdownController.OnRecoveryFailedStoppage -= HandleFighterStoppage;
                if (subscribe)
                {
                    KnockdownController.OnRecoverySucceeded += HandleKnockdownRecovered;
                    KnockdownController.OnRecoveryFailedStoppage += HandleFighterStoppage;
                }
            }

            if (PitStopController != null)
            {
                PitStopController.OnSessionFinished -= HandlePitStopFinished;
                if (subscribe)
                {
                    PitStopController.OnSessionFinished += HandlePitStopFinished;
                }
            }

            if (ShadowController != null)
            {
                ShadowController.OnShadowPoseFrameSampled -= HandleShadowPoseFrameSampled;
                if (subscribe)
                {
                    ShadowController.OnShadowPoseFrameSampled += HandleShadowPoseFrameSampled;
                }
            }

            // Wave 18 & Wave 20 Combat/Arena/Perf/Shatter static event wiring (always symmetrically unsubscribed!)
            FighterController.OnFistClash -= HandleFistClash;
            FighterController.OnPerfectParry -= HandlePerfectParry;
            FighterController.OnFloorBattleMarkRequested -= HandleFloorBattleMarkRequested;
            FighterController.OnArmorShatterRequested -= HandleArmorShatterRequested;
            SteelbondPerformanceGovernor.OnQualityTierChanged -= HandleQualityTierChanged;

            if (subscribe)
            {
                FighterController.OnFistClash += HandleFistClash;
                FighterController.OnPerfectParry += HandlePerfectParry;
                FighterController.OnFloorBattleMarkRequested += HandleFloorBattleMarkRequested;
                FighterController.OnArmorShatterRequested += HandleArmorShatterRequested;
                SteelbondPerformanceGovernor.OnQualityTierChanged += HandleQualityTierChanged;
            }
        }

        private void HandleArmorShatterRequested(Vector3 hitPos, Vector3 punchDir, Color armorColor, bool isVisorGlass, float intensity01)
        {
            (CombatVfxManager.Instance ?? VfxManager)?.SpawnArmorShatterBurst(hitPos, punchDir, armorColor, isVisorGlass, intensity01);
            (CombatAudio ?? ServiceHub.CombatAudio as ProceduralCombatAudio)?.PlayArmorShatterCrack(hitPos, isVisorGlass, intensity01);
        }

        private void HandleFistClash(Vector3 contactPos)
        {
            (CombatVfxManager.Instance ?? VfxManager)?.SpawnFistClashBurst(contactPos);
            (CombatAudio ?? ServiceHub.CombatAudio as ProceduralCombatAudio)?.PlayFistClashGong(contactPos);
            ArenaAtmosphereDirector.Instance?.PulseArenaCue(new Color(1.0f, 0.72f, 0.16f, 1f), 0.55f);
            HudController?.ShowFistClashCallout();
        }

        private void HandlePerfectParry(FighterController defender, Vector3 contactPos, Vector3 contactNormal)
        {
            (CombatVfxManager.Instance ?? VfxManager)?.SpawnPerfectParryFlash(contactPos, contactNormal);
            (CombatAudio ?? ServiceHub.CombatAudio as ProceduralCombatAudio)?.PlayPerfectParryRing(contactPos);
            ArenaAtmosphereDirector.Instance?.PulseArenaCue(new Color(0.10f, 0.88f, 1.0f, 1f), 0.50f);
            HudController?.ShowPerfectParryCallout(defender == PlayerFighter);
        }

        private void HandleFloorBattleMarkRequested(Vector3 worldPos, Vector3 dir, bool isOilLeak, float scale)
        {
            (CombatVfxManager.Instance ?? VfxManager)?.SpawnFloorBattleMark(worldPos, dir, isOilLeak, scale);
        }

        private void HandleQualityTierChanged(GraphicsQualityTier tier)
        {
            HudController?.SetGraphicsQualityLabel(FormatQualityTierLabel(tier));
        }

        private void PushPerfTelemetryToHud()
        {
            if (HudController == null) return;
            var gov = SteelbondPerformanceGovernor.EnsureExists();
            HudController.UpdatePerfTelemetry(
                gov.CurrentFps,
                gov.AvgFrameMs,
                gov.P95FrameMs,
                gov.CurrentRenderScale,
                FormatQualityTierLabel(gov.CurrentTier),
                gov.IsGovernorScalingActive);
        }

        private void UpdateArenaAtmosphereMood()
        {
            var atmo = ArenaAtmosphereDirector.Instance;
            var music = ArenaMusicManager.Instance;
            if (atmo == null && music == null) return;

            bool isSlowMoReplayActive = CurrentPhase == GameMatchPhase.SlowMoReplay ||
                                        PostMatchSequenceStage == "DecisiveBlowReplay" ||
                                        KnockdownReplayRecorder.IsPlaying;

            ArenaMood desired;
            MusicContext desiredMusic;
            switch (CurrentPhase)
            {
                case GameMatchPhase.HangarInspect:
                case GameMatchPhase.PitStopRepair:
                    desired = ArenaMood.Hangar;
                    desiredMusic = MusicContext.Hangar;
                    break;
                case GameMatchPhase.MatchResult:
                    desired = ArenaMood.VictoryKO;
                    desiredMusic = isSlowMoReplayActive ? MusicContext.SlowMoReplay : MusicContext.Hangar;
                    break;
                case GameMatchPhase.SlowMoReplay:
                case GameMatchPhase.KnockdownCount:
                    desired = ArenaMood.FlashKnockdown;
                    desiredMusic = isSlowMoReplayActive ? MusicContext.SlowMoReplay : MusicContext.Climax;
                    break;
                default:
                    bool overdriveOrHot =
                        (PlayerFighter?.CurrentVitals != null && (PlayerFighter.CurrentVitals.OverdriveCharge >= 85f || PlayerFighter.CurrentVitals.CoreHeat >= 80f)) ||
                        (OpponentFighter?.CurrentVitals != null && (OpponentFighter.CurrentVitals.OverdriveCharge >= 85f || OpponentFighter.CurrentVitals.CoreHeat >= 80f));
                    if (overdriveOrHot)
                    {
                        desired = ArenaMood.Overdrive;
                        desiredMusic = MusicContext.Overdrive;
                    }
                    else if (scoreboard != null && scoreboard.RoundTimeRemaining <= 30f)
                    {
                        desired = ArenaMood.ClimaxFinal30s;
                        desiredMusic = MusicContext.Climax;
                    }
                    else
                    {
                        desired = ArenaMood.FightNormal;
                        desiredMusic = MusicContext.Fight;
                    }
                    break;
            }

            if (atmo != null && (!_arenaMoodInitialized || desired != _lastArenaMood))
            {
                _arenaMoodInitialized = true;
                _lastArenaMood = desired;
                atmo.SetArenaMood(desired);
            }

            if (music != null && (!_musicContextInitialized || desiredMusic != _lastMusicContext))
            {
                _musicContextInitialized = true;
                _lastMusicContext = desiredMusic;
                music.SetMusicContext(desiredMusic);
            }
        }

        private static string FormatQualityTierLabel(GraphicsQualityTier tier)
        {
            switch (tier)
            {
                case GraphicsQualityTier.UltraCinema: return "ULTRA CINEMA";
                case GraphicsQualityTier.Performance: return "PERFORMANCE";
                default: return "HIGH 60FPS";
            }
        }

        private static bool WasF11Pressed()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null) return kb.f11Key.wasPressedThisFrame;
            return Input.GetKeyDown(KeyCode.F11);
        }

        private void WireHudEvents(bool subscribe)
        {
            if (HudController == null) return;

            HudController.OnPlayerModelSelected -= SelectPlayerModel;
            HudController.OnInspectModeSelected -= SetInspectMode;
            HudController.OnCameraInspectPresetSelected -= FocusInspectPreset;
            HudController.OnDualCompareToggled -= SetDualCompareMode;
            HudController.OnHangarShowcaseFlexClicked -= TriggerHangarShowcaseFlex;
            HudController.OnHangarZeusStalkClicked -= TriggerHangarZeusStalkPreview;
            HudController.OnVoiceStudioToggled -= HandleVoiceStudioToggled;
            HudController.OnShadowCamToggleClicked -= ToggleShadowMode;
            HudController.OnHazardModeSelected -= SetHazardMode;
            HudController.OnDummyModeToggled -= SetDummyOpponent;
            HudController.OnStartFightClicked -= EnterFight;
            HudController.OnCameraModeSelected -= SetCameraMode;
            HudController.OnSkipReplayClicked -= HandleUiSkipReplay;
            HudController.OnKnockdownTapClicked -= HandleUiKnockdownTap;
            HudController.OnPitStopPartSelected -= HandleUiPitStopPartSelected;
            HudController.OnPitStopStartMinigameClicked -= HandleUiPitStopStartMinigame;
            HudController.OnPitStopMinigameHoldChanged -= HandleUiPitStopHoldChanged;
            HudController.OnPitStopMinigamePulseClicked -= HandleUiPitStopPulse;
            HudController.OnPitStopHotSwapDirClicked -= HandleUiPitStopHotSwapSlotClicked;
            HudController.OnPitStopCalibrationClicked -= HandleUiPitStopCalibration;
            HudController.OnPitStopQuickCoolClicked -= HandleUiPitStopQuickCool;
            HudController.OnPitStopFinishEarlyClicked -= HandleUiPitStopFinishEarly;
            HudController.OnRematchClicked -= Rematch;
            HudController.OnReturnToHangarClicked -= EnterHangarInspect;
            HudController.OnWatchDecisiveReplayClicked -= WatchDecisiveBlowReplayAgain;
            HudController.OnTogglePerfOverlayClicked -= TogglePerfOverlay;
            HudController.OnCycleGraphicsPresetClicked -= CycleGraphicsPreset;
            HudController.OnToggleMusicMuteClicked -= ToggleArenaMusicMute;
            HudController.OnQuickTestPitStopClicked -= TriggerTestPitStop;
            HudController.OnQuickTestKnockdownClicked -= HandleUiQuickKnockdown;

            if (!subscribe) return;

            HudController.OnPlayerModelSelected += SelectPlayerModel;
            HudController.OnInspectModeSelected += SetInspectMode;
            HudController.OnCameraInspectPresetSelected += FocusInspectPreset;
            HudController.OnDualCompareToggled += SetDualCompareMode;
            HudController.OnHangarShowcaseFlexClicked += TriggerHangarShowcaseFlex;
            HudController.OnHangarZeusStalkClicked += TriggerHangarZeusStalkPreview;
            HudController.OnVoiceStudioToggled += HandleVoiceStudioToggled;
            HudController.OnShadowCamToggleClicked += ToggleShadowMode;
            HudController.OnHazardModeSelected += SetHazardMode;
            HudController.OnDummyModeToggled += SetDummyOpponent;
            HudController.OnStartFightClicked += EnterFight;
            HudController.OnCameraModeSelected += SetCameraMode;
            HudController.OnSkipReplayClicked += HandleUiSkipReplay;
            HudController.OnKnockdownTapClicked += HandleUiKnockdownTap;
            HudController.OnPitStopPartSelected += HandleUiPitStopPartSelected;
            HudController.OnPitStopStartMinigameClicked += HandleUiPitStopStartMinigame;
            HudController.OnPitStopMinigameHoldChanged += HandleUiPitStopHoldChanged;
            HudController.OnPitStopMinigamePulseClicked += HandleUiPitStopPulse;
            HudController.OnPitStopHotSwapDirClicked += HandleUiPitStopHotSwapSlotClicked;
            HudController.OnPitStopCalibrationClicked += HandleUiPitStopCalibration;
            HudController.OnPitStopQuickCoolClicked += HandleUiPitStopQuickCool;
            HudController.OnPitStopFinishEarlyClicked += HandleUiPitStopFinishEarly;
            HudController.OnRematchClicked += Rematch;
            HudController.OnReturnToHangarClicked += EnterHangarInspect;
            HudController.OnWatchDecisiveReplayClicked += WatchDecisiveBlowReplayAgain;
            HudController.OnTogglePerfOverlayClicked += TogglePerfOverlay;
            HudController.OnCycleGraphicsPresetClicked += CycleGraphicsPreset;
            HudController.OnToggleMusicMuteClicked += ToggleArenaMusicMute;
            HudController.OnQuickTestPitStopClicked += TriggerTestPitStop;
            HudController.OnQuickTestKnockdownClicked += HandleUiQuickKnockdown;
        }

        private void HandleUiSkipReplay() => ReplayRecorder?.SkipReplay();
        private void HandleUiKnockdownTap() => KnockdownController?.SubmitRecoveryTap();
        private void HandleUiPitStopPartSelected(BodyPartId part) => PitStopController?.SelectPart(part, false);
        private void HandleUiPitStopStartMinigame() => PitStopController?.StartMinigameForSelectedPart();
        private void HandleUiPitStopHoldChanged(bool held) => PitStopController?.SetMinigameHoldInput(held);
        private void HandleUiPitStopPulse() => PitStopController?.SubmitMinigameAction();
        private void HandleUiPitStopCalibration() => PitStopController?.SubmitCalibrationPulse();
        private void HandleUiPitStopQuickCool() => PitStopController?.TriggerQuickCool();
        private void HandleUiPitStopFinishEarly() => PitStopController?.FinishEarly();
        private void HandleUiQuickKnockdown() => TriggerTestKnockdown(1);

        private void HandleUiPitStopHotSwapSlotClicked(int slotIdx)
        {
            if (PitStopController == null) return;
            int[] seq = PitStopController.JointSwapSequence;
            if (seq != null && slotIdx >= 0 && slotIdx < seq.Length)
            {
                PitStopController.SubmitDirectionalInput(seq[slotIdx]);
            }
        }

        private void CancelPhaseCoroutine()
        {
            if (_phaseCoroutine != null)
            {
                StopCoroutine(_phaseCoroutine);
                _phaseCoroutine = null;
            }
        }

        private static Vector3 ClampToRing(Vector3 pos)
        {
            pos.x = Mathf.Clamp(pos.x, -3.65f, 3.65f);
            pos.z = Mathf.Clamp(pos.z, -3.65f, 3.65f);
            pos.y = 0f;
            return pos;
        }

        private static RobotModelId GetDefaultOpponentFor(RobotModelId playerModel)
        {
            return playerModel == RobotModelId.ObsidianRex
                ? RobotModelId.IroncladMkIV
                : RobotModelId.ObsidianRex;
        }

        private static string GetModelDisplayName(RobotModelId model)
        {
            switch (model)
            {
                case RobotModelId.ObsidianRex: return "OBSIDIAN REX";
                case RobotModelId.ShogunPulse: return "SHOGUN PULSE";
                default: return "IRONCLAD MK-IV";
            }
        }

        private string BuildStoppageSummary(int loserFighterIndex, FightStoppageReason reason)
        {
            string loserName = loserFighterIndex == 0
                ? (PlayerRig != null && !string.IsNullOrEmpty(PlayerRig.DisplayName) ? PlayerRig.DisplayName : GetModelDisplayName(playerModelId))
                : (OpponentRig != null && !string.IsNullOrEmpty(OpponentRig.DisplayName) ? OpponentRig.DisplayName : GetModelDisplayName(opponentModelId));

            switch (reason)
            {
                case FightStoppageReason.CoreOverheatKO:
                    return $"Lò phản ứng của {loserName} quá nhiệt 100% — Ngắt khẩn cấp (Thermal Shutdown)!";
                case FightStoppageReason.HeadOverloadKO:
                    return $"Cảm biến đầu của {loserName} bị phá hủy — Mất tín hiệu điều khiển HLV!";
                case FightStoppageReason.LegFailureTenCount:
                    return $"{loserName} không thể gượng dậy trước tiếng đếm 10 của trọng tài!";
                case FightStoppageReason.TechnicalInspectionTKO:
                    return $"Trọng tài kỹ thuật dừng trận do {loserName} vượt giới hạn hư hại/knockdown an toàn!";
                default:
                    return $"Trận đấu kết thúc sau {scoreboard.CurrentRound} hiệp.";
            }
        }
    }
}

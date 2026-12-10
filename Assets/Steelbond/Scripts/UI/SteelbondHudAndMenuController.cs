using System;
using System.Collections.Generic;
using Steelbond.Core;
using Steelbond.Voice;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Steelbond.UI
{
    public class SteelbondHudAndMenuController : MonoBehaviour
    {
        private class LimbBarWidgets
        {
            public BodyPartId Part;
            public UnityEngine.UI.Image FillImage;
            public UnityEngine.UI.Image DegradedCapImage;
            public RectTransform CapNotchRect;
            public UnityEngine.UI.Text ValueText;
            public UnityEngine.UI.Text ArmorBadgeText;
            public UnityEngine.UI.Image SchematicBlock;
        }

        private class FighterHudWidgets
        {
            public UnityEngine.UI.Text NameText;
            public UnityEngine.UI.Text BondText;
            public UnityEngine.UI.Image[] KnockdownPips = new UnityEngine.UI.Image[3];
            public LimbBarWidgets[] Limbs = new LimbBarWidgets[5];
            public UnityEngine.UI.Image HeatFill;
            public UnityEngine.UI.Text HeatValueText;
            public UnityEngine.UI.Image StaminaFill;
            public UnityEngine.UI.Image GuardStabFill;
            public UnityEngine.UI.Text GuardStabText;
            public UnityEngine.UI.Image OverdriveFill;
            public UnityEngine.UI.Text OverdriveText;
            public GameObject UnderdogBadgeGo;
            public RobotVitalsSnapshot LastSnapshot;
        }

        private class VoiceDeckSlotWidgets
        {
            public UnityEngine.UI.Image BgImage;
            public UnityEngine.UI.Text TitleText;
            public UnityEngine.UI.Text PhraseText;
            public UnityEngine.UI.Text ProfText;
            public UnityEngine.UI.Image ProfFill;
            public UnityEngine.UI.Image CooldownOverlay;
        }

        private class PitStopPartCardWidgets
        {
            public BodyPartId Part;
            public UnityEngine.UI.Image CardBg;
            public UnityEngine.UI.Text PartNameText;
            public UnityEngine.UI.Text FaultText;
            public UnityEngine.UI.Text IntegrityText;
            public UnityEngine.UI.Image FillImage;
            public UnityEngine.UI.Image CapLostImage;
            public RectTransform CapNotchRect;
        }

        // Public UI Events consumed by SteelbondMatchDirector
        public event Action<RobotModelId> OnPlayerModelSelected;
        public event Action<ArmorInspectMode> OnInspectModeSelected;
        public event Action<string> OnCameraInspectPresetSelected;
        public event Action<bool> OnDualCompareToggled;
        public event Action OnHangarShowcaseFlexClicked;
        public event Action OnHangarZeusStalkClicked;
        public event Action<bool> OnVoiceStudioToggled;
        public event Action OnShadowCamToggleClicked;
        public event Action<ArenaHazardMode> OnHazardModeSelected;
        public event Action<bool> OnDummyModeToggled;
        public event Action OnStartFightClicked;
        public event Action<CameraMode> OnCameraModeSelected;
        public event Action OnSkipReplayClicked;
        public event Action OnKnockdownTapClicked;

        public event Action<BodyPartId> OnPitStopPartSelected;
        public event Action OnPitStopStartMinigameClicked;
        public event Action<bool> OnPitStopMinigameHoldChanged;
        public event Action OnPitStopMinigamePulseClicked;
        public event Action<int> OnPitStopHotSwapDirClicked;
        public event Action OnPitStopCalibrationClicked;
        public event Action OnPitStopQuickCoolClicked;
        public event Action OnPitStopFinishEarlyClicked;

        public event Action OnRematchClicked;
        public event Action OnReturnToHangarClicked;
        public event Action OnWatchDecisiveReplayClicked;
        public event Action OnTogglePerfOverlayClicked;
        public event Action OnCycleGraphicsPresetClicked;
        public event Action OnToggleMusicMuteClicked;
        public event Action OnQuickTestPitStopClicked;
        public event Action OnQuickTestKnockdownClicked;

        private Canvas _canvas;
        private RectTransform _canvasRoot;
        private VoiceCommandManager _voiceManager;
        private WebcamShadowController _shadowController;

        // Top-level layer roots
        private GameObject _hangarRoot;
        private SteelbondVoiceStudioPanel _voiceStudioPanel;
        private GameObject _fightHudRoot;
        private GameObject _roundIntroRoot;
        private GameObject _cockpitOverlayRoot;
        private GameObject _knockdownRoot;
        private GameObject _replayRoot;
        private GameObject _pitStopRoot;
        private GameObject _resultRoot;

        // Hangar widgets
        private UnityEngine.UI.Image[] _modelBtnBgs = new UnityEngine.UI.Image[3];
        private UnityEngine.UI.Text[] _modelBtnTexts = new UnityEngine.UI.Text[3];
        private UnityEngine.UI.Image[] _inspectBtnBgs = new UnityEngine.UI.Image[3];
        private UnityEngine.UI.Text[] _inspectBtnTexts = new UnityEngine.UI.Text[3];
        private UnityEngine.UI.Image[] _camPresetBtnBgs = new UnityEngine.UI.Image[5];
        private UnityEngine.UI.Text[] _camPresetBtnTexts = new UnityEngine.UI.Text[5];
        private UnityEngine.UI.Image _dualCompareBtnBg;
        private UnityEngine.UI.Text _dualCompareBtnText;
        private UnityEngine.UI.Image[] _hazardBtnBgs = new UnityEngine.UI.Image[3];
        private UnityEngine.UI.Text[] _hazardBtnTexts = new UnityEngine.UI.Text[3];
        private UnityEngine.UI.Image[] _opponentModeBtnBgs = new UnityEngine.UI.Image[2];
        private UnityEngine.UI.Text[] _opponentModeBtnTexts = new UnityEngine.UI.Text[2];
        private UnityEngine.UI.Text _hangarVoiceStatusText;
        private UnityEngine.UI.Image _hangarMicFill;
        private UnityEngine.UI.Text _voiceTrainerToggleText;
        private UnityEngine.UI.Image _hangarShadowBtnBg;
        private UnityEngine.UI.Text _hangarShadowBtnText;
        private UnityEngine.UI.Image _fightShadowBtnBg;
        private UnityEngine.UI.Text _fightShadowBtnText;

        // Wave 5 & Wave 11 Mirrored Shadow Cam PiP, Calibration Controls & Noisy-Boy Live Combo Queue Ticker
        private GameObject _shadowPipRoot;
        private RectTransform _shadowPipRect;
        private UnityEngine.UI.RawImage _shadowPipPreviewImg;
        private UnityEngine.UI.Text _shadowPipModeBadge;
        private UnityEngine.UI.Text _shadowPipStatusText;
        private UnityEngine.UI.Image _shadowLeftBarFill;
        private UnityEngine.UI.Image _shadowCenterBarFill;
        private UnityEngine.UI.Image _shadowRightBarFill;
        private UnityEngine.UI.Slider _shadowSensitivitySlider;
        private UnityEngine.UI.Text _shadowSensitivityValText;
        private CanvasGroup _combatCalloutGroup;
        private UnityEngine.UI.Image _combatCalloutBg;
        private UnityEngine.UI.Text _combatCalloutText;
        private float _combatCalloutTimer;

        // Wave 13 & Wave 18 Tactical Boxing Alerts + [F11] 60 FPS Telemetry HUD
        private GameObject _chinExposedBadgeGo;
        private UnityEngine.UI.Image _chinExposedBadgeBg;
        private UnityEngine.UI.Text _chinExposedBadgeText;
        private GameObject _counterBuffBadgeGo;
        private UnityEngine.UI.Image _counterBuffBadgeBg;
        private CanvasGroup _smotheredAlertGroup;
        private UnityEngine.UI.Text _smotheredAlertText;
        private float _smotheredAlertTimer;

        private GameObject _perfPanelRoot;
        private UnityEngine.UI.Text _perfFpsText;
        private UnityEngine.UI.Text _perfFrameStatsText;
        private UnityEngine.UI.Text _perfTierBtnText;
        private UnityEngine.UI.Image _hangarPerfToggleBg;
        private UnityEngine.UI.Text _hangarPerfToggleText;
        private UnityEngine.UI.Text _hangarQualityBtnText;
        private UnityEngine.UI.Image _hangarMusicBtnBg;
        private UnityEngine.UI.Text _hangarMusicBtnText;
        private string _currentQualityTierLabel = "HIGH 60FPS";
        private bool _isMusicMutedVisual;

        // Wave 11 Noisy-Boy Live Combo Queue Ticker (visible in BOTH Hangar Showcase & Fighting!)
        private const int MaxTickerChips = 8;
        private GameObject _noisyBoyTickerRoot;
        private RectTransform _noisyBoyTickerRect;
        private UnityEngine.UI.Text _noisyBoyTickerHeaderText;
        private UnityEngine.UI.Text _noisyBoyTickerEngineBadge;
        private readonly GameObject[] _tickerChipRoots = new GameObject[MaxTickerChips];
        private readonly UnityEngine.UI.Image[] _tickerChipBgs = new UnityEngine.UI.Image[MaxTickerChips];
        private readonly UnityEngine.UI.Text[] _tickerChipTexts = new UnityEngine.UI.Text[MaxTickerChips];
        private VoiceQueueTickerSnapshot _lastTickerSnapshot;
        private int _activeTickerChipIndex = -1;

        // Fight HUD widgets
        private FighterHudWidgets _playerHud;
        private FighterHudWidgets _opponentHud;
        private UnityEngine.UI.Text _roundHeaderText;
        private UnityEngine.UI.Text _clockText;
        private UnityEngine.UI.Image _hazardPillBg;
        private UnityEngine.UI.Text _hazardPillText;
        private UnityEngine.UI.Image[] _camModeBtnBgs = new UnityEngine.UI.Image[5];
        private UnityEngine.UI.Text[] _camModeBtnTexts = new UnityEngine.UI.Text[5];
        private UnityEngine.UI.Text _roundIntroTitle;
        private UnityEngine.UI.Text _roundIntroSubtitle;

        // Voice Deck widgets
        private UnityEngine.UI.Image _hudMicFill;
        private UnityEngine.UI.Text _hudMicToggleText;
        private readonly VoiceDeckSlotWidgets[] _voiceDeckSlots = new VoiceDeckSlotWidgets[VoiceCommandManager.SlotCount];
        private CanvasGroup _voiceToastGroup;
        private UnityEngine.UI.Text _voiceToastText;
        private float _voiceToastTimer;

        // Controls Legend
        private GameObject _controlsLegendPanel;
        private UnityEngine.UI.Text _dummyQuickBtnText;

        // Cockpit Visor Overlay
        private UnityEngine.UI.RawImage _cockpitFrameImg;
        private UnityEngine.UI.RawImage _cockpitCrackT1Img;
        private UnityEngine.UI.RawImage _cockpitCrackT2Img;
        private UnityEngine.UI.RawImage _cockpitCrackT3Img;
        private UnityEngine.UI.Text _cockpitLeftTelemetry;
        private UnityEngine.UI.Text _cockpitRightTelemetry;
        private GameObject _cockpitWarningPillGo;
        private UnityEngine.UI.Text _cockpitWarningText;
        private float _cockpitManualCrack;
        private float _cockpitHitFlash;
        private Texture2D _texCockpitFrame;
        private Texture2D _texCrack1;
        private Texture2D _texCrack2;
        private Texture2D _texCrack3;

        // Knockdown Overlay
        private UnityEngine.UI.Text _kdTitleText;
        private UnityEngine.UI.Text _kdCountText;
        private UnityEngine.UI.Text _kdStanceText;
        private RectTransform _kdSweetSpotRect;
        private RectTransform _kdCursorRect;
        private UnityEngine.UI.Image[] _kdProgressPips = new UnityEngine.UI.Image[3];
        private UnityEngine.UI.Button _kdTapButton;
        private UnityEngine.UI.Text _kdTapBtnText;

        // Slow-Mo Replay Overlay & Post-KO Banner
        private UnityEngine.UI.Text _replayBannerText;
        private UnityEngine.UI.Text _replaySkipBtnText;
        private bool _isDecisiveBlowReplayBannerActive;
        private GameObject _postKoBannerGo;
        private UnityEngine.UI.Text _postKoBannerText;

        // Pit-Stop 60s Workbench
        private UnityEngine.UI.Text _pitTimerText;
        private UnityEngine.UI.Image[] _pitStepBadgeBgs = new UnityEngine.UI.Image[3];
        private UnityEngine.UI.Text[] _pitStepBadgeTexts = new UnityEngine.UI.Text[3];
        private readonly PitStopPartCardWidgets[] _pitPartCards = new PitStopPartCardWidgets[5];
        private GameObject _pitStep1Panel;
        private GameObject _pitStep2Panel;
        private GameObject _pitStep3Panel;
        private UnityEngine.UI.Text _pitDiagTitleText;
        private UnityEngine.UI.Text _pitDiagDetailsText;
        private UnityEngine.UI.Text _pitMiniHeaderText;
        private UnityEngine.UI.Text _pitMiniPromptText;
        private RectTransform _pitMiniSweetRect;
        private RectTransform _pitMiniNeedleRect;
        private UnityEngine.UI.Image _pitMiniProgressFill;
        private UnityEngine.UI.Text _pitMiniProgressText;
        private GameObject _pitMiniHoldActionGo;
        private UnityEngine.UI.Text _pitMiniHoldActionText;
        private GameObject _pitMiniHotSwapRowGo;
        private UnityEngine.UI.Image[] _pitHotSwapBtnBgs = new UnityEngine.UI.Image[4];
        private UnityEngine.UI.Text[] _pitHotSwapBtnTexts = new UnityEngine.UI.Text[4];
        private RectTransform _pitCalibSweetRect;
        private RectTransform _pitCalibNeedleRect;
        private UnityEngine.UI.Text _pitCalibStatusText;
        private UnityEngine.UI.Text _pitFooterCountText;

        // Match Result Overlay
        private UnityEngine.UI.Text _resultHeadlineText;
        private UnityEngine.UI.Text _resultStoppageText;
        private UnityEngine.UI.Text _resultSummaryText;
        private UnityEngine.UI.Text _resultStatsText;
        private GameObject _watchDecisiveReplayBtnGo;

        // Local state
        private GameMatchPhase _currentPhase = GameMatchPhase.HangarInspect;
        private CameraMode _currentCameraMode = CameraMode.GarageInspect;
        private RobotModelId _selectedPlayerModel = RobotModelId.IroncladMkIV;
        private ArmorInspectMode _selectedInspectMode = ArmorInspectMode.FullArmor;
        private ArenaHazardMode _selectedHazardMode = ArenaHazardMode.Dry;
        private int _selectedCamPresetIndex;
        private bool _isDualCompareActive;
        private bool _isDummyOpponent;
        private bool _voiceTrainerOpen;
        private bool _controlsLegendVisible = true;
        private bool _uiBuilt;

        public GameMatchPhase CurrentPhase => _currentPhase;
        public CameraMode CurrentCameraMode => _currentCameraMode;
        public bool IsVoiceTrainerOpen => _voiceTrainerOpen;
        public SteelbondVoiceStudioPanel VoiceStudioPanel => _voiceStudioPanel;
        public bool IsNoisyBoyTickerVisible => _noisyBoyTickerRoot != null && _noisyBoyTickerRoot.activeSelf;
        public int NoisyBoyTickerStepCount => _lastTickerSnapshot.TotalCount;
        public GameObject NoisyBoyTickerRoot => _noisyBoyTickerRoot;
        public GameObject ShadowPipRoot => _shadowPipRoot;
        public bool IsChinExposedBadgeVisible => _chinExposedBadgeGo != null && _chinExposedBadgeGo.activeSelf;
        public bool IsCounterBuffBadgeVisible => _counterBuffBadgeGo != null && _counterBuffBadgeGo.activeSelf;
        public bool IsSmotheredAlertVisible => _smotheredAlertGroup != null && _smotheredAlertGroup.alpha > 0.05f;
        public bool IsPerfOverlayVisible => _perfPanelRoot != null && _perfPanelRoot.activeSelf;
        public bool IsMusicMutedVisual => _isMusicMutedVisual;
        public bool IsMatchResultVisible => _resultRoot != null && _resultRoot.activeSelf;
        public bool IsDecisiveReplayBannerVisible => _isDecisiveBlowReplayBannerActive && _replayRoot != null && _replayRoot.activeSelf;
        public bool IsWatchDecisiveReplayButtonVisible => _watchDecisiveReplayBtnGo != null && _watchDecisiveReplayBtnGo.activeSelf;

        private void Awake()
        {
            BuildUiIfNeeded();
        }

        private void OnEnable()
        {
            BuildUiIfNeeded();
            SubscribeEvents();
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
        }

        private void OnDestroy()
        {
            DestroyProceduralTexture(ref _texCockpitFrame);
            DestroyProceduralTexture(ref _texCrack1);
            DestroyProceduralTexture(ref _texCrack2);
            DestroyProceduralTexture(ref _texCrack3);
        }

        private void Start()
        {
            ResolveVoiceManager();
            ApplyPhaseVisibility(_currentPhase);
            RefreshHangarSelections();
            RefreshCameraButtons(_currentCameraMode);
            RefreshVoiceWidgets();
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            if (_voiceManager == null)
            {
                ResolveVoiceManager();
            }
            if (_shadowController == null)
            {
                ResolveShadowController();
            }

            UpdateVoiceLiveMeters(dt);
            UpdateNoisyBoyTickerPulse();
            UpdateShadowPipMonitor(dt);
            UpdateCombatCalloutBanner(dt);
            UpdateBoxingTacticalAlerts(dt);
            UpdateCockpitVisorVisuals(dt);
            UpdateOverheatPulses();
            HandleGlobalHudShortcuts();
        }

        public void BuildUiIfNeeded()
        {
            if (_uiBuilt && _canvas != null) return;

            EnsureEventSystem();

            var existingCanvas = GetComponentInChildren<Canvas>(true);
            if (existingCanvas != null && existingCanvas.name == "SteelbondHudCanvas")
            {
                if (Application.isPlaying) Destroy(existingCanvas.gameObject);
                else DestroyImmediate(existingCanvas.gameObject);
            }

            var canvasGo = new GameObject("SteelbondHudCanvas", typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 10;

            var scaler = canvasGo.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            _canvasRoot = canvasGo.GetComponent<RectTransform>();

            BuildCockpitOverlay();
            BuildHangarUi();
            BuildFightHud();
            BuildRoundIntroBanner();
            BuildKnockdownOverlay();
            BuildSlowMoReplayOverlay();
            BuildPitStopWorkbench();
            BuildMatchResultOverlay();
            BuildNoisyBoyComboTicker();
            BuildShadowPipMonitor();
            BuildCombatCalloutBanner();
            BuildPerfTelemetryPanel();

            _uiBuilt = true;
            ApplyPhaseVisibility(_currentPhase);
        }

        public static void EnsureEventSystem()
        {
            var existing = FindObjectsByType<EventSystem>();
            EventSystem active = null;

            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] == null) continue;
                if (active == null)
                {
                    active = existing[i];
                }
                else
                {
                    if (Application.isPlaying) Destroy(existing[i].gameObject);
                    else DestroyImmediate(existing[i].gameObject);
                }
            }

            if (active == null)
            {
                var esGo = new GameObject("EventSystem");
                active = esGo.AddComponent<EventSystem>();
            }

            // Use InputSystemUIInputModule since com.unity.inputsystem is installed
            var oldStandalone = active.GetComponent<StandaloneInputModule>();
            var newModule = active.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            if (newModule == null)
            {
                if (oldStandalone != null)
                {
                    if (Application.isPlaying) Destroy(oldStandalone);
                    else DestroyImmediate(oldStandalone);
                }
                active.gameObject.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            }
        }

        public void BindVoiceManager(VoiceCommandManager voiceManager)
        {
            if (_voiceManager != null)
            {
                _voiceManager.OnVoiceStateChanged -= RefreshVoiceWidgets;
            }
            _voiceManager = voiceManager;
            if (_voiceManager != null)
            {
                _voiceManager.OnVoiceStateChanged += RefreshVoiceWidgets;
            }
            _voiceStudioPanel?.BindVoiceManager(_voiceManager);
            RefreshVoiceWidgets();
        }

        public void BindShadowController(WebcamShadowController shadowController)
        {
            _shadowController = shadowController;
            RefreshShadowUiState(_shadowController != null && _shadowController.IsActive, _shadowController?.StatusText);
        }

        public void SetPhase(GameMatchPhase phase)
        {
            _currentPhase = phase;
            BuildUiIfNeeded();
            ApplyPhaseVisibility(phase);
        }

        public void SetSelectedPlayerModel(RobotModelId modelId)
        {
            _selectedPlayerModel = modelId;
            RefreshHangarSelections();
        }

        public void SetSelectedInspectMode(ArmorInspectMode mode)
        {
            _selectedInspectMode = mode;
            RefreshHangarSelections();
        }

        public void SetSelectedHazardMode(ArenaHazardMode mode)
        {
            _selectedHazardMode = mode;
            RefreshHangarSelections();
            UpdateHazardPill(mode);
        }

        public void SetDummyOpponentState(bool isDummy)
        {
            _isDummyOpponent = isDummy;
            RefreshHangarSelections();
            if (_dummyQuickBtnText != null)
            {
                _dummyQuickBtnText.text = isDummy ? "[F7] Hình Nộm" : "[F7] AI Đấu";
            }
        }

        public void SetDualCompareActive(bool active)
        {
            _isDualCompareActive = active;
            RefreshHangarSelections();
        }

        public void SetVoiceTrainerOpen(bool open)
        {
            bool changed = _voiceTrainerOpen != open;
            _voiceTrainerOpen = open;
            _voiceStudioPanel?.SetOpen(open && _currentPhase == GameMatchPhase.HangarInspect);
            if (_voiceTrainerToggleText != null)
            {
                _voiceTrainerToggleText.text = open
                    ? "ĐÓNG PHÒNG GIỌNG NÓI  ◂"
                    : "PHÒNG HUẤN LUYỆN GIỌNG NÓI (24 LỆNH)  ▸";
            }
            if (open) RefreshVoiceWidgets();
            UpdateShadowPipAnchor();
            if (changed) OnVoiceStudioToggled?.Invoke(open);
        }

        public void SelectVoiceStudioTab(VoiceCommandCategory category)
        {
            _voiceStudioPanel?.SelectTab(category);
        }

        public void SetCockpitCrackLevel(float damage01)
        {
            _cockpitManualCrack = Mathf.Clamp01(damage01);
        }

        public void ShowRoundIntroBanner(int roundNumber, int maxRounds, string subtitle)
        {
            if (_roundIntroTitle != null)
                _roundIntroTitle.text = $"HIỆP {roundNumber} / {maxRounds}";
            if (_roundIntroSubtitle != null)
                _roundIntroSubtitle.text = subtitle;
        }

        public void UpdateScoreboard(MatchScoreboardState scoreboard)
        {
            if (scoreboard == null) return;
            BuildUiIfNeeded();

            if (_roundHeaderText != null)
                _roundHeaderText.text = $"HIỆP {scoreboard.CurrentRound} / {scoreboard.MaxRounds}";

            if (_clockText != null)
            {
                float rem = Mathf.Max(0f, scoreboard.RoundTimeRemaining);
                int mins = Mathf.FloorToInt(rem / 60f);
                int secs = Mathf.FloorToInt(rem % 60f);
                _clockText.text = $"{mins:00}:{secs:00}";
                _clockText.color = rem <= 15f ? SteelbondUiTheme.AccentAmber : SteelbondUiTheme.TextPrimary;
            }

            UpdateHazardPill(scoreboard.HazardMode);
        }

        public void UpdateVitals(RobotVitalsSnapshot snapshot)
        {
            if (snapshot == null) return;
            BuildUiIfNeeded();

            var target = snapshot.FighterIndex == 0 ? _playerHud : _opponentHud;
            if (target == null) return;

            target.LastSnapshot = snapshot.Clone();

            if (target.NameText != null)
                target.NameText.text = string.IsNullOrEmpty(snapshot.FighterName)
                    ? (snapshot.ModelId == RobotModelId.IroncladMkIV ? "IRONCLAD MK-IV" : "OBSIDIAN REX")
                    : snapshot.FighterName;

            if (target.BondText != null)
                target.BondText.text = $"LIÊN KẾT Lv.{snapshot.BondLevel}";

            for (int i = 0; i < target.KnockdownPips.Length; i++)
            {
                if (target.KnockdownPips[i] != null)
                {
                    bool downed = i < snapshot.KnockdownCount;
                    target.KnockdownPips[i].color = downed ? SteelbondUiTheme.AccentCrimson : new Color(0.28f, 0.36f, 0.46f, 0.7f);
                }
            }

            UpdateLimbBar(target.Limbs[0], snapshot.Head);
            UpdateLimbBar(target.Limbs[1], snapshot.TorsoCore);
            UpdateLimbBar(target.Limbs[2], snapshot.LeftArm);
            UpdateLimbBar(target.Limbs[3], snapshot.RightArm);
            UpdateLimbBar(target.Limbs[4], snapshot.Legs);

            float heat01 = Mathf.Clamp01(snapshot.CoreHeat / 100f);
            if (target.HeatFill != null)
            {
                target.HeatFill.rectTransform.anchorMax = new Vector2(heat01, 1f);
                target.HeatFill.color = heat01 >= 0.8f
                    ? SteelbondUiTheme.AccentCrimson
                    : heat01 >= 0.5f ? SteelbondUiTheme.AccentAmber : SteelbondUiTheme.AccentCyan;
            }
            if (target.HeatValueText != null)
            {
                target.HeatValueText.text = heat01 >= 0.8f
                    ? $"QUÁ NHIỆT {snapshot.CoreHeat:0}%"
                    : $"NHIỆT {snapshot.CoreHeat:0}%";
                target.HeatValueText.color = heat01 >= 0.8f ? SteelbondUiTheme.AccentCrimson : SteelbondUiTheme.TextSecondary;
            }

            float stam01 = Mathf.Clamp01(snapshot.Stamina / Mathf.Max(1f, snapshot.MaxStamina));
            if (target.StaminaFill != null)
            {
                target.StaminaFill.rectTransform.anchorMax = new Vector2(stam01, 1f);
            }

            float guard01 = Mathf.Clamp01(snapshot.GuardStability / 100f);
            if (target.GuardStabFill != null)
            {
                target.GuardStabFill.rectTransform.anchorMax = new Vector2(guard01, 1f);
                target.GuardStabFill.color = snapshot.IsGuardCrushed
                    ? SteelbondUiTheme.AccentCrimson
                    : guard01 < 0.40f ? SteelbondUiTheme.AccentAmber : new Color(0.24f, 0.84f, 0.68f, 1f);
            }
            if (target.GuardStabText != null)
            {
                target.GuardStabText.text = snapshot.IsGuardCrushed
                    ? "VỠ THỦ! (GUARD CRUSH)"
                    : $"GIÁP THỦ {snapshot.GuardStability:0}%";
                target.GuardStabText.color = snapshot.IsGuardCrushed
                    ? SteelbondUiTheme.AccentCrimson
                    : guard01 < 0.40f ? SteelbondUiTheme.AccentAmber : SteelbondUiTheme.TextPrimary;
            }
            if (target.UnderdogBadgeGo != null)
            {
                target.UnderdogBadgeGo.SetActive(snapshot.IsUnderdogSurgeActive);
            }

            float od01 = Mathf.Clamp01(snapshot.OverdriveCharge / 100f);
            if (target.OverdriveFill != null)
            {
                target.OverdriveFill.rectTransform.anchorMax = new Vector2(od01, 1f);
                target.OverdriveFill.color = od01 >= 0.99f ? SteelbondUiTheme.AccentAmber : SteelbondUiTheme.AccentCobalt;
            }
            if (target.OverdriveText != null)
            {
                target.OverdriveText.text = od01 >= 0.99f ? "OVERDRIVE SẴN SÀNG [SPACE]" : $"OVERDRIVE {snapshot.OverdriveCharge:0}%";
                target.OverdriveText.color = od01 >= 0.99f ? SteelbondUiTheme.AccentAmber : SteelbondUiTheme.TextSecondary;
            }
        }

        public void UpdateKnockdownHud(
            bool active,
            int targetFighterIndex,
            int count,
            KnockdownRecoveryStyle style,
            float cursor01,
            float sweetMin01,
            float sweetMax01,
            int tapsDone,
            int tapsRequired)
        {
            BuildUiIfNeeded();
            if (_knockdownRoot == null) return;

            bool show = active && _currentPhase == GameMatchPhase.KnockdownCount;
            _knockdownRoot.SetActive(show);
            if (!show) return;

            bool isPlayerDown = targetFighterIndex == 0;
            if (_kdTitleText != null)
            {
                _kdTitleText.text = isPlayerDown
                    ? "KNOCKDOWN! — KHỞI ĐỘNG LẠI KHUNG XƯƠNG"
                    : "ĐỐI THỦ GỤC NGÃ — TRỌNG TÀI ĐANG ĐẾM";
                _kdTitleText.color = isPlayerDown ? SteelbondUiTheme.AccentAmber : SteelbondUiTheme.AccentCyan;
            }

            if (_kdCountText != null)
            {
                _kdCountText.text = Mathf.Clamp(count, 1, 10).ToString();
                _kdCountText.color = count >= 8 ? SteelbondUiTheme.AccentCrimson : SteelbondUiTheme.AccentAmber;
            }

            if (_kdStanceText != null)
            {
                _kdStanceText.text = $"TƯ THẾ: {GetStanceVietnamese(style)}";
            }

            if (_kdSweetSpotRect != null)
            {
                _kdSweetSpotRect.anchorMin = new Vector2(Mathf.Clamp01(sweetMin01), 0f);
                _kdSweetSpotRect.anchorMax = new Vector2(Mathf.Clamp01(sweetMax01), 1f);
            }

            if (_kdCursorRect != null)
            {
                float c = Mathf.Clamp01(cursor01);
                _kdCursorRect.anchorMin = new Vector2(c, 0f);
                _kdCursorRect.anchorMax = new Vector2(c, 1f);
            }

            int req = Mathf.Max(1, tapsRequired);
            for (int i = 0; i < _kdProgressPips.Length; i++)
            {
                if (_kdProgressPips[i] == null) continue;
                bool done = i < tapsDone;
                _kdProgressPips[i].color = done ? SteelbondUiTheme.StatusHealthy : new Color(0.25f, 0.33f, 0.44f, 0.7f);
            }

            if (_kdTapButton != null)
            {
                _kdTapButton.interactable = isPlayerDown;
            }
            if (_kdTapBtnText != null)
            {
                _kdTapBtnText.text = isPlayerDown
                    ? $"[SPACE]  KÍCH XUNG KHỞI ĐỘNG  ({tapsDone}/{req})"
                    : $"ĐỐI THỦ ĐANG GƯỢNG DẬY  ({tapsDone}/{req})";
            }
        }

        public void UpdatePitStopHud(
            RepairSessionState session,
            RobotVitalsSnapshot playerVitals,
            float minigameGauge01,
            float sweetMin01,
            float sweetMax01,
            string activePrompt,
            int hotSwapStepIndex,
            string[] hotSwapKeys)
        {
            BuildUiIfNeeded();
            if (session == null || _pitStopRoot == null) return;

            if (_pitTimerText != null)
            {
                _pitTimerText.text = $"{Mathf.Max(0f, session.RemainingSeconds):00.0}s";
                _pitTimerText.color = session.RemainingSeconds <= 10f
                    ? SteelbondUiTheme.AccentCrimson
                    : SteelbondUiTheme.AccentAmber;
            }

            // Step indicator pills: 0 Diagnose, 1 Repair Minigame, 2 Calibration
            int step = Mathf.Clamp(session.CurrentStepIndex, 0, 2);
            for (int i = 0; i < 3; i++)
            {
                bool activeStep = i == step;
                bool completedStep = i < step;
                if (_pitStepBadgeBgs[i] != null)
                {
                    _pitStepBadgeBgs[i].color = activeStep
                        ? SteelbondUiTheme.AccentCyan
                        : completedStep ? SteelbondUiTheme.StatusHealthy : SteelbondUiTheme.BgButton;
                }
                if (_pitStepBadgeTexts[i] != null)
                {
                    _pitStepBadgeTexts[i].color = activeStep || completedStep
                        ? new Color(0.03f, 0.05f, 0.08f, 1f)
                        : SteelbondUiTheme.TextSecondary;
                }
            }

            if (_pitStep1Panel != null) _pitStep1Panel.SetActive(step == 0);
            if (_pitStep2Panel != null) _pitStep2Panel.SetActive(step == 1);
            if (_pitStep3Panel != null) _pitStep3Panel.SetActive(step == 2);

            // Diagnostic cards are visible only during part selection.
            if (step == 0 && playerVitals != null)
            {
                for (int i = 0; i < _pitPartCards.Length; i++)
                {
                    var card = _pitPartCards[i];
                    var partState = playerVitals.GetPart(card.Part);
                    bool selected = session.SelectedPart == card.Part;

                    card.CardBg.color = selected ? SteelbondUiTheme.BgButtonActive : SteelbondUiTheme.BgCard;
                    card.IntegrityText.text = $"{partState.CurrentIntegrity:0}% / Trần {partState.MaxHealCap:0}%";
                    card.FaultText.text = GetFaultVietnamese(partState.ActiveFault);
                    card.FaultText.color = partState.ActiveFault == RepairErrorType.None
                        ? SteelbondUiTheme.StatusHealthy
                        : SteelbondUiTheme.AccentAmber;

                    float cur01 = Mathf.Clamp01(partState.CurrentIntegrity / 100f);
                    float cap01 = Mathf.Clamp01(partState.MaxHealCap / 100f);
                    card.FillImage.rectTransform.anchorMax = new Vector2(cur01, 1f);
                    card.FillImage.color = SteelbondUiTheme.GetIntegrityColor(partState.CurrentIntegrity);
                    card.CapLostImage.rectTransform.anchorMin = new Vector2(cap01, 0f);
                    card.CapLostImage.rectTransform.anchorMax = Vector2.one;
                    card.CapNotchRect.anchorMin = new Vector2(cap01, 0f);
                    card.CapNotchRect.anchorMax = new Vector2(cap01, 1f);
                }

                var selPart = playerVitals.GetPart(session.SelectedPart);
                if (_pitDiagTitleText != null)
                {
                    _pitDiagTitleText.text = $"CHẨN ĐOÁN: {GetBodyPartVietnamese(session.SelectedPart)}  —  {GetFaultVietnamese(selPart.ActiveFault)}";
                }
                if (_pitDiagDetailsText != null)
                {
                    float recoverable = Mathf.Max(0f, selPart.MaxHealCap - selPart.CurrentIntegrity);
                    _pitDiagDetailsText.text =
                        $"• Độ bền hiện tại: <b>{selPart.CurrentIntegrity:0.0}%</b>   |   Trần hồi phục (UFC-5 Cap): <b>{selPart.MaxHealCap:0.0}%</b>\n" +
                        $"• Nhiệt tích tụ: <b>{selPart.Heat:0.0}%</b>   |   Giáp ngoài: <b>{(selPart.IsArmorExposed ? "ĐÃ BUNG (Lộ Khung Xương)" : "Còn nguyên")}</b>\n" +
                        $"• Lỗi ưu tiên: <b>{GetFaultVietnamese(selPart.ActiveFault)}</b>\n" +
                        $"• Dự kiến phục hồi tối đa trong trần hiện tại: <b>+{recoverable:0.0}%</b> (Thay nóng linh kiện có thể nâng trần lên 85%!)";
                }
            }

            // Step 2 Minigame live state
            if (step == 1)
            {
                bool isHotSwap = session.ActiveError == RepairErrorType.JointHotSwap;
                if (_pitMiniHeaderText != null)
                    _pitMiniHeaderText.text = $"BƯỚC 2: {GetFaultVietnamese(session.ActiveError).ToUpperInvariant()}  ({GetBodyPartVietnamese(session.SelectedPart)})";

                if (_pitMiniPromptText != null)
                    _pitMiniPromptText.text = string.IsNullOrEmpty(activePrompt)
                        ? GetDefaultMinigameInstruction(session.ActiveError)
                        : activePrompt;

                if (_pitMiniSweetRect != null)
                {
                    _pitMiniSweetRect.anchorMin = new Vector2(Mathf.Clamp01(sweetMin01), 0f);
                    _pitMiniSweetRect.anchorMax = new Vector2(Mathf.Clamp01(sweetMax01), 1f);
                }
                if (_pitMiniNeedleRect != null)
                {
                    float g = Mathf.Clamp01(minigameGauge01);
                    _pitMiniNeedleRect.anchorMin = new Vector2(g, 0f);
                    _pitMiniNeedleRect.anchorMax = new Vector2(g, 1f);
                }

                float prog01 = Mathf.Clamp01(session.CurrentMinigameProgress01);
                if (_pitMiniProgressFill != null)
                    _pitMiniProgressFill.rectTransform.anchorMax = new Vector2(prog01, 1f);
                if (_pitMiniProgressText != null)
                    _pitMiniProgressText.text = $"TIẾN ĐỘ SỬA CHỮA: {prog01 * 100f:0}%";

                if (_pitMiniHoldActionGo != null) _pitMiniHoldActionGo.SetActive(!isHotSwap);
                if (_pitMiniHotSwapRowGo != null) _pitMiniHotSwapRowGo.SetActive(isHotSwap);

                if (_pitMiniHoldActionText != null)
                {
                    _pitMiniHoldActionText.text = session.ActiveError == RepairErrorType.CoreCoolantPurge
                        ? "[SPACE / NHẤN]  XẢ XUNG NITƠ LÀM MÁT"
                        : session.ActiveError == RepairErrorType.HydraulicLeakBalance
                            ? "[GIỮ SPACE / GIỮ CHUỘT]  BƠM CÂN ÁP THỦY LỰC"
                            : "[GIỮ SPACE / GIỮ CHUỘT]  HÀN HỒ QUANG NỨT GIÁP";
                }

                if (isHotSwap)
                {
                    string[] labels = (hotSwapKeys != null && hotSwapKeys.Length == 4)
                        ? hotSwapKeys
                        : new[] { "W (LÊN)", "A (TRÁI)", "S (XUỐNG)", "D (PHẢI)" };
                    for (int i = 0; i < 4; i++)
                    {
                        bool isCurrent = i == hotSwapStepIndex;
                        bool isDone = i < hotSwapStepIndex;
                        _pitHotSwapBtnBgs[i].color = isDone
                            ? SteelbondUiTheme.StatusHealthy
                            : isCurrent ? SteelbondUiTheme.AccentAmber : SteelbondUiTheme.BgButton;
                        _pitHotSwapBtnTexts[i].text = isDone ? $"✓ {labels[i]}" : labels[i];
                        _pitHotSwapBtnTexts[i].color = (isDone || isCurrent)
                            ? new Color(0.03f, 0.05f, 0.08f, 1f)
                            : SteelbondUiTheme.TextPrimary;
                    }
                }
            }
            else if (step == 2)
            {
                if (_pitCalibSweetRect != null)
                {
                    _pitCalibSweetRect.anchorMin = new Vector2(Mathf.Clamp01(sweetMin01), 0f);
                    _pitCalibSweetRect.anchorMax = new Vector2(Mathf.Clamp01(sweetMax01), 1f);
                }
                if (_pitCalibNeedleRect != null)
                {
                    float g = Mathf.Clamp01(minigameGauge01);
                    _pitCalibNeedleRect.anchorMin = new Vector2(g, 0f);
                    _pitCalibNeedleRect.anchorMax = new Vector2(g, 1f);
                }
                if (_pitCalibStatusText != null)
                {
                    _pitCalibStatusText.text = string.IsNullOrEmpty(activePrompt)
                        ? "Nhấn [SPACE] hoặc bấm nút bên dưới đúng lúc kim xanh đi qua vùng VÀNG để khóa Hiệu chỉnh (+20% chất lượng sửa)!"
                        : activePrompt;
                }
            }

            if (_pitFooterCountText != null)
            {
                _pitFooterCountText.text = $"Đã sửa xong: {session.PartsRepairedCount} bộ phận  •  Hiệp {session.RoundNumber}";
            }
        }

        public void ShowPostKoBanner(string message)
        {
            BuildUiIfNeeded();
            if (_postKoBannerText != null) _postKoBannerText.text = message ?? string.Empty;
            if (_postKoBannerGo != null) _postKoBannerGo.SetActive(!string.IsNullOrEmpty(message));
        }

        public void HidePostKoBanner()
        {
            if (_postKoBannerGo != null) _postKoBannerGo.SetActive(false);
        }

        public void ShowDecisiveBlowReplayBanner(string headlineVi)
        {
            BuildUiIfNeeded();
            _isDecisiveBlowReplayBannerActive = true;
            if (_replayBannerText != null)
            {
                string detail = string.IsNullOrWhiteSpace(headlineVi) ? "ĐÒN QUYẾT ĐỊNH" : headlineVi.Trim().ToUpperInvariant();
                _replayBannerText.text = $"●  REPLAY ĐÒN QUYẾT ĐỊNH 0.24x  —  {detail}";
            }
            if (_replaySkipBtnText != null)
            {
                _replaySkipBtnText.text = "[R] / [SPACE]  BỎ QUA REPLAY  >>";
            }
            if (_replayRoot != null) _replayRoot.SetActive(true);
        }

        public void HideDecisiveBlowReplayBanner()
        {
            _isDecisiveBlowReplayBannerActive = false;
            if (_replaySkipBtnText != null)
            {
                _replaySkipBtnText.text = "[R]  BỎ QUA REPLAY  >>";
            }
            if (_replayRoot != null && _currentPhase != GameMatchPhase.SlowMoReplay)
            {
                _replayRoot.SetActive(false);
            }
        }

        public void SetMatchResultPanelVisible(bool visible)
        {
            BuildUiIfNeeded();
            if (_resultRoot != null) _resultRoot.SetActive(visible);
        }

        public void ShowMatchResult(int winnerIndex, FightStoppageReason reason, MatchScoreboardState scoreboard, bool hasDecisiveReplay = false)
        {
            BuildUiIfNeeded();
            SetPhase(GameMatchPhase.MatchResult);
            HidePostKoBanner();
            HideDecisiveBlowReplayBanner();

            bool playerWon = winnerIndex == 0;
            string playerName = _playerHud?.LastSnapshot?.FighterName ?? "IRONCLAD MK-IV";
            string oppName = _opponentHud?.LastSnapshot?.FighterName ?? "OBSIDIAN REX";

            if (_resultHeadlineText != null)
            {
                _resultHeadlineText.text = playerWon
                    ? $"CHIẾN THẮNG!  —  {playerName}"
                    : $"THẤT BẠI  —  {oppName} CHIẾN THẮNG";
                _resultHeadlineText.color = playerWon ? SteelbondUiTheme.AccentCyan : SteelbondUiTheme.AccentCrimson;
            }

            if (_resultStoppageText != null)
            {
                _resultStoppageText.text = GetStoppageVietnamese(reason);
            }

            if (_resultSummaryText != null)
            {
                _resultSummaryText.text = scoreboard != null && !string.IsNullOrEmpty(scoreboard.StoppageSummary)
                    ? scoreboard.StoppageSummary
                    : (playerWon ? "Đòn đánh cơ khí chuẩn xác đã áp đảo hoàn toàn đối thủ!" : "Hệ thống khung xương không thể tiếp tục thi đấu.");
            }

            if (_resultStatsText != null)
            {
                int rounds = scoreboard != null ? scoreboard.CurrentRound : 1;
                int pHits = scoreboard != null ? scoreboard.PlayerCleanHits : 0;
                int oHits = scoreboard != null ? scoreboard.OpponentCleanHits : 0;
                int pKd = scoreboard != null ? scoreboard.PlayerKnockdowns : 0;
                int oKd = scoreboard != null ? scoreboard.OpponentKnockdowns : 0;
                int pAvg = _playerHud?.LastSnapshot != null ? Mathf.RoundToInt(_playerHud.LastSnapshot.GetAverageIntegrity01() * 100f) : 100;
                int oAvg = _opponentHud?.LastSnapshot != null ? Mathf.RoundToInt(_opponentHud.LastSnapshot.GetAverageIntegrity01() * 100f) : 0;
                int bond = _playerHud?.LastSnapshot != null ? _playerHud.LastSnapshot.BondLevel : 1;

                _resultStatsText.text =
                    $"Hiệp đã đấu: <b>{rounds}</b>   |   Liên Kết HLV–Robot: <b>Cấp {bond}</b>\n" +
                    $"Đòn trúng đích: <b>Bạn {pHits}</b>  vs  <b>Đối thủ {oHits}</b>\n" +
                    $"Số lần bị Knockdown: <b>Bạn {pKd}</b>  vs  <b>Đối thủ {oKd}</b>\n" +
                    $"Độ bền trung bình còn lại: <b>Bạn {pAvg}%</b>  vs  <b>Đối thủ {oAvg}%</b>";
            }

            if (_watchDecisiveReplayBtnGo != null)
            {
                _watchDecisiveReplayBtnGo.SetActive(hasDecisiveReplay);
            }
            if (_resultRoot != null)
            {
                _resultRoot.SetActive(true);
            }
        }

        private void SubscribeEvents()
        {
            CombatEvents.OnVitalsUpdated += HandleVitalsUpdated;
            CombatEvents.OnCameraModeChanged += HandleCameraModeChanged;
            CombatEvents.OnArenaHazardChanged += HandleHazardChanged;
            CombatEvents.OnVoiceCommandRecognized += HandleVoiceCommandRecognized;
            CombatEvents.OnVoiceActionRecognized += HandleVoiceActionRecognized;
            CombatEvents.OnShowcaseActionRequested += HandleShowcaseActionRequested;
            CombatEvents.OnHitLanded += HandleHitLanded;
            CombatEvents.OnSlowMoReplayStarted += HandleSlowMoReplayStarted;
            CombatEvents.OnMatchEnded += HandleMatchEnded;
            CombatEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
            CombatEvents.OnCounterBreakerLanded += HandleCounterBreakerLanded;
            CombatEvents.OnGuardCrushed += HandleGuardCrushed;
            CombatEvents.OnUnderdogSurgeChanged += HandleUnderdogSurgeChanged;
            CombatEvents.OnRapidVoiceChainQueued += HandleRapidVoiceChainQueued;
            CombatEvents.OnVoiceQueueTickerUpdated += HandleVoiceQueueTickerUpdated;
            CombatEvents.OnShadowModeStateChanged += HandleShadowModeStateChanged;
        }

        private void UnsubscribeEvents()
        {
            CombatEvents.OnVitalsUpdated -= HandleVitalsUpdated;
            CombatEvents.OnCameraModeChanged -= HandleCameraModeChanged;
            CombatEvents.OnArenaHazardChanged -= HandleHazardChanged;
            CombatEvents.OnVoiceCommandRecognized -= HandleVoiceCommandRecognized;
            CombatEvents.OnVoiceActionRecognized -= HandleVoiceActionRecognized;
            CombatEvents.OnShowcaseActionRequested -= HandleShowcaseActionRequested;
            CombatEvents.OnHitLanded -= HandleHitLanded;
            CombatEvents.OnSlowMoReplayStarted -= HandleSlowMoReplayStarted;
            CombatEvents.OnMatchEnded -= HandleMatchEnded;
            CombatEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;
            CombatEvents.OnCounterBreakerLanded -= HandleCounterBreakerLanded;
            CombatEvents.OnGuardCrushed -= HandleGuardCrushed;
            CombatEvents.OnUnderdogSurgeChanged -= HandleUnderdogSurgeChanged;
            CombatEvents.OnRapidVoiceChainQueued -= HandleRapidVoiceChainQueued;
            CombatEvents.OnVoiceQueueTickerUpdated -= HandleVoiceQueueTickerUpdated;
            CombatEvents.OnShadowModeStateChanged -= HandleShadowModeStateChanged;

            if (_voiceManager != null)
            {
                _voiceManager.OnVoiceStateChanged -= RefreshVoiceWidgets;
            }
        }

        private void ResolveVoiceManager()
        {
            var fromHub = ServiceHub.VoiceCommands as VoiceCommandManager;
            if (fromHub != null)
            {
                BindVoiceManager(fromHub);
                return;
            }

            var found = FindObjectsByType<VoiceCommandManager>();
            if (found != null && found.Length > 0)
            {
                BindVoiceManager(found[0]);
            }
        }

        private void HandleVitalsUpdated(RobotVitalsSnapshot snapshot)
        {
            UpdateVitals(snapshot);
        }

        private void HandleCameraModeChanged(CameraMode mode)
        {
            _currentCameraMode = mode;
            RefreshCameraButtons(mode);
            RefreshCockpitVisibility();
        }

        private void HandleHazardChanged(ArenaHazardMode mode)
        {
            SetSelectedHazardMode(mode);
        }

        private void HandleVoiceCommandRecognized(VoiceCommandSlot slot, string transcript)
        {
            if (slot == null) return;
            ShowVoiceToast($"» LỆNH THOẠI: {slot.DisplayLabel}  (\"{transcript}\")");
            RefreshVoiceWidgets();
        }

        private void HandleVoiceActionRecognized(VoiceActionBinding binding, float confidence01, string engineSource)
        {
            if (binding == null) return;
            int pct = Mathf.RoundToInt(Mathf.Clamp01(confidence01) * 100f);
            ShowVoiceToast($"» LỆNH THOẠI: {binding.DisplayNameVn.ToUpperInvariant()}  ({pct}% • {engineSource})");
            RefreshVoiceWidgets();
        }

        private void HandleShowcaseActionRequested(VoiceActionBinding binding)
        {
            RefreshVoiceWidgets();
        }

        private void HandleHitLanded(AttackHitInfo hit)
        {
            if (hit.DefenderIndex == 0 && hit.TargetPart == BodyPartId.Head)
            {
                _cockpitHitFlash = Mathf.Clamp01(_cockpitHitFlash + 0.65f);
            }
        }

        private void HandleSlowMoReplayStarted(AttackHitInfo hit, float slowMoScale)
        {
            if (_isDecisiveBlowReplayBannerActive) return;
            if (_replayBannerText != null)
            {
                _replayBannerText.text = $"●  REPLAY CHẬM {slowMoScale:0.00}x  —  KNOCKDOWN ({GetBodyPartVietnamese(hit.TargetPart).ToUpperInvariant()})";
            }
        }

        private void HandleMatchEnded(int winnerIndex, FightStoppageReason reason, MatchScoreboardState scoreboard)
        {
            // MatchDirector orchestrates the 3-phase Post-KO Fall Hold -> Decisive Replay -> Post-Replay Hold
            // sequence and explicitly calls ShowMatchResult(..., hasDecisiveReplay) at EndMatchShown.
            if (_resultRoot != null && !_resultRoot.activeSelf)
            {
                ShowMatchResult(winnerIndex, reason, scoreboard, _watchDecisiveReplayBtnGo != null && _watchDecisiveReplayBtnGo.activeSelf);
            }
        }

        private void HandleGamePhaseChanged(GameMatchPhase prev, GameMatchPhase next)
        {
            SetPhase(next);
            UpdateShadowPipAnchor();
            UpdateNoisyBoyTickerAnchor();
        }

        private void HandleCounterBreakerLanded(int attackerIndex, int defenderIndex, Vector3 hitPoint)
        {
            string who = attackerIndex == 0 ? "BẠN" : "ĐỐI THỦ";
            ShowCombatCallout(
                $"» PHÁ ĐÒN!  (COUNTER BREAKER +35% — {who})",
                new Color(0.05f, 0.28f, 0.38f, 0.94f),
                SteelbondUiTheme.AccentCyan,
                2.3f);
        }

        private void HandleGuardCrushed(int brokenFighterIndex, Vector3 hitPoint)
        {
            string victim = brokenFighterIndex == 0 ? "GIÁP THỦ BẠN VỠ!" : "ĐỐI THỦ VỠ THỦ!";
            ShowCombatCallout(
                $"» VỠ THỦ!  (GUARD CRUSH — {victim})",
                new Color(0.42f, 0.08f, 0.10f, 0.94f),
                SteelbondUiTheme.AccentAmber,
                2.5f);
        }

        private void HandleUnderdogSurgeChanged(int fighterIndex, bool active)
        {
            var hud = fighterIndex == 0 ? _playerHud : _opponentHud;
            if (hud?.UnderdogBadgeGo != null) hud.UnderdogBadgeGo.SetActive(active);

            if (active)
            {
                string who = fighterIndex == 0 ? "CHIẾN BINH BẠN" : "ĐỐI THỦ";
                ShowCombatCallout(
                    $"» Ý CHÍ THÉP!  (UNDERDOG SURGE — {who} +12% TỐC ĐỘ)",
                    new Color(0.10f, 0.24f, 0.44f, 0.94f),
                    SteelbondUiTheme.AccentAmber,
                    2.6f);
            }
        }

        private void HandleRapidVoiceChainQueued(string[] moveNamesVn, float confidence01)
        {
            if (moveNamesVn == null || moveNamesVn.Length == 0) return;
            int pct = Mathf.RoundToInt(Mathf.Clamp01(confidence01) * 100f);
            string chain = string.Join(" -> ", moveNamesVn).ToUpperInvariant();
            if (!IsNoisyBoyTickerVisible)
            {
                ShowVoiceToast($"» CHUỖI NHANH: {chain} ({pct}%)");
            }
            ShowCombatCallout(
                $"» CHUỖI LỆNH NHANH: {chain}  ({pct}%)",
                new Color(0.06f, 0.22f, 0.34f, 0.92f),
                SteelbondUiTheme.AccentCyan,
                2.4f);
            RefreshVoiceWidgets();
        }

        private void HandleVoiceQueueTickerUpdated(VoiceQueueTickerSnapshot snapshot)
        {
            _lastTickerSnapshot = snapshot;
            if (_noisyBoyTickerRoot == null) return;

            bool allowedPhase = _currentPhase == GameMatchPhase.HangarInspect ||
                                _currentPhase == GameMatchPhase.Fighting ||
                                _currentPhase == GameMatchPhase.RoundIntro;
            bool hasSteps = allowedPhase && snapshot.Steps != null && snapshot.Steps.Length > 0 && snapshot.TotalCount > 0;
            _noisyBoyTickerRoot.SetActive(hasSteps);
            if (!hasSteps)
            {
                _activeTickerChipIndex = -1;
                return;
            }

            UpdateNoisyBoyTickerAnchor();

            if (_noisyBoyTickerHeaderText != null)
            {
                _noisyBoyTickerHeaderText.text = $"NOISY-BOY COMBO QUEUE  ({snapshot.CompletedCount}/{snapshot.TotalCount})";
            }
            if (_noisyBoyTickerEngineBadge != null)
            {
                _noisyBoyTickerEngineBadge.text = !string.IsNullOrEmpty(snapshot.EngineSummary)
                    ? snapshot.EngineSummary
                    : (_voiceManager != null && _voiceManager.RapidChainMode ? "32-Dim Rapid" : "Voice Stream");
            }

            _activeTickerChipIndex = -1;
            int count = Mathf.Min(snapshot.Steps.Length, MaxTickerChips);
            for (int i = 0; i < MaxTickerChips; i++)
            {
                if (_tickerChipRoots[i] == null) continue;
                bool active = i < count;
                _tickerChipRoots[i].SetActive(active);
                if (!active) continue;

                var step = snapshot.Steps[i];
                string lbl = !string.IsNullOrEmpty(step.LabelVn) ? step.LabelVn : step.Kind.ToString().ToUpperInvariant();
                if (step.Status == 2)
                {
                    // Completed step: dim green chip
                    _tickerChipBgs[i].color = new Color(0.08f, 0.28f, 0.19f, 0.92f);
                    _tickerChipTexts[i].text = $"✓ {lbl}";
                    _tickerChipTexts[i].color = new Color(0.56f, 0.92f, 0.72f, 0.92f);
                }
                else if (step.Status == 1)
                {
                    // Executing step: pulsing gold/cyan chip
                    _activeTickerChipIndex = i;
                    _tickerChipBgs[i].color = SteelbondUiTheme.AccentAmber;
                    _tickerChipTexts[i].text = $"▶ {lbl}";
                    _tickerChipTexts[i].color = new Color(0.03f, 0.05f, 0.08f, 1f);
                }
                else
                {
                    // Queued upcoming step: crisp cyan industrial chip
                    _tickerChipBgs[i].color = new Color(0.06f, 0.24f, 0.36f, 0.96f);
                    _tickerChipTexts[i].text = $"◦ {lbl}";
                    _tickerChipTexts[i].color = SteelbondUiTheme.AccentCyan;
                }
            }
        }

        private void UpdateNoisyBoyTickerAnchor()
        {
            if (_noisyBoyTickerRect == null) return;

            if (_currentPhase == GameMatchPhase.HangarInspect)
            {
                // Top-center cleanly clear of BrandHeader (left), VoiceStudio (right), and ShadowPiP!
                _noisyBoyTickerRect.anchorMin = new Vector2(0.5f, 1f);
                _noisyBoyTickerRect.anchorMax = new Vector2(0.5f, 1f);
                _noisyBoyTickerRect.pivot = new Vector2(0.5f, 1f);
                _noisyBoyTickerRect.anchoredPosition = new Vector2(-10f, -22f);
                _noisyBoyTickerRect.sizeDelta = new Vector2(676f, 64f);
            }
            else
            {
                // Fighting: bottom-left stacked cleanly right above VoiceTacticalDeck (top edge y=154)
                _noisyBoyTickerRect.anchorMin = new Vector2(0f, 0f);
                _noisyBoyTickerRect.anchorMax = new Vector2(0f, 0f);
                _noisyBoyTickerRect.pivot = new Vector2(0f, 0f);
                _noisyBoyTickerRect.anchoredPosition = new Vector2(24f, 160f);
                _noisyBoyTickerRect.sizeDelta = new Vector2(634f, 64f);
            }
        }

        private void UpdateNoisyBoyTickerPulse()
        {
            if (_noisyBoyTickerRoot == null || !_noisyBoyTickerRoot.activeSelf) return;
            if (_activeTickerChipIndex >= 0 && _activeTickerChipIndex < MaxTickerChips && _tickerChipBgs[_activeTickerChipIndex] != null)
            {
                float p = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 11f);
                _tickerChipBgs[_activeTickerChipIndex].color = Color.Lerp(SteelbondUiTheme.AccentAmber, SteelbondUiTheme.AccentCyan, p * 0.45f);
            }
        }

        private void HandleShadowModeStateChanged(bool active, string statusText)
        {
            RefreshShadowUiState(active, statusText);
        }

        private void ResolveShadowController()
        {
            if (WebcamShadowController.Instance != null)
            {
                BindShadowController(WebcamShadowController.Instance);
                return;
            }
            var found = FindObjectsByType<WebcamShadowController>();
            if (found != null && found.Length > 0)
            {
                BindShadowController(found[0]);
            }
        }

        public void ShowCombatCallout(string message, Color bgColor, Color textColor, float duration = 2.2f)
        {
            if (_combatCalloutText != null)
            {
                _combatCalloutText.text = message;
                _combatCalloutText.color = textColor;
            }
            if (_combatCalloutBg != null) _combatCalloutBg.color = bgColor;
            _combatCalloutTimer = duration;
            if (_combatCalloutGroup != null) _combatCalloutGroup.alpha = 1f;
        }

        public void SetChinExposedWarning(bool active)
        {
            if (_chinExposedBadgeGo == null) return;
            bool show = active && _currentPhase == GameMatchPhase.Fighting;
            if (_chinExposedBadgeGo.activeSelf != show)
            {
                _chinExposedBadgeGo.SetActive(show);
            }
        }

        public void ShowFlashChinKnockdownCallout(int victimFighterIndex)
        {
            string victim = victimFighterIndex == 0 ? "BẠN" : "ĐỐI THỦ";
            ShowCombatCallout(
                $"» KNOCKDOWN HỞ MẶT!  (CHIN FLASH KD — {victim})",
                new Color(0.46f, 0.06f, 0.08f, 0.96f),
                new Color(1f, 0.84f, 0.24f, 1f),
                2.2f);
        }

        public void ShowSmotheredPunchAlert()
        {
            if (_smotheredAlertText != null)
            {
                _smotheredAlertText.text = "⚠ KẸT TẦM ĐẤM GẦN  (SMOTHERED — DÙNG MÓC / THƯỢNG ĐÀI)";
            }
            _smotheredAlertTimer = 1.2f;
            if (_smotheredAlertGroup != null) _smotheredAlertGroup.alpha = 1f;
        }

        public void ShowFistClashCallout()
        {
            ShowCombatCallout(
                "» ĐỐI ĐẤM THÉP!  (FIST CLASH)",
                new Color(0.42f, 0.24f, 0.04f, 0.95f),
                new Color(1f, 0.88f, 0.30f, 1f),
                1.6f);
        }

        public void ShowPerfectParryCallout(bool isPlayerDefender)
        {
            string who = isPlayerDefender ? "BẠN" : "ĐỐI THỦ";
            ShowCombatCallout(
                $"» PHẢN ĐÒN HOÀN HẢO!  (PERFECT PARRY +35% — {who})",
                new Color(0.04f, 0.30f, 0.42f, 0.96f),
                new Color(0.30f, 0.96f, 1f, 1f),
                1.8f);
        }

        public void SetCounterBuffBadge(bool active)
        {
            if (_counterBuffBadgeGo == null) return;
            bool show = active && _currentPhase == GameMatchPhase.Fighting;
            if (_counterBuffBadgeGo.activeSelf != show)
            {
                _counterBuffBadgeGo.SetActive(show);
            }
        }

        public void SetPerfOverlayVisible(bool visible)
        {
            BuildUiIfNeeded();
            if (_perfPanelRoot != null) _perfPanelRoot.SetActive(visible);
            if (_hangarPerfToggleBg != null)
            {
                _hangarPerfToggleBg.color = visible
                    ? new Color(0.10f, 0.52f, 0.36f, 0.96f)
                    : SteelbondUiTheme.BgButton;
            }
            if (_hangarPerfToggleText != null)
            {
                _hangarPerfToggleText.text = visible ? "● [F11] FPS" : "[F11] FPS";
            }
        }

        public void SetMusicMutedVisual(bool muted)
        {
            _isMusicMutedVisual = muted;
            if (_hangarMusicBtnBg != null)
            {
                _hangarMusicBtnBg.color = muted
                    ? new Color(0.42f, 0.14f, 0.16f, 0.94f)
                    : new Color(0.10f, 0.44f, 0.34f, 0.94f);
            }
            if (_hangarMusicBtnText != null)
            {
                _hangarMusicBtnText.text = muted ? "[F12] NHẠC: TẮT" : "[F12] NHẠC: BẬT";
                _hangarMusicBtnText.color = muted ? SteelbondUiTheme.TextSecondary : Color.white;
            }
        }

        public void SetGraphicsQualityLabel(string tierLabel)
        {
            if (string.IsNullOrWhiteSpace(tierLabel)) return;
            _currentQualityTierLabel = tierLabel;
            if (_perfTierBtnText != null)
            {
                _perfTierBtnText.text = $"CHẤT LƯỢNG: {_currentQualityTierLabel}  (BẤM ĐỔI)";
            }
            if (_hangarQualityBtnText != null)
            {
                string shortTier = _currentQualityTierLabel == "ULTRA CINEMA" ? "ULTRA"
                    : _currentQualityTierLabel == "PERFORMANCE" ? "PERF" : "HIGH 60";
                _hangarQualityBtnText.text = $"ĐỒ HỌA: {shortTier}";
            }
        }

        /// <summary>
        /// Throttled at 4 Hz by SteelbondMatchDirector (only called while PerfTelemetryPanel is open — 0 per-frame GC).
        /// </summary>
        public void UpdatePerfTelemetry(float fps, float avgMs, float p95Ms, float renderScale, string tierLabel, bool scalingActive)
        {
            if (_perfPanelRoot == null || !_perfPanelRoot.activeSelf) return;

            if (_perfFpsText != null)
            {
                _perfFpsText.text = $"{fps:0.0} FPS";
                _perfFpsText.color = fps >= 57.5f
                    ? SteelbondUiTheme.StatusHealthy
                    : fps >= 48f ? SteelbondUiTheme.AccentAmber : SteelbondUiTheme.AccentCrimson;
            }

            if (_perfFrameStatsText != null)
            {
                int scalePct = Mathf.RoundToInt(renderScale * 100f);
                string autoTag = scalingActive ? "  [AUTO]" : string.Empty;
                _perfFrameStatsText.text = $"Avg {avgMs:0.0}ms  |  P95 {p95Ms:0.0}ms  |  Scale {scalePct}%{autoTag}";
            }

            if (!string.IsNullOrEmpty(tierLabel) && tierLabel != _currentQualityTierLabel)
            {
                SetGraphicsQualityLabel(tierLabel);
            }
        }

        private void UpdateBoxingTacticalAlerts(float dt)
        {
            if (_chinExposedBadgeGo != null && _chinExposedBadgeGo.activeSelf)
            {
                if (_currentPhase != GameMatchPhase.Fighting)
                {
                    _chinExposedBadgeGo.SetActive(false);
                }
                else if (_chinExposedBadgeBg != null)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 11f);
                    _chinExposedBadgeBg.color = Color.Lerp(
                        new Color(0.48f, 0.14f, 0.04f, 0.94f),
                        new Color(0.76f, 0.12f, 0.12f, 0.98f),
                        pulse);
                }
            }

            if (_counterBuffBadgeGo != null && _counterBuffBadgeGo.activeSelf)
            {
                if (_currentPhase != GameMatchPhase.Fighting)
                {
                    _counterBuffBadgeGo.SetActive(false);
                }
                else if (_counterBuffBadgeBg != null)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 12f);
                    _counterBuffBadgeBg.color = Color.Lerp(
                        new Color(0.05f, 0.34f, 0.46f, 0.95f),
                        new Color(0.10f, 0.58f, 0.68f, 0.98f),
                        pulse);
                }
            }

            if (_smotheredAlertGroup != null)
            {
                if (_smotheredAlertTimer > 0f)
                {
                    _smotheredAlertTimer -= dt;
                    _smotheredAlertGroup.alpha = Mathf.Clamp01(_smotheredAlertTimer / 0.30f);
                }
                else if (_smotheredAlertGroup.alpha > 0f)
                {
                    _smotheredAlertGroup.alpha = 0f;
                }
            }
        }

        private void UpdateCombatCalloutBanner(float dt)
        {
            if (_combatCalloutGroup == null) return;
            if (_combatCalloutTimer > 0f)
            {
                _combatCalloutTimer -= dt;
                _combatCalloutGroup.alpha = Mathf.Clamp01(_combatCalloutTimer / 0.45f);
            }
            else if (_combatCalloutGroup.alpha > 0f)
            {
                _combatCalloutGroup.alpha = 0f;
            }
        }

        private void RefreshShadowUiState(bool active, string statusText)
        {
            bool showPip = active && (_currentPhase == GameMatchPhase.HangarInspect ||
                                      _currentPhase == GameMatchPhase.Fighting ||
                                      _currentPhase == GameMatchPhase.RoundIntro);
            if (_shadowPipRoot != null) _shadowPipRoot.SetActive(showPip);

            Color activeCol = new Color(0.10f, 0.56f, 0.36f, 0.96f);
            if (_hangarShadowBtnBg != null) _hangarShadowBtnBg.color = active ? activeCol : SteelbondUiTheme.BgButton;
            if (_hangarShadowBtnText != null)
            {
                _hangarShadowBtnText.text = active
                    ? "● SHADOW CAM: ĐANG BẬT  [F9]"
                    : "[F9]  SHADOW CAM (CHARLIE MODE)";
                _hangarShadowBtnText.color = active ? Color.white : SteelbondUiTheme.AccentAmber;
            }
            if (_fightShadowBtnBg != null) _fightShadowBtnBg.color = active ? activeCol : SteelbondUiTheme.BgButton;
            if (_fightShadowBtnText != null)
            {
                _fightShadowBtnText.text = active ? "[F9] Shadow ON" : "[F9] Shadow";
            }
            if (_shadowPipStatusText != null && !string.IsNullOrEmpty(statusText))
            {
                _shadowPipStatusText.text = statusText;
            }
            UpdateShadowPipAnchor();
        }

        private void UpdateShadowPipAnchor()
        {
            if (_shadowPipRect == null) return;

            if (_currentPhase == GameMatchPhase.HangarInspect)
            {
                if (_voiceTrainerOpen)
                {
                    // Bottom-left right next to LeftControlDock so center robot & right Voice Studio stay 100% clear
                    _shadowPipRect.anchorMin = new Vector2(0f, 0f);
                    _shadowPipRect.anchorMax = new Vector2(0f, 0f);
                    _shadowPipRect.pivot = new Vector2(0f, 0f);
                    _shadowPipRect.anchoredPosition = new Vector2(424f, 24f);
                }
                else
                {
                    // Top-right cleanly clear of StartFightButton at bottom-right
                    _shadowPipRect.anchorMin = new Vector2(1f, 1f);
                    _shadowPipRect.anchorMax = new Vector2(1f, 1f);
                    _shadowPipRect.pivot = new Vector2(1f, 1f);
                    _shadowPipRect.anchoredPosition = new Vector2(-24f, -22f);
                }
            }
            else
            {
                // Fighting: cleanly stacked above BottomRightControls (ends at y=154)
                _shadowPipRect.anchorMin = new Vector2(1f, 0f);
                _shadowPipRect.anchorMax = new Vector2(1f, 0f);
                _shadowPipRect.pivot = new Vector2(1f, 0f);
                _shadowPipRect.anchoredPosition = new Vector2(-24f, 168f);
            }
        }

        private void UpdateShadowPipMonitor(float dt)
        {
            if (_shadowPipRoot == null || !_shadowPipRoot.activeSelf || _shadowController == null) return;

            if (_shadowPipPreviewImg != null)
            {
                Texture tex = _shadowController.ActivePreviewTexture;
                if (_shadowPipPreviewImg.texture != tex)
                {
                    _shadowPipPreviewImg.texture = tex;
                }
                // Overlay texture is already pre-mirrored with right-side-up tracking overlays!
                _shadowPipPreviewImg.uvRect = new Rect(0f, 0f, 1f, 1f);
            }

            if (_shadowPipModeBadge != null)
            {
                _shadowPipModeBadge.text = _shadowController.IsUsingPhysicalWebcam ? "[CV WEBCAM]" : "[MOUSE CV]";
            }
            if (_shadowPipStatusText != null)
            {
                _shadowPipStatusText.text = !string.IsNullOrEmpty(_shadowController.LastDetectedGestureName)
                    ? _shadowController.LastDetectedGestureName
                    : _shadowController.LastTriggeredMoveLabel;
            }
            if (_shadowSensitivitySlider != null)
            {
                _shadowSensitivitySlider.SetValueWithoutNotify(_shadowController.Sensitivity);
            }
            if (_shadowSensitivityValText != null)
            {
                _shadowSensitivityValText.text = $"Độ nhạy: {_shadowController.Sensitivity:0.0}x";
            }
            if (_shadowLeftBarFill != null)
                _shadowLeftBarFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(_shadowController.LeftZoneMotion01), 1f);
            if (_shadowCenterBarFill != null)
                _shadowCenterBarFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(_shadowController.CenterGuardZone01), 1f);
            if (_shadowRightBarFill != null)
                _shadowRightBarFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(_shadowController.RightZoneMotion01), 1f);
        }

        private void ApplyPhaseVisibility(GameMatchPhase phase)
        {
            bool isHangar = phase == GameMatchPhase.HangarInspect;
            bool isFightHud = phase == GameMatchPhase.Fighting || phase == GameMatchPhase.RoundIntro || phase == GameMatchPhase.KnockdownCount;
            bool isIntro = phase == GameMatchPhase.RoundIntro;
            bool isKd = phase == GameMatchPhase.KnockdownCount;
            bool isReplay = phase == GameMatchPhase.SlowMoReplay;
            bool isPitStop = phase == GameMatchPhase.PitStopRepair;
            bool isResult = phase == GameMatchPhase.MatchResult;

            if (_hangarRoot != null) _hangarRoot.SetActive(isHangar);
            _voiceStudioPanel?.SetOpen(isHangar && _voiceTrainerOpen);
            if (_fightHudRoot != null) _fightHudRoot.SetActive(isFightHud);
            if (_roundIntroRoot != null) _roundIntroRoot.SetActive(isIntro);
            if (_knockdownRoot != null) _knockdownRoot.SetActive(isKd);
            if (_replayRoot != null) _replayRoot.SetActive(isReplay || _isDecisiveBlowReplayBannerActive);
            if (_pitStopRoot != null) _pitStopRoot.SetActive(isPitStop);
            if (_resultRoot != null && !isResult) _resultRoot.SetActive(false);
            if (!isResult && _postKoBannerGo != null) _postKoBannerGo.SetActive(false);
            if (_shadowController != null)
            {
                RefreshShadowUiState(_shadowController.IsActive, _shadowController.StatusText);
            }
            if (_noisyBoyTickerRoot != null)
            {
                bool keepTicker = (isHangar || isFightHud) && _lastTickerSnapshot.Steps != null && _lastTickerSnapshot.TotalCount > 0;
                _noisyBoyTickerRoot.SetActive(keepTicker);
                if (keepTicker) UpdateNoisyBoyTickerAnchor();
            }

            RefreshCockpitVisibility();
        }

        private void RefreshCockpitVisibility()
        {
            if (_cockpitOverlayRoot == null) return;
            bool showCockpit = _currentCameraMode == CameraMode.CockpitFirstPerson
                && (_currentPhase == GameMatchPhase.Fighting
                    || _currentPhase == GameMatchPhase.RoundIntro
                    || _currentPhase == GameMatchPhase.KnockdownCount);
            _cockpitOverlayRoot.SetActive(showCockpit);
        }

        private void ShowVoiceToast(string message)
        {
            if (_voiceToastText != null) _voiceToastText.text = message;
            _voiceToastTimer = 2.6f;
            if (_voiceToastGroup != null) _voiceToastGroup.alpha = 1f;
        }

        private void UpdateVoiceLiveMeters(float dt)
        {
            float mic = _voiceManager != null ? _voiceManager.MicLevel01 : 0f;
            if (_hangarMicFill != null) _hangarMicFill.rectTransform.anchorMax = new Vector2(mic, 1f);
            if (_hudMicFill != null) _hudMicFill.rectTransform.anchorMax = new Vector2(mic, 1f);
            _voiceStudioPanel?.UpdateLiveMeters();

            if (_voiceManager != null)
            {
                for (int i = 0; i < _voiceDeckSlots.Length; i++)
                {
                    if (_voiceDeckSlots[i]?.CooldownOverlay != null)
                    {
                        float cd = _voiceManager.GetSlotCooldownNormalized(i);
                        _voiceDeckSlots[i].CooldownOverlay.rectTransform.anchorMax = new Vector2(1f, cd);
                    }
                }
            }

            if (_voiceToastTimer > 0f)
            {
                _voiceToastTimer -= dt;
                if (_voiceToastGroup != null)
                {
                    _voiceToastGroup.alpha = Mathf.Clamp01(_voiceToastTimer / 0.55f);
                }
            }
            else if (_voiceToastGroup != null && _voiceToastGroup.alpha > 0f)
            {
                _voiceToastGroup.alpha = 0f;
            }
        }

        private void UpdateCockpitVisorVisuals(float dt)
        {
            if (_cockpitOverlayRoot == null || !_cockpitOverlayRoot.activeSelf) return;

            _cockpitHitFlash = Mathf.MoveTowards(_cockpitHitFlash, 0f, dt * 2.2f);
            float headDmg = _playerHud?.LastSnapshot != null ? _playerHud.LastSnapshot.Head.Damage01 : 0f;
            float crackLevel = Mathf.Max(headDmg, _cockpitManualCrack);

            float t1Alpha = Mathf.SmoothStep(0.18f, 0.45f, crackLevel) * 0.92f;
            float t2Alpha = Mathf.SmoothStep(0.45f, 0.72f, crackLevel) * 0.96f;
            float t3Alpha = Mathf.SmoothStep(0.70f, 0.92f, crackLevel);
            if (t3Alpha > 0.05f)
            {
                float flicker = 0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 38f);
                t3Alpha *= flicker;
            }

            SetRawImageAlpha(_cockpitCrackT1Img, Mathf.Clamp01(t1Alpha + _cockpitHitFlash * 0.35f));
            SetRawImageAlpha(_cockpitCrackT2Img, Mathf.Clamp01(t2Alpha + _cockpitHitFlash * 0.25f));
            SetRawImageAlpha(_cockpitCrackT3Img, Mathf.Clamp01(t3Alpha));

            float headInt = (1f - crackLevel) * 100f;
            float coreHeat = _playerHud?.LastSnapshot != null ? _playerHud.LastSnapshot.CoreHeat : 0f;
            int bond = _playerHud?.LastSnapshot != null ? _playerHud.LastSnapshot.BondLevel : 1;
            float latencyMs = Mathf.Max(85f, 220f - VoiceCommandManager.GetBondLatencyReductionMs(bond) + crackLevel * 220f);

            if (_cockpitLeftTelemetry != null)
            {
                _cockpitLeftTelemetry.text =
                    $"QUANG HỌC VISOR\n" +
                    $"CẢM BIẾN ĐẦU: {headInt:0}%\n" +
                    $"NHIỆT LÕI: {180f + coreHeat * 4.2f:0}°C\n" +
                    $"ĐỘ TRỄ THOẠI: {latencyMs:0} ms";
            }

            if (_cockpitRightTelemetry != null)
            {
                string glassState = crackLevel < 0.25f
                    ? "NGUYÊN VẸN"
                    : crackLevel < 0.55f ? "RẠN NỨT CẤP 1"
                    : crackLevel < 0.78f ? "NỨT CẤP 2"
                    : "VỠ KÍNH CẤP 3!";
                _cockpitRightTelemetry.text =
                    $"CHẾ ĐỘ BUỒNG LÁI\n" +
                    $"KÍNH VISOR: {glassState}\n" +
                    $"LIÊN KẾT: CẤP {bond}\n" +
                    $"KHÓA MỤC TIÊU: ONLINE";
            }

            if (_cockpitWarningText != null)
            {
                bool warn = crackLevel >= 0.55f;
                if (_cockpitWarningPillGo != null) _cockpitWarningPillGo.SetActive(warn);
                else _cockpitWarningText.gameObject.SetActive(warn);
                if (warn)
                {
                    float pulse = 0.70f + 0.30f * Mathf.Sin(Time.unscaledTime * 8f);
                    _cockpitWarningText.text = crackLevel >= 0.78f
                        ? "⚠ CẢNH BÁO: VỠ KÍNH BUỒNG LÁI — NGUY CƠ HEAD KO!"
                        : "⚠ CẢNH BÁO: RẠN NỨT CẢM BIẾN ĐẦU";
                    _cockpitWarningText.color = new Color(1f, 0.36f, 0.38f, pulse);
                }
            }
        }

        private void UpdateOverheatPulses()
        {
            PulseCriticalHeat(_playerHud);
            PulseCriticalHeat(_opponentHud);
        }

        private static void PulseCriticalHeat(FighterHudWidgets hud)
        {
            if (hud?.LastSnapshot == null || hud.HeatFill == null) return;
            if (hud.LastSnapshot.CoreHeat >= 80f)
            {
                float p = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 11f);
                hud.HeatFill.color = Color.Lerp(SteelbondUiTheme.AccentAmber, SteelbondUiTheme.AccentCrimson, p);
            }
        }

        private void HandleGlobalHudShortcuts()
        {
            if (IsTypingInInputField()) return;

            if (WasKeyPressed(KeyCode.H, UnityEngine.InputSystem.Key.H))
            {
                _controlsLegendVisible = !_controlsLegendVisible;
                if (_controlsLegendPanel != null) _controlsLegendPanel.SetActive(_controlsLegendVisible);
            }

            bool replayOverlayActive = _currentPhase == GameMatchPhase.SlowMoReplay ||
                                       (_replayRoot != null && _replayRoot.activeSelf);
            if (replayOverlayActive &&
                (WasKeyPressed(KeyCode.R, UnityEngine.InputSystem.Key.R) ||
                 WasKeyPressed(KeyCode.Space, UnityEngine.InputSystem.Key.Space)))
            {
                OnSkipReplayClicked?.Invoke();
            }

            if (_currentPhase == GameMatchPhase.Fighting || _currentPhase == GameMatchPhase.RoundIntro)
            {
                if (WasKeyPressed(KeyCode.F6, UnityEngine.InputSystem.Key.F6))
                    OnQuickTestPitStopClicked?.Invoke();
                else if (WasKeyPressed(KeyCode.F7, UnityEngine.InputSystem.Key.F7))
                    OnDummyModeToggled?.Invoke(!_isDummyOpponent);
                else if (WasKeyPressed(KeyCode.F8, UnityEngine.InputSystem.Key.F8))
                    OnQuickTestKnockdownClicked?.Invoke();
                else if (WasKeyPressed(KeyCode.Tab, UnityEngine.InputSystem.Key.Tab))
                    OnReturnToHangarClicked?.Invoke();
            }
        }

        private static bool IsTypingInInputField()
        {
            var es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null) return false;
            return es.currentSelectedGameObject.GetComponent<UnityEngine.UI.InputField>() != null;
        }

        private static bool WasKeyPressed(KeyCode legacyKey, UnityEngine.InputSystem.Key inputKey)
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null) return kb[inputKey].wasPressedThisFrame;
            return Input.GetKeyDown(legacyKey);
        }

        private void RefreshHangarSelections()
        {
            SteelbondUiPrimitives.SetButtonSelectedVisual(_modelBtnBgs[0], _modelBtnTexts[0], _selectedPlayerModel == RobotModelId.IroncladMkIV, SteelbondUiTheme.BgButtonActive, SteelbondUiTheme.BgButton);
            SteelbondUiPrimitives.SetButtonSelectedVisual(_modelBtnBgs[1], _modelBtnTexts[1], _selectedPlayerModel == RobotModelId.ObsidianRex, new Color(0.55f, 0.16f, 0.20f, 0.96f), SteelbondUiTheme.BgButton);
            SteelbondUiPrimitives.SetButtonSelectedVisual(_modelBtnBgs[2], _modelBtnTexts[2], _selectedPlayerModel == RobotModelId.ShogunPulse, new Color(0.24f, 0.18f, 0.62f, 0.98f), SteelbondUiTheme.BgButton);
            if (_modelBtnTexts[2] != null && _selectedPlayerModel == RobotModelId.ShogunPulse)
            {
                _modelBtnTexts[2].color = new Color(1f, 0.84f, 0.28f, 1f); // Championship gold on indigo!
            }

            for (int i = 0; i < 3; i++)
            {
                SteelbondUiPrimitives.SetButtonSelectedVisual(_inspectBtnBgs[i], _inspectBtnTexts[i], (int)_selectedInspectMode == i, SteelbondUiTheme.BgButtonActive, SteelbondUiTheme.BgButton);
                SteelbondUiPrimitives.SetButtonSelectedVisual(_hazardBtnBgs[i], _hazardBtnTexts[i], (int)_selectedHazardMode == i, new Color(0.55f, 0.36f, 0.08f, 0.96f), SteelbondUiTheme.BgButton);
            }

            for (int i = 0; i < 5; i++)
            {
                SteelbondUiPrimitives.SetButtonSelectedVisual(_camPresetBtnBgs[i], _camPresetBtnTexts[i], !_isDualCompareActive && _selectedCamPresetIndex == i, SteelbondUiTheme.BgButtonActive, SteelbondUiTheme.BgButton);
            }

            SteelbondUiPrimitives.SetButtonSelectedVisual(
                _dualCompareBtnBg,
                _dualCompareBtnText,
                _isDualCompareActive,
                new Color(0.76f, 0.46f, 0.08f, 0.98f),
                SteelbondUiTheme.BgButton);
            if (_dualCompareBtnText != null)
            {
                _dualCompareBtnText.text = _isDualCompareActive
                    ? "✓ SO SÁNH 2"
                    : "SO SÁNH 2 MẪU";
            }

            SteelbondUiPrimitives.SetButtonSelectedVisual(_opponentModeBtnBgs[0], _opponentModeBtnTexts[0], !_isDummyOpponent, SteelbondUiTheme.BgButtonActive, SteelbondUiTheme.BgButton);
            SteelbondUiPrimitives.SetButtonSelectedVisual(_opponentModeBtnBgs[1], _opponentModeBtnTexts[1], _isDummyOpponent, new Color(0.16f, 0.44f, 0.32f, 0.96f), SteelbondUiTheme.BgButton);
        }

        private void RefreshCameraButtons(CameraMode activeMode)
        {
            for (int i = 0; i < _camModeBtnBgs.Length; i++)
            {
                bool active = (int)activeMode == i;
                SteelbondUiPrimitives.SetButtonSelectedVisual(
                    _camModeBtnBgs[i],
                    _camModeBtnTexts[i],
                    active,
                    SteelbondUiTheme.BgButtonActive,
                    SteelbondUiTheme.BgButton);
            }
        }

        private void UpdateHazardPill(ArenaHazardMode mode)
        {
            if (_hazardPillText == null || _hazardPillBg == null) return;
            switch (mode)
            {
                case ArenaHazardMode.OilSlick:
                    _hazardPillText.text = "BẪY: DẦU TRƠN";
                    _hazardPillBg.color = new Color(0.45f, 0.30f, 0.06f, 0.94f);
                    break;
                case ArenaHazardMode.Rain:
                    _hazardPillText.text = "BẪY: MƯA ĐÊM";
                    _hazardPillBg.color = new Color(0.10f, 0.30f, 0.48f, 0.94f);
                    break;
                default:
                    _hazardPillText.text = "SÀN KHÔ CHUẨN";
                    _hazardPillBg.color = SteelbondUiTheme.BgCard;
                    break;
            }
        }

        private void RefreshVoiceWidgets()
        {
            if (_voiceManager == null) return;

            string status = _voiceManager.SpeechEngineStatusText;
            if (_hangarVoiceStatusText != null) _hangarVoiceStatusText.text = status;

            string micLabel = _voiceManager.IsListening ? "[V] Micro: BẬT" : "[V] Micro: TẮT";
            if (_hudMicToggleText != null) _hudMicToggleText.text = micLabel;

            var cmds = _voiceManager.RegisteredCommands;
            for (int i = 0; i < VoiceCommandManager.SlotCount && i < cmds.Count; i++)
            {
                var slot = cmds[i];
                int prof = _voiceManager.GetSlotProficiencyPercent(i);
                string phrase = _voiceManager.GetSlotPrimaryPhrase(i);
                string key = _voiceManager.GetSlotHotkeyLabel(i);

                if (_voiceDeckSlots[i] != null)
                {
                    _voiceDeckSlots[i].TitleText.text = $"[{key}] {slot.DisplayLabel}";
                    _voiceDeckSlots[i].PhraseText.text = $"\"{phrase}\"";
                    _voiceDeckSlots[i].ProfText.text = $"{prof}%";
                    _voiceDeckSlots[i].ProfFill.rectTransform.anchorMax = new Vector2(prof / 100f, 1f);
                }
            }

            _voiceStudioPanel?.RefreshState();
        }

        private static void UpdateLimbBar(LimbBarWidgets w, PartDurabilityState state)
        {
            if (w == null) return;

            float cur01 = Mathf.Clamp01(state.CurrentIntegrity / 100f);
            float cap01 = Mathf.Clamp01(state.MaxHealCap / 100f);
            Color col = SteelbondUiTheme.GetIntegrityColor(state.CurrentIntegrity);

            if (w.FillImage != null)
            {
                w.FillImage.rectTransform.anchorMax = new Vector2(cur01, 1f);
                w.FillImage.color = col;
            }
            if (w.DegradedCapImage != null)
            {
                w.DegradedCapImage.rectTransform.anchorMin = new Vector2(cap01, 0f);
                w.DegradedCapImage.rectTransform.anchorMax = Vector2.one;
            }
            if (w.CapNotchRect != null)
            {
                w.CapNotchRect.anchorMin = new Vector2(cap01, 0f);
                w.CapNotchRect.anchorMax = new Vector2(cap01, 1f);
            }
            if (w.ValueText != null)
            {
                w.ValueText.text = $"{state.CurrentIntegrity:0}/{state.MaxHealCap:0}";
                w.ValueText.color = state.IsCritical ? SteelbondUiTheme.AccentCrimson : SteelbondUiTheme.TextPrimary;
            }
            if (w.ArmorBadgeText != null)
            {
                w.ArmorBadgeText.gameObject.SetActive(state.IsArmorExposed);
                w.ArmorBadgeText.text = state.ArmorTier2Detached ? "[LỘ XƯƠNG]" : "[GIÁP BUNG]";
                w.ArmorBadgeText.color = state.ArmorTier2Detached ? SteelbondUiTheme.AccentCrimson : SteelbondUiTheme.AccentAmber;
            }
            if (w.SchematicBlock != null)
            {
                w.SchematicBlock.color = col;
            }
        }

        // =====================================================================
        // UI CONSTRUCTION — ALL 7 LAYERS (ZERO OnGUI, CRISP 1920x1080 uGUI)
        // =====================================================================

        private void BuildCockpitOverlay()
        {
            var rootRt = SteelbondUiPrimitives.CreateStretchRect("CockpitVisorOverlay", _canvasRoot);
            _cockpitOverlayRoot = rootRt.gameObject;

            _texCockpitFrame = SteelbondUiPrimitives.CreateCockpitFrameTexture();
            _texCrack1 = SteelbondUiPrimitives.CreateCrackedGlassTexture(1);
            _texCrack2 = SteelbondUiPrimitives.CreateCrackedGlassTexture(2);
            _texCrack3 = SteelbondUiPrimitives.CreateCrackedGlassTexture(3);

            _cockpitFrameImg = CreateFullscreenRawImage("HelmetFrame", rootRt, _texCockpitFrame, 0.92f);
            _cockpitCrackT1Img = CreateFullscreenRawImage("CracksTier1", rootRt, _texCrack1, 0f);
            _cockpitCrackT2Img = CreateFullscreenRawImage("CracksTier2", rootRt, _texCrack2, 0f);
            _cockpitCrackT3Img = CreateFullscreenRawImage("CracksTier3", rootRt, _texCrack3, 0f);

            // Subtle peripheral targeting reticle
            var reticle = SteelbondUiPrimitives.CreateRect("TargetingReticle", rootRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(220f, 120f));
            var reticleTxt = SteelbondUiPrimitives.CreateText("Chevron", reticle, "⌜               ⌝\n        +\n⌞               ⌟", 26, new Color(0.094f, 0.878f, 1f, 0.34f), TextAnchor.MiddleCenter, FontStyle.Bold, false);
            reticleTxt.lineSpacing = 0.95f;

            // Left & Right peripheral visor telemetry strips
            var leftCard = SteelbondUiPrimitives.CreatePanel("LeftTelemetry", rootRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(56f, 0f), new Vector2(220f, 118f), new Color(0.03f, 0.08f, 0.12f, 0.42f), true, false);
            _cockpitLeftTelemetry = SteelbondUiPrimitives.CreateText("Text", leftCard.rectTransform, "CẢM BIẾN ĐẦU: 100%", 14, new Color(0.55f, 0.93f, 1f, 0.86f), TextAnchor.MiddleLeft, FontStyle.Bold, true);
            _cockpitLeftTelemetry.rectTransform.offsetMin = new Vector2(12f, 8f);
            _cockpitLeftTelemetry.rectTransform.offsetMax = new Vector2(-10f, -8f);

            var rightCard = SteelbondUiPrimitives.CreatePanel("RightTelemetry", rootRt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-56f, 0f), new Vector2(268f, 118f), new Color(0.03f, 0.08f, 0.12f, 0.46f), true, false);
            _cockpitRightTelemetry = SteelbondUiPrimitives.CreateText("Text", rightCard.rectTransform, "CHẾ ĐỘ BUỒNG LÁI", 14, new Color(0.55f, 0.93f, 1f, 0.88f), TextAnchor.MiddleRight, FontStyle.Bold, true);
            _cockpitRightTelemetry.rectTransform.offsetMin = new Vector2(10f, 8f);
            _cockpitRightTelemetry.rectTransform.offsetMax = new Vector2(-12f, -8f);

            var warnPill = SteelbondUiPrimitives.CreatePanel(
                "VisorWarnPill", rootRt,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -138f), new Vector2(600f, 40f),
                new Color(0.24f, 0.03f, 0.05f, 0.86f), true, false);
            _cockpitWarningPillGo = warnPill.gameObject;
            _cockpitWarningText = SteelbondUiPrimitives.CreateText("WarnTxt", warnPill.rectTransform, "", 17, SteelbondUiTheme.AccentCrimson, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            _cockpitWarningPillGo.SetActive(false);

            _cockpitOverlayRoot.SetActive(false);
        }

        private void BuildHangarUi()
        {
            var rootRt = SteelbondUiPrimitives.CreateStretchRect("HangarShowcaseRoot", _canvasRoot);
            _hangarRoot = rootRt.gameObject;

            // Top-Left Brand Header
            var brandPanel = SteelbondUiPrimitives.CreatePanel(
                "BrandHeader", rootRt,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -22f), new Vector2(436f, 70f),
                SteelbondUiTheme.BgGlassStrong, true, true);

            var accentBar = SteelbondUiPrimitives.CreatePanel(
                "AccentStripe", brandPanel.rectTransform,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(0f, 0f), new Vector2(6f, 0f),
                SteelbondUiTheme.AccentCyan, false, false);
            accentBar.rectTransform.offsetMin = new Vector2(0f, 6f);
            accentBar.rectTransform.offsetMax = new Vector2(6f, -6f);

            var titleRt = SteelbondUiPrimitives.CreateRect("Title", brandPanel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(18f, -6f), new Vector2(-24f, 36f));
            SteelbondUiPrimitives.CreateText("TitleTxt", titleRt, "STEELBOND  <color=#18E0FF>– LIÊN KẾT THÉP</color>", 26, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold, true);

            var subRt = SteelbondUiPrimitives.CreateRect("Sub", brandPanel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(18f, 6f), new Vector2(-24f, 22f));
            SteelbondUiPrimitives.CreateText("SubTxt", subRt, "XƯỞNG CƠ KHÍ & PHÒNG SOI ROBOT 3 LỚP  //  VERTICAL SLICE", 12, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleLeft, FontStyle.Bold, false);

            // Left Control Dock (382px wide -> keeps center 78% wide open!)
            var dock = SteelbondUiPrimitives.CreatePanel(
                "LeftControlDock", rootRt,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -104f), new Vector2(382f, 892f),
                SteelbondUiTheme.BgGlass, true, true);

            float y = -16f;
            AddSectionHeader(dock.rectTransform, "1. CHỌN CHIẾN BINH (ROBOT MODEL)", ref y);
            BuildHangarRowButtons(
                dock.rectTransform, ref y, 60f,
                new[]
                {
                    "IRONCLAD\n<size=11>Rèn Thép</size>",
                    "OBSIDIAN\n<size=11>Hắc Vương</size>",
                    "SHOGUN\n<size=11>Lôi Võ Sĩ</size>"
                },
                _modelBtnBgs, _modelBtnTexts,
                idx =>
                {
                    _selectedPlayerModel = idx == 0
                        ? RobotModelId.IroncladMkIV
                        : idx == 1 ? RobotModelId.ObsidianRex : RobotModelId.ShogunPulse;
                    RefreshHangarSelections();
                    OnPlayerModelSelected?.Invoke(_selectedPlayerModel);
                });

            y -= 14f;
            AddSectionHeader(dock.rectTransform, "2. SOI CẤU TRÚC 3 LỚP (X-RAY INSPECT)", ref y);
            BuildHangarRowButtons(
                dock.rectTransform, ref y, 54f,
                new[] { "FULL ARMOR\n<size=11>Giáp Đầy Đủ</size>", "DAMAGED\n<size=11>Hư Hại</size>", "KHUNG XƯƠNG\n<size=11>Endo X-Ray</size>" },
                _inspectBtnBgs, _inspectBtnTexts,
                idx =>
                {
                    _selectedInspectMode = (ArmorInspectMode)idx;
                    RefreshHangarSelections();
                    OnInspectModeSelected?.Invoke(_selectedInspectMode);
                });

            y -= 14f;
            AddSectionHeader(dock.rectTransform, "3. GÓC SOI CAMERA CHI TIẾT", ref y);
            string[] presets = { "Full", "Head", "Core", "Arm", "Legs" };
            string[] presetLabels = { "Toàn Thân", "Đầu & Kính", "Lõi Phản Ứng", "Tay Thủy Lực", "Chân" };
            BuildHangarGridButtons(
                dock.rectTransform, ref y, 38f, 3, presetLabels,
                _camPresetBtnBgs, _camPresetBtnTexts,
                idx =>
                {
                    _selectedCamPresetIndex = idx;
                    _isDualCompareActive = false;
                    RefreshHangarSelections();
                    OnCameraInspectPresetSelected?.Invoke(presets[idx]);
                });

            // Showcase actions row: Dual Compare | Piston Flex | Zeus Victory Stalk Preview
            var showRow = SteelbondUiPrimitives.CreateRect("ShowcaseActionsRow", dock.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(-28f, 40f));
            var dualBtn = SteelbondUiPrimitives.CreateButton(
                "DualCompareBtn", showRow,
                "SO SÁNH 2 MẪU", 11,
                SteelbondUiTheme.BgButton, SteelbondUiTheme.TextPrimary,
                () =>
                {
                    _isDualCompareActive = !_isDualCompareActive;
                    RefreshHangarSelections();
                    OnDualCompareToggled?.Invoke(_isDualCompareActive);
                },
                out _dualCompareBtnBg, out _dualCompareBtnText);
            var dualRt = dualBtn.GetComponent<RectTransform>();
            dualRt.anchorMin = new Vector2(0f, 0f);
            dualRt.anchorMax = new Vector2(0.333f, 1f);
            dualRt.offsetMin = Vector2.zero;
            dualRt.offsetMax = new Vector2(-2f, 0f);
            _dualCompareBtnText.rectTransform.offsetMin = new Vector2(3f, 2f);
            _dualCompareBtnText.rectTransform.offsetMax = new Vector2(-3f, -2f);
            _dualCompareBtnText.resizeTextForBestFit = true;
            _dualCompareBtnText.resizeTextMinSize = 9;
            _dualCompareBtnText.resizeTextMaxSize = 11;

            var flexBtn = SteelbondUiPrimitives.CreateButton(
                "ShowcaseFlexBtn", showRow,
                "▶ ĐẤM PÍT-TÔNG", 11,
                SteelbondUiTheme.AccentCobalt, Color.white,
                () => OnHangarShowcaseFlexClicked?.Invoke(),
                out _, out var flexTxt);
            var flexRt = flexBtn.GetComponent<RectTransform>();
            flexRt.anchorMin = new Vector2(0.333f, 0f);
            flexRt.anchorMax = new Vector2(0.667f, 1f);
            flexRt.offsetMin = new Vector2(2f, 0f);
            flexRt.offsetMax = new Vector2(-2f, 0f);
            flexTxt.rectTransform.offsetMin = new Vector2(3f, 2f);
            flexTxt.rectTransform.offsetMax = new Vector2(-3f, -2f);
            flexTxt.resizeTextForBestFit = true;
            flexTxt.resizeTextMinSize = 9;
            flexTxt.resizeTextMaxSize = 11;

            var zeusBtn = SteelbondUiPrimitives.CreateButton(
                "ZeusStalkPreviewBtn", showRow,
                "▶ BƯỚC ĐI ZEUS", 11,
                new Color(0.56f, 0.34f, 0.08f, 0.96f), new Color(1f, 0.94f, 0.76f, 1f),
                () => OnHangarZeusStalkClicked?.Invoke(),
                out _, out var zeusTxt);
            var zeusRt = zeusBtn.GetComponent<RectTransform>();
            zeusRt.anchorMin = new Vector2(0.667f, 0f);
            zeusRt.anchorMax = new Vector2(1f, 1f);
            zeusRt.offsetMin = new Vector2(2f, 0f);
            zeusRt.offsetMax = Vector2.zero;
            zeusTxt.rectTransform.offsetMin = new Vector2(3f, 2f);
            zeusTxt.rectTransform.offsetMax = new Vector2(-3f, -2f);
            zeusTxt.resizeTextForBestFit = true;
            zeusTxt.resizeTextMinSize = 9;
            zeusTxt.resizeTextMaxSize = 11;
            y -= 44f;

            y -= 14f;
            AddSectionHeader(dock.rectTransform, "4. BẪY VÕ ĐÀI (ARENA HAZARD)", ref y);
            BuildHangarRowButtons(
                dock.rectTransform, ref y, 44f,
                new[] { "Khô (Dry)", "Dầu Trơn (Oil)", "Mưa (Rain)" },
                _hazardBtnBgs, _hazardBtnTexts,
                idx =>
                {
                    _selectedHazardMode = (ArenaHazardMode)idx;
                    RefreshHangarSelections();
                    OnHazardModeSelected?.Invoke(_selectedHazardMode);
                });

            y -= 14f;
            AddSectionHeader(dock.rectTransform, "5. CHẾ ĐỘ ĐỐI THỦ (OPPONENT)", ref y);
            BuildHangarRowButtons(
                dock.rectTransform, ref y, 44f,
                new[] { "AI Đấu Thủ", "Hình Nộm Tập (Dummy)" },
                _opponentModeBtnBgs, _opponentModeBtnTexts,
                idx =>
                {
                    _isDummyOpponent = idx == 1;
                    RefreshHangarSelections();
                    OnDummyModeToggled?.Invoke(_isDummyOpponent);
                });

            y -= 16f;
            AddSectionHeader(dock.rectTransform, "6. GIỌNG NÓI & SHADOW CAM (VOICE / CHARLIE)", ref y);
            var voiceBox = SteelbondUiPrimitives.CreatePanel(
                "HangarVoiceCard", dock.rectTransform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, y), new Vector2(-28f, 162f),
                SteelbondUiTheme.BgCard, true, false);

            var statusRt = SteelbondUiPrimitives.CreateRect("Status", voiceBox.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(-20f, 22f));
            _hangarVoiceStatusText = SteelbondUiPrimitives.CreateText("StatusTxt", statusRt, "Đang kiểm tra Micro...", 12, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleLeft, FontStyle.Normal, false);

            var micTrack = SteelbondUiPrimitives.CreatePanel("MicTrack", voiceBox.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -36f), new Vector2(-20f, 12f), SteelbondUiTheme.BgTrack, false, false);
            _hangarMicFill = CreateFillBar("MicFill", micTrack.rectTransform, SteelbondUiTheme.AccentCyan);

            var openBtn = SteelbondUiPrimitives.CreateButton(
                "ToggleVoiceTrainerBtn", voiceBox.rectTransform,
                "PHÒNG HUẤN LUYỆN GIỌNG NÓI (24 LỆNH)  ▸", 13,
                SteelbondUiTheme.BgButton, SteelbondUiTheme.AccentCyan,
                () => SetVoiceTrainerOpen(!_voiceTrainerOpen),
                out _, out _voiceTrainerToggleText);
            var openRt = openBtn.GetComponent<RectTransform>();
            openRt.anchorMin = new Vector2(0f, 1f);
            openRt.anchorMax = new Vector2(1f, 1f);
            openRt.pivot = new Vector2(0.5f, 1f);
            openRt.anchoredPosition = new Vector2(0f, -58f);
            openRt.sizeDelta = new Vector2(-20f, 40f);

            var shadowBtn = SteelbondUiPrimitives.CreateButton(
                "HangarShadowCamBtn", voiceBox.rectTransform,
                "[F9]  SHADOW CAM (CHARLIE MODE)", 13,
                SteelbondUiTheme.BgButton, SteelbondUiTheme.AccentAmber,
                () => OnShadowCamToggleClicked?.Invoke(),
                out _hangarShadowBtnBg, out _hangarShadowBtnText);
            var shRt = shadowBtn.GetComponent<RectTransform>();
            shRt.anchorMin = new Vector2(0f, 0f);
            shRt.anchorMax = new Vector2(1f, 0f);
            shRt.pivot = new Vector2(0.5f, 0f);
            shRt.anchoredPosition = new Vector2(0f, 10f);
            shRt.sizeDelta = new Vector2(-20f, 40f);
            y -= 176f;

            // Section 7: 60 FPS Telemetry, Quality Preset & [F12] BGM Mute Strip (fits cleanly inside LeftControlDock!)
            AddSectionHeader(dock.rectTransform, "7. HIỆU NĂNG, ĐỒ HỌA & NHẠC NỀN", ref y);
            var perfRow = SteelbondUiPrimitives.CreateRect("HangarPerfRow", dock.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(-28f, 42f));
            var fpsBtn = SteelbondUiPrimitives.CreateButton(
                "HangarFpsToggleBtn", perfRow, "[F11] FPS", 11,
                SteelbondUiTheme.BgButton, SteelbondUiTheme.AccentCyan,
                () => OnTogglePerfOverlayClicked?.Invoke(),
                out _hangarPerfToggleBg, out _hangarPerfToggleText);
            var fRt = fpsBtn.GetComponent<RectTransform>();
            fRt.anchorMin = new Vector2(0f, 0f); fRt.anchorMax = new Vector2(0.31f, 1f);
            fRt.offsetMin = Vector2.zero; fRt.offsetMax = new Vector2(-2f, 0f);
            _hangarPerfToggleText.rectTransform.offsetMin = new Vector2(3f, 2f);
            _hangarPerfToggleText.rectTransform.offsetMax = new Vector2(-3f, -2f);
            _hangarPerfToggleText.resizeTextForBestFit = true;
            _hangarPerfToggleText.resizeTextMinSize = 9;
            _hangarPerfToggleText.resizeTextMaxSize = 11;

            var qualBtn = SteelbondUiPrimitives.CreateButton(
                "HangarQualityCycleBtn", perfRow, "ĐỒ HỌA: HIGH 60", 11,
                SteelbondUiTheme.BgButton, SteelbondUiTheme.AccentAmber,
                () => OnCycleGraphicsPresetClicked?.Invoke(),
                out _, out _hangarQualityBtnText);
            var qRt = qualBtn.GetComponent<RectTransform>();
            qRt.anchorMin = new Vector2(0.31f, 0f); qRt.anchorMax = new Vector2(0.66f, 1f);
            qRt.offsetMin = new Vector2(2f, 0f); qRt.offsetMax = new Vector2(-2f, 0f);
            _hangarQualityBtnText.rectTransform.offsetMin = new Vector2(3f, 2f);
            _hangarQualityBtnText.rectTransform.offsetMax = new Vector2(-3f, -2f);
            _hangarQualityBtnText.resizeTextForBestFit = true;
            _hangarQualityBtnText.resizeTextMinSize = 9;
            _hangarQualityBtnText.resizeTextMaxSize = 11;

            var musicBtn = SteelbondUiPrimitives.CreateButton(
                "HangarMusicMuteBtn", perfRow, "[F12] NHẠC: BẬT", 11,
                new Color(0.10f, 0.44f, 0.34f, 0.94f), Color.white,
                () => OnToggleMusicMuteClicked?.Invoke(),
                out _hangarMusicBtnBg, out _hangarMusicBtnText);
            var mBtnRt = musicBtn.GetComponent<RectTransform>();
            mBtnRt.anchorMin = new Vector2(0.66f, 0f); mBtnRt.anchorMax = new Vector2(1f, 1f);
            mBtnRt.offsetMin = new Vector2(2f, 0f); mBtnRt.offsetMax = Vector2.zero;
            _hangarMusicBtnText.rectTransform.offsetMin = new Vector2(3f, 2f);
            _hangarMusicBtnText.rectTransform.offsetMax = new Vector2(-3f, -2f);
            _hangarMusicBtnText.resizeTextForBestFit = true;
            _hangarMusicBtnText.resizeTextMinSize = 9;
            _hangarMusicBtnText.resizeTextMaxSize = 11;

            // Bottom-Right Start Fight Strip
            var startStrip = SteelbondUiPrimitives.CreateRect("StartFightStrip", rootRt, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-32f, 26f), new Vector2(440f, 96f));
            var hintRt = SteelbondUiPrimitives.CreateRect("OrbitHint", startStrip, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 24f));
            SteelbondUiPrimitives.CreateText("HintTxt", hintRt, "Kéo chuột để xoay Robot 360°  •  Cuộn chuột để Zoom cận cảnh", 14, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleRight, FontStyle.Normal, true);

            var startBtn = SteelbondUiPrimitives.CreateButton(
                "StartFightButton", startStrip,
                "▶   VÀO SÀN ĐẤU  (START FIGHT)", 22,
                new Color(0.88f, 0.52f, 0.08f, 0.98f), Color.white,
                () => OnStartFightClicked?.Invoke(),
                out _, out _);
            var sRt = startBtn.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(1f, 0f);
            sRt.anchorMax = new Vector2(1f, 0f);
            sRt.pivot = new Vector2(1f, 0f);
            sRt.anchoredPosition = Vector2.zero;
            sRt.sizeDelta = new Vector2(390f, 64f);

            BuildVoiceTrainerDrawer();
        }

        private void BuildVoiceTrainerDrawer()
        {
            _voiceStudioPanel = new SteelbondVoiceStudioPanel(_canvasRoot);
            _voiceStudioPanel.OnCloseRequested += () => SetVoiceTrainerOpen(false);
            if (_voiceManager != null)
            {
                _voiceStudioPanel.BindVoiceManager(_voiceManager);
            }
        }

        private void BuildFightHud()
        {
            var rootRt = SteelbondUiPrimitives.CreateStretchRect("FightHudRoot", _canvasRoot);
            _fightHudRoot = rootRt.gameObject;

            _playerHud = BuildFighterVitalsPanel("PlayerVitalsPanel", rootRt, isLeft: true);
            _opponentHud = BuildFighterVitalsPanel("OpponentVitalsPanel", rootRt, isLeft: false);

            // Top-Center Match Telemetry & Camera Strip
            var topCenter = SteelbondUiPrimitives.CreatePanel(
                "TopCenterStrip", rootRt,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -20f), new Vector2(560f, 106f),
                SteelbondUiTheme.BgGlass, true, true);

            var rndRt = SteelbondUiPrimitives.CreateRect("Round", topCenter.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -10f), new Vector2(150f, 44f));
            _roundHeaderText = SteelbondUiPrimitives.CreateText("RoundTxt", rndRt, "HIỆP 1 / 3", 18, SteelbondUiTheme.AccentCyan, TextAnchor.MiddleLeft, FontStyle.Bold, true);

            var clkRt = SteelbondUiPrimitives.CreateRect("Clock", topCenter.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(160f, 50f));
            _clockText = SteelbondUiPrimitives.CreateText("ClockTxt", clkRt, "02:00", 34, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold, true);

            _hazardPillBg = SteelbondUiPrimitives.CreatePanel("HazardPill", topCenter.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -14f), new Vector2(174f, 34f), SteelbondUiTheme.BgCard, true, false);
            _hazardPillText = SteelbondUiPrimitives.CreateText("HazardTxt", _hazardPillBg.rectTransform, "SÀN KHÔ CHUẨN", 13, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold, true);

            // 5 Camera Mode Buttons
            string[] camLabels = { "[1] Buồng Lái", "[2] Góc 3", "[3] Trên Đầu", "[4] TV", "[5] Soi Robot" };
            var camRow = SteelbondUiPrimitives.CreateRect("CameraBar", topCenter.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(-20f, 34f));
            float camW = 104f;
            float camGap = 5f;
            float totalW = camLabels.Length * camW + (camLabels.Length - 1) * camGap;
            float startX = -totalW * 0.5f + camW * 0.5f;
            for (int i = 0; i < 5; i++)
            {
                int camIdx = i;
                var btn = SteelbondUiPrimitives.CreateButton(
                    $"CamBtn_{i}", camRow, camLabels[i], 13,
                    SteelbondUiTheme.BgButton, SteelbondUiTheme.TextSecondary,
                    () => OnCameraModeSelected?.Invoke((CameraMode)camIdx),
                    out _camModeBtnBgs[i], out _camModeBtnTexts[i]);
                var bRt = btn.GetComponent<RectTransform>();
                bRt.anchorMin = new Vector2(0.5f, 0.5f);
                bRt.anchorMax = new Vector2(0.5f, 0.5f);
                bRt.pivot = new Vector2(0.5f, 0.5f);
                bRt.anchoredPosition = new Vector2(startX + i * (camW + camGap), 0f);
                bRt.sizeDelta = new Vector2(camW, 32f);
            }

            BuildVoiceDeckHud(rootRt);
            BuildControlsAndQuickTestHud(rootRt);

            // Wave 13 Chin-Exposed Danger Micro-Badge (anchored cleanly 8px below PlayerVitalsPanel at y=-294)
            _chinExposedBadgeBg = SteelbondUiPrimitives.CreatePanel(
                "ChinExposedBadge", rootRt,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -294f), new Vector2(332f, 32f),
                new Color(0.62f, 0.14f, 0.06f, 0.96f), true, false);
            _chinExposedBadgeGo = _chinExposedBadgeBg.gameObject;
            _chinExposedBadgeText = SteelbondUiPrimitives.CreateText(
                "Txt", _chinExposedBadgeBg.rectTransform,
                "⚠ HỞ MẶT!  GIỮ [SHIFT] CHE MẶT", 12,
                new Color(1f, 0.94f, 0.72f, 1f), TextAnchor.MiddleCenter, FontStyle.Bold, true);
            _chinExposedBadgeText.rectTransform.offsetMin = new Vector2(8f, 2f);
            _chinExposedBadgeText.rectTransform.offsetMax = new Vector2(-8f, -2f);
            _chinExposedBadgeText.resizeTextForBestFit = true;
            _chinExposedBadgeText.resizeTextMinSize = 10;
            _chinExposedBadgeText.resizeTextMaxSize = 12;
            _chinExposedBadgeGo.SetActive(false);

            // Wave 18 Counter +35% Micro-Pill (flush right edge of PlayerVitalsPanel, 8px clear of ChinExposedBadge!)
            _counterBuffBadgeBg = SteelbondUiPrimitives.CreatePanel(
                "CounterBuffBadge", rootRt,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(364f, -294f), new Vector2(134f, 32f),
                new Color(0.06f, 0.42f, 0.56f, 0.96f), true, false);
            _counterBuffBadgeGo = _counterBuffBadgeBg.gameObject;
            var cbTxt = SteelbondUiPrimitives.CreateText(
                "Txt", _counterBuffBadgeBg.rectTransform,
                "» COUNTER +35%", 11,
                Color.white, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            cbTxt.rectTransform.offsetMin = new Vector2(4f, 2f);
            cbTxt.rectTransform.offsetMax = new Vector2(-4f, -2f);
            cbTxt.resizeTextForBestFit = true;
            cbTxt.resizeTextMinSize = 9;
            cbTxt.resizeTextMaxSize = 11;
            _counterBuffBadgeGo.SetActive(false);

            // Wave 13 Smothered Close-Range Punch Micro-Callout (bottom-center clear of VoiceDeck & BottomRightControls)
            var smotherBg = SteelbondUiPrimitives.CreatePanel(
                "SmotheredPunchAlert", rootRt,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 162f), new Vector2(490f, 32f),
                new Color(0.18f, 0.14f, 0.04f, 0.92f), true, false);
            _smotheredAlertGroup = smotherBg.gameObject.AddComponent<CanvasGroup>();
            _smotheredAlertGroup.alpha = 0f;
            _smotheredAlertGroup.blocksRaycasts = false;
            _smotheredAlertText = SteelbondUiPrimitives.CreateText(
                "Txt", smotherBg.rectTransform,
                "⚠ KẸT TẦM ĐẤM GẦN  (SMOTHERED — DÙNG MÓC / THƯỢNG ĐÀI)", 12,
                SteelbondUiTheme.AccentAmber, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            _smotheredAlertText.rectTransform.offsetMin = new Vector2(10f, 2f);
            _smotheredAlertText.rectTransform.offsetMax = new Vector2(-10f, -2f);
            _smotheredAlertText.resizeTextForBestFit = true;
            _smotheredAlertText.resizeTextMinSize = 9;
            _smotheredAlertText.resizeTextMaxSize = 12;
        }

        private FighterHudWidgets BuildFighterVitalsPanel(string name, Transform parent, bool isLeft)
        {
            var w = new FighterHudWidgets();
            var anchor = isLeft ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
            float xPos = isLeft ? 24f : -24f;

            var panel = SteelbondUiPrimitives.CreatePanel(
                name, parent, anchor, anchor, anchor,
                new Vector2(xPos, -20f), new Vector2(474f, 266f),
                SteelbondUiTheme.BgGlass, true, false);

            Color accent = isLeft ? SteelbondUiTheme.AccentCyan : SteelbondUiTheme.AccentCrimson;
            var accentStrip = SteelbondUiPrimitives.CreatePanel(
                "Accent", panel.rectTransform,
                isLeft ? new Vector2(0f, 0f) : new Vector2(1f, 0f),
                isLeft ? new Vector2(0f, 1f) : new Vector2(1f, 1f),
                new Vector2(isLeft ? 0f : 1f, 0.5f),
                Vector2.zero, new Vector2(5f, 0f),
                accent, false, false);
            accentStrip.rectTransform.offsetMin = new Vector2(isLeft ? 0f : -5f, 8f);
            accentStrip.rectTransform.offsetMax = new Vector2(isLeft ? 5f : 0f, -8f);

            // Header row: Name + Bond Badge + 3 KD Pips
            var nameRt = SteelbondUiPrimitives.CreateRect("Name", panel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -10f), new Vector2(215f, 28f));
            w.NameText = SteelbondUiPrimitives.CreateText("NameTxt", nameRt, isLeft ? "IRONCLAD MK-IV" : "OBSIDIAN REX", 19, accent, TextAnchor.MiddleLeft, FontStyle.Bold, true);

            var bondPill = SteelbondUiPrimitives.CreatePanel("BondBadge", panel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(236f, -11f), new Vector2(118f, 24f), SteelbondUiTheme.BgCard, true, false);
            w.BondText = SteelbondUiPrimitives.CreateText("BondTxt", bondPill.rectTransform, "LIÊN KẾT Lv.1", 12, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleCenter, FontStyle.Bold, false);

            var surgePill = SteelbondUiPrimitives.CreatePanel("UnderdogBadge", panel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -182f), new Vector2(72f, 20f), new Color(0.75f, 0.36f, 0.06f, 0.94f), true, false);
            SteelbondUiPrimitives.CreateText("SurgeTxt", surgePill.rectTransform, "Ý CHÍ THÉP", 9, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            w.UnderdogBadgeGo = surgePill.gameObject;
            w.UnderdogBadgeGo.SetActive(false);

            var kdLblRt = SteelbondUiPrimitives.CreateRect("KdLbl", panel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-78f, -12f), new Vector2(36f, 22f));
            SteelbondUiPrimitives.CreateText("Txt", kdLblRt, "KD", 12, SteelbondUiTheme.TextMuted, TextAnchor.MiddleRight, FontStyle.Bold, false);
            for (int k = 0; k < 3; k++)
            {
                var pipRt = SteelbondUiPrimitives.CreateRect($"KdPip_{k}", panel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f - (2 - k) * 20f, -15f), new Vector2(15f, 15f));
                var pipImg = pipRt.gameObject.AddComponent<UnityEngine.UI.Image>();
                pipImg.sprite = SteelbondUiPrimitives.GetCircleSprite();
                pipImg.color = new Color(0.28f, 0.36f, 0.46f, 0.7f);
                pipImg.raycastTarget = false;
                w.KnockdownPips[k] = pipImg;
            }

            // 5-Limb Schematic Mini-Figure on Left of Card
            var schemBox = SteelbondUiPrimitives.CreatePanel("LimbSchematic", panel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -46f), new Vector2(72f, 134f), SteelbondUiTheme.BgTrack, true, false);
            var sHead = CreateSchematicPart(schemBox.rectTransform, "S_Head", new Vector2(0f, 44f), new Vector2(22f, 22f));
            var sCore = CreateSchematicPart(schemBox.rectTransform, "S_Core", new Vector2(0f, 10f), new Vector2(28f, 38f));
            var sLArm = CreateSchematicPart(schemBox.rectTransform, "S_LArm", new Vector2(-22f, 10f), new Vector2(12f, 42f));
            var sRArm = CreateSchematicPart(schemBox.rectTransform, "S_RArm", new Vector2(22f, 10f), new Vector2(12f, 42f));
            var sLegs = CreateSchematicPart(schemBox.rectTransform, "S_Legs", new Vector2(0f, -36f), new Vector2(28f, 44f));
            UnityEngine.UI.Image[] schematicBlocks = { sHead, sCore, sLArm, sRArm, sLegs };

            // 5 Independent Limb Integrity Bars (with UFC-5 MaxHealCap Notch!)
            BodyPartId[] parts = { BodyPartId.Head, BodyPartId.TorsoCore, BodyPartId.LeftArm, BodyPartId.RightArm, BodyPartId.Legs };
            string[] shortLabels = { "ĐẦU", "LÕI", "TAY T", "TAY P", "CHÂN" };

            float barY = -48f;
            for (int i = 0; i < 5; i++)
            {
                var rowRt = SteelbondUiPrimitives.CreateRect($"LimbRow_{parts[i]}", panel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(96f, barY), new Vector2(-112f, 24f));

                var lblRt = SteelbondUiPrimitives.CreateRect("Lbl", rowRt, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(54f, 0f));
                SteelbondUiPrimitives.CreateText("Txt", lblRt, shortLabels[i], 13, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleLeft, FontStyle.Bold, false);

                var track = SteelbondUiPrimitives.CreatePanel("Track", rowRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(56f, 0f), new Vector2(174f, 15f), SteelbondUiTheme.BgTrack, false, false);
                var degraded = CreateFillBar("DegradedCap", track.rectTransform, SteelbondUiTheme.CapDegradedFill);
                degraded.rectTransform.anchorMin = new Vector2(1f, 0f);
                degraded.rectTransform.anchorMax = Vector2.one;

                var fill = CreateFillBar("Fill", track.rectTransform, SteelbondUiTheme.StatusHealthy);

                // Crisp White UFC-5 MaxHealCap Notch
                var notchRt = SteelbondUiPrimitives.CreateRect("MaxCapNotch", track.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(3f, 4f));
                var notchImg = notchRt.gameObject.AddComponent<UnityEngine.UI.Image>();
                notchImg.sprite = SteelbondUiPrimitives.GetWhiteSprite();
                notchImg.color = Color.white;
                notchImg.raycastTarget = false;

                var valRt = SteelbondUiPrimitives.CreateRect("Val", rowRt, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(236f, 0f), new Vector2(64f, 0f));
                var valTxt = SteelbondUiPrimitives.CreateText("ValTxt", valRt, "100/100", 12, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold, false);

                var badgeRt = SteelbondUiPrimitives.CreateRect("Badge", rowRt, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(74f, 0f));
                var badgeTxt = SteelbondUiPrimitives.CreateText("BadgeTxt", badgeRt, "[GIÁP BUNG]", 10, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleRight, FontStyle.Bold, false);
                badgeTxt.gameObject.SetActive(false);

                w.Limbs[i] = new LimbBarWidgets
                {
                    Part = parts[i],
                    FillImage = fill,
                    DegradedCapImage = degraded,
                    CapNotchRect = notchRt,
                    ValueText = valTxt,
                    ArmorBadgeText = badgeTxt,
                    SchematicBlock = schematicBlocks[i]
                };

                barY -= 26f;
            }

            // Footer: Core Heat + Stamina + Guard Stability + Overdrive
            var heatTrack = SteelbondUiPrimitives.CreatePanel("HeatTrack", panel.rectTransform, new Vector2(0f, 0f), new Vector2(0.50f, 0f), new Vector2(0f, 0f), new Vector2(16f, 54f), new Vector2(-20f, 17f), SteelbondUiTheme.BgTrack, false, false);
            w.HeatFill = CreateFillBar("HeatFill", heatTrack.rectTransform, SteelbondUiTheme.AccentCyan);
            w.HeatFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            w.HeatValueText = SteelbondUiPrimitives.CreateText("HeatTxt", heatTrack.rectTransform, "NHIỆT 0%", 11, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold, true);

            var stamTrack = SteelbondUiPrimitives.CreatePanel("StamTrack", panel.rectTransform, new Vector2(0.51f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(4f, 54f), new Vector2(-20f, 17f), SteelbondUiTheme.BgTrack, false, false);
            w.StaminaFill = CreateFillBar("StamFill", stamTrack.rectTransform, new Color(0.18f, 0.78f, 0.88f, 1f));
            SteelbondUiPrimitives.CreateText("StamTxt", stamTrack.rectTransform, "THỂ LỰC (STAMINA)", 11, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold, true);

            var guardTrack = SteelbondUiPrimitives.CreatePanel("GuardStabilityTrack", panel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 32f), new Vector2(-32f, 16f), SteelbondUiTheme.BgTrack, false, false);
            w.GuardStabFill = CreateFillBar("GuardFill", guardTrack.rectTransform, new Color(0.24f, 0.84f, 0.68f, 1f));
            w.GuardStabText = SteelbondUiPrimitives.CreateText("GuardTxt", guardTrack.rectTransform, "GIÁP THỦ 100%", 10, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold, true);

            var odTrack = SteelbondUiPrimitives.CreatePanel("OverdriveTrack", panel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(-32f, 16f), SteelbondUiTheme.BgTrack, false, false);
            w.OverdriveFill = CreateFillBar("OdFill", odTrack.rectTransform, SteelbondUiTheme.AccentCobalt);
            w.OverdriveFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            w.OverdriveText = SteelbondUiPrimitives.CreateText("OdTxt", odTrack.rectTransform, "OVERDRIVE 0%", 10, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleCenter, FontStyle.Bold, true);

            return w;
        }

        private void BuildVoiceDeckHud(Transform parent)
        {
            var deckPanel = SteelbondUiPrimitives.CreatePanel(
                "VoiceTacticalDeck", parent,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 20f), new Vector2(634f, 134f),
                SteelbondUiTheme.BgGlass, true, true);

            // Floating Voice Command Toast Banner stacked cleanly above NoisyBoyQueueTicker
            var toastPanel = SteelbondUiPrimitives.CreatePanel(
                "VoiceToastBanner", deckPanel.rectTransform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f),
                new Vector2(0f, 76f), new Vector2(0f, 34f),
                new Color(0.06f, 0.24f, 0.34f, 0.94f), true, false);
            _voiceToastGroup = toastPanel.gameObject.AddComponent<CanvasGroup>();
            _voiceToastGroup.alpha = 0f;
            _voiceToastGroup.blocksRaycasts = false;
            _voiceToastText = SteelbondUiPrimitives.CreateText("ToastTxt", toastPanel.rectTransform, "", 14, SteelbondUiTheme.AccentCyan, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            _voiceToastText.rectTransform.offsetMin = new Vector2(12f, 2f);
            _voiceToastText.rectTransform.offsetMax = new Vector2(-12f, -2f);
            _voiceToastText.resizeTextForBestFit = true;
            _voiceToastText.resizeTextMinSize = 10;
            _voiceToastText.resizeTextMaxSize = 14;
            _voiceToastText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _voiceToastText.verticalOverflow = VerticalWrapMode.Truncate;

            // Deck Header + Mic Bar + Mic Toggle
            var hdrRt = SteelbondUiPrimitives.CreateRect("DeckHeader", deckPanel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(-20f, 26f));
            SteelbondUiPrimitives.CreateText("Lbl", hdrRt, "LỆNH THOẠI CHIẾN THUẬT (VOICE DECK)", 13, SteelbondUiTheme.AccentCyan, TextAnchor.MiddleLeft, FontStyle.Bold, false);

            var micTrack = SteelbondUiPrimitives.CreatePanel("HudMicTrack", hdrRt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-132f, 0f), new Vector2(150f, 14f), SteelbondUiTheme.BgTrack, false, false);
            _hudMicFill = CreateFillBar("HudMicFill", micTrack.rectTransform, SteelbondUiTheme.StatusHealthy);
            _hudMicFill.rectTransform.anchorMax = new Vector2(0f, 1f);

            var micBtn = SteelbondUiPrimitives.CreateButton("MicToggleBtn", hdrRt, "[V] Micro: BẬT", 12, SteelbondUiTheme.BgButton, SteelbondUiTheme.TextPrimary, () =>
            {
                if (_voiceManager != null) _voiceManager.ToggleVoiceListening(!_voiceManager.IsListening);
            }, out _, out _hudMicToggleText);
            var mRt = micBtn.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(1f, 0.5f);
            mRt.anchorMax = new Vector2(1f, 0.5f);
            mRt.pivot = new Vector2(1f, 0.5f);
            mRt.anchoredPosition = Vector2.zero;
            mRt.sizeDelta = new Vector2(124f, 24f);

            // 5 Slot Cards
            float cardW = 117f;
            float gap = 7f;
            for (int i = 0; i < VoiceCommandManager.SlotCount; i++)
            {
                int idx = i;
                var cardBtn = SteelbondUiPrimitives.CreateButton(
                    $"VoiceDeckSlot_{i}", deckPanel.rectTransform, "", 12,
                    SteelbondUiTheme.BgCard, SteelbondUiTheme.TextPrimary,
                    () => _voiceManager?.TriggerSlotManually(idx, false),
                    out var cardBg, out var emptyLbl);
                Destroy(emptyLbl.gameObject);

                var rt = cardBtn.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(0f, 0f);
                rt.pivot = new Vector2(0f, 0f);
                rt.anchoredPosition = new Vector2(10f + i * (cardW + gap), 10f);
                rt.sizeDelta = new Vector2(cardW, 88f);

                var sw = new VoiceDeckSlotWidgets { BgImage = cardBg };
                var titleRt = SteelbondUiPrimitives.CreateRect("Title", rt, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(-10f, 22f));
                sw.TitleText = SteelbondUiPrimitives.CreateText("Txt", titleRt, $"[{i + 6}] CMD", 13, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold, false);

                var phraseRt = SteelbondUiPrimitives.CreateRect("Phrase", rt, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 2f), new Vector2(-10f, 22f));
                sw.PhraseText = SteelbondUiPrimitives.CreateText("Txt", phraseRt, "\"phrase\"", 12, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleLeft, FontStyle.Italic, false);

                var pTrack = SteelbondUiPrimitives.CreatePanel("ProfTrack", rt, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(-12f, 14f), SteelbondUiTheme.BgTrack, false, false);
                sw.ProfFill = CreateFillBar("ProfFill", pTrack.rectTransform, SteelbondUiTheme.AccentCyan);
                sw.ProfText = SteelbondUiPrimitives.CreateText("ProfTxt", pTrack.rectTransform, "25%", 10, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold, true);

                // Cooldown vertical sweep overlay
                sw.CooldownOverlay = CreateFillBar("CooldownOverlay", rt, new Color(0.02f, 0.03f, 0.05f, 0.72f));
                sw.CooldownOverlay.rectTransform.anchorMax = new Vector2(1f, 0f);

                _voiceDeckSlots[i] = sw;
            }
        }

        private void BuildControlsAndQuickTestHud(Transform parent)
        {
            var container = SteelbondUiPrimitives.CreateRect("BottomRightControls", parent, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-24f, 20f), new Vector2(566f, 134f));

            var legend = SteelbondUiPrimitives.CreatePanel("ControlsLegend", container, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 88f), SteelbondUiTheme.BgGlass, true, false);
            _controlsLegendPanel = legend.gameObject;
            var lTxt = SteelbondUiPrimitives.CreateText(
                "LegendText", legend.rectTransform,
                "<color=#18E0FF>ĐIỀU KHIỂN [H Ẩn/Hiện]:</color>  <b>WASD</b> Di chuyển  •  <b>J/K/U/I/O/L</b> Đấm  •  <b>M/N/B/C</b> Đá\n" +
                "<b>Space</b> Overdrive  •  <b>Shift/Ctrl</b> Thủ  •  <b>Z/X</b> Né  •  <b>6–0/Mic</b> Lệnh Nhanh  •  <b>F9</b> Shadow Cam",
                12, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleLeft, FontStyle.Normal, false);
            lTxt.rectTransform.offsetMin = new Vector2(12f, 6f);
            lTxt.rectTransform.offsetMax = new Vector2(-12f, -6f);
            lTxt.lineSpacing = 1.25f;

            // Quick-Test Strip (5 compact buttons)
            var testBar = SteelbondUiPrimitives.CreateRect("QuickTestBar", container, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 38f));
            string[] quickLabels = { "[F6] Sửa 60s", "[F7] AI Đấu", "[F8] Knockdown", "[F9] Shadow", "[Tab] Hangar" };
            Action[] quickActions =
            {
                () => OnQuickTestPitStopClicked?.Invoke(),
                () => OnDummyModeToggled?.Invoke(!_isDummyOpponent),
                () => OnQuickTestKnockdownClicked?.Invoke(),
                () => OnShadowCamToggleClicked?.Invoke(),
                () => OnReturnToHangarClicked?.Invoke()
            };

            float bw = 108f;
            float gap = 6f;
            for (int i = 0; i < 5; i++)
            {
                var btn = SteelbondUiPrimitives.CreateButton($"QuickBtn_{i}", testBar, quickLabels[i], 11, SteelbondUiTheme.BgButton, SteelbondUiTheme.TextPrimary, quickActions[i], out var qBg, out var txt);
                if (i == 1) _dummyQuickBtnText = txt;
                if (i == 3) { _fightShadowBtnBg = qBg; _fightShadowBtnText = txt; }
                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(i * (bw + gap), 0f);
                rt.sizeDelta = new Vector2(bw, 0f);
            }
        }

        private void BuildNoisyBoyComboTicker()
        {
            var panel = SteelbondUiPrimitives.CreatePanel(
                "NoisyBoyQueueTicker", _canvasRoot,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 160f), new Vector2(634f, 64f),
                SteelbondUiTheme.BgGlassStrong, true, false);
            _noisyBoyTickerRoot = panel.gameObject;
            _noisyBoyTickerRect = panel.rectTransform;

            var accentBar = SteelbondUiPrimitives.CreatePanel(
                "TickerAccent", _noisyBoyTickerRect,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(4f, 0f),
                SteelbondUiTheme.AccentCyan, false, false);
            accentBar.rectTransform.offsetMin = new Vector2(0f, 5f);
            accentBar.rectTransform.offsetMax = new Vector2(4f, -5f);

            var hdrRt = SteelbondUiPrimitives.CreateRect("Header", _noisyBoyTickerRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(-20f, 18f));
            _noisyBoyTickerHeaderText = SteelbondUiPrimitives.CreateText("Title", hdrRt, "NOISY-BOY COMBO QUEUE (0/0)", 11, SteelbondUiTheme.AccentCyan, TextAnchor.MiddleLeft, FontStyle.Bold, false);
            _noisyBoyTickerEngineBadge = SteelbondUiPrimitives.CreateText("EngineBadge", hdrRt, "32-Dim Rapid", 10, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleRight, FontStyle.Bold, false);

            var chipRow = SteelbondUiPrimitives.CreateRect("ChipRow", _noisyBoyTickerRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(-20f, 32f));
            var hlg = chipRow.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            for (int i = 0; i < MaxTickerChips; i++)
            {
                var chipImg = SteelbondUiPrimitives.CreatePanel(
                    $"TickerChip_{i}", chipRow,
                    Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f),
                    Vector2.zero, Vector2.zero,
                    new Color(0.06f, 0.24f, 0.36f, 0.96f), true, false);
                var txt = SteelbondUiPrimitives.CreateText(
                    "Txt", chipImg.rectTransform, "◦ ĐÒN", 11,
                    SteelbondUiTheme.AccentCyan, TextAnchor.MiddleCenter, FontStyle.Bold, false);
                txt.resizeTextForBestFit = true;
                txt.resizeTextMinSize = 8;
                txt.resizeTextMaxSize = 12;
                txt.rectTransform.offsetMin = new Vector2(4f, 2f);
                txt.rectTransform.offsetMax = new Vector2(-4f, -2f);

                _tickerChipRoots[i] = chipImg.gameObject;
                _tickerChipBgs[i] = chipImg;
                _tickerChipTexts[i] = txt;
                _tickerChipRoots[i].SetActive(false);
            }

            _noisyBoyTickerRoot.SetActive(false);
        }

        private void BuildShadowPipMonitor()
        {
            var card = SteelbondUiPrimitives.CreatePanel(
                "ShadowPipMonitor", _canvasRoot,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-24f, -22f), new Vector2(252f, 294f),
                SteelbondUiTheme.BgGlassStrong, true, true);
            _shadowPipRoot = card.gameObject;
            _shadowPipRect = card.rectTransform;

            var hdrRt = SteelbondUiPrimitives.CreateRect("Hdr", _shadowPipRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -5f), new Vector2(-16f, 22f));
            SteelbondUiPrimitives.CreateText("Title", hdrRt, "● SHADOW CAM [F9]", 11, SteelbondUiTheme.StatusHealthy, TextAnchor.MiddleLeft, FontStyle.Bold, false);
            _shadowPipModeBadge = SteelbondUiPrimitives.CreateText("Mode", hdrRt, "[MOUSE CV]", 10, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleRight, FontStyle.Bold, false);

            // 236 x 165 Live Annotated CV PiP Preview RawImage (crosshair + hand boxes + strike arrow)
            var prevRt = SteelbondUiPrimitives.CreateRect("PipPreview", _shadowPipRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -29f), new Vector2(236f, 165f));
            _shadowPipPreviewImg = prevRt.gameObject.AddComponent<UnityEngine.UI.RawImage>();
            _shadowPipPreviewImg.color = Color.white;
            _shadowPipPreviewImg.raycastTarget = false;

            // Live 3-zone motion bars overlaid along bottom of PiP preview
            var zRow = SteelbondUiPrimitives.CreateRect("ZoneBars", prevRt, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(-8f, 14f));
            _shadowLeftBarFill = CreatePipZoneBar(zRow, "L", 0f, 0.32f, SteelbondUiTheme.AccentCyan, "TRÁI");
            _shadowCenterBarFill = CreatePipZoneBar(zRow, "C", 0.34f, 0.66f, SteelbondUiTheme.StatusHealthy, "THỦ");
            _shadowRightBarFill = CreatePipZoneBar(zRow, "R", 0.68f, 1f, SteelbondUiTheme.AccentAmber, "PHẢI");

            // Live Gesture Status Text directly below PiP preview
            var statusRt = SteelbondUiPrimitives.CreateRect("Status", _shadowPipRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -198f), new Vector2(-16f, 22f));
            _shadowPipStatusText = SteelbondUiPrimitives.CreateText("Txt", statusRt, "Sẵn sàng phản chiếu", 11, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            _shadowPipStatusText.resizeTextForBestFit = true;
            _shadowPipStatusText.resizeTextMinSize = 9;
            _shadowPipStatusText.resizeTextMaxSize = 11;

            // Wave 11 Compact Calibration Row: [< Cam >] [Căn Giữa] [Học Nền]
            var calRow = SteelbondUiPrimitives.CreateRect("CalibrationRow", _shadowPipRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -224f), new Vector2(-16f, 28f));
            var camBtn = SteelbondUiPrimitives.CreateButton("ShadowCycleCamBtn", calRow, "< Cam >", 10, SteelbondUiTheme.BgButton, SteelbondUiTheme.TextPrimary, () => _shadowController?.CycleWebcam(), out _, out _);
            var camRt = camBtn.GetComponent<RectTransform>();
            camRt.anchorMin = new Vector2(0f, 0f); camRt.anchorMax = new Vector2(0.32f, 1f); camRt.offsetMin = Vector2.zero; camRt.offsetMax = new Vector2(-2f, 0f);

            var zeroBtn = SteelbondUiPrimitives.CreateButton("ShadowZeroPoseBtn", calRow, "Căn Giữa", 10, SteelbondUiTheme.BgButton, SteelbondUiTheme.AccentCyan, () => _shadowController?.CalibrateZeroPose(), out _, out _);
            var zBtnRt = zeroBtn.GetComponent<RectTransform>();
            zBtnRt.anchorMin = new Vector2(0.33f, 0f); zBtnRt.anchorMax = new Vector2(0.67f, 1f); zBtnRt.offsetMin = new Vector2(1f, 0f); zBtnRt.offsetMax = new Vector2(-1f, 0f);

            var bgBtn = SteelbondUiPrimitives.CreateButton("ShadowResetBgBtn", calRow, "Học Nền", 10, SteelbondUiTheme.BgButton, SteelbondUiTheme.AccentAmber, () => _shadowController?.ResetBackgroundModel(), out _, out _);
            var bBtnRt = bgBtn.GetComponent<RectTransform>();
            bBtnRt.anchorMin = new Vector2(0.68f, 0f); bBtnRt.anchorMax = new Vector2(1f, 1f); bBtnRt.offsetMin = new Vector2(2f, 0f); bBtnRt.offsetMax = Vector2.zero;

            // Wave 11 Compact Sensitivity Slider Row (0.5x .. 2.0x)
            var sensRow = SteelbondUiPrimitives.CreateRect("SensitivityRow", _shadowPipRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(-16f, 24f));
            var sensLblRt = SteelbondUiPrimitives.CreateRect("Lbl", sensRow, new Vector2(0f, 0f), new Vector2(0.42f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            _shadowSensitivityValText = SteelbondUiPrimitives.CreateText("Txt", sensLblRt, "Độ nhạy: 1.0x", 10, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleLeft, FontStyle.Bold, false);

            var sensSliderGo = new GameObject("ShadowSensitivitySlider", typeof(RectTransform), typeof(UnityEngine.UI.Slider));
            var ssRt = sensSliderGo.GetComponent<RectTransform>();
            ssRt.SetParent(sensRow, false);
            ssRt.anchorMin = new Vector2(0.43f, 0f);
            ssRt.anchorMax = new Vector2(1f, 1f);
            ssRt.offsetMin = Vector2.zero;
            ssRt.offsetMax = Vector2.zero;

            SteelbondUiPrimitives.CreatePanel("Track", ssRt, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-18f, 6f), SteelbondUiTheme.BgTrack, false, true);
            // Fixed 14px vertical handle area with 9px horizontal margin so Unity Slider keeps exact 14x14 circular knob!
            var sHandleArea = SteelbondUiPrimitives.CreateRect("HandleArea", ssRt, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-18f, 14f));
            var sHandleRt = SteelbondUiPrimitives.CreateRect("Handle", sHandleArea, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(14f, 0f));
            var sHandleImg = sHandleRt.gameObject.AddComponent<UnityEngine.UI.Image>();
            sHandleImg.sprite = SteelbondUiPrimitives.GetCircleSprite();
            sHandleImg.color = SteelbondUiTheme.AccentCyan;
            sHandleImg.raycastTarget = true;

            _shadowSensitivitySlider = sensSliderGo.GetComponent<UnityEngine.UI.Slider>();
            _shadowSensitivitySlider.targetGraphic = sHandleImg;
            _shadowSensitivitySlider.handleRect = sHandleRt;
            _shadowSensitivitySlider.minValue = 0.5f;
            _shadowSensitivitySlider.maxValue = 2.0f;
            _shadowSensitivitySlider.value = 1.0f;
            _shadowSensitivitySlider.onValueChanged.AddListener(val =>
            {
                _shadowController?.SetSensitivity(val);
                if (_shadowSensitivityValText != null) _shadowSensitivityValText.text = $"Độ nhạy: {val:0.0}x";
            });

            _shadowPipRoot.SetActive(false);
        }

        private static UnityEngine.UI.Image CreatePipZoneBar(Transform parent, string name, float xMin, float xMax, Color col, string lbl)
        {
            var track = SteelbondUiPrimitives.CreatePanel($"Zone_{name}", parent, new Vector2(xMin, 0f), new Vector2(xMax, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.05f, 0.78f), false, false);
            var fill = CreateFillBar("Fill", track.rectTransform, col);
            fill.rectTransform.anchorMax = new Vector2(0f, 1f);
            SteelbondUiPrimitives.CreateText("Lbl", track.rectTransform, lbl, 9, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            return fill;
        }

        private void BuildCombatCalloutBanner()
        {
            _combatCalloutBg = SteelbondUiPrimitives.CreatePanel(
                "Wave5CombatCalloutBanner", _canvasRoot,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -138f), new Vector2(720f, 48f),
                new Color(0.05f, 0.25f, 0.36f, 0.94f), true, false);
            _combatCalloutGroup = _combatCalloutBg.gameObject.AddComponent<CanvasGroup>();
            _combatCalloutGroup.alpha = 0f;
            _combatCalloutGroup.blocksRaycasts = false;

            _combatCalloutText = SteelbondUiPrimitives.CreateText("CalloutTxt", _combatCalloutBg.rectTransform, "", 20, SteelbondUiTheme.AccentCyan, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            _combatCalloutText.resizeTextForBestFit = true;
            _combatCalloutText.resizeTextMinSize = 14;
            _combatCalloutText.resizeTextMaxSize = 21;
        }

        private void BuildPerfTelemetryPanel()
        {
            // Bottom-Center (x=784..1136, y=22..136): strictly 0px overlap in Hangar, Fight, ShadowPiP, VoiceStudio, & Knockdown!
            var card = SteelbondUiPrimitives.CreatePanel(
                "PerfTelemetryPanel", _canvasRoot,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 22f), new Vector2(352f, 114f),
                SteelbondUiTheme.BgGlassStrong, true, true);
            _perfPanelRoot = card.gameObject;

            var hdrRt = SteelbondUiPrimitives.CreateRect("Hdr", card.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(-20f, 24f));
            SteelbondUiPrimitives.CreateText("Title", hdrRt, "● HIỆU NĂNG 60 FPS [F11]", 11, SteelbondUiTheme.AccentCyan, TextAnchor.MiddleLeft, FontStyle.Bold, false);
            _perfFpsText = SteelbondUiPrimitives.CreateText("FpsVal", hdrRt, "60.0 FPS", 15, SteelbondUiTheme.StatusHealthy, TextAnchor.MiddleRight, FontStyle.Bold, true);

            var statsRt = SteelbondUiPrimitives.CreateRect("Stats", card.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(-20f, 22f));
            _perfFrameStatsText = SteelbondUiPrimitives.CreateText("Txt", statsRt, "Avg 16.0ms  |  P95 16.6ms  |  Scale 100%", 11, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            _perfFrameStatsText.resizeTextForBestFit = true;
            _perfFrameStatsText.resizeTextMinSize = 9;
            _perfFrameStatsText.resizeTextMaxSize = 11;

            var tierBtn = SteelbondUiPrimitives.CreateButton(
                "PerfCycleQualityBtn", card.rectTransform,
                $"CHẤT LƯỢNG: {_currentQualityTierLabel}  (BẤM ĐỔI)", 11,
                new Color(0.12f, 0.28f, 0.44f, 0.96f), new Color(1f, 0.94f, 0.72f, 1f),
                () => OnCycleGraphicsPresetClicked?.Invoke(),
                out _, out _perfTierBtnText);
            var tbRt = tierBtn.GetComponent<RectTransform>();
            tbRt.anchorMin = new Vector2(0f, 0f);
            tbRt.anchorMax = new Vector2(1f, 0f);
            tbRt.pivot = new Vector2(0.5f, 0f);
            tbRt.anchoredPosition = new Vector2(0f, 10f);
            tbRt.sizeDelta = new Vector2(-20f, 34f);
            _perfTierBtnText.resizeTextForBestFit = true;
            _perfTierBtnText.resizeTextMinSize = 9;
            _perfTierBtnText.resizeTextMaxSize = 11;

            _perfPanelRoot.SetActive(false);
        }

        private void BuildRoundIntroBanner()
        {
            var banner = SteelbondUiPrimitives.CreatePanel(
                "RoundIntroBanner", _canvasRoot,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 40f), new Vector2(640f, 140f),
                new Color(0.03f, 0.05f, 0.09f, 0.88f), true, false);
            _roundIntroRoot = banner.gameObject;

            var tRt = SteelbondUiPrimitives.CreateRect("Title", banner.rectTransform, new Vector2(0f, 0.45f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _roundIntroTitle = SteelbondUiPrimitives.CreateText("Txt", tRt, "HIỆP 1 / 3", 46, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleCenter, FontStyle.Bold, true);

            var sRt = SteelbondUiPrimitives.CreateRect("Sub", banner.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.45f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _roundIntroSubtitle = SteelbondUiPrimitives.CreateText("Txt", sRt, "CHUẨN BỊ CHIẾN ĐẤU!", 22, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold, true);

            _roundIntroRoot.SetActive(false);
        }

        private void BuildKnockdownOverlay()
        {
            var panel = SteelbondUiPrimitives.CreatePanel(
                "KnockdownRecoveryOverlay", _canvasRoot,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 168f), new Vector2(680f, 206f),
                SteelbondUiTheme.BgGlassStrong, true, true);
            _knockdownRoot = panel.gameObject;

            // Left Big Referee Count Box
            var countBox = SteelbondUiPrimitives.CreatePanel("CountBox", panel.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(138f, -24f), SteelbondUiTheme.BgCard, true, false);
            var cntLbl = SteelbondUiPrimitives.CreateRect("Lbl", countBox.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(0f, 22f));
            SteelbondUiPrimitives.CreateText("Txt", cntLbl, "TRỌNG TÀI ĐẾM", 12, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            var cntNum = SteelbondUiPrimitives.CreateRect("Num", countBox.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.85f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _kdCountText = SteelbondUiPrimitives.CreateText("Txt", cntNum, "1", 72, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleCenter, FontStyle.Bold, true);

            // Right Interactive Rhythm Reboot Side
            var rightArea = SteelbondUiPrimitives.CreateRect("RebootArea", panel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            rightArea.offsetMin = new Vector2(166f, 14f);
            rightArea.offsetMax = new Vector2(-16f, -14f);

            var titleRt = SteelbondUiPrimitives.CreateRect("Title", rightArea, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 28f));
            _kdTitleText = SteelbondUiPrimitives.CreateText("Txt", titleRt, "KNOCKDOWN! — KHỞI ĐỘNG LẠI KHUNG XƯƠNG", 17, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleLeft, FontStyle.Bold, true);

            var stanceRt = SteelbondUiPrimitives.CreateRect("Stance", rightArea, new Vector2(0f, 1f), new Vector2(0.66f, 1f), new Vector2(0f, 1f), new Vector2(0f, -30f), new Vector2(0f, 22f));
            _kdStanceText = SteelbondUiPrimitives.CreateText("Txt", stanceRt, "TƯ THẾ: ĐẨY CHÂN (LEG THRUST)", 13, SteelbondUiTheme.AccentCyan, TextAnchor.MiddleLeft, FontStyle.Bold, false);

            // 3 Progress Pips
            for (int i = 0; i < 3; i++)
            {
                var pRt = SteelbondUiPrimitives.CreateRect($"KdProgPip_{i}", rightArea, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-(2 - i) * 26f, -31f), new Vector2(18f, 18f));
                var img = pRt.gameObject.AddComponent<UnityEngine.UI.Image>();
                img.sprite = SteelbondUiPrimitives.GetCircleSprite();
                img.color = SteelbondUiTheme.BorderSteel;
                img.raycastTarget = false;
                _kdProgressPips[i] = img;
            }

            // Rhythm Track + Sweet Spot + Cursor
            var track = SteelbondUiPrimitives.CreatePanel("RhythmTrack", rightArea, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -64f), new Vector2(0f, 38f), SteelbondUiTheme.BgTrack, false, false);
            var sweet = CreateFillBar("SweetSpot", track.rectTransform, new Color(0.96f, 0.72f, 0.14f, 0.85f));
            _kdSweetSpotRect = sweet.rectTransform;
            _kdSweetSpotRect.anchorMin = new Vector2(0.38f, 0f);
            _kdSweetSpotRect.anchorMax = new Vector2(0.62f, 1f);

            _kdCursorRect = SteelbondUiPrimitives.CreateRect("Cursor", track.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(8f, 10f));
            var curImg = _kdCursorRect.gameObject.AddComponent<UnityEngine.UI.Image>();
            curImg.sprite = SteelbondUiPrimitives.GetWhiteSprite();
            curImg.color = SteelbondUiTheme.AccentCyan;
            curImg.raycastTarget = false;

            _kdTapButton = SteelbondUiPrimitives.CreateButton(
                "KnockdownTapBtn", rightArea,
                "[SPACE]  KÍCH XUNG KHỞI ĐỘNG  (0/3)", 17,
                new Color(0.84f, 0.48f, 0.08f, 0.98f), Color.white,
                () => OnKnockdownTapClicked?.Invoke(),
                out _, out _kdTapBtnText);
            var btnRt = _kdTapButton.GetComponent<RectTransform>();
            btnRt.anchorMin = new Vector2(0f, 0f);
            btnRt.anchorMax = new Vector2(1f, 0f);
            btnRt.pivot = new Vector2(0.5f, 0f);
            btnRt.anchoredPosition = Vector2.zero;
            btnRt.sizeDelta = new Vector2(0f, 52f);

            _knockdownRoot.SetActive(false);
        }

        private void BuildSlowMoReplayOverlay()
        {
            var rootRt = SteelbondUiPrimitives.CreateStretchRect("SlowMoReplayOverlay", _canvasRoot);
            _replayRoot = rootRt.gameObject;

            var topBar = SteelbondUiPrimitives.CreatePanel("TopLetterbox", rootRt, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 74f), new Color(0.01f, 0.015f, 0.025f, 0.94f), false, false);
            var bannerRt = SteelbondUiPrimitives.CreateRect("Banner", topBar.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-48f, 0f));
            _replayBannerText = SteelbondUiPrimitives.CreateText("Txt", bannerRt, "●  REPLAY CHẬM 0.28x  —  KNOCKDOWN IMPACT", 22, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleLeft, FontStyle.Bold, true);
            _replayBannerText.resizeTextForBestFit = true;
            _replayBannerText.resizeTextMinSize = 14;
            _replayBannerText.resizeTextMaxSize = 22;

            var botBar = SteelbondUiPrimitives.CreatePanel("BottomLetterbox", rootRt, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 74f), new Color(0.01f, 0.015f, 0.025f, 0.94f), false, true);
            var skipBtn = SteelbondUiPrimitives.CreateButton("SkipReplayBtn", botBar.rectTransform, "[R]  BỎ QUA REPLAY  >>", 15, SteelbondUiTheme.BgButton, SteelbondUiTheme.TextPrimary, () => OnSkipReplayClicked?.Invoke(), out _, out _replaySkipBtnText);
            var sRt = skipBtn.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(1f, 0.5f);
            sRt.anchorMax = new Vector2(1f, 0.5f);
            sRt.pivot = new Vector2(1f, 0.5f);
            sRt.anchoredPosition = new Vector2(-28f, 0f);
            sRt.sizeDelta = new Vector2(296f, 44f);
            if (_replaySkipBtnText != null)
            {
                _replaySkipBtnText.resizeTextForBestFit = true;
                _replaySkipBtnText.resizeTextMinSize = 12;
                _replaySkipBtnText.resizeTextMaxSize = 15;
            }

            _replayRoot.SetActive(false);

            // Non-blocking Post-KO Fall-Hold Broadcast Banner (top-center, keeps entire 3D ring clear!)
            var postKoPanel = SteelbondUiPrimitives.CreatePanel(
                "PostKoFallBanner", _canvasRoot,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -24f), new Vector2(760f, 54f),
                new Color(0.32f, 0.05f, 0.07f, 0.92f), true, false);
            _postKoBannerGo = postKoPanel.gameObject;
            _postKoBannerText = SteelbondUiPrimitives.CreateText(
                "Txt", postKoPanel.rectTransform,
                "●  KNOCKOUT!  —  TRẬN ĐẤU KẾT THÚC", 22,
                new Color(1f, 0.88f, 0.34f, 1f), TextAnchor.MiddleCenter, FontStyle.Bold, true);
            _postKoBannerText.rectTransform.offsetMin = new Vector2(18f, 4f);
            _postKoBannerText.rectTransform.offsetMax = new Vector2(-18f, -4f);
            _postKoBannerText.resizeTextForBestFit = true;
            _postKoBannerText.resizeTextMinSize = 14;
            _postKoBannerText.resizeTextMaxSize = 22;
            _postKoBannerGo.SetActive(false);
        }

        private void BuildPitStopWorkbench()
        {
            var backdrop = SteelbondUiPrimitives.CreatePanel("PitStopRepairRoot", _canvasRoot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.05f, 0.62f), false, true);
            _pitStopRoot = backdrop.gameObject;

            var board = SteelbondUiPrimitives.CreatePanel("PitStopWorkbench", backdrop.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1460f, 780f), SteelbondUiTheme.BgGlassStrong, true, true);

            // Top Header (Title + 3 Step Breadcrumb + 60s Countdown)
            var topBar = SteelbondUiPrimitives.CreatePanel("Header", board.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(-28f, 68f), SteelbondUiTheme.BgCard, true, false);
            var tRt = SteelbondUiPrimitives.CreateRect("Title", topBar.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(430f, 0f));
            SteelbondUiPrimitives.CreateText("Txt", tRt, "KỸ THUẬT 60 GIÂY GIỮA HIỆP\n<size=12><color=#A5B8CE>PIT-STOP REPAIR WORKBENCH (EA UFC 5 CAP)</color></size>", 20, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold, true);

            string[] stepNames = { "1. CHẨN ĐOÁN", "2. SỬA CHỮA", "3. HIỆU CHỈNH" };
            for (int i = 0; i < 3; i++)
            {
                var pill = SteelbondUiPrimitives.CreatePanel($"StepPill_{i}", topBar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-150f + i * 190f, 0f), new Vector2(174f, 40f), SteelbondUiTheme.BgButton, true, false);
                _pitStepBadgeBgs[i] = pill;
                _pitStepBadgeTexts[i] = SteelbondUiPrimitives.CreateText("Txt", pill.rectTransform, stepNames[i], 14, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleCenter, FontStyle.Bold, false);
            }

            var timerRt = SteelbondUiPrimitives.CreateRect("Timer", topBar.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-20f, 0f), new Vector2(170f, 0f));
            _pitTimerText = SteelbondUiPrimitives.CreateText("Txt", timerRt, "60.0s", 38, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleRight, FontStyle.Bold, true);

            // Left Column: 5 Clickable Diagnostic Limb Cards
            var leftCol = SteelbondUiPrimitives.CreateRect("LeftLimbList", board.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -94f), new Vector2(448f, -168f));
            BodyPartId[] parts = { BodyPartId.Head, BodyPartId.TorsoCore, BodyPartId.LeftArm, BodyPartId.RightArm, BodyPartId.Legs };
            for (int i = 0; i < 5; i++)
            {
                BodyPartId pid = parts[i];
                var btn = SteelbondUiPrimitives.CreateButton($"PitPartCard_{pid}", leftCol, "", 14, SteelbondUiTheme.BgCard, SteelbondUiTheme.TextPrimary, () => OnPitStopPartSelected?.Invoke(pid), out var bg, out var dummyTxt);
                Destroy(dummyTxt.gameObject);
                var cRt = btn.GetComponent<RectTransform>();
                cRt.anchorMin = new Vector2(0f, 1f);
                cRt.anchorMax = new Vector2(1f, 1f);
                cRt.pivot = new Vector2(0.5f, 1f);
                cRt.anchoredPosition = new Vector2(0f, -i * 116f);
                cRt.sizeDelta = new Vector2(0f, 106f);

                var card = new PitStopPartCardWidgets { Part = pid, CardBg = bg };

                var nRt = SteelbondUiPrimitives.CreateRect("Name", cRt, new Vector2(0f, 1f), new Vector2(0.56f, 1f), new Vector2(0f, 1f), new Vector2(14f, -10f), new Vector2(-14f, 26f));
                card.PartNameText = SteelbondUiPrimitives.CreateText("Txt", nRt, GetBodyPartVietnamese(pid).ToUpperInvariant(), 16, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold, false);

                var fRt = SteelbondUiPrimitives.CreateRect("Fault", cRt, new Vector2(0.54f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -10f), new Vector2(-14f, 26f));
                card.FaultText = SteelbondUiPrimitives.CreateText("Txt", fRt, "Ổn định", 13, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleRight, FontStyle.Bold, false);

                var trk = SteelbondUiPrimitives.CreatePanel("Track", cRt, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -4f), new Vector2(-28f, 18f), SteelbondUiTheme.BgTrack, false, false);
                card.CapLostImage = CreateFillBar("CapLost", trk.rectTransform, SteelbondUiTheme.CapDegradedFill);
                card.FillImage = CreateFillBar("Fill", trk.rectTransform, SteelbondUiTheme.StatusHealthy);
                card.CapNotchRect = SteelbondUiPrimitives.CreateRect("Notch", trk.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(3f, 6f));
                var nImg = card.CapNotchRect.gameObject.AddComponent<UnityEngine.UI.Image>();
                nImg.sprite = SteelbondUiPrimitives.GetWhiteSprite();
                nImg.color = Color.white;
                nImg.raycastTarget = false;

                var vRt = SteelbondUiPrimitives.CreateRect("Val", cRt, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(-28f, 24f));
                card.IntegrityText = SteelbondUiPrimitives.CreateText("Txt", vRt, "100% / Trần 100%", 13, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleLeft, FontStyle.Normal, false);

                _pitPartCards[i] = card;
            }

            // Right Interactive Workbench Area
            var rightArea = SteelbondUiPrimitives.CreatePanel("RightWorkbenchArea", board.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, SteelbondUiTheme.BgCard, true, false);
            rightArea.rectTransform.offsetMin = new Vector2(484f, 76f);
            rightArea.rectTransform.offsetMax = new Vector2(-18f, -94f);

            // STEP 1 PANEL: Diagnose
            _pitStep1Panel = SteelbondUiPrimitives.CreateStretchRect("Step1_Diagnose", rightArea.rectTransform, 28f, 28f, 28f, 28f).gameObject;
            var dTitleRt = SteelbondUiPrimitives.CreateRect("Title", _pitStep1Panel.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 44f));
            _pitDiagTitleText = SteelbondUiPrimitives.CreateText("Txt", dTitleRt, "CHẨN ĐOÁN BỘ PHẬN", 24, SteelbondUiTheme.AccentCyan, TextAnchor.MiddleLeft, FontStyle.Bold, true);

            var dDetRt = SteelbondUiPrimitives.CreateRect("Details", _pitStep1Panel.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -64f), new Vector2(0f, 240f));
            _pitDiagDetailsText = SteelbondUiPrimitives.CreateText("Txt", dDetRt, "Chọn một bộ phận ở danh sách bên trái để kiểm tra lỗi kỹ thuật và trần phục hồi.", 18, SteelbondUiTheme.TextPrimary, TextAnchor.UpperLeft, FontStyle.Normal, false);
            _pitDiagDetailsText.lineSpacing = 1.45f;

            var startRepBtn = SteelbondUiPrimitives.CreateButton("StartMinigameBtn", _pitStep1Panel.transform, "▶  BẮT ĐẦU SỬA BỘ PHẬN NÀY", 20, new Color(0.86f, 0.50f, 0.08f, 0.98f), Color.white, () => OnPitStopStartMinigameClicked?.Invoke(), out _, out _);
            var srRt = startRepBtn.GetComponent<RectTransform>();
            srRt.anchorMin = new Vector2(0f, 0f);
            srRt.anchorMax = new Vector2(0.62f, 0f);
            srRt.pivot = new Vector2(0f, 0f);
            srRt.anchoredPosition = new Vector2(0f, 16f);
            srRt.sizeDelta = new Vector2(-14f, 68f);

            var quickCoolBtn = SteelbondUiPrimitives.CreateButton("QuickCoolBtn", _pitStep1Panel.transform, "❄  XẢ NHIỆT LÕI NHANH", 18, SteelbondUiTheme.AccentCobalt, Color.white, () => OnPitStopQuickCoolClicked?.Invoke(), out _, out _);
            var qcRt = quickCoolBtn.GetComponent<RectTransform>();
            qcRt.anchorMin = new Vector2(0.64f, 0f);
            qcRt.anchorMax = new Vector2(1f, 0f);
            qcRt.pivot = new Vector2(1f, 0f);
            qcRt.anchoredPosition = new Vector2(0f, 16f);
            qcRt.sizeDelta = new Vector2(-14f, 68f);

            // STEP 2 PANEL: Error-Type Repair Minigame
            _pitStep2Panel = SteelbondUiPrimitives.CreateStretchRect("Step2_Minigame", rightArea.rectTransform, 28f, 28f, 28f, 28f).gameObject;
            var mHdrRt = SteelbondUiPrimitives.CreateRect("Hdr", _pitStep2Panel.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 44f));
            _pitMiniHeaderText = SteelbondUiPrimitives.CreateText("Txt", mHdrRt, "BƯỚC 2: SỬA CHỮA KỸ THUẬT", 24, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleLeft, FontStyle.Bold, true);

            var mPrmRt = SteelbondUiPrimitives.CreateRect("Prompt", _pitStep2Panel.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -54f), new Vector2(0f, 64f));
            _pitMiniPromptText = SteelbondUiPrimitives.CreateText("Txt", mPrmRt, "Giữ kim đo trong vùng xanh để hoàn thành sửa chữa!", 17, SteelbondUiTheme.TextPrimary, TextAnchor.UpperLeft, FontStyle.Normal, false);

            // Precision Gauge Track
            var mTrack = SteelbondUiPrimitives.CreatePanel("MiniGaugeTrack", _pitStep2Panel.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -140f), new Vector2(0f, 54f), SteelbondUiTheme.BgTrack, false, false);
            var mSweet = CreateFillBar("Sweet", mTrack.rectTransform, new Color(0.18f, 0.88f, 0.52f, 0.72f));
            _pitMiniSweetRect = mSweet.rectTransform;
            _pitMiniSweetRect.anchorMin = new Vector2(0.35f, 0f);
            _pitMiniSweetRect.anchorMax = new Vector2(0.65f, 1f);

            _pitMiniNeedleRect = SteelbondUiPrimitives.CreateRect("Needle", mTrack.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 14f));
            var nImg2 = _pitMiniNeedleRect.gameObject.AddComponent<UnityEngine.UI.Image>();
            nImg2.sprite = SteelbondUiPrimitives.GetWhiteSprite();
            nImg2.color = Color.white;
            nImg2.raycastTarget = false;

            // Progress Bar
            var pTrk = SteelbondUiPrimitives.CreatePanel("MiniProgTrack", _pitStep2Panel.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -220f), new Vector2(0f, 36f), SteelbondUiTheme.BgTrack, false, false);
            _pitMiniProgressFill = CreateFillBar("Fill", pTrk.rectTransform, SteelbondUiTheme.AccentCyan);
            _pitMiniProgressFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            _pitMiniProgressText = SteelbondUiPrimitives.CreateText("Txt", pTrk.rectTransform, "TIẾN ĐỘ SỬA CHỮA: 0%", 16, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold, true);

            // Hold / Pulse Interactive Action Button
            var holdBtn = SteelbondUiPrimitives.CreateButton("MiniHoldActionBtn", _pitStep2Panel.transform, "[GIỮ SPACE / GIỮ CHUỘT]  THAO TÁC SỬA CHỮA", 20, SteelbondUiTheme.BgButtonActive, Color.white, null, out _, out _pitMiniHoldActionText);
            _pitMiniHoldActionGo = holdBtn.gameObject;
            var hRt = holdBtn.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 0f);
            hRt.anchorMax = new Vector2(1f, 0f);
            hRt.pivot = new Vector2(0.5f, 0f);
            hRt.anchoredPosition = new Vector2(0f, 24f);
            hRt.sizeDelta = new Vector2(0f, 76f);
            var holdComp = holdBtn.gameObject.AddComponent<UiHoldButton>();
            holdComp.OnHoldChanged += held => OnPitStopMinigameHoldChanged?.Invoke(held);
            holdComp.OnPressedOnce += () => OnPitStopMinigamePulseClicked?.Invoke();

            // Joint Hot-Swap 4-Direction Bolt Sequence Row
            var swapRow = SteelbondUiPrimitives.CreateRect("HotSwapRow", _pitStep2Panel.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(0f, 78f));
            _pitMiniHotSwapRowGo = swapRow.gameObject;
            string[] dirs = { "W (LÊN)", "A (TRÁI)", "S (XUỐNG)", "D (PHẢI)" };
            for (int d = 0; d < 4; d++)
            {
                int dirIdx = d;
                var dBtn = SteelbondUiPrimitives.CreateButton($"SwapDir_{d}", swapRow, dirs[d], 18, SteelbondUiTheme.BgButton, Color.white, () => OnPitStopHotSwapDirClicked?.Invoke(dirIdx), out _pitHotSwapBtnBgs[d], out _pitHotSwapBtnTexts[d]);
                var dRt = dBtn.GetComponent<RectTransform>();
                dRt.anchorMin = new Vector2(d * 0.25f, 0f);
                dRt.anchorMax = new Vector2((d + 1) * 0.25f, 1f);
                dRt.offsetMin = new Vector2(6f, 0f);
                dRt.offsetMax = new Vector2(-6f, 0f);
            }
            _pitMiniHotSwapRowGo.SetActive(false);

            // STEP 3 PANEL: Calibration
            _pitStep3Panel = SteelbondUiPrimitives.CreateStretchRect("Step3_Calibration", rightArea.rectTransform, 28f, 28f, 28f, 28f).gameObject;
            var cHdrRt = SteelbondUiPrimitives.CreateRect("Hdr", _pitStep3Panel.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 44f));
            SteelbondUiPrimitives.CreateText("Txt", cHdrRt, "BƯỚC 3: HIỆU CHỈNH SERVO (CALIBRATION)", 24, SteelbondUiTheme.StatusHealthy, TextAnchor.MiddleLeft, FontStyle.Bold, true);

            var cSubRt = SteelbondUiPrimitives.CreateRect("Sub", _pitStep3Panel.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(0f, 70f));
            _pitCalibStatusText = SteelbondUiPrimitives.CreateText("Txt", cSubRt, "Nhấn [SPACE] khi kim đi qua vùng VÀNG để khóa hiệu chỉnh!", 18, SteelbondUiTheme.TextPrimary, TextAnchor.UpperLeft, FontStyle.Normal, false);

            var cTrack = SteelbondUiPrimitives.CreatePanel("CalibTrack", _pitStep3Panel.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -162f), new Vector2(0f, 64f), SteelbondUiTheme.BgTrack, false, false);
            var cSweet = CreateFillBar("Sweet", cTrack.rectTransform, new Color(0.96f, 0.72f, 0.14f, 0.85f));
            _pitCalibSweetRect = cSweet.rectTransform;
            _pitCalibSweetRect.anchorMin = new Vector2(0.40f, 0f);
            _pitCalibSweetRect.anchorMax = new Vector2(0.60f, 1f);

            _pitCalibNeedleRect = SteelbondUiPrimitives.CreateRect("Needle", cTrack.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 16f));
            var cNeedleImg = _pitCalibNeedleRect.gameObject.AddComponent<UnityEngine.UI.Image>();
            cNeedleImg.sprite = SteelbondUiPrimitives.GetWhiteSprite();
            cNeedleImg.color = SteelbondUiTheme.AccentCyan;
            cNeedleImg.raycastTarget = false;

            var calBtn = SteelbondUiPrimitives.CreateButton("CalibConfirmBtn", _pitStep3Panel.transform, "▶  [SPACE]  XÁC NHẬN HIỆU CHỈNH SERVO", 21, new Color(0.14f, 0.62f, 0.38f, 0.98f), Color.white, () => OnPitStopCalibrationClicked?.Invoke(), out _, out _);
            var calRt = calBtn.GetComponent<RectTransform>();
            calRt.anchorMin = new Vector2(0f, 0f);
            calRt.anchorMax = new Vector2(1f, 0f);
            calRt.pivot = new Vector2(0.5f, 0f);
            calRt.anchoredPosition = new Vector2(0f, 24f);
            calRt.sizeDelta = new Vector2(0f, 78f);

            // Footer Bar
            var footRt = SteelbondUiPrimitives.CreateRect("Footer", board.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(-36f, 52f));
            _pitFooterCountText = SteelbondUiPrimitives.CreateText("CountTxt", footRt, "Đã sửa xong: 0 bộ phận", 16, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleLeft, FontStyle.Bold, false);

            var nextBtn = SteelbondUiPrimitives.CreateButton("FinishPitStopBtn", footRt, "▶   VÀO HIỆP TIẾP THEO  (NEXT ROUND)", 18, new Color(0.88f, 0.52f, 0.08f, 0.98f), Color.white, () => OnPitStopFinishEarlyClicked?.Invoke(), out _, out _);
            var nRt2 = nextBtn.GetComponent<RectTransform>();
            nRt2.anchorMin = new Vector2(1f, 0.5f);
            nRt2.anchorMax = new Vector2(1f, 0.5f);
            nRt2.pivot = new Vector2(1f, 0.5f);
            nRt2.anchoredPosition = Vector2.zero;
            nRt2.sizeDelta = new Vector2(390f, 48f);

            _pitStopRoot.SetActive(false);
        }

        private void BuildMatchResultOverlay()
        {
            var backdrop = SteelbondUiPrimitives.CreatePanel("MatchResultRoot", _canvasRoot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.05f, 0.72f), false, true);
            _resultRoot = backdrop.gameObject;

            var card = SteelbondUiPrimitives.CreatePanel("ResultCard", backdrop.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(840f, 566f), SteelbondUiTheme.BgGlassStrong, true, true);

            var headRt = SteelbondUiPrimitives.CreateRect("Headline", card.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(-56f, 64f));
            _resultHeadlineText = SteelbondUiPrimitives.CreateText("Txt", headRt, "CHIẾN THẮNG!", 26, SteelbondUiTheme.AccentCyan, TextAnchor.MiddleCenter, FontStyle.Bold, true);
            _resultHeadlineText.resizeTextForBestFit = true;
            _resultHeadlineText.resizeTextMinSize = 18;
            _resultHeadlineText.resizeTextMaxSize = 28;
            _resultHeadlineText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _resultHeadlineText.verticalOverflow = VerticalWrapMode.Truncate;

            var stopPill = SteelbondUiPrimitives.CreatePanel("StoppagePill", card.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -104f), new Vector2(640f, 44f), SteelbondUiTheme.BgCard, true, false);
            _resultStoppageText = SteelbondUiPrimitives.CreateText("Txt", stopPill.rectTransform, "CORE OVERHEAT KO", 17, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleCenter, FontStyle.Bold, true);

            var sumRt = SteelbondUiPrimitives.CreateRect("Summary", card.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -162f), new Vector2(-64f, 44f));
            _resultSummaryText = SteelbondUiPrimitives.CreateText("Txt", sumRt, "", 16, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Normal, false);

            var statsBox = SteelbondUiPrimitives.CreatePanel("StatsBox", card.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -218f), new Vector2(-64f, 168f), SteelbondUiTheme.BgCard, true, false);
            _resultStatsText = SteelbondUiPrimitives.CreateText("Txt", statsBox.rectTransform, "", 17, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleCenter, FontStyle.Normal, false);
            _resultStatsText.lineSpacing = 1.45f;

            var watchReplayBtn = SteelbondUiPrimitives.CreateButton(
                "WatchDecisiveReplayBtn", card.rectTransform,
                "▶  XEM LẠI ĐÒN QUYẾT ĐỊNH  (0.24x SLOW-MO)", 17,
                new Color(0.14f, 0.34f, 0.58f, 0.98f), new Color(0.92f, 0.98f, 1f, 1f),
                () => OnWatchDecisiveReplayClicked?.Invoke(), out _, out var wrTxt);
            _watchDecisiveReplayBtnGo = watchReplayBtn.gameObject;
            var wrRt = watchReplayBtn.GetComponent<RectTransform>();
            wrRt.anchorMin = new Vector2(0f, 0f);
            wrRt.anchorMax = new Vector2(1f, 0f);
            wrRt.pivot = new Vector2(0.5f, 0f);
            wrRt.anchoredPosition = new Vector2(0f, 102f);
            wrRt.sizeDelta = new Vector2(-64f, 48f);
            if (wrTxt != null)
            {
                wrTxt.resizeTextForBestFit = true;
                wrTxt.resizeTextMinSize = 13;
                wrTxt.resizeTextMaxSize = 17;
            }
            _watchDecisiveReplayBtnGo.SetActive(false);

            var rematchBtn = SteelbondUiPrimitives.CreateButton("RematchBtn", card.rectTransform, "↻  ĐẤU LẠI  (REMATCH)", 20, new Color(0.88f, 0.52f, 0.08f, 0.98f), Color.white, () => OnRematchClicked?.Invoke(), out _, out _);
            var rmRt = rematchBtn.GetComponent<RectTransform>();
            rmRt.anchorMin = new Vector2(0f, 0f);
            rmRt.anchorMax = new Vector2(0.49f, 0f);
            rmRt.pivot = new Vector2(0f, 0f);
            rmRt.anchoredPosition = new Vector2(32f, 28f);
            rmRt.sizeDelta = new Vector2(-40f, 60f);

            var hangarBtn = SteelbondUiPrimitives.CreateButton("ReturnHangarBtn", card.rectTransform, "⚙  VỀ HANGAR  (GARAGE)", 20, SteelbondUiTheme.BgButtonActive, Color.white, () => OnReturnToHangarClicked?.Invoke(), out _, out _);
            var hgRt = hangarBtn.GetComponent<RectTransform>();
            hgRt.anchorMin = new Vector2(0.51f, 0f);
            hgRt.anchorMax = new Vector2(1f, 0f);
            hgRt.pivot = new Vector2(1f, 0f);
            hgRt.anchoredPosition = new Vector2(-32f, 28f);
            hgRt.sizeDelta = new Vector2(-40f, 60f);

            _resultRoot.SetActive(false);
        }

        // =====================================================================
        // HELPER WIDGET BUILDERS & LOCALIZATION FORMATTERS
        // =====================================================================

        private static UnityEngine.UI.RawImage CreateFullscreenRawImage(string name, Transform parent, Texture2D tex, float alpha)
        {
            var rt = SteelbondUiPrimitives.CreateStretchRect(name, parent);
            var raw = rt.gameObject.AddComponent<UnityEngine.UI.RawImage>();
            raw.texture = tex;
            raw.color = new Color(1f, 1f, 1f, alpha);
            raw.raycastTarget = false;
            return raw;
        }

        private static void SetRawImageAlpha(UnityEngine.UI.RawImage img, float alpha)
        {
            if (img == null) return;
            var c = img.color;
            c.a = alpha;
            img.color = c;
        }

        private static UnityEngine.UI.Image CreateFillBar(string name, Transform parent, Color color)
        {
            var rt = SteelbondUiPrimitives.CreateStretchRect(name, parent);
            var img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.sprite = SteelbondUiPrimitives.GetWhiteSprite();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static UnityEngine.UI.Image CreateSchematicPart(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            var rt = SteelbondUiPrimitives.CreateRect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            var img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.sprite = SteelbondUiPrimitives.GetChamferFillSprite();
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = SteelbondUiTheme.StatusHealthy;
            img.raycastTarget = false;
            return img;
        }

        private static void AddSectionHeader(Transform parent, string title, ref float y)
        {
            var rt = SteelbondUiPrimitives.CreateRect("Hdr_" + title, parent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(-28f, 22f));
            SteelbondUiPrimitives.CreateText("Txt", rt, title, 12, SteelbondUiTheme.AccentCyan, TextAnchor.MiddleLeft, FontStyle.Bold, false);
            y -= 26f;
        }

        private static void BuildHangarRowButtons(
            Transform parent,
            ref float y,
            float height,
            string[] labels,
            UnityEngine.UI.Image[] bgs,
            UnityEngine.UI.Text[] texts,
            Action<int> onSelect)
        {
            int count = labels.Length;
            float frac = 1f / count;
            var row = SteelbondUiPrimitives.CreateRect("Row", parent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(-28f, height));

            for (int i = 0; i < count; i++)
            {
                int idx = i;
                var btn = SteelbondUiPrimitives.CreateButton($"Btn_{i}", row, labels[i], 13, SteelbondUiTheme.BgButton, SteelbondUiTheme.TextPrimary, () => onSelect(idx), out bgs[i], out texts[i]);
                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(i * frac, 0f);
                rt.anchorMax = new Vector2((i + 1) * frac, 1f);
                rt.offsetMin = new Vector2(i == 0 ? 0f : 3f, 0f);
                rt.offsetMax = new Vector2(i == count - 1 ? 0f : -3f, 0f);
                if (texts[i] != null)
                {
                    texts[i].rectTransform.offsetMin = new Vector2(4f, 2f);
                    texts[i].rectTransform.offsetMax = new Vector2(-4f, -2f);
                    texts[i].resizeTextForBestFit = true;
                    texts[i].resizeTextMinSize = 10;
                    texts[i].resizeTextMaxSize = 13;
                }
            }

            y -= height;
        }

        private static void BuildHangarGridButtons(
            Transform parent,
            ref float y,
            float rowHeight,
            int cols,
            string[] labels,
            UnityEngine.UI.Image[] bgs,
            UnityEngine.UI.Text[] texts,
            Action<int> onSelect)
        {
            int rows = Mathf.CeilToInt(labels.Length / (float)cols);
            for (int r = 0; r < rows; r++)
            {
                int rowStart = r * cols;
                int rowCount = Mathf.Min(cols, labels.Length - rowStart);
                float frac = 1f / rowCount;
                var rowRt = SteelbondUiPrimitives.CreateRect($"GridRow_{r}", parent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(-28f, rowHeight));

                for (int c = 0; c < rowCount; c++)
                {
                    int idx = rowStart + c;
                    var btn = SteelbondUiPrimitives.CreateButton($"Btn_{idx}", rowRt, labels[idx], 13, SteelbondUiTheme.BgButton, SteelbondUiTheme.TextPrimary, () => onSelect(idx), out bgs[idx], out texts[idx]);
                    var rt = btn.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(c * frac, 0f);
                    rt.anchorMax = new Vector2((c + 1) * frac, 1f);
                    rt.offsetMin = new Vector2(c == 0 ? 0f : 3f, 0f);
                    rt.offsetMax = new Vector2(c == rowCount - 1 ? 0f : -3f, 0f);
                }

                y -= (rowHeight + 6f);
            }
        }

        private static UnityEngine.UI.InputField CreatePhraseInputField(Transform parent, Vector2 pos, Vector2 sizeDelta, Action<string> onEndEdit)
        {
            var bg = SteelbondUiPrimitives.CreatePanel("PhraseInput", parent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), pos, sizeDelta, SteelbondUiTheme.BgTrack, false, true);
            var input = bg.gameObject.AddComponent<UnityEngine.UI.InputField>();

            var txt = SteelbondUiPrimitives.CreateText("Text", bg.rectTransform, "", 14, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Normal, false);
            txt.supportRichText = false;
            txt.rectTransform.offsetMin = new Vector2(10f, 2f);
            txt.rectTransform.offsetMax = new Vector2(-10f, -2f);

            var ph = SteelbondUiPrimitives.CreateText("Placeholder", bg.rectTransform, "Nhập khẩu lệnh...", 13, SteelbondUiTheme.TextMuted, TextAnchor.MiddleLeft, FontStyle.Italic, false);
            ph.rectTransform.offsetMin = new Vector2(10f, 2f);
            ph.rectTransform.offsetMax = new Vector2(-10f, -2f);

            input.textComponent = txt;
            input.placeholder = ph;
            input.targetGraphic = bg;
            if (onEndEdit != null)
            {
                input.onEndEdit.AddListener(val => onEndEdit(val));
            }
            return input;
        }

        private static void DestroyProceduralTexture(ref Texture2D tex)
        {
            if (tex == null) return;
            if (Application.isPlaying) Destroy(tex);
            else DestroyImmediate(tex);
            tex = null;
        }

        public static string GetBodyPartVietnamese(BodyPartId part)
        {
            switch (part)
            {
                case BodyPartId.Head: return "Đầu & Cảm Biến";
                case BodyPartId.TorsoCore: return "Lõi Phản Ứng";
                case BodyPartId.LeftArm: return "Tay Trái";
                case BodyPartId.RightArm: return "Tay Phải";
                case BodyPartId.Legs: return "Hệ Trụ Chân";
                default: return part.ToString();
            }
        }

        public static string GetFaultVietnamese(RepairErrorType err)
        {
            switch (err)
            {
                case RepairErrorType.ArmorCrackWeld: return "Hàn Nứt Giáp";
                case RepairErrorType.HydraulicLeakBalance: return "Cân Áp Thủy Lực";
                case RepairErrorType.CoreCoolantPurge: return "Xả Nhiệt Lõi";
                case RepairErrorType.JointHotSwap: return "Thay Nóng Linh Kiện";
                default: return "Ổn Định";
            }
        }

        private static string GetDefaultMinigameInstruction(RepairErrorType err)
        {
            switch (err)
            {
                case RepairErrorType.ArmorCrackWeld:
                    return "Giữ [SPACE] hoặc giữ nút dưới để giữ hồ quang hàn ổn định trong vùng XANH!";
                case RepairErrorType.HydraulicLeakBalance:
                    return "Nhấn/giữ [SPACE] để cân bằng kim áp suất thủy lực bên trong vùng XANH!";
                case RepairErrorType.CoreCoolantPurge:
                    return "Bấm nhịp [SPACE] mỗi khi kim đi qua vùng XANH để xả nitơ lỏng hạ nhiệt lõi!";
                case RepairErrorType.JointHotSwap:
                    return "Nhấn đúng chuỗi phím [W / A / S / D] (hoặc click từng chốt bên dưới) để thay khớp dự phòng!";
                default:
                    return "Thực hiện thao tác sửa chữa trong vùng XANH.";
            }
        }

        public static string GetStanceVietnamese(KnockdownRecoveryStyle style)
        {
            switch (style)
            {
                case KnockdownRecoveryStyle.LegThrust: return "ĐẨY CHÂN (LEG THRUST)";
                case KnockdownRecoveryStyle.HandPushUp: return "CHỐNG TAY (HAND PUSH-UP)";
                case KnockdownRecoveryStyle.RollAndStand: return "LĂN ĐỨNG (ROLL & STAND)";
                default: return style.ToString();
            }
        }

        public static string GetStoppageVietnamese(FightStoppageReason reason)
        {
            switch (reason)
            {
                case FightStoppageReason.CoreOverheatKO: return "CORE OVERHEAT KO  —  QUÁ NHIỆT LÕI PHẢN ỨNG";
                case FightStoppageReason.HeadOverloadKO: return "HEAD OVERLOAD KO  —  MẤT TÍN HIỆU BUỒNG LÁI";
                case FightStoppageReason.LegFailureTenCount: return "ĐẾM 10 KNOCKDOWN  —  KHÔNG THỂ GƯỢNG DẬY";
                case FightStoppageReason.TechnicalInspectionTKO: return "DỪNG KỸ THUẬT TKO  —  HƯ HẠI QUÁ GIỚI HẠN AN TOÀN";
                case FightStoppageReason.DecisionPoints: return "TÍNH ĐIỂM GIÁM KHẢO  —  DECISION POINTS";
                default: return "KẾT THÚC TRẬN ĐẤU";
            }
        }
    }
}

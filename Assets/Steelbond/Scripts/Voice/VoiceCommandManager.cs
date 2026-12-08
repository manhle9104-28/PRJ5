using System;
using System.Collections.Generic;
using Steelbond.Audio;
using Steelbond.Core;
using UnityEngine;
using UnityEngine.EventSystems;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using UnityEngine.Windows.Speech;
#endif

namespace Steelbond.Voice
{
    [Serializable]
    public class VoiceSlotRuntimeState
    {
        public int SlotIndex;
        public string HotkeyLabel;
        public string LinkedActionId;
        public VoiceCommandSlot Slot;
        [Range(0f, 100f)] public float ProficiencyPercent = 25f;
        public float CooldownRemaining;
        public int TimesExecuted;

        public float Proficiency01 => Mathf.Clamp01(ProficiencyPercent / 100f);
        public float CooldownNormalized =>
            (Slot != null && Slot.CooldownSeconds > 0.01f)
                ? Mathf.Clamp01(CooldownRemaining / Slot.CooldownSeconds)
                : 0f;
        public bool IsOnCooldown => CooldownRemaining > 0.01f;
    }

    /// <summary>
    /// Wave 11 Dual-Engine Noisy-Boy Rapid Streaming Voice Control & Studio Service (100% Offline):
    /// - Engine 1: Language-independent 32-Dim (16 Log-Mel + 16 Delta) DTW Voice Print Matcher with
    ///   120ms Pre-Roll Ring Buffer, 140ms fast VAD commit, 75ms micro-pause rapid splitter, and
    ///   Spectral Flatness + ZCR + Voiced Duration anti-click/noise gate.
    /// - Engine 2: Windows Offline KeywordRecognizer (170+ compound rapid phrases + 24 bindings).
    /// - Unified 320ms Arbitration Gate guarantees zero double-firing across both engines.
    /// </summary>
    public class VoiceCommandManager : MonoBehaviour, IVoiceCommandSystem, IVoiceStudioService
    {
        public const int SlotCount = 5;
        private const int MicSampleRate = VoicePrintDtwMatcher.SampleRate;
        private const int MicClipSeconds = 3;
        private const int MaxUtteranceSamples = MicSampleRate * 24 / 10; // 2.4s
        private const int PreRollSamples = (MicSampleRate * 120) / 1000; // 120ms = 1920 samples @ 16kHz
        private const float ArbitrationWindowSeconds = 0.32f;

        [Header("Voice Engine Settings")]
        [SerializeField] private bool autoStartListening = true;
        [SerializeField] private bool enableKeyboardHotkeys = true;
        [SerializeField, Range(0.01f, 0.50f)] private float voiceThreshold01 = 0.065f;
        [SerializeField, Range(0.35f, 0.90f)] private float dtwMinConfidence01 = 0.56f;
        [SerializeField] private float maxRecordDuration = 2.1f;
        [SerializeField] private bool rapidChainMode = true;

        private readonly List<VoiceActionBinding> _allBindings = new List<VoiceActionBinding>(24);
        private readonly Dictionary<string, VoiceActionBinding> _bindingById =
            new Dictionary<string, VoiceActionBinding>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, VoiceActionBinding> _phraseToBinding =
            new Dictionary<string, VoiceActionBinding>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string[]> _compoundPhraseToActionIds =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, float> _cooldownByActionId =
            new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        // Legacy 5-slot HUD deck (mapped to the 5 Combo bindings for hotkeys 6..0)
        private readonly List<VoiceCommandSlot> _registeredCommands = new List<VoiceCommandSlot>(SlotCount);
        private readonly List<VoiceSlotRuntimeState> _slotStates = new List<VoiceSlotRuntimeState>(SlotCount);

        private readonly VoicePrintDtwMatcher _dtwMatcher = new VoicePrintDtwMatcher();

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private KeywordRecognizer _keywordRecognizer;
#endif
        private bool _keywordEngineActive;
        private bool _isListening;
        private bool _isMicAvailable;
        private string[] _availableMics = Array.Empty<string>();
        private int _selectedMicIndex = -1;
        private string _activeMicDevice;
        private AudioClip _micClip;
        private int _lastMicSamplePos;

        // Reusable PCM scratch buffers + 120ms continuous pre-roll ring buffer
        private readonly float[] _pcmChunkBuffer = new float[MicSampleRate / 4]; // 0.25s max per frame
        private readonly float[] _preRollRing = new float[PreRollSamples];
        private int _preRollWritePos;
        private int _preRollFilled;
        private readonly float[] _recordPcmBuffer = new float[MaxUtteranceSamples];
        private int _recordPcmCount;
        private readonly float[] _utterancePcmBuffer = new float[MaxUtteranceSamples];
        private int _utterancePcmCount;

        // Live meter, 85Hz 1-pole High-Pass + DC-blocker filter, & noise floor calibration
        private const float MicHighPassAlpha = 0.9677f; // fc = 85 Hz @ 16 kHz (blocks 50/60Hz hum & DC offset)
        private float _hpfPrevInput;
        private float _hpfPrevOutput;
        private float _micLevel01;
        private float _smoothedMicLevel;
        private float _micDb = -60f;
        private float _noiseFloor01 = 0.015f;
        private bool _isCalibratingNoise;
        private float _calibrationElapsed;
        private float _calibrationRmsSum;
        private int _calibrationFrameCount;
        private float _calibrationPeak;

        // Recording & live VAD state
        private bool _isRecordingSample;
        private string _recordingActionId = string.Empty;
        private float _recordingElapsed;
        private bool _recordingSawSpeech;
        private float _recordingSilenceTail;

        private bool _utteranceActive;
        private float _utteranceElapsed;
        private float _utteranceSilenceTail;
        private bool _utteranceConsumedBySpeech;

        // Wave 11 Unified 320ms Arbitration state & acoustic clock
        private float _streamClock = 10f;
        private float _lastArbitrationTime = -10f;
        private string _lastArbitrationEngine = string.Empty;
        private string _lastArbitrationActionKey = string.Empty;
        private float _lastArbitrationConfidence;

        // Live diagnostics
        private string _lastRecognizedText = string.Empty;
        private int _lastTriggeredSlotIndex = -1;
        private float _lastTriggerRealtime = -10f;
        private string _lastDiagnosticMessage = "Đang khởi tạo bộ nhận diện giọng nói...";
        private string _lastHeardSummary = "Chưa ghi nhận khẩu lệnh nào";

        /// <summary>
        /// When true (HangarInspect), recognized voice commands trigger live 3D Showcase moves instead of Fight actions.
        /// </summary>
        public bool ShowcaseModeActive { get; set; } = true;

        public event Action OnVoiceStateChanged;
        public event Action<VoiceActionBinding, float, string> OnActionTriggeredLocal;

        // IVoiceCommandSystem
        public bool IsListening => _isListening;
        public bool IsMicrophoneAvailable => _isMicAvailable;
        public IReadOnlyList<VoiceCommandSlot> RegisteredCommands => _registeredCommands;
        public IReadOnlyList<VoiceSlotRuntimeState> SlotStates => _slotStates;

        // IVoiceStudioService
        public IReadOnlyList<VoiceActionBinding> AllBindings => _allBindings;
        public string[] AvailableMicrophones => _availableMics;
        public int SelectedMicIndex => _selectedMicIndex;
        public float VoiceThreshold01 => voiceThreshold01;
        public float CurrentMicLevel01 => _micLevel01;
        public bool IsCalibratingNoise => _isCalibratingNoise;
        public bool IsRecordingSample => _isRecordingSample;
        public string RecordingActionId => _recordingActionId;
        public string LastDiagnosticMessage => _lastDiagnosticMessage;
        public string LastHeardSummary => _lastHeardSummary;

        // Convenience telemetry aliases
        public float MicLevel01 => _micLevel01;
        public float MicDecibels => _micDb;
        public float NoiseFloor01 => _noiseFloor01;
        public string LastRecognizedText => _lastRecognizedText;
        public int LastTriggeredSlotIndex => _lastTriggeredSlotIndex;
        public float LastTriggerRealtime => _lastTriggerRealtime;
        public string SpeechEngineStatusText => _lastDiagnosticMessage;
        public bool IsRecordingSlot => _isRecordingSample;
        public int RecordingSlotIndex => FindComboSlotIndexByActionId(_recordingActionId);
        public float RecordingProgress01 => _isRecordingSample ? Mathf.Clamp01(_recordingElapsed / maxRecordDuration) : 0f;
        public bool IsKeywordEngineActive => _keywordEngineActive;
        public int TotalRecordedSamples => _dtwMatcher.TotalSampleCount;
        public int CompoundPhraseCount => _compoundPhraseToActionIds.Count;
        public int RapidChainTriggerCount { get; private set; }
        public string[] LastRapidChainMoves { get; private set; } = Array.Empty<string>();

        // Wave 11 Streaming Voice Engine & Arbitration Telemetry
        public bool RapidChainMode => rapidChainMode;
        public int NoiseRejectedCount { get; private set; }
        public int ArbitrationSuppressedCount { get; private set; }
        public int DtwMatchesCount { get; private set; }
        public int SpeechMatchesCount { get; private set; }
        public int PreRollActiveCount { get; private set; }
        public string LastEngineTrace { get; private set; } = "IDLE";

        private void Awake()
        {
            InitializeAllDefaultBindings();
            InitializeRapidCompoundPhrases();
            LoadProfileFromDisk();
            SyncLegacySlotsFromComboBindings();
            RebuildPhraseLookup();

            ServiceHub.Register<IVoiceCommandSystem>(this);
            ServiceHub.Register<IVoiceStudioService>(this);
        }

        private void OnEnable()
        {
            ServiceHub.Register<IVoiceCommandSystem>(this);
            ServiceHub.Register<IVoiceStudioService>(this);
            CombatEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
        }

        private void OnDisable()
        {
            CombatEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;
        }

        private void Start()
        {
            RefreshMicrophoneList();
            if (autoStartListening)
            {
                StartListening();
            }
            else
            {
                UpdateDiagnosticMessage();
            }
        }

        private void OnDestroy()
        {
            StopListening();
            ServiceHub.Unregister<IVoiceCommandSystem>(this);
            ServiceHub.Unregister<IVoiceStudioService>(this);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _streamClock += dt;

            bool anyCdChanged = UpdateCooldowns(dt);
            ProcessIncomingMicrophoneAudio(dt);

            if (enableKeyboardHotkeys)
            {
                HandleHotkeys();
            }

            if (anyCdChanged)
            {
                OnVoiceStateChanged?.Invoke();
            }
        }

        private void HandleGamePhaseChanged(GameMatchPhase prev, GameMatchPhase next)
        {
            ShowcaseModeActive = next == GameMatchPhase.HangarInspect;
        }

        // =====================================================================
        // DEFAULT 24-ACTION CATEGORIZED LIBRARY (7 PUNCH / 4 KICK / 8 MOVE / 5 COMBO)
        // =====================================================================

        private void InitializeAllDefaultBindings()
        {
            if (_allBindings.Count > 0) return;

            // --- TAB 1: PUNCHES (7) ---
            AddBinding("punch_jab", VoiceCommandCategory.Punch, VoiceActionKind.LeftJab,
                "Đấm Thẳng Trái", "Left Jab", "Đầu / Tay", "jab",
                new[] { "left jab", "dam trai", "đấm trái", "thang trai" }, null, 0.9f);

            AddBinding("punch_cross", VoiceCommandCategory.Punch, VoiceActionKind.RightCross,
                "Đấm Thẳng Phải", "Right Cross", "Đầu / Lõi", "cross",
                new[] { "right cross", "dam phai", "đấm phải", "thang phai" }, null, 1.0f);

            AddBinding("punch_lhook", VoiceCommandCategory.Punch, VoiceActionKind.LeftHook,
                "Móc Ngang Trái", "Left Hook", "Đầu / Vai", "left hook",
                new[] { "hook trai", "moc trai", "móc trái" }, null, 1.2f);

            AddBinding("punch_rhook", VoiceCommandCategory.Punch, VoiceActionKind.RightHook,
                "Móc Ngang Phải", "Right Hook", "Đầu / Vai", "right hook",
                new[] { "hook phai", "moc phai", "móc phải" }, null, 1.2f);

            AddBinding("punch_uppercut", VoiceCommandCategory.Punch, VoiceActionKind.Uppercut,
                "Móc Ngược Cằm", "Uppercut", "Đầu (Phá Thủ)", "uppercut",
                new[] { "upper", "moc nguoc", "móc ngược" }, null, 1.4f);

            AddBinding("punch_bodyrip", VoiceCommandCategory.Punch, VoiceActionKind.BodyRip,
                "Đấm Ép Thân", "Body Rip", "Lõi Phản Ứng", "body rip",
                new[] { "body", "ep than", "ép thân", "danh bung" }, null, 1.3f);

            AddBinding("punch_overdrive", VoiceCommandCategory.Punch, VoiceActionKind.OverdriveHaymaker,
                "Tất Sát Quá Tải", "Overdrive", "Toàn Thân (KO)", "overdrive",
                new[] { "finish", "haymaker", "het suc", "hết sức", "tat sat" }, null, 2.8f);

            // --- TAB 2: KICKS (4) ---
            AddBinding("kick_low", VoiceCommandCategory.Kick, VoiceActionKind.LowLegKick,
                "Đá Quét Trụ", "Low Leg Kick", "Chân (Phá Trụ)", "low kick",
                new[] { "leg kick", "da thap", "đá thấp", "quet tru" }, null, 1.2f);

            AddBinding("kick_front", VoiceCommandCategory.Kick, VoiceActionKind.FrontPushKick,
                "Đạp Thẳng Bụng", "Front Push Kick", "Lõi (Đẩy Lùi)", "push kick",
                new[] { "front kick", "dap thang", "đạp thẳng", "da truoc" }, null, 1.3f);

            AddBinding("kick_roundhouse", VoiceCommandCategory.Kick, VoiceActionKind.RoundhouseKick,
                "Đá Vòng Cầu", "Roundhouse Kick", "Đầu / Sườn", "roundhouse",
                new[] { "high kick", "da vong", "đá vòng", "vong cau" }, null, 1.6f);

            AddBinding("kick_knee", VoiceCommandCategory.Kick, VoiceActionKind.KneeStrike,
                "Lên Gối Cận Chiến", "Knee Strike", "Lõi / Bụng", "knee",
                new[] { "knee strike", "len goi", "lên gối", "da goi" }, null, 1.4f);

            // --- TAB 3: MOVEMENT & DEFENSE (8) ---
            AddBinding("move_forward", VoiceCommandCategory.MovementDefense, VoiceActionKind.StepForward,
                "Bước Áp Sát", "Step Forward", "Tiến Áp Sát", "step in",
                new[] { "forward", "advance", "ap sat", "áp sát", "tien len" }, null, 0.8f);

            AddBinding("move_back", VoiceCommandCategory.MovementDefense, VoiceActionKind.StepBack,
                "Lùi Giữ Cự Ly", "Step Back", "Lùi Phòng Thủ", "step back",
                new[] { "back", "retreat", "lui lai", "lùi lại" }, null, 0.8f);

            AddBinding("move_left", VoiceCommandCategory.MovementDefense, VoiceActionKind.CircleLeft,
                "Di Chuyển Trái", "Circle Left", "Vòng Góc Trái", "circle left",
                new[] { "move left", "qua trai", "qua trái", "sang trai" }, null, 0.9f);

            AddBinding("move_right", VoiceCommandCategory.MovementDefense, VoiceActionKind.CircleRight,
                "Di Chuyển Phải", "Circle Right", "Vòng Góc Phải", "circle right",
                new[] { "move right", "qua phai", "qua phải", "sang phai" }, null, 0.9f);

            AddBinding("def_slipleft", VoiceCommandCategory.MovementDefense, VoiceActionKind.SlipLeft,
                "Né Đòn Trái", "Slip Left", "Né Phản Công", "slip left",
                new[] { "dodge left", "ne trai", "né trái" }, null, 1.0f);

            AddBinding("def_slipright", VoiceCommandCategory.MovementDefense, VoiceActionKind.SlipRight,
                "Né Đòn Phải", "Slip Right", "Né Phản Công", "slip right",
                new[] { "dodge right", "ne phai", "né phải" }, null, 1.0f);

            AddBinding("def_highguard", VoiceCommandCategory.MovementDefense, VoiceActionKind.HighGuard,
                "Thủ Cao Che Đầu", "High Guard", "Che Đầu / Tay", "high guard",
                new[] { "guard", "block", "thu cao", "thủ cao", "phong thu" }, null, 1.4f);

            AddBinding("def_lowguard", VoiceCommandCategory.MovementDefense, VoiceActionKind.LowGuard,
                "Thủ Thấp Che Lõi", "Low Guard", "Che Lõi / Chân", "low guard",
                new[] { "cover body", "thu thap", "thủ thấp", "che bung" }, null, 1.4f);

            // --- TAB 4: TACTICAL COMBOS (5 — Editable steps & mapped to HUD Deck Hotkeys 6..0!) ---
            AddBinding("jab_cross", VoiceCommandCategory.Combo, VoiceActionKind.CustomCombo,
                "Combo Búa Kép", "JAB CROSS", "3 Đòn Áp Sát", "jab cross",
                new[] { "combo", "one two", "mot hai", "một hai", "bua kep" },
                new[] { VoiceActionKind.LeftJab, VoiceActionKind.RightCross, VoiceActionKind.LeftHook }, 1.8f, 30f);

            AddBinding("uppercut", VoiceCommandCategory.Combo, VoiceActionKind.CustomCombo,
                "Combo Phá Thủ", "UPPERCUT", "Đầu & Lõi", "break guard",
                new[] { "upper combo", "pha thu", "phá thủ" },
                new[] { VoiceActionKind.LeftJab, VoiceActionKind.BodyRip, VoiceActionKind.Uppercut }, 2.2f, 25f);

            AddBinding("body_rip", VoiceCommandCategory.Combo, VoiceActionKind.CustomCombo,
                "Combo Phá Trụ", "BODY RIP", "Chân & Sườn", "leg crusher",
                new[] { "pha tru", "phá trụ", "low rip" },
                new[] { VoiceActionKind.LowLegKick, VoiceActionKind.BodyRip, VoiceActionKind.RightHook }, 2.1f, 25f);

            AddBinding("iron_guard", VoiceCommandCategory.Combo, VoiceActionKind.CustomCombo,
                "Combo Thủ Phản", "IRON GUARD", "Phòng Thủ Phản", "iron guard",
                new[] { "iron counter", "lui thu", "lùi thủ", "phan don" },
                new[] { VoiceActionKind.HighGuard, VoiceActionKind.SlipRight, VoiceActionKind.RightCross }, 2.6f, 30f);

            AddBinding("overdrive", VoiceCommandCategory.Combo, VoiceActionKind.CustomCombo,
                "Combo Tất Sát", "OVERDRIVE", "Kết Liễu KO", "max power",
                new[] { "overdrive combo", "ket lieu", "kết liễu" },
                new[] { VoiceActionKind.FrontPushKick, VoiceActionKind.KneeStrike, VoiceActionKind.OverdriveHaymaker }, 4.2f, 20f);
        }

        private void AddBinding(
            string id,
            VoiceCommandCategory category,
            VoiceActionKind kind,
            string vn,
            string en,
            string targetHint,
            string phrase,
            string[] aliases,
            VoiceActionKind[] comboSteps,
            float cooldown,
            float startProficiency = 25f)
        {
            var binding = new VoiceActionBinding
            {
                ActionId = id,
                Category = category,
                ActionKind = kind,
                DisplayNameVn = vn,
                DisplayNameEn = en,
                TargetHint = targetHint,
                SpokenPhrase = phrase,
                Aliases = aliases ?? Array.Empty<string>(),
                ComboSteps = comboSteps ?? Array.Empty<VoiceActionKind>(),
                Proficiency = startProficiency,
                CooldownSeconds = cooldown,
                RecordedSampleCount = 0,
                Enabled = true
            };

            _allBindings.Add(binding);
            _bindingById[id] = binding;
            _cooldownByActionId[id] = 0f;
        }

        private void InitializeRapidCompoundPhrases()
        {
            if (_compoundPhraseToActionIds.Count > 0) return;

            // --- 1-Word Speed Codes (English + Vietnamese rapid single-syllable shouts) ---
            AddCompound("một", "punch_jab");
            AddCompound("mot", "punch_jab");
            AddCompound("hai", "punch_cross");
            AddCompound("ba", "punch_lhook");
            AddCompound("bốn", "punch_rhook");
            AddCompound("bon", "punch_rhook");
            AddCompound("hook", "punch_lhook");
            AddCompound("upper", "punch_uppercut");
            AddCompound("rip", "punch_bodyrip");
            AddCompound("kick", "kick_low");
            AddCompound("móc", "punch_lhook");
            AddCompound("moc", "punch_lhook");
            AddCompound("sườn", "punch_bodyrip");
            AddCompound("suon", "punch_bodyrip");
            AddCompound("đá", "kick_low");
            AddCompound("da", "kick_low");
            AddCompound("gối", "kick_knee");
            AddCompound("goi", "kick_knee");
            AddCompound("né", "def_slipleft");
            AddCompound("ne", "def_slipleft");
            AddCompound("thủ", "def_highguard");
            AddCompound("thu", "def_highguard");
            AddCompound("tiến", "move_forward");
            AddCompound("tien", "move_forward");
            AddCompound("lùi", "move_back");
            AddCompound("lui", "move_back");

            // --- 70+ Noisy-Boy Rapid-Fire Compound Multi-Hit Boxing / Kickboxing Chains ---
            AddCompound("jab cross", "punch_jab", "punch_cross");
            AddCompound("jab cross hook", "punch_jab", "punch_cross", "punch_lhook");
            AddCompound("jab cross left hook", "punch_jab", "punch_cross", "punch_lhook");
            AddCompound("jab cross right hook", "punch_jab", "punch_cross", "punch_rhook");
            AddCompound("jab cross uppercut", "punch_jab", "punch_cross", "punch_uppercut");
            AddCompound("jab cross upper", "punch_jab", "punch_cross", "punch_uppercut");
            AddCompound("jab cross body", "punch_jab", "punch_cross", "punch_bodyrip");
            AddCompound("jab cross body rip", "punch_jab", "punch_cross", "punch_bodyrip");
            AddCompound("jab cross kick", "punch_jab", "punch_cross", "kick_low");
            AddCompound("jab cross low kick", "punch_jab", "punch_cross", "kick_low");
            AddCompound("jab cross roundhouse", "punch_jab", "punch_cross", "kick_roundhouse");
            AddCompound("jab cross knee", "punch_jab", "punch_cross", "kick_knee");
            AddCompound("jab cross overdrive", "punch_jab", "punch_cross", "punch_overdrive");
            AddCompound("jab jab cross", "punch_jab", "punch_jab", "punch_cross");
            AddCompound("jab jab hook", "punch_jab", "punch_jab", "punch_lhook");
            AddCompound("jab jab uppercut", "punch_jab", "punch_jab", "punch_uppercut");
            AddCompound("jab body hook", "punch_jab", "punch_bodyrip", "punch_lhook");
            AddCompound("jab body uppercut", "punch_jab", "punch_bodyrip", "punch_uppercut");
            AddCompound("jab uppercut", "punch_jab", "punch_uppercut");
            AddCompound("jab hook", "punch_jab", "punch_lhook");
            AddCompound("jab kick", "punch_jab", "kick_low");
            AddCompound("cross hook", "punch_cross", "punch_lhook");
            AddCompound("cross hook cross", "punch_cross", "punch_lhook", "punch_cross");
            AddCompound("cross uppercut", "punch_cross", "punch_uppercut");
            AddCompound("cross body", "punch_cross", "punch_bodyrip");
            AddCompound("cross kick", "punch_cross", "kick_roundhouse");
            AddCompound("hook cross", "punch_lhook", "punch_cross");
            AddCompound("hook uppercut", "punch_lhook", "punch_uppercut");
            AddCompound("hook hook", "punch_lhook", "punch_rhook");
            AddCompound("double hook", "punch_lhook", "punch_rhook");
            AddCompound("double jab", "punch_jab", "punch_jab");

            AddCompound("one two", "punch_jab", "punch_cross");
            AddCompound("one two three", "punch_jab", "punch_cross", "punch_lhook");
            AddCompound("one two four", "punch_jab", "punch_cross", "punch_rhook");
            AddCompound("one two hook", "punch_jab", "punch_cross", "punch_lhook");
            AddCompound("one two uppercut", "punch_jab", "punch_cross", "punch_uppercut");
            AddCompound("one two upper", "punch_jab", "punch_cross", "punch_uppercut");
            AddCompound("one two body", "punch_jab", "punch_cross", "punch_bodyrip");
            AddCompound("one two kick", "punch_jab", "punch_cross", "kick_low");
            AddCompound("one two knee", "punch_jab", "punch_cross", "kick_knee");
            AddCompound("one two finish", "punch_jab", "punch_cross", "punch_overdrive");
            AddCompound("one two three four", "punch_jab", "punch_cross", "punch_lhook", "punch_rhook");

            AddCompound("left right", "punch_jab", "punch_cross");
            AddCompound("left right hook", "punch_jab", "punch_cross", "punch_lhook");
            AddCompound("left right uppercut", "punch_jab", "punch_cross", "punch_uppercut");
            AddCompound("left right body", "punch_jab", "punch_cross", "punch_bodyrip");
            AddCompound("left right kick", "punch_jab", "punch_cross", "kick_roundhouse");
            AddCompound("left right knee", "punch_jab", "punch_cross", "kick_knee");
            AddCompound("left right left", "punch_jab", "punch_cross", "punch_lhook");
            AddCompound("left right left right", "punch_jab", "punch_cross", "punch_lhook", "punch_rhook");

            AddCompound("body rip uppercut", "punch_bodyrip", "punch_uppercut");
            AddCompound("body rip hook", "punch_bodyrip", "punch_lhook");
            AddCompound("body head", "punch_bodyrip", "punch_rhook");
            AddCompound("body body head", "punch_bodyrip", "punch_bodyrip", "punch_uppercut");
            AddCompound("uppercut hook", "punch_uppercut", "punch_lhook");
            AddCompound("uppercut overdrive", "punch_uppercut", "punch_overdrive");

            AddCompound("slip left cross", "def_slipleft", "punch_cross");
            AddCompound("slip left hook", "def_slipleft", "punch_lhook");
            AddCompound("slip left uppercut", "def_slipleft", "punch_uppercut");
            AddCompound("slip right cross", "def_slipright", "punch_cross");
            AddCompound("slip right hook", "def_slipright", "punch_rhook");
            AddCompound("slip right uppercut", "def_slipright", "punch_uppercut");

            AddCompound("low kick cross", "kick_low", "punch_cross");
            AddCompound("low kick hook", "kick_low", "punch_lhook");
            AddCompound("low kick body", "kick_low", "punch_bodyrip");
            AddCompound("low kick high kick", "kick_low", "kick_roundhouse");
            AddCompound("push kick cross", "kick_front", "punch_cross");
            AddCompound("push kick knee", "kick_front", "kick_knee");
            AddCompound("push kick overdrive", "kick_front", "punch_overdrive");
            AddCompound("knee uppercut", "kick_knee", "punch_uppercut");
            AddCompound("knee hook", "kick_knee", "punch_rhook");
            AddCompound("knee overdrive", "kick_knee", "punch_overdrive");
            AddCompound("high guard cross", "def_highguard", "punch_cross");
            AddCompound("guard counter", "def_highguard", "punch_uppercut");
            AddCompound("finish him", "punch_jab", "punch_cross", "punch_overdrive");
            AddCompound("knockout combo", "punch_bodyrip", "punch_uppercut", "punch_overdrive");
            AddCompound("noisy boy", "punch_jab", "punch_cross", "punch_lhook", "punch_uppercut");

            // Vietnamese rapid-fire compound chains
            AddCompound("một hai", "punch_jab", "punch_cross");
            AddCompound("mot hai", "punch_jab", "punch_cross");
            AddCompound("một hai ba", "punch_jab", "punch_cross", "punch_lhook");
            AddCompound("mot hai ba", "punch_jab", "punch_cross", "punch_lhook");
            AddCompound("một hai móc", "punch_jab", "punch_cross", "punch_uppercut");
            AddCompound("mot hai moc", "punch_jab", "punch_cross", "punch_uppercut");
            AddCompound("một hai đá", "punch_jab", "punch_cross", "kick_roundhouse");
            AddCompound("mot hai da", "punch_jab", "punch_cross", "kick_roundhouse");
            AddCompound("một hai lên gối", "punch_jab", "punch_cross", "kick_knee");
            AddCompound("trái phải", "punch_jab", "punch_cross");
            AddCompound("trai phai", "punch_jab", "punch_cross");
            AddCompound("trái phải móc", "punch_jab", "punch_cross", "punch_lhook");
            AddCompound("trai phai moc", "punch_jab", "punch_cross", "punch_lhook");
            AddCompound("trái phải đá", "punch_jab", "punch_cross", "kick_low");
            AddCompound("trai phai da", "punch_jab", "punch_cross", "kick_low");
            AddCompound("ép thân móc", "punch_bodyrip", "punch_uppercut");
            AddCompound("ep than moc", "punch_bodyrip", "punch_uppercut");
            AddCompound("né trái đấm", "def_slipleft", "punch_cross");
            AddCompound("ne trai dam", "def_slipleft", "punch_cross");
            AddCompound("né phải móc", "def_slipright", "punch_rhook");
            AddCompound("ne phai moc", "def_slipright", "punch_rhook");
            AddCompound("đá thấp đấm", "kick_low", "punch_cross");
            AddCompound("đạp thẳng gối", "kick_front", "kick_knee");
            AddCompound("thủ phản đòn", "def_highguard", "punch_cross");
            AddCompound("tất sát liên hoàn", "punch_jab", "punch_cross", "punch_uppercut", "punch_overdrive");

            // Wave 11 Extended Noisy-Boy Rapid Chains (170+ total English + Vietnamese)
            AddCompound("jab cross hook cross", "punch_jab", "punch_cross", "punch_lhook", "punch_cross");
            AddCompound("jab cross body hook", "punch_jab", "punch_cross", "punch_bodyrip", "punch_lhook");
            AddCompound("jab cross body uppercut", "punch_jab", "punch_cross", "punch_bodyrip", "punch_uppercut");
            AddCompound("jab cross slip left", "punch_jab", "punch_cross", "def_slipleft");
            AddCompound("jab cross slip right", "punch_jab", "punch_cross", "def_slipright");
            AddCompound("jab cross step back", "punch_jab", "punch_cross", "move_back");
            AddCompound("double jab cross", "punch_jab", "punch_jab", "punch_cross");
            AddCompound("double jab hook", "punch_jab", "punch_jab", "punch_lhook");
            AddCompound("double jab uppercut", "punch_jab", "punch_jab", "punch_uppercut");
            AddCompound("double jab low kick", "punch_jab", "punch_jab", "kick_low");
            AddCompound("left right left hook", "punch_jab", "punch_cross", "punch_lhook");
            AddCompound("left right body uppercut", "punch_jab", "punch_cross", "punch_bodyrip", "punch_uppercut");
            AddCompound("left right low kick", "punch_jab", "punch_cross", "kick_low");
            AddCompound("left hook cross", "punch_lhook", "punch_cross");
            AddCompound("right hook cross", "punch_rhook", "punch_cross");
            AddCompound("hook body hook", "punch_lhook", "punch_bodyrip", "punch_rhook");
            AddCompound("uppercut cross hook", "punch_uppercut", "punch_cross", "punch_lhook");
            AddCompound("slip left body hook", "def_slipleft", "punch_bodyrip", "punch_lhook");
            AddCompound("slip right body uppercut", "def_slipright", "punch_bodyrip", "punch_uppercut");
            AddCompound("step in jab cross", "move_forward", "punch_jab", "punch_cross");
            AddCompound("step in uppercut", "move_forward", "punch_uppercut");
            AddCompound("step back counter", "move_back", "punch_cross");
            AddCompound("guard slip cross", "def_highguard", "def_slipright", "punch_cross");
            AddCompound("guard uppercut hook", "def_highguard", "punch_uppercut", "punch_lhook");
            AddCompound("low kick jab cross", "kick_low", "punch_jab", "punch_cross");
            AddCompound("roundhouse cross", "kick_roundhouse", "punch_cross");
            AddCompound("roundhouse hook", "kick_roundhouse", "punch_lhook");
            AddCompound("front kick cross", "kick_front", "punch_cross");
            AddCompound("front kick uppercut", "kick_front", "punch_uppercut");
            AddCompound("knee cross hook", "kick_knee", "punch_cross", "punch_lhook");
            AddCompound("đấm trái đấm phải", "punch_jab", "punch_cross");
            AddCompound("dam trai dam phai", "punch_jab", "punch_cross");
            AddCompound("đấm trái móc phải", "punch_jab", "punch_rhook");
            AddCompound("dam trai moc phai", "punch_jab", "punch_rhook");
            AddCompound("móc trái móc phải", "punch_lhook", "punch_rhook");
            AddCompound("moc trai moc phai", "punch_lhook", "punch_rhook");
            AddCompound("đấm trái ép thân", "punch_jab", "punch_bodyrip");
            AddCompound("dam trai ep than", "punch_jab", "punch_bodyrip");
            AddCompound("đá vòng đấm phải", "kick_roundhouse", "punch_cross");
            AddCompound("da vong dam phai", "kick_roundhouse", "punch_cross");
            AddCompound("áp sát đấm trái", "move_forward", "punch_jab");
            AddCompound("ap sat dam trai", "move_forward", "punch_jab");
            AddCompound("lùi né trái", "move_back", "def_slipleft");
            AddCompound("lui ne trai", "move_back", "def_slipleft");
            AddCompound("lùi né phải", "move_back", "def_slipright");
            AddCompound("lui ne phai", "move_back", "def_slipright");
            AddCompound("một hai ép thân", "punch_jab", "punch_cross", "punch_bodyrip");
            AddCompound("mot hai ep than", "punch_jab", "punch_cross", "punch_bodyrip");
            AddCompound("một hai móc ngược", "punch_jab", "punch_cross", "punch_uppercut");
            AddCompound("mot hai moc nguoc", "punch_jab", "punch_cross", "punch_uppercut");
            AddCompound("một hai tất sát", "punch_jab", "punch_cross", "punch_overdrive");
            AddCompound("mot hai tat sat", "punch_jab", "punch_cross", "punch_overdrive");
            AddCompound("quét trụ móc ngang", "kick_low", "punch_lhook");
            AddCompound("quet tru moc ngang", "kick_low", "punch_lhook");
            AddCompound("lên gối móc ngược", "kick_knee", "punch_uppercut");
            AddCompound("len goi moc nguoc", "kick_knee", "punch_uppercut");
        }

        private void AddCompound(string phrase, params string[] actionIds)
        {
            if (string.IsNullOrWhiteSpace(phrase) || actionIds == null || actionIds.Length == 0) return;
            _compoundPhraseToActionIds[phrase.Trim()] = actionIds;
        }

        private void SyncLegacySlotsFromComboBindings()
        {
            _registeredCommands.Clear();
            _slotStates.Clear();

            string[] comboIds = { "jab_cross", "uppercut", "body_rip", "iron_guard", "overdrive" };
            string[] hotkeys = { "6", "7", "8", "9", "0" };
            AttackType[] legacyAttacks =
            {
                AttackType.LeftJab,
                AttackType.Uppercut,
                AttackType.BodyRip,
                AttackType.LeftJab,
                AttackType.OverdriveHaymaker
            };

            for (int i = 0; i < comboIds.Length; i++)
            {
                if (!_bindingById.TryGetValue(comboIds[i], out var b)) continue;

                var phrases = new List<string> { b.SpokenPhrase };
                if (b.Aliases != null) phrases.AddRange(b.Aliases);

                var slot = new VoiceCommandSlot
                {
                    CommandId = b.ActionId,
                    DisplayLabel = b.DisplayNameEn,
                    TriggerPhrases = phrases.ToArray(),
                    MappedAttack = legacyAttacks[i],
                    MappedGuard = i == 3 ? GuardState.HighGuard : GuardState.None,
                    IsDefensive = i == 3,
                    IsOverdrive = i == 4,
                    Confidence = Mathf.Lerp(0.75f, 1f, b.Proficiency / 100f),
                    CooldownSeconds = b.CooldownSeconds
                };

                _registeredCommands.Add(slot);
                _slotStates.Add(new VoiceSlotRuntimeState
                {
                    SlotIndex = i,
                    HotkeyLabel = hotkeys[i],
                    LinkedActionId = b.ActionId,
                    Slot = slot,
                    ProficiencyPercent = b.Proficiency,
                    CooldownRemaining = 0f,
                    TimesExecuted = 0
                });
            }
        }

        private void RebuildPhraseLookup()
        {
            _phraseToBinding.Clear();
            for (int i = 0; i < _allBindings.Count; i++)
            {
                var b = _allBindings[i];
                if (b == null || !b.Enabled) continue;

                RegisterPhraseKey(b.SpokenPhrase, b);
                if (b.Aliases != null)
                {
                    for (int a = 0; a < b.Aliases.Length; a++)
                    {
                        RegisterPhraseKey(b.Aliases[a], b);
                    }
                }
            }
        }

        private void RegisterPhraseKey(string phrase, VoiceActionBinding binding)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return;
            string clean = phrase.Trim();
            if (!_phraseToBinding.ContainsKey(clean))
            {
                _phraseToBinding[clean] = binding;
            }
        }

        // =====================================================================
        // IVoiceStudioService & IVoiceCommandSystem PUBLIC API
        // =====================================================================

        public void RefreshMicrophoneList()
        {
            string prevName = _activeMicDevice;
            try
            {
                _availableMics = Microphone.devices ?? Array.Empty<string>();
            }
            catch (Exception)
            {
                _availableMics = Array.Empty<string>();
            }

            _isMicAvailable = _availableMics.Length > 0;
            if (!_isMicAvailable)
            {
                _selectedMicIndex = -1;
                _activeMicDevice = null;
                return;
            }

            int foundIdx = -1;
            if (!string.IsNullOrEmpty(prevName))
            {
                for (int i = 0; i < _availableMics.Length; i++)
                {
                    if (string.Equals(_availableMics[i], prevName, StringComparison.OrdinalIgnoreCase))
                    {
                        foundIdx = i;
                        break;
                    }
                }
            }

            if (foundIdx < 0)
            {
                foundIdx = Mathf.Clamp(_selectedMicIndex, 0, _availableMics.Length - 1);
            }
            _selectedMicIndex = foundIdx;
            _activeMicDevice = _availableMics[_selectedMicIndex];
        }

        public void SelectMicrophone(int index)
        {
            RefreshMicrophoneList();
            if (!_isMicAvailable)
            {
                _lastDiagnosticMessage = "Không tìm thấy thiết bị Micro nào trên Windows.";
                OnVoiceStateChanged?.Invoke();
                return;
            }

            int clamped = Mathf.Clamp(index, 0, _availableMics.Length - 1);
            bool wasListening = _isListening;
            if (wasListening) StopMicrophoneCapture();

            _selectedMicIndex = clamped;
            _activeMicDevice = _availableMics[clamped];
            SaveProfileToDisk();

            if (wasListening) StartMicrophoneCapture();

            UpdateDiagnosticMessage();
            OnVoiceStateChanged?.Invoke();
        }

        public void SetVoiceThreshold(float threshold01)
        {
            voiceThreshold01 = Mathf.Clamp(threshold01, 0.015f, 0.50f);
            SaveProfileToDisk();
            OnVoiceStateChanged?.Invoke();
        }

        public void SetRapidChainMode(bool enabled)
        {
            if (rapidChainMode == enabled) return;
            rapidChainMode = enabled;
            SaveProfileToDisk();
            _lastDiagnosticMessage = rapidChainMode
                ? "Tốc độ Noisy Boy: NHANH (VAD 140ms • Tách chuỗi 75ms)"
                : "Tốc độ Noisy Boy: TIÊU CHUẨN (VAD 220ms)";
            OnVoiceStateChanged?.Invoke();
        }

        public void CalibrateNoiseFloor()
        {
            RefreshMicrophoneList();
            if (!_isMicAvailable)
            {
                _lastDiagnosticMessage = "Không thể đo tạp âm: chưa cắm Micro.";
                OnVoiceStateChanged?.Invoke();
                return;
            }

            if (!_isListening) StartListening();

            _isRecordingSample = false;
            _recordingActionId = string.Empty;
            _utteranceActive = false;
            _isCalibratingNoise = true;
            _calibrationElapsed = 0f;
            _calibrationRmsSum = 0f;
            _calibrationFrameCount = 0;
            _calibrationPeak = 0f;
            _lastDiagnosticMessage = "Đang đo tạp âm nền (1.5s)... Hãy giữ im lặng!";
            OnVoiceStateChanged?.Invoke();
        }

        public void StartRecordVoicePrint(string actionId)
        {
            if (string.IsNullOrEmpty(actionId) || !_bindingById.TryGetValue(actionId, out var binding)) return;

            RefreshMicrophoneList();
            if (!_isMicAvailable)
            {
                _lastDiagnosticMessage = "Không phát hiện Micro! Kiểm tra quyền Micro Windows hoặc dùng nút ▶ Xem chiêu.";
                OnVoiceStateChanged?.Invoke();
                return;
            }

            if (!_isListening) StartListening();

            _isCalibratingNoise = false;
            _utteranceActive = false;
            _utterancePcmCount = 0;
            _isRecordingSample = true;
            _recordingActionId = binding.ActionId;
            _recordingElapsed = 0f;
            _recordingSawSpeech = false;
            _recordingSilenceTail = 0f;
            _recordPcmCount = 0;

            _lastDiagnosticMessage = $"● ĐANG GHI GIỌNG [{binding.DisplayNameVn}] — Hãy hô to khẩu lệnh ngay!";
            OnVoiceStateChanged?.Invoke();
        }

        public void CancelVoiceRecording()
        {
            if (!_isRecordingSample) return;
            _isRecordingSample = false;
            _recordingActionId = string.Empty;
            _recordPcmCount = 0;
            UpdateDiagnosticMessage();
            OnVoiceStateChanged?.Invoke();
        }

        public void ClearVoicePrints(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return;
            _dtwMatcher.ClearSamples(actionId);
            if (_bindingById.TryGetValue(actionId, out var b))
            {
                b.RecordedSampleCount = 0;
                _lastDiagnosticMessage = $"Đã xóa toàn bộ mẫu giọng của [{b.DisplayNameVn}].";
            }
            SaveProfileToDisk();
            OnVoiceStateChanged?.Invoke();
        }

        public void UpdateBindingPhrase(string actionId, string phrase)
        {
            if (string.IsNullOrEmpty(actionId) || string.IsNullOrWhiteSpace(phrase)) return;
            if (!_bindingById.TryGetValue(actionId, out var b)) return;

            string clean = phrase.Trim();
            b.SpokenPhrase = clean;
            RebuildPhraseLookup();
            SyncLegacySlotPhrase(actionId, clean);
            SaveProfileToDisk();

            if (_isListening)
            {
                StopWindowsKeywordRecognizer();
                StartWindowsKeywordRecognizer();
            }

            UpdateDiagnosticMessage();
            OnVoiceStateChanged?.Invoke();
        }

        public void UpdateComboSteps(string actionId, VoiceActionKind[] steps)
        {
            if (string.IsNullOrEmpty(actionId) || !_bindingById.TryGetValue(actionId, out var b)) return;
            b.ComboSteps = steps != null ? (VoiceActionKind[])steps.Clone() : Array.Empty<VoiceActionKind>();
            SaveProfileToDisk();
            _lastDiagnosticMessage = $"Đã cập nhật chuỗi {b.ComboSteps.Length} đòn cho [{b.DisplayNameVn}].";
            OnVoiceStateChanged?.Invoke();
        }

        public void TriggerActionById(string actionId, bool isShowcase = false)
        {
            if (string.IsNullOrEmpty(actionId) || !_bindingById.TryGetValue(actionId, out var b)) return;
            DispatchAction(b, 1.0f, isShowcase ? "Showcase Test" : "Manual Trigger", bypassCooldown: true, forceShowcase: isShowcase);
        }

        public void StartListening()
        {
            if (_isListening) return;

            RefreshMicrophoneList();
            _isListening = true;

            StartMicrophoneCapture();
            StartWindowsKeywordRecognizer();
            ArenaMusicManager.Instance?.SetVoiceMicDucking(true);
            UpdateDiagnosticMessage();
            OnVoiceStateChanged?.Invoke();
        }

        public void StopListening()
        {
            _isListening = false;
            _isRecordingSample = false;
            _recordingActionId = string.Empty;
            _isCalibratingNoise = false;
            _utteranceActive = false;
            _micLevel01 = 0f;
            _smoothedMicLevel = 0f;
            _micDb = -60f;

            StopWindowsKeywordRecognizer();
            StopMicrophoneCapture();
            ArenaMusicManager.Instance?.SetVoiceMicDucking(false);
            UpdateDiagnosticMessage();
            OnVoiceStateChanged?.Invoke();
        }

        public void ToggleVoiceListening(bool enable)
        {
            if (enable) StartListening();
            else StopListening();
        }

        public void SimulateCommandById(string commandId)
        {
            if (string.IsNullOrWhiteSpace(commandId)) return;
            if (_bindingById.TryGetValue(commandId.Trim(), out var b))
            {
                DispatchAction(b, 1.0f, "Simulated", bypassCooldown: true, forceShowcase: ShowcaseModeActive);
            }
        }

        public void SimulateCommandByPhrase(string phrase)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return;
            string trimmed = phrase.Trim();
            if (_compoundPhraseToActionIds.TryGetValue(trimmed, out var compoundIds))
            {
                DispatchCompoundIds(compoundIds, 0.96f, "Rapid Phrase");
                return;
            }
            if (_phraseToBinding.TryGetValue(trimmed, out var exact))
            {
                DispatchAction(exact, 1.0f, "Simulated Speech", bypassCooldown: true, forceShowcase: ShowcaseModeActive);
                return;
            }

            string lower = trimmed.ToLowerInvariant();
            for (int i = 0; i < _allBindings.Count; i++)
            {
                var b = _allBindings[i];
                if (b == null) continue;
                if ((!string.IsNullOrEmpty(b.SpokenPhrase) && lower.Contains(b.SpokenPhrase.ToLowerInvariant())) ||
                    (!string.IsNullOrEmpty(b.DisplayNameEn) && lower.Contains(b.DisplayNameEn.ToLowerInvariant())) ||
                    (!string.IsNullOrEmpty(b.DisplayNameVn) && lower.Contains(b.DisplayNameVn.ToLowerInvariant())))
                {
                    DispatchAction(b, 0.92f, "Simulated Speech", bypassCooldown: true, forceShowcase: ShowcaseModeActive);
                    return;
                }
            }
        }

        /// <summary>
        /// Deterministic Wave 5 Noisy-Boy rapid-chain test entrypoint (for QA / verifier PlayMode tests).
        /// Accepts action IDs (e.g. "punch_jab", "punch_cross", "punch_lhook") or shorthand phrases.
        /// </summary>
        public void TriggerRapidChainForTest(string[] actionIds)
        {
            if (actionIds == null || actionIds.Length == 0) return;
            DispatchCompoundIds(actionIds, 0.97f, "Noisy-Boy Rapid Chain", bypassCooldown: true);
        }

        /// <summary>
        /// Wave 11 Deterministic QA Hook: registers a synthetic 16kHz PCM audio buffer as a real 32-dim DTW template
        /// in memory (without overwriting the player's disk profile).
        /// </summary>
        public bool RegisterSyntheticTemplateForTest(string actionId, float[] pcm16k)
        {
            if (string.IsNullOrWhiteSpace(actionId) || pcm16k == null || pcm16k.Length < VoicePrintDtwMatcher.FftSize)
                return false;
            if (!_bindingById.TryGetValue(actionId.Trim(), out var binding)) return false;

            float noiseRms = Mathf.Max(0.003f, _noiseFloor01 / 5.2f);
            var sample = _dtwMatcher.ExtractVoicePrint(pcm16k, pcm16k.Length, noiseRms);
            if (sample == null) return false;

            int cnt = _dtwMatcher.AddSample(binding.ActionId, sample);
            binding.RecordedSampleCount = cnt;
            LastEngineTrace = $"TEMPLATE_REG:{binding.ActionId} ({sample.FrameCount}f, {sample.DurationSeconds:0.00}s)";
            OnVoiceStateChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Wave 11 Deterministic QA Hook: feeds raw 16kHz PCM through the EXACT live Pre-Roll + Fast VAD +
        /// Noise/Click Gate + 75ms Micro-Pause Rapid Splitter + 32-Dim DTW + 320ms Arbitration pipeline!
        /// </summary>
        public bool InjectSyntheticPcmForTest(float[] pcm16k, string sourceLabel = "SyntheticMic")
        {
            return InjectSyntheticPcmCore(pcm16k, sourceLabel, advanceInterUtteranceGap: true, bypassCooldown: true);
        }

        /// <summary>
        /// Wave 11 Deterministic QA Hook: fires BOTH Windows KeywordRecognizer AND 32-Dim DTW for the same utterance
        /// inside the 320ms arbitration window and returns total dispatched command count (MUST be 1, with
        /// ArbitrationSuppressedCount incremented).
        /// </summary>
        public int SimulateSimultaneousSpeechAndDtwForTest(string phrase, float[] pcm16k)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return 0;

            // Start a clean new utterance window so unrelated earlier test calls do not interfere
            _streamClock += 0.65f;
            _utteranceActive = false;
            _utteranceConsumedBySpeech = false;
            _utterancePcmCount = 0;

            int dispatched = 0;

            // Engine 2 (Windows KeywordRecognizer) fires first for the spoken phrase
            if (HandleWindowsPhraseRecognizedCore(phrase.Trim(), 0.90f, bypassCooldown: true))
            {
                dispatched++;
            }

            // Engine 1 (32-dim DTW) completes 65ms later inside the 320ms arbitration gate -> MUST be suppressed!
            _streamClock += 0.065f;
            if (pcm16k != null && pcm16k.Length >= VoicePrintDtwMatcher.FftSize)
            {
                if (InjectSyntheticPcmCore(pcm16k, "DTW VoicePrint", advanceInterUtteranceGap: false, bypassCooldown: true))
                {
                    dispatched++;
                }
            }

            return dispatched;
        }

        private bool InjectSyntheticPcmCore(float[] pcm16k, string sourceLabel, bool advanceInterUtteranceGap, bool bypassCooldown)
        {
            if (pcm16k == null || pcm16k.Length == 0) return false;

            if (advanceInterUtteranceGap)
            {
                _streamClock += 0.65f;
            }

            // Reset utterance framing & prime 120ms pre-roll ring with quiet baseline if starting fresh
            _utteranceActive = false;
            _utteranceElapsed = 0f;
            _utteranceSilenceTail = 0f;
            _utterancePcmCount = 0;
            _utteranceConsumedBySpeech = false;
            ClearPreRollRing();

            const int chunkSize = 256; // 16ms chunks @ 16kHz
            const float chunkDt = chunkSize / (float)MicSampleRate;
            float[] chunk = new float[chunkSize];

            // Feed 48ms of quiet pre-roll lead-in so ring buffer is primed like real mic stream
            for (int pre = 0; pre < 3; pre++)
            {
                PushPreRoll(chunk, chunkSize);
            }

            bool anyDispatched = false;
            int offset = 0;
            while (offset < pcm16k.Length)
            {
                int n = Mathf.Min(chunkSize, pcm16k.Length - offset);
                Array.Copy(pcm16k, offset, chunk, 0, n);
                if (n < chunkSize) Array.Clear(chunk, n, chunkSize - n);

                float rms = ComputeChunkRms(chunk, n);
                float level01 = Mathf.Clamp01(rms * 5.2f);
                if (advanceInterUtteranceGap)
                {
                    _streamClock += (n / (float)MicSampleRate);
                }

                if (StepLiveDtwListening(chunk, n, level01, n / (float)MicSampleRate, sourceLabel, bypassCooldown, forceEvaluateWithoutTemplates: true))
                {
                    anyDispatched = true;
                }
                offset += n;
            }

            // Feed 224ms trailing silence (14 x 16ms) so fast 140ms VAD commits cleanly
            Array.Clear(chunk, 0, chunkSize);
            for (int tail = 0; tail < 14; tail++)
            {
                if (advanceInterUtteranceGap)
                {
                    _streamClock += chunkDt;
                }
                if (StepLiveDtwListening(chunk, chunkSize, 0f, chunkDt, sourceLabel, bypassCooldown, forceEvaluateWithoutTemplates: true))
                {
                    anyDispatched = true;
                }
                if (!_utteranceActive && tail >= 2) break;
            }

            // Safety: if signal never exceeded VAD threshold (e.g., very quiet noise clip), run noise gate directly
            if (!anyDispatched && !_utteranceActive && _utterancePcmCount == 0 && offset == pcm16k.Length)
            {
                // Check if VAD never triggered at all during the clip
                float peakRms = ComputeChunkRms(pcm16k, pcm16k.Length);
                if (peakRms * 5.2f < voiceThreshold01)
                {
                    float noiseRms = Mathf.Max(0.003f, _noiseFloor01 / 5.2f);
                    var q = _dtwMatcher.AnalyzeSignalQuality(pcm16k, pcm16k.Length, noiseRms);
                    if (!q.IsValidSpeech)
                    {
                        NoiseRejectedCount++;
                        LastEngineTrace = $"NOISE_REJECT:{q.RejectReason}";
                        _lastHeardSummary = $"Lọc nhiễu: {q.RejectReason}";
                        OnVoiceStateChanged?.Invoke();
                    }
                }
            }

            return anyDispatched;
        }

        private static float ComputeChunkRms(float[] buf, int count)
        {
            if (buf == null || count <= 0) return 0f;
            double sq = 0.0;
            for (int i = 0; i < count; i++)
            {
                float s = buf[i];
                sq += s * s;
            }
            return Mathf.Sqrt((float)(sq / count));
        }

        private bool DispatchCompoundIds(string[] actionIds, float confidence01, string engineSource, bool bypassCooldown = true)
        {
            if (actionIds == null || actionIds.Length == 0) return false;
            var chain = new List<VoiceActionBinding>(actionIds.Length);
            for (int i = 0; i < actionIds.Length; i++)
            {
                VoiceActionBinding resolved = ResolveActionOrPhrase(actionIds[i]);
                if (resolved != null) chain.Add(resolved);
            }

            if (chain.Count == 0) return false;
            if (chain.Count == 1)
            {
                return DispatchAction(chain[0], confidence01, engineSource, bypassCooldown: bypassCooldown, forceShowcase: ShowcaseModeActive);
            }
            return DispatchRapidChain(chain, confidence01, engineSource);
        }

        private VoiceActionBinding ResolveActionOrPhrase(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            string clean = key.Trim();
            if (_bindingById.TryGetValue(clean, out var byId)) return byId;
            if (_phraseToBinding.TryGetValue(clean, out var byPhrase)) return byPhrase;

            if (Enum.TryParse<VoiceActionKind>(clean, true, out var kind))
            {
                for (int i = 0; i < _allBindings.Count; i++)
                {
                    if (_allBindings[i] != null && _allBindings[i].ActionKind == kind)
                        return _allBindings[i];
                }
            }
            return null;
        }

        private bool DispatchRapidChain(IReadOnlyList<VoiceActionBinding> chain, float confidence01, string engineSource)
        {
            if (chain == null || chain.Count == 0) return false;

            string chainKey = "chain:" + chain[0].ActionId + ":" + chain.Count;
            if (IsVoiceEngineSource(engineSource))
            {
                if (!TryAcquireArbitration(engineSource, chainKey, confidence01))
                {
                    return false;
                }
                RecordEngineMatchMetric(engineSource);
            }

            int count = Mathf.Min(chain.Count, 5);
            string[] namesVn = new string[count];
            var comboKinds = new List<VoiceActionKind>(count);

            for (int i = 0; i < count; i++)
            {
                var b = chain[i];
                namesVn[i] = !string.IsNullOrEmpty(b.DisplayNameVn) ? b.DisplayNameVn : b.DisplayNameEn;
                b.Proficiency = Mathf.Clamp(b.Proficiency + 4.5f, 0f, 100f);

                if (b.ActionKind == VoiceActionKind.CustomCombo && b.ComboSteps != null && b.ComboSteps.Length > 0)
                {
                    comboKinds.AddRange(b.ComboSteps);
                }
                else if (b.ActionKind != VoiceActionKind.None)
                {
                    comboKinds.Add(b.ActionKind);
                }
            }

            _lastTriggerRealtime = Time.unscaledTime;
            RapidChainTriggerCount++;
            LastRapidChainMoves = namesVn;

            int pct = Mathf.RoundToInt(Mathf.Clamp01(confidence01) * 100f);
            string joined = string.Join(" -> ", namesVn);
            _lastRecognizedText = joined;
            _lastHeardSummary = $"CHUỖI NHANH: {joined} ({pct}% • {engineSource})";
            LastEngineTrace = $"DISPATCH_CHAIN:{engineSource} [{joined}] ({pct}%)";

            ServiceHub.CombatAudio?.PlayVoiceAck(chain[0].ActionId);

            if (ShowcaseModeActive)
            {
                var combined = new VoiceActionBinding
                {
                    ActionId = "rapid_chain_showcase",
                    Category = VoiceCommandCategory.Combo,
                    ActionKind = VoiceActionKind.CustomCombo,
                    DisplayNameVn = joined,
                    DisplayNameEn = "RAPID CHAIN",
                    SpokenPhrase = joined,
                    ComboSteps = comboKinds.ToArray(),
                    Proficiency = 100f,
                    CooldownSeconds = 0.5f,
                    Enabled = true
                };
                CombatEvents.RaiseShowcaseActionRequested(combined);
            }
            else
            {
                // Fire sequential VoiceActionRecognized events so FighterController appends all steps into _tacticalQueue!
                for (int i = 0; i < count; i++)
                {
                    CombatEvents.RaiseVoiceActionRecognized(chain[i].Clone(), confidence01, engineSource);
                }
            }

            CombatEvents.RaiseRapidVoiceChainQueued(namesVn, confidence01);
            OnActionTriggeredLocal?.Invoke(chain[0], confidence01, engineSource);
            OnVoiceStateChanged?.Invoke();
            return true;
        }

        // Legacy 5-slot helpers (keeps existing HUD Voice Deck & verifier scripts 100% intact)
        public bool TriggerSlotManually(int slotIndex, bool bypassCooldown = false)
        {
            if (slotIndex < 0 || slotIndex >= _slotStates.Count) return false;
            string actionId = _slotStates[slotIndex].LinkedActionId;
            if (!_bindingById.TryGetValue(actionId, out var b)) return false;
            return DispatchAction(b, 1.0f, "Deck Hotkey", bypassCooldown, forceShowcase: ShowcaseModeActive);
        }

        public void UpdateSlotPhrase(int slotIndex, string newPhrase)
        {
            if (slotIndex < 0 || slotIndex >= _slotStates.Count) return;
            UpdateBindingPhrase(_slotStates[slotIndex].LinkedActionId, newPhrase);
        }

        public void StartVoiceRecordingForSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slotStates.Count) return;
            StartRecordVoicePrint(_slotStates[slotIndex].LinkedActionId);
        }

        public float GetSlotProficiency01(int slotIndex) =>
            slotIndex >= 0 && slotIndex < _slotStates.Count ? _slotStates[slotIndex].Proficiency01 : 0f;

        public int GetSlotProficiencyPercent(int slotIndex) =>
            slotIndex >= 0 && slotIndex < _slotStates.Count ? Mathf.RoundToInt(_slotStates[slotIndex].ProficiencyPercent) : 0;

        public float GetSlotCooldownNormalized(int slotIndex) =>
            slotIndex >= 0 && slotIndex < _slotStates.Count ? _slotStates[slotIndex].CooldownNormalized : 0f;

        public bool HasRecordedCue(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slotStates.Count) return false;
            return _dtwMatcher.GetSampleCount(_slotStates[slotIndex].LinkedActionId) > 0;
        }

        public string GetSlotPrimaryPhrase(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slotStates.Count) return string.Empty;
            if (_bindingById.TryGetValue(_slotStates[slotIndex].LinkedActionId, out var b)) return b.SpokenPhrase;
            return _slotStates[slotIndex].Slot?.DisplayLabel ?? string.Empty;
        }

        public string GetSlotHotkeyLabel(int slotIndex) =>
            slotIndex >= 0 && slotIndex < _slotStates.Count ? _slotStates[slotIndex].HotkeyLabel : string.Empty;

        public VoiceActionBinding GetBindingById(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return null;
            return _bindingById.TryGetValue(actionId, out var b) ? b : null;
        }

        public List<VoiceActionBinding> GetBindingsByCategory(VoiceCommandCategory category)
        {
            var list = new List<VoiceActionBinding>(8);
            for (int i = 0; i < _allBindings.Count; i++)
            {
                if (_allBindings[i] != null && _allBindings[i].Category == category)
                {
                    list.Add(_allBindings[i]);
                }
            }
            return list;
        }

        public static float GetBondLatencyReductionMs(int bondLevel)
        {
            int clamped = Mathf.Clamp(bondLevel, 1, 50);
            return Mathf.Clamp(clamped * 2.4f, 2.4f, 120f);
        }

        // =====================================================================
        // ACTION DISPATCH (SHOWCASE vs LIVE COMBAT + DUAL EVENT COMPATIBILITY)
        // =====================================================================

        private static bool IsVoiceEngineSource(string engineSource)
        {
            if (string.IsNullOrEmpty(engineSource)) return false;
            return engineSource.IndexOf("DTW", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   engineSource.IndexOf("Speech", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   engineSource.IndexOf("Synthetic", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Wave 11 Unified 320ms Arbitration Gate across Windows KeywordRecognizer and 32-Dim DTW.
        /// Guarantees zero double-firing when both engines recognize the same spoken utterance.
        /// </summary>
        private bool TryAcquireArbitration(string engineSource, string actionKey, float confidence01)
        {
            float elapsed = _streamClock - _lastArbitrationTime;
            if (elapsed >= 0f && elapsed < ArbitrationWindowSeconds)
            {
                ArbitrationSuppressedCount++;
                LastEngineTrace = $"ARB_SUPPRESSED:{engineSource} (blocked by {_lastArbitrationEngine}:{_lastArbitrationActionKey}, dt={elapsed * 1000f:0}ms)";
                return false;
            }

            _lastArbitrationTime = _streamClock;
            _lastArbitrationEngine = engineSource ?? "Voice";
            _lastArbitrationActionKey = actionKey ?? string.Empty;
            _lastArbitrationConfidence = confidence01;

            if (engineSource != null && engineSource.IndexOf("Speech", StringComparison.OrdinalIgnoreCase) >= 0 && _utteranceActive)
            {
                _utteranceConsumedBySpeech = true;
            }
            return true;
        }

        private void RecordEngineMatchMetric(string engineSource)
        {
            if (string.IsNullOrEmpty(engineSource)) return;
            if (engineSource.IndexOf("Speech", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                SpeechMatchesCount++;
            }
            else if (engineSource.IndexOf("DTW", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     engineSource.IndexOf("Synthetic", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                DtwMatchesCount++;
            }
        }

        private bool DispatchAction(
            VoiceActionBinding binding,
            float confidence01,
            string engineSource,
            bool bypassCooldown,
            bool forceShowcase)
        {
            if (binding == null || !binding.Enabled) return false;

            bool fromVoice = IsVoiceEngineSource(engineSource);
            if (fromVoice)
            {
                if (!TryAcquireArbitration(engineSource, binding.ActionId, confidence01))
                {
                    return false; // Unified 320ms Arbitration prevented Engine 1 + Engine 2 double trigger!
                }
                RecordEngineMatchMetric(engineSource);
            }

            if (!bypassCooldown && !forceShowcase &&
                _cooldownByActionId.TryGetValue(binding.ActionId, out float cdRem) && cdRem > 0.01f)
            {
                _lastHeardSummary = $"Đang hồi chiêu [{binding.DisplayNameVn}] ({cdRem:0.0}s)";
                OnVoiceStateChanged?.Invoke();
                return false;
            }

            if (!forceShowcase)
            {
                _cooldownByActionId[binding.ActionId] = binding.CooldownSeconds;
            }

            float xpGain = fromVoice ? 6.5f : 3.5f;
            binding.Proficiency = Mathf.Clamp(binding.Proficiency + xpGain, 0f, 100f);

            int slotIdx = FindComboSlotIndexByActionId(binding.ActionId);
            if (slotIdx >= 0)
            {
                var st = _slotStates[slotIdx];
                st.ProficiencyPercent = binding.Proficiency;
                if (!forceShowcase) st.CooldownRemaining = binding.CooldownSeconds;
                st.TimesExecuted++;
                st.Slot.Confidence = Mathf.Clamp01(confidence01);
                _lastTriggeredSlotIndex = slotIdx;
            }

            _lastRecognizedText = $"{binding.DisplayNameVn} ({binding.SpokenPhrase})";
            _lastTriggerRealtime = Time.unscaledTime;
            int confPct = Mathf.RoundToInt(Mathf.Clamp01(confidence01) * 100f);
            _lastHeardSummary = $"✓ {binding.DisplayNameVn}  ({confPct}% • {engineSource})";
            LastEngineTrace = $"DISPATCH:{engineSource} -> {binding.ActionId} ({confPct}%)";

            ServiceHub.CombatAudio?.PlayVoiceAck(binding.ActionId);

            if (forceShowcase)
            {
                // Guaranteed Hangar 3D Move Showcase (FighterController emits authoritative live ticker steps!)
                CombatEvents.RaiseShowcaseActionRequested(binding.Clone());
            }
            else
            {
                // Live Fight Execution (new categorized event + backwards-compatible combo event)
                CombatEvents.RaiseVoiceActionRecognized(binding.Clone(), confidence01, engineSource);
                if (slotIdx >= 0)
                {
                    CombatEvents.RaiseVoiceCommandRecognized(_slotStates[slotIdx].Slot, binding.SpokenPhrase);
                }
            }

            OnActionTriggeredLocal?.Invoke(binding, confidence01, engineSource);
            OnVoiceStateChanged?.Invoke();
            return true;
        }

        // =====================================================================
        // REAL-TIME PCM AUDIO CAPTURE, VAD, NOISE CALIBRATION & DTW MATCHING
        // =====================================================================

        private void StartMicrophoneCapture()
        {
            if (!_isMicAvailable || string.IsNullOrEmpty(_activeMicDevice)) return;

            try
            {
                if (Microphone.IsRecording(_activeMicDevice))
                {
                    Microphone.End(_activeMicDevice);
                }
                _micClip = Microphone.Start(_activeMicDevice, true, MicClipSeconds, MicSampleRate);
                _lastMicSamplePos = 0;
                _hpfPrevInput = 0f;
                _hpfPrevOutput = 0f;
            }
            catch (Exception ex)
            {
                _isMicAvailable = false;
                _micClip = null;
                _lastDiagnosticMessage = $"Lỗi mở Micro: {ex.Message}";
            }
        }

        private void StopMicrophoneCapture()
        {
            try
            {
                if (!string.IsNullOrEmpty(_activeMicDevice) && Microphone.IsRecording(_activeMicDevice))
                {
                    Microphone.End(_activeMicDevice);
                }
            }
            catch (Exception)
            {
                // Safe teardown
            }
            _micClip = null;
            _lastMicSamplePos = 0;
        }

        private void ProcessIncomingMicrophoneAudio(float dt)
        {
            if (!_isListening || !_isMicAvailable || _micClip == null || string.IsNullOrEmpty(_activeMicDevice))
            {
                _smoothedMicLevel = Mathf.MoveTowards(_smoothedMicLevel, 0f, dt * 4f);
                _micLevel01 = _smoothedMicLevel;
                _micDb = -60f;
                return;
            }

            int currentPos;
            try
            {
                currentPos = Microphone.GetPosition(_activeMicDevice);
            }
            catch (Exception)
            {
                return;
            }

            if (currentPos <= 0 || currentPos == _lastMicSamplePos) return;

            int clipLen = _micClip.samples;
            if (clipLen <= 0) return;

            int delta = currentPos - _lastMicSamplePos;
            if (delta < 0) delta += clipLen;
            if (delta <= 0) return;

            // Clamp runaway delta if Editor paused
            if (delta > _pcmChunkBuffer.Length)
            {
                _lastMicSamplePos = (currentPos - _pcmChunkBuffer.Length + clipLen) % clipLen;
                delta = _pcmChunkBuffer.Length;
            }

            ReadCircularClipSamples(_micClip, _lastMicSamplePos, delta, _pcmChunkBuffer);
            _lastMicSamplePos = currentPos;

            // Wave 20 — 0-GC 85Hz 1-pole High-Pass + DC-blocker removes 50/60Hz laptop electrical hum before VAD/DTW!
            ApplyMicHighPassFilter(_pcmChunkBuffer, delta);

            double sumSq = 0.0;
            for (int i = 0; i < delta; i++)
            {
                float s = _pcmChunkBuffer[i];
                sumSq += s * s;
            }
            float rawRms = Mathf.Sqrt((float)(sumSq / delta));
            float level01 = Mathf.Clamp01(rawRms * 5.2f);
            _smoothedMicLevel = Mathf.Lerp(_smoothedMicLevel, level01, Mathf.Clamp01(dt * 20f));
            _micLevel01 = _smoothedMicLevel;
            _micDb = rawRms > 1e-5f ? Mathf.Clamp(20f * Mathf.Log10(rawRms), -60f, 0f) : -60f;

            if (_isCalibratingNoise)
            {
                StepNoiseCalibration(level01, dt);
                return;
            }

            if (_isRecordingSample)
            {
                StepVoicePrintRecording(_pcmChunkBuffer, delta, level01, dt);
                return;
            }

            StepLiveDtwListening(_pcmChunkBuffer, delta, level01, dt, "DTW VoicePrint", bypassCooldown: false, forceEvaluateWithoutTemplates: false);
        }

        private void ApplyMicHighPassFilter(float[] buffer, int count)
        {
            float prevIn = _hpfPrevInput;
            float prevOut = _hpfPrevOutput;
            for (int i = 0; i < count; i++)
            {
                float x = buffer[i];
                float y = MicHighPassAlpha * (prevOut + x - prevIn);
                prevIn = x;
                prevOut = y;
                buffer[i] = y;
            }
            _hpfPrevInput = prevIn;
            _hpfPrevOutput = prevOut;
        }

        private static void ReadCircularClipSamples(AudioClip clip, int startPos, int count, float[] dest)
        {
            int clipLen = clip.samples;
            if (startPos + count <= clipLen)
            {
                float[] tmp = new float[count];
                clip.GetData(tmp, startPos);
                Array.Copy(tmp, 0, dest, 0, count);
            }
            else
            {
                int firstLen = clipLen - startPos;
                int secondLen = count - firstLen;
                float[] partA = new float[firstLen];
                float[] partB = new float[secondLen];
                clip.GetData(partA, startPos);
                clip.GetData(partB, 0);
                Array.Copy(partA, 0, dest, 0, firstLen);
                Array.Copy(partB, 0, dest, firstLen, secondLen);
            }
        }

        private void StepNoiseCalibration(float level01, float dt)
        {
            _calibrationElapsed += dt;
            _calibrationRmsSum += level01;
            _calibrationFrameCount++;
            if (level01 > _calibrationPeak) _calibrationPeak = level01;

            if (_calibrationElapsed >= 1.5f)
            {
                _isCalibratingNoise = false;
                float avg = _calibrationFrameCount > 0 ? _calibrationRmsSum / _calibrationFrameCount : 0.015f;
                _noiseFloor01 = Mathf.Clamp(avg, 0.004f, 0.25f);
                voiceThreshold01 = Mathf.Clamp(Mathf.Max(avg * 2.4f + 0.024f, _calibrationPeak * 1.25f + 0.015f), 0.032f, 0.38f);
                SaveProfileToDisk();
                _lastDiagnosticMessage = $"Đã đo tạp âm nền ({avg * 100f:0}%) -> Ngưỡng giọng tự động: {voiceThreshold01 * 100f:0}%";
                OnVoiceStateChanged?.Invoke();
            }
        }

        private void StepVoicePrintRecording(float[] pcmChunk, int count, float level01, float dt)
        {
            _recordingElapsed += dt;

            int copyLen = Mathf.Min(count, MaxUtteranceSamples - _recordPcmCount);
            if (copyLen > 0)
            {
                Array.Copy(pcmChunk, 0, _recordPcmBuffer, _recordPcmCount, copyLen);
                _recordPcmCount += copyLen;
            }

            if (level01 >= voiceThreshold01 * 0.85f)
            {
                _recordingSawSpeech = true;
                _recordingSilenceTail = 0f;
            }
            else if (_recordingSawSpeech)
            {
                _recordingSilenceTail += dt;
            }

            bool enoughSilenceAfterSpeech = _recordingSawSpeech && _recordingElapsed >= 0.45f && _recordingSilenceTail >= 0.30f;
            if (_recordingElapsed >= maxRecordDuration || _recordPcmCount >= MaxUtteranceSamples || enoughSilenceAfterSpeech)
            {
                FinalizeVoicePrintRecording();
            }
        }

        private void FinalizeVoicePrintRecording()
        {
            string targetId = _recordingActionId;
            _isRecordingSample = false;
            _recordingActionId = string.Empty;

            if (!string.IsNullOrEmpty(targetId) && _bindingById.TryGetValue(targetId, out var binding))
            {
                float noiseRms = Mathf.Max(0.003f, _noiseFloor01 / 5.2f);
                var sample = _dtwMatcher.ExtractVoicePrint(_recordPcmBuffer, _recordPcmCount, noiseRms);
                if (sample != null)
                {
                    int newCount = _dtwMatcher.AddSample(targetId, sample);
                    binding.RecordedSampleCount = newCount;
                    SaveProfileToDisk();
                    _lastDiagnosticMessage = $"✓ Đã lưu mẫu giọng #{newCount}/3 cho [{binding.DisplayNameVn}] ({sample.DurationSeconds:0.00}s)!";
                    _lastHeardSummary = $"Mẫu mới: {binding.DisplayNameVn} ({sample.FrameCount} khung Mel)";
                    ServiceHub.CombatAudio?.PlayVoiceAck(targetId);
                }
                else
                {
                    _lastDiagnosticMessage = $"⚠ Chưa nghe rõ giọng khi ghi [{binding.DisplayNameVn}] — hãy nói to hơn hoặc hạ Ngưỡng Micro!";
                }
            }

            _recordPcmCount = 0;
            OnVoiceStateChanged?.Invoke();
        }

        private void ClearPreRollRing()
        {
            Array.Clear(_preRollRing, 0, _preRollRing.Length);
            _preRollWritePos = 0;
            _preRollFilled = 0;
        }

        private void PushPreRoll(float[] pcmChunk, int count)
        {
            if (pcmChunk == null || count <= 0) return;
            for (int i = 0; i < count; i++)
            {
                _preRollRing[_preRollWritePos] = pcmChunk[i];
                _preRollWritePos++;
                if (_preRollWritePos >= PreRollSamples) _preRollWritePos = 0;
                if (_preRollFilled < PreRollSamples) _preRollFilled++;
            }
        }

        private void PrependPreRollToUtterance()
        {
            if (_preRollFilled <= 0) return;
            int count = Mathf.Min(_preRollFilled, MaxUtteranceSamples - _utterancePcmCount);
            if (count <= 0) return;

            int start = (_preRollWritePos - count + PreRollSamples) % PreRollSamples;
            int firstPart = Mathf.Min(count, PreRollSamples - start);
            Array.Copy(_preRollRing, start, _utterancePcmBuffer, _utterancePcmCount, firstPart);
            int remaining = count - firstPart;
            if (remaining > 0)
            {
                Array.Copy(_preRollRing, 0, _utterancePcmBuffer, _utterancePcmCount + firstPart, remaining);
            }
            _utterancePcmCount += count;
            PreRollActiveCount++;
        }

        private bool StepLiveDtwListening(
            float[] pcmChunk,
            int count,
            float level01,
            float dt,
            string sourceLabel,
            bool bypassCooldown,
            bool forceEvaluateWithoutTemplates)
        {
            if (!forceEvaluateWithoutTemplates && _dtwMatcher.TotalSampleCount <= 0)
            {
                PushPreRoll(pcmChunk, count);
                return false;
            }

            float commitSilence = rapidChainMode ? 0.14f : 0.22f;

            if (!_utteranceActive)
            {
                if (level01 >= voiceThreshold01)
                {
                    _utteranceActive = true;
                    _utteranceElapsed = dt;
                    _utteranceSilenceTail = 0f;
                    _utterancePcmCount = 0;
                    _utteranceConsumedBySpeech = false;
                    // Wave 11 120ms Pre-Roll Ring Buffer: preserves sharp initial consonants ("Đ-", "J-", "K-", "M-")!
                    PrependPreRollToUtterance();
                    AppendUtterancePcm(pcmChunk, count);
                }
                else
                {
                    PushPreRoll(pcmChunk, count);
                }
                return false;
            }

            _utteranceElapsed += dt;
            AppendUtterancePcm(pcmChunk, count);

            if (level01 < voiceThreshold01 * 0.62f)
            {
                _utteranceSilenceTail += dt;
            }
            else
            {
                _utteranceSilenceTail = 0f;
            }

            if (_utteranceSilenceTail >= commitSilence || _utteranceElapsed >= 2.05f || _utterancePcmCount >= MaxUtteranceSamples)
            {
                _utteranceActive = false;
                bool dispatched = EvaluateLiveDtwUtterance(sourceLabel, bypassCooldown);
                _utterancePcmCount = 0;
                _utteranceConsumedBySpeech = false;
                return dispatched;
            }

            return false;
        }

        private void AppendUtterancePcm(float[] pcmChunk, int count)
        {
            int copyLen = Mathf.Min(count, MaxUtteranceSamples - _utterancePcmCount);
            if (copyLen > 0)
            {
                Array.Copy(pcmChunk, 0, _utterancePcmBuffer, _utterancePcmCount, copyLen);
                _utterancePcmCount += copyLen;
            }
        }

        private bool EvaluateLiveDtwUtterance(string sourceLabel, bool bypassCooldown)
        {
            if (_utterancePcmCount < VoicePrintDtwMatcher.FftSize * 2) return false;

            float noiseRms = Mathf.Max(0.003f, _noiseFloor01 / 5.2f);

            // Step 1: Wave 11 Anti-Click & Broadband Noise Gate (checks duration, SNR, ZCR & Spectral Flatness)
            var fullQuality = _dtwMatcher.AnalyzeSignalQuality(
                _utterancePcmBuffer, _utterancePcmCount, noiseRms,
                minDurationSec: 0.105f, maxDurationSec: 2.15f);

            if (!fullQuality.IsValidSpeech)
            {
                NoiseRejectedCount++;
                LastEngineTrace = $"NOISE_REJECT:{fullQuality.RejectReason}";
                _lastHeardSummary = $"Lọc nhiễu: {fullQuality.RejectReason}";
                OnVoiceStateChanged?.Invoke();
                return false;
            }

            // If Windows KeywordRecognizer already consumed this exact acoustic burst, suppress DTW cleanly!
            if (_utteranceConsumedBySpeech)
            {
                ArbitrationSuppressedCount++;
                LastEngineTrace = "ARB_SUPPRESSED:DTW (utterance already consumed by WinSpeech)";
                return false;
            }

            if (_dtwMatcher.TotalSampleCount <= 0) return false;

            // Step 2: Wave 11 75ms Micro-Pause Rapid Token Splitting ("Một - Hai - Móc!" in one breath)
            var segments = SplitUtteranceByMicroPauses(_utterancePcmBuffer, _utterancePcmCount, noiseRms);
            if (segments != null && segments.Count >= 2)
            {
                var matchedChain = new List<VoiceActionBinding>(segments.Count);
                float confSum = 0f;
                for (int s = 0; s < segments.Count && matchedChain.Count < 5; s++)
                {
                    int start = segments[s].x;
                    int len = segments[s].y;
                    if (len < VoicePrintDtwMatcher.FftSize * 2) continue;

                    float[] slice = new float[len];
                    Array.Copy(_utterancePcmBuffer, start, slice, 0, len);

                    var segQuality = _dtwMatcher.AnalyzeSignalQuality(slice, len, noiseRms, minDurationSec: 0.095f, maxDurationSec: 1.48f);
                    if (!segQuality.IsValidSpeech) continue;

                    var tokenSample = _dtwMatcher.ExtractVoicePrint(slice, len, noiseRms);
                    if (tokenSample == null) continue;

                    var tokenMatch = _dtwMatcher.MatchUtterance(tokenSample, dtwMinConfidence01 * 0.90f);
                    if (tokenMatch.Matched && !string.IsNullOrEmpty(tokenMatch.ActionId) &&
                        _bindingById.TryGetValue(tokenMatch.ActionId, out var binding))
                    {
                        matchedChain.Add(binding);
                        confSum += tokenMatch.Confidence01;
                    }
                }

                if (matchedChain.Count >= 2)
                {
                    return DispatchRapidChain(matchedChain, confSum / matchedChain.Count, "DTW Rapid Stream");
                }
            }

            // Step 3: Enforce strict <= 1.48s duration cap on unbroken single utterances (blocks table bumps / hums)
            if (fullQuality.ActiveDurationSeconds > 1.48f)
            {
                NoiseRejectedCount++;
                LastEngineTrace = $"NOISE_REJECT:Single burst too long ({fullQuality.ActiveDurationSeconds:0.00}s)";
                _lastHeardSummary = $"Lọc nhiễu: Âm kéo dài bất thường ({fullQuality.ActiveDurationSeconds:0.00}s)";
                OnVoiceStateChanged?.Invoke();
                return false;
            }

            // Step 4: 32-Dim DTW Match (16 Log-Mel + 16 Delta, +/-45% speed tolerance, Z-score + Margin gate)
            var liveSample = _dtwMatcher.ExtractVoicePrint(_utterancePcmBuffer, _utterancePcmCount, noiseRms);
            if (liveSample == null) return false;

            var match = _dtwMatcher.MatchUtterance(liveSample, dtwMinConfidence01);
            if (match.Matched && !string.IsNullOrEmpty(match.ActionId) && _bindingById.TryGetValue(match.ActionId, out var singleBinding))
            {
                string src = string.IsNullOrEmpty(sourceLabel) ? "DTW VoicePrint" : sourceLabel;
                return DispatchAction(singleBinding, match.Confidence01, src, bypassCooldown: bypassCooldown, forceShowcase: ShowcaseModeActive);
            }

            if (!string.IsNullOrEmpty(match.ActionId) && _bindingById.TryGetValue(match.ActionId, out var nearest))
            {
                int pct = Mathf.RoundToInt(match.Confidence01 * 100f);
                LastEngineTrace = $"DTW_MISS:{nearest.ActionId} ({pct}%, {match.RejectionReason})";
                _lastHeardSummary = $"Chưa đủ khớp ({pct}% • {match.RejectionReason}) — gần nhất: {nearest.DisplayNameVn}";
                OnVoiceStateChanged?.Invoke();
            }
            return false;
        }

        /// <summary>
        /// Wave 11 75ms Micro-Pause Rapid Splitter: splits a multi-word spoken breath into individual PCM tokens
        /// whenever RMS dips below the micro-pause threshold for >= 75ms (4x16ms) between >= 96ms spoken bursts.
        /// </summary>
        private static List<Vector2Int> SplitUtteranceByMicroPauses(float[] pcm, int count, float noiseRms)
        {
            const int hop = 256; // 16ms @ 16kHz
            int frames = count / hop;
            if (frames < 15) return null; // Too short (< ~240ms) to contain 2 rapid tokens + 75ms micro-pause

            float[] rms = new float[frames];
            float peak = 0f;
            for (int f = 0; f < frames; f++)
            {
                int off = f * hop;
                double sq = 0.0;
                for (int i = 0; i < hop; i++)
                {
                    float v = pcm[off + i];
                    sq += v * v;
                }
                float r = Mathf.Sqrt((float)(sq / hop));
                rms[f] = r;
                if (r > peak) peak = r;
            }

            float dipThresh = Mathf.Max(noiseRms * 1.45f, peak * 0.14f);
            const int minPauseFrames = 4;  // 4 * 16ms ~ 64-75ms rapid micro-pause
            const int minTokenFrames = 6;  // 6 * 16ms = 96ms rapid syllable burst

            var ranges = new List<Vector2Int>(5);
            bool inToken = false;
            int tokenStart = 0;
            int lowRun = 0;

            for (int f = 0; f < frames; f++)
            {
                bool active = rms[f] >= dipThresh;
                if (!inToken)
                {
                    if (active)
                    {
                        inToken = true;
                        tokenStart = f;
                        lowRun = 0;
                    }
                }
                else
                {
                    if (!active)
                    {
                        lowRun++;
                        if (lowRun >= minPauseFrames)
                        {
                            int tokenEnd = f - lowRun;
                            if (tokenEnd - tokenStart + 1 >= minTokenFrames)
                            {
                                int s0 = Mathf.Max(0, (tokenStart - 1) * hop);
                                int s1 = Mathf.Min(count, (tokenEnd + 2) * hop);
                                ranges.Add(new Vector2Int(s0, s1 - s0));
                            }
                            inToken = false;
                            lowRun = 0;
                        }
                    }
                    else
                    {
                        lowRun = 0;
                    }
                }
            }

            if (inToken)
            {
                int tokenEnd = frames - 1 - lowRun;
                if (tokenEnd - tokenStart + 1 >= minTokenFrames)
                {
                    int s0 = Mathf.Max(0, (tokenStart - 1) * hop);
                    int s1 = Mathf.Min(count, (tokenEnd + 2) * hop);
                    ranges.Add(new Vector2Int(s0, s1 - s0));
                }
            }

            return ranges.Count >= 2 ? ranges : null;
        }

        // =====================================================================
        // ENGINE 2: WINDOWS OFFLINE KEYWORD RECOGNIZER
        // =====================================================================

        private void StartWindowsKeywordRecognizer()
        {
            _keywordEngineActive = false;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                if (!PhraseRecognitionSystem.isSupported) return;

                var keywordSet = new HashSet<string>(_phraseToBinding.Keys, StringComparer.OrdinalIgnoreCase);
                foreach (var cp in _compoundPhraseToActionIds.Keys)
                {
                    keywordSet.Add(cp);
                }
                if (keywordSet.Count == 0) return;

                var keywords = new List<string>(keywordSet);
                _keywordRecognizer = new KeywordRecognizer(keywords.ToArray(), ConfidenceLevel.Low);
                _keywordRecognizer.OnPhraseRecognized += HandleWindowsPhraseRecognized;
                _keywordRecognizer.Start();
                _keywordEngineActive = _keywordRecognizer.IsRunning;
            }
            catch (Exception)
            {
                StopWindowsKeywordRecognizer();
            }
#endif
        }

        private void StopWindowsKeywordRecognizer()
        {
            _keywordEngineActive = false;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (_keywordRecognizer != null)
            {
                try
                {
                    _keywordRecognizer.OnPhraseRecognized -= HandleWindowsPhraseRecognized;
                    if (_keywordRecognizer.IsRunning) _keywordRecognizer.Stop();
                    _keywordRecognizer.Dispose();
                }
                catch (Exception)
                {
                    // Safe teardown
                }
                _keywordRecognizer = null;
            }
#endif
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private void HandleWindowsPhraseRecognized(PhraseRecognizedEventArgs args)
        {
            if (!_isListening || _isRecordingSample || _isCalibratingNoise) return;
            if (string.IsNullOrWhiteSpace(args.text)) return;

            string key = args.text.Trim();
            float conf = args.confidence == ConfidenceLevel.High ? 0.96f
                : args.confidence == ConfidenceLevel.Medium ? 0.85f : 0.74f;

            HandleWindowsPhraseRecognizedCore(key, conf, bypassCooldown: false);
        }
#endif

        private bool HandleWindowsPhraseRecognizedCore(string key, float conf, bool bypassCooldown)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;

            if (_compoundPhraseToActionIds.TryGetValue(key, out var compoundIds))
            {
                return DispatchCompoundIds(compoundIds, conf, "WinSpeech Rapid", bypassCooldown);
            }

            if (_phraseToBinding.TryGetValue(key, out var binding))
            {
                return DispatchAction(binding, conf, "Windows Speech", bypassCooldown: bypassCooldown, forceShowcase: ShowcaseModeActive);
            }

            return false;
        }

        // =====================================================================
        // JSON PROFILE PERSISTENCE
        // =====================================================================

        private void SaveProfileToDisk()
        {
            var data = new VoiceProfileDiskData
            {
                PreferredMicName = _activeMicDevice ?? string.Empty,
                VoiceThreshold01 = voiceThreshold01,
                NoiseFloor01 = _noiseFloor01,
                RapidChainMode = rapidChainMode
            };

            for (int i = 0; i < _allBindings.Count; i++)
            {
                var b = _allBindings[i];
                if (b == null) continue;

                int[] stepsInt = null;
                if (b.ComboSteps != null && b.ComboSteps.Length > 0)
                {
                    stepsInt = new int[b.ComboSteps.Length];
                    for (int s = 0; s < b.ComboSteps.Length; s++) stepsInt[s] = (int)b.ComboSteps[s];
                }

                var rec = new SavedVoiceActionRecord
                {
                    ActionId = b.ActionId,
                    SpokenPhrase = b.SpokenPhrase,
                    ComboSteps = stepsInt,
                    Samples = _dtwMatcher.GetSamples(b.ActionId) ?? new List<VoicePrintSample>()
                };
                data.Actions.Add(rec);
            }

            VoicePrintDtwMatcher.SaveProfileToDisk(data, out _);
        }

        private void LoadProfileFromDisk()
        {
            var data = VoicePrintDtwMatcher.LoadProfileFromDisk();
            if (data == null) return;

            if (!string.IsNullOrEmpty(data.PreferredMicName))
            {
                _activeMicDevice = data.PreferredMicName;
            }
            voiceThreshold01 = Mathf.Clamp(data.VoiceThreshold01, 0.015f, 0.50f);
            _noiseFloor01 = Mathf.Clamp(data.NoiseFloor01, 0.004f, 0.25f);
            rapidChainMode = data.Version >= 4 ? data.RapidChainMode : true;

            if (data.Actions == null) return;
            for (int i = 0; i < data.Actions.Count; i++)
            {
                var rec = data.Actions[i];
                if (rec == null || string.IsNullOrEmpty(rec.ActionId)) continue;
                if (!_bindingById.TryGetValue(rec.ActionId, out var b)) continue;

                if (!string.IsNullOrWhiteSpace(rec.SpokenPhrase))
                {
                    b.SpokenPhrase = rec.SpokenPhrase.Trim();
                }

                if (b.Category == VoiceCommandCategory.Combo && rec.ComboSteps != null && rec.ComboSteps.Length > 0)
                {
                    var steps = new VoiceActionKind[rec.ComboSteps.Length];
                    for (int s = 0; s < rec.ComboSteps.Length; s++)
                    {
                        steps[s] = (VoiceActionKind)rec.ComboSteps[s];
                    }
                    b.ComboSteps = steps;
                }

                if (rec.Samples != null && rec.Samples.Count > 0)
                {
                    _dtwMatcher.SetSamples(b.ActionId, rec.Samples);
                    b.RecordedSampleCount = _dtwMatcher.GetSampleCount(b.ActionId);
                }
            }
        }

        // =====================================================================
        // HELPERS & HOTKEYS
        // =====================================================================

        private bool UpdateCooldowns(float dt)
        {
            bool changed = false;
            for (int i = 0; i < _allBindings.Count; i++)
            {
                string id = _allBindings[i].ActionId;
                if (_cooldownByActionId.TryGetValue(id, out float rem) && rem > 0f)
                {
                    _cooldownByActionId[id] = Mathf.Max(0f, rem - dt);
                    changed = true;
                }
            }

            for (int i = 0; i < _slotStates.Count; i++)
            {
                if (_slotStates[i].CooldownRemaining > 0f)
                {
                    _slotStates[i].CooldownRemaining = Mathf.Max(0f, _slotStates[i].CooldownRemaining - dt);
                    changed = true;
                }
            }
            return changed;
        }

        private int FindComboSlotIndexByActionId(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return -1;
            for (int i = 0; i < _slotStates.Count; i++)
            {
                if (string.Equals(_slotStates[i].LinkedActionId, actionId, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        private void SyncLegacySlotPhrase(string actionId, string cleanPhrase)
        {
            int idx = FindComboSlotIndexByActionId(actionId);
            if (idx < 0) return;
            var slot = _slotStates[idx].Slot;
            var list = new List<string> { cleanPhrase };
            if (slot.TriggerPhrases != null)
            {
                for (int i = 0; i < slot.TriggerPhrases.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(slot.TriggerPhrases[i]) &&
                        !string.Equals(slot.TriggerPhrases[i].Trim(), cleanPhrase, StringComparison.OrdinalIgnoreCase))
                    {
                        list.Add(slot.TriggerPhrases[i].Trim());
                    }
                }
            }
            slot.TriggerPhrases = list.ToArray();
        }

        private void HandleHotkeys()
        {
            if (IsTypingInUiInputField()) return;

            if (WasKeyPressed(KeyCode.Alpha6, UnityEngine.InputSystem.Key.Digit6))
                TriggerSlotManually(0, false);
            else if (WasKeyPressed(KeyCode.Alpha7, UnityEngine.InputSystem.Key.Digit7))
                TriggerSlotManually(1, false);
            else if (WasKeyPressed(KeyCode.Alpha8, UnityEngine.InputSystem.Key.Digit8))
                TriggerSlotManually(2, false);
            else if (WasKeyPressed(KeyCode.Alpha9, UnityEngine.InputSystem.Key.Digit9))
                TriggerSlotManually(3, false);
            else if (WasKeyPressed(KeyCode.Alpha0, UnityEngine.InputSystem.Key.Digit0))
                TriggerSlotManually(4, false);
            else if (WasKeyPressed(KeyCode.V, UnityEngine.InputSystem.Key.V))
                ToggleVoiceListening(!_isListening);
        }

        private static bool IsTypingInUiInputField()
        {
            var es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null) return false;
            return es.currentSelectedGameObject.GetComponent<UnityEngine.UI.InputField>() != null ||
                   es.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>() != null;
        }

        private static bool WasKeyPressed(KeyCode legacyKey, UnityEngine.InputSystem.Key inputSystemKey)
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null) return kb[inputSystemKey].wasPressedThisFrame;
            return Input.GetKeyDown(legacyKey);
        }

        private void UpdateDiagnosticMessage()
        {
            if (!_isListening)
            {
                _lastDiagnosticMessage = "Micro TẮT — Nhấn [V] để bật nghe hoặc bấm ▶ Xem chiêu";
                return;
            }

            int totalPrints = _dtwMatcher.TotalSampleCount;
            string micName = string.IsNullOrEmpty(_activeMicDevice) ? "Không có Micro" : _activeMicDevice;
            if (micName.Length > 26) micName = micName.Substring(0, 26) + "...";

            if (_isMicAvailable && _keywordEngineActive)
            {
                _lastDiagnosticMessage = $"SẴN SÀNG (DTW {totalPrints} mẫu + WinSpeech) • {micName}";
            }
            else if (_isMicAvailable)
            {
                _lastDiagnosticMessage = totalPrints > 0
                    ? $"DTW Tiếng Việt SẴN SÀNG ({totalPrints} mẫu) • {micName}"
                    : $"Micro SẴN SÀNG ({micName}) — Bấm [Ghi giọng] để dạy Tiếng Việt!";
            }
            else
            {
                _lastDiagnosticMessage = "Không phát hiện Micro — Dùng Phím 6–0 hoặc bấm ▶ Xem chiêu";
            }
        }
    }
}

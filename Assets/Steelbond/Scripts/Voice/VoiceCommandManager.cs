using System;
using System.Collections.Generic;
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
    /// Dual-Engine 100% Offline Voice Control & Studio Service for STEELBOND:
    /// - Engine 1: Language-independent 16-Band Log-Mel Spectrogram + DTW Voice Print Matcher
    ///   (works offline with Vietnamese, English, or any custom coach shout, up to 3 samples/action, JSON persisted).
    /// - Engine 2: Windows Offline KeywordRecognizer (ConfidenceLevel.Low) running in parallel.
    /// Implements both IVoiceCommandSystem (backwards-compatible 5-slot HUD deck) and IVoiceStudioService (24-action 4-tab studio).
    /// </summary>
    public class VoiceCommandManager : MonoBehaviour, IVoiceCommandSystem, IVoiceStudioService
    {
        public const int SlotCount = 5;
        private const int MicSampleRate = VoicePrintDtwMatcher.SampleRate;
        private const int MicClipSeconds = 3;
        private const int MaxUtteranceSamples = MicSampleRate * 22 / 10; // 2.2s

        [Header("Voice Engine Settings")]
        [SerializeField] private bool autoStartListening = true;
        [SerializeField] private bool enableKeyboardHotkeys = true;
        [SerializeField, Range(0.01f, 0.50f)] private float voiceThreshold01 = 0.065f;
        [SerializeField, Range(0.35f, 0.90f)] private float dtwMinConfidence01 = 0.54f;
        [SerializeField] private float maxRecordDuration = 2.1f;

        private readonly List<VoiceActionBinding> _allBindings = new List<VoiceActionBinding>(24);
        private readonly Dictionary<string, VoiceActionBinding> _bindingById =
            new Dictionary<string, VoiceActionBinding>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, VoiceActionBinding> _phraseToBinding =
            new Dictionary<string, VoiceActionBinding>(StringComparer.OrdinalIgnoreCase);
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

        // Reusable PCM scratch buffers
        private readonly float[] _pcmChunkBuffer = new float[MicSampleRate / 4]; // 0.25s max per frame
        private readonly float[] _recordPcmBuffer = new float[MaxUtteranceSamples];
        private int _recordPcmCount;
        private readonly float[] _utterancePcmBuffer = new float[MaxUtteranceSamples];
        private int _utterancePcmCount;

        // Live meter & noise floor calibration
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

        private void Awake()
        {
            InitializeAllDefaultBindings();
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

        private bool DispatchAction(
            VoiceActionBinding binding,
            float confidence01,
            string engineSource,
            bool bypassCooldown,
            bool forceShowcase)
        {
            if (binding == null || !binding.Enabled) return false;

            bool fromVoice = engineSource.Contains("DTW") || engineSource.Contains("Speech");
            if (fromVoice && Time.unscaledTime - _lastTriggerRealtime < 0.50f)
            {
                return false; // Prevent Engine 1 + Engine 2 double trigger on same utterance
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

            ServiceHub.CombatAudio?.PlayVoiceAck(binding.ActionId);

            if (forceShowcase)
            {
                // Guaranteed Hangar 3D Move Showcase!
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

            StepLiveDtwListening(_pcmChunkBuffer, delta, level01, dt);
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

        private void StepLiveDtwListening(float[] pcmChunk, int count, float level01, float dt)
        {
            if (_dtwMatcher.TotalSampleCount <= 0) return;

            if (!_utteranceActive)
            {
                if (level01 >= voiceThreshold01)
                {
                    _utteranceActive = true;
                    _utteranceElapsed = 0f;
                    _utteranceSilenceTail = 0f;
                    _utterancePcmCount = 0;
                    AppendUtterancePcm(pcmChunk, count);
                }
            }
            else
            {
                _utteranceElapsed += dt;
                AppendUtterancePcm(pcmChunk, count);

                if (level01 < voiceThreshold01 * 0.65f)
                {
                    _utteranceSilenceTail += dt;
                }
                else
                {
                    _utteranceSilenceTail = 0f;
                }

                if (_utteranceSilenceTail >= 0.24f || _utteranceElapsed >= 1.85f || _utterancePcmCount >= MaxUtteranceSamples)
                {
                    _utteranceActive = false;
                    EvaluateLiveDtwUtterance();
                    _utterancePcmCount = 0;
                }
            }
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

        private void EvaluateLiveDtwUtterance()
        {
            if (_utterancePcmCount < VoicePrintDtwMatcher.FftSize * 3) return;
            if (Time.unscaledTime - _lastTriggerRealtime < 0.45f) return;

            float noiseRms = Mathf.Max(0.003f, _noiseFloor01 / 5.2f);
            var liveSample = _dtwMatcher.ExtractVoicePrint(_utterancePcmBuffer, _utterancePcmCount, noiseRms);
            if (liveSample == null) return;

            var match = _dtwMatcher.MatchUtterance(liveSample, dtwMinConfidence01);
            if (match.Matched && !string.IsNullOrEmpty(match.ActionId) && _bindingById.TryGetValue(match.ActionId, out var binding))
            {
                DispatchAction(binding, match.Confidence01, "DTW VoicePrint", bypassCooldown: false, forceShowcase: ShowcaseModeActive);
            }
            else if (!string.IsNullOrEmpty(match.ActionId) && _bindingById.TryGetValue(match.ActionId, out var nearest))
            {
                int pct = Mathf.RoundToInt(match.Confidence01 * 100f);
                _lastHeardSummary = $"Chưa đủ khớp ({pct}% < {Mathf.RoundToInt(dtwMinConfidence01 * 100f)}%) — gần nhất: {nearest.DisplayNameVn}";
                OnVoiceStateChanged?.Invoke();
            }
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

                var keywords = new List<string>(_phraseToBinding.Keys);
                if (keywords.Count == 0) return;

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

            if (_phraseToBinding.TryGetValue(args.text.Trim(), out var binding))
            {
                float conf = args.confidence == ConfidenceLevel.High ? 0.96f
                    : args.confidence == ConfidenceLevel.Medium ? 0.85f : 0.74f;
                DispatchAction(binding, conf, "Windows Speech", bypassCooldown: false, forceShowcase: ShowcaseModeActive);
            }
        }
#endif

        // =====================================================================
        // JSON PROFILE PERSISTENCE
        // =====================================================================

        private void SaveProfileToDisk()
        {
            var data = new VoiceProfileDiskData
            {
                PreferredMicName = _activeMicDevice ?? string.Empty,
                VoiceThreshold01 = voiceThreshold01,
                NoiseFloor01 = _noiseFloor01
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

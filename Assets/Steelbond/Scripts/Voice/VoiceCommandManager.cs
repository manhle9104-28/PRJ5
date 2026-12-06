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
    public class VoiceAcousticSignature
    {
        public bool HasSample;
        public float DurationSeconds;
        public float PeakRms;
        public float AverageRms;
        public float[] EnergyEnvelope = new float[8];
    }

    [Serializable]
    public class VoiceSlotRuntimeState
    {
        public int SlotIndex;
        public string HotkeyLabel;
        public VoiceCommandSlot Slot;
        [Range(0f, 100f)] public float ProficiencyPercent = 15f;
        public float CooldownRemaining;
        public int TimesExecuted;
        public VoiceAcousticSignature AcousticSignature = new VoiceAcousticSignature();

        public float Proficiency01 => Mathf.Clamp01(ProficiencyPercent / 100f);
        public float CooldownNormalized =>
            (Slot != null && Slot.CooldownSeconds > 0.01f)
                ? Mathf.Clamp01(CooldownRemaining / Slot.CooldownSeconds)
                : 0f;
        public bool IsOnCooldown => CooldownRemaining > 0.01f;
    }

    public class VoiceCommandManager : MonoBehaviour, IVoiceCommandSystem
    {
        public const int SlotCount = 5;

        [Header("Voice Settings")]
        [SerializeField] private bool autoStartListening = true;
        [SerializeField] private bool enableKeyboardHotkeys = true;
        [SerializeField] private float micVoiceThreshold = 0.075f;
        [SerializeField] private float acousticMatchThreshold = 0.74f;
        [SerializeField] private float maxRecordDuration = 2.0f;

        private readonly List<VoiceCommandSlot> _registeredCommands = new List<VoiceCommandSlot>(SlotCount);
        private readonly List<VoiceSlotRuntimeState> _slotStates = new List<VoiceSlotRuntimeState>(SlotCount);
        private readonly Dictionary<string, int> _phraseToSlotIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private KeywordRecognizer _keywordRecognizer;
#endif
        private bool _keywordEngineActive;
        private bool _isListening;
        private bool _isMicAvailable;
        private string _activeMicDevice;
        private AudioClip _micClip;
        private readonly float[] _micSampleBuffer = new float[512];
        private float _micLevel01;
        private float _smoothedMicLevel;
        private string _lastRecognizedText = string.Empty;
        private int _lastTriggeredSlotIndex = -1;
        private float _lastTriggerRealtime = -10f;
        private string _speechEngineStatusText = "Đang khởi tạo...";

        // Acoustic Coach Voice Recorder & live utterance detector (supports Vietnamese & custom cues)
        private bool _isRecordingSlot;
        private int _recordingSlotIndex = -1;
        private float _recordingElapsed;
        private readonly List<float> _recordingRmsFrames = new List<float>(128);
        private bool _utteranceActive;
        private float _utteranceElapsed;
        private float _utteranceSilenceTimer;
        private readonly List<float> _liveUtteranceFrames = new List<float>(128);

        public event Action OnVoiceStateChanged;
        public event Action<int, VoiceCommandSlot, string> OnSlotTriggeredLocal;

        public bool IsListening => _isListening;
        public bool IsMicrophoneAvailable => _isMicAvailable;
        public IReadOnlyList<VoiceCommandSlot> RegisteredCommands => _registeredCommands;
        public IReadOnlyList<VoiceSlotRuntimeState> SlotStates => _slotStates;

        public float MicLevel01 => _micLevel01;
        public string LastRecognizedText => _lastRecognizedText;
        public int LastTriggeredSlotIndex => _lastTriggeredSlotIndex;
        public float LastTriggerRealtime => _lastTriggerRealtime;
        public string SpeechEngineStatusText => _speechEngineStatusText;
        public bool IsRecordingSlot => _isRecordingSlot;
        public int RecordingSlotIndex => _recordingSlotIndex;
        public float RecordingProgress01 => _isRecordingSlot ? Mathf.Clamp01(_recordingElapsed / maxRecordDuration) : 0f;
        public bool IsKeywordEngineActive => _keywordEngineActive;

        private void Awake()
        {
            InitializeDefaultSlots();
            ServiceHub.Register<IVoiceCommandSystem>(this);
        }

        private void OnEnable()
        {
            ServiceHub.Register<IVoiceCommandSystem>(this);
        }

        private void Start()
        {
            DetectMicrophone();
            if (autoStartListening)
            {
                StartListening();
            }
            else
            {
                UpdateStatusText();
            }
        }

        private void OnDestroy()
        {
            StopListening();
            ServiceHub.Unregister<IVoiceCommandSystem>(this);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            bool cooldownChanged = false;
            for (int i = 0; i < _slotStates.Count; i++)
            {
                if (_slotStates[i].CooldownRemaining > 0f)
                {
                    _slotStates[i].CooldownRemaining = Mathf.Max(0f, _slotStates[i].CooldownRemaining - dt);
                    cooldownChanged = true;
                }
            }

            UpdateMicrophoneSampling(dt);

            if (enableKeyboardHotkeys)
            {
                HandleHotkeys();
            }

            if (cooldownChanged)
            {
                OnVoiceStateChanged?.Invoke();
            }
        }

        private void InitializeDefaultSlots()
        {
            if (_registeredCommands.Count > 0) return;

            AddDefaultSlot(
                0, "6", "jab_cross", "JAB CROSS",
                new[] { "jab cross", "combo", "one two", "mot hai", "một hai", "búa kép" },
                AttackType.LeftJab, GuardState.None, false, false, 1.8f, 25f);

            AddDefaultSlot(
                1, "7", "uppercut", "UPPERCUT",
                new[] { "uppercut", "upper", "moc nguoc", "móc ngược" },
                AttackType.Uppercut, GuardState.None, false, false, 2.3f, 20f);

            AddDefaultSlot(
                2, "8", "body_rip", "BODY RIP",
                new[] { "body rip", "body", "ep than", "ép thân", "phá trụ" },
                AttackType.BodyRip, GuardState.None, false, false, 2.1f, 20f);

            AddDefaultSlot(
                3, "9", "iron_guard", "IRON GUARD",
                new[] { "iron guard", "guard", "block", "phong thu", "phòng thủ", "lùi thủ" },
                AttackType.LeftJab, GuardState.HighGuard, true, false, 2.8f, 30f);

            AddDefaultSlot(
                4, "0", "overdrive", "OVERDRIVE",
                new[] { "overdrive", "finish", "max power", "het suc", "hết sức", "tất sát" },
                AttackType.OverdriveHaymaker, GuardState.None, false, true, 4.5f, 15f);

            RebuildPhraseLookup();
        }

        private void AddDefaultSlot(
            int index,
            string hotkeyLabel,
            string id,
            string displayLabel,
            string[] phrases,
            AttackType attack,
            GuardState guard,
            bool isDefensive,
            bool isOverdrive,
            float cooldown,
            float startProficiency)
        {
            var slot = new VoiceCommandSlot
            {
                CommandId = id,
                DisplayLabel = displayLabel,
                TriggerPhrases = phrases,
                MappedAttack = attack,
                MappedGuard = guard,
                IsDefensive = isDefensive,
                IsOverdrive = isOverdrive,
                Confidence = 1f,
                CooldownSeconds = cooldown
            };

            _registeredCommands.Add(slot);
            _slotStates.Add(new VoiceSlotRuntimeState
            {
                SlotIndex = index,
                HotkeyLabel = hotkeyLabel,
                Slot = slot,
                ProficiencyPercent = startProficiency,
                CooldownRemaining = 0f,
                TimesExecuted = 0,
                AcousticSignature = new VoiceAcousticSignature()
            });
        }

        private void RebuildPhraseLookup()
        {
            _phraseToSlotIndex.Clear();
            for (int i = 0; i < _registeredCommands.Count; i++)
            {
                var slot = _registeredCommands[i];
                if (slot == null || slot.TriggerPhrases == null) continue;
                for (int p = 0; p < slot.TriggerPhrases.Length; p++)
                {
                    string phrase = slot.TriggerPhrases[p];
                    if (string.IsNullOrWhiteSpace(phrase)) continue;
                    string normalized = phrase.Trim();
                    if (!_phraseToSlotIndex.ContainsKey(normalized))
                    {
                        _phraseToSlotIndex[normalized] = i;
                    }
                }
            }
        }

        private void DetectMicrophone()
        {
            _isMicAvailable = false;
            _activeMicDevice = null;

            try
            {
                string[] devices = Microphone.devices;
                if (devices != null && devices.Length > 0)
                {
                    _activeMicDevice = devices[0];
                    _isMicAvailable = true;
                }
            }
            catch (Exception)
            {
                _isMicAvailable = false;
                _activeMicDevice = null;
            }
        }

        public void StartListening()
        {
            if (_isListening) return;

            DetectMicrophone();
            _isListening = true;

            StartMicrophoneMonitor();
            StartWindowsKeywordRecognizer();
            UpdateStatusText();
            OnVoiceStateChanged?.Invoke();
        }

        public void StopListening()
        {
            _isListening = false;
            _isRecordingSlot = false;
            _recordingSlotIndex = -1;
            _utteranceActive = false;
            _micLevel01 = 0f;
            _smoothedMicLevel = 0f;

            StopWindowsKeywordRecognizer();
            StopMicrophoneMonitor();
            UpdateStatusText();
            OnVoiceStateChanged?.Invoke();
        }

        public void ToggleVoiceListening(bool enable)
        {
            if (enable)
            {
                StartListening();
            }
            else
            {
                StopListening();
            }
        }

        public void SimulateCommandById(string commandId)
        {
            if (string.IsNullOrWhiteSpace(commandId)) return;

            for (int i = 0; i < _registeredCommands.Count; i++)
            {
                var slot = _registeredCommands[i];
                if (slot != null && string.Equals(slot.CommandId, commandId.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    ExecuteSlot(i, slot.DisplayLabel, bypassCooldown: true, fromVoice: false);
                    return;
                }
            }
        }

        public void SimulateCommandByPhrase(string phrase)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return;

            string trimmed = phrase.Trim();
            if (_phraseToSlotIndex.TryGetValue(trimmed, out int exactIdx))
            {
                ExecuteSlot(exactIdx, trimmed, bypassCooldown: true, fromVoice: true);
                return;
            }

            string lower = trimmed.ToLowerInvariant();
            for (int i = 0; i < _registeredCommands.Count; i++)
            {
                var slot = _registeredCommands[i];
                if (slot == null) continue;

                if (slot.DisplayLabel != null && lower.Contains(slot.DisplayLabel.ToLowerInvariant()))
                {
                    ExecuteSlot(i, trimmed, bypassCooldown: true, fromVoice: true);
                    return;
                }

                if (slot.TriggerPhrases == null) continue;
                for (int p = 0; p < slot.TriggerPhrases.Length; p++)
                {
                    string tp = slot.TriggerPhrases[p];
                    if (!string.IsNullOrWhiteSpace(tp) && lower.Contains(tp.ToLowerInvariant()))
                    {
                        ExecuteSlot(i, trimmed, bypassCooldown: true, fromVoice: true);
                        return;
                    }
                }
            }
        }

        public bool TriggerSlotManually(int slotIndex)
        {
            return TriggerSlotManually(slotIndex, false);
        }

        public bool TriggerSlotManually(int slotIndex, bool bypassCooldown)
        {
            if (slotIndex < 0 || slotIndex >= _registeredCommands.Count) return false;
            var slot = _registeredCommands[slotIndex];
            string primaryPhrase = GetSlotPrimaryPhrase(slotIndex);
            return ExecuteSlot(slotIndex, primaryPhrase, bypassCooldown, fromVoice: false);
        }

        public void UpdateSlotPhrase(int slotIndex, string newPhrase)
        {
            if (slotIndex < 0 || slotIndex >= _registeredCommands.Count) return;
            if (string.IsNullOrWhiteSpace(newPhrase)) return;

            string clean = newPhrase.Trim();
            var slot = _registeredCommands[slotIndex];
            var list = new List<string> { clean };

            if (slot.TriggerPhrases != null)
            {
                for (int i = 0; i < slot.TriggerPhrases.Length; i++)
                {
                    string existing = slot.TriggerPhrases[i];
                    if (!string.IsNullOrWhiteSpace(existing) &&
                        !string.Equals(existing.Trim(), clean, StringComparison.OrdinalIgnoreCase))
                    {
                        list.Add(existing.Trim());
                    }
                }
            }

            slot.TriggerPhrases = list.ToArray();
            RebuildPhraseLookup();

            if (_isListening)
            {
                StopWindowsKeywordRecognizer();
                StartWindowsKeywordRecognizer();
            }

            UpdateStatusText();
            OnVoiceStateChanged?.Invoke();
        }

        public void StartVoiceRecordingForSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slotStates.Count) return;

            DetectMicrophone();
            if (!_isMicAvailable)
            {
                _speechEngineStatusText = "Không tìm thấy Micro — dùng Phím 6–0 hoặc Test";
                OnVoiceStateChanged?.Invoke();
                return;
            }

            if (!_isListening)
            {
                StartListening();
            }

            _isRecordingSlot = true;
            _recordingSlotIndex = slotIndex;
            _recordingElapsed = 0f;
            _recordingRmsFrames.Clear();
            _utteranceActive = false;
            _speechEngineStatusText = $"Đang ghi khẩu lệnh [{_registeredCommands[slotIndex].DisplayLabel}]... Hãy nói ngay!";
            OnVoiceStateChanged?.Invoke();
        }

        public void CancelVoiceRecording()
        {
            if (!_isRecordingSlot) return;
            _isRecordingSlot = false;
            _recordingSlotIndex = -1;
            _recordingRmsFrames.Clear();
            UpdateStatusText();
            OnVoiceStateChanged?.Invoke();
        }

        public float GetSlotProficiency01(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slotStates.Count) return 0f;
            return _slotStates[slotIndex].Proficiency01;
        }

        public int GetSlotProficiencyPercent(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slotStates.Count) return 0;
            return Mathf.RoundToInt(_slotStates[slotIndex].ProficiencyPercent);
        }

        public float GetSlotCooldownRemaining(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slotStates.Count) return 0f;
            return _slotStates[slotIndex].CooldownRemaining;
        }

        public float GetSlotCooldownNormalized(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slotStates.Count) return 0f;
            return _slotStates[slotIndex].CooldownNormalized;
        }

        public bool HasRecordedCue(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slotStates.Count) return false;
            return _slotStates[slotIndex].AcousticSignature != null && _slotStates[slotIndex].AcousticSignature.HasSample;
        }

        public string GetSlotPrimaryPhrase(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _registeredCommands.Count) return string.Empty;
            var slot = _registeredCommands[slotIndex];
            if (slot.TriggerPhrases != null && slot.TriggerPhrases.Length > 0 && !string.IsNullOrWhiteSpace(slot.TriggerPhrases[0]))
            {
                return slot.TriggerPhrases[0];
            }
            return slot.DisplayLabel;
        }

        public string GetSlotHotkeyLabel(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slotStates.Count) return string.Empty;
            return _slotStates[slotIndex].HotkeyLabel;
        }

        public static float GetBondLatencyReductionMs(int bondLevel)
        {
            int clamped = Mathf.Clamp(bondLevel, 1, 50);
            return Mathf.Clamp(clamped * 2.4f, 2.4f, 120f);
        }

        private bool ExecuteSlot(int slotIndex, string transcript, bool bypassCooldown, bool fromVoice)
        {
            if (slotIndex < 0 || slotIndex >= _slotStates.Count) return false;

            var state = _slotStates[slotIndex];
            if (!bypassCooldown && state.IsOnCooldown) return false;

            // Debounce duplicate triggers from KeywordRecognizer + Acoustic Matcher within 0.45s
            if (fromVoice && Time.unscaledTime - _lastTriggerRealtime < 0.45f) return false;

            state.CooldownRemaining = state.Slot.CooldownSeconds;
            state.TimesExecuted++;
            float xpGain = fromVoice ? 8.5f : 5.0f;
            state.ProficiencyPercent = Mathf.Clamp(state.ProficiencyPercent + xpGain, 0f, 100f);

            state.Slot.Confidence = Mathf.Lerp(0.75f, 1.0f, state.Proficiency01);
            _lastRecognizedText = string.IsNullOrWhiteSpace(transcript) ? state.Slot.DisplayLabel : transcript;
            _lastTriggeredSlotIndex = slotIndex;
            _lastTriggerRealtime = Time.unscaledTime;

            CombatEvents.RaiseVoiceCommandRecognized(state.Slot, _lastRecognizedText);
            ServiceHub.CombatAudio?.PlayVoiceAck(state.Slot.CommandId);
            OnSlotTriggeredLocal?.Invoke(slotIndex, state.Slot, _lastRecognizedText);
            OnVoiceStateChanged?.Invoke();
            return true;
        }

        private void StartMicrophoneMonitor()
        {
            if (!_isMicAvailable || string.IsNullOrEmpty(_activeMicDevice)) return;

            try
            {
                if (!Microphone.IsRecording(_activeMicDevice))
                {
                    _micClip = Microphone.Start(_activeMicDevice, true, 2, 16000);
                }
            }
            catch (Exception)
            {
                _isMicAvailable = false;
                _micClip = null;
            }
        }

        private void StopMicrophoneMonitor()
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
                // Ignore platform audio shutdown quirks
            }
            _micClip = null;
        }

        private void StartWindowsKeywordRecognizer()
        {
            _keywordEngineActive = false;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                if (!PhraseRecognitionSystem.isSupported)
                {
                    return;
                }

                var keywords = new List<string>(_phraseToSlotIndex.Keys);
                if (keywords.Count == 0) return;

                _keywordRecognizer = new KeywordRecognizer(keywords.ToArray(), ConfidenceLevel.Low);
                _keywordRecognizer.OnPhraseRecognized += HandleWindowsPhraseRecognized;
                _keywordRecognizer.Start();
                _keywordEngineActive = _keywordRecognizer.IsRunning;
            }
            catch (Exception)
            {
                // Windows Speech language pack may not be installed/enabled on the machine; degrade gracefully.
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
                    if (_keywordRecognizer.IsRunning)
                    {
                        _keywordRecognizer.Stop();
                    }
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
            if (!_isListening || _isRecordingSlot) return;
            if (string.IsNullOrWhiteSpace(args.text)) return;

            if (_phraseToSlotIndex.TryGetValue(args.text.Trim(), out int slotIndex))
            {
                ExecuteSlot(slotIndex, args.text, bypassCooldown: false, fromVoice: true);
            }
        }
#endif

        private void UpdateMicrophoneSampling(float dt)
        {
            if (!_isListening || !_isMicAvailable || _micClip == null || string.IsNullOrEmpty(_activeMicDevice))
            {
                _smoothedMicLevel = Mathf.MoveTowards(_smoothedMicLevel, 0f, dt * 4f);
                _micLevel01 = _smoothedMicLevel;
                return;
            }

            float rawRms = 0f;
            try
            {
                int micPos = Microphone.GetPosition(_activeMicDevice);
                if (micPos > 0 && _micClip.samples >= _micSampleBuffer.Length)
                {
                    int startPos = micPos - _micSampleBuffer.Length;
                    if (startPos < 0) startPos += _micClip.samples;
                    _micClip.GetData(_micSampleBuffer, startPos);

                    double sumSq = 0.0;
                    for (int i = 0; i < _micSampleBuffer.Length; i++)
                    {
                        float s = _micSampleBuffer[i];
                        sumSq += s * s;
                    }
                    rawRms = Mathf.Sqrt((float)(sumSq / _micSampleBuffer.Length));
                }
            }
            catch (Exception)
            {
                rawRms = 0f;
            }

            float normalizedLevel = Mathf.Clamp01(rawRms * 6.5f);
            _smoothedMicLevel = Mathf.Lerp(_smoothedMicLevel, normalizedLevel, Mathf.Clamp01(dt * 18f));
            _micLevel01 = _smoothedMicLevel;

            if (_isRecordingSlot)
            {
                ProcessSlotRecording(normalizedLevel, dt);
            }
            else
            {
                ProcessAcousticCueDetection(normalizedLevel, dt);
            }
        }

        private void ProcessSlotRecording(float level01, float dt)
        {
            _recordingElapsed += dt;
            _recordingRmsFrames.Add(level01);

            bool hasVoiceEnergy = false;
            for (int i = 0; i < _recordingRmsFrames.Count; i++)
            {
                if (_recordingRmsFrames[i] >= micVoiceThreshold)
                {
                    hasVoiceEnergy = true;
                    break;
                }
            }

            bool quietTail = hasVoiceEnergy && _recordingElapsed > 0.65f && level01 < micVoiceThreshold * 0.55f;
            if (_recordingElapsed >= maxRecordDuration || quietTail)
            {
                FinalizeSlotRecording();
            }
        }

        private void FinalizeSlotRecording()
        {
            int idx = _recordingSlotIndex;
            _isRecordingSlot = false;
            _recordingSlotIndex = -1;

            if (idx >= 0 && idx < _slotStates.Count)
            {
                var sig = BuildSignatureFromFrames(_recordingRmsFrames, _recordingElapsed);
                if (sig != null && sig.HasSample)
                {
                    _slotStates[idx].AcousticSignature = sig;
                    _speechEngineStatusText = $"Đã lưu mẫu giọng [{_registeredCommands[idx].DisplayLabel}] ({sig.DurationSeconds:0.0}s)";
                }
                else
                {
                    _speechEngineStatusText = "Chưa nghe rõ giọng nói — thử nói to hơn hoặc dùng Phím 6–0";
                }
            }

            _recordingRmsFrames.Clear();
            OnVoiceStateChanged?.Invoke();
        }

        private void ProcessAcousticCueDetection(float level01, float dt)
        {
            bool anyRecorded = false;
            for (int i = 0; i < _slotStates.Count; i++)
            {
                if (_slotStates[i].AcousticSignature != null && _slotStates[i].AcousticSignature.HasSample)
                {
                    anyRecorded = true;
                    break;
                }
            }
            if (!anyRecorded) return;

            if (!_utteranceActive)
            {
                if (level01 >= micVoiceThreshold)
                {
                    _utteranceActive = true;
                    _utteranceElapsed = 0f;
                    _utteranceSilenceTimer = 0f;
                    _liveUtteranceFrames.Clear();
                    _liveUtteranceFrames.Add(level01);
                }
            }
            else
            {
                _utteranceElapsed += dt;
                _liveUtteranceFrames.Add(level01);

                if (level01 < micVoiceThreshold * 0.6f)
                {
                    _utteranceSilenceTimer += dt;
                }
                else
                {
                    _utteranceSilenceTimer = 0f;
                }

                if (_utteranceSilenceTimer >= 0.24f || _utteranceElapsed >= 1.65f)
                {
                    _utteranceActive = false;
                    if (_utteranceElapsed >= 0.16f && Time.unscaledTime - _lastTriggerRealtime > 0.6f)
                    {
                        var liveSig = BuildSignatureFromFrames(_liveUtteranceFrames, _utteranceElapsed);
                        TryMatchAcousticCue(liveSig);
                    }
                    _liveUtteranceFrames.Clear();
                }
            }
        }

        private VoiceAcousticSignature BuildSignatureFromFrames(List<float> frames, float totalDuration)
        {
            if (frames == null || frames.Count < 4) return null;

            int first = -1;
            int last = -1;
            float peak = 0f;
            float threshold = micVoiceThreshold * 0.65f;

            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i] > peak) peak = frames[i];
                if (frames[i] >= threshold)
                {
                    if (first < 0) first = i;
                    last = i;
                }
            }

            if (first < 0 || peak < micVoiceThreshold)
            {
                return new VoiceAcousticSignature { HasSample = false };
            }

            int activeCount = Mathf.Max(1, last - first + 1);
            float activeDuration = totalDuration * (activeCount / (float)frames.Count);
            if (activeDuration < 0.12f)
            {
                return new VoiceAcousticSignature { HasSample = false };
            }

            var sig = new VoiceAcousticSignature
            {
                HasSample = true,
                DurationSeconds = activeDuration,
                PeakRms = peak,
                EnergyEnvelope = new float[8]
            };

            float totalSum = 0f;
            for (int b = 0; b < 8; b++)
            {
                int bStart = first + Mathf.FloorToInt(b * (activeCount / 8f));
                int bEnd = first + Mathf.FloorToInt((b + 1) * (activeCount / 8f));
                if (bEnd <= bStart) bEnd = bStart + 1;
                bEnd = Mathf.Min(bEnd, frames.Count);

                float sum = 0f;
                int cnt = 0;
                for (int k = bStart; k < bEnd; k++)
                {
                    sum += frames[k];
                    cnt++;
                }

                float avg = cnt > 0 ? sum / cnt : 0f;
                sig.EnergyEnvelope[b] = avg / Mathf.Max(0.001f, peak);
                totalSum += avg;
            }

            sig.AverageRms = totalSum / 8f;
            return sig;
        }

        private void TryMatchAcousticCue(VoiceAcousticSignature liveSig)
        {
            if (liveSig == null || !liveSig.HasSample) return;

            int bestSlot = -1;
            float bestScore = 0f;

            for (int i = 0; i < _slotStates.Count; i++)
            {
                var refSig = _slotStates[i].AcousticSignature;
                if (refSig == null || !refSig.HasSample) continue;

                float durRatio = Mathf.Min(liveSig.DurationSeconds, refSig.DurationSeconds) /
                                 Mathf.Max(0.05f, Mathf.Max(liveSig.DurationSeconds, refSig.DurationSeconds));
                if (durRatio < 0.48f) continue;

                float dot = 0f;
                float magA = 0f;
                float magB = 0f;
                for (int b = 0; b < 8; b++)
                {
                    float a = liveSig.EnergyEnvelope[b];
                    float c = refSig.EnergyEnvelope[b];
                    dot += a * c;
                    magA += a * a;
                    magB += c * c;
                }

                float cosine = (magA > 1e-4f && magB > 1e-4f) ? dot / Mathf.Sqrt(magA * magB) : 0f;
                float score = cosine * 0.72f + durRatio * 0.28f;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestSlot = i;
                }
            }

            if (bestSlot >= 0 && bestScore >= acousticMatchThreshold)
            {
                string label = GetSlotPrimaryPhrase(bestSlot) + " (Mẫu Giọng)";
                ExecuteSlot(bestSlot, label, bypassCooldown: false, fromVoice: true);
            }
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
            if (kb != null)
            {
                return kb[inputSystemKey].wasPressedThisFrame;
            }
            return Input.GetKeyDown(legacyKey);
        }

        private void UpdateStatusText()
        {
            if (!_isListening)
            {
                _speechEngineStatusText = "Micro TẮT — Bấm [V] để bật hoặc dùng Phím 6–0";
                return;
            }

            if (_keywordEngineActive && _isMicAvailable)
            {
                _speechEngineStatusText = "Windows Speech Offline + Micro SẴN SÀNG";
            }
            else if (_keywordEngineActive)
            {
                _speechEngineStatusText = "Windows Speech Offline SẴN SÀNG";
            }
            else if (_isMicAvailable)
            {
                _speechEngineStatusText = "Micro SẴN SÀNG (Ghi mẫu giọng hoặc Phím 6–0)";
            }
            else
            {
                _speechEngineStatusText = "Chế độ Phím Tắt 6–0 (Không phát hiện Micro)";
            }
        }
    }
}

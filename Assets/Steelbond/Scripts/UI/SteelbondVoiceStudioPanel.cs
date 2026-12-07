using System;
using System.Collections.Generic;
using Steelbond.Core;
using Steelbond.Voice;
using UnityEngine;

namespace Steelbond.UI
{
    /// <summary>
    /// Spacious 4-Tab Categorized Voice Command Studio UI (1. Đòn Đấm / 2. Đòn Đá / 3. Di Chuyển / 4. Combo):
    /// - Microphone device selector, live RMS/dB bar, Noise-Gate threshold slider, 1.5s Noise Calibration, live diagnostics
    /// - Per-action editable spoken phrase, DTW Voice Print recorder (0/3..3/3 + Clear), and live 3D "▶ Xem chiêu" showcase
    /// - Interactive 3-step Combo Builder on Tab 4 (click any step pill to customize punch/kick/defense chains!)
    /// </summary>
    public class SteelbondVoiceStudioPanel
    {
        private class ActionRowWidgets
        {
            public string ActionId;
            public GameObject Root;
            public UnityEngine.UI.Text NameText;
            public UnityEngine.UI.Text SampleBadgeText;
            public UnityEngine.UI.InputField PhraseInput;
            public UnityEngine.UI.Image RecordBtnBg;
            public UnityEngine.UI.Text RecordBtnText;
            public UnityEngine.UI.Button ClearBtn;
            public UnityEngine.UI.Text[] ComboStepTexts;
        }

        private static readonly VoiceActionKind[] EditableComboCyclePool =
        {
            VoiceActionKind.LeftJab,
            VoiceActionKind.RightCross,
            VoiceActionKind.LeftHook,
            VoiceActionKind.RightHook,
            VoiceActionKind.Uppercut,
            VoiceActionKind.BodyRip,
            VoiceActionKind.OverdriveHaymaker,
            VoiceActionKind.LowLegKick,
            VoiceActionKind.FrontPushKick,
            VoiceActionKind.RoundhouseKick,
            VoiceActionKind.KneeStrike,
            VoiceActionKind.HighGuard,
            VoiceActionKind.LowGuard,
            VoiceActionKind.SlipLeft,
            VoiceActionKind.SlipRight
        };

        private readonly GameObject _rootGo;
        private readonly RectTransform _rootRt;
        private VoiceCommandManager _voice;
        private VoiceCommandCategory _activeTab = VoiceCommandCategory.Punch;

        // Top mic & diagnostics controls
        private UnityEngine.UI.Text _micDeviceBtnText;
        private UnityEngine.UI.Image _listenToggleBg;
        private UnityEngine.UI.Text _listenToggleText;
        private UnityEngine.UI.Image _calibrateBtnBg;
        private UnityEngine.UI.Text _calibrateBtnText;
        private UnityEngine.UI.Image _rapidModeBtnBg;
        private UnityEngine.UI.Text _rapidModeBtnText;
        private UnityEngine.UI.Text _wave11TelemetryText;
        private UnityEngine.UI.Image _micMeterFill;
        private RectTransform _thresholdNotchRect;
        private UnityEngine.UI.Slider _thresholdSlider;
        private UnityEngine.UI.Text _meterValueText;
        private UnityEngine.UI.Text _diagStatusText;
        private UnityEngine.UI.Text _diagHeardText;

        // 4 Category tabs
        private readonly UnityEngine.UI.Image[] _tabBgs = new UnityEngine.UI.Image[4];
        private readonly UnityEngine.UI.Text[] _tabTexts = new UnityEngine.UI.Text[4];

        // Scrollable action list
        private RectTransform _scrollContentRt;
        private UnityEngine.UI.ScrollRect _scrollRect;
        private readonly List<ActionRowWidgets> _activeRows = new List<ActionRowWidgets>(10);

        public event Action OnCloseRequested;

        public GameObject RootObject => _rootGo;
        public VoiceCommandCategory ActiveTab => _activeTab;
        public bool IsOpen => _rootGo != null && _rootGo.activeSelf;

        public SteelbondVoiceStudioPanel(Transform canvasParent)
        {
            var panelImg = SteelbondUiPrimitives.CreatePanel(
                "VoiceCommandStudioPanel",
                canvasParent,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-24f, -22f), new Vector2(588f, 908f),
                SteelbondUiTheme.BgGlassStrong, true, true);
            _rootGo = panelImg.gameObject;
            _rootRt = panelImg.rectTransform;

            BuildHeader();
            BuildMicAndDiagnosticsDeck();
            BuildCategoryTabs();
            BuildScrollList();

            _rootGo.SetActive(false);
        }

        public void BindVoiceManager(VoiceCommandManager voice)
        {
            _voice = voice;
            RebuildActiveTabRows();
            RefreshState();
        }

        public void SetOpen(bool open)
        {
            if (_rootGo != null)
            {
                _rootGo.SetActive(open);
            }
            if (open)
            {
                if (_activeRows.Count == 0 && _voice != null)
                {
                    RebuildActiveTabRows();
                }
                RefreshState();
            }
        }

        public void SelectTab(VoiceCommandCategory category)
        {
            _activeTab = category;
            RefreshTabVisuals();
            RebuildActiveTabRows();
            RefreshState();
        }

        public void UpdateLiveMeters()
        {
            if (!IsOpen || _voice == null) return;

            float lvl = Mathf.Clamp01(_voice.CurrentMicLevel01);
            if (_micMeterFill != null)
            {
                _micMeterFill.rectTransform.anchorMax = new Vector2(lvl, 1f);
                _micMeterFill.color = lvl >= _voice.VoiceThreshold01
                    ? SteelbondUiTheme.StatusHealthy
                    : SteelbondUiTheme.AccentCyan;
            }

            float th = Mathf.Clamp01(_voice.VoiceThreshold01);
            if (_thresholdNotchRect != null)
            {
                _thresholdNotchRect.anchorMin = new Vector2(th, 0f);
                _thresholdNotchRect.anchorMax = new Vector2(th, 1f);
            }

            if (_meterValueText != null)
            {
                _meterValueText.text = $"Tín hiệu: {lvl * 100f:0}% ({_voice.MicDecibels:0} dB)  |  Ngưỡng kích hoạt: {th * 100f:0}%";
            }
        }

        public void RefreshState()
        {
            if (_voice == null) return;

            // Mic selector button
            if (_micDeviceBtnText != null)
            {
                var mics = _voice.AvailableMicrophones;
                if (mics == null || mics.Length == 0)
                {
                    _micDeviceBtnText.text = "Không tìm thấy Micro  (Bấm kiểm tra lại)";
                }
                else
                {
                    int idx = Mathf.Clamp(_voice.SelectedMicIndex, 0, mics.Length - 1);
                    string name = mics[idx];
                    if (name.Length > 30) name = name.Substring(0, 30) + "...";
                    _micDeviceBtnText.text = $"[{idx + 1}/{mics.Length}] {name}  ▾";
                }
            }

            // Listen toggle
            if (_listenToggleBg != null && _listenToggleText != null)
            {
                _listenToggleBg.color = _voice.IsListening
                    ? new Color(0.12f, 0.56f, 0.34f, 0.96f)
                    : new Color(0.48f, 0.14f, 0.18f, 0.96f);
                _listenToggleText.text = _voice.IsListening ? "[V] NGHE: BẬT" : "[V] NGHE: TẮT";
            }

            // Calibrate noise button
            if (_calibrateBtnBg != null && _calibrateBtnText != null)
            {
                _calibrateBtnBg.color = _voice.IsCalibratingNoise
                    ? SteelbondUiTheme.AccentAmber
                    : SteelbondUiTheme.BgButton;
                _calibrateBtnText.text = _voice.IsCalibratingNoise ? "Đang đo 1.5s..." : "Đo tạp âm 1.5s";
                _calibrateBtnText.color = _voice.IsCalibratingNoise
                    ? new Color(0.03f, 0.05f, 0.08f, 1f)
                    : SteelbondUiTheme.TextPrimary;
            }

            if (_thresholdSlider != null)
            {
                _thresholdSlider.SetValueWithoutNotify(_voice.VoiceThreshold01);
            }

            if (_diagStatusText != null)
            {
                _diagStatusText.text = $"<b>Trạng thái:</b> {_voice.LastDiagnosticMessage}";
            }
            if (_diagHeardText != null)
            {
                _diagHeardText.text = $"<b>Vừa nghe thấy:</b> <color=#18E0FF>{_voice.LastHeardSummary}</color>";
            }

            if (_rapidModeBtnBg != null && _rapidModeBtnText != null)
            {
                bool rapid = _voice.RapidChainMode;
                _rapidModeBtnBg.color = rapid
                    ? new Color(0.08f, 0.44f, 0.56f, 0.96f)
                    : SteelbondUiTheme.BgButton;
                _rapidModeBtnText.text = rapid
                    ? "● Tốc độ Noisy Boy: NHANH"
                    : "○ Tốc độ Noisy Boy: CHUẨN";
                _rapidModeBtnText.color = rapid ? Color.white : SteelbondUiTheme.TextSecondary;
            }
            if (_wave11TelemetryText != null)
            {
                _wave11TelemetryText.text =
                    $"32-Dim DTW • {_voice.CompoundPhraseCount} chuỗi • Lọc nhiễu: {_voice.NoiseRejectedCount} • Chặn kép: {_voice.ArbitrationSuppressedCount}";
            }

            RefreshTabVisuals();
            UpdateLiveMeters();

            // Update rows
            for (int i = 0; i < _activeRows.Count; i++)
            {
                var rw = _activeRows[i];
                var b = _voice.GetBindingById(rw.ActionId);
                if (b == null) continue;

                bool recThis = _voice.IsRecordingSample &&
                               string.Equals(_voice.RecordingActionId, b.ActionId, StringComparison.OrdinalIgnoreCase);

                if (rw.SampleBadgeText != null)
                {
                    rw.SampleBadgeText.text = recThis
                        ? "● ĐANG GHI..."
                        : $"Mẫu giọng: {b.RecordedSampleCount}/3";
                    rw.SampleBadgeText.color = recThis
                        ? SteelbondUiTheme.AccentCrimson
                        : b.RecordedSampleCount > 0 ? SteelbondUiTheme.StatusHealthy : SteelbondUiTheme.TextMuted;
                }

                if (rw.PhraseInput != null && !rw.PhraseInput.isFocused)
                {
                    rw.PhraseInput.SetTextWithoutNotify(b.SpokenPhrase ?? string.Empty);
                }

                if (rw.RecordBtnBg != null && rw.RecordBtnText != null)
                {
                    rw.RecordBtnBg.color = recThis ? SteelbondUiTheme.AccentCrimson : SteelbondUiTheme.BgButton;
                    rw.RecordBtnText.text = recThis ? "● Đang nghe" : "Ghi giọng";
                }

                if (rw.ClearBtn != null)
                {
                    rw.ClearBtn.interactable = b.RecordedSampleCount > 0;
                }

                if (rw.ComboStepTexts != null && b.ComboSteps != null)
                {
                    for (int s = 0; s < rw.ComboStepTexts.Length && s < b.ComboSteps.Length; s++)
                    {
                        if (rw.ComboStepTexts[s] != null)
                        {
                            rw.ComboStepTexts[s].text = $"{s + 1}. {GetActionKindShortVn(b.ComboSteps[s])} ▾";
                        }
                    }
                }
            }
        }

        // =====================================================================
        // PANEL CONSTRUCTION
        // =====================================================================

        private void BuildHeader()
        {
            var hdrRt = SteelbondUiPrimitives.CreateRect(
                "StudioHeader", _rootRt,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -10f), new Vector2(-28f, 38f));

            SteelbondUiPrimitives.CreateText(
                "Title", hdrRt,
                "PHÒNG HUẤN LUYỆN GIỌNG NÓI  <color=#F5A623>//  VOICE STUDIO</color>",
                17, SteelbondUiTheme.AccentCyan, TextAnchor.MiddleLeft, FontStyle.Bold, true);

            var closeBtn = SteelbondUiPrimitives.CreateButton(
                "CloseStudioBtn", hdrRt, "✕", 16,
                SteelbondUiTheme.BgButton, SteelbondUiTheme.TextPrimary,
                () => OnCloseRequested?.Invoke(),
                out _, out _);
            var cRt = closeBtn.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(1f, 0.5f);
            cRt.anchorMax = new Vector2(1f, 0.5f);
            cRt.pivot = new Vector2(1f, 0.5f);
            cRt.anchoredPosition = Vector2.zero;
            cRt.sizeDelta = new Vector2(36f, 32f);
        }

        private void BuildMicAndDiagnosticsDeck()
        {
            var deck = SteelbondUiPrimitives.CreatePanel(
                "MicControlDeck", _rootRt,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -54f), new Vector2(-28f, 198f),
                SteelbondUiTheme.BgCard, true, false);

            // Row 1: Mic selector + Listen toggle + Calibrate Noise
            var micLblRt = SteelbondUiPrimitives.CreateRect("MicLbl", deck.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -10f), new Vector2(54f, 32f));
            SteelbondUiPrimitives.CreateText("Txt", micLblRt, "MICRO", 12, SteelbondUiTheme.AccentCyan, TextAnchor.MiddleLeft, FontStyle.Bold, false);

            var micBtn = SteelbondUiPrimitives.CreateButton(
                "MicSelectBtn", deck.rectTransform, "Đang quét Micro...", 12,
                SteelbondUiTheme.BgTrack, SteelbondUiTheme.TextPrimary,
                () =>
                {
                    if (_voice == null) return;
                    _voice.RefreshMicrophoneList();
                    var mics = _voice.AvailableMicrophones;
                    if (mics != null && mics.Length > 0)
                    {
                        int next = (_voice.SelectedMicIndex + 1) % mics.Length;
                        _voice.SelectMicrophone(next);
                    }
                    else
                    {
                        RefreshState();
                    }
                },
                out _, out _micDeviceBtnText);
            var micRt = micBtn.GetComponent<RectTransform>();
            micRt.anchorMin = new Vector2(0f, 1f);
            micRt.anchorMax = new Vector2(0f, 1f);
            micRt.pivot = new Vector2(0f, 1f);
            micRt.anchoredPosition = new Vector2(68f, -10f);
            micRt.sizeDelta = new Vector2(236f, 32f);
            _micDeviceBtnText.alignment = TextAnchor.MiddleLeft;
            _micDeviceBtnText.resizeTextForBestFit = true;
            _micDeviceBtnText.resizeTextMinSize = 10;
            _micDeviceBtnText.resizeTextMaxSize = 12;

            var listenBtn = SteelbondUiPrimitives.CreateButton(
                "ListenBtn", deck.rectTransform, "[V] NGHE: BẬT", 12,
                new Color(0.12f, 0.56f, 0.34f, 0.96f), Color.white,
                () => { if (_voice != null) _voice.ToggleVoiceListening(!_voice.IsListening); },
                out _listenToggleBg, out _listenToggleText);
            var lRt = listenBtn.GetComponent<RectTransform>();
            lRt.anchorMin = new Vector2(0f, 1f);
            lRt.anchorMax = new Vector2(0f, 1f);
            lRt.pivot = new Vector2(0f, 1f);
            lRt.anchoredPosition = new Vector2(310f, -10f);
            lRt.sizeDelta = new Vector2(114f, 32f);

            var calBtn = SteelbondUiPrimitives.CreateButton(
                "CalibrateNoiseBtn", deck.rectTransform, "Đo tạp âm 1.5s", 12,
                SteelbondUiTheme.BgButton, SteelbondUiTheme.TextPrimary,
                () => _voice?.CalibrateNoiseFloor(),
                out _calibrateBtnBg, out _calibrateBtnText);
            var calRt = calBtn.GetComponent<RectTransform>();
            calRt.anchorMin = new Vector2(1f, 1f);
            calRt.anchorMax = new Vector2(1f, 1f);
            calRt.pivot = new Vector2(1f, 1f);
            calRt.anchoredPosition = new Vector2(-12f, -10f);
            calRt.sizeDelta = new Vector2(118f, 32f);

            // Row 2: Live RMS Bar + Threshold Notch + Interactive Sensitivity Slider
            var meterTrack = SteelbondUiPrimitives.CreatePanel(
                "RmsTrack", deck.rectTransform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -50f), new Vector2(-24f, 18f),
                SteelbondUiTheme.BgTrack, false, false);

            var fillRt = SteelbondUiPrimitives.CreateStretchRect("RmsFill", meterTrack.rectTransform);
            _micMeterFill = fillRt.gameObject.AddComponent<UnityEngine.UI.Image>();
            _micMeterFill.sprite = SteelbondUiPrimitives.GetWhiteSprite();
            _micMeterFill.color = SteelbondUiTheme.AccentCyan;
            _micMeterFill.raycastTarget = false;
            _micMeterFill.rectTransform.anchorMax = new Vector2(0f, 1f);

            _thresholdNotchRect = SteelbondUiPrimitives.CreateRect("ThresholdNotch", meterTrack.rectTransform, new Vector2(0.065f, 0f), new Vector2(0.065f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4f, 6f));
            var notchImg = _thresholdNotchRect.gameObject.AddComponent<UnityEngine.UI.Image>();
            notchImg.sprite = SteelbondUiPrimitives.GetWhiteSprite();
            notchImg.color = SteelbondUiTheme.AccentAmber;
            notchImg.raycastTarget = false;

            // Threshold Slider right below meter track
            var sliderGo = new GameObject("ThresholdSlider", typeof(RectTransform), typeof(UnityEngine.UI.Slider));
            var sRt = sliderGo.GetComponent<RectTransform>();
            sRt.SetParent(deck.rectTransform, false);
            sRt.anchorMin = new Vector2(0f, 1f);
            sRt.anchorMax = new Vector2(0.52f, 1f);
            sRt.pivot = new Vector2(0f, 1f);
            sRt.anchoredPosition = new Vector2(12f, -74f);
            sRt.sizeDelta = new Vector2(-12f, 20f);

            var slBg = SteelbondUiPrimitives.CreatePanel("Bg", sRt, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-16f, 6f), SteelbondUiTheme.BgTrack, false, true);
            var handleArea = SteelbondUiPrimitives.CreateRect("HandleArea", sRt, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-16f, 16f));
            var handleRt = SteelbondUiPrimitives.CreateRect("Handle", handleArea, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16f, 0f));
            var handleImg = handleRt.gameObject.AddComponent<UnityEngine.UI.Image>();
            handleImg.sprite = SteelbondUiPrimitives.GetCircleSprite();
            handleImg.color = SteelbondUiTheme.AccentAmber;
            handleImg.raycastTarget = true;

            _thresholdSlider = sliderGo.GetComponent<UnityEngine.UI.Slider>();
            _thresholdSlider.targetGraphic = handleImg;
            _thresholdSlider.handleRect = handleRt;
            _thresholdSlider.minValue = 0.02f;
            _thresholdSlider.maxValue = 0.45f;
            _thresholdSlider.value = 0.065f;
            _thresholdSlider.onValueChanged.AddListener(val =>
            {
                _voice?.SetVoiceThreshold(val);
                UpdateLiveMeters();
            });

            var meterValRt = SteelbondUiPrimitives.CreateRect("MeterVal", deck.rectTransform, new Vector2(0.52f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-12f, -72f), new Vector2(-10f, 22f));
            _meterValueText = SteelbondUiPrimitives.CreateText("Txt", meterValRt, "Tín hiệu: 0% (-60 dB)", 11, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleRight, FontStyle.Bold, false);

            // Row 2.5: Wave 11 Rapid Chain Mode Toggle + Anti-Noise/Arbitration Telemetry Strip
            var rapidBtn = SteelbondUiPrimitives.CreateButton(
                "RapidChainModeBtn", deck.rectTransform, "● Tốc độ Noisy Boy: NHANH", 11,
                new Color(0.08f, 0.44f, 0.56f, 0.96f), Color.white,
                () =>
                {
                    if (_voice != null) _voice.SetRapidChainMode(!_voice.RapidChainMode);
                },
                out _rapidModeBtnBg, out _rapidModeBtnText);
            var rbRt = rapidBtn.GetComponent<RectTransform>();
            rbRt.anchorMin = new Vector2(0f, 1f);
            rbRt.anchorMax = new Vector2(0f, 1f);
            rbRt.pivot = new Vector2(0f, 1f);
            rbRt.anchoredPosition = new Vector2(12f, -100f);
            rbRt.sizeDelta = new Vector2(214f, 26f);

            var telRt = SteelbondUiPrimitives.CreateRect("Wave11Telemetry", deck.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(232f, -100f), new Vector2(-244f, 26f));
            _wave11TelemetryText = SteelbondUiPrimitives.CreateText("Txt", telRt, "32-Dim DTW • 170+ chuỗi • Lọc nhiễu: 0", 10, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleRight, FontStyle.Bold, false);
            _wave11TelemetryText.resizeTextForBestFit = true;
            _wave11TelemetryText.resizeTextMinSize = 9;
            _wave11TelemetryText.resizeTextMaxSize = 11;

            // Row 3: Live 2-Line Diagnostics Box
            var diagBox = SteelbondUiPrimitives.CreatePanel(
                "DiagnosticsBox", deck.rectTransform,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 8f), new Vector2(-24f, 54f),
                SteelbondUiTheme.BgTrack, false, false);

            var d1Rt = SteelbondUiPrimitives.CreateRect("DiagStatus", diagBox.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-16f, 0f));
            _diagStatusText = SteelbondUiPrimitives.CreateText("Txt", d1Rt, "Trạng thái: Đang sẵn sàng", 12, SteelbondUiTheme.TextSecondary, TextAnchor.MiddleLeft, FontStyle.Normal, false);

            var d2Rt = SteelbondUiPrimitives.CreateRect("DiagHeard", diagBox.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-16f, 0f));
            _diagHeardText = SteelbondUiPrimitives.CreateText("Txt", d2Rt, "Vừa nghe thấy: Chưa có lệnh", 12, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold, false);
        }

        private void BuildCategoryTabs()
        {
            var tabBar = SteelbondUiPrimitives.CreateRect(
                "VoiceCategoryTabs", _rootRt,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -260f), new Vector2(-28f, 40f));

            string[] labels = { "1. Đòn Đấm (7)", "2. Đòn Đá (4)", "3. Di Chuyển (8)", "4. Combo (5)" };
            for (int i = 0; i < 4; i++)
            {
                VoiceCommandCategory cat = (VoiceCommandCategory)i;
                var btn = SteelbondUiPrimitives.CreateButton(
                    $"TabBtn_{cat}", tabBar, labels[i], 13,
                    SteelbondUiTheme.BgButton, SteelbondUiTheme.TextSecondary,
                    () => SelectTab(cat),
                    out _tabBgs[i], out _tabTexts[i]);
                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(i * 0.25f, 0f);
                rt.anchorMax = new Vector2((i + 1) * 0.25f, 1f);
                rt.offsetMin = new Vector2(i == 0 ? 0f : 3f, 0f);
                rt.offsetMax = new Vector2(i == 3 ? 0f : -3f, 0f);
                _tabTexts[i].resizeTextForBestFit = true;
                _tabTexts[i].resizeTextMinSize = 11;
                _tabTexts[i].resizeTextMaxSize = 13;
            }
        }

        private void BuildScrollList()
        {
            var viewportImg = SteelbondUiPrimitives.CreatePanel(
                "ActionScrollViewport", _rootRt,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                Vector2.zero, Vector2.zero,
                new Color(0.03f, 0.04f, 0.06f, 0.55f), false, true);
            viewportImg.rectTransform.offsetMin = new Vector2(14f, 14f);
            viewportImg.rectTransform.offsetMax = new Vector2(-14f, -308f);
            viewportImg.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();

            _scrollContentRt = SteelbondUiPrimitives.CreateRect(
                "ScrollContent", viewportImg.rectTransform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(0f, 640f));

            _scrollRect = viewportImg.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            _scrollRect.viewport = viewportImg.rectTransform;
            _scrollRect.content = _scrollContentRt;
            _scrollRect.horizontal = false;
            _scrollRect.vertical = true;
            _scrollRect.scrollSensitivity = 36f;
            _scrollRect.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
        }

        private void RefreshTabVisuals()
        {
            for (int i = 0; i < 4; i++)
            {
                bool active = (int)_activeTab == i;
                SteelbondUiPrimitives.SetButtonSelectedVisual(
                    _tabBgs[i], _tabTexts[i], active,
                    SteelbondUiTheme.BgButtonActive, SteelbondUiTheme.BgButton);
            }
        }

        private void RebuildActiveTabRows()
        {
            for (int i = 0; i < _activeRows.Count; i++)
            {
                if (_activeRows[i]?.Root != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(_activeRows[i].Root);
                    else UnityEngine.Object.DestroyImmediate(_activeRows[i].Root);
                }
            }
            _activeRows.Clear();

            if (_voice == null || _scrollContentRt == null) return;

            var list = _voice.GetBindingsByCategory(_activeTab);
            bool isComboTab = _activeTab == VoiceCommandCategory.Combo;
            float rowH = isComboTab ? 124f : 82f;
            float gap = 8f;

            float y = -6f;
            for (int i = 0; i < list.Count; i++)
            {
                var binding = list[i];
                var rowWidgets = BuildSingleActionRow(binding, y, rowH, isComboTab, i);
                _activeRows.Add(rowWidgets);
                y -= (rowH + gap);
            }

            float contentHeight = Mathf.Max(400f, Mathf.Abs(y) + 8f);
            _scrollContentRt.sizeDelta = new Vector2(0f, contentHeight);
            _scrollContentRt.anchoredPosition = Vector2.zero;
        }

        private ActionRowWidgets BuildSingleActionRow(VoiceActionBinding b, float yPos, float rowH, bool isComboTab, int indexInTab)
        {
            string actionId = b.ActionId;
            var card = SteelbondUiPrimitives.CreatePanel(
                $"VoiceRow_{actionId}", _scrollContentRt,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, yPos), new Vector2(-12f, rowH),
                SteelbondUiTheme.BgCard, true, false);

            var rw = new ActionRowWidgets
            {
                ActionId = actionId,
                Root = card.gameObject
            };

            string hotkeyPrefix = isComboTab ? $"[{GetComboHotkey(indexInTab)}] " : string.Empty;
            string titleStr = $"{hotkeyPrefix}<b>{b.DisplayNameVn}</b>  <color=#8EA4BC><size=11>{b.DisplayNameEn} • {b.TargetHint}</size></color>";

            var nameRt = SteelbondUiPrimitives.CreateRect("Name", card.rectTransform, new Vector2(0f, 1f), new Vector2(0.72f, 1f), new Vector2(0f, 1f), new Vector2(10f, -6f), new Vector2(-10f, 24f));
            rw.NameText = SteelbondUiPrimitives.CreateText("Txt", nameRt, titleStr, 14, SteelbondUiTheme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Normal, false);

            var badgeRt = SteelbondUiPrimitives.CreateRect("SampleBadge", card.rectTransform, new Vector2(0.70f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-10f, -6f), new Vector2(-10f, 24f));
            rw.SampleBadgeText = SteelbondUiPrimitives.CreateText("Txt", badgeRt, $"Mẫu giọng: {b.RecordedSampleCount}/3", 12, SteelbondUiTheme.TextMuted, TextAnchor.MiddleRight, FontStyle.Bold, false);

            // Second line: Editable Spoken Phrase InputField + [Ghi giọng] + [Xóa] + [▶ Xem chiêu]
            float ctrlY = -36f;
            rw.PhraseInput = CreateInlineInputField(card.rectTransform, new Vector2(10f, ctrlY), new Vector2(216f, 34f), b.SpokenPhrase, newPhrase =>
            {
                _voice?.UpdateBindingPhrase(actionId, newPhrase);
            });

            var recBtn = SteelbondUiPrimitives.CreateButton(
                "RecordPrintBtn", card.rectTransform, "Ghi giọng", 12,
                SteelbondUiTheme.BgButton, SteelbondUiTheme.TextPrimary,
                () => _voice?.StartRecordVoicePrint(actionId),
                out rw.RecordBtnBg, out rw.RecordBtnText);
            var rRt = recBtn.GetComponent<RectTransform>();
            rRt.anchorMin = new Vector2(0f, 1f);
            rRt.anchorMax = new Vector2(0f, 1f);
            rRt.pivot = new Vector2(0f, 1f);
            rRt.anchoredPosition = new Vector2(232f, ctrlY);
            rRt.sizeDelta = new Vector2(96f, 34f);

            var clrBtn = SteelbondUiPrimitives.CreateButton(
                "ClearPrintBtn", card.rectTransform, "Xóa", 12,
                new Color(0.24f, 0.14f, 0.16f, 0.92f), SteelbondUiTheme.TextSecondary,
                () => _voice?.ClearVoicePrints(actionId),
                out _, out _);
            rw.ClearBtn = clrBtn;
            var clRt = clrBtn.GetComponent<RectTransform>();
            clRt.anchorMin = new Vector2(0f, 1f);
            clRt.anchorMax = new Vector2(0f, 1f);
            clRt.pivot = new Vector2(0f, 1f);
            clRt.anchoredPosition = new Vector2(334f, ctrlY);
            clRt.sizeDelta = new Vector2(54f, 34f);

            var playBtn = SteelbondUiPrimitives.CreateButton(
                "ShowcaseMoveBtn", card.rectTransform, "▶ Xem chiêu", 13,
                SteelbondUiTheme.AccentCobalt, Color.white,
                () => _voice?.TriggerActionById(actionId, isShowcase: true),
                out _, out _);
            var pRt = playBtn.GetComponent<RectTransform>();
            pRt.anchorMin = new Vector2(1f, 1f);
            pRt.anchorMax = new Vector2(1f, 1f);
            pRt.pivot = new Vector2(1f, 1f);
            pRt.anchoredPosition = new Vector2(-10f, ctrlY);
            pRt.sizeDelta = new Vector2(138f, 34f);

            // Third line on Combo Tab: Interactive 3-Step Combo Builder!
            if (isComboTab)
            {
                int stepCount = (b.ComboSteps != null && b.ComboSteps.Length > 0) ? Mathf.Min(3, b.ComboSteps.Length) : 3;
                rw.ComboStepTexts = new UnityEngine.UI.Text[stepCount];

                var lblRt = SteelbondUiPrimitives.CreateRect("StepsLbl", card.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(10f, 10f), new Vector2(82f, 32f));
                SteelbondUiPrimitives.CreateText("Txt", lblRt, "CHUỖI ĐÒN:", 11, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleLeft, FontStyle.Bold, false);

                float stepW = 144f;
                float stepGap = 6f;
                for (int s = 0; s < stepCount; s++)
                {
                    int stepIndex = s;
                    VoiceActionKind kind = (b.ComboSteps != null && s < b.ComboSteps.Length)
                        ? b.ComboSteps[s]
                        : VoiceActionKind.LeftJab;

                    var stepBtn = SteelbondUiPrimitives.CreateButton(
                        $"ComboStep_{s}", card.rectTransform,
                        $"{s + 1}. {GetActionKindShortVn(kind)} ▾", 11,
                        SteelbondUiTheme.BgTrack, SteelbondUiTheme.AccentCyan,
                        () => CycleComboStep(actionId, stepIndex),
                        out _, out var stTxt);
                    stTxt.resizeTextForBestFit = true;
                    stTxt.resizeTextMinSize = 10;
                    stTxt.resizeTextMaxSize = 12;
                    rw.ComboStepTexts[s] = stTxt;

                    var sRt = stepBtn.GetComponent<RectTransform>();
                    sRt.anchorMin = new Vector2(0f, 0f);
                    sRt.anchorMax = new Vector2(0f, 0f);
                    sRt.pivot = new Vector2(0f, 0f);
                    sRt.anchoredPosition = new Vector2(96f + s * (stepW + stepGap), 10f);
                    sRt.sizeDelta = new Vector2(stepW, 32f);
                }
            }

            return rw;
        }

        private void CycleComboStep(string actionId, int stepIndex)
        {
            if (_voice == null) return;
            var b = _voice.GetBindingById(actionId);
            if (b == null) return;

            var steps = (b.ComboSteps != null && b.ComboSteps.Length >= 3)
                ? (VoiceActionKind[])b.ComboSteps.Clone()
                : new[] { VoiceActionKind.LeftJab, VoiceActionKind.RightCross, VoiceActionKind.LeftHook };

            if (stepIndex < 0 || stepIndex >= steps.Length) return;

            int curIdx = Array.IndexOf(EditableComboCyclePool, steps[stepIndex]);
            int nextIdx = (curIdx + 1) % EditableComboCyclePool.Length;
            steps[stepIndex] = EditableComboCyclePool[nextIdx];
            _voice.UpdateComboSteps(actionId, steps);
            RefreshState();
        }

        private static UnityEngine.UI.InputField CreateInlineInputField(
            Transform parent, Vector2 pos, Vector2 size, string initialText, Action<string> onEndEdit)
        {
            var bg = SteelbondUiPrimitives.CreatePanel(
                "PhraseInput", parent,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                pos, size, SteelbondUiTheme.BgTrack, false, true);
            var input = bg.gameObject.AddComponent<UnityEngine.UI.InputField>();

            var txt = SteelbondUiPrimitives.CreateText("Text", bg.rectTransform, initialText ?? string.Empty, 13, SteelbondUiTheme.AccentAmber, TextAnchor.MiddleLeft, FontStyle.Normal, false);
            txt.supportRichText = false;
            txt.rectTransform.offsetMin = new Vector2(8f, 2f);
            txt.rectTransform.offsetMax = new Vector2(-8f, -2f);

            var ph = SteelbondUiPrimitives.CreateText("Placeholder", bg.rectTransform, "Khẩu lệnh...", 12, SteelbondUiTheme.TextMuted, TextAnchor.MiddleLeft, FontStyle.Italic, false);
            ph.rectTransform.offsetMin = new Vector2(8f, 2f);
            ph.rectTransform.offsetMax = new Vector2(-8f, -2f);

            input.textComponent = txt;
            input.placeholder = ph;
            input.targetGraphic = bg;
            input.SetTextWithoutNotify(initialText ?? string.Empty);
            if (onEndEdit != null)
            {
                input.onEndEdit.AddListener(val => onEndEdit(val));
            }
            return input;
        }

        private static string GetComboHotkey(int idx)
        {
            switch (idx)
            {
                case 0: return "6";
                case 1: return "7";
                case 2: return "8";
                case 3: return "9";
                case 4: return "0";
                default: return "-";
            }
        }

        public static string GetActionKindShortVn(VoiceActionKind kind)
        {
            switch (kind)
            {
                case VoiceActionKind.LeftJab: return "Đấm Trái";
                case VoiceActionKind.RightCross: return "Đấm Phải";
                case VoiceActionKind.LeftHook: return "Móc Trái";
                case VoiceActionKind.RightHook: return "Móc Phải";
                case VoiceActionKind.Uppercut: return "Móc Ngược";
                case VoiceActionKind.BodyRip: return "Ép Thân";
                case VoiceActionKind.OverdriveHaymaker: return "Tất Sát";
                case VoiceActionKind.LowLegKick: return "Đá Quét Trụ";
                case VoiceActionKind.FrontPushKick: return "Đạp Thẳng";
                case VoiceActionKind.RoundhouseKick: return "Đá Vòng Cầu";
                case VoiceActionKind.KneeStrike: return "Lên Gối";
                case VoiceActionKind.HighGuard: return "Thủ Cao";
                case VoiceActionKind.LowGuard: return "Thủ Thấp";
                case VoiceActionKind.SlipLeft: return "Né Trái";
                case VoiceActionKind.SlipRight: return "Né Phải";
                default: return kind.ToString();
            }
        }
    }
}

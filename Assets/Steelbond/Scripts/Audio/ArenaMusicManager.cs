using Steelbond.Core;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Steelbond.Audio
{
    public enum MusicContext
    {
        Hangar = 0,
        Fight = 1,
        Overdrive = 2,
        Climax = 3,
        SlowMoReplay = 4
    }

    /// <summary>
    /// Wave 20 — Real Steel Industrial Boxing Rock BGM Controller (2D, bypassReverbZones = true).
    /// Loads Assets/Audio/Music/Steelbond_ArenaTheme.wav cleanly (with a zero-dependency fallback synth loop),
    /// drives smooth context-aware volume + low-pass filtering (Hangar -5dB @ 2400Hz -> Fight 0dB -> Overdrive/Climax +1.5dB),
    /// ducks cleanly by -9dB whenever the [V] Voice Mic is active, and supports [F12] / UI mute + volume control.
    /// </summary>
    [DisallowMultipleComponent]
    public class ArenaMusicManager : MonoBehaviour
    {
        public const string ThemeAssetPath = "Assets/Audio/Music/Steelbond_ArenaTheme.wav";

        public static ArenaMusicManager Instance { get; private set; }

        [Header("BGM Source & Mix")]
        public AudioClip ThemeClip;
        [Range(0f, 1f)] public float BaseVolume = 0.42f;
        public bool AutoPlayOnStart = true;
        public bool EnableMuteHotkeyF12 = true;

        public MusicContext CurrentContext { get; private set; } = MusicContext.Hangar;
        public bool IsMuted { get; private set; }
        public bool IsMicDucked { get; private set; }
        public float UserVolume { get; private set; } = 1.0f;
        public bool IsPlaying => _musicSource != null && _musicSource.isPlaying;
        public float ActiveCutoffHz => _currentCutoffHz;
        public float ActiveOutputVolume => _musicSource != null ? _musicSource.volume : 0f;

        private AudioSource _musicSource;
        private AudioLowPassFilter _lowPass;
        private AudioClip _fallbackClip;

        private float _targetContextGain = 0.56f;   // Hangar ~ -5 dB
        private float _targetCutoffHz = 2400f;
        private float _currentGain = 0.56f;
        private float _currentCutoffHz = 2400f;
        private float _currentDuckGain = 1.0f;

        public static ArenaMusicManager EnsureExists()
        {
            if (Instance != null) return Instance;
            var existing = FindAnyObjectByType<ArenaMusicManager>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }
            var go = new GameObject("ArenaMusicManager");
            Instance = go.AddComponent<ArenaMusicManager>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            InitializeAudioComponents();
            ResolveThemeClip();
        }

        private void OnEnable()
        {
            Instance = this;
            CombatEvents.OnGamePhaseChanged += HandleGamePhaseChanged;
            CombatEvents.OnSlowMoReplayStarted += HandleSlowMoReplayStarted;
            CombatEvents.OnSlowMoReplayEnded += HandleSlowMoReplayEnded;
        }

        private void OnDisable()
        {
            CombatEvents.OnGamePhaseChanged -= HandleGamePhaseChanged;
            CombatEvents.OnSlowMoReplayStarted -= HandleSlowMoReplayStarted;
            CombatEvents.OnSlowMoReplayEnded -= HandleSlowMoReplayEnded;
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            SetMusicContext(CurrentContext);
            if (AutoPlayOnStart)
            {
                StartPlayback();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_fallbackClip != null)
            {
                if (Application.isPlaying) Destroy(_fallbackClip);
                else DestroyImmediate(_fallbackClip);
                _fallbackClip = null;
            }
        }

        public void SetMusicContext(MusicContext ctx)
        {
            CurrentContext = ctx;
            switch (ctx)
            {
                case MusicContext.Hangar:
                    _targetContextGain = 0.562f; // -5.0 dB
                    _targetCutoffHz = 2400f;
                    break;
                case MusicContext.Fight:
                    _targetContextGain = 1.000f; // 0.0 dB full energy
                    _targetCutoffHz = 22000f;
                    break;
                case MusicContext.Overdrive:
                case MusicContext.Climax:
                    _targetContextGain = 1.188f; // +1.5 dB bright peak energy
                    _targetCutoffHz = 22000f;
                    break;
                case MusicContext.SlowMoReplay:
                    _targetContextGain = 0.720f; // subtle atmospheric dip
                    _targetCutoffHz = 4200f;
                    break;
            }
        }

        /// <summary>
        /// Cleanly ducks BGM by -9 dB whenever the [V] Voice Mic is actively listening
        /// so industrial rock percussion never interferes with voice recognition.
        /// </summary>
        public void SetVoiceMicDucking(bool micActive)
        {
            IsMicDucked = micActive;
        }

        public void ToggleMute()
        {
            IsMuted = !IsMuted;
            ApplyCurrentMix();
        }

        public void SetMuted(bool muted)
        {
            IsMuted = muted;
            ApplyCurrentMix();
        }

        public void SetVolume(float volume01)
        {
            UserVolume = Mathf.Clamp01(volume01);
            ApplyCurrentMix();
        }

        public void StartPlayback()
        {
            InitializeAudioComponents();
            ResolveThemeClip();
            if (_musicSource == null || _musicSource.clip == null) return;
            if (!_musicSource.isPlaying)
                _musicSource.Play();
        }

        private void Update()
        {
            if (EnableMuteHotkeyF12 && CheckF12Pressed())
            {
                ToggleMute();
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (dt <= 0f) return;

            float smooth = 1f - Mathf.Exp(-5.5f * dt);
            _currentGain = Mathf.Lerp(_currentGain, _targetContextGain, smooth);
            _currentCutoffHz = Mathf.Lerp(_currentCutoffHz, _targetCutoffHz, smooth);

            float targetDuck = IsMicDucked ? 0.3548f : 1.0f; // -9.0 dB when mic listens
            _currentDuckGain = Mathf.Lerp(_currentDuckGain, targetDuck, 1f - Mathf.Exp(-12f * dt));

            ApplyCurrentMix();
        }

        private void ApplyCurrentMix()
        {
            if (_musicSource != null)
            {
                _musicSource.mute = IsMuted;
                _musicSource.volume = IsMuted
                    ? 0f
                    : Mathf.Clamp01(BaseVolume * UserVolume * _currentGain * _currentDuckGain);
            }
            if (_lowPass != null)
            {
                _lowPass.cutoffFrequency = Mathf.Clamp(_currentCutoffHz, 600f, 22000f);
            }
        }

        private void InitializeAudioComponents()
        {
            if (_musicSource == null)
            {
                _musicSource = GetComponent<AudioSource>();
                if (_musicSource == null)
                    _musicSource = gameObject.AddComponent<AudioSource>();
            }
            _musicSource.playOnAwake = false;
            _musicSource.loop = true;
            _musicSource.spatialBlend = 0f;
            _musicSource.bypassReverbZones = true;
            _musicSource.bypassEffects = false;
            _musicSource.priority = 32;

            if (_lowPass == null)
            {
                _lowPass = GetComponent<AudioLowPassFilter>();
                if (_lowPass == null)
                    _lowPass = gameObject.AddComponent<AudioLowPassFilter>();
            }
            _lowPass.cutoffFrequency = _currentCutoffHz;
            _lowPass.lowpassResonanceQ = 1.0f;
        }

        private void ResolveThemeClip()
        {
            if (ThemeClip == null)
            {
                ThemeClip = Resources.Load<AudioClip>("Steelbond_ArenaTheme");
            }
#if UNITY_EDITOR
            if (ThemeClip == null)
            {
                ThemeClip = AssetDatabase.LoadAssetAtPath<AudioClip>(ThemeAssetPath);
            }
#endif
            if (ThemeClip == null)
            {
                if (_fallbackClip == null)
                    _fallbackClip = BuildCleanFallbackPulseLoop();
                _musicSource.clip = _fallbackClip;
            }
            else
            {
                _musicSource.clip = ThemeClip;
            }
        }

        private void HandleGamePhaseChanged(GameMatchPhase prev, GameMatchPhase next)
        {
            switch (next)
            {
                case GameMatchPhase.HangarInspect:
                case GameMatchPhase.PitStopRepair:
                case GameMatchPhase.MatchResult:
                    SetMusicContext(MusicContext.Hangar);
                    break;
                case GameMatchPhase.RoundIntro:
                case GameMatchPhase.Fighting:
                case GameMatchPhase.KnockdownCount:
                    SetMusicContext(MusicContext.Fight);
                    break;
                case GameMatchPhase.SlowMoReplay:
                    SetMusicContext(MusicContext.SlowMoReplay);
                    break;
            }
        }

        private void HandleSlowMoReplayStarted(AttackHitInfo hit, float slowMoScale)
        {
            SetMusicContext(MusicContext.SlowMoReplay);
        }

        private void HandleSlowMoReplayEnded()
        {
            if (CurrentContext == MusicContext.SlowMoReplay)
                SetMusicContext(MusicContext.Fight);
        }

        private static bool CheckF12Pressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) return kb.f12Key.wasPressedThisFrame;
#endif
            return Input.GetKeyDown(KeyCode.F12);
        }

        /// <summary>
        /// Clean high-passed rhythmic D-minor synth-pulse fallback if the .wav asset is absent in a standalone build.
        /// </summary>
        private static AudioClip BuildCleanFallbackPulseLoop()
        {
            const int sr = 44100;
            const float beat = 60f / 126f;
            float dur = beat * 8f;
            int len = Mathf.RoundToInt(sr * dur);
            float[] samples = new float[len];
            float hpPrevIn = 0f;
            float hpPrevOut = 0f;
            float hpAlpha = 0.992f; // > 55 Hz clean DC/hum removal

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                float beatPos = (t / beat) % 1f;
                float stepPos = ((t * 2f) / beat) % 1f;
                float kickEnv = Mathf.Exp(-beatPos * 14f);
                float kickFreq = Mathf.Lerp(135f, 52f, Mathf.Clamp01(beatPos * 12f));
                float kick = Mathf.Sin(2f * Mathf.PI * kickFreq * beatPos * beat) * kickEnv * 0.45f;

                float bassHz = ((int)(t / (beat * 2f)) % 4) switch
                {
                    0 => 73.42f,  // D2
                    1 => 87.31f,  // F2
                    2 => 98.00f,  // G2
                    _ => 110.00f  // A2
                };
                float bassEnv = Mathf.Exp(-stepPos * 6.5f);
                float bass = (Mathf.Sin(2f * Mathf.PI * bassHz * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * bassHz * 2f * t) * 0.25f) * bassEnv * 0.36f;

                float raw = (float)System.Math.Tanh((kick + bass) * 1.2);
                float hp = hpAlpha * (hpPrevOut + raw - hpPrevIn);
                hpPrevIn = raw;
                hpPrevOut = hp;
                samples[i] = hp * 0.70f;
            }

            var clip = AudioClip.Create("Steelbond_ArenaTheme_Fallback", len, 1, sr, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}

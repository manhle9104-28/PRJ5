using System;
using System.Collections.Generic;
using Steelbond.Core;
using UnityEngine;

namespace Steelbond.Audio
{
    /// <summary>
    /// Zero-dependency procedural industrial audio synthesizer for STEELBOND.
    /// Generates all metallic impacts, guard clangs, armor rips, hydraulic servos, boxing bells,
    /// knockdown thuds, referee counts, overheat klaxons, pit-stop repair tools, voice radio cues,
    /// and seamless underground arena ambience loops at startup.
    /// Auto-subscribes to CombatEvents and registers in ServiceHub as ICombatAudio.
    /// </summary>
    [DisallowMultipleComponent]
    public class ProceduralCombatAudio : MonoBehaviour, ICombatAudio
    {
        private const int SampleRate = 44100;
        private const int VoicePoolSize = 12;

        [Header("Master Volume Mix")]
        [Range(0f, 1f)] public float MasterVolume = 0.85f;
        [Range(0f, 1f)] public float SfxVolume = 0.90f;
        [Range(0f, 1f)] public float AmbienceVolume = 0.08f;
        public bool PlayAmbienceOnStart = false;

        private AudioSource[] _sfxPool;
        private AudioSource _ambienceSource;
        private int _voiceCursor;

        // Synthesized procedural clips
        private AudioClip _clipLightJab;
        private AudioClip _clipHeavyCrunch;
        private AudioClip _clipOverdriveClang;
        private AudioClip _clipGuardBlock;
        private AudioClip _clipArmorDetach;
        private AudioClip _clipPunchWhoosh;
        private AudioClip _clipKickWhoosh;
        private AudioClip _clipServoWhir;
        private AudioClip _clipBootStomp;
        private AudioClip _clipHeavyWindupWhine;
        private AudioClip _clipCounterBreakerClang;
        private AudioClip _clipGuardCrushShatter;
        private AudioClip _clipKnockdownThud;
        private AudioClip _clipSteelCableTwang;
        private AudioClip _clipBootScrape;
        private AudioClip _clipJawShockwave;
        private AudioClip _clipFistClashGong;
        private AudioClip _clipPerfectParryRing;
        private AudioClip _clipArmorShatterMetal;
        private AudioClip _clipArmorShatterGlass;
        private AudioClip _clipBellSingle;
        private AudioClip _clipBellTriple;
        private AudioClip _clipRefCountBeep;
        private AudioClip _clipOverheatKlaxon;
        private AudioClip _clipRepairWeld;
        private AudioClip _clipRepairRatchet;
        private AudioClip _clipRepairCoolant;
        private AudioClip _clipRepairCalibrate;
        private AudioClip _clipRepairFail;
        private AudioClip _clipVoiceAck;
        private AudioClip _clipAmbienceDry;
        private AudioClip _clipAmbienceOil;
        private AudioClip _clipAmbienceRain;

        private readonly List<AudioClip> _ownedClips = new List<AudioClip>(24);
        private ArenaHazardMode _currentHazard = ArenaHazardMode.Dry;

        // Deduplication & cooldown guards
        private int _lastHitFrame = -1;
        private float _lastHitTimestamp = -1f;
        private int _lastArmorFrame = -1;
        private float _lastKlaxonTime = -10f;
        private float _lastRefBeepTime = -10f;
        private float _lastVoiceAckTime = -10f;
        private readonly float[] _lastFootstepTime = { -10f, -10f };

        private void Awake()
        {
            InitializeSources();
            SynthesizeAllClips();
            ServiceHub.Register<ICombatAudio>(this);
        }

        private void OnEnable()
        {
            ServiceHub.Register<ICombatAudio>(this);
            CombatEvents.OnHitLanded += HandleHitLanded;
            CombatEvents.OnArmorDetached += HandleArmorDetached;
            CombatEvents.OnKnockdownStarted += HandleKnockdownStarted;
            CombatEvents.OnKnockdownCountTicked += HandleKnockdownCountTicked;
            CombatEvents.OnRoundChanged += HandleRoundChanged;
            CombatEvents.OnMatchEnded += HandleMatchEnded;
            CombatEvents.OnVoiceCommandRecognized += HandleVoiceRecognized;
            CombatEvents.OnVoiceActionRecognized += HandleVoiceActionRecognized;
            CombatEvents.OnShowcaseActionRequested += HandleShowcaseActionRequested;
            CombatEvents.OnArenaHazardChanged += HandleArenaHazardChanged;
            CombatEvents.OnVitalsUpdated += HandleVitalsUpdated;
            CombatEvents.OnPitStopCompleted += HandlePitStopCompleted;
            CombatEvents.OnFootstepPlanted += HandleFootstepPlanted;
            CombatEvents.OnHeavyWindupStarted += HandleHeavyWindupStarted;
            CombatEvents.OnCounterBreakerLanded += HandleCounterBreakerLanded;
            CombatEvents.OnGuardCrushed += HandleGuardCrushed;
            CombatEvents.OnUnderdogSurgeChanged += HandleUnderdogSurgeChanged;
        }

        private void OnDisable()
        {
            CombatEvents.OnHitLanded -= HandleHitLanded;
            CombatEvents.OnArmorDetached -= HandleArmorDetached;
            CombatEvents.OnKnockdownStarted -= HandleKnockdownStarted;
            CombatEvents.OnKnockdownCountTicked -= HandleKnockdownCountTicked;
            CombatEvents.OnRoundChanged -= HandleRoundChanged;
            CombatEvents.OnMatchEnded -= HandleMatchEnded;
            CombatEvents.OnVoiceCommandRecognized -= HandleVoiceRecognized;
            CombatEvents.OnVoiceActionRecognized -= HandleVoiceActionRecognized;
            CombatEvents.OnShowcaseActionRequested -= HandleShowcaseActionRequested;
            CombatEvents.OnArenaHazardChanged -= HandleArenaHazardChanged;
            CombatEvents.OnVitalsUpdated -= HandleVitalsUpdated;
            CombatEvents.OnPitStopCompleted -= HandlePitStopCompleted;
            CombatEvents.OnFootstepPlanted -= HandleFootstepPlanted;
            CombatEvents.OnHeavyWindupStarted -= HandleHeavyWindupStarted;
            CombatEvents.OnCounterBreakerLanded -= HandleCounterBreakerLanded;
            CombatEvents.OnGuardCrushed -= HandleGuardCrushed;
            CombatEvents.OnUnderdogSurgeChanged -= HandleUnderdogSurgeChanged;
        }

        private void Start()
        {
            if (PlayAmbienceOnStart)
            {
                SetArenaAmbience(_currentHazard);
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _ownedClips.Count; i++)
            {
                if (_ownedClips[i] != null) Destroy(_ownedClips[i]);
            }
            _ownedClips.Clear();
            ServiceHub.Unregister<ICombatAudio>(this);
        }

        public void PlayImpact(AttackHitInfo hitInfo)
        {
            if (Time.frameCount == _lastHitFrame && Mathf.Approximately(hitInfo.Timestamp, _lastHitTimestamp))
                return;
            _lastHitFrame = Time.frameCount;
            _lastHitTimestamp = hitInfo.Timestamp;

            Vector3 pos = hitInfo.HitPoint;
            if (hitInfo.WasBlocked)
            {
                PlayClip(_clipGuardBlock, pos, 0.78f, UnityEngine.Random.Range(0.94f, 1.08f));
                return;
            }

            if (hitInfo.Attack == AttackType.OverdriveHaymaker || hitInfo.WasCritical || hitInfo.CausedKnockdown)
            {
                PlayClip(_clipOverdriveClang, pos, 1.0f, UnityEngine.Random.Range(0.95f, 1.03f));
            }
            else if (hitInfo.FinalDamage >= 12f || hitInfo.Attack == AttackType.Uppercut ||
                     hitInfo.Attack == AttackType.LeftHook || hitInfo.Attack == AttackType.RightHook ||
                     hitInfo.Attack == AttackType.BodyRip)
            {
                PlayClip(_clipHeavyCrunch, pos, 0.90f, UnityEngine.Random.Range(0.92f, 1.06f));
            }
            else
            {
                PlayClip(_clipLightJab, pos, 0.78f, UnityEngine.Random.Range(0.94f, 1.12f));
            }
        }

        public void PlayArmorDetach(Vector3 position, BodyPartId part)
        {
            if (Time.frameCount == _lastArmorFrame) return;
            _lastArmorFrame = Time.frameCount;
            PlayClip(_clipArmorDetach, position, 0.92f, UnityEngine.Random.Range(0.92f, 1.08f));
        }

        public void PlayServoWhir(Vector3 position, float intensity01)
        {
            float t = Mathf.Clamp01(intensity01);
            PlayClip(_clipServoWhir, position, Mathf.Lerp(0.28f, 0.62f, t), Mathf.Lerp(0.86f, 1.22f, t));
        }

        public void PlayPunchWhoosh(Vector3 position, AttackType attack)
        {
            int idx = (int)attack;
            if (idx >= 7)
            {
                PlayKickWhoosh(position, heavy: idx >= 9);
                return;
            }
            bool heavy = attack == AttackType.OverdriveHaymaker || attack == AttackType.Uppercut ||
                         attack == AttackType.LeftHook || attack == AttackType.RightHook;
            PlayClip(_clipPunchWhoosh, position, heavy ? 0.65f : 0.45f, heavy ? 0.85f : 1.08f);
        }

        public void PlayKickWhoosh(Vector3 position, bool heavy)
        {
            PlayClip(_clipKickWhoosh, position, heavy ? 0.78f : 0.60f, heavy ? 0.88f : 1.06f);
        }

        /// <summary>
        /// Plays immediate crisp hydraulic/whoosh audio feedback during Hangar / Voice Studio move showcases.
        /// </summary>
        public void PlayShowcaseMoveCue(Vector3 position, bool isKick, bool isDefense, bool isHeavy)
        {
            if (isDefense)
            {
                PlayServoWhir(position, isHeavy ? 0.85f : 0.60f);
                return;
            }
            if (isKick)
            {
                PlayKickWhoosh(position, isHeavy);
            }
            else
            {
                PlayClip(_clipPunchWhoosh, position, isHeavy ? 0.72f : 0.54f, isHeavy ? 0.84f : 1.06f);
            }
        }

        public void PlayKnockdownThud(Vector3 position)
        {
            PlayClip(_clipKnockdownThud, position, 1.0f, UnityEngine.Random.Range(0.95f, 1.02f));
        }

        public void PlayBootStomp(Vector3 position, float heaviness01)
        {
            float h = Mathf.Clamp01(heaviness01);
            PlayClip(_clipBootStomp, position, Mathf.Lerp(0.24f, 0.56f, h), Mathf.Lerp(1.06f, 0.86f, h));
        }

        public void PlayHeavyWindupWhine(Vector3 position, float windupDuration)
        {
            float pitch = Mathf.Clamp(0.42f / Mathf.Max(0.22f, windupDuration), 0.78f, 1.28f);
            PlayClip(_clipHeavyWindupWhine, position, 0.62f, pitch);
        }

        public void PlayCounterBreakerClang(Vector3 position)
        {
            PlayClip(_clipCounterBreakerClang, position, 1.0f, UnityEngine.Random.Range(0.96f, 1.04f));
        }

        public void PlayGuardCrushShatter(Vector3 position)
        {
            PlayClip(_clipGuardCrushShatter, position, 0.96f, UnityEngine.Random.Range(0.95f, 1.03f));
        }

        public void PlaySteelCableTwang(Vector3 position, float intensity01 = 1f)
        {
            float t = Mathf.Clamp01(intensity01);
            PlayClip(_clipSteelCableTwang, position, Mathf.Lerp(0.42f, 0.92f, t), UnityEngine.Random.Range(0.90f, 1.10f));
        }

        public void PlayBootScrape(Vector3 position, float intensity01 = 1f)
        {
            float t = Mathf.Clamp01(intensity01);
            PlayClip(_clipBootScrape, position, Mathf.Lerp(0.35f, 0.78f, t), UnityEngine.Random.Range(0.92f, 1.12f));
        }

        public void PlayJawShockwave(Vector3 position, float intensity01 = 1f)
        {
            float t = Mathf.Clamp01(intensity01);
            PlayClip(_clipJawShockwave, position, Mathf.Lerp(0.75f, 1.0f, t), UnityEngine.Random.Range(0.95f, 1.03f));
        }

        public void PlayFistClashGong(Vector3 pos)
        {
            PlayClip(_clipFistClashGong, pos, 1.0f, UnityEngine.Random.Range(0.96f, 1.04f));
        }

        public void PlayPerfectParryRing(Vector3 pos)
        {
            PlayClip(_clipPerfectParryRing, pos, 0.96f, UnityEngine.Random.Range(0.97f, 1.05f));
        }

        public void PlayArmorShatterCrack(Vector3 pos, bool isVisorGlass, float intensity01 = 1f)
        {
            float t = Mathf.Clamp01(intensity01);
            AudioClip clip = isVisorGlass ? _clipArmorShatterGlass : _clipArmorShatterMetal;
            PlayClip(clip, pos, Mathf.Lerp(0.55f, 1.0f, t), UnityEngine.Random.Range(0.93f, 1.09f));
        }

        public void PlayOverheatAlarm(Vector3 position, float heat01)
        {
            if (Time.unscaledTime - _lastKlaxonTime < 2.2f) return;
            _lastKlaxonTime = Time.unscaledTime;
            float t = Mathf.Clamp01(heat01);
            PlayClip(_clipOverheatKlaxon, position, Mathf.Lerp(0.45f, 0.78f, t), Mathf.Lerp(0.96f, 1.14f, t), spatial: false);
        }

        public void PlayRefereeCount(int count)
        {
            if (Time.unscaledTime - _lastRefBeepTime < 0.35f) return;
            _lastRefBeepTime = Time.unscaledTime;
            float pitch = Mathf.Lerp(0.92f, 1.38f, Mathf.Clamp01((count - 1) / 9f));
            PlayClip(_clipRefCountBeep, Vector3.zero, 0.76f, pitch, spatial: false);
        }

        public void PlayBell(bool isMatchEnd)
        {
            PlayClip(isMatchEnd ? _clipBellTriple : _clipBellSingle, Vector3.zero, 0.90f, 1.0f, spatial: false);
        }

        public void PlayRepairCue(RepairErrorType errorType, bool success)
        {
            if (!success)
            {
                PlayClip(_clipRepairFail, Vector3.zero, 0.65f, 1.0f, spatial: false);
                return;
            }

            switch (errorType)
            {
                case RepairErrorType.ArmorCrackWeld:
                    PlayClip(_clipRepairWeld, Vector3.zero, 0.72f, UnityEngine.Random.Range(0.95f, 1.08f), spatial: false);
                    break;
                case RepairErrorType.HydraulicLeakBalance:
                    PlayClip(_clipRepairRatchet, Vector3.zero, 0.70f, 0.94f, spatial: false);
                    break;
                case RepairErrorType.CoreCoolantPurge:
                    PlayClip(_clipRepairCoolant, Vector3.zero, 0.74f, UnityEngine.Random.Range(0.95f, 1.05f), spatial: false);
                    break;
                case RepairErrorType.JointHotSwap:
                    PlayClip(_clipRepairRatchet, Vector3.zero, 0.75f, 1.10f, spatial: false);
                    break;
                default:
                    PlayClip(_clipRepairCalibrate, Vector3.zero, 0.78f, 1.0f, spatial: false);
                    break;
            }
        }

        public void PlayVoiceAck(string commandId)
        {
            if (Time.unscaledTime - _lastVoiceAckTime < 0.25f) return;
            _lastVoiceAckTime = Time.unscaledTime;
            PlayClip(_clipVoiceAck, Vector3.zero, 0.72f, 1.0f, spatial: false);
        }

        public void SetArenaAmbience(ArenaHazardMode hazardMode)
        {
            _currentHazard = hazardMode;
            if (_ambienceSource == null) return;

            // Wave 20 Hum Elimination: zero low-frequency mains-hum drone in Dry/OilSlick;
            // only play crisp >=110Hz high-passed rain patter during Rain mode (bypassing Hangar reverb!).
            if (hazardMode != ArenaHazardMode.Rain)
            {
                if (_ambienceSource.isPlaying) _ambienceSource.Stop();
                _ambienceSource.volume = 0f;
                return;
            }

            if (_ambienceSource.clip != _clipAmbienceRain)
            {
                _ambienceSource.clip = _clipAmbienceRain;
                _ambienceSource.Play();
            }
            else if (!_ambienceSource.isPlaying)
            {
                _ambienceSource.Play();
            }

            _ambienceSource.volume = Mathf.Clamp01(MasterVolume * AmbienceVolume * 1.15f);
        }

        private void PlayClip(AudioClip clip, Vector3 position, float volume, float pitch, bool spatial = true)
        {
            if (clip == null || _sfxPool == null || _sfxPool.Length == 0) return;

            AudioSource src = _sfxPool[_voiceCursor];
            _voiceCursor = (_voiceCursor + 1) % _sfxPool.Length;

            src.transform.position = position;
            src.spatialBlend = spatial ? 0.55f : 0.0f;
            src.pitch = pitch;
            src.volume = Mathf.Clamp01(volume * SfxVolume * MasterVolume);
            src.clip = clip;
            src.Play();
        }

        private void InitializeSources()
        {
            if (_sfxPool != null) return;

            var poolRoot = new GameObject("SteelbondAudioVoices");
            poolRoot.transform.SetParent(transform, false);

            _sfxPool = new AudioSource[VoicePoolSize];
            for (int i = 0; i < VoicePoolSize; i++)
            {
                var voiceGo = new GameObject($"Voice_{i}");
                voiceGo.transform.SetParent(poolRoot.transform, false);
                var src = voiceGo.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0.55f;
                src.reverbZoneMix = 0.35f;
                src.minDistance = 2.5f;
                src.maxDistance = 28f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                _sfxPool[i] = src;
            }

            var ambGo = new GameObject("ArenaAmbienceLoop");
            ambGo.transform.SetParent(poolRoot.transform, false);
            _ambienceSource = ambGo.AddComponent<AudioSource>();
            _ambienceSource.playOnAwake = false;
            _ambienceSource.loop = true;
            _ambienceSource.spatialBlend = 0f;
            _ambienceSource.bypassReverbZones = true;
            _ambienceSource.volume = 0f;
        }

        private void SynthesizeAllClips()
        {
            _clipLightJab = Track(BuildLightJabClip());
            _clipHeavyCrunch = Track(BuildHeavyCrunchClip());
            _clipOverdriveClang = Track(BuildOverdriveClangClip());
            _clipGuardBlock = Track(BuildGuardBlockClip());
            _clipArmorDetach = Track(BuildArmorDetachClip());
            _clipPunchWhoosh = Track(BuildPunchWhooshClip());
            _clipKickWhoosh = Track(BuildKickWhooshClip());
            _clipServoWhir = Track(BuildServoWhirClip());
            _clipBootStomp = Track(BuildBootStompClip());
            _clipHeavyWindupWhine = Track(BuildHeavyWindupWhineClip());
            _clipCounterBreakerClang = Track(BuildCounterBreakerClangClip());
            _clipGuardCrushShatter = Track(BuildGuardCrushShatterClip());
            _clipKnockdownThud = Track(BuildKnockdownThudClip());
            _clipSteelCableTwang = Track(BuildSteelCableTwangClip());
            _clipBootScrape = Track(BuildBootScrapeClip());
            _clipJawShockwave = Track(BuildJawShockwaveClip());
            _clipFistClashGong = Track(BuildFistClashGongClip());
            _clipPerfectParryRing = Track(BuildPerfectParryRingClip());
            _clipArmorShatterMetal = Track(BuildArmorShatterClip(isVisorGlass: false));
            _clipArmorShatterGlass = Track(BuildArmorShatterClip(isVisorGlass: true));
            _clipBellSingle = Track(BuildRingBellClip(rings: 1));
            _clipBellTriple = Track(BuildRingBellClip(rings: 3));
            _clipRefCountBeep = Track(BuildRefCountClip());
            _clipOverheatKlaxon = Track(BuildKlaxonClip());
            _clipRepairWeld = Track(BuildRepairWeldClip());
            _clipRepairRatchet = Track(BuildRepairRatchetClip());
            _clipRepairCoolant = Track(BuildRepairCoolantClip());
            _clipRepairCalibrate = Track(BuildRepairCalibrateClip());
            _clipRepairFail = Track(BuildRepairFailClip());
            _clipVoiceAck = Track(BuildVoiceAckClip());
            _clipAmbienceDry = Track(BuildAmbienceLoop("Ambience_Dry", rainMix: 0f, deepHum: 1f));
            _clipAmbienceOil = Track(BuildAmbienceLoop("Ambience_Oil", rainMix: 0.08f, deepHum: 1.25f));
            _clipAmbienceRain = Track(BuildAmbienceLoop("Ambience_Rain", rainMix: 0.65f, deepHum: 0.9f));
        }

        private AudioClip BuildLightJabClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.19f);
            float[] data = new float[len];
            var rng = new System.Random(101);
            float lp = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 22f);
                float subFreq = Mathf.Lerp(145f, 52f, Mathf.Clamp01(t * 9f));
                float thump = Mathf.Sin(2f * Mathf.PI * subFreq * t) * Mathf.Exp(-t * 28f) * 0.68f;
                float metal = (Mathf.Sin(2f * Mathf.PI * 640f * t) * 0.45f
                             + Mathf.Sin(2f * Mathf.PI * 1245f * t) * 0.30f
                             + Mathf.Sin(2f * Mathf.PI * 2390f * t) * 0.22f) * Mathf.Exp(-t * 34f);

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.72f + white * 0.28f;
                float snap = (white - lp) * Mathf.Exp(-t * 58f) * 0.75f;

                data[i] = SoftLimit((thump + metal * 0.55f + snap) * env * 1.4f);
            }
            return CreateClip("SFX_LightJab", data);
        }

        private AudioClip BuildHeavyCrunchClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.36f);
            float[] data = new float[len];
            var rng = new System.Random(202);
            float lp = 0f;
            float phaseSub = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float subFreq = Mathf.Lerp(165f, 34f, Mathf.Pow(Mathf.Clamp01(t / 0.24f), 0.55f));
                phaseSub += 2f * Mathf.PI * subFreq / SampleRate;
                float sub = Mathf.Sin(phaseSub) * Mathf.Exp(-t * 11f) * 0.85f;

                // FM metallic steel crunch
                float fmMod = Mathf.Sin(2f * Mathf.PI * 517f * t) * 3.8f * Mathf.Exp(-t * 15f);
                float metal = Mathf.Sin(2f * Mathf.PI * 332f * t + fmMod) * Mathf.Exp(-t * 14f) * 0.62f;
                float ring = Mathf.Sin(2f * Mathf.PI * 1120f * t) * Mathf.Exp(-t * 22f) * 0.25f;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.82f + white * 0.18f;
                float crunch = (white * 0.55f + lp * 0.45f) * Mathf.Exp(-t * 20f) * 0.65f;

                data[i] = SoftLimit((sub + metal + ring + crunch) * 1.35f);
            }
            return CreateClip("SFX_HeavyCrunch", data);
        }

        private AudioClip BuildOverdriveClangClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.68f);
            float[] data = new float[len];
            var rng = new System.Random(303);
            float phaseSub = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float subFreq = Mathf.Lerp(130f, 28f, Mathf.Pow(Mathf.Clamp01(t / 0.38f), 0.5f));
                phaseSub += 2f * Mathf.PI * subFreq / SampleRate;
                float sub = Mathf.Sin(phaseSub) * Mathf.Exp(-t * 5.8f) * 0.92f;

                // Thunderous anvil-bell metallic FM partials
                float mod = Mathf.Sin(2f * Mathf.PI * 468f * t) * 5.2f * Mathf.Exp(-t * 9f);
                float clang = (Mathf.Sin(2f * Mathf.PI * 220f * t + mod) * 0.50f
                             + Mathf.Sin(2f * Mathf.PI * 495f * t) * 0.35f
                             + Mathf.Sin(2f * Mathf.PI * 912f * t) * 0.28f
                             + Mathf.Sin(2f * Mathf.PI * 1740f * t) * 0.18f) * Mathf.Exp(-t * 6.5f);

                float sparkNoise = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 14f) * 0.45f;
                data[i] = SoftLimit((sub + clang * 0.85f + sparkNoise) * 1.45f);
            }
            return CreateClip("SFX_OverdriveClang", data);
        }

        private AudioClip BuildGuardBlockClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.28f);
            float[] data = new float[len];
            var rng = new System.Random(404);

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                // Clean high-Q steel shield clang
                float ring = (Mathf.Sin(2f * Mathf.PI * 890f * t) * 0.48f
                            + Mathf.Sin(2f * Mathf.PI * 1542f * t) * 0.38f
                            + Mathf.Sin(2f * Mathf.PI * 2685f * t) * 0.25f) * Mathf.Exp(-t * 13f);
                float hit = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 65f) * 0.72f;
                float body = Mathf.Sin(2f * Mathf.PI * 240f * t) * Mathf.Exp(-t * 32f) * 0.30f;

                data[i] = SoftLimit((ring + hit + body) * 1.25f);
            }
            return CreateClip("SFX_GuardBlock", data);
        }

        private AudioClip BuildArmorDetachClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.54f);
            float[] data = new float[len];
            var rng = new System.Random(505);

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                // Bolt snap + metallic screech rip
                float snap = Mathf.Sin(2f * Mathf.PI * 1650f * t) * Mathf.Exp(-t * 45f) * 0.75f;
                float screechFreq = Mathf.Lerp(1400f, 520f, Mathf.Clamp01(t / 0.22f));
                float rip = Mathf.Sin(2f * Mathf.PI * screechFreq * t + Mathf.Sin(2f * Mathf.PI * 210f * t) * 4f)
                          * Mathf.Exp(-t * 11f) * 0.48f;

                // Secondary steel plate bounce clatter at 0.20s and 0.34s
                float clatter = 0f;
                if (t > 0.19f)
                {
                    float tb = t - 0.19f;
                    clatter += (Mathf.Sin(2f * Mathf.PI * 760f * tb) + Mathf.Sin(2f * Mathf.PI * 1310f * tb) * 0.6f)
                             * Mathf.Exp(-tb * 24f) * 0.42f;
                }
                if (t > 0.34f)
                {
                    float tc = t - 0.34f;
                    clatter += Mathf.Sin(2f * Mathf.PI * 980f * tc) * Mathf.Exp(-tc * 32f) * 0.28f;
                }

                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 25f) * 0.45f;
                data[i] = SoftLimit((snap + rip + clatter + noise) * 1.2f);
            }
            return CreateClip("SFX_ArmorDetach", data);
        }

        private AudioClip BuildPunchWhooshClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.21f);
            float[] data = new float[len];
            var rng = new System.Random(606);
            float lp = 0f;
            float phase = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / len;
                float env = Mathf.Sin(u * Mathf.PI);

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float cutoff = Mathf.Lerp(0.08f, 0.36f, env);
                lp += (white - lp) * cutoff;

                float servoFreq = Mathf.Lerp(230f, 640f, u);
                phase += 2f * Mathf.PI * servoFreq / SampleRate;
                float servo = Mathf.Sin(phase) * 0.22f * env;

                data[i] = SoftLimit((lp * 0.95f * env + servo) * 1.15f);
            }
            return CreateClip("SFX_PunchWhoosh", data);
        }

        private AudioClip BuildKickWhooshClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.28f);
            float[] data = new float[len];
            var rng = new System.Random(619);
            float lp = 0f;
            float phase = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / len;
                float env = Mathf.Sin(u * Mathf.PI);

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float cutoff = Mathf.Lerp(0.05f, 0.28f, env);
                lp += (white - lp) * cutoff;

                // Heavy leg hydraulic actuator ramp + whip-air sub thump
                float servoFreq = Mathf.Lerp(140f, 410f, u);
                phase += 2f * Mathf.PI * servoFreq / SampleRate;
                float servo = Mathf.Sin(phase) * 0.26f * env;
                float whipThump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(115f, 44f, u) * t) * env * env * 0.45f;

                data[i] = SoftLimit((lp * 1.15f * env + servo + whipThump) * 1.2f);
            }
            return CreateClip("SFX_KickWhoosh", data);
        }

        private AudioClip BuildServoWhirClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.26f);
            float[] data = new float[len];
            var rng = new System.Random(707);
            float phase = 0f;
            float lp = 0f;

            for (int i = 0; i < len; i++)
            {
                float u = (float)i / len;
                float env = Mathf.Sin(u * Mathf.PI);
                float freq = Mathf.Lerp(180f, 520f, Mathf.SmoothStep(0f, 1f, u));
                phase += 2f * Mathf.PI * freq / SampleRate;
                float motor = (Mathf.Sin(phase) * 0.6f + Mathf.Sin(phase * 2.02f) * 0.25f) * env * 0.42f;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.78f + white * 0.22f;
                float hiss = (white - lp) * env * 0.35f;

                data[i] = SoftLimit(motor + hiss);
            }
            return CreateClip("SFX_ServoWhir", data);
        }

        private AudioClip BuildBootStompClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.32f);
            float[] data = new float[len];
            var rng = new System.Random(733);
            float phaseSub = 0f;
            float lp = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                // 1.5-ton boot landing thud onto diamond-plate steel deck
                float subFreq = Mathf.Lerp(58f, 24f, Mathf.Clamp01(t / 0.18f));
                phaseSub += 2f * Mathf.PI * subFreq / SampleRate;
                float thud = Mathf.Sin(phaseSub) * Mathf.Exp(-t * 13f) * 0.92f;

                // Short damped steel plate ring
                float plateRing = (Mathf.Sin(2f * Mathf.PI * 185f * t) * 0.36f
                                 + Mathf.Sin(2f * Mathf.PI * 412f * t) * 0.18f) * Mathf.Exp(-t * 28f);

                // Brief pneumatic knee-servo compression hiss
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.72f + white * 0.28f;
                float hissEnv = t > 0.02f ? Mathf.Exp(-(t - 0.02f) * 16f) : (t / 0.02f);
                float kneeHiss = (white - lp) * hissEnv * 0.32f;

                data[i] = SoftLimit((thud + plateRing + kneeHiss) * 1.25f);
            }
            return CreateClip("SFX_BootStomp", data);
        }

        private AudioClip BuildHeavyWindupWhineClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.46f);
            float[] data = new float[len];
            var rng = new System.Random(761);
            float phase = 0f;
            float lp = 0f;

            for (int i = 0; i < len; i++)
            {
                float u = (float)i / len;
                float env = Mathf.SmoothStep(0f, 0.18f, u) * (1f - Mathf.SmoothStep(0.82f, 1f, u));
                // Twin-Cities rising hydraulic turbine charge whine
                float freq = Mathf.Lerp(175f, 740f, u * u * 0.7f + u * 0.3f);
                phase += 2f * Mathf.PI * freq / SampleRate;

                float turbine = (Mathf.Sin(phase) * 0.55f
                               + Mathf.Sin(phase * 2.01f) * 0.26f
                               + Mathf.Sin(phase * 3.03f) * 0.14f) * env * 0.65f;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.68f + white * 0.32f;
                float steamValve = (white - lp) * env * 0.42f;

                data[i] = SoftLimit((turbine + steamValve) * 1.15f);
            }
            return CreateClip("SFX_HeavyWindupWhine", data);
        }

        private AudioClip BuildCounterBreakerClangClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.72f);
            float[] data = new float[len];
            var rng = new System.Random(787);
            float phaseSub = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float subFreq = Mathf.Lerp(140f, 30f, Mathf.Pow(Mathf.Clamp01(t / 0.35f), 0.55f));
                phaseSub += 2f * Mathf.PI * subFreq / SampleRate;
                float sub = Mathf.Sin(phaseSub) * Mathf.Exp(-t * 6.0f) * 0.95f;

                // Thunderous steel anvil FM clang + crisp upper bell partials
                float mod = Mathf.Sin(2f * Mathf.PI * 592f * t) * 5.8f * Mathf.Exp(-t * 8.5f);
                float anvil = (Mathf.Sin(2f * Mathf.PI * 282f * t + mod) * 0.52f
                             + Mathf.Sin(2f * Mathf.PI * 618f * t) * 0.38f
                             + Mathf.Sin(2f * Mathf.PI * 1194f * t) * 0.28f
                             + Mathf.Sin(2f * Mathf.PI * 2145f * t) * 0.20f) * Mathf.Exp(-t * 5.4f);

                float arc = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 16f) * 0.52f;
                data[i] = SoftLimit((sub + anvil * 0.90f + arc) * 1.45f);
            }
            return CreateClip("SFX_CounterBreakerClang", data);
        }

        private AudioClip BuildGuardCrushShatterClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.64f);
            float[] data = new float[len];
            var rng = new System.Random(811);
            float lp = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                // Steel shield buckle crunch + descending metallic groan + pressure vent
                float crunchFreq = Mathf.Lerp(520f, 130f, Mathf.Clamp01(t / 0.32f));
                float mod = Mathf.Sin(2f * Mathf.PI * 345f * t) * 4.5f * Mathf.Exp(-t * 10f);
                float buckle = (Mathf.Sin(2f * Mathf.PI * crunchFreq * t + mod) * 0.60f
                              + Mathf.Sin(2f * Mathf.PI * 980f * t) * 0.32f * Mathf.Exp(-t * 18f)) * Mathf.Exp(-t * 7.2f);

                float sub = Mathf.Sin(2f * Mathf.PI * 52f * t) * Mathf.Exp(-t * 8.5f) * 0.80f;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.76f + white * 0.24f;
                float vent = (white - lp * 0.5f) * Mathf.Exp(-t * 8f) * 0.55f;

                data[i] = SoftLimit((buckle + sub + vent) * 1.35f);
            }
            return CreateClip("SFX_GuardCrushShatter", data);
        }

        private AudioClip BuildKnockdownThudClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.74f);
            float[] data = new float[len];
            var rng = new System.Random(808);
            float phaseSub = 0f;
            float lp = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float subFreq = Mathf.Lerp(68f, 24f, Mathf.Clamp01(t / 0.45f));
                phaseSub += 2f * Mathf.PI * subFreq / SampleRate;
                float boom = Mathf.Sin(phaseSub) * Mathf.Exp(-t * 4.8f) * 0.95f;

                // Steel deck slam rattle + secondary bounce at 0.16s
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.88f + white * 0.12f;
                float deckRattle = lp * Mathf.Exp(-t * 9f) * 0.78f;

                float bounce = 0f;
                if (t > 0.16f)
                {
                    float tb = t - 0.16f;
                    bounce = (Mathf.Sin(2f * Mathf.PI * 92f * tb) * 0.55f + Mathf.Sin(2f * Mathf.PI * 380f * tb) * 0.22f)
                           * Mathf.Exp(-tb * 14f);
                }

                // Subtle servo power-down pitch drop
                float powerDown = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(420f, 95f, Mathf.Clamp01(t / 0.65f)) * t)
                                * Mathf.Exp(-t * 5.2f) * 0.18f;

                data[i] = SoftLimit((boom + deckRattle + bounce + powerDown) * 1.35f);
            }
            return CreateClip("SFX_KnockdownThud", data);
        }

        private AudioClip BuildRingBellClip(int rings)
        {
            float duration = rings > 1 ? 1.95f : 1.20f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            float[] strikes = rings > 1 ? new[] { 0.0f, 0.28f, 0.56f } : new[] { 0.0f };
            float baseFreq = 698.46f; // F5 brass boxing bell

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float sum = 0f;
                for (int s = 0; s < strikes.Length; s++)
                {
                    float ts = t - strikes[s];
                    if (ts < 0f) continue;

                    // Authentic inharmonic brass bell overtone ratios
                    float bell = Mathf.Sin(2f * Mathf.PI * baseFreq * ts) * 0.50f * Mathf.Exp(-ts * 2.6f)
                               + Mathf.Sin(2f * Mathf.PI * (baseFreq * 2.00f) * ts) * 0.34f * Mathf.Exp(-ts * 3.8f)
                               + Mathf.Sin(2f * Mathf.PI * (baseFreq * 2.76f) * ts) * 0.24f * Mathf.Exp(-ts * 5.2f)
                               + Mathf.Sin(2f * Mathf.PI * (baseFreq * 4.07f) * ts) * 0.16f * Mathf.Exp(-ts * 7.5f)
                               + Mathf.Sin(2f * Mathf.PI * (baseFreq * 5.42f) * ts) * 0.10f * Mathf.Exp(-ts * 11f);
                    sum += bell;
                }
                data[i] = SoftLimit(sum * 0.85f);
            }
            return CreateClip(rings > 1 ? "SFX_RingBellTriple" : "SFX_RingBellSingle", data);
        }

        private AudioClip BuildRefCountClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.24f);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Clamp01(t * 90f) * Mathf.Exp(-t * 10f);
                float tone = Mathf.Sin(2f * Mathf.PI * 580f * t) * 0.65f
                           + Mathf.Sin(2f * Mathf.PI * 1160f * t) * 0.28f;
                data[i] = SoftLimit(tone * env * 1.15f);
            }
            return CreateClip("SFX_RefCountBeep", data);
        }

        private AudioClip BuildKlaxonClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.46f);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                bool secondHalf = t > 0.22f;
                float freq = secondHalf ? 760f : 540f;
                float pulseEnv = Mathf.Clamp01(Mathf.Sin(((t % 0.22f) / 0.22f) * Mathf.PI));
                // Filtered sawtooth-like warning horn
                float wave = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.55f
                           + Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.26f
                           + Mathf.Sin(2f * Mathf.PI * freq * 3f * t) * 0.14f;
                data[i] = SoftLimit(wave * pulseEnv * 0.85f);
            }
            return CreateClip("SFX_OverheatKlaxon", data);
        }

        private AudioClip BuildRepairWeldClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.34f);
            float[] data = new float[len];
            var rng = new System.Random(909);
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / len;
                float env = Mathf.Sin(u * Mathf.PI);
                float buzz = Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.35f;
                float crackle = (float)(rng.NextDouble() * 2.0 - 1.0);
                float gate = rng.NextDouble() > 0.42 ? 1f : 0.2f;
                data[i] = SoftLimit((buzz + crackle * 0.72f * gate) * env);
            }
            return CreateClip("SFX_RepairWeld", data);
        }

        private AudioClip BuildRepairRatchetClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.30f);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                // 4 rapid mechanical torque-wrench clicks
                float clickCycle = (t * 14f) % 1f;
                float clickEnv = Mathf.Exp(-clickCycle * 26f);
                float click = (Mathf.Sin(2f * Mathf.PI * 1680f * t) * 0.55f
                             + Mathf.Sin(2f * Mathf.PI * 2840f * t) * 0.35f) * clickEnv;
                data[i] = SoftLimit(click * 1.1f);
            }
            return CreateClip("SFX_RepairRatchet", data);
        }

        private AudioClip BuildRepairCoolantClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.44f);
            float[] data = new float[len];
            var rng = new System.Random(1010);
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Clamp01(t * 25f) * Mathf.Exp(-t * 5.2f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.65f + white * 0.35f;
                float hiss = (white - lp * 0.6f) * env * 0.85f;
                data[i] = SoftLimit(hiss);
            }
            return CreateClip("SFX_RepairCoolant", data);
        }

        private AudioClip BuildRepairCalibrateClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.38f);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float n1 = Mathf.Sin(2f * Mathf.PI * 660f * t) * Mathf.Exp(-t * 9f);
                float n2 = t > 0.10f ? Mathf.Sin(2f * Mathf.PI * 990f * (t - 0.10f)) * Mathf.Exp(-(t - 0.10f) * 8f) : 0f;
                float n3 = t > 0.18f ? Mathf.Sin(2f * Mathf.PI * 1320f * (t - 0.18f)) * Mathf.Exp(-(t - 0.18f) * 7f) : 0f;
                data[i] = SoftLimit((n1 * 0.45f + n2 * 0.50f + n3 * 0.55f) * 0.95f);
            }
            return CreateClip("SFX_RepairCalibrate", data);
        }

        private AudioClip BuildRepairFailClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.28f);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 8f);
                float buzz = (Mathf.Sin(2f * Mathf.PI * 165f * t) * 0.65f
                            + Mathf.Sin(2f * Mathf.PI * 173f * t) * 0.55f) * env;
                data[i] = SoftLimit(buzz);
            }
            return CreateClip("SFX_RepairFail", data);
        }

        private AudioClip BuildSteelCableTwangClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.62f);
            float[] data = new float[len];
            var rng = new System.Random(1301);
            float bp = 0f;
            float phase1 = 0f;
            float phase2 = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                // High-tension steel wire pitch bend (tension spike settles to fundamental ~108 Hz)
                float f0 = 108f + 56f * Mathf.Exp(-t * 16f);
                phase1 += 2f * Mathf.PI * f0 / SampleRate;
                phase2 += 2f * Mathf.PI * (f0 * 2.74f) / SampleRate;

                float bassTwang = Mathf.Sin(phase1) * Mathf.Exp(-t * 4.8f) * 0.62f;
                float wireMode1 = Mathf.Sin(phase2) * Mathf.Exp(-t * 7.2f) * 0.36f;
                float wireMode2 = Mathf.Sin(2f * Mathf.PI * 815f * t + Mathf.Sin(2f * Mathf.PI * 190f * t) * 1.1f)
                    * Mathf.Exp(-t * 11.5f) * 0.24f;
                float wireRing = Mathf.Sin(2f * Mathf.PI * 1940f * t) * Mathf.Exp(-t * 18f) * 0.16f;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                bp = bp * 0.68f + white * 0.32f;
                float rubGrit = (white - bp) * Mathf.Exp(-t * 28f) * 0.38f;

                data[i] = SoftLimit((bassTwang + wireMode1 + wireMode2 + wireRing + rubGrit) * 1.15f);
            }
            return CreateClip("SFX_SteelCableTwang", data);
        }

        private AudioClip BuildBootScrapeClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.34f);
            float[] data = new float[len];
            var rng = new System.Random(1302);
            float lp = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.SmoothStep(0f, 1f, t / 0.015f) * Mathf.Exp(-t * 8.5f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.72f + white * 0.28f;
                float grit = (white - lp) * 0.55f;

                // Steel-on-steel diamond-plate screech formants
                float screech = (Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(1780f, 1340f, t * 2.8f) * t) * 0.30f
                               + Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(2960f, 2240f, t * 2.8f) * t) * 0.22f
                               + Mathf.Sin(2f * Mathf.PI * 610f * t) * 0.18f) * (0.55f + 0.45f * grit);
                float deckRumble = lp * 0.42f;

                data[i] = SoftLimit((grit * 0.52f + screech + deckRumble) * env * 1.35f);
            }
            return CreateClip("SFX_BootScrape", data);
        }

        private AudioClip BuildJawShockwaveClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.78f);
            float[] data = new float[len];
            var rng = new System.Random(1303);
            float lp = 0f;
            float subPhase = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                // Visceral bone-rattling flash-knockdown chin bomb: sub-bass drop + metallic skull gong + shock crack
                float subFreq = 44f + 115f * Mathf.Exp(-t * 14f);
                subPhase += 2f * Mathf.PI * subFreq / SampleRate;
                float subBoom = Mathf.Sin(subPhase) * Mathf.Exp(-t * 3.8f) * 0.92f;

                float jawCrack = (Mathf.Sin(2f * Mathf.PI * 410f * t) * 0.48f
                                + Mathf.Sin(2f * Mathf.PI * 1085f * t) * 0.34f
                                + Mathf.Sin(2f * Mathf.PI * 2460f * t) * 0.20f) * Mathf.Exp(-t * 16f);

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.80f + white * 0.20f;
                float transientSnap = (white - lp) * Mathf.Exp(-t * 55f) * 0.72f;
                float shockTail = lp * Mathf.Exp(-t * 6.5f) * 0.45f;

                data[i] = SoftLimit((subBoom + jawCrack + transientSnap + shockTail) * 1.25f);
            }
            return CreateClip("SFX_JawShockwave", data);
        }

        private AudioClip BuildFistClashGongClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.85f);
            float[] data = new float[len];
            var rng = new System.Random(1801);
            float lp = 0f;
            float subPhase = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                // Thunderous twin-steel anvil gong + chest-thump shockwave
                float subF = 48f + 92f * Mathf.Exp(-t * 11f);
                subPhase += 2f * Mathf.PI * subF / SampleRate;
                float sub = Mathf.Sin(subPhase) * Mathf.Exp(-t * 3.6f) * 0.82f;

                float gong = (Mathf.Sin(2f * Mathf.PI * 338f * t) * 0.52f
                            + Mathf.Sin(2f * Mathf.PI * 694f * t) * 0.42f
                            + Mathf.Sin(2f * Mathf.PI * 1142f * t) * 0.30f
                            + Mathf.Sin(2f * Mathf.PI * 2180f * t) * 0.18f) * Mathf.Exp(-t * 4.4f);

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.78f + white * 0.22f;
                float crack = (white - lp) * Mathf.Exp(-t * 48f) * 0.65f;

                data[i] = SoftLimit((sub + gong + crack) * 1.25f);
            }
            return CreateClip("SFX_FistClashGong", data);
        }

        private AudioClip BuildPerfectParryRingClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.58f);
            float[] data = new float[len];
            var rng = new System.Random(1802);
            float bp = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                // Razor-sharp high-Q steel-blade/chime harmonic ping (satisfying Sekiro/Real-Steel deflect!)
                float ping = (Mathf.Sin(2f * Mathf.PI * 1480f * t) * 0.50f
                            + Mathf.Sin(2f * Mathf.PI * 2225f * t) * 0.42f
                            + Mathf.Sin(2f * Mathf.PI * 3710f * t) * 0.32f
                            + Mathf.Sin(2f * Mathf.PI * 5240f * t) * 0.18f) * Mathf.Exp(-t * 5.8f);

                float shimmer = Mathf.Sin(2f * Mathf.PI * 2960f * t + Mathf.Sin(2f * Mathf.PI * 32f * t) * 0.6f)
                    * Mathf.Exp(-t * 7.5f) * 0.22f;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                bp = bp * 0.60f + white * 0.40f;
                float sparkSnap = (white - bp) * Mathf.Exp(-t * 62f) * 0.58f;

                data[i] = SoftLimit((ping + shimmer + sparkSnap) * 1.20f);
            }
            return CreateClip("SFX_PerfectParryRing", data);
        }

        private AudioClip BuildVoiceAckClip()
        {
            int len = Mathf.RoundToInt(SampleRate * 0.22f);
            float[] data = new float[len];
            var rng = new System.Random(1212);
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float chirp1 = t < 0.085f ? Mathf.Sin(2f * Mathf.PI * 1180f * t) * Mathf.Sin((t / 0.085f) * Mathf.PI) * 0.55f : 0f;
                float chirp2 = (t >= 0.095f && t < 0.19f) ? Mathf.Sin(2f * Mathf.PI * 1680f * (t - 0.095f)) * Mathf.Sin(((t - 0.095f) / 0.095f) * Mathf.PI) * 0.62f : 0f;
                float squelch = t > 0.16f ? (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-(t - 0.16f) * 45f) * 0.20f : 0f;
                data[i] = SoftLimit(chirp1 + chirp2 + squelch);
            }
            return CreateClip("SFX_VoiceAck", data);
        }

        private AudioClip BuildArmorShatterClip(bool isVisorGlass)
        {
            int len = Mathf.RoundToInt(SampleRate * (isVisorGlass ? 0.56f : 0.64f));
            float[] data = new float[len];
            var rng = new System.Random(isVisorGlass ? 2002 : 2001);
            float lp = 0f;
            float hpIn = 0f;
            float hpOut = 0f;

            // Scatter micro-shard clatter ticks across 0.04..0.46s
            int shardHits = isVisorGlass ? 16 : 12;
            float[] hitTimes = new float[shardHits];
            float[] hitFreqs = new float[shardHits];
            for (int k = 0; k < shardHits; k++)
            {
                hitTimes[k] = 0.03f + (float)rng.NextDouble() * (isVisorGlass ? 0.36f : 0.44f);
                hitFreqs[k] = isVisorGlass
                    ? 2800f + (float)rng.NextDouble() * 4800f
                    : 780f + (float)rng.NextDouble() * 2200f;
            }

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.76f + white * 0.24f;
                float hi = white - lp;

                // Initial fracture crack + steel/ceramic plate rip
                float initialSnap = hi * Mathf.Exp(-t * (isVisorGlass ? 42f : 28f)) * 0.85f;
                float plateRip = isVisorGlass
                    ? (Mathf.Sin(2f * Mathf.PI * 3420f * t) * 0.32f + Mathf.Sin(2f * Mathf.PI * 5680f * t) * 0.24f) * Mathf.Exp(-t * 18f)
                    : (Mathf.Sin(2f * Mathf.PI * 380f * t) * 0.45f + Mathf.Sin(2f * Mathf.PI * 1190f * t) * 0.34f + lp * 0.42f) * Mathf.Exp(-t * 14f);

                float clatter = 0f;
                for (int k = 0; k < shardHits; k++)
                {
                    float dt = t - hitTimes[k];
                    if (dt > 0f && dt < 0.07f)
                    {
                        clatter += Mathf.Sin(2f * Mathf.PI * hitFreqs[k] * dt) * Mathf.Exp(-dt * (isVisorGlass ? 68f : 44f)) * 0.16f;
                    }
                }

                float raw = (initialSnap + plateRip + clatter) * 1.25f;
                // Clean > 110 Hz high-pass so shatter crack cuts sharply without mud
                float hp = 0.9844f * (hpOut + raw - hpIn);
                hpIn = raw;
                hpOut = hp;
                data[i] = SoftLimit(hp);
            }
            return CreateClip(isVisorGlass ? "SFX_ArmorShatterGlass" : "SFX_ArmorShatterMetal", data);
        }

        private AudioClip BuildAmbienceLoop(string name, float rainMix, float deepHum)
        {
            // Wave 20 Hum Elimination: zero 55/82/110Hz mains-hum drone; 2-stage >= 110 Hz high-passed clean air/rain bed
            const float seconds = 3.0f;
            int len = Mathf.RoundToInt(SampleRate * seconds);
            float[] raw = new float[len];
            var rng = new System.Random(name.GetHashCode());

            float lpRain = 0f;
            float hp1In = 0f, hp1Out = 0f;
            float hp2In = 0f, hp2Out = 0f;
            const float hpAlpha = 0.9844f; // ~110 Hz high-pass @ 44.1 kHz

            for (int i = 0; i < len; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lpRain = lpRain * 0.72f + white * 0.28f;
                float airy = (white - lpRain * 0.55f) * (0.04f + 0.32f * rainMix);

                // Two-stage high-pass removes 100% of sub-110 Hz hum & bass buzz
                float h1 = hpAlpha * (hp1Out + airy - hp1In);
                hp1In = airy;
                hp1Out = h1;
                float h2 = hpAlpha * (hp2Out + h1 - hp2In);
                hp2In = h1;
                hp2Out = h2;

                raw[i] = SoftLimit(h2);
            }

            int fadeSamples = Mathf.RoundToInt(SampleRate * 0.15f);
            float[] seamless = new float[len];
            Array.Copy(raw, seamless, len);
            for (int i = 0; i < fadeSamples; i++)
            {
                float a = (float)i / fadeSamples;
                seamless[len - fadeSamples + i] = Mathf.Lerp(raw[len - fadeSamples + i], raw[i], a);
            }

            return CreateClip(name, seamless);
        }

        private AudioClip Track(AudioClip clip)
        {
            if (clip != null) _ownedClips.Add(clip);
            return clip;
        }

        private static AudioClip CreateClip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static float SoftLimit(float x)
        {
            // Fast smooth saturation preventing harsh digital clipping
            return (float)Math.Tanh(x);
        }

        private void HandleHitLanded(AttackHitInfo hit)
        {
            // Sample-based MetalCombatAudioManager owns impacts for its fighter -> avoid doubled impact SFX.
            if (MetalCombatAudioManager.HandlesHit(hit)) return;
            PlayImpact(hit);
        }

        private void HandleArmorDetached(int fighterIndex, BodyPartId part, Transform plate, Vector3 impulse)
        {
            Vector3 pos = plate != null ? plate.position : Vector3.zero;
            PlayArmorDetach(pos, part);
        }

        private void HandleKnockdownStarted(int fighterIndex, BodyPartId causePart, KnockdownRecoveryStyle style)
        {
            PlayKnockdownThud(Vector3.zero);
        }

        private void HandleKnockdownCountTicked(int fighterIndex, int count)
        {
            PlayRefereeCount(count);
        }

        private void HandleRoundChanged(int currentRound, int maxRounds)
        {
            PlayBell(isMatchEnd: false);
        }

        private void HandleMatchEnded(int winnerIndex, FightStoppageReason reason, MatchScoreboardState scoreboard)
        {
            PlayBell(isMatchEnd: true);
        }

        private void HandleVoiceRecognized(VoiceCommandSlot slot, string rawTranscript)
        {
            PlayVoiceAck(slot != null ? slot.CommandId : rawTranscript);
        }

        private void HandleVoiceActionRecognized(VoiceActionBinding binding, float confidence01, string engineSource)
        {
            PlayVoiceAck(binding != null ? binding.ActionId : engineSource);
        }

        private void HandleShowcaseActionRequested(VoiceActionBinding binding)
        {
            if (binding == null) return;
            VoiceActionKind kind = binding.ActionKind;
            if (kind == VoiceActionKind.CustomCombo && binding.ComboSteps != null && binding.ComboSteps.Length > 0)
                kind = binding.ComboSteps[0];

            bool isKick = kind == VoiceActionKind.LowLegKick || kind == VoiceActionKind.FrontPushKick
                       || kind == VoiceActionKind.RoundhouseKick || kind == VoiceActionKind.KneeStrike;
            bool isDefense = kind == VoiceActionKind.HighGuard || kind == VoiceActionKind.LowGuard
                          || kind == VoiceActionKind.SlipLeft || kind == VoiceActionKind.SlipRight
                          || kind == VoiceActionKind.StepForward || kind == VoiceActionKind.StepBack
                          || kind == VoiceActionKind.CircleLeft || kind == VoiceActionKind.CircleRight;
            bool isHeavy = kind == VoiceActionKind.OverdriveHaymaker || kind == VoiceActionKind.Uppercut
                        || kind == VoiceActionKind.RoundhouseKick || kind == VoiceActionKind.FrontPushKick
                        || kind == VoiceActionKind.LeftHook || kind == VoiceActionKind.RightHook;

            // Player showcase attack whooshes are voiced by MetalCombatAudioManager when it is active on fighter 0.
            if (!isDefense && MetalCombatAudioManager.IsActiveForFighter(0)
                && VoiceActionBinding.TryGetAttackType(kind, out _))
                return;

            PlayShowcaseMoveCue(Vector3.zero, isKick, isDefense, isHeavy);
        }

        private void HandleArenaHazardChanged(ArenaHazardMode mode)
        {
            SetArenaAmbience(mode);
        }

        private void HandleVitalsUpdated(RobotVitalsSnapshot snapshot)
        {
            if (snapshot != null && snapshot.FighterIndex == 0 && snapshot.CoreHeat >= 85f)
            {
                PlayOverheatAlarm(Vector3.zero, snapshot.CoreHeat / 100f);
            }
        }

        private void HandlePitStopCompleted(RepairSessionState state)
        {
            PlayRepairCue(RepairErrorType.None, success: true);
        }

        private void HandleFootstepPlanted(int fighterIndex, Vector3 footWorldPos, float heaviness01)
        {
            if (MetalCombatAudioManager.IsActiveForFighter(fighterIndex)) return;
            int slot = fighterIndex == 0 ? 0 : 1;
            if (Time.unscaledTime - _lastFootstepTime[slot] < 0.13f) return;
            _lastFootstepTime[slot] = Time.unscaledTime;
            PlayBootStomp(footWorldPos, heaviness01);
        }

        private void HandleHeavyWindupStarted(int fighterIndex, AttackType attack, BodyPartId windupLimb, float windupDuration)
        {
            PlayHeavyWindupWhine(Vector3.zero, windupDuration);
        }

        private void HandleCounterBreakerLanded(int attackerIndex, int defenderIndex, Vector3 hitPoint)
        {
            PlayCounterBreakerClang(hitPoint);
        }

        private void HandleGuardCrushed(int brokenFighterIndex, Vector3 hitPoint)
        {
            PlayGuardCrushShatter(hitPoint);
        }

        private void HandleUnderdogSurgeChanged(int fighterIndex, bool active)
        {
            if (active)
            {
                PlayClip(_clipRepairCalibrate, Vector3.zero, 0.68f, 0.82f, spatial: false);
            }
        }
    }
}

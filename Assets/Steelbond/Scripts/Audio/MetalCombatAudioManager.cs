using System.Collections;
using System.Collections.Generic;
using Steelbond.Core;
using UnityEngine;

namespace Steelbond.Audio
{
    /// <summary>
    /// Wave 10 - Real-Steel sample-based metal combat audio for one fighter (attach to the robot root, e.g. IroncladMkIV).
    /// Plays the 44.1 kHz procedurally synthesised .wav banks (heavy punches, metal blocks, servo whooshes, mech footsteps)
    /// through a small pool of fully 3D AudioSources with randomised pitch [0.92, 1.08] / volume [0.85, 1.0] and an
    /// anti-repeat guard. While enabled it owns impact + footstep SFX for its fighter, and ProceduralCombatAudio
    /// skips its own overlapping layers (see <see cref="HandlesHit"/> / <see cref="IsActiveForFighter"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public class MetalCombatAudioManager : MonoBehaviour
    {
        public const float PitchMin = 0.92f;
        public const float PitchMax = 1.08f;
        public const float VolumeMin = 0.85f;
        public const float VolumeMax = 1.0f;

        [Header("Clip Banks (44.1 kHz mono .wav)")]
        public AudioClip[] heavyPunchClips = new AudioClip[0];
        public AudioClip[] metalBlockClips = new AudioClip[0];
        public AudioClip[] servoWhooshClips = new AudioClip[0];
        public AudioClip[] mechFootstepClips = new AudioClip[0];

        [Header("Owner")]
        [Tooltip("Used only when no RobotRigRefs is found on this object or its parents.")]
        public int fallbackFighterIndex = 0;

        [Header("3D Spatial Settings")]
        [Range(0f, 1f)] public float masterVolume = 1.0f;
        public float minDistance = 2.5f;
        public float maxDistance = 28f;
        [Range(0f, 1.1f)] public float reverbZoneMix = 0.38f;
        [Range(4, 24)] public int poolSize = 10;

        [Header("Event Routing")]
        public bool listenToCombatEvents = true;
        [Tooltip("Delay of the servo whoosh relative to the windup duration, so the swish lands with the swing.")]
        [Range(0f, 1f)] public float whooshWindupFraction = 0.65f;
        public float footstepMinInterval = 0.12f;

        // --- Last-shot telemetry (read by verification tools / debug UI) ---
        public float LastPitch { get; private set; }
        public float LastRandomVolume { get; private set; }
        public float LastIntensityGain { get; private set; }
        public AudioSource LastSource { get; private set; }
        public AudioClip LastClip { get; private set; }

        private static readonly List<MetalCombatAudioManager> s_Active = new List<MetalCombatAudioManager>();

        private readonly List<AudioSource> _pool = new List<AudioSource>();
        private RobotRigRefs _rig;
        private int _lastPunch = -1, _lastBlock = -1, _lastWhoosh = -1, _lastStep = -1;
        private float _lastFootstepTime = -10f;
        private int _lastHitFrame = -1;
        private float _lastHitTimestamp = float.NaN;

        public int FighterIndex => _rig != null ? _rig.FighterIndex : fallbackFighterIndex;
        public IReadOnlyList<AudioSource> Pool => _pool;

        /// <summary>True when an enabled manager owns SFX for the given fighter.</summary>
        public static bool IsActiveForFighter(int fighterIndex)
        {
            for (int i = 0; i < s_Active.Count; i++)
            {
                var m = s_Active[i];
                if (m != null && m.isActiveAndEnabled && m.listenToCombatEvents && m.FighterIndex == fighterIndex) return true;
            }
            return false;
        }

        /// <summary>True when an enabled manager will voice this hit (so ProceduralCombatAudio should not layer a duplicate).</summary>
        public static bool HandlesHit(AttackHitInfo hit)
        {
            return IsActiveForFighter(hit.DefenderIndex) || IsActiveForFighter(hit.AttackerIndex);
        }

        private void Awake()
        {
            _rig = GetComponentInParent<RobotRigRefs>();
            EnsurePool();
        }

        private void OnEnable()
        {
            if (_rig == null) _rig = GetComponentInParent<RobotRigRefs>();
            if (!s_Active.Contains(this)) s_Active.Add(this);
            CombatEvents.OnHitLanded += HandleHitLanded;
            CombatEvents.OnFootstepPlanted += HandleFootstepPlanted;
            CombatEvents.OnHeavyWindupStarted += HandleHeavyWindupStarted;
            CombatEvents.OnShowcaseActionRequested += HandleShowcaseActionRequested;
        }

        private void OnDisable()
        {
            s_Active.Remove(this);
            CombatEvents.OnHitLanded -= HandleHitLanded;
            CombatEvents.OnFootstepPlanted -= HandleFootstepPlanted;
            CombatEvents.OnHeavyWindupStarted -= HandleHeavyWindupStarted;
            CombatEvents.OnShowcaseActionRequested -= HandleShowcaseActionRequested;
            StopAllCoroutines();
        }

        // ------------------------------------------------------------------------------------------
        // Public API
        // ------------------------------------------------------------------------------------------

        /// <summary>
        /// Plays a heavy punch (or metal guard block when <paramref name="isBlocked"/>) at the robot.
        /// <paramref name="force"/> accepts normalised 0..1 or raw damage (5..45); values above 1.5 are treated as raw damage.
        /// </summary>
        public void PlayImpactSound(float force, bool isBlocked)
        {
            PlayImpactSound(force, isBlocked, null);
        }

        public void PlayImpactSound(float force, bool isBlocked, Vector3? worldPos)
        {
            float norm = NormalizeForce(force);
            AudioClip[] bank = isBlocked ? metalBlockClips : heavyPunchClips;
            if (isBlocked) PlayFromBank(bank, ref _lastBlock, norm, worldPos ?? DefaultEmitPosition(1.35f));
            else PlayFromBank(bank, ref _lastPunch, norm, worldPos ?? DefaultEmitPosition(1.35f));
        }

        public void PlayServoWhoosh(float intensity = 1f)
        {
            PlayServoWhoosh(intensity, null);
        }

        public void PlayServoWhoosh(float intensity, Vector3? worldPos)
        {
            PlayFromBank(servoWhooshClips, ref _lastWhoosh, Mathf.Clamp01(intensity), worldPos ?? DefaultEmitPosition(1.45f));
        }

        public void PlayMechFootstep(float heaviness = 1f)
        {
            PlayMechFootstep(heaviness, null);
        }

        public void PlayMechFootstep(float heaviness, Vector3? worldPos)
        {
            PlayFromBank(mechFootstepClips, ref _lastStep, Mathf.Clamp01(heaviness), worldPos ?? DefaultEmitPosition(0.05f));
        }

        /// <summary>Editor/runtime helper so setup tools can assign all four banks in one call.</summary>
        public void AssignClips(AudioClip[] punches, AudioClip[] blocks, AudioClip[] whooshes, AudioClip[] footsteps)
        {
            heavyPunchClips = punches ?? new AudioClip[0];
            metalBlockClips = blocks ?? new AudioClip[0];
            servoWhooshClips = whooshes ?? new AudioClip[0];
            mechFootstepClips = footsteps ?? new AudioClip[0];
        }

        // ------------------------------------------------------------------------------------------
        // Core playback
        // ------------------------------------------------------------------------------------------

        private void PlayFromBank(AudioClip[] bank, ref int lastIndex, float intensity01, Vector3 position)
        {
            int idx = PickIndex(bank, lastIndex);
            if (idx < 0) return;
            lastIndex = idx;

            EnsurePool();
            AudioSource src = AcquireSource();
            if (src == null) return;

            float pitch = Random.Range(PitchMin, PitchMax);
            float randVol = Random.Range(VolumeMin, VolumeMax);
            // Intensity saturates at 0.8 so strong hits always use the full randomised [0.85, 1.0] range,
            // while light taps fall off smoothly to ~45% loudness.
            float gain = Mathf.Lerp(0.45f, 1.0f, Mathf.InverseLerp(0f, 0.8f, intensity01));

            src.transform.position = position;
            src.clip = bank[idx];
            src.pitch = pitch;
            src.volume = Mathf.Clamp01(randVol * gain * masterVolume);
            src.Play();

            LastPitch = pitch;
            LastRandomVolume = randVol;
            LastIntensityGain = gain;
            LastSource = src;
            LastClip = bank[idx];
        }

        private static int PickIndex(AudioClip[] bank, int lastIndex)
        {
            if (bank == null || bank.Length == 0) return -1;
            int valid = 0;
            for (int i = 0; i < bank.Length; i++) if (bank[i] != null) valid++;
            if (valid == 0) return -1;
            if (valid == 1)
            {
                for (int i = 0; i < bank.Length; i++) if (bank[i] != null) return i;
            }
            // anti-repeat: never pick the same clip twice in a row
            for (int attempt = 0; attempt < 16; attempt++)
            {
                int r = Random.Range(0, bank.Length);
                if (bank[r] != null && r != lastIndex) return r;
            }
            for (int i = 0; i < bank.Length; i++) if (bank[i] != null && i != lastIndex) return i;
            return lastIndex;
        }

        private static float NormalizeForce(float force)
        {
            if (force <= 1.5f) return Mathf.Clamp01(force);
            return Mathf.Clamp01(Mathf.InverseLerp(5f, 45f, force));
        }

        private Vector3 DefaultEmitPosition(float height)
        {
            return transform.position + Vector3.up * height;
        }

        private void EnsurePool()
        {
            for (int i = _pool.Count - 1; i >= 0; i--)
                if (_pool[i] == null) _pool.RemoveAt(i);

            while (_pool.Count < poolSize)
            {
                var go = new GameObject($"MetalSfxSource_{_pool.Count:00}");
                go.hideFlags = HideFlags.DontSave;
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                ConfigureSource(src);
                _pool.Add(src);
            }
        }

        private void ConfigureSource(AudioSource src)
        {
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 1.0f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            src.reverbZoneMix = Mathf.Min(reverbZoneMix, 0.42f);
            src.dopplerLevel = 0f;
            src.spread = 35f;
            src.priority = 96;
        }

        private AudioSource AcquireSource()
        {
            AudioSource best = null;
            float bestRemaining = float.MaxValue;
            for (int i = 0; i < _pool.Count; i++)
            {
                var s = _pool[i];
                if (s == null) continue;
                if (!s.isPlaying)
                {
                    ConfigureSource(s);
                    return s;
                }
                // voice stealing: reuse the voice closest to finishing so fresh hits never cut a loud tail short
                float remaining = s.clip != null ? (s.clip.length - s.time) / Mathf.Max(0.01f, Mathf.Abs(s.pitch)) : 0f;
                if (remaining < bestRemaining)
                {
                    bestRemaining = remaining;
                    best = s;
                }
            }
            if (best != null)
            {
                best.Stop();
                ConfigureSource(best);
            }
            return best;
        }

        // ------------------------------------------------------------------------------------------
        // CombatEvents routing
        // ------------------------------------------------------------------------------------------

        private void HandleHitLanded(AttackHitInfo hit)
        {
            if (!listenToCombatEvents) return;
            int me = FighterIndex;
            // Defender's manager voices the hit; attacker's only if the defender has none (no doubled impacts).
            bool mine = hit.DefenderIndex == me || (hit.AttackerIndex == me && !IsActiveForFighter(hit.DefenderIndex));
            if (!mine) return;
            if (Time.frameCount == _lastHitFrame && Mathf.Approximately(hit.Timestamp, _lastHitTimestamp)) return;
            _lastHitFrame = Time.frameCount;
            _lastHitTimestamp = hit.Timestamp;

            float force = hit.FinalDamage > 0f ? hit.FinalDamage : hit.RawDamage;
            if (hit.WasCritical || hit.CausedKnockdown || hit.WasCounterBreaker || hit.Attack == AttackType.OverdriveHaymaker)
                force = Mathf.Max(force, 45f);
            Vector3? pos = hit.HitPoint != Vector3.zero ? hit.HitPoint : (Vector3?)null;
            PlayImpactSound(force, hit.WasBlocked, pos);
        }

        private void HandleFootstepPlanted(int fighterIndex, Vector3 footWorldPos, float heaviness01)
        {
            if (!listenToCombatEvents || fighterIndex != FighterIndex) return;
            if (Time.unscaledTime - _lastFootstepTime < footstepMinInterval) return;
            _lastFootstepTime = Time.unscaledTime;
            PlayMechFootstep(heaviness01, footWorldPos);
        }

        private void HandleHeavyWindupStarted(int fighterIndex, AttackType attack, BodyPartId windupLimb, float windupDuration)
        {
            if (!listenToCombatEvents || fighterIndex != FighterIndex) return;
            float delay = Mathf.Clamp(windupDuration * whooshWindupFraction, 0f, 0.8f);
            StartCoroutine(DelayedWhoosh(delay, 1.0f, LimbPosition(windupLimb)));
        }

        private void HandleShowcaseActionRequested(VoiceActionBinding binding)
        {
            // Hangar / voice-studio showcases always drive the player robot (fighter 0).
            if (!listenToCombatEvents || binding == null || FighterIndex != 0) return;
            VoiceActionKind kind = binding.ActionKind;
            if (kind == VoiceActionKind.CustomCombo && binding.ComboSteps != null && binding.ComboSteps.Length > 0)
                kind = binding.ComboSteps[0];
            if (!VoiceActionBinding.TryGetAttackType(kind, out AttackType attack)) return;
            bool heavy = attack == AttackType.OverdriveHaymaker || attack == AttackType.Uppercut ||
                         attack == AttackType.LeftHook || attack == AttackType.RightHook || (int)attack >= 9;
            StartCoroutine(DelayedWhoosh(0.08f, heavy ? 1.0f : 0.7f, null));
        }

        private IEnumerator DelayedWhoosh(float delay, float intensity, Vector3? pos)
        {
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            PlayServoWhoosh(intensity, pos);
        }

        private Vector3? LimbPosition(BodyPartId part)
        {
            if (_rig == null) return null;
            var groups = _rig.PartGroups;
            if (groups == null) return null;
            for (int i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                if (g == null || g.Part != part || g.VfxAnchors == null) continue;
                for (int a = 0; a < g.VfxAnchors.Count; a++)
                    if (g.VfxAnchors[a] != null) return g.VfxAnchors[a].position;
            }
            return null;
        }
    }
}

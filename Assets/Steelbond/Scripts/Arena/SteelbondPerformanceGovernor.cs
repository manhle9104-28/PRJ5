using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Steelbond.Arena
{
    public enum GraphicsQualityTier
    {
        UltraCinema = 0,
        High60Fps = 1,
        Performance = 2
    }

    /// <summary>
    /// Wave 18 — Adaptive 60 FPS Performance Governor (0-GC rolling 30-frame telemetry).
    /// Gently adapts URP renderScale between 0.85..1.00 with hysteresis to lock >= 60 FPS
    /// under heavy combat VFX or laptop battery power, and cleanly restores renderScale = 1.00
    /// on OnDisable/OnDestroy so project assets are never left dirty in the Unity Editor.
    /// </summary>
    [DisallowMultipleComponent]
    public class SteelbondPerformanceGovernor : MonoBehaviour
    {
        public static SteelbondPerformanceGovernor Instance { get; private set; }

        private const int RollingWindowSize = 30;
        private const float MinRenderScale = 0.85f;
        private const float MaxRenderScale = 1.00f;
        private const float ScaleStep = 0.025f;
        private const float HysteresisSeconds = 0.50f;
        private const float DownscaleThresholdMs = 15.6f;
        private const float RestoreThresholdMs = 13.5f;

        [Header("Quality & Adaptive Scaling")]
        public GraphicsQualityTier DefaultTier = GraphicsQualityTier.High60Fps;
        public bool EnableAdaptiveRenderScale = true;

        public GraphicsQualityTier CurrentTier { get; private set; } = GraphicsQualityTier.High60Fps;
        public float CurrentFps { get; private set; } = 60f;
        public float AvgFrameMs { get; private set; } = 16.6f;
        public float P95FrameMs { get; private set; } = 16.6f;
        public float CurrentRenderScale { get; private set; } = 1.0f;
        public bool IsGovernorScalingActive { get; private set; }
        public float ParticleDensityMultiplier { get; private set; } = 1.0f;

        public static event Action<GraphicsQualityTier> OnQualityTierChanged;

        private readonly float[] _frameMsRing = new float[RollingWindowSize];
        private readonly float[] _sortScratch = new float[RollingWindowSize];
        private int _ringHead;
        private int _ringCount;
        private float _hysteresisTimer;
        private float _savedOriginalRenderScale = 1.0f;
        private bool _hasCapturedOriginalScale;

        public static SteelbondPerformanceGovernor EnsureExists()
        {
            if (Instance != null) return Instance;
            var existing = FindAnyObjectByType<SteelbondPerformanceGovernor>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }
            var go = new GameObject("SteelbondPerformanceGovernor");
            Instance = go.AddComponent<SteelbondPerformanceGovernor>();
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
            CurrentTier = DefaultTier;
        }

        private void OnEnable()
        {
            Instance = this;
            CaptureOriginalRenderScale();
            ApplyTierParameters(CurrentTier);
        }

        private void OnDisable()
        {
            RestoreOriginalRenderScale();
            if (Instance == this) Instance = null;
        }

        private void OnDestroy()
        {
            RestoreOriginalRenderScale();
            if (Instance == this) Instance = null;
        }

        public void SetQualityTier(GraphicsQualityTier tier)
        {
            CurrentTier = tier;
            ApplyTierParameters(tier);
            OnQualityTierChanged?.Invoke(tier);
        }

        public void CycleQualityTier()
        {
            int next = ((int)CurrentTier + 1) % 3;
            SetQualityTier((GraphicsQualityTier)next);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0.0001f || dt > 0.5f) return;

            float frameMs = dt * 1000f;
            _frameMsRing[_ringHead] = frameMs;
            _ringHead = (_ringHead + 1) % RollingWindowSize;
            if (_ringCount < RollingWindowSize) _ringCount++;

            // Zero-GC average + P95 calculation over rolling 30-frame window
            float sum = 0f;
            for (int i = 0; i < _ringCount; i++)
            {
                float v = _frameMsRing[i];
                sum += v;
                _sortScratch[i] = v;
            }

            AvgFrameMs = sum / Mathf.Max(1, _ringCount);
            CurrentFps = AvgFrameMs > 0.01f ? 1000f / AvgFrameMs : 60f;

            // Insertion sort on tiny 30-element scratch array (zero GC)
            for (int i = 1; i < _ringCount; i++)
            {
                float key = _sortScratch[i];
                int j = i - 1;
                while (j >= 0 && _sortScratch[j] > key)
                {
                    _sortScratch[j + 1] = _sortScratch[j];
                    j--;
                }
                _sortScratch[j + 1] = key;
            }
            int p95Idx = Mathf.Clamp(Mathf.CeilToInt(_ringCount * 0.95f) - 1, 0, Mathf.Max(0, _ringCount - 1));
            P95FrameMs = _sortScratch[p95Idx];

            if (!EnableAdaptiveRenderScale || _ringCount < 15) return;

            _hysteresisTimer += dt;
            if (_hysteresisTimer < HysteresisSeconds) return;

            float tierMaxScale = CurrentTier == GraphicsQualityTier.Performance ? 0.90f : MaxRenderScale;
            float tierMinScale = CurrentTier == GraphicsQualityTier.UltraCinema ? 0.90f : MinRenderScale;

            if (AvgFrameMs > DownscaleThresholdMs && CurrentRenderScale > tierMinScale + 0.001f)
            {
                _hysteresisTimer = 0f;
                SetRuntimeRenderScale(Mathf.Max(tierMinScale, CurrentRenderScale - ScaleStep));
            }
            else if (AvgFrameMs < RestoreThresholdMs && CurrentRenderScale < tierMaxScale - 0.001f)
            {
                _hysteresisTimer = 0f;
                SetRuntimeRenderScale(Mathf.Min(tierMaxScale, CurrentRenderScale + ScaleStep));
            }
        }

        private void ApplyTierParameters(GraphicsQualityTier tier)
        {
            switch (tier)
            {
                case GraphicsQualityTier.UltraCinema:
                    ParticleDensityMultiplier = 1.0f;
                    SetRuntimeRenderScale(1.00f);
                    ApplyRuntimeVolumeTier(bloomScale: 1.0f, dofActive: true);
                    break;
                case GraphicsQualityTier.High60Fps:
                    ParticleDensityMultiplier = 0.85f;
                    SetRuntimeRenderScale(1.00f);
                    ApplyRuntimeVolumeTier(bloomScale: 0.95f, dofActive: true);
                    break;
                case GraphicsQualityTier.Performance:
                    ParticleDensityMultiplier = 0.60f;
                    SetRuntimeRenderScale(0.90f);
                    ApplyRuntimeVolumeTier(bloomScale: 0.70f, dofActive: false);
                    break;
            }
        }

        private void ApplyRuntimeVolumeTier(float bloomScale, bool dofActive)
        {
            if (!Application.isPlaying) return;
            var volumes = FindObjectsByType<Volume>();
            for (int i = 0; i < volumes.Length; i++)
            {
                var vol = volumes[i];
                if (vol == null || !vol.isGlobal) continue;
                var profile = vol.profile; // runtime instanced profile, never mutates project asset
                if (profile == null) continue;
                if (profile.TryGet<DepthOfField>(out var dof))
                {
                    dof.active = dofActive;
                }
                if (profile.TryGet<Bloom>(out var bloom))
                {
                    bloom.intensity.value = 0.30f * bloomScale;
                }
                break;
            }
        }

        private void CaptureOriginalRenderScale()
        {
            var urp = ResolveUrpAsset();
            if (urp != null && !_hasCapturedOriginalScale)
            {
                _savedOriginalRenderScale = urp.renderScale;
                _hasCapturedOriginalScale = true;
            }
            CurrentRenderScale = urp != null ? urp.renderScale : 1.0f;
            IsGovernorScalingActive = CurrentRenderScale < 0.999f;
        }

        private void SetRuntimeRenderScale(float targetScale)
        {
            float clamped = Mathf.Clamp(targetScale, MinRenderScale, MaxRenderScale);
            CurrentRenderScale = clamped;
            IsGovernorScalingActive = clamped < 0.999f;

            if (!Application.isPlaying) return;
            var urp = ResolveUrpAsset();
            if (urp != null && Mathf.Abs(urp.renderScale - clamped) > 0.001f)
            {
                urp.renderScale = clamped;
            }
        }

        private void RestoreOriginalRenderScale()
        {
            var urp = ResolveUrpAsset();
            if (urp != null)
            {
                urp.renderScale = _hasCapturedOriginalScale ? _savedOriginalRenderScale : 1.0f;
            }
            CurrentRenderScale = 1.0f;
            IsGovernorScalingActive = false;
        }

        private static UniversalRenderPipelineAsset ResolveUrpAsset()
        {
            var urp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) urp = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            return urp;
        }
    }
}

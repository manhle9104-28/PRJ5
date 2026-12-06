using System;
using System.Collections.Generic;
using Steelbond.Core;
using UnityEngine;

namespace Steelbond.RobotArt
{
    [Serializable]
    public class HydraulicPistonLink
    {
        public string Label;
        public Transform AnchorA;
        public Transform AnchorB;
        public Transform CylinderTransform;
        public Transform RodTransform;
        public float CylinderRadiusScale = 1f;
        public float RodRadiusScale = 1f;
    }

    /// <summary>
    /// Articulated mechanical micro-detail driver attached to every STEELBOND robot root.
    /// - Spins ReactorTurbine smoothly around local Z (180..720 deg/s scaled by CoreHeat).
    /// - Dynamically aims & telescopes dual-cylinder hydraulic actuators across moving joints in LateUpdate.
    /// - Modulates reactor core / visor glow, point lights, overheat shift, and head-damage flicker.
    /// Never overwrites the 29 primary rig joints controlled by ProceduralBoxingAnimator or IReplaySystem.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class RobotMechanicalDetailDriver : MonoBehaviour
    {
        private static readonly int HeatPropId = Shader.PropertyToID("_Heat");
        private static readonly int HeatLevelPropId = Shader.PropertyToID("_HeatLevel");
        private static readonly int DamagePropId = Shader.PropertyToID("_Damage");
        private static readonly int DamageLevelPropId = Shader.PropertyToID("_DamageLevel");

        [Header("Rig & Emissive References")]
        public RobotRigRefs Rig;
        public Renderer ReactorCoreRenderer;
        public Renderer VisorRenderer;
        public Light CorePointLight;
        public Light VisorPointLight;

        [Header("Reactor Dynamics")]
        public float IdleTurbineRpmDegPerSec = 200f;
        public float OverheatTurbineDegPerSec = 740f;
        public Color CoolCoreLightColor = new Color(0.10f, 0.88f, 1.0f);
        public Color OverheatCoreLightColor = new Color(1.0f, 0.30f, 0.08f);
        public float BaseCoreLightIntensity = 0.42f;
        public float BaseVisorLightIntensity = 0.16f;

        [Header("Telescoping Hydraulic Actuators")]
        public List<HydraulicPistonLink> PistonLinks = new List<HydraulicPistonLink>();

        [Header("Secondary Micro-Idle Accents")]
        public List<Transform> MicroIdleVents = new List<Transform>();

        [Header("Live Telemetry")]
        [Range(0f, 1f)] public float CurrentCoreHeat01;
        [Range(0f, 1f)] public float CurrentTorsoDamage01;
        [Range(0f, 1f)] public float CurrentHeadDamage01;

        private MaterialPropertyBlock _coreMpb;
        private MaterialPropertyBlock _visorMpb;
        private Vector3[] _ventBaseLocalPos;
        private float _phaseSeed;

        private void Awake()
        {
            if (Rig == null) Rig = GetComponent<RobotRigRefs>();
            _coreMpb = new MaterialPropertyBlock();
            _visorMpb = new MaterialPropertyBlock();
            _phaseSeed = (Rig != null ? Rig.FighterIndex * 2.17f : 0f) + 0.35f;
            CacheVentBasePoses();
        }

        private void OnEnable()
        {
            CombatEvents.OnVitalsUpdated += HandleVitalsUpdated;
            CombatEvents.OnLimbDamageUpdated += HandleLimbDamageUpdated;
        }

        private void OnDisable()
        {
            CombatEvents.OnVitalsUpdated -= HandleVitalsUpdated;
            CombatEvents.OnLimbDamageUpdated -= HandleLimbDamageUpdated;
        }

        public void CacheVentBasePoses()
        {
            if (MicroIdleVents == null || MicroIdleVents.Count == 0)
            {
                _ventBaseLocalPos = Array.Empty<Vector3>();
                return;
            }
            _ventBaseLocalPos = new Vector3[MicroIdleVents.Count];
            for (int i = 0; i < MicroIdleVents.Count; i++)
            {
                _ventBaseLocalPos[i] = MicroIdleVents[i] != null ? MicroIdleVents[i].localPosition : Vector3.zero;
            }
        }

        public void ResetTelemetry()
        {
            CurrentCoreHeat01 = 0f;
            CurrentTorsoDamage01 = 0f;
            CurrentHeadDamage01 = 0f;
            ApplyEmissiveStates(Time.time);
        }

        private void HandleVitalsUpdated(RobotVitalsSnapshot vitals)
        {
            if (Rig == null || vitals == null || vitals.FighterIndex != Rig.FighterIndex) return;
            CurrentCoreHeat01 = Mathf.Clamp01(vitals.CoreHeat / 100f);
            CurrentTorsoDamage01 = vitals.TorsoCore.Damage01;
            CurrentHeadDamage01 = vitals.Head.Damage01;
        }

        private void HandleLimbDamageUpdated(int fighterIndex, PartDurabilityState part)
        {
            if (Rig == null || fighterIndex != Rig.FighterIndex) return;
            if (part.Part == BodyPartId.TorsoCore)
            {
                CurrentTorsoDamage01 = part.Damage01;
                CurrentCoreHeat01 = Mathf.Max(CurrentCoreHeat01, part.Heat01);
            }
            else if (part.Part == BodyPartId.Head)
            {
                CurrentHeadDamage01 = part.Damage01;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            float t = Time.time + _phaseSeed;

            // 1. Spin ReactorTurbine around local Z axis (accelerates dramatically with CoreHeat!)
            if (Rig != null && Rig.ReactorTurbine != null)
            {
                float speed = Mathf.Lerp(IdleTurbineRpmDegPerSec, OverheatTurbineDegPerSec, Mathf.Clamp01(CurrentCoreHeat01 * 0.85f + CurrentTorsoDamage01 * 0.35f));
                Rig.ReactorTurbine.Rotate(0f, 0f, speed * dt, Space.Self);
            }

            // 2. Subtle high-pressure mechanical micro-idle vibration on secondary exhaust stacks/vents
            if (_ventBaseLocalPos != null && MicroIdleVents != null)
            {
                float amp = 0.0018f + CurrentCoreHeat01 * 0.0038f;
                float freq = 14f + CurrentCoreHeat01 * 22f;
                for (int i = 0; i < MicroIdleVents.Count && i < _ventBaseLocalPos.Length; i++)
                {
                    Transform v = MicroIdleVents[i];
                    if (v == null) continue;
                    float jitter = Mathf.Sin(t * freq + i * 1.9f) * amp;
                    v.localPosition = _ventBaseLocalPos[i] + new Vector3(0f, jitter, 0f);
                }
            }

            // 3. Modulate emissive core/visor shaders & point lights
            ApplyEmissiveStates(t);
        }

        private void LateUpdate()
        {
            // Align and telescope all hydraulic actuator cylinders & chrome rods AFTER boxing animation runs!
            UpdateAllHydraulicPistons();
        }

        public void UpdateAllHydraulicPistons()
        {
            if (PistonLinks == null) return;

            for (int i = 0; i < PistonLinks.Count; i++)
            {
                HydraulicPistonLink link = PistonLinks[i];
                if (link == null || link.AnchorA == null || link.AnchorB == null) continue;

                Vector3 posA = link.AnchorA.position;
                Vector3 posB = link.AnchorB.position;
                Vector3 delta = posB - posA;
                float dist = delta.magnitude;
                if (dist < 0.005f) continue;

                Vector3 dirAB = delta / dist;
                Vector3 upHint = Mathf.Abs(Vector3.Dot(dirAB, Vector3.up)) < 0.96f ? Vector3.up : Vector3.forward;

                if (link.CylinderTransform != null)
                {
                    link.CylinderTransform.position = posA;
                    link.CylinderTransform.rotation = Quaternion.LookRotation(dirAB, upHint);
                    float cylZ = Mathf.Clamp(dist * 0.95f, 0.06f, 0.75f);
                    link.CylinderTransform.localScale = new Vector3(link.CylinderRadiusScale, link.CylinderRadiusScale, cylZ);
                }

                if (link.RodTransform != null)
                {
                    link.RodTransform.position = posB;
                    link.RodTransform.rotation = Quaternion.LookRotation(-dirAB, upHint);
                    float rodZ = Mathf.Clamp(dist * 0.95f, 0.06f, 0.75f);
                    link.RodTransform.localScale = new Vector3(link.RodRadiusScale, link.RodRadiusScale, rodZ);
                }
            }
        }

        private void ApplyEmissiveStates(float t)
        {
            float heat = Mathf.Clamp01(CurrentCoreHeat01);
            float pulse = 0.88f + 0.12f * Mathf.Sin(t * (3.2f + heat * 6.5f));

            if (ReactorCoreRenderer != null)
            {
                if (_coreMpb == null) _coreMpb = new MaterialPropertyBlock();
                ReactorCoreRenderer.GetPropertyBlock(_coreMpb);
                _coreMpb.SetFloat(HeatPropId, heat);
                _coreMpb.SetFloat(HeatLevelPropId, heat);
                _coreMpb.SetFloat(DamagePropId, CurrentTorsoDamage01);
                _coreMpb.SetFloat(DamageLevelPropId, CurrentTorsoDamage01);
                ReactorCoreRenderer.SetPropertyBlock(_coreMpb);
            }

            if (CorePointLight != null)
            {
                CorePointLight.color = Color.Lerp(CoolCoreLightColor, OverheatCoreLightColor, heat);
                CorePointLight.intensity = Mathf.Min(0.75f, BaseCoreLightIntensity * (1f + heat * 0.45f) * pulse);
            }

            // Head visor subtle breathing pulse + damaged glitch flicker
            float visorFlicker = 1f;
            if (CurrentHeadDamage01 > 0.35f)
            {
                float hash = Mathf.PerlinNoise(t * 24f, _phaseSeed);
                if (hash > 0.72f - CurrentHeadDamage01 * 0.25f)
                    visorFlicker = 0.18f;
            }

            if (VisorRenderer != null)
            {
                if (_visorMpb == null) _visorMpb = new MaterialPropertyBlock();
                VisorRenderer.GetPropertyBlock(_visorMpb);
                _visorMpb.SetFloat(DamagePropId, CurrentHeadDamage01);
                _visorMpb.SetFloat(DamageLevelPropId, CurrentHeadDamage01);
                _visorMpb.SetFloat(HeatPropId, CurrentHeadDamage01 * 0.65f);
                _visorMpb.SetFloat(HeatLevelPropId, CurrentHeadDamage01 * 0.65f);
                VisorRenderer.SetPropertyBlock(_visorMpb);
            }

            if (VisorPointLight != null)
            {
                VisorPointLight.color = Color.Lerp(CoolCoreLightColor, OverheatCoreLightColor, CurrentHeadDamage01 * 0.75f);
                VisorPointLight.intensity = BaseVisorLightIntensity * pulse * visorFlicker;
            }
        }
    }
}

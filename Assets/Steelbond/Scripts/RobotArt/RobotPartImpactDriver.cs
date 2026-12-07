using System.Collections.Generic;
using Steelbond.Core;
using UnityEngine;

namespace Steelbond.RobotArt
{
    /// <summary>
    /// Wave 5 physical hit-response driver attached to every robot root:
    /// 1. Localized struck-part armor plate jolt & metallic shudder (~1.5-3.2 cm damped spring compression
    ///    strictly relative to ArmorPlateEntry.InitialLocalPosition/Rotation so rest poses never corrupt).
    /// 2. Non-destructive 0.22s incandescent contact flash (_ImpactFlash via MaterialPropertyBlock)
    ///    on the struck BodyPartId's armor & functional renderers.
    /// 3. Zero-GC pooled spinning beveled metallic armor-flake shrapnel ejected from HitPoint along HitNormal,
    ///    bouncing off the Y=0 ring deck and fading cleanly.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class RobotPartImpactDriver : MonoBehaviour
    {
        private const int BodyPartCount = 5;
        private static readonly int ImpactFlashPropId = Shader.PropertyToID("_ImpactFlash");

        private struct PartImpactState
        {
            public bool JoltActive;
            public float JoltTimer;
            public float JoltDuration;
            public float JoltAmpMeters;
            public Vector3 WorldPushDir;
            public float SeedPhase;

            public bool FlashActive;
            public float FlashTimer;
            public float FlashDuration;
            public float PeakFlash;
        }

        private struct ShrapnelShard
        {
            public Transform Transform;
            public MeshRenderer Renderer;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 AngularVelocityDeg;
            public float BaseScale;
            public float Age;
            public float Lifetime;
            public bool Active;
        }

        [Header("Core References")]
        public RobotRigRefs Rig;
        public Mesh ShardMesh;
        public Material ShardMaterial;
        public Material SecondaryShardMaterial;

        [Header("Jolt & Contact Flash Tuning")]
        [Range(0.01f, 0.045f)] public float MaxJoltMeters = 0.030f;
        [Range(0.10f, 0.45f)] public float JoltDuration = 0.24f;
        [Range(0.10f, 0.40f)] public float FlashDuration = 0.22f;

        [Header("Pooled Armor Shrapnel Tuning")]
        [Range(6, 32)] public int ShardPoolSize = 18;
        public float FloorY = 0.015f;

        public int TotalImpactJolts { get; private set; }
        public int TotalShardsSpawned { get; private set; }
        public int ActiveShrapnelCount { get; private set; }
        public BodyPartId LastJoltedPart { get; private set; } = BodyPartId.TorsoCore;

        private readonly PartImpactState[] _partStates = new PartImpactState[BodyPartCount];
        private MaterialPropertyBlock _mpb;

        private Transform _shrapnelContainer;
        private ShrapnelShard[] _shards;
        private int _nextShardCursor;

        private void Awake()
        {
            if (Rig == null) Rig = GetComponent<RobotRigRefs>();
            _mpb = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            CombatEvents.OnHitLanded += HandleHitLanded;
            CombatEvents.OnCounterBreakerLanded += HandleCounterBreakerLanded;
            CombatEvents.OnGuardCrushed += HandleGuardCrushed;
        }

        private void OnDisable()
        {
            CombatEvents.OnHitLanded -= HandleHitLanded;
            CombatEvents.OnCounterBreakerLanded -= HandleCounterBreakerLanded;
            CombatEvents.OnGuardCrushed -= HandleGuardCrushed;
            RestoreAllActiveJoltsAndFlashes();
        }

        private void OnDestroy()
        {
            if (_shrapnelContainer != null)
            {
                Destroy(_shrapnelContainer.gameObject);
                _shrapnelContainer = null;
            }
            _shards = null;
        }

        public void ResetImpactState()
        {
            RestoreAllActiveJoltsAndFlashes();

            if (_shards != null)
            {
                for (int i = 0; i < _shards.Length; i++)
                {
                    if (_shards[i].Active && _shards[i].Transform != null)
                    {
                        _shards[i].Active = false;
                        _shards[i].Transform.gameObject.SetActive(false);
                    }
                }
            }

            ActiveShrapnelCount = 0;
        }

        /// <summary>
        /// Programmatic / verifier entry point to trigger a localized armor jolt, incandescent contact flash,
        /// and metallic armor-chip shrapnel burst on a specific body part.
        /// </summary>
        public void TriggerImpactFeedback(
            BodyPartId part,
            Vector3 worldHitPoint,
            Vector3 worldHitNormal,
            float intensity01,
            int shardCount,
            bool useSecondaryMaterial = false)
        {
            if (Rig == null) Rig = GetComponent<RobotRigRefs>();
            if (Rig == null) return;

            int idx = (int)part;
            if (idx < 0 || idx >= BodyPartCount) idx = (int)BodyPartId.TorsoCore;

            float clampedIntensity = Mathf.Clamp(intensity01, 0.15f, 1.35f);
            Vector3 pushDir = worldHitNormal.sqrMagnitude > 0.001f
                ? -worldHitNormal.normalized
                : (Rig.transform.position - worldHitPoint).sqrMagnitude > 0.001f
                    ? (Rig.transform.position - worldHitPoint).normalized
                    : -Rig.transform.forward;

            ref var state = ref _partStates[idx];
            state.JoltActive = true;
            state.JoltTimer = JoltDuration;
            state.JoltDuration = JoltDuration;
            state.JoltAmpMeters = Mathf.Clamp(Mathf.Lerp(0.015f, MaxJoltMeters, clampedIntensity), 0.010f, 0.036f);
            state.WorldPushDir = pushDir;
            state.SeedPhase = Time.time * 23.7f + idx * 1.91f;

            state.FlashActive = true;
            state.FlashTimer = FlashDuration;
            state.FlashDuration = FlashDuration;
            state.PeakFlash = Mathf.Clamp01(0.45f + clampedIntensity * 0.55f);

            TotalImpactJolts++;
            LastJoltedPart = part;

            if (shardCount > 0 && Application.isPlaying)
            {
                Vector3 spawnPos = worldHitPoint;
                if (spawnPos.sqrMagnitude < 0.0001f)
                {
                    Transform anchor = Rig.GetPrimaryVfxAnchor(part);
                    spawnPos = anchor != null ? anchor.position : Rig.transform.position + Vector3.up * 1.3f;
                }

                Vector3 ejectNormal = worldHitNormal.sqrMagnitude > 0.001f
                    ? worldHitNormal.normalized
                    : (spawnPos - (Rig.transform.position + Vector3.up * 1.1f)).normalized;
                if (ejectNormal.sqrMagnitude < 0.01f) ejectNormal = Rig.transform.forward;

                SpawnArmorShrapnel(spawnPos, ejectNormal, shardCount, clampedIntensity, useSecondaryMaterial);
            }
        }

        private void HandleHitLanded(AttackHitInfo hit)
        {
            if (Rig == null || hit.DefenderIndex != Rig.FighterIndex) return;

            float dmg01 = Mathf.Clamp01(hit.FinalDamage / 24f);
            float intensity = hit.WasBlocked
                ? Mathf.Lerp(0.28f, 0.55f, dmg01)
                : Mathf.Lerp(0.55f, 1.15f, dmg01);

            if (hit.WasCounterBreaker || hit.CausedGuardCrush)
                intensity = Mathf.Max(intensity, 1.25f);

            int shards = 0;
            if (!hit.WasBlocked && hit.FinalDamage >= 11f)
            {
                shards = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(2f, 5f, dmg01)), 2, 5);
            }
            if (hit.WasCounterBreaker || hit.CausedGuardCrush || hit.CausedArmorDetach)
            {
                shards += 3;
            }

            bool useSecondary = hit.TargetPart == BodyPartId.Head || hit.TargetPart == BodyPartId.LeftArm || hit.TargetPart == BodyPartId.RightArm;
            TriggerImpactFeedback(hit.TargetPart, hit.HitPoint, hit.HitNormal, intensity, shards, useSecondary);
        }

        private void HandleCounterBreakerLanded(int attackerIndex, int defenderIndex, Vector3 hitPoint)
        {
            if (Rig == null || defenderIndex != Rig.FighterIndex) return;

            Vector3 ejectDir = (hitPoint - (Rig.transform.position + Vector3.up * 1.4f)).normalized;
            if (ejectDir.sqrMagnitude < 0.01f) ejectDir = Rig.transform.forward;

            TriggerImpactFeedback(BodyPartId.TorsoCore, hitPoint, ejectDir, 1.20f, shardCount: 4, useSecondaryMaterial: false);
            TriggerImpactFeedback(BodyPartId.Head, hitPoint, ejectDir, 0.90f, shardCount: 0, useSecondaryMaterial: true);
        }

        private void HandleGuardCrushed(int brokenFighterIndex, Vector3 hitPoint)
        {
            if (Rig == null || brokenFighterIndex != Rig.FighterIndex) return;

            Vector3 ejectDir = (hitPoint - (Rig.transform.position + Vector3.up * 1.45f)).normalized;
            if (ejectDir.sqrMagnitude < 0.01f) ejectDir = Rig.transform.forward;

            TriggerImpactFeedback(BodyPartId.LeftArm, hitPoint, ejectDir, 1.25f, shardCount: 3, useSecondaryMaterial: true);
            TriggerImpactFeedback(BodyPartId.RightArm, hitPoint, ejectDir, 1.25f, shardCount: 3, useSecondaryMaterial: true);
        }

        private void LateUpdate()
        {
            if (Rig == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            UpdatePartJoltsAndFlashes(dt);
            UpdateShrapnelPool(dt);
        }

        private void UpdatePartJoltsAndFlashes(float dt)
        {
            for (int p = 0; p < BodyPartCount; p++)
            {
                ref var state = ref _partStates[p];
                BodyPartId part = (BodyPartId)p;

                if (state.JoltActive)
                {
                    state.JoltTimer -= dt;
                    if (state.JoltTimer <= 0f)
                    {
                        state.JoltTimer = 0f;
                        state.JoltActive = false;
                        RestorePartPlates(part);
                    }
                    else
                    {
                        float normRemain = Mathf.Clamp01(state.JoltTimer / Mathf.Max(0.01f, state.JoltDuration));
                        float elapsed = state.JoltDuration - state.JoltTimer;
                        // Damped spring compression punch-in + high-frequency 34 Hz metallic plate shudder
                        float envelope = normRemain * normRemain;
                        float primaryPush = Mathf.Sin(Mathf.Min(1f, elapsed / 0.065f) * Mathf.PI * 0.5f) * envelope;
                        float shudder = Mathf.Sin(elapsed * 214f + state.SeedPhase) * envelope * 0.42f;
                        float rotShudderDeg = Mathf.Sin(elapsed * 188f + state.SeedPhase * 1.3f) * envelope * (state.JoltAmpMeters * 175f);

                        ApplyPartPlateJolt(part, state.WorldPushDir, state.JoltAmpMeters * (primaryPush + shudder), rotShudderDeg);
                    }
                }

                if (state.FlashActive)
                {
                    state.FlashTimer -= dt;
                    if (state.FlashTimer <= 0f)
                    {
                        state.FlashTimer = 0f;
                        state.FlashActive = false;
                        SetPartImpactFlash(part, 0f);
                    }
                    else
                    {
                        float normRemain = Mathf.Clamp01(state.FlashTimer / Mathf.Max(0.01f, state.FlashDuration));
                        // Snappy incandescent flash decaying smoothly over 0.22s
                        float flashVal = state.PeakFlash * (normRemain * normRemain);
                        SetPartImpactFlash(part, flashVal);
                    }
                }
            }
        }

        private void ApplyPartPlateJolt(BodyPartId part, Vector3 worldPushDir, float dispMeters, float rotDeg)
        {
            var plates = Rig.ArmorPlates;
            for (int i = 0; i < plates.Count; i++)
            {
                var entry = plates[i];
                if (entry == null || entry.Part != part || entry.IsDetached || !entry.InitialPoseCaptured || entry.PlateTransform == null)
                    continue;

                Transform t = entry.PlateTransform;
                Transform parent = t.parent;
                Vector3 localDir = parent != null ? parent.InverseTransformDirection(worldPushDir) : worldPushDir;
                if (localDir.sqrMagnitude > 0.0001f) localDir.Normalize();

                float plateVar = ((i & 1) == 0 ? 1f : -0.82f);
                t.localPosition = entry.InitialLocalPosition + localDir * dispMeters;
                t.localRotation = entry.InitialLocalRotation * Quaternion.Euler(rotDeg * 0.65f, rotDeg * plateVar, rotDeg * -0.45f * plateVar);
            }
        }

        private void RestorePartPlates(BodyPartId part)
        {
            var plates = Rig.ArmorPlates;
            for (int i = 0; i < plates.Count; i++)
            {
                var entry = plates[i];
                if (entry == null || entry.Part != part || entry.IsDetached || !entry.InitialPoseCaptured || entry.PlateTransform == null)
                    continue;

                entry.PlateTransform.localPosition = entry.InitialLocalPosition;
                entry.PlateTransform.localRotation = entry.InitialLocalRotation;
            }
        }

        private void SetPartImpactFlash(BodyPartId part, float flash01)
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            var group = Rig.GetPartGroup(part);
            if (group == null) return;

            ApplyFlashToList(group.ArmorRenderers, flash01);
            ApplyFlashToList(group.FunctionalRenderers, flash01 * 0.72f);
        }

        private void ApplyFlashToList(List<Renderer> renderers, float flash01)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Count; i++)
            {
                var r = renderers[i];
                if (r == null || r.sharedMaterial == null) continue;
                if (!r.sharedMaterial.HasProperty(ImpactFlashPropId)) continue;

                r.GetPropertyBlock(_mpb);
                _mpb.SetFloat(ImpactFlashPropId, flash01);
                r.SetPropertyBlock(_mpb);
            }
        }

        private void RestoreAllActiveJoltsAndFlashes()
        {
            if (Rig == null) return;
            for (int p = 0; p < BodyPartCount; p++)
            {
                BodyPartId part = (BodyPartId)p;
                if (_partStates[p].JoltActive)
                {
                    _partStates[p].JoltActive = false;
                    _partStates[p].JoltTimer = 0f;
                    RestorePartPlates(part);
                }
                if (_partStates[p].FlashActive)
                {
                    _partStates[p].FlashActive = false;
                    _partStates[p].FlashTimer = 0f;
                    SetPartImpactFlash(part, 0f);
                }
            }
        }

        private void EnsureShrapnelPool()
        {
            if (_shards != null) return;

            int count = Mathf.Clamp(ShardPoolSize, 6, 32);
            _shards = new ShrapnelShard[count];

            var poolGo = new GameObject($"ShrapnelPool_{gameObject.name}");
            _shrapnelContainer = poolGo.transform;

            Mesh mesh = ShardMesh != null ? ShardMesh : ProceduralMechaMeshKit.GetOrCreateMesh(MechaMeshId.ArmorChipShard);
            Material mat = ShardMaterial != null
                ? ShardMaterial
                : RobotMaterialLibrary.GetOrCreateMaterial(
                    Rig != null && Rig.ModelId == RobotModelId.ObsidianRex
                        ? RobotMaterialId.ObsidianArmorCarbon
                        : RobotMaterialId.IroncladArmorGunmetal);

            for (int i = 0; i < count; i++)
            {
                var go = new GameObject($"ArmorShard_{i:00}");
                go.transform.SetParent(_shrapnelContainer, false);

                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;

                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = true;

                go.SetActive(false);

                _shards[i] = new ShrapnelShard
                {
                    Transform = go.transform,
                    Renderer = mr,
                    Active = false
                };
            }
        }

        private void SpawnArmorShrapnel(Vector3 origin, Vector3 normal, int count, float intensity01, bool useSecondaryMaterial)
        {
            EnsureShrapnelPool();
            if (_shards == null || _shards.Length == 0) return;

            Material chosenMat = (useSecondaryMaterial && SecondaryShardMaterial != null)
                ? SecondaryShardMaterial
                : ShardMaterial;

            Vector3 n = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            Vector3 tangentA = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 tangentB = Vector3.Cross(n, tangentA).normalized;

            int clampedCount = Mathf.Clamp(count, 1, 8);
            for (int i = 0; i < clampedCount; i++)
            {
                int slot = _nextShardCursor % _shards.Length;
                _nextShardCursor++;

                ref var s = ref _shards[slot];
                if (s.Transform == null) continue;

                float coneAngle = Random.Range(0f, Mathf.PI * 2f);
                float coneSpread = Random.Range(0.20f, 0.72f);
                Vector3 dir = (n + (tangentA * Mathf.Cos(coneAngle) + tangentB * Mathf.Sin(coneAngle)) * coneSpread + Vector3.up * Random.Range(0.18f, 0.52f)).normalized;

                float speed = Random.Range(2.6f, 5.8f) * Mathf.Lerp(0.85f, 1.25f, intensity01);
                s.Position = origin + n * 0.025f + Random.insideUnitSphere * 0.03f;
                s.Velocity = dir * speed;
                s.AngularVelocityDeg = new Vector3(
                    Random.Range(-880f, 880f),
                    Random.Range(-960f, 960f),
                    Random.Range(-840f, 840f));
                s.BaseScale = Random.Range(0.75f, 1.38f);
                s.Age = 0f;
                s.Lifetime = Random.Range(1.00f, 1.42f);
                s.Active = true;

                if (s.Renderer != null && chosenMat != null)
                    s.Renderer.sharedMaterial = chosenMat;

                s.Transform.SetPositionAndRotation(s.Position, Random.rotation);
                s.Transform.localScale = Vector3.one * s.BaseScale;
                s.Transform.gameObject.SetActive(true);

                TotalShardsSpawned++;
            }
        }

        private void UpdateShrapnelPool(float dt)
        {
            if (_shards == null)
            {
                ActiveShrapnelCount = 0;
                return;
            }

            int active = 0;
            for (int i = 0; i < _shards.Length; i++)
            {
                ref var s = ref _shards[i];
                if (!s.Active || s.Transform == null) continue;

                s.Age += dt;
                if (s.Age >= s.Lifetime)
                {
                    s.Active = false;
                    s.Transform.gameObject.SetActive(false);
                    continue;
                }

                // Ballistic arc + crisp metallic bounce off Y=0 ring canvas
                s.Velocity.y -= 14.5f * dt;
                s.Position += s.Velocity * dt;

                if (s.Position.y <= FloorY)
                {
                    s.Position.y = FloorY;
                    if (s.Velocity.y < -0.55f)
                    {
                        s.Velocity.y = -s.Velocity.y * 0.44f;
                        s.Velocity.x *= 0.78f;
                        s.Velocity.z *= 0.78f;
                        s.AngularVelocityDeg *= 0.68f;
                    }
                    else
                    {
                        s.Velocity.y = 0f;
                        s.Velocity.x *= Mathf.Max(0f, 1f - dt * 5.5f);
                        s.Velocity.z *= Mathf.Max(0f, 1f - dt * 5.5f);
                        s.AngularVelocityDeg *= Mathf.Max(0f, 1f - dt * 6.0f);
                    }
                }

                s.Transform.position = s.Position;
                s.Transform.Rotate(s.AngularVelocityDeg * dt, Space.Self);

                float remainFrac = 1f - (s.Age / s.Lifetime);
                float scaleMul = remainFrac < 0.35f ? (remainFrac / 0.35f) : 1f;
                s.Transform.localScale = Vector3.one * (s.BaseScale * scaleMul);

                active++;
            }

            ActiveShrapnelCount = active;
        }
    }
}

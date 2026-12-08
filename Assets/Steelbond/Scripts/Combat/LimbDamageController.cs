using System;
using UnityEngine;
using Steelbond.Core;

namespace Steelbond.Combat
{
    /// <summary>
    /// Returned when damage is applied to a specific limb, summarizing effective damage,
    /// armor detachment, UFC-5 MaxHealCap degradation, and any triggered stoppage.
    /// </summary>
    public struct LimbDamageResult
    {
        public BodyPartId Part;
        public float EffectiveDamage;
        public float CapDegradation;
        public float NewIntegrity;
        public float NewMaxHealCap;
        public bool DetachedTier1;
        public bool DetachedTier2;
        public bool CausedArmorDetach;
        public bool CausedElectricalStun;
        public FightStoppageReason TriggeredStoppage;
    }

    /// <summary>
    /// Manages independent 5-limb mechanical durability (no shared HP bar),
    /// EA UFC 5 style MaxHealCap degradation, CoreHeat & HeadOverload simulation,
    /// visual armor detachment on RobotRigRefs, gameplay debuff multipliers,
    /// Coach-Robot Bond progression, and all 4+1 match stoppage rules.
    /// </summary>
    [DisallowMultipleComponent]
    public class LimbDamageController : MonoBehaviour
    {
        public const float MaxHealCapFloor = 25f;
        public const float Tier1DetachDamageThreshold = 0.45f;
        public const float Tier2DetachDamageThreshold = 0.75f;
        public const float ExposedCapPenaltyBeta = 0.22f;
        public const float CoreOverheatSustainedSeconds = 2.5f;
        public const float CriticalLimbThreshold = 15f;
        public const int MaxAllowedKnockdowns = 3;

        [Header("References")]
        [SerializeField] private RobotRigRefs rigRefs;

        [Header("Live Vitals (No Shared HP Bar)")]
        [SerializeField] private RobotVitalsSnapshot vitals = RobotVitalsSnapshot.CreateDefault(0, "IRONCLAD MK-IV", RobotModelId.IroncladMkIV);

        [Header("Thermal & Neural State")]
        [SerializeField, Range(0f, 100f)] private float headOverload;
        [SerializeField] private float coreOverheatTimer;
        [SerializeField] private ArenaHazardMode currentHazardMode = ArenaHazardMode.Dry;

        [Header("Coach-Robot Bond Progression")]
        [SerializeField] private int bondXp;
        [SerializeField] private float heatReductionBuffTimer;
        [SerializeField] private float calibrationJitterTimer;

        [Header("Match Statistics (For Decision Points)")]
        [SerializeField] private float totalDamageDealt;
        [SerializeField] private int armorPlatesBrokenCount;
        [SerializeField] private int cleanHitsLanded;

        private static readonly int PropDamageId = Shader.PropertyToID("_Damage");
        private static readonly int PropDamageLevelId = Shader.PropertyToID("_DamageLevel");
        private static readonly int PropHeatId = Shader.PropertyToID("_Heat");
        private static readonly int PropHeatLevelId = Shader.PropertyToID("_HeatLevel");
        private static readonly int PropImpactFlashId = Shader.PropertyToID("_ImpactFlash");

        private MaterialPropertyBlock _wearMpb;
        private readonly float[] _partImpactFlash = new float[5];
        private float _wearSyncTimer;
        private float _visualHeatSyncTimer;
        private float _overheatAlarmCooldown;
        private bool _stoppageSignaled;
        private bool _survivedKnockdownThisMatch;

        public event Action<int, FightStoppageReason> OnStoppageConditionMet;

        public RobotRigRefs Rig => rigRefs;
        public RobotVitalsSnapshot Vitals => vitals;
        public int FighterIndex => vitals != null ? vitals.FighterIndex : 0;
        public float HeadOverload => headOverload;
        public float HeadOverload01 => Mathf.Clamp01(headOverload / 100f);
        public float CoreHeat => vitals != null ? vitals.CoreHeat : 0f;
        public float CoreHeat01 => Mathf.Clamp01(CoreHeat / 100f);
        public float CoreOverheatTimer => coreOverheatTimer;
        public bool IsCoreOverheating => CoreHeat >= 99.5f;
        public float GuardStability => vitals != null ? vitals.GuardStability : 100f;
        public bool IsGuardCrushed => vitals != null && vitals.IsGuardCrushed;
        public bool IsUnderdogSurgeActive => vitals != null && vitals.IsUnderdogSurgeActive;
        public float UnderdogSpeedMultiplier => IsUnderdogSurgeActive ? 1.12f : 1.0f;
        public ArenaHazardMode CurrentHazardMode => currentHazardMode;
        public int BondLevel => vitals != null ? vitals.BondLevel : 1;
        public int BondXp => bondXp;
        public int NextBondLevelXp => ComputeXpForLevel(BondLevel);
        public bool HasCalibrationHeatBuff => heatReductionBuffTimer > 0f;
        public bool HasCalibrationJitter => calibrationJitterTimer > 0f;
        public float TotalDamageDealt => totalDamageDealt;
        public int ArmorPlatesBrokenCount => armorPlatesBrokenCount;
        public int CleanHitsLanded => cleanHitsLanded;

        private void Awake()
        {
            _wearMpb = new MaterialPropertyBlock();
            if (rigRefs == null)
            {
                rigRefs = GetComponent<RobotRigRefs>();
            }

            if (vitals == null)
            {
                string displayName = rigRefs != null && !string.IsNullOrEmpty(rigRefs.DisplayName)
                    ? rigRefs.DisplayName
                    : gameObject.name;
                int index = rigRefs != null ? rigRefs.FighterIndex : 0;
                RobotModelId model = rigRefs != null ? rigRefs.ModelId : RobotModelId.IroncladMkIV;
                vitals = RobotVitalsSnapshot.CreateDefault(index, displayName, model);
            }
        }

        private void OnEnable()
        {
            CombatEvents.OnArenaHazardChanged += HandleArenaHazardChanged;
        }

        private void OnDisable()
        {
            CombatEvents.OnArenaHazardChanged -= HandleArenaHazardChanged;
        }

        private void Update()
        {
            if (vitals == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            UpdatePassiveCoolingAndDecay(dt);
            UpdateBuffTimers(dt);
            UpdateLiveBattleWearAndThermalMpb(dt);
        }

        public void Initialize(int fighterIndex, string fighterName, RobotModelId modelId, RobotRigRefs rig)
        {
            rigRefs = rig != null ? rig : GetComponent<RobotRigRefs>();
            int existingBond = vitals != null ? Mathf.Clamp(vitals.BondLevel, 1, 50) : 1;

            vitals = RobotVitalsSnapshot.CreateDefault(
                fighterIndex,
                string.IsNullOrEmpty(fighterName) ? (rigRefs != null ? rigRefs.DisplayName : $"FIGHTER {fighterIndex + 1}") : fighterName,
                modelId);
            vitals.BondLevel = existingBond;

            headOverload = 0f;
            coreOverheatTimer = 0f;
            totalDamageDealt = 0f;
            armorPlatesBrokenCount = 0;
            cleanHitsLanded = 0;
            heatReductionBuffTimer = 0f;
            calibrationJitterTimer = 0f;
            _stoppageSignaled = false;
            _survivedKnockdownThisMatch = false;
            vitals.GuardStability = 100f;
            vitals.IsGuardCrushed = false;
            vitals.IsUnderdogSurgeActive = false;

            if (rigRefs != null)
            {
                rigRefs.FighterIndex = fighterIndex;
                rigRefs.ModelId = modelId;
                rigRefs.ResetAllArmorAndVisuals();
            }

            ResetBattleWearFlashAndSyncAll();
            SyncCockpitCrackLevel();
            BroadcastAllLimbsAndVitals();
        }

        public void SetArenaHazardMode(ArenaHazardMode mode)
        {
            currentHazardMode = mode;
        }

        private void HandleArenaHazardChanged(ArenaHazardMode mode)
        {
            currentHazardMode = mode;
        }

        /// <summary>
        /// Part-specific permanent MaxHealCap degradation alpha (EA UFC 5 style).
        /// Head: 0.36, TorsoCore: 0.32, Arms: 0.30, Legs: 0.34.
        /// </summary>
        public static float GetPartCapDegradationAlpha(BodyPartId part)
        {
            switch (part)
            {
                case BodyPartId.Head: return 0.36f;
                case BodyPartId.TorsoCore: return 0.32f;
                case BodyPartId.LeftArm: return 0.30f;
                case BodyPartId.RightArm: return 0.30f;
                case BodyPartId.Legs: return 0.34f;
                default: return 0.32f;
            }
        }

        /// <summary>
        /// Armor protection multiplier from Master Plan:
        /// 0.80 when outer armor intact, 1.00 when cracked/tier-1 detached, 1.35 when exposed endoskeleton.
        /// </summary>
        public float GetArmorDamageMultiplier(BodyPartId part)
        {
            PartDurabilityState state = vitals.GetPart(part);
            if (state.ArmorTier2Detached || state.CurrentIntegrity < 35f)
            {
                return 1.35f;
            }
            if (state.ArmorTier1Detached || state.CurrentIntegrity < 65f)
            {
                return 1.00f;
            }
            return 0.80f;
        }

        /// <summary>
        /// Returns damage mitigation ratio (0..0.70) for the given target body part & active guard.
        /// HighGuard protects Head/Arms; LowGuard protects TorsoCore/Legs.
        /// </summary>
        public float GetGuardMitigation(BodyPartId targetPart, GuardState guard)
        {
            bool matchesZone = false;
            if (guard == GuardState.HighGuard)
            {
                matchesZone = targetPart == BodyPartId.Head || targetPart == BodyPartId.LeftArm || targetPart == BodyPartId.RightArm;
            }
            else if (guard == GuardState.LowGuard)
            {
                matchesZone = targetPart == BodyPartId.TorsoCore || targetPart == BodyPartId.Legs;
            }

            if (!matchesZone) return 0f;

            float avgArmIntegrity = (vitals.LeftArm.CurrentIntegrity + vitals.RightArm.CurrentIntegrity) * 0.5f;
            return avgArmIntegrity > 40f ? 0.70f : 0.42f;
        }

        /// <summary>
        /// Applies damage directly to a single limb, updating UFC-5 MaxHealCap degradation,
        /// thermal/neural loads, Tier-1 (~45%) and Tier-2 (~75%) armor detachment,
        /// RobotRigRefs shader visuals, repair fault classification, and stoppage checks.
        /// </summary>
        public LimbDamageResult ApplyDamage(
            BodyPartId part,
            float damage,
            float heatAdded,
            float balanceDamage,
            Vector3 impactForce,
            bool isBlocked = false)
        {
            var result = new LimbDamageResult
            {
                Part = part,
                TriggeredStoppage = FightStoppageReason.None
            };

            if (vitals == null) return result;

            PartDurabilityState state = vitals.GetPart(part);
            bool wasExposed = state.IsArmorExposed || state.CurrentIntegrity < 35f;

            // Rain hazard amplifies electrical damage on exposed endoskeleton limbs
            float rainMultiplier = 1f;
            if (currentHazardMode == ArenaHazardMode.Rain && wasExposed &&
                (part == BodyPartId.Head || part == BodyPartId.LeftArm || part == BodyPartId.RightArm || part == BodyPartId.TorsoCore))
            {
                rainMultiplier = 1.25f;
                result.CausedElectricalStun = !isBlocked;
            }

            float effectiveDamage = Mathf.Max(0f, damage * rainMultiplier);
            float alpha = GetPartCapDegradationAlpha(part);
            float degradationFactor = alpha + (wasExposed ? ExposedCapPenaltyBeta : 0f);
            float capLoss = effectiveDamage * degradationFactor;

            float oldCap = state.MaxHealCap;
            state.MaxHealCap = Mathf.Max(MaxHealCapFloor, state.MaxHealCap - capLoss);
            state.CurrentIntegrity = Mathf.Clamp(state.CurrentIntegrity - effectiveDamage, 0f, state.MaxHealCap);

            // Local limb heat & global CoreHeat
            float heatScale = HasCalibrationHeatBuff ? 0.85f : 1f;
            float scaledHeat = Mathf.Max(0f, heatAdded * heatScale);
            state.Heat = Mathf.Clamp(state.Heat + scaledHeat, 0f, 100f);

            if (part == BodyPartId.TorsoCore)
            {
                AddCoreHeat(scaledHeat * 1.15f + effectiveDamage * 0.45f);
                state.Heat = vitals.CoreHeat;
            }
            else if (scaledHeat > 0f)
            {
                AddCoreHeat(scaledHeat * 0.35f);
            }

            // Head overload trauma accumulation
            if (part == BodyPartId.Head && !isBlocked)
            {
                float overloadGain = effectiveDamage * (wasExposed ? 1.75f : 1.30f);
                if (result.CausedElectricalStun) overloadGain *= 1.2f;
                headOverload = Mathf.Clamp(headOverload + overloadGain, 0f, 100f);
                state.Heat = Mathf.Max(state.Heat, headOverload);
            }

            // Balance stability loss (amplified if legs are damaged or hitting legs/head)
            float legBalancePenalty = vitals.Legs.CurrentIntegrity < 40f ? 1.35f : 1.0f;
            if (part == BodyPartId.Legs) legBalancePenalty *= 1.35f;
            if (part == BodyPartId.Head && !isBlocked) legBalancePenalty *= 1.15f;
            vitals.BalanceStability = Mathf.Clamp(vitals.BalanceStability - Mathf.Max(0f, balanceDamage * legBalancePenalty), 0f, 100f);

            // Evaluate Tier-1 (~45% limb damage) and Tier-2 (~75% limb damage) armor detachment
            float damage01 = state.Damage01;
            bool triggerDetachTier1 = !state.ArmorTier1Detached && damage01 >= Tier1DetachDamageThreshold;
            bool triggerDetachTier2 = !state.ArmorTier2Detached && damage01 >= Tier2DetachDamageThreshold;

            if (triggerDetachTier1) state.ArmorTier1Detached = true;
            if (triggerDetachTier2) state.ArmorTier2Detached = true;

            // Update diagnostic repair fault for 60s Pit-Stop
            state.ActiveFault = DetermineActiveFault(state, vitals.CoreHeat, headOverload);

            vitals.SetPart(state);

            // Drive RobotRigRefs shaders & physical armor plate ejection
            if (rigRefs != null)
            {
                float visualHeat01 = part == BodyPartId.TorsoCore ? CoreHeat01 : state.Heat01;
                if (triggerDetachTier1 && triggerDetachTier2)
                {
                    rigRefs.ApplyPartVisualDamage(part, damage01, visualHeat01, true, impactForce);
                    rigRefs.ApplyPartVisualDamage(part, damage01, visualHeat01, true, impactForce * 0.85f + Vector3.up * 1.5f);
                }
                else
                {
                    rigRefs.ApplyPartVisualDamage(part, damage01, visualHeat01, triggerDetachTier1 || triggerDetachTier2, impactForce);
                }
            }

            if (part == BodyPartId.Head)
            {
                SyncCockpitCrackLevel();
            }

            // Wave 18 Live Progressive Battle-Wear & Impact Flash (0-GC MPB)
            int partIdx = (int)part;
            if (partIdx >= 0 && partIdx < _partImpactFlash.Length)
            {
                _partImpactFlash[partIdx] = Mathf.Max(_partImpactFlash[partIdx], isBlocked ? 0.45f : 1.0f);
                SyncPartBattleWearMpb(part, ComputeThermalGlow01(part));
            }

            // Emit Core events
            EvaluateUnderdogSurgeState();
            CombatEvents.RaiseLimbDamageUpdated(FighterIndex, state);
            CombatEvents.RaiseVitalsUpdated(vitals.Clone());

            // Check stoppage conditions
            FightStoppageReason stoppage = EvaluateStoppage(failedTenCount: false, lethalTorsoHit: (part == BodyPartId.TorsoCore && !isBlocked));
            if (stoppage != FightStoppageReason.None && !_stoppageSignaled)
            {
                _stoppageSignaled = true;
                OnStoppageConditionMet?.Invoke(FighterIndex, stoppage);
            }

            result.EffectiveDamage = effectiveDamage;
            result.CapDegradation = oldCap - state.MaxHealCap;
            result.NewIntegrity = state.CurrentIntegrity;
            result.NewMaxHealCap = state.MaxHealCap;
            result.DetachedTier1 = triggerDetachTier1;
            result.DetachedTier2 = triggerDetachTier2;
            result.CausedArmorDetach = triggerDetachTier1 || triggerDetachTier2;
            result.TriggeredStoppage = stoppage;
            return result;
        }

        /// <summary>
        /// Adds heat to the central reactor core (e.g. heavy punches, Overdrive, torso damage).
        /// </summary>
        public void AddCoreHeat(float amount)
        {
            if (vitals == null || amount <= 0f) return;

            float torsoDamageMult = vitals.TorsoCore.CurrentIntegrity < 35f ? 1.30f : 1.0f;
            float buffMult = HasCalibrationHeatBuff ? 0.85f : 1.0f;

            vitals.CoreHeat = Mathf.Clamp(vitals.CoreHeat + amount * torsoDamageMult * buffMult, 0f, 100f);
            PartDurabilityState torso = vitals.TorsoCore;
            torso.Heat = vitals.CoreHeat;
            torso.ActiveFault = DetermineActiveFault(torso, vitals.CoreHeat, headOverload);
            vitals.SetPart(torso);

            if (vitals.CoreHeat >= 82f && _overheatAlarmCooldown <= 0f)
            {
                _overheatAlarmCooldown = 2.4f;
                Vector3 pos = rigRefs != null && rigRefs.ChestCore != null ? rigRefs.ChestCore.position : transform.position + Vector3.up * 1.6f;
                ServiceHub.CombatAudio?.PlayOverheatAlarm(pos, CoreHeat01);
                if (rigRefs != null)
                {
                    ServiceHub.CombatVfx?.SpawnOverheatSteam(rigRefs.GetPrimaryVfxAnchor(BodyPartId.TorsoCore), CoreHeat01);
                }
            }
        }

        /// <summary>
        /// Removes CoreHeat directly (e.g. Pit-Stop coolant purge, quick cool, or defensive venting).
        /// </summary>
        public void CoolCore(float amount)
        {
            if (vitals == null || amount <= 0f) return;

            vitals.CoreHeat = Mathf.Clamp(vitals.CoreHeat - amount, 0f, 100f);
            if (vitals.CoreHeat < 95f)
            {
                coreOverheatTimer = Mathf.Max(0f, coreOverheatTimer - 1.5f);
            }

            PartDurabilityState torso = vitals.TorsoCore;
            torso.Heat = vitals.CoreHeat;
            torso.ActiveFault = DetermineActiveFault(torso, vitals.CoreHeat, headOverload);
            vitals.SetPart(torso);

            if (rigRefs != null)
            {
                rigRefs.ApplyPartVisualDamage(BodyPartId.TorsoCore, torso.Damage01, CoreHeat01, false, Vector3.zero);
            }

            CombatEvents.RaiseLimbDamageUpdated(FighterIndex, torso);
            CombatEvents.RaiseVitalsUpdated(vitals.Clone());
        }

        public void ConsumeStamina(float amount)
        {
            if (vitals == null || amount <= 0f) return;
            vitals.Stamina = Mathf.Clamp(vitals.Stamina - amount, 0f, vitals.MaxStamina);
        }

        /// <summary>
        /// Wave 18: Restores Stamina immediately (e.g., +12 on a Timed Perfect Parry) and notifies HUD.
        /// </summary>
        public void RestoreStamina(float amount)
        {
            if (vitals == null || amount <= 0f) return;
            vitals.Stamina = Mathf.Clamp(vitals.Stamina + amount, 0f, vitals.MaxStamina);
            CombatEvents.RaiseVitalsUpdated(vitals.Clone());
        }

        public void AddOverdriveCharge(float amount)
        {
            if (vitals == null || amount == 0f) return;
            vitals.OverdriveCharge = Mathf.Clamp(vitals.OverdriveCharge + amount, 0f, 100f);
        }

        public void RecoverBalance(float amount)
        {
            if (vitals == null || amount <= 0f) return;
            vitals.BalanceStability = Mathf.Clamp(vitals.BalanceStability + amount, 0f, 100f);
        }

        public void RecordOffensiveStats(float damageDealt, bool cleanHit, bool brokeArmor)
        {
            totalDamageDealt += Mathf.Max(0f, damageDealt);
            if (cleanHit) cleanHitsLanded++;
            if (brokeArmor) armorPlatesBrokenCount++;
        }

        public void RegisterKnockdown()
        {
            if (vitals == null) return;
            vitals.IsKnockedDown = true;
            vitals.KnockdownCount++;
            vitals.BalanceStability = 0f;
            CombatEvents.RaiseVitalsUpdated(vitals.Clone());

            FightStoppageReason stoppage = EvaluateStoppage(failedTenCount: false);
            if (stoppage != FightStoppageReason.None && !_stoppageSignaled)
            {
                _stoppageSignaled = true;
                OnStoppageConditionMet?.Invoke(FighterIndex, stoppage);
            }
        }

        public void MarkRecoveredFromKnockdown()
        {
            if (vitals == null) return;
            vitals.IsKnockedDown = false;
            vitals.BalanceStability = 78f;
            vitals.Stamina = Mathf.Max(vitals.Stamina, 58f);
            vitals.GuardStability = Mathf.Max(vitals.GuardStability, 70f);
            vitals.IsGuardCrushed = false;
            headOverload = Mathf.Min(headOverload, 55f);
            _survivedKnockdownThisMatch = true;
            EvaluateUnderdogSurgeState();
            CombatEvents.RaiseVitalsUpdated(vitals.Clone());
        }

        /// <summary>
        /// Drains GuardStability when blocking incoming blows. Returns true if GuardStability hits <= 0 (Guard Crush!).
        /// </summary>
        public bool DrainGuardStability(float drainAmount)
        {
            if (vitals == null || drainAmount <= 0f || vitals.IsGuardCrushed) return false;

            vitals.GuardStability = Mathf.Clamp(vitals.GuardStability - drainAmount, 0f, 100f);
            if (vitals.GuardStability <= 0.01f)
            {
                vitals.GuardStability = 0f;
                vitals.IsGuardCrushed = true;
                vitals.CurrentGuard = GuardState.None;
                CombatEvents.RaiseVitalsUpdated(vitals.Clone());
                return true;
            }
            CombatEvents.RaiseVitalsUpdated(vitals.Clone());
            return false;
        }

        public void RecoverFromGuardCrush()
        {
            if (vitals == null) return;
            vitals.IsGuardCrushed = false;
            vitals.GuardStability = Mathf.Max(vitals.GuardStability, 65f);
            CombatEvents.RaiseVitalsUpdated(vitals.Clone());
        }

        /// <summary>
        /// Atom Underdog Bond Surge: activates when average limb integrity drops below 38%
        /// OR after surviving a knockdown with Coach BondLevel >= 1 (+12% strike speed, +30% stamina regen!).
        /// </summary>
        public void EvaluateUnderdogSurgeState()
        {
            if (vitals == null) return;

            bool prev = vitals.IsUnderdogSurgeActive;
            float avg01 = vitals.GetAverageIntegrity01();
            bool shouldBeActive = !vitals.IsKnockedDown && vitals.BondLevel >= 1 &&
                                  (avg01 < 0.38f || _survivedKnockdownThisMatch || (prev && avg01 < 0.50f));

            if (shouldBeActive != prev)
            {
                vitals.IsUnderdogSurgeActive = shouldBeActive;
                CombatEvents.RaiseUnderdogSurgeChanged(FighterIndex, shouldBeActive);
                CombatEvents.RaiseVitalsUpdated(vitals.Clone());
            }
        }

        public void SetGuardState(GuardState guard)
        {
            if (vitals == null || vitals.CurrentGuard == guard) return;
            vitals.CurrentGuard = guard;
        }

        // ------------------------------------------------------------------
        // Gameplay Debuff Multipliers (Master Plan Damage-to-Gameplay Matrix)
        // ------------------------------------------------------------------

        public float GetArmSpeedMultiplier(BodyPartId armPart)
        {
            if (vitals == null) return 1f;
            BodyPartId resolved = armPart == BodyPartId.RightArm ? BodyPartId.RightArm : BodyPartId.LeftArm;
            float integrity = vitals.GetPart(resolved).CurrentIntegrity;

            if (integrity >= 70f) return 1.00f;
            if (integrity >= 35f) return 0.87f;
            if (integrity >= 15f) return 0.72f;
            return 0.56f;
        }

        public float GetArmDamageMultiplier(BodyPartId armPart)
        {
            if (vitals == null) return 1f;
            BodyPartId resolved = armPart == BodyPartId.RightArm ? BodyPartId.RightArm : BodyPartId.LeftArm;
            float integrity = vitals.GetPart(resolved).CurrentIntegrity;

            if (integrity >= 70f) return 1.00f;
            if (integrity >= 35f) return 0.82f;
            if (integrity >= 15f) return 0.58f;
            return 0.38f;
        }

        public bool CanExecuteHeavyAttackWithArm(BodyPartId armPart)
        {
            if (vitals == null) return true;
            BodyPartId resolved = armPart == BodyPartId.RightArm ? BodyPartId.RightArm : BodyPartId.LeftArm;
            return vitals.GetPart(resolved).CurrentIntegrity >= CriticalLimbThreshold;
        }

        public float GetLegMobilityMultiplier()
        {
            if (vitals == null) return 1f;
            float integrity = vitals.Legs.CurrentIntegrity;

            if (integrity >= 70f) return 1.00f;
            if (integrity >= 35f) return 0.85f;
            if (integrity >= 15f) return 0.60f;
            return 0.40f;
        }

        public float GetLegDamageMultiplier()
        {
            if (vitals == null) return 1f;
            float integrity = vitals.Legs.CurrentIntegrity;

            if (integrity >= 70f) return 1.00f;
            if (integrity >= 35f) return 0.84f;
            if (integrity >= 15f) return 0.60f;
            return 0.42f;
        }

        public bool CanExecuteHeavyKick()
        {
            if (vitals == null) return true;
            return vitals.Legs.CurrentIntegrity >= CriticalLimbThreshold;
        }

        public float GetAttackSpeedMultiplier(BodyPartId limbPart)
        {
            return limbPart == BodyPartId.Legs
                ? Mathf.Lerp(0.58f, 1.00f, GetLegMobilityMultiplier())
                : GetArmSpeedMultiplier(limbPart);
        }

        public float GetAttackDamageMultiplier(BodyPartId limbPart)
        {
            return limbPart == BodyPartId.Legs
                ? GetLegDamageMultiplier()
                : GetArmDamageMultiplier(limbPart);
        }

        public bool CanExecuteHeavyAttackWithLimb(BodyPartId limbPart)
        {
            return limbPart == BodyPartId.Legs
                ? CanExecuteHeavyKick()
                : CanExecuteHeavyAttackWithArm(limbPart);
        }

        public float GetHeadGlitchIntensity01()
        {
            if (vitals == null) return 0f;
            float headIntegrity = vitals.Head.CurrentIntegrity;
            float integrityGlitch = headIntegrity >= 70f ? 0f : Mathf.Clamp01((70f - headIntegrity) / 70f);
            float overloadGlitch = Mathf.Clamp01((headOverload - 35f) / 65f);
            return Mathf.Clamp01(Mathf.Max(integrityGlitch, overloadGlitch));
        }

        public float GetVoiceCommandDelaySeconds()
        {
            float baseDelay = 0.22f;
            float headIntegrity = vitals != null ? vitals.Head.CurrentIntegrity : 100f;
            if (headIntegrity < 35f) baseDelay += 0.22f;
            else if (headIntegrity < 70f) baseDelay += 0.10f;

            // Coach-Robot Bond reduces voice execution delay by 2.4ms per level (up to -120ms at Lv 50)
            float bondReduction = 0.0024f * Mathf.Clamp(BondLevel, 1, 50);
            return Mathf.Clamp(baseDelay - bondReduction, 0.05f, 0.45f);
        }

        // ------------------------------------------------------------------
        // Stoppage Evaluation (All 4 + 1 Rules)
        // ------------------------------------------------------------------

        public int GetCriticallyDisabledLimbCount(float threshold = CriticalLimbThreshold)
        {
            if (vitals == null) return 0;
            int count = 0;
            if (vitals.Head.CurrentIntegrity < threshold) count++;
            if (vitals.TorsoCore.CurrentIntegrity < threshold) count++;
            if (vitals.LeftArm.CurrentIntegrity < threshold) count++;
            if (vitals.RightArm.CurrentIntegrity < threshold) count++;
            if (vitals.Legs.CurrentIntegrity < threshold) count++;
            return count;
        }

        public void ForceInstantFlashKO(BodyPartId causePart = BodyPartId.Head)
        {
            if (vitals == null) return;
            vitals.Head.CurrentIntegrity = 0f;
            headOverload = 100f;
            vitals.Head.Heat = 100f;
            vitals.SetPart(vitals.Head);
            SyncCockpitCrackLevel();
            CombatEvents.RaiseLimbDamageUpdated(FighterIndex, vitals.Head);
            CombatEvents.RaiseVitalsUpdated(vitals.Clone());

            if (!_stoppageSignaled)
            {
                _stoppageSignaled = true;
                OnStoppageConditionMet?.Invoke(FighterIndex, FightStoppageReason.HeadOverloadKO);
            }
        }

        public void ApplyHeadOverloadBonus(float extraOverload)
        {
            if (vitals == null || extraOverload <= 0f) return;
            headOverload = Mathf.Clamp(headOverload + extraOverload, 0f, 100f);
            vitals.Head.Heat = Mathf.Max(vitals.Head.Heat, headOverload);
            vitals.SetPart(vitals.Head);
        }

        public FightStoppageReason EvaluateStoppage(bool failedTenCount = false, bool lethalTorsoHit = false)
        {
            if (vitals == null) return FightStoppageReason.None;

            // 1. CoreOverheatKO
            if (vitals.TorsoCore.CurrentIntegrity <= 0.01f ||
                coreOverheatTimer >= CoreOverheatSustainedSeconds ||
                (lethalTorsoHit && vitals.CoreHeat >= 95f && vitals.TorsoCore.CurrentIntegrity <= 12f))
            {
                return FightStoppageReason.CoreOverheatKO;
            }

            // 2. HeadOverloadKO
            if (vitals.Head.CurrentIntegrity <= 0.01f || headOverload >= 100f)
            {
                return FightStoppageReason.HeadOverloadKO;
            }

            // 3. LegFailureTenCount
            if (failedTenCount)
            {
                return FightStoppageReason.LegFailureTenCount;
            }

            // 4. TechnicalInspectionTKO (3+ limbs critically disabled <15% OR knockdowns > 3)
            if (GetCriticallyDisabledLimbCount(CriticalLimbThreshold) >= 3 || vitals.KnockdownCount > MaxAllowedKnockdowns)
            {
                return FightStoppageReason.TechnicalInspectionTKO;
            }

            return FightStoppageReason.None;
        }

        /// <summary>
        /// 5th Stoppage Rule: DecisionPoints scoring when final round clock expires.
        /// Weights remaining integrity + damage dealt + armor plates broken + knockdowns.
        /// </summary>
        public static FightStoppageReason EvaluateDecisionPoints(
            LimbDamageController player,
            LimbDamageController opponent,
            out int winnerIndex,
            out int playerScore,
            out int opponentScore,
            out string summary)
        {
            float pIntegrity = player != null ? player.Vitals.GetAverageIntegrity01() * 100f : 0f;
            float oIntegrity = opponent != null ? opponent.Vitals.GetAverageIntegrity01() * 100f : 0f;

            float pDmg = player != null ? player.TotalDamageDealt : 0f;
            float oDmg = opponent != null ? opponent.TotalDamageDealt : 0f;

            int pPlates = player != null ? player.ArmorPlatesBrokenCount : 0;
            int oPlates = opponent != null ? opponent.ArmorPlatesBrokenCount : 0;

            int pKdsScored = opponent != null ? opponent.Vitals.KnockdownCount : 0;
            int oKdsScored = player != null ? player.Vitals.KnockdownCount : 0;

            float pPoints = (pIntegrity * 0.45f) + (pDmg * 0.35f) + (pPlates * 8f) + (pKdsScored * 14f);
            float oPoints = (oIntegrity * 0.45f) + (oDmg * 0.35f) + (oPlates * 8f) + (oKdsScored * 14f);

            playerScore = Mathf.RoundToInt(pPoints);
            opponentScore = Mathf.RoundToInt(oPoints);
            winnerIndex = pPoints >= oPoints ? 0 : 1;

            string winnerName = winnerIndex == 0
                ? (player != null ? player.Vitals.FighterName : "PLAYER")
                : (opponent != null ? opponent.Vitals.FighterName : "OPPONENT");

            summary = $"DECISION POINTS — {winnerName} wins ({playerScore} vs {opponentScore}) | Integrity {pIntegrity:0}% vs {oIntegrity:0}%";
            return FightStoppageReason.DecisionPoints;
        }

        // ------------------------------------------------------------------
        // Pit-Stop Repair & Round Reset Operations
        // ------------------------------------------------------------------

        /// <summary>
        /// Restores limb durability strictly capped by EA UFC 5 degraded MaxHealCap.
        /// Re-attaches detached armor plates visually when repaired above 65%.
        /// </summary>
        public float RestorePartIntegrity(BodyPartId part, float amount, bool reattachArmorAbove65 = true)
        {
            if (vitals == null || amount <= 0f) return 0f;

            PartDurabilityState state = vitals.GetPart(part);
            float previous = state.CurrentIntegrity;
            state.CurrentIntegrity = Mathf.Clamp(state.CurrentIntegrity + amount, 0f, state.MaxHealCap);

            if (part == BodyPartId.TorsoCore)
            {
                vitals.CoreHeat = Mathf.Clamp(vitals.CoreHeat - amount * 0.65f, 0f, 100f);
                state.Heat = vitals.CoreHeat;
                coreOverheatTimer = 0f;
            }
            else if (part == BodyPartId.Head)
            {
                headOverload = Mathf.Clamp(headOverload - amount * 0.9f, 0f, 100f);
                state.Heat = headOverload;
            }
            else
            {
                state.Heat = Mathf.Max(0f, state.Heat - amount * 0.6f);
            }

            if (reattachArmorAbove65 && state.CurrentIntegrity >= 65f)
            {
                ReattachArmorPlatesForPart(part);
                state.ArmorTier1Detached = false;
                state.ArmorTier2Detached = false;
            }

            state.ActiveFault = DetermineActiveFault(state, vitals.CoreHeat, headOverload);
            vitals.SetPart(state);

            if (rigRefs != null)
            {
                float visualHeat01 = part == BodyPartId.TorsoCore ? CoreHeat01 : state.Heat01;
                rigRefs.ApplyPartVisualDamage(part, state.Damage01, visualHeat01, false, Vector3.zero);
            }

            if (part == BodyPartId.Head) SyncCockpitCrackLevel();
            SyncPartBattleWearMpb(part, ComputeThermalGlow01(part));

            CombatEvents.RaiseLimbDamageUpdated(FighterIndex, state);
            CombatEvents.RaiseVitalsUpdated(vitals.Clone());

            return state.CurrentIntegrity - previous;
        }

        /// <summary>
        /// Joint Hot-Swap repair: replaces a critically ruined limb assembly,
        /// lifting its UFC-5 MaxHealCap back to 85% and re-attaching armor plating.
        /// </summary>
        public void PerformJointHotSwap(BodyPartId part, float targetCapAndIntegrity = 85f)
        {
            if (vitals == null) return;

            PartDurabilityState state = vitals.GetPart(part);
            float restoredTarget = Mathf.Clamp(targetCapAndIntegrity, MaxHealCapFloor, 100f);
            state.MaxHealCap = Mathf.Max(state.MaxHealCap, restoredTarget);
            state.CurrentIntegrity = Mathf.Min(state.MaxHealCap, restoredTarget);
            state.Heat = 0f;
            state.ArmorTier1Detached = false;
            state.ArmorTier2Detached = false;
            state.ActiveFault = RepairErrorType.None;

            if (part == BodyPartId.TorsoCore)
            {
                vitals.CoreHeat = 0f;
                coreOverheatTimer = 0f;
            }
            else if (part == BodyPartId.Head)
            {
                headOverload = 0f;
            }

            vitals.SetPart(state);
            ReattachArmorPlatesForPart(part);

            if (rigRefs != null)
            {
                rigRefs.ApplyPartVisualDamage(part, state.Damage01, 0f, false, Vector3.zero);
            }

            if (part == BodyPartId.Head) SyncCockpitCrackLevel();
            SyncPartBattleWearMpb(part, ComputeThermalGlow01(part));

            CombatEvents.RaiseLimbDamageUpdated(FighterIndex, state);
            CombatEvents.RaiseVitalsUpdated(vitals.Clone());
        }

        public void ApplyCalibrationOutcome(bool perfectCalibration, bool failedCalibration)
        {
            if (perfectCalibration)
            {
                heatReductionBuffTimer = 20f;
                calibrationJitterTimer = 0f;
                AwardBondXp(25);
            }
            else if (failedCalibration)
            {
                calibrationJitterTimer = 8f;
            }
        }

        public void AwardBondXp(int xpAmount)
        {
            if (vitals == null || xpAmount <= 0) return;

            bondXp += xpAmount;
            while (vitals.BondLevel < 50 && bondXp >= ComputeXpForLevel(vitals.BondLevel))
            {
                bondXp -= ComputeXpForLevel(vitals.BondLevel);
                vitals.BondLevel++;
            }
            CombatEvents.RaiseVitalsUpdated(vitals.Clone());
        }

        public static int ComputeXpForLevel(int level)
        {
            int clamped = Mathf.Clamp(level, 1, 50);
            return Mathf.FloorToInt(120f * Mathf.Pow(clamped, 1.45f));
        }

        public void ResetForNewRound(bool fullReset)
        {
            if (vitals == null) return;

            _stoppageSignaled = false;
            coreOverheatTimer = 0f;
            vitals.IsKnockedDown = false;
            vitals.CurrentGuard = GuardState.None;
            vitals.Stamina = vitals.MaxStamina;
            vitals.BalanceStability = 100f;
            vitals.GuardStability = 100f;
            vitals.IsGuardCrushed = false;

            if (fullReset)
            {
                bool wasSurge = vitals.IsUnderdogSurgeActive;
                _survivedKnockdownThisMatch = false;
                vitals.IsUnderdogSurgeActive = false;
                if (wasSurge) CombatEvents.RaiseUnderdogSurgeChanged(FighterIndex, false);

                vitals.Head = PartDurabilityState.CreateHealthy(BodyPartId.Head);
                vitals.TorsoCore = PartDurabilityState.CreateHealthy(BodyPartId.TorsoCore);
                vitals.LeftArm = PartDurabilityState.CreateHealthy(BodyPartId.LeftArm);
                vitals.RightArm = PartDurabilityState.CreateHealthy(BodyPartId.RightArm);
                vitals.Legs = PartDurabilityState.CreateHealthy(BodyPartId.Legs);
                vitals.CoreHeat = 0f;
                vitals.OverdriveCharge = 0f;
                vitals.KnockdownCount = 0;
                headOverload = 0f;
                totalDamageDealt = 0f;
                armorPlatesBrokenCount = 0;
                cleanHitsLanded = 0;
                heatReductionBuffTimer = 0f;
                calibrationJitterTimer = 0f;

                if (rigRefs != null)
                {
                    rigRefs.ResetAllArmorAndVisuals();
                }
            }
            else
            {
                // Between rounds: preserve UFC-5 damaged integrity & degraded MaxHealCap,
                // apply natural corner cooldown for heat & neural shock.
                vitals.CoreHeat = Mathf.Max(0f, vitals.CoreHeat - 28f);
                headOverload = Mathf.Max(0f, headOverload - 40f);
                PartDurabilityState torso = vitals.TorsoCore;
                torso.Heat = vitals.CoreHeat;
                vitals.SetPart(torso);
            }

            ResetBattleWearFlashAndSyncAll();
            SyncCockpitCrackLevel();
            BroadcastAllLimbsAndVitals();
        }

        public void BroadcastAllLimbsAndVitals()
        {
            if (vitals == null) return;
            CombatEvents.RaiseLimbDamageUpdated(FighterIndex, vitals.Head);
            CombatEvents.RaiseLimbDamageUpdated(FighterIndex, vitals.TorsoCore);
            CombatEvents.RaiseLimbDamageUpdated(FighterIndex, vitals.LeftArm);
            CombatEvents.RaiseLimbDamageUpdated(FighterIndex, vitals.RightArm);
            CombatEvents.RaiseLimbDamageUpdated(FighterIndex, vitals.Legs);
            CombatEvents.RaiseVitalsUpdated(vitals.Clone());
        }

        // ------------------------------------------------------------------
        // Internal Simulation Helpers
        // ------------------------------------------------------------------

        private void UpdatePassiveCoolingAndDecay(float dt)
        {
            if (_overheatAlarmCooldown > 0f) _overheatAlarmCooldown -= dt;

            // TorsoCore passive cooling rate from Master Plan (8.0/s base, slowed by Torso damage, +35% in Rain!)
            float baseCoolRate = 8.0f;
            float torsoIntegrity = vitals.TorsoCore.CurrentIntegrity;
            if (torsoIntegrity < 35f) baseCoolRate *= 0.45f;
            else if (torsoIntegrity < 70f) baseCoolRate *= 0.75f;

            if (currentHazardMode == ArenaHazardMode.Rain)
            {
                baseCoolRate *= 1.35f;
            }

            // Sustained overheat evaluation BEFORE passive cooling clears the peak
            if (vitals.CoreHeat >= 99.5f)
            {
                coreOverheatTimer += dt;
                if (coreOverheatTimer >= CoreOverheatSustainedSeconds && !_stoppageSignaled)
                {
                    _stoppageSignaled = true;
                    OnStoppageConditionMet?.Invoke(FighterIndex, FightStoppageReason.CoreOverheatKO);
                }
            }
            else
            {
                coreOverheatTimer = Mathf.Max(0f, coreOverheatTimer - dt * 1.4f);
            }

            bool heatChanged = false;
            if (vitals.CoreHeat > 0.01f)
            {
                vitals.CoreHeat = Mathf.Max(0f, vitals.CoreHeat - baseCoolRate * dt);
                PartDurabilityState torso = vitals.TorsoCore;
                torso.Heat = vitals.CoreHeat;
                vitals.SetPart(torso);
                heatChanged = true;
            }

            // Slow decay on HeadOverload
            if (headOverload > 0.01f)
            {
                float headDecay = vitals.Head.CurrentIntegrity < 35f ? 4.5f : 8.0f;
                headOverload = Mathf.Max(0f, headOverload - headDecay * dt);
                PartDurabilityState head = vitals.Head;
                head.Heat = headOverload;
                vitals.SetPart(head);
            }

            // Passive stamina, balance & GuardStability recovery when standing
            if (!vitals.IsKnockedDown)
            {
                float staminaRegen = vitals.CoreHeat > 75f ? 8f : 15f;
                if (vitals.CurrentGuard != GuardState.None) staminaRegen *= 0.45f;
                if (vitals.IsUnderdogSurgeActive) staminaRegen *= 1.30f; // Atom Underdog Surge +30% stamina regen!
                vitals.Stamina = Mathf.Clamp(vitals.Stamina + staminaRegen * dt, 0f, vitals.MaxStamina);

                float balanceRegen = 10f * GetLegMobilityMultiplier();
                vitals.BalanceStability = Mathf.Clamp(vitals.BalanceStability + balanceRegen * dt, 0f, 100f);

                // Regenerate GuardStability cleanly when NOT actively holding guard and not guard-crushed
                bool activelyBlocking = vitals.CurrentGuard == GuardState.HighGuard || vitals.CurrentGuard == GuardState.LowGuard;
                if (!activelyBlocking && !vitals.IsGuardCrushed && vitals.GuardStability < 100f)
                {
                    vitals.GuardStability = Mathf.Clamp(vitals.GuardStability + 16f * dt, 0f, 100f);
                }
            }

            EvaluateUnderdogSurgeState();

            // Periodically sync shader heat glow & HUD vitals (every 0.15s)
            _visualHeatSyncTimer += dt;
            if (_visualHeatSyncTimer >= 0.15f)
            {
                _visualHeatSyncTimer = 0f;
                if (heatChanged && rigRefs != null)
                {
                    rigRefs.ApplyPartVisualDamage(BodyPartId.TorsoCore, vitals.TorsoCore.Damage01, CoreHeat01, false, Vector3.zero);
                }
                CombatEvents.RaiseVitalsUpdated(vitals.Clone());
            }
        }

        private void UpdateBuffTimers(float dt)
        {
            if (heatReductionBuffTimer > 0f) heatReductionBuffTimer = Mathf.Max(0f, heatReductionBuffTimer - dt);
            if (calibrationJitterTimer > 0f) calibrationJitterTimer = Mathf.Max(0f, calibrationJitterTimer - dt);
        }

        /// <summary>
        /// Wave 18 Zero-GC Live Progressive Battle-Wear & Thermal Overheat Driver:
        /// Continuously pushes _Damage, _DamageLevel, _Heat, _HeatLevel, and _ImpactFlash
        /// onto every Steelbond/MechaArmor renderer per BodyPartId using one pre-allocated MaterialPropertyBlock.
        /// </summary>
        private void UpdateLiveBattleWearAndThermalMpb(float dt)
        {
            if (rigRefs == null || vitals == null) return;

            bool anyFlashActive = false;
            for (int i = 0; i < 5; i++)
            {
                if (_partImpactFlash[i] > 0.001f)
                {
                    _partImpactFlash[i] = Mathf.Max(0f, _partImpactFlash[i] - dt * 4.5f);
                    anyFlashActive = true;
                }
            }

            _wearSyncTimer += dt;
            if (!anyFlashActive && _wearSyncTimer < 0.06f) return;
            _wearSyncTimer = 0f;

            for (int i = 0; i < 5; i++)
            {
                BodyPartId part = (BodyPartId)i;
                SyncPartBattleWearMpb(part, ComputeThermalGlow01(part));
            }
        }

        private float ComputeThermalGlow01(BodyPartId part)
        {
            if (vitals == null) return 0f;

            PartDurabilityState state = vitals.GetPart(part);
            float heat01 = part == BodyPartId.TorsoCore ? CoreHeat01 : state.Heat01;
            float thermal = heat01 * 0.72f;

            // CoreHeat > 55% triggers pulsing cherry-orange thermal radiance across core & chassis
            if (vitals.CoreHeat > 55f)
            {
                float over01 = Mathf.Clamp01((vitals.CoreHeat - 55f) / 45f);
                float pulse = 0.65f + 0.35f * Mathf.Sin(Time.time * (5.5f + over01 * 5.0f));
                float partShare = part == BodyPartId.TorsoCore ? 1.0f : 0.58f;
                thermal = Mathf.Max(thermal, over01 * pulse * partShare);
            }

            // Overdrive >= 85% triggers high-energy pulsing radiance across fists & reactor core
            if (vitals.OverdriveCharge >= 85f)
            {
                float od01 = Mathf.Clamp01((vitals.OverdriveCharge - 85f) / 15f);
                float odPulse = 0.55f + 0.45f * Mathf.Sin(Time.time * 9.0f);
                float partShare = (part == BodyPartId.TorsoCore || part == BodyPartId.LeftArm || part == BodyPartId.RightArm) ? 0.85f : 0.45f;
                thermal = Mathf.Max(thermal, (0.45f + 0.55f * od01) * odPulse * partShare);
            }

            return Mathf.Clamp01(thermal);
        }

        private void SyncPartBattleWearMpb(BodyPartId part, float thermalGlow01)
        {
            if (rigRefs == null || vitals == null) return;
            if (_wearMpb == null) _wearMpb = new MaterialPropertyBlock();

            PartVisualGroup group = rigRefs.GetPartGroup(part);
            if (group == null) return;

            PartDurabilityState state = vitals.GetPart(part);
            float dmg01 = state.Damage01;
            int idx = (int)part;
            float flash01 = (idx >= 0 && idx < _partImpactFlash.Length) ? _partImpactFlash[idx] : 0f;

            ApplyWearMpbToRendererList(group.ArmorRenderers, dmg01, thermalGlow01, flash01);
            ApplyWearMpbToRendererList(group.FunctionalRenderers, dmg01, thermalGlow01, flash01);
            ApplyWearMpbToRendererList(group.EndoskeletonRenderers, dmg01, thermalGlow01 * 1.15f, flash01 * 0.75f);
        }

        private void ApplyWearMpbToRendererList(System.Collections.Generic.List<Renderer> renderers, float dmg01, float heat01, float flash01)
        {
            if (renderers == null) return;
            float clampedHeat = Mathf.Clamp01(heat01);
            for (int i = 0; i < renderers.Count; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                r.GetPropertyBlock(_wearMpb);
                _wearMpb.SetFloat(PropDamageId, dmg01);
                _wearMpb.SetFloat(PropDamageLevelId, dmg01);
                _wearMpb.SetFloat(PropHeatId, clampedHeat);
                _wearMpb.SetFloat(PropHeatLevelId, clampedHeat);
                _wearMpb.SetFloat(PropImpactFlashId, flash01);
                r.SetPropertyBlock(_wearMpb);
            }
        }

        private void ResetBattleWearFlashAndSyncAll()
        {
            for (int i = 0; i < _partImpactFlash.Length; i++)
            {
                _partImpactFlash[i] = 0f;
            }
            _wearSyncTimer = 0f;
            if (rigRefs == null || vitals == null) return;
            for (int i = 0; i < 5; i++)
            {
                BodyPartId part = (BodyPartId)i;
                SyncPartBattleWearMpb(part, ComputeThermalGlow01(part));
            }
        }

        private void ReattachArmorPlatesForPart(BodyPartId part)
        {
            if (rigRefs == null || rigRefs.ArmorPlates == null) return;
            for (int i = 0; i < rigRefs.ArmorPlates.Count; i++)
            {
                var entry = rigRefs.ArmorPlates[i];
                if (entry != null && entry.Part == part && entry.IsDetached)
                {
                    entry.RestoreToInitialPose();
                }
            }
        }

        private void SyncCockpitCrackLevel()
        {
            if (FighterIndex == 0 && vitals != null)
            {
                ServiceHub.CameraDirector?.SetCockpitCrackLevel(vitals.Head.Damage01);
            }
        }

        private static RepairErrorType DetermineActiveFault(PartDurabilityState state, float coreHeat, float headShock)
        {
            if (state.MaxHealCap < 50f)
            {
                return RepairErrorType.JointHotSwap;
            }

            switch (state.Part)
            {
                case BodyPartId.TorsoCore:
                    if (coreHeat >= 45f || state.CurrentIntegrity < 65f)
                        return RepairErrorType.CoreCoolantPurge;
                    if (state.CurrentIntegrity < 90f)
                        return RepairErrorType.ArmorCrackWeld;
                    return RepairErrorType.None;

                case BodyPartId.Head:
                    if (headShock >= 45f)
                        return RepairErrorType.CoreCoolantPurge;
                    if (state.CurrentIntegrity < 90f)
                        return RepairErrorType.ArmorCrackWeld;
                    return RepairErrorType.None;

                case BodyPartId.LeftArm:
                case BodyPartId.RightArm:
                case BodyPartId.Legs:
                    if (state.CurrentIntegrity < 62f)
                        return RepairErrorType.HydraulicLeakBalance;
                    if (state.CurrentIntegrity < 90f)
                        return RepairErrorType.ArmorCrackWeld;
                    return RepairErrorType.None;

                default:
                    return RepairErrorType.None;
            }
        }
    }
}

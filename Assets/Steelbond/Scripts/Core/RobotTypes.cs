using System;
using UnityEngine;

namespace Steelbond.Core
{
    public enum BodyPartId
    {
        Head = 0,
        TorsoCore = 1,
        LeftArm = 2,
        RightArm = 3,
        Legs = 4
    }

    public enum RobotModelId
    {
        IroncladMkIV = 0,
        ObsidianRex = 1
    }

    public enum ArenaHazardMode
    {
        Dry = 0,
        OilSlick = 1,
        Rain = 2
    }

    public enum CameraMode
    {
        CockpitFirstPerson = 0,
        ThirdPersonFighter = 1,
        OverheadTactical = 2,
        BroadcastTV = 3,
        GarageInspect = 4
    }

    public enum FightStoppageReason
    {
        None = 0,
        CoreOverheatKO = 1,
        HeadOverloadKO = 2,
        LegFailureTenCount = 3,
        TechnicalInspectionTKO = 4,
        DecisionPoints = 5
    }

    public enum AttackType
    {
        LeftJab = 0,
        RightCross = 1,
        LeftHook = 2,
        RightHook = 3,
        Uppercut = 4,
        BodyRip = 5,
        OverdriveHaymaker = 6
    }

    public enum GuardState
    {
        None = 0,
        HighGuard = 1,
        LowGuard = 2,
        SlipLeft = 3,
        SlipRight = 4
    }

    public enum KnockdownRecoveryStyle
    {
        HandPushUp = 0,
        RollAndStand = 1,
        LegThrust = 2
    }

    public enum RepairErrorType
    {
        None = 0,
        ArmorCrackWeld = 1,
        HydraulicLeakBalance = 2,
        CoreCoolantPurge = 3,
        JointHotSwap = 4
    }

    public enum ArmorInspectMode
    {
        FullArmor = 0,
        DamagedExposed = 1,
        EndoskeletonOnly = 2
    }

    public enum GameMatchPhase
    {
        HangarInspect = 0,
        RoundIntro = 1,
        Fighting = 2,
        KnockdownCount = 3,
        SlowMoReplay = 4,
        PitStopRepair = 5,
        MatchResult = 6
    }

    [Serializable]
    public struct PartDurabilityState
    {
        public BodyPartId Part;
        [Range(0f, 100f)] public float CurrentIntegrity;
        [Range(25f, 100f)] public float MaxHealCap;
        [Range(0f, 100f)] public float Heat;
        public bool ArmorTier1Detached;
        public bool ArmorTier2Detached;
        public RepairErrorType ActiveFault;

        public float Damage01 => Mathf.Clamp01(1f - (CurrentIntegrity / 100f));
        public float Heat01 => Mathf.Clamp01(Heat / 100f);
        public bool IsArmorExposed => ArmorTier1Detached || ArmorTier2Detached;
        public bool IsCritical => CurrentIntegrity <= 25f;
        public bool IsDisabled => CurrentIntegrity <= 0.01f;

        public static PartDurabilityState CreateHealthy(BodyPartId part)
        {
            return new PartDurabilityState
            {
                Part = part,
                CurrentIntegrity = 100f,
                MaxHealCap = 100f,
                Heat = 0f,
                ArmorTier1Detached = false,
                ArmorTier2Detached = false,
                ActiveFault = RepairErrorType.None
            };
        }
    }

    [Serializable]
    public class RobotVitalsSnapshot
    {
        public int FighterIndex;
        public string FighterName;
        public RobotModelId ModelId;

        public PartDurabilityState Head;
        public PartDurabilityState TorsoCore;
        public PartDurabilityState LeftArm;
        public PartDurabilityState RightArm;
        public PartDurabilityState Legs;

        [Range(0f, 100f)] public float Stamina = 100f;
        public float MaxStamina = 100f;
        [Range(0f, 100f)] public float CoreHeat;
        [Range(0f, 100f)] public float OverdriveCharge;
        [Range(0f, 100f)] public float BalanceStability = 100f;

        public GuardState CurrentGuard = GuardState.None;
        public bool IsKnockedDown;
        public int KnockdownCount;
        [Range(1, 50)] public int BondLevel = 1;

        public static RobotVitalsSnapshot CreateDefault(int fighterIndex, string fighterName, RobotModelId modelId)
        {
            return new RobotVitalsSnapshot
            {
                FighterIndex = fighterIndex,
                FighterName = fighterName,
                ModelId = modelId,
                Head = PartDurabilityState.CreateHealthy(BodyPartId.Head),
                TorsoCore = PartDurabilityState.CreateHealthy(BodyPartId.TorsoCore),
                LeftArm = PartDurabilityState.CreateHealthy(BodyPartId.LeftArm),
                RightArm = PartDurabilityState.CreateHealthy(BodyPartId.RightArm),
                Legs = PartDurabilityState.CreateHealthy(BodyPartId.Legs),
                Stamina = 100f,
                MaxStamina = 100f,
                CoreHeat = 0f,
                OverdriveCharge = 0f,
                BalanceStability = 100f,
                CurrentGuard = GuardState.None,
                IsKnockedDown = false,
                KnockdownCount = 0,
                BondLevel = 1
            };
        }

        public PartDurabilityState GetPart(BodyPartId part)
        {
            switch (part)
            {
                case BodyPartId.Head: return Head;
                case BodyPartId.TorsoCore: return TorsoCore;
                case BodyPartId.LeftArm: return LeftArm;
                case BodyPartId.RightArm: return RightArm;
                case BodyPartId.Legs: return Legs;
                default: return TorsoCore;
            }
        }

        public void SetPart(PartDurabilityState state)
        {
            switch (state.Part)
            {
                case BodyPartId.Head:
                    Head = state;
                    break;
                case BodyPartId.TorsoCore:
                    TorsoCore = state;
                    CoreHeat = state.Heat;
                    break;
                case BodyPartId.LeftArm:
                    LeftArm = state;
                    break;
                case BodyPartId.RightArm:
                    RightArm = state;
                    break;
                case BodyPartId.Legs:
                    Legs = state;
                    break;
            }
        }

        public float GetAverageIntegrity01()
        {
            float sum = Head.CurrentIntegrity + TorsoCore.CurrentIntegrity + LeftArm.CurrentIntegrity
                      + RightArm.CurrentIntegrity + Legs.CurrentIntegrity;
            return Mathf.Clamp01(sum / 500f);
        }

        public RobotVitalsSnapshot Clone()
        {
            return (RobotVitalsSnapshot)MemberwiseClone();
        }
    }

    [Serializable]
    public struct AttackHitInfo
    {
        public int AttackerIndex;
        public int DefenderIndex;
        public AttackType Attack;
        public BodyPartId TargetPart;
        public float RawDamage;
        public float FinalDamage;
        public float HeatAdded;
        public float BalanceDamage;
        public bool WasBlocked;
        public bool WasCounterHit;
        public bool WasCritical;
        public bool CausedArmorDetach;
        public bool CausedKnockdown;
        public Vector3 HitPoint;
        public Vector3 HitNormal;
        public Vector3 ImpactImpulse;
        public float Timestamp;
    }

    [Serializable]
    public class VoiceCommandSlot
    {
        public string CommandId;
        public string DisplayLabel;
        public string[] TriggerPhrases = Array.Empty<string>();
        public AttackType MappedAttack = AttackType.LeftJab;
        public GuardState MappedGuard = GuardState.None;
        public bool IsDefensive;
        public bool IsOverdrive;
        [Range(0f, 1f)] public float Confidence = 1f;
        public float CooldownSeconds = 1.5f;
    }

    [Serializable]
    public class RepairSessionState
    {
        public int FighterIndex;
        public int RoundNumber = 1;
        public float TotalDurationSeconds = 60f;
        public float RemainingSeconds = 60f;
        public BodyPartId SelectedPart = BodyPartId.TorsoCore;
        public RepairErrorType ActiveError = RepairErrorType.None;
        public int CurrentStepIndex;
        [Range(0f, 1f)] public float CurrentMinigameProgress01;
        public int PartsRepairedCount;
        public bool IsActive;
        public bool IsCompleted;

        public RepairSessionState Clone()
        {
            return (RepairSessionState)MemberwiseClone();
        }
    }

    [Serializable]
    public class MatchScoreboardState
    {
        public int CurrentRound = 1;
        public int MaxRounds = 3;
        public float RoundDurationSeconds = 180f;
        public float RoundTimeRemaining = 180f;
        public int PlayerScore;
        public int OpponentScore;
        public int PlayerKnockdowns;
        public int OpponentKnockdowns;
        public int PlayerCleanHits;
        public int OpponentCleanHits;
        public GameMatchPhase Phase = GameMatchPhase.HangarInspect;
        public ArenaHazardMode HazardMode = ArenaHazardMode.Dry;
        public FightStoppageReason StoppageReason = FightStoppageReason.None;
        public int WinnerIndex = -1;
        public string StoppageSummary = string.Empty;

        public MatchScoreboardState Clone()
        {
            return (MatchScoreboardState)MemberwiseClone();
        }
    }
}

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
        ObsidianRex = 1,
        ShogunPulse = 2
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
        OverdriveHaymaker = 6,
        LowLegKick = 7,
        FrontPushKick = 8,
        RoundhouseKick = 9,
        KneeStrike = 10
    }

    public enum VoiceCommandCategory
    {
        Punch = 0,
        Kick = 1,
        MovementDefense = 2,
        Combo = 3
    }

    public enum VoiceActionKind
    {
        None = 0,
        LeftJab = 1,
        RightCross = 2,
        LeftHook = 3,
        RightHook = 4,
        Uppercut = 5,
        BodyRip = 6,
        OverdriveHaymaker = 7,
        LowLegKick = 8,
        FrontPushKick = 9,
        RoundhouseKick = 10,
        KneeStrike = 11,
        StepForward = 12,
        StepBack = 13,
        CircleLeft = 14,
        CircleRight = 15,
        SlipLeft = 16,
        SlipRight = 17,
        HighGuard = 18,
        LowGuard = 19,
        CustomCombo = 20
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
        [Range(0f, 100f)] public float GuardStability = 100f;

        public GuardState CurrentGuard = GuardState.None;
        public bool IsGuardCrushed;
        public bool IsUnderdogSurgeActive;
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
                GuardStability = 100f,
                CurrentGuard = GuardState.None,
                IsGuardCrushed = false,
                IsUnderdogSurgeActive = false,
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
        public bool WasCounterBreaker;
        public bool WasCritical;
        public bool CausedGuardCrush;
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
    public class VoiceActionBinding
    {
        public string ActionId = string.Empty;
        public VoiceCommandCategory Category = VoiceCommandCategory.Punch;
        public VoiceActionKind ActionKind = VoiceActionKind.None;
        public string DisplayNameVn = string.Empty;
        public string DisplayNameEn = string.Empty;
        public string TargetHint = string.Empty;
        public string SpokenPhrase = string.Empty;
        public string[] Aliases = Array.Empty<string>();
        public VoiceActionKind[] ComboSteps = Array.Empty<VoiceActionKind>();
        [Range(0f, 100f)] public float Proficiency = 100f;
        public float CooldownSeconds = 1.2f;
        public int RecordedSampleCount;
        public bool Enabled = true;

        public VoiceActionBinding Clone()
        {
            var copy = (VoiceActionBinding)MemberwiseClone();
            copy.Aliases = Aliases != null ? (string[])Aliases.Clone() : Array.Empty<string>();
            copy.ComboSteps = ComboSteps != null ? (VoiceActionKind[])ComboSteps.Clone() : Array.Empty<VoiceActionKind>();
            return copy;
        }

        public static bool TryGetAttackType(VoiceActionKind kind, out AttackType attack)
        {
            switch (kind)
            {
                case VoiceActionKind.LeftJab: attack = AttackType.LeftJab; return true;
                case VoiceActionKind.RightCross: attack = AttackType.RightCross; return true;
                case VoiceActionKind.LeftHook: attack = AttackType.LeftHook; return true;
                case VoiceActionKind.RightHook: attack = AttackType.RightHook; return true;
                case VoiceActionKind.Uppercut: attack = AttackType.Uppercut; return true;
                case VoiceActionKind.BodyRip: attack = AttackType.BodyRip; return true;
                case VoiceActionKind.OverdriveHaymaker: attack = AttackType.OverdriveHaymaker; return true;
                case VoiceActionKind.LowLegKick: attack = AttackType.LowLegKick; return true;
                case VoiceActionKind.FrontPushKick: attack = AttackType.FrontPushKick; return true;
                case VoiceActionKind.RoundhouseKick: attack = AttackType.RoundhouseKick; return true;
                case VoiceActionKind.KneeStrike: attack = AttackType.KneeStrike; return true;
                default: attack = AttackType.LeftJab; return false;
            }
        }

        public static bool TryGetGuardState(VoiceActionKind kind, out GuardState guard)
        {
            switch (kind)
            {
                case VoiceActionKind.HighGuard: guard = GuardState.HighGuard; return true;
                case VoiceActionKind.LowGuard: guard = GuardState.LowGuard; return true;
                case VoiceActionKind.SlipLeft: guard = GuardState.SlipLeft; return true;
                case VoiceActionKind.SlipRight: guard = GuardState.SlipRight; return true;
                default: guard = GuardState.None; return false;
            }
        }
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

    [Serializable]
    public struct ShadowPoseFrame
    {
        public bool IsActive;
        public float LeanX;
        public float Crouch01;
        public bool HighGuard;
        public bool HasContinuousHands;
        public Vector2 LeftHandNorm;
        public Vector2 RightHandNorm;
        public float LeftHandExtension01;
        public float RightHandExtension01;
        public bool HasStrikeTrigger;
        public AttackType TriggeredStrike;
        public bool HasGuardTrigger;
        public GuardState TriggeredGuard;
        public float Confidence01;
    }

    [Serializable]
    public struct VoiceQueueStepSnapshot
    {
        public string LabelVn;
        public VoiceActionKind Kind;
        public int Status; // 0 = Queued, 1 = Executing, 2 = Completed
    }

    [Serializable]
    public struct VoiceQueueTickerSnapshot
    {
        public VoiceQueueStepSnapshot[] Steps;
        public int CompletedCount;
        public int TotalCount;
        public string EngineSummary;
    }
}

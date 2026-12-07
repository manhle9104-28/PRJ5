using System;
using UnityEngine;

namespace Steelbond.Core
{
    public static class CombatEvents
    {
        public static event Action<AttackHitInfo> OnHitLanded;
        public static event Action<int, PartDurabilityState> OnLimbDamageUpdated;
        public static event Action<RobotVitalsSnapshot> OnVitalsUpdated;
        public static event Action<int, BodyPartId, Transform, Vector3> OnArmorDetached;

        public static event Action<int, BodyPartId, KnockdownRecoveryStyle> OnKnockdownStarted;
        public static event Action<int, int> OnKnockdownCountTicked;
        public static event Action<int, KnockdownRecoveryStyle> OnKnockdownRecovered;

        public static event Action<int, FightStoppageReason, MatchScoreboardState> OnMatchEnded;
        public static event Action<int, int> OnRoundChanged;

        public static event Action<RepairSessionState> OnPitStopStarted;
        public static event Action<RepairSessionState> OnPitStopStepUpdated;
        public static event Action<RepairSessionState> OnPitStopCompleted;

        public static event Action<VoiceCommandSlot, string> OnVoiceCommandRecognized;
        public static event Action<int, VoiceCommandSlot> OnVoiceCommandExecuted;
        public static event Action<VoiceActionBinding, float, string> OnVoiceActionRecognized;
        public static event Action<VoiceActionBinding> OnShowcaseActionRequested;

        public static event Action<CameraMode> OnCameraModeChanged;
        public static event Action<ArenaHazardMode> OnArenaHazardChanged;
        public static event Action<int, RobotModelId> OnRobotModelChanged;

        public static event Action<AttackHitInfo, float> OnSlowMoReplayStarted;
        public static event Action OnSlowMoReplayEnded;

        public static event Action<GameMatchPhase, GameMatchPhase> OnGamePhaseChanged;

        public static event Action<int, AttackType, BodyPartId, float> OnHeavyWindupStarted;
        public static event Action<int, int, Vector3> OnCounterBreakerLanded;
        public static event Action<int, Vector3> OnGuardCrushed;
        public static event Action<int, bool> OnUnderdogSurgeChanged;
        public static event Action<int, Vector3, float> OnFootstepPlanted;
        public static event Action<string[], float> OnRapidVoiceChainQueued;
        public static event Action<bool, string> OnShadowModeStateChanged;
        public static event Action<VoiceQueueTickerSnapshot> OnVoiceQueueTickerUpdated;
        public static event Action<ShadowPoseFrame> OnShadowPoseFrameUpdated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ClearAllListeners()
        {
            OnHitLanded = null;
            OnLimbDamageUpdated = null;
            OnVitalsUpdated = null;
            OnArmorDetached = null;

            OnKnockdownStarted = null;
            OnKnockdownCountTicked = null;
            OnKnockdownRecovered = null;

            OnMatchEnded = null;
            OnRoundChanged = null;

            OnPitStopStarted = null;
            OnPitStopStepUpdated = null;
            OnPitStopCompleted = null;

            OnVoiceCommandRecognized = null;
            OnVoiceCommandExecuted = null;
            OnVoiceActionRecognized = null;
            OnShowcaseActionRequested = null;

            OnCameraModeChanged = null;
            OnArenaHazardChanged = null;
            OnRobotModelChanged = null;

            OnSlowMoReplayStarted = null;
            OnSlowMoReplayEnded = null;

            OnGamePhaseChanged = null;

            OnHeavyWindupStarted = null;
            OnCounterBreakerLanded = null;
            OnGuardCrushed = null;
            OnUnderdogSurgeChanged = null;
            OnFootstepPlanted = null;
            OnRapidVoiceChainQueued = null;
            OnShadowModeStateChanged = null;
            OnVoiceQueueTickerUpdated = null;
            OnShadowPoseFrameUpdated = null;
        }

        public static void RaiseHitLanded(AttackHitInfo hitInfo) => OnHitLanded?.Invoke(hitInfo);
        public static void RaiseLimbDamageUpdated(int fighterIndex, PartDurabilityState partState) => OnLimbDamageUpdated?.Invoke(fighterIndex, partState);
        public static void RaiseVitalsUpdated(RobotVitalsSnapshot snapshot) => OnVitalsUpdated?.Invoke(snapshot);
        public static void RaiseArmorDetached(int fighterIndex, BodyPartId part, Transform plateTransform, Vector3 impulse) => OnArmorDetached?.Invoke(fighterIndex, part, plateTransform, impulse);

        public static void RaiseKnockdownStarted(int fighterIndex, BodyPartId causePart, KnockdownRecoveryStyle recoveryStyle) => OnKnockdownStarted?.Invoke(fighterIndex, causePart, recoveryStyle);
        public static void RaiseKnockdownCountTicked(int fighterIndex, int count) => OnKnockdownCountTicked?.Invoke(fighterIndex, count);
        public static void RaiseKnockdownRecovered(int fighterIndex, KnockdownRecoveryStyle recoveryStyle) => OnKnockdownRecovered?.Invoke(fighterIndex, recoveryStyle);

        public static void RaiseMatchEnded(int winnerIndex, FightStoppageReason reason, MatchScoreboardState scoreboard) => OnMatchEnded?.Invoke(winnerIndex, reason, scoreboard);
        public static void RaiseRoundChanged(int currentRound, int maxRounds) => OnRoundChanged?.Invoke(currentRound, maxRounds);

        public static void RaisePitStopStarted(RepairSessionState state) => OnPitStopStarted?.Invoke(state);
        public static void RaisePitStopStepUpdated(RepairSessionState state) => OnPitStopStepUpdated?.Invoke(state);
        public static void RaisePitStopCompleted(RepairSessionState state) => OnPitStopCompleted?.Invoke(state);

        public static void RaiseVoiceCommandRecognized(VoiceCommandSlot slot, string rawTranscript) => OnVoiceCommandRecognized?.Invoke(slot, rawTranscript);
        public static void RaiseVoiceCommandExecuted(int fighterIndex, VoiceCommandSlot slot) => OnVoiceCommandExecuted?.Invoke(fighterIndex, slot);
        public static void RaiseVoiceActionRecognized(VoiceActionBinding binding, float confidence01, string engineSource) => OnVoiceActionRecognized?.Invoke(binding, confidence01, engineSource);
        public static void RaiseShowcaseActionRequested(VoiceActionBinding binding) => OnShowcaseActionRequested?.Invoke(binding);

        public static void RaiseCameraModeChanged(CameraMode mode) => OnCameraModeChanged?.Invoke(mode);
        public static void RaiseArenaHazardChanged(ArenaHazardMode hazardMode) => OnArenaHazardChanged?.Invoke(hazardMode);
        public static void RaiseRobotModelChanged(int fighterIndex, RobotModelId modelId) => OnRobotModelChanged?.Invoke(fighterIndex, modelId);

        public static void RaiseSlowMoReplayStarted(AttackHitInfo triggerHit, float slowMoScale) => OnSlowMoReplayStarted?.Invoke(triggerHit, slowMoScale);
        public static void RaiseSlowMoReplayEnded() => OnSlowMoReplayEnded?.Invoke();

        public static void RaiseGamePhaseChanged(GameMatchPhase previousPhase, GameMatchPhase newPhase) => OnGamePhaseChanged?.Invoke(previousPhase, newPhase);

        public static void RaiseHeavyWindupStarted(int fighterIndex, AttackType attack, BodyPartId windupLimb, float windupDuration) => OnHeavyWindupStarted?.Invoke(fighterIndex, attack, windupLimb, windupDuration);
        public static void RaiseCounterBreakerLanded(int attackerIndex, int defenderIndex, Vector3 hitPoint) => OnCounterBreakerLanded?.Invoke(attackerIndex, defenderIndex, hitPoint);
        public static void RaiseGuardCrushed(int brokenFighterIndex, Vector3 hitPoint) => OnGuardCrushed?.Invoke(brokenFighterIndex, hitPoint);
        public static void RaiseUnderdogSurgeChanged(int fighterIndex, bool active) => OnUnderdogSurgeChanged?.Invoke(fighterIndex, active);
        public static void RaiseFootstepPlanted(int fighterIndex, Vector3 footWorldPos, float heaviness01) => OnFootstepPlanted?.Invoke(fighterIndex, footWorldPos, heaviness01);
        public static void RaiseRapidVoiceChainQueued(string[] moveNamesVn, float confidence01) => OnRapidVoiceChainQueued?.Invoke(moveNamesVn, confidence01);
        public static void RaiseShadowModeStateChanged(bool active, string statusText) => OnShadowModeStateChanged?.Invoke(active, statusText);
        public static void RaiseVoiceQueueTickerUpdated(VoiceQueueTickerSnapshot snapshot) => OnVoiceQueueTickerUpdated?.Invoke(snapshot);
        public static void RaiseShadowPoseFrameUpdated(ShadowPoseFrame frame) => OnShadowPoseFrameUpdated?.Invoke(frame);
    }
}

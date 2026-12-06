using System;
using System.Collections.Generic;
using UnityEngine;

namespace Steelbond.Core
{
    public interface IRobotFactory
    {
        RobotRigRefs BuildRobot(RobotModelId modelId, int fighterIndex, Vector3 position, Quaternion rotation, Transform parent = null);
        void RebuildRobotModel(RobotRigRefs existingRig, RobotModelId newModelId);
        void ApplyInspectMode(RobotRigRefs rig, ArmorInspectMode mode);
    }

    public interface IFighterBrain
    {
        int FighterIndex { get; }
        bool IsPlayerControlled { get; set; }
        bool IsEnabled { get; set; }
        RobotVitalsSnapshot CurrentVitals { get; }

        void Initialize(int fighterIndex, RobotRigRefs rig, Transform opponentTransform, bool isPlayerControlled);
        void QueueAttack(AttackType attack, BodyPartId preferredTarget = BodyPartId.Head);
        void SetGuard(GuardState guard);
        void TriggerVoiceTacticalCommand(VoiceCommandSlot command);
        void ResetForNewRound(bool fullReset);
    }

    public interface ICombatAudio
    {
        void PlayImpact(AttackHitInfo hitInfo);
        void PlayArmorDetach(Vector3 position, BodyPartId part);
        void PlayServoWhir(Vector3 position, float intensity01);
        void PlayOverheatAlarm(Vector3 position, float heat01);
        void PlayRefereeCount(int count);
        void PlayBell(bool isMatchEnd);
        void PlayRepairCue(RepairErrorType errorType, bool success);
        void PlayVoiceAck(string commandId);
        void SetArenaAmbience(ArenaHazardMode hazardMode);
    }

    public interface ICombatVfx
    {
        void SpawnHitSparks(AttackHitInfo hitInfo);
        void SpawnHydraulicLeak(Transform anchor, BodyPartId part, float severity01);
        void SpawnOverheatSteam(Transform anchor, float heat01);
        void SpawnArmorDebrisBurst(Vector3 position, Vector3 impulse, BodyPartId part);
        void TriggerImpactScreenFeedback(float intensity01, bool isPlayerHit);
        void SetArenaHazardVfx(ArenaHazardMode hazardMode);
    }

    public interface IVoiceCommandSystem
    {
        bool IsListening { get; }
        bool IsMicrophoneAvailable { get; }
        IReadOnlyList<VoiceCommandSlot> RegisteredCommands { get; }

        void StartListening();
        void StopListening();
        void SimulateCommandById(string commandId);
        void SimulateCommandByPhrase(string phrase);
    }

    public interface IVoiceStudioService
    {
        IReadOnlyList<VoiceActionBinding> AllBindings { get; }
        string[] AvailableMicrophones { get; }
        int SelectedMicIndex { get; }
        float VoiceThreshold01 { get; }
        float CurrentMicLevel01 { get; }
        bool IsCalibratingNoise { get; }
        bool IsRecordingSample { get; }
        string RecordingActionId { get; }
        string LastDiagnosticMessage { get; }
        string LastHeardSummary { get; }

        void SelectMicrophone(int index);
        void SetVoiceThreshold(float threshold01);
        void CalibrateNoiseFloor();
        void StartRecordVoicePrint(string actionId);
        void ClearVoicePrints(string actionId);
        void UpdateBindingPhrase(string actionId, string phrase);
        void UpdateComboSteps(string actionId, VoiceActionKind[] steps);
        void TriggerActionById(string actionId, bool isShowcase = false);
    }

    public interface ICameraDirector
    {
        CameraMode CurrentMode { get; }

        void SetCameraMode(CameraMode mode, bool instant = false);
        void CycleCameraMode();
        void BindFighters(RobotRigRefs playerRig, RobotRigRefs opponentRig);
        void TriggerCameraShake(float amplitude, float duration);
        void SetCockpitCrackLevel(float damage01);
        void FocusOnGarageInspect(RobotRigRefs targetRig, bool active);
    }

    public interface IReplaySystem
    {
        bool IsRecording { get; }
        bool IsPlayingReplay { get; }

        void BeginRecording(RobotRigRefs playerRig, RobotRigRefs opponentRig);
        void StopRecording();
        void PlayKnockdownReplay(AttackHitInfo triggerHit, float durationSeconds = 3.5f, float slowMoScale = 0.25f, Action onComplete = null);
        void CancelReplay();
    }

    public static class ServiceHub
    {
        private static readonly Dictionary<Type, object> Services = new Dictionary<Type, object>();

        public static IRobotFactory RobotFactory => Get<IRobotFactory>();
        public static ICombatAudio CombatAudio => Get<ICombatAudio>();
        public static ICombatVfx CombatVfx => Get<ICombatVfx>();
        public static IVoiceCommandSystem VoiceCommands => Get<IVoiceCommandSystem>();
        public static IVoiceStudioService VoiceStudio => Get<IVoiceStudioService>();
        public static ICameraDirector CameraDirector => Get<ICameraDirector>();
        public static IReplaySystem ReplaySystem => Get<IReplaySystem>();

        public static void Register<T>(T service) where T : class
        {
            if (service == null)
            {
                Services.Remove(typeof(T));
                return;
            }
            Services[typeof(T)] = service;
        }

        public static void Unregister<T>(T service = null) where T : class
        {
            if (service == null)
            {
                Services.Remove(typeof(T));
                return;
            }

            if (Services.TryGetValue(typeof(T), out var existing) && ReferenceEquals(existing, service))
            {
                Services.Remove(typeof(T));
            }
        }

        public static T Get<T>() where T : class
        {
            return Services.TryGetValue(typeof(T), out var service) ? service as T : null;
        }

        public static bool TryGet<T>(out T service) where T : class
        {
            if (Services.TryGetValue(typeof(T), out var obj) && obj is T typed)
            {
                service = typed;
                return true;
            }
            service = null;
            return false;
        }

        public static bool Has<T>() where T : class
        {
            return Services.ContainsKey(typeof(T));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ClearAll()
        {
            Services.Clear();
        }
    }
}

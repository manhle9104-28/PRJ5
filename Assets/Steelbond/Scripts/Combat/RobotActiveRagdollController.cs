using System;
using System.Collections.Generic;
using UnityEngine;
using Steelbond.Core;
using Steelbond.Arena;

namespace Steelbond.Combat
{
    public enum HydraulicCollapseMode
    {
        LimpPowerCut = 0,
        HydraulicLockStiff = 1,
        PressureLeakStumble = 2
    }

    /// <summary>
    /// Wave 20 EA UFC Hybrid 12-Bone Active Ragdoll for 1.5-Ton Robots (1,450 kg total mass).
    /// - Standing combat: ALL 12 Rigidbodies stay isKinematic=true &amp; colliders disabled -&gt; ZERO PhysX cost,
    ///   strictly preserving 0.00 mm 18-OBB solid physics, 1.50 mm flush hitboxes, and MinStandingFootBoundsY &gt;= +0.005m.
    /// - Knockdown / KO: Transfers live kinematic velocities -&gt; activates 12-bone PhysX articulated ragdoll -&gt;
    ///   applies real AddForceAtPosition impulse directly to the struck bone -&gt; simulates 3 hydraulic pressure collapse modes,
    ///   steel floor impacts (Y &gt;= 0.045m) + ring-cable rebounds -&gt; seamlessly snapshots settled poses into 4-phase tripod get-up!
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RobotActiveRagdollController : MonoBehaviour
    {
        public const int BoneCount = 12;
        public const float TotalRobotMassKg = 1450f;
        public const float FloorClearanceY = 0.045f;

        private enum RagBoneId
        {
            Pelvis = 0,
            Spine = 1,
            ChestCore = 2,
            Head = 3,
            LeftUpperArm = 4,
            LeftForearm = 5,
            RightUpperArm = 6,
            RightForearm = 7,
            LeftThigh = 8,
            LeftShin = 9,
            RightThigh = 10,
            RightShin = 11
        }

        private struct RagdollBoneSlot
        {
            public RagBoneId Id;
            public BodyPartId Part;
            public Transform Bone;
            public Rigidbody Rb;
            public ConfigurableJoint Joint;
            public CapsuleCollider Collider;
            public GameObject ColliderGo;
            public float MassKg;
            public float FloorRadius;
            public float BaseSpringDrive;
            public float BaseDamperDrive;
            public Vector3 PrevWorldPos;
            public Quaternion PrevWorldRot;
            public Vector3 TrackedLinearVel;
            public Vector3 TrackedAngularVel;
            public bool Valid;
        }

        private readonly RagdollBoneSlot[] _bones = new RagdollBoneSlot[BoneCount];
        private RobotRigRefs _rig;
        private FighterController _fighter;
        private ProceduralBoxingAnimator _animator;
        private bool _isBuilt;
        private bool _isActive;
        private bool _isReplayPaused;
        private HydraulicCollapseMode _activeMode = HydraulicCollapseMode.LimpPowerCut;
        private BodyPartId _struckPart = BodyPartId.Head;
        private bool _struckLeftSide;
        private float _elapsedSeconds;
        private float _floorImpactFxCooldown;
        private int _validBoneCount;

        public bool IsActiveRagdollRunning => _isActive;
        public HydraulicCollapseMode ActiveCollapseMode => _activeMode;
        public string LastRagdollCollapseMode => _activeMode.ToString();
        public int ActiveRagdollBoneCount => _validBoneCount;
        public float ElapsedRagdollSeconds => _elapsedSeconds;

        public void Initialize(RobotRigRefs rig, FighterController fighter, ProceduralBoxingAnimator animator)
        {
            _rig = rig != null ? rig : GetComponent<RobotRigRefs>();
            _fighter = fighter != null ? fighter : GetComponent<FighterController>();
            _animator = animator != null ? animator : GetComponent<ProceduralBoxingAnimator>();

            if (!_isBuilt && _rig != null)
            {
                BuildArticulated12BoneRagdoll();
            }
            DeactivateAndReset();
        }

        private void LateUpdate()
        {
            if (!_isBuilt || _isActive || _isReplayPaused) return;
            float dt = Time.deltaTime;
            if (dt <= 1e-5f) return;

            // Zero-GC kinematic bone velocity sampling so knockdowns inherit authentic live momentum!
            float invDt = 1f / dt;
            for (int i = 0; i < BoneCount; i++)
            {
                if (!_bones[i].Valid) continue;
                Transform t = _bones[i].Bone;
                Vector3 pos = t.position;
                Quaternion rot = t.rotation;

                _bones[i].TrackedLinearVel = Vector3.ClampMagnitude((pos - _bones[i].PrevWorldPos) * invDt, 6.0f);
                Quaternion dq = rot * Quaternion.Inverse(_bones[i].PrevWorldRot);
                dq.ToAngleAxis(out float angleDeg, out Vector3 axis);
                if (angleDeg > 180f) angleDeg -= 360f;
                if (Mathf.Abs(angleDeg) > 0.01f && axis.sqrMagnitude > 1e-5f && !float.IsNaN(axis.x))
                {
                    _bones[i].TrackedAngularVel = Vector3.ClampMagnitude(axis.normalized * (angleDeg * Mathf.Deg2Rad * invDt), 8.0f);
                }
                else
                {
                    _bones[i].TrackedAngularVel = Vector3.zero;
                }

                _bones[i].PrevWorldPos = pos;
                _bones[i].PrevWorldRot = rot;
            }
        }

        private void FixedUpdate()
        {
            if (!_isBuilt || !_isActive || _isReplayPaused) return;

            float fdt = Time.fixedDeltaTime;
            _elapsedSeconds += fdt;
            if (_floorImpactFxCooldown > 0f) _floorImpactFxCooldown -= fdt;

            UpdateHydraulicCollapseDrives();
            EnforceFloorAndRingCableConstraints(fdt);
        }

        /// <summary>
        /// Activates the 12-bone 1,450kg PhysX Active Ragdoll directly from the live kinematic pose,
        /// transfers frame velocities, applies AddForceAtPosition on the exact struck bone, and runs
        /// the chosen EA UFC hydraulic collapse pressure profile.
        /// </summary>
        public void ActivateUfcRagdoll(
            BodyPartId hitPart,
            Vector3 exactHitWorldPos,
            Vector3 punchDirWorld,
            float impulseMagnitude,
            HydraulicCollapseMode mode)
        {
            if (!_isBuilt)
            {
                if (_rig == null) _rig = GetComponent<RobotRigRefs>();
                if (_rig != null) BuildArticulated12BoneRagdoll();
            }
            if (!_isBuilt || _validBoneCount == 0) return;

            _activeMode = mode;
            _struckPart = hitPart;
            _elapsedSeconds = 0f;
            _floorImpactFxCooldown = 0.05f;
            _isReplayPaused = false;

            Vector3 flatDir = punchDirWorld.sqrMagnitude > 1e-4f ? punchDirWorld.normalized : -transform.forward;
            _struckLeftSide = Vector3.Dot(transform.right, exactHitWorldPos - transform.position) < 0f;

            // Enable dynamic 12-bone PhysX simulation and inherit live kinematic velocities
            for (int i = 0; i < BoneCount; i++)
            {
                if (!_bones[i].Valid) continue;
                Rigidbody rb = _bones[i].Rb;
                if (_bones[i].Collider != null) _bones[i].Collider.enabled = true;
                rb.detectCollisions = true;
                rb.isKinematic = false;
                rb.WakeUp();
                rb.linearVelocity = _bones[i].TrackedLinearVel * 0.55f;
                rb.angularVelocity = _bones[i].TrackedAngularVel * 0.45f;
            }

            _isActive = true;
            UpdateHydraulicCollapseDrives();

            // Select exact struck bone Rigidbody and apply real ForceMode.Impulse at exact contact point!
            RagBoneId struckBone = ResolveStruckBone(hitPart, _struckLeftSide);
            Rigidbody targetRb = _bones[(int)struckBone].Valid ? _bones[(int)struckBone].Rb : _bones[(int)RagBoneId.ChestCore].Rb;
            if (targetRb != null)
            {
                float clampedImpulse = Mathf.Clamp(impulseMagnitude, 320f, 2400f);
                Vector3 hitPos = exactHitWorldPos.sqrMagnitude > 1e-4f ? exactHitWorldPos : targetRb.worldCenterOfMass;
                Vector3 directedImpulse = (flatDir + Vector3.up * (mode == HydraulicCollapseMode.HydraulicLockStiff ? 0.24f : 0.06f)).normalized;

                // Direct localized hit torque on exact struck limb/head
                targetRb.AddForceAtPosition(directedImpulse * (clampedImpulse * 0.65f), hitPos, ForceMode.Impulse);

                // Heavy momentum transfer into 1.5-ton chassis core so CoM realistically topples along punch vector
                Rigidbody chestRb = _bones[(int)RagBoneId.ChestCore].Rb;
                Rigidbody pelvisRb = _bones[(int)RagBoneId.Pelvis].Rb;
                if (chestRb != null && chestRb != targetRb)
                {
                    chestRb.AddForceAtPosition(directedImpulse * (clampedImpulse * 0.45f), hitPos, ForceMode.Impulse);
                }
                if (pelvisRb != null)
                {
                    float pelvisShare = hitPart == BodyPartId.Legs ? 0.55f : 0.30f;
                    pelvisRb.AddForce(flatDir * (clampedImpulse * pelvisShare), ForceMode.Impulse);
                }
            }
        }

        /// <summary>
        /// Seamlessly transitions from settled PhysX Active Ragdoll back to kinematic 4-phase tripod get-up:
        /// detects actual lying orientation (supine vs prone vs side), snapshots all 29 rig joint poses,
        /// aligns root XZ cleanly to settled Pelvis (ZERO snap/teleport!), and hands control to ProceduralBoxingAnimator.
        /// </summary>
        public void BeginGetUpFromRagdoll()
        {
            if (!_isActive || !_isBuilt) return;

            Transform pelvis = _bones[(int)RagBoneId.Pelvis].Bone;
            Transform chest = _bones[(int)RagBoneId.ChestCore].Bone;

            // Detect real settled lying orientation from ChestCore world axes
            bool isProneOrSide = false;
            float rollSideSign = 1f;
            if (chest != null)
            {
                float fwdUpDot = Vector3.Dot(chest.forward, Vector3.up);
                float rightUpDot = Vector3.Dot(chest.right, Vector3.up);
                isProneOrSide = fwdUpDot < 0.25f;
                rollSideSign = rightUpDot >= 0f ? -1f : 1f;
            }

            // Preserve settled world pelvis pose while shifting fighter root cleanly onto settled Pelvis XZ
            Vector3 pelvisWorldPos = pelvis != null ? pelvis.position : transform.position;
            Quaternion pelvisWorldRot = pelvis != null ? pelvis.rotation : transform.rotation;

            // Freeze ragdoll cleanly first
            for (int i = 0; i < BoneCount; i++)
            {
                if (!_bones[i].Valid) continue;
                _bones[i].Rb.linearVelocity = Vector3.zero;
                _bones[i].Rb.angularVelocity = Vector3.zero;
                _bones[i].Rb.isKinematic = true;
                _bones[i].Rb.detectCollisions = false;
                if (_bones[i].Collider != null) _bones[i].Collider.enabled = false;
            }
            _isActive = false;

            // Move fighter root smoothly to settled Pelvis XZ (clamped inside ring bounds, Y = 0)
            // while holding Pelvis at exact world position so ZERO visual jump occurs!
            float maxExt = _fighter != null ? _fighter.RingOuterExtent - 0.35f : 3.55f;
            Vector3 newRootPos = new Vector3(
                Mathf.Clamp(pelvisWorldPos.x, -maxExt, maxExt),
                0f,
                Mathf.Clamp(pelvisWorldPos.z, -maxExt, maxExt));
            transform.position = newRootPos;

            if (pelvis != null)
            {
                pelvis.position = new Vector3(
                    Mathf.Clamp(pelvisWorldPos.x, -maxExt, maxExt),
                    Mathf.Max(0.22f, pelvisWorldPos.y),
                    Mathf.Clamp(pelvisWorldPos.z, -maxExt, maxExt));
                pelvis.rotation = pelvisWorldRot;
            }

            // Snapshot exact live 29-joint local transforms into ProceduralBoxingAnimator for zero-pop Phase-1 blend!
            _animator?.CaptureLiveRagdollStartPose(isProneOrSide, rollSideSign);
        }

        public void SetReplayPaused(bool paused)
        {
            if (!_isBuilt) return;
            _isReplayPaused = paused;
            if (!_isActive) return;

            for (int i = 0; i < BoneCount; i++)
            {
                if (!_bones[i].Valid) continue;
                _bones[i].Rb.isKinematic = paused;
                _bones[i].Rb.detectCollisions = !paused;
                if (_bones[i].Collider != null) _bones[i].Collider.enabled = !paused;
            }
        }

        public void DeactivateAndReset()
        {
            _isActive = false;
            _isReplayPaused = false;
            _elapsedSeconds = 0f;
            if (!_isBuilt) return;

            for (int i = 0; i < BoneCount; i++)
            {
                if (!_bones[i].Valid) continue;
                Rigidbody rb = _bones[i].Rb;
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.isKinematic = true;
                rb.detectCollisions = false;
                if (_bones[i].Collider != null) _bones[i].Collider.enabled = false;
                if (_bones[i].Joint != null)
                {
                    SetJointSpringDrive(_bones[i].Joint, 0f, 0f);
                }
                _bones[i].PrevWorldPos = _bones[i].Bone.position;
                _bones[i].PrevWorldRot = _bones[i].Bone.rotation;
                _bones[i].TrackedLinearVel = Vector3.zero;
                _bones[i].TrackedAngularVel = Vector3.zero;
            }
        }

        // ------------------------------------------------------------------
        // Hydraulic Collapse Drives & Live Steel Floor / Ring Cable Physics
        // ------------------------------------------------------------------

        private void UpdateHydraulicCollapseDrives()
        {
            float t = _elapsedSeconds;

            for (int i = 1; i < BoneCount; i++)
            {
                if (!_bones[i].Valid || _bones[i].Joint == null) continue;

                float driveScale = 0f;
                RagBoneId id = _bones[i].Id;

                switch (_activeMode)
                {
                    case HydraulicCollapseMode.LimpPowerCut:
                        // Fast 0.08s hydraulic pressure cut -> immediate limp mechanical collapse!
                        driveScale = t < 0.08f ? Mathf.Lerp(0.18f, 0f, t / 0.08f) : 0f;
                        break;

                    case HydraulicCollapseMode.HydraulicLockStiff:
                        // Uppercut / Overdrive Haymaker KO: arms/shoulders hold 24% fencing-pose spring drive while torso & legs collapse!
                        bool isArm = id == RagBoneId.LeftUpperArm || id == RagBoneId.LeftForearm ||
                                     id == RagBoneId.RightUpperArm || id == RagBoneId.RightForearm;
                        if (isArm)
                        {
                            driveScale = t < 0.65f ? 0.24f : Mathf.Lerp(0.24f, 0.04f, Mathf.Clamp01((t - 0.65f) / 0.45f));
                        }
                        else
                        {
                            driveScale = t < 0.10f ? Mathf.Lerp(0.15f, 0f, t / 0.10f) : 0f;
                        }
                        break;

                    case HydraulicCollapseMode.PressureLeakStumble:
                        // Leg / Body / Guard-Crush KO: struck limb drops to 5% drive while opposite leg holds 35% drive for 0.28s stumbling before buckling!
                        bool isLeftLeg = id == RagBoneId.LeftThigh || id == RagBoneId.LeftShin;
                        bool isRightLeg = id == RagBoneId.RightThigh || id == RagBoneId.RightShin;
                        bool isStruckLimb = (_struckPart == BodyPartId.Legs && (_struckLeftSide ? isLeftLeg : isRightLeg)) ||
                                            (_struckPart == BodyPartId.LeftArm && (id == RagBoneId.LeftUpperArm || id == RagBoneId.LeftForearm)) ||
                                            (_struckPart == BodyPartId.RightArm && (id == RagBoneId.RightUpperArm || id == RagBoneId.RightForearm));
                        bool isSupportLeg = _struckLeftSide ? isRightLeg : isLeftLeg;

                        if (isStruckLimb)
                        {
                            driveScale = t < 0.28f ? 0.05f : 0f;
                        }
                        else if (isSupportLeg)
                        {
                            driveScale = t < 0.28f ? 0.35f : Mathf.Lerp(0.35f, 0f, Mathf.Clamp01((t - 0.28f) / 0.18f));
                        }
                        else
                        {
                            driveScale = t < 0.24f ? 0.14f : 0f;
                        }
                        break;
                }

                SetJointSpringDrive(
                    _bones[i].Joint,
                    _bones[i].BaseSpringDrive * driveScale,
                    Mathf.Max(35f, _bones[i].BaseDamperDrive * Mathf.Max(0.12f, driveScale)));
            }
        }

        private void EnforceFloorAndRingCableConstraints(float fdt)
        {
            float ringLimit = _fighter != null ? _fighter.RingOuterExtent : 4.05f;
            float baseFloorY = transform.position.y + FloorClearanceY;

            // 1. Live Braided Steel Ring-Cable Rebound on Pelvis & ChestCore!
            ApplyCableReboundToBone((int)RagBoneId.Pelvis, ringLimit, fdt);
            ApplyCableReboundToBone((int)RagBoneId.ChestCore, ringLimit, fdt);

            // 2. Enforce Y >= 0.045m steel deck floor plane + emit metallic slam audio/sparks/marks!
            for (int i = 0; i < BoneCount; i++)
            {
                if (!_bones[i].Valid) continue;
                Rigidbody rb = _bones[i].Rb;
                Vector3 pos = rb.position;
                Vector3 vel = rb.linearVelocity;
                bool touchedFloor = false;
                float minBoneY = baseFloorY + _bones[i].FloorRadius;

                if (pos.y < minBoneY)
                {
                    float downSpeed = -vel.y;
                    pos.y = minBoneY;
                    if (vel.y < 0f) vel.y = -vel.y * 0.20f;
                    vel.x *= 0.80f;
                    vel.z *= 0.80f;
                    rb.angularVelocity *= 0.84f;
                    touchedFloor = true;

                    if (downSpeed > 1.75f && _floorImpactFxCooldown <= 0f)
                    {
                        EmitRagdollFloorSlam(pos, _bones[i].Part, Mathf.Clamp01(downSpeed / 4.5f));
                    }
                }

                // Keep all bones inside outer ring steel boundary
                bool clampedRing = false;
                if (Mathf.Abs(pos.x) > ringLimit)
                {
                    pos.x = Mathf.Clamp(pos.x, -ringLimit, ringLimit);
                    vel.x = -vel.x * 0.35f;
                    clampedRing = true;
                }
                if (Mathf.Abs(pos.z) > ringLimit)
                {
                    pos.z = Mathf.Clamp(pos.z, -ringLimit, ringLimit);
                    vel.z = -vel.z * 0.35f;
                    clampedRing = true;
                }

                if (touchedFloor || clampedRing)
                {
                    rb.position = pos;
                    rb.linearVelocity = vel;
                }
            }
        }

        private void ApplyCableReboundToBone(int boneIndex, float ringLimit, float fdt)
        {
            if (!_bones[boneIndex].Valid) return;
            Rigidbody rb = _bones[boneIndex].Rb;
            Vector3 pos = rb.position;
            if (Mathf.Abs(pos.x) <= ringLimit - 0.52f && Mathf.Abs(pos.z) <= ringLimit - 0.52f) return;

            Vector3 cableImpulse = SteelRingCablePhysics.ResolveFighterRingCableCollision(
                pos, rb.linearVelocity, 0.52f, Mathf.Max(0.85f, pos.y + 0.35f), out _, out _);
            if (cableImpulse.sqrMagnitude > 1e-4f)
            {
                rb.AddForce(new Vector3(cableImpulse.x, 0f, cableImpulse.z) * (rb.mass * 0.55f), ForceMode.Force);
            }
            _ = fdt;
        }

        private void EmitRagdollFloorSlam(Vector3 pos, BodyPartId part, float intensity01)
        {
            _floorImpactFxCooldown = 0.22f;
            Vector3 floorPos = new Vector3(pos.x, 0.005f, pos.z);
            int fIdx = _rig != null ? _rig.FighterIndex : 0;

            FighterController.RequestFloorBattleMark(floorPos, -transform.forward, isOilLeak: part == BodyPartId.TorsoCore, Mathf.Lerp(0.80f, 1.30f, intensity01));
            CombatEvents.RaiseFootstepPlanted(fIdx, floorPos, Mathf.Lerp(0.90f, 1.40f, intensity01));
            ServiceHub.CombatVfx?.SpawnHitSparks(new AttackHitInfo
            {
                DefenderIndex = fIdx,
                TargetPart = part,
                HitPoint = floorPos + Vector3.up * 0.04f,
                HitNormal = Vector3.up,
                FinalDamage = Mathf.Lerp(8f, 22f, intensity01),
                WasCritical = intensity01 > 0.65f,
                Timestamp = Time.time
            });
            ServiceHub.CameraDirector?.TriggerCameraShake(Mathf.Lerp(0.10f, 0.28f, intensity01), 0.16f);
        }

        // ------------------------------------------------------------------
        // 12-Bone Articulated Ragdoll Construction (Zero-Overlap, 1,450 kg)
        // ------------------------------------------------------------------

        private void BuildArticulated12BoneRagdoll()
        {
            _validBoneCount = 0;

            ConfigureBone(RagBoneId.Pelvis, BodyPartId.TorsoCore, _rig.Pelvis, null, 260f, 0.16f, 0.14f, 0.24f, 0f, 0f, 0f, 0f, 0f, 0f);
            ConfigureBone(RagBoneId.Spine, BodyPartId.TorsoCore, _rig.Spine, _rig.Pelvis, 120f, 0.15f, 0.14f, 0.22f, -24f, 34f, 24f, 18f, 18000f, 950f);
            ConfigureBone(RagBoneId.ChestCore, BodyPartId.TorsoCore, _rig.ChestCore, _rig.Spine ?? _rig.Pelvis, 280f, 0.18f, 0.18f, 0.34f, -26f, 38f, 28f, 20f, 24000f, 1200f);
            ConfigureBone(RagBoneId.Head, BodyPartId.Head, _rig.Head, _rig.ChestCore, 90f, 0.13f, 0.11f, 0.22f, -48f, 48f, 55f, 32f, 9000f, 480f);

            ConfigureBone(RagBoneId.LeftUpperArm, BodyPartId.LeftArm, _rig.LeftUpperArm, _rig.ChestCore, 75f, 0.10f, 0.09f, 0.34f, -85f, 110f, 65f, 48f, 9500f, 460f);
            ConfigureBone(RagBoneId.LeftForearm, BodyPartId.LeftArm, _rig.LeftForearm ?? _rig.LeftElbow, _rig.LeftUpperArm, 55f, 0.09f, 0.08f, 0.36f, 0f, 128f, 10f, 10f, 7500f, 360f);
            ConfigureBone(RagBoneId.RightUpperArm, BodyPartId.RightArm, _rig.RightUpperArm, _rig.ChestCore, 75f, 0.10f, 0.09f, 0.34f, -85f, 110f, 65f, 48f, 9500f, 460f);
            ConfigureBone(RagBoneId.RightForearm, BodyPartId.RightArm, _rig.RightForearm ?? _rig.RightElbow, _rig.RightUpperArm, 55f, 0.09f, 0.08f, 0.36f, 0f, 128f, 10f, 10f, 7500f, 360f);

            ConfigureBone(RagBoneId.LeftThigh, BodyPartId.Legs, _rig.LeftThigh ?? _rig.LeftHip, _rig.Pelvis, 135f, 0.12f, 0.11f, 0.44f, -95f, 35f, 38f, 28f, 22000f, 1050f);
            ConfigureBone(RagBoneId.LeftShin, BodyPartId.Legs, _rig.LeftShin ?? _rig.LeftKnee, _rig.LeftThigh ?? _rig.LeftHip, 85f, 0.11f, 0.09f, 0.46f, 0f, 128f, 8f, 8f, 18000f, 850f);
            ConfigureBone(RagBoneId.RightThigh, BodyPartId.Legs, _rig.RightThigh ?? _rig.RightHip, _rig.Pelvis, 135f, 0.12f, 0.11f, 0.44f, -95f, 35f, 38f, 28f, 22000f, 1050f);
            ConfigureBone(RagBoneId.RightShin, BodyPartId.Legs, _rig.RightShin ?? _rig.RightKnee, _rig.RightThigh ?? _rig.RightHip, 85f, 0.11f, 0.09f, 0.46f, 0f, 128f, 8f, 8f, 18000f, 850f);

            // Prevent ALL own ragdoll bone colliders from colliding with each other OR own RobotHitbox / StrikeVolume colliders!
            Collider[] ownAllColliders = (_rig != null ? _rig.transform : transform).GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < BoneCount; i++)
            {
                if (!_bones[i].Valid || _bones[i].Collider == null) continue;
                Collider ragCol = _bones[i].Collider;
                for (int k = 0; k < ownAllColliders.Length; k++)
                {
                    Collider other = ownAllColliders[k];
                    if (other != null && other != ragCol)
                    {
                        Physics.IgnoreCollision(ragCol, other, true);
                    }
                }
            }

            _isBuilt = true;
        }

        private void ConfigureBone(
            RagBoneId id,
            BodyPartId part,
            Transform bone,
            Transform parentBone,
            float massKg,
            float floorRadius,
            float colRadius,
            float colHeight,
            float lowXDeg,
            float highXDeg,
            float limitYDeg,
            float limitZDeg,
            float baseSpring,
            float baseDamper)
        {
            int idx = (int)id;
            if (bone == null)
            {
                _bones[idx].Valid = false;
                return;
            }

            Rigidbody rb = bone.GetComponent<Rigidbody>();
            if (rb == null) rb = bone.gameObject.AddComponent<Rigidbody>();
            rb.mass = massKg;
            rb.linearDamping = 0.45f;
            rb.angularDamping = 3.2f;
            rb.maxAngularVelocity = 16f;
            rb.maxDepenetrationVelocity = 4.5f;
            rb.interpolation = RigidbodyInterpolation.None;
            rb.collisionDetectionMode = (id == RagBoneId.Pelvis || id == RagBoneId.ChestCore || id == RagBoneId.Head)
                ? CollisionDetectionMode.ContinuousSpeculative
                : CollisionDetectionMode.Discrete;
            rb.isKinematic = true;
            rb.detectCollisions = false;

            // Dedicated child collider GO (Default layer 0, disabled while standing -> zero hitbox/SphereCast interference!)
            string colName = "RagdollHull_" + id.ToString();
            Transform existingColT = bone.Find(colName);
            GameObject colGo = existingColT != null ? existingColT.gameObject : new GameObject(colName);
            if (existingColT == null)
            {
                colGo.transform.SetParent(bone, false);
                colGo.transform.localPosition = Vector3.zero;
                colGo.transform.localRotation = Quaternion.identity;
                colGo.layer = 0;
            }
            CapsuleCollider cap = colGo.GetComponent<CapsuleCollider>();
            if (cap == null) cap = colGo.AddComponent<CapsuleCollider>();
            cap.radius = colRadius;
            cap.height = Mathf.Max(colRadius * 2f, colHeight);
            cap.direction = 1;
            cap.center = Vector3.zero;
            cap.enabled = false;

            ConfigurableJoint joint = null;
            if (parentBone != null)
            {
                Rigidbody parentRb = parentBone.GetComponent<Rigidbody>();
                if (parentRb != null)
                {
                    joint = bone.GetComponent<ConfigurableJoint>();
                    if (joint == null) joint = bone.gameObject.AddComponent<ConfigurableJoint>();
                    joint.connectedBody = parentRb;
                    joint.autoConfigureConnectedAnchor = false;
                    joint.anchor = Vector3.zero;
                    joint.connectedAnchor = parentBone.InverseTransformPoint(bone.position);
                    joint.axis = Vector3.right;
                    joint.secondaryAxis = Vector3.up;

                    joint.xMotion = ConfigurableJointMotion.Locked;
                    joint.yMotion = ConfigurableJointMotion.Locked;
                    joint.zMotion = ConfigurableJointMotion.Locked;
                    joint.angularXMotion = ConfigurableJointMotion.Limited;
                    joint.angularYMotion = ConfigurableJointMotion.Limited;
                    joint.angularZMotion = ConfigurableJointMotion.Limited;

                    joint.lowAngularXLimit = new SoftJointLimit { limit = lowXDeg };
                    joint.highAngularXLimit = new SoftJointLimit { limit = highXDeg };
                    joint.angularYLimit = new SoftJointLimit { limit = limitYDeg };
                    joint.angularZLimit = new SoftJointLimit { limit = limitZDeg };
                    joint.rotationDriveMode = RotationDriveMode.Slerp;
                    joint.targetRotation = Quaternion.identity;
                    joint.enableCollision = false;
                    joint.enablePreprocessing = false;
                    joint.projectionMode = JointProjectionMode.PositionAndRotation;
                    joint.projectionDistance = 0.04f;
                    joint.projectionAngle = 12f;
                    SetJointSpringDrive(joint, 0f, 0f);
                }
            }

            _bones[idx] = new RagdollBoneSlot
            {
                Id = id,
                Part = part,
                Bone = bone,
                Rb = rb,
                Joint = joint,
                Collider = cap,
                ColliderGo = colGo,
                MassKg = massKg,
                FloorRadius = floorRadius,
                BaseSpringDrive = baseSpring,
                BaseDamperDrive = baseDamper,
                PrevWorldPos = bone.position,
                PrevWorldRot = bone.rotation,
                Valid = true
            };
            _validBoneCount++;
        }

        private static void SetJointSpringDrive(ConfigurableJoint joint, float spring, float damper)
        {
            if (joint == null) return;
            joint.slerpDrive = new JointDrive
            {
                positionSpring = spring,
                positionDamper = damper,
                maximumForce = spring > 0.1f ? spring * 2.5f : 5000f
            };
        }

        private static RagBoneId ResolveStruckBone(BodyPartId part, bool struckLeftSide)
        {
            switch (part)
            {
                case BodyPartId.Head: return RagBoneId.Head;
                case BodyPartId.TorsoCore: return RagBoneId.ChestCore;
                case BodyPartId.LeftArm: return RagBoneId.LeftUpperArm;
                case BodyPartId.RightArm: return RagBoneId.RightUpperArm;
                case BodyPartId.Legs: return struckLeftSide ? RagBoneId.LeftShin : RagBoneId.RightShin;
                default: return RagBoneId.ChestCore;
            }
        }
    }
}
